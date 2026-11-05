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
    public static string CreateSeat(JwtSettings settings, Guid orderId, Guid customerId, Guid seatId)
    {
        var data = Encoding.UTF8.GetBytes($"ticketflow:ticket:v2:{orderId:D}:{customerId:D}:{seatId:D}");
        return $"TF2.{orderId:N}.{seatId:N}." + Convert.ToHexString(HMACSHA256.HashData(settings.SigningKey, data));
    }
    public static bool TrySeat(string? code, out Guid orderId, out Guid? seatId)
    {
        seatId = null;
        if (TryOrder(code, out orderId)) return true;
        orderId = Guid.Empty;
        if (code is not { Length: 134 } || !code.StartsWith("TF2.", StringComparison.Ordinal) || code[36] != '.' || code[69] != '.'
            || !Guid.TryParseExact(code.AsSpan(4, 32), "N", out orderId) || !Guid.TryParseExact(code.AsSpan(37, 32), "N", out var seat) || seat == Guid.Empty || orderId == Guid.Empty) return false;
        seatId = seat; return true;
    }
    public static bool ValidSeat(JwtSettings settings, string code, Guid orderId, Guid customerId, Guid seatId)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(CreateSeat(settings, orderId, customerId, seatId)), Encoding.UTF8.GetBytes(code));
    public static bool TryOrder(string? code, out Guid orderId)
    {
        orderId = Guid.Empty;
        return code is { Length: 101 } && code.StartsWith("TF1.", StringComparison.Ordinal) && code[36] == '.' && Guid.TryParseExact(code.AsSpan(4, 32), "N", out orderId);
    }
    public static bool Valid(JwtSettings settings, string code, Guid orderId, Guid customerId)
        => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(Create(settings, orderId, customerId)), Encoding.UTF8.GetBytes(code));
}
