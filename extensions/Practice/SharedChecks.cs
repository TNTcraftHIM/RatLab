using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

// 批处理没有 WaitForEndOfFrame。等原版动画、尾巴 IK 和镜像都更新后再取同一帧。
[DefaultExecutionOrder(500)]
internal sealed class MirrorPoseProbe : MonoBehaviour
{
    internal System.Action Sample;

    private void LateUpdate()
    {
        var read = Sample;
        Sample = null;
        read?.Invoke();
    }
}

internal static partial class Exercises
{
    internal static void AimAtPrint(Vector3 point) => AimChef(point);
}

// 练习房和测试房共用的观察、输入和场地操作。两套验收各自决定何时调用。
internal static partial class RoomChecks
{
    private static int _failed;

    private static void Check(string what, bool ok)
    {
        if (!ok)
            _failed++;
        Room.Trace("CHECK " + (ok ? "PASS " : "FAIL ") + what);
    }

    private static WaitForSeconds Delay(float seconds = .45f) => new(seconds);

    // 只向隔离进程的 Input System 排队。保留按键沿、原版动作绑定、Update 和 LateUpdate 的相对次序。
    private static IEnumerator HubKey(Key key, float hold = 0f)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        yield return null;
        if (!Keyboard.current[key].wasPressedThisFrame)
            Check($"keyboard received {key}", false);
        if (hold > 0)
            yield return Delay(hold);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
        yield return null;
        yield return null;
    }

    // 正式分身连同真身共六只。只找前五路会漏过多生的一只。
    private static Transform[] DecoyRoutes(FieldEffects group)
    {
        const int copies = 5;
        if (!group || group.transform.childCount != copies)
            return new Transform[copies];
        return Enumerable.Range(0, copies).Select(i => group.transform.Find("RatLab Rat " + i)).ToArray();
    }

    internal static readonly Vector3 RingChef = new(-1.23f, 0, -11.4f), RingRat = new(-2, 0, -8.5f);

    private static Collider DuelHitbox(RatController target) => target.GetComponentsInChildren<Collider>()
        .FirstOrDefault(c => c.enabled && c.CompareTag("GunHitbox"));

    private static T MarkPart<T>(string field) where T : class =>
        AccessTools.Field(typeof(DuelMark), field).GetValue(AccessTools.Field(typeof(DuelMark), "_mark").GetValue(null)) as T;
    private static bool MarkLit() => AccessTools.Field(typeof(DuelMark), "_mark").GetValue(null) as DuelMark &&
        MarkPart<LineRenderer>("_line").enabled;
    // 现在圈套着谁，没套就是空的。
    private static RatController Ringed() => MarkPart<MeshRenderer>("_ring").enabled ? MarkPart<RatController>("_rat") : null;

    internal static void RingPlace(RatController rat, Vector3 floor, Vector3 look)
    {
        rat.TeleportTo(floor + Vector3.up * .11f, Quaternion.LookRotation(LayoutDrills.Flat(look - floor)));
        rat.Velocity = Vector3.zero;
    }

    private static IEnumerator RingStand(Vector3 floor, Vector3 look)
    {
        var chef = Exercises.Chef;
        var body = chef.CharacterController;
        var feet = floor + Vector3.up * (body.height * .5f - body.center.y);
        for (int i = 0; i < 3; i++)
        {
            var eye = i == 0 ? floor + Vector3.up * 2.04f : chef.CameraPositionTransform.position;
            var delta = look - eye;
            var flat = LayoutDrills.Flat(delta);
            Exercises.PlaceChef(feet, flat, Mathf.Atan2(-delta.y, flat.magnitude) * Mathf.Rad2Deg);
            yield return Delay(.25f);
        }
    }

    // 原版练习模式必定生成两张纸，但只在本局抽到开箱任务时填字。
    // 仅在单机练习补齐另一种情况，使用本局已有的密码和原版显示接口。
    internal static void PrepareSafeNotes()
    {
        var game = GameManager.instance;
        if (!Round.Active || !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.ChosenGoalsContains(GameGoal.OpenSafe))
            return;
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var papers = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
        if (!safe || !safe.IsSpawned || safe.WantedCodeVar.Value.Length != 4 ||
            papers.Length != 2 || papers.Any(p => !p.IsSpawned || p.Texts.Count != 4))
            return;
        string code = safe.WantedCodeVar.Value.ToString();
        for (int i = 0; i < papers.Length; i++)
            papers[i].SetTextClientRpc(code, game.GoalDifficultyVar.Value == GoalDifficulty.Easy
                ? new[] { 0, 1, 2, 3 } : new[] { 2 * i, 2 * i + 1 });
    }

    // 与投纸课相同，只对齐鼠。纸团从检测区上方松开，靠重力落下，交给本局任务判断是否消耗。
    private static IEnumerator CircuitDrop(RatController rat, PickUpInteractable item, ClogToiletInteractable bowl, bool full)
    {
        var facing = Quaternion.LookRotation(new Vector3(0, -.75f, -1));
        rat.TeleportTo(item.transform.position + new Vector3(0, .04f, .19f), facing);
        if (item.CanBeInteractedBy(rat))
            item.StartInteract(rat);
        yield return Delay(.22f);
        Check($"circuit picks up paper for {bowl.GameGoal}", item && item.HeldBy == rat && item.LastHeldBy == rat);
        if (_failed != 0)
            yield break;
        var area = bowl.ClogCheckCollider.bounds;
        var target = new Vector3(area.center.x, area.max.y + .32f, area.center.z);
        var pos = target + new Vector3(0, .04f, .18f);
        rat.TeleportTo(pos, facing);
        Physics.SyncTransforms();
        rat.TeleportTo(pos + target - item.transform.position, facing);
        Physics.SyncTransforms();
        item.Drop(rat);
        if (full)
        {
            // 满侧没有消耗可作落点证据，逐物理步检查这一团确实碰到检测区。
            var hits = new Collider[32];
            bool touched = false;
            for (int i = 0; i < 60 && !touched && item && item.IsSpawned; i++)
            {
                yield return new WaitForFixedUpdate();
                int count = PhysicsExtensions.OverlapBoxNonAlloc(bowl.ClogCheckCollider, hits, bowl.ClogCheckMask);
                for (int j = 0; j < count; j++)
                    touched |= hits[j] && hits[j].GetComponent<PickUpInteractable>() == item;
            }
            Check("the rejected paper reaches the full bowl", touched);
        }
        yield return Delay(.75f);
        Check($"circuit {bowl.GameGoal} paper consumed={!full}", !rat.HeldObject &&
            (full ? item && item.IsSpawned && !item.HeldBy : !item || !item.IsSpawned));
    }
}
