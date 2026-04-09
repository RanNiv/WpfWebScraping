using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace WpfWebScraping;

public sealed class ArticleMarkdownStore
{
    private const string KeyPointsListSelectorClassName = "blog_entry__key-points-item-list";
    private const string CorpusTitle = "# Articles Corpus";
    private const string CorpusDescription = "This file is a shared Markdown source for PDF generation and LLM analysis.";
    private const string CorpusDividerNote = "Copied articles are appended below and separated with a clear divider.";
    private static readonly HtmlParser HtmlParser = new();

    private static readonly string MarkdownPath = ArticleStoragePaths.MarkdownCorpusPath;

    public string MarkdownFilePath => MarkdownPath;

    public static async Task ResetAsync(CancellationToken cancellationToken = default)
    {
        await File.WriteAllTextAsync(MarkdownPath, BuildCorpusHeader(), cancellationToken);
    }

    public async Task<IReadOnlySet<string>> LoadCopiedArticleIdsAsync(CancellationToken cancellationToken = default)
    {
        await EnsureCorpusAsync(cancellationToken);

        var text = await File.ReadAllTextAsync(MarkdownPath, cancellationToken);
        var articleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in Regex.Matches(text, @"^\s*-\s*Article ID:\s*(.+?)\s*$", RegexOptions.Multiline))
        {
            var articleId = match.Groups[1].Value.Trim();
            if (!string.IsNullOrWhiteSpace(articleId))
            {
                articleIds.Add(articleId);
            }
        }

        return articleIds;
    }

    public async Task<bool> TryAppendAsync(ArticleArchiveEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry is null)
        {
            throw new ArgumentNullException(nameof(entry));
        }

        await EnsureCorpusAsync(cancellationToken);
        var existingArticleIds = await LoadCopiedArticleIdsAsync(cancellationToken);
        if (existingArticleIds.Contains(entry.Id))
        {
            return false;
        }

        var existingText = await File.ReadAllTextAsync(MarkdownPath, cancellationToken);
        var entryMarkdown = await BuildArticleMarkdownAsync(entry, cancellationToken);
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(existingText))
        {
            builder.Append(existingText.TrimEnd());
            builder.AppendLine();
        }

        builder.AppendLine("---");
        builder.AppendLine();
        builder.AppendLine(entryMarkdown);

        await File.WriteAllTextAsync(MarkdownPath, builder.ToString().TrimEnd() + Environment.NewLine, cancellationToken);
        return true;
    }

    public async Task<bool> TryRemoveAsync(string articleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            return false;
        }

        await EnsureCorpusAsync(cancellationToken);
        var text = await File.ReadAllTextAsync(MarkdownPath, cancellationToken);
        var sections = SplitArticleSections(text).ToList();
        var updatedSections = sections
            .Where(section => !string.Equals(section.ArticleId, articleId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (updatedSections.Count == sections.Count)
        {
            return false;
        }

        await WriteCorpusAsync(updatedSections, cancellationToken);
        return true;
    }

    private static async Task EnsureCorpusAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(MarkdownPath))
        {
            await ResetAsync(cancellationToken);
            return;
        }

        var existingText = await File.ReadAllTextAsync(MarkdownPath, cancellationToken);
        if (!existingText.StartsWith(CorpusTitle, StringComparison.Ordinal))
        {
            await ResetAsync(cancellationToken);
        }
    }

    private static IEnumerable<ArticleMarkdownSection> SplitArticleSections(string text)
    {
        var current = new StringBuilder();
        var seenDivider = false;
        foreach (var line in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            if (string.Equals(line.Trim(), "---", StringComparison.Ordinal))
            {
                if (seenDivider)
                {
                    var sectionText = current.ToString().Trim();
                    if (!string.IsNullOrWhiteSpace(sectionText))
                    {
                        yield return new ArticleMarkdownSection(sectionText, ExtractArticleId(sectionText));
                    }
                }

                current.Clear();
                seenDivider = true;

                continue;
            }

            if (seenDivider)
            {
                current.AppendLine(line);
            }
        }

        if (seenDivider)
        {
            var trailingText = current.ToString().Trim();
            if (!string.IsNullOrWhiteSpace(trailingText))
            {
                yield return new ArticleMarkdownSection(trailingText, ExtractArticleId(trailingText));
            }
        }
    }

    private static string? ExtractArticleId(string sectionText)
    {
        foreach (Match match in Regex.Matches(sectionText, @"^\s*-\s*Article ID:\s*(.+?)\s*$", RegexOptions.Multiline))
        {
            var articleId = match.Groups[1].Value.Trim();
            if (!string.IsNullOrWhiteSpace(articleId))
            {
                return articleId;
            }
        }

        return null;
    }

    private static async Task WriteCorpusAsync(IEnumerable<ArticleMarkdownSection> sections, CancellationToken cancellationToken)
    {
        var sectionList = sections.ToList();
        if (sectionList.Count == 0)
        {
            await ResetAsync(cancellationToken);
            return;
        }

        var builder = new StringBuilder();
        builder.AppendLine(BuildCorpusHeader());

        foreach (var section in sectionList)
        {
            builder.AppendLine("---");
            builder.AppendLine();
            builder.AppendLine(section.Content.Trim());
        }

        await File.WriteAllTextAsync(MarkdownPath, builder.ToString().TrimEnd() + Environment.NewLine, cancellationToken);
    }

    private static async Task<string> BuildArticleMarkdownAsync(ArticleArchiveEntry entry, CancellationToken cancellationToken)
    {
        var extracted = await ExtractContentAsync(entry, cancellationToken);
        var builder = new StringBuilder();

        builder.AppendLine($"# {NormalizeMarkdownLine(entry.DisplayTitle)}");
        builder.AppendLine();
        builder.AppendLine($"- Article ID: {NormalizeMarkdownLine(entry.Id)}");
        builder.AppendLine($"- Captured: {(entry.CapturedAt is null ? "Unknown" : entry.CapturedAt.Value.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))}");
        if (!string.IsNullOrWhiteSpace(entry.SourceUrl))
        {
            builder.AppendLine($"- Source URL: {NormalizeMarkdownLine(entry.SourceUrl)}");
        }
        if (!string.IsNullOrWhiteSpace(entry.TopicTitle) && !string.Equals(entry.TopicTitle, ArticleArchiveDefaults.DefaultTopicTitle, StringComparison.OrdinalIgnoreCase))
        {
            builder.AppendLine($"- Topic: {NormalizeMarkdownLine(entry.TopicTitle)}");
        }

        builder.AppendLine();

        var wroteContent = false;
        foreach (var block in extracted.Blocks)
        {
            var heading = NormalizeMarkdownLine(block.Heading);
            if (!string.IsNullOrWhiteSpace(heading) && !string.Equals(heading, extracted.Title, StringComparison.OrdinalIgnoreCase))
            {
                builder.AppendLine($"## {heading}");
                builder.AppendLine();
            }

            foreach (var paragraph in block.Paragraphs)
            {
                var text = NormalizeMarkdownParagraph(paragraph);
                if (string.IsNullOrWhiteSpace(text))
                {
                    continue;
                }

                builder.AppendLine(text);
                builder.AppendLine();
                wroteContent = true;
            }

            if (block.ListItems.Count > 0)
            {
                foreach (var listItem in block.ListItems)
                {
                    var text = NormalizeMarkdownLine(listItem);
                    if (string.IsNullOrWhiteSpace(text))
                    {
                        continue;
                    }

                    builder.AppendLine($"- {text}");
                    wroteContent = true;
                }

                builder.AppendLine();
            }
        }

        if (!wroteContent)
        {
            builder.AppendLine("No readable article content was captured.");
        }

        return builder.ToString().TrimEnd();
    }

    private static async Task<ArticleContentResult> ExtractContentAsync(ArticleArchiveEntry entry, CancellationToken cancellationToken)
    {
        var parser = HtmlParser;
        var document = await parser.ParseDocumentAsync(entry.RawContent, cancellationToken);
        var title = document.QuerySelector("h1")?.TextContent?.Trim();

        var blocks = new List<ArticleContentBlock>();
        var currentHeading = string.Empty;
        var currentParagraphs = new List<string>();

        void Flush()
        {
            if (currentParagraphs.Count == 0)
            {
                return;
            }

            blocks.Add(new ArticleContentBlock(currentHeading, currentParagraphs.ToList()));
            currentParagraphs.Clear();
        }

        foreach (var element in document.QuerySelectorAll("h1, h2, h3, h4, p, ul.blog_entry__key-points-item-list"))
        {
            var tagName = element.TagName;
            var text = NormalizeMarkdownLine(element.TextContent);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (tagName is "H1" or "H2" or "H3" or "H4")
            {
                Flush();
                currentHeading = text;
                continue;
            }

            if (string.Equals(tagName, "UL", StringComparison.OrdinalIgnoreCase) && HasClass(element, KeyPointsListSelectorClassName))
            {
                Flush();
                var listItems = element.QuerySelectorAll("li")
                    .Select(li => NormalizeMarkdownLine(li.TextContent))
                    .Where(item => !string.IsNullOrWhiteSpace(item))
                    .ToList();

                if (listItems.Count > 0)
                {
                    blocks.Add(new ArticleContentBlock(currentHeading, Array.Empty<string>(), listItems));
                }

                continue;
            }

            currentParagraphs.Add(text);
        }

        Flush();

        if (blocks.Count == 0)
        {
            var fallbackText = NormalizeMarkdownParagraph(document.Body?.TextContent ?? entry.RawContent);
            if (!string.IsNullOrWhiteSpace(fallbackText))
            {
                blocks.Add(new ArticleContentBlock(string.Empty, new[] { fallbackText }));
            }
        }

        return new ArticleContentResult(
            string.IsNullOrWhiteSpace(title) ? entry.DisplayTitle : title,
            blocks,
            entry.CapturedAt,
            entry.SourceUrl);
    }

    private static string BuildCorpusHeader()
    {
        return string.Join(Environment.NewLine, new[]
        {
            CorpusTitle,
            string.Empty,
            CorpusDescription,
            string.Empty,
            CorpusDividerNote
        });
    }

    private static string NormalizeMarkdownLine(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();

    private static string NormalizeMarkdownParagraph(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        return string.Join(" ", value.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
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

    private sealed record ArticleMarkdownSection(string Content, string? ArticleId);
}
