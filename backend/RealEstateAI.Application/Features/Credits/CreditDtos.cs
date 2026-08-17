using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Application.Features.Credits;

public record CreditAccountDto(Guid OrganizationId, int Balance, DateTime CreatedAt, DateTime UpdatedAt);

public record CreditTransactionDto(
    Guid Id,
    Guid OrganizationId,
    CreditTransactionType Type,
    int Amount,
    int BalanceAfter,
    string Description,
    string? ReferenceType,
    Guid? ReferenceId,
    CreditReservationStatus? ReservationStatus,
    string? Provider,
    string? Model,
    long? DurationMs,
    string? ErrorMessage,
    DateTime CreatedAt);
