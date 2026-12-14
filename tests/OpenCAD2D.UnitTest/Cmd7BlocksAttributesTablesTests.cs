using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Blocks, attributes and tables: a multiline attribute keeps its lines at INSERT with ATTREQ 0 or the dialog, the ATTDEF
    /// dialog's Multiple lines keeps the breaks, -ATTDEF stacks under the last attribute, a table cell emptied is cleared,
    /// and a drawing that cannot hold a table refuses TABLE.
    /// </summary>
    public sealed class Cmd7BlocksAttributesTablesTests
    {
        private static CadDocument MultilineBlockDocument()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "TM", "Prompt", "Line1", "Line2", Enter, P(0, 0), P(25, -10));
            Assert.False(session.IsRunning);
            Run(session, "-BLOCK", "B_ML", "0,0", "L", Enter);
            Assert.True(document.Database.BlockTable.Has("B_ML"));
            return document;
        }

        [Fact]
        public void InsertWithAttreq0_OfAMultilineAttribute_KeepsTheLinesOfTheDefinition()
        {
            CadDocument document = MultilineBlockDocument();
            CadCommandSession session = Session(document);
            Run(session, "ATTREQ", "0");
            Run(session, "-INSERT", "B_ML", "40,0", "1", "1", "0");
            Assert.False(session.IsRunning);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Assert.True(attribute.IsMTextAttribute);
            Assert.Equal("Line1\\PLine2", attribute.MTextAttribute.Contents);
        }

        [Fact]
        public void InsertWithTheAttdiaDialog_OfAMultilineAttribute_OffersAndKeepsTheLinesOfTheDefinition()
        {
            CadDocument document = MultilineBlockDocument();
            CadCommandSession session = Session(document);
            string offered = null;
            session.UiRequested += (sender, args) =>
            {
                if (args.Name == "ATTDIA" && args.Payload is CadAttributeValuesRequest request)
                {
                    offered = request.Rows[0].Value;
                    request.Action = CadDialogAction.Cancel;
                    args.Handled = true;
                }
            };
            Run(session, "ATTREQ", "1");
            Run(session, "ATTDIA", "1");
            Run(session, "-INSERT", "B_ML", "40,0", "1", "1", "0");
            Assert.False(session.IsRunning);

            Assert.Equal("Line1\\PLine2", offered);
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Assert.Equal("Line1\\PLine2", attribute.MTextAttribute.Contents);
        }

        private static CadCommandSession AttdefDialog(
            CadDocument document,
            string defaultText,
            bool multiple,
            DxfAttachmentPoint justification = DxfAttachmentPoint.BaseLeft
        )
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, args) =>
            {
                if (args.Name == "ATTDEF" && args.Payload is CadAttributeDefinitionRequest request)
                {
                    request.Tag = "TML";
                    request.Prompt = "Notes";
                    request.Default = defaultText;
                    request.MultipleLines = multiple;
                    request.SpecifyOnScreen = false;
                    request.Point = new GeoPoint3(10, 20, 0);
                    request.Height = 3.0;
                    request.Justification = justification;
                    request.Action = CadDialogAction.Ok;
                    args.Handled = true;
                }
            };
            return session;
        }

        [Fact]
        public void TheAttdefDialogWithMultipleLines_MakesAMultilineAttributeThatKeepsTheBreaks()
        {
            CadDocument document = Blank();
            CadCommandSession session = AttdefDialog(document, "Line1\r\nLine2\nLine3", true);
            Run(session, "ATTDEF");
            Assert.False(session.IsRunning);

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.True(definition.IsMTextAttributeDefinition);
            Assert.Equal("Line1\\PLine2\\PLine3", definition.MTextAttributeDefinition.Contents);
            Assert.Equal(3.0, definition.MTextAttributeDefinition.TextHeight, 6);
            Assert.Equal(DxfAttachmentPoint.TopLeft, definition.MTextAttributeDefinition.Attachment);
            Assert.Equal(10.0, definition.MTextAttributeDefinition.Location.X, 6);
            Assert.Equal(20.0, definition.MTextAttributeDefinition.Location.Y, 6);
        }

        [Fact]
        public void TheAttdefDialogWithoutMultipleLines_StillFlattensTheBreaksToSpaces()
        {
            CadDocument document = Blank();
            CadCommandSession session = AttdefDialog(document, "Line1\nLine2", false);
            Run(session, "ATTDEF");

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.False(definition.IsMTextAttributeDefinition);
            Assert.Equal("Line1 Line2", definition.TextString);
        }

        [Fact]
        public void TheAttdefDialogWithMultipleLines_OnAnR12Drawing_IsRefusedAndMakesNothing()
        {
            var database = DxfDatabase.Parse(
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
            );
            CadDocument document = CadDocument.From(database, "r12.dxf");
            CadCommandSession session = AttdefDialog(document, "Line1\nLine2", true);
            Run(session, "ATTDEF");

            Assert.False(session.IsRunning);
            Assert.Empty(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Contains(session.History, line => line.Contains("has no attribute of several lines"));
            Assert.DoesNotContain(session.History, line => line.Contains("Object reference"));
        }

        [Fact]
        public void AMultilineAttributeSavedAsR12_BecomesOneAttributeForEachLine()
        {
            CadDocument document = Blank();
            CadCommandSession session = AttdefDialog(document, "Line1\nLine2", true);
            Run(session, "ATTDEF");
            string folder = Path.Combine(Path.GetTempPath(), "gk", "cmd7-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "r12.dxf");
                document.SaveAs(path, "AC1009", null);

                DxfDatabase read = DxfDatabase.Open(path);
                List<DxfAttributeDefinition> lines = read
                    .ModelSpace.OfType<DxfAttributeDefinition>()
                    .OrderBy(d => d.Tag, StringComparer.Ordinal)
                    .ToList();
                Assert.Equal(new[] { "TML_001", "TML_002" }, lines.Select(d => d.Tag).ToArray());
                Assert.Equal(new[] { "Line1", "Line2" }, lines.Select(d => d.TextString).ToArray());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void DashAttdef_EnterAtTheStartPoint_PlacesTheNextAttributeBelowTheLastOneAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): height 5, rotation 30 at (10, 10); Enter twice gives (14.1667, 2.78312) and
            // (18.3333, -4.43376): five thirds of the height down along the rotation, the same height and rotation.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "P1", "D1", P(10, 10), "5", "30");
            Assert.False(session.IsRunning);

            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", Enter);
            Assert.False(session.IsRunning);
            Run(session, "-ATTDEF", Enter, "T3", "P3", "D3", Enter);
            Assert.False(session.IsRunning);

            List<DxfAttributeDefinition> made = All<DxfAttributeDefinition>(document.ModelSpace);
            Assert.Equal(new[] { "T1", "T2", "T3" }, made.Select(d => d.Tag).ToArray());
            Assert.Equal(14.1667, made[1].Position.X, 3);
            Assert.Equal(2.78312, made[1].Position.Y, 3);
            Assert.Equal(18.3333, made[2].Position.X, 3);
            Assert.Equal(-4.43376, made[2].Position.Y, 3);
            Assert.Equal("D2", made[1].TextString);
            Assert.Equal(5.0, made[2].Height, 6);
            Assert.Equal(30.0 * Math.PI / 180.0, made[2].Rotation, 6);
        }

        [Fact]
        public void DashAttdef_EnterAtTheStartPointWithNoAttributeBefore_AsksAgainAsAutoCadDoes()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "P1", "D1", Enter);

            Assert.True(session.IsRunning);
            Assert.Contains("Point or option keyword required.", session.History);
            Assert.Equal("Specify start point of text or [Justify/Style]:", session.PromptText);

            // The point is asked again alone, as AutoCAD does: the style line is not written a second time.
            Assert.Single(session.History, line => line.StartsWith("Current text style:", StringComparison.Ordinal));
            Run(session, P(0, 0), "2.5", "0");
            Assert.False(session.IsRunning);
            Assert.Equal("T1", Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace)).Tag);
        }

        [Fact]
        public void DashAttdef_EnterAtTheStartPoint_KeepsTheJustificationOfTheLastAttribute()
        {
            // AutoCAD 2021 (accoreconsole): Justify MC at (10, 10), height 5, rotation 30, then Enter: the middle point
            // moves to (14.1667, 2.78312) and the attribute is justified MC as well.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "P1", "D1", "J", "MC", P(10, 10), "5", "30");
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", Enter);
            Assert.False(session.IsRunning);

            DxfAttributeDefinition second = All<DxfAttributeDefinition>(document.ModelSpace).Last();
            Assert.Equal("T2", second.Tag);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, second.Justify);
            Assert.Equal(14.1667, second.AlignmentPoint.X, 3);
            Assert.Equal(2.78312, second.AlignmentPoint.Y, 3);
        }

        /// <summary>A schedule of five columns and a title, a header and four rows of data, made by TABLE at the origin.</summary>
        private static string Schedule(CadDocument document)
        {
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, args) =>
            {
                if (args.Name == "TABLE" && args.Payload is CadInsertTableRequest request)
                {
                    request.Action = CadDialogAction.Ok;
                    args.Handled = true;
                }
            };
            Run(session, "TABLE", P(0, 0), Esc);
            return Assert.Single(All<DxfTable>(document.ModelSpace)).Handle;
        }

        [Fact]
        public void TableCellEmptiedAndClosed_ClearsTheCell()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            string handle = Schedule(document);
            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "OLD").Succeeded);

            CadCommandSession session = Run(Session(document), "TABLEDIT", P(10, -25));
            CadInPlaceEdit edit = session.Prompt.InPlace;
            Assert.Equal(2, edit.TableRow);
            Assert.Equal("OLD", edit.Value);

            // The window took the words out and closed the editor: an empty answer that is no Esc.
            edit.Cleared = true;
            session.Enter();

            Assert.False(session.IsRunning);
            Assert.Equal(string.Empty, Assert.Single(All<DxfTable>(document.ModelSpace)).TextString(2, 0));
        }

        [Fact]
        public void TableCellEmptiedWithTab_ClearsTheCellAndMovesOn()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            string handle = Schedule(document);
            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "OLD").Succeeded);

            CadCommandSession session = Run(Session(document), "TABLEDIT", P(10, -25));
            CadInPlaceEdit edit = session.Prompt.InPlace;
            edit.Cleared = true;
            edit.Move = CadTableCellMove.Next;
            session.Enter();

            Assert.True(session.IsRunning);
            Assert.Equal(2, session.Prompt.InPlace.TableRow);
            Assert.Equal(1, session.Prompt.InPlace.TableColumn);
            Assert.Equal(string.Empty, Assert.Single(All<DxfTable>(document.ModelSpace)).TextString(2, 0));
        }

        [Fact]
        public void TableCellClosedWithEsc_KeepsTheCell()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            string handle = Schedule(document);
            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "OLD").Succeeded);

            CadCommandSession session = Run(Session(document), "TABLEDIT", P(10, -25));
            session.Escape();

            Assert.False(session.IsRunning);
            Assert.Equal("OLD", Assert.Single(All<DxfTable>(document.ModelSpace)).TextString(2, 0));
        }

        [Fact]
        public void DashAttdef_EnterAtTheJustifiedPoint_IsRefusedAndAsksAgainAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole), with an attribute before and without: "Invalid point." and the prompt again.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "P1", "D1", P(10, 10), "5", "30");
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", "J", "MC", Enter);

            Assert.True(session.IsRunning);
            Assert.Contains("Invalid point.", session.History);
            Assert.Equal("Specify middle point of text:", session.PromptText);
            Run(session, P(0, 0), "2.5", "0");
            Assert.False(session.IsRunning);
            Assert.Equal(2, All<DxfAttributeDefinition>(document.ModelSpace).Count);
        }

        [Theory]
        [InlineData("-TABLE")]
        [InlineData("TABLE")]
        public void TableInAnR12Drawing_IsRefusedWithAMessageAndNoExceptionText(string command)
        {
            var database = DxfDatabase.Parse(
                "0\nSECTION\n2\nHEADER\n9\n$ACADVER\n1\nAC1009\n0\nENDSEC\n0\nSECTION\n2\nENTITIES\n0\nENDSEC\n0\nEOF\n"
            );
            CadDocument document = CadDocument.From(database, "r12.dxf");
            CadCommandSession session = Run(Session(document), command, Enter, Enter, P(0, 0));

            Assert.False(session.IsRunning);
            Assert.Contains("A drawing of R12 holds no table.", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("Object reference"));
            Assert.Empty(All<DxfTable>(document.ModelSpace));
        }

        [Fact]
        public void InsertBlockOfTheApi_GivesAMultilineAttributeTheContentsOfItsDefinition()
        {
            CadDocument document = MultilineBlockDocument();
            CadMake.Run(document, "insert_block", new CadMakeArgs().Set("name", "B_ML").Set("at", new[] { 40.0, 0.0 }));

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(insert.AttributeCollection);
            Assert.Equal("Line1\\PLine2", attribute.MTextAttribute.Contents);
        }

        [Fact]
        public void DashAttdef_EnterAfterAMultilineAttribute_GoesOnBelowItAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): a multiline attribute held top left at (10, 10), 2.5 high, then Enter: the next one
            // is held top left too, five thirds of the height (4.1667) below that point, so its baseline starts at
            // (10, 3.33333), where the multiline one's first baseline is (10, 7.5).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "T1", "P1", "L1", Enter, P(10, 10), P(30, 0));
            Assert.False(session.IsRunning);
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", Enter);
            Assert.False(session.IsRunning);

            List<DxfAttributeDefinition> made = All<DxfAttributeDefinition>(document.ModelSpace);
            Assert.Equal(2, made.Count);
            Assert.False(made[1].IsMTextAttributeDefinition);
            Assert.Equal(DxfAttachmentPoint.TopLeft, made[1].Justify);
            Assert.Equal(10.0, made[1].Position.X, 3);
            Assert.Equal(3.33333, made[1].Position.Y, 3);
            Assert.Equal(2.5, made[1].Height, 6);
        }

        [Fact]
        public void DashAttdef_EnterAfterATurnedMultilineAttribute_KeepsItsRotationAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): the same box turned 30 degrees, then Enter: the next is held top left at
            // (12.0833, 6.3925), baseline from (13.3333, 4.2265), turned 30 degrees too.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "T1", "P1", "L1", Enter, P(10, 10), "R", "30", P(30, 0));
            Assert.False(session.IsRunning);
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", Enter);
            Assert.False(session.IsRunning);

            DxfAttributeDefinition second = All<DxfAttributeDefinition>(document.ModelSpace).Last();
            Assert.Equal(13.3333, second.Position.X, 3);
            Assert.Equal(4.2265, second.Position.Y, 3);
            Assert.Equal(30.0 * Math.PI / 180.0, second.Rotation, 4);
        }

        [Fact]
        public void DashAttdef_EnterAfterAnUndo_GoesOnBelowTheAttributeThatStandsAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): T1 at (10, 10) height 5 rotation 30, T2 elsewhere, U, then Enter: below T1.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", Enter, "T1", "P1", "D1", P(10, 10), "5", "30");
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", P(20, 20), "5", "0");
            Run(session, "U");
            Assert.Equal(new[] { "T1" }, All<DxfAttributeDefinition>(document.ModelSpace).Select(d => d.Tag).ToArray());
            Run(session, "-ATTDEF", Enter, "T3", "P3", "D3", Enter);
            Assert.False(session.IsRunning);

            DxfAttributeDefinition third = All<DxfAttributeDefinition>(document.ModelSpace).Last();
            Assert.Equal("T3", third.Tag);
            Assert.Equal(14.1667, third.Position.X, 3);
            Assert.Equal(2.78312, third.Position.Y, 3);
        }

        [Theory]
        [InlineData(DxfAttachmentPoint.BaseLeft, DxfAttachmentPoint.TopLeft)]
        [InlineData(DxfAttachmentPoint.BaseCenter, DxfAttachmentPoint.TopCenter)]
        [InlineData(DxfAttachmentPoint.BaseRight, DxfAttachmentPoint.TopRight)]
        [InlineData(DxfAttachmentPoint.BaseMid, DxfAttachmentPoint.MiddleCenter)]
        [InlineData(DxfAttachmentPoint.MiddleRight, DxfAttachmentPoint.MiddleRight)]
        [InlineData(DxfAttachmentPoint.BaseAlign, DxfAttachmentPoint.TopLeft)]
        [InlineData(DxfAttachmentPoint.BaseFit, DxfAttachmentPoint.TopLeft)]
        public void TheAttdefDialogWithMultipleLines_HoldsTheBoxByAnAttachmentAnMtextHas(
            DxfAttachmentPoint justification,
            DxfAttachmentPoint attachment
        )
        {
            CadDocument document = Blank();
            CadCommandSession session = AttdefDialog(document, "Line1\nLine2", true, justification);
            Run(session, "ATTDEF");

            DxfAttributeDefinition definition = Assert.Single(All<DxfAttributeDefinition>(document.ModelSpace));
            Assert.Equal(attachment, definition.MTextAttributeDefinition.Attachment);
        }

        [Fact]
        public void DashAttdef_EnterAfterAMiddleCenterMultilineAttribute_KeepsItsJustificationAsAutoCadDoes()
        {
            // AutoCAD 2021 (accoreconsole): a box from (10, 10) to (30, 0) held middle center, then Enter: the next one is held
            // middle center too, 4.1667 below the box's middle (20, 5), so its middle point is (20, 0.83333) (AutoCAD's baseline
            // start (17.9167, -0.416667) also depends on its font's width of the words).
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "T1", "P1", "L1", Enter, P(10, 10), "J", "MC", P(30, 0));
            Assert.False(session.IsRunning);
            Run(session, "-ATTDEF", Enter, "T2", "P2", "D2", Enter);
            Assert.False(session.IsRunning);

            DxfAttributeDefinition second = All<DxfAttributeDefinition>(document.ModelSpace).Last();
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, second.Justify);
            Assert.Equal(20.0, second.AlignmentPoint.X, 3);
            Assert.Equal(0.83333, second.AlignmentPoint.Y, 3);
        }
    }
}
