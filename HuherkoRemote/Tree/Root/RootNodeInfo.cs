using System;
using System.ComponentModel;
using HuherkoRemote.Connection;
using HuherkoRemote.Container;
using HuherkoRemote.Tools;
using HuherkoRemote.Resources.Language;
using System.Runtime.Versioning;

namespace HuherkoRemote.Tree.Root
{
    [SupportedOSPlatform("windows")]
    [DefaultProperty("Name")]
    public class RootNodeInfo : ContainerInfo
    {
        private string _name;
        private string _customPassword = "";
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
            set
            {
                if (!value && RequiresPassword) return;
                SetField(ref _password, value, nameof(Password));
            }
        }

        /// <summary>The password can be changed, but not taken off.</summary>
        [Browsable(false)]
        internal bool RequiresPassword { get; set; }

        [Browsable(false)]
        public string PasswordString
        {
            get => (Password && !string.IsNullOrEmpty(_customPassword)) ? _customPassword : DefaultPassword;
            set
            {
                SetField(ref _customPassword, value, nameof(PasswordString));
                Password = !string.IsNullOrEmpty(value) && _customPassword != DefaultPassword;
            }
        }

        [Browsable(false)] public string DefaultPassword { get; } = "mR3m"; //TODO move password away from code to settings

        [Browsable(false)] public RootNodeType Type { get; set; }

        /// <summary>
        /// The ID of the database if its list is shared without the logins, and every user has logins of their own on
        /// their computer. Null for all other lists, in which the logins are saved with the connections.
        /// </summary>
        internal string PersonalLoginsDatabaseId { get; set; }

        /// <summary>What is known about the file the list was read from.</summary>
        internal ConnectionListContent Content { get; set; }

        /// <summary>The mark that a list in a database had when it was loaded or saved last, or null.</summary>
        internal Config.Serializers.ConnectionSerializers.Sql.SqlListMark.Mark DatabaseMark { get; set; }

        /// <summary>For a changed list in a database: makes it a trusted one. Null for a file, which only has to be saved.</summary>
        internal Action AcceptContent { get; set; }

        public override TreeNodeType GetTreeNodeType()
        {
            return Type == RootNodeType.Connection
                ? TreeNodeType.Root
                : TreeNodeType.PuttyRoot;
        }
        #endregion
    }
}