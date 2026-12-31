using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static void AfterlifePicture(string name)
    {
        if (Room.HasArg("-ratlab-preview") && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            Snapshot("afterlife-" + name, width: 1280, height: 720);
    }

    private static int AfterlifeGhostCount() => GameManager.instance.AllPlayerControllers
        .Count(p => p && p.IsSpawned && p is GhostController);

    // 练习厨师和鼠共用一个连接。送笼时由厨师实际持有和交付，立即切回鼠，让原版 Update 确认到达。
    private static IEnumerator AfterlifeCage(RatController rat, int rate, string stage)
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var cage = game.RatCage;
        var grip = rat.GetComponentInChildren<RatPickupInteractable>(true);
        bool ready = rat.IsControlled && !rat.IsStunnedOrDead() && !rat.IsInCage() && !rat.IsHeldByChef &&
            !chef.IsHoldingItem && grip && grip.IsSpawned && cage && !Exercises.Door.IsOpenVar.Value;
        Check($"{stage} native cage delivery starts with the active rat outside", ready);
        if (!ready)
            yield break;
        grip.PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.6f);
        Exercises.SwitchSide();
        try
        {
            bool held = chef.IsControlled && Round.ControlledPlayer(Plugin.Seat(chef)) == chef &&
                chef.HeldRat == rat && rat.IsHeldByChef && cage.CanBeInteractedBy(chef);
            Check($"{stage} same live mouse held by the delivering chef", held);
            if (held)
                cage.StartInteract(chef);
        }
        finally
        {
            if (chef.IsControlled)
                Exercises.SwitchSide();
            Room.Refresh();
        }
        yield return Delay(.5f);
        var state = Jobs.State(rat);
        Room.Trace($"Afterlife cage stage={stage} body={rat.NetworkObjectId} seat={Plugin.Seat(rat)} " +
            $"trapped={Exercises.Trapped} closed={!Exercises.Door.IsOpenVar.Value} rate={state.CageMultiplier}");
        Check($"{stage} actual cage multiplier is {rate}", rat.IsControlled && !rat.IsHeldByChef && !chef.HeldRat &&
            rat.IsInCage() && !Exercises.Door.IsOpenVar.Value && Exercises.Trapped == 1 && state.CageMultiplier == rate &&
            LocalView.TryGetState(rat, out var shown) && shown.CageMultiplier == rate);
    }

    // 不直接建幽灵。由原版 KillMe 和死亡计时交出身体，等原版生成、拥有和控制同一个幽灵。
    private static IEnumerator AfterlifeDeath(RatController rat, bool first, string stage)
    {
        var game = GameManager.instance;
        ulong owner = rat.OwnerClientId;
        bool ready = Exercises.CanPracticeDeath && game.GetControlledPlayerController() == rat &&
            Jobs.State(rat).Job == Job.Medium && !Projection.Active && AfterlifeGhostCount() == 0;
        Check($"{stage} starts alive, outside active projection", ready);
        if (!ready)
            yield break;
        float start = Time.time;
        yield return HubKey(Key.G);
        Check($"{stage} G kills the controlled body before any ghost exists", rat.IsControlled &&
            rat.RatStateVar.Value == RatController.RatState.Dead && !Projection.Active && AfterlifeGhostCount() == 0);
        float end = Time.unscaledTime + 6f;
        while (game.GetControlledPlayerController() is not GhostController && Time.unscaledTime < end)
            yield return null;
        float elapsed = Time.time - start;
        var ghost = game.GetControlledPlayerController() as GhostController;
        bool switched = elapsed is >= 2.8f and < 5f && ghost && ghost.IsSpawned && ghost.IsControlled &&
            ghost.OwnerClientId == owner && ghost.ControllingClientIdVar.Value == owner &&
            game.GetControlledPlayerControllerForClient(owner) == ghost && !rat.IsControlled &&
            rat.ControllingClientIdVar.Value == RatStatus.Parked && Projection.IsCorpse(rat) &&
            !Projection.Active && !Projection.BodyOf(ghost) && AfterlifeGhostCount() == 1;
        Check($"{stage} the native three-second death produces exactly one owned ghost", switched);
        if (!switched)
            yield break;
        yield return Delay(.35f);
        var state = Jobs.State(ghost);
        Room.Trace($"Afterlife death stage={stage} owner={owner} corpse={rat.NetworkObjectId} ghost={ghost.NetworkObjectId} " +
            $"delay={elapsed:F3} job={state.Job} active={Projection.Active} passive={Room.Afterlife} until={state.BoostUntil:F3}");
        Check($"{stage} host and local frame agree on the passive", state.Job == (first ? Job.Medium : Job.Ghost) &&
            state.BoostUntil == 0 && Projection.CanReturnAfterDeath(ghost) == first && Room.Afterlife == first &&
            LocalView.TryGetActorFrame(ghost, out var shown) && shown.Job == state.Job && shown.BoostUntil == 0);
    }

    private static IEnumerator AfterlifeAltar(Pentagram altar, RatController rat)
    {
        var lighter = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None).FirstOrDefault(item =>
            item.IsSpawned && item.isActiveAndEnabled && item.ItemId == "lighter" && item.HoldableByRat && !item.HeldBy);
        var lights = altar.GetComponentsInChildren<WaxineInteractable>();
        Check("the original altar has five unlit waxines and a stock lighter", lighter && lighter.CanBeInteractedBy(rat) &&
            lights.Length == 5 && lights.All(light => light.IsSpawned && !light.IsOnVar.Value) && altar.UsesLeftVar.Value == 3);
        if (_failed != 0)
            yield break;
        // 省去走到法阵的路。拾取和逐支点火仍由原版交互负责，不改写火焰或次数。
        lighter.StartInteract(rat);
        yield return Delay(.25f);
        foreach (var light in lights)
        {
            bool ready = rat.HeldObject == lighter && lighter.HeldBy == rat && light.CanBeInteractedBy(rat);
            Check("held lighter can ignite waxine " + light.NetworkObjectId, ready);
            if (!ready)
                yield break;
            light.StartInteract(rat);
            yield return null;
        }
        lighter.Drop(rat);
        yield return Delay(.25f);
        Check("five actual lights, no revival or use spent yet", lights.All(light => light.IsOnVar.Value) &&
            !rat.HeldObject && !lighter.HeldBy && altar.UsesLeftVar.Value == 3 && !altar.CanBeInteractedBy(rat));
    }

    private static IEnumerator CheckAfterlife()
    {
        var game = GameManager.instance;
        var altar = Object.FindAnyObjectByType<Pentagram>();
        bool isolated = Room.LegacyChecks && Room.Silent && Isolation.LocalProfile && Room.Ready && Round.Active &&
            game.InTestModeVar.Value && game.CurrentLevel.Id == LevelId.Restaurant && !ReorderLab.Requested &&
            Exercises.Mice.Length == 4 && Exercises.Chef && altar && altar.IsSpawned;
        Check("afterlife runs in the isolated restaurant with native actors and altar", isolated);
        if (!isolated)
            yield break;
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Spirit);
            yield return Delay(.6f);
            foreach (bool ritual in new[] { false, true })
            {
                string path = ritual ? "altar" : "borrow";
                var original = Exercises.Mice[0];
                ulong owner = original.OwnerClientId;
                uint epoch = Session.Epoch;
                var start = original.CharacterController.transform.position;
                float spiritSeconds = RoleRuntime.Number(Job.Medium, Medium.Reserve.Seconds);
                Check($"{path} fresh medium starts with a full reserve and no ghost", original.IsControlled &&
                    Jobs.State(original) is { Job: Job.Medium, Wait: 0, CageMultiplier: 0 } initial &&
                    initial.Energy == spiritSeconds && AfterlifeGhostCount() == 0 && !Projection.Active);
                if (ritual)
                    yield return AfterlifeAltar(altar, original);
                if (_failed != 0)
                    yield break;
                yield return AfterlifeCage(original, 2, path + "-first");
                if (_failed != 0)
                    yield break;
                if (!ritual)
                {
                    // 活着借尸会留下自己的旧鼠尸。它不能清送笼次数，也不能抢走下一条真死的资格。
                    var old = original;
                    old.ChangeHungerAmountServerRpc(.5f - old.HungerAmountVar.Value);
                    yield return HubKey(Key.F);
                    yield return Delay(.45f);
                    var spirit = Projection.Spirit;
                    bool projecting = spirit && spirit.IsControlled && Projection.Body == old &&
                        !Projection.CanReturnAfterDeath(spirit) && !Room.Afterlife && old.HungerAmountVar.Value == .5f;
                    Check("active projection starts with the caged body and its own reserve", projecting);
                    if (!projecting)
                        yield break;
                    yield return HubKey(Key.Y);
                    yield return Delay(.35f);
                    var firstTarget = Exercises.Vessel;
                    bool availableNow = Projection.IsCorpse(firstTarget) && Projection.VesselFor(spirit) == firstTarget &&
                        !Projection.TryRevive(owner) && Projection.Body == old;
                    Check("a passive request cannot take a valid target during active projection", availableNow);
                    if (!availableNow)
                        yield break;
                    yield return HubKey(Key.F);
                    yield return Delay(.4f);
                    original = Exercises.Mice[0];
                    bool moved = original && original != old && original.IsControlled && original.OwnerClientId == owner &&
                        Projection.IsCorpse(old) && (!firstTarget || !firstTarget.IsSpawned) && !Projection.Active &&
                        original.HungerAmountVar.Value == .5f && Jobs.State(original).Energy < spiritSeconds;
                    Check("active borrowing changes bodies but preserves actual hunger and spent reserve", moved);
                    if (!moved)
                        yield break;
                    yield return Delay(3f);
                    Check("old parked body does not generate another ghost", AfterlifeGhostCount() == 0 && original.IsControlled);
                }
                else
                {
                    // 先走一次真实的开笼离开状态。关门时瞬移到笼外不会算逃出，
                    // 也不应把第二次关押误测成新的倍率。
                    Exercises.Door.IsOpenVar.Value = true;
                    original.TeleportTo(start, Quaternion.identity);
                    Physics.SyncTransforms();
                    yield return Delay(.25f);
                    Exercises.Door.CloseCageServerRpc();
                    yield return Delay(.35f);
                }
                Check($"{path} leaving suppresses the multiplier", !original.IsInCage() && Jobs.State(original).CageMultiplier == 0);
                yield return AfterlifeCage(original, 4, path + "-second");
                if (_failed != 0)
                    yield break;
                original.ChangeHungerAmountServerRpc(.375f - original.HungerAmountVar.Value);
                Check($"{path} real death will start below full hunger", original.HungerAmountVar.Value == .375f);
                float reserve = Jobs.State(original).Energy;
                float recordedAt = Time.time;
                yield return AfterlifeDeath(original, true, path + "-first-death");
                var ghost = game.GetControlledPlayerController() as GhostController;
                if (!ghost || _failed != 0)
                    yield break;
                var grave = original.CharacterController.transform.position;
                MoveGhost(ghost, grave + Vector3.up * .12f);
                yield return Delay(.25f);
                bool Remains() => ghost && ghost.IsControlled && Projection.IsCorpse(original) && !Projection.Active &&
                    Projection.CanReturnAfterDeath(ghost) && Room.Afterlife && Session.Epoch == epoch;
                Check($"{path} the nearby original corpse is excluded", Remains() && !Projection.VesselFor(ghost) &&
                    !Projection.CanInhabit(original, ghost) && Vector3.Distance(ghost.CharacterController.transform.position, grave) < .75f);
                yield return HubKey(Key.F);
                Check($"{path} own corpse cannot pay or consume the chance", !Room.ReturnSpirit(owner) &&
                    Remains() && AfterlifeGhostCount() == 1);
                yield return HubKey(Key.Y);
                yield return Delay(.4f);
                var vessel = Exercises.Vessel;
                bool available = Remains() && Projection.IsCorpse(vessel) && vessel != original &&
                    vessel.ControllingClientIdVar.Value == Exercises.VesselSeat && Projection.VesselFor(ghost) == vessel;
                Check($"{path} Y shows a separate dead practice rat in reach", available);
                if (!available)
                    yield break;
                Check($"{path} a real corpse shows the afterlife action on the actual binding",
                    HunterLabel(Medium.Text["medium.last-action"]) &&
                    HunterLabel(NativeHud.Line(RoleRuntime.Sheet, "medium.rise")));
                Check($"{path} delayed active return cannot spend the passive", !Projection.TryReturn(owner) && Remains() &&
                    Projection.VesselFor(ghost) == vessel);
                var destination = vessel.CharacterController.transform.position;
                int uses = altar.UsesLeftVar.Value;
                Room.Trace($"Afterlife source={path} epoch={epoch} vessel={vessel.NetworkObjectId} " +
                    $"control={vessel.ControllingClientIdVar.Value} trainingCorpse=True independentPeer=False");
                AfterlifePicture(path + "-ready");
                if (!ritual)
                {
                    yield return HubKey(Key.F);
                }
                else
                {
                    destination = altar.transform.position + Vector3.up * .18f;
                    MoveGhost(ghost, destination);
                    yield return Delay(.25f);
                    Check("the lit native altar can revive the first-death ghost", Remains() && altar.CanBeInteractedBy(ghost));
                    if (_failed != 0)
                        yield break;
                    altar.StartInteract(ghost);
                }
                yield return Delay(.5f);
                var live = game.GetControlledPlayerController() as RatController;
                bool returned = live && live.IsSpawned && live.IsControlled && live != original && live != vessel &&
                    live == Exercises.Mice[0] && live.OwnerClientId == owner && live.ControllingClientIdVar.Value == owner &&
                    game.GetControlledPlayerControllerForClient(owner) == live && !live.IsStunnedOrDead() &&
                    (!ghost || !ghost.IsSpawned) && AfterlifeGhostCount() == 0 && !Projection.Active && !Room.Afterlife &&
                    Projection.IsCorpse(original) && (ritual ? Projection.IsCorpse(vessel) : !vessel || !vessel.IsSpawned) &&
                    altar.UsesLeftVar.Value == uses - (ritual ? 1 : 0) && Session.Epoch == epoch &&
                    Vector3.Distance(live.CharacterController.transform.position, destination) < .55f;
                Room.Trace($"Afterlife revived source={path} new={live?.NetworkObjectId} old={original.NetworkObjectId} " +
                    $"owner={live?.OwnerClientId} ghosts={AfterlifeGhostCount()} altar={uses}->{altar.UsesLeftVar.Value}");
                Check($"{path} authentic replacement body, owner and ritual use count", returned);
                if (!returned)
                    yield break;
                float expected = Mathf.Min(spiritSeconds, reserve + (Time.time - recordedAt) / RoleRuntime.Number(Job.Medium, Medium.Reserve.Refill));
                Check($"{path} retains the profession without consuming active reserve",
                    Jobs.State(live) is { Job: Job.Medium, CageMultiplier: 0, BoostUntil: 0 } state &&
                    Mathf.Abs(state.Energy - expected) < .01f && live.HungerAmountVar.Value == 1);
                AfterlifePicture(path + "-alive");
                yield return AfterlifeCage(live, 2, path + "-new-life");
                if (_failed != 0)
                    yield break;

                // 先用主动离体证明这具尸体可达。回到原身后再死，复用同一目标与位置作为拒绝对照。
                yield return HubKey(Key.F);
                yield return Delay(.45f);
                var projected = Projection.Spirit;
                Check($"{path} active projection remains distinct from the spent first-death ability", projected &&
                    Projection.Body == live && projected.IsControlled && !Projection.CanReturnAfterDeath(projected) &&
                    !Room.Afterlife && Jobs.State(projected).BoostUntil > projected.NetworkManager.ServerTime.Time &&
                    !altar.CanBeInteractedBy(projected) && !Projection.TryRevive(owner));
                if (!projected || _failed != 0)
                    yield break;
                yield return HubKey(Key.Y);
                yield return Delay(.35f);
                var other = Exercises.Vessel;
                var near = projected.CharacterController.transform.position;
                bool candidate = other && Projection.VesselFor(projected) == other && Projection.IsCorpse(other) &&
                    Vector3.Distance(near, other.CharacterController.transform.position) <= .75f;
                Check($"{path} active projection can use the second test target", candidate);
                if (!candidate)
                    yield break;
                MoveGhost(projected, live.CharacterController.transform.position);
                yield return Delay(.2f);
                yield return HubKey(Key.F);
                yield return Delay(.25f);
                Check($"{path} active return keeps the same imprisoned body and spends its own reserve", !Projection.Active &&
                    live.IsControlled && live.IsInCage() && Jobs.State(live).CageMultiplier == 2 &&
                    Jobs.State(live).Energy < spiritSeconds && Projection.IsCorpse(other));
                if (_failed != 0)
                    yield break;
                yield return AfterlifeDeath(live, false, path + "-second-death");
                var second = game.GetControlledPlayerController() as GhostController;
                if (!second || _failed != 0)
                    yield break;
                MoveGhost(second, near);
                yield return Delay(.2f);
                Check($"{path} same corpse is close and unobstructed on second death", Projection.IsCorpse(other) &&
                    Vector3.Distance(second.CharacterController.transform.position, other.CharacterController.transform.position) <= .75f &&
                    RatStatus.ClearPath(second, other) && Projection.CanInhabit(other, second) && !Projection.VesselFor(second) &&
                    !HunterLabel(Medium.Text["medium.last-action"]));
                yield return HubKey(Key.F);
                Check($"{path} second F and repeated server request cannot revive twice", !Room.ReturnSpirit(owner) &&
                    second.IsControlled && Projection.IsCorpse(other) && Projection.IsCorpse(live) && AfterlifeGhostCount() == 1 &&
                    game.GetControlledPlayerController() == second && Session.Epoch == epoch && !Room.Afterlife);
                AfterlifePicture(path + "-second");
                if (_failed != 0)
                    yield break;
                yield return HubKey(Key.R);
                yield return Delay(.55f);
                Check($"{path} retry removes stray ghosts and corpses", Session.Epoch != epoch && !Projection.Active &&
                    !Room.Afterlife && AfterlifeGhostCount() == 0 && Exercises.Mice[0].IsControlled &&
                    game.RatControllers.Count(r => r && r.IsSpawned) == 4 && Exercises.Mice.All(r => r && !r.IsStunnedOrDead()));
                if (_failed != 0)
                    yield break;
            }
        }
        finally
        {
            DrillInput.Move = move;
            Room.Select(Course.Sprint);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
