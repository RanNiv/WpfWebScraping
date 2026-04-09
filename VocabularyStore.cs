using System.IO;
using System.Text.Json;

namespace WpfWebScraping;

public sealed class ArticleVocabularyStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public string GetFilePath()
        => ArticleStoragePaths.VocabularyCatalogPath;

    public async Task<ArticleVocabularyCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var filePath = GetFilePath();
        if (!File.Exists(filePath))
        {
            return new ArticleVocabularyCatalog();
        }

        var text = await File.ReadAllTextAsync(filePath, cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
        {
            return new ArticleVocabularyCatalog();
        }

        var catalog = JsonSerializer.Deserialize<ArticleVocabularyCatalog>(text, JsonOptions)
            ?? throw new InvalidOperationException($"The vocabulary catalog '{Path.GetFileName(filePath)}' could not be parsed.");

        catalog.Articles = NormalizeArticles(catalog.Articles);
        return catalog;
    }

    public async Task<ArticleVocabularyDocument?> LoadAsync(string articleId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            return null;
        }

        var catalog = await LoadCatalogAsync(cancellationToken);
        return catalog.Articles.FirstOrDefault(article =>
            string.Equals(article.ArticleId, articleId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task SaveAsync(ArticleArchiveEntry article, IReadOnlyList<ArticleVocabularyEntry> entries, CancellationToken cancellationToken = default)
    {
        var catalog = await LoadCatalogAsync(cancellationToken);
        var normalizedEntries = NormalizeEntries(entries);
        var articleTitle = string.IsNullOrWhiteSpace(article.DisplayTitle) ? "Untitled article" : article.DisplayTitle.Trim();
        var existingArticle = catalog.Articles.FirstOrDefault(item =>
            string.Equals(item.ArticleId, article.Id, StringComparison.OrdinalIgnoreCase));

        if (existingArticle is null)
        {
            catalog.Articles.Add(new ArticleVocabularyDocument
            {
                ArticleId = article.Id,
                ArticleTitle = articleTitle,
                SourceUrl = article.SourceUrl,
                UpdatedAt = DateTimeOffset.UtcNow,
                Entries = normalizedEntries
            });
        }
        else
        {
            existingArticle.ArticleId = article.Id;
            existingArticle.ArticleTitle = articleTitle;
            existingArticle.SourceUrl = article.SourceUrl;
            existingArticle.UpdatedAt = DateTimeOffset.UtcNow;
            existingArticle.Entries = normalizedEntries;
        }

        await WriteCatalogAsync(catalog, cancellationToken);
    }

    public async Task EnsureExistsAsync(ArticleArchiveEntry article, CancellationToken cancellationToken = default)
    {
        var catalog = await LoadCatalogAsync(cancellationToken);
        if (catalog.Articles.Any(item => string.Equals(item.ArticleId, article.Id, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        catalog.Articles.Add(new ArticleVocabularyDocument
        {
            ArticleId = article.Id,
            ArticleTitle = string.IsNullOrWhiteSpace(article.DisplayTitle) ? "Untitled article" : article.DisplayTitle.Trim(),
            SourceUrl = article.SourceUrl,
            UpdatedAt = DateTimeOffset.UtcNow,
            Entries = []
        });

        await WriteCatalogAsync(catalog, cancellationToken);
    }

    private async Task WriteCatalogAsync(ArticleVocabularyCatalog catalog, CancellationToken cancellationToken)
    {
        var filePath = GetFilePath();
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        var json = JsonSerializer.Serialize(new ArticleVocabularyCatalog
        {
            Articles = NormalizeArticles(catalog.Articles)
        }, JsonOptions);

        await File.WriteAllTextAsync(filePath, json, cancellationToken);
    }

    private static List<ArticleVocabularyDocument> NormalizeArticles(IEnumerable<ArticleVocabularyDocument> articles)
    {
        return articles
            .Where(article => !string.IsNullOrWhiteSpace(article.ArticleId))
            .Select((article, index) => new ArticleVocabularyDocument
            {
                ArticleId = article.ArticleId.Trim(),
                ArticleTitle = string.IsNullOrWhiteSpace(article.ArticleTitle) ? "Untitled article" : article.ArticleTitle.Trim(),
                SourceUrl = string.IsNullOrWhiteSpace(article.SourceUrl) ? null : article.SourceUrl.Trim(),
                UpdatedAt = article.UpdatedAt == default ? DateTimeOffset.UtcNow : article.UpdatedAt,
                Entries = NormalizeEntries(article.Entries)
            })
            .OrderBy(article => article.ArticleTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(article => article.ArticleId, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<ArticleVocabularyEntry> NormalizeEntries(IEnumerable<ArticleVocabularyEntry> entries)
    {
        return entries
            .Select((entry, index) => new ArticleVocabularyEntry
            {
                Order = entry.Order > 0 ? entry.Order : index + 1,
                EnglishTerm = entry.EnglishTerm?.Trim() ?? string.Empty,
                HebrewTranslation = entry.HebrewTranslation?.Trim() ?? string.Empty,
                Note = string.IsNullOrWhiteSpace(entry.Note) ? string.Empty : entry.Note.Trim()
            })
            .Where(entry => !string.IsNullOrWhiteSpace(entry.EnglishTerm) || !string.IsNullOrWhiteSpace(entry.HebrewTranslation) || !string.IsNullOrWhiteSpace(entry.Note))
            .OrderBy(entry => entry.Order > 0 ? entry.Order : int.MaxValue)
            .ThenBy(entry => entry.EnglishTerm, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
