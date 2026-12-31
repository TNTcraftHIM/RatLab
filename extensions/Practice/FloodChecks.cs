using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Rooms;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

/// <summary>沉船餐厅的检查。身体只在起点摆放一次，走、潜、跳都给原版输入，让物理步自己算。</summary>
internal static partial class RoomChecks
{
    // 深水和岸上各一条没有家具的直路，都朝东走，厨师也过得去。
    private static readonly Vector3 WetLane = new(2.6f, 0f, 5.65f), DryLane = new(2.6f, 0f, -3.85f);

    private static IEnumerator CheckFloodedBistro()
    {
        var game = GameManager.instance;
        int stars = game.RestaurantRatingVar.Value;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var deck = GameObject.Find(NativeFloodedBistro.RootName).transform.Find(NativeFloodedBistro.DeckName);
        if (!rat.IsControlled)
            ReorderLab.SwitchSide();
        yield return FloodTilt(rat);
        yield return FloodSplash(rat, chef);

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
                nowShore < shore && nowBow > bow && Mathf.Abs(deck.position.y) < .001f);
            (shore, bow) = (nowShore, nowBow);
            if (!rat.IsControlled)
                ReorderLab.SwitchSide();
            yield return FloodSwim(stage, rat);
            yield return FloodReach(stage, rat);
            yield return FloodWade(stage, rat, chef);
            yield return FloodPictures(stars - left, rat);
        }
        yield return FloodCrossing(rat, chef);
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
            !roots.Any(o => o && o.name == NativeFloodedBistro.RootName) && Feet(rat) < .06f && lean < .001f && lamps < 1f);
    }

    private static float Feet(PlayerController actor) => actor.CharacterController.bounds.min.y;
    private static float DeckAt(float z) => NativeFloodedBistro.Surface(z) - NativeFloodFloat.Draft;
    private static Vector3 At(PlayerController actor) => actor.CharacterController.bounds.center;
    private static void Jump(RatController rat) => AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;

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

    private static IEnumerator FloodStride(PlayerController actor, Vector3 lane, System.Action<float> speed)
    {
        ReorderPosition(actor, lane + Vector3.up * Mathf.Max(0f, actor is RatController ? DeckAt(lane.z) : 0f), Vector3.right);
        yield return Delay(.6f);
        DrillInput.Move = Vector2.up;
        yield return Delay(.5f);
        var from = At(actor);
        float start = Time.time;
        yield return Delay(.7f);
        speed(LayoutDrills.Flat(At(actor) - from).magnitude / (Time.time - start));
        DrillInput.Move = Vector2.zero;
        yield return Delay(.3f);
    }

    // 浮着和走在地上一样快。轻轻一跳就上桌，低头往前就潜到底，水底一跳就回水面。
    private static IEnumerator FloodSwim(string stage, RatController rat)
    {
        float wet = 0f, dry = 0f;
        yield return FloodStride(rat, WetLane, v => wet = v);
        float off = Feet(rat) - DeckAt(At(rat).z);
        Check($"{stage} a rat floats, feet off the deck by {off:F3}", Mathf.Abs(off) < .03f && rat.IsGroundedVar.Value);
        yield return FloodStride(rat, DryLane, v => dry = v);
        Check($"{stage} swimming is as fast as walking, {wet:F2} vs {dry:F2} m/s", Mathf.Abs(wet / dry - 1f) < .03f);

        // 北窗下的四人桌，桌面 1.13 米。先看桌子底下浮不浮得起来，再从南边的水面起跳。
        var top = GameObject.Find("ReadyTable (6)").transform.Find("table_rectangular (3)").GetComponent<Renderer>().bounds;
        var under = new Vector3(top.center.x, 0f, top.max.z - .45f);
        ReorderPosition(rat, under + Vector3.up * (DeckAt(under.z) - .015f), Vector3.back);
        yield return Delay(.5f);
        Check($"{stage} a rat floats under the north table, feet off the deck by {Feet(rat) - DeckAt(At(rat).z):F3} at={At(rat):F2}",
            Mathf.Abs(Feet(rat) - DeckAt(At(rat).z)) < .04f && At(rat).y < top.min.y);
        ReorderPosition(rat, new Vector3(top.center.x, DeckAt(top.min.z - .35f), top.min.z - .35f), Vector3.forward);
        yield return Delay(.5f);
        Jump(rat);
        DrillInput.Move = Vector2.up;
        yield return Delay(.45f);
        DrillInput.Move = Vector2.zero;
        yield return Delay(.5f);
        Check($"{stage} one jump from the water lands on the table, feet={Feet(rat):F2} top={top.max.y:F2}",
            Mathf.Abs(Feet(rat) - top.max.y) < .06f);
    }

    // 地上够得着的东西，淹了也要潜得到、回得来。坐标是原版的鼠管口、餐厅笼位、藏身箱、掉渣的地面，和模组的 5 号法阵。
    // 北墙管口往南 0.7 米是原版的地洞，所以就近下潜。Away 是下潜处离目标多远。厨房和办公室的管口在柜子和电视桌底下，要从外面的水面潜下去再走进来。
    private static readonly (string Name, Vector3 Spot, Vector3 Open, float Away)[] Sunken =
    {
        ("north pipe", new(9.32f, 0f, 8.36f), Vector3.back, .4f), ("kitchen pipe", new(1.40f, 0f, .66f), Vector3.left, 1.9f),
        ("office pipe", new(-12.6f, 0f, 2.36f), Vector3.back, 1.16f), ("dining cage", new(8.0f, 0f, 3.2f), Vector3.back, 0f),
        ("bookcase crumbs", new(-.6f, 0f, 6f), Vector3.right, 0f), ("north box", new(11.4f, 0f, 7.3f), Vector3.back, 0f),
        ("corner box", new(13.4f, 0f, 7.6f), Vector3.back, 0f), ("east dining ritual", new(11.8f, 0f, 2.4f), Vector3.left, 0f)
    };

    private static IEnumerator FloodReach(string stage, RatController rat)
    {
        foreach (var (name, spot, open, far) in Sunken)
        {
            float deck = DeckAt(spot.z);
            if (deck < .1f)
                continue;
            // 从旁边的水面低头游过去，沉到底接着走。
            float away = far > 0f ? far : Mathf.Max(.35f, deck);
            var start = spot + open * away;
            start.y = DeckAt(start.z);
            ReorderPosition(rat, start, Vector3.down * 1.2f - open);
            yield return Delay(.4f);
            float afloat = Feet(rat) - DeckAt(At(rat).z);
            bool floated = Mathf.Abs(afloat) < .04f;
            DrillInput.Move = Vector2.up;
            float near = float.MaxValue;
            for (float until = Time.time + 3.2f; Time.time < until && near > .15f; near = Mathf.Min(near, FloodGap(rat, spot)))
                yield return null;
            DrillInput.Move = Vector2.zero;
            yield return Delay(.3f);
            bool sank = Feet(rat) < .06f;
            // 停手平视，仍留在水底。退回下潜的地方再起跳，头顶没有家具。
            rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(open);
            DrillInput.Move = Vector2.up;
            for (float until = Time.time + 3f; Time.time < until && LayoutDrills.Flat(At(rat) - spot).magnitude < away;)
                yield return null;
            DrillInput.Move = Vector2.zero;
            yield return Delay(.2f);
            bool stayed = Feet(rat) < .06f;
            Jump(rat);
            yield return Delay(1.1f);
            bool rose = Mathf.Abs(Feet(rat) - DeckAt(At(rat).z)) < .04f;
            Check($"{stage} a rat dives to the {name} and jumps back up, gap={near:F2} floated={floated}({afloat:F2}) sank={sank} stayed={stayed} rose={rose} feet={Feet(rat):F2} at={At(rat):F2}",
                floated && near <= .15f && sank && stayed && rose);
        }
    }

    private static float FloodGap(RatController rat, Vector3 spot) => Feet(rat) < .06f ? LayoutDrills.Flat(At(rat) - spot).magnitude : float.MaxValue;

    // 厨师踩着地走，不变慢。浮着的和潜在水底的鼠都抓得到。
    private static IEnumerator FloodWade(string stage, RatController rat, ChefController chef)
    {
        ReorderLab.SwitchSide();
        float wet = 0f, dry = 0f;
        yield return FloodStride(chef, WetLane, v => wet = v);
        bool floor = Feet(chef) < .1f;
        yield return FloodStride(chef, DryLane, v => dry = v);
        Check($"{stage} the chef wades on the floor at full speed, {wet:F2} vs {dry:F2} m/s", floor && Mathf.Abs(wet / dry - 1f) < .03f);

        var grip = rat.GetComponentInChildren<RatPickupInteractable>(true);
        foreach (bool deep in new[] { false, true })
        {
            var spot = WetLane + Vector3.right * 2.2f + Vector3.up * (deep ? 0f : DeckAt(WetLane.z));
            ReorderPosition(rat, spot, Vector3.forward);
            ReorderPosition(chef, WetLane + Vector3.right * .9f, Vector3.right);
            yield return Delay(.5f);
            var eye = chef.CameraPositionTransform;
            for (float until = Time.time + .6f; Time.time < until;)
            {
                eye.rotation = Quaternion.LookRotation(At(rat) - eye.position);
                yield return null;
            }
            Check($"{stage} the chef can grab a rat {(deep ? "on the bottom" : "on the surface")}, feet={Feet(rat):F2}",
                Mathf.Abs(Feet(rat) - Mathf.Max(0f, deep ? 0f : DeckAt(At(rat).z))) < .05f && chef.PossibleInteractables.Contains(grip));
        }
    }

    // 只在起点摆一次，从岸上一路走到船头，中间不挪人。路线按练习副本量出的可走格子选。
    private static IEnumerator FloodCrossing(RatController rat, ChefController chef)
    {
        if (!rat.IsControlled)
            ReorderLab.SwitchSide();
        var top = GameObject.Find("ReadyTable (6)").transform.Find("table_rectangular (3)").GetComponent<Renderer>().bounds;
        ReorderPosition(rat, new Vector3(8.05f, 0f, -5.05f), Vector3.forward);
        yield return Delay(.5f);
        bool dry = Feet(rat) < .06f;
        yield return FloodFollow(rat, new(7.95f, 0f, -4.45f), new(6.75f, 0f, 5.45f), new(7.65f, 0f, 6.15f), new(top.center.x, 0f, top.min.z - .35f));
        bool swam = Mathf.Abs(Feet(rat) - DeckAt(At(rat).z)) < .04f;
        rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(Vector3.forward);
        yield return Delay(.2f);
        Jump(rat);
        DrillInput.Move = Vector2.up;
        yield return Delay(.45f);
        DrillInput.Move = Vector2.zero;
        yield return Delay(.5f);
        Check($"a rat walks from dry land into the bow, swims and hops onto the table, dry={dry} swam={swam} at={At(rat):F2}",
            dry && swam && Mathf.Abs(Feet(rat) - top.max.y) < .06f);

        ReorderLab.SwitchSide();
        ReorderPosition(chef, new Vector3(3.05f, 0f, -4.05f), Vector3.forward);
        yield return Delay(.5f);
        float start = Time.time;
        yield return FloodFollow(chef, new(4.05f, 0f, -2.55f), new(4.15f, 0f, 1.05f), new(5.45f, 0f, 2.35f), new(6.25f, 0f, 3.45f), new(6.45f, 0f, 5.55f));
        Check($"the chef wades from the kitchen door to the bow in {Time.time - start:F1}s, at={At(chef):F2}", Feet(chef) < .1f &&
            LayoutDrills.Flat(At(chef) - new Vector3(6.45f, 0f, 5.55f)).magnitude < .3f);
    }

    private static IEnumerator FloodFollow(PlayerController actor, params Vector3[] path)
    {
        DrillInput.Move = Vector2.up;
        foreach (var point in path)
            for (float until = Time.time + 12f; Time.time < until && LayoutDrills.Flat(At(actor) - point).magnitude > .2f;)
            {
                var facing = Quaternion.LookRotation(LayoutDrills.Flat(point - At(actor)));
                if (actor is RatController rat)
                    rat.FirstPersonCameraPosition.rotation = facing;
                else
                    actor.CharacterController.transform.rotation = facing;
                yield return null;
            }
        DrillInput.Move = Vector2.zero;
        yield return Delay(.3f);
    }

    // 门槛先由原版动画落脚，再看速度和水面。这里只给移动输入，水花全由真实脚步喷出。
    private static IEnumerator FloodSplash(RatController rat, ChefController chef)
    {
        var drops = GameObject.Find(NativeFloodedBistro.RootName).transform.Find(NativeFloodSplash.DropsName)
            .GetComponent<ParticleSystem>();
        int splashes = 0, frames = 0;
        IEnumerator Go(PlayerController actor, Vector3 start, Vector3 heading, string preview = null)
        {
            ReorderPosition(actor, start, heading);
            yield return Delay(.5f);
            splashes = frames = 0;
            int previous = drops.particleCount;
            DrillInput.Move = Vector2.up;
            for (float until = Time.time + 1.2f; Time.time < until; frames++)
            {
                yield return null;
                if (drops.particleCount > previous && ++splashes == 3 && preview != null)
                    Snapshot(preview);
                previous = drops.particleCount;
            }
            DrillInput.Move = Vector2.zero;
            yield return Delay(.5f);
        }

        var swim = WetLane + Vector3.up * DeckAt(WetLane.z);
        yield return Go(rat, swim, Vector3.right);
        Check("a paddling rat leaves the water quiet", splashes == 0);
        rat.IsSprinting = true;
        yield return Go(rat, swim, Vector3.right, "flood-rat-run");
        Check($"a sprinting rat splashes once per step, got {splashes} in {frames} frames", splashes is >= 3 and <= 14);
        rat.IsSprinting = true;
        yield return Go(rat, new Vector3(WetLane.x, 0f, 7f), Vector3.right);
        Check("a rat running along the bottom leaves the surface quiet", splashes == 0 && Feet(rat) < .06f);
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
        float shore = NativeFloodedBistro.ShoreAt(NativeFloodedBistro.Sunk), deck = DeckAt(5.4f);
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
            ("rat-deep", new Vector3(9.3f, deck, 5.4f), new Vector3(1f, -.02f, .1f)),
            ("rat-under", new Vector3(9.3f, 0f, 5.4f), new Vector3(1f, .08f, .1f))
        })
        {
            ReorderPosition(rat, at, heading);
            yield return Delay(.8f);
            Snapshot($"flood-{tasks}-{name}");
        }
    }
}
