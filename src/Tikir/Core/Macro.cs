using System.Collections.Generic;
using System.Linq;

namespace Tikir.Core;

/// <summary>One saved macro: what starts it, what it presses, where and how fast.</summary>
public sealed class Macro
{
    public const int MaxNameLength = 30;

    private string _name = "";

    public string Name
    {
        get => _name;
        set => _name = Clean(value);
    }

    public InputBinding Trigger { get; set; } = InputBinding.Key(0x75, 0x40); // F6
    public InputBinding Output { get; set; } = InputBinding.LeftClick;
    public TriggerMode Mode { get; set; } = TriggerMode.Hold;
    public double Rate { get; set; } = 10;
    public long Limit { get; set; }

    /// <summary>Press at <see cref="Points"/> instead of at the pointer.</summary>
    public bool UsePoints { get; set; }

    public List<MacroPoint> Points { get; private set; } = new();

    /// <summary>A copy that shares nothing with this macro, so changing one leaves the other alone.</summary>
    public Macro Copy(string name) => new()
    {
        Name = name,
        Trigger = Trigger,
        Output = Output,
        Mode = Mode,
        Rate = Rate,
        Limit = Limit,
        UsePoints = UsePoints,
        Points = Points.Select(p => new MacroPoint(p.Position) { Output = p.Output, Times = p.Times, WaitMs = p.WaitMs }).ToList(),
    };

    private static string Clean(string? name)
    {
        var text = new string((name ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return Cut(text, MaxNameLength);
    }

    internal static string Cut(string text, int length)
    {
        if (text.Length > length)
        {
            text = text.Substring(0, char.IsHighSurrogate(text[length - 1]) ? length - 1 : length); // no half emoji
        }

        return text.TrimEnd();
    }
}
