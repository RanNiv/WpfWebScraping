using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WpfWebScraping;

public sealed class PlaywrightExecutionSettings
{
    public PlaywrightTargetSettings PlaywrightTarget { get; init; } = new();

    public IReadOnlyList<string> Instructions { get; init; } = Array.Empty<string>();

    public PlaywrightVocabularySettings Vocabulary { get; init; } = new();

    public static PlaywrightExecutionSettings Load(string? path = null)
    {
        var settingsPath = path ?? Path.Combine(AppContext.BaseDirectory, "PlaywrightSettings.json");
        if (!File.Exists(settingsPath))
        {
            return new PlaywrightExecutionSettings();
        }

        var json = File.ReadAllText(settingsPath);
        return JsonSerializer.Deserialize<PlaywrightExecutionSettings>(json, JsonOptions()) ?? new PlaywrightExecutionSettings();
    }

    private static JsonSerializerOptions JsonOptions()
    {
        return new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        };
    }
}

public sealed class PlaywrightTargetSettings
{
    public string Name { get; init; } = string.Empty;

    public PlaywrightContentSelectorSettings ContentSelector { get; init; } = new();
}

public sealed class PlaywrightContentSelectorSettings
{
    public string Tag { get; init; } = string.Empty;

    public string Class { get; init; } = string.Empty;

    public string? ToCssSelector()
    {
        var segments = new List<string>();

        if (!string.IsNullOrWhiteSpace(Tag))
        {
            segments.Add(Tag.Trim());
        }

        if (!string.IsNullOrWhiteSpace(Class))
        {
            segments.AddRange(Class.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(part => "." + part.TrimStart('.')));
        }

        return segments.Count == 0 ? null : string.Concat(segments);
    }
}

public sealed class PlaywrightVocabularySettings
{
    public bool Enabled { get; init; } = true;

    public int MaxWordsPerArticle { get; init; } = 5;

    public string Strategy { get; init; } = "per-article-key-terms";
}
