using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace WhatNow.Client.Services;

/// <summary>
/// 基于 Win32 API 检测键鼠空闲、同窗口停留时长以及当前前台是否为 Windows 桌面。
/// </summary>
public sealed class IdleTriggerService : IDisposable
{
    private readonly DispatcherTimer _timer;
    private DateTimeOffset _lastTriggeredAt = DateTimeOffset.MinValue;
    private IntPtr _lastWindow = IntPtr.Zero;
    private DateTimeOffset _windowEnteredAt = DateTimeOffset.Now;

    private int _idleMinutes = 5;
    private int _sameWindowMinutes = 10;
    private int _cooldownMinutes = 15;

    public event Action<string>? Triggered;

    public IdleTriggerService()
    {
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(5)
        };
        _timer.Tick += OnTick;
    }

    public void UpdateThresholds(int idleMinutes, int sameWindowMinutes, int cooldownMinutes)
    {
        _idleMinutes = Math.Max(1, idleMinutes);
        _sameWindowMinutes = Math.Max(1, sameWindowMinutes);
        _cooldownMinutes = Math.Max(1, cooldownMinutes);
    }

    public void Start() => _timer.Start();

    public void Stop() => _timer.Stop();

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.Now;
        if ((now - _lastTriggeredAt).TotalMinutes < _cooldownMinutes)
            return;

        // 1. 检测键鼠空闲时长
        var idleTime = GetSystemIdleTime();
        if (idleTime.TotalMinutes >= _idleMinutes)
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
            !IsDesktopWindow(foreground) &&
            (now - _windowEnteredAt).TotalMinutes >= _sameWindowMinutes)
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

    /// <summary>
    /// 判断指定窗口句柄是否为 Windows 桌面（Progman 或 WorkerW）。
    /// </summary>
    public static bool IsDesktopForeground()
    {
        var hwnd = GetForegroundWindow();
        return hwnd == IntPtr.Zero || IsDesktopWindow(hwnd);
    }

    private static bool IsDesktopWindow(IntPtr hwnd)
    {
        var className = new StringBuilder(64);
        _ = GetClassNameW(hwnd, className, className.Capacity);
        var cls = className.ToString();
        return cls is "Progman" or "WorkerW";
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
    private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
}
