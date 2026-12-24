using System;
using System.Globalization;
using System.IO;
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

        return new AppSettings
        {
            Trigger = InputBinding.TryParse(model.Trigger, out var trigger) ? trigger! : defaults.Trigger,
            Output = InputBinding.TryParse(model.Output, out var output) ? output! : defaults.Output,
            Mode = Parse(model.Mode, defaults.Mode),
            Rate = NumberRules.ClampRate(model.Rate ?? defaults.Rate),
            Limit = NumberRules.ClampLimit(model.Limit ?? defaults.Limit),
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
        [DataMember(Name = "language")] public string? Language { get; set; }
        [DataMember(Name = "theme")] public string? Theme { get; set; }
    }
}
