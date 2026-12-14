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
        internal static void Register() => CadHandlerOwner.Register(typeof(TestHandlerOwner).Assembly);
    }
}
