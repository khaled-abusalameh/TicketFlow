using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using StackExchange.Redis;
using TicketFlow.Application.Messaging;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Caching;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Realtime;
using TicketFlow.Infrastructure.Reporting;

namespace TicketFlow.Worker;

public sealed class DeliveryWorker(IConfiguration configuration, IHostEnvironment environment,
    IDbContextFactory<TicketFlowDbContext> contexts, ProjectionConsumer projections, TimeProvider clock,
    ILogger<DeliveryWorker> logger, ILoggerFactory loggers, SeatRealtimePublisher realtime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rabbitUri = configuration["ConnectionStrings:Rabbit"] ?? throw new InvalidOperationException("ConnectionStrings:Rabbit is required.");
        var factory = new ConnectionFactory { Uri = new Uri(rabbitUri), AutomaticRecoveryEnabled = true };
        await using var connection = await factory.CreateConnectionAsync("ticketflow-worker", stoppingToken);
        await using (var topology = await connection.CreateChannelAsync(cancellationToken: stoppingToken))
            await RabbitMessageBus.DeclareTopologyAsync(topology, stoppingToken);
        await using var bus = new RabbitMessageBus(connection);
        var testConsumer = environment.IsEnvironment("Testing") ? configuration["Testing:Consumer"] : null;
        var pauseAfterCommit = environment.IsEnvironment("Testing") && configuration["Testing:PauseAfterCommit"] == "true";
        var names = testConsumer is not null ? new[] { testConsumer } : RabbitMessageBus.Consumers;
        using var redis = testConsumer is not null ? null : await ConnectionMultiplexer.ConnectAsync(
            configuration["ConnectionStrings:Redis"] ?? throw new InvalidOperationException("ConnectionStrings:Redis is required."));
        var cache = redis is null ? null : new RedisReadCache(redis, clock, loggers.CreateLogger<RedisReadCache>());
        var tasks = names.Select(name => ConsumeWithRecoveryAsync(name)).ToList();
        if (testConsumer is null)
        {
            tasks.Add(PublishWithRecoveryAsync());
            tasks.Add(ExpireWithRecoveryAsync());
            tasks.Add(ReportsWithRecoveryAsync());
        }
        await Task.WhenAll(tasks);

        async Task ConsumeWithRecoveryAsync(string name)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await new RabbitConsumerLoop(connection).RunAsync(name, async (id, kind, body, parent, ct) =>
                    {
                        if (name == "seats")
                        {
                            if (kind != EventKinds.SeatChanged) throw new PoisonMessageException("Unexpected seat event schema.");
                            SeatChangedV1 data;
                            try { data = JsonSerializer.Deserialize<SeatChangedV1>(body.Span) ?? throw new PoisonMessageException("Missing seat event."); }
                            catch (JsonException) { throw new PoisonMessageException("Invalid seat event."); }
                            if (data.EventId == Guid.Empty || data.SeatId == Guid.Empty) throw new PoisonMessageException("Invalid seat identifiers.");
                            await cache!.InvalidateAsync("event:" + data.EventId.ToString("D"), ct);
                            await realtime.PublishAsync(data, ct);
                        }
                        else
                        {
                            await projections.HandleAsync(name, id, kind, body, parent, ct);
                            if (pauseAfterCommit) await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                        }
                    }, stoppingToken);
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(error, "Consumer {Consumer} restarting after channel failure", name);
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
        }

        async Task PublishWithRecoveryAsync()
        {
            var pump = new OutboxPump(contexts, bus, clock, loggers.CreateLogger<OutboxPump>());
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    if (!await pump.DispatchOneAsync(stoppingToken)) await Task.Delay(TimeSpan.FromMilliseconds(200), stoppingToken);
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning(error, "Outbox scan failed; retained messages will be retried");
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
            }
        }

        async Task ExpireWithRecoveryAsync()
        {
            var expiry = new HoldExpiryWorker(contexts, clock);
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await expiry.ExpireBatchAsync(stoppingToken); }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(error, "Hold expiry sweep failed; inventory expiry checks remain authoritative"); }
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }

        async Task ReportsWithRecoveryAsync()
        {
            var pump = new ReportPump(contexts, loggers.CreateLogger<ReportPump>());
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await pump.RunOneAsync(stoppingToken);
                    if (connection.IsOpen && redis?.IsConnected == true && configuration["HealthHeartbeat"] is { } path)
                        await File.WriteAllTextAsync(path, "ready", stoppingToken);
                }
                catch (Exception error) when (!stoppingToken.IsCancellationRequested)
                { logger.LogWarning(error, "Report queue scan failed; uncommitted jobs remain queued"); }
                await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
            }
        }
    }
}
