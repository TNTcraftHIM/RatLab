using System.Collections.Generic;
using System.Linq;
using FMOD.Studio;
using FMODUnity;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>沉船餐厅的水花。各端跟着自己听到的原版脚步判断，不发联机消息。</summary>
[HarmonyPatch]
internal static class NativeFloodSplash
{
    internal const string DropsName = "RatLab · Flood splash";

    // 原版酒瓶一次喷 0～20 滴，每滴最大 0.25 米，落在脚边是一团糊。改成更多更小的水珠，向上半圈溅开，都待试玩。
    private const int ChefDrops = 40, RatDrops = 16;
    private const float MinDrop = 0.02f, MaxDrop = 0.08f, MinSpeed = 0.8f, MaxSpeed = 2.6f, Fall = 0.8f, Spread = 0.06f;
    // 鼠的湿脚步在 5 米外只比底噪高 8 分贝，放大一倍，待试玩。厨师的本来就响。
    private const float ChefVolume = 1f, RatVolume = 2f;
    private static readonly Color WaterColor = new(0.72f, 0.95f, 1.00f);
    private const float Glow = 0.3f, MaxOnScreen = 0.03f;

    private static ParticleSystem _drops;
    private static Material _material;
    private static Voices _chefSteps, _ratSteps;

    // 全场共用一个发射器，粒子留在世界坐标，不随下一次落点移动。
    internal static void Build(IEnumerable<GameObject> roots, Transform parent)
    {
        var donor = roots.Select(root => root.GetComponentInChildren<FallAnimation>(true)).First(fall => fall).SplashParticles;
        _drops = Object.Instantiate(donor, parent, false);
        _drops.name = DropsName;
        _drops.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);

        var main = _drops.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.loop = main.playOnAwake = true;
        main.startSize = new ParticleSystem.MinMaxCurve(MinDrop, MaxDrop);
        main.startSpeed = new ParticleSystem.MinMaxCurve(MinSpeed, MaxSpeed);
        main.gravityModifier = Fall;
        var shape = _drops.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = Spread;
        shape.rotation = Vector3.left * 90f;
        shape.position = Vector3.zero;
        shape.scale = Vector3.one;
        // 只由脚步手动喷出。水滴 0.4 秒就消失，不必逐滴查碰撞。
        var emission = _drops.emission;
        emission.enabled = false;
        var collision = _drops.collision;
        collision.enabled = false;

        var renderer = _drops.GetComponent<ParticleSystemRenderer>();
        _material = new Material(renderer.sharedMaterial) { name = DropsName, hideFlags = HideFlags.DontSave };
        _material.SetColor("_BaseColor", WaterColor);
        // 厅里很暗，只靠灯照时水珠是黑的。
        _material.SetColor("_EmissiveColor", WaterColor * Glow);
        renderer.sharedMaterial = _material;
        // 鼠的眼睛离地才 0.13 米，不限大小的话自己溅的水珠会糊满屏幕。
        renderer.maxParticleSize = MaxOnScreen;
    }

    internal static void Reset()
    {
        _chefSteps?.Release();
        _ratSteps?.Release();
        _chefSteps = _ratSteps = null;
        if (_material)
            Object.Destroy(_material);
        _material = null;
        _drops = null;
    }

    // 静步和完全隐身由别的前缀拦下这一声。原版没响，水花也不出。
    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.PlayFootstepSound))]
    private static void RatStep(RatController __instance, Vector3 pos, bool __runOriginal)
    {
        if (__runOriginal && _drops && Running(__instance) && Wading(__instance.CharacterController, ref pos, out bool sunk))
            Splash(pos, sunk ? 0 : RatDrops, _ratSteps ??= new Voices(__instance.FootstepSound, RatVolume));
    }

    // 厨师没有冲刺，站直走就有 3.2 米/秒，算跑。蹲走 1.6 米/秒不溅，趴下不能走。
    [HarmonyPostfix, HarmonyPatch(typeof(FootstepPlayer), "PlaySound")]
    private static void ChefStep(FootstepPlayer __instance, ChefController ___chefController, Vector3 pos, bool __runOriginal)
    {
        if (__runOriginal && _drops && ___chefController.MovementStateVar.Value == ChefMovementState.Default &&
            Wading(___chefController.CharacterController, ref pos, out _))
            Splash(pos, ChefDrops, _chefSteps ??= new Voices(__instance.Sound, ChefVolume));
    }

    // 原版每步先加推力再乘阻力，稳定速度是 推力 × 阻力 ÷ (1 − 阻力)。走 1.2、冲刺 1.68 米/秒，门槛取正中间 1.44。
    // 叼着东西时走和冲刺都降到七成，门槛跟着降。
    private static bool Running(RatController rat)
    {
        var gait = rat.Movement;
        float thrust = (gait.Acceleration + gait.SprintAcceleration) / 2f *
            (rat.HeldObject ? gait.HoldingObjectAccelerationRatio : 1f);
        return rat.SyncedVelocity.Value.magnitude > thrust * gait.Drag / (1f - gait.Drag);
    }

    // 脚在水下就出声，头也在水下就只出声、不溅水珠。地板下只算进水的鼠道。
    // 机器厨师的控制器是关着的，取不到 bounds，只能从胶囊尺寸算高低。
    private static bool Wading(CharacterController body, ref Vector3 step, out bool sunk)
    {
        float scale = body.transform.lossyScale.y;
        float middle = body.transform.position.y + body.center.y * scale, half = body.height / 2f * scale + body.skinWidth;
        step.y = NativeFloodedBistro.Surface(step.z);
        sunk = step.y >= middle + half;
        return NativeFloodedBistro.Aboard(step) && step.y > middle - half &&
            (middle > 0f || NativeFloodedBistro.FloodedTunnel(new Vector3(step.x, middle, step.z)));
    }

    private static void Splash(Vector3 at, int drops, Voices steps)
    {
        _drops.Emit(new ParticleSystem.EmitParams { position = at, applyShapeToPosition = true }, drops);
        steps.Play(at);
    }

    /// <summary>原版踩水洼的声音，就是同一个脚步事件把 Surface 拨到 Wet。备好几个实例轮流响，不必每步新建。</summary>
    private sealed class Voices
    {
        // 一声约 0.2 秒，够四五只鼠同时跑，再多就顶掉最早的一声。待试玩。
        private readonly EventInstance[] _ring = new EventInstance[8];
        private int _next;

        internal Voices(EventReference steps, float volume)
        {
            for (int i = 0; i < _ring.Length; i++)
            {
                var voice = RuntimeManager.CreateInstance(steps);
                voice.setParameterByName("Surface", (float)SurfaceType.Water);
                // 只有鼠的脚步事件分走和跑。
                voice.setParameterByName("Run", 1f);
                voice.setVolume(volume);
                _ring[i] = voice;
            }
        }

        internal void Play(Vector3 at)
        {
            var voice = _ring[_next++ % _ring.Length];
            voice.set3DAttributes(at.To3DAttributes());
            voice.setParameterByName("Occlusion", SoundOcclusionManager.GetOcclusion(at).Occlusion);
            voice.start();
        }

        internal void Release()
        {
            foreach (var voice in _ring)
            {
                voice.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                voice.release();
            }
        }
    }
}
