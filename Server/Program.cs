using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http.Features;
using Mysterious_Cards.Combat;

namespace Cards.Server;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Contains("--desktop-host"))
        {
            if (args.Length == 1) return await DesktopHost.Run();
            Console.WriteLine("MC_HOST ERROR SERVER");
            return 1;
        }
        await using var app = Build(args);
        await app.RunAsync();
        return 0;
    }

    public static WebApplication Build(string[] args, TimeProvider clock = null) =>
        Build(args, clock, null);

    internal static WebApplication Build(string[] args, TimeProvider clock, string desktopKey)
    {
        var key = desktopKey ?? Environment.GetEnvironmentVariable("MC_TUNNEL_KEY");
        if (key != null && !Regex.IsMatch(key, @"\A[0-9a-f]{32}\z"))
            throw new InvalidOperationException("MC_TUNNEL_KEY must contain 32 lowercase hex characters.");
        var builder = desktopKey == null ? WebApplication.CreateBuilder(args) :
            WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = AppContext.BaseDirectory });
        if (desktopKey != null)
        {
            // Don't pick up endpoints from the environment or an appsettings file.
            // Stdout is a private control pipe to the game.
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
        }
        else if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
            builder.WebHost.UseUrls("http://127.0.0.1:8787");
        // Request logs may contain the private invite path.
        builder.Logging.AddFilter("Microsoft.AspNetCore", key == null ? LogLevel.Warning : LogLevel.None);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxConcurrentUpgradedConnections = 256;
            options.Limits.MaxConcurrentConnections = 256;
        });

        var config = JsonSerializer.Deserialize<GameConfig>(
            File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "game.json")), Peer.Json);
        // Fail at startup if the exported deck or definitions cannot produce a battle.
        config.CreateBattle(0);
        builder.Services.AddSingleton(config);
        builder.Services.AddSingleton(clock ?? TimeProvider.System);
        builder.Services.AddSingleton<RoomHub>();
        builder.Services.AddHostedService(provider => provider.GetRequiredService<RoomHub>());
        var app = builder.Build();
        var rooms = app.Services.GetRequiredService<RoomHub>();
        if (key == null)
            app.MapGet("/health", () => Results.Ok(new { status = "ok", rooms = rooms.Count }));
        else
        {
            string path = "/ws/" + key;
            app.Use(async (context, next) =>
            {
                // Route matching normally ignores case and decodes URL escapes. Only
                // accept the exact invitation path from a native game client.
                if (!HttpMethods.IsGet(context.Request.Method) || context.Request.Headers.ContainsKey("Origin") ||
                    context.Features.Get<IHttpRequestFeature>()?.RawTarget != path)
                {
                    context.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await next(context);
            });
        }
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });
        app.MapGet(key == null ? "/ws" : "/ws/{key}", async (HttpContext context) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                await context.Response.WriteAsync("Use a WebSocket client.");
                return;
            }
            using var socket = await context.WebSockets.AcceptWebSocketAsync();
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(
                context.RequestAborted, app.Lifetime.ApplicationStopping);
            await new Peer(socket).Run(rooms, stop.Token);
        });
        return app;
    }
}
