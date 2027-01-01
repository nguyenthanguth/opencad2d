using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

// Core targets netstandard2.0, so this internal polyfill is always compiled in. A .NET 8 project that sees Core's
// internals (OpenCAD2D.Mcp, OpenCAD2D.Remote.TestServer, OpenCAD2D.Wpf on net8.0-windows) then sees two types of this
// name (CS0433): such a project must not write [ModuleInitializer] itself without an extern alias.
#if !NET5_0_OR_GREATER
namespace System.Runtime.CompilerServices
{
    /// <summary>Marks the method the compiler runs when the assembly is loaded; .NET Standard 2.0 and .NET Framework have no such attribute of their own.</summary>
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}
#endif

namespace OpenCAD2D
{
    /// <summary>
    /// The Windows code pages by number, and the system's ANSI one. <see cref="Encoding.Default"/> is not the second: it is the
    /// ANSI page on .NET Framework but UTF-8 on .NET 8. .NET (Core) knows only a few pages until its code pages provider is
    /// registered, so the module initializer of <c>OpenCAD2D.Core</c> (<see cref="EnsureRegistered"/>) triggers this class once
    /// when the assembly loads (found by name, as it is in the shared framework of .NET 8 and there is nothing to register on
    /// .NET Framework, which holds every page already), covering every host and Core entry point: the app, the MCP server,
    /// <see cref="CadDrawingFile"/>, <see cref="CadDocument"/>, <see cref="CadFonts"/>, the Python wheel and tests.
    /// </summary>
    internal static class CadCodePages
    {
        static CadCodePages() => RegisterProvider();

        /// <summary>Runs the static constructor when <c>OpenCAD2D.Core</c> loads so the Windows code pages provider is registered on .NET (Core).</summary>
        [ModuleInitializer]
        internal static void EnsureRegistered() { }

        [DllImport("kernel32.dll")]
        private static extern uint GetACP();

        private static void RegisterProvider()
        {
            try
            {
                Type type = Type.GetType(
                    "System.Text.CodePagesEncodingProvider, System.Text.Encoding.CodePages", // not translated: a type name
                    false
                );

                if (type?.GetProperty("Instance")?.GetValue(null) is EncodingProvider provider)
                {
                    Encoding.RegisterProvider(provider);
                    return;
                }
            }
            catch (Exception exception)
                when (exception is ArgumentException
                    || exception is TargetInvocationException
                    || exception is IOException
                    || exception is NotSupportedException
                )
            {
                // A host without the provider keeps the pages it has.
            }
        }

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
