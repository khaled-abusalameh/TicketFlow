using System.Diagnostics;
using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Booking;

public sealed class BookingService(IBookingStore store, IPaymentGateway payments)
{
    public async Task<Result<BookingReceipt>> HoldAsync(Guid eventId, Guid seatId, Guid customerId, string idempotencyKey, CancellationToken cancellationToken)
    {
        return await HoldGroupAsync(eventId, [seatId], customerId, idempotencyKey, cancellationToken);
    }

    public async Task<Result<BookingReceipt>> HoldGroupAsync(Guid eventId, IReadOnlyList<Guid>? seatIds, Guid customerId, string idempotencyKey, CancellationToken cancellationToken)
    {
        if (eventId == Guid.Empty || customerId == Guid.Empty || seatIds is null || seatIds.Count is < 1 or > TicketFlow.Domain.Orders.Order.MaximumSeats
            || seatIds.Any(id => id == Guid.Empty) || seatIds.Distinct().Count() != seatIds.Count
            || !Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
            return Result<BookingReceipt>.Failure("booking.validation", "Choose 1–10 distinct seats in one event; customer and a UUID Idempotency-Key are required.");
        using var activity = BookingTelemetry.Activities.StartActivity("booking.hold");
        var started = Stopwatch.GetTimestamp();
        try
        {
            var result = await store.HoldAsync(new HoldCommand(new EventId(eventId), new SeatId(seatIds[0]), new CustomerId(customerId), key, seatIds.Select(id => new SeatId(id)).ToArray()), cancellationToken);
            var outcome = result.IsSuccess ? "success" : result.Error!.Code;
            BookingTelemetry.Holds.Add(1, new KeyValuePair<string, object?>("outcome", outcome));
            activity?.SetTag("booking.outcome", outcome);
            return result;
        }
        finally { BookingTelemetry.HoldDuration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds); }
    }

    public async Task<Result<BookingReceipt>> PayAsync(Guid orderId, Guid customerId, string idempotencyKey, CancellationToken cancellationToken)
    {
        if (orderId == Guid.Empty || customerId == Guid.Empty || !Guid.TryParse(idempotencyKey, out var key) || key == Guid.Empty)
            return Result<BookingReceipt>.Failure("booking.validation", "Order, customer and a UUID Idempotency-Key are required.");
        var order = new OrderId(orderId);
        var customer = new CustomerId(customerId);
        var checkout = await store.BeginPaymentAsync(order, customer, key, cancellationToken);
        if (!checkout.IsSuccess || checkout.Value.Status == "Paid") return checkout;
        var total = Money.Create(checkout.Value.Amount, checkout.Value.Currency).Value;
        var payment = await payments.ChargeAsync(order, total, cancellationToken);
        if (!payment.IsSuccess) return Result<BookingReceipt>.Failure(payment.Error!);
        var completed = await store.CompletePaymentAsync(order, customer, payment.Value.Reference, cancellationToken);
        if (!completed.IsSuccess)
        {
            // Simulator has no money side effects. A real adapter requires durable compensation (messaging milestone).
            await payments.RefundAsync(order, payment.Value, cancellationToken);
        }
        return completed;
    }
}
