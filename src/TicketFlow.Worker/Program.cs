using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using StackExchange.Redis;
using TicketFlow.Infrastructure.Diagnostics;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Realtime;
using TicketFlow.Worker;

var builder = Host.CreateApplicationBuilder(args);
if (args.Contains("--healthcheck", StringComparer.Ordinal))
{
    var heartbeat = builder.Configuration["HealthHeartbeat"];
    Environment.ExitCode = heartbeat is not null && File.Exists(heartbeat)
        && DateTime.UtcNow - File.GetLastWriteTimeUtc(heartbeat) < TimeSpan.FromSeconds(30) ? 0 : 1;
    return;
}
builder.Services.AddTicketFlowTelemetry(builder.Configuration, "ticketflow-worker");
builder.Services.AddDbContextFactory<TicketFlowDbContext>(options => options.UseSqlServer(
    builder.Configuration["ConnectionStrings:Sql"] ?? throw new InvalidOperationException("ConnectionStrings:Sql is required.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProjectionConsumer>();
var signalR = builder.Services.AddSignalR();
if (builder.Configuration["ConnectionStrings:Redis"] is { } redis)
    signalR.AddStackExchangeRedis(redis, options => options.Configuration.ChannelPrefix = RedisChannel.Literal("ticketflow:signalr"));
builder.Services.AddSingleton<SeatRealtimePublisher>();
builder.Services.AddHostedService<DeliveryWorker>();
builder.Services.AddHostedService<RefundRecoveryWorker>();
await builder.Build().RunAsync();
