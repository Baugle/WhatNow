using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using WhatNow.Client.Models;
using WhatNow.Client.Services;
using WhatNow.Feeds;
using WhatNow.Feeds.Models;

namespace WhatNow.Client;

public partial class MainWindow : Window
{
    private const double BaseSize = 200;

    private readonly IFeedService _feedService = new FeedService();
    private readonly IdeaCardWindow _cardWindow = new();
    private readonly SettingsService _settingsService;
    private readonly SkinManager _skinManager;
    private readonly LocalizationService _localizationService;
    private readonly IdleTriggerService _idleTriggerService = new();
    private readonly DispatcherTimer _visibilityTimer;

    private AppSettings _settings;
    private PetAnimationPlayer? _animationPlayer;
    private SkinInfo? _activeSkin;

    private IReadOnlyList<IdeaItem> _ideaPool = [];
    private int _currentIdeaIndex = -1;
    private bool _isFetching;
    private bool _isIdleAlertActive;
    private bool _isDragging;
    private Point _dragStartPoint;

    private readonly string _rulesDirectory;

    public MainWindow()
    {
        InitializeComponent();

        var runtimeDir = AppContext.BaseDirectory;
        var repoRoot = FindRepoRoot(runtimeDir);
        _rulesDirectory = Path.Combine(repoRoot, "rules");

        _settingsService = new SettingsService(runtimeDir);
        _settings = _settingsService.Load();

        _skinManager = new SkinManager(Path.Combine(runtimeDir, "Skins"));
        _localizationService = new LocalizationService(Path.Combine(runtimeDir, "Language"));
        _localizationService.LanguageChanged += ApplyLocalization;
        _cardWindow.SetLocalization(_localizationService);

        _visibilityTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _visibilityTimer.Tick += (_, _) => UpdateWindowVisibility();

        _cardWindow.NextRequested += async () => await ShowNextIdeaAsync(isIdleTrigger: _isIdleAlertActive);
        _cardWindow.LinkOpened += () => SetPetState("happy", () => SetPetState("idle"));
        _cardWindow.CardClosed += () =>
        {
            _isIdleAlertActive = false;
            SetPetState("idle");
            UpdateWindowVisibility();
        };

        _idleTriggerService.Triggered += async _ =>
        {
            await Dispatcher.InvokeAsync(async () => await ShowNextIdeaAsync(isIdleTrigger: true));
        };
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        _animationPlayer = new PetAnimationPlayer(PetImage);

        ApplySettings();
        RestorePosition();

        _idleTriggerService.Start();
        _visibilityTimer.Start();
        UpdateWindowVisibility();
    }

    private void ApplyLocalization()
    {
        Title = _localizationService.Get("app.name");
        MenuFetchIdea.Header = _localizationService.Get("menu.fetchIdea");
        MenuSwitchState.Header = _localizationService.Get("menu.switchState");
        MenuStateIdle.Header = _localizationService.Get("menu.state.idle");
        MenuStateHover.Header = _localizationService.Get("menu.state.hover");
        MenuStateClick.Header = _localizationService.Get("menu.state.click");
        MenuStateDrag.Header = _localizationService.Get("menu.state.drag");
        MenuStateThinking.Header = _localizationService.Get("menu.state.thinking");
        MenuStateNotify.Header = _localizationService.Get("menu.state.notify");
        MenuStateHappy.Header = _localizationService.Get("menu.state.happy");
        MenuStateSleep.Header = _localizationService.Get("menu.state.sleep");
        MenuStateError.Header = _localizationService.Get("menu.state.error");
        MenuSettings.Header = _localizationService.Get("menu.settings");
        MenuExit.Header = _localizationService.Get("menu.exit");

        _cardWindow.ApplyLocalization();
    }

    private void ApplySettings()
    {
        _localizationService.ApplyLanguage(_settings.SelectedLanguage);

        var scale = Math.Clamp(_settings.PetScale, 0.5, 1.5);
        Width = BaseSize * scale;
        Height = BaseSize * scale;

        _activeSkin = _skinManager.FindSkin(_settings.SelectedSkinId);
        _animationPlayer?.LoadSkin(_activeSkin);
        SetPetState("idle");

        _cardWindow.ApplyAppearance(_settings.Card, _activeSkin?.Manifest.CardTheme);
        _idleTriggerService.UpdateThresholds(
            _settings.IdleMinutes,
            _settings.SameWindowMinutes,
            _settings.CooldownMinutes);

        UpdateWindowVisibility();
    }

    private void RestorePosition()
    {
        var workArea = SystemParameters.WorkArea;
        if (_settings.PetLeft.HasValue && _settings.PetTop.HasValue)
        {
            Left = Math.Clamp(_settings.PetLeft.Value, workArea.Left, workArea.Right - Width);
            Top = Math.Clamp(_settings.PetTop.Value, workArea.Top, workArea.Bottom - Height);
        }
        else
        {
            DockTo("bottom_right");
        }
    }

    private void DockTo(string anchor)
    {
        var workArea = SystemParameters.WorkArea;
        switch (anchor)
        {
            case "bottom_left":
                Left = workArea.Left + 32;
                Top = workArea.Bottom - Height - 32;
                break;

            case "center":
                Left = workArea.Left + (workArea.Width - Width) / 2;
                Top = workArea.Top + (workArea.Height - Height) / 2;
                break;

            default:
                Left = workArea.Right - Width - 32;
                Top = workArea.Bottom - Height - 32;
                break;
        }

        _settings.PetLeft = Left;
        _settings.PetTop = Top;
        _settingsService.Save(_settings);
    }

    /// <summary>
    /// 按所选显示模式控制显隐与置顶；
    /// 但只要处于长时间不操作推送状态（_isIdleAlertActive），无论哪种模式都强制置顶最前端。
    /// </summary>
    private void UpdateWindowVisibility()
    {
        if (_isIdleAlertActive)
        {
            Topmost = true;
            if (!IsVisible)
                Show();
            return;
        }

        switch (_settings.DisplayMode)
        {
            case PetDisplayMode.AlwaysOnTop:
                Topmost = true;
                if (!IsVisible)
                    Show();
                break;

            case PetDisplayMode.DesktopOnly:
                var onDesktop = IdleTriggerService.IsDesktopForeground();
                if (onDesktop || _cardWindow.IsVisible)
                {
                    Topmost = false;
                    if (!IsVisible)
                        Show();
                }
                else
                {
                    if (IsVisible)
                        Hide();
                }
                break;

            case PetDisplayMode.IdleOnly:
                if (!_cardWindow.IsVisible && IsVisible)
                    Hide();
                break;
        }
    }

    private void SetPetState(string stateName, Action? onCompleted = null)
    {
        var hasFrames = _animationPlayer?.PlayState(stateName, onCompleted) ?? false;
        PlaceholderPet.Visibility = hasFrames ? Visibility.Collapsed : Visibility.Visible;
        StateBadgeText.Text = stateName;
    }

    private async Task ShowNextIdeaAsync(bool isIdleTrigger)
    {
        if (_isFetching)
            return;

        _isFetching = true;

        if (isIdleTrigger)
        {
            _isIdleAlertActive = true;
            UpdateWindowVisibility();
            Activate();
        }

        SetPetState("thinking");

        try
        {
            if (_ideaPool.Count == 0)
            {
                _ideaPool = await _feedService.FetchNextAsync(_rulesDirectory);
            }

            if (_ideaPool.Count == 0)
            {
                SetPetState("error");
                return;
            }

            _currentIdeaIndex = (_currentIdeaIndex + 1) % _ideaPool.Count;
            var item = _ideaPool[_currentIdeaIndex];

            SetPetState("notify");
            _cardWindow.ShowIdea(item, Left, Top, Width);
        }
        catch
        {
            SetPetState("error");
        }
        finally
        {
            _isFetching = false;
        }
    }

    private void OnPetMouseEnter(object sender, MouseEventArgs e)
    {
        if (!_isDragging && !_isFetching && !_cardWindow.IsVisible)
            SetPetState("hover");
    }

    private void OnPetMouseLeave(object sender, MouseEventArgs e)
    {
        if (!_isDragging && !_isFetching && !_cardWindow.IsVisible)
            SetPetState("idle");
    }

    private void OnPetMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(this);
        _isDragging = false;
    }

    private void OnPetMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
            return;

        var currentPos = e.GetPosition(this);
        if (!_isDragging &&
            (Math.Abs(currentPos.X - _dragStartPoint.X) > 4 ||
             Math.Abs(currentPos.Y - _dragStartPoint.Y) > 4))
        {
            _isDragging = true;
            SetPetState("drag");
            DragMove();

            _settings.PetLeft = Left;
            _settings.PetTop = Top;
            _settingsService.Save(_settings);
            _isDragging = false;
            SetPetState(_cardWindow.IsVisible ? "notify" : "idle");
        }
    }

    private async void OnPetMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            return;
        }

        SetPetState("click");
        await ShowNextIdeaAsync(isIdleTrigger: false);
    }

    private async void OnFetchIdeaClick(object sender, RoutedEventArgs e)
    {
        await ShowNextIdeaAsync(isIdleTrigger: false);
    }

    private void OnSwitchStateClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string stateName })
        {
            SetPetState(stateName);
        }
    }

    private void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow(_settings, _skinManager, _localizationService);
        win.QuickDockRequested += DockTo;
        if (win.ShowDialog() == true)
        {
            _settings = win.ResultSettings;
            _settingsService.Save(_settings);
            ApplySettings();
        }
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        _settings.PetLeft = Left;
        _settings.PetTop = Top;
        _settingsService.Save(_settings);
        Application.Current.Shutdown();
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _visibilityTimer.Stop();
        _localizationService.LanguageChanged -= ApplyLocalization;
        _idleTriggerService.Dispose();
        _animationPlayer?.Dispose();
        _cardWindow.Close();
    }

    private static string FindRepoRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "rules")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return startDir;
    }
}
