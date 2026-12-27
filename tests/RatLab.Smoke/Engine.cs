// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;

public static class UiProbe
{
    public static string Click, Hud, Notice;
    public static bool Visible;
    public static bool ScoutVision;
    public static bool Gliding;
    public static float Energy, Wait;
    public static double BoostUntil;
    public static int Style, Decoys, Doubles, Intercepts, Moves, Baits, Hunts, Swaps;
    public static Action<int[], int[]> AssignDrill;
    public static Action<ulong, ulong> NotifySwap;
    public static int SwapNotices;
    public static ulong LastActor;
    public static bool AllowSceneEffect;
    public static int Thunder, Projections;
    public static int Denials;
    public static readonly List<string> Notes = new();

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
        public Dictionary<string, object> Items = new();
        public ConfigEntry<T> Bind<T>(string category, string key, T initial, object meta)
        {
            var c = new ConfigEntry<T> { Value = initial };
            Items[key] = c;
            return c;
        }

    }
}
namespace BepInEx
{
    public sealed class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) { } }
    public sealed class BepInDependency : Attribute { public BepInDependency(string id) { } }
    public class BaseUnityPlugin { public Configuration.ConfigFile Config = new(); }
}
namespace UnityEngine.InputSystem
{
    public enum Key { G }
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
    public class Object
    {
        public static implicit operator bool(Object o) => o != null;
    }
    public struct Quaternion { }
    public static class Random
    {
        public static bool PickLast;
        public static int Range(int l, int h) => PickLast && h > l ? h - 1 : l;
    }
    public class Component : Object { public Transform transform = new Transform(); }
    public class MonoBehaviour : Component { }
    public class Transform : Object { public Vector3 position, forward = new Vector3(0, 0, 1), right = new Vector3(1, 0, 0); }
    public class CharacterController : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b = 0, float c = 0) { x = a; y = b; z = c; }
        public static Vector3 operator +(Vector3 l, Vector3 r) => new(l.x + r.x, l.y + r.y, l.z + r.z);
        public static Vector3 operator -(Vector3 l, Vector3 r) => new(l.x - r.x, l.y - r.y, l.z - r.z);
        public float sqrMagnitude => x * x + y * y + z * z;
        public static Vector3 operator *(Vector3 a, float n) => new(a.x * n, a.y * n, a.z * n);
        public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2) + Math.Pow(a.z - b.z, 2));
        public Vector3 normalized => this;
    }
    public static class Mathf
    {
        public static int CeilToInt(float n) => (int)Math.Ceiling(n);
        public static float Max(float a, float b) => Math.Max(a, b);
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
