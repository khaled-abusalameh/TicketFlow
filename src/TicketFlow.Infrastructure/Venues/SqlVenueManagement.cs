using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Application.Catalog;
using TicketFlow.Application.Venues;
using TicketFlow.Domain.Booking;
using TicketFlow.Domain.Common;
using TicketFlow.Domain.Events;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Infrastructure.Venues;

public sealed class SqlVenueManagement(IDbContextFactory<TicketFlowDbContext> contexts, TimeProvider clock) : IVenueManagement
{
    private static Result<T> Denied<T>() => Result<T>.Failure("management.forbidden", "This account does not have permission for this resource.");
    private static Result<T> Invalid<T>(string message) => Result<T>.Failure("management.validation", message);
    private static string Permission(UserRecord u) => u.IsAdministrator ? "Administrator" : u.CanManageVenues ? "VenueManager" : u.Role;
    private static bool Text(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= max;
    private static HallView View(HallRecord h) => new(h.Id, h.VenueId, h.Name, h.Rows, h.Columns, h.Tier, h.Revision, h.Active);
    private void Audit(TicketFlowDbContext db, Guid actor, string action, string target)
        => db.Add(new ManagementAuditRecord { Id = Guid.NewGuid(), ActorId = actor, Action = action, Target = target, At = clock.GetUtcNow() });

    private static async Task<bool> ManageAsync(TicketFlowDbContext db, UserRecord user, Guid venue, CancellationToken ct)
        => user.IsAdministrator || (user.CanManageVenues && await db.Set<VenueMembership>().AnyAsync(x => x.VenueId == venue && x.UserId == user.Id && x.Permission == "Manager", ct));
    private static async Task<bool> ReadAsync(TicketFlowDbContext db, UserRecord user, Guid venue, CancellationToken ct)
        => await ManageAsync(db, user, venue, ct) || (user.Role == "Organizer" && await db.Set<VenueMembership>().AnyAsync(x => x.VenueId == venue && x.UserId == user.Id && x.Permission == "Organizer", ct));

    private async Task<Result<T>> WriteAsync<T>(Guid actor, Func<TicketFlowDbContext, UserRecord, Task<Result<T>>> action, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        // Low-volume management writes share a lock: revocation, layout snapshots and bookings serialize.
        await db.Database.ExecuteSqlRawAsync("DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource='ticketflow:management', @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=5000; IF @r<0 THROW 51003, 'Management busy', 1;", ct);
        var user = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        if (user is null) return Denied<T>();
        var result = await action(db, user);
        if (!result.IsSuccess) return result;
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateConcurrencyException) { return Result<T>.Failure("management.conflict", "The resource changed. Reload before saving."); }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        { return Result<T>.Failure("management.conflict", "This name or event slug already exists."); }
        return result;
    }

    public async Task<ManagementAccess> AccessAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var u = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        return new(u?.IsAdministrator == true, u?.CanManageVenues == true, u?.Role == "Organizer" || u?.IsAdministrator == true) { Inspector = u?.Role == "Inspector" || u?.IsAdministrator == true };
    }

    public async Task<Result<IReadOnlyList<ManagedUser>>> UsersAsync(Guid actor, string? email, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await db.Set<UserRecord>().AnyAsync(x => x.Id == actor && x.IsAdministrator, ct)) return Denied<IReadOnlyList<ManagedUser>>();
        if (email?.Length > 254) return Invalid<IReadOnlyList<ManagedUser>>("Use an email up to 254 characters.");
        var query = db.Set<UserRecord>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(email)) { var filter = email.Trim().ToUpperInvariant(); query = query.Where(x => x.Email.Contains(filter)); }
        var users = await query.OrderBy(x => x.Email).Take(50).ToListAsync(ct);
        return Result<IReadOnlyList<ManagedUser>>.Success(users.Select(u => new ManagedUser(u.Id, u.Email, u.DisplayName, Permission(u))).ToArray());
    }

    public Task<Result<Unit>> PermissionAsync(Guid actor, PermissionChange change, CancellationToken ct)
        => WriteAsync<Unit>(actor, async (db, user) =>
        {
            if (!user.IsAdministrator) return Denied<Unit>();
            if (!Text(change.Email, 254) || change.Permission is not ("Customer" or "Organizer" or "Inspector" or "VenueManager" or "Administrator")) return Invalid<Unit>("Choose a registered account and a supported permission.");
            var email = change.Email.Trim().ToUpperInvariant();
            var target = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Email == email, ct);
            if (target is null) return Result<Unit>.Failure("user.not_found", "Ask this person to register first.");
            if (Permission(target) == change.Permission) return Result<Unit>.Success(Unit.Value);
            if (actor == target.Id && change.Permission != "Administrator") return Invalid<Unit>("An administrator cannot remove their own administrator access.");
            target.IsAdministrator = change.Permission == "Administrator";
            target.CanManageVenues = change.Permission == "VenueManager";
            target.Role = change.Permission is "Organizer" or "Inspector" ? change.Permission : "Customer";
            // Removing membership prevents a later re-promotion from silently restoring old scoped grants.
            db.RemoveRange(await db.Set<VenueMembership>().Where(x => x.UserId == target.Id).ToListAsync(ct));
            foreach (var family in await db.Set<RefreshFamily>().Where(x => x.UserId == target.Id && x.RevokedAt == null).ToListAsync(ct)) family.RevokedAt = clock.GetUtcNow();
            Audit(db, actor, "user.permission", target.Id + ":" + change.Permission);
            return Result<Unit>.Success(Unit.Value);
        }, ct);

    public async Task<Result<IReadOnlyList<ManagementAudit>>> AuditAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        if (!await db.Set<UserRecord>().AnyAsync(x => x.Id == actor && x.IsAdministrator, ct)) return Denied<IReadOnlyList<ManagementAudit>>();
        return Result<IReadOnlyList<ManagementAudit>>.Success(await db.Set<ManagementAuditRecord>().OrderByDescending(x => x.At).ThenBy(x => x.Id).Take(100)
            .Select(x => new ManagementAudit(x.Id, x.ActorId, x.Action, x.Target, x.At)).ToListAsync(ct));
    }

    public async Task<Result<IReadOnlyList<VenueView>>> VenuesAsync(Guid actor, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var u = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        if (u is null) return Denied<IReadOnlyList<VenueView>>();
        var memberships = await db.Set<VenueMembership>().Where(x => x.UserId == actor).ToListAsync(ct);
        var readable = memberships.Where(x => (u.CanManageVenues && x.Permission == "Manager") || (u.Role == "Organizer" && x.Permission == "Organizer")).Select(x => x.VenueId).ToArray();
        var venues = await db.Set<VenueRecord>().Where(x => u.IsAdministrator || readable.Contains(x.Id)).OrderBy(x => x.Name).Take(200).ToListAsync(ct);
        return Result<IReadOnlyList<VenueView>>.Success(venues.Select(v => new VenueView(v.Id, v.Name, v.Address, v.Active,
            u.IsAdministrator || (u.CanManageVenues && memberships.Any(m => m.VenueId == v.Id && m.Permission == "Manager")))).ToArray());
    }

    public Task<Result<VenueView>> CreateVenueAsync(Guid actor, VenueDraft draft, CancellationToken ct)
        => WriteAsync<VenueView>(actor, (db, u) =>
        {
            if (!u.IsAdministrator && !u.CanManageVenues) return Task.FromResult(Denied<VenueView>());
            if (!Text(draft.Name, 100) || !Text(draft.Address, 300)) return Task.FromResult(Invalid<VenueView>("A venue name (100) and address (300) are required."));
            var v = new VenueRecord { Id = Guid.NewGuid(), Name = draft.Name.Trim(), Address = draft.Address.Trim() };
            db.Add(v); db.Add(new VenueMembership { VenueId = v.Id, UserId = actor, Permission = "Manager" });
            Audit(db, actor, "venue.create", v.Id.ToString());
            return Task.FromResult(Result<VenueView>.Success(new(v.Id, v.Name, v.Address, true, true)));
        }, ct);

    public Task<Result<Unit>> UpdateVenueAsync(Guid actor, Guid venue, VenueDraft draft, bool active, CancellationToken ct)
        => WriteAsync<Unit>(actor, async (db, u) =>
        {
            if (!await ManageAsync(db, u, venue, ct)) return Denied<Unit>();
            if (!Text(draft.Name, 100) || !Text(draft.Address, 300)) return Invalid<Unit>("A valid venue name and address are required.");
            var v = await db.Set<VenueRecord>().SingleOrDefaultAsync(x => x.Id == venue, ct);
            if (v is null) return Result<Unit>.Failure("venue.not_found", "Venue not found.");
            v.Name = draft.Name.Trim(); v.Address = draft.Address.Trim(); v.Active = active;
            Audit(db, actor, "venue.update", venue + ":active=" + active);
            return Result<Unit>.Success(Unit.Value);
        }, ct);

    public async Task<Result<IReadOnlyList<VenueMember>>> MembersAsync(Guid actor, Guid venue, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var u = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        if (u is null || !await ManageAsync(db, u, venue, ct)) return Denied<IReadOnlyList<VenueMember>>();
        return Result<IReadOnlyList<VenueMember>>.Success(await (from m in db.Set<VenueMembership>()
                                                                 join person in db.Set<UserRecord>() on m.UserId equals person.Id
                                                                 where m.VenueId == venue
                                                                 orderby person.Email
                                                                 select new VenueMember(person.Id, person.Email, person.DisplayName, m.Permission)).Take(200).ToListAsync(ct));
    }

    public Task<Result<Unit>> MemberAsync(Guid actor, Guid venue, MemberChange change, CancellationToken ct)
        => WriteAsync<Unit>(actor, async (db, u) =>
        {
            if (!await ManageAsync(db, u, venue, ct)) return Denied<Unit>();
            if (!Text(change.Email, 254) || change.Permission is not ("Manager" or "Organizer" or "Inspector")) return Invalid<Unit>("Choose a registered manager or organizer.");
            if (change.Permission == "Manager" && !u.IsAdministrator) return Denied<Unit>();
            if (!await db.Set<VenueRecord>().AnyAsync(x => x.Id == venue, ct)) return Result<Unit>.Failure("venue.not_found", "Venue not found.");
            var email = change.Email.Trim().ToUpperInvariant();
            var person = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Email == email, ct);
            if (person is null) return Result<Unit>.Failure("user.not_found", "Ask this person to register first.");
            if ((change.Permission == "Manager" && !person.CanManageVenues) || (change.Permission == "Organizer" && person.Role != "Organizer") || (change.Permission == "Inspector" && person.Role != "Inspector")) return Invalid<Unit>("The administrator must approve the matching account permission first.");
            var m = await db.Set<VenueMembership>().SingleOrDefaultAsync(x => x.VenueId == venue && x.UserId == person.Id, ct);
            if (m?.Permission == "Manager" && !u.IsAdministrator) return Denied<Unit>();
            if (m is null) db.Add(new VenueMembership { VenueId = venue, UserId = person.Id, Permission = change.Permission });
            else m.Permission = change.Permission;
            Audit(db, actor, "venue.member", venue + ":" + person.Id + ":" + change.Permission);
            return Result<Unit>.Success(Unit.Value);
        }, ct);

    public Task<Result<Unit>> RemoveMemberAsync(Guid actor, Guid venue, Guid user, CancellationToken ct)
        => WriteAsync<Unit>(actor, async (db, u) =>
        {
            if (!await ManageAsync(db, u, venue, ct)) return Denied<Unit>();
            var m = await db.Set<VenueMembership>().SingleOrDefaultAsync(x => x.VenueId == venue && x.UserId == user, ct);
            if (m is null) return Result<Unit>.Failure("member.not_found", "Membership not found.");
            if (m.Permission == "Manager" && !u.IsAdministrator) return Denied<Unit>();
            db.Remove(m); Audit(db, actor, "venue.member.remove", venue + ":" + user);
            return Result<Unit>.Success(Unit.Value);
        }, ct);

    public async Task<Result<IReadOnlyList<HallView>>> HallsAsync(Guid actor, Guid venue, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var u = await db.Set<UserRecord>().SingleOrDefaultAsync(x => x.Id == actor, ct);
        if (u is null || !await ReadAsync(db, u, venue, ct)) return Denied<IReadOnlyList<HallView>>();
        var halls = await db.Set<HallRecord>().Where(x => x.VenueId == venue).OrderBy(x => x.Name).Take(100).ToListAsync(ct);
        return Result<IReadOnlyList<HallView>>.Success(halls.Select(View).ToArray());
    }

    public Task<Result<HallView>> SaveHallAsync(Guid actor, Guid venue, Guid? hall, HallDraft draft, bool active, CancellationToken ct)
        => WriteAsync<HallView>(actor, async (db, u) =>
        {
            if (!await ManageAsync(db, u, venue, ct)) return Denied<HallView>();
            if (!Text(draft.Name, 50) || !Text(draft.Tier, 40) || draft.Rows is < 1 or > 26 || draft.Columns is < 1 or > 40) return Invalid<HallView>("Use a name (50), tier (40), 1–26 rows and 1–40 seats per row.");
            if (!await db.Set<VenueRecord>().AnyAsync(x => x.Id == venue, ct)) return Result<HallView>.Failure("venue.not_found", "Venue not found.");
            HallRecord h;
            if (hall is null) { h = new HallRecord { Id = Guid.NewGuid(), VenueId = venue }; db.Add(h); }
            else
            {
                var found = await db.Set<HallRecord>().SingleOrDefaultAsync(x => x.Id == hall && x.VenueId == venue, ct);
                if (found is null) return Result<HallView>.Failure("hall.not_found", "Hall not found.");
                h = found;
                if (h.Revision != draft.Revision) return Result<HallView>.Failure("hall.conflict", "The layout changed. Reload it before editing.");
                h.Revision++;
            }
            h.Name = draft.Name.Trim(); h.Rows = draft.Rows; h.Columns = draft.Columns; h.Tier = draft.Tier.Trim(); h.Active = active;
            Audit(db, actor, hall is null ? "hall.create" : "hall.update", h.Id + ":revision=" + h.Revision);
            return Result<HallView>.Success(View(h));
        }, ct);

    public Task<Result<EventDetails>> CreateEventAsync(Guid actor, ManagedEventDraft draft, CancellationToken ct)
        => WriteAsync<EventDetails>(actor, async (db, u) =>
        {
            if (u.Role != "Organizer" && !u.IsAdministrator) return Denied<EventDetails>();
            var h = await db.Set<HallRecord>().SingleOrDefaultAsync(x => x.Id == draft.HallId, ct);
            if (h is null || !await ReadAsync(db, u, h.VenueId, ct)) return Denied<EventDetails>();
            var venue = await db.Set<VenueRecord>().SingleAsync(x => x.Id == h.VenueId, ct);
            if (!h.Active || !venue.Active) return Result<EventDetails>.Failure("hall.inactive", "This venue or hall is not accepting new events.");
            if (h.Revision != draft.HallRevision) return Result<EventDetails>.Failure("hall.conflict", "The layout changed. Reload before creating the event.");
            if (draft.EndsAt <= draft.StartsAt || draft.EndsAt - draft.StartsAt > TimeSpan.FromDays(7)) return Invalid<EventDetails>("Choose an end time after the start, at most seven days later.");
            if (await db.Set<HallBooking>().AnyAsync(x => x.HallId == h.Id && x.StartsAt < draft.EndsAt && draft.StartsAt < x.EndsAt, ct)) return Result<EventDetails>.Failure("hall.conflict", "Another draft or published event occupies this hall during that interval.");
            var money = Money.Create(draft.Amount, draft.Currency);
            if (!money.IsSuccess) return Result<EventDetails>.Failure(money.Error!);
            var scheduled = Event.Schedule(new CustomerId(actor), draft.Slug, draft.Title, venue.Name + " / " + h.Name, draft.StartsAt, clock.GetUtcNow());
            if (!scheduled.IsSuccess) return Result<EventDetails>.Failure(scheduled.Error!);
            var show = scheduled.Value;
            db.Add(show);
            for (var row = 0; row < h.Rows; row++) for (var col = 1; col <= h.Columns; col++)
                db.Add(Seat.Create(show.Id, $"{(char)('A' + row)}{col:00}", h.Tier, Money.Create(money.Value.Amount, money.Value.Currency).Value).Value);
            db.Add(new HallBooking { EventId = show.Id.Value, HallId = h.Id, HallRevision = h.Revision, StartsAt = draft.StartsAt, EndsAt = draft.EndsAt });
            Audit(db, actor, "event.create.from-hall", show.Id.ToString());
            return Result<EventDetails>.Success(new(show.Id.Value, show.Slug, show.Title, show.Venue, show.StartsAt));
        }, ct);
}
