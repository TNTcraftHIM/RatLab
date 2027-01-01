using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

// 登记名单是全局的，用到它的测试排队跑。
[CollectionDefinition("Roles", DisableParallelization = true)]
public sealed class RolesCollection { }

[Collection("Roles")]
public sealed class RoleRegistrationTests : IDisposable
{
    internal static readonly TextTable Words = new(typeof(RoleRegistrationTests), "pepper");
    private readonly List<IDisposable> _registered = new();
    private readonly BaseUnityPlugin _plugin = Plugin("example.pepperrat");

    internal sealed class Logic : RoleLogic { }

    internal static BaseUnityPlugin Plugin(string guid) =>
        new() { Info = new PluginInfo { Metadata = new BepInPlugin(guid, "Pepper Rat", "1.0.0") } };

    private static RoleNumber Cooldown => new("cooldown", initial: 45, min: 15, max: 120, step: 5);
    private static RoleNumber Block => new("block", initial: 2, min: 1, max: 5);
    internal static RoleInfo Pepper => new("pepper", Words) { Cooldown = Cooldown, Numbers = new[] { Block }, Logic = () => new Logic() };

    public void Dispose() => _registered.ForEach(role => role.Dispose());

    private Role Register(RoleInfo info, BaseUnityPlugin plugin = null)
    {
        _registered.Add(Roles.Register(plugin ?? _plugin, info));
        return Roles.All[^1];
    }

    private void Refused(string reason, RoleInfo info, BaseUnityPlugin plugin = null)
    {
        plugin ??= _plugin;
        int before = Roles.All.Count, settings = plugin.Config.Count;
        var error = Assert.Throws<ArgumentException>(() => Roles.Register(plugin, info));
        Assert.Contains(reason, error.Message);
        Assert.Equal(before, Roles.All.Count);
        Assert.Equal(settings, plugin.Config.Count);
    }

    [Fact]
    public void AValidRoleKeepsItsOwnCopyAndStoresSettingsInTheAuthorsFile()
    {
        var info = Pepper;
        var role = Register(info);
        info.Cooldown = null;
        info.Side = RoleSide.Chef;

        Assert.Equal("example.pepperrat.pepper", role.Id);
        Assert.Equal(RoleSide.Rats, role.Side);
        Assert.Equal(new[] { "cooldown", "block" }, role.Numbers.Select(number => number.Key));
        Assert.Equal(new[] { 45, 2 }, role.Settings.Select(entry => entry.Value));
        Assert.True(role.Enabled.Value);
        Assert.Equal(new[] { ("pepper", "Enabled"), ("pepper", "cooldown"), ("pepper", "block") }, _plugin.Config.Items.Keys);
        Assert.True(Roles.Owns("example.pepperrat"));
    }

    [Theory]
    [InlineData("English", 10, " · In-game value = config integer ÷ 10")]
    [InlineData("Chinese (Simplified)", 10, " · 游戏内数值 = 配置整数 ÷ 10")]
    [InlineData("Chinese (Traditional)", 100, " · 游戏内数值 = 配置整数 ÷ 100")]
    public void ScaledConfigExplainsTheDivisorAndKeepsTheRawIntegerRange(string language, int scale, string suffix)
    {
        var previous = SokLoc.instance;
        var words = new TextTable(typeof(RoleRegistrationTests), "gunslinger");
        var info = new RoleInfo("gunslinger", words)
        {
            Side = RoleSide.Chef,
            Logic = () => new Logic(),
            Numbers = new[] { new RoleNumber("stun", 15, 5, 100, scale: scale), new RoleNumber("shots", 4, 1, 6),
                new RoleNumber("recall-cooldown", 90, 30, 180) }
        };
        try
        {
            SokLoc.instance = new SokLoc { CurrentLanguage = language };
            var role = Register(info);
            var stun = role.Settings[0];
            Assert.Equal(words["gunslinger.stun"] + suffix, stun.Description.Description);
            Assert.Equal(15, stun.Value);
            Assert.Equal(15, stun.DefaultValue);
            var range = Assert.IsType<BepInEx.Configuration.AcceptableValueRange<int>>(stun.Description.AcceptableValues);
            Assert.Equal((5, 100), (range.MinValue, range.MaxValue));
            Assert.Equal(words["gunslinger.shots"], role.Settings[1].Description.Description);
        }
        finally { SokLoc.instance = previous; }
    }

    [Fact]
    public void TheNetworkKeyDependsOnlyOnTheIdWhileTheLocalIndexNeverRepeats()
    {
        // 已公布的 FNV-1a 64 位测试向量，见 RFC 9923 附录。
        Assert.Equal(0xcbf29ce484222325, Role.Hash(""));
        Assert.Equal(0xaf63dc4c8601ec8c, Role.Hash("a"));
        Assert.Equal(0x85944171f73967e8, Role.Hash("foobar"));

        var first = Register(Pepper);
        _registered[0].Dispose();
        var second = Register(Pepper);
        Assert.Equal(first.Key, second.Key);
        Assert.True(second.Index > first.Index && first.Index >= Roles.FirstIndex);
    }

    [Fact]
    public void TheSameNameIsRefusedInOnePluginButNotInAnother()
    {
        Register(Pepper);
        Refused("already registered", Pepper);
        Assert.NotEqual(Roles.All[^1].Key, Register(Pepper, Plugin("example.other")).Key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Pepper")]
    [InlineData("pepper rat")]
    [InlineData("pepper.rat")]
    [InlineData(null)]
    public void RoleNamesUseOnlyLowercaseLettersDigitsAndHyphens(string name) =>
        Refused("may only use", new RoleInfo(name, Words) { Logic = () => new Logic() });

    [Fact]
    public void ARoleMustBelongToOneOfTheTwoSides()
    {
        var info = Pepper;
        info.Side = (RoleSide)99;
        Refused("Side", info);
    }

    [Fact]
    public void OnlyRatsNeedADutyInTheDraw()
    {
        var info = Pepper;
        info.Duty = (RoleDuty)99;
        Refused("Duty", info);
        info.Side = RoleSide.Chef;
        Assert.Equal(RoleSide.Chef, Register(info).Side);
    }

    [Theory]
    [InlineData("key")]
    [InlineData("use")]
    [InlineData("tip")]
    [InlineData("note")]
    [InlineData("card")]
    [InlineData("Block")]
    public void NumberKeysCannotUseReservedOrUppercaseNames(string key)
    {
        var info = Pepper;
        info.Numbers = new[] { new RoleNumber(key, 2, 1, 5) };
        Refused($"'{key}'", info);
    }

    [Fact]
    public void CooldownCannotBeDeclaredAgainAsAnExtraNumber()
    {
        var info = Pepper;
        info.Cooldown = null;
        info.Numbers = new[] { new RoleNumber("cooldown", 2, 1, 5) };
        Refused("'cooldown'", info);
    }

    [Fact]
    public void EveryProblemIsReportedAtOnceAndNothingIsLeftBehind()
    {
        var info = Pepper;
        info.Logic = null;
        info.Numbers = new[] { Cooldown, new RoleNumber("missing", 1, 0, 9) };
        var error = Assert.Throws<ArgumentException>(() => Roles.Register(_plugin, info));
        Assert.Contains("needs Logic", error.Message);
        Assert.Contains("'cooldown' is used twice", error.Message);
        Assert.Contains("no row 'pepper.missing'", error.Message);
        Assert.Equal(0, _plugin.Config.Count);
    }

    [Theory]
    [InlineData(6, 1, 5, 1, 1)]    // 默认值超出范围
    [InlineData(1, 1, 1, 1, 1)]    // 范围是空的，BepInEx 也会拒绝
    [InlineData(2, 1, 5, 0, 1)]
    [InlineData(2, 1, 5, 1, 0)]
    [InlineData(2, 1, 5, 2, 1)]    // 滑条走不到默认值
    [InlineData(3, 1, 6, 2, 1)]    // 滑条走不到最大值
    public void BrokenRangesAreRefused(int initial, int min, int max, int step, int scale)
    {
        var info = Pepper;
        info.Numbers = new[] { new RoleNumber("block", initial, min, max, step, scale) };
        Refused("block:", info);
    }

    [Fact]
    public void RegistrationRejectsInvalidPluginIdsAndOversizedNamesOrScales()
    {
        Refused("valid lobby ID", Pepper, Plugin("example/pepperrat"));
        Refused("maximum is 63", new RoleInfo(new string('a', 64), Words) { Logic = () => new Logic() });
        var info = Pepper;
        info.Numbers = new[] { new RoleNumber("block", 2, 1, 5, scale: 1001) };
        Refused("between 1 and 1000", info);
    }

    [Fact]
    public void TimesCannotBeNegativeButOtherNumbersCan()
    {
        var info = Pepper;
        info.Numbers = new[] { new RoleNumber("block", -2, -5, 5) };
        Register(info);
        info = new RoleInfo("pepper", Words) { Logic = () => new Logic(), Cooldown = new RoleNumber("cooldown", 0, -1, 5) };
        Refused("cannot be negative", info, Plugin("example.other"));
    }

    [Fact]
    public void ReserveReplacesCooldownAndMustBeUsableAtItsSmallestSetting()
    {
        static RoleInfo Scout(float minStart, RoleNumber cooldown = null) => new("pepper", Words)
        {
            Logic = () => new Logic(),
            Cooldown = cooldown,
            Numbers = new[] { Block },
            Reserve = new RoleReserve(new("seconds", 60, 20, 100, scale: 10), minStart, 1.5f, new("rest", 5, 0, 20), new("refill", 2, 1, 9))
        };
        Refused("Reserve replaces", Scout(1.5f, Cooldown));
        Refused("minStart", Scout(2.1f));
        Refused("minStart", Scout(0));
        Assert.Equal(new[] { "seconds", "rest", "refill", "block" }, Register(Scout(2)).Numbers.Select(number => number.Key));
    }

    // 两种语言各写错一个，都要报出来。{0} 是给 Format 用的，不管。
    [Fact]
    public void NamesInTheTextThatNothingFillsInAreRefusedInEveryLanguage()
    {
        var info = new RoleInfo("typo", Words) { Logic = () => new Logic(), Cooldown = Cooldown };
        var error = Assert.Throws<ArgumentException>(() => Roles.Register(_plugin, info));
        Assert.Contains("row 'typo.use': nothing fills in {Sprnt}", error.Message);
        Assert.Contains("row 'typo.nobody': nothing fills in {cooldwn}", error.Message);
        Assert.DoesNotContain("{0}", error.Message);
        Assert.DoesNotContain("in {cooldown}", error.Message);

        // 老鼠没填冷却就没有冷却可写，厨师有通用的那一份。
        info.Cooldown = null;
        Refused("nothing fills in {cooldown}", info);
        info.Side = RoleSide.Chef;
        Assert.DoesNotContain("in {cooldown}", Assert.Throws<ArgumentException>(() => Roles.Register(_plugin, info)).Message);
    }

    // 填得出来的名字也不行，这一行要原样发给客机换语言。
    [Fact]
    public void TheLineOnTheSettingsPageTakesNoNames() => Refused("row 'noted.note' is shown as it is written. Remove {cooldown}",
        new RoleInfo("noted", Words) { Logic = () => new Logic(), Cooldown = Cooldown });

    [Fact]
    public void PassiveRolesNeedNoLogicAndHaveNoCooldown()
    {
        Refused("passive role has no", new RoleInfo("pepper", Words) { Passive = true, Cooldown = Cooldown });
        Refused("passive role has no", new RoleInfo("passive-own", Words) { Passive = true, OwnCooldown = true });
        // 词表里只有名字，没有动作说明。
        Assert.True(Register(new RoleInfo("quiet", Words) { Passive = true }).Passive);
        Refused("'quiet.use'", new RoleInfo("quiet", Words) { Logic = () => new Logic() });
    }

    [Fact]
    public void MinimumRatCountAndReserveSpendMustBeFiniteAndUsable()
    {
        Refused("MinRats", new RoleInfo("few", Words) { MinRats = 0, Logic = () => new Logic() });
        var info = new RoleInfo("reserve-inf", Words)
        {
            Logic = () => new Logic(),
            Reserve = new RoleReserve(new("seconds", 60, 20, 100, scale: 10), 2, float.PositiveInfinity,
                new("rest", 5, 0, 20), new("refill", 2, 1, 9))
        };
        Refused("minSpend", info);
    }

    [Fact]
    public void AGuidTheLobbyCannotReportIsRefused()
    {
        Refused("at most 64", Pepper, Plugin(new string('a', 65)));
        Register(Pepper, Plugin(new string('a', 64)));
    }

    [Fact]
    public void DisposingTwiceRemovesOneRoleAndAnnouncesOnce()
    {
        int changes = 0;
        void Count() => changes++;
        Roles.Changed += Count;
        try
        {
            var handle = Roles.Register(_plugin, Pepper);
            handle.Dispose();
            handle.Dispose();
        }
        finally
        {
            Roles.Changed -= Count;
        }
        Assert.Equal(2, changes);
        Assert.False(Roles.Owns("example.pepperrat"));
    }
}
