using System.Text.Json.Serialization;

namespace WhatNow.Client.Models;

/// <summary>
/// 桌宠常规显示模式。无论选择哪种，长时间不操作触发新讯息时都会强制置顶到最前端。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PetDisplayMode
{
    /// <summary>仅在桌面显示（切到其他软件时自动隐藏）</summary>
    DesktopOnly,

    /// <summary>在任何页面上显示（始终置顶悬浮）</summary>
    AlwaysOnTop,

    /// <summary>仅在长时间不操作时显示最新讯息（平时隐藏）</summary>
    IdleOnly
}

/// <summary>
/// 弹出卡片出现位置模式。
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum CardPositionMode
{
    /// <summary>自动贴靠在桌宠左侧或右侧</summary>
    NearPet,

    /// <summary>固定在屏幕右下角</summary>
    BottomRight,

    /// <summary>跟随鼠标附近</summary>
    NearCursor
}

/// <summary>
/// 用户持久化设置（保存在运行目录 config.json）。
/// </summary>
public sealed class AppSettings
{
    public string SelectedLanguage { get; set; } = "Chinese_Simple";

    public string SelectedSkinId { get; set; } = "default";

    public PetDisplayMode DisplayMode { get; set; } = PetDisplayMode.AlwaysOnTop;

    public double PetScale { get; set; } = 1.0;

    public double? PetLeft { get; set; }

    public double? PetTop { get; set; }

    public int IdleMinutes { get; set; } = 5;

    public int SameWindowMinutes { get; set; } = 10;

    public int CooldownMinutes { get; set; } = 15;

    public CardSettings Card { get; set; } = new();
}

/// <summary>
/// 弹出卡片的外观与行为自定义设置。
/// </summary>
public sealed class CardSettings
{
    /// <summary>主题预设："skin"（跟随皮肤） | "dark"（深色磨砂） | "light"（浅色简约）</summary>
    public string ThemePreset { get; set; } = "skin";

    public string BackgroundColor { get; set; } = "#F21F242D";

    public string BorderColor { get; set; } = "#44FFFFFF";

    public string AccentColor { get; set; } = "#3B82F6";

    public string TextColor { get; set; } = "#FFFFFF";

    public string SecondaryTextColor { get; set; } = "#D1D5DB";

    public double Width { get; set; } = 320;

    public double CornerRadius { get; set; } = 14;

    public double Opacity { get; set; } = 0.96;

    public bool ShowSourceBadge { get; set; } = true;

    public bool ShowTag { get; set; } = true;

    public bool ShowSummary { get; set; } = true;

    public CardPositionMode PositionMode { get; set; } = CardPositionMode.NearPet;

    /// <summary>自动关闭秒数，0 表示不自动关闭。</summary>
    public int AutoCloseSeconds { get; set; } = 0;
}
