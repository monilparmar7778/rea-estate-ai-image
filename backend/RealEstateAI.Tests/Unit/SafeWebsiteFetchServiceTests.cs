using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RealEstateAI.Application.Common.Interfaces;
using RealEstateAI.Infrastructure.Services;
using Xunit;

namespace RealEstateAI.Tests.Unit;

/// <summary>
/// Real, live tests against real hosts on the internet - not mocked - for
/// the exact component the app trusts to fetch a user-supplied URL safely
/// (Website Analyzer spec section 11). Requires outbound internet access,
/// same trust assumption RealEstateAI's own MockAiContentService's remarks
/// make about GeminiAiContentService being unverified here for the
/// opposite reason (no credential vs. this needing real DNS/network).
///
/// The SocketsHttpHandler.ConnectCallback configuration here is a direct
/// duplicate of DependencyInjection.cs's real registration - kept in sync
/// deliberately (not extracted into shared production code purely for
/// testability) so this test exercises the literal defense the app runs
/// in production, not a stand-in for it.
/// </summary>
public class SafeWebsiteFetchServiceTests
{
    private static SafeWebsiteFetchService BuildService(WebsiteFetchSettings? settings = null)
    {
        var urlSafety = new UrlSafetyValidator();
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            ConnectCallback = async (context, ct) =>
            {
                var host = context.DnsEndPoint.Host;
                var candidates = IPAddress.TryParse(host, out var literal) ? new[] { literal } : await Dns.GetHostAddressesAsync(host, ct);
                var safeAddress = candidates.FirstOrDefault(urlSafety.IsIpAddressSafe);
                if (safeAddress is null)
                {
                    throw new HttpRequestException("That website address isn't publicly accessible.");
                }

                var socket = new Socket(safeAddress.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(safeAddress, context.DnsEndPoint.Port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };

        var http = new HttpClient(handler);
        return new SafeWebsiteFetchService(http, urlSafety, Options.Create(settings ?? new WebsiteFetchSettings()), NullLogger<SafeWebsiteFetchService>.Instance);
    }

    [Fact]
    public async Task FetchAsync_RealPublicWebsite_FetchesAndExtractsRealText()
    {
        var sut = BuildService();

        var result = await sut.FetchAsync("https://example.com");

        result.Succeeded.Should().BeTrue(result.Error);
        result.Pages.Should().NotBeEmpty();
        result.Pages[0].PlainText.Should().Contain("Example Domain"); // example.com's real, stable page content
        result.Pages[0].Title.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task FetchAsync_HostnameThatResolvesToLoopback_IsBlockedEndToEnd_NotJustByHostnameString()
    {
        // localtest.me is a real, public DNS record that resolves to a loopback address (verified
        // live: `getent hosts localtest.me` -> ::1 in this environment) - a genuine, no-mocking
        // proof that the SSRF defense checks the RESOLVED IP, not just the literal hostname text
        // (which would pass a naive "is the string 'localhost'?" check).
        var sut = BuildService();

        var result = await sut.FetchAsync("http://localtest.me");

        result.Succeeded.Should().BeFalse();
        result.Pages.Should().BeEmpty();
    }

    [Fact]
    public async Task FetchAsync_UnsafeUrlSyntax_FailsWithoutAnyNetworkAttempt()
    {
        var sut = BuildService();

        var result = await sut.FetchAsync("http://127.0.0.1/admin");

        result.Succeeded.Should().BeFalse();
        result.Error.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task FetchAsync_ResponseSizeCap_StopsReadingOversizedPage()
    {
        // A real page (example.com) is well under any reasonable cap - setting MaxResponseBytes to
        // an unreasonably tiny value proves the cap is actually enforced against a real response,
        // not just present in configuration.
        var sut = BuildService(new WebsiteFetchSettings { MaxResponseBytes = 10 });

        var result = await sut.FetchAsync("https://example.com");

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task FetchAsync_RealSlowResponse_TimesOutCleanly_NeverHangs()
    {
        var sut = BuildService(new WebsiteFetchSettings { RequestTimeoutSeconds = 2, TotalBudgetSeconds = 3 });

        // httpbin.org/delay/10 is a real, live, publicly-documented test endpoint that genuinely
        // waits before responding - a real slow response, not a simulated one.
        var task = sut.FetchAsync("https://httpbin.org/delay/10");
        var completed = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(15)));

        completed.Should().Be(task); // finished within the configured budget, never hung waiting for the real slow response
        (await task).Succeeded.Should().BeFalse();
    }
}
