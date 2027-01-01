using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The block commands of C13: BLOCK, INSERT, WBLOCK, ATTDEF, EATTEDIT, ATTEDIT, EXPLODE of an INSERT and BASE, each
    /// driven with no window, its dialog answered through the request it hands the window, its values measured, and one undo
    /// step giving the drawing back byte for byte.
    /// </summary>
    public class BlockCommandTests
    {
        /// <summary>
        /// A metric drawing with a circle C1 of radius 10 about (100, 100) and a line L1 from (100, 90) to (100, 70), the
        /// bubble of a grid line.
        /// </summary>
        private static CadDocument Bubble()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(100, 100, 0), new GeoVector3(0, 0, 1), 10.0));
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(100, 90, 0), new GeoPoint3(100, 70, 0)));
            return CadDocument.From(database, "blocks.dxf");
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        /// <summary>Answers each request of a name in turn, as the window's dialog would, the request then handled.</summary>
        private static void Answer<T>(CadCommandSession session, string name, params Action<T>[] steps)
        {
            int next = 0;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == name && next < steps.Length)
                {
                    steps[next++]((T)e.Payload);
                    e.Handled = true;
                }
            };
        }

        private static string[] Handles(CadDocument document) =>
            document.ModelSpace.Block.Select(e => e.Handle).ToArray();

        private static void UndoesToStart(CadDocument document, string start, string step)
        {
            Assert.Equal(step, document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(start, document.Database.ToText());
        }

        /// <summary>Makes the block GB of the bubble with the attribute GRID at its centre by the typed commands, base point (100, 70).</summary>
        private static CadDocument WithGridBubble()
        {
            CadDocument document = Bubble();
            Start(document, "-ATT", Enter, "grid", "Grid letter", "A", "J", "MC", P(100, 100), "3.5", "0");
            Start(document, "-B", "GB", P(100, 70), Handles(document), Enter);
            return document;
        }

        [Fact]
        public void TheBlockDialog_PicksItsBasePointAndObjectsOnTheCanvas_AndConvertsThemToAnInsert_AsOneUndoStep()
        {
            CadDocument document = Bubble();
            string start = document.Database.ToText();
            string[] objects = Handles(document);
            CadCommandSession session = Session(document);
            Answer<CadBlockDefinitionRequest>(
                session,
                "BLOCK",
                r => r.Action = CadDialogAction.SelectObjects,
                r => r.Action = CadDialogAction.PickPoint,
                r =>
                {
                    Assert.Equal(objects.OrderBy(h => h, StringComparer.OrdinalIgnoreCase), r.Objects);
                    Assert.Equal(new GeoPoint3(100, 70, 0), r.BasePoint);
                    Assert.Equal(CadBlockObjectAction.ConvertToBlock, r.ObjectAction);
                    Assert.Equal(DxfUnits.Millimeters, r.Units);
                    r.Name = "GRID_BUBBLE";
                    r.Description = "Grid bubble, 10 mm circle";
                    r.ScaleUniformly = true;
                    r.AllowExploding = false;
                    r.Action = CadDialogAction.Ok;
                }
            );

            Run(session, "B");
            Assert.Equal("Select objects:", session.PromptText);
            Run(session, objects, Enter);
            Assert.Equal("Specify insertion base point:", session.PromptText);
            Run(session, P(100, 70));

            Assert.False(session.IsRunning);
            DxfBlockTableRecord block = document.Database.BlockTable["GRID_BUBBLE"];
            Assert.Equal(new GeoPoint3(0, 0, 0), block.Origin);
            Assert.Equal("Grid bubble, 10 mm circle", block.Comments);
            Assert.Equal(DxfBlockScaling.Uniform, block.BlockScaling);
            Assert.False(block.Explodable);
            Assert.Equal(DxfUnits.Millimeters, block.Units);
            Assert.Equal(2, block.Count);
            Near(new GeoPoint3(0, 30, 0), Assert.Single(block.OfType<DxfCircle>()).Center);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Single(document.ModelSpace.Block);
            Assert.Equal("GRID_BUBBLE", insert.Name);
            Near(new GeoPoint3(100, 70, 0), insert.Position);
            AssertReopens(document);
            UndoesToStart(document, start, "BLOCK");
        }

        [Fact]
        public void BlockWrittenAsAutoCadWritesIt_ItsRecordAndBlockGroups_AndAnInsertWithAttribsAndItsSeqend()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", P(500, 500), Enter, Enter, Enter, "C");

            string text = document.Database.ToText();
            Assert.Contains("  0\nBLOCK_RECORD\n", text, StringComparison.Ordinal);
            Assert.Contains("\n  2\nGB\n", text, StringComparison.Ordinal);
            Assert.Contains("100\nAcDbBlockBegin\n  2\nGB\n 70\n2\n", text, StringComparison.Ordinal);
            Assert.Contains("  0\nENDBLK\n", text, StringComparison.Ordinal);
            Assert.Contains("  0\nATTDEF\n", text, StringComparison.Ordinal);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            int at = text.IndexOf("  0\nINSERT\n  5\n" + insert.Handle + "\n", StringComparison.Ordinal);
            Assert.True(at > 0, text);
            int attrib = text.IndexOf("  0\nATTRIB\n", at, StringComparison.Ordinal);
            int seqend = text.IndexOf("  0\nSEQEND\n", at, StringComparison.Ordinal);
            string head = text.Substring(at, attrib - at);
            Assert.Contains(" 66\n1\n", head, StringComparison.Ordinal);
            Assert.Contains("100\nAcDbBlockReference\n", head, StringComparison.Ordinal);
            Assert.True(attrib < seqend);
            string record = text.Substring(attrib, seqend - attrib);
            Assert.Contains("100\nAcDbAttribute\n", record, StringComparison.Ordinal);
            Assert.Contains("  1\nC\n", record, StringComparison.Ordinal);
            Assert.Contains("  2\nGRID\n", record, StringComparison.Ordinal);
            AssertReopens(document);
        }

        [Fact]
        public void TypedAttDefBlockAndInsert_AskTheAttributeByItsPromptAndDefault_AndPlaceItWhereTheInsertPutsItsDefinition()
        {
            CadDocument document = Bubble();
            CadCommandSession session = Start(document, "-ATTDEF");
            Assert.Contains(
                "Invisible=N  Constant=N  Verify=N  Preset=N  Lock position=Y  Annotative=N  Multiple line=N",
                session.History
            );
            Assert.Equal(
                "Enter an option to change [Invisible/Constant/Verify/Preset/Lock position/Annotative/Multiple lines] <done>:",
                session.PromptText
            );
            Run(session, Enter, "grid", "Grid letter", "A");
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);
            Run(session, "J", "MC", P(100, 100), "3.5", "0");

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal("GRID", definition.Tag);
            Assert.Equal("Grid letter", definition.Prompt);
            Assert.Equal("A", definition.TextString);
            Assert.Equal(3.5, definition.Height);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, definition.Justify);
            Assert.True(definition.LockPositionInBlock);
            Near(new GeoPoint3(100, 100, 0), definition.AlignmentPoint);

            session = Start(document, "-B", "GB", P(100, 70), Handles(document), Enter);
            Assert.Empty(document.ModelSpace.Block);
            Assert.True(document.Database.BlockTable["GB"].HasAttributeDefinitions);

            string start = document.Database.ToText();
            session = Start(document, "-INSERT");
            Assert.Equal("Enter block name or [?]:", session.PromptText);
            Run(session, "GB");
            Assert.Contains("Units: Millimeters   Conversion:    1.0000", session.History);
            Assert.Equal(
                "Specify insertion point or [Basepoint/Scale/X/Y/Z/Rotate/Explode/REpeat]:",
                session.PromptText
            );
            Run(session, P(500, 500));
            Assert.Equal("Enter X scale factor, specify opposite corner, or [Corner/XYZ] <1>:", session.PromptText);
            Run(session, "2");
            Assert.Equal("Enter Y scale factor <use X scale factor>:", session.PromptText);
            Run(session, Enter);
            Assert.Equal("Specify rotation angle <0>:", session.PromptText);
            Run(session, "90");
            Assert.Contains("Enter attribute values", session.History);
            Assert.Equal("Grid letter <A>:", session.PromptText);
            Run(session, "C");

            Assert.False(session.IsRunning);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(new GeoVector3(2, 2, 2), insert.ScaleFactors);
            Assert.Equal(Math.PI / 2.0, insert.Rotation, 12);
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Assert.Equal("GRID", attribute.Tag);
            Assert.Equal("C", attribute.TextString);
            Assert.Equal(7.0, attribute.Height, 12);

            // The definition's (100, 100) is 30 above the base point (100, 70): scaled by 2 and turned a quarter, 60 to the left of (500, 500).
            Near(new GeoPoint3(440, 500, 0), attribute.AlignmentPoint, 1E-9);
            AssertReopens(document);
            UndoesToStart(document, start, "-INSERT");
        }

        [Theory]
        [InlineData("30")]
        [InlineData("37")]
        [InlineData("45")]
        [InlineData("53")]
        [InlineData("100")]
        public void InsertsOppositeCorner_OnAUcsAxisOfATurnedUcs_IsAZeroScale_ToTheTolerance(string angle)
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "UCS", "Z", angle);
            int before = All<DxfBlockReference>(document.ModelSpace).Count;

            Run(session, "-INSERT", "BOX", "0,0", "0,3");

            Assert.Contains("Value must be nonzero.", session.History);
            Assert.Equal(before, All<DxfBlockReference>(document.ModelSpace).Count);
        }

        [Fact]
        public void InsertsOppositeCorner_IsMeasuredAlongTheUcsAxes_SoAUcsTurnedAQuarterStillGivesScaleTwoByThree()
        {
            CadDocument document = Plan();
            CadCommandSession session = Start(document, "UCS", "Z", "90");

            Run(session, "-INSERT", "BOX", "0,0");
            Assert.Equal("Enter X scale factor, specify opposite corner, or [Corner/XYZ] <1>:", session.PromptText);
            Run(session, "2,3");
            Assert.Equal("Specify rotation angle <0>:", session.PromptText);
            Run(session, "0");

            Assert.False(session.IsRunning);
            DxfBlockReference insert = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(2.0, insert.ScaleFactors.X, 9);
            Assert.Equal(3.0, insert.ScaleFactors.Y, 9);
            Assert.Equal(2.0, insert.ScaleFactors.Z, 9);
            Assert.Equal(Math.PI / 2.0, insert.Rotation, 12);
        }

        [Fact]
        public void InsertWithAttreqZero_GivesEachAttributeItsDefault_WithoutAsking()
        {
            CadDocument document = WithGridBubble();

            CadCommandSession session = Start(
                document,
                "ATTREQ",
                "0",
                "-INSERT",
                "GB",
                P(500, 500),
                Enter,
                Enter,
                Enter
            );

            Assert.False(session.IsRunning);
            Assert.DoesNotContain("Enter attribute values", session.History);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("A", Assert.Single(insert.AttributeCollection).TextString);
        }

        [Fact]
        public void InsertWithABasePointPicked_OfABlockInCentimetres_BringsThatPointToTheInsertionPoint()
        {
            CadDocument document = WithGridBubble();
            document.Database.BlockTable["GB"].Units = DxfUnits.Centimeters;

            // The base point is the definition's (0, 30), 30 above the block's origin (0, 0): 300 millimetres once the
            // block's centimetres are made the drawing's millimetres, all of which the insertion point takes back.
            CadCommandSession session = Start(document, "-INSERT", "GB", "B", P(0, 30));
            Affine2 dragged = session.Prompt.Drag.Transform(P(500, 500));
            Near(P(500, 500), new GeoPoint2(dragged.X(0, 30), dragged.Y(0, 30)));
            Run(session, P(500, 500), Enter, Enter, Enter, Enter);

            Assert.False(session.IsRunning);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(new GeoVector3(10, 10, 10), insert.ScaleFactors);
            Near(new GeoPoint3(500, 500, 0), insert.BlockTransform.Transform(new GeoPoint3(0, 30, 0)), 1E-9);
        }

        [Fact]
        public void TheBlocksPalette_PlacesTheBlockChosen_AtItsScaleAndRotation_AndAgainWithRepeatPlacement()
        {
            CadDocument document = WithGridBubble();
            string start = document.Database.ToText();
            CadCommandSession session = Session(document);
            Answer<CadInsertRequest>(session, "INSERT", r =>
            {
                r.Name = "GB";
                r.Scale = new GeoVector3(0.5, 0.5, 0.5);
                r.Rotation = Math.PI;
                r.Repeat = true;
                r.Action = CadDialogAction.Ok;
            });

            Run(session, "I");
            Assert.Equal("Specify insertion point or [Basepoint/Scale/X/Y/Z/Rotate]:", session.PromptText);
            Run(session, P(0, 0), Enter, P(50, 0), "B");
            Run(session, Enter);

            Assert.False(session.IsRunning);
            List<DxfBlockReference> inserts = All<DxfBlockReference>(document.ModelSpace);
            Assert.Equal(2, inserts.Count);
            Assert.Equal("A", inserts[0].AttributeCollection[0].TextString);
            Assert.Equal("B", inserts[1].AttributeCollection[0].TextString);

            // The centre of the circle, 30 above the base point, halved and turned half round: 15 below (50, 0).
            Near(new GeoPoint3(50, -15, 0), inserts[1].BlockTransform.Transform(new GeoPoint3(0, 30, 0)), 1E-9);
            UndoesToStart(document, start, "INSERT");
        }

        [Fact]
        public void ABlockOfAnotherDrawing_IsBroughtInWithItsDefinition_AndTheWholeFileMadeOneBlockOfItsName()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-c13-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument source = WithGridBubble();
                string file = Path.Combine(folder, "bubbles.dxf");
                source.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(40, 0, 0)));
                source.Database.Insbase = new GeoPoint3(0, 0, 0);
                source.Database.Save(file);

                CadDocument document = Bubble();
                CadCommandSession session = Session(document);
                Answer<CadInsertRequest>(
                    session,
                    "INSERT",
                    r =>
                    {
                        r.FileName = file;
                        r.Name = "GB";
                        r.SpecifyPointOnScreen = false;
                        r.Point = new GeoPoint3(10, 20, 0);
                        r.Action = CadDialogAction.Ok;
                    },
                    r =>
                    {
                        r.FileName = file;
                        r.Name = string.Empty;
                        r.SpecifyPointOnScreen = false;
                        r.Point = new GeoPoint3(200, 0, 0);
                        r.Action = CadDialogAction.Ok;
                    }
                );

                Run(session, "INSERT", "D");
                Run(session, "INSERT");

                Assert.True(document.Database.BlockTable.Has("GB"));
                Assert.True(document.Database.BlockTable.Has("bubbles"));
                List<DxfBlockReference> inserts = All<DxfBlockReference>(document.ModelSpace);
                Assert.Equal(new[] { "GB", "bubbles" }, inserts.Select(i => i.Name).ToArray());
                Assert.Equal("D", inserts[0].AttributeCollection[0].TextString);
                Near(new GeoPoint3(10, 50, 0), inserts[0].BlockTransform.Transform(new GeoPoint3(0, 30, 0)), 1E-9);
                Assert.Single(document.Database.BlockTable["bubbles"].OfType<DxfLine>());
                AssertReopens(document);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void WriteBlockOfObjects_WritesANewMetricDrawing_TheBasePointAtItsOrigin_AndKeepsTheObjects()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-c13-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = Bubble();
                string start = document.Database.ToText();
                string file = Path.Combine(folder, "bubble.dxf");
                CadCommandSession session = Session(document);
                Answer<CadWriteBlockRequest>(
                    session,
                    "WBLOCK",
                    r => r.Action = CadDialogAction.SelectObjects,
                    r => r.Action = CadDialogAction.PickPoint,
                    r =>
                    {
                        Assert.Equal(CadWriteBlockSource.Objects, r.Source);
                        Assert.Equal(CadBlockObjectAction.Retain, r.ObjectAction);
                        r.FileName = file;
                        r.Action = CadDialogAction.Ok;
                    }
                );

                Run(session, "W", Handles(document), Enter, P(100, 70));

                Assert.False(session.IsRunning);
                Assert.Equal(start, document.Database.ToText());
                DxfDatabase written = DxfDatabase.Open(file);
                Assert.Equal(DxfUnits.Millimeters, written.Insunits);
                Near(new GeoPoint3(0, 30, 0), Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Center);
                DxfLine line = Assert.Single(written.ModelSpace.OfType<DxfLine>());
                Near(new GeoPoint3(0, 20, 0), line.StartPoint);
                Near(new GeoPoint3(0, 0, 0), line.EndPoint);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void TypedWriteBlockOfABlock_WritesItsEntitiesFromItsOrigin_AndOfObjectsErasesThem()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-c13-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithGridBubble();
                string block = Path.Combine(folder, "gb.dxf");
                CadCommandSession session = Start(document, "-WBLOCK", block, "GB");
                Assert.False(session.IsRunning);
                DxfDatabase written = DxfDatabase.Open(block);
                Near(new GeoPoint3(0, 30, 0), Assert.Single(written.ModelSpace.OfType<DxfCircle>()).Center);
                Assert.Equal("GRID", Assert.Single(written.ModelSpace.OfType<DxfAttributeDefinition>()).Tag);

                CadDocument other = Bubble();
                string objects = Path.Combine(folder, "objects");
                Start(other, "-W", objects, Enter, P(0, 0), Handles(other), Enter);
                Assert.Empty(other.ModelSpace.Block);
                Assert.Equal(2, DwgReader.Open(objects + ".dwg").ModelSpace.Count);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void ExplodeOfAnInsertScaledUnlike_GivesAnEllipseForItsCircle_AndItsAttributeBackAsItsDefinition()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", "X", "2", P(0, 0), Enter, Enter);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(new GeoVector3(2, 1, 1), insert.ScaleFactors);
            string start = document.Database.ToText();

            CadCommandSession session = Start(document, "X", new[] { insert.Handle }, Enter);

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            DxfEllipse ellipse = Assert.Single(All<DxfEllipse>(document.ModelSpace));
            Near(new GeoPoint3(0, 30, 0), ellipse.Center, 1E-9);
            Assert.Equal(20.0, ellipse.MajorAxis.Length, 9);
            Assert.Equal(0.5, ellipse.RadiusRatio, 9);
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            Near(new GeoPoint3(0, 20, 0), line.StartPoint, 1E-9);
            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal("GRID", definition.Tag);
            Assert.Equal("A", definition.TextString);
            UndoesToStart(document, start, "EXPLODE");
        }

        [Fact]
        public void ExplodeOfAnInsertHoldingAShearedNestedInsertThreeLevelsDeep_KeepsTheCircleWithItsLine()
        {
            // INNER holds a circle at (10, 0) of radius 5 and a line from (0, 0) to (10, 0); MID holds INNER turned by 30
            // degrees; OUTER holds MID at (100, 0) turned by 30 degrees. OUTER inserted scaled (2, 1, 1) shears MID, which
            // no INSERT holds. The point (10, 0) of INNER ends at (210, 8.6603): the line ends there and the ellipse that was
            // the circle is centred there. (AutoCAD refuses to explode such an insert; the earlier presenter gave this.)
            DxfDatabase database = CadTemplate.CreateMetric();
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            database.BlockTable.Add(inner);
            inner.AppendEntity(new DxfCircle(new GeoPoint3(10, 0, 0), new GeoVector3(0, 0, 1), 5.0));
            inner.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            var mid = new DxfBlockTableRecord { Name = "MID" };
            database.BlockTable.Add(mid);
            mid.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner) { Rotation = Math.PI / 6.0 });
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            database.BlockTable.Add(outer);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(100, 0, 0), mid) { Rotation = Math.PI / 6.0 });
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer)
            {
                ScaleFactors = new GeoVector3(2, 1, 1),
            };
            database.ModelSpace.AppendEntity(insert);
            CadDocument document = CadDocument.From(database, "sheared.dxf");

            Start(document, "EXPLODE", new[] { insert.Handle }, Enter);

            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            var wanted = new GeoPoint3(210, 10.0 * Math.Sin(Math.PI / 3.0), 0);
            Near(wanted, Assert.Single(All<DxfEllipse>(document.ModelSpace)).Center, 1E-9);
            Near(wanted, Assert.Single(All<DxfLine>(document.ModelSpace)).EndPoint, 1E-9);
        }

        [Fact]
        public void ExplodeOfABlockNotAllowedToExplode_IsRefused()
        {
            CadDocument document = WithGridBubble();
            document.Database.BlockTable["GB"].Explodable = false;
            Start(document, "-I", "GB", P(0, 0), Enter, Enter, Enter, Enter);
            string handle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            CadCommandSession session = Start(document, "EXPLODE", new[] { handle }, Enter);

            Assert.Equal("1 could not be exploded.", session.History.Last());
            Assert.DoesNotContain("1 was not able to be exploded.", session.History);
            Assert.DoesNotContain("None found.", session.History);
            Assert.NotNull(document.FindEntity(handle));
        }

        [Fact]
        public void TheEnhancedAttributeEditor_RefusesATextStyleThatIsNotThere_InWordsOfTheLanguageFiles()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", P(0, 0), Enter, Enter, Enter, "C");
            CadCommandSession session = Session(document);
            Answer<CadAttributeEditRequest>(session, "EATTEDIT", r =>
            {
                CadAttributeRow row = Assert.Single(r.Rows);
                string style = row.TextStyle;
                row.TextStyle = "NOSUCH";
                r.Apply();
                row.TextStyle = style;
                r.Action = CadDialogAction.Cancel;
            });

            Run(session, "EATTEDIT");
            Run(session, P(0, 40));

            string said = Assert.Single(session.History, line => line.Contains("NOSUCH"));
            Assert.Equal("Cannot find text style \"NOSUCH\".", said);
            Assert.True(CadTexts.HasSource(said));
        }

        [Fact]
        public void TheEnhancedAttributeEditor_AppliesTheValueAndTextOptionsChanged_AndOkEndsIt_AsOneUndoStep()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", P(0, 0), Enter, Enter, Enter, "C");
            string start = document.Database.ToText();
            CadCommandSession session = Session(document);
            Answer<CadAttributeEditRequest>(
                session,
                "EATTEDIT",
                r =>
                {
                    Assert.Equal("GB", r.Block);
                    CadAttributeRow row = Assert.Single(r.Rows);
                    Assert.Equal("GRID", row.Tag);
                    Assert.Equal("Grid letter", row.Prompt);
                    Assert.Equal("C", row.Value);
                    row.Value = "D";
                    r.Action = CadDialogAction.Apply;
                },
                r =>
                {
                    Assert.Equal("D", r.Rows[0].Value);
                    r.Rows[0].Height = 5.0;
                    r.Rows[0].ColorIndex = 1;
                    r.Action = CadDialogAction.Ok;
                }
            );

            Run(session, "EATTEDIT");
            Assert.Equal("Select a block:", session.PromptText);
            Run(session, P(0, 40));

            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = Assert
                .Single(All<DxfBlockReference>(document.ModelSpace))
                .AttributeCollection.Single();
            Assert.Equal("D", attribute.TextString);
            Assert.Equal(5.0, attribute.Height);
            Assert.Equal(1, attribute.Color.ColorIndex);
            AssertReopens(document);
            UndoesToStart(document, start, "EATTEDIT");
        }

        [Fact]
        public void TypedAttEdit_OneAtATime_ReplacesAValue_AndMovesAnAttribute()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", P(0, 0), Enter, Enter, Enter, "C");
            string handle = Assert.Single(All<DxfBlockReference>(document.ModelSpace)).Handle;

            CadCommandSession session = Start(document, "-ATE", Enter, Enter, "GR*", Enter, new[] { handle }, Enter);
            Assert.Contains("1 attributes selected.", session.History);
            Assert.Equal(
                "Enter an option [Value/Position/Height/Angle/Style/Layer/Color/Next] <N>:",
                session.PromptText
            );
            Run(session, "V", "R", "E", "P", P(10, 40), Enter);

            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = Assert
                .Single(All<DxfBlockReference>(document.ModelSpace))
                .AttributeCollection.Single();
            Assert.Equal("E", attribute.TextString);
            Near(new GeoPoint3(10, 40, 0), attribute.AlignmentPoint, 1E-9);
            Assert.Equal("-ATTEDIT", document.NextUndo.Name);
        }

        [Fact]
        public void TypedBlockOfAUsedName_AsksToRedefineIt_AndInsertsShowTheNewDefinition()
        {
            CadDocument document = WithGridBubble();
            Start(document, "-I", "GB", P(0, 0), Enter, Enter, Enter, Enter);
            document.Database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            document.Regen();
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            CadCommandSession session = Start(document, "-BLOCK", "GB");
            Assert.Equal("Block \"GB\" already exists. Redefine it? [Yes/No] <N>:", session.PromptText);
            Run(session, "Y", P(0, 0), new[] { line }, Enter);

            DxfBlockTableRecord block = document.Database.BlockTable["GB"];
            Assert.Equal(new GeoPoint3(0, 0, 0), block.Origin);
            Assert.Single(block);
            Assert.IsType<DxfLine>(block.Single());
        }

        [Fact]
        public void TheAttributeDefinitionDialog_TakesItsHeightPickedOnTheCanvas_AndAsksTheStartPointAfterOk()
        {
            CadDocument document = Bubble();
            CadCommandSession session = Session(document);
            Answer<CadAttributeDefinitionRequest>(
                session,
                "ATTDEF",
                r => r.Action = CadDialogAction.PickHeight,
                r =>
                {
                    Assert.Equal(5.0, r.Height, 12);
                    r.Tag = "level";
                    r.Prompt = "Level name";
                    r.Default = "L2";
                    r.Invisible = true;
                    r.Action = CadDialogAction.Ok;
                }
            );

            Run(session, "ATT");
            Assert.Equal("Specify text height <2.5000>:", session.PromptText);
            Run(session, "5");
            Assert.Equal("Specify start point:", session.PromptText);
            Run(session, P(0, -10));

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal("LEVEL", definition.Tag);
            Assert.True(definition.Invisible);
            Assert.Equal(5.0, definition.Height, 12);
            Near(new GeoPoint3(0, -10, 0), definition.Position);
            Assert.Equal("ATTDEF", document.NextUndo.Name);
        }

        [Fact]
        public void BaseSetsTheInsertionBasePointOfTheDrawing_AsOneUndoStep()
        {
            CadDocument document = Bubble();
            string start = document.Database.ToText();

            CadCommandSession session = Start(document, "BASE");
            Assert.Equal("Enter base point <0.0000,0.0000,0.0000>:", session.PromptText);
            Run(session, P(100, 70));

            Assert.Equal(new GeoPoint3(100, 70, 0), document.Database.Insbase);
            UndoesToStart(document, start, "BASE");
        }

        [Fact]
        public void InsertOfABlockInMicronsOrSurveyFeet_ConvertsToMillimetresAsAutoCadDoes()
        {
            var database = CadTemplate.CreateMetric();
            database.Insunits = DxfUnits.Millimeters;
            var microns = new DxfBlockTableRecord { Name = "BMIC", Units = DxfUnits.Microns };
            database.BlockTable.Add(microns);
            microns.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1000, 0, 0)));
            var survey = new DxfBlockTableRecord { Name = "BSF", Units = DxfUnits.USSurveyFeet };
            database.BlockTable.Add(survey);
            survey.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(1, 0, 0)));
            CadDocument document = CadDocument.From(database, "units.dxf");

            CadCommandSession session = Start(document, "-INSERT", "BMIC", P(0, 0), "1", "1", "0");
            DxfBlockReference first = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(0.001, first.ScaleFactors.X, 9);
            Assert.Contains("Units: Microns   Conversion:    0.0010", session.History);

            Run(session, "-INSERT", "BSF", P(10, 0), "1", "1", "0");
            DxfBlockReference second = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(1200.0 / 3937.0 * 1000.0, second.ScaleFactors.X, 6);
        }

        [Fact]
        public void WriteBlockAndInsertWithInvalidPathOrDottedStem_DoNotCrashAndKeepStem()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a9blk-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument document = WithGridBubble();

                // Invalid path characters must not throw ArgumentException on net48.
                CadCommandSession session = Start(document, "-WBLOCK", "bad|file", "GB");
                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));

                CadCommandSession insertBad = Start(document, "-INSERT", "bad|dir\\foo");
                Assert.False(insertBad.IsRunning);
                Assert.DoesNotContain(insertBad.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));

                // A dotted file stem like plan.v2 gets .dwg appended (matching AutoCAD 2021).
                string stem = Path.Combine(folder, "plan.v2");
                Start(document, "-WBLOCK", stem, "GB");
                Assert.True(File.Exists(stem + ".dwg"));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void InsertScalePrompts_RefuseZeroScaleAndUniformBlocksOmitAxisScaleOptions()
        {
            CadDocument document = WithGridBubble();

            // XYZ with Z = 0 must refuse and re-prompt instead of crashing in c.Apply.
            CadCommandSession session = Start(
                document,
                "-INSERT",
                "GB",
                P(0, 0),
                "XYZ",
                "1",
                "1",
                "0",
                "2",
                "0",
                Enter
            );
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains("Value must be nonzero.", session.History);
            DxfBlockReference xyz = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(new GeoVector3(1, 1, 2), xyz.ScaleFactors);

            // Y = 0 must refuse and re-prompt instead of silently using X.
            session = Start(document, "-INSERT", "GB", P(10, 0), "1", "0", "3", "0", Enter);
            Assert.Contains("Value must be nonzero.", session.History);
            DxfBlockReference yPrompt = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(new GeoVector3(1, 3, 1), yPrompt.ScaleFactors);

            // Preset X = 0 must refuse and re-prompt.
            session = Start(document, "-INSERT", "GB", "X", "0", "4", P(20, 0), "0", Enter);
            Assert.Contains("Value must be nonzero.", session.History);
            DxfBlockReference preset = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(4.0, preset.ScaleFactors.X, 9);

            // Uniform block must omit X/Y/Z options and refuse zero uniform scale.
            document.Database.BlockTable["GB"].BlockScaling = DxfBlockScaling.Uniform;
            session = Start(document, "-INSERT", "GB");
            Assert.Equal("Specify insertion point or [Basepoint/Scale/Rotate/Explode/REpeat]:", session.PromptText);
            Run(session, "X");
            Assert.Equal("Specify insertion point or [Basepoint/Scale/Rotate/Explode/REpeat]:", session.PromptText);
            Run(session, P(30, 0), "0", "5", "0", Enter);
            Assert.Contains("Value must be nonzero.", session.History);
            DxfBlockReference uniform = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(new GeoVector3(5, 5, 5), uniform.ScaleFactors);

            // Dialog with SpecifyScaleOnScreen = false and a zero Z scale must refuse cleanly.
            session = Session(document);
            Answer<CadInsertRequest>(session, "INSERT", r =>
            {
                r.Name = "GB";
                r.SpecifyPointOnScreen = false;
                r.SpecifyScaleOnScreen = false;
                r.SpecifyRotationOnScreen = false;
                r.Scale = new GeoVector3(1, 1, 0);
                r.Action = CadDialogAction.Ok;
            });
            Run(session, "INSERT");
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains("Value must be nonzero.", session.History);
        }

        [Fact]
        public void RedefiningAnAnnotativeBlockAsNonAnnotative_ClearsAnnotativeAndOrientationXData()
        {
            CadDocument document = Bubble();
            string[] handles = Handles(document);
            CadCommandSession session = Start(document, "-BLOCK", "AN", "A", "Y", "Y", P(0, 0), handles, Enter);

            DxfBlockTableRecord record = document.Database.BlockTable["AN"];
            Assert.Equal(DxfAnnotativeStates.True, record.Annotative);
            Assert.Contains(record.XData ?? Array.Empty<DxfTypedValue>(), v =>
                v.TypeCode == 1001 && v.Value == "AcadAnnoPO"
            );

            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(5, 0, 0)));
            document.Regen();
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            // Redefine with Annotative = Yes, OrientToLayout = No: keeps Annotative, clears AcadAnnoPO.
            Run(session, "-BLOCK", "AN", "Y", "A", "Y", "N", P(0, 0), new[] { line }, Enter);
            record = document.Database.BlockTable["AN"];
            Assert.Equal(DxfAnnotativeStates.True, record.Annotative);
            Assert.DoesNotContain(record.XData ?? Array.Empty<DxfTypedValue>(), v =>
                v.TypeCode == 1001 && v.Value == "AcadAnnoPO"
            );

            document.Database.ModelSpace.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(0, 5, 0)));
            document.Regen();
            string second = All<DxfLine>(document.ModelSpace).Single().Handle;

            // Redefine with Annotative = No, OrientToLayout = No: both Annotative and AcadAnnoPO are cleared.
            Run(session, "-BLOCK", "AN", "Y", "A", "N", "N", P(0, 0), new[] { second }, Enter);
            record = document.Database.BlockTable["AN"];
            Assert.Equal(DxfAnnotativeStates.False, record.Annotative);
            Assert.DoesNotContain(record.XData ?? Array.Empty<DxfTypedValue>(), v =>
                v.TypeCode == 1001 && v.Value == "AcadAnnoPO"
            );
        }

        [Fact]
        public void BlockAndWriteBlockDuringRefEdit_FilterOutObjectsOutsideTheWorkingSet()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var box = new DxfBlockTableRecord { Name = "BOX", Origin = GeoPoint3.Origin };
            database.BlockTable.Add(box);
            box.AppendEntity(new DxfLine(GeoPoint3.Origin, new GeoPoint3(100, 0, 0)));
            var outside = new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(100, 500, 0));
            database.ModelSpace.AppendEntity(outside);
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(1000, 0, 0), box));
            CadDocument document = CadDocument.From(database, "refedit-wblock.dxf");
            string outsideHandle = outside.Handle;
            string folder = Path.Combine(Path.GetTempPath(), "gh-refwblk-" + Guid.NewGuid().ToString("N"));
            string target = Path.Combine(folder, "out.dxf");

            try
            {
                CadCommandSession session = Start(document, "REFEDIT", P(1050, 0), Enter);
                Assert.NotNull(document.RefEdit);

                // Pre-select an entity outside the REFEDIT working set and run WBLOCK Delete via dialog.
                document.Selection.Set(new[] { outsideHandle });
                Answer<CadWriteBlockRequest>(session, "WBLOCK", r =>
                {
                    r.FileName = target;
                    r.ObjectAction = CadBlockObjectAction.Delete;
                    r.Action = CadDialogAction.Ok;
                });
                Run(session, "WBLOCK");

                // The outside entity must be filtered out before writing the file.
                Assert.False(File.Exists(target));
                Assert.Contains("No objects selected.", session.History);
                Assert.NotNull(document.FindEntity(outsideHandle));
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }

        [Fact]
        public void TypedInsertOfALayoutBlock_IsRefusedImmediatelyAtTheBlockNamePrompt()
        {
            CadDocument document = WithGridBubble();

            CadCommandSession session = Start(document, "-INSERT", "**Paper_Space");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
            Assert.Contains("\"*Paper_Space.dwg\": Invalid file name.", session.History);
            Assert.Contains("*Invalid*", session.History);
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void InsertAcceptsSmallNonZeroScalesAcrossPresetUniformTypedXAndDialogPaths()
        {
            CadDocument document = WithGridBubble();

            // Preset S 0.0005.
            CadCommandSession session = Start(document, "-INSERT", "GB", "S", "0.0005", P(0, 0), "0", Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference preset = All<DxfBlockReference>(document.ModelSpace).Single();
            Assert.Equal(0.0005, preset.ScaleFactors.X, 9);
            Assert.Equal(0.0005, preset.ScaleFactors.Y, 9);
            Assert.Equal(0.0005, preset.ScaleFactors.Z, 9);

            // Typed X 0.0005 with default Y.
            session = Start(document, "-INSERT", "GB", P(10, 0), "0.0005", Enter, "0", Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference typedX = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(0.0005, typedX.ScaleFactors.X, 9);
            Assert.Equal(0.0005, typedX.ScaleFactors.Y, 9);

            // XYZ 0.0005 0.0005 0.0005.
            session = Start(document, "-INSERT", "GB", P(20, 0), "XYZ", "0.0005", "0.0005", "0.0005", "0", Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference xyz = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(0.0005, xyz.ScaleFactors.Z, 9);

            // Uniform block at 0.001.
            document.Database.BlockTable["GB"].BlockScaling = DxfBlockScaling.Uniform;
            session = Start(document, "-INSERT", "GB", P(30, 0), "0.001", "0", Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference uniform = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(0.001, uniform.ScaleFactors.X, 9);
            Assert.Equal(0.001, uniform.ScaleFactors.Y, 9);
            Assert.Equal(0.001, uniform.ScaleFactors.Z, 9);

            // INSERT dialog with SpecifyScaleOnScreen = false and Scale = (0.001, 0.001, 0.001).
            session = Session(document);
            Answer<CadInsertRequest>(session, "INSERT", r =>
            {
                r.Name = "GB";
                r.SpecifyPointOnScreen = false;
                r.SpecifyScaleOnScreen = false;
                r.SpecifyRotationOnScreen = false;
                r.Point = new GeoPoint3(40, 0, 0);
                r.Scale = new GeoVector3(0.001, 0.001, 0.001);
                r.Action = CadDialogAction.Ok;
            });
            Run(session, "INSERT", Enter);
            Assert.False(session.IsRunning);
            DxfBlockReference dialog = All<DxfBlockReference>(document.ModelSpace).Last();
            Assert.Equal(0.001, dialog.ScaleFactors.X, 9);
            Assert.Equal(0.001, dialog.ScaleFactors.Y, 9);
            Assert.Equal(0.001, dialog.ScaleFactors.Z, 9);
        }

        [Fact]
        public void InsertOfADottedFileStem_NamesTheBlockAfterTheFullStem()
        {
            string folder = Path.Combine(Path.GetTempPath(), "gh-a9blk-stem-" + Guid.NewGuid().ToString("N"));

            try
            {
                CadDocument source = Bubble();
                string stem = Path.Combine(folder, "plan.v2");
                Start(source, "-WBLOCK", stem, Enter, P(0, 0), Handles(source), Enter);
                Assert.True(File.Exists(stem + ".dwg"));

                CadDocument target = Blank();
                CadCommandSession session = Start(target, "-INSERT", stem, P(0, 0), "1", "1", "0");
                Assert.False(session.IsRunning);
                Assert.True(target.Database.BlockTable.Has("plan.v2"));
                DxfBlockReference insert = All<DxfBlockReference>(target.ModelSpace).Single();
                Assert.Equal("plan.v2", insert.Name);
            }
            finally
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }
}
