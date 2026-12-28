using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>setpropertyvalue DimensionStyle</c> of a LEADER and a TOLERANCE, as AutoCAD 2021 takes it by the style's id (its
    /// console, c41).
    /// </summary>
    public sealed class LispLeaderDimensionStyleTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Theory]
        [InlineData("LEADER")]
        [InlineData("TOLERANCE")]
        public void TheStyleIsSetByItsIdAndTakenBack(string kind)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "BIG", Dimtxt = 7.0 });
            CadCommandSession session = Session(CadDocument.From(database, "styles.dxf"));

            if (kind == "LEADER")
            {
                Run(session, "LEADER", P(0, 0), P(20, 20), Enter, "ABC", Enter);
            }
            else
            {
                session.Feed(
                    "(entmake (list (cons 0 \"TOLERANCE\") (cons 100 \"AcDbEntity\") (cons 100 \"AcDbFcf\")"
                        + " (cons 3 \"Standard\") (list 10 20.0 20.0 0.0) (cons 1 \"{\\\\Fgdt;j}%%v0.1\")))"
                );
            }

            Func<string> named = () =>
                kind == "LEADER"
                    ? session.Document.Database.ModelSpace.OfType<DxfLeader>().Single().DimensionStyleName
                    : session.Document.Database.ModelSpace.OfType<DxfTolerance>().Single().DimensionStyleName;
            // What a form changes is taken back with the command before it.
            Run(session, "LINE", P(0, 30), P(5, 30), Enter);
            string before = named();
            string handle =
                kind == "LEADER"
                    ? session.Document.Database.ModelSpace.OfType<DxfLeader>().Single().Handle
                    : session.Document.Database.ModelSpace.OfType<DxfTolerance>().Single().Handle;
            session.Feed(
                "(setpropertyvalue (handent \"" + handle + "\") \"DimensionStyle\" (tblobjname \"DIMSTYLE\" \"BIG\"))"
            );
            Assert.True(named() == "BIG", string.Join("\n", session.History));
            Run(session, "U");
            Assert.Equal(before, named());
        }
    }
}
