using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WhatNow.Client.Services;
using WhatNow.Feeds;
using WhatNow.Feeds.Models;

namespace WhatNow.Client;

public partial class MainWindow : Window
{
    private readonly IFeedService _feedService = new MockFeedService();
    private readonly IdeaCardWindow _cardWindow = new();

    private PetAnimationPlayer? _animationPlayer;
    private IdleTriggerService? _idleTriggerService;

    private IReadOnlyList<IdeaItem> _ideaPool = [];
    private int _currentIdeaIndex = -1;
    private bool _isFetching;

    // 区分“点击”和“拖拽”
    private Point _dragStartPoint;
    private bool _isDragging;

    private readonly string _repoRoot;
    private readonly string _rulesDirectory;
    private readonly string _defaultPetDirectory;

    public MainWindow()
    {
        InitializeComponent();

        _repoRoot = FindRepoRoot(AppContext.BaseDirectory);
        _rulesDirectory = Path.Combine(_repoRoot, "rules");
        _defaultPetDirectory = Path.Combine(_repoRoot, "assets", "pets", "default");

        _cardWindow.NextRequested += async () => await ShowNextIdeaAsync();
    }

    private void OnWindowLoaded(object sender, RoutedEventArgs e)
    {
        // 默认停靠在屏幕右下角
        var workArea = SystemParameters.WorkArea;
        Left = workArea.Right - Width - 32;
        Top = workArea.Bottom - Height - 32;

        _animationPlayer = new PetAnimationPlayer(PetImage, _defaultPetDirectory);
        SetPetState("idle");

        _idleTriggerService = new IdleTriggerService(_rulesDirectory);
        _idleTriggerService.Triggered += async _ =>
        {
            await Dispatcher.InvokeAsync(async () => await ShowNextIdeaAsync());
        };
        _idleTriggerService.Start();
    }

    private void SetPetState(string stateName, Action? onCompleted = null)
    {
        var hasFrames = _animationPlayer?.PlayState(stateName, onCompleted) ?? false;
        PlaceholderPet.Visibility = hasFrames ? Visibility.Collapsed : Visibility.Visible;
        StateBadgeText.Text = stateName;
    }

    private async Task ShowNextIdeaAsync()
    {
        if (_isFetching)
            return;

        _isFetching = true;
        SetPetState("thinking");

        try
        {
            if (_ideaPool.Count == 0)
            {
                _ideaPool = await _feedService.FetchNextAsync(_rulesDirectory);
            }

            if (_ideaPool.Count == 0)
            {
                SetPetState("idle");
                return;
            }

            _currentIdeaIndex = (_currentIdeaIndex + 1) % _ideaPool.Count;
            var item = _ideaPool[_currentIdeaIndex];

            SetPetState("notify");
            _cardWindow.ShowIdea(item, Left, Top, Width);
        }
        finally
        {
            _isFetching = false;
        }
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
            DragMove();
        }
    }

    private async void OnPetMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDragging)
        {
            _isDragging = false;
            return;
        }

        // 点击反馈：先播 click，再拉取/切换新点子
        SetPetState("click");
        await ShowNextIdeaAsync();
    }

    private async void OnFetchIdeaClick(object sender, RoutedEventArgs e)
    {
        await ShowNextIdeaAsync();
    }

    private void OnSwitchStateClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string stateName })
        {
            SetPetState(stateName);
        }
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        Application.Current.Shutdown();
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        _idleTriggerService?.Dispose();
        _animationPlayer?.Dispose();
        _cardWindow.Close();
    }

    private static string FindRepoRoot(string startDir)
    {
        var dir = new DirectoryInfo(startDir);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "rules")) &&
                Directory.Exists(Path.Combine(dir.FullName, "assets")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        return startDir;
    }
}
