using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using TMPro;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string _language;
    private static string _settingsLanguage;
    private const string Chinese = "Chinese (Simplified)";
    private static void CheckIsolation(string step)
    {
        bool saveHook = Harmony.GetPatchInfo(AccessTools.Method(typeof(SettingsScreen), nameof(SettingsScreen.SaveSettings)))
            ?.Prefixes.Any(patch => patch.owner == "test.localtrio17.offline" &&
                patch.PatchMethod.DeclaringType == typeof(RatLab.LocalPair.Isolation) &&
                patch.PatchMethod.ReturnType == typeof(bool)) == true;
        bool absent = !Directory.Exists(Path.GetDirectoryName(TrioIsolation.Scratch("settings.json")));
        Log($"profile stage={step} saveHook={saveHook} isolated={absent} lookups={TrioIsolation.SettingsLookups}/{TrioIsolation.SaveLookups} blocked={TrioIsolation.BlockedSaves}");
        Require(step + " native profile isolated", saveHook && absent && TrioIsolation.SettingsLookups > 0 &&
            TrioIsolation.SaveLookups > 0 && (_settingsLanguage == null || GameSettings.Current.LanguageName == _settingsLanguage));
    }

    private static void SelectLanguage(bool english)
    {
        CheckIsolation(english ? "switch" : "baseline");
        _settingsLanguage ??= GameSettings.Current.LanguageName;
        _language = english ? "English" : Chinese;
        if (SokLoc.instance.CurrentLanguage != _language)
            SokLoc.instance.SetLanguage(_language);
        Require("temporary language selection", SokLoc.instance.CurrentLanguage == _language &&
            GameSettings.Current.LanguageName == _settingsLanguage);
        Log($"locale active={_language} gameSettingsUntouched=True nativeLabel={Clean(SokLoc.Translate("label_settings"))}");
    }

    private static string Clean(string value) => (value ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
    private static bool Visible(TextMeshProUGUI label) => label && label.isActiveAndEnabled &&
        label.gameObject.activeInHierarchy && label.transform.lossyScale.sqrMagnitude > .0001f &&
        label.color.a > .01f && !string.IsNullOrWhiteSpace(label.text);
    // A collapsed card row reads as "-". A row that is cut off reads as null.
    private static string Row(TextMeshProUGUI label) => !label ? null : !label.isActiveAndEnabled ? "-" :
        Visible(label) && !label.isTextTruncated && !label.isTextOverflowing ? label.text : null;
    private static string TextOf(TextMeshProUGUI label)
    {
        var text = Clean(label.text);
        return label.isTextOverflowing ? text + $"[overflow width={label.preferredWidth:F1}/{label.rectTransform.rect.width:F1}]" : text;
    }
    private static void Hud(string stage)
    {
        var screen = Canvas.GetScreen<GameScreen>();
        var lang = SokLoc.instance.CurrentLanguage;
        if (lang != _language || GameSettings.Current.LanguageName != _settingsLanguage)
            throw new InvalidOperationException("local language changed unexpectedly");
        var panels = new[] { screen.transform.Find("RatLab Skill"), screen.transform.Find("Skill feedback") };
        var labels = panels.Where(panel => panel && panel.gameObject.activeInHierarchy)
            .SelectMany(panel => panel.GetComponentsInChildren<TextMeshProUGUI>()).Where(Visible).ToArray();
        string display = string.Join(" | ", labels.Select(label => label.name + "=" + TextOf(label)));
        string buttons = string.Join(" | ", screen.InteractElements.Where(e => e && e.Enable && Visible(e.InteractText))
            .Select(e => $"{e.ControlName}[{Clean(e.ControlText?.text)}]={TextOf(e.InteractText)}"));
        string notices = string.Join(" | ", screen.GetComponentsInChildren<GameMessageElement>()
            .Where(e => e && Visible(e.MessageText)).Select(e => TextOf(e.MessageText)));
        int cjk = display.Count(c => c is >= '\u3400' and <= '\u9fff');
        Log($"hud stage={stage} lang={lang} job={Job} labels={labels.Length} cjk={cjk} overflow={labels.Count(l => l.isTextOverflowing)} text=[{display}]");
        Log($"buttons stage={stage} lang={lang} native=[{buttons}] notices=[{notices}]");
        if (_shell && _shell.IsOwner && stage is "worn" or "free" or "cooldown")
            Require(stage + " active English-scene skill labels sampled", labels.Length > 0);
    }
}
