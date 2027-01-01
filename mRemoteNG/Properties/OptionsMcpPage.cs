using System.Configuration;
using System.Diagnostics;

namespace mRemoteNG.Properties
{
    /// <summary>Settings of the MCP server for AI agents (Options > AI agents (MCP)). See Tools.RdpMcpServer.</summary>
    internal sealed class OptionsMcpPage : ApplicationSettingsBase
    {
        public static OptionsMcpPage Default { get; } = (OptionsMcpPage)Synchronized(new OptionsMcpPage());

        [UserScopedSetting, DebuggerNonUserCode, DefaultSettingValue("False")]
        public bool Enabled
        {
            get => (bool)this[nameof(Enabled)];
            set => this[nameof(Enabled)] = value;
        }

        [UserScopedSetting, DebuggerNonUserCode, DefaultSettingValue("8765")]
        public int Port
        {
            get => (int)this[nameof(Port)];
            set => this[nameof(Port)] = value;
        }

        [UserScopedSetting, DebuggerNonUserCode, DefaultSettingValue("False")]
        public bool AllowConnectionEditing
        {
            get => (bool)this[nameof(AllowConnectionEditing)];
            set => this[nameof(AllowConnectionEditing)] = value;
        }

        // ponytail: plain in user.config, which only this Windows user can read; anything running as this user could send keys anyway.
        [UserScopedSetting, DebuggerNonUserCode, DefaultSettingValue("")]
        public string Token
        {
            get => (string)this[nameof(Token)];
            set => this[nameof(Token)] = value;
        }
    }
}
