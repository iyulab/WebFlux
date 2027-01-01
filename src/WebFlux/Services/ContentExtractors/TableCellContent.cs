using System.Globalization;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace WebFlux.Services.ContentExtractors;

/// <summary>
/// Rewrites what a Markdown table cell cannot hold - lists and tables - before the conversion, which would otherwise write
/// their HTML, attributes included, into the cell. A list becomes lines with a marker, a table inside a cell becomes one line
/// per row, and a table that only positions other tables is taken apart so that the inner ones become Markdown tables.
/// </summary>
internal static class TableCellContent
{
    private static readonly HashSet<string> LineElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "div", "section", "article", "header", "footer", "main", "aside", "nav", "figure", "figcaption", "blockquote",
        "h1", "h2", "h3", "h4", "h5", "h6", "dl", "dt", "dd", "li", "address", "center", "details", "summary", "fieldset", "form",
    };

    /// <summary><paramref name="html"/> with the cells of its tables in a form Markdown can hold; unchanged when none needs it.</summary>
    public static string Flatten(string html)
    {
        if (!html.Contains("<table", StringComparison.OrdinalIgnoreCase))
            return html;

        var document = new HtmlParser().ParseDocument(html);
        var changed = false;

        // Outer tables first: what an outer one held is then looked at on its own.
        foreach (var table in document.QuerySelectorAll("table").OfType<IHtmlTableElement>().ToList())
            changed |= TakeApart(document, table);

        foreach (var block in document.QuerySelectorAll("td ul, td ol, td table, th ul, th ol, th table").ToList())
        {
            // Only the outermost one in a cell: it writes the ones inside it.
            if (block.ParentElement?.Closest("ul, ol, table, td, th") is not IHtmlTableCellElement)
                continue;

            var lines = document.CreateElement("div");
            AppendLines(document, lines, LinesOf(document, block));
            block.Replace(lines);
            changed = true;
        }

        return changed ? document.Head?.InnerHtml + document.Body?.InnerHtml : html;
    }

    /// <summary>
    /// Replaces a table that holds other tables and relates nothing itself - one filled cell to each row, or marked as
    /// presentation - with what its cells hold.
    /// </summary>
    private static bool TakeApart(IDocument document, IHtmlTableElement table)
    {
        if (table.Parent is null || table.QuerySelector("table") is null)
            return false;

        var cells = table.Rows.Select(row => row.Cells.Where(HasContent).ToList()).ToList();
        var presentation = table.GetAttribute("role") is "presentation" or "none";
        if (!presentation && cells.Any(row => row.Count > 1))
            return false;

        var parts = new List<INode>();
        if (table.Caption is { } caption && HasContent(caption))
            parts.Add(Part(caption));
        parts.AddRange(cells.SelectMany(row => row).Select(Part));
        table.Replace([.. parts]);
        return true;

        INode Part(IElement source)
        {
            var part = document.CreateElement("div");
            while (source.FirstChild is { } child)
                part.AppendChild(child);
            return part;
        }
    }

    private static bool HasContent(IElement element) =>
        !string.IsNullOrWhiteSpace(element.TextContent) || element.QuerySelector("img") is not null;

    /// <summary>The lines a list or table, or the content of a list item or cell, is written as.</summary>
    private static List<List<INode>> LinesOf(IDocument document, INode source)
    {
        switch (source)
        {
            case IHtmlTableElement table:
                return TableLines(document, table);

            case IElement { LocalName: "ul" or "ol" } list:
                return ListLines(document, list);
        }

        var lines = new List<List<INode>>();
        var line = new List<INode>();
        foreach (var child in source.ChildNodes.ToList())
        {
            if (child is IElement element && (LineElements.Contains(element.LocalName) || element.LocalName is "pre" or "br"
                                              || element is IHtmlTableElement || element.QuerySelector("ul, ol, table") is not null
                                              || element.LocalName is "ul" or "ol"))
            {
                EndLine();
                if (element.LocalName == "pre")
                    lines.Add([element]);
                else if (element.LocalName != "br")
                    lines.AddRange(LinesOf(document, element));
            }
            else if (child is IElement or IText)
            {
                line.Add(child);
            }
        }

        EndLine();
        return lines;

        void EndLine()
        {
            if (line.Any(node => node is IElement || !string.IsNullOrWhiteSpace(node.TextContent)))
                lines.Add(Trimmed(line));
            line = [];
        }
    }

    private static List<List<INode>> ListLines(IDocument document, IElement list)
    {
        var lines = new List<List<INode>>();
        var number = list is IHtmlOrderedListElement ordered ? ordered.Start : 0;
        foreach (var child in list.ChildNodes.ToList())
        {
            if (child is IElement { LocalName: "li" } item)
            {
                var written = LinesOf(document, item);
                var marker = list.LocalName == "ol" ? string.Create(CultureInfo.InvariantCulture, $"{number++}. ") : "• ";
                // An item that only holds another list has nothing of its own to mark.
                if (written.Count > 0 && !(item.FirstElementChild is { LocalName: "ul" or "ol" } first && StartsWith(item, first)))
                    written[0].Insert(0, document.CreateTextNode(marker));
                lines.AddRange(written);
            }
            else if (child is IElement element)
            {
                lines.AddRange(LinesOf(document, element));
            }
            else if (child is IText text && !string.IsNullOrWhiteSpace(text.Data))
            {
                lines.Add(Trimmed([text]));
            }
        }

        return lines;
    }

    private static bool StartsWith(IElement item, IElement first) =>
        item.ChildNodes.TakeWhile(node => node != first).All(node => string.IsNullOrWhiteSpace(node.TextContent));

    private static List<List<INode>> TableLines(IDocument document, IHtmlTableElement table)
    {
        var lines = new List<List<INode>>();
        if (table.Caption is { } caption)
            lines.AddRange(LinesOf(document, caption));

        foreach (var row in table.Rows)
        {
            var line = new List<INode>();
            foreach (var cell in row.Cells)
            {
                var written = LinesOf(document, cell);
                for (var i = 0; i < written.Count; i++)
                {
                    if (line.Count > 0)
                        line.Add(document.CreateTextNode(i == 0 ? "; " : " "));
                    line.AddRange(written[i]);
                }
            }

            if (line.Count > 0)
                lines.Add(line);
        }

        return lines;
    }

    private static List<INode> Trimmed(List<INode> line)
    {
        line = line.SkipWhile(IsBlank).Reverse().SkipWhile(IsBlank).Reverse().ToList();
        if (line[0] is IText first)
            first.Data = first.Data.TrimStart();
        if (line[^1] is IText last)
            last.Data = last.Data.TrimEnd();
        return line;

        static bool IsBlank(INode node) => node is IText && string.IsNullOrWhiteSpace(node.TextContent);
    }

    private static void AppendLines(IDocument document, IElement target, List<List<INode>> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
                target.AppendChild(document.CreateElement("br"));
            foreach (var node in lines[i])
                target.AppendChild(node);
        }
    }
}
