namespace WpfWebScraping;

public sealed record ArticleContentResult(
    string Title,
    IReadOnlyList<ArticleContentBlock> Blocks,
    DateTimeOffset? CapturedAt = null,
    string? SourceUrl = null);
