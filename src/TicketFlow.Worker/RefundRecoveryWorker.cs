using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using TicketFlow.Infrastructure.Booking;
using TicketFlow.Infrastructure.Cancellations;
using TicketFlow.Infrastructure.Payments;
using TicketFlow.Infrastructure.Persistence;
namespace TicketFlow.Worker;

// Independent of RabbitMQ: a broker outage must not prevent durable refund recovery.
public sealed class RefundRecoveryWorker(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock,
    IConfiguration configuration, ILogger<RefundProcessor> processorLog, ILogger<RefundRecoveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var redisText = configuration["ConnectionStrings:Redis"];
        var options = string.IsNullOrWhiteSpace(redisText) ? null : ConfigurationOptions.Parse(redisText);
        if (options is not null) options.AbortOnConnectFail = false;
        using var redis = options is null ? null : await ConnectionMultiplexer.ConnectAsync(options);
        var processor = new RefundProcessor(contexts, new UnstablePaymentSimulator(0), clock, processorLog, redis is null ? null : new RedisSeatLeases(redis));
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await processor.RunBatchAsync(stoppingToken); }
            catch (Exception) when (!stoppingToken.IsCancellationRequested) { logger.LogWarning("Refund recovery is temporarily unavailable; retrying"); }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}
