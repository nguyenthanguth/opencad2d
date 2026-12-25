using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;
using static OpenCAD2D.UnitTest.LispEntityTests;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>vla-getboundingbox</c> of a multileader of Frame text holds its frame as drawn, also where the library cannot
    /// measure the words: in a font the drawing names and the machine does not have.
    /// </summary>
    public sealed class MLeaderBoundingBoxTests
    {
        [Fact]
        public void TheBoxOfAFramedMultileader_HoldsTheFrame_InAFontThatIsNotThere()
        {
            CadDocument document = BlankWithMLeaderStyle();
            document.Database.TextStyleTable["Standard"].FileName = "nosuchfont.shx";
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            CadCommandSession session = Session(document);
            Run(session, "MLEADER", P(10, 0), P(30, 20), "HELLO");
            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            mleader.EnableFrameText = true;
            DisplayPolyline2 frame = Assert.Single(
                new DisplayBuilder(document.Database, document)
                    .Build(document.Database.ModelSpace, true)
                    .Items.OfType<DisplayPolyline2>(),
                p => p.Count == 5 && p.Bounds.Width > 0.0 && p.Bounds.Height > 0.0
            );

            Value(session, "(vl-load-com)");
            Value(session, "(vla-getboundingbox (vlax-ename->vla-object (entlast)) 'low 'high)");
            string top = Value(session, "(rtos (cadr (vlax-safearray->list high)) 2 6)");
            string right = Value(session, "(rtos (car (vlax-safearray->list high)) 2 6)");

            Assert.Equal(
                frame.Bounds.MaxY,
                double.Parse(top.Trim('"'), System.Globalization.CultureInfo.InvariantCulture),
                5
            );
            Assert.Equal(
                frame.Bounds.MaxX,
                double.Parse(right.Trim('"'), System.Globalization.CultureInfo.InvariantCulture),
                5
            );
        }
    }
}
