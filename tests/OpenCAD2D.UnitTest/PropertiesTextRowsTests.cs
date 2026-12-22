using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The text rows of Properties, JUSTIFYTEXT and the Type and Arrow size rows of a leader as AutoCAD 2021 writes them
    /// (accoreconsole, setpropertyvalue and JUSTIFYTEXT, "Plate 10" 5 high in arial.ttf, which is read from the Fonts folder of
    /// Windows).
    /// </summary>
    public sealed class PropertiesTextRowsTests
    {
        private static CadDocument Styled()
        {
            CadDocument document = Blank();
            document.Fonts = new CadFonts(
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) },
                null,
                null
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "A1",
                    FileName = "arial.ttf",
                    XScale = 1.0,
                }
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "A7",
                    FileName = "arial.ttf",
                    TextSize = 7.0,
                    XScale = 0.8,
                    ObliquingAngle = 10.0 * Math.PI / 180.0,
                }
            );
            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "BU",
                    FileName = "arial.ttf",
                    XScale = 1.0,
                    FlagBits = 6,
                }
            );
            return document;
        }

        private static DxfDBText Words(
            CadDocument document,
            double y,
            DxfAttachmentPoint justify = DxfAttachmentPoint.BaseLeft,
            double x10 = 0.0,
            double x11 = 0.0,
            double? y11 = null,
            double turn = 0.0
        )
        {
            var text = new DxfDBText
            {
                TextString = "Plate 10",
                Height = 5,
                Position = new GeoPoint3(x10, y, 0),
                Rotation = turn,
                TextStyleName = "A1",
            };
            document.Database.ModelSpace.AppendEntity(text);

            if (justify != DxfAttachmentPoint.BaseLeft)
            {
                text.Justify = justify;
                text.AlignmentPoint = new GeoPoint3(x11, y11 ?? y, 0);
                text.Position = new GeoPoint3(x10, y, 0);
            }

            return text;
        }

        private static void Set(CadDocument document, DxfDBText text, string label, string value)
        {
            CadEditResult result = CadPropertyEditor.Set(document, new[] { text.Handle }, label, value);
            Assert.True(result.Succeeded, label + ": " + result.Message);
        }

        private static void At(double x, double y, GeoPoint3 actual)
        {
            Assert.True(
                Math.Abs(actual.X - x) < 1E-3 && Math.Abs(actual.Y - y) < 1E-3,
                "expected (" + x + ", " + y + ") but was (" + actual.X + ", " + actual.Y + ")"
            );
        }

        private static CadPropertyRow Row(CadDocument document, DxfDBText text, string label) =>
            CadProperties
                .Describe(document, null, new[] { text.Handle })
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label);

        [Fact]
        public void AStyleGivesATextItsHeightWidthFactorObliquingAndDirection()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 130, DxfAttachmentPoint.BaseRight, 24.3690, 50);

            Set(document, text, "Style", "A7");

            Assert.Equal(7.0, text.Height, 9);
            Assert.Equal(0.8, text.WidthFactor, 9);
            Assert.Equal(10.0, text.Oblique * 180.0 / Math.PI, 9);
            Assert.False(text.IsMirroredInX);
            At(21.2933, 130, text.Position);
            At(50, 130, text.AlignmentPoint);

            Set(document, text, "Style", "BU");

            // A style of no fixed height leaves the height; its backwards and upside down come with it.
            Assert.Equal(7.0, text.Height, 9);
            Assert.Equal(1.0, text.WidthFactor, 9);
            Assert.Equal(0.0, text.Oblique, 9);
            Assert.True(text.IsMirroredInX && text.IsMirroredInY);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            var back = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal("A1", back.TextStyleName);
            Assert.Equal(5.0, back.Height, 9);
            Assert.Equal(1.0, back.WidthFactor, 9);
            At(24.3690, 130, back.Position);
        }

        [Fact]
        public void AStyleFitsAFittedAndAnAlignedTextAgain()
        {
            CadDocument document = Styled();
            DxfDBText fit = Words(document, 190, DxfAttachmentPoint.BaseFit, 0, 60);
            fit.WidthFactor = 2.3409;
            DxfDBText aligned = Words(document, 220, DxfAttachmentPoint.BaseAlign, 0, 60);
            aligned.Height = 11.7046;

            Set(document, fit, "Style", "A7");
            Set(document, aligned, "Style", "A7");

            Assert.Equal(7.0, fit.Height, 9);
            Assert.Equal(1.6721, fit.WidthFactor, 3);
            At(60, 190, fit.AlignmentPoint);
            Assert.Equal(14.6307, aligned.Height, 3);
            Assert.Equal(0.8, aligned.WidthFactor, 9);
        }

        [Fact]
        public void AStyleSetsAnAttributeDefinition()
        {
            CadDocument document = Styled();
            var definition = new DxfAttributeDefinition
            {
                Tag = "TAGA",
                TextString = "d",
                Height = 4,
                Position = new GeoPoint3(0, 200, 0),
                WidthFactor = 0.5,
                TextStyleName = "A1",
            };
            document.Database.ModelSpace.AppendEntity(definition);

            Set(document, definition, "Style", "A7");

            Assert.Equal(7.0, definition.Height, 9);
            Assert.Equal(0.8, definition.WidthFactor, 9);
        }

        [Theory]
        [InlineData("Center", -11.0985, 93.5923)]
        [InlineData("Right", -22.1971, 87.1845)]
        [InlineData("Middle", -9.8647, 91.4553)]
        [InlineData("Top left", 2.5, 95.6699)]
        [InlineData("Bottom right", -22.9372, 88.4664)]
        public void TheJustifyRowHoldsTheTextByItsOldInsertionPoint(string choice, double x, double y)
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100, turn: Math.PI / 6.0);

            Set(document, text, "Justify", choice);

            At(0, 100, text.AlignmentPoint);
            At(x, y, text.Position);

            // Back to Left, the text is put at the point it was held by.
            Set(document, text, "Justify", "Left");
            At(0, 100, text.Position);
        }

        [Theory]
        [InlineData("Aligned")]
        [InlineData("Fit")]
        public void TheJustifyRowEndsAnAlignedOrFittedTextAtItsAdvance(string choice)
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100);

            Set(document, text, "Justify", choice);

            At(0, 100, text.Position);
            At(25.6310, 100, text.AlignmentPoint);
            Assert.Equal(5.0, text.Height, 6);
            Assert.Equal(1.0, text.WidthFactor, 6);
        }

        [Fact]
        public void TheJustifyRowKeepsTheAlignmentPointOfAJustifiedText()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 130, DxfAttachmentPoint.BaseRight, 24.3690, 50);

            Set(document, text, "Justify", "Center");
            At(50, 130, text.AlignmentPoint);
            At(50 - 25.6310 / 2.0, 130, text.Position);

            Set(document, text, "Justify", "Fit");
            At(50, 130, text.Position);
            At(75.6310, 130, text.AlignmentPoint);
        }

        [Theory]
        [InlineData("_R", 25.6310, 100.0)]
        [InlineData("_F", 25.6310, 100.0)]
        [InlineData("_C", 12.8155, 100.0)]
        [InlineData("_TL", 0.0, 105.0)]
        public void JustifyTextGoesByTheAdvanceAndLeavesTheWords(string option, double x, double y)
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100);
            CadCommandSession session = Session(document);

            Run(session, "JUSTIFYTEXT", new[] { text.Handle }, Enter, option);

            At(0, 100, text.Position);
            At(x, y, text.AlignmentPoint);
        }

        [Fact]
        public void TextAlignmentRowsMoveAJustifiedTextAndPositionIsReadOnly()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 130, DxfAttachmentPoint.BaseRight, 24.3690, 50);

            Assert.True(Row(document, text, "Position X").IsReadOnly);
            Assert.False(Row(document, text, "Text alignment X").IsReadOnly);
            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Position X", "3").Refused);

            Set(document, text, "Text alignment X", "90");

            At(90, 130, text.AlignmentPoint);
            At(64.3690, 130, text.Position);
            Assert.Equal("90.0000", Row(document, text, "Text alignment X").Value);
        }

        [Fact]
        public void ALeftTextHasItsPositionAndReadOnlyTextAlignment()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100);

            Assert.False(Row(document, text, "Position X").IsReadOnly);
            Assert.True(Row(document, text, "Text alignment X").IsReadOnly);
            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Text alignment X", "3").Refused);
        }

        [Fact]
        public void TheTextRowsStandWhereAutoCadHasThem()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100);

            var groups = CadProperties.Describe(document, null, new[] { text.Handle }).Groups;
            string[] Labels(string title) => groups.Single(g => g.Title == title).Rows.Select(r => r.Label).ToArray();

            Assert.Equal(
                new[] { "Obliquing", "Text alignment X", "Text alignment Y", "Text alignment Z" },
                Labels("Text").Skip(Labels("Text").Length - 4)
            );
            Assert.Equal(new[] { "Upside down", "Backward" }, Labels("Misc"));
        }

        [Fact]
        public void APositionMovesOneEndOfAFittedTextOnly()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 190, DxfAttachmentPoint.BaseFit, 0, 60);
            text.WidthFactor = 2.3409;

            Set(document, text, "Position X", "30");

            At(30, 190, text.Position);
            At(60, 190, text.AlignmentPoint);
            Assert.Equal(2.3409 / 2.0, text.WidthFactor, 3);
        }

        [Fact]
        public void TextAlignmentTurnsAndResizesAnAlignedText()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 220, DxfAttachmentPoint.BaseAlign, 0, 60);
            text.Height = 11.7046;

            Set(document, text, "Text alignment Y", "250");

            Assert.Equal(13.0861, text.Height, 3);
            Assert.Equal(0.4636, text.Rotation, 3);
        }

        [Theory]
        [InlineData(DxfAttachmentPoint.BaseRight, 24.3690, 50.0, 130.0, "Backward", 75.6310, 130.0)]
        [InlineData(DxfAttachmentPoint.BaseRight, 24.3690, 50.0, 130.0, "Upside down", 24.3690, 130.0)]
        public void BackwardAndUpsideDownPlaceAJustifiedText(
            DxfAttachmentPoint justify,
            double x10,
            double x11,
            double y,
            string label,
            double x,
            double expectedY
        )
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, y, justify, x10, x11);

            Set(document, text, label, "Yes");

            At(x, expectedY, text.Position);
            At(x11, y, text.AlignmentPoint);
            Assert.Equal("Yes", Row(document, text, label).Value);

            Set(document, text, label, "No");
            At(x10, y, text.Position);
        }

        [Fact]
        public void ABackwardAndUpsideDownTextIsPlacedMirrored()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 160, DxfAttachmentPoint.TopCenter, 37.1845, 50);
            text.Position = new GeoPoint3(37.1845, 155, 0);

            Set(document, text, "Backward", "Yes");
            Set(document, text, "Upside down", "Yes");

            At(62.8155, 165, text.Position);
        }

        [Fact]
        public void ABackwardTextIsJustifiedTheWayItsWordsRun()
        {
            CadDocument document = Styled();
            DxfDBText kept = Words(document, 100);
            kept.IsMirroredInX = true;
            DxfDBText moved = Words(document, 130);
            moved.IsMirroredInX = true;

            Run(Session(document), "JUSTIFYTEXT", new[] { kept.Handle }, Enter, "_R");
            Set(document, moved, "Justify", "Fit");

            At(0, 100, kept.Position);
            At(-25.6310, 100, kept.AlignmentPoint);
            At(0, 130, moved.Position);
            At(-25.6310, 130, moved.AlignmentPoint);
        }

        [Fact]
        public void BackwardTurnsAFittedTextHalfRound()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 190, DxfAttachmentPoint.BaseFit, 0, 60);
            text.WidthFactor = 2.3409;

            Set(document, text, "Backward", "Yes");

            Assert.Equal(Math.PI, text.Rotation, 6);
            At(0, 190, text.Position);
            At(60, 190, text.AlignmentPoint);
        }

        [Fact]
        public void TheRowsOfSeveralTextsShowVariesAndChangeInOneStep()
        {
            CadDocument document = Styled();
            DxfDBText first = Words(document, 100);
            DxfDBText second = Words(document, 130, DxfAttachmentPoint.BaseRight, 24.3690, 50);
            second.IsMirroredInX = true;
            string[] both = { first.Handle, second.Handle };

            var rows = CadProperties.Describe(document, null, both).Groups.SelectMany(g => g.Rows).ToList();
            Assert.Equal("*VARIES*", rows.Single(r => r.Label == "Backward").Value);
            Assert.True(rows.Single(r => r.Label == "Position X").IsReadOnly);

            Assert.True(CadPropertyEditor.Set(document, both, "Style", "A7").Succeeded);
            Assert.Equal(new[] { 7.0, 7.0 }, new[] { first.Height, second.Height });
            Assert.False(second.IsMirroredInX);

            Assert.True(document.Undo());
            DxfDBText[] back = both.Select(handle => Entity<DxfDBText>(document, handle)).ToArray();
            Assert.Equal(new[] { 5.0, 5.0 }, back.Select(text => text.Height));
            Assert.True(back[1].IsMirroredInX);
        }

        private static CadDocument Annotated()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            document.Database.Cannoscale = "1:50";

            foreach ((string name, double height) in new[] { ("AF", 3.0), ("AN0", 0.0) })
            {
                var style = new DxfTextStyleTableRecord
                {
                    Name = name,
                    FileName = "arial.ttf",
                    TextSize = height,
                    XScale = 1.0,
                };
                document.Database.TextStyleTable.Add(style);
                style.Annotative = DxfAnnotativeStates.True;
            }

            document.Database.TextStyleTable.Add(
                new DxfTextStyleTableRecord
                {
                    Name = "P7",
                    FileName = "arial.ttf",
                    TextSize = 7.0,
                    XScale = 1.0,
                }
            );
            return document;
        }

        [Theory]
        [InlineData(true, "AF", 150.0, true)]
        [InlineData(false, "AF", 150.0, true)]
        [InlineData(true, "AN0", 125.0, true)]
        [InlineData(true, "P7", 7.0, false)]
        public void AnAnnotativeStyleGivesItsPaperHeightAtTheScale(
            bool annotative,
            string style,
            double height,
            bool expected
        )
        {
            CadDocument document = Annotated();
            var text = new DxfDBText { TextString = "Note", Height = 125.0 };
            document.Database.ModelSpace.AppendEntity(text);

            if (annotative)
            {
                text.Annotative = DxfAnnotativeStates.True;
            }

            Set(document, text, "Style", style);

            var after = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(height, after.Height, 9);
            Assert.Equal(expected, after.Annotative == DxfAnnotativeStates.True);

            Assert.True(document.Undo());
            Assert.Equal(125.0, Entity<DxfDBText>(document, text.Handle).Height, 9);
        }

        [Theory]
        [InlineData("Aligned", 100.0, 1.0, 0.0, 25.6310)]
        [InlineData("Fit", 100.0, 1.0, 0.0, 25.6310)]
        [InlineData("Aligned", 360.0, 0.5, 15.0, 12.8155)]
        [InlineData("Fit", 360.0, 0.5, 15.0, 12.8155)]
        public void TheJustifyRowLevelsATurnedTextMadeAlignedOrFitted(
            string choice,
            double y,
            double widthFactor,
            double oblique,
            double end
        )
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, y, turn: Math.PI / 6.0);
            text.WidthFactor = widthFactor;
            text.Oblique = oblique * Math.PI / 180.0;

            Set(document, text, "Justify", choice);

            Assert.Equal(0.0, text.Rotation, 9);
            At(0, y, text.Position);
            At(end, y, text.AlignmentPoint);
            Assert.Equal(widthFactor, text.WidthFactor, 6);
        }

        [Fact]
        public void JustifyTextKeepsTheTurnOfAnAlignedText()
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 100, turn: Math.PI / 6.0);

            Run(Session(document), "JUSTIFYTEXT", new[] { text.Handle }, Enter, "_A");

            Assert.Equal(Math.PI / 6.0, text.Rotation, 9);
            At(22.1971, 112.8155, text.AlignmentPoint);
        }

        [Theory]
        [InlineData("Left", 5.0, 1.0)]
        [InlineData("Right", 5.0, 1.0)]
        [InlineData("Aligned", 11.7046, 1.0)]
        public void LeavingFitByTheJustifyRowSetsTheWidthFactorToOne(string choice, double height, double width)
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 190, DxfAttachmentPoint.BaseFit, 0, 60);
            text.WidthFactor = 2.3409;

            Set(document, text, "Justify", choice);

            Assert.Equal(height, text.Height, 3);
            Assert.Equal(width, text.WidthFactor, 6);
        }

        [Theory]
        [InlineData("UD", 0.3218)]
        [InlineData("BK", 3.4633)]
        public void ChangeGivesAFittedTextAllOfAStyle(string style, double rotation)
        {
            CadDocument document = Styled();

            foreach ((string name, int flags) in new[] { ("UD", 4), ("BK", 2) })
            {
                document.Database.TextStyleTable.Add(
                    new DxfTextStyleTableRecord
                    {
                        Name = name,
                        FileName = "arial.ttf",
                        XScale = 0.9,
                        ObliquingAngle = -8.0 * Math.PI / 180.0,
                        FlagBits = (byte)flags,
                    }
                );
            }

            DxfDBText text = Words(document, 50, DxfAttachmentPoint.BaseFit, 0, 30, 60);
            text.TextString = "Beam 3";
            text.Height = 4;

            Run(Session(document), "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, style, Enter, Enter);

            var after = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(style, after.TextStyleName);
            Assert.Equal(style == "UD", after.IsMirroredInY);
            Assert.Equal(style == "BK", after.IsMirroredInX);
            Assert.Equal(-8.0, after.Oblique * 180.0 / Math.PI - (after.Oblique > Math.PI ? 360.0 : 0.0), 6);
            Assert.Equal(rotation, after.Rotation, 3);
            Assert.Equal(1.6421, after.WidthFactor, 3);
        }

        [Fact]
        public void ChangeGivesATextTheHeightOfAnAnnotativeStyleAtTheScale()
        {
            CadDocument document = Annotated();
            var text = new DxfDBText { TextString = "Note", Height = 125.0 };
            document.Database.ModelSpace.AppendEntity(text);

            Run(Session(document), "CHANGE", new[] { text.Handle }, Enter, Enter, Enter, "AF", Enter, Enter);

            var after = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(150.0, after.Height, 9);
            Assert.Equal(DxfAnnotativeStates.True, after.Annotative);
        }

        [Theory]
        [InlineData(null, 7.0)]
        [InlineData(2.0, 2.0)]
        public void EditTextGivesATextAllOfAStyleAndAHeightAskedForWins(double? asked, double height)
        {
            CadDocument document = Styled();
            DxfDBText text = Words(document, 130, DxfAttachmentPoint.BaseRight, 24.3690, 50);
            CadMakeArgs args = new CadMakeArgs().Set("handle", text.Handle).Set("style", "A7");

            if (asked.HasValue)
            {
                args.Set("height", asked.Value);
            }

            CadMake.Run(document, "edit_text", args);

            var after = Entity<DxfDBText>(document, text.Handle);
            Assert.Equal(height, after.Height, 9);
            Assert.Equal(0.8, after.WidthFactor, 9);
            Assert.Equal(10.0, after.Oblique * 180.0 / Math.PI, 9);
            At(50 - 28.7067 * height / 7.0, 130, after.Position);
        }

        private static CadDocument Leading(out CadCommandSession session)
        {
            CadDocument document = Blank();
            document.Database.Dimtxt = 2.5;
            document.Database.Dimasz = 2.5;
            document.Database.Dimgap = 0.625;
            document.Database.Dimtad = 1;
            document.Database.Dimscale = 1.0;
            session = Session(document);
            return document;
        }

        private static DxfLeader TheLeader(CadDocument document) =>
            document.Database.ModelSpace.OfType<DxfLeader>().Single();

        private static void Vertices(DxfLeader leader, params double[] xy)
        {
            Assert.Equal(xy.Length / 2, leader.NumVertices);

            for (int i = 0; i < leader.NumVertices; i++)
            {
                At(xy[2 * i], xy[2 * i + 1], leader.VertexAt(i));
            }
        }

        [Fact]
        public void ALeadersArrowSizeMovesItsHookAndSplineDropsIt()
        {
            CadDocument document = Leading(out CadCommandSession session);
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "Leader note", Enter);
            DxfLeader leader = TheLeader(document);
            string[] handle = { leader.Handle };
            Vertices(leader, 0, 0, 17.5, 20, 20, 20);

            Assert.True(CadPropertyEditor.Set(document, handle, "Arrow size", "5").Succeeded);
            Vertices(TheLeader(document), 0, 0, 15, 20, 20, 20);

            Assert.True(CadPropertyEditor.Set(document, handle, "Type", "Spline").Succeeded);
            Assert.True(TheLeader(document).IsSplined);
            Assert.False(TheLeader(document).HasHookLine);
            Vertices(TheLeader(document), 0, 0, 20, 20);

            Assert.True(CadPropertyEditor.Set(document, handle, "Type", "Straight").Succeeded);
            Assert.True(TheLeader(document).HasHookLine);
            Vertices(TheLeader(document), 0, 0, 15, 20, 20, 20);

            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(document.Undo());
            Assert.True(TheLeader(document).HasHookLine);
            Vertices(TheLeader(document), 0, 0, 17.5, 20, 20, 20);
        }

        [Fact]
        public void ALeaderRunningLeftHooksToTheOtherSide()
        {
            CadDocument document = Leading(out CadCommandSession session);
            Run(session, "LEADER", P(100, 0), P(80, 20), Enter, "Left words", Enter);
            string[] handle = { TheLeader(document).Handle };

            Assert.True(CadPropertyEditor.Set(document, handle, "Arrow size", "5").Succeeded);

            Vertices(TheLeader(document), 100, 0, 85, 20, 80, 20);
        }

        [Fact]
        public void ALeaderOfNoHookKeepsItsVertices()
        {
            CadDocument document = Leading(out CadCommandSession session);
            Run(session, "LEADER", P(0, 100), P(20, 120), P(40, 120), Enter, "Three", Enter);
            string[] handle = { TheLeader(document).Handle };
            Vertices(TheLeader(document), 0, 100, 20, 120, 40, 120);

            Assert.True(CadPropertyEditor.Set(document, handle, "Arrow size", "5").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, handle, "Type", "Spline").Succeeded);
            Assert.True(CadPropertyEditor.Set(document, handle, "Type", "Straight").Succeeded);

            Vertices(TheLeader(document), 0, 100, 20, 120, 40, 120);
            Assert.False(TheLeader(document).HasHookLine);
        }
    }
}
