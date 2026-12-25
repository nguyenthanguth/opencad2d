using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// AutoCAD 2021 has no annotative text justified Aligned or Fit: CHPROP leaves such a text plain when told to make it
    /// annotative, TEXT draws it plain in an annotative style, and JUSTIFYTEXT leaves an annotative one as it is.
    /// </summary>
    public class AnnotativeTextNotSpannedTests
    {
        [Theory]
        [InlineData("Fit")]
        [InlineData("Align")]
        public void ASpannedText_StaysPlain_WhenToldToBeAnnotative(string justify)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "a.dxf");
            CadCommandSession session = Session(document);

            if (justify == "Fit")
            {
                Run(session, "TEXT", "Justify", justify, P(0, 0), P(100, 0), "5", "SPAN", Enter);
            }
            else
            {
                Run(session, "TEXT", "Justify", justify, P(0, 0), P(100, 0), "SPAN", Enter);
            }

            DxfDBText text = All<DxfDBText>(document.ModelSpace).Single();
            Assert.True(CadCommands.IsSpanned(text));

            Run(session, "CHPROP", new[] { text.Handle }, Enter, "Annotative", "Yes", Enter);
            var step = document.NextUndo;
            Assert.True(CadPropertyEditor.Set(document, new[] { text.Handle }, "Annotative", "Yes").Succeeded);

            Assert.NotEqual(DxfAnnotativeStates.True, ((DxfDBText)document.FindEntity(text.Handle)).Annotative);
            Assert.Same(step, document.NextUndo);
        }

        [Theory]
        [InlineData("Fit")]
        [InlineData("Align")]
        public void AnAttributeDefinitionInAnnotativeMode_IsMadeLeft_WhenFitOrAlignIsAsked(string justify)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "a.dxf");
            CadCommandSession session = Session(document);
            object[] typed = { "-ATTDEF", "A", Enter, "TAG", "p", "v", "Justify", justify, P(10, 20), P(70, 100) };
            Run(session, justify == "Fit" ? typed.Concat(new object[] { "5" }).ToArray() : typed);

            DxfAttributeDefinition made = All<DxfAttributeDefinition>(document.ModelSpace).Single();
            Assert.Equal(DxfAnnotativeStates.True, made.Annotative);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, made.Justify);
            Assert.Equal(10.0, made.Position.X, 9);
            Assert.Equal(20.0, made.Position.Y, 9);
            Assert.Equal(0.0, made.Rotation, 9);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(5)]
        public void AlignmentPutOnAnAnnotativeText_LeavesItsJustification(int alignment)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "a.dxf");
            CadCommandSession session = Session(document);
            session.Feed("!(vl-load-com)");
            session.Feed("!(entmake '((0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 2.5) (1 . \"v\")))");
            DxfDBText made = All<DxfDBText>(document.ModelSpace).Single();
            Assert.True(CadPropertyEditor.Set(document, new[] { made.Handle }, "Annotative", "Yes").Succeeded);

            session.Feed("!(vla-put-Alignment (vlax-ename->vla-object (entlast)) " + alignment + ")");

            var after = (DxfDBText)document.FindEntity(made.Handle);
            Assert.Equal(DxfAttachmentPoint.BaseLeft, after.Justify);
            Assert.Equal(DxfAnnotativeStates.True, after.Annotative);
            Assert.DoesNotContain(session.History, line => line.StartsWith("; error", System.StringComparison.Ordinal));
        }
    }
}
