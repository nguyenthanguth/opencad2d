using System;

namespace OpenCAD2D.EditorInput
{
    /// <summary>What a question for a point or a corner is about to ask.</summary>
    public sealed class PromptPointOptionsEventArgs : EventArgs
    {
        internal PromptPointOptionsEventArgs(PromptPointOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptPointOptions Options { get; }
    }

    /// <summary>How a question for a point or a corner was answered.</summary>
    public sealed class PromptPointResultEventArgs : EventArgs
    {
        internal PromptPointResultEventArgs(PromptPointResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptPointResult Result { get; }
    }

    /// <summary>What a question for a distance is about to ask.</summary>
    public sealed class PromptDistanceOptionsEventArgs : EventArgs
    {
        internal PromptDistanceOptionsEventArgs(PromptDistanceOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptDistanceOptions Options { get; }
    }

    /// <summary>What a question for an angle is about to ask.</summary>
    public sealed class PromptAngleOptionsEventArgs : EventArgs
    {
        internal PromptAngleOptionsEventArgs(PromptAngleOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptAngleOptions Options { get; }
    }

    /// <summary>How a question for a number, a distance or an angle was answered.</summary>
    public sealed class PromptDoubleResultEventArgs : EventArgs
    {
        internal PromptDoubleResultEventArgs(PromptDoubleResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptDoubleResult Result { get; }
    }

    /// <summary>What a question for a whole number is about to ask.</summary>
    public sealed class PromptIntegerOptionsEventArgs : EventArgs
    {
        internal PromptIntegerOptionsEventArgs(PromptIntegerOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptIntegerOptions Options { get; }
    }

    /// <summary>How a question for a whole number was answered.</summary>
    public sealed class PromptIntegerResultEventArgs : EventArgs
    {
        internal PromptIntegerResultEventArgs(PromptIntegerResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptIntegerResult Result { get; }
    }

    /// <summary>What a question for a number is about to ask.</summary>
    public sealed class PromptDoubleOptionsEventArgs : EventArgs
    {
        internal PromptDoubleOptionsEventArgs(PromptDoubleOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptDoubleOptions Options { get; }
    }

    /// <summary>What a question for a text is about to ask.</summary>
    public sealed class PromptStringOptionsEventArgs : EventArgs
    {
        internal PromptStringOptionsEventArgs(PromptStringOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptStringOptions Options { get; }
    }

    /// <summary>What a question for a keyword is about to ask.</summary>
    public sealed class PromptKeywordOptionsEventArgs : EventArgs
    {
        internal PromptKeywordOptionsEventArgs(PromptKeywordOptions options) => Options = options;

        /// <summary>Gets the question.</summary>
        public PromptKeywordOptions Options { get; }
    }

    /// <summary>How a question for a text or a keyword was answered.</summary>
    public sealed class PromptStringResultEventArgs : EventArgs
    {
        internal PromptStringResultEventArgs(PromptResult result) => Result = result;

        /// <summary>Gets the answer.</summary>
        public PromptResult Result { get; }
    }

    /// <summary>A handler of what a question for a point is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptPointOptionsEventHandler(object sender, PromptPointOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for a point.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptPointResultEventHandler(object sender, PromptPointResultEventArgs e);

    /// <summary>A handler of what a question for a distance is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptDistanceOptionsEventHandler(object sender, PromptDistanceOptionsEventArgs e);

    /// <summary>A handler of what a question for an angle is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptAngleOptionsEventHandler(object sender, PromptAngleOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for a number.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptDoubleResultEventHandler(object sender, PromptDoubleResultEventArgs e);

    /// <summary>A handler of what a question for a whole number is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptIntegerOptionsEventHandler(object sender, PromptIntegerOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for a whole number.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptIntegerResultEventHandler(object sender, PromptIntegerResultEventArgs e);

    /// <summary>A handler of what a question for a number is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptDoubleOptionsEventHandler(object sender, PromptDoubleOptionsEventArgs e);

    /// <summary>A handler of what a question for a text is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptStringOptionsEventHandler(object sender, PromptStringOptionsEventArgs e);

    /// <summary>A handler of what a question for a keyword is about to ask.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The question.</param>
    public delegate void PromptKeywordOptionsEventHandler(object sender, PromptKeywordOptionsEventArgs e);

    /// <summary>A handler of the answer of a question for a text or a keyword.</summary>
    /// <param name="sender">The editor.</param>
    /// <param name="e">The answer.</param>
    public delegate void PromptStringResultEventHandler(object sender, PromptStringResultEventArgs e);
}
