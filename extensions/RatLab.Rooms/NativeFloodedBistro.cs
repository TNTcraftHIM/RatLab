using System;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅。地面不动，只把本机画面侧倾，再架一张同样角度的斜水面，看上去就是平的水淹进歪着的船。
/// 北头是船头，水最深。每完成一项任务，水往南漫一截。水只是画面，走、跑、跳都是原版。
/// 侧倾见 <see cref="NativeFloodTilt"/>，水面见 <see cref="NativeFloodSurface"/>，水花见 <see cref="NativeFloodSplash"/>，窗外的海见 <see cref="NativeFloodSea"/>。
/// </summary>
internal static class NativeFloodedBistro
{
    internal const int Layout = ShortcutRoute.FloodedLayout;
    internal const string RootName = "RatLab · Flooded bistro";
    internal const string WaterName = "RatLab · Flood water";
    internal const string FoamName = "RatLab · Flood foam";

    // 前厅北墙的 z。水从这里往南变浅。
    internal const float Bow = 8.7f;
    // 东窗油瓶小室的两个地板孔，分别是 floor_hole (6)、(7)。
    internal static readonly Vector3 EastNorthOpening = new(14.5f, 0f, 3.5f);
    internal static readonly Vector3 EastSouthOpening = new(15.5f, 0f, 2.5f);
    // 开局和沉到底时的水边 z、北墙水深（米）。倾角 3 度到 3.7 度，都待试玩。
    // 壁炉在 z = −0.1，沉到底时那里水深 0.17 米，低于 0.23 米高的木柴，火还露在水上。
    private const float StartShore = 2f, EndShore = -2.8f, StartDepth = .35f, EndDepth = .74f;
    // 从开局沉到底要多少秒。四星局每项任务沉三分之一，约 7 秒，待试玩。
    private const float SinkSeconds = 20f;

    private static GameObject _root;
    private static Driver _driver;
    private static float _sunk;
#if RATLAB_TEST_ROOM
    private static float? _tourDepth;
    internal static void ToggleDepth() => _tourDepth = Target < .5f ? 1f : 0f;
#endif

    internal static bool Active => _root && _root.activeSelf;
    /// <summary>沉了多少，0 是开局，1 是最深。</summary>
    internal static float Sunk => _sunk;
    internal static float ShoreAt(float sunk) => Mathf.Lerp(StartShore, EndShore, sunk);
    internal static float SlopeAt(float sunk) => Mathf.Lerp(StartDepth, EndDepth, sunk) / (Bow - ShoreAt(sunk));
    /// <summary>这个位置的水面高度，地面是 0，岸上是负数。</summary>
    internal static float Surface(float z) => (z - ShoreAt(_sunk)) * SlopeAt(_sunk);
    /// <summary>在不在这条船上。鼠窝和决斗、放逐、猜碗的场地都在餐厅东西两侧以外，不歪也没有水。</summary>
    internal static bool Aboard(Vector3 at) => at.x > NativeFloodSurface.West && at.x < NativeFloodSurface.East;
    // Build 27255890 的 BottomFloor 和 kruipruimte_blok 内壁。东窗、北窗、西廊和厨房
    // 都有开局即进水的地板孔。只算当前岸线内的一段，排除埋进地板的水面余边。
    internal static bool FloodedTunnel(Vector3 at)
    {
        if (at.y is < -.5f or > 0f || at.z <= ShoreAt(_sunk))
            return false;
        return at.x is >= 14f and <= 15.8f && at.z is >= 2.211f and <= 3.8f ||
            at.x is >= 8.2f and <= 9.8f && at.z is >= 7.221f and <= 8.151f ||
            at.x is >= -12f and <= -11.2f && at.z is >= -4.889f and <= 2.8f ||
            at.x is >= -1.8f and <= 1.8f && at.z >= -.8f && at.z <= (at.x <= -.2f ? 3.8f : .5f);
    }

    // 地上沿用脚底判定。完全进入有水的鼠道也能洗掉面粉。
    internal static bool InWater(Bounds body) => Active && Aboard(body.center) && body.center.z <= Bow &&
        (body.max.y > 0f ? Surface(body.center.z) > Mathf.Max(0f, body.min.y) : FloodedTunnel(body.center));
    /// <summary>船里的「上」，垂直于水面。</summary>
    internal static Vector3 Up => new Vector3(0f, 1f, -SlopeAt(_sunk)).normalized;

    // 各端都从原版同步的星数算，不发消息。四星局完成三项就沉到底，第四项直接结束。
    private static float Target
    {
        get
        {
#if RATLAB_TEST_ROOM
            if (_tourDepth.HasValue)
                return _tourDepth.Value;
#endif
            var game = GameManager.instance;
            int goals = game.GoalCountVar.Value;
            return goals < 2 ? 0f : Mathf.Clamp01((goals - game.RestaurantRatingVar.Value) / (goals - 1f));
        }
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        Reset();
        _root = new GameObject(RootName);
        try
        {
            _sunk = Target;
            NativeFloodSurface.Build(plan.Roots, _root.transform);
            NativeFloodGlass.Build(plan.Roots);
            NativeFloodTilt.Hang();
            NativeFloodSplash.Build(plan.Roots, _root.transform);
            NativeFloodLight.Build(plan.Roots, _root.transform);
            NativeFloodSea.Build(plan.Roots, _root.transform);
            NativeFloodUnder.Build(_root.transform);
            NativeFloodSudoku.Build(plan.Roots);
            _driver = _root.AddComponent<Driver>();
            Debug.Log($"[RatLab.Rooms] Flooded bistro {Layout} ready. Sunk={_sunk:F2}, shore={ShoreAt(_sunk):F2}, " +
                $"bow={Surface(Bow):F2}m, tilt={Mathf.Atan(SlopeAt(_sunk)) * Mathf.Rad2Deg:F2}deg.");
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        if (!Active)
            return;
        // 实线是开局的水边，虚线是沉到底的水边。虚线碰到房名就断开，按房名当前语言的实际字宽量。
        const float stroke = .24f;
        var names = Array.ConvertAll(plan.Map.GetComponentsInChildren<TextMeshPro>(), name =>
        {
            name.ForceMeshUpdate();
            return name.renderer.bounds;
        });
        for (float x = NativeFloodSurface.West; x < NativeFloodSurface.East; x += 1f)
        {
            float next = Mathf.Min(x + 1f, NativeFloodSurface.East), middle = (x + next) / 2f;
            plan.Line(new Vector3(x, 0f, StartShore), new Vector3(middle, 0f, StartShore + .3f), stroke);
            plan.Line(new Vector3(middle, 0f, StartShore + .3f), new Vector3(next, 0f, StartShore), stroke);
            if (!Array.Exists(names, name => name.min.x < middle && name.max.x > x &&
                name.min.z < EndShore + stroke / 2f && name.max.z > EndShore - stroke / 2f))
                plan.Line(new Vector3(x, 0f, EndShore), new Vector3(middle, 0f, EndShore), stroke);
        }
    }

    internal static void Reset()
    {
        _driver = null;
        NativeFloodSudoku.Reset();
        NativeFloodGlass.Reset();
        NativeFloodUnder.Reset();
        NativeFloodSea.Reset();
        NativeFloodLight.Reset();
        NativeFloodSplash.Reset();
        NativeFloodTilt.Reset();
        NativeFloodSurface.Reset();
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
        _sunk = 0f;
#if RATLAB_TEST_ROOM
        _tourDepth = null;
#endif
    }

    private sealed class Driver : MonoBehaviour
    {
        private void Update()
        {
            if (_driver != this)
                return;
            // 客机先建好场景，星数和开局状态随后才一起到。加载画面还在时直接对上，之后才慢慢涨。
            float step = GameManager.instance.CurrentGameState.Value == GameState.InGame && !GameCanvas.instance.ShowLoadingScreen
                ? Time.deltaTime / SinkSeconds : 1f;
#if RATLAB_TEST_ROOM
            // 直接到水位端点，画面、倾角和水花仍由同一个驱动器更新。
            if (_tourDepth.HasValue)
                step = 1f;
#endif
            float sunk = Mathf.MoveTowards(_sunk, Target, step);
            if (sunk != _sunk)
            {
                _sunk = sunk;
                NativeFloodTilt.Place();
            }
            NativeFloodSurface.Tick(Target);
            NativeFloodGlass.Tick();
            NativeFloodLight.Tick();
            NativeFloodSea.Tick();
        }

        // 原版换语言时会给题号换材质，等 FontSetter 更新后再提交到折射前的画面。
        private void LateUpdate()
        {
            if (_driver == this)
                NativeFloodSudoku.Tick();
        }

        // 中途返厅时场景直接卸掉，不经过 NativeReorder.Reset。
        private void OnDestroy()
        {
            if (_driver == this)
                Reset();
        }
    }
}
