using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace Tikir.Core;

public enum AppLanguage
{
    Turkish,
    English,
}

public enum AppTheme
{
    Dark,
    Light,
}

public sealed class AppSettings
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tikir", "settings.json");

    public const int MaxMacros = 50;

    private readonly List<Macro> _macros = new();
    private int _selected;

    public AppSettings() => _macros.Add(new Macro { Name = FreeName() });

    /// <summary>Never empty.</summary>
    public IReadOnlyList<Macro> Macros => _macros;

    /// <summary>Index of the macro in use.</summary>
    public int Selected
    {
        get => _selected;
        set => _selected = Math.Min(_macros.Count - 1, Math.Max(0, value));
    }

    /// <summary>The macro in use.</summary>
    public Macro Macro => _macros[_selected];

    public AppLanguage Language { get; set; }
    public AppTheme Theme { get; set; }

    /// <summary>Keep the window above other windows.</summary>
    public bool OnTop { get; set; }

    /// <summary>Play a short sound when a macro starts or stops.</summary>
    public bool Sounds { get; set; }

    /// <summary>First run: follow the Windows language and theme.</summary>
    public static AppSettings CreateDefault(CultureInfo culture, bool systemUsesLightTheme)
    {
        var settings = new AppSettings
        {
            Language = culture.TwoLetterISOLanguageName == "tr" ? AppLanguage.Turkish : AppLanguage.English,
            Theme = systemUsesLightTheme ? AppTheme.Light : AppTheme.Dark,
        };
        settings.Macro.Name = Numbered(1, settings.Language);
        return settings;
    }

    /// <summary>Adds a macro after the others and selects it. Returns false when the list is full.</summary>
    public bool AddMacro() => Add(new Macro { Name = FreeName() });

    /// <summary>Adds a copy of the macro in use and selects it. Returns false when the list is full.</summary>
    public bool CopyMacro()
    {
        var start = Regex.Replace(Macro.Name, " [0-9]+$", ""); // "Farm 2" becomes "Farm 3", not "Farm 2 2"
        for (var number = 2; ; number++)
        {
            var end = " " + number.ToString(CultureInfo.InvariantCulture);
            var name = Macro.Cut(start, Macro.MaxNameLength - end.Length) + end;
            if (!IsTaken(name))
            {
                return Add(Macro.Copy(name));
            }
        }
    }

    /// <summary>Removes the macro in use. The last one stays, because there is always one in use.</summary>
    public bool RemoveMacro()
    {
        if (_macros.Count == 1)
        {
            return false;
        }

        _macros.RemoveAt(_selected);
        Selected = _selected; // the next one, or the new last one
        return true;
    }

    /// <summary>Selects the next macro, or the first after the last. Returns false when there is only one.</summary>
    public bool SelectNext()
    {
        Selected = (_selected + 1) % _macros.Count;
        return _macros.Count > 1;
    }

    /// <summary>Reads the file. A missing or damaged file, or a damaged value, falls back to the default.</summary>
    public static AppSettings Load(string path, AppSettings defaults)
    {
        FileModel? model;
        try
        {
            using var stream = File.OpenRead(path);
            model = (FileModel?)new DataContractJsonSerializer(typeof(FileModel)).ReadObject(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SerializationException or XmlException)
        {
            return defaults;
        }

        if (model is null)
        {
            return defaults;
        }

        var settings = new AppSettings
        {
            Language = Parse(model.Language, defaults.Language),
            Theme = Parse(model.Theme, defaults.Theme),
            OnTop = model.OnTop,
            Sounds = model.Sounds,
        };
        settings._macros.Clear();
        settings._macros.AddRange((model.Macros ?? []).Where(m => m is not null).Take(MaxMacros).Select(m => ReadMacro(m!)));
        if (settings._macros.Count == 0)
        {
            settings._macros.Add(ReadMacro(model)); // a file from before saved macros
        }

        foreach (var macro in settings._macros.Where(m => m.Name.Length == 0))
        {
            macro.Name = settings.FreeName();
        }

        settings.Selected = model.Selected;
        return settings;
    }

    /// <summary>Returns false when the file cannot be written. The app keeps working without it.</summary>
    public bool Save(string path)
    {
        var model = new FileModel
        {
            Macros = _macros.Select(WriteMacro).ToArray(),
            Selected = Selected,
            Language = Language.ToString(),
            Theme = Theme.ToString(),
            OnTop = OnTop,
            Sounds = Sounds,
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var stream = File.Create(path);
            new DataContractJsonSerializer(typeof(FileModel)).WriteObject(stream, model);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string Numbered(int number, AppLanguage language) =>
        Texts.Get("MacroName", language).Replace("{0}", number.ToString(CultureInfo.InvariantCulture));

    private bool IsTaken(string name) => _macros.Any(m => m.Name == name);

    private string FreeName()
    {
        var number = 1;
        while (IsTaken(Numbered(number, Language)))
        {
            number++;
        }

        return Numbered(number, Language);
    }

    private bool Add(Macro macro)
    {
        if (_macros.Count >= MaxMacros)
        {
            return false;
        }

        _macros.Add(macro);
        Selected = _macros.Count - 1;
        return true;
    }

    private static Macro ReadMacro(MacroModel model)
    {
        var macro = new Macro { Name = model.Name ?? "" };
        macro.Trigger = InputBinding.TryParse(model.Trigger, out var trigger) ? trigger! : macro.Trigger;
        macro.Output = InputBinding.TryParse(model.Output, out var output) ? output! : macro.Output;
        macro.Mode = Parse(model.Mode, macro.Mode);
        macro.Rate = NumberRules.ClampRate(model.Rate ?? macro.Rate);
        macro.Limit = NumberRules.ClampLimit(model.Limit ?? macro.Limit);
        macro.Points.AddRange(ReadPoints(model.Points));
        macro.UsePoints = model.UsePoints == true && macro.Points.Count > 0;
        return macro;
    }

    private static MacroModel WriteMacro(Macro macro) => new()
    {
        Name = macro.Name,
        Trigger = macro.Trigger.Serialize(),
        Output = macro.Output.Serialize(),
        Mode = macro.Mode.ToString(),
        Rate = macro.Rate,
        Limit = macro.Limit,
        UsePoints = macro.UsePoints,
        Points = macro.Points.Select(p => new PointModel
        {
            X = p.Position.X,
            Y = p.Position.Y,
            Output = p.Output.Serialize(),
            Times = p.Times,
            WaitMs = p.WaitMs,
        }).ToArray(),
    };

    private static List<MacroPoint> ReadPoints(PointModel?[]? models)
    {
        var points = new List<MacroPoint>();
        foreach (var model in models ?? [])
        {
            // A point without a readable key would click somewhere the user did not ask for.
            if (points.Count < MacroPoint.MaxCount && model is not null && InputBinding.TryParse(model.Output, out var output))
            {
                points.Add(new MacroPoint(new ScreenPoint(model.X, model.Y))
                {
                    Output = output!,
                    Times = model.Times,
                    WaitMs = model.WaitMs,
                });
            }
        }

        return points;
    }

    private static T Parse<T>(string? text, T fallback)
        where T : struct => Enum.TryParse<T>(text, out var value) && Enum.IsDefined(typeof(T), value) ? value : fallback;

    [DataContract]
    private sealed class FileModel : MacroModel
    {
        [DataMember(Name = "macros")] public MacroModel?[]? Macros { get; set; }
        [DataMember(Name = "selected")] public int Selected { get; set; }
        [DataMember(Name = "language")] public string? Language { get; set; }
        [DataMember(Name = "theme")] public string? Theme { get; set; }
        [DataMember(Name = "onTop")] public bool OnTop { get; set; }
        [DataMember(Name = "sounds")] public bool Sounds { get; set; }
    }

    [DataContract]
    private class MacroModel
    {
        [DataMember(Name = "name", EmitDefaultValue = false)] public string? Name { get; set; }
        [DataMember(Name = "trigger", EmitDefaultValue = false)] public string? Trigger { get; set; }
        [DataMember(Name = "output", EmitDefaultValue = false)] public string? Output { get; set; }
        [DataMember(Name = "mode", EmitDefaultValue = false)] public string? Mode { get; set; }
        [DataMember(Name = "rate", EmitDefaultValue = false)] public double? Rate { get; set; }
        [DataMember(Name = "limit", EmitDefaultValue = false)] public long? Limit { get; set; }
        [DataMember(Name = "usePoints", EmitDefaultValue = false)] public bool? UsePoints { get; set; }
        [DataMember(Name = "points", EmitDefaultValue = false)] public PointModel?[]? Points { get; set; }
    }

    [DataContract]
    private sealed class PointModel
    {
        [DataMember(Name = "x", IsRequired = true)] public int X { get; set; }
        [DataMember(Name = "y", IsRequired = true)] public int Y { get; set; }
        [DataMember(Name = "output")] public string? Output { get; set; }
        [DataMember(Name = "times")] public int Times { get; set; }
        [DataMember(Name = "waitMs")] public int WaitMs { get; set; }
    }
}
