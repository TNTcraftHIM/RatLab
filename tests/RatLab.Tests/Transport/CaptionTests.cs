using System;
using System.Collections.Generic;
using RatLab.API;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class CaptionTests : IDisposable
{
    private readonly TextTable _settings = new(typeof(CaptionTests), "settings");
    private readonly Dictionary<string, TextTable> _tables;

    public CaptionTests()
    {
        _tables = new() { [""] = _settings };
        SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };
    }

    private static (TextTable Primary, TextTable Secondary, Dictionary<string, TextTable> Tables) SyntheticTables()
    {
        var primary = new TextTable("sample",
            "key\tChinese (Simplified)\tEnglish",
            "role.alpha\t滑行穿过通道。\tGlide across the hall.",
            "note.draw\t抽到 {0} 个职业，余 {1} 个。\tDraw {0} roles with {1} left.",
            "note.single\t当前 {0} 只鼠都有职业，其中{1}共 {2} 只。\tAll {0} rats get roles. {1} fills {2} slots.");
        var secondary = new TextTable("cards",
            "key\tChinese (Simplified)\tEnglish",
            "role.alpha\t甲鼠\tAlpha",
            "role.beta\t乙鼠\tBeta");
        return (primary, secondary, new Dictionary<string, TextTable> { [""] = primary, ["cards"] = secondary });
    }

    public void Dispose() => SokLoc.instance = null;

    [Fact]
    public void MissingPlayerNameFitsEveryRoomChallengeCompletionInTheLocalLanguage()
    {
        var rooms = new TextTable(typeof(CaptionTests), "rooms");
        foreach (string key in new[] { "rooms.bell-complete", "rooms.sink-complete", "rooms.remix-alarm-complete" })
        {
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            Assert.StartsWith("一只老鼠", rooms.Format(key, rooms["rooms.rat"]));
            SokLoc.instance.CurrentLanguage = "English";
            Assert.StartsWith("A rat ", rooms.Format(key, rooms["rooms.rat"]));
        }
    }

    [Fact]
    public void CageMoveRetryUsesTheReadersLanguage()
    {
        var hud = new TextTable(typeof(CaptionTests), "hud");
        Assert.Equal("没有空位，松开再试", hud["cage.no-site"]);
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("No open spot. Release and try again.", hud["cage.no-site"]);
    }

    [Fact]
    public void BaseCooldownsExplainHowStartingRatCountsBetweenSettingsAreHandled()
    {
        var page = _settings.Label("page.cooldowns");
        var note = _settings.Label("skill.chef-note");
        Assert.Equal("基础冷却", page.Value);
        Assert.Contains("开局鼠数", note.Value);
        Assert.Contains("7、10、13 只的设定值之间均匀过渡", note.Value);
        Assert.Contains("循声者、守望者、追猎者、枪手决斗、放逐者和内鬼报点", note.Value);
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Base cooldowns", Caption.Localize(_tables, page.Tag(_settings), page.Value, false));
        var english = Caption.Localize(_tables, note.Tag(_settings), note.Value, true);
        Assert.Contains("Starting rat count", english);
        Assert.Contains("Echo, Warden, Hunter, Gunslinger duels, Exiler and Mole pings", english);
        Assert.Contains("evenly between the settings for 7, 10 and 13 rats", english);
        Assert.Equal(english, Caption.ExpandNote(_tables, note.Tag(_settings)));
        Assert.Equal("1–7 rats (s)", Caption.Localize(_tables, "skill.chef-cd", "1～7 只鼠（秒）", false));
        Assert.Equal("10 rats (s)", Caption.Localize(_tables, "skill.chef-mid-cd", "10 只鼠（秒）", false));
        Assert.Equal("13+ rats (s)", Caption.Localize(_tables, "skill.chef-large-cd", "13 只鼠起（秒）", false));
    }

    [Fact]
    public void GoalLockLabelsKeepTheSevenRatSettingAndFinalStar()
    {
        var note = _settings.Label("map.lock-trigger");
        var config = _settings.Label("host.lock-description");
        Assert.Contains("开局鼠越多，暂停越久", note.Value);
        Assert.Contains("设为 30 秒时，1、7、15 只鼠分别停 27、30、34 秒", note.Value);
        Assert.Contains("最后一星照常结算", note.Value);
        Assert.Contains("开局 7 只鼠", config.Value);
        Assert.Contains("1/60", config.Value);
        Assert.Contains("四舍五入后限 1～60 秒", config.Value);
        Assert.Contains("1、7、15 只鼠分别锁 27、30、34 秒", config.Value);
        Assert.Contains("最后一星照常结算", config.Value);

        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Lock at 7 rats (s)", Caption.Localize(_tables, "map.lock-time", "7 只鼠锁定（秒）", false));
        var english = Caption.Localize(_tables, note.Tag(_settings), note.Value, true);
        Assert.Equal(english, Caption.ExpandNote(_tables, note.Tag(_settings)));
        Assert.Contains("More starting rats mean a longer pause", english);
        Assert.Contains("A 30s setting gives 27, 30 or 34s for 1, 7 or 15 rats", english);
        Assert.Contains("last star still counts", english);

        var description = _settings["host.lock-description"];
        Assert.Contains("7 starting rats", description);
        Assert.Contains("1/60", description);
        Assert.Contains("1–60", description);
        Assert.Contains("1, 7 and 15 rats are 27, 30 and 34s", description);
        Assert.Contains("last star still counts", description);
    }

    [Fact]
    public void CageHungerCaptionsKeepTheThreeTiersInBothLanguages()
    {
        var hud = new TextTable(typeof(CaptionTests), "hud");
        var label = _settings.Label("host.cage-hunger");
        Assert.Equal("笼内饥饿加速", label.Value);
        Assert.Contains("×2", hud.Format("cage.hunger", 1, 2));
        Assert.Contains("×4", hud.Format("cage.hunger", 2, 4));
        Assert.Contains("至少 3 次", hud.Format("cage.hunger-cap", 3, 6));
        Assert.Contains("×6", hud.Format("cage.hunger-cap", 3, 6));
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Cage hunger multiplier", Caption.Localize(_tables, label.Tag(_settings), label.Value, false));
        Assert.Contains("×2", hud.Format("cage.hunger", 1, 2));
        Assert.Contains("×4", hud.Format("cage.hunger", 2, 4));
        Assert.Contains("3+", hud.Format("cage.hunger-cap", 3, 6));
        Assert.Contains("×6", hud.Format("cage.hunger-cap", 3, 6));
    }

    [Fact]
    public void BothDuelistsSeeTheRewardAndTheRatPromptsIdentifyEligibleTargets()
    {
        var hud = new TextTable(typeof(CaptionTests), "hud");
        var duel = new TextTable(typeof(CaptionTests), "gunslinger");
        foreach (string key in new[] { "gunslinger.win", "gunslinger.hit" })
            Assert.Contains("2 发子弹", duel.Format(key, 2));
        Assert.Contains("可借", hud["spirit.ready"]);
        var puppeteer = new TextTable(typeof(CaptionTests), "puppeteer");
        Assert.Contains("昏迷", puppeteer["puppeteer.use"]);
        Assert.Contains("一次抓捕", puppeteer["puppeteer.ready"]);
        SokLoc.instance.CurrentLanguage = "English";
        foreach (string key in new[] { "gunslinger.win", "gunslinger.hit" })
            Assert.Contains("2 bullets", duel.Format(key, 2));
        Assert.Contains("possessed", hud["spirit.ready"]);
        Assert.Contains("Stunned", puppeteer["puppeteer.use"]);
        Assert.Contains("one grab", puppeteer["puppeteer.ready"]);
    }

    [Fact]
    public void BothLanguagesDescribeTheBalanceResetAndConfirmWhenItIsCurrent()
    {
        Assert.Equal("应用本版平衡（14 项）", _settings["skill.rebalance"]);
        var current = _settings.Label("skill.rebalance-current");
        Assert.Equal("已采用本版平衡（14 项）", current.Value);
        Assert.Contains("挣脱所需按键", _settings["skill.rebalance-scope"]);
        Assert.Contains("落败眩晕", _settings["skill.rebalance-scope"]);
        Assert.Contains("猜碗时限", _settings["skill.rebalance-scope"]);
        Assert.Contains("侦察回充等待", _settings["skill.rebalance-scope"]);
        Assert.Contains("监听时长", _settings["skill.rebalance-scope"]);
        Assert.Contains("定身时长", _settings["skill.rebalance-scope"]);
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Apply balance (14 values)", _settings["skill.rebalance"]);
        Assert.Equal("All 14 balance values are up to date.", _settings["skill.rebalance-current"]);
        Assert.Equal(_settings["skill.rebalance-current"], Caption.Localize(_tables, current.Tag(_settings), current.Value, true));
        Assert.Contains("presses to escape", _settings["skill.rebalance-scope"]);
        Assert.Contains("stun on loss", _settings["skill.rebalance-scope"]);
        Assert.Contains("guess time limit", _settings["skill.rebalance-scope"]);
        Assert.Contains("scan refill delay", _settings["skill.rebalance-scope"]);
        Assert.Contains("listening", _settings["skill.rebalance-scope"]);
        Assert.Contains("root", _settings["skill.rebalance-scope"]);
    }

    [Fact]
    public void EscapeThresholdTranslatesBothWaysWithoutRelabellingOldTugsAsPresses()
    {
        var fighter = new TextTable(typeof(CaptionTests), "fighter");
        var tables = new Dictionary<string, TextTable> { [""] = fighter };
        var presses = fighter.Label("fighter.escape");
        string tag = presses.Tag(fighter);
        Assert.Equal("fighter.escape", tag);
        Assert.Equal("挣脱所需按键（次）", presses.Value);
        SokLoc.instance.CurrentLanguage = "English";
        string english = Caption.Localize(tables, tag, presses.Value, false);
        Assert.Equal("Presses to escape", english);
        Assert.Null(Caption.Localize(tables, tag, "挣脱所需拉扯（次）", false));
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Assert.Equal(presses.Value, Caption.Localize(tables, tag, english, false));
        Assert.Null(Caption.Localize(tables, tag, "Tugs to escape", false));
    }

    [Fact]
    public void PrimaryAndSecondaryTablesKeepDistinctMeaningsWhenTheGuestChangesLanguage()
    {
        var (primary, secondary, tables) = SyntheticTables();
        // 同一个键在房规主表里是技能说明，在附表里是角色名。
        var detail = primary.Label("role.alpha");
        var name = secondary.Label("role.alpha");
        Assert.Equal("role.alpha", detail.Tag(primary));
        Assert.Equal("cards:role.alpha", name.Tag(primary));
        string Translate(Caption label) => Caption.Localize(tables, label.Tag(primary), label.Value, false);
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Alpha", Translate(name));
        Assert.Equal(primary["role.alpha"], Translate(detail));
        Assert.Null(Caption.Localize(tables, "role.alpha", name.Value, false));
        Assert.Null(Caption.Localize(tables, "cards:role.alpha", detail.Value, false));
        SokLoc.instance.CurrentLanguage = "Chinese (Traditional)";
        Assert.Equal("甲鼠", Translate(name));
        SokLoc.instance.CurrentLanguage = "Japanese";
        Assert.Equal("Alpha", Translate(name));
        tables.Remove("cards");
        Assert.Null(Translate(name));
        Assert.Equal(primary["role.alpha"], Translate(detail));
    }

    [Fact]
    public void RoleTablesCanUseAPluginQualifiedAliasWithoutChangingTheLegacyTag()
    {
        var (primary, secondary, _) = SyntheticTables();
        var role = secondary.Label("role.alpha");
        var aliases = new Dictionary<string, TextTable> { ["example.roles.alpha"] = secondary };

        Assert.Equal("cards:role.alpha", role.Tag(primary));
        Assert.Equal("example.roles.alpha:role.alpha", role.Tag(primary, aliases));
    }

    [Fact]
    public void OnlyNotesCanTranslateNumbersAndOneLevelOfRoleNames()
    {
        var (primary, secondary, tables) = SyntheticTables();
        var alpha = secondary.Label("role.alpha");
        var draw = primary.Label("note.draw", 4, 0);
        var single = primary.Label("note.single", 7, alpha, 7);
        Assert.Equal("note.draw,4,0", draw.Tag(primary));
        Assert.Equal("note.single,7,$cards:role.alpha,7", single.Tag(primary));
        Assert.Null(primary.Label("note.single", 7, alpha.Value, 7).Tag(primary));
        Assert.Null(primary.Label("note.single", 7, draw, 7).Tag(primary));
        Assert.Null(new Caption("原文").Tag(primary));
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal(primary.Format("note.draw", 4, 0), Caption.Localize(tables, draw.Tag(primary), draw.Value, true));
        Assert.Equal("All 7 rats get roles. Alpha fills 7 slots.",
            Caption.Localize(tables, single.Tag(primary), single.Value, true));
        Assert.Null(Caption.Localize(tables, single.Tag(primary), single.Value, false));
        foreach (string tag in new[] { "note.single,7,$cards:role.beta,7", "note.single,7,$cards:missing,7",
                     "note.single,7,$role.alpha,7", "note.single,7,$cards:role.alpha,6" })
            Assert.Null(Caption.Localize(tables, tag, single.Value, true));
    }

    [Fact]
    public void IntegerNoteArgumentsUseTheSameDecimalTagAcrossWidths()
    {
        foreach (object value in new object[] { (sbyte)4, (byte)4, (short)4, (ushort)4, 4, 4u, 4L, 4UL })
        {
            SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
            var note = _settings.Label("rats.draw", value, 0);
            string tag = note.Tag(_settings);
            Assert.Equal("rats.draw,4,0", tag);
            SokLoc.instance.CurrentLanguage = "English";
            Assert.Equal(_settings.Format("rats.draw", 4, 0), Caption.Localize(_tables, tag, note.Value, true));
        }

        Assert.Equal("rats.draw,-128,9999999999999999",
            _settings.Label("rats.draw", sbyte.MinValue, 9_999_999_999_999_999UL).Tag(_settings));
        Assert.Null(_settings.Label("rats.draw", 10_000_000_000_000_000UL, 0).Tag(_settings));
        Assert.Null(_settings.Label("rats.draw", "4", 0).Tag(_settings));
        Assert.Null(_settings.Label("rats.draw", '4', 0).Tag(_settings));
        Assert.Null(_settings.Label("rats.draw", (DayOfWeek)99, 0).Tag(_settings));
    }

    [Fact]
    public void MissingInconsistentOrMalformedNoteArgumentsReturnNoReplacement()
    {
        var qol = new TextTable(typeof(CaptionTests), "qol");
        var tables = new Dictionary<string, TextTable> { [""] = qol };
        var note = qol.Label("room.lobby", 4, 5);
        SokLoc.instance.CurrentLanguage = "English";
        foreach (string tag in new[] { "", ":room.lobby,4,5", "unknown,4,5", "room.lobby", "room.lobby,4",
                     "room.lobby,4,8", "room.lobby,4,05", "room.lobby,4,5,5", "room.lobby,4,5,5,5",
                     "room.lobby,4,NaN", "room.lobby,4,1e500", "room.lobby,4,$room.limit", new string('x', 193) })
            Assert.Null(Caption.Localize(tables, tag, note.Value, true));
        Assert.Equal("4 connected · 5 in Steam lobby", Caption.Localize(tables, note.Tag(qol), note.Value, true));
    }
}
