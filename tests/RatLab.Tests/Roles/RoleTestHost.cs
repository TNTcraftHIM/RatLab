using System;
using System.Collections.Generic;
using UnityEngine;

// 登记和运行职业时用到的游戏与 BepInEx 类型。只有字段，不模拟行为，签名对照真实程序集。
namespace BepInEx
{
    public partial class BaseUnityPlugin
    {
        public PluginInfo Info { get; set; }
        public Configuration.ConfigFile Config { get; } = new();
    }
}

namespace BepInEx.Configuration
{
    public abstract class AcceptableValueBase { }

    public sealed class AcceptableValueRange<T> : AcceptableValueBase
    {
        public T MinValue { get; }
        public T MaxValue { get; }
        public AcceptableValueRange(T min, T max) => (MinValue, MaxValue) = (min, max);
    }

    public sealed class ConfigDescription
    {
        public string Description { get; }
        public AcceptableValueBase AcceptableValues { get; }
        public ConfigDescription(string description, AcceptableValueBase values = null) =>
            (Description, AcceptableValues) = (description, values);
    }

    public sealed class ConfigEntry<T>
    {
        public T Value { get; set; }
        public T DefaultValue { get; internal set; }
        public ConfigDescription Description { get; internal set; }
    }

    public sealed class ConfigFile
    {
        public readonly Dictionary<(string Section, string Key), object> Items = new();
        public int Count => Items.Count;
        public bool SaveOnConfigSet { get; set; } = true;
        public void Save() { }

        // BepInEx 5.4.23.5 同一节同一键第二次绑定时返回原来那一项，类型不同就抛异常。
        public ConfigEntry<T> Bind<T>(string section, string key, T initial, ConfigDescription description)
        {
            if (Items.TryGetValue((section, key), out var existing))
                return (ConfigEntry<T>)existing;
            var entry = new ConfigEntry<T> { Value = initial, DefaultValue = initial, Description = description };
            Items.Add((section, key), entry);
            return entry;
        }
    }
}

namespace UnityEngine
{
    public readonly record struct Vector3(float x, float y, float z)
    {
        public float magnitude => MathF.Sqrt(x * x + y * y + z * z);
        public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
        public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;
        public static float Angle(Vector3 a, Vector3 b) =>
            MathF.Acos(Math.Clamp((a.x * b.x + a.y * b.y + a.z * b.z) / (a.magnitude * b.magnitude), -1, 1)) * 180 / MathF.PI;
    }
    public sealed class Transform : TestObject
    {
        public Vector3 position { get; set; }
        public Vector3 forward { get; set; } = new(0, 0, 1);
    }
    public readonly record struct Bounds(Vector3 center);
    public sealed class CharacterController : TestObject
    {
        public Transform transform { get; } = new();
        public Bounds bounds => new(transform.position);
    }
    public sealed class Camera : TestObject
    {
        public Transform transform { get; } = new();
    }
    public sealed class Collider : TestObject
    {
        public T GetComponentInParent<T>() where T : class => null;
    }
    public struct RaycastHit { public Collider collider { get; set; } }
    public enum QueryTriggerInteraction { Ignore }
    public static class LayerMask { public static int GetMask(params string[] names) => 1; }
}

namespace Unity.Netcode
{
    public sealed class NetworkObject : TestObject
    {
        public ulong NetworkObjectId { get; set; }
        public bool IsSpawned { get; set; } = true;
    }
}

public sealed partial class RatController
{
    public enum RatState { Normal, Stunned, Dead }
    public Unity.Netcode.NetworkVariable<RatState> RatStateVar { get; } = new();
}

public partial class PlayerController
{
    public UnityEngine.CharacterController CharacterController { get; } = new();
    public ulong NetworkObjectId { get; set; }
}

public sealed partial class GameManager
{
    public List<PlayerController> AllPlayerControllers { get; } = new();
}

public sealed class GameCamera : UnityEngine.TestObject
{
    public static GameCamera instance { get; set; }
    public UnityEngine.Camera Cam { get; } = new();
}

public sealed class ChefController : PlayerController
{
    public Unity.Netcode.NetworkVariable<bool> IsBotVar { get; } = new();
}
public sealed class GhostController : PlayerController { }

namespace RatLab.API
{
    // 情形要查物理和原版组件，正式实现在 Round.Roles.cs，由类型检查和游戏内测试负责。
    public static partial class Round
    {
        internal static readonly Dictionary<PlayerController, Situation> Situations = new();
        public static Situation SituationOf(PlayerController player) =>
            player && Situations.TryGetValue(player, out var situation) ? situation : Situation.None;

        internal static readonly List<(PlayerController Player, object Owner)> Occupied = new();
        internal static IDisposable Occupy(PlayerController player, object owner)
        {
            Occupied.Add((player, owner));
            return new Handle(player, owner);
        }

        private sealed class Handle : IDisposable
        {
            private readonly (PlayerController, object) _item;
            internal Handle(PlayerController player, object owner) => _item = (player, owner);
            public void Dispose() => Occupied.Remove(_item);
        }
    }
}

namespace RatLab.Advanced
{
    // 射线要用游戏的物理，这里只由测试说明有没有墙。
    internal static class HitQuery
    {
        internal static bool Wall { get; set; }
        internal static int Cast(Vector3 origin, Vector3 direction, ref RaycastHit[] hits, float distance, int mask,
            QueryTriggerInteraction triggers)
        {
            hits[0].collider = new Collider();
            return Wall ? 1 : 0;
        }
    }
}
