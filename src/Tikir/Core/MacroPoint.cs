using System;

namespace Tikir.Core;

/// <summary>A place on the screen in physical pixels, as Windows reports the pointer.</summary>
public readonly record struct ScreenPoint
{
    public ScreenPoint(int x, int y)
    {
        X = x;
        Y = y;
    }

    public int X { get; }
    public int Y { get; }
}

/// <summary>One place the user marked on the screen, and what to press there.</summary>
public sealed class MacroPoint
{
    /// <summary>More than anyone places by hand, and it keeps a damaged settings file harmless.</summary>
    public const int MaxCount = 99;

    private int _times = 1;
    private int _waitMs = 100;

    public MacroPoint(ScreenPoint position) => Position = position;

    public ScreenPoint Position { get; set; }

    public InputBinding Output { get; set; } = InputBinding.LeftClick;

    /// <summary>Presses here before moving on.</summary>
    public int Times
    {
        get => _times;
        set => _times = Math.Min(NumberRules.MaxTimes, Math.Max(1, value));
    }

    /// <summary>Wait after each press.</summary>
    public int WaitMs
    {
        get => _waitMs;
        set => _waitMs = Math.Min(NumberRules.MaxWaitMs, Math.Max(NumberRules.MinWaitMs, value));
    }
}
