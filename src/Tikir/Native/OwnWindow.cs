using System;
using System.Diagnostics;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>What someone is typing in Tıkır right now.</summary>
public enum TextEditing
{
    None,
    Number,
    Name,
}

/// <summary>
/// Tells whether input would hit Tıkır itself. Clicks go to the window under the pointer,
/// keys go to the foreground window.
/// </summary>
public static class OwnWindow
{
    private static readonly uint ProcessId = GetProcessId();
    private static volatile TextEditing _editing;

    /// <summary>The kind of text box in Tıkır that has the keyboard. Set from the UI thread.</summary>
    public static TextEditing Editing
    {
        get => _editing;
        set => _editing = value;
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
    /// or typing in it while the trigger is a key that belongs to the typing.
    /// </summary>
    public static bool IsUsing(InputBinding trigger) =>
        IsTarget(trigger) && (trigger.IsMouse || IsTyping(trigger.VirtualKey, _editing));

    internal static bool IsTyping(int virtualKey, TextEditing editing) =>
        editing == TextEditing.Name || (editing == TextEditing.Number && IsEditingKey(virtualKey));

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
