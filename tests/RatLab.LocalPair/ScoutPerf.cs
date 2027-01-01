using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace RatLab.LocalPair;

public sealed partial class PairProbe
{
    // Batch players do not provide WaitForEndOfFrame. Submit after the native camera and the HUD.
    [DefaultExecutionOrder(20000)]
    private sealed class ScoutRender : MonoBehaviour
    {
        internal Action Draw;
        private void LateUpdate()
        {
            try
            {
                Draw?.Invoke();
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }
    }

    private static void FaceScout(bool toward)
    {
        // Same camera controls as LocalTrio's real gun sight. Never set the sight signal or the alert.
        var eye = _chef.CameraPositionTransform;
        var delta = _rat.CharacterController.bounds.center - eye.position;
        var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
        _chef.CharacterController.transform.rotation = Quaternion.LookRotation(toward ? flat : -flat);
        eye.localEulerAngles = new Vector3(Quaternion.LookRotation(delta).eulerAngles.x, 0, 0);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static IEnumerable<Func<bool>> MeasureScout()
    {
        // Open office lane used by LocalTrio/Duel.cs. Move only the locally owned character.
        var mouse = Floor(-10.887f, -3.924f);
        var cook = Floor(-10.887f + 1.65f, -3.924f);
        if (OwnChef)
        {
            var cc = _chef.CharacterController;
            _chef.TeleportTo(cook + Vector3.up * (cc.height * .5f - cc.center.y), Quaternion.LookRotation(Vector3.right));
        }
        else
            _rat.TeleportTo(mouse, Quaternion.LookRotation(cook + Vector3.up * 1.05f - mouse));
        yield return Gate("placed");
        yield return Until("role intro closed", () => !(bool)Read(Advanced("RoleIntro"), "Showing"));

        var lit = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), AccessTools.PropertyGetter(Advanced("ScoutAlert"), "Lit"));
        var image = (Func<RawImage>)Delegate.CreateDelegate(typeof(Func<RawImage>), AccessTools.PropertyGetter(Advanced("ScoutVision"), "Image"));
        var settings = GameSettings.Current;
        var limits = (settings.FramerateLimit, settings.Vsync, Application.targetFrameRate, QualitySettings.vSyncCount);
        var cam = GameCamera.instance.Cam;
        var ui = Canvas.MyCanvas;
        var original = (ui.renderMode, ui.worldCamera, ui.planeDistance, cam.cullingMask, RenderTexture.active);
        var render = cam.gameObject.AddComponent<ScoutRender>();
        var target = RenderTexture.GetTemporary(640, 360, 24);
        try
        {
            // Override both 30 fps limits only here, after SettingsScreen has applied its own settings.
            settings.FramerateLimit = Application.targetFrameRate = 144;
            settings.Vsync = false;
            QualitySettings.vSyncCount = 0;
            // Include the actual HUD as in HudCapture. No ReadPixels, encoding or file writes per draw.
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            cam.cullingMask |= 1 << 5;
            var request = new RenderPipeline.StandardRequest { destination = target };
            Log($"SCOUT offscreen={target.width}x{target.height} device={SystemInfo.graphicsDeviceType} cap={Application.targetFrameRate} vsync={QualitySettings.vSyncCount}");
            bool scan = false, edge = false;
            string timed = null;
            var gaps = new List<double>(1600);
            long last = 0, lastCost = 0, total = 0, submit = 0;
            int previous = -1, first = -1;
            double ms = 1000d / Stopwatch.Frequency;

            // Both views look down at the same pitch. At close range the height difference
            // can exceed the horizontal separation, making the full 3D dot positive even facing away.
            Vector3 ToRat() => _rat.CharacterController.bounds.center - cam.transform.position;
            bool Toward() => Vector3.Dot(Vector3.ProjectOnPlane(ToRat(), Vector3.up), cam.transform.forward) > 0;

            void ReportView(string stage)
            {
                var point = cam.WorldToViewportPoint(_rat.CharacterController.bounds.center);
                bool inView = point.x is >= 0 and <= 1 && point.y is >= 0 and <= 1 &&
                    point.z >= cam.nearClipPlane && point.z <= cam.farClipPlane;
                var seen = (Dictionary<ulong, long>)Read(Advanced("ScoutSight"), "_seen");
                Log($"SCOUT view={stage} toRat={ToRat().normalized:F3} camera={cam.transform.forward:F3} " +
                    $"toward={Toward()} viewport={point:F3} centerInView={inView} visible={seen.ContainsKey(_rat.NetworkObjectId)}");
            }

            bool Matches(string stage)
            {
                if (!OwnChef)
                    return scan == (stage == "scan") && edge == (stage == "edge");
                return !scan && !edge && Toward() == (stage == "edge");
            }

            render.Draw = () =>
            {
                var mask = image();
                bool beforeScan = scan, beforeEdge = edge;
                scan = mask && mask.isActiveAndEnabled && mask.texture;
                edge = lit();
                UnityEngine.Canvas.ForceUpdateCanvases();
                long now = Stopwatch.GetTimestamp();
                RenderPipeline.SubmitRenderRequest(cam, request);
                long cost = Stopwatch.GetTimestamp() - now;
                if (previous >= 0 && (beforeScan != scan || beforeEdge != edge))
                    Log($"SCOUT change frame={Time.frameCount} scan={scan} edge={edge} " +
                        FormattableString.Invariant($"gapMs={(now - last) * ms:F3} submitMs={cost * ms:F3}"));
                if (timed != null)
                {
                    if (!Matches(timed) || Time.frameCount != previous + 1 || Busy ||
                        Application.targetFrameRate != 144 || QualitySettings.vSyncCount != 0)
                        throw new InvalidOperationException($"Interrupted {timed} sample at frame {Time.frameCount}: scan={scan} edge={edge}");
                    // Pair each submit with the interval until the following submit, both in this stage.
                    if (previous >= first)
                    {
                        gaps.Add((now - last) * ms);
                        total += now - last;
                        submit += lastCost;
                    }
                }
                last = now;
                lastCost = cost;
                previous = Time.frameCount;
            };
            if (OwnChef)
                FaceScout(false);
            yield return Delay(2);
            Require("offscreen camera rendered", previous >= 0 && target.IsCreated() &&
                RenderPipeline.SupportsRenderRequest(cam, request));
            foreach (string stage in new[] { "off", "edge", "scan", "after" })
            {
                if (OwnChef)
                {
                    if (stage is "edge" or "scan")
                    {
                        FaceScout(stage == "edge");
                        yield return Delay(.25f); // Record the final camera after the next 15 Hz sight sample.
                    }
                    ReportView(stage);
                }
                if (stage == "scan")
                {
                    yield return Until("turn away and lose sight", () => Matches("off"), 6);
                    yield return Gate("away");
                }
                if (!OwnChef && stage is "scan" or "after")
                {
                    Require("native scout input before " + stage, scan == (stage == "after"));
                    _tauntFrame = Time.frameCount + 1;
                    Log($"SCOUT input stage={stage} frame={_tauntFrame}");
                }
                yield return Until("camera and HUD " + stage, () => Matches(stage), 6);
                yield return Gate("begin-" + stage);
                yield return Delay(.6f); // Let the edge settle. Keep the scan within its original four-second reserve.
                gaps.Clear();
                total = submit = 0;
                int sights = Sights.Count;
                first = Time.frameCount;
                timed = stage;
                int seconds = stage == "scan" ? 2 : 10;
                yield return Until("sample " + stage, () => total >= seconds * Stopwatch.Frequency, seconds + 5);
                timed = null;
                gaps.Sort();
                int n = gaps.Count;
                Log($"SCOUT stage={stage} actor={(OwnChef ? "Chef" : "Scout")} scan={scan} edge={edge} sightPackets={Sights.Count - sights} n={n} " +
                    FormattableString.Invariant($"fps={n * 1000d / (total * ms):F2} avgMs={total * ms / n:F3} p50Ms={gaps[(n - 1) / 2]:F3} ") +
                    FormattableString.Invariant($"p95Ms={gaps[(int)Math.Ceiling(n * .95) - 1]:F3} maxMs={gaps[n - 1]:F3} submitMs={submit * ms / n:F3}"));
                yield return Gate("end-" + stage);
            }
            Require("two scout presses, sight traffic and no wire errors",
                _scans == (OwnChef && !Host ? 0 : 2) && Sights.Count > 0 && _wireErrors == 0);
        }
        finally
        {
            render.Draw = null;
            Destroy(render);
            (settings.FramerateLimit, settings.Vsync, Application.targetFrameRate, QualitySettings.vSyncCount) = limits;
            (ui.renderMode, ui.worldCamera, ui.planeDistance, cam.cullingMask, RenderTexture.active) = original;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Canvas.ForceUpdateCanvases();
        }
    }
}
