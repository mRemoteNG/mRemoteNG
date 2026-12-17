using System;
using System.Linq;
using System.Windows.Forms;
using mRemoteNG.Connection.Protocol.RDP;
using mRemoteNG.Tools;
using NUnit.Framework;

namespace mRemoteNGTests.Tools
{
    [TestFixture]
    public class RdpMcpServerTests
    {
        private static IntPtr CurrentLayout => InputLanguage.CurrentInputLanguage.Handle;

        [Test]
        public void Shortcut_PressesInOrder_ReleasesInReverse()
        {
            // ctrl, alt, end(extended): down in order, up in reverse.
            var keys = RdpMcpServer.ParseShortcuts("ctrl+alt+end", CurrentLayout);
            Assert.That(keys, Is.EqualTo(new[]
            {
                new RdpLogOffKeys.Key(0x1D, false), new RdpLogOffKeys.Key(0x38, false), new RdpLogOffKeys.Key(0x14F, false),
                new RdpLogOffKeys.Key(0x14F, true), new RdpLogOffKeys.Key(0x38, true), new RdpLogOffKeys.Key(0x1D, true),
            }));
        }

        [Test]
        public void Shortcuts_AreSeparatedBySpaces()
        {
            var keys = RdpMcpServer.ParseShortcuts("tab  enter", CurrentLayout);
            Assert.That(keys.Select(k => k.KeyData), Is.EqualTo(new[] { 0x0F, 0x0F, 0x1C, 0x1C }));
        }

        [Test]
        public void RemotePath_GoesThroughTsclient()
        {
            Assert.That(RdpMcpServer.RemotePath(@"C:\Users\me\AppData\Local\mRemoteNG\mcp\a.txt"),
                        Is.EqualTo(@"\\tsclient\C\Users\me\AppData\Local\mRemoteNG\mcp\a.txt"));
        }

        [Test]
        public void AiAccess_ComesFromNearestFolder_DefaultsToNo()
        {
            var prod = new mRemoteNG.Container.ContainerInfo();
            var recette = new mRemoteNG.Container.ContainerInfo();
            var vm = new mRemoteNG.Connection.ConnectionInfo();
            recette.AddChild(vm);
            prod.AddChild(recette);

            Assert.That(RdpMcpServer.IsAllowed(vm), Is.False, "nothing set anywhere");
            recette.SetPluginProperty(RdpMcpServer.AccessProperty.Key, "True");
            Assert.That(RdpMcpServer.IsAllowed(vm), Is.True, "inherited from its folder");
            vm.SetPluginProperty(RdpMcpServer.AccessProperty.Key, "False");
            Assert.That(RdpMcpServer.IsAllowed(vm), Is.False, "its own setting wins");
        }

        [Test]
        public void UnknownKey_Throws()
        {
            Assert.Throws<ArgumentException>(() => RdpMcpServer.ParseShortcuts("ctrl+banana", CurrentLayout));
            Assert.Throws<ArgumentException>(() => RdpMcpServer.ParseShortcuts("  ", CurrentLayout));
        }
    }
}
