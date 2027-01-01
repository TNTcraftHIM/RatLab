using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool _chefReady;
    private static (ulong Owner, ulong Chef, ulong Pilot, ulong Partner)? _retired;
    private static float _promptAt, _firstFill;
    private static int _lastWait, _firstGreen, _lastGreen, _timeout, _localGreen;
    private static bool _beforePrompt;

    // Read the rendered prompt immediately after the production tick, including the frame
    // when it becomes a miss. Do not use the timer under test as the reference clock.
    private static void SampleRescue()
    {
        if (_seatRound != 2 || !_listening)
            return;
        var door = Game.RatCage.CageDoorInteractable;
        if (!door.IsTimingVar.Value || door.IsOpenVar.Value || _timeout >= 0)
            return;
        float fill = door.FillAmountVar.Value;
        _badPacket |= door.InteractingPlayer != _shell || door.InteractionTime != (Host ? 3.75f : 5f);
        if (!Partner)
            return;
        string prompt = CueText("Prompt/Action");
        if (fill < .4f)
        {
            _beforePrompt = true;
            _badPacket |= prompt.Length != 0;
            return;
        }
        if (_promptAt < 0)
        {
            _promptAt = Time.time;
            _firstFill = fill;
        }
        int local = Mathf.RoundToInt((Time.time - _promptAt) * 1000f);
        int ms = Host ? Mathf.RoundToInt(fill * 3.75f * 1000f) - 1500 : local;
        _badPacket |= !Keyboard.current.eKey.isPressed || !_beforePrompt;
        if (prompt == "进绿区时按一下")
        {
            _badPacket |= _firstGreen >= 0 || ms >= 850;
            _lastWait = ms;
        }
        else if (prompt == "现在按！")
        {
            _badPacket |= ms is < 850 or >= 1150;
            if (_firstGreen < 0)
            {
                _firstGreen = ms;
                _localGreen = local;
                var hud = Canvas.GetScreen<GameScreen>().transform.Find("RatLab Bottle Check/Prompt");
                _badPacket |= hud.Find("Keycap").GetComponent<Image>().color !=
                    hud.Find("Track/Target").GetComponent<Image>().color;
            }
            _lastGreen = ms;
        }
        else
        {
            _badPacket |= prompt.Length != 0 || CueText("Result") != "失手！已报出笼子的位置" ||
                _lastWait < 0 || _firstGreen < 0 || _lastGreen < _firstGreen;
            _timeout = ms;
            Log($"careTiming helper={_shell.NetworkObjectId} fill={_firstFill:F6} green={_lastWait}/{_firstGreen} " +
                $"timeout={_lastGreen}/{_timeout} local={_localGreen}/{local} held=E");
        }
    }

    private static IEnumerable<Func<bool>> TimedRescues()
    {
        var cage = Game.RatCage;
        var door = cage.CageDoorInteractable;
        var entry = door.GetComponent<Collider>();
        Vector3 closed = entry.bounds.center;
        Quaternion angle = door.DoorTransform.localRotation;
        Vector3 spot = cage.RatTargetTransform.position;
        Vector3 offset = cage.transform.forward * .085f; // Same spacing as the practice rescue lesson.
        if (Host)
        {
            Game.ChangeCageOpenTimeServerRpc(5f);
            // As in GameManager.SpawnTestChefsAndRats, leave the extra stock body unclaimed.
            var extra = UnityEngine.Object.Instantiate(PrefabManager.instance.RatObject);
            extra.transform.position = spot + offset;
            extra.Spawn(destroyWithScene: true);
        }
        yield return Until("one extra native rat and five-second base", () =>
            Game.CageOpenTimeVar.Value == 5f && Game.RatControllers.Count == 3);
        var spare = Game.RatControllers.Single(r => r != _actor && r != _shell);
        foreach (bool rescueByHost in new[] { true, false })
        {
            // The host saves first regardless of the initial role draw.
            if ((_shell.OwnerClientId == 0) != rescueByHost)
                (_actor, _shell) = (_shell, _actor);
            // IsOpenVar clears before the native door finishes swinging back into position.
            yield return Until("door closed", () => !door.IsOpenVar.Value && !door.IsTimingVar.Value &&
                Quaternion.Angle(angle, door.DoorTransform.localRotation) < 1f &&
                Vector3.Distance(closed, entry.bounds.center) < .01f);
            if (Pilot)
                _actor.TeleportTo(spot - offset, Quaternion.identity);
            yield return Until("two caged and one free", () => spare && spare.IsSpawned && !spare.IsControlled &&
                !spare.IsStunnedOrDead() && spare.IsInCage() && _actor.IsInCage() && !_actor.IsStunnedOrDead() &&
                MovingOn(_shell) && Freed() == 0);
            // Let the previous rescuer vacate the approach on every peer before swapping places.
            yield return SeatGate("caged-" + rescueByHost);
            if (Partner)
            {
                yield return AimDoor(door);
                Log($"rescue aim helper={_shell.NetworkObjectId} door={entry.bounds.center:F3} " +
                    $"rat={_shell.CharacterController.transform.position:F3} offered={Offered(_shell, door)}");
            }
            _alerts = _requests = 0;
            _beforePrompt = _sawAlert = false;
            _promptAt = _lastWait = _firstGreen = _lastGreen = _timeout = -1;
            _listening = true;
            yield return SeatGate("ready-" + rescueByHost);
            if (Partner)
                Keys(Key.E);
            yield return Until("native faster rescue", () => door.IsTimingVar.Value && door.InteractingPlayer == _shell &&
                door.InteractionTime == (Host ? 3.75f : 5f));
            float duration = door.InteractionTime;
            yield return Until("native opening scores both", () => door.IsOpenVar.Value && Freed() == 2);
            if (Partner)
                Keys();
            _listening = false;
            Require("complete green window and one alert", Live && _chefReady == Host && (!Partner || _timeout >= 1150) &&
                _sawAlert == Cook && _alerts == (Host ? 1 : 0) && _requests == (Host && !rescueByHost ? 1 : 0));
            Log($"careRescue helper={_shell.NetworkObjectId} spare={spare.NetworkObjectId} base={Game.CageOpenTimeVar.Value:R} duration={duration:R} " +
                $"reports={_requests} alert={_sawAlert} saved={Freed()}");
            yield return SeatGate("rescued-" + rescueByHost);
            if (Pilot)
                _actor.TeleportTo(Floor(Lane), Quaternion.identity);
            yield return Until("both players free", () => MovingOn(_actor) && MovingOn(_shell));
        }
        _retired = (_chef.OwnerClientId, _chef.NetworkObjectId, _actor.NetworkObjectId, _shell.NetworkObjectId);
    }
}
