using AngleSharp.Dom;

namespace WebFlux.Services.ContentExtractors;

/// <summary>
/// Picks the one box that holds a page's main text, so that what stands before and after it (other articles, site notices,
/// share buttons) is left out. A page without such a box (an index, a product list, a thread of answers) is left whole.
/// </summary>
/// <remarks>
/// The weight of a box is its prose: blocks of text of some length, outside links, not counting comments and notices. The numbers
/// were chosen on half of a public evaluation set and judged on the other half; none of them is sensitive.
/// </remarks>
internal static class MainTextSelector
{
    /// <summary>A block with less text than this (a label, a byline, a menu entry) is not prose.</summary>
    private const int MinBlockLength = 50;

    /// <summary>A page with less prose than this has nothing to choose from.</summary>
    private const int MinPageProse = 400;

    /// <summary>The element the page marks is taken when it holds this share of the page's prose.</summary>
    private const double MarkedShare = 0.5;

    /// <summary>Where nothing is marked, a box needs this share.</summary>
    private const double UnmarkedShare = 0.6;

    /// <summary>A box inside the marked element is taken instead when it still holds this share of it.</summary>
    private const double InnerShare = 0.9;

    /// <summary>A box with less of all text outside links than this stands beside something that is no prose: a table, a list of facts.</summary>
    private const double MinTextShare = 0.4;

    /// <summary>This much prose between the title and the box means the article starts before the box.</summary>
    private const int ProseBeforeBox = 400;

    private static readonly HashSet<string> Blocks = new(StringComparer.Ordinal)
    {
        "body", "main", "article", "section", "div", "p", "pre", "blockquote", "li", "ul", "ol", "dl", "dd", "dt", "td", "th", "tr", "tbody",
        "table", "figure", "figcaption", "details", "aside", "header", "footer", "form", "fieldset", "address", "center",
        "h1", "h2", "h3", "h4", "h5", "h6"
    };

    private static readonly HashSet<string> Containers = new(StringComparer.Ordinal)
    {
        "main", "article", "section", "div", "td", "center", "form", "fieldset", "details", "aside", "header", "footer"
    };

    /// <summary>The first word of a class or id that names what readers added or the site offers beside the article.</summary>
    private static readonly HashSet<string> BesideWords = new(StringComparer.Ordinal)
    {
        "comment", "comments", "commentlist", "disqus", "related", "recommended", "recommendations", "newsletter", "popular", "trending"
    };

    /// <summary>A word anywhere in a class or id that names a notice about the site itself.</summary>
    private static readonly HashSet<string> NoticeWords = new(StringComparer.Ordinal) { "cookie", "cookies", "consent", "gdpr", "privacy" };

    /// <summary>The HTML of the main text with the page's title before it, or null when the page is to be left whole.</summary>
    public static string? Select(IDocument document)
    {
        if (document.Body is not { } body)
            return null;

        var article = ArticleElement.Find(document);
        var blocks = ProseBlocks(body, article);
        var prose = Sums(blocks);
        var pageProse = prose.GetValueOrDefault(body);
        if (pageProse < MinPageProse)
            return null;

        var box = article != null && prose.GetValueOrDefault(article) >= MarkedShare * pageProse
            ? Innermost(article, InnerShare * prose[article], prose)
            : Innermost(body, UnmarkedShare * pageProse, prose);
        // A short marked article beside a longer text: which of the two is meant is not known, so nothing is left out.
        if (box == body || (article != null && !box.Holds(article) && !article.Contains(box)))
            return null;

        var title = box.QuerySelector("h1") != null ? null : document.QuerySelectorAll("h1").LastOrDefault(h => IsBefore(h, box));
        if (title != null)
        {
            var between = blocks.Where(b => IsBefore(title, b.Key) && IsBefore(b.Key, box) && !b.Key.Contains(box)).Sum(b => b.Value);
            if (between >= ProseBeforeBox)
            {
                while (!box.Contains(title))
                    box = box.ParentElement!;
                if (box == body)
                    return null;
                title = null;
            }
        }

        if (ArticleElement.ProseLength(box) < MinTextShare * ArticleElement.ProseLength(body))
            return null;

        return title?.OuterHtml + box.OuterHtml;
    }

    private static IElement Innermost(IElement start, double least, Dictionary<IElement, int> prose)
    {
        var box = start;
        while (box.Children.Where(c => Containers.Contains(c.LocalName)).MaxBy(c => prose.GetValueOrDefault(c)) is { } child
               && prose.GetValueOrDefault(child) >= least)
        {
            box = child;
        }

        return box;
    }

    /// <summary>The blocks of prose and the length of the text each holds itself.</summary>
    private static Dictionary<IElement, int> ProseBlocks(IElement body, IElement? article)
    {
        var beside = body.QuerySelectorAll("[class],[id]").Where(e => IsBesideTheArticle(e) && !e.Holds(article)).ToHashSet();
        var lengths = new Dictionary<IElement, int>();
        foreach (var text in body.Descendants<IText>())
        {
            var length = text.Data.AsSpan().Trim().Length;
            if (length == 0)
                continue;

            var block = text.ParentElement;
            while (block != null && block.LocalName != "a" && !Blocks.Contains(block.LocalName))
                block = block.ParentElement;

            if (block != null && block.LocalName != "a")
                lengths[block] = lengths.GetValueOrDefault(block) + length;
        }

        return lengths.Where(b => b.Value >= MinBlockLength && !IsInAny(b.Key, beside)).ToDictionary();
    }

    private static Dictionary<IElement, int> Sums(Dictionary<IElement, int> blocks)
    {
        var sums = new Dictionary<IElement, int>();
        foreach (var (block, length) in blocks)
        {
            for (var element = block; element != null; element = element.ParentElement)
                sums[element] = sums.GetValueOrDefault(element) + length;
        }

        return sums;
    }

    private static bool IsInAny(IElement block, HashSet<IElement> boxes)
    {
        for (var element = block; element != null; element = element.ParentElement)
        {
            if (boxes.Contains(element))
                return true;
        }

        return false;
    }

    private static bool IsBesideTheArticle(IElement element) =>
        element.LocalName is not ("body" or "main" or "article")
        && element.ClassList.Append(element.Id ?? string.Empty).Any(name =>
        {
            var words = name.ToLowerInvariant().Split('-', '_');
            // WordPress gives the article itself "comments-open"
            return (BesideWords.Contains(words[0]) && !(words.Length > 1 && words[1] is "open" or "closed")) || words.Any(NoticeWords.Contains);
        });

    private static bool IsBefore(IElement first, IElement second) =>
        (first.CompareDocumentPosition(second) & DocumentPositions.Following) != 0;
}
