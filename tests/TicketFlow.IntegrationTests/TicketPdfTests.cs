using System.Text;
using System.Text.Json;
using TicketFlow.Api;
using TicketFlow.Application.Booking;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Experience;

namespace TicketFlow.IntegrationTests;

public sealed class TicketPdfTests
{
    [Fact]
    public void Template_encodes_untrusted_text_and_embeds_only_local_assets()
    {
        var ticket = Fixture("<script>alert('x')</script> عنوان عربي & English", "<img src=https://example.test>");
        var html = TicketPdfTemplate.Html(ticket);
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<img src=https", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("default-src 'none'", html);
        Assert.Contains("data:font/ttf;base64,", html);
        Assert.Contains("data:image/png;base64,", html);
    }

    [Fact(Timeout = 120000)]
    public async Task Renderer_creates_bilingual_short_and_maximum_length_ticket_documents()
    {
        await using var renderer = new TicketPdfRenderer();
        var group = Enumerable.Range(1, 10).Select(i => new BookedSeat(Guid.NewGuid(), new string('W', 18) + i.ToString("00"), new string('W', 58) + i.ToString("00"), 3.5m, "JOD")).ToArray();
        var samples = new[]
        {
            Fixture("عمّان بعد العتمة / Amman After Hours", "الساحة، العبدلي - The Courtyard, Amman"),
            Fixture(string.Concat(Enumerable.Repeat("ليلة موسيقية في عمّان / A night in Amman - ", 5))[..160],
                string.Concat(Enumerable.Repeat("المسرح الرئيسي في الساحة / The Courtyard - ", 5))[..160]) with { SeatLabel = "BALCONY-B014", Tier = "شرفة المسرح - Balcony premium seating" },
            Fixture(new string('W', 160), new string('W', 160)) with { SeatLabel = "WWWWWWWWWWWW", Tier = new string('W', 40) },
            Fixture(new string('W', 160), new string('W', 160)) with { SeatLabel = string.Join(", ", group.Select(x => x.Label)), Tier = string.Join(", ", group.Select(x => x.Tier)), Seats = group },
        };
        var independent = Fixture("تذاكر المجموعة / Independent arrivals", "المسرح الرئيسي / Main hall") with
        {
            QrPayload = null,
            SeatTickets = Enumerable.Range(1, 10).Select(i => new SeatTicket(Guid.NewGuid(), "A" + i.ToString("00"), "Stalls / المقاعد الأرضية", 3.5m, "JOD", true,
                "TF2.aaaaaaaa111122223333bbbbbbbbbbbb." + i.ToString("x32") + "." + new string('A', 64), null)).ToArray(),
        };
        samples = [.. samples, independent, independent with { Event = independent.Event with { Title = new string('W', 160), Venue = new string('W', 160) }, SeatTickets = independent.SeatTickets.Take(2).Select(t => t with { Label = new string('W', 20), Tier = new string('W', 60) }).ToArray() }];
        for (var i = 0; i < samples.Length; i++)
        {
            var bytes = await renderer.RenderAsync(samples[i], CancellationToken.None);
            Assert.StartsWith("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
            Assert.True(bytes.Length > 10000);
            if (Environment.GetEnvironmentVariable("PDF_OUTPUT_DIR") is { } output)
            {
                Directory.CreateDirectory(output);
                await File.WriteAllBytesAsync(Path.Combine(output, "sample-" + i + ".pdf"), bytes, CancellationToken.None);
                object expected = samples[i].SeatTickets.Count == 0
                    ? new { qr = samples[i].QrPayload, seat = samples[i].SeatLabel, amount = "35.000 JOD" }
                    : new { pages = samples[i].SeatTickets.Select(t => new { qr = t.QrPayload, seat = t.Label, amount = "3.500 JOD" }).ToArray() };
                await File.WriteAllTextAsync(Path.Combine(output, "sample-" + i + ".json"), JsonSerializer.Serialize(expected), CancellationToken.None);
            }
        }
        await Assert.ThrowsAsync<ArgumentException>(() => renderer.RenderAsync(samples[0] with { Ready = false }, CancellationToken.None));
    }

    private static TicketView Fixture(string title, string venue) => new(Guid.Parse("aaaaaaaa-1111-2222-3333-bbbbbbbbbbbb"),
        new EventDetails(Guid.NewGuid(), "pdf-demo", title, venue, new DateTimeOffset(2026, 12, 12, 17, 30, 0, TimeSpan.Zero)),
        "B14", "المقاعد الأرضية / Stalls", 35, "JOD", true,
        "TF1.aaaaaaaa111122223333bbbbbbbbbbbb." + new string('A', 64));
}
