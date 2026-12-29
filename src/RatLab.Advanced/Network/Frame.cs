using Unity.Netcode;

namespace RatLab.Advanced;

internal partial struct Frame : INetworkSerializeByMemcpy { }
internal partial struct Cast : INetworkSerializeByMemcpy { }
internal partial struct MoleView : INetworkSerializeByMemcpy { }
