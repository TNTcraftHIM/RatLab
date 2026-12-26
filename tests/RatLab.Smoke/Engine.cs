// Stand-ins for the narrow portion of Unity, BepInEx and Rat Game used by the hooks.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;
using Unity.Netcode;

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
namespace UnityEngine.InputSystem { public enum Key { F6 } }
namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object o) => o != null;
        public static List<CageSpawn> points = new();
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => points.OfType<T>().ToArray();
    }
    public struct Quaternion { }
    public enum FindObjectsSortMode { None }
    public static class Random { public static int Range(int l, int h) => l; }
    public class Component : Object { public Transform transform = new Transform(); }
    public class Transform { public Vector3 position, forward = new Vector3(0, 0, 1), right = new Vector3(1, 0, 0); }
    public class CharacterController : Component { }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float a, float b = 0, float c = 0) { x = a; y = b; z = c; }
        public static Vector3 operator +(Vector3 l, Vector3 r) => new(l.x + r.x, l.y + r.y, l.z + r.z);
        public static Vector3 operator *(Vector3 a, float n) => new(a.x * n, a.y * n, a.z * n);
        public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt(Math.Pow(a.x - b.x, 2) + Math.Pow(a.y - b.y, 2) + Math.Pow(a.z - b.z, 2));
        public Vector3 normalized => this;
    }
    public struct Color { public Color(float a, float b, float c, float d = 1f) { } public static Color white; }
    public static class Screen { public static int width = 1600; }
    public static class Texture2D { public static object whiteTexture = new(); }
    public enum TextAnchor { MiddleLeft }
    public class Font { public static Font CreateDynamicFontFromOSFont(string n, int s) => new(); }
    public class GUIStyle
    {
        public GUIStyle(GUIStyle orig) { }
        public Font font;
        public int fontSize;
        public TextAnchor alignment;
        public bool richText;
    }
    public class GUISkin { public GUIStyle label = new GUIStyle(null); }
    public struct Rect { public Rect(float x, float y, float w, float h) { } }
    public static class GUI
    {
        public static GUISkin skin = new();
        public static bool enabled = true;
        public static Color color, backgroundColor;
        public static List<string> labels = new();
        public static string click, subject;
        public static void DrawTexture(Rect r, object tex) { }
        public static void Box(Rect r, string s) { }
        public static void Label(Rect r, string s, GUIStyle style) { if (!int.TryParse(s, out _)) subject = s; labels.Add(s); }
        public static bool Button(Rect r, string s) { if (!enabled || click != subject + s) return false; click = null; return true; }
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
