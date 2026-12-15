using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Remote.UnitTest
{
    /// <summary>
    /// The app of a user is never changed behind the command the user is running (F06): saving the drawing (which ends the
    /// running command as Esc does) and setting the current layer or dimension style, a variable or a named view (which join the
    /// command's undo step) are refused with the same words as every other writing request, naming the command and what was
    /// not done. A run's own saves and settings in its own drawing are not refused, as the command running there is the run's.
    /// A linetype the drawing holds can be set on an object read from it (F16).
    /// </summary>
    public class Rem8AttachedSafetyTests
    {
        private sealed class Scene : IDisposable
        {
            public readonly Harness Harness = new Harness();
            public readonly TestHost Host = new TestHost();
            public readonly CadDocument Document;
            public readonly CadRemoteDocument Remote;
            public readonly string File;

            public Scene()
            {
                var db = new DxfDatabase("AC1027");
                db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                File = Path.Combine(Harness.Folder, "plan.dxf");
                CadDocument.From(db, "plan.dxf").SaveAs(File);
                Harness.Serve(Host);
                Remote = Harness.Connect().Open(File);
                Document = Host.Documents.Single();
            }

            public void Dispose() => Harness.Dispose();
        }

        [Fact]
        public void WhileACommandOfTheUserRuns_SavingAndSettingAreRefused_AndNothingChanges()
        {
            using (var scene = new Scene())
            {
                Assert.False(scene.Remote.SendCommand("LINE 0,0", TimeSpan.Zero).Completed);
                CadCommandSession session = scene.Host.SessionOf(scene.Document);
                string other = Path.Combine(scene.Harness.Folder, "other.dxf");
                long before = new FileInfo(scene.File).Length;
                object ltscale = scene.Remote.GetVariable("LTSCALE");

                (string Nothing, Action Call)[] calls =
                {
                    ("The drawing was not saved.", () => scene.Remote.Save()),
                    ("The drawing was not saved.", () => scene.Remote.SaveAs(other)),
                    ("The current layer was not changed.", () => scene.Remote.CurrentLayer = "Steel"),
                    ("The current dimension style was not changed.", () =>
                        scene.Remote.CurrentDimensionStyle = "Standard"
                    ),
                    ("The variable LTSCALE was not set.", () => scene.Remote.SetVariable("LTSCALE", 7.5)),
                    ("The named view was not changed.", () => scene.Remote.SaveView("V1")),
                    ("The named view was not changed.", () => scene.Remote.DeleteView("V1")),
                };

                foreach ((string nothing, Action call) in calls)
                {
                    CadRemoteException refused = Assert.Throws<CadRemoteException>(call);
                    Assert.Equal(CadRemoteServer.BusyWords("LINE", nothing), refused.Message);
                }

                Assert.True(scene.Host.OnAppThread(() => session.IsRunning));
                Assert.Equal("LINE", scene.Host.OnAppThread(() => session.Current.Name));
                Assert.False(System.IO.File.Exists(other));
                Assert.Equal(before, new FileInfo(scene.File).Length);
                Assert.Equal("0", scene.Remote.CurrentLayer);
                Assert.Equal(ltscale, scene.Remote.GetVariable("LTSCALE"));

                scene.Host.OnAppThread(() => session.Escape());
            }
        }

        [Fact]
        public void WhileACommandOfTheUserRuns_TheViewIsSetAndRestoredAsAZoomIs_NotRefusedAsBusy()
        {
            using (var scene = new Scene())
            {
                Assert.False(scene.Remote.SendCommand("LINE 0,0", TimeSpan.Zero).Completed);

                scene.Remote.SetCurrentView(new GeoPoint2(0, 0), new GeoPoint2(9, 9));
                CadRemoteException restore = Assert.Throws<CadRemoteException>(() => scene.Remote.RestoreView("V1"));

                Assert.DoesNotContain("busy", restore.Message);
                Assert.Contains("V1", restore.Message);
                Assert.True(scene.Host.OnAppThread(() => scene.Host.SessionOf(scene.Document).IsRunning));

                scene.Host.OnAppThread(() => scene.Host.SessionOf(scene.Document).Escape());
            }
        }

        [Fact]
        public void WhenNoCommandRuns_SavingAndSettingWork()
        {
            using (var scene = new Scene())
            {
                scene.Remote.CurrentLayer = "Steel";
                scene.Remote.SetVariable("LTSCALE", 7.5);
                scene.Remote.Save();
                string copy = Path.Combine(scene.Harness.Folder, "copy.dxf");
                scene.Remote.SaveAs(copy);

                Assert.Equal("Steel", scene.Remote.CurrentLayer);
                Assert.Equal(7.5, Assert.IsType<double>(scene.Remote.GetVariable("LTSCALE")));
                Assert.True(System.IO.File.Exists(copy));
            }
        }

        [Fact]
        public void ARunsOwnSettings_InItsOwnDrawing_AreNotRefused()
        {
            using (var scene = new Scene())
            {
                CadRemoteServer tools = scene.Harness.ServeTools(scene.Host);
                string token = tools.IssueToken();
                CadRemoteToolRun run = null;
                CadCommand command = tools.CreateRunCommand("STAIRSPY", false, token, r => run = r);
                CadCommandSession session = scene.Host.SessionOf(scene.Document);
                Assert.True(scene.Host.OnAppThread(() => session.Begin(command)));
                CadApplication client = scene.Harness.ConnectTool(tools, token);
                CadRemoteRun joined = client.JoinRun(run.Id);
                CadRemoteDocument drawing = client.Documents.First(d => d.Name == scene.Document.Title);

                drawing.CurrentLayer = "Steel";
                drawing.SetVariable("LTSCALE", 3.0);
                drawing.Save();

                Assert.Equal("Steel", drawing.CurrentLayer);
                Assert.Equal(3.0, Assert.IsType<double>(drawing.GetVariable("LTSCALE")));
                Assert.True(scene.Host.OnAppThread(() => session.IsRunning));

                joined.End();
            }
        }

        [Fact(Skip = "rem9: F16 follow-up")]
        public void ALinetypeTheDrawingHolds_CanBeSetOnAnObjectReadFromIt()
        {
            using (var harness = new Harness())
            {
                var db = new DxfDatabase("AC1027");
                db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED", NumDashes = 2 });
                db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
                var host = new TestHost();
                host.Add(CadDocument.From(db, "A-101.dxf"));
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();
                DxfLine line = remote.GetObjects().OfType<DxfLine>().Single();

                line.Linetype = "DASHED";
                remote.Modify(line);
                remote.CommitChanges();

                Assert.Equal("DASHED", host.Documents.Single().Database.ModelSpace.OfType<DxfLine>().Single().Linetype);
            }
        }

        private static (TestHost Host, CadRemoteDocument Remote, Harness Harness) WithStyles(
            params DxfEntity[] entities
        )
        {
            var harness = new Harness();
            var db = new DxfDatabase("AC1027");
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "Steel" });
            db.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "NOTE", FileName = "arial.ttf" });
            db.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "Plan", Dimtxt = 3.5 });

            foreach (DxfEntity entity in entities)
            {
                db.ModelSpace.AppendEntity(entity);
            }

            var host = new TestHost();
            host.Add(CadDocument.From(db, "A-101.dxf"));
            harness.Serve(host);
            return (host, harness.Connect().Documents.Single(), harness);
        }

        // The case the F16 follow-up must not break: an external reference's dependent records (grid|DASHED) cannot be added to a
        // small drawing by name, so reading objects and committing into such a drawing has to go on working.
        [Fact(Skip = "rem9: F16 follow-up")]
        public void ADrawingWithAnXrefDependentLinetype_StillReadsItsObjects_AndCommitsNewOnes()
        {
            var db = new DxfDatabase("AC1027");
            db.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "GRIDDASHED", NumDashes = 2 });
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var host = new TestHost();
            host.Add(CadDocument.From(DxfDatabase.Parse(db.ToText().Replace("GRID", "grid|")), "A-101.dxf"));
            var harness = new Harness();
            using (harness)
            {
                harness.Serve(host);
                CadRemoteDocument remote = harness.Connect().Documents.Single();

                Assert.Single(remote.GetObjects());
                remote.Insert(new DxfLine(new GeoPoint3(0, 10, 0), new GeoPoint3(50, 10, 0)));
                Assert.Single(remote.CommitChanges());
                Assert.Equal(2, remote.GetObjects().Count);
            }
        }

        [Fact]
        public void ALayerTheDrawingHolds_CanBeSetOnAnObjectReadFromIt()
        {
            var (host, remote, harness) = WithStyles(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            using (harness)
            {
                DxfLine line = remote.GetObjects().OfType<DxfLine>().Single();

                line.Layer = "Steel";
                remote.Modify(line);
                remote.CommitChanges();

                Assert.Equal("Steel", host.Documents.Single().Database.ModelSpace.OfType<DxfLine>().Single().Layer);
            }
        }

        [Fact(Skip = "rem9: F16 follow-up")]
        public void ATextStyleTheDrawingHolds_CanBeSetOnATextReadFromIt()
        {
            var (host, remote, harness) = WithStyles(
                new DxfDBText
                {
                    TextString = "A",
                    Position = new GeoPoint3(0, 0, 0),
                    Height = 5,
                }
            );
            using (harness)
            {
                DxfDBText text = remote.GetObjects().OfType<DxfDBText>().Single();

                text.TextStyleName = "NOTE";
                remote.Modify(text);
                remote.CommitChanges();

                Assert.Equal(
                    "NOTE",
                    host.Documents.Single().Database.ModelSpace.OfType<DxfDBText>().Single().TextStyleName
                );
                Assert.Equal("arial.ttf", host.Documents.Single().Database.TextStyleTable["NOTE"].FileName);
            }
        }

        [Fact(Skip = "rem9: F16 follow-up")]
        public void ADimensionStyleTheDrawingHolds_CanBeSetOnADimensionReadFromIt()
        {
            var (host, remote, harness) = WithStyles();
            using (harness)
            {
                remote.Insert(
                    new DxfRotatedDimension(
                        0.0,
                        new GeoPoint3(0, 0, 0),
                        new GeoPoint3(100, 0, 0),
                        new GeoPoint3(100, 20, 0),
                        string.Empty,
                        null
                    )
                );
                remote.CommitChanges();
                DxfDimension dimension = remote.GetObjects().OfType<DxfDimension>().Single();

                dimension.DimensionStyleName = "Plan";
                remote.Modify(dimension);
                remote.CommitChanges();

                Assert.Equal(
                    "Plan",
                    host.Documents.Single().Database.ModelSpace.OfType<DxfDimension>().Single().DimensionStyleName
                );
                Assert.Equal(3.5, host.Documents.Single().Database.DimStyleTable["Plan"].Dimtxt, 6);
            }
        }
    }
}
