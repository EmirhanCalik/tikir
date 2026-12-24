using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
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
    private const string PointsShortcut = "Ctrl + F8";
    private const string NextShortcut = "Ctrl + F7";
    private const string TurnOffShortcut = "Ctrl + F9";
    private const uint F7 = 0x76, F8 = 0x77, F9 = 0x78;

    // Window messages carry these ids. The emergency shortcut also works with Shift or Alt down,
    // because a macro can be pressing one of them at that moment.
    internal const int PointsHotKeyId = 1, NextHotKeyId = 2, TurnOffHotKeyId = 3;
    private static readonly uint[] TurnOffExtras =
        [0, NativeMethods.MOD_SHIFT, NativeMethods.MOD_ALT, NativeMethods.MOD_SHIFT | NativeMethods.MOD_ALT];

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
    private Action<InputBinding>? _assign;
    private Action? _listenDone;
    private PointOverlay? _overlay;
    private volatile bool _editingPoints; // read on the hook thread
    private bool _pointsShortcutWorks;
    private bool _nextShortcutWorks;
    private bool _turnOffShortcutWorks;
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
        _router = new InputRouter(_engine, Macro.Trigger, Macro.Mode, input => _editingPoints || OwnWindow.IsUsing(input));
        _hook = new InputHook(_router.Handle);

        InitializeComponent();
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(50), DispatcherPriority.Normal, (_, _) => RefreshStatus(), Dispatcher);
        _listenTimeout = new DispatcherTimer(DispatcherPriority.Normal, Dispatcher);
        _listenTimeout.Tick += (_, _) => StopListening();

        ApplyTheme();
        ApplyOnTop();
        NameBox.MaxLength = Macro.MaxNameLength;
        ShowMacro();
        ApplyLanguage();
        ModeTrack.SizeChanged += (_, _) => MoveModeThumb(animate: false);
        PlaceTrack.SizeChanged += (_, _) => MovePlaceThumb(animate: false);
        SystemEvents.SessionSwitch += OnSessionSwitch;
        _ready = true;
        WatchTrigger();
    }

    /// <summary>How long a keycap waits for a key. Settable for tests.</summary>
    internal TimeSpan ListenTime { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>What the point editor covers. Null means every monitor. Settable for tests.</summary>
    internal Int32Rect? OverlayArea { get; set; }

    /// <summary>Plays a sound. Settable for tests.</summary>
    internal Action<Cue> CuePlayer { get; set; } = Cues.Play;

    internal RepeatEngine Engine => _engine;

    internal PointOverlay? Overlay => _overlay;

    private Macro Macro => _settings.Macro;

    internal static string CountPoints(int count, AppLanguage language) => count == 1
        ? Texts.Get("OnePoint", language)
        : Texts.Get("PointCount", language).Replace("{0}", count.ToString(CultureInfo.InvariantCulture));

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = (HwndSource)PresentationSource.FromVisual(this);
        source.AddHook(OnWindowMessage);
        _pointsShortcutWorks = RegisterShortcut(source.Handle, PointsHotKeyId, F8);
        _nextShortcutWorks = RegisterShortcut(source.Handle, NextHotKeyId, F7);
        for (var i = 0; i < TurnOffExtras.Length; i++)
        {
            _turnOffShortcutWorks |= RegisterShortcut(source.Handle, TurnOffHotKeyId + i, F9, TurnOffExtras[i]) && i == 0;
        }

        ShowPlace();
        ShowShortcuts();
        var round = NativeMethods.DWMWCP_ROUND; // Windows 11 only. Windows 10 ignores it.
        _ = NativeMethods.DwmSetWindowAttribute(
            source.Handle, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        base.OnClosing(e);
        FinishRename(keep: true);
        for (var id = PointsHotKeyId; id < TurnOffHotKeyId + TurnOffExtras.Length; id++)
        {
            NativeMethods.UnregisterHotKey(new WindowInteropHelper(this).Handle, id);
        }

        _overlay?.Close();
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

    private static bool RegisterShortcut(IntPtr window, int id, uint key, uint extra = 0) =>
        NativeMethods.RegisterHotKey(window, id, NativeMethods.MOD_CONTROL | NativeMethods.MOD_NOREPEAT | extra, key);

    private string T(string key) => Texts.Get(key, _settings.Language);

    private RepeatPlan CreatePlan() => Macro.UsePoints
        ? new RepeatPlan(Macro.Points, Macro.Limit)
        : new RepeatPlan(Macro.Output, Macro.Rate, Macro.Limit);

    private void ApplySettings()
    {
        if (!_ready)
        {
            return;
        }

        _engine.Plan = CreatePlan();
        _router.Configure(Macro.Trigger, Macro.Mode);
        _settings.Save(_settingsPath);
        _shownCount = -1; // also redraws the limit next to the counter
        RefreshStatus();
    }

    // Saved macros

    private void OnMacroMenu(object sender, RoutedEventArgs e)
    {
        var menu = CreateMacroMenu();
        menu.PlacementTarget = MacroButton;
        menu.Placement = PlacementMode.Bottom;
        menu.Width = MacroButton.ActualWidth;
        menu.IsOpen = true;
    }

    internal ContextMenu CreateMacroMenu()
    {
        var menu = new ContextMenu { Style = (Style)FindResource("MacroMenu") };
        for (var i = 0; i < _settings.Macros.Count; i++)
        {
            var index = i;
            var macro = _settings.Macros[i];
            var item = AddItem(menu, macro.Name, () => ChangeMacro(() => _settings.Selected = index));
            item.IsChecked = i == _settings.Selected;
            item.InputGestureText = KeyboardLayout.NameOf(macro.Trigger, _settings.Language);
        }

        menu.Items.Add(new Separator { Style = (Style)FindResource("MacroMenuLine") });
        var hasRoom = _settings.Macros.Count < AppSettings.MaxMacros;
        AddItem(menu, T("NewMacro"), () => AddMacro(_settings.AddMacro)).IsEnabled = hasRoom;
        AddItem(menu, T("CopyMacro"), () => AddMacro(_settings.CopyMacro)).IsEnabled = hasRoom;
        AddItem(menu, T("RenameMacro"), StartRename);

        MenuItem? remove = null;
        var sure = false;
        remove = AddItem(menu, T("RemoveMacro"), () =>
        {
            if (sure)
            {
                ChangeMacro(() => _settings.RemoveMacro());
                return;
            }

            sure = true; // there is no undo, so the first click only asks
            remove!.Header = T("RemoveMacroSure");
            remove.StaysOpenOnClick = false;
        });
        remove.StaysOpenOnClick = true;
        remove.IsEnabled = _settings.Macros.Count > 1;
        return menu;
    }

    private MenuItem AddItem(ContextMenu menu, string text, Action action)
    {
        var item = new MenuItem { Header = text, Style = (Style)FindResource("MacroMenuItem") };
        item.Click += (_, _) => action();
        menu.Items.Add(item);
        return item;
    }

    private void AddMacro(Func<bool> add)
    {
        ChangeMacro(() => add());
        StartRename();
    }

    private void UseNextMacro()
    {
        if (_settings.Macros.Count > 1)
        {
            ChangeMacro(() => _settings.SelectNext());
            Play(Cue.NextMacro);
        }
    }

    /// <summary>Runs a change to the list, or to which macro is in use, and shows the result.</summary>
    private void ChangeMacro(Action change)
    {
        FinishRename(keep: true);
        StopListening();
        _overlay?.Close(); // it edits the points of the old macro
        change();
        ShowMacro();
        ShowPlace();
        ShowRate();
        MoveModeThumb(SystemParameters.ClientAreaAnimation);
        MovePlaceThumb(SystemParameters.ClientAreaAnimation);
        ApplySettings();
        _engine.Clear();
        ReleaseExtraHook(); // the new trigger may need the other hook
        _shownCount = -1;
        RefreshStatus();
    }

    /// <summary>Puts the values of the macro in use into the controls.</summary>
    private void ShowMacro()
    {
        _syncing = true;
        HoldOption.IsChecked = Macro.Mode == TriggerMode.Hold;
        ToggleOption.IsChecked = Macro.Mode == TriggerMode.Toggle;
        PointerOption.IsChecked = !Macro.UsePoints;
        PointsOption.IsChecked = Macro.UsePoints;
        LimitBox.Text = Macro.Limit.ToString(CultureInfo.InvariantCulture);
        RateSlider.Value = NumberRules.SliderFromRate(Macro.Rate);
        _syncing = false;
        ShowName();
    }

    private void ShowName()
    {
        MacroName.Text = Macro.Name;
        AutomationProperties.SetName(MacroButton, T("SavedMacro") + ": " + Macro.Name);
    }

    private void StartRename()
    {
        NameBox.Text = Macro.Name;
        NameBox.Visibility = Visibility.Visible;
        MacroButton.Visibility = Visibility.Hidden;

        // The closing menu gives the focus back to the button first.
        Dispatcher.BeginInvoke(new Action(() => NameBox.Focus()), DispatcherPriority.Input);
    }

    internal void FinishRename(bool keep)
    {
        if (NameBox.Visibility != Visibility.Visible)
        {
            return;
        }

        MacroButton.Visibility = Visibility.Visible;
        NameBox.Visibility = Visibility.Hidden;
        if (keep && !string.IsNullOrWhiteSpace(NameBox.Text))
        {
            Macro.Name = NameBox.Text;
            _settings.Save(_settingsPath);
        }

        ShowName();
    }

    private void OnNameFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        OwnWindow.Editing = TextEditing.Name;
        NameBox.SelectAll();
    }

    private void OnNameLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        OwnWindow.Editing = TextEditing.None;
        if (e.NewFocus is not (MenuBase or MenuItem)) // the box's own copy and paste menu
        {
            FinishRename(keep: true);
        }
    }

    private void OnNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Escape)
        {
            FinishRename(keep: e.Key == Key.Enter);
            Keyboard.ClearFocus();
            e.Handled = true;
        }
    }

    private void WatchTrigger() =>
        _hookFailed = !_hook.Watch(keyboard: !Macro.Trigger.IsMouse, mouse: Macro.Trigger.IsMouse);

    // Assigning keys

    private void OnAssignTrigger(object sender, RoutedEventArgs e) =>
        Listen(TriggerCap, input => Macro.Trigger = input, ShowLegends);

    private void OnAssignOutput(object sender, RoutedEventArgs e)
    {
        if (Macro.UsePoints)
        {
            EditPoints();
        }
        else
        {
            Listen(OutputCap, input => Macro.Output = input, ShowLegends);
        }
    }

    private void Listen(Keycap cap, Action<InputBinding> assign, Action done)
    {
        StopListening();
        _listening = cap;
        _assign = assign;
        _listenDone = done;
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

        _assign!(input);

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
        _listenDone!();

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
        SetLegend(TriggerCap, Macro.Trigger, "ChangeTrigger");
        OutputLabel.Text = T(Macro.UsePoints ? "Points" : "Output");
        OutputCap.ToolTip = T(Macro.UsePoints ? "EditPoints" : "ChangeOutput");
        if (Macro.UsePoints)
        {
            OutputCap.Legend = CountPoints(Macro.Points.Count, _settings.Language);
            AutomationProperties.SetName(OutputCap, T("EditPoints") + ": " + OutputCap.Legend);
        }
        else
        {
            SetLegend(OutputCap, Macro.Output, "ChangeOutput");
        }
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

    // Points on the screen

    private IntPtr OnWindowMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message != NativeMethods.WM_HOTKEY)
        {
            return IntPtr.Zero;
        }

        handled = true;
        switch (wParam.ToInt32())
        {
            case PointsHotKeyId when _overlay is null:
                EditPoints();
                break;
            case PointsHotKeyId:
                _overlay.Close();
                break;
            case NextHotKeyId:
                UseNextMacro();
                break;
            default:
                TurnOff();
                break;
        }

        return IntPtr.Zero;
    }

    private void ShowShortcuts()
    {
        MacroButton.ToolTip = T("ChooseMacro")
            + (_nextShortcutWorks ? Environment.NewLine + T("NextMacro").Replace("{0}", NextShortcut) : "");
        ShowOff();
    }

    // Emergency switch

    /// <summary>
    /// Stops everything and keeps it stopped. The shortcut only ever turns off: someone who presses it
    /// twice in a hurry must not start the macro again.
    /// </summary>
    private void TurnOff()
    {
        _router.IsOff = true;
        StopListening();
        _overlay?.Close();
        ShowOff();
        RefreshStatus();
        Play(Cue.Off);
    }

    private void OnToggleOff(object sender, RoutedEventArgs e)
    {
        if (!_router.IsOff)
        {
            TurnOff();
            return;
        }

        _router.IsOff = false;
        ShowOff();
        RefreshStatus();
    }

    private void ShowOff()
    {
        var off = _router.IsOff;
        OffButton.Style = (Style)FindResource(off ? "StopButton" : "OffButton"); // turning on is the main action then
        OffLabel.Text = T(off ? "TurnOn" : "TurnOff");
        OffShortcut.Text = off || !_turnOffShortcutWorks ? "" : "   " + TurnOffShortcut;
        OffButton.ToolTip = off ? null : T("TurnOffHint");
        AutomationProperties.SetName(OffButton, OffLabel.Text);
    }

    private void Play(Cue cue)
    {
        if (_settings.Sounds)
        {
            CuePlayer(cue);
        }
    }

    private void EditPoints()
    {
        if (_overlay is not null)
        {
            return;
        }

        StopListening();
        _editingPoints = true; // the trigger must not press on top of the editor
        _router.Reset();
        _overlay = new PointOverlay(Macro.Points, _settings.Language, OverlayArea ?? VirtualScreen.Bounds, Listen)
        {
            ShowActivated = ShowActivated,
        };
        _overlay.Closed += OnPointsEdited;
        ApplyOnTop();
        _overlay.Show();
        if (ShowActivated)
        {
            _overlay.Activate();
        }
    }

    private void OnPointsEdited(object sender, EventArgs e)
    {
        StopListening();
        _overlay = null;
        _editingPoints = false;
        ApplyOnTop();
        UsePoints(Macro.Points.Count > 0);
        PointsOption.IsChecked = Macro.UsePoints;
        PointerOption.IsChecked = !Macro.UsePoints;
    }

    private void OnPlaceChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing || !_ready || _overlay is not null)
        {
            return;
        }

        var points = PointsOption.IsChecked == true;
        if (points && Macro.Points.Count == 0)
        {
            MoveThumb(PlaceTrack, PlaceThumb, second: true, SystemParameters.ClientAreaAnimation);
            EditPoints(); // the choice goes back if no point is added
            return;
        }

        UsePoints(points);
    }

    private void UsePoints(bool points)
    {
        StopListening();
        Macro.UsePoints = points;
        ShowPlace();
        MovePlaceThumb(SystemParameters.ClientAreaAnimation);
        ApplySettings();
    }

    private void ShowPlace()
    {
        RatePanel.Visibility = Macro.UsePoints ? Visibility.Hidden : Visibility.Visible;
        PointsText.Visibility = Macro.UsePoints ? Visibility.Visible : Visibility.Hidden;
        PointsText.Text = T("PointsHint")
            + (_pointsShortcutWorks ? Environment.NewLine + T("PointsShortcut").Replace("{0}", PointsShortcut) : "");
        ShowLegends();
    }

    private void MovePlaceThumb(bool animate) => MoveThumb(PlaceTrack, PlaceThumb, Macro.UsePoints, animate);

    // Rate, mode and limit

    private void OnRateTyped(object sender, TextChangedEventArgs e)
    {
        if (_syncing || !_ready || !NumberRules.TryParseRate(RateBox.Text, out var rate))
        {
            return;
        }

        Macro.Rate = rate;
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

        Macro.Rate = NumberRules.RateFromSlider(e.NewValue);
        ShowRate();
        ApplySettings();
    }

    private void ShowRate()
    {
        _syncing = true;
        RateBox.Text = NumberRules.FormatRate(Macro.Rate, Texts.Culture(_settings.Language));
        _syncing = false;
    }

    private void OnLimitTyped(object sender, TextChangedEventArgs e)
    {
        if (!_syncing && _ready && NumberRules.TryParseLimit(LimitBox.Text, out var limit))
        {
            Macro.Limit = limit;
            ApplySettings();
        }
    }

    private void OnNumberFocused(object sender, KeyboardFocusChangedEventArgs e)
    {
        OwnWindow.Editing = TextEditing.Number;
        Dispatcher.BeginInvoke(new Action(((TextBox)sender).SelectAll), DispatcherPriority.Input);
    }

    private void OnNumberLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        // Put back the value in use. Replaces text such as "abc" or "9999".
        OwnWindow.Editing = TextEditing.None;
        ShowRate();
        LimitBox.Text = Macro.Limit.ToString(CultureInfo.InvariantCulture);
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
        if (_syncing || !_ready)
        {
            return;
        }

        Macro.Mode = ToggleOption.IsChecked == true ? TriggerMode.Toggle : TriggerMode.Hold;
        MoveModeThumb(animate: SystemParameters.ClientAreaAnimation);
        ApplySettings();
    }

    private void MoveModeThumb(bool animate) => MoveThumb(ModeTrack, ModeThumb, Macro.Mode == TriggerMode.Toggle, animate);

    private static void MoveThumb(FrameworkElement track, TranslateTransform thumb, bool second, bool animate)
    {
        var target = second ? track.ActualWidth / 2 : 0;
        thumb.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(target, TimeSpan.FromMilliseconds(animate ? 160 : 0))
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
            Play(running ? Cue.Start : Cue.Stop);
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
            CountLabel.Text = Macro.Limit > 0
                ? "/ " + Macro.Limit.ToString("N0", culture) + " " + T("Presses")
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

        if (_router.IsOff)
        {
            return T("Off");
        }

        var hold = Macro.Mode == TriggerMode.Hold;
        var text = state switch
        {
            EngineState.Running => T(hold ? "RunningHold" : "RunningToggle"),
            EngineState.Paused => T(PauseReason()),
            EngineState.LimitReached => T("LimitReached"),
            EngineState.Blocked => T("Blocked"),
            _ => T(hold ? "ReadyHold" : "ReadyToggle"),
        };
        return text.Replace("{0}", TriggerCap.Legend);
    }

    private string PauseReason()
    {
        if (!Macro.UsePoints)
        {
            return Macro.Output.IsMouse ? "PausedMouse" : "PausedKey";
        }

        return IsActive && Macro.Points.Any(p => !p.Output.IsMouse) ? "PausedKey" : "PausedPoint";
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
        ShowTitleButtons();
    }

    private void ShowTitleButtons()
    {
        var dark = _settings.Theme == AppTheme.Dark;
        Show(ThemeButton, dark ? "\uE706" : "\uE708", dark ? "ToLight" : "ToDark"); // sun or moon
        Show(PinButton, _settings.OnTop ? "\uE840" : "\uE718", _settings.OnTop ? "LeaveTop" : "KeepOnTop");
        Show(SoundButton, _settings.Sounds ? "\uE767" : "\uE74F", _settings.Sounds ? "SoundOff" : "SoundOn");

        void Show(Button button, string icon, string action)
        {
            button.Content = icon;
            button.ToolTip = T(action);
            AutomationProperties.SetName(button, T(action));
        }
    }

    private void OnToggleOnTop(object sender, RoutedEventArgs e)
    {
        _settings.OnTop = !_settings.OnTop;
        ApplyOnTop();
        ShowTitleButtons();
        _settings.Save(_settingsPath);
    }

    private void ApplyOnTop() => Topmost = _settings.OnTop && _overlay is null; // never above the point editor

    private void OnToggleSounds(object sender, RoutedEventArgs e)
    {
        _settings.Sounds = !_settings.Sounds;
        ShowTitleButtons();
        Play(Cue.Start); // lets the user hear what was turned on
        _settings.Save(_settingsPath);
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
        ShowTitleButtons();
        ShowShortcuts();
        ShowName();
        ShowPlace();
        ShowRate();
        _shownCount = -1;
        RefreshStatus();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
