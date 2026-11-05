using Microsoft.Playwright;
using TicketFlow.Application.Experience;

namespace TicketFlow.Api;

// One lazy browser per API, at most two isolated offline render contexts.
public sealed class TicketPdfRenderer : IAsyncDisposable
{
    private readonly SemaphoreSlim slots = new(2);
    private readonly SemaphoreSlim startup = new(1);
    private IPlaywright? playwright;
    private IBrowser? browser;

    public async Task<byte[]> RenderAsync(TicketView ticket, CancellationToken ct)
    {
        var individual = ticket.SeatTickets.Count == 0 ? new[] { ticket } : ticket.SeatTickets.Select(seat => ForSeat(ticket, seat)).ToArray();
        if (individual.Any(t => !t.Ready || string.IsNullOrWhiteSpace(t.QrPayload)))
            throw new ArgumentException("Only a ready signed ticket can be rendered.", nameof(ticket));
        if (!await slots.WaitAsync(TimeSpan.FromSeconds(2), ct)) throw new TimeoutException("PDF renderer is busy.");
        try
        {
            await startup.WaitAsync(ct);
            try
            {
                playwright ??= await Playwright.CreateAsync();
                if (browser?.IsConnected != true)
                    browser = await playwright.Chromium.LaunchAsync(new() { Headless = true, Timeout = 15000 });
            }
            finally { startup.Release(); }
            await using var context = await browser.NewContextAsync(new()
            {
                JavaScriptEnabled = false,
                ServiceWorkers = ServiceWorkerPolicy.Block,
                ViewportSize = new() { Width = 559, Height = 794 },
            });
            await context.RouteAsync("**/*", route => route.AbortAsync());
            var page = await context.NewPageAsync();
            page.SetDefaultTimeout(10000);
            await page.EmulateMediaAsync(new() { Media = Media.Print });
            await page.SetContentAsync(TicketPdfTemplate.Bundle(individual), new() { WaitUntil = WaitUntilState.Load }).WaitAsync(ct);
            await page.EvaluateAsync("() => document.fonts.ready").WaitAsync(ct);
            // Valid but pathological long labels get a larger sheet, never clipping.
            var largerSheet = await page.EvaluateAsync<bool>("() => [...document.querySelectorAll('main')].some(m => m.getBoundingClientRect().height > 785)");
            if (largerSheet)
            {
                await page.SetViewportSizeAsync(794, 1123);
                await page.EvaluateAsync("() => { document.head.querySelector('style').textContent += '\\n@page { size:A4; }'; }").WaitAsync(TimeSpan.FromSeconds(10), ct);
            }
            return await page.PdfAsync(new()
            {
                Format = largerSheet ? "A4" : "A5",
                PrintBackground = true,
                PreferCSSPageSize = true,
                Tagged = true,
                Outline = true,
                Margin = new() { Top = "0", Bottom = "0", Left = "0", Right = "0" },
            }).WaitAsync(TimeSpan.FromSeconds(15), ct);
        }
        finally { slots.Release(); }
    }

    public static TicketView ForSeat(TicketView booking, SeatTicket seat) => new(booking.OrderId, booking.Event, seat.Label, seat.Tier, seat.Amount, seat.Currency, seat.Ready, seat.QrPayload)
    { Seats = [new(seat.SeatId, seat.Label, seat.Tier, seat.Amount, seat.Currency)] };

    public async ValueTask DisposeAsync()
    {
        if (browser is not null) await browser.DisposeAsync();
        playwright?.Dispose();
        startup.Dispose();
        slots.Dispose();
    }
}
