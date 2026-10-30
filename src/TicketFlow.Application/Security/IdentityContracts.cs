using System.Net.Mail;
using TicketFlow.Domain.Common;

namespace TicketFlow.Application.Security;

public sealed record RegisterRequest(string Email, string Password, string DisplayName, bool Organizer);
public sealed record LoginRequest(string Email, string Password);
public sealed record UserInfo(Guid Id, string DisplayName, string Role);
public sealed record AuthSession(string AccessToken, DateTimeOffset ExpiresAt, string RefreshToken, DateTimeOffset RefreshExpiresAt, UserInfo User);
public sealed record AuthResponse(string AccessToken, DateTimeOffset ExpiresAt, UserInfo User);

public interface IIdentityStore
{
    Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken);
    Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken cancellationToken);
    Task<Result<AuthSession>> RefreshAsync(string token, CancellationToken cancellationToken);
    Task RevokeAsync(string token, CancellationToken cancellationToken);
}

public static class IdentityValidation
{
    public static Dictionary<string, string[]> Registration(RegisterRequest request)
    {
        var errors = Login(new LoginRequest(request.Email, request.Password));
        if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Trim().Length > 80)
            errors["displayName"] = ["Enter a display name of 1–80 characters."];
        if (request.Password is null || request.Password.Length < 12)
            errors["password"] = ["Use at least 12 characters. Spaces and Arabic characters are welcome."];
        return errors;
    }

    public static Dictionary<string, string[]> Login(LoginRequest request)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Email) || request.Email.Length > 254 || !MailAddress.TryCreate(request.Email.Trim(), out var email)
            || !string.Equals(email.Address, request.Email.Trim(), StringComparison.Ordinal)) errors["email"] = ["Enter a valid email address."];
        if (string.IsNullOrEmpty(request.Password) || request.Password.Length > 128) errors["password"] = ["Enter a password of at most 128 characters."];
        return errors;
    }
}
