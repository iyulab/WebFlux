using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using NSubstitute;
using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;
using WebFlux.Core.Options;
using WebFlux.Services;
using Xunit;
using AwesomeAssertions;

namespace WebFlux.Tests.Services;

/// <summary>
/// A page cut by <see cref="ExtractOptions.MaxTextLength"/> says so and can be read on with <see cref="ExtractOptions.Offset"/>;
/// the result names the URL the content came from, and a cross-host redirect can be reported instead of followed.
/// </summary>
public sealed class ExtractReadOnTests : IDisposable
{
    private const string RequestedUrl = "https://example.com/doc";
    private static readonly string Body = string.Concat(Enumerable.Range(0, 100).Select(i => $"line{i:D5}|")); // 1000 chars

    private readonly IServiceFactory _factory = Substitute.For<IServiceFactory>();
    private readonly ICrawler _crawler = Substitute.For<ICrawler>();
    private readonly WebContentProcessor _processor;
    private string _finalUrl = RequestedUrl;
    private string _mainContent = Body;

    public ExtractReadOnTests()
    {
        _crawler.CrawlAsync(Arg.Any<string>(), Arg.Any<CrawlOptions>(), Arg.Any<CancellationToken>())
            .Returns(call => new CrawlResult
            {
                Url = (string)call[0],
                FinalUrl = _finalUrl,
                Content = "<html><body>page</body></html>",
                ContentType = "text/html",
                StatusCode = 200,
                IsSuccess = true
            });
        _factory.CreateCrawler(Arg.Any<CrawlStrategy>()).Returns(_crawler);
        _factory.TryCreateCacheService().Returns((ICacheService?)null);
        _factory.TryCreateDomainRateLimiter().Returns((IDomainRateLimiter?)null);
        _factory.TryCreateContentQualityEvaluator().Returns((IContentQualityEvaluator?)null);

        var extractor = Substitute.For<IContentExtractor>();
        extractor.ExtractAutoAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => new ExtractedContent
            {
                Url = (string)call[1],
                MainContent = _mainContent,
                Text = _mainContent,
                Title = "Doc",
                RawMarkdown = "# Site nav\n\n" + _mainContent,
                FitMarkdown = _mainContent,
                ImageUrls = ["https://example.com/a.png"],
                Metadata = new EnrichedMetadata()
            });
        _factory.CreateContentExtractor(Arg.Any<string>()).Returns(extractor);

        _processor = new WebContentProcessor(_factory, Substitute.For<IEventPublisher>(), Substitute.For<ILogger<WebContentProcessor>>());
    }

    private static ExtractOptions Options(int? max = null, int offset = 0) => new()
    {
        MaxTextLength = max,
        Offset = offset,
        EvaluateQuality = false,
        MaxRetries = 0
    };

    [Fact]
    public async Task A_cut_result_says_it_was_cut_and_the_next_call_reads_on_from_where_it_stopped()
    {
        var first = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 100), TestContext.Current.CancellationToken);

        first.MainContent.Should().Be(Body[..100]);
        first.Truncated.Should().BeTrue();
        first.TotalLength.Should().Be(1000);
        first.NextOffset.Should().Be(100);

        var second = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 100, offset: first.NextOffset!.Value), TestContext.Current.CancellationToken);

        (first.MainContent + second.MainContent).Should().Be(Body[..200]);
        second.NextOffset.Should().Be(200);
    }

    [Fact]
    public async Task The_last_window_has_no_next_offset_and_a_window_past_the_end_is_empty()
    {
        var last = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 300, offset: 900), TestContext.Current.CancellationToken);
        last.MainContent.Should().Be(Body[900..]);
        last.Truncated.Should().BeTrue("the result is not the whole text: the first 900 characters are left out");
        last.NextOffset.Should().BeNull();

        var past = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 10, offset: 5000), TestContext.Current.CancellationToken);
        past.MainContent.Should().BeEmpty();
        past.TotalLength.Should().Be(1000);
        past.NextOffset.Should().BeNull();
    }

    [Fact]
    public async Task A_result_that_was_not_cut_says_so()
    {
        var whole = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 5000), TestContext.Current.CancellationToken);
        whole.MainContent.Should().Be(Body);
        whole.Truncated.Should().BeFalse();
        whole.TotalLength.Should().Be(1000);
        whole.NextOffset.Should().BeNull();

        var unbounded = await _processor.ExtractContentAsync(RequestedUrl, Options(), TestContext.Current.CancellationToken);
        unbounded.Truncated.Should().BeFalse();
        unbounded.NextOffset.Should().BeNull();
    }

    [Fact]
    public async Task A_window_never_splits_a_surrogate_pair()
    {
        _mainContent = new string('a', 9) + "😀" + "tail"; // the emoji is chars 9 and 10

        var cut = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 10), TestContext.Current.CancellationToken);
        cut.MainContent.Should().Be(new string('a', 9));
        cut.NextOffset.Should().Be(9);

        var rest = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 10, offset: 9), TestContext.Current.CancellationToken);
        rest.MainContent.Should().StartWith("😀");
    }

    [Fact]
    public async Task The_cache_holds_the_whole_page_so_a_different_window_is_not_answered_with_an_earlier_cut()
    {
        var cache = new DictionaryCache();
        _factory.TryCreateCacheService().Returns(cache);

        var cut = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 100), TestContext.Current.CancellationToken);
        var whole = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 5000), TestContext.Current.CancellationToken);
        var next = await _processor.ExtractContentAsync(RequestedUrl, Options(max: 100, offset: 100), TestContext.Current.CancellationToken);

        cut.MainContent.Should().HaveLength(100);
        whole.MainContent.Should().Be(Body);
        whole.FromCache.Should().BeTrue();
        next.MainContent.Should().Be(Body[100..200]);
        await _crawler.Received(1).CrawlAsync(Arg.Any<string>(), Arg.Any<CrawlOptions>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Per_call_shaping_does_not_change_what_a_later_call_reads_from_the_cache()
    {
        var cache = new DictionaryCache();
        _factory.TryCreateCacheService().Returns(cache);

        var lean = Options(max: 10);
        lean.IncludeImages = false;
        lean.IncludeMetadata = false;
        await _processor.ExtractContentAsync(RequestedUrl, lean, TestContext.Current.CancellationToken);

        var rich = Options();
        rich.IncludeImages = true;
        rich.IncludeMetadata = true;
        var full = await _processor.ExtractContentAsync(RequestedUrl, rich, TestContext.Current.CancellationToken);

        full.FromCache.Should().BeTrue();
        full.MainContent.Should().Be(Body);
        full.ImageUrls.Should().ContainSingle();
        full.Metadata.Should().NotBeNull();
    }

    [Fact]
    public async Task The_result_names_the_url_the_content_came_from_after_a_redirect()
    {
        _finalUrl = "https://docs.example.org/moved";

        var result = await _processor.ExtractContentAsync(RequestedUrl, Options(), TestContext.Current.CancellationToken);

        result.FinalUrl.Should().Be("https://docs.example.org/moved");
    }

    [Fact]
    public async Task Without_a_redirect_the_final_url_is_the_requested_one()
    {
        var result = await _processor.ExtractContentAsync(RequestedUrl, Options(), TestContext.Current.CancellationToken);

        result.FinalUrl.Should().Be(RequestedUrl);
    }

    [Fact]
    public async Task Report_refuses_content_from_another_host_and_names_where_the_redirect_went()
    {
        _finalUrl = "https://elsewhere.example.net/landing";
        var options = Options();
        options.CrossHostRedirect = CrossHostRedirectPolicy.Report;

        var ex = await Assert.ThrowsAsync<WebExtractionException>(
            () => _processor.ExtractContentAsync(RequestedUrl, options, TestContext.Current.CancellationToken));

        ex.ErrorCode.Should().Be(ExtractErrorCodes.RedirectedToOtherHost);
        ex.FinalUrl.Should().Be("https://elsewhere.example.net/landing");
        ex.Url.Should().Be(RequestedUrl);
    }

    [Fact]
    public async Task Report_still_reads_a_redirect_that_stays_on_the_same_host()
    {
        _finalUrl = "https://EXAMPLE.com/doc/";
        var options = Options();
        options.CrossHostRedirect = CrossHostRedirectPolicy.Report;

        var result = await _processor.ExtractContentAsync(RequestedUrl, options, TestContext.Current.CancellationToken);

        result.FinalUrl.Should().Be("https://EXAMPLE.com/doc/");
    }

    [Fact]
    public async Task Report_is_final_and_not_retried_at_the_default_retry_count()
    {
        var crawls = 0;
        _crawler.CrawlAsync(Arg.Any<string>(), Arg.Any<CrawlOptions>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                crawls++;
                return new CrawlResult
                {
                    Url = RequestedUrl,
                    FinalUrl = "https://other.example.net/landing",
                    Content = "<html><body>x</body></html>",
                    IsSuccess = true,
                    StatusCode = 200,
                };
            });
        var options = new ExtractOptions { CrossHostRedirect = CrossHostRedirectPolicy.Report, EvaluateQuality = false };

        var act = () => _processor.ExtractContentAsync(RequestedUrl, options, TestContext.Current.CancellationToken);

        var thrown = await act.Should().ThrowAsync<WebExtractionException>();
        thrown.Which.ErrorCode.Should().Be(ExtractErrorCodes.RedirectedToOtherHost);
        crawls.Should().Be(1);
    }

    [Fact]
    public async Task RemoveBoilerplate_off_reads_the_cleaned_page_without_the_density_filter_and_is_cached_apart()
    {
        var cache = new DictionaryCache();
        _factory.TryCreateCacheService().Returns(cache);

        var filtered = await _processor.ExtractContentAsync(RequestedUrl, Options(), TestContext.Current.CancellationToken);
        var keep = Options();
        keep.RemoveBoilerplate = false;
        var whole = await _processor.ExtractContentAsync(RequestedUrl, keep, TestContext.Current.CancellationToken);

        filtered.MainContent.Should().Be(Body);
        whole.MainContent.Should().StartWith("# Site nav").And.EndWith(Body);
        whole.FromCache.Should().BeFalse("the filtered page in the cache is not the page this call asked for");
    }

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, 0)]
    [InlineData(0, -5)]
    public async Task A_negative_offset_or_a_length_below_one_is_rejected_before_any_request(int offset, int? max)
    {
        await Assert.ThrowsAsync<ArgumentException>(
            () => _processor.ExtractContentAsync(RequestedUrl, Options(max, offset), TestContext.Current.CancellationToken));

        await _crawler.DidNotReceive().CrawlAsync(Arg.Any<string>(), Arg.Any<CrawlOptions>(), Arg.Any<CancellationToken>());
    }

    public void Dispose() => _processor.Dispose();

    /// <summary>Hands back the same instance it was given, like an in-process memory cache.</summary>
    private sealed class DictionaryCache : ICacheService
    {
        private readonly ConcurrentDictionary<string, object> _items = new();

        public Task<T?> GetAsync<T>(string key, CancellationToken cancellationToken = default) where T : class
            => Task.FromResult(_items.TryGetValue(key, out var v) ? (T)v : null);

        public Task SetAsync<T>(string key, T value, TimeSpan? expiration = null, CancellationToken cancellationToken = default) where T : class
        {
            _items[key] = value;
            return Task.CompletedTask;
        }

        public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
        {
            _items.TryRemove(key, out _);
            return Task.CompletedTask;
        }

        public Task RemoveByPatternAsync(string pattern, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<bool> ExistsAsync(string key, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(key));

        public Task ExpireAsync(string key, TimeSpan expiration, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<TimeSpan?> GetTimeToLiveAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult<TimeSpan?>(null);

        public Task ExecuteBatchAsync(IEnumerable<CacheOperation> operations, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<CacheStatistics> GetStatisticsAsync(CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
