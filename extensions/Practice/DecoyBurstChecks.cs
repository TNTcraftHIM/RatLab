using System.Collections;
using System.Linq;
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
            var start = rat.CharacterController.transform.position;
            var heading = rat.FirstPersonCameraPosition.eulerAngles.y;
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
                group.GetComponentsInChildren<Animator>(true).All(a => !a.fireEvents));
            if (rays.Any(t => !t))
                yield break;
            var directions = Enumerable.Range(0, 6).Select(i =>
                Quaternion.Euler(0, heading + 30 + 60 * i, 0) * Vector3.forward).ToArray();
            var born = rays.Select(t => Flat(t.position - start)).ToArray();
            Check("all initial directions and distances match the caster's horizontal aim",
                Enumerable.Range(0, 6).All(i => (born[i] - directions[i] * .32f).magnitude < .012f));
            var mesh = rays[0].GetComponentsInChildren<MeshFilter>().FirstOrDefault(m => m.name == "rat");
            Check("one running body mesh is shared by all six decoys", mesh && mesh.sharedMesh &&
                rays.All(t => t.GetComponentsInChildren<MeshFilter>().Any(m => m.sharedMesh == mesh.sharedMesh)));
            if (!mesh || !mesh.sharedMesh)
                yield break;
            var body = mesh.sharedMesh;
            var vertices = body.vertices;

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
            var after = body ? body.vertices : System.Array.Empty<Vector3>();
            Check("the stationary caster's copies run and animate independently", moving.Length > 0 &&
                Flat(rat.CharacterController.transform.position - start).magnitude < .06f &&
                moving.All(i => Vector3.Dot(rays[i].position - start, directions[i]) > .36f &&
                    Vector3.Angle(Flat(rays[i].forward), directions[i]) < 4 && rays[i].up.y > .7f) &&
                vertices.Length == after.Length && vertices.Where((point, i) => (after[i] - point).sqrMagnitude > .0000001f).Any());
            Room.Trace($"Burst moving={moving.Length} remaining={DecoyBurst.Left:F3} " +
                $"radius={string.Join(",", moving.Select(i => Flat(rays[i].position - start).magnitude.ToString("F3")))}");
            if (moving.Length == 6)
            {
                // 只挡第一条路线。剩余分身应继续前进，不重建整组或重置计时。
                var wall = new GameObject("Practice burst obstruction");
                try
                {
                    var point = rays[0].position + directions[0] * .16f;
                    wall.transform.SetPositionAndRotation(point, Quaternion.LookRotation(directions[0]));
                    wall.AddComponent<BoxCollider>().size = new Vector3(.10f, .30f, .016f);
                    Physics.SyncTransforms();
                    var previous = rays.Select(t => t.position).ToArray();
                    var step = new WaitForFixedUpdate();
                    for (int i = 0; i < 20 && DecoyBurst.Count == 6; i++)
                        yield return step;
                    Check("one thin wall stops only the first branch", DecoyBurst.View == group &&
                        DecoyBurst.Count == 5 && (!rays[0] || !rays[0].gameObject.activeInHierarchy) &&
                        moving.Skip(1).All(i => rays[i] && rays[i].gameObject.activeInHierarchy &&
                            Vector3.Dot(rays[i].position - previous[i], directions[i]) > .01f));
                }
                finally
                {
                    wall.SetActive(false);
                    Object.Destroy(wall);
                    Physics.SyncTransforms();
                }
            }

            Room.Select(Room.Current, trick: TrickLesson.Mode);
            yield return Delay(.5f);
            Check("retry releases every old branch and keeps practice B", !group && !body && rays.All(t => !t) &&
                !DecoyBurst.Active && TrickLesson.Mode == TrickMode.DecoyBurst && rat.IsControlled &&
                OriginalTrickView(rat));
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
}
