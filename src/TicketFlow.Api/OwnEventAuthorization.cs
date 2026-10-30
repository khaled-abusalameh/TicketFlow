using Microsoft.AspNetCore.Authorization;
using TicketFlow.Application.Organizing;

namespace TicketFlow.Api;

internal sealed class OwnEventRequirement : IAuthorizationRequirement;

internal sealed class OwnEventAuthorization : AuthorizationHandler<OwnEventRequirement, EventOwner>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, OwnEventRequirement requirement, EventOwner resource)
    {
        if (Guid.TryParse(context.User.FindFirst("sub")?.Value, out var user) && user == resource.OrganizerId && context.User.IsInRole("Organizer"))
            context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
