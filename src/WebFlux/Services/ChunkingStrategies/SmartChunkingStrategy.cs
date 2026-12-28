using System.Text.RegularExpressions;
using FluxCurator.Core.Core;
using FluxCurator.Core.Infrastructure.Languages;
using WebFlux.Core.Interfaces;
using WebFlux.Core.Models;
using CuratorStrategy = FluxCurator.Core.Domain.ChunkingStrategy;
using ChunkingOptions = WebFlux.Core.Options.ChunkingOptions;

namespace WebFlux.Services.ChunkingStrategies;

/// <summary>
/// 구조 인식 청킹 전략 - HTML/Markdown 헤딩 경계를 우선 보존한다.
///
/// <para>
/// Heading detection is what this strategy is for and stays here: it reads the headings the
/// extractor found on the page, which is web knowledge FluxCurator has no reason to hold. What does
/// NOT stay here is deciding whether a section is too large. That decision used to compare
/// <c>ChunkingOptions.MaxChunkSize</c> — documented as a token count — against
/// <c>string.Length</c>, so a caller declaring 512 got sections cut at 512 characters, and the size
/// of the error varied by language. Sizing is now delegated: this strategy answers "where are the
/// seams", FluxCurator answers "is this too big".
/// </para>
/// </summary>
public partial class SmartChunkingStrategy : BaseChunkingStrategy
{
    private static readonly string[] ParagraphSplitSeparators = ["\n\n", "\r\n\r\n"];

    private readonly IChunkerFactory _chunkerFactory;

    public override string Name => "Smart";
    public override string Description => "구조 인식 청킹 - HTML/Markdown 헤더 기반 맥락 보존";

    /// <param name="chunkerFactory">
    /// FluxCurator chunker factory, used to split any section that exceeds the declared size.
    /// Required rather than optional: without it this strategy would fall back to measuring
    /// characters, which is the defect it exists to not have.
    /// </param>
    /// <param name="eventPublisher">Optional event publisher.</param>
    public SmartChunkingStrategy(IChunkerFactory chunkerFactory, IEventPublisher? eventPublisher = null)
        : base(eventPublisher)
    {
        _chunkerFactory = chunkerFactory ?? throw new ArgumentNullException(nameof(chunkerFactory));
    }

    /// <inheritdoc />
    public override async Task<IReadOnlyList<WebContentChunk>> ChunkAsync(
        ExtractedContent content,
        ChunkingOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);

        var text = content.MainContent ?? content.Text ?? string.Empty;
        var sourceUrl = content.Url ?? content.OriginalUrl ?? string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<WebContentChunk>();
        }

        // Sections come from page structure where the page has any, and from paragraph breaks where
        // it does not. Either way they are candidate seams, not final chunks.
        var sections = content.Headings?.Count > 0
            ? SplitAtHeadings(text)
            : text.Split(ParagraphSplitSeparators, StringSplitOptions.RemoveEmptyEntries)
                  .Select(p => p.Trim())
                  .Where(p => !string.IsNullOrWhiteSpace(p))
                  .ToList();

        sections = JoinSmallSections(sections, options ?? new ChunkingOptions(), text);

        return await SizeSectionsAsync(sections, options, sourceUrl, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Splits the text at heading lines. Every heading opens a section; whether that section is
    /// then too large is not decided here.
    /// </summary>
    /// <remarks>
    /// This used to open a new section only once the accumulated text already exceeded the size,
    /// which conflated "there is a seam here" with "we have enough text" — headings inside a short
    /// document were ignored entirely and the strategy degenerated into paragraph splitting under
    /// a name that promised structure awareness.
    /// </remarks>
    private static List<string> SplitAtHeadings(string text)
    {
        var sections = new List<string>();
        var current = new System.Text.StringBuilder();

        // A line of a fenced code block is code: a "# comment", a short statement or the fence itself is no seam,
        // so a code block stays whole inside the section it belongs to.
        var lines = text.Split('\n');
        var fenced = MarkdownCodeFences.FencedLines(lines);

        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (!fenced[i] && IsHeading(line) && current.Length > 0)
            {
                var section = current.ToString().Trim();
                if (!string.IsNullOrWhiteSpace(section))
                {
                    sections.Add(section);
                }
                current.Clear();
            }

            current.Append(line).Append('\n');
        }

        var last = current.ToString().Trim();
        if (!string.IsNullOrWhiteSpace(last))
        {
            sections.Add(last);
        }

        return sections;
    }

    /// <summary>
    /// Joins a section smaller than <see cref="ChunkingOptions.MinChunkSize"/> with the one after it while the two fit in
    /// <see cref="ChunkingOptions.MaxChunkSize"/>, and what is left at the end with the one before it. A heading without text
    /// of its own always goes with the section after it.
    /// </summary>
    private static List<string> JoinSmallSections(List<string> sections, ChunkingOptions options, string text)
    {
        var profile = Profile(options, text);
        var result = new List<string>();
        var joined = new System.Text.StringBuilder();
        var tokens = 0;
        var headingOnly = false;

        void Flush()
        {
            if (joined.Length > 0)
                result.Add(joined.ToString());
            joined.Clear();
        }

        foreach (var section in sections)
        {
            var sectionTokens = profile.EstimateTokenCount(section);
            var fits = tokens + sectionTokens <= options.MaxChunkSize;

            // A page that is a list of headings is cut like any other text: only a heading or two is kept with a section it
            // makes too large.
            var join = joined.Length > 0 && (headingOnly && tokens < options.MaxChunkSize / 2 || tokens < options.MinChunkSize && fits);
            if (join)
            {
                joined.Append("\n\n");
                tokens += sectionTokens;
                headingOnly = headingOnly && IsHeadingOnly(section);
            }
            else
            {
                Flush();
                tokens = sectionTokens;
                headingOnly = IsHeadingOnly(section);
            }

            joined.Append(section);
        }

        Flush();
        if (result.Count > 1 && tokens < options.MinChunkSize && profile.EstimateTokenCount(result[^2]) + tokens <= options.MaxChunkSize)
        {
            result[^2] += "\n\n" + result[^1];
            result.RemoveAt(result.Count - 1);
        }

        return result;
    }

    private static ILanguageProfile Profile(ChunkingOptions? options, string text) => string.IsNullOrWhiteSpace(options?.Language)
        ? LanguageProfileRegistry.Instance.DetectProfile(text)
        : LanguageProfileRegistry.Instance.GetProfile(options.Language);

    private static bool IsHeadingOnly(string section) =>
        section.Split('\n').All(line => string.IsNullOrWhiteSpace(line) || IsHeading(line));

    /// <summary>
    /// Emits each section as a chunk, handing any section over the declared size to FluxCurator to
    /// be split further. Sections that already fit are passed through whole — which is the point of
    /// detecting seams in the first place.
    /// </summary>
    private async Task<IReadOnlyList<WebContentChunk>> SizeSectionsAsync(
        List<string> sections,
        ChunkingOptions? options,
        string sourceUrl,
        CancellationToken cancellationToken)
    {
        var curatorOptions = FluxCuratorChunkAdapter.ToCuratorOptions(options, CuratorStrategy.Paragraph);

        if (!_chunkerFactory.TryCreateChunker(CuratorStrategy.Paragraph, out var chunker) || chunker is null)
        {
            throw new InvalidOperationException(
                "The 'Smart' chunking strategy sizes its sections with FluxCurator's Paragraph chunker, " +
                "which is not available in this configuration. Strategies currently available: " +
                $"{string.Join(", ", _chunkerFactory.AvailableStrategies)}.");
        }

        var chunks = new List<WebContentChunk>();
        var sequenceNumber = 0;

        foreach (var section in sections)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // FluxCurator's own count of tokens. (Its estimate of the number of chunks divides paragraphs, so a section of
            // one paragraph was one chunk whatever its size.)
            if (Profile(options, section).EstimateTokenCount(section) <= curatorOptions.MaxChunkSize)
            {
                chunks.Add(CreateChunk(section, sequenceNumber++, sourceUrl));
                continue;
            }

            var split = await SplitAsync(chunker, section, curatorOptions, cancellationToken).ConfigureAwait(false);
            foreach (var piece in split)
            {
                chunks.Add(CreateChunk(piece, sequenceNumber++, sourceUrl));
            }
        }

        return chunks;
    }

    /// <summary>
    /// Splits a section. The chunker leaves the headings alone in a chunk when the paragraph after them is too large by itself:
    /// the text is then split to leave room for them, and they stand before its first piece.
    /// </summary>
    private static async Task<List<string>> SplitAsync(
        IChunker chunker, string section, FluxCurator.Core.Domain.ChunkOptions options, CancellationToken cancellationToken)
    {
        async Task<List<string>> Pieces(string text) =>
            [.. (await chunker.ChunkAsync(text, options, cancellationToken).ConfigureAwait(false)).Select(c => c.Content)];

        var pieces = await Pieces(section).ConfigureAwait(false);
        if (pieces.Count < 2 || !IsHeadingOnly(pieces[0]) || IsHeadingOnly(section))
            return pieces;

        var lines = section.Split('\n');
        var textLine = Array.FindIndex(lines, line => !string.IsNullOrWhiteSpace(line) && !IsHeading(line));
        var heading = string.Join('\n', lines[..textLine]).Trim();
        var room = options.MaxChunkSize - LanguageProfileRegistry.Instance.DetectProfile(heading).EstimateTokenCount(heading);
        if (room <= options.MaxChunkSize / 2)
            return pieces;

        var (target, max, min) = (options.TargetChunkSize, options.MaxChunkSize, options.MinChunkSize);
        (options.TargetChunkSize, options.MaxChunkSize, options.MinChunkSize) = (Math.Min(target, room), room, Math.Min(min, room - 1));
        try
        {
            pieces = await Pieces(string.Join('\n', lines[textLine..])).ConfigureAwait(false);
        }
        finally
        {
            (options.TargetChunkSize, options.MaxChunkSize, options.MinChunkSize) = (target, max, min);
        }

        pieces[0] = heading + "\n\n" + pieces[0];
        return pieces;
    }

    /// <summary>
    /// A Markdown heading or an HTML <c>h1</c> to <c>h6</c>. A short line is not one: a table row, a list item or a sentence
    /// without a full stop is short too, and the extractor writes the headings of a page as Markdown.
    /// </summary>
    private static bool IsHeading(string line) => HeadingLine().IsMatch(line);

    [GeneratedRegex(@"^\s{0,3}(#{1,6}(\s|$)|<h[1-6][\s>])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HeadingLine();
}
