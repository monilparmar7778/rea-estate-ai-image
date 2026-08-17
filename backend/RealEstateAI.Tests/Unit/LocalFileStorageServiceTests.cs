using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using RealEstateAI.Infrastructure.Storage;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Phase 19 ("Prevent path traversal") - real, direct coverage of
/// LocalFileStorageService's defense-in-depth containment check. Every
/// production caller only ever passes a server-generated storageKey, so
/// this scenario can't currently be reached through the API - this test
/// exists to guard the one place that check actually lives, in case a
/// future code path ever passes something else through.
/// </summary>
public class LocalFileStorageServiceTests
{
    private readonly string _root;
    private readonly LocalFileStorageService _sut;

    public LocalFileStorageServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"reai-storage-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        var settings = Options.Create(new StorageSettings { LocalBasePath = _root, PublicBaseUrl = "http://localhost:5299" });
        var environment = new FakeHostEnvironment(_root);
        _sut = new LocalFileStorageService(settings, environment);
    }

    [Theory]
    [InlineData("../../../../etc/passwd")]
    [InlineData("2026/08/../../../../../../etc/shadow")]
    public async Task OpenReadAsync_WithATraversalAttempt_ThrowsInsteadOfReadingOutsideTheStorageRoot(string maliciousKey)
    {
        var act = async () => await _sut.OpenReadAsync(maliciousKey);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Theory]
    [InlineData("../../../../etc/passwd")]
    [InlineData("2026/08/../../../../../../etc/shadow")]
    public async Task DeleteAsync_WithATraversalAttempt_ThrowsInsteadOfDeletingOutsideTheStorageRoot(string maliciousKey)
    {
        var act = async () => await _sut.DeleteAsync(maliciousKey);

        await act.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [Fact]
    public async Task SaveAsync_ThenOpenReadAsync_WithTheRealReturnedKey_RoundTripsTheRealBytes()
    {
        // The legitimate path still works - this isn't just locking
        // everything down, the containment check only rejects genuine escapes.
        var original = Encoding.UTF8.GetBytes("not really a jpeg, just real bytes for the round trip");
        await using var content = new MemoryStream(original);

        var stored = await _sut.SaveAsync(content, "photo.jpg", "image/jpeg", CancellationToken.None);

        await using var readBack = await _sut.OpenReadAsync(stored.StorageKey);
        using var buffer = new MemoryStream();
        await readBack.CopyToAsync(buffer);

        buffer.ToArray().Should().BeEquivalentTo(original);
    }

    private sealed class FakeHostEnvironment : IHostEnvironment
    {
        public FakeHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
            ContentRootFileProvider = null!;
        }

        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "RealEstateAI.Tests";
        public string ContentRootPath { get; set; }
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; }
    }
}
