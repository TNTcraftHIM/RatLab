using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckFastPoison()
    {
        static bool HasPoisonPrompt(Interactable item) => item.GetInteractElement() is
        { ControlName: "Interact_LMB", ControlDescriptionOverrideTerm: "interact_poison_food" };

        static Poisonable Meal(ulong id)
        {
            var item = new PickUpInteractable { NetworkObjectId = id };
            item.transform.position = new Vector3(2, .3f, 4);
            item.Food = new RatEatable
            {
                FoodAmount = .5f,
                NetworkObjectId = id,
                PickupInteractable = item,
                transform = item.transform
            };
            return new Poisonable { NetworkObjectId = id, Food = item.Food, transform = item.transform };
        }

        static void StartRoles(string version)
        {
            SeatPlayers(3, 3);
            ReportTaskVersions(version);
            if (version == RatLab.API.Panel.Version)
                StartSession(Time.time + 1, Phase.Match);
            else
                StartRejectedRound(Time.time + 1);
        }

        var roles = MatchOption("Enabled");
        var tasks = MatchOption("Tasks");
        var alarm = MatchOption("PoisonAlarm");
        var fast = MatchOption("FastPoison");
        var cage = MatchOption("CageCheck");
        var saved = (roles.Value, tasks.Value, alarm.Value, fast.Value, cage.Value);
        try
        {
            Require(fast.DefaultValue, "quick poisoning defaults on");
            fast.Value = true;
            SeatPlayers(3, 3);
            roles.Value = false;
            tasks.Value = true;
            fast.Value = true;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, Phase.Tasks);
            var stock = Meal(4810);
            var bottle = new RatPoison { NetworkObjectId = 4811 };
            bottle.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            Require((Last(Chef).Features & TaskFeatures.FastPoison) == 0 &&
                stock.InteractionTime == 3 && stock.CanBeInteractedBy(Chef) && bottle.UsesLeftVar.Value == 1 &&
                HasPoisonPrompt(Chef.HeldObject),
                "a tasks-only lobby ignores a saved quick poisoning preference");
            stock.StartInteract(Chef);
            stock.Advance(.8f);
            Require(!stock.Food.IsPoisonedVar.Value && stock.IsTimingVar.Value && bottle.UsesLeftVar.Value == 1,
                "the role shortcut is unavailable while only tasks are active");
            stock.Advance(2.2f);
            Require(stock.Food.IsPoisonedVar.Value && stock.Decals == 1 && bottle.UsesLeftVar.Value == 0 &&
                !stock.CanBeInteractedBy(Chef) && HasPoisonPrompt(Chef.HeldObject),
                "tasks-only mode keeps the native fallback prompt even after the only dose has been used");

            roles.Value = alarm.Value = cage.Value = true;
            tasks.Value = fast.Value = false;
            StartRoles(RatLab.API.Panel.Version);
            fast.Value = true;
            stock = Meal(4816);
            stock.Food.IsPoisonedVar.Value = true;
            bottle = new RatPoison { NetworkObjectId = 4817 };
            bottle.UsesLeftVar.Value = 2;
            bottle.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            Require(Last(Runner).Features == (RoleSwitches & ~TaskFeatures.FastPoison), "poison frame keeps the live cage timing snapshot");
            Require(Mathf.Abs(stock.InteractionTime - 3f) < .001f, "mid-round edits preserve the current native dose duration");
            Require(stock.CanBeInteractedBy(Chef), "the bait alert and a mid-round edit leave native poisoning available on used bait");
            stock.StartInteract(Chef);
            stock.Advance(3f);
            stock.PoisonFoodServerRpc(new(bottle));
            Require(stock.Decals == 2 && bottle.UsesLeftVar.Value == 0 && HasPoisonPrompt(Chef.HeldObject),
                "with the shortcut on, the native dose and repeat delivery both run and the empty prompt remains");

            alarm.Value = cage.Value = false;
            foreach (string version in new[] { null, "", "0.0.54", "0.0.55" })
            {
                StartRoles(version);
                Require(stock.InteractionTime == 3 && HasPoisonPrompt(bottle) && fast.Value,
                    "missing, API-only and older peers each keep native poisoning without changing the preset");
            }

            StartRoles(RatLab.API.Panel.Version);
            fast.Value = false;
            Require(Last(Runner).Features == (RoleSwitches & ~TaskFeatures.CageCheck) && Last(Chef).Features == Last(Runner).Features,
                "the next matched round sends quick poisoning without cage timing to both sides and retains it after an edit");
            var target = Meal(4812);
            var food = target.Food;
            bottle = new RatPoison { NetworkObjectId = 4813 };
            Require(!target.CanBeInteractedBy(Chef) && !target.CanBeInteractedBy(Runner) &&
                target.InteractionKey == InteractionKey.LeftMouseButton && target.InteractionType == InteractionType.Status_RequireInteraction,
                "the shorter hold retains the native key and requires a chef with poison");
            bottle.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            Require(target.CanBeInteractedBy(Chef) && target.InteractionTime == .8f &&
                HasPoisonPrompt(Chef.HeldObject) && !new Poisonable().CanBeInteractedBy(Chef),
                "role play shortens only an actual eligible meal without needing the pickup alarm");
            bottle.UsesLeftVar.Value = 0;
            Require(!target.CanBeInteractedBy(Chef) && Chef.HeldObject.GetInteractElement() == null,
                "an empty bottle offers neither the candidate nor the fallback left-click prompt");
            bottle.UsesLeftVar.Value = 2;
            Require(HasPoisonPrompt(Chef.HeldObject), "refilling the same bottle restores its original action immediately");
            target.PoisonFoodServerRpc(new(bottle));
            target.StartInteract(Chef);
            target.Advance(.75f);
            target.PoisonFoodServerRpc(new(bottle));
            Require(target.IsTimingVar.Value && Almost(target.FillAmountVar.Value, .9375f) && !food.IsPoisonedVar.Value &&
                target.Decals == 0 && bottle.UsesLeftVar.Value == 2, "a missing or incomplete timer cannot spend a dose");
            target.StopInteract(Chef);
            target.StartInteract(Chef);
            Require(target.FillAmountVar.Value == 0, "releasing and restarting discards partial progress");
            target.Delivery = target.PoisonFoodServerRpc;
            target.Advance(.8f);
            Require(target.Delivery == null && !target.IsTimingVar.Value && food.IsPoisonedVar.Value &&
                target.LastDecal == target.transform.position && target.Decals == 1 && bottle.UsesLeftVar.Value == 1 &&
                food.Meals == 0 && !target.CanBeInteractedBy(Chef), "a nested host delivery at 0.8 seconds writes one decal and one dose");
            target.PoisonFoodServerRpc(new(bottle));
            target.StartInteract(Chef);
            target.Advance(.8f);
            Require(target.Decals == 1 && bottle.UsesLeftVar.Value == 1 && food.IsPoisonedVar.Value,
                "a delayed request and a second full hold cannot dose the same meal twice");

            var fresh = Meal(4814);
            food = fresh.Food;
            var pickup = food.PickupInteractable;
            fresh.StartInteract(Chef);
            pickup.PickupServerRpc(new(Runner), Runner.OwnerClientId);
            Require(!fresh.CanBeInteractedBy(Chef), "food held by the host rat is unavailable even with server ownership");
            fresh.Advance(.8f);
            pickup.Drop(Runner);
            fresh.StartInteract(Chef);
            food.IsTimingVar.Value = true;
            Require(!fresh.CanBeInteractedBy(Chef), "a pending eating timer removes the candidate");
            fresh.Advance(.8f);
            food.IsTimingVar.Value = false;
            fresh.StartInteract(Chef);
            pickup.OwnerClientId = Fighter.OwnerClientId;
            fresh.Advance(.8f);
            pickup.OwnerClientId = 0;
            Chef.IsBotVar.Value = true;
            fresh.StartInteract(Chef);
            fresh.Advance(.8f);
            Chef.IsBotVar.Value = false;
            fresh.StartInteract(Chef);
            bottle.OwnerClientId = Fighter.OwnerClientId;
            fresh.Advance(.8f);
            bottle.OwnerClientId = Chef.OwnerClientId;
            fresh.StartInteract(Chef);
            bottle.HeldByVar.Value = new(Fighter);
            fresh.Advance(.8f);
            Require(fresh.Decals == 0 && !food.IsPoisonedVar.Value && bottle.UsesLeftVar.Value == 1,
                "pickup, eating, a bot, wrong ownership or a stale bottle link blocks the final server commit");
            bottle.HeldByVar.Value = new(Chef);
            fresh.StartInteract(Chef);
            fresh.Advance(.8f);
            Require(fresh.Decals == 1 && food.IsPoisonedVar.Value && bottle.UsesLeftVar.Value == 0 &&
                Chef.HeldObject == bottle && Chef.HeldObject.GetInteractElement() == null,
                "the final real dose hides the prompt without forcing a drop");
            fresh = Meal(4815);
            food = fresh.Food;
            bottle.UsesLeftVar.Value = 1;
            bottle.HeldByVar.Value = default;
            bottle.OwnerClientId = 0;
            var snapshot = Snapshot(Chef);
            AsGuest(Chef, messages =>
            {
                var changed = (byte[])snapshot.Clone();
                changed[At<Frame>(nameof(Frame.Features))] = 0;
                messages.Inject(0, changed);
                Draw();
                Require(Decode<Frame>(UiProbe.LocalFrame).Features == (RoleSwitches & ~TaskFeatures.CageCheck) && !fast.Value &&
                    Chef.HeldObject == bottle && !bottle.HeldBy && fresh.CanBeInteractedBy(Chef) &&
                    fresh.InteractionTime == .8f, "a guest can start when its own item reference arrives before bottle ownership");
                fresh.StartInteract(Chef);
                fresh.Advance(.8f);
                Require(fresh.IsTimingVar.Value && !food.IsPoisonedVar.Value && fresh.Decals == 0 &&
                    bottle.UsesLeftVar.Value == 1 && messages.Sent.Count == 0,
                    "guest presentation cannot apply poison, deduct charges or send a custom gameplay command");
                Require(HasPoisonPrompt(Chef.HeldObject), "the guest sees the stock prompt while the bottle has a dose");
                bottle.UsesLeftVar.Value = 0;
                Require(Chef.HeldObject.GetInteractElement() == null && !fresh.CanBeInteractedBy(Chef),
                    "the guest hides the empty bottle prompt as soon as the charge update arrives");
            }, snapshot, _ => Require(fresh.InteractionTime == 3 && HasPoisonPrompt(bottle),
                "a new connection awaits the host's first frame before shortening the interaction"));

            StartRoles(RatLab.API.Panel.Version);
            Require(Last(Runner).Features == (RoleSwitches & ~(TaskFeatures.CageCheck | TaskFeatures.FastPoison)) &&
                Last(Chef).Features == Last(Runner).Features && fresh.InteractionTime == 3 && HasPoisonPrompt(bottle),
                "the next same-version round restores native timing and the empty bottle prompt");
        }
        finally
        {
            (roles.Value, tasks.Value, alarm.Value, fast.Value, cage.Value) = saved;
        }
    }

    private static void CheckPoisonAlarm()
    {
        CheckFastPoison();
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
            BitConverter.GetBytes(float.NaN).CopyTo(malformed, At<Cast>(nameof(Cast.X)));
            messages.Inject(0, malformed);
            var staleAlert = (byte[])alarmPacket.Bytes.Clone();
            BitConverter.GetBytes(alarmPacket.Cast.Start - 3).CopyTo(staleAlert, At<Cast>(nameof(Cast.Start)));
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
