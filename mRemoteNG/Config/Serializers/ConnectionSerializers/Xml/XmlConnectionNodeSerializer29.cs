using System;
using System.Runtime.Versioning;
using System.Security;
using System.Xml.Linq;
using mRemoteNG.Connection;
using mRemoteNG.Security;

namespace mRemoteNG.Config.Serializers.ConnectionSerializers.Xml
{
    // ReSharper disable once InconsistentNaming
    [SupportedOSPlatform("windows")]
    public class XmlConnectionNodeSerializer29(ICryptographyProvider cryptographyProvider,
                                         SecureString encryptionKey,
                                         SaveFilter saveFilter)
        : XmlConnectionNodeSerializer28(cryptographyProvider, encryptionKey, saveFilter)
    {
        public override Version Version { get; } = new Version(2, 9);

        protected override void SetElementAttributes(XContainer element, ConnectionInfo connectionInfo)
        {
            base.SetElementAttributes(element, connectionInfo);
            element.Add(new XAttribute("TerminalBackend", connectionInfo.TerminalBackend));
            element.Add(new XAttribute("Color", connectionInfo.Color));
            element.Add(new XAttribute("RedirectWebAuthn", connectionInfo.RedirectWebAuthn.ToString().ToLowerInvariant()));
            element.Add(new XAttribute("NetworkConnectionType", connectionInfo.NetworkConnectionType));
            element.Add(new XAttribute("RDPConnectionTimeout", connectionInfo.RDPConnectionTimeout));
        }

        protected override void SetInheritanceAttributes(XContainer element, IInheritable connectionInfo)
        {
            base.SetInheritanceAttributes(element, connectionInfo);

            if (SaveInheritance && connectionInfo.Inheritance.TerminalBackend)
                element.Add(new XAttribute("InheritTerminalBackend", connectionInfo.Inheritance.TerminalBackend.ToString().ToLowerInvariant()));
            if (SaveInheritance && connectionInfo.Inheritance.Color)
                element.Add(new XAttribute("InheritColor", connectionInfo.Inheritance.Color.ToString().ToLowerInvariant()));
            if (SaveInheritance && connectionInfo.Inheritance.RedirectWebAuthn)
                element.Add(new XAttribute("InheritRedirectWebAuthn", connectionInfo.Inheritance.RedirectWebAuthn.ToString().ToLowerInvariant()));
            if (SaveInheritance && connectionInfo.Inheritance.NetworkConnectionType)
                element.Add(new XAttribute("InheritNetworkConnectionType", connectionInfo.Inheritance.NetworkConnectionType.ToString().ToLowerInvariant()));
            if (SaveInheritance && connectionInfo.Inheritance.RDPConnectionTimeout)
                element.Add(new XAttribute("InheritRDPConnectionTimeout", connectionInfo.Inheritance.RDPConnectionTimeout.ToString().ToLowerInvariant()));
        }
    }
}
