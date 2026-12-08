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
    /// Regression tests for FIX-1 wave 3 package fu9 (dimension follow-ups from dim41a and dim41b reviews),
    /// verified against AutoCAD 2021 headless accoreconsole.
    /// </summary>
    public class DimensionFollowUpsFu9Tests
    {
        private static CadCommandSession AcadStandard(Action<DxfDatabase, DxfDimStyleTableRecord> configure = null)
        {
            CadDocument doc = Blank();
            DxfDimStyleTableRecord style = doc.Database.DimStyleTable["Standard"];
            style.Dimtxt = 0.18;
            style.Dimasz = 0.18;
            style.Dimgap = 0.09;
            style.Dimexe = 0.18;
            style.Dimexo = 0.0625;
            style.Dimzin = 0;
            style.Dimdec = 4;
            style.Dimtih = true;
            style.Dimtoh = true;
            style.Dimtad = 0;
            style.Dimtmove = 0;
            style.Dimatfit = 3;
            configure?.Invoke(doc.Database, style);
            StandardCurrent(doc.Database);
            CadCommandSession session = Session(doc);
            session.Tolerance = Tolerance.Default;
            return session;
        }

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
            return All<DxfArc>(session.Document.ModelSpace).Last().Handle;
        }

        private static DxfDimension LastDim(CadCommandSession session) =>
            session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();

        private static bool HasSegment(
            IEnumerable<DxfLine> lines,
            double x1,
            double y1,
            double x2,
            double y2,
            double tol = 1E-3
        ) =>
            lines.Any(l =>
                (
                    Math.Abs(l.StartPoint.X - x1) < tol
                    && Math.Abs(l.StartPoint.Y - y1) < tol
                    && Math.Abs(l.EndPoint.X - x2) < tol
                    && Math.Abs(l.EndPoint.Y - y2) < tol
                )
                || (
                    Math.Abs(l.StartPoint.X - x2) < tol
                    && Math.Abs(l.StartPoint.Y - y2) < tol
                    && Math.Abs(l.EndPoint.X - x1) < tol
                    && Math.Abs(l.EndPoint.Y - y1) < tol
                )
            );

        private static bool HasDirectedSegment(
            IEnumerable<DxfLine> lines,
            double x1,
            double y1,
            double x2,
            double y2,
            double tol = 1E-3
        ) =>
            lines.Any(l =>
                Math.Abs(l.StartPoint.X - x1) < tol
                && Math.Abs(l.StartPoint.Y - y1) < tol
                && Math.Abs(l.EndPoint.X - x2) < tol
                && Math.Abs(l.EndPoint.Y - y2) < tol
            );

        private static int? ReadDstyleInt(DxfDimension dimension, int targetCode)
        {
            IReadOnlyList<DxfTypedValue> xdata = dimension.GetXDataForApplication("ACAD");

            if (xdata == null)
            {
                return null;
            }

            bool inDstyle = false;

            for (int i = 0; i < xdata.Count; i++)
            {
                DxfTypedValue item = xdata[i];

                if (!inDstyle)
                {
                    if (
                        item.TypeCode == 1000
                        && string.Equals(item.Value?.Trim(), "DSTYLE", StringComparison.OrdinalIgnoreCase)
                        && i + 1 < xdata.Count
                        && xdata[i + 1].TypeCode == 1002
                        && xdata[i + 1].Value?.Trim() == "{"
                    )
                    {
                        inDstyle = true;
                        i++;
                    }

                    continue;
                }

                if (item.TypeCode == 1002 && item.Value?.Trim() == "}")
                {
                    break;
                }

                if (item.TypeCode == 1070 && i + 1 < xdata.Count && xdata[i + 1].TypeCode != 1002)
                {
                    if (
                        int.TryParse(
                            item.Value?.Trim(),
                            NumberStyles.Integer,
                            CultureInfo.InvariantCulture,
                            out int code
                        )
                        && code == targetCode
                    )
                    {
                        return int.Parse(xdata[i + 1].Value.Trim(), CultureInfo.InvariantCulture);
                    }

                    i++;
                }
            }

            return null;
        }

        [Fact]
        public void Item1_DimTEditLeft_WithDimdsepOverrideOfCharacter280_KeepsDimdsepIntact()
        {
            // Style has DIMJUST=1 so DIMTEDIT Left enters the removal walk in SetDimjustOverride.
            // A DIMDSEP override of character 280 writes (1070 278, 1070 280); walking one group at a time mistakes
            // the 1070 value 280 for the DIMJUST code and corrupts DSTYLE / destroys DIMDSEP.
            CadCommandSession s = AcadStandard((_, st) => st.Dimjust = 1);
            Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
            DxfRotatedDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
            DxfTypedValue[] dimdsep280 =
            {
                new DxfTypedValue(1001, "ACAD"),
                new DxfTypedValue(1000, "DSTYLE"),
                new DxfTypedValue(1002, "{"),
                new DxfTypedValue(1070, "278"),
                new DxfTypedValue(1070, "280"),
                new DxfTypedValue(1002, "}"),
            };
            dim.XData = dimdsep280;
            Assert.Equal((char)280, dim.Dimdsep);
            Assert.Equal(280, ReadDstyleInt(dim, 278));

            Run(s, "DIMTEDIT", new[] { dim.Handle }, "Left");

            DxfRotatedDimension after = Entity<DxfRotatedDimension>(s.Document, dim.Handle);
            Assert.Equal((char)280, after.Dimdsep);
            Assert.Equal(280, ReadDstyleInt(after, 278));
            Assert.Null(ReadDstyleInt(after, 280));

            // Style with DIMJUST=0: DIMTEDIT Left writes 280=1, then Center removes only 280=1 while keeping DIMDSEP=280.
            CadCommandSession s0 = AcadStandard((_, st) => st.Dimjust = 0);
            Run(s0, "DLI", P(0, 0), P(10, 0), P(5, 5));
            DxfRotatedDimension dim0 = Assert.IsType<DxfRotatedDimension>(LastDim(s0));
            dim0.XData = dimdsep280;

            Run(s0, "DIMTEDIT", new[] { dim0.Handle }, "Left");
            DxfRotatedDimension left0 = Entity<DxfRotatedDimension>(s0.Document, dim0.Handle);
            Assert.Equal((char)280, left0.Dimdsep);
            Assert.Equal(1, ReadDstyleInt(left0, 280));

            Run(s0, "DIMTEDIT", new[] { dim0.Handle }, "Center");
            DxfRotatedDimension center0 = Entity<DxfRotatedDimension>(s0.Document, dim0.Handle);
            Assert.Equal((char)280, center0.Dimdsep);
            Assert.Equal(280, ReadDstyleInt(center0, 278));
            Assert.Null(ReadDstyleInt(center0, 280));
        }

        [Fact]
        public void Item2_DimTEditLeftRight_MirroredAndNegativeZDimensions_MatchAutoCad2021()
        {
            // 1. 2D MIRROR across x=20 of DIMLINEAR (0,0)-(10,0) at (5,5): normal stays +Z, p1=(40,0), p2=(30,0).
            // AutoCAD 2021 (MIR_H_VLINE_L/R): Left -> DIMJUST=2, 11=(30.795,5); Right -> DIMJUST=1, 11=(39.205,5).
            CadCommandSession s = AcadStandard();
            Run(s, "DLI", P(0, 0), P(10, 0), P(5, 5));
            string origHandle = LastDim(s).Handle;
            Run(s, "MIRROR", new[] { origHandle }, Enter, P(20, 0), P(20, 10), "N");
            string mirHandle = LastDim(s).Handle;

            Run(s, "DIMTEDIT", new[] { mirHandle }, "Left");
            DxfRotatedDimension mir = Entity<DxfRotatedDimension>(s.Document, mirHandle);
            Assert.Equal(2, ReadDstyleInt(mir, 280));
            // 30 + 0.18 + 0.09 + 0.09 + width("10.0000")/2 = 30.801 (AutoCAD txt.shx: 30.795).
            Assert.Equal(30.801, mir.TextPosition.X, 2);

            Run(s, "DIMTEDIT", new[] { mirHandle }, "Right");
            mir = Entity<DxfRotatedDimension>(s.Document, mirHandle);
            Assert.Equal(1, ReadDstyleInt(mir, 280));
            // 40 - 0.18 - 0.09 - 0.09 - width("10.0000")/2 = 39.199 (AutoCAD txt.shx: 39.205).
            Assert.Equal(39.199, mir.TextPosition.X, 2);

            // 2. Normal = (0,0,-1) rotated dimension (AutoCAD MIR3D_ROT120: p1=(40,0), p2=(40,10), OCS rot=60 deg).
            // AutoCAD 2021: Left -> DIMJUST=2, Right -> DIMJUST=1.
            Run(s, "DLI", P(40, 0), P(40, 10), "R", "120", P(35, 5));
            DxfRotatedDimension negZ120 = Assert.IsType<DxfRotatedDimension>(LastDim(s));
            negZ120.Normal = new GeoVector3(0.0, 0.0, -1.0);
            negZ120.Rotation = Math.PI / 3.0; // OCS rotation after MIRROR3D across XY
            Run(s, "DIMTEDIT", new[] { negZ120.Handle }, "Left");
            Assert.Equal(2, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, negZ120.Handle), 280));
            Run(s, "DIMTEDIT", new[] { negZ120.Handle }, "Right");
            Assert.Equal(1, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, negZ120.Handle), 280));

            // 3. Normal = (0,0,-1) horizontal dimensions (AutoCAD MIR3D_H and NEGZ_Y180).
            Run(s, "DLI", P(50, 0), P(60, 0), P(55, 5));
            DxfRotatedDimension negZH = Assert.IsType<DxfRotatedDimension>(LastDim(s));
            negZH.Normal = new GeoVector3(0.0, 0.0, -1.0);
            negZH.Rotation = Math.PI;
            Run(s, "DIMTEDIT", new[] { negZH.Handle }, "Left");
            Assert.Equal(1, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, negZH.Handle), 280));
            Run(s, "DIMTEDIT", new[] { negZH.Handle }, "Right");
            Assert.Equal(2, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, negZH.Handle), 280));

            // 4. Rotated 45 deg with vertical origins (AutoCAD R45_P60: p1=(60,0), p2=(60,10), rot=45 -> Left=2)
            // and rotated 135 deg with rightward origins (AutoCAD R135_P65: p1=(60,0), p2=(65,10), rot=135 -> Left=1).
            Run(s, "DLI", P(60, 0), P(60, 10), "R", "45", P(65, 5));
            string r45Handle = LastDim(s).Handle;
            Run(s, "DIMTEDIT", new[] { r45Handle }, "Left");
            Assert.Equal(2, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, r45Handle), 280));

            Run(s, "DLI", P(60, 0), P(65, 10), "R", "135", P(55, 5));
            string r135Handle = LastDim(s).Handle;
            Run(s, "DIMTEDIT", new[] { r135Handle }, "Left");
            Assert.Equal(1, ReadDstyleInt(Entity<DxfRotatedDimension>(s.Document, r135Handle), 280));
        }

        [Fact]
        public void Item3_JoggedRadiusWithDimtsz_DrawsTwoTicksAndDimdleMatchingAutoCad2021()
        {
            // 1. JOG_TSZ025_DLE0_K: arc (40,40) R=10, over=(43,43), loc=(52,52), jog=(46,46), DIMTSZ=0.25, DIMDLE=0.
            // AutoCAD 2021: ticks at (47.0711,47.0711) and (46.0533,46.0533); lines (46.0533,46.0533)-(46,46) and
            // (47.0711,47.0711)-(46.4133,46.4133).
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimtsz = 0.25);
                string arc = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DIMJOGGED", new[] { arc }, P(43, 43), P(52, 52), P(46, 46));
                DxfRadialDimensionLarge jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                List<DxfLine> lines = jog.DimBlock.OfType<DxfLine>().ToList();
                Assert.Empty(jog.DimBlock.OfType<DxfSolid>());
                Assert.Equal(5, lines.Count);
                Assert.True(HasSegment(lines, 43.0, 43.0, 46.0, 46.0, 1E-3));
                Assert.True(HasSegment(lines, 46.0533, 46.0533, 46.0, 46.0, 1E-3));
                Assert.True(HasSegment(lines, 47.0711, 47.0711, 46.4133, 46.4133, 1E-3));
                Assert.True(HasDirectedSegment(lines, 47.0711, 46.7175, 47.0711, 47.4246, 1E-3));
                Assert.True(HasDirectedSegment(lines, 46.0533, 45.6997, 46.0533, 46.4069, 1E-3));
            }

            // 2. JOG_TSZ025_DLE04_T6 (Redraw from AutoCAD's entity points): DIMTSZ=0.25, DIMDLE=0.4.
            // AutoCAD 2021: inner (45.5557,46.0344)-(45.8267,46.3287), outer (47.0442,47.6511)-(46.1347,46.6633),
            // tick 1 at chord (46.7733,47.3568) and tick 2 at back (45.8267,46.3287).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                string arc = AddArc(s, 40, 40, 50, 40, 40, 50);
                Run(s, "DIMJOGGED", new[] { arc }, P(42, 44), P(52, 52), P(46, 47));
                DxfRadialDimensionLarge jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                jog.TextPosition = new GeoPoint3(45.8033, 46.3033, 0.0);
                CadCommands.Redraw(jog);
                List<DxfLine> lines = jog.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(6, lines.Count);
                Assert.True(HasSegment(lines, 45.5557, 46.0344, 45.8267, 46.3287, 1E-3));
                Assert.True(HasSegment(lines, 47.0442, 47.6511, 46.1347, 46.6633, 1E-3));
                Assert.True(HasDirectedSegment(lines, 46.7878, 47.0036, 46.7587, 47.7101, 1E-3));
                Assert.True(HasDirectedSegment(lines, 45.8413, 45.9754, 45.8121, 46.6819, 1E-3));
            }

            // 3. JOG_CLEAN_OFFAXIS_TSZ_DLE04: arc (100,40) R=20, over=(104,48), loc=(112,52), jog=(108,50), DIMTSZ=0.25, DIMDLE=0.4.
            // AutoCAD 2021: inner (108,48)-(111.5372,51.5372), outer (112.18,52.18)-(114.4250,54.4250),
            // tick 1 at (114.1421,54.1421), tick 2 at (111.8200,51.8200).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                string arc = AddArc(s, 100, 40, 120, 40, 100, 60);
                Run(s, "DIMJOGGED", new[] { arc }, P(104, 48), P(112, 52), P(108, 50));
                DxfRadialDimensionLarge jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                List<DxfLine> lines = jog.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(6, lines.Count);
                Assert.True(HasSegment(lines, 111.5372, 51.5372, 108.0, 48.0, 1E-3));
                Assert.True(HasSegment(lines, 114.4250, 54.4250, 112.1800, 52.1800, 1E-3));
                Assert.True(HasDirectedSegment(lines, 114.1421, 53.7886, 114.1421, 54.4957, 1E-3));
                Assert.True(HasDirectedSegment(lines, 111.8200, 51.4664, 111.8200, 52.1736, 1E-3));
            }

            // 4. JOG_TIH0_TAD1_DLE04 (text above line, unbroken): single line (108,48)-(114.4250,54.4250), tick 2 at back (108,48).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                        st.Dimtih = false;
                        st.Dimtad = 1;
                    }
                );
                string arc = AddArc(s, 100, 40, 120, 40, 100, 60);
                Run(s, "DIMJOGGED", new[] { arc }, P(104, 48), P(112, 52), P(108, 50));
                DxfRadialDimensionLarge jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                List<DxfLine> lines = jog.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(5, lines.Count);
                Assert.True(HasSegment(lines, 108.0, 48.0, 114.4250, 54.4250, 1E-3));
                Assert.True(HasDirectedSegment(lines, 114.1421, 53.7886, 114.1421, 54.4957, 1E-3));
                Assert.True(HasDirectedSegment(lines, 108.0, 47.6464, 108.0, 48.3536, 1E-3));
            }

            // 5. JOG_OUT_OVER_DLE04 (override outside arc, side = -1): inner (19.4505,79.4505)-(17.4628,77.4628),
            // outer (16.82,76.82)-(13.8593,73.8593), ticks at (14.1421,74.1421) and (17.1800,77.1800).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimdle = 0.4;
                    }
                );
                string arc = AddArc(s, 0, 60, 20, 60, 0, 80);
                Run(s, "DIMJOGGED", new[] { arc }, P(22, 82), P(17, 77), P(19.4505, 79.4505));
                DxfRadialDimensionLarge jog = Assert.IsType<DxfRadialDimensionLarge>(LastDim(s));
                List<DxfLine> lines = jog.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(5, lines.Count);
                Assert.True(HasSegment(lines, 17.4628, 77.4628, 19.4505, 79.4505, 1E-3));
                Assert.True(HasSegment(lines, 13.8593, 73.8593, 16.8200, 76.8200, 1E-3));
                Assert.True(HasDirectedSegment(lines, 14.1421, 73.7886, 14.1421, 74.4957, 1E-3));
                Assert.True(HasDirectedSegment(lines, 17.1800, 76.8264, 17.1800, 77.5336, 1E-3));
            }
        }

        [Fact]
        public void Item4_TextOutsideDimsd1AndDimsd2_MatchesAutoCad2021SpanLineAndTailAcrossArrowsInsideAndOutside()
        {
            // Helper to extract the rendered text width on horizontal text-outside cases (At.X = q2X + clear + gap + width/2)
            // so the test pins AutoCAD's exact formula q2 - (2*span + reach + width + 2*gap) to 1E-3 while tolerating the
            // known txt.shx glyph-width difference (~0.024 narrower than AutoCAD's 0.780 for "0.3000"/"0.8000").
            double MeasureWidth(DxfDimension dim, double q2X, double clear, double gap = 0.09)
            {
                DxfMText mt = Assert.Single(dim.DimBlock.OfType<DxfMText>());
                double width = 2.0 * (mt.Location.X - q2X - clear - gap);
                Assert.InRange(width, 0.70, 0.82);
                return width;
            }

            // 1. Reviewer C1 (arrows inside, text outside): DIMLINEAR (0,200)-(0.8,200) at (0.4,205), DIMSD1=1, DIMTAD=1.
            // AutoCAD 2021 (w=0.780): arrow 2 + one line (0.62,205)->(-2.90,205); expected end below uses OpenCAD2D's txt.shx
            // width (~0.756 vs AutoCAD's 0.780, a 0.024 width gap -> 2x ~0.048 on TAD 1).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s, "DLI", P(0, 200), P(0.8, 200), P(0.4, 205));
                DxfDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                Assert.Single(dim.DimBlock.OfType<DxfSolid>());
                double w = MeasureWidth(dim, 0.8, 0.18);
                double expectedEnd = 0.8 - (2.0 * 0.8 + (0.18 + w + 0.18) + (w + 0.18));
                DxfLine spanLine = Assert.Single(dim.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 205.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 205.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { spanLine }, 0.62, 205.0, expectedEnd, 205.0, 1E-3));
            }

            // 2. Reviewer C2 (arrows inside, text outside): DIMLINEAR (0,220)-(0.8,220) at (0.4,225), DIMSD1=1, DIMTAD=0.
            // AutoCAD 2021 (w=0.780): arrow 2 + one line (0.62,225)->(-1.94,225); expected end uses OpenCAD2D's txt.shx width
            // (~0.756 vs 0.780, 1x ~0.024 width gap on TAD 0).
            {
                CadCommandSession s = AcadStandard((_, st) => st.Dimsd1 = true);
                Run(s, "DLI", P(0, 220), P(0.8, 220), P(0.4, 225));
                DxfDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                Assert.Single(dim.DimBlock.OfType<DxfSolid>());
                double w = MeasureWidth(dim, 0.8, 0.18);
                double expectedEnd = 0.8 - (2.0 * 0.8 + 0.18 + (w + 0.18));
                DxfLine spanLine = Assert.Single(dim.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 225.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 225.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { spanLine }, 0.62, 225.0, expectedEnd, 225.0, 1E-3));
            }

            // 3. Reviewer C3 (ticks, text outside): DIMLINEAR (0,240)-(0.8,240) at (0.4,245), DIMTSZ=0.25, DIMSD1=1, DIMTAD=1.
            // AutoCAD 2021 (w=0.780): tick 2 + one line (0.80,245)->(-3.22,245); expected end uses OpenCAD2D's txt.shx width
            // (~0.756 vs 0.780, 2x ~0.048 width gap on TAD 1).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimtsz = 0.25;
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s, "DLI", P(0, 240), P(0.8, 240), P(0.4, 245));
                DxfDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                List<DxfLine> lines = dim.DimBlock.OfType<DxfLine>().ToList();
                Assert.True(HasDirectedSegment(lines, 0.55, 244.75, 1.05, 245.25, 1E-3));
                double w = MeasureWidth(dim, 0.8, 0.50);
                double expectedEnd = 0.8 - (2.0 * 0.8 + (0.50 + w + 0.18) + (w + 0.18));
                DxfLine spanLine = Assert.Single(lines, l =>
                    Math.Abs(l.StartPoint.Y - 245.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 245.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { spanLine }, 0.80, 245.0, expectedEnd, 245.0, 1E-3));
            }

            // 4. Tight span LIN_TIGHT_SD1_TAD1: (40,80)-(40.3,80) at (40.15,85), DIMSD1=1, DIMTAD=1.
            // AutoCAD 2021 (w=0.780): arrow 2 + tail (40.48,85)-(40.66,85) + span line (40.30,85)->(37.42,85); expected end
            // uses OpenCAD2D's txt.shx width (~0.756 vs 0.780, 2x ~0.048 width gap).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s, "DLI", P(40, 80), P(40.3, 80), P(40.15, 85));
                DxfDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                Assert.Single(dim.DimBlock.OfType<DxfSolid>());
                double w = MeasureWidth(dim, 40.3, 0.36);
                double expectedEnd = 40.3 - (2.0 * 0.3 + (0.36 + w + 0.18) + (w + 0.18));
                List<DxfLine> horiz = dim
                    .DimBlock.OfType<DxfLine>()
                    .Where(l => Math.Abs(l.StartPoint.Y - 85.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 85.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, horiz.Count);
                Assert.True(HasSegment(horiz, 40.48, 85.0, 40.66, 85.0, 1E-3));
                Assert.True(HasSegment(horiz, 40.30, 85.0, expectedEnd, 85.0, 1E-3));
            }

            // 5. Tight span LIN_TOFL_TIGHT_SD1 and TIGHT_ARR_SD2_TAD0_TOFL1: DIMTOFL=1 with arrows outside.
            // AutoCAD 2021 (w=0.780): SD1 has tail (210.48,5)-(210.66,5) + span line (210.30,5)->(208.38,5), no half-line
            // (expected end uses OpenCAD2D's txt.shx width ~0.756 vs 0.780, 1x ~0.024 gap);
            // SD2 has tail (79.82,125)-(79.64,125) only, no half-line.
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtofl = true;
                    }
                );
                Run(s1, "DLI", P(210, 0), P(210.3, 0), P(210.15, 5));
                DxfDimension d1 = Assert.IsType<DxfRotatedDimension>(LastDim(s1));
                double w = MeasureWidth(d1, 210.3, 0.36);
                double expectedEnd = 210.3 - (2.0 * 0.3 + 0.36 + (w + 0.18));
                List<DxfLine> horiz1 = d1
                    .DimBlock.OfType<DxfLine>()
                    .Where(l => Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6)
                    .ToList();
                Assert.Equal(2, horiz1.Count);
                Assert.True(HasSegment(horiz1, 210.48, 5.0, 210.66, 5.0, 1E-3));
                Assert.True(HasSegment(horiz1, 210.30, 5.0, expectedEnd, 5.0, 1E-3));

                CadCommandSession s2 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd2 = true;
                        st.Dimtofl = true;
                    }
                );
                Run(s2, "DLI", P(80, 120), P(80.3, 120), P(80.15, 125));
                DxfDimension d2 = Assert.IsType<DxfRotatedDimension>(LastDim(s2));
                DxfLine line2 = Assert.Single(d2.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 125.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 125.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { line2 }, 79.82, 125.0, 79.64, 125.0, 1E-3));
            }

            // 6. Tight span TIGHT_TSZ_SD1_TAD1 and TIGHT_TSZ_SD1_TAD0: DIMTSZ=0.25 with DIMSD1=1.
            // AutoCAD 2021 (w=0.780): tick 2 + span line (10.30,125)->(7.28,125) for TAD1 and (10.30,125)->(8.24,125) for TAD0;
            // expected ends use OpenCAD2D's txt.shx width (~0.756 vs 0.780, 2x ~0.048 gap on TAD 1, 1x ~0.024 gap on TAD 0).
            {
                foreach (int tad in new[] { 0, 1 })
                {
                    CadCommandSession s = AcadStandard(
                        (_, st) =>
                        {
                            st.Dimtsz = 0.25;
                            st.Dimsd1 = true;
                            st.Dimtad = tad;
                        }
                    );
                    Run(s, "DLI", P(10, 120), P(10.3, 120), P(10.15, 125));
                    DxfDimension dim = Assert.IsType<DxfRotatedDimension>(LastDim(s));
                    List<DxfLine> lines = dim.DimBlock.OfType<DxfLine>().ToList();
                    Assert.True(HasDirectedSegment(lines, 10.05, 124.75, 10.55, 125.25, 1E-3));
                    double w = MeasureWidth(dim, 10.3, 0.50);
                    double reach = tad == 0 ? 0.50 : 0.50 + w + 0.18;
                    double expectedEnd = 10.3 - (2.0 * 0.3 + reach + (w + 0.18));
                    DxfLine spanLine = Assert.Single(lines, l =>
                        Math.Abs(l.StartPoint.Y - 125.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 125.0) < 1E-6
                    );
                    Assert.True(HasSegment(new[] { spanLine }, 10.30, 125.0, expectedEnd, 125.0, 1E-3));
                }
            }

            // 7. Slanted 45 deg tight span TIGHT_ALIGN_SD1_TAD1_TOH1: arrow 2 + tail (128.3394,122.3394)-(128.4667,122.4667)
            // + span line (128.2121,122.2121)->(127.0533,121.0533) in AutoCAD 2021 (w=0.780; OpenCAD2D txt.shx w=0.756 shifts
            // the end along +away by 0.024 * cos45 = 0.017 -> (+0.012, +0.012); pinned against AutoCAD's absolute endpoint).
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimtoh = true;
                    }
                );
                Run(s, "DAL", P(130, 120), P(130.212132, 120.212132), P(128, 122));
                DxfDimension dim = Assert.IsType<DxfAlignedDimension>(LastDim(s));
                List<DxfLine> lines = dim.DimBlock.OfType<DxfLine>().ToList();
                // 2 extension lines + 1 arrow-2 tail + 1 span line (no horizontal landing).
                Assert.Equal(4, lines.Count);
                Assert.True(HasSegment(lines, 128.3394, 122.3394, 128.4667, 122.4667, 1E-3));
                Assert.True(HasSegment(lines, 128.2121, 122.2121, 127.0533, 121.0533, 0.015));
            }
        }

        [Fact]
        public void Item4_SlantedUprightAndTurnedTextDimsd1_MatchesAutoCad2021AbsoluteEndpoints()
        {
            // 1. Slanted 80 deg, span 0.8, DIMTOH=1, DIMSD1=1, TAD 1 & TAD 0 (r2.utf8.txt *D6 and *D8).
            // AutoCAD 2021 (w=0.780):
            //   TAD 1: (78.0825, 0.9677) -> (77.7757, -0.7722)
            //   TAD 0: (98.0825, 0.9677) -> (97.7648, -0.8337)
            // OpenCAD2D txt.shx width gap (0.756 vs 0.780) shifts the far end along +away by 0.024 * cos80 = 0.0042
            // (dx=+0.0007, dy=+0.0041), so pin directly to AutoCAD's absolute end within 0.006 (start within 1E-3).
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimtoh = true;
                    }
                );
                Run(s1, "DAL", P(80, 0), P(80.138919, 0.787846), P(78.1137, 1.1449));
                DxfDimension d1 = Assert.IsType<DxfAlignedDimension>(LastDim(s1));
                List<DxfLine> lines1 = d1.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, lines1.Count);
                Assert.True(HasSegment(lines1, 78.0825, 0.9677, 77.7757, -0.7722, 0.006));

                CadCommandSession s0 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 0;
                        st.Dimtoh = true;
                    }
                );
                Run(s0, "DAL", P(100, 0), P(100.138919, 0.787846), P(98.1137, 1.1449));
                DxfDimension d0 = Assert.IsType<DxfAlignedDimension>(LastDim(s0));
                List<DxfLine> lines0 = d0.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, lines0.Count);
                Assert.True(HasSegment(lines0, 98.0825, 0.9677, 97.7648, -0.8337, 0.006));
            }

            // 2. Near-upright 89 deg, span 0.8, DIMTOH=1, DIMSD1=1, TAD 1 (r2.utf8.txt *D7).
            // AutoCAD 2021: (88.0027, 0.6550) -> (87.9745, -0.9616); txt.shx width gap 0.024 * cos89 = 0.0004 < 1E-3.
            {
                CadCommandSession s = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimtoh = true;
                    }
                );
                Run(s, "DAL", P(90, 0), P(90.013962, 0.799878), P(88.0058, 0.8349));
                DxfDimension dim = Assert.IsType<DxfAlignedDimension>(LastDim(s));
                List<DxfLine> lines = dim.DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, lines.Count);
                Assert.True(HasSegment(lines, 88.0027, 0.6550, 87.9745, -0.9616, 1E-3));
            }

            // 3. Upright (vertical) DIMLINEAR with DIMSD1=1: TAD 1, TAD 0 and tight span 0.3 (r2.utf8.txt *D3-*D5).
            // Zero txt.shx width gap (|away.X| = 0): exact to 1E-3 against AutoCAD 2021 absolute endpoints.
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s1, "DLI", P(50, 0), P(50, 0.8), P(45, 0.4));
                List<DxfLine> l1 = Assert.IsType<DxfRotatedDimension>(LastDim(s1)).DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, l1.Count);
                Assert.True(HasSegment(l1, 45.0, 0.62, 45.0, -0.98, 1E-3));

                CadCommandSession s0 = AcadStandard((_, st) => st.Dimsd1 = true);
                Run(s0, "DLI", P(60, 0), P(60, 0.8), P(55, 0.4));
                List<DxfLine> l0 = Assert.IsType<DxfRotatedDimension>(LastDim(s0)).DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, l0.Count);
                Assert.True(HasSegment(l0, 55.0, 0.62, 55.0, -0.98, 1E-3));

                CadCommandSession stight = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(stight, "DLI", P(70, 0), P(70, 0.3), P(65, 0.15));
                List<DxfLine> lt = Assert
                    .IsType<DxfRotatedDimension>(LastDim(stight))
                    .DimBlock.OfType<DxfLine>()
                    .ToList();
                Assert.Equal(4, lt.Count);
                Assert.True(HasSegment(lt, 65.0, 0.48, 65.0, 0.66, 1E-3));
                Assert.True(HasSegment(lt, 65.0, 0.30, 65.0, -0.66, 1E-3));
            }

            // 4. Under-15-degree slope (10 deg, no landing), span 0.8, DIMTOH=1, DIMSD1=1, TAD 1 & TAD 0 (probe-fu9-r3).
            // AutoCAD 2021 (w=0.780):
            //   TAD 1: (0.2686, 2.0474) -> (-2.2382, 1.6053)
            //   TAD 0: (10.2686, 2.0474) -> (7.7618, 1.6053)  (same length: landing = 0 below 15 deg)
            // OpenCAD2D txt.shx width gap (0.756 vs 0.780) shifts the far end along +away by 0.024 * cos10 = 0.0236
            // (dx=+0.0233, dy=+0.0041); pin directly to AutoCAD's absolute endpoints within 0.026.
            {
                CadCommandSession s1 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimtoh = true;
                    }
                );
                Run(s1, "DAL", P(0, 0), P(0.787846, 0.138919), P(0, 2));
                List<DxfLine> l1 = Assert.IsType<DxfAlignedDimension>(LastDim(s1)).DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, l1.Count);
                Assert.True(HasSegment(l1, 0.2686, 2.0474, -2.2382, 1.6053, 0.026));

                CadCommandSession s0 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 0;
                        st.Dimtoh = true;
                    }
                );
                Run(s0, "DAL", P(10, 0), P(10.787846, 0.138919), P(10, 2));
                List<DxfLine> l0 = Assert.IsType<DxfAlignedDimension>(LastDim(s0)).DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, l0.Count);
                Assert.True(HasSegment(l0, 10.2686, 2.0474, 7.7618, 1.6053, 0.026));
            }

            // 5. Turned text (wordsAngle) at 15, 30, 60 and 90 deg (TAD 1 and TAD 0), plus tight 30 deg, slanted 45 deg
            // with 30 deg text and upright with 30 deg text (probe-fu9-r3 and probe-fu9-r3b).
            // At 30, 60 and 90 deg the chord is bounded by text height (0.18), not width, so there is ZERO txt.shx width
            // gap and every endpoint matches AutoCAD 2021 to 1E-3. At 15 deg the chord is width-bounded, so the 0.024
            // txt.shx width gap shifts the far end by 0.024 / cos15 = +0.0248 (pin within 0.027 of AutoCAD's -1.9739).
            {
                var turnedCases = new[]
                {
                    (Angle: "15", Atfit: 3, Span: 0.8, StartX: 0.62, EndX: -1.9739, Tol: 0.027),
                    (Angle: "30", Atfit: 3, Span: 0.8, StartX: 0.62, EndX: -1.7000, Tol: 1E-3),
                    (Angle: "60", Atfit: 2, Span: 0.8, StartX: 0.62, EndX: -1.3957, Tol: 1E-3),
                    (Angle: "60", Atfit: 3, Span: 0.3, StartX: 0.30, EndX: -1.0757, Tol: 1E-3),
                    (Angle: "90", Atfit: 3, Span: 0.8, StartX: 0.62, EndX: -1.3400, Tol: 1E-3),
                    (Angle: "30", Atfit: 3, Span: 0.3, StartX: 0.30, EndX: -1.3800, Tol: 1E-3),
                };

                foreach (int tad in new[] { 0, 1 })
                {
                    foreach (var tc in turnedCases)
                    {
                        CadCommandSession s = AcadStandard(
                            (_, st) =>
                            {
                                st.Dimsd1 = true;
                                st.Dimtad = tad;
                                st.Dimatfit = tc.Atfit;
                            }
                        );
                        Run(s, "DLI", P(0, 100), P(tc.Span, 100), "A", tc.Angle, P(tc.Span / 2.0, 105));
                        List<DxfLine> horiz = Assert
                            .IsType<DxfRotatedDimension>(LastDim(s))
                            .DimBlock.OfType<DxfLine>()
                            .Where(l =>
                                Math.Abs(l.StartPoint.Y - 105.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 105.0) < 1E-6
                            )
                            .ToList();
                        Assert.True(HasSegment(horiz, tc.StartX, 105.0, tc.EndX, 105.0, tc.Tol));

                        if (tc.Span < 0.5)
                        {
                            Assert.Equal(2, horiz.Count);
                            Assert.True(HasSegment(horiz, 0.48, 105.0, 0.66, 105.0, 1E-3));
                        }
                        else
                        {
                            Assert.Single(horiz);
                        }
                    }
                }

                // Slanted 45 deg with 30 deg turned text: AutoCAD (38.4384, 102.4384) -> (36.7670, 100.7670).
                CadCommandSession ssl = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(ssl, "DAL", P(40, 100), P(40.565685, 100.565685), "A", "30", P(38, 102));
                List<DxfLine> lsl = Assert
                    .IsType<DxfAlignedDimension>(LastDim(ssl))
                    .DimBlock.OfType<DxfLine>()
                    .ToList();
                Assert.Equal(3, lsl.Count);
                Assert.True(HasSegment(lsl, 38.4384, 102.4384, 36.7670, 100.7670, 1E-3));

                // Upright with 30 deg turned text: AutoCAD (45.0, 0.62) -> (45.0, -0.9800).
                CadCommandSession sv = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                        st.Dimatfit = 2;
                    }
                );
                Run(sv, "DLI", P(50, 0), P(50, 0.8), "A", "30", P(45, 0.4));
                List<DxfLine> lv = Assert.IsType<DxfRotatedDimension>(LastDim(sv)).DimBlock.OfType<DxfLine>().ToList();
                Assert.Equal(3, lv.Count);
                Assert.True(HasSegment(lv, 45.0, 0.62, 45.0, -0.9800, 1E-3));

                // Slanted 10 deg (under 15 deg, no landing) with 30 deg turned text (r3.utf8.txt S10_A30_TAD1):
                // AutoCAD measures the chord along the dimension line (inside - angle = 20 deg, width-bounded):
                // (240.2686, 2.0474) -> (237.7021, 1.5948); OpenCAD2D txt.shx width gap shifts end by 0.025 (tol 0.027).
                CadCommandSession s10 = AcadStandard(
                    (_, st) =>
                    {
                        st.Dimsd1 = true;
                        st.Dimtad = 1;
                    }
                );
                Run(s10, "DAL", P(240, 0), P(240.787846, 0.138919), "A", "30", P(240, 2));
                List<DxfLine> l10 = Assert
                    .IsType<DxfAlignedDimension>(LastDim(s10))
                    .DimBlock.OfType<DxfLine>()
                    .ToList();
                Assert.Equal(3, l10.Count);
                Assert.True(HasSegment(l10, 240.2686, 2.0474, 237.7021, 1.5948, 0.027));

                // Slanted 60 deg (landed) with 15 deg turned text, TAD 1 and TAD 0 (r3.utf8.txt S60_A15_TAD1/TAD0):
                // AutoCAD measures the chord horizontally (15 deg, width-bounded): (218.3770, 1.6530) -> (217.2385, -0.3189);
                // OpenCAD2D txt.shx width gap shifts end by 0.0124 (tol 0.014).
                foreach (int tad in new[] { 0, 1 })
                {
                    CadCommandSession s60 = AcadStandard(
                        (_, st) =>
                        {
                            st.Dimsd1 = true;
                            st.Dimtad = tad;
                        }
                    );
                    Run(s60, "DAL", P(220, 0), P(220.4, 0.692820), "A", "15", P(218.4670, 1.8088));
                    List<DxfLine> l60 = Assert
                        .IsType<DxfAlignedDimension>(LastDim(s60))
                        .DimBlock.OfType<DxfLine>()
                        .ToList();
                    Assert.Equal(3, l60.Count);
                    Assert.True(HasSegment(l60, 218.3770, 1.6530, 217.2385, -0.3189, 0.014));
                }
            }
        }
    }
}
