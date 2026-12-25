using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What reads "the current space" reads model space while a viewport of a layout is worked through (MSPACE), as AutoCAD 2021
    /// does: there its current space is model space (-VIEW Save saves the viewport's own view, a model view, and STATUS says
    /// "Model space").
    /// </summary>
    public sealed class WorkingSpaceInViewportTests
    {
        // Layout1 with one viewport showing model space about (1000, 1000) 60 high, worked through; a line and a text in model
        // space, and another line and text on the paper.
        private static CadDocument InTheViewport(out DxfViewport viewport, out DxfLine model, out DxfLine paper)
        {
            CadDocument document = Blank();
            var modelLine = new DxfLine(new GeoPoint3(990, 990, 0), new GeoPoint3(1010, 1010, 0));
            var modelText = new DxfDBText { Position = new GeoPoint3(1000, 1000, 0), TextString = "ALPHA" };
            document.ApplyEdit("add", null, s =>
            {
                s.Append(document.ModelSpace, modelLine);
                s.Append(document.ModelSpace, modelText);
            });
            Run(Session(document), "CTAB", "Layout1");
            var paperLine = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(50, 0, 0));
            var paperText = new DxfDBText { Position = new GeoPoint3(10, 10, 0), TextString = "ALPHA" };
            var view = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 80,
                Height = 40,
                ViewCenter = new GeoPoint2(1000, 1000),
                ViewHeight = 60,
                On = true,
            };
            document.ApplyEdit("add", null, s =>
            {
                s.Append(document.CurrentSpace, view);
                s.Append(document.CurrentSpace, paperLine);
                s.Append(document.CurrentSpace, paperText);
            });
            viewport = (DxfViewport)document.FindEntity(view.Handle);
            document.WorkThrough(viewport.Handle, "MSPACE");
            model = modelLine;
            paper = paperLine;
            Assert.Same(document.ModelSpace, document.WorkingSpace);
            return document;
        }

        [Fact]
        public void QuickSelectInAViewportLooksInModelSpace()
        {
            CadDocument document = InTheViewport(out _, out DxfLine model, out DxfLine paper);

            var quick = new CadQuickSelect(document);
            var picked = new CadQuickSelect(document, null, new[] { model.Handle, paper.Handle });

            Assert.Same(document.ModelSpace, quick.Space);
            Assert.Equal(
                new[] { model.Handle },
                quick.Match("Line", null, CadQuickSelectOperator.SelectAll, null, true, Tolerance.Default)
            );
            Assert.Equal(
                new[] { model.Handle },
                picked.Match("Line", null, CadQuickSelectOperator.SelectAll, null, true, Tolerance.Default)
            );
        }

        [Fact]
        public void FindCurrentSpaceInAViewportLooksInModelSpace()
        {
            CadDocument document = InTheViewport(out _, out _, out _);

            var found = CadFind.Find(document, "ALPHA", new CadFindOptions(), CadFindScope.CurrentSpace);

            Assert.Single(found);
            Assert.Same(document.ModelSpace, document.FindSpace(found[0].Handle));
        }

        [Fact]
        public void StatusInAViewportReportsModelSpace()
        {
            CadDocument document = InTheViewport(out _, out _, out _);

            CadCommandSession session = Run(Session(document), "STATUS");

            Assert.Contains(session.History, l => l.StartsWith("Model space limits are", StringComparison.Ordinal));
            Assert.Contains(session.History, l => l.StartsWith("Model space uses", StringComparison.Ordinal));
            Assert.Contains("Current space:        Model space", session.History);
            Assert.Contains("Current layout:       Layout1", session.History);
        }

        [Fact]
        public void ViewSaveInAViewportSavesTheViewportsModelView()
        {
            CadDocument document = InTheViewport(out _, out _, out _);

            Run(Session(document), "-VIEW", "S", "v1");

            DxfViewTableRecord view = document.Database.ViewTable["v1"];
            Assert.False(view.IsPaperspaceView);
            Assert.Null(view.Layout);
            Assert.Equal(60, view.Height, 9);
            Assert.Equal(120, view.Width, 9);
            Assert.Equal(1000, view.CenterPoint.X, 9);
            Assert.Equal(1000, view.CenterPoint.Y, 9);
        }

        [Fact]
        public void ViewWindowInAViewportIsAViewOfModelSpace()
        {
            CadDocument document = InTheViewport(out _, out _, out _);

            Run(Session(document), "-VIEW", "W", "v2", P(990, 990), P(1020, 1000));

            DxfViewTableRecord view = document.Database.ViewTable["v2"];
            Assert.False(view.IsPaperspaceView);
            Assert.Equal(30, view.Width, 9);
            Assert.Equal(10, view.Height, 9);
        }

        [Fact]
        public void EditorSaveViewInAViewportSavesTheViewportsModelView()
        {
            CadDocument document = InTheViewport(out _, out _, out _);

            Session(document).Editor.SaveView("v3");

            DxfViewTableRecord view = document.Database.ViewTable["v3"];
            Assert.False(view.IsPaperspaceView);
            Assert.Equal(60, view.Height, 9);
        }
    }
}
