using System.Collections.Generic;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckShort(string id, bool retry)
    {
        bool remix = id == "staggered";
        var rat = Exercises.Mice[0];
        var bell = RoomStations.Bell;
        var second = remix ? GameGoal.TriggerAlarm : GameGoal.OverflowSinkKitchen;
        Require(rat.IsControlled && bell && bell.IsSpawned && bell.RingTimesVar.Value == 0 &&
            GameManager.instance.GetCurrentGoals().SequenceEqual(new[] { GameGoal.RingBell, second }),
            $"{id} starts with the native bell and {second} on {(retry ? "retry" : "entry")}");
        if (remix)
        {
            var alarm = ChallengeTour.Alarm;
            Require(NativeRemix.Root && NativeRemix.Layout == 0 && alarm && alarm.IsSpawned &&
                !alarm.IsCompleted && alarm.CompletionsVar.Value == 0 && !ChallengeTour.AlarmNext &&
                RemixStage.Contains(alarm.transform.position), "the alarm is inside the remixed kitchen");
            RemixLab.Bell();
        }
        else
        {
            var sink = RoomStations.Sink;
            Require(!NativeRemix.Root && !ChallengeTour.Alarm && !RemixStage.Anchors &&
                BranchLab.Plan?.LayoutName == "Quayside" && sink && sink.IsSpawned &&
                !sink.IsOpenVar.Value && !sink.IsCompleted && sink.FillAmountVar.Value == 0,
                "Quayside has a fresh sink and no remix stations");
            BranchLab.Focus();
        }
        yield return new WaitForSeconds(.6f);
        Require(bell.CanBeInteractedBy(rat) && Vector3.Distance(rat.CharacterController.transform.position,
            bell.transform.position) < .6f, $"{id} can reach the service bell");
        bell.StartInteract(rat);
        yield return null;
        Require(bell.RingTimesVar.Value == 1 && bell.CompletedBy == rat, $"{id} registers one real bell press");
        if (remix)
            RemixLab.Bell();
        else
            BranchLab.Focus();
        yield return new WaitForSeconds(.4f);
        Require(remix ? ChallengeTour.Alarm.CanBeInteractedBy(rat) &&
            Vector3.Distance(ChallengeTour.Alarm.transform.position, rat.CharacterController.transform.position) < .46f :
            RoomStations.Tap.CanBeInteractedBy(rat), $"{id} reaches the second station");
    }
}
