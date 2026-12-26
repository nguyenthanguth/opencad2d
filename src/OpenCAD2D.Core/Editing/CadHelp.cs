using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace OpenCAD2D
{
    /// <summary>
    /// The guide of OpenCAD2D on the documentation site, and the page of it that tells about each command: HELP and F1 open the
    /// page of the command running, or the list of the commands where none is known. The pages are the file
    /// <c>help-pages.txt</c>, built into this assembly, a line for each command with the page and the heading of the guides in
    /// <c>docs/presenter</c> that tell about it (<c>PUBLISH plot.html#publish-and--publish</c>); a command no heading of the
    /// guides names is given the table of the commands in editing.md (<c>LINE editing.html#the-commands</c>), and a few whose
    /// page no heading names are given it by the test (<c>OPEN app.html#opening-a-drawing</c>). A test runs the
    /// same rules over the guides, so that a heading renamed there fails it with the file that replaces this one.
    /// </summary>
    internal static class CadHelp
    {
        /// <summary>The folder of the guides of the presenter on the documentation site.</summary>
        internal const string Guide = "https://nguyenthanguth.github.io/opencad2d/guides/presenter/";

        /// <summary>
        /// The list of the commands in the user's guide: the address HELP opens with no command running, and where no page
        /// tells about the one that is. The <c>index.html</c> of the guides is the page of the packages, for developers, and
        /// HELP does not open it.
        /// </summary>
        internal const string Index = Guide + "editing.html#the-commands";

        private static Dictionary<string, string> _pages;

        /// <summary>Gets the page of each command, as <c>plot.html#publish-and--publish</c>, by the command's name in capitals.</summary>
        internal static IReadOnlyDictionary<string, string> Pages
        {
            get
            {
                if (_pages == null)
                {
                    var pages = new Dictionary<string, string>(StringComparer.Ordinal);

                    using (
                        Stream stream = typeof(CadHelp)
                            .GetTypeInfo()
                            .Assembly.GetManifestResourceStream("OpenCAD2D.help-pages.txt")
                    )
                    using (var reader = new StreamReader(stream))
                    {
                        string line;

                        while ((line = reader.ReadLine()) != null)
                        {
                            int space = line.IndexOf(' ');

                            if (space > 0)
                            {
                                pages[line.Substring(0, space)] = line.Substring(space + 1);
                            }
                        }
                    }

                    _pages = pages;
                }

                return _pages;
            }
        }

        /// <summary>The address of the guide's page on a command.</summary>
        /// <param name="command">The name of the command, in either case; null for none.</param>
        /// <returns>The page and heading that tell about it, or <see cref="Index"/> where the guide has none.</returns>
        internal static string AddressFor(string command) =>
            command != null && Pages.TryGetValue(command.ToUpperInvariant(), out string page) ? Guide + page : Index;
    }
}
