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
    /// What a named view gives the viewport it is shown in, as AutoCAD 2021 gives it (measured in accoreconsole): the view's
    /// UCS, its front and back clip, and its layer snapshot as layers frozen in that viewport.
    /// </summary>
    public class NamedViewInViewportTests
    {
        private static readonly GeoVector3 X = new GeoVector3(Math.Cos(Math.PI / 6.0), Math.Sin(Math.PI / 6.0), 0.0);
        private static readonly GeoVector3 Y = new GeoVector3(-Math.Sin(Math.PI / 6.0), Math.Cos(Math.PI / 6.0), 0.0);
        private static readonly GeoPoint3 Origin = new GeoPoint3(10.0, 20.0, 0.0);

        // The view V: its snapshot saved with L1 frozen and L2 off, L3 and L4 shown; its UCS turned 30 degrees about 10,20;
        // clipped 50 in front of its target and 20 behind it. The layers are changed after the save.
        private static CadDocument Drawing(out CadCommandSession session, bool full = true)
        {
            var db = new DxfDatabase("AC1027");

            foreach (string name in new[] { "L1", "L2", "L3", "L4" })
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 7 });
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument document = CadDocument.From(db, "views.dxf");
            session = Session(document);
            session.View = new CadView(400, 300);
            session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);

            if (full)
            {
                Change(document, () =>
                {
                    Layer(document, "L1").IsFrozen = true;
                    Layer(document, "L2").IsOff = true;
                });
            }

            Run(session, "-VIEW", "S", "V");

            if (full)
            {
                Run(session, "-VIEW", "E", "L", "V", "S", Enter, Enter);
            }

            Change(document, () =>
            {
                DxfViewTableRecord view = document.Database.ViewTable["V"];
                view.IsUcsAssociated = full;

                if (full)
                {
                    view.UcsOrigin = Origin;
                    view.UcsXAxis = X;
                    view.UcsYAxis = Y;
                    view.FrontClipEnabled = true;
                    view.BackClipEnabled = true;
                    view.FrontClipAtEye = false;
                    view.FrontClipDistance = 50.0;
                    view.BackClipDistance = -20.0;
                }

                Layer(document, "L1").IsFrozen = false;
                Layer(document, "L2").IsOff = false;
                Layer(document, "L3").IsFrozen = true;
                Layer(document, "L3").ColorIndex = 1;
                Layer(document, "L4").IsOff = true;
            });
            return document;
        }

        // A change of the drawing made as an edit, so that U comes back to it and not to what stood before it.
        private static void Change(CadDocument document, Action change) =>
            Assert.True(
                document
                    .ApplyEdit(
                        "Setup",
                        new[] { new CadEditRecord(CadEditRecordKind.TableChanged, null, "Setup", null, "Setup") },
                        s => change()
                    )
                    .Succeeded
            );

        private static DxfLayerTableRecord Layer(CadDocument document, string name) =>
            document.Database.LayerTable[name];

        private static DxfViewport[] Viewports(CadDocument document) =>
            document
                .CurrentSpace.Layout.GetViewports()
                .Cast<DxfViewport>()
                .Where(v => v.Number != 1 && !v.IsErased)
                .ToArray();

        private static string Frozen(DxfViewport viewport) =>
            string.Join(",", viewport.GetFrozenLayers().Select(l => l.Name).OrderBy(n => n, StringComparer.Ordinal));

        private static string Globals(CadDocument document) =>
            string.Join(
                " ",
                new[] { "L1", "L2", "L3", "L4" }.Select(n =>
                {
                    DxfLayerTableRecord layer = Layer(document, n);
                    return n + (layer.IsFrozen ? "F" : "") + (layer.IsOff ? "O" : "") + layer.ColorIndex;
                })
            );

        private static void Given(DxfViewport viewport)
        {
            Assert.True(viewport.UcsPerViewport);
            viewport.GetUcs(out GeoPoint3 origin, out GeoVector3 x, out GeoVector3 y);
            Assert.True((origin - Origin).Length < 1e-9);
            Assert.True((x - X).Length < 1e-9);
            Assert.True((y - Y).Length < 1e-9);
            Assert.True(viewport.FrontClipOn);
            Assert.True(viewport.BackClipOn);
            Assert.False(viewport.FrontClipAtEyeOn);
            Assert.Equal(50.0, viewport.FrontClipDistance, 9);
            Assert.Equal(-20.0, viewport.BackClipDistance, 9);
            Assert.Equal("L1,L2", Frozen(viewport));
        }

        // A viewport worked through, L3 frozen in it.
        private static DxfViewport Through(CadDocument document, CadCommandSession session)
        {
            Run(session, "TILEMODE", "0", "MVIEW", new GeoPoint2(0, 0), new GeoPoint2(80, 40), "MSPACE");
            DxfViewport viewport = Viewports(document).Last();
            string handle = viewport.Handle;
            Change(document, () =>
                ((DxfViewport)document.FindEntity(handle)).FreezeLayersInViewport(new[] { Layer(document, "L3") })
            );
            viewport = (DxfViewport)document.FindEntity(handle);
            Assert.Equal(viewport.Handle, document.ActiveViewport?.Handle);
            return viewport;
        }

        [Fact]
        public void ViewRestoreThroughAViewport_GivesItTheUcsTheClipAndTheSnapshotFrozenThere_AsOneStep()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            string handle = Through(document, session).Handle;
            Run(session, "-VIEW", "R", "V");

            Assert.False(session.IsRunning);
            Given((DxfViewport)document.FindEntity(handle));
            Assert.Equal("L17 L27 L31 L47", Globals(document));
            Assert.True((document.Ucs.Current.Origin - Origin).Length < 1e-9);
            AssertReopens(document);

            Run(session, "U");
            var back = (DxfViewport)document.FindEntity(handle);
            Assert.False(back.FrontClipOn);
            Assert.False(back.BackClipOn);
            Assert.Equal("L3", Frozen(back));
            Assert.Equal("L17 L27 L3F1 L4O7", Globals(document));
            Assert.True((document.Ucs.Current.Origin - GeoPoint3.Origin).Length < 1e-9);

            Run(session, "REDO");
            Given((DxfViewport)document.FindEntity(handle));
            Assert.Equal("L17 L27 L31 L47", Globals(document));
        }

        [Fact]
        public void MViewNamed_MakesAViewportWithWhatTheViewGives_AsOneStep()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "TILEMODE", "0", "MVIEW", "NAmed", "V", new GeoPoint2(100, 100));

            Assert.False(session.IsRunning);
            Given(Viewports(document).Last());
            Assert.Equal("L17 L27 L31 L47", Globals(document));
            // Made and not worked through: the current UCS is left as it is.
            Assert.True((document.Ucs.Current.Origin - GeoPoint3.Origin).Length < 1e-9);
            int made = Viewports(document).Length;

            Run(session, "U");
            Assert.Equal(made - 1, Viewports(document).Length);
            Assert.Equal("L17 L27 L3F1 L4O7", Globals(document));
        }

        [Fact]
        public void TheViewportsDialog_MakesAViewportWithWhatTheViewGives()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "VPORTS" && e.Payload is CadLayoutViewports picked)
                {
                    picked.Pieces = new[] { new DisplayBox(0, 0, 1, 1) };
                    picked.Views = new[] { "V" };
                    e.Handled = true;
                }
            };
            Run(session, "TILEMODE", "0", "VPORTS", new GeoPoint2(50, 75), new GeoPoint2(150, 125));

            Given(Viewports(document).Last());
            Assert.Equal("L17 L27 L31 L47", Globals(document));
        }

        [Fact]
        public void AViewWithNoUcsNoClipAndNoSnapshot_KeepsTheViewportsUcsAndFrozenLayers_AndTurnsItsClipOff()
        {
            CadDocument document = Drawing(out CadCommandSession session, full: false);
            DxfViewport viewport = Through(document, session);
            string handle = viewport.Handle;
            Change(document, () =>
            {
                var turned = (DxfViewport)document.FindEntity(handle);
                turned.SetUcs(new GeoPoint3(1, 2, 0), Y, new GeoVector3(-Y.Y, Y.X, 0));
                turned.FrontClipDistance = 30.0;
                turned.FrontClipOn = true;
            });
            Run(session, "-VIEW", "R", "V");

            var now = (DxfViewport)document.FindEntity(handle);
            now.GetUcs(out GeoPoint3 origin, out _, out _);
            Assert.True((origin - new GeoPoint3(1, 2, 0)).Length < 1e-9);
            Assert.False(now.FrontClipOn);
            Assert.False(now.BackClipOn);
            Assert.Equal("L3", Frozen(now));
            Assert.Equal("L17 L27 L3F1 L4O7", Globals(document));
        }

        [Fact]
        public void AViewportThatKeepsNoUcsOfItsOwn_HasNoneWritten_AndTheCurrentUcsIsTheViews()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            DxfViewport viewport = Through(document, session);
            string handle = viewport.Handle;
            Change(document, () => ((DxfViewport)document.FindEntity(handle)).UcsPerViewport = false);
            Run(session, "-VIEW", "R", "V");

            var now = (DxfViewport)document.FindEntity(handle);
            now.GetUcs(out GeoPoint3 origin, out _, out _);
            Assert.True(origin.DistanceTo(GeoPoint3.Origin) < 1e-9);
            Assert.False(now.UcsPerViewport);
            Assert.True(now.FrontClipOn);
            Assert.True((document.Ucs.Current.Origin - Origin).Length < 1e-9);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void WhatTheViewGave_IsSavedAndReadAgain(string version, string extension)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "TILEMODE", "0", "MVIEW", "NAmed", "V", new GeoPoint2(100, 100));
            string file = Path.Combine(Path.GetTempPath(), "view-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                CadDrawingFile.Save(document.Database, file, version, null, null);
                CadDocument back = CadDocument.From(CadDrawingFile.Open(file), file);
                back.ShowSpace(back.Spaces.First(s => !s.IsModel), "x");
                Given(Viewports(back).Last());
                Assert.Equal("L17 L27 L31 L47", Globals(back));
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
