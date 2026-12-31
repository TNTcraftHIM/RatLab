using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static string Scenario => "Spirit";
    private const string Tag = "spirit", PilotJob = "Medium", ChefJob = "Listen";
    internal static Vector2 Move => Vector2.zero;
    private static readonly Vector3 Lane = new(-10.887f, 0, -3.924f);
    private static int _presses, _cages;
    private static bool _rising;
    private static byte Rate => (byte)Read(State, "CageMultiplier");
    private static bool Afterlife => (bool)Read(_local, "Afterlife");
    private static bool Live => !_badPacket && Fresh && Epoch == _epoch &&
        Game.CurrentGameState.Value == GameState.InGame && Game.CurrentGameResult.Value == GameResult.None;

    private static void InstallScenario(Harmony harmony, string[] args) => WatchPackets(harmony);
    private static void ResetMeasurements()
    {
        _presses = _cages = 0;
        _rising = false;
    }

    private static void TickScenario()
    {
        if (PressF && InputController.instance.GetTauntTriggered())
            _presses++;
    }

    private static void Incoming(ulong sender, FastBufferReader reader)
    {
        var packet = Unpack(sender, reader);
        switch (packet?.Kind)
        {
            case null:
                break;
            case "Action" when !RoleBook.Ported("Medium"):
                _requests++;
                _badPacket |= !Host || !_rising || _requests != 1 || !_actor || sender != _actor.OwnerClientId ||
                    packet.Epoch != _epoch || packet.Action != 5 || Game.GetControlledPlayerControllerForClient(sender) is not GhostController;
                Log($"spiritWire message={packet.Kind} epoch={packet.Epoch} sender={sender} action={packet.Action} bytes={packet.Bytes}");
                break;
            case "Press" when RoleBook.Ported("Medium") && packet.Role == "Medium":
                _requests++;
                _badPacket |= !Host || !_rising || _requests != 1 || !_actor || sender != _actor.OwnerClientId ||
                    packet.Epoch != _epoch || !RolePressed(packet, "Medium") || Game.GetControlledPlayerControllerForClient(sender) is not GhostController;
                Log($"spiritWire message={packet.Kind} role={packet.RoleKey:x16} epoch={packet.Epoch} sender={sender} bytes={packet.Bytes}");
                break;
            case "State":
                byte rate = packet.Get<byte>("CageMultiplier");
                bool match = ReadState(sender, packet, 0, hunger: true);
                _badPacket |= rate is not (0 or 2);
                if (!match)
                    return;
                _frames++;
                string job = packet.Name("Job");
                _badPacket |= job is not ("None" or "Ghost" or "Medium") || packet.Name("Style") != "Listen" ||
                    packet.Get<int>("Layout") != 0 || packet.Get<double>("BoostUntil") != 0 || (job == "Ghost" && rate != 0);
                break;
            case "Numbers":
                ReadRoleSettings(sender, packet,
                    ("Listen", "warning", "WarningTenths", 5));
                if (!RoleBook.Ported("Medium"))
                {
                    if (RoleBook.HasTuning("Spirit"))
                        _badPacket |= packet.Get<byte>("Spirit") != 16;
                    if (RoleBook.HasTuning("SpiritRest"))
                        _badPacket |= packet.Get<byte>("SpiritRest") != 0;
                    if (RoleBook.HasTuning("SpiritRecharge"))
                        _badPacket |= packet.Get<byte>("SpiritRecharge") != 3;
                }
                break;
            default:
                Unexpected(packet, sender);
                break;
        }
    }

    private static bool Controls(PlayerController body) => body && body.IsSpawned &&
        body.ControllingClientIdVar.Value == body.OwnerClientId && body.IsOwner == body.IsControlled &&
        Game.GetControlledPlayerControllerForClient(body.OwnerClientId) == body;
    private static bool Corpse(RatController rat) => rat && rat.IsSpawned && !rat.IsControlled &&
        rat.RatStateVar.Value == RatController.RatState.Dead && rat.ControllingClientIdVar.Value == 999 &&
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone();
    private static bool LiveBody(RatController rat) => Controls(rat) && !rat.IsStunnedOrDead() && !rat.IsInCage();
    private static bool SkillLine(string text)
    {
        var root = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        return root && root.GetComponentsInChildren<TextMeshProUGUI>().Any(line => Visible(line) &&
            line.text == text && !line.isTextTruncated);
    }

    private static int Score(RatController rat, ScoreDataField_Rat field)
    {
        foreach (var row in Game.ScoreDatas)
            if (!row.IsChefData && row.ClientId == rat.OwnerClientId)
                return row.GetValue(field);
        return 0;
    }

    // Use the same native hold, caging and scored door timer as RushTrio. The score is per match.
    // Both rats must be on their second scored capture and first hunger tier after returning to life.
    private static IEnumerable<Func<bool>> CageOnce(string step, RatController rat, RatController helper)
    {
        var cage = Game.RatCage;
        var door = cage.CageDoorInteractable;
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        int count = Score(rat, ScoreDataField_Rat.TimesTrapped);
        int saved = Score(helper, ScoreDataField_Rat.RatsFreed);
        Require("both bodies free before capture " + step, Live && Rate == 0 && LiveBody(rat) && LiveBody(helper) &&
            !_chef.IsHoldingItem && !rat.HeldObject && !helper.HeldObject && count == (step is "reset" or "rise" ? 1 : 0));
        if (Cook)
            _chef.TeleportTo(ChefFloor(Lane + Vector3.right), Quaternion.LookRotation(Vector3.left));
        else if (rat.IsOwner)
            rat.TeleportTo(Floor(Lane), Quaternion.identity);
        else
            helper.TeleportTo(Floor(Lane + Vector3.back * .8f), Quaternion.identity);
        Physics.SyncTransforms();
        yield return Gate(step + "-grab");
        yield return Delay(.4f);
        if (Cook)
        {
            Require("native rat pickup allowed " + step, grip && grip.CanBeInteractedBy(_chef));
            grip.StartInteract(_chef);
        }
        yield return Until(step + " both sides of native grip", () => _chef.HeldRat == rat && rat.IsHeldByChef &&
            rat.HeldByVar.Value.TryGet(out ChefController chef) && chef == _chef);
        yield return Gate(step + "-held");
        if (Cook)
        {
            Require("real cage target available " + step, cage.CanBeInteractedBy(_chef));
            cage.StartInteract(_chef);
        }
        yield return Until(step + " original capture and first hunger tier", () => !_chef.HeldRat && !rat.IsHeldByChef &&
            rat.IsInCage() && !door.IsOpenVar.Value && Score(rat, ScoreDataField_Rat.TimesTrapped) == count + 1 &&
            Rate == (rat.IsOwner ? 2 : 0) && SkillLine("第 1 次入笼 · 饥饿 ×2") == rat.IsOwner);
        if (Host)
        {
            float hungry = rat.HungerAmountVar.Value, free = helper.HungerAmountVar.Value;
            yield return Delay(.65f);
            float outside = free - helper.HungerAmountVar.Value;
            float ratio = (hungry - rat.HungerAmountVar.Value) / outside;
            Log($"cageDrain step={step} measured={ratio:F3}");
            Require("native drain twice the free rat " + step, outside > 0 && Mathf.Abs(ratio - 2) < .025f);
        }
        Require("one real prisoner and no second tier " + step, Live && !helper.IsInCage() &&
            Rate == (rat.IsOwner ? 2 : 0) && rat.IsInCage() && !door.IsOpenVar.Value);
        _cages++;
        Log($"spiritCage step={step} actor={rat.NetworkObjectId} owner={rat.OwnerClientId} score={count + 1} rate={Rate}");
        yield return Gate(step + "-caged");
        if (helper.IsOwner)
        {
            Require("native rescue permitted " + step, door.CanBeInteractedBy(helper));
            door.StartInteract(helper);
        }
        yield return Until(step + " scored rescue", () => door.IsOpenVar.Value &&
            Score(helper, ScoreDataField_Rat.RatsFreed) == saved + 1);
        yield return Gate(step + "-rescue");
        if (rat.IsOwner)
            rat.TeleportTo(Floor(Lane), Quaternion.identity);
        yield return Until(step + " normal hunger outside", () => LiveBody(rat) && Rate == 0 &&
            !SkillLine("第 1 次入笼 · 饥饿 ×2"));
        yield return Gate(step + "-free");
    }

    private static IEnumerable<Func<bool>> Die(string step, RatController rat, Vector3 place)
    {
        ulong owner = rat.OwnerClientId;
        if (rat.IsOwner)
            rat.TeleportTo(Floor(place), Quaternion.identity);
        yield return Gate(step + "-place");
        yield return Delay(.45f);
        Require("one living teammate outside the cage " + step, Live && LiveBody(_actor) && LiveBody(_shell));
        yield return Gate(step + "-kill");
        if (rat.IsOwner)
            rat.KillMeServerRpc();
        // The native owner waits three seconds, parks the old rat and requests its own ghost.
        GhostController Soul() => Game.GetControlledPlayerControllerForClient(owner) as GhostController;
        string job = step == "medium" ? "Medium" : "Ghost";
        yield return Until(step + " true death, native ghost and personal frame", () => Corpse(rat) && Controls(Soul()) &&
            (!rat.IsOwner || Live && Job == job && Id("Actor") == Soul().NetworkObjectId &&
                (double)Read(State, "BoostUntil") == 0 && Rate == 0 && Afterlife == (job == "Medium")), 9);
        var ghost = Soul();
        Require("only the dead player's ghost has control " + step, Live && Controls(ghost) &&
            !ReadProjection() && LiveBody(rat == _actor ? _shell : _actor) &&
            (!ghost.IsOwner || ghost.CanControlCharacter()));
        Log($"spiritDeath step={step} actor={rat.NetworkObjectId} owner={owner} ghost={ghost.NetworkObjectId} job={job}");
        yield return Gate(step + "-dead");
    }

    private static bool ReadProjection() => (bool)Read(Advanced("Projection"), "Active");
    private static GhostController SoulOf(RatController rat) =>
        (GhostController)Game.GetControlledPlayerControllerForClient(rat.OwnerClientId);

    private static IEnumerable<Func<bool>> AimSpirit(string step, GhostController ghost, RatController donor)
    {
        bool seek = step == "seek", rise = step == "rise";
        var destination = seek ? _actor : donor;
        var at = destination.CharacterController.transform.position + Vector3.up * .14f + Vector3.back * .32f;
        if (Pilot)
            ghost.TeleportTo(at, Quaternion.identity);
        yield return Until(step + " ghost arrived", () => Vector3.Distance(ghost.CharacterController.transform.position,
            destination.CharacterController.transform.position) < .65f);
        yield return Delay(.35f);
        if (Pilot)
        {
            string label = rise ? "按 F 还魂" : "靠近另一只鼠的尸体";
            yield return Until(step + " visible local spirit action", () => step == "spent"
                ? Job == "Ghost" && !Afterlife && !SkillLine("借尸还魂") && !SkillLine("按 F 还魂")
                : Afterlife && SkillLine("借尸还魂") && SkillLine(label), 3);
        }
        Require("only a first ghost can use a teammate corpse " + step, Live && Controls(ghost) && Corpse(destination) &&
            Corpse(_actor) && (destination.OwnerClientId != ghost.OwnerClientId) == !seek && LiveBody(_shell) &&
            Vector3.Distance(ghost.CharacterController.transform.position, destination.CharacterController.transform.position) <= .75f &&
            (seek || !Physics.Linecast(ghost.CharacterController.bounds.center, destination.CharacterController.bounds.center,
                LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore)));
        Log($"spiritAim step={step} ghost={ghost.NetworkObjectId} donor={(seek ? "-" : donor.NetworkObjectId.ToString())} ready={rise}");
        _rising = rise;
        yield return Gate(step + "-aim");
        if (seek)
            yield break;
        if (Pilot)
        {
            Require("owner-controlled F on ghost " + step, ghost.CanControlCharacter() && ghost.IsOwner);
            Log($"spiritF step={step} ghost={ghost.NetworkObjectId}");
            Taunt();
        }
        yield return Delay(.45f);
        if (!rise)
        {
            Require("spent passive leaves second ghost and valid corpse intact", Live && Controls(ghost) &&
                Corpse(donor) && _requests == (Host ? 1 : 0) && (!Pilot || _presses == 2 && Job == "Ghost" && !Afterlife));
            yield return Gate("spent-denied");
        }
    }

    private static IEnumerable<Func<bool>> Revive(string step, RatController dead, RatController donor = null)
    {
        var ghost = SoulOf(dead);
        bool rise = step == "rise";
        ulong owner = dead.OwnerClientId, ghostId = ghost.NetworkObjectId;
        ulong donorId = donor ? donor.NetworkObjectId : 0;
        Vector3 from = donor ? donor.CharacterController.transform.position : default;
        if (rise)
        {
            foreach (var key in new[] { "seek", "rise" })
                foreach (var wait in AimSpirit(key, ghost, donor))
                    yield return wait;
        }
        else
            foreach (var wait in ReviveRitual(step, ghost))
                yield return wait;
        bool medium = dead == _actor;
        string restored = medium ? "Medium" : "None";
        RatController Current() => Game.GetControlledPlayerControllerForClient(owner) as RatController;
        yield return Until(step + " ghost retired and new body controlled", () => (!ghost || !ghost.IsSpawned) &&
            LiveBody(Current()) && Current() != dead && !Net.SpawnManager.SpawnedObjects.ContainsKey(ghostId) &&
            (!rise || !Net.SpawnManager.SpawnedObjects.ContainsKey(donorId)) &&
            (!dead.IsOwner || Live && Job == restored && Id("Actor") == Current().NetworkObjectId && Rate == 0 && !Afterlife));
        var body = Current();
        Require("one new body without stealing its donor's owner " + step, Live && Corpse(dead) && !ReadProjection() &&
            body.OwnerClientId == owner && body.HungerAmountVar.Value > .94f && LiveBody(medium ? _shell : _actor) &&
            Game.RatControllers.Count(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead) == 2 &&
            (!rise || (!donor || !donor.IsSpawned) && Vector3.Distance(body.CharacterController.transform.position, from) < .25f &&
                _requests == (Host ? 1 : 0)));
        if (medium)
            _actor = body;
        else
            _shell = body;
        _rising = false;
        Log($"spiritLife step={step} owner={owner} ghost={ghostId} body={body.NetworkObjectId} old={dead.NetworkObjectId} " +
            $"donor={(rise ? donorId.ToString(CultureInfo.InvariantCulture) : "-")} job={restored}");
        yield return Gate(step + "-life");
    }

    private static IEnumerable<Func<bool>> CheckSeatRound()
    {
        foreach (var wait in LightRitual())
            yield return wait;
        foreach (var wait in CageOnce("normal", _shell, _actor))
            yield return wait;
        var first = _shell;
        foreach (var wait in Die("normal", first, Lane + Vector3.forward * .55f))
            yield return wait;
        foreach (var wait in Revive("normal", first))
            yield return wait;
        foreach (var wait in CageOnce("reset", _shell, _actor))
            yield return wait;
        foreach (var wait in CageOnce("medium", _actor, _shell))
            yield return wait;
        foreach (var wait in Die("medium", _actor, Lane + Vector3.right * 1.55f))
            yield return wait;
        foreach (var wait in Revive("rise", _actor, first))
            yield return wait;
        foreach (var wait in CageOnce("rise", _actor, _shell))
            yield return wait;
        // A different real teammate corpse is available for the second attempt. Keep one rat alive.
        var second = _shell;
        foreach (var wait in Die("donor", second, Lane + Vector3.forward * .55f))
            yield return wait;
        foreach (var wait in Revive("donor", second))
            yield return wait;
        foreach (var wait in Die("spent", _actor, Lane + Vector3.right * 1.55f))
            yield return wait;
        foreach (var wait in AimSpirit("spent", SoulOf(_actor), second))
            yield return wait;
        foreach (var wait in Revive("spent", _actor))
            yield return wait;
        Require("only one afterlife request and four first-tier captures", Live && _taunts == 0 &&
            _presses == (Pilot ? 2 : 0) && _requests == (Host ? 1 : 0) && _shifts == 0 && _cages == 4 &&
            Corpse(second) && LiveBody(_actor) && LiveBody(_shell) && !Afterlife && !ReadProjection() && Rate == 0 &&
            !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned) &&
            (Host ? _frames == 0 : _frames > 0));
        Log($"spiritEnd epoch={_epoch} frames={_frames} presses={_presses} requests={_requests} cages={_cages} clear=True");
    }

    private static void VerifyTeardown()
    {
        Require("spirit state retired in lobby", !_badPacket && !Afterlife && !ReadProjection() &&
            !Game.AllPlayerControllers.Any(c => c is GhostController && c && c.IsSpawned) &&
            Game.RatControllers.All(r => r && r.IsSpawned && r.RatStateVar.Value != RatController.RatState.Dead));
    }
}
