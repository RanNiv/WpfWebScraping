using System.IO;

namespace WpfWebScraping;

internal static class ArticleStoragePaths
{
    private static readonly string ArchiveDirectory = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", ".."));

    public static string ArchiveRootDirectory => ArchiveDirectory;

    public static string HtmlArchivePath => Path.Combine(ArchiveDirectory, "Articles.html");

    public static string MarkdownCorpusPath => Path.Combine(ArchiveDirectory, "Articles.md");

    public static string VocabularyCatalogPath => Path.Combine(ArchiveDirectory, "ArticleVocabulary.json");
}
