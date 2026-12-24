using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tikir.Core;

/// <summary>Short names printed on the keycaps.</summary>
public static class KeyNames
{
    private static readonly Dictionary<int, (string Turkish, string English)> Named = new()
    {
        [0x08] = ("Geri sil", "Backspace"),
        [0x09] = ("Tab", "Tab"),
        [0x0D] = ("Enter", "Enter"),
        [0x10] = ("Shift", "Shift"),
        [0x11] = ("Ctrl", "Ctrl"),
        [0x12] = ("Alt", "Alt"),
        [0x13] = ("Pause", "Pause"),
        [0x14] = ("Caps Lock", "Caps Lock"),
        [0x1B] = ("Esc", "Esc"),
        [0x20] = ("Boşluk", "Space"),
        [0x21] = ("Page Up", "Page Up"),
        [0x22] = ("Page Down", "Page Down"),
        [0x23] = ("End", "End"),
        [0x24] = ("Home", "Home"),
        [0x25] = ("←", "←"),
        [0x26] = ("↑", "↑"),
        [0x27] = ("→", "→"),
        [0x28] = ("↓", "↓"),
        [0x2C] = ("Print Screen", "Print Screen"),
        [0x2D] = ("Insert", "Insert"),
        [0x2E] = ("Delete", "Delete"),
        [0x5B] = ("Win", "Win"),
        [0x5C] = ("Sağ Win", "Right Win"),
        [0x5D] = ("Menü", "Menu"),
        [0x6A] = ("Num *", "Num *"),
        [0x6B] = ("Num +", "Num +"),
        [0x6C] = ("Num ,", "Num ,"),
        [0x6D] = ("Num -", "Num -"),
        [0x6E] = ("Num .", "Num ."),
        [0x6F] = ("Num /", "Num /"),
        [0x90] = ("Num Lock", "Num Lock"),
        [0x91] = ("Scroll Lock", "Scroll Lock"),
        [0xA0] = ("Sol Shift", "Left Shift"),
        [0xA1] = ("Sağ Shift", "Right Shift"),
        [0xA2] = ("Sol Ctrl", "Left Ctrl"),
        [0xA3] = ("Sağ Ctrl", "Right Ctrl"),
        [0xA4] = ("Sol Alt", "Left Alt"),
        [0xA5] = ("Sağ Alt", "Right Alt"),
        [0xAD] = ("Sessiz", "Mute"),
        [0xAE] = ("Ses -", "Volume -"),
        [0xAF] = ("Ses +", "Volume +"),
        [0xB0] = ("Sonraki", "Next"),
        [0xB1] = ("Önceki", "Previous"),
        [0xB2] = ("Medya dur", "Media stop"),
        [0xB3] = ("Oynat", "Play"),
    };

    /// <param name="binding">Key or button to name.</param>
    /// <param name="language">Interface language.</param>
    /// <param name="layoutCharacter">Character the active keyboard layout prints for a virtual key, or '\0'.</param>
    /// <param name="layoutCulture">Culture of that layout. Decides whether "i" becomes "İ" or "I".</param>
    public static string For(InputBinding binding, AppLanguage language, Func<int, char> layoutCharacter, CultureInfo layoutCulture)
    {
        var turkish = language == AppLanguage.Turkish;
        switch (binding.Kind)
        {
            case InputKind.LeftButton: return turkish ? "Sol tık" : "Left click";
            case InputKind.RightButton: return turkish ? "Sağ tık" : "Right click";
            case InputKind.MiddleButton: return turkish ? "Orta tık" : "Middle click";
            case InputKind.X1Button: return turkish ? "Fare 4" : "Mouse 4";
            case InputKind.X2Button: return turkish ? "Fare 5" : "Mouse 5";
        }

        var key = binding.VirtualKey;
        if (key == 0x0D && binding.Extended)
        {
            return "Num Enter";
        }

        if (Named.TryGetValue(key, out var name))
        {
            return turkish ? name.Turkish : name.English;
        }

        if (key is >= 0x60 and <= 0x69)
        {
            return "Num " + (key - 0x60).ToString(CultureInfo.InvariantCulture);
        }

        if (key is >= 0x70 and <= 0x87)
        {
            return "F" + (key - 0x6F).ToString(CultureInfo.InvariantCulture);
        }

        var character = layoutCharacter(key);
        return character > ' '
            ? char.ToUpper(character, layoutCulture).ToString()
            : string.Format(CultureInfo.InvariantCulture, "#{0}", key);
    }
}
