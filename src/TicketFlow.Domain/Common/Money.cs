namespace TicketFlow.Domain.Common;

public sealed record Money
{
    private Money(decimal amount, string currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; private init; }
    public string Currency { get; private init; }

    public static Result<Money> Create(decimal amount, string currency)
    {
        var normalized = currency?.Trim().ToUpperInvariant();
        var decimals = normalized switch { "JOD" => 3, "USD" or "EUR" => 2, _ => -1 };
        if (decimals < 0)
        {
            return Result<Money>.Failure("money.currency", "Supported currencies are JOD, USD and EUR.");
        }
        if (amount < 0 || amount > 1_000_000m || decimal.Round(amount, decimals) != amount)
        {
            return Result<Money>.Failure("money.amount", "Amount must be non-negative, within the supported range and use the currency's minor units.");
        }
        return Result<Money>.Success(new Money(amount, normalized!));
    }

    public Result<Money> Add(Money other) => Currency != other.Currency
        ? Result<Money>.Failure("money.currency_mismatch", "Amounts in different currencies cannot be added.")
        : Create(Amount + other.Amount, Currency);
}
