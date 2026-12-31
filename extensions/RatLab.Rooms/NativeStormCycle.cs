using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeGravityAnomaly;

namespace RatLab.Rooms;

/// <summary>
/// 血月烛海。亮着时就是原版餐厅，这里的东西一样都不出现。打雷后原版的灯全灭，浮烛亮起，窗外升起红月，过一会儿灯再亮回来。
/// 灯光和浮烛由各端自己画，四组原版开关仍由房主同步。
/// </summary>
internal static class NativeStormCycle
{
    internal const int Layout = 17;
    internal const string RootName = "RatLab · Storm cycle";
    internal const string DarkGroupName = "RatLab · Only in the dark";
    internal const string VolumeObjectName = "RatLab · Blood moon volume";
    internal const string CandlesGroupName = "RatLab · Floating candles";
    internal const string MoonObjectName = "RatLab · Blood moon";
    internal const string LightsGroupName = "RatLab · Blood moon lights";
    internal const float BloodMoonVolumePriority = 100f;
    private const float SafePulseDuration = 0.65f;
    private const float SwitchTolerance = 0.25f;

    private static readonly Color MoonCrimsonColor = new(1.00f, 0.11f, 0.06f);
    private static readonly Color VignetteBloodColor = new(0.25f, 0.01f, 0.02f);
    private static readonly Color CandleAmberColor = new(1.00f, 0.60f, 0.26f);
    private static readonly Color WindowCrimsonColor = new(1.00f, 0.13f, 0.08f);

    private static readonly (string Name, Vector3 Position)[] SwitchSpecs =
    {
        ("LightSwitch", new Vector3(1.796f, 1.554f, -2.90f)),
        ("LightSwitch (1)", new Vector3(-6.197f, 1.683f, -4.976f)),
        ("LightSwitch (2)", new Vector3(-2.109f, 1.634f, -13.20f)),
        ("LightSwitch (4)", new Vector3(7.795f, 1.527f, -11.201f))
    };

    // 62 盏确定性浮空烛海坐标（32 餐厅 + 10 西南吧厨区 + 10 西北备餐/北厅区 + 10 办公室、储藏室和洗手间），均避开墙体、吊灯与橱柜。
    private static readonly Vector3[] FloatingCandleSpots =
    {
        // Dining Hall (32): x ∈ [2.9, 14.7], z ∈ [-8.9, 7.7], y ∈ [2.25, 3.80]
        new(3.85f, 2.70f, -8.75f), new(6.95f, 2.55f, -8.10f), new(9.20f, 3.10f, -8.35f), new(11.15f, 2.75f, -8.15f),
        new(13.85f, 2.60f, -8.25f), new(4.65f, 2.45f, -6.25f), new(7.65f, 2.95f, -6.30f), new(10.25f, 3.35f, -6.05f),
        new(12.25f, 2.55f, -5.85f), new(14.10f, 2.85f, -5.45f),
        new(4.25f, 2.70f, -4.35f), new(6.55f, 3.25f, -4.25f), new(8.45f, 3.55f, -4.15f), new(11.40f, 3.45f, -4.05f),
        new(13.65f, 2.80f, -3.90f), new(4.35f, 2.50f, -2.10f), new(6.95f, 3.05f, -2.15f), new(10.65f, 3.60f, -2.15f),
        new(12.95f, 3.15f, -2.05f), new(14.20f, 2.45f, -1.65f),
        new(4.25f, 2.65f, 0.45f), new(7.15f, 3.40f, 0.65f), new(9.55f, 3.65f, 0.90f), new(12.15f, 3.20f, 0.55f),
        new(14.10f, 2.55f, 0.85f), new(5.20f, 2.95f, 2.75f), new(8.25f, 3.55f, 2.95f), new(11.05f, 3.35f, 2.75f),
        new(13.75f, 2.65f, 2.95f), new(4.65f, 2.45f, 5.85f), new(7.85f, 2.90f, 6.25f), new(13.45f, 2.50f, 6.05f),

        // Bar / West-South zone (10): x ∈ [-5.3, 0.5], z ∈ [-8.4, -2.6], y ∈ [2.15, 2.95]
        new(-4.25f, 2.35f, -8.05f), new(-2.35f, 2.75f, -7.85f), new(-0.15f, 2.45f, -7.65f),
        new(-3.75f, 2.65f, -6.15f), new(-1.45f, 2.85f, -5.95f), new(0.20f, 2.30f, -5.75f),
        new(-4.35f, 2.50f, -4.45f), new(-2.15f, 2.70f, -4.15f), new(-0.25f, 2.40f, -3.95f),
        new(-3.10f, 2.85f, -2.95f),

        // Kitchen / West-North zone (10): x ∈ [-5.3, 0.5], z ∈ [0.9, 7.4], y ∈ [2.25, 3.05]
        new(-4.45f, 2.45f, 1.55f), new(-4.20f, 2.75f, 3.35f), new(-4.40f, 2.50f, 5.15f), new(-4.10f, 2.80f, 6.75f),
        new(-1.95f, 2.55f, 1.45f), new(-0.10f, 2.40f, 1.75f), new(-1.65f, 2.85f, 3.40f), new(0.20f, 2.65f, 3.85f),
        new(0.15f, 2.50f, 5.95f), new(-1.85f, 2.60f, 6.85f),

        // 办公室 (4)、储藏室 (4)、洗手间前室 (2)：暗下来时原版的灯全灭，没有这几盏就是一片黑。
        new(-11.50f, 2.55f, -0.50f), new(-8.50f, 2.75f, 1.00f), new(-7.50f, 2.45f, -1.60f), new(-10.50f, 2.65f, -3.90f),
        new(-4.30f, 2.55f, -15.10f), new(-1.10f, 2.70f, -15.50f), new(-3.60f, 2.45f, -18.10f), new(-0.40f, 2.60f, -18.60f),
        new(7.30f, 2.50f, -12.30f), new(10.60f, 2.60f, -13.70f)
    };

    // 暗场的调色。红色交给窗外的月亮和洗墙灯，滤镜几乎不带颜色，整屏泛红看久了刺眼。曝光单位是档，每档亮一倍。都待试玩。
    private static readonly Color DarkFilter = new(1.00f, 0.98f, 0.97f);
    private const float DarkExposure = 0.7f, DarkContrast = 8f, DarkVignette = 0.30f;

    // 原版场景里有一盏月光，但一直关着，而且几乎从头顶直射，照不进窗。这里另放一盏，压到地平线附近，从东北的窗户斜照进来。
    // 照度是原版那盏的倍数。阴影距离要盖住整间餐厅，超出的地方月光会穿过屋顶。
    private static readonly Quaternion MoonRise = Quaternion.Euler(24f, 224f, 0f);
    private const float MoonStrength = 30f, MoonShadowDistance = 45f;
    private const int MoonShadowCascades = 4;

    private readonly struct BloodMoonLightSpec
    {
        internal readonly string Name;
        internal readonly Vector3 Position;
        internal readonly Color Color;
        internal readonly float Range, Strength;
        internal readonly bool Flickers;

        internal BloodMoonLightSpec(string name, Vector3 position, Color color, float range, float strength, bool flickers)
        {
            Name = name;
            Position = position;
            Color = color;
            Range = range;
            Strength = strength;
            Flickers = flickers;
        }
    }

    // 12 盏无阴影的补光，只在暗场亮：8 盏琥珀色替浮烛照明，3 盏红色贴着东窗和北窗，1 盏红色挂在没有窗的厨房西门上，东半边留给烛光。
    // 强度是原版 OfficePoint 的倍数。
    private static readonly BloodMoonLightSpec[] BloodMoonLightSpecs =
    {
        Candle("Candle canopy dining S", new Vector3(6.00f, 3.05f, -7.20f), 8.0f, 0.70f),
        Candle("Candle canopy dining C", new Vector3(9.10f, 3.35f, -0.70f), 9.0f, 0.40f),
        Candle("Candle canopy dining N", new Vector3(8.80f, 3.15f, 4.30f), 8.5f, 0.34f),
        Candle("Candle canopy west S", new Vector3(-0.60f, 2.70f, -6.40f), 7.5f, 0.90f),
        Candle("Candle canopy west N", new Vector3(-1.25f, 2.85f, 4.10f), 7.5f, 0.28f),
        Candle("Candle canopy office", new Vector3(-9.50f, 2.90f, -1.80f), 7.5f, 0.55f),
        Candle("Candle canopy storage", new Vector3(-2.20f, 2.90f, -16.60f), 7.5f, 0.70f),
        Candle("Candle canopy restroom", new Vector3(9.00f, 2.90f, -13.20f), 5.5f, 0.35f),
        Moonlit("Blood moon east S", new Vector3(13.30f, 2.90f, -4.80f), 12f, 0.8f),
        Moonlit("Blood moon east N", new Vector3(13.30f, 2.90f, 2.80f), 12f, 0.8f),
        Moonlit("Blood moon north", new Vector3(3.00f, 2.90f, 7.20f), 12f, 0.6f),
        Moonlit("Blood moon kitchen", new Vector3(-4.90f, 3.40f, -4.60f), 8.0f, 0.7f)
    };

    private static BloodMoonLightSpec Candle(string name, Vector3 position, float range, float strength) =>
        new(name, position, CandleAmberColor, range, strength, flickers: true);

    private static BloodMoonLightSpec Moonlit(string name, Vector3 position, float range, float strength) =>
        new(name, position, WindowCrimsonColor, range, strength, flickers: false);

    private readonly struct AmbientLampEntry
    {
        internal readonly Lamp Lamp;
        internal readonly bool InitialOn;
        internal readonly Material InitialMaterial;
        internal readonly bool InitialSoundPlaying;

        internal AmbientLampEntry(Lamp lamp, bool initialOn, Material initialMaterial, bool initialSoundPlaying)
        {
            Lamp = lamp;
            InitialOn = initialOn;
            InitialMaterial = initialMaterial;
            InitialSoundPlaying = initialSoundPlaying;
        }
    }

    private readonly struct FloatingCandle
    {
        internal readonly Transform Anchor;
        internal readonly Vector3 BasePos;
        internal readonly float BaseYaw;
        internal readonly float Phase;
        internal readonly float BobAmp;
        internal readonly float BobSpeed;
        internal readonly float TiltAmp;

        internal FloatingCandle(Transform anchor, Vector3 basePos, float baseYaw, float phase, float bobAmp, float bobSpeed, float tiltAmp)
        {
            Anchor = anchor;
            BasePos = basePos;
            BaseYaw = baseYaw;
            Phase = phase;
            BobAmp = bobAmp;
            BobSpeed = bobSpeed;
            TiltAmp = tiltAmp;
        }
    }

    private readonly struct BloodMoonLight
    {
        internal readonly Light Light;
        internal readonly float Intensity, Phase;
        internal readonly bool Flickers;

        internal BloodMoonLight(Light light, float intensity, float phase, bool flickers)
        {
            Light = light;
            Intensity = intensity;
            Phase = phase;
            Flickers = flickers;
        }
    }

    private static readonly List<LightSwitchInteractable> Switches = new();
    // 变暗前开着的那几个开关。
    private static readonly List<LightSwitchInteractable> SwitchedOff = new();
    private static readonly List<AmbientLampEntry> AmbientLamps = new();
    private static readonly List<(Light Light, float Intensity)> WarningLamps = new();
    private static readonly List<FloatingCandle> FloatingCandles = new();
    private static readonly List<BloodMoonLight> BloodMoonLights = new();

    private static GameObject _root;
    private static StormDriver _driver;
    private static SafePulseOverlay _pulseOverlay;
    private static Volume _volume;
    private static VolumeProfile _runtimeProfile;
    private static ColorAdjustments _colorAdjust;
    private static Vignette _vignette;
    private static HDShadowSettings _shadows;
    private static GameObject _darkOnly;
    private static float? _stockThunder;
    private static StormPhase _phase;
    private static double _animTime;
    private static bool _blackout;
    private static float _safePulseRemaining;

    internal static bool Active => _root && _root.activeSelf;

    internal static void Select(NativeReorder.Plan plan)
    {
        if (plan == null || !plan.Scene.isLoaded)
            throw new InvalidOperationException("A loaded restaurant plan is required for storm cycle.");
    }

    internal static void Build()
    {
        Reset();
        var scene = SceneManager.GetActiveScene();
        if (!scene.isLoaded)
            throw new InvalidOperationException("Active restaurant scene is not loaded.");

        try
        {
            var roots = scene.GetRootGameObjects();
            var switches = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            CaptureSwitches(scene, switches);
            CaptureAmbientLamps(scene, switches);
            _root = new GameObject(RootName);
            _driver = _root.AddComponent<StormDriver>();
            _pulseOverlay = _root.AddComponent<SafePulseOverlay>();
            _pulseOverlay.enabled = false;

            _darkOnly = new GameObject(DarkGroupName);
            _darkOnly.SetActive(false);
            _darkOnly.transform.SetParent(_root.transform, false);
            BuildBloodMoonVolume(_darkOnly.transform);
            BuildMoon(roots, _darkOnly.transform);
            HoldStockThunder();
            BuildFloatingCandles(scene, roots, _darkOnly.transform);
            BuildBloodMoonLights(roots, _darkOnly.transform);

            UpdateCycle(initial: true);
            Debug.Log($"[RatLab.Rooms] Blood Moon ready. Phase={_phase}, candles={FloatingCandles.Count}, lights={BloodMoonLights.Count}.");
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

        // 东南空白角落放置极简 3 段闪电符号与双语标签，不触碰任何墙体或房名。
        var p0 = new Vector3(12.75f, 0f, -13.25f);
        var p1 = new Vector3(12.20f, 0f, -14.05f);
        var p2 = new Vector3(12.85f, 0f, -14.05f);
        var p3 = new Vector3(12.30f, 0f, -14.95f);
        plan.Line(p0, p1, .11f);
        plan.Line(p1, p2, .11f);
        plan.Line(p2, p3, .11f);
    }

    internal static void Reset()
    {
        try
        {
            RestoreAllState();
        }
        finally
        {
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            ClearState();
        }
    }

    private static void RestoreAllState()
    {
        try
        {
            RestoreWarningLamps();
            SetBlackout(false);
            ReleaseStockThunder();
        }
        finally
        {
            CleanupBloodMoonVolume();
        }
    }

    private static void ClearState()
    {
        if (_pulseOverlay)
            _pulseOverlay.enabled = false;
        _root = null;
        _darkOnly = null;
        _driver = null;
        _pulseOverlay = null;
        _phase = StormPhase.Lit;
        _animTime = 0d;
        _blackout = false;
        _safePulseRemaining = 0f;
        WarningLamps.Clear();
        FloatingCandles.Clear();
        BloodMoonLights.Clear();
        AmbientLamps.Clear();
        Switches.Clear();
        SwitchedOff.Clear();
    }

    private static void CaptureSwitches(Scene scene, LightSwitchInteractable[] switches)
    {
        Switches.Clear();
        float maxSqr = SwitchTolerance * SwitchTolerance;

        foreach (var (name, target) in SwitchSpecs)
        {
            LightSwitchInteractable match = null;
            foreach (var candidate in switches)
            {
                if (!candidate || candidate.gameObject.scene != scene || !candidate.gameObject.activeInHierarchy ||
                    !candidate.enabled || candidate.name != name)
                    continue;
                if ((candidate.transform.position - target).sqrMagnitude > maxSqr)
                    continue;
                if (match)
                    throw new InvalidOperationException($"Ambiguous active light switch {name} near {target}.");
                match = candidate;
            }
            if (!match || match.LightOnVar == null)
                throw new InvalidOperationException($"Missing active light switch {name} near {target}.");
            Switches.Add(match);
        }
    }

    private static void CaptureAmbientLamps(Scene scene, LightSwitchInteractable[] switches)
    {
        AmbientLamps.Clear();
        var excludedLamps = new HashSet<Lamp>();
        var excludedLights = new HashSet<Light>();

        void ExcludeTree(GameObject obj, HashSet<Lamp> lampsOut, HashSet<Light> lightsOut)
        {
            if (!obj)
                return;
            foreach (var nestedLamp in obj.GetComponentsInChildren<Lamp>(true))
                if (nestedLamp)
                {
                    lampsOut.Add(nestedLamp);
                    if (nestedLamp.MyLight)
                        lightsOut.Add(nestedLamp.MyLight);
                }
            foreach (var nestedLight in obj.GetComponentsInChildren<Light>(true))
                if (nestedLight)
                    lightsOut.Add(nestedLight);
        }

        void ExcludeSwitch(LightSwitchInteractable control, HashSet<Lamp> lampsOut, HashSet<Light> lightsOut)
        {
            if (!control)
                return;
            if (control.LinkedLamps != null)
            {
                foreach (var linked in control.LinkedLamps)
                {
                    if (!linked)
                        continue;
                    lampsOut.Add(linked);
                    if (linked.MyLight)
                        lightsOut.Add(linked.MyLight);
                }
            }
            if (control.ObjectsToToggle != null)
            {
                foreach (var obj in control.ObjectsToToggle)
                    ExcludeTree(obj, lampsOut, lightsOut);
            }
        }

        foreach (var control in Switches)
            ExcludeSwitch(control, excludedLamps, excludedLights);

        foreach (var control in switches)
        {
            if (!control || control.gameObject.scene != scene || control.name != "LightSwitch (3)")
                continue;
            ExcludeSwitch(control, excludedLamps, excludedLights);
        }

        var candles = Object.FindObjectsByType<CandleInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var candle in candles)
        {
            if (!candle || candle.gameObject.scene != scene || candle.ObjectsToToggle == null)
                continue;
            foreach (var obj in candle.ObjectsToToggle)
                ExcludeTree(obj, excludedLamps, excludedLights);
        }

        // 原本停用的吊灯还挂有碰撞体，只切换场景中已激活的灯具。
        foreach (var lamp in Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None))
        {
            if (!lamp || lamp.gameObject.scene != scene || !lamp.MyLight || !lamp.MyLight.gameObject.activeInHierarchy)
                continue;
            if (excludedLamps.Contains(lamp) || excludedLights.Contains(lamp.MyLight) ||
                IsExcludedAmbientLamp(lamp))
                continue;
            var material = lamp.BulbRenderer ? lamp.BulbRenderer.sharedMaterial : null;
            bool playing = lamp.SoundEmitter && lamp.SoundEmitter.IsPlaying();
            AmbientLamps.Add(new AmbientLampEntry(lamp, lamp.MyLight.enabled, material, playing));
        }

        AmbientLamps.Sort((a, b) => string.CompareOrdinal(a.Lamp.name, b.Lamp.name));
    }

    private static bool ContainsIgnoreCase(string text, string value) =>
        !string.IsNullOrEmpty(text) && text.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool IsExcludedAmbientLamp(Lamp lamp)
    {
        bool inHoliday = false;
        bool inTree = false;
        for (var t = lamp.transform; t; t = t.parent)
        {
            if (t.GetComponent<CandleInteractable>())
                return true;
            string n = t.name;
            if (ContainsIgnoreCase(n, "Candle") ||
                ContainsIgnoreCase(n, "Hearth") ||
                ContainsIgnoreCase(n, "Fireplace") ||
                ContainsIgnoreCase(n, "Fire"))
                return true;
            if (string.Equals(n, "ActiveForHolidays", StringComparison.OrdinalIgnoreCase))
                inHoliday = true;
            else if (string.Equals(n, "tree", StringComparison.OrdinalIgnoreCase))
                inTree = true;
        }
        return inHoliday && inTree;
    }

    private static bool CanWrite(LightSwitchInteractable control) =>
        control && control.IsSpawned && control.IsServer && control.NetworkManager &&
        control.NetworkManager.IsListening && !control.NetworkManager.ShutdownInProgress;

    // 变暗时关掉全部原版灯，换上浮烛和红月。亮回来时照变暗前的样子还，玩家自己关掉的灯不替他打开。
    private static void SetBlackout(bool dark)
    {
        if (_blackout == dark)
            return;
        _blackout = dark;
        if (_darkOnly)
            _darkOnly.SetActive(dark);
        if (dark)
        {
            foreach (var control in Switches)
            {
                if (!CanWrite(control) || !control.LightOnVar.Value)
                    continue;
                SwitchedOff.Add(control);
                control.LightOnVar.Value = false;
            }
        }
        else
        {
            foreach (var control in SwitchedOff)
                if (CanWrite(control))
                    control.LightOnVar.Value = true;
            SwitchedOff.Clear();
        }
        foreach (var entry in AmbientLamps)
            SetAmbientLamp(entry, dark);
    }

    private static void SetAmbientLamp(AmbientLampEntry entry, bool dark)
    {
        var lamp = entry.Lamp;
        if (!lamp)
            return;
        if (lamp.MyLight)
            lamp.MyLight.enabled = !dark && entry.InitialOn;
        if (lamp.BulbRenderer)
            lamp.BulbRenderer.sharedMaterial = dark && lamp.OffMaterial ? lamp.OffMaterial : entry.InitialMaterial;
        if (!lamp.SoundEmitter || !lamp.gameObject.activeInHierarchy)
            return;
        bool play = !dark && entry.InitialSoundPlaying;
        if (play && !lamp.SoundEmitter.IsPlaying())
            lamp.SoundEmitter.Play();
        else if (!play && lamp.SoundEmitter.IsPlaying())
            lamp.SoundEmitter.Stop();
    }

    private static bool IsThunderAllowed()
    {
        var settings = SettingsScreen.instance ? SettingsScreen.instance.SharedGameSettings : null;
        return settings != null && settings.ThunderEnabled;
    }

    private static void TriggerTransitionCue()
    {
        if (IsThunderAllowed() && GameCamera.instance)
        {
            GameCamera.instance.DoThunder();
            return;
        }
        _safePulseRemaining = SafePulseDuration;
        if (_pulseOverlay)
            _pulseOverlay.enabled = true;
    }

    private static void CaptureWarningLamps()
    {
        WarningLamps.Clear();
        var seen = new HashSet<Light>();
        foreach (var control in Switches)
        {
            if (!control || control.LinkedLamps == null)
                continue;
            foreach (var lamp in control.LinkedLamps)
            {
                if (!lamp || !lamp.MyLight || !lamp.MyLight.enabled || !seen.Add(lamp.MyLight))
                    continue;
                WarningLamps.Add((lamp.MyLight, lamp.MyLight.intensity));
            }
        }
        foreach (var entry in AmbientLamps)
        {
            var lamp = entry.Lamp;
            if (!lamp || !lamp.MyLight || !lamp.MyLight.enabled || !seen.Add(lamp.MyLight))
                continue;
            WarningLamps.Add((lamp.MyLight, lamp.MyLight.intensity));
        }
    }

    private static void RestoreWarningLamps()
    {
        foreach (var (light, intensity) in WarningLamps)
        {
            if (light)
                light.intensity = intensity;
        }
        WarningLamps.Clear();
    }

    private static void BuildBloodMoonVolume(Transform parent)
    {
        CleanupBloodMoonVolume();
        var volumeGo = new GameObject(VolumeObjectName);
        volumeGo.hideFlags = HideFlags.DontSave;
        volumeGo.transform.SetParent(parent, false);

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "RatLab · Blood moon profile";
        _runtimeProfile.hideFlags = HideFlags.DontSave;

        _colorAdjust = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
        _colorAdjust.hideFlags = HideFlags.DontSave;
        _colorAdjust.active = true;
        _colorAdjust.colorFilter.Override(DarkFilter);
        _colorAdjust.postExposure.Override(DarkExposure);
        _colorAdjust.contrast.Override(DarkContrast);

        _vignette = _runtimeProfile.Add<Vignette>(overrides: false);
        _vignette.hideFlags = HideFlags.DontSave;
        _vignette.active = true;
        _vignette.color.Override(VignetteBloodColor);
        _vignette.intensity.Override(DarkVignette);
        _vignette.smoothness.Override(0.45f);

        _shadows = _runtimeProfile.Add<HDShadowSettings>(overrides: false);
        _shadows.hideFlags = HideFlags.DontSave;
        _shadows.maxShadowDistance.Override(MoonShadowDistance);
        _shadows.cascadeShadowSplitCount.Override(MoonShadowCascades);

        _volume = volumeGo.AddComponent<Volume>();
        _volume.hideFlags = HideFlags.DontSave;
        _volume.isGlobal = true;
        _volume.priority = BloodMoonVolumePriority;
        _volume.weight = 1f;
        _volume.sharedProfile = _runtimeProfile;
    }

    private static void CleanupBloodMoonVolume()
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

    private static void BuildMoon(GameObject[] roots, Transform parent)
    {
        var stock = Array.Find(roots, go => go && go.name == "Directional Moon Light");
        if (!stock)
            throw new InvalidOperationException("Directional Moon Light not found for storm cycle.");
        var moon = Object.Instantiate(stock, parent).GetComponent<Light>();
        moon.name = MoonObjectName;
        moon.transform.rotation = MoonRise;
        moon.useColorTemperature = false;
        moon.color = MoonCrimsonColor;
        moon.intensity *= MoonStrength;
        moon.enabled = true;
        // 原版只在点亮时画一次阴影，人一走动窗影就错位。
        moon.GetComponent<HDAdditionalLightData>().shadowUpdateMode = ShadowUpdateMode.EveryFrame;
    }

    // 原版每隔 30～200 秒随机打一次雷。在这张图上雷声就是要变暗，那种只响不黑的先停掉，离开时接着走。
    private static readonly AccessTools.FieldRef<GameManager, float> StockThunder =
        AccessTools.FieldRefAccess<GameManager, float>("thunderTimer");

    private static void HoldStockThunder()
    {
        _stockThunder = StockThunder(GameManager.instance);
        StockThunder(GameManager.instance) = float.PositiveInfinity;
    }

    private static void ReleaseStockThunder()
    {
        if (_stockThunder is float left && GameManager.instance)
            StockThunder(GameManager.instance) = left;
        _stockThunder = null;
    }

    private static void BuildFloatingCandles(Scene scene, GameObject[] roots, Transform parent)
    {
        FloatingCandles.Clear();
        var donor = FindCandleDonor(scene, roots);
        if (!donor)
            throw new InvalidOperationException("Missing static-safe Candle donor for storm cycle floating candle sea.");

        var group = new GameObject(CandlesGroupName).transform;
        group.SetParent(parent, false);

        for (int i = 0; i < FloatingCandleSpots.Length; i++)
        {
            var pos = FloatingCandleSpots[i];
            float yaw = (i * 53.7f) % 360f;
            var anchor = new GameObject($"RatLab · Floating candle {i + 1}").transform;
            anchor.SetParent(group, false);
            anchor.SetPositionAndRotation(pos, Quaternion.identity);

            int meshCount = 0;
            foreach (Transform child in donor)
            {
                if (!IsCandleStaticBranch(child))
                    continue;
                var copy = CloneCandleSubtree(child, anchor, ref meshCount);
                if (!copy)
                    continue;
                copy.localPosition = donor.InverseTransformPoint(child.position);
                copy.localRotation = Quaternion.Inverse(donor.rotation) * child.rotation;
                var pScale = donor.lossyScale;
                var cScale = child.lossyScale;
                copy.localScale = new Vector3(
                    Mathf.Abs(pScale.x) > 1e-4f ? cScale.x / pScale.x : cScale.x,
                    Mathf.Abs(pScale.y) > 1e-4f ? cScale.y / pScale.y : cScale.y,
                    Mathf.Abs(pScale.z) > 1e-4f ? cScale.z / pScale.z : cScale.z);
            }

            if (meshCount == 0)
                throw new InvalidOperationException($"Candle donor {donor.name} produced zero static meshes.");

            var bounds = MeasureMeshBounds(anchor);
            float shiftY = pos.y - bounds.min.y;
            if (Mathf.Abs(shiftY) > 0.0005f)
            {
                foreach (Transform sub in anchor)
                    sub.localPosition += Vector3.up * shiftY;
            }
            anchor.rotation = Quaternion.Euler(0f, yaw, 0f);

            float phase = i * 0.87f;
            float bobAmp = 0.055f + (i % 4) * 0.01f;
            float bobSpeed = 0.85f + (i % 5) * 0.14f;
            float tiltAmp = 1.4f + (i % 3) * 0.5f;
            FloatingCandles.Add(new FloatingCandle(anchor, pos, yaw, phase, bobAmp, bobSpeed, tiltAmp));
        }
    }

    private static Transform FindCandleDonor(Scene scene, GameObject[] roots)
    {
        foreach (var go in roots)
        {
            if (!go || go.name != "ReadyTable_2p (2)")
                continue;
            var candidate = go.transform.Find("Candle");
            if (HasUsableCandleBranch(candidate))
                return candidate;
        }

        Transform fallback = null;
        var allCandles = Object.FindObjectsByType<CandleInteractable>(FindObjectsSortMode.None);
        foreach (var candle in allCandles)
        {
            if (!candle || candle.gameObject.scene != scene || !candle.gameObject.activeInHierarchy)
                continue;
            if (!HasUsableCandleBranch(candle.transform))
                continue;
            if (candle.IsOnVar != null && candle.IsOnVar.Value)
                return candle.transform;
            fallback ??= candle.transform;
        }
        return fallback;
    }

    private static bool IsCandleStaticBranch(Transform t) =>
        t && t.gameObject.activeSelf &&
        !t.GetComponent<Light>() &&
        !t.GetComponent<CandleFlicker>() &&
        !t.GetComponent<CandleInteractable>() &&
        !t.GetComponent<Unity.Netcode.NetworkObject>() &&
        !t.GetComponent<Rigidbody>();

    private static bool HasUsableCandleBranch(Transform candle)
    {
        if (!candle || !candle.gameObject.activeInHierarchy)
            return false;
        foreach (Transform child in candle)
        {
            if (!IsCandleStaticBranch(child))
                continue;
            foreach (var mf in child.GetComponentsInChildren<MeshFilter>(false))
            {
                if (!mf || !mf.sharedMesh || mf.GetComponent<Light>() || mf.GetComponent<CandleFlicker>())
                    continue;
                if (mf.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch && mr.sharedMaterial)
                    return true;
            }
        }
        return false;
    }

    private static Transform CloneCandleSubtree(Transform source, Transform parent, ref int meshCount)
    {
        if (!IsCandleStaticBranch(source))
            return null;

        var copy = new GameObject($"RatLab · {source.name}").transform;
        copy.SetParent(parent, false);
        copy.localPosition = source.localPosition;
        copy.localRotation = source.localRotation;
        copy.localScale = source.localScale;

        if (source.TryGetComponent<MeshFilter>(out var mf) && mf.sharedMesh &&
            source.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch)
        {
            var mats = NativeRoomLights.Materials(mr);
            bool validMats = mats != null && mats.Length > 0;
            if (validMats)
            {
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i])
                    {
                        validMats = false;
                        break;
                    }
                }
            }
            if (validMats)
            {
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var dst = copy.gameObject.AddComponent<MeshRenderer>();
                dst.sharedMaterials = mats;
                dst.renderingLayerMask = mr.renderingLayerMask;
                dst.shadowCastingMode = ShadowCastingMode.Off;
                dst.receiveShadows = false;
                dst.forceRenderingOff = false;
                dst.allowOcclusionWhenDynamic = false;
                meshCount++;
            }
        }

        foreach (Transform child in source)
            CloneCandleSubtree(child, copy, ref meshCount);
        return copy;
    }

    private static void BuildBloodMoonLights(GameObject[] roots, Transform parent)
    {
        BloodMoonLights.Clear();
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
            throw new InvalidOperationException("Unexpected OfficePoint light donor for storm cycle blood moon lights.");

        var group = new GameObject(LightsGroupName).transform;
        group.SetParent(parent, false);
        float baseIntensity = Mathf.Max(0.5f, source.intensity);

        for (int i = 0; i < BloodMoonLightSpecs.Length; i++)
        {
            var spec = BloodMoonLightSpecs[i];
            var copy = Object.Instantiate(source, spec.Position, Quaternion.identity, group);
            copy.name = spec.Name;
            copy.type = LightType.Point;
            copy.useColorTemperature = false;
            copy.color = spec.Color;
            copy.intensity = baseIntensity * spec.Strength;
            copy.range = spec.Range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
            {
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
            }
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            BloodMoonLights.Add(new BloodMoonLight(copy, copy.intensity, i * 1.13f, spec.Flickers));
        }
    }

    private static void UpdateFloatingCandles()
    {
        for (int i = 0; i < FloatingCandles.Count; i++)
        {
            var c = FloatingCandles[i];
            if (!c.Anchor)
                continue;
            double t = _animTime * c.BobSpeed + c.Phase;
            float dy = (float)Math.Sin(t) * c.BobAmp;
            float rx = (float)Math.Sin(t * 0.71d + 1.1d) * c.TiltAmp;
            float rz = (float)Math.Cos(t * 0.63d + 2.3d) * c.TiltAmp;
            c.Anchor.SetPositionAndRotation(
                new Vector3(c.BasePos.x, c.BasePos.y + dy, c.BasePos.z),
                Quaternion.Euler(rx, c.BaseYaw, rz));
        }
    }

    private static void FlickerCandleLights()
    {
        foreach (var entry in BloodMoonLights)
            if (entry.Flickers)
                entry.Light.intensity = entry.Intensity * (1f + 0.06f *
                    (float)(Math.Sin(_animTime * 4.3d + entry.Phase) * Math.Cos(_animTime * 2.1d + entry.Phase * 0.5d)));
    }

    private static void ApplyWarningWave(float warningElapsed)
    {
        // 预警灯使用单频 1.5 Hz 脉动。WCAG 2.2 2.3.1 与 XAG 118 还需评估整个画面。
        float wave = 0.80f + 0.20f * Mathf.Sin(2f * Mathf.PI * 1.5f * warningElapsed);
        foreach (var (light, intensity) in WarningLamps)
        {
            if (light && light.enabled)
                light.intensity = intensity * wave;
        }
    }

    // 联机直接使用房主时钟，迟到或掉帧后按当前相位补齐。单练从建图时开始亮场。
    private static void UpdateCycle(bool initial)
    {
#if RATLAB_PRACTICE
        if (!initial)
            _animTime += Time.deltaTime;
#else
        var net = Unity.Netcode.NetworkManager.Singleton;
        if (!net || !net.IsListening || net.ShutdownInProgress)
            return;
        _animTime = net.ServerTime.Time;
#endif
        var (next, elapsed) = StormClock.At(_animTime);
        if (initial || next != _phase)
        {
            _phase = next;
            RestoreWarningLamps();
            SetBlackout(_phase == StormPhase.Dark);
            if (_phase == StormPhase.Warning)
                CaptureWarningLamps();
            // 雷声只在变暗时响，听见雷就是要黑了。进图时已经黑着的不补雷。
            else if (_phase == StormPhase.Dark && !initial && GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen)
                TriggerTransitionCue();
        }
        if (_phase == StormPhase.Warning)
            ApplyWarningWave((float)elapsed);
        if (_phase != StormPhase.Dark)
            return;
        UpdateFloatingCandles();
        FlickerCandleLights();
    }

    private sealed class StormDriver : MonoBehaviour
    {
        private void Update()
        {
            if (_driver != this || !Active)
                return;
            if (_safePulseRemaining > 0f)
            {
                _safePulseRemaining = Mathf.Max(0f, _safePulseRemaining - Time.deltaTime);
                if (_safePulseRemaining <= 0f && _pulseOverlay)
                    _pulseOverlay.enabled = false;
            }
            var game = GameManager.instance;
            if (!game || game.CurrentGameState == null || game.CurrentGameState.Value != GameState.InGame)
                return;
            UpdateCycle(initial: false);
        }

        private void OnDestroy()
        {
            if (_driver != this)
                return;
            try
            {
                RestoreAllState();
            }
            finally
            {
                ClearState();
            }
        }
    }

    private sealed class SafePulseOverlay : MonoBehaviour
    {
        private void OnGUI()
        {
            if (_pulseOverlay != this || !Active || _safePulseRemaining <= 0f)
            {
                enabled = false;
                return;
            }
            var evt = Event.current;
            if (evt == null || evt.type != EventType.Repaint)
                return;

            // 关闭打雷时的柔和冷暗脉冲，绝不硬闪。
            float t = Mathf.Clamp01(_safePulseRemaining / SafePulseDuration);
            float alpha = 0.18f * Mathf.Sin(t * Mathf.PI);
            var previousColor = GUI.color;
            int previousDepth = GUI.depth;
            try
            {
                GUI.depth = -100;
                GUI.color = new Color(0.08f, 0.02f, 0.05f, alpha);
                GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
            }
            finally
            {
                GUI.color = previousColor;
                GUI.depth = previousDepth;
            }
        }

        private void OnDestroy()
        {
            enabled = false;
            if (_pulseOverlay == this)
                _pulseOverlay = null;
        }
    }
}
