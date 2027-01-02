using System.IO;
using System.Text.Json;
using WhatNow.Client.Models;

namespace WhatNow.Client.Services;

/// <summary>
/// 负责在运行目录读写用户配置文件 config.json（兼容旧版 settings.json 自动迁移）。
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;
    private readonly string _legacySettingsPath;

    public SettingsService(string baseDirectory)
    {
        _configPath = Path.Combine(baseDirectory, "config.json");
        _legacySettingsPath = Path.Combine(baseDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        var pathToRead = File.Exists(_configPath)
            ? _configPath
            : File.Exists(_legacySettingsPath)
                ? _legacySettingsPath
                : null;

        if (pathToRead is null)
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(pathToRead);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Card ??= new CardSettings();
            settings.SelectedLanguage = string.IsNullOrWhiteSpace(settings.SelectedLanguage)
                ? LocalizationService.DefaultLanguageId
                : settings.SelectedLanguage;
            settings.PetScale = Math.Clamp(settings.PetScale, 0.5, 1.5);
            settings.Card.Width = Math.Clamp(settings.Card.Width, 260, 460);
            settings.Card.CornerRadius = Math.Clamp(settings.Card.CornerRadius, 0, 28);
            settings.Card.Opacity = Math.Clamp(settings.Card.Opacity, 0.4, 1.0);

            if (!File.Exists(_configPath) && File.Exists(_legacySettingsPath))
            {
                Save(settings);
            }

            return settings;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_configPath, json);
        }
        catch
        {
            // 保存失败时忽略异常，避免影响主程序退出
        }
    }
}
