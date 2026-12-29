using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeometryHelper.Dxf;

// A suite that has no ModuleInitializerAttribute (the .NET Framework build of the plugins), or sees two (the .NET 8 build of
// the viewer, the runtime's and the core library's, CS0433): its own stands before both.
#if NEEDS_MODULE_INITIALIZER
namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Method, Inherited = false)]
    internal sealed class ModuleInitializerAttribute : Attribute { }
}
#endif

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Runs the tests as a machine with no AutoCAD and no fonts of the user's own does, as the hosted machine of CI, where the
    /// environment variable <c>OC_TESTS_HIDE_ACAD_FONTS</c> is 1. Hidden are the TrueType fonts AutoCAD puts into the Fonts
    /// folder of Windows (txt_____.ttf, romans__.ttf and the others) and everything in the user's own fonts folder: from the
    /// core library, which would measure the Standard style's "txt" in them; from the app's list of the machine's fonts, by
    /// which a text of no fonts set is measured ("side text" 10 high is 55 wide in Arial, 83 in AutoCAD's txt); and from the
    /// canvases, which would draw by their family names. A switch of the tests alone, put in by reflection in the test process
    /// only.
    /// </summary>
    internal static class AutoCadFontsHidden
    {
        /// <summary>Gets whether this run hides AutoCAD's fonts.</summary>
        internal static bool On { get; } = Environment.GetEnvironmentVariable("OC_TESTS_HIDE_ACAD_FONTS") == "1";

        private static readonly HashSet<string> Files = new HashSet<string>(
            (
                "txt_____ monotxt_ simplex_ complex_ romans__ romanc__ romand__ romant__ italic__ italicc_ italict_ "
                + "gothice_ gothicg_ gothici_ greekc__ greeks__ scriptc_ scripts_ syastro_ symap___ symath__ symeteo_ "
                + "symusic_ isocp___ isocp2__ isocp3__ isocpeui isocpeur isocteur isocteui isoct___ isoct2__ isoct3__ "
                + "eurr____ eurro___ panroman romantic sanss___ sanssb__ sanssbo_ sansso__ technic_ compi dutch dutchb "
                + "dutchbi dutcheb dutchi stylu vinet swiss swissb swissbi swissbo swissc swisscb swisscbi swisscbo "
                + "swissci swissck swisscki swisscl swisscli swisse swisseb swissek swissel swissi swissk swisski swissko "
                + "swissl swissli aigdt___ amgdt___ amdt_symbols acaderef bgothl bgothm cityb___ counb___ gdt_____ monos "
                + "monosb monosbi monosi romab___ romai___"
            )
                .Split(' ')
                .Select(Bare),
            StringComparer.OrdinalIgnoreCase
        );

        // The Fonts folder of Windows and the user's own.
        private static readonly string Machine = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
        private static readonly string User = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "Windows",
            "Fonts"
        );

        // The name without what AutoCAD fills it up with: txt_____.ttf in the folder of Windows is txt____.ttf elsewhere.
        private static string Bare(string file) => Path.GetFileNameWithoutExtension(file).TrimEnd('_');

        private static bool IsHidden(string path)
        {
            string folder = Path.GetDirectoryName(path);
            return string.Equals(folder, User, StringComparison.OrdinalIgnoreCase)
                || (string.Equals(folder, Machine, StringComparison.OrdinalIgnoreCase) && Files.Contains(Bare(path)));
        }

#if !NO_MODULE_INITIALIZER // The suite of OpenCAD2D.Mgd sees two of that name (CS0433) and calls Register from its collection.
#pragma warning disable CS0436 // Its own attribute, where the suite declares one above.
        [ModuleInitializer]
#pragma warning restore CS0436
#endif
        internal static void Register()
        {
            if (!On)
            {
                return;
            }

            // As TestHandlerOwner: an AppDomain of a test's own, with another base folder, cannot find the libraries there.
            try
            {
                Hide();
            }
            catch (FileNotFoundException) { }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Hide()
        {
            Assembly library = typeof(DxfDatabase).Assembly;
            Wrap(library.GetType("GeometryHelper.Dxf.DxfFonts", true));
            Wrap(typeof(CadTrueTypeFonts));

            // The families of the hidden files that no file left has, by which a canvas would still find them.
            var families = new Lazy<HashSet<string>>(() =>
            {
                HashSet<string> hidden = FamiliesOf(library, IsHidden);
                hidden.ExceptWith(FamiliesOf(library, path => !IsHidden(path)));
                return hidden;
            });
            Func<string, bool> unlisted = family => families.Value.Contains(family.Trim());
            Static(typeof(CadTrueTypeFonts), "Unlisted").SetValue(null, unlisted);
        }

        private static FieldInfo Static(Type type, string name) =>
            type.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new MissingFieldException(type.FullName, name);

        // Puts aside what lists a folder's files for one that leaves the hidden ones out.
        private static void Wrap(Type type)
        {
            FieldInfo listing = Static(type, "Listing");
            var all = (Func<string, IEnumerable<string>>)listing.GetValue(null);
            Func<string, IEnumerable<string>> without = folder => all(folder).Where(p => !IsHidden(p)).ToArray();
            listing.SetValue(null, without);
        }

        // Every name, in every language, of the faces of the files of the two folders that are asked for.
        private static HashSet<string> FamiliesOf(Assembly library, Func<string, bool> asked)
        {
            MethodInfo read = library
                .GetType("GeometryHelper.Dxf.DxfTrueTypeFont", true)
                .GetMethod("ReadNames", BindingFlags.NonPublic | BindingFlags.Static);
            var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (
                string path in new[] { Machine, User }
                    .Where(Directory.Exists)
                    .SelectMany(Directory.GetFiles)
                    .Where(asked)
            )
            {
                string extension = Path.GetExtension(path).ToLowerInvariant();

                if (extension != ".ttf" && extension != ".ttc" && extension != ".otf")
                {
                    continue;
                }

                foreach (object face in (IEnumerable)read.Invoke(null, new object[] { path }))
                {
                    if (face.GetType().GetField("Item1").GetValue(face) is string[] names)
                    {
                        found.UnionWith(names);
                    }
                }
            }

            return found;
        }
    }
}
