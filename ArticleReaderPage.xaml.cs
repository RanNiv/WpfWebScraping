using System.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Navigation;
using AngleSharp.Html.Parser;

namespace WpfWebScraping;

/// <summary>
/// Interaction logic for ArticleReaderPage.xaml
/// </summary>
public partial class ArticleReaderPage : Page, INotifyPropertyChanged
{
    private readonly ArticleArchiveStore _archiveStore = new();
    private readonly ArticleVocabularyStore _vocabularyStore = new();
    private readonly ObservableCollection<ArticleVocabularyEntry> _vocabularyEntries = new();
    private readonly string _articleId;
    private ArticleArchiveEntry? _currentEntry;
    private bool _articleWebViewReady;

    private string _articleTitle = "Loading article...";
    private string _subtitle = "Fetching the saved article from the archive files.";
    private string _savedAtText = string.Empty;
    private string _introText = string.Empty;
    private string _vocabularyStatusText = "No vocabulary loaded yet.";
    private string _vocabularyFilePath = string.Empty;
    private string _vocabularyReferenceTitle = string.Empty;
    private bool _hasSections;
    private bool _suppressVocabularySelectionChanged;

    public ObservableCollection<ArticleReaderSection> Sections { get; } = new();

    public string ArticleTitle
    {
        get => _articleTitle;
        private set => SetField(ref _articleTitle, value);
    }

    public string Subtitle
    {
        get => _subtitle;
        private set => SetField(ref _subtitle, value);
    }

    public string SavedAtText
    {
        get => _savedAtText;
        private set => SetField(ref _savedAtText, value);
    }

    public string IntroText
    {
        get => _introText;
        private set => SetField(ref _introText, value);
    }

    public string VocabularyStatusText
    {
        get => _vocabularyStatusText;
        private set => SetField(ref _vocabularyStatusText, value);
    }

    public string VocabularyFilePath
    {
        get => _vocabularyFilePath;
        private set => SetField(ref _vocabularyFilePath, value);
    }

    public string VocabularyReferenceTitle
    {
        get => _vocabularyReferenceTitle;
        private set => SetField(ref _vocabularyReferenceTitle, value);
    }

    public bool HasSections
    {
        get => _hasSections;
        private set => SetField(ref _hasSections, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public ArticleReaderPage(string articleId)
    {
        _articleId = articleId;
        InitializeComponent();
        DataContext = this;
        VocabularyListBox.ItemsSource = _vocabularyEntries;
        ResetVocabularyPanel();
        Loaded += ArticleReaderPage_Loaded;
    }

    private async void ArticleReaderPage_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= ArticleReaderPage_Loaded;
        await LoadArticleAsync();
    }

    private async Task LoadArticleAsync()
    {
        try
        {
            await InitializeArticleWebViewAsync();

            var entry = await _archiveStore.LoadByIdAsync(_articleId);
            _currentEntry = entry;
            if (entry is null)
            {
                ArticleTitle = "Article not found";
                Subtitle = "The saved article could not be located in Articles.html.";
                IntroText = "Return to the saved articles list and refresh the archive.";
                Sections.Clear();
                HasSections = false;
                SavedAtText = "Unknown saved time";
                ResetVocabularyPanel("No vocabulary catalog entry could be loaded because the article was not found.");
                CopyButton.IsEnabled = false;
                PrintButton.IsEnabled = false;
                RenderArticle(entry);
                return;
            }

            ArticleTitle = entry.DisplayTitle;
            Subtitle = "Reader-focused view of the saved article.";
            SavedAtText = entry.CapturedAt is null
                ? "Saved time unavailable"
                : $"Saved {entry.CapturedAt.Value.LocalDateTime:yyyy-MM-dd HH:mm}";

            var parsed = ParseHtmlSections(entry.RawContent, entry.DisplayTitle);
            Sections.Clear();
            foreach (var section in parsed)
            {
                Sections.Add(section);
            }

            HasSections = Sections.Count > 0;
            IntroText = HasSections
                ? "Use this view for long-form reading. Sections are rendered with wider spacing and calmer typography."
                : "No readable sections were found in the saved markup, so the article is shown as a single flow of text.";
            await LoadVocabularyAsync(entry);
            CopyButton.IsEnabled = true;
            PrintButton.IsEnabled = true;
            RenderArticle(entry);
        }
        catch (Exception ex)
        {
            _currentEntry = null;
            ArticleTitle = "Could not open article";
            Subtitle = ex.Message;
            IntroText = "Go back to the saved articles list and try again.";
            Sections.Clear();
            HasSections = false;
            SavedAtText = string.Empty;
            ResetVocabularyPanel($"Vocabulary unavailable: {ex.Message}");
            CopyButton.IsEnabled = false;
            PrintButton.IsEnabled = false;
            RenderArticle(null);
        }
    }

    private async Task InitializeArticleWebViewAsync()
    {
        if (_articleWebViewReady)
        {
            return;
        }

        await ArticleWebView.EnsureCoreWebView2Async();
        if (ArticleWebView.CoreWebView2 is not null)
        {
            ArticleWebView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            ArticleWebView.CoreWebView2.Settings.IsStatusBarEnabled = false;
        }

        _articleWebViewReady = true;
    }

    private void RenderArticle(ArticleArchiveEntry? entry)
    {
        if (!_articleWebViewReady)
        {
            return;
        }

        ArticleWebView.NavigateToString(WebViewHtmlBuilder.BuildArticleHtml(entry));
    }

    private async Task LoadVocabularyAsync(ArticleArchiveEntry? article)
    {
        if (article is null)
        {
            ResetVocabularyPanel("No vocabulary catalog entry is available for the missing article.");
            return;
        }

        VocabularyFilePath = _vocabularyStore.GetFilePath();
        ClearVocabularyForm();

        try
        {
            var document = await _vocabularyStore.LoadAsync(article.Id);
            VocabularyReferenceTitle = string.IsNullOrWhiteSpace(document?.ArticleTitle)
                ? article.DisplayTitle
                : document!.ArticleTitle;
            _vocabularyEntries.Clear();

            if (document?.Entries is not null)
            {
                foreach (var vocabularyEntry in document.Entries)
                {
                    _vocabularyEntries.Add(vocabularyEntry);
                }
            }

            UpdateVocabularyPanelState(_vocabularyEntries.Count == 0
                ? "No vocabulary catalog entry exists yet. Use Add / Update or Open file to create one."
                : $"Loaded {_vocabularyEntries.Count} vocabulary item{(_vocabularyEntries.Count == 1 ? string.Empty : "s")}.");
        }
        catch (Exception ex)
        {
            _vocabularyEntries.Clear();
            UpdateVocabularyPanelState($"Could not load the vocabulary catalog: {ex.Message}");
        }
    }

    private void ResetVocabularyPanel(string statusText = "No vocabulary loaded yet.")
    {
        _vocabularyEntries.Clear();
        VocabularyFilePath = string.Empty;
        VocabularyReferenceTitle = string.Empty;
        UpdateVocabularyPanelState(statusText);
        ClearVocabularyForm();
    }

    private void UpdateVocabularyPanelState(string statusText)
    {
        VocabularyStatusText = statusText;
        VocabularyEmptyTextBlock.Visibility = _vocabularyEntries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        VocabularyListBox.Visibility = _vocabularyEntries.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        SaveVocabularyButton.IsEnabled = _currentEntry is not null;
        ClearVocabularyButton.IsEnabled = true;
        DeleteVocabularyButton.IsEnabled = VocabularyListBox.SelectedItem is ArticleVocabularyEntry;
    }

    private void ClearVocabularyForm()
    {
        _suppressVocabularySelectionChanged = true;
        try
        {
            VocabularyListBox.SelectedItem = null;
            VocabularyEnglishTextBox.Text = string.Empty;
            VocabularyHebrewTextBox.Text = string.Empty;
        }
        finally
        {
            _suppressVocabularySelectionChanged = false;
        }
    }

    private void PopulateVocabularyForm(ArticleVocabularyEntry entry)
    {
        VocabularyEnglishTextBox.Text = entry.EnglishTerm;
        VocabularyHebrewTextBox.Text = entry.HebrewTranslation;
    }

    private static string NormalizeVocabularyText(string? value)
        => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();

    private bool TryBuildVocabularyEntry(out ArticleVocabularyEntry entry, out string errorMessage)
    {
        entry = new ArticleVocabularyEntry();
        errorMessage = string.Empty;

        var englishTerm = NormalizeVocabularyText(VocabularyEnglishTextBox.Text);
        var hebrewTranslation = NormalizeVocabularyText(VocabularyHebrewTextBox.Text);

        if (string.IsNullOrWhiteSpace(englishTerm))
        {
            errorMessage = "Enter the English term first.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(hebrewTranslation))
        {
            errorMessage = "Enter the Hebrew translation first.";
            return false;
        }

        entry = new ArticleVocabularyEntry
        {
            EnglishTerm = englishTerm,
            HebrewTranslation = hebrewTranslation
        };
        return true;
    }

    private async Task PersistVocabularyAsync()
    {
        if (_currentEntry is null)
        {
            return;
        }

        for (var i = 0; i < _vocabularyEntries.Count; i++)
        {
            _vocabularyEntries[i].Order = i + 1;
        }

        await _vocabularyStore.SaveAsync(_currentEntry, _vocabularyEntries.ToList());
    }

    private async Task SaveVocabularyAsync()
    {
        if (_currentEntry is null)
        {
            VocabularyStatusText = "Load an article before saving vocabulary.";
            return;
        }

        if (!TryBuildVocabularyEntry(out var entry, out var errorMessage))
        {
            VocabularyStatusText = errorMessage;
            return;
        }

        var selectedEntry = VocabularyListBox.SelectedItem as ArticleVocabularyEntry;
        if (selectedEntry is null)
        {
            var existingEntry = _vocabularyEntries.FirstOrDefault(item =>
                string.Equals(item.EnglishTerm, entry.EnglishTerm, StringComparison.OrdinalIgnoreCase));

            if (existingEntry is null)
            {
                entry.Order = _vocabularyEntries.Count + 1;
                _vocabularyEntries.Add(entry);
            }
            else
            {
                existingEntry.EnglishTerm = entry.EnglishTerm;
                existingEntry.HebrewTranslation = entry.HebrewTranslation;
            }
        }
        else
        {
            selectedEntry.EnglishTerm = entry.EnglishTerm;
            selectedEntry.HebrewTranslation = entry.HebrewTranslation;
        }

        await PersistVocabularyAsync();
        ClearVocabularyForm();
        UpdateVocabularyPanelState($"Saved {_vocabularyEntries.Count} vocabulary item{(_vocabularyEntries.Count == 1 ? string.Empty : "s")}.");
    }

    private async Task DeleteSelectedVocabularyAsync()
    {
        var selectedEntry = VocabularyListBox.SelectedItem as ArticleVocabularyEntry;
        if (selectedEntry is null)
        {
            VocabularyStatusText = "Select a vocabulary item first.";
            return;
        }

        var index = _vocabularyEntries.IndexOf(selectedEntry);
        if (index < 0)
        {
            VocabularyStatusText = "The selected vocabulary item could not be found.";
            return;
        }

        _vocabularyEntries.RemoveAt(index);
        await PersistVocabularyAsync();
        ClearVocabularyForm();
        UpdateVocabularyPanelState(_vocabularyEntries.Count == 0
            ? "The vocabulary list is now empty."
            : $"Deleted the vocabulary item. {_vocabularyEntries.Count} item{(_vocabularyEntries.Count == 1 ? string.Empty : "s")} remain.");
    }

    private async Task OpenVocabularyFileAsync()
    {
        if (_currentEntry is null)
        {
            VocabularyStatusText = "Load an article before opening the vocabulary catalog.";
            return;
        }

        await _vocabularyStore.EnsureExistsAsync(_currentEntry);
        var filePath = _vocabularyStore.GetFilePath();

        Process.Start(new ProcessStartInfo
        {
            FileName = filePath,
            UseShellExecute = true
        });

        VocabularyStatusText = $"Opened {Path.GetFileName(filePath)} for manual editing.";
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (NavigationService?.CanGoBack == true)
        {
            NavigationService.GoBack();
            return;
        }

        NavigationService?.Navigate(new ArticleLinksPage());
    }

    private void PrintButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEntry is null)
        {
            MessageBox.Show("The current article could not be loaded for printing.", "Print article", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
        {
            return;
        }

        var document = BuildPrintDocument(dialog);
        var paginator = ((IDocumentPaginatorSource)document).DocumentPaginator;
        dialog.PrintDocument(paginator, ArticleTitle);
    }

    private void CopyButton_Click(object sender, RoutedEventArgs e)
    {
        if (_currentEntry is null)
        {
            MessageBox.Show("The current article could not be loaded for copying.", "Copy article", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var text = BuildCopyText();
        if (string.IsNullOrWhiteSpace(text))
        {
            MessageBox.Show("There was no readable article content to copy.", "Copy article", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        Clipboard.SetText(text);
    }

    private async void SaveVocabularyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await SaveVocabularyAsync();
        }
        catch (Exception ex)
        {
            VocabularyStatusText = $"Could not save vocabulary: {ex.Message}";
        }
    }

    private async void DeleteVocabularyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await DeleteSelectedVocabularyAsync();
        }
        catch (Exception ex)
        {
            VocabularyStatusText = $"Could not delete vocabulary: {ex.Message}";
        }
    }

    private void ClearVocabularyButton_Click(object sender, RoutedEventArgs e)
    {
        ClearVocabularyForm();
        VocabularyStatusText = "Vocabulary form cleared.";
        DeleteVocabularyButton.IsEnabled = false;
    }

    private async void ReloadVocabularyButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await LoadVocabularyAsync(_currentEntry);
        }
        catch (Exception ex)
        {
            VocabularyStatusText = $"Could not reload vocabulary: {ex.Message}";
        }
    }

    private async void OpenVocabularyFileButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            await OpenVocabularyFileAsync();
        }
        catch (Exception ex)
        {
            VocabularyStatusText = $"Could not open the vocabulary file: {ex.Message}";
        }
    }

    private void VocabularyListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressVocabularySelectionChanged)
        {
            return;
        }

        if (VocabularyListBox.SelectedItem is ArticleVocabularyEntry selectedEntry)
        {
            PopulateVocabularyForm(selectedEntry);
            DeleteVocabularyButton.IsEnabled = true;
            VocabularyStatusText = $"Selected \"{selectedEntry.EnglishTerm}\" for editing.";
            return;
        }

        DeleteVocabularyButton.IsEnabled = false;
    }

    private static IReadOnlyList<ArticleReaderSection> ParseSections(string rawMarkdown, string fallbackTitle)
    {
        var sections = new List<ArticleReaderSection>();
        var currentParagraphs = new List<string>();
        var paragraphBuffer = new StringBuilder();
        var currentHeading = string.Empty;
        var sawBodyContent = false;

        void FlushParagraph()
        {
            if (paragraphBuffer.Length == 0)
            {
                return;
            }

            var text = Normalize(paragraphBuffer.ToString());
            paragraphBuffer.Clear();

            if (!string.IsNullOrWhiteSpace(text))
            {
                currentParagraphs.Add(text);
                sawBodyContent = true;
            }
        }

        void FlushSection()
        {
            FlushParagraph();

            if (currentParagraphs.Count == 0)
            {
                return;
            }

            sections.Add(new ArticleReaderSection(currentHeading, currentParagraphs.ToList()));
            currentParagraphs.Clear();
        }

        foreach (var line in rawMarkdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            if (IsCommentOrSeparator(line))
            {
                continue;
            }

            if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                continue;
            }

            if (TryGetSectionHeading(line, out var heading))
            {
                if (!sawBodyContent && string.Equals(heading, fallbackTitle, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                FlushSection();
                currentHeading = heading;
                continue;
            }

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph();
                continue;
            }

            if (!sawBodyContent && currentParagraphs.Count == 0 && paragraphBuffer.Length == 0)
            {
                currentHeading = string.Empty;
            }

            if (paragraphBuffer.Length > 0)
            {
                paragraphBuffer.Append(' ');
            }

            paragraphBuffer.Append(line.Trim());
        }

        FlushSection();

        if (sections.Count == 0)
        {
            var fallbackBody = ExtractFallbackBody(rawMarkdown);
            if (!string.IsNullOrWhiteSpace(fallbackBody))
            {
                sections.Add(new ArticleReaderSection(string.Empty, new[] { fallbackBody }));
            }
            else if (!string.IsNullOrWhiteSpace(fallbackTitle))
            {
                sections.Add(new ArticleReaderSection(string.Empty, new[] { fallbackTitle }));
            }
        }

        return sections;
    }

    private static IReadOnlyList<ArticleReaderSection> ParseHtmlSections(string rawHtml, string fallbackTitle)
    {
        var parser = new HtmlParser();
        var document = parser.ParseDocument(rawHtml);
        var root = document.QuerySelector("article") ?? document.Body ?? document.DocumentElement;

        var sections = new List<ArticleReaderSection>();
        var currentParagraphs = new List<string>();
        var currentHeading = string.Empty;
        var sawBodyContent = false;

        foreach (var element in root.QuerySelectorAll("h1, h2, h3, h4, p, li, blockquote, pre"))
        {
            var tagName = element.TagName;
            var text = Normalize(element.TextContent);
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (IsHeading(tagName))
            {
                if (!sawBodyContent && string.Equals(text, fallbackTitle, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                FlushSection(sections, ref currentHeading, currentParagraphs);
                currentHeading = text;
                sawBodyContent = true;
                continue;
            }

            sawBodyContent = true;
            currentParagraphs.Add(tagName == "LI" ? "- " + text : text);
        }

        FlushSection(sections, ref currentHeading, currentParagraphs);

        if (sections.Count == 0)
        {
            var fallbackBody = Normalize(root.TextContent);
            if (!string.IsNullOrWhiteSpace(fallbackBody))
            {
                sections.Add(new ArticleReaderSection(string.Empty, new[] { fallbackBody }));
            }
            else if (!string.IsNullOrWhiteSpace(fallbackTitle))
            {
                sections.Add(new ArticleReaderSection(string.Empty, new[] { fallbackTitle }));
            }
        }

        return sections;
    }

    private static string ExtractFallbackBody(string rawMarkdown)
    {
        var lines = new List<string>();
        foreach (var line in rawMarkdown.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            if (IsCommentOrSeparator(line) || line.StartsWith("# ", StringComparison.Ordinal))
            {
                continue;
            }

            if (TryGetSectionHeading(line, out _))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(line))
            {
                lines.Add(line.Trim());
            }
        }

        return Normalize(string.Join(" ", lines));
    }

    private static bool TryGetSectionHeading(string line, out string heading)
    {
        if (!line.StartsWith("##", StringComparison.Ordinal))
        {
            heading = string.Empty;
            return false;
        }

        var trimmed = line.Trim();
        var hashCount = trimmed.TakeWhile(c => c == '#').Count();
        if (hashCount < 2 || hashCount > 4)
        {
            heading = string.Empty;
            return false;
        }

        heading = trimmed[hashCount..].Trim();
        return !string.IsNullOrWhiteSpace(heading);
    }

    private static bool IsCommentOrSeparator(string line)
    {
        var trimmed = line.Trim();
        return trimmed.StartsWith("<!--", StringComparison.Ordinal) || string.Equals(trimmed, "---", StringComparison.Ordinal);
    }

    private static bool IsHeading(string tagName)
    {
        return tagName is "H1" or "H2" or "H3" or "H4";
    }

    private static void FlushSection(List<ArticleReaderSection> sections, ref string currentHeading, List<string> currentParagraphs)
    {
        if (currentParagraphs.Count == 0)
        {
            return;
        }

        sections.Add(new ArticleReaderSection(currentHeading, currentParagraphs.ToList()));
        currentParagraphs.Clear();
    }

    private static string Normalize(string text)
    {
        return string.Join(" ", text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)).Trim();
    }

    private FlowDocument BuildPrintDocument(PrintDialog dialog)
    {
        var printableWidth = dialog.PrintableAreaWidth > 0 ? dialog.PrintableAreaWidth : 816;
        var printableHeight = dialog.PrintableAreaHeight > 0 ? dialog.PrintableAreaHeight : 1056;

        var document = new FlowDocument
        {
            PageWidth = printableWidth,
            PageHeight = printableHeight,
            PagePadding = new Thickness(72),
            ColumnGap = 0,
            ColumnWidth = Math.Max(0, printableWidth - 144),
            FontFamily = new FontFamily("Georgia"),
            FontSize = 12.5,
            Foreground = Brushes.Black,
            Background = Brushes.White,
            IsOptimalParagraphEnabled = true,
            IsHyphenationEnabled = true
        };

        document.Blocks.Add(CreateTitleParagraph(ArticleTitle));
        document.Blocks.Add(CreateMetaParagraph());

        if (!string.IsNullOrWhiteSpace(IntroText))
        {
            document.Blocks.Add(new Paragraph(new Run(IntroText))
            {
                Margin = new Thickness(0, 0, 0, 18),
                FontStyle = FontStyles.Italic,
                Foreground = Brushes.DimGray,
                FontSize = 11.5
            });
        }

        foreach (var section in Sections)
        {
            if (!string.IsNullOrWhiteSpace(section.DisplayHeading))
            {
                document.Blocks.Add(new Paragraph(new Run(section.DisplayHeading))
                {
                    FontSize = 18,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 18, 0, 10),
                    KeepWithNext = true
                });
            }

            foreach (var paragraph in section.Paragraphs)
            {
                if (string.IsNullOrWhiteSpace(paragraph))
                {
                    continue;
                }

                document.Blocks.Add(new Paragraph(new Run(paragraph))
                {
                    Margin = new Thickness(0, 0, 0, 12),
                    FontSize = 14.5,
                    LineHeight = 22,
                    TextAlignment = TextAlignment.Left
                });
            }
        }

        return document;
    }

    private string BuildCopyText()
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(ArticleTitle))
        {
            builder.AppendLine(ArticleTitle.Trim());
            builder.AppendLine();
        }

        foreach (var section in Sections)
        {
            var heading = section.DisplayHeading?.Trim();
            if (!string.IsNullOrWhiteSpace(heading))
            {
                builder.AppendLine(heading);
                builder.AppendLine();
            }

            foreach (var paragraph in section.Paragraphs)
            {
                if (string.IsNullOrWhiteSpace(paragraph))
                {
                    continue;
                }

                builder.AppendLine(paragraph.Trim());
                builder.AppendLine();
            }
        }

        var copyText = builder.ToString().Trim();
        if (!string.IsNullOrWhiteSpace(copyText))
        {
            return copyText;
        }

        return string.IsNullOrWhiteSpace(_currentEntry?.RawContent)
            ? string.Empty
            : Normalize(_currentEntry.RawContent);
    }

    private Paragraph CreateTitleParagraph(string title)
    {
        return new Paragraph(new Run(title))
        {
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 8),
            TextAlignment = TextAlignment.Left,
            KeepWithNext = true
        };
    }

    private Paragraph CreateMetaParagraph()
    {
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 18),
            FontSize = 10.5,
            Foreground = Brushes.DimGray
        };

        paragraph.Inlines.Add(new Run(SavedAtText));

        return paragraph;
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}
