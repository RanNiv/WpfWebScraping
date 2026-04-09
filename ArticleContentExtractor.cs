using AngleSharp.Html.Parser;
using System.Net;
using System.Text.RegularExpressions;

namespace WpfWebScraping;

public sealed class ArticleContentExtractor
{
    private const string KeyPointsListSelector = "ul.blog_entry__key-points-item-list";
    private static readonly HtmlParser HtmlParser = new();

    public async Task<ArticleContentResult> ExtractFromHtmlAsync(string html, string? contentRootSelector = null, CancellationToken cancellationToken = default)
    {
        var document = await HtmlParser.ParseDocumentAsync(html, cancellationToken);

        var root = GetContentRoot(document, contentRootSelector);
        var title = GetDocumentTitle(document);
        var sourceUrl = GetDocumentSourceUrl(document);
        var blocks = ExtractBlocks(root, title);

        return new ArticleContentResult(title, blocks, DateTimeOffset.UtcNow, sourceUrl);
    }

    public Task<ArticleContentResult> ExtractFromPlainTextAsync(string text, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedLines = SplitLines(text)
            .Select(NormalizePlainTextLine)
            .ToList();

        var titleResult = ExtractPlainTextTitle(normalizedLines);
        var bodyLines = normalizedLines.Skip(titleResult.BodyStartIndex).ToList();
        var paragraphs = ExtractPlainTextParagraphs(bodyLines);

        var blocks = paragraphs.Count == 0
            ? Array.Empty<ArticleContentBlock>()
            : new[]
            {
                new ArticleContentBlock(string.Empty, paragraphs)
            };

        return Task.FromResult(new ArticleContentResult(titleResult.Title, blocks, DateTimeOffset.UtcNow));
    }

    private static string GetDocumentTitle(AngleSharp.Dom.IDocument document)
    {
        var ogTitle = document.QuerySelector("meta[property='og:title']")?.GetAttribute("content");
        if (!string.IsNullOrWhiteSpace(ogTitle))
        {
            return CleanupText(ogTitle);
        }

        var h1 = document.QuerySelector("h1")?.TextContent;
        if (!string.IsNullOrWhiteSpace(h1))
        {
            return CleanupText(h1);
        }

        if (!string.IsNullOrWhiteSpace(document.Title))
        {
            return CleanupText(document.Title);
        }

        return "Pasted HTML";
    }

    private static string? GetDocumentSourceUrl(AngleSharp.Dom.IDocument document)
    {
        var ogUrl = document.QuerySelector("meta[property='og:url']")?.GetAttribute("content");
        if (Uri.TryCreate(ogUrl, UriKind.Absolute, out var ogUri))
        {
            return ogUri.ToString();
        }

        var canonicalUrl = document.QuerySelector("link[rel='canonical']")?.GetAttribute("href");
        if (Uri.TryCreate(canonicalUrl, UriKind.Absolute, out var canonicalUri))
        {
            return canonicalUri.ToString();
        }

        if (!string.IsNullOrWhiteSpace(document.Url) &&
            Uri.TryCreate(document.Url, UriKind.Absolute, out var documentUri) &&
            !string.Equals(documentUri.Scheme, "about", StringComparison.OrdinalIgnoreCase))
        {
            return documentUri.ToString();
        }

        return null;
    }

    private static IReadOnlyList<ArticleContentBlock> ExtractBlocks(AngleSharp.Dom.IElement root, string fallbackHeading)
    {
        var blocks = new List<ArticleContentBlock>();
        var currentHeading = string.Empty;
        var currentParagraphs = new List<string>();
        var hasStartedContent = false;
        var lastHeadingTagName = string.Empty;
        var lastHeadingText = string.Empty;

        foreach (var element in EnumerateContentElements(root))
        {
            var tagName = element.TagName;
            if (IsHeading(tagName))
            {
                var headingText = ExtractBlockText(element);
                if (string.IsNullOrWhiteSpace(headingText))
                {
                    continue;
                }

                if (!hasStartedContent && string.Equals(headingText, fallbackHeading, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (IsRepeatedHeading(tagName, headingText, lastHeadingTagName, lastHeadingText))
                {
                    continue;
                }

                FlushCurrentBlock(blocks, ref currentHeading, currentParagraphs);
                currentHeading = headingText;
                lastHeadingTagName = tagName;
                lastHeadingText = headingText;
                hasStartedContent = true;
                continue;
            }

            if (IsKeyPointsList(element))
            {
                var listItems = ExtractListItems(element);
                if (listItems.Count == 0)
                {
                    continue;
                }

                FlushCurrentBlock(blocks, ref currentHeading, currentParagraphs);
                blocks.Add(new ArticleContentBlock(currentHeading, Array.Empty<string>(), listItems));
                hasStartedContent = true;
                continue;
            }

            var blockText = ExtractBlockText(element);
            if (string.IsNullOrWhiteSpace(blockText))
            {
                continue;
            }

            hasStartedContent = true;
            currentParagraphs.Add(blockText);
        }

        FlushCurrentBlock(blocks, ref currentHeading, currentParagraphs);

        return blocks;
    }

    private static AngleSharp.Dom.IElement GetContentRoot(AngleSharp.Dom.IDocument document, string? contentRootSelector)
    {
        if (!string.IsNullOrWhiteSpace(contentRootSelector))
        {
            var selectedRoot = document.QuerySelector(contentRootSelector);
            if (selectedRoot is not null)
            {
                return selectedRoot;
            }
        }

        return document.QuerySelector("#pcl-full-content")
            ?? document.QuerySelector("article")
            ?? document.QuerySelector(".story_details")
            ?? document.QuerySelector("main")
            ?? document.Body
            ?? document.DocumentElement;
    }

    private static void FlushCurrentBlock(List<ArticleContentBlock> blocks, ref string currentHeading, List<string> currentParagraphs)
    {
        if (currentParagraphs.Count == 0)
        {
            return;
        }

        blocks.Add(new ArticleContentBlock(currentHeading, currentParagraphs.ToList()));
        currentParagraphs.Clear();
    }

    private static bool IsHeading(string tagName)
    {
        return tagName is "H1" or "H2" or "H3" or "H4" or "H5" or "H6";
    }

    private static bool IsRepeatedHeading(string tagName, string headingText, string lastHeadingTagName, string lastHeadingText)
    {
        return !string.IsNullOrWhiteSpace(lastHeadingTagName)
            && string.Equals(tagName, lastHeadingTagName, StringComparison.OrdinalIgnoreCase)
            && string.Equals(headingText, lastHeadingText, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsKeyPointsList(AngleSharp.Dom.IElement element)
    {
        return string.Equals(element.TagName, "UL", StringComparison.OrdinalIgnoreCase)
            && HasClass(element, "blog_entry__key-points-item-list");
    }

    private static bool HasClass(AngleSharp.Dom.IElement element, string className)
    {
        var classAttribute = element.GetAttribute("class");
        if (string.IsNullOrWhiteSpace(classAttribute))
        {
            return false;
        }

        return classAttribute
            .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Any(value => string.Equals(value, className, StringComparison.Ordinal));
    }

    private static IEnumerable<AngleSharp.Dom.IElement> EnumerateContentElements(AngleSharp.Dom.IElement root)
    {
        if (IsHeading(root.TagName) || string.Equals(root.TagName, "P", StringComparison.OrdinalIgnoreCase) || IsKeyPointsList(root))
        {
            yield return root;
        }

        foreach (var element in root.QuerySelectorAll("h1, h2, h3, h4, h5, h6, p, ul.blog_entry__key-points-item-list"))
        {
            yield return element;
        }
    }

    private static string ExtractBlockText(AngleSharp.Dom.IElement element)
    {
        return CleanupText(element.TextContent);
    }

    private static IReadOnlyList<string> ExtractListItems(AngleSharp.Dom.IElement element)
    {
        return element.QuerySelectorAll("li")
            .Select(ExtractBlockText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToList();
    }

    private static PlainTextTitleResult ExtractPlainTextTitle(IReadOnlyList<string> lines)
    {
        var firstNonEmptyIndex = lines
            .Select((line, index) => new { line, index })
            .FirstOrDefault(item => !string.IsNullOrWhiteSpace(item.line))
            ?.index ?? -1;

        if (firstNonEmptyIndex < 0)
        {
            return new PlainTextTitleResult("Plain Text Article", lines.Count);
        }

        var candidate = StripPlainTextMarker(lines[firstNonEmptyIndex]);
        var nextNonEmptyIndex = lines
            .Select((line, index) => new { line, index })
            .Skip(firstNonEmptyIndex + 1)
            .FirstOrDefault(item => !string.IsNullOrWhiteSpace(item.line))
            ?.index ?? -1;

        var hasBlankLineAfter = nextNonEmptyIndex > firstNonEmptyIndex + 1;
        var explicitTitlePrefix = Regex.IsMatch(candidate, @"^(title|summary|abstract)\s*:\s*", RegexOptions.IgnoreCase);

        if (string.IsNullOrWhiteSpace(candidate))
        {
            return new PlainTextTitleResult("Plain Text Article", firstNonEmptyIndex + 1);
        }

        if ((hasBlankLineAfter || explicitTitlePrefix) && candidate.Length <= 120)
        {
            if (explicitTitlePrefix)
            {
                candidate = Regex.Replace(candidate, @"^(title|summary|abstract)\s*:\s*", string.Empty, RegexOptions.IgnoreCase).Trim();
            }

            var bodyStartIndex = nextNonEmptyIndex > firstNonEmptyIndex + 1
                ? nextNonEmptyIndex
                : firstNonEmptyIndex + 1;

            return new PlainTextTitleResult(candidate, bodyStartIndex);
        }

        return new PlainTextTitleResult("Plain Text Article", firstNonEmptyIndex);
    }

    private static IReadOnlyList<string> ExtractPlainTextParagraphs(IReadOnlyList<string> lines)
    {
        var paragraphs = new List<string>();
        var current = new List<string>();

        void Flush()
        {
            if (current.Count == 0)
            {
                return;
            }

            var paragraph = NormalizePlainTextParagraph(string.Join(" ", current));
            current.Clear();

            if (!string.IsNullOrWhiteSpace(paragraph))
            {
                paragraphs.Add(paragraph);
            }
        }

        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                Flush();
                continue;
            }

            if (IsStandalonePlainTextLine(line))
            {
                Flush();
                var standalone = NormalizePlainTextParagraph(line);
                if (!string.IsNullOrWhiteSpace(standalone))
                {
                    paragraphs.Add(standalone);
                }

                continue;
            }

            current.Add(line);
        }

        Flush();
        return paragraphs;
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        return text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
    }

    private static string NormalizePlainTextLine(string line)
    {
        var stripped = Regex.Replace(line, @"<!--.*?-->", string.Empty, RegexOptions.Singleline);
        stripped = Regex.Replace(stripped, @"</?[A-Za-z][^>]*>", string.Empty);
        stripped = WebUtility.HtmlDecode(stripped);
        return Regex.Replace(stripped, @"\s+", " ").Trim();
    }

    private static string NormalizePlainTextParagraph(string text)
    {
        return Regex.Replace(WebUtility.HtmlDecode(text), @"\s+", " ").Trim();
    }

    private static string StripPlainTextMarker(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("#", StringComparison.Ordinal))
        {
            return trimmed.TrimStart('#').Trim();
        }

        return trimmed;
    }

    private static bool IsStandalonePlainTextLine(string line)
    {
        var trimmed = line.TrimStart();
        return trimmed.StartsWith("- ", StringComparison.Ordinal)
            || trimmed.StartsWith("* ", StringComparison.Ordinal)
            || trimmed.StartsWith("• ", StringComparison.Ordinal)
            || trimmed.StartsWith("> ", StringComparison.Ordinal)
            || Regex.IsMatch(trimmed, @"^\d+[\.\)]\s+");
    }

    private static string CleanupText(string value)
    {
        return Regex.Replace(value, @"\s+", " ").Trim();
    }

    private sealed record PlainTextTitleResult(string Title, int BodyStartIndex);
}
