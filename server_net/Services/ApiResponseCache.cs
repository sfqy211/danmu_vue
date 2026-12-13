using System.Collections.Concurrent;
using Danmu.Server.Models;
using Microsoft.Extensions.Caching.Memory;

namespace Danmu.Server.Services;

/// <summary>
/// 轻量级进程内接口响应缓存（基于 ASP.NET Core IMemoryCache），
/// 用于降低 /api/vups、/api/sessions 与已结束场次 /api/summary 的重复数据库开销，
/// 并在管理后台变更房间或场次数据时立即主动失效。
/// </summary>
public class ApiResponseCache
{
    private const string VupsCacheKey = "api:vups:list";
    private const string SessionsKeyPrefix = "api:sessions:";
    private const string SummaryKeyPrefix = "api:summary:";

    private readonly IMemoryCache _cache;
    private readonly ConcurrentDictionary<string, byte> _sessionKeys = new();

    public ApiResponseCache(IMemoryCache cache)
    {
        _cache = cache;
    }

    public async Task<List<object>> GetOrCreateVupsAsync(Func<Task<List<object>>> factory)
    {
        if (_cache.TryGetValue<List<object>>(VupsCacheKey, out var cached) && cached != null)
        {
            return cached;
        }

        var result = await factory();
        _cache.Set(VupsCacheKey, result, TimeSpan.FromSeconds(15));
        return result;
    }

    public async Task<T> GetOrCreateSessionsAsync<T>(string queryKey, Func<Task<T>> factory) where T : class
    {
        var cacheKey = SessionsKeyPrefix + queryKey;
        if (_cache.TryGetValue<T>(cacheKey, out var cached) && cached != null)
        {
            return cached;
        }

        var result = await factory();
        _sessionKeys.TryAdd(cacheKey, 0);
        _cache.Set(cacheKey, result, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30)
        }.RegisterPostEvictionCallback((key, _, _, _) =>
        {
            if (key is string k) _sessionKeys.TryRemove(k, out _);
        }));
        return result;
    }

    public Session? GetSummary(int sessionId)
    {
        return _cache.TryGetValue<Session>(SummaryKeyPrefix + sessionId, out var cached) ? cached : null;
    }

    public void SetEndedSummary(int sessionId, Session session)
    {
        if (session.EndTime is not > 0) return;
        _cache.Set(SummaryKeyPrefix + sessionId, session, new MemoryCacheEntryOptions
        {
            SlidingExpiration = TimeSpan.FromMinutes(10),
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
        });
    }

    public void InvalidateVups()
    {
        _cache.Remove(VupsCacheKey);
    }

    public void InvalidateSessions()
    {
        foreach (var key in _sessionKeys.Keys)
        {
            _cache.Remove(key);
            _sessionKeys.TryRemove(key, out _);
        }
    }

    public void InvalidateSummary(int sessionId)
    {
        _cache.Remove(SummaryKeyPrefix + sessionId);
    }
}
