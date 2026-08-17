using System.Security.Cryptography;
using System.Text;

namespace RealEstateAI.Infrastructure.Billing;

/// <summary>
/// HMAC-SHA256 hex signing/verification, exactly as Razorpay documents for
/// both its checkout "payment signature" (over "order_id|payment_id") and
/// its webhook signature (over the raw request body). Shared by
/// RazorpayBillingService and MockBillingService - Mock uses the same real
/// algorithm with its own dev-only secret, so the verification code path
/// itself is genuinely exercised by tests, not bypassed.
/// </summary>
internal static class HmacSignature
{
    public static string ComputeHex(string payload, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(payload));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    /// <summary>Constant-time comparison against an attacker-controlled signature header - never a plain string == (timing side-channel). Never throws on a malformed/non-hex signature - that's just "doesn't verify", not an error.</summary>
    public static bool Verify(string payload, string secret, string? providedSignatureHex)
    {
        if (string.IsNullOrEmpty(providedSignatureHex))
        {
            return false;
        }

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(providedSignatureHex);
        }
        catch (FormatException)
        {
            return false;
        }

        var expected = Convert.FromHexString(ComputeHex(payload, secret));
        return CryptographicOperations.FixedTimeEquals(provided, expected);
    }
}
