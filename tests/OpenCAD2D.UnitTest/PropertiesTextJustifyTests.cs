using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The Justify row of a TEXT and of an MTEXT in Properties: AutoCAD 2021's choices, a TEXT held by the point it was held
    /// by and its words moved about it (measured with setpropertyvalue: "Plate 10" 5 high left at (0, 100), justified Right,
    /// has 11 = (0, 100) and 10 = (-33.333, 100) in txt.shx), setting an MTEXT's attachment, *VARIES* across a multi-selection
    /// and one undo step per edit.
    /// </summary>
    public sealed class PropertiesTextJustifyTests
    {
        private static CadPropertyRow Row(CadDocument document, string[] handles, string label) =>
            CadProperties
                .Describe(document, null, handles)
                .Groups.SelectMany(g => g.Rows)
                .Single(r => r.Label == label);

        private static DisplayBox Box(CadDocument document, string handle) =>
            document
                .GetDisplay(document.ModelSpace)
                .Items.Single(i => string.Equals(i.Handle, handle, StringComparison.OrdinalIgnoreCase))
                .Bounds;

        private static void SameBox(DisplayBox expected, DisplayBox actual, string label)
        {
            Assert.True(Math.Abs(expected.MinX - actual.MinX) < 1E-6, label + " MinX");
            Assert.True(Math.Abs(expected.MinY - actual.MinY) < 1E-6, label + " MinY");
            Assert.True(Math.Abs(expected.MaxX - actual.MaxX) < 1E-6, label + " MaxX");
            Assert.True(Math.Abs(expected.MaxY - actual.MaxY) < 1E-6, label + " MaxY");
        }

        /// <summary>
        /// The box <paramref name="box"/> of <paramref name="text"/> moved back by the way JUSTIFYTEXT, which keeps the words,
        /// sets the alignment point from the start: what stays in place when the point the text is held by stays instead.
        /// </summary>
        private static DisplayBox Held(DisplayBox box, DxfDBText text, string option)
        {
            CadDocument document = Blank();
            var copy = new DxfDBText
            {
                Position = text.Position,
                Height = text.Height,
                Rotation = text.Rotation,
                TextString = text.TextString,
            };
            document.Database.ModelSpace.AppendEntity(copy);
            Run(Session(document), "JUSTIFYTEXT", new[] { copy.Handle }, Enter, option);

            double x = copy.Position.X - copy.AlignmentPoint.X;
            double y = copy.Position.Y - copy.AlignmentPoint.Y;
            return DisplayBox.Empty.Add(box.MinX + x, box.MinY + y).Add(box.MaxX + x, box.MaxY + y);
        }

        [Fact]
        public void TextJustifyListsAutoCad2021ChoicesInOrder()
        {
            CadDocument document = Blank();
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5,
                TextString = "HELLO",
            };
            document.Database.ModelSpace.AppendEntity(text);

            CadPropertyRow row = Row(document, new[] { text.Handle }, "Justify");
            Assert.Equal("Left", row.Value);
            Assert.False(row.IsReadOnly);
            Assert.Equal(
                new[]
                {
                    "Left",
                    "Center",
                    "Right",
                    "Aligned",
                    "Middle",
                    "Fit",
                    "Top left",
                    "Top center",
                    "Top right",
                    "Middle left",
                    "Middle center",
                    "Middle right",
                    "Bottom left",
                    "Bottom center",
                    "Bottom right",
                },
                row.Choices
            );
        }

        [Theory]
        [InlineData("Center", "C", DxfAttachmentPoint.BaseCenter)]
        [InlineData("Right", "R", DxfAttachmentPoint.BaseRight)]
        [InlineData("Middle", "M", DxfAttachmentPoint.BaseMid)]
        [InlineData("Top left", "TL", DxfAttachmentPoint.TopLeft)]
        [InlineData("Middle center", "MC", DxfAttachmentPoint.MiddleCenter)]
        [InlineData("Bottom right", "BR", DxfAttachmentPoint.BottomRight)]
        public void ChangingTextJustifyHoldsTheTextWhereItWasHeld_AndUndoesInOneStep(
            string choice,
            string option,
            DxfAttachmentPoint expected
        )
        {
            CadDocument document = Blank();
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5,
                Rotation = 0.4,
                TextString = "HELLO",
            };
            document.Database.ModelSpace.AppendEntity(text);
            string handle = text.Handle;
            DisplayBox before = Box(document, handle);
            DisplayBox held = Held(before, text, option);

            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, "Justify", choice);
            Assert.True(result.Succeeded, result.Message);

            DxfDBText after = Entity<DxfDBText>(document, handle);
            Assert.Equal(expected, after.Justify);
            Assert.Equal(choice, Row(document, new[] { handle }, "Justify").Value);
            Near(new GeoPoint3(10, 10, 0), after.AlignmentPoint);
            SameBox(held, Box(document, handle), choice);

            // Returning to Left starts the words at that point again.
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Justify", "Left").Succeeded);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, Entity<DxfDBText>(document, handle).Justify);
            SameBox(before, Box(document, handle), "Back to Left from " + choice);

            // Undo back to choice, then Undo back to original Left.
            Assert.True(document.Undo());
            Assert.Equal(expected, Entity<DxfDBText>(document, handle).Justify);
            Assert.True(document.Undo());
            Assert.Equal(DxfAttachmentPoint.BaseLeft, Entity<DxfDBText>(document, handle).Justify);
            Near(new GeoPoint3(10, 10, 0), Entity<DxfDBText>(document, handle).Position);
        }

        [Theory]
        [InlineData("Aligned", DxfAttachmentPoint.BaseAlign)]
        [InlineData("Fit", DxfAttachmentPoint.BaseFit)]
        public void TextJustifyAlignedAndFitHoldBothEndsOfBaseline_AndUndoInOneStep(
            string choice,
            DxfAttachmentPoint expected
        )
        {
            CadDocument document = Blank();
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                Height = 5,
                TextString = "HELLO",
            };
            document.Database.ModelSpace.AppendEntity(text);
            string handle = text.Handle;
            DisplayBox before = Box(document, handle);

            CadEditResult result = CadPropertyEditor.Set(document, new[] { handle }, "Justify", choice);
            Assert.True(result.Succeeded, result.Message);

            DxfDBText after = Entity<DxfDBText>(document, handle);
            Assert.Equal(expected, after.Justify);
            Assert.Equal(choice, Row(document, new[] { handle }, "Justify").Value);
            Near(new GeoPoint3(10, 10, 0), after.Position);
            Assert.Equal(before.MaxX, after.AlignmentPoint.X, 6);
            Assert.Equal(10.0, after.AlignmentPoint.Y, 6);

            Assert.True(document.Undo());
            Assert.Equal(DxfAttachmentPoint.BaseLeft, Entity<DxfDBText>(document, handle).Justify);
        }

        [Fact]
        public void TextJustifyMiddleCenterMovesAlignmentPointToMiddleOfText_AndRefusesUnknownChoice()
        {
            CadDocument document = Blank();
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 30, 0),
                Height = 5,
                TextString = "HELLO",
            };
            document.Database.ModelSpace.AppendEntity(text);
            string handle = text.Handle;
            DisplayBox before = Box(document, handle);
            DisplayBox held = Held(before, text, "MC");

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Justify", "Middle center").Succeeded);
            DxfDBText moved = Entity<DxfDBText>(document, handle);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, moved.Justify);
            Near(new GeoPoint3(10, 30, 0), moved.AlignmentPoint);
            SameBox(held, Box(document, handle), "Middle center");

            CadEditResult refused = CadPropertyEditor.Set(document, new[] { handle }, "Justify", "Sideways");
            Assert.True(refused.Refused);
        }

        [Fact]
        public void MultipleTextsWithDifferentJustificationsShowVaries_AndEditInOneUndoStep()
        {
            CadDocument document = Blank();
            var first = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                Height = 5,
                TextString = "ONE",
            };
            var second = new DxfDBText
            {
                Position = new GeoPoint3(0, 20, 0),
                AlignmentPoint = new GeoPoint3(20, 20, 0),
                Justify = DxfAttachmentPoint.BaseRight,
                Height = 5,
                TextString = "TWO",
            };
            document.Database.ModelSpace.AppendEntity(first);
            document.Database.ModelSpace.AppendEntity(second);
            string[] both = { first.Handle, second.Handle };
            double secondBottom = Box(document, second.Handle).MinY;

            Assert.Equal("*VARIES*", Row(document, both, "Justify").Value);
            Assert.True(CadPropertyEditor.Set(document, both, "Justify", "Top center").Succeeded);
            Assert.Equal("Top center", Row(document, both, "Justify").Value);
            Near(new GeoPoint3(0, 0, 0), first.AlignmentPoint);
            Near(new GeoPoint3(20, 20, 0), second.AlignmentPoint);
            Assert.Equal(-5.0, Box(document, first.Handle).MinY, 6);
            Assert.Equal(secondBottom - 5.0, Box(document, second.Handle).MinY, 6);

            Assert.True(document.Undo());
            Assert.Equal("*VARIES*", Row(document, both, "Justify").Value);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, Entity<DxfDBText>(document, first.Handle).Justify);
            Assert.Equal(DxfAttachmentPoint.BaseRight, Entity<DxfDBText>(document, second.Handle).Justify);
        }

        [Fact]
        public void MTextJustifyListsNineAttachments_SetsAttachmentInOneUndoStep_AndShowsVariesWhenSelectedTogether()
        {
            CadDocument document = Blank();
            var first = new DxfMText
            {
                Location = new GeoPoint3(10, 50, 0),
                TextHeight = 5,
                Width = 50,
                Attachment = DxfAttachmentPoint.TopLeft,
                Contents = "ONE",
            };
            var second = new DxfMText
            {
                Location = new GeoPoint3(10, 20, 0),
                TextHeight = 5,
                Width = 50,
                Attachment = DxfAttachmentPoint.BottomRight,
                Contents = "TWO",
            };
            document.Database.ModelSpace.AppendEntity(first);
            document.Database.ModelSpace.AppendEntity(second);
            string[] both = { first.Handle, second.Handle };

            CadPropertyRow single = Row(document, new[] { first.Handle }, "Justify");
            Assert.Equal(
                new[]
                {
                    "Top left",
                    "Top center",
                    "Top right",
                    "Middle left",
                    "Middle center",
                    "Middle right",
                    "Bottom left",
                    "Bottom center",
                    "Bottom right",
                },
                single.Choices
            );
            Assert.Equal("*VARIES*", Row(document, both, "Justify").Value);

            Assert.True(CadPropertyEditor.Set(document, both, "Justify", "Middle center").Succeeded);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, Entity<DxfMText>(document, first.Handle).Attachment);
            Assert.Equal(DxfAttachmentPoint.MiddleCenter, Entity<DxfMText>(document, second.Handle).Attachment);
            Assert.Equal("Middle center", Row(document, both, "Justify").Value);

            Assert.True(document.Undo());
            Assert.Equal(DxfAttachmentPoint.TopLeft, Entity<DxfMText>(document, first.Handle).Attachment);
            Assert.Equal(DxfAttachmentPoint.BottomRight, Entity<DxfMText>(document, second.Handle).Attachment);
        }
    }
}
