using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckDecoyBurst()
    {
        var rat = Exercises.Mice[0];
        var oldMove = DrillInput.Move;
        var game = GameManager.instance;
        Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Sprint, trick: TrickMode.DecoyBurst);
            yield return Delay(.55f);
            var state = Jobs.State(rat);
            Check("burst practice starts with a free rat and no legacy boost", rat.IsControlled &&
                !DecoyBurst.Active && !DecoyBurst.View && !Room.ShowSkills &&
                state.Job == Job.None && state.Wait == 0 && state.BoostUntil == 0);
            var start = rat.AllVisuals.position;
            var heading = Flat(rat.FirstPersonCameraPosition.forward).normalized;
            rat.TauntServerRpc();
            var group = DecoyBurst.View;
            state = Jobs.State(rat);
            Check("one taunt launches six decoys without the old sprint effect", group && DecoyBurst.Count == 6 &&
                DecoyBurst.Left is > 3.90f and <= 4.01f && state.Wait == 0 && state.BoostUntil == 0 &&
                !Object.FindAnyObjectByType<FieldEffects>() && game.RatControllers.Count == 4);
            if (!group)
                yield break;
            var rays = Enumerable.Range(0, 6).Select(i => group.transform.Find("RatLab Rat " + i)).ToArray();
            Check("the six routes share one group and no player body", rays.All(t => t) &&
                !group.GetComponentInChildren<PlayerController>(true) &&
                !group.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) &&
                !group.GetComponentInChildren<Collider>(true) &&
                !group.GetComponentInChildren<Animator>(true) &&
                !group.GetComponentInChildren<SkinnedMeshRenderer>(true));
            if (rays.Any(t => !t))
                yield break;
            var turns = Enumerable.Range(1, 6).Select(i => Quaternion.AngleAxis(360f * i / 7, Vector3.up)).ToArray();
            var center = Flat(start) - .30f * heading;
            var born = rays.Select(t => t.position).ToArray();
            Check("the caster occupies the seventh place on the same ring",
                (Flat(group.transform.position) - center).magnitude < .01f && Enumerable.Range(0, 6).All(i =>
                    (Flat(born[i]) - center - turns[i] * (.30f * heading)).magnitude < .012f));
            var meshes = rays[0].GetComponentsInChildren<MeshFilter>().Where(m => m.sharedMesh &&
                m.transform.parent.name == rat.RatAnimation.Animator.name).Select(m => m.sharedMesh).ToArray();
            Check("all six decoys share the caster's pose", meshes.Length >= 6 &&
                rays.All(t => meshes.All(frame => t.GetComponentsInChildren<MeshFilter>().Any(f => f.sharedMesh == frame))));

            yield return Delay(.09f);
            rat.TauntServerRpc();
            Check("an active cast is not replaced or extended", DecoyBurst.View == group && DecoyBurst.Left < 3.97f);
            yield return Delay(.055f);
            var moving = Enumerable.Range(0, 6).Where(i => rays[i] && rays[i].gameObject.activeInHierarchy).ToArray();
            var camera = GameCamera.instance.Cam;
            bool OnScreen(Vector3 point)
            {
                var p = camera.WorldToViewportPoint(point);
                return p.z > camera.nearClipPlane && p.x is > 0 and < 1 && p.y is > 0 and < 1;
            }
            Check("the player's native orbit shows the caster and all six directions", moving.Length == 6 &&
                camera.cullingMask != 0 && rat.InFirstPersonVar.Value && !rat.InFirstPerson() &&
                OnScreen(rat.AllVisuals.position) && moving.All(i => OnScreen(rays[i].position)));
            Check("a stationary caster no longer launches automatic runners",
                Flat(rat.AllVisuals.position - start).magnitude < .02f &&
                Enumerable.Range(0, 6).All(i => rays[i] && Flat(rays[i].position - born[i]).magnitude < .02f));
            yield return CheckBurstWeave(rat.AllVisuals, start, heading, rays, born);

            Room.Select(Room.Current, trick: TrickLesson.Mode);
            yield return Delay(.5f);
            Check("retry releases every old branch and keeps practice B", !group && meshes.All(m => !m) &&
                rays.All(t => !t) && !DecoyBurst.Active && TrickLesson.Mode == TrickMode.DecoyBurst && OriginalTrickView(rat));
            yield return CheckBurstControls(rat, turns);

            Room.Select(Room.Current, trick: TrickLesson.Mode);
            yield return Delay(.55f);
            rat.TauntServerRpc();
            var repeated = DecoyBurst.View;
            Check("retry permits a fresh six-way cast", repeated && DecoyBurst.Count == 6);
            yield return Delay(4.15f);
            Check("timeout or obstacles leave no active copy", !repeated && !DecoyBurst.Active &&
                DecoyBurst.Count == 0 && DecoyBurst.Left <= 0 && !GameObject.Find("RatLab Rat") &&
                OriginalTrickView(rat));
            rat.TauntServerRpc();
            var third = DecoyBurst.View;
            Check("the next cast has no legacy cooldown", third && Jobs.State(rat).Wait == 0);
            TrickLesson.Next();
            yield return Delay(.4f);
            Check("G returns to the original trickster and releases B", !third && !DecoyBurst.Active &&
                TrickLesson.Mode == TrickMode.Original && Room.ShowSkills && Jobs.State(rat).Job == Job.Trickster);
        }
        finally
        {
            DrillInput.Move = oldMove;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator CheckBurstWeave(Transform body, Vector3 start, Vector3 heading, Transform[] rays, Vector3[] born)
    {
        var probe = new GameObject("Practice burst crossing").AddComponent<MirrorPoseProbe>();
        try
        {
            // 先向右，再折返到左侧。两次都从按键时的中线量，不能靠绕圈把画面上的左右颠倒。
            foreach (int sign in new[] { 1, -1 })
            {
                int index = sign > 0 ? 0 : 5;
                var ray = rays[index];
                var side = sign * Vector3.Cross(Vector3.up, heading);
                float first = 0, gap = 0, nearest = float.PositiveInfinity, travel = 0, counter = 0;
                float limit = Time.time + 1.4f;
                DrillInput.Move = sign * Vector2.right;
                void Read()
                {
                    if (!ray || !ray.gameObject.activeInHierarchy)
                        return;
                    var separation = ray.position - body.position;
                    gap = Vector3.Dot(separation, side);
                    if (float.IsPositiveInfinity(nearest))
                        first = gap;
                    nearest = Mathf.Min(nearest, separation.magnitude);
                    travel = Vector3.Dot(body.position - start, side);
                    counter = Vector3.Dot(born[index] - ray.position, side);
                }
                while (ray && travel < .26f && Time.time < limit)
                {
                    probe.Sample = Read;
                    yield return null;
                }
                Room.Trace($"Burst cross route={index} gap={first:F3}->{gap:F3} nearest={nearest:F3} " +
                    $"caster={travel:F3} counter={counter:F3}");
                Check($"the caster and decoy {index} move against each other, meet and exchange sides",
                    ray && ray.gameObject.activeInHierarchy && first > .1f && gap < -.1f &&
                    nearest < .08f && travel > .22f && counter > .1f);
            }
            Snapshot("burst-cross");
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
            Object.Destroy(probe.gameObject);
        }
    }

    // 厨房这块平地从中心到最近实体有约两米，正式分身和 B 都在这里单独测试碰撞。
    private static void PlaceDecoyTrial(RatController rat)
    {
        rat.TeleportTo(new Vector3(-2.13f, .105f, .19f), Quaternion.identity);
        Physics.SyncTransforms();
        GameCamera.instance.HardsetPosition();
    }

    private static IEnumerator CheckBurstControls(RatController rat, Quaternion[] turns)
    {
        var sprint = (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint);
        var probe = new GameObject("Practice burst pose").AddComponent<MirrorPoseProbe>();
        var scratch = new Mesh();
        try
        {
            PlaceDecoyTrial(rat);
            yield return Delay(.55f);
            var body = rat.AllVisuals;
            var origin = body.position;
            // 独立参照：先反转施法时的横向分量，再转到各自的出生方向。转镜头不重设横轴。
            var right = Vector3.Cross(Vector3.up, rat.FirstPersonCameraPosition.forward).normalized;
            Vector3 Mirror(int i, Vector3 v) => turns[i] * (v - 2f * Vector3.Dot(v, right) * right);
            rat.TauntServerRpc();
            var group = DecoyBurst.View;
            Check("the burst movement trial starts with all six routes", group && DecoyBurst.Count == 6);
            if (!group || DecoyBurst.Count != 6)
                yield break;
            var rays = Enumerable.Range(0, 6).Select(i => group.transform.Find("RatLab Rat " + i)).ToArray();
            var born = rays.Select(t => t.position).ToArray();
            var parts = rat.RatAnimation.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(m => m.name is "rat" or "nose" or "tail")
                .Select(m => (Source: m, Copies: rays.Select(t =>
                    t.GetComponentsInChildren<MeshFilter>().First(f => f.name == m.name)).ToArray())).ToArray();
            var shared = parts.Select(p => p.Copies[0].sharedMesh).ToArray();
            Check("one shared mesh per body, nose and tail", parts.Length == 3 &&
                parts.All(p => p.Copies.All(f => f.sharedMesh && f.sharedMesh == p.Copies[0].sharedMesh)));
            var prior = origin;
            var previous = born.ToArray();
            float last = Time.time;

            // 同一 LateUpdate 里，独立读真人平滑模型、蒙皮顶点和各路最终渲染变换。
            IEnumerator Sample(string stage)
            {
                bool measured = false;
                probe.Sample = () =>
                {
                    if (!group || rays.Any(t => !t || !t.gameObject.activeInHierarchy) || parts.Length != 3)
                        return;
                    var real = body.position;
                    var dt = Time.time - last;
                    float position = 0, angle = 0, speed = 0, pose = 0;
                    if (dt <= 0)
                        return;
                    for (int i = 0; i < rays.Length; i++)
                    {
                        var ray = rays[i];
                        var delta = ray.position - previous[i];
                        var expected = born[i] + Mirror(i, real - origin);
                        var facing = Quaternion.LookRotation(Mirror(i, body.forward), Mirror(i, body.up));
                        position = Mathf.Max(position, Vector3.Distance(ray.position, expected));
                        angle = Mathf.Max(angle, Quaternion.Angle(ray.rotation, facing));
                        speed = Mathf.Max(speed, (delta - Mirror(i, real - prior)).magnitude / dt);
                        previous[i] = ray.position;
                    }
                    int compared = 0;
                    foreach (var (source, copies) in parts)
                    {
                        if (copies.Any(f => !f || !f.sharedMesh || f.sharedMesh != copies[0].sharedMesh ||
                            !f.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled))
                            return;
                        source.BakeMesh(scratch, useScale: false);
                        var vertices = scratch.vertices;
                        var frame = copies[0].sharedMesh.vertices;
                        if (vertices.Length == 0 || vertices.Length != frame.Length)
                            return;
                        for (int v = 0; v < vertices.Length; v++)
                            vertices[v] = source.transform.position + source.transform.rotation * vertices[v] - real;
                        for (int i = 0; i < rays.Length; i++)
                        {
                            var matrix = copies[i].transform.localToWorldMatrix;
                            for (int v = 0; v < vertices.Length; v++)
                                pose = Mathf.Max(pose, Vector3.Distance(matrix.MultiplyPoint3x4(frame[v]),
                                    rays[i].position + Mirror(i, vertices[v])));
                            compared += vertices.Length;
                        }
                    }
                    Room.Trace($"Burst {stage} routes={rays.Length} travel={real - origin:F3} v={(real - prior).magnitude / dt:F3} " +
                        $"positionError={position:F5} speedError={speed:F5} angleError={angle:F3} poseError={pose:F5} vertices={compared}");
                    Check("six copies mirror the caster's displacement, speed, facing and mesh during " + stage,
                        position < .012f && speed < .05f && angle < 1f && pose < .008f);
                    prior = real;
                    last = Time.time;
                    measured = true;
                };
                yield return null;
                Check("all six copies sampled after animation during " + stage, measured);
            }

            DrillInput.Move = Vector2.up;
            yield return Delay(.22f);
            yield return Sample("walk");
            float walk = Vector3.ProjectOnPlane(rat.SyncedVelocity.Value, Vector3.up).magnitude;
            DrillInput.PressSprint = DrillInput.HoldSprint = true;
            yield return null;
            DrillInput.PressSprint = false;
            yield return Delay(.18f);
            yield return Sample("sprint");
            float run = Vector3.ProjectOnPlane(rat.SyncedVelocity.Value, Vector3.up).magnitude;
            Check("native sprint actually speeds up the moving caster", rat.IsSprinting && walk > .2f && run > walk + .1f);

            var facing = body.forward;
            var turningAt = body.position;
            DrillInput.HoldSprint = false;
            DrillInput.ReleaseSprint = true;
            rat.FirstPersonCameraPosition.Rotate(Vector3.up, 75f, Space.World);
            yield return null;
            DrillInput.ReleaseSprint = false;
            yield return Delay(.30f);
            yield return Sample("turn");
            var travel = Vector3.ProjectOnPlane(body.position - turningAt, Vector3.up);
            Check("the caster really changes direction while moving", travel.magnitude > .08f &&
                Vector3.Angle(facing, travel) > 25f && Vector3.Angle(facing, body.forward) > 25f);
            DrillInput.Move = Vector2.zero;
            yield return Delay(.45f);
            yield return Sample("brake");
            var still = body.position;
            yield return Delay(.15f);
            yield return Sample("stop");
            Check("native braking brings the caster to rest", Vector3.Distance(still, body.position) < .015f);
            Snapshot("burst-stop");

            AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            float limit = Time.time + .5f;
            while (body.position.y < still.y + .07f && Time.time < limit)
                yield return null;
            Check("the real rat lifts off the ground", !rat.IsGroundedOrClimbing && body.position.y > still.y + .05f);
            yield return Sample("jump");
            Snapshot("burst-jump");
            yield return Delay(.85f);
            Check("caster and copies land together", rat.IsGroundedOrClimbing &&
                rays.All(t => t && Mathf.Abs(t.position.y - still.y) < .025f));
            yield return Sample("land");

            Room.Select(Room.Current, trick: TrickLesson.Mode);
            PlaceDecoyTrial(rat);
            yield return Delay(.55f);
            Check("retraining clears the moving group's shared meshes", !group && shared.All(m => !m) && rays.All(t => !t));
            rat.TauntServerRpc();
            group = DecoyBurst.View;
            Check("the obstruction trial starts with six fresh branches", group && DecoyBurst.Count == 6);
            if (!group || DecoyBurst.Count != 6)
                yield break;
            rays = Enumerable.Range(0, 6).Select(i => group.transform.Find("RatLab Rat " + i)).ToArray();
            yield return CheckDecoyWall(rat, rays, turns);
            Check("B tracks the five surviving branches", DecoyBurst.View == group && DecoyBurst.Count == 5);
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
            (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint) = sprint;
            Object.Destroy(scratch);
            Object.Destroy(probe.gameObject);
        }
    }

    private static IEnumerator CheckDecoyWall(RatController rat, Transform[] rays, Quaternion[] turns)
    {
        var wall = new GameObject("Practice burst obstruction");
        var prior = DrillInput.Move;
        try
        {
            var born = rays.Select(t => t.position).ToArray();
            var ahead = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
            var direction = turns[0] * ahead;
            wall.transform.SetPositionAndRotation(born[0] + direction * .39f, Quaternion.LookRotation(direction));
            wall.AddComponent<BoxCollider>().size = new Vector3(.10f, .30f, .016f);
            Physics.SyncTransforms();
            DrillInput.Move = Vector2.up;
            float limit = Time.time + .6f;
            while (rays[0] && rays[0].gameObject.activeInHierarchy && Time.time < limit)
                yield return null;
            DrillInput.Move = Vector2.zero;
            Check("one thin wall stops only the first branch",
                (!rays[0] || !rays[0].gameObject.activeInHierarchy) &&
                Enumerable.Range(1, 5).All(i => rays[i] && rays[i].gameObject.activeInHierarchy &&
                    Vector3.Dot(rays[i].position - born[i], turns[i] * ahead) > .05f));
            wall.SetActive(false);
            yield return Delay(.12f);
            Check("a blocked branch stays gone after the wall is removed", !rays[0] &&
                rays.Skip(1).All(t => t && t.gameObject.activeInHierarchy));
        }
        finally
        {
            DrillInput.Move = prior;
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }
    }
}
