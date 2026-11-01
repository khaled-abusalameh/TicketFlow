using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Api;

internal static class DatabaseSetup
{
    public static async Task RunAsync(IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("Sql") ?? throw new InvalidOperationException("SQL is required.");
        await using var db = new TicketFlowDbContext(new DbContextOptionsBuilder<TicketFlowDbContext>().UseSqlServer(connection).Options);
        await db.Database.MigrateAsync();
        if (!configuration.GetValue<bool>("SeedDemo")) return;
        const string slug = "compose-demo-amman";
        if (await db.Events.AnyAsync(x => x.Slug == slug)) return;
        var now = DateTimeOffset.UtcNow;
        var show = Event.Schedule(CustomerId.New(), slug, "Amman After Hours — Demo", "The Courtyard, Amman", now.AddDays(20), now).Value;
        var seats = Enumerable.Range(0, 500).Select(i => Seat.Create(show.Id,
            $"{(char)('A' + i / 20)}{i % 20 + 1:00}", "Stalls", Money.Create(35, "JOD").Value).Value).ToArray();
        show.Publish(seats.Length, now);
        db.Add(show);
        db.AddRange(seats);
        await db.SaveChangesAsync();
    }
}
