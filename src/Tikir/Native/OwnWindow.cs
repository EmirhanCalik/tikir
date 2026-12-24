using System;
using System.Diagnostics;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>
/// Tells whether input would hit Tıkır itself. Clicks go to the window under the pointer,
/// keys go to the foreground window.
/// </summary>
public static class OwnWindow
{
    private static readonly uint ProcessId = GetProcessId();
    private static volatile bool _isEditingText;

    /// <summary>True while a text box in Tıkır has the keyboard. Set from the UI thread.</summary>
    public static bool IsEditingText
    {
        get => _isEditingText;
        set => _isEditingText = value;
    }

    public static bool IsTarget(MacroStep step) => step is { Position: { } place, Output.IsMouse: true }
        ? IsOwn(NativeMethods.WindowFromPoint(new NativeMethods.POINT { X = place.X, Y = place.Y }))
        : IsTarget(step.Output);

    public static bool IsTarget(InputBinding binding)
    {
        if (!binding.IsMouse)
        {
            return IsOwn(NativeMethods.GetForegroundWindow());
        }

        return NativeMethods.GetCursorPos(out var point) && IsOwn(NativeMethods.WindowFromPoint(point));
    }

    /// <summary>
    /// True when a trigger press is really someone using Tıkır: a click on its window,
    /// or typing a number while that same number key is the trigger.
    /// </summary>
    public static bool IsUsing(InputBinding trigger) =>
        IsTarget(trigger) && (trigger.IsMouse || (IsEditingText && IsEditingKey(trigger.VirtualKey)));

    internal static bool IsEditingKey(int virtualKey) => virtualKey
        is >= 0x30 and <= 0x39 // digits
        or >= 0x60 and <= 0x69 // numpad digits
        or 0x6C or 0x6E // numpad separator and decimal
        or 0x08 or 0x09 or 0x0D // Backspace, Tab, Enter
        or >= 0x23 and <= 0x28 // End, Home, arrows
        or 0x2E // Delete
        or 0xBC or 0xBE; // comma, period

    private static bool IsOwn(IntPtr window)
    {
        if (window == IntPtr.Zero)
        {
            return false;
        }

        return NativeMethods.GetWindowThreadProcessId(window, out var owner) != 0 && owner == ProcessId;
    }

    private static uint GetProcessId()
    {
        using var process = Process.GetCurrentProcess();
        return (uint)process.Id;
    }
}
