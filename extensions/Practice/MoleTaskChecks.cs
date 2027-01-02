using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 接着内鬼死亡、换人、前任恢复原职的同一局。由原版完成通知推进任务，练习房仍暂停胜负结算。
    private static IEnumerator CheckMoleTasks(RatController current, RatController former)
    {
        const GameGoal done = GameGoal.PlayTape, ongoing = GameGoal.RingBell, next = GameGoal.HackComputer;
        var game = GameManager.instance;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var book = screen.TodoList;
        var map = book.Find("GameObject/Map");
        var headings = new[] { "Title", "StarRating", "Subtitle", "Subtitle (1)" }.Select(book.Find).ToArray();
        var saved = LayoutGoals();
        bool newTodo = screen.HasNewTodo;
        var messages = screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>(true);
        var camera = GameCamera.instance;
        var updater = camera.SmellovisionPass.GetComponent<SmellovisionUpdater>();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var tape = Object.FindAnyObjectByType<HauntedTape>();
        var ordinary = Exercises.Mice[2];
        if (!Round.Active || !game.InTestModeVar.Value || !Exercises.Chef.IsControlled || camera.InFreeMode ||
            game.GoalCompleted(done) || game.GoalCompleted(ongoing) || game.GoalCompleted(next) || !updater || !bell || !tape)
        {
            Check("mole task check needs the chef view, three uncredited goals, bell, tape and stock highlight pass", false);
            yield break;
        }

        var probe = new GameObject("Practice mole task HUD").AddComponent<MirrorPoseProbe>();
        string name = former.UserNameVar.Value.ToString();
        string credit = $"gamegoal_{done}_completed".Translate(LocParam.Create("name", name));
        string remaining = "label_game_goals_left".Translate(LocParam.Plural("amount", 2));
        IEnumerable<GameMessageElement> Notices() => screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>(true)
            .Except(messages).Where(row => row.MessageText.text == credit || row.MessageText.text == remaining);

        // 与 RoomsPair 的厨房铃相同的起点。原版自己选中铃，保留按键和动作，只向鼠队显示次数。
        IEnumerator BellPrompt(RatController rat)
        {
            var home = rat.CharacterController.transform.position;
            var facing = rat.FirstPersonCameraPosition.rotation;
            var stand = bell.transform.position + Vector3.back * .245f + Vector3.up * .125f;
            rat.TeleportTo(stand, Quaternion.LookRotation(Vector3.forward + Vector3.down * .3f));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.55f);
            foreach (var wait in LayoutDrills.Aim(rat, bell, Vector3.forward))
                yield return wait;
            string full = bell.GetText(rat);
            string key = InputController.instance.GetActionDisplayString(bell.InteractionKey);
            bool matches = false;
            probe.Sample = () => matches = LayoutDrills.Selected(rat, bell) && full.Any(char.IsDigit) &&
                screen.InteractElements.Any(row => row && row.isActiveAndEnabled && row.Enable && row.ControlName == null &&
                    row.ControlText.text == key && row.InteractText.text is { Length: > 0 } action &&
                    (rat == former ? action == full : !action.Any(char.IsDigit) &&
                        action.Where(char.IsLetter).SequenceEqual(full.Where(char.IsLetter))));
            yield return null;
            Check($"{Jobs.State(rat).Job} bell prompt keeps the binding and shows the count only on the rat team", matches);
            rat.TeleportTo(home, facing);
            GameCamera.instance.HardsetPosition();
        }

        // 原版高光名单还在，不代表专用描边已经收回。录像带是额外标出的实物。
        bool Marked(GameGoal goal) => HighlightIfActive.All.Where(t => t.Goal == goal)
            .SelectMany(t => t.MyRenderers).Any(TaskOutline.Emphasized);
        bool TaskOutlines(bool visible) => Marked(ongoing) == visible &&
            Marked(next) == (visible && game.GoalCompleted(done)) &&
            Marked(done) == (visible && !game.GoalCompleted(done)) && Emphasized(tape) == (visible && !game.GoalCompleted(done));

        IEnumerator Observe(RatController rat, bool tab)
        {
            bool mole = rat == current;
            var expected = mole ? Job.Mole : rat == former ? Job.Fighter : Job.None;
            LayoutInput.Book = tab;
            yield return Delay();
            string step = $"{Jobs.State(rat).Job} Tab={tab} tape={game.GoalCompleted(done)}";
            Check($"{step} controls the intended rat", rat.IsControlled && game.GetControlledPlayerController() == rat &&
                Jobs.State(rat).Job == expected && InputController.instance.GetShowTodo() == tab);

            // 此时 Update 已填好真实的任务物件。补入原版遮挡时追加的鼠身，检查过滤没有清掉整个列表。
            var shown = updater.CustomPass.HighlightRenderers;
            var items = HighlightIfActive.All.Where(t => t.gameObject.activeInHierarchy && game.GoalIsActive(t.Goal))
                .SelectMany(t => t.MyRenderers).Where(r => r).Distinct().ToArray();
            Check($"{step} native Update highlighted active task objects", updater.isActiveAndEnabled &&
                items.Length > 0 && items.All(shown.Contains));
            var body = rat.HighlightedRenderers[0];
            bool added = !shown.Contains(body);
            if (added)
                shown.Add(body);
            bool sampled = false;
            probe.Sample = () =>
            {
                Check($"{step} keeps the rat silhouette and filters only the mole's task objects",
                    body && shown.Contains(body) && items.All(r => shown.Contains(r) == !mole));
                Check($"{step} only the rat team gets task outlines on revealed objects and never on the rat",
                    !TaskOutline.Emphasized(body) && TaskOutlines(!mole));
                if (added)
                    shown.Remove(body);
                Check($"{step} short list follows allegiance", screen.TodoText.isActiveAndEnabled == (!tab && !mole));
                if (tab)
                {
                    Check($"{step} opens the native map", book.localScale.x > .5f && map && map.gameObject.activeInHierarchy);
                    Check($"{step} task cards and star progress follow allegiance",
                        screen.PlanParent.gameObject.activeInHierarchy == !mole &&
                        headings.All(t => t && t.gameObject.activeInHierarchy == !mole));
                }
                sampled = true;
            };
            yield return null;
            Check($"{step} observed the rendered frame", sampled);
        }

        try
        {
            // 教学本身也会关掉短清单。先在厨师视角交还文字，免得把教学遮挡当成策反生效。
            LessonOverlay.Hidden = TestingLayouts = true;
            PracticeHud.Hide();
            game.InTestModeVar.Value = false;
            LayoutGoals(new[] { (int)done, (int)ongoing, (int)next });
            Exercises.SwitchSide(ordinary);
            Room.Refresh();
            yield return Observe(ordinary, false);

            // 本帧 Update 已选好实物，渲染前切到自由镜头。回到同一只鼠后再切内鬼。
            bool cleared = false;
            camera.InFreeMode = true;
            probe.Sample = () => cleared = camera.InFreeMode && ordinary.IsControlled && TaskOutlines(false);
            yield return null;
            camera.InFreeMode = false;
            Check("free camera drops the ordinary rat's task outlines in the same frame", cleared);
            yield return null;
            Check("the ordinary rat regains the same task outlines on returning from free camera",
                ordinary.IsControlled && TaskOutlines(true));
            Exercises.SwitchSide(ordinary);
            Room.HunterG();
            yield return Observe(current, false);
            Check("the live practice mole stays connected during the native task check",
                !Shepherd.CanRecruit && Jobs.State(Exercises.Chef).Cue != Cue.MoleDown);
            yield return BellPrompt(current);
            yield return Observe(current, true);
            Check("the computer is still unrevealed before the tape", game.GetCurrentGoals().SequenceEqual(new[] { done, ongoing }) &&
                !game.GoalIsActive(next));

            game.MarkGoalAsCompletedClientRpc(done, name, 2);
            yield return Observe(current, true);
            Check("the next task activates behind the mole's open map", game.GoalCompleted(done) &&
                game.GetCurrentGoals().SequenceEqual(new[] { ongoing, next }) && game.GoalIsActive(next));
            yield return Observe(current, false);
            var notices = Notices()
                .Where(row => row.MessageText.isActiveAndEnabled && row.transform.localScale.x > .5f)
                .Select(row => row.MessageText.text).ToArray();
            Check("the mole still sees both public completion messages",
                notices.Count(t => t == credit) == 1 && notices.Count(t => t == remaining) == 1);

            Room.HunterG();
            Exercises.SwitchSide(former);
            Room.Refresh();
            yield return Observe(former, false);
            Check("the former mole sees the latest pair on the short list", screen.TodoText.text == screen.GetGoalsText() &&
                screen.TodoText.text.Contains(PlanElement.GetGoalText(next, true, true)));
            yield return BellPrompt(former);
            yield return Observe(former, true);
            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>();
            Check("the former mole sees the completed tape and newly revealed computer",
                pages.Any(p => p.MyGoal == done && p.GoalText.text.Contains("<s>")) &&
                pages.Any(p => p.MyGoal == next && p.GoalText.isActiveAndEnabled &&
                    p.GoalText.text.Contains(PlanElement.GetGoalText(next))));
        }
        finally
        {
            probe.Sample = null;
            Object.Destroy(probe.gameObject);
            foreach (var notice in Notices())
                Object.Destroy(notice.gameObject);
            LayoutInput.Book = LessonOverlay.Hidden = false;
            game.InTestModeVar.Value = true;
            TestingLayouts = false;
            AccessTools.FieldRefAccess<GameManager, HashSet<GameGoal>>(game, "hasCompleted").Remove(done);
            LayoutGoals(saved);
            screen.HasNewTodo = newTodo;
            camera.InFreeMode = false;
            if (ordinary.IsControlled)
                Exercises.SwitchSide(ordinary);
            else if (former.IsControlled)
                Exercises.SwitchSide(former);
            else if (current.IsControlled)
                Room.HunterG();
            Room.Refresh();
        }
    }
}
