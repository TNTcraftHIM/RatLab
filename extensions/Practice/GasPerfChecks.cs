using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using RatLab.QoL;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 练习房暂停胜负结算。两轮都走原版开关与完成判定，第二轮才套用正式插件的粒子设置。
    private static IEnumerator CheckGasPerf()
    {
        var gas = Object.FindAnyObjectByType<GasLeakGoal>();
        Check("gas starts unfinished on the local owner", gas && gas.IsSpawned && gas.IsOwner && !gas.IsCompleted);
        if (_failed != 0)
            yield break;
        var dials = AccessTools.FieldRefAccess<GasLeakGoal, List<FurnaceDialInteractable>>(gas, "furnaceDials");
        Check("both stoves start closed", dials.Count == 12 && dials.All(d => d.IsSpawned && !d.IsOpenVar.Value));
        if (_failed != 0)
            yield break;

        var cloud = gas.MainLeakSystem;
        var originalLimit = cloud.main.maxParticles;
        var rates = dials.Select(d => d.LeakParticleSystem.emission.rateOverTimeMultiplier).ToArray();
        var originalActor = gas.CompletedBy;
        var cam = GameCamera.instance.Cam;
        var home = new Pose(cam.transform.position, cam.transform.rotation);
        // 原图两台灶的旋钮在东侧。站在主雾以东两米，镜头对准主雾和旋钮之间。
        var eye = cloud.transform.position + Vector3.right * 2;
        var middle = dials.Aggregate(Vector3.zero, (p, d) => p + d.DialTransform.position) / dials.Count;
        var front = Quaternion.LookRotation((middle + cloud.transform.position) / 2 - eye);
        var back = Quaternion.AngleAxis(180, Vector3.up) * front;
        var probe = new GameObject("Practice gas camera").AddComponent<MirrorPoseProbe>();
        var target = RenderTexture.GetTemporary(960, 540, 24);
        var request = new RenderPipeline.StandardRequest { destination = target };
        Room.Trace($"[GasPerf] batch NOSOUND offscreen={target.width}x{target.height} device={SystemInfo.graphicsDeviceType} " +
            $"cap={Application.targetFrameRate} vsync={QualitySettings.vSyncCount} eye={eye:F3} forward={front * Vector3.forward:F3}");

        double baseline = 0, previous = 0;
        IEnumerator Sample(string mode, string stage, int open, bool done, float warm, bool away = false)
        {
            if (_failed != 0)
                yield break;
            for (int i = 0; i < dials.Count; i++)
                if (dials[i].IsOpenVar.Value != (i < open))
                    dials[i].StartInteract(Exercises.Mice[0]);

            var gaps = new List<double>(512);
            long last = 0, cost = 0, cloudCount = 0, dialCount = 0;
            int low = int.MaxValue, high = 0, frame = -1;
            double start = Time.timeAsDouble + warm;
            // 批处理不会自动绘制游戏画面。每帧在原版相机更新后提交一次，不截屏或读回。
            void Draw()
            {
                cam.transform.SetPositionAndRotation(eye, away ? back : front);
                long now = Stopwatch.GetTimestamp();
                RenderPipeline.SubmitRenderRequest(cam, request);
                long elapsed = Stopwatch.GetTimestamp() - now;
                if (Time.timeAsDouble >= start && last != 0 && frame + 1 == Time.frameCount)
                {
                    gaps.Add((now - last) * 1000d / Stopwatch.Frequency);
                    cost += elapsed;
                    int main = cloud.particleCount, jets = 0;
                    foreach (var dial in dials)
                        jets += dial.LeakParticleSystem.particleCount;
                    cloudCount += main;
                    dialCount += jets;
                    low = Math.Min(low, main + jets);
                    high = Math.Max(high, main + jets);
                }
                last = now;
                frame = Time.frameCount;
            }

            Action draw = Draw;
            while (Time.timeAsDouble < start + 2)
            {
                probe.Sample = draw;
                yield return null;
            }
            int n = gaps.Count;
            Check($"{mode} {stage} captured consecutive draws with {open} open, completed={done}",
                n > 0 && gas.IsCompleted == done && dials.Count(d => d.IsOpenVar.Value) == open);
            if (_failed != 0)
                yield break;
            gaps.Sort();
            double avg = gaps.Average();
            if (stage == "closed")
                baseline = previous = avg;
            int active = dials.Count(d => d.RunningSound.gameObject.activeInHierarchy);
            int playing = dials.Count(d => d.RunningSound.IsPlaying());
            // 帧间隔包括整帧的引擎与脚本工作。提交耗时只计主线程调用，不代表 GPU 时间。
            Room.Trace($"[GasPerf] mode={mode} stage={stage} open={open} completed={gas.IsCompleted} n={n} " +
                FormattableString.Invariant($"avgMs={avg:F3} p50Ms={gaps[(n - 1) / 2]:F3} p95Ms={gaps[(int)Math.Ceiling(.95 * n) - 1]:F3} maxMs={gaps[n - 1]:F3} ") +
                FormattableString.Invariant($"submitMs={cost * 1000d / Stopwatch.Frequency / n:F3} vsClosedMs={avg - baseline:F3} vsPrevMs={avg - previous:F3} ") +
                FormattableString.Invariant($"liveAvg={(cloudCount + dialCount) / (double)n:F1} liveMinMax={low}/{high} mainAvg={cloudCount / (double)n:F1} jetsAvg={dialCount / (double)n:F1} ") +
                $"activeSounds={active} playingNOSOUND={playing}");
            previous = avg;
        }

        try
        {
            // 切换发射率后等最长寿命，避免把上一档的粒子计入。转身、回头和清空后只等镜头稳定。
            float mainLife = cloud.main.startLifetime.constantMax;
            float jetLife = dials.Max(d => d.LeakParticleSystem.main.startLifetime.constantMax);
            foreach (string mode in new[] { "stock", "qol" })
            {
                if (mode == "qol")
                    GasMist.Tune(gas, dials);
                Room.Trace($"[GasPerf] mode={mode} mainLimit={cloud.main.maxParticles} " +
                    $"jetRate={dials[0].LeakParticleSystem.emission.rateOverTimeMultiplier:F3} mainLife={mainLife} jetLife={jetLife}");
                yield return Sample(mode, "closed", 0, false, 2);
                yield return Sample(mode, "half", dials.Count / 2, false, mainLife);
                yield return Sample(mode, "open", dials.Count, true, mainLife);
                yield return Sample(mode, "back", dials.Count, true, 1, away: true);
                yield return Sample(mode, "return", dials.Count, true, 1);
                yield return Sample(mode, "doneClosed", 0, true, jetLife);
                if (_failed != 0)
                    yield break;
                // 完成后原版主雾持续发射。最后单独撤销练习中的完成状态，等同镜头回到无雾基线。
                gas.IsCompletedVar.Value = false;
                cloud.Clear(false);
                yield return Sample(mode, "reset", 0, false, 1);
            }
        }
        finally
        {
            probe.Sample = null;
            Object.Destroy(probe.gameObject);
            RenderTexture.ReleaseTemporary(target);
            cam.transform.SetPositionAndRotation(home.position, home.rotation);
            gas.IsCompletedVar.Value = false;
            gas.CompletedBy = originalActor;
            var main = cloud.main;
            main.maxParticles = originalLimit;
            cloud.Clear(false);
            for (int i = 0; i < dials.Count; i++)
            {
                dials[i].IsOpenVar.Value = false;
                var emission = dials[i].LeakParticleSystem.emission;
                emission.rateOverTimeMultiplier = rates[i];
                dials[i].LeakParticleSystem.Clear(false);
            }
        }
    }
}
