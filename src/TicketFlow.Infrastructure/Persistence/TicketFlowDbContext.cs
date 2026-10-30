using Microsoft.EntityFrameworkCore;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Events;
using TicketFlow.Domain.Orders;

namespace TicketFlow.Infrastructure.Persistence;

public sealed class TicketFlowDbContext(DbContextOptions<TicketFlowDbContext> options) : DbContext(options)
{
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Seat> Seats => Set<Seat>();
    public DbSet<Hold> Holds => Set<Hold>();
    public DbSet<Order> Orders => Set<Order>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(TicketFlowDbContext).Assembly);
}
