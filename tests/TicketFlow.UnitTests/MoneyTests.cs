using TicketFlow.Domain.Common;

namespace TicketFlow.UnitTests;

public sealed class MoneyTests
{
    [Fact]
    public void Equal_normalized_money_has_equal_hashes_and_deduplicates_in_a_set()
    {
        var first = Money.Create(32.500m, " jod ").Value;
        var second = Money.Create(32.5m, "JOD").Value;
        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
        Assert.Single(new HashSet<Money> { first, second });
    }

    [Theory]
    [InlineData(-1, "JOD")]
    [InlineData(1.001, "USD")]
    [InlineData(1.0001, "JOD")]
    [InlineData(1, "UNKNOWN")]
    [InlineData(1000001, "EUR")]
    public void Invalid_amounts_or_currency_return_a_failure(decimal amount, string currency)
        => Assert.False(Money.Create(amount, currency).IsSuccess);

    [Fact]
    public void Adding_different_currencies_does_not_silently_convert_them()
    {
        var result = Money.Create(10, "JOD").Value.Add(Money.Create(10, "USD").Value);
        Assert.Equal("money.currency_mismatch", result.Error?.Code);
    }

    [Fact]
    public void Addition_preserves_minor_units()
        => Assert.Equal(12.625m, Money.Create(10.125m, "JOD").Value.Add(Money.Create(2.5m, "JOD").Value).Value.Amount);
}
