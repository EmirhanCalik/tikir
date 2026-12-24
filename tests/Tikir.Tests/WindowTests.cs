using System;
using System.IO;
using System.Threading;
using System.Windows;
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
            var settings = new AppSettings
            {
                Trigger = InputBinding.Key(0x86),
                Output = InputBinding.Key(0x87),
                Language = AppLanguage.Turkish,
            };
            var window = new MainWindow(settings, _file) { ShowActivated = false, ShowInTaskbar = false };
            window.Show();
            return window;
        });
    }

    public void Dispose()
    {
        _wpf.Run(_window.Close);
        File.Delete(_file);
    }

    private AppSettings Saved() => AppSettings.Load(_file, new AppSettings());

    private static void Click(ButtonBase button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void Press(InputBinding key)
    {
        foreach (var down in new[] { true, false })
        {
            var input = WindowsInputSender.Build(key, down, false);
            input.Data.Keyboard.ExtraInfo = UIntPtr.Zero;
            Assert.Equal(1u, NativeMethods.SendInput(1, [input], System.Runtime.InteropServices.Marshal.SizeOf(input)));
        }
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
        Assert.Equal(0x85, Saved().Output.VirtualKey);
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
            Assert.Equal(2.5, _window.Engine.Plan.Rate);
            _window.RateBox.Text = "abc";
            Assert.Equal(2.5, _window.Engine.Plan.Rate);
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
            Assert.Equal(500, _window.Engine.Plan.Rate);
        });
    }

    [Fact]
    public void Toggle_mode_runs_from_the_trigger_and_the_stop_button_ends_it()
    {
        _wpf.Run(() => _window.ToggleOption.IsChecked = true);
        Press(InputBinding.Key(0x86));
        Until.True(() => _wpf.Run(() => _window.StopButton.IsEnabled && _window.OutputCap.IsActive), "running");
        _wpf.Run(() => Click(_window.StopButton));
        Until.True(() => _wpf.Run(() => !_window.StopButton.IsEnabled && !_window.OutputCap.IsActive), "stopped");
        Assert.Equal(TriggerMode.Toggle, Saved().Mode);
    }
}
