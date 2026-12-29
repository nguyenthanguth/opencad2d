using System;

namespace OpenCAD2D.UI
{
    // What the app made of the ribbon (its own tabs and their panels, CadAppTab) is read only for a tool, which may add a
    // panel to a tab of the app's and nothing else.
    internal static class AppParts
    {
        internal static InvalidOperationException Refusal(string what) =>
            new InvalidOperationException(
                what
                    + " is the app's own: a tool may add a panel to the app's tab, not change, move or remove what the app made."
            );
    }
}
