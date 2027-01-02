using System.Runtime.Versioning;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.VNC;

namespace mRemoteNG.Plugins.ARD;

/// <summary>
/// Connects to macOS Screen Sharing. Logs in with the macOS user name and password when a user name is
/// set (RFB security types 36, 33 or 30, whichever the Mac offers first in that order), otherwise with
/// the VNC password.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ProtocolArd : ProtocolVNC
{
    public override bool Initialize()
    {
        if (!base.Initialize()) return false;

        // macOS often sends the whole screen. With 16-bit colors that is less than half the data, which makes
        // the session much more responsive, and the difference is hardly visible.
        if (Control is VncSharpCore.RemoteDesktop vnc)
        {
            vnc.BitsPerPixel = 16;
            vnc.Depth = 16;
        }

        return true;
    }

    protected override string? GetAuthenticationUserName(ConnectionInfo info) =>
        string.IsNullOrEmpty(info.Username) ? null : info.Username;
}
