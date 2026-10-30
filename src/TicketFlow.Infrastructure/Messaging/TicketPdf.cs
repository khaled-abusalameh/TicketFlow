using System.Globalization;
using System.Text;
using TicketFlow.Application.Messaging;

namespace TicketFlow.Infrastructure.Messaging;

// Minimal dependency-free PDF receipt. The designed multilingual ticket renderer follows the design approval gate.
public static class TicketPdf
{
    public static byte[] Create(OrderPaidV1 order)
    {
        var lines = new[] { "TICKETFLOW / ADMISSION", "Order: " + order.OrderId, "Event: " + order.EventId,
            "Seat: " + order.SeatId, "Paid: " + order.Amount.ToString("0.###", CultureInfo.InvariantCulture) + " " + order.Currency,
            "Issued: " + order.PaidAt.ToString("u", CultureInfo.InvariantCulture), "Keep this receipt with your account ticket." };
        var content = "BT /F1 12 Tf 50 760 Td 22 TL " + string.Join(" T* ", lines.Select(line => "(" + Escape(line) + ") Tj")) + " ET";
        var objects = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            "<< /Length " + Encoding.ASCII.GetByteCount(content) + " >>\nstream\n" + content + "\nendstream",
        };
        var document = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int> { 0 };
        for (var index = 0; index < objects.Length; index++)
        {
            offsets.Add(Encoding.ASCII.GetByteCount(document.ToString()));
            document.Append(index + 1).Append(" 0 obj\n").Append(objects[index]).Append("\nendobj\n");
        }
        var xref = Encoding.ASCII.GetByteCount(document.ToString());
        document.Append("xref\n0 6\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) document.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        document.Append("trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.ASCII.GetBytes(document.ToString());
    }

    private static string Escape(string value) => value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("(", "\\(", StringComparison.Ordinal).Replace(")", "\\)", StringComparison.Ordinal);
}
