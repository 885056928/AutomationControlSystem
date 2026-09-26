using System.Globalization;
using System.Windows;

namespace Language.Services;

public static class LanguageManager
{
    public const string Chinese = "zh-CN";
    public const string English = "en-US";

    private static readonly IReadOnlyDictionary<string, string> FallbackStrings =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Login_ErrorRequired"] = "请输入用户名和密码。",
            ["Login_ErrorInvalid"] = "用户名或密码不正确。",
            ["Login_ShowPassword"] = "显示密码",
            ["Login_HidePassword"] = "隐藏密码"
        };

    public static string CurrentLanguage { get; private set; } = Chinese;

    public static IReadOnlyList<LanguageOption> AvailableLanguages { get; } =
    [
        new LanguageOption(Chinese, "中文"),
        new LanguageOption(English, "EN")
    ];

    public static event EventHandler? LanguageChanged;

    public static void Initialize(string cultureName = Chinese)
    {
        SetLanguage(cultureName);
    }

    public static void SetLanguage(string cultureName)
    {
        if (AvailableLanguages.All(language => language.CultureName != cultureName))
        {
            throw new ArgumentException($"Unsupported language: {cultureName}", nameof(cultureName));
        }

        var application = Application.Current;
        if (application is not null)
        {
            ReplaceLanguageDictionary(application.Resources.MergedDictionaries, cultureName);
        }

        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        CurrentLanguage = cultureName;

        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    public static string GetString(string key)
    {
        if (Application.Current?.TryFindResource(key) is string localizedValue)
        {
            return localizedValue;
        }

        return FallbackStrings.TryGetValue(key, out var fallbackValue)
            ? fallbackValue
            : key;
    }

    private static void ReplaceLanguageDictionary(IList<ResourceDictionary> dictionaries, string cultureName)
    {
        var existingDictionary = dictionaries.FirstOrDefault(
            dictionary => dictionary.Source?.OriginalString.Contains("/Strings.", StringComparison.OrdinalIgnoreCase) == true);

        var languageDictionary = new ResourceDictionary
        {
            Source = new Uri(
                $"pack://application:,,,/Language;component/Resources/Strings.{cultureName}.xaml",
                UriKind.Absolute)
        };

        if (existingDictionary is null)
        {
            dictionaries.Add(languageDictionary);
            return;
        }

        var index = dictionaries.IndexOf(existingDictionary);
        dictionaries[index] = languageDictionary;
    }
}

public sealed record LanguageOption(string CultureName, string DisplayName);
