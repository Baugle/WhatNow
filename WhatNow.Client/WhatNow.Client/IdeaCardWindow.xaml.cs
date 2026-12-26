using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using WhatNow.Client.Models;
using WhatNow.Feeds.Models;

namespace WhatNow.Client;

public partial class IdeaCardWindow : Window
{
    private readonly DispatcherTimer _autoCloseTimer;
    private IdeaItem? _currentItem;
    private CardSettings _cardSettings = new();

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

    public void ApplyAppearance(CardSettings settings, SkinCardTheme? skinTheme)
    {
        _cardSettings = settings;
        Width = Math.Clamp(settings.Width, 260, 460);

        // 根据预设决定最终色值
        var bg = settings.BackgroundColor;
        var border = settings.BorderColor;
        var accent = settings.AccentColor;
        var text = settings.TextColor;
        var secondaryText = settings.SecondaryTextColor;
        var radius = settings.CornerRadius;
        var opacity = settings.Opacity;

        if (string.Equals(settings.ThemePreset, "light", StringComparison.OrdinalIgnoreCase))
        {
            bg = "#F5FFFFFF";
            border = "#22000000";
            accent = "#2563EB";
            text = "#111827";
            secondaryText = "#4B5563";
        }
        else if (string.Equals(settings.ThemePreset, "skin", StringComparison.OrdinalIgnoreCase) && skinTheme is not null)
        {
            bg = skinTheme.BackgroundColor ?? bg;
            border = skinTheme.BorderColor ?? border;
            accent = skinTheme.AccentColor ?? accent;
            text = skinTheme.TextColor ?? text;
            secondaryText = skinTheme.SecondaryTextColor ?? secondaryText;
            radius = skinTheme.CornerRadius ?? radius;
            opacity = skinTheme.Opacity ?? opacity;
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

        SourceText.Text = item.Source.ToUpperInvariant();
        TagText.Text = string.IsNullOrWhiteSpace(item.Tag) ? "推荐" : item.Tag;
        TagBadge.Visibility = _cardSettings.ShowTag && !string.IsNullOrWhiteSpace(item.Tag)
            ? Visibility.Visible
            : Visibility.Collapsed;
        TitleText.Text = item.Title;
        SummaryText.Text = item.Summary;
        OpenButton.IsEnabled = !string.IsNullOrWhiteSpace(item.Url);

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
            MessageBox.Show("无法打开链接，请检查链接格式。", "WhatNow", MessageBoxButton.OK, MessageBoxImage.Warning);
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

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);
}
