using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int _meterFrame = -1, _meterValue;
    private static bool _meterCooling, _sawFull;
    private static float _bar;

    // GameScreen.Update shrinks the idle native bar. Sample after the plugin draws in LateUpdate.
    private static void ObserveMeter(PlayerController actor)
    {
        if (_epoch == 0 || _stopped || actor is not RatController rat || !rat.IsOwner || !Holding(rat))
            return;
        var screen = Canvas.GetScreen<GameScreen>();
        var bar = screen.StatusBar;
        if (!bar || !bar.isActiveAndEnabled || bar.transform.parent.localScale != Vector3.one ||
            !string.IsNullOrEmpty(screen.StatusBarText.text))
            return;
        if (!screen.InteractElements.Any(row => row && row.Enable && Visible(row.InteractText) &&
            string.Equals(row.ControlName, "Taunt", StringComparison.OrdinalIgnoreCase) &&
            Clean(row.InteractText.text) == (Shell ? "Struggle" : "挣扎")))
            return;
        int value = Struggle;
        bool cooling = Wait > 0;
        var panel = screen.transform.Find("RatLab Skill/Ability");
        if (Fighter && !cooling)
        {
            var label = panel ? panel.Find("Time")?.GetComponent<TextMeshProUGUI>() : null;
            var fill = panel ? panel.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
            if (!Visible(label) || label.isTextOverflowing || Clean(label.text) != $"挣脱 {value}/{FighterPresses}" ||
                !fill || Mathf.Abs(fill.fillAmount - value / (float)FighterPresses) > .001f)
                return;
        }
        if (Shell && panel && panel.gameObject.activeInHierarchy)
            return;
        _meterValue = value;
        _meterCooling = cooling;
        _bar = bar.fillAmount;
        _sawFull |= _bar == 1;
        _meterFrame = Time.frameCount;
    }

    private static bool MeterReady(int value, bool cooling) => _meterFrame == Time.frameCount - 1 &&
        _meterValue == value && _meterCooling == cooling && _bar == (value % 2 == 1 ? .5f : 0f);

    // Stop at every half pair. Wait for the sender's actual personal frame and the
    // settled native bar, not merely a chef movement that might belong to an earlier tap.
    private static IEnumerable<Func<bool>> Press(string stage, int tap, int prior)
    {
        string test = stage + "-" + tap;
        bool cooling = stage == "cooldown";
        var passenger = stage == "ordinary" ? _shell : _actor;
        int wanted = cooling || passenger == _shell ? tap % 2 : tap;
        int pulses = prior + tap / 2;
        yield return Gate(test + "-press");
        if (passenger.IsOwner)
        {
            int count = _taunts;
            _sawFull = false;
            _f = Time.frameCount + 1;
            yield return Until(test + " frame and native meter", () => _taunts == count + 1 && Struggle == wanted &&
                Holding(passenger) && MeterReady(wanted, cooling), 4);
            Log($"sample stage={stage} tap={tap} actor={passenger.NetworkObjectId} progress={Struggle} bar={_bar:F1} full={_sawFull} wait={Wait:F3} held={Holding(passenger)}");
            Require(test + " owner progress and cooldown", Fresh && _sawFull == (tap % 2 == 0) &&
                (cooling ? Wait is > 0 and < 45 : Wait == 0));
        }
        yield return Until(test + " directed pull", () => Receipt(pulses), 4);
        yield return Gate(test + "-observed");
        Require(test + " same grip and event count", Holding(passenger) && !_dropped && !_lostControl &&
            !_badPacket && Receipt(pulses) && (passenger.IsOwner || Struggle == 0) &&
            (!Cook || tap % 2 != 0 || Applied == (Host ? _lastPull : _wireStamp)));
    }

    private static IEnumerable<Func<bool>> Grab(RatPickupInteractable grip, string stage)
    {
        yield return Gate(stage + "-pickup");
        if (Cook)
        {
            Require(stage + " native pickup", !_chef.HeldRat && grip.CanBeInteractedBy(_chef));
            grip.StartInteract(_chef);
        }
        yield return Until(stage + " fresh grip", () => Holding(grip.Rat) && grip.CanDropVar.Value &&
            (!grip.Rat.IsOwner || grip.Rat.CanControlCharacter() && Struggle == 0 && MeterReady(0, stage == "cooldown")), 5);
        yield return Gate(stage + "-grip");
        Require(stage + " starts empty", Holding(grip.Rat) && Struggle == 0);
    }

    private static IEnumerable<Func<bool>> Drop(RatPickupInteractable grip, string stage)
    {
        _watched = null;
        yield return Gate(stage + "-release");
        if (Cook)
        {
            Require(stage + " native drop", Holding(grip.Rat) && grip.CanBeInteractedBy(_chef));
            grip.StartInteract(_chef);
        }
        yield return Until(stage + " progress cleared", () => !_chef.HeldRat && !grip.Rat.IsHeldByChef && Struggle == 0, 4);
        yield return Gate(stage + "-released");
    }

    private static IEnumerable<Func<bool>> Ordinary(RatPickupInteractable grip)
    {
        _watched = _shell;
        var start = Body(_chef);
        var right = ChefBody.right;
        float eye = CameraYaw;
        for (int tap = 1; tap <= 11; tap++)
        {
            foreach (var wait in Press("ordinary", tap, OpeningPulls))
                yield return wait;
            if (tap == 1)
                Require("first ordinary F is quiet", Vector3.Distance(start, Body(_chef)) < .012f &&
                    (!Cook || Mathf.Abs(Mathf.DeltaAngle(eye, CameraYaw)) < .45f));
            if (tap == 2 && GuestCooks)
            {
                yield return Delay(.72f);
                float side = Vector3.Dot(Body(_chef) - start, right);
                float retained = Cook ? _latestSign * Mathf.DeltaAngle(eye, CameraYaw) : 0;
                Log($"ordinaryPulse side={side:F5} retained={retained:F3} held={OtherHeld}");
                Require("new passenger moves guest chef", Mathf.Abs(side) is > .34f and < .41f &&
                    (!Cook || side * _latestSign > .355f && retained is > 9.5f and < 10.5f && Applied == _wireStamp));
            }
        }
        yield return Delay(.78f);
        var end = Body(_chef);
        float heading = ChefBody.eulerAngles.y;
        yield return Delay(.25f);
        float drift = Vector3.Distance(end, Body(_chef));
        float yawDrift = Mathf.Abs(Mathf.DeltaAngle(heading, ChefBody.eulerAngles.y));
        Log($"ordinary taps=11 pulls=5 held={OtherHeld} drift={drift:F5} yawDrift={yawDrift:F3} height={_maxHeight:F5} pitch={_maxPitch:F4}");
        Require("ordinary passenger stays held after five pulls", OtherHeld && !_lostControl && !_dropped &&
            drift < .035f && (!Cook || yawDrift < .2f && _maxHeight < .005f && _maxPitch < .2f));
        if (Host && Cook)
        {
            float seriesTurn = Mathf.DeltaAngle(_seriesStart, ChefBody.eulerAngles.y);
            Log($"series balance={_balance} ordinary={_seriesSign} turn={seriesTurn:F4}");
            Require("bounded random signs accumulate after regrab", Mathf.Abs(_balance) <= 2 &&
                Mathf.Abs(seriesTurn - _seriesSign * 10) < .65f);
            Move = Vector2.up;
            yield return Until("matching unforced walk", () => _freeSteps == 6, 2);
            Log($"walk tug={_tugWalk:F6} free={_freeWalk:F6} steps={_tugSteps}/{_freeSteps} ratio={_tugWalk / _freeWalk:F4} held={OtherHeld}");
            Require("pull reduces forward inertia without disabling walking", OtherHeld && !_lostControl &&
                _tugSteps == _freeSteps && _freeWalk > .12f && _tugWalk > .02f && _tugWalk < _freeWalk * .85f);
        }
        foreach (var wait in Drop(grip, "ordinary"))
            yield return wait;
    }

    private static IEnumerable<Func<bool>> Escape(RatPickupInteractable grip)
    {
        foreach (var wait in Grab(grip, "fighter"))
            yield return wait;
        _watched = _actor;
        for (int tap = 1; tap < FighterPresses; tap++)
            foreach (var wait in Press("fighter", tap, OpeningPulls + 5))
                yield return wait;
        _watched = null;
        Require("seven valid presses cannot release", Held && !_dropped && Receipt(EscapePull - 1) &&
            (!Fighter || Struggle == FighterPresses - 1 && Wait == 0));
        yield return Gate("escape-ready");
        if (Fighter)
            _f = Time.frameCount + 1;
        yield return Until("fourth pulse and successful escape", () => Receipt(EscapePull) &&
            !_chef.HeldRat && !_actor.IsHeldByChef && Struggle == 0 && (!Fighter || Wait > 0), 4);
        double until = BoostUntil;
        double remaining = until == 0 ? 0 : until - Net.ServerTime.Time;
        Log($"escape taps={FighterPresses} pulls={FighterPresses / 2} free={!_actor.IsHeldByChef} progress={Struggle} wait={Wait:F3} boost={remaining:F3}");
        Require("eight presses release only the fighter", !_badPacket && !_lostControl && !_dropped &&
            (Fighter ? _taunts == OpeningPulls * 2 + FighterPresses && Wait is > 41 and <= 45 &&
                (float)Read(State, "Cooldown") == 45 && remaining is > 0 and <= 4.25 : Wait == 0 && until == 0));
        yield return Gate("escaped");
        yield return Delay(1.65f);
        yield return Until("grab lock lifted", () => !Cook || (float)Read(State, "GripLock") == 0);
        foreach (var wait in Grab(grip, "cooldown"))
            yield return wait;
        _watched = _actor;
        float before = Wait;
        var from = Body(_chef);
        var right = ChefBody.right;
        for (int tap = 1; tap <= 2; tap++)
            foreach (var wait in Press("cooldown", tap, EscapePull))
                yield return wait;
        yield return Delay(.75f);
        float side = Vector3.Dot(Body(_chef) - from, right);
        Log($"cooldown side={side:F5} before={before:F3} after={Wait:F3} held={Held} progress={Struggle}");
        Require("cooling fighter pulls without refreshing escape", Held && Struggle == 0 && !_badPacket &&
            !_dropped && !_lostControl && Mathf.Abs(side) is > .34f and < .41f &&
            (!Cook || side * _latestSign > .355f) && (!Fighter || Wait > 0 && Wait < before && BoostUntil == until));
        foreach (var wait in Drop(grip, "cooldown"))
            yield return wait;
        if (Fighter)
            yield return Until("sprint buff expired", () => Net.ServerTime.Time > until);
        yield return Gate("pulls-done");
    }

    private static IEnumerable<Func<bool>> Pulls()
    {
        var fighter = _actor.GetComponentInChildren<RatPickupInteractable>();
        var ordinary = _shell.GetComponentInChildren<RatPickupInteractable>();
        foreach (var wait in Grab(fighter, "opening"))
            yield return wait;
        foreach (var wait in FirstPull(fighter))
            yield return wait;
        foreach (var wait in Press("opening", 3, 0))
            yield return wait;
        if (GuestCooks)
        {
            foreach (var wait in GuestSwap(fighter, ordinary))
                yield return wait;
        }
        else
        {
            foreach (var wait in Press("opening", 4, 0))
                yield return wait;
            yield return Delay(.72f);
            if (Cook)
            {
                float resisted = Vector3.Dot(Body(_chef) - _counterOrigin, _right) * -_latestSign;
                Log($"counter opposite={resisted:F5} steps={_counterSteps} control={_chef.CanControlCharacter()} drop={fighter.CanBeInteractedBy(_chef)}");
                Require("native opposing walk and interaction still work", resisted > .15f && _counterSteps >= 10 &&
                    Move == Vector2.zero && !_lostControl && fighter.CanBeInteractedBy(_chef));
            }
            foreach (var wait in Press("opening", 5, 0))
                yield return wait;
            foreach (var wait in DropDuringPull(fighter))
                yield return wait;
            foreach (var wait in Grab(ordinary, "ordinary"))
                yield return wait;
        }
        foreach (var wait in Ordinary(ordinary))
            yield return wait;
        foreach (var wait in Escape(fighter))
            yield return wait;
    }
}
