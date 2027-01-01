using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private const string PaperRackName = "paper dispenser";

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

            // 只开任务、没有职业的局也能抽。
            locked.Value = true;
            BeginServiceRound(GameGoal.RingBell, GameGoal.PlayTape, Paper, GameGoal.PrankCall);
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
            int alerts = Game.NamedAlerts.Count, sheets = UiProbe.PaperSheets;
            UiProbe.Toast = null;
            Ask(Fighter);
            Require(!Press(Runner) && Pulls() == 0 && TaskScene.Nearest(Paper, Vector3.zero) == null,
                "a hidden paper goal shows no prompt, no scout point and takes no request");
            Game.SettleGoals(GameGoal.RingBell);
            int lockSeconds = ExpectedLockSeconds(Game.RatControllers.Count);
            CheckGoalHints((rack, lockSeconds));
            Ask(Fighter);
            Require(!Press(Runner) && Game.NamedAlerts.Count == alerts, "the goal lock pauses the prompt and a late request");
            Tick(Time.time + lockSeconds + .125f);

            Require(TaskScene.Nearest(Paper, new Vector3(-9)) == rack && !rack.CanBeInteractedBy(Chef) &&
                rack.GetText(Runner) == "抽纸 0/20" && Text(true).Contains("去洗手间抽纸 0/20") && Text(false).Contains("去洗手间抽纸 0/20"),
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
            Require(rack.GetText(Runner) == "抽纸 19/20" && Game.NamedAlerts.Count == alerts + 19, "nineteen pulls, nineteen alerts");
            // 最后一张时两只鼠同帧抽，进度还没汇总，提示仍在。
            Ask(Fighter);
            Require(Press(Runner), "the prompt has not caught up within the same frame");
            Tick(Time.time + .5f);
            Require(!Press(Runner) && Pulls() == 20, "two rats on the last sheet in one frame still stop at twenty");
            SettleService();
            Require(Game.GoalCompleted(Paper) && Game.RestaurantRatingVar.Value == 1 && Game.NamedAlerts.Count == alerts + 20 &&
                Game.GoalCredits.Single() == (Paper, Fighter.OwnerClientId) && UiProbe.PaperSheets == sheets + 20 &&
                TaskScene.Nearest(Paper, Vector3.zero) == null && Text(false).Contains("20/20"),
                "the rat with the last pull earns one star and the last pull still tells the chef");

            // 换一局带职业的，看客机怎么读次数。
            locked.Value = false;
            roles.Value = true;
            BeginServiceRound(Paper, GameGoal.RingBell, GameGoal.PrankCall);
            Require(Pulls() == 0 && rack.GetText(Runner) == "抽纸 0/20" && prop.Parts.Count == 1, "a new round counts from zero on the same dispenser");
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
            Require(Pulls() == 2 && UiProbe.PaperSheets == sheets + 1 && rack.GetText(Runner) == "抽纸 2/20",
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
                Require(UiProbe.PaperSheets == sheets + 1 && rack.GetText(Fighter) == "抽纸 1/20" && Text(true).Contains("1/20"),
                    "a guest sees one sheet for a new count and none for a repeated one");
                int sent = messages.Sent.Count;
                Require(Press(Fighter) && messages.Sent.Count == sent + 1 && Is<PaperRequest>(messages.Sent.Last().Bytes) &&
                    rack.GetText(Fighter) == "抽纸 1/20", "a guest only asks the host and waits for its count");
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
