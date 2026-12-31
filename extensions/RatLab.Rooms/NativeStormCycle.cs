using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>血月烛海。灯光和浮烛在各端本地呈现，四组原版开关仍由房主同步。</summary>
internal static class NativeStormCycle
{
    internal enum StormPhase
    {
        Lit,
        Warning,
        Dark
    }

    internal const int Layout = 17;
    internal const string RootName = "RatLab · Storm cycle";
    internal const string VolumeObjectName = "RatLab · Blood moon volume";
    internal const string CandlesGroupName = "RatLab · Floating candles";
    internal const string LightsGroupName = "RatLab · Blood moon lights";
    internal const float BloodMoonVolumePriority = 100f;
    internal const float LitDuration = 22f;
    internal const float WarningDuration = 1.5f;
    internal const float DarkDuration = 14f;
    internal const float CycleDuration = LitDuration + WarningDuration + DarkDuration;

    private const float SafePulseDuration = 0.65f;
    private const float SwitchTolerance = 0.25f;

    private static readonly Color MoonCrimsonColor = new(1.00f, 0.22f, 0.30f);
    private static readonly Color ThunderCrimsonColor = new(0.95f, 0.32f, 0.58f);
    private static readonly Color LitFilterColor = new(1.00f, 0.76f, 0.82f);
    private static readonly Color WarningFilterColor = new(0.97f, 0.68f, 0.79f);
    private static readonly Color DarkFilterColor = new(0.92f, 0.56f, 0.74f);
    private static readonly Color VignetteBloodColor = new(0.28f, 0.03f, 0.08f);
    private static readonly Color CandleAmberColor = new(1.00f, 0.56f, 0.22f);
    private static readonly Color WindowCrimsonColor = new(1.00f, 0.14f, 0.28f);
    private static readonly Color NorthWindowVioletColor = new(0.92f, 0.12f, 0.36f);

    private static readonly (string Name, Vector3 Position)[] SwitchSpecs =
    {
        ("LightSwitch", new Vector3(1.796f, 1.554f, -2.90f)),
        ("LightSwitch (1)", new Vector3(-6.197f, 1.683f, -4.976f)),
        ("LightSwitch (2)", new Vector3(-2.109f, 1.634f, -13.20f)),
        ("LightSwitch (4)", new Vector3(7.795f, 1.527f, -11.201f))
    };

    private static readonly (string Name, Vector3 Position)[] DormantChandelierSpecs =
    {
        ("Lamp (3)", new Vector3(9.253f, 4.628f, -3.010f)),
        ("Lamp (20)", new Vector3(5.504f, 3.277f, -0.846f))
    };

    // 52 盏确定性浮空烛海坐标（32 餐厅 + 10 西南吧厨区 + 10 西北备餐/北厅区），均避开墙体、吊灯与橱柜。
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
        new(0.15f, 2.50f, 5.95f), new(-1.85f, 2.60f, 6.85f)
    };

    private readonly struct BloodMoonLightSpec
    {
        internal readonly string Name;
        internal readonly Vector3 Position;
        internal readonly Color Color;
        internal readonly float Range;
        internal readonly float LitMult;
        internal readonly float DarkMult;
        internal readonly bool Flickers;

        internal BloodMoonLightSpec(string name, Vector3 position, Color color, float range, float litMult, float darkMult, bool flickers)
        {
            Name = name;
            Position = position;
            Color = color;
            Range = range;
            LitMult = litMult;
            DarkMult = darkMult;
            Flickers = flickers;
        }
    }

    // 8 盏无阴影 OfficePoint 氛围灯：5 盏暖琥珀烛海天幕灯 + 3 盏东/北 BigWindow 血月洗墙灯；暗幕下大幅压低至 0.06–0.11× 以保证 sRGB 伽马压缩后 Lit/Dark >= 1.8x。
    private static readonly BloodMoonLightSpec[] BloodMoonLightSpecs =
    {
        new("Candle canopy dining S", new Vector3(8.50f, 3.05f, -6.10f), CandleAmberColor, 8.0f, 0.42f, 0.08f, true),
        new("Candle canopy dining C", new Vector3(9.10f, 3.35f, -0.70f), CandleAmberColor, 9.0f, 0.46f, 0.09f, true),
        new("Candle canopy dining N", new Vector3(8.80f, 3.15f, 4.30f), CandleAmberColor, 8.5f, 0.44f, 0.08f, true),
        new("Candle canopy west S", new Vector3(-2.15f, 2.70f, -5.65f), CandleAmberColor, 7.5f, 0.36f, 0.06f, true),
        new("Candle canopy west N", new Vector3(-1.25f, 2.85f, 4.10f), CandleAmberColor, 7.5f, 0.36f, 0.06f, true),
        new("Blood moon east S", new Vector3(14.10f, 2.65f, -4.80f), WindowCrimsonColor, 9.5f, 0.58f, 0.10f, false),
        new("Blood moon east N", new Vector3(14.10f, 2.65f, 2.80f), WindowCrimsonColor, 9.5f, 0.62f, 0.11f, false),
        new("Blood moon north", new Vector3(6.20f, 2.65f, 7.05f), NorthWindowVioletColor, 9.5f, 0.58f, 0.10f, false)
    };

    private readonly struct SwitchEntry
    {
        internal readonly LightSwitchInteractable Switch;
        internal readonly bool InitialOn;

        internal SwitchEntry(LightSwitchInteractable control, bool initialOn)
        {
            Switch = control;
            InitialOn = initialOn;
        }
    }

    private readonly struct AmbientLampEntry
    {
        internal readonly Lamp Lamp;
        internal readonly bool InitialOn;
        internal readonly Material InitialMaterial;
        internal readonly bool InitialSoundPlaying;
        internal readonly (GameObject Obj, bool ActiveSelf)[] ActiveStates;

        internal AmbientLampEntry(Lamp lamp, bool initialOn, Material initialMaterial,
            bool initialSoundPlaying, (GameObject Obj, bool ActiveSelf)[] activeStates)
        {
            Lamp = lamp;
            InitialOn = initialOn;
            InitialMaterial = initialMaterial;
            InitialSoundPlaying = initialSoundPlaying;
            ActiveStates = activeStates;
        }
    }

    private readonly struct LightTintSnapshot
    {
        internal readonly Light Light;
        internal readonly Color Color;
        internal readonly float Intensity;
        internal readonly bool UseColorTemperature;
        internal readonly float ColorTemperature;
        internal readonly bool RestoreIntensity;

        internal LightTintSnapshot(Light light, bool restoreIntensity)
        {
            Light = light;
            Color = light.color;
            Intensity = light.intensity;
            UseColorTemperature = light.useColorTemperature;
            ColorTemperature = light.colorTemperature;
            RestoreIntensity = restoreIntensity;
        }

        internal void Restore()
        {
            if (!Light)
                return;
            Light.useColorTemperature = UseColorTemperature;
            Light.colorTemperature = ColorTemperature;
            Light.color = Color;
            if (RestoreIntensity)
                Light.intensity = Intensity;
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
        internal readonly float LitIntensity;
        internal readonly float DarkIntensity;
        internal readonly float Phase;
        internal readonly bool Flickers;

        internal BloodMoonLight(Light light, float litIntensity, float darkIntensity, float phase, bool flickers)
        {
            Light = light;
            LitIntensity = litIntensity;
            DarkIntensity = darkIntensity;
            Phase = phase;
            Flickers = flickers;
        }
    }

    private static readonly List<SwitchEntry> Switches = new();
    private static readonly List<AmbientLampEntry> AmbientLamps = new();
    private static readonly List<(Light Light, float Intensity)> WarningLamps = new();
    private static readonly List<FloatingCandle> FloatingCandles = new();
    private static readonly List<BloodMoonLight> BloodMoonLights = new();

    private static GameObject _root;
    private static StormDriver _driver;
    private static Volume _volume;
    private static VolumeProfile _runtimeProfile;
    private static ColorAdjustments _colorAdjust;
    private static Vignette _vignette;
    private static LightTintSnapshot _moonSnapshot;
    private static LightTintSnapshot _thunderSnapshot;
    private static StormPhase _phase;
    private static double _animTime;
    private static float _safePulseRemaining;

    internal static bool Active => _root && _root.activeSelf;
    internal static StormPhase Phase => _phase;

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
            CaptureSwitches(scene);
            CaptureAmbientLamps(scene);
            _root = new GameObject(RootName);
            _driver = _root.AddComponent<StormDriver>();

            BuildBloodMoonVolume(scene, _root.transform);
            ApplySceneLightTints(scene);
            BuildFloatingCandles(scene, _root.transform);
            BuildBloodMoonLights(scene, _root.transform);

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
        plan.Label(new Vector3(12.55f, 0f, -15.75f), () => AnnexNames.Words["rooms.storm-layout"], 4.4f, 1.15f);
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
        RestoreWarningLamps();
        RestoreAmbientLamps();
        RestoreSceneLights();
        CleanupBloodMoonVolume();
        foreach (var entry in Switches)
        {
            if (CanWrite(entry.Switch) && entry.Switch.LightOnVar.Value != entry.InitialOn)
                entry.Switch.LightOnVar.Value = entry.InitialOn;
        }
    }

    private static void ClearState()
    {
        _root = null;
        _driver = null;
        _phase = StormPhase.Lit;
        _animTime = 0d;
        _safePulseRemaining = 0f;
        WarningLamps.Clear();
        FloatingCandles.Clear();
        BloodMoonLights.Clear();
        AmbientLamps.Clear();
        Switches.Clear();
    }

    private static void CaptureSwitches(Scene scene)
    {
        Switches.Clear();
        var active = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsSortMode.None);
        float maxSqr = SwitchTolerance * SwitchTolerance;

        foreach (var (name, target) in SwitchSpecs)
        {
            LightSwitchInteractable match = null;
            foreach (var candidate in active)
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
            Switches.Add(new SwitchEntry(match, match.LightOnVar.Value));
        }
    }

    private static void CaptureAmbientLamps(Scene scene)
    {
        AmbientLamps.Clear();
        var excludedLamps = new HashSet<Lamp>();
        var excludedLights = new HashSet<Light>();
        var capturedLamps = new HashSet<Lamp>();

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

        void AddAmbientLamp(Lamp lamp)
        {
            if (!lamp || !capturedLamps.Add(lamp))
                return;
            var activeStates = new List<(GameObject Obj, bool ActiveSelf)>();
            var seen = new HashSet<GameObject>();
            void RecordChain(Transform node)
            {
                for (var t = node; t; t = t.parent)
                {
                    if (seen.Add(t.gameObject))
                        activeStates.Add((t.gameObject, t.gameObject.activeSelf));
                    if (t == lamp.transform)
                        break;
                }
            }
            RecordChain(lamp.transform);
            RecordChain(lamp.MyLight.transform);
            if (lamp.BulbRenderer)
                RecordChain(lamp.BulbRenderer.transform);
            var initialMaterial = lamp.BulbRenderer ? lamp.BulbRenderer.sharedMaterial : null;
            bool initialSound = lamp.gameObject.activeInHierarchy && lamp.SoundEmitter && lamp.SoundEmitter.IsPlaying();
            AmbientLamps.Add(new AmbientLampEntry(lamp, lamp.MyLight.enabled,
                initialMaterial, initialSound, activeStates.ToArray()));
        }

        foreach (var entry in Switches)
            ExcludeSwitch(entry.Switch, excludedLamps, excludedLights);

        var allSwitches = Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var control in allSwitches)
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

        var allLamps = Object.FindObjectsByType<Lamp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var lamp in allLamps)
        {
            if (!lamp || lamp.gameObject.scene != scene || !lamp.gameObject.activeInHierarchy ||
                !lamp.MyLight || !lamp.MyLight.gameObject.activeInHierarchy)
                continue;
            if (excludedLamps.Contains(lamp) || excludedLights.Contains(lamp.MyLight) ||
                IsExcludedAmbientLamp(lamp))
                continue;
            AddAmbientLamp(lamp);
        }

        foreach (var (name, position) in DormantChandelierSpecs)
        {
            Lamp match = null;
            float bestSqr = float.MaxValue;
            bool ambiguous = false;
            foreach (var lamp in allLamps)
            {
                if (!lamp || lamp.gameObject.scene != scene || lamp.name != name || !lamp.MyLight)
                    continue;
                if (lamp.transform.parent && !lamp.transform.parent.gameObject.activeInHierarchy)
                    continue;
                if (excludedLamps.Contains(lamp) || excludedLights.Contains(lamp.MyLight) ||
                    IsExcludedAmbientLamp(lamp))
                    continue;
                float sqr = (lamp.transform.position - position).sqrMagnitude;
                if (!match)
                {
                    match = lamp;
                    bestSqr = sqr;
                }
                else
                {
                    ambiguous = true;
                    if (sqr < bestSqr)
                    {
                        match = lamp;
                        bestSqr = sqr;
                    }
                }
            }
            if (!match || (ambiguous && bestSqr > SwitchTolerance * SwitchTolerance))
                continue;
            AddAmbientLamp(match);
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

    private static void SetAllSwitches(bool on)
    {
        foreach (var entry in Switches)
        {
            if (CanWrite(entry.Switch) && entry.Switch.LightOnVar.Value != on)
                entry.Switch.LightOnVar.Value = on;
        }
    }

    private static void SetAllAmbientLamps(bool on)
    {
        foreach (var entry in AmbientLamps)
        {
            var lamp = entry.Lamp;
            if (!lamp)
                continue;
            if (on)
            {
                for (int i = entry.ActiveStates.Length - 1; i >= 0; i--)
                {
                    var obj = entry.ActiveStates[i].Obj;
                    if (obj && !obj.activeSelf)
                        obj.SetActive(true);
                }
            }
            if (lamp.MyLight)
                lamp.MyLight.enabled = on;
            if (lamp.BulbRenderer)
            {
                var mat = on ? lamp.OnMaterial : lamp.OffMaterial;
                if (mat)
                    lamp.BulbRenderer.sharedMaterial = mat;
            }
            if (lamp.SoundEmitter)
            {
                if (on && entry.InitialSoundPlaying && lamp.gameObject.activeInHierarchy)
                {
                    if (!lamp.SoundEmitter.IsPlaying())
                        lamp.SoundEmitter.Play();
                }
                else if (!on && lamp.gameObject.activeInHierarchy && lamp.SoundEmitter.IsPlaying())
                {
                    lamp.SoundEmitter.Stop();
                }
            }
        }
    }

    private static void RestoreAmbientLamps()
    {
        foreach (var entry in AmbientLamps)
        {
            var lamp = entry.Lamp;
            if (!lamp)
                continue;
            if (!entry.InitialSoundPlaying && lamp.gameObject.activeInHierarchy && lamp.SoundEmitter && lamp.SoundEmitter.IsPlaying())
                lamp.SoundEmitter.Stop();
            if (lamp.MyLight)
                lamp.MyLight.enabled = entry.InitialOn;
            if (lamp.BulbRenderer && lamp.BulbRenderer.sharedMaterial != entry.InitialMaterial)
                lamp.BulbRenderer.sharedMaterial = entry.InitialMaterial;
            for (int i = 0; i < entry.ActiveStates.Length; i++)
            {
                var (obj, activeSelf) = entry.ActiveStates[i];
                if (obj && obj.activeSelf != activeSelf)
                    obj.SetActive(activeSelf);
            }
            if (entry.InitialSoundPlaying && lamp.SoundEmitter && lamp.gameObject.activeInHierarchy && !lamp.SoundEmitter.IsPlaying())
                lamp.SoundEmitter.Play();
        }
        AmbientLamps.Clear();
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
    }

    private static void CaptureWarningLamps()
    {
        WarningLamps.Clear();
        var seen = new HashSet<Light>();
        foreach (var entry in Switches)
        {
            if (!entry.Switch || entry.Switch.LinkedLamps == null)
                continue;
            foreach (var lamp in entry.Switch.LinkedLamps)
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

    private static void BuildBloodMoonVolume(Scene scene, Transform parent)
    {
        CleanupBloodMoonVolume();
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
            Debug.LogWarning("[RatLab.Rooms] StormCycle: HDRPSettings/Sky and Fog Global Volume not found; spawning standalone blood moon Volume.");

        var volumeGo = new GameObject(VolumeObjectName);
        volumeGo.hideFlags = HideFlags.DontSave;
        volumeGo.transform.SetParent(parent, false);

        _runtimeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        _runtimeProfile.name = "RatLab · Blood moon profile";
        _runtimeProfile.hideFlags = HideFlags.DontSave;

        _colorAdjust = _runtimeProfile.Add<ColorAdjustments>(overrides: false);
        _colorAdjust.hideFlags = HideFlags.DontSave;
        _colorAdjust.active = true;
        _colorAdjust.colorFilter.overrideState = true;
        _colorAdjust.contrast.overrideState = true;
        _colorAdjust.saturation.overrideState = true;

        _vignette = _runtimeProfile.Add<Vignette>(overrides: false);
        _vignette.hideFlags = HideFlags.DontSave;
        _vignette.active = true;
        _vignette.color.overrideState = true;
        _vignette.intensity.overrideState = true;
        _vignette.smoothness.overrideState = true;

        _volume = volumeGo.AddComponent<Volume>();
        _volume.hideFlags = HideFlags.DontSave;
        _volume.isGlobal = true;
        _volume.priority = BloodMoonVolumePriority;
        _volume.weight = 1f;
        _volume.sharedProfile = _runtimeProfile;
    }

    private static void ApplyBloodMoonGrade(StormPhase phase)
    {
        if (_colorAdjust)
        {
            _colorAdjust.colorFilter.value = phase switch
            {
                StormPhase.Dark => DarkFilterColor,
                StormPhase.Warning => WarningFilterColor,
                _ => LitFilterColor
            };
            _colorAdjust.contrast.value = phase switch
            {
                StormPhase.Dark => 18f,
                StormPhase.Warning => 15f,
                _ => 12f
            };
            _colorAdjust.saturation.value = 10f;
        }
        if (_vignette)
        {
            _vignette.color.value = VignetteBloodColor;
            _vignette.intensity.value = phase switch
            {
                StormPhase.Dark => 0.32f,
                StormPhase.Warning => 0.25f,
                _ => 0.20f
            };
            _vignette.smoothness.value = 0.45f;
        }
        if (_moonSnapshot.Light)
        {
            _moonSnapshot.Light.intensity = _moonSnapshot.Intensity * phase switch
            {
                StormPhase.Dark => 0.40f,
                StormPhase.Warning => 0.85f,
                _ => 1.15f
            };
        }
    }

    private static void CleanupBloodMoonVolume()
    {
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

    private static void ApplySceneLightTints(Scene scene)
    {
        RestoreSceneLights();
        var allLights = Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Light moonLight = null;
        Light thunderLight = null;

        foreach (var light in allLights)
        {
            if (!light || light.gameObject.scene != scene)
                continue;
            if (!moonLight && light.name == "Directional Moon Light")
                moonLight = light;
            else if (!thunderLight && light.name == "Thunder" && light.GetComponent<ThunderLight>())
                thunderLight = light;
        }

        if (moonLight)
        {
            _moonSnapshot = new LightTintSnapshot(moonLight, restoreIntensity: true);
            moonLight.useColorTemperature = false;
            moonLight.color = MoonCrimsonColor;
            moonLight.intensity = _moonSnapshot.Intensity * 1.15f;
        }
        else
        {
            Debug.LogWarning("[RatLab.Rooms] StormCycle: Directional Moon Light not found.");
        }

        if (thunderLight)
        {
            _thunderSnapshot = new LightTintSnapshot(thunderLight, restoreIntensity: false);
            thunderLight.useColorTemperature = false;
            thunderLight.color = ThunderCrimsonColor;
        }
        else
        {
            Debug.LogWarning("[RatLab.Rooms] StormCycle: Thunder light not found.");
        }
    }

    private static void RestoreSceneLights()
    {
        _moonSnapshot.Restore();
        _thunderSnapshot.Restore();
        _moonSnapshot = default;
        _thunderSnapshot = default;
    }

    private static void BuildFloatingCandles(Scene scene, Transform parent)
    {
        FloatingCandles.Clear();
        var donor = FindCandleDonor(scene);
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

    private static Transform FindCandleDonor(Scene scene)
    {
        foreach (var go in scene.GetRootGameObjects())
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
                if (mf.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled && !mr.isPartOfStaticBatch &&
                    mr.sharedMaterials != null && mr.sharedMaterials.Length > 0 && mr.sharedMaterials[0])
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

    private static void BuildBloodMoonLights(Scene scene, Transform parent)
    {
        BloodMoonLights.Clear();
        Transform donor = null;
        foreach (var go in scene.GetRootGameObjects())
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
            float litIntensity = baseIntensity * spec.LitMult;
            float darkIntensity = baseIntensity * spec.DarkMult;
            copy.intensity = litIntensity;
            copy.range = spec.Range;
            copy.shadows = LightShadows.None;
            if (copy.TryGetComponent<HDAdditionalLightData>(out var hd))
            {
                hd.EnableShadows(false);
                hd.affectsVolumetric = false;
            }
            copy.enabled = true;
            copy.gameObject.SetActive(true);
            BloodMoonLights.Add(new BloodMoonLight(copy, litIntensity, darkIntensity, i * 1.13f, spec.Flickers));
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

    private static void UpdateBloodMoonLights(double time)
    {
        bool dark = _phase == StormPhase.Dark;
        for (int i = 0; i < BloodMoonLights.Count; i++)
        {
            var entry = BloodMoonLights[i];
            if (!entry.Light)
                continue;
            float target = dark ? entry.DarkIntensity : entry.LitIntensity;
            if (entry.Flickers)
                target *= 1f + 0.06f * (float)(Math.Sin(time * 4.3d + entry.Phase) * Math.Cos(time * 2.1d + entry.Phase * 0.5d));
            entry.Light.intensity = target;
        }
    }

    private static void ApplyWarningWave(float warningElapsed)
    {
        float wave = 0.78f + 0.22f * Mathf.Sin(warningElapsed * 18f) * Mathf.Cos(warningElapsed * 7f);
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
        double elapsed = _animTime % CycleDuration;
        var next = elapsed < LitDuration ? StormPhase.Lit :
            elapsed < LitDuration + WarningDuration ? StormPhase.Warning : StormPhase.Dark;
        if (initial || next != _phase)
        {
            RestoreWarningLamps();
            // 预警期间不覆盖玩家手动开关灯。初次加载只对齐当前光照，不触发雷声。
            if (initial || next != StormPhase.Warning || _phase == StormPhase.Dark)
            {
                bool lit = next != StormPhase.Dark;
                SetAllSwitches(lit);
                SetAllAmbientLamps(lit);
            }
            _phase = next;
            if (_phase == StormPhase.Warning)
                CaptureWarningLamps();
            else if (!initial)
                TriggerTransitionCue();
            ApplyBloodMoonGrade(_phase);
        }
        UpdateFloatingCandles();
        UpdateBloodMoonLights(_animTime);
        if (_phase == StormPhase.Warning)
            ApplyWarningWave((float)(elapsed - LitDuration));
    }

    private sealed class StormDriver : MonoBehaviour
    {
        private void Update()
        {
            if (_driver != this || !Active)
                return;
            if (_safePulseRemaining > 0f)
                _safePulseRemaining = Mathf.Max(0f, _safePulseRemaining - Time.deltaTime);
            UpdateCycle(initial: false);
        }

        private void OnGUI()
        {
            if (_driver != this || !Active || _safePulseRemaining <= 0f)
                return;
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
}
