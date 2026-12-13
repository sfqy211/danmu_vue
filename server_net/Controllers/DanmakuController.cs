using Danmu.Server.Data;
using Danmu.Server.Models;
using Danmu.Server.Models.Dtos;
using Danmu.Server.Services;
using Danmu.Server.Utils;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace Danmu.Server.Controllers;

[ApiController]
[Route("api")]
public class DanmakuController : ControllerBase
{
    private readonly DanmuContext _db;
    private readonly DanmakuService _service;
    private readonly ProcessManager _pm;
    private readonly BilibiliService _bilibili;
    private readonly LiveStatusService _liveStatus;
    private readonly ApiResponseCache _apiCache;
    private readonly ILogger<DanmakuController> _logger;

    public DanmakuController(DanmuContext db, DanmakuService service, ProcessManager pm, BilibiliService bilibili, LiveStatusService liveStatus, ApiResponseCache apiCache, ILogger<DanmakuController> logger)
    {
        _db = db;
        _service = service;
        _pm = pm;
        _bilibili = bilibili;
        _liveStatus = liveStatus;
        _apiCache = apiCache;
        _logger = logger;
    }

    [HttpGet("health")]
    public IActionResult HealthCheck()
    {
        return Ok(new { status = "healthy", timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds() });
    }

    private static object MapVup(Room room, bool isLiving = false)
    {
        return new
        {
            id = room.Id,
            uid = room.Uid ?? string.Empty,
            name = room.Name ?? string.Empty,
            roomId = room.RoomId,
            autoRecord = room.AutoRecord,
            hasMonitor = room.AutoRecord == 1,
            playlistUrl = room.PlaylistUrl,
            themeConfig = room.ThemeConfig,
            recommendConfig = room.RecommendConfig,
            followers = room.Followers,
            guardNum = room.GuardNum,
            videoCount = room.VideoCount,
            lastLiveTime = room.LastLiveTime,
            isLiving
        };
    }

    [HttpGet("recorders/status")]
    public IActionResult GetRecorderStatus()
    {
        var processes = _pm.GetProcesses();
        var hasError = processes.Any(p => p.Status == "errored");

        return Ok(new RecorderStatusResponseDto
        {
            Status = hasError ? "error" : "success",
            Processes = processes.Select(p => new RecorderProcessDto
            {
                Uid = p.Uid,
                RoomId = p.RoomId,
                Name = p.Name,
                Status = p.Status,
                Id = p.Pid,
                Uptime = p.Uptime,
                StartTime = TimeUtils.ToUnixMilliseconds(p.StartTime),
                LiveStatus = p.LiveStatus,
                LiveStartTime = p.LiveStartTime,
                AccountUid = p.AccountUid
            }).ToList()
        });
    }

    [HttpGet("sessions")]
    public async Task<IActionResult> GetSessions([FromQuery] string? userName, [FromQuery] string? roomId, [FromQuery] long? startTime, [FromQuery] long? endTime)
    {
        // Cache Control
        Response.Headers["Cache-Control"] = "public, max-age=60, s-maxage=60";

        var cacheKey = $"{userName ?? ""}|{roomId ?? ""}|{startTime?.ToString() ?? ""}|{endTime?.ToString() ?? ""}";
        var sessions = await _apiCache.GetOrCreateSessionsAsync(cacheKey, async () =>
        {
            var query = _db.Sessions.AsNoTracking().AsQueryable();

            if (!string.IsNullOrEmpty(userName)) query = query.Where(s => s.UserName == userName);

            if (!string.IsNullOrEmpty(roomId))
            {
                if (long.TryParse(roomId, out long rid))
                {
                    var realRoomId = await _bilibili.GetRealRoomIdAsync(rid);
                    var realRoomIdStr = realRoomId.ToString();
                    query = query.Where(s => s.RoomId == roomId || s.RoomId == realRoomIdStr);
                }
                else
                {
                    query = query.Where(s => s.RoomId == roomId);
                }
            }

            if (startTime.HasValue) query = query.Where(s => s.StartTime >= startTime);
            if (endTime.HasValue) query = query.Where(s => s.EndTime <= endTime);

            var rawSessions = await query.OrderByDescending(s => s.StartTime)
                .Select(s => new { s.Id, s.Uid, s.RoomId, s.Title, s.UserName, s.StartTime, s.EndTime,
                                  s.NodeId, s.LiveStartTime, s.ProviderNodes })
                .ToListAsync();

            return rawSessions
                .GroupBy(s => new { s.Uid, s.RoomId, s.StartTime })
                .Select(g => g
                    .OrderByDescending(s => s.EndTime ?? 0)
                    .ThenByDescending(s => s.Id)
                    .First())
                .OrderByDescending(s => s.StartTime)
                .ToList();
        });

        return Ok(sessions);
    }

    [HttpGet("sessions/total")]
    public async Task<IActionResult> GetSessionsTotal([FromQuery] string? userName, [FromQuery] string? roomId)
    {
        var query = _db.Sessions.AsQueryable();
        if (!string.IsNullOrEmpty(userName)) query = query.Where(s => s.UserName == userName);
        
        if (!string.IsNullOrEmpty(roomId)) 
        {
            if (long.TryParse(roomId, out long rid))
            {
                var realRoomId = await _bilibili.GetRealRoomIdAsync(rid);
                var realRoomIdStr = realRoomId.ToString();
                query = query.Where(s => s.RoomId == roomId || s.RoomId == realRoomIdStr);
            }
            else
            {
                query = query.Where(s => s.RoomId == roomId);
            }
        }
        
        var rawSessions = await query
            .Select(s => new { s.Uid, s.RoomId, s.StartTime })
            .ToListAsync();

        var count = rawSessions
            .Select(s => new { s.Uid, s.RoomId, s.StartTime })
            .Distinct()
            .Count();
        return Ok(new { total = count });
    }

    [HttpGet("streamers")]
    public async Task<IActionResult> GetStreamers()
    {
        var streamers = await _db.Sessions
            .Where(s => !string.IsNullOrEmpty(s.UserName))
            .GroupBy(s => s.UserName)
            .Select(g => new { user_name = g.Key, uid = g.Max(s => s.Uid), room_id = g.Max(s => s.RoomId) })
            .OrderBy(x => x.user_name)
            .ToListAsync();

        return Ok(streamers);
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary([FromQuery] int id)
    {
        var session = _apiCache.GetSummary(id);
        if (session == null)
        {
            session = await _db.Sessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == id);
            if (session == null) return NotFound(new { error = "未找到该录制分析" });
            _apiCache.SetEndedSummary(id, session);
        }

        Response.Headers["Cache-Control"] = session.EndTime is > 0
            ? "public, max-age=86400"
            : "no-cache";
        return Ok(session);
    }

    [HttpGet("danmaku")]
    public async Task<IActionResult> GetDanmaku([FromQuery] int id, [FromQuery] DanmakuQuery query, [FromQuery] int page = 1, [FromQuery] int pageSize = 200,
        [FromQuery] bool excludeAvatar = false, [FromQuery] bool excludeWealthLevel = false, [FromQuery] bool excludeFanMedal = false)
    {
        try
        {
            if (query.From > query.To) return BadRequest(new { error = "时间范围无效" });
            var (result, isImmutable) = await _service.GetDanmakuPagedWithMetaAsync(id, page, pageSize, excludeAvatar, excludeWealthLevel, excludeFanMedal, query);
            Response.Headers["Cache-Control"] = isImmutable
                ? "public, max-age=86400"
                : "no-cache";
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting danmaku");
            return StatusCode(500, new { error = ex.Message });
        }
    }

    [HttpGet("song-requests")]
    public async Task<IActionResult> GetSongRequests([FromQuery] string? roomId, [FromQuery] int? id, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] string? search = "")
    {
        var query = _db.SongRequests.AsQueryable();

        if (!string.IsNullOrEmpty(roomId))
        {
            query = query.Where(r => r.RoomId == roomId);
        }
        else if (id.HasValue)
        {
            query = query.Where(r => r.SessionId == id);
        }
        else
        {
            return BadRequest(new { error = "无效的 ID 或 Room ID" });
        }

        if (!string.IsNullOrEmpty(search))
        {
            search = search.ToLower();
            query = query.Where(r => 
                (r.SongName != null && r.SongName.ToLower().Contains(search)) || 
                (r.UserName != null && r.UserName.ToLower().Contains(search)) ||
                (r.Singer != null && r.Singer.ToLower().Contains(search)));
        }

        var total = await query.CountAsync();
        
        // Include session info if querying by room_id
        // But EF Core join is complex with dynamic result.
        // For simplicity, I'll fetch SongRequests and if needed I could fetch Session info.
        // The Node version does a LEFT JOIN for room_id query.
        
        object list;

        if (!string.IsNullOrEmpty(roomId))
        {
             var rawList = await query.OrderByDescending(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Join(_db.Sessions, 
                      sr => sr.SessionId, 
                      s => s.Id, 
                      (sr, s) => new { 
                          sr.Id, sr.UserName, sr.Uid, sr.SongName, sr.Singer, sr.CreatedAt, 
                          session_id = s.Id,
                          session_title = s.Title,
                          session_start_time = s.StartTime 
                      })
                .ToListAsync();
             list = rawList;
        }
        else
        {
             var rawList = await query.OrderBy(r => r.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(sr => new { sr.Id, sr.UserName, sr.Uid, sr.SongName, sr.Singer, sr.CreatedAt })
                .ToListAsync();
             list = rawList;
        }

        return Ok(new
        {
            list,
            total,
            page,
            pageSize
        });
    }

    [HttpPost("analyze")]
    public async Task<IActionResult> Analyze([FromBody] JsonElement body)
    {
        if (!body.TryGetProperty("id", out var idProp)) return BadRequest(new { error = "Missing session ID" });
        
        // Mock
        await Task.Delay(2000);

        var mockAnalysis = @"
# 弹幕情感分析报告 (模拟数据)

## 核心观点
本次直播观众情绪高涨，主要集中在以下几个话题：
1. 对主播操作的赞赏 (60%)
2. 玩梗互动 (30%)
3. 其他讨论 (10%)

## 热门关键词
- 666
- 哈哈哈哈
- 强啊
- 这种事情见多了

*注：此功能为接口测试，尚未接入真实 AI 模型。*
";
        return Ok(new { analysis = mockAnalysis });
    }

    [HttpGet("vups")]
    public async Task<IActionResult> GetVups()
    {
        var results = await _apiCache.GetOrCreateVupsAsync(async () =>
        {
            var vups = await _db.Rooms
                .AsNoTracking()
                .OrderBy(r => r.Name ?? string.Empty)
                .ThenBy(r => r.Id)
                .ToListAsync();

            // 录制器已有的房间直接用录制器状态，其余并行查 LiveStatusService 缓存
            var recorderLiveRooms = _pm.GetProcesses()
                .Where(p => p.LiveStatus == 1)
                .Select(p => p.RoomId)
                .ToHashSet();

            var tasks = vups.Select(async room =>
            {
                if (recorderLiveRooms.Contains(room.RoomId))
                {
                    return MapVup(room, true);
                }
                var state = await _liveStatus.GetCachedStatusAsync(room.RoomId);
                return MapVup(room, state?.LiveStatus == 1);
            });

            return (await Task.WhenAll(tasks)).ToList();
        });

        Response.Headers["Cache-Control"] = "public, max-age=15";
        return Ok(results);
    }

    [HttpGet("vup/{uid}")]
    public async Task<IActionResult> GetVup(string uid)
    {
        var vup = await _db.Rooms.FirstOrDefaultAsync(r => r.Uid == uid);
        if (vup == null) return NotFound(new { error = "VUP not found" });

        var isLiving = _pm.GetProcesses().Any(p => p.RoomId == vup.RoomId && p.LiveStatus == 1);
        if (!isLiving)
        {
            var state = await _liveStatus.GetCachedStatusAsync(vup.RoomId);
            isLiving = state?.LiveStatus == 1;
        }
        return Ok(MapVup(vup, isLiving));
    }
}
