using System;
using System.Runtime.InteropServices;
using System.Text;

namespace OpenCAD2D
{
    /// <summary>
    /// The Windows code pages by number, and the system's ANSI one. <see cref="Encoding.Default"/> is not the second: it is the
    /// ANSI page on .NET Framework but UTF-8 on .NET 8. A page .NET (Core) has not been given (the app registers the code pages
    /// provider at its start, a test host may not) is none.
    /// </summary>
    internal static class CadCodePages
    {
        [DllImport("kernel32.dll")]
        private static extern uint GetACP();

        /// <summary>The system's ANSI code page, 1252 on a Western system and 1258 on a Vietnamese one.</summary>
        /// <returns>The encoding; null where it cannot be had.</returns>
        internal static Encoding System()
        {
            try
            {
                return Get((int)GetACP());
            }
            catch (Exception exception)
                when (exception is DllNotFoundException || exception is EntryPointNotFoundException)
            {
                return null;
            }
        }

        /// <summary>A code page by its number, a letter it lacks decoded as a question mark.</summary>
        /// <param name="codePage">The number, such as 1251.</param>
        /// <returns>The encoding; null where the number is none or the page is not there to be had.</returns>
        internal static Encoding Get(int codePage)
        {
            try
            {
                return Encoding.GetEncoding(
                    codePage,
                    EncoderFallback.ReplacementFallback,
                    DecoderFallback.ReplacementFallback
                );
            }
            catch (Exception exception) when (exception is ArgumentException || exception is NotSupportedException)
            {
                return null;
            }
        }
    }
}
