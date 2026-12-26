using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What the review of the later Express Tools commands found and put right.</summary>
    public partial class ExpressToolsTests
    {
        [Fact]
        public void BlockToXref_RefusesTheDrawingItself_AndAnXrefNameAnotherFileHas_AndSavesARelativePath()
        {
            string folder = Path.Combine(Path.GetTempPath(), "b2x-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(folder, "sub"));

            try
            {
                var part = new DxfDatabase("AC1027");
                part.ModelSpace.AppendEntity(Line(0, 0, 5, 5));
                string file = Path.Combine(folder, "PART.dxf");
                string other = Path.Combine(folder, "sub", "PART.dxf");
                part.Save(file);
                part.Save(other);
                string self = Path.Combine(folder, "plan.dxf");
                var database = new DxfDatabase("AC1027");
                database.Save(self);
                var document = CadDocument.Open(self);
                Block(document, "A", Line(0, 0, 10, 0));
                Block(document, "B", Line(0, 0, 10, 0));
                CadCommandSession session = Session(document);
                string before = document.Database.ToText();

                Run(session, "BLOCKTOXREF", "A", self);

                Assert.False(session.IsRunning);
                Assert.Contains("Possible circular reference to current drawing.", session.History);
                Assert.Equal(before, document.Database.ToText());

                Run(session, "BLOCKTOXREF", "A", file, Enter);
                Assert.False(Path.IsPathRooted(document.Database.BlockTable["PART"].PathName));
                before = document.Database.ToText();

                Run(session, "BLOCKTOXREF", "B", other);

                Assert.False(session.IsRunning);
                Assert.Contains(
                    "Xref \"PART\" names another file: give this one a name of its own, as name=path.",
                    session.History
                );
                Assert.Equal(before, document.Database.ToText());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData("LAYOUTMERGE")]
        [InlineData("-LAYOUTMERGE")]
        [InlineData("BLOCKTOXREF")]
        [InlineData("-BLOCKTOXREF")]
        public void WhatMovesLayoutsOrXrefsIsRefused_InTheBlockEditorAndWhileAReferenceIsEdited(string command)
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            DxfBlockTableRecord block = Block(document, "HOLD", Line(0, 0, 10, 0));
            Add(document, new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            document.ApplyEdit("draw", null, s => s.Append(Sheet(document, "Layout1"), Line(0, 0, 100, 0)));

            Run(session, "-BEDIT", "HOLD", command);

            Assert.False(session.IsRunning);
            Assert.Contains(CadBlockEditor.NotAllowed, session.History);
            Run(session, "BCLOSE", "Discard");
            Run(session, "-REFEDIT", P(5, 0), Enter, Enter);
            Assert.NotNull(document.RefEdit);
            string before = document.Database.ToText();

            Run(session, command);

            Assert.False(session.IsRunning);
            Assert.Equal(before, document.Database.ToText());
        }

        [Theory]
        [InlineData("XLINE")]
        [InlineData("RAY")]
        [InlineData("LEADER")]
        public void ClipIt_TakesNoEdgeThatHasNoOutline(string kind)
        {
            CadDocument document = Metric();
            DxfBlockTableRecord block = Block(document, "B", Line(0, 0, 10, 0));
            DxfBlockReference insert = Add(document, new DxfBlockReference(new GeoPoint3(0, 0, 0), block));
            var leader = new DxfLeader();
            leader.AppendVertex(new GeoPoint3(1, 1, 0));
            leader.AppendVertex(new GeoPoint3(5, 5, 0));
            leader.AppendVertex(new GeoPoint3(8, 1, 0));
            DxfEntity edge =
                kind == "XLINE" ? new DxfXline { BasePoint = new GeoPoint3(1, 1, 0), UnitDir = GeoVector3.XAxis }
                : kind == "RAY" ? new DxfRay { BasePoint = new GeoPoint3(1, 1, 0), UnitDir = GeoVector3.XAxis }
                : (DxfEntity)leader;
            Add(document, edge);
            CadCommandSession session = Session(document);

            Run(session, "CLIPIT", new[] { edge.Handle });

            Assert.StartsWith("Pick a POLYLINE, CIRCLE, ARC, ELLIPSE, or TEXT object", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void Extrim_AndFastSel_LeaveWhatIsOnALayerOffOrFrozen()
        {
            CadDocument document = Metric();
            DxfCircle edge = Add(document, new DxfCircle(new GeoPoint3(0, 0, 0), GeoVector3.ZAxis, 10));
            DxfLine off = Add(document, Line(-20, 3, 20, 3));
            DxfLine frozen = Add(document, Line(-20, 4, 20, 4));
            DxfLine shown = Add(document, Line(-20, 5, 20, 5));
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "OFF" });
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "FR" });
            document.ApplyEdit("layers", null, s =>
            {
                off.Layer = "OFF";
                frozen.Layer = "FR";
                s.Database.LayerTable["OFF"].IsOff = true;
                s.Database.LayerTable["FR"].IsFrozen = true;
            });
            CadCommandSession session = Session(document);

            Run(session, "EXTRIM", new[] { edge.Handle }, P(50, 50));

            Near(new GeoPoint3(-20, 3, 0), off.StartPoint);
            Near(new GeoPoint3(-20, 4, 0), frozen.StartPoint);
            var cut = (DxfLine)document.FindEntity(shown.Handle);
            Assert.True(cut.StartPoint.X > -10);

            // Where the hidden lines cross, FASTSEL touches the line shown and not them.
            DxfLine across = Add(document, Line(0, 2, 0, 12));
            Run(session, "FASTSEL", new[] { across.Handle });
            Assert.DoesNotContain(off.Handle, document.Selection.Handles);
            Assert.DoesNotContain(frozen.Handle, document.Selection.Handles);
        }

        [Fact]
        public void DimEx_AndDimIm_AFileThatCannotBeWrittenOrRead_SayWhy()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);

            Run(session, "DIMEX", "a*b", "*");

            Assert.False(session.IsRunning);
            Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));

            string held = Path.Combine(Path.GetTempPath(), "held-" + Guid.NewGuid().ToString("N") + ".dim");

            try
            {
                using (new FileStream(held, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    Run(session, "DIMIM", held);
                }

                Assert.False(session.IsRunning);
                Assert.DoesNotContain(session.History, l => l.StartsWith("*Error*", StringComparison.Ordinal));
            }
            finally
            {
                File.Delete(held);
            }
        }

        [Fact]
        public void LayoutMerge_PutsTheLowerLeftOfEachLayoutBesideWhatIsThere_WhereverItsObjectsStood()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            Run(session, "LAYOUT", "New", "Two");
            DxfLine second = null;
            document.ApplyEdit("draw", null, s => s.Append(Sheet(document, "Layout1"), Line(0, 0, 100, 0)));
            document.ApplyEdit("draw", null, s => s.Append(Sheet(document, "Two"), second = Line(-60, 200, -20, 230)));

            Run(session, "LAYOUTMERGE", "Two", "Layout1", Enter);

            var moved = (DxfLine)document.FindEntity(second.Handle);
            Near(new GeoPoint3(125, 0, 0), moved.StartPoint);
            Near(new GeoPoint3(165, 30, 0), moved.EndPoint);
        }

        [Theory]
        [InlineData(true, false, 4.4, 9.96, 9.9, 12.5)]
        [InlineData(false, true, 10.1, 7.5, 15.6, 10.04)]
        public void TextMask_OfWordsBackwardOrUpsideDown_CoversThemWhereTheyStand(
            bool backward,
            bool upsideDown,
            double left,
            double bottom,
            double right,
            double top
        )
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(10, 10, 0),
                    TextString = "abc",
                    Height = 2.5,
                }
            );
            text.IsMirroredInX = backward;
            text.IsMirroredInY = upsideDown;

            Run(session, "TEXTMASK", "Offset", "0", new[] { text.Handle }, Enter);

            GeoAabb3 mask = All<DxfWipeout>(document.ModelSpace).Single().GeometricExtents;
            Assert.Equal(left, mask.Min.X, 0.15);
            Assert.Equal(bottom, mask.Min.Y, 0.15);
            Assert.Equal(right, mask.Max.X, 0.15);
            Assert.Equal(top, mask.Max.Y, 0.15);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TextMaskAndTCircle_MeasureAnAnnotativeText_AsTheCurrentScaleShowsIt(bool multiline)
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            DxfEntity text = multiline
                ? (DxfEntity)Add(
                    document,
                    new DxfMText
                    {
                        Location = new GeoPoint3(10, 10, 0),
                        Contents = "abc",
                        TextHeight = 2.5,
                    }
                )
                : Add(
                    document,
                    new DxfDBText
                    {
                        Position = new GeoPoint3(10, 10, 0),
                        TextString = "abc",
                        Height = 2.5,
                    }
                );
            text.Annotative = DxfAnnotativeStates.True;
            Run(session, "CANNOSCALE", "1:50");
            Run(session, "-OBJECTSCALE", new[] { text.Handle }, Enter, "A", "1:50", Enter);

            Run(session, "TCIRCLE", new[] { text.Handle }, Enter, "0.001", "Rectangles", "Variable");

            GeoAabb3 frame = All<DxfPolyline>(document.ModelSpace).Single().GeometricExtents;
            Assert.InRange(frame.Max.Y - frame.Min.Y, 100.0, 140.0);
            Assert.InRange(frame.Max.X - frame.Min.X, 200.0, 320.0);
        }

        [Fact]
        public void TextFit_OfAnAnnotativeText_MakesTheWordsShownReachThePoint()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(10, 10, 0),
                    TextString = "abc",
                    Height = 2.5,
                }
            );
            text.Annotative = DxfAnnotativeStates.True;
            Run(session, "CANNOSCALE", "1:50");
            Run(session, "-OBJECTSCALE", new[] { text.Handle }, Enter, "A", "1:50", Enter);

            Run(session, "TEXTFIT", new[] { text.Handle }, P(560, 10));

            // As wide as from (10, 10) to (560, 10) at 1:50, where the words were about 275 wide.
            Assert.Equal(2.0, ((DxfDBText)document.FindEntity(text.Handle)).WidthFactor, 0.05);
        }

        [Fact]
        public void PsTScale_OfAnAnnotativeText_GivesTheWordsShownTheHeightOfTheSheet()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "pst-anno.dxf");
            DxfDBText text = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(10, 20, 0),
                    TextString = "Plate",
                    Height = 4.0,
                }
            );
            text.Annotative = DxfAnnotativeStates.True;
            CadCommandSession session = Session(document);
            Run(session, "CANNOSCALE", "1:50");
            Run(session, "-OBJECTSCALE", new[] { text.Handle }, Enter, "A", "1:50", Enter);
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            Assert.True(document.ShowSpace(layout).Succeeded);
            Run(session, "MVIEW", P(20, 20), P(150, 120));
            DxfViewport viewport = layout.Layout.GetViewports().First(v => v.Number != 1 && !v.IsErased);
            document.ApplyEdit(
                "scale",
                new[] { new CadEditRecord(CadEditRecordKind.PropertyChanged, viewport.Handle, "Scale") },
                s => viewport.CustomScale = 0.02
            );
            document.WorkThrough(viewport.Handle, "MSPACE");
            session = Session(document);

            Run(session, "PSTSCALE", new[] { text.Handle }, Enter, "Set", "3", "Existing");

            var scaled = (DxfDBText)document.FindEntity(text.Handle);
            Assert.Equal(150.0, CadCommands.ShownText(document, scaled).Height, 6);
        }

        [Fact]
        public void TextMask_OfTextsOverOneAnother_LeavesEveryTextAboveEveryMask()
        {
            CadDocument document = Metric();
            CadCommandSession session = Session(document);
            DxfDBText first = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 0, 0),
                    TextString = "first",
                    Height = 2.5,
                }
            );
            DxfDBText second = Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(5, 1, 0),
                    TextString = "second",
                    Height = 2.5,
                }
            );

            Run(session, "TEXTMASK", new[] { first.Handle, second.Handle }, Enter);

            var order = document.ModelSpace.Block.DrawOrderTable.GetFullDrawOrder().ToList();
            Assert.True(order.FindLastIndex(e => e is DxfWipeout) < order.FindIndex(e => e is DxfDBText));
            Assert.True(document.Undo());
            Assert.Empty(All<DxfWipeout>(document.ModelSpace));
            Assert.Empty(document.Groups());
            AssertReopens(document);
        }

        [Fact]
        public void BreakLine_TimesDimscale_AndXList_NamesTheColourOfTheObjectPicked()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DIMSCALE", "2");

            Run(session, "BREAKLINE", "Size", "10", "Extension", "2", "0,0", "100,0", Enter);

            DxfPolyline line = All<DxfPolyline>(document.ModelSpace).Single();
            Assert.Equal(-4.0, line.GetPoint2dAt(0).X, 9);
            Assert.Equal(40.0, line.GetPoint2dAt(1).X, 9);

            DxfLine red = Line(0, 0, 10, 0);
            red.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            Add(document, new DxfBlockReference(new GeoPoint3(0, 200, 0), Block(document, "INNER", red)));
            Run(session, "XLIST", P(5, 200));

            Assert.Contains(session.History, l =>
                l.StartsWith("Color:", StringComparison.Ordinal) && l.Contains("Red")
            );
        }
    }
}
