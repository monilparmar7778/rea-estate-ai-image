using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace RealEstateAI.Infrastructure.RealTime;

/// <summary>
/// Real-time push for marketing job status. Clients join the group for the
/// property they're viewing and receive a "JobUpdated" event (a
/// MarketingJobDto payload) for every status/progress change on any job
/// for that property.
///
/// Lives in Infrastructure (not Api) so the worker - which already lives
/// here - can inject IHubContext&lt;MarketingJobHub&gt; directly without a
/// circular project reference; Api maps the hub route by referencing this
/// type, which it can already do since Api -> Infrastructure.
///
/// No server-side authorization check on group membership beyond the
/// connection itself being authenticated ([Authorize]) - a property's
/// Guid ID isn't guessable/enumerable in a way that leaks data by joining
/// its group (updates only ever contain the same MarketingJobDto shape
/// the authenticated REST endpoints already return), but this is
/// documented as a known simplification for V1, see docs/AI.md.
/// </summary>
[Authorize]
public class MarketingJobHub : Hub
{
    public Task JoinPropertyGroup(string propertyId) =>
        Groups.AddToGroupAsync(Context.ConnectionId, GroupName(propertyId));

    public Task LeavePropertyGroup(string propertyId) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(propertyId));

    public static string GroupName(string propertyId) => $"property:{propertyId}";
}
