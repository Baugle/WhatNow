using System.Diagnostics;
using System.Windows;
using WhatNow.Feeds.Models;

namespace WhatNow.Client;

public partial class IdeaCardWindow : Window
{
    private IdeaItem? _currentItem;

    public event Action? NextRequested;

    public IdeaCardWindow()
    {
        InitializeComponent();
    }

    public void ShowIdea(IdeaItem item, double anchorLeft, double anchorTop, double anchorWidth)
    {
        _currentItem = item;

        SourceText.Text = item.Source.ToUpperInvariant();
        TagText.Text = string.IsNullOrWhiteSpace(item.Tag) ? "推荐" : item.Tag;
        TagText.Visibility = string.IsNullOrWhiteSpace(item.Tag) ? Visibility.Collapsed : Visibility.Visible;
        TitleText.Text = item.Title;
        SummaryText.Text = item.Summary;
        OpenButton.IsEnabled = !string.IsNullOrWhiteSpace(item.Url);

        // 让卡片出现在桌宠左侧或右侧，并避免跑出屏幕工作区
        var workArea = SystemParameters.WorkArea;
        var preferredLeft = anchorLeft - Width - 8;
        Left = preferredLeft >= workArea.Left
            ? preferredLeft
            : Math.Min(anchorLeft + anchorWidth + 8, workArea.Right - Width);

        Top = Math.Clamp(anchorTop - 20, workArea.Top + 10, workArea.Bottom - 220);

        Show();
        Activate();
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
        }
        catch
        {
            MessageBox.Show("无法打开链接，请检查链接格式。", "WhatNow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Hide();
    }
}
