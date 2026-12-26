using System;
using System.Linq;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// SETVAR writes the read-only lengths and points in the drawing's LUNITS and LUPREC, and SETVAR ? every length and
    /// point so, with "(read only)" in a column of its own, as AutoCAD 2021 does (measured in accoreconsole).
    /// </summary>
    public class SystemVariableWrittenTests
    {
        private static CadCommandSession Drawn(int lunits, int luprec)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "1.2345678,2.3456789", "101.987654,52.123456", Enter);
            Run(session, "DIST", "0,0", "10.123456,0");
            Run(session, "SETVAR", "LUNITS", lunits.ToString());
            Run(session, "SETVAR", "LUPREC", luprec.ToString());
            return session;
        }

        [Theory]
        [InlineData(2, 2, "DISTANCE", "10.12")]
        [InlineData(2, 2, "EXTMIN", "1.23,2.35,0.00")]
        [InlineData(2, 2, "EXTMAX", "101.99,52.12,0.00")]
        [InlineData(2, 2, "UCSXDIR", "1.00,0.00,0.00")]
        [InlineData(2, 2, "UCSORG", "0.00,0.00,0.00")]
        [InlineData(2, 6, "EXTMIN", "1.234568,2.345679,0.000000")]
        [InlineData(4, 2, "DISTANCE", "0'-10\"")]
        [InlineData(4, 2, "EXTMAX", "8'-6\",4'-4\",0'-0\"")]
        public void AReadOnlyValueIsWrittenInTheDrawingsUnits(int lunits, int luprec, string name, string value)
        {
            CadCommandSession session = Drawn(lunits, luprec);

            Run(session, "SETVAR", name);

            Assert.Equal(name + " = " + value + " (read only)", session.History.Last());
        }

        [Theory]
        [InlineData("DISTANCE", "DISTANCE          10.12                                (read only)")]
        [InlineData("EXTMIN", "EXTMIN            1.23,2.35,0.00                       (read only)")]
        [InlineData("ELEVATION", "ELEVATION         0.00")]
        [InlineData("DIMSCALE", "DIMSCALE          1.00")]
        [InlineData("INSBASE", "INSBASE           0.00,0.00,0.00")]
        [InlineData("CELTSCALE", "CELTSCALE         1.0000")]
        [InlineData("LTSCALE", "LTSCALE           1.0000")]
        public void TheListWritesThemSo(string name, string line)
        {
            CadCommandSession session = Drawn(2, 2);

            Run(session, "SETVAR", "?", name);

            Assert.Equal(line, session.History.Last());
        }

        [Theory]
        [InlineData(2, 4, "1.0000E+20,1.0000E+20,1.0000E+20")]
        [InlineData(2, 2, "1.00E+20,1.00E+20,1.00E+20")]
        [InlineData(4, 2, "1.00E+20,1.00E+20,1.00E+20")]
        public void TheExtentsOfADrawingWithNothingInItAreWrittenInPowersOfTen(int lunits, int luprec, string value)
        {
            CadCommandSession session = Session(Blank());
            Run(session, "SETVAR", "LUNITS", lunits.ToString());
            Run(session, "SETVAR", "LUPREC", luprec.ToString());

            Run(session, "SETVAR", "EXTMIN");

            Assert.Equal("EXTMIN = " + value + " (read only)", session.History.Last());
        }

        [Fact]
        public void TheValueItselfIsAsItWas()
        {
            CadCommandSession session = Drawn(2, 2);

            CadSystemVariable variable = session.Registry.Variables.Single(v => v.Name == "EXTMIN");

            Assert.Equal("1.2346,2.3457,0.0000", variable.GetValue(session));
        }
    }
}
