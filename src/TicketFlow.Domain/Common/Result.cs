namespace TicketFlow.Domain.Common;

public sealed record Error(string Code, string Message);

public sealed class Result<T>
{
    private readonly T? value;

    private Result(T value) => this.value = value;
    private Result(Error error) => Error = error;

    public bool IsSuccess => Error is null;
    public Error? Error { get; }
    public T Value => IsSuccess ? value! : throw new InvalidOperationException("A failed result has no value.");

    public static Result<T> Success(T value) => new(value);
    public static Result<T> Failure(string code, string message) => new(new Error(code, message));
    public static Result<T> Failure(Error error) => new(error);
}

public readonly record struct Unit
{
    public static Unit Value => default;
}
