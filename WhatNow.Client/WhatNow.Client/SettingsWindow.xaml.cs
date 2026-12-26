using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WhatNow.Client.Models;
using WhatNow.Client.Services;

namespace WhatNow.Client;

public partial class SettingsWindow : Window
{
    private readonly SkinManager _skinManager;
    private readonly AppSettings _workingSettings;

    public AppSettings ResultSettings => _workingSettings;
    public event Action<string>? QuickDockRequested;

    public SettingsWindow(AppSettings currentSettings, SkinManager skinManager)
    {
        InitializeComponent();

        _skinManager = skinManager;
        _workingSettings = new AppSettings
        {
            SelectedSkinId = currentSettings.SelectedSkinId,
            DisplayMode = currentSettings.DisplayMode,
            PetScale = currentSettings.PetScale,
            PetLeft = currentSettings.PetLeft,
            PetTop = currentSettings.PetTop,
            IdleMinutes = currentSettings.IdleMinutes,
            SameWindowMinutes = currentSettings.SameWindowMinutes,
            CooldownMinutes = currentSettings.CooldownMinutes,
            Card = new CardSettings
            {
                ThemePreset = currentSettings.Card.ThemePreset,
                BackgroundColor = currentSettings.Card.BackgroundColor,
                BorderColor = currentSettings.Card.BorderColor,
                AccentColor = currentSettings.Card.AccentColor,
                TextColor = currentSettings.Card.TextColor,
                SecondaryTextColor = currentSettings.Card.SecondaryTextColor,
                Width = currentSettings.Card.Width,
                CornerRadius = currentSettings.Card.CornerRadius,
                Opacity = currentSettings.Card.Opacity,
                ShowSourceBadge = currentSettings.Card.ShowSourceBadge,
                ShowTag = currentSettings.Card.ShowTag,
                ShowSummary = currentSettings.Card.ShowSummary,
                PositionMode = currentSettings.Card.PositionMode,
                AutoCloseSeconds = currentSettings.Card.AutoCloseSeconds
            }
        };

        LoadControls();
    }

    private void LoadControls()
    {
        IdleMinutesBox.Text = _workingSettings.IdleMinutes.ToString();
        SameWindowMinutesBox.Text = _workingSettings.SameWindowMinutes.ToString();
        CooldownMinutesBox.Text = _workingSettings.CooldownMinutes.ToString();

        RefreshSkinList(_workingSettings.SelectedSkinId);
        ScaleSlider.Value = _workingSettings.PetScale;
        UpdateScaleText();

        SelectComboByTag(CardThemeComboBox, _workingSettings.Card.ThemePreset);
        CardWidthSlider.Value = _workingSettings.Card.Width;
        CardRadiusSlider.Value = _workingSettings.Card.CornerRadius;
        CardOpacitySlider.Value = _workingSettings.Card.Opacity;
        UpdateCardSliderTexts();

        ShowSourceCheck.IsChecked = _workingSettings.Card.ShowSourceBadge;
        ShowTagCheck.IsChecked = _workingSettings.Card.ShowTag;
        ShowSummaryCheck.IsChecked = _workingSettings.Card.ShowSummary;

        SelectComboByTag(CardPositionComboBox, _workingSettings.Card.PositionMode.ToString());
        SelectComboByTag(AutoCloseComboBox, _workingSettings.Card.AutoCloseSeconds.ToString());

        ModeDesktopOnlyRadio.IsChecked = _workingSettings.DisplayMode == PetDisplayMode.DesktopOnly;
        ModeAlwaysOnTopRadio.IsChecked = _workingSettings.DisplayMode == PetDisplayMode.AlwaysOnTop;
        ModeIdleOnlyRadio.IsChecked = _workingSettings.DisplayMode == PetDisplayMode.IdleOnly;
    }

    private void RefreshSkinList(string? selectedId)
    {
        var skins = _skinManager.DiscoverSkins();
        SkinComboBox.ItemsSource = skins;

        if (skins.Count == 0)
        {
            SkinHintText.Text = "暂未在 Skins/ 目录下识别到有效皮肤（需包含 config.json 且至少具备 idle 素材），当前使用默认占位形象。";
            return;
        }

        SkinHintText.Text = $"已识别 {skins.Count} 个皮肤。每个皮肤目录至少包含 idle 状态，缺失的其他状态会自动回退到 idle。";
        SkinComboBox.SelectedValue = skins.Any(s => string.Equals(s.Id, selectedId, StringComparison.OrdinalIgnoreCase))
            ? selectedId
            : skins[0].Id;
    }

    private void OnRefreshSkinsClick(object sender, RoutedEventArgs e)
    {
        var current = SkinComboBox.SelectedValue as string ?? _workingSettings.SelectedSkinId;
        RefreshSkinList(current);
    }

    private void OnOpenSkinsFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _skinManager.SkinsDirectory,
                UseShellExecute = true
            });
        }
        catch
        {
            MessageBox.Show("无法打开 Skins 文件夹。", "WhatNow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnScaleSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (ScaleValueText is not null)
            UpdateScaleText();
    }

    private void UpdateScaleText()
    {
        ScaleValueText.Text = $"{Math.Round(ScaleSlider.Value * 100)}%";
    }

    private void OnCardSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (CardWidthText is not null && CardRadiusText is not null && CardOpacityText is not null)
            UpdateCardSliderTexts();
    }

    private void UpdateCardSliderTexts()
    {
        CardWidthText.Text = $"{Math.Round(CardWidthSlider.Value)}";
        CardRadiusText.Text = $"{Math.Round(CardRadiusSlider.Value)}";
        CardOpacityText.Text = $"{Math.Round(CardOpacitySlider.Value * 100)}%";
    }

    private void OnDockBottomRightClick(object sender, RoutedEventArgs e) => QuickDockRequested?.Invoke("bottom_right");

    private void OnDockBottomLeftClick(object sender, RoutedEventArgs e) => QuickDockRequested?.Invoke("bottom_left");

    private void OnDockCenterClick(object sender, RoutedEventArgs e) => QuickDockRequested?.Invoke("center");

    private void OnSaveClick(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(IdleMinutesBox.Text, out var idleMin) && idleMin >= 1)
            _workingSettings.IdleMinutes = idleMin;
        if (int.TryParse(SameWindowMinutesBox.Text, out var sameMin) && sameMin >= 1)
            _workingSettings.SameWindowMinutes = sameMin;
        if (int.TryParse(CooldownMinutesBox.Text, out var coolMin) && coolMin >= 1)
            _workingSettings.CooldownMinutes = coolMin;

        if (SkinComboBox.SelectedValue is string skinId)
            _workingSettings.SelectedSkinId = skinId;

        _workingSettings.PetScale = Math.Clamp(ScaleSlider.Value, 0.5, 1.5);

        _workingSettings.Card.ThemePreset = GetSelectedTag(CardThemeComboBox) ?? "skin";
        _workingSettings.Card.Width = Math.Clamp(CardWidthSlider.Value, 260, 460);
        _workingSettings.Card.CornerRadius = Math.Clamp(CardRadiusSlider.Value, 0, 24);
        _workingSettings.Card.Opacity = Math.Clamp(CardOpacitySlider.Value, 0.5, 1.0);
        _workingSettings.Card.ShowSourceBadge = ShowSourceCheck.IsChecked == true;
        _workingSettings.Card.ShowTag = ShowTagCheck.IsChecked == true;
        _workingSettings.Card.ShowSummary = ShowSummaryCheck.IsChecked == true;

        if (Enum.TryParse<CardPositionMode>(GetSelectedTag(CardPositionComboBox), out var posMode))
            _workingSettings.Card.PositionMode = posMode;

        if (int.TryParse(GetSelectedTag(AutoCloseComboBox), out var autoClose))
            _workingSettings.Card.AutoCloseSeconds = autoClose;

        _workingSettings.DisplayMode = ModeDesktopOnlyRadio.IsChecked == true
            ? PetDisplayMode.DesktopOnly
            : ModeIdleOnlyRadio.IsChecked == true
                ? PetDisplayMode.IdleOnly
                : PetDisplayMode.AlwaysOnTop;

        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static void SelectComboByTag(ComboBox combo, string tag)
    {
        foreach (var item in combo.Items)
        {
            if (item is ComboBoxItem cbi &&
                string.Equals(cbi.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = cbi;
                return;
            }
        }

        if (combo.Items.Count > 0)
            combo.SelectedIndex = 0;
    }

    private static string? GetSelectedTag(ComboBox combo)
    {
        return (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString();
    }
}
