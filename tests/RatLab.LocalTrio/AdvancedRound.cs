using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace RatLab.LocalTrio;

// Shared by the scenarios that play with Advanced enabled.
public sealed partial class TrioProbe
{
    private const int FrameBytes = 383;
    private static uint _epoch;
    private static int _frames;
#if TRIO_GUEST_CHEF
    private static bool GuestCooks => true;
#else
    private static bool GuestCooks => false;
#endif
    private static bool ReadyForRound => Fresh;
    private static bool RoundDetached => !_badPacket;

    private static void WatchPackets(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(_session, "Receive"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(Incoming)));

    private static void VerifyProtocol()
    {
        var tarot = Advanced("TarotResult");
        var frame = Advanced("Frame");
        var ready = Advanced("GambleReady");
        var notice = Advanced("GambleNotice");
        int Offset(string name) => Marshal.OffsetOf(frame, name).ToInt32();
        int NoticeOffset(string name) => Marshal.OffsetOf(notice, name).ToInt32();
        var tuning = Advanced("Tuning");
        Require("v49 wire sizes", (string)Read(_session, "Channel") == "ratlab.advanced.v49" &&
            (byte)Read(_session, "Afterlife") == 5 &&
            (int)Read(_session, "FrameBytes") == FrameBytes && (int)Read(_session, "ReportBytes") == 32 &&
            (int)Read(_session, "TaskFrameBytes") == 33 && Marshal.SizeOf(Advanced("TaskFrame")) == 29 &&
            (int)Read(_session, "SightBytes") == SightPacket.Bytes && SightPacket.Layout(Advanced("ScoutSignal")) &&
            (int)Read(_session, "ActionBytes") == 5 && (int)Read(_session, "AimedBytes") == 8 &&
            (int)Read(_session, "DuelBytes") == 45 && Marshal.SizeOf(Advanced("DuelRequest")) == 41 &&
            (int)Read(_session, "ExileBytes") == 22 && Marshal.SizeOf(Advanced("ExileReport")) == 18 &&
            (int)Read(_session, "ReadyBytes") == 16 && Marshal.SizeOf(ready) == 12 &&
            Marshal.OffsetOf(ready, "Turn").ToInt32() == 0 && Marshal.OffsetOf(ready, "Actor").ToInt32() == 4 &&
            (int)Read(_session, "GambleNoticeBytes") == 54 && Marshal.SizeOf(notice) == 50 &&
            NoticeOffset("Turn") == 0 && NoticeOffset("Until") == 4 && NoticeOffset("Actor") == 12 &&
            NoticeOffset("Side") == 20 && NoticeOffset("Bowl") == 21 && NoticeOffset("Result") == 22 &&
            NoticeOffset("Left") == 26 && NoticeOffset("Middle") == 34 && NoticeOffset("Right") == 42 &&
            (int)Read(_session, "TarotRequestBytes") == 28 && Marshal.SizeOf(Advanced("TarotRequest")) == 24 &&
            (int)Read(_session, "TarotResultBytes") == 39 && Marshal.SizeOf(tarot) == 35 &&
            Marshal.OffsetOf(tarot, "Caster").ToInt32() == 0 && Marshal.OffsetOf(tarot, "Target").ToInt32() == 8 &&
            Marshal.OffsetOf(tarot, "Until").ToInt32() == 16 && Marshal.OffsetOf(tarot, "Card").ToInt32() == 24 &&
            Marshal.OffsetOf(tarot, "Reveal").ToInt32() == 25 && Marshal.OffsetOf(tarot, "Partner").ToInt32() == 26 &&
            Marshal.OffsetOf(tarot, "ShareDelta").ToInt32() == 34 && tarot.GetField("ShareDelta")?.FieldType == typeof(sbyte) &&
            (int)Enum.Parse(Advanced("Job"), "Tarot") == 14 && (int)Enum.Parse(Advanced("ChefStyle"), "Gambler") == 8 &&
            !Enum.IsDefined(Advanced("Job"), 15) && !Enum.IsDefined(Advanced("ChefStyle"), 9) &&
            Offset("Exile") == 325 && Marshal.SizeOf(Advanced("ExileState")) == 45 &&
            (int)Enum.Parse(Advanced("EffectKind"), "Patrol") == 19 &&
            (int)Enum.Parse(Advanced("EffectKind"), "ShepherdJump") == 16 &&
            Offset("Duel") == 259 && Marshal.SizeOf(Advanced("DuelState")) == 66 &&
            (int)Read(_session, "CastBytes") == 40 && Marshal.SizeOf(Advanced("Cast")) == 36 &&
            Marshal.SizeOf(Advanced("MoleView")) == 28 && Marshal.SizeOf(frame) == 379 &&
            Marshal.SizeOf(tuning) == 67 && Marshal.OffsetOf(tuning, "FighterTugs").ToInt32() == 6 &&
            Marshal.OffsetOf(tuning, "CloakCd").ToInt32() == 38 && Marshal.OffsetOf(tuning, "PatrolChaseTenths").ToInt32() == 61 &&
            Marshal.OffsetOf(tuning, "GunRecallCd").ToInt32() == 62 && Offset("GunRecallUntil") == 370 &&
            Marshal.OffsetOf(tuning, "TarotCooldown").ToInt32() == 63 && Marshal.OffsetOf(tuning, "GambleRange").ToInt32() == 64 &&
            Marshal.OffsetOf(tuning, "GambleSeconds").ToInt32() == 65 && Marshal.OffsetOf(tuning, "GambleCooldown").ToInt32() == 66 &&
            Offset("CageMultiplier") == 378 &&
            Marshal.OffsetOf(tuning, "MoleSwapTenths").ToInt32() == 50 &&
            Offset("Struggle") == 104 && Offset("TaskProgress") == 133 && Offset("Tuning") == 145 &&
            Offset("CarryBoost") == 212 && Offset("PuppetActor") == 213 && Offset("PuppetShell") == 221 &&
            Offset("GoalLockUntil") == 229 && Offset("MoleOwnerPlusOne") == 237 && Offset("HuntUntil") == 245 &&
            Offset("HuntTier") == 253 && Offset("TrapMeters") == 254 && Offset("Features") == 258 &&
            Enum.GetUnderlyingType(Advanced("TaskFeatures")) == typeof(byte));
#if TRIO_PROPS
        var request = Advanced("PuppetRequest");
        Require("props request=52 bowl=23", (int)Read(_session, "PuppetBytes") == 52 && Marshal.SizeOf(request) == 48 &&
            Marshal.OffsetOf(request, "Actor").ToInt32() == 0 && Marshal.OffsetOf(request, "Target").ToInt32() == 8 &&
            Marshal.OffsetOf(request, "At").ToInt32() == 16 && Marshal.OffsetOf(request, "X").ToInt32() == 24 &&
            Marshal.OffsetOf(request, "Dx").ToInt32() == 36 && (int)Enum.Parse(Advanced("EffectKind"), "Bowl") == 23);
#endif
        Log($"channel={Read(_session, "Channel")} payload={Read(_session, "FrameBytes")} frame={Marshal.SizeOf(frame)} " +
            $"report={Read(_session, "ReportBytes")} cast={Read(_session, "CastBytes")} " +
            $"action={Read(_session, "ActionBytes")} aimed={Read(_session, "AimedBytes")} tuning={Marshal.SizeOf(tuning)} sight={Read(_session, "SightBytes")}");
    }

    private static bool DefaultCards(byte[] data, int p) =>
        data[p + 212] == 30 && data[p + 213] == 6 && data[p + 214] == 5 && data[p + 215] == 30;

    private static IEnumerable<Func<bool>> StartRound()
    {
#if TRIO_SEATS
        foreach (var step in StartSeatRound())
            yield return step;
#else
        yield return Gate("lobby");
        if (Host)
        {
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.ChefClientIdVar.Value = GuestCooks
                ? Net.ConnectedClientsIds.First(id => id != Net.LocalClientId)
                : Net.LocalClientId;
            Game.StartGameServerRpc();
        }
#endif
    }

    private static IEnumerable<Func<bool>> ReleaseRound()
    {
        Require("lobby retires match", Epoch == 0 && !Fresh && !Paired && Id("MoleOwnerPlusOne") == 0 &&
            (double)Read(State, "GunRecallUntil") == 0 && (byte)Read(State, "CageMultiplier") == 0 &&
            Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null);
#if TRIO_SEATS
        CheckSeatLobby();
#endif
        yield break;
    }
}
