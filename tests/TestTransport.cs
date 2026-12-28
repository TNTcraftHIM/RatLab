// In-memory transport fixture shared by the portable tests and the Windows Harmony smoke test.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal static class TestProtocol
{
    public const string Channel = "ratlab.advanced.v15";
}

namespace UnityEngine
{
    public class TestObject
    {
        public static implicit operator bool(TestObject value) => value != null;
    }

    public static class Time
    {
        public static float unscaledTime { get; set; }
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

    public sealed class FastBufferReader
    {
        private readonly BinaryReader _reader;

        public FastBufferReader(byte[] payload)
        {
            // NGO 进入回调时已读取 8 字节频道头，剩余字节数才是载荷长度。
            _reader = new BinaryReader(new MemoryStream(new byte[8].Concat(payload).ToArray()));
            _reader.ReadUInt64();
        }

        public int Position => (int)_reader.BaseStream.Position;
        public int Length => (int)_reader.BaseStream.Length;
        public void ReadByteSafe(out byte value) => value = _reader.ReadByte();
        public void ReadValueSafe(out uint value) => value = _reader.ReadUInt32();
        public void ReadValueSafe(out float value) => value = _reader.ReadSingle();
        public void ReadValueSafe<T>(out T value) where T : unmanaged, INetworkSerializeByMemcpy
        {
            var bytes = _reader.ReadBytes(Marshal.SizeOf<T>());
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
            _writer = new BinaryWriter(_stream);
        }

        public byte[] Data => _stream.ToArray();
        public void WriteByteSafe(byte value) => _writer.Write(value);
        public void WriteValueSafe(in uint value) => _writer.Write(value);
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
        public readonly List<(ulong Id, byte[] Bytes, string Channel)> Sent = new();

        public void RegisterNamedMessageHandler(string channel, Action<ulong, FastBufferReader> callback) =>
            _handlers.Add(channel, callback);

        public void UnregisterNamedMessageHandler(string channel) => _handlers.Remove(channel);
        public void SendNamedMessage(string channel, ulong to, FastBufferWriter packet) => Sent.Add((to, packet.Data, channel));
        public void Inject(ulong from, byte[] bytes, string channel = TestProtocol.Channel)
        {
            if (_handlers.TryGetValue(channel, out var callback))
                callback(from, new FastBufferReader(bytes));
        }
    }

    public sealed class NetworkManager : UnityEngine.TestObject
    {
        public sealed class Clock { public double Time => UnityEngine.Time.time; }
        public Clock ServerTime { get; } = new();
        public const ulong ServerClientId = 0;
        public static NetworkManager Singleton { get; set; }
        public bool IsConnectedClient { get; set; } = true;
        public bool ShutdownInProgress { get; set; }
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
