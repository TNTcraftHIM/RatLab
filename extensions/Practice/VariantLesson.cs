using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 三项单人课共用等号课的落点。只替换当前任务单，不启用正式计分或自检输入。
internal static class VariantLesson
{
    internal static TaskFeatures Current { get; private set; }
    internal static bool Active => Current != TaskFeatures.None;
    private static int[] _goals;
    private static System.Action _restore;
    private static SafeInteractable _safe;
    private static ElectricalBox _box;
    private static PushableBottle _bottle;
    private static Renderer _card;
    private static int _view;
    private static RatController Rat => Exercises.Mice[0];

    internal static void Next() => Room.Select(Course.Layout, variant: Current switch
    {
        TaskFeatures.Notes => TaskFeatures.Cables,
        TaskFeatures.Cables => TaskFeatures.Bottle,
        _ => TaskFeatures.Notes
    });

    internal static string Title => Current switch
    {
        TaskFeatures.Notes => Room.Lessons["variant.safe"],
        TaskFeatures.Cables => Room.Lessons["variant.wires"],
        _ => Room.Lessons["variant.bottle"]
    };

    internal static (string Goal, string Hint) Lesson(string book, string use)
    {
        if (Plugin.Features != Current)
            return (Room.Lessons["variant.missing"], Room.Lessons["variant.retry"]);
        if (Current == TaskFeatures.Notes)
        {
            if (_safe.IsCompleted)
                return (Room.Lessons["safe.done"], Room.Lessons["safe.retry"]);
            if (_view == 2)
                return (_safe.SafeStateVar.Value == SafeInteractable.SafeState.CodeWrong ?
                    Room.Lessons["safe.wrong"] : Room.Lessons.Prompt("safe.enter", use),
                    Room.Lessons.Prompt("safe.first", book));
            return (Room.Lessons["safe.solve"], _view == 0 ?
                Room.Lessons.Prompt("safe.next", book) : Room.Lessons.Prompt("safe.focus", book));
        }
        if (Current == TaskFeatures.Cables)
        {
            if (_box.IsCompleted)
                return (Room.Lessons["wires.done"], Room.Lessons["wires.retry"]);
            return (_view == 0 ? Room.Lessons["wires.find"] : Room.Lessons.Prompt("wires.bite", use),
                Room.Lessons.Format(_view == 0 ? "wires.back" : "wires.note", _box.CurrentCableIndexVar.Value));
        }
        return _bottle.IsCompleted ? (Room.Lessons["bottle.done"], Room.Lessons["bottle.retry"]) :
            (Room.Lessons.Prompt("bottle.push", use), Room.Lessons["bottle.resume"]);
    }

    internal static void Begin(TaskFeatures feature)
    {
        if (!Room.LegacyChecks || !Round.Active || !GameManager.instance.InTestModeVar.Value || Room.Current != Course.Layout)
            return;
        Current = feature;
        _view = 0;
        var (goal, station, site) = feature switch
        {
            TaskFeatures.Notes => (GameGoal.OpenSafe, 11, 34),
            TaskFeatures.Cables => (GameGoal.ChewCables, 6, Seating.BarBox),
            TaskFeatures.Bottle => (GameGoal.PushBottle, 12, 38),
            _ => throw new System.ArgumentOutOfRangeException(nameof(feature))
        };
        int plan = Enumerable.Range(1, Seating.Plans).Select(p => Seating.Compose(2, p))
            .FirstOrDefault(p => Seating.Site(p, station) == site);
        if (plan == 0 || GameManager.instance.CurrentLevel.Id != LevelId.Restaurant || !Prepare(feature))
        {
            Room.Trace($"Variant {feature} missing station or items");
            return;
        }
        _goals = RoomChecks.LayoutGoals();
        RoomChecks.LayoutGoals(new[] { (int)goal });
        Restaurant.Apply(plan);
        Plugin.Features = feature;
        if (feature == TaskFeatures.Notes)
            SafeSum.Apply();
        // 本机房主只在开课时换色一次。布置失败时撤下临时任务，不把原题当作变体展示。
        if (Restaurant.Layout != plan || (feature == TaskFeatures.Notes && SafeSum.Total() == 0) ||
            (feature == TaskFeatures.Cables && !LocalView.ApplyWires()))
        {
            End();
            Current = feature;
            Room.Trace($"Variant {feature} unavailable at site {site}");
            return;
        }
        Place();
        Room.Trace($"Variant {feature} site={site} epoch={Session.Epoch} course={Room.Current}");
    }

    private static bool Prepare(TaskFeatures feature)
    {
        if (feature == TaskFeatures.Notes)
        {
            var safe = Object.FindAnyObjectByType<SafeInteractable>();
            var papers = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
            if (!safe || !safe.IsSpawned || safe.WantedCodeVar.Value.Length != 4 || papers.Length != 2 ||
                papers.Any(p => !p.IsSpawned || p.Texts.Count != 4 || !p.GetComponent<PickUpInteractable>()))
                return false;
            RoomChecks.PrepareSafeNotes();
            var notes = papers.Select(p => p.GetComponent<PickUpInteractable>()).ToArray();
            var last = notes.Select(n => n.LastHeldBy).ToArray();
            foreach (var note in notes)
                note.LastHeldBy = null;
            var before = (safe.WasCrackedVar.Value, safe.SafeStateVar.Value, safe.InputtedCode, safe.CompletedBy);
            safe.WasCrackedVar.Value = false;
            safe.SafeStateVar.Value = SafeInteractable.SafeState.None;
            safe.InputtedCode = "";
            safe.CompletedBy = null;
            _safe = safe;
            _restore = () =>
            {
                for (int i = 0; i < notes.Length; i++)
                {
                    if (notes[i].HeldBy)
                        notes[i].Drop(notes[i].HeldBy);
                    notes[i].LastHeldBy = null;
                }
                Restaurant.Apply(0);
                for (int i = 0; i < notes.Length; i++)
                    notes[i].LastHeldBy = last[i];
                (safe.WasCrackedVar.Value, safe.SafeStateVar.Value, safe.InputtedCode, safe.CompletedBy) = before;
            };
            return true;
        }
        if (feature == TaskFeatures.Cables)
        {
            var box = Object.FindAnyObjectByType<ElectricalBox>();
            if (!box || !box.IsSpawned || !box.DoorHingeTransform)
                return false;
            var wires = box.GetComponentsInChildren<CutCableInteractable>(true);
            _card = box.DoorHingeTransform.GetComponentsInChildren<MeshRenderer>()
                .FirstOrDefault(r => r.sharedMaterials.Contains(box.PostItMaterial));
            if (!_card || wires.Length != 4 || wires.Any(c => !c.IsSpawned || !c.BrokenCable))
                return false;
            var states = wires.Select(c => (Whole: c.gameObject.activeSelf, Broken: c.BrokenCable.activeSelf)).ToArray();
            var before = (box.CurrentCableIndexVar.Value, box.CompletedBy);
            box.CurrentCableIndexVar.Value = 0;
            box.CompletedBy = null;
            foreach (var wire in wires)
            {
                wire.BrokenCable.SetActive(false);
                wire.gameObject.SetActive(true);
            }
            _box = box;
            _restore = () =>
            {
                (box.CurrentCableIndexVar.Value, box.CompletedBy) = before;
                for (int i = 0; i < wires.Length; i++)
                {
                    wires[i].gameObject.SetActive(states[i].Whole);
                    wires[i].BrokenCable.SetActive(states[i].Broken);
                }
            };
            return true;
        }
        var bottle = Object.FindAnyObjectByType<PushableBottle>();
        var fall = bottle ? bottle.GetComponent<FallAnimation>() : null;
        if (!bottle || !bottle.IsSpawned || !fall || !fall.KurkRigidbody || bottle.IsCompleted || fall.Fall)
            return false;
        var cork = fall.KurkRigidbody.transform;
        var pose = new Pose(cork.localPosition, cork.localRotation);
        var owner = bottle.CompletedBy;
        var player = bottle.InteractingPlayerVar.Value;
        float timer = AccessTools.FieldRefAccess<Interactable, float>(bottle, "interactionTimer");
        float progress = bottle.FillAmountVar.Value;
        void Reset(float elapsed, float fill)
        {
            if (bottle.IsTimingVar.Value)
                bottle.StopInteract(Rat);
            Rat.LastInteractedInteractables.Remove(bottle);
            bottle.CompletedBy = owner;
            bottle.InteractingPlayerVar.Value = player;
            bottle.WasPushedVar.Value = false;
            AccessTools.FieldRefAccess<Interactable, float>(bottle, "interactionTimer") = elapsed;
            bottle.FillAmountVar.Value = fall.Progress = fill;
            fall.Fall = false;
            fall.KurkRigidbody.isKinematic = true;
            cork.localPosition = pose.position;
            cork.localRotation = pose.rotation;
        }
        Reset(0, 0);
        _bottle = bottle;
        _restore = () => Reset(timer, progress);
        return true;
    }

    internal static void Focus()
    {
        if (!Active || Current != Plugin.Features || !Rat.IsControlled || Rat.IsHeldByChef || Rat.IsInCage() ||
            Rat.EnteredObject || Rat.IsStunnedOrDead())
            return;
        if (Rat.HeldObject)
        {
            Room.Toast(Room.Lessons["variant.drop"]);
            return;
        }
        _view = Current == TaskFeatures.Notes ? (_view + 1) % 3 : Current == TaskFeatures.Cables ? _view ^ 1 : 0;
        Place();
    }

    private static void Place()
    {
        if (Current == TaskFeatures.Notes && _view != 2)
            LayoutDrills.FocusNote(Rat, 34, _view);
        else if (Current == TaskFeatures.Cables && _view == 0)
        {
            var feet = LayoutDrills.BarClueFeet;
            var look = _card.bounds.center - (feet + Vector3.up * .14f);
            Rat.TeleportTo(feet + Vector3.up * .125f, Quaternion.LookRotation(look));
        }
        else
            Exercises.FocusStation(Current == TaskFeatures.Notes ? 11 : Current == TaskFeatures.Cables ? 6 : 12);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    internal static void End()
    {
        Plugin.Features = TaskFeatures.None;
        SafeSum.Reset();
        WireShuffle.Reset();
        if (Round.Active && _goals != null)
        {
            _restore();
            Restaurant.Apply(0);
            RoomChecks.LayoutGoals(_goals);
        }
        Current = TaskFeatures.None;
        _safe = null;
        _box = null;
        _bottle = null;
        _card = null;
        _restore = null;
        _goals = null;
    }
}
