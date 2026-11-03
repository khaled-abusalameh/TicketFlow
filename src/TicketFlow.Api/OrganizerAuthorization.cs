using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using TicketFlow.Infrastructure.Persistence;
using TicketFlow.Infrastructure.Security;

namespace TicketFlow.Api;

internal sealed class CurrentOrganizerRequirement : IAuthorizationRequirement;
internal sealed class OrganizerAuthorization(IDbContextFactory<TicketFlowDbContext> contexts) : AuthorizationHandler<CurrentOrganizerRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, CurrentOrganizerRequirement requirement)
    {
        if (!Guid.TryParse(context.User.FindFirst("sub")?.Value, out var id)) return;
        await using var db = await contexts.CreateDbContextAsync();
        if (await db.Set<UserRecord>().AnyAsync(x => x.Id == id && (x.Role == "Organizer" || x.IsAdministrator))) context.Succeed(requirement);
    }
}
