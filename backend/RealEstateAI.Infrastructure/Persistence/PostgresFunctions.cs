namespace RealEstateAI.Infrastructure.Persistence;

/// <summary>
/// Maps to Postgres's native date_trunc(text, timestamp) function (Phase
/// 21's analytics bucketing). Npgsql.EntityFrameworkCore.PostgreSQL 8.0.10
/// does not ship a built-in EF.Functions.DateTrunc translation (confirmed
/// by reflecting NpgsqlDbFunctionsExtensions - it isn't there), so this is
/// registered as a user-defined function mapping instead (the officially
/// documented EF Core pattern for calling a real SQL function that has no
/// built-in translation - see ApplicationDbContext.OnModelCreating's
/// modelBuilder.HasDbFunction call). Only ever called inside a LINQ query
/// that EF Core translates to SQL; calling it directly in .NET throws,
/// same contract as every other EF Core-mapped DbFunction.
/// </summary>
public static class PostgresFunctions
{
    public static DateTime DateTrunc(string field, DateTime source)
        => throw new NotSupportedException($"{nameof(DateTrunc)} can only be used inside an EF Core LINQ query translated to SQL.");
}
