using mRemoteNG.Resources.Language;
using mRemoteNG.Tools;

namespace mRemoteNG.Connection.Protocol.RDP
{
    /// <summary>
    /// Indicates the speed of the connection between the
    /// client and remote machine.
    /// </summary>
    public enum RdpNetworkConnectionType
    {
        /// <summary>
        /// Modem (56 Kbps)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkModem))]
        Modem = 1,

        /// <summary>
        /// Low-speed broadband (256 Kbps to 2 Mbps)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkBroadbandLow))]
        BroadbandLow = 2,

        /// <summary>
        /// Satellite (2 Mbps to 16 Mbps, with high latency)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkSatellite))]
        Satellite = 3,

        /// <summary>
        /// High-speed broadband (2 Mbps to 10 Mbps)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkBroadbandHigh))]
        BroadbandHigh = 4,

        /// <summary>
        /// Wide area network (WAN) (10 Mbps or higher, with high latency)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkWan))]
        Wan = 5,

        /// <summary>
        /// Local area network (LAN) (10 Mbps or higher)
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkLan))]
        Lan = 6,

        /// <summary>
        /// Automatically detect the connection type. The server then picks
        /// the visual experience itself and ignores the client's performance
        /// options such as wallpaper, color depth and font smoothing.
        /// </summary>
        [LocalizedAttributes.LocalizedDescription(nameof(Language.RdpNetworkAutoDetect))]
        AutoDetect = 7
    }
}
