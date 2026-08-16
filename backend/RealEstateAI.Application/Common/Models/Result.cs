namespace RealEstateAI.Application.Common.Models;

/// <summary>
/// Simple operation result wrapper so Application services can report
/// business-rule failures (e.g. "email already registered") without
/// throwing exceptions for expected flows.
/// </summary>
public class Result<T>
{
    public bool Succeeded { get; }
    public T? Value { get; }
    public string? Error { get; }

    private Result(bool succeeded, T? value, string? error)
    {
        Succeeded = succeeded;
        Value = value;
        Error = error;
    }

    public static Result<T> Success(T value) => new(true, value, null);
    public static Result<T> Failure(string error) => new(false, default, error);
}
