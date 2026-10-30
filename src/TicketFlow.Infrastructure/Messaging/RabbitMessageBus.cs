using System.Diagnostics;
using System.Text;
using RabbitMQ.Client;

namespace TicketFlow.Infrastructure.Messaging;

public interface IMessagePublisher
{
    Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken);
}

public sealed class RabbitMessageBus(IConnection connection) : IMessagePublisher, IAsyncDisposable
{
    public const string Exchange = "ticketflow.events";
    public static readonly string[] Consumers = ["tickets", "notifications", "analytics", "seats"];
    private readonly SemaphoreSlim publishing = new(1);
    private IChannel? publisher;

    public static async Task DeclareTopologyAsync(IChannel channel, CancellationToken ct, int retryDelayMilliseconds = 5_000)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: ct);
        foreach (var consumer in Consumers)
        {
            var queue = QueueName(consumer);
            await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-queue-type"] = "quorum",
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = queue + ".dead",
                    ["x-dead-letter-strategy"] = "at-least-once",
                    ["x-overflow"] = "reject-publish",
                }, cancellationToken: ct);
            await channel.QueueBindAsync(queue, Exchange, consumer == "seats" ? "seat.changed.v1" : "order.paid.v1", cancellationToken: ct);
            await channel.QueueDeclareAsync(queue + ".dead", durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
            // The small demo topology fixes these arguments; production operators should manage mutable DLX policies.
            await channel.QueueDeclareAsync(queue + ".retry", durable: true, exclusive: false, autoDelete: false,
                arguments: new Dictionary<string, object?>
                {
                    ["x-queue-type"] = "quorum",
                    ["x-message-ttl"] = retryDelayMilliseconds,
                    ["x-dead-letter-exchange"] = "",
                    ["x-dead-letter-routing-key"] = queue,
                    ["x-dead-letter-strategy"] = "at-least-once",
                    ["x-overflow"] = "reject-publish",
                }, cancellationToken: ct);
        }
    }

    public async Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        await publishing.WaitAsync(cancellationToken);
        try
        {
            if (publisher is null || !publisher.IsOpen)
                publisher = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), cancellationToken);
            var properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                Type = message.Kind,
                MessageId = message.Id.ToString("D"),
                Headers = new Dictionary<string, object?> { ["traceparent"] = Activity.Current?.Id ?? message.TraceParent ?? string.Empty, ["attempt"] = 0 },
            };
            // Tracking-enabled confirms + mandatory routing complete only after the broker accepts the publication.
            await publisher.BasicPublishAsync(Exchange, message.Kind, mandatory: true, properties, Encoding.UTF8.GetBytes(message.Payload), cancellationToken);
        }
        finally { publishing.Release(); }
    }

    public static string QueueName(string consumer) => "ticketflow." + consumer;

    public async ValueTask DisposeAsync()
    {
        if (publisher is not null) await publisher.DisposeAsync();
        publishing.Dispose();
    }
}
