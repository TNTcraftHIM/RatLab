using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const string PaperRackName = "paper dispenser";

    private static void CheckPaperSupply(Interactable rack, Func<RatController, bool> press)
    {
        var tasks = MatchOption("Tasks");
        var expanded = MatchOption("ExpandedGoals");
        var paper = MatchOption("GoalPaper");
        var roles = MatchOption("Enabled");
        var saved = (tasks.Value, expanded.Value, paper.Value, roles.Value, UiProbe.AllowSceneEffect);
        var original = TaskScene.Paper;
        var bowls = TaskScene.Bowls;
        var masks = bowls.Select(b => b.ClogCheckMask).ToArray();
        var priorAreas = TaskScene.TrashAreas;
        int Live() => TaskScene.Paper.Count(p => p.Item.IsSpawned);
        void Pull()
        {
            Require(press(Runner), "use on the rack starts an ordinary pull");
            Tick(Time.time + .5f);
        }
        try
        {
            TaskScene.TrashAreas = new[] { new TrashSpawnArea { ObjectsToSpawn = new[] { TaskScene.PaperPrefab() } } };
            UiProbe.AllowSceneEffect = true;
            foreach (var bowl in bowls)
                bowl.ClogCheckMask.value |= 1 << LayerMask.NameToLayer("Item");
            foreach (var disabled in new[] { tasks, expanded, paper })
            {
                tasks.Value = expanded.Value = paper.Value = true;
                disabled.Value = false;
                roles.Value = !tasks.Value;
                BeginServiceRound(GameGoal.PlayTape, GameGoal.OpenSafe, GameGoal.RingBell);
                int before = UiProbe.PaperSheets;
                Bus.Inject(Fighter.OwnerClientId, ActionPacket(new PaperRequest { Actor = Fighter.NetworkObjectId }));
                Require((Last(Chef).Features & TaskFeatures.Paper) == 0 && !press(Runner) &&
                    TaskScene.Paper == original && UiProbe.PaperSheets == before,
                    "disabling tasks, the expanded pool or paper suppresses even a direct request");
            }

            // Seven native items need one ordinary refill. None of these eight use a dispenser slot.
            tasks.Value = expanded.Value = paper.Value = true;
            roles.Value = false;
            TaskScene.Paper = original.Take(7).ToArray();
            BeginServiceRound(Toilets, GameGoal.PlayTape, GameGoal.RingBell);
            Require(!Game.ChosenGoalsContains(Paper) && (Last(Chef).Features & TaskFeatures.Paper) != 0 &&
                rack.GetText(Runner) == "抽纸" && !rack.CanBeInteractedBy(Chef) && Live() == 8 && ToiletStatus() == 1,
                "the rack supplies real items even when the paper goal was not drawn");
            var refill = TaskScene.Paper[7].Item;
            refill.transform.position = new Vector3(0, -2, 0);
            refill.Body.linearVelocity = Vector3.down;
            SettleService();
            Require(refill.transform.Sync.Teleports == 1 && refill.transform.position.y > 0 &&
                refill.Body.linearVelocity == Vector3.zero && Live() == 8,
                "a lost free pickup returns to the floor without creating another item");
            int alerts = Game.NamedAlerts.Count, sheets = UiProbe.PaperSheets, start = Bus.Sent.Count;
            Require(press(Runner), "the first rat pulls at the dispenser");
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(new PaperRequest { Actor = Fighter.NetworkObjectId }));
            Require(Live() == 10 && TaskScene.Paper[8].transform.position != TaskScene.Paper[9].transform.position,
                "simultaneous host and guest pulls reserve distinct spawn points");
            Tick(Time.time + .5f);
            for (int i = 2; i < 4; i++)
                Pull();
            var extras = TaskScene.Paper.Skip(8).ToArray();
            Require(extras.Length == 4 && Live() == 12 && extras.All(p => p.Item.ItemId == "paper" && p.Item.IsOwner &&
                Net.SpawnManager.SpawnedObjects[p.Item.NetworkObjectId] == p.Item.NetworkObject) &&
                extras[0].transform.position == rack.transform.position - rack.transform.right * .25f &&
                UiProbe.PaperSheets == sheets && !Bus.Sent.Skip(start).Any(m => m.Channel == TestProtocol.Channel && m.Bytes[4] == (byte)Message.Paper) &&
                Game.NamedAlerts.Count == alerts && TaskProgress.Paper(Last(Chef).TaskProgress) == 0,
                "four independent network pickups need neither flying sheets, paper progress nor alerts");

            var carried = extras[1].Item;
            carried.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
            extras[2].Item.enabled = false;
            start = Bus.Sent.Count;
            Pull();
            var effects = Bus.Sent.Skip(start).Where(m => m.Channel == TestProtocol.Channel && m.Bytes[4] == (byte)Message.Paper).ToArray();
            Require(carried.HeldBy == Fighter && Live() == 12 && UiProbe.PaperSheets == sheets + 1 &&
                effects.Length == Net.ConnectedClients.Count - 1 &&
                effects.All(m => m.Id != Net.LocalClientId && m.Bytes.Length == 5 && BitConverter.ToUInt32(m.Bytes, 0) == _epoch),
                "carried and hidden paper still use slots; a fifth pull sends only a sheet to each guest");
            extras[2].Item.enabled = true;
            ReleasePaper(bowls.Single(b => b.IsMaleToilet), extras[0], Runner);
            SettleService();
            Require(!extras[0].Item.IsSpawned && ToiletStatus() == 2 && Live() == 11,
                "a paired toilet accepts a newly dispensed item even when the original supply was sufficient");
            Pull();
            Require(Live() == 12 && TaskScene.Paper.Length == 13 && UiProbe.PaperSheets == sheets + 1,
                "a consumed item frees exactly one slot for the next pull");
            Pull();
            Require(Live() == 12 && TaskScene.Paper.Length == 13 && UiProbe.PaperSheets == sheets + 2,
                "the replacement fills the fourth slot again");

            // Rebuild the same host scene. Remove only free spawned items and preserve the other rat's pickup.
            TaskScene.DrawLive(0);
            Require(Live() == 8 && carried.IsSpawned && carried.HeldBy == Fighter &&
                original.Take(7).All(p => p.Item.IsSpawned) && TaskScene.Paper.Skip(7).All(p => p.Item == carried ||
                    !Net.SpawnManager.SpawnedObjects.ContainsKey(p.Item.NetworkObjectId)),
                "same-scene cleanup returns free generated paper without touching stock or carried items");
            carried.Drop(Fighter);
            carried.NetworkObject.Despawn();

            var effect = effects.Single(m => m.Id == Fighter.OwnerClientId).Bytes;
            AsGuest(Fighter, messages =>
            {
                int before = UiProbe.PaperSheets;
                messages.Inject(0, effect);
                Require(UiProbe.PaperSheets == before + 1 && messages.Sent.Count == 0 &&
                    rack.GetText(Fighter) == "抽纸" && TaskScene.Nearest(Paper, Vector3.zero) == null,
                    "an unscored pull with no item plays once on the guest without a task marker or echo");
            });

            BeginServiceRound(Paper, GameGoal.PlayTape, GameGoal.RingBell);
            sheets = UiProbe.PaperSheets;
            start = Bus.Sent.Count;
            for (int i = 0; i < 5; i++)
                Pull();
            Require(Live() == 11 && TaskProgress.Paper(Last(Chef).TaskProgress) == 5 &&
                UiProbe.PaperSheets == sheets + 5 && !Bus.Sent.Skip(start).Any(m => m.Channel == TestProtocol.Channel && m.Bytes[4] == (byte)Message.Paper),
                "the four-item limit never caps the task or duplicates the sheet effect");
            TaskScene.DrawLive(0);
            Require(Live() == 7, "clearing the second batch leaves the seven native items");
        }
        finally
        {
            (tasks.Value, expanded.Value, paper.Value, roles.Value, UiProbe.AllowSceneEffect) = saved;
            for (int i = 0; i < bowls.Length; i++)
            {
                bowls[i].ClogCheckMask = masks[i];
                bowls[i].ClogCheckCollider.Contacts = Array.Empty<Collider>();
            }
            TaskScene.Paper = original;
            TaskScene.TrashAreas = priorAreas;
        }
    }

    private static void CheckPaperTask()
    {
        var locked = MatchOption("GoalLock");
        var roles = MatchOption("Enabled");
        var preset = (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage);
        var host = Runner.CharacterController.transform;
        var guest = Fighter.CharacterController.transform;
        var eye = Chef.CameraPositionTransform;
        var body = Chef.CharacterController.transform;
        var positions = (host.position, guest.position, eye.position, body.position, GunRange.Objects);
        int Pulls() => TaskProgress.Paper(Last(Chef).TaskProgress);
        string Text(bool brief) => PlanElement.GetGoalText(Paper, brief, false);
        void Ask(RatController rat, RatController body = null) => Bus.Inject(rat.OwnerClientId,
            ActionPacket(new PaperRequest { Actor = (body ?? rat).NetworkObjectId }));
        try
        {
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            locked.Value = roles.Value = false;
            GameGoal[] stock = { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.PrankCall };
            BeginServiceRound(stock);
            bool Offered()
            {
                Game.SetGoals(stock);
                TaskScene.DrawLive(256);
                return Game.ChosenGoalsContains(Paper);
            }
            Require(!Offered(), "no paper goal without a dispenser in the scene");
            var prop = TaskScene.Props[PaperRackName] = new GameObject(PaperRackName);
            prop.transform.position = host.position = guest.position = new Vector3(6, 0, 0);
            Require(Offered(), "the draw finds the dispenser before the game builds its goal cache");

            var rack = (Interactable)prop.Parts.Single();
            bool Press(RatController rat)
            {
                int starts = rack.Starts;
                if (!rack.CanBeInteractedBy(rat))
                    return false;
                rack.StartInteract(rat);
                if (rack.Starts == starts)
                    return false;
                rack.CompleteInstantInteraction(rat);
                return true;
            }
            CheckPaperSupply(rack, Press);

            // 只开任务、没有职业的局也能抽。此处场景不提供纸团预制件，实物生成失败不影响计分。
            locked.Value = true;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Paper, GameGoal.PrankCall);
            int alerts = Game.NamedAlerts.Count, sheets = UiProbe.PaperSheets;
            UiProbe.Toast = null;
            Ask(Fighter);
            Require(rack.GetText(Runner) == "抽纸" && rack.CanBeInteractedBy(Runner) && Pulls() == 0 &&
                TaskScene.Nearest(Paper, Vector3.zero) == null && UiProbe.PaperSheets == sheets + 1 && Game.NamedAlerts.Count == alerts,
                "a hidden paper goal allows a pull without a counter, scout point or alert");
            sheets++;
            Game.SettleGoals(GameGoal.RingBell);
            int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
            CheckGoalHints((rack, lockSeconds));
            Ask(Fighter);
            Require(!Press(Runner) && Game.NamedAlerts.Count == alerts && UiProbe.PaperSheets == sheets,
                "the goal lock pauses the prompt and a late request");
            Tick(Time.time + lockSeconds + .125f);

            Require(TaskScene.Nearest(Paper, new Vector3(-9)) == rack && !rack.CanBeInteractedBy(Chef) &&
                rack.GetText(Runner) == "抽纸（0/20）" && Text(true).Contains("从抽纸架抽纸 0/20") && Text(false).Contains("从抽纸架抽纸 0/20"),
                "the scout is pointed at the dispenser from anywhere and the chef cannot pull");
            guest.position = new Vector3(6, 0, 2);
            Ask(Fighter);
            guest.position = new Vector3(6, 0, .95f);
            Ask(Fighter, Runner);
            Require(Pulls() == 0, "a rat out of reach or naming another body pulls nothing");

            // 抽够二十张：房主自己和客机轮着来，每只鼠各等半秒。
            Require(Press(Runner) && !rack.CanBeInteractedBy(Runner), "the prompt hides for half a second after a pull, like the bell");
            Ask(Fighter);
            Ask(Fighter);
            Tick(Time.time + .375f);
            Ask(Fighter);
            Require(!Press(Runner) && Pulls() == 2, "two rats pull at once, but neither twice within half a second");
            Require(Game.NamedAlerts.Count == alerts + 2 && Game.NamedAlerts.Last() == ("ratlab.paper.dispenser", prop.transform.position) &&
                UiProbe.PaperSheets == sheets + 2 && UiProbe.Toast == null,
                "every pull marks the dispenser for the chef and drops one sheet, without extra text");
            Tick(Time.time + .0625f);
            Ask(Fighter);
            Tick(Time.time + .0625f);
            Require(Pulls() == 3, "a guest press half a second apart still counts when the network brings it a little early");
            while (Pulls() < 19)
            {
                Require(Press(Runner), "the prompt returns after half a second");
                Tick(Time.time + .5f);
            }
            Require(rack.GetText(Runner) == "抽纸（19/20）" && Game.NamedAlerts.Count == alerts + 19, "nineteen pulls, nineteen alerts");
            // 最后一张时两只鼠同帧抽，进度还没汇总，提示仍在。
            Ask(Fighter);
            Require(Press(Runner), "the prompt has not caught up within the same frame");
            Tick(Time.time + .5f);
            Require(Pulls() == 20 && UiProbe.PaperSheets == sheets + 20,
                "two rats on the last sheet in one frame still stop at twenty");
            SettleService();
            Require(Game.GoalCompleted(Paper) && Game.RestaurantRatingVar.Value == 1 && Game.NamedAlerts.Count == alerts + 20 &&
                Game.GoalCredits.Single() == (Paper, Fighter.OwnerClientId) && UiProbe.PaperSheets == sheets + 20 &&
                TaskScene.Nearest(Paper, Vector3.zero) == null && Text(false).Contains("20/20"),
                "the rat with the last pull earns one star and the last pull still tells the chef");
            Tick(Time.time + lockSeconds + .125f);
            Require(rack.GetText(Runner) == "抽纸" && Press(Runner) && UiProbe.PaperSheets == sheets + 21 &&
                Game.NamedAlerts.Count == alerts + 20 && Pulls() == 20 && Game.GoalCredits.Count == 1,
                "after settlement the dispenser still works without a second alert, score or completion");

            // 换一局带职业的，看客机怎么读次数。
            locked.Value = false;
            roles.Value = true;
            BeginServiceRound(Paper, GameGoal.RingBell, GameGoal.PrankCall);
            Require(Pulls() == 0 && rack.GetText(Runner) == "抽纸（0/20）" && prop.Parts.Count == 1, "a new round counts from zero on the same dispenser");
            byte[] none = Snapshot(Fighter);
            Press(Runner);
            Tick(Time.time + .5f);
            byte[] one = Snapshot(Fighter);

            // 纸架没有网络编号。上次进度帧显示三张，踹机请求到达时按房主刚记下的四张算。
            Ask(Fighter);
            Tick(Time.time + .5f);
            Ask(Fighter);
            Tick(Time.time + .5f);
            Require(Pulls() == 3, "the paper rack has three confirmed pulls before the kick");
            eye.position = body.position = rack.transform.position - eye.forward;
            var hit = Obstruction(1);
            hit.Parent = rack;
            GunRange.Objects = new[] { hit };
            sheets = UiProbe.PaperSheets;
            Ask(Fighter);
            Require(UiProbe.PaperSheets == sheets + 1 && Pulls() == 3,
                "the fourth sheet has already fallen before the next progress frame");
            int beforeKick = Bus.Sent.Count, sounds = AudioProbe.Kicks.Count;
            var kick = ActionPacket(new KickRequest { Previous = 0, Z = 1 });
            Bus.Inject(Chef.OwnerClientId, kick);
            Bus.Inject(Chef.OwnerClientId, kick);
            Ask(Fighter);
            Tick(Time.time + .5f);
            Require(Pulls() == 2 && UiProbe.PaperSheets == sheets + 1 && rack.GetText(Runner) == "抽纸（2/20）",
                "a kick rewinds the current paper count without resetting the rat's interval or spawning a sheet");
            var sound = Bus.Sent.Skip(beforeKick).Single(m => m.Channel == TestProtocol.Channel &&
                m.Id == Fighter.OwnerClientId && m.Bytes[4] == (byte)Message.SabotageSound).Bytes;
            Require(sound.SequenceEqual(SabotagePacket(0)) && AudioProbe.Kicks.Count == sounds + 1 &&
                AudioProbe.Kicks.Last() == rack.transform.position, "one successful kick sounds once at the local paper rack");
            AsGuest(Fighter, messages =>
            {
                int heard = AudioProbe.Kicks.Count;
                messages.Inject(0, sound);
                Require(AudioProbe.Kicks.Count == heard + 1 && AudioProbe.Kicks.Last() == rack.transform.position &&
                    messages.Sent.Count == 0, "the guest resolves target zero to its own dispenser without echoing the sound");
                sheets = UiProbe.PaperSheets;
                messages.Inject(0, one);
                messages.Inject(0, one);
                Require(UiProbe.PaperSheets == sheets + 1 && rack.GetText(Fighter) == "抽纸（1/20）" && Text(true).Contains("1/20"),
                    "a guest sees one sheet for a new count and none for a repeated one");
                int sent = messages.Sent.Count;
                Require(Press(Fighter) && messages.Sent.Count == sent + 1 && Is<PaperRequest>(messages.Sent.Last().Bytes) &&
                    rack.GetText(Fighter) == "抽纸（1/20）", "a guest only asks the host and waits for its count");
            }, none);
        }
        finally
        {
            (locked.Value, roles.Value, SokLoc.instance.CurrentLanguage) = preset;
            (host.position, guest.position, eye.position, body.position, GunRange.Objects) = positions;
            TaskScene.ClearProps();
        }
    }
}
