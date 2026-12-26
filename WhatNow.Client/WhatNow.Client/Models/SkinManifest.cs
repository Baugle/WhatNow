using System.Text.Json.Serialization;

namespace WhatNow.Client.Models;

/// <summary>
/// 皮肤文件夹下的 config.json 格式定义。
/// </summary>
public sealed class SkinManifest
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = "未命名皮肤";

    [JsonPropertyName("author")]
    public string Author { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0.0";

    [JsonPropertyName("canvasSize")]
    public int[] CanvasSize { get; set; } = [256, 256];

    [JsonPropertyName("defaultFps")]
    public int DefaultFps { get; set; } = 10;

    [JsonPropertyName("fallbackState")]
    public string FallbackState { get; set; } = "idle";

    [JsonPropertyName("states")]
    public Dictionary<string, SkinStateConfig> States { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonPropertyName("cardTheme")]
    public SkinCardTheme? CardTheme { get; set; }
}

public sealed class SkinStateConfig
{
    /// <summary>"gif" 或 "png_sequence"</summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "png_sequence";

    [JsonPropertyName("folder")]
    public string? Folder { get; set; }

    [JsonPropertyName("file")]
    public string? File { get; set; }

    [JsonPropertyName("fps")]
    public int Fps { get; set; }

    [JsonPropertyName("loop")]
    public bool Loop { get; set; } = true;
}

public sealed class SkinCardTheme
{
    [JsonPropertyName("backgroundColor")]
    public string? BackgroundColor { get; set; }

    [JsonPropertyName("borderColor")]
    public string? BorderColor { get; set; }

    [JsonPropertyName("accentColor")]
    public string? AccentColor { get; set; }

    [JsonPropertyName("textColor")]
    public string? TextColor { get; set; }

    [JsonPropertyName("secondaryTextColor")]
    public string? SecondaryTextColor { get; set; }

    [JsonPropertyName("cornerRadius")]
    public double? CornerRadius { get; set; }

    [JsonPropertyName("opacity")]
    public double? Opacity { get; set; }
}

/// <summary>
/// 已被客户端识别并校验通过的皮肤信息。
/// </summary>
public sealed record SkinInfo(string FolderPath, SkinManifest Manifest)
{
    public string Id => string.IsNullOrWhiteSpace(Manifest.Id)
        ? System.IO.Path.GetFileName(FolderPath)
        : Manifest.Id;

    public string DisplayName => string.IsNullOrWhiteSpace(Manifest.Name)
        ? Id
        : Manifest.Name;
}
