using AwesomeAssertions;
using WebFlux.Services.ContentExtractors;
using Xunit;

namespace WebFlux.Tests.Services.ContentExtractors;

/// <summary>A Markdown table cell holds one line of text: lists and tables inside a cell are written as text, not as HTML.</summary>
public class TableCellContentTests
{
    [Theory]
    [InlineData("<ul class=\"Disc\"><li>10 mg</li><li><b>Stop</b> if it swells</li></ul>", "• 10 mg<br>• **Stop** if it swells")]
    [InlineData("Take:<ol start=\"3\"><li>one</li><li>two<ul><li>inner</li></ul>after</li></ol>", "Take:<br><br>3. one<br>4. two<br>• inner<br>after")]
    [InlineData("<ul><li><p>first</p><p>second</p></li><li><ul><li>only inner</li></ul></li></ul>", "• first<br>second<br>• only inner")]
    [InlineData("<ul><li><span><ul><li>wrapped</li></ul></span></li><li>see <a href=\"https://example.com/a\">this</a></li></ul>", "• • wrapped<br>• see [this](https://example.com/a)")]
    [InlineData("<table class=\"in\"><tr><th>Who</th><th>Dose</th></tr><tr><td><p>Adults</p></td><td>10 mg</td></tr></table>", "Who; Dose<br>Adults; 10 mg")]
    [InlineData("<ul><li>a|b</li></ul>", "• a\\|b")]
    [InlineData("<ul></ul>plain", "plain")]
    public async Task ListsAndTablesInACell_AreWrittenAsText(string cell, string expected)
    {
        var text = await ExtractAsync($"<table><tr><th>Who</th><th>Advice</th></tr><tr><td>Adults</td><td>{cell}</td></tr></table>");

        text.Should().Contain("| Who | Advice |\n| --- | --- |\n| Adults | " + expected + " |");
    }

    [Fact]
    public async Task AListInAHeaderCell_IsWrittenAsText()
    {
        var text = await ExtractAsync("<table><tr><th>Who</th><th><ul><li>x</li><li>y</li></ul></th></tr><tr><td>a</td><td>b</td></tr></table>");

        text.Should().Contain("| Who | • x<br>• y |");
    }

    [Theory]
    [InlineData("<table><tr><td>{0}</td></tr></table>")]
    [InlineData("<table><tr><td> </td><td>{0}</td></tr><tr><td></td><td>Note under it</td></tr></table>")]
    [InlineData("<table role=\"presentation\"><tr><td>Menu</td><td>{0}</td></tr></table>")]
    [InlineData("<table><tr><td><table><tr><td>{0}</td></tr></table></td></tr></table>")]
    public async Task ATableThatOnlyPositionsAnother_LeavesTheInnerOneAsATable(string outer)
    {
        var text = await ExtractAsync(outer.Replace("{0}", "<table class=\"in\"><tr><th class=\"L\">Who</th><th>Dose</th></tr><tr><td>Adults</td><td>10 mg</td></tr></table>", StringComparison.Ordinal));

        text.Should().Contain("| Who | Dose |\n| --- | --- |\n| Adults | 10 mg |");
        text.Should().NotContain("<t").And.NotContain("class=");
    }

    [Theory]
    [InlineData("<p>at least 70 × 10<span class=\"Sup\">9</span>/L of blood</p>", "70 × 10^9^/L")]
    [InlineData("<table><tr><th>A</th><th>B</th></tr><tr><td>a</td><td><ul><li>30 × 10<span class=\"x superscript\">9</span>/L</li></ul></td></tr></table>", "• 30 × 10^9^/L")]
    [InlineData("<p>see the <span class=\"support\">help</span> page</p>", "see the help page")]
    public async Task ASuperscriptWrittenAsAStyledSpan_IsNotReadAsPartOfTheNumber(string body, string expected) =>
        (await ExtractAsync(body)).Should().Contain(expected);

    [Fact]
    public async Task ListsOutsideATable_AreMarkdownLists()
    {
        var text = await ExtractAsync("<ul><li>one</li></ul><table><tr><td>a</td><td><ul><li>x</li></ul></td></tr></table>");

        text.Should().Contain("- one").And.Contain("| a | • x |");
    }

    private static async Task<string> ExtractAsync(string body)
    {
        var html = "<html><head><title>T</title></head><body><main><p>This paragraph is the ordinary text of the page and comes before the table, long enough to stay.</p>"
            + body + "</main></body></html>";
        var result = await new HtmlToMarkdownExtractor(null).ExtractFromHtmlAsync(html, "https://example.com/p", cancellationToken: TestContext.Current.CancellationToken);
        return result.RawMarkdown!; // before the main-text choice, which leaves out a table this short
    }
}
