using Microsoft.EntityFrameworkCore;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Common.Models;
using RealEstateAI.Application.Features.Credits;
using RealEstateAI.Application.Features.Subscriptions;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;
using RealEstateAI.Infrastructure.Persistence.Configurations;

namespace RealEstateAI.Infrastructure.Services;

public class SubscriptionService : ISubscriptionService
{
    private readonly IApplicationDbContext _db;
    private readonly ICreditService _creditService;

    public SubscriptionService(IApplicationDbContext db, ICreditService creditService)
    {
        _db = db;
        _creditService = creditService;
    }

    public async Task<IReadOnlyList<PlanDto>> ListActivePlansAsync(CancellationToken ct = default)
    {
        var plans = await _db.Plans
            .Where(p => p.IsActive)
            .OrderBy(p => p.DisplayOrder)
            .ToListAsync(ct);

        return plans.Select(ToPlanDto).ToList();
    }

    public async Task<SubscriptionDto> EnsureSubscriptionAsync(Guid organizationId, CancellationToken ct = default)
    {
        var existing = await FindWithPlanAsync(organizationId, ct);
        if (existing is not null)
        {
            return await ApplyLazyRenewalAsync(existing, ct);
        }

        var subscription = new Subscription
        {
            OrganizationId = organizationId,
            PlanId = WellKnownPlanIds.Free,
            Status = SubscriptionStatus.Active,
            StartedAt = DateTime.UtcNow,
            CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1),
        };

        try
        {
            _db.Subscriptions.Add(subscription);
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Lost the race to a concurrent first-use call - same pattern
            // as CreditService.EnsureAccountAsync.
            var raced = await FindWithPlanAsync(organizationId, ct);
            return ToDto(raced!);
        }

        var reloaded = await FindWithPlanAsync(organizationId, ct);
        return ToDto(reloaded!);
    }

    public async Task<SubscriptionDto> GetCurrentAsync(Guid organizationId, CancellationToken ct = default)
    {
        var subscription = await FindWithPlanAsync(organizationId, ct) ?? await EnsureAndReloadAsync(organizationId, ct);
        return await ApplyLazyRenewalAsync(subscription, ct);
    }

    public async Task<Result<SubscriptionDto>> ChangePlanAsync(Guid organizationId, Guid planId, CancellationToken ct = default)
    {
        var plan = await _db.Plans.FirstOrDefaultAsync(p => p.Id == planId && p.IsActive, ct);
        if (plan is null)
        {
            return Result<SubscriptionDto>.Failure("Plan not found.");
        }

        var subscription = await FindWithPlanAsync(organizationId, ct) ?? await EnsureAndReloadAsync(organizationId, ct);

        subscription.PlanId = plan.Id;
        subscription.Plan = plan;
        subscription.Status = SubscriptionStatus.Active;
        subscription.CancelledAt = null;
        await _db.SaveChangesAsync(ct);

        return Result<SubscriptionDto>.Success(ToDto(subscription));
    }

    public async Task<Result<SubscriptionDto>> CancelAsync(Guid organizationId, CancellationToken ct = default)
    {
        var subscription = await FindWithPlanAsync(organizationId, ct);
        if (subscription is null)
        {
            return Result<SubscriptionDto>.Failure("No active subscription found.");
        }

        if (subscription.PlanId == WellKnownPlanIds.Free)
        {
            return Result<SubscriptionDto>.Failure("The Free plan can't be cancelled - it has no paid period to end.");
        }

        subscription.Status = SubscriptionStatus.Cancelled;
        subscription.CancelledAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);

        return Result<SubscriptionDto>.Success(ToDto(subscription));
    }

    public async Task<Result<bool>> CheckPropertyLimitAsync(Guid organizationId, CancellationToken ct = default)
    {
        var current = await GetCurrentAsync(organizationId, ct);
        if (current.Plan.MaxProperties < 0)
        {
            return Result<bool>.Success(true); // unlimited
        }

        var propertyCount = await _db.Properties.CountAsync(p => p.OrganizationId == organizationId, ct);
        if (propertyCount >= current.Plan.MaxProperties)
        {
            return Result<bool>.Failure(
                $"Your {current.Plan.Name} plan allows up to {current.Plan.MaxProperties} propert{(current.Plan.MaxProperties == 1 ? "y" : "ies")}. Upgrade your plan to add more.");
        }

        return Result<bool>.Success(true);
    }

    private async Task<Subscription> EnsureAndReloadAsync(Guid organizationId, CancellationToken ct)
    {
        await EnsureSubscriptionAsync(organizationId, ct);
        return (await FindWithPlanAsync(organizationId, ct))!;
    }

    /// <summary>
    /// Applies overdue renewal/expiry in place and persists it if the
    /// period has actually passed - a no-op (no extra write) otherwise.
    /// See ISubscriptionService.GetCurrentAsync's remarks for the full
    /// renewal/expiry rules.
    /// </summary>
    private async Task<SubscriptionDto> ApplyLazyRenewalAsync(Subscription subscription, CancellationToken ct)
    {
        if (subscription.CurrentPeriodEnd > DateTime.UtcNow)
        {
            return ToDto(subscription);
        }

        if (subscription.Status == SubscriptionStatus.Active)
        {
            // Renew: grant this period's credits and roll the period
            // forward by exactly one month from where it ended (not from
            // "now"), so a lazy check running late never shortens the
            // agent's next period.
            await _creditService.AddCreditsAsync(
                subscription.OrganizationId, subscription.Plan.CreditsPerMonth, CreditTransactionType.PlanRenewal,
                $"Monthly renewal - {subscription.Plan.Name} plan", ct);

            subscription.CurrentPeriodEnd = subscription.CurrentPeriodEnd.AddMonths(1);
            await _db.SaveChangesAsync(ct);
            return ToDto(subscription);
        }

        // Cancelled and past its paid period - revert to Free.
        var freePlan = await _db.Plans.FirstAsync(p => p.Id == WellKnownPlanIds.Free, ct);
        subscription.PlanId = freePlan.Id;
        subscription.Plan = freePlan;
        subscription.Status = SubscriptionStatus.Active;
        subscription.CurrentPeriodEnd = DateTime.UtcNow.AddMonths(1);
        subscription.CancelledAt = null;
        await _db.SaveChangesAsync(ct);

        return ToDto(subscription);
    }

    private Task<Subscription?> FindWithPlanAsync(Guid organizationId, CancellationToken ct) =>
        _db.Subscriptions.Include(s => s.Plan).FirstOrDefaultAsync(s => s.OrganizationId == organizationId, ct);

    private static SubscriptionDto ToDto(Subscription s) => new(
        s.Id, s.OrganizationId, ToPlanDto(s.Plan), s.Status, s.StartedAt, s.CurrentPeriodEnd, s.CancelledAt);

    private static PlanDto ToPlanDto(Plan p) => new(
        p.Id, p.Name, p.Slug, p.PriceRupeesPerMonth, p.CreditsPerMonth, p.MaxProperties, p.IsActive, p.DisplayOrder);
}
