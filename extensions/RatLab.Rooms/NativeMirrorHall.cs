using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeGravityAnomaly;

namespace RatLab.Rooms;

/// <summary>盗梦镜厅按原件坐标重排餐桌，管灯光和滤镜。天花板上方那间见 <see cref="NativeMirrorRoom"/>，人影见 <see cref="NativeMirrorFigures"/>。</summary>
internal static class NativeMirrorHall
{
    internal const int Layout = 22;
    internal const string RootName = "RatLab · Mirror hall";
    internal const string LightsGroupName = "RatLab · Mirror lights";
    internal const string MoonlightGroupName = "RatLab · Moonlight";
    internal const string VolumeObjectName = "RatLab · Mirror volume";

    internal const float DefaultCeilingY = 4.38f;
    internal const float MirrorVolumePriority = 100f;

    // 围绕 CageSpawn (2) (8.03, 0, 4.154) 的对称十字锚点。
    internal static readonly Vector2 MovedTable6 = new(8.03f, 7.25f);
    internal static readonly Vector2 MovedTable2p2 = new(5.35f, 4.15f);
    internal static readonly Vector2 MovedTable2p3 = new(10.71f, 4.15f);
    internal static readonly Vector2 MovedTable2p4 = new(8.03f, 0.65f);
    internal static readonly Vector2 MovedMenu9 = new(8.35f, 5.75f);

    private static readonly Color CoolSteelBlue = new(0.34f, 0.60f, 1.00f);
    // 冷灯只放在倒过来的那间，地上这间靠三盏暖灯，抬头一眼分得清哪间是倒影。都待试玩。
    private const float CoolStrength = 2.5f, CoolRange = 8.5f, WarmStrength = .5f, WarmRange = 8.5f;
    // 梦里的月光，蓝里带紫，从东北的窗户斜照进来。都待试玩。
    private static readonly Quaternion MoonFrom = Quaternion.Euler(24f, 224f, 0f);
    private static readonly Color MoonColor = new(.52f, .48f, 1f);
    private const float MoonStrength = 60f, MoonHaze = .7f, SillStrength = .05f, SillRange = 5f;
    private static readonly Color WarmAmber = new(1.00f, 0.64f, 0.28f);
    // 冷暖对照交给厅里的八盏灯，滤镜只留一点冷色，整屏发蓝看久了累。待试玩。
    private static readonly Color MirrorColorFilter = new(0.96f, 0.98f, 1.00f);
    private static readonly Color MirrorVignetteColor = new(0.06f, 0.12f, 0.22f);

    // 倒过来那间的灯，高度按镜面对称，离倒挂的地板 1.35 米。
    private static readonly Vector3[] CoolLightPositions =
    {
        new(5.35f, 7.25f, 4.15f),
        new(10.71f, 7.25f, 4.15f),
        new(8.03f, 7.25f, 1.00f),
        new(12.80f, 7.25f, -7.20f),
        new(5.00f, 7.25f, -6.50f)
    };

    private static readonly Vector3[] SillSpots = { new(14.8f, 2.1f, -5f), new(14.8f, 2.1f, 2.5f), new(8f, 2.1f, 7.7f), new(1f, 2.1f, 7.7f) };

    private static readonly Vector3[] WarmLightPositions =
    {
        new(8.03f, 1.35f, 4.15f),
        new(8.03f, 1.35f, 7.05f),
        new(8.03f, 1.35f, 0.85f)
    };

    private static GameObject _root;
    private static MirrorDriver _driver;
    private static Volume _volume;
    private static VolumeProfile _runtimeProfile;
    private static ColorAdjustments _colorAdjust;
    private static Vignette _vignette;
    private static HDShadowSettings _shadows;

    internal static bool Active => _root && _root.activeSelf;
    internal static float CeilingY { get; private set; }
    internal static int MirroredPropCount { get; private set; }
    internal static int SplitLightCount { get; private set; }
    internal static bool HasMirrorVolume => _volume && _volume.isActiveAndEnabled && _runtimeProfile;
    internal static float VolumePriority => _volume ? _volume.priority : 0f;


    internal static void Select(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for mirror hall.");

        Transform Find(string path, float x, float z)
        {
            int split = path.IndexOf('/');
            string root = split < 0 ? path : path.Substring(0, split);
            var origin = plan.Roots.SingleOrDefault(obj => obj && obj.name == root);
            var t = origin ? origin.transform : null;
            if (t && split >= 0)
                t = t.Find(path.Substring(split + 1));
            if (!t || Mathf.Abs(t.position.x - x) > .025f || Mathf.Abs(t.position.z - z) > .025f)
                throw new InvalidOperationException($"Missing dining furniture at ({x}, {z}) for {path}.");
            return t;
        }

        void Set(float fromX, float fromZ, float toX, float toZ, float turn,
            params (string Path, float X, float Z)[] pieces)
        {
            var delta = Quaternion.Euler(0f, turn, 0f);
            var offset = new Vector3(toX, 0f, toZ) - delta * new Vector3(fromX, 0f, fromZ);
            foreach (var piece in pieces)
            {
                var t = Find(piece.Path, piece.X, piece.Z);
                plan.Move(t, offset + delta * t.position, delta);
            }
        }

        // 北锚：ReadyTable (6) 整组微移至十字北端 (8.03, 7.25)，保留西侧两椅、菜单、FoodSpawn (24) 与礼盒相对支撑；
        // 东侧两椅（stoel_thick (2)/(9)）微幅西收南让，使 floor_hole (8) (9.00, 8.00) 净距 0.610m >= 0.58m 且不悬垂洞口 (9.50, 7.50)。
        Set(7.805f, 7.400f, MovedTable6.x, MovedTable6.y, 0f,
            ("ReadyTable (6)", 7.805f, 7.400f),
            ("stoel_thick (10)", 7.098f, 6.904f),
            ("stoel_thick (11)", 7.181f, 7.942f),
            ("menu (7)", 7.500f, 6.275f),
            ("FoodSpawn (24)", 8.241f, 7.760f),
            ("ActiveForHolidays/gift1 (4)", 8.008f, 8.316f));
        var table6Offset = new Vector3(MovedTable6.x - 7.805f, 0f, MovedTable6.y - 7.400f);
        var northEastChair = Find("stoel_thick (2)", 8.880f, 7.800f);
        var southEastChair = Find("stoel_thick (9)", 8.816f, 6.803f);
        plan.Move(northEastChair, northEastChair.position + table6Offset + new Vector3(-0.26f, 0f, -0.24f), Quaternion.identity);
        plan.Move(southEastChair, southEastChair.position + table6Offset + new Vector3(-0.21f, 0f, -0.04f), Quaternion.identity);

        // 西翼：ReadyTable_2p (2) 与附属双椅、调味瓶、ItemSpawn (13) 整组平移至 (5.35, 4.15)。
        Set(4.450f, 4.137f, MovedTable2p2.x, MovedTable2p2.y, 0f,
            ("ReadyTable_2p (2)", 4.450f, 4.137f),
            ("Bar/ItemSpawn (13)", 4.243f, 4.704f),
            ("MenuTable/Pepermolen (4)", 4.518f, 4.4733f),
            ("MenuTable/Zoutmolen (4)", 4.624f, 3.6143f),
            ("stoel_thick (7)", 3.523f, 4.216f),
            ("stoel_thick (8)", 5.297f, 4.101f));

        // 东翼：ReadyTable_2p (3) 转 180° 与西翼镜像对齐于 (10.71, 4.15)；落地菜单 menu (9) 移至 (8.35, 5.75) 彻底避开 ReadyTable (6) 东南桌腿与 stoel_thick (9)。
        Set(10.735f, 4.940f, MovedTable2p3.x, MovedTable2p3.y, 180f,
            ("ReadyTable_2p (3)", 10.735f, 4.940f),
            ("stoel_thick", 11.321f, 5.429f),
            ("stoel_thick (1)", 9.746f, 4.076f),
            ("Bar/ItemSpawn (14)", 10.302f, 5.220f));
        var menu9 = Find("menu (9)", 10.694f, 5.819f);
        plan.Move(menu9, new Vector3(MovedMenu9.x, menu9.position.y, MovedMenu9.y), Quaternion.Euler(0f, 180f, 0f));

        // 南锚：ReadyTable_2p (4) 与双椅、ReservedSignSpawn (4) 整组移至 (8.03, 0.65)；ReadyTable_2p (5) 原位保留。
        Set(10.035f, 1.040f, MovedTable2p4.x, MovedTable2p4.y, 0f,
            ("ReadyTable_2p (4)", 10.035f, 1.040f),
            ("stoel_thick (15)", 9.136f, 1.407f),
            ("stoel_thick (16)", 10.890f, 0.501f),
            ("ReservedSignSpawn (4)", 10.226f, 1.561f));

        // 东窗散落的三只高凳退至东窗下缘，留出东翼对称过道。
        plan.Move(Find("kruk_round (5)", 14.511f, 6.206f), new Vector3(14.55f, 1.058f, -5.80f), Quaternion.identity);
        plan.Move(Find("kruk_round (6)", 13.550f, 4.024f), new Vector3(14.55f, 1.058f, -6.65f), Quaternion.identity);
        plan.Move(Find("kruk_round (7)", 13.265f, 5.571f), new Vector3(14.55f, 1.058f, -7.50f), Quaternion.identity);
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for mirror hall.");

        if (_root || _runtimeProfile || _volume)
            Reset();

        _root = new GameObject(RootName);
        _root.SetActive(false);
        _driver = _root.AddComponent<MirrorDriver>();

        try
        {
            var scene = plan.Scene;
            var roots = scene.GetRootGameObjects();
            CeilingY = MeasureCeilingY();
            MirroredPropCount = NativeMirrorRoom.Build(roots, _root.transform, CeilingY);
            BuildMirrorVolume(_root.transform);
            SplitLightCount = BuildSplitLights(roots, _root.transform);
            BuildMoonlight(roots, _root.transform);
            NativeMirrorStreet.Build(roots, _root.transform);

            _root.SetActive(true);
            Physics.SyncTransforms();
            Debug.Log($"[RatLab.Rooms] Mirror hall {Layout} ready: ceilingY={CeilingY:F3}m, " +
                $"mirroredProps={MirroredPropCount}, " +
                $"lights={SplitLightCount}, volume={HasMirrorVolume}(prio={VolumePriority:F0}).");
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        if (!Active || plan == null)
            return;

        var scene = SceneManager.GetActiveScene();
        var roots = scene.isLoaded ? scene.GetRootGameObjects() : Array.Empty<GameObject>();
        Transform FindRoot(string name)
        {
            var obj = Array.Find(roots, go => go && go.name == name);
            return obj ? obj.transform : null;
        }

        var rt6 = FindRoot("ReadyTable (6)")?.Find("table_rectangular (3)");
        if (rt6 && rt6.TryGetComponent<MeshRenderer>(out var rt6Mr))
            plan.Furniture(rt6Mr.bounds.center, rt6Mr.bounds.size.x, rt6Mr.bounds.size.z);
        else
            plan.Furniture(new Vector3(MovedTable6.x, 0f, MovedTable6.y), 1.80f, 1.05f);

        DrawTableCircle(plan, FindRoot("ReadyTable_2p (2)")?.Find("table_round"), MovedTable2p2);
        DrawTableCircle(plan, FindRoot("ReadyTable_2p (3)")?.Find("table_round"), MovedTable2p3);
        DrawTableCircle(plan, FindRoot("ReadyTable_2p (4)")?.Find("table_round"), MovedTable2p4);
    }

    private static void DrawTableCircle(NativeFloorPlan plan, Transform table, Vector2 fallbackXZ)
    {
        Vector3 center;
        float radius;
        if (table && table.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh)
        {
            var bounds = mf.sharedMesh.bounds;
            center = table.TransformPoint(bounds.center);
            radius = table.TransformVector(Vector3.right * bounds.extents.x).magnitude;
        }
        else
        {
            center = new Vector3(fallbackXZ.x, 0f, fallbackXZ.y);
            radius = 0.62f;
        }

        plan.Furniture(center, radius);
    }

    internal static void Reset()
    {
        try
        {
            NativeMirrorFigures.Reset();
            NativeMirrorRoom.Reset();
            CleanupMirrorVolume();
        }
        finally
        {
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            _root = null;
            _driver = null;
            CeilingY = 0f;
            MirroredPropCount = 0;
            SplitLightCount = 0;
            Physics.SyncTransforms();
        }
    }

    private static float MeasureCeilingY()
    {
        var samples = new[]
        {
            new Vector3(8.03f, 1.2f, 4.15f),
            new Vector3(5.35f, 1.2f, 4.15f),
            new Vector3(10.71f, 1.2f, 4.15f),
            new Vector3(8.03f, 1.2f, 0.85f),
            new Vector3(11.50f, 1.2f, -3.50f)
        };
        var hitsY = new List<float>(samples.Length);
        foreach (var origin in samples)
        {
            foreach (var hit in Physics.RaycastAll(origin, Vector3.up, 4.5f,
                         Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                         .OrderBy(h => h.distance))
            {
                if (!hit.collider || hit.collider.isTrigger || hit.collider.attachedRigidbody ||
                    hit.collider.GetComponentInParent<PlayerController>() ||
                    hit.collider.GetComponentInParent<Lamp>() ||
                    hit.normal.y > -0.7f ||
                    hit.point.y is < 3.80f or > 5.00f)
                    continue;
                hitsY.Add(hit.point.y);
                break;
            }
        }
        if (hitsY.Count == 0)
            return DefaultCeilingY;
        return Mathf.Clamp(hitsY.Min(), 4.25f, 4.90f);
    }

    internal static void AddVisualMesh(GameObject target, Mesh mesh, MeshRenderer source, Material[] mats, bool receiveShadows)
    {
        target.AddComponent<MeshFilter>().sharedMesh = mesh;
        var dst = target.AddComponent<MeshRenderer>();
        dst.sharedMaterials = mats;
        dst.renderingLayerMask = source.renderingLayerMask;
        dst.shadowCastingMode = ShadowCastingMode.Off;
        dst.receiveShadows = receiveShadows;
        dst.forceRenderingOff = false;
        dst.allowOcclusionWhenDynamic = false;
    }

    private static void BuildMirrorVolume(Transform parent)
    {
        CleanupMirrorVolume();
        var volumeGo = new GameObject(VolumeObjectName);
        volumeGo.hideFlags = HideFlags.DontSave;
        volumeGo.transform.SetParent(parent, false);

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "RatLab · Mirror hall profile";
        _runtimeProfile.hideFlags = HideFlags.DontSave;

        _colorAdjust = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
        _colorAdjust.hideFlags = HideFlags.DontSave;
        _colorAdjust.active = true;
        _colorAdjust.colorFilter.overrideState = true;
        _colorAdjust.colorFilter.value = MirrorColorFilter;
        _colorAdjust.contrast.overrideState = true;
        _colorAdjust.contrast.value = 4f;

        _vignette = _runtimeProfile.Add<Vignette>(overrides: false);
        _vignette.hideFlags = HideFlags.DontSave;
        _vignette.active = true;
        _vignette.color.overrideState = true;
        _vignette.color.value = MirrorVignetteColor;
        _vignette.intensity.overrideState = true;
        _vignette.intensity.value = 0.14f;
        _vignette.smoothness.overrideState = true;
        _vignette.smoothness.value = 0.50f;

        _shadows = NativeMoonlight.Shadows(_runtimeProfile);

        _volume = volumeGo.AddComponent<Volume>();
        _volume.hideFlags = HideFlags.DontSave;
        _volume.isGlobal = true;
        _volume.priority = MirrorVolumePriority;
        _volume.weight = 1f;
        _volume.sharedProfile = _runtimeProfile;
    }

    private static void CleanupMirrorVolume()
    {
        if (_volume)
            _volume.sharedProfile = null;
        if (_colorAdjust)
            Object.Destroy(_colorAdjust);
        if (_vignette)
            Object.Destroy(_vignette);
        if (_shadows)
            Object.Destroy(_shadows);
        if (_runtimeProfile)
            Object.Destroy(_runtimeProfile);
        _volume = null;
        _colorAdjust = null;
        _vignette = null;
        _shadows = null;
        _runtimeProfile = null;
    }

    private static void BuildMoonlight(GameObject[] roots, Transform parent)
    {
        var group = new GameObject(MoonlightGroupName).transform;
        group.SetParent(parent, false);
        NativeMoonlight.Shine(roots, group, "RatLab · Dream moon", MoonFrom, MoonColor, MoonStrength, MoonHaze);
        foreach (var at in SillSpots)
            NativeMoonlight.Lamp(roots, group, "RatLab · Dream window", at, MoonColor, SillStrength, SillRange);
    }

    private static int BuildSplitLights(GameObject[] roots, Transform parent)
    {
        Transform donor = null;
        foreach (var go in roots)
        {
            if (go && go.name == "OfficePoint")
            {
                donor = go.transform;
                break;
            }
        }
        if (!donor || !donor.TryGetComponent<Light>(out var source) ||
            source.type is not (LightType.Point or LightType.Spot) ||
            donor.childCount != 0 || !donor.GetComponent<HDAdditionalLightData>() ||
            donor.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected OfficePoint light donor for mirror hall.");

        var group = new GameObject(LightsGroupName).transform;
        group.SetParent(parent, false);
        float baseIntensity = Mathf.Max(0.5f, source.intensity);

        int built = 0;
        void Spawn(Vector3 pos, Color color, float intensity, float range, string name)
        {
            var copy = Object.Instantiate(source, pos, Quaternion.identity, group);
            copy.name = name;
            copy.type = LightType.Point;
            copy.useColorTemperature = false;
            copy.color = color;
            copy.intensity = intensity;
            copy.range = range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
            {
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
            }
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            built++;
        }

        for (int i = 0; i < CoolLightPositions.Length; i++)
            Spawn(CoolLightPositions[i], CoolSteelBlue, baseIntensity * CoolStrength, CoolRange, $"RatLab · Mirror cool light {i + 1}");
        for (int i = 0; i < WarmLightPositions.Length; i++)
            Spawn(WarmLightPositions[i], WarmAmber, baseIntensity * WarmStrength, WarmRange, $"RatLab · Mirror warm light {i + 1}");

        return built;
    }

    // 本体的骨骼和手在 LateUpdate 里还要经过两轮反向动力学，人影最后抄。
    [DefaultExecutionOrder(20000)]
    private sealed class MirrorDriver : MonoBehaviour
    {
        private void LateUpdate()
        {
            NativeMirrorFigures.Follow(transform);
            NativeMirrorRoom.Follow();
        }

        private void OnDestroy()
        {
            if (_driver != this)
                return;
            NativeMirrorFigures.Reset();
            NativeMirrorRoom.Reset();
            CleanupMirrorVolume();
            _root = null;
            _driver = null;
            CeilingY = 0f;
            MirroredPropCount = 0;
            SplitLightCount = 0;
        }
    }
}
