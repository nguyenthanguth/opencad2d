using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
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
                .Select(name => name + ".ttf"),
            StringComparer.OrdinalIgnoreCase
        );

        [ModuleInitializer]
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
            MethodInfo listing = typeof(DxfDatabase)
                .Assembly.GetType("GeometryHelper.Dxf.DxfFonts", true)
                .GetMethod("FilesOf", BindingFlags.NonPublic | BindingFlags.Static);
            MethodInfo without = typeof(AutoCadFontsHidden).GetMethod(
                nameof(FilesWithout),
                BindingFlags.NonPublic | BindingFlags.Static
            );
            Detour(listing, without);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static IEnumerable<string> FilesWithout(string folder)
        {
            string full = Path.GetFullPath(folder);
            return Directory.Exists(full)
                ? Directory
                    .GetFiles(full)
                    .Where(p => !Files.Contains(Path.GetFileName(p)))
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : new string[0];
        }

        // A jump written over the first bytes of the method's code, x64.
        private static void Detour(MethodInfo from, MethodInfo to)
        {
            if (IntPtr.Size != 8)
            {
                throw new PlatformNotSupportedException("AutoCAD's fonts are hidden in a 64 bit test run.");
            }

            RuntimeHelpers.PrepareMethod(from.MethodHandle);
            RuntimeHelpers.PrepareMethod(to.MethodHandle);
            IntPtr at = from.MethodHandle.GetFunctionPointer();

            // A stub that jumps on to the code is followed to it.
            while (Marshal.ReadByte(at) == 0xE9)
            {
                at = new IntPtr(at.ToInt64() + 5 + Marshal.ReadInt32(at, 1));
            }

            byte[] jump = { 0x48, 0xB8, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xE0 };
            BitConverter.GetBytes(to.MethodHandle.GetFunctionPointer().ToInt64()).CopyTo(jump, 2);

            if (!VirtualProtect(at, new IntPtr(jump.Length), 0x40, out uint kept))
            {
                throw new InvalidOperationException("The library's code cannot be written.");
            }

            Marshal.Copy(jump, 0, at, jump.Length);
            VirtualProtect(at, new IntPtr(jump.Length), kept, out _);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool VirtualProtect(IntPtr address, IntPtr size, uint protection, out uint old);
    }
}
