using System.Collections.Generic;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// What the app found of a damaged file it recovered: "3 errors found, 3 fixed" with what was done of each, the objects
    /// left out named by handle and kind.
    /// </summary>
    public sealed class CadRemoteRecovery
    {
        internal CadRemoteRecovery(int found, int fixedCount, IReadOnlyList<string> messages)
        {
            Found = found;
            Fixed = fixedCount;
            Messages = messages;
        }

        /// <summary>Gets how many things were found wrong.</summary>
        public int Found { get; }

        /// <summary>Gets how many of them were fixed.</summary>
        public int Fixed { get; }

        /// <summary>Gets the first 20 sentences of what was found, and after them what was lost of the drawing.</summary>
        public IReadOnlyList<string> Messages { get; }
    }
}
