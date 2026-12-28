using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>
    /// Makes a public method that takes nothing a command of the name given, as <c>[CommandMethod("TT")]</c> makes TT. A
    /// method that is not static gets one object of its class for each drawing.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class CommandMethodAttribute : Attribute, ICommandLineCallable
    {
        /// <summary>Names the command.</summary>
        /// <param name="globalName">The name typed.</param>
        public CommandMethodAttribute(string globalName)
            : this(null, globalName, null, CommandFlags.Modal) { }

        /// <summary>Names the command and says how it runs.</summary>
        /// <param name="globalName">The name typed.</param>
        /// <param name="flags">How it runs.</param>
        public CommandMethodAttribute(string globalName, CommandFlags flags)
            : this(null, globalName, null, flags) { }

        /// <summary>Names the command and its group.</summary>
        /// <param name="groupName">The group.</param>
        /// <param name="globalName">The name typed.</param>
        /// <param name="flags">How it runs.</param>
        public CommandMethodAttribute(string groupName, string globalName, CommandFlags flags)
            : this(groupName, globalName, null, flags) { }

        /// <summary>Names the command, its group and the resource of its local name.</summary>
        /// <param name="groupName">The group.</param>
        /// <param name="globalName">The name typed.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="flags">How it runs.</param>
        public CommandMethodAttribute(string groupName, string globalName, string localizedNameId, CommandFlags flags)
        {
            GroupName = groupName;
            GlobalName = globalName;
            LocalizedNameId = localizedNameId;
            Flags = flags;
        }

        /// <summary>Names the command with the class of its shortcut menu.</summary>
        /// <param name="groupName">The group.</param>
        /// <param name="globalName">The name typed.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="flags">How it runs.</param>
        /// <param name="contextMenuExtensionType">The class of the shortcut menu.</param>
        public CommandMethodAttribute(
            string groupName,
            string globalName,
            string localizedNameId,
            CommandFlags flags,
            Type contextMenuExtensionType
        )
            : this(groupName, globalName, localizedNameId, flags) =>
            ContextMenuExtensionType = contextMenuExtensionType;

        /// <summary>Names the command with its help topic.</summary>
        /// <param name="groupName">The group.</param>
        /// <param name="globalName">The name typed.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="flags">How it runs.</param>
        /// <param name="helpTopic">The help topic.</param>
        public CommandMethodAttribute(
            string groupName,
            string globalName,
            string localizedNameId,
            CommandFlags flags,
            string helpTopic
        )
            : this(groupName, globalName, localizedNameId, flags) => HelpTopic = helpTopic;

        /// <summary>Names the command with the class of its shortcut menu and its help.</summary>
        /// <param name="groupName">The group.</param>
        /// <param name="globalName">The name typed.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="flags">How it runs.</param>
        /// <param name="contextMenuExtensionType">The class of the shortcut menu.</param>
        /// <param name="helpFileName">The help file.</param>
        /// <param name="helpTopic">The help topic.</param>
        public CommandMethodAttribute(
            string groupName,
            string globalName,
            string localizedNameId,
            CommandFlags flags,
            Type contextMenuExtensionType,
            string helpFileName,
            string helpTopic
        )
            : this(groupName, globalName, localizedNameId, flags)
        {
            ContextMenuExtensionType = contextMenuExtensionType;
            HelpFileName = helpFileName;
            HelpTopic = helpTopic;
        }

        /// <summary>Gets the name typed.</summary>
        public string GlobalName { get; }

        /// <summary>Gets the group; null for none.</summary>
        public string GroupName { get; }

        /// <summary>Gets the resource of the local name; null for none.</summary>
        public string LocalizedNameId { get; }

        /// <summary>Gets how the command runs.</summary>
        public CommandFlags Flags { get; }

        /// <summary>Gets the class of the shortcut menu; null for none.</summary>
        public Type ContextMenuExtensionType { get; }

        /// <summary>Gets the help file; null for none.</summary>
        public string HelpFileName { get; }

        /// <summary>Gets the help topic; null for none.</summary>
        public string HelpTopic { get; }
    }
}
