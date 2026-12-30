using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace RatLab.LocalTrio;

// Shared by the scenarios that play with Advanced enabled.
public sealed partial class TrioProbe
{
    private const int FrameBytes = 401;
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
        var frame = Advanced("Frame");
        int Offset(string name) => Marshal.OffsetOf(frame, name).ToInt32();
        var tuning = Advanced("Tuning");
        Require("v44 wire sizes", (string)Read(_session, "Channel") == "ratlab.advanced.v44" &&
            (int)Read(_session, "FrameBytes") == FrameBytes && (int)Read(_session, "ReportBytes") == 32 &&
            (int)Read(_session, "TaskFrameBytes") == 33 && Marshal.SizeOf(Advanced("TaskFrame")) == 29 &&
            (int)Read(_session, "SightBytes") == SightPacket.Bytes && SightPacket.Layout(Advanced("ScoutSignal")) &&
            (int)Read(_session, "ActionBytes") == 5 && (int)Read(_session, "AimedBytes") == 8 &&
            (int)Read(_session, "DuelBytes") == 45 && Marshal.SizeOf(Advanced("DuelRequest")) == 41 &&
            (int)Read(_session, "ExileBytes") == 22 && Marshal.SizeOf(Advanced("ExileReport")) == 18 &&
            Offset("Exile") == 326 && Marshal.SizeOf(Advanced("ExileState")) == 45 &&
            (int)Enum.Parse(Advanced("Job"), "Packer") == 14 && (int)Enum.Parse(Advanced("ChefStyle"), "Doorman") == 8 &&
            (int)Enum.Parse(Advanced("EffectKind"), "Patrol") == 19 &&
            (int)Enum.Parse(Advanced("EffectKind"), "ShepherdJump") == 16 &&
            Offset("Duel") == 260 && Marshal.SizeOf(Advanced("DuelState")) == 66 &&
            (int)Read(_session, "CastBytes") == 40 && Marshal.SizeOf(Advanced("Cast")) == 36 &&
            Marshal.SizeOf(Advanced("MoleView")) == 28 && Marshal.SizeOf(frame) == 397 &&
            Marshal.SizeOf(tuning) == 68 && Marshal.OffsetOf(tuning, "FighterTugs").ToInt32() == 6 &&
            Marshal.OffsetOf(tuning, "CloakCd").ToInt32() == 38 && Marshal.OffsetOf(tuning, "PatrolChaseTenths").ToInt32() == 61 &&
            Marshal.OffsetOf(tuning, "GunRecallCd").ToInt32() == 62 && Offset("GunRecallUntil") == 371 &&
            Marshal.OffsetOf(tuning, "PackSeconds").ToInt32() == 63 && Marshal.OffsetOf(tuning, "PackCooldown").ToInt32() == 64 &&
            Marshal.OffsetOf(tuning, "CurtainWindow").ToInt32() == 65 && Marshal.OffsetOf(tuning, "CurtainSeconds").ToInt32() == 66 &&
            Marshal.OffsetOf(tuning, "CurtainCooldown").ToInt32() == 67 &&
            Offset("CageMultiplier") == 379 && Offset("PackUntil") == 380 &&
            Offset("CurtainUntil") == 388 && Offset("CurtainDoor") == 396 &&
            Marshal.OffsetOf(tuning, "MoleSwapTenths").ToInt32() == 50 &&
            Offset("Struggle") == 104 && Offset("TaskProgress") == 133 && Offset("Tuning") == 145 &&
            Offset("CarryBoost") == 213 && Offset("PuppetActor") == 214 && Offset("PuppetShell") == 222 &&
            Offset("GoalLockUntil") == 230 && Offset("MoleOwnerPlusOne") == 238 && Offset("HuntUntil") == 246 &&
            Offset("HuntTier") == 254 && Offset("TrapMeters") == 255 && Offset("Features") == 259 &&
            Enum.GetUnderlyingType(Advanced("TaskFeatures")) == typeof(byte));
        Log($"channel={Read(_session, "Channel")} payload={Read(_session, "FrameBytes")} frame={Marshal.SizeOf(frame)} " +
            $"report={Read(_session, "ReportBytes")} cast={Read(_session, "CastBytes")} " +
            $"action={Read(_session, "ActionBytes")} aimed={Read(_session, "AimedBytes")} tuning={Marshal.SizeOf(tuning)} sight={Read(_session, "SightBytes")}");
    }

    private static bool NoPackOrCurtain => (double)Read(State, "PackUntil") == 0 &&
        (double)Read(State, "CurtainUntil") == 0 && (byte)Read(State, "CurtainDoor") == 0;

    // The shared settings must match the host, even in scenarios without either role.
    private static bool DefaultPackAndCurtain(byte[] data, int p) =>
        data[p + 212] == 6 && data[p + 213] == 30 && data[p + 214] == 8 &&
        data[p + 215] == 2 && data[p + 216] == 30;

    private static IEnumerable<Func<bool>> StartRound()
    {
#if TRIO_CARGO
        foreach (var step in StartCargoRound())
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
            (double)Read(State, "GunRecallUntil") == 0 && (byte)Read(State, "CageMultiplier") == 0 && NoPackOrCurtain &&
            Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null);
#if TRIO_CARGO
        CheckCargoLobby();
#endif
        yield break;
    }
}
