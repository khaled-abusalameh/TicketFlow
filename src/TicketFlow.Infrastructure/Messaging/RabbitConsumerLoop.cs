using System.Text;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace TicketFlow.Infrastructure.Messaging;

public sealed class RabbitConsumerLoop(IConnection connection)
{
    private const int MaximumAttempts = 3;

    public async Task RunAsync(string consumerName,
        Func<Guid, string, ReadOnlyMemory<byte>, string?, CancellationToken, Task> handle, CancellationToken ct,
        Action<Guid>? acknowledged = null)
    {
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await channel.BasicQosAsync(0, 1, false, ct);
        var consumer = new AsyncEventingBasicConsumer(channel);
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        consumer.ReceivedAsync += async (_, delivery) =>
        {
            try
            {
                if (!Guid.TryParse(delivery.BasicProperties.MessageId, out var id)) throw new PoisonMessageException("Missing message id.");
                await handle(id, delivery.BasicProperties.Type ?? string.Empty, delivery.Body, HeaderText(delivery.BasicProperties, "traceparent"), ct);
                await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
                acknowledged?.Invoke(id);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { /* Channel disposal requeues the unacked delivery. */ }
            catch (Exception error) when (!ct.IsCancellationRequested)
            {
                var attempt = delivery.BasicProperties.Headers?.TryGetValue("attempt", out var value) == true ? Convert.ToInt32(value) : 0;
                var dead = error is PoisonMessageException || attempt >= MaximumAttempts;
                var target = RabbitMessageBus.QueueName(consumerName) + (dead ? ".dead" : ".retry");
                var properties = new BasicProperties
                {
                    Persistent = true,
                    ContentType = "application/json",
                    MessageId = delivery.BasicProperties.MessageId,
                    Type = delivery.BasicProperties.Type,
                    Headers = new Dictionary<string, object?>
                    {
                        ["attempt"] = attempt + 1,
                        ["traceparent"] = HeaderText(delivery.BasicProperties, "traceparent") ?? string.Empty,
                        ["failure"] = error.GetType().Name,
                    },
                };
                // Never acknowledge the original until retry/dead publication is confirmed. A crash can duplicate, not lose it.
                try
                {
                    await channel.BasicPublishAsync("", target, mandatory: true, properties, delivery.Body, ct);
                    await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, ct);
                }
                catch (Exception publishError) { failed.TrySetException(publishError); }
            }
        };
        await channel.BasicConsumeAsync(RabbitMessageBus.QueueName(consumerName), autoAck: false, consumer, ct);
        try { await failed.Task.WaitAsync(ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    private static string? HeaderText(IReadOnlyBasicProperties properties, string key)
        => properties.Headers?.TryGetValue(key, out var value) == true ? value is byte[] bytes ? Encoding.UTF8.GetString(bytes) : value?.ToString() : null;
}
