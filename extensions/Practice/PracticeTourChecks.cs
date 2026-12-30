using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 用独立允许清单锁定可见课。旧试验重回任意分组、正常入口丢失或被换名都应报警。
    private static readonly string[] HubLessons =
    {
        "duel", "dive", "exile-mix", "exile", "orders",
        "wisp", "sprint", "mirror-swap", "decoy-burst", "flight", "escape", "rescue", "spirit", "thunder",
        "wildcard", "puppetally", "puppetcorpse", "listen", "warden", "cloak-chef", "shepherd", "hunter", "cloak",
        "swap", "rescuerelay", "capture", "escort", "struggle", "closingtime", "sudoku",
        "twinovens", "toilets", "computer", "layout", "phone-relay",
        "dodge", "traps", "prepcounter", "tubes", "branch", "lock-trap",
        "annex-stock", "annex-office", "sorting", "storage-turn", "office-turn",
        "quayside", "twinlocks", "switchback", "screenedhatch", "splitdining", "practice",
        "staggered", "parallel", "opposite", "remix-stock", "doubleloop", "mousepassage", "northsouth"
    };

    private static bool HubCatalogMatches(HashSet<string> shown)
    {
        var expected = HubLessons.Concat(HubLayouts).Append("ring").ToArray();
        bool same = shown.SetEquals(expected);
        if (!same)
            Room.Trace($"Hub missing={string.Join(",", expected.Except(shown))} unexpected={string.Join(",", shown.Except(expected))}");
        return same;
    }

    private static bool HubRoleMatches(string id)
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        bool Style(ChefStyle style) => chef.IsControlled && Jobs.State(chef).Style == style;
        bool Skill(Job job) => rat.IsControlled && Exercises.CurrentJob == job;
        return id switch
        {
            "listen" => Style(ChefStyle.Listen),
            "warden" => Style(ChefStyle.Scarecrow),
            "cloak-chef" => Style(ChefStyle.Cloak),
            "shepherd" => Style(ChefStyle.Shepherd),
            "hunter" => Style(ChefStyle.Hunter),
            "cloak" => rat.IsControlled && Jobs.State(chef).Style == ChefStyle.Cloak,
            "wisp" => Skill(Job.Wisp),
            "phone-relay" => Skill(Job.None) && !Room.ShowSkills && !PhoneRelay.Completed &&
                Room.Current == Course.Layout && !string.IsNullOrEmpty(PhoneRelay.Hint),
            "sprint" => Skill(Job.Trickster) && TrickLesson.Mode == TrickMode.Original,
            "mirror-swap" => Skill(Job.None) && TrickLesson.Mode == TrickMode.MirrorSwap,
            "decoy-burst" => Skill(Job.None) && TrickLesson.Mode == TrickMode.DecoyBurst,
            "flight" or "dive" => Skill(Job.Glider) && Room.Dive == (id == "dive"),
            "escape" => Skill(Job.Fighter),
            "rescue" => Skill(Job.Scout),
            "spirit" => Skill(Job.Medium),
            "thunder" => Skill(Job.Shaman),
            "wildcard" => rat.IsControlled && Jobs.State(rat).RotationAt > rat.NetworkManager.ServerTime.Time,
            "puppetally" or "puppetcorpse" => Skill(Job.Puppeteer),
            "swap" or "rescuerelay" => Skill(Job.Magician),
            "duel" => chef.IsControlled && DuelLab.Running && DuelLab.Gun && DuelLab.Gun.BulletCountVar.Value == 3,
            "lock-trap" => chef.IsControlled && Exercises.PracticeTrap && !LockTrap.Mounted &&
                chef.HeldObject == Exercises.PracticeTrap.Pickup && Exercises.PracticeTrap.Pickup.HeldBy == chef,
            _ => true
        };
    }

    // 目录有多条入口会共用一个 Course。重练须留在同一门具体课，并清掉之前借用的机关。
    private static bool TourReady(PracticeEntry entry)
    {
        var actor = GameManager.instance.GetControlledPlayerController();
        if (!HubPlaying || !entry.IsCurrent || !actor || !actor.IsControlled || !actor.IsSpawned ||
            PracticeTools.Count is < 1 or > 6)
            return false;
        if ((Room.Current == Course.Remix) != (NativeRemix.Root != null) ||
            (Room.Current == Course.Branch) != (RoomsGeometry.Root != null && BranchLab.Plan != null) ||
            Room.Dive != (FlightPitchCourse.Root != null) || (Room.Trial == ChefTrial.Duel) != (DuelLab.Gun != null) ||
            PortalLab.Active || NativeReorder.Active || Room.Changing || !Room.Ready ||
            (Room.Trial == ChefTrial.Exile) != (ExileLab.Game != null) ||
            (Room.Trial == ChefTrial.Orders) != (OrdersLab.Game != null))
            return false;
        return Room.Lesson == TaskLesson.None && !VariantLesson.Active && !Plugin.PuzzleVariants &&
            PhoneRelay.Active == (entry.Id == "phone-relay") &&
            Plugin.Features == TaskFeatures.None && HubRoleMatches(entry.Id);
    }

    private static IEnumerator CheckHubTour()
    {
        var courses = new HashSet<Course>();
        var tested = new HashSet<string>();
        for (int group = 0; group < PracticeCatalog.GroupCount; group++)
        {
            for (int index = 0; index < PracticeCatalog.Count(group); index++)
            {
                var entry = PracticeCatalog.At(group, index);
                // 整厅和戒指课会重新加载餐厅，各自验收换场、重练和离开。
                if (entry.ReorderChoice > 0 || entry.Id == "ring")
                    continue;
                yield return HubSelect(entry.Id);
                bool entered = TourReady(entry);
                int round = Round.Id;
                yield return HubTool(0);
                bool clicked = Round.Id == round + 1 && TourReady(entry);
                yield return HubKey(Key.R);
                bool retried = clicked && Round.Id == round + 2 && TourReady(entry);
                Check($"tour {entry.Id} · mouse entry, mouse retry and R keep the role and clear old props", entered && retried);
                if (entered && retried)
                {
                    tested.Add(entry.Id);
                    courses.Add(Room.Current);
                }
                else
                    Room.Trace($"Tour {entry.Id}: entered={entered}, clicked={clicked}, retried={retried}, current={PracticeCatalog.Current?.Id}, round={round}->{Round.Id}");
                if (!HubPlaying)
                    yield break;
            }
        }
        var supported = System.Enum.GetValues(typeof(Course)).Cast<Course>()
            .Where(course => course is not (Course.Doors or Course.Ring));
        Check($"tour covered {tested.Count} menu entries and {courses.Count} base lessons",
            tested.SetEquals(HubLessons) && courses.SetEquals(supported));
        yield return HubSelect("traps");
        yield return new WaitForSecondsRealtime(.35f);
        var trap = Exercises.PracticeTrap;
        var chef = Exercises.Chef;
        var place = trap ? trap.Placeable : null;
        var pickup = trap ? trap.Pickup : null;
        bool offered = place && chef.PossibleInteractables.Contains(place);
        // 不等下一帧修正列表。原版 GameScreen.Update 在这里就能读取交互候选。
        Room.Select(Course.PrepCounter);
        Check("switch to counter removes the old trap before the next aim scan", offered &&
            !chef.PossibleInteractables.Contains(place) && !chef.PossibleInteractables.Contains(pickup) &&
            !chef.LastInteractedInteractables.Contains(place) && !chef.LastInteractedInteractables.Contains(pickup));
        yield return null;
        // 反向再切一轮，确认每门新课能暂停并返回原局。
        for (int index = PracticeCatalog.Count(0) - 1; index >= 0; index--)
        {
            var entry = PracticeCatalog.At(0, index);
            yield return HubSelect(entry.Id);
            int round = Round.Id;
            yield return HubOpen();
            yield return HubClick("Resume");
            Check($"resume {entry.Id} without restarting", Round.Id == round && TourReady(entry));
        }
        yield return CheckHubV28();
        yield return HubSelect("sprint");
    }
}
