using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class WispLesson
{
    private static readonly TextTable Copy = new(typeof(WispLesson), "wisp-lesson");
    private static RatController _rat, _patient;
    private static Light _lamp;
    internal static bool Preview { get; private set; }
    internal static bool Rescuing => _patient;
    internal static string MoveHint => Copy.Prompt("move", PracticeHud.SprintKey);

    internal static void Start()
    {
        _rat = Exercises.Mice[0];
        // 笼门背光，第三人称下尤其难辨。灯留在练习点，跑出光圈就回到餐厅原照明。
        _lamp = new GameObject("RatLab Wisp light").AddComponent<Light>();
        _lamp.type = LightType.Point;
        _lamp.shadows = LightShadows.None;
        _lamp.renderingLayerMask = 3;
        _lamp.color = new Color32(255, 236, 211, 255);
        _lamp.range = 2.8f;
        _lamp.intensity = 4.5f;
        _lamp.gameObject.AddComponent<HDAdditionalLightData>().affectsVolumetric = false;
        LightPracticeArea();
    }

    private static void LightPracticeArea() =>
        _lamp.transform.position = _rat.CharacterController.transform.position + Vector3.up * .85f;

    // 在原版计时入口认实际操作者。仅瞄准、队友读条和上一课残留的候选不会显形。
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static void Observe(Interactable __instance)
    {
        if (Room.Current == Course.Wisp && __instance.IsTimingVar.Value && _rat && __instance.InteractingPlayer == _rat)
            Wisp.Observe(__instance);
    }

    internal static void Tick()
    {
        if (Preview && _rat && _rat.IsControlled && !_rat.InFirstPerson())
            WispVisual.Show(Exercises.Chef, _rat);
    }

    internal static (string Goal, string Hint) Lesson
    {
        get
        {
            if (Preview)
                return (Copy.Format("preview", Mathf.RoundToInt(Wisp.Opacity(_rat) * 100f)),
                    Copy.Prompt("return", PracticeHud.SprintKey));
            if (Wisp.Reading(_rat))
                return (Copy["hold"], Copy["cancel"]);
            if (_patient)
                return _patient.IsStunnedOrDead() || TrapSnare.Remaining(_patient) > 0
                    ? (Copy.Prompt("revive", PracticeHud.UseKey), Copy["exposed"])
                    : (Copy["helped"], Copy["again"]);
            if (Exercises.Door.IsOpenVar.Value)
                return (Copy["opened"], Copy["again"]);
            return (MoveHint, Copy.Prompt("door", PracticeHud.UseKey));
        }
    }

    internal static void Retry() => Restart(Rescuing);

    private static void Restart(bool revive)
    {
        Room.Select(Course.Wisp);
        if (revive)
        {
            _patient = Exercises.Mice[3];
            Exercises.FaceInjuredPartner(_patient);
            LightPracticeArea();
        }
    }

    internal static void Assist(Key key)
    {
        if (key is Key.G or Key.T)
            Restart(key == Key.G);
        else if (key == Key.V)
        {
            Preview = !Preview;
            if (!Preview)
                WispVisual.Release();
        }
    }

    internal static void End()
    {
        if (_lamp)
        {
            _lamp.enabled = false;
            Object.Destroy(_lamp.gameObject);
        }
        _lamp = null;
        if (_rat && _rat.IsSpawned && Round.Active)
        {
            Stop(Exercises.Door);
            if (_patient)
                Stop(_patient.GetComponentInChildren<RatReviveInteractable>());
        }
        Preview = false;
        _rat = _patient = null;
        WispVisual.Reset();

        static void Stop(Interactable action)
        {
            if (!action || !action.IsSpawned || !action.IsTimingVar.Value || action.InteractingPlayer != _rat)
                return;
            action.StopInteract(_rat);
            _rat.LastInteractedInteractables.Remove(action);
        }
    }
}
