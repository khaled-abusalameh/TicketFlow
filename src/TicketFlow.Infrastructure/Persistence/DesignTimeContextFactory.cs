using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace TicketFlow.Infrastructure.Persistence;

public sealed class DesignTimeContextFactory : IDesignTimeDbContextFactory<TicketFlowDbContext>
{
    public TicketFlowDbContext CreateDbContext(string[] args)
    {
        // Migration generation does not connect. Applying migrations requires an explicit connection.
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__TicketFlow")
            ?? "Server=localhost;Database=TicketFlow;Integrated Security=true;Encrypt=true";
        return new TicketFlowDbContext(new DbContextOptionsBuilder<TicketFlowDbContext>()
            .UseSqlServer(connection).Options);
    }
}
