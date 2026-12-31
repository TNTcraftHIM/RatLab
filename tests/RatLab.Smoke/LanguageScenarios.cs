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
            Require(hud.Format("goals.lock", 15) == "Tasks paused 15s" && mole["mole"] == "Mole" &&
                Registered("Fighter").Words["fighter"] == "Brawler" && Registered("Hunter").Words["hunter"] == "Hunter" &&
                scarecrow["scarecrow"] == "Warden" &&
                scarecrow["scarecrow.card"].Contains("Robot chef") && scarecrow["scarecrow.action"] == "Send robot chef" &&
                Registered("Cloak").Words["cloak"] == "Phantom" && shepherd["shepherd"] == "Shepherd" &&
                names["style.gunslinger"] == "Gunslinger" && exile["exile"] == "Exiler",
                "the advanced assembly embeds both its HUD and role names");
            var intro = new TextTable(_advanced.GetType(), "intro");
            var choice = new TextTable(_advanced.GetType(), "choice");
            Require(exile["exile.card"].Contains("Banish") && exile["exile.action"] == "Banish" &&
                exile["exile.use"].Contains("{key}") && exile["exile.use"].Contains("{time}s"),
                "English uses the current Exiler binding");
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
                shepherd["shepherd.vacant"].Contains("recruit another") && hud["round.recruited"].Contains("Mole recruited") &&
                hud["shepherd.down"].Contains("Ping cooldown reset") && shepherd["shepherd.replace-mole"] == "Replace Mole",
                "English distinguishes an active replacement from a death that refreshes the report");
            Require(hud.Format("hunt.warning-capped", 4, 6).Contains("4 caged (only 3 count)") &&
                hud.Format("hunt.drain", 30).Contains("sprint") && !hud.Format("hunt.hunger", 30).Contains("sprint"),
                "English distinguishes the cage count, the cap and sprint immunity");
            CheckRoleIntros(intro, hud, chinese: false);
            Require(Registered("Hunter").Words["hunter.analyze-action"] == "Analyze track" &&
                Registered("Trickster").Words["trickster.use"].Contains("6 decoys") && Registered("Scout").Words["scout.tip"].Contains("Vigilance") &&
                Registered("Scout").Words["scout.use"].Contains("nearest task"),
                "English names track analysis, six decoys and both scout abilities");
            var echo = Registered("Listen").Words;
            float warning = Tuning.Defaults.WarningTenths / 10f;
            float scan = Tuning.Defaults.ListenScanTenths / 10f;
            Require(echo["listen"] == "Echo" && echo["listen.card"].Contains("footsteps") && echo["listen.action"] == "Strike pot" &&
                hud.Format("listen.warn-rat", warning).Contains("can move for 0.5s") &&
                hud.Format("listen.rat", scan).Contains("Stay still") && hud.Format("listen.exposed", 8).Contains("again now") &&
                hud.Format("listen.exposed", 8).Contains("8s") && echo["listen.ready"].Contains("{warning}s, then listen for {scan}s") &&
                echo["listen.follow"].Contains("{root}s"),
                "English distinguishes safe movement, listening and an exposed rat");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(exile["exile"] == "放逐者" && exile["exile.card"].Contains("空手") &&
                exile["exile.use"].Contains("{key}") && exile["exile.use"].Contains("{time} 秒") &&
                exile["exile.action"] == "放逐",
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
            Require(Registered("Hunter").Words["hunter.analyze-action"] == "分析脚印" &&
                Registered("Trickster").Words["trickster.use"].Contains("6 只分身") && Registered("Scout").Words["scout.tip"].Contains("警觉") &&
                Registered("Scout").Words["scout.use"].Contains("最近的任务"),
                "the Chinese lesson names the passive separately from the scout's nearest-task scan");
            Require(echo["listen"] == "循声者" && echo["listen.card"].Contains("敲锅") && echo["listen.action"] == "敲锅" &&
                hud.Format("listen.warn-rat", warning).Contains("还能走 0.5 秒") &&
                hud.Format("listen.rat", scan).Contains("别动") && hud.Format("listen.exposed", 8).Contains("现在就能再敲") &&
                hud.Format("listen.exposed", 8).Contains("8 秒") &&
                echo["listen.ready"].Contains("预警 {warning} 秒，再监听 {scan} 秒") &&
                echo["listen.follow"].Contains("{root} 秒"),
                "the Chinese warning, quiet period and detection notice give distinct instructions");
            Require(hud["round.mole"].Contains("和厨师一起赢") && hud["round.released"].Contains("回到鼠队") &&
                shepherd["shepherd.vacant"].Contains("可再策反") && hud["round.recruited"].Contains("策反成功") &&
                hud["shepherd.down"].Contains("报点冷却已重置") && shepherd["shepherd.replace-mole"] == "换内鬼",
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
        Require(api["lobby.back"] == "返回模组状态" && Bus.Sent.Count == sent,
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
        {
            var lines = role.Passive ? new[] { ".use" } : new[] { ".use", ".tip" };
            Require(lines.All(line => role.Words[role.Name + line].Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese),
                $"the current language supplies the opening instructions of the registered {role.Name}");
        }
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
        CheckPair("style.none");
        // Wildcard borrows the current skill's action, or job.gap, and supplies its own tip.
        CheckLine("job.gap");

        var duel = intro.Format("style.gunslinger", "[Skill]", "[Use]", 16, 5);
        Require(duel.Contains(chinese ? "16 秒" : "16s") && duel.Contains(chinese ? "5 发" : "ammo 5") &&
            !duel.Contains("[Use]"), "the Gunslinger sees the duel duration and separate ammunition before shooting");
        var exile = Registered("Exile").Words;
        string laser = chinese ? "激光" : "laser", ring = chinese ? "圈" : "ring";
        Require(hud["duel.aim"].Contains(laser) && duel.Contains(laser) &&
            hud.Format("duel.shoot", "[Fire]").Contains(chinese ? "对准鼠按 [Fire]" : "Aim at the rat and press [Fire]"),
            "the Gunslinger is told about the laser, and actual shooting still asks for the crosshair on the rat");
        Require(exile["exile.aim"].Contains(ring) && exile["exile.use"].Contains(ring),
            "the Exiler drops a ring instead of picking a rat");
        Require(exile["exile.failed"] == (chinese ? "闯关失败，鼠已回场" : "The rat failed the trial and is back.") &&
            exile["exile.tip"].Contains(chinese ? "回场点 3 秒" : "return spot for 3s"),
            "the Exiler sees the failed trial notice and a three-second return marker");
        Require(exile["exile.use"].Contains(chinese ? "{time} 秒" : "{time}s") &&
            exile["exile.tip"].Contains(chinese ? "跳缝" : "Gap Jump") && exile["exile.tip"].Contains(chinese ? "方向挑战" : "Direction Challenge") &&
            exile["exile.tip"].Contains(chinese ? "各半" : "50/50") && exile["exile.tip"].Contains("{cost}%") &&
            exile["exile.tip"].Contains(chinese ? "3 次" : "3 misses") &&
            hud.Format("orders.card-mistakes", 1, 3, 13).Contains("13%"),
            "the Exiler sends a rat to one of two equally likely challenges with the same cost and miss limit");
        var glider = Registered("Glider").Words;
        string glide = glider["glider.use"], glideOnly = glider["glider.glide-only"], glideTip = glider["glider.tip"];
        Require(glide.Contains("{Jump}") && glide.Contains("{Sprint}") &&
            glide.Contains(chinese ? "俯冲" : "dive") && glide.Contains(chinese ? "拉升" : "climb") &&
            glideOnly.Contains("{Jump}") && !glideOnly.Contains("{Sprint}") &&
            glideOnly.Contains(chinese ? "俯冲" : "dive") && glideOnly.Contains(chinese ? "拉升" : "climb") &&
            glideTip.Contains("{Jump}") && glideTip.Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese,
            "both Glider instructions describe pitch control and the tip uses the current language");
        var wisp = Registered("Wisp").Words;
        Require(wisp["wisp.use"].Contains("{Prone}") && wisp["wisp.use"].Contains("{opacity}%") &&
            wisp["wisp.walk"].Contains("{Prone}") && wisp["wisp.quiet"].Contains("{Prone}") &&
            wisp["wisp.quiet"].Contains(chinese ? "没有脚步声" : "no footsteps") &&
            wisp["wisp.tip"].Contains(chinese ? "长按" : "Holding"),
            "Wisp learns the quiet step key, how to leave it and that every held action reveals it");
        var cloak = Registered("Cloak").Words;
        var echo = Registered("Listen").Words;
        Require(cloak["cloak.ready"].Contains(chinese ? "{cooldown} 秒" : "{cooldown}s") &&
            cloak["cloak.exit-hint"].Contains("{Interact_Use}") &&
            echo["listen.tip"].Contains(chinese ? "{follow-window} 秒" : "{follow-window}s") &&
            echo["listen.follow"].Contains(chinese ? "{root} 秒" : "{root}s") &&
            echo["listen.follow"].Contains(chinese ? "+{extra-cd} 秒" : "+{extra-cd}s"),
            "cloak recovery, the second strike window, root time and extra cooldown use the supplied values");
        var shepherdWords = Registered("Shepherd").Words;
        var moleWords = Registered("Mole").Words;
        foreach (string id in new[] { "cage.teach" })
            foreach (string key in new[] { "Mouse 4", "D-Pad Left" })
                Require(hud.Format(id, key).Contains(key),
                    $"{id} shows the supplied keyboard or gamepad binding in the current language");
        Require(shepherdWords["shepherd.replace"].Contains("{Interact_Use}") &&
            shepherdWords["shepherd.ready"].Contains("{key}"),
            "Shepherd prompts name the release and skill bindings in the current language");
        string jumpWindow = chinese ? "4.7 秒" : "4.7s";
        Require(hud.Format("shepherd.callout-ready", 4.7, "RT").Contains("RT") &&
            hud.Format("shepherd.callout-blocked", 4.7, "RT").Contains(jumpWindow) &&
            hud.Format("shepherd.callout-hands", 4.7, "RT").Contains("RT") &&
            hud.Format("shepherd.callout-busy", 4.7, "RT").Contains(jumpWindow) &&
            hud.Format("shepherd.callout-unbound", 4.7, "RT").Contains(jumpWindow),
            "the Shepherd callout uses the device binding and the remaining jump time");
        string destination = chinese ? "最近的可用报点" : "closest safe ping";
        Require(shepherdWords["shepherd.nearest"].ToLowerInvariant() == destination &&
            hud.Format("shepherd.callout-ready", 4.7, "RT").Contains(destination),
            "the target caption and ready callout agree that only a safe ping is selected");
        var teleport = shepherdWords["shepherd.tip"];
        Require(teleport.Contains("{swap}") && teleport.Contains(destination) && teleport.Contains("{key}") &&
            shepherdWords["shepherd.pace"].Contains("{swap}") && shepherdWords["shepherd.window"].Contains("{swap}") &&
            shepherdWords.Format("shepherd.jump", 4.7).Contains(jumpWindow) &&
            moleWords.Format("mole.meal", 19).Contains("19%"),
            "the Shepherd's lesson and HUD agree on the nearest safe ping, the window and the independent approach bonus");
        Require(shepherdWords["shepherd.jump-action"] == (chinese ? "传送到报点" : "Teleport to ping") &&
            hud.Format("shepherd.callout-ready", 4.7, "[Skill]").Contains(chinese ? "传送" : "Teleport") &&
            teleport.Contains(chinese ? "可带枪" : "gun or item") &&
            teleport.Contains(chinese ? "不能带鼠" : "leave the rat") &&
            shepherdWords["shepherd.jumped"].Contains(chinese ? "已传送" : "Teleported") &&
            shepherdWords["shepherd.blocked"].Contains(chinese ? "重试" : "Try again") &&
            moleWords["mole.tip"].Contains(chinese ? "更快报点" : "ping sooner") &&
            moleWords["mole.tip"].Contains(chinese ? "不掉物" : "keep your item"),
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
        var hunter = Registered("Hunter").Words;
        var tracks = hud.Format("hunt.preview-tracks", 7.5, 40);
        var silent = hud.Format("hunt.preview-both", 2.5);
        Require(tracks.Contains(chinese ? "7.5 秒" : "7.5s") && tracks.Contains("40%") &&
            tracks.Contains(chinese ? "空手" : "empty-handed") && silent.Contains(chinese ? "2.5 秒" : "2.5s") &&
            silent.Contains(chinese ? "脚步和心跳静音" : "Silent steps and heartbeat"),
            "the Hunter preview shows track duration, empty-handed speed, cooldown savings and both silenced cues");
        Require(hunter["hunter.use"].Contains("{key}") && hunter["hunter.use"].Contains("{time}") &&
            !hunter["hunter.use"].Contains("{Interact_Use}") &&
            hunter["hunter.tip"].Contains("{Interact_Use}") && !hunter["hunter.tip"].Contains("{key}") &&
            hunter["hunter.tip"].Contains("{interval}") && hunter["hunter.tip"].Contains("{0}"),
            "the Hunter starts with the skill binding, then uses a nearby track with the interact binding");
        var scarecrow = Registered("Scarecrow").Words;
        var warden = scarecrow["scarecrow.use"];
        var handoff = scarecrow["scarecrow.tip"];
        Require(warden.Contains("{key}") && warden.Contains(chinese ? "机器厨师" : "robot chef") &&
            handoff.Contains("{Interact_Use}") && handoff.Contains(chinese ? "接手" : "take over") &&
            handoff.Contains("{key}") && handoff.Contains(chinese ? "折返" : "return") &&
            hud.Format("sentry.take", "[Use]").Contains("[Use]") &&
            hud["sentry.held"].Contains(chinese ? "抓住" : "caught") &&
            hud.Format("sentry.watched", .6).Contains(chinese ? "0.6 秒" : "0.6s") &&
            hud["hunt.silent"].Contains(chinese ? "静音" : "Silent"),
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
            Registered("Scout").Words["scout.note"].Contains(chinese ? "0 秒" : "0s delay"),
            "both languages explain that a zero delay refills right away");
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
            !UiProbe.Toggles["Roles for all"] && UiProbe.Toggles["Traps & injuries"] &&
            UiProbe.Toggles["Poisoned bait alert"] && UiProbe.Toggles["Quick poisoning"] &&
            UiProbe.Toggles["Cage timing check"] && UiProbe.Toggles["Cage hunger multiplier"] &&
            UiProbe.Toggles["Poison-coated traps"] && UiProbe.Steps["Skilled rat cap"] == 3 &&
            UiProbe.Steps["Trap poison timer (s)"] == 45 &&
            !Draw("Enable Advanced Versus") && !Draw("职业对抗") && !Draw("任务异化") &&
            !UiProbe.Toggles.ContainsKey("Mixed math puzzles"),
            "the English Match sheet exposes both masters, the cap, cage checks and harm controls");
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
        Require(UiProbe.Steps["Spirit refill delay (s)"] == 0 && UiProbe.Steps[settings["skill.spirit-refill"]] == 3 &&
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
            UiProbe.Steps["Disguise cost (%)"] == 5 && UiProbe.Scales["Fullness drain (%/s)"] == 10 &&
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
        Require(UiProbe.Steps["技能鼠上限"] == 3, "translated navigation preserves the cap");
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
            UiProbe.Steps["Exile time limit (s)"] == 30 && UiProbe.Steps["Fullness per mistake (%)"] == 20 &&
            UiProbe.Steps["Ring diameter (rat widths)"] == 20 && UiProbe.Scales["Ring diameter (rat widths)"] == 10 &&
            UiProbe.Steps["Ring linger (s)"] == 5 && UiProbe.Scales["Ring linger (s)"] == 10 &&
            Draw("Exile time limit (s)+") && Draw("Fullness per mistake (%)-") &&
            Skill("exile.time").Value == 31 && Skill("exile.cost").Value == 19,
            "the English Exiler pane edits its registered deadline and mistake cost");
        ResetEntry();
        Require(Skill("exile.time").Value == 30 && Skill("exile.cost").Value == 20,
            "resetting the Exiler entry restores its registered defaults");
        Pick("Gunslinger");
        Require(UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 10, 3, 1.5)) &&
            UiProbe.Steps["Duel time limit (s)"] == 10 && UiProbe.Steps["Duel shots"] == 3 &&
            UiProbe.Steps["Stun on loss (s)"] == 15 && UiProbe.Scales["Stun on loss (s)"] == 10 &&
            UiProbe.Steps["Gun recall cooldown (s)"] == 90 && Draw("Gun recall cooldown (s)+") &&
            Skill(nameof(Tuning.GunRecallCd)).Value == 91 &&
            Draw("Duel time limit (s)+") && Draw("Duel shots+") && Draw("Stun on loss (s)-"),
            "the English Gunslinger pane edits recall, duel time, shots and fractional stun");
        Draw();
        Require(UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 11, 4, 1.4)) &&
            UiProbe.Notes.Any(note => note.Contains("4 in 11s") && note.Contains("stunned for 1.4s")),
            "the English Gunslinger note refreshes with the edited duel time, shots and stun");
        ResetEntry();
        Require(UiProbe.Steps["Gun recall cooldown (s)"] == 90 && UiProbe.Steps["Stun on loss (s)"] == 15 &&
            UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 10, 3, 1.5)),
            "resetting Gunslinger restores all four timers and the preview note");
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
        Require(UiProbe.Notes.Contains(wardenWords["scarecrow.note"]) &&
            UiProbe.Steps["Time to alert (s)"] == 6 &&
            UiProbe.Scales["Time to alert (s)"] == 10 && UiProbe.Steps[wardenWords["scarecrow.duration"]] == 15 &&
            UiProbe.Steps["Patrol speed (m/s)"] == 16 && UiProbe.Scales["Patrol speed (m/s)"] == 10 &&
            UiProbe.Steps["Chase speed (m/s)"] == 28 && UiProbe.Scales["Chase speed (m/s)"] == 10,
            "the Warden detail distinguishes speed in tenths of m/s from alarm and lifetime settings");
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
            UiProbe.Steps[shepherdPanel["shepherd.boost"]] == 25 &&
            Draw("Teleport window after ping (s)+") && Skill("shepherd.swap").Value == 31 &&
            Draw(shepherdPanel["shepherd.food"] + "-") && Skill("shepherd.food").Value == 9,
            "Shepherd edits the fractional teleport window and updates the food setting");
        ResetEntry();
        Require(Skill("shepherd.swap").Value == 30 && Skill("shepherd.food").Value == 10,
            "resetting Shepherd restores its defaults");
        Pick("Hunter");
        var hunterWords = Registered("Hunter").Words;
        Require(UiProbe.Notes.Contains(hunterWords["hunter.note"]) &&
            UiProbe.Steps[hunterWords["hunter.interval"]] == 30 && UiProbe.Steps[hunterWords["hunter.marker"]] == 15 &&
            UiProbe.Steps["Hunt duration (s)"] == 20 && UiProbe.Steps["Drain per rat (%)"] == 15 &&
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
        Require(UiProbe.Toggles[settings["host.cage"]] && UiProbe.Toggles["Hold breath"] &&
            UiProbe.Toggles["Carry speed boost"] && !UiProbe.Toggles.ContainsKey("Cage hunger multiplier") &&
            UiProbe.PageRows.Contains("Base cooldowns") && UiProbe.Steps.Count == 6 &&
            settings["skill.chef-mid-cd"] == "10 rats (s)" && settings["skill.chef-large-cd"] == "13+ rats (s)" &&
            UiProbe.Steps[settings["skill.chef-large-cd"]] == 22 &&
            Draw(settings["skill.chef-mid-cd"] + "+") && Skill(nameof(Tuning.ChefMidCd)).Value == 27,
            "English utilities embeds Base cooldowns and edits the ten-rat value in seconds");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Pane == "厨师通用" && UiProbe.PageRows.Contains("基础冷却") &&
            settings["skill.chef-mid-cd"] == "10 只鼠（秒）" && settings["skill.chef-large-cd"] == "13 只鼠起（秒）" &&
            UiProbe.Steps[settings["skill.chef-mid-cd"]] == 27 && !Draw("10 rats (s)-") &&
            Draw(settings["skill.chef-mid-cd"] + "-") && Skill(nameof(Tuning.ChefMidCd)).Value == 26,
            "changing language keeps the edited ten-rat value and rejects stale English labels");
        locale.CurrentLanguage = "English";
        Draw();
        OpenTab("tasks");
        CheckTaskOrder();
        Require(UiProbe.Toggles["Shuffle task sites"] && UiProbe.Toggles["Shuffle revive circle"] &&
            !UiProbe.Toggles.ContainsKey("Cage timing check") && UiProbe.Toggles.Count == 13 &&
            settings["map.lock-time"] == "Lock at 7 rats (s)" &&
            !UiProbe.Toggles["Task lock"] && !UiProbe.Steps.ContainsKey(settings["map.lock-time"]) &&
            !UiProbe.Toggles.ContainsKey("Traps & injuries") && !UiProbe.Toggles.ContainsKey("Mixed math puzzles") &&
            !UiProbe.Toggles["Prioritize extra tasks"] && UiProbe.Toggles["Both microwaves"] &&
            UiProbe.Toggles["Both toilets"] && UiProbe.Toggles[HeistEnglish] && !UiProbe.Toggles[RelightEnglish] &&
            Draw("Both toilets") && !MatchOption("GoalToilets").Value,
            "the English Tasks sheet lists all thirteen task toggles and keeps role controls separate");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Tab == "任务" && !UiProbe.Toggles["堵住男女厕马桶"] && !UiProbe.Toggles[RelightChinese] &&
            !Draw(RelightEnglish) && !Draw("Both toilets") &&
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
