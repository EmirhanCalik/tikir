using System;
using System.Globalization;
using Tikir.Core;

namespace Tikir.Native;

/// <summary>Names keys the way the user's own keyboard layout prints them.</summary>
public static class KeyboardLayout
{
    public static string NameOf(InputBinding binding, AppLanguage language)
    {
        var layout = NativeMethods.GetKeyboardLayout(0);
        return KeyNames.For(binding, language, key => CharacterOf(key, layout), CultureOf(layout));
    }

    private static char CharacterOf(int virtualKey, IntPtr layout)
    {
        // The top bit marks a dead key such as ^ or ¨. The character itself is in the low word.
        var result = NativeMethods.MapVirtualKeyEx((uint)virtualKey, NativeMethods.MAPVK_VK_TO_CHAR, layout);
        return (char)(result & 0xFFFF);
    }

    private static CultureInfo CultureOf(IntPtr layout)
    {
        try
        {
            return CultureInfo.GetCultureInfo((int)(layout.ToInt64() & 0xFFFF));
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }
}
