using System;
using System.Collections.Generic;
using System.Linq;

namespace Tikir.Core;

/// <summary>One key or button, where to press it, and how long to wait after it.</summary>
public sealed class MacroStep
{
    public MacroStep(InputBinding output, ScreenPoint? position, int times, TimeSpan interval)
    {
        Output = output;
        Position = position;
        Times = times;
        Interval = interval;
    }

    public InputBinding Output { get; }

    /// <summary>Null means wherever the pointer is.</summary>
    public ScreenPoint? Position { get; }

    public int Times { get; }

    /// <summary>Time from one press to the next.</summary>
    public TimeSpan Interval { get; }

    /// <summary>
    /// How long each press is held. Games read input once per frame, so an instant
    /// down/up pair can be missed.
    /// </summary>
    public TimeSpan HoldTime => TimeSpan.FromTicks(Math.Min(Interval.Ticks / 2, 25 * TimeSpan.TicksPerMillisecond));
}

/// <summary>What to repeat. Immutable, so the worker can read it at any time without a lock.</summary>
public sealed class RepeatPlan
{
    /// <summary>One key at the pointer, at a fixed rate.</summary>
    public RepeatPlan(InputBinding output, double rate, long limit)
    {
        var interval = TimeSpan.FromTicks((long)(TimeSpan.TicksPerSecond / NumberRules.ClampRate(rate)));
        Steps = new[] { new MacroStep(output, null, 1, interval) };
        Limit = NumberRules.ClampLimit(limit);
    }

    /// <summary>All points in order, then again from the first.</summary>
    public RepeatPlan(IReadOnlyCollection<MacroPoint> points, long limit)
    {
        if (points.Count == 0)
        {
            throw new ArgumentException("At least one point is needed.", nameof(points));
        }

        Steps = points.Select(p => new MacroStep(p.Output, p.Position, p.Times, TimeSpan.FromMilliseconds(p.WaitMs))).ToArray();
        Limit = NumberRules.ClampLimit(limit);
    }

    public IReadOnlyList<MacroStep> Steps { get; }

    /// <summary>Stop after this many presses. 0 means no limit.</summary>
    public long Limit { get; }
}
