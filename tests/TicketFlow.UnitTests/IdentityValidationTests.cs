using TicketFlow.Application.Security;

namespace TicketFlow.UnitTests;

public sealed class IdentityValidationTests
{
    [Theory]
    [InlineData("not-an-address", "a sufficiently long password", "Nour", "email")]
    [InlineData("nour@example.test", "short", "Nour", "password")]
    [InlineData("nour@example.test", "a sufficiently long password", "  ", "displayName")]
    public void Registration_errors_identify_the_field_to_fix(string email, string password, string name, string field)
        => Assert.Contains(field, IdentityValidation.Registration(new RegisterRequest(email, password, name, false)).Keys);

    [Fact]
    public void Arabic_passphrases_and_display_names_are_valid()
        => Assert.Empty(IdentityValidation.Registration(new RegisterRequest("nour@example.test", "ليلة موسيقى في عمّان", "نور الخطيب", false)));
}
