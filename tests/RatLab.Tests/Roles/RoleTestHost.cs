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
    public readonly record struct Vector3(float x, float y, float z);
}

namespace Unity.Netcode
{
    public sealed class NetworkObject : TestObject
    {
        public ulong NetworkObjectId { get; set; }
    }
}

public sealed partial class RatController
{
    public enum RatState { Normal, Stunned, Dead }
    public Unity.Netcode.NetworkVariable<RatState> RatStateVar { get; } = new();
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
    // 准星查询要用镜头和物理，这里只记下 View 传来的参数。
    internal static class RoleAim
    {
        internal static (float Degrees, float Metres) Asked;
        internal static PlayerController Nearest(PlayerController me, float degrees, float metres, Func<PlayerController, bool> fits)
        {
            Asked = (degrees, metres);
            return fits(me) ? me : null;
        }
    }
}
