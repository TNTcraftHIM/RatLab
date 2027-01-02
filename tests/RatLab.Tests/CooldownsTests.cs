using System;
using System.Linq;
using System.Text.Json;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class CooldownsTests
{
    private static JsonDocument OpenGuide()
    {
        using var stream = typeof(CooldownsTests).Assembly.GetManifestResourceStream("abilities.json");
        return JsonDocument.Parse(stream);
    }

    private static JsonElement GuideAction(JsonDocument guide, string id) =>
        guide.RootElement.EnumerateArray().SelectMany(r => r.GetProperty("moves").EnumerateArray())
            .Single(m => m.GetProperty("id").GetString() == id);

    private static float WaitAfterDepletion(Reservoir meter)
    {
        float end = meter.Left(0);
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(end));
        Assert.Equal(0f, meter.Left(end));
        return meter.Wait(end);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    [InlineData(13)]
    public void GuideFrequencyMatchesDefaultRecoveryInEachRoomSize(int rats)
    {
        using var guide = OpenGuide();
        foreach (var role in guide.RootElement.EnumerateArray())
        {
            string id = role.GetProperty("id").GetString();
            foreach (var move in role.GetProperty("moves").EnumerateArray())
            {
                string action = move.GetProperty("id").GetString();
                if (id == "wildcard")
                {
                    Assert.True(move.GetProperty("delegates").GetBoolean());
                    Assert.False(move.TryGetProperty("budget", out _));
                    continue;
                }

                double wait = id switch
                {
                    "glider" or "wisp" or "cloak" or "trap" or "poison" => 0, // 受体力、形态或现场道具限制，没有固定冷却。
                    "scout" when action == "scout.alert" => 0, // 警觉不占用主动侦察的储备。
                    "scout" => WaitAfterDepletion(ReservoirTests.Scout()),
                    "medium" => WaitAfterDepletion(new Reservoir(16, 4, 3, 0, 3)),
                    "mole" or "shepherd" when action is "mole.report" or "shepherd.jump" =>
                        new ChefCooldown(rats, RecruitedRoleTests.ReportCd.Initial).Duration,
                    "shepherd" when action == "shepherd.recruit" => 0, // 原内鬼死亡或掉线后才能换人，没有独立冷却。
                    "gunslinger" when action == "gunslinger.recall" => 90,
                    "trickster" => 30,
                    "fighter" => 45,
                    "puppeteer" => 20,
                    "magician" => 20,
                    "shaman" => 90,
                    "tarot" => 30,
                    "gambler" => 30,
                    "cage" => Tuning.Current.CageCd,
                    _ when role.GetProperty("kind").GetString() == "style" =>
                        new ChefCooldown(rats).Duration,
                    _ => throw new InvalidOperationException($"Unexpected guide role {id}/{action}")
                };
                int expected = wait <= 15 ? 2 : wait <= 45 ? 1 : 0;
                int actual = move.GetProperty("budget").GetProperty("F").GetInt32();
                Assert.True(actual == expected, $"{action}: {wait}s requires F={expected}, got {actual}");
            }
        }
    }

    [Fact]
    public void GuideUsesThePersonalCooldownsForDrawingCardsAndGuessingBowls()
    {
        using var guide = OpenGuide();
        var tarot = GuideAction(guide, "tarot.draw");
        Assert.Equal("抽牌", tarot.GetProperty("name").GetString());
        Assert.Contains("笼内也能抽牌", tarot.GetProperty("trigger").GetString());
        Assert.Contains("牌对内鬼同样生效", tarot.GetProperty("trigger").GetString());
        Assert.Contains("个人冷却，默认 30 秒", tarot.GetProperty("cost").GetString());

        var gamble = GuideAction(guide, "gambler.guess");
        Assert.Equal("猜碗", gamble.GetProperty("name").GetString());
        string trigger = gamble.GetProperty("trigger").GetString();
        Assert.Contains("半径 6 米", trigger);
        Assert.Contains("圈灭时从仍在圈内", trigger);
        Assert.Contains("6 秒内", trigger);
        Assert.Contains("按 E 揭碗", trigger);
        Assert.Contains(FormattableString.Invariant($"{GambleRules.ChaseSeconds} 秒内再按 E 抓鼠"), trigger);
        var effects = gamble.GetProperty("atoms").EnumerateArray()
            .ToDictionary(atom => atom.GetProperty("op").GetString(), atom => atom.GetProperty("effect").GetString());
        Assert.Contains("双方就位后才开始揭碗倒计时", effects["send_secret"]);
        Assert.Contains("自动放下后，揭对才开始追抓计时", effects["commit_guess"]);
        string cost = gamble.GetProperty("cost").GetString();
        Assert.Contains("只预览不进冷却", cost);
        Assert.Contains("空圈或放圈后被打断", cost);
        Assert.Contains("本局猜碗冷却的 1/6，默认 5 秒", cost);
        Assert.Contains("进厨房后按完整冷却计时，默认 30 秒", cost);
        Assert.Contains("只有圈内能被抽中的鼠", gamble.GetProperty("counter").GetString());
        Assert.Contains("一圈只响一次", gamble.GetProperty("counter").GetString());
    }

    [Fact]
    public void GuideSeparatesTheTarotAudienceFromTheTowerAlert()
    {
        using var guide = OpenGuide();
        var effects = GuideAction(guide, "tarot.draw").GetProperty("atoms").EnumerateArray()
            .ToDictionary(atom => atom.GetProperty("op").GetString(), atom => atom.GetProperty("effect").GetString());
        Assert.Contains("鼠队、内鬼和普通幽灵都能看牌", effects["reveal_card"]);
        Assert.Contains("厨师看不到", effects["reveal_card"]);
        Assert.Contains("谁给谁抽", effects["reveal_card"]);
        Assert.Contains("只有配对双方", effects["reveal_card"]);
        Assert.Contains("厨师仍会收到一次现场警报", effects["tower"]);
    }

    [Fact]
    public void GuideSeparatesDecoyLifetimeAndBoostFromThePersonalCooldown()
    {
        using var guide = OpenGuide();
        var move = GuideAction(guide, "trickster.decoy");
        var effects = move.GetProperty("atoms").EnumerateArray()
            .ToDictionary(atom => atom.GetProperty("op").GetString(), atom => atom.GetProperty("effect").GetString());
        Assert.Contains($"放出 {DecoyFormation.Count} 只假身", effects["spawn_double"]);
        Assert.Contains("同款假碗", move.GetProperty("trigger").GetString());
        Assert.Contains("假碗不能拿，也不能躲进去", effects["copy_bowl"]);
        Assert.Contains("最多 3 秒", effects["move_double"]);
        Assert.Contains("3 秒内", effects["accelerate"]);
        Assert.Contains("提高 35%", effects["accelerate"]);
        Assert.Contains("冷却 30 秒", move.GetProperty("cost").GetString());
    }

    [Fact]
    public void GuideAllowsEchoFollowUpFromFirstDetectionUntilAfterListening()
    {
        using var guide = OpenGuide();
        string trigger = GuideAction(guide, "listen.ping").GetProperty("trigger").GetString();
        Assert.Contains("预警 0.5 秒，随后监听 2.5 秒", trigger);
        Assert.Contains("听见脚步就能空手再敲一次", trigger);
        Assert.Contains("提前再敲会结束监听", trigger);
        Assert.Contains("监听结束后还有 6 秒", trigger);
        Assert.Contains("第二声预警 0.4 秒", trigger);
        Assert.Contains("定身 1.2 秒", trigger);
    }

    [Fact]
    public void GuideHalvesOnlyTheRemainingExileCooldownOnFailure()
    {
        using var guide = OpenGuide();
        var move = GuideAction(guide, "exile.banish");
        Assert.Contains("三次失误判负或超时，厨师本次剩余冷却减半", move.GetProperty("cost").GetString());
        var notice = move.GetProperty("atoms").EnumerateArray()
            .Single(a => a.GetProperty("op").GetString() == "return_notice").GetProperty("effect").GetString();
        Assert.Contains("原放逐者收到回场提示", notice);
        Assert.Contains("失败或超时会再标出回场点", notice);
    }

    [Theory]
    [InlineData("listen.ping")]
    [InlineData("scarecrow.double")]
    [InlineData("shepherd.jump")]
    [InlineData("hunter.hunt")]
    [InlineData("gunslinger.duel")]
    [InlineData("exile.banish")]
    [InlineData("mole.report")]
    public void GuideIdentifiesEachTimerThatUsesTheOpeningRatCount(string action)
    {
        using var guide = OpenGuide();
        string cost = GuideAction(guide, action).GetProperty("cost").GetString();
        Assert.Contains("按开局鼠数计算基础冷却", cost);
        Assert.DoesNotContain("8–11", cost);
    }

    [Fact]
    public void GuideReportsTheHunterScheduleRelativeToAnalysis()
    {
        using var guide = OpenGuide();
        var move = GuideAction(guide, "hunter.hunt");
        string cost = move.GetProperty("cost").GetString();
        Assert.Contains("发动时已关至少 2 只鼠", cost);
        Assert.Contains("冷却最多缩短 25%", cost);
        Assert.Contains("尽量保留追猎结束后 4 秒间隔，原本更短时不延长", cost);
        var atoms = move.GetProperty("atoms").EnumerateArray();
        var tracks = atoms.Single(a => a.GetProperty("op").GetString() == "show_trail").GetProperty("effect").GetString();
        var timesByTier = Enumerable.Range(0, HuntRules.MaxTier + 1)
            .Select(i => FormattableString.Invariant($"{HuntRules.TrackSeconds(i):0.#}"));
        Assert.Contains(string.Join("、", timesByTier) + " 秒", tracks);
        string timing = move.GetProperty("atoms").EnumerateArray()
            .Single(a => a.GetProperty("op").GetString() == "time_reports").GetProperty("effect").GetString();
        var times = Enumerable.Range(1, TrailRules.ReportCount - 1).Select(i => $"{i * 3d} 秒后");
        Assert.Contains("立即、" + string.Join("、", times), timing);
        Assert.Contains("最多 1.5 秒", timing);
    }

    [Fact]
    public void ShepherdJumpUsesTheReportFrequencyWhileRecruitmentRemainsConditional()
    {
        using var guide = OpenGuide();
        var role = guide.RootElement.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "shepherd");
        var moves = role.GetProperty("moves").EnumerateArray().ToArray();
        Assert.Equal(new[] { "shepherd.recruit", "shepherd.jump" }, moves.Select(move => move.GetProperty("id").GetString()));
        Assert.Equal("self.shepherd.jump", moves[1].GetProperty("resourceKey").GetString());
        Assert.Equal(2, moves[0].GetProperty("budget").GetProperty("F").GetInt32());
        Assert.False(moves[0].GetProperty("groups").TryGetProperty("fed", out _));
        Assert.Contains("原内鬼死亡或掉线后才能换人", moves[0].GetProperty("trigger").GetString());
        string recruit = moves[0].GetProperty("cost").GetString();
        Assert.Contains("换人没有独立冷却", recruit);
        Assert.Contains("新人继承报点剩余冷却", recruit);
        string trigger = moves[1].GetProperty("trigger").GetString();
        Assert.Contains("3 秒", trigger);
        Assert.Contains("标到鼠和报空时的提示相同", trigger);
        Assert.Contains("报空可传到内鬼报点时的位置附近", trigger);
        Assert.Contains("持枪或拿普通物品也能传送", trigger);
        Assert.Contains("抱鼠时不能传送", trigger);
        string cost = moves[1].GetProperty("cost").GetString();
        Assert.Contains("没有独立冷却", cost);
        Assert.Contains("内鬼不移动", cost);
        Assert.Contains("落地不再扣饱食度", cost);
        var report = GuideAction(guide, "mole.report");
        string reportTrigger = report.GetProperty("trigger").GetString();
        Assert.Contains("饱食度至少 50%", reportTrigger);
        Assert.Contains("没看到鼠就报自己当时的位置", reportTrigger);
        string ping = report.GetProperty("cost").GetString();
        Assert.Contains("报点立即扣 50 个百分点饱食度", ping);
        Assert.Contains("报空也一样", ping);
        Assert.Contains("按开局鼠数计算基础冷却，默认基准 45 秒", ping);
        Assert.Contains("进食只恢复饱食度，不缩短报点冷却", ping);
        Assert.DoesNotContain(report.GetProperty("atoms").EnumerateArray(),
            atom => atom.GetProperty("op").GetString() == "reduce_report");
        Assert.Contains("死亡、复活和换人都不重置报点冷却", ping);
        Assert.Equal(report.GetProperty("budget").GetProperty("F").GetInt32(),
            moves[1].GetProperty("budget").GetProperty("F").GetInt32());
    }

    [Fact]
    public void FighterGuideCountsTwoEffectivePressesPerTug()
    {
        using var guide = OpenGuide();
        var escape = GuideAction(guide, "fighter.escape");
        var trigger = escape.GetProperty("trigger").GetString();
        const int presses = 8;
        Assert.Contains("每两次有效按键摇晃一次", trigger);
        Assert.Contains($"同一次被抱按满 {presses} 次（{presses / 2} 组）", trigger);
        var count = escape.GetProperty("atoms").EnumerateArray().Single(a => a.GetProperty("op").GetString() == "count_press");
        Assert.Contains($"累计 {presses} 次有效按键", count.GetProperty("effect").GetString());
    }

    [Fact]
    public void GunslingerGuideSeparatesDuelTimeFromThePersonalCooldown()
    {
        using var guide = OpenGuide();
        var role = guide.RootElement.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "gunslinger");
        var moves = role.GetProperty("moves").EnumerateArray().ToDictionary(move => move.GetProperty("id").GetString());
        Assert.Equal(2, moves.Count);
        var recall = moves["gunslinger.recall"];
        Assert.Equal("self.gunslinger.recall", recall.GetProperty("resourceKey").GetString());
        Assert.Contains("90 秒", recall.GetProperty("cost").GetString());
        var duel = moves["gunslinger.duel"];
        Assert.Contains("10 秒内最多 4 发", duel.GetProperty("trigger").GetString());
        Assert.Contains("2 发普通子弹", duel.GetProperty("trigger").GetString());
        var effects = duel.GetProperty("atoms").EnumerateArray().ToDictionary(
            atom => atom.GetProperty("op").GetString(), atom => atom.GetProperty("effect").GetString());
        Assert.Contains("2 发普通子弹", effects["give_round"]);
        const string loss = "子弹全空或超时，厨师回场后眩晕 1.5 秒";
        Assert.Contains(loss, effects["stun_chef"]);
        Assert.Contains("保留已装弹药", effects["drop_gun"]);
        string cost = duel.GetProperty("cost").GetString();
        Assert.Contains(loss, cost);
        Assert.Contains("原枪掉在脚边，已装的子弹保留", cost);
    }

    [Fact]
    public void GuideSeparatesFirstDeathFromProjectionRechargeAndCageHistory()
    {
        using var guide = OpenGuide();
        var move = GuideAction(guide, "medium.project");
        string cost = move.GetProperty("cost").GetString();
        string counter = move.GetProperty("counter").GetString();
        Assert.Contains("首次死亡后", counter);
        Assert.Contains("还魂一次", counter);
        Assert.Contains("先在法阵复活就失去这次机会", counter);
        Assert.Contains("归位或生前借尸保留送笼次数", cost);
        Assert.Contains("死后复活才清零", cost);

        var recovery = WaitAfterDepletion(new Reservoir(16, 4, 3, 0, 3));
        Assert.Contains(FormattableString.Invariant($"默认满储备 {16} 秒"), cost);
        Assert.Contains(FormattableString.Invariant($"= {recovery} 秒，仍须活着"), move.GetProperty("reason").GetString());
    }

    [Fact]
    public void GuideDistinguishesPossessableCorpsesFromStunnedTeammates()
    {
        using var guide = OpenGuide();
        string projection = GuideAction(guide, "medium.project").GetProperty("trigger").GetString();
        Assert.Contains("青绿色是可借的鼠尸", projection);
        string mask = GuideAction(guide, "puppeteer.mask").GetProperty("trigger").GetString();
        Assert.Contains("昏迷的队友", mask);
        Assert.Contains("不会解除眩晕", mask);
        Assert.Contains("不会治伤", mask);
    }

    [Fact]
    public void GuideSharesTheDisguiseCostAndSeparatesEscapeFromTheCooldown()
    {
        using var guide = OpenGuide();
        var mask = GuideAction(guide, "puppeteer.mask");
        var cost = mask.GetProperty("cost").GetString();
        Assert.Contains("开始 20 秒个人冷却", cost);
        Assert.Contains("扣 5 个百分点饱食度", cost);
        Assert.Contains("每秒另扣 1 个百分点", cost);
        Assert.Contains("披物与鼠替身共用冷却", cost);
        var effects = mask.GetProperty("atoms").EnumerateArray()
            .ToDictionary(atom => atom.GetProperty("op").GetString(), atom => atom.GetProperty("effect").GetString());
        Assert.Contains(FormattableString.Invariant($"{Balance.PuppetBoostSeconds} 秒"), effects["confirm_grab"]);
        Assert.Contains($"{Balance.PuppetBoostPercent}%", effects["escape_boost"]);
        Assert.Contains("实际拿到原物", effects["transfer_prop"]);
        Assert.Contains("普通碗也能触发脱身加速", effects["lift_bowl"]);
        Assert.Contains("自己出碗不加速", effects["lift_bowl"]);
    }
}
