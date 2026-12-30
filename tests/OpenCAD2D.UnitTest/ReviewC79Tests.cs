using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the review of C79 found. A clip goes with every copy AutoCAD 2021 gives one: INSERT with explode, an associative
    /// array, its explode and a copy of the array, and an xref bound by insert.
    /// </summary>
    public sealed class ReviewC79Tests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-rc79-" + Guid.NewGuid().ToString("N"));

        public ReviewC79Tests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();

            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        // The square 1000 by 800 as block B, one insert clipped plain and one turned inside out; their handles.
        private static CadCommandSession Clipped(out CadDocument document, out string[] inserts)
        {
            document = CadDocument.From(CadTemplate.CreateMetric());
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "LINE", P(0, 0), P(1000, 0), P(1000, 800), P(0, 800), "C");
            string[] lines = document.ModelSpace.Block.Select(e => e.Handle).ToArray();
            Run(session, "-BLOCK", "B", P(0, 0), lines, Enter);
            Run(session, "-INSERT", "B", P(100, 50), "1", "1", "0");
            string plain = Last(document);
            Run(session, "XCLIP", new[] { plain }, Enter, "N", "R", P(300, 200), P(600, 500));
            Run(session, "-INSERT", "B", P(2000, 50), "1", "1", "0");
            string inverted = Last(document);
            Run(session, "XCLIP", new[] { inverted }, Enter, "N", "I", "R", P(2200, 200), P(2500, 500));
            inserts = new[] { plain, inverted };
            return session;
        }

        private static string Last(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfBlockReference>().Last(r => !r.IsErased).Handle;

        // The clips of the live references to B in the model space: how many are plain, turned inside out, and none.
        private static (int Plain, int Inverted, int None) Clips(DxfBlockTableRecord block)
        {
            DxfSpatialFilter[] filters = block
                .OfType<DxfBlockReference>()
                .Where(r => !r.IsErased && r.Name.EndsWith("B", StringComparison.Ordinal))
                .Select(r => r.SpatialFilter)
                .ToArray();
            return (
                filters.Count(f => f?.IsInverted == false),
                filters.Count(f => f?.IsInverted == true),
                filters.Count(f => f == null)
            );
        }

        // The drawing undone and redone over the last steps, and saved: the clips stay as they are.
        private void Survives(CadDocument document, int steps, (int, int, int) expected)
        {
            for (int i = 0; i < steps; i++)
            {
                Assert.True(document.Undo());
            }

            for (int i = 0; i < steps; i++)
            {
                Assert.True(document.Redo());
            }

            Assert.Equal(expected, Clips(document.ModelSpace.Block));
            string path = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".dxf");
            document.Database.Save(path);
            Assert.Equal(expected, Clips(DxfDatabase.Open(path).ModelSpace));
        }

        [Fact]
        public void InsertWithExplode_KeepsTheClipsOfTheInsertsTheBlockHolds()
        {
            CadCommandSession session = Clipped(out CadDocument document, out string[] inserts);
            Run(session, "-BLOCK", "OUTER", P(0, 0), inserts, Enter);

            Run(session, "-INSERT", "*OUTER", P(0, 5000), "2", "90");

            Assert.Equal((1, 1, 0), Clips(document.ModelSpace.Block));
            Survives(document, 1, (1, 1, 0));
        }

        [Fact]
        public void AnAssociativeArray_ItsCopyAndItsExplode_KeepTheClips()
        {
            CadCommandSession session = Clipped(out CadDocument document, out string[] inserts);

            Run(session, "ARRAYRECT", inserts, Enter, Enter);
            string array = Last(document);
            Run(session, "COPY", new[] { array }, Enter, P(0, 0), P(0, 50000), Enter);
            string copy = Last(document);
            Run(session, "EXPLODE", new[] { array }, Enter);

            (int plain, int inverted, int none) = Clips(document.ModelSpace.Block);
            Assert.Equal((plain, 0), (inverted, none));
            Assert.True(plain > 1);
            Survives(document, 2, (plain, inverted, none));

            Run(session, "EXPLODE", new[] { copy }, Enter);
            Assert.Equal((plain * 2, plain * 2, 0), Clips(document.ModelSpace.Block));
        }

        [Fact]
        public void BurstingAnArray_KeepsTheClips()
        {
            CadCommandSession session = Clipped(out CadDocument document, out string[] inserts);
            Run(session, "ARRAYRECT", inserts, Enter, Enter);

            Run(session, "BURST", new[] { Last(document) }, Enter);

            (int plain, int inverted, int none) = Clips(document.ModelSpace.Block);
            Assert.Equal((plain, 0), (inverted, none));
            Assert.True(plain > 1);
        }

        [Fact]
        public void AnXrefBoundByInsert_KeepsTheClips()
        {
            Clipped(out CadDocument far, out _);
            string path = Path.Combine(_folder, "far.dwg");
            far.Database.Save(path);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", path, P(0, 0), "1", "1", "0");
            Run(session, "BINDTYPE", "1");

            Run(session, "-XREF", "B", "far");

            Assert.Equal((1, 1, 0), Clips(document.Database.BlockTable["far"]));
        }

        // The ring of a clip turned inside out goes round what the drawing referenced holds now: worked out once, and again
        // when that drawing, or one it references itself, is reloaded.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheRingOfAnXref_FollowsAReload(bool nested)
        {
            string deep = Path.Combine(_folder, "deep.dwg");
            string far = Path.Combine(_folder, "far.dwg");
            SaveCircle(deep, 1000);

            if (nested)
            {
                CadDocument middle = CadDocument.From(CadTemplate.CreateMetric(), far);
                Run(Session(middle), "-XREF", "A", deep, P(0, 0), "1", "1", "0");
                middle.Database.Save(far);
            }
            else
            {
                SaveCircle(far, 1000);
            }

            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", far, P(0, 0), "1", "1", "0");
            string handle = Last(document);
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));
            var reference = (DxfBlockReference)document.FindEntity(handle);
            double Reach() => CadSpatialClips.ShownOutline(document, reference, reference.SpatialFilter).Max(p => p.X);
            Assert.InRange(Reach(), 1000, 2000);
            Assert.InRange(Reach(), 1000, 2000);

            SaveCircle(nested ? deep : far, 90000);
            Run(session, "-XREF", "R", nested ? "deep" : "far");
            reference = (DxfBlockReference)document.FindEntity(handle);

            Assert.InRange(Reach(), 90000, 110000);

            Run(session, "-XREF", "U", "far");
            reference = (DxfBlockReference)document.FindEntity(handle);
            Assert.True(Reach() < 90000);
        }

        private static void SaveCircle(string path, double x)
        {
            DxfDatabase held = CadTemplate.CreateMetric();
            held.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(x, 800, 0), GeoVector3.ZAxis, 5));
            held.Save(path);
        }
    }
}
