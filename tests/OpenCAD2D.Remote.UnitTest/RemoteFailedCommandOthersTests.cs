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

        // Of three other drawings the command changes, the one closed meanwhile is left out, and the one the host took back is told as it then is.
        [Fact]
        public void TheOthersOfAFailedCommand_AreThoseStillOpenAndStillChanged()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument kept = host.Add(Blank("B.dxf"));
                CadDocument second = host.Add(Blank("C.dxf"));
                CadDocument closed = host.Add(Blank("D.dxf"));
                CadDocument undone = host.Add(Blank("E.dxf"));
                CadDocument document = host.Add(Blank("A.dxf"));
                CadCommandSession session = host.SessionOf(document);
                bool written = false;
                session.Registry.Add(new CadCommand("TOUCH", c =>
                    {
                        foreach (CadDocument other in new[] { kept, second, closed, undone })
                        {
                            other.ApplyEdit("LINE", null, s =>
                                s.Append(
                                    s.Document.ModelSpace,
                                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0))
                                )
                            );
                        }

                        written = true;
                        return Enumerable.Empty<CadPrompt>();
                    }));
                bool thrown = false;
                session.PromptChanged += (sender, e) =>
                {
                    if (written && !thrown)
                    {
                        thrown = true;
                        host.Close(closed);
                        Assert.True(undone.Undo());
                        throw new InvalidOperationException("half way");
                    }
                };
                harness.Serve(host);
                CadApplication client = harness.Connect();
                CadRemoteDocument[] all = client.Documents.ToArray();
                CadRemoteDocument Named(string name) => all.Single(d => d.Name == name);

                Assert.Throws<CadRemoteException>(() => Named("A.dxf").SendCommand("TOUCH"));

                Assert.True(Named("B.dxf").IsModified);
                Assert.True(Named("C.dxf").IsModified);
                Assert.Equal(undone.IsModified, Named("E.dxf").IsModified);
                Assert.False(Named("A.dxf").IsModified);
            }
        }
    }
}
