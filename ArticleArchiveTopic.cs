namespace WpfWebScraping;

public sealed class ArticleArchiveTopic
{
    public string Id { get; init; } = ArticleArchiveDefaults.DefaultTopicId;

    public string Title { get; set; } = ArticleArchiveDefaults.DefaultTopicTitle;

    public List<ArticleArchiveEntry> Articles { get; } = new();
}
