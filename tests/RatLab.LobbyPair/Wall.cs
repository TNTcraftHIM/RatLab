using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static Transform _target, _eye;
    private static bool _placingEye;
    private static int _useFrame = -1;
    private static Vector3 _eyePosition;
    private static Quaternion _eyeRotation;

    private static bool GuestMenuIsolated()
    {
        if (Canvas.CurrentScreen is not PauseScreen pause || !Body || !Body.gameObject.activeInHierarchy || !ReadOnly)
            return false;
        var close = CloseButton;
        return !pause.StartGameButton.gameObject.activeInHierarchy && close && close.gameObject.activeInHierarchy &&
            close.GetComponent<CustomButton>().ButtonEnabled && Texts(close).Contains("×");
    }

    // Supply an eye pose only while the real panel reads input. The wall's own ray, physics query,
    // range, first-person check, interaction priority, prompt and Use handler are left intact.
    private static void AimForPanel()
    {
        if (!_target || !_eye || !Lobby())
            return;
        var slot = Object.FindAnyObjectByType<TestModeEnabler>().TestModePostit.transform;
        var box = slot.GetComponent<BoxCollider>();
        var rat = (RatController)Game.GetControlledPlayerController();
        _eyePosition = _eye.position;
        _eyeRotation = _eye.rotation;
        var center = _target.TransformPoint(box.center);
        float distance = Mathf.Min(.14f, rat.MaxInteractDistance * .6f);
        _eye.SetPositionAndRotation(center + _target.forward * distance, Quaternion.LookRotation(-_target.forward, _target.up));
        _placingEye = true;
    }

    private static void RestoreEye()
    {
        if (_placingEye && _eye)
            _eye.SetPositionAndRotation(_eyePosition, _eyeRotation);
        _placingEye = false;
    }

    private static IEnumerable<Func<bool>> ExerciseNote()
    {
        if (!Host)
        {
            yield return Until("restore original pause layout", () =>
                Canvas.GetScreen<PauseScreen>().StartGameButton.transform.parent.gameObject.activeSelf);
            Canvas.SetScreen<PauseScreen>();
            yield return Until("ordinary pause", () => !Busy && Canvas.CurrentScreen is PauseScreen pause &&
                pause.StartGameButton.gameObject.activeInHierarchy && !ReadOnly && (!Body || !Body.gameObject.activeInHierarchy));
            Require(!ReadOnly, "ordinary pause restored");
            Canvas.SetScreen<GameScreen>();
            yield return Until("return to note", () => Lobby() && Wall());
        }
        yield return Gate("note");
        var mouse = (RatController)Game.GetControlledPlayerController();
        bool first = mouse.InFirstPersonVar.Value;
        if (!first)
            mouse.InFirstPersonVar.Value = true;
        yield return Until("controllable rat", () => mouse.CanControlCharacter() && mouse.InFirstPersonVar.Value &&
            !mouse.PossibleInteractables.Any(other => other && other.InteractionKey == InteractionKey.Use));
        _eye = mouse.FirstPersonCameraPosition;
        var nest = Object.FindAnyObjectByType<TestModeEnabler>();
        _target = nest.TestModePostit.transform.parent.Find("RatLab · 模组设置");
        new Harmony(Id).Patch(AccessTools.Method(_panel, "LateUpdate"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(AimForPanel)),
            finalizer: new HarmonyMethod(typeof(TrioProbe), nameof(RestoreEye)));
        string action = Host ? "打开" : "Open";
        yield return Until("aimed prompt", () => _target.GetComponentsInChildren<TextMeshPro>().Any(t =>
            t.isActiveAndEnabled && t.text.Contains(action) && t.text.Contains("[")));
        Require(Wall() && Lobby(), "wall shows Use prompt");
        _useFrame = Time.frameCount;
        yield return Until("wall Use opens panel", () => !Busy && OnMatchTab() && (Host
            ? Canvas.CurrentScreen is LobbySettingsScreen && !ReadOnly
            : GuestMenuIsolated()));
        _target = _eye = null;
        if (!first)
            mouse.InFirstPersonVar.Value = false;
        Require(!Wall() && ReadOnly != Host, "wall Use opened correct panel");
        if (!Host)
        {
            NavigationOnly(true);
            Click(CloseButton);
            yield return Until("guest close collapses board", () => !Busy && Canvas.CurrentScreen is PauseScreen pause &&
                ReadOnly && !Body && Sticker && Sticker.gameObject.activeInHierarchy &&
                pause.StartGameButton.gameObject.activeInHierarchy);
        }
        _f8 = Time.frameCount;
        yield return Until("wall panel closed", () => Lobby() && !ReadOnly && Wall() &&
            (Host || Canvas.GetScreen<PauseScreen>().StartGameButton.transform.parent.gameObject.activeSelf));
        Require(!Body && Wall(), Host ? "wall panel closed" : "guest close restored pause layout");
    }
}
