using WebFlux.Core.Models;
using WebFlux.Core.Options;
using WebFlux.Services.ChunkingStrategies;
using Xunit;
using AwesomeAssertions;

namespace WebFlux.Tests.Services.ChunkingStrategies;

/// <summary>
/// SmartChunkingStrategy 단위 테스트
/// 구조 인식 청킹 검증 (HTML/Markdown 헤더 기반)
/// </summary>
public class SmartChunkingStrategyTests
{
    private readonly SmartChunkingStrategy _strategy;

    public SmartChunkingStrategyTests()
    {
        _strategy = new SmartChunkingStrategy(new FluxCurator.Infrastructure.Chunking.ChunkerFactory());
    }

    #region Basic Properties Tests

    [Fact]
    public void Name_ShouldBeSmart()
    {
        // Act
        var name = _strategy.Name;

        // Assert
        name.Should().Be("Smart");
    }

    [Fact]
    public void Description_ShouldContainStructure()
    {
        // Act
        var description = _strategy.Description;

        // Assert
        description.Should().NotBeNullOrEmpty();
        description.Should().Contain("구조");
    }

    #endregion

    #region Empty Content Tests

    [Fact]
    public async Task ChunkAsync_WithEmptyContent_ShouldReturnEmptyList()
    {
        // Arrange
        var content = new ExtractedContent
        {
            Text = string.Empty,
            Url = "https://example.com"
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().BeEmpty();
    }

    [Fact]
    public async Task ChunkAsync_WithNullText_ShouldReturnEmptyList()
    {
        // Arrange
        var content = new ExtractedContent
        {
            Text = null!,
            MainContent = null!,
            Url = "https://example.com"
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().BeEmpty();
    }

    #endregion

    #region Heading-Based Chunking Tests

    [Fact]
    public async Task ChunkAsync_WithMarkdownHeadings_ShouldUseHeadingStructure()
    {
        // Arrange
        var text = @"# Main Title
Some introductory text here.

## Section 1
Content for section 1 that is quite long and detailed.

## Section 2
Content for section 2 with more information.

### Subsection 2.1
Detailed content for subsection.";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Main Title", "## Section 1", "## Section 2", "### Subsection 2.1" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
        chunks.Should().AllSatisfy(chunk =>
        {
            chunk.Content.Should().NotBeNullOrEmpty();
            chunk.StrategyInfo.StrategyName.Should().Be("Smart");
        });
    }

    [Fact]
    public async Task ChunkAsync_WithHtmlHeadings_ShouldUseHeadingStructure()
    {
        // Arrange
        var text = @"<h1>Main Title</h1>
Introduction paragraph

<h2>Section One</h2>
Content for section one

<h2>Section Two</h2>
Content for section two";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "<h1>Main Title</h1>", "<h2>Section One</h2>", "<h2>Section Two</h2>" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ChunkAsync_WithLargeHeadingSections_ShouldSplitWhenExceedingSize()
    {
        // Arrange
        var largeSection = string.Join(" ", Enumerable.Repeat("word", 500)); // ~2500 chars
        var text = $"# Heading 1\n{largeSection}\n## Heading 2\n{largeSection}";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading 1", "## Heading 2" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().HaveCountGreaterThan(1);
    }

    #endregion

    #region Fallback to Paragraph Tests

    [Fact]
    public async Task ChunkAsync_WithoutHeadings_ShouldFallbackToParagraphs()
    {
        // Arrange
        var text = "Paragraph 1\n\nParagraph 2\n\nParagraph 3";
        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = null!
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
        chunks[0].Content.Should().Contain("Paragraph 1");
    }

    [Fact]
    public async Task ChunkAsync_WithEmptyHeadingsList_ShouldFallbackToParagraphs()
    {
        // Arrange
        var text = "Paragraph 1\n\nParagraph 2\n\nParagraph 3";
        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string>()
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
        chunks[0].Content.Should().Contain("Paragraph 1");
    }

    [Fact]
    public async Task ChunkAsync_FallbackMode_ShouldSplitByParagraphBoundaries()
    {
        // Arrange
        var paragraph1 = string.Join(" ", Enumerable.Repeat("word", 300)); // ~1500 chars
        var paragraph2 = string.Join(" ", Enumerable.Repeat("word", 300)); // ~1500 chars
        var text = paragraph1 + "\n\n" + paragraph2;
        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = null!
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().HaveCountGreaterThan(1);
    }

    #endregion

    #region Custom Options Tests

    [Fact]
    public async Task ChunkAsync_WithCustomChunkSize_ShouldUseSpecifiedSize()
    {
        // Arrange
        // Create multiple sections to trigger splitting
        var section1 = string.Join(" ", Enumerable.Repeat("word", 150));
        var section2 = string.Join(" ", Enumerable.Repeat("word", 150));
        var text = $"# Heading 1\n{section1}\n## Heading 2\n{section2}";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading 1", "## Heading 2" }
        };
        var options = new ChunkingOptions { MaxChunkSize = 500 };

        // Act
        var chunks = await _strategy.ChunkAsync(content, options, TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ChunkAsync_WithDefaultSize_SizesSectionsInTokens()
    {
        // Arrange
        // The name of this test used to say "ShouldUse1500Chars". The default is a TOKEN budget;
        // it was only ever a character count because the implementation compared it to string.Length.
        var section1 = string.Join(" ", Enumerable.Repeat("word", 400)); // ~2000 chars
        var section2 = string.Join(" ", Enumerable.Repeat("word", 400)); // ~2000 chars
        var text = $"# Heading 1\n{section1}\n## Heading 2\n{section2}";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading 1", "## Heading 2" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().HaveCountGreaterThan(1);
    }

    #endregion

    #region Heading Detection Tests

    [Fact]
    public async Task ChunkAsync_ShouldRecognizeMarkdownHeadings()
    {
        // Arrange
        var text = @"# H1 Heading
## H2 Heading
### H3 Heading
#### H4 Heading";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# H1", "## H2", "### H3", "#### H4" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ChunkAsync_ShouldRecognizeHtmlHeadings()
    {
        // Arrange
        var text = @"<h1>Title</h1>
<h2>Section</h2>
<h3>Subsection</h3>";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "<h1>Title</h1>", "<h2>Section</h2>", "<h3>Subsection</h3>" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
    }

    [Theory]
    [InlineData(ChunkOptionsDefault)]
    [InlineData(1)]
    public async Task TableRowsAndListItems_AreNotHeadings(int minChunkSize)
    {
        var rows = string.Join("\n", Enumerable.Range(1, 12).Select(i => $"| P-{i:00} | {i * 10} bar |"));
        var items = string.Join("\n", Enumerable.Range(1, 8).Select(i => $"- 점검 항목 {i} 온도와 소음 확인"));
        var table = $"| 모델 | 압력 |\n| --- | --- |\n{rows}";
        var content = new ExtractedContent
        {
            MainContent = $"# 펌프 점검\n\n펌프는 매달 점검한다\n\n{items}\n\n## 압력표\n\n{table}\n\n<hr>\n\n표의 값은 상온 기준이다",
            Url = "https://example.com",
            Headings = ["펌프 점검", "압력표"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MinChunkSize = minChunkSize }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCount(2, "the page has two sections");
        chunks[0].Content.Should().Contain(items);
        chunks[1].Content.Should().StartWith("## 압력표").And.Contain(table);
    }

    private const int ChunkOptionsDefault = 50;

    [Fact]
    public async Task AHeadingBeforeAParagraphTooLargeByItself_StandsInItsFirstPiece()
    {
        var paragraph = string.Join(" ", Enumerable.Range(1, 60).Select(i => $"Sentence {i} explains one part of the plan in detail."));
        var content = new ExtractedContent
        {
            MainContent = "# Title\n## Section\n\n" + paragraph,
            Url = "https://example.com",
            Headings = ["Title", "Section"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MaxChunkSize = 200, ChunkOverlap = 0 }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCountGreaterThan(2);
        chunks[0].Content.Should().StartWith("# Title").And.Contain("## Section").And.Contain("Sentence 1 ");
        chunks.Count(c => c.Content.Contains("# Title", StringComparison.Ordinal)).Should().Be(1);
    }

    [Fact]
    public async Task AHeadingTooLargeByItself_IsSplit()
    {
        var content = new ExtractedContent
        {
            MainContent = "# " + string.Join(" ", Enumerable.Repeat("This heading says one thing.", 100)),
            Url = "https://example.com",
            Headings = ["This heading"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MaxChunkSize = 200, ChunkOverlap = 0 }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCountGreaterThan(1);
    }

    [Fact]
    public async Task APageOfHeadingsOnly_IsCutAtTheMaximum()
    {
        var content = new ExtractedContent
        {
            MainContent = string.Join("\n", Enumerable.Range(1, 2000).Select(i => $"### Item number {i}")),
            Url = "https://example.com",
            Headings = ["Item number 1"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MaxChunkSize = 200 }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCountGreaterThan(20).And.HaveCountLessThan(400);
        chunks.Should().AllSatisfy(c => c.Content.Length.Should().BeLessThan(2000));
    }

    [Fact]
    public async Task ASmallSection_IsJoinedWithItsNeighbour_WithinTheMaximum()
    {
        var body = string.Join(" ", Enumerable.Repeat("word", 90));
        var content = new ExtractedContent
        {
            MainContent = $"# Title\n## Short\nTwo words.\n## Long\n{body}\n## Longer\n{body}\n## End\nThe end.",
            Url = "https://example.com",
            Headings = ["Title", "Short", "Long", "Longer", "End"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MinChunkSize = 50, MaxChunkSize = 160 }, TestContext.Current.CancellationToken);

        chunks.Select(c => c.Content.Split('\n').Count(l => l.StartsWith('#'))).Should().Equal(3, 2);
        chunks[0].Content.Should().StartWith("# Title").And.Contain("Two words.").And.Contain("## Long");
        chunks[1].Content.Should().StartWith("## Longer").And.EndWith("The end.");
    }

    [Fact]
    public async Task AHeadingWithoutText_GoesWithTheSectionAfterIt_EvenWhenThatIsSplit()
    {
        var content = new ExtractedContent
        {
            MainContent = "# Title\n## Section\n" + string.Join("\n\n", Enumerable.Range(1, 30).Select(i => $"Paragraph {i} explains one part of the plan in detail.")),
            Url = "https://example.com",
            Headings = ["Title", "Section"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MinChunkSize = 1, MaxChunkSize = 120, ChunkOverlap = 0 }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCountGreaterThan(1);
        chunks[0].Content.Should().StartWith("# Title").And.Contain("## Section").And.Contain("Paragraph 1 ");
    }

    #endregion

    #region Sequence and Metadata Tests

    [Fact]
    public async Task ChunkAsync_ShouldPreserveSequenceNumbers()
    {
        // Arrange
        var sections = Enumerable.Range(1, 5)
            .Select(i => $"# Section {i}\n" + string.Join(" ", Enumerable.Repeat("content", 300)));
        var text = string.Join("\n\n", sections);

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = Enumerable.Range(1, 5).Select(i => $"# Section {i}").ToList()
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        for (int i = 0; i < chunks.Count; i++)
        {
            chunks[i].SequenceNumber.Should().Be(i);
        }
    }

    [Fact]
    public async Task ChunkAsync_ShouldSetChunkMetadata()
    {
        // Arrange
        var text = "# Heading\nSome content";
        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().AllSatisfy(chunk =>
        {
            chunk.Id.Should().NotBeNullOrEmpty();
            chunk.StrategyInfo.Should().NotBeNull();
            chunk.StrategyInfo.StrategyName.Should().Be("Smart");
            chunk.SourceUrl.Should().Be("https://example.com");
            chunk.CreatedAt.Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5));
        });
    }

    [Fact]
    public async Task ChunkAsync_ShouldGenerateUniqueIds()
    {
        // Arrange
        var sections = Enumerable.Range(1, 5)
            .Select(i => $"# Section {i}\nContent for section {i}");
        var text = string.Join("\n\n", sections);

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = Enumerable.Range(1, 5).Select(i => $"# Section {i}").ToList()
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var ids = chunks.Select(c => c.Id).ToList();
        ids.Should().OnlyHaveUniqueItems();
    }

    #endregion

    #region Content Priority Tests

    [Fact]
    public async Task ChunkAsync_ShouldPreferMainContentOverText()
    {
        // Arrange
        var mainContent = "# Main Heading\nMain content";
        var text = "# Text Heading\nText content";
        var content = new ExtractedContent
        {
            MainContent = mainContent,
            Text = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Main Heading" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks[0].Content.Should().Contain("Main");
        chunks[0].Content.Should().NotContain("Text Heading");
    }

    #endregion

    #region CancellationToken Tests

    [Fact]
    public async Task ChunkAsync_WithCancellationToken_ShouldComplete()
    {
        // Arrange
        var text = "# Heading\nContent";
        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading" }
        };
        using var cts = new CancellationTokenSource();

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: cts.Token);

        // Assert
        chunks.Should().NotBeNull();
    }

    #endregion

    #region Edge Cases Tests

    [Fact]
    public async Task ChunkAsync_WithMixedHeadingTypes_ShouldHandleAll()
    {
        // Arrange
        var text = @"# Markdown H1
Content 1

<h2>HTML H2</h2>
Content 2

Short Title
Content 3";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Markdown H1", "<h2>HTML H2</h2>", "Short Title" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
        chunks.Should().AllSatisfy(chunk => chunk.Content.Should().NotBeNullOrEmpty());
    }

    [Fact]
    public async Task ChunkAsync_WithOnlyHeadings_ShouldCreateChunks()
    {
        // Arrange
        var text = @"# Heading 1
## Heading 2
### Heading 3";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Heading 1", "## Heading 2", "### Heading 3" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().NotBeEmpty();
    }

    [Fact]
    public async Task ChunkAsync_WithLongHeadingSection_ShouldSplitAtMaxSize()
    {
        // Arrange
        // Create multiple large sections to ensure splitting
        var veryLongSection1 = string.Join(" ", Enumerable.Repeat("word", 500)); // ~2500 chars
        var veryLongSection2 = string.Join(" ", Enumerable.Repeat("word", 500)); // ~2500 chars
        var text = $"# Section 1\n{veryLongSection1}\n## Section 2\n{veryLongSection2}";

        var content = new ExtractedContent
        {
            MainContent = text,
            Url = "https://example.com",
            Headings = new List<string> { "# Section 1", "## Section 2" }
        };

        // Act
        var chunks = await _strategy.ChunkAsync(content, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        chunks.Should().HaveCountGreaterThan(1);
    }

    #endregion

    #region Structure-vs-size regression lines (2026-08-06)

    [Fact]
    public async Task ShortDocumentWithHeadings_StillSplitsAtEveryHeading()
    {
        // A heading is a seam whether or not enough text has accumulated. Section splitting used to
        // open a new section only once the running text already exceeded the size, so headings in a
        // document under that size were ignored entirely and this strategy silently behaved like
        // paragraph splitting -- under a name that promises structure awareness.
        var content = new ExtractedContent
        {
            MainContent = "# First\nAlpha content.\n# Second\nBeta content.\n# Third\nGamma content.",
            Url = "https://example.com",
            Headings = ["First", "Second", "Third"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MinChunkSize = 1 }, TestContext.Current.CancellationToken);

        chunks.Should().HaveCount(3, "each heading opens a section regardless of how short it is");
        chunks[0].Content.Should().Contain("Alpha");
        chunks[1].Content.Should().Contain("Beta");
        chunks[2].Content.Should().Contain("Gamma");
    }

    [Fact]
    public async Task SectionUnderTheDeclaredTokenBudget_IsNotSplitByCharacterCount()
    {
        // MaxChunkSize is a token count. This section is ~500 English words -- roughly 500 tokens,
        // comfortably under the 512 default, but ~2,700 characters. Measured in characters against
        // the same 512 it would have come out as five or six chunks.
        var body = string.Join(" ", Enumerable.Repeat("word", 500));
        var content = new ExtractedContent
        {
            MainContent = "# Only section\n" + body,
            Url = "https://example.com",
            Headings = ["Only section"]
        };

        var chunks = await _strategy.ChunkAsync(content, new ChunkingOptions { MaxChunkSize = 512 }, TestContext.Current.CancellationToken);

        chunks.Should().ContainSingle("512 is a token budget, not a character budget");
    }

    #endregion
}
