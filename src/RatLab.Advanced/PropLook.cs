using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

// 各端只移动本局的同一件原版持物。配对帧、持有引用和物权都到齐后才遮住鼠。
[HarmonyPatch]
internal static class PropLook
{
    private static readonly Dictionary<Renderer, (bool Off, ShadowCastingMode Shadow)> Hidden = new();
    private static readonly List<Collider> Disabled = new();
    private static readonly List<GameObject> Unmarked = new();
    private static readonly List<(Renderer Mesh, bool Off)> Worn = new();
    // 离物品表面这么近时，画面里只剩被镜头灯照白的一片。练习房贴墙逐档拍图定的。
    private const float ViewClearance = .2f;
    private static readonly int Marked = LayerMask.NameToLayer("Item"), Plain = LayerMask.NameToLayer("ItemNoHighlight");
    private static RatController _actor;
    private static PickUpInteractable _item;
    private static Rigidbody _body;
    private static bool _kinematic;
    private static RigidbodyInterpolation _interpolation;
    private static Renderer[] _hat;
    private static Vector3 _offset;
    private static Quaternion _rotation;
    private static (RatController Actor, PickUpInteractable Item, float Until) _released;

    internal static void Tick()
    {
        if (!ReferenceEquals(_released.Item, null) && !AwaitingDrop(_released.Item))
            _released = default;
        var rat = Puppet.PropActor;
        if (!rat && ReferenceEquals(_actor, null))
            return;
        var item = Puppet.Prop;
        if (!rat || !item || !rat.AllVisuals || !rat.CharacterController || !PropPickup.Held(rat, item) ||
            !Puppet.IsPropActor(rat))
        {
            Reset();
            return;
        }
        if (rat != _actor || item != _item)
        {
            Reset();
            _released = default;
            _actor = rat;
            _item = item;
            _offset = AtFeet(rat.CharacterController, item);
            foreach (var mesh in item.GetComponentsInChildren<Renderer>())
                if (mesh is MeshRenderer or SkinnedMeshRenderer)
                    Worn.Add((mesh, mesh.forceRenderingOff));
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
            // 原版给 Item 层的东西描白边，隔着遮挡也画。披着的这件一直在画面正中，只在本人这台电脑上换到不描边的层。
            if (rat.IsControlled)
                foreach (var part in item.GetComponentsInChildren<Transform>(true))
                    if (part.gameObject.layer == Marked)
                    {
                        Unmarked.Add(part.gameObject);
                        part.gameObject.layer = Plain;
                    }
        }

        // 帽子可能在本帧 PlayerController.Update 中换新。语音仍由本人控制。
        var hat = rat.HatHolder ? rat.HatHolder.HatRenderers : null;
        if (hat != _hat)
        {
            _hat = hat;
            if (hat != null)
                Hide(hat);
        }
        if (rat.NameText && !string.IsNullOrEmpty(rat.NameText.text))
            rat.NameText.text = string.Empty;
        if (rat.SpeakingIcon && rat.SpeakingIcon.gameObject.activeSelf)
            rat.SpeakingIcon.gameObject.SetActive(false);
        item.HardSetPosition();
    }

    // 贴着墙时镜头会被推到物品跟前。只在本人屏幕上先不画它，别人看到的不变。
    internal static void ClearView(Vector3 camera)
    {
        bool near = false;
        foreach (var (mesh, _) in Worn)
            near |= mesh && mesh.bounds.SqrDistance(camera) < ViewClearance * ViewClearance;
        foreach (var (mesh, off) in Worn)
            if (mesh)
                mesh.forceRenderingOff = near || off;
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

    // 客机可能先收解除帧，后收原版放手。只拦旧持有者的对齐，不让物品又跳到嘴边。
    private static bool AwaitingDrop(PickUpInteractable item) =>
        ReferenceEquals(item, _released.Item) && Time.unscaledTime < _released.Until &&
        LocalView.HasRoles && PropPickup.Held(_released.Actor, item) && item.IsOwner;

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.HardSetPosition))]
    private static bool Align(PickUpInteractable __instance) => !AwaitingDrop(__instance);

    // 原生鼠持物使用弹簧追嘴，不应对这一个跟随身体的运动学刚体继续施力。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.FixedUpdate))]
    private static bool Spring(PickUpInteractable __instance) =>
        !AwaitingDrop(__instance) && (!ReferenceEquals(__instance, _item) || __instance.HeldBy != _actor);

    // HardSetPosition 在传送后也会调用。与真碗共用原生平滑后的 AllVisuals 锚点。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), "UpdateTargetPosAndRot")]
    private static bool Target(PickUpInteractable __instance, ref Vector3 ___targetPos, ref Quaternion ___targetRot)
    {
        if (!ReferenceEquals(__instance, _item) || !PropPickup.Held(_actor, _item) || !_actor.AllVisuals)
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
        if (!ReferenceEquals(_released.Item, null) && !LocalView.HasRoles)
            _released = default;
        if (ReferenceEquals(_actor, null))
            return;
        if (LocalView.HasRoles && _actor && !_actor.IsServer && _actor.IsOwner && PropPickup.Held(_actor, _item))
            _released = (_actor, _item, Time.unscaledTime + .25f);
        if (_body)
        {
            _body.interpolation = _interpolation;
            // 持有关系也可能先变：厨师手里保持运动学，落地和换手后按原版当前持有人恢复。
            var holder = _item && _item.IsSpawned ? _item.HeldBy : null;
            _body.isKinematic = !_item || !_item.IsSpawned || holder == _actor ? _kinematic : holder is ChefController;
        }
        foreach (var part in Disabled)
            if (part)
                part.enabled = true;
        Disabled.Clear();
        foreach (var (mesh, off) in Worn)
            if (mesh)
                mesh.forceRenderingOff = off;
        Worn.Clear();
        foreach (var part in Unmarked)
            if (part)
                part.layer = Marked;
        Unmarked.Clear();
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
