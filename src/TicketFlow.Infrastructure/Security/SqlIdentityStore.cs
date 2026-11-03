using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Security;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;

namespace TicketFlow.Infrastructure.Security;

public sealed class SqlIdentityStore(IDbContextFactory<TicketFlowDbContext> contexts, PasswordHasher<UserRecord> passwords, JwtTokens tokens, TimeProvider clock) : IIdentityStore
{
    private readonly string dummyHash = passwords.HashPassword(new UserRecord(), Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public async Task<Result<AuthSession>> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        if (IdentityValidation.Registration(request).Count > 0) return Result<AuthSession>.Failure("auth.validation", "Review the registration fields.");
        // Public registration never grants operational privileges, including old clients sending Organizer=true.
        var user = new UserRecord { Id = Guid.NewGuid(), Email = request.Email.Trim().ToUpperInvariant(), DisplayName = request.DisplayName.Trim(), Role = "Customer" };
        user.PasswordHash = passwords.HashPassword(user, request.Password);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        db.Add(user);
        var session = StartSession(db, user);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
        { return Result<AuthSession>.Failure("auth.email_taken", "This email is already registered. Sign in instead."); }
        return Result<AuthSession>.Success(session);
    }

    public async Task<Result<AuthSession>> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        if (IdentityValidation.Login(request).Count > 0) return InvalidCredentials();
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var email = request.Email.Trim().ToUpperInvariant();
        var user = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Email == email, cancellationToken);
        var verification = passwords.VerifyHashedPassword(user ?? new UserRecord(), user?.PasswordHash ?? dummyHash, request.Password);
        if (user is null || verification == PasswordVerificationResult.Failed) return InvalidCredentials();
        if (verification == PasswordVerificationResult.SuccessRehashNeeded) user.PasswordHash = passwords.HashPassword(user, request.Password);
        var session = StartSession(db, user);
        await db.SaveChangesAsync(cancellationToken);
        return Result<AuthSession>.Success(session);
    }

    public async Task<Result<AuthSession>> RefreshAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length != 43) return InvalidRefresh();
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var hash = Hash(token);
        var familyId = await db.Set<RefreshCredential>().Where(x => x.Hash == hash).Select(x => (Guid?)x.FamilyId).SingleOrDefaultAsync(cancellationToken);
        if (familyId is null) return InvalidRefresh();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockFamilyAsync(db, familyId.Value, cancellationToken);
        var credential = await db.Set<RefreshCredential>().SingleAsync(x => x.Hash == hash, cancellationToken);
        var family = await db.Set<RefreshFamily>().SingleAsync(x => x.Id == familyId.Value, cancellationToken);
        var now = clock.GetUtcNow();
        if (credential.ConsumedAt is not null)
        {
            family.RevokedAt = now;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Result<AuthSession>.Failure("auth.refresh_reused", "This session has ended. Sign in again.");
        }
        if (family.RevokedAt is not null || family.ExpiresAt <= now) return InvalidRefresh();
        var user = await db.Set<UserRecord>().SingleAsync(x => x.Id == family.UserId, cancellationToken);
        var next = NewRefreshToken();
        credential.ConsumedAt = now;
        credential.ReplacedByHash = Hash(next);
        db.Add(new RefreshCredential { Hash = credential.ReplacedByHash, FamilyId = family.Id, CreatedAt = now });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Result<AuthSession>.Success(Session(user, next, family.ExpiresAt));
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        if (token.Length != 43) return;
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var hash = Hash(token);
        var id = await db.Set<RefreshCredential>().Where(x => x.Hash == hash).Select(x => (Guid?)x.FamilyId).SingleOrDefaultAsync(cancellationToken);
        if (id is null) return;
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await LockFamilyAsync(db, id.Value, cancellationToken);
        var family = await db.Set<RefreshFamily>().SingleAsync(x => x.Id == id.Value, cancellationToken);
        family.RevokedAt = clock.GetUtcNow();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private AuthSession StartSession(TicketFlowDbContext db, UserRecord user)
    {
        var now = clock.GetUtcNow();
        var family = new RefreshFamily { Id = Guid.NewGuid(), UserId = user.Id, ExpiresAt = now.AddDays(30) };
        var refresh = NewRefreshToken();
        db.AddRange(family, new RefreshCredential { Hash = Hash(refresh), FamilyId = family.Id, CreatedAt = now });
        return Session(user, refresh, family.ExpiresAt);
    }

    private AuthSession Session(UserRecord user, string refresh, DateTimeOffset expires)
    {
        var access = tokens.Issue(user.Id, user.Role);
        return new AuthSession(access.Token, access.ExpiresAt, refresh, expires, new UserInfo(user.Id, user.DisplayName, user.Role));
    }

    private static string NewRefreshToken() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    private static Result<AuthSession> InvalidRefresh() => Result<AuthSession>.Failure("auth.refresh_invalid", "This session has ended. Sign in again.");
    private static Result<AuthSession> InvalidCredentials() => Result<AuthSession>.Failure("auth.credentials", "Email or password is incorrect.");
    private static Task<int> LockFamilyAsync(TicketFlowDbContext db, Guid id, CancellationToken ct)
    {
        var resource = "ticketflow:refresh:" + id.ToString("D");
        return db.Database.ExecuteSqlInterpolatedAsync($"DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource={resource}, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r < 0 THROW 51004, 'Session is busy', 1;", ct);
    }
}
