using System.Security.Cryptography;
using System.Text;
using TicketFlow.Infrastructure.Security;
namespace TicketFlow.Infrastructure.Experience;

public static class TicketCode
{
    public static string Create(JwtSettings settings, Guid orderId, Guid customerId)
    {
        var data = Encoding.UTF8.GetBytes("ticketflow:ticket:v1:" + orderId.ToString("D") + ":" + customerId.ToString("D"));
        return "TF1." + orderId.ToString("N") + "." + Convert.ToHexString(HMACSHA256.HashData(settings.SigningKey, data));
    }
    public static bool TryOrder(string? code, out Guid orderId)
    {
        orderId = Guid.Empty;
        return code is { Length: 101 } && code.StartsWith("TF1.", StringComparison.Ordinal) && code[36] == '.' && Guid.TryParseExact(code.AsSpan(4, 32), "N", out orderId);
    }
    public static bool Valid(JwtSettings settings, string code, Guid orderId, Guid customerId)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Create(settings, orderId, customerId)), Encoding.UTF8.GetBytes(code));
}
