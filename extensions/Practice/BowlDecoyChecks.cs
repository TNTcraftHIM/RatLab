using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static bool BowlCopies(RatEnterable bowl, Transform[] routes)
    {
        var original = bowl.GetComponentsInChildren<MeshRenderer>().Where(m => m.enabled &&
            m.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh).ToArray();
        bool Matches(MeshRenderer source, MeshRenderer copy) => copy.enabled && !copy.forceRenderingOff &&
            copy.gameObject.activeInHierarchy && copy.transform.name == source.transform.name &&
            copy.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh == source.GetComponent<MeshFilter>().sharedMesh &&
            copy.sharedMaterials.SequenceEqual(source.sharedMaterials) &&
            Vector3.Distance(copy.transform.localScale, source.transform.lossyScale) < .001f;
        return original.Length > 0 && routes.All(route =>
        {
            var copies = route.GetComponentsInChildren<MeshRenderer>(true);
            return copies.Length == original.Length && original.Select((m, i) => Matches(m, copies[i])).All(ok => ok) &&
                route.GetComponentsInChildren<Component>(true).All(c => c is Transform or MeshFilter or MeshRenderer);
        });
    }

    private static bool BowlPrompt(RatController rat)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var root = screen.transform.Find("RatLab Skill");
        if (!root)
            return false;
        string binding = InputController.instance.GetActionDisplayString("Taunt");
        string action = NativeHud.Text["action.bowl-decoy"];
        var labels = root.GetComponentsInChildren<TextMeshProUGUI>();
        bool key = screen.InteractElements.Any(row => row && row.isActiveAndEnabled && row.Enable &&
            row.ControlName?.ToLowerInvariant() == "taunt" && row.ControlText.text == binding && row.InteractText.text == action);
        Room.Trace($"Bowl decoy ready binding={binding} action={action} native={key} " +
            $"hint={string.Join(" | ", labels.Select(label => label.text))}");
        return rat.PossibleInteractables.Contains(rat.EnteredObject) && !string.IsNullOrWhiteSpace(binding) &&
            (key || labels.Any(t => HubShows(t, action)) && labels.Any(t => HubShows(t, binding))) &&
            labels.Any(t => HubShows(t, NativeHud.Text.Format("trickster.bowl", Balance.BoostSeconds)));
    }

    private static IEnumerator CheckBowlDecoys(RatController rat, ChefController chef)
    {
        var game = GameManager.instance;
        bool isolated = Room.LegacyChecks && Room.Silent && Isolation.LocalProfile && Room.Ready && Round.Active &&
            game.InTestModeVar.Value && game.CurrentLevel.Id == LevelId.Restaurant && !ReorderLab.Requested;
        Check("bowl decoys use the isolated native restaurant", isolated);
        if (!isolated)
            yield break;
        double Now() => rat.NetworkManager.ServerTime.Time;
        static FieldEffects[] Bowls() => Object.FindObjectsByType<FieldEffects>(FindObjectsSortMode.None)
            .Where(g => g.name == "RatLab Bowl").ToArray();
        static void Picture(string id)
        {
            if (Room.HasArg("-ratlab-preview") && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                Snapshot("bowl-decoy-" + id, width: 1280, height: 720);
        }
        static void Overhead(Vector3 center)
        {
            if (!Room.HasArg("-ratlab-preview") || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                return;
            // 只在这张离屏图上俯看原位的七只碗。保留另一张实际镜头，不能用俯视图替代玩家视野。
            var camera = GameCamera.instance.Cam;
            var saved = new Pose(camera.transform.position, camera.transform.rotation);
            float fov = camera.fieldOfView;
            try
            {
                // 窄视角让 Snapshot 沿用第三人称的画布间距，避免 TMP 材质离镜头太近而显示成色块。
                var offset = new Vector3(0, 2.14f, -.72f);
                camera.transform.SetPositionAndRotation(center + offset, Quaternion.LookRotation(-offset));
                camera.fieldOfView = 60;
                Picture("overhead");
            }
            finally
            {
                camera.transform.SetPositionAndRotation(saved.position, saved.rotation);
                camera.fieldOfView = fov;
            }
        }
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var prior = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Sprint);
            yield return Delay(.6f);
            var stock = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None);
            var turns = Enumerable.Range(1, 6).Select(i => Quaternion.AngleAxis(360f * i / 7, Vector3.up)).ToArray();
            foreach (string trial in new[] { "expiry", "wall", "lift", "retry" })
            {
                Check($"{trial} starts with a free trickster and an empty stage", Exercises.CanCoverTrickster &&
                    !rat.EnteredObject && !chef.IsHoldingItem && !Exercises.PracticeProp && Bowls().Length == 0 &&
                    Jobs.State(rat) is { Job: Job.Trickster, Wait: 0, BoostUntil: 0 });
                Room.Assist(Key.Y);
                yield return Delay(.6f);
                var bowl = rat.EnteredObject;
                var item = Exercises.PracticeProp;
                bool Covered() => bowl && item && item.IsSpawned && item.ItemId == "bowl" && item.GetComponent<RatEnterable>() == bowl &&
                    stock.Contains(bowl) && bowl.EnteredBy == rat && rat.EnteredObject == bowl && !rat.HeldObject && !item.HeldBy &&
                    bowl.OwnerClientId == rat.OwnerClientId && !rat.AllVisuals.gameObject.activeInHierarchy &&
                    !rat.InFirstPerson() && rat.CanControlCharacter() && RatStatus.CanDecoy(rat);
                Check($"{trial} native bowl links both ways and leaves F ready", Covered() && Jobs.State(rat).Wait == 0 &&
                    !Exercises.CanCoverTrickster && bowl.CanBeInteractedBy(rat));
                if (!Covered())
                    yield break;
                Check($"{trial} the active HUD offers a bowl decoy and the original exit", BowlPrompt(rat));
                if (trial == "expiry")
                    Picture("ready");
                var origin = rat.AllVisuals.position;
                float yaw = rat.FirstPersonCameraPosition.eulerAngles.y;
                double before = Now();
                yield return HubKey(Key.F);
                var groups = Bowls();
                var group = groups.Length == 1 ? groups[0] : null;
                var routes = DecoyRoutes(group);
                var state = Jobs.State(rat);
                var cast = group ? (Cast)AccessTools.Field(typeof(FieldEffects), "_cast").GetValue(group) : default;
                bool Active() => routes.All(t => t && t.gameObject.activeInHierarchy);
                Room.Trace($"Bowl decoy {trial} original={bowl.NetworkObjectId} mouse={rat.NetworkObjectId} event={cast.Kind} " +
                    $"actor={cast.Actor} start={cast.Start:F4} now={Now():F4} boost={state.BoostUntil:F4} wait={state.Wait:F4} " +
                    $"yaw={yaw:F2}/{cast.Yaw:F2} groups={groups.Length} routes={routes.Count(t => t)}");
                Check($"{trial} real F starts six visual bowls from one native bowl", Covered() && group && Active() &&
                    cast.Kind == EffectKind.Bowl && cast.Actor == bowl.NetworkObjectId && cast.Start >= before - .01 &&
                    cast.Start <= Now() && Mathf.Abs(Mathf.DeltaAngle(yaw, cast.Yaw)) < 1 &&
                    game.RatControllers.Count == 4 && !group.GetComponentInChildren<Interactable>(true) &&
                    !group.GetComponentInChildren<Collider>(true) && !group.GetComponentInChildren<Unity.Netcode.NetworkObject>(true));
                if (!group || !Active())
                    yield break;
                Check($"{trial} all six copies use only the original meshes and materials", BowlCopies(bowl, routes));
                bool SamePayment() => Jobs.State(rat).BoostUntil == state.BoostUntil &&
                    System.Math.Abs(Now() + Jobs.State(rat).Wait - cast.Start - 30) < .06;
                Check($"{trial} pays one cooldown and starts the original three-second sprint bonus", SamePayment() &&
                    state.Cooldown == 30 && Balance.BoostSeconds == 3 && Balance.DecoySeconds == 3 &&
                    System.Math.Abs(state.BoostUntil - cast.Start - 3) < .05);
                if (trial == "expiry")
                {
                    var heading = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                    // 从真碗自身的盒子量直径，不使用旋转后会随视角变化的世界包围盒。
                    var shape = bowl.GetComponentInChildren<BoxCollider>(true);
                    var dimensions = shape ? Vector3.Scale(shape.size, shape.transform.lossyScale) : Vector3.zero;
                    float diameter = Mathf.Max(Mathf.Abs(dimensions.x), Mathf.Abs(dimensions.y), Mathf.Abs(dimensions.z));
                    float radius = diameter / Mathf.Sin(Mathf.PI / 7);
                    var center = origin - radius * heading;
                    var born = routes.Select(t => t.position).ToArray();
                    Room.Trace($"Bowl decoy diameter={diameter:F4} radius={radius:F4} adjacent={Vector3.Distance(born[0], born[1]):F4}");
                    Check("the seven bowls start two bowl diameters apart at the true bowl height", diameter > .2f &&
                        turns.Select((turn, i) => Vector3.Distance(born[i], center + turn * (radius * heading) + bowl.HoldOffset) < .02f)
                            .All(ok => ok) && routes.Count(t => t.localScale.x < 0) == 3);
                    yield return HubKey(Key.F);
                    Check("repeat F keeps the original group and deadlines", Bowls().SequenceEqual(groups) &&
                        Covered() && Active() && SamePayment());
                    double deadline = cast.Start + 3;
                    yield return Delay(Mathf.Max(.01f, (float)(deadline - Now() - .4)));
                    Check("all six are still present late in the three-second window", Covered() && Active() && Now() < deadline);
                    float timeout = Time.unscaledTime + 1.5f;
                    while (group && Now() < deadline + .4 && Time.unscaledTime < timeout)
                        yield return null;
                    Room.Trace($"Bowl decoy lifetime={Now() - cast.Start:F4} visible={routes.Count(t => t)}");
                    Check("natural expiry removes only the copies and leaves the occupant inside",
                        !group && routes.All(t => !t) && Now() >= deadline - .01 && Now() < deadline + .4 &&
                        Covered() && Jobs.State(rat).BoostUntil <= Now() && Jobs.State(rat).Wait > 0);
                }
                else if (trial == "wall")
                {
                    yield return CheckDecoyWall(rat, routes, turns);
                    Check("the true bowl and five other routes keep moving after one wall hit",
                        group && !routes[0] && routes.Skip(1).All(t => t) && Covered() && SamePayment());
                    yield return HubKey(Key.E);
                    Check("voluntary exit removes every remaining fake before expiry", !rat.EnteredObject && !bowl.EnteredBy &&
                        !item.HeldBy && !group && routes.All(t => !t) && SamePayment() && Now() < state.BoostUntil);
                }
                else if (trial == "lift")
                {
                    Check("the chef can lift the actual occupied bowl", item.CanBeInteractedBy(chef));
                    item.StartInteract(chef);
                    yield return Delay(.25f);
                    Room.Trace($"Bowl decoy lift item={item.NetworkObjectId} held={chef.HeldObject?.NetworkObjectId} " +
                        $"covered={rat.EnteredObject != null} left={routes.Count(t => t)} age={Now() - cast.Start:F3}");
                    Check("lifting the same bowl frees the rat and ends every fake without a new bonus", chef.HeldObject == item &&
                        item.HeldBy == chef && item.OwnerClientId == chef.OwnerClientId && !chef.HeldRat &&
                        !rat.IsHeldByChef && !rat.EnteredObject && !bowl.EnteredBy && rat.AllVisuals.gameObject.activeInHierarchy &&
                        !group && routes.All(t => !t) && SamePayment() && Now() < state.BoostUntil);
                    Picture("lifted");
                }
                else
                {
                    Picture("six");
                    var born = routes.Select(t => t.position).ToArray();
                    var ahead = Quaternion.Euler(0, cast.Yaw, 0) * Vector3.forward;
                    var step = new WaitForFixedUpdate();
                    var start = rat.CharacterController.transform.position;
                    DrillInput.Move = Vector2.up;
                    for (int n = 0; n < 30 && Vector3.Dot(rat.CharacterController.transform.position - start, ahead) < .28f; n++)
                        yield return step;
                    DrillInput.Move = Vector2.zero;
                    yield return Delay(.24f);
                    float travel = Vector3.Dot(rat.AllVisuals.position - origin, ahead);
                    Room.Trace($"Bowl decoy spread travel={travel:F3} survivors={routes.Count(t => t)} age={Now() - cast.Start:F3}");
                    Check("all six matching bowls spread with the real bowl before retry", Covered() && Active() &&
                        travel > .25f && Now() < state.BoostUntil && turns.Select((turn, i) =>
                            Vector3.Distance(routes[i].position - born[i], turn * (ahead * travel)) < .025f).All(ok => ok));
                    if (group && Active())
                    {
                        Picture("moving");
                        Overhead(group.transform.position);
                    }
                }
                Room.Retry();
                yield return Delay(.5f);
                Check($"{trial} retry releases the loan, every copy and all holder links", !group && routes.All(t => !t) &&
                    !Exercises.PracticeProp && item && item.IsSpawned && !item.HeldBy && !bowl.EnteredBy && !rat.EnteredObject &&
                    !chef.IsHoldingItem && rat.InFirstPerson() && Jobs.State(rat) is { Wait: 0, BoostUntil: 0 });
                if (_failed != 0)
                    yield break;
            }
            // 仍走相同的 F，不进碗时应恢复原版六鼠。
            yield return HubKey(Key.F);
            var normal = Object.FindObjectsByType<FieldEffects>(FindObjectsSortMode.None).SingleOrDefault(g => g.name == "RatLab Rat");
            Check("uncovered F still produces the ordinary six rats", !rat.EnteredObject && rat.InFirstPerson() &&
                Bowls().Length == 0 && normal && DecoyRoutes(normal).All(t => t));
        }
        finally
        {
            DrillInput.Move = prior;
            Room.Select(Course.Sprint);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
        }
    }
}
