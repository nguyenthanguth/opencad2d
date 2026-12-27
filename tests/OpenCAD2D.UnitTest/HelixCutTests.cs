using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A HELIX cut, turned round and joined as AutoCAD 2021's console does it, and a helix and a spline of a tilted block:
    /// the helix is the one of <see cref="HelixTests"/>, about (0, 0) with a base radius of 30, a top radius of 10, 3 turns
    /// and a height of 40 (flat: a height of nought).
    /// </summary>
    public class HelixCutTests
    {
        private static DxfHelix Standard(double height, double turns = 3.0, double top = 10.0) =>
            new DxfHelix(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(30, 0, 0),
                new GeoVector3(0, 0, 1),
                top,
                turns,
                height / turns
            );

        // The helix in a drawing, and, where asked, a line from its end to (20, 5) at the same height.
        private static CadCommandSession Made(
            out CadDocument document,
            out DxfHelix helix,
            DxfHelix given,
            bool line = false
        )
        {
            document = Blank();
            helix = given;
            document.Database.ModelSpace.AppendEntity(helix);

            if (line)
            {
                GeoPoint3 end = helix.EndPoint;
                document.Database.ModelSpace.AppendEntity(new DxfLine(end, new GeoPoint3(20, 5, end.Z)));
            }

            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.SnapAperture = 1.0;
            Run(session, "ZOOM", "C", "0,0", "80");
            Run(
                session,
                "(progn (vl-load-com) (setq h (handent \""
                    + helix.Handle
                    + "\")) (setvar \"OSMODE\" 0) (setvar \"TRIMEXTENDMODE\" 0) (setvar \"PROJMODE\" 1) (princ))"
            );
            return session;
        }

        private static List<DxfHelix> Helices(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfHelix>().OrderBy(h => h.Turns).ToList();

        [Theory]
        [InlineData(40.0)]
        [InlineData(0.0)]
        public void BrokenAtAPointOfThePlanItIsTwoHelices(double height)
        {
            CadCommandSession session = Made(out CadDocument document, out DxfHelix helix, Standard(height));
            string handle = helix.Handle;

            // Half a turn in, where the radius is 26.667: seen from above, whatever the height there.
            Run(session, "(command \"_.BREAKATPOINT\" h \"-26.6667,0\")");

            List<DxfHelix> pieces = Helices(document);
            Assert.Equal(2, pieces.Count);
            Assert.Equal(0.5, pieces[0].Turns, 2);
            Assert.Equal(2.5, pieces[1].Turns, 2);
            Assert.Equal(26.667, pieces[0].TopRadius, 1);
            Assert.Equal(height / 6.0, pieces[1].AxisBasePoint.Z, 1);
            Assert.Contains(pieces, p => p.Handle == handle);
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(3.0, Assert.Single(Helices(document)).Turns, 9);
            Run(session, "REDO");
            Assert.Equal(2, Helices(document).Count);
        }

        [Fact]
        public void BrokenBetweenTwoPointsTheMiddleGoes()
        {
            CadCommandSession session = Made(out CadDocument document, out _, Standard(40.0));

            // From half a turn to one turn and a half.
            Run(session, "(command \"_.BREAK\" (list h '(-26.6667 0.0 0.0)) '(-20.0 0.0 0.0))");

            List<DxfHelix> pieces = Helices(document);
            Assert.Equal(2, pieces.Count);
            Assert.Equal(0.5, pieces[0].Turns, 2);
            Assert.Equal(1.5, pieces[1].Turns, 2);
        }

        [Fact]
        public void ARaisedOneIsTrimmedWhereAnEdgeCrossesItSeenFromAbove()
        {
            CadCommandSession session = Made(out CadDocument document, out _, Standard(40.0));
            Run(session, "(progn (command \"_.LINE\" \"-35,0\" \"-25,0\" \"\") (setq m (entlast)) (princ))");

            // The edge crosses at (-26.667, 0), half a turn in, far below the helix there: the start of it goes.
            Run(session, "(command \"_.TRIM\" m \"\" (list h '(30.0 0.0 0.0)) \"\")");

            DxfHelix kept = Assert.Single(Helices(document));
            Assert.Equal(2.5, kept.Turns, 2);
            Assert.Equal(6.667, kept.AxisBasePoint.Z, 1);
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(3.0, Assert.Single(Helices(document)).Turns, 9);
        }

        [Theory]
        [InlineData(40.0)]
        [InlineData(0.0)]
        public void ReversedItStartsWhereItEnded(double height)
        {
            CadCommandSession session = Made(out CadDocument document, out DxfHelix helix, Standard(height));

            Run(session, "(command \"_.REVERSE\" h \"\")");

            DxfHelix turned = Assert.Single(Helices(document));
            Assert.Equal(helix.Handle, turned.Handle);
            Near(new GeoPoint3(0, 0, height), turned.AxisBasePoint, 1E-9);
            Near(new GeoPoint3(10, 0, height), turned.StartPoint, 1E-9);
            Assert.Equal(-1.0, turned.AxisVector.Z, 9);
            Assert.Equal(10.0, turned.BaseRadius, 9);
            Assert.Equal(30.0, turned.TopRadius, 9);
            AssertReopens(document);
            Run(session, "U");
            Assert.Equal(30.0, Assert.Single(Helices(document)).BaseRadius, 9);
        }

        [Theory]
        [InlineData("(command \"_.JOIN\" h \"\" m \"\")", "SPLINE")]
        [InlineData("(command \"_.JOIN\" m \"\" h \"\")", "HELIX,LINE")]
        public void APickedHelixAndALineAreANewSpline(string command, string left)
        {
            CadCommandSession session = Made(out CadDocument document, out _, Standard(40.0), line: true);
            Run(session, "(progn (setq m (entlast)) (princ))");

            Run(session, command);

            Assert.Equal(left, string.Join(",", Kinds(document)));
            Run(session, "U");
            Assert.Equal("HELIX,LINE", string.Join(",", Kinds(document)));
        }

        [Fact]
        public void PickedAtOnceAHelixAndALineAreASpline()
        {
            CadCommandSession session = Made(out CadDocument document, out _, Standard(40.0), line: true);

            Run(session, "JOIN", "_C", "-50,-50", "50,50", Enter);

            Assert.Equal("SPLINE", string.Join(",", Kinds(document)));
            Assert.Contains("2 objects joined into 1 spline", session.History);
            Assert.Equal(20.0, Assert.IsType<DxfSpline>(document.Database.ModelSpace.Single()).EndPoint.X, 6);
            AssertReopens(document);
        }

        private static IEnumerable<string> Kinds(CadDocument document) =>
            document
                .Database.ModelSpace.Select(e => e.GetType().Name.Substring(3).ToUpperInvariant())
                .OrderBy(t => t, StringComparer.Ordinal);

        [Theory]
        [InlineData("Turns", "0", "Turns")]
        [InlineData("Height", "0", "Turn Height")]
        public void AValueThatWouldLeaveNoTurnsIsRefusedWithItsReason(string row, string value, string constrain)
        {
            Made(out CadDocument document, out DxfHelix helix, Standard(40.0));
            string[] handles = { helix.Handle };
            Assert.True(CadPropertyEditor.Set(document, handles, "Constrain", constrain).Succeeded);

            CadEditResult result = CadPropertyEditor.Set(document, handles, row, value);

            Assert.False(result.Succeeded);
            Assert.Contains("AutoCAD cannot open the DWG it saves of a helix of no turns.", result.Message);
            Assert.Equal(3.0, Assert.Single(Helices(document)).Turns, 9);
        }

        // A block of a raised helix and a spline of points at four heights, tilted, turned and, for some, mirrored or
        // scaled unevenly.
        private static DxfBlockReference Tilted(CadDocument document, double scaleX, double scaleY)
        {
            var block = new DxfBlockTableRecord { Name = "TILTED" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(Standard(40.0, 1.3));
            block.AppendEntity(
                new DxfSpline(
                    3,
                    false,
                    false,
                    false,
                    new[]
                    {
                        new GeoPoint3(-40, -20, 0),
                        new GeoPoint3(-30, 10, 25),
                        new GeoPoint3(-10, -10, -15),
                        new GeoPoint3(0, 20, 30),
                    },
                    new double[] { 0, 0, 0, 0, 1, 1, 1, 1 },
                    new double[] { 1, 1, 1, 1 },
                    1E-9,
                    1E-9
                )
            );
            var insert = new DxfBlockReference(new GeoPoint3(5, 7, 3), block)
            {
                Normal = new GeoVector3(0.2, 0.3, 0.9327379053088815),
                Rotation = 0.4,
                ScaleFactors = new GeoVector3(scaleX, scaleY, 1),
            };
            document.Database.ModelSpace.AppendEntity(insert);
            return insert;
        }

        private static IEnumerable<GeoPoint3> Ends(DxfBlockReference insert) =>
            insert
                .BlockTableRecord.Cast<DxfCurve>()
                .SelectMany(c => new[] { c.StartPoint, c.EndPoint })
                .Select(insert.BlockTransform.Transform);

        [Theory]
        [InlineData(1.0, 1.0)]
        [InlineData(-1.0, 1.0)]
        [InlineData(1.0, 2.0)]
        public void EndInATiltedBlockGivesTheEndsWhereTheBlockPutsThem(double scaleX, double scaleY)
        {
            CadDocument document = Blank();
            DxfBlockReference insert = Tilted(document, scaleX, scaleY);
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            session.SnapAperture = 1.0;
            Run(session, "(progn (vl-load-com) (setvar \"OSMODE\" 0) (princ))");

            foreach (GeoPoint3 end in Ends(insert))
            {
                string at = end.X.ToString("R", CultureInfo.InvariantCulture);
                string up = end.Y.ToString("R", CultureInfo.InvariantCulture);
                Run(session, "ZOOM", "C", at + "," + up, "60");
                string said = Run(session, "(osnap (list " + at + " " + up + ") \"_end\")").History.Last().Trim();

                Assert.NotEqual("nil", said);
                double[] got = said.Trim('(', ')')
                    .Split(' ')
                    .Select(p => double.Parse(p, CultureInfo.InvariantCulture))
                    .ToArray();
                Near(end, new GeoPoint3(got[0], got[1], got[2]), 2E-2);
            }
        }

        [Fact]
        public void GripsInATiltedBlockStandOnTheCurves()
        {
            CadDocument document = Blank();
            DxfBlockReference insert = Tilted(document, 1.0, 1.0);
            document.GripBlock = true;

            IReadOnlyList<CadGrip> grips = CadGrips.Shown(document, insert);

            foreach (GeoPoint3 end in Ends(insert))
            {
                Assert.Contains(grips, g => (g.Point - new GeoPoint2(end.X, end.Y)).Length <= 1E-6);
            }
        }
    }
}
