using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests;

public class RosterTests
{
    [Fact]
    public void JobAndChefCodesAppendTarotAndGamblerAndKeepTheHostOnlyWildcard()
    {
        Job[] jobs = { Job.None, Job.Scout, Job.Trickster, Job.Fighter, Job.Chef, Job.Ghost,
            Job.Glider, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer, Job.Mole, Job.Wildcard, Job.Wisp,
            Job.Tarot };
        Assert.Equal(jobs, Enum.GetValues<Job>());
        for (int code = 0; code < jobs.Length; code++)
            Assert.Equal(code, (int)jobs[code]);
        ChefStyle[] styles = { ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak,
            ChefStyle.Shepherd, ChefStyle.Hunter, ChefStyle.None, ChefStyle.Gunslinger, ChefStyle.Exile,
            ChefStyle.Gambler };
        Assert.Equal(styles, Enum.GetValues<ChefStyle>());
        for (int code = 0; code < styles.Length; code++)
            Assert.Equal(code, (int)styles[code]);
    }

    [Fact]
    public void CardRolesAreEnabledByDefault()
    {
        Assert.True(JobDraw.EnabledByDefault(Job.Tarot));
        Assert.True(JobDraw.EnabledByDefault(ChefStyle.Gambler));
    }

    [Fact]
    public void TheVersionedChannelKeepsItsPhaseAndCueCodes()
    {
        Assert.Equal("ratlab.advanced." + BuildInfo.Version, Session.Channel);
        Assert.Equal(Session.Channel, TestProtocol.Channel);
        Assert.Equal("ratlab.advanced.v53", TestProtocol.PreviousChannel);
        Assert.Equal(0, (int)Phase.Off);
        Assert.Equal(1, (int)Phase.Match);
        Assert.Equal(2, (int)Phase.Tasks);
        Assert.Equal(typeof(ushort), Enum.GetUnderlyingType(typeof(TaskFeatures)));
        Assert.Equal(1, (ushort)TaskFeatures.Cables);
        Assert.Equal(2, (ushort)TaskFeatures.Bottle);
        Assert.Equal(4, (ushort)TaskFeatures.Notes);
        Assert.Equal(256, (ushort)TaskFeatures.Paper);
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(CloakPhase)));
        CloakPhase[] phases = { CloakPhase.None, CloakPhase.Entering, CloakPhase.Hidden, CloakPhase.Leaving };
        Assert.Equal(phases, Enum.GetValues<CloakPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);
        Cue[] cues = { Cue.None, Cue.Windup, Cue.Heard, Cue.Miss, Cue.Detected,
            Cue.Quiet, Cue.FollowWindup, Cue.Rooted, Cue.Watched, Cue.MoleDown, Cue.Listening };
        Assert.Equal(cues, Enum.GetValues<Cue>());
        for (int code = 0; code < cues.Length; code++)
            Assert.Equal(code, (int)cues[code]);
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(OvenProgress)));
        OvenProgress[] tasks = { OvenProgress.Off, OvenProgress.Idle, OvenProgress.Kitchen, OvenProgress.Storage, OvenProgress.Done };
        Assert.Equal(tasks, Enum.GetValues<OvenProgress>());
        for (int code = 0; code < tasks.Length; code++)
            Assert.Equal(code, (int)tasks[code]);
    }

    [Fact]
    public void EveryMessageBodyIsPackedWithoutGaps()
    {
        // NGO 直接复制托管内存，模拟传输按 Marshal 布局读写。字段之间不留空，两种写法才是同一串字节。
        static int Packed(Type type)
        {
            if (type.IsEnum)
                type = Enum.GetUnderlyingType(type);
            if (type.IsPrimitive)
                return Marshal.SizeOf(type);
            int size = 0;
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                Assert.Equal(size, Marshal.OffsetOf(type, field.Name).ToInt32());
                size += Packed(field.FieldType);
            }
            Assert.Equal(size, Marshal.SizeOf(type));
            return size;
        }
        static void Body<T>() where T : unmanaged, INetworkSerializeByMemcpy => Assert.Equal(Unsafe.SizeOf<T>(), Packed(typeof(T)));
        Body<StateMessage>();
        Body<TaskFrame>();
        Body<Tuning>();
        Body<Cast>();
        Body<GambleNotice>();
        Body<TarotResult>();
        Body<PressMessage>();
        Body<MoleView>();
        Body<ExileReport>();
        Body<GambleReady>();
        Body<CareRequest>();
        Body<SnareRequest>();
        Body<CageReport>();
        Body<PaperRequest>();
        Body<ScoutSignal>();
    }

    [Fact]
    public void CardAndGambleCodesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(TarotCard)));
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(GambleSide)));
        Assert.Equal(typeof(int), Enum.GetUnderlyingType(typeof(GambleResult)));
        Assert.Equal(1, (int)GambleSide.Chef);
        Assert.Equal(2, (int)GambleSide.Rat);
        GambleResult[] results = [GambleResult.Pending, GambleResult.Hit, GambleResult.Miss,
            GambleResult.Timeout, GambleResult.Cancelled, GambleResult.Preparing, GambleResult.Lifting,
            GambleResult.Chasing, GambleResult.Escaped];
        Assert.Equal(results, Enum.GetValues<GambleResult>());
        for (int i = 0; i < results.Length; i++)
            Assert.Equal(i, (int)results[i]);
    }

    [Fact]
    public void ExileCodesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(ExileKind)));
        ExileKind[] kinds = { ExileKind.None, ExileKind.Rope, ExileKind.Order };
        Assert.Equal(kinds, Enum.GetValues<ExileKind>());
        for (int i = 0; i < kinds.Length; i++)
            Assert.Equal(i, (int)kinds[i]);
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(ExileEvent)));
        ExileEvent[] events = { ExileEvent.None, ExileEvent.Entered, ExileEvent.Miss,
            ExileEvent.Won, ExileEvent.Fell, ExileEvent.Cancelled };
        Assert.Equal(events, Enum.GetValues<ExileEvent>());
        for (int i = 0; i < events.Length; i++)
            Assert.Equal(i, (int)events[i]);
    }

    [Fact]
    public void DuelPhasesKeepTheirOrder()
    {
        Assert.Equal(typeof(byte), Enum.GetUnderlyingType(typeof(DuelPhase)));
        DuelPhase[] phases = { DuelPhase.None, DuelPhase.Active, DuelPhase.Won, DuelPhase.Lost, DuelPhase.Cancelled, DuelPhase.Hit };
        Assert.Equal(phases, Enum.GetValues<DuelPhase>());
        for (int code = 0; code < phases.Length; code++)
            Assert.Equal(code, (int)phases[code]);
    }

    [Fact]
    public void TuningUsesOneBytePerSettingInProtocolOrder()
    {
        string[] fields =
        {
            nameof(Tuning.ChefCd),
            nameof(Tuning.CageCd)
        };
        Assert.Equal(2, Marshal.SizeOf<Tuning>());
        Assert.Equal(Marshal.SizeOf<Tuning>(), fields.Length);
        Assert.Equal(30, Tuning.Defaults.ChefCd);
        Assert.Equal(60, Tuning.Defaults.CageCd);
        for (int i = 0; i < fields.Length; i++)
        {
            Assert.Equal(typeof(byte), typeof(Tuning).GetField(fields[i])?.FieldType);
            Assert.Equal(i, Marshal.OffsetOf<Tuning>(fields[i]).ToInt32());
        }
    }

    [Fact]
    public void CastCodesKeepTheirWireNumbersWithoutRetiredBreath()
    {
        (EffectKind Kind, int Code)[] kinds =
        {
            (EffectKind.Rat, 1), (EffectKind.Scarecrow, 2), (EffectKind.Swapped, 3), (EffectKind.Swapping, 4),
            (EffectKind.NoSwap, 5), (EffectKind.ThunderDrop, 6), (EffectKind.Echo, 8), (EffectKind.RecallStart, 9),
            (EffectKind.RecallLand, 10), (EffectKind.RecallBlocked, 11), (EffectKind.Tug, 12), (EffectKind.Trap, 13),
            (EffectKind.Alert, 14), (EffectKind.ChefChoice, 15), (EffectKind.ShepherdJump, 16), (EffectKind.MoleMark, 17),
            (EffectKind.PoisonAlarm, 18), (EffectKind.Patrol, 19), (EffectKind.ExileFailed, 20), (EffectKind.NoCageSite, 21),
            (EffectKind.ExileReturned, 22), (EffectKind.Bowl, 23), (EffectKind.SnarePrompt, 24), (EffectKind.WardenEnd, 25),
            (EffectKind.WardenHold, 26), (EffectKind.Away, 27), (EffectKind.ExileRing, 28), (EffectKind.FighterStun, 29),
            (EffectKind.ExileFine, 30), (EffectKind.DuelWarning, 31), (EffectKind.GambleRing, 32),
            (EffectKind.LuckyEscape, 33), (EffectKind.LuckySlip, 34)
        };
        Assert.Equal(kinds.Select(x => x.Kind), Enum.GetValues<EffectKind>());
        foreach (var (kind, code) in kinds)
            Assert.Equal(code, (int)kind);
        Assert.False(Enum.IsDefined(typeof(EffectKind), 7));
    }
}
