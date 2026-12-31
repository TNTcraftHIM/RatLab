using System;
using RatLab.API;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>暂离牌的样子：餐厅自己的黄色地滑牌。大牌歪扣厨师帽，小牌顶着两只圆耳朵，两面都贴技能图标。</summary>
internal sealed class AwayModel
{
    // 牌子不能比本人大，不然厨师会照着它伸手抓空。宽、高、厚，单位米。
    // 厨师的碰撞体宽 0.8、高 2.36。老鼠的宽高都是 0.2，最矮的墙洞高 0.24，所以连耳朵做到 0.22。
    private static readonly Vector3 ChefSign = new(.78f, 1.34f, .78f), RatSign = new(.2f, .172f, .2f);
    // 徽章差不多占满牌面。
    private const float ChefBadge = .66f, RatBadge = .15f;
    // 原版牌子的牌面朝向，以及牌面上贴徽章的那一点占宽高厚的比例。
    private static readonly Vector3 Face = new(0, .357f, .934f), BadgeAt = new(0, .46f, .28f);
    // 每秒晃两个半来回，慢于每秒三次的闪烁上限。幅度待试玩。
    private const float SwingRate = 2.5f, SwingAngle = 8;

    private readonly Transform _root;
    private readonly Vector3 _foot;
    private readonly Quaternion _upright;
    private readonly bool _chef;
    private readonly float _halfWidth;
    private readonly Badge[] _badges = new Badge[2];
    private readonly Material _ear, _innerEar;
    private float _rocking = -1;
    private int _side;

    internal AwayModel(bool chef, Vector3 home, float yaw, string icon)
    {
        _chef = chef;
        _root = new GameObject("RatLab · Away").transform;
        // 状态里记的是身体中心，牌子要立在脚下。人在空中时落到正下方的地面。
        _root.position = _foot = Physics.Raycast(home, Vector3.down, out var floor, 5, FieldEffects.Walls, QueryTriggerInteraction.Ignore)
            ? floor.point : home;

        var size = chef ? ChefSign : RatSign;
        _halfWidth = size.x / 2;
        var source = Array.Find(_root.gameObject.scene.GetRootGameObjects(), item => item.name == "slipperysign");
        var plain = source.GetComponent<MeshRenderer>().sharedMaterial;
        // 宽高厚各按各的比例缩放。只压牌子这一层，帽子、耳朵和徽章不跟着变形。
        var board = new GameObject("Board").transform;
        board.SetParent(_root, false);
        var sign = Copy(source.GetComponent<MeshFilter>().sharedMesh, source.GetComponent<MeshRenderer>().sharedMaterials, board);
        // 原模型平躺着导出，场景里又斜放。转成正面朝前。
        sign.localRotation = Quaternion.Euler(0, -90, 0) * Quaternion.Euler(-90, 0, 0);
        sign.localScale = source.transform.localScale;
        var native = sign.GetComponent<MeshRenderer>().bounds.size;
        var scale = board.localScale = new Vector3(size.x / native.x, size.y / native.y, size.z / native.z);

        if (chef)
            AddHat();
        else
        {
            _ear = Tinted(plain, new Color32(163, 105, 91, 255));
            _innerEar = Tinted(plain, new Color32(255, 169, 198, 255));
            foreach (float side in new[] { -.058f, .058f })
            {
                Ear(side, .08f, .028f, _ear);
                Ear(side, .054f, .034f, _innerEar);
            }
        }
        var face = new Vector3(0, Face.y / scale.y, Face.z / scale.z).normalized;
        var at = Vector3.Scale(BadgeAt, size) + face * (.01f * size.y);
        for (int i = 0; i < 2; i++)
            _badges[i] = AddBadge(Quaternion.Euler(0, i * 180, 0), at, face, chef ? ChefBadge : RatBadge, icon);
        _root.rotation = _upright = Quaternion.Euler(0, yaw, 0);
    }

    private static Transform Copy(Mesh mesh, Material[] materials, Transform parent)
    {
        var part = new GameObject(mesh.name);
        part.transform.SetParent(parent, false);
        part.AddComponent<MeshFilter>().sharedMesh = mesh;
        part.AddComponent<MeshRenderer>().sharedMaterials = materials;
        return part.transform;
    }

    private void AddHat()
    {
        var source = Array.Find(PrefabManager.instance.ChefObject.GetComponentsInChildren<SkinnedMeshRenderer>(true),
            part => part.name == "hat");
        var hat = Copy(source.sharedMesh, source.sharedMaterials, _root);
        // 帽子网格离自己的原点很远。先按包围盒取帽底中心，再歪扣到牌角上。
        var bounds = source.sharedMesh.bounds;
        const float scale = .38f;
        var tilt = Quaternion.Euler(3, 0, -14) * Quaternion.Euler(-90, 0, 0);
        var brim = new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
        hat.localRotation = tilt;
        hat.localScale = Vector3.one * scale;
        hat.localPosition = new Vector3(.02f, 1.14f, 0) - tilt * (brim * scale);
    }

    private void Ear(float side, float size, float depth, Material material)
    {
        var ear = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        // 立即去掉自带碰撞体，延后销毁会在这一帧绊住旁边的鼠。
        Object.DestroyImmediate(ear.GetComponent<Collider>());
        ear.GetComponent<MeshRenderer>().sharedMaterial = material;
        ear.transform.SetParent(_root, false);
        ear.transform.localPosition = new Vector3(side, .179f, 0);
        ear.transform.localScale = new Vector3(size, size, depth);
    }

    private static Material Tinted(Material source, Color color)
    {
        var copy = new Material(source);
        copy.SetTexture("_BaseColorMap", null);
        copy.SetColor(FadedLit.Tint, color);
        return copy;
    }

    private Badge AddBadge(Quaternion side, Vector3 at, Vector3 face, float size, string icon)
    {
        var canvas = new GameObject("Badge", typeof(Canvas));
        canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var rect = (RectTransform)canvas.transform;
        rect.SetParent(_root, false);
        rect.sizeDelta = new Vector2(Badge.Size, Badge.Size);
        rect.localScale = Vector3.one * (size / Badge.Size);
        rect.localPosition = side * at;
        rect.localRotation = side * Quaternion.LookRotation(-face);

        var badge = HudArt.Rect(rect, "Ring", HudArt.Mid, 0, 0, Badge.Size, Badge.Size).gameObject.AddComponent<Badge>();
        badge.Icon = HudArt.Rect(rect, "Icon", HudArt.Mid, 0, 0, 0, 0);
        RoleIcons.Set(RoleIcons.Create(badge.Icon), icon);
        return badge;
    }

    internal void Draw(float? ring, bool soon)
    {
        foreach (var badge in _badges)
            badge.Show(ring, soon);
        if (!soon)
            return;
        if (_rocking < 0)
            _rocking = Time.time;
        float wave = Mathf.Sin((Time.time - _rocking) * SwingRate * 2 * Mathf.PI);
        Tilt(SwingAngle * wave);
        int side = wave < 0 ? -1 : 1;
        if (side == _side)
            return;
        // 换脚时，刚才抬着的那只脚落地，磕一声，冒一小团烟。
        _side = side;
        var landed = _foot + _upright * Vector3.right * (-side * _halfWidth);
        AwaySign.Knock(landed, ItemWeight.Light);
        WarpFx.Puff(landed, (_chef ? AwaySign.ChefSmoke : AwaySign.RatSmoke) / 2);
    }

    // 以着地的那条腿为支点左右摇，另一侧抬起来，不会晃进地板。
    private void Tilt(float angle)
    {
        _root.rotation = _upright * Quaternion.Euler(0, 0, angle);
        _root.position = _foot + Vector3.up * (_halfWidth * Mathf.Abs(Mathf.Sin(angle * Mathf.Deg2Rad)));
    }

    internal void Remove()
    {
        // 销毁要到帧末，先藏起来，回来的人不会和牌子叠在一起。
        _root.gameObject.SetActive(false);
        Object.Destroy(_root.gameObject);
        Object.Destroy(_ear);
        Object.Destroy(_innerEar);
    }

    // 奶白边、深色底，外圈从正上方顺时针表示剩余时间。不画圈时只留底和图标。
    private sealed class Badge : Graphic
    {
        internal const float Size = 100;
        internal RectTransform Icon;
        private float? _ring;
        private bool _soon;

        internal void Show(float? ring, bool soon)
        {
            if (Icon.sizeDelta != Vector2.zero && _ring == ring && _soon == soon)
                return;
            (_ring, _soon) = (ring, soon);
            // 没有圈时图标占满盘面，厨师低头看小牌也认得出。
            Icon.sizeDelta = Vector2.one * (ring.HasValue ? 52 : 76);
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Band(0, 50, 1, HudArt.Milk);
            Band(0, 46, 1, new Color32(14, 42, 51, 255));
            if (_ring is not float left)
                return;
            Band(33, 43, 1, new Color32(53, 84, 94, 255));
            Band(33, 43, left, _soon ? new Color32(255, 122, 69, 255) : HudArt.Gold);

            void Band(float inner, float outer, float share, Color32 fill)
            {
                const int full = 72;
                int steps = Mathf.CeilToInt(full * share);
                int start = mesh.currentVertCount;
                for (int i = 0; i <= steps; i++)
                {
                    float angle = Mathf.Min((float)i / full, share) * 2 * Mathf.PI;
                    var ray = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
                    mesh.AddVert(ray * inner, fill, Vector2.zero);
                    mesh.AddVert(ray * outer, fill, Vector2.zero);
                    if (i == 0)
                        continue;
                    int k = start + i * 2;
                    mesh.AddTriangle(k - 2, k - 1, k + 1);
                    mesh.AddTriangle(k - 2, k + 1, k);
                }
            }
        }
    }
}
