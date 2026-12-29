using Unity.Netcode;

namespace RatLab.Advanced;

internal partial struct Frame : INetworkSerializeByMemcpy { }
internal partial struct Cast : INetworkSerializeByMemcpy { }
internal partial struct MoleView : INetworkSerializeByMemcpy { }
internal partial struct DuelRequest : INetworkSerializeByMemcpy { }
internal partial struct ExileReport : INetworkSerializeByMemcpy { }
