using System.Collections.Generic;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static (Volume Effect, VolumeProfile Profile) _lastFlood;

    private static IEnumerable<object> WalkWaterline(Volume effect)
    {
        if (!Exercises.Mice[0].IsControlled)
        {
            Room.Assist(Key.V);
            yield return null;
        }
        var rat = Exercises.Mice[0];
        var keyboard = Keyboard.current;
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        // 从 FloodChecks 的前厅取景点选一条没有桌腿的直路。只摆起点，之后全程按走路键。
        float x = System.Array.Find(new[] { 2.6f, 9.3f, 12.3f }, lane =>
            !Physics.CheckCapsule(new Vector3(lane, .125f, 3.2f), new Vector3(lane, .125f, 7f),
                .1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore));
        Require(x != 0f && rat.IsControlled, "clear walking lane across the sloping waterline");
        rat.TeleportTo(new Vector3(x, .125f, 3.2f), Quaternion.identity);
        Physics.SyncTransforms();
        Exercises.SnapView();
        yield return new WaitForSecondsRealtime(.5f);

        // 取同一帧的水面、原版镜头和后处理权重。普通 Update 看到的是上一帧的镜头。
        var probe = effect.gameObject.AddComponent<MirrorPoseProbe>();
        float wave = NativeFloodSurface.WaveHeight;
        float depth = 0, entry = -1;
        bool early = false, jumped = false;
        void Sample()
        {
            var eye = GameCamera.instance.Cam.transform.position;
            depth = NativeFloodSurface.TryHeight(eye, out float height) ? height - eye.y : float.NaN;
            jumped |= jump.IsPressed();
            if (entry < 0 && depth > 0)
                entry = effect.weight;
            else if (entry < 0)
                early |= effect.weight > 0;
        }
        probe.Sample = Sample;
        yield return null;
        Require(depth < 0 && effect.weight == 0 && rat.IsGroundedVar.Value, "grounded rat starts above water");
        foreach (bool into in new[] { true, false })
        {
            try
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(into ? Key.W : Key.S));
                float until = Time.realtimeSinceStartup + 6f;
                // 走过两倍浪高再松键，避免停在波峰和波谷交替的位置。
                while ((into ? depth < 2 * wave : depth > -2 * wave) && Time.realtimeSinceStartup < until)
                {
                    probe.Sample = Sample;
                    yield return null;
                }
            }
            finally { InputSystem.QueueStateEvent(keyboard, new KeyboardState()); }
            yield return new WaitForSecondsRealtime(.4f);
            probe.Sample = Sample;
            yield return null;
            Require(!jumped && !early && entry > 0 && rat.IsGroundedVar.Value &&
                (into ? depth >= wave && effect.weight == 1f : depth < 0 && effect.weight == 0f),
                $"waterline walk into={into} depth={depth:F4} entry={entry:F4} weight={effect.weight:F3}");
        }
        Object.Destroy(probe);
    }

    private static IEnumerable<object> CheckMap(string id, bool retry)
    {
        var game = GameManager.instance;
        if (_lastFlood.Effect is not null)
        {
            Require(!_lastFlood.Effect && !_lastFlood.Profile, "leaving the flooded restaurant removes its underwater effect");
            _lastFlood = default;
        }
        byte code = TestCatalog.ActiveReorder;
        bool placed = id switch
        {
            "tour-original" => MapTour.Original && !NativeReorder.Active,
            "rooms.random-reorder" => ShortcutRoute.Selected(ShortcutRoute.RandomReorder + 1, 0, code, 0) &&
                ShortcutRoute.ReorderLayout(code) == NativeReorder.Layout,
            // 16、22 都归入「每晚都不一样」，单练仍须加载各自的原房型和实物。
            "reorder-openkitchen" => code == 25 && ShortcutRoute.IsFurniture(code) &&
                NativeOpenKitchen.Active && !NativeClosingTime.Active,
            "reorder-closing" => code == 31 && ShortcutRoute.IsFurniture(code) &&
                NativeClosingTime.Active && NativeOpenKitchen.Active,
            "reorder-anomaly" => NativeGravityAnomaly.Active,
            "reorder-mirror" => NativeMirrorHall.Active && NativeMirrorHall.MirroredPropCount > 0,
            "reorder-flooded" => NativeFloodedBistro.Active && NativeFloodedBistro.Sunk == 0f,
            "reorder-unfinished" => NativeUnfinishedDiner.Active && NativeUnfinishedDiner.Half == 0,
            "reorder-storm" => NativeStormCycle.Active && !GameObject.Find(NativeStormCycle.DarkGroupName),
            _ => false
        };
        Require(placed && MapTour.Active && NativeReorder.Layout == ReorderLab.ActiveLayout &&
            !ReorderLab.Scoring && game.InTestModeVar.Value, $"free restaurant {id} retry={retry} code={code} layout={NativeReorder.Layout}");
        var keys = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("Restaurant keys")
            ?.GetComponent<TextMeshProUGUI>();
        Require(keys && keys.isActiveAndEnabled && !keys.isTextTruncated && !keys.isTextOverflowing &&
            keys.text == MapTour.Controls(TestCatalog.CurrentTitle), $"visible tour keys {id}");

        // 随机项只核对实际抽到的布局和提示。各图的按键与重开由手选入口复核。
        if (id == "rooms.random-reorder")
            yield break;
        if (NativeFloodedBistro.Active)
        {
            var effect = GameObject.Find(NativeFloodUnder.VolumeName).GetComponent<Volume>();
            var vignette = GameCamera.instance.VignetteVolume;
            Require(effect.isActiveAndEnabled && effect.isGlobal && effect.sharedProfile &&
                (!vignette || vignette.gameObject.layer == effect.gameObject.layer) &&
                effect.sharedProfile.TryGet(out ColorAdjustments grade) && grade.colorFilter.overrideState &&
                grade.colorFilter.value.r < grade.colorFilter.value.g, "active underwater tint on the camera effects layer");
            _lastFlood = (effect, effect.sharedProfile);
            if (!retry)
                foreach (var wait in WalkWaterline(effect))
                    yield return wait;
        }
        if (MapTour.Original || NativeFloodedBistro.Active)
        {
            var first = game.GetControlledPlayerController();
            Room.Assist(Key.V);
            yield return null;
            var other = game.GetControlledPlayerController();
            Require(other && other.IsControlled && (first is ChefController) != (other is ChefController),
                $"V switches sides on {id}");
            Room.Assist(Key.T);
            yield return null;
            var at = other.CharacterController.bounds.center;
            Require(at.x > 2f && at.x < 13f && at.z > 2f && at.z < 6f, $"T reaches the dining hall on {id}");
            Room.Assist(Key.V);
            yield return null;
            Require(first.IsControlled && !other.IsControlled, $"V returns to the first player on {id}");
        }

        int stars = game.RestaurantRatingVar.Value;
        if (NativeFloodedBistro.Active)
        {
            float low = NativeFloodedBistro.Surface(NativeFloodedBistro.Bow);
            Room.Assist(Key.G);
            yield return null;
            Require(NativeFloodedBistro.Sunk == 1f && NativeFloodedBistro.Surface(NativeFloodedBistro.Bow) > low,
                "G raises the water");
            // 第一次在高水位直接重开，第二次试退水。
            if (retry)
            {
                Room.Assist(Key.G);
                yield return null;
                Require(NativeFloodedBistro.Sunk == 0f, "G lowers the water");
            }
        }
        else if (NativeStormCycle.Active)
        {
            Room.Assist(Key.G);
            yield return null;
            var dark = GameObject.Find(NativeStormCycle.DarkGroupName);
            Require(dark && dark.activeInHierarchy, "G starts the blood moon");
            Room.Assist(Key.G);
            yield return null;
            Require(dark && !dark.activeSelf, "G restores the restaurant lights");
        }
        else if (NativeUnfinishedDiner.Active)
        {
            bool east = NativeUnfinishedDiner.EastWhite;
            Room.Assist(Key.G);
            yield return null;
            Require(NativeUnfinishedDiner.EastWhite != east, "G swaps the clay furniture");
        }
        Require(game.RestaurantRatingVar.Value == stars, $"{id} previews preserve the score");
    }
}
