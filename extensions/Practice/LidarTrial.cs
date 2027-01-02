#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Practice;

/// <summary>
/// 全黑餐厅。镜头只画光点，世界要自己扫出来。启动参数 -ratlab-lidar，操作照 Garry's Mod 的 LIDAR：左键细扫，右键整屏扫一遍，滚轮调粗细。
/// 墙和家具的光点一直留着。会动的只留下扫到那一刻的样子，几秒后淡掉，所以看见的永远是刚才。
/// 按 K 换成一二三木头人：全店隔几秒亮一下，亮着的时候厨师动不了。
/// 只帮老鼠：队友扫到的自己也看得见，厨师往哪边看也看得见。光点只在本机画，不改场景，也不联网。
/// </summary>
[DefaultExecutionOrder(20000)]
internal sealed class LidarTrial : MonoBehaviour
{
    internal static readonly bool Asked = Room.HasArg("-ratlab-lidar");
    private static readonly TextTable Copy = new(typeof(LidarTrial), "lidar-trial");
    internal static LidarTrial It { get; private set; }

    // 手感都在这几个数里，待试玩。
    private const float Range = 14f;                                   // 米
    private const float RaysPerSecond = 9000f;                         // 细扫
    private const float NarrowCone = 4f, WideCone = 28f;               // 半角，滚轮在两头之间调
    private const float SweepRays = 50000f, SweepSeconds = 1.3f, SweepRest = 4f;
    private const float Feel = 1.6f, FeelRays = 14000f;                // 老鼠的胡须：身边几米自己显出来，每走一米打多少条
    private const float FriendRest = 7f;                               // 陪练不会自己扫，这里替它们每隔几秒扫一圈
    private const float Memory = 4f, BodyInterval = .2f;               // 会动的留几秒，几秒补一张
    // 木头人：黑三秒亮两秒，厨师走速 3 米，平均下来每秒 1.8 米，只比老鼠冲刺的 1.68 快一点。
    private const float Dark = 3f, Lit = 2f, FlashRays = 90000f, FlashSeconds = .5f;
    private const float LitGlow = 1.8f, DarkGlow = .3f;                // 木头人亮和黑的时候，光点各是平时的几倍亮
    private const float TickGap = .07f;                                // 扫描声隔几秒响一下
    private const int WorldDots = 100000;                              // 每种颜色最多留多少，满了先换掉最早的
    private const float FlatGlow = .3f;                                // 地板和天花板的点暗一些，墙和家具才看得出形状
    private const int BodyDots = 800, EyeDots = 60;                    // 一张人影多少点。眼睛另算，扫到衣角也会亮起两只眼
    private const float WorldDot = .0018f, BodyDot = .0032f;           // 光点占画面高度的几分之几。人身上的粗一些，从墙上的点里跳出来
    private const int Layer = 1;                                       // 原版的 TransparentFX，只有光点用

    private static readonly Color[] Ramp =
    {
        new(1f, 1f, .92f), new(.72f, 1f, .86f), new(.35f, .95f, .95f), new(.25f, .62f, 1f), new(.3f, .38f, 1f), new(.38f, .26f, .9f)
    };
    private static readonly Color Usable = new(1f, .8f, .2f), Foe = new(1f, 0, .02f), Friend = new(.2f, 1f, .55f), Eye = new(1f, .95f, .8f);
    // 人和鼠的碰撞体单独占两层，胶囊比身体胖一圈，射线都从中穿过去。人有多大由黑影挡。
    private static readonly int Scenery = Physics.DefaultRaycastLayers & ~LayerMask.GetMask("Rat", "Chef");

    private readonly Dictionary<Collider, bool> _usable = new();
    private readonly Cloud[] _world = new Cloud[Ramp.Length * 2 + 1];  // 六档远近，再分立面和平面，最后一种是能用的东西
    private readonly Dictionary<PlayerController, float> _seen = new();
    private readonly Dictionary<PlayerController, Shade> _shades = new();
    private readonly List<Vector3> _points = new();
    private readonly Dictionary<Mesh, int[]> _orders = new();
    private readonly List<(Vector3 A, Vector3 B, Vector3 C, float Sum)> _flesh = new(), _gaze = new();
    private Material _black, _foe, _friend, _eyes;
    private Volume _dark;
    private Cloud _beam, _watch;
    private HDAdditionalCameraData _camera;
    private HDAdditionalCameraData.ClearColorMode _clear;
    private Color _background;
    private float _cone = 15f, _owed, _friendOwed, _line = -1f, _rested, _tick, _friends;
    private int _dot;
    private float _odds, _felt;
    private Vector3 _last;
    private static bool _hunt;
    private bool _statues, _lit;
    private float _turn;
    internal bool On { get; private set; } = true;
    internal int Dots => _world.Sum(cloud => cloud.Count);

    /// <summary>借救援课的笼子。你从大厅东北角出发，厨师换成原版单人合作里的机器厨师，会自己找鼠。</summary>
    internal static void Stage(bool hunt)
    {
        _hunt = hunt;
        It.Forget();
        if (It._dark)
            foreach (var cloud in It._world)
                cloud.Clear();
        if (!hunt)
            return;
        // 大厅东北角，一眼能扫到柱子和房梁，远处就是厨房。
        Exercises.Mice[0].TeleportTo(new Vector3(13f, .125f, 3.5f), Quaternion.Euler(-9f, -150f, 0));
        GameCamera.instance.HardsetPosition();
    }

    internal static string Title => Copy["title"];

    internal static (string Goal, string Hint, string Extra) Lesson()
    {
        float rest = It._rested - Time.time;
        if (It._statues && It.On && !Exercises.Chef.IsControlled && !Exercises.Door.IsOpenVar.Value && !Exercises.Mice[0].IsInCage())
            return (Copy[It._lit ? "lit" : "dark"], Copy.Format("turn", Mathf.CeilToInt(Mathf.Max(0, It._turn - Time.time))), Copy["keys"]);
        return (Copy[Exercises.Chef.IsControlled ? "chef" : Exercises.Door.IsOpenVar.Value ? "done" : Exercises.Mice[0].IsInCage() ? "caught" : "goal"],
            rest > 0 ? Copy.Format("rest", Mathf.CeilToInt(rest)) : Copy["scan"], Copy["keys"]);
    }

    /// <summary>换边。刚才扫到的人一起忘掉，不然会从自己身体里往外看。</summary>
    internal static void SwitchSide()
    {
        Exercises.SwitchSide();
        It.Forget();
    }

    private void Forget()
    {
        if (!_dark)
            return;
        foreach (var shade in _shades.Values)
            shade.Begin();
    }

    private void Awake() => It = this;

    private void Update()
    {
        var chef = Exercises.Chef;
        if (!Room.Ready || !chef || Keyboard.current == null || Mouse.current == null)
            return;
        if (!_dark)
            Open();
        chef.IsBotVar.Value = _hunt && !chef.IsControlled;
        if (Keyboard.current.lKey.wasPressedThisFrame)
            Show(!On);
        if (Keyboard.current.kKey.wasPressedThisFrame)
            Turns(!_statues);
        Pulse(chef);
        _beam.Clear();
        _watch.Clear();
        foreach (var shade in _shades.Values)
            shade.Show(On);
        var me = GameManager.instance.GetControlledPlayerController();
        if (!On || !me || PracticeHub.Open)
            return;
        // 看不见自己的身体，第三人称只会让镜头飘在半空。
        if (me is RatController rat)
        {
            rat.InFirstPersonVar.Value = true;
            Whisker(GameCamera.instance.transform);
            Share(rat);
            Watch(chef, GameCamera.instance.transform.position);
        }
        var input = InputController.instance;
        _cone = Mathf.Clamp(_cone * (1f + Mathf.Clamp(Mouse.current.scroll.ReadValue().y, -1f, 1f) * .15f), NarrowCone, WideCone);
        if (_line < 0 && Time.time >= _rested && !me.HeldObject && input.GetMouseButtonPressed(1))
        {
            _line = 0;
            Play("event:/Interactions/CableZap/Success");
        }
        if (_line >= 0)
            Sweep(me, GameCamera.instance.Cam);
        else if (!me.HeldObject && input.GetMouseButtonDown(0))
            Scan(me, GameCamera.instance.Cam.transform);
        else
            return;
        if (Time.time < _tick)
            return;
        _tick = Time.time + TickGap;
        Play("event:/UI/Slider");
    }

    private void Turns(bool statues)
    {
        _statues = statues;
        (_lit, _turn) = (false, Time.time + Dark);
    }

    // 到点就翻面。亮着时机器厨师整个停住，脑子、脚步和伸手都停，黑了接着做刚才的事。
    private void Pulse(ChefController chef)
    {
        bool playing = _statues && On && !chef.IsControlled;
        if (playing && Time.time >= _turn)
        {
            _lit = !_lit;
            _turn = Time.time + (_lit ? Lit : Dark);
            Play(_lit ? "event:/Interactions/LightSwitch/LightSwitch_On" : "event:/Interactions/LightSwitch/LightSwitch_Off");
        }
        bool still = playing && _lit;
        if (chef.Bot.enabled == still)
        {
            chef.Bot.enabled = !still;
            var feet = chef.Bot.NavAgent;
            if (feet.isActiveAndEnabled && feet.isOnNavMesh)
            {
                feet.isStopped = still;
                feet.velocity = Vector3.zero;
            }
        }
        if (!still || GameManager.instance.GetControlledPlayerController() is not RatController me)
            return;
        // 灯一亮，从自己眼前往四面八方打一遍，看得见的人一直跟着画。
        var eye = GameCamera.instance.Cam.transform;
        if (_turn - Time.time > Lit - FlashSeconds)
            for (int i = Owe(ref _owed, FlashRays * Time.deltaTime / FlashSeconds); i > 0; i--)
                Cast(eye.position, UnityEngine.Random.onUnitSphere);
        foreach (var body in Bodies(me))
            if ((!_seen.TryGetValue(body, out float last) || Time.time - last >= BodyInterval) && Vector3.Distance(Extent(body).Center, eye.position) < Range)
                Snapshot(me, body, eye, 180f);
    }

    private static void Play(string sound) =>
        FMODUnity.RuntimeManager.PathToEventReference(sound).Play(GameCamera.instance.transform.position);

    // 原版每帧按身份重设镜头能看见的层，等它设完再收窄。
    private void LateUpdate()
    {
        if (!_dark || !Room.Ready)
            return;
        var cam = GameCamera.instance.Cam;
        if (On)
            cam.cullingMask = 1 << Layer;
        float glow = !_statues || Exercises.Chef.IsControlled ? 1f : _lit ? LitGlow : DarkGlow;
        foreach (var cloud in _world)
            cloud.Glow(glow);
        foreach (var cloud in _world.Append(_beam).Append(_watch))
            cloud.Draw(cam, On);
    }

    // 光点都放在餐厅场景里，换图时跟着一起没了，_dark 也一样。回来后从头再建，顺手收掉上一间留在显卡里的。
    private void Open()
    {
        foreach (var cloud in _world.Append(_beam).Append(_watch))
            cloud?.Dispose();
        _shades.Clear();
        _usable.Clear();
        _seen.Clear();
        for (int i = 0; i < Ramp.Length; i++)
        {
            var tint = Ramp[i] * (1.9f - i * .16f);
            (_world[i], _world[i + Ramp.Length]) = (new Cloud(Ink(tint)), new Cloud(Ink(tint * FlatGlow)));
        }
        _world[^1] = new Cloud(Ink(Usable * 1.6f));
        (_foe, _friend, _eyes, _black) = (Ink(Foe), Ink(Friend * 1.4f), Ink(Eye * 6f), Ink(Color.black));
        // 镜头不画人，原版就不再更新他们的动作，扫出来会是僵住的姿势。
        foreach (var body in GameManager.instance.RatControllers.Cast<PlayerController>().Concat(GameManager.instance.ChefControllers))
            foreach (var motion in body.GetComponentsInChildren<Animator>(true))
                motion.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        (_beam, _watch) = (new Cloud(Ink(Ramp[1] * .3f), MeshTopology.Lines), new Cloud(Ink(Foe), MeshTopology.Lines));
        var camera = GameCamera.instance.Cam.GetComponent<HDAdditionalCameraData>();
        if (_camera != camera)
            (_camera, _clear, _background) = (camera, camera.clearColorMode, camera.backgroundColorHDR);
        // 灯还亮着，雾里的光柱会露出位置，所以连雾一起关。
        _dark = new GameObject("RatLab · Lidar dark").AddComponent<Volume>();
        _dark.isGlobal = true;
        _dark.priority = 1000;
        _dark.profile = ScriptableObject.CreateInstance<VolumeProfile>();
        _dark.profile.Add<Fog>().enabled.Override(false);
        var glow = _dark.profile.Add<Bloom>();
        glow.threshold.Override(0);
        glow.intensity.Override(.16f);
        Show(On);
    }

    private void Show(bool on)
    {
        On = on;
        _dark.enabled = on;
        _camera.clearColorMode = on ? HDAdditionalCameraData.ClearColorMode.Color : _clear;
        _camera.backgroundColorHDR = on ? Color.black : _background;
    }

    // 灯还亮着，用原版弹道那种不受光的材质，光点才不会被照花，黑影也不反光。
    private static Material Ink(Color color)
    {
        var ink = new Material(Shader.Find("HDRP/Unlit")) { hideFlags = HideFlags.DontSave };
        ink.SetColor("_UnlitColor", color);
        return ink;
    }

    // 人身上的点。几秒里越缩越小，直到看不见。
    private static ParticleSystem Glitter(Material ink)
    {
        var dots = new GameObject("RatLab · Lidar body") { layer = Layer }.AddComponent<ParticleSystem>();
        var main = dots.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.maxParticles = BodyDots;
        main.startSpeed = 0;
        main.startSize = .03f;
        main.startLifetime = Memory;
        var emission = dots.emission;
        emission.enabled = false;
        var shape = dots.shape;
        shape.enabled = false;
        var size = dots.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
        var drawn = dots.GetComponent<ParticleSystemRenderer>();
        drawn.sharedMaterial = ink;
        drawn.shadowCastingMode = ShadowCastingMode.Off;
        drawn.maxParticleSize = BodyDot;
        return dots;
    }

    // 这一帧该打多少条。零头留到下一帧，快机器和慢机器扫得一样快。
    private static int Owe(ref float owed, float rays)
    {
        owed += rays;
        int whole = (int)owed;
        owed -= whole;
        return whole;
    }

    // 自己的扫描每帧随手挑二十来条画成激光。
    private int Mine(float rays)
    {
        int whole = Owe(ref _owed, rays);
        _odds = 24f / whole;
        return whole;
    }

    private void Scan(PlayerController me, Transform eye)
    {
        float reach = Mathf.Tan(_cone * Mathf.Deg2Rad);
        for (int i = Mine(RaysPerSecond * Time.deltaTime); i > 0; i--)
        {
            // 圆里均匀撒，边缘和中间一样密。
            var spot = UnityEngine.Random.insideUnitCircle * reach;
            Draw(eye, eye.rotation * new Vector3(spot.x, spot.y, 1f).normalized);
        }
        foreach (var body in Bodies(me))
        {
            var (center, size) = Extent(body);
            var to = center - eye.position;
            if ((!_seen.TryGetValue(body, out float last) || Time.time - last >= BodyInterval) && to.magnitude < Range &&
                Vector3.Angle(eye.forward, to) < _cone + Mathf.Atan2(size, to.magnitude) * Mathf.Rad2Deg)
                Snapshot(me, body, eye, _cone);
        }
    }

    // 一条线从上扫到下。横竖按黄金比例错开，密度均匀，再抖一点，不排成布纹。
    private void Sweep(PlayerController me, Camera cam)
    {
        float from = _line;
        _line = Mathf.Min(1f, _line + Time.deltaTime / SweepSeconds);
        for (int i = Mine(SweepRays * (_line - from)); i > 0; i--)
        {
            _dot++;
            float across = (float)(_dot * .7548776662 % 1) + UnityEngine.Random.value * .006f, down = Mathf.Lerp(from, _line, (float)(_dot * .5698402910 % 1));
            Draw(cam.transform, cam.ViewportPointToRay(new Vector3(across, 1f - down)).direction);
        }
        foreach (var body in Bodies(me))
        {
            var spot = cam.WorldToViewportPoint(Extent(body).Center);
            if (spot.z > 0 && spot.z < Range && spot.x > -.1f && spot.x < 1.1f && 1f - spot.y >= from && 1f - spot.y < _line)
                Snapshot(me, body, cam.transform, 60f);
        }
        if (_line >= 1f)
            (_line, _rested) = (-1f, Time.time + SweepRest);
    }

    // 贴着墙走时来不及扫，胡须替它探路。只往前面和两边打，高低正好照到墙脚和桌腿。站着不动不打，免得同一处越堆越亮。
    private void Whisker(Transform eye)
    {
        float moved = Mathf.Min(.5f, Vector3.Distance(eye.position, _last));
        _last = eye.position;
        for (int i = Owe(ref _felt, FeelRays * moved); i > 0; i--)
            Cast(eye.position, Quaternion.Euler(UnityEngine.Random.Range(-35f, 20f), eye.eulerAngles.y + UnityEngine.Random.Range(-100f, 100f), 0) * Vector3.forward, Feel);
    }

    // 老鼠扫到的全队都看得见。轮到陪练时，从它那里由上往下扫一整圈，隔着墙也看得到那边亮起来。
    private void Share(RatController me)
    {
        float since = Time.time - _friends;
        if (since > FriendRest)
            (_friends, since) = (Time.time, 0);
        if (since > SweepSeconds)
            return;
        bool caged = false;
        foreach (var mate in Exercises.Mice)
        {
            // 同在笼里的看到的都一样，只派一只扫。
            if (mate == me || mate.IsStunnedOrDead() || mate.EnteredObject || caged && mate.IsInCage())
                continue;
            caged |= mate.IsInCage();
            var from = mate.FirstPersonCameraPosition.position;
            for (int i = Owe(ref _friendOwed, SweepRays * .5f * Time.deltaTime / SweepSeconds); i > 0; i--)
            {
                float height = Mathf.Clamp(1f - 2f * since / SweepSeconds + UnityEngine.Random.Range(-.04f, .04f), -1f, 1f);
                float turn = UnityEngine.Random.value * Mathf.PI * 2f, flat = Mathf.Sqrt(1f - height * height);
                Cast(from, new Vector3(Mathf.Cos(turn) * flat, height, Mathf.Sin(turn) * flat));
            }
        }
    }

    // 机器厨师往哪边看，老鼠看得见：一排红光跟着他的视线上下扫。光的两头都被墙挡住，那一根就不画。
    private void Watch(ChefController chef, Vector3 me)
    {
        if (chef.IsControlled)
            return;
        var eye = chef.CameraPositionTransform;
        bool met = !Hidden(me, eye.position - me);
        for (int i = 0; i < 11; i++)
        {
            var way = eye.rotation * Quaternion.Euler(20f + 16f * Mathf.Sin(Time.time * 2.5f), (i - 5) * 6f, 0) * Vector3.forward;
            if (!Physics.Raycast(eye.position, way, out var hit, Range, Scenery, QueryTriggerInteraction.Ignore) || !met && Hidden(me, hit.point - me))
                continue;
            _watch.Add(eye.position);
            _watch.Add(hit.point);
        }
    }

    private static IEnumerable<PlayerController> Bodies(PlayerController me) =>
        GameManager.instance.RatControllers.Cast<PlayerController>().Concat(GameManager.instance.ChefControllers)
            .Where(body => body && body != me && body.IsSpawned && !(body is RatController rat && rat.EnteredObject));

    private static (Vector3 Center, float Size) Extent(PlayerController body) => body is ChefController chef
        ? (chef.Visuals.position, chef.CharacterController.height * .5f) : (((RatController)body).AllVisuals.position, .2f);

    private bool CanUse(Collider part)
    {
        if (!_usable.TryGetValue(part, out bool use))
            _usable[part] = use = part.GetComponentInParent<Interactable>();
        return use;
    }

    private Vector3? Cast(Vector3 from, Vector3 way, float reach = Range)
    {
        if (!Physics.Raycast(from, way, out var hit, reach, Scenery, QueryTriggerInteraction.Ignore))
            return null;
        // 近处分得细一些，老鼠大半时间贴着东西走。
        int far = Mathf.Min(Ramp.Length - 1, (int)(Mathf.Sqrt(hit.distance / Range) * Ramp.Length));
        (CanUse(hit.collider) ? _world[^1] : _world[Mathf.Abs(hit.normal.y) > .8f ? far + Ramp.Length : far]).Add(hit.point);
        return hit.point;
    }

    private void Draw(Transform eye, Vector3 way)
    {
        if (Cast(eye.position, way) is not { } spot || UnityEngine.Random.value > _odds)
            return;
        // 激光从镜头右下方射出去。
        _beam.Add(eye.TransformPoint(.16f, -.12f, .2f));
        _beam.Add(spot);
    }

    // 碰撞体只是一个胶囊，打不出人形。按此刻的姿势烘出网格，在朝着眼睛、没被挡住的面上取点。
    private void Snapshot(PlayerController me, PlayerController body, Transform eye, float cone)
    {
        _seen[body] = Time.time;
        _flesh.Clear();
        _gaze.Clear();
        float skinArea = 0, eyeArea = 0, edge = Mathf.Cos(cone * Mathf.Deg2Rad);
        if (!_shades.TryGetValue(body, out var shade))
            _shades[body] = shade = new Shade(_black, Glitter(_foe), Glitter(_eyes));
        shade.Begin();
        foreach (var skin in body.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!skin.enabled || !skin.sharedMesh)
                continue;
            var mesh = shade.Take(skin);
            mesh.GetVertices(_points);
            if (!_orders.TryGetValue(skin.sharedMesh, out var order))
                _orders[skin.sharedMesh] = order = mesh.triangles;
            var place = skin.transform.localToWorldMatrix;
            for (int i = 0; i < _points.Count; i++)
                _points[i] = place.MultiplyPoint3x4(_points[i]);
            bool eyes = skin.name.StartsWith("eyes", StringComparison.Ordinal) || body is RatController rat && skin.transform == rat.RatAnimation.EyeTransform;
            for (int i = 0; i < order.Length; i += 3)
            {
                var (a, b, c) = (_points[order[i]], _points[order[i + 1]], _points[order[i + 2]]);
                var normal = Vector3.Cross(b - a, c - a);
                var to = a - eye.position;
                if (Vector3.Dot(normal, to) >= 0)
                    continue;
                if (eyes)
                    _gaze.Add((a, b, c, eyeArea += normal.magnitude));
                else if (Vector3.Dot(eye.forward, to) > edge * to.magnitude)
                    _flesh.Add((a, b, c, skinArea += normal.magnitude));
            }
        }
        shade.Flesh.GetComponent<ParticleSystemRenderer>().sharedMaterial = body is ChefController != me is ChefController ? _foe : _friend;
        if (Sprinkle(shade.Flesh, _flesh, skinArea, BodyDots, eye.position) == 0)
            return;
        Sprinkle(shade.Eyes, _gaze, eyeArea, EyeDots, eye.position);
        shade.Until = Time.time + Memory;
    }

    // 按面积大小随机挑面，在面上随机取一点，能看见才画。
    private int Sprinkle(ParticleSystem dots, List<(Vector3 A, Vector3 B, Vector3 C, float Sum)> faces, float area, int most, Vector3 from)
    {
        int seen = 0;
        for (int i = 0; i < most && faces.Count > 0; i++)
        {
            float pick = UnityEngine.Random.value * area;
            int low = 0, high = faces.Count - 1;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (faces[middle].Sum < pick)
                    low = middle + 1;
                else
                    high = middle;
            }
            var (a, b, c, _) = faces[low];
            float u = UnityEngine.Random.value, v = UnityEngine.Random.value;
            if (u + v > 1)
                (u, v) = (1 - u, 1 - v);
            var point = a + (b - a) * u + (c - a) * v;
            if (Hidden(from, point - from))
                continue;
            dots.Emit(new ParticleSystem.EmitParams { position = point + Vector3.Cross(b - a, c - a).normalized * .008f }, 1);
            seen++;
        }
        return seen;
    }

    private static bool Hidden(Vector3 from, Vector3 to) =>
        Physics.Raycast(from, to, to.magnitude - .06f, Scenery, QueryTriggerInteraction.Ignore);

    /// <summary>
    /// 一种颜色的光点或光线。显卡把它们画成一个像素粗，绕着镜头各错开一像素的角度多画几份，就拼成几个像素粗，远近一样。
    /// 点都存在显卡里，十几万个也不占处理器时间。
    /// </summary>
    private sealed class Cloud
    {
        private const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers;
        private readonly Mesh _mesh = new() { name = "RatLab · Lidar", hideFlags = HideFlags.DontSave, bounds = new Bounds(Vector3.zero, Vector3.one * 300f) };
        private readonly List<MeshRenderer> _copies = new();
        private readonly List<Vector3> _fresh = new();
        private readonly Material _ink;
        private readonly Color _tint;
        private readonly MeshTopology _form;
        private readonly GraphicsBuffer _points;
        private int _next;
        internal int Count { get; private set; }

        internal Cloud(Material ink, MeshTopology form = MeshTopology.Points)
        {
            (_ink, _form, _tint) = (ink, form, ink.GetColor("_UnlitColor"));
            _mesh.SetVertexBufferParams(WorldDots, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, stream: 1));
            _mesh.SetVertexBufferData(Enumerable.Repeat(Vector3.up, WorldDots).ToArray(), 0, 0, WorldDots, 1, Quiet);
            _mesh.SetIndexBufferParams(WorldDots, IndexFormat.UInt32);
            _mesh.SetIndexBufferData(Enumerable.Range(0, WorldDots).ToArray(), 0, 0, WorldDots, Quiet);
            _mesh.subMeshCount = 1;
            _mesh.UploadMeshData(false);
            _points = _mesh.GetVertexBuffer(0);
        }

        internal void Add(Vector3 at) => _fresh.Add(at);

        internal void Glow(float times) => _ink.SetColor("_UnlitColor", _tint * times);

        internal void Dispose()
        {
            _points.Dispose();
            Destroy(_mesh);
            Destroy(_ink);
        }

        internal void Clear()
        {
            _fresh.Clear();
            _next = Count = 0;
            _mesh.SetSubMesh(0, default, Quiet);
        }

        internal void Draw(Camera cam, bool on)
        {
            for (int done = 0; done < _fresh.Count;)
            {
                int room = Mathf.Min(_fresh.Count - done, WorldDots - _next);
                // 直接写显卡里那一小段。走 Mesh 的接口，加几个点也要把整块重传一遍。
                _points.SetData(_fresh, done, _next, room);
                Count = Mathf.Min(WorldDots, Count + room);
                _mesh.SetSubMesh(0, new SubMeshDescriptor(0, Count, _form), Quiet);
                _next = (_next + room) % WorldDots;
                done += room;
            }
            _fresh.Clear();
            int wide = Mathf.Max(2, Mathf.RoundToInt(cam.pixelHeight * WorldDot));
            while (_copies.Count < wide * wide)
            {
                var copy = new GameObject(_mesh.name) { layer = Layer };
                copy.AddComponent<MeshFilter>().sharedMesh = _mesh;
                var drawn = copy.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = _ink;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                drawn.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
                _copies.Add(drawn);
            }
            var eye = cam.transform;
            float pixel = 2f * Mathf.Tan(cam.fieldOfView * .5f * Mathf.Deg2Rad) / cam.pixelHeight * Mathf.Rad2Deg;
            for (int i = 0; i < _copies.Count; i++)
            {
                var turn = Quaternion.AngleAxis((i % wide - (wide - 1) * .5f) * pixel, eye.up) * Quaternion.AngleAxis((i / wide - (wide - 1) * .5f) * pixel, eye.right);
                _copies[i].transform.SetPositionAndRotation(eye.position - turn * eye.position, turn);
                _copies[i].enabled = on && i < wide * wide;
            }
        }
    }

    /// <summary>扫到那一刻的人：一个纯黑的影子挡住身后的光点，身上撒点。没有影子，墙上的点会透过人亮着，看不出是个人。</summary>
    private sealed class Shade
    {
        private readonly Material _black;
        private readonly List<(Mesh Mesh, MeshRenderer Drawn)> _parts = new();
        private int _used;
        internal readonly ParticleSystem Flesh, Eyes;
        internal float Until;

        internal Shade(Material black, ParticleSystem flesh, ParticleSystem eyes) => (_black, Flesh, Eyes) = (black, flesh, eyes);

        // 每扫一次换一张新的，人走动时不会拖出一团红雾。
        internal void Begin()
        {
            _used = 0;
            Flesh.Clear();
            Eyes.Clear();
        }

        internal Mesh Take(SkinnedMeshRenderer skin)
        {
            if (_used == _parts.Count)
            {
                var shape = new GameObject("RatLab · Lidar shade") { layer = Layer };
                var drawn = shape.AddComponent<MeshRenderer>();
                drawn.sharedMaterial = _black;
                drawn.shadowCastingMode = ShadowCastingMode.Off;
                _parts.Add((shape.AddComponent<MeshFilter>().mesh = new Mesh(), drawn));
            }
            var (mesh, part) = _parts[_used++];
            skin.BakeMesh(mesh, true);
            part.transform.SetPositionAndRotation(skin.transform.position, skin.transform.rotation);
            part.transform.localScale = skin.transform.lossyScale;
            return mesh;
        }

        // 上一张用过、这一张没用到的部件一起收起来，换了手势的手不会留在原地。
        internal void Show(bool on)
        {
            Flesh.GetComponent<ParticleSystemRenderer>().enabled = Eyes.GetComponent<ParticleSystemRenderer>().enabled = on;
            for (int i = 0; i < _parts.Count; i++)
                _parts[i].Drawn.enabled = on && i < _used && Time.time < Until;
        }
    }
}
#endif
