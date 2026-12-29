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
            Require(config["note.title"] == "Mod settings" && config.Format("note.open", "F8").Contains("F8"),
                "the config assembly provides its own lobby shortcut strings");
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
            Require(hud.Format("goals.lock", 15) == "Goals paused 15s" &&
                hud.Format("goals.paused", 15) == "Goals paused. Resuming in 15s." && names["job.mole"] == "Mole" &&
                names["job.fighter"] == "Brawler" && names["job.wisp"] == "Wisp" && names["style.hunter"] == "Hunter" &&
                names["style.listen"] == "Echo" && names["style.scarecrow"] == "Warden" &&
                names["style.cloak"] == "Phantom" && names["style.shepherd"] == "Shepherd" &&
                names["style.gunslinger"] == "Gunslinger" && names["style.exile"] == "Exiler",
                "the advanced assembly embeds both its HUD and role names");
            var intro = new TextTable(_advanced.GetType(), "intro");
            var choice = new TextTable(_advanced.GetType(), "choice");
            Require(choice["style.exile"].Contains("Banish") && hud["action.exile"] == "Banish" &&
                intro.Format("style.exile", "RT").Contains("RT"), "English uses the current Exiler binding");
            Require(choice["style.gunslinger"].Contains("bullet") &&
                intro.Format("style.gunslinger", "Shift").Contains("Shift") &&
                intro.Format("style.gunslinger.tip", "Shift", "Fire", 3).Contains("Fire") &&
                intro.Format("style.gunslinger.tip", "Shift", "Fire", 3).Contains("stunned for 3s") &&
                hud.Format("duel.active", 10, 3).Contains("Ammo 3") &&
                hud.Format("duel.timeout", 3).Contains("Stunned for 3s") &&
                hud.Format("duel.empty", 3).Contains("Gun dropped, ammo unchanged") &&
                hud.Format("duel.escape", 2.6).Contains("stunned for 2.6s") && hud["duel.win"].Contains("bullet"),
                "English describes the two bindings, the remaining duel shots, the stun and the real reward");
            Require(hud["round.mole"].Contains("Win with the chef") && hud["round.released"].Contains("rat team") &&
                hud["shepherd.vacant"].Contains("before they revive") && hud["round.recruited"].Contains("Mole recruited"),
                "English distinguishes a new ally, the replacement window and the former mole's return");
            Require(hud.Format("hunt.warning-capped", 4, 6).Contains("4 caged (only 3 count)") &&
                hud.Format("hunt.drain", 30).Contains("sprint") && !hud.Format("hunt.hunger", 30).Contains("sprint"),
                "English distinguishes the cage count, the cap and sprint immunity");
            CheckRoleIntros(intro, chinese: false);
            Require(hud["action.analyze"] == "Analyze track" &&
                intro.Format("job.trickster", "F").Contains("6 decoys") && intro["job.scout.tip"].Contains("Vigilance") &&
                intro.Format("job.scout", "F").Contains("nearest task"),
                "English names track analysis, six decoys and both scout abilities");
            Require(hud.Format("listen.warn-rat", 1.8).Contains("can move") && hud.Format("listen.rat", 1.5).Contains("Stay still") &&
                hud["listen.exposed"].Contains("after listening") && hud.Format("chef.listen", 1.8, 1.5).Contains("1.5"),
                "English distinguishes safe movement, listening and an exposed rat");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(names["style.exile"] == "放逐者" && choice["style.exile"].Contains("空手") &&
                intro.Format("style.exile", "左 Shift").Contains("左 Shift") && hud["action.exile"] == "放逐",
                "the same Exiler controls follow the language change");
            Require(names["style.gunslinger"] == "枪手" && choice["style.gunslinger"].Contains("持枪") &&
                intro.Format("style.gunslinger", "左 Shift").Contains("左 Shift") &&
                hud.Format("duel.active", 10, 3).Contains("剩 3 发") && hud["duel.win"].Contains("普通子弹") &&
                intro.Format("style.gunslinger.tip", "左 Shift", "开火", 3).Contains("掉枪并眩晕 3 秒") &&
                hud.Format("duel.escape", 3).Contains("厨师掉了枪，眩晕 3 秒") &&
                hud.Format("duel.empty", 3).Contains("枪已掉落，实弹不变") &&
                hud.Format("duel.timeout", 2.6).Contains("眩晕 2.6 秒") && hud["duel.miss"].Contains("仍可用"),
                "the same Chinese entries distinguish a missed challenge, running out of time and winning ammunition");
            Require(hud.Format("goals.lock", 1) == "任务暂停 1 秒" && hud.Format("goals.paused", 15) == "任务暂停，15 秒后继续",
                "the goal pause notice and the countdown use the local language and remaining seconds");
            Require(hud.Format("hunt.warning", 2, 6).Contains("笼内 2 只鼠") &&
                hud.Format("hunt.warning-capped", 4, 6).Contains("笼内 4 只鼠（按 3 只计）") &&
                hud.Format("hunt.drain", 30) == "饱食消耗、冲刺耗体 +30%" && hud.Format("hunt.hunger", 30) == "饱食消耗 +30%",
                "Chinese hunt captions explain the current cost and show the actual number of prisoners");
            CheckRoleIntros(intro, chinese: true);
            Require(hud["action.analyze"] == "分析脚印" &&
                intro.Format("job.trickster", "F").Contains("6 只分身") && intro["job.scout.tip"].Contains("警觉") &&
                intro.Format("job.scout", "F").Contains("最近的任务"),
                "the Chinese lesson names the passive separately from the scout's nearest-task scan");
            Require(hud.Format("listen.warn-rat", 1.8).Contains("还能走") && hud.Format("listen.rat", 1.5).Contains("别动") &&
                hud["listen.exposed"].Contains("监听结束后") && hud.Format("chef.listen", 1.8, 1.5).Contains("1.5"),
                "the Chinese warning, quiet period and detection notice give distinct instructions");
            Require(hud["round.mole"].Contains("和厨师一起赢") && hud["round.released"].Contains("回到鼠队") &&
                hud["shepherd.vacant"].Contains("复活前") && hud["round.recruited"].Contains("策反成功"),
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

    private static void CheckRoleIntros(TextTable intro, bool chinese)
    {
        void CheckLine(string key)
        {
            string line = intro.Format(key, "[Skill]", "[Use]", 17);
            Require(!string.IsNullOrWhiteSpace(line) && line.Any(c => c is >= '\u4e00' and <= '\u9fff') == chinese,
                $"the current language supplies an opening instruction for {key}");
        }

        void CheckPair(string key)
        {
            CheckLine(key);
            CheckLine(key + ".tip");
        }

        foreach (var job in JobDraw.Roles)
            if (job != Job.Wildcard)
                CheckPair("job." + job.ToString().ToLowerInvariant());
        foreach (var style in JobDraw.Styles)
            CheckPair("style." + style.ToString().ToLowerInvariant());
        CheckPair("job.none");
        CheckPair("job.mole");
        CheckPair("style.none");
        // Wildcard borrows the current skill's action, or job.gap, and supplies its own tip.
        CheckLine("job.gap");
        CheckLine("job.wildcard");
        CheckLine("job.glide-only");

        var exile = intro.Format("style.exile.tip", null, null, ExileState.MissCost * 100f);
        Require(exile.Contains(chinese ? "跳缝" : "Gap Jump") && exile.Contains(chinese ? "方向挑战" : "Direction Challenge") &&
            exile.Contains(chinese ? "各半" : "50/50") && exile.Contains("20%") && exile.Contains(chinese ? "3 次" : "3 misses"),
            "the Exiler sends a rat to one of two equally likely challenges with the same cost and miss limit");
        var glide = intro.Format("job.glider", "[Jump]", "[Sprint]");
        var glideOnly = intro.Format("job.glide-only", "[Jump]");
        Require(glide.Contains("[Jump]") && glide.Contains("[Sprint]") &&
            glide.Contains(chinese ? "俯冲" : "dive") && glide.Contains(chinese ? "拉升" : "climb") &&
            glideOnly.Contains("[Jump]") && glideOnly.Contains(chinese ? "俯冲" : "dive") &&
            glideOnly.Contains(chinese ? "拉升" : "climb"), "both Glider instructions describe pitch control");
        Require(intro.Format("job.wisp", "[Sprint]").Contains("[Sprint]") &&
            intro["job.wisp.tip"].Contains(chinese ? "进度" : "progress"),
            "Wisp holds Sprint while still and fades back into view as a rescue progresses");
        var hunt = intro.Format("style.hunter", "[Skill]", "[Use]", 17);
        var analysis = intro.Format("style.hunter.tip", "[Skill]", "[Use]", 17);
        Require(hunt.Contains("[Skill]") && hunt.Contains("17") && !hunt.Contains("[Use]") &&
            analysis.Contains("[Use]") && !analysis.Contains("[Skill]") &&
            analysis.Contains(chinese ? "3 秒" : "3s") && analysis.Contains(chinese ? "6 秒" : "6s"),
            "the Hunter starts with the skill binding, then uses a nearby track with the interact binding");
        var warden = intro.Format("style.scarecrow", "[Skill]") + intro["style.scarecrow.tip"];
        Require(warden.Contains("[Skill]") && warden.Contains(chinese ? "机器厨师" : "robot chef") &&
            warden.Contains(chinese ? "脚步" : "footsteps") && warden.Contains(chinese ? "心跳" : "heartbeat") &&
            warden.Contains(chinese ? "折返" : "return") && !warden.Contains(chinese ? "稻草人" : "scarecrow"),
            "the Warden sends a robot chef, shares its sound cues and can return to it");
        Require(intro.Format("job.none.tip", "[Taunt]").Contains("[Taunt]") &&
            intro.Format("job.wildcard", null, null, 41).Contains("41") &&
            intro.Format("job.fighter.tip", "[Taunt]", null, 24).Contains("24"),
            "ordinary rats, Wildcards and Brawlers use the current keys and rules");
    }

    private static void CheckTranslatedPages(SokLoc locale, TextTable settings)
    {
        Draw();
        Require(UiProbe.Buttons.Contains("Roles & Tasks") && !UiProbe.Buttons.Contains("职业与任务") &&
            UiProbe.Steps.Count == 0 && UiProbe.Toggles.Count == 0,
            "the module root switches languages without reopening settings");
        OpenPage("Roles & Tasks");
        Require(UiProbe.Toggles.Count == 2 && UiProbe.Toggles.TryGetValue("Versus Roles", out bool roles) && roles &&
            UiProbe.Toggles.TryGetValue("Vanilla Task Enhancements", out bool tasks) && tasks &&
            UiProbe.Buttons.Contains("Back to room rules") && !Draw("Enable Advanced Versus") && !Draw("职业对抗"),
            "only the two current English feature switches are actionable on the module home");
        OpenFeature("Versus Roles");
        Require(!UiProbe.Toggles["Roles for all"] && UiProbe.Toggles["Traps & injuries"] && !UiProbe.Toggles["Poisoned bait alert"] &&
            UiProbe.Notes.Contains(settings["map.poison-alarm"]) &&
            UiProbe.Steps["Skilled rat cap"] == 3 && UiProbe.Buttons.Contains("Back to Roles & Tasks") &&
            !UiProbe.Toggles.ContainsKey("Mixed math puzzles"), "the role page retains its cap and trap settings");
        OpenPage("Rat Roles");
        Require(!UiProbe.Toggles.ContainsKey("Versus Roles") && UiProbe.Toggles["Puppeteer"] &&
            UiProbe.Toggles["Brawler"] && UiProbe.Toggles["Wildcard"] && UiProbe.Toggles["Wisp"] && UiProbe.Toggles.Count == 10 &&
            UiProbe.Steps.Count == 0 && !Draw("傀儡师") && !Draw("傀儡师 ›") &&
            Draw("Puppeteer") && !JobSwitch(Job.Puppeteer).Value,
            "English quick switches ignore stale Chinese role and detail clicks");
        OpenFeature("Scout");
        Require(UiProbe.Notes.Contains(settings["job.scout.alert"]) && UiProbe.Steps.Count == 3,
            "the scout page explains passive visibility while retaining just the three active scan controls");
        BackToPage("Rat Roles");
        OpenFeature("Puppeteer");
        Require(UiProbe.Steps.Count == 3 && UiProbe.Steps["Disguise cooldown (s)"] == 20 &&
            UiProbe.Steps["Disguise cost (%)"] == 5 && UiProbe.Scales["Fullness drain (%/s)"] == 10 &&
            UiProbe.Buttons.Contains("Back to Rat Roles") && !JobSwitch(Job.Puppeteer).Value,
            "a disabled role still exposes its English controls and units");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("傀儡师") && !UiProbe.Notes.Contains("Puppeteer") &&
            UiProbe.Steps["伪装冷却（秒）"] == 20 && !Draw("Back to Rat Roles") && !Draw("Disguise cooldown (s)+"),
            "the active detail, controls and dynamic parent button reject stale labels");
        BackToPage("老鼠职业");
        Require(!UiProbe.Toggles["傀儡师"] && !UiProbe.Toggles.ContainsKey("Puppeteer") &&
            Draw("傀儡师") && JobSwitch(Job.Puppeteer).Value, "the translated list preserves the edited switch");
        BackToPage("职业对抗");
        Require(UiProbe.Steps["技能鼠上限"] == 3, "translated navigation preserves the cap");
        OpenPage("厨师流派");
        locale.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains("Chef Styles") && UiProbe.Toggles.Count == 7 && UiProbe.Steps.Count == 0 &&
            UiProbe.Toggles["Echo"] && UiProbe.Toggles["Warden"] && UiProbe.Toggles["Phantom"] &&
            UiProbe.Toggles["Shepherd"] && UiProbe.Toggles["Hunter"] &&
            UiProbe.Toggles["Gunslinger"] && UiProbe.Toggles["Exiler"],
            "the English style list enables all seven styles by default");
        OpenFeature("Exiler");
        Require(UiProbe.Notes.Contains(settings.Format("chef.exile", 30)) &&
            UiProbe.Notes.Contains(settings["chef.exile-return"]) && settings["chef.exile-return"].Contains("20%") &&
            !Draw("Reset this page"),
            "the English Exiler detail covers the deadline and return");
        BackToPage("Chef Styles");
        OpenFeature("Gunslinger");
        Require(UiProbe.Notes.Contains(settings.Format("chef.gunslinger", 10, 3, 3)) &&
            UiProbe.Notes.Exists(note => note.Contains("3 shots in 10s") && note.Contains("stunned for 3s")) && !Draw("Reset this page"),
            "the English Gunslinger detail describes the fixed time, shots and stun");
        BackToPage("Chef Styles");
        OpenFeature("Echo");
        Require(UiProbe.Notes.Contains(settings["chef.listen"]) && UiProbe.Steps[settings["skill.warning"]] == 18 &&
            UiProbe.Scales[settings["skill.warning"]] == 10, "the English echo detail displays the 1.8 s warning");
        BackToPage("Chef Styles");
        OpenFeature("Warden");
        Require(UiProbe.Notes.Contains(settings["chef.scarecrow"]) && UiProbe.Steps["Time to alert (s)"] == 6 &&
            UiProbe.Scales["Time to alert (s)"] == 10 && UiProbe.Steps[settings["skill.scarecrow"]] == 10,
            "the translated Warden detail retains the watch and lifetime units");
        BackToPage("Chef Styles");
        OpenFeature("Phantom");
        Require(UiProbe.Notes.Contains(settings.Format("chef.cloak", 8)) && !Draw("Reset this page"),
            "Phantom only describes its fixed recovery");
        BackToPage("Chef Styles");
        OpenFeature("Shepherd");
        Require(UiProbe.Notes.Contains(settings.Format("chef.shepherd", 3)) &&
            UiProbe.Notes.Contains(settings.Format("chef.mole-food", 10)) && !Draw("Reset this page"),
            "Shepherd describes both fixed rules without a reset");
        BackToPage("Chef Styles");
        OpenFeature("Hunter");
        Require(UiProbe.Notes.Contains(settings["chef.hunter"]) && UiProbe.Notes.Contains(settings["chef.hunter.analysis"]) &&
            UiProbe.Notes.Contains(settings.Format("skill.hunt-note", 3)) &&
            UiProbe.Steps["Hunt duration (s)"] == 20 && UiProbe.Steps["Drain per rat (%)"] == 15 &&
            Draw("Trail speed (%)+") && Skill(nameof(Tuning.HuntSpeed)).Value == 26,
            "the Hunter page distinguishes the duration, actual drain and trail bonus");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Steps["循迹加速（%）"] == 26 && Draw("循迹加速（%）-") && Skill(nameof(Tuning.HuntSpeed)).Value == 25,
            "changing language preserves the active trail speed setting");
        BackToPage("厨师流派");
        BackToPage("职业对抗");
        locale.CurrentLanguage = "English";
        Draw();
        OpenPage("Chef Utilities");
        Require(UiProbe.Toggles[settings["host.cage"]] && UiProbe.Toggles["Hold breath"] &&
            UiProbe.Steps.Count == 6 && UiProbe.Notes.Contains(settings.Format("chef.breath", .6f)),
            "English utilities retain the independent cage and breath settings");
        BackToPage("Versus Roles");
        BackToPage("Roles & Tasks");
        OpenFeature("Vanilla Task Enhancements");
        Require(UiProbe.Toggles["Shuffle goal sites"] && UiProbe.Toggles["Shuffle revive circle"] &&
            !UiProbe.Toggles["Goal lock"] && !UiProbe.Steps.ContainsKey("Lock time (s)") &&
            !UiProbe.Toggles.ContainsKey("Traps & injuries") && !UiProbe.Toggles.ContainsKey("Mixed math puzzles"),
            "the task page keeps sites and timers separate from roles");
        Require(!UiProbe.Buttons.Contains("Task Variants") && !Draw("Task Variants"),
            "the English page cannot open experimental settings");
        OpenFeature("More tasks");
        Require(UiProbe.Toggles.Count == 4 && !UiProbe.Toggles["Prioritize extra tasks"] &&
            UiProbe.Notes.Contains(settings["pool.priority-note"]) && UiProbe.Toggles["Both microwaves"] &&
            UiProbe.Toggles["Both toilets"] && UiProbe.Toggles[HeistEnglish] &&
            UiProbe.Notes.Contains(settings["pool.heist-note"]) && UiProbe.Notes.Exists(n => n.Contains("Selected 3/3")) &&
            UiProbe.Notes.Exists(n => n.Contains("4 paper balls")) && Draw("Both toilets") && !MatchOption("GoalToilets").Value,
            "the English task page lists all three tasks and priority");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("扩展任务池") && !UiProbe.Toggles["堵住男女厕马桶"] &&
            !Draw("Both toilets") && !Draw("Back to Vanilla Task Enhancements") &&
            Draw("堵住男女厕马桶") && MatchOption("GoalToilets").Value,
            "the translated task page preserves its selection and rejects stale English input");
        locale.CurrentLanguage = "English";
        Draw();
        BackToPage("Vanilla Task Enhancements");
        BackToPage("Roles & Tasks");
        OpenFeature("Versus Roles");
        OpenPage("Rat Roles");
        OpenFeature("Brawler");
        Require(UiProbe.Steps.Count == 3 && UiProbe.Steps["Presses to escape"] == 10 &&
            UiProbe.Scales["Presses to escape"] == 1 && UiProbe.Steps["Free sprint (s)"] == 4 &&
            Draw("Presses to escape+") && Skill(nameof(Tuning.FighterTugs)).Value == 12,
            "the English Brawler page increases the escape requirement by one pair");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Steps["挣脱所需按键（次）"] == 12 && Draw("挣脱所需按键（次）-") &&
            Skill(nameof(Tuning.FighterTugs)).Value == 10,
            "changing language keeps the active two-press step and the selected threshold");
        BackToPage("老鼠职业");
        BackToPage("职业对抗");
        BackToPage("职业与任务");
        CheckIndependentTaskPages(settings);
        BackToRules();
    }
}
