using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Tikir.Core;
using Tikir.Native;
using Xunit;

namespace Tikir.Tests;

/// <summary>Records presses instead of sending them.</summary>
internal sealed class FakeSender : IInputSender
{
    private readonly object _gate = new();
    private readonly List<(InputBinding Input, bool Down)> _events = new();
    private readonly List<ScreenPoint?> _places = new();

    public volatile bool Allowed = true;
    public volatile bool Refuse;

    public List<(InputBinding Input, bool Down)> Events
    {
        get
        {
            lock (_gate)
            {
                return _events.ToList();
            }
        }
    }

    /// <summary>Where each press went.</summary>
    public List<ScreenPoint?> Places
    {
        get
        {
            lock (_gate)
            {
                return _places.ToList();
            }
        }
    }

    public int Presses => Events.Count(e => e.Down);
    public int Releases => Events.Count(e => !e.Down);

    public bool CanSend(MacroStep target) => Allowed;

    public bool Press(MacroStep target)
    {
        if (Refuse)
        {
            return false;
        }

        Add(target, true);
        return true;
    }

    public void Release(MacroStep target) => Add(target, false);

    private void Add(MacroStep target, bool down)
    {
        lock (_gate)
        {
            _events.Add((target.Output, down));
            if (down)
            {
                _places.Add(target.Position);
            }
        }
    }
}

internal static class Until
{
    public static void True(Func<bool> condition, string what, int timeoutMs = 5000)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(clock.ElapsedMilliseconds < timeoutMs, "Timed out: " + what);
            Thread.Sleep(2);
        }
    }
}

public sealed class RepeatEngineTests : IDisposable
{
    private readonly FakeSender _sender = new();
    private readonly RepeatEngine _engine;

    public RepeatEngineTests() => _engine = new RepeatEngine(_sender, new PreciseWaiter(), Plan(100));

    public void Dispose() => _engine.Dispose();

    private static RepeatPlan Plan(double rate, long limit = 0, InputBinding? output = null) =>
        new(output ?? InputBinding.LeftClick, rate, limit);

    [Fact]
    public void Does_nothing_until_started()
    {
        Thread.Sleep(50);
        Assert.Empty(_sender.Events);
        Assert.Equal(EngineState.Idle, _engine.State);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    [InlineData(500)]
    public void Keeps_the_requested_rate(double rate)
    {
        _engine.Plan = Plan(rate);
        var clock = Stopwatch.StartNew();
        _engine.Start();
        Thread.Sleep(1500);
        _engine.Stop();
        var measured = _engine.Count / clock.Elapsed.TotalSeconds;
        Assert.InRange(measured, rate * 0.85, rate * 1.1);
    }

    [Fact]
    public void Presses_and_releases_alternate_and_end_released()
    {
        _engine.Start();
        Until.True(() => _sender.Presses >= 5, "five presses");
        _engine.Stop();
        Until.True(() => _sender.Presses == _sender.Releases, "last release");
        var events = _sender.Events;
        for (var i = 0; i < events.Count; i++)
        {
            Assert.Equal(i % 2 == 0, events[i].Down);
        }
    }

    [Fact]
    public void Stops_exactly_at_the_limit()
    {
        _engine.Plan = Plan(200, limit: 7);
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "limit");
        Thread.Sleep(50);
        Assert.Equal(EngineState.LimitReached, _engine.State);
        Assert.Equal(7, _engine.Count);
        Assert.Equal(7, _sender.Presses);
        Assert.Equal(7, _sender.Releases);
    }

    [Fact]
    public void Counter_restarts_with_each_run()
    {
        _engine.Plan = Plan(200, limit: 3);
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "first run");
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "second run");
        Assert.Equal(3, _engine.Count);
        Assert.Equal(6, _sender.Presses);
    }

    [Fact]
    public void Clear_stops_and_forgets_the_last_run()
    {
        _engine.Plan = Plan(200, limit: 3);
        _engine.Start();
        Until.True(() => _engine.State == EngineState.LimitReached, "limit reached");
        _engine.Clear();
        Assert.Equal((EngineState.Idle, 0L), (_engine.State, _engine.Count));

        _engine.Plan = Plan(200);
        _engine.Start();
        Until.True(() => _engine.Count > 2, "running");
        _engine.Clear();
        Thread.Sleep(50);
        Assert.Equal((EngineState.Idle, 0L), (_engine.State, _engine.Count));
        _engine.Start();
        Until.True(() => _engine.Count > 2, "running again");
    }

    [Fact]
    public void Slow_rate_can_be_stopped_at_once()
    {
        _engine.Plan = Plan(0.1);
        _engine.Start();
        Until.True(() => _sender.Releases == 1, "first press");
        _engine.Stop();
        _engine.Plan = Plan(100);
        _engine.Start(); // would take 10 s if the old wait were still running
        Until.True(() => _sender.Presses >= 3, "second run", 1000);
    }

    [Fact]
    public void Waits_while_the_target_is_its_own_window()
    {
        _sender.Allowed = false;
        _engine.Start();
        Until.True(() => _engine.State == EngineState.Paused, "pause");
        Assert.Equal(0, _sender.Presses);
        _sender.Allowed = true;
        Until.True(() => _sender.Presses > 0, "resume");
        Assert.Equal(EngineState.Running, _engine.State);
    }

    [Fact]
    public void Stops_when_windows_refuses_input()
    {
        _sender.Refuse = true;
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "stop");
        Assert.Equal(EngineState.Blocked, _engine.State);
        Assert.Equal(0, _engine.Count);
    }

    [Fact]
    public void New_key_applies_during_a_run_and_old_key_is_released()
    {
        var esc = InputBinding.Key(0x1B, 1);
        _engine.Start();
        Until.True(() => _sender.Presses >= 2, "clicks");
        _engine.Plan = Plan(100, output: esc);
        Until.True(() => _sender.Events.Count(e => e.Down && e.Input.Equals(esc)) >= 2, "esc");
        _engine.Dispose();
        foreach (var group in _sender.Events.GroupBy(e => e.Input))
        {
            Assert.Equal(group.Count(e => e.Down), group.Count(e => !e.Down));
        }
    }

    private static readonly ScreenPoint A = new(10, 20);
    private static readonly ScreenPoint B = new(-300, 40);

    private static MacroPoint[] TwoPoints(int waitMs = 5) =>
    [
        new(A) { Times = 2, WaitMs = waitMs },
        new(B) { Output = InputBinding.Key(0x1B, 1), WaitMs = waitMs },
    ];

    [Fact]
    public void Points_are_pressed_in_order_and_then_again()
    {
        _engine.Plan = new RepeatPlan(TwoPoints(), limit: 5);
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "limit");
        Assert.Equal(new ScreenPoint?[] { A, A, B, A, A }, _sender.Places);
        Assert.Equal(
            "LeftButton LeftButton Key:27:1:0 LeftButton LeftButton",
            string.Join(" ", _sender.Events.Where(e => e.Down).Select(e => e.Input)));
        Assert.Equal(5, _sender.Releases);
    }

    [Fact]
    public void Each_run_starts_at_the_first_point()
    {
        _engine.Plan = new RepeatPlan(TwoPoints(), limit: 1);
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "first run");
        _engine.Start();
        Until.True(() => !_engine.IsRunning, "second run");
        Assert.Equal(new ScreenPoint?[] { A, A }, _sender.Places);
    }

    [Fact]
    public void Each_point_uses_its_own_wait()
    {
        var points = TwoPoints(waitMs: 2);
        points[1].WaitMs = 300;
        _engine.Plan = new RepeatPlan(points, limit: 4);
        var clock = Stopwatch.StartNew();
        _engine.Start();
        Until.True(() => _engine.Count == 3, "both points");
        Assert.True(clock.ElapsedMilliseconds < 250, "short waits took " + clock.ElapsedMilliseconds);
        Until.True(() => !_engine.IsRunning, "limit");
        Assert.InRange(clock.ElapsedMilliseconds, 290, 600);
    }

    [Fact]
    public void Fewer_points_during_a_run_starts_over()
    {
        _engine.Plan = new RepeatPlan(TwoPoints(), limit: 0);
        _engine.Start();
        Until.True(() => _sender.Places.Contains(B), "second point");
        _engine.Plan = new RepeatPlan(TwoPoints().Take(1).ToArray(), limit: 0);
        var before = _sender.Presses;
        Until.True(() => _sender.Presses > before + 4, "still running");
        Assert.All(_sender.Places.Skip(before + 1), place => Assert.Equal(A, place));
    }

    [Fact]
    public void A_plan_needs_a_point() => Assert.Throws<ArgumentException>(() => new RepeatPlan([], 0));

    [Fact]
    public void Dispose_releases_the_key_that_is_down()
    {
        _engine.Plan = Plan(20);
        _engine.Start();
        Until.True(() => _sender.Presses == 1, "press");
        _engine.Dispose();
        Assert.Equal(1, _sender.Releases);
        _engine.Start(); // ignored after dispose
        Assert.False(_engine.IsRunning);
    }
}

public sealed class InputRouterTests : IDisposable
{
    private static readonly InputBinding F6 = InputBinding.Key(0x75, 0x40);
    private static readonly InputBinding Esc = InputBinding.Key(0x1B, 1);

    private readonly RepeatEngine _engine = new(new FakeSender(), new PreciseWaiter(), new RepeatPlan(InputBinding.LeftClick, 50, 0));
    private bool _ignore;

    public void Dispose() => _engine.Dispose();

    private InputRouter Create(TriggerMode mode) => new(_engine, F6, mode, _ => _ignore);

    [Fact]
    public void Hold_runs_only_while_the_trigger_is_down()
    {
        var router = Create(TriggerMode.Hold);
        Assert.False(router.Handle(F6, true));
        Assert.True(_engine.IsRunning);
        Assert.False(router.Handle(F6, false));
        Assert.False(_engine.IsRunning);
    }

    [Fact]
    public void Toggle_ignores_auto_repeat_and_release()
    {
        var router = Create(TriggerMode.Toggle);
        router.Handle(F6, true);
        router.Handle(F6, true);
        router.Handle(F6, true);
        router.Handle(F6, false);
        Assert.True(_engine.IsRunning);
        router.Handle(F6, true);
        Assert.False(_engine.IsRunning);
    }

    [Theory]
    [InlineData(TriggerMode.Hold)]
    [InlineData(TriggerMode.Toggle)]
    public void Off_stops_and_only_a_fresh_press_starts_again_afterwards(TriggerMode mode)
    {
        var router = Create(mode);
        router.Handle(F6, true);
        Assert.True(_engine.IsRunning);
        router.IsOff = true;
        Assert.False(_engine.IsRunning);
        router.Handle(F6, false);
        router.Handle(F6, true);
        Assert.False(_engine.IsRunning);

        router.IsOff = false;
        router.Handle(F6, true); // auto-repeat of a key that went down while off
        Assert.False(_engine.IsRunning);
        router.Handle(F6, false);
        router.Handle(F6, true);
        Assert.True(_engine.IsRunning);
    }

    [Fact]
    public void Other_keys_do_nothing()
    {
        var router = Create(TriggerMode.Toggle);
        Assert.False(router.Handle(Esc, true));
        Assert.False(router.Handle(InputBinding.LeftClick, true));
        Assert.False(_engine.IsRunning);
    }

    [Fact]
    public void Trigger_meant_for_the_own_window_does_not_start()
    {
        var router = Create(TriggerMode.Toggle);
        _ignore = true;
        router.Handle(F6, true);
        router.Handle(F6, false);
        Assert.False(_engine.IsRunning);
    }

    [Fact]
    public void Capture_takes_one_key_and_hides_it_until_release()
    {
        var router = Create(TriggerMode.Toggle);
        InputBinding? captured = null;
        router.BeginCapture(input => captured = input);

        Assert.True(router.Handle(F6, true)); // the trigger itself can be captured as well
        Assert.Equal(F6, captured);
        Assert.True(router.IsSwallowing);
        Assert.True(router.Handle(F6, true));
        Assert.True(router.Handle(F6, false));
        Assert.False(router.IsSwallowing);
        Assert.False(_engine.IsRunning);

        Assert.False(router.Handle(F6, true));
        Assert.True(_engine.IsRunning);
    }

    [Fact]
    public void Capture_ignores_the_release_of_an_earlier_key()
    {
        var router = Create(TriggerMode.Hold);
        InputBinding? captured = null;
        router.BeginCapture(input => captured = input);
        Assert.False(router.Handle(InputBinding.LeftClick, false));
        Assert.Null(captured);
        Assert.True(router.Handle(Esc, true));
        Assert.Equal(Esc, captured);
    }

    [Fact]
    public void Cancelled_capture_gives_the_trigger_back()
    {
        var router = Create(TriggerMode.Hold);
        router.BeginCapture(_ => throw new InvalidOperationException("cancelled"));
        router.CancelCapture();
        Assert.False(router.Handle(F6, true));
        Assert.True(_engine.IsRunning);
    }

    [Fact]
    public void Changing_trigger_or_mode_stops_but_the_same_values_do_not()
    {
        var router = Create(TriggerMode.Toggle);
        router.Handle(F6, true);
        router.Configure(F6, TriggerMode.Toggle);
        Assert.True(_engine.IsRunning);
        router.Configure(Esc, TriggerMode.Toggle);
        Assert.False(_engine.IsRunning);
        router.Handle(Esc, true);
        Assert.True(_engine.IsRunning);
    }

    [Fact]
    public void Reset_recovers_from_a_lost_release()
    {
        var router = Create(TriggerMode.Hold);
        router.Handle(F6, true);
        router.Reset(); // locked while the key was down
        Assert.False(_engine.IsRunning);
        router.Handle(F6, true);
        Assert.True(_engine.IsRunning);
    }
}
