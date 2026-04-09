namespace WpfWebScraping;

public sealed record ArticleReaderSection(string Heading, IReadOnlyList<string> Paragraphs)
{
    public string DisplayHeading => string.IsNullOrWhiteSpace(Heading) ? "Lead" : Heading;
}
