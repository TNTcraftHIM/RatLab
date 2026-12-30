using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

// 披身时仍是同一件原版持物。只把它的持有点从嘴边移到身体，原版负责拿起和放下。
[HarmonyPatch]
internal static class PropLook
{
    private static readonly Dictionary<Renderer, (bool Off, ShadowCastingMode Shadow)> Hidden = new();
    private static readonly List<Collider> Disabled = new();
    private static RatController _actor;
    private static PickUpInteractable _item;
    private static Rigidbody _body;
    private static bool _kinematic;
    private static RigidbodyInterpolation _interpolation;
    private static Renderer[] _hat;
    private static Vector3 _offset;
    private static Quaternion _rotation;

    internal static void Tick()
    {
        var rat = Puppet.PropActor;
        var item = Puppet.Prop;
        if (!rat || !item || !rat.AllVisuals || !rat.CharacterController || !PropPickup.Held(rat, item))
        {
            Reset();
            return;
        }
        if (rat != _actor || item != _item)
        {
            Reset();
            _actor = rat;
            _item = item;
            _offset = AtFeet(rat.CharacterController, item);
            _rotation = item.transform.rotation;
            _body = item.GetComponent<Rigidbody>();
            if (_body)
            {
                // 保留鼠身碰撞和原版抓鼠交互。让物件自身同时退出碰撞与相机球扫。
                foreach (var part in item.GetComponentsInChildren<Collider>(true))
                    if (part.enabled && part.attachedRigidbody == _body)
                    {
                        Disabled.Add(part);
                        part.enabled = false;
                    }
                _kinematic = _body.isKinematic;
                _interpolation = _body.interpolation;
                if (!_kinematic)
                    _body.linearVelocity = _body.angularVelocity = Vector3.zero;
                _body.isKinematic = true;
                _body.interpolation = RigidbodyInterpolation.None;
            }
            Hide(rat.GetComponentsInChildren<Renderer>(true));
        }

        // 帽子可能在本帧 PlayerController.Update 中换新。语音仍由本人控制。
        var hat = rat.HatHolder ? rat.HatHolder.HatRenderers : null;
        if (hat != _hat)
        {
            _hat = hat;
            if (hat != null)
                Hide(hat);
        }
        if (rat.NameText)
            rat.NameText.text = string.Empty;
        if (rat.SpeakingIcon)
            rat.SpeakingIcon.gameObject.SetActive(false);
        item.HardSetPosition();
    }

    private static void Hide(Renderer[] parts)
    {
        foreach (var part in parts)
        {
            if (!part || Hidden.ContainsKey(part) || part.transform.IsChildOf(_item.transform))
                continue;
            Hidden.Add(part, (part.forceRenderingOff, part.shadowCastingMode));
            part.forceRenderingOff = true;
            part.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    // 同编号食物也有不同的形状与轴心。按当前可见模型的底面落脚，保留它被选中时的朝向。
    private static Vector3 AtFeet(CharacterController rat, PickUpInteractable item)
    {
        var bounds = new Bounds();
        bool found = false;
        foreach (var mesh in item.GetComponentsInChildren<Renderer>())
        {
            if (mesh is not (MeshRenderer or SkinnedMeshRenderer) || !mesh.enabled || mesh.forceRenderingOff ||
                mesh.shadowCastingMode == ShadowCastingMode.ShadowsOnly)
                continue;
            if (found)
                bounds.Encapsulate(mesh.bounds);
            else
                bounds = mesh.bounds;
            found = true;
        }
        var feet = Vector3.up * (rat.bounds.min.y - rat.transform.position.y);
        return found ? feet + item.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) :
            feet + Vector3.up * item.HoldRadius;
    }

    // 原生鼠持物使用弹簧追嘴，不应对这一个跟随身体的运动学刚体继续施力。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.FixedUpdate))]
    private static bool Spring(PickUpInteractable __instance) =>
        !ReferenceEquals(__instance, _item) || !PropPickup.Held(_actor, _item);

    // HardSetPosition 在传送后也会调用。与真碗共用原生平滑后的 AllVisuals 锚点。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), "UpdateTargetPosAndRot")]
    private static bool Target(PickUpInteractable __instance, ref Vector3 ___targetPos, ref Quaternion ___targetRot)
    {
        if (!ReferenceEquals(__instance, _item) || !PropPickup.Held(_actor, _item))
            return true;
        ___targetPos = _actor.AllVisuals.position + _offset;
        ___targetRot = _rotation;
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), "LateUpdate")]
    private static void Follow(RatController __instance)
    {
        if (ReferenceEquals(__instance, _actor))
            Tick();
    }

    internal static void Reset()
    {
        if (ReferenceEquals(_actor, null))
            return;
        if (_body)
        {
            _body.interpolation = _interpolation;
            if (!_item || !_item.IsSpawned || _item.HeldBy == _actor)
                _body.isKinematic = _kinematic;
        }
        foreach (var part in Disabled)
            if (part)
                part.enabled = true;
        Disabled.Clear();
        foreach (var pair in Hidden)
            if (pair.Key)
            {
                pair.Key.forceRenderingOff = pair.Value.Off;
                pair.Key.shadowCastingMode = pair.Value.Shadow;
            }
        Hidden.Clear();
        _actor = null;
        _item = null;
        _body = null;
        _hat = null;
    }
}
