namespace OpenCAD2D.Wpf
{
    /// <summary>
    /// The Help button of the plot dialogs: each opens the page of the guide that tells about it, on the documentation site,
    /// in the browser. The page is <c>presenter/plot.md</c> of the guides, and the heading each dialog belongs under.
    /// </summary>
    internal static class PlotHelp
    {
        private const string Page = "https://nguyenthanguth.github.io/opencad2d/guides/presenter/plot.html";

        /// <summary>The guide's page on plotting, at the heading "The page setup": the Plot dialog and the Page Setup form.</summary>
        internal static string PlotDialog => Page + "#the-page-setup";

        /// <summary>The guide's page at the heading "The plot style of new objects": PLOTSTYLE's dialog.</summary>
        internal static string PlotStyleDialog => Page + "#the-plot-style-of-new-objects";

        /// <summary>The guide's page at the heading "Named page setups": the Page Setup Manager and the dialogs it opens.</summary>
        internal static string PageSetups => Page + "#named-page-setups";

        /// <summary>The guide's page at the heading "PUBLISH and -PUBLISH": the Publish dialog and the sheet list file.</summary>
        internal static string Publish => Page + "#publish-and--publish";

        /// <summary>The guide's page at the heading "CAD standards": STANDARDS, CHECKSTANDARDS and their settings.</summary>
        internal static string CadStandards =>
            "https://nguyenthanguth.github.io/opencad2d/guides/presenter/editing.html#cad-standards-standards-checkstandards--standards-and--checkstandards";

        /// <summary>Opens a page in the browser, from the site or from the copy installed beside the exe, as <see cref="HelpSite"/> decides.</summary>
        /// <param name="url">The address.</param>
        internal static void Open(string url) => HelpSite.Current.Open(url);
    }
}
