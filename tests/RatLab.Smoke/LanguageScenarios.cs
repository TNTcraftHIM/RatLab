using System.Linq;
using RatLab.Advanced;
using RatLab.API;

internal static partial class Scenarios
{
    private static void CheckLanguage()
    {
        var locale = SokLoc.instance;
        int sent = Bus.Sent.Count;
        var api = new TextTable(_api.GetType(), "api");
        Require(api["page.back"] == "返回房间规则", "the API loads its embedded Simplified Chinese table");
        SokLoc.instance = null;
        Require(api["page.back"] == "Back to room rules", "the API falls back to English before the game language is available");
        SokLoc.instance = locale;
        locale.CurrentLanguage = "unsupported";
        Require(api["page.back"] == "Back to room rules", "unknown language names use the English column");
        locale.CurrentLanguage = "Chinese (Traditional)";
        Require(api["page.back"] != "Back to room rules", "Traditional Chinese uses a Chinese caption even without a dedicated column");
        locale.CurrentLanguage = "English";
        if (_config != null)
        {
            var config = new TextTable(_config.GetType(), "config");
            Require(config["note.title"] == "Mod settings" && config.Format("note.open", "Y").Contains("[ Y ]") &&
                config.Format("note.open", "Y").Contains("F8"), "the lobby shortcut shows both the actual binding and F8");
        }
        if (_qol != null)
        {
            var qol = new TextTable(_qol.GetType(), "qol");
            Require(qol["room.limit"] == "Player limit", "QoL strings load even without Config");
            if (_config != null)
            {
                Draw();
                Require(UiProbe.Buttons.Contains("Room & Rescue") && !UiProbe.Buttons.Contains("房间与救援") &&
                    UiProbe.Steps.Count == 0, "the room module entry follows the active language");
                OpenPage("Room & Rescue");
                Require(UiProbe.Steps.ContainsKey("Player limit") &&
                    UiProbe.Toggles["Faster rescue"] && UiProbe.Toggles["Sudoku rescue"] && !UiProbe.Toggles.ContainsKey("数独开笼"),
                    "changing the game language refreshes QoL controls without changing their values");
                BackToRules();
            }
        }
        if (_advanced != null)
        {
            var hud = new TextTable(_advanced.GetType(), "hud");
            var names = new TextTable(_advanced.GetType(), "roles");
            Require(hud.Format("goals.lock", 15) == "Tasks paused 15s" && names["job.mole"] == "Mole" &&
                names["job.fighter"] == "Brawler" && names["style.hunter"] == "Hunter" &&
                names["style.listen"] == "Echo" && names["style.scarecrow"] == "Warden" &&
                names["style.cloak"] == "Phantom" && names["style.shepherd"] == "Shepherd" &&
                names["style.gunslinger"] == "Gunslinger" && names["style.exile"] == "Exiler",
                "the advanced assembly embeds both its HUD and role names");
            var intro = new TextTable(_advanced.GetType(), "intro");
            var choice = new TextTable(_advanced.GetType(), "choice");
            Require(choice["style.exile"].Contains("Banish") && hud["action.exile"] == "Banish" &&
                intro.Format("style.exile", "RT", null, 42).Contains("RT"), "English uses the current Exiler binding");
            Require(choice["style.gunslinger"].Contains("Recall") && hud["action.gun-recall"] == "Recall gun" &&
                choice["style.gunslinger"].Contains("bullets") && hud.Format("duel.recall", 105).Contains("105s") &&
                hud["duel.recall-held"].Contains("in use") && hud["duel.recall-held"].Contains("later") &&
                intro.Format("style.gunslinger", "Shift", "Fire", 16, 5).Contains("Shift") &&
                intro.Format("style.gunslinger", "Shift", "Fire", 16, 5).Contains("recall") &&
                intro.Format("style.gunslinger.tip", "Shift", "Fire", 2.7, 2).Contains("Fire") &&
                intro.Format("style.gunslinger.tip", "Shift", "Fire", 2.7, 2).Contains("stunned for 2.7s") &&
                intro.Format("style.gunslinger.tip", "Shift", "Fire", 2.7, 2).Contains("2 bullets") &&
                hud.Format("duel.active", 16, 5).Contains("Ammo 5") &&
                hud.Format("duel.timeout", 3).Contains("Stunned for 3s") &&
                hud.Format("duel.empty", 3).Contains("Gun dropped, ammo unchanged") &&
                hud.Format("duel.escape", 2.6).Contains("stunned for 2.6s") && hud.Format("duel.win", 2).Contains("2 bullets") &&
                hud.Format("duel.hit", 2).Contains("2 bullets"),
                "English describes the two bindings, the remaining duel shots, the stun and the real reward");
            Require(hud["round.mole"].Contains("Win with the chef") && hud["round.released"].Contains("rat team") &&
                hud["shepherd.vacant"].Contains("recruit another") && hud["round.recruited"].Contains("Mole recruited") &&
                hud["shepherd.down"].Contains("Ping cooldown reset") && hud["action.replace-mole"] == "Replace Mole",
                "English distinguishes an active replacement from a death that refreshes the report");
            Require(hud.Format("hunt.warning-capped", 4, 6).Contains("4 caged (only 3 count)") &&
                hud.Format("hunt.drain", 30).Contains("sprint") && !hud.Format("hunt.hunger", 30).Contains("sprint"),
                "English distinguishes the cage count, the cap and sprint immunity");
            CheckRoleIntros(intro, hud, chinese: false);
            Require(hud["action.analyze"] == "Analyze track" &&
                Registered("Trickster").Words["trickster.use"].Contains("6 decoys") && intro["job.scout.tip"].Contains("Vigilance") &&
                intro.Format("job.scout", "F").Contains("nearest task"),
                "English names track analysis, six decoys and both scout abilities");
            float warning = Tuning.Defaults.WarningTenths / 10f;
            float scan = Tuning.Defaults.ListenScanTenths / 10f;
            float root = Tuning.Defaults.ListenRootTenths / 10f;
            Require(hud.Format("listen.warn-rat", warning).Contains("can move for 0.5s") &&
                hud.Format("listen.rat", scan).Contains("Stay still") && hud.Format("listen.exposed", 8).Contains("again now") &&
                hud.Format("listen.exposed", 8).Contains("8s") && hud.Format("chef.listen", warning, scan).Contains("0.5s, then listen for 2.5s") &&
                hud.Format("listen.follow", root, 5).Contains("1.2s"),
                "English distinguishes safe movement, listening and an exposed rat");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(names["style.exile"] == "放逐者" && choice["style.exile"].Contains("空手") &&
                intro.Format("style.exile", "左 Shift", null, 42).Contains("左 Shift") && hud["action.exile"] == "放逐",
                "the same Exiler controls follow the language change");
            Require(names["style.gunslinger"] == "枪手" && choice["style.gunslinger"].Contains("召回") &&
                choice["style.gunslinger"].Contains("普通子弹") && hud["duel.recall-held"].Contains("放下才能召回") &&
                hud["action.gun-recall"] == "召回枪" && hud.Format("duel.recall", 105).Contains("105 秒") &&
                intro.Format("style.gunslinger", "左 Shift", "开火", 16, 5).Contains("左 Shift") &&
                intro.Format("style.gunslinger", "左 Shift", "开火", 16, 5).Contains("空手") &&
                hud.Format("duel.active", 16, 5).Contains("剩 5 发") && hud.Format("duel.win", 2).Contains("2 发子弹") &&
                hud.Format("duel.hit", 2).Contains("2 发子弹") &&
                intro.Format("style.gunslinger.tip", "左 Shift", "开火", 2.7, 2).Contains("掉枪并眩晕 2.7 秒") &&
                intro.Format("style.gunslinger.tip", "左 Shift", "开火", 2.7, 2).Contains("2 发普通子弹") &&
                hud.Format("duel.escape", 3).Contains("厨师掉了枪，眩晕 3 秒") &&
                hud.Format("duel.empty", 3).Contains("枪已掉落，普通子弹不变") &&
                hud.Format("duel.timeout", 2.6).Contains("眩晕 2.6 秒") && hud["duel.miss"].Contains("可再试"),
                "the same Chinese entries distinguish a missed challenge, running out of time and winning ammunition");
            Require(hud.Format("goals.lock", 1) == "任务暂停 1 秒",
                "the task countdown uses the local language and remaining seconds");
            Require(hud.Format("hunt.warning", 2, 6).Contains("笼内 2 只鼠") &&
                hud.Format("hunt.warning-capped", 4, 6).Contains("笼内 4 只鼠（按 3 只计）") &&
                hud.Format("hunt.drain", 30) == "饱食消耗、冲刺耗体 +30%" && hud.Format("hunt.hunger", 30) == "饱食消耗 +30%",
                "Chinese hunt captions explain the current cost and show the actual number of prisoners");
            CheckRoleIntros(intro, hud, chinese: true);
            Require(hud["action.analyze"] == "分析脚印" &&
                Registered("Trickster").Words["trickster.use"].Contains("6 只分身") && intro["job.scout.tip"].Contains("警觉") &&
                intro.Format("job.scout", "F").Contains("最近的任务"),
                "the Chinese lesson names the passive separately from the scout's nearest-task scan");
            Require(hud.Format("listen.warn-rat", warning).Contains("还能走 0.5 秒") &&
                hud.Format("listen.rat", scan).Contains("别动") && hud.Format("listen.exposed", 8).Contains("现在就能再敲") &&
                hud.Format("listen.exposed", 8).Contains("8 秒") &&
                hud.Format("chef.listen", warning, scan).Contains("预警 0.5 秒，再监听 2.5 秒") &&
                hud.Format("listen.follow", root, 5).Contains("1.2 秒"),
                "the Chinese warning, quiet period and detection notice give distinct instructions");
            Require(hud["round.mole"].Contains("和厨师一起赢") && hud["round.released"].Contains("回到鼠队") &&
                hud["shepherd.vacant"].Contains("可再策反") && hud["round.recruited"].Contains("策反成功") &&
                hud["shepherd.down"].Contains("报点冷却已重置") && hud["action.replace-mole"] == "换内鬼",
                "the same notices follow a language change without exposing the replacement's name");
            locale.CurrentLanguage = "English";
            var traps = new TextTable(_advanced.GetType(), "traps");
            var tasks = new TextTable(_advanced.GetType(), "tasks");
            var alerts = new TextTable(_advanced.GetType(), "service-alerts");
            string Toilet(string key, int male, int female) => tasks.Format("toilets." + key, male, female, TaskProgress.PerToilet);
            Require(traps["release"] == "Treat injury" && Toilet("ready", 4, 4) == "Both clogged · Men 4/4 · Women 4/4" &&
                tasks["ovens.ready"].Contains("2/2") && tasks["doors.ready"].Contains("2/2"),
                "trap prompts, live task captions and the archived door text load without Config");
            Require(tasks["ovens.short"].Contains("microwaves together") && tasks["ovens.start-storage"].Contains("storage") &&
                Toilet("female", 4, 2) == "Women's toilet · Men 4/4 · Women 2/4" &&
                Toilet("male", 3, 4) == "Men's toilet · Men 3/4 · Women 4/4" && tasks["doors.short"].Contains("kitchen doors"),
                "English task captions name the action and destination without relying on a location suffix");
            Require(Toilet("plan", 0, 0) == "Drop 4 paper balls per toilet · Men 0/4 · Women 0/4" &&
                Toilet("short", 2, 1) == "Drop paper · Men 2/4 · Women 1/4" &&
                alerts.Format("ratlab.toilet.male", 2, 1, TaskProgress.PerToilet) == "Paper in men's toilet · Men 2/4 · Women 1/4",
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
            Require(tasks["ovens.short"].Contains("两台微波炉同时运转") && tasks["ovens.start-storage"] == "去储藏室开微波炉 1/2" &&
                tasks["ovens.start-kitchen"] == "去厨房开微波炉 1/2" && Toilet("female", 4, 2) == "去女厕丢纸团 · 男 4/4 女 2/4" &&
                Toilet("male", 3, 4) == "去男厕丢纸团 · 男 3/4 女 4/4" && tasks["doors.short"].Contains("厨房门留缝 8 秒"),
                "Chinese task captions give the next action even on the scout marker");
            Require(Toilet("plan", 0, 0) == "往男女厕马桶各丢 4 团纸 · 男 0/4 女 0/4" &&
                Toilet("short", 2, 1) == "往马桶丢纸团 · 男 2/4 女 1/4" && Toilet("ready", 4, 4) == "两边马桶已堵 · 男 4/4 女 4/4" &&
                alerts.Format("ratlab.toilet.female", 2, 1, TaskProgress.PerToilet) == "女厕收到纸团 · 男 2/4 女 1/4",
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
        Require(api["page.back"] == "返回房间规则" && Bus.Sent.Count == sent,
            "restoring the language reloads the original captions without network traffic");
    }

    private static void CheckRoleIntros(TextTable intro, TextTable hud, bool chinese)
    {
        var tarot = new TextTable(_advanced.GetType(), "tarot");
        foreach (var key in new[] { "target.ally", "star.effect", "magician.effect" })
        {
            string line = tarot.Format(key, "Mika", "Lou");
            Require(line.Contains("Mika") && line.Contains("Lou") && !line.Contains("%"),
                $"{key} names both players without personal changes ({(chinese ? "Chinese" : "English")})");
        }
        Require(tarot.Format("angel.effect", "Mika").Contains("Mika"), "Angel names the revived rat");
        Require(tarot["lovers.name"] == (chinese ? "恋人" : "The Lovers") &&
            tarot["lovers.split"] == (chinese ? "恋人 · 平分饱食度" : "The Lovers · Split Fullness"),
            "the ordinary Lovers face and the confirmed split have distinct titles");
        Require(tarot.Format("lovers.gain", "Lou", 12) == (chinese ? "Lou分给你 12 点" : "Lou gave you 12 Fullness.") &&
            tarot.Format("lovers.give", "Mika", 12) == (chinese ? "你分给Mika 12 点" : "You gave Mika 12 Fullness."),
            "both personal captions name only the other rat and use unsigned amounts");
        Require(tarot.Format("lovers.equal", "Lou") == (chinese ? "你和Lou现在一样饱" : "You and Lou are equally full.") &&
            tarot.Format("lovers.effect", "Mika", "Lou") == (chinese ? "Mika和Lou现在一样饱" : "Mika and Lou are equally full."),
            "a rounded zero and an observer's summary omit the transfer amount");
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
            Require(new[] { ".use", ".tip" }.All(line => role.Words[role.Name + line].Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese),
                $"the current language supplies the opening instructions of the registered {role.Name}");
        CheckPair("job.none");
        var hunger = hud.Format("cage.hunger", 2, 4);
        var capped = hud.Format("cage.hunger-cap", 3, 6);
        Require(hunger.Contains(chinese ? "第 2 次入笼" : "Caged #2") && hunger.Contains("×4") &&
            capped.Contains(chinese ? "至少 3 次" : "3+ times") && capped.Contains("×6"),
            "the second capture and capped third-or-later capture have different personal hunger labels");
        var firstNotice = hud.Format("cage.hunger-notice", 1, 2);
        var capNotice = hud.Format("cage.hunger-cap-notice", 3, 6);
        Require(firstNotice.Contains(chinese ? "第 1 次入笼" : "Caged #1") && firstNotice.Contains("×2") &&
            capNotice.Contains(chinese ? "至少 3 次" : "3+ times") && capNotice.Contains("×6"),
            "the personal cage announcements distinguish the first delivery from the capped tier");
        Require(intro.Format("job.medium", "[Taunt]").Contains(chinese ? "紫色" : "purple") &&
            intro.Format("job.medium.tip", "[Taunt]").Contains(chinese ? "青绿" : "teal") &&
            hud.Format("spirit.far", 5).Contains(chinese ? "青绿" : "teal"),
            "the Medium can distinguish their purple body from eligible teal corpses");
        Require(hud["meter.afterlife"] == (chinese ? "借尸还魂" : "Second life") &&
            hud["spirit.seek"].Contains(chinese ? "另一只鼠" : "another rat") &&
            hud.Format("spirit.rise", "[Taunt]").Contains("[Taunt]") &&
            intro.Format("job.medium.tip", "[Taunt]").Contains(chinese ? "首次死亡" : "first death"),
            "the first-death prompt names the other rat's corpse and the configured return key");
        Require(intro.Format("job.puppeteer", "[Taunt]").Contains(chinese ? "昏迷" : "Stunned") &&
            hud["puppet.stunned"].Contains(chinese ? "照常醒来" : "wakes normally") &&
            hud["puppet.stunned"].Contains(chinese ? "伤势不变" : "Injuries remain") &&
            hud["puppet.carried"].Contains(chinese ? "醒来时间不变" : "wake up as usual"),
            "the Puppeteer and the carried teammate are told that disguise preserves their injury and wake timing");
        Require(hud.Format("cage.cooldown", 17).Contains(chinese ? "17 秒" : "17s") &&
            new[] { "cage.hands", "cage.occupied", "cage.open", "cage.busy", "cage.closer" }.All(key =>
                hud[key] != key && hud[key].Length > 0 && hud[key].Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese),
            "each cage denial and the remaining move cooldown use the recipient's language");
        CheckPair("job.mole");
        CheckPair("style.none");
        // Wildcard borrows the current skill's action, or job.gap, and supplies its own tip.
        CheckLine("job.gap");
        CheckLine("job.wildcard");
        CheckLine("job.glide-only");
        CheckLine("style.shepherd-recruit");

        var duel = intro.Format("style.gunslinger", "[Skill]", "[Use]", 16, 5);
        Require(duel.Contains(chinese ? "16 秒" : "16s") && duel.Contains(chinese ? "5 发" : "ammo 5") &&
            !duel.Contains("[Use]"), "the Gunslinger sees the duel duration and separate ammunition before shooting");
        var exile = intro.Format("style.exile.tip", null, null, 13);
        string laser = chinese ? "激光" : "laser", ring = chinese ? "圈" : "ring";
        Require(hud["duel.aim"].Contains(laser) && duel.Contains(laser) &&
            hud.Format("duel.shoot", "[Fire]").Contains(chinese ? "对准鼠按 [Fire]" : "Aim at the rat and press [Fire]"),
            "the Gunslinger is told about the laser, and actual shooting still asks for the crosshair on the rat");
        Require(hud["exile.aim"].Contains(ring) && intro.Format("style.exile", "[Skill]", null, 42).Contains(ring),
            "the Exiler drops a ring instead of picking a rat");
        Require(hud["exile.failed"] == (chinese ? "闯关失败，鼠已回场" : "The rat failed the trial and is back.") &&
            exile.Contains(chinese ? "回场点 3 秒" : "return spot for 3s") &&
            new TextTable(_advanced.GetType(), "settings").Format("chef.exile-return", 13)
                .Contains(chinese ? "回场点标记，持续 3 秒" : "return point for 3s"),
            "the Exiler sees the failed trial notice and a three-second return marker");
        Require(intro.Format("style.exile", "[Skill]", null, 42).Contains(chinese ? "42 秒" : "42s") &&
            exile.Contains(chinese ? "跳缝" : "Gap Jump") && exile.Contains(chinese ? "方向挑战" : "Direction Challenge") &&
            exile.Contains(chinese ? "各半" : "50/50") && exile.Contains("13%") && exile.Contains(chinese ? "3 次" : "3 misses") &&
            hud.Format("orders.card-mistakes", 1, 3, 13).Contains("13%"),
            "the Exiler sends a rat to one of two equally likely challenges with the same cost and miss limit");
        var glide = intro.Format("job.glider", "[Jump]", "[Sprint]");
        var glideOnly = intro.Format("job.glide-only", "[Jump]");
        Require(glide.Contains("[Jump]") && glide.Contains("[Sprint]") &&
            glide.Contains(chinese ? "俯冲" : "dive") && glide.Contains(chinese ? "拉升" : "climb") &&
            glideOnly.Contains("[Jump]") && glideOnly.Contains(chinese ? "俯冲" : "dive") &&
            glideOnly.Contains(chinese ? "拉升" : "climb"), "both Glider instructions describe pitch control");
        var wisp = Registered("Wisp").Words;
        Require(wisp["wisp.use"].Contains("{Prone}") && wisp["wisp.use"].Contains("{opacity}%") &&
            wisp["wisp.walk"].Contains("{Prone}") && wisp["wisp.quiet"].Contains("{Prone}") &&
            wisp["wisp.quiet"].Contains(chinese ? "没有脚步声" : "no footsteps") &&
            wisp["wisp.tip"].Contains(chinese ? "长按" : "Holding"),
            "Wisp learns the quiet step key, how to leave it and that every held action reveals it");
        Require(hud.Format("chef.cloak", 27).Contains(chinese ? "27 秒" : "27s") &&
            intro.Format("style.listen.tip", "[Skill]", null, 11).Contains(chinese ? "11 秒" : "11s") &&
            hud.Format("listen.follow", 1.3, 9).Contains(chinese ? "1.3 秒" : "1.3s") &&
            hud.Format("listen.follow", 1.3, 9).Contains(chinese ? "+9 秒" : "+9s"),
            "cloak recovery, the second strike window, root time and extra cooldown use the supplied values");
        foreach (string id in new[] { "shepherd.replace", "shepherd.ready", "cloak.exit-hint", "cage.teach" })
            foreach (string key in new[] { "Mouse 4", "D-Pad Left" })
                Require(hud.Format(id, key).Contains(key),
                    $"{id} shows the supplied keyboard or gamepad binding in the current language");
        string jumpWindow = chinese ? "4.7 秒" : "4.7s";
        Require(hud.Format("shepherd.callout-ready", 4.7, "RT").Contains("RT") &&
            hud.Format("shepherd.callout-blocked", 4.7, "RT").Contains(jumpWindow) &&
            hud.Format("shepherd.callout-hands", 4.7, "RT").Contains("RT") &&
            hud.Format("shepherd.callout-busy", 4.7, "RT").Contains(jumpWindow) &&
            hud.Format("shepherd.callout-unbound", 4.7, "RT").Contains(jumpWindow),
            "the Shepherd callout uses the device binding and the remaining jump time");
        string destination = chinese ? "最近的可用报点" : "closest safe ping";
        Require(hud["shepherd.nearest"].ToLowerInvariant() == destination &&
            hud.Format("shepherd.callout-ready", 4.7, "RT").Contains(destination),
            "the target caption and ready callout agree that only a safe ping is selected");
        var teleport = intro.Format("style.shepherd.tip", "[Skill]", null, 4.7);
        Require(teleport.Contains(jumpWindow) && teleport.Contains(destination) && teleport.Contains("[Skill]") &&
            hud.Format("shepherd.pace", 4.7).Contains(jumpWindow) && hud.Format("shepherd.window", 4.7).Contains(jumpWindow) &&
            hud.Format("shepherd.jump", 4.7).Contains(jumpWindow) &&
            !intro.Format("style.shepherd-recruit", "[Skill]").Contains(chinese ? "加速" : "faster") &&
            hud.Format("mole.meal", 19).Contains("19%"),
            "the Shepherd's lesson and HUD agree on the nearest safe ping, the window and the independent approach bonus");
        Require(hud["action.shepherd-jump"] == (chinese ? "传送到报点" : "Teleport to ping") &&
            hud.Format("shepherd.callout-ready", 4.7, "[Skill]").Contains(chinese ? "传送" : "Teleport") &&
            teleport.Contains(chinese ? "可带枪" : "gun or item") &&
            teleport.Contains(chinese ? "不能带鼠" : "leave the rat") &&
            hud["shepherd.jumped"].Contains(chinese ? "已传送" : "Teleported") &&
            hud["shepherd.blocked"].Contains(chinese ? "重试" : "Try again") &&
            intro["job.mole.tip"].Contains(chinese ? "更快报点" : "ping sooner") &&
            intro["job.mole.tip"].Contains(chinese ? "不掉物" : "keep your item"),
            "the chef can retry a blocked landing while the mole keeps the carried item");
        var gambler = Registered("Gambler").Words;
        Require(gambler["gambler"] == (chinese ? "赌徒" : "Gambler") &&
            gambler["gambler.card"] == (chinese ? "揭碗后亲手抓鼠" : "Lift a bowl, then grab the rat") &&
            gambler["gambler.action"] == (chinese ? "进厨房猜碗" : "Play Three Bowls") &&
            gambler["gambler.use"].Contains("{key}") && gambler["gambler.use"].Contains("{range}") &&
            gambler["gambler.tip"].Split(new[] { "{Interact_Use}" }, System.StringSplitOptions.None).Length == 3 &&
            gambler["gambler.tip"].Contains("{time}") && gambler["gambler.tip"].Contains("2") &&
            gambler["gambler.ready"].Contains("{range}") && gambler["gambler.ready"].Contains("{time}"),
            "the Gambler copy keeps the card, range, ready hint and two separate uses with their deadlines");
        var hunt = intro.Format("style.hunter", "[Skill]", "[Use]", 17);
        var analysis = intro.Format("style.hunter.tip", "[Skill]", "[Use]", 2.3, 4.6);
        var tracks = hud.Format("hunt.preview-tracks", 7.5, 40);
        var silent = hud.Format("hunt.preview-both", 2.5);
        Require(tracks.Contains(chinese ? "7.5 秒" : "7.5s") && tracks.Contains("40%") &&
            tracks.Contains(chinese ? "空手" : "empty-handed") && silent.Contains(chinese ? "2.5 秒" : "2.5s") &&
            silent.Contains(chinese ? "脚步和心跳静音" : "Silent steps and heartbeat"),
            "the Hunter preview shows track duration, empty-handed speed, cooldown savings and both silenced cues");
        Require(hunt.Contains("[Skill]") && hunt.Contains("17") && !hunt.Contains("[Use]") &&
            analysis.Contains("[Use]") && !analysis.Contains("[Skill]") &&
            analysis.Contains(chinese ? "2.3 秒" : "2.3s") && analysis.Contains(chinese ? "4.6 秒" : "4.6s"),
            "the Hunter starts with the skill binding, then uses a nearby track with the interact binding");
        var warden = intro.Format("style.scarecrow", "[Skill]", "[Use]");
        var handoff = intro.Format("style.scarecrow.tip", "[Skill]", "[Use]");
        Require(warden.Contains("[Skill]") && warden.Contains(chinese ? "机器厨师" : "robot chef") &&
            handoff.Contains("[Use]") && handoff.Contains(chinese ? "接手" : "take over") &&
            handoff.Contains("[Skill]") && handoff.Contains(chinese ? "折返" : "return") &&
            hud.Format("sentry.take", "[Use]").Contains("[Use]") &&
            hud["sentry.held"].Contains(chinese ? "抓住" : "caught") &&
            hud.Format("sentry.watched", .6).Contains(chinese ? "0.6 秒" : "0.6s") &&
            hud["hunt.silent"].Contains(chinese ? "静音" : "Silent"),
            "the Warden can take the rat by hand or return to the robot, and a silent hunt is explicit");
        Require(intro.Format("job.wildcard", null, null, 41).Contains("41") &&
            intro.Format("job.fighter.tip", "[Taunt]", null, 24).Contains("24"),
            "Wildcards and Brawlers use the current rules");
        CheckEscapeCopy(intro, hud, chinese);
    }

    private static void CheckEscapeCopy(TextTable intro, TextTable hud, bool chinese)
    {
        foreach (string key in new[] { "G", "D-Pad Right" })
        {
            string twice = chinese ? $"连按两次 {key} 挣扎" : $"{key} twice to struggle";
            string tug = hud.Format("struggle.tug", key, 10);
            string waiting = hud.Format("struggle.wait", key, 10);
            Require(intro.Format("job.none.tip", key).Contains(twice) && tug.Contains(twice) && waiting.Contains(twice) &&
                tug != waiting && waiting.Contains(chinese ? "暂时" : "yet"),
                "the lesson and held hints distinguish a normal tug from temporary escape immunity on either binding");
            string escape = hud.Format("struggle.escape", key, 7);
            string finish = hud.Format("struggle.finish", key, 12);
            Require(escape.Contains(key) && escape.Contains("7") && finish.Contains(key) && finish.Contains("12"),
                "the held instructions preserve the actual key and the remaining presses");
        }
        var magician = Registered("Magician").Words;
        Require(magician["magician.held"].Contains("{key}") && magician["magician.held"].Contains("{cost}%") &&
            magician["magician.tip"].Contains(chinese ? "挣扎" : "struggle"),
            "a held magician reads the swap key, its cost and what happens when the swap fails");
        Require(hud["binding.taunt-missing"].Contains(chinese ? "绑定嘲讽键" : "Taunt is unbound") &&
            hud.Format("struggle.tug", hud["binding.taunt"], 10).Contains(chinese ? "两次 嘲讽键" : "Taunt twice"),
            "unbound and oversized taunt bindings have distinct localized fallbacks");
        var settings = new TextTable(_advanced.GetType(), "settings");
        Require(settings["job.medium"].Contains(chinese ? "3 秒" : "3s") &&
            settings["job.medium"].Contains(chinese ? "4 秒" : "4s") &&
            intro.Format("job.medium", "[Taunt]").Contains(chinese ? "4 秒" : "4s") &&
            settings["skill.spirit-rest"].Contains(chinese ? "回充等待" : "refill delay"),
            "the spirit lesson distinguishes minimum spend, restart threshold and refill delay");
        Require(settings["job.medium"].Contains(chinese ? "0 秒" : "0s delay") &&
            settings["job.scout"].Contains(chinese ? "0 秒" : "0s delay") &&
            settings["skill.rebalance"] == (chinese ? "应用本版平衡（14 项）" : "Apply balance (14 values)") &&
            settings["skill.rebalance-current"] == (chinese ? "已采用本版平衡（14 项）" : "All 14 balance values are up to date.") &&
            settings["skill.rebalance-scope"].Contains(chinese ? "挣脱所需按键" : "presses to escape") &&
            settings["skill.rebalance-scope"].Contains(chinese ? "落败眩晕" : "stun on loss") &&
            settings["skill.rebalance-scope"].Contains(chinese ? "侦察回充等待" : "scan refill delay") &&
            settings["skill.rebalance-scope"].Contains(chinese ? "猜碗时限" : "guess time limit"),
            "both languages label the fourteen-value update and name the Brawler, Gunslinger, Gambler and Scout changes");
        string ready = chinese ? "现在可用" : "Ready now";
        string delayed = chinese ? "6 秒后回充" : "Recharge starts in 6s";
        string refilling = chinese ? "回充中" : "Recharging";
        Require(hud.Format("meter.recharge", 6).Contains(ready) && hud.Format("meter.recharge", 6).Contains(delayed) &&
            hud["meter.recharging"].Contains(ready) && hud["meter.recharging"].Contains(refilling),
            "usable reserve stays explicitly ready both before and during refilling");
        Require(hud.Format("meter.recharge-wait", 6, 9).Contains(delayed) &&
            hud.Format("meter.recharge-wait", 6, 9).Contains(chinese ? "还需 9 秒可用" : "Ready in 9s") &&
            hud.Format("meter.wait", 3).Contains(refilling) &&
            hud.Format("meter.wait", 3).Contains(chinese ? "还需 3 秒可用" : "Ready in 3s"),
            "an insufficient reserve distinguishes the delay from the time left until activation");
        Require(settings["job.puppeteer"].Contains("35%") && intro["job.puppeteer.tip"].Contains(chinese ? "2 秒" : "2s") &&
            hud["puppet.caught"].Contains(chinese ? "替身被抓" : "caught your stand-in") &&
            hud.Format("puppet.boost", 1.7).Contains(chinese ? "1.7 秒" : "1.7s") &&
            hud["puppet.ally"].Contains(chinese ? "加速" : "Speed up") && hud["puppet.corpse"].Contains(chinese ? "加速" : "Speed up"),
            "both shell types explain the escape boost and the countdown uses remaining time");
    }

    private static void CheckTranslatedPages(SokLoc locale, TextTable settings)
    {
        Draw();
        Require(UiProbe.Buttons.Contains("Roles & Tasks") && !UiProbe.Buttons.Contains("职业与任务") &&
            UiProbe.Steps.Count == 0 && UiProbe.Toggles.Count == 0,
            "the module root switches languages without reopening settings");
        OpenPage("Roles & Tasks");
        Require(UiProbe.Toggles.Count == 2 && UiProbe.Toggles.TryGetValue("Versus roles", out bool roles) && roles &&
            UiProbe.Toggles.TryGetValue("Task variants", out bool tasks) && tasks &&
            UiProbe.Notes.Contains(settings["home.notice"]) && settings["home.notice"].Contains("all versions match") &&
            UiProbe.Notes.Contains(settings["home.roles"]) && settings["home.roles"].Contains("quick poisoning") &&
            UiProbe.Notes.Contains(settings["home.tasks"]) && UiProbe.Buttons.Contains("Back to room rules") &&
            !Draw("Enable Advanced Versus") && !Draw("职业对抗") && !Draw("任务异化"),
            "only the two current English feature switches are actionable on the module home");
        OpenFeature("Versus roles");
        Require(!UiProbe.Toggles["Roles for all"] && UiProbe.Toggles["Traps & injuries"] && UiProbe.Toggles["Poisoned bait alert"] &&
            UiProbe.Notes.Contains(settings["map.poison-alarm"]) &&
            UiProbe.Toggles["Quick poisoning"] && UiProbe.Notes.Contains(settings["map.fast-poison"]) &&
            settings["map.fast-poison"].Contains("0.8s") && settings["map.fast-poison"].Contains("3s") &&
            UiProbe.Toggles["Cage timing check"] && UiProbe.Notes.Contains(settings["map.cage-check"]) &&
            settings["map.cage-check"].Contains("0.3") &&
            UiProbe.Notes.Contains(settings["map.traps"]) && UiProbe.Notes.Contains(settings["map.heal"]) &&
            UiProbe.Steps["Skilled rat cap"] == 3 && UiProbe.Buttons.Contains("Back to Roles & Tasks") &&
            !UiProbe.Toggles.ContainsKey("Mixed math puzzles"), "the role page retains its cap and trap settings");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Toggles["开笼时机判定"] && !UiProbe.Toggles.ContainsKey("Cage timing check") &&
            UiProbe.Notes.Contains(settings["map.cage-check"]) && settings["map.cage-check"].Contains("0.3") &&
            UiProbe.Toggles["快速下药"] && UiProbe.Notes.Contains(settings["map.fast-poison"]) &&
            settings["map.fast-poison"].Contains("0.8 秒") && settings["map.fast-poison"].Contains("3 秒") &&
            !Draw("Cage timing check") && !Draw("Quick poisoning"),
            "cage timing and both poison durations switch language without changing the saved preset");
        locale.CurrentLanguage = "English";
        Draw();
        BackToPage("Roles & Tasks");
        OpenPage("Rat roles");
        Require(!UiProbe.Toggles.ContainsKey("Versus roles") && UiProbe.Toggles["Puppeteer"] &&
            UiProbe.Toggles["Brawler"] && UiProbe.Toggles["Wildcard"] && UiProbe.Toggles["Wisp"] &&
            UiProbe.Toggles["Tarot Reader"] && UiProbe.Toggles.Count == 11 &&
            UiProbe.Steps.Count == 0 && !Draw("傀儡师") && !Draw("傀儡师 ›") &&
            Draw("Puppeteer") && !JobSwitch(Job.Puppeteer).Value,
            "English quick switches ignore stale Chinese role and detail clicks");
        OpenFeature("Scout");
        Require(UiProbe.Notes.Contains(settings["job.scout.alert"]) && UiProbe.Steps.Count == 3 &&
            UiProbe.Steps["Scan refill delay (s)"] == 6 && UiProbe.Steps[settings["skill.scan-refill"]] == 6,
            "the Scout page separates the six-second delay and six-second refill rate");
        BackToPage("Rat roles");
        OpenFeature("Medium");
        Require(UiProbe.Steps["Spirit refill delay (s)"] == 0 && UiProbe.Steps[settings["skill.spirit-refill"]] == 3 &&
            !Draw("Spirit refill delay (s)-"), "the Medium refills immediately by default and cannot select a negative delay");
        BackToPage("Rat roles");
        OpenFeature("Wisp");
        Require(UiProbe.Steps.Count == 1 && UiProbe.Steps[settings["skill.wisp-opacity"]] == 10 &&
            UiProbe.Notes.Contains(settings.Format("job.wisp", 10)),
            "the Wisp page has one setting and explains the resting visibility");
        Require(Draw(settings["skill.wisp-opacity"] + "+") && UiProbe.Notes.Contains(settings.Format("job.wisp", 11)) &&
            Draw("Reset this page") && UiProbe.Notes.Contains(settings.Format("job.wisp", 10)),
            "the Wisp explanation follows the edited percentage until the page is reset");
        BackToPage("Rat roles");
        OpenFeature("Puppeteer");
        Require(UiProbe.Steps.Count == 3 && UiProbe.Steps["Disguise cooldown (s)"] == 20 &&
            UiProbe.Steps["Disguise cost (%)"] == 5 && UiProbe.Scales["Fullness drain (%/s)"] == 10 &&
            UiProbe.Buttons.Contains("Back to Rat roles") && !JobSwitch(Job.Puppeteer).Value,
            "a disabled role still exposes its English controls and units");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("傀儡师") && !UiProbe.Notes.Contains("Puppeteer") &&
            UiProbe.Steps["伪装冷却（秒）"] == 20 && !Draw("Back to Rat roles") && !Draw("Disguise cooldown (s)+"),
            "the active detail, controls and dynamic parent button reject stale labels");
        BackToPage("老鼠职业");
        Require(!UiProbe.Toggles["傀儡师"] && !UiProbe.Toggles.ContainsKey("Puppeteer") &&
            Draw("傀儡师") && JobSwitch(Job.Puppeteer).Value, "the translated list preserves the edited switch");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        Require(UiProbe.Steps["技能鼠上限"] == 3, "translated navigation preserves the cap");
        BackToPage("职业与任务");
        OpenPage("厨师流派");
        locale.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains("Chef styles") && UiProbe.Toggles.Count == 8 && UiProbe.Steps.Count == 0 &&
            UiProbe.Toggles["Echo"] && UiProbe.Toggles["Warden"] && UiProbe.Toggles["Phantom"] &&
            UiProbe.Toggles["Shepherd"] && UiProbe.Toggles["Hunter"] &&
            UiProbe.Toggles["Gunslinger"] && UiProbe.Toggles["Exiler"] && UiProbe.Toggles["Gambler"],
            "the English style list enables all eight styles");
        OpenFeature("Exiler");
        Require(UiProbe.Notes.Contains(settings.Format("chef.exile", 30)) &&
            UiProbe.Notes.Contains(settings.Format("chef.exile-return", 20)) && UiProbe.Steps["Exile time limit (s)"] == 30 &&
            UiProbe.Steps["Fullness per mistake (%)"] == 20 && Draw("Exile time limit (s)+") && Draw("Fullness per mistake (%)-") &&
            UiProbe.Notes.Contains(settings.Format("chef.exile", 31)) && UiProbe.Notes.Contains(settings.Format("chef.exile-return", 19)) &&
            UiProbe.Notes.Any(note => note.Contains("19% Fullness")) && Draw("Reset this page"),
            "the English Exiler detail previews the edited deadline and cost per mistake");
        BackToPage("Chef styles");
        OpenFeature("Gunslinger");
        Require(UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 10, 3, 1.5)) &&
            UiProbe.Steps["Duel time limit (s)"] == 10 && UiProbe.Steps["Duel shots"] == 3 &&
            UiProbe.Steps["Stun on loss (s)"] == 15 && UiProbe.Scales["Stun on loss (s)"] == 10 &&
            UiProbe.Steps["Gun recall cooldown (s)"] == 90 && Draw("Gun recall cooldown (s)+") &&
            Skill(nameof(Tuning.GunRecallCd)).Value == 91 &&
            Draw("Duel time limit (s)+") && Draw("Duel shots+") && Draw("Stun on loss (s)-") &&
            UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 11, 4, 1.4)) &&
            UiProbe.Notes.Any(note => note.Contains("4 in 11s") && note.Contains("stunned for 1.4s")) &&
            Draw("Reset this page") && UiProbe.Steps["Gun recall cooldown (s)"] == 90 &&
            UiProbe.Steps["Stun on loss (s)"] == 15 && UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 10, 3, 1.5)),
            "the English Gunslinger page edits and resets recall, duel time, shots and fractional stun");
        BackToPage("Chef styles");
        OpenFeature("Echo");
        Require(UiProbe.Notes.Contains(settings.Format("chef.listen", 2.5)) && UiProbe.Steps[settings["skill.warning"]] == 5 &&
            UiProbe.Scales[settings["skill.warning"]] == 10 && UiProbe.Steps[settings["skill.listen-scan"]] == 25 &&
            UiProbe.Scales[settings["skill.listen-scan"]] == 10, "Echo separates the warning from listening time");
        Skill(nameof(Tuning.WarningTenths)).Value = 18;
        Skill(nameof(Tuning.ListenScanTenths)).Value = 15;
        Skill(nameof(Tuning.ListenRootTenths)).Value = 6;
        Draw();
        Require(UiProbe.Steps[settings["skill.warning"]] == 18 && UiProbe.Notes.Contains(settings.Format("chef.listen", 1.5)) &&
            Draw(settings["page.reset"]) &&
            UiProbe.Steps[settings["skill.warning"]] == 5 && Skill(nameof(Tuning.WarningTenths)).Value == 5 &&
            UiProbe.Steps[settings["skill.listen-scan"]] == 25 && Skill(nameof(Tuning.ListenRootTenths)).Value == 6,
            "resetting Echo restores the half-second warning and 2.5-second scan without changing the nested root");
        OpenPage("Second strike");
        Require(UiProbe.Notes.Contains(settings.Format("chef.listen-follow", 6)) && UiProbe.Steps.Count == 4 &&
            UiProbe.Steps[settings["skill.listen-follow"]] == 6 && UiProbe.Steps[settings["skill.listen-extra-cd"]] == 5 &&
            UiProbe.Scales[settings["skill.listen-cast"]] == 10 && UiProbe.Scales[settings["skill.listen-root"]] == 10 &&
            UiProbe.Steps[settings["skill.listen-root"]] == 6 && Draw(settings["page.reset"]) &&
            UiProbe.Steps[settings["skill.listen-root"]] == 12,
            "the second strike page independently restores the 1.2-second root");
        BackToPage("Echo");
        BackToPage("Chef styles");
        OpenFeature("Warden");
        Require(UiProbe.Notes.Contains(settings["chef.scarecrow"]) && UiProbe.Notes.Contains(settings["chef.return"]) &&
            UiProbe.Steps["Time to alert (s)"] == 6 &&
            UiProbe.Scales["Time to alert (s)"] == 10 && UiProbe.Steps[settings["skill.scarecrow"]] == 15 &&
            UiProbe.Steps["Patrol speed (m/s)"] == 16 && UiProbe.Scales["Patrol speed (m/s)"] == 10 &&
            UiProbe.Steps["Chase speed (m/s)"] == 28 && UiProbe.Scales["Chase speed (m/s)"] == 10,
            "the Warden detail distinguishes speed in tenths of m/s from alarm and lifetime settings");
        BackToPage("Chef styles");
        OpenFeature("Phantom");
        Require(UiProbe.Notes.Contains(settings.Format("chef.cloak", 8, 1.5, 1.5)) &&
            UiProbe.Notes.Contains(settings.Format("chef.cloak-move", 1, 50)) && UiProbe.Steps.Count == 5 &&
            UiProbe.Steps[settings["skill.cloak-slow"]] == 65 && UiProbe.Steps[settings["skill.cloak-speed"]] == 30 &&
            Draw(settings["skill.cloak-cd"] + "+") && Draw(settings["skill.cloak-enter"] + "-") &&
            Draw(settings["skill.cloak-exit"] + "+") && UiProbe.Notes.Contains(settings.Format("chef.cloak", 9, 1.4, 1.6)) &&
            Draw("Reset this page"), "Phantom previews separate fade times and the cooldown after revealing");
        BackToPage("Chef styles");
        OpenFeature("Shepherd");
        Require(UiProbe.Notes.Contains(settings.Format("chef.shepherd", 3)) &&
            UiProbe.Notes.Contains(settings.Format("chef.mole-food", 10)) && UiProbe.Steps[settings["skill.mole-boost"]] == 25 &&
            Draw("Teleport window after ping (s)+") && Skill(nameof(Tuning.MoleSwapTenths)).Value == 31 &&
            Draw(settings["skill.mole-food"] + "-") &&
            UiProbe.Notes.Contains(settings.Format("chef.shepherd", 3.1)) &&
            UiProbe.Notes.Contains(settings.Format("chef.mole-food", 9)) && Draw("Reset this page"),
            "Shepherd previews the fractional teleport window and the food needed to shorten a ping cooldown");
        BackToPage("Chef styles");
        OpenFeature("Hunter");
        Require(UiProbe.Notes.Contains(settings.Format("chef.hunter", 3)) && UiProbe.Notes.Contains(settings.Format("skill.hunt-note", 3)) &&
            UiProbe.Steps[settings["skill.hunt-interval"]] == 30 && UiProbe.Steps[settings["skill.hunt-marker"]] == 15 &&
            UiProbe.Steps["Hunt duration (s)"] == 20 && UiProbe.Steps["Drain per rat (%)"] == 15 &&
            Draw("Trail speed (%)+") && Skill(nameof(Tuning.HuntSpeed)).Value == 26,
            "the Hunter page distinguishes the duration, actual drain and trail bonus");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Steps["循迹加速（%）"] == 26 && Draw("循迹加速（%）-") && Skill(nameof(Tuning.HuntSpeed)).Value == 25,
            "changing language preserves the active trail speed setting");
        BackToPage("厨师流派");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        locale.CurrentLanguage = "English";
        Draw();
        OpenPage("Chef utilities");
        Require(UiProbe.Toggles[settings["host.cage"]] && UiProbe.Toggles["Hold breath"] &&
            UiProbe.Toggles["Cage hunger multiplier"] && UiProbe.Notes.Contains(settings["chef.cage-hunger"]) &&
            UiProbe.Steps.Count == 3 && UiProbe.Notes.Contains(settings.Format("chef.breath", .6f)) &&
            UiProbe.Notes.Contains(settings["chef.cage"]) && !UiProbe.Notes.Contains(settings["skill.chef-note"]),
            "English utilities retain the independent cage and breath settings");
        OpenPage("Base cooldowns");
        Require(UiProbe.Notes.Contains(settings["skill.chef-note"]) && UiProbe.Steps.Count == 3 &&
            settings["skill.chef-mid-cd"] == "10 rats (s)" && settings["skill.chef-large-cd"] == "13+ rats (s)" &&
            UiProbe.Steps[settings["skill.chef-large-cd"]] == 22 &&
            Draw(settings["skill.chef-mid-cd"] + "+") && Skill(nameof(Tuning.ChefMidCd)).Value == 27,
            "the English cooldown page edits the ten-rat value in seconds");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("基础冷却") && UiProbe.Notes.Contains(settings["skill.chef-note"]) &&
            settings["skill.chef-mid-cd"] == "10 只鼠（秒）" && settings["skill.chef-large-cd"] == "13 只鼠起（秒）" &&
            UiProbe.Steps[settings["skill.chef-mid-cd"]] == 27 && !Draw("Back to Chef utilities") &&
            Draw(settings["skill.chef-mid-cd"] + "-") && Skill(nameof(Tuning.ChefMidCd)).Value == 26,
            "changing language keeps the edited ten-rat value and replaces the old back button");
        BackToPage("厨师通用");
        locale.CurrentLanguage = "English";
        Draw();
        BackToPage("Versus roles");
        BackToPage("Roles & Tasks");
        OpenFeature("Task variants");
        Require(UiProbe.Toggles["Shuffle task sites"] && UiProbe.Toggles["Shuffle revive circle"] &&
            !UiProbe.Toggles.ContainsKey("Cage timing check") && UiProbe.Toggles.Count == 5 &&
            settings["map.lock-time"] == "Lock at 7 rats (s)" &&
            !UiProbe.Toggles["Task lock"] && !UiProbe.Steps.ContainsKey(settings["map.lock-time"]) &&
            !UiProbe.Toggles.ContainsKey("Traps & injuries") && !UiProbe.Toggles.ContainsKey("Mixed math puzzles"),
            "the task page keeps sites and timers separate from roles");
        Require(UiProbe.Buttons.SetEquals(new[] { "Back to Roles & Tasks", "Reset this page", "More tasks ›", "Shuffle task sites ›" }) &&
            !Draw("Task Variants"), "the English page exposes only the two supported detail links");
        OpenFeature("More tasks");
        Require(UiProbe.Toggles.Count == 5 && !UiProbe.Toggles["Prioritize extra tasks"] && UiProbe.Notes.Contains(settings["pool.draw"]) &&
            UiProbe.Notes.Contains(settings["pool.priority-note"]) && UiProbe.Toggles["Both microwaves"] &&
            UiProbe.Toggles["Both toilets"] && UiProbe.Toggles[HeistEnglish] &&
            !UiProbe.Toggles[RelightEnglish] && UiProbe.Notes.Contains(settings["pool.relight-note"]) &&
            UiProbe.Notes.Contains(settings["pool.heist-note"]) && UiProbe.Notes.Exists(n => n.Contains("Selected 3/4")) &&
            UiProbe.Notes.Exists(n => n.Contains("4 paper balls")) && Draw("Both toilets") && !MatchOption("GoalToilets").Value,
            "the English task page lists the approved tasks and priority");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("扩展任务池") && UiProbe.Notes.Contains(settings["pool.draw"]) &&
            !UiProbe.Toggles["堵住男女厕马桶"] && !UiProbe.Toggles[RelightChinese] &&
            UiProbe.Notes.Any(note => note.Contains("2/4")),
            "the translated task page preserves the two currently selected tasks");
        Require(!Draw(RelightEnglish) && !Draw("Both toilets") && !Draw("Back to Task variants"),
            "the translated task page rejects stale English input");
        Require(Draw("堵住男女厕马桶") && MatchOption("GoalToilets").Value,
            "the translated task page accepts the current Chinese task label");
        locale.CurrentLanguage = "English";
        Draw();
        BackToPage("Task variants");
        BackToPage("Roles & Tasks");
        OpenPage("Rat roles");
        OpenFeature("Brawler");
        Require(UiProbe.Steps.Count == 3 && UiProbe.Steps["Presses to escape"] == 8 &&
            UiProbe.Scales["Presses to escape"] == 1 && UiProbe.Steps["Free sprint (s)"] == 4 &&
            Draw("Presses to escape+") && Skill(nameof(Tuning.FighterTugs)).Value == 10,
            "the English Brawler page increases the escape requirement by one pair");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Steps["挣脱所需按键（次）"] == 10 && Draw("挣脱所需按键（次）-") &&
            Skill(nameof(Tuning.FighterTugs)).Value == 8,
            "changing language keeps the active two-press step and the selected threshold");
        BackToPage("老鼠职业");
        BackToPage("职业与任务");
        CheckIndependentTaskPages(settings);
        BackToRules();
    }
}
