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
        "wildcard", "puppetally", "puppetcorpse", "puppetprop", "tarot",
        "listen", "warden", "cloak-chef", "shepherd", "hunter", "gambler", "cloak",
        "swap", "rescuerelay", "capture", "escort", "struggle", "closingtime", "sudoku",
        "drunk-run", "twinovens", "toilets", "computer", "layout", "phone-relay",
        "dodge", "traps", "prepcounter", "tubes", "branch", "lock-trap",
        "annex-stock", "annex-office", "sorting", "storage-turn", "office-turn",
        "quayside", "twinlocks", "switchback", "screenedhatch", "splitdining", "practice",
        "staggered", "parallel", "opposite", "remix-stock", "doubleloop", "mousepassage", "northsouth"
    };

    private static bool HubRecordLesson(HashSet<string> shown, PracticeEntry entry)
    {
        // 普通课与戒指课不带整厅编号。另核对每项的编号，防止两张图互换后总数仍相同。
        int choice = HubLayouts.FirstOrDefault(item => item.Id == entry.Id).Choice;
        bool unique = shown.Add(entry.Id);
        // 图名是「环廊餐厅」。NativeEastLoop.Name 是图里那条后廊的名字，只写在门牌和 Tab 地图上。
        string map = AnnexNames.Words["rooms.east-layout"];
        if (choice == ReorderLab.East && entry.MenuTitle != map)
        {
            Room.Trace($"Hub {entry.Id} title={entry.MenuTitle} map={map}");
            return false;
        }
        if (!unique || entry.ReorderChoice != choice)
            Room.Trace($"Hub {entry.Id} unique={unique} expected choice={choice} actual={entry.ReorderChoice}");
        return unique && entry.ReorderChoice == choice;
    }

    private static bool HubCatalogMatches(HashSet<string> shown)
    {
        var expected = HubLessons.Concat(HubLayouts.Select(item => item.Id)).Append("ring").Append("vault-snack").ToArray();
        bool same = shown.Count == expected.Length && shown.SetEquals(expected);
        if (!same)
            Room.Trace($"Hub shown={shown.Count}/{expected.Length} missing={string.Join(",", expected.Except(shown))} unexpected={string.Join(",", shown.Except(expected))}");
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
            "gambler" => Room.GamblerLesson && Style(ChefStyle.Gambler) && Room.SeparateSeats &&
                !chef.IsHoldingItem && Exercises.CanStageGamble && !Exercises.CanSwitchGambleView,
            "cloak" => rat.IsControlled && Jobs.State(chef).Style == ChefStyle.Cloak,
            "wisp" => Skill(Job.Wisp),
            "drunk-run" => Room.Current == Course.DrunkRun && rat.IsControlled && DrunkRun.Active && !DrunkRun.Completed,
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
            "puppetprop" => Skill(Job.Puppeteer) && Room.PropLesson && Exercises.PracticeProp,
            "tarot" => Room.Current == Course.Tarot && Skill(Job.Tarot) && !rat.HeldObject &&
                Exercises.CanStageTarot && Exercises.TarotPartnerNear,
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
        if (!HubPlaying || entry == null || !entry.IsCurrent || !actor || !actor.IsControlled || !actor.IsSpawned ||
            PracticeTools.Count is < 1 or > 6)
            return false;
        if ((Room.Current == Course.Remix) != (NativeRemix.Root != null) ||
            (Room.Current == Course.Branch) != (RoomsGeometry.Root != null && BranchLab.Plan != null) ||
            (Room.Trial == ChefTrial.Duel) != (DuelLab.Gun != null) ||
            NativeReorder.Active || Room.Changing || !Room.Ready ||
            (Room.Trial == ChefTrial.Exile) != (ExileLab.Game != null) ||
            (Room.Trial == ChefTrial.Orders) != (OrdersLab.Game != null))
            return false;
        return !VariantLesson.Active && !Plugin.PuzzleVariants &&
            DrunkRun.Active == (entry.Id == "drunk-run") && VaultSnack.Active == (entry.Id == "vault-snack") &&
            PhoneRelay.Active == (entry.Id == "phone-relay") &&
            Plugin.Features == TaskFeatures.None && HubRoleMatches(entry.Id);
    }

    private static IEnumerator CheckHubTour()
    {
        var courses = new HashSet<Course>();
        var tested = new HashSet<string>();
        // 按具体课程逐一点击，合并到同一行的选项也要独立重练。整厅、戒指和密室另验换场。
        foreach (string id in HubLessons)
        {
            yield return HubSelect(id);
            var entry = PracticeCatalog.Current;
            bool entered = entry?.Id == id && TourReady(entry);
            int round = Round.Id;
            yield return HubTool(0);
            bool clicked = Round.Id == round + 1 && TourReady(entry);
            yield return HubKey(Key.R);
            bool retried = clicked && Round.Id == round + 2 && TourReady(entry);
            Check($"tour {id} · mouse entry, mouse retry and R keep the role and clear old props", entered && retried);
            if (entered && retried)
            {
                tested.Add(id);
                courses.Add(Room.Current);
            }
            else
                Room.Trace($"Tour {id}: entered={entered}, clicked={clicked}, retried={retried}, current={PracticeCatalog.Current?.Id}, round={round}->{Round.Id}");
            if (!HubPlaying)
                yield break;
        }
        var supported = System.Enum.GetValues(typeof(Course)).Cast<Course>()
            .Where(course => course is not (Course.Doors or Course.Ring or Course.VaultSnack));
        Check($"tour covered {tested.Count} menu entries and {courses.Count} base lessons",
            HubLessons.Length == 63 && tested.Count == HubLessons.Length && courses.SetEquals(supported));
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
        // 反向切换五种挑战，检查暂停后仍在同一局、同一课。
        foreach (string id in new[] { "orders", "exile", "exile-mix", "dive", "duel" })
        {
            yield return HubSelect(id);
            var entry = PracticeCatalog.Current;
            int round = Round.Id;
            yield return HubOpen();
            yield return HubClick("Resume");
            Check($"resume {id} without restarting", entry?.Id == id && Round.Id == round && TourReady(entry));
        }
        yield return CheckHubV28();
        yield return HubSelect("sprint");
    }
}
