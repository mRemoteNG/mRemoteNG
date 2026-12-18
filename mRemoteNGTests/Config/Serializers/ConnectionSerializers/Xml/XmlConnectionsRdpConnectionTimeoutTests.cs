using System.Linq;
using System.Threading;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Security;
using mRemoteNG.Security.SymmetricEncryption;
using mRemoteNG.Tree;
using mRemoteNG.Tree.Root;
using NUnit.Framework;

namespace mRemoteNGTests.Config.Serializers.ConnectionSerializers.Xml;

public class XmlConnectionsRdpConnectionTimeoutTests
{
    private ConnectionTreeModel _model;
    private RootNodeInfo _root;

    [SetUp]
    public void Setup()
    {
        _model = new ConnectionTreeModel();
        _root = new RootNodeInfo(RootNodeType.Connection);
        ContainerInfo folder = new() { Name = "folder", RDPConnectionTimeout = 120 };
        ConnectionInfo own = new() { Name = "own", RDPConnectionTimeout = 60 };
        ConnectionInfo inheriting = new() { Name = "inheriting", Inheritance = { RDPConnectionTimeout = true } };
        ConnectionInfo plain = new() { Name = "plain" };
        _root.AddChild(folder);
        folder.AddChild(own);
        folder.AddChild(inheriting);
        folder.AddChild(plain);
        _model.AddRootNode(_root);
    }

    private string SaveLikeTheApp()
    {
        var serializer = new XmlConnectionSerializerFactory().Build(new AeadCryptographyProvider(), _model);
        return serializer.Serialize(_root);
    }

    private ConnectionTreeModel Load(string xml)
    {
        var deserializer = new XmlConnectionsDeserializer(() => _root.PasswordString.ConvertToSecureString());
        return deserializer.Deserialize(xml);
    }

    private static ConnectionInfo Find(ConnectionTreeModel model, string name) =>
        model.GetRecursiveChildList().Single(c => c.Name == name);

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedTimeoutsAreLoadedBack()
    {
        ConnectionTreeModel loaded = Load(SaveLikeTheApp());

        Assert.That(Find(loaded, "folder").RDPConnectionTimeout, Is.EqualTo(120));
        Assert.That(Find(loaded, "own").RDPConnectionTimeout, Is.EqualTo(60));
        Assert.That(Find(loaded, "plain").RDPConnectionTimeout, Is.EqualTo(0));
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void SavedInheritanceIsLoadedBack()
    {
        ConnectionTreeModel loaded = Load(SaveLikeTheApp());

        ConnectionInfo inheriting = Find(loaded, "inheriting");
        Assert.That(inheriting.Inheritance.RDPConnectionTimeout, Is.True);
        Assert.That(inheriting.RDPConnectionTimeout, Is.EqualTo(120), "inherited from the folder");
        Assert.That(Find(loaded, "own").Inheritance.RDPConnectionTimeout, Is.False);
    }

    [Test]
    [Apartment(ApartmentState.STA)]
    public void FileWrittenBeforeTheTimeoutExistedLoadsWithTheGlobalTimeout()
    {
        // A 2.9 file written before the attribute existed has neither attribute.
        var xml = SecureXmlHelper.LoadXmlFromString(SaveLikeTheApp());
        foreach (System.Xml.XmlElement node in xml.SelectNodes("//Node"))
        {
            node.RemoveAttribute("RDPConnectionTimeout");
            node.RemoveAttribute("InheritRDPConnectionTimeout");
        }

        ConnectionTreeModel loaded = Load(xml.OuterXml);

        Assert.That(Find(loaded, "own").RDPConnectionTimeout, Is.Zero);
        Assert.That(Find(loaded, "inheriting").RDPConnectionTimeout, Is.Zero);
        Assert.That(Find(loaded, "inheriting").Inheritance.RDPConnectionTimeout, Is.False);
    }

    [Test]
    public void TimeoutIsOnlyWrittenAsAnAttributeTheSchemaKnows()
    {
        var xml = SecureXmlHelper.LoadXmlFromString(SaveLikeTheApp());

        System.Xml.XmlElement own = (System.Xml.XmlElement)xml.SelectSingleNode("//Node[@Name='own']");

        Assert.That(own.GetAttribute("RDPConnectionTimeout"), Is.EqualTo("60"));
        Assert.That(own.HasAttribute("InheritRDPConnectionTimeout"), Is.False, "written only when inheriting");
    }
}