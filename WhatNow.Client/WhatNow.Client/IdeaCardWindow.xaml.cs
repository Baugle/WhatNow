using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using WhatNow.Client.Models;
using WhatNow.Client.Services;
using WhatNow.Feeds.Models;

namespace WhatNow.Client;

public partial class IdeaCardWindow : Window
{
    private static readonly Regex StarGainRegex = new(@"^(?<period>今日|本周|本月)\s*\+(?<count>[\d,]+)\s*星$", RegexOptions.Compiled);
    private static readonly Regex TotalStarsRegex = new(@"^总星\s*(?<count>[\d,]+)$", RegexOptions.Compiled);

    private static readonly PropertyInfo? AttributesProperty =
        typeof(IdeaItem).GetProperty("Attributes", BindingFlags.Public | BindingFlags.Instance);

    private static readonly Dictionary<string, string> GitHubLanguageColors = new(StringComparer.OrdinalIgnoreCase)
    {
        ["C#"] = "#178600",
        ["C++"] = "#F34B7D",
        ["C"] = "#555555",
        ["Python"] = "#3572A5",
        ["JavaScript"] = "#F1E05A",
        ["TypeScript"] = "#3178C6",
        ["Go"] = "#00ADD8",
        ["Rust"] = "#DEA584",
        ["Java"] = "#B07219",
        ["Kotlin"] = "#A97BFF",
        ["Swift"] = "#F05138",
        ["Shell"] = "#89E051",
        ["PowerShell"] = "#012456",
        ["HTML"] = "#E34C26",
        ["CSS"] = "#563D7C",
        ["SCSS"] = "#C6538C",
        ["Vue"] = "#41B883",
        ["Svelte"] = "#FF3E00",
        ["PHP"] = "#4F5D95",
        ["Ruby"] = "#701516",
        ["Dart"] = "#00B4AB",
        ["Lua"] = "#000080",
        ["R"] = "#198CE7",
        ["Zig"] = "#EC915C",
        ["Jupyter Notebook"] = "#DA5B0B",
        ["Dockerfile"] = "#384D54"
    };

    private readonly DispatcherTimer _autoCloseTimer;
    private IdeaItem? _currentItem;
    private CardSettings _cardSettings = new();
    private LocalizationService? _loc;

    private Brush _tagBadgeBackground = TryCreateBrush("#33FFFFFF", "#33FFFFFF");
    private Brush _tagBadgeForeground = TryCreateBrush("#E5E7EB", "#E5E7EB");

    public event Action? NextRequested;
    public event Action? LinkOpened;
    public event Action? CardClosed;

    public IdeaCardWindow()
    {
        InitializeComponent();

        _autoCloseTimer = new DispatcherTimer();
        _autoCloseTimer.Tick += (_, _) =>
        {
            _autoCloseTimer.Stop();
            HideCard();
        };
    }

    public void SetLocalization(LocalizationService localizationService)
    {
        _loc = localizationService;
        ApplyLocalization();
    }

    public void ApplyLocalization()
    {
        if (_loc is null)
            return;

        Title = _loc.Get("card.windowTitle");
        NextButton.Content = _loc.Get("card.next");
        OpenButton.Content = _loc.Get("card.openLink");

        if (_currentItem is not null && IsVisible)
        {
            RenderCurrentIdea(_currentItem);
        }
    }

    public void ApplyAppearance(CardSettings settings, SkinCardTheme? skinTheme)
    {
        _cardSettings = settings;
        Width = Math.Clamp(settings.Width, 260, 460);

        var bg = settings.BackgroundColor;
        var border = settings.BorderColor;
        var accent = settings.AccentColor;
        var text = settings.TextColor;
        var secondaryText = settings.SecondaryTextColor;
        var radius = settings.CornerRadius;
        var opacity = settings.Opacity;

        var isLight = string.Equals(settings.ThemePreset, "light", StringComparison.OrdinalIgnoreCase);
        if (isLight)
        {
            bg = "#F5FFFFFF";
            border = "#22000000";
            accent = "#2563EB";
            text = "#111827";
            secondaryText = "#4B5563";
            _tagBadgeBackground = TryCreateBrush("#14000000", "#14000000");
            _tagBadgeForeground = TryCreateBrush("#374151", "#374151");
        }
        else
        {
            _tagBadgeBackground = TryCreateBrush("#2EFFFFFF", "#2EFFFFFF");
            _tagBadgeForeground = TryCreateBrush("#E5E7EB", "#E5E7EB");

            if (string.Equals(settings.ThemePreset, "skin", StringComparison.OrdinalIgnoreCase) && skinTheme is not null)
            {
                bg = skinTheme.BackgroundColor ?? bg;
                border = skinTheme.BorderColor ?? border;
                accent = skinTheme.AccentColor ?? accent;
                text = skinTheme.TextColor ?? text;
                secondaryText = skinTheme.SecondaryTextColor ?? secondaryText;
                radius = skinTheme.CornerRadius ?? radius;
                opacity = skinTheme.Opacity ?? opacity;
            }
        }

        CardBorder.Background = TryCreateBrush(bg, "#F21F242D");
        CardBorder.BorderBrush = TryCreateBrush(border, "#44FFFFFF");
        CardBorder.CornerRadius = new CornerRadius(Math.Clamp(radius, 0, 28));
        CardBorder.Opacity = Math.Clamp(opacity, 0.4, 1.0);

        var accentBrush = TryCreateBrush(accent, "#3B82F6");
        var textBrush = TryCreateBrush(text, "#FFFFFF");
        var secondaryBrush = TryCreateBrush(secondaryText, "#D1D5DB");

        SourceBadge.Background = accentBrush;
        OpenButton.Background = accentBrush;
        TagBadge.Background = _tagBadgeBackground;
        TagText.Foreground = _tagBadgeForeground;
        TitleText.Foreground = textBrush;
        SummaryText.Foreground = secondaryBrush;
        CloseButton.Foreground = secondaryBrush;

        SourceBadge.Visibility = settings.ShowSourceBadge ? Visibility.Visible : Visibility.Collapsed;
        SummaryText.Visibility = settings.ShowSummary ? Visibility.Visible : Visibility.Collapsed;
    }

    public void ShowIdea(IdeaItem item, double anchorLeft, double anchorTop, double anchorWidth)
    {
        _currentItem = item;
        _autoCloseTimer.Stop();

        RenderCurrentIdea(item);
        PositionCard(anchorLeft, anchorTop, anchorWidth);

        Topmost = true;
        Show();
        Activate();

        if (_cardSettings.AutoCloseSeconds > 0)
        {
            _autoCloseTimer.Interval = TimeSpan.FromSeconds(_cardSettings.AutoCloseSeconds);
            _autoCloseTimer.Start();
        }
    }

    private void RenderCurrentIdea(IdeaItem item)
    {
        SourceText.Text = item.Source.ToUpperInvariant();
        var defaultTag = _loc?.Get("card.defaultTag") ?? "推荐";
        TagText.Text = string.IsNullOrWhiteSpace(item.Tag) ? defaultTag : item.Tag;
        TagBadge.Visibility = _cardSettings.ShowTag && !string.IsNullOrWhiteSpace(item.Tag)
            ? Visibility.Visible
            : Visibility.Collapsed;

        var attributes = ReadAttributes(item);
        List<BadgeVisual> badges;
        string cleanSummary;

        if (attributes.Count > 0)
        {
            badges = BuildBadgesFromStructuredAttributes(item.Source, attributes);
            cleanSummary = item.Summary;
        }
        else if (string.Equals(item.Source, "github", StringComparison.OrdinalIgnoreCase))
        {
            (badges, cleanSummary) = ParseGitHubFallbackFromSummary(item.Summary);
        }
        else
        {
            badges = [];
            cleanSummary = item.Summary;
        }

        RenderBadges(badges);

        TitleText.Text = item.Title;
        SummaryText.Text = cleanSummary;
        SummaryText.Visibility = _cardSettings.ShowSummary && !string.IsNullOrWhiteSpace(cleanSummary)
            ? Visibility.Visible
            : Visibility.Collapsed;

        OpenButton.IsEnabled = !string.IsNullOrWhiteSpace(item.Url);
    }

    private string LocalizePeriodLabel(string rawPeriod) => rawPeriod switch
    {
        "本周" or "weekly" or "week" => _loc?.Get("card.badge.period.weekly") ?? "本周",
        "本月" or "monthly" or "month" => _loc?.Get("card.badge.period.monthly") ?? "本月",
        _ => _loc?.Get("card.badge.period.daily") ?? "今日"
    };

    private string FormatPeriodStarsBadge(string rawPeriod, long periodStars)
    {
        var label = LocalizePeriodLabel(rawPeriod);
        return _loc is not null
            ? _loc.Format("card.badge.periodStars", label, periodStars)
            : $"{label} +{periodStars:N0} 星";
    }

    private string FormatTotalStarsBadge(long totalStars)
    {
        return _loc is not null
            ? _loc.Format("card.badge.totalStars", totalStars)
            : $"总星 {totalStars:N0}";
    }

    private static Dictionary<string, string> ReadAttributes(IdeaItem item)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (AttributesProperty?.GetValue(item) is not IEnumerable enumerable)
            return result;

        foreach (var entry in enumerable)
        {
            if (entry is KeyValuePair<string, string> kv && !string.IsNullOrWhiteSpace(kv.Value))
            {
                result[kv.Key] = kv.Value;
            }
            else if (entry is DictionaryEntry de &&
                     de.Key is string key &&
                     de.Value is string val &&
                     !string.IsNullOrWhiteSpace(val))
            {
                result[key] = val;
            }
        }

        return result;
    }

    private List<BadgeVisual> BuildBadgesFromStructuredAttributes(string source, Dictionary<string, string> attrs)
    {
        var badges = new List<BadgeVisual>();

        if (string.Equals(source, "github", StringComparison.OrdinalIgnoreCase))
        {
            var periodRaw = attrs.GetValueOrDefault("periodLabel") ?? "今日";
            if (attrs.TryGetValue("periodStars", out var periodStarsRaw) && TryParseLong(periodStarsRaw, out var periodStars))
            {
                var bgHex = GetPeriodStarHeatColor(periodRaw, periodStars);
                badges.Add(CreateColoredBadge(FormatPeriodStarsBadge(periodRaw, periodStars), bgHex));
            }

            if (attrs.TryGetValue("totalStars", out var totalStarsRaw) && TryParseLong(totalStarsRaw, out var totalStars))
            {
                var bgHex = GetTotalStarColor(totalStars);
                badges.Add(CreateColoredBadge(FormatTotalStarsBadge(totalStars), bgHex));
            }

            if (attrs.TryGetValue("language", out var language) && !string.IsNullOrWhiteSpace(language))
            {
                badges.Add(CreateLanguageBadge(language));
            }

            return badges;
        }

        if (string.Equals(source, "steam", StringComparison.OrdinalIgnoreCase))
        {
            if (attrs.TryGetValue("discountPercent", out var discountRaw) && TryParseLong(discountRaw, out var discount))
            {
                badges.Add(CreateColoredBadge($"-{discount}%", discount >= 70 ? "#EF4444" : discount >= 50 ? "#F59E0B" : "#10B981"));
            }

            if (attrs.TryGetValue("finalPrice", out var price) && !string.IsNullOrWhiteSpace(price))
            {
                badges.Add(new BadgeVisual(price, _tagBadgeBackground, _tagBadgeForeground));
            }

            return badges;
        }

        return badges;
    }

    private (List<BadgeVisual> Badges, string Description) ParseGitHubFallbackFromSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
            return ([], string.Empty);

        var parts = summary
            .Split(" · ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var badges = new List<BadgeVisual>();
        var index = 0;

        if (index < parts.Length)
        {
            var match = StarGainRegex.Match(parts[index]);
            if (match.Success && TryParseLong(match.Groups["count"].Value, out var periodStars))
            {
                var periodRaw = match.Groups["period"].Value;
                badges.Add(CreateColoredBadge(FormatPeriodStarsBadge(periodRaw, periodStars), GetPeriodStarHeatColor(periodRaw, periodStars)));
                index++;
            }
        }

        if (index < parts.Length)
        {
            var match = TotalStarsRegex.Match(parts[index]);
            if (match.Success && TryParseLong(match.Groups["count"].Value, out var totalStars))
            {
                badges.Add(CreateColoredBadge(FormatTotalStarsBadge(totalStars), GetTotalStarColor(totalStars)));
                index++;
            }
        }

        if (badges.Count > 0 && index < parts.Length)
        {
            var candidate = parts[index];
            var hasMoreDescription = index + 1 < parts.Length;
            if ((hasMoreDescription && candidate.Length <= 24) ||
                (!hasMoreDescription && candidate.Length <= 20 && !candidate.Contains('。')))
            {
                badges.Add(CreateLanguageBadge(candidate));
                index++;
            }
        }

        var description = index < parts.Length
            ? string.Join(" · ", parts.Skip(index))
            : string.Empty;

        return (badges, description);
    }

    private void RenderBadges(IReadOnlyList<BadgeVisual> badges)
    {
        while (BadgesPanel.Children.Count > 2)
        {
            BadgesPanel.Children.RemoveAt(2);
        }

        foreach (var item in badges)
        {
            var badge = new Border
            {
                Background = item.Background,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(0, 0, 6, 4),
                Child = new TextBlock
                {
                    Text = item.Text,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = item.Foreground
                }
            };

            BadgesPanel.Children.Add(badge);
        }
    }

    private BadgeVisual CreateLanguageBadge(string language)
    {
        if (GitHubLanguageColors.TryGetValue(language.Trim(), out var hex))
            return CreateColoredBadge(language, hex);

        return new BadgeVisual(language, _tagBadgeBackground, _tagBadgeForeground);
    }

    private static BadgeVisual CreateColoredBadge(string text, string backgroundHex)
    {
        var bgColor = (Color)ColorConverter.ConvertFromString(backgroundHex);
        var luminance = (0.299 * bgColor.R + 0.587 * bgColor.G + 0.114 * bgColor.B) / 255.0;
        var fgBrush = luminance > 0.65 ? Brushes.Black : Brushes.White;
        return new BadgeVisual(text, new SolidColorBrush(bgColor), fgBrush);
    }

    private static string GetPeriodStarHeatColor(string periodLabel, long stars)
    {
        var (warm, hot, fire) = periodLabel switch
        {
            "本周" or "weekly" or "week" => (500L, 2000L, 5000L),
            "本月" or "monthly" or "month" => (1500L, 5000L, 15000L),
            _ => (100L, 500L, 1500L)
        };

        if (stars >= fire) return "#EF4444";
        if (stars >= hot) return "#F59E0B";
        if (stars >= warm) return "#10B981";
        return "#3B82F6";
    }

    private static string GetTotalStarColor(long totalStars)
    {
        if (totalStars >= 50_000) return "#E11D48";
        if (totalStars >= 10_000) return "#D97706";
        if (totalStars >= 1_000) return "#6366F1";
        return "#64748B";
    }

    private static bool TryParseLong(string text, out long value)
    {
        var digits = new string(text.Where(char.IsDigit).ToArray());
        return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private void PositionCard(double anchorLeft, double anchorTop, double anchorWidth)
    {
        var workArea = SystemParameters.WorkArea;

        switch (_cardSettings.PositionMode)
        {
            case CardPositionMode.BottomRight:
                Left = workArea.Right - Width - 20;
                Top = workArea.Bottom - 230;
                break;

            case CardPositionMode.NearCursor:
                if (GetCursorPos(out var pt))
                {
                    Left = Math.Clamp(pt.X + 12, workArea.Left + 10, workArea.Right - Width - 10);
                    Top = Math.Clamp(pt.Y - 120, workArea.Top + 10, workArea.Bottom - 220);
                }
                else
                {
                    Left = workArea.Right - Width - 20;
                    Top = workArea.Bottom - 230;
                }
                break;

            default:
                var preferredLeft = anchorLeft - Width - 8;
                Left = preferredLeft >= workArea.Left
                    ? preferredLeft
                    : Math.Min(anchorLeft + anchorWidth + 8, workArea.Right - Width);
                Top = Math.Clamp(anchorTop - 20, workArea.Top + 10, workArea.Bottom - 220);
                break;
        }
    }

    private void HideCard()
    {
        _autoCloseTimer.Stop();
        Hide();
        CardClosed?.Invoke();
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        NextRequested?.Invoke();
    }

    private void OnOpenLinkClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_currentItem?.Url))
            return;

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _currentItem.Url,
                UseShellExecute = true
            });
            LinkOpened?.Invoke();
        }
        catch
        {
            var msg = _loc?.Get("card.openLinkError") ?? "无法打开链接，请检查链接格式。";
            MessageBox.Show(msg, "WhatNow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        HideCard();
    }

    private static Brush TryCreateBrush(string? hex, string fallbackHex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex) is Color color)
                return new SolidColorBrush(color);
        }
        catch
        {
            // 格式异常时使用默认色
        }

        return new SolidColorBrush((Color)ColorConverter.ConvertFromString(fallbackHex));
    }

    private sealed record BadgeVisual(string Text, Brush Background, Brush Foreground);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);
}
