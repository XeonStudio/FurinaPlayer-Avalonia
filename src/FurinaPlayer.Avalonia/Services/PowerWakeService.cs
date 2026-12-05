using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FurinaPlayer.Avalonia.Services;

/// <summary>
/// Cross-platform guarded system sleep prevention service for uninterrupted audio playback.
/// Uses Win32 SetThreadExecutionState on Windows and safely no-ops on other platforms.
/// </summary>
public static class PowerWakeService
{
    [Flags]
    private enum ExecutionState : uint
    {
        ES_SYSTEM_REQUIRED = 0x00000001,
        ES_DISPLAY_REQUIRED = 0x00000002,
        ES_USER_PRESENT = 0x00000004,
        ES_AWAYMODE_REQUIRED = 0x00000040,
        ES_CONTINUOUS = 0x80000000
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private static readonly object _lock = new();
    private static bool _isWakeLocked;

    public static void SetKeepAwake(bool enable)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        lock (_lock)
        {
            try
            {
                if (enable)
                {
                    if (!_isWakeLocked)
                    {
                        SetThreadExecutionState(ExecutionState.ES_CONTINUOUS | ExecutionState.ES_SYSTEM_REQUIRED);
                        _isWakeLocked = true;
                        Debug.WriteLine("[PowerWakeService] System keep-awake enabled.");
                    }
                }
                else
                {
                    if (_isWakeLocked)
                    {
                        SetThreadExecutionState(ExecutionState.ES_CONTINUOUS);
                        _isWakeLocked = false;
                        Debug.WriteLine("[PowerWakeService] System keep-awake released.");
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[PowerWakeService] Error toggling execution state: {ex.Message}");
            }
        }
    }
}
