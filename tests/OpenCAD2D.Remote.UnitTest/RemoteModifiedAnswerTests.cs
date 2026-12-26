using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// <see cref="CadRemoteDocument.IsModified"/> after the answers that said nothing of it: a request that fails, the lines,
    /// commands and end of a tool's run, and a command that changes another drawing.
    /// </summary>
    public class RemoteModifiedAnswerTests
    {
        private static CadDocument Blank(string name)
        {
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
            return CadDocument.From(db, name);
        }

        // A change the user makes at the window, which no request of the program tells of.
        private static void Draw(CadDocument document) =>
            document.ApplyEdit("LINE", null, s =>
                s.Append(s.Document.ModelSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)))
            );

        private static void Save(Harness harness, CadDocument document, string name) =>
            document.SaveAs(Path.Combine(harness.Folder, name), null, null);

        [Fact]
        public void ARequestThatFails_StillTellsOfTheDrawing()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument document = host.Add(Blank("A.dxf"));
                harness.Serve(host);
                CadRemoteDocument drawing = harness.Connect().Documents.Single();
                Assert.False(drawing.IsModified);
                host.OnAppThread(() => Draw(document));

                Assert.Throws<CadRemoteException>(() => drawing.CurrentLayer = "NoSuch");

                Assert.True(drawing.IsModified);
            }
        }

        private sealed class Scene : IDisposable
        {
            public readonly Harness Harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadRemoteRun Run;
            public readonly CadRemoteDocument Drawing;

            public Scene()
            {
                Document = Host.Add(Blank("A.dxf"));
                CadCommandSession session = Host.SessionOf(Document);
                CadRemoteServer tools = Harness.ServeTools(Host);
                string token = tools.IssueToken();
                CadRemoteToolRun run = null;
                CadCommand command = tools.CreateRunCommand("STAIRSPY", false, token, r => run = r);
                Assert.True(Host.OnAppThread(() => session.Begin(command)));
                CadApplication client = Harness.ConnectTool(tools, token);
                Run = client.JoinRun(run.Id);
                Drawing = client.Documents.Single();
                Assert.False(Drawing.IsModified);
            }

            public void Dispose() => Harness.Dispose();
        }

        [Fact]
        public void ALineWrittenByARun_TellsOfTheRunsDrawing()
        {
            using (var scene = new Scene())
            {
                scene.Host.OnAppThread(() => Draw(scene.Document));

                scene.Run.Write("one");

                Assert.True(scene.Drawing.IsModified);
            }
        }

        [Fact]
        public void ACommandOfARun_TellsOfTheRunsDrawing()
        {
            using (var scene = new Scene())
            {
                scene.Run.RunCommand("LINE", new GeoPoint2(0, 0), new GeoPoint2(5, 5), "");

                Assert.True(scene.Drawing.IsModified);
            }
        }

        [Fact]
        public void TheEndOfARun_TellsOfTheRunsDrawing()
        {
            using (var scene = new Scene())
            {
                scene.Host.OnAppThread(() => Draw(scene.Document));

                scene.Run.End();

                Assert.True(scene.Drawing.IsModified);
            }
        }

        [Fact]
        public void TheFailureOfARun_TellsThatItsChangesWereTakenBack()
        {
            using (var scene = new Scene())
            {
                scene.Run.RunCommand("LINE", new GeoPoint2(0, 0), new GeoPoint2(5, 5), "");
                scene.Host.OnAppThread(() => Assert.True(scene.Document.IsModified));
                scene.Drawing.Regen();
                Assert.True(scene.Drawing.IsModified);

                scene.Run.Fail("no");

                Assert.False(scene.Drawing.IsModified);
            }
        }

        [Fact]
        public void ARequestOfARunEndedWithEsc_TellsThatItsChangesWereTakenBack()
        {
            using (var scene = new Scene())
            {
                scene.Run.RunCommand("LINE", new GeoPoint2(0, 0), new GeoPoint2(5, 5), "");
                scene.Drawing.Regen();
                Assert.True(scene.Drawing.IsModified);
                scene.Host.OnAppThread(() => scene.Host.SessionOf(scene.Document).Escape());

                CadRemoteException refused = Assert.Throws<CadRemoteException>(() => scene.Run.Write("late"));

                Assert.True(refused.IsCancelled);
                Assert.False(scene.Drawing.IsModified);
            }
        }

        [Fact]
        public void ACommandThatChangesAnotherDrawing_TellsOfThatOneToo()
        {
            using (var harness = new Harness())
            {
                var host = new TestHost();
                CadDocument other = host.Add(Blank("B.dxf"));
                CadDocument document = host.Add(Blank("A.dxf"));
                host.SessionOf(document)
                    .Registry.Add(new CadCommand("TOUCHB", c =>
                        {
                            Draw(other);
                            return Enumerable.Empty<CadPrompt>();
                        }));
                harness.Serve(host);
                CadApplication client = harness.Connect();
                CadRemoteDocument a = client.Documents.Single(d => d.Name == "A.dxf");
                CadRemoteDocument b = client.Documents.Single(d => d.Name == "B.dxf");

                a.SendCommand("TOUCHB");

                Assert.True(b.IsModified);
            }
        }
    }
}
