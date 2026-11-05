using System.Globalization;
using System.Net;
using QRCoder;
using TicketFlow.Application.Experience;

namespace TicketFlow.Api;

public static class TicketPdfTemplate
{
    private static readonly Lazy<string> Fonts = new(() =>
        Font("Plex", "Regular", 400) + Font("Plex", "Bold", 700) + Font("Display", "Display", 700));

    public static string Html(TicketView ticket)
    {
        using var data = QRCodeGenerator.GenerateQrCode(ticket.QrPayload!, QRCodeGenerator.ECCLevel.M);
        using var qr = new PngByteQRCode(data);
        var image = Convert.ToBase64String(qr.GetGraphic(10));
        var day = ticket.Event.StartsAt.UtcDateTime;
        var englishDate = day.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
        var arabicDate = day.ToString("dd MMMM yyyy", CultureInfo.GetCultureInfo("ar-JO"));
        var time = day.ToString("HH:mm 'UTC'", CultureInfo.InvariantCulture);
        var amount = ticket.Amount.ToString(ticket.Currency == "JOD" ? "0.000" : "0.00#", CultureInfo.InvariantCulture);
        var titleSize = ticket.Event.Title.Length > 90 ? "21px" : "27px";
        var compact = ticket.Event.Title.Length > 90 || ticket.Event.Venue.Length > 90 ? "compact" : "";
        var admission = ticket.Seats.Count > 1 ? "ADMIT " + ticket.Seats.Count : "ADMIT ONE";
        if (ticket.Seats.Count > 1) compact += " group";
        return $$"""
            <!doctype html><html lang="en"><head><meta charset="utf-8">
            <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'; font-src data:; img-src data:">
            <title>TicketFlow - {{H(ticket.SeatLabel)}} - {{H(ticket.Event.Title)}}</title>
            <style>
            {{Fonts.Value}}
            @page { size:A5; margin:0; }
            * { box-sizing:border-box; }
            body { margin:0; color:#1c2623; background:#fffdf8; font:12px/1.55 Plex,sans-serif; -webkit-print-color-adjust:exact; print-color-adjust:exact; }
            main { padding:28px 32px 22px; }
            .row { display:flex; justify-content:space-between; align-items:center; gap:16px; }
            .ar { direction:rtl; text-align:right; }
            .brand { font:700 32px/1 Display,sans-serif; letter-spacing:1px; }
            .tag { color:#24634c; font-weight:700; font-size:11px; }
            header { padding-bottom:16px; border-bottom:2px solid #1c2623; }
            .eyebrow { margin-top:18px; font-size:10px; color:#59655e; text-transform:uppercase; }
            h1 { font-size:{{titleSize}}; line-height:1.5; margin:7px 0 12px; overflow-wrap:anywhere; }
            .venue { border-bottom:1px solid #cfc7b9; padding-bottom:12px; }
            .label { color:#59655e; font-size:10px; }
            .value { font-size:13px; font-weight:700; overflow-wrap:anywhere; }
            .details { margin-top:12px; padding-bottom:14px; border-bottom:1px solid #cfc7b9; }
            .details .ar { min-width:40%; }
            .time { font-weight:700; font-size:15px; margin:4px 0; }
            .stub { margin-top:18px; display:grid; grid-template-columns:1fr 166px; gap:18px; align-items:center; }
            .seat { font:700 54px/1.1 Display,sans-serif; margin:6px 0; overflow-wrap:anywhere; }
            .tier { margin:8px 0 12px; }
            .qr { width:166px; height:166px; display:block; background:white; }
            .qr-note { font-size:9px; text-align:center; margin-top:4px; }
            .paid { border-top:1px solid #cfc7b9; padding-top:10px; }
            .amount { font-size:19px; font-weight:700; }
            .instructions { border-top:2px dashed #897f70; margin-top:20px; padding-top:13px; font-size:10px; }
            .instructions p { margin:4px 0; }
            footer { border-top:1px solid #cfc7b9; padding-top:10px; margin-top:13px; font-size:8px; color:#59655e; }
            .reference { font-size:9px; letter-spacing:.2px; word-break:break-all; }
            bdi { unicode-bidi:isolate; }
            .compact main { padding-top:22px; padding-bottom:18px; }
            .compact header { padding-bottom:12px; }
            .compact h1 { font-size:18px; line-height:1.45; margin:5px 0 9px; }
            .compact .eyebrow { margin-top:12px; }
            .compact .details { margin-top:10px; padding-bottom:10px; }
            .compact .stub { margin-top:12px; }
            .compact .seat { font-size:40px; }
            .compact .instructions { margin-top:13px; padding-top:10px; }
            .group main { padding:18px 24px 12px; }
            .group .instructions { margin-top:10px; padding-top:8px; }
            .group .seat { font-size:18px; line-height:1.3; }
            .group .stub > div { min-width:0; }
            .group .tier .value { font-size:11px; line-height:1.35; }
            </style></head><body class="{{compact}}"><main>
              <header class="row"><div class="brand">TICKETFLOW</div><div class="tag ar" lang="ar">تذكرة دخول<br><span lang="en" dir="ltr">{{admission}}</span></div></header>
              <div class="row eyebrow"><span>YOUR NIGHT. YOUR SEAT.</span><span class="ar" lang="ar">ليلتك إلها مقعد.</span></div>
              <h1 dir="auto">{{H(ticket.Event.Title)}}</h1>
              <section class="venue"><div class="row label"><span>VENUE</span><span lang="ar" class="ar">المكان</span></div><div class="value" dir="auto">{{H(ticket.Event.Venue)}}</div></section>
              <section class="details"><div class="row label"><span>EVENT DATE &amp; TIME</span><span class="ar" lang="ar">موعد الفعالية</span></div><div class="row"><div class="value">{{englishDate}}</div><div class="value ar" lang="ar">{{arabicDate}}</div></div><div class="time"><bdi>{{time}}</bdi></div><div class="row label"><span>Time shown in UTC</span><span class="ar" lang="ar">الوقت بالتوقيت العالمي UTC</span></div></section>
              <section class="stub"><div><div class="row label"><span>SEAT(S)</span><span lang="ar" class="ar">المقاعد</span></div><div class="seat"><bdi>{{H(ticket.SeatLabel)}}</bdi></div><div class="tier"><div class="row label"><span>TIER</span><span lang="ar" class="ar">الفئة</span></div><div class="value" dir="auto">{{H(ticket.Tier)}}</div></div><div class="paid"><div class="row label"><span>PAID / DEMO</span><span lang="ar" class="ar">مدفوع / تجريبي</span></div><div class="amount"><bdi>{{amount}} {{H(ticket.Currency)}}</bdi></div></div></div><div><img class="qr" src="data:image/png;base64,{{image}}" alt="Signed admission QR"><div class="qr-note">SCAN AT THE VENUE<br><span lang="ar" dir="rtl">للمسح عند الدخول</span></div></div></section>
              <section class="instructions"><p>Present this ticket at the venue. Keep your QR private.</p><p lang="ar" class="ar">أبرز هذه التذكرة عند الدخول، واحتفظ برمز QR لنفسك.</p><p>This is a demo booking. No real payment was taken.</p><p lang="ar" class="ar">هذا حجز تجريبي، ولم يتم خصم أي مبلغ فعلي.</p></section>
              <footer><div class="row"><span>BOOKING REFERENCE</span><span lang="ar" class="ar">رقم الحجز</span></div><div class="reference" dir="ltr">{{ticket.OrderId:D}}</div><div class="row"><span>English + العربية</span><span>TicketFlow / 01</span></div></footer>
            </main></body></html>
            """;
    }

    public static string Bundle(IReadOnlyList<TicketView> tickets)
    {
        var html = Html(tickets[0]);
        if (tickets.Count == 1) return html;
        static string Main(string document)
        {
            var start = document.IndexOf("<main>", StringComparison.Ordinal);
            var end = document.IndexOf("</main>", start, StringComparison.Ordinal) + 7;
            return document[start..end];
        }
        return html.Replace(Main(html), string.Join("", tickets.Select(t => Main(Html(t)))), StringComparison.Ordinal)
            .Replace("</style>", "main { break-after: page; } main:last-child { break-after: auto; }</style>", StringComparison.Ordinal);
    }

    private static string H(string value) => WebUtility.HtmlEncode(value);
    private static string Font(string family, string resource, int weight)
    {
        using var stream = typeof(TicketPdfTemplate).Assembly.GetManifestResourceStream("TicketFlow.Pdf." + resource + ".ttf")!;
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return $"@font-face{{font-family:'{family}';font-style:normal;font-weight:{weight};src:url(data:font/ttf;base64,{Convert.ToBase64String(bytes.ToArray())}) format('truetype');}}";
    }
}
