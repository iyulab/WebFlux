using AngleSharp.Dom;

namespace WebFlux.Services.ContentExtractors;

/// <summary>
/// The element a page itself marks as its article: <c>article</c>, schema.org <c>articleBody</c>, or the class the common
/// blog systems give a post. A box that holds it is never boilerplate, whatever its class says (<c>class="container penci_sidebar"</c>,
/// Blogger's <c>class="widget Blog"</c>) and however many links stand around a short post.
/// </summary>
internal static class ArticleElement
{
    private const string Markers =
        "article, [itemprop~='articleBody'], .hentry, .entry-content, .post-content, .post-body, .article-body, .article-content";

    private const string CommentAreas = ".comments, #comments, .comment-section, .comment-list, #disqus_thread";

    /// <summary>Shorter than this, a marked element is as likely a card in a list as the article of the page.</summary>
    private const int MinTextLength = 200;

    /// <summary>The marked element with the most text outside links, or null when the page marks none that is long enough.</summary>
    public static IElement? Find(IDocument document)
    {
        IElement? best = null;
        var bestLength = MinTextLength - 1;
        foreach (var element in document.QuerySelectorAll(Markers))
        {
            // A comment is often an article element of its own.
            if (element.Closest(CommentAreas) != null)
                continue;

            var length = ProseLength(element);
            if (length > bestLength)
            {
                best = element;
                bestLength = length;
            }
        }

        return best;
    }

    /// <summary>The length of an element's text outside links.</summary>
    public static int ProseLength(IElement element) =>
        element.TextContent.Trim().Length - element.QuerySelectorAll("a").Sum(a => a.TextContent.Trim().Length);

    /// <summary>Whether <paramref name="element"/> is the article or a box around it.</summary>
    public static bool Holds(this IElement element, IElement? article) => article != null && element.Contains(article);
}
