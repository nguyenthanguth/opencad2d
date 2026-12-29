namespace OpenCAD2D.EditorInput
{
    /// <summary>A question for the name of a file.</summary>
    public abstract class PromptFileOptions
    {
        private protected PromptFileOptions(string message)
        {
            Message = message;
            DialogCaption = message;
            DialogName = message;
        }

        /// <summary>Gets or sets whether a URL is taken: true. A remote file is not transferred.</summary>
        public bool AllowUrls { get; set; } = true;

        /// <summary>Gets or sets the title of the window's dialog: the message unless set.</summary>
        public string DialogCaption { get; set; }

        /// <summary>Gets or sets the name the dialog is kept by: the message unless set.</summary>
        public string DialogName { get; set; }

        /// <summary>Gets or sets the kinds of file, as "Text (*.txt)|*.txt|All|*.*"; the first is added to a name without one.</summary>
        public string Filter { get; set; }

        /// <summary>Gets or sets the kind of the dialog shown first.</summary>
        public int FilterIndex { get; set; }

        /// <summary>Gets or sets the folder the question starts in.</summary>
        public string InitialDirectory { get; set; }

        /// <summary>Gets or sets the name Enter takes.</summary>
        public string InitialFileName { get; set; }

        /// <summary>Gets or sets the words asked.</summary>
        public string Message { get; set; }

        /// <summary>Gets or sets whether the command line is asked where the window could show a dialog.</summary>
        public bool PreferCommandLine { get; set; }
    }

    /// <summary>A question for a file to read, <see cref="Editor.GetFileNameForOpen(PromptOpenFileOptions)"/>.</summary>
    public sealed class PromptOpenFileOptions : PromptFileOptions
    {
        /// <summary>Makes a question for a file.</summary>
        /// <param name="message">The words asked.</param>
        public PromptOpenFileOptions(string message)
            : base(message) { }

        /// <summary>
        /// Gets or sets whether the support folders are searched; a name typed is given back as typed either way, as
        /// AutoCAD 2021 gives it at the command line.
        /// </summary>
        public bool SearchPath { get; set; }

        /// <summary>Gets or sets whether a remote file is transferred: true. A URL is refused with words.</summary>
        public bool TransferRemoteFiles { get; set; } = true;
    }

    /// <summary>A question for a file to write, <see cref="Editor.GetFileNameForSave(PromptSaveFileOptions)"/>.</summary>
    public sealed class PromptSaveFileOptions : PromptFileOptions
    {
        /// <summary>Makes a question for a file.</summary>
        /// <param name="message">The words asked.</param>
        public PromptSaveFileOptions(string message)
            : base(message) { }

        /// <summary>Gets or sets whether the name offered comes from the drawing's: true.</summary>
        public bool DeriveInitialFilenameFromDrawingName { get; set; } = true;

        /// <summary>Gets or sets whether the dialog offers its save options.</summary>
        public bool DisplaySaveOptionsMenuItem { get; set; }

        /// <summary>Gets or sets whether a script and AutoLISP are asked before a file is written over.</summary>
        public bool ForceOverwriteWarningForScriptsAndLisp { get; set; }
    }
}
