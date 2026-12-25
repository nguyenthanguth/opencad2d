using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A grip taken while a line of AutoLISP waits at "(_&gt;" cancels the line, and says so.</summary>
    public sealed class LispWaitingLineAndGripTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        [Fact]
        public void AGripEdit_CancelsTheWaitingLine_AndSaysSo()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "grip.dxf");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0));
            document.ModelSpace.Block.AppendEntity(line);
            CadCommandSession session = Session(document);
            session.Feed("(setq a");

            Assert.True(session.StartGripEdit(new[] { new KeyValuePair<string, int>(line.Handle, 0) }));

            Assert.Contains("(_> *Cancel*", session.History);
            Assert.Contains("; error: Function cancelled", session.History);
        }
    }
}
