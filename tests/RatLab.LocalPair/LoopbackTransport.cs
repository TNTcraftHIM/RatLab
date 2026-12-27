using System;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Networking.Transport;

namespace RatLab.LocalPair;

// Keep both endpoints on loopback even when UnityTransport refreshes its settings.
public sealed class LoopbackTransport : UnityTransport
{
    private const string Loopback = "127.0.0.1";
    private const ushort Port = 27841;

    public static void Attach(NetworkManager manager)
    {
        if (manager.IsListening)
            throw new InvalidOperationException("Attach before NGO starts.");
        var transport = manager.gameObject.AddComponent<LoopbackTransport>();
        manager.NetworkConfig.NetworkTransport = transport;
        transport.SetConnectionData(Loopback, Port, Loopback);
    }

    public override bool StartServer()
    {
        SetConnectionData(Loopback, Port, Loopback);
        return base.StartServer();
    }

    public override bool StartClient()
    {
        SetConnectionData(Loopback, Port, Loopback);
        return base.StartClient();
    }

    protected override NetworkConnection Connect(NetworkEndpoint serverEndpoint)
    {
        if (!serverEndpoint.Equals(NetworkEndpoint.LoopbackIpv4.WithPort(Port)))
            throw new InvalidOperationException("Only the fixed local server is allowed.");
        // Driver.Connect would otherwise auto-bind to AnyIpv4.
        if (m_Driver.Bind(NetworkEndpoint.LoopbackIpv4) != 0)
            throw new InvalidOperationException("Could not bind a loopback-only client.");
        return base.Connect(serverEndpoint);
    }
}
