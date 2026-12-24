using System;
using System.Globalization;

namespace Tikir.Core;

/// <summary>Limits, parsing and formatting for the two numbers the user can type.</summary>
public static class NumberRules
{
    public const double MinRate = 0.1;
    public const double MaxRate = 500;
    public const long MaxLimit = 999_999_999;

    public static double ClampRate(double rate) =>
        double.IsNaN(rate) ? 10 : Math.Min(MaxRate, Math.Max(MinRate, Math.Round(rate, 1)));

    public static long ClampLimit(long limit) => Math.Min(MaxLimit, Math.Max(0, limit));

    /// <summary>Accepts both "2.5" and "2,5". Out-of-range numbers are clamped.</summary>
    public static bool TryParseRate(string? text, out double rate)
    {
        rate = 0;
        if (!double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        rate = ClampRate(value);
        return true;
    }

    public static bool TryParseLimit(string? text, out long limit)
    {
        limit = 0;
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return true;
        }

        foreach (var c in trimmed)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }
        }

        limit = long.TryParse(trimmed, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? ClampLimit(value)
            : MaxLimit;
        return true;
    }

    public static string FormatRate(double rate, CultureInfo culture) => rate.ToString("0.#", culture);

    /// <summary>Slider position 0..1 to rate. Logarithmic, so low rates are easy to hit too.</summary>
    public static double RateFromSlider(double position) =>
        Math.Round(Math.Pow(MaxRate, Math.Min(1, Math.Max(0, position))));

    public static double SliderFromRate(double rate) =>
        Math.Min(1, Math.Max(0, Math.Log(ClampRate(rate)) / Math.Log(MaxRate)));
}
