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
            int index = CadCommands.FindDstyleOverride(xdata, targetCode, out _, out _);
            return index >= 0 ? int.Parse(xdata[index + 1].Value.Trim(), CultureInfo.InvariantCulture) : (int?)null;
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
        public void Item4_TightSpanDimsd1WithDimtad1DimtoflAndDimtsz_EmitsTailOnlyAndDropsHalfLine()
        {
            // 1. LIN_TIGHT_SD1_TAD1: (40,80)-(40.3,80) at (40.15,85), DIMSD1=1, DIMTAD=1.
            // AutoCAD 2021 draws only arrow 2's tail (40.48,85)-(40.66,85) on the right (no run under the text).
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
                DxfLine tail = Assert.Single(dim.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 85.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 85.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { tail }, 40.48, 85.0, 40.66, 85.0, 1E-6));
            }

            // 2. LIN_TOFL_TIGHT_SD1 and TIGHT_ARR_SD2_TAD0_TOFL1: DIMTOFL=1 with arrows outside and single DIMSD1/DIMSD2
            // draws no half-line between extension lines.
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
                DxfLine line1 = Assert.Single(d1.DimBlock.OfType<DxfLine>(), l =>
                    Math.Abs(l.StartPoint.Y - 5.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 5.0) < 1E-6
                );
                Assert.True(HasSegment(new[] { line1 }, 210.48, 5.0, 210.66, 5.0, 1E-6));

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
                Assert.True(HasSegment(new[] { line2 }, 79.82, 125.0, 79.64, 125.0, 1E-6));
            }

            // 3. TIGHT_TSZ_SD1_TAD1 and TIGHT_TSZ_SD1_TAD0: DIMTSZ=0.25 with DIMSD1=1 draws tick 2 at q2 and no run on side 2.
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
                    Assert.True(HasDirectedSegment(lines, 10.05, 124.75, 10.55, 125.25, 1E-4));
                    Assert.DoesNotContain(lines, l =>
                        Math.Abs(l.StartPoint.Y - 125.0) < 1E-6 && Math.Abs(l.EndPoint.Y - 125.0) < 1E-6
                    );
                }
            }

            // 4. TIGHT_ALIGN_SD1_TAD1_TOH1: slanted tight span with DIMSD1=1, DIMTAD=1, DIMTOH=1 emits arrow 2 tail only
            // (no horizontal landing under the text).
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
                // 2 extension lines + 1 arrow-2 tail (no horizontal landing).
                Assert.Equal(3, lines.Count);
                Assert.True(HasSegment(lines, 128.3394, 122.3394, 128.4667, 122.4667, 1E-3));
            }
        }
    }
}
