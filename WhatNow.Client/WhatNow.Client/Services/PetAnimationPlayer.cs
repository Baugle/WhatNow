using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace WhatNow.Client.Services;

/// <summary>
/// 双模式桌宠动画播放器：根据 pet.json 自动支持 GIF 与 PNG 序列帧。
/// 无外部 NuGet 依赖，编译即可运行。
/// </summary>
public sealed class PetAnimationPlayer : IDisposable
{
    private readonly Image _targetImage;
    private readonly string _petDirectory;
    private readonly DispatcherTimer _timer;
    private PetManifest? _manifest;

    private List<BitmapSource> _frames = [];
    private int _frameIndex;
    private bool _loop = true;
    private Action? _onCompleted;

    public string CurrentState { get; private set; } = "idle";
    public bool HasLoadedFrames => _frames.Count > 0;

    public PetAnimationPlayer(Image targetImage, string petDirectory)
    {
        _targetImage = targetImage;
        _petDirectory = petDirectory;
        _timer = new DispatcherTimer();
        _timer.Tick += OnTimerTick;

        LoadManifest();
    }

    private void LoadManifest()
    {
        var manifestPath = Path.Combine(_petDirectory, "pet.json");
        if (!File.Exists(manifestPath))
            return;

        try
        {
            var json = File.ReadAllText(manifestPath);
            _manifest = JsonSerializer.Deserialize<PetManifest>(json);
        }
        catch
        {
            _manifest = null;
        }
    }

    /// <summary>
    /// 切换到指定状态动画。若对应目录暂无素材，返回 false 以便界面显示占位形象。
    /// </summary>
    public bool PlayState(string stateName, Action? onCompleted = null)
    {
        CurrentState = stateName;
        _onCompleted = onCompleted;
        _timer.Stop();
        _frames.Clear();
        _frameIndex = 0;

        if (_manifest?.States is null ||
            !_manifest.States.TryGetValue(stateName, out var state))
        {
            _targetImage.Source = null;
            return false;
        }

        _loop = state.Loop;
        var fps = state.Fps > 0 ? state.Fps : (_manifest.DefaultFps > 0 ? _manifest.DefaultFps : 10);

        List<BitmapSource> loadedFrames = [];
        if (string.Equals(state.Mode, "gif", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(state.File))
        {
            loadedFrames = LoadGifFrames(Path.Combine(_petDirectory, state.File));
        }
        else if (string.Equals(state.Mode, "png_sequence", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(state.Folder))
        {
            loadedFrames = LoadPngSequenceFrames(Path.Combine(_petDirectory, state.Folder));
        }

        if (loadedFrames.Count == 0)
        {
            _targetImage.Source = null;
            return false;
        }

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

    private sealed class PetManifest
    {
        [JsonPropertyName("defaultFps")]
        public int DefaultFps { get; set; } = 10;

        [JsonPropertyName("states")]
        public Dictionary<string, PetStateConfig>? States { get; set; }
    }

    private sealed class PetStateConfig
    {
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
}
