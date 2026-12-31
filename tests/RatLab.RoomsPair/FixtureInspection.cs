using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Record both builds, including a misplaced lamp or unsupported note on the old build.
    // These observations neither select a goal nor replace any of the normal round checks.
    private static IEnumerable<Func<bool>> InspectFixtures()
    {
        if (_scenario is not ("reorder" or "reorder-16" or "reorder-22") ||
            File.ReadAllText(Marker("inspect")).Trim() != _scenario ||
            _root.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains("steamapps", StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("Fixture inspection outside the selected isolated case.");

        string sample = ReorderRoom == 7 ? InspectDuelRoom() : InspectNoteSupport();
        yield return Gate("fixtures", sample);
        Log($"FIXTURE room={ReorderRoom} {sample} peerMatch={PeerData("fixtures") == sample}");
    }

    private static string InspectDuelRoom()
    {
        if (Advanced("DuelStage", "_root") != null)
            throw new InvalidOperationException("Cannot inspect an occupied duel room.");
        try
        {
            if (!(bool)Call("DuelStage", "Ensure"))
                throw new InvalidOperationException("DuelStage.Ensure failed.");
            var room = (GameObject)Advanced("DuelStage", "_root");
            var lights = room.GetComponentsInChildren<Light>(true);
            var shades = room.transform.Cast<Transform>().Where(t => t.GetComponent<MeshRenderer>()).ToArray();
            bool Inside(Transform t) => (bool)Call("DuelStage", "Contains", t.position);
            string PoseOf(Transform t) => Position(t.localPosition) + "/" + Position(t.localRotation * Vector3.forward);
            string result = $"lights={lights.Count(l => l.isActiveAndEnabled && Inside(l.transform))}/{lights.Length} " +
                $"fixtures={shades.Count(Inside)}/{shades.Length} poses={string.Join(";", lights.Select(l => PoseOf(l.transform)))}";
            if (Host)
                PreviewDuel(room.transform);
            return result;
        }
        finally
        {
            Call("DuelStage", "Clear");
        }
    }

    // One off-screen frame, with no desktop, menu or player labels in the image.
    private static void PreviewDuel(Transform room)
    {
        var cam = GameCamera.instance.Cam;
        var pose = new Pose(cam.transform.position, cam.transform.rotation);
        int layers = cam.cullingMask;
        float fov = cam.fieldOfView;
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(640, 360, 24);
        var texture = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        try
        {
            cam.cullingMask &= ~(1 << 5);
            cam.fieldOfView = 68f;
            cam.transform.SetPositionAndRotation(room.TransformPoint(new Vector3(-3.45f, 1.5f, -4.3f)),
                Quaternion.LookRotation(new Vector3(3.45f, .5f, 4.3f)));
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            var png = texture.EncodeToPNG();
            using var output = new FileStream(Marker("host-duel.png"), FileMode.CreateNew, FileAccess.Write);
            output.Write(png, 0, png.Length);
            Log($"FIXTURE_PREVIEW room=7 size=640x360 bytes={png.Length}");
        }
        finally
        {
            cam.transform.SetPositionAndRotation(pose.position, pose.rotation);
            cam.fieldOfView = fov;
            cam.cullingMask = layers;
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(texture);
        }
    }

    private static string InspectNoteSupport()
    {
        var island = GameObject.Find("/preptable (2)").transform;
        var note = (Pose)Call("SafeStations", "Clue", 34, 0);
        var face = note.rotation * Vector3.forward;
        // Same reading stance and footprint as Practice/LayoutDrills.FocusNote and Supported.
        var basePoint = note.position - Vector3.up * .019f;
        var feet = basePoint - face * .22f;
        bool Supported(Vector3 p)
        {
            var hit = Physics.RaycastAll(p + Vector3.up * .11f, Vector3.down, .15f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Where(h => !h.collider.GetComponentInParent<RatController>())
                .OrderBy(h => h.distance).FirstOrDefault();
            return hit.collider && hit.collider.transform.IsChildOf(island) &&
                hit.normal.y >= .80f && Mathf.Abs(hit.point.y - p.y) <= .035f;
        }
        var offsets = new[] { Vector3.zero, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
        int count = offsets.Count(side => Supported(feet + side * (Rat.CharacterController.radius * .9f)));
        return $"site=34 index=0 island={Position(island.position)} note={Position(note.position)} face={Position(face)} " +
            $"support={Supported(basePoint)} feet={Position(feet)} footprint={count}/5";
    }
}
