using System;

namespace OpenCAD2D.Runtime
{
    /// <summary>What says how a command or a function of a tool is called, as AutoCAD's <c>ICommandLineCallable</c>.</summary>
    public interface ICommandLineCallable
    {
        /// <summary>Gets the name typed.</summary>
        string GlobalName { get; }

        /// <summary>Gets the group.</summary>
        string GroupName { get; }

        /// <summary>Gets the resource of the local name.</summary>
        string LocalizedNameId { get; }

        /// <summary>Gets how it runs.</summary>
        CommandFlags Flags { get; }

        /// <summary>Gets the class of the shortcut menu.</summary>
        Type ContextMenuExtensionType { get; }

        /// <summary>Gets the help file.</summary>
        string HelpFileName { get; }

        /// <summary>Gets the help topic.</summary>
        string HelpTopic { get; }
    }

    /// <summary>
    /// Names a class whose <c>[CommandMethod]</c>s are commands, as <c>[assembly: CommandClass(typeof(Tools))]</c>: once a
    /// tool has one, the commands of no other class are made. A class named has the public commands of its own objects that
    /// it inherits too.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true, Inherited = false)]
    public sealed class CommandClassAttribute : Attribute
    {
        /// <summary>Names the class.</summary>
        /// <param name="name">The class.</param>
        public CommandClassAttribute(Type name) => Type = name;

        /// <summary>Gets the class.</summary>
        public Type Type { get; }
    }

    /// <summary>
    /// Names the one class of a tool whose <see cref="IExtensionApplication"/> runs, as
    /// <c>[assembly: ExtensionApplication(typeof(App))]</c>; without it the first public one the assembly declares does.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
    public sealed class ExtensionApplicationAttribute : Attribute
    {
        /// <summary>Names the class.</summary>
        /// <param name="entryPointType">The class.</param>
        public ExtensionApplicationAttribute(Type entryPointType) => Type = entryPointType;

        /// <summary>Gets the class.</summary>
        public Type Type { get; }
    }

    /// <summary>
    /// Names a method as a function of AutoLISP, as AutoCAD's <c>LispFunction</c>. A tool that has one builds and loads;
    /// AutoLISP does not find the function yet.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
    public sealed class LispFunctionAttribute : Attribute, ICommandLineCallable
    {
        /// <summary>Names the function.</summary>
        /// <param name="globalName">The name called.</param>
        public LispFunctionAttribute(string globalName)
            : this(globalName, null, null, null) { }

        /// <summary>Names the function and the resource of its local name.</summary>
        /// <param name="globalName">The name called.</param>
        /// <param name="localizedNameId">The resource.</param>
        public LispFunctionAttribute(string globalName, string localizedNameId)
            : this(globalName, localizedNameId, null, null) { }

        /// <summary>Names the function with its help topic.</summary>
        /// <param name="globalName">The name called.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="helpTopic">The help topic.</param>
        public LispFunctionAttribute(string globalName, string localizedNameId, string helpTopic)
            : this(globalName, localizedNameId, null, helpTopic) { }

        /// <summary>Names the function with its help.</summary>
        /// <param name="globalName">The name called.</param>
        /// <param name="localizedNameId">The resource of the local name.</param>
        /// <param name="helpFileName">The help file.</param>
        /// <param name="helpTopic">The help topic.</param>
        public LispFunctionAttribute(string globalName, string localizedNameId, string helpFileName, string helpTopic)
        {
            GlobalName = globalName;
            LocalizedNameId = localizedNameId;
            HelpFileName = helpFileName;
            HelpTopic = helpTopic;
        }

        /// <summary>Gets the name called.</summary>
        public string GlobalName { get; }

        /// <summary>Gets the resource of the local name; null for none.</summary>
        public string LocalizedNameId { get; }

        /// <summary>Gets the help file; null for none.</summary>
        public string HelpFileName { get; }

        /// <summary>Gets the help topic; null for none.</summary>
        public string HelpTopic { get; }

        CommandFlags ICommandLineCallable.Flags => CommandFlags.Defun;

        string ICommandLineCallable.GroupName => null;

        Type ICommandLineCallable.ContextMenuExtensionType => null;
    }
}
