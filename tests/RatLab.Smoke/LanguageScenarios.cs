using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckLanguage()
    {
        var locale = SokLoc.instance;
        int sent = Bus.Sent.Count;
        var api = new TextTable(_api.GetType(), "api");
        Require(api["lobby.back"] == "返回模组状态", "the API loads its embedded Simplified Chinese table");
        SokLoc.instance = null;
        Require(api["lobby.back"] == "Back to mod status", "the API falls back to English before the game language is available");
        SokLoc.instance = locale;
        locale.CurrentLanguage = "unsupported";
        Require(api["lobby.back"] == "Back to mod status", "unknown language names use the English column");
        locale.CurrentLanguage = "Chinese (Traditional)";
        Require(api["lobby.back"] != "Back to mod status", "Traditional Chinese uses a Chinese caption even without a dedicated column");
        locale.CurrentLanguage = "English";
        if (_config != null)
        {
            var config = new TextTable(_config.GetType(), "config");
            Require(config["board.title"] == "Mod settings" && config.Format("note.open", "Y").Contains("[ Y ]") &&
                config.Format("note.open", "Y").Contains("F8"), "the lobby shortcut shows both the actual binding and F8");
        }
        if (_qol != null)
        {
            var qol = new TextTable(_qol.GetType(), "qol");
            Require(qol["room.limit"] == "Player limit", "QoL strings load even without Config");
            if (_config != null)
            {
                Require(BoardText["tab.match"] == "Match", "the Match tab follows the active language");
                OpenTab("match");
                Require(!UiProbe.Tabs.Contains("本局") &&
                    UiProbe.Steps.ContainsKey("Player limit") && !UiProbe.Steps.ContainsKey("总人数") &&
                    UiProbe.Toggles["Faster rescue"] && UiProbe.Toggles["Sudoku rescue"] && !UiProbe.Toggles.ContainsKey("数独开笼") &&
                    !Draw("数独开笼"),
                    "changing the game language refreshes QoL controls without changing their values");
            }
        }
        if (_advanced != null)
        {
            var hud = new TextTable(_advanced.GetType(), "hud");
            var names = new TextTable(_advanced.GetType(), "roles");
            var exile = Registered("Exile").Words;
            var scarecrow = Registered("Scarecrow").Words;
            var shepherd = Registered("Shepherd").Words;
            var mole = Registered("Mole").Words;
            var duel = Registered("Gunslinger").Words;
            Require(hud.Format("goals.lock", 15) == "Tasks paused 15s" && mole["mole"] == "Mole" &&
                Registered("Fighter").Words["fighter"] == "Brawler" && Registered("Hunter").Words["hunter"] == "Hunter" &&
                scarecrow["scarecrow"] == "Warden" &&
                scarecrow["scarecrow.card"].Contains("Robot chef") && scarecrow["scarecrow.action"] == "Send robot chef" &&
                Registered("Cloak").Words["cloak"] == "Phantom" && shepherd["shepherd"] == "Shepherd" &&
                duel["gunslinger"] == "Gunslinger" && exile["exile"] == "Exiler",
                "the advanced assembly embeds both its HUD and role names");
            var intro = new TextTable(_advanced.GetType(), "intro");
            Require(exile["exile.card"].Contains("Banish") && exile["exile.action"] == "Hold to banish" &&
                exile["exile.use"].Contains("{key}"),
                "English uses the current Exiler binding");
            Require(duel["gunslinger.card"].Contains("Recall") && duel["gunslinger.recall-action"] == "Recall gun" &&
                duel["gunslinger.card"].Contains("bullets") && duel["gunslinger.recall"].Contains("{recall-cooldown}s") &&
                duel["gunslinger.recall-held"].Contains("in use") && duel["gunslinger.recall-held"].Contains("later") &&
                duel["gunslinger.use"].Contains("{key}") && duel["gunslinger.use"].Contains("recall") &&
                duel["gunslinger.tip"].Contains("{Interact_LMB}") &&
                duel.Format("gunslinger.active", 16, 5).Contains("5 shots left") &&
                duel.Format("gunslinger.timeout", 3).Contains("Stunned for 3s") &&
                duel.Format("gunslinger.empty", 3).Contains("Stunned for 3s") &&
                duel.Format("gunslinger.escape", 2.6).Contains("stunned for 2.6s") && duel.Format("gunslinger.win", 2).Contains("2 bullets") &&
                duel.Format("gunslinger.hit", 2).Contains("2 bullets"),
                "English describes the two bindings, the remaining duel shots, the stun and the real reward");
            Require(hud["round.mole"].Contains("Win with the chef") && hud["round.released"].Contains("rat team") &&
                shepherd["shepherd.vacant"].Contains("recruit another") && hud["round.recruited"].Contains("Mole recruited") &&
                hud["shepherd.down"].Contains("cooldown carries over") && shepherd["shepherd.recruit"] == "Recruit",
                "English tells the chef that another recruit inherits the report cooldown");
            Require(hud.Format("hunt.warning", 6).Contains("6s") && hud["hunt.drain"].Contains("Sprinting"),
                "English says when the hunt ends and that sprinting costs more");
            CheckRoleIntros(intro, hud, chinese: false);
            Require(Registered("Hunter").Words["hunter.analyze-action"] == "Analyze track" &&
                Registered("Trickster").Words["trickster.use"].Contains("{key}") &&
                Registered("Scout").Words["scout.use"].Contains("nearest task"),
                "English names track analysis, the decoy key and the scout's scan");
            var echo = Registered("Listen").Words;
            float warning = Skill("listen.warning").DefaultValue / 10f;
            float scan = Skill("listen.scan").DefaultValue / 10f;
            Require(echo["listen"] == "Echo" && echo["listen.card"].Contains("footsteps") && echo["listen.action"] == "Strike pot" &&
                hud["listen.warn-rat"].Contains("about to listen") &&
                hud["listen.rat"].Contains("Stay still"),
                "English distinguishes safe movement, listening and an exposed rat");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(exile["exile"] == "放逐者" && exile["exile.card"].Contains("空手") &&
                exile["exile.use"].Contains("{key}") &&
                exile["exile.action"] == "按住瞄准放逐",
                "the same Exiler controls follow the language change");
            Require(duel["gunslinger"] == "枪手" && duel["gunslinger.card"].Contains("召回") &&
                duel["gunslinger.card"].Contains("普通子弹") && duel["gunslinger.recall-held"].Contains("放下才能召回") &&
                duel["gunslinger.recall-action"] == "召回枪" && duel["gunslinger.recall"].Contains("{recall-cooldown} 秒") &&
                duel["gunslinger.use"].Contains("{key}") && duel["gunslinger.use"].Contains("空手") &&
                duel.Format("gunslinger.active", 16, 5).Contains("剩 5 发") && duel.Format("gunslinger.win", 2).Contains("2 发子弹") &&
                duel.Format("gunslinger.hit", 2).Contains("2 发子弹") &&
                duel.Format("gunslinger.escape", 3).Contains("厨师掉了枪，晕 3 秒") &&
                duel.Format("gunslinger.empty", 3).Contains("晕 3 秒") &&
                duel.Format("gunslinger.timeout", 2.6).Contains("晕 2.6 秒") && hud["duel.miss"].Contains("可再试"),
                "the same Chinese entries distinguish a missed challenge, running out of time and winning ammunition");
            Require(hud.Format("goals.lock", 1) == "任务暂停 1 秒",
                "the task countdown uses the local language and remaining seconds");
            Require(hud.Format("hunt.warning", 6).Contains("还剩 6 秒") && hud["hunt.drain"].Contains("体力"),
                "Chinese hunt captions say when it ends and that sprinting costs more");
            CheckRoleIntros(intro, hud, chinese: true);
            Require(Registered("Hunter").Words["hunter.analyze-action"] == "分析脚印" &&
                Registered("Trickster").Words["trickster.use"].Contains("{key}") &&
                Registered("Scout").Words["scout.use"].Contains("最近的任务"),
                "the Chinese lesson names track analysis, the decoy key and the scout's scan");
            Require(echo["listen"] == "循声者" && echo["listen.card"].Contains("敲锅") && echo["listen.action"] == "敲锅" &&
                hud["listen.warn-rat"].Contains("厨师要听了") &&
                hud["listen.rat"].Contains("别动"),
                "the Chinese warning, quiet period and detection notice give distinct instructions");
            Require(hud["round.mole"].Contains("和厨师一起赢") && hud["round.released"].Contains("回到鼠队") &&
                shepherd["shepherd.vacant"].Contains("可再策反") && hud["round.recruited"].Contains("策反成功") &&
                hud["shepherd.down"].Contains("报点冷却不重置") && shepherd["shepherd.recruit"] == "策反",
                "the same notices follow a language change without exposing the replacement's name");
            locale.CurrentLanguage = "English";
            var traps = new TextTable(_advanced.GetType(), "traps");
            var tasks = new TextTable(_advanced.GetType(), "tasks");
            var alerts = new TextTable(_advanced.GetType(), "service-alerts");
            string Toilet(string key, int male, int female) => tasks.Format("toilets." + key, male, female, TaskProgress.PerToilet);
            Require(traps["release"] == "Treat injury" && Toilet("goal", 4, 4) == "Clog both toilets with paper balls, male 4/4, female 4/4" &&
                tasks.Format("ovens.goal", 2).Contains("2/2") && tasks["doors.ready"].Contains("2/2"),
                "trap prompts, live task captions and the archived door text load without Config");
            Require(tasks["ovens.goal"].Contains("microwaves at once") && tasks["ovens.start-storage"].Contains("Storage") &&
                Toilet("female", 4, 2) == "Clog female toilet with paper balls 2/4" &&
                Toilet("male", 3, 4) == "Clog male toilet with paper balls 3/4" && tasks["doors.short"].Contains("kitchen doors"),
                "English task captions name the action and destination without relying on a location suffix");
            Require(Toilet("goal", 2, 1) == "Clog both toilets with paper balls, male 2/4, female 1/4" &&
                alerts.Format("ratlab.toilet.male", 2, 1, TaskProgress.PerToilet) == "Paper ball in the male toilet (2/4)",
                "English task captions and a delivery notice keep the two paper counts in order");
            Require(tasks["doors.plan"].Contains("same two kitchen doors ajar for 8s") &&
                tasks["doors.short"].Contains("ajar for 8s") && tasks.Format("doors.hold", 7.9f).Contains("7.9s") &&
                tasks["doors.ready"].Contains("8s") && tasks.Format("doors.complete", "Ada").Contains("for 8s"),
                "the English door plan, countdown and completion refer to the same eight-second hold");
            Require(tasks.Format("pour.plan", 85, 100, 5).Contains("Close all at 85–100") &&
                tasks.Format("pour.close", 98, 2).Contains("2 left · 98 marks") &&
                tasks.Format("pour.rescue", 103, 15).Contains("up to 15 marks") &&
                tasks["pour.spilled"].Contains("start again") && tasks.Format("pour.complete", "Ada").Contains("Ada"),
                "English bar instructions distinguish a last chance to drink from a spill");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(tasks["ovens.goal"].Contains("两台微波炉同时运转") && tasks["ovens.start-storage"] == "打开储藏室的微波炉 1/2" &&
                tasks["ovens.start-kitchen"] == "打开厨房的微波炉 1/2" && Toilet("female", 4, 2) == "用厕纸团堵住女厕马桶 2/4" &&
                Toilet("male", 3, 4) == "用厕纸团堵住男厕马桶 3/4" && tasks["doors.short"].Contains("厨房门留缝 8 秒"),
                "Chinese task captions give the next action even on the scout marker");
            Require(Toilet("goal", 2, 1) == "用厕纸团堵住男女厕马桶 男 2/4 女 1/4" &&
                alerts.Format("ratlab.toilet.female", 2, 1, TaskProgress.PerToilet) == "女厕马桶里有厕纸团（1/4）",
                "Chinese task captions and a delivery notice keep the two paper counts in order");
            Require(tasks["doors.plan"].Contains("连续留缝 8 秒") && tasks["doors.plan"].Contains("换门重计") &&
                tasks.Format("doors.hold", .1f).Contains("0.1 秒") &&
                tasks["doors.ready"].Contains("8 秒") && tasks.Format("doors.complete", "小米").Contains("8 秒"),
                "Chinese captions identify the same pair and show the last tenth before settlement");
            Require(tasks.Format("pour.short", 85, 100).Contains("85～100 格全关") &&
                tasks.Format("pour.watch", 62, 3, 85, 100) == "开着 3 个酒头 · 62 格，85～100 格全关" &&
                tasks.Format("pour.close", 85, 1).Contains("还剩 1 个 · 85 格") &&
                tasks.Format("pour.leak", 67, 2, 5).Contains("2 秒后每秒漏 5 格") &&
                tasks.Format("pour.rescue", 115, 15).Contains("最多减 15 格") && tasks["pour.spilled"].Contains("关完酒头再接"),
                "Chinese bar instructions distinguish closing, leaking, drinking and restarting");
            locale.CurrentLanguage = "English";
            if (_config != null)
                CheckTranslatedPages(locale, new TextTable(_advanced.GetType(), "settings"));
        }
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(api["lobby.back"] == "返回模组状态" && Bus.Sent.Count == sent,
            "restoring the language reloads the original captions without network traffic");
    }

    private static void CheckTaskHints()
    {
        var options = new[] { "Enabled", "Tasks", "ExpandedGoals", "GoalPaper", "ShuffleGoals" }.Select(MatchOption).ToArray();
        var saved = options.Select(option => option.Value).ToArray();
        var scene = (Game.GoalDifficultyVar.Value, SokLoc.instance.CurrentLanguage, TaskScene.RoomName, TaskScene.Alternate);
        var copy = new TextTable(_advanced.GetType(), "tasks");
        try
        {
            SeatPlayers(3, 3);
            Game.GoalDifficultyVar.Value = GoalDifficulty.Medium;
            MatchOption("Enabled").Value = MatchOption("ShuffleGoals").Value = false;
            MatchOption("Tasks").Value = MatchOption("ExpandedGoals").Value = true;
            var shelf = TaskScene.Props[PaperRackName] = new GameObject(PaperRackName);
            for (int i = 0; i < 4; i++)
            {
                string name = i == 0 ? "flour_sack" : $"flour_sack ({i})";
                TaskScene.Props[name] = new GameObject(name);
                TaskScene.Props[name].AddComponent<Collider>();
            }

            // Keep the physical dispenser in both rounds. Only the host setting changes.
            foreach (bool enabled in new[] { false, true })
            {
                MatchOption("GoalPaper").Value = enabled;
                BeginServiceRound(Toilets, Napkins, GameGoal.RingBell, GameGoal.PlayTape);
                var rack = (Interactable)shelf.Parts.Single();
                Require(rack.CanBeInteractedBy(Runner) == enabled && !Game.ChosenGoalsContains(Paper),
                    "the dispenser setting controls free paper even without the towel task");
                MatchOption("GoalPaper").Value = !enabled;
                foreach (string language in new[] { "English", "Chinese (Simplified)" })
                {
                    SokLoc.instance.CurrentLanguage = language;
                    CheckTaskCaptions(copy, enabled);
                }
                Game.SetGoals(Toilets, Napkins, GameGoal.RingBell);
                TaskScene.Alternate = (goal, room) => goal == Paper && room == Location.RestRoom ? "West restroom" : null;
                CheckPaperSources(copy, enabled ? "West restroom" : "RestRoom");
                var savedCandles = TaskScene.Candles;
                var lit = StockCandle(4100, true);
                lit.IsOnVar.Value = true;
                TaskScene.Candles = new[] { lit };
                var sources = TaskScene.Targets(Napkins, Runner);
                TaskScene.Candles = savedCandles;
                Require(sources.Contains(lit) && sources.Contains(rack) == enabled &&
                    TaskScene.Nearest(Paper, Vector3.zero) == null,
                    "when the burn card sends a rat to a moved paper dispenser, outline it without revealing the pull task");
                if (!enabled)
                {
                    TaskScene.Alternate = null;
                    continue;
                }

                var page = new PlanElement { MyGoal = Napkins };
                var toilets = new PlanElement { MyGoal = Toilets };
                page.Update();
                toilets.Update();
                Require(page.GoalText.Contains("\n<i>厕纸团位置：West restroom</i>"), "a moved paper supply appears on the burning card");
                rack.enabled = false;
                page.Update();
                toilets.Update();
                Require(page.Updates == 2 && page.GoalText.Contains("\n<i>厕纸团位置：RestRoom</i>") && !page.GoalText.Contains("West restroom"),
                    "a missing dispenser switches to the original supply without a change in burn progress");
                Require(toilets.Updates == 1, "the supplied toilet task ignores changes to the spare dispenser");
                rack.enabled = true;
                page.Update();
                Require(page.Updates == 3 && page.GoalText.Contains("\n<i>厕纸团位置：West restroom</i>"),
                    "a usable dispenser restores its current room");
                Game.SetGoals(Ovens, GameGoal.RingBell, GameGoal.PlayTape);
                Game.SettleGoals(Ovens);
                Require(PlanElement.GetGoalText(Ovens) == "• " + copy.Format("ovens.goal", 2), "a completed oven card stays at 2/2 under the strike-through");
                Game.SetGoals(Toilets, Napkins, GameGoal.RingBell);
                Game.SettleGoals(Toilets, Napkins);
                Require(Game.GoalCompleted(Toilets) && !PlanElement.GetGoalText(Toilets).Contains("<i>") &&
                    Game.GoalCompleted(Napkins) && PlanElement.GetGoalText(Napkins) == "• " + copy.Format("napkins.goal", 5, 5),
                    "completed cards never send the player looking for paper");
            }

            Game.SetGoals(Flour, Paper, GameGoal.RingBell);
            var snapshot = Snapshot(Fighter);
            TaskScene.Alternate = (goal, room) => goal == Flour && room == Location.Kitchen ? "Packing room" :
                goal == Paper && room == Location.RestRoom ? "West restroom" : null;
            // Each replay starts at zero. Removing equal numbers of bags on opposite sides leaves different rooms.
            foreach (int mask in new[] { 0b0011, 0b1100 })
                AsGuest(Fighter, messages =>
                {
                    var page = OpenFlourPage();
                    CheckFlourPage(page, 0, 3, shelf: "Packing room");
                    var next = (byte[])snapshot.Clone();
                    int progress = TaskProgress.PackMatch(0, 0, mask, 0, 3);
                    System.BitConverter.GetBytes(progress).CopyTo(next, At<TaskFrame>(nameof(TaskFrame.TaskProgress)));
                    messages.Inject(0, next);
                    Location remaining = mask == 0b0011 ? Location.Kitchen : Location.StorageRoom;
                    Require(TaskScene.ReceivedProgress() == progress, $"the guest receives sack mask {mask}");
                    CheckFlourPage(page, 2, 3, remaining, shelf: "Packing room");
                    string pull = "• " + copy.Format("paper.goal", 3, PaperTaskRules.Pulls);
                    Require(PlanElement.GetGoalText(Paper) == pull && Paper.GetGoalLocation() == Location.RestRoom &&
                        PlanElement.GetGoalText(Paper, true, true) == pull + " <size=70%>(West restroom)</size>" &&
                        PlanElement.GetGoalText(Paper, true, false) == pull,
                        "the dispenser leaves the card location to Rooms and puts its actual room only on the short list");
                    Game.SetGoals(Toilets, Napkins, GameGoal.RingBell);
                    CheckPaperSources(copy, "West restroom");
                    Game.SetGoals(Ovens, GameGoal.RingBell, GameGoal.PlayTape);
                    int restart = TaskProgress.PackMatch(9, 0, 0, 0, 0);
                    System.BitConverter.GetBytes(restart).CopyTo(next, At<TaskFrame>(nameof(TaskFrame.TaskProgress)));
                    messages.Inject(0, next);
                    Require(PlanElement.GetGoalText(Ovens).Contains(copy["ovens.rooms"]) &&
                        PlanElement.GetGoalText(Ovens, true, false) == "• " + copy["ovens.restart"] &&
                        PlanElement.GetGoalText(Ovens, true, true).Contains(copy.Format("layout.pair", "Kitchen", "StorageRoom")),
                        "a restart names both oven rooms without lengthening the scout marker");
                    Game.SetGoals(Flour, Paper, GameGoal.RingBell);
                }, snapshot);
        }
        finally
        {
            EnterLobby(Time.time + 1);
            Game.SetGoals();
            TaskScene.ClearProps();
            (Game.GoalDifficultyVar.Value, SokLoc.instance.CurrentLanguage, TaskScene.RoomName, TaskScene.Alternate) = scene;
            for (int i = 0; i < options.Length; i++)
                options[i].Value = saved[i];
        }
    }

    private static void CheckPaperSources(TextTable copy, string source)
    {
        string clue = SokLoc.instance.CurrentLanguage == "English" ? "Paper balls: " + source : "厕纸团位置：" + source;
        void Check(GameGoal goal, string title, Location destination, string extra)
        {
            Require(PlanElement.GetGoalText(goal) == title + extra &&
                PlanElement.GetGoalText(goal, true, false) == title &&
                PlanElement.GetGoalText(goal, true, true) == $"{title} <size=70%>({destination})</size>",
                $"{goal} keeps only the necessary source on Tab and the destination on the list, got {PlanElement.GetGoalText(goal)}");
        }

        Check(Toilets, "• " + copy.Format("toilets.goal", 0, 0, TaskProgress.PerToilet), Location.RestRoom, "");
        Check(Napkins, "• " + copy.Format("napkins.goal", 0, 5), Location.MainRestaurant, $"\n<i>{clue}</i>");
    }

    private static void CheckTaskCaptions(TextTable copy, bool enabled)
    {
        Game.SetGoals(Toilets, Napkins, Flour, Paper);
        CheckPaperSources(copy, "RestRoom");
        Require(!PlanElement.GetGoalText(Flour).Contains("<i>") && !PlanElement.GetGoalText(Flour, true, true).Contains("("),
            "hidden cards leak no locations");
        if (!enabled)
            return;

        Game.SetGoals(GameGoal.RingBell, Paper, Flour, GameGoal.PlayTape);
        var page = OpenFlourPage();
        page.Update();
        string list = GameCanvas.instance.GetScreen<GameScreen>().GetGoalsText();
        Require(page.GoalText == "•  ???" && !list.Contains("面粉袋") && !list.Contains("flour") &&
            !list.Contains(((int)Flour).ToString()), "an unrevealed flour task stays out of the todo list and hidden on Tab");
        Game.SettleGoals(GameGoal.RingBell);
        CheckFlourPage(page, 0, 3);
        Game.SetGoals(Relight, Ovens, Heist);
        // 第一步还用不到打火机，熄够以后才写它在哪。
        Require(PlanElement.GetGoalText(Relight) == "• " + copy.Format("relight.goal", 0, 4),
            "the lighter stays off the card until candles need relighting");
        Require(PlanElement.GetGoalText(Ovens).Contains(copy.Format("ovens.goal", 0) + "\n<i>" + copy["ovens.rooms"]) &&
            PlanElement.GetGoalText(Ovens, true, true).Contains("(" + copy.Format("layout.pair", "Kitchen", "StorageRoom") + ")") &&
            PlanElement.GetGoalText(Ovens, true, false) == "• " + copy.Format("ovens.goal", 0),
            "both ovens keep their short-list rooms and compact scout marker");
        Game.SetGoals(Heist, GameGoal.PlayTape, GameGoal.RingBell);
        Require(PlanElement.GetGoalText(Heist).Contains(copy.Format("heist.places", "BackOffice", "MainRestaurant")) &&
            PlanElement.GetGoalText(Heist, true, true).Contains("(" + copy.Format("layout.pair", "BackOffice", "MainRestaurant") + ")") &&
            PlanElement.GetGoalText(Heist, true, false) == "• " + copy.Format("heist.goal", 0),
            "the heist keeps its original two starts outside the scout marker");
    }

    private static void CheckRoleIntros(TextTable intro, TextTable hud, bool chinese)
    {
        var tarot = new TextTable(_advanced.GetType(), "tarot");
        // The HUD stacks the player, the partner and the effect. Read top to bottom they must form one sentence.
        string Card(string card, string link = null)
        {
            string line = "Mika " + (link == null ? "" : tarot.Format(link, "Lou") + " ") + tarot[card + ".effect"];
            return chinese ? line.Replace(" ", "") : line;
        }
        Require(Card("sun") == (chinese ? "Mika饱食度回满了" : "Mika filled up.") &&
            Card("angel") == (chinese ? "Mika复活了" : "Mika came back to life.") &&
            Card("magician", "partner.and") == (chinese ? "Mika和Lou交换了位置" : "Mika and Lou swapped places.") &&
            Card("star", "partner.beside") == (chinese ? "Mika到Lou身旁现身了" : "Mika went to Lou in a flash.") &&
            Card("lovers", "partner.and") == (chinese ? "Mika和Lou现在一样饱" : "Mika and Lou are equally full."),
            "a card's lines read as one sentence that says who it affected");
        foreach (var card in new[] { "sun", "moon", "tower", "hangedman", "death", "devil", "world", "magician", "star", "hierophant", "angel" })
            Require(!tarot[card + ".effect"].Contains("{"), $"{card} leaves the player's name to its own line");
        Require(tarot["target.you"] == (chinese ? "你" : "You") && tarot["partner.you"] == (chinese ? "你" : "you") &&
            tarot["caster.you"] == (chinese ? "由你抽的" : "Drawn by you") &&
            tarot.Format("caster.by", "Mika") == (chinese ? "由 Mika 抽的" : "Drawn by Mika"),
            "the viewer is always addressed as you");
        Require(tarot["lovers.name"] == (chinese ? "恋人" : "The Lovers") &&
            tarot["lovers.split"] == (chinese ? "恋人 · 平分饱食度" : "The Lovers · Split Fullness"),
            "the ordinary Lovers face and the confirmed split have distinct titles");
        Require(tarot.Format("lovers.gain", 12) == (chinese ? "平分后你多了 12 点" : "shared Fullness. You gained 12.") &&
            tarot.Format("lovers.give", 12) == (chinese ? "平分后你少了 12 点" : "shared Fullness. You lost 12."),
            "both personal captions tell the viewer their own unsigned change");
        void CheckLine(string key)
        {
            string line = intro.Format(key, "[Skill]", "[Use]", 17, 4);
            Require(!string.IsNullOrWhiteSpace(line) && line.Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese,
                $"the current language supplies an opening instruction for {key}");
        }

        void CheckPair(string key)
        {
            CheckLine(key);
            CheckLine(key + ".tip");
        }

        foreach (var job in JobDraw.Roles)
            if (job != Job.Wildcard && Registered(job.ToString()) == null)
                CheckPair("job." + job.ToString().ToLowerInvariant());
        foreach (var style in JobDraw.Styles)
            if (Registered(style.ToString()) == null)
                CheckPair("style." + style.ToString().ToLowerInvariant());
        foreach (var role in RatLab.API.Roles.All)
        {
            var lines = role.Passive ? new[] { ".use" } : new[] { ".use", ".tip" };
            Require(lines.All(line => role.Words[role.Name + line].Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese),
                $"the current language supplies the opening instructions of the registered {role.Name}");
        }
        CheckPair("job.none");
        Require(new[] { 2, 4, 6 }.All(rate => hud.Format("cage.hunger", rate).Contains("×" + rate)),
            "the caged rat reads the hunger multiplier of this stay");
        var medium = Registered("Medium").Words;
        Require(medium["medium.use"].Contains(chinese ? "紫色" : "purple") &&
            medium["medium.tip"].Contains(chinese ? "青绿" : "teal") &&
            medium["medium.far"].Contains("{distance}"),
            "the Medium can distinguish their purple body from eligible teal corpses");
        Require(medium["medium.last-action"] == (chinese ? "借尸还魂" : "Second life") &&
            medium["medium.seek"].Contains(chinese ? "另一只鼠" : "another rat") &&
            medium["medium.rise"].Contains("{key}") &&
            medium["medium.note"].Contains(chinese ? "第一次死" : "first death"),
            "the first-death prompt names the other rat's corpse and the configured return key");
        var puppeteer = Registered("Puppeteer").Words;
        Require(puppeteer["puppeteer.use"].Contains("{key}") &&
            puppeteer["puppeteer.active"].Contains("{target}") && puppeteer["puppeteer.target"].Contains("{target}") &&
            hud["puppet.carried"].Contains(chinese ? "醒来时间不变" : "wake up as usual"),
            "the Puppeteer sees who the disguise is and the carried teammate is told that the wake timing stays");
        Require(hud["cage.name"] == (chinese ? "搬笼子" : "Move cage") &&
            hud["cage.ready"] == (chinese ? "长按空笼" : "Hold on empty cage") &&
            !hud.Contains("cage.cooldown") && !hud.Contains("cage.hands") && !hud.Contains("breath.name") &&
            new[] { "cage.occupied", "cage.open", "cage.busy", "cage.closer", "cage.no-site" }.All(key =>
                hud[key] != key && hud[key].Length > 0 && hud[key].Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese),
            "move-cage bar labels and remaining cage denials use the recipient's language without retired breath or duplicate hints");
        CheckPair("style.none");
        // Wildcard borrows the current skill's action, or job.gap, and supplies its own tip.
        CheckLine("job.gap");

        var duel = Registered("Gunslinger").Words;
        string use = duel["gunslinger.use"];
        Require(use.Contains("{key}") && !use.Contains("{Interact_LMB}"),
            "the Gunslinger's opening line names the skill key and leaves the shot for the duel");
        var exile = Registered("Exile").Words;
        string ring = chinese ? "圈" : "ring";
        Require(use.Contains(chinese ? "按住 {key}" : "hold {key}") &&
            duel.Format("gunslinger.shoot", "[Fire]").Contains(chinese ? "对准鼠按 [Fire]" : "Aim at the rat and press [Fire]"),
            "the Gunslinger is told to hold and release, and actual shooting still asks for the crosshair on the rat");
        Require(exile["exile.use"].Contains(ring),
            "the Exiler drops a ring instead of picking a rat");
        Require(exile["exile.failed"] == (chinese ? "闯关失败，鼠已回场" : "The rat failed the trial and is back.") &&
            hud.Format("orders.card-mistakes", 1, 3, 13).Contains("13%"),
            "the Exiler sees the failed trial notice and the rat sees what a miss costs");
        var glider = Registered("Glider").Words;
        Require(glider["glider.use"].Contains("{Jump}") && glider["glider.tip"].Contains("{Jump}"),
            "the Glider's lesson names Jump");
        var wisp = Registered("Wisp").Words;
        Require(wisp["wisp.use"].Contains("{Prone}") &&
            wisp["wisp.quiet"].Contains("{Prone}"),
            "Wisp learns the quiet step key and how to leave it");
        var cloak = Registered("Cloak").Words;
        var echo = Registered("Listen").Words;
        Require(cloak["cloak.exit-hint"].Contains("{Interact_Use}") &&
            echo["listen.follow"].Contains(chinese ? "{root} 秒" : "{root}s") &&
            echo["listen.follow"].Contains(chinese ? "+{extra-cd} 秒" : "+{extra-cd}s"),
            "root time and extra cooldown use the supplied values");
        var shepherdWords = Registered("Shepherd").Words;
        var moleWords = Registered("Mole").Words;
        Require(shepherdWords["shepherd.release"].Contains("{Interact_Use}") &&
            shepherdWords["shepherd.ready"].Contains("{key}"),
            "Shepherd prompts name the release and skill bindings in the current language");
        string jumpWindow = chinese ? "4.7 秒" : "4.7s";
        Require(hud.Format("shepherd.callout-ready", "RT") == (chinese ? "按 RT 传送" : "Press RT to teleport"),
            "the Shepherd callout uses the device binding");
        Require(!shepherdWords.Contains("shepherd.nearest") && !shepherdWords.Contains("shepherd.jump") &&
            !shepherdWords.Contains("shepherd.replace-mole") && !shepherdWords.Contains("shepherd.hungry") &&
            !shepherdWords.Contains("shepherd.jump-cost") &&
            !shepherdWords.Contains("shepherd.food") && !moleWords.Contains("mole.mark"),
            "removed Shepherd and Mole copy keys do not stay in the language tables");
        Require(moleWords["mole.hungry"].Contains("50%") && moleWords["mole.cost"].Contains("50%") &&
            moleWords["mole.empty"] == (chinese ? "已报出你的位置" : "Pinged your location."),
            "the mole knows the report threshold and gets a personal location notice for an empty view");
        var teleport = shepherdWords["shepherd.tip"];
        Require(teleport.Contains("{key}") &&
            shepherdWords["shepherd.window"].Contains("{swap}") &&
            hud.Format("meter.remaining", 4.7).Contains(jumpWindow) &&
            moleWords.Format("mole.reported", 2) == (chinese ? "报了 2 只" : "Pinged 2"),
            "the Shepherd's lesson and Mole HUD agree on the window and the deduplicated report count");
        Require(hud.Format("shepherd.callout-ready", "[Skill]").Contains(chinese ? "传送" : "teleport") &&
            teleport.Contains(chinese ? "不能带着鼠" : "can't bring a rat") &&
            shepherdWords["shepherd.jumped"].Contains(chinese ? "已传送" : "Teleported") &&
            shepherdWords["shepherd.blocked"].Contains(chinese ? "重试" : "Try again"),
            "the chef can retry a blocked landing and cannot bring a rat along");
        var gambler = Registered("Gambler").Words;
        Require(gambler["gambler"] == (chinese ? "赌徒" : "Gambler") &&
            gambler["gambler.card"] == (chinese ? "揭碗后亲手抓鼠" : "Lift a bowl, then grab the rat") &&
            gambler["gambler.action"] == (chinese ? "按住看圈猜碗" : "Hold to cast") &&
            gambler["gambler.use"].Contains("{key}") && gambler["gambler.use"].Contains("{range}") &&
            gambler["gambler.tip"].Contains("{Interact_Use}") && gambler["gambler.tip"].Contains("{time}"),
            "the Gambler copy keeps the card, range and two separate uses with their deadlines");
        var hunter = Registered("Hunter").Words;
        Require(hunter["hunter.use"].Contains("{key}") && hunter["hunter.use"].Contains("{time}") &&
            !hunter["hunter.use"].Contains("{Interact_Use}") &&
            hunter["hunter.tip"].Contains("{Interact_Use}") && !hunter["hunter.tip"].Contains("{key}"),
            "the Hunter starts with the skill binding, then uses a nearby track with the interact binding");
        var scarecrow = Registered("Scarecrow").Words;
        var warden = scarecrow["scarecrow.use"];
        var handoff = scarecrow["scarecrow.tip"];
        Require(warden.Contains("{key}") && warden.Contains(chinese ? "机器厨师" : "robot chef") &&
            handoff.Contains("{Interact_Use}") && handoff.Contains("{key}") &&
            hud.Format("sentry.take", "[Use]").Contains("[Use]") &&
            hud["sentry.held"].Contains(chinese ? "抓住" : "caught") &&
            hud["sentry.chasing"].Contains(chinese ? "机器厨师" : "robot chef") &&
            hud["sentry.hands"].Contains(chinese ? "空出手" : "Free your hands") &&
            hud["hunt.silent"].Contains(chinese ? "听不见厨师" : "can't hear the chef"),
            "the Warden can take the rat by hand or return to the robot, and a silent hunt is explicit");
        var fighter = Registered("Fighter").Words;
        Require(Registered("Wildcard").Words["wildcard.use"].Contains(chinese ? "{rotation} 秒" : "{rotation}s") &&
            fighter["fighter.use"].Contains("{key}") && fighter["fighter.use"].Contains("{stamina}") &&
            fighter["fighter.tip"].Contains("{key}") && fighter["fighter.tip"].Contains("{escape}"),
            "Wildcards and Brawlers use the current rules");
        CheckEscapeCopy(intro, hud, chinese);
    }

    private static void CheckEscapeCopy(TextTable intro, TextTable hud, bool chinese)
    {
        foreach (string key in new[] { "G", "D-Pad Right" })
        {
            string twice = chinese ? $"连按两次 {key} 挣扎" : $"{key} twice to struggle";
            Require(intro.Format("job.none.tip", key).Contains(twice) && hud.Format("struggle.tug", key).Contains(twice) &&
                hud.Format("struggle.escape", key).Contains(key),
                "the lesson and the held hints name the actual key on either binding");
        }
        var magician = Registered("Magician").Words;
        Require(magician["magician.held"].Contains("{key}") && magician["magician.held"].Contains("{cost}%") &&
            magician["magician.use"].Contains("{key}") && magician["magician.use"].Contains("{cost}%"),
            "a magician reads the swap key and its cost, held or free");
        Require(hud["binding.taunt-missing"].Contains(chinese ? "绑定挑衅键" : "Taunt is unbound") &&
            hud.Format("struggle.tug", hud["binding.taunt"]).Contains(chinese ? "两次 挑衅键" : "Taunt twice"),
            "unbound and oversized taunt bindings have distinct localized fallbacks");
        var settings = new TextTable(_advanced.GetType(), "settings");
        var medium = Registered("Medium").Words;
        Require(medium["medium.use"].Contains("{key}") && medium["medium.tip"].Contains("{key}") &&
            medium["medium.rest"].Contains(chinese ? "回充等待" : "refill delay"),
            "the spirit lesson names the skill key and the settings name the refill delay");
        Require(hud.Format("meter.recharge", 6).Contains(chinese ? "6 秒后回充" : "Recharges in 6s") &&
            hud["meter.recharging"].Contains(chinese ? "回充中" : "Recharging"),
            "a usable reserve only says when it refills");
        Require(hud.Format("meter.wait", 3).Contains(chinese ? "还要 3 秒可用" : "Ready in 3s"),
            "an insufficient reserve distinguishes the delay from the time left until activation");
        var puppeteer = Registered("Puppeteer").Words;
        Require(puppeteer["puppeteer.note"].Contains(chinese ? "2 秒" : "2s") &&
            hud["puppet.caught"].Contains(chinese ? "替身被抓" : "caught your stand-in"),
            "the note explains the escape boost");
    }

    private static void CheckTranslatedPages(SokLoc locale, TextTable settings)
    {
        var scout = Registered("Scout").Words;
        var wisp = Registered("Wisp").Words;
        var wildcard = Registered("Wildcard").Words;
        var exile = Registered("Exile").Words;
        Draw();
        Require(UiProbe.Tabs.SequenceEqual(new[] { "Match", "Rats", "Chef", "Tasks", "Players" }) &&
            !UiProbe.Tabs.Contains("本局"),
            "the board tabs switch languages without reopening settings");
        OpenTab("match");
        Require(UiProbe.Toggles["Versus roles"] && UiProbe.Toggles["Task variants"] &&
            UiProbe.Toggles["Roles for all"] && UiProbe.Toggles["Traps & injuries"] &&
            UiProbe.Toggles["Poisoned bait alert"] && UiProbe.Toggles["Quick poisoning"] &&
            UiProbe.Toggles["Cage timing check"] && UiProbe.Toggles["Cage hunger multiplier"] &&
            UiProbe.Toggles["Poison traps"] && !UiProbe.Steps.ContainsKey("Skilled rat cap") &&
            UiProbe.Steps["Trap poison (s)"] == 45 &&
            !Draw("Enable Advanced Versus") && !Draw("职业对抗") && !Draw("任务异化") &&
            !UiProbe.Toggles.ContainsKey("Mixed math puzzles"),
            "the English Match sheet exposes both masters, cage checks and harm controls without a manual cap");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Tab == "本局" && UiProbe.Toggles["开笼时机判定"] && !UiProbe.Toggles.ContainsKey("Cage timing check") &&
            UiProbe.Toggles["快速下药"] && UiProbe.Toggles["毒饵警报"] &&
            !Draw("Cage timing check") && !Draw("Quick poisoning"),
            "cage timing and poison switches follow the language without changing the saved preset");
        locale.CurrentLanguage = "English";
        Draw();
        OpenTab("rats");
        Require(!UiProbe.Toggles.ContainsKey("Versus roles") && UiProbe.Toggles["Puppeteer"] &&
            UiProbe.Toggles["Brawler"] && UiProbe.Toggles["Wildcard"] && UiProbe.Toggles["Wisp"] &&
            UiProbe.Toggles["Tarot Reader"] && UiProbe.Toggles.Count == 11 &&
            !Draw("傀儡师") && !Draw("傀儡师 ›") &&
            Draw("Puppeteer") && !JobSwitch(Job.Puppeteer).Value,
            "English rat list ignores stale Chinese role and detail clicks");
        Pick("Scout");
        Require(UiProbe.Notes.Contains(scout["scout.note"]) && UiProbe.Steps.Count == 3 &&
            UiProbe.Steps["Scan refill delay (s)"] == 6 && UiProbe.Steps[scout["scout.refill"]] == 6,
            "the Scout pane separates the six-second delay and six-second refill rate");
        Pick("Medium");
        var medium = Registered("Medium").Words;
        Require(UiProbe.Steps["Spirit refill delay (s)"] == 0 && UiProbe.Steps[medium["medium.refill"]] == 3 &&
            !Draw("Spirit refill delay (s)-"), "the Medium refills immediately by default and cannot select a negative delay");
        Pick("Wildcard");
        Require(UiProbe.Steps.Count == 1 && UiProbe.Steps[wildcard["wildcard.rotation"]] == 30 &&
            UiProbe.Notes.Contains(wildcard["wildcard.note"]),
            "the Wildcard pane shows its rotation interval and translated note");
        Pick("Wisp");
        Require(UiProbe.Steps.Count == 1 && UiProbe.Steps[wisp["wisp.opacity"]] == 10 &&
            UiProbe.Notes.Contains(wisp["wisp.note"]),
            "the Wisp pane has one setting and explains resting visibility");
        Require(Draw(wisp["wisp.opacity"] + "+") && Skill("wisp.opacity").Value == 11 &&
            UiProbe.Steps[wisp["wisp.opacity"]] == 11,
            "the Wisp opacity stepper edits the registered value in English");
        ResetEntry();
        Require(Skill("wisp.opacity").Value == 10 && UiProbe.Steps[wisp["wisp.opacity"]] == 10,
            "resetting the Wisp entry restores the default resting visibility");
        Pick("Puppeteer");
        Require(UiProbe.Steps.Count == 3 && UiProbe.Steps["Disguise cooldown (s)"] == 20 &&
            UiProbe.Steps["Disguise cost (% Fullness)"] == 5 && UiProbe.Scales["Disguise drain (% Fullness/s)"] == 10 &&
            !JobSwitch(Job.Puppeteer).Value,
            "a disabled role still exposes its English controls and units");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Tab == "老鼠" && UiProbe.Pane == "傀儡师" &&
            !UiProbe.Toggles["傀儡师"] && !UiProbe.Toggles.ContainsKey("Puppeteer") &&
            UiProbe.Steps["伪装冷却（秒）"] == 20 && !Draw("Disguise cooldown (s)+") &&
            Draw("傀儡师") && JobSwitch(Job.Puppeteer).Value,
            "the active detail pane and list switch reject stale English labels and restore Puppeteer");
        OpenTab("match");
        Require(UiProbe.Toggles["全员职业"] && UiProbe.Steps["药夹毒发（秒）"] == 45,
            "translated navigation preserves match settings");
        OpenTab("chef");
        locale.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Tab == "Chef" && UiProbe.Items.Count == 9 &&
            UiProbe.Toggles["Echo"] && UiProbe.Toggles["Warden"] && UiProbe.Toggles["Phantom"] &&
            UiProbe.Toggles["Shepherd"] && UiProbe.Toggles["Hunter"] &&
            UiProbe.Toggles["Gunslinger"] && UiProbe.Toggles["Exiler"] && UiProbe.Toggles["Gambler"],
            "the English style list enables all eight styles");
        Pick("Exiler");
        Require(UiProbe.Notes.Contains(exile["exile.note"]) && UiProbe.Steps.Count == 4 &&
            UiProbe.Steps["Exile time limit (s)"] == 30 && UiProbe.Steps["Fullness lost per miss (%)"] == 20 &&
            UiProbe.Steps["Ring diameter (rat widths)"] == 20 && UiProbe.Scales["Ring diameter (rat widths)"] == 10 &&
            UiProbe.Steps["Ring linger (s)"] == 5 && UiProbe.Scales["Ring linger (s)"] == 10 &&
            Draw("Exile time limit (s)+") && Draw("Fullness lost per miss (%)-") &&
            Skill("exile.time").Value == 31 && Skill("exile.cost").Value == 19,
            "the English Exiler pane edits its registered deadline and mistake cost");
        ResetEntry();
        Require(Skill("exile.time").Value == 30 && Skill("exile.cost").Value == 20,
            "resetting the Exiler entry restores its registered defaults");
        Pick("Gunslinger");
        string gunNote = Registered("Gunslinger").Words["gunslinger.note"];
        Require(UiProbe.Notes.Contains(gunNote) &&
            UiProbe.Steps["Duel time limit (s)"] == 10 && UiProbe.Steps["Duel shots"] == 4 &&
            UiProbe.Steps["Stun on loss (s)"] == 15 && UiProbe.Scales["Stun on loss (s)"] == 10 &&
            UiProbe.Steps["Gun recall cooldown (s)"] == 90 && Draw("Gun recall cooldown (s)+") &&
            Skill("gunslinger.recall-cooldown").Value == 91 &&
            Draw("Duel time limit (s)+") && Draw("Duel shots+") && Draw("Stun on loss (s)-"),
            "the English Gunslinger pane edits recall, duel time, shots and fractional stun");
        Draw();
        Require(UiProbe.Steps["Duel time limit (s)"] == 11 && UiProbe.Steps["Duel shots"] == 5 && UiProbe.Steps["Stun on loss (s)"] == 14,
            "the English Gunslinger pane shows the edited duel time, shots and stun");
        ResetEntry();
        Require(UiProbe.Steps["Gun recall cooldown (s)"] == 90 && UiProbe.Steps["Stun on loss (s)"] == 15 &&
            UiProbe.Steps["Duel time limit (s)"] == 10 && UiProbe.Steps["Duel shots"] == 4,
            "resetting Gunslinger restores all four numbers");
        Pick("Echo");
        var echoWords = Registered("Listen").Words;
        Require(UiProbe.Notes.Contains(echoWords["listen.note"]) && UiProbe.Steps[echoWords["listen.warning"]] == 5 &&
            UiProbe.Scales[echoWords["listen.warning"]] == 10 && UiProbe.Steps[echoWords["listen.scan"]] == 25 &&
            UiProbe.Scales[echoWords["listen.scan"]] == 10 && UiProbe.Steps.Count == 7 &&
            UiProbe.Steps[echoWords["listen.follow-window"]] == 6 &&
            UiProbe.Steps[echoWords["listen.extra-cd"]] == 5 &&
            UiProbe.Scales[echoWords["listen.cast"]] == 10 && UiProbe.Scales[echoWords["listen.root"]] == 10,
            "Echo exposes its scan timers and follow-up controls in English");
        Skill("listen.warning").Value = 18;
        Skill("listen.scan").Value = 15;
        Skill("listen.root").Value = 6;
        Draw();
        Require(UiProbe.Steps[echoWords["listen.warning"]] == 18 && UiProbe.Steps[echoWords["listen.scan"]] == 15 &&
            UiProbe.Steps[echoWords["listen.root"]] == 6,
            "Echo reflects the edited scan timers and follow-up root");
        ResetEntry();
        Require(UiProbe.Steps[echoWords["listen.warning"]] == 5 && Skill("listen.warning").Value == 5 &&
            UiProbe.Steps[echoWords["listen.scan"]] == 25 && Skill("listen.scan").Value == 25 &&
            UiProbe.Steps[echoWords["listen.root"]] == 12 && Skill("listen.root").Value == 12,
            "resetting Echo restores its scan timers and follow-up root together");
        Pick("Warden");
        var wardenWords = Registered("Scarecrow").Words;
        Require(UiProbe.Notes.Contains(wardenWords["scarecrow.note"]) && UiProbe.Steps.Count == 4 &&
            UiProbe.Steps[wardenWords["scarecrow.duration"]] == 15 &&
            UiProbe.Steps["Return windup (s)"] == 8 && UiProbe.Scales["Return windup (s)"] == 10 &&
            UiProbe.Steps["Patrol speed (m/s)"] == 16 && UiProbe.Scales["Patrol speed (m/s)"] == 10 &&
            UiProbe.Steps["Chase speed (m/s)"] == 28 && UiProbe.Scales["Chase speed (m/s)"] == 10,
            "the Warden detail shows duration, return windup and both speeds in their own units");
        Pick("Phantom");
        var cloakWords = Registered("Cloak").Words;
        Require(UiProbe.Notes.Contains(cloakWords["cloak.note"]) && UiProbe.Steps.Count == 5 &&
            UiProbe.Steps[cloakWords["cloak.slow"]] == 65 && UiProbe.Steps[cloakWords["cloak.speed"]] == 30 &&
            Draw(cloakWords["cloak.cooldown"] + "+") && Draw(cloakWords["cloak.enter"] + "-") &&
            Draw(cloakWords["cloak.exit"] + "+"),
            "Phantom edits separate fade times and the cooldown after revealing");
        Draw();
        Require(UiProbe.Steps[cloakWords["cloak.cooldown"]] == 9 && UiProbe.Steps[cloakWords["cloak.enter"]] == 14 &&
            UiProbe.Steps[cloakWords["cloak.exit"]] == 16 && Skill("cloak.cooldown").Value == 9 &&
            Skill("cloak.enter").Value == 14 && Skill("cloak.exit").Value == 16,
            "Phantom previews separate fade times and the cooldown after revealing");
        ResetEntry();
        Require(UiProbe.Steps[cloakWords["cloak.cooldown"]] == 8 && UiProbe.Steps[cloakWords["cloak.enter"]] == 15 &&
            UiProbe.Steps[cloakWords["cloak.exit"]] == 15,
            "resetting Phantom restores its fade and cooldown defaults");
        Pick("Shepherd");
        var shepherdPanel = Registered("Shepherd").Words;
        Require(UiProbe.Notes.Contains(shepherdPanel["shepherd.note"]) &&
            UiProbe.Steps.Count == 3 && UiProbe.Steps[shepherdPanel["shepherd.report-cd"]] == 45 &&
            UiProbe.Steps[shepherdPanel["shepherd.boost"]] == 25 &&
            Draw("Teleport window after ping (s)+") && Skill("shepherd.swap").Value == 31 &&
            Draw(shepherdPanel["shepherd.boost"] + "-") && Skill("shepherd.boost").Value == 24 &&
            Draw(shepherdPanel["shepherd.report-cd"] + "+") && Skill("shepherd.report-cd").Value == 46,
            "Shepherd edits the fractional teleport window, approach boost and separate report cooldown");
        ResetEntry();
        Require(Skill("shepherd.swap").Value == 30 && Skill("shepherd.boost").Value == 25 &&
            Skill("shepherd.report-cd").Value == 45,
            "resetting Shepherd restores its defaults");
        Pick("Hunter");
        var hunterWords = Registered("Hunter").Words;
        Require(UiProbe.Notes.Contains(hunterWords["hunter.note"]) &&
            UiProbe.Steps[hunterWords["hunter.interval"]] == 30 && UiProbe.Steps[hunterWords["hunter.marker"]] == 15 &&
            UiProbe.Steps["Hunt duration (s)"] == 20 && UiProbe.Steps["Extra drain per caged rat (%)"] == 15 &&
            Draw("Trail speed (%)+") && Skill("hunter.speed").Value == 26,
            "the Hunter pane distinguishes the duration, actual drain and trail bonus");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "追猎者" && UiProbe.Steps["循迹加速（%）"] == 26 &&
            Draw("循迹加速（%）-") && Skill("hunter.speed").Value == 25,
            "changing language preserves the active trail speed setting");
        locale.CurrentLanguage = "English";
        Draw();
        Pick("Chef utilities");
        Require(UiProbe.Toggles[settings["host.cage"]] && !UiProbe.Toggles.ContainsKey("Hold breath") &&
            UiProbe.Toggles["Carry speed boost"] && !UiProbe.Toggles.ContainsKey("Cage hunger multiplier") &&
            UiProbe.PageRows.Contains("Base cooldowns") && UiProbe.Steps.Count == 2 &&
            settings["skill.chef-cd"] == "Skill cooldown at 7 rats (s)" &&
            UiProbe.Steps[settings["skill.chef-cd"]] == 30 &&
            Draw(settings["skill.chef-cd"] + "+") && Skill(nameof(Tuning.ChefCd)).Value == 31,
            "English utilities embeds Base cooldowns and edits the single base cooldown in seconds");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "厨师通用" && UiProbe.PageRows.Contains("基础冷却") &&
            settings["skill.chef-cd"] == "7 只鼠时技能冷却（秒）" &&
            UiProbe.Steps[settings["skill.chef-cd"]] == 31 && !Draw("Skill cooldown at 7 rats (s)-") &&
            Draw(settings["skill.chef-cd"] + "-") && Skill(nameof(Tuning.ChefCd)).Value == 30,
            "changing language keeps the edited base cooldown and rejects stale English labels");
        locale.CurrentLanguage = "English";
        Draw();
        OpenTab("tasks");
        CheckTaskOrder();
        Require(UiProbe.Toggles["Shuffle task sites"] && UiProbe.Toggles["Shuffle revive circle"] &&
            !UiProbe.Toggles.ContainsKey("Cage timing check") && UiProbe.Toggles.Count == 15 &&
            UiProbe.Toggles["Task lock"] && UiProbe.Steps.Count == 0 &&
            !UiProbe.Toggles.ContainsKey("Traps & injuries") && !UiProbe.Toggles.ContainsKey("Mixed math puzzles") &&
            UiProbe.Toggles["Run both microwaves"] &&
            UiProbe.Toggles["Clog both toilets"] && UiProbe.Toggles[HeistEnglish] && UiProbe.Toggles[RelightEnglish] &&
            UiProbe.Toggles[FlourEnglish] && UiProbe.Toggles[NapkinsEnglish] &&
            Draw("Clog both toilets") && !MatchOption("GoalToilets").Value,
            "the English Tasks sheet lists all fifteen task toggles and keeps role controls separate");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Tab == "任务" && !UiProbe.Toggles["堵住男女厕马桶"] && UiProbe.Toggles[RelightChinese] &&
            UiProbe.Toggles[FlourChinese] && UiProbe.Toggles[NapkinsChinese] &&
            !Draw(RelightEnglish) && !Draw("Clog both toilets") &&
            Draw("堵住男女厕马桶") && MatchOption("GoalToilets").Value,
            "the translated Tasks sheet preserves the edit, rejects stale English input and accepts Chinese");
        locale.CurrentLanguage = "English";
        Draw();
        OpenTab("rats");
        Pick("Brawler");
        Require(UiProbe.Steps.Count == 4 && UiProbe.Steps["Presses to escape"] == 8 &&
            UiProbe.Scales["Presses to escape"] == 1 && UiProbe.Steps["Free sprint (s)"] == 4 &&
            Draw("Presses to escape+") && Skill("fighter.escape").Value == 10,
            "the English Brawler pane increases the escape requirement by one pair");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "格斗家" && UiProbe.Steps["挣脱所需按键（次）"] == 10 &&
            Draw("挣脱所需按键（次）-") && Skill("fighter.escape").Value == 8,
            "changing language keeps the active two-press step and the selected threshold");
        CheckIndependentTaskPages(settings);
    }
}
