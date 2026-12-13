using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;
using CSVM.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CSVM.Master;

/// <summary>
/// The master server's composition: the games list, the health check and the socket, rate limited
/// per address, over one <see cref="MasterHub"/> and a sweep that expires silent games. Plain HTTP
/// on one port; TLS is the reverse proxy's (server/README.md).
/// </summary>
public static class MasterApp
{
    /// <summary>The rate limiter policy on the games list and the health check.</summary>
    public const string ListPolicy = "list";

    /// <summary>The rate limiter policy on opening a socket.</summary>
    public const string SocketPolicy = "socket";

    /// <summary>How often the sweep looks for silent games, in seconds.</summary>
    public const double SweepSeconds = 5.0;

    /// <summary>Builds the server from <paramref name="args"/> and the environment.
    /// <paramref name="configure"/> runs on the builder before the settings are read, where a suite
    /// swaps the host for an in-memory one, adds settings and registers its own clock.</summary>
    public static WebApplication Build(string[] args, Action<WebApplicationBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder);
        var options = new MasterOptions();
        builder.Configuration.GetSection("Master").Bind(options);
        builder.Services.AddSingleton(options);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton(services => new MasterHub(
            services.GetRequiredService<MasterOptions>(), services.GetRequiredService<TimeProvider>()));
        builder.Services.AddHostedService<Sweeper>();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Limits.MaxRequestBodySize = MasterWire.MaxMessageBytes);
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.AddPolicy(ListPolicy, context => PerAddress(context, options.ListPerMinute));
            limiter.AddPolicy(SocketPolicy, context => PerAddress(context, options.SocketsPerMinute));
        });

        var app = builder.Build();
        if (options.TrustProxy)
        {
            var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor, ForwardLimit = 1 };
            forwarded.KnownIPNetworks.Clear();
            forwarded.KnownProxies.Clear();
            app.UseForwardedHeaders(forwarded);
        }

        app.UseRateLimiter();
        app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
        var open = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);

        app.MapGet(MasterWire.GamesPath, (MasterHub hub) =>
            Results.Content(MasterWire.Write(hub.List()), "application/json"))
            .RequireRateLimiting(ListPolicy);
        app.MapGet(MasterWire.HealthPath, (MasterHub hub) => Results.Json(
                new { ok = true, games = hub.Count, protocol = MasterWire.ProtocolVersion, oldest = hub.Oldest, seen = hub.Seen() }))
            .RequireRateLimiting(ListPolicy);
        app.Map(MasterWire.SocketPath, async (HttpContext context, MasterHub hub, MasterOptions settings, TimeProvider time) =>
        {
            if (!context.WebSockets.IsWebSocketRequest)
            {
                return Results.BadRequest("a WebSocket request is expected here");
            }

            string address = AddressOf(context);
            if (open.AddOrUpdate(address, 1, (_, count) => count + 1) > settings.MaxSocketsPerAddress)
            {
                SocketClient.Release(open, address);
                return Results.StatusCode(StatusCodes.Status429TooManyRequests);
            }

            var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
            await SocketClient.Run(socket, address, hub, settings, time, open, context.RequestAborted).ConfigureAwait(false);
            return Results.Empty;
        }).RequireRateLimiting(SocketPolicy);

        app.Logger.LogInformation(
            "csvm-master: stun {Stun}, turn {Turn} ({Secret}), proxy trusted {Proxy}",
            options.Stun.Length > 0 ? options.Stun : "none",
            options.Turn.Length > 0 ? options.Turn : "none",
            options.TurnSecret.Length > 0 ? "secret set" : "no secret, no TURN entries",
            options.TrustProxy);
        return app;
    }

    /// <summary>Runs the server until it is stopped.</summary>
    public static void Main(string[] args) => Build(args).Run();

    /// <summary>The address a request came from, without a port; <c>unknown</c> when the host
    /// names none, as an in-memory host does. An IPv6 client is named by its /64, the block one
    /// connection usually holds, so the per-address limits hold for it.</summary>
    public static string AddressOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return AddressOf(context.Connection.RemoteIpAddress);
    }

    /// <summary>The key <see cref="AddressOf(HttpContext)"/> gives <paramref name="remote"/>.</summary>
    public static string AddressOf(IPAddress? remote)
    {
        if (remote == null)
        {
            return "unknown";
        }

        if (remote.IsIPv4MappedToIPv6)
        {
            return remote.MapToIPv4().ToString();
        }

        if (remote.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return remote.ToString();
        }

        byte[] bytes = remote.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes).ToString() + "/64";
    }

    private static RateLimitPartition<string> PerAddress(HttpContext context, int perMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(AddressOf(context), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, perMinute),
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        });

    // The expiry's clock, apart from any request, so a game whose host vanished without a close
    // still leaves the list.
    private sealed class Sweeper : BackgroundService
    {
        private readonly MasterHub _hub;
        private readonly ILogger<Sweeper> _log;

        public Sweeper(MasterHub hub, ILogger<Sweeper> log)
        {
            _hub = hub;
            _log = log;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(SweepSeconds));
            string seen = "";
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                int dropped = _hub.Sweep();
                if (dropped > 0)
                {
                    _log.LogInformation("csvm-master: dropped {Dropped} silent game(s), {Hosted} hosted", dropped, _hub.Count);
                }

                // The log keeps the protocol counts across a restart, which the health check does not.
                string now = string.Join(", ", _hub.Seen().Select(pair => $"{pair.Key}: {pair.Value}"));
                if (now != seen)
                {
                    seen = now;
                    _log.LogInformation("csvm-master: sockets by protocol since start {Seen}, oldest served {Oldest}", now, _hub.Oldest);
                }
            }
        }
    }
}
