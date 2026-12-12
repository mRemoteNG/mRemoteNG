using System.Globalization;
using System.Linq;
using System.Threading;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Connection;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Connection.Protocol.Terminal;
using mRemoteNG.Container;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.ConnectionSerializers.Xml;

/// <summary>
/// The app saves with <see cref="XmlConnectionSerializerFactory"/> and loads with
/// <see cref="XmlConnectionsDeserializer"/>. These must agree on the file format version,
/// or a saved connections file can no longer be opened.
/// </summary>
public class XmlConnectionsRoundTripTests
{
    private ConnectionTreeModel _model;
    private RootNodeInfo _root;
    private ConnectionInfo _connection;

    [SetUp]
    public void Setup()
    {
        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        var folder = new ContainerInfo { Name = "folder", Color = "Blue", RedirectWebAuthn = true };
        _connection = new ConnectionInfo
        {
            Name = "con1",
            Hostname = "server01",
            Username = "user1",
            TerminalBackend = TerminalBackend.WindowsTerminal,
            Color = "Red",
            RedirectWebAuthn = true
        };
        var inheritingConnection = new ConnectionInfo { Name = "con2", Inheritance = { Color = true, RedirectWebAuthn = true } };
        _root.AddChild(folder);
        folder.AddChild(_connection);
        folder.AddChild(inheritingConnection);
        _model.AddRootNode(_root);
    }

    private string SaveLikeTheApp()
    {
        var serializer = new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), _model);
        return serializer.Serialize(_root);
    }

    [Test]
    public void SavedFileVersionIsSupportedByTheLoader()
    {
        var xml = SecureXmlHelper.LoadXmlFromString(SaveLikeTheApp());
        double savedVersion = double.Parse(xml.DocumentElement.GetAttribute("ConfVersion"), CultureInfo.InvariantCulture);

        Assert.That(savedVersion, Is.LessThanOrEqualTo(XmlConnectionsDeserializer.MaxSupportedConfVersion));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedFileCanBeLoadedBack()
    {
        string savedXml = SaveLikeTheApp();

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(savedXml);

        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        Assert.That(loadedConnection.Hostname, Is.EqualTo("server01"));
        Assert.That(loadedConnection.Username, Is.EqualTo("user1"));
        Assert.That(loadedConnection.TerminalBackend, Is.EqualTo(TerminalBackend.WindowsTerminal));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedColorAndColorInheritanceAreLoadedBack()
    {
        string savedXml = SaveLikeTheApp();

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(savedXml);

        ConnectionInfo loadedFolder = loaded.GetRecursiveChildList().Single(c => c.Name == "folder");
        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        ConnectionInfo loadedInheriting = loaded.GetRecursiveChildList().Single(c => c.Name == "con2");
        Assert.That(loadedFolder.Color, Is.EqualTo("Blue"));
        Assert.That(loadedConnection.Color, Is.EqualTo("Red"));
        Assert.That(loadedInheriting.Inheritance.Color, Is.True);
        Assert.That(loadedInheriting.Color, Is.EqualTo("Blue"));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedRedirectWebAuthnAndItsInheritanceAreLoadedBack()
    {
        string savedXml = SaveLikeTheApp();

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(savedXml);

        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        ConnectionInfo loadedInheriting = loaded.GetRecursiveChildList().Single(c => c.Name == "con2");
        Assert.That(loadedConnection.RedirectWebAuthn, Is.True);
        Assert.That(loadedConnection.Inheritance.RedirectWebAuthn, Is.False);
        Assert.That(loadedInheriting.Inheritance.RedirectWebAuthn, Is.True);
        Assert.That(loadedInheriting.RedirectWebAuthn, Is.True, "inherited from the folder");
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void FileWithoutRedirectWebAuthnAttributesLoadsWithItDisabled()
    {
        // A 2.9 file written before the attribute existed has neither attribute.
        var xml = SecureXmlHelper.LoadXmlFromString(SaveLikeTheApp());
        foreach (System.Xml.XmlElement node in xml.SelectNodes("//Node"))
        {
            node.RemoveAttribute("RedirectWebAuthn");
            node.RemoveAttribute("InheritRedirectWebAuthn");
        }

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(xml.OuterXml);

        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        ConnectionInfo loadedInheriting = loaded.GetRecursiveChildList().Single(c => c.Name == "con2");
        Assert.That(loadedConnection.RedirectWebAuthn, Is.False);
        Assert.That(loadedInheriting.RedirectWebAuthn, Is.False);
        Assert.That(loadedInheriting.Inheritance.RedirectWebAuthn, Is.False);
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedNetworkConnectionTypeAndItsInheritanceAreLoadedBack()
    {
        ConnectionInfo folder = _model.GetRecursiveChildList().Single(c => c.Name == "folder");
        ConnectionInfo inheriting = _model.GetRecursiveChildList().Single(c => c.Name == "con2");
        folder.NetworkConnectionType = RdpNetworkConnectionType.Lan;
        _connection.NetworkConnectionType = RdpNetworkConnectionType.AutoDetect;
        inheriting.Inheritance.NetworkConnectionType = true;

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(SaveLikeTheApp());

        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        ConnectionInfo loadedInheriting = loaded.GetRecursiveChildList().Single(c => c.Name == "con2");
        Assert.That(loadedConnection.NetworkConnectionType, Is.EqualTo(RdpNetworkConnectionType.AutoDetect));
        Assert.That(loadedInheriting.Inheritance.NetworkConnectionType, Is.True);
        Assert.That(loadedInheriting.NetworkConnectionType, Is.EqualTo(RdpNetworkConnectionType.Lan), "inherited from the folder");
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void FileWithoutNetworkConnectionTypeLoadsAsModem()
    {
        // Files saved before the option existed always connected with the Modem type
        _connection.NetworkConnectionType = RdpNetworkConnectionType.AutoDetect;
        var xml = SecureXmlHelper.LoadXmlFromString(SaveLikeTheApp());
        foreach (System.Xml.XmlElement node in xml.SelectNodes("//Node"))
        {
            node.RemoveAttribute("NetworkConnectionType");
            node.RemoveAttribute("InheritNetworkConnectionType");
        }

        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        ConnectionTreeModel loaded = deserializer.Deserialize(xml.OuterXml);

        ConnectionInfo loadedConnection = loaded.GetRecursiveChildList().Single(c => c.Name == "con1");
        Assert.That(loadedConnection.NetworkConnectionType, Is.EqualTo(RdpNetworkConnectionType.Modem));
        Assert.That(loadedConnection.Inheritance.NetworkConnectionType, Is.False);
    }
}
