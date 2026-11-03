namespace TicketFlow.Infrastructure.Security;

public sealed class UserRecord
{
    public Guid Id { get; init; }
    public string Email { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "Customer";
    public bool IsAdministrator { get; set; }
    public bool CanManageVenues { get; set; }
}

public sealed class RefreshFamily
{
    public Guid Id { get; init; }
    public Guid UserId { get; init; }
    public DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class RefreshCredential
{
    public string Hash { get; init; } = string.Empty;
    public Guid FamilyId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public string? ReplacedByHash { get; set; }
}
