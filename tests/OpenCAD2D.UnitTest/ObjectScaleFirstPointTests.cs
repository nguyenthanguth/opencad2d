using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The first point of a justified annotative TEXT at a scale added by OBJECTSCALE, as AutoCAD 2021 placed it
    /// (accoreconsole): the words of the new height about the alignment point.
    /// </summary>
    public sealed class ObjectScaleFirstPointTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Value(CadCommandSession session, string form)
        {
            int before = session.History.Count;
            session.Feed(form);
            return string.Join("\n", session.History.Skip(before + 1).Select(l => l.TrimEnd()));
        }

        [Theory]
        [InlineData("MC")]
        [InlineData("BR")]
        public void AJustifiedTextAtANewScaleStartsAboutItsAlignmentPoint(string justify)
        {
            CadCommandSession session = Session(Blank());
            Value(
                session,
                "(progn (command \"_.-STYLE\" \"AN\" \"txt.shx\" \"_A\" \"_Y\" \"_N\" \"2.5\" \"1\" \"0\" \"_N\" \"_N\" \"_N\") (setvar \"CANNOSCALE\" \"1:1\") (command \"_.-SCALELISTEDIT\" \"_A\" \"1:2\" \"1:2\" \"_E\") (princ))"
            );
            Value(
                session,
                "(progn (command \"_.TEXT\" \"_S\" \"AN\" \"_J\" \"_"
                    + justify
                    + "\" \"100,100\" \"0\" \"HELLO\") (if (> (getvar \"CMDACTIVE\") 0) (command \"\")) (setq e (entlast)) (command \"_.-OBJECTSCALE\" e \"\" \"_A\" \"1:2\" \"\") (princ))"
            );

            DxfDBText text = All<DxfDBText>(session.Document.ModelSpace).Single();
            var contexts = CadCommands.ReadAnnotationScaleContexts(text);
            Assert.Equal(2, contexts.Count);

            double[] Point(bool isDefault)
            {
                var values = CadCommands.ReadContextValues(
                    contexts.Single(c => c.IsDefault == isDefault).Item,
                    "AcDbAnnotScaleObjectContextData",
                    new[] { 10, 20 }
                );
                return new[]
                {
                    double.Parse(values[10], System.Globalization.CultureInfo.InvariantCulture),
                    double.Parse(values[20], System.Globalization.CultureInfo.InvariantCulture),
                };
            }

            double[] first = Point(true);
            double[] second = Point(false);

            Assert.Equal(100.0 + (2.0 * (first[0] - 100.0)), second[0], 6);
            Assert.Equal(100.0 + (2.0 * (first[1] - 100.0)), second[1], 6);
            Assert.NotEqual(first[0], second[0], 3);
        }
    }
}
