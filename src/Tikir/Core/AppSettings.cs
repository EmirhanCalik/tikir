using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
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

    public InputBinding Trigger { get; set; } = InputBinding.Key(0x75, 0x40); // F6
    public InputBinding Output { get; set; } = InputBinding.LeftClick;
    public TriggerMode Mode { get; set; } = TriggerMode.Hold;
    public double Rate { get; set; } = 10;
    public long Limit { get; set; }

    /// <summary>Press at <see cref="Points"/> instead of at the pointer.</summary>
    public bool UsePoints { get; set; }

    public List<MacroPoint> Points { get; private set; } = new();
    public AppLanguage Language { get; set; }
    public AppTheme Theme { get; set; }

    /// <summary>First run: follow the Windows language and theme.</summary>
    public static AppSettings CreateDefault(CultureInfo culture, bool systemUsesLightTheme) => new()
    {
        Language = culture.TwoLetterISOLanguageName == "tr" ? AppLanguage.Turkish : AppLanguage.English,
        Theme = systemUsesLightTheme ? AppTheme.Light : AppTheme.Dark,
    };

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

        var points = ReadPoints(model.Points);
        return new AppSettings
        {
            Trigger = InputBinding.TryParse(model.Trigger, out var trigger) ? trigger! : defaults.Trigger,
            Output = InputBinding.TryParse(model.Output, out var output) ? output! : defaults.Output,
            Mode = Parse(model.Mode, defaults.Mode),
            Rate = NumberRules.ClampRate(model.Rate ?? defaults.Rate),
            Limit = NumberRules.ClampLimit(model.Limit ?? defaults.Limit),
            UsePoints = model.UsePoints == true && points.Count > 0,
            Points = points,
            Language = Parse(model.Language, defaults.Language),
            Theme = Parse(model.Theme, defaults.Theme),
        };
    }

    /// <summary>Returns false when the file cannot be written. The app keeps working without it.</summary>
    public bool Save(string path)
    {
        var model = new FileModel
        {
            Trigger = Trigger.Serialize(),
            Output = Output.Serialize(),
            Mode = Mode.ToString(),
            Rate = Rate,
            Limit = Limit,
            UsePoints = UsePoints,
            Points = Points.Select(p => new PointModel
            {
                X = p.Position.X,
                Y = p.Position.Y,
                Output = p.Output.Serialize(),
                Times = p.Times,
                WaitMs = p.WaitMs,
            }).ToArray(),
            Language = Language.ToString(),
            Theme = Theme.ToString(),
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
    private sealed class FileModel
    {
        [DataMember(Name = "trigger")] public string? Trigger { get; set; }
        [DataMember(Name = "output")] public string? Output { get; set; }
        [DataMember(Name = "mode")] public string? Mode { get; set; }
        [DataMember(Name = "rate")] public double? Rate { get; set; }
        [DataMember(Name = "limit")] public long? Limit { get; set; }
        [DataMember(Name = "usePoints")] public bool? UsePoints { get; set; }
        [DataMember(Name = "points")] public PointModel?[]? Points { get; set; }
        [DataMember(Name = "language")] public string? Language { get; set; }
        [DataMember(Name = "theme")] public string? Theme { get; set; }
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
