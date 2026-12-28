using System.Text;
using ITextCompletionService = Flux.Abstractions.ITextCompletionService;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;
using WebFlux.Core.Options;

namespace WebFlux.Services.AiEnhancement;

/// <summary>
/// 기본 AI 증강 서비스 구현
/// ITextCompletionService를 활용하여 콘텐츠 요약, 재작성, 메타데이터 추출 수행
/// </summary>
public partial class BasicAiEnhancementService : IAiEnhancementService
{
    private readonly ITextCompletionService _llm;
    private readonly ILogger<BasicAiEnhancementService> _logger;

    /// <summary>
    /// The most characters of a content sent to the model in one request. A summary and the metadata are made from the first
    /// this many; a longer rewrite is done part by part.
    /// </summary>
    public const int MaxInputCharacters = 6000;

    public BasicAiEnhancementService(
        ITextCompletionService llm,
        ILogger<BasicAiEnhancementService> logger)
    {
        _llm = llm ?? throw new ArgumentNullException(nameof(llm));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    /// <summary>
    /// 콘텐츠 요약
    /// </summary>
    public async Task<string> SummarizeAsync(
        string content,
        SummaryOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new SummaryOptions();

        LogGeneratingSummary(_logger, content.Length, options.Style);

        var prompt = BuildSummaryPrompt(content, options);

        var completionOptions = new TextCompletionOptions
        {
            MaxTokens = options.MaxLength * 2, // 안전 마진
            Temperature = 0.3f, // 일관성을 위해 낮은 temperature
            SystemPrompt = "You are an expert at creating concise, informative summaries."
        };

        var summary = await _llm.CompleteAsync(prompt, completionOptions, cancellationToken);

        LogSummaryGenerated(_logger, summary.Length);

        return summary.Trim();
    }

    /// <summary>
    /// 콘텐츠 재작성
    /// </summary>
    public async Task<string> RewriteAsync(
        string content,
        RewriteOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new RewriteOptions();

        LogRewritingContent(_logger, content.Length, options.TargetAudience);

        // The rewrite stands in for the content, so all of it is rewritten: a long one part by part.
        var whole = new StringBuilder();
        foreach (var (part, separator) in SplitForRewrite(content, MaxInputCharacters))
            whole.Append(separator).Append((await RewritePartAsync(part, options, cancellationToken)).Trim());

        var rewritten = whole.ToString();

        LogContentRewritten(_logger, rewritten.Length);

        return rewritten;
    }

    private Task<string> RewritePartAsync(string part, RewriteOptions options, CancellationToken cancellationToken)
    {
        var completionOptions = new TextCompletionOptions
        {
            MaxTokens = Math.Max(part.Length * 2, 4000), // 충분한 토큰
            Temperature = 0.5f, // 창의성과 일관성의 균형
            SystemPrompt = "You improve text clarity and readability while preserving meaning and factual accuracy.",
            // A rewrite replaces the content: a cut-off one must not be returned in its place.
            ThrowOnTruncation = true,
        };

        return _llm.CompleteAsync(BuildRewritePrompt(part, options), completionOptions, cancellationToken);
    }

    /// <summary>
    /// Cuts <paramref name="content"/> into parts of at most <paramref name="maxLength"/> characters, each with the whitespace
    /// that stood before it: between paragraphs, else between lines, never inside a code block that fits in a part. Only a line
    /// longer than a part is cut inside, at the end of a sentence or between words.
    /// </summary>
    internal static IReadOnlyList<(string Text, string Separator)> SplitForRewrite(string content, int maxLength)
    {
        if (content.Length <= maxLength)
            return [(content, string.Empty)];

        var lines = content.Split('\n');
        var blocks = MarkdownCodeFences.BlockNumbers(lines);
        var parts = new List<(string Text, string Separator)>();
        var start = 0;          // where the part being filled starts in the content
        var paragraphEnd = 0;   // the last paragraph and line boundaries outside code after the start
        var lineEnd = 0;
        var position = 0;
        var partEnd = 0;        // where the text of the last part ends

        void CutAt(int end)
        {
            var (from, to) = (start, end);
            while (from < to && content[from] is ('\r' or '\n'))
                from++;
            while (to > from && char.IsWhiteSpace(content[to - 1]))
                to--;
            if (to > from)
            {
                var before = content[partEnd..from];
                parts.Add((content[from..to], parts.Count > 0 && string.IsNullOrWhiteSpace(before) ? before : string.Empty));
                partEnd = to;
            }

            start = end;
        }

        for (var i = 0; i < lines.Length; i++)
        {
            var next = Math.Min(position + lines[i].Length + 1, content.Length);
            while (next - start > maxLength)
            {
                if (paragraphEnd > start)
                    CutAt(paragraphEnd);
                else if (lineEnd > start)
                    CutAt(lineEnd);
                else if (position > start)
                    CutAt(position);
                else
                    CutAt(start + CutInLine(content.AsSpan(start, maxLength)));
            }

            position = next;
            if (blocks[i] == 0 || i + 1 >= lines.Length || blocks[i + 1] != blocks[i])
            {
                lineEnd = position;
                if (blocks[i] == 0 && string.IsNullOrWhiteSpace(lines[i]))
                    paragraphEnd = position;
            }
        }

        CutAt(content.Length);
        return parts;
    }

    // In the second half of the span: after the last sentence, else after the last space, else at its end.
    private static int CutInLine(ReadOnlySpan<char> span)
    {
        var word = 0;
        for (var i = span.Length - 1; i > span.Length / 2; i--)
        {
            if (span[i - 1] is '。' or '！' or '？' || (char.IsWhiteSpace(span[i]) && span[i - 1] is ('.' or '!' or '?')))
                return i;
            if (word == 0 && char.IsWhiteSpace(span[i]))
                word = i;
        }

        return word > 0 ? word : char.IsHighSurrogate(span[^1]) ? span.Length - 1 : span.Length;
    }

    /// <summary>
    /// 메타데이터 추출
    /// </summary>
    public async Task<EnrichedMetadata> ExtractMetadataAsync(
        string content,
        MetadataExtractionOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new MetadataExtractionOptions();

        LogExtractingMetadata(_logger, content.Length);

        var prompt = BuildMetadataPrompt(content, options);

        var completionOptions = new TextCompletionOptions
        {
            MaxTokens = 1500,
            Temperature = 0.2f, // 일관성 중요
            SystemPrompt = "You extract structured metadata from content. Output valid JSON only."
        };

        var response = await _llm.CompleteAsync(prompt, completionOptions, cancellationToken);

        var metadata = ParseMetadataResponse(response, options);

        LogMetadataExtracted(_logger, metadata.Keywords.Count, metadata.Topics.Count);

        return metadata;
    }

    /// <summary>
    /// 통합 증강 (병렬 처리 지원)
    /// </summary>
    public async Task<EnhancedContent> EnhanceAsync(
        string content,
        EnhancementOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new EnhancementOptions();

        var startTime = DateTimeOffset.UtcNow;

        LogEnhancingContent(_logger, content.Length, options.EnableSummary, options.EnableRewrite, options.EnableMetadata);

        // EnhancementOptions.TimeoutMs bounds the whole enhancement (all enabled passes together); <= 0 means no bound.
        // Until 0.14.0 the member was declared and the raw token was forwarded, so the default 60 s was never enforced.
        using var timeout = options.TimeoutMs > 0
            ? CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)
            : null;
        timeout?.CancelAfter(options.TimeoutMs);
        cancellationToken = timeout?.Token ?? cancellationToken;

        string? summary = null;
        string? rewritten = null;
        EnrichedMetadata? metadata = null;

        if (options.EnableParallelProcessing)
        {
            // 병렬 처리
            var tasks = new List<Task>();

            if (options.EnableSummary)
                tasks.Add(Task.Run(async () => summary = await SummarizeAsync(content, options.SummaryOptions, cancellationToken), cancellationToken));

            if (options.EnableRewrite)
                tasks.Add(Task.Run(async () => rewritten = await RewriteOrKeepAsync(content, options.RewriteOptions, cancellationToken), cancellationToken));

            if (options.EnableMetadata)
                tasks.Add(Task.Run(async () => metadata = await ExtractMetadataAsync(content, options.MetadataOptions, cancellationToken), cancellationToken));

            await Task.WhenAll(tasks);
        }
        else
        {
            // 순차 처리
            if (options.EnableSummary)
                summary = await SummarizeAsync(content, options.SummaryOptions, cancellationToken);

            if (options.EnableRewrite)
                rewritten = await RewriteOrKeepAsync(content, options.RewriteOptions, cancellationToken);

            if (options.EnableMetadata)
                metadata = await ExtractMetadataAsync(content, options.MetadataOptions, cancellationToken);
        }

        var processingTime = (long)(DateTimeOffset.UtcNow - startTime).TotalMilliseconds;

        LogEnhancementCompleted(_logger, processingTime);

        return new EnhancedContent
        {
            OriginalContent = content,
            Summary = summary,
            RewrittenContent = rewritten,
            AnalyzedCharacters = Math.Min(content.Length, MaxInputCharacters),
            Metadata = metadata ?? new EnrichedMetadata(),
            ProcessedAt = DateTimeOffset.UtcNow,
            ProcessingTimeMs = processingTime
        };
    }

    /// <summary>
    /// <see cref="RewriteAsync"/> for <see cref="EnhanceAsync"/>: a rewrite cut off at the output token limit leaves
    /// <c>RewrittenContent</c> empty — the original content stays authoritative — instead of failing the whole enhancement.
    /// </summary>
    private async Task<string?> RewriteOrKeepAsync(string content, RewriteOptions? options, CancellationToken cancellationToken)
    {
        try
        {
            return await RewriteAsync(content, options, cancellationToken);
        }
        catch (Flux.Abstractions.TextCompletionTruncatedException ex)
        {
            LogRewriteTruncated(_logger, ex.MaxTokens);
            return null;
        }
    }

    /// <summary>
    /// 배치 증강
    /// </summary>
    public async Task<IReadOnlyList<EnhancedContent>> EnhanceBatchAsync(
        IEnumerable<string> contents,
        EnhancementOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<EnhancedContent>();

        foreach (var content in contents)
        {
            var enhanced = await EnhanceAsync(content, options, cancellationToken);
            results.Add(enhanced);
        }

        return results;
    }

    /// <summary>
    /// 서비스 가용성 확인
    /// </summary>
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var testContent = "This is a test content for checking AI service availability. It needs to be reasonably long to avoid token limit issues.";
            var summary = await SummarizeAsync(testContent, new SummaryOptions { MaxLength = 200 }, cancellationToken);
            return !string.IsNullOrWhiteSpace(summary);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogAvailabilityCheckFailed(_logger, ex);
            return false;
        }
    }

    #region Prompt Builders

    private static string BuildSummaryPrompt(string content, SummaryOptions options)
    {
        var styleInstructions = options.Style.ToLowerInvariant() switch
        {
            "concise" => "Create a very concise summary in 2-3 sentences.",
            "detailed" => "Create a comprehensive summary covering all key points.",
            "bullet" => "Create a bullet-point summary with key takeaways.",
            _ => "Summarize the content."
        };

        var lengthInstruction = $"Keep the summary under {options.MaxLength} characters.";

        // TargetLanguage and FocusOnKeyPoints were declared on SummaryOptions and read by nothing before 0.14.0.
        var instructions = new List<string> { styleInstructions, lengthInstruction };
        if (options.FocusOnKeyPoints)
            instructions.Add("Keep only the key points; leave out digressions, examples and repetition.");
        if (!string.IsNullOrWhiteSpace(options.TargetLanguage))
            instructions.Add($"Write the summary in the language '{options.TargetLanguage.Trim()}'.");

        return $@"{string.Join(" ", instructions)}

Content:
{TruncateContent(content, MaxInputCharacters)}

Summary:";
    }

    private static string BuildRewritePrompt(string content, RewriteOptions options)
    {
        var audienceInstruction = options.TargetAudience.ToLowerInvariant() switch
        {
            "beginner" => "Rewrite for absolute beginners with no prior knowledge.",
            "technical" => "Rewrite for technical professionals with domain expertise.",
            "expert" => "Rewrite for expert practitioners.",
            _ => "Rewrite for a general audience."
        };

        var instructions = new List<string> { audienceInstruction };

        if (options.SimplifyLanguage)
            instructions.Add("Use simple, clear language.");

        if (options.PreserveStructure)
            instructions.Add("Preserve the original structure and organization.");

        if (options.ExplainTechnicalTerms)
            instructions.Add("Explain technical terms in parentheses.");

        // AddExamples was declared and read by nothing before 0.14.0.
        if (options.AddExamples)
            instructions.Add("Add a short, concrete example wherever it helps the reader understand a point.");

        var toneInstruction = $"Use a {options.Tone} tone.";
        instructions.Add(toneInstruction);

        return $@"{string.Join(" ", instructions)}

Original Content:
{content}

Rewritten Content:";
    }

    private static string BuildMetadataPrompt(string content, MetadataExtractionOptions options)
    {
        var fields = new List<string>();

        if (options.ExtractKeywords)
            fields.Add($"\"keywords\": [list of up to {options.MaxKeywords} relevant keywords]");

        if (options.ExtractTopics)
            fields.Add($"\"topics\": [list of up to {options.MaxTopics} main topics]");

        if (options.IdentifyTargetAudience)
            fields.Add("\"targetAudience\": \"description of target audience\"");

        if (options.EstimateReadingTime)
            fields.Add("\"estimatedReadingTimeMinutes\": number");

        if (options.ClassifyContentType)
            fields.Add("\"contentType\": \"type (article/tutorial/reference/news/blog)\"");

        if (options.AssessDifficulty)
            fields.Add("\"difficultyLevel\": \"level (beginner/intermediate/advanced)\"");

        if (options.AnalyzeSentiment)
            fields.Add("\"sentiment\": \"sentiment (positive/negative/neutral)\"");

        fields.Add("\"title\": \"descriptive title\"");
        fields.Add("\"description\": \"brief description\"");
        fields.Add("\"mainTopic\": \"primary topic\"");
        fields.Add("\"language\": \"language code (ko/en/ja)\"");

        return $@"Extract metadata from the following content and output as JSON:

{{
  {string.Join(",\n  ", fields)}
}}

Content:
{TruncateContent(content, MaxInputCharacters)}

Metadata JSON:";
    }

    #endregion

    #region Helpers

    private static string TruncateContent(string content, int maxLength)
    {
        if (content.Length <= maxLength)
            return content;

        return string.Concat(content.AsSpan(0, maxLength), "\n\n[Content truncated...]");
    }

    private EnrichedMetadata ParseMetadataResponse(string response, MetadataExtractionOptions options)
    {
        try
        {
            // JSON 추출 (코드 블록 제거)
            var jsonMatch = Regex.Match(response, @"\{[\s\S]*\}", RegexOptions.Multiline);
            var json = jsonMatch.Success ? jsonMatch.Value : response;

            var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var metadata = new EnrichedMetadata
            {
                Title = GetJsonString(root, "title"),
                Description = GetJsonString(root, "description"),
                Keywords = GetJsonStringArray(root, "keywords"),
                Language = GetJsonString(root, "language") ?? "en",
                Source = MetadataSource.AI,
                ExtractedAt = DateTimeOffset.UtcNow,
                OverallConfidence = 0.8f // 기본 신뢰도
            };

            // AI 전용 필드 설정
            var topics = GetJsonStringArray(root, "topics");
            if (topics.Count > 0)
            {
                metadata.SchemaSpecificData["topics"] = topics;
                metadata.FieldSources["topics"] = MetadataSource.AI;
            }

            var mainTopic = GetJsonString(root, "mainTopic");
            if (!string.IsNullOrEmpty(mainTopic))
            {
                metadata.SchemaSpecificData["mainTopic"] = mainTopic;
                metadata.FieldSources["mainTopic"] = MetadataSource.AI;
            }

            var sentiment = GetJsonString(root, "sentiment");
            if (!string.IsNullOrEmpty(sentiment))
            {
                metadata.SchemaSpecificData["sentiment"] = sentiment;
                metadata.FieldSources["sentiment"] = MetadataSource.AI;
            }

            var targetAudience = GetJsonString(root, "targetAudience");
            if (!string.IsNullOrEmpty(targetAudience))
            {
                metadata.SchemaSpecificData["targetAudience"] = targetAudience;
                metadata.FieldSources["targetAudience"] = MetadataSource.AI;
            }

            var contentType = GetJsonString(root, "contentType");
            if (!string.IsNullOrEmpty(contentType))
            {
                metadata.SchemaSpecificData["contentType"] = contentType;
                metadata.FieldSources["contentType"] = MetadataSource.AI;
            }

            var difficultyLevel = GetJsonString(root, "difficultyLevel");
            if (!string.IsNullOrEmpty(difficultyLevel))
            {
                metadata.SchemaSpecificData["difficultyLevel"] = difficultyLevel;
                metadata.FieldSources["difficultyLevel"] = MetadataSource.AI;
            }

            // 필드별 신뢰도 설정
            metadata.FieldConfidence["title"] = 0.9f;
            metadata.FieldConfidence["description"] = 0.85f;
            metadata.FieldConfidence["keywords"] = 0.8f;
            metadata.FieldConfidence["language"] = 0.95f;

            // 필드 소스 설정
            metadata.FieldSources["title"] = MetadataSource.AI;
            metadata.FieldSources["description"] = MetadataSource.AI;
            metadata.FieldSources["keywords"] = MetadataSource.AI;
            metadata.FieldSources["language"] = MetadataSource.AI;

            return metadata;
        }
        catch (Exception ex)
        {
            LogMetadataParseFailed(_logger, ex);
            return new EnrichedMetadata
            {
                Source = MetadataSource.AI,
                ExtractedAt = DateTimeOffset.UtcNow,
                OverallConfidence = 0.0f
            };
        }
    }

    private static string? GetJsonString(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString()
            : null;
    }

    private static int? GetJsonInt(JsonElement element, string propertyName)
    {
        return element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.Number
            ? prop.GetInt32()
            : null;
    }

    private static IReadOnlyList<string> GetJsonStringArray(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var prop) || prop.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        var list = new List<string>();
        foreach (var item in prop.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
                list.Add(item.GetString() ?? string.Empty);
        }

        return list;
    }

    #endregion

    // ===================================================================
    // LoggerMessage Definitions
    // ===================================================================

    [LoggerMessage(Level = LogLevel.Information, Message = "    AI: Generating summary ({Length} chars, style: {Style})...")]
    private static partial void LogGeneratingSummary(ILogger logger, int Length, string Style);

    [LoggerMessage(Level = LogLevel.Information, Message = "    AI: Summary generated ({Length} chars)")]
    private static partial void LogSummaryGenerated(ILogger logger, int Length);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Rewriting content ({Length} chars) for audience: {Audience}")]
    private static partial void LogRewritingContent(ILogger logger, int Length, string Audience);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Content rewritten: {Length} chars")]
    private static partial void LogContentRewritten(ILogger logger, int Length);

    [LoggerMessage(Level = LogLevel.Information, Message = "    AI: Extracting metadata ({Length} chars)...")]
    private static partial void LogExtractingMetadata(ILogger logger, int Length);

    [LoggerMessage(Level = LogLevel.Information, Message = "    AI: Metadata extracted ({KeywordCount} keywords, {TopicCount} topics)")]
    private static partial void LogMetadataExtracted(ILogger logger, int KeywordCount, int TopicCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Enhancing content ({Length} chars) - Summary: {EnableSummary}, Rewrite: {EnableRewrite}, Metadata: {EnableMetadata}")]
    private static partial void LogEnhancingContent(ILogger logger, int Length, bool EnableSummary, bool EnableRewrite, bool EnableMetadata);

    [LoggerMessage(Level = LogLevel.Information, Message = "Content enhancement completed in {Duration}ms")]
    private static partial void LogEnhancementCompleted(ILogger logger, long Duration);

    [LoggerMessage(Level = LogLevel.Debug, Message = "AI service availability check failed (this is expected during initialization)")]
    private static partial void LogAvailabilityCheckFailed(ILogger logger, Exception ex);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rewrite stopped at the output token limit ({MaxTokens} tokens); keeping the original content")]
    private static partial void LogRewriteTruncated(ILogger logger, int? MaxTokens);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to parse metadata JSON, returning empty metadata")]
    private static partial void LogMetadataParseFailed(ILogger logger, Exception ex);
}
