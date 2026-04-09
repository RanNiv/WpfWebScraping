using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Core;

namespace WpfWebScraping;

/// <summary>
/// Interaction logic for ArticleLinksPage.xaml
/// </summary>
public partial class ArticleLinksPage : Page
{
    private readonly ArticleArchiveStore _archiveStore = new();
    private readonly ArticleMarkdownStore _markdownStore = new();
    private readonly PlaywrightExecutionSettings _settings;
    private readonly PlaywrightCaptureService _captureService;

    private IReadOnlyList<ArticleArchiveTopic> _savedTopics = Array.Empty<ArticleArchiveTopic>();
    private IReadOnlySet<string> _copiedArticleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private string? _selectedCaptureTopicId;
    private bool _savedArticlesWebViewReady;

    public ArticleLinksPage()
    {
        _settings = PlaywrightExecutionSettings.Load();
        _captureService = new PlaywrightCaptureService(_settings);

        InitializeComponent();
        Loaded += ArticleLinksPage_Loaded;
    }

    private async void ArticleLinksPage_Loaded(object sender, RoutedEventArgs e)
    {
        await RefreshSavedArticlesAsync();
    }

    private async void RunPlaywrightButton_Click(object sender, RoutedEventArgs e)
    {
        var address = PlaywrightAddressTextBox.Text.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            PlaywrightStatusTextBlock.Text = "Paste an address first.";
            return;
        }

        var selectedTopicId = GetSelectedCaptureTopicId();
        var selectedTopicTitle = GetSelectedCaptureTopicTitle();
        var titleOverride = GetArticleTitleOverride();

        try
        {
            SetBusyState(true);
            PlaywrightStatusTextBlock.Text = string.IsNullOrWhiteSpace(selectedTopicTitle)
                ? "Running Playwright and capturing the article to Articles.html..."
                : $"Running Playwright and capturing the article to Articles.html under \"{selectedTopicTitle}\"...";

            var article = await _captureService.CaptureAndSaveAsync(address, selectedTopicId, titleOverride);
            PlaywrightStatusTextBlock.Text = string.IsNullOrWhiteSpace(article.Title)
                ? "Article captured and saved to Articles.html."
                : $"Captured and saved to Articles.html: {article.Title}";
            await RefreshSavedArticlesAsync();
        }
        catch (Exception ex)
        {
            PlaywrightStatusTextBlock.Text = $"Could not run Playwright: {ex.Message}";
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void AddClipboardButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedTopicId = GetSelectedCaptureTopicId();
        var selectedTopicTitle = GetSelectedCaptureTopicTitle();
        var titleOverride = GetArticleTitleOverride();

        string clipboardText;
        try
        {
            clipboardText = Clipboard.ContainsText(TextDataFormat.UnicodeText)
                ? Clipboard.GetText(TextDataFormat.UnicodeText)
                : Clipboard.GetText();
        }
        catch (Exception ex)
        {
            PlaywrightStatusTextBlock.Text = $"Could not read clipboard text: {ex.Message}";
            return;
        }

        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            PlaywrightStatusTextBlock.Text = "The clipboard does not contain readable text.";
            return;
        }

        try
        {
            SetBusyState(true);
            PlaywrightStatusTextBlock.Text = string.IsNullOrWhiteSpace(selectedTopicTitle)
                ? "Saving clipboard text to Articles.html..."
                : $"Saving clipboard text to Articles.html under \"{selectedTopicTitle}\"...";

            var article = await _captureService.CaptureClipboardTextAndSaveAsync(clipboardText, selectedTopicId, titleOverride);
            if (!string.IsNullOrWhiteSpace(article.Title))
            {
                ArticleTitleTextBox.Text = article.Title;
            }

            PlaywrightStatusTextBlock.Text = string.IsNullOrWhiteSpace(article.Title)
                ? "Clipboard text saved to Articles.html."
                : $"Clipboard text saved to Articles.html: {article.Title}";
            await RefreshSavedArticlesAsync();
        }
        catch (Exception ex)
        {
            PlaywrightStatusTextBlock.Text = $"Could not save clipboard text: {ex.Message}";
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void CaptureTopicComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CaptureTopicComboBox.SelectedItem is ArticleArchiveTopic topic)
        {
            _selectedCaptureTopicId = topic.Id;
        }
    }

    private async Task InitializeSavedArticlesWebViewAsync()
    {
        if (_savedArticlesWebViewReady)
        {
            return;
        }

        await SavedArticlesWebView.EnsureCoreWebView2Async();
        if (SavedArticlesWebView.CoreWebView2 is not null)
        {
            SavedArticlesWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            SavedArticlesWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
            SavedArticlesWebView.CoreWebView2.WebMessageReceived += SavedArticlesWebView_WebMessageReceived;
        }

        _savedArticlesWebViewReady = true;
    }

    private async void SavedArticlesWebView_WebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!TryParseWebMessage(e.TryGetWebMessageAsString(), out var action, out var articleId, out var topicsElement))
        {
            return;
        }

        switch (action)
        {
            case "view":
                if (!string.IsNullOrWhiteSpace(articleId))
                {
                    ViewSavedArticle(articleId);
                }
                break;
            case "delete":
                if (!string.IsNullOrWhiteSpace(articleId))
                {
                    await DeleteSavedArticleAsync(articleId);
                }
                break;
            case "copyMarkdown":
                if (!string.IsNullOrWhiteSpace(articleId))
                {
                    await CopySavedArticleToMarkdownAsync(articleId);
                }
                break;
            case "archiveStateChanged":
                if (topicsElement.ValueKind == JsonValueKind.Array)
                {
                    await ApplyArchiveStateAsync(topicsElement);
                }
                break;
        }
    }

    private static bool TryParseWebMessage(string message, out string? action, out string? articleId, out JsonElement topicsElement)
    {
        action = null;
        articleId = null;
        topicsElement = default;

        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;

            if (root.TryGetProperty("action", out var actionValue))
            {
                action = actionValue.GetString();
            }

            if (root.TryGetProperty("articleId", out var articleIdValue))
            {
                articleId = articleIdValue.GetString();
            }

            if (root.TryGetProperty("topics", out var topicsValue))
            {
                topicsElement = topicsValue.Clone();
            }

            return !string.IsNullOrWhiteSpace(action);
        }
        catch
        {
            return false;
        }
    }

    private void SetBusyState(bool isBusy)
    {
        RunPlaywrightButton.IsEnabled = !isBusy;
        AddClipboardButton.IsEnabled = !isBusy;
        PlaywrightAddressTextBox.IsEnabled = !isBusy;
        ArticleTitleTextBox.IsEnabled = !isBusy;
        SavedArticlesWebView.IsEnabled = !isBusy;
    }

    private async Task RefreshSavedArticlesAsync(string? statusTextOverride = null)
    {
        try
        {
            SetBusyState(true);

            await InitializeSavedArticlesWebViewAsync();
            _savedTopics = await _archiveStore.LoadTopicsAsync();
            _copiedArticleIds = await _markdownStore.LoadCopiedArticleIdsAsync();
            UpdateCaptureTopicSelection();
            await RenderSavedArticlesAsync(statusTextOverride ?? GetArchiveStatusText());
        }
        catch (Exception ex)
        {
            _savedTopics = Array.Empty<ArticleArchiveTopic>();
            _copiedArticleIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            UpdateCaptureTopicSelection();
            SavedStatusTextBlock.Text = $"Could not load archive: {ex.Message}";
            await RenderSavedArticlesAsync(SavedStatusTextBlock.Text);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private string GetArchiveStatusText()
    {
        var topicCount = _savedTopics.Count;
        var articleCount = _savedTopics.Sum(topic => topic.Articles.Count);

        if (articleCount == 0)
        {
            return "No articles have been saved yet. Add a topic or run the capture workflow to populate the archive.";
        }

        return $"Loaded {articleCount} saved article{(articleCount == 1 ? string.Empty : "s")} across {topicCount} topic{(topicCount == 1 ? string.Empty : "s")}.";
    }

    private async Task RenderSavedArticlesAsync(string statusText)
    {
        if (!_savedArticlesWebViewReady)
        {
            return;
        }

        SavedStatusTextBlock.Text = statusText;
        SavedArticlesWebView.NavigateToString(WebViewHtmlBuilder.BuildSavedArticlesHtml(_savedTopics, statusText, _copiedArticleIds));
    }

    private async Task ApplyArchiveStateAsync(JsonElement topicsElement)
    {
        var articleLookup = _savedTopics
            .SelectMany(topic => topic.Articles)
            .ToDictionary(article => article.Id, StringComparer.OrdinalIgnoreCase);

        var updatedTopics = new List<ArticleArchiveTopic>();
        var referencedArticles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var topicElement in topicsElement.EnumerateArray())
        {
            var topicId = topicElement.TryGetProperty("topicId", out var topicIdValue)
                ? topicIdValue.GetString()
                : null;
            var title = topicElement.TryGetProperty("title", out var titleValue)
                ? titleValue.GetString()
                : null;

            var topic = new ArticleArchiveTopic
            {
                Id = string.IsNullOrWhiteSpace(topicId) ? Guid.NewGuid().ToString("N") : topicId.Trim(),
                Title = string.IsNullOrWhiteSpace(title) ? ArticleArchiveDefaults.UntitledTopicTitle : title.Trim()
            };

            if (topicElement.TryGetProperty("articleIds", out var articleIdsElement) && articleIdsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var articleIdElement in articleIdsElement.EnumerateArray())
                {
                    var articleId = articleIdElement.GetString();
                    if (string.IsNullOrWhiteSpace(articleId))
                    {
                        continue;
                    }

                    if (articleLookup.TryGetValue(articleId, out var existing))
                    {
                        topic.Articles.Add(existing with
                        {
                            TopicId = topic.Id,
                            TopicTitle = topic.Title
                        });
                        referencedArticles.Add(existing.Id);
                    }
                }
            }

            updatedTopics.Add(topic);
        }

        var leftoverArticles = articleLookup.Values
            .Where(article => !referencedArticles.Contains(article.Id))
            .ToList();

        if (leftoverArticles.Count > 0)
        {
            var fallbackTopic = updatedTopics.FirstOrDefault(topic => string.Equals(topic.Id, ArticleArchiveDefaults.DefaultTopicId, StringComparison.OrdinalIgnoreCase));
            if (fallbackTopic is null)
            {
                fallbackTopic = new ArticleArchiveTopic
                {
                    Id = ArticleArchiveDefaults.DefaultTopicId,
                    Title = ArticleArchiveDefaults.DefaultTopicTitle
                };
                updatedTopics.Add(fallbackTopic);
            }

            foreach (var article in leftoverArticles)
            {
                fallbackTopic.Articles.Add(article with
                {
                    TopicId = fallbackTopic.Id,
                    TopicTitle = fallbackTopic.Title
                });
            }
        }

        if (updatedTopics.Count == 0)
        {
            updatedTopics.Add(new ArticleArchiveTopic
            {
                Id = ArticleArchiveDefaults.DefaultTopicId,
                Title = ArticleArchiveDefaults.DefaultTopicTitle
            });
        }

        _savedTopics = updatedTopics;
        UpdateCaptureTopicSelection();
        await _archiveStore.RewriteAsync(_savedTopics);
        await RenderSavedArticlesAsync(GetArchiveStatusText());
    }

    private async Task DeleteSavedArticleAsync(string articleId)
    {
        var entry = _savedTopics.SelectMany(topic => topic.Articles)
            .FirstOrDefault(item => string.Equals(item.Id, articleId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
        {
            SavedStatusTextBlock.Text = "The selected article could not be found.";
            await RenderSavedArticlesAsync(SavedStatusTextBlock.Text);
            return;
        }

        var confirmation = MessageBox.Show(
            $"Delete \"{entry.DisplayTitle}\" from the archive?",
            "Delete article",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirmation != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            SetBusyState(true);
            SavedStatusTextBlock.Text = "Deleting article...";

            var updatedTopics = new List<ArticleArchiveTopic>();
            foreach (var topic in _savedTopics)
            {
                var updatedTopic = new ArticleArchiveTopic
                {
                    Id = topic.Id,
                    Title = topic.Title
                };

                foreach (var article in topic.Articles.Where(item => !string.Equals(item.Id, entry.Id, StringComparison.OrdinalIgnoreCase)))
                {
                    updatedTopic.Articles.Add(article);
                }

                updatedTopics.Add(updatedTopic);
            }

            _savedTopics = updatedTopics;
            await _archiveStore.RewriteAsync(_savedTopics);
            var removedFromMarkdown = await _markdownStore.TryRemoveAsync(entry.Id);
            var statusText = removedFromMarkdown
                ? $"Deleted \"{entry.DisplayTitle}\" from Articles.html and Articles.md."
                : $"Deleted \"{entry.DisplayTitle}\" from Articles.html.";
            await RefreshSavedArticlesAsync(statusText);
        }
        catch (Exception ex)
        {
            SavedStatusTextBlock.Text = $"Could not delete article: {ex.Message}";
            await RenderSavedArticlesAsync(SavedStatusTextBlock.Text);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private string GetSelectedCaptureTopicId()
        => CaptureTopicComboBox.SelectedItem is ArticleArchiveTopic topic && !string.IsNullOrWhiteSpace(topic.Id)
            ? topic.Id
            : _selectedCaptureTopicId ?? ArticleArchiveDefaults.DefaultTopicId;

    private string? GetSelectedCaptureTopicTitle()
        => CaptureTopicComboBox.SelectedItem is ArticleArchiveTopic topic && !string.IsNullOrWhiteSpace(topic.Title)
            ? topic.Title
            : _savedTopics.FirstOrDefault(item => string.Equals(item.Id, _selectedCaptureTopicId, StringComparison.OrdinalIgnoreCase))?.Title;

    private string? GetArticleTitleOverride()
    {
        var title = ArticleTitleTextBox.Text.Trim();
        return string.IsNullOrWhiteSpace(title) ? null : title;
    }

    private void UpdateCaptureTopicSelection()
    {
        CaptureTopicComboBox.ItemsSource = _savedTopics;

        var selectedTopic =
            !string.IsNullOrWhiteSpace(_selectedCaptureTopicId)
                ? _savedTopics.FirstOrDefault(topic => string.Equals(topic.Id, _selectedCaptureTopicId, StringComparison.OrdinalIgnoreCase))
                : null;

        if (selectedTopic is null)
        {
            selectedTopic = _savedTopics.FirstOrDefault(topic => !string.Equals(topic.Id, ArticleArchiveDefaults.DefaultTopicId, StringComparison.OrdinalIgnoreCase))
                ?? _savedTopics.FirstOrDefault(topic => string.Equals(topic.Id, ArticleArchiveDefaults.DefaultTopicId, StringComparison.OrdinalIgnoreCase))
                ?? _savedTopics.FirstOrDefault();
        }

        if (selectedTopic is null)
        {
            _selectedCaptureTopicId = null;
            CaptureTopicComboBox.SelectedItem = null;
            return;
        }

        _selectedCaptureTopicId = selectedTopic.Id;
        CaptureTopicComboBox.SelectedItem = selectedTopic;
    }

    private async Task CopySavedArticleToMarkdownAsync(string articleId)
    {
        var entry = await _archiveStore.LoadByIdAsync(articleId);
        if (entry is null)
        {
            SavedStatusTextBlock.Text = "The selected article could not be found.";
            await RenderSavedArticlesAsync(SavedStatusTextBlock.Text);
            return;
        }

        try
        {
            SetBusyState(true);
            SavedStatusTextBlock.Text = $"Copying \"{entry.DisplayTitle}\" to Articles.md...";
            var appended = await _markdownStore.TryAppendAsync(entry);
            SavedStatusTextBlock.Text = appended
                ? $"Copied \"{entry.DisplayTitle}\" to Articles.md."
                : $"\"{entry.DisplayTitle}\" is already in Articles.md.";
            await RefreshSavedArticlesAsync(SavedStatusTextBlock.Text);
        }
        catch (Exception ex)
        {
            SavedStatusTextBlock.Text = $"Could not copy article to Articles.md: {ex.Message}";
            await RenderSavedArticlesAsync(SavedStatusTextBlock.Text);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void ViewSavedArticle(string articleId)
    {
        NavigationService?.Navigate(new ArticleReaderPage(articleId));
    }
}
