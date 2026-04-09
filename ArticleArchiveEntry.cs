namespace WpfWebScraping;

public sealed record ArticleArchiveEntry
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public DateTimeOffset? CapturedAt { get; init; }

    public string? SourceUrl { get; init; }

    public required string RawContent { get; init; }

    public string TopicId { get; init; } = ArticleArchiveDefaults.DefaultTopicId;

    public string TopicTitle { get; init; } = ArticleArchiveDefaults.DefaultTopicTitle;

    public string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? "Untitled article" : Title;
}
