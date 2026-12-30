using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 读取同一张最终画布，不能只查 RawImage 挂上了纹理。三列避开上方的鼠标记和下方键帽。
    private static void GamblePicture(string shot, Transform screen)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return;
        var table = screen.Find("RatLab Gamble/Panel/Table") as RectTransform;
        if (!table || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            Check(shot + " needs a visible table and graphics device", false);
            return;
        }
        const int width = 960, height = 540;
        var pixels = Snapshot(shot, true, width, height);
        var canvas = (RectTransform)GameCanvas.instance.MyCanvas.transform;
        var corners = new Vector3[4];
        table.GetWorldCorners(corners);
        var lo = Rect.PointToNormalized(canvas.rect, canvas.InverseTransformPoint(corners[0]));
        var hi = Rect.PointToNormalized(canvas.rect, canvas.InverseTransformPoint(corners[2]));
        int Light(float u, float v)
        {
            int x = Mathf.Clamp((int)(Mathf.Lerp(lo.x, hi.x, u) * width), 0, width - 1);
            int y = Mathf.Clamp((int)(Mathf.Lerp(lo.y, hi.y, v) * height), 0, height - 1);
            var pixel = pixels[y * width + x];
            return (pixel.r + 2 * pixel.g + pixel.b) / 4;
        }

        // 碗宽约占桌面 21%。中段多行都应有两条清楚的侧边，碗身内部还应有明暗变化。
        // 只比较内外亮度会让一片过曝的纯色轮廓通过。去掉两端各一成样点，排除零星高光或噪点。
        var body = new int[11 * 9];
        for (int i = 0; i < 3; i++)
        {
            float center = (i + .5f) / 3;
            int rows = 0;
            for (int row = 0; row < 11; row++)
            {
                float v = .42f + row * .02f;
                int sum = 0;
                for (int j = 0; j < 9; j++)
                {
                    int value = Light(center + (j - 4) * .01f, v);
                    body[row * 9 + j] = value;
                    sum += value;
                }
                int middle = sum / 9;
                bool Edge(float sign)
                {
                    if (Mathf.Abs(middle - Light(center + sign * .14f, v)) < 28)
                        return false;
                    int last = Light(center + sign * .04f, v);
                    for (int j = 5; j <= 13; j++)
                    {
                        int next = Light(center + sign * j * .01f, v);
                        if (Mathf.Abs(next - last) >= 18)
                            return true;
                        last = next;
                    }
                    return false;
                }
                if (Edge(-1) && Edge(1))
                    rows++;
            }
            System.Array.Sort(body);
            int spread = body[89] - body[9];
            Check($"{shot} bowl {i + 1} has two edges and shading, rows={rows}/11 light={body[9]}..{body[89]}",
                rows >= 8 && spread >= 8);
        }
    }

    private static IEnumerator CheckGamble()
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>().transform;
        var copy = new TextTable(typeof(GambleView), "gamble");
        var item = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.isActiveAndEnabled && p.HoldableByChef && p.HoldableByRat &&
                p.ItemId == "cheese" && !p.HeldBy && p.LastHeldBy is null && p.TryGetComponent<Rigidbody>(out _))
            .OrderBy(p => p.HoldRadius).FirstOrDefault();
        Check("gamble starts in an isolated restaurant with an unused piece of cheese", Room.LegacyChecks &&
            Room.Silent && Isolation.LocalProfile && Round.Active && game.InTestModeVar.Value && item &&
            game.CurrentLevel.Id == LevelId.Restaurant && !ReorderLab.Requested);
        if (_failed != 0)
            yield break;
        var home = new Pose(item.transform.position, item.transform.rotation);
        var previous = Session.Style;
        var move = DrillInput.Move;
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        double Now() => game.NetworkManager.ServerTime.Time;
        Vector3 Flat(PlayerController player) => LayoutDrills.Flat(player.CharacterController.bounds.center);
        bool Controlled(PlayerController actor) => game.GetControlledPlayerController() == actor &&
            actor.IsControlled && actor.CanControlCharacter() && !Gamble.Contains(actor);
        bool Captured() => chef.HeldRat == rat && rat.IsHeldByChef &&
            rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef;

        // 比较收件人实际看到的通知、文字和三个键帽。真碗只从 T 切到的鼠席位取得。
        bool Hand(GambleSide side, uint turn, double until)
        {
            var state = GambleView.State;
            bool cook = side == GambleSide.Chef;
            PlayerController actor = cook ? chef : rat;
            var panel = screen.Find("RatLab Gamble/Panel");
            if (!panel || !GambleView.Active || !GambleView.Visible || !state.Valid || state.Side != side ||
                state.Result != GambleResult.Pending || state.Choice != 0 || state.Turn != turn || state.Until != until ||
                state.Actor != actor.NetworkObjectId || !actor.IsControlled || actor.CanControlCharacter())
                return false;
            var title = panel.Find("Title")?.GetComponent<TextMeshProUGUI>();
            var table = panel.Find("Table")?.GetComponent<RawImage>();
            var secret = panel.Find("Secret");
            if (!title || !title.isActiveAndEnabled || title.isTextTruncated || !table ||
                (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null &&
                    (!table.isActiveAndEnabled || !table.texture)))
                return false;
            for (int i = 1; i <= 3; i++)
            {
                var row = panel.Find("Bowl " + i);
                var paper = row ? row.Find("Keycap/Paper")?.GetComponent<Image>() : null;
                if (!paper || !paper.isActiveAndEnabled || paper.color != (!cook && state.Bowl == i ? HudArt.Gold : HudArt.Milk))
                    return false;
            }
            if (cook)
                return state.Bowl == 0 && !secret && title.text == copy["chef"];
            var mine = panel.Find("Bowl " + state.Bowl);
            return secret && secret.gameObject.activeInHierarchy && mine &&
                Mathf.Abs(secret.localPosition.x - mine.localPosition.x) < .1f &&
                title.text == copy.Format("rat", state.Bowl);
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            Room.StartHunters(ChefStyle.Gambler);
            foreach (var expected in new[] { GambleResult.Timeout, GambleResult.Hit, GambleResult.Miss })
            {
                if (expected != GambleResult.Timeout)
                    Room.Retry();
                yield return Delay(.6f);
                bool timeout = expected == GambleResult.Timeout;
                bool hit = expected == GambleResult.Hit;
                Check($"gamble {expected} opens with a fresh chef and one local opponent", Room.GamblerLesson &&
                    Room.SeparateSeats && Controlled(chef) && !chef.IsHoldingItem && Gamble.Idle && !GambleView.Visible &&
                    Jobs.State(chef) is { Style: ChefStyle.Gambler, Wait: 0 } &&
                    Round.ControlledPlayer(Plugin.Seat(rat)) == rat && Plugin.Seat(rat) != Plugin.Seat(chef) &&
                    Exercises.CanStageGamble && !Exercises.CanSwitchGambleView);
                if (_failed != 0)
                    yield break;
                if (timeout)
                {
                    Snapshot("gamble-ready");
                    yield return null;
                }
                if (expected == GambleResult.Miss)
                {
                    // 只用原生拾放摆出双方持物的起手。厨师不应被强制放手，鼠仅在开局成功时松口。
                    item.StartInteract(chef);
                    yield return Delay(.2f);
                    Check("gamble refuses a full hand without dropping it or spending cooldown",
                        PropPickup.Held(chef, item) && !HunterShift() && !Room.TryChefSkill() &&
                        PropPickup.Held(chef, item) && Gamble.Idle && Jobs.State(chef).Wait == 0);
                    if (_failed != 0)
                        yield break;
                    Room.Assist(Key.G);
                    item.StartInteract(rat);
                    yield return Delay(.3f);
                    Check("gamble target holds the original item before the challenge", PropPickup.Held(rat, item) &&
                        item.LastHeldBy == rat && !chef.IsHoldingItem);
                }
                if (_failed != 0)
                    yield break;
                var mouseStart = Flat(rat);
                var cookStart = Flat(chef);
                var heldAt = item.transform.position;
                double began = Now();
                bool started = HunterShift(out bool pressed);
                var opening = GambleView.State;
                uint turn = opening.Turn;
                var state = Jobs.State(chef);
                Check($"gamble {expected} sprint opens one timed hand", pressed && started && opening.Valid &&
                    System.Math.Abs(opening.Until - began - Tuning.Current.GambleSeconds) < .05 &&
                    state.Cooldown == Tuning.Current.GambleCooldown && state.Wait > state.Cooldown - .1f &&
                    Gamble.Contains(chef) && Gamble.Contains(rat) && Exercises.Mice.Skip(1).All(r => !Gamble.Contains(r)) &&
                    !Exercises.CanStageGamble && Exercises.CanSwitchGambleView && !Room.TryChefSkill());
                if (expected == GambleResult.Miss)
                    Check("gamble releases that item once at the mouse's position", !item.HeldBy && !rat.HeldObject &&
                        item.LastHeldBy == rat && Vector3.Distance(item.transform.position, heldAt) < .02f);
                if (_failed != 0)
                    yield break;

                DrillInput.Move = Vector2.up;
                yield return Delay(.18f);
                Check($"gamble {expected} chef sees three equal choices and no answer",
                    Hand(GambleSide.Chef, turn, opening.Until) && chef.PossibleInteractables.Count == 0);
                if (timeout)
                    GamblePicture("gamble-chef", screen);
                Room.Assist(Key.T);
                yield return Delay(.18f);
                Check($"gamble {expected} T shows only the rat its own bowl",
                    Hand(GambleSide.Rat, turn, opening.Until) && rat.PossibleInteractables.Count == 0);
                if (timeout)
                    GamblePicture("gamble-rat", screen);
                if (_failed != 0)
                    yield break;
                byte answer = GambleView.State.Bowl;
                byte wrong = (byte)(answer % 3 + 1);
                yield return HubKey(Key.Digit1);
                Check($"gamble {expected} rat input cannot choose, both actors stay put", !Gamble.Idle &&
                    !Gamble.Choose(Plugin.Seat(rat), turn, answer) && !Room.TryChefSkill() &&
                    Vector3.Distance(Flat(chef), cookStart) < .05f && Vector3.Distance(Flat(rat), mouseStart) < .05f);
                DrillInput.Move = Vector2.zero;
                if (_failed != 0)
                    yield break;

                byte pick = timeout ? (byte)0 : hit ? answer : wrong;
                if (timeout)
                {
                    float limit = Time.realtimeSinceStartup + Tuning.Current.GambleSeconds + 2;
                    while (!Gamble.Idle && Time.realtimeSinceStartup < limit)
                        yield return null;
                }
                else
                {
                    Room.Assist(Key.T);
                    yield return Delay(.18f);
                    Check($"gamble {expected} returning to chef hides the rat marker without a redraw",
                        Hand(GambleSide.Chef, turn, opening.Until) && !Gamble.Choose(chef.OwnerClientId, turn + 1, answer));
                    if (hit)
                    {
                        GamblePicture("gamble-return-chef", screen);
                        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.Digit1, Key.Digit2));
                        yield return null;
                        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                        yield return null;
                        Check("gamble ignores two different choices in one frame", Hand(GambleSide.Chef, turn, opening.Until));
                    }
                    if (_failed != 0)
                        yield break;
                    var keys = hit ? new[] { Key.Digit1, Key.Digit2, Key.Digit3 } : new[] { Key.A, Key.S, Key.D };
                    yield return HubKey(keys[pick - 1]);
                }
                yield return null;
                var result = GambleView.State;
                var message = screen.Find("RatLab Gamble Result/Message")?.GetComponent<TextMeshProUGUI>();
                string title = timeout ? copy.Format("rat.timeout", answer) :
                    hit ? copy.Format("chef.hit", answer) : copy.Format("chef.miss", pick, answer);
                Room.Trace($"Gamble {expected} turn={turn} result={result.Result} side={result.Side} " +
                    $"choice={result.Choice} answer={result.Bowl} elapsed={Now() - began:F3} wait={Jobs.State(chef).Wait:F3}");
                Check($"gamble {expected} resolves once with the correct private result", Gamble.Idle && !GambleView.Active &&
                    !GambleView.Visible && result.Valid && result.Turn == turn && result.Result == expected &&
                    result.Side == (timeout ? GambleSide.Rat : GambleSide.Chef) && result.Bowl == answer &&
                    result.Choice == pick && (!timeout || Now() >= opening.Until) &&
                    message && message.isActiveAndEnabled && message.text == title && !message.isTextTruncated);
                Check($"gamble {expected} releases control immediately and rejects a repeated answer",
                    Controlled(timeout ? rat : chef) && !Gamble.Choose(chef.OwnerClientId, turn, hit ? wrong : answer) &&
                    (hit ? Captured() : !chef.IsHoldingItem && !rat.IsHeldByChef && !rat.IsInCage()) &&
                    !rat.HeldObject && !item.HeldBy && System.Math.Abs(Jobs.State(chef).Wait + Now() - began -
                        Tuning.Current.GambleCooldown) < .1);
                if (_failed != 0)
                    yield break;
                Snapshot("gamble-" + expected.ToString().ToLowerInvariant());
                PlayerController player = timeout ? rat : chef;
                var start = Flat(player);
                DrillInput.Move = Vector2.right;
                yield return Delay(.16f);
                DrillInput.Move = Vector2.zero;
                Check($"gamble {expected} restores real movement", Vector3.Distance(start, Flat(player)) > .04f);
                if (timeout)
                    Room.Assist(Key.T);
                if (hit)
                    Room.Assist(Key.G);
                yield return Delay(.2f);
                Check($"gamble {expected} returns an empty-handed chef still on cooldown", Controlled(chef) &&
                    !chef.IsHoldingItem && !rat.IsHeldByChef && !HunterShift() && !Room.TryChefSkill() &&
                    Jobs.State(chef).Wait > 0 && Gamble.Idle);
                if (_failed != 0)
                    yield break;
            }

            Room.Retry();
            yield return Delay(.45f);
            Check("gamble retry can start another hand", HunterShift());
            Room.Assist(Key.T);
            yield return Delay(.15f);
            Check("gamble leaves from an active rat view", GambleView.Visible && rat.IsControlled);
        }
        finally
        {
            DrillInput.Move = move;
            DrillInput.PressSprint = false;
            Session.Style = previous;
            Room.Select(Course.Sprint);
            if (item && item.IsSpawned && !item.HeldBy && (item.LastHeldBy == rat || item.LastHeldBy == chef))
            {
                item.LastHeldBy = null;
                Restaurant.MoveUnused(item, home);
            }
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
        yield return Delay(.35f);
        Check("leaving gamble clears both private views and restores the practice rat", Gamble.Idle &&
            !GambleView.Active && !GambleView.Visible && GambleView.State.Turn == 0 && Controlled(rat) &&
            !screen.Find("RatLab Gamble Result") && !chef.IsHoldingItem && !rat.IsHeldByChef);
    }
}
