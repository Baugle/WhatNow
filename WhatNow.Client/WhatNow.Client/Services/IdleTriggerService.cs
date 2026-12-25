using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows.Threading;

namespace WhatNow.Client.Services;

/// <summary>
/// 基于 Win32 API 检测键鼠空闲与同一窗口停留时长，到达阈值且不在冷却期时触发提醒。
/// </summary>
public sealed class IdleTriggerService : IDisposable
{
    private readonly DispatcherTimer _timer;
    private TriggerConfig _config = new();
    private DateTimeOffset _lastTriggeredAt = DateTimeOffset.MinValue;
    private IntPtr _lastWindow = IntPtr.Zero;
    private DateTimeOffset _windowEnteredAt = DateTimeOffset.Now;

    public event Action<string>? Triggered;

    public IdleTriggerService(string rulesDirectory)
    {
        LoadConfig(rulesDirectory);

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _timer.Tick += OnTick;
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private void LoadConfig(string rulesDirectory)
    {
        var pipelinePath = Path.Combine(rulesDirectory, "pipeline.json");
        if (!File.Exists(pipelinePath))
            return;

        try
        {
            var json = File.ReadAllText(pipelinePath);
            var doc = JsonSerializer.Deserialize<PipelineDocument>(json);
            if (doc?.Triggers is not null)
                _config = doc.Triggers;
        }
        catch
        {
            // 配置解析失败时使用默认值
        }
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!_config.IdleEnabled)
            return;

        var now = DateTimeOffset.Now;
        if ((now - _lastTriggeredAt).TotalMinutes < _config.CooldownMinutes)
            return;

        // 1. 检测键鼠空闲时长
        var idleTime = GetSystemIdleTime();
        if (idleTime.TotalMinutes >= _config.IdleMinutes)
        {
            _lastTriggeredAt = now;
            Triggered?.Invoke("idle");
            return;
        }

        // 2. 检测长时间停留于同一窗口
        var foreground = GetForegroundWindow();
        if (foreground != _lastWindow)
        {
            _lastWindow = foreground;
            _windowEnteredAt = now;
            return;
        }

        if (foreground != IntPtr.Zero &&
            (now - _windowEnteredAt).TotalMinutes >= _config.SameWindowMinutes)
        {
            _windowEnteredAt = now;
            _lastTriggeredAt = now;
            Triggered?.Invoke("same_window");
        }
    }

    public static TimeSpan GetSystemIdleTime()
    {
        var info = new LASTINPUTINFO
        {
            cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>()
        };

        if (!GetLastInputInfo(ref info))
            return TimeSpan.Zero;

        var elapsedMs = unchecked((uint)Environment.TickCount - info.dwTime);
        return TimeSpan.FromMilliseconds(elapsedMs);
    }

    public static string GetForegroundWindowTitle()
    {
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return string.Empty;

        var sb = new StringBuilder(256);
        _ = GetWindowTextW(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= OnTick;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LASTINPUTINFO
    {
        public uint cbSize;
        public uint dwTime;
    }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    private sealed class PipelineDocument
    {
        [JsonPropertyName("triggers")]
        public TriggerConfig? Triggers { get; set; }
    }

    private sealed class TriggerConfig
    {
        [JsonPropertyName("idleEnabled")]
        public bool IdleEnabled { get; set; } = true;

        [JsonPropertyName("idleMinutes")]
        public int IdleMinutes { get; set; } = 5;

        [JsonPropertyName("sameWindowMinutes")]
        public int SameWindowMinutes { get; set; } = 10;

        [JsonPropertyName("cooldownMinutes")]
        public int CooldownMinutes { get; set; } = 15;
    }
}
