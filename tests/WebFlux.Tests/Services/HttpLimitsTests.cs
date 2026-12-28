using System.Net;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;
using WebFlux.Core.Options;
using WebFlux.Extensions;
using WebFlux.Services;
using WebFlux.Services.Crawlers;
using WebFlux.Tests.TestSupport;

namespace WebFlux.Tests.Services;

/// <summary>
/// The limits of <see cref="HttpConfiguration"/>, through the registration an application uses and a real socket.
/// </summary>
public sealed class HttpLimitsTests : IDisposable
{
    private readonly LocalHttpServer _server = new();

    public void Dispose() => _server.Dispose();

    private static ServiceProvider Services(Action<HttpConfiguration>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddWebFlux(configuration => configure?.Invoke(configuration.Http));
        return services.BuildServiceProvider();
    }

    private static readonly CrawlOptions NoRobots = new() { RespectRobotsTxt = false };

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")] // a name: the address it resolves to decides
    [InlineData("[::ffff:127.0.0.1]")]
    public async Task PublicAddressesOnly_SendsNothingToAnInternalHost_AndDoesNotRetry(string host)
    {
        _server.Serve("/secret", "<p>internal</p>");
        using var provider = Services(http => http.PublicAddressesOnly = true);
        var url = new UriBuilder(_server.Url("/secret")) { Host = host }.Uri.ToString();

        var result = await provider.GetRequiredService<BreadthFirstCrawler>()
            .CrawlAsync(url, NoRobots, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeFalse();
        result.BlockedAddress.Should().BeTrue(result.ErrorMessage);
        result.ErrorMessage.Should().Contain("public address");
        result.ResponseTimeMs.Should().BeLessThan(1000, "the first backoff alone is a second");
        _server.Hits("/secret").Should().Be(0);
    }

    [Fact]
    public async Task WithoutTheSetting_TheSameHostIsRead()
    {
        _server.Serve("/secret", "<p>internal</p>");
        using var provider = Services();

        var result = await provider.GetRequiredService<BreadthFirstCrawler>()
            .CrawlAsync(_server.Url("/secret"), NoRobots, TestContext.Current.CancellationToken);

        result.IsSuccess.Should().BeTrue(result.ErrorMessage);
        result.BlockedAddress.Should().BeFalse();
    }

    [Fact]
    public async Task TheExtractApi_NamesARefusedAddress()
    {
        using var provider = Services(http => http.PublicAddressesOnly = true);
        using var scope = provider.CreateScope();

        var act = () => scope.ServiceProvider.GetRequiredService<IContentExtractService>()
            .ExtractContentAsync(_server.Url("/secret"), cancellationToken: TestContext.Current.CancellationToken);

        (await act.Should().ThrowAsync<WebExtractionException>()).Which.ErrorCode.Should().Be(ExtractErrorCodes.BlockedAddress);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AClientOfYourOwn_IsKeptToPublicAddresses(bool require)
    {
        _server.Serve("/secret", "internal");
        using var handler = new SocketsHttpHandler();
        if (require)
            PublicAddresses.Require(handler);
        using var client = new HttpClient(handler);
        var url = new UriBuilder(_server.Url("/secret")) { Host = "localhost" }.Uri;

        var read = () => client.GetStringAsync(url, TestContext.Current.CancellationToken);

        if (require)
            PublicAddresses.IsRefusal((await read.Should().ThrowAsync<HttpRequestException>()).Which).Should().BeTrue();
        else
            (await read()).Should().Be("internal");
        _server.Hits("/secret").Should().Be(require ? 0 : 1);
        PublicAddresses.IsRefusal(new HttpRequestException("refused by the server")).Should().BeFalse();
    }

    [Fact]
    public async Task DynamicRendering_IsRefused_BecauseTheBrowserConnectsByItself()
    {
        _server.Serve("/secret", "<p>internal</p>");
        var services = new ServiceCollection();
        services.AddWebFlux(configuration => configuration.Http.PublicAddressesOnly = true);
        services.AddWebFluxPlaywright();
        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredKeyedService<ICrawler>(CrawlerKeys.Dynamic)
            .CrawlAsync(_server.Url("/secret"), NoRobots, TestContext.Current.CancellationToken);

        result.BlockedAddress.Should().BeTrue(result.ErrorMessage);
        _server.Hits("/secret").Should().Be(0);
    }

    [Fact]
    public async Task AResponseOverTheLimit_IsNamed_AndNotRetried()
    {
        _server.Serve("/big", new string('a', HttpConfiguration.MinMaxResponseBytes + 1));
        _server.Serve("/fits", new string('a', HttpConfiguration.MinMaxResponseBytes));
        using var provider = Services(http => http.MaxResponseBytes = HttpConfiguration.MinMaxResponseBytes);
        var crawler = provider.GetRequiredService<BreadthFirstCrawler>();

        var big = await crawler.CrawlAsync(_server.Url("/big"), NoRobots, TestContext.Current.CancellationToken);
        var fits = await crawler.CrawlAsync(_server.Url("/fits"), NoRobots, TestContext.Current.CancellationToken);

        big.ResponseTooLarge.Should().BeTrue(big.ErrorMessage);
        big.IsSuccess.Should().BeFalse();
        _server.Hits("/big").Should().Be(1);
        fits.IsSuccess.Should().BeTrue(fits.ErrorMessage);
    }

    [Fact]
    public async Task ARobotsTxtOverTheLimit_IsNotReadAsNoRules()
    {
        _server.Serve("/robots.txt", new string('#', HttpConfiguration.MinMaxResponseBytes + 1));
        _server.Serve("/page", "<p>page</p>");
        using var provider = Services(http => http.MaxResponseBytes = HttpConfiguration.MinMaxResponseBytes);

        var result = await provider.GetRequiredService<BreadthFirstCrawler>()
            .CrawlAsync(_server.Url("/page"), cancellationToken: TestContext.Current.CancellationToken);

        result.DisallowedByRobotsTxt.Should().BeTrue();
        _server.Hits("/page").Should().Be(0);
    }

    [Fact]
    public void ALimitBelowARobotsTxt_IsRejected()
    {
        using var provider = Services(http => http.MaxResponseBytes = 1000);

        var act = () => provider.GetRequiredService<IHttpClientService>();

        act.Should().Throw<OptionsValidationException>().WithMessage("*MaxResponseBytes*");
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("64:ff9b::808:808", true)] // NAT64 of 8.8.8.8
    [InlineData("::ffff:8.8.8.8", true)]
    [InlineData("0.0.0.0", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("100.100.100.200", false)] // carrier-grade NAT range, a cloud metadata address
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.169.254", false)] // cloud metadata
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.0.1", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::", false)]
    [InlineData("::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("64:ff9b::a9fe:a9fe", false)] // NAT64 of 169.254.169.254
    [InlineData("2002:a00:1::", false)]       // 6to4 of 10.0.0.1
    [InlineData("fd00:ec2::254", false)]      // unique local, a cloud metadata address
    [InlineData("fe80::1", false)]
    [InlineData("ff02::1", false)]
    public void IsPublic_JudgesTheAddress(string address, bool expected) =>
        HttpLimits.IsPublic(IPAddress.Parse(address)).Should().Be(expected);
}
