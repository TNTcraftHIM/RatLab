using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using HarmonyLib;

namespace RatLab.LocalTrio;

// Shared by the three scenarios that play with Advanced enabled.
public sealed partial class TrioProbe
{
    private const int FrameBytes = 236;
    private static uint _epoch;
    private static int _frames;
#if TRIO_GUEST_CHEF
    private static bool GuestCooks => true;
#else
    private static bool GuestCooks => false;
#endif
    private static bool ReadyForRound => Fresh;
    private static bool RoundDetached => !_badPacket;

    private static void UnexpectedMeal()
    {
        _badPacket = true;
        Log("FAIL unexpected meal request");
    }

    private static void WatchPackets(Harmony harmony, string mealHook = nameof(UnexpectedMeal))
    {
        harmony.Patch(AccessTools.Method(_session, "Receive"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(Incoming)));
        harmony.Patch(AccessTools.Method(_session, "RequestMeal"), prefix: new HarmonyMethod(typeof(TrioProbe), mealHook));
    }

    private static void VerifyProtocol()
    {
        var frame = Advanced("Frame");
        int Offset(string name) => Marshal.OffsetOf(frame, name).ToInt32();
        var meal = Advanced("MealIntent");
        Require("v24 meal 17 + epoch 4", (int)Read(_session, "MealBytes") == 21 && Marshal.SizeOf(meal) == 17 &&
            Marshal.OffsetOf(meal, "Eater").ToInt32() == 0 && Marshal.OffsetOf(meal, "Target").ToInt32() == 8 &&
            Marshal.OffsetOf(meal, "Corpse").ToInt32() == 16);
        Require("v24 wire sizes", (string)Read(_session, "Channel") == "ratlab.advanced.v24" &&
            (int)Read(_session, "FrameBytes") == FrameBytes && (int)Read(_session, "ReportBytes") == 32 &&
            (int)Read(_session, "ActionBytes") == 5 && (int)Read(_session, "AimedBytes") == 8 &&
            (int)Read(_session, "CastBytes") == 40 &&
            Marshal.SizeOf(Advanced("MoleView")) == 28 && Marshal.SizeOf(frame) == 232 &&
            Marshal.SizeOf(Advanced("Tuning")) == 41 && Offset("TaskProgress") == 133 &&
            Offset("PuppetActor") == 187 && Offset("PuppetShell") == 195 &&
            Offset("MoleOwnerPlusOne") == 211 && Offset("HuntUntil") == 219 && Offset("HuntTier") == 227 &&
            Offset("TrapMeters") == 228);
        Log($"channel={Read(_session, "Channel")} payload={Read(_session, "FrameBytes")} frame={Marshal.SizeOf(frame)} " +
            $"report={Read(_session, "ReportBytes")} cast={Read(_session, "CastBytes")} " +
            $"action={Read(_session, "ActionBytes")} aimed={Read(_session, "AimedBytes")} " +
            $"meal={Read(_session, "MealBytes")} intent={Marshal.SizeOf(meal)}");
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
            Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null);
        yield break;
    }
}
