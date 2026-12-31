using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.LocalPair;

internal static class HudCapture
{
    internal static string Gallery(string root, string token)
    {
        string gallery = Path.Combine(root, token);
        if (!Directory.Exists(gallery))
            throw new InvalidOperationException("Missing picture directory.");
        for (var dir = new DirectoryInfo(gallery); dir != null; dir = dir.Parent)
            if (dir.Name.Equals("steamapps", StringComparison.OrdinalIgnoreCase) || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException("Unsafe picture directory.");
        return gallery;
    }

    // Use the same HDRP request as LobbyPair. Restore the live canvas before the next frame.
    internal static int Save(string gallery, string role, string stage)
    {
        var cam = GameCamera.instance.Cam;
        var ui = GameCanvas.instance.MyCanvas;
        var mode = ui.renderMode;
        var previous = ui.worldCamera;
        float distance = ui.planeDistance;
        int layers = cam.cullingMask;
        var active = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1280, 720, 24);
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        try
        {
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            cam.cullingMask |= 1 << 5;
            UnityEngine.Canvas.ForceUpdateCanvases();
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
            byte[] image = texture.EncodeToPNG();
            using var output = new FileStream(Path.Combine(gallery, $"{role}-{stage}.png"), FileMode.CreateNew, FileAccess.Write);
            output.Write(image, 0, image.Length);
            return image.Length;
        }
        finally
        {
            cam.cullingMask = layers;
            ui.renderMode = mode;
            ui.worldCamera = previous;
            ui.planeDistance = distance;
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(texture);
            UnityEngine.Canvas.ForceUpdateCanvases();
        }
    }
}
