#if RATLAB_TRIALS
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 只在专用启动的开锁课试撞门。门、笼中陪练、开锁判定和救醒都沿用原有动作。
[HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
internal static class RamTrial
{
    private static readonly TextTable Copy = new(typeof(RamTrial), "ram-trial");
    // 借用原版误按报警器的 5 秒眩晕（guide/data/goals.json）。撞锁时长待试玩。
    private const float StunSeconds = 5f;
    private static CageDoorInteractable _door;
    private static bool _struck, _alerted;
    private static RatController Ram => Exercises.Mice[0];
    private static RatController Helper => Exercises.Mice[1];
    internal static string Title => Copy["title"];

    [HarmonyPrepare]
    private static bool Prepare() => ContentTrial.Entry == Course.Rescue;

    // 判定失误可能先响。只记本次开锁已经发出的笼位警报，别处的警报照常。
    [HarmonyPrefix]
    private static void Alert(Vector3 worldPos)
    {
        if (ContentTrial.Ram && _door && _door.IsTimingVar.Value && _door.InteractingPlayer == Ram &&
            worldPos == GameManager.instance.RatCage.transform.position)
            _alerted = true;
    }

    private static void OpeningChanged(bool before, bool after)
    {
        if (after)
            _alerted = false;
    }

    internal static void Begin()
    {
        Exercises.ToCage();
        _door = Exercises.Door;
        _door.IsTimingVar.OnValueChanged += OpeningChanged;
    }

    internal static void End()
    {
        if (!ReferenceEquals(_door, null))
            _door.IsTimingVar.OnValueChanged -= OpeningChanged;
        if (_door && Round.Active)
            Exercises.EndRam();
        _door = null;
        _struck = _alerted = false;
    }

    // 四成沿用普通开锁的出题点。是否值得拿倒地换掉剩余读条，待试玩。
    private static bool AtCue => _door.IsTimingVar.Value && _door.InteractingPlayer == Ram &&
        _door.FillAmountVar.Value is >= TimingWindow.Trigger and < 1f;

    internal static bool TryUse(RatController actor)
    {
        if (!ContentTrial.Ram || !Room.Ready || !_door || _struck || !actor || actor != Ram || !actor.IsControlled ||
            !actor.CanControlCharacter() || actor.IsStunnedOrDead() || !RatStatus.Free(actor) ||
            !TimingCheck.Ready || !AtCue || actor.GetCurrentInteractable() != _door || !_door.CanBeInteractedBy(actor))
            return false;

        // 与教皇开门共用原门自动关闭和声音。开门失败时不眩晕、不报警。
        if (!TarotCage.Open(actor))
            return false;
        _struck = true;
        actor.LastInteractedInteractables.Remove(_door);
        actor.StunClientRpc(StunSeconds);
        if (!_alerted)
            GameManager.instance.ShowAlertClientRpc(GameManager.instance.RatCage.transform.position);
        return true;
    }

    internal static bool CanSwitch => ContentTrial.Ram && _struck && (Helper.IsControlled ||
        Ram.IsControlled && Ram.RatStateVar.Value == RatController.RatState.Stunned);

    internal static void Assist(Key key)
    {
        if (key == Key.T && CanSwitch)
            Exercises.SwitchRam();
    }

    internal static (string Goal, string Hint, string Extra) Lesson(string taunt)
    {
        if (_struck)
        {
            string change = Helper.IsControlled ? Copy["back"] : "";
            if (Ram.RatStateVar.Value != RatController.RatState.Stunned)
                return (Copy["awake"], Copy[TrapSnare.Remaining(Ram) > 0 ? "wounded" : "healed"], change);
            if (Helper.IsControlled)
                return (Copy["wake"], Room.Lessons.Prompt("trap.revive", Ram.UserNameVar.Value.ToString(),
                    PracticeHud.UseKey), change);
            return (Copy["down"], Copy["help"], "");
        }
        if (_door.IsOpenVar.Value || Exercises.CageCount == 0)
            return (Copy["free"], Room.Lessons["retry"], "");
        return AtCue ? (Copy.Prompt("strike", taunt), Copy["cost"], "") :
            (Copy.Prompt("hold", PracticeHud.UseKey),
                Copy.Prompt("threshold", Mathf.RoundToInt(TimingWindow.Trigger * 100), taunt), "");
    }
}

internal static partial class Exercises
{
    internal static void SwitchRam()
    {
        var helper = Mice[1];
        var from = Rat.IsControlled ? Rat : helper;
        var to = from == Rat ? helper : Rat;
        ReleaseTrialInputs(from);
        from.ControllingClientIdVar.Value = RatStatus.Parked;
        to.ControllingClientIdVar.Value = _game.NetworkManagerReal.LocalClientId;
        if (to == helper)
            helper.FirstPersonCameraPosition.LookAt(Rat.CharacterController.bounds.center);
        SnapView();
        Room.Refresh();
    }

    internal static void EndRam()
    {
        StopOpening();
        StopHelping();
    }
}
#endif
