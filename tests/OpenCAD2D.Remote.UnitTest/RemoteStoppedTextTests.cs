using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A text a program sends whose work Esc stops: the lines after that one are dropped with it.</summary>
    public class RemoteStoppedTextTests
    {
        [Fact]
        public void TheLinesAfterAStoppedCommandAreNotTyped()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                var database = new DxfDatabase("AC1027");

                for (int i = 0; i < 200; i++)
                {
                    database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, i, 0), new GeoPoint3(10, i, 0)));
                }

                CadDocument document = host.Add(CadDocument.From(database, "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                CadCommandSession session = host.SessionOf(document);
                int now = 0;
                session.Progress.Clock = () => now += 100;
                session.Progress.CancelPoll = () => true;

                CadRemoteCommandResult result = drawing.SendCommand("AUDIT Y\nLINE 0,0 1,1\n\n");

                Assert.Contains(result.Output, l => l.EndsWith("*Cancel*", StringComparison.Ordinal));
                Assert.Equal(200, document.Database.ModelSpace.Count());
                Assert.False(session.IsRunning);
            }
        }
    }
}
