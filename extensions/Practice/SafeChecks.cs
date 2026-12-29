using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 原版练习模式必定生成两张纸，但只在本局抽到开箱任务时填字。
    // 仅在单机练习补齐另一种情况，使用本局已有的密码和原版显示接口。
    internal static void PrepareSafeNotes()
    {
        var game = GameManager.instance;
        if (!Round.Active || !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.ChosenGoalsContains(GameGoal.OpenSafe))
            return;
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var papers = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
        if (!safe || !safe.IsSpawned || safe.WantedCodeVar.Value.Length != 4 ||
            papers.Length != 2 || papers.Any(p => !p.IsSpawned || p.Texts.Count != 4))
            return;
        string code = safe.WantedCodeVar.Value.ToString();
        for (int i = 0; i < papers.Length; i++)
            papers[i].SetTextClientRpc(code, game.GoalDifficultyVar.Value == GoalDifficulty.Easy
                ? new[] { 0, 1, 2, 3 } : new[] { 2 * i, 2 * i + 1 });
    }

    private static int SafeMask(PostIt paper) =>
        Enumerable.Range(0, 4).Sum(i => paper.Texts[i].gameObject.activeSelf ? 1 << i : 0);

    private static IEnumerator CheckSafeStations()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var papers = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None).OrderBy(p => p.NetworkObjectId).ToArray();
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || !safe || !safe.IsSpawned || safe.IsCompleted ||
            safe.WantedCodeVar.Value.Length != 4 || safe.InputtedCode.Length != 0 || rat.HeldObject ||
            papers.Length != 2 || papers.Any(p => !p.IsSpawned || p.Texts.Count != 4 ||
                !p.TryGetComponent<PickUpInteractable>(out var item) || item.HeldBy || item.LastHeldBy is not null))
        {
            Check("safe check needs an untouched safe and two native notes", false);
            yield break;
        }
        Restaurant.Apply(0);
        PrepareSafeNotes();
        yield return Delay(.3f);
        var keys = safe.GetComponentsInChildren<SafeButtonInteractable>();
        if (keys.Length != 9 || !keys.All(k => k.IsSpawned && k.NumberText && k.NumberText.text == k.Number) ||
            keys.Select(k => k.Number).Distinct().Count() != 9)
        {
            Check("nine live native safe keys", false);
            yield break;
        }
        var saved = LayoutGoals();
        var move = DrillInput.Move;
        var difficulty = game.GoalDifficultyVar.Value;
        var owner = safe.CompletedBy;
        var code = safe.WantedCodeVar.Value.ToString();
        var home = new Pose(safe.transform.position, safe.transform.rotation);
        var homes = papers.Select(p => new Pose(p.transform.position, p.transform.rotation)).ToArray();
        var masks = papers.Select(SafeMask).ToArray();
        bool sum = Room.HasArg("-ratlab-safe-sum");
        string totalText = new TextTable(typeof(Restaurant), "tasks").Format("safe.sum", code.Sum(d => d - '0'));
        bool CorrectMasks(GoalDifficulty level) => papers.Select(SafeMask).OrderBy(m => m)
            .SequenceEqual(level == GoalDifficulty.Easy ? new[] { 15, 15 } : new[] { 3, 12 });
        bool AtHome() => Near(safe.transform.position, home.position) &&
            Quaternion.Angle(safe.transform.rotation, home.rotation) < .1f &&
            papers.Select((p, i) => Vector3.Distance(p.GetComponent<Rigidbody>().position, homes[i].position) < .035f &&
                Quaternion.Angle(p.GetComponent<Rigidbody>().rotation, homes[i].rotation) < 2f).All(x => x);
        void ResetPracticeSafe()
        {
            safe.WasCrackedVar.Value = false;
            safe.SafeStateVar.Value = SafeInteractable.SafeState.None;
            safe.InputtedCode = "";
            safe.CompletedBy = owner;
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            TestingLayouts = true;
            if (sum)
                Plugin.Features = TaskFeatures.Notes;
            Check("practice keeps native code and difficulty masks", CorrectMasks(difficulty));
            foreach (int site in new[] { 33, 34, 35 })
            {
                int plan = Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n))
                    .FirstOrDefault(p => Seating.Site(p, 11) == site);
                if (plan == 0)
                {
                    Check($"safe site {site} has a plan", false);
                    yield break;
                }
                var level = site switch { 34 => GoalDifficulty.Easy, 35 => GoalDifficulty.Hard, _ => GoalDifficulty.Medium };
                game.InTestModeVar.Value = true;
                game.GoalDifficultyVar.Value = level;
                SafeSum.Reset();
                LayoutGoals(new[] { (int)GameGoal.RingBell, (int)GameGoal.PrankCall });
                PrepareSafeNotes();
                var shown = papers.Select(SafeMask).ToArray();
                game.InTestModeVar.Value = false;
                LayoutGoals(new[] { (int)GameGoal.RingBell, (int)GameGoal.PrankCall, (int)GameGoal.OpenSafe });
                Restaurant.Apply(plan);
                yield return Delay(.45f);
                if (sum)
                    Check($"safe {site} queued sum stays private", SafeSum.Total() == 0 &&
                        !PlanElement.GetGoalText(GameGoal.OpenSafe).Contains(totalText) &&
                        keys.All(k => !k.GetText(rat).Contains(totalText)));
                Check($"safe {site} is hidden and disabled while queued", Restaurant.Layout == plan &&
                    GameGoal.OpenSafe.GetGoalLocation() == Location.Bar && keys.All(k => !k.CanBeInteractedBy(rat)) &&
                    CorrectMasks(level) && papers.Select(SafeMask).SequenceEqual(shown) && !safe.IsCompleted);
                LayoutGoals(new[] { (int)GameGoal.OpenSafe, (int)GameGoal.RingBell });
                yield return Delay(.25f);
                var text = PlanElement.GetGoalText(GameGoal.OpenSafe, true, true);
                if (sum)
                {
                    int slot = (int)(Session.Epoch % 4);
                    bool concealed = papers.All(p => Enumerable.Range(0, 4).All(i => !p.Texts[i].gameObject.activeSelf ||
                        p.Texts[i].text == (slot == i ? "?" : code[i].ToString())));
                    var screen = GameCanvas.instance.GetScreen<GameScreen>();
                    Check($"safe {site} only one position masked and sum visible on book and keys",
                        concealed && SafeSum.Total() == code.Sum(d => d - '0') &&
                        keys.All(k => k.GetText(rat).Contains(totalText)) &&
                        screen.PlanParent.GetComponentsInChildren<PlanElement>(true).Any(p =>
                            p.MyGoal == GameGoal.OpenSafe && p.GoalText.text.Contains(totalText)) &&
                        !text.Contains(totalText));
                }
                Check($"safe {site} reveals the safe and note rooms together",
                    GameGoal.OpenSafe.GetGoalLocation() == Restaurant.Room(site) &&
                    text.Contains(Restaurant.SiteName(site)) && text.Contains(SafeStations.ClueRoom(site).TranslateEnum()) &&
                    Near(safe.transform.position, Restaurant.Place(site)) &&
                    Quaternion.Angle(safe.transform.rotation, Restaurant.Rotation(site) * home.rotation) < .1f &&
                    keys.All(k => k.CanBeInteractedBy(rat) && !k.NumberText.GetComponent<Renderer>().forceRenderingOff));
                if (site == 33)
                {
                    SafeStations.Focus(rat, site);
                    yield return Delay(.35f);
                    Check("stock safe keeps both random native notes", AtHome() &&
                        LayoutDrills.Standing(rat, SafeStations.Feet(site)));
                    Restaurant.Apply(0);
                    continue;
                }

                int before = _failed;
                var read = new char[4];
                for (int i = 0; i < 2; i++)
                    yield return ReadSafeNote(rat, papers[i], site, i, read);
                if (sum)
                {
                    // 只使用两张纸上看得见的三位和题面合计推断缺失数。
                    int missing = System.Array.IndexOf(read, '?');
                    int result = SafeSum.Total() - read.Where(c => c is >= '1' and <= '9').Sum(c => c - '0');
                    Check($"safe {site} visible sum gives a single digit", read.Count(c => c == '?') == 1 &&
                        read.Count(c => c is >= '1' and <= '9') == 3 && result is >= 1 and <= 9);
                    if (missing < 0 || result is < 1 or > 9)
                        yield break;
                    read[missing] = (char)('0' + result);
                }
                string digits = new(read);
                Check($"safe {site} visible note digits assemble the original four positions", digits == code &&
                    safe.WantedCodeVar.Value.ToString() == code && CorrectMasks(level));
                if (digits != code || _failed != before)
                    yield break;

                // 从箱前空地实际走到键盘前，之后只转动鼠眼。九个按键都必须能被原版选中。
                var feet = SafeStations.Feet(site);
                yield return ApproachWall(site, safe.transform, feet + Vector3.forward * .65f, false);
                foreach (var key in keys)
                {
                    foreach (var frame in LayoutDrills.Aim(rat, key, Vector3.back))
                        yield return frame;
                    Check($"safe {site} selects native key {key.Number}", LayoutDrills.Selected(rat, key) &&
                        LayoutDrills.Standing(rat, feet) && InFrame(key.NumberText.GetComponent<Renderer>()));
                }
                if (_failed != before)
                    yield break;
                Snapshot($"safe-keys-{site}");
                for (int i = 0; i < digits.Length; i++)
                {
                    var key = keys.Single(k => k.Number == digits[i].ToString());
                    foreach (var frame in LayoutDrills.Aim(rat, key, Vector3.back))
                        yield return frame;
                    if (!LayoutDrills.Selected(rat, key))
                    {
                        Check($"safe {site} selects digit {i + 1}", false);
                        yield break;
                    }
                    key.StartInteract(rat);
                    Restaurant.Apply(plan);
                    yield return Delay(.15f);
                    if (i < 3)
                        Check($"safe {site} retains entered prefix length {i + 1}", !safe.IsCompleted &&
                            safe.SafeStateVar.Value == SafeInteractable.SafeState.InputtingCode &&
                            safe.InputtedCode == digits.Substring(0, i + 1) && safe.CompletedBy == rat);
                }
                yield return Delay(.55f);
                Check($"safe {site} native code opens the door and awards the rat the goal",
                    game.GoalIsCompleteNow(GameGoal.OpenSafe) && safe.IsCompleted && safe.CompletedBy == rat &&
                    safe.SafeStateVar.Value == SafeInteractable.SafeState.CodeCorrect && !safe.DoorCollider.enabled &&
                    safe.LightRenderer.sharedMaterial == safe.GreenMaterial && keys.All(k => !k.CanBeInteractedBy(rat)) &&
                    Mathf.Abs(Mathf.DeltaAngle(safe.DoorTransform.localEulerAngles.z, safe.DoorOpenAngle.z)) < 1f);
                Snapshot($"safe-open-{site}");
                if (sum)
                    Check($"safe {site} solved hides the sum", SafeSum.Total() == 0 &&
                        keys.All(k => !k.GetText(rat).Contains(totalText)));
                Restaurant.Apply(0);
                Check($"safe {site} reset restores both untouched notes without erasing completion", AtHome() &&
                    safe.IsCompleted && safe.CompletedBy == rat && safe.WantedCodeVar.Value.ToString() == code &&
                    papers.Select(SafeMask).SequenceEqual(shown));
                ResetPracticeSafe();
                yield return Delay(.65f);
            }
        }
        finally
        {
            Plugin.Features = TaskFeatures.None;
            SafeSum.Reset();
            Restaurant.Apply(0);
            ResetPracticeSafe();
            game.GoalDifficultyVar.Value = difficulty;
            game.InTestModeVar.Value = true;
            TestingLayouts = false;
            DrillInput.Move = move;
            for (int i = 0; i < papers.Length; i++)
                papers[i].SetTextClientRpc(code, Enumerable.Range(0, 4).Where(j => (masks[i] & (1 << j)) != 0).ToArray());
            LayoutGoals(saved);
        }
        if (sum)
            Check("safe original notes restored on exit", papers.All(p => Enumerable.Range(0, 4).All(i =>
                !p.Texts[i].gameObject.activeSelf || p.Texts[i].text == code[i].ToString())) && SafeSum.Total() == 0);
    }

    private static IEnumerator ReadSafeNote(RatController rat, PostIt paper, int site, int index, char[] read)
    {
        var pose = SafeStations.Clue(site, index);
        var face = pose.rotation * Vector3.forward;
        var feet = LayoutDrills.FocusNote(rat, site, index);
        // 截图后的长帧可能让第一人称镜头还在回弹。等角色落在目标台面、眼高连续稳定后再瞄准。
        var eye = rat.FirstPersonCameraPosition;
        var previous = eye.position;
        int stable = 0;
        float deadline = Time.unscaledTime + 2f;
        while (stable < 3 && Time.unscaledTime < deadline)
        {
            yield return null;
            var current = eye.position;
            stable = LayoutDrills.Standing(rat, feet) && current.y - feet.y is > .10f and < .18f &&
                Vector3.Distance(previous, current) < .003f ? stable + 1 : 0;
            previous = current;
        }
        var item = paper.GetComponent<PickUpInteractable>();
        foreach (var frame in LayoutDrills.Aim(rat, item, face))
            yield return frame;
        bool selected = LayoutDrills.Selected(rat, item);
        bool clean = stable == 3 && selected && LayoutDrills.Standing(rat, feet) &&
            Vector3.Distance(paper.transform.position, pose.position) < .035f &&
            Vector3.Dot(paper.transform.up, Vector3.up) > .98f;
        for (int i = 0; i < 4; i++)
        {
            var number = paper.Texts[i];
            if (!number.gameObject.activeInHierarchy)
                continue;
            if (!InFrame(number.GetComponent<Renderer>()) || number.text.Length != 1 ||
                read[i] != 0 && read[i] != number.text[0])
                clean = false;
            else
                read[i] = number.text[0];
        }
        Room.Trace($"Safe {site} note {index} at {paper.transform.position:F4} mask={SafeMask(paper)} " +
            $"eye={eye.position:F4} selected={selected} stable={stable} feet={rat.CharacterController.bounds.min.y:F4} " +
            $"target={feet.y:F4} grounded={rat.CharacterController.isGrounded}");
        Check($"safe {site} note {index} can be read and selected on its surface", clean);
        Snapshot($"safe-note-{site}-{index}");
    }
}
