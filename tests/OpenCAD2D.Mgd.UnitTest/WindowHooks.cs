using System;
using System.Linq;
using OpenCAD2D.Wpf;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What a window test does to the view model its workspace took, so that no dialog opens.</summary>
    internal static class WindowHooks
    {
        // The workspace gives the model its dialogs as it takes it: every one is taken away again, and what would start a
        // viewer or a progress window. A hook not set is one the model goes on without.
        public static void Silence(MainViewModel model)
        {
            string[] asks = { "Show", "Ask", "Confirm", "Pick" };
            string[] also = { "EditDataLink", "OpenInViewer", "RunSheetSetPublish", "RunStoppable" };

            foreach (var hook in typeof(MainViewModel).GetProperties())
            {
                if (
                    hook.CanWrite
                    && typeof(Delegate).IsAssignableFrom(hook.PropertyType)
                    && (also.Contains(hook.Name) || asks.Any(a => hook.Name.StartsWith(a, StringComparison.Ordinal)))
                )
                {
                    hook.SetValue(model, null);
                }
            }

            Assert.Null(model.ShowMissingShx);
        }
    }
}
