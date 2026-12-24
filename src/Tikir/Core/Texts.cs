using System.Collections.Generic;
using System.Globalization;

namespace Tikir.Core;

/// <summary>All interface text. Each entry has the same order: Turkish, English.</summary>
public static class Texts
{
    public static IReadOnlyDictionary<string, (string Turkish, string English)> All { get; } =
        new Dictionary<string, (string, string)>
        {
            ["SavedMacro"] = ("Kayıtlı makro", "Saved macro"),
            ["MacroName"] = ("Makro {0}", "Macro {0}"),
            ["MacroNameBox"] = ("Makronun adı", "Name of the macro"),
            ["ChooseMacro"] = ("Makro seç, ekle ya da düzenle", "Choose, add or manage macros"),
            ["NewMacro"] = ("Yeni makro", "New macro"),
            ["CopyMacro"] = ("Bunu kopyala", "Duplicate this one"),
            ["RenameMacro"] = ("Adını değiştir", "Rename"),
            ["RemoveMacro"] = ("Bunu sil", "Delete this one"),
            ["RemoveMacroSure"] = ("Silmek için yeniden tıkla", "Click again to delete"),
            ["Trigger"] = ("Tetikleyici", "Trigger"),
            ["Output"] = ("Basılacak tuş", "Key to press"),
            ["ChangeTrigger"] = ("Tetikleyiciyi değiştir", "Change trigger"),
            ["ChangeOutput"] = ("Basılacak tuşu değiştir", "Change key to press"),
            ["Listening"] = ("Bir tuşa bas", "Press a key"),
            ["ListeningHint"] = ("Klavyeden bir tuşa ya da fare düğmesine bas", "Press any keyboard key or mouse button"),
            ["Presses"] = ("basış", "presses"),
            ["Rate"] = ("Saniyede basış", "Presses per second"),
            ["Where"] = ("Nereye", "Where"),
            ["AtPointer"] = ("İmlecin yeri", "At pointer"),
            ["AtPoints"] = ("Noktalar", "At points"),
            ["Points"] = ("Noktalar", "Points"),
            ["PointCount"] = ("{0} nokta", "{0} points"),
            ["OnePoint"] = ("1 nokta", "1 point"),
            ["PointName"] = ("Nokta {0}", "Point {0}"),
            ["EditPoints"] = ("Noktaları düzenle", "Edit points"),
            ["PointsHint"] = ("Noktalara sırayla basar, sonra başa döner.", "Presses the points in order, then starts over."),
            ["PointsShortcut"] = ("Düzenlemek için {0}", "Press {0} to edit them"),
            ["AddHint"] = ("Boş yere tıkla: nokta ekle. Sürükle: taşı", "Click an empty spot to add a point. Drag to move it"),
            ["Full"] = ("En fazla 99 nokta eklenebilir", "99 points is the most"),
            ["RemoveAll"] = ("Hepsini sil", "Remove all"),
            ["Remove"] = ("Noktayı sil", "Remove point"),
            ["Done"] = ("Bitti", "Done"),
            ["Times"] = ("Kaç kez", "Times"),
            ["Wait"] = ("Her basıştan sonra bekle (ms)", "Wait after each press (ms)"),
            ["Mode"] = ("Çalışma şekli", "Mode"),
            ["Hold"] = ("Basılı tut", "Hold"),
            ["Toggle"] = ("Aç / kapat", "Toggle"),
            ["Limit"] = ("Şu kadar basınca dur", "Stop after"),
            ["LimitHint"] = ("0 = sınırsız", "0 = no limit"),
            ["Stop"] = ("Durdur", "Stop"),
            ["ReadyHold"] = ("Hazır. Çalıştırmak için {0} basılı tut", "Ready. Hold {0} to run"),
            ["ReadyToggle"] = ("Hazır. Başlatmak için {0}", "Ready. Press {0} to start"),
            ["RunningHold"] = ("Çalışıyor. Bırakınca durur", "Running. Release to stop"),
            ["RunningToggle"] = ("Çalışıyor. Durdurmak için {0}", "Running. Press {0} to stop"),
            ["PausedMouse"] = ("Bekliyor. İmleci bu pencereden çıkar", "Waiting. Move the pointer off this window"),
            ["PausedKey"] = ("Bekliyor. Tuşun gideceği pencereye geç", "Waiting. Switch to the target window"),
            ["PausedPoint"] = ("Bekliyor. Bu pencereyi noktanın üstünden çek", "Waiting. Move this window off the point"),
            ["LimitReached"] = ("Sınıra ulaştı ve durdu", "Limit reached, stopped"),
            ["Blocked"] = ("Windows tuş göndermeyi engelledi", "Windows blocked the input"),
            ["HookFailed"] = ("Windows tuş dinlemeye izin vermedi. Tıkır'ı yeniden başlat", "Windows refused key listening. Restart Tıkır"),
            ["ToLight"] = ("Açık temaya geç", "Switch to light theme"),
            ["ToDark"] = ("Koyu temaya geç", "Switch to dark theme"),
            ["SwitchLanguage"] = ("Switch to English", "Türkçeye geç"),
            ["Minimize"] = ("Küçült", "Minimize"),
            ["Close"] = ("Kapat", "Close"),
        };

    public static string Get(string key, AppLanguage language)
    {
        var (turkish, english) = All[key];
        return language == AppLanguage.Turkish ? turkish : english;
    }

    public static CultureInfo Culture(AppLanguage language) =>
        CultureInfo.GetCultureInfo(language == AppLanguage.Turkish ? "tr-TR" : "en-US");
}
