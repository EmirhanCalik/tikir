using System;
using System.Runtime.InteropServices;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>Sends keys and clicks through SendInput.</summary>
public sealed class WindowsInputSender : IInputSender
{
    /// <summary>
    /// Tag on everything Tıkır sends. The hook skips tagged events, so the trigger and the
    /// output can be the same key.
    /// </summary>
    internal static readonly UIntPtr Marker = new(0x54494B52);

    private static readonly int InputSize = Marshal.SizeOf(typeof(NativeMethods.INPUT));

    public bool CanSend(MacroStep target) => !OwnWindow.IsTarget(target);

    public bool Press(MacroStep target)
    {
        // Move and press go out as one batch, so the user's own mouse cannot get in between.
        var press = BuildNow(target.Output, down: true);
        return target.Position is { } place ? Send(BuildMove(place), press) : Send(press);
    }

    public void Release(MacroStep target) => Send(BuildNow(target.Output, down: false));

    internal static NativeMethods.INPUT Build(InputBinding binding, bool down, bool buttonsSwapped)
    {
        return binding.IsMouse ? BuildMouse(binding.Kind, down, buttonsSwapped) : BuildKey(binding, down);
    }

    /// <summary>
    /// Windows wants 0 to 65535 across all monitors and rounds down when it converts back,
    /// so this rounds up to end on exactly the wanted pixel.
    /// </summary>
    internal static int ToAbsolute(int pixel, int start, int size) =>
        (int)Math.Min(65535, Math.Max(0, (((long)(pixel - start) * 65536) + size - 1) / size));

    private static NativeMethods.INPUT BuildMove(ScreenPoint place)
    {
        var screen = VirtualScreen.Bounds;
        var input = new NativeMethods.INPUT { Type = NativeMethods.INPUT_MOUSE };
        input.Data.Mouse = new NativeMethods.MOUSEINPUT
        {
            X = ToAbsolute(place.X, screen.X, screen.Width),
            Y = ToAbsolute(place.Y, screen.Y, screen.Height),
            Flags = NativeMethods.MOUSEEVENTF_MOVE | NativeMethods.MOUSEEVENTF_ABSOLUTE | NativeMethods.MOUSEEVENTF_VIRTUALDESK,
            ExtraInfo = Marker,
        };
        return input;
    }

    private static NativeMethods.INPUT BuildNow(InputBinding binding, bool down) =>
        Build(binding, down, binding.IsMouse && NativeMethods.GetSystemMetrics(NativeMethods.SM_SWAPBUTTON) != 0);

    private static bool Send(params NativeMethods.INPUT[] inputs) =>
        NativeMethods.SendInput((uint)inputs.Length, inputs, InputSize) == inputs.Length;

    private static NativeMethods.INPUT BuildMouse(InputKind button, bool down, bool buttonsSwapped)
    {
        // SendInput presses physical buttons. For left-handed users Windows swaps them afterwards.
        if (buttonsSwapped)
        {
            button = button switch
            {
                InputKind.LeftButton => InputKind.RightButton,
                InputKind.RightButton => InputKind.LeftButton,
                _ => button,
            };
        }

        var (downFlag, data) = button switch
        {
            InputKind.LeftButton => (0x0002u, 0u),
            InputKind.RightButton => (0x0008u, 0u),
            InputKind.MiddleButton => (0x0020u, 0u),
            InputKind.X1Button => (0x0080u, 1u),
            InputKind.X2Button => (0x0080u, 2u),
            _ => throw new ArgumentOutOfRangeException(nameof(button)),
        };

        var input = new NativeMethods.INPUT { Type = NativeMethods.INPUT_MOUSE };
        input.Data.Mouse = new NativeMethods.MOUSEINPUT
        {
            Flags = down ? downFlag : downFlag << 1, // every "up" flag is the next bit
            MouseData = data,
            ExtraInfo = Marker,
        };
        return input;
    }

    private static NativeMethods.INPUT BuildKey(InputBinding key, bool down)
    {
        const int pause = 0x13, printScreen = 0x2C, numLock = 0x90, rightShift = 0xA1;

        // Many games read scan codes and ignore virtual keys. These three keys have
        // irregular scan codes, so they go out as virtual keys.
        var useScanCode = key.ScanCode != 0 && key.VirtualKey is not (pause or printScreen or numLock);
        var flags = down ? 0u : NativeMethods.KEYEVENTF_KEYUP;
        if (useScanCode)
        {
            flags |= NativeMethods.KEYEVENTF_SCANCODE;
        }

        // The hook reports Right Shift as extended, but its scan code has no E0 prefix.
        if (key.Extended && key.VirtualKey != rightShift)
        {
            flags |= NativeMethods.KEYEVENTF_EXTENDEDKEY;
        }

        var input = new NativeMethods.INPUT { Type = NativeMethods.INPUT_KEYBOARD };
        input.Data.Keyboard = new NativeMethods.KEYBDINPUT
        {
            Vk = useScanCode ? (ushort)0 : (ushort)key.VirtualKey,
            Scan = (ushort)key.ScanCode,
            Flags = flags,
            ExtraInfo = Marker,
        };
        return input;
    }
}
