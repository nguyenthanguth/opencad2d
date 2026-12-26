using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Properties panel for the kinds that showed the General group alone (a point, a spline, an xline, a ray, a 2D solid, a
    /// wipeout, a leader, a table, an attribute definition), the rows a circle, a line, an arc and a text lacked, and the rows
    /// of no selection that looked editable and refused every value.
    /// </summary>
    public class PropertiesOtherKindsTests
    {
        private static List<CadPropertyGroup> Groups(CadDocument document, string handle) =>
            CadProperties.Describe(document, null, new[] { handle }).Groups.ToList();

        private static CadPropertyRow Row(CadDocument document, string handle, string label) =>
            Groups(document, handle).SelectMany(g => g.Rows).Single(r => r.Label == label);

        private static string Shown(CadDocument document, string handle, string label) =>
            Row(document, handle, label).Value;

        private static string[] Labels(CadDocument document, string handle, string group) =>
            Groups(document, handle).Single(g => g.Title == group).Rows.Select(r => r.Label).ToArray();

        private static T Add<T>(CadDocument document, T entity)
            where T : DxfEntity
        {
            document.Database.ModelSpace.AppendEntity(entity);
            return entity;
        }

        private static void Set(CadDocument document, string handle, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        private static string Refused(CadDocument document, string handle, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, label, value);
            Assert.False(result.Succeeded, label + " was taken.");
            return result.Message;
        }

        [Fact]
        public void APointShowsItsPosition_AndTheRowsMoveItAsOneUndoStepEach()
        {
            CadDocument document = Blank();
            DxfDBPoint point = Add(document, new DxfDBPoint(new GeoPoint3(50, 50, 0)));

            Assert.Equal(
                new[] { "Position X", "Position Y", "Position Z" },
                Labels(document, point.Handle, "Geometry")
            );
            Assert.Equal("50.0000", Shown(document, point.Handle, "Position X"));
            Assert.False(Row(document, point.Handle, "Position X").IsReadOnly);

            Set(document, point.Handle, "Position X", "80");
            Near(new GeoPoint3(80, 50, 0), Entity<DxfDBPoint>(document, point.Handle).Position);
            Assert.Equal("Properties", document.NextUndo.Name);

            Set(document, point.Handle, "Position Z", "7.5");
            Near(new GeoPoint3(80, 50, 7.5), Entity<DxfDBPoint>(document, point.Handle).Position);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Near(new GeoPoint3(50, 50, 0), Entity<DxfDBPoint>(document, point.Handle).Position);
            Assert.Equal("Position X is a number.", Refused(document, point.Handle, "Position X", "abc"));
        }

        [Fact]
        public void ASplineShowsItsPointsDegreeAndLength_ReadOnly_AndMethodAndClosed()
        {
            CadDocument document = Blank();
            DxfSpline spline = Add(
                document,
                new DxfSpline(
                    2,
                    false,
                    false,
                    false,
                    new[] { new GeoPoint3(0, 0, 0), new GeoPoint3(50, 100, 0), new GeoPoint3(100, 0, 0) },
                    new[] { 0.0, 0, 0, 1, 1, 1 },
                    null,
                    0,
                    0
                )
            );

            Assert.Equal("3", Shown(document, spline.Handle, "Control points"));
            Assert.Equal("0", Shown(document, spline.Handle, "Fit points"));
            Assert.Equal("2", Shown(document, spline.Handle, "Degree"));
            Assert.Equal("No", Shown(document, spline.Handle, "Closed"));
            Assert.Equal("Control vertices", Shown(document, spline.Handle, "Method"));
            Assert.True(double.Parse(Shown(document, spline.Handle, "Length")) > 100.0);

            foreach (string label in new[] { "Control points", "Fit points", "Degree", "Length" })
            {
                Assert.True(Row(document, spline.Handle, label).IsReadOnly, label);
            }

            Assert.Contains("cannot be set here", Refused(document, spline.Handle, "Degree", "3"));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AnXlineAndARayShowBasepointSecondPointAndDirection_AndTheyAreSetAsOneUndoStepEach(bool ray)
        {
            CadDocument document = Blank();
            DxfEntity line = ray
                ? Add(document, new DxfRay { BasePoint = new GeoPoint3(10, 20, 0), UnitDir = new GeoVector3(1, 0, 0) })
                : (DxfEntity)Add(
                    document,
                    new DxfXline { BasePoint = new GeoPoint3(10, 20, 0), UnitDir = new GeoVector3(1, 0, 0) }
                );
            GeoPoint3 Base() =>
                ray
                    ? Entity<DxfRay>(document, line.Handle).BasePoint
                    : Entity<DxfXline>(document, line.Handle).BasePoint;
            GeoVector3 Dir() =>
                ray ? Entity<DxfRay>(document, line.Handle).UnitDir : Entity<DxfXline>(document, line.Handle).UnitDir;

            Assert.Equal(
                new[]
                {
                    "Basepoint X",
                    "Basepoint Y",
                    "Basepoint Z",
                    "Second point X",
                    "Second point Y",
                    "Second point Z",
                    "Direction vector X",
                    "Direction vector Y",
                    "Direction vector Z",
                },
                Labels(document, line.Handle, "Geometry")
            );
            Assert.Equal("10.0000", Shown(document, line.Handle, "Basepoint X"));
            Assert.Equal("11.0000", Shown(document, line.Handle, "Second point X"));
            Assert.Equal("1.0000", Shown(document, line.Handle, "Direction vector X"));

            Set(document, line.Handle, "Basepoint X", "40");
            Near(new GeoPoint3(40, 20, 0), Base());
            Assert.Equal(1.0, Dir().X, 9);

            Set(document, line.Handle, "Second point Y", "120");
            Assert.Equal(Math.Sqrt(1.0 / (1.0 + 100.0 * 100.0)) * 1.0, Dir().X, 9);
            Assert.Equal(100.0 * Math.Sqrt(1.0 / (1.0 + 100.0 * 100.0)), Dir().Y, 9);

            Assert.True(document.Undo());
            Assert.Equal(1.0, Dir().X, 9);
            Assert.True(document.Undo());
            Near(new GeoPoint3(10, 20, 0), Base());

            Set(document, line.Handle, "Direction vector Y", "1");
            Assert.Equal(Math.Sqrt(0.5), Dir().X, 9);
            Assert.Equal(Math.Sqrt(0.5), Dir().Y, 9);
            Assert.True(document.Undo());

            Assert.Contains("base point", Refused(document, line.Handle, "Second point X", "10"));
            Assert.Contains("length", Refused(document, line.Handle, "Direction vector X", "0"));
        }

        [Fact]
        public void A2DSolidShowsItsCurrentVertex_AndTheVertexRowsMoveThatCorner()
        {
            CadDocument document = Blank();
            DxfSolid solid = Add(
                document,
                new DxfSolid(
                    new GeoPoint3(0, 0, 0),
                    new GeoPoint3(100, 0, 0),
                    new GeoPoint3(0, 50, 0),
                    new GeoPoint3(100, 50, 0)
                )
            );

            Assert.Equal(
                new[] { "Current vertex", "Vertex X", "Vertex Y", "Vertex Z", "Elevation" },
                Labels(document, solid.Handle, "Geometry")
            );
            Assert.Equal("1", Shown(document, solid.Handle, "Current vertex"));
            Assert.Equal("0.0000", Shown(document, solid.Handle, "Vertex X"));

            // Current vertex is no edit of the drawing: it steps the corner the rows show.
            Set(document, solid.Handle, "Current vertex", "3");
            Assert.Equal("3", Shown(document, solid.Handle, "Current vertex"));
            Assert.Equal("50.0000", Shown(document, solid.Handle, "Vertex Y"));

            Set(document, solid.Handle, "Vertex Y", "60");
            Near(new GeoPoint3(0, 60, 0), Entity<DxfSolid>(document, solid.Handle).GetPointAt(2));
            Near(new GeoPoint3(0, 0, 0), Entity<DxfSolid>(document, solid.Handle).GetPointAt(0));
            Assert.Equal("Properties", document.NextUndo.Name);

            Assert.True(document.Undo());
            Near(new GeoPoint3(0, 50, 0), Entity<DxfSolid>(document, solid.Handle).GetPointAt(2));
            Assert.Equal(
                "Current vertex is a whole number from 1.",
                Refused(document, solid.Handle, "Current vertex", "0")
            );
        }

        [Fact]
        public void AWipeoutShowsItsBoundaryAndFrame_ReadOnly()
        {
            CadDocument document = Blank();
            var wipeout = new DxfWipeout();
            wipeout.SetFrom(
                new[]
                {
                    new GeoPoint2(0, 0),
                    new GeoPoint2(40, 0),
                    new GeoPoint2(40, 30),
                    new GeoPoint2(0, 30),
                    new GeoPoint2(0, 0),
                },
                new GeoVector3(0, 0, 1)
            );
            Add(document, wipeout);

            Assert.Equal("4", Shown(document, wipeout.Handle, "Vertices"));
            Assert.Equal("Yes", Shown(document, wipeout.Handle, "Frame"));
            Assert.Equal("Yes", Shown(document, wipeout.Handle, "Show clipped"));

            foreach (string label in new[] { "Vertices", "Frame", "Show clipped" })
            {
                Assert.True(Row(document, wipeout.Handle, label).IsReadOnly, label);
            }
        }

        [Fact]
        public void ALeaderShowsItsDimStyleTypeArrowAndArrowSize_AndTheyAreSetAsOneUndoStepEach()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 50), P(10, 60), P(20, 60), Enter, "Hi", Enter);
            DxfLeader leader = Assert.Single(All<DxfLeader>(document.ModelSpace));
            string handle = leader.Handle;

            Assert.Equal(new[] { "Dim style", "Type" }, Labels(document, handle, "Misc").Take(2).ToArray());
            Assert.Equal(
                new[] { "Arrow", "Arrow size", "Dim line lineweight", "Dim line color" },
                Labels(document, handle, "Lines & Arrows")
            );
            Assert.Equal("Straight", Shown(document, handle, "Type"));
            Assert.Equal("Closed filled", Shown(document, handle, "Arrow"));
            Assert.Equal(leader.DimensionStyleName, Shown(document, handle, "Dim style"));

            Set(document, handle, "Arrow size", "5");
            Assert.Equal(5.0, Entity<DxfLeader>(document, handle).Dimasz, 9);
            Set(document, handle, "Type", "Spline");
            Assert.True(Entity<DxfLeader>(document, handle).IsSplined);
            Set(document, handle, "Arrow", "Dot");
            Assert.Equal("Dot", Shown(document, handle, "Arrow"));
            Assert.Equal("Properties", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Equal("Closed filled", Shown(document, handle, "Arrow"));
            Assert.True(document.Undo());
            Assert.False(Entity<DxfLeader>(document, handle).IsSplined);
            Assert.True(document.Undo());
            Assert.NotEqual(5.0, Entity<DxfLeader>(document, handle).Dimasz);

            Assert.Contains("number above nought", Refused(document, handle, "Arrow size", "0"));
            Assert.Contains("Spline", Refused(document, handle, "Type", "Curvy"));
            Assert.Contains("Dimension style", Refused(document, handle, "Dim style", "Nowhere"));
        }

        [Fact]
        public void ATableShowsItsStyleDirectionRowsColumnsWidthAndHeight_AndWidthAndStyleAreSet()
        {
            var database = new DxfDatabase("AC1032");
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 3, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "table.dxf");
            Assert.True(CadTableStyleEditor.Add(document, "Notes", null).Succeeded);
            string handle = table.Handle;

            Assert.Equal(
                new[] { "Table style", "Direction", "Rows", "Columns", "Table width", "Table height" },
                Labels(document, handle, "Table")
            );
            Assert.Equal("Down", Shown(document, handle, "Direction"));
            Assert.Equal("2", Shown(document, handle, "Rows"));
            Assert.Equal("3", Shown(document, handle, "Columns"));
            Assert.Equal("90.0000", Shown(document, handle, "Table width"));
            Assert.Equal("18.0000", Shown(document, handle, "Table height"));
            Assert.Contains("Notes", Row(document, handle, "Table style").Choices);

            foreach (string label in new[] { "Direction", "Rows", "Columns" })
            {
                Assert.True(Row(document, handle, label).IsReadOnly, label);
            }

            Set(document, handle, "Table width", "120");
            Assert.Equal(120.0, Entity<DxfTable>(document, handle).Width, 6);
            Assert.Equal(40.0, Entity<DxfTable>(document, handle).ColumnWidth(1), 6);
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(90.0, Entity<DxfTable>(document, handle).Width, 6);

            Set(document, handle, "Table style", "Notes");
            Assert.Equal("Notes", Entity<DxfTable>(document, handle).TableStyleName);
            Assert.True(document.Undo());
            Assert.NotEqual("Notes", Entity<DxfTable>(document, handle).TableStyleName);

            Assert.Contains("number above nought", Refused(document, handle, "Table width", "-5"));
            Assert.Contains("Table style", Refused(document, handle, "Table style", "Nope"));
        }

        [Fact]
        public void TheHeightOfATableScalesItsRows_NeverBelowTheirWords_AndATableOfNoWidthOrHeightIsRefused()
        {
            var database = new DxfDatabase("AC1032");
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 3, 9.0, 30.0);
            database.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(database, "table.dxf");
            string handle = table.Handle;

            Set(document, handle, "Table height", "36");
            Assert.Equal(36.0, Entity<DxfTable>(document, handle).Height, 6);
            Assert.Equal(18.0, Entity<DxfTable>(document, handle).RowHeight(0), 6);
            Assert.Equal("36.0000", Shown(document, handle, "Table height"));
            Assert.Equal(90.0, Entity<DxfTable>(document, handle).Width, 6);
            Assert.Equal("Properties", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(18.0, Entity<DxfTable>(document, handle).Height, 6);

            // A row is never lower than its words: a height far below them is taken as far as they allow.
            Set(document, handle, "Table height", "1");
            double least = Entity<DxfTable>(document, handle).Height;
            Assert.True(least > 1.0, "The height of the table is " + least);
            Assert.True(document.Undo());
            Assert.Equal(18.0, Entity<DxfTable>(document, handle).Height, 6);

            Assert.Contains("number above nought", Refused(document, handle, "Table height", "0"));

            // A table read from a file whose columns have no width has none to scale: refused in words, nothing written.
            var flat = new DxfTable(new GeoPoint3(0, 100, 0), 1, 1, 9.0, 30.0);
            var other = new DxfDatabase("AC1032");
            other.ModelSpace.AppendEntity(flat);
            string text = Regex.Replace(other.ToText(), @"(\r?\n\s*142\r?\n)\s*30(\.0+)?(\r?\n)", "${1}0.0${3}");
            Assert.NotEqual(other.ToText(), text);
            CadDocument again = CadDocument.From(DxfDatabase.Parse(text), "flat.dxf");
            DxfTable read = All<DxfTable>(again.ModelSpace).Single();
            Assert.Equal(0.0, read.Width, 9);
            Assert.Contains("no width", Refused(again, read.Handle, "Table width", "50"));
            Assert.Equal(0.0, Entity<DxfTable>(again, read.Handle).Width, 9);
        }

        [Fact]
        public void AnAttributeDefinitionShowsItsTagPromptAndModes_AndTheyAreSet()
        {
            CadDocument document = Blank();
            DxfAttributeDefinition definition = Add(
                document,
                new DxfAttributeDefinition(new GeoPoint3(0, 5, 0), "1", "NO", "Number", null)
            );
            string handle = definition.Handle;

            Assert.Equal(new[] { "Tag", "Prompt", "Contents" }, Labels(document, handle, "Text").Take(3).ToArray());
            Assert.Equal("NO", Shown(document, handle, "Tag"));
            Assert.Equal("Number", Shown(document, handle, "Prompt"));
            Assert.Equal("No", Shown(document, handle, "Invisible"));
            Assert.Equal("No", Shown(document, handle, "Constant"));

            Set(document, handle, "Tag", "id");
            Assert.Equal("ID", Entity<DxfAttributeDefinition>(document, handle).Tag);
            Assert.Equal("ID", Shown(document, handle, "Tag"));
            Set(document, handle, "Prompt", "Part number");
            Assert.Equal("Part number", Entity<DxfAttributeDefinition>(document, handle).Prompt);
            Set(document, handle, "Invisible", "Yes");
            Assert.True(Entity<DxfAttributeDefinition>(document, handle).Invisible);
            Set(document, handle, "Constant", "Yes");
            Assert.True(Entity<DxfAttributeDefinition>(document, handle).Constant);

            Assert.True(document.Undo());
            Assert.False(Entity<DxfAttributeDefinition>(document, handle).Constant);
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal("NO", Entity<DxfAttributeDefinition>(document, handle).Tag);
            Assert.Equal("Number", Entity<DxfAttributeDefinition>(document, handle).Prompt);

            Assert.Contains("space", Refused(document, handle, "Tag", "TWO WORDS"));
            Assert.Contains("Tag", Refused(document, handle, "Tag", ""));
        }

        [Fact]
        public void ACircleShowsItsArea_ALineItsDeltas_AnArcItsTotalAngleAndArea_ReadOnly()
        {
            CadDocument document = Blank();
            DxfCircle circle = Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 50.0));
            DxfLine line = Add(document, new DxfLine(new GeoPoint3(10, 20, 3), new GeoPoint3(110, 70, 8)));
            DxfArc arc = Add(document, new DxfArc(new GeoPoint3(0, 0, 0), 10.0, 0.0, Math.PI / 2.0));

            Assert.Equal("7853.9816", Shown(document, circle.Handle, "Area"));
            Assert.True(Row(document, circle.Handle, "Area").IsReadOnly);

            Assert.Equal("100.0000", Shown(document, line.Handle, "Delta X"));
            Assert.Equal("50.0000", Shown(document, line.Handle, "Delta Y"));
            Assert.Equal("5.0000", Shown(document, line.Handle, "Delta Z"));
            Assert.True(Row(document, line.Handle, "Delta X").IsReadOnly);

            Assert.Equal("90", Shown(document, arc.Handle, "Total angle"));
            Assert.Equal("28.5398", Shown(document, arc.Handle, "Area"));
            Assert.True(Row(document, arc.Handle, "Total angle").IsReadOnly);
            Assert.True(Row(document, arc.Handle, "Area").IsReadOnly);
        }

        [Fact]
        public void ATextShowsItsStyleWidthFactorAndObliquing_AndTheyAreSetAsOneUndoStepEach()
        {
            CadDocument document = Blank();
            var style = new DxfTextStyleTableRecord { Name = "Notes", FileName = "arial.ttf" };
            document.Database.TextStyleTable.Add(style);
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(1, 1, 0),
                    TextString = "T",
                    Height = 2.5,
                }
            );
            string handle = text.Handle;

            Assert.Equal("Standard", Shown(document, handle, "Style"));
            Assert.Contains("Notes", Row(document, handle, "Style").Choices);
            Assert.Equal("1.0000", Shown(document, handle, "Width factor"));
            Assert.Equal("0", Shown(document, handle, "Obliquing"));

            Set(document, handle, "Style", "Notes");
            Assert.Equal("Notes", Entity<DxfDBText>(document, handle).TextStyleName);
            Set(document, handle, "Width factor", "0.8");
            Assert.Equal(0.8, Entity<DxfDBText>(document, handle).WidthFactor, 9);
            Set(document, handle, "Obliquing", "15");
            Assert.Equal(15.0 * Math.PI / 180.0, Entity<DxfDBText>(document, handle).Oblique, 9);
            Assert.Equal("15", Shown(document, handle, "Obliquing"));

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.Equal("Standard", Entity<DxfDBText>(document, handle).TextStyleName);
            Assert.Contains("number above nought", Refused(document, handle, "Width factor", "0"));
            Assert.Contains("between", Refused(document, handle, "Obliquing", "90"));
            Assert.Contains("no text style", Refused(document, handle, "Style", "Nope"));
        }

        [Fact]
        public void WithNothingSelected_TheAnnotationScaleIsAListThatSetsCannoscale_AsOneUndoStep()
        {
            CadDocument document = Blank();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double d in new[] { 1.0, 50.0, 100.0 })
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

            string Annotation() =>
                CadProperties
                    .Describe(document, document.ModelSpace, Array.Empty<string>())
                    .Groups.Single(g => g.Title == "Misc")
                    .Rows.Single(r => r.Label == "Annotation scale")
                    .Value;
            CadPropertyRow row = CadProperties
                .Describe(document, document.ModelSpace, Array.Empty<string>())
                .Groups.Single(g => g.Title == "Misc")
                .Rows.Single(r => r.Label == "Annotation scale");

            Assert.False(row.IsReadOnly);
            Assert.Contains("1:50", row.Choices);
            Assert.Equal("1:1", Annotation());

            CadEditResult result = CadPropertyEditor.Set(document, null, "Annotation scale", "1:50");

            Assert.True(result.Succeeded, result.Message);
            Assert.Equal("1:50", document.Database.Cannoscale);
            Assert.Equal("1:50", Annotation());
            Assert.True(document.Undo());
            Assert.Equal("1:1", document.Database.Cannoscale);

            result = CadPropertyEditor.Set(document, null, "Annotation scale", "1:7");
            Assert.False(result.Succeeded);
            Assert.Contains("1:7", result.Message);
        }

        [Fact]
        public void WithNothingSelected_TheUcsIconRowsShowAndSetTheIcon_AsUCSICONDoes()
        {
            CadDocument document = Blank();
            string Shows(string label) =>
                CadProperties
                    .Describe(document, document.ModelSpace, Array.Empty<string>())
                    .Groups.Single(g => g.Title == "Misc")
                    .Rows.Single(r => r.Label == label)
                    .Value;

            Assert.Equal("Yes", Shows("UCS icon On"));
            Assert.Equal("Yes", Shows("UCS icon at origin"));

            Assert.True(CadPropertyEditor.Set(document, null, "UCS icon On", "No").Succeeded);
            Assert.False(document.Ucs.IconOn);
            Assert.Equal("No", Shows("UCS icon On"));
            Assert.True(CadPropertyEditor.Set(document, null, "UCS icon at origin", "No").Succeeded);
            Assert.False(document.Ucs.IconAtOrigin);
            Assert.Equal("No", Shows("UCS icon at origin"));

            Assert.True(CadPropertyEditor.Set(document, null, "UCS icon On", "Yes").Succeeded);
            Assert.True(document.Ucs.IconOn);
            Assert.Equal(
                "UCS icon On is Yes or No.",
                CadPropertyEditor.Set(document, null, "UCS icon On", "Maybe").Message
            );
        }

        [Fact]
        public void WithNothingSelected_ChangingUcsIconRows_UndoesAndRedoesWithoutUndoingEarlierEdits()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            CadEditResult off = CadPropertyEditor.Set(document, null, "UCS icon On", "No");
            Assert.True(off.Succeeded);
            Assert.NotEmpty(off.Records);
            Assert.False(document.Ucs.IconOn);

            // One U restores UCS icon On and leaves the line drawn before it in place.
            Run(session, "U");
            Assert.True(document.Ucs.IconOn);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "REDO");
            Assert.False(document.Ucs.IconOn);

            // UCS icon at origin also records an undo step and interoperates with UCSICON.
            CadEditResult noOrigin = CadPropertyEditor.Set(document, null, "UCS icon at origin", "No");
            Assert.True(noOrigin.Succeeded);
            Assert.False(document.Ucs.IconAtOrigin);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("0", session.History.Last());

            Run(session, "U");
            Assert.True(document.Ucs.IconAtOrigin);
            Assert.False(document.Ucs.IconOn);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("2", session.History.Last());

            Run(session, "U");
            Assert.True(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            // Setting the same value records no undo step.
            CadEditResult same = CadPropertyEditor.Set(document, null, "UCS icon On", "Yes");
            Assert.True(same.Succeeded);
            Assert.Empty(same.Records);
            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
        }

        [Fact]
        public void WithNothingSelected_ThePlotStyleTableIsReadOnly_SinceNoValueIsTakenHere()
        {
            CadDocument document = Blank();
            CadPropertyRow row = CadProperties
                .Describe(document, document.ModelSpace, Array.Empty<string>())
                .Groups.Single(g => g.Title == "Plot style")
                .Rows.Single(r => r.Label == "Plot style table");

            Assert.True(row.IsReadOnly);
        }

        [Fact]
        public void TheAnnotativeScaleRowOfAnObjectIsNamedAsAutoCadsIs()
        {
            CadDocument document = Blank();
            document.Database.Cannoscale = "1:1";
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(1, 1, 0),
                    TextString = "T",
                    Height = 2.5,
                }
            );
            Set(document, text.Handle, "Annotative", "Yes");

            Assert.Equal("1:1", Shown(document, text.Handle, "Annotative scale"));
            Assert.True(Row(document, text.Handle, "Annotative scale").IsReadOnly);
            Assert.Contains("OBJECTSCALE", Refused(document, text.Handle, "Annotative scale", "1:50"));
        }
    }
}
