using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;

namespace RatLab.LocalTrio;

// Shared by the scenarios that play with Advanced enabled.
public sealed partial class TrioProbe
{
    private static uint _epoch, _settingsEpoch;
    private static int _frames;
#if TRIO_GUEST_CHEF
    private static bool GuestCooks => true;
#else
    private static bool GuestCooks => false;
#endif
    // A guest opens the match once its first state and the settings are both in. Settings are sent once per match.
    private static bool ReadyForRound => Fresh && (Host || _settingsEpoch == Epoch);
    private static bool RoundDetached => !_badPacket;

    private static void WatchPackets(Harmony harmony) =>
        harmony.Patch(AccessTools.Method(_session, "Handle"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(Incoming)));

    private static void VerifyProtocol()
    {
        if (Scenario is "Local" or "Cards" or "Props" or "Spirit" or "Angel" or "Care" or "LastDraw")
        {
            var settings = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
            Require("no ritual scaling setting is bound", !settings.TryGetEntry<bool>("Match", "ScaleRitualUses", out _));
            Require("role cage check defaults on and follows the host fixture",
                settings.TryGetEntry<bool>("Match", "CageCheck", out var check) && (bool)check.DefaultValue &&
                check.Value == (!Host || Scenario != "Spirit"));
        }
        static int Code(string type, string name) => Convert.ToInt32(Enum.Parse(Advanced(type), name));
        Require("Advanced wire contract", (string)Read(_session, "Channel") == MatchChannel &&
            AccessTools.Field(_session, "Afterlife") == null &&
            !Enum.IsDefined(Advanced("Message"), "Action") && Enum.IsDefined(Advanced("Message"), "Choice") &&
            Enum.IsDefined(Advanced("Message"), "Refuse") &&
            (byte)Read(Advanced("CareRequest"), "UntrapCue") == 5 &&
            Code("Job", "Tarot") == 14 && Code("ChefStyle", "Gambler") == 8 &&
            !Enum.IsDefined(Advanced("Job"), 15) && !Enum.IsDefined(Advanced("ChefStyle"), 9) &&
            Code("EffectKind", "ShepherdJump") == 16 && Code("EffectKind", "Patrol") == 19 && Code("EffectKind", "SnarePrompt") == 24 &&
            Code("EffectKind", "WardenEnd") == 25 && Code("EffectKind", "WardenHold") == 26 &&
            Code("TaskFeatures", "Bottle") == 2 && Code("TaskFeatures", "CageCheck") == 16 &&
            Code("TaskFeatures", "FastPoison") == 32 && Code("TaskFeatures", "All") == 127);
#if TRIO_PROPS
        Require("props bowl=23", Code("EffectKind", "Bowl") == 23);
#endif
        Log($"channel={Read(_session, "Channel")} {Packet.Layout()}");
    }

    private static byte Tuned(string skill) => RoleBook.Skill(skill);
    private static int RoleNumber(string role, string key, string legacySkill) => RoleBook.Setting(role, key, legacySkill);

    // Copy a message before Session reads it. Null means it was already rejected here.
    private static Packet Unpack(ulong sender, FastBufferReader reader)
    {
        var packet = new Packet(reader);
        if (packet.Valid && packet.Epoch != 0 && (_epoch == 0 || packet.Epoch == _epoch))
            return packet;
        Unexpected(packet, sender);
        return null;
    }

    private static void Unexpected(Packet packet, ulong sender)
    {
        _badPacket = true;
        Log($"unexpected wire message={packet.Kind} bytes={packet.Bytes} epoch={packet.Epoch} sender={sender} valid={packet.Valid}");
    }

    // Only the host sends states. Outside a match they are empty, and duels, exile and gun recall never start here.
    private static bool ReadState(ulong sender, Packet packet, byte features, bool hunger = false)
    {
        bool match = packet.Name("Phase") == "Match";
        _badPacket |= Host || sender != NetworkManager.ServerClientId || (!match && packet.Name("Phase") != "Off") ||
            packet.Get<byte>("Features") != (match ? features : 0) || !packet.Idle("Duel", hunger ? "CageMultiplier" : null);
        return match;
    }

    // Retained for RushTrio compatibility; safely skips fields once retired from Tuning.
    private static void ReadSettings(ulong sender, Packet packet, params (string Skill, byte Value)[] expected)
    {
        var cards = new (string Skill, byte Value)[]
            { ("TarotCooldown", 30), ("GambleRange", 6), ("GambleSeconds", 6), ("GambleCooldown", 30) };
        _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch == _settingsEpoch ||
            cards.Concat(expected).Any(setting => RoleBook.HasTuning(setting.Skill) && packet.Get<byte>(setting.Skill) != setting.Value);
        _settingsEpoch = packet.Epoch;
    }

    // Validates Numbers wire values across ported roles (trailing RoleValues) and unported roles (Tuning).
    private static void ReadRoleSettings(ulong sender, Packet packet,
        params (string Role, string Key, string LegacySkill, int Value)[] expected)
    {
        _badPacket |= Host || sender != NetworkManager.ServerClientId || packet.Epoch == _settingsEpoch ||
            expected.Any(setting => !RoleBook.PacketMatches(packet, setting.Role, setting.Key, setting.LegacySkill, setting.Value));
        _settingsEpoch = packet.Epoch;
    }

    // The message no longer names the drawer. The sender's own body draws, so check the owner next to this.
    private static bool DrawsFor(Packet packet, RatController target) => packet.Role == "Tarot" && target &&
        packet.Get<ulong>("TargetPlusOne") == target.NetworkObjectId + 1 &&
        packet.Get<double>("At") is >= 0 and < double.PositiveInfinity;

    private static bool RolePressed(Packet packet, string role) => packet.Role == role &&
        packet.Get<ulong>("TargetPlusOne") == 0 &&
        packet.Get<double>("At") is >= 0 and < double.PositiveInfinity;

    private static bool DrawsLast(Packet packet) => RolePressed(packet, "Tarot");

    private static Func<bool> WaitForReports()
    {
        var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType();
        var matchVersionIssue = AccessTools.Method(api, "MatchVersionIssue");
        return Until("matching API and Advanced on all three lobby peers", () =>
            matchVersionIssue.Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }) == null, 20);
    }

    private static IEnumerable<Func<bool>> StartRound()
    {
#if TRIO_SEATS
        foreach (var step in StartSeatRound())
            yield return step;
#else
        yield return Gate("lobby");
        if (Host)
        {
            yield return WaitForReports();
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
            Convert.ToByte(Read(State, "Features")) == 0 && Convert.ToByte(Read(_session, "Features")) == 0 &&
            (double)Read(State, "GunRecallUntil") == 0 && (byte)Read(State, "CageMultiplier") == 0 &&
            Read(_puppet, "Actor") == null && Read(_puppet, "Shell") == null);
#if TRIO_SEATS
        CheckSeatLobby();
#endif
        yield break;
    }
}
