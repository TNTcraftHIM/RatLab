using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>牧羊人平时只看见无遮挡的内鬼。报点换位窗口内复用侦察与通灵的实时剪影。</summary>
internal static class ScoutVision
{
    private static readonly Dictionary<Animator, SkinnedMeshRenderer[]> Bodies = new();
    private static readonly Dictionary<SkinnedMeshRenderer, Mesh> Silhouettes = new();
    private static readonly Plane[] Frustum = new Plane[6];
    private static RawImage _image;
    private static Material _ink;
    private static RenderTexture _mask;
    private static CommandBuffer _draw;
    internal static RawImage Image => _image;

    private static readonly List<Mesh> Rims = new();
    private static readonly List<Vector3> Points = new(), Normals = new();
    private static Material _rim;

    public static void ShowMole(ChefController chef, in Frame state)
    {
        var rat = MoleVision.VisibleMole(chef, state, out bool reveal);
        if (reveal)
        {
            Show(rat.NetworkObjectId, new Color32(160, 245, 212, 212));
            return;
        }
        if (_draw != null)
            Hide();
        if (!rat || !chef.FlashlightLightOff)
            return;

        var camera = GameCamera.instance.Cam;
        float distance = Vector3.Distance(camera.transform.position, rat.AllVisuals.position);
        float width = Mathf.Clamp(distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f) *
            3f / Mathf.Max(1, camera.pixelHeight), .0015f, .012f);
        int index = 0;
        // 原版高亮清单包含鼻、身体、尾和耳朵。只读启用中的部件，不开嗅觉模式或改原材质。
        foreach (var part in rat.HighlightedRenderers)
        {
            if (part is not SkinnedMeshRenderer shape || !shape || !shape.enabled || !shape.sharedMesh ||
                !shape.gameObject.activeInHierarchy || shape.forceRenderingOff ||
                (camera.cullingMask & (1 << shape.gameObject.layer)) == 0)
                continue;
            if (!_rim)
            {
                _rim = FadedLit.Copy(chef.FlashlightLightOff);
                _rim.SetColor(FadedLit.Tint, new Color32(160, 245, 212, 170));
                _rim.SetColor("_EmissiveColor", new Color(.45f, 1.5f, 1f));
                _rim.SetFloat("_CullMode", (float)CullMode.Front);
                _rim.SetFloat("_CullModeForward", (float)CullMode.Front);
                _rim.SetFloat("_TransparentCullMode", (float)CullMode.Front);
            }
            if (index == Rims.Count)
            {
                var mesh = new Mesh { name = "RatLab · 内鬼轮廓" };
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

    public static void Show(ulong? quarry = null, Color32? tint = null)
    {
        if (_rim)
            Hide();
        var game = GameManager.instance;
        var view = GameCamera.instance;
        if (!game || !view || !view.Cam || !view.Cam.isActiveAndEnabled || view.InFreeModeOrEndOfGame ||
            (!quarry.HasValue && !LocalView.Scouting(game.GetControlledPlayerController() as RatController)))
        {
            Hide();
            return;
        }
        var camera = view.Cam;
        int width = camera.pixelWidth / 2, height = camera.pixelHeight / 2;
        if (width < 1 || height < 1)
        {
            Hide();
            return;
        }
        // 分辨率或图形设备变化时，画布、临时纹理和命令缓冲不一定一起失效。
        if (!_image || !_mask || !_mask.IsCreated() || _mask.width != width || _mask.height != height)
        {
            Hide();
            Create(width, height);
        }
        _draw.Clear();
        _draw.SetRenderTarget(_mask);
        _draw.ClearRenderTarget(false, true, Color.clear);
        _draw.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        if (quarry.HasValue)
        {
            _image.color = tint ?? new Color32(212, 157, 255, 230);
            foreach (var mouse in game.RatControllers)
                if (mouse && mouse.IsSpawned && mouse.NetworkObjectId == quarry.Value && !mouse.EnteredObject)
                    Draw(mouse.RatAnimation.Animator);
        }
        else
        {
            _image.color = new Color32(75, 222, 247, 220);
            foreach (var chef in game.ChefControllers)
                if (chef && chef.IsSpawned)
                    Draw(chef.Animator, LocalView.Cloaked(chef) ? camera : null);
        }
        Graphics.ExecuteCommandBuffer(_draw);
    }

    private static void Draw(Animator actor, Camera cloakedView = null)
    {
        if (!actor)
            return;
        if (!Bodies.TryGetValue(actor, out var shapes))
            Bodies[actor] = shapes = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        // 只在整个人都离开镜头时省去蒙皮。墙后的角色和伸进画面边缘的肢体仍要画。
        if (cloakedView)
        {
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
                _draw.DrawRenderer(shape, _ink, 0, 0);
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

    public static void Hide()
    {
        if (_rim)
        {
            foreach (var mesh in Rims)
                Object.Destroy(mesh);
            Rims.Clear();
            Object.Destroy(_rim);
            _rim = null;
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
        foreach (var pose in Silhouettes.Values)
            Object.Destroy(pose);
        Silhouettes.Clear();
        Bodies.Clear();
    }
}
