using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using WhatNow.Client.Models;
using WhatNow.Client.Services;

namespace WhatNow.Client;

public partial class SettingsWindow : Window
{
    private readonly SkinManager _skinManager;
    private readonly LocalizationService _localizationService;
    private readonly AppSettings _workingSettings;

    public AppSettings ResultSettings => _workingSettings;
    public event Action<string>? QuickDockRequested;

    public SettingsWindow(
        AppSettings currentSettings,
        SkinManager skinManager,
        LocalizationService localizationService)
    {
        InitializeComponent();

        _skinManager = skinManager;
        _localizationService = localizationService;
        _workingSettings = new AppSettings
        {
            SelectedLanguage = currentSettings.SelectedLanguage,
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

        ApplyLocalization();
        LoadControls();
    }

    private void ApplyLocalization()
    {
        var loc = _localizationService;

        Title = loc.Get("settings.windowTitle");
        SaveButton.Content = loc.Get("settings.save");
        CancelButton.Content = loc.Get("settings.cancel");

        TabGeneral.Header = loc.Get("settings.tab.general");
        TabSkin.Header = loc.Get("settings.tab.skin");
        TabCard.Header = loc.Get("settings.tab.card");
        TabDisplay.Header = loc.Get("settings.tab.display");

        LanguageTitleText.Text = loc.Get("settings.general.languageTitle");
        RefreshLanguageButton.Content = loc.Get("settings.general.refresh");
        OpenLanguageFolderButton.Content = loc.Get("settings.general.openLanguageFolder");
        LanguageHintText.Text = loc.Get("settings.general.languageHint");
        TriggersTitleText.Text = loc.Get("settings.general.triggersTitle");
        IdleMinutesLabel.Text = loc.Get("settings.general.idleMinutes");
        IdleHintText.Text = loc.Get("settings.general.idleHint");
        SameWindowMinutesLabel.Text = loc.Get("settings.general.sameWindowMinutes");
        SameWindowHintText.Text = loc.Get("settings.general.sameWindowHint");
        CooldownMinutesLabel.Text = loc.Get("settings.general.cooldownMinutes");
        CooldownHintText.Text = loc.Get("settings.general.cooldownHint");
        RulesHintText.Text = loc.Get("settings.general.rulesHint");

        SkinTitleText.Text = loc.Get("settings.skin.title");
        RefreshSkinButton.Content = loc.Get("settings.skin.refresh");
        OpenSkinsFolderButton.Content = loc.Get("settings.skin.openFolder");
        ScaleTitleText.Text = loc.Get("settings.skin.scaleTitle");

        CardThemeLabel.Text = loc.Get("settings.card.themeLabel");
        ThemeSkinItem.Content = loc.Get("settings.card.theme.skin");
        ThemeDarkItem.Content = loc.Get("settings.card.theme.dark");
        ThemeLightItem.Content = loc.Get("settings.card.theme.light");
        CardWidthLabel.Text = loc.Get("settings.card.widthLabel");
        CardRadiusLabel.Text = loc.Get("settings.card.radiusLabel");
        CardOpacityLabel.Text = loc.Get("settings.card.opacityLabel");
        ShowSourceCheck.Content = loc.Get("settings.card.showSource");
        ShowTagCheck.Content = loc.Get("settings.card.showTag");
        ShowSummaryCheck.Content = loc.Get("settings.card.showSummary");
        CardPositionLabel.Text = loc.Get("settings.card.positionLabel");
        PosNearPetItem.Content = loc.Get("settings.card.position.nearPet");
        PosBottomRightItem.Content = loc.Get("settings.card.position.bottomRight");
        PosNearCursorItem.Content = loc.Get("settings.card.position.nearCursor");
        AutoCloseLabel.Text = loc.Get("settings.card.autoCloseLabel");
        AutoCloseNeverItem.Content = loc.Get("settings.card.autoClose.never");
        AutoClose8sItem.Content = loc.Get("settings.card.autoClose.8s");
        AutoClose15sItem.Content = loc.Get("settings.card.autoClose.15s");
        AutoClose30sItem.Content = loc.Get("settings.card.autoClose.30s");

        DisplayModeTitleText.Text = loc.Get("settings.display.modeTitle");
        ModeDesktopOnlyRadio.Content = loc.Get("settings.display.mode.desktopOnly");
        ModeAlwaysOnTopRadio.Content = loc.Get("settings.display.mode.alwaysOnTop");
        ModeIdleOnlyRadio.Content = loc.Get("settings.display.mode.idleOnly");
        IdleRuleHintText.Text = loc.Get("settings.display.idleRuleHint");
        QuickDockTitleText.Text = loc.Get("settings.display.quickDockTitle");
        DockBottomRightButton.Content = loc.Get("settings.display.dock.bottomRight");
        DockBottomLeftButton.Content = loc.Get("settings.display.dock.bottomLeft");
        DockCenterButton.Content = loc.Get("settings.display.dock.center");
    }

    private void LoadControls()
    {
        RefreshLanguageList(_workingSettings.SelectedLanguage);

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

    private void RefreshLanguageList(string? selectedId)
    {
        var languages = _localizationService.DiscoverLanguages();
        LanguageComboBox.ItemsSource = languages;

        if (languages.Count == 0)
        {
            LanguageHintText.Text = _localizationService.Get("settings.general.languageEmpty");
            return;
        }

        LanguageHintText.Text = _localizationService.Get("settings.general.languageHint");
        LanguageComboBox.SelectedValue = languages.Any(l => string.Equals(l.Id, selectedId, StringComparison.OrdinalIgnoreCase))
            ? selectedId
            : languages[0].Id;
    }

    private void OnRefreshLanguagesClick(object sender, RoutedEventArgs e)
    {
        var current = LanguageComboBox.SelectedValue as string ?? _workingSettings.SelectedLanguage;
        RefreshLanguageList(current);
    }

    private void OnOpenLanguageFolderClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _localizationService.LanguagesDirectory,
                UseShellExecute = true
            });
        }
        catch
        {
            MessageBox.Show(
                _localizationService.Get("settings.general.openLanguageFolderError"),
                "WhatNow",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void RefreshSkinList(string? selectedId)
    {
        var skins = _skinManager.DiscoverSkins();
        SkinComboBox.ItemsSource = skins;

        if (skins.Count == 0)
        {
            SkinHintText.Text = _localizationService.Get("settings.skin.emptyHint");
            return;
        }

        SkinHintText.Text = _localizationService.Format("settings.skin.foundHint", skins.Count);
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
            MessageBox.Show(
                _localizationService.Get("settings.skin.openFolderError"),
                "WhatNow",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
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
        if (LanguageComboBox.SelectedValue is string languageId)
            _workingSettings.SelectedLanguage = languageId;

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
