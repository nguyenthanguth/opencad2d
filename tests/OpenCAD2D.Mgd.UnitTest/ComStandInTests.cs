using System;
using System.IO;
using System.Linq;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Hosting;
using OpenCAD2D.Runtime;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Each right-hand side of the table "In COM, here instead" of <c>docs/presenter/converter.md</c>. Its plot,
    /// <c>PlottingServices.PlotEngine</c>, is run by <c>PlottingWindowTests</c>.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ComStandInTests : Drawings
    {
        private readonly ApplicationDocumentTests.FakeHost _host;
        private readonly CadDocuments _documents;
        private readonly string _folder = Directory.CreateTempSubdirectory().FullName;

        public ComStandInTests()
        {
            _host = new ApplicationDocumentTests.FakeHost(Session);
            _documents = new CadDocuments(_host, null) { ReadOnlyOpener = _host.Read };
            Session.Documents = _documents;
            CadCodeHost.ActiveSession = () => _host.SessionOf(_host.ActiveDocument);
            CadCodeHost.Documents = () => _documents;
            MgdHost.Register();
            ToolSettings.Folder = _folder;
        }

        public override void Dispose()
        {
            ToolSettings.Folder = null;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.Documents = null;
            Directory.Delete(_folder, true);
            base.Dispose();
        }

        private static Document Doc => Application.DocumentManager.MdiActiveDocument;

        // A command of plain code, as a tool's [CommandMethod] is; what it throws fails the test.
        private void Run(Action code)
        {
            System.Exception thrown = null;
            Session.Start(new CadCommand("TOOL", context => CadCodeRun.Body(context, () =>
                    {
                        try
                        {
                            code();
                        }
                        catch (System.Exception exception)
                        {
                            thrown = exception;
                        }
                    })));
            Assert.True(thrown == null, thrown?.ToString());
            Assert.False(Session.IsRunning, string.Join("\n", Session.History));
        }

        private int Lines => Document.Database.ModelSpace.Count(e => e.DxfName == "LINE");

        // Runs a command of a tool that calls Editor.Command, as typed at the command line.
        private static CadCommandSession Commands(Action<Editor> code)
        {
            System.Exception thrown = null;
            CadCommandSession session = CommandRun.Session(ed =>
            {
                try
                {
                    code(ed);
                }
                catch (System.Exception exception)
                {
                    thrown = exception;
                }
            });
            session.Feed("Q");
            string said = Tool.Type(session);
            Assert.True(thrown == null, thrown?.ToString() + "\n" + said);
            Tool.AssertEnded(session);
            return session;
        }

        [Fact]
        public void SendCommand_IsSendStringToExecute_OrEditorCommandToWaitForIt()
        {
            Run(() => Doc.SendStringToExecute("_.LINE 0,0 10,0 \n", true, false, false));
            Assert.Equal(1, Lines);
            CadCommandSession session = Commands(ed => ed.Command("_.LINE", "0,0", "0,10", ""));
            Assert.Single(session.Document.Database.ModelSpace);
        }

        [Fact]
        public void GetAndSetVariable_AreTheApplications() =>
            Run(() =>
            {
                Application.SetSystemVariable("LTSCALE", 2.5);
                Assert.Equal(2.5, Application.GetSystemVariable("LTSCALE"));
            });

        [Fact]
        public void ZoomExtents_IsTheCommand() =>
            Commands(ed =>
            {
                ed.Command("_.LINE", "0,0", "1000,800", "");
                ed.Command("_.ZOOM", "_E");
                using ViewTableRecord view = ed.GetCurrentView();
                Assert.InRange(view.CenterPoint.X, 499, 501);
            });

        [Fact]
        public void Preferences_AreSystemVariables_AndTheConfigurationManager() =>
            Run(() =>
            {
                using IConfigurationSection mine = Application
                    .UserConfigurationManager.OpenCurrentProfile()
                    .CreateSubsection("MyTool");
                mine.WriteProperty("i", 42);
                Assert.Equal(42, mine.ReadProperty("i", 0));
            });

        [Fact]
        public void ActiveDocumentAndOpen_AreTheDocumentManagers()
        {
            Assert.Same(Doc, Application.DocumentManager.MdiActiveDocument);
            string file = Path.Combine(_folder, "a.dxf");
            File.WriteAllText(file, "x");
            Document opened = Application.DocumentManager.Open(file, true);
            Assert.Equal(2, Application.DocumentManager.Count);
            Assert.NotNull(opened);
        }

        [Fact]
        public void AddLine_IsANewLineAppended_ThenRegenAndSaveAs()
        {
            Run(() =>
            {
                Database db = Doc.Database;

                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForWrite);
                    var line = new Line(Point3d.Origin, new Point3d(10, 0, 0));
                    space.AppendEntity(line);
                    tr.AddNewlyCreatedDBObject(line, true);
                    tr.Commit();
                }

                Doc.Editor.Regen();
                string file = Path.Combine(_folder, "saved.dwg");
                db.SaveAs(file, DwgVersion.AC1032);
                Assert.True(File.Exists(file));
            });
            Assert.Equal(1, Lines);
        }

        // There is no EXPORTLAYOUT: the entities of a layout are written out to a drawing of their own.
        [Fact]
        public void ALayoutIsExported_ByWblockOfItsEntities() =>
            Commands(ed =>
            {
                Database db = ed.Document.Database;
                ed.Command("_.LINE", "0,0", "10,0", "");

                using Transaction tr = db.TransactionManager.StartTransaction();
                var space = (BlockTableRecord)tr.GetObject(db.CurrentSpaceId, OpenMode.ForRead);
                var ids = new ObjectIdCollection(space.Cast<ObjectId>().ToArray());
                using Database made = db.Wblock(ids, Point3d.Origin);
                using Transaction read = made.TransactionManager.StartTransaction();
                var model = (BlockTableRecord)
                    read.GetObject(SymbolUtilityServices.GetBlockModelSpaceId(made), OpenMode.ForRead);
                Assert.Single(model.Cast<ObjectId>());
            });
    }
}
