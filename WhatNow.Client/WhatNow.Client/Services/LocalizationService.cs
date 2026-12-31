using System.IO;
using System.Text.Json;

namespace WhatNow.Client.Services;

public sealed record LanguageInfo(string Id, string DisplayName, string FilePath);

/// <summary>
/// 轻量高性能 JSON 多语言服务：扫描运行目录 Language/*.json，直接基于 UTF-8 JsonSerializer 读取，
/// 以 Chinese_Simple 作为兜底语言，避免缺键导致界面空白。
/// </summary>
public sealed class LocalizationService
{
    public const string DefaultLanguageId = "Chinese_Simple";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private Dictionary<string, string> _fallback = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string> _current = new(StringComparer.OrdinalIgnoreCase);

    public string LanguagesDirectory { get; }
    public string CurrentLanguageId { get; private set; } = DefaultLanguageId;

    public event Action? LanguageChanged;

    public LocalizationService(string languagesDirectory)
    {
        LanguagesDirectory = languagesDirectory;
        if (!Directory.Exists(LanguagesDirectory))
        {
            Directory.CreateDirectory(LanguagesDirectory);
        }

        _fallback = LoadDictionary(Path.Combine(LanguagesDirectory, $"{DefaultLanguageId}.json"));
        _current = _fallback;
    }

    public IReadOnlyList<LanguageInfo> DiscoverLanguages()
    {
        var result = new List<LanguageInfo>();
        if (!Directory.Exists(LanguagesDirectory))
            return result;

        foreach (var file in Directory.GetFiles(LanguagesDirectory, "*.json"))
        {
            var id = Path.GetFileNameWithoutExtension(file);
            if (string.IsNullOrWhiteSpace(id))
                continue;

            var dict = LoadDictionary(file);
            if (dict.Count == 0)
                continue;

            var displayName = dict.TryGetValue("_languageName", out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : id;

            result.Add(new LanguageInfo(id, displayName, file));
        }

        return result.OrderBy(l => l.DisplayName, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void ApplyLanguage(string? languageId)
    {
        var targetId = string.IsNullOrWhiteSpace(languageId) ? DefaultLanguageId : languageId;
        var filePath = Path.Combine(LanguagesDirectory, $"{targetId}.json");

        if (!File.Exists(filePath))
        {
            var discovered = DiscoverLanguages();
            var fallbackInfo = discovered.FirstOrDefault(l =>
                                   string.Equals(l.Id, DefaultLanguageId, StringComparison.OrdinalIgnoreCase))
                               ?? discovered.FirstOrDefault();

            if (fallbackInfo is not null)
            {
                targetId = fallbackInfo.Id;
                filePath = fallbackInfo.FilePath;
            }
        }

        var loaded = LoadDictionary(filePath);
        _current = loaded.Count > 0 ? loaded : _fallback;
        CurrentLanguageId = targetId;
        LanguageChanged?.Invoke();
    }

    public string Get(string key, string? defaultValue = null)
    {
        if (_current.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
            return value;

        if (_fallback.TryGetValue(key, out var fbValue) && !string.IsNullOrEmpty(fbValue))
            return fbValue;

        return defaultValue ?? key;
    }

    public string Format(string key, params object[] args)
    {
        var template = Get(key);
        try
        {
            return string.Format(template, args);
        }
        catch
        {
            return template;
        }
    }

    private static Dictionary<string, string> LoadDictionary(string filePath)
    {
        if (!File.Exists(filePath))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var stream = File.OpenRead(filePath);
            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(stream, JsonOptions);
            return raw is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(raw, StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }
}
