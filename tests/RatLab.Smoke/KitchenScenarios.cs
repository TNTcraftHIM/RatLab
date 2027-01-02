using System;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckKitchenGoals()
    {
        var presets = new[] { "Enabled", "Tasks", "ExpandedGoals", "GoalLock", "GoalOvens",
            "GoalToilets", "GoalHeist", "GoalPaper", "GoalRelight", "GoalFlour", "GoalNapkins" }
            .Select(MatchOption).ToArray();
        var saved = presets.Select(option => option.Value).ToArray();
        var scene = (TaskScene.Candles, TaskScene.Pickups, TaskScene.Paper, TaskScene.Bowls, GunRange.Objects, Physics.Surfaces);
        var settings = (Game.GoalDifficultyVar.Value, SokLoc.instance.CurrentLanguage, UnityEngine.Random.PickLast);
        var objects = Net.SpawnManager.SpawnedObjects;
        var candle = StockCandle(4102, false);
        var knife = new PickUpInteractable { ItemId = "knife", NetworkObjectId = 6210, HoldableByChef = false };
        var lighter = StockLighter();
        // Medium needs five napkins and three more sheets for the stock toilet in the reserve slot.
        var paper = Enumerable.Range(6220, 8).Select(id => new Cloggable((ulong)id)).ToArray();
        try
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            Game.GoalDifficultyVar.Value = GoalDifficulty.Medium;
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            foreach (var option in presets)
                option.Value = false;
            MatchOption("Tasks").Value = MatchOption("ExpandedGoals").Value = true;
            var sacks = new Collider[4];
            for (int i = 0; i < sacks.Length; i++)
            {
                string name = i == 0 ? "flour_sack" : $"flour_sack ({i})";
                var prop = TaskScene.Props[name] = new GameObject(name);
                prop.transform.position = new Vector3(i * 2, .5f, .4f);
                sacks[i] = prop.AddComponent<Collider>();
                sacks[i].bounds = new Bounds(prop.transform.position, Vector3.one * .1f);
            }
            TaskScene.Pickups = new[] { knife, lighter };
            TaskScene.Paper = paper;
            // The ordinary restaurant has 14 table candles (Relight).
            TaskScene.Candles = Enumerable.Range(4100, 14).Select(id => id == 4102 ? candle : StockCandle(id, id < 4102)).ToArray();
            TaskScene.Bowls = new[] { new ClogToiletInteractable { IsMaleToilet = true } };
            objects.Add(candle.NetworkObjectId, new NetworkObject { Child = candle });
            foreach (var tag in paper)
                objects.Add(tag.Item.NetworkObjectId, tag.Item.NetworkObject);
            CheckKitchenDraws(knife, sacks, paper);
            BeginServiceRound(Flour, Napkins, GameGoal.RingBell, GameGoal.ClogToiletMale);
            CheckFlourCuts(knife, sacks);
            CheckNapkinTargets(candle, lighter);
            CheckNapkinBurns(candle, lighter, paper);

            // A role round must also send the same request through a guest's real interaction.
            MatchOption("Enabled").Value = true;
            BeginServiceRound(Flour, GameGoal.OpenSafe, GameGoal.PlayTape);
            Require(Last(Fighter).TaskProgress == 0 && UiProbe.FlourStatus == 0, "new kitchen goals start clean");
            CheckFlourPage(OpenFlourPage(), 0, 3);
            AimAtSack(Fighter, sacks[1]);
            knife.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
            byte[] request = KitchenPacket(1, Fighter, 1, knife);
            AsGuest(Fighter, messages =>
            {
                UseKitchen(Fighter, "割开面粉袋（0/3）");
                var sent = messages.Sent.Single();
                Require(sent.Id == 0 && sent.Channel == TestProtocol.Channel && sent.Bytes.SequenceEqual(request) &&
                    UiProbe.FlourStatus == 0, "the guest requests the aimed sack without cutting it locally");
            });
        }
        finally
        {
            EnterLobby(Time.time + 1);
            objects.Remove(candle.NetworkObjectId);
            foreach (var tag in paper)
                objects.Remove(tag.Item.NetworkObjectId);
            TaskScene.ClearProps();
            (TaskScene.Candles, TaskScene.Pickups, TaskScene.Paper, TaskScene.Bowls, GunRange.Objects, Physics.Surfaces) = scene;
            (Game.GoalDifficultyVar.Value, SokLoc.instance.CurrentLanguage, UnityEngine.Random.PickLast) = settings;
            for (int i = 0; i < presets.Length; i++)
                presets[i].Value = saved[i];
            Game.SetGoals();
        }
    }

    private static void CheckKitchenDraws(PickUpInteractable knife, Collider[] sacks, Cloggable[] paper)
    {
        var original = new[] { GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.HackComputer };
        var flour = MatchOption("GoalFlour");
        var napkins = MatchOption("GoalNapkins");
        var relight = MatchOption("GoalRelight");
        UnityEngine.Random.PickLast = false;
        BeginServiceRound(original);
        Require(Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)), "no kitchen entry without its switch");
        flour.Value = true;
        knife.IsSpawned = false;
        BeginServiceRound(original);
        Require(!Game.ChosenGoalsContains(Flour), "sacks without a usable knife stay out of the draw");
        knife.IsSpawned = true;
        // Keep the same players and follow the selected stock difficulty, including manual overrides.
        foreach (var (difficulty, cuts, burns) in new[]
            { (GoalDifficulty.Easy, 2, 4), (GoalDifficulty.Medium, 3, 5), (GoalDifficulty.Hard, 4, 6) })
        {
            Game.GoalDifficultyVar.Value = difficulty;
            flour.Value = true;
            napkins.Value = false;
            BeginServiceRound(original);
            Require(Game.ChosenGoalsContains(Flour), $"{difficulty} can draw the flour task");
            CheckFlourPage(OpenFlourPage(), 0, cuts);
            flour.Value = false;
            napkins.Value = true;
            TaskScene.Paper = paper.Take(burns - 1).ToArray();
            BeginServiceRound(original);
            Require(!Game.ChosenGoalsContains(Napkins), $"{difficulty} cannot offer napkins one sheet short without a refill");
            TaskScene.Paper = paper.Take(burns).ToArray();
            BeginServiceRound(original);
            Require(Game.ChosenGoalsContains(Napkins) && PlanElement.GetGoalText(Napkins, false, false).Contains($"0/{burns}"),
                $"{difficulty} accepts exactly enough napkins and shows the same amount");
        }
        flour.Value = true;
        napkins.Value = false;
        sacks[1].enabled = false;
        BeginServiceRound(original);
        Require(Game.ChosenGoalsContains(Flour), "hard still allows flour with one disabled sack");
        CheckFlourPage(OpenFlourPage(), 0, 3);
        Require(TaskScene.HasTargets(Flour, Runner, knife, sacks[0], sacks[2], sacks[3]),
            "the disabled sack is excluded from the three usable targets");
        foreach (var sack in sacks)
            sack.enabled = false;
        BeginServiceRound(original);
        Require(!Game.ChosenGoalsContains(Flour), "a room without usable sacks cannot draw an instant flour completion");
        foreach (var sack in sacks)
            sack.enabled = true;
        Game.GoalDifficultyVar.Value = GoalDifficulty.Medium;
        flour.Value = false;
        napkins.Value = true;
        TaskScene.Paper = paper.Take(7).ToArray();
        BeginServiceRound(GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.ClogToiletMale);
        Require(!Game.ChosenGoalsContains(Napkins), "the stock toilet reserves three sheets even before it is visible");
        TaskScene.Paper = paper;
        BeginServiceRound(GameGoal.PlayTape, GameGoal.RingBell, GameGoal.OpenSafe, GameGoal.ClogToiletMale);
        Require(Game.ChosenGoalsContains(Napkins), "eight sheets cover both medium napkins and the stock toilet");
        foreach (var goal in new[] { Flour, Napkins })
        {
            flour.Value = goal == Flour;
            napkins.Value = goal == Napkins;
            UnityEngine.Random.PickLast = true;
            BeginServiceRound(original);
            Require(Game.ChosenGoals.SequenceEqual(original.Select(g => (int)g)), $"an eligible {goal} can miss the draw");
            Require(TaskScene.HasTargets(goal, Runner), $"an undrawn {goal} leaves its materials and destinations unmarked");
            UnityEngine.Random.PickLast = false;
            BeginServiceRound(original);
            Require(Game.ChosenGoals.SequenceEqual(new[] { (int)original[0], (int)goal, (int)original[2], (int)original[3] }) &&
                Game.RestaurantRatingVar.Value == 3, $"a winning {goal} roll preserves the opening budget");
        }
        relight.Value = true;
        BeginServiceRound(original);
        Require(Game.ChosenGoalsContains(Relight) && !Game.ChosenGoalsContains(Napkins),
            "a relight draw keeps napkins out of the same round");
        relight.Value = false;
        flour.Value = true;
    }

    private static byte[] KitchenPacket(byte action, RatController rat, ulong target, PickUpInteractable held) =>
        ActionPacket(new KitchenRequest { Action = action, Actor = rat.NetworkObjectId, Target = target, Held = held.NetworkObjectId });

    // 内鬼对准同一件东西时只留动作，看不到任务做了几次。
    private static void CheckMolePrompt(RatController rat, Interactable action)
    {
        var rows = GameCanvas.instance.GetScreen<GameScreen>().InteractElements;
        string language = SokLoc.instance.CurrentLanguage;
        foreach (string next in new[] { "Chinese (Simplified)", "English" })
        {
            SokLoc.instance.CurrentLanguage = next;
            string full = action.GetText(rat);
            var row = new InteractElement { Enable = true, ControlText = { text = "E" }, InteractText = { text = full } };
            rows.Add(row);
            TaskScene.MoleHint(rat);
            Require(full.Contains("/") && full.StartsWith(row.InteractText.text, StringComparison.Ordinal) &&
                row.InteractText.text.IndexOfAny("/(（".ToCharArray()) < 0 && row.ControlText.text == "E",
                $"the Mole reads {row.InteractText.text} where a rat reads {full}");
            rows.Clear();
        }
        SokLoc.instance.CurrentLanguage = language;
    }

    private static void UseKitchen(RatController rat, string label, Interactable target = null)
    {
        var choices = rat.PossibleInteractables;
        choices.Clear();
        if (target)
        {
            Require(target.CanBeInteractedBy(rat), $"native target admits {label}");
            choices.Add(target);
        }
        Require(!rat.UsesHeldObject() && choices.Count == 1 && choices[0].CanBeInteractedBy(rat) &&
            choices[0].GetText(rat) == label, $"the use key offers {label} before dropping the held item");
        var action = choices[0];
        CheckMolePrompt(rat, action);
        int starts = action.Starts;
        action.StartInteract(rat);
        Require(action.Starts == starts + 1, $"the native interaction starts {label}");
        action.CompleteInstantInteraction(rat);
        choices.Clear();
    }

    private static void AimAtSack(RatController rat, Collider sack)
    {
        rat.FirstPersonCameraPosition.forward = Vector3.forward;
        rat.FirstPersonCameraPosition.position = rat.CharacterController.transform.position =
            sack.bounds.center - Vector3.forward * .4f;
        GunRange.Objects = new[] { sack };
    }

    private static PlanElement OpenFlourPage()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        screen.InitializePlanElements();
        var page = screen.Plans.Single(p => p.MyGoal == Flour);
        Require(page.GoalText == "•  ???", "the flour card starts masked even after a completed round");
        return page;
    }

    private static void CheckFlourPage(PlanElement page, int cuts, int required,
        Location room = Location.Multiple, string shelf = "Kitchen")
    {
        page.Update();
        bool chinese = SokLoc.instance.CurrentLanguage == "Chinese (Simplified)";
        string title = $"• {(chinese ? "用刀割开面粉袋" : "Cut open flour sacks with a knife")} {cuts}/{required}";
        string rooms = chinese ? $"StorageRoom、{shelf}" : $"StorageRoom, {shelf}";
        string clue = room == Location.Multiple ? $"\n<i>{(chinese ? "面粉袋位置：" : "Flour sacks: ")}{rooms}</i>" : "";
        string place = room == Location.Multiple ? rooms : room == Location.Kitchen ? shelf : room.ToString();
        string list = GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText();
        Require(list.Split('\n').Contains($"{title} <size=70%>({place})</size>") && PlanElement.GetGoalText(Flour, true, false) == title,
            $"the list adds the room(s) to {title} and the scout marker leaves them out, got {list}");
        Require(Flour.GetGoalLocation() == room && page.GoalText == $"{title}{clue}\n<i>{room}",
            $"Tab gives the knife instruction at {cuts}/{required} and the remaining sack room(s), got {page.GoalText}");
    }

    private static void CheckFlourCuts(PickUpInteractable knife, Collider[] sacks)
    {
        var page = OpenFlourPage();
        CheckFlourPage(page, 0, 3);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        int refreshes = screen.TodoRefreshes;
        AimAtSack(Runner, sacks[2]);
        var pickups = TaskScene.Pickups;
        var spare = new PickUpInteractable { ItemId = "knife", NetworkObjectId = 6211 };
        TaskScene.Pickups = pickups.Append(spare).ToArray();
        Require(TaskScene.HasTargets(Flour, Runner, knife, spare, sacks[0], sacks[1], sacks[2], sacks[3]) &&
            TaskScene.Nearest(Flour, Runner.CharacterController.transform.position) == sacks[2],
            "both knives and all four intact sacks are candidates while the Scout picks the closest sack");
        knife.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Require(TaskScene.HasTargets(Flour, Runner, sacks) &&
            TaskScene.HasTargets(Flour, Fighter, spare, sacks[0], sacks[1], sacks[2], sacks[3]),
            "the knife carrier sees only sacks and a teammate also sees the loose knife");
        UseKitchen(Runner, "割开面粉袋（0/3）");
        Tick(Time.time + .5f);
        CheckFlourPage(page, 1, 3);
        Require(page.Updates == 2 && screen.TodoRefreshes == refreshes + 1, "a cut refreshes both Tab and the todo list");
        Require(TaskProgress.Flour(Last(Chef).TaskProgress) == 4 && UiProbe.FlourStatus == 4 && Runner.HeldObject == knife &&
            TaskScene.HasTargets(Flour, Runner, sacks[0], sacks[1], sacks[3]) &&
            TaskScene.Nearest(Flour, sacks[2].bounds.center) != sacks[2],
            "sack two sets one bit, leaves the knife in place and stops attracting the scout");
        knife.Drop(Runner);
        Require(TaskScene.HasTargets(Flour, Runner, knife, spare, sacks[0], sacks[1], sacks[3]),
            "dropping the knife restores both knives while the cut sack stays hidden");
        TaskScene.Pickups = pickups;
        knife.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        AimAtSack(Fighter, sacks[0]);
        var cut = KitchenPacket(1, Fighter, 0, knife);
        Bus.Inject(Scout.OwnerClientId, cut);
        Bus.Inject(Fighter.OwnerClientId, KitchenPacket(1, Fighter, 1, knife));
        // Keep the nearer blocker outside the starting .2 m sweep.
        var wall = new Collider { bounds = new Bounds(sacks[0].bounds.center - Vector3.forward * .1f, Vector3.one * .05f) };
        GunRange.Objects = new[] { sacks[0], wall };
        Bus.Inject(Fighter.OwnerClientId, cut);
        Require(UiProbe.FlourStatus == 4, "a different sender, wrong sack or closer obstruction cannot cut");
        AimAtSack(Fighter, sacks[0]);
        Bus.Inject(Fighter.OwnerClientId, cut);
        Bus.Inject(Fighter.OwnerClientId, cut);
        Tick(Time.time + .5f);
        Require(TaskProgress.Flour(Last(Runner).TaskProgress) == 5 && !Game.GoalCompleted(Flour), "a repeated cut adds no sack");
        CheckFlourPage(page, 2, 3);
        AimAtSack(Fighter, sacks[3]);
        Bus.Inject(Fighter.OwnerClientId, KitchenPacket(1, Fighter, 3, knife));
        SettleService();
        Require(TaskProgress.Flour(Last(Runner).TaskProgress) == 13 && Game.GoalCredits.Single() == (Flour, Fighter.OwnerClientId) &&
            TaskScene.HasTargets(Flour, Runner) && TaskScene.Nearest(Flour, Vector3.zero) == null,
            "medium credits the third distinct sack and stops marking the spare");
        AimAtSack(Fighter, sacks[1]);
        Bus.Inject(Fighter.OwnerClientId, KitchenPacket(1, Fighter, 1, knife));
        SettleService();
        Require(TaskProgress.Flour(Last(Runner).TaskProgress) == 13 && Game.GoalCredits.Count == 1,
            "a late cut cannot add the unused fourth sack or score again");
        page.Update();
        Require(page.GoalText == "<s>• 用刀割开面粉袋 3/3</s>" && !screen.GetGoalsText().Contains("面粉袋"),
            "the completed flour task is crossed out on Tab and leaves the todo list");
        knife.Drop(Fighter);
        GunRange.Objects = null;
    }

    private static void CheckNapkinTargets(CandleInteractable candle, PickUpInteractable lighter)
    {
        // The Scout asks once per frame. Sample one second at 120 Hz with the same revealed goal.
        const int frames = 120;
        var origin = candle.transform.position;
        Component Nearest() => TaskScene.Nearest(Napkins, origin);
        bool TracksForSecond(Component target)
        {
            float start = Time.unscaledTime;
            for (int i = 0; i < frames; i++)
            {
                Time.frameCount++;
                Time.unscaledTime = start + i / (float)frames;
                if (Nearest() != target)
                    return false;
            }
            Time.unscaledTime = start + 1;
            return true;
        }

        int queries = CandleInteractable.ColliderQueries, arrays = CandleInteractable.ColliderArrays;
        Require(TracksForSecond(candle), "the nearest lit candle wins");
        queries = CandleInteractable.ColliderQueries - queries;
        arrays = CandleInteractable.ColliderArrays - arrays;
        candle.Hit.enabled = false;
        Require(Nearest() is CandleInteractable other && other != candle, "a disabled collider immediately rules out its candle");
        candle.Hit.enabled = true;

        foreach (var c in TaskScene.Candles)
            c.IsOnVar.Value = false;
        int searches = TaskScene.Searches;
        Require(TracksForSecond(lighter), "the Scout switches to the loose lighter as soon as the last flame goes out");
        searches = TaskScene.Searches - searches;
        // ServiceGoals.ScanDue allows four scene searches per second.
        Require(queries < frames * TaskScene.Candles.Length && arrays == 0 && searches <= 4,
            $"{frames} Scout queries per phase used {queries} collider lookups, {arrays} arrays and {searches} dark scene searches");

        var pickups = TaskScene.Pickups;
        var late = new PickUpInteractable { NetworkObjectId = 4121, ItemId = "lighter" };
        late.transform.position = origin;
        TaskScene.Pickups = pickups.Append(late).ToArray();
        Time.unscaledTime += .25f;
        Require(Nearest() == late, "a nearer lighter arriving after the draw joins the next scan");
        searches = TaskScene.Searches;
        late.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        Require(Nearest() == lighter, "the Scout immediately ignores a carried lighter");
        late.Drop(Fighter);
        Require(Nearest() == late, "a dropped lighter is visible without another search");
        late.transform.position = Vector3.one;
        Require(Nearest() == lighter, "moving a lighter changes the nearest target immediately");
        late.transform.position = origin;
        late.IsSpawned = false;
        TaskScene.Pickups = pickups;
        Require(Nearest() == lighter && searches == TaskScene.Searches, "a despawned lighter is ignored without a new search");
        foreach (var c in TaskScene.Candles)
            c.IsOnVar.Value = true;
    }

    private static void CheckNapkinBurns(CandleInteractable candle, PickUpInteractable lighter, Cloggable[] paper)
    {
        var eye = Runner.FirstPersonCameraPosition;
        eye.forward = Vector3.forward;
        eye.position = Runner.CharacterController.transform.position = new Vector3(0, .5f, 0);
        candle.transform.position = eye.position + Vector3.forward * .4f;
        var first = paper[0].Item;
        // 空手时看所有纸团和亮着的桌烛。叼纸后只看桌烛，队友还能看剩下的纸团。
        var (pickups, candles) = (TaskScene.Pickups, TaskScene.Candles);
        var loosePaper = paper.Select(tag => tag.Item).ToArray();
        TaskScene.Pickups = pickups.Concat(loosePaper).ToArray();
        var lit = candles.Where(c => c.IsOnVar.Value).ToArray();
        Require(TaskScene.HasTargets(Napkins, Runner, lit.Cast<Component>().Concat(loosePaper).ToArray()),
            "every loose paper ball and every lit candle is available");
        first.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Require(TaskScene.HasTargets(Napkins, Runner, lit) &&
            TaskScene.HasTargets(Napkins, Fighter, lit.Cast<Component>().Concat(loosePaper.Skip(1)).ToArray()),
            "the paper carrier sees all lit candles, teammates also see every other loose ball");
        foreach (var c in lit)
            c.IsOnVar.Value = false;
        // 全灭以后只有放在餐桌上的厕纸团点得着。桌上还没有时先去拿纸，不能把人引到地上那团。
        first.Drop(Runner);
        var ready = paper[1];
        var surfaces = Physics.Surfaces;
        // Let the Scout's periodic search come due on the same frame as the outline refresh.
        Time.unscaledTime += .25f;
        int searches = TaskScene.Searches;
        Require(TaskScene.HasTargets(Napkins, Runner, loosePaper),
            "with every candle out and no paper on a table only loose paper is outlined");
        Require(TaskScene.Searches - searches == 1, $"the dark outline uses one scene search even when the Scout is due, got {TaskScene.Searches - searches}");
        ready.Item.transform.position = candle.transform.position;
        ready.Hit.bounds = new Bounds(ready.Item.transform.position, Vector3.one * .1f);
        var top = new Collider { bounds = new Bounds(ready.Item.transform.position - Vector3.up * .1f, Vector3.one * .1f) };
        top.transform.name = "table_round";
        Physics.Surfaces = new[] { top };
        searches = TaskScene.Searches;
        Require(TaskScene.HasTargets(Napkins, Runner, lighter, ready.Item),
            "once paper rests on a table the lighter and that paper are outlined together");
        Require(TaskScene.Searches - searches == 1, "testing the table and finding a lighter share one search");
        Require(TaskScene.Nearest(Napkins, eye.position) == lighter, "the Scout has the original lighter in view");
        // A change of held item can trigger an outline before the next periodic Scout search.
        var previous = TaskScene.Pickups;
        var closer = new PickUpInteractable { NetworkObjectId = 4122, ItemId = "lighter" };
        closer.transform.position = eye.position;
        TaskScene.Pickups = previous.Append(closer).ToArray();
        searches = TaskScene.Searches;
        Require(TaskScene.HasTargets(Napkins, Runner, lighter, closer, ready.Item),
            "the closer lighter joins the original lighter and the paper on the table");
        Require(TaskScene.Nearest(Napkins, eye.position) == closer && TaskScene.Searches - searches == 1,
            "the Scout uses the same fresh lighter without scanning again");
        lighter.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Require(TaskScene.HasTargets(Napkins, Runner, ready.Item),
            "holding a lighter hides every lighter and all paper on the floor");
        var second = paper[2];
        second.Item.transform.position = ready.Item.transform.position + new Vector3(.2f, 0, 0);
        second.Hit.bounds = new Bounds(second.Item.transform.position, ready.Hit.bounds.size);
        top.bounds = new Bounds(top.bounds.center, new Vector3(.6f, .1f, .1f));
        Require(TaskScene.HasTargets(Napkins, Runner, ready.Item, second.Item),
            "both pieces of paper resting on the table can be burned");
        closer.IsSpawned = false;
        TaskScene.Pickups = previous;
        Physics.Surfaces = surfaces;
        Require(TaskScene.HasTargets(Napkins, Runner), "with a lighter in hand and nothing to burn there is no outline");
        lighter.Drop(Runner);
        first.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        foreach (var c in lit)
            c.IsOnVar.Value = true;
        TaskScene.Pickups = pickups;
        UseKitchen(Runner, "烧掉厕纸团（0/5）", candle);
        Tick(Time.time + .5f);
        Require(!Runner.HeldObject && !first.IsSpawned && candle.IsOnVar.Value && candle.RawCredits == 0 &&
            TaskProgress.Napkins(Last(Chef).TaskProgress) == 1 && TaskProgress.Flour(Last(Chef).TaskProgress) == 13,
            "a lit candle consumes one held napkin, preserving its flame and the flour mask");

        lighter.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        var loose = paper[1];
        loose.Item.transform.position = candle.transform.position;
        loose.Hit.bounds = new Bounds(loose.Item.transform.position, Vector3.one * .1f);
        Require(!loose.Item.CanBeInteractedBy(Runner), "the lighter cannot burn paper in midair");
        var table = new Collider { bounds = new Bounds(loose.Item.transform.position - Vector3.up * .1f, Vector3.one * .1f) };
        table.transform.name = "table_round";
        Physics.Surfaces = new[] { table };
        Require(loose.Item.CanBeInteractedBy(Runner), "the painted tabletop supports the paper");

        // The Unfinished Diner disables the original collider and activates a layer 2 child in its place.
        var twin = new GameObject("RatLab · Ghost twin") { layer = 2 }.AddComponent<Collider>();
        twin.bounds = table.bounds;
        table.enabled = false;
        Physics.Surfaces = new[] { table, twin };
        Require(!loose.Item.CanBeInteractedBy(Runner), "an unrelated Ignore Raycast surface is not a table");
        twin.transform.SetParent(table.transform, false);
        Require(loose.Item.CanBeInteractedBy(Runner), "the white tabletop still supports the paper after the swap");
        UseKitchen(Runner, "烧掉厕纸团（1/5）", loose.Item);
        Tick(Time.time + .5f);
        Require(!loose.Item.IsSpawned && Runner.HeldObject == lighter && TaskProgress.Napkins(Last(Chef).TaskProgress) == 2,
            "a lighter burns only the paper resting on a dining table");
        lighter.Drop(Runner);

        for (int i = 2; i < 4; i++)
        {
            paper[i].Item.PickupServerRpc(new(Runner), Runner.OwnerClientId);
            UseKitchen(Runner, $"烧掉厕纸团（{i}/5）", candle);
            SettleService();
        }
        SettleService();
        Require(!Game.GoalCompleted(Napkins) && TaskProgress.Napkins(Last(Chef).TaskProgress) == 4 &&
            PlanElement.GetGoalText(Napkins, true, false).Contains("4/5"), "four burned sheets still leave one on medium");
        var last = paper[4].Item;
        Fighter.CharacterController.transform.position = Fighter.FirstPersonCameraPosition.position = eye.position;
        last.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        var burn = KitchenPacket(2, Fighter, candle.NetworkObjectId, last);
        Bus.Inject(Fighter.OwnerClientId, KitchenPacket(2, Fighter, candle.NetworkObjectId, first));
        Require(last.IsSpawned && Fighter.HeldObject == last, "an old item reference cannot burn the next sheet");
        paper[5].Item.IsSpawned = false;
        Bus.Inject(Fighter.OwnerClientId, burn);
        Require(last.IsSpawned && Fighter.HeldObject == last, "the final burn waits if the spare toilet would run out of paper");
        paper[5].Item.IsSpawned = true;
        Bus.Inject(Fighter.OwnerClientId, burn);
        Bus.Inject(Fighter.OwnerClientId, burn);
        SettleService();
        Require(!last.IsSpawned && !Fighter.HeldObject && paper.Skip(5).All(tag => tag.Item.IsSpawned) && candle.IsOnVar.Value &&
            TaskProgress.Napkins(Last(Runner).TaskProgress) == 5 && Game.GoalCredits.Last() == (Napkins, Fighter.OwnerClientId) &&
            Game.GoalCredits.Count == 2, "the last burn closes the task once and credits the guest");
        Require(TaskScene.HasTargets(Napkins, Runner) && !TaskScene.Nearest(Napkins, eye.position),
            "completion removes all napkin targets even with candles still lit");
    }
}
