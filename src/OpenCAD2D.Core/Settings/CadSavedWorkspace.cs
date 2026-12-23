using System.Linq;

namespace OpenCAD2D
{
    /// <summary>
    /// A workspace: a name and an arrangement of the window, as AutoCAD 2021's. The arrangement is a
    /// <see cref="GlobalSettings"/> that holds only the values of the window (<see cref="GlobalSettings.CopyArrangementFrom"/>);
    /// Drafting &amp; Annotation has none until it is saved over, which reads as the window as first installed. It is not
    /// changed once made: a change is a new one in its place.
    /// </summary>
    internal sealed class CadSavedWorkspace
    {
        /// <summary>The workspace that is always there, the window as first installed.</summary>
        internal const string Drafting = "Drafting & Annotation";

        /// <summary>The characters a workspace's name may not have, as AutoCAD 2021 says them.</summary>
        internal const string NotInNames = "<>/\\\":;?*|,=`";

        internal CadSavedWorkspace(string name, bool inMenu, GlobalSettings arrangement)
        {
            Name = name;
            InMenu = inMenu;
            Arrangement = arrangement;
        }

        internal string Name { get; }

        /// <summary>Gets whether the gear's menu lists it; the current one is listed whatever this says.</summary>
        internal bool InMenu { get; }

        /// <summary>Gets the arrangement kept; null for Drafting &amp; Annotation never saved over.</summary>
        internal GlobalSettings Arrangement { get; }

        internal bool IsDrafting => Same(Name, Drafting);

        internal CadSavedWorkspace WithName(string name) => new CadSavedWorkspace(name, InMenu, Arrangement);

        internal CadSavedWorkspace WithInMenu(bool inMenu) => new CadSavedWorkspace(Name, inMenu, Arrangement);

        internal CadSavedWorkspace WithArrangement(GlobalSettings arrangement) =>
            new CadSavedWorkspace(Name, InMenu, arrangement);

        /// <summary>Whether two names are one workspace's: letters of either case the same, as AutoCAD.</summary>
        internal static bool Same(string a, string b) => string.Equals(a, b, System.StringComparison.OrdinalIgnoreCase);

        internal static bool IsValidName(string name) =>
            !string.IsNullOrWhiteSpace(name) && !name.Any(c => c < ' ' || NotInNames.IndexOf(c) >= 0);
    }
}
