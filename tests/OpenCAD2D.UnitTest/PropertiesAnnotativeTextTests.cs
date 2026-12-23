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
    /// Properties palette rows of annotative TEXT, MTEXT and ATTDEF: Paper text height and Model text height replace
    /// Height / Text height in AutoCAD 2021's order, editing updates all scale representations in one undo step,
    /// MTEXT's Model text height is read-only (while TEXT and ATTDEF allow editing it, as measured in AutoCAD 2021),
    /// multi-scale fallback uses the entity's default scale, paper space uses 1:1, and multi-select merges to *VARIES*.
    /// </summary>
    public sealed class PropertiesAnnotativeTextTests
    {
        private static CadDocument ScaledDocument(string cannoscale = "1:50")
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "metric.dxf");
            document.Database.Cannoscale = cannoscale;
            return document;
        }

        private static DxfAnnotationScale Scale(CadDocument document, string name) =>
            (DxfAnnotationScale)
                document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext(name);

        private static CadPropertyGroup TextGroup(CadDocument document, params string[] handles) =>
            CadProperties.Describe(document, null, handles).Groups.Single(g => g.Title == "Text");

        private static CadPropertyRow Row(CadDocument document, string label, params string[] handles) =>
            TextGroup(document, handles).Rows.FirstOrDefault(r => r.Label == label);

        private static string[] Labels(CadDocument document, params string[] handles) =>
            TextGroup(document, handles).Rows.Select(r => r.Label).ToArray();

        private static DxfDBText MakeAnnotativeText(
            CadDocument document,
            string cannoscale,
            double paperHeight,
            string contents = "Note"
        )
        {
            document.Database.Cannoscale = cannoscale;
            double ratio = Scale(document, cannoscale).Scale;
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = contents,
                Height = paperHeight / ratio,
            };
            document.Database.ModelSpace.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            return text;
        }

        private static DxfMText MakeAnnotativeMText(
            CadDocument document,
            string cannoscale,
            double paperHeight,
            string contents = "Title"
        )
        {
            document.Database.Cannoscale = cannoscale;
            double ratio = Scale(document, cannoscale).Scale;
            var mtext = new DxfMText
            {
                Location = new GeoPoint3(0, 20, 0),
                Contents = contents,
                TextHeight = paperHeight / ratio,
            };
            document.Database.ModelSpace.AppendEntity(mtext);
            mtext.Annotative = DxfAnnotativeStates.True;
            return mtext;
        }

        private static DxfAttributeDefinition MakeAnnotativeAttdef(
            CadDocument document,
            string cannoscale,
            double paperHeight
        )
        {
            document.Database.Cannoscale = cannoscale;
            double ratio = Scale(document, cannoscale).Scale;
            var attdef = new DxfAttributeDefinition
            {
                Position = new GeoPoint3(0, 40, 0),
                Tag = "CODE",
                Prompt = "Code",
                TextString = "A1",
                Height = paperHeight / ratio,
            };
            document.Database.ModelSpace.AppendEntity(attdef);
            attdef.Annotative = DxfAnnotativeStates.True;
            return attdef;
        }

        [Theory]
        [InlineData("1:1", 2.5, "2.5000", "2.5000")]
        [InlineData("1:2", 2.5, "2.5000", "5.0000")]
        [InlineData("1:50", 2.5, "2.5000", "125.0000")]
        [InlineData("2:1", 4.0, "4.0000", "2.0000")]
        public void AnnotativeTextShowsPaperAndModelTextHeightInAutoCadOrderAndOmitsHeight(
            string scaleName,
            double paperHeight,
            string expectedPaper,
            string expectedModel
        )
        {
            CadDocument document = ScaledDocument(scaleName);
            DxfDBText text = MakeAnnotativeText(document, scaleName, paperHeight);

            Assert.Equal(
                new[]
                {
                    "Contents",
                    "Style",
                    "Annotative",
                    "Annotative scale",
                    "Justify",
                    "Paper text height",
                    "Model text height",
                    "Rotation",
                    "Width factor",
                    "Obliquing",
                    "Text alignment X",
                    "Text alignment Y",
                    "Text alignment Z",
                },
                Labels(document, text.Handle)
            );
            Assert.Null(Row(document, "Height", text.Handle));

            CadPropertyRow paper = Row(document, "Paper text height", text.Handle);
            CadPropertyRow model = Row(document, "Model text height", text.Handle);
            Assert.NotNull(paper);
            Assert.NotNull(model);
            Assert.Equal(expectedPaper, paper.Value);
            Assert.Equal(expectedModel, model.Value);
            Assert.False(paper.IsReadOnly);
            Assert.False(model.IsReadOnly);
        }

        [Fact]
        public void NonAnnotativeTextShowsOnlyHeightInAutoCadOrderAndRefusesPaperOrModelHeight()
        {
            CadDocument document = ScaledDocument("1:50");
            var text = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "Plain",
                Height = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(text);

            Assert.Equal(
                new[]
                {
                    "Contents",
                    "Style",
                    "Annotative",
                    "Justify",
                    "Height",
                    "Rotation",
                    "Width factor",
                    "Obliquing",
                    "Text alignment X",
                    "Text alignment Y",
                    "Text alignment Z",
                },
                Labels(document, text.Handle)
            );
            Assert.Equal("2.5000", Row(document, "Height", text.Handle).Value);
            Assert.Null(Row(document, "Paper text height", text.Handle));
            Assert.Null(Row(document, "Model text height", text.Handle));
            Assert.Null(Row(document, "Annotative scale", text.Handle));

            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Paper text height", "4").Refused);
            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Model text height", "100").Refused);
        }

        [Fact]
        public void AnnotativeMTextShowsPaperTextHeightEditableAndModelTextHeightReadOnlyInAutoCadOrder()
        {
            CadDocument document = ScaledDocument("1:50");
            DxfMText mtext = MakeAnnotativeMText(document, "1:50", 2.5);
            string handle = mtext.Handle;

            Assert.Equal(
                new[]
                {
                    "Contents",
                    "Style",
                    "Annotative",
                    "Annotative scale",
                    "Justify",
                    "Direction",
                    "Paper text height",
                    "Model text height",
                    "Rotation",
                    "Line space factor",
                    "Line space distance",
                    "Line space style",
                    "Background mask",
                    "Defined width",
                    "Paper defined height",
                    "Model defined height",
                    "Columns",
                    "Text frame",
                },
                Labels(document, handle)
            );
            Assert.Null(Row(document, "Text height", handle));

            CadPropertyRow paper = Row(document, "Paper text height", handle);
            CadPropertyRow model = Row(document, "Model text height", handle);
            Assert.Equal("2.5000", paper.Value);
            Assert.False(paper.IsReadOnly);
            Assert.Equal("125.0000", model.Value);
            Assert.True(model.IsReadOnly);

            // Editing Paper text height scales the MTEXT in one undo step; Model text height is refused.
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Model text height", "300").Refused);
            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Paper text height", "0").Refused);

            CadEditResult edited = CadPropertyEditor.Set(document, new[] { handle }, "Paper text height", "4");
            Assert.True(edited.Succeeded, edited.Message);
            Assert.Equal("4.0000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", handle).Value);
            Assert.Equal(200.0, Entity<DxfMText>(document, handle).TextHeight, 6);

            Assert.True(document.Undo());
            Assert.Equal("2.5000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("125.0000", Row(document, "Model text height", handle).Value);
        }

        [Fact]
        public void AnnotativeAttdefShowsPaperAndModelTextHeightAndEditsBothInOneUndoStep()
        {
            CadDocument document = ScaledDocument("1:50");
            DxfAttributeDefinition attdef = MakeAnnotativeAttdef(document, "1:50", 2.5);
            string handle = attdef.Handle;

            Assert.Equal(
                new[]
                {
                    "Tag",
                    "Prompt",
                    "Contents",
                    "Style",
                    "Annotative",
                    "Annotative scale",
                    "Justify",
                    "Paper text height",
                    "Model text height",
                    "Rotation",
                    "Width factor",
                    "Obliquing",
                    "Text alignment X",
                    "Text alignment Y",
                    "Text alignment Z",
                },
                Labels(document, handle)
            );
            Assert.Null(Row(document, "Height", handle));
            Assert.Equal("2.5000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("125.0000", Row(document, "Model text height", handle).Value);
            Assert.False(Row(document, "Paper text height", handle).IsReadOnly);
            Assert.False(Row(document, "Model text height", handle).IsReadOnly);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Paper text height", "4").Succeeded);
            Assert.Equal("4.0000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", handle).Value);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Model text height", "300").Succeeded);
            Assert.Equal("6.0000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("300.0000", Row(document, "Model text height", handle).Value);

            Assert.True(document.Undo());
            Assert.Equal("4.0000", Row(document, "Paper text height", handle).Value);
            Assert.True(document.Undo());
            Assert.Equal("2.5000", Row(document, "Paper text height", handle).Value);
        }

        [Fact]
        public void MultiScaleAnnotativeTextUsesCurrentScaleWhenSupportedAndDefaultScaleOtherwise()
        {
            CadDocument document = ScaledDocument("1:50");
            DxfDBText withOneToTwo = MakeAnnotativeText(document, "1:50", 2.5, "A");
            withOneToTwo.AddContext(Scale(document, "1:2"));
            string h2 = withOneToTwo.Handle;

            DxfDBText withOneToOne = MakeAnnotativeText(document, "1:50", 2.5, "B");
            withOneToOne.AddContext(Scale(document, "1:1"));
            string h1 = withOneToOne.Handle;

            // At 1:2: withOneToTwo supports 1:2 (model = 5.0); withOneToOne does not, so it falls back to default 1:50 (model = 125.0).
            document.Database.Cannoscale = "1:2";
            Assert.Equal("2.5000", Row(document, "Paper text height", h2).Value);
            Assert.Equal("5.0000", Row(document, "Model text height", h2).Value);
            Assert.Equal("2.5000", Row(document, "Paper text height", h1).Value);
            Assert.Equal("125.0000", Row(document, "Model text height", h1).Value);

            // Editing Model text height at 1:2 to 10 sets paper height to 5.0 (model 250.0 at 1:50).
            Assert.True(CadPropertyEditor.Set(document, new[] { h2 }, "Model text height", "10").Succeeded);
            Assert.Equal("5.0000", Row(document, "Paper text height", h2).Value);
            Assert.Equal("10.0000", Row(document, "Model text height", h2).Value);

            // Editing Paper text height on the 1:50+1:1 text (whose GeometryHelper Height reads at 1:1) updates both 1:50 and 1:1.
            document.Database.Cannoscale = "1:50";
            Assert.Equal("5.0000", Row(document, "Paper text height", h2).Value);
            Assert.Equal("250.0000", Row(document, "Model text height", h2).Value);

            Assert.True(CadPropertyEditor.Set(document, new[] { h1 }, "Paper text height", "4").Succeeded);
            Assert.Equal("4.0000", Row(document, "Paper text height", h1).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", h1).Value);

            document.Database.Cannoscale = "1:1";
            Assert.Equal("4.0000", Row(document, "Paper text height", h1).Value);
            Assert.Equal("4.0000", Row(document, "Model text height", h1).Value);
            // withOneToTwo does not support 1:1, so it falls back to its default 1:50.
            Assert.Equal("5.0000", Row(document, "Paper text height", h2).Value);
            Assert.Equal("250.0000", Row(document, "Model text height", h2).Value);
        }

        [Fact]
        public void PaperSpaceAnnotativeTextUsesUnitScaleRegardlessOfModelCannoscale()
        {
            CadDocument document = ScaledDocument("1:50");
            CadSpace paper = document.Spaces.First(s => !s.IsModel);
            var text = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                TextString = "Sheet",
                Height = 3.0,
            };
            paper.Block.AppendEntity(text);
            text.Annotative = DxfAnnotativeStates.True;
            string handle = text.Handle;

            Assert.Equal("3.0000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("3.0000", Row(document, "Model text height", handle).Value);

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Paper text height", "4.5").Succeeded);
            Assert.Equal("4.5000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("4.5000", Row(document, "Model text height", handle).Value);
        }

        [Fact]
        public void TogglingAnnotativeSwitchesBetweenHeightAndPaperModelTextHeight()
        {
            CadDocument document = ScaledDocument("1:50");
            DxfDBText text = MakeAnnotativeText(document, "1:50", 2.5);
            string handle = text.Handle;

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Annotative", "No").Succeeded);
            Assert.Equal("125.0000", Row(document, "Height", handle).Value);
            Assert.Null(Row(document, "Paper text height", handle));
            Assert.Null(Row(document, "Model text height", handle));

            Assert.True(CadPropertyEditor.Set(document, new[] { handle }, "Annotative", "Yes").Succeeded);
            Assert.Null(Row(document, "Height", handle));
            Assert.Equal("2.5000", Row(document, "Paper text height", handle).Value);
            Assert.Equal("125.0000", Row(document, "Model text height", handle).Value);
        }

        [Fact]
        public void MultipleAnnotativeTextsShowVariesWhenHeightsDifferAndEditTogetherInOneUndoStep()
        {
            CadDocument document = ScaledDocument("1:50");
            DxfDBText first = MakeAnnotativeText(document, "1:50", 2.5, "One");
            first.AddContext(Scale(document, "1:1"));
            DxfDBText second = MakeAnnotativeText(document, "1:50", 5.0, "Two");
            var plain = new DxfDBText
            {
                Position = new GeoPoint3(0, 60, 0),
                TextString = "Three",
                Height = 2.5,
            };
            document.Database.ModelSpace.AppendEntity(plain);

            string[] bothAnno = { first.Handle, second.Handle };
            Assert.Equal("*VARIES*", Row(document, "Paper text height", bothAnno).Value);
            Assert.Equal("*VARIES*", Row(document, "Model text height", bothAnno).Value);

            CadEditResult edited = CadPropertyEditor.Set(document, bothAnno, "Paper text height", "4");
            Assert.True(edited.Succeeded, edited.Message);
            Assert.Equal("4.0000", Row(document, "Paper text height", bothAnno).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", bothAnno).Value);
            Assert.Equal("4.0000", Row(document, "Paper text height", first.Handle).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", first.Handle).Value);
            Assert.Equal("4.0000", Row(document, "Paper text height", second.Handle).Value);
            Assert.Equal("200.0000", Row(document, "Model text height", second.Handle).Value);

            Assert.True(document.Undo());
            Assert.Equal("*VARIES*", Row(document, "Paper text height", bothAnno).Value);
            Assert.Equal("2.5000", Row(document, "Paper text height", first.Handle).Value);
            Assert.Equal("5.0000", Row(document, "Paper text height", second.Handle).Value);

            // Mixing annotative and non-annotative text shows Annotative = *VARIES* and omits height rows.
            string[] mixed = { first.Handle, plain.Handle };
            Assert.Equal("*VARIES*", Row(document, "Annotative", mixed).Value);
            Assert.Null(Row(document, "Height", mixed));
            Assert.Null(Row(document, "Paper text height", mixed));
            Assert.Null(Row(document, "Model text height", mixed));
        }
    }
}
