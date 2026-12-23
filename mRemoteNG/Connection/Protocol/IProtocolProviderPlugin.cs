using System.Runtime.Versioning;
using mRemoteNG.PluginContracts;

namespace mRemoteNG.Connection.Protocol;

[SupportedOSPlatform("windows")]
public interface IProtocolProviderPlugin : IPlugin
{
    ProtocolType SupportedProtocol { get; }

    ProtocolBase CreateProtocol();
}
