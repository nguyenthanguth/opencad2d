using System;
using System.Globalization;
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

        /// <summary>Writes the answer as AutoCAD does: "(OK,abc)", "((OK,),5)" for a number.</summary>
        /// <returns>The text.</returns>
        public override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public string ToString(IFormatProvider provider) => Text(provider);

        private protected virtual string Text(IFormatProvider provider) => "(" + Parts(provider) + ")";

        // What stands between the outer brackets: a result with a value writes the status and word as a bracket of their own.
        private protected virtual string Parts(IFormatProvider provider) => Status + "," + StringResult;

        private protected static string Written(double value, IFormatProvider provider) =>
            value.ToString("G15", provider);

        private protected static string Written(Point3d point, IFormatProvider provider) =>
            "("
            + Written(point.X, provider)
            + ","
            + Written(point.Y, provider)
            + ","
            + Written(point.Z, provider)
            + ")";
    }

    /// <summary>The answer to <see cref="Editor.GetPoint(string)"/>.</summary>
    public sealed class PromptPointResult : PromptResult
    {
        internal PromptPointResult(PromptStatus status, string text, Point3d value)
            : base(status, text) => Value = value;

        /// <summary>Gets the point, in the current UCS; 0,0,0 where none was given.</summary>
        public Point3d Value { get; }

        private protected override string Parts(IFormatProvider provider) =>
            "(" + base.Parts(provider) + ")," + Written(Value, provider);

        /// <summary>Writes the answer as AutoCAD does: "((OK,),value)".</summary>
        /// <returns>The text.</returns>
        public sealed override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public new string ToString(IFormatProvider provider) => Text(provider);
    }

    /// <summary>The answer to <see cref="Editor.GetInteger(string)"/>.</summary>
    public sealed class PromptIntegerResult : PromptResult
    {
        internal PromptIntegerResult(PromptStatus status, string text, int value)
            : base(status, text) => Value = value;

        /// <summary>Gets the number; 0 where none was given.</summary>
        public int Value { get; }

        private protected override string Parts(IFormatProvider provider) =>
            "(" + base.Parts(provider) + ")," + Value.ToString(provider);

        /// <summary>Writes the answer as AutoCAD does: "((OK,),value)".</summary>
        /// <returns>The text.</returns>
        public sealed override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public new string ToString(IFormatProvider provider) => Text(provider);
    }

    /// <summary>The answer to <see cref="Editor.GetDouble(string)"/>, and of a distance and an angle.</summary>
    public sealed class PromptDoubleResult : PromptResult
    {
        internal PromptDoubleResult(PromptStatus status, string text, double value)
            : base(status, text) => Value = value;

        /// <summary>Gets the number; 0 where none was given.</summary>
        public double Value { get; }

        private protected override string Parts(IFormatProvider provider) =>
            "(" + base.Parts(provider) + ")," + Written(Value, provider);

        /// <summary>Writes the answer as AutoCAD does: "((OK,),value)".</summary>
        /// <returns>The text.</returns>
        public sealed override string ToString() => Text(null);

        /// <summary>Writes the answer as AutoCAD does.</summary>
        /// <param name="provider">How numbers are written.</param>
        /// <returns>The text.</returns>
        public new string ToString(IFormatProvider provider) => Text(provider);
    }

    /// <summary>The answer to <see cref="Editor.GetFileNameForOpen(string)"/> and <see cref="Editor.GetFileNameForSave(string)"/>.</summary>
    public class PromptFileNameResult : PromptResult
    {
        internal PromptFileNameResult(PromptStatus status, string text)
            : base(status, text) { }

        /// <summary>Gets whether the user asked for the file to be opened read only.</summary>
        public bool ReadOnly { get; internal set; }

        /// <summary>Writes nothing, as AutoCAD's does.</summary>
        /// <returns>An empty text.</returns>
        public override string ToString() => string.Empty;

        /// <summary>Writes nothing, as AutoCAD's does.</summary>
        /// <param name="provider">Not used.</param>
        /// <returns>An empty text.</returns>
        public new string ToString(IFormatProvider provider) => string.Empty;

        private protected override string Text(IFormatProvider provider) => string.Empty;
    }
}
