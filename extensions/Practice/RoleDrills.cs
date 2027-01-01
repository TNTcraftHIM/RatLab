using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class Exercises
{
    internal const ulong VesselSeat = 1200;
    internal static RatController Vessel { get; private set; }
    private static readonly System.Collections.Generic.List<RatController> OldBodies = new();

    internal static Job CurrentJob => Jobs.State(Rat).Job;

    internal static bool CanPracticeDeath => Room.Current == Course.Spirit && Room.Ready && !Projection.Active &&
        _game.InTestModeVar.Value && Rat && Rat.IsSpawned && Rat.IsControlled && !Rat.IsStunnedOrDead() &&
        !Rat.HeldObject && !Rat.GetCurrentInteractable() && RatStatus.Free(Rat);

    internal static GhostController AfterlifeGhost => Room.Current is Course.Spirit or Course.Wildcard && !Projection.Active &&
        _game.GetControlledPlayerController() is GhostController ghost && Projection.CanReturnAfterDeath(ghost)
            ? ghost : null;

    internal static void ResetPracticeDeath()
    {
        if (!Rat || !Rat.IsSpawned || Rat.RatStateVar.Value != RatController.RatState.Dead)
            return;
        // 原版新命会创建新鼠。练习重开复用原身体，须让它下次死亡时重新等待三秒并交出控制。
        AccessTools.FieldRefAccess<RatController, float>(Rat, "deadTime") = 0f;
        AccessTools.FieldRefAccess<RatController, bool>(Rat, "createdGhost") = false;
    }

    // 原版为新幽灵和复活鼠重新取名。陪练与本人共享连接，不能只按 Owner 判断。
    internal static void InheritRatName(PlayerController body)
    {
        if (Mice != null && Rat && Rat.IsSpawned && Rat.RatStateVar.Value == RatController.RatState.Dead &&
            body && body.IsSpawned && body.IsControlled && body.OwnerClientId == Rat.OwnerClientId &&
            (body is GhostController || body is RatController live && System.Array.IndexOf(Mice, live) < 0))
            body.UserNameVar.Value = Rat.UserNameVar.Value;
    }

    internal static void FollowControlledRat()
    {
        if (_game.GetControlledPlayerController() is not RatController current || !current ||
            !current.IsSpawned || System.Array.IndexOf(Mice, current) >= 0)
            return;
        InheritRatName(current);
        if (Rat && Rat.IsSpawned)
            OldBodies.Add(Rat);
        Mice[0] = current;
        GameCamera.instance.HardsetPosition();
    }

    private static void ClearPracticeBodies()
    {
        if (Vessel && Vessel.IsSpawned)
            Vessel.NetworkObject.Despawn();
        Vessel = null;
        foreach (var old in OldBodies)
            if (old && old.IsSpawned && !old.IsControlled)
                old.NetworkObject.Despawn();
        OldBodies.Clear();
    }

    internal static void PrepareVessel()
    {
        var ghost = Projection.Active ? Projection.Spirit : AfterlifeGhost;
        if (!ghost || !ghost.IsControlled)
            return;
        // 让队友遗体与原身体分开，方便核对当前借尸目标。
        var side = Vector3.Cross(Vector3.up, _forward);
        var spot = Floor(_center - _forward * 1.5f - side * .55f);
        if (Vector3.Distance(spot, Rat.CharacterController.transform.position) < 1.5f)
            spot = Floor(_center + _forward * 1.05f - side * .55f);
        if (!Vessel || !Vessel.IsSpawned)
        {
            var body = Object.Instantiate(PrefabManager.instance.RatObject);
            body.transform.position = spot;
            Vessel = body.GetComponent<RatController>();
            Vessel.ControllingClientIdVar.Value = VesselSeat;
            body.Spawn(destroyWithScene: true);
            Vessel.UserNameVar.Value = Room.Lessons["actor.ally"];
            Vessel.KillMeServerRpc();
        }
        FaceRat(Vessel, spot, spot + _forward);
        var eye = spot + Vector3.up * .23f - _forward * .35f;
        ghost.TeleportTo(eye, Quaternion.LookRotation(spot + Vector3.up * .08f - eye));
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
        Room.Toast(Room.Lessons.Prompt("spirit.vessel", HudArt.Binding("Taunt")));
    }

    // 原生鼠模型有缩放。按世界碰撞体中心和半径贴墙，保留上爬、蹬开和下落的空间。
    internal static Vector3 ToWall()
    {
        if (Rat.IsHeldByChef || Rat.HeldObject || Rat.IsStunnedOrDead())
            return Vector3.zero;
        var layers = LayerMask.GetMask("Default", "DontPush", "Cage");
        var controller = Rat.CharacterController;
        var bounds = controller.bounds;
        float radius = bounds.extents.x;
        float reach = radius + .04f;
        var centerOffset = bounds.center - controller.transform.position;
        // 餐厅西侧书柜有可贴地起步的平面。办公室的墙脚有凸起，不能只探测半空。
        foreach (var origin in new[] { new Vector3(-3f, 1.55f, 5f), new Vector3(-8.3f, 1.55f, -2.7f) })
            foreach (var direction in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
            {
                if (!Physics.Raycast(origin, direction, out var hit, 8f, layers, QueryTriggerInteraction.Ignore) ||
                    Mathf.Abs(hit.normal.y) > .02f || Vector3.Dot(hit.normal, -direction) < .98f)
                    continue;
                var center = hit.point + hit.normal * (radius + .015f);
                if (!Physics.Raycast(center, Vector3.down, out var floor, 2f, layers, QueryTriggerInteraction.Ignore) ||
                    floor.normal.y < .98f || floor.point.y > .15f)
                    continue;
                center.y = floor.point.y + bounds.extents.y + .012f;
                if (Physics.CheckCapsule(center + Vector3.up * 1.35f, center,
                        radius, layers, QueryTriggerInteraction.Ignore) ||
                    !Physics.Raycast(center, direction, out var lower, reach,
                        layers, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, lower.normal) < .99f ||
                    !Physics.Raycast(center + Vector3.up * 1.1f, direction, out var upper, reach,
                        layers, QueryTriggerInteraction.Ignore) || Vector3.Dot(hit.normal, upper.normal) < .99f)
                    continue;
                var position = center - centerOffset;
                FaceRat(Rat, position, position - hit.normal + Vector3.up * .35f);
                Physics.SyncTransforms();
                return hit.normal;
            }
        Room.Toast(Room.Lessons["glide.no-space"]);
        return Vector3.zero;
    }

    private static RatController _puppetTarget;
    private static int _originalSkin, _originalHat;

    // H 菜单暂停时不再刷新客户端帧，直接读取本机房主的当前冷却。
    internal static bool CanStunAlly => Room.Current == Course.PuppetAlly && _puppetTarget &&
        _puppetTarget.IsSpawned && _puppetTarget.ControllingClientIdVar.Value == VesselSeat &&
        !_puppetTarget.IsStunnedOrDead() && !_puppetTarget.IsHeldByChef && !_puppetTarget.EnteredObject &&
        !Puppet.Active && !Puppet.IsPropActor(Rat) && Rat.IsControlled && !Rat.IsStunnedOrDead() && !Rat.IsHeldByChef &&
        !Rat.HeldObject && !Rat.EnteredObject && !Rat.IsInCage() && Puppet.CanPay(Rat.HungerAmountVar.Value) &&
        Jobs.State(Rat) is { Job: Job.Puppeteer, Wait: <= 0 };

    internal static void StunAlly()
    {
        // 只给本课的无人陪练一次原生眩晕。倒计时、苏醒和能否被救仍由原版处理。
        if (CanStunAlly)
            _puppetTarget.StunClientRpc(8f);
    }

    private static void ResetPuppetTarget()
    {
        PuppetPracticeView.Reset();
        if (!_puppetTarget || !_puppetTarget.IsSpawned)
            return;
        _puppetTarget.RatAnimation.SetSkin(_originalSkin);
        _puppetTarget.HatIndexVar.Value = _originalHat;
        _puppetTarget = null;
    }

    private static void PreparePuppetTarget(bool corpse)
    {
        if (Room.PropLesson)
        {
            PreparePracticeProp();
            return;
        }
        var helper = Mice[1];
        if (!_puppetTarget)
        {
            // 陪练和本机共用网络所有者，默认外观相同。只改陪练，换课时恢复。
            _puppetTarget = helper;
            var model = helper.RatAnimation;
            _originalSkin = model.RatMaterials.IndexOf(model.GetRatMaterial());
            _originalHat = helper.HatIndexVar.Value;
            var own = Rat.RatAnimation.GetRatMaterial();
            int other = model.RatMaterials.FindIndex(material => material && material != own);
            if (other >= 0)
                model.SetSkin(other);
            var hat = _game.RatHats.FirstOrDefault(h => h && !h.NeedsUnlock);
            helper.HatIndexVar.Value = Rat.HatIndexVar.Value < 0 && hat ? hat.Id : -1;
        }
        helper.ControllingClientIdVar.Value = VesselSeat;
        var side = Vector3.Cross(Vector3.up, _forward);
        var start = Floor(_center + _forward);
        var next = Floor(start - _forward * TarotSpacing);
        FaceRat(Rat, start, next + Vector3.up * .09f);
        FaceRat(helper, next, start + Vector3.up * .09f);
        FaceChef(Floor(_center - _forward * .55f), start);
        for (int i = 2; i < Mice.Length; i++)
            FaceRat(Mice[i], Floor(_center - _forward * 1.35f + side * (i == 2 ? -.65f : .65f)), start);
        if (corpse)
            helper.KillMeServerRpc();
        Physics.SyncTransforms();
        // 和塔罗代抽一样，只摆好位置和鼠眼方向。按键时仍由职业检查准星下的鼠身。
        Rat.FirstPersonCameraPosition.LookAt(helper.CharacterController.bounds.center);
        GameCamera.instance.HardsetPosition();
    }

    internal static bool UsingPuppetItem => Rat.EnteredObject || Puppet.IsPropActor(Rat);

    private static void TryPuppetGrab()
    {
        if (Chef.HeldObject)
        {
            Chef.HeldObject.Drop(Chef);
            return;
        }
        if (Chef.HeldRat)
        {
            var held = Chef.HeldRat;
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(Chef));
            return;
        }
        // 始终瞄准玩家。由正式抓取逻辑决定谁进手，不在练习房直接替换目标。
        var position = Rat.CharacterController.transform.position;
        var ahead = Vector3.ProjectOnPlane(Rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        FaceChef(Floor(position + ahead * .95f), position);
        // 哪一课都先揭实际占用的碗。揭碗失败也不能穿过碗去抓鼠或替身。
        var cover = Rat.EnteredObject;
        if (cover)
        {
            var bowl = cover.GetComponent<PickUpInteractable>();
            if (cover.EnteredBy == Rat && bowl && bowl.CanBeInteractedBy(Chef))
                bowl.CompleteInstantInteraction(Chef);
            return;
        }
        Hold(Rat);
    }

    internal static void WildcardAssist()
    {
        if (Chef.HeldRat || Chef.HeldObject)
        {
            TryPuppetGrab();
            return;
        }
        switch (CurrentJob)
        {
            case Job.Glider:
                Assist(Course.Flight);
                break;
            case Job.Puppeteer:
                if (Puppet.Active || UsingPuppetItem)
                    TryPuppetGrab();
                else
                    PreparePuppetTarget(false);
                break;
            case Job.Scout:
                Wall();
                break;
            case Job.Fighter:
                Hold(Rat);
                break;
            case Job.Magician:
            case Job.Shaman:
                Hold(Mice[1]);
                break;
            case Job.Trickster:
            case Job.Medium:
                FaceRat(Rat, Floor(_center + _forward * 1.03f), _center);
                break;
        }
    }
}
