using System;
using System.Runtime.InteropServices;
using Avalonia.Threading;
using FurinaPlayer.Audio.Vst3;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Services;

/// <summary>
/// Secondary Win32 host window for embedding a VST3 plugin's native IPlugView editor GUI,
/// ported from the WinUI 3 Vst3EditorWindow implementation.
/// </summary>
public sealed class Vst3EditorWindow : IDisposable
{
    private delegate nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClassEx
    {
        public uint cbSize;
        public uint style;
        public nint lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public nint hInstance;
        public nint hIcon;
        public nint hCursor;
        public nint hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    private const uint WM_DESTROY = 2u;
    private const uint WM_CLOSE = 16u;
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
    private const uint WS_CLIPCHILDREN = 0x02000000;
    private const uint WS_CLIPSIBLINGS = 0x04000000;
    private const uint WS_VST3_WINDOW = WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN | WS_CLIPSIBLINGS;
    private const int SW_SHOW = 5;
    private const uint SWP_NOZORDER = 4u;

    private static readonly WndProc s_wndProc = WndProcImpl;
    private static bool s_classRegistered;
    private static Vst3EditorWindow? s_active;

    private readonly string _pluginPath;
    private nint _hwnd;
    private bool _closed;

    public string PluginPath => _pluginPath;
    public nint Handle => _hwnd;

    public static string? ActivePluginPath
    {
        get
        {
            Vst3EditorWindow? active = s_active;
            return (active != null && !active._closed) ? active.PluginPath : null;
        }
    }

    public event Action? Closed;

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassExW(ref WndClassEx wc);

    [DllImport("user32", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(
        uint exStyle,
        string cls,
        string name,
        uint style,
        int x,
        int y,
        int w,
        int h,
        nint parent,
        nint menu,
        nint inst,
        nint param);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint hWnd, int cmd);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateWindow(nint hWnd);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint hWnd);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hWnd, out RECT rect);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetClientRect(nint hWnd, out RECT rect);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hWnd, nint after, int x, int y, int w, int h, uint flags);

    [DllImport("user32")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint hWnd);

    [DllImport("user32")]
    private static extern nint DefWindowProcW(nint hWnd, uint msg, nint wParam, nint lParam);

    [DllImport("kernel32", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandleW(string? name);

    private Vst3EditorWindow(string pluginPath, nint hwnd)
    {
        _pluginPath = pluginPath;
        _hwnd = hwnd;
    }

    public static Vst3EditorWindow? Open(string pluginPath, int sampleRate, int channels, nint ownerHwnd, out string error)
    {
        error = string.Empty;
        if (!OperatingSystem.IsWindows())
        {
            error = "仅 Windows 支持原生 VST3 插件界面";
            return null;
        }

        try
        {
            Vst3EditorWindow? active = s_active;
            if (active != null && !active._closed)
            {
                if (string.Equals(active.PluginPath, pluginPath, StringComparison.OrdinalIgnoreCase))
                {
                    active.BringToFront();
                    error = string.Empty;
                    return active;
                }
                active.CloseInternal();
            }

            EnsureClassRegistered();

            bool wasLoadedForTarget = Vst3NativeHost.Instance.IsLoadedFor(pluginPath);
            if (!Vst3NativeHost.Instance.EnsureLoaded(pluginPath, sampleRate, channels, out error))
            {
                if (string.IsNullOrEmpty(error))
                {
                    error = Loc.T("插件加载失败（未知错误）");
                }
                return null;
            }

            nint hwnd = CreateWindowExW(
                0u,
                "FurinaVst3EditorWnd",
                Loc.T("VST3 插件界面 - Furina Player"),
                WS_VST3_WINDOW,
                100,
                100,
                640,
                480,
                ownerHwnd,
                IntPtr.Zero,
                GetModuleHandleW(null),
                IntPtr.Zero);

            if (hwnd == IntPtr.Zero)
            {
                if (!wasLoadedForTarget)
                {
                    try { Vst3NativeHost.Instance.UnloadSingleIfNotInChain(pluginPath); } catch { }
                }
                error = Loc.T("创建宿主窗口失败");
                return null;
            }

            if (!Vst3NativeHost.Instance.OpenEditor(hwnd, out int width, out int height, out error))
            {
                DestroyWindow(hwnd);
                if (!wasLoadedForTarget)
                {
                    try { Vst3NativeHost.Instance.UnloadSingleIfNotInChain(pluginPath); } catch { }
                }
                return null;
            }

            int targetW = Math.Max(640, width);
            int targetH = Math.Max(480, height);
            GetWindowRect(hwnd, out RECT wr);
            GetClientRect(hwnd, out RECT cr);
            int nonClientW = (wr.Right - wr.Left) - (cr.Right - cr.Left);
            int nonClientH = (wr.Bottom - wr.Top) - (cr.Bottom - cr.Top);
            if (nonClientW <= 0 || nonClientW > 100) nonClientW = 16;
            if (nonClientH <= 0 || nonClientH > 100) nonClientH = 39;

            int windowW = targetW + nonClientW;
            int windowH = targetH + nonClientH;
            int x = 100;
            int y = 100;

            if (ownerHwnd != IntPtr.Zero && GetWindowRect(ownerHwnd, out RECT ownerRect))
            {
                int ownerW = ownerRect.Right - ownerRect.Left;
                int ownerH = ownerRect.Bottom - ownerRect.Top;
                x = ownerRect.Left + Math.Max(0, (ownerW - windowW) / 2);
                y = ownerRect.Top + Math.Max(0, (ownerH - windowH) / 2);
            }

            SetWindowPos(hwnd, IntPtr.Zero, x, y, windowW, windowH, SWP_NOZORDER);
            ShowWindow(hwnd, SW_SHOW);
            UpdateWindow(hwnd);

            var created = new Vst3EditorWindow(pluginPath, hwnd);
            s_active = created;
            Vst3NativeHost.Instance.EditorResizeRequested += created.OnEditorResizeRequested;
            return created;
        }
        catch (Exception ex)
        {
            error = Loc.F("打开插件界面异常：{0}", ex.Message);
            return null;
        }
    }

    public void BringToFront()
    {
        if (_hwnd != IntPtr.Zero && OperatingSystem.IsWindows())
        {
            SetForegroundWindow(_hwnd);
        }
    }

    public void Close() => CloseInternal();

    public void Dispose() => CloseInternal();

    private void OnEditorResizeRequested(int width, int height)
    {
        void ApplyResize()
        {
            if (_hwnd == IntPtr.Zero || _closed || !OperatingSystem.IsWindows())
            {
                return;
            }
            GetWindowRect(_hwnd, out RECT wr);
            GetClientRect(_hwnd, out RECT cr);
            int nonClientW = (wr.Right - wr.Left) - (cr.Right - cr.Left);
            int nonClientH = (wr.Bottom - wr.Top) - (cr.Bottom - cr.Top);
            if (nonClientW <= 0 || nonClientW > 100) nonClientW = 16;
            if (nonClientH <= 0 || nonClientH > 100) nonClientH = 39;
            SetWindowPos(_hwnd, IntPtr.Zero, wr.Left, wr.Top, width + nonClientW, height + nonClientH, SWP_NOZORDER);
            Vst3NativeHost.Instance.EditorResized(width, height);
        }

        try
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                ApplyResize();
            }
            else
            {
                Dispatcher.UIThread.Post(ApplyResize);
            }
        }
        catch
        {
        }
    }

    private void CloseInternal(bool destroying = false)
    {
        if (!destroying && !Dispatcher.UIThread.CheckAccess())
        {
            try
            {
                Dispatcher.UIThread.Post(() => CloseInternal());
            }
            catch
            {
            }
            return;
        }

        if (_closed)
        {
            return;
        }

        _closed = true;
        if (ReferenceEquals(s_active, this))
        {
            s_active = null;
        }

        Vst3NativeHost.Instance.EditorResizeRequested -= OnEditorResizeRequested;
        try
        {
            Vst3NativeHost.Instance.CloseEditor();
        }
        catch
        {
        }

        nint hwnd = _hwnd;
        _hwnd = IntPtr.Zero;
        if (!destroying && hwnd != IntPtr.Zero && OperatingSystem.IsWindows())
        {
            DestroyWindow(hwnd);
        }

        try
        {
            Closed?.Invoke();
        }
        catch
        {
        }
    }

    private static nint WndProcImpl(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == WM_CLOSE)
        {
            Vst3EditorWindow? active = s_active;
            if (active != null && active._hwnd == hWnd)
            {
                active.CloseInternal();
            }
            return IntPtr.Zero;
        }

        if (msg == WM_DESTROY)
        {
            Vst3EditorWindow? active = s_active;
            if (active != null && active._hwnd == hWnd)
            {
                active.CloseInternal(destroying: true);
            }
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private static void EnsureClassRegistered()
    {
        if (!s_classRegistered)
        {
            WndClassEx wc = new WndClassEx
            {
                cbSize = (uint)Marshal.SizeOf<WndClassEx>(),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc),
                hInstance = GetModuleHandleW(null),
                lpszClassName = "FurinaVst3EditorWnd"
            };
            RegisterClassExW(ref wc);
            s_classRegistered = true;
        }
    }
}
