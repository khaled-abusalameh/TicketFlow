using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;

// Explicit offline development fixture, never exposed as an HTTP endpoint.
if (args.Length != 2 || args[0] is not ("seed" or "verify"))
    throw new ArgumentException("Usage: seed|verify <private fixture.json>");
if (Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT") != "Development")
    throw new InvalidOperationException("Load fixtures require an explicitly configured Development environment");
var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Sql") ?? throw new InvalidOperationException("SQL required");
await using var db = new TicketFlowDbContext(new DbContextOptionsBuilder<TicketFlowDbContext>().UseSqlServer(connection).Options);
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
var path = Path.GetFullPath(args[1]);
if (args[0] == "seed")
{
    if (File.Exists(path)) throw new InvalidOperationException("Use a new fixture path; fixtures are single-use");
    var now = DateTimeOffset.UtcNow;
    var show = Event.Schedule(CustomerId.New(), "k6-" + Guid.NewGuid().ToString("N"), "k6 isolated booking lab", "Local load lab", now.AddDays(14), now).Value;
    var seats = Enumerable.Range(0, 500).Select(i => Seat.Create(show.Id, $"A{i:0000}", "Stalls", Money.Create(35, "JOD").Value).Value).ToArray();
    if (!show.Publish(seats.Length, now).IsSuccess) throw new InvalidOperationException("Invalid fixture event");
    db.Add(show);
    db.AddRange(seats);
    await db.SaveChangesAsync();
    var issuer = new JwtTokens(JwtSettings.Create(Environment.GetEnvironmentVariable("Jwt__SigningKey")!), TimeProvider.System);
    var buyers = Enumerable.Range(0, 500).Select(i =>
    {
        var customer = Guid.NewGuid();
        return new Buyer(customer, issuer.Issue(customer, "Customer").Token, seats[i / 5].Id.Value, Guid.NewGuid().ToString("D"), Guid.NewGuid().ToString("D"));
    }).ToArray();
    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
    await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new Fixture(show.Id.Value, 100, buyers), json));
    Console.WriteLine("Seeded 500 seats, 500 distinct signed demo customers, 100 contested seats; fixture contains private five-minute tokens.");
}
else
{
    var fixture = JsonSerializer.Deserialize<Fixture>(await File.ReadAllTextAsync(path), json)!;
    var id = new EventId(fixture.EventId);
    var orders = await db.Orders.Where(x => x.EventId == id).ToListAsync();
    var seats = await db.Seats.Where(x => x.EventId == id && x.SoldOrderId != null).ToListAsync();
    var customers = fixture.Buyers.ToDictionary(x => x.CustomerId);
    var correct = orders.Count == fixture.ExpectedSales && seats.Count == fixture.ExpectedSales
        && orders.All(x => x.Status == OrderStatus.Paid && customers.TryGetValue(x.CustomerId.Value, out var buyer) && buyer.SeatId == x.SeatId.Value)
        && orders.Select(x => x.SeatId).Distinct().Count() == fixture.ExpectedSales
        && seats.All(x => orders.Any(o => o.Id == x.SoldOrderId && o.SeatId == x.Id));
    var report = new { fixture.EventId, ExpectedSales = fixture.ExpectedSales, Orders = orders.Count, Paid = orders.Count(x => x.Status == OrderStatus.Paid), SoldSeats = seats.Count, Correct = correct, RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription, Environment.ProcessorCount };
    await File.WriteAllTextAsync(path + ".proof.json", JsonSerializer.Serialize(report, json));
    if (!correct) throw new InvalidOperationException("SQL invariant failure; inspect the public proof report");
    Console.WriteLine("PASS: 100 paid orders, 100 distinct seats, correct fixture customers, zero duplicate sales");
}

internal sealed record Buyer(Guid CustomerId, string Token, Guid SeatId, string HoldKey, string PayKey);
internal sealed record Fixture(Guid EventId, int ExpectedSales, Buyer[] Buyers);
