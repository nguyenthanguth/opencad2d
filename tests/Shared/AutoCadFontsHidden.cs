using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Runs the tests as a machine with no AutoCAD does, where the environment variable <c>OC_TESTS_HIDE_ACAD_FONTS</c> is 1:
    /// the TrueType copies of its SHX fonts that AutoCAD puts into the Fonts folder of Windows (txt_____.ttf, romans__.ttf and
    /// the others) are not listed to the core library, which would measure the Standard style's "txt" in them, and the tests
    /// that want AutoCAD's own fonts find none. The hosted machine of CI has neither. A switch of the tests alone: the listing of
    /// a folder's files in GeometryHelper is put aside for one that leaves those files out, in the test process only.
    /// </summary>
    internal static class AutoCadFontsHidden
    {
        /// <summary>Gets whether this run hides AutoCAD's fonts.</summary>
        internal static bool On { get; } = Environment.GetEnvironmentVariable("OC_TESTS_HIDE_ACAD_FONTS") == "1";

        private static readonly HashSet<string> Files = new HashSet<string>(
            (
                "txt_____ monotxt_ simplex_ complex_ romans__ romanc__ romand__ romant__ italic__ italicc_ italict_ "
                + "gothice_ gothicg_ gothici_ greekc__ greeks__ scriptc_ scripts_ syastro_ symap___ symath__ symeteo_ "
                + "symusic_ isocp___ isocp2__ isocp3__ isocpeui isocpeur isocteur eurr____ eurro___ panroman romantic "
                + "sanss___ sanssb__ sanssbo_ sansso__ technic_ compi dutch dutchb dutchbi dutcheb dutchi stylu vinet "
                + "swiss swissb swissbi swissbo swissc swisscb swisscbi swisscbo swissci swissck swisscki swisscl swisscli "
                + "swisse swisseb swissek swissel swissi swissk swisski swissko swissl swissli"
            )
                .Split(' ')
                .Select(Bare),
            StringComparer.OrdinalIgnoreCase
        );

        // The name without what AutoCAD fills it up with: txt_____.ttf in the folder of Windows is txt____.ttf in the user's own.
        private static string Bare(string file) => Path.GetFileNameWithoutExtension(file).TrimEnd('_');

#if !NO_MODULE_INITIALIZER // The suite of OpenCAD2D.Mgd sees two of that name (CS0433) and calls Register from its collection.
        [ModuleInitializer]
#endif
        internal static void Register()
        {
            if (!On)
            {
                return;
            }

            // As TestHandlerOwner: an AppDomain of a test's own, with another base folder, cannot find the library there.
            try
            {
                Hide();
            }
            catch (FileNotFoundException) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hide()
        {
            FieldInfo listing = typeof(DxfDatabase)
                .Assembly.GetType("GeometryHelper.Dxf.DxfFonts", true)
                .GetField("Listing", BindingFlags.NonPublic | BindingFlags.Static);
            var all = (Func<string, IEnumerable<string>>)listing.GetValue(null);
            Func<string, IEnumerable<string>> without = folder =>
                all(folder).Where(p => !Files.Contains(Bare(p))).ToArray();
            listing.SetValue(null, without);
        }
    }
}
