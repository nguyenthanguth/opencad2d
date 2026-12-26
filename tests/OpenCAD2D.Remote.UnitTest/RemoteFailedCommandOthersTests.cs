using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>A command that fails half way after it changed another drawing.</summary>
    public class RemoteFailedCommandOthersTests
    {
        private static CadDocument Blank(string name) => CadDocument.From(new DxfDatabase("AC1027"), name);

        [Fact]
        public void ACommandThatFailsAfterItChangedAnotherDrawing_StillTellsOfThatOne()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument other = host.Add(Blank("B.dxf"));
                CadDocument document = host.Add(Blank("A.dxf"));
                CadCommandSession session = host.SessionOf(document);
                session.Registry.Add(new CadCommand("TOUCHB", c =>
                    {
                        other.ApplyEdit("LINE", null, s =>
                            s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)))
                        );
                        return Enumerable.Empty<CadPrompt>();
                    }));

                // What listens to the command line fails once the command has written to the other drawing, so the request
                // fails as a whole.
                bool thrown = false;
                session.PromptChanged += (sender, e) =>
                {
                    if (other.IsModified && !thrown)
                    {
                        thrown = true;
                        throw new InvalidOperationException("half way");
                    }
                };
                harness.Serve(host);
                CadApplication client = harness.Connect();
                CadRemoteDocument a = client.Documents.Single(d => d.Name == "A.dxf");
                CadRemoteDocument b = client.Documents.Single(d => d.Name == "B.dxf");

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() => a.SendCommand("TOUCHB"));

                Assert.Contains("half way", refused.Message);
                Assert.True(b.IsModified);
                Assert.False(a.IsModified);
            }
        }
    }
}
