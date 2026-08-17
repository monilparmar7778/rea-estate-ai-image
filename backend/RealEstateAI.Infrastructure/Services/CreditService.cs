using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

/// <summary>
/// See ICreditService and docs/BILLING.md. Every balance mutation uses the
/// same atomic conditional-update pattern already established by
/// MarketingJobService (ExecuteUpdateAsync with a WHERE guard, not a
/// read-then-write in C#) so a real negative-balance race is closed at the
/// database level, not narrowed by application-layer locking.
/// </summary>
public class CreditService : ICreditService
{
    private readonly IApplicationDbContext _db;
    private readonly CreditCostOptions _costs;

    public CreditService(IApplicationDbContext db, IOptions<CreditCostOptions> costs)
    {
        _db = db;
        _costs = costs.Value;
    }

    public async Task<CreditAccountDto> EnsureAccountAsync(Guid organizationId, CancellationToken ct = default)
    {
        var existing = await _db.CreditAccounts.AsNoTracking().FirstOrDefaultAsync(a => a.OrganizationId == organizationId, ct);
        if (existing is not null)
        {
            return ToAccountDto(existing);
        }

        var account = new CreditAccount { OrganizationId = organizationId, Balance = _costs.InitialGrant };

        try
        {
            _db.CreditAccounts.Add(account);
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost the race to a concurrent first-use call - the unique
            // index on OrganizationId (CreditAccountConfiguration) is what
            // actually prevents two accounts, not this catch; this just
            // returns the winner's row instead of surfacing the conflict.
            var raced = await _db.CreditAccounts.AsNoTracking().FirstAsync(a => a.OrganizationId == organizationId, ct);
            return ToAccountDto(raced);
        }

        _db.CreditTransactions.Add(new CreditTransaction
        {
            OrganizationId = organizationId,
            Type = CreditTransactionType.InitialGrant,
            Amount = _costs.InitialGrant,
            BalanceAfter = _costs.InitialGrant,
            Description = "Initial credit grant",
        });
        await _db.SaveChangesAsync(ct);

        return ToAccountDto(account);
    }

    public async Task<int> GetBalanceAsync(Guid organizationId, CancellationToken ct = default) =>
        (await EnsureAccountAsync(organizationId, ct)).Balance;

    public async Task<Result<IReadOnlyList<CreditTransactionDto>>> ListTransactionsAsync(Guid organizationId, int page, int pageSize, CancellationToken ct = default)
    {
        var clampedPageSize = Math.Clamp(pageSize, 1, 100);
        var clampedPage = Math.Max(page, 1);

        var transactions = await _db.CreditTransactions
            .Where(t => t.OrganizationId == organizationId)
            .OrderByDescending(t => t.CreatedAt)
            .Skip((clampedPage - 1) * clampedPageSize)
            .Take(clampedPageSize)
            .ToListAsync(ct);

        return Result<IReadOnlyList<CreditTransactionDto>>.Success(transactions.Select(ToDto).ToList());
    }

    public async Task<Result<CreditTransactionDto>> AddCreditsAsync(
        Guid organizationId, int amount, CreditTransactionType type, string description, CancellationToken ct = default)
    {
        if (amount <= 0)
        {
            return Result<CreditTransactionDto>.Failure("Amount must be positive.");
        }

        await EnsureAccountAsync(organizationId, ct);

        var updatedAt = DateTime.UtcNow;
        await _db.CreditAccounts
            .Where(a => a.OrganizationId == organizationId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Balance, a => a.Balance + amount)
                .SetProperty(a => a.UpdatedAt, updatedAt), ct);

        var account = await _db.CreditAccounts.AsNoTracking().FirstAsync(a => a.OrganizationId == organizationId, ct);

        var txn = new CreditTransaction
        {
            OrganizationId = organizationId,
            Type = type,
            Amount = amount,
            BalanceAfter = account.Balance,
            Description = description,
        };
        _db.CreditTransactions.Add(txn);
        await _db.SaveChangesAsync(ct);

        return Result<CreditTransactionDto>.Success(ToDto(txn));
    }

    public async Task<Result<CreditTransactionDto>> AdminAdjustAsync(Guid organizationId, int delta, string description, CancellationToken ct = default)
    {
        if (delta == 0)
        {
            return Result<CreditTransactionDto>.Failure("Adjustment amount must be non-zero.");
        }

        await EnsureAccountAsync(organizationId, ct);

        var updatedAt = DateTime.UtcNow;
        var rowsAffected = await _db.CreditAccounts
            .Where(a => a.OrganizationId == organizationId && a.Balance + delta >= 0)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Balance, a => a.Balance + delta)
                .SetProperty(a => a.UpdatedAt, updatedAt), ct);

        if (rowsAffected == 0)
        {
            return Result<CreditTransactionDto>.Failure("This adjustment would result in a negative balance.");
        }

        var account = await _db.CreditAccounts.AsNoTracking().FirstAsync(a => a.OrganizationId == organizationId, ct);

        var txn = new CreditTransaction
        {
            OrganizationId = organizationId,
            Type = CreditTransactionType.AdminAdjustment,
            Amount = delta,
            BalanceAfter = account.Balance,
            Description = description,
        };
        _db.CreditTransactions.Add(txn);
        await _db.SaveChangesAsync(ct);

        return Result<CreditTransactionDto>.Success(ToDto(txn));
    }

    public async Task<Result<CreditTransactionDto>> ReserveCreditsAsync(
        Guid organizationId, int amount, string reservationKey, string description,
        string? referenceType = null, Guid? referenceId = null, CancellationToken ct = default)
    {
        if (amount <= 0)
        {
            return Result<CreditTransactionDto>.Failure("Reservation amount must be positive.");
        }

        var existing = await _db.CreditTransactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.ReservationKey == reservationKey, ct);
        if (existing is not null)
        {
            // Idempotent retry - never charge twice for the same key.
            return Result<CreditTransactionDto>.Success(ToDto(existing));
        }

        await EnsureAccountAsync(organizationId, ct);

        var updatedAt = DateTime.UtcNow;
        var rowsAffected = await _db.CreditAccounts
            .Where(a => a.OrganizationId == organizationId && a.Balance >= amount)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Balance, a => a.Balance - amount)
                .SetProperty(a => a.UpdatedAt, updatedAt), ct);

        if (rowsAffected == 0)
        {
            return Result<CreditTransactionDto>.Failure("Insufficient credits.");
        }

        var account = await _db.CreditAccounts.AsNoTracking().FirstAsync(a => a.OrganizationId == organizationId, ct);

        var txn = new CreditTransaction
        {
            OrganizationId = organizationId,
            Type = CreditTransactionType.Usage,
            Amount = -amount,
            BalanceAfter = account.Balance,
            Description = description,
            ReferenceType = referenceType,
            ReferenceId = referenceId,
            ReservationKey = reservationKey,
            ReservationStatus = CreditReservationStatus.Reserved,
        };

        try
        {
            _db.CreditTransactions.Add(txn);
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost a genuine concurrent race on the same reservation key
            // (the unique index in CreditTransactionConfiguration is the
            // real guard) - credit the balance we just took back, since
            // the winning caller's own reservation already accounted for
            // it, then return the winner's row.
            var refundUpdatedAt = DateTime.UtcNow;
            await _db.CreditAccounts
                .Where(a => a.OrganizationId == organizationId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(a => a.Balance, a => a.Balance + amount)
                    .SetProperty(a => a.UpdatedAt, refundUpdatedAt), ct);

            var winner = await _db.CreditTransactions.AsNoTracking()
                .FirstAsync(t => t.OrganizationId == organizationId && t.ReservationKey == reservationKey, ct);
            return Result<CreditTransactionDto>.Success(ToDto(winner));
        }

        return Result<CreditTransactionDto>.Success(ToDto(txn));
    }

    public async Task<Result<CreditTransactionDto>> ConsumeReservationAsync(
        Guid organizationId, string reservationKey, string? provider = null, string? model = null, long? durationMs = null, CancellationToken ct = default)
    {
        var updatedAt = DateTime.UtcNow;
        await _db.CreditTransactions
            .Where(t => t.OrganizationId == organizationId && t.ReservationKey == reservationKey && t.ReservationStatus == CreditReservationStatus.Reserved)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.ReservationStatus, CreditReservationStatus.Consumed)
                .SetProperty(t => t.Provider, provider)
                .SetProperty(t => t.Model, model)
                .SetProperty(t => t.DurationMs, durationMs)
                .SetProperty(t => t.UpdatedAt, updatedAt), ct);

        var txn = await _db.CreditTransactions.AsNoTracking()
            .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.ReservationKey == reservationKey, ct);

        return txn is null
            ? Result<CreditTransactionDto>.Failure("Reservation not found.")
            : Result<CreditTransactionDto>.Success(ToDto(txn));
    }

    public async Task<Result<CreditTransactionDto>> RefundReservationAsync(
        Guid organizationId, string reservationKey, string? provider = null, string? model = null, long? durationMs = null, string? errorMessage = null, CancellationToken ct = default)
    {
        var reservation = await _db.CreditTransactions
            .FirstOrDefaultAsync(t => t.OrganizationId == organizationId && t.ReservationKey == reservationKey, ct);

        if (reservation is null)
        {
            return Result<CreditTransactionDto>.Failure("Reservation not found.");
        }

        if (reservation.ReservationStatus == CreditReservationStatus.Refunded)
        {
            return Result<CreditTransactionDto>.Success(ToDto(reservation)); // idempotent no-op
        }

        if (reservation.ReservationStatus != CreditReservationStatus.Reserved)
        {
            return Result<CreditTransactionDto>.Failure("Only a reservation that hasn't been consumed yet can be refunded.");
        }

        var refundAmount = -reservation.Amount; // Amount was stored negative when reserved
        var updatedAt = DateTime.UtcNow;
        await _db.CreditAccounts
            .Where(a => a.OrganizationId == organizationId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Balance, a => a.Balance + refundAmount)
                .SetProperty(a => a.UpdatedAt, updatedAt), ct);

        var account = await _db.CreditAccounts.AsNoTracking().FirstAsync(a => a.OrganizationId == organizationId, ct);

        reservation.ReservationStatus = CreditReservationStatus.Refunded;
        reservation.BalanceAfter = account.Balance;
        reservation.Provider = provider;
        reservation.Model = model;
        reservation.DurationMs = durationMs;
        reservation.ErrorMessage = errorMessage;
        await _db.SaveChangesAsync(ct);

        return Result<CreditTransactionDto>.Success(ToDto(reservation));
    }

    private static CreditAccountDto ToAccountDto(CreditAccount account) =>
        new(account.OrganizationId, account.Balance, account.CreatedAt, account.UpdatedAt);

    private static CreditTransactionDto ToDto(CreditTransaction txn) => new(
        txn.Id, txn.OrganizationId, txn.Type, txn.Amount, txn.BalanceAfter, txn.Description,
        txn.ReferenceType, txn.ReferenceId, txn.ReservationStatus,
        txn.Provider, txn.Model, txn.DurationMs, txn.ErrorMessage, txn.CreatedAt);
}
