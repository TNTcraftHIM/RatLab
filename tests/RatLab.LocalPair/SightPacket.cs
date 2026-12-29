using System;
using System.Linq;
using System.Runtime.InteropServices;
using Unity.Netcode;

namespace RatLab;

// Inspect the copied bytes independently of the production deserializer.
internal static class SightPacket
{
    internal const int Bytes = 29;

    internal static bool Layout(Type signal) =>
        Marshal.SizeOf(signal) == 25 && Marshal.OffsetOf(signal, "Chef").ToInt32() == 0 &&
        Marshal.OffsetOf(signal, "Rat").ToInt32() == 8 && Marshal.OffsetOf(signal, "SampledAt").ToInt32() == 16 &&
        Marshal.OffsetOf(signal, "Seen").ToInt32() == 24;

    internal static bool Matches(byte[] data, int p, ulong sender, uint epoch, GameManager game)
    {
        ulong chef = BitConverter.ToUInt64(data, p + 4);
        ulong rat = BitConverter.ToUInt64(data, p + 12);
        double sample = BitConverter.ToDouble(data, p + 20);
        if (epoch == 0 || BitConverter.ToUInt32(data, p) != epoch || chef == rat || data[p + 28] > 1 ||
            !(sample is >= 0 and < double.PositiveInfinity))
            return false;
        var net = game.NetworkManagerReal;
        ulong owner = game.ChefClientIdVar.Value;
        return sender != net.LocalClientId && sender == (net.IsHost ? owner : NetworkManager.ServerClientId) &&
            game.GetControlledPlayerControllerForClient(owner) is ChefController cook && cook && cook.IsSpawned &&
            !cook.IsBotVar.Value && cook.NetworkObjectId == chef && cook.OwnerClientId == owner &&
            game.RatControllers.Any(r => r && r.IsSpawned && r.NetworkObjectId == rat && (net.IsHost || r.IsOwner));
    }
}
