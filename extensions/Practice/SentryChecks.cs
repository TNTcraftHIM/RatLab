using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckSentry()
    {
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var text = new RatLab.API.TextTable(typeof(NativeHud), "hud");
        Room.StartHunters(ChefStyle.Scarecrow);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        ulong owner = chef.OwnerClientId;
        float glimpse = Mathf.Min(.2f, (float)Sentry.Seconds * .4f);
        double Now() => chef.NetworkManager.ServerTime.Time;
        bool Watching() => Jobs.State(rat).Cue == Cue.Watched;
        string Feedback()
        {
            var label = screen.transform.Find("Skill feedback/Feedback")?.GetComponentInChildren<TMPro.TextMeshProUGUI>();
            return label && label.isActiveAndEnabled ? label.text : "";
        }

        // 使用听声课的固定跑道。其余陪练关进笼子，不能抢先触发本次警报。
        void ParkRunners()
        {
            if (Exercises.Moving)
                Exercises.Assist(Course.Listening);
            var cage = game.RatCage.RatTargetTransform;
            for (int i = 1; i < Exercises.Mice.Length; i++)
                Exercises.Mice[i].TeleportTo(cage.position + cage.forward * ((i - 2) * .085f), Quaternion.identity);
        }
        ParkRunners();
        yield return Delay(.55f);
        var home = chef.CharacterController.transform.position;
        var front = rat.CharacterController.transform.position;
        var side = new Vector3(home.x, front.y, home.z + .85f);
        var away = home + Vector3.right * 1.8f + Vector3.forward * .26f;
        var gaze = Quaternion.LookRotation(home + Vector3.up * .28f - front);
        int Pins() => screen.AlertMessageElements.Count(p => p && p.isActiveAndEnabled &&
            string.IsNullOrEmpty(p.Id) && Vector3.Distance(p.WorldPos, home) < .1f);
        Check("sentry starts on the empty listening lane", chef.IsControlled && RatStatus.CanLocate(rat) &&
            Room.TryChefSkill() && FieldEffects.ChefDouble && game.ChefControllers.Count == 1);
        if (!FieldEffects.ChefDouble)
            yield break;
        CheckScarecrowModel(chef);
        chef.TeleportTo(away, Quaternion.LookRotation(home - away));
        chef.CameraPositionTransform.localRotation = Quaternion.Euler(7, 0, 0);
        yield return Delay(glimpse);
        var flash = Jobs.State(rat);
        rat.TeleportTo(side, gaze);
        yield return Delay(.2f);
        Check("brief exposure leaves no warning or alarm", flash.Cue == Cue.Watched && !Watching() && Pins() == 0);

        // 在同一只鼠、同一落点与同一朝向之间加入真实碰撞体。只撤墙后才应再次开始计时。
        var wall = new GameObject("Practice sentry wall");
        try
        {
            wall.transform.SetPositionAndRotation(Vector3.Lerp(home, front, .5f) + Vector3.up * .45f,
                FieldEffects.ChefDouble.rotation);
            var box = wall.AddComponent<BoxCollider>();
            box.size = new Vector3(1.6f, 3f, .14f);
            rat.TeleportTo(front, gaze);
            Physics.SyncTransforms();
            var eye = home + Vector3.up * (chef.HeadTransform.position.y - chef.CharacterController.transform.position.y);
            bool blocked = Physics.Linecast(eye, rat.CharacterController.bounds.center, out var hit,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && hit.collider == box;
            bool warned = false;
            double end = Now() + Sentry.Seconds + .2;
            float limit = Time.unscaledTime + 4f;
            while (Now() < end && Time.unscaledTime < limit)
            {
                warned |= Watching();
                yield return null;
            }
            Check("solid wall blocks the full exposure including the previous deadline",
                blocked && !warned && Now() >= end && Now() > flash.CueUntil && Pins() == 0 && FieldEffects.ChefDouble);
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }

        double clear = Now();
        Exercises.SwitchSide();
        yield return Delay(glimpse);
        var warning = Jobs.State(rat);
        Check("only the exposed mouse receives a fresh full warning", rat.IsControlled && chef.OwnerClientId == owner &&
            warning.Cue == Cue.Watched && warning.CueUntil >= clear + Sentry.Seconds - .001 &&
            warning.CueUntil <= clear + Sentry.Seconds + .2 &&
            warning.CueUntil > Now() && Jobs.State(chef).Cue == Cue.None &&
            Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue == Cue.None));
        Check("the exposed mouse sees its countdown before the alarm", LocalView.TryGetActorFrame(rat, out var local) &&
            local.Cue == Cue.Watched && Feedback().StartsWith(text["sentry.watched"].Split('{')[0],
                System.StringComparison.Ordinal) && Pins() == 0);
        Snapshot("sentry-warning");
        Exercises.SwitchSide();
        float timeout = Time.unscaledTime + (float)Sentry.Seconds + 1.5f;
        // 离屏渲染可能耗掉几个采样周期。若房主重启了计时，按实际下发的最后一个截止点验收。
        double due = warning.CueUntil;
        while (Watching() && Time.unscaledTime < timeout)
        {
            due = Jobs.State(rat).CueUntil;
            yield return null;
        }
        double alarm = Now();
        yield return Delay(.15f);
        Room.Trace($"Sentry home={home:F2} front={front:F2} clear={clear:F3} due={due:F3} alarm={alarm:F3}");
        Check("alarm clears the watched mouse and marks the dummy for the chef", chef.IsControlled &&
            chef.OwnerClientId == owner && alarm >= due - .001 && alarm <= due + .2 && !Watching() &&
            Pins() == 1 && Feedback() == text["sentry.alert"] && Jobs.State(chef).Cue == Cue.None);
        CheckAlertEyes(chef);
        Snapshot("sentry-alert");
        yield return Delay(2.15f);
        Check("the same sentry stays silent while the mouse remains in sight", FieldEffects.ChefDouble &&
            !Watching() && Pins() == 0 && Feedback() != text["sentry.alert"]);

        // 第二轮在预警中折返，验证旧计时不会在假人消失后补发。
        Room.StartHunters(ChefStyle.Scarecrow);
        ParkRunners();
        yield return Delay(.55f);
        var origin = chef.CharacterController.transform.position;
        Check("a new sentry can watch the same body again", Room.TryChefSkill() && FieldEffects.ChefDouble);
        chef.TeleportTo(away, Quaternion.LookRotation(origin - away));
        yield return Delay(glimpse);
        Check("recall immediately cancels the current warning", Watching() && Room.TryChefSkill() &&
            Recall.Pending(chef.NetworkObjectId) && !Watching());
        yield return Delay(Mathf.Max(Recall.Windup, (float)Sentry.Seconds) + .35f);
        Check("recall removes the sentry without a late alert", !FieldEffects.ChefDouble && !Watching() &&
            !Recall.Pending(chef.NetworkObjectId) && Pins() == 0 && Feedback() != text["sentry.alert"] &&
            Vector3.Distance(chef.CharacterController.transform.position, origin) < .12f);

        // 抓走旁边的陪练，仍在视野内的那只鼠不动。预警应随假人消失而撤销。
        Room.StartHunters(ChefStyle.Scarecrow);
        ParkRunners();
        yield return Delay(.55f);
        var other = Exercises.Mice[1];
        other.TeleportTo(side, gaze);
        Check("sentry starts before the chef catches a different mouse", Room.TryChefSkill());
        yield return Delay(glimpse);
        var grip = other.GetComponentInChildren<RatPickupInteractable>();
        Check("the observer still watches only the runner", Watching() && Jobs.State(other).Cue == Cue.None);
        grip.PickUpRatServerRpc(new(other), new(chef));
        yield return Delay(.2f);
        Check("picking up another mouse removes the dummy and the runner's warning", chef.HeldRat == other &&
            RatStatus.CanLocate(rat) && !FieldEffects.ChefDouble && !Watching());
        if (chef.HeldRat == other)
            grip.DropRatServerRpc(new(other), new(chef));
        yield return Delay((float)Sentry.Seconds + .15f);
        Check("dropping the passenger never restores the old alarm", !chef.HeldRat && !other.IsHeldByChef &&
            !FieldEffects.ChefDouble && !Watching() && Pins() == 0 && Feedback() != text["sentry.alert"]);
    }
}
