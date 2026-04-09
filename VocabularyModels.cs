using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace WpfWebScraping;

public sealed class ArticleVocabularyEntry : INotifyPropertyChanged
{
    private int _order;
    private string _englishTerm = string.Empty;
    private string _hebrewTranslation = string.Empty;
    private string _note = string.Empty;

    public int Order
    {
        get => _order;
        set => SetField(ref _order, value);
    }

    public string EnglishTerm
    {
        get => _englishTerm;
        set => SetField(ref _englishTerm, value ?? string.Empty);
    }

    public string HebrewTranslation
    {
        get => _hebrewTranslation;
        set => SetField(ref _hebrewTranslation, value ?? string.Empty);
    }

    public string Note
    {
        get => _note;
        set => SetField(ref _note, string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim());
    }

    public string DisplayOrder => Order > 0 ? Order.ToString(CultureInfo.InvariantCulture) : "0";

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        if (propertyName is nameof(Order))
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayOrder)));
        }

        return true;
    }
}

public sealed class ArticleVocabularyDocument
{
    public string ArticleId { get; set; } = string.Empty;

    public string ArticleTitle { get; set; } = string.Empty;

    public string? SourceUrl { get; set; }

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<ArticleVocabularyEntry> Entries { get; set; } = [];
}

public sealed class ArticleVocabularyCatalog
{
    public List<ArticleVocabularyDocument> Articles { get; set; } = [];
}
