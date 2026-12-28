using AwesomeAssertions;
using WebFlux.Core.Models;
using WebFlux.Services.ContentExtractors;
using Xunit;

namespace WebFlux.Tests.Services.ContentExtractors;

/// <summary>
/// <c>MainContent</c> is the page's main text, not everything that is no menu. The second half are the pages without one main
/// text and the traps: a longer text beside the article must not be taken for it.
/// </summary>
public class MainTextSelectionTests
{
    private static string Prose(string about, int sentences = 8) => "<p>" + string.Concat(Enumerable.Range(1, sentences)
        .Select(i => $"Sentence {i} about {about} says one more thing that a reader would want to know. ")) + "</p>";

    private static async Task<ExtractedContent> Extract(string body) => await new HtmlToMarkdownExtractor(null)
        .ExtractFromHtmlAsync("<html><body>" + body + "</body></html>", "https://example.com/a", cancellationToken: TestContext.Current.CancellationToken);

    private const string Notice = "<div class=\"bar\"><p>Our shop is closed on Monday, and orders placed today leave on Tuesday.</p></div>";
    private const string Teasers = "<div class=\"box\"><h3>More to read</h3><p>A bridge in the north was closed after the storm of last night.</p></div>";

    [Theory]
    [InlineData("<article>", "</article>")]
    [InlineData("<div class=\"entry-content\">", "</div>")]
    [InlineData("<div class=\"c12\">", "</div>")]
    public async Task WhatStandsBeforeAndAfterTheMainText_IsLeftOut(string open, string close)
    {
        var page = await Extract(Notice + "<div>" + open + "<h1>The harbour</h1>" + Prose("the harbour") + close + "</div>" + Teasers);

        page.MainContent.Should().Contain("# The harbour").And.Contain("Sentence 8 about the harbour")
            .And.NotContain("closed on Monday").And.NotContain("A bridge in the north");
        page.RawMarkdown.Should().Contain("closed on Monday").And.Contain("A bridge in the north");
    }

    [Fact]
    public async Task ATitleOutsideTheBox_IsKept()
    {
        var page = await Extract("<div><h1>The harbour</h1><span>12 May</span></div>" + Notice + "<div>" + Prose("the harbour") + "</div>" + Teasers);

        page.MainContent.Should().StartWith("# The harbour").And.Contain("Sentence 1 about the harbour").And.NotContain("closed on Monday");
    }

    [Theory]
    [InlineData("<div class=\"comments-list\">")]
    [InlineData("<div class=\"cli-privacy-overview\">")]
    [InlineData("<div id=\"related\">")]
    public async Task ALongerTextBesideTheArticle_IsNotTakenForIt(string open)
    {
        var page = await Extract("<div><h1>The harbour</h1><div class=\"c12\">" + Prose("the harbour", 4) + "</div></div><div>" + open + Prose("something else", 40) + "</div></div>");

        page.MainContent.Should().Contain("Sentence 1 about the harbour");
    }

    [Fact]
    public async Task AnArticleInTwoBoxes_IsTakenFromItsTitleOn()
    {
        var page = await Extract(Notice + "<div><h1>The harbour</h1><div>" + Prose("its history") + "</div><div>" + Prose("its future", 30) + "</div></div>" + Teasers);

        page.MainContent.Should().Contain("Sentence 1 about its history").And.Contain("Sentence 30 about its future").And.NotContain("closed on Monday");
    }

    [Fact]
    public async Task AThreadOfAnswers_IsKeptWhole()
    {
        var page = await Extract("<div><h2>How deep is it?</h2><div>" + Prose("the question", 6) + "</div></div><div>" + Prose("the first answer", 4) + "</div><div>" + Prose("the second answer", 12) + "</div>");

        page.MainContent.Should().Contain("Sentence 1 about the question").And.Contain("Sentence 1 about the first answer").And.Contain("Sentence 1 about the second answer");
    }

    [Fact]
    public async Task ATableThatIsMostOfThePage_IsNotLeftOutForTheTextBesideIt()
    {
        var rows = string.Concat(Enumerable.Range(1, 80).Select(i => $"<tr><td>Pump {i}</td><td>{i} bar</td><td>steel, 24 V</td></tr>"));
        var page = await Extract("<div>" + Prose("the pumps", 6) + "</div><div><table>" + rows + "</table></div>");

        page.MainContent.Should().Contain("Pump 80").And.Contain("Sentence 1 about the pumps");
    }

    [Fact]
    public async Task AShortPage_IsKeptWhole()
    {
        var page = await Extract("<article><h1>Opening hours</h1><p>We are open every day from nine to five, also in winter.</p></article><p>Call us before you come: 02-123-4567.</p>");

        page.MainContent.Should().Contain("nine to five").And.Contain("02-123-4567");
    }
}
