using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeRoomComposer;

namespace RatLab.Rooms;

/// <summary>办公室北廊。原书本机关仍控制同一座书柜，拉书后向北收进夹层。</summary>
internal static class NativeNorth
{
    internal const string RootName = "RatLab · North passage";
    internal static readonly Vector3 Office = new(-9, 0, 3);
    internal static readonly Vector3 Front = new(-6, 0, 4.21f);
    internal static readonly Vector3 Corner = new(-12, 0, 5);
    internal const float OfficeWidth = 1.20f;
    internal const float FrontWidth = 1.18f;
    internal const string TorchName = "RatLab · Torch";
    // 餐厅入口南侧木柱朝东的一面在 x=-5.8。原火把的根离金库墙面 0.178 米，这里照搬。高度让火苗刚过厨师头顶。
    internal static readonly Vector3 TorchPoint = new(-5.622f, 1.9f, 3.41f);

    private static readonly Vector3 Closed = new(-5.62f, 1.400215f, 5.89f);
    private static readonly Vector3 Slide = new(0, 0, 1.49f);
    private static GameObject _root;
    private static BookInteractable _book;
    private static Transform _fixed;
    private static readonly List<GameObject> Hidden = new();
    private static readonly List<GameObject> Models = new();
    private static readonly List<Action> Walls = new();

    internal static bool Active => _root && _root.activeSelf;
    internal static BoxCollider Guard { get; private set; }

    private static Transform Original(NativeReorder.Plan plan, string name, Vector3 home)
    {
        var item = plan.Roots.SingleOrDefault(go => go && go.name == name &&
            (go.transform.position - home).sqrMagnitude < .0001f);
        return item ? item.transform : throw new InvalidOperationException($"Missing north passage anchor {name} at {home}.");
    }

    internal static void Select(NativeReorder.Plan plan)
    {
        var book = Original(plan, "FilledBookcase", new(-6.367f, 1.46f, -2))
            .GetComponentInChildren<BookInteractable>(true);
        var target = Original(plan, "BookCaseTarget", new(-5.615f, 1.451f, 4.515f));
        if (!book || book.BookCaseTarget != target)
            throw new InvalidOperationException("Missing original cheese vault control.");

        bool open = book.IsOpenVar.Value;
        var moving = Original(plan, "MovingBookcase", open ? target.position : new(-5.61f, 1.451f, 5.89f));
        var shelf = Original(plan, "FilledBookcase (3)", new(-5.66f, 1.451f, 7.872f));
        if (book.BookCaseTransform != moving || moving.localScale != Vector3.one || shelf.localScale != Vector3.one)
            throw new InvalidOperationException("Unexpected cheese vault shelves.");
        var radiator = Original(plan, "radiator", new(-8.98f, .61f, 2.59f));
        _book = book;
        _fixed = shelf;

        // 开局先让开暖气和柜体。交给原有的 Plan 一次性处理旧位置的遮挡与退出复位。
        plan.Move(radiator, radiator.position + new Vector3(-.78f, 0, 2), Quaternion.identity);
        plan.Move(moving, open ? Closed + Slide : Closed, Quaternion.identity);
        plan.Move(shelf, new Vector3(-5.265f, 1.451f, 7.872f), Quaternion.identity);
        plan.Move(target, Closed + Slide, Quaternion.identity);
    }

    internal static void Build(NativeReorder.Plan plan)
    {
        var floor = Original(plan, "floor (9)", new(-10, 0, -2));
        var wall = Original(plan, "wall (46)", new(-7, 0, 0)).Find("Plane.021");
        var wood = Original(plan, "plankje (4)", new(1.49f, 1.866f, -13.85f));
        var light = Original(plan, "OfficePoint", new(-12.203f, 2.145f, -4.595f));
        var torch = Original(plan, "Fakkel", new(-9.622f, 1.279f, 6.445f));
        Original(plan, "minitunnel", new(-7, .0018f, 2));
        _root = new GameObject(RootName);
        _root.SetActive(false);
        NativeDoorways.OpenWall(Original(plan, "wall (50)", new(-9, 0, 2)), "Plane.021", "Plane.087", Walls);
        NativeDoorways.OpenWall(Original(plan, "corner_90_degrees_with_rathole (4)", new(-5, 0, 4)),
            "Plane.052", "Plane.163", Walls);
        NativeDoorways.Entrance(_root.transform, Office, 0,
            Original(plan, "doorway (9)", new(-1, 0, -14)),
            Original(plan, "doorframe (1)", new(-1, 0, -13)));

        Shell(_root.transform, floor, wall, wood);
        Recess(_root.transform, wood);
        Lights(_root.transform, light);
        Torch(_root.transform, torch);
        _root.SetActive(true);
    }

    private static void Shell(Transform root, Transform floor, Transform wall, Transform wood)
    {
        var north = Quaternion.LookRotation(Vector3.up, Vector3.right);
        var south = Quaternion.LookRotation(Vector3.up, Vector3.left);
        var facing = Quaternion.LookRotation(Vector3.forward, Vector3.left);
        var edge = Quaternion.LookRotation(Vector3.right, Vector3.forward);
        // 楼板和顶棚共用一件。北面保留奶酪室整面墙，西侧借墙挂暖气。
        Panel(root, floor, Quaternion.LookRotation(Vector3.up, Vector3.back), new(-9, 2.15f, 4), new(6, 4.5f, 2));
        Panel(root, wall, Quaternion.LookRotation(Vector3.up, Vector3.forward), new(-11.9f, 2.2f, 4), new(.2f, 4.4f, 2));
        // 西墙内沿 x=-11.8，书柜收边柱从 x=-6.2 开始。只填两者之间，避免墙纸与木柱共面闪烁。
        Panel(root, wall, north, new(-9, 2.2f, 4.9f), new(5.6f, 4.4f, .2f));
        Panel(root, wall, south, new(-10.9f, 2.2f, 3.1f), new(1.8f, 4.4f, .2f));
        Panel(root, wall, south, new(-7.39f, 2.2f, 3.1f), new(1.22f, 4.4f, .2f));
        Panel(root, wall, south, new(-5, 2.2f, 3.1f), new(2, 4.4f, .2f));

        // 只围住旧弯管的外侧。两个可清除的碎石堆和管道都不动，东端留 23.48 cm 宽的开口。
        Panel(root, wood, Quaternion.LookRotation(Vector3.left, Vector3.up), new(-6.69f, .155f, 3.31f), new(.18f, .31f, .62f));
        Panel(root, wood, Quaternion.identity, new(-6.3f, .155f, 3.59f), new(.6f, .31f, .06f));
        Panel(root, wood, facing, new(-5.9f, .123f, 3.2413f), new(.2f, .246f, .0826f));
        Panel(root, wood, facing, new(-5.9f, .123f, 3.5687f), new(.2f, .246f, .1026f));
        Panel(root, wood, north, new(-5.9f, .278f, 3.41f), new(.2f, .064f, .42f));
        Panel(root, wood, facing, new(-6.39f, 2.355f, 3.31f), new(.78f, 4.09f, .62f));
        Panel(root, wood, edge, new(-5.9f, 2.355f, 3.41f), new(.2f, 4.09f, .42f));
        Panel(root, wood, edge, Front + Vector3.up * 3.7f, new(.4f, 1.4f, FrontWidth));
        Panel(root, wood, facing, new(-6, 2.2f, 4.9f), new(.4f, 4.4f, .2f));
    }

    // 柜中的斜书带有不可读的 MeshCollider，压薄原柜会迫使 Unity 重新烘焙碰撞。
    // 只复制显示层级，保留原根的尺寸、拉书动画和音效。原网格随退出或建图失败复原。
    private static GameObject Model(Transform shelf, Vector3 scale)
    {
        var model = new GameObject("RatLab · Bookcase");
        Models.Add(model);
        model.SetActive(false);
        model.transform.SetParent(shelf, false);
        model.transform.localScale = scale;
        foreach (Transform part in shelf)
        {
            if (!part.gameObject.activeSelf || !part.GetComponent<MeshRenderer>())
                continue;
            Copy(part, model.transform);
            Hidden.Add(part.gameObject);
            part.gameObject.SetActive(false);
        }
        model.SetActive(true);
        return model;

        static void Copy(Transform part, Transform parent)
        {
            if (!part.TryGetComponent<MeshRenderer>(out var source) || source.isPartOfStaticBatch ||
                !part.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                !part.TryGetComponent<MeshCollider>(out var solid) || solid.isTrigger ||
                part.GetComponent<MonoBehaviour>())
                throw new InvalidOperationException($"Unexpected bookcase part: {part.name}.");
            var copy = new GameObject(part.name) { layer = part.gameObject.layer };
            copy.transform.SetParent(parent, false);
            copy.transform.SetLocalPositionAndRotation(part.localPosition, part.localRotation);
            copy.transform.localScale = part.localScale;
            copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            var mesh = copy.AddComponent<MeshRenderer>();
            mesh.sharedMaterials = source.sharedMaterials;
            mesh.renderingLayerMask = source.renderingLayerMask;
            mesh.shadowCastingMode = source.shadowCastingMode;
            mesh.receiveShadows = source.receiveShadows;
            RoomFurnishings.Show(mesh);
            foreach (Transform child in part)
                if (child.gameObject.activeSelf)
                    Copy(child, copy.transform);
        }
    }

    private static void Recess(Transform root, Transform wood)
    {
        var moving = _book.BookCaseTransform;
        var slider = Model(moving, new Vector3(.58f, .965f, 1));
        var adjacent = Model(_fixed, new Vector3(.25f, 1, 1));
        // 固定柜体和顶端书堆按原柜的局部包围盒分开承重，留出 12 号管前的落脚处。
        var cabinet = adjacent.AddComponent<BoxCollider>();
        // 下沿停在原书格底面 y=.256，北端能从柜下向东钻出。
        cabinet.center = new Vector3(-.121f, .3665f, 0);
        cabinet.size = new Vector3(.58f, 3.123f, 1.843f);
        var books = adjacent.AddComponent<BoxCollider>();
        books.center = new Vector3(-.130f, 2.105f, .116f);
        books.size = new Vector3(.507f, .353f, .523f);

        // 覆盖夹层顶面、前面和末端。顶板一路接到原 12 号管下方，天花洞正下方仍然承重。
        Panel(root, wood, Quaternion.LookRotation(Vector3.up, Vector3.right),
            new(-5.555f, 3.35f, 6.8675f), new(.48f, .056f, 3.865f));
        Panel(root, wood, Quaternion.LookRotation(Vector3.right, Vector3.forward),
            new(-5.33f, 1.839f, 7.7675f), new(.03f, 2.968f, 2.065f));
        Panel(root, wood, Quaternion.LookRotation(Vector3.forward, Vector3.left),
            new(-5.5435f, 1.839f, 8.5475f), new(.407f, 2.968f, .405f));

        // 只封住拱顶 y=.224 以上的书格。上沿仍在 3.27，拉书前不能从书格钻入夹层。
        Guard = moving.gameObject.AddComponent<BoxCollider>();
        var center = new Vector3(-5.55f, 1.747f, 5.90f) + (moving.position - Closed);
        Guard.center = moving.InverseTransformPoint(center);
        Guard.size = new Vector3(.36f, 3.046f, 1.87f);
        Tunnel(root, wood, slider.transform, adjacent.transform, center.z);
    }

    private static void Tunnel(Transform root, Transform wood, Transform slider, Transform adjacent, float z)
    {
        // Cube.494 的局部 Y 是柜深，Z 是高度。单独抵消柜身的压缩，保留原拱。
        // 原轴心高 1.9171，底边埋进地面 17～20 mm。抬到南端贴地，北端拱内的斜面也能让鼠通过。
        const string foot = "bookcase/Cube.494";
        var arch = slider.Find(foot);
        arch.localScale = new Vector3(1, 1 / slider.localScale.x, 1 / slider.localScale.y);
        arch.position = new Vector3(-5.448f, 1.9171f + .017f, arch.position.z);
        adjacent.Find(foot).gameObject.SetActive(false);

        // 原拱净宽 .2348，沿 Z 滑动时两侧始终对齐。底座实测外沿 x=-5.7365～-5.1595。
        const float left = -5.5774f, right = -5.3426f;
        Side(-5.7365f, left);
        Side(right, -5.1595f);
        void Side(float x0, float x1)
        {
            var side = slider.gameObject.AddComponent<BoxCollider>();
            side.center = slider.InverseTransformPoint(new Vector3((x0 + x1) / 2, .1645f, z));
            side.size = new Vector3((x1 - x0) / slider.localScale.x, .371f / slider.localScale.y, 1.87f);
        }

        // 固定柜下只用一层木套。外面比活动底座各宽 1 cm，顶面高到 .355，避免重面。
        // 从夹层前板 z=6.735 接到末端板 z=8.345，距北墙踢脚线还留 .405 米供鼠向东转身。
        var facing = Quaternion.LookRotation(Vector3.forward, Vector3.left);
        Panel(root, wood, facing, new((-5.747f + left) / 2, .1675f, 7.54f), new(left + 5.747f, .375f, 1.61f));
        Panel(root, wood, facing, new((right - 5.149f) / 2, .1675f, 7.54f), new(-5.149f - right, .375f, 1.61f));
        Panel(root, wood, Quaternion.identity, new(-5.46f, .2895f, 7.54f), new(right - left, .131f, 1.61f));
    }

    private static void Lights(Transform root, Transform source)
    {
        // 只复用办公室的固定补光，避免复制灯具的原生交互和联机控制器。
        if (!source.TryGetComponent<Light>(out var light) || light.type != LightType.Point ||
            source.childCount != 0 || !source.GetComponent<HDAdditionalLightData>() ||
            source.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected north passage lighting.");
        for (int i = 0; i < 2; i++)
        {
            var copy = Object.Instantiate(light, new Vector3(-10.5f + 3 * i, 2.145f, 4), source.rotation, root);
            copy.enabled = true;
            copy.gameObject.SetActive(true);
        }
    }

    // 入口在大堂暗角。借奶酪金库墙上的原版火把，从大堂另一头就能看出这里有路。
    private static void Torch(Transform root, Transform source)
    {
        // 原件是托架、木柄、火苗三件显示加一盏点光，没有联网部件。
        if (source.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) ||
            source.GetComponentsInChildren<Light>(true).Length != 1 ||
            source.GetComponentsInChildren<Renderer>(true).Length != 3)
            throw new InvalidOperationException("Unexpected cheese vault torch.");
        var copy = Object.Instantiate(source.gameObject, TorchPoint, source.rotation, root);
        copy.name = TorchName;
        // 火把紧挨门口。不留碰撞，免得挂住贴墙进门的厨师。
        foreach (var solid in copy.GetComponentsInChildren<Collider>(true))
        {
            solid.enabled = false;
            Object.Destroy(solid);
        }
        // 镜头不在金库时原件被遮挡剔除关掉，副本要重新显示。
        foreach (var mesh in copy.GetComponentsInChildren<Renderer>(true))
        {
            mesh.enabled = true;
            RoomFurnishings.Show(mesh);
        }
        copy.SetActive(true);
    }

    // 由 NativeReorder 在原件位置复位后调用，容许只完成 Select 或建图中断。
    internal static void Reset()
    {
        try
        {
            if (Guard)
            {
                Guard.enabled = false;
                Object.Destroy(Guard);
            }
            foreach (var model in Models)
                if (model)
                {
                    model.SetActive(false);
                    Object.Destroy(model);
                }
            foreach (var part in Hidden)
                if (part)
                    part.SetActive(true);
            if (_book && _book.BookCaseTransform)
            {
                // 同一场景内已经拉书时，回到原版打开位置，保留原机关状态。
                if (_book.IsOpenVar.Value && _book.BookCaseTarget)
                    _book.BookCaseTransform.position = _book.BookCaseTarget.position;
            }
        }
        finally
        {
            Guard = null;
            Models.Clear();
            Hidden.Clear();
            _fixed = null;
            _book = null;
            if (_root)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            _root = null;
            foreach (var restore in Walls)
                restore();
            Walls.Clear();
        }
    }
}
