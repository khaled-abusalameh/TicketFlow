using TicketFlow.Api;
using TicketFlow.Application;
using TicketFlow.Infrastructure.Realtime;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddSingleton(TimeProvider.System);
var configured = await builder.AddConfiguredServicesAsync();
var app = builder.Build();
app.UseExceptionHandler();
app.UseStatusCodePages();
if (configured)
{
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseRateLimiter();
    app.MapHub<SeatHub>("/hubs/seats", options => options.CloseOnAuthenticationExpiration = true);
    app.MapTicketFlow();
}
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
app.MapHealthChecks("/health/live");
app.MapGet("/api/v1/system/time", (TimeProvider clock) =>
    TypedResults.Ok(new ServerTime(clock.GetUtcNow())))
    .WithName("GetServerTime")
    .WithSummary("Returns authoritative UTC time for booking countdown synchronization.");
app.Run();

public partial class Program;
