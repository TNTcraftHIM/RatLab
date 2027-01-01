using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.LocalPair;

public sealed partial class PairProbe
{
    private static string _gallery;
    private static bool _book;
    private static Keyboard _pictureKeyboard;
    private static int _pictureSettings, _pictureSaves;
    private static string EmptyProfile => Path.Combine(Paths.GameRootPath, ".trio-no-profile");

    private static void IsolateProfile(Harmony harmony)
    {
        if (!Guid.TryParseExact(_token.Substring("pair17_".Length), "N", out _) ||
            new DirectoryInfo(Paths.GameRootPath).Name != Role ||
            File.Exists(Path.Combine(_root, "expanded.json")) || Directory.Exists(EmptyProfile))
            throw new InvalidOperationException("Expected an empty profile on a standard pair.");
        // Use the same absent paths as TrioIsolation. LocalPair's existing SaveSettings
        // guard suppresses writes, but does not stop the original settings and save reads.
        harmony.Patch(AccessTools.PropertyGetter(typeof(SettingsScreen), "settingsPath"),
            prefix: new HarmonyMethod(typeof(PairProbe), nameof(PictureSettings)));
        harmony.Patch(AccessTools.PropertyGetter(typeof(SettingsScreen), "sharedSettingsPath"),
            prefix: new HarmonyMethod(typeof(PairProbe), nameof(PictureSave)));
    }

    private static void InstallPictures(Harmony harmony)
    {
        _gallery = HudCapture.Gallery(_root, _token);
        if (!Host)
        {
            harmony.Patch(AccessTools.Method(Advanced("ChefChoice"), "Receive"),
                postfix: new HarmonyMethod(typeof(PairProbe), nameof(ChoiceReceived)));
            return;
        }
        harmony.Patch(AccessTools.Method(Advanced("JobDraw"), "Chefs"),
            prefix: new HarmonyMethod(typeof(PairProbe), nameof(FirstStyle)));
        harmony.Patch(AccessTools.Method(typeof(InputController), nameof(InputController.GetShowTodo)),
            postfix: new HarmonyMethod(typeof(PairProbe), nameof(HoldBook)));
    }

    private static bool PictureSettings(ref string __result)
    {
        _pictureSettings++;
        __result = Path.Combine(EmptyProfile, "settings.json");
        return false;
    }

    private static bool PictureSave(ref string __result)
    {
        _pictureSaves++;
        __result = Path.Combine(EmptyProfile, "main.sav");
        return false;
    }

    private static void ChoiceReceived() =>
        Log($"pictures offer prompt={Read(Advanced("ChefChoice"), "_prompt")} " +
            $"keyboard={Keyboard.current != null} gamepad={Gamepad.current != null} controller={InputController.instance.CurrentSchemeIsController}");

    // Only the first draw is deterministic. The real offer, ready message, choice UI and
    // timeout run normally, leaving Cloak selected for the existing three-round exercise.
    private static void FirstStyle(ref Func<int, int> pick)
    {
        if (_round == 1)
            pick = count => count == 2 ? 1 : throw new InvalidOperationException("Expected Listen and Cloak.");
    }

    private static void HoldBook(ref bool __result) => __result |= _book;

    private static void VerifyProfile() =>
        Require("isolated settings and save paths",
            _pictureSettings > 0 && _pictureSaves > 0 && !Directory.Exists(EmptyProfile));

    private static void PreparePictures()
    {
        // Batch players may have no keyboard. The real choice HUD needs a device to
        // resolve its key labels. Supply one only if absent, without pressing a key.
        if (Keyboard.current == null)
            _pictureKeyboard = InputSystem.AddDevice<Keyboard>();
        Log($"pictures addedKeyboard={_pictureKeyboard != null} settings={_pictureSettings} saves={_pictureSaves}");
        string original = GameSettings.Current.LanguageName;
        const string language = "Chinese (Simplified)";
        if (SokLoc.instance.CurrentLanguage != language)
            SokLoc.instance.SetLanguage(language);
        Require("temporary language", SokLoc.instance.CurrentLanguage == language && GameSettings.Current.LanguageName == original);
        if (Host)
        {
            var settings = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
            settings.SaveOnConfigSet = false;
            RoleBook.Switch("Listen").Value = true;
            Log("pictures first draw=Cloak pool=Listen,Cloak");
        }
    }

    private static IEnumerable<Func<bool>> OpeningPictures()
    {
        bool Intro() => (bool)Read(Advanced("RoleIntro"), "Showing");
        bool Skill()
        {
            var meter = Read(Advanced("NativeHud"), "_primary");
            return meter != null && Read(meter, "Root") is RectTransform bar && bar && bar.gameObject.activeInHierarchy;
        }
        if (OwnChef)
        {
            var hud = Advanced("ChefChoiceHud");
            Log($"pictures waiting prompt={Read(Advanced("ChefChoice"), "_prompt")} hud={Read(hud, "_count")}");
            yield return Until("two live chef options", () => Read(hud, "_root") is RectTransform choices && choices &&
                choices.gameObject.activeInHierarchy && (int)Read(hud, "_count") == 2, 8);
            Picture("choice");
        }
        yield return Until("opening role and skill", () => Intro() && Skill());
        Picture("intro");
        if (!OwnChef)
        {
            var screen = (GameScreen)Canvas.CurrentScreen;
            Log($"pictures host offered={Read(Advanced("ChefChoice"), "_sent")}");
            _book = true;
            // TodoList uses a spring. Wait for it to settle at full scale before rendering.
            int settled = 0;
            yield return Until("native task book", () =>
            {
                bool open = Mathf.Abs(screen.TodoList.localScale.x - 1f) < .001f &&
                    screen.PlanParent.GetComponentsInChildren<PlanElement>().Count(p => p.GoalText.isActiveAndEnabled) >= 2;
                settled = open ? settled + 1 : 0;
                return settled >= 3;
            });
            Picture("book");
            _book = false;
            yield return Until("task book closed", () => screen.TodoList.localScale.x < .1f && screen.TodoText.isActiveAndEnabled);
        }
        yield return Until("skill after opening", () => !Intro() && Skill());
        Picture("skill");
        yield return Gate("pictures");
        if (_pictureKeyboard != null)
            InputSystem.RemoveDevice(_pictureKeyboard);
        if (Host)
            RoleBook.Switch("Listen").Value = false;
    }

    private static void Picture(string stage) =>
        Log($"picture={stage} bytes={HudCapture.Save(_gallery, Role, stage)}");
}
