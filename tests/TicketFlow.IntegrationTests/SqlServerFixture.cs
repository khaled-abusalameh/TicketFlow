using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MsSql;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.IntegrationTests;

[CollectionDefinition("SQL Server")]
public sealed class SqlServerCollection : ICollectionFixture<SqlServerFixture>;

public sealed class SqlServerFixture : IAsyncLifetime
{
    private readonly MsSqlContainer container = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-CU27-ubuntu-22.04").Build();
    private string connectionString = string.Empty;

    public TicketFlowDbContext CreateContext(string? database = null)
    {
        var connection = new SqlConnectionStringBuilder(connectionString);
        if (database is not null) connection.InitialCatalog = database;
        return new TicketFlowDbContext(new DbContextOptionsBuilder<TicketFlowDbContext>()
            .UseSqlServer(connection.ConnectionString).Options);
    }

    public async Task InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await container.StartAsync(timeout.Token);
        connectionString = new SqlConnectionStringBuilder(container.GetConnectionString())
        {
            InitialCatalog = "TicketFlowTests",
        }.ConnectionString;
        await using var context = CreateContext();
        await context.Database.MigrateAsync(timeout.Token);
    }

    public async Task DisposeAsync() => await container.DisposeAsync();
}
