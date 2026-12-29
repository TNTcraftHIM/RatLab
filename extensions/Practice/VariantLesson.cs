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
        TaskFeatures.Notes => "保险箱缺位提示",
        TaskFeatures.Cables => "咬线换位",
        _ => "酒瓶重量变化"
    };

    internal static (string Goal, string Hint) Lesson(string book, string use)
    {
        if (Plugin.Features != Current)
            return ("这项练习暂时不可用", "按 R 重试，或按 Y 换下一项");
        if (Current == TaskFeatures.Notes)
        {
            if (_safe.IsCompleted)
                return ("保险箱已打开", "按 R 换一个问号位置");
            if (_view == 2)
                return (_safe.SafeStateVar.Value == SafeInteractable.SafeState.CodeWrong ?
                    "密码不对，再核对四位数字" : $"瞄准数字键，按 {use} 输入四位密码",
                    $"T 回第一张纸    按住 {book} 看总和");
            return ("用总和减去已知三位，算出问号", _view == 0 ?
                $"T 看第二张纸    按住 {book} 看总和" : $"T 去保险箱    按住 {book} 看总和");
        }
        if (Current == TaskFeatures.Cables)
        {
            if (_box.IsCompleted)
                return ("四根线都咬断了", "按 R 换一组线位");
            return (_view == 0 ? "从数字沿线找到对应颜色，按 1 到 4 排序" : $"按纸条顺序对准电线，按 {use} 咬断",
                $"已咬断 {_box.CurrentCableIndexVar.Value}/4    " + (_view == 0 ? "T 回到电线前" : "T 再看纸条"));
        }
        return _bottle.IsCompleted ? ("酒瓶已推倒", "按 R 试另一档重量") :
            ($"对准瓶身，按住 {use} 推酒瓶", "松手后可以接着推    T 回瓶旁");
    }

    internal static void Begin(TaskFeatures feature)
    {
        if (!Round.Active || !GameManager.instance.InTestModeVar.Value || Room.Current != Course.Layout)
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
            Room.Toast("先放下手里的东西，再按 T");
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
