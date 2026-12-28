using System;
using System.Globalization;

namespace OpenCAD2D.DatabaseServices
{
    /// <summary>The number an object keeps in its drawing's file, as AutoCAD's <c>Handle</c>: written in hexadecimal, 255 as <c>FF</c>.</summary>
    public readonly struct Handle : IEquatable<Handle>
    {
        /// <summary>Makes a handle of a number.</summary>
        /// <param name="value">The number.</param>
        public Handle(long value) => Value = value;

        /// <summary>Gets the number.</summary>
        public long Value { get; }

        /// <summary>Whether two handles are the same number.</summary>
        /// <param name="a">A handle.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they are.</returns>
        public static bool operator ==(Handle a, Handle b) => a.Value == b.Value;

        /// <summary>Whether two handles differ.</summary>
        /// <param name="a">A handle.</param>
        /// <param name="b">Another.</param>
        /// <returns>True where they differ.</returns>
        public static bool operator !=(Handle a, Handle b) => a.Value != b.Value;

        /// <summary>Whether another handle is the same number.</summary>
        /// <param name="other">The other handle.</param>
        /// <returns>True where it is.</returns>
        public bool Equals(Handle other) => Value == other.Value;

        /// <summary>Whether an object is a handle of the same number.</summary>
        /// <param name="obj">The object.</param>
        /// <returns>True where it is.</returns>
        public override bool Equals(object obj) => obj is Handle handle && Equals(handle);

        /// <summary>The hash of the number.</summary>
        /// <returns>The hash.</returns>
        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The number in hexadecimal, as a DXF writes it.</summary>
        /// <returns>The words.</returns>
        public override string ToString() => Value.ToString("X", CultureInfo.InvariantCulture);
    }
}
