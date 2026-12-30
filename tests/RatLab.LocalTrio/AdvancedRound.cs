using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace RatLab.LocalTrio;

// Shared by the scenarios that play with Advanced enabled.
public sealed partial class TrioProbe
{
    private const int FrameBytes = 379;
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
        Require("v42 wire sizes", (string)Read(_session, "Channel") == "ratlab.advanced.v42" &&
            (int)Read(_session, "FrameBytes") == FrameBytes && (int)Read(_session, "ReportBytes") == 32 &&
            (int)Read(_session, "SightBytes") == SightPacket.Bytes && SightPacket.Layout(Advanced("ScoutSignal")) &&
            (int)Read(_session, "ActionBytes") == 5 && (int)Read(_session, "AimedBytes") == 8 &&
            (int)Read(_session, "DuelBytes") == 45 && Marshal.SizeOf(Advanced("DuelRequest")) == 41 &&
            (int)Read(_session, "ExileBytes") == 22 && Marshal.SizeOf(Advanced("ExileReport")) == 18 &&
            Offset("Exile") == 321 && Marshal.SizeOf(Advanced("ExileState")) == 45 &&
            (int)Enum.Parse(Advanced("EffectKind"), "Patrol") == 19 &&
            (int)Enum.Parse(Advanced("EffectKind"), "ShepherdJump") == 16 &&
            Offset("Duel") == 255 && Marshal.SizeOf(Advanced("DuelState")) == 66 &&
            (int)Read(_session, "CastBytes") == 40 && Marshal.SizeOf(Advanced("Cast")) == 36 &&
            Marshal.SizeOf(Advanced("MoleView")) == 28 && Marshal.SizeOf(frame) == 375 &&
            Marshal.SizeOf(tuning) == 63 && Marshal.OffsetOf(tuning, "FighterTugs").ToInt32() == 6 &&
            Marshal.OffsetOf(tuning, "CloakCd").ToInt32() == 38 && Marshal.OffsetOf(tuning, "PatrolChaseTenths").ToInt32() == 61 &&
            Marshal.OffsetOf(tuning, "GunRecallCd").ToInt32() == 62 && Offset("GunRecallUntil") == 366 &&
            Offset("CageMultiplier") == 374 &&
            Marshal.OffsetOf(tuning, "MoleSwapTenths").ToInt32() == 50 &&
            Offset("Struggle") == 104 && Offset("TaskProgress") == 133 && Offset("Tuning") == 145 &&
            Offset("CarryBoost") == 208 && Offset("PuppetActor") == 209 && Offset("PuppetShell") == 217 &&
            Offset("GoalLockUntil") == 225 && Offset("MoleOwnerPlusOne") == 233 && Offset("HuntUntil") == 241 &&
            Offset("HuntTier") == 249 && Offset("TrapMeters") == 250 && Offset("Features") == 254 &&
            Enum.GetUnderlyingType(Advanced("TaskFeatures")) == typeof(byte));
        Log($"channel={Read(_session, "Channel")} payload={Read(_session, "FrameBytes")} frame={Marshal.SizeOf(frame)} " +
            $"report={Read(_session, "ReportBytes")} cast={Read(_session, "CastBytes")} " +
            $"action={Read(_session, "ActionBytes")} aimed={Read(_session, "AimedBytes")} tuning={Marshal.SizeOf(tuning)} sight={Read(_session, "SightBytes")}");
    }

    private static IEnumerable<Func<bool>> StartRound()
    {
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
    }

    private static IEnumerable<Func<bool>> ReleaseRound()
    {
        Require("lobby retires match", Epoch == 0 && !Fresh && !Paired && Id("MoleOwnerPlusOne") == 0 &&
            (double)Read(State, "GunRecallUntil") == 0 && (byte)Read(State, "CageMultiplier") == 0 &&
            Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null);
        yield break;
    }
}
