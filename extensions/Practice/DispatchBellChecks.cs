using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckDispatchBell()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        if (!NativeReorder.WithDispatch || Restaurant.Layout != 0 || !game.InTestModeVar.Value ||
            !Round.Active || !rat.CanControlCharacter() || !bell || !bell.IsSpawned || !bell.BellTop || !bell.AlertTransform)
        {
            Check("dispatch bell requires the original restaurant bell and a controlled rat", false);
            yield break;
        }
        var goals = LayoutGoals();
        var home = new Pose(bell.transform.position, bell.transform.rotation);
        var top = bell.BellTop;
        var alert = bell.AlertTransform;
        var originalAlert = alert.position;
        ulong id = bell.NetworkObjectId;
        int count = bell.RingTimesVar.Value;
        float last = bell.LastRingTimeVar.Value;
        var owner = bell.CompletedBy;
        bool SameBell() => bell && bell.IsSpawned && bell.NetworkObjectId == id && bell.BellTop == top &&
            bell.AlertTransform == alert && top.IsChildOf(bell.transform) && alert.IsChildOf(bell.transform);
        try
        {
            // 临时揭晓服务铃，关闭练习的全任务放行。仍由隔离房暂停胜负结算。
            TestingLayouts = true;
            game.InTestModeVar.Value = false;
            LayoutGoals(goals.Where(g => g != (int)GameGoal.RingBell).Prepend((int)GameGoal.RingBell).Take(goals.Length));
            int plan = Seating.Compose(0, 5);
            Restaurant.Apply(plan);
            yield return Delay(.25f);
            var point = NativeDispatch.BellPoint;
            bool ready = Round.Active && game.GoalIsActive(GameGoal.RingBell) && Restaurant.Layout == plan &&
                Seating.Site(plan, 1) == 9 && SameBell() && Near(bell.transform.position, point) &&
                Near(top.position, point) && Near(alert.position - point, originalAlert - home.position) &&
                bell.RingTimesVar.Value == count && bell.CompletedBy == owner;
            Check($"dispatch bell {id} and alert on the shelf at {point:F3}", ready);
            if (!ready)
                yield break;

            int failures = _failed;
            yield return ApproachNativeBell("dispatch bell", bell, false, new Vector3(-9.95f, 0, -11.60f),
                Vector3.right, Vector3.back);
            if (_failed != failures)
                yield break;
            Snapshot("reorder-11-dispatch-bell", width: 960, height: 540);
            yield return ReorderPress(rat, bell, "dispatch-bell", settle: 0);
            float at = bell.LastRingTimeVar.Value;
            float Elapsed() => bell.NetworkManager.LocalTime.TimeAsFloat - at;
            bool CreditedOnce() => SameBell() && at > last && bell.LastRingTimeVar.Value == at &&
                bell.RingTimesVar.Value == count + 1 && bell.CompletedBy == rat;
            bool cooling = CreditedOnce() && Elapsed() is >= 0 and <= .5f && !bell.CanBeInteractedBy(rat);
            Check("dispatch bell credits the first press and starts cooldown", cooling);
            if (!cooling)
                yield break;

            // 原生冷却由鼠的可交互清单执行。再次发送按键，避免直调交互绕过这层判断。
            yield return ReorderTap(bell.InteractionKey);
            float retry = Elapsed();
            bool blocked = retry <= .5f && !rat.PossibleInteractables.Contains(bell);
            float deadline = Time.realtimeSinceStartup + 2;
            while (Elapsed() <= .5f && Time.realtimeSinceStartup < deadline)
            {
                blocked &= !bell.CanBeInteractedBy(rat);
                yield return null;
            }
            Check($"dispatch bell rejects a second press at {retry:F3}s", blocked && CreditedOnce());
            yield return null;
            Check("dispatch bell becomes selectable again after half a second", Elapsed() > .5f &&
                CreditedOnce() && LayoutDrills.Selected(rat, bell));
        }
        finally
        {
            game.InTestModeVar.Value = true;
            TestingLayouts = false;
            LayoutGoals(goals);
            Restaurant.Apply(0);
            Check("dispatch restores the original bell and alert", Restaurant.Layout == 0 && SameBell() &&
                Near(bell.transform.position, home.position) && Quaternion.Angle(bell.transform.rotation, home.rotation) < .1f &&
                Near(alert.position, originalAlert));
            // 换场只还原位姿。将本次试按留下的计数、冷却和署名归还给后续的原图检查。
            if (bell && bell.IsSpawned && bell.NetworkObjectId == id)
            {
                bell.RingTimesVar.Value = count;
                bell.LastRingTimeVar.Value = last;
                bell.CompletedBy = owner;
            }
        }
    }
}
