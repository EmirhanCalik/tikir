using System;
using System.Globalization;

namespace Tikir.Core;

public enum InputKind
{
    Key,
    LeftButton,
    RightButton,
    MiddleButton,
    X1Button,
    X2Button,
}

/// <summary>One physical keyboard key or mouse button.</summary>
public sealed class InputBinding : IEquatable<InputBinding>
{
    public static readonly InputBinding LeftClick = new(InputKind.LeftButton);

    private InputBinding(InputKind kind, int virtualKey = 0, int scanCode = 0, bool extended = false)
    {
        Kind = kind;
        VirtualKey = virtualKey;
        ScanCode = scanCode;
        Extended = extended;
    }

    public InputKind Kind { get; }
    public int VirtualKey { get; }
    public int ScanCode { get; }

    /// <summary>True for keys such as the arrows, Right Ctrl or numpad Enter.</summary>
    public bool Extended { get; }

    public bool IsMouse => Kind != InputKind.Key;

    public static InputBinding Mouse(InputKind button)
    {
        if (button == InputKind.Key)
        {
            throw new ArgumentException("Not a mouse button.", nameof(button));
        }

        return new InputBinding(button);
    }

    public static InputBinding Key(int virtualKey, int scanCode = 0, bool extended = false)
    {
        if (virtualKey is < 1 or > 254)
        {
            throw new ArgumentOutOfRangeException(nameof(virtualKey));
        }

        if (scanCode is < 0 or > 255)
        {
            throw new ArgumentOutOfRangeException(nameof(scanCode));
        }

        return new InputBinding(InputKind.Key, virtualKey, scanCode, extended);
    }

    /// <summary>
    /// Same physical key? Scan codes win because the virtual key of a numpad key changes with
    /// Num Lock. Input made by other software can lack a scan code, so fall back to the virtual key.
    /// </summary>
    public bool Matches(InputBinding other)
    {
        if (Kind != other.Kind)
        {
            return false;
        }

        if (IsMouse)
        {
            return true;
        }

        return ScanCode != 0 && other.ScanCode != 0
            ? ScanCode == other.ScanCode && Extended == other.Extended
            : VirtualKey == other.VirtualKey;
    }

    /// <summary>Text form used in the settings file, for example "LeftButton" or "Key:27:1:0".</summary>
    public string Serialize() => IsMouse
        ? Kind.ToString()
        : string.Format(CultureInfo.InvariantCulture, "Key:{0}:{1}:{2}", VirtualKey, ScanCode, Extended ? 1 : 0);

    public static bool TryParse(string? text, out InputBinding? binding)
    {
        binding = null;
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var parts = text!.Split(':');
        if (parts.Length == 1)
        {
            foreach (InputKind kind in Enum.GetValues(typeof(InputKind)))
            {
                if (kind != InputKind.Key && kind.ToString() == text)
                {
                    binding = new InputBinding(kind);
                    return true;
                }
            }

            return false;
        }

        if (parts.Length != 4 || parts[0] != "Key"
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var virtualKey)
            || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var scanCode)
            || virtualKey is < 1 or > 254 || scanCode > 255
            || parts[3] is not ("0" or "1"))
        {
            return false;
        }

        binding = new InputBinding(InputKind.Key, virtualKey, scanCode, parts[3] == "1");
        return true;
    }

    public bool Equals(InputBinding? other) => other is not null
        && Kind == other.Kind && VirtualKey == other.VirtualKey
        && ScanCode == other.ScanCode && Extended == other.Extended;

    public override bool Equals(object? obj) => Equals(obj as InputBinding);

    public override int GetHashCode() =>
        ((int)Kind << 20) | (VirtualKey << 9) | (ScanCode << 1) | (Extended ? 1 : 0);

    public override string ToString() => Serialize();
}
