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

    /// <summary>
    /// What the <c>PromptingFor...</c> events of <see cref="CadCommandSession"/> tell: the question a command is about to ask, as
    /// AutoCAD 2021's <c>Editor.PromptingForPoint</c> and its sisters tell it with the options of the prompt.
    /// </summary>
    public sealed class CadPromptingEventArgs : EventArgs
    {
        internal CadPromptingEventArgs(CadPrompt prompt)
        {
            Prompt = prompt;
        }

        /// <summary>Gets the prompt: its message, its keywords and its default, as the command line shows them. Read only: it cannot be changed from the handler.</summary>
        public CadPrompt Prompt { get; }
    }

    /// <summary>
    /// What the <c>PromptedFor...</c> events of <see cref="CadCommandSession"/> tell: the question that was asked and the answer it
    /// got, before the command uses it, as AutoCAD 2021's <c>Editor.PromptedForPoint</c> and its sisters tell it with the result.
    /// </summary>
    public sealed class CadPromptedEventArgs : EventArgs
    {
        internal CadPromptedEventArgs(CadPrompt prompt, CadInput input)
        {
            Prompt = prompt;
            Input = input;
        }

        /// <summary>Gets the prompt that was answered.</summary>
        public CadPrompt Prompt { get; }

        /// <summary>Gets the answer: a point, a number, a keyword, text, objects picked, or nothing for Enter.</summary>
        public CadInput Input { get; }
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

    /// <summary>
    /// What the document events of <see cref="CadDocuments"/> tell: the drawing, as AutoCAD 2021's
    /// <c>DocumentCollectionEventArgs.Document</c> does.
    /// </summary>
    public sealed class CadDocumentEventArgs : EventArgs
    {
        internal CadDocumentEventArgs(CadDocument document)
        {
            Document = document;
        }

        /// <summary>Gets the drawing the event is about.</summary>
        public CadDocument Document { get; }
    }

    /// <summary>
    /// What <see cref="CadDocuments.DocumentDestroyed"/> tells: the name of the drawing that is gone, as AutoCAD 2021's
    /// <c>DocumentDestroyedEventArgs.FileName</c> does, with no drawing to read.
    /// </summary>
    public sealed class CadDocumentDestroyedEventArgs : EventArgs
    {
        internal CadDocumentDestroyedEventArgs(string fileName)
        {
            FileName = fileName;
        }

        /// <summary>Gets the file name of the drawing, as <see cref="CadDocument.FileName"/> had it; the title (<c>Drawing1.dwg</c>) for a drawing that had no file.</summary>
        public string FileName { get; }
    }

    /// <summary>What <see cref="CadDocuments.BeginQuit"/> tells: that the app is about to close, which a handler can refuse, as AutoCAD 2021's <c>BeginQuitEventArgs</c>.</summary>
    public sealed class CadQuitEventArgs : EventArgs
    {
        internal CadQuitEventArgs() { }

        /// <summary>Gets whether a handler has vetoed the quit.</summary>
        public bool IsVetoed { get; private set; }

        /// <summary>Stops the app from closing: the window stays open, and the drawings are not asked about or closed.</summary>
        public void Veto() => IsVetoed = true;
    }
}
