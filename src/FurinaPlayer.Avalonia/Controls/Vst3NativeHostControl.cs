using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Platform;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Lightweight Win32 child HWND host for embedding native VST3 plugin editor GUIs.
/// </summary>
public class Vst3NativeHostControl : NativeControlHost
{
    private const uint WS_CHILD = 0x40000000;
    private const uint WS_VISIBLE = 0x10000000;
    private const uint WS_CLIPCHILDREN = 0x02000000;
    private const uint WS_CLIPSIBLINGS = 0x04000000;

    private bool _ownsCreatedHandle;

    public IntPtr NativeHandle { get; private set; }

    public event Action<IntPtr>? HandleCreated;
    public event Action? HandleDestroyed;

    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent)
    {
        if (OperatingSystem.IsWindows() && parent.Handle != IntPtr.Zero)
        {
            int width = Math.Max(1, (int)Bounds.Width);
            int height = Math.Max(1, (int)Bounds.Height);
            IntPtr hInstance = GetModuleHandleW(IntPtr.Zero);

            IntPtr hwnd = CreateWindowExW(
                0,
                "STATIC",
                string.Empty,
                WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
                0,
                0,
                width,
                height,
                parent.Handle,
                IntPtr.Zero,
                hInstance,
                IntPtr.Zero);

            if (hwnd != IntPtr.Zero)
            {
                _ownsCreatedHandle = true;
                NativeHandle = hwnd;
                HandleCreated?.Invoke(hwnd);
                return new PlatformHandle(hwnd, "HWND");
            }
        }

        _ownsCreatedHandle = false;
        IPlatformHandle fallback = base.CreateNativeControlCore(parent);
        NativeHandle = fallback.Handle;
        if (NativeHandle != IntPtr.Zero)
        {
            HandleCreated?.Invoke(NativeHandle);
        }
        return fallback;
    }

    protected override void DestroyNativeControlCore(IPlatformHandle control)
    {
        bool hadHandle = NativeHandle != IntPtr.Zero || _ownsCreatedHandle;

        if (_ownsCreatedHandle && OperatingSystem.IsWindows())
        {
            if (control.Handle != IntPtr.Zero)
            {
                DestroyWindow(control.Handle);
            }
            _ownsCreatedHandle = false;
            NativeHandle = IntPtr.Zero;
        }
        else
        {
            NativeHandle = IntPtr.Zero;
            base.DestroyNativeControlCore(control);
        }

        if (hadHandle)
        {
            HandleDestroyed?.Invoke();
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(IntPtr lpModuleName);
}
