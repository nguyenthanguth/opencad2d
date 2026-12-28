using OpenCAD2D.Geometry;

namespace OpenCAD2D.EditorInput
{
    /// <summary>The answer to a question: how it was answered and the word of it.</summary>
    public class PromptResult
    {
        internal PromptResult(PromptStatus status, string text)
        {
            Status = status;
            StringResult = text ?? string.Empty;
        }

        /// <summary>Gets how the question was answered.</summary>
        public PromptStatus Status { get; }

        /// <summary>Gets the keyword, or the text; empty for neither.</summary>
        public string StringResult { get; }
    }

    /// <summary>The answer to <see cref="Editor.GetPoint(string)"/>.</summary>
    public sealed class PromptPointResult : PromptResult
    {
        internal PromptPointResult(PromptStatus status, string text, Point3d value)
            : base(status, text) => Value = value;

        /// <summary>Gets the point, in the current UCS; 0,0,0 where none was given.</summary>
        public Point3d Value { get; }
    }

    /// <summary>The answer to <see cref="Editor.GetInteger(string)"/>.</summary>
    public sealed class PromptIntegerResult : PromptResult
    {
        internal PromptIntegerResult(PromptStatus status, string text, int value)
            : base(status, text) => Value = value;

        /// <summary>Gets the number; 0 where none was given.</summary>
        public int Value { get; }
    }

    /// <summary>The answer to <see cref="Editor.GetDouble(string)"/>.</summary>
    public sealed class PromptDoubleResult : PromptResult
    {
        internal PromptDoubleResult(PromptStatus status, string text, double value)
            : base(status, text) => Value = value;

        /// <summary>Gets the number; 0 where none was given.</summary>
        public double Value { get; }
    }
}
