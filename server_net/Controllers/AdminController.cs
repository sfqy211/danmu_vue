using Danmu.Server.Data;
using Danmu.Server.Filters;
using Danmu.Server.Models;
using Danmu.Server.Models.Dtos;
using Danmu.Server.Services;
using Danmu.Server.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Danmu.Server.Controllers;

[ApiController]
[Route("api/admin")]
[TypeFilter(typeof(AdminAuthAttribute))]
public class AdminController : ControllerBase
{
    private readonly DanmuContext _db;
    private readonly ProcessManager _pm;
    private readonly ILogger<AdminController> _logger;
    private readonly BilibiliService _bilibili;
    private readonly DanmakuService _danmakuService;
    private readonly BiliAccountService _accountService;
    private readonly RedisService _redis;
    private readonly LiveStatusService _liveStatusService;
    private readonly HealthCheckService _healthCheckService;
    private readonly ChangelogService _changelogService;
    private readonly LogService _logService;
    private readonly SessionDbService _sessionDb;
    private readonly ApiResponseCache _apiCache;
    private readonly string _danmakuDir;

    public AdminController(DanmuContext db, ProcessManager pm, BilibiliService bilibili, DanmakuService danmakuService, BiliAccountService accountService, RedisService redis, LiveStatusService liveStatusService, HealthCheckService healthCheckService, ChangelogService changelogService, LogService logService, SessionDbService sessionDb, ApiResponseCache apiCache, ILogger<AdminController> logger)
    {
        _db = db;
        _pm = pm;
        _bilibili = bilibili;
        _danmakuService = danmakuService;
        _accountService = accountService;
        _redis = redis;
        _liveStatusService = liveStatusService;
        _healthCheckService = healthCheckService;
        _changelogService = changelogService;
        _logService = logService;
        _sessionDb = sessionDb;
        _apiCache = apiCache;
        _logger = logger;
        _danmakuDir = Environment.GetEnvironmentVariable("DANMAKU_DIR")
                      ?? Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../server/data/danmaku"));
    }

    [HttpGet("health-check")]
    public IActionResult GetHealthCheckReport()
    {
        return Ok(_healthCheckService.GetLatestReport());
    }

    [HttpGet("rooms")]
    public async Task<IActionResult> GetRooms()
    {
        var rooms = await _db.Rooms.ToListAsync();
        var processes = _pm.GetProcesses();
        var activeSessions = await _db.Sessions
            .Where(s => s.EndTime == null || s.EndTime == 0)
            .ToListAsync();
        var sessionMap = activeSessions
            .GroupBy(s => s.RoomId ?? s.Uid ?? string.Empty)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.StartTime).First());
        var results = new List<AdminRoomListItemDto>();

        foreach (var room in rooms)
        {
            var proc = processes.FirstOrDefault(p => p.Uid == (room.Uid ?? ""));
            var roomIdText = room.RoomId.ToString();
            sessionMap.TryGetValue(roomIdText, out var activeSession);
            if (activeSession == null && !string.IsNullOrWhiteSpace(room.Uid))
            {
                sessionMap.TryGetValue(room.Uid, out activeSession);
            }

            long? liveStartTime = room.LastLiveTime > 0 ? room.LastLiveTime : null;
            long? recordingStartTime = activeSession?.StartTime;
            if (activeSession?.FilePath?.StartsWith("redis:", StringComparison.OrdinalIgnoreCase) == true)
            {
                var sessionKey = activeSession.FilePath.Substring(6);
                var meta = await _redis.GetMetadataAsync(sessionKey + ":meta");
                if (meta.TryGetValue("recording_start_time", out var recordingStartText) && long.TryParse(recordingStartText, out var parsedRecordingStart) && parsedRecordingStart > 0)
                {
                    recordingStartTime = parsedRecordingStart;
                }
            }

            // Layer 1: only trust recorder live status when recorder is actually online
            // Layer 2: fallback to cached live status from LiveStatusService otherwise
            var realLiveStatus = 0;
            long? realLiveStartTime = liveStartTime;

            if (proc != null && proc.Status == "online")
            {
                realLiveStatus = proc.LiveStatus;
                realLiveStartTime = proc.LiveStartTime ?? liveStartTime;
            }
            else
            {
                var cached = await _liveStatusService.GetCachedStatusAsync(room.RoomId);
                if (cached != null)
                {
                    realLiveStatus = cached.LiveStatus;
                    if (cached.LiveStartTime.HasValue)
                        realLiveStartTime = cached.LiveStartTime.Value;
                }
            }

            var processStatus = proc?.Status;
            if (processStatus == null && room.AutoRecord == 1)
            {
                processStatus = "monitoring";
            }

            results.Add(new AdminRoomListItemDto
            {
                Id = room.Id,
                RoomId = room.RoomId,
                Name = room.Name,
                Uid = room.Uid,
                AutoRecord = room.AutoRecord,
                ProcessStatus = processStatus ?? "stopped",
                ProcessUptime = proc?.Uptime ?? "0s",
                ProcessStartTime = TimeUtils.ToUnixMilliseconds(proc?.StartTime),
                RecordingStartTime = recordingStartTime,
                LiveStatus = realLiveStatus,
                LiveStartTime = realLiveStartTime,
                Pid = proc?.Pid,
                AccountUid = proc?.AccountUid,
                Remark = room.Remark,
                PlaylistUrl = room.PlaylistUrl,
                ThemeConfig = room.ThemeConfig,
                RecommendConfig = room.RecommendConfig
            });
        }

        return Ok(results);
    }

    [HttpPost("rooms")]
    public async Task<IActionResult> AddRoom([FromBody] RoomDto dto)
    {
        _logger.LogInformation($"AddRoom called: Uid={dto.Uid}, Remark={dto.Remark}");
        try
        {
            long roomId = 0;
            string name = "";
            string uidStr = dto.Uid ?? string.Empty;
            long uid = 0;

            if (string.IsNullOrEmpty(uidStr) || !long.TryParse(uidStr, out uid) || uid <= 0)
            {
                return BadRequest(new { error = "必须提供有效的 UID" });
            }

            var (fetchedRoomId, fetchedName) = await _bilibili.GetRoomInfoByUidAsync(uid);
            if (fetchedRoomId > 0)
            {
                roomId = fetchedRoomId;
                name = fetchedName;
                _logger.LogInformation($"Resolved room from UID {uid}: RoomId={roomId}, Name={name}");
            }
            else
            {
                return BadRequest(new { error = $"无法找到 UID {uid} 对应的直播间" });
            }

            if (string.IsNullOrEmpty(name)) name = "Unknown";

            // Resolve real room ID if it's a short ID (double check)
            var realRoomId = await _bilibili.GetRealRoomIdAsync(roomId);
            if (realRoomId <= 0) realRoomId = roomId;

            var existing = await _db.Rooms.FirstOrDefaultAsync(r => r.Uid == uid.ToString());
            if (existing != null)
            {
                return BadRequest(new { error = "主播已存在 (UID: " + uid + ")" });
            }

            var (themeOk, normalizedTheme, themeErr) = NormalizeThemeConfig(dto.ThemeConfig);
            if (!themeOk)
            {
                return BadRequest(new { error = themeErr });
            }

            var (recOk, normalizedRec, recErr) = NormalizeRecommendConfig(dto.RecommendConfig);
            if (!recOk)
            {
                return BadRequest(new { error = recErr });
            }

            var room = new Room
            {
                RoomId = realRoomId,
                Name = name,
                Uid = uid.ToString(),
                Remark = dto.Remark,
                PlaylistUrl = string.IsNullOrWhiteSpace(dto.PlaylistUrl) ? null : dto.PlaylistUrl.Trim(),
                ThemeConfig = normalizedTheme,
                RecommendConfig = normalizedRec,
                AutoRecord = 1
            };

            _db.Rooms.Add(room);
            await _db.SaveChangesAsync();

            // Start Process
            await _pm.StartRecorder(room.RoomId, room.Name);
            _apiCache.InvalidateVups();

            return Ok(new { success = true, realRoomId = realRoomId, name = name });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to add room or start recorder");
            return StatusCode(500, new { error = ex.Message, details = ex.ToString() });
        }
    }

    [HttpDelete("rooms/{id}")]
    public async Task<IActionResult> DeleteRoom(int id)
    {
        var room = await _db.Rooms.FindAsync(id);
        if (room == null) return NotFound(new { error = "Room not found" });

        // Stop process first
        await _pm.StopRecorder(room.RoomId);

        _db.Rooms.Remove(room);
        await _db.SaveChangesAsync();
        _apiCache.InvalidateVups();

        return Ok(new { success = true });
    }

    [HttpPut("rooms/{id}")]
    public async Task<IActionResult> UpdateRoom(int id, [FromBody] RoomDto dto)
    {
        var room = await _db.Rooms.FindAsync(id);
        if (room == null) return NotFound(new { error = "Room not found" });

        if (dto.Remark != null)
        {
            room.Remark = string.IsNullOrWhiteSpace(dto.Remark) ? null : dto.Remark;
        }

        if (dto.PlaylistUrl != null)
        {
            room.PlaylistUrl = string.IsNullOrWhiteSpace(dto.PlaylistUrl) ? null : dto.PlaylistUrl.Trim();
        }

        if (dto.ThemeConfig != null)
        {
            var (themeOk, normalizedTheme, themeErr) = NormalizeThemeConfig(dto.ThemeConfig);
            if (!themeOk) return BadRequest(new { error = themeErr });
            room.ThemeConfig = normalizedTheme;
        }

        if (dto.RecommendConfig != null)
        {
            var (recOk, normalizedRec, recErr) = NormalizeRecommendConfig(dto.RecommendConfig);
            if (!recOk) return BadRequest(new { error = recErr });
            room.RecommendConfig = normalizedRec;
        }

        // If Name or Uid update is needed, handle it here.
        // For now, only Remark is explicitly requested.

        await _db.SaveChangesAsync();
        _apiCache.InvalidateVups();
        return Ok(new { success = true });
    }

    private static (bool Ok, string? Normalized, string? Error) NormalizeThemeConfig(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return (true, null, null);
        var trimmed = raw.Trim();
        if (trimmed.Length > 4096) return (false, null, "主题配置内容过长");
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (false, null, "主题配置必须是 JSON 对象");
            }
            if (!doc.RootElement.EnumerateObject().Any())
            {
                return (true, null, null);
            }
            return (true, trimmed, null);
        }
        catch (JsonException)
        {
            return (false, null, "主题配置 JSON 格式无效");
        }
    }

    private static readonly HashSet<string> ValidRecommendTiers = new(StringComparer.Ordinal) { "SSR", "SR", "R" };
    private static readonly (string Key, string DefaultLabel)[] DefaultRecommendDimensions =
    {
        ("vocals", "歌力"),
        ("timbre", "音色"),
        ("chatting", "杂谈"),
        ("singRatio", "唱歌占比"),
        ("attitude", "态度"),
        ("potential", "虚拟感")
    };

    private static (bool Ok, string? Normalized, string? Error) NormalizeRecommendConfig(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return (true, null, null);
        var trimmed = raw.Trim();
        if (trimmed.Length > 8192) return (false, null, "当季推荐配置内容过长");
        try
        {
            using var doc = JsonDocument.Parse(trimmed);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (false, null, "当季推荐配置必须是 JSON 对象");
            }

            var root = doc.RootElement;
            string? tier = null;
            if (root.TryGetProperty("tier", out var tierProp) && tierProp.ValueKind == JsonValueKind.String)
            {
                var t = tierProp.GetString()?.Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(t))
                {
                    if (!ValidRecommendTiers.Contains(t))
                        return (false, null, "推荐等级必须是 SSR、SR、R 或留空");
                    tier = t;
                }
            }

            var dimensions = new List<Dictionary<string, object>>();
            if (root.TryGetProperty("dimensions", out var dimsProp) && dimsProp.ValueKind == JsonValueKind.Array)
            {
                var arr = dimsProp.EnumerateArray().ToList();
                if (arr.Count != DefaultRecommendDimensions.Length)
                    return (false, null, "六维配置必须包含 6 个维度");

                for (int i = 0; i < DefaultRecommendDimensions.Length; i++)
                {
                    var item = arr[i];
                    if (item.ValueKind != JsonValueKind.Object)
                        return (false, null, $"第 {i + 1} 个维度格式无效");

                    var label = DefaultRecommendDimensions[i].DefaultLabel;
                    if (item.TryGetProperty("label", out var labelProp) && labelProp.ValueKind == JsonValueKind.String)
                    {
                        var l = labelProp.GetString()?.Trim();
                        if (!string.IsNullOrEmpty(l))
                        {
                            if (l.Length > 10)
                                return (false, null, $"维度名称「{l}」不能超过 10 个字");
                            label = l;
                        }
                    }

                    double value = 0;
                    if (item.TryGetProperty("value", out var valProp) && valProp.ValueKind == JsonValueKind.Number)
                    {
                        var v = valProp.GetDouble();
                        if (double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 5)
                            return (false, null, $"六维数值「{label}」必须在 0 到 5 之间");
                        value = Math.Round(v, 2);
                    }

                    dimensions.Add(new Dictionary<string, object>
                    {
                        ["label"] = label,
                        ["value"] = value
                    });
                }
            }
            else if (root.TryGetProperty("stats", out var statsProp) && statsProp.ValueKind == JsonValueKind.Object)
            {
                // 向后兼容旧版固定 key 的 stats 结构
                foreach (var (key, defaultLabel) in DefaultRecommendDimensions)
                {
                    double value = 0;
                    if (statsProp.TryGetProperty(key, out var valProp) && valProp.ValueKind == JsonValueKind.Number)
                    {
                        var v = valProp.GetDouble();
                        if (double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 5)
                            return (false, null, $"六维数值 {key} 必须在 0 到 5 之间");
                        value = Math.Round(v, 2);
                    }
                    dimensions.Add(new Dictionary<string, object>
                    {
                        ["label"] = defaultLabel,
                        ["value"] = value
                    });
                }
            }

            string? description = null;
            if (root.TryGetProperty("description", out var descProp) && descProp.ValueKind == JsonValueKind.String)
            {
                var d = descProp.GetString()?.Replace("\r\n", "\n").Trim();
                if (!string.IsNullOrEmpty(d))
                {
                    if (d.Length > 2000) return (false, null, "推荐介绍文字不能超过 2000 字");
                    description = d;
                }
            }

            var hasMeaningfulDims = dimensions.Count == DefaultRecommendDimensions.Length &&
                dimensions.Select((d, idx) =>
                    (double)d["value"] > 0 ||
                    !string.Equals((string)d["label"], DefaultRecommendDimensions[idx].DefaultLabel, StringComparison.Ordinal)
                ).Any(x => x);

            if (tier == null && !hasMeaningfulDims && description == null)
            {
                return (true, null, null);
            }

            var payload = new Dictionary<string, object>();
            if (tier != null) payload["tier"] = tier;
            if (dimensions.Count == DefaultRecommendDimensions.Length && (hasMeaningfulDims || tier != null))
            {
                payload["dimensions"] = dimensions;
            }
            if (description != null) payload["description"] = description;

            return (true, JsonSerializer.Serialize(payload), null);
        }
        catch (JsonException)
        {
            return (false, null, "当季推荐配置 JSON 格式无效");
        }
    }

    [HttpPost("process/start")]
    public async Task<IActionResult> StartProcess([FromBody] JsonElement body)
    {
        if (body.TryGetProperty("roomId", out var idProp))
        {
            long roomId = 0;
            if (idProp.ValueKind == JsonValueKind.Number) roomId = idProp.GetInt64();
            else if (idProp.ValueKind == JsonValueKind.String) long.TryParse(idProp.GetString(), out roomId);
            
            var room = await _db.Rooms.FirstOrDefaultAsync(r => r.RoomId == roomId);
            if (room == null) return NotFound(new { error = "Room not found" });

            await _pm.StartRecorder(room.RoomId, room.Name);
            return Ok(new { success = true });
        }
        return BadRequest(new { error = "Missing roomId" });
    }

    [HttpPost("process/stop")]
    public async Task<IActionResult> StopProcess([FromBody] JsonElement body)
    {
        if (body.TryGetProperty("roomId", out var idProp))
        {
            long roomId = 0;
            if (idProp.ValueKind == JsonValueKind.Number) roomId = idProp.GetInt64();
            else if (idProp.ValueKind == JsonValueKind.String) long.TryParse(idProp.GetString(), out roomId);

            var room = await _db.Rooms.FirstOrDefaultAsync(r => r.RoomId == roomId);
            if (room == null) return NotFound(new { error = "Room not found" });

            await _pm.StopRecorder(room.RoomId);
            return Ok(new { success = true });
        }
        return BadRequest(new { error = "Missing roomId" });
    }

    [HttpPost("rooms/{id}/restart")]
    public async Task<IActionResult> RestartRoom(int id)
    {
        var room = await _db.Rooms.FindAsync(id);
        if (room == null) return NotFound(new { error = "Room not found" });

        // Stop
        await _pm.StopRecorder(room.RoomId);
        
        // Wait a bit
        await Task.Delay(1000); 
        
        // Start
        try
        {
            await _pm.StartRecorder(room.RoomId, room.Name);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to restart recorder");
            return StatusCode(500, new { error = ex.Message });
        }
        
        return Ok(new { success = true });
    }

    [HttpPost("rooms/{id}/toggle-monitor")]
    public async Task<IActionResult> ToggleMonitor(int id, [FromBody] JsonElement body)
    {
        var room = await _db.Rooms.FindAsync(id);
        if (room == null) return NotFound(new { error = "Room not found" });

        if (body.TryGetProperty("autoRecord", out var autoRecordProp))
        {
            // Robust parsing of boolean or number
            bool isEnabled = false;
            if (autoRecordProp.ValueKind == JsonValueKind.True) isEnabled = true;
            else if (autoRecordProp.ValueKind == JsonValueKind.False) isEnabled = false;
            else if (autoRecordProp.ValueKind == JsonValueKind.Number) isEnabled = autoRecordProp.GetInt32() != 0;

            room.AutoRecord = isEnabled ? 1 : 0;
            
            _logger.LogInformation($"Toggling monitor for {room.Name}: {isEnabled} (ID: {id})");
            
            await _db.SaveChangesAsync();
            _apiCache.InvalidateVups();

            // Perform action based on the NEW state in DB
            if (room.AutoRecord == 0)
            {
                await _pm.StopRecorder(room.RoomId);
                _logger.LogInformation($"Stopped recorder for {room.Name}");
            }
            else
            {
                await _pm.StartRecorder(room.RoomId, room.Name);
                _logger.LogInformation($"Started recorder for {room.Name}");
            }

            return Ok(new { success = true, autoRecord = room.AutoRecord });
        }
        return BadRequest(new { error = "Missing autoRecord" });
    }

    [HttpPost("init-db")]
    public async Task<IActionResult> InitDb()
    {
        await _db.Database.EnsureCreatedAsync();
        return Ok(new { message = "数据库初始化成功" });
    }

    [HttpPost("scan")]
    public IActionResult Scan()
    {
        return Ok(new { message = "扫描任务已在后台启动 (Watcher active)" });
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> GetSessions([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = "", [FromQuery] string? userName = null, [FromQuery] string? roomId = null)
    {
        var query = _db.Sessions.AsQueryable();

        if (!string.IsNullOrEmpty(userName))
        {
            var lower = userName.ToLower();
            query = query.Where(s => s.UserName != null && s.UserName.ToLower().Contains(lower));
        }

        if (!string.IsNullOrEmpty(roomId))
        {
            query = query.Where(s => s.RoomId == roomId);
        }

        if (!string.IsNullOrEmpty(search))
        {
            var lower = search.ToLower();
            query = query.Where(s =>
                (s.Title != null && s.Title.ToLower().Contains(lower)) ||
                (s.UserName != null && s.UserName.ToLower().Contains(lower)) ||
                (s.RoomId != null && s.RoomId.ToLower().Contains(lower)));
        }

        var total = await query.CountAsync();

        var list = await query
            .OrderByDescending(s => s.StartTime)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(s => new
            {
                s.Id,
                s.Uid,
                s.RoomId,
                s.Title,
                s.UserName,
                s.StartTime,
                s.EndTime,
                s.FilePath
            })
            .ToListAsync();

        return Ok(new
        {
            list,
            total,
            page,
            pageSize
        });
    }

    [HttpPost("sessions")]
    public async Task<IActionResult> AddSession([FromBody] SessionDto dto)
    {
        if (dto == null) return BadRequest(new { error = "Invalid payload" });

        var session = new Session
        {
            RoomId = dto.RoomId,
            Uid = dto.Uid,
            Title = dto.Title,
            UserName = dto.UserName,
            StartTime = dto.StartTime ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            EndTime = dto.EndTime,
            FilePath = dto.FilePath,
            SummaryJson = dto.SummaryJson,
            GiftSummaryJson = dto.GiftSummaryJson,
            CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
        };

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        _apiCache.InvalidateSessions();

        return Ok(new { success = true, id = session.Id });
    }

    [HttpPost("sessions/upload-xml")]
    [RequestSizeLimit(512 * 1024 * 1024)]
    public async Task<IActionResult> UploadSessionXml([FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { error = "请选择要上传的 XML 文件" });
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".xml", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "仅支持上传 .xml 文件" });
        }

        var tempDir = Path.Combine(Path.GetTempPath(), "danmu-session-imports");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, $"{Guid.NewGuid():N}.xml");

        try
        {
            await using (var stream = System.IO.File.Create(tempPath))
            {
                await file.CopyToAsync(stream);
            }

            var session = await _danmakuService.ImportLegacyXmlToSqliteAsync(tempPath);
            if (session == null)
            {
                return BadRequest(new { error = "XML 解析或转换失败" });
            }
            _apiCache.InvalidateSessions();
            _apiCache.InvalidateSummary(session.Id);

            return Ok(new
            {
                success = true,
                id = session.Id,
                session = new
                {
                    session.Id,
                    session.Uid,
                    session.RoomId,
                    session.Title,
                    session.UserName,
                    session.StartTime,
                    session.EndTime,
                    session.FilePath
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload and import session XML file {FileName}", file.FileName);
            return StatusCode(500, new { error = "上传导入失败: " + ex.Message });
        }
        finally
        {
            try
            {
                if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete temp upload file {TempPath}", tempPath);
            }
        }
    }

    [HttpPost("sessions/{id}/replace-xml")]
    [RequestSizeLimit(512 * 1024 * 1024)]
    public async Task<IActionResult> ReplaceSessionXml(int id, [FromForm] IFormFile file)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(new { error = "请选择要上传的 XML 文件" });
        }

        if (!string.Equals(Path.GetExtension(file.FileName), ".xml", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "仅支持上传 .xml 文件" });
        }

        var session = await _db.Sessions.FindAsync(id);
        if (session == null)
        {
            return NotFound(new { error = "Session not found" });
        }

        if (string.IsNullOrWhiteSpace(session.FilePath) || session.FilePath.StartsWith("redis:", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new { error = "当前直播回放不是本地文件，无法替换" });
        }

        // 备份原 SQLite 文件（或旧 JSONL 文件）路径信息，失败时回滚
        var oldFilePath = session.FilePath;
        var oldUid = session.Uid;
        var oldStartTime = session.StartTime;

        var tempDir = Path.Combine(Path.GetTempPath(), "danmu-session-imports");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, $"{Guid.NewGuid():N}.xml");

        try
        {
            await using (var stream = System.IO.File.Create(tempPath))
            {
                await file.CopyToAsync(stream);
            }

            // 导入为新的 SQLite 文件（若 uid/startTime 一致则覆盖原 .db）
            var imported = await _danmakuService.ImportLegacyXmlToSqliteAsync(tempPath, oldUid, oldStartTime);
            if (imported == null)
            {
                throw new InvalidOperationException("XML 解析或转换失败");
            }

            // 若旧路径是本地文件且与新 SQLite 路径不同，清理旧文件
            if (!string.IsNullOrEmpty(oldFilePath)
                && !oldFilePath.StartsWith("redis:", StringComparison.OrdinalIgnoreCase)
                && !oldFilePath.StartsWith("sqlite:", StringComparison.OrdinalIgnoreCase)
                && oldFilePath != imported.FilePath)
            {
                var oldFullPath = ResolveSessionFilePath(session);
                if (!string.IsNullOrEmpty(oldFullPath) && System.IO.File.Exists(oldFullPath))
                {
                    try { System.IO.File.Delete(oldFullPath); }
                    catch (Exception ex) { _logger.LogWarning(ex, "Failed to delete old local file {Path}", oldFullPath); }
                }
            }

            _apiCache.InvalidateSessions();
            _apiCache.InvalidateSummary(id);
            _apiCache.InvalidateSummary(imported.Id);

            return Ok(new
            {
                success = true,
                id = imported.Id,
                session = new
                {
                    imported.Id,
                    imported.Uid,
                    imported.RoomId,
                    imported.Title,
                    imported.UserName,
                    imported.StartTime,
                    imported.EndTime,
                    imported.FilePath
                }
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to replace session XML for session {SessionId}", id);
            return StatusCode(500, new { error = "替换导入失败: " + ex.Message });
        }
        finally
        {
            try
            {
                if (System.IO.File.Exists(tempPath)) System.IO.File.Delete(tempPath);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to delete temp upload file {TempPath}", tempPath);
            }
        }
    }

    [HttpPost("sessions/recalculate")]
    public async Task<IActionResult> RecalculateSessions([FromBody] RecalculateSessionsDto dto)
    {
        if (dto == null || dto.SessionIds == null || dto.SessionIds.Count == 0)
        {
            return BadRequest(new { error = "Missing sessionIds" });
        }

        var targetIds = dto.SessionIds.Where(id => id > 0).Distinct().ToList();
        if (targetIds.Count == 0) return BadRequest(new { error = "Invalid sessionIds" });

        var sessions = await _db.Sessions.Where(s => targetIds.Contains(s.Id)).ToListAsync();
        var sessionMap = sessions.ToDictionary(s => s.Id, s => s);

        var successIds = new List<int>();
        var skippedIds = new List<int>();
        var failedIds = new List<int>();

        foreach (var id in targetIds)
        {
            if (!sessionMap.TryGetValue(id, out var session) || session == null)
            {
                failedIds.Add(id);
                continue;
            }

            if (string.IsNullOrEmpty(session.FilePath) || session.FilePath.StartsWith("redis:"))
            {
                skippedIds.Add(id);
                continue;
            }

            try
            {
                // 只支持 SQLite 场次库；旧 JSONL/XML 归档已全部迁移
                AnalysisResult? result = null;
                if (session.FilePath.StartsWith("sqlite:", StringComparison.Ordinal))
                {
                    result = await _danmakuService.ProcessSqliteSessionAsync(session.FilePath);
                }

                if (result == null)
                {
                    failedIds.Add(id);
                }
                else
                {
                    successIds.Add(id);
                    _apiCache.InvalidateSummary(id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to recalculate session {SessionId}", id);
                failedIds.Add(id);
            }
        }

        return Ok(new
        {
            successCount = successIds.Count,
            skippedCount = skippedIds.Count,
            failedCount = failedIds.Count,
            successIds,
            skippedIds,
            failedIds
        });
    }

    [HttpPut("sessions/{id}")]
    public async Task<IActionResult> UpdateSession(int id, [FromBody] SessionDto dto)
    {
        var session = await _db.Sessions.FindAsync(id);
        if (session == null) return NotFound(new { error = "Session not found" });

        session.RoomId = dto.RoomId ?? session.RoomId;
        session.Uid = dto.Uid ?? session.Uid;
        session.Title = dto.Title ?? session.Title;
        session.UserName = dto.UserName ?? session.UserName;
        if (dto.StartTime.HasValue) session.StartTime = dto.StartTime;
        if (dto.EndTime.HasValue) session.EndTime = dto.EndTime;
        if (dto.FilePath != null) session.FilePath = dto.FilePath;
        if (dto.SummaryJson != null) session.SummaryJson = dto.SummaryJson;
        if (dto.GiftSummaryJson != null) session.GiftSummaryJson = dto.GiftSummaryJson;

        await _db.SaveChangesAsync();
        _apiCache.InvalidateSessions();
        _apiCache.InvalidateSummary(id);
        return Ok(new { success = true });
    }

    [HttpDelete("sessions/{id}")]
    public async Task<IActionResult> DeleteSession(int id)
    {
        var session = await _db.Sessions.FindAsync(id);
        if (session == null) return NotFound(new { error = "Session not found" });

        var filePath = session.FilePath;

        var requests = _db.SongRequests.Where(r => r.SessionId == id);
        _db.SongRequests.RemoveRange(requests);
        _db.Sessions.Remove(session);
        await _db.SaveChangesAsync();
        _apiCache.InvalidateSessions();
        _apiCache.InvalidateSummary(id);

        if (!string.IsNullOrEmpty(filePath))
        {
            if (filePath.StartsWith("sqlite:", StringComparison.Ordinal))
            {
                _sessionDb.DeleteDbFile(filePath);
            }
            else if (!filePath.StartsWith("redis:", StringComparison.Ordinal))
            {
                // 旧本地文件（历史遗留）
                var fullPath = ResolveSessionFilePath(session);
                if (!string.IsNullOrEmpty(fullPath))
                {
                    try
                    {
                        if (System.IO.File.Exists(fullPath))
                        {
                            System.IO.File.Delete(fullPath);
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Failed to delete danmaku file: {FullPath}", fullPath);
                    }
                }
            }
        }

        return Ok(new { success = true });
    }

    private string? ResolveSessionFilePath(Session session)
    {
        if (session == null || string.IsNullOrEmpty(session.FilePath)) return null;

        var fullPath = Path.Combine(_danmakuDir, session.FilePath);
        if (System.IO.File.Exists(fullPath)) return fullPath;

        var basename = Path.GetFileName(session.FilePath);
        if (!string.IsNullOrEmpty(session.Uid))
        {
            var uidPath = Path.Combine(_danmakuDir, session.Uid, basename);
            if (System.IO.File.Exists(uidPath)) return uidPath;
        }

        if (!string.IsNullOrEmpty(session.RoomId))
        {
            var roomPath = Path.Combine(_danmakuDir, session.RoomId, basename);
            if (System.IO.File.Exists(roomPath)) return roomPath;
        }

        var rootPath = Path.Combine(_danmakuDir, basename);
        if (System.IO.File.Exists(rootPath)) return rootPath;

        return fullPath;
    }

    // ─── Changelog Endpoints ──────────────────────────────────────────

    [HttpGet("changelog")]
    public async Task<IActionResult> GetAdminChangelog()
    {
        var entries = await _changelogService.GetAllAsync();
        return Ok(entries);
    }

    [HttpPost("changelog")]
    public async Task<IActionResult> AddChangelog([FromBody] ChangelogDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Version) || string.IsNullOrWhiteSpace(dto.Content))
            return BadRequest(new { message = "Version and content are required" });

        var entry = await _changelogService.AddAsync(dto.Version, dto.Date, dto.Content);
        return Ok(entry);
    }

    [HttpPut("changelog/{id}")]
    public async Task<IActionResult> UpdateChangelog(int id, [FromBody] ChangelogDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Version) || string.IsNullOrWhiteSpace(dto.Content))
            return BadRequest(new { message = "Version and content are required" });

        var entry = await _changelogService.UpdateAsync(id, dto.Version, dto.Date, dto.Content);
        if (entry == null) return NotFound(new { message = "Entry not found" });
        return Ok(entry);
    }

    [HttpDelete("changelog/{id}")]
    public async Task<IActionResult> DeleteChangelog(int id)
    {
        var deleted = await _changelogService.DeleteAsync(id);
        if (!deleted) return NotFound(new { message = "Entry not found" });
        return Ok(new { message = "Deleted" });
    }

    // ─── Log File Endpoints ─────────────────────────────────────────────

    [HttpGet("logs/files")]
    public IActionResult GetLogFiles()
    {
        var files = _logService.GetLogFiles();
        return Ok(files);
    }

    [HttpGet("logs/content")]
    public IActionResult GetLogContent([FromQuery] string? file, [FromQuery] int tail = 500)
    {
        var content = _logService.GetLogContent(file, tail);
        if (content == null) return NotFound(new { message = "Log file not found" });
        return Ok(new { content, file = content.FileName, size = content.Size, lines = content.Lines });
    }

    [HttpGet("logs/download")]
    public IActionResult DownloadLogFile([FromQuery] string file)
    {
        var filePath = _logService.GetLogFilePath(file);
        if (filePath == null) return NotFound(new { message = "Log file not found" });
        return PhysicalFile(filePath, "text/plain", file);
    }

    // ─── Ingest Node Endpoints ──────────────────────────────────────

    /// <summary>列出所有采集节点（不返回 Token）。</summary>
    [HttpGet("ingest-nodes")]
    public async Task<IActionResult> GetIngestNodes()
    {
        var nodes = await _db.IngestNodes.AsNoTracking().OrderByDescending(n => n.CreatedAt).ToListAsync();
        return Ok(nodes.Select(n => new
        {
            n.Id,
            n.NodeId,
            n.Name,
            n.IsEnabled,
            n.LastSeenAt,
            n.TotalEvents,
            n.CreatedAt
        }));
    }

    /// <summary>
    /// 创建采集节点。返回的 token 只在此次响应中出现一次，请立即保存。
    /// </summary>
    [HttpPost("ingest-nodes")]
    public async Task<IActionResult> CreateIngestNode([FromBody] CreateIngestNodeDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.NodeId))
        {
            return BadRequest(new { error = "nodeId is required" });
        }

        var exists = await _db.IngestNodes.AnyAsync(n => n.NodeId == dto.NodeId);
        if (exists)
        {
            return Conflict(new { error = $"nodeId '{dto.NodeId}' already exists" });
        }

        // 32 字节随机 Token，明文仅返回一次
        var token = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .Replace("+", "-").Replace("/", "_").TrimEnd('=');
        var hash = Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

        var node = new Danmu.Server.Models.IngestNode
        {
            NodeId = dto.NodeId.Trim(),
            Name = dto.Name,
            TokenHash = hash,
            IsEnabled = true,
            CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss")
        };
        _db.IngestNodes.Add(node);
        await _db.SaveChangesAsync();

        return Ok(new
        {
            node.Id,
            node.NodeId,
            node.Name,
            token,
            note = "请立即保存该 token，之后无法再次查看"
        });
    }

    /// <summary>
    /// 当前正在上报的节点会话（各节点实时状态）。
    ///
    /// 合并两个来源：
    /// - sessions：走 HTTP /api/ingest 上报的节点（原有语义）
    /// - runtimeNodes：走 danmakus-core WS 长连接的节点（含它持有的房间与连接容量）
    /// 前端「采集节点」页据此展示"谁在线、在录什么"。
    /// </summary>
    [HttpGet("ingest-uploads")]
    public IActionResult GetIngestUploads()
    {
        var ingest = HttpContext.RequestServices.GetRequiredService<Danmu.Server.Services.IngestService>();
        var registry = HttpContext.RequestServices
            .GetRequiredService<Danmu.Server.Services.Danmakus.DanmakusRuntimeRegistry>();

        return Ok(new
        {
            sessions = ingest.GetActiveUploads(),
            runtimeNodes = registry.Snapshot()
        });
    }

    /// <summary>启用/停用节点，或删除（删除后其上报立即失效）。</summary>
    [HttpPost("ingest-nodes/{id:int}/toggle")]
    public async Task<IActionResult> ToggleIngestNode(int id, [FromBody] JsonElement body)
    {
        var node = await _db.IngestNodes.FindAsync(id);
        if (node == null) return NotFound();
        if (body.TryGetProperty("isEnabled", out var enabled))
        {
            node.IsEnabled = enabled.GetBoolean();
            await _db.SaveChangesAsync();
        }
        return Ok(new { node.Id, node.IsEnabled });
    }

    [HttpDelete("ingest-nodes/{id:int}")]
    public async Task<IActionResult> DeleteIngestNode(int id)
    {
        var node = await _db.IngestNodes.FindAsync(id);
        if (node == null) return NotFound();
        _db.IngestNodes.Remove(node);
        await _db.SaveChangesAsync();
        return Ok(new { deleted = true });
    }

    // ─── BiliAccount Endpoints ──────────────────────────────────────

    [HttpGet("bili-accounts")]
    public async Task<IActionResult> GetBiliAccounts()
    {
        var list = await _accountService.GetAllAsync();
        var results = list.Select(a => new BiliAccountListItem
        {
            Uid = a.Uid,
            Name = a.Name,
            ExpiresAt = a.ExpiresAt.HasValue ? new DateTimeOffset(a.ExpiresAt.Value).ToUnixTimeMilliseconds() : null,
            IsActive = a.IsActive,
            IsEnabled = a.IsEnabled,
            CreatedAt = new DateTimeOffset(a.CreatedAt).ToUnixTimeMilliseconds()
        }).ToList();
        return Ok(results);
    }

    /// <summary>
    /// 诊断端点：返回各账号 cookie 的长度、关键字段是否存在、以及实时 nav 校验结果。
    /// 用于排查"生产环境降级为匿名鉴权导致用户名打码"这类问题。
    /// </summary>
    [HttpGet("bili-accounts/diagnose")]
    public async Task<IActionResult> DiagnoseBiliAccounts([FromQuery] long? testRoomId)
    {
        var list = await _accountService.GetAllAsync();
        var results = new List<object>();
        foreach (var a in list)
        {
            var cookie = BiliAccountService.BuildCookieString(a.CookieJson);
            var item = new Dictionary<string, object?>
            {
                ["uid"] = a.Uid,
                ["name"] = a.Name,
                ["isActive"] = a.IsActive,
                ["cookieLength"] = cookie?.Length ?? 0,
                ["hasSessData"] = cookie?.Contains("SESSDATA=", StringComparison.OrdinalIgnoreCase) == true,
                ["updatedAt"] = a.UpdatedAt.ToString("yyyy-MM-dd HH:mm:ss")
            };
            try
            {
                item["validate"] = await _accountService.ValidateCookieAsync(a.Uid) ? "ok" : "invalid";
            }
            catch (Exception ex)
            {
                item["validate"] = "error: " + ex.Message;
            }

            // 实时测试 getDanmuInfo（登录态）：决定能否用 login 鉴权的关键接口
            if (testRoomId is > 0 && cookie != null)
            {
                try
                {
                    var (token, host, _) = await _bilibili.GetDanmakuConfAsync(testRoomId.Value, cookie);
                    item["danmakuConf"] = string.IsNullOrWhiteSpace(token)
                        ? "empty-token"
                        : $"ok tokenLen={token.Length} host={host}";
                }
                catch (Exception ex)
                {
                    item["danmakuConf"] = "error: " + ex.Message;
                }
            }
            results.Add(item);
        }
        return Ok(results);
    }

    [HttpPost("bili-accounts/import-cookie")]
    public async Task<IActionResult> ImportCookie([FromBody] ImportCookieDto dto)
    {
        if (string.IsNullOrWhiteSpace(dto.Cookie))
            return BadRequest(new { message = "Cookie is required" });
        try
        {
            await _accountService.ImportFromCookieStringAsync(dto.Uid, dto.Cookie);
            return Ok(new { message = "Imported" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Import cookie failed");
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("bili-accounts/qrcode")]
    public async Task<IActionResult> StartQrLogin()
    {
        try
        {
            var (url, id) = await _accountService.StartTvLoginAsync();
            return Ok(new QrCodeLoginResponse { Url = url, Id = id });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Start QR login failed");
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpGet("bili-accounts/qrcode/poll")]
    public IActionResult PollQrLogin([FromQuery] string id)
    {
        var state = _accountService.GetLoginState(id);
        if (state == null)
            return BadRequest(new { message = "Login session not found" });
        return Ok(new QrCodePollResponse
        {
            Status = state.Status,
            FailReason = state.FailReason,
            Uid = state.Uid
        });
    }

    [HttpPost("bili-accounts/qrcode/cancel")]
    public IActionResult CancelQrLogin([FromBody] Dictionary<string, string> body)
    {
        if (!body.TryGetValue("id", out var id))
            return BadRequest(new { message = "id required" });
        _accountService.CancelLogin(id);
        return Ok(new { message = "Cancelled" });
    }

    /// <summary>将账号设为「全局默认账号」（同一时刻只有一个）。</summary>
    [HttpPost("bili-accounts/{uid:long}/activate")]
    public async Task<IActionResult> ActivateAccount(long uid)
    {
        try
        {
            await _accountService.SetActiveAsync(uid);
            return Ok(new { message = "Activated" });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    /// <summary>启用/停用账号（与「全局默认账号」独立，可多个同时启用）。</summary>
    [HttpPost("bili-accounts/{uid:long}/toggle-enabled")]
    public async Task<IActionResult> ToggleAccountEnabled(long uid, [FromBody] JsonElement body)
    {
        var enabled = body.TryGetProperty("isEnabled", out var v) && v.ValueKind == JsonValueKind.True;
        try
        {
            await _accountService.SetEnabledAsync(uid, enabled);
            return Ok(new { message = enabled ? "Enabled" : "Disabled", isEnabled = enabled });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("bili-accounts/{uid:long}/refresh-info")]
    public async Task<IActionResult> RefreshAccountInfo(long uid)
    {
        try
        {
            await _accountService.UpdateUserInfoAsync(uid);
            return Ok(new { message = "Refreshed" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Refresh info failed");
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpPost("bili-accounts/{uid:long}/refresh-auth")]
    public async Task<IActionResult> RefreshAccountAuth(long uid)
    {
        try
        {
            await _accountService.RefreshAuthAsync(uid);
            return Ok(new { message = "Auth refreshed" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Refresh auth failed");
            return StatusCode(500, new { message = ex.Message });
        }
    }

    [HttpDelete("bili-accounts/{uid:long}")]
    public async Task<IActionResult> DeleteAccount(long uid)
    {
        await _accountService.DeleteAsync(uid);
        return Ok(new { message = "Deleted" });
    }

    [HttpGet("bili-accounts/assignments")]
    public IActionResult GetAssignments()
    {
        var assignments = _accountService.GetRoomAssignments();
        var processes = _pm.GetProcesses();
        var activeUids = processes
            .Where(p => p.Status is "online" or "reconnecting")
            .Select(p => p.Uid)
            .ToHashSet();
        var rooms = _db.Rooms.AsNoTracking().ToList();

        var result = assignments
            .Where(kv => activeUids.Contains(kv.Key))
            .Select(kv =>
        {
            var roomUid = kv.Key;
            var accountUid = kv.Value;
            var proc = processes.FirstOrDefault(p => p.Uid == roomUid);
            var room = rooms.FirstOrDefault(r => r.Uid == roomUid);
            return new AssignmentItem
            {
                RoomUid = roomUid,
                RoomId = room?.RoomId ?? proc?.RoomId ?? 0,
                RoomName = room?.Remark ?? room?.Name ?? proc?.DisplayName ?? $"UID:{roomUid}",
                AccountUid = accountUid,
                IsRecording = proc != null && proc.Status is "online" or "reconnecting"
            };
        }).ToList();

        return Ok(result);
    }

    [HttpPost("bili-accounts/{targetUid:long}/reassign/{roomUid}")]
    public async Task<IActionResult> ReassignRoom(long targetUid, string roomUid)
    {
        var ok = await _accountService.ReassignRoomAsync(roomUid, targetUid);
        if (!ok)
            return BadRequest(new { message = "目标账户不存在或没有有效 Cookie" });
        return Ok(new { message = "已重新分配" });
    }

    [HttpGet("song-requests")]
    public async Task<IActionResult> GetSongRequests([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = "", [FromQuery] int? sessionId = null, [FromQuery] string? roomId = null, [FromQuery] string? userName = null)
    {
        var query = _db.SongRequests.AsQueryable();

        if (sessionId.HasValue) query = query.Where(r => r.SessionId == sessionId);
        if (!string.IsNullOrEmpty(roomId)) query = query.Where(r => r.RoomId == roomId);
        if (!string.IsNullOrEmpty(userName)) 
        {
            var lower = userName.ToLower();
            query = query.Where(r => r.UserName != null && r.UserName.ToLower().Contains(lower));
        }

        if (!string.IsNullOrEmpty(search))
        {
            var lower = search.ToLower();
            query = query.Where(r =>
                (r.SongName != null && r.SongName.ToLower().Contains(lower)) ||
                (r.UserName != null && r.UserName.ToLower().Contains(lower)) ||
                (r.Singer != null && r.Singer.ToLower().Contains(lower)));
        }

        var total = await query.CountAsync();

        var list = await query
            .OrderByDescending(r => r.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.SessionId,
                r.RoomId,
                r.UserName,
                r.Uid,
                r.SongName,
                r.Singer,
                r.CreatedAt
            })
            .ToListAsync();

        return Ok(new
        {
            list,
            total,
            page,
            pageSize
        });
    }

    [HttpPost("song-requests")]
    public async Task<IActionResult> AddSongRequest([FromBody] SongRequestDto dto)
    {
        if (dto == null) return BadRequest(new { error = "Invalid payload" });

        var request = new SongRequest
        {
            SessionId = dto.SessionId,
            RoomId = dto.RoomId,
            UserName = dto.UserName,
            Uid = dto.Uid,
            SongName = dto.SongName,
            Singer = dto.Singer,
            CreatedAt = dto.CreatedAt ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        };

        _db.SongRequests.Add(request);
        await _db.SaveChangesAsync();

        return Ok(new { success = true, id = request.Id });
    }

    [HttpPut("song-requests/{id}")]
    public async Task<IActionResult> UpdateSongRequest(int id, [FromBody] SongRequestDto dto)
    {
        var request = await _db.SongRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = "Song request not found" });

        if (dto.SessionId.HasValue) request.SessionId = dto.SessionId;
        if (dto.RoomId != null) request.RoomId = dto.RoomId;
        if (dto.UserName != null) request.UserName = dto.UserName;
        if (dto.Uid != null) request.Uid = dto.Uid;
        if (dto.SongName != null) request.SongName = dto.SongName;
        if (dto.Singer != null) request.Singer = dto.Singer;
        if (dto.CreatedAt.HasValue) request.CreatedAt = dto.CreatedAt;

        await _db.SaveChangesAsync();
        return Ok(new { success = true });
    }

    [HttpDelete("song-requests/{id}")]
    public async Task<IActionResult> DeleteSongRequest(int id)
    {
        var request = await _db.SongRequests.FindAsync(id);
        if (request == null) return NotFound(new { error = "Song request not found" });

        _db.SongRequests.Remove(request);
        await _db.SaveChangesAsync();

        return Ok(new { success = true });
    }
}

public class CreateIngestNodeDto
{
    /// <summary>节点标识，采集端配置里填同一个值。</summary>
    public string NodeId { get; set; } = "";
    public string? Name { get; set; }
}

public class RoomDto
{
    public long RoomId { get; set; }
    public required string Name { get; set; }
    public string? Uid { get; set; }
    public string? Remark { get; set; }
    public string? PlaylistUrl { get; set; }
    public string? ThemeConfig { get; set; }
    public string? RecommendConfig { get; set; }
}

public class SessionDto
{
    public string? RoomId { get; set; }
    public string? Uid { get; set; }
    public string? Title { get; set; }
    public string? UserName { get; set; }
    public long? StartTime { get; set; }
    public long? EndTime { get; set; }
    public string? FilePath { get; set; }
    public string? SummaryJson { get; set; }
    public string? GiftSummaryJson { get; set; }
}

public class RecalculateSessionsDto
{
    public List<int> SessionIds { get; set; } = new();
}

public class SongRequestDto
{
    public int? SessionId { get; set; }
    public string? RoomId { get; set; }
    public string? UserName { get; set; }
    public string? Uid { get; set; }
    public string? SongName { get; set; }
    public string? Singer { get; set; }
    public long? CreatedAt { get; set; }
}

// ─── BiliAccount DTOs ───────────────────────────────────────────────

public class BiliAccountListItem
{
    public long Uid { get; set; }
    public string? Name { get; set; }
    public long? ExpiresAt { get; set; }
    public bool IsActive { get; set; }
    /// <summary>是否启用（可多个同时启用，停用后不参与房间录制）</summary>
    public bool IsEnabled { get; set; }
    public long CreatedAt { get; set; }
}

public class ImportCookieDto
{
    public long Uid { get; set; }
    public string Cookie { get; set; } = "";
}

public class QrCodePollResponse
{
    public string Status { get; set; } = "scan";
    public string? FailReason { get; set; }
    public long? Uid { get; set; }
}

public class QrCodeLoginResponse
{
    public string Url { get; set; } = "";
    public string Id { get; set; } = "";
}

public class AssignmentItem
{
    [JsonPropertyName("room_uid")]
    public string RoomUid { get; set; } = "";

    [JsonPropertyName("room_id")]
    public long RoomId { get; set; }

    [JsonPropertyName("room_name")]
    public string? RoomName { get; set; }

    [JsonPropertyName("account_uid")]
    public long AccountUid { get; set; }

    [JsonPropertyName("is_recording")]
    public bool IsRecording { get; set; }
}

public class ChangelogDto
{
    public string Version { get; set; } = "";
    public DateTime Date { get; set; }
    public string Content { get; set; } = "";
}
