using System.Reflection;
using System.Text.Json;

namespace BackgroundEraserPro.Core.Localization;

public sealed record LanguageOption(string Code, string DisplayName, string NativeName);

public interface ILocalizationService
{
    IReadOnlyList<LanguageOption> SupportedLanguages { get; }
    string CurrentLanguage { get; }
    event EventHandler? LanguageChanged;
    void SetLanguage(string languageCode);
    string GetString(string key, string? fallback = null);
    string this[string key] { get; }
}

public sealed class LocalizationService : ILocalizationService
{
    private readonly Dictionary<string, Dictionary<string, string>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _english = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<LanguageOption> SupportedLanguages { get; } =
    [
        new("en", "English", "English"),
        new("bn", "Bengali", "বাংলা"),
        new("hi", "Hindi", "हिन्दी"),
        new("de", "German", "Deutsch"),
        new("fr", "French", "Français"),
        new("es", "Spanish", "Español")
    ];

    public string CurrentLanguage { get; private set; } = "en";
    public event EventHandler? LanguageChanged;

    public LocalizationService()
    {
        _english = LoadDictionary("en");
        _cache["en"] = _english;
    }

    public void SetLanguage(string languageCode)
    {
        var code = string.IsNullOrWhiteSpace(languageCode) ? "en" : languageCode.Trim().ToLowerInvariant();
        if (!SupportedLanguages.Any(l => l.Code == code))
            code = "en";

        if (!_cache.ContainsKey(code))
            _cache[code] = LoadDictionary(code);

        CurrentLanguage = code;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetString(string key, string? fallback = null)
    {
        if (_cache.TryGetValue(CurrentLanguage, out var dict) && dict.TryGetValue(key, out var value))
            return value;
        if (_english.TryGetValue(key, out var enVal))
            return enVal;
        return fallback ?? key;
    }

    public string this[string key] => GetString(key);

    private static Dictionary<string, string> LoadDictionary(string code)
    {
        var asm = Assembly.GetExecutingAssembly();
        var resourceName = $"BackgroundEraserPro.Core.Localization.Strings.{code}.json";
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var data = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            return data is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(data, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
