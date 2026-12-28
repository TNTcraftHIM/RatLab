using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckSentryOptions()
    {
        const string title = "报警前等待（秒）";
        const string english = "Time to alert (s)";
        var watch = (ConfigEntry<int>)_advanced.Config.Items[("Match", "WatchTenths")];
        OpenFeature("守望者");
        Require(UiProbe.Steps[title] == 6 && UiProbe.Scales[title] == 10 &&
            Draw(title + "+") && watch.Value == 7, "the Warden page raises the default 0.6 s by one tenth");
        SokLoc.instance.CurrentLanguage = "English";
        Draw();
        Require(UiProbe.Notes.Contains("Warden") && UiProbe.Buttons.Contains("Back to Chef Styles") &&
            UiProbe.Steps[english] == 7 && UiProbe.Scales[english] == 10 &&
            Draw(english + "-") && watch.Value == 6, "the English alert control keeps the same units and setting");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        watch.Value = 2;
        Require(!Draw(title + "-") && UiProbe.Steps[title] == 2, "the shortest warning is 0.2 s");
        watch.Value = 20;
        Require(!Draw(title + "+") && UiProbe.Steps[title] == 20, "the longest warning is 2.0 s");
        Require(Draw("恢复本页默认") && UiProbe.Steps[title] == 6 && watch.Value == 6,
            "resetting Warden restores the 0.6 s alert without leaving the page");
        BackToPage("厨师流派");
    }

    private static void SentryTarget(RatController rat, float x, float y = 1.5f, float z = 0, int count = 2)
    {
        rat.VisibilityCheckPoints.Clear();
        rat.CharacterController.transform.position = new Vector3(x, y, z);
        for (int i = 0; i < count; i++)
            rat.VisibilityCheckPoints.Add(new Transform { position = new Vector3(x, y + .04f * i, z) });
    }

    private static void CheckSentry()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(7, 7);
        var watch = (ConfigEntry<int>)_advanced.Config.Items[("Match", "WatchTenths")];
        Require(watch.Value == 6, "the host defaults to six tenths of continuous sight");
        StartRound(Time.time + 1, new Job[7], ChefStyle.Scarecrow);
        var rats = Game.RatControllers;
        Chef.CharacterController.transform.position = new Vector3(10);
        Chef.CharacterController.transform.forward = new Vector3(1);
        Chef.HeadTransform.position = new Vector3(10, 1);
        Chef.DefaultBodyPosition.position = new Vector3(10, 1);
        Chef.BodyTargetTransform.position = new Vector3(10, .5f);
        SentryTarget(Runner, 14, count: 1);
        SentryTarget(Fighter, 14);
        SentryTarget(Scout, 9);
        SentryTarget(Other, 20.25f);
        SentryTarget(rats[4], 11, z: 5);
        SentryTarget(rats[5], 11, y: 4);
        SentryTarget(rats[6], 14);
        rats[6].caged = true;
        int before = Bus.Sent.Count;
        float placement = Time.time;
        Request(Chef.OwnerClientId, 0);
        var stand = KitchenCast(before, EffectKind.Scarecrow, Chef);
        Require(Decode<Cast>(stand).Yaw == 90, "the scarecrow retains its placement direction");
        Chef.CharacterController.transform.forward = new Vector3(-1);
        Chef.HeadTransform.position = new Vector3(30, 2);
        Chef.CharacterController.transform.position = new Vector3(30);
        Tick(placement + .125f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + .6d &&
            NoMark(Last(Fighter)) && Last(Chef).Cue == Cue.None && rats.Where(r => r != Fighter).All(r => Last(r).Cue == Cue.None),
            "only the free rat with two visible points in the original cone receives the default 0.6-second warning");
        var warning = Snapshot(Fighter);
        int signals = UiProbe.SentrySignals;
        float exposed = Time.time;
        for (int i = 1; i <= 4; i++)
            Tick(exposed + i * .125f);
        // 在默认截止前最后一拍遮住视线，只挡 62.5 毫秒，两端均落在实际采样点。
        Physics.CameraWallX = 12;
        Tick(exposed + .5625f);
        Require(Last(Fighter).Cue == Cue.None && UiProbe.SentrySignals == signals,
            "even the final sample before the deadline can clear exposure");
        Physics.CameraWallX = float.PositiveInfinity;
        Tick(exposed + .625f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + .6d &&
            UiProbe.SentrySignals == signals, "a single blocked sample cancels the old deadline and restarts the full warning");
        Tick(placement + 1.875f);
        Require(Last(Fighter).CueUntil == Time.time + .6d && UiProbe.SentrySignals == signals,
            "a long sampling gap cannot count as continuously watching a rat");
        Fighter.NetworkObjectId += 4000;
        Tick(placement + 2);
        Require(Last(Fighter).CueUntil == Time.time + .6d, "a replacement body cannot inherit the previous exposure");
        SentryTarget(Fighter, 9);
        SentryTarget(Runner, 13);
        Tick(placement + 2.125f);
        float first = Time.time;
        Require(Last(Fighter).Cue == Cue.None && Last(Runner).CueUntil == first + .6d,
            "switching the only visible rat updates both personal frames immediately");
        for (int step = 1; step <= 4; step++)
        {
            if (step == 2)
                SentryTarget(Scout, 15);
            Tick(first + step * .125f);
        }
        Require(Last(Runner).CueUntil == first + .6d && Last(Scout).CueUntil == first + .25d + .6d &&
            Effects(before, EffectKind.Alert).Length == 0 && UiProbe.SentrySignals == signals,
            "concurrent exposure is tracked independently without an early alarm");
        Tick(first + .6015625f);
        var alarms = Effects(before, EffectKind.Alert);
        Require(alarms.Length == 7 && alarms.Select(m => m.Id).Distinct().Count() == 7 &&
            alarms.All(m => m.Cast.Actor == Chef.NetworkObjectId && m.Cast.Start == placement &&
                m.Cast.X == 0 && m.Cast.Y == 0 && m.Cast.Z == 0) &&
            UiProbe.SentrySignals == signals + 1 && rats.All(r => Last(r).Cue == Cue.None) &&
            Last(Chef).Wait == placement + 30 - Time.time,
            "one alarm names only the placed decoy, clears all warnings and leaves the original cooldown intact");
        for (int i = 0; i < 12; i++)
            Tick(Time.time + .125f);
        Require(Effects(before, EffectKind.Alert).Length == 7 && UiProbe.SentrySignals == signals + 1 && Last(Runner).Cue == Cue.None,
            "a triggered scarecrow does not repeat its warning or alarm");
        Fighter.NetworkObjectId -= 4000;
        Time.time = placement + .125f;
        AsGuest(Fighter, messages =>
        {
            Require(Decode<Frame>(UiProbe.LocalFrame).Cue == Cue.Watched && NoMark(Decode<Frame>(UiProbe.LocalFrame)),
                "the guest accepts the personal exposure cue without a position");
            messages.Inject(0, stand);
            messages.Inject(Scout.OwnerClientId, alarms[0].Bytes);
            Require(UiProbe.SentrySignals == signals + 1, "a peer cannot announce a scarecrow alarm");
            messages.Inject(0, alarms.Single(m => m.Id == Fighter.OwnerClientId).Bytes);
            Require(UiProbe.SentrySignals == signals + 2, "the guest receives the server event used to switch on the red eyes");
        }, warning);
        CheckSentryIntervals(watch);
        CheckSentryRelease(watch);
    }

    private static void CheckSentryIntervals(ConfigEntry<int> watch)
    {
        foreach (int tenths in new[] { 2, 7, 20 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(4, 4);
            watch.Value = tenths;
            StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
            watch.Value = 6;
            Chef.CharacterController.transform.forward = new Vector3(1);
            SentryTarget(Fighter, 4, 0);
            int before = Bus.Sent.Count;
            int signals = UiProbe.SentrySignals;
            Request(4, 0);
            Tick(Time.time + .125f);
            float first = Time.time;
            for (int i = 1; i < tenths; i++)
                Tick(first + i * .1f);
            Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == first + tenths / 10d &&
                UiProbe.SentrySignals == signals && Effects(before, EffectKind.Alert).Length == 0,
                $"the host keeps the opening {tenths}-tenths warning even if the next round's setting changes");
            // 模拟时钟使用 float，首个越过截止点的采样留出不足 4 毫秒的余量。
            Tick(first + tenths * .1f + 1f / 256);
            Require(Last(Fighter).Cue == Cue.None && UiProbe.SentrySignals == signals + 1 &&
                Effects(before, EffectKind.Alert).Length == 4, "the first sample after the configured deadline alarms");
            for (int i = 0; i < 17; i++)
                Tick(Time.time + .125f);
            Require(Last(Fighter).Cue == Cue.None && UiProbe.SentrySignals == signals + 1 &&
                Effects(before, EffectKind.Alert).Length == 4, "continued visibility cannot repeat a custom alarm");
        }
    }

    private static void CheckSentryRelease(ConfigEntry<int> watch)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(4, 4);
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Chef.CharacterController.transform.forward = new Vector3(1);
        SentryTarget(Fighter, 4, 0);
        Request(4, 0);
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "a fresh decoy starts watching without another action");
        Fighter.Teleport = new Component();
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None, "entering a tube breaks exposure");
        Fighter.Teleport = null;
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue == Cue.None, "a stunned body cannot restart exposure");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "recovery begins a new exposure");
        Fighter.EnteredObject = new Component();
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None, "a hidden rat is removed from the watch list");
        Fighter.EnteredObject = null;
        Fighter.HideInObjectHelper.IsInObject = true;
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue == Cue.None, "the native hide helper also conceals an otherwise visible rat");
        Fighter.HideInObjectHelper.IsInObject = false;
        Tick(Time.time + .125f);
        Require(Last(Fighter).CueUntil == Time.time + .6d, "leaving cover starts at zero exposure");
        int before = Bus.Sent.Count;
        var food = Chef.HoldCheese(4410);
        Tick(Time.time + .125f);
        food.Drop(Chef);
        Require(Last(Fighter).Cue == Cue.None, "taking an item retires the active warning");
        for (int i = 0; i < 12; i++)
            Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None && Effects(before, EffectKind.Alert).Length == 0,
            "putting the item down does not revive a retired sentry");

        EnterLobby(Time.time + 1);
        Skill(nameof(Tuning.Scarecrow)).Value = 1;
        watch.Value = 20;
        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Skill(nameof(Tuning.Scarecrow)).Value = 10;
        watch.Value = 6;
        before = Bus.Sent.Count;
        Request(4, 0);
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched && Last(Fighter).CueUntil == Time.time + 2d,
            "a one-second dummy can expire during a two-second warning");
        for (int i = 0; i < 9; i++)
            Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.None && Effects(before, EffectKind.Alert).Length == 0,
            "expiration clears the pending warning before it can trigger");

        StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
        Request(4, 0);
        Tick(Time.time + .125f);
        Require(Last(Fighter).Cue == Cue.Watched, "a new round restores the original lifetime and begins a fresh watch");
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Last(Fighter).Cue == Cue.None && Last(Chef).GripLock > 0,
            "recall cancels the personal warning at the beginning of the windup");
        for (int i = 0; i < 11; i++)
            Tick(Time.time + .125f);
        Require(Last(Chef).GripLock == 0 && Effects(before, EffectKind.Alert).Length == 0 &&
            Effects(before, EffectKind.RecallLand).Length == 4,
            "returning stops all monitoring and removes the windup lock");
    }
}
