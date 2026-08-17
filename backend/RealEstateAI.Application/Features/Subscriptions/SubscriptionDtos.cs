using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Subscriptions;

public record PlanDto(
    Guid Id,
    string Name,
    string Slug,
    decimal PriceRupeesPerMonth,
    int CreditsPerMonth,
    int MaxProperties,
    bool IsActive,
    int DisplayOrder);

public record SubscriptionDto(
    Guid Id,
    Guid OrganizationId,
    PlanDto Plan,
    SubscriptionStatus Status,
    DateTime StartedAt,
    DateTime CurrentPeriodEnd,
    DateTime? CancelledAt);

public record ChangePlanRequest(Guid PlanId);
