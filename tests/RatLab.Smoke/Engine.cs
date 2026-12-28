// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;

public sealed class SokLoc
{
    public static SokLoc instance = new();
    public string CurrentLanguage { get; set; } = "Chinese (Simplified)";
}

public static class UiProbe
{
    public static string Click, Hud, Message;
    public static byte[] LocalFrame;
    public static GameMessageElement Toast;
    public static bool Visible, Expanded, LobbyNote;
    public static int LobbyNoteClears, PanelEnds;
    public static bool ScoutVision;
    public static int CloakPhase;
    public static ulong CloakActor;
    public static bool Gliding;
    public static bool KitchenRunning, StorageRunning;
    public static int Ovens;
    public static float Energy, Wait, MarkX;
    public static double BoostUntil;
    public static int Style, Sequence, Decoys, Doubles, Moves;
    public static int CageNotices, LastCageSite;
    public static Func<ulong, double, bool> Hidden;
    public static Func<float, float, float, (float X, float Z, float Yaw)> Reflect;
    public static Action<int[], int[]> AssignDrill;
    public static Action<ulong, ulong> NotifySwap;
    public static int SwapNotices;
    public static ulong LastActor;
    public static int Echoes;
    public static ulong EchoActor;
    public static float EchoX;
    public static double EchoUntil;
    public static bool AllowSceneEffect;
    public static Interactable[] Interactables = Array.Empty<Interactable>();
    public static int Thunder, Projections;
    public static int Denials;
    public static readonly List<string> Notes = new();
    public static readonly Dictionary<string, bool> Toggles = new();
    public static readonly Dictionary<string, int> Steps = new();
    public static readonly Dictionary<string, int> Scales = new();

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
    public class ConfigEntry<T> { public T Value; }
    public class ConfigDescription { public ConfigDescription(string description, object constraint) { } }
    public class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) { } }
    public class ConfigFile
    {
        public Dictionary<(string Section, string Key), object> Items = new();
        public ConfigEntry<T> Bind<T>(string category, string key, T initial, object meta)
        {
            var c = new ConfigEntry<T> { Value = initial };
            Items.Add((category, key), c);
            return c;
        }

    }
}
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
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
    public class BaseUnityPlugin { public Configuration.ConfigFile Config = new(); }
}
namespace UnityEngine.InputSystem
{
    public enum Key { G, F8 }
    public sealed class InputAction
    {
        public bool Held;
        public bool IsPressed() => Held;
    }

    public sealed class PlayerInput
    {
        public readonly Dictionary<string, InputAction> actions = new() { ["Jump"] = new() };
    }
}
namespace UnityEngine
{
    public enum FindObjectsSortMode { None }
    public class Object
    {
        public static implicit operator bool(Object o) => o != null;
        public static T FindAnyObjectByType<T>() where T : Object => AudioProbe.Bell as T;
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode) =>
            typeof(T) == typeof(Interactable) ? UiProbe.Interactables as T[] : CageSpawn.Spots as T[];
        public static GameMessageElement Instantiate(GameMessageElement prefab, Transform parent, bool worldPositionStays) =>
            UiProbe.Toast = new GameMessageElement();
    }
    // Unity applies Euler rotations in Z, X, Y order. Reports omit roll, replicated eyes may include it.
    public struct Quaternion
    {
        private double _pitch, _yaw, _roll;
        private bool _inverse;

        public static Quaternion Euler(float pitch, float yaw, float roll)
        {
            return new Quaternion { _pitch = pitch * Math.PI / 180, _yaw = yaw * Math.PI / 180, _roll = roll * Math.PI / 180 };
        }

        public static Quaternion Inverse(Quaternion q)
        {
            q._inverse = !q._inverse;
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
        public static int Range(int l, int h) => PickLast && h > l ? h - 1 : l;
    }
    public class Component : Object { public Transform transform = new Transform(); }
    public class MonoBehaviour : Component { }
    public class Camera : Component
    {
        public float nearClipPlane = .01f, farClipPlane = 100, fieldOfView = 75, aspect = 16f / 9;
        public int cullingMask = -1;
    }
    public class Transform : Object
    {
        public Vector3 position, localPosition, eulerAngles, localScale, forward = new(0, 0, 1), right = new(1);
        public Vector3 TransformVector(Vector3 vector) => vector;
        public Quaternion rotation;
        public Unity.Netcode.Components.NetworkTransform Sync;
        public bool TryGetComponent<T>(out T component) where T : class
        {
            component = Sync as T;
            return component != null;
        }
    }
    public struct Bounds { public Vector3 center, extents; }
    public class CharacterController : Component
    {
        // The rat's scaled world capsule is twice its local radius and starts above the floor.
        public float radius = .05f;
        public Bounds bounds => new()
        {
            center = transform.position + new Vector3(0, .12f),
            extents = new Vector3(.1f, .12f, .1f)
        };
        public bool SimulateMovement, Ceiling;
        public Vector3 AppliedStep;
        public void Move(Vector3 displacement)
        {
            AppliedStep = displacement;
            if (SimulateMovement && !(Ceiling && displacement.y > 0))
                transform.position += displacement;
        }
    }
    public class Collider : Component
    {
        public Component Parent;
        public T GetComponentInParent<T>() where T : class => Parent as T;
    }
    public struct RaycastHit
    {
        public Collider collider;
        public Vector3 normal;
        public float distance;
    }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero => default;
    }
    public struct Vector3
    {
        public static Vector3 zero => default;
        public static Vector3 ClampMagnitude(Vector3 value, float max) =>
            value.sqrMagnitude > max * max ? value.normalized * max : value;
        public static Vector3 Scale(Vector3 a, Vector3 b) => new(a.x * b.x, a.y * b.y, a.z * b.z);
        public float x, y, z;
        public Vector3(float a, float b = 0, float c = 0) { x = a; y = b; z = c; }
        public static Vector3 operator +(Vector3 l, Vector3 r) => new(l.x + r.x, l.y + r.y, l.z + r.z);
        public static Vector3 operator -(Vector3 l, Vector3 r) => new(l.x - r.x, l.y - r.y, l.z - r.z);
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator *(Vector3 a, float n) => new(a.x * n, a.y * n, a.z * n);
        public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2) + Math.Pow(a.z - b.z, 2));
        public static float Dot(Vector3 a, Vector3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public float magnitude => (float)Math.Sqrt(sqrMagnitude);
        public Vector3 normalized => magnitude > 0 ? this * (1 / magnitude) : default;
    }
    public static class LayerMask
    {
        public static int GetMask(params string[] layers) => 1;
    }
    public enum QueryTriggerInteraction { Ignore }
    public static class Physics
    {
        public static bool Wall;
        public static Collider[] Path = Array.Empty<Collider>();
        public static float WallDistance = .12f;
        public static Vector3 WallNormal = new(-1);
        public static Vector3 WallOrigin;
        public static bool Raycast(Vector3 origin, Vector3 direction, out RaycastHit hit, float distance, int mask,
            QueryTriggerInteraction triggers)
        {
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
        public static int RaycastNonAlloc(Vector3 origin, Vector3 direction, RaycastHit[] hits, float distance,
            int mask, QueryTriggerInteraction triggers)
        {
            int count = Math.Min(Path.Length, hits.Length);
            for (int i = 0; i < count; i++)
                hits[i] = new RaycastHit { collider = Path[i] };
            if (Wall && count < hits.Length)
                hits[count++] = new RaycastHit { collider = new Collider() };
            return count;
        }
        public static bool CheckCapsule(Vector3 start, Vector3 end, float radius, int mask, QueryTriggerInteraction triggers) => Wall;
    }
    public static class Mathf
    {
        public const float Deg2Rad = (float)(Math.PI / 180);
        public static float Sqrt(float n) => (float)Math.Sqrt(n);
        public static float Tan(float n) => (float)Math.Tan(n);
        public static int CeilToInt(float n) => (int)Math.Ceiling(n);
        public static float Max(float a, float b) => Math.Max(a, b);
        public static float Min(float a, float b) => Math.Min(a, b);
    }
}
namespace Unity.Collections
{
    public readonly struct FixedString64Bytes
    {
        private readonly string _value;
        public FixedString64Bytes(string value) => _value = value;
        public override string ToString() => _value;
    }
}
namespace Unity.Netcode.Components
{
    public sealed class NetworkTransform
    {
        private UnityEngine.Vector3 m_TargetRotation;
        public UnityEngine.Vector3 Target { get => m_TargetRotation; set => m_TargetRotation = value; }
        public bool IsSpawned = true, Interpolate = true;
        public bool CanCommitToTransform, InLocalSpace, UseQuaternionSynchronization;
        public bool SyncRotAngleX = true, SyncRotAngleY = true, SyncRotAngleZ = true;

        public void Teleport(UnityEngine.Vector3 point, UnityEngine.Quaternion rotation, UnityEngine.Vector3 scale)
        {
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
        public bool Equals(NetworkBehaviourReference other) => _target == other._target;
        public bool TryGet<T>(out T result) where T : class
        {
            result = _target as T;
            return result != null;
        }
    }
}
