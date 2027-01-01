using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

// 在真餐厅里拍暂离牌。这里只摆站位、改技能状态、藏起离开的人，牌子、烟、圈和晃动都走正式代码。
// -ratlab-away-spot 是「x,z,方位角」，镜头站在方位角那一侧。
internal static partial class RoomChecks
{
    // 单机只有一条连接，练习房每次刷新都会用空状态盖掉决斗和放逐。拍摄时改发这里摆好的。
    [HarmonyPatch]
    private static class StagedAway
    {
        internal static DuelState Duel;
        internal static ExileState Exile;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-away-check");

        [HarmonyPostfix, HarmonyPatch(typeof(ChefSkills), nameof(ChefSkills.Write))]
        private static void Write(ref Frame frame) => (frame.Duel, frame.Exile) = (Duel, Exile);
    }

    private static string AwayFolder => Directory.CreateDirectory(Path.Combine(Paths.GameRootPath, "away")).FullName;

    private static IEnumerator CheckAway()
    {
        var args = Environment.GetCommandLineArgs();
        string Arg(string name, string fallback) => args.SkipWhile(a => a != name).Skip(1).FirstOrDefault() ?? fallback;
        var spots = Arg("-ratlab-away-spot", "-0.89,-7.22,180").Split(';')
            .Select(s => s.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray()).ToArray();
        var shots = Arg("-ratlab-away-shots", "stills").Split(',');
        Room.Select(Course.Sprint);
        yield return Delay(.6f);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[1];
        foreach (var mouse in Exercises.Mice.Skip(2))
            Hide(mouse, true);
        chef.FlashlightOnVar.Value = false;
        Application.targetFrameRate = 30;
        for (int i = 0; i < spots.Length; i++)
        {
            string tag = spots.Length > 1 ? $"s{i}-" : "";
            var spot = new Vector3(spots[i][0], 0, spots[i][1]);
            float bearing = spots[i][2];
            if (shots.Contains("scout"))
                yield return AwayScout(tag, chef, rat, spot, bearing);
            if (shots.Contains("size"))
                yield return AwaySizes(chef, rat, spot, bearing);
            if (shots.Contains("stills"))
                yield return AwayStills(tag, chef, rat, spot, bearing);
            if (shots.Contains("clips"))
                yield return AwayClips(tag, chef, rat, spot, bearing);
        }
    }

    private static void Hide(PlayerController actor, bool hidden)
    {
        foreach (var part in actor.GetComponentsInChildren<Renderer>(true))
            part.forceRenderingOff = hidden;
    }

    private static double ServerNow => GameManager.instance.NetworkManager.ServerTime.Time;

    // 镜头用真人的眼睛：操控权交给旁观的鼠或厨师，画面由原版相机跟随。
    private static IEnumerator Watch(PlayerController viewer, Vector3 from, Vector3 at)
    {
        foreach (var actor in GameManager.instance.AllPlayerControllers)
            if (actor != viewer)
                actor.ControllingClientIdVar.Value = RatStatus.Parked;
        viewer.ControllingClientIdVar.Value = GameManager.instance.NetworkManagerReal.LocalClientId;
        for (int pass = 0; pass < 2; pass++)
        {
            if (viewer is ChefController chef)
            {
                var stand = from + Vector3.up * (chef.CharacterController.height * .5f - chef.CharacterController.center.y);
                var sight = at - chef.CameraPositionTransform.position;
                Exercises.PlaceChef(stand, LayoutDrills.Flat(at - from), pass == 0 ? 10 :
                    Mathf.Atan2(-sight.y, LayoutDrills.Flat(sight).magnitude) * Mathf.Rad2Deg);
            }
            else
            {
                var rat = (RatController)viewer;
                rat.InFirstPersonVar.Value = true;
                var eye = pass == 0 ? from + Vector3.up * .12f : rat.FirstPersonCameraPosition.position;
                rat.TeleportTo(from + Vector3.up * .11f, Quaternion.LookRotation(at - eye));
                GameCamera.instance.HardsetPosition();
            }
            yield return Delay(.8f);
        }
        Room.Trace(FormattableString.Invariant($"MEASURE eye={GameCamera.instance.transform.position:F3} fov={GameCamera.instance.Cam.fieldOfView:F1} viewer={viewer.name}"));
    }

    private static void StandAt(PlayerController actor, Vector3 floor, Vector3 facing)
    {
        if (actor is ChefController chef)
            Exercises.PlaceChef(floor + Vector3.up * (chef.CharacterController.height * .5f - chef.CharacterController.center.y), facing, 5);
        else
            ((RatController)actor).TeleportTo(floor + Vector3.up * .11f, Quaternion.LookRotation(facing));
    }

    private static DuelState Challenge(ChefController chef, RatController rat, double seconds)
    {
        var cook = chef.CharacterController.transform;
        var mouse = rat.CharacterController.transform.position;
        return new DuelState
        {
            Phase = DuelPhase.Active,
            Chef = chef.NetworkObjectId,
            Rat = rat.NetworkObjectId,
            Gun = ulong.MaxValue,
            Until = ServerNow + seconds,
            Ammo = Gunslinger.Rounds,
            ChefX = cook.position.x,
            ChefY = cook.position.y,
            ChefZ = cook.position.z,
            ChefYaw = cook.eulerAngles.y,
            RatX = mouse.x,
            RatY = mouse.y,
            RatZ = mouse.z,
            RatYaw = rat.AllVisuals.eulerAngles.y
        };
    }

    private static ExileState Banish(ChefController chef, RatController rat, double seconds)
    {
        var mouse = rat.CharacterController.transform.position;
        return new ExileState
        {
            Kind = ExileKind.Rope,
            Seed = 1,
            Chef = chef.NetworkObjectId,
            Rat = rat.NetworkObjectId,
            Until = ServerNow + seconds,
            RatX = mouse.x,
            RatY = mouse.y,
            RatZ = mouse.z,
            RatYaw = rat.AllVisuals.eulerAngles.y
        };
    }

    private static void Leave(DuelState duel = default, ExileState exile = default)
    {
        (StagedAway.Duel, StagedAway.Exile) = (duel, exile);
        Hide(Exercises.Chef, duel.Phase == DuelPhase.Active);
        Hide(Exercises.Mice[1], duel.Phase == DuelPhase.Active || exile.Kind != ExileKind.None);
        Room.Refresh();
    }

    private static void Table(PlayerController actor, double until)
    {
        var body = actor.CharacterController.transform;
        var facing = actor is RatController rat ? rat.AllVisuals : body;
        Hide(actor, until != 0);
        Session.Emit(new Cast
        {
            Kind = EffectKind.Away,
            Actor = actor.NetworkObjectId,
            Start = until,
            X = body.position.x,
            Y = body.position.y,
            Z = body.position.z,
            Yaw = facing.eulerAngles.y
        });
    }

    private static IEnumerable<Transform> AwaySigns() =>
        Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Where(t => t.name == "RatLab · Away");

    private static void DescribeAway()
    {
        foreach (var root in AwaySigns())
        {
            var parts = root.GetComponentsInChildren<MeshRenderer>();
            var bounds = parts[0].bounds;
            Room.Trace(FormattableString.Invariant($"MEASURE sign at={root.position:F3} yaw={root.eulerAngles.y:F0} size={bounds.size:F3} bottom={bounds.min.y:F3} ") +
                $"parts={string.Join(",", parts.Select(p => p.name))} colliders={root.GetComponentsInChildren<Collider>().Length}");
        }
    }

    // 同一帧里连渲多次，等抗锯齿和环境光遮蔽稳定。
    private static void SaveAway(string file, int width, int height, int renders)
    {
        var cam = GameCamera.instance.Cam;
        Canvas.ForceUpdateCanvases();
        var target = RenderTexture.GetTemporary(width, height, 24);
        for (int i = 0; i < renders; i++)
            RenderPipeline.SubmitRenderRequest(cam, new RenderPipeline.StandardRequest { destination = target });
        var picture = new Texture2D(width, height, TextureFormat.RGB24, false);
        var active = RenderTexture.active;
        RenderTexture.active = target;
        picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        RenderTexture.active = active;
        RenderTexture.ReleaseTemporary(target);
        File.WriteAllBytes(Path.Combine(AwayFolder, file), file.EndsWith(".png") ? picture.EncodeToPNG() : picture.EncodeToJPG(96));
        Object.Destroy(picture);
    }

    private static void Still(string name) => SaveAway(name + ".png", 1920, 1080, 40);

    private static IEnumerator AwayScout(string tag, ChefController chef, RatController rat, Vector3 spot, float bearing)
    {
        var toViewer = Quaternion.Euler(0, bearing, 0) * Vector3.forward;
        StandAt(chef, spot, toViewer);
        StandAt(rat, spot + Vector3.Cross(Vector3.up, toViewer) * .9f + toViewer * .4f, toViewer);
        yield return Watch(Exercises.Mice[0], spot + toViewer * 2.6f, spot + Vector3.up * .55f);
        Still(tag + "scout-before");
        Leave(Challenge(chef, rat, 10));
        yield return Delay(3);
        DescribeAway();
        Still(tag + "scout-near");
        Leave();
        yield return Delay(.5f);
    }

    private static IEnumerator AwayStills(string tag, ChefController chef, RatController rat, Vector3 spot, float bearing)
    {
        var toViewer = Quaternion.Euler(0, bearing, 0) * Vector3.forward;
        var witness = Exercises.Mice[0];
        // 决斗：厨师的大牌，近看、远看、最后两秒。
        foreach (var (name, distance, height, left) in new[] { ("chef-near", 2.2f, .55f, 6f), ("chef-far", 9f, .5f, 6f), ("chef-last", 2.2f, .55f, 1.2f) })
        {
            StandAt(chef, spot, toViewer);
            StandAt(rat, spot + Vector3.Cross(Vector3.up, toViewer) * .8f + toViewer * .3f, toViewer);
            yield return Watch(witness, spot + toViewer * distance, spot + Vector3.up * height);
            yield return Stage(tag + name, Challenge(chef, rat, left + 3), default);
        }
        // 放逐后，同一块鼠牌上的倒计时圈要从队友和厨师的眼高都看得清。
        foreach (var (name, viewer, distance, left) in new (string, PlayerController, float, float)[]
        {
            ("rat-near", witness, 1f, 18), ("rat-far", witness, 9, 18), ("rat-last", witness, 1f, 1.2f),
            ("exile-chef-near", chef, 2.2f, 18), ("exile-chef-far", chef, 9, 18), ("exile-chef-last", chef, 2.2f, 1.2f)
        })
        {
            if (viewer == chef)
                Hide(witness, true);
            else
                StandAt(chef, spot - toViewer * 1.2f + Vector3.Cross(Vector3.up, toViewer) * 1.2f, toViewer);
            StandAt(rat, spot, toViewer);
            // 藏不掉离开的厨师手里那束光，只在他留在餐厅时开手电。
            chef.FlashlightOnVar.Value = viewer == chef;
            yield return Watch(viewer, spot + toViewer * distance, spot + Vector3.up * .22f);
            yield return Stage(tag + name, default, Banish(chef, rat, left + 3));
            Hide(witness, false);
        }
        chef.FlashlightOnVar.Value = false;
    }

    private static IEnumerator Stage(string name, DuelState duel, ExileState exile)
    {
        Leave(duel, exile);
        yield return Delay(3);
        DescribeAway();
        Still(name);
        Leave();
        yield return Delay(.6f);
    }

    private static IEnumerator AwayClips(string tag, ChefController chef, RatController rat, Vector3 spot, float bearing)
    {
        var toViewer = Quaternion.Euler(0, bearing, 0) * Vector3.forward;
        var side = Vector3.Cross(Vector3.up, toViewer);
        var witness = Exercises.Mice[0];

        StandAt(chef, spot, toViewer);
        StandAt(rat, spot + side * .9f + toViewer * .4f, toViewer);
        yield return Watch(witness, spot + toViewer * 2.6f, spot + Vector3.up * .6f);
        yield return Film(tag + "duel", 12.5f, (1, () => Leave(Challenge(chef, rat, 10))), (11, () => Leave()));

        StandAt(chef, spot - toViewer * 2.2f + side * 1.1f, toViewer);
        StandAt(rat, spot, toViewer);
        yield return Watch(witness, spot + toViewer * 1.1f, spot + Vector3.up * .22f);
        // 和正式的猜碗一样，先发摆桌的宽限，入碗后才开始六秒。
        yield return Film(tag + "bowls", 9.5f, (1, () => Table(rat, ServerNow + 11)), (1.8f, () => Table(rat, ServerNow + 6)), (7.8f, () => Table(rat, 0)));

        Hide(witness, true);
        chef.FlashlightOnVar.Value = true;
        StandAt(rat, spot, toViewer);
        yield return Watch(chef, spot + toViewer * 2.4f, spot + Vector3.up * .25f);
        yield return Film(tag + "exile", 9.5f, (1, () => Leave(exile: Banish(chef, rat, 7))), (8, () => Leave()));
        chef.FlashlightOnVar.Value = false;
        Hide(witness, false);
    }

    // 牌子不能比本人的碰撞体大，不然厨师会照着它伸手抓空。老鼠牌的耳朵可以高出 2 厘米。
    private static void CheckSize(PlayerController actor)
    {
        var root = AwaySigns().OrderBy(sign => (sign.position - actor.CharacterController.transform.position).sqrMagnitude).First();
        var parts = root.GetComponentsInChildren<MeshRenderer>();
        var box = parts[0].bounds;
        foreach (var part in parts)
            box.Encapsulate(part.bounds);
        // 鼠的预制体整体放大两倍，胶囊的半径和高要乘上它才是米。
        var capsule = actor.CharacterController;
        var body = Vector3.Scale(new Vector3(2 * capsule.radius, capsule.height, 2 * capsule.radius), capsule.transform.lossyScale);
        float limit = body.y + (actor is RatController ? .02f : 0);
        var reach = box.center - root.position;
        Check(FormattableString.Invariant($"away sign fits its owner: {actor.name} sign={box.size:F3} off={reach:F3} body={body:F3}"),
            box.size.x / 2 + Mathf.Abs(reach.x) < body.x / 2 + .001f && box.size.z / 2 + Mathf.Abs(reach.z) < body.z / 2 + .001f &&
            box.max.y - root.position.y < limit + .001f);
    }

    // 牌子旁边站一只真老鼠比大小：开阔地近看、墙洞、厨师 3 米和 6 米外低头看。
    private static IEnumerator AwaySizes(ChefController chef, RatController rat, Vector3 spot, float bearing)
    {
        var toViewer = Quaternion.Euler(0, bearing, 0) * Vector3.forward;
        var side = Vector3.Cross(Vector3.up, toViewer);
        RatController witness = Exercises.Mice[0], real = Exercises.Mice[2];
        Hide(real, false);
        StandAt(chef, spot, toViewer);
        StandAt(rat, spot + side * .9f + toViewer * .4f, toViewer);
        yield return Watch(witness, spot + toViewer * 3f, spot + Vector3.up * .7f);
        Leave(Challenge(chef, rat, 9));
        yield return Delay(3);
        CheckSize(chef);
        CheckSize(rat);
        Still("size-both");
        Leave();
        yield return Delay(.6f);

        // 厨房和吧台之间的墙洞，洞高 0.24 米，沿 x 方向穿过去。
        var hole = new Vector3(1.95f, 0, -10.615f);
        foreach (var (name, viewer, floor, facing, eye, beside) in new (string, PlayerController, Vector3, Vector3, Vector3, Vector3)[]
        {
            ("near", witness, spot, toViewer, spot + toViewer * .9f, side * .32f),
            ("hole", witness, hole, Vector3.left, new Vector3(1.05f, 0, -10.55f), new Vector3(-.28f, 0, .3f)),
            ("chef-3m", chef, spot, toViewer, spot + toViewer * 3, side * .32f),
            ("chef-6m", chef, spot, toViewer, spot + toViewer * 6, side * .32f)
        })
        {
            Hide(witness, viewer == chef);
            chef.FlashlightOnVar.Value = viewer == chef;
            if (viewer != chef)
                StandAt(chef, spot + toViewer * 4, toViewer);
            StandAt(rat, floor, facing);
            StandAt(real, floor + beside, facing);
            yield return Watch(viewer, eye, floor + Vector3.up * .1f);
            yield return Stage("size-" + name, default, Banish(chef, rat, 9));
        }
        chef.FlashlightOnVar.Value = false;
        Hide(witness, false);
        Hide(real, true);
    }

    private static IEnumerator Film(string name, float length, params (float At, Action Do)[] cues)
    {
        var folder = Path.Combine(AwayFolder, name);
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
        Directory.CreateDirectory(folder);
        // 自动曝光和抗锯齿先收敛，片头不闪。
        SaveAway(name + "/warm.jpg", 1280, 720, 60);
        var times = new List<string>();
        using var tap = new SoundTap();
        float start = Time.realtimeSinceStartup;
        int next = 0;
        for (int frame = 0; Time.realtimeSinceStartup - start < length; frame++)
        {
            float t = Time.realtimeSinceStartup - start;
            while (next < cues.Length && t >= cues[next].At)
                cues[next++].Do();
            // 等到下一帧再拍。牌子每帧收尾时才画圈，当场拍会少一格。
            yield return null;
            SaveAway($"{name}/{frame:D4}.jpg", 1280, 720, 1);
            times.Add(t.ToString("F4", CultureInfo.InvariantCulture));
        }
        File.WriteAllLines(Path.Combine(folder, "times.txt"), times);
        var (seconds, peak) = tap.Save(Path.Combine(folder, "sound.wav"));
        Check($"away sound recorded {seconds:F1}s peak={peak:F2}", peak > 0 && Mathf.Abs(seconds - length) < .5f);
        Room.Trace($"MEASURE film {name} frames={times.Count} seconds={length}");
    }
}
