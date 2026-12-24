using System;
using System.Diagnostics;
using System.Threading;
using Tikir.Core;
using Tikir.Native;
using Xunit;

namespace Tikir.Tests;

public class SendInputTests
{
    [Fact]
    public void Structure_size_matches_the_windows_abi() => Assert.Equal(
        IntPtr.Size == 8 ? 40 : 28, System.Runtime.InteropServices.Marshal.SizeOf(typeof(NativeMethods.INPUT)));

    [Theory]
    [InlineData(InputKind.LeftButton, false, 0x2, 0x4, 0)]
    [InlineData(InputKind.LeftButton, true, 0x8, 0x10, 0)]
    [InlineData(InputKind.RightButton, false, 0x8, 0x10, 0)]
    [InlineData(InputKind.MiddleButton, true, 0x20, 0x40, 0)]
    [InlineData(InputKind.X1Button, false, 0x80, 0x100, 1)]
    [InlineData(InputKind.X2Button, false, 0x80, 0x100, 2)]
    public void Mouse_flags(InputKind button, bool swapped, int down, int up, int data)
    {
        var press = WindowsInputSender.Build(InputBinding.Mouse(button), true, swapped).Data.Mouse;
        var release = WindowsInputSender.Build(InputBinding.Mouse(button), false, swapped).Data.Mouse;
        Assert.Equal(((uint)down, (uint)data), (press.Flags, press.MouseData));
        Assert.Equal(((uint)up, (uint)data), (release.Flags, release.MouseData));
        Assert.Equal(WindowsInputSender.Marker, press.ExtraInfo);
    }

    [Theory]
    [InlineData(0x1B, 0x01, false, 0x8, 0)] // Esc: scan code
    [InlineData(0x25, 0x4B, true, 0x9, 0)] // Left arrow: extended scan code
    [InlineData(0xA1, 0x36, true, 0x8, 0)] // Right Shift: no E0 prefix
    [InlineData(0x13, 0x45, false, 0x0, 0x13)] // Pause: virtual key
    [InlineData(0xB3, 0x00, true, 0x1, 0xB3)] // media key without scan code
    public void Keyboard_flags(int virtualKey, int scanCode, bool extended, int flags, int sentKey)
    {
        var key = InputBinding.Key(virtualKey, scanCode, extended);
        var press = WindowsInputSender.Build(key, true, false).Data.Keyboard;
        var release = WindowsInputSender.Build(key, false, false).Data.Keyboard;
        Assert.Equal(((uint)flags, (ushort)sentKey), (press.Flags, press.Vk));
        Assert.Equal((uint)flags | 0x2, release.Flags);
    }

    [Theory]
    [InlineData(0, 1920)]
    [InlineData(-1920, 4480)]
    [InlineData(-300, 3286)]
    [InlineData(0, 7680)]
    public void Every_pixel_survives_the_trip_through_absolute_coordinates(int start, int size)
    {
        for (var pixel = start; pixel < start + size; pixel++)
        {
            var absolute = WindowsInputSender.ToAbsolute(pixel, start, size);
            Assert.InRange(absolute, 0, 65535);
            Assert.Equal(pixel, start + (int)((long)absolute * size / 65536)); // what Windows does with it
        }
    }

    [Fact]
    public void Places_outside_the_screen_end_at_its_edge()
    {
        Assert.Equal(0, WindowsInputSender.ToAbsolute(-50, 0, 1920));
        Assert.Equal(65535, WindowsInputSender.ToAbsolute(5000, 0, 1920));
    }

    [Fact]
    public void Only_number_editing_keys_count_as_typing()
    {
        Assert.True(OwnWindow.IsEditingKey(0x35)); // 5
        Assert.True(OwnWindow.IsEditingKey(0x08)); // Backspace
        Assert.False(OwnWindow.IsEditingKey(0x75)); // F6
        Assert.False(OwnWindow.IsEditingKey(0x41)); // A
    }

    [Theory]
    [InlineData(0x41, TextEditing.None, false)] // A
    [InlineData(0x41, TextEditing.Number, false)]
    [InlineData(0x41, TextEditing.Name, true)]
    [InlineData(0x35, TextEditing.None, false)] // 5
    [InlineData(0x35, TextEditing.Number, true)]
    public void A_trigger_that_is_being_typed_does_not_run(int key, TextEditing editing, bool typing) =>
        Assert.Equal(typing, OwnWindow.IsTyping(key, editing));
}

public sealed class CueTests
{
    [Fact]
    public void Every_cue_is_a_valid_wave_file()
    {
        foreach (Cue cue in System.Enum.GetValues(typeof(Cue)))
        {
            var bytes = Cues.CreateWave(Cues.Notes(cue));
            Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
            Assert.Equal(bytes.Length - 8, System.BitConverter.ToInt32(bytes, 4));
            Assert.Equal(bytes.Length - 44, System.BitConverter.ToInt32(bytes, 40));
            using var stream = new System.IO.MemoryStream(bytes);
            using var player = new System.Media.SoundPlayer(stream);
            player.Load(); // throws when the header is wrong
        }
    }
}

/// <summary>
/// Real hooks and real SendInput, with F22-F24 only: no normal keyboard has them and no program reacts to them.
/// Needs a desktop session. Skip with --filter Category!=Desktop.
/// </summary>
[Trait("Category", "Desktop")]
[Collection("Desktop")]
public sealed class DesktopTests : IDisposable
{
    private static readonly InputBinding F23 = InputBinding.Key(0x86);
    private static readonly InputBinding F24 = InputBinding.Key(0x87);

    private readonly WindowsInputSender _sender = new();
    private RepeatEngine? _engine;
    private InputHook? _hook;

    public void Dispose()
    {
        _hook?.Dispose();
        _engine?.Dispose();
    }

    private void Start(TriggerMode mode, InputBinding output, double rate = 50, long limit = 0)
    {
        _engine = new RepeatEngine(_sender, new PreciseWaiter(), new RepeatPlan(output, rate, limit));
        var router = new InputRouter(_engine, F23, mode, _ => false);
        _hook = new InputHook(router.Handle);
        Assert.True(_hook.Watch(keyboard: true, mouse: false));
    }

    /// <summary>Sends a key without Tıkır's marker, so it looks like a person pressed it.</summary>
    private static void Physical(InputBinding key, bool down)
    {
        var input = WindowsInputSender.Build(key, down, false);
        input.Data.Keyboard.ExtraInfo = UIntPtr.Zero;
        Assert.Equal(1u, NativeMethods.SendInput(1, [input], System.Runtime.InteropServices.Marshal.SizeOf(input)));
    }

    [Fact]
    public void Watching_after_dispose_does_nothing()
    {
        // The window can close while a request to change the hooks is still queued.
        var hook = new InputHook((_, _) => false);
        hook.Dispose();
        Assert.False(hook.Watch(keyboard: true, mouse: true));
    }

    [Fact]
    public void Holding_the_trigger_repeats_until_release()
    {
        Start(TriggerMode.Hold, F24);
        Physical(F23, true);
        Until.True(() => _engine!.Count >= 5, "repeats");
        Physical(F23, false);
        Until.True(() => !_engine!.IsRunning, "stop on release");
    }

    [Fact]
    public void Trigger_and_output_can_be_the_same_key()
    {
        Start(TriggerMode.Toggle, F23);
        Physical(F23, true);
        Physical(F23, false);
        Until.True(() => _engine!.Count >= 10, "repeats"); // own presses must not toggle it off
        Physical(F23, true);
        Physical(F23, false);
        Until.True(() => !_engine!.IsRunning, "stop on second press");
    }

    [Fact]
    public void Another_program_sees_every_press()
    {
        var seen = 0;
        using var observer = new KeyCounter(0x87, () => Interlocked.Increment(ref seen));
        Start(TriggerMode.Toggle, F24, rate: 200, limit: 60);
        Physical(F23, true);
        Physical(F23, false);
        Until.True(() => _engine!.State == EngineState.LimitReached, "limit");
        Until.True(() => Volatile.Read(ref seen) == 60, "60 presses seen");
    }

    /// <summary>A second, independent keyboard hook that also sees marked input.</summary>
    private sealed class KeyCounter : IDisposable
    {
        private readonly System.Windows.Threading.Dispatcher _dispatcher;
        private readonly NativeMethods.HookProc _proc;
        private IntPtr _hook;

        public KeyCounter(int virtualKey, Action onDown)
        {
            _proc = (code, message, data) =>
            {
                if (code >= 0 && message.ToInt32() == 0x0100 && System.Runtime.InteropServices.Marshal.ReadInt32(data) == virtualKey)
                {
                    onDown();
                }

                return NativeMethods.CallNextHookEx(IntPtr.Zero, code, message, data);
            };
            System.Windows.Threading.Dispatcher? dispatcher = null;
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _proc, NativeMethods.GetModuleHandle(null), 0);
                ready.Set();
                System.Windows.Threading.Dispatcher.Run();
            }) { IsBackground = true };
            thread.Start();
            ready.Wait();
            _dispatcher = dispatcher!;
        }

        public void Dispose()
        {
            _dispatcher.Invoke(() => NativeMethods.UnhookWindowsHookEx(_hook));
            _dispatcher.InvokeShutdown();
        }
    }
}
