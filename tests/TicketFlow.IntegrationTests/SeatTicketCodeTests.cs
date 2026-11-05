using TicketFlow.Infrastructure.Experience;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.IntegrationTests;

public sealed class SeatTicketCodeTests
{
    [Fact]
    public void Seat_code_binds_order_customer_and_seat_and_parses_strictly()
    {
        var settings = new JwtSettings("test", "test", new byte[64]); var order = Guid.NewGuid(); var customer = Guid.NewGuid(); var seat = Guid.NewGuid();
        var code = TicketCode.CreateSeat(settings, order, customer, seat);
        Assert.True(TicketCode.TrySeat(code, out var parsedOrder, out var parsedSeat)); Assert.Equal(order, parsedOrder); Assert.Equal(seat, parsedSeat);
        Assert.True(TicketCode.ValidSeat(settings, code, order, customer, seat));
        Assert.False(TicketCode.ValidSeat(settings, code, order, customer, Guid.NewGuid()));
        Assert.False(TicketCode.ValidSeat(settings, code, order, Guid.NewGuid(), seat));
        Assert.False(TicketCode.ValidSeat(settings, code, Guid.NewGuid(), customer, seat));
        Assert.False(TicketCode.TrySeat(code + "x", out _, out _)); Assert.False(TicketCode.TrySeat(null, out _, out _));
        Assert.False(TicketCode.TrySeat(code.Replace("TF2.", "TF3.", StringComparison.Ordinal), out _, out _));
    }
}
