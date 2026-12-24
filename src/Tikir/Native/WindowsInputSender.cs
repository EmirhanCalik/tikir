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

    public bool CanSend(InputBinding binding) => !OwnWindow.IsTarget(binding);

    public bool Press(InputBinding binding) => Send(binding, down: true);

    public void Release(InputBinding binding) => Send(binding, down: false);

    internal static NativeMethods.INPUT Build(InputBinding binding, bool down, bool buttonsSwapped)
    {
        return binding.IsMouse ? BuildMouse(binding.Kind, down, buttonsSwapped) : BuildKey(binding, down);
    }

    private static bool Send(InputBinding binding, bool down)
    {
        var swapped = binding.IsMouse && NativeMethods.GetSystemMetrics(NativeMethods.SM_SWAPBUTTON) != 0;
        return NativeMethods.SendInput(1, [Build(binding, down, swapped)], InputSize) == 1;
    }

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
