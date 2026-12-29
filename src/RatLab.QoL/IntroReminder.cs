using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.QoL;

[HarmonyPatch(typeof(IntroScreen), "OnEnable")]
internal static class IntroReminder
{
    private const string RowName = "RatLab Intro";

    [HarmonyPostfix]
    private static void Show(IntroScreen __instance)
    {
        // GameCanvas.Awake 会依次激活所有页面，此时设置可能还没载入。
        if (GameCanvas.instance.CurrentScreen != __instance)
            return;

        var next = __instance.StartButton;
        var row = next.transform.parent.Find(RowName);
        if (!row)
        {
            // 原版垂直布局把新行排在翻页按钮下方。保留字体和勾选音效。
            row = Object.Instantiate(SettingsScreen.instance.SkipIntro.transform.parent, next.transform.parent, false);
            row.name = RowName;
            Object.Destroy(row.GetComponentInChildren<LocSetter>());
            var toggle = row.GetComponentInChildren<Toggle>();
            toggle.onValueChanged.AddListener(SetSkip);
            next.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = toggle };
            toggle.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = next };
        }
        row.GetComponentInChildren<TextMeshProUGUI>().text = Plugin.Copy["intro.skip"];
        row.GetComponentInChildren<Toggle>().SetIsOnWithoutNotify(GameSettings.Current.SkipIntro);
    }

    private static void SetSkip(bool skip)
    {
        if (GameSettings.Current.SkipIntro == skip)
            return;
        GameSettings.Current.SkipIntro = skip;
        SettingsScreen.instance.SkipIntro.SetIsOnWithoutNotify(skip);
        SettingsScreen.SaveSettings();
    }
}
