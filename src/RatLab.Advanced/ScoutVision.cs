using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>侦察显示真实厨师，追猎和通灵只显示各自的目标。剪影不使用场景深度。</summary>
internal static class ScoutVision
{
    private static readonly Dictionary<Animator, SkinnedMeshRenderer[]> Bodies = new();
    private static RawImage _image;
    private static Material _ink;
    private static RenderTexture _mask;
    private static CommandBuffer _draw;
    internal static RawImage Image => _image;

    public static void Show(ulong? quarry = null)
    {
        var game = GameManager.instance;
        var view = GameCamera.instance;
        if (!game || !view || view.InFreeModeOrEndOfGame ||
            (!quarry.HasValue && (game.GetControlledPlayerController() is not RatController rat || rat.IsStunnedOrDead() || rat.IsHeldByChef)))
        {
            Hide();
            return;
        }
        var camera = view.Cam;
        if (!_image)
            Create(camera);
        _draw.Clear();
        _draw.SetRenderTarget(_mask);
        _draw.ClearRenderTarget(false, true, Color.clear);
        _draw.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
        if (quarry.HasValue)
        {
            _image.color = game.GetControlledPlayerController() is GhostController
                ? new Color32(212, 157, 255, 230) : new Color32(255, 150, 59, 255);
            foreach (var mouse in game.RatControllers)
                if (mouse && mouse.IsSpawned && mouse.NetworkObjectId == quarry.Value && !mouse.EnteredObject)
                    Draw(mouse.RatAnimation.Animator);
        }
        else
        {
            _image.color = new Color32(75, 222, 247, 220);
            foreach (var chef in game.ChefControllers)
                if (chef && chef.IsSpawned)
                    Draw(chef.Animator);
        }
        Graphics.ExecuteCommandBuffer(_draw);
    }

    private static void Draw(Animator actor)
    {
        if (!Bodies.TryGetValue(actor, out var shapes))
            Bodies[actor] = shapes = actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (var shape in shapes)
            if (shape && shape.gameObject.activeInHierarchy)
                _draw.DrawRenderer(shape, _ink, 0, 0);
    }

    private static void Create(Camera camera)
    {
        var root = new GameObject("RatLab · 侦察轮廓", typeof(RectTransform));
        var rect = (RectTransform)root.transform;
        rect.SetParent(GameCanvas.instance.GetScreen<GameScreen>().transform, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        _mask = RenderTexture.GetTemporary(camera.pixelWidth / 2, camera.pixelHeight / 2, 0, RenderTextureFormat.ARGB32);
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
        RenderTexture.ReleaseTemporary(_mask);
        Object.Destroy(_ink);
        Bodies.Clear();
    }
}
