using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using TicketFlow.Infrastructure.Messaging;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Worker;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddDbContextFactory<TicketFlowDbContext>(options => options.UseSqlServer(
    builder.Configuration["ConnectionStrings:Sql"] ?? throw new InvalidOperationException("ConnectionStrings:Sql is required.")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ProjectionConsumer>();
builder.Services.AddHostedService<DeliveryWorker>();
await builder.Build().RunAsync();
