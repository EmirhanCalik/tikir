using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>
/// Watches for the trigger with low-level hooks on its own thread. Only the device that is needed is
/// hooked: a mouse trigger never installs a keyboard hook, and the other way round. Events are compared
/// with the trigger and dropped. Nothing is stored.
/// </summary>
public sealed class InputHook : IDisposable
{
    private readonly Func<InputBinding, bool, bool> _handler;
    private readonly Dispatcher _dispatcher;
    private readonly Thread _thread;

    // Fields, so the garbage collector keeps the delegates while Windows holds pointers to them.
    private readonly NativeMethods.HookProc _keyboardProc;
    private readonly NativeMethods.HookProc _mouseProc;
    private IntPtr _keyboardHook;
    private IntPtr _mouseHook;

    /// <param name="handler">Gets the input and whether it is a press. Returns true to hide it from Windows.</param>
    public InputHook(Func<InputBinding, bool, bool> handler)
    {
        _handler = handler;
        _keyboardProc = OnKeyboard;
        _mouseProc = OnMouse;

        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Tikir hook",
            Priority = ThreadPriority.Highest, // all system input waits for the hook, so answer quickly
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        _dispatcher = dispatcher!;
    }

    /// <summary>Installs or removes hooks. Returns false when Windows refuses one, or after Dispose.</summary>
    public bool Watch(bool keyboard, bool mouse) => !_dispatcher.HasShutdownStarted && _dispatcher.Invoke(() =>
        Set(ref _keyboardHook, keyboard, NativeMethods.WH_KEYBOARD_LL, _keyboardProc)
        & Set(ref _mouseHook, mouse, NativeMethods.WH_MOUSE_LL, _mouseProc));

    public void Dispose()
    {
        if (_dispatcher.HasShutdownStarted)
        {
            return;
        }

        Watch(keyboard: false, mouse: false);
        _dispatcher.InvokeShutdown();
        _thread.Join();
    }

    private static bool Set(ref IntPtr hook, bool wanted, int hookId, NativeMethods.HookProc callback)
    {
        if (wanted && hook == IntPtr.Zero)
        {
            hook = NativeMethods.SetWindowsHookEx(hookId, callback, NativeMethods.GetModuleHandle(null), 0);
        }
        else if (!wanted && hook != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(hook);
            hook = IntPtr.Zero;
        }

        return wanted == (hook != IntPtr.Zero);
    }

    private IntPtr OnKeyboard(int code, IntPtr message, IntPtr data)
    {
        const int altGrFakeCtrl = 0x21D; // AltGr also reports a Left Ctrl that nobody pressed
        const int extended = 0x01, released = 0x80;

        if (code >= 0)
        {
            var info = (NativeMethods.KBDLLHOOKSTRUCT)Marshal.PtrToStructure(data, typeof(NativeMethods.KBDLLHOOKSTRUCT));
            if (info.ExtraInfo != WindowsInputSender.Marker
                && info.ScanCode != altGrFakeCtrl
                && info.VkCode is >= 1 and <= 254)
            {
                var key = InputBinding.Key(info.VkCode, info.ScanCode & 0xFF, (info.Flags & extended) != 0);
                if (_handler(key, (info.Flags & released) == 0))
                {
                    return new IntPtr(1);
                }
            }
        }

        return NativeMethods.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private IntPtr OnMouse(int code, IntPtr message, IntPtr data)
    {
        // Mouse moves are by far the most common event. They leave here without any other work.
        if (code >= 0 && TryDecode(message.ToInt32(), out var button, out var isDown))
        {
            var info = (NativeMethods.MSLLHOOKSTRUCT)Marshal.PtrToStructure(data, typeof(NativeMethods.MSLLHOOKSTRUCT));
            if (info.ExtraInfo != WindowsInputSender.Marker)
            {
                if (button == InputKind.X1Button && (info.MouseData >> 16) == 2)
                {
                    button = InputKind.X2Button;
                }

                if (_handler(InputBinding.Mouse(button), isDown))
                {
                    return new IntPtr(1);
                }
            }
        }

        return NativeMethods.CallNextHookEx(IntPtr.Zero, code, message, data);
    }

    private static bool TryDecode(int message, out InputKind button, out bool isDown)
    {
        (button, isDown) = message switch
        {
            0x0201 => (InputKind.LeftButton, true),
            0x0202 => (InputKind.LeftButton, false),
            0x0204 => (InputKind.RightButton, true),
            0x0205 => (InputKind.RightButton, false),
            0x0207 => (InputKind.MiddleButton, true),
            0x0208 => (InputKind.MiddleButton, false),
            0x020B => (InputKind.X1Button, true),
            0x020C => (InputKind.X1Button, false),
            _ => (InputKind.Key, false),
        };
        return button != InputKind.Key;
    }
}
