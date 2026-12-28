using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>只借用原房间开关关联的固定照明。副本由扩建根节点统一回收。</summary>
internal static class NativeRoomLights
{
    internal static Material[] Materials(MeshRenderer source)
    {
        var materials = source.sharedMaterials;
        var lamp = source.GetComponentInParent<Lamp>();
        if (lamp && lamp.BulbRenderer == source && lamp.OnMaterial && materials.Length > 0)
            materials[0] = lamp.OnMaterial;
        return materials;
    }

    internal static int Build(Transform root, Bounds source, Vector3 sourceDoor, Vector3 destinationDoor, int yaw)
    {
        var lights = new HashSet<Light>();
        foreach (var control in Object.FindObjectsByType<LightSwitchInteractable>(FindObjectsSortMode.None))
        {
            if (control.gameObject.scene != root.gameObject.scene || !source.Contains(control.transform.position))
                continue;

            // 原开关关灯时会关闭主灯组件并停用整组补光对象。
            // 取开关的原生引用，既不会漏掉熄灭的补光，也不会选中路过的手电或角色灯。
            foreach (var lamp in control.LinkedLamps)
                if (lamp && lamp.gameObject.activeInHierarchy)
                    Select(lamp.MyLight);
            foreach (var node in control.ObjectsToToggle)
                if (node && node.TryGetComponent<Light>(out var light))
                    Select(light);
        }
        if (lights.Count == 0)
            throw new InvalidOperationException("No restaurant lighting found in the source room.");

        var group = new GameObject("RatLab · Native lights");
        group.SetActive(false);
        group.transform.SetParent(root, false);
        var rotation = Quaternion.Euler(0f, yaw, 0f);
        foreach (var light in lights)
        {
            var pose = light.transform;
            var point = destinationDoor + rotation * (pose.position - sourceDoor);
            var copy = Object.Instantiate(light, point, rotation * pose.rotation, group.transform);
            copy.enabled = true;
            copy.gameObject.SetActive(true);
        }
        group.SetActive(true);
        return lights.Count;

        void Select(Light light)
        {
            if (!light || light.gameObject.scene != root.gameObject.scene || !source.Contains(light.transform.position))
                return;
            // Instantiate(Component) 会复制整棵子树。只允许 Transform、Light 和 HDRP 数据三个组件。
            if (light.type is not (LightType.Point or LightType.Spot) || light.transform.childCount != 0 ||
                !light.GetComponent<HDAdditionalLightData>() || light.GetComponents<Component>().Length != 3)
                throw new InvalidOperationException($"Unexpected restaurant light components on {light.name}.");
            lights.Add(light);
        }
    }
}
