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
    /// Named views and names with spaces as AutoCAD 2021 takes them (measured in accoreconsole): a name typed keeps its spaces
    /// at the prompts that ask for one; a model view restored on the Model tab gives the current tile its clipping, a view saved
    /// there takes it, new or saved over, each tile its own; a viewport of the Viewports dialog's named view is locked as one
    /// of MVIEW NAmed is.
    /// </summary>
    public class NamedViewReviewTests
    {
        private static CadDocument Drawing(out CadCommandSession session)
        {
            var db = new DxfDatabase("AC1027");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument document = CadDocument.From(db, "views.dxf");
            session = Session(document);
            session.View = new CadView(400, 300);
            session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);
            return document;
        }

        private static void Type(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.FeedLine(line);
            }
        }

        private static DxfViewport Last(CadDocument document) =>
            document
                .Spaces.First(s => !s.IsModel)
                .Layout.GetViewports()
                .Cast<DxfViewport>()
                .Last(v => v.Number != 1 && !v.IsErased);

        [Fact]
        public void MViewNamed_TakesAViewNameTypedWithASpace()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-VIEW", "S", "My View", "TILEMODE", "0", "MVIEW", "NAmed", "My View", "100,100");

            Assert.False(session.IsRunning);
            Assert.True(Last(document).Locked);
        }

        [Fact]
        public void TheStyleOptionOfText_TakesANameTypedWithASpace()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-STYLE", "Sty A", "txt", "0", "1", "0", "No", "No", "No", "TEXTSTYLE", "Standard");
            Type(session, "TEXT", "S", "Sty A");

            Assert.Equal("Sty A", document.Database.Textstyle);
            session.Escape();
        }

        [Fact]
        public void DimStyleSave_AndTheViewportConfigurations_TakeANameTypedWithASpace()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-DIMSTYLE", "S", "Dim A");
            Assert.True(document.Database.DimStyleTable.Has("Dim A"));

            Type(session, "-VPORTS", "S", "Conf A");
            Assert.False(session.IsRunning);
            Assert.Contains("Conf A", document.TiledViewports.Names);

            Type(session, "-VPORTS", "R", "Conf A");
            Assert.False(session.IsRunning);

            Type(session, "TILEMODE", "0", "MVIEW", "R", "Conf A");
            Assert.Contains("Specify first corner", session.Prompt.Text, StringComparison.Ordinal);
            session.Escape();
        }

        [Fact]
        public void AScript_StillEndsAViewNameAtASpace()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Type(session, "-VIEW", "S", "My View", "TILEMODE", "0", "MVIEW", "NAmed");

            Assert.True(session.Prompt.KeepsSpacesWhenTyped);
            Assert.False(session.Prompt.TakesSpaces);
            session.Escape();
        }

        // The view V, saved from a tile clipped 50 in front, the tile unclipped again after.
        private static CadDocument ClippedView(out CadCommandSession session)
        {
            CadDocument document = Drawing(out session);
            DxfViewportTableRecord tile = document.Database.ViewportTable["*Active"];
            tile.FrontClipEnabled = true;
            tile.FrontClipAtEye = false;
            tile.FrontClipDistance = 50.0;
            Run(session, "-VIEW", "S", "V");
            return document;
        }

        private static DxfViewTableRecord View(CadDocument document, string name) => document.Database.ViewTable[name];

        private static void Clipped(CadDocument document, string name, double front)
        {
            Assert.True(View(document, name).FrontClipEnabled, name + " is not clipped");
            Assert.False(View(document, name).FrontClipAtEye);
            Assert.Equal(front, View(document, name).FrontClipDistance, 9);
        }

        [Fact]
        public void ANewViewSavedFromAClippedTile_TakesItsClip()
        {
            CadDocument document = ClippedView(out _);

            Clipped(document, "V", 50.0);
        }

        [Fact]
        public void AViewRestoredOnTheModelTab_GivesTheTileItsClip_WhichSavingKeeps_AndUTakesItBack()
        {
            CadDocument document = ClippedView(out _);

            // The same drawing with an unclipped tile, as after DVIEW CLip Off.
            DxfViewportTableRecord tile = document.Database.ViewportTable["*Active"];
            tile.FrontClipEnabled = false;
            document = CadDocument.From(DxfDatabase.Parse(document.Database.ToText()), "views.dxf");
            CadCommandSession session = Session(document);
            session.View = new CadView(400, 300);
            session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);

            Run(session, "-VIEW", "R", "V", "-VIEW", "S", "COPY", "-VIEW", "S", "V", "Yes");

            Clipped(document, "COPY", 50.0);
            Clipped(document, "V", 50.0);

            Run(session, "U", "U", "U", "-VIEW", "S", "AFTER");
            Assert.False(View(document, "AFTER").FrontClipEnabled);
            Run(session, "REDO");
        }

        // Two tiles as AutoCAD 2021 writes them, the current one clipped 50 in front and the other 30.
        private static CadDocument TwoClippedTiles(out CadCommandSession session)
        {
            Drawing(out CadCommandSession first);
            Run(first, "-VPORTS", "2", "V");
            string file = Path.Combine(Path.GetTempPath(), "c78r-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                first.Document.SaveAs(file, "AC1027", null);
                DxfDatabase db = CadDrawingFile.Open(file);
                double front = 50.0;

                foreach (DxfViewportTableRecord record in db.ViewportTable.Where(r => r.Name == "*Active"))
                {
                    record.FrontClipEnabled = true;
                    record.FrontClipAtEye = false;
                    record.FrontClipDistance = front;
                    front = 30.0;
                }

                CadDocument document = CadDocument.From(db, "tiles.dxf");
                session = Session(document);
                session.View = new CadView(400, 300);
                session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);
                return document;
            }
            finally
            {
                File.Delete(file);
            }
        }

        private static void SwitchTile(CadCommandSession session) =>
            session.Document.TiledViewports.MakeCurrent(session.Document.TiledViewports.Tiles[1].Id);

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void EachTileKeepsItsClip_OverASwitchAndASave(string extension)
        {
            CadDocument document = TwoClippedTiles(out CadCommandSession session);
            Run(session, "-VIEW", "S", "A");
            SwitchTile(session);
            Run(session, "-VIEW", "S", "B");
            Clipped(document, "A", 50.0);
            Clipped(document, "B", 30.0);

            string file = Path.Combine(Path.GetTempPath(), "c78r-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                document.SaveAs(file, "AC1032", null);
                document = CadDocument.From(CadDrawingFile.Open(file), file);
            }
            finally
            {
                File.Delete(file);
            }

            session = Session(document);
            session.View = new CadView(400, 300);
            Run(session, "-VIEW", "S", "C");
            SwitchTile(session);
            Run(session, "-VIEW", "S", "D");
            Clipped(document, "C", 30.0);
            Clipped(document, "D", 50.0);
        }

        [Theory]
        [InlineData("NAmed")]
        [InlineData("NEw")]
        public void ALockedViewportKeepsItsView_UntilMViewLockOff_AndUPutsAllBack(string option)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "-VIEW", "W", "W", P(0, 0), P(10, 10), "-VIEW", "S", "V", "TILEMODE", "0");

            if (option == "NAmed")
            {
                Run(session, "MVIEW", "NAmed", "V", P(100, 100));
            }
            else
            {
                Run(session, "MVIEW", "NEw", P(0, 0), P(100, 80), Enter, P(100, 100));
            }

            string handle = Last(document).Handle;
            DxfViewport Made() => (DxfViewport)document.FindEntity(handle);
            double height = Made().ViewHeight;
            GeoPoint2 center = Made().ViewCenter;

            void Unmoved()
            {
                Assert.Equal(height, Made().ViewHeight, 9);
                Assert.True((Made().ViewCenter - center).Length < 1e-9);
            }

            // A grip of the frame resizes it: the lock stays and so does the scale, and U puts the frame back.
            double scale = Made().Height / Made().ViewHeight;
            double tall = Made().Height;
            double wide = Made().Width;
            session.StartGripEdit(new[] { new System.Collections.Generic.KeyValuePair<string, int>(handle, 1) });
            Run(session, P(150, 150));
            Assert.True(Made().Locked);
            Assert.True(Math.Abs(Made().Height - tall) + Math.Abs(Made().Width - wide) > 1.0, "not resized");
            Assert.Equal(scale, Made().Height / Made().ViewHeight, 9);
            Run(session, "U");
            Assert.Equal(tall, Made().Height, 9);
            Assert.Equal(height, Made().ViewHeight, 9);
            center = Made().ViewCenter;

            Run(session, "MSPACE", "-VIEW", "R", "W");
            Assert.False(session.IsRunning);
            Unmoved();
            Run(session, "ZOOM", "2X", "-PAN", P(0, 0), P(10, 10));
            Unmoved();

            Run(session, "PSPACE", "MVIEW", "Lock", "OFF", new[] { handle }, Enter);
            Assert.False(Made().Locked);
            Unmoved();
            Run(session, "MSPACE", "-VIEW", "R", "W");
            Assert.Equal(10.0, Math.Min(Made().ViewHeight, 10.0), 9);
            Assert.True((Made().ViewCenter - new GeoPoint2(5, 5)).Length < 1e-9);

            for (int i = 0; i < 20 && document.FindEntity(handle) is DxfViewport; i++)
            {
                Run(session, "U");
            }

            Assert.True(!(document.FindEntity(handle) is DxfViewport left) || left.IsErased);
        }

        [Fact]
        public void AViewportsDialogsViewportOfANamedView_IsLocked()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "-VIEW", "S", "V", "TILEMODE", "0");
            session.UiRequested += (sender, e) =>
            {
                if (e.Payload is CadLayoutViewports picked)
                {
                    picked.Pieces = new[] { new DisplayBox(0, 0, 1, 1) };
                    picked.Views = new[] { "V" };
                    e.Handled = true;
                }
            };

            Run(session, "VPORTS", P(0, 0), P(100, 80));

            Assert.False(session.IsRunning);
            Assert.True(Last(document).Locked);
        }
    }
}
