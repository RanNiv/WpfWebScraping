using System.Diagnostics;
using System.Net.Http;

namespace WpfWebScraping;

public sealed class PlaywrightCaptureService
{
    private readonly ArticleArchiveStore _archiveStore = new();
    private readonly ArticleContentExtractor _extractor = new();
    private readonly PlaywrightExecutionSettings _settings;

    public PlaywrightCaptureService(PlaywrightExecutionSettings settings)
    {
        _settings = settings;
    }

    public async Task<ArticleContentResult> CaptureAndSaveAsync(
        string address,
        string? targetTopicId = null,
        string? titleOverride = null,
        CancellationToken cancellationToken = default)
        => await CaptureAndSaveAsync(address, targetTopicId, titleOverride, openBrowser: true, cancellationToken);

    public async Task<ArticleContentResult> CaptureClipboardTextAndSaveAsync(
        string text,
        string? targetTopicId = null,
        string? titleOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ArgumentException("Clipboard text is empty.", nameof(text));
        }

        var article = await _extractor.ExtractFromPlainTextAsync(text, cancellationToken);
        var savedArticle = ApplyTitleOverride(article, titleOverride);

        await _archiveStore.AppendAsync(savedArticle, targetTopicId, cancellationToken);
        return savedArticle;
    }

    private async Task<ArticleContentResult> CaptureAndSaveAsync(
        string address,
        string? targetTopicId,
        string? titleOverride,
        bool openBrowser,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("Enter a valid http or https address.", nameof(address));
        }

        if (openBrowser)
        {
            OpenInBrowser(uri);
        }

        var html = await FetchHtmlAsync(uri, cancellationToken);
        var selector = _settings.PlaywrightTarget.ContentSelector.ToCssSelector();
        var article = await _extractor.ExtractFromHtmlAsync(html, selector, cancellationToken);
        var titledArticle = ApplyTitleOverride(article with { SourceUrl = uri.ToString() }, titleOverride);

        await _archiveStore.AppendAsync(titledArticle, targetTopicId, cancellationToken);
        return titledArticle;
    }

    private static ArticleContentResult ApplyTitleOverride(ArticleContentResult article, string? titleOverride)
    {
        var normalizedTitle = string.IsNullOrWhiteSpace(titleOverride)
            ? null
            : titleOverride.Trim();

        return string.IsNullOrWhiteSpace(normalizedTitle)
            ? article
            : article with { Title = normalizedTitle };
    }

    private static void OpenInBrowser(Uri uri)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = uri.ToString(),
            UseShellExecute = true
        });
    }

    private static async Task<string> FetchHtmlAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        };

        using var client = new HttpClient(handler);
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0");
        using var response = await client.GetAsync(uri, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}
