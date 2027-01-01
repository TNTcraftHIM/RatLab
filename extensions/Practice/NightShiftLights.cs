#if RATLAB_TRIALS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 只在原餐厅练习。真开关连着原来的灯、拨杆和补光，移低后仍由鼠的原版交互去按。
internal sealed class NightShiftLights
{
    private sealed class Circuit
    {
        internal readonly LightSwitchInteractable Switch;
        internal readonly Vector3 Home;
        internal readonly bool Initial;
        internal readonly Rect Area;
        internal bool BeforeCut, Last;

        internal Circuit(string name, Rect area)
        {
            Switch = GameObject.Find("/" + name)?.GetComponent<LightSwitchInteractable>();
            if (!Switch || !Switch.isActiveAndEnabled || !Switch.IsSpawned || !Switch.IsServer)
                throw new InvalidOperationException($"Missing restaurant switch {name}.");
            Home = Switch.transform.position;
            Initial = Switch.LightOnVar.Value;
            Area = area;
        }
    }

    // 取 RoomStations 的原图墙轴。大厅没有自己的开关，单独收起大厅和吧台的吊灯。
    private readonly Circuit[] _rooms =
    {
        new("LightSwitch (1)", Rect.MinMaxRect(-14, -7, -6, 3)),
        new("LightSwitch", Rect.MinMaxRect(-6, -13, 2, 3)),
        new("LightSwitch (2)", Rect.MinMaxRect(-6, -23, 2, -13)),
        new("LightSwitch (4)", Rect.MinMaxRect(6, -19, 12, -11))
    };
    private readonly List<(Lamp Lamp, Material Bulb, bool Sound)> _hall = new();
    private Light _fill;
    internal LightSwitchInteractable Office => _rooms[0].Switch;

    internal void Lower()
    {
        foreach (var room in _rooms)
        {
            // Build 27255890 的墙脚线、厨房灭火器箱和储藏室蛋黄酱瓶。落点待试玩。
            var point = room.Home;
            point.y = .30f;
            if (room.Switch.name == "LightSwitch")
                point.z = -2.04f;
            if (room.Switch.name == "LightSwitch (2)")
                point.x = -2.4f;
            room.Switch.transform.position = point - room.Switch.transform.right * .04f;
        }
        Physics.SyncTransforms();
    }

    internal void Cut(ChefController chef, RatController mouse)
    {
        foreach (var room in _rooms)
        {
            room.BeforeCut = room.Switch.LightOnVar.Value;
            room.Last = false;
            room.Switch.LightOnVar.Value = false;
        }
        // 不碰鼠窝、任务蜡烛和两种视角的随身灯。原版大厅灯都是独立根物件。
        foreach (var lamp in Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None))
        {
            if (lamp.transform.parent || !lamp.MyLight.isActiveAndEnabled ||
                _rooms.Any(room => room.Switch.LinkedLamps.Contains(lamp)))
                continue;
            _hall.Add((lamp, lamp.BulbRenderer.sharedMaterial, lamp.SoundEmitter.IsPlaying()));
            lamp.SetOn(false);
        }

        // 厨师本机的暗处补光。色温和强度借鼠的近身灯，范围沿用手电。亮度待试玩。
        _fill = new GameObject("RatLab · Night watch").AddComponent<Light>();
        _fill.type = LightType.Point;
        _fill.transform.SetParent(chef.CameraPositionTransform, false);
        _fill.shadows = LightShadows.None;
        _fill.renderingLayerMask = chef.FlashlightLight.renderingLayerMask;
        _fill.color = mouse.MyFpsLight.color;
        _fill.intensity = mouse.MyFpsLight.intensity;
        _fill.range = chef.FlashlightLight.range;
        _fill.gameObject.AddComponent<HDAdditionalLightData>().affectsVolumetric = false;
    }

    internal void ShowChefLight(bool show) => _fill.enabled = show;

    internal LightSwitchInteractable SwitchAt(Vector3 point)
    {
        foreach (var room in _rooms)
            if (room.Area.Contains(new Vector2(point.x, point.z)))
                return room.Switch;
        return null;
    }

    // 门边先看原版交互实际选中了哪一只，没瞄准时才按鼠所在的房间提示。
    internal LightSwitchInteractable ForMouse(RatController mouse)
    {
        foreach (var action in mouse.PossibleInteractables)
            if (action is LightSwitchInteractable control)
                return control;
        return SwitchAt(mouse.CharacterController.transform.position);
    }

    // 练习房里只有一个人。对照本机实际选中的开关和这次由灭到亮的变化，厨师自己按的不算。
    internal LightSwitchInteractable TurnedOnHere(RatController mouse, Vector3 chef)
    {
        foreach (var room in _rooms)
        {
            bool on = room.Switch.LightOnVar.Value;
            bool lit = on && !room.Last;
            room.Last = on;
            if (lit && mouse.IsControlled && mouse.PossibleInteractables.Contains(room.Switch) &&
                SwitchAt(chef) == room.Switch)
                return room.Switch;
        }
        return null;
    }

    internal void RestorePower()
    {
        if (_fill)
        {
            _fill.enabled = false;
            Object.Destroy(_fill.gameObject);
            _fill = null;
        }
        foreach (var (lamp, bulb, sound) in _hall)
            if (lamp)
            {
                lamp.MyLight.enabled = true;
                lamp.BulbRenderer.sharedMaterial = bulb;
                if (sound)
                    lamp.SoundEmitter.Play();
            }
        _hall.Clear();
        // 只补回发动时关掉的灯。鼠刚刚点亮的那间保留到离课。
        foreach (var room in _rooms)
            if (room.BeforeCut && Writable(room.Switch))
                room.Switch.LightOnVar.Value = true;
    }

    internal void End()
    {
        RestorePower();
        foreach (var room in _rooms)
            if (room.Switch)
            {
                room.Switch.transform.position = room.Home;
                if (Writable(room.Switch))
                    room.Switch.LightOnVar.Value = room.Initial;
            }
        Physics.SyncTransforms();
    }

    private static bool Writable(LightSwitchInteractable control) =>
        control && control.IsSpawned && control.NetworkManager && control.NetworkManager.IsListening &&
        !control.NetworkManager.ShutdownInProgress;
}
#endif
