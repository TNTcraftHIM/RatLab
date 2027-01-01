using System.Collections.Generic;
using RatLab.API;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>侦察、通灵、报点换位和守望者看自己的机器厨师共用本机剪影。牧羊人平时只看见无遮挡的内鬼，准星选中的目标也这样描边。</summary>
internal static class ScoutVision
{
    private static readonly Dictionary<Component, SkinnedMeshRenderer[]> Bodies = new();
    private static readonly Dictionary<SkinnedMeshRenderer, Mesh> Silhouettes = new();
    private static readonly Plane[] Frustum = new Plane[6];
    private static RawImage _image;
    private static Material _ink;
    private static RenderTexture _mask;
    private static CommandBuffer _draw;
    internal static RawImage Image => _image;

    private static readonly List<(RatController Rat, Bounds? Cleared)> Vessels = new();
    private static float _nextVesselScan;
    private static Material _vesselInk;

    // 机器厨师的挂点在身体中心，站着时离地 1.18 米（练习副本里量的）。头、胸、脚相对挂点的高度。
    private static readonly float[] MachineHeights = { .85f, .2f, -1f };
    private static Transform _machine;
    private static bool _machineHidden;
    private static float _machineSince = -1f;

    private static readonly List<Mesh> Rims = new();
    private static readonly List<Vector3> Points = new(), Normals = new();
    private static Material _rim;
    private static RimDriver _driver;

    public static void ShowMole(ChefController chef, in Frame state)
    {
        var rat = MoleVision.VisibleMole(chef, state, out bool reveal);
        if (reveal)
            Show(rat);
        else if (rat)
            // 原版高亮清单包含鼻、身体、尾和耳朵。只读启用中的部件，不开嗅觉模式或改原材质。
            QueueRim(rat.AllVisuals, rat);
        else
            Hide();
    }

    // 准星选中的对象。鼠用原版高亮清单，厨师和幽灵取全身。
    public static void ShowTarget(Unity.Netcode.NetworkObject target)
    {
        // 角色的根节点一直停在出生点，会动的是控制器。按根节点量距离，边会画到最粗，糊住近处的鼠。
        if (target.TryGetComponent<PlayerController>(out var body))
            QueueRim(body.CharacterController.transform, body);
        else
            QueueRim(target.transform, target);
    }

    private static void QueueRim(Transform center, Component target)
    {
        var view = GameCamera.instance;
        if (!view || !view.Cam || !view.Cam.isActiveAndEnabled)
        {
            Hide();
            return;
        }
        var host = view.Cam.gameObject;
        if (_draw != null || _driver && _driver.gameObject != host)
            Hide();
        if (!_driver)
            _driver = host.AddComponent<RimDriver>();
        // 鼠直接借用原版清单。其他目标每帧重查启用的子物件，清单只留到这台相机画完。
        List<Renderer> parts;
        if (target is RatController rat)
        {
            _driver.TargetParts?.Clear();
            parts = rat.HighlightedRenderers;
        }
        else
        {
            parts = _driver.TargetParts ??= new();
            target.GetComponentsInChildren(false, parts);
        }
        _driver.Pending = (Time.frameCount, center, parts);
    }

    // 原版 TailIk 和 LookAtIK 还会在 LateUpdate 改骨骼。和镜厅倒影一样，等两者都算完再烘焙。
    [DefaultExecutionOrder(20000)]
    private sealed class RimDriver : MonoBehaviour
    {
        internal List<Renderer> TargetParts;
        internal (int Frame, Transform Center, List<Renderer> Parts) Pending;

        private void LateUpdate()
        {
            var (frame, center, parts) = Pending;
            Pending = default;
            // 新挂的组件可能下一帧才运行，已经撤销或过期的目标不能补画。
            if (_driver == this && frame == Time.frameCount && center)
                DrawRim(center.position, parts);
            TargetParts?.Clear();
        }

        private void OnDestroy()
        {
            if (_driver == this)
                ReleaseRim();
        }
    }

    private static void DrawRim(Vector3 center, List<Renderer> parts)
    {
        Material source = null;
        foreach (var chef in GameManager.instance.ChefControllers)
            if (chef && chef.FlashlightLightOff)
                source = chef.FlashlightLightOff;
        if (!source)
            return;
        var camera = GameCamera.instance.Cam;
        float distance = Vector3.Distance(camera.transform.position, center);
        float width = Mathf.Clamp(distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) *
            3f / Mathf.Max(1, camera.pixelHeight), .0015f, .012f);
        int index = 0;
        for (int p = 0; p < parts.Count; p++)
        {
            if (parts[p] is not SkinnedMeshRenderer shape || !shape || !shape.enabled || !shape.sharedMesh ||
                !shape.gameObject.activeInHierarchy || shape.forceRenderingOff ||
                (camera.cullingMask & (1 << shape.gameObject.layer)) == 0)
                continue;
            if (!_rim)
            {
                _rim = FadedLit.Copy(source);
                _rim.SetColor(FadedLit.Tint, new Color32(160, 245, 212, 170));
                _rim.SetColor("_EmissiveColor", new Color(.45f, 1.5f, 1f));
                _rim.SetFloat("_CullMode", (float)CullMode.Front);
                _rim.SetFloat("_CullModeForward", (float)CullMode.Front);
                _rim.SetFloat("_TransparentCullMode", (float)CullMode.Front);
            }
            if (index == Rims.Count)
            {
                var mesh = new Mesh { name = "RatLab · 目标轮廓" };
                mesh.MarkDynamic();
                Rims.Add(mesh);
            }

            // 只画略微外扩的背面，真鼠和前景都会挡住它。RenderMesh 只提交给当前相机这一帧。
            var rim = Rims[index++];
            shape.BakeMesh(rim, useScale: false);
            rim.GetVertices(Points);
            rim.GetNormals(Normals);
            if (Normals.Count != Points.Count)
                continue;
            for (int i = 0; i < Points.Count; i++)
                Points[i] += width * Normals[i].normalized;
            rim.SetVertices(Points);
            var bounds = shape.bounds;
            bounds.Expand(2f * width);
            var draw = new RenderParams(_rim)
            {
                camera = camera,
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false
            };
            var pose = shape.transform;
            Graphics.RenderMesh(draw, rim, 0, Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one));
        }
    }

    // 守望者本人隔着墙看自己的机器厨师。和侦察看厨师同色同画法，只画在本机。
    // 看得见它的时候不画，留着它的模型和红眼：从镜头往它的头、胸、脚各打一条线，全被挡住才算挡住。
    // 单独一个入口：界面里只有侦察那一次 Show 的结果能给任务标记供人。
    public static void ShowMachine(Transform machine)
    {
        if (machine != _machine)
            (_machine, _machineHidden, _machineSince) = (machine, false, -1f);
        var view = GameCamera.instance;
        bool hidden = view && view.Cam && Blocked(view.Cam.transform.position, machine.position);
        _machineHidden = HudCueRules.Settle(_machineHidden, hidden, Time.unscaledTime, ref _machineSince,
            HudCueRules.WardenOutlineHold);
        if (_machineHidden)
            Show(machine: machine);
        else
            Hide();
    }

    private static bool Blocked(Vector3 eye, Vector3 body)
    {
        foreach (float height in MachineHeights)
            if (!Physics.Linecast(eye, body + Vector3.up * height, FieldEffects.Walls, QueryTriggerInteraction.Ignore))
                return false;
        return true;
    }

    public static bool Show(RatController quarry = null, GhostController spirit = null, bool? inCage = null, Transform machine = null)
    {
        if (_driver)
            Hide();
        var game = GameManager.instance;
        var view = GameCamera.instance;
        if (!game || !view || !view.Cam || !view.Cam.isActiveAndEnabled || view.InFreeModeOrEndOfGame ||
            (spirit ? !Projection.CanSeeVessels(spirit, quarry) :
                !quarry && !machine && !LocalView.Scouting(game.GetControlledPlayerController() as RatController, inCage)))
        {
            Hide();
            return false;
        }
        var camera = view.Cam;
        int width = camera.pixelWidth / 2, height = camera.pixelHeight / 2;
        if (width < 1 || height < 1)
        {
            Hide();
            return false;
        }
        // 分辨率或图形设备变化时，画布、临时纹理和命令缓冲不一定一起失效。
        if (!_image || !_mask || !_mask.IsCreated() || _mask.width != width || _mask.height != height)
        {
            if (_draw != null)
                Hide();
            Create(width, height);
        }
        _draw.Clear();
        _draw.SetRenderTarget(_mask);
        _draw.ClearRenderTarget(false, true, Color.clear);
        _draw.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        if (spirit || quarry)
        {
            // 真死后没有原身，只画可借鼠尸。主动离体时原身最后画，重叠处保留紫色。
            _image.color = spirit && quarry ? new Color32(212, 157, 255, 230) : new Color32(160, 245, 212, 212);
            if (spirit)
                DrawVessels(game, camera, quarry ? (PlayerController)quarry : spirit);
            if (quarry && quarry.IsSpawned && !quarry.EnteredObject)
                Draw(quarry.RatAnimation.Animator);
        }
        else
        {
            _image.color = new Color32(75, 222, 247, 220);
            if (machine)
                Draw(machine);
            else
                foreach (var chef in game.ChefControllers)
                    if (chef && chef.IsSpawned)
                        Draw(chef.Animator, LocalView.Cloaked(chef) ? camera : null);
        }
        Graphics.ExecuteCommandBuffer(_draw);
        return true;
    }

    private static void DrawVessels(GameManager game, Camera camera, PlayerController source)
    {
        // 低频查找新鼠尸。拿走、套身或复活后，绘制前的复核会马上撤掉剪影。
        float now = Time.unscaledTime;
        if (now >= _nextVesselScan)
        {
            _nextVesselScan = now + .2f;
            Vessels.Clear();
            foreach (var rat in game.RatControllers)
                if (Projection.IsCorpse(rat))
                    Vessels.Add((rat, null));
        }
        if (Vessels.Count == 0)
            return;
        // 主动离体时抵消紫色底色。真死后改用青绿底色，不改变世界材质。
        Color tint = source is GhostController ? new Color32(58, 243, 227, 255) : new Color32(42, 255, 108, 255);
        if (!_vesselInk)
            _vesselInk = new Material(_ink);
        if (_vesselInk.color != tint)
            _vesselInk.color = tint;
        GeometryUtility.CalculateFrustumPlanes(camera, Frustum);
        for (int i = Vessels.Count - 1; i >= 0; i--)
        {
            var (rat, cleared) = Vessels[i];
            if (!Projection.CanInhabit(rat, source, cleared))
            {
                Vessels.RemoveAt(i);
                continue;
            }
            Vessels[i] = (rat, rat.CharacterController.bounds);
            Draw(rat.RatAnimation.Animator, vessel: true);
        }
    }

    private static void Draw(Component actor, Camera cloakedView = null, bool vessel = false)
    {
        if (!actor)
            return;
        if (!Bodies.TryGetValue(actor, out var shapes))
            Bodies[actor] = shapes = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        // 鼠尸共用本帧视锥。墙后的角色和伸进画面边缘的肢体仍要画。
        if (cloakedView || vessel)
        {
            if (cloakedView)
                GeometryUtility.CalculateFrustumPlanes(cloakedView, Frustum);
            var bounds = new Bounds(actor.transform.position, Vector3.zero);
            foreach (var part in shapes)
                if (part && part.gameObject.activeInHierarchy)
                    bounds.Encapsulate(part.bounds);
            if (!GeometryUtility.TestPlanesAABB(Frustum, bounds))
                return;
        }
        foreach (var shape in shapes)
        {
            if (!shape || !shape.gameObject.activeInHierarchy || !shape.sharedMesh)
                continue;
            if (!cloakedView)
            {
                _draw.DrawRenderer(shape, vessel ? _vesselInk : _ink, 0, 0);
                continue;
            }
            // 进出和完全隐身都只向侦察员的离屏遮罩提交姿势。真身、阴影与手电继续服从隐身。
            if (!Silhouettes.TryGetValue(shape, out var pose))
            {
                pose = new Mesh { name = "RatLab · 侦察剪影" };
                pose.MarkDynamic();
                Silhouettes.Add(shape, pose);
            }
            shape.BakeMesh(pose, useScale: true);
            _draw.DrawMesh(pose, shape.transform.localToWorldMatrix, _ink, 0, 0);
        }
    }

    private static void Create(int width, int height)
    {
        var root = new GameObject("RatLab · 侦察轮廓", typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.SetParent(GameCanvas.instance.GetScreen<GameScreen>().transform, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        _mask = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32);
        _image = root.AddComponent<RawImage>();
        _image.texture = _mask;
        _image.raycastTarget = false;
        var edge = root.AddComponent<Outline>();
        edge.useGraphicAlpha = false;
        edge.effectColor = new Color32(11, 47, 56, 255);
        edge.effectDistance = new Vector2(3, 3);
        _ink = new Material(Graphic.defaultGraphicMaterial);
        _ink.mainTexture = Texture2D.whiteTexture;
        _draw = new CommandBuffer { name = "RatLab · 侦察" };
    }

    private static void ReleaseRim()
    {
        _driver = null;
        foreach (var mesh in Rims)
            Object.Destroy(mesh);
        Rims.Clear();
        Object.Destroy(_rim);
        _rim = null;
    }

    public static void Hide()
    {
        Projection.ForgetClientBody();
        if (_driver)
        {
            _driver.Pending = default;
            _driver.TargetParts?.Clear();
            Object.Destroy(_driver);
            ReleaseRim();
        }
        if (_draw == null)
            return;
        _draw.Release();
        _draw = null;
        if (_image)
        {
            _image.gameObject.SetActive(false);
            Object.Destroy(_image.gameObject);
        }
        _image = null;
        if (_mask)
            RenderTexture.ReleaseTemporary(_mask);
        _mask = null;
        Object.Destroy(_ink);
        _ink = null;
        if (_vesselInk)
            Object.Destroy(_vesselInk);
        _vesselInk = null;
        Vessels.Clear();
        _nextVesselScan = 0;
        foreach (var pose in Silhouettes.Values)
            Object.Destroy(pose);
        Silhouettes.Clear();
        Bodies.Clear();
    }
}
