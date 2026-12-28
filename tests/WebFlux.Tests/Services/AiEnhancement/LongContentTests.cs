using System.Collections.Concurrent;
using AwesomeAssertions;
using Flux.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using WebFlux.Core.Options;
using WebFlux.Services.AiEnhancement;
using Xunit;

namespace WebFlux.Tests.Services.AiEnhancement;

/// <summary>What happens to a content longer than one request to the model holds.</summary>
public sealed class LongContentTests
{
    private const int Limit = BasicAiEnhancementService.MaxInputCharacters;

    [Fact]
    public async Task Rewrite_SendsEveryParagraph_AndJoinsTheParts()
    {
        var content = string.Join("\n\n", Enumerable.Range(1, 300).Select(i => $"Clause {i}. The parties keep a record of delivery {i}."));
        var prompts = new ConcurrentQueue<string>();
        var llm = Substitute.For<ITextCompletionService>();
        llm.CompleteAsync(Arg.Do<string>(prompts.Enqueue), Arg.Any<Flux.Abstractions.TextCompletionOptions?>(), Arg.Any<CancellationToken>())
            .Returns(_ => Task.FromResult($"part {prompts.Count}"));
        var service = new BasicAiEnhancementService(llm, NullLogger<BasicAiEnhancementService>.Instance);

        var result = await service.EnhanceAsync(
            content,
            new EnhancementOptions { EnableSummary = false, EnableRewrite = true, EnableMetadata = false },
            TestContext.Current.CancellationToken);

        prompts.Should().HaveCountGreaterThan(1);
        for (var i = 1; i <= 300; i++)
            prompts.Count(p => p.Contains($"Clause {i}. ", StringComparison.Ordinal)).Should().Be(1, $"clause {i} is rewritten once");
        result.RewrittenContent.Should().Be(string.Join("\n\n", Enumerable.Range(1, prompts.Count).Select(i => $"part {i}")));
        result.AnalyzedCharacters.Should().Be(Limit).And.BeLessThan(content.Length);
    }

    [Fact]
    public void Split_KeepsACodeBlockWhole_AndEveryCharacter()
    {
        var code = "```csharp\n" + string.Join("\n\n", Enumerable.Repeat("var x = Compute();", 20)) + "\n```";
        var content = string.Join("\n\n", Enumerable.Range(1, 6).SelectMany(i => new[] { new string((char)('a' + i), 150), code })) + "\n\n" + new string('z', 1300);

        var parts = BasicAiEnhancementService.SplitForRewrite(content, 600);

        parts.Should().AllSatisfy(p => p.Text.Length.Should().BeLessThanOrEqualTo(600));
        parts.Where(p => p.Text.Contains("```", StringComparison.Ordinal)).Should().AllSatisfy(p => (p.Text.Split("```").Length - 1).Should().Be(2));
        string.Concat(parts.Select(p => p.Separator + p.Text)).Should().Be(content);
    }

    [Theory]
    [InlineData("This sentence says one thing. ", ".")]
    [InlineData("word ", "word")]
    [InlineData("이 문장은 한 가지를 말한다. ", ".")]
    public void Split_CutsALongLine_AfterASentenceOrAWord(string repeated, string ending)
    {
        var content = string.Concat(Enumerable.Repeat(repeated, 200)).Trim();

        var parts = BasicAiEnhancementService.SplitForRewrite(content, 500);

        parts.Should().HaveCountGreaterThan(1).And.AllSatisfy(p => p.Text.Should().EndWith(ending));
        string.Concat(parts.Select(p => p.Separator + p.Text)).Should().Be(content);
    }

    [Fact]
    public void Split_CutsBetweenTwoCodeBlocks_WithNothingBetweenThem()
    {
        var code = "```\n" + string.Join("\n", Enumerable.Repeat("compute();", 30)) + "\n```";

        var parts = BasicAiEnhancementService.SplitForRewrite(code + "\n" + code, 400);

        parts.Should().Equal((code, ""), (code, "\n"));
    }
}
