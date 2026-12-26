using System.IO;
using System.Text.Json;
using WhatNow.Client.Models;

namespace WhatNow.Client.Services;

/// <summary>
/// 负责在运行目录读写用户设置 settings.json。
/// </summary>
public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsPath;

    public SettingsService(string baseDirectory)
    {
        _settingsPath = Path.Combine(baseDirectory, "settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(_settingsPath);
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            settings.Card ??= new CardSettings();
            settings.PetScale = Math.Clamp(settings.PetScale, 0.5, 1.5);
            settings.Card.Width = Math.Clamp(settings.Card.Width, 260, 460);
            settings.Card.CornerRadius = Math.Clamp(settings.Card.CornerRadius, 0, 28);
            settings.Card.Opacity = Math.Clamp(settings.Card.Opacity, 0.4, 1.0);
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
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // 保存失败时忽略异常，避免影响主程序退出
        }
    }
}
