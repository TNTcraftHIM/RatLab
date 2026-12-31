using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Practice;

// 只在单人课订阅本机控制鼠的原版醉意。酒头、喝酒、进食和酒醒仍由原版处理。
[HarmonyPatch]
internal static class DrunkRun
{
    private static RatController _rat;
    private static BeerTapGoal _bar;
    private static BeerTapInteractable[] _taps;
    private static bool[] _open;
    private static PlayerController _opener;
    private static bool _empty;
    private static CustomButton _unstuck;
    private static int _sips;

    internal static bool Active => Room.Ready && Room.Current == Course.DrunkRun && _rat && _bar;
    internal static bool Completed { get; private set; }
    internal static bool Returning => _sips >= 5 && _rat && _rat.DrunkAmountVar.Value > 0f;
    private static bool NeedsSober => _sips == 0 && _rat && _rat.IsDrunk;
    internal static string Goal => PracticeHud.Copy[Completed ? "drunk.done" : Returning ? "drunk.home" :
        NeedsSober ? "drunk.fail" : "drunk.fill"];
    internal static string Hint
    {
        get
        {
            float amount = _rat ? Mathf.Clamp01(_rat.DrunkAmountVar.Value) : 0f;
            int percent = amount > 0f ? Mathf.Max(1, Mathf.FloorToInt(amount * 100f)) : 0;
            string level = PracticeHud.Copy.Format("drunk.level", percent);
            int credit = Mathf.Min(_sips, Mathf.FloorToInt(amount * 5f));
            return Completed || Returning ? level : $"{level}  ·  {credit}/5";
        }
    }

    internal static string Controls => Completed || Returning || NeedsSober
        ? null : PracticeHud.Copy.Prompt("drunk.controls", PracticeHud.UseKey);

    // 只属于练习课。酒意仍在时，原版移动输入整体反向；酒醒后同一补丁自然停止。
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetMove))]
    [HarmonyPriority(Priority.Last)]
    private static void ReverseMove(ref Vector2 __result)
    {
        if (Returning)
            __result = -__result;
    }

    internal static bool Begin()
    {
        var game = GameManager.instance;
        if (!Room.Ready || Room.Current != Course.DrunkRun || !game || !game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant)
            return false;
        var rat = Exercises.Mice[0];
        var bar = Object.FindAnyObjectByType<BeerTapGoal>();
        var button = GameCanvas.instance.GetScreen<PauseScreen>()?.UnstuckButton;
        if (!rat || !rat.IsControlled || !rat.IsServer || !bar || !bar.IsSpawned || !bar.isActiveAndEnabled ||
            !bar.IsServer || !button)
            return false;
        var taps = bar.GetComponentsInChildren<BeerTapInteractable>().OrderBy(t => t.transform.position.z).ToArray();
        if (taps.Length != 3 || taps.Any(t => !t.isActiveAndEnabled || !t.IsSpawned ||
            !t.GetComponentInChildren<AlcoholInteractable>()))
            return false;

        // 站在中间酒头的接酒盘上。只找托盘，排除旋转中的把手。
        var stream = taps[1].GetComponentInChildren<AlcoholInteractable>();
        var point = stream.transform.position + Vector3.left * .19f;
        var floor = Physics.RaycastAll(point + Vector3.up * .5f, Vector3.down, .85f,
            LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore)
            .FirstOrDefault(hit => hit.collider.name == "beer_holes" && hit.normal.y > .85f);
        if (!floor.collider)
            return false;
        rat.TeleportTo(floor.point + Vector3.up * .125f, Quaternion.LookRotation(Vector3.right));
        Physics.SyncTransforms();
        var eye = rat.FirstPersonCameraPosition;
        eye.rotation = Quaternion.LookRotation(stream.transform.position + Vector3.up * .184f - eye.position);
        Exercises.SnapView();

        // 暂停原版放空啤酒计量，否则多次尝试会耗尽酒流。离课时还原原来的酒头状态。
        _bar = bar;
        _taps = taps;
        _open = taps.Select(t => t.IsOpenVar.Value).ToArray();
        _opener = bar.CompletedBy;
        _empty = bar.IsCompletedVar.Value;
        bar.enabled = false;
        bar.IsCompletedVar.Value = false;
        foreach (var tap in taps)
            tap.IsOpenVar.Value = false;
        _rat = rat;
        _unstuck = button;
        rat.DrunkAmountVar.OnValueChanged += Drink;
        button.Clicked += Fail;
        return true;
    }

    private static void Drink(float before, float after)
    {
        if (!Active || Completed)
            return;
        if (after <= 0f)
        {
            Fail();
            return;
        }
        // 只从清醒开始新的一趟。事件触发时醉意已写入，须看喝之前的值，避免半醉复喝后进度卡在 3/5。
        if (after <= before || before >= 1f || Returning || (_sips == 0 && before > 0f))
            return;

        // 本机原版的瞬时交互在酒流仍是当前可用目标时同步加醉。酒洼和停流都不能凑口数。
        foreach (var action in _rat.PossibleInteractables)
        {
            if (action is not AlcoholInteractable stream || !stream || !stream.isActiveAndEnabled)
                continue;
            var tap = stream.GetComponentInParent<BeerTapInteractable>();
            if (!tap || !tap.IsOpenVar.Value || System.Array.IndexOf(_taps, tap) < 0)
                continue;
            // 如果前几口已经开始消退，还得再补到满格。
            _sips = Mathf.Min(_sips + 1, after >= 1f ? 5 : 4);
            return;
        }
        Fail();
    }

    private static void Fail()
    {
        if (!Completed)
            _sips = 0;
    }

    internal static void BeforeMove(RatController rat)
    {
        // 原版下一步会把掉出场景的鼠移回出生点。
        if (rat == _rat && _sips > 0 && rat.CharacterController.transform.position.y < -7f)
            Fail();
    }

    internal static void Tick()
    {
        if (!Active || Completed || _sips == 0)
            return;
        if (!_rat.IsControlled || !_rat.IsSpawned || _rat.IsHeldByChef ||
            _rat.RatStateVar.Value == RatController.RatState.Dead || !_rat.IsDrunk)
        {
            Fail();
            return;
        }
        var location = _rat.GetRatLocation();
        if (location == RatLocation.InCage)
            Fail();
        else if (Returning && location == RatLocation.InNest && !_rat.IsStunnedOrDead())
            Completed = true;
    }

    internal static void End()
    {
        if (_unstuck)
            _unstuck.Clicked -= Fail;
        if (_rat)
            _rat.DrunkAmountVar.OnValueChanged -= Drink;
        if (_bar && _bar.IsSpawned && _bar.IsServer)
        {
            for (int i = 0; i < _taps.Length; i++)
                if (_taps[i] && _taps[i].IsSpawned)
                    _taps[i].IsOpenVar.Value = _open[i];
            _bar.CompletedBy = _opener;
            _bar.IsCompletedVar.Value = _empty;
            _bar.enabled = true;
        }
        _unstuck = null;
        _rat = null;
        _bar = null;
        _taps = null;
        _open = null;
        _opener = null;
        _sips = 0;
        Completed = false;
    }
}
