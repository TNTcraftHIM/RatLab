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
                Require(UiProbe.Steps.ContainsKey("Player limit") &&
                    UiProbe.Toggles["Faster rescue"] && UiProbe.Toggles["Sudoku rescue"] && !UiProbe.Toggles.ContainsKey("数独开笼"),
                    "changing the game language refreshes QoL controls without changing their values");
            }
        }
        if (_advanced != null)
        {
            var hud = new TextTable(_advanced.GetType(), "hud");
            var names = new TextTable(_advanced.GetType(), "roles");
            Require(hud.Format("goals.lock", 15) == "Goals paused 15s" &&
                hud.Format("goals.paused", 15) == "Goals paused. Resuming in 15s." && names["job.mole"] == "Mole" &&
                names["job.strongman"] == "Strongman" && names["style.hunter"] == "Hunter" &&
                names["style.listen"] == "Echo" && names["style.scarecrow"] == "Warden" &&
                names["style.cloak"] == "Phantom" && names["style.bowler"] == "Bowler",
                "the advanced assembly embeds both its HUD and role names");
            Require(hud["round.mole"].Contains("Win with the chef") && hud["round.released"].Contains("rat team") &&
                hud["shepherd.vacant"].Contains("before they revive") && hud["round.recruited"].Contains("Mole recruited"),
                "English distinguishes a new ally, the replacement window and the former mole's return");
            Require(hud.Format("hunt.warning-capped", 4, 6).Contains("4 caged (only 3 count)") &&
                hud.Format("hunt.drain", 30).Contains("sprint") && !hud.Format("hunt.hunger", 30).Contains("sprint"),
                "English distinguishes the cage count, the cap and sprint immunity");
            locale.CurrentLanguage = "Chinese (Simplified)";
            Require(hud.Format("goals.lock", 1) == "任务暂停 1 秒" && hud.Format("goals.paused", 15) == "任务暂停，15 秒后继续",
                "the goal pause notice and the countdown use the local language and remaining seconds");
            Require(hud.Format("hunt.warning", 2, 6).Contains("笼内 2 只鼠") &&
                hud.Format("hunt.warning-capped", 4, 6).Contains("笼内 4 只鼠（按 3 只计）") &&
                hud.Format("hunt.drain", 30) == "饱食消耗、冲刺耗体 +30%" && hud.Format("hunt.hunger", 30) == "饱食消耗 +30%",
                "Chinese hunt captions explain the current cost and show the actual number of prisoners");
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
                "trap prompts and all three task captions load without a settings plugin");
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
            locale.CurrentLanguage = "English";
            if (_config != null)
                CheckTranslatedPages(locale, new TextTable(_advanced.GetType(), "settings"), names);
        }
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(api["page.back"] == "返回房间规则" && Bus.Sent.Count == sent,
            "restoring the language reloads the original captions without network traffic");
    }

    private static void CheckTranslatedPages(SokLoc locale, TextTable settings, TextTable names)
    {
        Draw();
        Require(UiProbe.Toggles["Advanced Versus"] && !UiProbe.Toggles.ContainsKey("进阶对抗"),
            "the home page switches languages without reopening settings");
        OpenPage("Rat Roles");
        Require(!UiProbe.Toggles.ContainsKey("Advanced Versus") && UiProbe.Toggles["Puppeteer"] &&
            UiProbe.Toggles["Brawler"] && UiProbe.Toggles["Wildcard"] && UiProbe.Toggles["Strongman"] &&
            UiProbe.Steps["Skilled rat cap"] == 3 && !Draw("傀儡师") && Draw("Puppeteer") && !JobSwitch(Job.Puppeteer).Value,
            "English captions operate the same stored roles and ignore stale Chinese clicks");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("老鼠职业") && !UiProbe.Notes.Contains("Rat Roles") &&
            !UiProbe.Toggles["傀儡师"] && !UiProbe.Toggles.ContainsKey("Puppeteer") && UiProbe.Steps["技能鼠上限"] == 3,
            "the active page title and option labels refresh while preserving its selection");
        Require(Draw("傀儡师") && JobSwitch(Job.Puppeteer).Value, "the original caption restores the same role");
        BackToRules();
        OpenPage("厨师流派");
        locale.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains("Chef Styles") && UiProbe.Toggles["Shepherd"] && UiProbe.Toggles["Bowler"] &&
            UiProbe.Toggles["Hunter"] && UiProbe.Notes.Contains(settings.Format("chef.hunter", 20)) &&
            UiProbe.Steps.Count == 2 && UiProbe.Steps["Time to alert (s)"] == 6 && UiProbe.Scales["Time to alert (s)"] == 10 &&
            UiProbe.Steps["Throw stun (s)"] == 35 && UiProbe.Scales["Throw stun (s)"] == 10 &&
            UiProbe.Toggles[settings["host.cage"]] && UiProbe.Notes.Contains(settings.Format("chef.listen", 1.8f)) &&
            UiProbe.Notes.Contains(settings.Format("chef.scarecrow", 10)),
            "translated styles, utilities and timing hints refresh on the selected chef page");
        Require(Draw("Back to room rules"), "the API return button uses the new language");
        Draw();
        OpenPage("Map & Goals");
        Require(UiProbe.Toggles["Enhanced traps"] && UiProbe.Toggles["Mixed math puzzles"] &&
            Draw("Back to room rules"), "the localized trap and computer switches preserve their values");
        Draw();
        OpenPage("Rush & Hunt");
        Require(UiProbe.Steps.Count == 8 && UiProbe.Steps["Rush cost"] == 35 && UiProbe.Steps["Tug cost"] == 5 &&
            UiProbe.Steps[settings["skill.escape"]] == 20 && UiProbe.Scales[settings["skill.escape"]] == 1 &&
            UiProbe.Steps["Hunt duration"] == 20 && UiProbe.Steps["Drain % per rat"] == 15 &&
            UiProbe.Steps["Chef knockback (m)"] == 35 && UiProbe.Scales["Chef knockback (m)"] == 10 &&
            Draw("Chef knockback (m)+") && Draw("Trail speed %+"),
            "English knockback and trail speed advance by one tenth of a meter and one percentage point");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Steps["击退厨师（米）"] == 36 && Draw("击退厨师（米）-") &&
            UiProbe.Steps["循迹加速 %"] == 26 && Draw("循迹加速 %-") && Skill(nameof(Tuning.HuntSpeed)).Value == 25,
            "changing language on the rush and hunt page preserves the active setting");
        BackToRules();
        locale.CurrentLanguage = "English";
        OpenPage("Chase Settings");
        Require(UiProbe.Steps.Count == 14 && UiProbe.Steps[settings.Format("skill.puppet-cd", names["job.puppeteer"])] == 20 &&
            UiProbe.Steps[settings["skill.mask-cost"]] == 5 && UiProbe.Scales[settings["skill.mask-drain"]] == 10,
            "a role-based caption and both hunger controls retain their units across languages");
        locale.CurrentLanguage = "Chinese (Simplified)";
        Draw();
        Require(UiProbe.Notes.Contains("追逐参数") && UiProbe.Steps["傀儡师冷却"] == 20,
            "skill names in the open page return to Chinese without a reload");
        BackToRules();
    }
}
