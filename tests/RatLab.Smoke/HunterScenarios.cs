using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckHunter()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(8, 0);
        var options = _advanced.Config.Items.Where(pair => pair.Key.Section == "Chef" &&
            System.Enum.TryParse<ChefStyle>(pair.Key.Key, out _)).ToDictionary(
                pair => pair.Key.Key, pair => (ConfigEntry<bool>)pair.Value);
        var previous = options.ToDictionary(pair => pair.Key, pair => pair.Value.Value);
        foreach (var pair in options)
            pair.Value.Value = pair.Key == nameof(ChefStyle.Hunter);
        StartRound(Time.time + 1);
        foreach (var pair in previous)
            options[pair.Key].Value = pair.Value;
        Require(Last(Chef).Style == ChefStyle.Hunter && Last(Chef).Cooldown == 26 &&
            Last(Chef).HuntUntil == 0 && Last(Runner).HuntTier == 0, "the host can select only the hunter at the middle tier");
        var carried = Chef.HoldCheese(4201);
        InputController.instance.sprint = true;
        Tick(Time.time + .125f);
        Require(Last(Chef).Wait == 0 && Last(Runner).HuntUntil == 0, "the local hunter cannot begin while holding an item");
        carried.Drop(Chef);

        var rats = Game.RatControllers;
        foreach (var rat in rats.Take(4))
            rat.caged = true;
        var free = rats[5];
        float oldDelta = Time.deltaTime;
        float oldHunger = Game.HungerTimeVar.Value;
        Time.deltaTime = .25f;
        Game.HungerTimeVar.Value = 10;
        float start = Time.time + .25f;
        InputController.instance.sprint = true;
        Tick(start);
        Draw();
        var active = Snapshot(free);
        Require(Last(Chef).Wait == 26 && Last(Chef).HuntUntil == start + 8 && UiProbe.TrailSeconds == 5.5f &&
            rats.All(rat => Last(rat).HuntTier == 3 && Last(rat).HuntUntil == start + 8),
            "hunt opens for eight seconds, shows the same deadline to all and caps pressure at three");
        // No native Update ran here. Only the extra fraction of the normal .25 / 10 hunger expense is present.
        Require(Almost(free.HungerAmountVar.Value, .9925f) && Runner.HungerAmountVar.Value == 1,
            "pressure adds thirty percent of the normal drain outside the cage only");
        Chef.PhysicsTick();
        Require(Chef.WalkDuringStep == 1 && Chef.CrouchDuringStep == .5f, "active hunt alone never grants speed");
        UiProbe.Following = true;
        Draw();
        Chef.PhysicsTick();
        Require(Almost(Chef.WalkDuringStep, 1.4f) && Almost(Chef.CrouchDuringStep, .7f) &&
            Chef.Acceleration == 1 && Chef.CrouchAcceleration == .5f, "following fresh prints grants forty percent only inside the step");
        free.Grab(Chef);
        Chef.PhysicsTick();
        Require(Chef.HeldRat == free && Almost(Chef.WalkDuringStep, 1.25f),
            "any free rat can be grabbed and the ordinary carry bonus takes over without stacking");
        free.pickup.DropRatServerRpc(new(free), new(Chef));
        Runner.caged = Fighter.caged = false;
        Scout.RatStateVar.Value = RatController.RatState.Dead;
        Tick(start + .25f);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntTier == 1 && UiProbe.TrailSeconds == 4.5f && Almost(Chef.WalkDuringStep, 1.3f),
            "rescue and death immediately reduce both the trail window and the speed tier");
        Other.caged = false;
        float hunger = free.HungerAmountVar.Value;
        Tick(start + .5f);
        Require(Last(free).HuntTier == 0 && free.HungerAmountVar.Value == hunger && Last(Chef).HuntUntil == start + 8,
            "no remaining live prisoners means no pressure while the hunt itself continues");
        Tick(start + 8);
        Draw();
        Chef.PhysicsTick();
        Require(Last(free).HuntUntil == 0 && Last(Chef).Wait == 18 && UiProbe.TrailSeconds == 0 && Chef.WalkDuringStep == 1,
            "the exact deadline clears trails and acceleration without refunding cooldown");
        Time.deltaTime = oldDelta;
        Game.HungerTimeVar.Value = oldHunger;
        UiProbe.Following = false;

        Time.time = start;
        AsGuest(free, messages =>
        {
            float Step(bool sprint = true)
            {
                free.SprintAmountVar.Value = .5f;
                free.IsSprinting = sprint;
                free.PhysicsTick();
                return free.SprintAmountVar.Value;
            }
            Require(Almost(Step(), .4948f) && Almost(Step(false), .504f), "a guest pays the surcharge only when spending sprint");
            free.caged = true;
            Require(Almost(Step(), .496f), "a caged owner stops paying extra before the next server frame");
            free.caged = false;
            Tick(start + 2);
            Require(Almost(Step(), .496f), "lost snapshots cannot leave a stale pressure effect active");
            messages.Inject(0, active);
            Require(Almost(Step(), .4948f), "a fresh host frame restores pressure during the original window");
            Tick(start + 8);
            messages.Inject(0, active);
            Require(Almost(Step(), .496f), "a late frame cannot extend pressure past its server deadline");
        }, active);
        CheckRemoteHunt();
        CheckHuntExceptions();
    }

    private static void CheckHuntExceptions()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, new[] { Job.Fighter, Job.None, Job.None, Job.None }, ChefStyle.Hunter);
        Scout.caged = Other.caged = true;
        Runner.TauntServerRpc();
        Request(4, 0);
        float delta = Time.deltaTime;
        float hungerTime = Game.HungerTimeVar.Value;
        Time.deltaTime = .25f;
        Game.HungerTimeVar.Value = 10;
        Runner.SprintAmountVar.Value = .5f;
        Runner.IsSprinting = true;
        Runner.PhysicsTick();
        Tick(Time.time + .25f);
        Require(Last(Runner).HuntTier == 2 && Last(Runner).BoostUntil > Time.time &&
            Runner.SprintAmountVar.Value == .5f && Almost(Runner.HungerAmountVar.Value, .995f),
            "a boosted fighter under two-tier pressure pays only the extra hunger drain");
        Runner.Grab(Chef);
        Tick(Time.time + .25f);
        Require(Runner.IsHeldByChef && Almost(Runner.HungerAmountVar.Value, .99f) &&
            Scout.HungerAmountVar.Value == 1 && Other.HungerAmountVar.Value == 1,
            "a held rat still pays the extra hunger drain while both caged rats remain exempt");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .25f);
        Require(Almost(Runner.HungerAmountVar.Value, .99f), "a dead body receives no additional hunger drain");
        Time.deltaTime = delta;
        Game.HungerTimeVar.Value = hungerTime;
    }

    private static void CheckRemoteHunt()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        Skill(nameof(Tuning.HuntSeconds)).Value = 2;
        Skill(nameof(Tuning.HuntPressure)).Value = 20;
        Skill(nameof(Tuning.HuntSpeed)).Value = 60;
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Hunter);
        Skill(nameof(Tuning.HuntSeconds)).Value = 8;
        Skill(nameof(Tuning.HuntPressure)).Value = 10;
        Skill(nameof(Tuning.HuntSpeed)).Value = 25;
        Fighter.caged = true;
        var food = Chef.HoldCheese(4202);
        int before = Bus.Sent.Count;
        Request(4, 0);
        food.Drop(Chef);
        Require(Bus.Sent.Count == before, "the host rejects a full-handed remote hunter command");
        float start = Time.time;
        Request(4, 0);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 30 && Last(Runner).HuntUntil == start + 2 &&
            Last(Runner).HuntTier == 1, "one remote command locks the opening duration and starts one cooldown");
        Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .5f;
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .4952f), "the host rat uses the twenty-percent opening pressure setting");
        AsGuest(Chef, messages =>
        {
            UiProbe.Following = true;
            Draw();
            Chef.PhysicsTick();
            Require(Almost(Chef.WalkDuringStep, 1.65f), "the remote hunter receives the configured speed plus one prisoner");
            Tick(start + 2);
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == 1, "without a closing packet the server deadline still ends guest acceleration");
            UiProbe.Following = false;
        });
        EnterLobby(Time.time + 1);
        SeatPlayers(12, 12);
        StartRound(Time.time + 1, new Job[12], ChefStyle.Hunter);
        Request(12, 0);
        Require(Last(Chef).Wait == 22 && Last(Runner).HuntUntil == Time.time + 8, "the large room uses its own cooldown and restored defaults");
        StartRound(Time.time + 1, new Job[12], ChefStyle.Hunter);
        Require(Last(Chef).Wait == 0 && Last(Chef).HuntUntil == 0 && Last(Runner).HuntTier == 0 && UiProbe.TrailSeconds == 0,
            "restarting a live hunt clears its timer and view");
    }
}
