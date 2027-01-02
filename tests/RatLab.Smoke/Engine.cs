// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;

public sealed class DeathZone : UnityEngine.Component { }
public sealed class TeleportTube : Unity.Netcode.NetworkBehaviour
{
    public static TeleportTube[] InScene = Array.Empty<TeleportTube>();
    public TeleportTube LinkedTeleporter;
    public UnityEngine.Transform StartPoint = new(), EndPoint = new(), TargetTransform = new();
    public UnityEngine.Transform Visuals = new UnityEngine.GameObject().transform;
}

public sealed class SokLoc
{
    public static bool TermExists(string term) => S.Terms.ContainsKey(term);
    public static SokLoc instance = new();
    public string CurrentLanguage { get; set; } = "Chinese (Simplified)";
}

public static class UiProbe
{
    public static readonly List<UnityEngine.Vector3> WarpSmoke = new();
    public static Func<UnityEngine.Vector3, bool> BowlInBounds;
    public static Action ClearBowlStage;
    public static Action<int> NextLayout;
    public static Func<(uint Epoch, bool Roles, ushort Features, int Layout, int Pause, bool Traps)> Opening;
    public static bool? TimingResult;
    public static int TimingCalls;
    public static int PaperSheets;
    public static int BreakInput = -1, BreakDirection = -1, BreakIndex = -1;
    public static Func<RatController, float> CareProgress, CareElapsed;
    public static Func<PlayerController, float> TrapRemaining;
    public static Func<RatController, double> InjuryStart;
    public static Func<RatController, bool> CanTreatSelf, CueDone, UntrapDone, Held, Poisoned;
    public static Func<RatController, float> PoisonLeft;
    public static Func<RatController, bool> ShowPoisonMarker;
    public static int FlourStatus;
    // The smear is a networked vanilla decal. A scenario only says whether the next trap to spring wears one.
    public static bool CoatNextTrap;
    public static Func<Mousetrap, bool> Locked;
    public static Action<ulong, ulong, double, byte, byte> RequestCare;
    public static byte CableOrder;
    public static bool RejectNextCableOrder;
    public static int CableAttempts;
    public static string Click, Hud, Message, Banner;
    public static bool BannerUrgent, BannerWhenFree;
    public static int WildcardWarnings, WildcardRotations, FighterEscapeSeconds;
    public static float ChefStunLeft, ChefNoGrabLeft;
    public static byte[] LocalFrame;
    public static (ulong Caster, ulong Target, byte Card, byte Reveal, double Until, ulong Partner, sbyte ShareDelta)? Tarot;
    public static int TarotShows;
    public static byte BowlAnswer;
    public static byte ChefSlot;
    public static GameMessageElement Toast, PreviousToast;
    public static int ToastCount;
    public static bool Visible, Expanded, LobbyNote;
    public static int LobbyNoteClears, PanelEnds;
    public static int OutlineClears, FieldClears;
    public static Exception HudResetFailure;
    public static IReadOnlyList<string> MapChoices;
    public static bool ScoutVision, StruggleBarVisible, OrdinaryHalf;
    public static int CloakPhase;
    public static ulong CloakActor;
    public static RatController WispRat;
    public static ChefController WispChef;
    public static float WispOpacity = 1f;
    public static float WispMeter = -1f;
    public static int WispResets;
    public static bool Gliding;
    public static bool Following;
    public static float TrailSeconds;
    public static RatController AimedPrint;
    public static bool AnalysisAvailable, AnalysisUsed;
    public static int Analyses;
    public static UnityEngine.GameObject HuntMarker;
    public static readonly List<(ulong Actor, UnityEngine.Vector3 Point, double Until)> HuntMarks = new();
    public static bool KitchenRunning { get => TaskScene.Kitchen.IsOnVar.Value; set => TaskScene.Kitchen.IsOnVar.Value = value; }
    public static bool StorageRunning { get => TaskScene.Storage.IsOnVar.Value; set => TaskScene.Storage.IsOnVar.Value = value; }
    public static int TaskProgress;
    public static float Energy, Wait, MarkX;
    public static double BoostUntil;
    public static int Style, Sequence, Decoys, Doubles, Moves;
    public static int CageNotices, LastCageSite, CageMultiplier;
    public static Func<double, bool> DecoyActive;
    public static UnityEngine.Transform[] DecoyAnchors;
    public static Action<int[], int[]> AssignDrill;
    public static Action<ulong, ulong> NotifySwap;
    public static int SwapNotices;
    public static int ShepherdJumps, BlockedJumps;
    public static ulong LastActor;
    public static int Echoes;
    public static readonly List<(ulong Actor, UnityEngine.Vector3 Point)> TrapMarks = new();
    public static readonly List<(ulong Actor, double Until, float X, float Y, float Z, float Yaw)> MoleMarks = new();
    public static readonly List<(ulong Owner, double Until)> MoleEyes = new();
    public static int SentrySignals;
    public static Func<UnityEngine.Transform> ChefDouble;
    public static Func<UnityEngine.Vector3?> SentryTarget;
    public static Func<ChefController, UnityEngine.Vector3?> NearestReport;
    public static Action<float> Patrol;
    public static ulong EchoActor;
    public static float EchoX;
    public static double EchoUntil;
    public static bool AllowSceneEffect;
    public static Interactable[] Interactables = Array.Empty<Interactable>();
    public static int Thunder, Projections;
    public static int Denials, DuelMisses, MarkHits;
    public static bool SightOn, RingAimed, BigRingAimed;
    public static readonly List<(ulong Actor, double Until, bool Flash)> DuelWarnings = new();
    // What the local role hands to the skill bar, and the sound of a finished cooldown.
    public static (string Status, string Blocked, string Hint, float? Fill) Bar;
    public static int Chimes;
    public static readonly List<(ulong Chef, ulong Rat, double At, bool Seen)> ScoutSight = new();
    public static readonly List<(ulong Actor, double Start, UnityEngine.Vector3 Point)> ExileFailures = new();
    public static readonly List<(ulong Actor, double Start)> ExileReturns = new();
    public static readonly List<(ulong Actor, double Start, UnityEngine.Vector3 Point, float Signal)> ExileRings = new();
    public static Func<RatController, bool> Hunted;
    public static readonly List<(ulong Actor, double Start, UnityEngine.Vector3 Point, float Signal)> GambleRings = new();
    // How many rat rows follow the Mole's own row. Null means the results screen has no Mole table.
    public static int? MoleBoard;
    public static UnityEngine.Transform DuelRoom;
    public sealed class AwayMark
    {
        public bool Chef, Soon;
        public UnityEngine.Vector3 At;
        public float Yaw;
        public string Icon;
        public float? Ring;
    }
    public static readonly List<AwayMark> AwaySigns = new();
    public static bool ExileRoom, ExileGap;
    public static int OrderDirection = -1;
    public static readonly List<string> Notes = new();
    public static readonly List<string> PageRows = new();
    public static readonly HashSet<string> Buttons = new();
    public static readonly Dictionary<string, bool> Toggles = new();
    public static readonly Dictionary<string, int> Steps = new();
    public static readonly Dictionary<string, int> Scales = new();
    // The room board, named by what the player reads: tab titles, list entries and the heading above the details.
    public static readonly List<string> Tabs = new();
    public static readonly HashSet<string> ChangedTabs = new();
    public static readonly List<string> Items = new();
    /// <summary>List entries that carry a mark: Changed, Ok or Alert.</summary>
    public static readonly Dictionary<string, string> Marks = new();
    /// <summary>Rows away from the default they carry, with that default. A switch reads 0 or 1, an unknown default −1.</summary>
    public static readonly Dictionary<string, int> Pins = new();
    /// <summary>The lines on the note of changes.</summary>
    public static readonly List<string> Changes = new();
    /// <summary>Switches drawn faded because the one they depend on is off.</summary>
    public static readonly HashSet<string> Faded = new();
    public static string Tab, Pane, Footer, Status;
    public static bool Listing, StatusAlert, FooterPin;

    public static bool Press(string key)
    {
        if (Click != key)
            return false;
        Click = null;
        return true;
    }
}

namespace BepInEx.Configuration
{
    public class ConfigEntry<T>
    {
        private readonly ConfigFile _file;
        private T _value;
        public T DefaultValue { get; }
        internal ConfigEntry(ConfigFile file, T value, T initial) => (_file, _value, DefaultValue) = (file, value, initial);
        public T Value
        {
            get => _value;
            set
            {
                if (EqualityComparer<T>.Default.Equals(_value, value))
                    return;
                _value = value;
                if (_file.SaveOnConfigSet)
                    _file.Save();
            }
        }
    }
    public class ConfigDescription { public ConfigDescription(string description, object constraint = null) { } }
    public class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) { } }
    public class ConfigFile
    {
        public Dictionary<(string Section, string Key), object> Items = new();
        public Dictionary<(string Section, string Key), object> Saved = new();
        private readonly List<Action> _writes = new();
        public int Count => Items.Count;
        public int Saves { get; private set; }
        // A second reader sees the same saved file without registering keys on the plugin's live settings.
        public ConfigFile ConfigFilePath => this;
        public bool SaveOnConfigSet = true;
        public ConfigFile() { }
        public ConfigFile(ConfigFile source, bool saveOnInit) => Saved = source.Saved;

        // BepInEx 5.4.23.5 ConfigFile.Bind/Save. Only model the final save per new key
        // and changes after binding, not internal initialization events or disk I/O.
        public void Save()
        {
            foreach (var write in _writes)
                write();
            Saves++;
        }

        public ConfigEntry<T> Bind<T>(string category, string key, T initial, object meta)
        {
            var id = (category, key);
            if (Items.TryGetValue(id, out var existing))
                return (ConfigEntry<T>)existing;
            var entry = new ConfigEntry<T>(this, Saved.TryGetValue(id, out var stored) ? (T)stored : initial, initial);
            Items.Add(id, entry);
            _writes.Add(() => Saved[id] = entry.Value);
            if (SaveOnConfigSet)
                Save();
            return entry;
        }
    }
}
namespace BepInEx.Logging
{
    public sealed class ManualLogSource
    {
        public readonly List<object> Entries = new();
        public void LogInfo(object data) => Entries.Add(data);
    }
}
namespace BepInEx
{
    public sealed class BepInDependency : Attribute
    {
        public string DependencyGUID { get; }
        public Version MinimumVersion { get; }
        public BepInDependency(string id) : this(id, "0.0") { }
        public BepInDependency(string id, string version)
        {
            DependencyGUID = id;
            MinimumVersion = new Version(version);
        }
    }
    public class BaseUnityPlugin : UnityEngine.TestObject
    {
        public Configuration.ConfigFile Config = new();
        public Logging.ManualLogSource Logger { get; } = new();
        public PluginInfo Info { get; set; }
    }
}
namespace UnityEngine.InputSystem
{
    public enum Key { G, F8 }
    public sealed class InputAction
    {
        public bool Held;
        public bool IsPressed() => Held;
    }

    public sealed class PlayerInput : Component
    {
        public readonly Dictionary<string, InputAction> actions = new() { ["Taunt"] = new(), ["Jump"] = new(), ["Interact_Use"] = new(), ["Interact_Use_2"] = new() };
    }
}
namespace UnityEngine.UI
{
    public static class Graphic { public static object defaultGraphicMaterial = new(); }
}
namespace UnityEngine
{
    public enum FindObjectsSortMode { None }
    public enum FindObjectsInactive { Exclude, Include }
    public class Texture : Object { }
    public struct Rect { }
    public class Object
    {
        private static int _nextId;
        private readonly int _id = ++_nextId;
        public int GetInstanceID() => _id;
        public static void Destroy(Object target, float delay = 0)
        {
            if (target is GameObject obj && UiProbe.DuelRoom == obj.transform)
                UiProbe.DuelRoom = null;
        }
        // Leaving a scene destroys its objects while static fields may still hold them.
        public bool Unloaded;
        public static implicit operator bool(Object o) => o is { Unloaded: false };
        public static T FindAnyObjectByType<T>() where T : Object =>
            typeof(T) == typeof(Pentagram) ? TaskScene.Ritual as T :
            typeof(T) == typeof(TrapRatInteractable) ? GameManager.instance.RatCage as T : TaskScene.Safe as T;
        public static T FindAnyObjectByType<T>(FindObjectsInactive inactive) where T : Object =>
            inactive == FindObjectsInactive.Include ? AudioProbe.Bell as T : null;
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode) =>
            typeof(T) == typeof(GunInteractable) ? GunInteractable.InScene as T[] :
            typeof(T) == typeof(TrashSpawnArea) ? TaskScene.TrashAreas as T[] :
            typeof(T) == typeof(TeleportTube) ? TeleportTube.InScene as T[] :
            typeof(T) == typeof(Interactable) ? UiProbe.Interactables as T[] :
            typeof(T) == typeof(CageSpawn) ? CageSpawn.Spots as T[] : TaskScene.Find<T>();
        public static T[] FindObjectsByType<T>(FindObjectsInactive inactive, FindObjectsSortMode mode) =>
            FindObjectsByType<T>(mode);
        public static GameMessageElement Instantiate(GameMessageElement prefab, Transform parent, bool worldPositionStays)
        {
            UiProbe.ToastCount++;
            UiProbe.PreviousToast = UiProbe.Toast;
            return UiProbe.Toast = new GameMessageElement();
        }
        public static Unity.Netcode.NetworkObject Instantiate(Unity.Netcode.NetworkObject prefab)
        {
            if (prefab != PrefabManager.instance.RatObject)
                throw new NotSupportedException("Only the native rat prefab is available here.");
            return new RatController(0) { IsSpawned = false }.NetworkObject;
        }
        public static GameObject Instantiate(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            if (prefab && prefab.GetComponent<Cloggable>() != null)
            {
                var paper = TaskScene.PaperPrefab();
                paper.transform.SetPositionAndRotation(position, rotation);
                return paper;
            }
            if (!prefab || prefab != PrefabManager.instance.SmokeEatParticlesPrefab)
                throw new NotSupportedException("Expected the native smoke particle prefab.");
            var smoke = new GameObject();
            smoke.transform.SetPositionAndRotation(position, rotation);
            UiProbe.WarpSmoke.Add(smoke.transform.position);
            return smoke;
        }
        public static BulletInteractable Instantiate(BulletInteractable prefab, Vector3 position, Quaternion rotation)
        {
            var bullet = new BulletInteractable { IsSpawned = false };
            bullet.transform.SetPositionAndRotation(position, rotation);
            return bullet;
        }
    }
    // Unity applies Euler rotations in Z, X, Y order. Reports omit roll, replicated eyes may include it.
    public struct Quaternion
    {
        public static Quaternion identity => default;
        public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);
        public static Quaternion LookRotation(Vector3 forward, Vector3 up)
        {
            if (forward.y != 0 || up != Vector3.up)
                throw new NotSupportedException("The decoy fixture uses a level floor and upright bodies.");
            return Euler(0, (float)(Math.Atan2(forward.x, forward.z) * 180 / Math.PI), 0);
        }
        private double _pitch, _yaw, _roll;
        private bool _inverse;

        public static Quaternion Euler(float pitch, float yaw, float roll)
        {
            return new Quaternion { _pitch = pitch * Math.PI / 180, _yaw = yaw * Math.PI / 180, _roll = roll * Math.PI / 180 };
        }

        public static float Angle(Quaternion a, Quaternion b)
        {
            if (a._inverse || b._inverse || a._pitch != 0 || b._pitch != 0 || a._yaw != 0 || b._yaw != 0)
                throw new NotSupportedException("The room door fixture only measures rotations about the local Z axis.");
            return (float)Math.Abs(Math.IEEERemainder((a._roll - b._roll) * 180 / Math.PI, 360));
        }

        public static Quaternion RotateTowards(Quaternion from, Quaternion to, float degrees)
        {
            if (from._inverse || to._inverse || from._pitch != 0 || to._pitch != 0 || from._roll != 0 || to._roll != 0 || degrees < 0)
                throw new NotSupportedException("The patrol fixture only turns upright bodies on a flat floor.");
            float delta = (float)Math.IEEERemainder((to._yaw - from._yaw) * 180 / Math.PI, 360);
            from._yaw += Mathf.Clamp(delta, -degrees, degrees) * Math.PI / 180;
            return from;
        }

        public static Quaternion Inverse(Quaternion q)
        {
            q._inverse = !q._inverse;
            return q;
        }

        public static bool operator ==(Quaternion l, Quaternion r) =>
            (l._pitch, l._yaw, l._roll, l._inverse) == (r._pitch, r._yaw, r._roll, r._inverse);
        public static bool operator !=(Quaternion l, Quaternion r) => !(l == r);
        public override bool Equals(object other) => other is Quaternion q && this == q;
        public override int GetHashCode() => (_pitch, _yaw, _roll, _inverse).GetHashCode();

        // 只有滑翔侧倾用到，等于先绕自己的视线转再套原来的朝向。
        public static Quaternion operator *(Quaternion q, Quaternion local)
        {
            if (q._inverse || local._inverse || local._pitch != 0 || local._yaw != 0)
                throw new NotSupportedException("Only a roll around the view axis can be composed.");
            q._roll += local._roll;
            return q;
        }

        public static Vector3 operator *(Quaternion q, Vector3 v)
        {
            static Vector3 Pitch(Vector3 p, double a) => new(p.x,
                (float)(p.y * Math.Cos(a) - p.z * Math.Sin(a)), (float)(p.z * Math.Cos(a) + p.y * Math.Sin(a)));
            static Vector3 Yaw(Vector3 p, double a) => new((float)(p.x * Math.Cos(a) + p.z * Math.Sin(a)),
                p.y, (float)(p.z * Math.Cos(a) - p.x * Math.Sin(a)));
            static Vector3 Roll(Vector3 p, double a) => new((float)(p.x * Math.Cos(a) - p.y * Math.Sin(a)),
                (float)(p.y * Math.Cos(a) + p.x * Math.Sin(a)), p.z);
            return q._inverse ? Roll(Pitch(Yaw(v, -q._yaw), -q._pitch), -q._roll)
                : Yaw(Pitch(Roll(v, q._roll), q._pitch), q._yaw);
        }
    }
    public static class Random
    {
        public static bool PickLast;
        public static Func<int, int, int?> Pick;
        public static int Range(int l, int h) => Pick?.Invoke(l, h) ?? (PickLast && h > l ? h - 1 : l);
    }
    public class Component : Object
    {
        public Transform transform = new();
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled;
        public virtual T GetComponentInParent<T>() where T : class => this as T;
    }
    public class MonoBehaviour : Component { }
    public class Rigidbody : Component
    {
        public Vector3 position, linearVelocity, angularVelocity;
        public Quaternion rotation;
        public bool isKinematic;
    }
    public class Camera : Component
    {
        public float nearClipPlane = .01f, farClipPlane = 100, fieldOfView = 75, aspect = 16f / 9;
        public int cullingMask = -1;
        public Ray ViewportPointToRay(Vector3 point)
        {
            if (point.x != .5f || point.y != .5f)
                throw new ArgumentOutOfRangeException(nameof(point), "Only the crosshair is modeled.");
            return new Ray { origin = transform.position + transform.forward * nearClipPlane, direction = transform.forward };
        }
    }
    public struct Ray { public Vector3 origin, direction; }
    public class Transform : Object
    {
        public GameObject gameObject;
        public Vector3 up => rotation * Vector3.up;
        public Vector3 lossyScale => localScale;
        public void SetParent(Transform owner, bool worldPositionStays) => parent = owner;
        public Transform parent;
        public string name = string.Empty;
        public Vector3 position, localPosition, eulerAngles, localScale = Vector3.one, forward = new(0, 0, 1), right = new(1);
        public Vector3 TransformVector(Vector3 vector) => vector;
        public Quaternion rotation, localRotation;
        public void SetPositionAndRotation(Vector3 point, Quaternion facing)
        {
            position = point;
            rotation = facing;
            forward = facing * Vector3.forward;
        }
        public Unity.Netcode.Components.NetworkTransform Sync;
        public bool TryGetComponent<T>(out T component) where T : class
        {
            component = Sync as T;
            return component != null;
        }
    }
    public struct Bounds
    {
        public Vector3 center, extents;
        public Bounds(Vector3 center, Vector3 size) { this.center = center; extents = size * .5f; }
        public void Encapsulate(Bounds other)
        {
            var lo = new Vector3(Math.Min(min.x, other.min.x), Math.Min(min.y, other.min.y), Math.Min(min.z, other.min.z));
            var hi = new Vector3(Math.Max(max.x, other.max.x), Math.Max(max.y, other.max.y), Math.Max(max.z, other.max.z));
            this = new Bounds((lo + hi) * .5f, hi - lo);
        }
        public Vector3 size => extents * 2;
        public Vector3 min => center - extents;
        public Vector3 max => center + extents;
        public Vector3 ClosestPoint(Vector3 point) => new(Mathf.Clamp(point.x, min.x, max.x),
            Mathf.Clamp(point.y, min.y, max.y), Mathf.Clamp(point.z, min.z, max.z));
    }
    [Flags]
    public enum CollisionFlags { None = 0, Sides = 1, Above = 2, Below = 4 }
    public class CharacterController : Component
    {
        public float minMoveDistance = .001f;
        public float skinWidth;
        // The rat's scaled world capsule is twice its local radius and starts above the floor.
        public float radius = .05f;
        public Vector3 WorldExtents = new(.1f, .12f, .1f);
        public Bounds bounds => new()
        {
            center = transform.position + Vector3.up * WorldExtents.y,
            extents = WorldExtents
        };
        public bool SimulateMovement, Ceiling;
        public Vector3 AppliedStep, velocity;
        public CollisionFlags Contact;
        public CollisionFlags collisionFlags => Contact;
        public bool isGrounded = true;
        public CollisionFlags Move(Vector3 displacement)
        {
            if ((Contact & CollisionFlags.Sides) != 0)
                displacement.x = displacement.z = 0;
            if ((Contact & CollisionFlags.Below) != 0 && displacement.y < 0)
                displacement.y = 0;
            AppliedStep = displacement;
            velocity = displacement * (1 / Time.fixedDeltaTime);
            if (SimulateMovement && !(Ceiling && displacement.y > 0))
                transform.position += displacement;
            return Contact;
        }
    }
    public class GameObject : Object
    {
        public GameObject(string name = "") => transform = new Transform { gameObject = this, name = name };
        public Transform transform;
        public void SetActive(bool active) => activeSelf = activeInHierarchy = active;
        public static GameObject Find(string name) => TaskScene.Props.TryGetValue(name, out var found) ? found : null;
        public readonly List<Component> Parts = new();
        public T GetComponent<T>() where T : class => Parts.Find(part => part && part is T) as T;
        public bool TryGetComponent<T>(out T component) where T : class
        {
            component = typeof(T) == typeof(Unity.Netcode.NetworkObject)
                ? GetComponent<PickUpInteractable>()?.NetworkObject as T : GetComponent<T>();
            return component != null;
        }
        public T AddComponent<T>() where T : new()
        {
            var part = new T();
            if (part is Component component)
            {
                component.transform = transform;
                if (component is Collider collider)
                    collider.gameObject = this;
                Parts.Add(component);
            }
            return part;
        }
        public bool activeSelf = true;
        public bool activeInHierarchy = true;
        public int layer;
    }
    public struct Color32 { public Color32(byte r, byte g, byte b, byte a) { } }
    public struct Color { public float r, g, b, a; }
    public class Material : Object { public Color color { get; set; } }
    public class Light : Component { public float intensity; }
    public class LineRenderer : Component
    {
        public object sharedMaterial;
        public Color32 startColor, endColor;
        public float startWidth, endWidth;
        private Vector3[] _points = Array.Empty<Vector3>();
        public int positionCount { get => _points.Length; set => Array.Resize(ref _points, value); }
        public int Writes { get; private set; }
        public Vector3 GetPosition(int index) => _points[index];
        public void SetPosition(int index, Vector3 point)
        {
            _points[index] = point;
            Writes++;
        }
    }
    public class Collider : Component
    {
        public Component Parent;
        public GameObject gameObject = new();
        public Bounds bounds;
        public bool isTrigger;
        public string Tag;
        public Object attachedRigidbody;
        // The independent GunRange fixture represents each hitbox by a sphere.
        public Vector3 ClosestPoint(Vector3 point)
        {
            var delta = point - bounds.center;
            float radius = bounds.extents.x;
            return delta.sqrMagnitude <= radius * radius ? point : bounds.center + delta.normalized * radius;
        }
        public bool CompareTag(string tag) => tag == Tag;
        public bool TryGetComponent<T>(out T value) where T : class => (value = Parent as T) != null;
        public override T GetComponentInParent<T>() => this as T ?? Parent?.GetComponentInParent<T>();
    }
    public class BoxCollider : Collider
    {
        public Vector3 center, size;
        public Collider[] Contacts = Array.Empty<Collider>();
    }
    public struct RaycastHit
    {
        public Collider collider;
        public Vector3 normal, point;
        public float distance;
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
        public static implicit operator Vector3(Vector2 v) => new(v.x, v.y);
    }
    public struct Vector3
    {
        public static Vector3 one => new(1, 1, 1);
        public static Vector3 zero => default;
        public static Vector3 forward => new(0, 0, 1);
        public static Vector3 back => new(0, 0, -1);
        public static Vector3 up => new(0, 1);
        public static Vector3 down => new(0, -1);
        public static Vector3 ClampMagnitude(Vector3 value, float max) =>
            value.sqrMagnitude > max * max ? value.normalized * max : value;
        public static Vector3 Scale(Vector3 a, Vector3 b) => new(a.x * b.x, a.y * b.y, a.z * b.z);
        public static Vector3 Lerp(Vector3 a, Vector3 b, float t) => a + (b - a) * Mathf.Clamp(t, 0, 1);
        public float x, y, z;
        public Vector3(float a, float b = 0, float c = 0) { x = a; y = b; z = c; }
        public static Vector3 operator +(Vector3 l, Vector3 r) => new(l.x + r.x, l.y + r.y, l.z + r.z);
        public static Vector3 operator -(Vector3 l, Vector3 r) => new(l.x - r.x, l.y - r.y, l.z - r.z);
        public static bool operator ==(Vector3 l, Vector3 r) => (l - r).sqrMagnitude < 1e-10f;
        public static bool operator !=(Vector3 l, Vector3 r) => !(l == r);
        public override bool Equals(object obj) => obj is Vector3 p && x == p.x && y == p.y && z == p.z;
        public override int GetHashCode() => x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator *(Vector3 a, float n) => new(a.x * n, a.y * n, a.z * n);
        public static Vector3 operator /(Vector3 a, float n) => new(a.x / n, a.y / n, a.z / n);
        public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2) + Math.Pow(a.z - b.z, 2));
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float Angle(Vector3 a, Vector3 b)
        {
            float lengths = a.magnitude * b.magnitude;
            return lengths < 1e-15f ? 0 : (float)(Math.Acos(Mathf.Clamp(Dot(a, b) / lengths, -1, 1)) * 180 / Math.PI);
        }
        public static Vector3 Cross(Vector3 a, Vector3 b) => new(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this * (1 / magnitude) : default;
    }
    public struct LayerMask
    {
        public int value;
        public static implicit operator int(LayerMask mask) => mask.value;
        public static int GetMask(params string[] layers) => 1;
        // Distinct fixture layers outside the gun mask. The stock chef ray compares these names.
        public static int NameToLayer(string name) => name switch
        {
            "Default" => 0,
            "Chef" => 9,
            "ChefInvisible" => 10,
            "Item" => 11,
            _ => -1
        };
    }
    public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }
    public static class Physics
    {
        public const int DefaultRaycastLayers = -5, AllLayers = -1;
        // Build 27255890 PhysicsManager. Optional flat surfaces share the downward ray with the floor.
        public const float defaultContactOffset = .01f;
        public static Collider[] Surfaces = Array.Empty<Collider>();
        private static readonly Collider Floor = new();
        public static void SyncTransforms() { }
        public static bool Wall;
        public static Collider[] Path = Array.Empty<Collider>();
        public static Collider[] Pressure = Array.Empty<Collider>();
        public static (Vector3 Center, Vector3 Half, Quaternion Rotation) PressureBox;
        public static Collider[] LandingZones = Array.Empty<Collider>();
        public static Bounds? LandingObstacle;
        public static bool CheckBox(Vector3 point, Vector3 extents, Quaternion rotation, int mask,
            QueryTriggerInteraction triggers) => Wall || Math.Abs(point.x - CameraWallX) <= extents.x;
        public static int OverlapBoxNonAlloc(Vector3 center, Vector3 extents, Collider[] contacts, Quaternion rotation,
            int mask, QueryTriggerInteraction triggers)
        {
            if (triggers == QueryTriggerInteraction.Collide)
            {
                int count = 0;
                foreach (var zone in LandingZones)
                {
                    var delta = zone.bounds.center - center;
                    var reach = zone.bounds.extents + extents;
                    if (Math.Abs(delta.x) <= reach.x && Math.Abs(delta.y) <= reach.y && Math.Abs(delta.z) <= reach.z &&
                        count < contacts.Length)
                        contacts[count++] = zone;
                }
                return count;
            }
            PressureBox = (center, extents, rotation);
            int length = Math.Min(contacts.Length, Pressure.Length);
            Array.Copy(Pressure, contacts, length);
            return length;
        }
        public static float WallDistance = .12f;
        public static Vector3 WallNormal = new(-1);
        public static Vector3 WallOrigin;
        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask,
            QueryTriggerInteraction triggers)
        {
            if (direction == Vector3.down)
            {
                bool landed = UiProbe.AllowSceneEffect && origin.y >= 0 && origin.y <= distance;
                hit = new RaycastHit
                {
                    collider = landed ? Floor : null,
                    normal = Vector3.up,
                    point = new Vector3(origin.x, 0, origin.z),
                    distance = origin.y
                };
                foreach (var surface in Surfaces)
                {
                    if (!surface || !surface.enabled || !surface.gameObject.activeInHierarchy ||
                        (mask & (1 << surface.gameObject.layer)) == 0 || surface.isTrigger && triggers == QueryTriggerInteraction.Ignore)
                        continue;
                    var bounds = surface.bounds;
                    float drop = origin.y - bounds.max.y;
                    if (drop < 0 || drop > distance || hit.collider && drop >= hit.distance ||
                        origin.x < bounds.min.x || origin.x > bounds.max.x || origin.z < bounds.min.z || origin.z > bounds.max.z)
                        continue;
                    hit.collider = surface;
                    hit.distance = drop;
                    hit.point = origin + Vector3.down * drop;
                }
                return hit.collider;
            }
            hit = new RaycastHit { normal = WallNormal, distance = WallDistance };
            if (!Wall || direction.x <= .9f || distance < hit.distance)
                return false;
            WallOrigin = origin;
            return true;
        }
        // An infinite plane perpendicular to +X gives the camera guard a known contact distance.
        public static float CameraWallX = float.PositiveInfinity;
        public static bool Linecast(Vector3 start, Vector3 end, int mask, QueryTriggerInteraction triggers) =>
            Wall || (start.x < CameraWallX) != (end.x < CameraWallX);
        public static Collider FirstHit;
        public static bool Linecast(Vector3 start, Vector3 end, out RaycastHit hit, int mask,
            QueryTriggerInteraction triggers)
        {
            hit = new RaycastHit { collider = FirstHit ?? new Collider() };
            return FirstHit != null || Linecast(start, end, mask, triggers);
        }
        public static bool CheckSphere(Vector3 position, float radius, int mask, QueryTriggerInteraction triggers) =>
            Math.Abs(position.x - CameraWallX) <= radius;
        public static bool SphereCast(Vector3 origin, float radius, Vector3 direction, out RaycastHit hit,
            float distance, int mask, QueryTriggerInteraction triggers)
        {
            hit = default;
            if (direction.x <= 0 || mask == 0)
                return false;
            hit.distance = (CameraWallX - origin.x - radius) / direction.x;
            return hit.distance >= 0 && hit.distance <= distance;
        }
        public static bool CapsuleCast(Vector3 start, Vector3 end, float radius, Vector3 direction,
            float distance, int mask, QueryTriggerInteraction triggers)
        {
            // Sweeping an upright capsule against the same vertical plane has the sphere's contact distance.
            if (start.x != end.x || start.z != end.z || direction.y != 0)
                throw new NotSupportedException("The patrol fixture only sweeps upright capsules horizontally.");
            return Wall || SphereCast(start, radius, direction, out _, distance, mask, triggers);
        }
        public static int SphereCastNonAlloc(Vector3 origin, float radius, Vector3 direction, RaycastHit[] hits,
            float distance, int mask, QueryTriggerInteraction triggers) =>
            GunRange.Objects != null && (mask & GunRange.Layer) != 0 ?
                GunRange.Cast(origin, direction, hits, distance, mask, triggers, radius) :
                RaycastNonAlloc(origin, direction, hits, distance, mask, triggers);
        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] hits, float distance,
            int mask, QueryTriggerInteraction triggers)
        {
            if (GunRange.Objects != null && (mask & GunRange.Layer) != 0)
                return GunRange.Cast(origin, direction, hits, distance, mask, triggers);
            int count = Math.Min(Path.Length, hits.Length);
            for (int i = 0; i < count; i++)
                hits[i] = new RaycastHit { collider = Path[i] };
            if (Wall && count < hits.Length)
                hits[count++] = new RaycastHit { collider = new Collider() };
            return count;
        }
        public static int OverlapCapsuleNonAlloc(Vector3 start, Vector3 end, float radius, Collider[] contacts,
            int mask, QueryTriggerInteraction triggers)
        {
            if (!CheckCapsule(start, end, radius, mask, triggers) || contacts.Length == 0)
                return 0;
            contacts[0] = new Collider();
            return 1;
        }
        public static bool CheckCapsule(Vector3 start, Vector3 end, float radius, int mask, QueryTriggerInteraction triggers)
        {
            if (Wall || LandingObstacle is not Bounds box)
                return Wall;
            // Distance from the fixture's axis-aligned capsule segment to a solid box.
            var segment = end - start;
            float t = segment.sqrMagnitude == 0 ? 0 :
                Mathf.Clamp(Vector3.Dot(box.center - start, segment) / segment.sqrMagnitude, 0, 1);
            var nearest = start + segment * t;
            var point = new Vector3(Mathf.Clamp(nearest.x, box.min.x, box.max.x),
                Mathf.Clamp(nearest.y, box.min.y, box.max.y), Mathf.Clamp(nearest.z, box.min.z, box.max.z));
            return (point - nearest).sqrMagnitude <= radius * radius;
        }
    }
    public static class Mathf
    {
        public const float Deg2Rad = (float)(Math.PI / 180);
        public static float Sqrt(float n) => (float)Math.Sqrt(n);
        public static float Abs(float n) => Math.Abs(n);
        public const float Rad2Deg = (float)(180 / Math.PI);
        public static float Atan2(float y, float x) => (float)Math.Atan2(y, x);
        public static float Tan(float n) => (float)Math.Tan(n);
        public static int CeilToInt(float n) => (int)Math.Ceiling(n);
        public static int RoundToInt(float n) => (int)Math.Round(n);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
        public static float Clamp(float value, float min, float max) => Max(min, Min(max, value));
        public static float Repeat(float t, float length) => Clamp(t - (float)Math.Floor(t / length) * length, 0, length);
    }
}
namespace Unity.Collections
{
    public readonly struct FixedString64Bytes
    {
        private readonly string _value;
        public FixedString64Bytes(string value) => _value = value;
        public static implicit operator FixedString64Bytes(string value) => new(value);
        public int Length => _value?.Length ?? 0;
        public override string ToString() => _value ?? string.Empty;
    }
}
namespace Unity.Netcode.Components
{
    public sealed class NetworkTransform
    {
        private UnityEngine.Vector3 m_TargetRotation;
        public UnityEngine.Vector3 Target { get => m_TargetRotation; set => m_TargetRotation = value; }
        public UnityEngine.Transform Owner;
        public int Teleports;
        public bool IsSpawned = true, Interpolate = true;
        public bool CanCommitToTransform, InLocalSpace, UseQuaternionSynchronization;
        public bool SyncRotAngleX = true, SyncRotAngleY = true, SyncRotAngleZ = true;

        public void Teleport(UnityEngine.Vector3 point, UnityEngine.Quaternion rotation, UnityEngine.Vector3 scale)
        {
            if (Owner)
            {
                Owner.SetPositionAndRotation(point, rotation);
                Teleports++;
                return;
            }
            GameManager.instance.RatCage.transform.position = point;
            UiProbe.Moves++;
        }
    }
}
namespace Unity.Netcode
{
    public readonly struct NetworkBehaviourReference : IEquatable<NetworkBehaviourReference>
    {
        private readonly object _target;
        public NetworkBehaviourReference(object value) => _target = value;
        public static implicit operator NetworkBehaviourReference(NetworkBehaviour value) => new(value);
        public bool Equals(NetworkBehaviourReference other) => _target == other._target;
        public bool TryGet<T>(out T result) where T : class
        {
            result = _target as T;
            return result != null;
        }
    }
}
