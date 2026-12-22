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
    /// The rows of Properties on an MTEXT's box, a multiline, a TOLERANCE, a table, a wipeout, a 2D solid, a spline and a
    /// hatch, as AutoCAD 2021 writes them (probed in its console, package rw1), and CHANGE on an annotative text.
    /// </summary>
    public class PropertiesOtherKindsRowsTests
    {
        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static CadPropertyRow Row(CadDocument document, DxfEntity entity, string label) =>
            Assert.Single(Rows(document, entity), r => r.Label == label);

        private static List<CadPropertyRow> Rows(CadDocument document, DxfEntity entity) =>
            CadProperties.Describe(document, null, new[] { entity.Handle }).Groups.SelectMany(g => g.Rows).ToList();

        private static void Set(CadDocument document, DxfEntity entity, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value);
            Assert.True(result.Succeeded, result.Message);
        }

        private static void Refused(CadDocument document, DxfEntity entity, string label, string value) =>
            Assert.False(CadPropertyEditor.Set(document, new[] { entity.Handle }, label, value).Succeeded);

        private static void Undo(CadDocument document) => Run(Session(document), "U");

        private static DxfMText MText(CadDocument document) =>
            Add(
                document,
                new DxfMText
                {
                    Location = new GeoPoint3(100, 120, 0),
                    TextHeight = 5.0,
                    Width = 60.0,
                    Contents = "Note one\\PNote two",
                }
            );

        [Fact]
        public void The_background_mask_and_the_text_frame_of_an_mtext_are_switched_one_at_a_time()
        {
            CadDocument document = Blank();
            DxfMText mtext = MText(document);
            Assert.Equal("No", Row(document, mtext, "Background mask").Value);
            Assert.Equal("No", Row(document, mtext, "Text frame").Value);

            Set(document, mtext, "Background mask", "Yes");
            Assert.True(mtext.BackgroundFill);
            Assert.False(mtext.ShowBorders);
            Assert.Equal(1.5, mtext.BackgroundScaleFactor, 9);

            Set(document, mtext, "Text frame", "Yes");
            Assert.True(mtext.BackgroundFill && mtext.ShowBorders);
            Set(document, mtext, "Background mask", "No");
            Assert.False(mtext.BackgroundFill);
            Assert.True(mtext.ShowBorders);
            Assert.Equal("Yes", Row(document, mtext, "Text frame").Value);

            Undo(document);
            Assert.True(Entity<DxfMText>(document, mtext.Handle).BackgroundFill);
            Refused(document, mtext, "Text frame", "maybe");
        }

        [Fact]
        public void The_defined_height_of_an_mtext_is_typed_and_nought_takes_it_off()
        {
            CadDocument document = Blank();
            DxfMText mtext = MText(document);
            Assert.Equal("0.0000", Row(document, mtext, "Defined height").Value);

            Set(document, mtext, "Defined height", "30");
            Assert.Equal(30.0, mtext.Height, 9);
            Assert.Equal(60.0, mtext.Width, 9);
            Set(document, mtext, "Defined height", "0");
            Assert.Equal(0.0, mtext.Height, 9);
            Refused(document, mtext, "Defined height", "-5");
        }

        private static DxfMText AnnotativeMText(CadDocument document, string current)
        {
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 2.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            document.Database.Cannoscale = "1:1";
            DxfMText mtext = MText(document);
            mtext.TextHeight = 2.5;
            mtext.Annotative = DxfAnnotativeStates.True;
            mtext.AddContext((DxfAnnotationScale)scales.GetContext("1:2"));
            document.Database.Cannoscale = current;
            return mtext;
        }

        private static double ContextHeight(CadDocument document, DxfMText mtext, int at) =>
            double.Parse(
                CadCommands.ReadContextValues(
                    CadCommands.ReadAnnotationScaleContexts(mtext)[at].Item,
                    "AcDbAnnotScaleObjectContextData",
                    new[] { 41 }
                )[41],
                System.Globalization.CultureInfo.InvariantCulture
            );

        [Fact]
        public void The_paper_defined_height_of_an_annotative_mtext_writes_the_current_scale()
        {
            CadDocument document = Blank();
            DxfMText mtext = AnnotativeMText(document, "1:2");

            Set(document, mtext, "Paper defined height", "10");
            Assert.Equal(0.0, ContextHeight(document, mtext, 0), 9);
            Assert.Equal(20.0, ContextHeight(document, mtext, 1), 9);
            Assert.Equal(0.0, mtext.Height, 9);
            Assert.Equal("10.0000", Row(document, mtext, "Paper defined height").Value);
            Assert.Equal("20.0000", Row(document, mtext, "Model defined height").Value);
            Assert.True(Row(document, mtext, "Model defined height").IsReadOnly);

            document.Database.Cannoscale = "1:1";
            Set(document, mtext, "Paper defined height", "7");
            Assert.Equal(7.0, ContextHeight(document, mtext, 0), 9);
            Assert.Equal(20.0, ContextHeight(document, mtext, 1), 9);
            Assert.Equal(7.0, mtext.Height, 9);
        }

        private static DxfUnknownEntity Mline(CadDocument document)
        {
            document.Database.Cmlscale = 1.0;
            Run(Session(document), "MLINE", P(560, 0), P(600, 0), P(600, 40), Enter);
            return Assert.Single(All<DxfUnknownEntity>(document.ModelSpace), e => e.DxfName == "MLINE");
        }

        /// <summary>The first parameter (41) of each element at each vertex.</summary>
        private static double[] Offsets(CadDocument document, DxfEntity mline)
        {
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            var found = new List<double>();
            bool inside = false;
            bool first = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    inside = lines[i + 1].Trim() == "MLINE";
                }
                else if (inside && code == "74")
                {
                    first = true;
                }
                else if (inside && code == "41" && first)
                {
                    found.Add(double.Parse(lines[i + 1], System.Globalization.CultureInfo.InvariantCulture));
                    first = false;
                }
            }

            return found.ToArray();
        }

        private static void Numbers(double[] expected, double[] actual)
        {
            Assert.Equal(expected.Length, actual.Length);

            for (int i = 0; i < expected.Length; i++)
            {
                Assert.InRange(actual[i] - expected[i], -1E-3, 1E-3);
            }
        }

        [Fact]
        public void A_multiline_has_its_own_name_and_rows()
        {
            CadDocument document = Blank();
            DxfUnknownEntity mline = Mline(document);

            Assert.Equal("MLine", CadProperties.KindOf(mline));
            Assert.Equal("STANDARD", Row(document, mline, "Mline style").Value);
            Assert.True(Row(document, mline, "Mline style").IsReadOnly);
            Assert.Equal("Top", Row(document, mline, "Mline justification").Value);
            Assert.Equal("1.0000", Row(document, mline, "Mline scale").Value);
        }

        [Fact]
        public void The_scale_and_justification_of_a_multiline_write_its_vertices_again()
        {
            CadDocument document = Blank();
            DxfUnknownEntity mline = Mline(document);

            Set(document, mline, "Mline scale", "5");
            Numbers(new[] { 0, -5, 0, -7.0711, 0, -5 }, Offsets(document, mline));
            Undo(document);
            Numbers(new[] { 0, -1, 0, -1.4142, 0, -1 }, Offsets(document, mline));

            Set(document, mline, "Mline justification", "Zero");
            Numbers(new[] { 0.5, -0.5, 0.7071, -0.7071, 0.5, -0.5 }, Offsets(document, mline));
            Set(document, mline, "Mline justification", "Bottom");
            Numbers(new[] { 1, 0, 1.4142, 0, 1, 0 }, Offsets(document, mline));
            Assert.Equal("Bottom", Row(document, mline, "Mline justification").Value);

            Set(document, mline, "Mline scale", "-2");
            Assert.Equal("-2.0000", Row(document, mline, "Mline scale").Value);
            Refused(document, mline, "Mline scale", "wide");
            Refused(document, mline, "Mline justification", "Middle");
            Refused(document, mline, "Mline style", "STANDARD");
        }

        [Fact]
        public void The_text_override_and_the_position_of_a_tolerance_are_typed()
        {
            CadDocument document = Blank();
            DxfTolerance frame = Add(
                document,
                new DxfTolerance { Location = new GeoPoint3(420, 220, 0), Text = "{\\Fgdt;j}%%v0.5" }
            );
            Assert.Equal("{\\Fgdt;j}%%v0.5", Row(document, frame, "Text override").Value);

            Set(document, frame, "Text override", "abc");
            Assert.Equal("abc", frame.Text);
            Set(document, frame, "Text override", "");
            Assert.Equal(string.Empty, frame.Text);
            Set(document, frame, "Position X", "430");
            Set(document, frame, "Position Y", "230");
            Set(document, frame, "Position Z", "7");
            Near(new GeoPoint3(430, 230, 7), frame.Location);
        }

        [Fact]
        public void The_position_of_a_table_is_its_insertion_point()
        {
            CadDocument document = Blank();
            DxfTable table = Add(document, new DxfTable(new GeoPoint3(260, 260, 0), 3, 2, 10.0, 30.0));
            Assert.Equal("260.0000", Row(document, table, "Insertion point X").Value);

            Set(document, table, "Insertion point X", "300");
            Set(document, table, "Insertion point Y", "310");
            Set(document, table, "Insertion point Z", "5");
            Near(new GeoPoint3(300, 310, 5), table.Position);
        }

        [Fact]
        public void The_width_and_height_of_a_wipeout_are_changed_one_at_a_time()
        {
            CadDocument document = Blank();
            Run(Session(document), "WIPEOUT", P(460, 60), P(500, 60), P(500, 90), P(460, 90), "C");
            DxfWipeout wipeout = Assert.Single(All<DxfWipeout>(document.ModelSpace));
            double height = wipeout.Height;
            Assert.Equal("460.0000", Row(document, wipeout, "Position X").Value);

            Set(document, wipeout, "Width", "80");
            Assert.Equal(80.0, wipeout.Width, 9);
            Assert.Equal(height, wipeout.Height, 9);
            Set(document, wipeout, "Height", "15");
            Assert.Equal(80.0, wipeout.Width, 9);
            Assert.Equal(15.0, wipeout.Height, 9);
            Set(document, wipeout, "Position X", "470");
            wipeout.GetOrientation(out GeoPoint3 origin, out _, out _);
            Assert.Equal(470.0, origin.X, 9);
            Refused(document, wipeout, "Width", "0");
            Refused(document, wipeout, "Width", "-4");
        }

        [Fact]
        public void The_elevation_of_a_2D_solid_moves_its_four_points()
        {
            CadDocument document = Blank();
            DxfSolid solid = Add(
                document,
                new DxfSolid(
                    new GeoPoint3(520, 80, 5),
                    new GeoPoint3(540, 80, 5),
                    new GeoPoint3(520, 100, 5),
                    new GeoPoint3(540, 100, 5)
                )
            );
            Assert.Equal("5.0000", Row(document, solid, "Elevation").Value);

            Set(document, solid, "Elevation", "12");

            for (short i = 0; i < 4; i++)
            {
                Assert.Equal(12.0, solid.GetPointAt(i).Z, 9);
            }
        }

        private static DxfSpline FitSpline(CadDocument document)
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(60, 50, 0),
                    new GeoPoint3(80, 80, 0),
                    new GeoPoint3(100, 50, 0),
                    new GeoPoint3(120, 80, 0),
                },
                3,
                0.0
            );
            return Add(document, spline);
        }

        /// <summary>The control points between the first and the last, x and y by turns.</summary>
        private static double[] Inner(DxfSpline spline) =>
            spline
                .ControlPoints.Skip(1)
                .Take(spline.ControlPoints.Count - 2)
                .SelectMany(p => new[] { p.X, p.Y })
                .ToArray();

        [Fact]
        public void A_fit_spline_has_the_rows_of_its_fit_data()
        {
            CadDocument document = Blank();
            DxfSpline spline = FitSpline(document);
            Numbers(new[] { 66.6667, 66.6667, 80, 100, 100, 30, 113.3333, 63.3333 }, Inner(spline));

            Assert.Equal("Fit", Row(document, spline, "Method").Value);
            Assert.False(Row(document, spline, "Method").IsReadOnly);
            Assert.Equal("Chord", Row(document, spline, "Knot parameterization").Value);
            Assert.Equal("0.0000", Row(document, spline, "Fit tolerance").Value);
            Assert.Equal("0.0000", Row(document, spline, "Start X tangent vector").Value);
            Assert.Equal("0.0000", Row(document, spline, "End Z tangent vector").Value);
        }

        [Fact]
        public void The_knots_and_tangents_of_a_fit_spline_fit_it_again()
        {
            CadDocument document = Blank();
            DxfSpline spline = FitSpline(document);

            Set(document, spline, "Knot parameterization", "Uniform");
            Numbers(new[] { 1.0, 2.0, 3.0 }, spline.Knots.Skip(4).Take(3).ToArray());
            Set(document, spline, "Knot parameterization", "Square root");
            Numbers(new[] { 6.0046, 12.0092, 18.0139 }, spline.Knots.Skip(4).Take(3).ToArray());
            Set(document, spline, "Knot parameterization", "Chord");
            Numbers(new[] { 66.6667, 66.6667, 80, 100, 100, 30, 113.3333, 63.3333 }, Inner(spline));

            Set(document, spline, "Start X tangent vector", "1");
            Numbers(new[] { 72.0185, 50, 77.5299, 107.692, 100.618, 28.0769, 113.539, 62.6923 }, Inner(spline));
            Set(document, spline, "Start X tangent vector", "0");
            Numbers(new[] { 66.6667, 66.6667, 80, 100, 100, 30, 113.3333, 63.3333 }, Inner(spline));
            Set(document, spline, "End Y tangent vector", "-2");
            Numbers(new[] { 66.9231, 68.2322, 80.7692, 104.697, 96.9231, 11.2137, 120, 104.037 }, Inner(spline));

            // The library writes a fit tolerance and does not fit to it: the row is read only, and so are the others of such a spline.
            Assert.True(Row(document, spline, "Fit tolerance").IsReadOnly);
            Refused(document, spline, "Fit tolerance", "0.5");
            Refused(document, spline, "Knot parameterization", "Custom");
            DxfFitData data = spline.FitData;
            data.FitTolerance = 0.5;
            spline.FitData = data;
            Assert.True(Row(document, spline, "Knot parameterization").IsReadOnly);
            Refused(document, spline, "Knot parameterization", "Uniform");
            Refused(document, spline, "Start X tangent vector", "1");
        }

        [Fact]
        public void Method_Control_vertices_takes_the_fit_data_off_and_the_row_is_then_read_only()
        {
            CadDocument document = Blank();
            DxfSpline spline = FitSpline(document);

            Set(document, spline, "Method", "Control vertices");
            Assert.False(spline.HasFitData);
            Numbers(new[] { 66.6667, 66.6667, 80, 100, 100, 30, 113.3333, 63.3333 }, Inner(spline));
            Assert.True(Row(document, spline, "Method").IsReadOnly);
            Assert.DoesNotContain(Rows(document, spline), r => r.Label == "Fit tolerance");
            Refused(document, spline, "Method", "Fit");
            Refused(document, spline, "Fit tolerance", "1");
        }

        [Fact]
        public void Closed_closes_and_opens_a_spline_as_SPLINEDIT_does()
        {
            CadDocument document = Blank();
            DxfSpline spline = FitSpline(document);

            Set(document, spline, "Closed", "Yes");
            Assert.True(spline.Closed);
            Assert.Equal(5, spline.NumFitPoints);
            Assert.Equal("Yes", Row(document, spline, "Closed").Value);
            Set(document, spline, "Closed", "No");
            Assert.False(spline.Closed);
        }

        [Fact]
        public void Associative_is_switched_off_a_hatch_and_not_on_again()
        {
            CadDocument document = Blank();
            Run(Session(document), "RECTANG", P(0, 0), P(40, 30));
            DxfPolyline boundary = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(Session(document), "-HATCH", "S", new[] { boundary.Handle }, Enter, Enter);
            DxfHatch hatch = Assert.Single(All<DxfHatch>(document.ModelSpace));
            Assert.True(hatch.Associative);
            Assert.False(Row(document, hatch, "Associative").IsReadOnly);

            Set(document, hatch, "Associative", "No");
            Assert.False(hatch.Associative);
            Assert.False(Row(document, hatch, "Associative").IsReadOnly);
            Refused(document, hatch, "Associative", "Yes");
        }

        [Fact]
        public void CHANGE_leaves_the_height_of_an_annotative_text_of_a_fixed_height_style()
        {
            CadDocument document = Blank();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );
            scales.AddContext(
                new DxfAnnotationScale
                {
                    Name = "1:2",
                    PaperUnits = 1,
                    DrawingUnits = 2,
                }
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "S3",
                    FileName = "romans.shx",
                    TextSize = 2.5,
                }
            );
            document.Database.TextStyleTable["S3"].Annotative = DxfAnnotativeStates.True;
            document.Database.Cannoscale = "1:2";
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    TextString = "fixed two",
                    Height = 5.0,
                    TextStyleName = "S3",
                }
            );
            text.Annotative = DxfAnnotativeStates.True;

            // Change point, insertion point, style, rotation and text, all left as they are.
            Run(Session(document), "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, Enter, Enter, Enter);

            Assert.Equal(5.0, Entity<DxfDBText>(document, text.Handle).Height, 9);
        }

        /// <summary>The group codes of the MTEXT record the drawing is written with, those of a fill and a frame alone.</summary>
        private static string FillCodes(CadDocument document)
        {
            string[] lines = document.Database.ToText().Replace("\r\n", "\n").Split('\n');
            var found = new List<int>();
            bool inside = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int code = int.Parse(lines[i], System.Globalization.CultureInfo.InvariantCulture);

                if (code == 0)
                {
                    inside = lines[i + 1].Trim() == "MTEXT";
                }
                else if (
                    inside && (code == 90 || code == 63 || code == 45 || code == 441 || code == 421 || code == 431)
                )
                {
                    found.Add(code);
                }
            }

            return string.Join(" ", found.OrderBy(c => c));
        }

        [Fact]
        public void The_record_of_an_mtext_holds_its_mask_and_frame_and_nothing_of_them_when_both_are_off()
        {
            CadDocument document = Blank();
            DxfMText mtext = MText(document);
            Assert.Equal(string.Empty, FillCodes(document));

            Set(document, mtext, "Background mask", "Yes");
            Assert.Equal("45 63 90 441", FillCodes(document));
            Set(document, mtext, "Background mask", "No");
            Assert.Equal(string.Empty, FillCodes(document));
        }

        [Fact]
        public void The_record_of_a_framed_mtext_holds_nothing_of_the_frame_when_it_is_off()
        {
            CadDocument document = Blank();
            DxfMText mtext = MText(document);

            Set(document, mtext, "Text frame", "Yes");
            Assert.Equal("90", FillCodes(document));
            Set(document, mtext, "Background mask", "Yes");
            Set(document, mtext, "Text frame", "No");
            Set(document, mtext, "Background mask", "No");
            Assert.Equal(string.Empty, FillCodes(document));
        }

        /// <summary>A fit spline of five points, closed by Properties.</summary>
        private static DxfSpline ClosedFitSpline(CadDocument document)
        {
            var spline = new DxfSpline();
            spline.FitData = new DxfFitData(
                new[]
                {
                    new GeoPoint3(1100, 1000, 0),
                    new GeoPoint3(1120, 1060, 0),
                    new GeoPoint3(1160, 1080, 0),
                    new GeoPoint3(1200, 1050, 0),
                    new GeoPoint3(1210, 1010, 0),
                },
                3,
                0.0
            );
            Add(document, spline);
            Set(document, spline, "Closed", "Yes");
            return spline;
        }

        [Fact]
        public void A_tangent_typed_on_a_spline_closed_by_Closed_is_kept()
        {
            CadDocument document = Blank();
            DxfSpline spline = ClosedFitSpline(document);
            Numbers(
                new[]
                {
                    1081.571146,
                    1010.238252,
                    1114.722035,
                    1062.580882,
                    1161.477835,
                    1089.867894,
                    1202.262160,
                    1055.685826,
                    1226.755010,
                    979.356305,
                    1132.184609,
                    982.119662,
                },
                Inner(spline)
            );

            Set(document, spline, "Start X tangent vector", "3");
            Assert.Equal("3.0000", Row(document, spline, "Start X tangent vector").Value);
            Numbers(
                new[]
                {
                    1163.245553,
                    1010.238252,
                    1088.431069,
                    1062.580882,
                    1168.303960,
                    1089.867894,
                    1200.763544,
                    1055.685826,
                    1227.888347,
                    979.356305,
                    1132.184609,
                    982.119662,
                },
                Inner(spline)
            );
        }

        [Fact]
        public void The_end_tangent_of_a_spline_closed_by_Closed_is_its_own()
        {
            CadDocument document = Blank();
            DxfSpline spline = ClosedFitSpline(document);

            Set(document, spline, "End Y tangent vector", "-2");
            Numbers(
                new[]
                {
                    1081.571146,
                    1010.238252,
                    1114.722035,
                    1062.877242,
                    1161.477835,
                    1089.117437,
                    1202.262160,
                    1058.641248,
                    1226.755010,
                    964.298336,
                    1132.184609,
                    1073.635740,
                },
                Inner(spline)
            );
        }

        /// <summary>AutoCAD 2021's closed spline of the control points (0, 0) (30, 90) (90, 90) (120, 30): clamped, one span more.</summary>
        private static DxfSpline ClampedClosedSpline(CadDocument document) =>
            Add(
                document,
                new DxfSpline(
                    3,
                    false,
                    true,
                    false,
                    new[]
                    {
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(30, 90, 0),
                        new GeoPoint3(90, 90, 0),
                        new GeoPoint3(120, 30, 0),
                        new GeoPoint3(480, -690, 0),
                        new GeoPoint3(-360, -1080, 0),
                        new GeoPoint3(0, 0, 0),
                    },
                    new[] { 0.0, 0, 0, 0, 1, 1, 1, 124.693168, 124.693168, 124.693168, 124.693168 },
                    null,
                    1E-10,
                    1E-10
                )
            );

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_clamped_closed_spline_of_control_points_is_opened(bool command)
        {
            CadDocument document = Blank();
            DxfSpline spline = ClampedClosedSpline(document);
            Assert.True(spline.Closed);

            if (command)
            {
                Run(Session(document), "SPLINEDIT", new[] { spline.Handle }, "O", Enter);
            }
            else
            {
                Set(document, spline, "Closed", "No");
            }

            DxfSpline opened = Entity<DxfSpline>(document, spline.Handle);
            Assert.False(opened.Closed);
            Assert.Equal(4, opened.ControlPoints.Count);
            Near(new GeoPoint3(120, 30, 0), opened.ControlPoints[3], 1E-6);
        }

        /// <summary>An annotative text 2.5 high on paper at the scales 1:1, its default, and 1:2, which is current.</summary>
        private static DxfDBText AnnotativeText(CadDocument document)
        {
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 2.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + d.ToString("0"),
                        PaperUnits = 1,
                        DrawingUnits = d,
                    }
                );
            }

            document.Database.Cannoscale = "1:1";
            DxfDBText text = Add(document, new DxfDBText { TextString = "free", Height = 2.5 });
            text.Annotative = DxfAnnotativeStates.True;
            text.AddContext((DxfAnnotationScale)scales.GetContext("1:2"));
            document.Database.Cannoscale = "1:2";
            return text;
        }

        private static void TextStyle(CadDocument document, string name, double height, bool annotative)
        {
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = name,
                    FileName = "romans.shx",
                    TextSize = height,
                }
            );

            if (annotative)
            {
                document.Database.TextStyleTable[name].Annotative = DxfAnnotativeStates.True;
            }
        }

        /// <summary>The paper and model heights Properties shows of a text.</summary>
        private static string Heights(CadDocument document, DxfEntity text)
        {
            DxfEntity now = Entity<DxfDBText>(document, text.Handle);
            return Row(document, now, "Paper text height").Value + " " + Row(document, now, "Model text height").Value;
        }

        [Fact]
        public void CHANGE_keeps_the_height_of_an_annotative_text_of_a_plain_fixed_height_style()
        {
            CadDocument document = Blank();
            DxfDBText text = AnnotativeText(document);
            TextStyle(document, "NF", 7.0, false);
            text.TextStyleName = "NF";

            Run(Session(document), "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, Enter, Enter, Enter);

            Assert.Equal("2.5000 5.0000", Heights(document, text));
        }

        [Fact]
        public void CHANGE_asks_the_height_of_an_annotative_text_on_the_model()
        {
            CadDocument document = Blank();
            DxfDBText text = AnnotativeText(document);
            CadCommandSession session = Run(
                Session(document),
                "CHANGE",
                new[] { text.Handle },
                Enter,
                Enter,
                Enter,
                Enter
            );
            Assert.Equal("Specify new height <5.0000>:", session.PromptText);

            Run(session, "8", Enter, Enter);

            Assert.Equal("4.0000 8.0000", Heights(document, text));
            Assert.True(document.Undo());
            Assert.Equal("2.5000 5.0000", Heights(document, text));
        }

        [Theory]
        [InlineData("SA", 0.0, true, "2.5000 5.0000", true)]
        [InlineData("PL", 0.0, false, "2.5000 5.0000", true)]
        [InlineData("SF", 3.0, true, "1.5000 3.0000", false)]
        [InlineData("NF", 7.0, false, "3.5000 7.0000", false)]
        public void CHANGE_to_another_style_leaves_an_annotative_text_annotative(
            string style,
            double height,
            bool annotative,
            string heights,
            bool asks
        )
        {
            CadDocument document = Blank();
            DxfDBText text = AnnotativeText(document);
            TextStyle(document, style, height, annotative);

            CadCommandSession session = Run(
                Session(document),
                "CHANGE",
                new[] { text.Handle },
                Enter,
                Enter,
                Enter,
                style
            );
            Assert.Equal(asks, session.PromptText.StartsWith("Specify new height", StringComparison.Ordinal));
            Run(session, asks ? new[] { Enter, Enter, Enter } : new[] { Enter, Enter });

            DxfDBText now = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(DxfAnnotativeStates.True, now.Annotative);
            Assert.Equal(style, now.TextStyleName);
            Assert.Equal(heights, Heights(document, text));
        }

        [Theory]
        [InlineData("SF", 3.0, true, false, 3.0)]
        [InlineData("SA", 0.0, true, false, 5.0)]
        [InlineData("NF", 7.0, false, false, 7.0)]
        [InlineData("SF", 3.0, true, true, 3.0)]
        [InlineData("SA", 0.0, true, true, 5.0)]
        [InlineData("NF", 7.0, false, true, 7.0)]
        public void CHANGE_to_another_style_leaves_a_plain_text_plain(
            string style,
            double height,
            bool annotative,
            bool definition,
            double expected
        )
        {
            CadDocument document = Blank();
            AnnotativeText(document);
            TextStyle(document, style, height, annotative);
            DxfDBText text = definition
                ? Add(document, new DxfAttributeDefinition { Tag = "TAG", Height = 5.0 })
                : Add(document, new DxfDBText { TextString = "plain", Height = 5.0 });

            CadCommandSession session = Run(
                Session(document),
                "CHANGE",
                new[] { text.Handle },
                Enter,
                Enter,
                Enter,
                style
            );

            if (height == 0.0)
            {
                Assert.Equal("Specify new height <5.0000>:", session.PromptText);
                Run(session, Enter);
            }

            // Rotation, then the words; a definition asks its tag and prompt before them.
            Run(session, definition ? new[] { Enter, Enter, Enter, Enter } : new[] { Enter, Enter });

            var now = Entity<DxfDBText>(document, text.Handle);
            Assert.NotEqual(DxfAnnotativeStates.True, now.Annotative);
            Assert.Equal(style, now.TextStyleName);
            Assert.Equal(expected, now.Height, 9);
        }

        [Fact]
        public void Associative_is_switched_off_the_one_of_two_hatches_that_is()
        {
            CadDocument document = Blank();
            Run(Session(document), "RECTANG", P(0, 0), P(40, 30));
            DxfPolyline boundary = Assert.Single(All<DxfPolyline>(document.ModelSpace));
            Run(Session(document), "-HATCH", "S", new[] { boundary.Handle }, Enter, Enter);
            Run(Session(document), "-HATCH", "S", new[] { boundary.Handle }, Enter, Enter);
            List<DxfHatch> hatches = All<DxfHatch>(document.ModelSpace);
            Assert.Equal(2, hatches.Count);
            Set(document, hatches[1], "Associative", "No");

            CadEditResult result = CadPropertyEditor.Set(
                document,
                hatches.Select(h => h.Handle).ToArray(),
                "Associative",
                "No"
            );

            Assert.True(result.Succeeded, result.Message);
            Assert.All(All<DxfHatch>(document.ModelSpace), h => Assert.False(h.Associative));
        }

        [Fact]
        public void A_multiline_on_a_locked_layer_is_refused_by_its_name()
        {
            CadDocument document = Blank();
            DxfUnknownEntity mline = Mline(document);
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel", IsLocked = true });
            mline.Layer = "Steel";

            CadEditResult result = CadPropertyEditor.Set(document, new[] { mline.Handle }, "Mline scale", "5");

            Assert.Equal("The multiline " + mline.Handle + " is on a locked layer.", result.Message);
        }
    }
}
