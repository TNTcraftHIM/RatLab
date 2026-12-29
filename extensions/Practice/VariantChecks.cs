using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 走与快捷方式和 Y、T、R 相同的布置流程。分项检查另测实际解题、长按和落地。
    private static IEnumerator CheckVariantLessons()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        var bottle = Object.FindAnyObjectByType<PushableBottle>();
        var notes = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None).OrderBy(n => n.NetworkObjectId).ToArray();
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !game.InTestModeVar.Value ||
            !safe || !bottle || !box || notes.Length != 2 || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Check("variant lessons need the original restaurant and all three stations", false);
            yield break;
        }
        var saved = LayoutGoals();
        var move = DrillInput.Move;
        var cables = box.GetComponentsInChildren<CutCableInteractable>(true);
        var initial = cables.Select(c => (c.Cable, Whole: c.GetComponent<MeshRenderer>().sharedMaterial,
            Broken: c.BrokenCable.GetComponent<MeshRenderer>().sharedMaterial)).ToArray();
        var timing = bottle.InteractionTime;
        bool RowRestored() => cables.Select(c => (c.Cable, c.GetComponent<MeshRenderer>().sharedMaterial,
            c.BrokenCable.GetComponent<MeshRenderer>().sharedMaterial)).SequenceEqual(initial);
        bool Ready(TaskFeatures feature, GameGoal goal, int station, int site) =>
            Room.Current == Course.Layout && VariantLesson.Current == feature && Plugin.Features == feature &&
            !Room.ShowSkills && rat.IsControlled && Exercises.CurrentJob == Job.None &&
            LayoutGoals().SequenceEqual(new[] { (int)goal }) && Seating.Site(Restaurant.Layout, station) == site &&
            GameCanvas.instance.GetScreen<GameScreen>().GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                .Any(label => label.text == VariantLesson.Title);
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Layout, variant: TaskFeatures.Notes);
            yield return Delay(.7f);
            for (int i = 0; i < 2; i++)
            {
                var pose = SafeStations.Clue(34, i);
                var feet = pose.position - Vector3.forward * .22f - Vector3.up * .019f;
                Check($"variant safe clue {i} opens in view with a single active task",
                    Ready(TaskFeatures.Notes, GameGoal.OpenSafe, 11, 34) && SafeSum.Total() > 0 &&
                    LayoutDrills.Standing(rat, feet) && notes[i].Texts.Where(t => t.gameObject.activeSelf)
                        .All(t => InFrame(t.GetComponent<Renderer>())) && RowRestored());
                Snapshot($"variants-note-{i}");
                VariantLesson.Focus();
                yield return Delay(.6f);
            }
            Check("variant safe focus reaches the keypad", LayoutDrills.Standing(rat, SafeStations.Feet(34)));
            var key = safe.GetComponentsInChildren<SafeButtonInteractable>().First();
            foreach (var frame in LayoutDrills.Aim(rat, key, Vector3.back))
                yield return frame;
            if (LayoutDrills.Selected(rat, key))
                key.StartInteract(rat);
            Check("variant starts real code entry", safe.InputtedCode == key.Number);
            Room.Select(Room.Current, variant: VariantLesson.Current);
            yield return Delay(.55f);
            Check("variant retry clears input and moves the missing digit",
                safe.InputtedCode == "" && SafeSum.Total() > 0 && notes.Any(n =>
                    n.Texts[(int)(Session.Epoch % 4)].gameObject.activeSelf &&
                    n.Texts[(int)(Session.Epoch % 4)].text == "?"));
            var note = notes[0].GetComponent<PickUpInteractable>();
            if (note.CanBeInteractedBy(rat) && rat.PossibleInteractables.Contains(note))
                note.StartInteract(rat);
            yield return Delay(.2f);
            Check("variant note can still be held", note.HeldBy == rat && note.LastHeldBy == rat);

            VariantLesson.Next();
            yield return Delay(.6f);
            Check("leaving with a note restores both hands and the original pickup state",
                !rat.HeldObject && !note.HeldBy && !note.LastHeldBy);
            var card = box.DoorHingeTransform.GetComponentsInChildren<MeshRenderer>()
                .FirstOrDefault(r => r.sharedMaterials.Contains(box.PostItMaterial));
            Check("variant cables open on native clue without sum",
                Ready(TaskFeatures.Cables, GameGoal.ChewCables, 6, Seating.BarBox) && !RowRestored() &&
                SafeSum.Total() == 0 && notes.All(n => n.Texts.All(t => t.text != "?")) && InFrame(card) &&
                LayoutDrills.Standing(rat, LayoutDrills.BarClueFeet) &&
                box.PostItMaterial.mainTexture == box.CurrentPuzzle.PostItImage);
            Snapshot("variants-card");
            VariantLesson.Focus();
            yield return Delay(.5f);
            var first = cables.Single(c => c.Cable == box.CurrentPuzzle.Sequence[0]);
            foreach (var frame in LayoutDrills.Aim(rat, first, Vector3.back))
                yield return frame;
            if (LayoutDrills.Selected(rat, first))
                first.StartInteract(rat);
            yield return Delay(.25f);
            Check("variant cable focus permits first bite", LayoutDrills.Standing(rat, LayoutDrills.Feet(Seating.BarBox)) &&
                box.CurrentCableIndexVar.Value == 1 && first.BrokenCable.activeSelf);
            Room.Select(Room.Current, variant: VariantLesson.Current);
            yield return Delay(.45f);
            Check("variant retry restores whole cables", box.CurrentCableIndexVar.Value == 0 &&
                cables.All(c => c.isActiveAndEnabled && !c.BrokenCable.activeSelf) && !RowRestored());

            VariantLesson.Next();
            for (int round = 0; round < 3; round++)
            {
                if (round != 0)
                    Room.Select(Room.Current, variant: VariantLesson.Current);
                yield return Delay(.6f);
                int grade = (int)(Session.Epoch % 3);
                Check($"variant bottle grade {grade}, zero fill and stock wires",
                    Ready(TaskFeatures.Bottle, GameGoal.PushBottle, 12, 38) && RowRestored() &&
                    LayoutDrills.Selected(rat, bottle) && Mathf.Abs(bottle.InteractionTime - timing * (1 + grade * .25f)) < .001f &&
                    !bottle.IsTimingVar.Value && bottle.FillAmountVar.Value == 0);
                if (round == 0)
                    Snapshot("variants-bottle");
                if (LayoutDrills.Selected(rat, bottle))
                    bottle.StartInteract(rat);
                yield return Delay(.2f);
                Check("variant bottle accepts real progress before leaving", bottle.FillAmountVar.Value > 0);
            }
            // 前两档中途重练。最后一档等原版碎瓶和酒洼出现，再换回普通巡览。
            var fall = bottle.GetComponent<FallAnimation>();
            yield return Delay(bottle.InteractionTime + 1f);
            Check("variant bottle breaks and credits the rat", bottle.IsCompleted && bottle.CompletedBy == rat &&
                fall.BrokenBottle && fall.Fall && !fall.HidingThings.gameObject.activeSelf);
            Room.Select(Course.Layout);
            yield return Delay(.5f);
            Check("ordinary tour restores tasks, original bottle, notes, cables and scout",
                !VariantLesson.Active && Plugin.Features == TaskFeatures.None && Room.ShowSkills &&
                Exercises.CurrentJob == Job.Scout && LayoutGoals().SequenceEqual(saved) && RowRestored() &&
                SafeSum.Total() == 0 && !bottle.IsCompleted && !bottle.IsTimingVar.Value && bottle.FillAmountVar.Value == 0 &&
                !fall.Fall && !fall.BrokenBottle && fall.HidingThings.gameObject.activeSelf &&
                Near(fall.PuddleTransform.localScale, Vector3.zero) &&
                Mathf.Abs(bottle.InteractionTime - timing) < .001f && game.InTestModeVar.Value);
            Snapshot("variants-back");
        }
        finally
        {
            DrillInput.Move = move;
            if (VariantLesson.Active)
                Room.Select(Course.Sprint);
        }
    }
}
