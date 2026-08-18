using Microsoft.Extensions.Logging;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Application.Features.Analytics;
using RealEstateAI.Domain.Entities;
using RealEstateAI.Domain.Enums;

namespace RealEstateAI.Infrastructure.Services;

public class AnalyticsEventRecorder : IAnalyticsEventRecorder
{
    private readonly IApplicationDbContext _db;
    private readonly ILogger<AnalyticsEventRecorder> _logger;

    public AnalyticsEventRecorder(IApplicationDbContext db, ILogger<AnalyticsEventRecorder> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task RecordAsync(Guid organizationId, Guid? propertyId, AnalyticsEventType eventType, CancellationToken ct = default)
    {
        try
        {
            _db.AnalyticsEvents.Add(new AnalyticsEvent
            {
                OrganizationId = organizationId,
                PropertyId = propertyId,
                EventType = eventType,
            });
            await _db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Analytics must never break the real feature it's attached to
            // - the public page still rendered, the download/share already
            // succeeded for the caller regardless of whether this write
            // lands. Logged so a persistent failure is still visible.
            _logger.LogWarning(ex, "Failed to record analytics event {EventType} for organization {OrganizationId}", eventType, organizationId);
        }
    }
}
