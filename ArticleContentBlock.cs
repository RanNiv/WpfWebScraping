namespace WpfWebScraping;

public sealed record ArticleContentBlock
{
    public ArticleContentBlock(string heading, IReadOnlyList<string> paragraphs)
        : this(heading, paragraphs, Array.Empty<string>())
    {
    }

    public ArticleContentBlock(string heading, IReadOnlyList<string> paragraphs, IReadOnlyList<string> listItems)
    {
        Heading = heading;
        Paragraphs = paragraphs;
        ListItems = listItems;
    }

    public ArticleContentBlock(string heading, string body)
        : this(heading,
            string.IsNullOrWhiteSpace(body)
                ? Array.Empty<string>()
                : new[] { body },
            Array.Empty<string>())
    {
    }

    public string Heading { get; init; } = string.Empty;

    public IReadOnlyList<string> Paragraphs { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> ListItems { get; init; } = Array.Empty<string>();

    public string DisplayHeading => string.IsNullOrWhiteSpace(Heading) ? "Lead" : Heading;

    public string Body => string.Join(Environment.NewLine + Environment.NewLine, Paragraphs);
}
