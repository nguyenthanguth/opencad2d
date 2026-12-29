using System;
using System.Collections.Generic;
using System.Reflection;

namespace OpenCAD2D.Plugins
{
    /// <summary>
    /// Another way than <c>[CadCommand]</c> for a plugin's class to hold commands, which a library the app carries knows
    /// (OpenCAD2D.Mgd and its <c>[CommandMethod]</c>): it is added once, and every plugin loaded after is read by it too.
    /// This library knows nothing of the library that adds it.
    /// </summary>
    internal abstract class CadCommandReader
    {
        private static readonly List<CadCommandReader> Added = new List<CadCommandReader>();

        /// <summary>Gets the readers added, in the order added.</summary>
        internal static CadCommandReader[] All
        {
            get
            {
                lock (Added)
                {
                    return Added.ToArray();
                }
            }
        }

        /// <summary>Adds a reader; one of a type added already is left out.</summary>
        /// <param name="reader">The reader.</param>
        internal static void Add(CadCommandReader reader)
        {
            lock (Added)
            {
                if (!Added.Exists(other => other.GetType() == reader.GetType()))
                {
                    Added.Add(reader);
                }
            }
        }

        /// <summary>Says why an assembly cannot be a plugin, as one built for another program; null where it can.</summary>
        /// <param name="assembly">The assembly.</param>
        /// <returns>The words, or null.</returns>
        internal virtual string Refuses(Assembly assembly) => null;

        /// <summary>Reads one class of a plugin.</summary>
        /// <param name="type">The class.</param>
        /// <param name="commands">Takes the commands it holds, in the order the class declares them.</param>
        /// <param name="problems">Takes a line for each that is left out.</param>
        /// <returns>What the plugin initialises and terminates the class as; null where it is no entry point of the reader's.</returns>
        internal abstract ICadPluginApplication Read(Type type, List<CadReadCommand> commands, List<string> problems);
    }

    /// <summary>A function of AutoLISP a <see cref="CadCommandReader"/> found, as a tool's <c>[LispFunction]</c>.</summary>
    internal sealed class CadLispExport
    {
        /// <summary>Gets or sets the name called, in any letters.</summary>
        internal string Name { get; set; }

        /// <summary>
        /// Gets or sets what runs it: given the session and the arguments, values of AutoLISP, on the thread that evaluates.
        /// It answers a value of AutoLISP, or throws a <see cref="Lisp.LispException"/>.
        /// </summary>
        internal Func<CadCommandSession, object[], object> Body { get; set; }
    }

    /// <summary>A command a <see cref="CadCommandReader"/> found.</summary>
    internal sealed class CadReadCommand
    {
        /// <summary>Gets or sets the name typed, in any letters.</summary>
        internal string Name { get; set; }

        /// <summary>Gets or sets the method it runs.</summary>
        internal MethodInfo Method { get; set; }

        /// <summary>Gets or sets the body the command runs.</summary>
        internal Func<CadCommandContext, IEnumerable<CadPrompt>> Body { get; set; }

        /// <summary>
        /// Gets or sets, for a function of AutoLISP and no command (a tool's <c>[LispFunction]</c>), the function; null for a
        /// command. <see cref="Body"/> is then not used.
        /// </summary>
        internal CadLispExport Function { get; set; }

        /// <summary>Gets or sets the group, under which <c>GROUP.NAME</c> reaches it; null for none.</summary>
        internal string Group { get; set; }

        /// <summary>Gets or sets whether it is undefined until REDEFINE.</summary>
        internal bool StartsUndefined { get; set; }

        /// <summary>Gets or sets whether Enter repeats the command before it.</summary>
        internal bool NoHistory { get; set; }

        /// <summary>Gets or sets whether MULTIPLE runs it once.</summary>
        internal bool NoMultiple { get; set; }

        /// <summary>Gets or sets whether one U takes it back with the step before it.</summary>
        internal bool NoUndoMarker { get; set; }

        /// <summary>Gets or sets whether it takes the objects selected before it was started.</summary>
        internal bool UsesSelection { get; set; }

        /// <summary>Gets or sets whether it may run transparently, with an apostrophe at another command's prompt.</summary>
        internal bool IsTransparent { get; set; }
    }
}
