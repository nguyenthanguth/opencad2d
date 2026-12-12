using System;

namespace OpenCAD2D
{
    /// <summary>
    /// What a command event of <see cref="CadCommandSession"/> tells: the name of the command, as AutoCAD 2021's
    /// <c>CommandEventArgs.GlobalCommandName</c> does.
    /// </summary>
    public sealed class CadCommandEventArgs : EventArgs
    {
        internal CadCommandEventArgs(string globalCommandName)
        {
            GlobalCommandName = globalCommandName;
        }

        /// <summary>
        /// Gets the name of the command in capitals, without the <c>_</c> and <c>.</c> typed in front of it: <c>LINE</c> for a
        /// line typed as <c>_.line</c>, <c>-LAYOUT</c>, <c>U</c>; an alias gives the command's own name (<c>L</c> gives <c>LINE</c>).
        /// </summary>
        public string GlobalCommandName { get; }
    }

    /// <summary>What <see cref="CadCommandSession.LispWillStart"/> tells: the text of the form about to be evaluated.</summary>
    public sealed class CadLispWillStartEventArgs : EventArgs
    {
        internal CadLispWillStartEventArgs(string firstLine)
        {
            FirstLine = firstLine;
        }

        /// <summary>
        /// Gets the first line of the form as it was typed: <c>(+ 1 2)</c> for that form, <c>(progn</c> for one broken over two
        /// lines, <c>(C:ZZ)</c> for <c>ZZ</c> typed where a routine <c>c:ZZ</c> is defined. A line with two forms raises the event
        /// once for each.
        /// </summary>
        public string FirstLine { get; }
    }

    /// <summary>What <see cref="CadCommandSession.SystemVariableChanging"/> tells: the name of the variable.</summary>
    public sealed class CadSystemVariableEventArgs : EventArgs
    {
        internal CadSystemVariableEventArgs(string name)
        {
            Name = name;
        }

        /// <summary>Gets the name of the variable, in capitals: <c>LTSCALE</c>.</summary>
        public string Name { get; }
    }

    /// <summary>What <see cref="CadDocument.BeginSave"/> and <see cref="CadDocument.SaveComplete"/> tell: the file written.</summary>
    public sealed class CadSaveEventArgs : EventArgs
    {
        internal CadSaveEventArgs(string fileName)
        {
            FileName = fileName;
        }

        /// <summary>Gets the full path of the file the drawing is written to.</summary>
        public string FileName { get; }
    }
}
