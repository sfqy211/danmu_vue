using System.Collections.Concurrent;
using System.Security;
using System.Text.Json;
using Danmu.Server.Models;
using Microsoft.Data.Sqlite;

namespace Danmu.Server.Services;

/// <summary>
/// 管理按 Session 分库的 SQLite 文件（ADR-3）。
/// 每个 .db 文件路径：danmaku/{uid}/{yyyy-MM-dd HH-mm-ss}.db
/// 直播期间由录制器持有打开的连接批量写入；结束后按需打开只读连接查询。
/// </summary>
public class SessionDbService
{
    private static readonly JsonSerializerOptions EmotJsonOptions = new(JsonSerializerDefaults.Web);
    // Issue #6a: Static constant for SQL type filter to prevent accidental injection
    private const string DisplayableTypesSql = "('comment','super_chat','gift','guard','gift_combo')";

    /// <summary>
    /// 舰长读取过滤：GUARD_BUY 与 USER_TOAST_MSG 描述同一笔上舰购买（同 uid+timestamp+guard_level）。
    /// GUARD_BUY.price 是 B 站套餐原价（如舰长 198），USER_TOAST_MSG.price 是实付金额（优惠后如 168），
    /// 且 toast 附带开通/续费文案。有 toast 的购买只保留 toast 一条，
    /// 让历史场次库里已入库的双份记录在读取时也只出现一次（与 WriteBatchAsync 的入库去重同语义）。
    /// 子查询按 t.timestamp 等值命中 idx_danmaku_timestamp 索引，且仅对 GUARD_BUY 行触发，开销可忽略。
    /// </summary>
    private const string GuardDedupSql = """
        (raw_command IS NOT 'GUARD_BUY' OR NOT EXISTS (
            SELECT 1 FROM danmaku_messages t
            WHERE t.type = 'guard'
              AND t.raw_command = 'USER_TOAST_MSG'
              AND t.uid = danmaku_messages.uid
              AND t.timestamp = danmaku_messages.timestamp
              AND t.guard_level IS danmaku_messages.guard_level
        ))
        """;

    private readonly ILogger<SessionDbService> _logger;
    private readonly string _danmakuDir;
    // 活跃录制器持有的连接，按 uid 索引（同一 uid 同一时刻只有一个活跃 session）
    private readonly ConcurrentDictionary<string, SqliteConnection> _openConnections = new();
    // 已封盘的历史场次无筛选可见弹幕总数缓存：键为 (dbPath, fileLength, lastWriteUtcTicks)
    private readonly ConcurrentDictionary<string, (long Length, long LastWriteTicks, int Total)> _totalCountCache = new();
    private const int MaxTotalCountCacheEntries = 256;

    public SessionDbService(ILogger<SessionDbService> logger)
    {
        _logger = logger;
        _danmakuDir = Environment.GetEnvironmentVariable("DANMAKU_DIR")
            ?? Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../server/data/danmaku"));
    }

    // ─── 路径辅助 ───────────────────────────────────────────────

    /// <summary>
    /// 根据直播开始时间戳生成 .db 文件名（不含标题，标题可能变更）。
    /// </summary>
    public static string BuildDbFileName(long startTimestamp)
    {
        return $"{FormatStartTimestamp(startTimestamp)}.db";
    }

    private static string FormatStartTimestamp(long startTimestamp)
    {
        return DateTimeOffset.FromUnixTimeMilliseconds(startTimestamp).LocalDateTime.ToString("yyyy-MM-dd HH-mm-ss");
    }

    /// <summary>
    /// 返回相对路径：{uid}/{yyyy-MM-dd HH-mm-ss}.db，用于存入 Session.FilePath（带 sqlite: 前缀）。
    /// </summary>
    public string GetRelativeDbPath(string uid, long startTimestamp)
    {
        return $"{uid}/{BuildDbFileName(startTimestamp)}";
    }

    /// <summary>
    /// 将 Session.FilePath 中的 sqlite: 相对路径解析为绝对路径。
    /// </summary>
    public string ResolveAbsolutePath(string sqliteRelativePath)
    {
        var clean = sqliteRelativePath.StartsWith("sqlite:", StringComparison.Ordinal)
            ? sqliteRelativePath.Substring("sqlite:".Length)
            : sqliteRelativePath;
        var resolved = Path.GetFullPath(Path.Combine(_danmakuDir, clean));
        // Issue #2: Path traversal guard
        if (!resolved.StartsWith(_danmakuDir, StringComparison.OrdinalIgnoreCase))
        {
            throw new SecurityException($"Path traversal detected: {sqliteRelativePath}");
        }
        return resolved;
    }

    private string GetAbsolutePath(string uid, long startTimestamp)
    {
        return Path.Combine(_danmakuDir, GetRelativeDbPath(uid, startTimestamp));
    }

    // ─── 连接管理（直播期间，由录制器调用） ─────────────────────

    /// <summary>
    /// 为活跃 session 打开 SQLite 连接，建表并启用 WAL。直播期间保持打开。
    /// </summary>
    public async Task<SqliteConnection> OpenSessionAsync(string uid, long startTimestamp)
    {
        var dbPath = GetAbsolutePath(uid, startTimestamp);
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        // 同一个 uid + 同一场次 → 复用已打开的连接。
        //
        // 这里原本是"先关掉旧的再开新的"，在当时只有本机录制器一个消费者的前提下没问题。
        // 但引入分布式采集后，本机录制器和上报通路可能同时对同一个 uid 的场次库写入
        // （比如节点在录、中心本机也在录同一场）。
        // 关掉旧连接会让另一个持有者手里的 SqliteConnection 变成 closed，
        // 之后它再写就报 "BeginTransaction can only be called when the connection is open"。
        //
        // 复用连接是安全的：SQLite 同文件多连接本身也支持（WAL 模式），
        // 而共享同一条连接更是天然串行。
        if (_openConnections.TryGetValue(uid, out var existing) &&
            existing.State == System.Data.ConnectionState.Open &&
            string.Equals(existing.DataSource, dbPath, StringComparison.OrdinalIgnoreCase))
        {
            return existing;
        }

        // 换了场次文件才关旧连接
        if (_openConnections.TryRemove(uid, out var oldConn))
        {
            try { await oldConn.CloseAsync(); await oldConn.DisposeAsync(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Failed to close old connection for uid {Uid}", uid); }
        }

        // SqliteConnectionStringBuilder handles special chars (e.g. ';') in file paths
var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString());
        await conn.OpenAsync();

        try
        {
            await EnableWalAndCreateSchemaAsync(conn);
        }
        catch
        {
            // Issue #1: Dispose connection if schema creation fails
            await conn.DisposeAsync();
            throw;
        }

        _openConnections[uid] = conn;
        _logger.LogInformation("Opened session SQLite DB {DbPath}", dbPath);
        return conn;
    }

    /// <summary>
    /// 关闭指定 uid 的活跃连接（直播结束时调用）。
    /// </summary>
    public async Task CloseSessionAsync(string uid)
    {
        if (_openConnections.TryRemove(uid, out var conn))
        {
            try
            {
                await conn.CloseAsync();
                await conn.DisposeAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to close session SQLite connection for uid {Uid}", uid);
            }
        }
    }

    /// <summary>
    /// 获取已打开的连接（录制器批量写入时用）。
    /// </summary>
    public SqliteConnection? GetOpenConnection(string uid)
    {
        return _openConnections.TryGetValue(uid, out var conn) ? conn : null;
    }

    // ─── 建表 ───────────────────────────────────────────────────

    private static async Task EnableWalAndCreateSchemaAsync(SqliteConnection conn)
    {
        await using var walCmd = conn.CreateCommand();
        walCmd.CommandText = "PRAGMA journal_mode=WAL;";
        await walCmd.ExecuteNonQueryAsync();

        // 双实例部署（蓝绿切换期间）可能同时写同一个场次库：
        // WAL 允许多读者但只允许单写者，遇到写锁时等待而不是立即报错。
        await using var busyCmd = conn.CreateCommand();
        busyCmd.CommandText = "PRAGMA busy_timeout=15000;";
        await busyCmd.ExecuteNonQueryAsync();

        // WAL 下 NORMAL 已足够安全（崩溃最多丢最后几条，不会损坏库），
        // 且明显快于 FULL，适合高频批量写入。
        await using var syncCmd = conn.CreateCommand();
        syncCmd.CommandText = "PRAGMA synchronous=NORMAL;";
        await syncCmd.ExecuteNonQueryAsync();

        await using var schemaCmd = conn.CreateCommand();
        schemaCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS danmaku_messages (
                id                INTEGER PRIMARY KEY AUTOINCREMENT,
                type              TEXT NOT NULL DEFAULT 'comment',
                timestamp         INTEGER NOT NULL,
                user              TEXT NOT NULL DEFAULT '',
                uid               TEXT NOT NULL DEFAULT '',
                text              TEXT,
                text_jpn          TEXT,
                name              TEXT,
                count             INTEGER NOT NULL DEFAULT 1,
                price             REAL,
                is_price_total    INTEGER NOT NULL DEFAULT 0,
                total_coin        REAL,
                discount_price    REAL,
                guard_level       INTEGER,
                medal_level       INTEGER,
                medal_name        TEXT,
                coin_type         TEXT,
                duration          INTEGER,
                face              TEXT,
                emots             TEXT,
                dm_type           INTEGER,
                raw_command       TEXT,
                ul_level          INTEGER,
                wealth_level      INTEGER,
                medal_anchor      TEXT,
                medal_room_id     INTEGER,
                medal_guard_level INTEGER,
                medal_is_light    INTEGER,
                medal_anchor_uid  TEXT,
                message_id        TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_danmaku_timestamp ON danmaku_messages(timestamp);
            CREATE INDEX IF NOT EXISTS idx_danmaku_type ON danmaku_messages(type);
            """;
        await schemaCmd.ExecuteNonQueryAsync();

        // 老场次库没有 message_id 列：补列后再建唯一索引。
        // 唯一索引 + INSERT OR IGNORE 让多节点重复上报的同一条弹幕自动被丢弃，
        // 这是跨机去重的落点（NULL 不参与唯一约束，历史数据兼容）。
        await EnsureMessageIdColumnAsync(conn);

        await using var idxCmd = conn.CreateCommand();
        idxCmd.CommandText = """
            CREATE UNIQUE INDEX IF NOT EXISTS ux_danmaku_message_id
                ON danmaku_messages(message_id) WHERE message_id IS NOT NULL;
            """;
        await idxCmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// 为已存在的场次库补 message_id 列（SQLite 不支持 ADD COLUMN IF NOT EXISTS，先查 pragma）。
    /// </summary>
    private static async Task EnsureMessageIdColumnAsync(SqliteConnection conn)
    {
        await using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "PRAGMA table_info(danmaku_messages);";
        var hasColumn = false;
        await using (var reader = await checkCmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), "message_id", StringComparison.OrdinalIgnoreCase))
                {
                    hasColumn = true;
                    break;
                }
            }
        }

        if (hasColumn) return;

        await using var alterCmd = conn.CreateCommand();
        alterCmd.CommandText = "ALTER TABLE danmaku_messages ADD COLUMN message_id TEXT;";
        await alterCmd.ExecuteNonQueryAsync();
    }

    /// <summary>
    /// 为迁移脚本等场景建表（独立连接，用完即关）。
    /// </summary>
    public static async Task EnsureSchemaAsync(SqliteConnection conn)
    {
        await EnableWalAndCreateSchemaAsync(conn);
    }

    // ─── 批量写入 ───────────────────────────────────────────────

    /// <summary>
    /// 在一个事务内批量 INSERT。使用录制器持有的活跃连接。
    /// </summary>
    public async Task WriteBatchAsync(SqliteConnection conn, IEnumerable<RecordedDanmakuEvent> events)
    {
        // 连接可能已被外部关掉（历史上 CloseSessionAsync 按 uid 关共享连接导致的）。
        // 写入前自愈一次：调用方拿的是缓存的 conn 引用，这里无法替换它，
        // 所以只能在校验失败时显式抛出可识别的错误，由调用方重新 OpenSessionAsync。
        if (conn.State != System.Data.ConnectionState.Open)
        {
            throw new InvalidOperationException(
                $"场次库连接已关闭（DataSource={conn.DataSource}），请重新 OpenSessionAsync 后再写入");
        }

        await using var tx = await conn.BeginTransactionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = (SqliteTransaction)tx;
        cmd.CommandText = """
            INSERT OR IGNORE INTO danmaku_messages
                (type, timestamp, user, uid, text, text_jpn, name, count, price, is_price_total,
                 total_coin, discount_price, guard_level, medal_level, medal_name, coin_type,
                 duration, face, emots, dm_type, raw_command, ul_level, wealth_level,
                 medal_anchor, medal_room_id, medal_guard_level, medal_is_light, medal_anchor_uid,
                 message_id)
            VALUES
                (@type, @timestamp, @user, @uid, @text, @text_jpn, @name, @count, @price, @is_price_total,
                 @total_coin, @discount_price, @guard_level, @medal_level, @medal_name, @coin_type,
                 @duration, @face, @emots, @dm_type, @raw_command, @ul_level, @wealth_level,
                 @medal_anchor, @medal_room_id, @medal_guard_level, @medal_is_light, @medal_anchor_uid,
                 @message_id);
            """;

        // 预创建参数（Issue #14: 使用正确的 SQLite 类型）
        var pType = AddParam(cmd, "@type", SqliteType.Text);
        var pTimestamp = AddParam(cmd, "@timestamp", SqliteType.Integer);
        var pUser = AddParam(cmd, "@user", SqliteType.Text);
        var pUid = AddParam(cmd, "@uid", SqliteType.Text);
        var pText = AddParam(cmd, "@text", SqliteType.Text);
        var pTextJpn = AddParam(cmd, "@text_jpn", SqliteType.Text);
        var pName = AddParam(cmd, "@name", SqliteType.Text);
        var pCount = AddParam(cmd, "@count", SqliteType.Integer);
        var pPrice = AddParam(cmd, "@price", SqliteType.Real);
        var pIsPriceTotal = AddParam(cmd, "@is_price_total", SqliteType.Integer);
        var pTotalCoin = AddParam(cmd, "@total_coin", SqliteType.Real);
        var pDiscountPrice = AddParam(cmd, "@discount_price", SqliteType.Real);
        var pGuardLevel = AddParam(cmd, "@guard_level", SqliteType.Integer);
        var pMedalLevel = AddParam(cmd, "@medal_level", SqliteType.Integer);
        var pMedalName = AddParam(cmd, "@medal_name", SqliteType.Text);
        var pCoinType = AddParam(cmd, "@coin_type", SqliteType.Text);
        var pDuration = AddParam(cmd, "@duration", SqliteType.Integer);
        var pFace = AddParam(cmd, "@face", SqliteType.Text);
        var pEmots = AddParam(cmd, "@emots", SqliteType.Text);
        var pDmType = AddParam(cmd, "@dm_type", SqliteType.Integer);
        var pRawCommand = AddParam(cmd, "@raw_command", SqliteType.Text);
        var pUlLevel = AddParam(cmd, "@ul_level", SqliteType.Integer);
        var pWealthLevel = AddParam(cmd, "@wealth_level", SqliteType.Integer);
        var pMedalAnchor = AddParam(cmd, "@medal_anchor", SqliteType.Text);
        var pMedalRoomId = AddParam(cmd, "@medal_room_id", SqliteType.Integer);
        var pMedalGuardLevel = AddParam(cmd, "@medal_guard_level", SqliteType.Integer);
        var pMedalIsLight = AddParam(cmd, "@medal_is_light", SqliteType.Integer);
        var pMedalAnchorUid = AddParam(cmd, "@medal_anchor_uid", SqliteType.Text);
        var pMessageId = AddParam(cmd, "@message_id", SqliteType.Text);

        // ── 舰长入库去重（根因修复）──────────────────────────
        // 同一笔上舰购买 B 站会同时下发 GUARD_BUY（套餐原价，如舰长 198）和
        // USER_TOAST_MSG（实付金额，优惠后如 168，且带开通/续费文案）。
        // 两条都入库会让回放页和统计对每笔上舰出现 ¥原价 + ¥实付 双行（bug：航海收入两次）。
        // 规则：同键（uid+timestamp+guard_level）只保留 USER_TOAST_MSG；
        // 房间只下发 GUARD_BUY 的极端情况不受影响，不会丢数据。
        // 本机录制器、采集节点上报、XML 导入全部经过这里，一处去重全覆盖。
        var eventList = events as IList<RecordedDanmakuEvent> ?? events.ToList();
        var toastKeys = new HashSet<string>();
        foreach (var e in eventList)
        {
            if (e.Type == "guard" && e.RawCommand == "USER_TOAST_MSG")
            {
                toastKeys.Add(GuardPurchaseKey(e.Uid, e.Timestamp, e.GuardLevel));
            }
        }

        // 跨批次兜底（guard 与 toast 分属两批、或多节点重叠上报）：
        // 仅 guard 事件触发，量级极小；timestamp 等值命中 idx_danmaku_timestamp 索引。
        await using var toastExistsCmd = conn.CreateCommand();
        toastExistsCmd.Transaction = (SqliteTransaction)tx;
        toastExistsCmd.CommandText = """
            SELECT 1 FROM danmaku_messages
            WHERE type = 'guard' AND raw_command = 'USER_TOAST_MSG'
              AND uid = @dedupUid AND timestamp = @dedupTimestamp AND guard_level IS @dedupGuardLevel
            LIMIT 1;
            """;
        var existsUid = toastExistsCmd.CreateParameter();
        existsUid.ParameterName = "@dedupUid";
        toastExistsCmd.Parameters.Add(existsUid);
        var existsTimestamp = toastExistsCmd.CreateParameter();
        existsTimestamp.ParameterName = "@dedupTimestamp";
        toastExistsCmd.Parameters.Add(existsTimestamp);
        var existsGuardLevel = toastExistsCmd.CreateParameter();
        existsGuardLevel.ParameterName = "@dedupGuardLevel";
        toastExistsCmd.Parameters.Add(existsGuardLevel);

        await using var guardDeleteCmd = conn.CreateCommand();
        guardDeleteCmd.Transaction = (SqliteTransaction)tx;
        guardDeleteCmd.CommandText = """
            DELETE FROM danmaku_messages
            WHERE type = 'guard' AND raw_command = 'GUARD_BUY'
              AND uid = @dedupUid AND timestamp = @dedupTimestamp AND guard_level IS @dedupGuardLevel;
            """;
        var deleteUid = guardDeleteCmd.CreateParameter();
        deleteUid.ParameterName = "@dedupUid";
        guardDeleteCmd.Parameters.Add(deleteUid);
        var deleteTimestamp = guardDeleteCmd.CreateParameter();
        deleteTimestamp.ParameterName = "@dedupTimestamp";
        guardDeleteCmd.Parameters.Add(deleteTimestamp);
        var deleteGuardLevel = guardDeleteCmd.CreateParameter();
        deleteGuardLevel.ParameterName = "@dedupGuardLevel";
        guardDeleteCmd.Parameters.Add(deleteGuardLevel);

        foreach (var e in eventList)
        {
            if (e.Type == "guard")
            {
                if (e.RawCommand == "GUARD_BUY")
                {
                    // 同批次已有对应 toast，或库里已有（toast 先到：跨批次/多节点重叠上报）→ 丢弃原价行
                    if (toastKeys.Contains(GuardPurchaseKey(e.Uid, e.Timestamp, e.GuardLevel)))
                    {
                        continue;
                    }
                    existsUid.Value = e.Uid ?? "";
                    existsTimestamp.Value = e.Timestamp;
                    existsGuardLevel.Value = (object?)e.GuardLevel ?? DBNull.Value;
                    if (await toastExistsCmd.ExecuteScalarAsync() != null)
                    {
                        continue;
                    }
                }
                else if (e.RawCommand == "USER_TOAST_MSG")
                {
                    // toast 后到：删掉先入库的同键 GUARD_BUY 原价行，由本条实付价行替代
                    deleteUid.Value = e.Uid ?? "";
                    deleteTimestamp.Value = e.Timestamp;
                    deleteGuardLevel.Value = (object?)e.GuardLevel ?? DBNull.Value;
                    await guardDeleteCmd.ExecuteNonQueryAsync();
                }
            }

            pType.Value = e.Type;
            pTimestamp.Value = e.Timestamp;
            pUser.Value = e.User ?? "";
            pUid.Value = e.Uid ?? "";
            pText.Value = (object?)e.Text ?? DBNull.Value;
            // text_jpn：优先日语原文 message_jpn，其次机翻 message_trans，最后 text_jpn
            // （与 bilidanmu 的取舍一致：双语 SC 的 message_jpn 才是真正的日语，机翻只是兜底）
            pTextJpn.Value = (object?)(e.MessageJpn ?? e.MessageTrans ?? e.TextJpn) ?? DBNull.Value;
            pName.Value = (object?)e.Name ?? DBNull.Value;
            pCount.Value = e.Count > 0 ? e.Count : 1;
            pPrice.Value = (object?)e.Price ?? DBNull.Value;
            pIsPriceTotal.Value = e.IsPriceTotal ? 1 : 0;
            pTotalCoin.Value = (object?)e.TotalCoin ?? DBNull.Value;
            pDiscountPrice.Value = (object?)e.DiscountPrice ?? DBNull.Value;
            pGuardLevel.Value = (object?)e.GuardLevel ?? DBNull.Value;
            pMedalLevel.Value = (object?)e.MedalLevel ?? DBNull.Value;
            pMedalName.Value = (object?)e.MedalName ?? DBNull.Value;
            pCoinType.Value = (object?)e.CoinType ?? DBNull.Value;
            pDuration.Value = (object?)e.Duration ?? DBNull.Value;
            pFace.Value = (object?)e.Face ?? DBNull.Value;
            pEmots.Value = e.Emots != null ? JsonSerializer.Serialize(e.Emots, EmotJsonOptions) : DBNull.Value;
            pDmType.Value = (object?)e.DmType ?? DBNull.Value;
            pRawCommand.Value = (object?)e.RawCommand ?? DBNull.Value;
            pUlLevel.Value = (object?)e.UlLevel ?? DBNull.Value;
            pWealthLevel.Value = (object?)e.WealthLevel ?? DBNull.Value;
            pMedalAnchor.Value = (object?)e.MedalAnchor ?? DBNull.Value;
            pMedalRoomId.Value = (object?)e.MedalRoomId ?? DBNull.Value;
            pMedalGuardLevel.Value = (object?)e.MedalGuardLevel ?? DBNull.Value;
            pMedalIsLight.Value = e.MedalIsLight.HasValue ? (e.MedalIsLight.Value ? 1 : 0) : DBNull.Value;
            pMedalAnchorUid.Value = (object?)e.MedalAnchorUid ?? DBNull.Value;
            pMessageId.Value = (object?)e.MessageId ?? DBNull.Value;

            await cmd.ExecuteNonQueryAsync();
        }

        await tx.CommitAsync();
    }

    private static SqliteParameter AddParam(SqliteCommand cmd, string name, SqliteType? type = null)
    {
        // Issue #14: Use correct SQLite types for better performance
        SqliteParameter p;
        if (type.HasValue)
        {
            p = cmd.Parameters.Add(name, type.Value);
        }
        else
        {
            p = cmd.CreateParameter();
            p.ParameterName = name;
            cmd.Parameters.Add(p);
        }
        return p;
    }

    // ─── 舰长去重 ───────────────────────────────────────────────

    /// <summary>
    /// 舰长购买去重键：同一笔上舰购买下发的 GUARD_BUY 与 USER_TOAST_MSG
    /// 两条的 uid + timestamp + guard_level 完全一致，以此作键只保留一条（实付价的 toast）。
    /// </summary>
    public static string GuardPurchaseKey(string? uid, long timestamp, int? guardLevel)
        => $"{uid ?? ""}|{timestamp}|{guardLevel?.ToString() ?? ""}";

    /// <summary>
    /// 舰长去重（内存版）：移除与 USER_TOAST_MSG 同键的 GUARD_BUY 原价行。
    /// 与 WriteBatchAsync 的入库去重、GuardDedupSql 的读取过滤同语义，
    /// 供 redis 在录场次等未落库数据的调用方使用。
    /// </summary>
    public static void RemoveDuplicateGuardEvents(List<DanmakuMessage> messages)
    {
        var toastKeys = new HashSet<string>();
        foreach (var m in messages)
        {
            if (m.Type == "guard" && m.RawCommand == "USER_TOAST_MSG")
            {
                toastKeys.Add(GuardPurchaseKey(m.Sender.Uid, m.Timestamp, m.GuardLevel));
            }
        }

        if (toastKeys.Count == 0) return;
        messages.RemoveAll(m => m.Type == "guard" && m.RawCommand == "GUARD_BUY"
            && toastKeys.Contains(GuardPurchaseKey(m.Sender.Uid, m.Timestamp, m.GuardLevel)));
    }

    // ─── 读取（已结束 session，按需开连接） ─────────────────────

    /// <summary>
    /// 分页读取弹幕消息（已结束 session）。返回 DanmakuMessage 列表。
    /// </summary>
    public async Task<(List<DanmakuMessage> Messages, int Total)> GetPagedAsync(string sqliteRelativePath, int page, int pageSize)
    {
        var data = await QueryPageAsync(sqliteRelativePath, Math.Max(1, page), Math.Max(1, pageSize), new());
        return (data.Messages, data.Total);
    }

    public async Task<DanmakuPage> QueryPageAsync(string sqliteRelativePath, int page, int pageSize, DanmakuQuery query)
    {
        var dbPath = ResolveAbsolutePath(sqliteRelativePath);
        if (!File.Exists(dbPath))
        {
            return new([], 0, page, null, null);
        }

        await using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly }.ToString());
        await conn.OpenAsync();

        try
        {
            // 同一读快照用于计数、定位和内容读取，避免录制过程中新增消息造成错位。
            using var tx = conn.BeginTransaction(deferred: true);
            // 使用 +type 阻止 SQLite 在全量可见类型筛选上误走 idx_danmaku_type 导致全表 TEMP B-TREE 排序；
            // 当指定具体 query.EventType 时，下方 AND type = @kind 仍可正常命中 idx_danmaku_type。
            var visible = $"+type IN {DisplayableTypesSql} AND {GuardDedupSql}";
            var where = visible;
            var args = new Dictionary<string, object>();
            if (!string.IsNullOrEmpty(query.Search))
            {
                where += " AND (instr(lower(text),lower(@term)) OR instr(lower(text_jpn),lower(@term)) OR instr(lower(name),lower(@term)))";
                args["@term"] = query.Search;
            }
            if (!string.IsNullOrEmpty(query.Author))
            {
                where += " AND instr(lower(user),lower(@author))";
                args["@author"] = query.Author;
            }
            if (!string.IsNullOrEmpty(query.AuthorUid))
            {
                where += " AND uid = @uid";
                args["@uid"] = query.AuthorUid;
            }
            if (query.EventType == "gift") where += " AND type IN ('gift','gift_combo')";
            else if (!string.IsNullOrEmpty(query.EventType))
            {
                where += " AND type = @kind";
                args["@kind"] = query.EventType;
            }
            if (query.From is long from) { where += " AND timestamp >= @from"; args["@from"] = from; }
            if (query.To is long to) { where += " AND timestamp <= @to"; args["@to"] = to; }

            List<long[]>? timeline = null;
            if (query.IncludeTimeline)
            {
                timeline = [];
                await using var bins = conn.CreateCommand();
                bins.Transaction = tx;
                bins.CommandText = $"SELECT timestamp / 60000 * 60000, COUNT(*) FROM danmaku_messages WHERE {visible} GROUP BY 1 ORDER BY 1";
                await using var binReader = await bins.ExecuteReaderAsync();
                while (await binReader.ReadAsync()) timeline.Add([binReader.GetInt64(0), binReader.GetInt64(1)]);
            }
            var isUnfiltered = string.IsNullOrEmpty(query.Search)
                && string.IsNullOrEmpty(query.Author)
                && string.IsNullOrEmpty(query.AuthorUid)
                && string.IsNullOrEmpty(query.EventType)
                && query.From is null
                && query.To is null;

            int total;
            int before = 0;
            bool usedCachedTotal = false;

            if (isUnfiltered && !query.At.HasValue && TryGetCachedTotalCount(dbPath, out var cachedTotal))
            {
                total = cachedTotal;
                usedCachedTotal = true;
            }
            else
            {
                await using var countCmd = conn.CreateCommand();
                countCmd.Transaction = tx;
                foreach (var (key, value) in args) countCmd.Parameters.AddWithValue(key, value);
                var ranks = "";
                if (query.At is long at)
                {
                    ranks = ", COUNT(CASE WHEN timestamp < @at OR (timestamp = @at AND id < @row) THEN 1 END)";
                    countCmd.Parameters.AddWithValue("@at", at);
                    countCmd.Parameters.AddWithValue("@row", query.RowId ?? 0);
                }
                countCmd.CommandText = $"SELECT COUNT(*){ranks} FROM danmaku_messages WHERE {where}";
                await using (var count = await countCmd.ExecuteReaderAsync())
                {
                    await count.ReadAsync();
                    total = count.GetInt32(0);
                    before = query.At.HasValue ? count.GetInt32(1) : 0;
                }
                if (isUnfiltered)
                {
                    CacheTotalCountIfClosed(dbPath, total);
                }
            }
            _ = usedCachedTotal;
            var (resolvedPage, index) = query.Locate(page, pageSize, total, before);

            await using var selectCmd = conn.CreateCommand();
            selectCmd.Transaction = tx;
            foreach (var (key, value) in args) selectCmd.Parameters.AddWithValue(key, value);
            selectCmd.CommandText = $"""
                SELECT type, timestamp, user, uid, text, text_jpn, name, count, price, is_price_total,
                       total_coin, guard_level, medal_level, medal_name, coin_type, duration, face, emots, dm_type, raw_command,
                       ul_level, wealth_level,
                       medal_anchor, medal_room_id, medal_guard_level, medal_is_light, medal_anchor_uid,
                       message_id, id
                FROM danmaku_messages
                WHERE {where}
                ORDER BY timestamp ASC, id ASC
                LIMIT @pageSize OFFSET @offset;
                """;
            selectCmd.Parameters.AddWithValue("@pageSize", pageSize);
            selectCmd.Parameters.AddWithValue("@offset", (long)(resolvedPage - 1) * pageSize);

            var expectedCount = (int)Math.Min(pageSize, Math.Max(0L, total - (long)(resolvedPage - 1) * pageSize));
            var messages = new List<DanmakuMessage>(expectedCount);
            await using var reader = await selectCmd.ExecuteReaderAsync();
            int[]? ordinals = null;
            var idOrdinal = -1;
            while (await reader.ReadAsync())
            {
                if (ordinals == null)
                {
                    ordinals = GetColumnOrdinals(reader);
                    idOrdinal = reader.GetOrdinal("id");
                }
                var message = ReadRowToMessage(reader, ordinals);
                message.RowId = reader.GetInt64(idOrdinal);
                messages.Add(message);
            }

            return new(messages, total, resolvedPage, index, timeline);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1 && ex.Message.Contains("no such table"))
        {
            // Migrated .db may be an empty shell if migration failed; return empty
            _logger.LogWarning("Table danmaku_messages missing in {DbPath}, returning empty result", dbPath);
            return new([], 0, page, null, null);
        }
    }

    /// <summary>
    /// 读取全部弹幕消息（用于直播结束后的统计计算）。
    /// </summary>
    public async Task<List<DanmakuMessage>> LoadAllMessagesAsync(string sqliteRelativePath)
    {
        var dbPath = ResolveAbsolutePath(sqliteRelativePath);
        if (!File.Exists(dbPath))
        {
            return new List<DanmakuMessage>();
        }

        await using // SqliteConnectionStringBuilder handles special chars (e.g. ';') in file paths
var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString());
        await conn.OpenAsync();

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            SELECT type, timestamp, user, uid, text, text_jpn, name, count, price, is_price_total,
                   total_coin, guard_level, medal_level, medal_name, coin_type, duration, face, emots, dm_type, raw_command,
                   ul_level, wealth_level,
                   medal_anchor, medal_room_id, medal_guard_level, medal_is_light, medal_anchor_uid,
                   message_id
            FROM danmaku_messages
            WHERE {GuardDedupSql}
            ORDER BY timestamp ASC, id ASC;
            """;

        var messages = new List<DanmakuMessage>();
        try
        {
            await using var reader = await cmd.ExecuteReaderAsync();
            int[]? ordinals = null;
            while (await reader.ReadAsync())
            {
                ordinals ??= GetColumnOrdinals(reader);
                messages.Add(ReadRowToMessage(reader, ordinals));
            }
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1 && ex.Message.Contains("no such table"))
        {
            _logger.LogWarning("Table danmaku_messages missing in {DbPath}, returning empty result", dbPath);
        }
        return messages;
    }

    private static bool HasActiveWal(string dbPath)
    {
        var walPath = dbPath + "-wal";
        return File.Exists(walPath) && new FileInfo(walPath).Length > 0;
    }

    private bool TryGetCachedTotalCount(string dbPath, out int total)
    {
        total = 0;
        if (HasActiveWal(dbPath)) return false;
        if (!_totalCountCache.TryGetValue(dbPath, out var entry)) return false;
        var info = new FileInfo(dbPath);
        if (!info.Exists || info.Length != entry.Length || info.LastWriteTimeUtc.Ticks != entry.LastWriteTicks)
        {
            _totalCountCache.TryRemove(dbPath, out _);
            return false;
        }
        total = entry.Total;
        return true;
    }

    private void CacheTotalCountIfClosed(string dbPath, int total)
    {
        if (HasActiveWal(dbPath)) return;
        var info = new FileInfo(dbPath);
        if (!info.Exists) return;
        if (_totalCountCache.Count >= MaxTotalCountCacheEntries)
        {
            _totalCountCache.Clear();
        }
        _totalCountCache[dbPath] = (info.Length, info.LastWriteTimeUtc.Ticks, total);
    }

    /// <summary>
    /// 删除指定 session 的 .db 文件（管理后台删除 session 时调用）。
    /// </summary>
    public void DeleteDbFile(string sqliteRelativePath)
    {
        var dbPath = ResolveAbsolutePath(sqliteRelativePath);
        _totalCountCache.TryRemove(dbPath, out _);
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = dbPath + suffix;
            if (File.Exists(path))
            {
                try { File.Delete(path); }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to delete {Path}", path);
                }
            }
        }
    }

    /// <summary>
    /// 一次性导入消息到指定 SQLite session 文件（用于 XML 上传导入）。
    /// 使用独立连接，写入后关闭。若文件已存在则覆盖重建。
    /// </summary>
    public async Task ImportMessagesAsync(string sqliteRelativePath, List<DanmakuMessage> messages)
    {
        var dbPath = ResolveAbsolutePath(sqliteRelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        // Issue #5: Write to temp file first, then atomically replace
        var tempPath = dbPath + ".tmp";
        try
        {
            // Clean up any leftover temp file
            if (File.Exists(tempPath)) File.Delete(tempPath);

            await using var conn = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tempPath }.ToString());
            await conn.OpenAsync();
            await EnableWalAndCreateSchemaAsync(conn);

            if (messages.Count > 0)
            {
                var events = messages.Select(ToRecordedEventForImport).ToList();
                await WriteBatchAsync(conn, events);
            }

            // WAL checkpoint: flush WAL into main file before closing and moving
            await using var pragmaCmd = conn.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
            await pragmaCmd.ExecuteNonQueryAsync();

            // Close connection before moving file
            await conn.CloseAsync();

            // Delete old files and atomically replace
            DeleteDbFile(sqliteRelativePath);
            File.Move(tempPath, dbPath);

            _logger.LogInformation("Imported {Count} messages into SQLite session {Path}", messages.Count, sqliteRelativePath);
        }
        catch
        {
            // Clean up temp file on failure
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
            // Also clean up temp WAL/SHM files
            foreach (var suffix in new[] { "-wal", "-shm" })
            {
                try { if (File.Exists(tempPath + suffix)) File.Delete(tempPath + suffix); } catch { }
            }
            throw;
        }
    }

    private static RecordedDanmakuEvent ToRecordedEventForImport(DanmakuMessage m)
    {
        return new RecordedDanmakuEvent
        {
            Type = m.Type == "give_gift" ? "gift" : m.Type,
            Timestamp = m.Timestamp,
            Text = m.Text,
            TextJpn = m.TextJpn,
            Name = m.Name,
            Count = m.Count ?? 1,
            Price = m.Price,
            IsPriceTotal = m.IsPriceTotal,
            TotalCoin = m.TotalCoin,
            GuardLevel = m.GuardLevel,
            MedalLevel = m.MedalLevel,
            MedalName = m.MedalName,
            User = m.Sender.Name,
            Uid = m.Sender.Uid,
            Face = m.Face,
            Emots = m.Emots,
            DmType = m.DmType,
            UlLevel = m.UlLevel,
            WealthLevel = m.WealthLevel,
            MedalAnchor = m.MedalAnchor,
            MedalRoomId = m.MedalRoomId,
            MedalGuardLevel = m.MedalGuardLevel,
            MedalIsLight = m.MedalIsLight,
            MedalAnchorUid = m.MedalAnchorUid,
            MessageId = m.MessageId,
            RawCommand = m.RawCommand
        };
    }

    // ─── 行 → DanmakuMessage 映射 ───────────────────────────────

    // Issue #15: Column ordinal cache to avoid repeated GetOrdinal lookups
    private static readonly string[] ColumnNames = [
        "type", "timestamp", "user", "uid", "text", "text_jpn", "name", "count",
        "price", "is_price_total", "total_coin", "guard_level", "medal_level",
        "medal_name", "coin_type", "duration", "face", "emots", "dm_type", "raw_command",
        "ul_level", "wealth_level", "medal_anchor", "medal_room_id", "medal_guard_level",
        "medal_is_light", "medal_anchor_uid", "message_id"
    ];

    private static int[] GetColumnOrdinals(SqliteDataReader reader)
    {
        var ordinals = new int[ColumnNames.Length];
        for (var i = 0; i < ColumnNames.Length; i++)
        {
            ordinals[i] = reader.GetOrdinal(ColumnNames[i]);
        }
        return ordinals;
    }

    private static DanmakuMessage ReadRowToMessage(SqliteDataReader reader, int[] ordinals)
    {

        var type = reader.GetString(ordinals[0]); // type
        var mappedType = type switch
        {
            "gift" => "give_gift",
            _ => type
        };

        Dictionary<string, EmoticonInfo>? emots = null;
        if (!reader.IsDBNull(ordinals[17])) // emots
        {
            var emotsJson = reader.GetString(ordinals[17]);
            if (!string.IsNullOrWhiteSpace(emotsJson))
            {
                try
                {
                    emots = JsonSerializer.Deserialize<Dictionary<string, EmoticonInfo>>(emotsJson, EmotJsonOptions);
                }
                catch (JsonException ex)
                {
                    // Issue: Log instead of silently swallowing
                    System.Diagnostics.Debug.WriteLine($"Failed to parse emots JSON: {ex.Message}");
                }
            }
        }

        return new DanmakuMessage
        {
            Type = mappedType,
            Timestamp = reader.GetInt64(ordinals[1]), // timestamp
            Text = reader.IsDBNull(ordinals[4]) ? null : reader.GetString(ordinals[4]), // text
            TextJpn = reader.IsDBNull(ordinals[5]) ? null : reader.GetString(ordinals[5]), // text_jpn
            Name = reader.IsDBNull(ordinals[6]) ? null : reader.GetString(ordinals[6]), // name
            Count = reader.GetInt32(ordinals[7]), // count
            Price = reader.IsDBNull(ordinals[8]) ? null : reader.GetDouble(ordinals[8]), // price
            IsPriceTotal = reader.GetInt32(ordinals[9]) == 1, // is_price_total
            TotalCoin = reader.IsDBNull(ordinals[10]) ? null : reader.GetDouble(ordinals[10]), // total_coin
            GuardLevel = reader.IsDBNull(ordinals[11]) ? null : reader.GetInt32(ordinals[11]), // guard_level
            MedalLevel = reader.IsDBNull(ordinals[12]) ? null : reader.GetInt32(ordinals[12]), // medal_level
            MedalName = reader.IsDBNull(ordinals[13]) ? null : reader.GetString(ordinals[13]), // medal_name
            CoinType = reader.IsDBNull(ordinals[14]) ? null : reader.GetString(ordinals[14]), // coin_type
            Duration = reader.IsDBNull(ordinals[15]) ? null : reader.GetInt32(ordinals[15]), // duration
            Face = reader.IsDBNull(ordinals[16]) ? null : reader.GetString(ordinals[16]), // face
            Emots = emots,
            DmType = reader.IsDBNull(ordinals[18]) ? null : reader.GetInt32(ordinals[18]), // dm_type
            RawCommand = reader.IsDBNull(ordinals[19]) ? null : reader.GetString(ordinals[19]), // raw_command
            UlLevel = reader.IsDBNull(ordinals[20]) ? null : reader.GetInt32(ordinals[20]), // ul_level
            WealthLevel = reader.IsDBNull(ordinals[21]) ? null : reader.GetInt32(ordinals[21]), // wealth_level
            MedalAnchor = reader.IsDBNull(ordinals[22]) ? null : reader.GetString(ordinals[22]), // medal_anchor
            MedalRoomId = reader.IsDBNull(ordinals[23]) ? null : reader.GetInt32(ordinals[23]), // medal_room_id
            MedalGuardLevel = reader.IsDBNull(ordinals[24]) ? null : reader.GetInt32(ordinals[24]), // medal_guard_level
            MedalIsLight = reader.IsDBNull(ordinals[25]) ? null : reader.GetInt32(ordinals[25]) == 1, // medal_is_light
            MedalAnchorUid = reader.IsDBNull(ordinals[26]) ? null : (long?)reader.GetInt64(ordinals[26]), // medal_anchor_uid
            MessageId = reader.IsDBNull(ordinals[27]) ? null : reader.GetString(ordinals[27]), // message_id
            Sender = new Sender
            {
                Name = reader.GetString(ordinals[2]), // user
                Uid = reader.GetString(ordinals[3]) // uid
            }
        };
    }
}
