using System.IO;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WhatNow.Client.Models;

namespace WhatNow.Client.Services;

/// <summary>
/// 双模式桌宠动画播放器：根据 SkinInfo (config.json) 支持 GIF 与 PNG 序列帧。
/// 若某个状态未配置或素材缺失，自动回退到 fallbackState（默认为 idle）。
/// </summary>
public sealed class PetAnimationPlayer : IDisposable
{
    private readonly Image _targetImage;
    private readonly DispatcherTimer _timer;
    private SkinInfo? _currentSkin;

    private List<BitmapSource> _frames = [];
    private int _frameIndex;
    private bool _loop = true;
    private Action? _onCompleted;

    public string CurrentState { get; private set; } = "idle";
    public SkinInfo? CurrentSkin => _currentSkin;
    public bool HasLoadedFrames => _frames.Count > 0;

    public PetAnimationPlayer(Image targetImage)
    {
        _targetImage = targetImage;
        _timer = new DispatcherTimer();
        _timer.Tick += OnTimerTick;
    }

    public void LoadSkin(SkinInfo? skin)
    {
        _currentSkin = skin;
        _timer.Stop();
        _frames.Clear();
        _frameIndex = 0;
        _targetImage.Source = null;
    }

    /// <summary>
    /// 切换到指定状态动画。找不到该状态素材时自动回退到 fallbackState (idle)。
    /// 若连 idle 都没有素材，返回 false，由界面显示占位桌宠。
    /// </summary>
    public bool PlayState(string stateName, Action? onCompleted = null)
    {
        CurrentState = stateName;
        _onCompleted = onCompleted;
        _timer.Stop();
        _frames.Clear();
        _frameIndex = 0;

        if (_currentSkin is null)
        {
            _targetImage.Source = null;
            return false;
        }

        var manifest = _currentSkin.Manifest;
        var resolvedState = ResolveStateConfig(stateName, manifest);
        if (resolvedState is null)
        {
            _targetImage.Source = null;
            return false;
        }

        var loadedFrames = LoadFrames(_currentSkin.FolderPath, resolvedState);
        if (loadedFrames.Count == 0 && !string.Equals(stateName, manifest.FallbackState, StringComparison.OrdinalIgnoreCase))
        {
            // 尝试回退到 fallbackState (idle)
            var fallback = ResolveStateConfig(manifest.FallbackState, manifest);
            if (fallback is not null)
            {
                loadedFrames = LoadFrames(_currentSkin.FolderPath, fallback);
                resolvedState = fallback;
            }
        }

        if (loadedFrames.Count == 0)
        {
            _targetImage.Source = null;
            return false;
        }

        _loop = resolvedState.Loop;
        var fps = resolvedState.Fps > 0 ? resolvedState.Fps : (manifest.DefaultFps > 0 ? manifest.DefaultFps : 10);

        _frames = loadedFrames;
        _targetImage.Source = _frames[0];

        if (_frames.Count > 1)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / fps);
            _timer.Start();
        }
        else if (!_loop)
        {
            _onCompleted?.Invoke();
        }

        return true;
    }

    private static SkinStateConfig? ResolveStateConfig(string stateName, SkinManifest manifest)
    {
        if (manifest.States.TryGetValue(stateName, out var exact))
            return exact;

        if (!string.IsNullOrWhiteSpace(manifest.FallbackState) &&
            manifest.States.TryGetValue(manifest.FallbackState, out var fallback))
            return fallback;

        return manifest.States.TryGetValue("idle", out var idle) ? idle : null;
    }

    private static List<BitmapSource> LoadFrames(string skinFolder, SkinStateConfig state)
    {
        if (string.Equals(state.Mode, "gif", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(state.File))
            return LoadGifFrames(Path.Combine(skinFolder, state.File));

        if (string.Equals(state.Mode, "png_sequence", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(state.Folder))
            return LoadPngSequenceFrames(Path.Combine(skinFolder, state.Folder));

        return [];
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (_frames.Count == 0)
        {
            _timer.Stop();
            return;
        }

        _frameIndex++;
        if (_frameIndex >= _frames.Count)
        {
            if (_loop)
            {
                _frameIndex = 0;
            }
            else
            {
                _timer.Stop();
                var callback = _onCompleted;
                _onCompleted = null;
                callback?.Invoke();
                return;
            }
        }

        _targetImage.Source = _frames[_frameIndex];
    }

    private static List<BitmapSource> LoadGifFrames(string filePath)
    {
        var result = new List<BitmapSource>();
        if (!File.Exists(filePath))
            return result;

        try
        {
            using var stream = File.OpenRead(filePath);
            var decoder = new GifBitmapDecoder(
                stream,
                BitmapCreateOptions.PreservePixelFormat,
                BitmapCacheOption.OnLoad);

            foreach (var frame in decoder.Frames)
            {
                frame.Freeze();
                result.Add(frame);
            }
        }
        catch
        {
            // 文件损坏或格式不符时安全回退
        }

        return result;
    }

    private static List<BitmapSource> LoadPngSequenceFrames(string folderPath)
    {
        var result = new List<BitmapSource>();
        if (!Directory.Exists(folderPath))
            return result;

        var files = Directory.GetFiles(folderPath, "*.png")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(file, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                result.Add(bitmap);
            }
            catch
            {
                // 跳过单张异常图片
            }
        }

        return result;
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
    }
}
