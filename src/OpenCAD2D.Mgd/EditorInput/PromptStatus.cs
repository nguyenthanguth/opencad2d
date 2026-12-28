namespace OpenCAD2D.EditorInput
{
    /// <summary>How a question of <see cref="Editor"/> was answered, with AutoCAD's numbers.</summary>
    public enum PromptStatus
    {
        /// <summary>Esc.</summary>
        Cancel = -5002,

        /// <summary>The question failed.</summary>
        Error = -5001,

        /// <summary>A keyword, or any text where the question takes it.</summary>
        Keyword = -5005,

        /// <summary>Enter with nothing, where the question takes it.</summary>
        None = 5000,

        /// <summary>A value was given.</summary>
        OK = 5100,

        /// <summary>A modeless window took the question.</summary>
        Modeless = 5027,

        /// <summary>Another answer.</summary>
        Other = 5028,
    }
}
