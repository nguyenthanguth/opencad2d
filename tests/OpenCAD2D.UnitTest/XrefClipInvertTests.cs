using System;
using System.Collections.Generic;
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
    /// A clip turned inside out on an external reference shows what lies outside the boundary however far it goes: the block of
    /// an xref holds nothing in the host, so the box the slit is drawn to is that of the drawing referenced. XCLIP New with
    /// Invert clip and the arrow of the clip's grip drew it round the boundary alone, and a circle 1 m away was hidden.
    /// </summary>
    public sealed class XrefClipInvertTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gh-xci-" + Guid.NewGuid().ToString("N"));

        public XrefClipInvertTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException) { }
        }

        /// <summary>A drawing of a line from (0, 0) to (10, 10) and a circle of radius 5 about (1000, 800), with the base point given.</summary>
        private string Far(string name, GeoPoint3 basePoint)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Insbase = basePoint;
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)));
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(1000, 800, 0), GeoVector3.ZAxis, 5));
            string path = Path.Combine(_folder, name);
            database.Save(path);
            return path;
        }

        /// <summary>A drawing that attaches another at a point, itself with nothing else.</summary>
        private string Nesting(string name, string inner, GeoPoint2 at)
        {
            string path = Path.Combine(_folder, name);
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), path);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", inner, at, "1", "1", "0");
            document.SaveAs(path);
            return path;
        }

        private CadCommandSession Host(
            string attached,
            GeoPoint2 at,
            string scale,
            out CadDocument document,
            out string handle
        )
        {
            document = CadDocument.From(CadTemplate.CreateMetric(), Path.Combine(_folder, "host.dwg"));
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            Run(session, "-XREF", "A", attached, at, scale, scale, "0");
            handle = document.ModelSpace.Block.OfType<DxfBlockReference>().Single().Handle;
            return session;
        }

        private static DxfSpatialFilter FilterOf(CadDocument document, string handle) =>
            ((DxfBlockReference)document.FindEntity(handle)).SpatialFilter;

        /// <summary>The inverted boundary reaches round the circle, whose far side is (x, y) in the world.</summary>
        private static void AssertReaches(CadDocument document, string handle, double x, double y)
        {
            DxfSpatialFilter filter = FilterOf(document, handle);
            // The ring of a clip turned inside out: the polygon, its slit and the box round what is held.
            Assert.True(filter.Points.Count > 4);
            Assert.True(filter.Points.Max(p => p.X) >= x, "reaches x " + filter.Points.Max(p => p.X) + " of " + x);
            Assert.True(filter.Points.Max(p => p.Y) >= y, "reaches y " + filter.Points.Max(p => p.Y) + " of " + y);
        }

        public static IEnumerable<object[]> Placed() =>
            new[]
            {
                // nested, scale of the reference, base point x of the drawing that holds the circle
                new object[] { false, "1", 0.0 },
                new object[] { false, "2", 0.0 },
                new object[] { false, "1", -300.0 },
                new object[] { true, "1", 0.0 },
                new object[] { true, "2", 0.0 },
            };

        private CadCommandSession Placed(
            bool nested,
            string scale,
            double basePoint,
            out CadDocument document,
            out string handle,
            out double x,
            out double y
        )
        {
            string far = Far("far.dwg", new GeoPoint3(basePoint, 0, 0));
            double s = double.Parse(scale, System.Globalization.CultureInfo.InvariantCulture);
            string attached = far;
            double shift = 0;

            if (nested)
            {
                attached = Nesting("middle.dwg", far, P(20, 0));
                shift = 20;
            }

            // The circle's far side in the world: the reference at (100, 50), the base point of the drawing on it.
            x = 100 + s * (shift + 1005 - basePoint);
            y = 50 + s * 805;
            return Host(attached, P(100, 50), scale, out document, out handle);
        }

        [Theory]
        [MemberData(nameof(Placed))]
        public void XclipNewInvert_ReachesRoundWhatTheReferencedDrawingHolds(
            bool nested,
            string scale,
            double basePoint
        )
        {
            CadCommandSession session = Placed(
                nested,
                scale,
                basePoint,
                out CadDocument document,
                out string handle,
                out double x,
                out double y
            );
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));

            AssertReaches(document, handle, x, y);
        }

        [Theory]
        [MemberData(nameof(Placed))]
        public void TheArrowOfTheClip_ReachesRoundWhatTheReferencedDrawingHolds(
            bool nested,
            string scale,
            double basePoint
        )
        {
            CadCommandSession session = Placed(
                nested,
                scale,
                basePoint,
                out CadDocument document,
                out string handle,
                out double x,
                out double y
            );
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "R", P(90, 40), P(140, 90));
            int arrow = CadGrips
                .Of(document.FindEntity(handle))
                .ToList()
                .FindIndex(g => g.Kind == CadGripKind.ClipFlip);
            Assert.True(arrow >= 0);

            CadEditResult clicked = CadGrips.ClickClipFlip(document, handle, arrow);

            Assert.True(clicked.Succeeded, clicked.Message);
            AssertReaches(document, handle, x, y);
        }

        [Fact]
        public void TheBoxRoundAnXref_IsAutoCadsOfTheSameDrawings()
        {
            // AutoCAD 2021, the same far drawing attached at (100, 50), XCLIP Invert, the rectangle (90, 40) to (140, 90): the
            // box of its keyhole is (49.75, 9.75) to (1155.25, 895.25), what the two objects fill and a twentieth round it.
            CadCommandSession session = Placed(
                false,
                "1",
                0,
                out CadDocument document,
                out string handle,
                out _,
                out _
            );
            Run(session, "XCLIP", new[] { handle }, Enter, "N", "I", "R", P(90, 40), P(140, 90));

            DxfSpatialFilter filter = FilterOf(document, handle);
            Assert.Equal(49.75, filter.Points.Min(p => p.X), 6);
            Assert.Equal(9.75, filter.Points.Min(p => p.Y), 6);
            Assert.Equal(1155.25, filter.Points.Max(p => p.X), 6);
            Assert.Equal(895.25, filter.Points.Max(p => p.Y), 6);
        }
    }
}
