using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckPoisonAlarm()
    {
        static PickUpInteractable Bait(ulong id)
        {
            var item = new PickUpInteractable { NetworkObjectId = id };
            item.Food = new RatEatable { NetworkObjectId = id, FoodAmount = .5f, PickupInteractable = item };
            item.Food.IsPoisonedVar.Value = true;
            return item;
        }
        static void Take(PickUpInteractable item, PlayerController actor) =>
            item.PickupServerRpc(new(actor), actor.OwnerClientId);
        static GameScreen Screen() => GameCanvas.instance.GetScreen<GameScreen>();
        var alarm = MatchOption("PoisonAlarm");
        bool saved = alarm.Value;
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        alarm.Value = false;
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var bait = Bait(4800);
        alarm.Value = true;
        Take(bait, Runner);
        Require(Screen().PoisonAlerts.Count == 0 && bait.HeldBy == Runner,
            "changing the host setting mid-round leaves this pickup vanilla");
        bait.Drop(Runner);

        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        alarm.Value = false;
        int before = Bus.Sent.Count, publicAlerts = Game.alerts.Count;
        bait.Food.IsPoisonedVar.Value = false;
        Take(bait, Runner);
        bait.Drop(Runner);
        bait.Food.IsPoisonedVar.Value = true;
        Take(bait, Chef);
        bait.Drop(Chef);
        var stale = new RatController(Fighter.OwnerClientId);
        Take(bait, stale);
        bait.Drop(stale);
        Runner.caged = true;
        Take(bait, Runner);
        bait.Drop(Runner);
        Runner.caged = false;
        bait.PickupServerRpc(new(Runner), Fighter.OwnerClientId);
        bait.Drop(Runner);
        Require(Bus.Sent.Count == before, "clean food, chefs, stale bodies, caged rats and wrong owners do not spend the alarm");

        var point = bait.transform.position = new Vector3(7, 1, -4);
        Take(bait, Fighter);
        var alarmPacket = Effects(before, EffectKind.PoisonAlarm).Single();
        Require(alarmPacket.Id == Chef.OwnerClientId && alarmPacket.Cast.Actor == Chef.NetworkObjectId &&
            alarmPacket.Cast.Start == Net.ServerTime.Time && bait.HeldBy == Fighter && Fighter.HeldObject == bait &&
            bait.Food.IsPoisonedVar.Value && bait.Food.Meals == 0,
            "the original pickup privately alerts the current chef without eating or changing ownership");
        Take(bait, Fighter);
        bait.Drop(Fighter);
        bait.transform.position = new Vector3(-9);
        bait.Food.IsPoisonedVar.Value = true;
        Take(bait, Runner);
        bait.Drop(Runner);
        Require(Bus.Sent.Count == before + 1 && Game.alerts.Count == publicAlerts && Screen().PoisonAlerts.Count == 0,
            "replaying the pickup, adding more poison and passing the bait do not alert twice or broadcast");
        AsGuest(Scout, messages =>
        {
            messages.Inject(0, alarmPacket.Bytes);
            Require(Screen().PoisonAlerts.Count == 0, "a misdirected bait alarm cannot show on a rat");
        });
        AsGuest(Chef, messages =>
        {
            messages.Inject(Fighter.OwnerClientId, alarmPacket.Bytes);
            var malformed = (byte[])alarmPacket.Bytes.Clone();
            BitConverter.GetBytes(float.NaN).CopyTo(malformed, 24);
            messages.Inject(0, malformed);
            var staleAlert = (byte[])alarmPacket.Bytes.Clone();
            BitConverter.GetBytes(alarmPacket.Cast.Start - 3).CopyTo(staleAlert, 16);
            messages.Inject(0, staleAlert);
            Require(Screen().PoisonAlerts.Count == 0, "peers, non-finite coordinates and late alarms cannot mark the map");
            messages.Inject(0, alarmPacket.Bytes);
            Draw();
            var words = new RatLab.API.TextTable(_advanced.GetType(), "events");
            Require(Screen().PoisonAlerts.Single() == point && UiProbe.Toast?.MessageText.text == words["poison.alarm"],
                "the guest chef gets the original pickup point and caption even with local alerts disabled");
        });

        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        alarm.Value = true;
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        before = Bus.Sent.Count;
        Take(bait, Runner);
        bait.Drop(Runner);
        Take(Bait(4801), Fighter);
        Require(Screen().PoisonAlerts.Count == 2 && Bus.Sent.Count == before && Game.alerts.Count == publicAlerts,
            "a new round clears spent bait and two distinct foods each alert the host chef locally");
        alarm.Value = saved;
    }
}
