using System.IO;
using System.Runtime.CompilerServices;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Registers the assembly of the test project as the app's own for the isolation of event handlers, so that a handler written
    /// as a lambda in a test is called as the window's own handlers are (its exception reaches the caller), while a handler built by
    /// <see cref="PluginLikeHandler"/> is a plugin's.
    /// </summary>
    internal static class TestHandlerOwner
    {
        [ModuleInitializer]
        internal static void Register()
        {
            // A test that loads this assembly into an AppDomain of its own, with another base folder, cannot find the core
            // there until it loads it by path; that domain needs no registration.
            try
            {
                RegisterThisAssembly();
            }
            catch (FileNotFoundException) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RegisterThisAssembly() => CadHandlerOwner.Register(typeof(TestHandlerOwner).Assembly);
    }
}
