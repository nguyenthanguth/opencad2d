using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The last things of named views, as AutoCAD 2021 does them (measured in accoreconsole): MVIEW NAmed and NEw lock the
    /// display of their viewport, a view saved over one from model space takes the clipping of model space, and a viewport
    /// given a named UCS keeps its name even where the drawing's UCS table did not have it yet.
    /// </summary>
    public class NamedViewLastTests
    {
        private static CadDocument Drawing(out CadCommandSession session, string release = "AC1027")
        {
            var db = new DxfDatabase(release);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument document = CadDocument.From(db, "views.dxf");
            session = Session(document);
            session.View = new CadView(400, 300);
            session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);
            return document;
        }

        private static DxfViewport[] Viewports(CadDocument document) =>
            document
                .Spaces.First(s => !s.IsModel)
                .Layout.GetViewports()
                .Cast<DxfViewport>()
                .Where(v => v.Number != 1 && !v.IsErased)
                .ToArray();

        private static DxfViewTableRecord View(CadDocument document) => document.Database.ViewTable["V"];

        private static CadDocument Reopened(CadDocument document, string version, string extension)
        {
            string file = Path.Combine(Path.GetTempPath(), "c78-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                CadDrawingFile.Save(document.Database, file, version, null, null);
                return CadDocument.From(CadDrawingFile.Open(file), file);
            }
            finally
            {
                File.Delete(file);
            }
        }

        [Theory]
        [InlineData("NAmed")]
        [InlineData("NEw")]
        public void MViewNamedAndNew_LockTheDisplayOfTheirViewport_AndUTakesItAway(string option)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "-VIEW", "S", "V", "TILEMODE", "0");

            if (option == "NAmed")
            {
                Run(session, "MVIEW", "NAmed", "V", P(100, 100));
            }
            else
            {
                Run(session, "MVIEW", "NEw", P(0, 0), P(100, 80), Enter, P(100, 100));
            }

            Assert.False(session.IsRunning);
            DxfViewport made = Viewports(document).Last();
            Assert.True(made.Locked);
            int count = Viewports(document).Length;

            Run(session, "U");
            Assert.Equal(count - 1, Viewports(document).Length);
            Run(session, "REDO");
            Assert.True(Viewports(document).Last().Locked);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void TheLockOfAViewportOfMViewNamed_IsSavedAndReadAgain(string version, string extension)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "-VIEW", "S", "V", "TILEMODE", "0", "MVIEW", "NAmed", "V", P(100, 100));

            Assert.True(Viewports(Reopened(document, version, extension)).Last().Locked);
        }

        [Fact]
        public void AViewRestoredThroughAViewport_DoesNotLockIt_AndALockedOneRefusesTheView()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "-VIEW", "S", "V", "TILEMODE", "0", "MVIEW", P(0, 0), P(80, 40), "MSPACE", "-VIEW", "R", "V");
            Assert.False(Viewports(document).Last().Locked);

            // A drawing of its own, so that MSPACE goes into the locked viewport.
            document = Drawing(out session);
            Run(session, "-VIEW", "S", "V", "TILEMODE", "0", "MVIEW", "NAmed", "V", P(200, 100), "MSPACE");
            DxfViewport locked = Viewports(document).Last();
            string handle = locked.Handle;
            Assert.Equal(handle, document.ActiveViewport?.Handle);
            double height = locked.ViewHeight;
            Run(session, "PSPACE", "-VIEW", "S", "W", P(0, 0), P(10, 10), "MSPACE", "-VIEW", "R", "W");

            Assert.Equal(height, ((DxfViewport)document.FindEntity(handle)).ViewHeight, 9);
        }

        // A UCS turned 30 degrees about 10,20, saved by name and by the view V, the drawing not saved since.
        private static CadDocument WithNamedUcs(out CadCommandSession session)
        {
            CadDocument document = Drawing(out session);
            Run(session, "UCS", "O", "10,20", "UCS", "Z", "30", "UCS", "NAmed", "Save", "Turned", "-VIEW", "S", "V");
            Run(session, "UCS", "W", "TILEMODE", "0");
            return document;
        }

        private static void NamedTurned(CadDocument document)
        {
            DxfViewport viewport = Viewports(document).Last();
            Assert.True(document.Database.UcsTable.Has("Turned"));
            Assert.Equal("Turned", viewport.UcsName);
        }

        [Theory]
        [InlineData("-VIEW")]
        [InlineData("MVIEW")]
        public void ANamedUcsNotWrittenYet_IsWrittenWithTheViewportThatTakesIt(string way)
        {
            CadDocument document = WithNamedUcs(out CadCommandSession session);
            Assert.False(document.Database.UcsTable.Has("Turned"));

            if (way == "-VIEW")
            {
                Run(session, "MVIEW", P(0, 0), P(80, 40), "MSPACE", "-VIEW", "R", "V");
            }
            else
            {
                Run(session, "MVIEW", "NAmed", "V", P(100, 100));
            }

            Assert.False(session.IsRunning);
            NamedTurned(document);
            AssertReopens(document);

            Run(session, "U");
            Assert.False(document.Database.UcsTable.Has("Turned"));
            Run(session, "REDO");
            NamedTurned(document);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void TheNamedUcsOfAViewport_IsSavedAndReadAgain(string version, string extension)
        {
            CadDocument document = WithNamedUcs(out CadCommandSession session);
            Run(session, "MVIEW", "NAmed", "V", P(100, 100));

            CadDocument back = Reopened(document, version, extension);
            NamedTurned(back);
            Assert.True((back.Database.UcsTable["Turned"].Origin - new GeoPoint3(10, 20, 0)).Length < 1e-9);
        }

        // The view V with a clip of 50 in front and 20 behind, as one saved through a clipped viewport keeps it.
        private static CadDocument Clipped(out CadCommandSession session)
        {
            CadDocument document = Drawing(out session);
            Run(session, "-VIEW", "S", "V");
            Assert.True(
                document
                    .ApplyEdit(
                        "Setup",
                        new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Setup", null, "Setup") },
                        s =>
                        {
                            DxfViewTableRecord view = View(document);
                            view.FrontClipEnabled = true;
                            view.BackClipEnabled = true;
                            view.FrontClipDistance = 50.0;
                            view.BackClipDistance = -20.0;
                        }
                    )
                    .Succeeded
            );
            return document;
        }

        private static void Unclipped(CadDocument document)
        {
            Assert.False(View(document).FrontClipEnabled);
            Assert.False(View(document).BackClipEnabled);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void AViewSavedOverAClippedOne_FromModelSpaceOrThePaper_LosesTheClip_AndUGivesItBack(bool onPaper)
        {
            CadDocument document = Clipped(out CadCommandSession session);

            if (onPaper)
            {
                Run(session, "TILEMODE", "0");
            }

            Run(session, "-VIEW", "S", "V", "Yes");
            Assert.False(session.IsRunning);
            Unclipped(document);

            Run(session, "U");
            Assert.True(View(document).FrontClipEnabled);
            Assert.True(View(document).BackClipEnabled);
            Run(session, "REDO");
            Unclipped(document);
        }

        [Fact]
        public void AViewSavedOverFromAClippedModelSpace_TakesItsClip()
        {
            CadDocument document = Clipped(out CadCommandSession session);
            DxfViewportTableRecord tile = document.Database.ViewportTable["*Active"];
            tile.FrontClipEnabled = true;
            tile.FrontClipAtEye = false;
            tile.FrontClipDistance = 70.0;

            Run(session, "-VIEW", "S", "V", "Yes");

            Assert.True(View(document).FrontClipEnabled);
            Assert.False(View(document).BackClipEnabled);
            Assert.False(View(document).FrontClipAtEye);
            Assert.Equal(70.0, View(document).FrontClipDistance, 9);
        }
    }
}
