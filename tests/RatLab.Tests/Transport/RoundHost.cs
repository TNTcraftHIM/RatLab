using System;
using Unity.Netcode;
using UnityEngine;

// Exercise Round and PluginPatches without a Unity player.
namespace BepInEx
{
    public partial class BaseUnityPlugin : TestObject { }
}

namespace HarmonyLib
{
    public sealed class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type type, string method) { }
    }
    public sealed class HarmonyPrefix : Attribute { }
    public sealed class HarmonyPostfix : Attribute { }
    public sealed class Harmony
    {
        private readonly string _id;
        internal static readonly System.Collections.Generic.HashSet<string> Installed = new();
        internal static Exception Failure;
        public Harmony(string id) => _id = id;
        public void PatchAll(System.Reflection.Assembly assembly)
        {
            Installed.Add(_id);
            if (Failure != null)
                throw Failure;
        }
        public void UnpatchSelf() => UnpatchID(_id);
        public static void UnpatchID(string id) => Installed.Remove(id);
    }
}

namespace RatLab.API
{
    internal static class Panel { public const string Id = "ratlab.api", Version = BuildInfo.Version; }
    internal static class Capture { public static void Reset() { } }
}

namespace Unity.Netcode
{
    public sealed class NetworkVariable<T> : TestVar<T> { }
}

public partial class PlayerController : TestObject
{
    public ulong OwnerClientId { get; set; }
    public NetworkManager NetworkManager => NetworkManager.Singleton;
    public bool IsSpawned { get; set; } = true;
}
public sealed partial class RatController : PlayerController
{
    public void TauntClientRpc() { }
    public bool IsStunnedOrDead() => false;
    public float TimeSinceTaunt => 0;
}

public sealed partial class GameManager
{
    public PlayerController ControlledPlayer { get; set; }
    public PlayerController GetControlledPlayerControllerForClient(ulong id) =>
        ControlledPlayer?.OwnerClientId == id ? ControlledPlayer : null;
}
