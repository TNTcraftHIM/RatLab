// In-memory transport fixture shared by the portable tests and the Windows Harmony smoke test.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

public static class TestProtocol
{
    public const string Channel = "ratlab.advanced." + RatLab.BuildInfo.Version;
    public const string PreviousChannel = "ratlab.advanced.v53";
    public const string Lobby = "ratlab.lobby.4";
}

namespace BepInEx
{
    public sealed class BepInPlugin : Attribute
    {
        public string GUID { get; }
        public Version Version { get; }
        public BepInPlugin(string guid, string name, string version)
        {
            GUID = guid;
            // BepInEx leaves the version unset when its metadata cannot be parsed.
            System.Version.TryParse(version, out var parsed);
            Version = parsed;
        }
    }

    public sealed class PluginInfo
    {
        public BepInPlugin Metadata { get; set; }
        public UnityEngine.TestObject Instance { get; set; }
    }
}

namespace BepInEx.Bootstrap
{
    public static class Chainloader
    {
        public static Dictionary<string, PluginInfo> PluginInfos { get; } = new();
    }
}

namespace UnityEngine
{
    public class TestObject
    {
        public bool enabled = true;
        public bool isActiveAndEnabled => enabled;
        public static implicit operator bool(TestObject value) => value != null;
    }

    public static class Time
    {
        public static float unscaledTime { get; set; }
        public static double unscaledTimeAsDouble => unscaledTime;
        public static bool inFixedTimeStep { get; set; }
        public static float time { get => unscaledTime; set => unscaledTime = value; }
        public static float deltaTime = 0.1f;
        public const float fixedDeltaTime = 0.02f;
        public static int frameCount;
    }
}

namespace Unity.Collections
{
    public enum Allocator { Temp }
}

namespace Steamworks.Data
{
    public struct Lobby
    {
        public static int SeatLimit = 10;
        public int MemberCount => 5;
        public int MaxMembers { get => SeatLimit; set => SeatLimit = value; }
    }
}

namespace Unity.Netcode
{
    public interface INetworkSerializeByMemcpy { }
    public enum NetworkDelivery { ReliableSequenced = 3, ReliableFragmentedSequenced = 4 }

    public sealed partial class FastBufferReader : IDisposable
    {
        private readonly BinaryReader _reader;

        public FastBufferReader(byte[] payload)
        {
            // NGO 进入回调时已读取 8 字节频道头，剩余字节数才是载荷长度。
            _reader = new BinaryReader(new MemoryStream(new byte[8].Concat(payload).ToArray()));
            _reader.ReadUInt64();
        }

        public FastBufferReader(byte[] buffer, Unity.Collections.Allocator allocator) =>
            _reader = new BinaryReader(new MemoryStream(buffer.ToArray()));

        public void Dispose() { }
        public int Position => (int)_reader.BaseStream.Position;
        public int Length => (int)_reader.BaseStream.Length;
        public void ReadByteSafe(out byte value) => value = _reader.ReadByte();
        public void ReadBytesSafe(ref byte[] value, int size, int offset = 0)
        {
            if (_reader.Read(value, offset, size) != size)
                throw new EndOfStreamException();
        }
        public void ReadValueSafe(out uint value) => value = _reader.ReadUInt32();
        public void ReadValueSafe(out int value) => value = _reader.ReadInt32();
        public void ReadValueSafe(out ulong value) => value = _reader.ReadUInt64();
        public void ReadValueSafe(out float value) => value = _reader.ReadSingle();
        public void ReadValueSafe<T>(out T value) where T : unmanaged, INetworkSerializeByMemcpy
        {
            var bytes = _reader.ReadBytes(Marshal.SizeOf<T>());
            if (bytes.Length != Marshal.SizeOf<T>())
                throw new EndOfStreamException();
            var buffer = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try
            { value = Marshal.PtrToStructure<T>(buffer.AddrOfPinnedObject()); }
            finally { buffer.Free(); }
        }
    }

    public sealed class FastBufferWriter : IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly BinaryWriter _writer;
        public static int GetWriteSize<T>() where T : unmanaged => Marshal.SizeOf<T>();

        public FastBufferWriter(int size, Unity.Collections.Allocator allocator)
        {
            _stream = new MemoryStream(new byte[size]);
            _stream.SetLength(0);
            _writer = new BinaryWriter(_stream);
        }

        public byte[] Data => _stream.ToArray();
        public void WriteByteSafe(byte value) => _writer.Write(value);
        public void WriteBytesSafe(byte[] value, int size = -1, int offset = 0) =>
            _writer.Write(value, offset, size < 0 ? value.Length - offset : size);
        public void WriteValueSafe(in uint value) => _writer.Write(value);
        public void WriteValueSafe(in int value) => _writer.Write(value);
        public void WriteValueSafe(in ulong value) => _writer.Write(value);
        public void WriteValueSafe(in float value) => _writer.Write(value);
        public void WriteValueSafe<T>(in T value) where T : unmanaged, INetworkSerializeByMemcpy
        {
            byte[] data = new byte[Marshal.SizeOf<T>()];
            var buffer = GCHandle.Alloc(data, GCHandleType.Pinned);
            try
            { Marshal.StructureToPtr(value, buffer.AddrOfPinnedObject(), false); }
            finally { buffer.Free(); }
            _writer.Write(data);
        }

        public void Dispose() => _writer.Dispose();
    }

    public sealed class CustomMessagingManager
    {
        private readonly Dictionary<string, Action<ulong, FastBufferReader>> _handlers = new();
        public Action<ulong, FastBufferReader> Handler =>
            _handlers.TryGetValue(TestProtocol.Channel, out var callback) ? callback : null;
        public bool Registered(string channel) => _handlers.ContainsKey(channel);
        public readonly List<(ulong Id, byte[] Bytes, string Channel, NetworkDelivery Delivery)> Sent = new();

        public void RegisterNamedMessageHandler(string channel, Action<ulong, FastBufferReader> callback) =>
            _handlers.Add(channel, callback);

        public void UnregisterNamedMessageHandler(string channel) => _handlers.Remove(channel);
        public void SendNamedMessage(string channel, ulong to, FastBufferWriter packet,
            NetworkDelivery networkDelivery = NetworkDelivery.ReliableSequenced) =>
            Sent.Add((to, packet.Data, channel, networkDelivery));
        public Action<ulong, byte[], string> Injecting;
        public void Inject(ulong from, byte[] bytes, string channel = TestProtocol.Channel)
        {
            Injecting?.Invoke(from, bytes, channel);
            if (_handlers.TryGetValue(channel, out var callback))
                callback(from, new FastBufferReader(bytes));
        }
    }

    public sealed class NetworkConnectionManager
    {
        private readonly NetworkManager NetworkManager;
        public NetworkConnectionManager(NetworkManager network) => NetworkManager = network;

        // NGO writes the approval into LocalClient before deciding whether to add the remote connection.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public void HandleConnectionApproval(ulong ownerClientId, NetworkManager.ConnectionApprovalResponse response)
        {
            NetworkManager.IsApproved = response.Approved;
            if (response.Approved && !NetworkManager.ConnectedClients.ContainsKey(ownerClientId))
                NetworkManager.ConnectedClients.Add(ownerClientId, new object());
        }
    }

    public sealed partial class NetworkManager : UnityEngine.TestObject
    {
        public sealed class ConnectionApprovalResponse
        {
            public bool Approved;
            public string Reason;
        }
        public bool IsApproved { get; internal set; }
        public string DisconnectReason { get; set; }

        public sealed class Clock
        {
            public double Offset { get; set; }
            public double Time => UnityEngine.Time.time + Offset;
        }
        public Clock ServerTime { get; } = new();
        public const ulong ServerClientId = 0;
        public static NetworkManager Singleton { get; set; }
        public bool IsConnectedClient { get; set; } = true;
        public bool ShutdownInProgress { get; set; }
        public bool IsListening => IsConnectedClient && !ShutdownInProgress;
        public bool IsHost { get; set; }
        public ulong LocalClientId { get; set; }
        public CustomMessagingManager CustomMessagingManager { get; set; } = new();
        public Dictionary<ulong, object> ConnectedClients { get; } = new();
        public IReadOnlyList<ulong> ConnectedClientsIds => ConnectedClients.Keys.ToArray();
        public event Action<ulong> OnClientDisconnectCallback;
        public int DisconnectSubscribers => OnClientDisconnectCallback?.GetInvocationList().Length ?? 0;
        public event Action<bool> OnServerStopped;
        public void StopServer()
        {
            bool wasHost = IsHost;
            IsHost = false;
            OnServerStopped?.Invoke(wasHost);
        }

        public void Disconnect(ulong id)
        {
            ConnectedClients.Remove(id);
            if (id == LocalClientId || id == ServerClientId)
                IsConnectedClient = false;
            OnClientDisconnectCallback?.Invoke(id);
        }
    }
}
