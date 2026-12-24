using System;
using System.Collections.Generic;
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
using Tikir.Core;
using Tikir.Native;
using InputBinding = Tikir.Core.InputBinding;

namespace Tikir;

/// <summary>
/// Waits for a key on <paramref name="cap"/>. Calls <paramref name="assign"/> if one is pressed in time,
/// and <paramref name="done"/> in any case.
/// </summary>
public delegate void ListenForKey(Keycap cap, Action<InputBinding> assign, Action done);

/// <summary>Covers the screen so the user can mark the places to press and set up each one.</summary>
public partial class PointOverlay : Window
{
    private const double Gap = 14;

    private readonly List<MacroPoint> _points;
    private readonly AppLanguage _language;
    private readonly Int32Rect _area;
    private readonly ListenForKey _listen;
    private readonly ScreenPoint _pointer = VirtualScreen.Pointer;
    private int _selected = -1;
    private bool _syncing;
    private bool _closing;

    /// <param name="points">Edited in place.</param>
    /// <param name="language">Interface language.</param>
    /// <param name="area">Part of the desktop to cover, in physical pixels.</param>
    /// <param name="listen">Lets the user press the key for a point.</param>
    public PointOverlay(List<MacroPoint> points, AppLanguage language, Int32Rect area, ListenForKey listen)
    {
        _points = points;
        _language = language;
        _area = area;
        _listen = listen;
        foreach (var key in Texts.All.Keys)
        {
            Resources["Text." + key] = T(key);
        }

        InitializeComponent();
        foreach (var point in points)
        {
            point.Position = Inside(point.Position.X, point.Position.Y); // a monitor can be gone since last time
            AddMarker();
        }

        Loaded += (_, _) => ArrangeAll();
        SizeChanged += (_, _) => ArrangeAll();
        Toolbar.SizeChanged += (_, _) => PlaceToolbar();
        ShowCount();
    }

    internal IReadOnlyList<PointMarker> AllMarkers => Markers.Children.Cast<PointMarker>().ToList();

    private MacroPoint? Selected => _selected >= 0 ? _points[_selected] : null;

    /// <summary>Adds a point at a place on the screen and opens its settings.</summary>
    internal void AddPoint(ScreenPoint place)
    {
        if (_points.Count >= MacroPoint.MaxCount)
        {
            return;
        }

        // Start from the last point: people usually want the same key and wait again.
        var point = new MacroPoint(Inside(place.X, place.Y));
        if (_points.LastOrDefault() is { } last)
        {
            point.Output = last.Output;
            point.Times = last.Times;
            point.WaitMs = last.WaitMs;
        }

        _points.Add(point);
        var marker = AddMarker();
        ArrangeAll();
        marker.Pop();
        Select(_points.Count - 1);
        ShowCount();
    }

    internal void Select(int index)
    {
        _selected = index;
        for (var i = 0; i < Markers.Children.Count; i++)
        {
            var marker = (PointMarker)Markers.Children[i];
            marker.IsSelected = i == index;
            Panel.SetZIndex(marker, i == index ? 1 : 0);
        }

        ShowEditor();
        if (index >= 0)
        {
            Markers.Children[index].Focus(); // so the arrow keys and Delete work on it
        }
    }

    internal void MoveSelected(int dx, int dy)
    {
        if (Selected is { } point)
        {
            point.Position = Inside(point.Position.X + dx, point.Position.Y + dy);
            ArrangeAll();
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Cover();
        if (SystemParameters.ClientAreaAnimation)
        {
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)));
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        // Windows resizes the window for the new scale. It has to keep covering the same pixels.
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            Cover();
            ArrangeAll();
        }));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        base.OnClosing(e);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var typing = Keyboard.FocusedElement is TextBox;
        var step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape or Key.Enter when typing:
                Select(_selected);
                break;
            case Key.Escape:
                Close();
                break;
            case Key.Delete when !typing && _selected >= 0:
                RemoveSelected();
                break;
            case Key.Left when !typing:
                MoveSelected(-step, 0);
                break;
            case Key.Right when !typing:
                MoveSelected(step, 0);
                break;
            case Key.Up when !typing:
                MoveSelected(0, -step);
                break;
            case Key.Down when !typing:
                MoveSelected(0, step);
                break;
            default:
                e.Handled = false;
                break;
        }
    }

    private string T(string key) => Texts.Get(key, _language);

    private void Cover()
    {
        if (!_closing)
        {
            NativeMethods.SetWindowPos(
                new WindowInteropHelper(this).Handle, IntPtr.Zero, _area.X, _area.Y, _area.Width, _area.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
        }
    }

    private ScreenPoint Inside(int x, int y) => new(
        Math.Min(_area.X + _area.Width - 1, Math.Max(_area.X, x)),
        Math.Min(_area.Y + _area.Height - 1, Math.Max(_area.Y, y)));

    // Screen pixels to window units. Written out, because the window can be off its final place while it opens.
    private double PixelsPerUnit => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private Point ToWindow(ScreenPoint place) => new(
        (place.X + 0.5 - _area.X) / PixelsPerUnit, (place.Y + 0.5 - _area.Y) / PixelsPerUnit);

    private ScreenPoint ToScreen(Point place) => Inside(
        _area.X + (int)Math.Floor(place.X * PixelsPerUnit), _area.Y + (int)Math.Floor(place.Y * PixelsPerUnit));

    // Markers

    private PointMarker AddMarker()
    {
        var marker = new PointMarker { Number = Markers.Children.Count + 1 };
        AutomationProperties.SetName(marker, NameOf(marker.Number));
        marker.DragStarted += (_, _) => Select(marker.Number - 1);
        marker.GotKeyboardFocus += (_, _) =>
        {
            if (_selected != marker.Number - 1)
            {
                Select(marker.Number - 1);
            }
        };
        marker.DragDelta += OnMarkerDragged;
        Markers.Children.Add(marker);
        return marker;
    }

    private void OnMarkerDragged(object sender, DragDeltaEventArgs e)
    {
        if (Selected is { } point)
        {
            var from = ToWindow(point.Position);
            point.Position = ToScreen(new Point(from.X + e.HorizontalChange, from.Y + e.VerticalChange));
            ArrangeAll();
        }
    }

    private void ArrangeAll()
    {
        var places = _points.Select(p => ToWindow(p.Position)).ToList();
        for (var i = 0; i < places.Count && i < Markers.Children.Count; i++)
        {
            Canvas.SetLeft(Markers.Children[i], places[i].X - (PointMarker.Diameter / 2));
            Canvas.SetTop(Markers.Children[i], places[i].Y - (PointMarker.Diameter / 2));
        }

        Route.Points = new PointCollection(places);
        PlaceToolbar();
        PlaceEditor();
    }

    private void RemoveSelected()
    {
        _points.RemoveAt(_selected);
        Markers.Children.RemoveAt(_selected);
        for (var i = 0; i < Markers.Children.Count; i++)
        {
            var marker = (PointMarker)Markers.Children[i];
            marker.Number = i + 1;
            AutomationProperties.SetName(marker, NameOf(i + 1));
        }

        Select(Math.Min(_selected, _points.Count - 1));
        ArrangeAll();
        ShowCount();
    }

    // Panels

    private Rect WorkAreaAt(ScreenPoint place)
    {
        var work = VirtualScreen.WorkAreaAt(place);
        var unit = PixelsPerUnit;
        var all = new Rect(0, 0, _area.Width / unit, _area.Height / unit);
        var rect = new Rect((work.X - _area.X) / unit, (work.Y - _area.Y) / unit, work.Width / unit, work.Height / unit);
        rect.Intersect(all);
        return rect.IsEmpty || rect.Width < Editor.Width || rect.Height < Editor.Width ? all : rect;
    }

    private void PlaceToolbar()
    {
        var work = WorkAreaAt(_pointer);
        Canvas.SetLeft(Toolbar, work.X + ((work.Width - Toolbar.ActualWidth) / 2));
        Canvas.SetTop(Toolbar, work.Y + Gap);
    }

    private void PlaceEditor()
    {
        if (Selected is not { } point)
        {
            return;
        }

        const double reach = (PointMarker.Diameter / 2) + Gap;
        var work = WorkAreaAt(point.Position);
        var place = ToWindow(point.Position);
        var left = place.X + reach;
        if (left + Editor.Width > work.Right - Gap)
        {
            left = place.X - reach - Editor.Width;
        }

        var top = Math.Min(work.Bottom - Gap - Editor.ActualHeight, place.Y - (PointMarker.Diameter / 2));
        Canvas.SetLeft(Editor, Math.Max(work.X + Gap, left));
        Canvas.SetTop(Editor, Math.Max(work.Y + Gap, top));
    }

    private void ShowEditor()
    {
        Editor.Visibility = Selected is null ? Visibility.Collapsed : Visibility.Visible;
        if (Selected is not { } point)
        {
            return;
        }

        PointTitle.Text = NameOf(_selected + 1);
        ShowKey();
        ShowNumbers(point);
        PlaceEditor();
    }

    private void ShowKey()
    {
        if (Selected is { } point)
        {
            PointCap.Legend = KeyboardLayout.NameOf(point.Output, _language);
            AutomationProperties.SetName(PointCap, T("ChangeOutput") + ": " + PointCap.Legend);
        }
    }

    private void ShowNumbers(MacroPoint point)
    {
        _syncing = true;
        TimesBox.Text = point.Times.ToString(CultureInfo.InvariantCulture);
        WaitBox.Text = point.WaitMs.ToString(CultureInfo.InvariantCulture);
        _syncing = false;
    }

    private void ShowCount()
    {
        CountText.Text = MainWindow.CountPoints(_points.Count, _language);
        HintText.Text = T(_points.Count < MacroPoint.MaxCount ? "AddHint" : "Full");
        ClearButton.IsEnabled = _points.Count > 0;
    }

    private string NameOf(int number) => T("PointName").Replace("{0}", number.ToString(CultureInfo.InvariantCulture));

    // Events

    private void OnEmptySpot(object sender, MouseButtonEventArgs e)
    {
        // The second click of a double click can arrive before the new marker is under the mouse.
        if (e.ClickCount == 1)
        {
            AddPoint(ToScreen(e.GetPosition(Root)));
        }
    }

    private void OnPanelMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true; // not an empty spot

    private void OnEditorResized(object sender, SizeChangedEventArgs e) => PlaceEditor();

    private void OnAssign(object sender, RoutedEventArgs e)
    {
        if (Selected is { } point)
        {
            _listen(PointCap, input => point.Output = input, () =>
            {
                ShowKey();
                Select(_selected); // gives the marker the keyboard back
            });
        }
    }

    private void OnTimesTyped(object sender, TextChangedEventArgs e)
    {
        if (!_syncing && Selected is { } point && NumberRules.TryParseWhole(TimesBox.Text, 1, NumberRules.MaxTimes, out var times))
        {
            point.Times = times;
        }
    }

    private void OnWaitTyped(object sender, TextChangedEventArgs e)
    {
        if (!_syncing && Selected is { } point
            && NumberRules.TryParseWhole(WaitBox.Text, NumberRules.MinWaitMs, NumberRules.MaxWaitMs, out var wait))
        {
            point.WaitMs = wait;
        }
    }

    private void OnNumberFocused(object sender, KeyboardFocusChangedEventArgs e) =>
        Dispatcher.BeginInvoke(new Action(((TextBox)sender).SelectAll), DispatcherPriority.Input);

    private void OnNumberLeft(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Selected is { } point)
        {
            ShowNumbers(point); // replaces text such as "abc" with the value in use
        }
    }

    private void OnRemove(object sender, RoutedEventArgs e) => RemoveSelected();

    private void OnRemoveAll(object sender, RoutedEventArgs e)
    {
        _points.Clear();
        Markers.Children.Clear();
        Select(-1);
        ArrangeAll();
        ShowCount();
    }

    private void OnDone(object sender, RoutedEventArgs e) => Close();
}
