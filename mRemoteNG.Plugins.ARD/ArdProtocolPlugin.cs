using System.Runtime.Versioning;
using mRemoteNG.Connection.Protocol;
using mRemoteNG.Connection.Protocol.VNC;
using mRemoteNG.PluginContracts;

namespace mRemoteNG.Plugins.ARD;

[SupportedOSPlatform("windows")]
public sealed class ArdProtocolPlugin : IProtocolProviderPlugin
{
    public string Id => "mRp.ARD";

    public string DisplayName => "Apple Remote Desktop";

    public Version Version => new(1, 0, 0);

    public Version MinimumHostVersion => new(1, 78, 2);

    public ProtocolType SupportedProtocol => ProtocolType.ARD;

    public void Initialize(IPluginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
    }

    public ProtocolBase CreateProtocol()
    {
        return new ProtocolVNC();
    }
}
