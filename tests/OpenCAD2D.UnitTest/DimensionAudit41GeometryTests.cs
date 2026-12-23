using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for fix3-audit41 dimension geometry findings (rows 1, 2, 3 and 5):
    /// DIMTSZ/DIMDLE, DIMSD1/DIMSD2, DIMLTYPE/DIMLTEX1/DIMLTEX2, and DIMCLRD/DIMCLRE,
    /// matched entity by entity against AutoCAD 2021 headless accoreconsole output.
    /// </summary>
    public class DimensionAudit41GeometryTests
    {
        private static CadCommandSession AcadStandard(Action<DxfDatabase, DxfDimStyleTableRecord> configure = null)
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Standard"];
            style.Dimscale = 1.0;
            style.Dimasz = 0.18;
            style.Dimtxt = 0.18;
            style.Dimgap = 0.09;
            style.Dimexo = 0.0625;
            style.Dimexe = 0.18;
            style.Dimcen = 0.09;
            style.Dimdec = 4;
            style.Dimtad = 0;
            style.Dimtih = true;
            style.Dimtoh = true;
            style.Dimtofl = false;
            style.Dimatfit = 3;
            style.Dimclrd = DxfColor.ByBlock;
            style.Dimclre = DxfColor.ByBlock;
            style.Dimclrt = DxfColor.ByBlock;
            style.Dimlwd = DxfLineWeight.ByBlock;
            style.Dimlwe = DxfLineWeight.ByBlock;
            configure?.Invoke(document.Database, style);
            StandardCurrent(document.Database);
            return Session(document);
        }

        private static DxfDimension LastDim(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static string AddCircle(CadCommandSession session, double cx, double cy, double radius)
        {
            Run(session, "CIRCLE", P(cx, cy), radius.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return session.Document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;
        }

        private static string AddLine(CadCommandSession session, double x0, double y0, double x1, double y1)
        {
            Run(session, "LINE", P(x0, y0), P(x1, y1), "");
            return session.Document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;
        }

        private static void AssertClose(double expected, double actual, double tol = 0.01) =>
            Assert.InRange(actual, expected - tol, expected + tol);

        private static string AddArc(
            CadCommandSession session,
            double cx,
            double cy,
            double sx,
            double sy,
            double ex,
            double ey
        )
        {
            Run(session, "ARC", "C", P(cx, cy), P(sx, sy), P(ex, ey));
            return session.Document.ModelSpace.Block.Cast<DxfEntity>().Last().Handle;
        }

        [Fact]
        public void Row05_DimclrdOnClosedFilledArrowhead_AndDimclreDimlweOnCenterMarkAndLines()
        {
            CadCommandSession session = AcadStandard(
                (_, style) =>
                {
                    style.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                    style.Dimclre = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3);
                    style.Dimlwd = DxfLineWeight.LineWeight050;
                    style.Dimlwe = DxfLineWeight.LineWeight030;
                    style.Dimcen = -0.5;
                }
            );

            // 1. Linear: default closed-filled SOLID arrowheads get DIMCLRD (red = 1), without DIMLWD.
            Run(session, "DLI", P(0, 0), P(10, 0), P(5, 5));
            DxfDimension linear = Assert.IsType<DxfRotatedDimension>(LastDim(session));
            List<DxfSolid> linArrows = linear.DimBlock.OfType<DxfSolid>().ToList();
            Assert.Equal(2, linArrows.Count);
            Assert.All(linArrows, solid =>
            {
                Assert.Equal(1, solid.Color.ColorIndex);
                Assert.NotEqual(DxfLineWeight.LineWeight050, solid.LineWeight);
            });

            // 2. Angular: default closed-filled SOLID arrowheads get DIMCLRD (red = 1).
            string arcHandle = AddArc(session, 40, 40, 50, 40, 40, 50);
            Run(session, "DAN", new[] { arcHandle }, P(52, 52));
            DxfDimension angular = Assert.IsType<DxfPoint3AngularDimension>(LastDim(session));
            List<DxfSolid> angArrows = angular.DimBlock.OfType<DxfSolid>().ToList();
            Assert.Equal(2, angArrows.Count);
            Assert.All(angArrows, solid => Assert.Equal(1, solid.Color.ColorIndex));

            // 3. Radius outside with DIMCEN = -0.5: arrow gets DIMCLRD (1); all 6 center mark/line segments get DIMCLRE (3) & DIMLWE (30).
            string circleHandle = AddCircle(session, 0, 40, 10);
            Run(session, "DRA", new[] { circleHandle }, P(-14, 54));
            DxfDimension radius = Assert.IsType<DxfRadialDimension>(LastDim(session));
            DxfSolid radArrow = Assert.Single(radius.DimBlock.OfType<DxfSolid>());
            Assert.Equal(1, radArrow.Color.ColorIndex);

            List<DxfLine> radLines = radius.DimBlock.OfType<DxfLine>().ToList();
            List<DxfLine> centerLines = radLines.Where(l => l.Color.ColorIndex == 3).ToList();
            Assert.Equal(6, centerLines.Count);
            Assert.All(centerLines, l => Assert.Equal(DxfLineWeight.LineWeight030, l.LineWeight));

            List<DxfLine> dimLines = radLines.Where(l => l.Color.ColorIndex == 1).ToList();
            Assert.Equal(2, dimLines.Count);
            Assert.All(dimLines, l => Assert.Equal(DxfLineWeight.LineWeight050, l.LineWeight));

            // 4. Diameter outside: arrow gets DIMCLRD (1) and center mark/lines get DIMCLRE (3) & DIMLWE (30).
            Run(session, "DDI", new[] { circleHandle }, P(14, 54));
            DxfDimension diameter = Assert.IsType<DxfDiametricDimension>(LastDim(session));
            Assert.Equal(1, Assert.Single(diameter.DimBlock.OfType<DxfSolid>()).Color.ColorIndex);
            List<DxfLine> diaCenter = diameter.DimBlock.OfType<DxfLine>().Where(l => l.Color.ColorIndex == 3).ToList();
            Assert.Equal(6, diaCenter.Count);
            Assert.All(diaCenter, l => Assert.Equal(DxfLineWeight.LineWeight030, l.LineWeight));
        }

        private static DxfLinetypeTableRecord AddLinetype(DxfDatabase db, string name)
        {
            if (db.LinetypeTable.Has(name))
            {
                return db.LinetypeTable[name];
            }

            var lt = new DxfLinetypeTableRecord { Name = name, PatternLength = 0.75 };
            db.LinetypeTable.Add(lt);
            return lt;
        }

        [Fact]
        public void Row03_DimltypeDimltex1Dimltex2_AppliedAcrossAllDimensionBuilders()
        {
            CadCommandSession session = AcadStandard(
                (db, style) =>
                {
                    style.Dimltype = AddLinetype(db, "DASHED");
                    style.Dimltex1 = AddLinetype(db, "CENTER");
                    style.Dimltex2 = AddLinetype(db, "HIDDEN");
                    style.Dimgap = -0.09;
                    style.Dimcen = -0.5;
                }
            );

            // 1. Linear with text frame (DIMGAP < 0): ext1=CENTER, ext2=HIDDEN, dim lines=DASHED, frame & arrows unchanged.
            Run(session, "DLI", P(0, 0), P(10, 0), P(5, 5));
            DxfDimension linear = Assert.IsType<DxfRotatedDimension>(LastDim(session));
            List<DxfLine> linLines = linear.DimBlock.OfType<DxfLine>().ToList();
            Assert.Single(linLines, l => l.Linetype == "CENTER");
            Assert.Single(linLines, l => l.Linetype == "HIDDEN");
            Assert.Equal(2, linLines.Count(l => l.Linetype == "DASHED"));
            Assert.Equal(
                4,
                linLines.Count(l => l.Linetype != "DASHED" && l.Linetype != "CENTER" && l.Linetype != "HIDDEN")
            );
            Assert.All(linear.DimBlock.OfType<DxfSolid>(), s => Assert.NotEqual("DASHED", s.Linetype));

            Run(session, "SETVAR", "DIMGAP", "0.09");

            // 2. Angular 90°: ext1=CENTER, ext2=HIDDEN, dim arcs=DASHED, arrows unchanged.
            string a90 = AddArc(session, 40, 40, 50, 40, 40, 50);
            Run(session, "DAN", new[] { a90 }, P(66, 66));
            DxfDimension angular = Assert.IsType<DxfPoint3AngularDimension>(LastDim(session));
            Assert.Single(angular.DimBlock.OfType<DxfLine>(), l => l.Linetype == "CENTER");
            Assert.Single(angular.DimBlock.OfType<DxfLine>(), l => l.Linetype == "HIDDEN");
            Assert.Equal(2, angular.DimBlock.OfType<DxfArc>().Count(a => a.Linetype == "DASHED"));
            Assert.All(angular.DimBlock.OfType<DxfSolid>(), s => Assert.NotEqual("DASHED", s.Linetype));

            // 3. Arc length >= 90° (radial ext lines), < 90° (bisector ext lines), and 120° with leader.
            Run(session, "DIMARC", new[] { a90 }, P(68, 68));
            DxfDimension arc90 = Assert.IsType<DxfArcDimension>(LastDim(session));
            Assert.Single(arc90.DimBlock.OfType<DxfLine>(), l => l.Linetype == "CENTER");
            Assert.Single(arc90.DimBlock.OfType<DxfLine>(), l => l.Linetype == "HIDDEN");
            Assert.Equal(2, arc90.DimBlock.OfType<DxfArc>().Count(a => a.Linetype == "DASHED"));
            // Arc symbol stays default linetype (not DASHED).
            Assert.Single(arc90.DimBlock.OfType<DxfArc>(), a => a.Linetype != "DASHED");

            string a45 = AddArc(session, 40, 80, 50, 80, 47.0710678, 87.0710678);
            Run(session, "DIMARC", new[] { a45 }, P(54, 86));
            DxfDimension arc45 = Assert.IsType<DxfArcDimension>(LastDim(session));
            Assert.Single(arc45.DimBlock.OfType<DxfLine>(), l => l.Linetype == "CENTER");
            Assert.Single(arc45.DimBlock.OfType<DxfLine>(), l => l.Linetype == "HIDDEN");
            Assert.Equal(2, arc45.DimBlock.OfType<DxfArc>().Count(a => a.Linetype == "DASHED"));

            string a120 = AddArc(session, 80, 40, 90, 40, 75, 48.660254);
            Run(session, "DIMARC", new[] { a120 }, "L", P(80, 55));
            DxfDimension arc120 = Assert.IsType<DxfArcDimension>(LastDim(session));
            Assert.Single(arc120.DimBlock.OfType<DxfLine>(), l => l.Linetype == "CENTER");
            Assert.Single(arc120.DimBlock.OfType<DxfLine>(), l => l.Linetype == "HIDDEN");
            Assert.Single(arc120.DimBlock.OfType<DxfLine>(), l => l.Linetype == "DASHED");

            // 4. Radius outside with DIMCEN=-0.5: dim lines=DASHED, center mark+lines stay default (not DASHED/CENTER/HIDDEN).
            string circle = AddCircle(session, 0, 40, 10);
            Run(session, "DRA", new[] { circle }, P(14, 54));
            DxfDimension radius = Assert.IsType<DxfRadialDimension>(LastDim(session));
            List<DxfLine> radLines = radius.DimBlock.OfType<DxfLine>().ToList();
            Assert.Equal(2, radLines.Count(l => l.Linetype == "DASHED"));
            Assert.Equal(
                6,
                radLines.Count(l => l.Linetype != "DASHED" && l.Linetype != "CENTER" && l.Linetype != "HIDDEN")
            );

            // 5. Jogged radius: all jogged dim lines=DASHED.
            Run(session, "DIMJOGGED", new[] { a90 }, P(43, 43), P(52, 52), P(46, 46));
            DxfDimension jogged = Assert.IsType<DxfRadialDimensionLarge>(LastDim(session));
            List<DxfLine> jogLines = jogged.DimBlock.OfType<DxfLine>().ToList();
            Assert.True(jogLines.Count >= 2);
            Assert.All(jogLines, l => Assert.Equal("DASHED", l.Linetype));

            // 6. Ordinate (straight X-datum, jogged X-datum, straight Y-datum): AutoCAD 2021 applies DIMLTEX2 (HIDDEN).
            Run(session, "DIMORDINATE", P(10, 160), P(10, 170));
            DxfDimension ordStraight = Assert.IsType<DxfOrdinateDimension>(LastDim(session));
            Assert.All(ordStraight.DimBlock.OfType<DxfLine>(), l => Assert.Equal("HIDDEN", l.Linetype));

            Run(session, "DIMORDINATE", P(20, 160), P(23, 170));
            DxfDimension ordJogged = Assert.IsType<DxfOrdinateDimension>(LastDim(session));
            List<DxfLine> ordJogLines = ordJogged.DimBlock.OfType<DxfLine>().ToList();
            Assert.Equal(3, ordJogLines.Count);
            Assert.All(ordJogLines, l => Assert.Equal("HIDDEN", l.Linetype));

            Run(session, "DIMORDINATE", P(10, 20), P(20, 20));
            DxfDimension ordY = Assert.IsType<DxfOrdinateDimension>(LastDim(session));
            Assert.All(ordY.DimBlock.OfType<DxfLine>(), l => Assert.Equal("HIDDEN", l.Linetype));
        }

        [Fact]
        public void Row02_Dimsd1Dimsd2_SuppressLinesAndArrowsOnLinearAngularArcAndInsideDiameter()
        {
            // 1. Linear DIMTAD=0: SD1 hides dim line 1 + arrow 1; SD1+SD2 hides both lines + both arrows.
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimsd1 = true);
                Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension d = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                List<DxfLine> dimLines = d
                    .DimBlock.OfType<DxfLine>()
                    .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                    .ToList();
                DxfLine kept = Assert.Single(dimLines);
                Assert.Equal(9.82, Math.Max(kept.StartPoint.X, kept.EndPoint.X), 6);
                AssertClose(5.525, Math.Min(kept.StartPoint.X, kept.EndPoint.X));
                DxfSolid arrow = Assert.Single(d.DimBlock.OfType<DxfSolid>());
                Assert.Equal(10.0, arrow.GetPointAt(0).X, 6);
            }

            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                    }
                );
                Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension d = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                Assert.DoesNotContain(d.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6
                );
                Assert.Empty(d.DimBlock.OfType<DxfSolid>());
            }

            // 2. Linear DIMTAD=1 (and 2, 4) with DIMSD1=1 / DIMSD2=1: remaining line runs all the way under the text to the far edge.
            foreach (int tad in new[] { 1, 2, 4 })
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtad = tad;
                        st.Dimsd1 = true;
                    }
                );
                Run(s1, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension d1 = Assert.IsType<DxfRotatedDimension>(LastDim(s1));
                DxfLine line1 = Assert.Single(d1.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6
                );
                Assert.Equal(9.82, Math.Max(line1.StartPoint.X, line1.EndPoint.X), 6);
                // Runs past midpoint x=5.0 all the way under the text to AutoCAD's 4.4750.
                AssertClose(4.475, Math.Min(line1.StartPoint.X, line1.EndPoint.X));
                Assert.Single(d1.DimBlock.OfType<DxfSolid>());
            }

            {
                CadCommandSession s2 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtad = 1;
                        st.Dimsd2 = true;
                    }
                );
                Run(s2, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension d2 = Assert.IsType<DxfRotatedDimension>(LastDim(s2));
                DxfLine line2 = Assert.Single(d2.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6
                );
                Assert.Equal(0.18, Math.Min(line2.StartPoint.X, line2.EndPoint.X), 6);
                AssertClose(5.525, Math.Max(line2.StartPoint.X, line2.EndPoint.X));
                DxfSolid arrow1 = Assert.Single(d2.DimBlock.OfType<DxfSolid>());
                Assert.Equal(0.0, arrow1.GetPointAt(0).X, 6);
            }

            // 3. Angular & Arc with DIMSD1=1, DIMSD2=1, both, and DIMTAD=1 + DIMTIH=0.
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimsd1 = true);
                string a90 = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DAN", new[] { a90 }, P(54, 54));
                DxfDimension ang = Assert.IsType<DxfPoint3AngularDimension>(LastDim(s));
                DxfArc keptArc = Assert.Single(ang.DimBlock.OfType<DxfArc>());
                AssertClose(0.8055, keptArc.StartAngle, 0.01);
                Assert.Equal(Math.PI / 2.0 - 0.18 / keptArc.Radius, keptArc.EndAngle, 4);
                DxfSolid keptArrow = Assert.Single(ang.DimBlock.OfType<DxfSolid>());
                Assert.Equal(40.0, keptArrow.GetPointAt(0).X, 4);

                Run(s, "DIMARC", new[] { a90 }, P(58, 58));
                DxfDimension arcDim = Assert.IsType<DxfArcDimension>(LastDim(s));
                // 1 dim arc + 1 small arc symbol.
                DxfArc keptArcDim = Assert.Single(arcDim.DimBlock.OfType<DxfArc>(), a => a.Radius > 5.0);
                Assert.Equal(Math.PI / 2.0 - 0.18 / keptArcDim.Radius, keptArcDim.EndAngle, 4);
                Assert.Single(arcDim.DimBlock.OfType<DxfSolid>());
            }

            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimtih = false;
                    }
                );
                string a90 = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DAN", new[] { a90 }, P(58, 58));
                DxfDimension angTad1 = Assert.IsType<DxfPoint3AngularDimension>(LastDim(s));
                DxfArc keptArc = Assert.Single(angTad1.DimBlock.OfType<DxfArc>());
                // Runs under the aligned text past the midpoint pi/4.
                AssertClose(Math.PI / 4.0 - (0.39 / 2.0 + 0.09) / keptArc.Radius, keptArc.StartAngle, 0.01);
                Assert.Equal(Math.PI / 2.0 - 0.18 / keptArc.Radius, keptArc.EndAngle, 4);
                Assert.Single(angTad1.DimBlock.OfType<DxfSolid>());
            }

            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                    }
                );
                string a90 = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DAN", new[] { a90 }, P(56, 56));
                DxfDimension angBoth = Assert.IsType<DxfPoint3AngularDimension>(LastDim(s));
                Assert.Empty(angBoth.DimBlock.OfType<DxfArc>());
                Assert.Empty(angBoth.DimBlock.OfType<DxfSolid>());
            }

            // 4. Diameter with text inside (DIMATFIT=0): DIMSD1 hides far half+arrow, DIMSD2 hides chord half+arrow, both hides all.
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimatfit = 0;
                        st.Dimsd1 = true;
                    }
                );
                string c1 = AddCircle(s1, 0, 40, 10);
                Run(s1, "DDI", new[] { c1 }, P(0, 40));
                DxfDimension d1 = Assert.IsType<DxfDiametricDimension>(LastDim(s1));
                DxfLine kept1 = Assert.Single(d1.DimBlock.OfType<DxfLine>());
                Assert.Equal(9.82, Math.Max(kept1.StartPoint.X, kept1.EndPoint.X), 6);
                // AutoCAD breaks at +0.645 (width 1.11 + 2*gap); OpenCAD2D's SHX width for "∅20.0000" is 1.008 -> +0.594.
                Assert.Equal(0.594, Math.Min(kept1.StartPoint.X, kept1.EndPoint.X), 3);
                DxfSolid arrow1 = Assert.Single(d1.DimBlock.OfType<DxfSolid>());
                Assert.Equal(10.0, arrow1.GetPointAt(0).X, 6);

                CadCommandSession s2 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimatfit = 0;
                        st.Dimsd2 = true;
                    }
                );
                string c2 = AddCircle(s2, 0, 40, 10);
                Run(s2, "DDI", new[] { c2 }, P(0, 40));
                DxfDimension d2 = Assert.IsType<DxfDiametricDimension>(LastDim(s2));
                DxfLine kept2 = Assert.Single(d2.DimBlock.OfType<DxfLine>());
                Assert.Equal(-9.82, Math.Min(kept2.StartPoint.X, kept2.EndPoint.X), 6);
                Assert.Equal(-0.594, Math.Max(kept2.StartPoint.X, kept2.EndPoint.X), 3);
                DxfSolid arrow2 = Assert.Single(d2.DimBlock.OfType<DxfSolid>());
                Assert.Equal(-10.0, arrow2.GetPointAt(0).X, 6);

                CadCommandSession sBoth = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimatfit = 0;
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                    }
                );
                string cBoth = AddCircle(sBoth, 0, 40, 10);
                Run(sBoth, "DDI", new[] { cBoth }, P(0, 40));
                DxfDimension dBoth = Assert.IsType<DxfDiametricDimension>(LastDim(sBoth));
                Assert.Empty(dBoth.DimBlock.OfType<DxfLine>());
                Assert.Empty(dBoth.DimBlock.OfType<DxfSolid>());
            }

            // 5. AutoCAD 2021 draws no dimension line and no arrowhead for a radius or a diameter with both suppressed, its
            // words outside too, under DIMTMOVE 2 and DIMTOFL 1 alike; the two lines of the centre mark stay. DIMSD1 alone
            // keeps the line.
            foreach ((int move, bool forced) in new[] { (0, false), (2, false), (0, true) })
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                        st.Dimtmove = move;
                        st.Dimtofl = forced;
                    }
                );
                string c = AddCircle(s, 0, 40, 10);

                foreach (string command in new[] { "DRA", "DDI" })
                {
                    Run(s, command, new[] { c }, P(16, 40));
                    DxfDimension outside = LastDim(s);
                    Assert.Empty(outside.DimBlock.OfType<DxfSolid>());
                    List<DxfLine> mark = outside.DimBlock.OfType<DxfLine>().ToList();
                    // The two lines of the centre mark stay; none is drawn under DIMTOFL, or by words put freely under DIMTMOVE 2,
                    // as AutoCAD 2021 has none there.
                    Assert.Equal(forced || move == 2 ? 0 : 2, mark.Count);
                    Assert.All(mark, l =>
                    {
                        AssertClose(0.0, (l.StartPoint.X + l.EndPoint.X) / 2.0);
                        AssertClose(40.0, (l.StartPoint.Y + l.EndPoint.Y) / 2.0);
                    });
                    Assert.DoesNotContain(outside.DimBlock.OfType<DxfLine>(), l =>
                        Math.Max(l.StartPoint.X, l.EndPoint.X) > 10.0
                    );
                }
            }

            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimsd1 = true);
                string c = AddCircle(s, 0, 40, 10);
                Run(s, "DRA", new[] { c }, P(16, 40));
                DxfDimension one = Assert.IsType<DxfRadialDimension>(LastDim(s));
                Assert.Single(one.DimBlock.OfType<DxfSolid>());
                Assert.Contains(one.DimBlock.OfType<DxfLine>(), l => Math.Max(l.StartPoint.X, l.EndPoint.X) > 10.0);
            }

            // 6. Linear DIMTAD=1 + DIMJUST=1/2 with DIMSD1=1 runs under the justified text; DIA_IN with DIMTAD=1 & SD1 alone keeps line+arrows.
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtad = 1;
                        st.Dimjust = 1;
                        st.Dimsd1 = true;
                    }
                );
                Run(s, "DLI", P(80, 120), P(90, 120), P(85, 125));
                DxfDimension dj1 = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                DxfLine lj1 = Assert.Single(dj1.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 125.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 125.0) < 1E-6
                );
                Assert.Equal(89.82, Math.Max(lj1.StartPoint.X, lj1.EndPoint.X), 6);
                AssertClose(80.27, Math.Min(lj1.StartPoint.X, lj1.EndPoint.X));
                Assert.Single(dj1.DimBlock.OfType<DxfSolid>());

                CadCommandSession sd = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimatfit = 0;
                        st.Dimtad = 1;
                        st.Dimtih = false;
                        st.Dimsd1 = true;
                    }
                );
                string c = AddCircle(sd, 0, 40, 10);
                Run(sd, "DDI", new[] { c }, P(0, 40));
                DxfDimension diaTad1 = Assert.IsType<DxfDiametricDimension>(LastDim(sd));
                Assert.Single(diaTad1.DimBlock.OfType<DxfLine>());
                Assert.Equal(2, diaTad1.DimBlock.OfType<DxfSolid>().Count());
            }
        }

        private static bool HasSegment(
            IEnumerable<DxfLine> lines,
            double x0,
            double y0,
            double x1,
            double y1,
            double tol = 1E-3
        )
        {
            var a = new GeoPoint2(x0, y0);
            var b = new GeoPoint2(x1, y1);
            return lines.Any(l =>
            {
                var p0 = new GeoPoint2(l.StartPoint.X, l.StartPoint.Y);
                var p1 = new GeoPoint2(l.EndPoint.X, l.EndPoint.Y);
                return ((p0 - a).Length <= tol && (p1 - b).Length <= tol)
                    || ((p0 - b).Length <= tol && (p1 - a).Length <= tol);
            });
        }

        private static bool HasDirectedSegment(
            IEnumerable<DxfLine> lines,
            double x0,
            double y0,
            double x1,
            double y1,
            double tol = 1E-3
        )
        {
            var a = new GeoPoint2(x0, y0);
            var b = new GeoPoint2(x1, y1);
            return lines.Any(l =>
            {
                var p0 = new GeoPoint2(l.StartPoint.X, l.StartPoint.Y);
                var p1 = new GeoPoint2(l.EndPoint.X, l.EndPoint.Y);
                return (p0 - a).Length <= tol && (p1 - b).Length <= tol;
            });
        }

        [Fact]
        public void Row01_DimtszAndDimdle_AllDimensionBuildersMatchAutoCad2021()
        {
            // 1. Linear horizontal with DIMTSZ=0.25, DIMDLE=0.4, DIMBLK=_DOT (overridden by DIMTSZ), DIMCLRD=1, DIMLWD=50, DIMLTYPE=DASHED.
            {
                CadCommandSession s = AcadStandard(
                    (db, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimblk = CadArrowheads.Ensure(db, "Dot");
                        st.Dimclrd = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
                        st.Dimlwd = DxfLineWeight.LineWeight050;
                        st.Dimltype = AddLinetype(db, "DASHED");
                    }
                );
                Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension d = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                Assert.Empty(d.DimBlock.OfType<DxfSolid>());
                Assert.Empty(d.DimBlock.OfType<DxfPolyline>());
                List<DxfLine> lines = d.DimBlock.OfType<DxfLine>().ToList();
                // Two directed 45° tick LINEs at (-0.25,4.75)->(0.25,5.25) and (9.75,4.75)->(10.25,5.25), in DIMCLRD/DIMLWD, NOT DASHED.
                Assert.True(HasDirectedSegment(lines, -0.25, 4.75, 0.25, 5.25, 1E-6));
                Assert.True(HasDirectedSegment(lines, 9.75, 4.75, 10.25, 5.25, 1E-6));
                List<DxfLine> ticks = lines
                    .Where(l =>
                        Math.Abs(l.EndPoint.X - l.StartPoint.X) > 0.1 && Math.Abs(l.EndPoint.Y - l.StartPoint.Y) > 0.1
                    )
                    .ToList();
                Assert.Equal(2, ticks.Count);
                Assert.All(ticks, t =>
                {
                    Assert.Equal(1, t.Color.ColorIndex);
                    Assert.Equal(DxfLineWeight.LineWeight050, t.LineWeight);
                    Assert.NotEqual("DASHED", t.Linetype);
                });
                // Dimension line extended by DIMDLE=0.4 to -0.4 and 10.4.
                List<DxfLine> dimLines = lines.Where(l => l.Linetype == "DASHED").ToList();
                Assert.Equal(2, dimLines.Count);
                Assert.Equal(-0.4, dimLines.Min(l => Math.Min(l.StartPoint.X, l.EndPoint.X)), 6);
                Assert.Equal(10.4, dimLines.Max(l => Math.Max(l.StartPoint.X, l.EndPoint.X)), 6);
            }

            // 2. Linear tight span (0.3) with DIMTSZ=0.25, DIMDLE=0.4 (and DIMASZ=0.50 ignored): ticks stay inside, outside clear = 2*DIMTSZ = 0.50.
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimasz = 0.50;
                    }
                );
                Run(s, "DLI", P(0, 0), P(0.3, 0), P(0.15, 5));
                DxfDimension tight = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                List<DxfLine> lines = tight.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(lines, -0.25, 4.75, 0.25, 5.25, 1E-6));
                Assert.True(HasDirectedSegment(lines, 0.05, 4.75, 0.55, 5.25, 1E-6));
                Assert.True(HasSegment(lines, -0.4, 5.0, 0.3, 5.0, 1E-6));
                Assert.True(HasSegment(lines, 0.3, 5.0, 0.8, 5.0, 1E-6));
            }

            // 3. Aligned 45° and Vertical with DIMTSZ=0.25, DIMDLE=0.4, and DIMSCALE=2.0.
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                Run(s, "DAL", P(0, 0), P(10, 10), P(0, 10));
                DxfDimension aligned = Assert.IsType<DxfAlignedDimension>(LastDim(s));
                List<DxfLine> alLines = aligned.DimBlock.OfType<DxfLine>().ToList();
                double halfDiag = 0.25 * Math.Sqrt(2.0);
                Assert.True(HasDirectedSegment(alLines, -5.0, 5.0 - halfDiag, -5.0, 5.0 + halfDiag, 1E-5));
                Assert.True(HasDirectedSegment(alLines, 5.0, 15.0 - halfDiag, 5.0, 15.0 + halfDiag, 1E-5));

                CadCommandSession s2 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimscale = 2.0;
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                Run(s2, "DLI", P(40, 0), P(50, 0), P(45, 5));
                DxfDimension scaled = Assert.IsType<DxfRotatedDimension>(LastDim(s2));
                List<DxfLine> scLines = scaled.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(scLines, 39.5, 4.5, 40.5, 5.5, 1E-6));
                Assert.True(HasDirectedSegment(scLines, 49.5, 4.5, 50.5, 5.5, 1E-6));
                Assert.Equal(
                    39.2,
                    scLines
                        .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                        .Min(l => Math.Min(l.StartPoint.X, l.EndPoint.X)),
                    6
                );
                Assert.Equal(
                    50.8,
                    scLines
                        .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                        .Max(l => Math.Max(l.StartPoint.X, l.EndPoint.X)),
                    6
                );
            }

            // 4. Radius outside & Diameter outside/inside with DIMTSZ=0.25, DIMDLE=0.4.
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                string c = AddCircle(s, 0, 40, 10);
                Run(s, "DRA", new[] { c }, P(-16, 40));
                DxfDimension radOut = Assert.IsType<DxfRadialDimension>(LastDim(s));
                Assert.Empty(radOut.DimBlock.OfType<DxfSolid>());
                List<DxfLine> rLines = radOut.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(rLines, -10.25, 39.75, -9.75, 40.25, 1E-6));
                // Dim line touches rim exactly at -10.0 (no DIMDLE outside).
                Assert.Contains(rLines, l =>
                    Math.Abs(l.StartPoint.Y - 40.0) < 1E-6
                    && Math.Abs(l.EndPoint.Y - 40.0) < 1E-6
                    && Math.Abs(Math.Max(l.StartPoint.X, l.EndPoint.X) - (-10.0)) < 1E-6
                );

                // Diameter inside with DIMATFIT=0: directed ticks at both ends + DIMDLE=0.4 extends to -10.4 and +10.4.
                Run(s, "SETVAR", "DIMATFIT", "0");
                Run(s, "DDI", new[] { c }, P(0, 40));
                DxfDimension diaIn = Assert.IsType<DxfDiametricDimension>(LastDim(s));
                Assert.Empty(diaIn.DimBlock.OfType<DxfSolid>());
                List<DxfLine> dLines = diaIn.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(dLines, -10.25, 39.75, -9.75, 40.25, 1E-6));
                Assert.True(HasDirectedSegment(dLines, 9.75, 39.75, 10.25, 40.25, 1E-6));
                List<DxfLine> diaHoriz = dLines
                    .Where(l => Math.Abs(l.StartPoint.Y - 40.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 40.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, diaHoriz.Count);
                Assert.Equal(-10.4, diaHoriz.Min(l => Math.Min(l.StartPoint.X, l.EndPoint.X)), 6);
                Assert.Equal(10.4, diaHoriz.Max(l => Math.Max(l.StartPoint.X, l.EndPoint.X)), 6);
            }

            // 5. Angular & Arc length with DIMTSZ=0.25 (even with DIMBLK=_DOT): full untrimmed arc 0..pi/2 + SOLID arrows of length 2*DIMTSZ = 0.50.
            {
                CadCommandSession s = AcadStandard(
                    (db, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimblk = CadArrowheads.Ensure(db, "Dot");
                    }
                );
                string a90 = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DAN", new[] { a90 }, P(54, 54));
                DxfDimension ang = Assert.IsType<DxfPoint3AngularDimension>(LastDim(s));
                List<DxfArc> angArcs = ang.DimBlock.OfType<DxfArc>().OrderBy(a => a.StartAngle).ToList();
                Assert.Equal(2, angArcs.Count);
                Assert.Equal(0.0, angArcs[0].StartAngle, 6);
                Assert.Equal(Math.PI / 2.0, angArcs[1].EndAngle, 6);
                List<DxfSolid> angArrows = ang.DimBlock.OfType<DxfSolid>().ToList();
                Assert.Equal(2, angArrows.Count);
                foreach (DxfSolid arrow in angArrows)
                {
                    GeoPoint3 tip = arrow.GetPointAt(0);
                    GeoPoint3 b1 = arrow.GetPointAt(1);
                    GeoPoint3 b2 = arrow.GetPointAt(2);
                    var backMid = new GeoPoint2((b1.X + b2.X) / 2.0, (b1.Y + b2.Y) / 2.0);
                    double len = (new GeoPoint2(tip.X, tip.Y) - backMid).Length;
                    Assert.Equal(0.50, len, 5);
                }

                string a120 = AddArc(s, 80, 40, 90, 40, 75, 48.660254);
                Run(s, "DIMARC", new[] { a120 }, "L", P(80, 55));
                DxfDimension arcLead = Assert.IsType<DxfArcDimension>(LastDim(s));
                List<DxfSolid> arcArrows = arcLead.DimBlock.OfType<DxfSolid>().ToList();
                Assert.Equal(3, arcArrows.Count);
                foreach (DxfSolid arrow in arcArrows)
                {
                    GeoPoint3 tip = arrow.GetPointAt(0);
                    GeoPoint3 b1 = arrow.GetPointAt(1);
                    GeoPoint3 b2 = arrow.GetPointAt(2);
                    var backMid = new GeoPoint2((b1.X + b2.X) / 2.0, (b1.Y + b2.Y) / 2.0);
                    Assert.Equal(0.50, (new GeoPoint2(tip.X, tip.Y) - backMid).Length, 5);
                }
            }

            // 6. Jogged radius with DIMTSZ=0.25: draws tick LINEs (no SOLID).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                string a90 = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DIMJOGGED", new[] { a90 }, P(42, 44), P(52, 52), P(46, 47));
                DxfDimension jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                Assert.Empty(jog.DimBlock.OfType<DxfSolid>());
                // Tick line has length 2*sqrt(2)*0.25 = 0.70710678.
                double tickLen = 2.0 * Math.Sqrt(2.0) * 0.25;
                Assert.Contains(jog.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs((l.EndPoint - l.StartPoint).Length - tickLen) < 1E-4
                );
            }

            // 7. Ordinate jogged with DIMTSZ=0.25: no ticks drawn, jog leg = 2*(2*DIMTSZ) = 1.0 (from y=8 to y=9 to y=10).
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimtsz = 0.25);
                Run(s, "DIMORDINATE", P(2, 0), P(5, 10));
                DxfDimension ord = Assert.IsType<DxfOrdinateDimension>(LastDim(s));
                List<DxfLine> lines = ord.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, lines.Count);
                Assert.True(HasSegment(lines, 2.0, 0.0625, 2.0, 8.0, 1E-6));
                Assert.True(HasSegment(lines, 2.0, 8.0, 5.0, 9.0, 1E-6));
                Assert.True(HasSegment(lines, 5.0, 9.0, 5.0, 10.0, 1E-6));
            }

            // 8. DIMTSZ overrides DIMSAH/DIMBLK2=_NONE, and DIMSD1=1 with DIMTSZ=0.25 & DIMDLE=0.4 hides tick 1 and end 1's DIMDLE.
            {
                CadCommandSession s = AcadStandard(
                    (db, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimsah = true;
                        st.Dimblk1 = CadArrowheads.Ensure(db, "Dot");
                        st.Dimblk2 = CadArrowheads.Ensure(db, "None");
                    }
                );
                Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension sah = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                List<DxfLine> sahLines = sah.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(sahLines, -0.25, 4.75, 0.25, 5.25, 1E-6));
                Assert.True(HasDirectedSegment(sahLines, 9.75, 4.75, 10.25, 5.25, 1E-6));

                // DIMSD1=1 + DIMTSZ=0.25 + DIMDLE=0.4: AutoCAD 2021 emits two separate LINEs starting at tick 2:
                // (10,5)-(10.4,5) for DIMDLE and (5.525,5)-(10,5) for the kept half.
                CadCommandSession sd = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimsd1 = true;
                    }
                );
                Run(sd, "DLI", P(0, 0), P(10, 0), P(5, 5));
                DxfDimension sdTick = Assert.IsType<DxfRotatedDimension>(LastDim(sd));
                List<DxfLine> sdLines = sdTick.DimBlock.OfType<DxfLine>().ToList();
                Assert.False(HasSegment(sdLines, -0.25, 4.75, 0.25, 5.25, 1E-6));
                Assert.True(HasDirectedSegment(sdLines, 9.75, 4.75, 10.25, 5.25, 1E-6));
                List<DxfLine> dimLines = sdLines
                    .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, dimLines.Count);
                Assert.True(HasSegment(dimLines, 10.0, 5.0, 10.4, 5.0, 1E-6));
                Assert.True(HasSegment(dimLines, 5.525, 5.0, 10.0, 5.0, 1E-2));
            }
        }

        [Fact]
        public void Round2_DimsdDimdleSplit_RoundLandings_TightSpan_AndOutsideAngular()
        {
            // Finding 1: DIMSD1/DIMSD2 + DIMTSZ + DIMDLE emits separate DIMDLE line starting at the tick on linear TAD=1, inside diameter, and inside radius.
            {
                CadCommandSession sLin = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimsd2 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(sLin, "DLI", P(220, 0), P(230, 0), P(225, 5));
                DxfDimension lin = Assert.IsType<DxfRotatedDimension>(LastDim(sLin));
                List<DxfLine> linLines = lin.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(linLines, 219.75, 4.75, 220.25, 5.25, 1E-6));
                Assert.False(HasSegment(linLines, 229.75, 4.75, 230.25, 5.25, 1E-6));
                List<DxfLine> linDim = linLines
                    .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, linDim.Count);
                Assert.True(HasSegment(linDim, 220.0, 5.0, 219.6, 5.0, 1E-6));
                Assert.True(HasSegment(linDim, 220.0, 5.0, 225.525, 5.0, 1E-2));

                CadCommandSession sRound = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimsd1 = true;
                        st.Dimatfit = 0;
                    }
                );
                string c = AddCircle(sRound, 0, 40, 10);
                Run(sRound, "DDI", new[] { c }, P(0, 40));
                DxfDimension dia = Assert.IsType<DxfDiametricDimension>(LastDim(sRound));
                List<DxfLine> diaLines = dia.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(diaLines, 9.75, 39.75, 10.25, 40.25, 1E-6));
                Assert.False(HasSegment(diaLines, -10.25, 39.75, -9.75, 40.25, 1E-6));
                List<DxfLine> diaHoriz = diaLines
                    .Where(l => Math.Abs(l.StartPoint.Y - 40.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 40.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, diaHoriz.Count);
                Assert.True(HasSegment(diaHoriz, 10.0, 40.0, 10.4, 40.0, 1E-6));
                // AutoCAD: (0.645,40)-(10,40); OpenCAD2D SHX "∅20.0000" half-width+gap = 0.594.
                Assert.True(HasSegment(diaHoriz, 0.594, 40.0, 10.0, 40.0, 1E-3));

                Run(sRound, "DRA", new[] { c }, P(0, 45));
                DxfDimension rad = Assert.IsType<DxfRadialDimension>(LastDim(sRound));
                List<DxfLine> radLines = rad.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(radLines, 0.25, 49.75, -0.25, 50.25, 1E-6));
                List<DxfLine> radVert = radLines
                    .Where(l => Math.Abs(l.StartPoint.X) < 1E-6 && Math.Abs(l.EndPoint.X) < 1E-6)
                    .ToList();
                Assert.Equal(2, radVert.Count);
                Assert.True(HasSegment(radVert, 0.0, 50.0, 0.0, 50.4, 1E-6));
                Assert.True(HasSegment(radVert, 0.0, 45.18, 0.0, 50.0, 1E-6));
            }

            // Finding 2: Radius/diameter landing, QDIM radial/diameter leader, and DIMTEDIT Left with DIMTSZ=0.25 use 2*DIMTSZ = 0.50.
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimtsz = 0.25);
                string c = AddCircle(s, 0, 40, 10);
                Run(s, "DRA", new[] { c }, P(-14, 54));
                DxfDimension rad = Assert.IsType<DxfRadialDimension>(LastDim(s));
                List<DxfLine> rLines = rad.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasSegment(rLines, -14.5, 54.0, -14.0, 54.0, 1E-6));
                Assert.True(HasDirectedSegment(rLines, -7.4246, 47.0711, -6.7175, 47.0711, 1E-3));
                DxfMText rText = Assert.Single(rad.DimBlock.OfType<DxfMText>());
                // Landing (-14.5) - gap (0.09) - half("R10.0000" = 0.504) = -15.094 (AutoCAD txt.shx: -15.115).
                Assert.Equal(-15.094, rText.Location.X, 3);

                Run(s, "DDI", new[] { c }, P(-14, 54));
                DxfDimension dia = Assert.IsType<DxfDiametricDimension>(LastDim(s));
                List<DxfLine> dLines = dia.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasSegment(dLines, -14.5, 54.0, -14.0, 54.0, 1E-6));
                DxfMText dText = Assert.Single(dia.DimBlock.OfType<DxfMText>());
                // Landing (-14.5) - gap (0.09) - half("∅20.0000" = 0.504) = -15.094 (AutoCAD txt.shx: -15.145).
                Assert.Equal(-15.094, dText.Location.X, 3);

                string cq = AddCircle(s, 30, 0, 10);
                Run(s, "QDIM", new[] { cq }, Enter, "Radius", P(45, 5));
                DxfDimension qrad = Assert.IsType<DxfRadialDimension>(LastDim(s));
                List<DxfLine> qLines = qrad.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasSegment(qLines, 40.9355, 3.4785, 40.4355, 3.4785, 1E-3));
                Assert.True(HasSegment(qLines, 40.4355, 3.4785, 39.4868, 3.1623, 1E-3));
                Assert.True(HasDirectedSegment(qLines, 39.3287, 2.8460, 39.6449, 3.4785, 1E-3));

                Run(s, "DLI", P(20, 20), P(30, 20), P(25, 25));
                string dlHandle = LastDim(s).Handle;
                Run(s, "DIMTEDIT", new[] { dlHandle }, "L");
                DxfDimension dlLeft = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                DxfMText lText = Assert.Single(dlLeft.DimBlock.OfType<DxfMText>());
                AssertClose(21.115, lText.Location.X);
            }

            // Finding 5: Tight span (arrows outside) with DIMSD2=1 moves text left with arrow 1 + tail 1 only; DIMSD1+DIMSD2 leaves only ext lines.
            {
                CadCommandSession s2 = AcadStandard((_, st) => st.Dimsd2 = true);
                Run(s2, "DLI", P(150, 120), P(150.3, 120), P(150.15, 125));
                DxfDimension d2 = Assert.IsType<DxfRotatedDimension>(LastDim(s2));
                DxfMText t2 = Assert.Single(d2.DimBlock.OfType<DxfMText>());
                // 150 - 2*0.18 - 0.09 - half("0.3000" = 0.378) = 149.172 (AutoCAD txt.shx: 149.160).
                Assert.Equal(149.172, t2.Location.X, 3);
                DxfSolid a1 = Assert.Single(d2.DimBlock.OfType<DxfSolid>());
                Assert.Equal(150.0, a1.GetPointAt(0).X, 6);
                DxfLine tail1 = Assert.Single(d2.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 125.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 125.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { tail1 }, 149.82, 125.0, 149.64, 125.0, 1E-6));

                CadCommandSession s2Tad = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd2 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s2Tad, "DLI", P(50, 80), P(50.3, 80), P(50.15, 85));
                DxfDimension d2Tad = Assert.IsType<DxfRotatedDimension>(LastDim(s2Tad));
                DxfMText t2Tad = Assert.Single(d2Tad.DimBlock.OfType<DxfMText>());
                Assert.Equal(49.172, t2Tad.Location.X, 3);
                Assert.Equal(85.18, t2Tad.Location.Y, 4);
                DxfLine run2 = Assert.Single(d2Tad.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 85.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 85.0) < 1E-6
                );
                // 49.172 - 0.378 - 0.09 = 48.704 (AutoCAD txt.shx: 48.680).
                Assert.True(HasSegment(new[] { run2 }, 49.82, 85.0, 48.704, 85.0, 1E-3));

                CadCommandSession sBoth = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                    }
                );
                Run(sBoth, "DLI", P(60, 80), P(60.3, 80), P(60.15, 85));
                DxfDimension dBoth = Assert.IsType<DxfRotatedDimension>(LastDim(sBoth));
                DxfMText tBoth = Assert.Single(dBoth.DimBlock.OfType<DxfMText>());
                Assert.Equal(59.172, tBoth.Location.X, 3);
                Assert.Empty(dBoth.DimBlock.OfType<DxfSolid>());
                Assert.DoesNotContain(dBoth.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 85.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 85.0) < 1E-6
                );
            }

            // Finding 8: Angular & Arc-length with arrows OUTSIDE: single DIMSD1 or DIMSD2 keeps both arrows, tail arcs, and DIMTOFL arc;
            // BOTH DIMSD1+DIMSD2 suppresses all arrows and arcs and centers the text on the arc.
            {
                foreach (bool tofl in new[] { false, true })
                {
                    foreach (bool sd1 in new[] { true, false })
                    {
                        CadCommandSession s = AcadStandard(
                            (_, st) =>
                            {
                                st.Dimasz = 0.5;
                                st.Dimtofl = tofl;
                                st.Dimsd1 = sd1;
                                st.Dimsd2 = !sd1;
                            }
                        );
                        string l1 = AddLine(s, 0, 0, 1, 0);
                        string l2 = AddLine(s, 0, 0, 0.939693, 0.342020);
                        Run(s, "DAN", new[] { l1 }, new[] { l2 }, P(1.477, 0.260));
                        DxfDimension ang = LastDim(s);
                        Assert.Equal(2, ang.DimBlock.OfType<DxfSolid>().Count());
                        // Leader arc + 2 outside arrow tail arcs + (1 DIMTOFL arc when DIMTOFL=1).
                        Assert.Equal(tofl ? 4 : 3, ang.DimBlock.OfType<DxfArc>().Count());
                    }
                }

                CadCommandSession sBoth = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimasz = 0.5;
                        st.Dimtofl = true;
                        st.Dimsd1 = true;
                        st.Dimsd2 = true;
                    }
                );
                string b1 = AddLine(sBoth, 0, 0, 1, 0);
                string b2 = AddLine(sBoth, 0, 0, 0.939693, 0.342020);
                Run(sBoth, "DAN", new[] { b1 }, new[] { b2 }, P(1.477, 0.260));
                DxfDimension angBoth = LastDim(sBoth);
                Assert.Empty(angBoth.DimBlock.OfType<DxfSolid>());
                Assert.Empty(angBoth.DimBlock.OfType<DxfArc>());
                DxfMText bText = Assert.Single(angBoth.DimBlock.OfType<DxfMText>());
                Assert.Equal(1.4769, bText.Location.X, 3);
                Assert.Equal(0.2604, bText.Location.Y, 3);

                CadCommandSession sArc = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimasz = 0.5;
                        st.Dimtofl = true;
                        st.Dimsd1 = true;
                    }
                );
                string a20 = AddArc(sArc, 10, 0, 11, 0, 10.939693, 0.342020);
                Run(sArc, "DIMARC", new[] { a20 }, P(11.477, 0.260));
                DxfDimension arcDim = Assert.IsType<DxfArcDimension>(LastDim(sArc));
                Assert.Equal(2, arcDim.DimBlock.OfType<DxfSolid>().Count());
                // 4 dim arcs (leader + 2 outside tails + DIMTOFL) + 1 small arc symbol.
                Assert.Equal(4, arcDim.DimBlock.OfType<DxfArc>().Count(a => a.Radius > 1.0));
            }
        }
    }
}
