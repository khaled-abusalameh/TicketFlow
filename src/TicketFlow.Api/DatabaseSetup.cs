using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Api;

internal static class DatabaseSetup
{
    public static async Task BootstrapAdministratorAsync(IConfiguration configuration, string email)
    {
        var connection = configuration.GetConnectionString("Sql") ?? throw new InvalidOperationException("SQL is required.");
        await using var db = new TicketFlowDbContext(new DbContextOptionsBuilder<TicketFlowDbContext>().UseSqlServer(connection).Options);
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Management busy', 1;");
        var normalized = email.Trim().ToUpperInvariant();
        var user = await db.Set<TicketFlow.Infrastructure.Security.UserRecord>().SingleOrDefaultAsync(x => x.Email == normalized)
            ?? throw new InvalidOperationException("Register this account before bootstrap. No password or default account is created.");
        if (user.IsAdministrator) return;
        if (await db.Set<TicketFlow.Infrastructure.Security.UserRecord>().AnyAsync(x => x.IsAdministrator))
            throw new InvalidOperationException("An administrator already exists. Use the authenticated management screen.");
        user.IsAdministrator = true;
        db.Add(new TicketFlow.Infrastructure.Venues.ManagementAuditRecord { Id = Guid.NewGuid(), ActorId = Guid.Empty, Action = "administrator.bootstrap.local", Target = user.Id.ToString(), At = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Console.WriteLine("Administrator bootstrap completed for the registered account. Sign in normally.");
    }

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
