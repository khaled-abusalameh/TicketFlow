using System.Diagnostics;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using Testcontainers.RabbitMq;
using TicketFlow.Application.Messaging;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class MessagingTests(SqlServerFixture fixture)
{
    [Fact]
    public async Task Broker_headers_preserve_trace_parentage_into_the_consumer_span()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var ct = timeout.Token;
        var observed = new TaskCompletionSource<Activity>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name is "TicketFlow.Messaging" or "TicketFlow.TraceTest",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => { if (activity.OperationName == "consume.tickets") observed.TrySetResult(activity); },
        };
        ActivitySource.AddActivityListener(listener);
        using var source = new ActivitySource("TicketFlow.TraceTest");
        using var request = source.StartActivity("api.request")!;
        var message = NewMessage();
        Assert.Equal(request.Id, message.TraceParent);
        await using var broker = new RabbitMqBuilder("rabbitmq:4.4.0-management-alpine").Build();
        await broker.StartAsync(ct);
        await using var connection = await new ConnectionFactory { Uri = new Uri(broker.GetConnectionString()) }.CreateConnectionAsync(ct);
        await using (var topology = await connection.CreateChannelAsync(cancellationToken: ct)) await RabbitMessageBus.DeclareTopologyAsync(topology, ct);
        await using var bus = new RabbitMessageBus(connection);
        ActivitySpanId publishedSpan;
        using (var publish = OutboxPump.Activities.StartActivity("outbox.publish", ActivityKind.Producer, message.TraceParent)!)
        {
            publishedSpan = publish.SpanId;
            await bus.PublishAsync(message, ct);
        }
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var projection = new ProjectionConsumer(new Factory(fixture), TimeProvider.System);
        var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loop = new RabbitConsumerLoop(connection).RunAsync("tickets",
            (id, kind, body, parent, token) => projection.HandleAsync("tickets", id, kind, body, parent, token), stop.Token,
            _ => acknowledged.TrySetResult());
        try
        {
            await acknowledged.Task.WaitAsync(ct);
            var consumed = await observed.Task.WaitAsync(ct);
            Assert.Equal(request.TraceId, consumed.TraceId);
            Assert.Equal(publishedSpan, consumed.ParentSpanId);
        }
        finally { await stop.CancelAsync(); await loop; }
    }

    [Theory]
    [InlineData("tickets")]
    [InlineData("notifications")]
    [InlineData("analytics")]
    public async Task Duplicate_messages_and_duplicate_order_events_do_not_repeat_business_effects(string name)
    {
        var message = NewMessage();
        var payload = Encoding.UTF8.GetBytes(message.Payload);
        var orderId = System.Text.Json.JsonSerializer.Deserialize<OrderPaidV1>(message.Payload)!.OrderId;
        var projection = new ProjectionConsumer(new Factory(fixture), TimeProvider.System);
        await projection.HandleAsync(name, message.Id, message.Kind, payload, null, CancellationToken.None);
        await projection.HandleAsync(name, message.Id, message.Kind, payload, null, CancellationToken.None);
        await projection.HandleAsync(name, Guid.NewGuid(), message.Kind, payload, null, CancellationToken.None);
        await using var db = fixture.CreateContext();
        var count = name switch
        {
            "tickets" => await db.Set<TicketDocument>().CountAsync(x => x.OrderId == orderId, CancellationToken.None),
            "notifications" => await db.Set<CustomerNotification>().CountAsync(x => x.OrderId == orderId, CancellationToken.None),
            _ => await db.Set<RevenueFact>().CountAsync(x => x.OrderId == orderId, CancellationToken.None),
        };
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Killing_a_worker_after_commit_before_ack_redelivers_without_duplicate_ticket_effects()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = deadline.Token;
        await using var broker = new RabbitMqBuilder("rabbitmq:4.4.0-management-alpine").Build();
        await broker.StartAsync(ct);
        var factory = new ConnectionFactory { Uri = new Uri(broker.GetConnectionString()) };
        await using var connection = await factory.CreateConnectionAsync(ct);
        await using (var topology = await connection.CreateChannelAsync(cancellationToken: ct))
            await RabbitMessageBus.DeclareTopologyAsync(topology, ct);
        var message = NewMessage();
        var data = System.Text.Json.JsonSerializer.Deserialize<OrderPaidV1>(message.Payload)!;
        using var process = StartWorker(broker.GetConnectionString());
        try
        {
            await using var bus = new RabbitMessageBus(connection);
            await bus.PublishAsync(message, ct);
            await UntilAsync(async () =>
            {
                if (process.HasExited) throw new InvalidOperationException("Test worker exited unexpectedly: " + await process.StandardError.ReadToEndAsync(ct));
                await using var db = fixture.CreateContext();
                return await db.Set<TicketDocument>().AnyAsync(x => x.OrderId == data.OrderId, ct);
            }, ct);
            // Only the process started by this test is terminated. It is paused after SQL commit, before broker ACK.
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(ct);
            var consumer = new ProjectionConsumer(new Factory(fixture), TimeProvider.System);
            var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stopping = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var restarted = new RabbitConsumerLoop(connection).RunAsync("tickets",
                (id, kind, body, parent, token) => consumer.HandleAsync("tickets", id, kind, body, parent, token), stopping.Token,
                id => { if (id == message.Id) acknowledged.TrySetResult(); });
            await acknowledged.Task.WaitAsync(ct);
            await stopping.CancelAsync();
            await restarted;
            await using var verify = fixture.CreateContext();
            Assert.Equal(1, await verify.Set<TicketDocument>().CountAsync(x => x.OrderId == data.OrderId, ct));
            Assert.Equal(1, await verify.Set<InboxReceipt>().CountAsync(x => x.MessageId == message.Id && x.Consumer == "tickets", ct));
            var pdf = (await verify.Set<TicketDocument>().SingleAsync(x => x.OrderId == data.OrderId, ct)).Pdf;
            Assert.StartsWith("%PDF-1.4", Encoding.ASCII.GetString(pdf));
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }

    [Fact]
    public async Task Poison_payloads_are_quarantined_and_transient_errors_use_delayed_retry()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var ct = deadline.Token;
        await using var broker = new RabbitMqBuilder("rabbitmq:4.4.0-management-alpine").Build();
        await broker.StartAsync(ct);
        await using var connection = await new ConnectionFactory { Uri = new Uri(broker.GetConnectionString()) }.CreateConnectionAsync(ct);
        await using var inspect = await connection.CreateChannelAsync(cancellationToken: ct);
        await RabbitMessageBus.DeclareTopologyAsync(inspect, ct, retryDelayMilliseconds: 200);
        var poison = new OutboxMessage { Id = Guid.NewGuid(), Kind = EventKinds.OrderPaid, Payload = "not-json" };
        await using var bus = new RabbitMessageBus(connection);
        var projection = new ProjectionConsumer(new Factory(fixture), TimeProvider.System);
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var attempts = 0;
        var good = NewMessage();
        var acknowledged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new RabbitConsumerLoop(connection).RunAsync("tickets", async (id, kind, body, parent, token) =>
        {
            if (id == good.Id && Interlocked.Increment(ref attempts) == 1) throw new IOException("Injected transient failure.");
            await projection.HandleAsync("tickets", id, kind, body, parent, token);
        }, stopping.Token, id => { if (id == good.Id) acknowledged.TrySetResult(); });
        try
        {
            await bus.PublishAsync(poison, ct);
            await bus.PublishAsync(good, ct);
            await acknowledged.Task.WaitAsync(ct);
            Assert.Equal(2, attempts);
            await UntilAsync(async () => (await inspect.QueueDeclarePassiveAsync("ticketflow.tickets.dead", ct)).MessageCount == 1, ct);
            var dead = await inspect.BasicGetAsync("ticketflow.tickets.dead", autoAck: true, ct);
            Assert.Equal(poison.Id.ToString("D"), dead!.BasicProperties.MessageId);
        }
        finally { await stopping.CancelAsync(); await runner; }
    }

    [Fact]
    public async Task Failed_outbox_publication_is_retained_for_retry()
    {
        var message = NewMessage();
        await using (var db = fixture.CreateContext()) { db.Add(message); await db.SaveChangesAsync(CancellationToken.None); }
        var pump = new OutboxPump(new Factory(fixture), new OfflinePublisher(), TimeProvider.System, NullLogger<OutboxPump>.Instance);
        // Other tests can leave undispatched seat messages; drain due rows until this one receives its failed attempt.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await UntilAsync(async () =>
        {
            await pump.DispatchOneAsync(timeout.Token);
            await using var db = fixture.CreateContext();
            return await db.Set<OutboxMessage>().AnyAsync(x => x.Id == message.Id && x.Attempts > 0 && x.PublishedAt == null, timeout.Token);
        }, timeout.Token);
    }

    private Process StartWorker(string rabbit)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "TicketFlow.slnx"))) root = root.Parent;
        if (root is null) throw new InvalidOperationException("Repository root not found.");
        var configuration = AppContext.BaseDirectory.Contains(Path.DirectorySeparatorChar + "Release" + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? "Release" : "Debug";
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            WorkingDirectory = root.FullName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        start.ArgumentList.Add(Path.Combine(root.FullName, "src", "TicketFlow.Worker", "bin", configuration, "net10.0", "TicketFlow.Worker.dll"));
        start.Environment["DOTNET_ENVIRONMENT"] = "Testing";
        start.Environment["ConnectionStrings__Sql"] = fixture.ConnectionString;
        start.Environment["ConnectionStrings__Rabbit"] = rabbit;
        start.Environment["Testing__Consumer"] = "tickets";
        start.Environment["Testing__PauseAfterCommit"] = "true";
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        return Process.Start(start) ?? throw new InvalidOperationException("Worker could not start.");
    }

    private static OutboxMessage NewMessage() => OutboxMessage.Create(EventKinds.OrderPaid,
        new OrderPaidV1(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 35, "JOD", DateTimeOffset.UtcNow), DateTimeOffset.UtcNow);

    private static async Task UntilAsync(Func<Task<bool>> condition, CancellationToken ct)
    {
        while (!await condition()) await Task.Delay(TimeSpan.FromMilliseconds(50), ct);
    }

    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
    }

    private sealed class OfflinePublisher : IMessagePublisher
    {
        public Task PublishAsync(OutboxMessage message, CancellationToken cancellationToken) => throw new IOException("Injected broker outage.");
    }
}
