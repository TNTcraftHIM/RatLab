using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

// 仅厨师本机替换持物外观。原物的碰撞、拾取、投毒和入窝判定始终由原版负责。
internal static class PackLook
{
    private static readonly List<Parcel> Shown = new();
    private static Mesh _mesh;
    private static Material _paper;
    private static float _scale;
    private static Vector3 _center;
    private static double _searchedUntil;

    private sealed class Parcel
    {
        internal readonly PickUpInteractable Item;
        internal readonly Transform Model;
        internal bool Visible;
        private readonly List<Renderer> _hidden = new();

        internal Parcel(PickUpInteractable item)
        {
            Item = item;
            var model = new GameObject("RatLab · Parcel");
            Model = model.transform;
            Model.localScale = Vector3.one * _scale;
            model.AddComponent<MeshFilter>().sharedMesh = _mesh;
            model.AddComponent<MeshRenderer>().sharedMaterial = _paper;

            // 预订牌的字在另外两个子物体上。只恢复本次亲自隐藏的渲染器。
            foreach (var part in item.GetComponentsInChildren<Renderer>(true))
                if (part && !part.forceRenderingOff)
                {
                    _hidden.Add(part);
                    part.forceRenderingOff = true;
                }
        }

        internal void Remove()
        {
            foreach (var part in _hidden)
                if (part)
                    part.forceRenderingOff = false;
            if (Model)
            {
                Model.gameObject.SetActive(false);
                Object.Destroy(Model.gameObject);
            }
        }
    }

    // 餐厅货架的米袋只有一张网格。借用共享资源，不搬走原件，也不复制它的碰撞体。
    private static bool FindBag(double until)
    {
        if (_mesh && _paper)
            return true;
        if (_searchedUntil == until)
            return false;
        _searchedUntil = until;
        var bag = GameObject.Find("rice") ?? GameObject.Find("rice (1)");
        if (!bag || !bag.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
            !bag.TryGetComponent<MeshRenderer>(out var renderer) || renderer.isPartOfStaticBatch ||
            !renderer.sharedMaterial || filter.sharedMesh.bounds.size.z <= 0)
            return false;
        _mesh = filter.sharedMesh;
        _paper = renderer.sharedMaterial;
        _scale = .16f / _mesh.bounds.size.z;
        _center = _mesh.bounds.center * _scale;
        return true;
    }

    internal static void Tick(double until)
    {
        var game = GameManager.instance;
        if (!(until > 0) || !game || game.GetControlledPlayerController() is not ChefController chef ||
            !chef || !chef.IsSpawned || chef.NetworkManager.ServerTime.Time >= until)
        {
            Reset();
            return;
        }

        if (FindBag(until))
        {
            foreach (var rat in game.RatControllers)
            {
                var item = Pack.Cargo(rat);
                if (!item || !rat.AllVisuals || !rat.AllVisuals.gameObject.activeInHierarchy)
                    continue;
                var parcel = For(item);
                // 跟随物件本身的弹簧位移，朝向统一随鼠身，不能从预订牌的倾角猜出内容。
                var rotation = rat.AllVisuals.rotation;
                parcel.Model.SetPositionAndRotation(item.transform.position - rotation * _center, rotation);
                parcel.Visible = true;
            }
        }

        for (int i = Shown.Count - 1; i >= 0; i--)
        {
            var parcel = Shown[i];
            if (!parcel.Visible)
            {
                parcel.Remove();
                Shown.RemoveAt(i);
            }
            else
                parcel.Visible = false;
        }
    }

    private static Parcel For(PickUpInteractable item)
    {
        for (int i = 0; i < Shown.Count; i++)
        {
            var parcel = Shown[i];
            if (parcel.Item != item)
                continue;
            if (parcel.Model)
                return parcel;
            // 局部场景卸载可能先移除本机模型，再释放联网物品。
            parcel.Remove();
            Shown.RemoveAt(i);
            break;
        }
        var added = new Parcel(item);
        Shown.Add(added);
        return added;
    }

    internal static void Reset()
    {
        foreach (var parcel in Shown)
            parcel.Remove();
        Shown.Clear();
        _mesh = null;
        _paper = null;
        _searchedUntil = 0;
    }
}
