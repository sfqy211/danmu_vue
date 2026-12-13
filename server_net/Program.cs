using System.IO.Compression;
using Danmu.Server.Data;
using Danmu.Server.Services;
using Danmu.Server.Services.Danmakus;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Serilog;

// Load .env BEFORE CreateBuilder so IConfiguration can pick up the values
var root = Directory.GetCurrentDirectory();
var envPathLocal = Path.GetFullPath(Path.Combine(root, "../server/.env"));
var envPathRoot = Path.GetFullPath(Path.Combine(root, "../.env"));

void LoadEnvFile(string path)
{
    foreach (var line in File.ReadAllLines(path))
    {
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#")) continue;
        var parts = line.Split('=', 2);
        if (parts.Length == 2)
        {
            var key = parts[0].Trim();
            var val = parts[1].Trim();
            if ((val.StartsWith("\"") && val.EndsWith("\"")) || (val.StartsWith("'") && val.EndsWith("'")))
            {
                val = val.Substring(1, val.Length - 2);
            }
            Environment.SetEnvironmentVariable(key, val);
        }
    }
}

if (File.Exists(envPathLocal))
    LoadEnvFile(envPathLocal);
else if (File.Exists(envPathRoot))
    LoadEnvFile(envPathRoot);

var builder = WebApplication.CreateBuilder(args);

// Configure Serilog with rolling file sink
var logDirectory = Path.Combine(AppContext.BaseDirectory, "logs");
Directory.CreateDirectory(logDirectory);
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.Hosting.Lifetime", Serilog.Events.LogEventLevel.Information)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("System.Net.Http.HttpClient", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File(
        Path.Combine(logDirectory, "app-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 30,
        fileSizeLimitBytes: 20 * 1024 * 1024,
        rollOnFileSizeLimit: true,
        shared: true,
        flushToDiskInterval: TimeSpan.FromSeconds(1),
        outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourceContext} - {Message:lj}{NewLine}{Exception}")
    .CreateLogger();
builder.Host.UseSerilog();

// Add services to the container.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});
builder.Services.Configure<GzipCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest;
});
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
    });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Database - PostgreSQL（生产）或 SQLite（本地开发回退）
// DB_PROVIDER=postgres 时使用 DATABASE_URL / PG_CONNECTION；否则沿用 SQLITE_DB_PATH。
var dbProvider = (Environment.GetEnvironmentVariable("DB_PROVIDER") ?? "sqlite").Trim().ToLowerInvariant();
var projectRoot = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), ".."));

builder.Services.AddDbContext<DanmuContext>(options =>
{
    if (dbProvider == "postgres" || dbProvider == "postgresql")
    {
        var connStr = Environment.GetEnvironmentVariable("PG_CONNECTION")
            ?? Environment.GetEnvironmentVariable("DATABASE_URL")
            ?? throw new InvalidOperationException(
                "DB_PROVIDER=postgres 时必须配置 PG_CONNECTION 或 DATABASE_URL");
        options.UseNpgsql(connStr, npgsql => npgsql.CommandTimeout(60));
        return;
    }

    var dbPath = builder.Configuration["SQLITE_DB_PATH"] ?? "server/data/danmaku.db";
    // Resolve path relative to project root (parent of server_net)
    var fullDbPath = Path.GetFullPath(Path.Combine(projectRoot, dbPath));
    // Ensure the directory exists for the SQLite file
    var dbDir = Path.GetDirectoryName(fullDbPath);
    if (!string.IsNullOrEmpty(dbDir) && !Directory.Exists(dbDir))
    {
        Directory.CreateDirectory(dbDir);
    }

    options.UseSqlite($"Data Source={fullDbPath}", sqliteOptions =>
    {
        sqliteOptions.CommandTimeout(30);
    });
});

// Services
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ApiResponseCache>();
builder.Services.AddSingleton<ProcessManager>();
builder.Services.AddSingleton<DanmakuService>();
builder.Services.AddSingleton<SessionDbService>();
builder.Services.AddSingleton<IngestService>();
builder.Services.AddSingleton<RedisReadiness>();
// Start embedded Redis (Garnet) before connecting
builder.Services.AddHostedService<EmbeddedRedisService>();
builder.Services.AddSingleton<RedisService>();
builder.Services.AddHttpClient<BilibiliService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddHttpClient();
builder.Services.AddSingleton<BiliRateLimiter>();
builder.Services.AddSingleton<BiliAccountService>();
builder.Services.AddSingleton<ImageService>();
builder.Services.AddSingleton<CosService>();
builder.Services.AddHostedService<AvatarScheduler>();
builder.Services.AddHostedService<CoverScheduler>();
builder.Services.AddHostedService<VupInfoScheduler>();
builder.Services.AddSingleton<LiveStatusService>();
builder.Services.AddSingleton<ChangelogService>();
builder.Services.AddSingleton<LogService>();
builder.Services.AddSingleton<AlertService>();
builder.Services.AddHostedService<BiliAccountBootstrapService>();
builder.Services.AddHostedService<LiveStatusService>(sp => sp.GetRequiredService<LiveStatusService>());
builder.Services.AddSingleton<HealthCheckService>();
builder.Services.AddHostedService<HealthCheckService>(sp => sp.GetRequiredService<HealthCheckService>());

// danmakus-client 兼容层：让现成的 danmakus 采集内核直接连本中心
builder.Services.AddSingleton<DanmakusRuntimeRegistry>();
builder.Services.AddSingleton<DanmakusRoomAllocator>();
builder.Services.AddSingleton<DanmakusRuntimeEndpoint>();
builder.Services.AddHostedService<DanmakusPresenceCleanupService>();
// 采集节点上报的会话没有"录制结束"事件，必须靠直播状态 + 空闲时长自动封盘
builder.Services.AddHostedService<SessionAutoFinalizeService>();

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll",
        builder =>
        {
            builder.AllowAnyOrigin()
                   .AllowAnyMethod()
                   .AllowAnyHeader();
        });
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowAll");
app.UseResponseCompression();
app.UseAuthorization();

// danmakus-client 的 Core Runtime 走 WebSocket，必须先注册中间件
app.UseWebSockets(new WebSocketOptions
{
    // 客户端 15s 一个状态汇报，留足余量；这里控制的是服务端发 ping 的间隔
    KeepAliveInterval = TimeSpan.FromSeconds(30)
});

// Serve Static Files
var distPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../dist"));
var publicPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "../public"));
var localPublicPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "public"));
var staticPath = Directory.Exists(distPath)
    ? distPath
    : Directory.Exists(publicPath)
        ? publicPath
        : Directory.Exists(localPublicPath)
            ? localPublicPath
            : null;

if (staticPath != null)
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(staticPath),
        RequestPath = ""
    });
}


app.MapControllers();

// danmakus-client 的 Core Runtime WebSocket。
// 路径必须与客户端 resolveWsUrl 的推导结果一致：<coreRuntimeBaseUrl>/ws
// 即 /api/v2/core-runtime/ws。鉴权走节点 Token（与 /api/ingest 同一套凭据）。
app.Map("/api/v2/core-runtime/ws", async (HttpContext context, DanmakusRuntimeEndpoint endpoint) =>
{
    await endpoint.HandleAsync(context);
});

// SSE endpoint for real-time log streaming (with token auth via query string)
app.MapGet("/api/admin/logs/stream", async (HttpContext context, LogService logService, CancellationToken ct) =>
{
    // Auth: EventSource cannot send custom headers, so validate token from query string
    var token = context.Request.Query["token"].FirstOrDefault();
    var adminToken = Environment.GetEnvironmentVariable("ADMIN_TOKEN");
    if (string.IsNullOrEmpty(adminToken) || token != adminToken)
    {
        context.Response.StatusCode = 401;
        await context.Response.WriteAsync("Unauthorized", ct);
        return;
    }

    var file = context.Request.Query["file"].ToString();
    var logDir = logService.GetLogDirectory();

    string filePath;
    if (string.IsNullOrEmpty(file))
    {
        var latest = Directory.GetFiles(logDir, "*.log").OrderByDescending(f => f).FirstOrDefault();
        if (latest == null)
        {
            context.Response.StatusCode = 404;
            return;
        }
        filePath = latest;
    }
    else
    {
        filePath = Path.GetFullPath(Path.Combine(logDir, file));
        if (!filePath.StartsWith(Path.GetFullPath(logDir), StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = 400;
            return;
        }
    }

    if (!File.Exists(filePath))
    {
        context.Response.StatusCode = 404;
        return;
    }

    context.Response.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";
    context.Response.Headers.Connection = "keep-alive";

    // Send last N lines immediately (default 200, supports 500/1000/all)
    using var initialStream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    using var initialReader = new StreamReader(initialStream);
    var allLines = new List<string>();
    while (await initialReader.ReadLineAsync(ct) is { } line)
    {
        allLines.Add(line);
    }
    var linesParam = context.Request.Query["lines"].ToString();
    var loadAllLines = string.Equals(linesParam, "all", StringComparison.OrdinalIgnoreCase);
    var initialLineCount = 200;
    if (int.TryParse(linesParam, out var parsedLineCount) && parsedLineCount > 0)
    {
        initialLineCount = parsedLineCount;
    }

    var startIdx = loadAllLines ? 0 : Math.Max(0, allLines.Count - initialLineCount);
    for (var i = startIdx; i < allLines.Count; i++)
    {
        await context.Response.WriteAsync($"data: {allLines[i]}\n\n", ct);
    }
    await context.Response.Body.FlushAsync(ct);

    // Stream new lines
    var lastPosition = initialStream.Position;
    initialReader.Dispose();
    initialStream.Dispose();

    while (!ct.IsCancellationRequested)
    {
        try
        {
            await Task.Delay(500, ct);
            if (!File.Exists(filePath)) continue;

            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < lastPosition)
            {
                // File was rotated, reset
                lastPosition = 0;
            }
            fs.Seek(lastPosition, SeekOrigin.Begin);
            using var reader = new StreamReader(fs);
            string? newLine;
            while ((newLine = await reader.ReadLineAsync(ct)) != null)
            {
                await context.Response.WriteAsync($"data: {newLine}\n\n", ct);
            }
            lastPosition = fs.Position;
            await context.Response.Body.FlushAsync(ct);
        }
        catch (OperationCanceledException)
        {
            break;
        }
        catch
        {
            // Ignore read errors, retry
        }
    }
});

// SPA Fallback
if (staticPath != null)
{
    app.MapFallbackToFile("index.html", new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(staticPath)
    });
}

// Init DB
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    var context = services.GetRequiredService<DanmuContext>();
    var logger = services.GetRequiredService<ILogger<Program>>();
    try 
    {
        DbInitializer.InitializeAsync(context, logger).Wait();
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "An error occurred creating the DB.");
    }
}

// Restore recorders after hosted services bootstrap account/redis state.
app.Lifetime.ApplicationStarted.Register(() =>
{
    _ = Task.Run(async () =>
    {
        try
        {
            using var scope = app.Services.CreateScope();
            var redisReadiness = scope.ServiceProvider.GetRequiredService<RedisReadiness>();
            await redisReadiness.WaitUntilReadyAsync();

            var pm = scope.ServiceProvider.GetRequiredService<ProcessManager>();
            await pm.RestoreRecordersAsync();
        }
        catch (Exception ex)
        {
            var logger = app.Services.GetRequiredService<ILogger<Program>>();
            logger.LogError(ex, "Failed to restore recorders after application start.");
        }
    });
});

// Graceful shutdown: flush danmaku data and finalize recording sessions before exit
var shutdownCts = new CancellationTokenSource();
app.Lifetime.ApplicationStopping.Register(() =>
{
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.LogInformation("Application stopping: beginning graceful shutdown of recording sessions...");

    shutdownCts.Cancel();

    try
    {
        var pm = app.Services.GetRequiredService<ProcessManager>();
        var task = pm.GracefulShutdownAsync();
        // Block the stopping thread for up to 20 seconds to allow flush
        if (!task.Wait(TimeSpan.FromSeconds(20)))
        {
            logger.LogWarning("Graceful shutdown timed out after 20s, some sessions may not be fully flushed");
        }
        else
        {
            logger.LogInformation("Graceful shutdown completed successfully");
        }
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Error during graceful shutdown");
    }
});

app.Run();

public partial class Program { }
