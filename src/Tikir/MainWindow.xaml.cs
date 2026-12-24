using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using Tikir.Core;
using Tikir.Native;
using InputBinding = Tikir.Core.InputBinding;

namespace Tikir;

public partial class MainWindow : Window
{
    private static readonly TimeSpan MinTapGap = TimeSpan.FromMilliseconds(170);

    private readonly AppSettings _settings;
    private readonly string _settingsPath;
    private readonly RepeatEngine _engine;
    private readonly InputRouter _router;
    private readonly InputHook _hook;
    private readonly DispatcherTimer _refresh;
    private readonly DispatcherTimer _listenTimeout;
    private readonly bool _ready;
    private Keycap? _listening;
    private bool _hookFailed;
    private bool _syncing;
    private bool _wasRunning;
    private long _shownCount = -1;
    private DateTime _lastTap;

    public MainWindow(AppSettings settings, string settingsPath)
    {
        _settings = settings;
        _settingsPath = settingsPath;
        _engine = new RepeatEngine(new WindowsInputSender(), new PreciseWaiter(), CreatePlan());
        _router = new InputRouter(_engine, settings.Trigger, settings.Mode, OwnWindow.IsUsing);
        _hook = new InputHook(_router.Handle);

        InitializeComponent();
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => RefreshStatus(), Dispatcher);
        _listenTimeout = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _listenTimeout.Tick += (_, _) => StopListening();

        ApplyTheme();
        HoldOption.IsChecked = settings.Mode == TriggerMode.Hold;
        ToggleOption.IsChecked = settings.Mode == TriggerMode.Toggle;
        LimitBox.Text = settings.Limit.ToString(CultureInfo.InvariantCulture);
        RateSlider.Value = NumberRules.SliderFromRate(settings.Rate);
        ApplyLanguage();
        ModeTrack.SizeChanged += (_, _) => MoveModeThumb(animate: false);
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _ready = true;
        WatchTrigger();
    }

    /// <summary>How long a keycap waits for a key. Settable for tests.</summary>
    internal TimeSpan ListenTime { get; set; } = TimeSpan.FromSeconds(5);

    internal RepeatEngine Engine => _engine;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var round = NativeMethods.DWMWCP_ROUND; // Windows 11 only. Windows 10 ignores it.
        _ = NativeMethods.DwmSetWindowAttribute(
            new WindowInteropHelper(this).Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    protected override void OnClosed(EventArgs e)
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        _refresh.Stop();
        _listenTimeout.Stop();
        _hook.Dispose();
        _engine.Dispose();
        _settings.Save(_settingsPath);
        base.OnClosed(e);
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        // A click on empty space ends number editing.
        base.OnMouseDown(e);
        Keyboard.ClearFocus();
    }

    private string T(string key) => Texts.Get(key, _settings.Language);

    private RepeatPlan CreatePlan() => new(_settings.Output, _settings.Rate, _settings.Limit);

    private void ApplySettings()
    {
        if (!_ready)
        {
            return;
        }

        _engine.Plan = CreatePlan();
        _router.Configure(_settings.Trigger, _settings.Mode);
        _settings.Save(_settingsPath);
        _shownCount = -1; // also redraws the limit next to the counter
        RefreshStatus();
    }

    private void WatchTrigger() =>
        _hookFailed = !_hook.Watch(keyboard: !_settings.Trigger.IsMouse, mouse: _settings.Trigger.IsMouse);

    // Assigning keys

    private void OnAssignTrigger(object sender, RoutedEventArgs e) => Listen(TriggerCap);

    private void OnAssignOutput(object sender, RoutedEventArgs e) => Listen(OutputCap);

    private void Listen(Keycap cap)
    {
        StopListening();
        _listening = cap;
        _router.BeginCapture(input => Dispatcher.BeginInvoke(new Action(() => Assign(cap, input))));
        if (!_hook.Watch(keyboard: true, mouse: true))
        {
            StopListening();
            _hookFailed = true;
            return;
        }

        cap.Legend = T("Listening");
        cap.StartListening(ListenTime);
        _listenTimeout.Interval = ListenTime;
        _listenTimeout.Start();
        RefreshStatus();
    }

    private void Assign(Keycap cap, InputBinding input)
    {
        if (_listening != cap)
        {
            return; // timed out a moment earlier
        }

        if (cap == TriggerCap)
        {
            _settings.Trigger = input;
        }
        else
        {
            _settings.Output = input;
        }

        // Otherwise Space or Enter as trigger would also press the focused keycap.
        Keyboard.ClearFocus();
        ApplySettings();
        StopListening();
        cap.Tap();
    }

    private void StopListening()
    {
        if (_listening is null)
        {
            return;
        }

        _listenTimeout.Stop();
        _router.CancelCapture();
        _listening.StopListening();
        _listening = null;
        ShowLegends();

        // A captured key can still be down. Keep both hooks until its release has been hidden as well.
        Dispatcher.BeginInvoke(new Action(ReleaseExtraHook), DispatcherPriority.Background);
        RefreshStatus();
    }

    private void ReleaseExtraHook()
    {
        if (_listening is not null)
        {
            return;
        }

        if (_router.IsSwallowing)
        {
            var retry = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            retry.Tick += (_, _) =>
            {
                retry.Stop();
                ReleaseExtraHook();
            };
            retry.Start();
            return;
        }

        WatchTrigger();
    }

    private void ShowLegends()
    {
        SetLegend(TriggerCap, _settings.Trigger, "ChangeTrigger");
        SetLegend(OutputCap, _settings.Output, "ChangeOutput");
    }

    private void SetLegend(Keycap cap, InputBinding binding, string actionText)
    {
        if (cap == _listening)
        {
            cap.Legend = T("Listening");
            return;
        }

        cap.Legend = KeyboardLayout.NameOf(binding, _settings.Language);
        AutomationProperties.SetName(cap, T(actionText) + ": " + cap.Legend);
    }

    // Rate, mode and limit

    private void OnRateTyped(object sender, TextChangedEventArgs e)
    {
        if (_syncing || !_ready || !NumberRules.TryParseRate(RateBox.Text, out var rate))
        {
            return;
        }

        _settings.Rate = rate;
        _syncing = true;
        RateSlider.Value = NumberRules.SliderFromRate(rate);
        _syncing = false;
        ApplySettings();
    }

    private void OnRateSlid(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_syncing || !_ready)
        {
            return;
        }

        _settings.Rate = NumberRules.RateFromSlider(e.NewValue);
        ShowRate();
        ApplySettings();
    }

    private void ShowRate()
    {
        _syncing = true;
        RateBox.Text = NumberRules.FormatRate(_settings.Rate, Texts.Culture(_settings.Language));
        _syncing = false;
    }

    private void OnLimitTyped(object sender, TextChangedEventArgs e)
    {
        if (_ready && NumberRules.TryParseLimit(LimitBox.Text, out var limit))
        {
            _settings.Limit = limit;
            ApplySettings();
        }
    }

    private void OnNumberFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        OwnWindow.IsEditingText = true;
        Dispatcher.BeginInvoke(new Action(((TextBox)sender).SelectAll), DispatcherPriority.Input);
    }

    private void OnNumberLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Put back the value in use. Replaces text such as "abc" or "9999".
        OwnWindow.IsEditingText = false;
        ShowRate();
        LimitBox.Text = _settings.Limit.ToString(CultureInfo.InvariantCulture);
    }

    private void OnNumberKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (!_ready)
        {
            return;
        }

        _settings.Mode = ToggleOption.IsChecked == true ? TriggerMode.Toggle : TriggerMode.Hold;
        MoveModeThumb(animate: SystemParameters.ClientAreaAnimation);
        ApplySettings();
    }

    private void MoveModeThumb(bool animate)
    {
        var target = _settings.Mode == TriggerMode.Toggle ? ModeTrack.ActualWidth / 2 : 0;
        ModeThumb.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(animate ? 160 : 0))
        {
            EasingFunction = new QuadraticEase(),
        });
    }

    // Status

    private void RefreshStatus()
    {
        var state = _engine.State;
        var running = state is EngineState.Running or EngineState.Paused;
        if (running != _wasRunning)
        {
            _wasRunning = running;
            TriggerCap.IsActive = running;
            OutputCap.IsActive = running;
            TriggerCap.SetDown(running);
            StopButton.IsEnabled = running;
        }

        var count = _engine.Count;
        if (count != _shownCount)
        {
            // Above about 6 presses per second the keycap keeps a readable pace.
            var now = DateTime.UtcNow;
            if (count > 0 && _shownCount >= 0 && now - _lastTap >= MinTapGap)
            {
                _lastTap = now;
                OutputCap.Tap();
            }

            _shownCount = count;
            var culture = Texts.Culture(_settings.Language);
            CountText.Text = count.ToString("N0", culture);
            CountLabel.Text = _settings.Limit > 0
                ? "/ " + _settings.Limit.ToString("N0", culture) + " " + T("Presses")
                : T("Presses");
        }

        var status = StatusFor(state);
        if (StatusText.Text != status)
        {
            StatusText.Text = status;
        }
    }

    private string StatusFor(EngineState state)
    {
        if (_listening is not null)
        {
            return T("ListeningHint");
        }

        if (_hookFailed)
        {
            return T("HookFailed");
        }

        var hold = _settings.Mode == TriggerMode.Hold;
        var text = state switch
        {
            EngineState.Running => T(hold ? "RunningHold" : "RunningToggle"),
            EngineState.Paused => T(_settings.Output.IsMouse ? "PausedMouse" : "PausedKey"),
            EngineState.LimitReached => T("LimitReached"),
            EngineState.Blocked => T("Blocked"),
            _ => T(hold ? "ReadyHold" : "ReadyToggle"),
        };
        return text.Replace("{0}", TriggerCap.Legend);
    }

    private void OnStop(object sender, RoutedEventArgs e) => _engine.Stop();

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => _router.Reset();

    // Title bar

    private void OnToggleTheme(object sender, RoutedEventArgs e)
    {
        _settings.Theme = _settings.Theme == AppTheme.Dark ? AppTheme.Light : AppTheme.Dark;
        ApplyTheme();
        _settings.Save(_settingsPath);
    }

    private void ApplyTheme()
    {
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri("/Tikir;component/Themes/" + _settings.Theme + ".xaml", UriKind.Relative),
        };
        ShowThemeButton();
    }

    private void ShowThemeButton()
    {
        var dark = _settings.Theme == AppTheme.Dark;
        ThemeButton.Content = dark ? "\uE706" : "\uE708"; // sun or moon
        var action = T(dark ? "ToLight" : "ToDark");
        ThemeButton.ToolTip = action;
        AutomationProperties.SetName(ThemeButton, action);
    }

    private void OnToggleLanguage(object sender, RoutedEventArgs e)
    {
        _settings.Language = _settings.Language == AppLanguage.Turkish ? AppLanguage.English : AppLanguage.Turkish;
        ApplyLanguage();
        _settings.Save(_settingsPath);
    }

    private void ApplyLanguage()
    {
        foreach (var key in Texts.All.Keys)
        {
            Resources["Text." + key] = T(key);
        }

        LanguageButton.Content = _settings.Language == AppLanguage.Turkish ? "TR" : "EN";
        ShowThemeButton();
        ShowLegends();
        ShowRate();
        _shownCount = -1;
        RefreshStatus();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
