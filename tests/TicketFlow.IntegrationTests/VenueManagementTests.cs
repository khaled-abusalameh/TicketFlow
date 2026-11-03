using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TicketFlow.Application.Security;
using TicketFlow.Application.Venues;
using TicketFlow.Domain.Common;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;
using TicketFlow.Infrastructure.Venues;

namespace TicketFlow.IntegrationTests;

[Trait("Category", "Container")]
[Collection("SQL Server")]
public sealed class VenueManagementTests(SqlServerFixture fixture)
{
    private SqlVenueManagement Store() => new(new Factory(fixture), TimeProvider.System);
    private async Task<UserRecord> UserAsync(string permission)
    {
        var u = new UserRecord
        {
            Id = Guid.NewGuid(),
            Email = Guid.NewGuid().ToString("N").ToUpperInvariant() + "@EXAMPLE.TEST",
            DisplayName = "Venue test",
            Role = permission == "Organizer" ? "Organizer" : "Customer",
            IsAdministrator = permission == "Administrator",
            CanManageVenues = permission == "VenueManager",
            PasswordHash = "fixture-no-login"
        };
        await using var db = fixture.CreateContext(); db.Add(u); await db.SaveChangesAsync(); return u;
    }
    private async Task<(UserRecord Admin, UserRecord Manager, UserRecord Organizer, VenueView Venue, HallView Hall)> SetupAsync()
    {
        var a = await UserAsync("Administrator"); var m = await UserAsync("VenueManager"); var o = await UserAsync("Organizer");
        var s = Store(); var venue = (await s.CreateVenueAsync(m.Id, new("مسرح الاختبار", "عمّان"), default)).Value;
        Assert.True((await s.MemberAsync(m.Id, venue.Id, new(o.Email, "Organizer"), default)).IsSuccess);
        var hall = (await s.SaveHallAsync(m.Id, venue.Id, null, new("قاعة ألف", 2, 3, "General", 0), true, default)).Value;
        return (a, m, o, venue, hall);
    }
    private static ManagedEventDraft Draft(HallView h, DateTimeOffset? start = null) => new(h.Id, h.Revision, "venue-" + Guid.NewGuid().ToString("N"), "Hall event",
        start ?? DateTimeOffset.UtcNow.AddDays(30), (start ?? DateTimeOffset.UtcNow.AddDays(30)).AddHours(2), 12.5m, "JOD");

    [Fact]
    public async Task Public_registration_cannot_self_assign_organizer_or_management_access()
    {
        await using var host = new ConfiguredApiFactory(fixture); using var http = host.CreateClient();
        var registered = await http.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(Guid.NewGuid() + "@example.test", "A safe registration passphrase", "User", true));
        registered.EnsureSuccessStatusCode(); var session = (await registered.Content.ReadFromJsonAsync<AuthResponse>())!;
        Assert.Equal("Customer", session.User.Role);
        http.DefaultRequestHeaders.Authorization = new("Bearer", session.AccessToken);
        var access = await http.GetFromJsonAsync<ManagementAccess>("/api/v1/management/access");
        Assert.Equal(new(false, false, false), access);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/management/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync("/api/v1/management/venues", new VenueDraft("Venue", "Address"))).StatusCode);
    }

    [Fact]
    public async Task Venue_scope_blocks_cross_tenant_reads_writes_and_privilege_escalation()
    {
        var f = await SetupAsync(); var stranger = await UserAsync("VenueManager"); var s = Store();
        Assert.Empty((await s.VenuesAsync(stranger.Id, default)).Value);
        Assert.Equal("management.forbidden", (await s.HallsAsync(stranger.Id, f.Venue.Id, default)).Error!.Code);
        Assert.False((await s.SaveHallAsync(stranger.Id, f.Venue.Id, null, new("Other", 2, 2, "General", 0), true, default)).IsSuccess);
        Assert.False((await s.MemberAsync(f.Manager.Id, f.Venue.Id, new(stranger.Email, "Manager"), default)).IsSuccess);
        Assert.False((await s.PermissionAsync(f.Manager.Id, new(stranger.Email, "Administrator"), default)).IsSuccess);
        Assert.False((await s.MembersAsync(f.Organizer.Id, f.Venue.Id, default)).IsSuccess);
        Assert.True((await s.MemberAsync(f.Admin.Id, f.Venue.Id, new(stranger.Email, "Manager"), default)).IsSuccess);
        Assert.Single((await s.HallsAsync(stranger.Id, f.Venue.Id, default)).Value);
    }

    [Fact]
    public async Task Concurrent_interval_bookings_have_one_winner_and_layout_edits_preserve_its_seats()
    {
        var f = await SetupAsync(); var s = Store(); var start = DateTimeOffset.UtcNow.AddDays(30);
        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => s.CreateEventAsync(f.Organizer.Id, Draft(f.Hall, start), default)));
        var winner = Assert.Single(results, x => x.IsSuccess).Value;
        Assert.All(results.Where(x => !x.IsSuccess), x => Assert.Equal("hall.conflict", x.Error!.Code));
        var revised = await s.SaveHallAsync(f.Manager.Id, f.Venue.Id, f.Hall.Id, new(f.Hall.Name, 3, 4, "Premium", f.Hall.Revision), true, default);
        Assert.True(revised.IsSuccess);
        Assert.False((await s.SaveHallAsync(f.Manager.Id, f.Venue.Id, f.Hall.Id, new(f.Hall.Name, 1, 1, "General", f.Hall.Revision), true, default)).IsSuccess);
        Assert.False((await s.CreateEventAsync(f.Organizer.Id, Draft(f.Hall, start.AddDays(1)), default)).IsSuccess);
        Assert.True((await s.CreateEventAsync(f.Organizer.Id, Draft(revised.Value, start.AddHours(2)), default)).IsSuccess);
        await using var db = fixture.CreateContext();
        var seats = await db.Seats.Where(x => x.EventId == new EventId(winner.Id)).ToListAsync();
        Assert.Equal(6, seats.Count); Assert.All(seats, x => Assert.Equal("General", x.Tier));
        Assert.Equal(1, (await db.Set<HallBooking>().SingleAsync(x => x.EventId == winner.Id)).HallRevision);
    }

    [Fact]
    public async Task Scoped_revocation_and_archival_block_new_events_without_deleting_history()
    {
        var f = await SetupAsync(); var s = Store();
        Assert.True((await s.CreateEventAsync(f.Organizer.Id, Draft(f.Hall), default)).IsSuccess);
        Assert.True((await s.RemoveMemberAsync(f.Manager.Id, f.Venue.Id, f.Organizer.Id, default)).IsSuccess);
        Assert.False((await s.CreateEventAsync(f.Organizer.Id, Draft(f.Hall, DateTimeOffset.UtcNow.AddDays(40)), default)).IsSuccess);
        Assert.True((await s.MemberAsync(f.Manager.Id, f.Venue.Id, new(f.Organizer.Email, "Organizer"), default)).IsSuccess);
        Assert.True((await s.UpdateVenueAsync(f.Manager.Id, f.Venue.Id, new(f.Venue.Name, f.Venue.Address), false, default)).IsSuccess);
        Assert.Equal("hall.inactive", (await s.CreateEventAsync(f.Organizer.Id, Draft(f.Hall, DateTimeOffset.UtcNow.AddDays(40)), default)).Error!.Code);
        await using var db = fixture.CreateContext(); Assert.Single(await db.Set<HallBooking>().Where(x => x.HallId == f.Hall.Id).ToListAsync());
    }

    [Fact]
    public async Task Permission_revocation_blocks_an_existing_access_token_and_records_actor()
    {
        var f = await SetupAsync(); var s = Store();
        await using var host = new ConfiguredApiFactory(fixture); using var http = host.CreateClient();
        http.DefaultRequestHeaders.Authorization = new("Bearer", host.Services.GetRequiredService<JwtTokens>().Issue(f.Organizer.Id, "Organizer").Token);
        Assert.Equal(HttpStatusCode.OK, (await http.GetAsync("/api/v1/organizer/dashboard")).StatusCode);
        Assert.True((await s.PermissionAsync(f.Admin.Id, new(f.Organizer.Email, "Customer"), default)).IsSuccess);
        Assert.Equal(HttpStatusCode.Forbidden, (await http.GetAsync("/api/v1/organizer/dashboard")).StatusCode);
        Assert.Empty((await s.VenuesAsync(f.Organizer.Id, default)).Value);
        Assert.False((await s.PermissionAsync(f.Admin.Id, new(f.Admin.Email, "Customer"), default)).IsSuccess);
        Assert.Contains((await s.AuditAsync(f.Admin.Id, default)).Value, a => a.ActorId == f.Admin.Id && a.Action == "user.permission" && a.Target == f.Organizer.Id + ":Customer");
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(27, 2)]
    [InlineData(2, 41)]
    public async Task Invalid_layouts_do_not_write_partial_halls(int rows, int columns)
    {
        var f = await SetupAsync(); var s = Store();
        Assert.False((await s.SaveHallAsync(f.Manager.Id, f.Venue.Id, null, new("Invalid", rows, columns, "General", 0), true, default)).IsSuccess);
        Assert.Single((await s.HallsAsync(f.Manager.Id, f.Venue.Id, default)).Value);
    }

    private sealed class Factory(SqlServerFixture fixture) : IDbContextFactory<TicketFlowDbContext>
    {
        public TicketFlowDbContext CreateDbContext() => fixture.CreateContext();
    }
}
