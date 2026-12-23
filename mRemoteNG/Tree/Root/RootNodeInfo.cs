using System;
using System.ComponentModel;
using mRemoteNG.Connection;
using mRemoteNG.Container;
using mRemoteNG.Security;
using mRemoteNG.Tools;
using mRemoteNG.Resources.Language;
using System.Runtime.Versioning;

namespace mRemoteNG.Tree.Root
{
    [SupportedOSPlatform("windows")]
    [DefaultProperty("Name")]
    public class RootNodeInfo : ContainerInfo
    {
        private string _name;
        // Master password kept encrypted in RAM (CVE-2023-30367); null means none set.
        private ProtectedMemoryString? _customPassword;
        private bool _password;

        public RootNodeInfo(RootNodeType rootType, string uniqueId)
            : base(uniqueId)
        {
            // Set here, after the base constructor: its defaults name the new container "New Folder"
            // through the overridden Name, and a field initializer would run before that.
            _name = Language.Connections;
            Type = rootType;
        }

        public RootNodeInfo(RootNodeType rootType)
            : this(rootType, Guid.NewGuid().ToString())
        {
        }

        #region Public Properties

        [LocalizedAttributes.LocalizedCategory(nameof(Language.Miscellaneous)),
         Browsable(true),
         LocalizedAttributes.LocalizedDefaultValue(nameof(Language.Connections)),
         LocalizedAttributes.LocalizedDisplayName(nameof(Language.Name)),
         LocalizedAttributes.LocalizedDescription(nameof(Language.PropertyDescriptionName))]
        public override string Name
        {
            get => _name;
            set => SetField(ref _name, value, nameof(Name));
        }
        
        [LocalizedAttributes.LocalizedCategory(nameof(Language.Miscellaneous)),
         Browsable(true),
         LocalizedAttributes.LocalizedDisplayName(nameof(Language.PasswordProtect)),
         LocalizedAttributes.LocalizedDescription(nameof(Language.PropertyDescriptionPasswordProtect)),
         TypeConverter(typeof(MiscTools.YesNoTypeConverter))]
        public new bool Password
        {
            get => _password;
            set => SetField(ref _password, value, nameof(Password));
        }

        [Browsable(false)]
        public string PasswordString
        {
            get
            {
                // Decrypt only when a custom password is actually in force.
                string? custom = Password ? ProtectedMemoryString.Reveal(_customPassword) : null;
                return !string.IsNullOrEmpty(custom) ? custom : DefaultPassword;
            }
            set
            {
                // Same no-op-when-unchanged contract as SetField, without keeping a plain copy.
                if ((ProtectedMemoryString.Reveal(_customPassword) ?? "") != (value ?? ""))
                {
                    _customPassword = ProtectedMemoryString.Protect(value ?? "");
                    RaisePropertyChangedEvent(this, new PropertyChangedEventArgs(nameof(PasswordString)));
                }
                Password = !string.IsNullOrEmpty(value) && value != DefaultPassword;
            }
        }

        [Browsable(false)] public string DefaultPassword { get; } = "mR3m"; //TODO move password away from code to settings

        /// <summary>
        /// True when no custom master password is set, or when <paramref name="candidate"/> matches it.
        /// Issue #2673: the master password must be proven before it can be removed.
        /// </summary>
        public bool VerifyCurrentPassword(System.Security.SecureString? candidate)
        {
            // Nothing to prove when only the built-in default key is in use.
            string custom = ProtectedMemoryString.Reveal(_customPassword) ?? "";
            if (custom.Length == 0 || custom == DefaultPassword)
                return true;
            if (candidate == null || candidate.Length == 0)
                return false;

            byte[] expected = System.Text.Encoding.UTF8.GetBytes(custom);
            byte[] supplied = System.Text.Encoding.UTF8.GetBytes(candidate.ConvertToUnsecureString());
            try
            {
                // Constant-time comparison, so response time does not leak how much of the guess matched.
                return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(expected, supplied);
            }
            finally
            {
                // Wipe the plain copies so they do not linger in memory (CVE-2023-30367).
                Array.Clear(expected);
                Array.Clear(supplied);
            }
        }

        [Browsable(false)] public RootNodeType Type { get; set; }

        public override TreeNodeType GetTreeNodeType()
        {
            return Type == RootNodeType.Connection
                ? TreeNodeType.Root
                : TreeNodeType.PuttyRoot;
        }
        #endregion
    }
}