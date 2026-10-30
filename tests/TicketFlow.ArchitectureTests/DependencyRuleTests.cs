using NetArchTest.Rules;
using TicketFlow.Application;
using TicketFlow.Domain;

namespace TicketFlow.ArchitectureTests;

public sealed class DependencyRuleTests
{
    [Fact]
    public void Domain_has_no_application_infrastructure_or_web_dependencies()
    {
        var result = Types.InAssembly(typeof(DomainAssembly).Assembly)
            .ShouldNot().HaveDependencyOnAny("TicketFlow.Application", "TicketFlow.Infrastructure", "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore")
            .GetResult();
        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_or_api()
    {
        var result = Types.InAssembly(typeof(ApplicationAssembly).Assembly)
            .ShouldNot().HaveDependencyOnAny("TicketFlow.Infrastructure", "TicketFlow.Api")
            .GetResult();
        Assert.True(result.IsSuccessful);
    }
}
