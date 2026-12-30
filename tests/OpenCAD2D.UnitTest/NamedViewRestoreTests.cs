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
    /// What restoring a named view does to the layers, in model space and through a viewport, as AutoCAD 2021 does it
    /// (measured in accoreconsole): on, frozen and the current layer only; a layer the snapshot does not name is frozen; and
    /// what a viewport and a view saved through one keep of a named or orthographic UCS and of clipping.
    /// </summary>
    public class NamedViewRestoreTests
    {
        private static readonly string[] Names = { "L1", "L2", "L3", "L4", "PU" };

        // The view V, saved with L1 frozen, L2 off and L4 the current layer. Then L1 thawed, L2 on, L3 given other properties,
        // L4 frozen, PU purged and N1 (on) and N2 (off) added; the current layer "0".
        private static CadDocument Drawing(out CadCommandSession session)
        {
            var db = new DxfDatabase("AC1027");

            foreach (string name in Names)
            {
                db.LayerTable.Add(new DxfLayerTableRecord { Name = name, ColorIndex = 7 });
            }

            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument document = CadDocument.From(db, "views.dxf");
            session = Session(document);
            session.View = new CadView(400, 300);
            session.View.ZoomTo(new DisplayBox(0, 0, 400, 300), 0.0);
            Change(document, () =>
            {
                Layer(document, "L1").IsFrozen = true;
                Layer(document, "L2").IsOff = true;
                document.Database.Clayer = "L4";
            });
            Run(session, "-VIEW", "S", "V", "-VIEW", "E", "L", "V", "S", Enter, Enter);
            Change(document, () =>
            {
                document.Database.Clayer = "0";
                Layer(document, "L1").IsFrozen = false;
                Layer(document, "L2").IsOff = false;
                Layer(document, "L3").ColorIndex = 1;
                Layer(document, "L3").IsLocked = true;
                Layer(document, "L3").IsPlottable = false;
                Layer(document, "L3").LineWeight = DxfLineWeight.LineWeight050;
                Layer(document, "L4").IsFrozen = true;
                Layer(document, "PU").Erase();
                document.Database.LayerTable.Add(new DxfLayerTableRecord { Name = "N1", ColorIndex = 7 });
                document.Database.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = "N2",
                        ColorIndex = 7,
                        IsOff = true,
                    }
                );
            });
            return document;
        }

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

        private static string Layers(CadDocument document) =>
            string.Join(
                " ",
                new[] { "L1", "L2", "L3", "L4", "N1", "N2" }.Select(n =>
                {
                    DxfLayerTableRecord layer = Layer(document, n);
                    return n + (layer.IsFrozen ? "F" : "") + (layer.IsOff ? "O" : "");
                })
            );

        private static void ThirdKeepsItsProperties(CadDocument document)
        {
            DxfLayerTableRecord layer = Layer(document, "L3");
            Assert.Equal(1, layer.ColorIndex);
            Assert.True(layer.IsLocked);
            Assert.False(layer.IsPlottable);
            Assert.Equal(DxfLineWeight.LineWeight050, layer.LineWeight);
        }

        private static DxfViewport[] Viewports(CadDocument document) =>
            document
                .CurrentSpace.Layout.GetViewports()
                .Cast<DxfViewport>()
                .Where(v => v.Number != 1 && !v.IsErased)
                .ToArray();

        private static string Frozen(DxfViewport viewport) =>
            string.Join(",", viewport.GetFrozenLayers().Select(l => l.Name).OrderBy(n => n, StringComparer.Ordinal));

        private static DxfViewport Through(CadDocument document, CadCommandSession session)
        {
            Run(session, "TILEMODE", "0", "MVIEW", new GeoPoint2(0, 0), new GeoPoint2(80, 40), "MSPACE");
            return Viewports(document).Last();
        }

        private const string Before = "L1 L2 L3 L4F N1 N2O";
        private const string Restored = "L1F L2O L3 L4 N1F N2FO";

        [Fact]
        public void InModelSpace_OnlyOnFrozenAndTheCurrentLayerComeBack_AndAddedLayersAreFrozen_AsOneStep()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Assert.Equal(Before, Layers(document));
            Run(session, "-VIEW", "R", "V");

            Assert.False(session.IsRunning);
            Assert.Equal(Restored, Layers(document));
            Assert.Equal("L4", document.Database.Clayer);
            ThirdKeepsItsProperties(document);
            Assert.False(document.Database.LayerTable.Has("PU"));
            AssertReopens(document);

            Run(session, "U");
            Assert.Equal(Before, Layers(document));
            Assert.Equal("0", document.Database.Clayer);

            Run(session, "REDO");
            Assert.Equal(Restored, Layers(document));
            Assert.Equal("L4", document.Database.Clayer);
        }

        [Fact]
        public void ThroughAViewport_AddedLayersAreFrozenThere_AndTheCurrentLayerComesBack()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            string handle = Through(document, session).Handle;
            Run(session, "-VIEW", "R", "V");

            Assert.Equal("L1,L2,N1,N2", Frozen((DxfViewport)document.FindEntity(handle)));
            // Shown in the snapshot: thawed in the drawing too. The others are left as they are.
            Assert.Equal("L1 L2 L3 L4 N1 N2O", Layers(document));
            Assert.Equal("L4", document.Database.Clayer);
            ThirdKeepsItsProperties(document);
        }

        [Fact]
        public void MViewNamed_FreezesAddedLayersInTheNewViewport_AndKeepsTheCurrentLayer()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "TILEMODE", "0", "MVIEW", "NAmed", "V", new GeoPoint2(100, 100));

            Assert.False(session.IsRunning);
            Assert.Equal("L1,L2,N1,N2", Frozen(Viewports(document).Last()));
            Assert.Equal("0", document.Database.Clayer);
        }

        [Fact]
        public void SetCurrentOfTheViewManager_WhileAViewportIsWorkedThrough_PutsTheViewIntoIt()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            string handle = Through(document, session).Handle;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "VIEW" && e.Payload is CadViewManagerRequest request)
                {
                    request.Action = CadDialogAction.Ok;
                    request.ToRestore = "V";
                    e.Handled = true;
                }
            };
            Run(session, "VIEW");

            Assert.False(document.CurrentSpace.IsModel);
            Assert.Equal(handle, document.ActiveViewport?.Handle);
            Assert.Equal("L1,L2,N1,N2", Frozen((DxfViewport)document.FindEntity(handle)));
        }

        [Fact]
        public void AViewOfANamedUcs_GivesTheViewportThatName()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Run(session, "UCS", "Z", "30", "UCS", "NA", "S", "TILTED", "-VIEW", "S", "N", "UCS", "W");
            // The named UCS has its table record once the systems are written to the drawing.
            document.Ucs.WriteTo(document.Database);
            string handle = Through(document, session).Handle;
            Run(session, "-VIEW", "R", "N");

            Assert.Equal("TILTED", ((DxfViewport)document.FindEntity(handle)).UcsName);
        }

        [Fact]
        public void AViewOfAnOrthographicUcs_GivesTheViewportItsViewAndAxes()
        {
            CadDocument document = Drawing(out CadCommandSession session);
            Change(document, () =>
            {
                DxfViewTableRecord view = document.Database.ViewTable["V"];
                view.IsUcsAssociated = true;
                view.UcsOrigin = GeoPoint3.Origin;
                view.UcsXAxis = new GeoVector3(1, 0, 0);
                view.UcsYAxis = new GeoVector3(0, 0, 1);
                view.UcsOrthographicType = DxfOrthographicView.FrontView;
            });
            string handle = Through(document, session).Handle;
            Run(session, "-VIEW", "R", "V");

            var viewport = (DxfViewport)document.FindEntity(handle);
            Assert.Equal(DxfOrthographicView.FrontView, viewport.UcsOrthographic);
            viewport.GetUcs(out _, out _, out GeoVector3 y);
            Assert.True((y - new GeoVector3(0, 0, 1)).Length < 1e-9);
        }

        [Theory]
        [InlineData("AC1024", ".dxf")]
        [InlineData("AC1024", ".dwg")]
        [InlineData("AC1032", ".dxf")]
        [InlineData("AC1032", ".dwg")]
        public void ViewSaveThroughAClippedViewport_KeepsItsClip(string version, string extension)
        {
            CadDocument document = Drawing(out CadCommandSession session);
            string handle = Through(document, session).Handle;
            Change(document, () =>
            {
                var clipped = (DxfViewport)document.FindEntity(handle);
                clipped.ViewTarget = new GeoPoint3(10, 20, 5);
                clipped.FrontClipAtEyeOn = false;
                clipped.FrontClipDistance = 50.0;
                clipped.BackClipDistance = -20.0;
                clipped.FrontClipOn = true;
                clipped.BackClipOn = true;
            });
            Run(session, "-VIEW", "S", "C");
            string file = Path.Combine(Path.GetTempPath(), "view-" + Guid.NewGuid().ToString("N") + extension);

            try
            {
                CadDrawingFile.Save(document.Database, file, version, null, null);
                DxfViewTableRecord view = CadDrawingFile.Open(file).ViewTable["C"];
                var viewport = (DxfViewport)document.FindEntity(handle);

                Assert.True(view.FrontClipEnabled);
                Assert.True(view.BackClipEnabled);
                Assert.False(view.FrontClipAtEye);
                Assert.Equal(50.0, view.FrontClipDistance, 9);
                Assert.Equal(-20.0, view.BackClipDistance, 9);
                // The distances are from the target, so the view keeps the viewport's target and centre.
                Assert.True((view.Target - viewport.ViewTarget).Length < 1e-9);
                Assert.True(view.CenterPoint.DistanceTo(viewport.ViewCenter) < 1e-9);
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
