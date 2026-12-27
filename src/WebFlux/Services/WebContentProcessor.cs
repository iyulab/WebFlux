using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;
using WebFlux.Core.Models.Events;
using WebFlux.Core.Options;
using System.Collections.Concurrent;

using WebFlux.Services.Crawlers;
using WebFlux.Core.Utilities;

namespace WebFlux.Services;

/// <summary>
/// 웹 콘텐츠 처리 파이프라인 메인 클래스
/// 크롤링 → 추출 → 청킹 전체 프로세스 오케스트레이션
/// </summary>
public partial class WebContentProcessor : IWebContentProcessor, IContentExtractService, IContentChunkService, IDisposable
{
    private readonly IServiceFactory _serviceFactory;
    private readonly IEventPublisher _eventPublisher;
    private readonly ILogger<WebContentProcessor> _logger;
    private readonly IResilienceService? _resilienceService;
    private readonly SemaphoreSlim _processingSlot;

    private readonly WebFluxConfiguration _configuration;

    public WebContentProcessor(
        IServiceFactory serviceFactory,
        IEventPublisher eventPublisher,
        ILogger<WebContentProcessor> logger,
        IResilienceService? resilienceService = null,
        IOptions<WebFluxConfiguration>? configuration = null)
    {
        // What AddWebFlux(config => ...) or a "WebFlux" configuration section sets. The per-call entry points start
        // from it; before, they built a fresh configuration each call and the registered one was never read.
        _configuration = configuration?.Value ?? new WebFluxConfiguration();
        _serviceFactory = serviceFactory ?? throw new ArgumentNullException(nameof(serviceFactory));
        _eventPublisher = eventPublisher ?? throw new ArgumentNullException(nameof(eventPublisher));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _resilienceService = resilienceService;
        _processingSlot = new SemaphoreSlim(Environment.ProcessorCount);
    }

    /// <summary>
    /// 웹 콘텐츠 처리 실행
    /// </summary>
    /// <param name="configuration">처리 구성</param>
    /// <param name="cancellationToken">취소 토큰</param>
    /// <returns>처리된 청크 스트림</returns>
    public IAsyncEnumerable<WebContentChunk> ProcessAsync(
        WebFluxConfiguration configuration,
        CancellationToken cancellationToken = default)
        => ProcessCoreAsync(configuration, RunOverrides.None, cancellationToken);

    /// <summary>
    /// What a per-call entry point pins for one run instead of reading it from the configuration: a single page
    /// rather than a site crawl, and the caller's chunking options as given (the configuration keeps only a few of
    /// their fields).
    /// </summary>
    private sealed record RunOverrides(bool SinglePage, ChunkingOptions? Chunking, IReadOnlyList<string>? StartUrls = null)
    {
        public static readonly RunOverrides None = new(false, null);
    }

    private IAsyncEnumerable<WebContentChunk> ProcessCoreAsync(
        WebFluxConfiguration configuration,
        RunOverrides overrides,
        CancellationToken cancellationToken)
    {
        var startUrls = overrides.StartUrls ?? configuration.Crawling.StartUrls ?? (IReadOnlyList<string>)[];
        return WithProcessingEventsAsync(RunPipelineAsync(configuration, overrides, cancellationToken), configuration, startUrls, cancellationToken);
    }

    private IAsyncEnumerable<WebContentChunk> RunPipelineAsync(
        WebFluxConfiguration configuration,
        RunOverrides overrides,
        CancellationToken cancellationToken)
    {
        // 1단계: 크롤링 파이프라인
        var crawlingResults = CrawlWebContent(configuration, overrides, cancellationToken);

        // 2단계: 콘텐츠 추출 파이프라인
        var extractionResults = ExtractContent(crawlingResults, configuration, cancellationToken);

        // 3단계: AI 증강 파이프라인 (선택적)
        var enhancedResults = configuration.AiEnhancement.Enabled
            ? EnhanceContent(extractionResults, configuration, cancellationToken)
            : extractionResults;

        // 4단계: 청킹 파이프라인
        return ChunkContent(enhancedResults, configuration, overrides, cancellationToken);
    }

    /// <summary>
    /// The processing lifecycle every entry point publishes around its chunk stream: <see cref="ProcessingStartedEvent"/>,
    /// a <see cref="ChunkGeneratedEvent"/> per chunk and a <see cref="ProcessingProgressEvent"/> every 10, then
    /// <see cref="ProcessingCompletedEvent"/> — or <see cref="ProcessingFailedEvent"/> when the stream throws (the exception
    /// still reaches the caller). A failing subscriber cannot break the run: the publisher isolates handlers.
    /// </summary>
    private async IAsyncEnumerable<WebContentChunk> WithProcessingEventsAsync(
        IAsyncEnumerable<WebContentChunk> chunks,
        WebFluxConfiguration configuration,
        IReadOnlyList<string> startUrls,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var startTime = DateTimeOffset.UtcNow;
        var processedCount = 0;
        LogStartingWebContentProcessing(_logger, startUrls.Count);

        await _eventPublisher.PublishAsync(new ProcessingStartedEvent
        {
            Message = $"Processing started: {startUrls.Count} URL(s)",
            Configuration = configuration,
            StartUrls = startUrls.ToList(),
            Timestamp = startTime
        }, cancellationToken);

        await using var enumerator = chunks.GetAsyncEnumerator(cancellationToken);
        while (true)
        {
            WebContentChunk chunk;
            try
            {
                if (!await enumerator.MoveNextAsync())
                    break;
                chunk = enumerator.Current;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await _eventPublisher.PublishAsync(new ProcessingFailedEvent
                {
                    Message = $"Processing failed after {processedCount} chunk(s)",
                    Error = ex.Message,
                    ProcessedCount = processedCount,
                    Severity = EventSeverity.Error
                }, CancellationToken.None);
                throw;
            }

            processedCount++;
            await _eventPublisher.PublishAsync(new ChunkGeneratedEvent
            {
                ChunkId = chunk.Id,
                SourceUrl = chunk.SourceUrl,
                ChunkSize = chunk.Content.Length,
                QualityScore = chunk.QualityScore,
                ChunkType = chunk.Type.ToString(),
                SequenceNumber = chunk.SequenceNumber
            }, cancellationToken);

            if (processedCount % 10 == 0)
            {
                await _eventPublisher.PublishAsync(new ProcessingProgressEvent
                {
                    Message = $"Processing: {processedCount} chunk(s)",
                    ProcessedCount = processedCount,
                    ElapsedTime = DateTimeOffset.UtcNow - startTime,
                    CurrentStage = "Chunking"
                }, cancellationToken);
            }

            yield return chunk;
        }

        var elapsed = DateTimeOffset.UtcNow - startTime;
        await _eventPublisher.PublishAsync(new ProcessingCompletedEvent
        {
            Message = $"Processing completed: {processedCount} chunk(s)",
            ProcessedChunkCount = processedCount,
            TotalProcessingTime = elapsed,
            AverageProcessingRate = processedCount / Math.Max(1.0 / 60, elapsed.TotalMinutes)
        }, cancellationToken);

        LogWebContentProcessingCompleted(_logger, processedCount, elapsed);
    }

    /// <summary>
    /// 웹 콘텐츠 크롤링 파이프라인
    /// </summary>
    /// <param name="configuration">구성</param>
    /// <param name="overrides">이 실행에 고정된 값(단일 페이지 여부)</param>
    /// <param name="cancellationToken">취소 토큰</param>
    /// <returns>크롤링된 웹 콘텐츠 스트림</returns>
    private async IAsyncEnumerable<WebContent> CrawlWebContent(
        WebFluxConfiguration configuration,
        RunOverrides overrides,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var crawler = _serviceFactory.CreateCrawler(configuration.Crawling.Strategy);

        // CrawlingConfiguration을 CrawlOptions로 변환
        var crawling = configuration.Crawling;
        var crawlOptions = new CrawlOptions
        {
            // A per-URL entry point processes that page only; the configuration path crawls the site.
            MaxDepth = overrides.SinglePage ? 0 : crawling.MaxDepth,
            MaxPages = overrides.SinglePage ? 1 : crawling.MaxPages,
            DelayMs = crawling.DefaultDelayMs,
            EnableScrolling = false, // 성능 최적화: 기본 스크롤 비활성화 (SPA가 아닌 경우)
            TimeoutMs = crawling.DefaultTimeoutSeconds * 1000,
            ConcurrentRequests = crawling.MaxConcurrentRequests,
            MaxRetries = crawling.DefaultRetryCount,
            RespectRobotsTxt = crawling.RespectRobotsTxt,
            UserAgent = crawling.DefaultUserAgent,
            CustomHeaders = new Dictionary<string, string>(crawling.DefaultHeaders),
            ExcludedExtensions = new HashSet<string>(crawling.DefaultExcludedExtensions)
        };

        // 병렬 URL 크롤링 (성능 최적화: 순차 → 병렬 처리)
        var startUrls = overrides.StartUrls ?? configuration.Crawling.StartUrls ?? (IReadOnlyList<string>)[];
        var crawledCount = 0;

        if (startUrls.Count == 0)
        {
            LogNoUrlsToCrawl(_logger);
            yield break;
        }

        // 병렬 처리를 위한 채널 생성
        var channel = Channel.CreateUnbounded<WebContent>();
        var writer = channel.Writer;
        var reader = channel.Reader;

        // 각 URL을 병렬로 크롤링
        var crawlTasks = startUrls.Select(async url =>
        {
            LogStartingParallelCrawl(_logger, url);

            try
            {
                await foreach (var crawlResult in crawler.CrawlWebsiteAsync(url, crawlOptions, cancellationToken))
                {
                    Interlocked.Increment(ref crawledCount);

                    // CrawlResult를 WebContent로 변환
                    var webContent = new WebContent
                    {
                        Url = crawlResult.Url,
                        Content = crawlResult.Content ?? string.Empty,
                        ContentType = crawlResult.ContentType ?? "text/html",
                        StatusCode = crawlResult.StatusCode,
                        Metadata = BuildCrawledMetadata(crawlResult.Content, crawlResult.ContentType)
                    };

                    LogCrawlResultToWebContent(_logger, crawlResult.Url, crawlResult.Content?.Length ?? 0);

                    await writer.WriteAsync(webContent, cancellationToken);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogFailedToCrawlUrl(_logger, ex, url);
            }
        }).ToList();

        // 모든 크롤링 완료 후 채널 닫기
        var completionTask = Task.Run(async () =>
        {
            await Task.WhenAll(crawlTasks);
            writer.Complete();
            LogParallelCrawlingCompleted(_logger, crawledCount, startUrls.Count);
        }, cancellationToken);

        // 채널에서 결과를 스트리밍으로 반환
        await foreach (var webContent in reader.ReadUntilCancelledAsync(cancellationToken))
        {
            yield return webContent;
        }

        await completionTask;
    }

    /// <summary>
    /// 콘텐츠 추출 파이프라인
    /// </summary>
    /// <param name="webContents">웹 콘텐츠 스트림</param>
    /// <param name="configuration">구성</param>
    /// <param name="cancellationToken">취소 토큰</param>
    /// <returns>추출된 콘텐츠 스트림</returns>
    private async IAsyncEnumerable<ExtractedContent> ExtractContent(
        IAsyncEnumerable<WebContent> webContents,
        WebFluxConfiguration configuration,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // 병렬 처리를 위한 채널 설정
        var channel = Channel.CreateUnbounded<ExtractedContent>();
        var writer = channel.Writer;
        var reader = channel.Reader;
        var extractedCount = 0;

        // 백그라운드에서 추출 작업 실행
        var extractionTask = Task.Run(async () =>
        {
            try
            {
                var tasks = new List<Task>();
                var semaphore = new SemaphoreSlim(configuration.Performance.MaxDegreeOfParallelism);

                await foreach (var webContent in webContents.WithCancellation(cancellationToken))
                {
                    var task = ProcessSingleContent(webContent, configuration, writer, semaphore, cancellationToken);
                    tasks.Add(task);

                    // 완료된 작업 정리
                    tasks.RemoveAll(t => t.IsCompleted);
                }

                // 모든 작업 완료 대기
                await Task.WhenAll(tasks);
                writer.Complete();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogContentExtractionFailed(_logger, ex);
                writer.Complete(ex);
            }
        }, cancellationToken);

        // 결과를 스트리밍으로 반환
        var totalChars = 0;
        await foreach (var extracted in reader.ReadUntilCancelledAsync(cancellationToken))
        {
            extractedCount++;
            totalChars += (extracted.Text?.Length ?? 0);
            yield return extracted;
        }

        await extractionTask;
        LogExtractedDocuments(_logger, extractedCount, totalChars);
    }

    /// <summary>
    /// 개별 웹 콘텐츠 처리
    /// </summary>
    /// <param name="webContent">웹 콘텐츠</param>
    /// <param name="configuration">구성</param>
    /// <param name="writer">채널 라이터</param>
    /// <param name="semaphore">동시성 제어</param>
    /// <param name="cancellationToken">취소 토큰</param>
    private async Task ProcessSingleContent(
        WebContent webContent,
        WebFluxConfiguration configuration,
        ChannelWriter<ExtractedContent> writer,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);

        try
        {
            var content = webContent.Content ?? string.Empty;
            LogExtractingFromWebContent(_logger, webContent.Url, content.Length);

            var extractor = _serviceFactory.CreateContentExtractor(webContent.ContentType);

            ExtractedContent extracted;

            // ResilienceService가 등록되어 있으면 재시도 정책 적용
            if (_resilienceService != null)
            {
                var retryPolicy = new Core.Models.RetryPolicy
                {
                    MaxRetryAttempts = 2,
                    BaseDelay = TimeSpan.FromSeconds(1),
                    Strategy = Core.Models.RetryStrategy.ExponentialBackoff
                };

                extracted = await _resilienceService.ExecuteWithRetryAsync(
                    async ct => await extractor.ExtractAutoAsync(
                        content,
                        webContent.Url,
                        webContent.ContentType,
                        ct),
                    retryPolicy,
                    cancellationToken);
            }
            else
            {
                extracted = await extractor.ExtractAutoAsync(
                    content,
                    webContent.Url,
                    webContent.ContentType,
                    cancellationToken);
            }

            LogExtractionComplete(_logger, webContent.Url, extracted.Text?.Length ?? 0, extracted.MainContent?.Length ?? 0);

            await writer.WriteAsync(extracted, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailedToExtractContent(_logger, ex, webContent.Url);
            // 에러가 발생해도 파이프라인 계속 진행
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// AI 증강 파이프라인 (Priority 3 최적화: 병렬 처리)
    /// </summary>
    /// <param name="extractedContents">추출된 콘텐츠 스트림</param>
    /// <param name="configuration">구성</param>
    /// <param name="cancellationToken">취소 토큰</param>
    /// <returns>AI 증강된 콘텐츠 스트림</returns>
    private async IAsyncEnumerable<ExtractedContent> EnhanceContent(
        IAsyncEnumerable<ExtractedContent> extractedContents,
        WebFluxConfiguration configuration,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var aiService = _serviceFactory.CreateAiEnhancementService();
        if (aiService == null || !await aiService.IsAvailableAsync(cancellationToken))
        {
            LogAiEnhancementSkipped(_logger);
            await foreach (var content in extractedContents.WithCancellation(cancellationToken))
            {
                yield return content;
            }
            yield break;
        }

        // Priority 3: 병렬 처리를 위한 채널 설정
        var channel = Channel.CreateUnbounded<ExtractedContent>();
        var writer = channel.Writer;
        var reader = channel.Reader;
        var enhancedCount = 0;

        // 백그라운드에서 AI 증강 작업 병렬 실행
        var enhancementTask = Task.Run(async () =>
        {
            try
            {
                var tasks = new List<Task>();
                var semaphore = new SemaphoreSlim(configuration.Performance.MaxDegreeOfParallelism);

                await foreach (var extracted in extractedContents.WithCancellation(cancellationToken))
                {
                    var task = ProcessSingleEnhancement(extracted, aiService, configuration, writer, semaphore, cancellationToken);
                    tasks.Add(task);

                    // 완료된 작업 정리
                    tasks.RemoveAll(t => t.IsCompleted);
                }

                // 모든 작업 완료 대기
                await Task.WhenAll(tasks);
                writer.Complete();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogAiEnhancementPipelineFailed(_logger, ex);
                writer.Complete(ex);
            }
        }, cancellationToken);

        // 결과를 스트리밍으로 반환
        await foreach (var enhanced in reader.ReadUntilCancelledAsync(cancellationToken))
        {
            enhancedCount++;
            yield return enhanced;
        }

        await enhancementTask;
        LogEnhancedDocuments(_logger, enhancedCount, enhancedCount > 0 ? 12 : 0);
    }

    /// <summary>
    /// 개별 AI 증강 처리 (Priority 3 최적화: 병렬 처리 지원)
    /// </summary>
    private async Task ProcessSingleEnhancement(
        ExtractedContent extracted,
        IAiEnhancementService aiService,
        WebFluxConfiguration configuration,
        ChannelWriter<ExtractedContent> writer,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);

        try
        {
            var enhancementOptions = ToEnhancementOptions(configuration.AiEnhancement);

            var enhanced = await aiService.EnhanceAsync(
                extracted.MainContent ?? extracted.Text,
                enhancementOptions,
                cancellationToken);

            // AI 메타데이터를 기존 메타데이터와 병합
            if (extracted.Metadata == null)
            {
                extracted.Metadata = enhanced.Metadata;
            }
            else
            {
                // 기존 HTML 메타데이터와 AI 메타데이터 병합
                extracted.Metadata.Source = MetadataSource.Merged;
                if (string.IsNullOrEmpty(extracted.Metadata.Title) && !string.IsNullOrEmpty(enhanced.Metadata.Title))
                    extracted.Metadata.Title = enhanced.Metadata.Title;
                if (string.IsNullOrEmpty(extracted.Metadata.Description) && !string.IsNullOrEmpty(enhanced.Metadata.Description))
                    extracted.Metadata.Description = enhanced.Metadata.Description;

                // AI 전용 필드 추가
                extracted.Metadata.Topics = enhanced.Metadata.Topics;
                foreach (var kvp in enhanced.Metadata.SchemaSpecificData)
                {
                    extracted.Metadata.SchemaSpecificData[kvp.Key] = kvp.Value;
                }
            }
            extracted.AiSummary = enhanced.Summary;

            await writer.WriteAsync(extracted, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogAiEnhancementFailed(_logger, ex, extracted.Url);
            // 실패해도 원본 콘텐츠는 반환
            await writer.WriteAsync(extracted, cancellationToken);
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// 콘텐츠 청킹 파이프라인 (Priority 3 최적화: 병렬 처리)
    /// </summary>
    /// <param name="extractedContents">추출된 콘텐츠 스트림</param>
    /// <param name="configuration">구성</param>
    /// <param name="overrides">이 실행에 고정된 값(호출자의 청킹 옵션)</param>
    /// <param name="cancellationToken">취소 토큰</param>
    /// <returns>청킹된 콘텐츠 스트림</returns>
    private async IAsyncEnumerable<WebContentChunk> ChunkContent(
        IAsyncEnumerable<ExtractedContent> extractedContents,
        WebFluxConfiguration configuration,
        RunOverrides overrides,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // Priority 3: 병렬 처리를 위한 채널 설정
        var channel = Channel.CreateUnbounded<WebContentChunk>();
        var writer = channel.Writer;
        var reader = channel.Reader;
        var totalChunks = 0;
        var documentCount = 0;

        // 백그라운드에서 청킹 작업 병렬 실행
        var chunkingTask = Task.Run(async () =>
        {
            try
            {
                var tasks = new List<Task>();
                var semaphore = new SemaphoreSlim(configuration.Performance.MaxDegreeOfParallelism);
                var docCounter = 0;

                await foreach (var extracted in extractedContents.WithCancellation(cancellationToken))
                {
                    var docNum = Interlocked.Increment(ref docCounter);
                    var task = ProcessSingleChunking(extracted, docNum, configuration, overrides, writer, semaphore, cancellationToken);
                    tasks.Add(task);

                    // 완료된 작업 정리
                    tasks.RemoveAll(t => t.IsCompleted);
                }

                // 모든 작업 완료 대기
                await Task.WhenAll(tasks);
                writer.Complete();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogChunkingPipelineFailed(_logger, ex);
                writer.Complete(ex);
            }
        }, cancellationToken);

        // 결과를 스트리밍으로 반환
        await foreach (var chunk in reader.ReadUntilCancelledAsync(cancellationToken))
        {
            documentCount = Math.Max(documentCount, chunk.AdditionalMetadata.TryGetValue("DocumentNumber", out var docNum) ?
                (int)docNum : documentCount);
            totalChunks++;
            yield return chunk;
        }

        await chunkingTask;
        LogChunkedDocuments(_logger, documentCount, totalChunks);
    }

    /// <summary>
    /// 개별 청킹 처리 (Priority 3 최적화: 병렬 처리 지원)
    /// </summary>
    private async Task ProcessSingleChunking(
        ExtractedContent extracted,
        int documentNumber,
        WebFluxConfiguration configuration,
        RunOverrides overrides,
        ChannelWriter<WebContentChunk> writer,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken);

        try
        {
            LogChunkingDocument(_logger, documentNumber, extracted.Text?.Length ?? 0, extracted.MainContent?.Length ?? 0);

            // The caller's options as given (their strategy too); otherwise the configuration's.
            var chunkingStrategy = _serviceFactory.CreateChunkingStrategy(
                (overrides.Chunking?.Strategy ?? configuration.Chunking.DefaultStrategy).ToString());
            var chunkingOptions = overrides.Chunking ?? new ChunkingOptions
            {
                MaxChunkSize = configuration.Chunking.MaxChunkSize,
                MinChunkSize = configuration.Chunking.MinChunkSize,
                ChunkOverlap = configuration.Chunking.OverlapSize
            };

            var chunks = await chunkingStrategy.ChunkAsync(
                extracted,
                chunkingOptions,
                cancellationToken);
            AttachSource(chunks, extracted);

            LogChunkedDocument(_logger, documentNumber, chunks.Count);

            // 각 청크에 document number 메타데이터 추가
            foreach (var chunk in chunks)
            {
                chunk.AdditionalMetadata["DocumentNumber"] = documentNumber;
                await writer.WriteAsync(chunk, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailedToChunkDocument(_logger, ex, documentNumber);
            // 에러가 발생해도 파이프라인 계속 진행
        }
        finally
        {
            semaphore.Release();
        }
    }

    /// <summary>
    /// 리소스 정리
    /// </summary>
    public void Dispose()
    {
        _processingSlot?.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// The AI-enhancement options the crawl path hands the enhancement service, from the configuration. Before
    /// 0.14.0 this mapping carried only the two enable switches and hard-coded the rest (<c>EnableRewrite = false</c>,
    /// parallel on, no summary/rewrite options, no timeout), so <c>AiEnhancementConfiguration.EnableRewrite</c> and
    /// <c>TimeoutMs</c> were declared and read by nothing on this path.
    /// </summary>
    internal static Core.Options.EnhancementOptions ToEnhancementOptions(AiEnhancementConfiguration configuration) => new()
    {
        EnableSummary = configuration.EnableSummary,
        EnableMetadata = configuration.EnableMetadata,
        EnableRewrite = configuration.EnableRewrite,
        EnableParallelProcessing = configuration.EnableParallelProcessing,
        SummaryOptions = configuration.Summary,
        RewriteOptions = configuration.Rewrite,
        TimeoutMs = configuration.TimeoutMs
    };

    internal static WebContentMetadata BuildCrawledMetadata(string? content, string? contentType) => new()
    {
        Title = ExtractTitle(content),
        ContentType = contentType ?? "text/html",
        ContentLength = content?.Length ?? 0,

        // What the page declares (html lang, xml:lang, meta language), or nothing. Every crawled page used to be stamped "ko".
        Language = MetadataExtractor.ReadDeclaredLanguage(content)
    };

    private static string ExtractTitle(string? content)
    {
        if (string.IsNullOrEmpty(content))
            return "Untitled";

        var titleMatch = System.Text.RegularExpressions.Regex.Match(content, @"<title[^>]*>([^<]+)</title>",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        return titleMatch.Success ? titleMatch.Groups[1].Value.Trim() : "Untitled";
    }

    // IWebContentProcessor interface implementations (stub implementations for build completion)

    public async Task<IReadOnlyList<WebContentChunk>> ProcessUrlAsync(
        string url,
        ChunkingOptions? chunkingOptions = null,
        CancellationToken cancellationToken = default)
    {
        if (chunkingOptions != null)
        {
            var validation = chunkingOptions.Validate();
            if (!validation.IsValid)
                throw new ArgumentException($"Invalid chunking options: {string.Join(", ", validation.Errors)}");
        }

        LogProcessingSingleUrl(_logger, url);

        // The registered configuration (AddWebFlux(config => ...) / a "WebFlux" section), with this call's URL,
        // single-page scope and chunking options pinned on top.
        // ProcessAsync를 호출하여 파이프라인 실행
        var chunks = new List<WebContentChunk>();

        await foreach (var chunk in ProcessCoreAsync(_configuration, new RunOverrides(SinglePage: true, chunkingOptions, [url]), cancellationToken))
        {
            chunks.Add(chunk);
        }

        LogCompletedProcessingUrl(_logger, url, chunks.Count);

        return chunks.AsReadOnly();
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<WebContentChunk>>> ProcessUrlsBatchAsync(
        IEnumerable<string> urls,
        ChunkingOptions? chunkingOptions = null,
        CancellationToken cancellationToken = default)
    {
        if (chunkingOptions != null)
        {
            var validation = chunkingOptions.Validate();
            if (!validation.IsValid)
                throw new ArgumentException($"Invalid chunking options: {string.Join(", ", validation.Errors)}");
        }

        var urlList = urls.ToList();
        LogProcessingBatch(_logger, urlList.Count);

        var results = new ConcurrentDictionary<string, IReadOnlyList<WebContentChunk>>();
        var semaphore = new SemaphoreSlim(Environment.ProcessorCount);

        var tasks = urlList.Select(async url =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var chunks = await ProcessUrlAsync(url, chunkingOptions, cancellationToken).ConfigureAwait(false);
                results[url] = chunks;
            }
            catch (Exception ex) when ((ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) && (ex is not (InvalidOperationException or NotSupportedException)))
            {
                // A page that cannot be fetched or chunked yields no chunks. A pipeline that cannot run at all (a
                // missing package, a strategy that does not exist) is not a per-URL outcome: it throws, instead of
                // returning an empty result for every URL.
                LogFailedToProcessUrlInBatch(_logger, ex, url);
                results[url] = Array.Empty<WebContentChunk>();
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);

        LogBatchProcessingCompleted(_logger, urlList.Count);
        return results.ToDictionary(kvp => kvp.Key, kvp => kvp.Value).AsReadOnly();
    }

    public IAsyncEnumerable<WebContentChunk> ProcessWebsiteAsync(
        string startUrl,
        CrawlOptions? crawlOptions = null,
        ChunkingOptions? chunkingOptions = null,
        CancellationToken cancellationToken = default)
        => WithProcessingEventsAsync(
            ProcessWebsiteCoreAsync(startUrl, crawlOptions, chunkingOptions, cancellationToken),
            _configuration, [startUrl], cancellationToken);

    private async IAsyncEnumerable<WebContentChunk> ProcessWebsiteCoreAsync(
        string startUrl,
        CrawlOptions? crawlOptions,
        ChunkingOptions? chunkingOptions,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (crawlOptions != null)
        {
            var crawlValidation = crawlOptions.Validate();
            if (!crawlValidation.IsValid)
                throw new ArgumentException($"Invalid crawl options: {string.Join(", ", crawlValidation.Errors)}");
        }

        if (chunkingOptions != null)
        {
            var chunkValidation = chunkingOptions.Validate();
            if (!chunkValidation.IsValid)
                throw new ArgumentException($"Invalid chunking options: {string.Join(", ", chunkValidation.Errors)}");
        }

        LogProcessingWebsite(_logger, startUrl, crawlOptions?.UseDynamicRendering ?? false);

        // The caller's strategy: DepthFirst and Sitemap used to fall back to BreadthFirst here, so
        // `CrawlStrategy.Sitemap` never read a sitemap on this path. UseDynamicRendering still wins.
        var crawlStrategy = crawlOptions?.UseDynamicRendering == true
            ? CrawlStrategy.Dynamic
            : crawlOptions?.Strategy ?? CrawlStrategy.BreadthFirst;

        var crawler = _serviceFactory.CreateCrawler(crawlStrategy);

        // CrawlOptions 적용
        var effectiveCrawlOptions = crawlOptions ?? new CrawlOptions
        {
            MaxDepth = 1,
            MaxPages = 1,
            DelayMs = 0,
            TimeoutMs = 15000
        };

        LogUsingCrawler(_logger, crawlStrategy, effectiveCrawlOptions.UseDynamicRendering);

        // 크롤링 및 처리
        await foreach (var crawlResult in crawler.CrawlWebsiteAsync(startUrl, effectiveCrawlOptions, cancellationToken))
        {
            if (string.IsNullOrEmpty(crawlResult.Content))
            {
                LogEmptyContentFromUrl(_logger, crawlResult.Url);
                continue;
            }

            // 콘텐츠 추출
            var extractor = _serviceFactory.CreateContentExtractor(crawlResult.ContentType ?? "text/html");
            var extracted = await extractor.ExtractAutoAsync(
                crawlResult.Content,
                crawlResult.Url,
                crawlResult.ContentType ?? "text/html",
                cancellationToken);

            if (string.IsNullOrEmpty(extracted.MainContent) && string.IsNullOrEmpty(extracted.Text))
            {
                LogNoExtractableContentFromUrl(_logger, crawlResult.Url);
                continue;
            }

            // Metadata: the HTML snapshot and, when asked for, the AI extraction (CrawlOptions' five metadata
            // options were declared and read by nothing before 0.13.0).
            var enricher = _serviceFactory.TryCreateMetadataEnricher();
            if (enricher is not null)
            {
                extracted = await enricher.EnrichAsync(
                    extracted, crawlResult.Content, crawlResult.ContentType ?? "text/html", effectiveCrawlOptions, cancellationToken);
            }

            // 청킹
            var chunkingStrategy = _serviceFactory.CreateChunkingStrategy(
                (chunkingOptions?.Strategy ?? ChunkingStrategyType.Auto).ToString());

            var effectiveChunkingOptions = chunkingOptions ?? new ChunkingOptions
            {
                MaxChunkSize = 1000,
                ChunkOverlap = 50
            };

            var chunks = await chunkingStrategy.ChunkAsync(
                extracted,
                effectiveChunkingOptions,
                cancellationToken);
            AttachSource(chunks, extracted);

            LogGeneratedChunksFromUrl(_logger, chunks.Count, crawlResult.Url);

            foreach (var chunk in chunks)
            {
                yield return chunk;
            }
        }
    }

    public async Task<IReadOnlyList<WebContentChunk>> ProcessHtmlAsync(
        string htmlContent,
        string sourceUrl,
        ChunkingOptions? chunkingOptions = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(htmlContent))
            throw new ArgumentException("HTML content cannot be null or empty", nameof(htmlContent));

        if (chunkingOptions != null)
        {
            var validation = chunkingOptions.Validate();
            if (!validation.IsValid)
                throw new ArgumentException($"Invalid chunking options: {string.Join(", ", validation.Errors)}");
        }

        LogProcessingHtmlContent(_logger, sourceUrl, htmlContent.Length);

        // 콘텐츠 추출
        var extractor = _serviceFactory.CreateContentExtractor("text/html");
        var extracted = await extractor.ExtractAutoAsync(
            htmlContent,
            sourceUrl,
            "text/html",
            cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrEmpty(extracted.MainContent) && string.IsNullOrEmpty(extracted.Text))
        {
            LogNoExtractableContentFromHtml(_logger, sourceUrl);
            return Array.Empty<WebContentChunk>();
        }

        // 청킹
        var effectiveOptions = chunkingOptions ?? new ChunkingOptions
        {
            MaxChunkSize = 1000,
            ChunkOverlap = 50
        };

        var chunkingStrategy = _serviceFactory.CreateChunkingStrategy(
            effectiveOptions.Strategy.ToString());

        var chunks = await chunkingStrategy.ChunkAsync(
            extracted,
            effectiveOptions,
            cancellationToken).ConfigureAwait(false);
        AttachSource(chunks, extracted);

        LogGeneratedChunksFromHtml(_logger, chunks.Count, sourceUrl);

        return chunks;
    }

    // Every chunk the processor returns names the page it came from (IEnrichedChunk.Source); one source per page, shared.
    private static void AttachSource(IReadOnlyList<WebContentChunk> chunks, ExtractedContent extracted)
    {
        var source = SourceMetadata.FromExtractedContent(extracted, chunks.Count);
        foreach (var chunk in chunks)
        {
            chunk.Source ??= source;
        }
    }

    // Every ChunkingStrategyType member has a keyed IChunkingStrategy registration (AddWebFlux), and the processor resolves
    // the strategy by that name — so the enum is the list, not a second hand-kept copy.
    public IReadOnlyList<string> GetAvailableChunkingStrategies() => Enum.GetNames<ChunkingStrategyType>();

    #region 경량 추출 API 구현

    /// <summary>
    /// 단일 URL에서 콘텐츠를 추출합니다 (청킹 없음)
    /// </summary>
    public async Task<ExtractedContent> ExtractContentAsync(
        string url,
        ExtractOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var startTime = DateTimeOffset.UtcNow;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        options ??= ExtractOptions.Default;

        var optionsValidation = options.Validate();
        if (!optionsValidation.IsValid)
            throw new ArgumentException($"Invalid extract options: {string.Join(", ", optionsValidation.Errors)}");

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            LogExtractingContent(_logger, url);

            // URL 유효성 검사
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                throw new WebExtractionException(url, ExtractErrorCodes.InvalidUrl, "Invalid URL format");
            }

            // The cache holds the whole page as extracted (before the per-call window, image and metadata choices), keyed
            // by what changes that page: format, rendering and the boilerplate filter. Each call shapes its own copy, so one caller's window or
            // dropped fields never reach the next caller.
            var cacheService = _serviceFactory.TryCreateCacheService();
            var cacheKey = $"extract:{url}:{options.Format}:{(options.UseDynamicRendering ? "dynamic" : "static")}:{(options.RemoveBoilerplate ? "fit" : "raw")}";
            if (options.UseCache && !options.ForceRefresh && cacheService != null)
            {
                var cached = await cacheService.GetAsync<ExtractedContent>(cacheKey, cancellationToken).ConfigureAwait(false);

                if (cached != null)
                {
                    LogCacheHit(_logger, url);
                    ThrowIfRedirectedToOtherHost(url, cached.FinalUrl, options);
                    if (options.EvaluateQuality && cached.Quality == null)
                    {
                        await EvaluateQualityAsync(cached, cached.OriginalHtml ?? string.Empty, cancellationToken).ConfigureAwait(false);
                    }

                    var fromCache = ShapeForCall(cached, options);
                    fromCache.FromCache = true;
                    return fromCache;
                }
            }

            // 크롤링 전략 선택
            var crawlStrategy = options.UseDynamicRendering
                ? CrawlStrategy.Dynamic
                : CrawlStrategy.BreadthFirst;

            var crawler = _serviceFactory.CreateCrawler(crawlStrategy);

            var crawlOptions = new CrawlOptions
            {
                MaxDepth = 0,
                MaxPages = 1,
                TimeoutMs = options.TimeoutSeconds * 1000,
                UserAgent = options.UserAgent,
                WaitForSelector = options.WaitForSelector,
                UseDynamicRendering = options.UseDynamicRendering,
                CustomHeaders = options.CustomHeaders,
                RespectRobotsTxt = options.RespectRobotsTxt,
                // This path owns the retries (the loop below), for every kind of crawler. Left at
                // its default the crawler would retry inside each of our attempts and the two
                // counts would multiply.
                MaxRetries = 0
            };

            // 크롤링 실행 (재시도 로직 포함)
            CrawlResult? crawlResult = null;
            var retryCount = 0;

            while (retryCount <= options.MaxRetries)
            {
                try
                {
                    crawlResult = await crawler.CrawlAsync(url, crawlOptions, cancellationToken).ConfigureAwait(false);

                    if (crawlResult.IsSuccess)
                    {
                        break;
                    }

                    // A robots.txt refusal is a policy answer, not a failed request: retrying it
                    // cannot change the outcome and only spends the backoff budget.
                    if (crawlResult.DisallowedByRobotsTxt)
                    {
                        break;
                    }

                    // Nor is a timeout: TimeoutSeconds is the caller's bound on this URL, and
                    // retrying would multiply it by MaxRetries + 1.
                    if (crawlResult.TimedOut)
                    {
                        break;
                    }

                    // Nor is an answer that a second request cannot change (404, 403, 410 ...).
                    if (!CrawlRetryPolicy.IsRetryable(crawlResult))
                    {
                        break;
                    }
                }
                catch (Exception ex) when (
                    retryCount < options.MaxRetries &&
                    ex is HttpRequestException or IOException or TaskCanceledException)
                {
                    LogCrawlAttemptFailed(_logger, ex, retryCount + 1, url);
                }

                retryCount++;
                if (retryCount <= options.MaxRetries)
                {
                    await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, retryCount - 1)), cancellationToken).ConfigureAwait(false);
                }
            }

            if (crawlResult == null || !crawlResult.IsSuccess)
            {
                // Carry the policy refusal across the boundary: CrawlResult knows the difference
                // between "robots.txt says no" and "the request failed", and the caller needs it
                // too — a StatusCode of 0 would otherwise arrive as the catch-all Unknown.
                var errorCode = crawlResult?.DisallowedByRobotsTxt == true
                    ? ExtractErrorCodes.DisallowedByRobotsTxt
                    : crawlResult?.TimedOut == true
                    ? ExtractErrorCodes.Timeout
                    : crawlResult?.BlockedAddress == true
                    ? ExtractErrorCodes.BlockedAddress
                    : crawlResult?.ResponseTooLarge == true
                    ? ExtractErrorCodes.ResponseTooLarge
                    : crawlResult?.StatusCode != null
                        ? ExtractErrorCodes.FromHttpStatusCode(crawlResult.StatusCode)
                        : ExtractErrorCodes.NetworkError;

                throw new WebExtractionException(
                    url,
                    errorCode,
                    crawlResult?.ErrorMessage ?? "Failed to crawl URL",
                    crawlResult?.StatusCode);
            }

            var finalUrl = string.IsNullOrEmpty(crawlResult.FinalUrl) ? url : crawlResult.FinalUrl;
            ThrowIfRedirectedToOtherHost(url, finalUrl, options);

            if (string.IsNullOrWhiteSpace(crawlResult.Content))
            {
                throw new WebExtractionException(url, ExtractErrorCodes.EmptyContent, "Empty content received", crawlResult.StatusCode);
            }

            // 콘텐츠 추출
            var extractor = _serviceFactory.CreateContentExtractor(crawlResult.ContentType ?? "text/html");
            var extracted = await extractor.ExtractAutoAsync(
                crawlResult.Content,
                url,
                crawlResult.ContentType ?? "text/html",
                cancellationToken).ConfigureAwait(false);

            // The extractor's MainContent is the text-density-filtered page (FitMarkdown) when it has one. With the filter
            // turned off the caller gets the cleaned page before that filter (RawMarkdown).
            if (!options.RemoveBoilerplate && !string.IsNullOrWhiteSpace(extracted.RawMarkdown))
            {
                extracted.MainContent = extracted.RawMarkdown.Trim();
                extracted.Text = extracted.MainContent;
                extracted.CharacterCount = extracted.MainContent.Length;
            }

            // 포맷 변환
            extracted = ApplyOutputFormat(extracted, options.Format, crawlResult.Content);

            // Quality is a property of the page, so it is judged on the whole text, before any window.
            if (options.EvaluateQuality)
            {
                await EvaluateQualityAsync(extracted, crawlResult.Content, cancellationToken).ConfigureAwait(false);
            }

            extracted.FinalUrl = finalUrl;
            extracted.OriginalHtml = crawlResult.Content;
            extracted.ProcessingTimeMs = (int)sw.ElapsedMilliseconds;

            if (options.UseCache && cacheService != null)
            {
                await cacheService.SetAsync(
                    cacheKey,
                    extracted,
                    TimeSpan.FromMinutes(options.CacheExpirationMinutes),
                    cancellationToken).ConfigureAwait(false);
            }

            var result = ShapeForCall(extracted, options);

            LogExtractedContentFromUrl(_logger, url, result.MainContent?.Length ?? 0, sw.ElapsedMilliseconds);

            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Not the caller's cancellation: a timeout inside the request (HttpClient reports one this way).
            throw new WebExtractionException(url, ExtractErrorCodes.Timeout, "The request timed out");
        }
        catch (Exception ex) when (ex is not WebExtractionException and not OperationCanceledException)
        {
            LogFailedToExtractContentFromUrl(_logger, ex, url);
            throw new WebExtractionException(url, ExtractErrorCodes.Unknown, ex.Message, innerException: ex);
        }
    }

    /// <summary>
    /// 여러 URL에서 콘텐츠를 배치 추출합니다
    /// </summary>
    public async Task<BatchExtractResult> ExtractBatchAsync(
        IEnumerable<string> urls,
        ExtractOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var startTime = DateTimeOffset.UtcNow;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        options ??= ExtractOptions.Default;

        var optionsValidation = options.Validate();
        if (!optionsValidation.IsValid)
            throw new ArgumentException($"Invalid extract options: {string.Join(", ", optionsValidation.Errors)}");

        var urlList = urls.ToList();
        var succeeded = new ConcurrentBag<ExtractedContent>();
        var failed = new ConcurrentBag<FailedExtraction>();
        var cacheHits = 0;
        var processingTimes = new ConcurrentBag<long>();
        var domainCounts = new ConcurrentDictionary<string, int>();

        LogStartingBatchExtraction(_logger, urlList.Count);

        // Rate Limiter 생성
        var rateLimiter = options.EnableDomainRateLimiting
            ? _serviceFactory.TryCreateDomainRateLimiter()
            : null;

        // 병렬 처리
        var semaphore = new SemaphoreSlim(options.MaxConcurrency);
        var tasks = urlList.Select(async url =>
        {
            await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var domain = GetDomain(url);
                domainCounts.AddOrUpdate(domain, 1, (_, count) => count + 1);

                var itemTimer = System.Diagnostics.Stopwatch.StartNew();
                var item = await ExtractOneForBatchAsync(url, domain, options, rateLimiter, cancellationToken).ConfigureAwait(false);
                processingTimes.Add(itemTimer.ElapsedMilliseconds);

                if (item.Content is { } content)
                {
                    succeeded.Add(content);
                    if (content.FromCache)
                    {
                        Interlocked.Increment(ref cacheHits);
                    }
                }
                else
                {
                    failed.Add(item.Failure!);
                }
            }
            finally
            {
                semaphore.Release();
            }
        });

        await Task.WhenAll(tasks).ConfigureAwait(false);

        sw.Stop();

        // 통계 계산
        var succeededList = succeeded.ToList();
        var failedList = failed.ToList();
        var processingTimesList = processingTimes.ToList();

        var statistics = new BatchStatistics
        {
            AverageProcessingTimeMs = processingTimesList.Count > 0 ? processingTimesList.Average() : 0,
            TotalCharactersExtracted = succeededList.Sum(c => c.MainContent?.Length ?? 0),
            CacheHitRate = urlList.Count > 0 ? (double)cacheHits / urlList.Count : 0,
            CacheHits = cacheHits,
            CacheMisses = urlList.Count - cacheHits,
            ProcessedByDomain = domainCounts.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            FailuresByErrorCode = failedList
                .GroupBy(f => f.ErrorCode)
                .ToDictionary(g => g.Key, g => g.Count()),
            MinProcessingTimeMs = processingTimesList.Count > 0 ? processingTimesList.Min() : 0,
            MaxProcessingTimeMs = processingTimesList.Count > 0 ? processingTimesList.Max() : 0,
            DynamicRenderingCount = options.UseDynamicRendering ? succeededList.Count : 0,
            StaticRenderingCount = options.UseDynamicRendering ? 0 : succeededList.Count
        };

        var result = new BatchExtractResult
        {
            Succeeded = succeededList,
            Failed = failedList,
            TotalDurationMs = sw.ElapsedMilliseconds,
            Statistics = statistics,
            StartTime = startTime,
            EndTime = DateTimeOffset.UtcNow
        };

        LogBatchExtractionCompleted(_logger, succeededList.Count, urlList.Count, result.SuccessRate, sw.ElapsedMilliseconds);

        return result;
    }

    // One URL of a batch: the content, or the failure as a FailedExtraction. The caller's cancellation propagates;
    // every other failure belongs to this URL and must not end the batch.
    private async Task<ExtractStreamItem> ExtractOneForBatchAsync(
        string url,
        string domain,
        ExtractOptions options,
        IDomainRateLimiter? rateLimiter,
        CancellationToken cancellationToken)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var content = rateLimiter != null && options.EnableDomainRateLimiting
                ? await rateLimiter.ExecuteAsync(
                    domain,
                    TimeSpan.FromMilliseconds(options.DomainMinIntervalMs),
                    () => ExtractContentAsync(url, options, cancellationToken),
                    cancellationToken).ConfigureAwait(false)
                : await ExtractContentAsync(url, options, cancellationToken).ConfigureAwait(false);
            return new ExtractStreamItem { Url = url, Content = content };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (WebExtractionException ex)
        {
            return new ExtractStreamItem
            {
                Url = url,
                Failure = new FailedExtraction
                {
                    Url = url,
                    ErrorCode = ex.ErrorCode,
                    ErrorMessage = ex.Message,
                    HttpStatusCode = ex.HttpStatusCode,
                    RetryCount = options.MaxRetries,
                    ProcessingTimeMs = sw.ElapsedMilliseconds,
                    Exception = ex.InnerException ?? ex
                }
            };
        }
        catch (Exception ex)
        {
            return new ExtractStreamItem
            {
                Url = url,
                Failure = new FailedExtraction
                {
                    Url = url,
                    ErrorCode = ExtractErrorCodes.Unknown,
                    ErrorMessage = ex.Message,
                    ProcessingTimeMs = sw.ElapsedMilliseconds,
                    Exception = ex
                }
            };
        }
    }

    /// <summary>
    /// 여러 URL에서 콘텐츠를 스트리밍으로 배치 추출합니다
    /// </summary>
    public async IAsyncEnumerable<ExtractStreamItem> ExtractBatchStreamAsync(
        IEnumerable<string> urls,
        ExtractOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        options ??= ExtractOptions.Default;
        var urlList = urls.ToList();

        LogStartingStreamingBatchExtraction(_logger, urlList.Count);

        // Rate Limiter 생성
        var rateLimiter = options.EnableDomainRateLimiting
            ? _serviceFactory.TryCreateDomainRateLimiter()
            : null;

        // 채널 기반 스트리밍
        var channel = Channel.CreateUnbounded<ExtractStreamItem>();
        var writer = channel.Writer;
        var reader = channel.Reader;

        // 백그라운드에서 추출 작업 실행
        var extractionTask = Task.Run(async () =>
        {
            var semaphore = new SemaphoreSlim(options.MaxConcurrency);
            var tasks = urlList.Select(async url =>
            {
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    var item = await ExtractOneForBatchAsync(url, GetDomain(url), options, rateLimiter, cancellationToken).ConfigureAwait(false);
                    await writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
            writer.Complete();
        }, cancellationToken);

        // 결과 스트리밍
        await foreach (var result in reader.ReadUntilCancelledAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return result;
        }

        await extractionTask.ConfigureAwait(false);
    }

    /// <summary>
    /// 출력 포맷을 적용합니다
    /// </summary>
    private async Task EvaluateQualityAsync(ExtractedContent extracted, string originalHtml, CancellationToken cancellationToken)
    {
        var qualityEvaluator = _serviceFactory.TryCreateContentQualityEvaluator();
        if (qualityEvaluator != null)
        {
            extracted.Quality = await qualityEvaluator.EvaluateAsync(extracted, originalHtml, cancellationToken).ConfigureAwait(false);
        }
    }

    private static void ThrowIfRedirectedToOtherHost(string requestedUrl, string? finalUrl, ExtractOptions options)
    {
        if (options.CrossHostRedirect != CrossHostRedirectPolicy.Report || string.IsNullOrEmpty(finalUrl))
            return;

        if (Uri.TryCreate(requestedUrl, UriKind.Absolute, out var requested)
            && Uri.TryCreate(finalUrl, UriKind.Absolute, out var final)
            && !string.Equals(requested.IdnHost, final.IdnHost, StringComparison.OrdinalIgnoreCase))
        {
            throw new WebExtractionException(
                requestedUrl,
                ExtractErrorCodes.RedirectedToOtherHost,
                $"The request was redirected to another host: {final.IdnHost}")
            {
                FinalUrl = finalUrl
            };
        }
    }

    /// <summary>
    /// A copy of the whole extracted page with this call's choices applied: the <see cref="ExtractOptions.Offset"/> /
    /// <see cref="ExtractOptions.MaxTextLength"/> window over <see cref="ExtractedContent.MainContent"/> (reported through
    /// <see cref="ExtractedContent.TotalLength"/>, <see cref="ExtractedContent.Truncated"/> and
    /// <see cref="ExtractedContent.NextOffset"/>), and the image and metadata switches. The input is not changed.
    /// </summary>
    private static ExtractedContent ShapeForCall(ExtractedContent whole, ExtractOptions options)
    {
        var shaped = whole.ShallowCopy();
        var text = whole.MainContent ?? string.Empty;
        var total = text.Length;

        var start = Math.Min(options.Offset, total);
        var end = options.MaxTextLength is { } max ? (int)Math.Min((long)start + max, total) : total;
        // Never end a window between the two halves of a surrogate pair: the next window starts on the pair instead,
        // unless the pair is all the window holds (a one-character window), which then carries the whole pair.
        if (end > start && end < total && char.IsHighSurrogate(text[end - 1]))
            end = end - 1 > start ? end - 1 : end + 1;

        shaped.MainContent = start == 0 && end == total ? text : text[start..end];
        shaped.TotalLength = total;
        shaped.Truncated = start > 0 || end < total;
        shaped.NextOffset = end < total ? end : null;

        if (!options.IncludeImages)
            shaped.ImageUrls = new List<string>();

        if (!options.IncludeMetadata)
            shaped.Metadata = null;

        return shaped;
    }

    private static ExtractedContent ApplyOutputFormat(ExtractedContent content, OutputFormat format, string originalHtml)
    {
        switch (format)
        {
            case OutputFormat.Markdown:
                // 이미 Markdown 형태인 경우 그대로 사용
                // HTML에서 Markdown으로 변환이 필요한 경우 여기서 처리
                // MainContent는 이미 텍스트 형태로 추출됨
                break;

            case OutputFormat.Html:
                // HTML 원본 유지
                content.MainContent = originalHtml;
                break;

            case OutputFormat.PlainText:
                // 이미 텍스트 형태로 추출됨
                // 추가 클리닝 (마크다운 마커 제거 등)
                if (!string.IsNullOrEmpty(content.MainContent))
                {
                    content.MainContent = CleanPlainText(content.MainContent);
                }
                break;
        }

        return content;
    }

    /// <summary>
    /// 텍스트를 플레인 텍스트로 정리합니다
    /// </summary>
    private static string CleanPlainText(string text)
    {
        // Markdown 마커 제거
        text = System.Text.RegularExpressions.Regex.Replace(text, @"#{1,6}\s*", "");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*\*([^*]+)\*\*", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\*([^*]+)\*", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
        text = System.Text.RegularExpressions.Regex.Replace(text, @"`([^`]+)`", "$1");

        return text.Trim();
    }

    /// <summary>
    /// URL에서 도메인을 추출합니다
    /// </summary>
    private static string GetDomain(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return uri.Host.ToLowerInvariant();
        }

        return url.ToLowerInvariant();
    }

    #endregion

    // ===================================================================
    // LoggerMessage Definitions
    // ===================================================================

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting web content processing with {UrlCount} URLs")]
    private static partial void LogStartingWebContentProcessing(ILogger logger, int UrlCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Web content processing completed. Processed {ChunkCount} chunks in {Duration}")]
    private static partial void LogWebContentProcessingCompleted(ILogger logger, int ChunkCount, TimeSpan Duration);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No URLs to crawl")]
    private static partial void LogNoUrlsToCrawl(ILogger logger);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Starting parallel crawl: {Url}")]
    private static partial void LogStartingParallelCrawl(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "CrawlResult to WebContent: {Url}, Content={ContentLength} chars")]
    private static partial void LogCrawlResultToWebContent(ILogger logger, string Url, int ContentLength);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to crawl URL: {Url}")]
    private static partial void LogFailedToCrawlUrl(ILogger logger, Exception ex, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Parallel crawling completed: {Count} pages from {UrlCount} URLs")]
    private static partial void LogParallelCrawlingCompleted(ILogger logger, int Count, int UrlCount);

    [LoggerMessage(Level = LogLevel.Error, Message = "Content extraction failed")]
    private static partial void LogContentExtractionFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracted {Count} documents, {TotalChars} chars")]
    private static partial void LogExtractedDocuments(ILogger logger, int Count, int TotalChars);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracting from WebContent: {Url}, Input={InputLength} chars")]
    private static partial void LogExtractingFromWebContent(ILogger logger, string Url, int InputLength);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extraction complete: {Url}, Output={OutputLength} chars, MainContent={MainLength} chars")]
    private static partial void LogExtractionComplete(ILogger logger, string Url, int OutputLength, int MainLength);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to extract content from {Url}")]
    private static partial void LogFailedToExtractContent(ILogger logger, Exception ex, string Url);

    [LoggerMessage(Level = LogLevel.Debug, Message = "AI enhancement skipped (service unavailable)")]
    private static partial void LogAiEnhancementSkipped(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "AI enhancement pipeline failed")]
    private static partial void LogAiEnhancementPipelineFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Information, Message = "Enhanced {Count} documents ({Keywords} keywords avg)")]
    private static partial void LogEnhancedDocuments(ILogger logger, int Count, int Keywords);

    [LoggerMessage(Level = LogLevel.Warning, Message = "AI enhancement failed for {Url}")]
    private static partial void LogAiEnhancementFailed(ILogger logger, Exception ex, string Url);

    [LoggerMessage(Level = LogLevel.Error, Message = "Chunking pipeline failed")]
    private static partial void LogChunkingPipelineFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Information, Message = "Chunked {Count} documents to {TotalChunks} chunks")]
    private static partial void LogChunkedDocuments(ILogger logger, int Count, int TotalChunks);

    [LoggerMessage(Level = LogLevel.Information, Message = "Chunking document {DocNum}: Text={TextLength} chars, MainContent={MainLength} chars")]
    private static partial void LogChunkingDocument(ILogger logger, int DocNum, int TextLength, int MainLength);

    [LoggerMessage(Level = LogLevel.Information, Message = "Chunked document {DocNum} to {ChunkCount} chunks")]
    private static partial void LogChunkedDocument(ILogger logger, int DocNum, int ChunkCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to chunk document {DocNum}")]
    private static partial void LogFailedToChunkDocument(ILogger logger, Exception ex, int DocNum);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing single URL: {Url}")]
    private static partial void LogProcessingSingleUrl(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Completed processing URL {Url}: {ChunkCount} chunks generated")]
    private static partial void LogCompletedProcessingUrl(ILogger logger, string Url, int ChunkCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing batch of {UrlCount} URLs")]
    private static partial void LogProcessingBatch(ILogger logger, int UrlCount);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to process URL in batch: {Url}")]
    private static partial void LogFailedToProcessUrlInBatch(ILogger logger, Exception ex, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Batch processing completed: {UrlCount} URLs processed")]
    private static partial void LogBatchProcessingCompleted(ILogger logger, int UrlCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing website: {Url} (Dynamic: {Dynamic})")]
    private static partial void LogProcessingWebsite(ILogger logger, string Url, bool Dynamic);

    [LoggerMessage(Level = LogLevel.Information, Message = "Using crawler: {Strategy}, UseDynamicRendering: {Dynamic}")]
    private static partial void LogUsingCrawler(ILogger logger, CrawlStrategy Strategy, bool Dynamic);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Empty content from {Url}")]
    private static partial void LogEmptyContentFromUrl(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No extractable content from {Url}")]
    private static partial void LogNoExtractableContentFromUrl(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Generated {ChunkCount} chunks from {Url}")]
    private static partial void LogGeneratedChunksFromUrl(ILogger logger, int ChunkCount, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Processing HTML content from {SourceUrl}, Length={Length} chars")]
    private static partial void LogProcessingHtmlContent(ILogger logger, string SourceUrl, int Length);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No extractable content from HTML for {SourceUrl}")]
    private static partial void LogNoExtractableContentFromHtml(ILogger logger, string SourceUrl);

    [LoggerMessage(Level = LogLevel.Information, Message = "Generated {ChunkCount} chunks from HTML for {SourceUrl}")]
    private static partial void LogGeneratedChunksFromHtml(ILogger logger, int ChunkCount, string SourceUrl);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Extracting content from {Url}")]
    private static partial void LogExtractingContent(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Cache hit for {Url}")]
    private static partial void LogCacheHit(ILogger logger, string Url);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Crawl attempt {Attempt} failed for {Url}")]
    private static partial void LogCrawlAttemptFailed(ILogger logger, Exception ex, int Attempt, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Extracted content from {Url}: {CharCount} chars in {ElapsedMs}ms")]
    private static partial void LogExtractedContentFromUrl(ILogger logger, string Url, int CharCount, long ElapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "Failed to extract content from {Url}")]
    private static partial void LogFailedToExtractContentFromUrl(ILogger logger, Exception ex, string Url);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting batch extraction for {UrlCount} URLs")]
    private static partial void LogStartingBatchExtraction(ILogger logger, int UrlCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Batch extraction completed: {Succeeded}/{Total} succeeded ({SuccessRate}) in {Duration}ms")]
    private static partial void LogBatchExtractionCompleted(ILogger logger, int Succeeded, int Total, double SuccessRate, long Duration);

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting streaming batch extraction for {UrlCount} URLs")]
    private static partial void LogStartingStreamingBatchExtraction(ILogger logger, int UrlCount);
}

