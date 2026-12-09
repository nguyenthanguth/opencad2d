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
    /// Audit 58 parity tests (package ml58b) measured against AutoCAD 2021 headless accoreconsole:
    /// -MLEDIT command (H5), MLINESTYLE fill display (H6), MLEDIT CJ across different element counts (M1),
    /// MLEDIT Enter/Undo control flow (M2), and MLINE Undo at the first point (L2).
    /// </summary>
    public class MlineAudit58Tests
    {
        private const double Close = 1E-4;

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static GeoPoint3 P3(double x, double y) => new GeoPoint3(x, y, 0.0);

        private static List<DxfUnknownEntity> Mlines(CadDocument document) =>
            All<DxfUnknownEntity>(document.ModelSpace).Where(m => m.DxfName == "MLINE").ToList();

        private static DxfMlineBuilder Read(CadDocument document, int index) =>
            new DxfMlineBuilder(Mlines(document)[index]);

        private static double[] Tail(DxfUnknownEntity mline, int vertex, int element)
        {
            int at = -1;
            int each = -1;
            var found = new List<double>();

            foreach (DxfTypedValue group in mline.Groups)
            {
                if (group.TypeCode == 11)
                {
                    at++;
                    each = -1;
                }
                else if (group.TypeCode == 74)
                {
                    each++;
                }
                else if (group.TypeCode == 41 && at == vertex && each == element)
                {
                    found.Add(double.Parse(group.Value.Trim(), CultureInfo.InvariantCulture));
                }
            }

            return found.Skip(1).ToArray();
        }

        private static void AssertTails(DxfUnknownEntity mline, int vertex, params double[][] expected)
        {
            for (int e = 0; e < expected.Length; e++)
            {
                double[] actual = Tail(mline, vertex, e);
                Assert.True(
                    expected[e].Length == actual.Length
                        && expected[e].Zip(actual, (a, b) => Math.Abs(a - b) < Close).All(same => same),
                    "vertex "
                        + vertex
                        + " element "
                        + e
                        + ": expected ["
                        + string.Join(", ", expected[e])
                        + "], actual ["
                        + string.Join(", ", actual)
                        + "]"
                );
            }
        }

        private static void AddStyle(CadDocument document, string name, params double[] offsets)
        {
            if (
                document.Database.MLStyleDictionary == null
                || !document.Database.MLStyleDictionary.Contains("Standard")
            )
            {
                document.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            }

            var settings = new DxfMlineStyleSettings();
            settings.Elements.Clear();

            for (int i = 0; i < offsets.Length; i++)
            {
                settings.Elements.Add(
                    new DxfMlineStyleElement(
                        offsets[i],
                        DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)((i % 7) + 1)),
                        "BYLAYER"
                    )
                );
            }

            document.Database.AddMlineStyle(name, settings);
        }

        private static void DrawMline(
            CadCommandSession session,
            string style,
            double scale,
            GeoPoint2 p1,
            GeoPoint2 p2
        ) =>
            Run(
                session,
                "MLINE",
                "ST",
                style,
                "J",
                "Z",
                "S",
                scale.ToString(CultureInfo.InvariantCulture),
                p1,
                p2,
                Enter
            );

        #region H5: -MLEDIT command

        [Fact]
        public void DashMledit_PromptsOnCommandLineEvenWithDialogHandler_AndEditsMlines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(
                document,
                "CMLSCALE",
                "10",
                "CMLJUST",
                "1",
                "MLINE",
                P(0, 0),
                P(100, 0),
                Enter,
                "MLINE",
                P(50, -50),
                P(50, 50),
                Enter
            );

            bool dialogShown = false;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "MLEDIT")
                {
                    dialogShown = true;
                    e.Handled = true;
                }
            };

            Run(session, "-MLEDIT");

            Assert.False(dialogShown);
            Assert.True(session.IsRunning);
            Assert.Equal("Enter mline editing option [CC/OC/MC/CT/OT/MT/CJ/AV/DV/CS/CA/WA]:", session.PromptText);

            Run(session, "CC", P(20, 5), P(55, 20), Enter);

            Assert.False(session.IsRunning);
            Assert.Equal("-MLEDIT", document.NextUndo.Name);
            AssertTails(Mlines(document)[0], 0, new[] { 0.0, 45.0, 55.0 }, new[] { 0.0, 45.0, 55.0 });
        }

        #endregion

        #region H6: MLINESTYLE fill display

        [Fact]
        public void FilledMline_DrawsDisplayFillBehindElementsInStyleFillColor_AndRespectsFillMode()
        {
            CadDocument document = Blank();
            document.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            var settings = new DxfMlineStyleSettings
            {
                Filled = true,
                FillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                StartRoundCap = true,
                EndRoundCap = true,
            };
            document.Database.AddMlineStyle("WALLFILL", settings);

            Start(
                document,
                "CMLSTYLE",
                "WALLFILL",
                "CMLJUST",
                "1",
                "CMLSCALE",
                "10",
                "MLINE",
                P(0, 0),
                P(100, 0),
                P(100, 50),
                Enter
            );

            DxfUnknownEntity mline = Assert.Single(Mlines(document));
            DisplayList2 display = document.GetDisplay(document.ModelSpace);

            List<DisplayFill2> fills = display.Items.OfType<DisplayFill2>().ToList();
            Assert.Equal(4, fills.Count);

            int lastFillIndex = display.Items.Select((item, idx) => (item, idx)).Last(x => x.item is DisplayFill2).idx;
            int firstLineIndex = display
                .Items.Select((item, idx) => (item, idx))
                .First(x => x.item is DisplayPolyline2 || x.item is DisplayArc2)
                .idx;
            Assert.True(lastFillIndex < firstLineIndex, "MLINE fill must draw behind its element lines.");
            int lineCountWithFill = display.Items.OfType<DisplayPolyline2>().Count();

            Assert.All(fills, fill =>
            {
                Assert.Equal(mline.Handle, fill.Handle);
                Assert.Equal(3, fill.Style.ColorIndex);
                Assert.Equal(0x00FF00, fill.Style.Rgb);
                Assert.False(fill.IsMask);
                Assert.True(fill.IsHatchFill);
            });

            // Points inside both segments and inside both round end caps are covered by the fills.
            Assert.Contains(fills, f => f.DistanceTo(50.0, 0.0) <= Tolerance.Default.EqualPoint);
            Assert.Contains(fills, f => f.DistanceTo(100.0, 25.0) <= Tolerance.Default.EqualPoint);
            Assert.Contains(fills, f => f.DistanceTo(-3.0, 0.0) <= Tolerance.Default.EqualPoint);
            Assert.Contains(fills, f => f.DistanceTo(100.0, 53.0) <= Tolerance.Default.EqualPoint);

            // FILLMODE = 0 hides the fill without adding extra outline polylines.
            Start(document, "FILLMODE", "0");
            DisplayList2 noFill = document.GetDisplay(document.ModelSpace);
            Assert.Empty(noFill.Items.OfType<DisplayFill2>());
            Assert.Equal(lineCountWithFill, noFill.Items.OfType<DisplayPolyline2>().Count());
        }

        [Fact]
        public void FilledMline_ResolvesByLayerFillColor_HandlesClosedAndSkipsUnfilledOrZeroScale()
        {
            CadDocument document = Blank();
            document.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());

            var byLayerFill = new DxfMlineStyleSettings { Filled = true, FillColor = DxfColor.ByLayer };
            document.Database.AddMlineStyle("BYLAYERFILL", byLayerFill);

            Start(
                document,
                "-LAYER",
                "M",
                "REDWALL",
                "C",
                "1",
                "REDWALL",
                Enter,
                "CMLSTYLE",
                "BYLAYERFILL",
                "CMLJUST",
                "1",
                "CMLSCALE",
                "10",
                "MLINE",
                P(0, 0),
                P(100, 0),
                P(50, 80),
                "C"
            );

            DisplayList2 closedDisplay = document.GetDisplay(document.ModelSpace);
            List<DisplayFill2> closedFills = closedDisplay.Items.OfType<DisplayFill2>().ToList();
            Assert.Equal(3, closedFills.Count);
            Assert.All(closedFills, f => Assert.Equal(1, f.Style.ColorIndex));
            Assert.Contains(closedFills, f => f.DistanceTo(50.0, 0.0) <= Tolerance.Default.EqualPoint);
            Assert.DoesNotContain(closedFills, f => f.Contains(50.0, 25.0));

            // Zero-scale filled MLINE emits no degenerate fills.
            CadDocument zeroDoc = Blank();
            zeroDoc.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            zeroDoc.Database.AddMlineStyle(
                "ZFILL",
                new DxfMlineStyleSettings
                {
                    Filled = true,
                    FillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                }
            );
            Start(zeroDoc, "CMLSTYLE", "ZFILL", "CMLSCALE", "0", "MLINE", P(0, 0), P(100, 0), Enter);
            Assert.Empty(zeroDoc.GetDisplay(zeroDoc.ModelSpace).Items.OfType<DisplayFill2>());

            // Unfilled STANDARD style emits no fills.
            CadDocument plainDoc = Blank();
            Start(plainDoc, "MLINE", P(0, 0), P(100, 0), Enter);
            Assert.Empty(plainDoc.GetDisplay(plainDoc.ModelSpace).Items.OfType<DisplayFill2>());
        }

        [Fact]
        public void FilledMline_CrossingAndPickInsideFill_DoesNotSelectMline_WhileHatchStillSelects()
        {
            // Measured in AutoCAD 2021 (rv-ml58b/pick.utf8.txt): FR filled style, scale 20, Zero, (0,0)-(100,0):
            // (ssget "_C" '(49 -1) '(51 1)) returns nil for the filled MLINE, while a solid HATCH still selects.
            CadDocument document = Blank();
            document.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            document.Database.AddMlineStyle(
                "FR",
                new DxfMlineStyleSettings
                {
                    Filled = true,
                    FillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                }
            );
            Start(document, "CMLSTYLE", "FR", "CMLJUST", "1", "CMLSCALE", "20", "MLINE", P(0, 0), P(100, 0), Enter);

            DxfUnknownEntity mline = Assert.Single(Mlines(document));
            PickIndex pick = document.GetPickIndex(document.ModelSpace);

            // Crossing box, single pick, CPolygon, and Fence entirely inside the fill do not select the MLINE.
            Assert.Empty(pick.Crossing(new DisplayBox(49.0, -1.0, 51.0, 1.0)));
            Assert.Empty(pick.Pick(50.0, 0.0, 1.0));
            Assert.Empty(pick.CrossingPolygon(new[] { P(49, -1), P(51, -1), P(51, 1), P(49, 1) }));
            Assert.Empty(pick.Fence(new[] { P(49, 0), P(51, 0) }));

            // ERASE with a crossing window inside the fill finds 0 objects and leaves the MLINE intact.
            CadCommandSession eraseInside = Start(document, "ERASE", "C", P(49, -1), P(51, 1), Enter);
            Assert.DoesNotContain("1 found", eraseInside.History);
            Assert.Single(Mlines(document));

            // Picking or crossing an element line still selects the MLINE.
            Assert.Equal(new[] { mline.Handle }, pick.Pick(50.0, 10.0, 0.5));
            Assert.Equal(new[] { mline.Handle }, pick.Crossing(new DisplayBox(49.0, 9.0, 51.0, 11.0)));

            // Control: a solid HATCH is still selectable by a crossing window inside its fill.
            Start(
                document,
                "PLINE",
                P(0, 50),
                P(100, 50),
                P(100, 70),
                P(0, 70),
                "C",
                "-HATCH",
                "P",
                "S",
                "S",
                P(50, 50),
                Enter,
                Enter
            );
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.Contains(
                hatch.Handle,
                document.GetPickIndex(document.ModelSpace).Crossing(new DisplayBox(49.0, 59.0, 51.0, 61.0))
            );
        }

        [Fact]
        public void FilledMline_SelfCrossingOverlap_RemainsFilledAndNotSelectable()
        {
            // Measured in AutoCAD 2021 (rv2-ml58b/displayed.png): open filled MLINE
            // (0,0)-(100,0)-(100,60)-(50,60)-(50,-40), scale 20, Zero: the self-crossing overlap at (50,0) is filled
            // green rather than cancelled into an even-odd hole, and remains display-only for crossing selection.
            CadDocument document = Blank();
            document.Database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            document.Database.AddMlineStyle(
                "FR",
                new DxfMlineStyleSettings
                {
                    Filled = true,
                    FillColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                }
            );
            Start(
                document,
                "CMLSTYLE",
                "FR",
                "CMLJUST",
                "1",
                "CMLSCALE",
                "20",
                "MLINE",
                P(0, 0),
                P(100, 0),
                P(100, 60),
                P(50, 60),
                P(50, -40),
                Enter
            );

            List<DisplayFill2> fills = document.GetDisplay(document.ModelSpace).Items.OfType<DisplayFill2>().ToList();
            Assert.Contains(fills, f => f.Contains(50.0, 0.0));
            Assert.Contains(fills, f => f.Contains(20.0, 0.0));
            Assert.Contains(fills, f => f.Contains(50.0, -30.0));
            Assert.Equal(4, fills.Count);

            // Crossing window entirely inside the overlap stays display-only (does not select the MLINE).
            Assert.Empty(document.GetPickIndex(document.ModelSpace).Crossing(new DisplayBox(49.0, -1.0, 51.0, 1.0)));
        }

        #endregion

        #region M1: MLEDIT CJ across different element counts

        [Fact]
        public void CornerJoint_StandardTwoElementsAndCapFourElements_MatchesAutoCAD2021()
        {
            // Measured in AutoCAD 2021 (05-deep-verify.utf8.txt:617-635 & measure.utf8.txt:467-536).
            CadDocument document = Blank();
            AddStyle(document, "CAP4", 1.0, 0.5, -0.5, -1.0);
            CadCommandSession session = Start(document);
            DrawMline(session, "STANDARD", 10.0, P(0, 0), P(40, 0));
            DrawMline(session, "CAP4", 10.0, P(50, -40), P(50, 40));

            Run(session, "MLEDIT", "CJ", P(10, 5), P(55, 30), Enter);

            Assert.DoesNotContain("These multilines do not intersect.", session.History);
            List<DxfUnknownEntity> mlines = Mlines(document);
            DxfMlineBuilder std = Read(document, 0);
            DxfMlineBuilder cap4 = Read(document, 1);

            Assert.Equal(new[] { P3(0, 0), P3(50, 0) }, std.Points);
            Assert.True(std.SuppressEndCaps);
            AssertTails(mlines[0], 0, new[] { 0.0, 40.0 }, new[] { 0.0 });
            AssertTails(mlines[0], 1, Array.Empty<double>(), new[] { 0.0, 10.0 });

            Assert.Equal(new[] { P3(50, 0), P3(50, 40) }, cap4.Points);
            Assert.True(cap4.SuppressStartCaps);
            AssertTails(mlines[1], 0, new[] { 5.0 }, new[] { -5.0 }, new[] { -5.0 }, new[] { -5.0 });
        }

        [Fact]
        public void CornerJoint_RightTurnThreeVsFiveAndFortyFiveDegrees_MatchesAutoCAD2021()
        {
            // Measured in AutoCAD 2021 (measure.utf8.txt & measure2.utf8.txt).
            CadDocument document = Blank();
            AddStyle(document, "S1", 0.0);
            AddStyle(document, "S3", 1.0, 0.2, -0.5);
            AddStyle(document, "S4", 1.0, 0.5, -0.5, -1.0);
            AddStyle(document, "S5", 2.0, 1.0, 0.0, -1.0, -2.0);
            CadCommandSession session = Start(document);

            // 2 vs 4 RIGHT turn (CJ_2v4_RIGHT)
            DrawMline(session, "STANDARD", 10.0, P(0, 100), P(40, 100));
            DrawMline(session, "S4", 10.0, P(50, 60), P(50, 140));
            Run(session, "MLEDIT", "CJ", P(10, 105), P(55, 70), Enter);

            AssertTails(Mlines(document)[0], 0, new[] { 0.0 }, new[] { 0.0, 40.0 });
            AssertTails(Mlines(document)[0], 1, new[] { 0.0, 10.0 }, Array.Empty<double>());
            AssertTails(Mlines(document)[1], 0, new[] { 0.0, 35.0 }, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.0 });
            AssertTails(
                Mlines(document)[1],
                1,
                Array.Empty<double>(),
                new[] { 0.0, 5.0 },
                new[] { 0.0, 5.0 },
                new[] { 0.0, 5.0 }
            );

            // 3 vs 5 RIGHT turn (CJ_3v5_RIGHT)
            DrawMline(session, "S3", 10.0, P(0, 300), P(40, 300));
            DrawMline(session, "S5", 10.0, P(50, 260), P(50, 340));
            Run(session, "MLEDIT", "CJ", P(10, 302), P(50, 270), Enter);

            AssertTails(Mlines(document)[2], 0, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.0, 30.0 });
            AssertTails(Mlines(document)[2], 1, new[] { 0.0, 20.0 }, new[] { 0.0, 10.0 }, Array.Empty<double>());
            AssertTails(
                Mlines(document)[3],
                0,
                new[] { 0.0, 35.0 },
                new[] { 0.0 },
                new[] { 0.0 },
                new[] { 0.0 },
                new[] { 0.0 }
            );
            AssertTails(
                Mlines(document)[3],
                1,
                Array.Empty<double>(),
                new[] { 0.0, 2.0 },
                new[] { 0.0, 2.0 },
                new[] { 0.0, 2.0 },
                new[] { 0.0, 10.0 }
            );

            // 3 vs 4 at 45 degrees (CJ_3v4_45DEG)
            DrawMline(session, "S3", 10.0, P(0, 500), P(40, 500));
            DrawMline(session, "S4", 10.0, P(20, 470), P(80, 530));
            Run(session, "MLEDIT", "CJ", P(10, 502), P(66.4645, 523.5355), Enter);

            AssertTails(Mlines(document)[4], 0, new[] { 0.0, 45.8579 }, new[] { 0.0 }, new[] { 0.0 });
            AssertTails(Mlines(document)[4], 1, Array.Empty<double>(), new[] { 0.0, 9.07107 }, new[] { 0.0, 9.14214 });
            AssertTails(
                Mlines(document)[5],
                0,
                new[] { 4.14214 },
                new[] { -2.17157 },
                new[] { 7.82843 },
                new[] { 2.92893 }
            );

            // 1 vs 3 LEFT turn (CJ_1v3_LEFT)
            DrawMline(session, "S1", 10.0, P(0, 700), P(40, 700));
            DrawMline(session, "S3", 10.0, P(50, 660), P(50, 740));
            Run(session, "MLEDIT", "CJ", P(10, 700), P(48, 730), Enter);

            AssertTails(Mlines(document)[6], 0, new[] { 0.0, 40.0 });
            AssertTails(Mlines(document)[7], 0, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.0 });

            // 2 vs 4 negative scale on first (CJ_2v4_NEGSCALE)
            DrawMline(session, "STANDARD", -10.0, P(0, 900), P(40, 900));
            DrawMline(session, "S4", 10.0, P(50, 860), P(50, 940));
            Run(session, "MLEDIT", "CJ", P(10, 905), P(55, 930), Enter);

            AssertTails(Mlines(document)[8], 0, new[] { 0.0 }, new[] { 0.0, 40.0 });
            AssertTails(Mlines(document)[8], 1, new[] { 0.0, 10.0 }, Array.Empty<double>());
            AssertTails(Mlines(document)[9], 0, new[] { 5.0 }, new[] { -5.0 }, new[] { -5.0 }, new[] { -5.0 });
        }

        [Fact]
        public void CornerJoint_NarrowerWithFourOrMoreElements_KnownDifferenceFromAutoCAD2021()
        {
            // Measured in AutoCAD 2021 (measure4.utf8.txt & measure5.utf8.txt): the wider multiline matches AutoCAD
            // 2021 identically across all four cases, whereas on the narrower multiline when min(n, m) >= 4 OpenCAD2D
            // connects every inner element cleanly to its partner without AutoCAD's floating gaps / overshoots:
            // - P4vP5 left, P4 elem -4: AutoCAD stops at 47 (10mm gap to P5 -7 at x=57); OpenCAD2D extends +7 to x=57.
            // - P4vP5 right, P4 elem -4: AutoCAD stops at 47 (8mm overshoot past P5 +11 at x=39); OpenCAD2D stops at 39.
            // - P5vP6 left, P5 elem -7: AutoCAD extends +2 (10mm gap to P6 -12 at x=62); OpenCAD2D extends +12 to x=62.
            // - P4vP6 left, P4 elem -4: AutoCAD extends +2 (10mm gap to P6 -12 at x=62); OpenCAD2D extends +12 to x=62.
            CadDocument document = Blank();
            AddStyle(document, "P4", 1.7, 0.6, -0.4, -1.3);
            AddStyle(document, "P5", 2.3, 1.1, 0.3, -0.7, -1.9);
            AddStyle(document, "P6", 2.9, 1.8, 0.8, -0.2, -1.2, -2.4);
            CadCommandSession session = Start(document);

            // P4vP5 left turn
            DrawMline(session, "P4", 10.0, P(0, 0), P(100, 0));
            DrawMline(session, "P5", 10.0, P(50, -40), P(50, 40));
            Run(session, "-MLEDIT", "CJ", P(10, 6), P(47, 30), Enter);

            AssertTails(Mlines(document)[0], 0, new[] { 0.0, 27.0 }, new[] { 0.0, 39.0 }, new[] { 0.0 }, new[] { 0.0 });
            AssertTails(
                Mlines(document)[0],
                1,
                Array.Empty<double>(),
                Array.Empty<double>(),
                new[] { 0.0, 7.0 },
                new[] { 0.0, 19.0 }
            );
            AssertTails(
                Mlines(document)[1],
                0,
                new[] { 17.0 },
                new[] { 6.0 },
                new[] { -4.0 },
                new[] { -4.0 },
                new[] { -13.0 }
            );

            // P4vP5 right turn
            DrawMline(session, "P4", 10.0, P(0, 100), P(100, 100));
            DrawMline(session, "P5", 10.0, P(50, 60), P(50, 140));
            Run(session, "-MLEDIT", "CJ", P(10, 106), P(47, 70), Enter);

            AssertTails(Mlines(document)[2], 0, new[] { 0.0 }, new[] { 0.0 }, new[] { 0.0, 39.0 }, new[] { 0.0, 27.0 });
            AssertTails(
                Mlines(document)[2],
                1,
                new[] { 0.0, 19.0 },
                new[] { 0.0, 7.0 },
                Array.Empty<double>(),
                Array.Empty<double>()
            );
            AssertTails(
                Mlines(document)[3],
                0,
                new[] { 0.0, 27.0 },
                new[] { 0.0, 36.0 },
                new[] { 0.0 },
                new[] { 0.0 },
                new[] { 0.0 }
            );
            AssertTails(
                Mlines(document)[3],
                1,
                Array.Empty<double>(),
                Array.Empty<double>(),
                new[] { 0.0, 6.0 },
                new[] { 0.0, 6.0 },
                new[] { 0.0, 17.0 }
            );

            // P5vP6 left turn
            DrawMline(session, "P5", 10.0, P(0, 200), P(100, 200));
            DrawMline(session, "P6", 10.0, P(50, 160), P(50, 240));
            Run(session, "-MLEDIT", "CJ", P(10, 203), P(52, 230), Enter);

            AssertTails(
                Mlines(document)[4],
                1,
                Array.Empty<double>(),
                Array.Empty<double>(),
                new[] { 0.0, 2.0 },
                new[] { 0.0, 12.0 },
                new[] { 0.0, 24.0 }
            );
            AssertTails(
                Mlines(document)[5],
                0,
                new[] { 23.0 },
                new[] { 11.0 },
                new[] { 3.0 },
                new[] { 3.0 },
                new[] { -7.0 },
                new[] { -19.0 }
            );

            // P4vP6 left turn
            DrawMline(session, "P4", 10.0, P(0, 300), P(100, 300));
            DrawMline(session, "P6", 10.0, P(50, 260), P(50, 340));
            Run(session, "-MLEDIT", "CJ", P(10, 306), P(52, 330), Enter);

            AssertTails(
                Mlines(document)[6],
                1,
                Array.Empty<double>(),
                Array.Empty<double>(),
                new[] { 0.0, 12.0 },
                new[] { 0.0, 24.0 }
            );
            AssertTails(
                Mlines(document)[7],
                0,
                new[] { 17.0 },
                new[] { 6.0 },
                new[] { -4.0 },
                new[] { -4.0 },
                new[] { -4.0 },
                new[] { -13.0 }
            );
        }

        #endregion

        #region M2: MLEDIT control flow (Enter before first edit & Undo completely undone)

        [Theory]
        [InlineData("CC")]
        [InlineData("CS")]
        [InlineData("AV")]
        public void Mledit_EnterBeforeFirstEdit_ExitsCleanlyWithoutError(string option)
        {
            CadDocument document = Blank();
            Start(document, "CMLSCALE", "10", "MLINE", P(0, 0), P(100, 0), Enter);

            CadCommandSession session = Start(document, "MLEDIT", option, Enter);

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("2D point or option keyword required.", session.History);
        }

        [Fact]
        public void Mledit_UndoPrintsCompletelyUndoneAndRemovesUndoOptionWhenNoEditsRemain()
        {
            CadDocument document = Blank();
            Start(document, "CMLSCALE", "10", "CMLJUST", "1", "MLINE", P(0, 0), P(100, 0), Enter);

            // Single edit then Undo -> prints "Command has been completely undone." and drops [Undo].
            CadCommandSession session = Start(document, "MLEDIT", "CS", P(20, 5), P(40, 5));
            Assert.Equal("Select mline or [Undo]:", session.PromptText);

            Run(session, "U");

            Assert.Equal("Command has been completely undone.", session.History.Last());
            Assert.Equal("Select mline:", session.PromptText);
            AssertTails(Mlines(document)[0], 0, new[] { 0.0 }, new[] { 0.0 });

            Run(session, Enter);
            Assert.False(session.IsRunning);

            // Two edits: Undo takes back the second edit, keeps the first edit, does NOT print
            // "Command has been completely undone.", and drops [Undo] from the prompt (AutoCAD 2021
            // measure2.utf8.txt:965-1068 and measure.utf8.txt:1305-1313: a second U is refused).
            CadCommandSession multi = Start(document, "MLEDIT", "AV", P(25, 5), P(75, 5));
            Assert.Equal(4, Read(document, 0).Points.Count);

            Run(multi, "U");
            Assert.Equal(3, Read(document, 0).Points.Count);
            Assert.DoesNotContain("Command has been completely undone.", multi.History);
            Assert.Equal("Select mline:", multi.PromptText);

            Run(multi, "U");
            Assert.Equal(3, Read(document, 0).Points.Count);
            Assert.Equal("Select mline:", multi.PromptText);

            Run(multi, Enter);
            Assert.False(multi.IsRunning);

            // Failed edit (parallel mlines) then Undo -> prints "Command has been completely undone." and drops [Undo].
            Start(document, "MLINE", P(0, 40), P(100, 40), Enter);
            CadCommandSession failed = Start(document, "MLEDIT", "CC", P(20, 5), P(20, 45));
            Assert.Equal("These multilines do not intersect.", failed.History.Last());
            Assert.Equal("Select first mline or [Undo]:", failed.PromptText);

            Run(failed, "U");
            Assert.Equal("Command has been completely undone.", failed.History.Last());
            Assert.Equal("Select first mline:", failed.PromptText);
            Run(failed, Enter);
            Assert.False(failed.IsRunning);
        }

        #endregion

        #region L2: MLINE Undo at first point

        [Fact]
        public void Mline_UndoAtFirstPoint_IsAcceptedSilentlyAndKeepsStartPoint()
        {
            CadDocument document = Blank();
            CadCommandSession session = Start(document, "CMLJUST", "1", "CMLSCALE", "10", "MLINE", P(0, 0));
            Assert.Equal("Specify next point:", session.PromptText);

            int historyBefore = session.History.Count;
            Run(session, "_U");
            Assert.Equal("Specify next point:", session.PromptText);
            Assert.DoesNotContain(session.History.Skip(historyBefore), line =>
                line.Contains("2D point") || line.Contains("Invalid")
            );

            Run(session, "U");
            Assert.Equal("Specify next point:", session.PromptText);

            Run(session, "Undo");
            Assert.Equal("Specify next point:", session.PromptText);

            Run(session, P(10, 0), Enter);
            DxfMlineBuilder mline = Read(document, 0);
            Assert.Equal(new[] { P3(0, 0), P3(10, 0) }, mline.Points);

            // Undo back from 2nd point to 1st, then Undo again, then pick 30,0 -> (0,0)-(30,0).
            Start(document, "MLINE", P(0, 50), P(20, 50), "_U", "_U", P(30, 50), Enter);
            Assert.Equal(new[] { P3(0, 50), P3(30, 50) }, Read(document, 1).Points);

            // Undo at 1st point then Enter -> creates nothing.
            int countBefore = Mlines(document).Count;
            Start(document, "MLINE", P(0, 100), "_U", Enter);
            Assert.Equal(countBefore, Mlines(document).Count);

            // Close at 1st point is still refused with AutoCAD 2021's exact message and stays on "Specify next point:".
            CadCommandSession closeRefused = Start(document, "MLINE", P(0, 150), "_C");
            Assert.Contains("2D point or option keyword required.", closeRefused.History);
            Assert.Equal("Specify next point:", closeRefused.PromptText);
            Run(closeRefused, Esc);
        }

        #endregion
    }
}
