using System.Runtime.InteropServices;
using System.Windows;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>Monitor geometry in physical pixels.</summary>
internal static class VirtualScreen
{
    /// <summary>The rectangle around all monitors. X and Y are negative with a monitor left of or above the main one.</summary>
    public static Int32Rect Bounds => new(
        NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
        NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

    public static ScreenPoint Pointer =>
        NativeMethods.GetCursorPos(out var point) ? new ScreenPoint(point.X, point.Y) : default;

    /// <summary>The part of the nearest monitor that the taskbar leaves free.</summary>
    public static Int32Rect WorkAreaAt(ScreenPoint place)
    {
        var info = new NativeMethods.MONITORINFO { Size = Marshal.SizeOf(typeof(NativeMethods.MONITORINFO)) };
        var monitor = NativeMethods.MonitorFromPoint(
            new NativeMethods.POINT { X = place.X, Y = place.Y }, NativeMethods.MONITOR_DEFAULTTONEAREST);
        return NativeMethods.GetMonitorInfo(monitor, ref info)
            ? new Int32Rect(info.Work.Left, info.Work.Top, info.Work.Right - info.Work.Left, info.Work.Bottom - info.Work.Top)
            : Bounds;
    }
}
