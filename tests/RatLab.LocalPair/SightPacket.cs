using System.Linq;
using Unity.Netcode;

namespace RatLab;

// Inspect the copied fields independently of the production receive code.
internal static class SightPacket
{
    internal static bool Matches(Packet packet, ulong sender, uint epoch, GameManager game)
    {
        if (!packet.Valid || epoch == 0 || packet.Epoch != epoch)
            return false;
        ulong chef = packet.Get<ulong>("Chef");
        ulong rat = packet.Get<ulong>("Rat");
        if (chef == rat || packet.Get<byte>("Seen") > 1 || !(packet.Get<double>("SampledAt") is >= 0 and < double.PositiveInfinity))
            return false;
        var net = game.NetworkManagerReal;
        ulong owner = game.ChefClientIdVar.Value;
        return sender != net.LocalClientId && sender == (net.IsHost ? owner : NetworkManager.ServerClientId) &&
            game.GetControlledPlayerControllerForClient(owner) is ChefController cook && cook && cook.IsSpawned &&
            !cook.IsBotVar.Value && cook.NetworkObjectId == chef && cook.OwnerClientId == owner &&
            game.RatControllers.Any(r => r && r.IsSpawned && r.NetworkObjectId == rat && (net.IsHost || r.IsOwner));
    }
}
