using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Tikir.Core;
using Tikir.Native;
using Xunit;

namespace Tikir.Tests;

/// <summary>
/// One WPF application on one STA thread. WPF allows only one per process. This is not <see cref="App"/>,
/// because App opens the real window with the user's settings as soon as its dispatcher runs.
/// </summary>
public sealed class WpfFixture : IDisposable
{
    private static readonly string[] ThemeFiles = ["Dark", "Controls"]; // same order as App.xaml

    private readonly Application _app;
    private readonly Thread _thread;

    public WpfFixture()
    {
        Application? app = null;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (var name in ThemeFiles)
            {
                var source = new Uri($"/Tikir;component/Themes/{name}.xaml", UriKind.Relative);
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = source });
            }

            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        _app = app!;
    }

    public void Run(Action action) => _app.Dispatcher.Invoke(action);

    public T Run<T>(Func<T> action) => _app.Dispatcher.Invoke(action);

    public void Dispose()
    {
        _app.Dispatcher.InvokeShutdown();
        _thread.Join();
    }
}

/// <summary>For tests that take over the mouse or the keyboard. They run on the CI machine, not while someone is working.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RealInputFactAttribute : FactAttribute
{
    public RealInputFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CI") != "true")
        {
            Skip = "Takes over the mouse or the keyboard. Set CI=true to run it.";
        }
    }
}

[Trait("Category", "Desktop")]
[Collection("Desktop")]
public sealed class WindowTests : IClassFixture<WpfFixture>, IDisposable
{
    private readonly WpfFixture _wpf;
    private readonly string _file = Path.Combine(Path.GetTempPath(), "tikir-" + Guid.NewGuid().ToString("N") + ".json");
    private readonly MainWindow _window;

    public WindowTests(WpfFixture wpf)
    {
        _wpf = wpf;
        _window = wpf.Run(() =>
        {
            var settings = new AppSettings { Language = AppLanguage.Turkish };
            settings.Macro.Trigger = InputBinding.Key(0x86);
            settings.Macro.Output = InputBinding.Key(0x87);
            var window = new MainWindow(settings, _file) 
            {
                ShowActivated = false,
                ShowInTaskbar = false,
                OverlayArea = Area,
            };
            window.Show();
            return window;
        });
    }

    public void Dispose()
    {
        _wpf.Run(_window.Close);
        File.Delete(_file);
    }

    // Left of every monitor, so the editor does not cover the screen of whoever runs the tests.
    private static readonly Int32Rect Area = new(-20000, -20000, 1280, 720);

    private PointOverlay Overlay => _window.Overlay!;

    private static ScreenPoint At(int x, int y) => new(Area.X + x, Area.Y + y);

    private AppSettings Saved() => AppSettings.Load(_file, new AppSettings());

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Press(InputBinding key)
    {
        Send(key, down: true);
        Send(key, down: false);
    }

    private static void Send(InputBinding key, bool down)
    {
        var input = WindowsInputSender.Build(key, down, false);
        input.Data.Keyboard.ExtraInfo = UIntPtr.Zero;
        Assert.Equal(1u, NativeMethods.SendInput(1, [input], System.Runtime.InteropServices.Marshal.SizeOf(input)));
    }

    [Fact]
    public void Language_switches_live_and_is_saved()
    {
        _wpf.Run(() =>
        {
            Assert.Equal("Durdur", _window.StopButton.Content);
            Assert.Equal("Basılı tut", _window.HoldOption.Content);
            Click(_window.LanguageButton);
            Assert.Equal("Stop", _window.StopButton.Content);
            Assert.Equal("Ready. Hold F23 to run", _window.StatusText.Text);
            Assert.Equal("EN", _window.LanguageButton.Content);
        });
        Assert.Equal(AppLanguage.English, Saved().Language);
    }

    [Fact]
    public void Theme_switches_live_and_is_saved()
    {
        _wpf.Run(() =>
        {
            var dark = ((SolidColorBrush)_window.Background).Color;
            Click(_window.ThemeButton);
            Assert.NotEqual(dark, ((SolidColorBrush)_window.Background).Color);
        });
        Assert.Equal(AppTheme.Light, Saved().Theme);
    }

    [Fact]
    public void Clicking_a_keycap_and_pressing_a_key_assigns_it()
    {
        _wpf.Run(() => Click(_window.OutputCap));
        Assert.True(_wpf.Run(() => _window.OutputCap.IsListening));
        Press(InputBinding.Key(0x85)); // F22
        Until.True(() => _wpf.Run(() => _window.OutputCap.Legend) == "F22", "new key");
        Assert.False(_wpf.Run(() => _window.OutputCap.IsListening));
        Assert.Equal(0x85, Saved().Macro.Output.VirtualKey);
    }

    [Fact]
    public void Listening_gives_up_and_keeps_the_old_key()
    {
        _wpf.Run(() =>
        {
            _window.ListenTime = TimeSpan.FromMilliseconds(1); // short, so a real key press cannot get in between
            Click(_window.TriggerCap);
            Assert.True(_window.TriggerCap.IsListening);
        });
        Until.True(() => _wpf.Run(() => !_window.TriggerCap.IsListening), "timeout");
        Assert.Equal("F23", _wpf.Run(() => _window.TriggerCap.Legend));
    }

    [Fact]
    public void Typed_numbers_apply_and_bad_text_is_ignored()
    {
        _wpf.Run(() =>
        {
            _window.RateBox.Text = "2,5";
            Assert.Equal(TimeSpan.FromSeconds(0.4), Assert.Single(_window.Engine.Plan.Steps).Interval);
            _window.RateBox.Text = "abc";
            Assert.Equal(TimeSpan.FromSeconds(0.4), Assert.Single(_window.Engine.Plan.Steps).Interval);
            _window.LimitBox.Text = "30";
            Assert.Equal(30, _window.Engine.Plan.Limit);
            Assert.Equal("/ 30 basış", _window.CountLabel.Text);
        });
    }

    [Fact]
    public void Slider_updates_the_number()
    {
        _wpf.Run(() =>
        {
            _window.RateSlider.Value = 1;
            Assert.Equal("500", _window.RateBox.Text);
            Assert.Equal(TimeSpan.FromMilliseconds(2), Assert.Single(_window.Engine.Plan.Steps).Interval);
        });
    }

    [Fact]
    public void Placed_points_become_the_plan_and_are_saved()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true; // no points yet, so the editor opens
            Overlay.AddPoint(At(100, 200));
            Overlay.TimesBox.Text = "3";
            Overlay.WaitBox.Text = "250";
            Overlay.WaitBox.Text = "abc"; // ignored
            Overlay.AddPoint(At(400, 300)); // starts with the settings of the last one
            Overlay.TimesBox.Text = "1";
            Assert.Equal("2 nokta", Overlay.CountText.Text);
            Assert.Equal("Nokta 2", Overlay.PointTitle.Text);
            Click(Overlay.DoneButton);

            Assert.Null(_window.Overlay);
            Assert.Equal("2 nokta", _window.OutputCap.Legend);
            Assert.Equal(Visibility.Hidden, _window.RatePanel.Visibility);
            var steps = _window.Engine.Plan.Steps;
            Assert.Equal(2, steps.Count);
            Assert.Equal((At(100, 200), 3, 250.0), (steps[0].Position, steps[0].Times, steps[0].Interval.TotalMilliseconds));
            Assert.Equal((At(400, 300), 1, 250.0), (steps[1].Position, steps[1].Times, steps[1].Interval.TotalMilliseconds));

            _window.PointerOption.IsChecked = true;
            Assert.Null(Assert.Single(_window.Engine.Plan.Steps).Position);
            _window.PointsOption.IsChecked = true; // the points are still there
            Assert.Equal(2, _window.Engine.Plan.Steps.Count);
        });
        Assert.True(Saved().Macro.UsePoints);
        Assert.Equal(2, Saved().Macro.Points.Count);
    }

    [Fact]
    public void Closing_the_editor_without_points_goes_back_to_the_pointer()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(5, 5));
            Click(Overlay.ClearButton);
            Overlay.Close();
            Assert.True(_window.PointerOption.IsChecked);
            Assert.Equal("F24", _window.OutputCap.Legend);
        });
        Assert.False(Saved().Macro.UsePoints);
    }

    [Fact]
    public void Markers_sit_on_their_pixel_and_can_be_moved_and_removed()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(100, 200));
            Overlay.AddPoint(At(640, 360));
            Overlay.AddPoint(At(5000, 5000)); // outside: moved to the last pixel
            Overlay.UpdateLayout();
            Assert.Equal(At(640, 360), PixelUnder(Overlay.AllMarkers[1]));

            Overlay.Select(1);
            Overlay.MoveSelected(-10, 1);
            Overlay.UpdateLayout();
            Assert.Equal(At(630, 361), PixelUnder(Overlay.AllMarkers[1]));

            Overlay.Select(0);
            Click(Overlay.RemoveButton);
            Assert.Equal(2, Overlay.AllMarkers.Count);
            Assert.Equal(1, Overlay.AllMarkers[0].Number);
            Overlay.Close();
            Assert.Equal(At(630, 361), _window.Engine.Plan.Steps[0].Position);
            Assert.Equal(At(1279, 719), _window.Engine.Plan.Steps[1].Position);
        });
    }

    [Fact]
    public void A_point_gets_its_own_key_and_the_trigger_rests_meanwhile()
    {
        _wpf.Run(() =>
        {
            _window.ToggleOption.IsChecked = true;
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(50, 50));
        });
        Press(InputBinding.Key(0x86)); // the trigger
        _wpf.Run(() => Click(Overlay.PointCap));
        Press(InputBinding.Key(0x85));
        Until.True(() => _wpf.Run(() => Overlay.PointCap.Legend) == "F22", "key of the point");
        Assert.False(_window.Engine.IsRunning);
        _wpf.Run(() =>
        {
            Overlay.Close();
            Assert.Equal(0x85, Assert.Single(_window.Engine.Plan.Steps).Output.VirtualKey);
        });
    }

    [Fact]
    public void The_shortcut_opens_and_closes_the_editor()
    {
        var handle = _wpf.Run(() => new System.Windows.Interop.WindowInteropHelper(_window).Handle);
        void Shortcut() => _wpf.Run(() => SendMessage(handle, NativeMethods.WM_HOTKEY, new IntPtr(1), IntPtr.Zero));
        Shortcut();
        Assert.NotNull(_wpf.Run(() => _window.Overlay));
        Shortcut();
        Assert.Null(_wpf.Run(() => _window.Overlay));
    }

    [Fact]
    public void Dragging_a_marker_moves_its_point()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(100, 200));
            var pixels = VisualTreeHelper.GetDpi(Overlay).DpiScaleX;
            Overlay.AllMarkers[0].RaiseEvent(new DragDeltaEventArgs(30 / pixels, -15 / pixels));
            Overlay.UpdateLayout();
            Assert.Equal(At(130, 185), PixelUnder(Overlay.AllMarkers[0]));
            Overlay.Close();
            Assert.Equal(At(130, 185), Assert.Single(_window.Engine.Plan.Steps).Position);
        });
    }

    [Fact]
    public void Growing_marker_keeps_the_scale_that_dragging_is_measured_in()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(100, 200));
        });
        var widths = new List<double>();
        for (var i = 0; i < 20; i++)
        {
            widths.Add(_wpf.Run(() => Overlay.AllMarkers[0].TransformToAncestor(Overlay)
                .TransformBounds(new Rect(0, 0, PointMarker.Diameter, PointMarker.Diameter)).Width));
            Thread.Sleep(10);
        }

        Assert.All(widths, width => Assert.Equal(PointMarker.Diameter, width, 3));
    }

    [Fact]
    public void Click_target_reports_where_it_was_clicked()
    {
        // Checks the helper of the next test without touching the mouse.
        using var target = new ClickTarget(-20000, -20000);
        Assert.Empty(target.Clicks);
        SendMessage(target.Window, 0x0201, new IntPtr(1), new IntPtr((40 << 16) | 30)); // WM_LBUTTONDOWN at 30, 40
        Until.True(() => target.Clicks == ClickTarget.At(new ScreenPoint(-19970, -19960)), "click reported");
    }

    [RealInputFact]
    public void Real_mouse_places_and_drags_a_point_and_the_macro_clicks_there()
    {
        var sender = new WindowsInputSender();
        using var target = new ClickTarget(0, 0);
        _wpf.Run(() =>
        {
            _window.Left = -5000;
            _window.OverlayArea = new Int32Rect(0, 0, 900, 600);
            _window.PointsOption.IsChecked = true;
        });

        var first = new MacroStep(InputBinding.LeftClick, new ScreenPoint(300, 400), 1, TimeSpan.Zero);
        for (var i = 0; i < 2; i++) // a fast double click still adds one point
        {
            sender.Press(first);
            sender.Release(first);
        }

        Until.True(() => _wpf.Run(() => Overlay.AllMarkers.Any(m => m.IsMouseOver)), "marker under the mouse");
        Assert.Equal(first.Position, Assert.Single(_wpf.Run(() => Overlay.AllMarkers.Select(PixelUnder).ToList())));

        sender.Press(first);
        Thread.Sleep(100);
        Assert.True(SetCursorPos(330, 410));
        Thread.Sleep(100);
        Assert.True(SetCursorPos(350, 420));
        Thread.Sleep(100);
        sender.Release(first);
        var moved = new ScreenPoint(350, 420);
        Thread.Sleep(300);
        Assert.Equal(moved, Assert.Single(_wpf.Run(() => Overlay.AllMarkers.Select(PixelUnder).ToList())));

        _wpf.Run(() =>
        {
            Overlay.Close();
            _window.LimitBox.Text = "3";
        });
        Assert.Empty(target.Clicks); // the editor kept every click to itself
        Assert.True(SetCursorPos(10, 10));
        _window.Engine.Start();
        Until.True(() => _window.Engine.State == EngineState.LimitReached, "limit reached");
        var place = ClickTarget.At(moved);
        Until.True(() => target.Clicks.Length >= (place.Length * 3) + 2, "three clicks on the other program");
        Assert.Equal(string.Join(" ", place, place, place), target.Clicks);
    }

    private void Choose(int item) => _window.CreateMacroMenu().Items.OfType<MenuItem>().ElementAt(item)
        .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

    private string[] MenuTexts() => _window.CreateMacroMenu().Items.OfType<MenuItem>().Select(i => (string)i.Header).ToArray();

    [Fact]
    public void Each_saved_macro_keeps_its_own_values()
    {
        _wpf.Run(() =>
        {
            _window.RateBox.Text = "25";
            _window.LimitBox.Text = "7";
            _window.ToggleOption.IsChecked = true;
            Choose(1); // Makro 1 is item 0, New macro is item 1
            Assert.Equal("Makro 2", _window.NameBox.Text);
            _window.NameBox.Text = "Balık_tut";
            _window.FinishRename(keep: true);
            Assert.Equal("Balık_tut", _window.MacroName.Text);
            Assert.Equal(("10", "0", true), (_window.RateBox.Text, _window.LimitBox.Text, _window.HoldOption.IsChecked == true));
            Assert.Equal("F6", _window.TriggerCap.Legend);
            _window.RateBox.Text = "3";

            Choose(0);
            Assert.Equal("Makro 1", _window.MacroName.Text);
            Assert.Equal(("25", "7", true), (_window.RateBox.Text, _window.LimitBox.Text, _window.ToggleOption.IsChecked == true));
            Assert.Equal("F23", _window.TriggerCap.Legend);
            Assert.Equal(7, _window.Engine.Plan.Limit);
            Assert.Equal(0x87, Assert.Single(_window.Engine.Plan.Steps).Output.VirtualKey);
        });
        Assert.Equal("Makro 1:25|Balık_tut:3", string.Join("|", Saved().Macros.Select(m => m.Name + ":" + m.Rate)));
        Assert.Equal(0, Saved().Selected);
    }

    [Fact]
    public void Only_the_macro_in_use_listens_to_its_trigger()
    {
        _wpf.Run(() =>
        {
            _window.ToggleOption.IsChecked = true;
            Choose(2); // a copy, in use from now on
            Click(_window.TriggerCap);
        });
        Press(InputBinding.Key(0x85));
        Until.True(() => _wpf.Run(() => _window.TriggerCap.Legend) == "F22", "new trigger");
        Press(InputBinding.Key(0x86)); // the trigger of Makro 1
        Thread.Sleep(100);
        Assert.False(_window.Engine.IsRunning);
        Press(InputBinding.Key(0x85));
        Until.True(() => _window.Engine.IsRunning, "running");

        _wpf.Run(() => Choose(0)); // changing the macro stops the run
        Assert.False(_window.Engine.IsRunning);
        Assert.Equal(0, _window.Engine.Count);
        Press(InputBinding.Key(0x86));
        Until.True(() => _window.Engine.IsRunning, "Makro 1 running");
    }

    [Fact]
    public void Points_belong_to_their_macro()
    {
        _wpf.Run(() =>
        {
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(10, 20));
            Choose(1); // closes the editor and keeps the point in Makro 1
            Assert.Null(_window.Overlay);
            Assert.True(_window.PointerOption.IsChecked);
            Assert.Equal(Visibility.Visible, _window.RatePanel.Visibility);
            Choose(0);
            Assert.Null(_window.Overlay);
            Assert.True(_window.PointsOption.IsChecked);
            Assert.Equal("1 nokta", _window.OutputCap.Legend);
            Assert.Equal(At(10, 20), Assert.Single(_window.Engine.Plan.Steps).Position);
        });
    }

    [Fact]
    public void Deleting_a_macro_asks_first_and_the_last_one_stays()
    {
        _wpf.Run(() =>
        {
            Assert.False(_window.CreateMacroMenu().Items.OfType<MenuItem>().Last().IsEnabled);
            Choose(1);
            var remove = _window.CreateMacroMenu().Items.OfType<MenuItem>().Last();
            Assert.True(remove.StaysOpenOnClick);
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("Silmek için yeniden tıkla", remove.Header);
            Assert.Equal(6, MenuTexts().Length);
            remove.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal("Makro 1", MenuTexts()[0]);
            Assert.Equal(5, MenuTexts().Length);
            Assert.Equal("Makro 1", _window.MacroName.Text);
        });
        Assert.Single(Saved().Macros);
    }

    [Fact]
    public void Renaming_can_be_cancelled_and_an_empty_name_is_ignored()
    {
        _wpf.Run(() =>
        {
            foreach (var (text, keep, expected) in new[] { ("Yeni", false, "Makro 1"), ("  ", true, "Makro 1"), ("Yeni", true, "Yeni") })
            {
                Choose(3);
                Assert.Equal(Visibility.Visible, _window.NameBox.Visibility);
                _window.NameBox.Text = text;
                _window.FinishRename(keep);
                Assert.Equal(Visibility.Visible, _window.MacroButton.Visibility);
                Assert.Equal(expected, _window.MacroName.Text);
            }
        });
        Assert.Equal("Yeni", Saved().Macro.Name);
    }

    private ScreenPoint PixelUnder(PointMarker marker)
    {
        // Not marker.PointToScreen: it rounds the centre of a pixel up to the next one.
        var corner = Overlay.PointToScreen(new Point(0, 0));
        var centre = marker.TransformToAncestor(Overlay).Transform(new Point(PointMarker.Diameter / 2, PointMarker.Diameter / 2));
        var scale = VisualTreeHelper.GetDpi(Overlay).DpiScaleX;
        return new ScreenPoint((int)Math.Floor(corner.X + (centre.X * scale)), (int)Math.Floor(corner.Y + (centre.Y * scale)));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetCursorPos(int x, int y);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private void Shortcut(int id) => _wpf.Run(() => SendMessage(
        new System.Windows.Interop.WindowInteropHelper(_window).Handle, NativeMethods.WM_HOTKEY, new IntPtr(id), IntPtr.Zero));

    [Fact]
    public void Emergency_off_stops_the_macro_and_its_trigger_until_turned_on()
    {
        _wpf.Run(() => _window.ToggleOption.IsChecked = true);
        Press(InputBinding.Key(0x86));
        Until.True(() => _window.Engine.IsRunning, "running");
        Shortcut(MainWindow.TurnOffHotKeyId);
        Assert.False(_window.Engine.IsRunning);

        Shortcut(MainWindow.TurnOffHotKeyId); // twice in a hurry stays off
        Press(InputBinding.Key(0x86));
        Thread.Sleep(100);
        Assert.False(_window.Engine.IsRunning);
        Assert.Equal(("Kapalı. Tetikleyici çalışmaz", "Makroları aç"), _wpf.Run(() => (_window.StatusText.Text, _window.OffLabel.Text)));

        _wpf.Run(() => Click(_window.OffButton));
        Assert.Equal("Acil kapat", _wpf.Run(() => _window.OffLabel.Text));
        Press(InputBinding.Key(0x86));
        Until.True(() => _window.Engine.IsRunning, "running again");
        _wpf.Run(() => Click(_window.OffButton));
        Assert.False(_window.Engine.IsRunning);
    }

    [Fact]
    public void Emergency_off_survives_another_macro_and_closes_the_editor()
    {
        _wpf.Run(() =>
        {
            Choose(2); // a copy with the same trigger
            _window.PointsOption.IsChecked = true;
            Overlay.AddPoint(At(10, 20));
        });
        Shortcut(MainWindow.TurnOffHotKeyId);
        _wpf.Run(() =>
        {
            Assert.Null(_window.Overlay);
            Choose(0);
        });
        Press(InputBinding.Key(0x86));
        Thread.Sleep(100);
        Assert.Equal(0, _window.Engine.Count);
        Assert.Equal("Kapalı. Tetikleyici çalışmaz", _wpf.Run(() => _window.StatusText.Text));
    }

    [RealInputFact]
    public void Emergency_shortcut_works_while_the_macro_presses_shift()
    {
        _wpf.Run(() =>
        {
            _window.ToggleOption.IsChecked = true;
            _window.RateBox.Text = "200";
            Click(_window.OutputCap);
        });
        Press(InputBinding.Key(0xA0, 0x2A));
        Until.True(() => _window.Engine.Plan.Steps[0].Output.VirtualKey == 0xA0, "Shift assigned");
        Until.True(() => _wpf.Run(() => _window.TriggerCap.Legend) == "F23", "trigger back");
        Press(InputBinding.Key(0x86));
        Until.True(() => _window.Engine.Count > 5, "running");
        Send(InputBinding.Key(0xA2, 0x1D), down: true);
        Press(InputBinding.Key(0x78, 0x43));
        Send(InputBinding.Key(0xA2, 0x1D), down: false);
        Until.True(() => !_window.Engine.IsRunning, "stopped by Ctrl + F9");
    }

    [Fact]
    public void Next_macro_shortcut_goes_round()
    {
        Shortcut(MainWindow.NextHotKeyId); // only one macro: nothing to do
        Assert.Equal("Makro 1", _wpf.Run(() => _window.MacroName.Text));
        _wpf.Run(() => Choose(1));
        foreach (var expected in new[] { "Makro 1", "Makro 2", "Makro 1" })
        {
            Shortcut(MainWindow.NextHotKeyId);
            Assert.Equal(expected, _wpf.Run(() => _window.MacroName.Text));
        }

        Assert.Equal(0, Saved().Selected);
    }

    [Fact]
    public void Window_stays_on_top_except_over_the_point_editor()
    {
        _wpf.Run(() =>
        {
            Click(_window.PinButton);
            Assert.True(_window.Topmost);
            _window.PointsOption.IsChecked = true;
            Assert.False(_window.Topmost);
            Overlay.Close();
            Assert.True(_window.Topmost);
        });
        Assert.True(Saved().OnTop);
        _wpf.Run(() => Click(_window.PinButton));
        Assert.False(_wpf.Run(() => _window.Topmost));
        Assert.False(Saved().OnTop);
    }

    [Fact]
    public void Sounds_play_only_when_turned_on()
    {
        var played = new List<Cue>();
        _wpf.Run(() =>
        {
            _window.CuePlayer = played.Add;
            _window.ToggleOption.IsChecked = true;
        });
        Shortcut(MainWindow.TurnOffHotKeyId);
        Assert.Empty(played);

        _wpf.Run(() =>
        {
            Click(_window.OffButton);
            Click(_window.SoundButton);
        });
        Assert.True(Saved().Sounds);
        Press(InputBinding.Key(0x86));
        Until.True(() => _wpf.Run(() => played.Count) == 2, "start sound");
        Shortcut(MainWindow.TurnOffHotKeyId);
        Assert.Equal([Cue.Start, Cue.Start, Cue.Stop, Cue.Off], _wpf.Run(() => played.ToArray()));
    }

    [Fact]
    public void Toggle_mode_runs_from_the_trigger_and_the_stop_button_ends_it()
    {
        _wpf.Run(() => _window.ToggleOption.IsChecked = true);
        Press(InputBinding.Key(0x86));
        Until.True(() => _wpf.Run(() => _window.StopButton.IsEnabled && _window.OutputCap.IsActive), "running");
        _wpf.Run(() => Click(_window.StopButton));
        Until.True(() => _wpf.Run(() => !_window.StopButton.IsEnabled && !_window.OutputCap.IsActive), "stopped");
        Assert.Equal(TriggerMode.Toggle, Saved().Macro.Mode);
    }
}
