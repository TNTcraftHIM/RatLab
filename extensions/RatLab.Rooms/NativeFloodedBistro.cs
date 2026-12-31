using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>洪灾跳板厅以单面透明水覆盖四片地面，只有六座木箱跳板新增实体碰撞。</summary>
internal static class NativeFloodedBistro
{
    internal const int Layout = 23;
    internal const string RootName = "RatLab · Flooded bistro";
    internal const string WaterGroupName = "RatLab · Flood water";
    internal const string StonesGroupName = "RatLab · Stepping stones";
    internal const string LightsGroupName = "RatLab · Caustic lights";
    internal const string VolumeObjectName = "RatLab · Flood volume";
    internal const string RuntimeQuadMeshName = "RatLab · Flood water quad";

    internal const float WaterY = 0.095f;
    internal const float StoneTopY = 0.36f;
    internal const float StoneFootprint = 0.54f;
    internal const float FloodVolumePriority = 100f;
    private const float FloorFlushY = 0.002f;
    private const float UvTilingPerMeter = 0.55f;

    private static readonly Vector2 WaterScrollRate = new(0.055f, 0.032f);
    // 地面法阵和烛杯低于水面。各区共用相同透明度，避免用水色暴露本局法阵位置。
    private static readonly Color TranslucentTealColor = new(0.12f, 0.44f, 0.50f, 0.40f);
    private static readonly Color VolumeFilterColor = new(0.76f, 0.96f, 1.00f);
    private static readonly Color VolumeVignetteColor = new(0.02f, 0.14f, 0.18f);
    private static readonly Color CausticLightColor = new(0.24f, 0.85f, 0.92f);

    internal readonly struct WaterPanelSpec
    {
        internal readonly string Name;
        internal readonly float MinX;
        internal readonly float MaxX;
        internal readonly float MinZ;
        internal readonly float MaxZ;

        internal float Width => MaxX - MinX;
        internal float Depth => MaxZ - MinZ;
        internal Vector3 Center => new((MinX + MaxX) * 0.5f, WaterY, (MinZ + MaxZ) * 0.5f);

        internal WaterPanelSpec(string name, float minX, float maxX, float minZ, float maxZ)
        {
            Name = name;
            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
        }
    }

    // 四块严格不重叠的同平面浅水区，覆盖餐厅+吧台、厨房+备餐、门槛连接与西北角；y=0.095m 安全低于 Hearth/Firewood (0.231m) 与鼠眼高度。
    internal static readonly WaterPanelSpec[] PanelSpecs =
    {
        new("Panel A (Dining+Bar)", 2.15f, 15.70f, -10.90f, 8.70f),
        new("Panel B (Kitchen+Prep)", -5.80f, 1.95f, -12.80f, 2.90f),
        new("Panel C (Door Threshold)", 1.95f, 2.15f, -4.65f, -3.35f),
        new("Panel D (NW Alcove)", -5.80f, 2.15f, 2.90f, 8.70f)
    };

    // 南侧 z=-4 留给厨师通行。第三箱贴法阵西缘外侧，按整块 1.4 米方形计净距，兼顾相邻跳距。
    internal static readonly Vector3[] StoneCenters =
    {
        new(3.65f, 0f, -3.15f), // S1: 吧台西入口北沿（距 WorkingDoor (5) 门轴 (2.0,-4.6) 箱缘 1.816m）
        new(4.85f, 0f, -3.10f), // S2: 1.201m
        new(5.80f, 0f, -2.85f), // S3: 0.982m，距第 6 法阵板缘 0.08m
        new(7.00f, 0f, -2.25f), // S4: 1.342m
        new(7.40f, 0f, -1.40f), // S5: 0.939m
        new(7.65f, 0f, -0.55f)  // S6: 0.886m（距法阵 Site 5 心距 5.092m）
    };

    private static readonly string[] WaterDonors =
    {
        "SinkInteractable/WaterPlane",
        "bathroom_sink_2/WaterPlane",
        "Frituurpan/frituurpan/Cube.577"
    };

    private static readonly string[] CrateDonorNames =
    {
        "kratje (16)",
        "kratje (17)",
        "kratje (18)"
    };

    private const string FallbackWoodSlabPath = "WorkingDoor (6)/door_inside/Cube.320";

    private readonly struct CausticLightSpec
    {
        internal readonly string Name;
        internal readonly Vector3 Position;
        internal readonly float Range;
        internal readonly float IntensityMul;

        internal CausticLightSpec(string name, Vector3 position, float range, float intensityMul)
        {
            Name = name;
            Position = position;
            Range = range;
            IntensityMul = intensityMul;
        }
    }

    // 6 盏无阴影 OfficePoint 焦散涟漪灯：餐厅 3 + 吧台 1 + 厨房 1 + 西北角 1。
    private static readonly CausticLightSpec[] CausticLightSpecs =
    {
        new("Caustic dining S", new Vector3(8.50f, 1.85f, -5.80f), 10.5f, 1.38f),
        new("Caustic dining C", new Vector3(8.80f, 2.05f, -0.50f), 11.0f, 1.50f),
        new("Caustic dining N", new Vector3(8.60f, 1.95f, 4.90f), 10.5f, 1.42f),
        new("Caustic bar", new Vector3(4.20f, 1.75f, -6.20f), 9.3f, 1.30f),
        new("Caustic kitchen", new Vector3(-2.00f, 1.85f, -5.20f), 10.3f, 1.40f),
        new("Caustic nw alcove", new Vector3(-1.80f, 1.85f, 5.50f), 10.0f, 1.36f)
    };

    private readonly struct WaterPanelEntry
    {
        internal readonly MeshFilter Filter;
        internal readonly MeshRenderer Renderer;
        internal readonly Material Material;
        internal readonly bool UsesRuntimeMesh;
        internal readonly bool HasBaseColorMap;
        internal readonly bool HasNormalMap;
        internal readonly bool HasMainTex;

        internal WaterPanelEntry(MeshFilter filter, MeshRenderer renderer, Material material,
            bool usesRuntimeMesh, bool hasBaseColorMap, bool hasNormalMap, bool hasMainTex)
        {
            Filter = filter;
            Renderer = renderer;
            Material = material;
            UsesRuntimeMesh = usesRuntimeMesh;
            HasBaseColorMap = hasBaseColorMap;
            HasNormalMap = hasNormalMap;
            HasMainTex = hasMainTex;
        }
    }

    private sealed class StoneRecord
    {
        internal Vector3 Center;
        internal Transform VisualHolder;
        internal BoxCollider Collider;
        internal Bounds VisualBounds;
        internal Bounds ColliderBounds;
    }

    private readonly struct CausticLightEntry
    {
        internal readonly Light Light;
        internal readonly float BaseIntensity;
        internal readonly float Phase;

        internal CausticLightEntry(Light light, float baseIntensity, float phase)
        {
            Light = light;
            BaseIntensity = baseIntensity;
            Phase = phase;
        }
    }

    private static readonly List<WaterPanelEntry> WaterPanels = new();
    private static readonly List<Material> RuntimeMaterials = new();
    private static readonly List<Mesh> RuntimeMeshes = new();
    private static readonly List<StoneRecord> Stones = new();
    private static readonly List<CausticLightEntry> CausticLights = new();

    private static GameObject _root;
    private static FloodDriver _driver;
    private static Volume _volume;
    private static VolumeProfile _runtimeProfile;
    private static ColorAdjustments _colorAdjust;
    private static Vignette _vignette;
    private static float _animTime;

    internal static bool Active => _root && _root.activeSelf;
    internal static int WaterPanelCount => WaterPanels.Count;
    internal static int SteppingStoneCount => Stones.Count;
    internal static int CausticLightCount => CausticLights.Count;
    internal static bool HasFloodVolume => _volume && _volume.isActiveAndEnabled && _runtimeProfile;
    internal static float VolumePriority => _volume ? _volume.priority : 0f;
    internal static string WaterMeshDonor { get; private set; }
    internal static string WaterMaterialDonor { get; private set; }
    internal static bool WaterUsedRuntimeQuad { get; private set; }
    internal static bool WaterUsedTransparent { get; private set; }
    internal static string StoneDonorName { get; private set; }

    internal static string RoomLabel => AnnexNames.Words["rooms.flooded-layout"];

    internal static Bounds GetStoneVisualBounds(int i) => Stones[i].VisualBounds;
    internal static Bounds GetStoneColliderBounds(int i) => Stones[i].ColliderBounds;
    internal static Vector3 GetStoneCenter(int i) => Stones[i].Center;

    internal static void Select(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for flooded bistro.");
        var roots = plan.Roots;
        bool hasCrate = FindCrateDonor(roots) != null;
        bool hasSlab = FindWoodSlabDonor(roots) != null;
        if (!hasCrate && !hasSlab)
            throw new InvalidOperationException("Missing crate or wood slab donor for flooded bistro stepping stones.");
    }

    internal static void Build()
    {
        if (_root || _runtimeProfile || RuntimeMaterials.Count > 0 || RuntimeMeshes.Count > 0 ||
            WaterPanels.Count > 0 || Stones.Count > 0 || CausticLights.Count > 0)
            Reset();

        var scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded)
            throw new InvalidOperationException("Active restaurant scene is not loaded.");

        var roots = scene.GetRootGameObjects();
        _root = new GameObject(RootName);
        _root.SetActive(false);
        try
        {
            _animTime = 0f;
            _driver = _root.AddComponent<FloodDriver>();

            BuildFloodVolume(scene, _root.transform);
            BuildWaterPanels(roots, _root.transform);
            BuildSteppingStones(roots, _root.transform);
            BuildCausticLights(roots, _root.transform);

            _root.SetActive(true);
            Physics.SyncTransforms();

            for (int i = 0; i < Stones.Count; i++)
            {
                var record = Stones[i];
                if (record.VisualHolder)
                    record.VisualBounds = MeasureMeshBounds(record.VisualHolder);
                if (record.Collider)
                    record.ColliderBounds = record.Collider.bounds;
            }

            UpdateCausticLights(0f);
            UpdateWaterScroll(0f);

            Debug.Log($"[RatLab.Rooms] Flooded bistro {Layout} ready: " +
                $"panels={WaterPanels.Count} (mesh={WaterMeshDonor}, mat={WaterMaterialDonor}, " +
                $"runtimeQuad={WaterUsedRuntimeQuad}, transparent={WaterUsedTransparent}, waterY={WaterY:F3}m), " +
                $"stones={Stones.Count} (donor={StoneDonorName}, topY={StoneTopY:F2}m), " +
                $"lights={CausticLights.Count}, volume={HasFloodVolume}(prio={VolumePriority:F0}).");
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

        // 6 座跳板木箱虚线轮廓与 S1..S6 连线。
        const float half = StoneFootprint * 0.5f;
        for (int i = 0; i < StoneCenters.Length; i++)
        {
            var c = StoneCenters[i];
            DrawDashedRect(plan, c, half * 2f, half * 2f, 0.06f, 2);
            if (i + 1 < StoneCenters.Length)
                DrawDashedLine(plan, c, StoneCenters[i + 1], 0.07f, 3);
        }

        // 餐厅、吧台、厨房与西北角四隅细水纹角标，提示多厅淹水范围而不遮挡原图文字。
        DrawCornerRipple(plan, new Vector3(15.20f, 0f, -10.35f), -1f, 1f);
        DrawCornerRipple(plan, new Vector3(15.20f, 0f, 8.15f), -1f, -1f);
        DrawCornerRipple(plan, new Vector3(-5.25f, 0f, -12.20f), 1f, 1f);
        DrawCornerRipple(plan, new Vector3(-5.25f, 0f, 8.15f), 1f, -1f);

        plan.Label(new Vector3(7.40f, 0f, -2.50f), () => RoomLabel, 4.4f, 1.1f);
    }

    internal static void Reset()
    {
        try
        {
            CleanupRuntimeAssets();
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
            _animTime = 0f;
            WaterMeshDonor = null;
            WaterMaterialDonor = null;
            WaterUsedRuntimeQuad = false;
            WaterUsedTransparent = false;
            StoneDonorName = null;
            WaterPanels.Clear();
            Stones.Clear();
            CausticLights.Clear();
            Physics.SyncTransforms();
        }
    }

    private static void CleanupRuntimeAssets()
    {
        for (int i = 0; i < WaterPanels.Count; i++)
        {
            var panel = WaterPanels[i];
            if (panel.Renderer)
                panel.Renderer.sharedMaterial = null;
            if (panel.UsesRuntimeMesh && panel.Filter)
                panel.Filter.sharedMesh = null;
        }
        WaterPanels.Clear();

        for (int i = 0; i < RuntimeMaterials.Count; i++)
        {
            if (RuntimeMaterials[i])
                Object.Destroy(RuntimeMaterials[i]);
        }
        RuntimeMaterials.Clear();

        for (int i = 0; i < RuntimeMeshes.Count; i++)
        {
            if (RuntimeMeshes[i])
                Object.Destroy(RuntimeMeshes[i]);
        }
        RuntimeMeshes.Clear();

        if (_volume)
            _volume.sharedProfile = null;
        if (_colorAdjust)
            Object.Destroy(_colorAdjust);
        if (_vignette)
            Object.Destroy(_vignette);
        if (_runtimeProfile)
            Object.Destroy(_runtimeProfile);
        _volume = null;
        _colorAdjust = null;
        _vignette = null;
        _runtimeProfile = null;
    }

    private static void BuildFloodVolume(Scene scene, Transform parent)
    {
        bool hasStockVolume = false;
        foreach (var go in scene.GetRootGameObjects())
        {
            if (!go || go.name != "HDRPSettings")
                continue;
            var skyFog = go.transform.Find("Sky and Fog Global Volume");
            if (skyFog && skyFog.GetComponent<Volume>())
            {
                hasStockVolume = true;
                break;
            }
        }
        if (!hasStockVolume)
            Debug.LogWarning("[RatLab.Rooms] FloodedBistro: HDRPSettings/Sky and Fog Global Volume not found; spawning standalone flood Volume.");

        var volumeGo = new GameObject(VolumeObjectName)
        {
            hideFlags = HideFlags.DontSave
        };
        volumeGo.transform.SetParent(parent, false);

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "RatLab · Flood profile";
        _runtimeProfile.hideFlags = HideFlags.DontSave;

        _colorAdjust = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
        _colorAdjust.hideFlags = HideFlags.DontSave;
        _colorAdjust.active = true;
        _colorAdjust.colorFilter.overrideState = true;
        _colorAdjust.colorFilter.value = VolumeFilterColor;
        _colorAdjust.contrast.overrideState = true;
        _colorAdjust.contrast.value = 10f;
        _colorAdjust.saturation.overrideState = true;
        _colorAdjust.saturation.value = -8f;

        _vignette = _runtimeProfile.Add<Vignette>(overrides: false);
        _vignette.hideFlags = HideFlags.DontSave;
        _vignette.active = true;
        _vignette.color.overrideState = true;
        _vignette.color.value = VolumeVignetteColor;
        _vignette.intensity.overrideState = true;
        _vignette.intensity.value = 0.22f;
        _vignette.smoothness.overrideState = true;
        _vignette.smoothness.value = 0.48f;

        _volume = volumeGo.AddComponent<Volume>();
        _volume.hideFlags = HideFlags.DontSave;
        _volume.isGlobal = true;
        _volume.priority = FloodVolumePriority;
        _volume.weight = 1f;
        _volume.sharedProfile = _runtimeProfile;
    }

    private static void BuildWaterPanels(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var group = new GameObject(WaterGroupName).transform;
        group.SetParent(parent, false);

        var hasFlatDonor = TrySelectFlatWaterMesh(roots,
            out var donorMesh, out var donorMeshPath, out var donorAlignRot,
            out int thinAxis, out int widthAxis, out int depthAxis);

        Mesh sharedMesh;
        if (hasFlatDonor)
        {
            sharedMesh = donorMesh;
            WaterMeshDonor = donorMeshPath;
            WaterUsedRuntimeQuad = false;
        }
        else
        {
            sharedMesh = CreateUpwardQuadMesh();
            RuntimeMeshes.Add(sharedMesh);
            WaterMeshDonor = "runtime:upward-quad";
            WaterUsedRuntimeQuad = true;
        }

        var matDonor = SelectWaterMaterialDonor(roots, out var matDonorPath);
        if (!matDonor)
            throw new InvalidOperationException("Missing transparent stock water material for flooded bistro.");

        WaterMaterialDonor = matDonorPath;
        var srcMat = matDonor.sharedMaterial;
        WaterUsedTransparent = IsTransparentMaterial(srcMat);

        for (int i = 0; i < PanelSpecs.Length; i++)
        {
            var spec = PanelSpecs[i];
            var mat = new Material(srcMat)
            {
                name = $"RatLab · Flood water mat {i + 1}",
                hideFlags = HideFlags.DontSave
            };
            RuntimeMaterials.Add(mat);

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", TranslucentTealColor);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", TranslucentTealColor);
            if (mat.HasProperty("_ZWrite"))
                mat.SetFloat("_ZWrite", 0f);
            if (mat.HasProperty("_TransparentZWrite"))
                mat.SetFloat("_TransparentZWrite", 0f);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", Mathf.Max(0.86f, mat.GetFloat("_Smoothness")));

            // 强制单面朝上渲染，确保从 floor_hole (3..8) 地下管廊仰视时背面剔除完全不可见。
            if (mat.HasProperty("_CullMode"))
                mat.SetFloat("_CullMode", 2f);
            if (mat.HasProperty("_CullModeForward"))
                mat.SetFloat("_CullModeForward", 2f);
            if (mat.HasProperty("_DoubleSidedEnable"))
                mat.SetFloat("_DoubleSidedEnable", 0f);
            mat.DisableKeyword("_DOUBLESIDED_ON");

            var tiling = new Vector2(spec.Width * UvTilingPerMeter, spec.Depth * UvTilingPerMeter);
            bool hasBaseColorMap = mat.HasProperty("_BaseColorMap") && mat.GetTexture("_BaseColorMap");
            bool hasNormalMap = mat.HasProperty("_NormalMap") && mat.GetTexture("_NormalMap");
            bool hasMainTex = mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex");

            if (mat.HasProperty("_BaseColorMap"))
                mat.SetTextureScale("_BaseColorMap", tiling);
            if (hasNormalMap)
                mat.SetTextureScale("_NormalMap", tiling);
            if (hasMainTex)
                mat.SetTextureScale("_MainTex", tiling);

            var panelGo = new GameObject($"RatLab · {spec.Name}", typeof(MeshFilter), typeof(MeshRenderer));
            panelGo.transform.SetParent(group, false);

            var mf = panelGo.GetComponent<MeshFilter>();
            mf.sharedMesh = sharedMesh;

            var mr = panelGo.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.renderingLayerMask = matDonor.renderingLayerMask;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            mr.forceRenderingOff = false;
            mr.allowOcclusionWhenDynamic = false;

            if (hasFlatDonor)
            {
                var meshBounds = sharedMesh.bounds;
                var dims = new[] { meshBounds.size.x, meshBounds.size.y, meshBounds.size.z };
                var scale = Vector3.one;
                scale[thinAxis] = 1f;
                scale[widthAxis] = spec.Width / Mathf.Max(0.0001f, dims[widthAxis]);
                scale[depthAxis] = spec.Depth / Mathf.Max(0.0001f, dims[depthAxis]);
                panelGo.transform.localScale = scale;
                panelGo.transform.localRotation = donorAlignRot;
                panelGo.transform.localPosition = spec.Center - (donorAlignRot * Vector3.Scale(meshBounds.center, scale));
            }
            else
            {
                panelGo.transform.SetLocalPositionAndRotation(spec.Center, Quaternion.identity);
                panelGo.transform.localScale = new Vector3(spec.Width, 1f, spec.Depth);
            }

            WaterPanels.Add(new WaterPanelEntry(mf, mr, mat, WaterUsedRuntimeQuad,
                hasBaseColorMap, hasNormalMap, hasMainTex));
        }
    }

    private static bool TrySelectFlatWaterMesh(
        IReadOnlyList<GameObject> roots,
        out Mesh mesh, out string donorPath, out Quaternion alignRot,
        out int thinAxis, out int widthAxis, out int depthAxis)
    {
        var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };

        foreach (var path in WaterDonors)
        {
            var candidate = FindPath(roots, path);
            if (!candidate || !candidate.TryGetComponent<MeshFilter>(out var mf) || !mf.sharedMesh ||
                !candidate.TryGetComponent<MeshRenderer>(out var mr) || mr.isPartOfStaticBatch)
                continue;

            var candidateMesh = mf.sharedMesh;
            var b = candidateMesh.bounds;
            var dims = new[] { b.size.x, b.size.y, b.size.z };
            int[] order = { 0, 1, 2 };
            Array.Sort(order, (a, c) => dims[a].CompareTo(dims[c]));
            int iThin = order[0];
            int iWidth = order[1];
            int iDepth = order[2];

            // 仅接受真正扁平的水面网格，跳过厚重油槽立方体（回退到单面向上 4 顶点 quad，避免侧面/底面漏出）。
            if (dims[iThin] > 0.02f || dims[iWidth] < 0.01f || dims[iDepth] < 0.01f)
                continue;

            bool facePositive = true;
            if (candidateMesh.isReadable)
            {
                var verts = candidateMesh.vertices;
                var tris = candidateMesh.triangles;
                Vector3 normalSum = Vector3.zero;
                for (int t = 0; t + 2 < tris.Length; t += 3)
                    normalSum += Vector3.Cross(verts[tris[t + 1]] - verts[tris[t]], verts[tris[t + 2]] - verts[tris[t]]);
                if (normalSum.sqrMagnitude > 1e-8f)
                    facePositive = Vector3.Dot(normalSum, axes[iThin]) >= 0f;
            }
            else if (candidate.TransformDirection(axes[iThin]).y < -0.1f)
            {
                facePositive = false;
            }

            var uUp = facePositive ? axes[iThin] : -axes[iThin];
            var uRight = axes[iWidth];
            var uForward = Vector3.Cross(uRight, uUp);

            mesh = candidateMesh;
            donorPath = path;
            alignRot = Quaternion.Inverse(Quaternion.LookRotation(uForward, uUp));
            thinAxis = iThin;
            widthAxis = iWidth;
            depthAxis = iDepth;
            return true;
        }

        mesh = null;
        donorPath = null;
        alignRot = Quaternion.identity;
        thinAxis = 1;
        widthAxis = 0;
        depthAxis = 2;
        return false;
    }

    private static Mesh CreateUpwardQuadMesh()
    {
        // Unity 左手系顺时针正面 (0,1,2) / (0,2,3) 法线严格朝 +Y，地下管廊仰视时由背面剔除隐藏。
        var mesh = new Mesh
        {
            name = RuntimeQuadMeshName,
            hideFlags = HideFlags.DontSave
        };
        mesh.SetVertices(new[]
        {
            new Vector3(-0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f),
            new Vector3(0.5f, 0f, 0.5f),
            new Vector3(0.5f, 0f, -0.5f)
        });
        mesh.SetNormals(new[]
        {
            Vector3.up,
            Vector3.up,
            Vector3.up,
            Vector3.up
        });
        mesh.SetUVs(0, new[]
        {
            new Vector2(0f, 0f),
            new Vector2(0f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 0f)
        });
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static MeshRenderer SelectWaterMaterialDonor(IReadOnlyList<GameObject> roots, out string donorPath)
    {
        foreach (var path in WaterDonors)
        {
            var t = FindPath(roots, path);
            if (t && t.TryGetComponent<MeshRenderer>(out var mr) && IsTransparentMaterial(mr.sharedMaterial))
            {
                donorPath = path;
                return mr;
            }
        }
        donorPath = null;
        return null;
    }

    private static bool IsTransparentMaterial(Material mat) =>
        mat && ((mat.HasProperty("_SurfaceType") && mat.GetFloat("_SurfaceType") > 0.5f) ||
                mat.renderQueue >= (int)RenderQueue.Transparent);

    private static void BuildSteppingStones(IReadOnlyList<GameObject> roots, Transform parent)
    {
        var group = new GameObject(StonesGroupName).transform;
        group.SetParent(parent, false);

        var crateDonor = FindCrateDonor(roots);
        Transform woodSlabDonor = null;
        bool useCrate = crateDonor != null;
        if (!useCrate)
        {
            woodSlabDonor = FindWoodSlabDonor(roots);
            if (!woodSlabDonor)
                throw new InvalidOperationException("Missing kratje (16..18) and fallback wood slab donor for stepping stones.");
        }

        var chosenDonor = useCrate ? crateDonor : woodSlabDonor;
        StoneDonorName = useCrate ? chosenDonor.name : FallbackWoodSlabPath;
        var srcSurface = chosenDonor.GetComponentInChildren<SurfaceData>(true);
        var surfaceType = srcSurface ? srcSurface.MySurfaceType : SurfaceType.Wood;

        for (int i = 0; i < StoneCenters.Length; i++)
        {
            var center = StoneCenters[i];
            Transform holder;
            if (useCrate)
            {
                holder = new GameObject($"RatLab · Stone {i + 1} visual").transform;
                holder.SetParent(group, false);
                var copy = CloneVisualOnly(crateDonor, holder);
                copy.localScale = crateDonor.lossyScale;
                copy.SetPositionAndRotation(Vector3.zero, crateDonor.rotation);

                var raw = MeasureMeshBounds(copy);
                if (raw.size.x < 0.001f || raw.size.y < 0.001f || raw.size.z < 0.001f)
                    throw new InvalidOperationException($"Degenerate crate donor bounds on {crateDonor.name}.");

                copy.position -= raw.center;
                holder.localScale = new Vector3(
                    StoneFootprint / raw.size.x,
                    (StoneTopY - FloorFlushY) / raw.size.y,
                    StoneFootprint / raw.size.z);
                holder.position = new Vector3(center.x, StoneTopY * 0.5f, center.z);

                var scaled = MeasureMeshBounds(holder);
                holder.position += new Vector3(
                    center.x - scaled.center.x,
                    FloorFlushY - scaled.min.y,
                    center.z - scaled.center.z);
            }
            else
            {
                holder = CreateAlignedWoodVisual(group, woodSlabDonor, $"Stone {i + 1} visual",
                    new Vector3(center.x, (StoneTopY + FloorFlushY) * 0.5f, center.z),
                    StoneFootprint, StoneTopY - FloorFlushY, StoneFootprint);
            }

            var deck = new GameObject($"RatLab · Stone {i + 1} deck", typeof(BoxCollider));
            deck.transform.SetParent(group, false);
            deck.transform.position = new Vector3(center.x, StoneTopY * 0.5f, center.z);
            var box = deck.GetComponent<BoxCollider>();
            box.size = new Vector3(StoneFootprint, StoneTopY, StoneFootprint);
            deck.AddComponent<SurfaceData>().MySurfaceType = surfaceType;

            Stones.Add(new StoneRecord
            {
                Center = center,
                VisualHolder = holder,
                Collider = box,
                VisualBounds = MeasureMeshBounds(holder),
                ColliderBounds = new Bounds(deck.transform.position, box.size)
            });
        }
    }

    private static Transform CreateAlignedWoodVisual(Transform parent, Transform donor, string label,
        Vector3 center, float wantX, float wantY, float wantZ)
    {
        var filter = donor.GetComponent<MeshFilter>();
        var renderer = donor.GetComponent<MeshRenderer>();
        var meshBounds = filter.sharedMesh.bounds;
        var dims = new[] { meshBounds.size.x, meshBounds.size.y, meshBounds.size.z };
        var axes = new[] { Vector3.right, Vector3.up, Vector3.forward };
        int[] order = { 0, 1, 2 };
        Array.Sort(order, (a, b) => dims[a].CompareTo(dims[b]));
        int iThin = order[0];
        int iWidth = order[1];
        int iLen = order[2];

        var uRight = axes[iWidth];
        var uUp = axes[iThin];
        var uForward = Vector3.Cross(uRight, uUp);
        var align = Quaternion.Inverse(Quaternion.LookRotation(uForward, uUp));

        var scale = Vector3.one;
        scale[iThin] = wantY / Mathf.Max(0.0001f, dims[iThin]);
        scale[iWidth] = wantX / Mathf.Max(0.0001f, dims[iWidth]);
        scale[iLen] = wantZ / Mathf.Max(0.0001f, dims[iLen]);

        var holder = new GameObject($"RatLab · {label}").transform;
        holder.SetParent(parent, false);
        holder.SetPositionAndRotation(center, Quaternion.identity);

        var slab = new GameObject("Wood", typeof(MeshFilter), typeof(MeshRenderer));
        slab.transform.SetParent(holder, false);
        slab.transform.localScale = scale;
        slab.transform.localRotation = align;
        slab.transform.localPosition = -(align * Vector3.Scale(meshBounds.center, scale));
        slab.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;

        var copyRenderer = slab.GetComponent<MeshRenderer>();
        copyRenderer.sharedMaterials = NativeRoomLights.Materials(renderer);
        copyRenderer.renderingLayerMask = renderer.renderingLayerMask;
        copyRenderer.shadowCastingMode = ShadowCastingMode.On;
        copyRenderer.receiveShadows = true;
        copyRenderer.forceRenderingOff = false;
        copyRenderer.allowOcclusionWhenDynamic = false;
        return holder;
    }

    private static void BuildCausticLights(IReadOnlyList<GameObject> roots, Transform parent)
    {
        Light source = null;
        for (int i = 0; i < roots.Count; i++)
        {
            var go = roots[i];
            if (!go || go.name != "OfficePoint")
                continue;
            if (go.TryGetComponent<Light>(out var direct) && IsSafePointLightDonor(direct))
            {
                source = direct;
                break;
            }
        }
        if (!source)
        {
            for (int i = 0; i < roots.Count; i++)
            {
                var go = roots[i];
                if (go && go.TryGetComponent<Light>(out var candidate) && IsSafePointLightDonor(candidate))
                {
                    source = candidate;
                    break;
                }
            }
        }
        if (!source)
            throw new InvalidOperationException("Unexpected or missing OfficePoint light donor for flooded bistro.");

        var group = new GameObject(LightsGroupName).transform;
        group.SetParent(parent, false);
        float baseSourceIntensity = Mathf.Max(0.5f, source.intensity);

        for (int i = 0; i < CausticLightSpecs.Length; i++)
        {
            var spec = CausticLightSpecs[i];
            var copy = Object.Instantiate(source, spec.Position, Quaternion.identity, group);
            copy.name = spec.Name;
            copy.type = LightType.Point;
            copy.useColorTemperature = false;
            copy.color = CausticLightColor;
            float baseIntensity = baseSourceIntensity * spec.IntensityMul;
            copy.intensity = baseIntensity;
            copy.range = spec.Range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
            {
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
            }
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            CausticLights.Add(new CausticLightEntry(copy, baseIntensity, i * 1.07f));
        }
    }

    private static bool IsSafePointLightDonor(Light light) =>
        light && light.type == LightType.Point && light.transform.childCount == 0 &&
        light.GetComponent<HDAdditionalLightData>() && light.GetComponents<Component>().Length == 3;

    private static void UpdateWaterScroll(float time)
    {
        var rawOffset = WaterScrollRate * time;
        var offset = new Vector2(Mathf.Repeat(rawOffset.x, 1f), Mathf.Repeat(rawOffset.y, 1f));
        var normalOffset = new Vector2(Mathf.Repeat(rawOffset.x * 1.15f, 1f), Mathf.Repeat(-rawOffset.y * 0.90f, 1f));

        for (int i = 0; i < WaterPanels.Count; i++)
        {
            var panel = WaterPanels[i];
            var mat = panel.Material;
            if (!mat)
                continue;
            if (panel.HasBaseColorMap)
                mat.SetTextureOffset("_BaseColorMap", offset);
            if (panel.HasNormalMap)
                mat.SetTextureOffset("_NormalMap", normalOffset);
            if (panel.HasMainTex)
                mat.SetTextureOffset("_MainTex", offset);
        }
    }

    private static void UpdateCausticLights(float time)
    {
        for (int i = 0; i < CausticLights.Count; i++)
        {
            var entry = CausticLights[i];
            if (!entry.Light)
                continue;
            // |0.65*sin + 0.35*cos| <= 1.0，严格控制在 ±12% 焦散涟漪幅度内。
            float ripple = 1f + 0.12f * (0.65f * Mathf.Sin(time * 2.1f + entry.Phase) +
                0.35f * Mathf.Cos(time * 3.7f + entry.Phase * 1.3f));
            entry.Light.intensity = entry.BaseIntensity * ripple;
        }
    }

    private static Transform FindCrateDonor(IReadOnlyList<GameObject> roots)
    {
        foreach (var name in CrateDonorNames)
        {
            var found = roots.FirstOrDefault(go => go && go.name == name)?.transform;
            if (found && found.gameObject.activeInHierarchy && IsStaticCloneSafe(found))
                return found;
        }
        return null;
    }

    private static Transform FindWoodSlabDonor(IReadOnlyList<GameObject> roots)
    {
        var t = FindPath(roots, FallbackWoodSlabPath);
        if (t && t.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
            t.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch &&
            mr.sharedMaterials != null && mr.sharedMaterials.Length > 0 && mr.sharedMaterials.All(m => m))
            return t;
        return null;
    }

    private static Transform FindPath(IReadOnlyList<GameObject> roots, string path)
    {
        int split = path.IndexOf('/');
        string rootName = split < 0 ? path : path.Substring(0, split);
        var origin = roots.FirstOrDefault(go => go && go.name == rootName)?.transform;
        if (origin)
            return split < 0 ? origin : origin.Find(path.Substring(split + 1));

        // 若目标挂载在父容器下（如 Kitchen/SinkInteractable），回退按末尾段路径只读定位。
        foreach (var go in roots)
        {
            if (!go)
                continue;
            foreach (var tr in go.GetComponentsInChildren<Transform>(true))
            {
                if (!tr || tr.name != rootName)
                    continue;
                var hit = split < 0 ? tr : tr.Find(path.Substring(split + 1));
                if (hit)
                    return hit;
            }
        }
        return null;
    }

    private static bool IsStaticCloneSafe(Transform donor)
    {
        if (!donor || donor.GetComponentInChildren<NetworkObject>(true) != null ||
            donor.GetComponentInChildren<Rigidbody>(true) != null)
            return false;
        foreach (var script in donor.GetComponentsInChildren<MonoBehaviour>(true))
            if (script && script is not SurfaceData)
                return false;
        foreach (var mf in donor.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf || !mf.sharedMesh)
                continue;
            if (mf.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch &&
                mr.sharedMaterials != null && mr.sharedMaterials.Length > 0 && mr.sharedMaterials.All(m => m))
                return true;
        }
        return false;
    }

    private static Transform CloneVisualOnly(Transform source, Transform parent)
    {
        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;
        if (source.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
            source.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch)
        {
            copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var dst = copy.gameObject.AddComponent<MeshRenderer>();
            dst.sharedMaterials = NativeRoomLights.Materials(mr);
            dst.renderingLayerMask = mr.renderingLayerMask;
            dst.shadowCastingMode = ShadowCastingMode.On;
            dst.receiveShadows = true;
            dst.forceRenderingOff = false;
            dst.allowOcclusionWhenDynamic = false;
        }
        foreach (Transform child in source)
            if (child.gameObject.activeSelf)
                CloneVisualOnly(child, copy);
        return copy;
    }

    private static Bounds MeasureMeshBounds(Transform root)
    {
        bool initialized = false;
        var result = default(Bounds);
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf || !mf.sharedMesh)
                continue;
            var b = mf.sharedMesh.bounds;
            var t = mf.transform;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        var corner = t.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(ix, iy, iz)));
                        if (!initialized)
                        {
                            result = new Bounds(corner, Vector3.zero);
                            initialized = true;
                        }
                        else
                            result.Encapsulate(corner);
                    }
        }
        return result;
    }

    private static void DrawDashedRect(NativeFloorPlan plan, Vector3 center, float width, float depth, float stroke, int segments)
    {
        var hx = Vector3.right * (width * 0.5f);
        var hz = Vector3.forward * (depth * 0.5f);
        DrawDashedLine(plan, center - hx - hz, center + hx - hz, stroke, segments);
        DrawDashedLine(plan, center + hx - hz, center + hx + hz, stroke, segments);
        DrawDashedLine(plan, center + hx + hz, center - hx + hz, stroke, segments);
        DrawDashedLine(plan, center - hx + hz, center - hx - hz, stroke, segments);
    }

    private static void DrawDashedLine(NativeFloorPlan plan, Vector3 a, Vector3 b, float stroke, int segments)
    {
        if (segments <= 0)
            return;
        float step = 1f / segments;
        for (int i = 0; i < segments; i++)
        {
            float t0 = i * step + step * 0.14f;
            float t1 = (i + 1) * step - step * 0.14f;
            plan.Line(Vector3.Lerp(a, b, t0), Vector3.Lerp(a, b, t1), stroke);
        }
    }

    private static void DrawCornerRipple(NativeFloorPlan plan, Vector3 corner, float dirX, float dirZ)
    {
        const float arm = 0.65f;
        const float stroke = 0.06f;
        plan.Line(corner, corner + new Vector3(dirX * arm, 0f, 0f), stroke);
        plan.Line(corner, corner + new Vector3(0f, 0f, dirZ * arm), stroke);
    }

    private sealed class FloodDriver : MonoBehaviour
    {
        private void Update()
        {
            if (_driver != this || !Active)
                return;
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            _animTime += dt;
            UpdateWaterScroll(_animTime);
            UpdateCausticLights(_animTime);
        }

        private void OnDestroy()
        {
            if (_driver != this)
                return;
            CleanupRuntimeAssets();
            _root = null;
            _driver = null;
            _animTime = 0f;
            WaterMeshDonor = null;
            WaterMaterialDonor = null;
            WaterUsedRuntimeQuad = false;
            WaterUsedTransparent = false;
            StoneDonorName = null;
            WaterPanels.Clear();
            Stones.Clear();
            CausticLights.Clear();
        }
    }
}
