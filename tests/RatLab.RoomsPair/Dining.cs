using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string DividerName = "RatLab · Dining screen";
    private static bool ScreenCase => _scenario is "screen-1" or "screen-2" or "screen-3" or "screen-4" or "screen-5" or "screen-missing";
    private static int ScreenRoom => _round == 2 ? (_missing ? 3 : _scenario[^1] - '0') : 0;
    private static int ScreenChoice => _round == ComboRounds ? 0 : _round == 1 ? 2 : _round == 2 ? 3 : 1;
    private static bool ScreenActive => ScreenCase && !_missing && ScreenChoice != 0;
    private static int _screenSeed;
    private static float _screenX, _screenCross;
    private static bool _screenWalk;

    // 只读当前 HUD 的真实消息对象，不主动调用 Panel.Notify，不修改计时或得分。
    private static void ObserveDiningHud(string stage)
    {
        var hud = Canvas.GetScreen<GameScreen>();
        if (!hud || !hud.GameMessageParent)
        {
            Log($"DINING_HUD stage={stage} unavailable=True");
            return;
        }
        var matches = hud.GameMessageParent.GetComponentsInChildren<GameMessageElement>(true)
            .Where(m => m && m.MessageText && !string.IsNullOrEmpty(m.MessageText.text) && (m.MessageText.text.Contains("桌间隔断") ||
                m.MessageText.text.Contains("地图未就绪"))).ToArray();
        var visible = matches.Where(m => m.isActiveAndEnabled && m.MessageText.isActiveAndEnabled &&
            m.Timer > 0 && !Canvas.ShowLoadingScreen && Canvas.CurrentScreen == hud).ToArray();
        string texts = string.Join("|", visible.Select(m => m.MessageText.text.Replace('\n', ' ')));
        Log($"DINING_HUD stage={stage} mask={Canvas.ShowLoadingScreen} present={matches.Length} " +
            $"visible={visible.Length} title={texts}");
        if (stage is "start" or "end")
            Log($"DINING_SCORE stage={stage} points={Points()} stars={Game.RestaurantRatingVar.Value} " +
                $"goals={Game.GoalCountVar.Value} rings={_bell.RingTimesVar.Value} result={Game.CurrentGameResult.Value}");
    }

    private static void ConfigureScreen()
    {
        _screenSeed = -1;
        if (_rooms == null)
        {
            Require(!Host && _missing, "screen fallback client has no Rooms");
            Log("SCREEN_CONFIG local=absent");
            return;
        }
        var config = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        if (!config.TryGetEntry<int>("Match", "Screen", out var screen))
            throw new InvalidOperationException("Missing Match/Screen.");
        Require((int)screen.DefaultValue == 0 && (_round != 1 || screen.Value == 0), "dining screen defaults off");
        // 客机保留相反开孔的偏好。关掉隔断时也不能使用本地选择。
        int local = Host ? ScreenChoice : ScreenChoice == 2 ? 3 : 2;
        screen.Value = local;
        Require(screen.Value == local, "screen selection accepted");
        Log($"SCREEN_CONFIG local={screen.Value} default=0");
    }

    private static bool ExpectedScreenSeed(int seed, LevelTheme theme) =>
        seed is >= 0 and < 999984 && (seed & 1) == (int)theme - 1 &&
        (ScreenChoice == 1 || ((seed >> 1) & 1) == ScreenChoice - 2);

    private static void CheckScreenOffer(object sync, LevelTheme theme)
    {
        int offer = ScreenChoice == 0 ? 0 : 9 + ScreenRoom;
        if (offer == 0)
            Require(sync == null, "disabled dining screen has no offer");
        else
        {
            Require(sync != null && (bool)Read(sync, "Offered") && (int)Read(sync, "OfferBytes") == 6 &&
                (byte)Read(sync, "_shortcut") == offer, "restaurant proposal identifies both features");
            _screenSeed = (int)Read(sync, "Seed");
            Require(ExpectedScreenSeed(_screenSeed, theme), "offered screen orientation and season");
        }
        Log($"SCREEN_OFFER code={offer} seed={_screenSeed} bytes={(offer == 0 ? 0 : 6)}");
        Log($"COMBO_OFFER code={offer}");
    }

    private static string CheckScreen()
    {
        var root = GameObject.Find(DividerName);
        var sync = _rooms == null ? null : Rooms("RoomsPlugin", "_sync");
        int seed = -1, built = 0;
        bool east = false;
        Require((bool)root == ScreenActive && LocalControl() && _draws == 0 &&
            (_rooms == null || !(bool)Rooms("BranchRound", "OwnsStations") &&
                (bool)Rooms("BranchRound", "Passage") == (Annex > 0)),
            "screen retains a controlled native round and the expected west annex");
        var cards = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
        var plans = Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true);
        var sink = UnityEngine.Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
        Require(AdvancedEpoch == 0 && Placement == 0 && cards.Length == 5 && cards.Distinct().Count() == 5 &&
            cards.All(goal => (int)goal is not (>= 1001 and <= 1004)) &&
            Game.GetCurrentGoals().SequenceEqual(cards.Take(2)) && plans.Select(p => p.MyGoal).SequenceEqual(cards) &&
            sink.IsSpawned && Vector3.Distance(sink.transform.position, NativeSink) < .012f,
            "native listed cards, active pair and kitchen sink unchanged");
        if (ScreenActive)
        {
            Require(sync != null && (bool)Rooms("BranchRound", "Live") && (bool)Read(sync, "Released") &&
                (int)Read(sync, "OfferBytes") == 6 && (byte)Read(sync, "_shortcut") == ComboCode,
                "dining screen built before release");
            seed = (int)Read(sync, "Seed");
            built = (int)Read(sync, "BuiltCount");
            Require((!Host || seed == _screenSeed) && ExpectedScreenSeed(seed, Game.LevelThemeVar.Value) &&
                built == (Host ? 2 : 1), "screen acknowledgements match the offered map");
            east = (seed & 2) != 0;
            _screenX = east ? 9.80f : 7.70f;
            var meshes = root.GetComponentsInChildren<MeshRenderer>();
            Require(meshes.Length == 5 && root.GetComponentsInChildren<MeshCollider>().Length == 5 &&
                !root.GetComponentInChildren<NetworkObject>(true) && !root.GetComponentInChildren<Interactable>(true) &&
                meshes.All(m => m.enabled && !m.forceRenderingOff && m.TryGetComponent<MeshFilter>(out var f) &&
                    m.TryGetComponent<MeshCollider>(out var c) && c.enabled && !c.isTrigger &&
                    f.sharedMesh && c.sharedMesh == f.sharedMesh), "five visible screen meshes with matching collisions");
        }
        else
            Require(sync == null && (_rooms == null || Rooms("DiningScreen", "_root") == null),
                "no dining screen or offer left on the native map");

        // 两个横坐标、四种高度，分别由南、北两侧发射。忽略身体，保留真实道具阻塞。
        int clear = 0, walls = 0;
        foreach (float x in new[] { 7.70f, 9.80f })
            foreach (float y in new[] { .14f, .26f, .60f, 2.12f })
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector3 dir = Vector3.forward * sign;
                    var from = new Vector3(x, y, 2.39f) - dir * .35f;
                    var hits = Physics.RaycastAll(from, dir, .70f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                        .Where(h => !h.collider.GetComponentInParent<PlayerController>()).ToArray();
                    bool solid = ScreenActive && (y > .35f || Mathf.Abs(x - _screenX) > .01f);
                    if (solid != (hits.Length != 0) || hits.Any(h => h.collider.transform.root.gameObject != root))
                        throw new InvalidOperationException($"Dining ray x={x} y={y} side={sign}: " +
                            string.Join(",", hits.Select(h => h.collider.transform.root.name)));
                    if (solid)
                        walls++;
                    else
                        clear++;
                }
        int blocks = 0;
        if (ScreenActive)
        {
            var cc = Chef.CharacterController;
            foreach (int sign in new[] { -1, 1 })
            {
                Vector3 dir = Vector3.forward * sign;
                var from = new Vector3(_screenX, .02f, 2.39f) - dir * .78f;
                if (Physics.CapsuleCastAll(from + Vector3.up * cc.radius, from + Vector3.up * (cc.height - cc.radius),
                    cc.radius, dir, .80f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(h => h.collider.transform.root.gameObject == root))
                    blocks++;
            }
            Require(blocks == 2 && Physics.RaycastAll(new Vector3(8.75f, 3.30f, 2.39f), Vector3.down, .50f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.root.gameObject == root &&
                Mathf.Abs(h.point.y - 2.981f) < .005f), "screen blocks the chef capsule and has a solid top");
        }
        string shape = $"code={ActualRoom} seed={seed} east={east} theme={(int)Game.LevelThemeVar.Value} clear={clear} walls={walls} chefBlocks={blocks}";
        Log($"SCREEN_SHAPE {shape} built={built}");
        return shape;
    }

    private static IEnumerable<Func<bool>> WalkScreen()
    {
        // 只定位到洞前。沿用两道门测试的原版轴输入，过洞后双端各读一次终点。
        bool east = _screenX > 8;
        var from = new Vector3(_screenX, 0, east ? 2.04f : 1.42f);
        var to = new Vector3(_screenX, 0, east ? 3.16f : 2.68f);
        if (!IsChef)
            Rat.TeleportTo(from + Vector3.up * .125f, Quaternion.identity);
        yield return Until("both see dining entry", () => LocalControl() &&
            FlatDistance(Rat.CharacterController.transform.position, from) < .12f &&
            (IsChef || Rat.CharacterController.isGrounded), 12);
        yield return Gate("screen-start");
        if (!IsChef)
        {
            _comboPath = new[] { from, to };
            _arrived = false;
            _leg = 1;
            _crossings = _samples = 0;
            _walkError = null;
            _walkInput = Vector2.zero;
            _distance = _peak = _screenCross = 0;
            _previous = Rat.CharacterController.bounds.center;
            _low = _high = Rat.CharacterController.bounds.min.y;
            _screenWalk = _driving = true;
            yield return Until("native dining walk", () => !_driving, 12);
            _screenWalk = false;
            if (_walkError != null)
                throw new InvalidOperationException(_walkError);
            Require(_arrived && _crossings == 1 && _samples >= 35 && _distance > 1f &&
                _peak < .16f && _high - _low < .12f, "mouse walked through the dining opening without a position reset");
            Log($"SCREEN_WALK x={Mathf.RoundToInt(_screenCross * 1000)} steps={_samples} " +
                $"distance={Mathf.RoundToInt(_distance * 1000)} peak={Mathf.RoundToInt(_peak * 1000)}");
        }
        yield return Until("both see dining exit", () => LocalControl() &&
            FlatDistance(Rat.CharacterController.transform.position, to) < .12f, 18);
        Log($"SCREEN_EXIT at={Position(Rat.CharacterController.transform.position)}");
        yield return Gate("screen-end");
    }
}
