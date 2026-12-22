using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Packaging;
using System.Linq;
using System.Windows;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Edit Attribute Definition dialog: its view model, and the double click and TEXTEDIT that open it, in the drawing,
    /// in the Block Editor and through a viewport. The dialog is answered by the test, so no window is shown.
    /// </summary>
    public sealed class EditAttributeDefinitionDialogTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        private static DxfAttributeDefinition Grid() =>
            new DxfAttributeDefinition(new GeoPoint3(0, 0, 0), "A", "GRID", "Grid letter", null) { Height = 100.0 };

        private static DxfAttributeDefinition Held(MainViewModel model, string handle) =>
            (DxfAttributeDefinition)model.Document.FindEntity(handle);

        /// <summary>Answers the dialog in the test; the tags it opened with are listed.</summary>
        private static List<string> Hook(
            MainViewModel model,
            Action<EditAttributeDefinitionViewModel> type = null,
            CadDialogAction action = CadDialogAction.Ok
        )
        {
            var shown = new List<string>();
            model.ShowEditAttributeDefinition = dialog =>
            {
                shown.Add(dialog.Tag);
                type?.Invoke(dialog);
                dialog.Close(action);
                return true;
            };
            return shown;
        }

        private static MainViewModel Drawing(out string handle)
        {
            var model = new MainViewModel();
            model.NewDrawing();
            DxfAttributeDefinition definition = Grid();
            model.Document.Database.ModelSpace.AppendEntity(definition);
            handle = definition.Handle;
            return model;
        }

        [Fact]
        public void TheViewModel_IsFilledFromTheDefinition_AndOkWaitsForATagOfOneWord()
        {
            MainViewModel model = Drawing(out string handle);
            var dialog = new EditAttributeDefinitionViewModel(
                new CadAttributeDefinitionEditRequest(model.Document, Held(model, handle))
            );

            Assert.Equal("GRID", dialog.Tag);
            Assert.Equal("Grid letter", dialog.Prompt);
            Assert.Equal("A", dialog.Default);
            Assert.True(dialog.CanOk);
            Assert.False(dialog.CanInsertField);

            dialog.AskField = () => null;
            Assert.True(dialog.CanInsertField);

            dialog.Tag = "TWO WORDS";
            Assert.False(dialog.CanOk);
            dialog.Tag = string.Empty;
            Assert.False(dialog.CanOk);
            dialog.Tag = "axis!";
            Assert.True(dialog.CanOk);
            Assert.Equal(CadDialogAction.Cancel, dialog.Request.Action);
            dialog.Close(CadDialogAction.Ok);
            Assert.Equal(CadDialogAction.Ok, dialog.Request.Action);
        }

        [Theory]
        [InlineData("TWO WORDS")]
        [InlineData("")]
        public void ATagReadThatIsNoTag_LeftAsItWas_LetsThePromptAndDefaultBeChanged(string tag)
        {
            // The library sets no such tag, but reads one from a file.
            var database = new DxfDatabase("AC1027");
            DxfAttributeDefinition definition = Grid();
            definition.Tag = "QZTAG";
            database.ModelSpace.AppendEntity(definition);
            string handle = definition.Handle;
            string path = Path.Combine(_folder.FullPath, "tag.dxf");
            File.WriteAllText(path, database.ToText().Replace("QZTAG", tag));
            var model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            Assert.True(model.Open(path));
            Assert.Equal(tag, Held(model, handle).Tag);
            var waited = new List<bool>();
            Hook(model, dialog =>
            {
                waited.Add(dialog.CanOk);
                dialog.Prompt = "Axis";
                dialog.Default = "B";
                waited.Add(dialog.CanOk);
                dialog.Tag = "OTHER WORDS";
                waited.Add(dialog.CanOk);
                dialog.Tag = tag;
                waited.Add(dialog.CanOk);
            });

            Assert.True(model.DoubleClickEditAt(handle));

            Assert.Equal(new[] { true, true, false, true }, waited);
            Assert.Equal(tag, Held(model, handle).Tag);
            Assert.Equal("Axis", Held(model, handle).Prompt);
            Assert.Equal("B", Held(model, handle).TextString);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(0)]
        public void ADoubleClick_OpensTheDialog_OkWritesInOneStep_AndTexteditGoesOnAsItsModeSays(int single)
        {
            MainViewModel model = Drawing(out string handle);
            model.Execute("TEXTEDITMODE");
            model.Execute(single.ToString());
            List<string> shown = Hook(model, dialog =>
            {
                dialog.Tag = "axis";
                dialog.Default = "B";
            });

            Assert.True(model.DoubleClickEditAt(handle));

            Assert.Equal(new[] { "GRID" }, shown);
            Assert.Equal("AXIS", Held(model, handle).Tag);
            Assert.Equal("B", Held(model, handle).TextString);
            Assert.Equal(single == 0, model.Session.IsRunning);

            if (single == 0)
            {
                Assert.Equal("Select an annotation object or [Undo/Mode]:", model.Session.PromptText);
                model.Session.Escape();
            }

            Assert.True(model.Document.Undo());
            Assert.Equal("GRID", Held(model, handle).Tag);
            Assert.Equal("A", Held(model, handle).TextString);
        }

        [Fact]
        public void Cancel_ChangesNothing()
        {
            MainViewModel model = Drawing(out string handle);
            List<string> shown = Hook(model, dialog => dialog.Tag = "OTHER", CadDialogAction.Cancel);

            Assert.True(model.DoubleClickEditAt(handle));

            Assert.Single(shown);
            Assert.Equal("GRID", Held(model, handle).Tag);
            Assert.True(!model.Document.CanUndo || model.Document.NextUndo.IsEmpty);
        }

        [Fact]
        public void DdEditPickingOne_OpensTheDialog()
        {
            MainViewModel model = Drawing(out string handle);
            List<string> shown = Hook(model);

            model.Execute("DDEDIT");
            model.Session.FeedSelection(new[] { handle });

            Assert.Equal(new[] { "GRID" }, shown);
        }

        /// <summary>
        /// The workspace over a drawing with an attribute definition in model space and another in the block BUBBLE, the
        /// dialog answered in the test.
        /// </summary>
        private CadWorkspace Workspace(out MainViewModel model)
        {
            _ = PackUriHelper.UriSchemePack;
            string path = Path.Combine(_folder.FullPath, "grid.dxf");
            var database = new DxfDatabase("AC1027");
            var bubble = new DxfBlockTableRecord { Name = "BUBBLE" };
            database.BlockTable.Add(bubble);
            bubble.AppendEntity(Grid());
            database.ModelSpace.AppendEntity(Grid());
            database.Save(path);
            model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            var workspace = new CadWorkspace { DataContext = model };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();
            model.ApplySettings(new GlobalSettings { ShowMissingShxDialog = false });
            Assert.True(model.Open(path));
            return workspace;
        }

        /// <summary>
        /// A point where a pick takes an object, the first one from a point to the right: on the definition's default as the
        /// canvas draws it, 100 high from (0, 0).
        /// </summary>
        private static GeoPoint2 FirstPickedPoint(MainViewModel model, CadSpace space, double x, double y)
        {
            PickIndex picked = model.Document.GetPickIndex(space);

            while (picked.Pick(x, y, 0.5).Count == 0)
            {
                x += 1.0;
                Assert.True(x < 5000.0, "Nothing was picked.");
            }

            return new GeoPoint2(x, y);
        }

        /// <summary>Double clicks the definition of the space shown, where it is drawn.</summary>
        private static void DoubleClickTheDefinition(CadWorkspace workspace, MainViewModel model)
        {
            CadCanvas canvas = workspace.CanvasView;
            canvas.Measure(new Size(800, 600));
            canvas.Arrange(new Rect(0, 0, 800, 600));
            canvas.RenderNow();
            model.Execute("ZOOM");
            model.Execute("W");
            model.Execute("-100,-100");
            model.Execute("500,300");
            canvas.RenderNow();
            GeoPoint2 at = FirstPickedPoint(model, model.Space, 0.0, 50.0);
            CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, at.X, at.Y));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void TheCanvasDoubleClick_OpensTheDialog_InTheDrawingAndInTheBlockEditor(bool inBlockEditor)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                List<string> shown = Hook(model, dialog => dialog.Default = "B");

                if (inBlockEditor)
                {
                    model.Execute("-BEDIT");
                    model.Execute("BUBBLE");
                    Assert.NotNull(model.Document.BlockEditor);
                }

                DoubleClickTheDefinition(workspace, model);

                Assert.Equal(new[] { "GRID" }, shown);
                DxfAttributeDefinition edited = model.Space.Block.OfType<DxfAttributeDefinition>().Single();
                Assert.Equal("B", edited.TextString);
            });
        }

        [Fact]
        public void ADoubleClickThroughAViewport_OpensTheDialog()
        {
            string handle = null;
            CanvasViewportDoubleClickTests.OnLayout(
                (database, viewport) =>
                {
                    var definition = new DxfAttributeDefinition(
                        new GeoPoint3(600, 2200, 0),
                        "A",
                        "GRID",
                        "Grid letter",
                        null
                    )
                    {
                        Height = 200.0,
                    };
                    database.ModelSpace.AppendEntity(definition);
                    handle = definition.Handle;
                },
                (model, canvas, viewport) =>
                {
                    List<string> shown = Hook(model, dialog => dialog.Default = "B");
                    // As the workspace wires the canvas.
                    canvas.ObjectDoubleClicked += (s, e) => model.DoubleClickEditAt(e.Handle, e.At, e.Aperture);
                    model.Execute("SELECTIONCYCLING");
                    model.Execute("0");
                    CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 150, 120));
                    Assert.Equal(viewport, canvas.ThroughHandle);
                    canvas.RenderNow();

                    // The view is 3000 high about (2000, 1500) on 150 mm about (150, 100): 20 drawing millimetres to one of paper.
                    GeoPoint2 at = FirstPickedPoint(model, model.Document.ModelSpace, 600.0, 2300.0);
                    CanvasViewportDoubleClickTests.DoubleClick(
                        canvas,
                        CanvasMouseTests.At(canvas, 150 + (at.X - 2000) / 20.0, 100 + (at.Y - 1500) / 20.0)
                    );

                    Assert.Equal(new[] { "GRID" }, shown);
                    Assert.Equal("B", Held(model, handle).TextString);
                }
            );
        }

        [Fact]
        public void TheWindow_ShowsTheThreeValues_WithItsFieldButtonOnForAOneLineDefault()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                MainViewModel model = Drawing(out string handle);
                var dialog = new EditAttributeDefinitionViewModel(
                    new CadAttributeDefinitionEditRequest(model.Document, Held(model, handle))
                )
                {
                    AskField = () => null,
                };
                _ = PackUriHelper.UriSchemePack;
                var window = new EditAttributeDefinitionWindow(dialog);

                Assert.Equal("Edit Attribute Definition", window.Title);
                Assert.Equal(460.0, window.Width);
                Assert.Equal(220.0, window.Height);
                Assert.Same(dialog, window.Model);
                Assert.NotNull(window.Body);
            });
        }
    }
}
