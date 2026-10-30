using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Orders;

namespace TicketFlow.UnitTests;

internal sealed class BookingScenario
{
    public DateTimeOffset Now { get; } = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);
    public CustomerId Customer { get; } = CustomerId.New();
    public Seat Seat { get; }
    public Hold Hold { get; }
    public Order Order { get; }

    public BookingScenario()
    {
        Seat = Seat.Create(EventId.New(), "B-14", "Stalls", Money.Create(32.500m, "JOD").Value).Value;
        Hold = Hold.Create(Seat.EventId, Seat.Id, Customer, Now).Value;
        Assert.True(Seat.Reserve(Hold, Now).IsSuccess);
        Order = Order.Start(Hold, Seat, Customer, Now).Value;
    }
}
