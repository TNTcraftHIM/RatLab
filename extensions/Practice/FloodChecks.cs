using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Practice;

/// <summary>沉船餐厅的检查。身体只在起点摆放一次，走和跑都给原版输入，让物理步自己算。</summary>
internal static partial class RoomChecks
{
    // 水里和岸上各一条没有家具的直路，都朝东走，厨师也过得去。水里那条开局刚好淹不过鼠的头。
    private static readonly Vector3 WetLane = new(2.6f, 0f, 5.65f), DryLane = new(2.6f, 0f, -3.85f);

    private static IEnumerator CheckFloodedBistro()
    {
        var game = GameManager.instance;
        int stars = game.RestaurantRatingVar.Value;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        if (!rat.IsControlled)
            ReorderLab.SwitchSide();
        yield return FloodTilt(rat);
        yield return FloodSplash(rat, chef);
        yield return FloodUnder(rat);

        float shore = float.MaxValue, bow = 0f;
        for (int left = stars; left > 0; left--)
        {
            game.RestaurantRatingVar.Value = left;
            float target = Mathf.Clamp01((stars - left) / (stars - 1f));
            yield return new WaitUntil(() => NativeFloodedBistro.Sunk == target);
            yield return Delay(.3f);
            string stage = $"flood after {stars - left} tasks";
            float nowShore = NativeFloodedBistro.ShoreAt(target), nowBow = NativeFloodedBistro.Surface(NativeFloodedBistro.Bow);
            Check($"{stage} reaches further south and deeper, shore={nowShore:F2} bow={nowBow:F2}",
                nowShore < shore && nowBow > bow);
            (shore, bow) = (nowShore, nowBow);
            FloodTunnels(stage, nowShore);
            if (!rat.IsControlled)
                ReorderLab.SwitchSide();
            yield return FloodPictures(stars - left, rat);
        }
        game.RestaurantRatingVar.Value = stars;
        yield return new WaitUntil(() => NativeFloodedBistro.Sunk == 0f);
        if (!rat.IsControlled)
            ReorderLab.SwitchSide();
        FloodMapNames();
        yield return ReorderBookView("flood");
    }

    // Tab 地图上的两条水边线不从房名上穿过。补线网格的顶点都在世界坐标里，落进房名范围就算压字。
    private static void FloodMapNames()
    {
        var map = MinimapCamera.instance.transform.parent;
        var ink = map.Find("RatLab · Floor plan").GetComponent<MeshFilter>().sharedMesh.vertices;
        var crossed = map.GetComponentsInChildren<TextMeshPro>().Where(name => ink.Any(v =>
            v.x > name.renderer.bounds.min.x && v.x < name.renderer.bounds.max.x &&
            v.z > name.renderer.bounds.min.z && v.z < name.renderer.bounds.max.z)).Select(name => name.text).ToArray();
        Check($"flood shore lines leave the room names clear, crossed={string.Join(",", crossed)}", crossed.Length == 0);
    }

    // 换回原图后，镜头摆正，吊灯垂直，鼠在原来的深水处踩得到地。
    private static IEnumerator FloodRestored()
    {
        var rat = Exercises.Mice[0];
        ReorderPosition(rat, WetLane + Vector3.up * .5f, Vector3.right);
        yield return Delay(1f);
        var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
        // 原版厨房和办公室的灯本来就歪不到 1 度。
        float lamps = Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None).Max(lamp => Vector3.Angle(lamp.transform.up, Vector3.up));
        float lean = Mathf.Abs(GameCamera.instance.Cam.transform.right.y);
        Check($"the flood leaves nothing behind, feet={Feet(rat):F3} lean={lean:F4} lamps={lamps:F2}", !NativeFloodedBistro.Active &&
            !roots.Any(o => o && o.name == NativeFloodedBistro.RootName) && Feet(rat) < .06f && lean < .001f && lamps < 1f &&
            GameObject.Find("gracht").GetComponent<Renderer>().enabled);
    }

    // 镜头在水下时效果开，走上岸就关。位置只在起点摆一次，等原版镜头自己跟过去。
    private static IEnumerator FloodUnder(RatController rat)
    {
        var volume = GameObject.Find(NativeFloodedBistro.RootName).transform.Find(NativeFloodUnder.VolumeName).GetComponent<Volume>();
        foreach (var (spot, weight) in new[] { (new Vector3(WetLane.x, 0f, 7f), 1f), (DryLane, 0f) })
        {
            ReorderPosition(rat, spot, Vector3.right);
            yield return Delay(.8f);
            float eye = GameCamera.instance.Cam.transform.position.y, level = NativeFloodedBistro.Surface(spot.z);
            Check($"the picture turns to water only below the surface, eye={eye:F2} level={level:F2} weight={volume.weight:F2}",
                eye < level == weight > 0f && volume.weight == weight);
        }
    }

    // Build 27255890 东窗三色线下的油瓶小室。固定镜头查两个洞心，避免鼠被散物垫高。
    private static void FloodTunnels(string stage, float shore)
    {
        var root = GameObject.Find(NativeFloodedBistro.RootName).transform;
        var volume = root.Find(NativeFloodUnder.VolumeName).GetComponent<Volume>();
        var foam = root.Find(NativeFloodedBistro.FoamName).GetComponent<MeshRenderer>();
        var paint = foam.sharedMaterial;
        const string map = "_BaseColorMap";
        var rings = (Texture2D)paint.GetTexture(map);
        var camera = GameCamera.instance;
        var view = camera.Cam.transform;
        var saved = view.position;
        float weight = volume.weight;

        // 从半透明开始，只看一帧的淡入或淡出方向。另拿鼠大小的包围盒查洗掉面粉的判定。
        void Probe(Vector3 eye, bool wet)
        {
            view.position = eye;
            volume.weight = .5f;
            NativeFloodUnder.Tick(camera);
            bool body = NativeFloodedBistro.InWater(new Bounds(eye, Vector3.one * .2f));
            Check($"{stage} eye={eye:F3} wet={wet} weight={volume.weight:F3} body={body}",
                (wet ? volume.weight > .5f : volume.weight < .5f) && body == wet);
        }

        try
        {
            foreach (var eye in new[] { new Vector3(14.5f, -.34f, 3.5f), new Vector3(15.5f, -.34f, 2.5f) })
            {
                Probe(eye, true);
                // 取洞心周围的青色深浅变化，排除墙脚的白沫。
                var uv = Vector2.Scale(new Vector2(eye.x, eye.z), paint.GetTextureScale(map)) + paint.GetTextureOffset(map);
                int x = Mathf.RoundToInt(uv.x * rings.width), y = Mathf.RoundToInt(uv.y * rings.height);
                int shades = rings.GetPixels(x - 3, y - 3, 6, 6).Where(c => c.a > 0f && c.b > 2f * c.r)
                    .Select(c => c.a).Distinct().Count();
                Check($"{stage} ripples visible from below at {eye:F2}, shades={shades}",
                    foam.enabled && paint.GetFloat("_CullModeForward") == (float)CullMode.Off && shades > 1);
            }
            Probe(new Vector3(13.9f, -.34f, 3.5f), false); // 小室西墙外
            Probe(new Vector3(14.5f, -.51f, 3.5f), false); // 地道底下
            Probe(new Vector3(9.5f, -.34f, 7.5f), true);
            Probe(new Vector3(-11.6f, -.34f, shore - .1f), false); // 西廊岸外仍在水面网格内
            Probe(new Vector3(-11.6f, -.34f, shore + .1f), true);
            Probe(new Vector3(.5f, -.34f, 0f), shore < 0f); // 涨水漫进厨房
            Probe(new Vector3(14.5f, .05f, 3.5f), true);
            Probe(new Vector3(14.5f, NativeFloodedBistro.Surface(3.5f) + .15f, 3.5f), false);
        }
        finally
        {
            view.position = saved;
            volume.weight = weight;
        }
    }

    private static float Feet(PlayerController actor) => actor.CharacterController.bounds.min.y;
    private static Vector3 At(PlayerController actor) => actor.CharacterController.bounds.center;

    // 画面里的「上」要对着水面的法线，准星要和鼠眼看的方向一致。低头按 D 要正好往右走。
    private static IEnumerator FloodTilt(RatController rat)
    {
        var view = GameCamera.instance.Cam.transform;
        foreach (float yaw in new[] { 0f, 90f, 215f })
        {
            ReorderPosition(rat, DryLane + Vector3.right * 3f, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
            yield return Delay(.3f);
            var up = Vector3.ProjectOnPlane(NativeFloodedBistro.Up, view.forward);
            float wrong = Vector3.Angle(up, view.up), aim = Vector3.Angle(view.forward, rat.FirstPersonCameraPosition.forward);
            Check($"flood picture stays level with the water facing {yaw:F0}, off={wrong:F2} aim={aim:F3}", wrong < .2f && aim < .1f);
        }
        ReorderPosition(rat, DryLane + Vector3.right * 1.5f, Quaternion.Euler(60f, 60f, 0f) * Vector3.forward);
        yield return Delay(.3f);
        var from = At(rat);
        DrillInput.Move = Vector2.right;
        yield return Delay(.8f);
        DrillInput.Move = Vector2.zero;
        float skew = Vector3.Angle(LayoutDrills.Flat(At(rat) - from), Quaternion.Euler(0f, 150f, 0f) * Vector3.forward);
        Check($"flood lean stays out of steering while looking down, skew={skew:F2}", skew < .6f);
    }

    // 门槛先由原版动画落脚，再看速度和水面。这里只给移动输入，水花全由真实脚步喷出。
    private static IEnumerator FloodSplash(RatController rat, ChefController chef)
    {
        var drops = GameObject.Find(NativeFloodedBistro.RootName).transform.Find(NativeFloodSplash.DropsName)
            .GetComponent<ParticleSystem>();
        int splashes = 0, frames = 0, voices = 0;
        var steps = Traverse.Create(typeof(NativeFloodSplash)).Field("_ratSteps");
        IEnumerator Go(PlayerController actor, Vector3 start, Vector3 heading, string preview = null)
        {
            ReorderPosition(actor, start, heading);
            yield return Delay(.5f);
            splashes = frames = 0;
            int previous = drops.particleCount, heard = Heard();
            DrillInput.Move = Vector2.up;
            for (float until = Time.time + 1.2f; Time.time < until; frames++)
            {
                yield return null;
                if (drops.particleCount > previous && ++splashes == 3 && preview != null)
                    Snapshot(preview);
                previous = drops.particleCount;
            }
            voices = Heard() - heard;
            DrillInput.Move = Vector2.zero;
            yield return Delay(.5f);
        }
        // 第一声踩水时才备好那组声音。
        int Heard() => steps.GetValue() == null ? 0 : steps.Field("_next").GetValue<int>();

        yield return Go(rat, WetLane, Vector3.right);
        Check("a walking rat leaves the water quiet", splashes == 0 && voices == 0);
        rat.IsSprinting = true;
        yield return Go(rat, WetLane, Vector3.right, "flood-rat-run");
        Check($"a sprinting rat splashes once per step, got {splashes} in {frames} frames", splashes is >= 3 and <= 14);
        rat.IsSprinting = true;
        yield return Go(rat, new Vector3(WetLane.x, 0f, 7f), Vector3.right);
        Check($"a rat running with its head under is heard {voices} times but throws no water", splashes == 0 && voices >= 3 && Feet(rat) < .06f);
        rat.IsSprinting = true;
        yield return Go(rat, new Vector3(9.5f, -.5f, 7.5f), Vector3.left);
        Check($"flooded north tunnel sprint at {At(rat):F2}, wet steps={voices}, splashes={splashes}",
            NativeFloodedBistro.FloodedTunnel(At(rat)) && voices > 0 && splashes == 0);
        rat.IsSprinting = true;
        yield return Go(rat, new Vector3(-11.6f, -.5f, 0f), Vector3.back);
        Check($"dry west tunnel sprint at {At(rat):F2}, wet steps={voices}, splashes={splashes}",
            At(rat).y < 0f && At(rat).z < 0f && voices == 0 && splashes == 0);
        rat.IsSprinting = true;
        yield return Go(rat, DryLane, Vector3.right);
        Check("a rat sprinting on the dry side stays dry", splashes == 0);
        rat.IsSprinting = false;

        ReorderLab.SwitchSide();
        chef.MovementStateVar.Value = ChefMovementState.Crouching;
        yield return Go(chef, WetLane, Vector3.right);
        Check("a crouching chef leaves the water quiet", splashes == 0);
        chef.MovementStateVar.Value = ChefMovementState.Default;
        yield return Go(chef, WetLane, Vector3.right, "flood-chef-walk");
        Check($"a striding chef splashes once per step, got {splashes} in {frames} frames", splashes is >= 2 and <= 6);
        ReorderLab.SwitchSide();
    }

    // 鼠的画面用它自己的眼睛和补光，厨师和全景借机位拍。
    private static IEnumerator FloodPictures(int tasks, RatController rat)
    {
        if (!Room.HasArg("-ratlab-preview"))
            yield break;
        float shore = NativeFloodedBistro.ShoreAt(NativeFloodedBistro.Sunk);
        void Shot(string name, Vector3 from, Vector3 to)
        {
            var view = GameCamera.instance.Cam.transform;
            var saved = new Pose(view.position, view.rotation);
            view.SetPositionAndRotation(from, NativeFloodTilt.Lean(Quaternion.LookRotation(to - from)));
            Snapshot($"flood-{tasks}-{name}");
            view.SetPositionAndRotation(saved.position, saved.rotation);
        }
        ReorderPosition(Exercises.Chef, new Vector3(12.3f, 0f, 3.2f), new Vector3(-1f, 0f, .15f));
        yield return Delay(.8f);
        Shot("chef", new Vector3(3.4f, 2.05f, -4.2f), new Vector3(8f, .9f, 2f));
        Shot("chef-deep", new Vector3(12.3f, 2.05f, 3.2f), new Vector3(7f, .8f, 4f));
        Shot("room", new Vector3(14.9f, 3.7f, -8.6f), new Vector3(6f, .2f, 5f));
        ReorderLab.SwitchSide();
        foreach (var (name, at, heading) in new[]
        {
            ("rat-shore", new Vector3(9.3f, 0f, shore - .7f), new Vector3(.3f, -.03f, 1f)),
            ("rat-under", new Vector3(9.3f, 0f, 5.4f), new Vector3(1f, .08f, .1f))
        })
        {
            ReorderPosition(rat, at, heading);
            yield return Delay(.8f);
            Snapshot($"flood-{tasks}-{name}");
        }
    }
}
