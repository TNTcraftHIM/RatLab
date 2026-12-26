// 仅供测试使用。链接真实 Session.cs，用最小适配器替代游戏、Steam 和 NGO。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace RatLab.Advanced
{
    internal static class Plugin
    {
        public static bool Requested { get; set; }
    }

    internal static class LocalView
    {
        public static readonly List<Frame> Received = new();
        public static void Receive(Frame state) => Received.Add(state);
    }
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
        public static string Data { get; set; }
        public static bool Writable { get; set; } = true;
        public void DeleteData(string key) => Data = null;
        public string GetData(string key) => Data;

        public bool SetData(string key, string value)
        {
            if (Writable)
                Data = value;
            return Writable;
        }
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
        public void ReadValueSafe<T>(out T value) where T : unmanaged, INetworkSerializeByMemcpy =>
            value = MemoryMarshal.Read<T>(_reader.ReadBytes(Unsafe.SizeOf<T>()));
    }

    public sealed class FastBufferWriter : IDisposable
    {
        private readonly MemoryStream _stream;
        private readonly BinaryWriter _writer;
        public static int GetWriteSize<T>() where T : unmanaged => Unsafe.SizeOf<T>();

        public FastBufferWriter(int size, Unity.Collections.Allocator allocator)
        {
            _stream = new MemoryStream(new byte[size]);
            _writer = new BinaryWriter(_stream);
        }

        public byte[] Data => _stream.ToArray();
        public void WriteByteSafe(byte value) => _writer.Write(value);
        public void WriteValueSafe(in uint value) => _writer.Write(value);
        public void WriteValueSafe<T>(in T value) where T : unmanaged, INetworkSerializeByMemcpy
        {
            byte[] data = new byte[Unsafe.SizeOf<T>()];
            MemoryMarshal.Write(data, in value);
            _writer.Write(data);
        }

        public void Dispose() => _writer.Dispose();
    }

    public sealed class CustomMessagingManager
    {
        public Action<ulong, FastBufferReader> Handler { get; private set; }
        public readonly List<(ulong Id, byte[] Bytes)> Sent = new();

        public void RegisterNamedMessageHandler(string channel, Action<ulong, FastBufferReader> callback)
        {
            if (Handler != null || channel != "ratlab.advanced.v1")
                throw new InvalidOperationException(channel);
            Handler = callback;
        }

        public void UnregisterNamedMessageHandler(string channel) => Handler = null;
        public void SendNamedMessage(string channel, ulong to, FastBufferWriter packet) => Sent.Add((to, packet.Data));
        public void Inject(ulong from, byte[] bytes) => Handler(from, new FastBufferReader(bytes));
    }

    public sealed class NetworkManager : UnityEngine.TestObject
    {
        public const ulong ServerClientId = 0;
        public static NetworkManager Singleton { get; set; }
        public bool IsConnectedClient { get; set; } = true;
        public bool ShutdownInProgress { get; set; }
        public bool IsHost { get; set; }
        public ulong LocalClientId { get; set; }
        public CustomMessagingManager CustomMessagingManager { get; } = new();
        public Dictionary<ulong, object> ConnectedClients { get; } = new() { [0] = new(), [7] = new() };
        public IReadOnlyList<ulong> ConnectedClientsIds => ConnectedClients.Keys.ToArray();
        public event Action<ulong> OnClientDisconnectCallback;
        public void Disconnect(ulong id)
        {
            ConnectedClients.Remove(id);
            OnClientDisconnectCallback?.Invoke(id);
        }
    }
}

public class TestVar<T> { public T Value { get; set; } }
public enum GameState { InLobby, InitializingGame, InGame }
public enum GameMode { Versus, Coop }
public sealed class GameManager : UnityEngine.TestObject
{
    public static GameManager instance { get; set; }
    public TestVar<GameState> CurrentGameState { get; } = new();
    public TestVar<GameMode> GameModeVar { get; } = new();
    public TestVar<bool> InTestModeVar { get; } = new();
}

public sealed class SteamNetworkManager
{
    public static SteamNetworkManager instance { get; set; }
    public Steamworks.Data.Lobby? CurrentLobby { get; set; }
}
