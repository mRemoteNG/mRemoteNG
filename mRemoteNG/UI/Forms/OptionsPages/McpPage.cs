using System;
using System.Drawing;
using System.Runtime.Versioning;
using System.Windows.Forms;
using mRemoteNG.Properties;
using mRemoteNG.Tools;
using mRemoteNG.UI.Controls;

namespace mRemoteNG.UI.Forms.OptionsPages
{
    /// <summary>Turns the MCP server for AI agents on and off, and shows how to connect Claude Code to it.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class McpPage : OptionsPage
    {
        private readonly MrngCheckBox _chkEnabled = new() { AutoSize = true, Text = "Enable the MCP server for AI agents (Claude Code, ...)" };
        private readonly MrngCheckBox _chkEditing = new() { AutoSize = true, Text = "Allow agents to create connections (in an \"AI agents\" folder) and change settings of the connections they can use" };
        private readonly MrngNumericUpDown _numPort = new() { Minimum = 1024, Maximum = 65535, Width = 90 };
        private readonly MrngTextBox _txtToken = new() { ReadOnly = true, Width = 360 };
        private readonly MrngTextBox _txtCommand = new() { ReadOnly = true, Multiline = true, Height = 60, Width = 520, ScrollBars = ScrollBars.Vertical };
        private readonly MrngLabel _lblStatus = new() { AutoSize = true, ForeColor = Color.Gray };

        public McpPage()
        {
            PageIcon = Resources.ImageConverter.GetImageAsIcon(Properties.Resources.Lock_16x);

            MrngButton newToken = new() { AutoSize = true, Text = "New token" };
            newToken.Click += (_, _) =>
            {
                _txtToken.Text = RdpMcpServer.NewToken();
                Changed();
            };
            MrngButton copy = new() { AutoSize = true, Text = "Copy command" };
            copy.Click += (_, _) => Clipboard.SetText(_txtCommand.Text);

            _chkEnabled.CheckedChanged += (_, _) => Changed();
            _numPort.ValueChanged += (_, _) => Changed();
            _chkEditing.CheckedChanged += (_, _) => Changed();

            TableLayoutPanel layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Padding = new Padding(8) };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            layout.Controls.Add(_chkEnabled, 0, 0);
            layout.SetColumnSpan(_chkEnabled, 2);
            layout.Controls.Add(_chkEditing, 0, 1);
            layout.SetColumnSpan(_chkEditing, 2);
            layout.Controls.Add(MakeLabel("Port (localhost only):"), 0, 2);
            layout.Controls.Add(_numPort, 1, 2);
            layout.Controls.Add(MakeLabel("Token:"), 0, 3);
            layout.Controls.Add(Row(_txtToken, newToken), 1, 3);
            layout.Controls.Add(MakeLabel("Claude Code:"), 0, 4);
            layout.Controls.Add(Row(_txtCommand, copy), 1, 4);
            MrngLabel help = MakeLabel(
                "The agent only sees RDP connections whose \"AI access\" property (Config panel, category \"AI agents (MCP)\") is Yes, " +
                "set on the connection or on a folder above it. Everything else, production included, stays invisible to it.\n" +
                "Anyone holding the token can see and type into those sessions: keep it secret, and use New token to revoke it.");
            help.MaximumSize = new Size(560, 0);
            layout.Controls.Add(help, 0, 5);
            layout.SetColumnSpan(help, 2);
            layout.Controls.Add(_lblStatus, 0, 6);
            layout.SetColumnSpan(_lblStatus, 2);

            Controls.Add(layout);
            ApplyTheme();
        }

        public override string PageName
        {
            get => "AI agents (MCP)";
            set { }
        }

        public override void LoadSettings()
        {
            _chkEnabled.Checked = OptionsMcpPage.Default.Enabled;
            _chkEditing.Checked = OptionsMcpPage.Default.AllowConnectionEditing;
            _numPort.Value = Math.Clamp(OptionsMcpPage.Default.Port, 1024, 65535);
            _txtToken.Text = string.IsNullOrEmpty(OptionsMcpPage.Default.Token) ? RdpMcpServer.NewToken() : OptionsMcpPage.Default.Token;
            Changed();
            HasChanges = false;
        }

        public override void RevertSettings() => LoadSettings();

        public override void SaveSettings()
        {
            base.SaveSettings();
            OptionsMcpPage.Default.Enabled = _chkEnabled.Checked;
            OptionsMcpPage.Default.AllowConnectionEditing = _chkEditing.Checked;
            OptionsMcpPage.Default.Port = (int)_numPort.Value;
            OptionsMcpPage.Default.Token = _txtToken.Text;
            OptionsMcpPage.Default.Save();
            RdpMcpServer.Restart();
            Changed();
            HasChanges = false;
        }

        private void Changed()
        {
            HasChanges = true;
            _txtCommand.Text = $"claude mcp add --transport http mremoteng http://localhost:{_numPort.Value}/mcp " +
                               $"--header \"Authorization: Bearer {_txtToken.Text}\"";
            _lblStatus.Text = RdpMcpServer.Status;
        }

        private static MrngLabel MakeLabel(string text) => new() { AutoSize = true, Text = text, Anchor = AnchorStyles.Left, Padding = new Padding(0, 6, 0, 6) };

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel row = new() { AutoSize = true, WrapContents = false };
            row.Controls.AddRange(controls);
            return row;
        }
    }
}
