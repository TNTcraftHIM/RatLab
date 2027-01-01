#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 一次重练只演一趟追逐。抓到、同屋反击或到时就复电，练习不另设冷却。
internal static class NightShiftTrial
{
    private enum Phase { Ready, Dark, Caught, Stunned, Finished }

    // 给第一次切到鼠的人留出找灯时间，暂借守望者一次巡逻的时长，待试玩。
    internal const float Seconds = 15f;
    private static readonly TextTable Copy = new(typeof(NightShiftTrial), "night-shift-trial");
    private static readonly List<Coat> Mice = new();
    private static NightShiftLights _lights;
    private static Phase _phase;
    private static float _until;
    private static RatController Mouse => Exercises.Mice[0];
    internal static string Title => Copy["title"];
    internal static bool Dark => _phase == Phase.Dark;
    internal static bool Lit { get; private set; }

    internal static void Begin()
    {
        var game = GameManager.instance;
        if (!ContentTrial.NightShift || !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            NativeReorder.Active)
            throw new InvalidOperationException("Night watch requires the original practice restaurant.");

        _lights = new NightShiftLights();
        _lights.Lower();
        foreach (var rat in Exercises.Mice)
            Mice.Add(new Coat(rat));

        // 办公室原版厨师出生点向东看，鼠在门内的开关前。眼高与落脚余量沿用 Exercises.FaceRat 和 PhoneRelay。
        var target = _lights.Office.transform;
        var spot = target.position - target.right * (Mouse.MaxInteractDistance * .85f);
        spot.y = .125f;
        Mouse.TeleportTo(spot, Quaternion.LookRotation(target.position - spot - Vector3.up * .085f));
        Mouse.Velocity = Vector3.zero;
        var spawn = game.GetChefSpawnPoint().position;
        spawn.y = .035f;
        Exercises.FaceChef(spawn, spot);
        Physics.SyncTransforms();
    }

    internal static bool TryUse(ChefController chef)
    {
        if (!ContentTrial.NightShift || _phase != Phase.Ready || !chef.IsControlled ||
            !chef.CanControlCharacter() || chef.IsHoldingItem)
            return false;
        _lights.Cut(chef, Mouse);
        _phase = Phase.Dark;
        _until = Time.time + Seconds;
        return true;
    }

    internal static void Assist(Key key)
    {
        if (key != Key.G)
            return;
        Exercises.ReleaseTrialInputs(Exercises.Chef.IsControlled ? Exercises.Chef : Mouse);
        Exercises.SwitchSide();
        Room.Refresh();
    }

    internal static void Tick()
    {
        if (!Dark)
            return;
        var chef = Exercises.Chef;
        if (chef.HeldRat)
            Finish(Phase.Caught);
        else if (Time.time >= _until)
            Finish(Phase.Finished);
        else if (_lights.TurnedOnHere(Mouse, chef.CharacterController.transform.position))
        {
            Finish(Phase.Stunned);
            // 沿用格斗家短晕和禁抓。不开白闪，不放下物品，也不再给鼠加速。
            ChefStun.Apply(chef, chef.NetworkManager.ServerTime.Time, Fighter.StunSeconds, "chef.stunned");
        }
        else
        {
            _lights.ShowChefLight(chef.IsControlled);
            Lit = false;
            foreach (var coat in Mice)
            {
                bool hit = chef.IsControlled && chef.FlashlightOnVar.Value && InBeam(chef, coat.Rat);
                coat.Show(hit);
                Lit |= hit;
            }
        }
    }

    // 沿用侦察的两个原生可见点。光从手电而非准星射出，眼和灯都不能隔着柜板看见鼠。
    private static bool InBeam(ChefController chef, RatController rat)
    {
        var lamp = chef.FlashlightLight;
        if (!lamp.isActiveAndEnabled || !RatStatus.CanLocate(rat) || !rat.HideInObjectHelper.IsVisible)
            return false;
        var source = lamp.transform;
        var eye = GameCamera.instance.Cam.transform.position;
        int mask = ScoutAlert.Scenery | chef.Bot.VisibilityMask | rat.VisibilityCheckMask;
        float limit = Mathf.Cos(lamp.spotAngle * Mathf.Deg2Rad * .5f);
        int seen = 0;
        foreach (var point in rat.VisibilityCheckPoints)
        {
            var ray = point.position - source.position;
            if (ray.sqrMagnitude > lamp.range * lamp.range || Vector3.Dot(source.forward, ray.normalized) < limit ||
                Physics.Linecast(source.position, point.position, mask, QueryTriggerInteraction.Ignore) ||
                Physics.Linecast(eye, point.position, mask, QueryTriggerInteraction.Ignore))
                continue;
            if (++seen == 2)
                return true;
        }
        return false;
    }

    private static void Finish(Phase result)
    {
        _phase = result;
        Lit = false;
        foreach (var coat in Mice)
            coat.Show(false);
        _lights.RestorePower();
    }

    internal static void End()
    {
        foreach (var coat in Mice)
            coat.Show(false);
        Mice.Clear();
        if (_phase == Phase.Stunned)
            ChefStun.Reset();
        _phase = Phase.Ready;
        Lit = false;
        _lights?.End();
        _lights = null;
    }

    internal static (string Goal, string Hint, string Extra) Lesson()
    {
        var chef = Exercises.Chef;
        string side = Copy[chef.IsControlled ? "rat" : "chef"];
        if (_phase == Phase.Ready)
        {
            if (!chef.IsControlled)
                return (side, Copy["before"], "");
            return (chef.IsHoldingItem ? Copy["hands"] : Copy.Prompt("start", PracticeHud.SprintKey),
                Copy["beam"], side);
        }
        if (!Dark)
            return (Copy[_phase == Phase.Stunned ? "stun" : _phase == Phase.Caught ? "caught" : "done"],
                Copy["again"], side);
        string clock = Copy.Format("time", Mathf.CeilToInt(_until - Time.time));
        if (chef.IsControlled)
        {
            string aim = !chef.FlashlightOnVar.Value ? Copy.Prompt("torch", HudArt.Binding("ToggleFlashlight")) :
                Lit ? Copy.Prompt("lit", PracticeHud.UseKey) : Copy["beam"];
            return (aim, clock, side);
        }
        var control = _lights.ForMouse(Mouse);
        if (!control || control.LightOnVar.Value)
            return (Copy[control ? "on" : "find"], clock, side);
        bool here = _lights.SwitchAt(chef.CharacterController.transform.position) == control;
        return (Copy.Prompt("switch", PracticeHud.UseKey), Copy[here ? "here" : "wait"], side);
    }

    // 与 FlourDust 一样只借用原版毛色。离开光束立刻还回每个部件原来的属性。
    private sealed class Coat
    {
        private static readonly int Fur = Shader.PropertyToID("_FurColor"), Skin = Shader.PropertyToID("_SkinColor");
        private readonly List<(Renderer Part, MaterialPropertyBlock Original)> _parts = new();
        private readonly MaterialPropertyBlock _paint = new();
        private bool _on;
        internal readonly RatController Rat;

        internal Coat(RatController rat)
        {
            Rat = rat;
            foreach (var part in rat.RatAnimation.RatRenderers)
            {
                if (!part)
                    continue;
                var saved = new MaterialPropertyBlock();
                part.GetPropertyBlock(saved);
                _parts.Add((part, saved.isEmpty ? null : saved));
            }
        }

        internal void Show(bool on)
        {
            if (on == _on)
                return;
            _on = on;
            foreach (var (part, original) in _parts)
            {
                if (!part)
                    continue;
                if (on)
                {
                    part.GetPropertyBlock(_paint);
                    _paint.SetColor(Fur, Color.white);
                    _paint.SetColor(Skin, Color.white);
                }
                part.SetPropertyBlock(on ? _paint : original);
            }
        }
    }
}
#endif
