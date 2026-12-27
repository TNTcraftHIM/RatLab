using System;
using Unity.Netcode;

namespace RatLab.Practice;

// NGO handles the host in-process. There is no socket, peer, relay or external room.
public sealed class LocalOnly : NetworkTransport
{
    public override ulong ServerClientId => 0;
    public override bool StartServer() => true;
    public override bool StartClient() => false;
    public override void Initialize(NetworkManager networkManager = null) { }
    public override void Send(ulong id, ArraySegment<byte> payload, NetworkDelivery delivery) { }
    public override void DisconnectRemoteClient(ulong id) { }
    public override void DisconnectLocalClient() { }
    public override ulong GetCurrentRtt(ulong id) => 0;
    public override void Shutdown() { }
    public override NetworkEvent PollEvent(out ulong id, out ArraySegment<byte> data, out float time)
    {
        id = 0;
        time = 0;
        data = default;
        return NetworkEvent.Nothing;
    }
}
