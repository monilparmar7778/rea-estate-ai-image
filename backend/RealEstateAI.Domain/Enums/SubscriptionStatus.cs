namespace RealEstateAI.Domain.Enums;

public enum SubscriptionStatus
{
    /// <summary>Entitlements from Plan currently apply.</summary>
    Active = 0,

    /// <summary>Cancelled but still within the paid period - entitlements still apply until CurrentPeriodEnd, then ISubscriptionService.GetCurrentAsync's lazy renewal check reverts the org to the Free plan.</summary>
    Cancelled = 1,

    /// <summary>Reverted to the Free plan after CurrentPeriodEnd passed without renewal.</summary>
    Expired = 2,
}
