using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Admin;

public record AdminOrganizationSummaryDto(
    Guid Id, string Name, string Slug, bool IsSuspended,
    int MemberCount, int PropertyCount, int CreditBalance, string PlanName, DateTime CreatedAt);

public record AdminOrganizationDetailDto(
    Guid Id, string Name, string Slug, bool IsSuspended,
    IReadOnlyList<AdminUserSummaryDto> Members,
    int PropertyCount, int MarketingJobCount, int CreditBalance, string PlanName, DateTime CreatedAt);

public record AdminUserSummaryDto(
    Guid Id, string Email, string FirstName, string LastName, bool IsActive, bool IsPlatformAdmin,
    IReadOnlyList<string> OrganizationNames, DateTime CreatedAt);

public record AdjustCreditsRequest(int Delta, string Reason);

public record AdminMarketingJobDto(
    Guid Id, Guid OrganizationId, string OrganizationName, Guid PropertyId, string PropertyTitle,
    MarketingJobStatus Status, int ProgressPercentage, string? ErrorMessage, int RetryCount, DateTime CreatedAt);

public record AdminPaymentDto(
    Guid Id, Guid OrganizationId, string OrganizationName, BillingProvider Provider, string OrderId,
    PaymentStatus Status, int CreditAmount, decimal AmountInRupees, DateTime CreatedAt);

public record AdminUsageRecordDto(
    Guid Id, Guid OrganizationId, string OrganizationName, CreditTransactionType Type, int Amount,
    string Description, string? Provider, string? Model, long? DurationMs, DateTime CreatedAt);

/// <summary>Phase 26 ("Application Security Hardening"). See AuditLog's doc comment.</summary>
public record AdminAuditLogDto(
    Guid Id, Guid? ActorUserId, string ActorEmail, string Action, string TargetType, Guid TargetId,
    string? Detail, DateTime CreatedAt);
