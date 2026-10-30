using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace TicketFlow.Application.Booking;

internal static class BookingTelemetry
{
    internal static readonly ActivitySource Activities = new("TicketFlow.Booking");
    private static readonly Meter Meter = new("TicketFlow");
    internal static readonly Counter<long> Holds = Meter.CreateCounter<long>("ticketflow.hold.attempts", "{attempt}");
    internal static readonly Histogram<double> HoldDuration = Meter.CreateHistogram<double>("ticketflow.hold.duration", "ms");
}
