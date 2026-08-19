using RealEstateAI.Api;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Phase 35 ("Production Configuration"). Verifies the real fail-fast check
/// Program.cs runs before starting in any non-Development, non-Testing
/// environment - a weak/missing Jwt:Secret or missing connection string
/// must be rejected here, in a fast unit test, not only discoverable by
/// booting a real host against bad configuration.
/// </summary>
public class StartupConfigurationValidatorTests
{
    private const string ValidSecret = "a-real-signing-secret-that-is-at-least-32-bytes-long";
    private const string ValidConnectionString = "Host=localhost;Port=5432;Database=x;Username=x;Password=x";

    [Fact]
    public void Validate_WithAValidSecretAndConnectionString_ReturnsNoErrors()
    {
        var errors = StartupConfigurationValidator.Validate(ValidSecret, ValidConnectionString);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too-short")]
    public void Validate_WithAMissingOrTooShortSecret_ReturnsAnError(string? secret)
    {
        var errors = StartupConfigurationValidator.Validate(secret, ValidConnectionString);

        Assert.Contains(errors, e => e.Contains("Jwt:Secret", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_WithASecretExactlyAtTheMinimumLength_ReturnsNoJwtError()
    {
        var exactLengthSecret = new string('a', StartupConfigurationValidator.MinimumJwtSecretBytes);

        var errors = StartupConfigurationValidator.Validate(exactLengthSecret, ValidConnectionString);

        Assert.DoesNotContain(errors, e => e.Contains("Jwt:Secret", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Validate_WithAMissingConnectionString_ReturnsAnError(string? connectionString)
    {
        var errors = StartupConfigurationValidator.Validate(ValidSecret, connectionString);

        Assert.Contains(errors, e => e.Contains("ConnectionStrings:DefaultConnection", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_WithBothMissing_ReturnsBothErrors()
    {
        var errors = StartupConfigurationValidator.Validate(null, null);

        Assert.Equal(2, errors.Count);
    }
}
