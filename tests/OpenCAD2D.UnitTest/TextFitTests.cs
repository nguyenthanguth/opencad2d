using System;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// TEXTFIT, the Express Tools command: the width factor of a TEXT made to fill the distance between two points, its ink
    /// measured as AutoCAD 2021's <c>textbox</c> measures it ("AB" of arial.ttf 5 high is inked from -0.0102 to 8.946).
    /// </summary>
    public class TextFitTests
    {
        private const double Ink = 8.946 + 0.0102;

        private static DxfDBText Arial(CadDocument document, double y = 20.0)
        {
            if (!document.Database.TextStyleTable.Has("AR"))
            {
                document.Database.TextStyleTable.Add(
                    new DxfTextStyleTableRecord { Name = "AR", FileName = "arial.ttf" }
                );
            }

            var text = new DxfDBText
            {
                TextString = "AB",
                Position = new GeoPoint3(10, y, 0),
                Height = 5.0,
                TextStyleName = "AR",
            };
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, text));
            return text;
        }

        [Fact]
        public void TextFit_WidensTheTextToTheEndPoint()
        {
            CadDocument document = Blank();
            DxfDBText text = Arial(document);
            CadCommandSession session = Session(document);

            Run(session, "TEXTFIT");
            Assert.Equal("Select Text to stretch or shrink:", session.PromptText);
            Run(session, P(10.2, 20.05));
            Assert.Equal("Specify end point or [Start point]:", session.PromptText);
            Run(session, P(30, 20));

            Assert.Equal(20.0 / Ink, text.WidthFactor, 2);
            Assert.Equal(10.0, text.Position.X, 9);
            AssertReopens(document);
            document.Undo();
            Assert.Equal(1.0, ((DxfDBText)document.FindEntity(text.Handle)).WidthFactor, 9);
        }

        [Fact]
        public void TextFit_APickedPointCountsAlongTheTextOnly_ATypedOneByItsDistance()
        {
            CadDocument document = Blank();
            DxfDBText picked = Arial(document);
            DxfDBText typed = Arial(document, 100.0);
            CadCommandSession session = Session(document);

            // As AutoCAD's ortho along the text holds a pick to the baseline.
            Run(session, "TEXTFIT", P(10.2, 20.05), P(30, 33));
            Run(session, "TEXTFIT", P(10.2, 100.05), "26,112");

            Assert.Equal(20.0 / Ink, picked.WidthFactor, 2);
            Assert.Equal(20.0 / Ink, typed.WidthFactor, 2);
        }

        [Fact]
        public void TextFit_TakesANewStartPoint_AndACentredTextFromItsNewAlignment()
        {
            CadDocument document = Blank();
            DxfDBText text = Arial(document);
            CadCommandSession session = Session(document);

            Run(session, "TEXTFIT", P(10.2, 20.05), "S");
            Assert.Equal("Specify new starting point:", session.PromptText);
            Run(session, "0,0");
            Assert.Equal("ending point:", session.PromptText);
            Run(session, "20,0");

            Assert.Equal(20.0 / Ink, text.WidthFactor, 2);
            Assert.Equal(0.0, text.Position.X, 9);
            Assert.Equal(0.0, text.Position.Y, 9);
        }

        [Fact]
        public void TextFit_RunsFromAutoLisp_AndOnTheObjectSelectedBefore()
        {
            CadDocument document = Blank();
            DxfDBText text = Arial(document);
            CadCommandSession session = Session(document);

            Run(session, "(command \"TEXTFIT\" (entlast) \"30,20\")");

            Assert.Equal(20.0 / Ink, text.WidthFactor, 2);
            document.Selection.Set(new[] { text.Handle });
            Run(session, "TEXTFIT");
            Assert.Equal("Specify end point or [Start point]:", session.PromptText);
            Run(session, Esc);
        }

        [Fact]
        public void TextFit_SaysWhatItCannotFit()
        {
            CadDocument document = Blank();
            DxfDBText locked = Arial(document);
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0));
            document.ApplyEdit("draw", null, s => s.Append(document.ModelSpace, line));
            document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "L" });
            document.ApplyEdit("lock", null, s =>
            {
                locked.Layer = "L";
                s.Database.LayerTable["L"].IsLocked = true;
            });
            CadCommandSession session = Session(document);

            Run(session, "TEXTFIT", P(0.5, 0));
            Run(session, "TEXTFIT", P(10.2, 20.05));
            Run(session, "TEXTFIT", Enter);

            Assert.Contains("Selected object is not Text!", session.History);
            Assert.Contains("Selected object is on a locked layer!", session.History);
            Assert.Contains("No object selected!", session.History);
            Assert.False(session.IsRunning);
        }
    }
}
