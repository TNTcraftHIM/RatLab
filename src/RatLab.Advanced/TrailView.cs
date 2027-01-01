using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace RatLab.Advanced;

/// <summary>只从本机已有的同步身体取样。每帧向厨师相机提交一张网格，停用后无需逐个收回脚印。</summary>
internal static class TrailView
{
    private struct Print
    {
        public double At;
        public Vector3 Point, Forward, Normal;
        public HuntSource Source;
    }

    private const int VisibleLimit = 256;
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage");
    private static readonly int Props = LayerMask.GetMask("SmellovisionHighlight", "Item", "ItemNoHighlight");
    private static readonly int Scenery = Walls | Props;
    private static Print[] _prints;
    private static HuntSource _aimed;
    internal static RatController Aimed => _aimed.Current ? _aimed.Body : null;
    private static Dictionary<RatController, (Vector3 Last, Vector3 Anchor)> _previous = new(), _current = new();
    private static int _cursor, _count, _lastCount = -1;
    private static double _sampled;
    private static uint _epoch;
    private static ChefController _chef;
    private static Mesh _mesh;
    private static Material _ink;
    private static Texture2D _paws;
    private static readonly Vector3[] Points = new Vector3[VisibleLimit * 4];
    private static readonly Color32[] Colors = new Color32[VisibleLimit * 4];
    private static readonly Vector2[] Uv = new Vector2[VisibleLimit * 4];
    private static readonly int[] Triangles = new int[VisibleLimit * 6];

    public static void Reset()
    {
        _chef = null;
        _epoch = 0;
        _sampled = double.NegativeInfinity;
        _aimed = default;
        if (_count > 0)
            System.Array.Clear(_prints, 0, _count);
        _cursor = _count = 0;
        _lastCount = -1;
        _previous.Clear();
        _current.Clear();
        if (_mesh)
            Object.Destroy(_mesh);
        if (_ink)
            Object.Destroy(_ink);
        if (_paws)
            Object.Destroy(_paws);
        _mesh = null;
        _ink = null;
        _paws = null;
    }

    public static bool Tick(ChefController chef, bool active, float seconds)
    {
        _aimed = default;
        uint epoch = Session.Epoch;
        if (epoch == 0 || !chef || !chef.IsSpawned || !chef.IsOwner || !chef.IsControlled ||
            !chef.CharacterController || !chef.CharacterController.enabled)
        {
            Reset();
            return false;
        }
        double now = Time.unscaledTimeAsDouble;
        if (_epoch != epoch || _chef != chef || now < _sampled)
        {
            Reset();
            _epoch = epoch;
            _chef = chef;
        }
        if (now - _sampled >= 1d / TrailRules.SamplesPerSecond)
            Sample(now);
        var rig = GameCamera.instance;
        return active && _count > 0 && rig && rig.Cam && rig.Cam.isActiveAndEnabled && !rig.InFreeModeOrEndOfGame &&
            Draw(chef.CharacterController, rig.Cam, now, seconds);
    }

    private static bool Eligible(RatController rat)
    {
        if (!rat || !rat.IsSpawned || !rat.IsGroundedVar.Value || rat.ControllingClientIdVar.Value == RatStatus.Parked ||
            Shepherd.IsMole(Plugin.Seat(rat)))
            return false;
        // CurrentBody 依赖房主的在线名单。客机直接核对原版同步的控制者，练习房允许无人陪练。
        return (rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId) &&
            HuntSource.Detectable(rat);
    }

    private static bool Floor(Vector3 foot, out RaycastHit hit) =>
        Physics.Raycast(foot + Vector3.up * .08f, Vector3.down, out hit, .18f, Walls,
            QueryTriggerInteraction.Ignore) && !hit.rigidbody && hit.normal.y > .75f;

    private static bool Ground(CharacterController body, out RaycastHit hit)
    {
        var bounds = body.bounds;
        var foot = bounds.center;
        foot.y = bounds.min.y;
        return Floor(foot, out hit);
    }

    private static bool Connected(Vector3 start, Vector3 end)
    {
        var lift = Vector3.up * .085f;
        if (Blocked(start + lift, end + lift))
            return false;
        int steps = Mathf.CeilToInt(Vector3.Distance(start, end) / .10f);
        for (int i = 1; i < steps; i++)
        {
            var point = Vector3.Lerp(start, end, (float)i / steps);
            if (!Floor(point, out var hit) || Mathf.Abs(hit.point.y - point.y) > .05f)
                return false;
        }
        return true;
    }

    // 在原版厨房，只有布尔返回值的重载会误挡空地上的脚印。取最近命中才能区分空地和实墙。
    private static bool Blocked(Vector3 from, Vector3 to) =>
        Physics.Linecast(from, to, out _, Walls, QueryTriggerInteraction.Ignore);

    private static void Sample(double now)
    {
        _current.Clear();
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!Eligible(rat) || !Ground(rat.CharacterController, out var hit))
                continue;
            var point = hit.point;
            _current[rat] = (point, point);
            if (!_previous.TryGetValue(rat, out var previous))
                continue;
            var move = point - previous.Last;
            if (!TrailRules.Continuous(now - _sampled, move.sqrMagnitude, move.y, rat.SyncedVelocity.Value.sqrMagnitude))
                continue;
            var stride = point - previous.Anchor;
            if (stride.sqrMagnitude < TrailRules.Stride * TrailRules.Stride)
            {
                _current[rat] = (point, previous.Anchor);
                continue;
            }
            if (!Connected(previous.Anchor, point))
                continue;
            _prints ??= new Print[32 * TrailRules.History * TrailRules.SamplesPerSecond];
            _prints[_cursor] = new Print
            {
                At = now,
                Source = new HuntSource(rat),
                Point = point,
                Normal = hit.normal,
                Forward = Vector3.ProjectOnPlane(stride, hit.normal).normalized
            };
            _cursor = (_cursor + 1) % _prints.Length;
            _count = Mathf.Min(_count + 1, _prints.Length);
        }
        // 中途缺席一次就从下一次落地重新量步，鼠洞、跳跃和躲藏前后不会接成一步。
        (_previous, _current) = (_current, _previous);
        _sampled = now;
    }

    private static bool Draw(CharacterController body, Camera camera, double now, float seconds)
    {
        var eye = camera.transform.position;
        int index = _cursor, remaining = _count;

        // 只跳过本帧用不到的印。关押数增加后，回看时长可能重新覆盖这些旧印。
        bool NextNearby(out Vector3 center, out float age)
        {
            while (remaining-- > 0)
            {
                index = index == 0 ? _prints.Length - 1 : index - 1;
                ref readonly var print = ref _prints[index];
                if (!TrailRules.Age(now - print.At, seconds, out age))
                    break;
                center = print.Point + print.Normal * .008f;
                if ((center - eye).sqrMagnitude > 64f)
                    continue;
                return true;
            }
            center = default;
            age = 0;
            return false;
        }

        if (!NextNearby(out var center, out float age))
            return false;
        float nearClip = camera.nearClipPlane, farClip = camera.farClipPlane;
        RaycastHit floor = default;
        bool canTrack = body.isGrounded && !_chef.IsHoldingItem && Ground(body, out floor);
        var velocity = canTrack ? body.velocity : default;
        velocity.y = 0;
        bool selecting = canTrack && !Hunt.Analyzed &&
            !Physics.CheckSphere(eye, .01f, Scenery, QueryTriggerInteraction.Ignore) && !Blocked(body.bounds.center, eye);
        var aim = selecting ? camera.ViewportPointToRay(new Vector3(.5f, .5f, 0)) : default;
        bool following = false;
        float best = float.PositiveInfinity;
        int count = 0;
        do
        {
            ref readonly var print = ref _prints[index];
            var view = camera.WorldToViewportPoint(center);
            if (view.z < nearClip || view.z > farClip ||
                view.x < 0 || view.x > 1 || view.y > 1)
                continue;

            // 平视时，近处的印会滑出画面下沿。仍可顺着它跑，分析则只认本帧实际画出的印。
            bool visible = view.y >= 0;
            var forward = print.Forward;
            var right = Vector3.Cross(print.Normal, forward);
            var delta = print.Point - floor.point;
            bool near = canTrack && !following &&
                TrailRules.Following(Vector3.Dot(delta, forward), Vector3.Dot(delta, right), delta.y,
                    Vector3.Dot(velocity, forward), velocity.sqrMagnitude);
            if ((!visible && !near) || Blocked(eye, center))
                continue;
            bool connected = near && Connected(floor.point, print.Point);
            following |= connected;
            if (!visible)
                continue;

            Stamp(count++, center, forward, right, age);
            if (!selecting || Colors[(count - 1) * 4].a == 0)
                continue;

            // 依次检查新印到旧印。同分保留最新的有效印，走过近印只给提示。
            float score = TrailRules.AnalysisScore(delta.sqrMagnitude, delta.y, AimSquared(aim, center, print.Normal));
            if (score >= best || !print.Source.Current || !HuntSource.Detectable(print.Source.Body) ||
                Physics.Linecast(eye, center, out _, Props, QueryTriggerInteraction.Ignore) ||
                !(near ? connected : Connected(floor.point, print.Point)))
                continue;
            best = score;
            _aimed = print.Source;
        } while (count < VisibleLimit && NextNearby(out center, out age));
        if (count == 0)
            return following;
        if (!_mesh)
            Create();
        bool resize = count != _lastCount;
        if (resize)
            _mesh.Clear();
        _mesh.SetVertices(Points, 0, count * 4);
        _mesh.SetColors(Colors, 0, count * 4);
        if (resize)
        {
            _mesh.SetUVs(0, Uv, 0, count * 4);
            // 倒序提交透明三角形，原路折返时让最新的爪尖盖在旧印上。
            _mesh.SetTriangles(Triangles, Triangles.Length - count * 6, count * 6, 0);
            _lastCount = count;
        }
        else
            _mesh.RecalculateBounds();
        var draw = new RenderParams(_ink)
        {
            camera = camera,
            worldBounds = _mesh.bounds,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = false
        };
        Graphics.RenderMesh(draw, _mesh, 0, Matrix4x4.identity);
        return following;
    }

    private static float AimSquared(Ray ray, Vector3 center, Vector3 normal)
    {
        float toward = Vector3.Dot(ray.direction, normal);
        if (toward >= 0)
            return float.PositiveInfinity;
        float depth = Vector3.Dot(center - ray.origin, normal) / toward;
        return depth >= 0 ? (ray.GetPoint(depth) - center).sqrMagnitude : float.PositiveInfinity;
    }

    private static void Stamp(int index, Vector3 center, Vector3 forward, Vector3 right, float age)
    {
        forward *= TrailRules.HalfLength;
        right *= TrailRules.HalfWidth;
        int v = index * 4;
        Points[v] = center - right - forward;
        Points[v + 1] = center - right + forward;
        Points[v + 2] = center + right + forward;
        Points[v + 3] = center + right - forward;
        // 新印爪尖亮黄、掌根橘红。旧印转为暗紫，在最后四分之一段淡出。
        float alpha = Mathf.Clamp01((1 - age) * 4);
        var heel = Color.Lerp(new Color32(255, 97, 26, 255), new Color32(133, 64, 126, 255), age);
        var toe = Color.Lerp(new Color32(255, 248, 145, 255), new Color32(236, 137, 171, 255), age);
        toe.a = heel.a = alpha;
        Colors[v] = Colors[v + 3] = heel;
        Colors[v + 1] = Colors[v + 2] = toe;
    }

    private static void Create()
    {
        // 两只错步的小爪共用一个纹理，四趾向前微张。暗边让浅色地板上也能辨认轮廓。
        const int size = 128;
        var pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            float u = (i % size + .5f) * 2 / size - 1;
            float y = (i / size + .5f) * 2 / size - 1 - Mathf.Sign(u) * .28f;
            float x = Mathf.Abs(Mathf.Abs(u) - .44f - y * .13f);
            float pad = Oval(x, y + .18f, .25f, .24f);
            float inner = Oval(x - .095f, y - .24f, .074f, .165f);
            float outer = Oval(x - .27f, y - .105f, .067f, .12f);
            float edge = Mathf.Min(pad, Mathf.Min(inner, outer));
            float light = Mathf.Lerp(1, .14f, Mathf.InverseLerp(.72f, 1.05f, edge));
            pixels[i] = new Color(light, light, light, Mathf.InverseLerp(1.65f, 1.2f, edge));
        }
        _paws = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        _paws.SetPixels32(pixels);
        _paws.Apply(true, true);
        _ink = new Material(Graphic.defaultGraphicMaterial) { mainTexture = _paws };
        _mesh = new Mesh { name = "RatLab · 鼠迹" };
        _mesh.MarkDynamic();
        _lastCount = -1;
        for (int i = 0; i < VisibleLimit; i++)
        {
            int v = i * 4, t = (VisibleLimit - i - 1) * 6;
            Uv[v] = Vector2.zero;
            Uv[v + 1] = Vector2.up;
            Uv[v + 2] = Vector2.one;
            Uv[v + 3] = Vector2.right;
            Triangles[t] = Triangles[t + 3] = v;
            Triangles[t + 1] = v + 1;
            Triangles[t + 2] = Triangles[t + 4] = v + 2;
            Triangles[t + 5] = v + 3;
        }
    }

    private static float Oval(float x, float y, float rx, float ry) =>
        x * x / (rx * rx) + y * y / (ry * ry);
}
