using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>What every Express Tools command added after the first eight does alike.</summary>
    public partial class ExpressToolsTests
    {
        public static readonly TheoryData<string> Later = new TheoryData<string>
        {
            "TCASE",
            "-TCASE",
            "TCIRCLE",
            "TEXTFIT",
            "TEXTMASK",
            "TEXTUNMASK",
            "EXTRIM",
            "MOCORO",
            "BSCALE",
            "PSBSCALE",
            "PSTSCALE",
            "ALIGNSPACE",
            "CLIPIT",
            "GETSEL",
            "SSX",
            "FASTSEL",
            "FS",
            "FSMODE",
            "QLATTACH",
            "QLATTACHSET",
            "QLDETACHSET",
            "BREAKLINE",
            "SUPERHATCH",
            "EXOFFSET",
            "XLIST",
            "-XLIST",
            "DIMEX",
            "DIMIM",
            "BLOCKTOXREF",
            "-BLOCKTOXREF",
            "LAYOUTMERGE",
            "-LAYOUTMERGE",
        };

        [Theory]
        [MemberData(nameof(Later))]
        public void EachLaterCommandEndsOnEsc_TypedOrFromAutoLisp_ChangingNothing(string command)
        {
            CadDocument document = Metric();
            DxfLine line = Add(document, Line(0, 0, 10, 0));
            Lock(document, "HELD", line);
            Add(
                document,
                new DxfDBText
                {
                    Position = new GeoPoint3(0, 5, 0),
                    TextString = "a",
                    Height = 2.0,
                }
            );
            string before = document.Database.ToText();
            CadCommandSession session = Session(document);

            Run(session, command);
            Run(session, Esc);
            Assert.False(session.IsRunning);
            Run(session, "(command \"" + command + "\")");
            Run(session, Esc);
            Assert.False(session.IsRunning);

            Assert.Equal(before, document.Database.ToText());
        }
    }
}
