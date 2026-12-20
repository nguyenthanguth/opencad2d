using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>The live prompt of the window for a prompt AutoCAD wraps in two lines.</summary>
    public sealed class WrappedPromptTests
    {
        [Fact]
        public void TheLivePromptOfTrim_JoinsItsTwoLinesWithOneSpace()
        {
            var model = new MainViewModel();
            model.OpenDocument(CadDocument.From(new DxfDatabase("AC1027"), "trim.dxf"));
            CadDocument document = model.Document;
            Assert.True(
                document
                    .ApplyEdit("LINE", null, scope =>
                        scope.Append(document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 10, 0)))
                    )
                    .Succeeded
            );

            model.Execute("TRIMEXTENDMODE");
            model.Execute("1");
            model.Execute("TRIM");

            Assert.Contains("\n [cuTting edges", model.Session.PromptText);
            Assert.Equal(
                "Select object to trim or shift-select to extend or [cuTting edges/Crossing/mOde/Project/eRase]:",
                model.Prompt
            );
            model.Session.Escape();
        }
    }
}
