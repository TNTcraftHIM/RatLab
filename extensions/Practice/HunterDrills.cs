using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static RatController Mole { get; private set; }
    internal static bool MoleDown => Mole && Mole.IsSpawned && Mole.RatStateVar.Value == RatController.RatState.Dead;

    private static void PrepareHunter()
    {
        foreach (var rat in Mice)
            rat.ControllingClientIdVar.Value = VesselSeat;
        if (Session.Style == ChefStyle.Hunter)
        {
            Moving = true;
            PlaceHuntHelpers(0);
            PlaceHunterTargets();
            return;
        }
        PlaceHunterTargets();
#if !RATLAB_TEST_ROOM
        // 练习课从策反开始。测试房让厨师自己找鼠，用原版抓取选定目标。
        Hold(Rat);
#endif
    }

    // 只移动三只陪练，不重开技能或冷却。笼内数量由正式逻辑按实际位置判断。
    internal static void NextHuntTier()
    {
        if (Chef.HeldRat)
        {
            Room.Toast(Room.Lessons["hunt.free-hands"]);
            return;
        }
        PlaceHuntHelpers((Trapped + 1) % Mice.Length);
    }

    private static void PlaceHuntHelpers(int count)
    {
        for (int i = 1; i < Mice.Length; i++)
        {
            var point = i <= count
                ? Cage.RatTargetTransform.position + Cage.transform.forward * (.2f * (i - 2))
                : Floor(_center + Vector3.forward * 1.05f + Vector3.right * (.7f * (i - 2)));
            FaceRat(Mice[i], point, i <= count ? DoorPoint() : _center);
        }
        Physics.SyncTransforms();
    }

    // 沿原敲锅课的空地布置。追猎者面向跑道，内鬼前方两只、身后一只。
    internal static void PlaceHunterTargets()
    {
        if (Session.Style == ChefStyle.Hunter)
        {
            if (Chef.HeldRat)
            {
                Room.Toast(Room.Lessons["hunt.retry"]);
                return;
            }
            _runDirection = 1;
            _runOrigin = Floor(_center + Vector3.right * .1f + Vector3.back * .66f);
            FaceRat(Rat, _runOrigin, _runOrigin + Vector3.right);
            FaceChef(Floor(_runOrigin + Vector3.left * 1.45f), _runOrigin + Vector3.up * .1f);
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            return;
        }
        var cook = Floor(_center + Vector3.left * 1.35f);
        var goal = Floor(_center + Vector3.right * 1.4f + Vector3.back * .66f);
        var direction = Vector3.ProjectOnPlane(goal - cook, Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up, direction);
        var aim = goal + Vector3.up * .075f;
        FaceChef(cook, aim);
        var recruit = Mole ? Mole : Rat;
        // 在旧内鬼身前留出接手位置，重摆只移动活鼠。
        float distance = .95f;
        foreach (var mouse in Mice)
            if (mouse && mouse.RatStateVar.Value == RatController.RatState.Dead)
                distance += .25f;
        var start = Floor(cook + direction * distance);
        if (!recruit.IsHeldByChef && !MoleDown)
            FaceRat(recruit, start, aim);
        int index = 0;
        foreach (var target in Mice)
        {
            if (target == recruit || target.IsHeldByChef || target.RatStateVar.Value == RatController.RatState.Dead)
                continue;
            var spot = index < 2 ? goal + side * (index == 0 ? -.55f : .55f) :
                start - direction * .68f + side * .78f;
            FaceRat(target, Floor(spot), start + Vector3.up * .1f);
            index++;
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void EnterMole(RatController rat)
    {
        bool replacing = Mole && !MoleDown;
        Mole = rat;
        // 刚放下的鼠仍在第三人称。先切回第一人称，避免原版下一帧用旧镜头的水平角覆盖陪练方向。
        rat.InFirstPersonVar.Value = true;
        ControlMole(true);
        // 活人换岗时让前内鬼和它叼的东西留在原地。需要摆回队形时再按 T。
        if (!replacing)
            PlaceHunterTargets();
        float wait = Jobs.State(rat).Wait;
        Room.Toast(wait > 0 ? Room.Lessons.Format("mole.wait", Mathf.CeilToInt(wait)) :
            Room.Lessons.Prompt("mole.ping", HudArt.Binding("Taunt")));
    }

    internal static void ControlMole(bool watchMole)
    {
        if (!Room.MoleLesson || !Mole || !Mole.IsSpawned || !Shepherd.IsMole(Plugin.Seat(Mole)))
            return;
        if (watchMole && MoleDown)
        {
            Room.Toast(Room.Lessons["mole.dead"]);
            return;
        }
        ulong local = _game.NetworkManagerReal.LocalClientId;
        if (watchMole)
        {
            Chef.ControllingClientIdVar.Value = RatStatus.Parked;
            Mole.ControllingClientIdVar.Value = local;
            _aimUntil = 0;
            // 原生标记有淡出时间，切回内鬼时立刻移除厨师专属标记。
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            foreach (var pin in screen.AlertMessageParent.GetComponentsInChildren<AlertMessageElement>())
                if (pin.Id != null && pin.Id.StartsWith("ratlab-echo-", System.StringComparison.Ordinal))
                {
                    pin.gameObject.SetActive(false);
                    Object.Destroy(pin.gameObject);
                }
        }
        else
        {
            Mole.ControllingClientIdVar.Value = VesselSeat;
            Chef.ControllingClientIdVar.Value = local;
        }
        SnapView();
    }
}
