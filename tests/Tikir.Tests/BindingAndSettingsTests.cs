using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Tikir.Core;
using Xunit;

namespace Tikir.Tests;

public class InputBindingTests
{
    [Theory]
    [InlineData("LeftButton")]
    [InlineData("X2Button")]
    [InlineData("Key:27:1:0")]
    [InlineData("Key:163:29:1")]
    public void Serialized_text_round_trips(string text)
    {
        Assert.True(InputBinding.TryParse(text, out var binding));
        Assert.Equal(text, binding!.Serialize());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Key")]
    [InlineData("Key:0:0:0")]
    [InlineData("Key:255:0:0")]
    [InlineData("Key:27:999:0")]
    [InlineData("Key:27:1:2")]
    [InlineData("Key:27:1")]
    [InlineData("Key:-5:1:0")]
    [InlineData("1")]
    [InlineData("Wheel")]
    public void Damaged_text_is_rejected(string? text) => Assert.False(InputBinding.TryParse(text, out _));

    [Fact]
    public void Numpad_key_matches_with_num_lock_on_and_off()
    {
        var numpad7 = InputBinding.Key(0x67, 0x47);
        var numpadHome = InputBinding.Key(0x24, 0x47);
        var realHome = InputBinding.Key(0x24, 0x47, extended: true);
        Assert.True(numpad7.Matches(numpadHome));
        Assert.False(numpad7.Matches(realHome));
    }

    [Fact]
    public void Key_without_scan_code_matches_by_virtual_key()
    {
        Assert.True(InputBinding.Key(0x75, 0x40).Matches(InputBinding.Key(0x75)));
        Assert.False(InputBinding.Key(0x75, 0x40).Matches(InputBinding.Key(0x76)));
    }

    [Fact]
    public void Mouse_buttons_only_match_themselves()
    {
        Assert.True(InputBinding.LeftClick.Matches(InputBinding.Mouse(InputKind.LeftButton)));
        Assert.False(InputBinding.LeftClick.Matches(InputBinding.Mouse(InputKind.RightButton)));
        Assert.False(InputBinding.LeftClick.Matches(InputBinding.Key(1)));
    }
}

public class NumberRulesTests
{
    [Theory]
    [InlineData("10", 10)]
    [InlineData("2.5", 2.5)]
    [InlineData("2,5", 2.5)]
    [InlineData(" 7 ", 7)]
    [InlineData("0", 0.1)]
    [InlineData("99999", 500)]
    public void Rate_is_parsed_and_clamped(string text, double expected)
    {
        Assert.True(NumberRules.TryParseRate(text, out var rate));
        Assert.Equal(expected, rate);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("abc")]
    [InlineData("-3")]
    [InlineData("1e3")]
    [InlineData("1.2.3")]
    public void Bad_rate_is_rejected(string? text) => Assert.False(NumberRules.TryParseRate(text, out _));

    [Theory]
    [InlineData("", 0)]
    [InlineData("0", 0)]
    [InlineData("250", 250)]
    [InlineData("99999999999999999999999", NumberRules.MaxLimit)]
    public void Limit_is_parsed_and_clamped(string text, long expected)
    {
        Assert.True(NumberRules.TryParseLimit(text, out var limit));
        Assert.Equal(expected, limit);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("x")]
    public void Bad_limit_is_rejected(string text) => Assert.False(NumberRules.TryParseLimit(text, out _));

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(60)]
    [InlineData(500)]
    public void Slider_and_rate_convert_both_ways(double rate) =>
        Assert.Equal(rate, NumberRules.RateFromSlider(NumberRules.SliderFromRate(rate)));

    [Fact]
    public void Slider_stays_in_range_for_rates_below_one() => Assert.Equal(0, NumberRules.SliderFromRate(0.1));
}

public class WholeNumberTests
{
    [Theory]
    [InlineData("5", true, 5)]
    [InlineData(" 12 ", true, 12)]
    [InlineData("0", true, 1)]
    [InlineData("99999999999999999999", true, 50)]
    [InlineData("", false, 1)]
    [InlineData(null, false, 1)]
    [InlineData("-3", false, 1)]
    [InlineData("2.5", false, 1)]
    public void Parses_and_clamps(string? text, bool valid, int expected)
    {
        Assert.Equal(valid, NumberRules.TryParseWhole(text, 1, 50, out var number));
        Assert.Equal(expected, number);
    }
}

public sealed class AppSettingsTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tikir-" + Guid.NewGuid().ToString("N"));

    private string FilePath => Path.Combine(_folder, "sub", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void Saved_settings_load_again()
    {
        var saved = new AppSettings { Language = AppLanguage.English, Theme = AppTheme.Light };
        saved.Macro.Trigger = InputBinding.Mouse(InputKind.X1Button);
        saved.Macro.Output = InputBinding.Key(0x1B, 1);
        saved.Macro.Mode = TriggerMode.Toggle;
        saved.Macro.Rate = 12.5;
        saved.Macro.Limit = 40;
        Assert.True(saved.Save(FilePath));

        var loaded = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal(saved.Macro.Trigger, loaded.Macro.Trigger);
        Assert.Equal(saved.Macro.Output, loaded.Macro.Output);
        Assert.Equal(saved.Macro.Mode, loaded.Macro.Mode);
        Assert.Equal(saved.Macro.Rate, loaded.Macro.Rate);
        Assert.Equal(saved.Macro.Limit, loaded.Macro.Limit);
        Assert.Equal(saved.Language, loaded.Language);
        Assert.Equal(saved.Theme, loaded.Theme);
    }

    [Fact]
    public void Saved_points_load_again()
    {
        var saved = new AppSettings();
        saved.Macro.UsePoints = true;
        saved.Macro.Points.Add(new MacroPoint(new ScreenPoint(-1200, 45)) { Output = InputBinding.Key(0x1B, 1), Times = 3, WaitMs = 750 });
        saved.Macro.Points.Add(new MacroPoint(new ScreenPoint(8, 9)));
        Assert.True(saved.Save(FilePath));

        var loaded = AppSettings.Load(FilePath, new AppSettings());
        Assert.True(loaded.Macro.UsePoints);
        Assert.Equal(2, loaded.Macro.Points.Count);
        var first = loaded.Macro.Points[0];
        Assert.Equal(
            (new ScreenPoint(-1200, 45), "Key:27:1:0", 3, 750), (first.Position, first.Output.Serialize(), first.Times, first.WaitMs));
        Assert.Equal((new ScreenPoint(8, 9), 1, 100), (loaded.Macro.Points[1].Position, loaded.Macro.Points[1].Times, loaded.Macro.Points[1].WaitMs));
    }

    [Fact]
    public void Settings_from_version_1_0_have_no_points()
    {
        Write("{\"rate\":25,\"output\":\"LeftButton\"}");
        var loaded = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal(25, loaded.Macro.Rate);
        Assert.False(loaded.Macro.UsePoints);
        Assert.Empty(loaded.Macro.Points);
    }

    [Fact]
    public void Damaged_points_are_dropped_and_numbers_are_clamped()
    {
        Write("{\"usePoints\":true,\"points\":[null,{\"x\":1,\"y\":2,\"output\":\"??\"},"
            + "{\"x\":3,\"y\":4,\"output\":\"LeftButton\",\"times\":-5,\"waitMs\":0}]}");
        var point = Assert.Single(AppSettings.Load(FilePath, new AppSettings()).Macro.Points);
        Assert.Equal((new ScreenPoint(3, 4), 1, NumberRules.MinWaitMs), (point.Position, point.Times, point.WaitMs));
    }

    [Fact]
    public void Window_options_are_off_in_older_files_and_are_saved()
    {
        Write("{\"rate\":5}");
        var settings = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal((false, false), (settings.OnTop, settings.Sounds));
        settings.OnTop = settings.Sounds = true;
        settings.Save(FilePath);
        settings = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal((true, true), (settings.OnTop, settings.Sounds));
    }

    [Fact]
    public void Points_mode_without_a_usable_point_is_off()
    {
        Write("{\"usePoints\":true,\"points\":[]}");
        Assert.False(AppSettings.Load(FilePath, new AppSettings()).Macro.UsePoints);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"rate\":")]
    [InlineData("{\"rate\":\"fast\"}")]
    public void Damaged_file_gives_defaults(string content)
    {
        Write(content);
        var defaults = new AppSettings();
        Assert.Same(defaults, AppSettings.Load(FilePath, defaults));
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var defaults = new AppSettings();
        Assert.Same(defaults, AppSettings.Load(FilePath, defaults));
    }

    [Fact]
    public void Damaged_values_fall_back_one_by_one()
    {
        Write("{\"trigger\":\"??\",\"output\":\"RightButton\",\"mode\":\"7\",\"rate\":99999,\"limit\":-4,\"theme\":\"Pink\"}");
        var loaded = AppSettings.Load(FilePath, new AppSettings { Theme = AppTheme.Light });
        Assert.Equal(new AppSettings().Macro.Trigger, loaded.Macro.Trigger);
        Assert.Equal(InputKind.RightButton, loaded.Macro.Output.Kind);
        Assert.Equal(TriggerMode.Hold, loaded.Macro.Mode);
        Assert.Equal(NumberRules.MaxRate, loaded.Macro.Rate);
        Assert.Equal(0, loaded.Macro.Limit);
        Assert.Equal(AppTheme.Light, loaded.Theme);
    }

    [Fact]
    public void Every_saved_macro_loads_again_with_the_one_in_use()
    {
        var saved = new AppSettings { Language = AppLanguage.English };
        saved.Macro.Name = "Çiftlik_1";
        saved.Macro.Rate = 3;
        Assert.True(saved.AddMacro());
        saved.Macro.Output = InputBinding.Key(0x1B, 1);
        saved.Macro.Points.Add(new MacroPoint(new ScreenPoint(1, 2)));
        Assert.True(saved.AddMacro());
        saved.Selected = 1;
        Assert.True(saved.Save(FilePath));

        var loaded = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal("Çiftlik_1|Macro 1|Macro 2", string.Join("|", loaded.Macros.Select(m => m.Name)));
        Assert.Equal(1, loaded.Selected);
        Assert.Equal(0x1B, loaded.Macro.Output.VirtualKey);
        Assert.Single(loaded.Macro.Points);
        Assert.Equal(3, loaded.Macros[0].Rate);
        Assert.Empty(loaded.Macros[0].Points);
    }

    [Fact]
    public void Damaged_macros_do_not_take_the_others_with_them()
    {
        Write("{\"selected\":9,\"language\":\"English\",\"macros\":[null,{\"name\":\"  \",\"rate\":-1},{\"name\":\"Mine\",\"trigger\":\"??\",\"rate\":7}]}");
        var loaded = AppSettings.Load(FilePath, new AppSettings());
        Assert.Equal("Macro 1|Mine", string.Join("|", loaded.Macros.Select(m => m.Name)));
        Assert.Equal(NumberRules.MinRate, loaded.Macros[0].Rate);
        Assert.Equal((1, 7.0), (loaded.Selected, loaded.Macro.Rate));
    }

    [Theory]
    [InlineData("{\"macros\":[]}")]
    [InlineData("{\"macros\":[null],\"selected\":-3}")]
    [InlineData("{}")]
    public void There_is_always_one_macro(string content)
    {
        Write(content);
        var loaded = AppSettings.Load(FilePath, new AppSettings { Language = AppLanguage.English });
        Assert.Equal("Macro 1", Assert.Single(loaded.Macros).Name);
        Assert.Equal(new AppSettings().Macro.Trigger, loaded.Macro.Trigger);
    }

    [Fact]
    public void Save_reports_failure_instead_of_throwing()
    {
        Directory.CreateDirectory(FilePath); // a folder where the file should go
        Assert.False(new AppSettings().Save(FilePath));
    }

    [Fact]
    public void First_run_follows_windows()
    {
        var turkish = AppSettings.CreateDefault(CultureInfo.GetCultureInfo("tr-TR"), systemUsesLightTheme: true);
        Assert.Equal((AppLanguage.Turkish, AppTheme.Light), (turkish.Language, turkish.Theme));
        var german = AppSettings.CreateDefault(CultureInfo.GetCultureInfo("de-DE"), systemUsesLightTheme: false);
        Assert.Equal((AppLanguage.English, AppTheme.Dark), (german.Language, german.Theme));
    }

    private void Write(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, content);
    }
}

public class SavedMacroTests
{
    private readonly AppSettings _settings = AppSettings.CreateDefault(CultureInfo.GetCultureInfo("en-US"), systemUsesLightTheme: false);

    private string Names => string.Join("|", _settings.Macros.Select(m => m.Name));

    [Fact]
    public void New_macros_get_the_first_free_number_and_are_in_use()
    {
        _settings.AddMacro();
        _settings.AddMacro();
        _settings.Selected = 1;
        Assert.True(_settings.RemoveMacro());
        Assert.Equal("Macro 1|Macro 3", Names);
        Assert.Equal("Macro 3", _settings.Macro.Name); // the next one took its place
        _settings.AddMacro();
        Assert.Equal("Macro 1|Macro 3|Macro 2", Names);
        Assert.Equal(2, _settings.Selected);
    }

    [Fact]
    public void Removing_the_last_in_the_list_selects_the_one_before()
    {
        _settings.AddMacro();
        Assert.True(_settings.RemoveMacro());
        Assert.Equal(0, _settings.Selected);
        Assert.False(_settings.RemoveMacro()); // one always stays
        Assert.Equal("Macro 1", Names);
    }

    [Fact]
    public void A_copy_has_the_same_values_and_shares_nothing()
    {
        var first = _settings.Macro;
        first.Name = "Farm";
        first.Output = InputBinding.Key(0x1B, 1);
        first.Mode = TriggerMode.Toggle;
        first.Rate = 4;
        first.Limit = 9;
        first.UsePoints = true;
        first.Points.Add(new MacroPoint(new ScreenPoint(1, 2)) { Times = 5, WaitMs = 60 });
        Assert.True(_settings.CopyMacro());
        Assert.True(_settings.CopyMacro());
        Assert.Equal("Farm|Farm 2|Farm 3", Names);

        var copy = _settings.Macro;
        Assert.Equal(
            (first.Trigger, first.Output, TriggerMode.Toggle, 4.0, 9L, true),
            (copy.Trigger, copy.Output, copy.Mode, copy.Rate, copy.Limit, copy.UsePoints));
        Assert.Equal((5, 60), (copy.Points[0].Times, copy.Points[0].WaitMs));
        copy.Points[0].Times = 1;
        copy.Points.Clear();
        Assert.Equal(5, Assert.Single(first.Points).Times);
    }

    [Fact]
    public void The_list_ends_at_its_limit()
    {
        while (_settings.Macros.Count < AppSettings.MaxMacros)
        {
            Assert.True(_settings.AddMacro());
        }

        Assert.False(_settings.AddMacro());
        Assert.False(_settings.CopyMacro());
        Assert.Equal(AppSettings.MaxMacros, _settings.Macros.Count);
    }

    [Theory]
    [InlineData("  Balık  ", "Balık")]
    [InlineData("a\r\nb", "a  b")]
    [InlineData("123456789012345678901234567890xyz", "123456789012345678901234567890")]
    [InlineData("12345678901234567890123456789\U0001F41F", "12345678901234567890123456789")]
    public void Names_are_cleaned(string typed, string expected) => Assert.Equal(expected, new Macro { Name = typed }.Name);

    [Fact]
    public void The_copy_of_a_long_name_still_fits()
    {
        _settings.Macro.Name = new string('x', Macro.MaxNameLength);
        _settings.CopyMacro();
        Assert.Equal(new string('x', Macro.MaxNameLength - 2) + " 2", _settings.Macro.Name);
    }
}

public class NamingTests
{
    private static string Name(InputBinding binding, AppLanguage language, string layout = "en-US", char character = '\0') =>
        KeyNames.For(binding, language, _ => character, CultureInfo.GetCultureInfo(layout));

    [Fact]
    public void Names_follow_the_language()
    {
        Assert.Equal("Sol tık", Name(InputBinding.LeftClick, AppLanguage.Turkish));
        Assert.Equal("Left click", Name(InputBinding.LeftClick, AppLanguage.English));
        Assert.Equal("Boşluk", Name(InputBinding.Key(0x20), AppLanguage.Turkish));
        Assert.Equal("Esc", Name(InputBinding.Key(0x1B), AppLanguage.English));
    }

    [Fact]
    public void Function_and_numpad_keys_are_numbered()
    {
        Assert.Equal("F1", Name(InputBinding.Key(0x70), AppLanguage.English));
        Assert.Equal("F24", Name(InputBinding.Key(0x87), AppLanguage.English));
        Assert.Equal("Num 7", Name(InputBinding.Key(0x67), AppLanguage.English));
        Assert.Equal("Num Enter", Name(InputBinding.Key(0x0D, 0x1C, extended: true), AppLanguage.English));
        Assert.Equal("Enter", Name(InputBinding.Key(0x0D, 0x1C), AppLanguage.English));
    }

    [Fact]
    public void Dotted_and_dotless_i_follow_the_layout()
    {
        Assert.Equal("İ", Name(InputBinding.Key(0xDE), AppLanguage.English, "tr-TR", 'i'));
        Assert.Equal("I", Name(InputBinding.Key(0x49), AppLanguage.Turkish, "en-US", 'i'));
    }

    [Fact]
    public void Unknown_key_still_has_a_name() => Assert.Equal("#232", Name(InputBinding.Key(0xE8), AppLanguage.English));

    [Fact]
    public void Every_text_exists_in_both_languages_with_the_same_placeholders()
    {
        Assert.All(Texts.All.Values, text =>
        {
            Assert.False(string.IsNullOrWhiteSpace(text.Turkish));
            Assert.False(string.IsNullOrWhiteSpace(text.English));
            Assert.Equal(text.Turkish.Contains("{0}"), text.English.Contains("{0}"));
        });
        Assert.NotEmpty(Texts.All.Keys.ToList());
    }
}
