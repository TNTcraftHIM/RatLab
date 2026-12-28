using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal static PracticeBall Ball;
    internal static RatController Mole { get; private set; }
    internal static bool MoleDown => Mole && Mole.IsSpawned && Mole.RatStateVar.Value == RatController.RatState.Dead;
    private static PickUpInteractable _practiceProjectile;

    // Reset 已经用原生接口让当前持有人放手。只回收这次练习新建的投掷物。
    private static void ClearHunterProps()
    {
        Mole = null;
        if (_practiceProjectile && _practiceProjectile.IsSpawned)
            _practiceProjectile.NetworkObject.Despawn();
        _practiceProjectile = null;
    }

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
        if (Room.MoleLesson || Ball is PracticeBall.Live or PracticeBall.Corpse)
        {
            if (!Room.MoleLesson && Ball == PracticeBall.Corpse)
                Rat.KillMeServerRpc();
            Hold(Rat);
            return;
        }

        var stock = PrefabManager.instance;
        var prefab = Ball switch
        {
            PracticeBall.Gun => stock.GunPrefab ? stock.GunPrefab.GetComponent<PickUpInteractable>() : null,
            PracticeBall.Cheese => stock.CheeseTrianglePrefab,
            _ => stock.PoisonBottlePrefab
        };
        if (!prefab)
        {
            Room.Toast("未找到投掷物，按 G 换一种");
            return;
        }
        _practiceProjectile = Object.Instantiate(prefab, Chef.GetItemPosition(), Quaternion.identity);
        _practiceProjectile.NetworkObject.Spawn(destroyWithScene: true);
        _practiceProjectile.StartInteract(Chef);
        if (_practiceProjectile.HeldBy != Chef)
            Room.Toast("没拿到投掷物，按 R 重练");
    }

    // 只移动三只陪练，不重开技能或冷却。笼内数量由正式逻辑按实际位置判断。
    internal static void NextHuntTier()
    {
        if (Chef.HeldRat)
        {
            Room.Toast("先放下老鼠，再调整笼内数量");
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

    // 沿原敲锅课的空地布置。追猎者沿跑道瞄准，投手正面一个目标，内鬼前方两只、身后一只。
    internal static void PlaceHunterTargets()
    {
        if (Session.Style == ChefStyle.Hunter)
        {
            if (Chef.HeldRat)
            {
                Room.Toast("放下老鼠后按 T 重新追踪");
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
        if (Room.MoleLesson)
        {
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
        }
        else
        {
            if (!Mice[1].IsHeldByChef)
                FaceRat(Mice[1], goal, cook + Vector3.up * .12f);
            if (Ball is PracticeBall.Poison or PracticeBall.Gun or PracticeBall.Cheese && !Rat.IsHeldByChef)
                FaceRat(Rat, Floor(cook - direction * .55f), goal);
            for (int i = 2; i < Mice.Length; i++)
                if (!Mice[i].IsHeldByChef)
                    FaceRat(Mice[i], Floor(cook + side * (i == 2 ? -.95f : .95f)), goal);
        }
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void EnterMole(RatController rat)
    {
        Mole = rat;
        ControlMole(true);
        PlaceHunterTargets();
        Room.Toast("已接手内鬼，面向老鼠按 F 报点");
    }

    internal static void ControlMole(bool watchMole)
    {
        if (!Room.MoleLesson || !Mole || !Mole.IsSpawned || !Shepherd.IsMole(Plugin.Seat(Mole)))
            return;
        if (watchMole && MoleDown)
        {
            Room.Toast("内鬼已死，请先策反另一只活鼠");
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
