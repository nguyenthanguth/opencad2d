using System;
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
    /// The double click that takes the point clicked to REFEDIT, so that the nested references under it are listed, and the
    /// double click on the words of a multileader, which opens the MTEXT editor.
    /// </summary>
    public sealed class Fp7dDoubleClickTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        /// <summary>A block holding a circle of radius 10 at (100, 0).</summary>
        private static DxfBlockTableRecord Door(DxfDatabase database)
        {
            var door = new DxfBlockTableRecord { Name = "DOOR" };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfCircle(new GeoPoint3(100, 0, 0), GeoVector3.ZAxis, 10));
            return door;
        }

        /// <summary>A drawing SITE with a line along the X axis to 300 and the block DOOR put at the origin, or another drawing in it.</summary>
        private string Site(bool nestedXref)
        {
            var site = new DxfDatabase("AC1027");
            site.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, -50, 0), new GeoPoint3(300, -50, 0)));

            if (nestedXref)
            {
                var inner = new DxfDatabase("AC1027");
                inner.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(100, 0, 0), GeoVector3.ZAxis, 10));
                _folder.Write("inner.dxf", inner);
                site.ModelSpace.AppendEntity(
                    new DxfBlockReference(GeoPoint3.Origin, site.AttachXref(".\\inner.dxf", "INNER"))
                );
            }
            else
            {
                site.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, Door(site)));
            }

            return _folder.Write("site.dxf", site);
        }

        /// <summary>The canvas of a workspace that shows a drawing built by <paramref name="build"/>, zoomed to its extents.</summary>
        private CadCanvas Canvas(out MainViewModel model, Action<DxfDatabase> build, DxfDatabase database = null)
        {
            _ = PackUriHelper.UriSchemePack;
            database = database ?? new DxfDatabase("AC1027");
            build(database);
            database.Extmin = new GeoPoint3(-100, -100, 0);
            database.Extmax = new GeoPoint3(500, 100, 0);
            string path = Path.Combine(_folder.FullPath, "host.dxf");
            database.Save(path);
            model = new MainViewModel { SettingsPath = Path.Combine(_folder.FullPath, "settings.json") };
            var workspace = new CadWorkspace { DataContext = model };
            workspace.Measure(new Size(1600, 960));
            workspace.Arrange(new Rect(0, 0, 1600, 960));
            workspace.UpdateLayout();
            model.ApplySettings(new GlobalSettings { ShowMissingShxDialog = false });
            Assert.True(model.Open(path));

            // The dialog the workspace would show is answered Cancel: a test shows no window.
            model.ShowReferenceEdit = dialog => false;

            // Two references stand over each other in one test: no list of them on the first click, which needs a window.
            model.Execute("SELECTIONCYCLING");
            model.Execute("0");
            CadCanvas canvas = workspace.CanvasView;
            canvas.Measure(new Size(800, 600));
            canvas.Arrange(new Rect(0, 0, 800, 600));
            canvas.RenderNow();
            model.Execute("ZOOM");
            model.Execute("E");
            canvas.RenderNow();
            return canvas;
        }

        /// <summary>The levels and the point the Reference Edit dialog is given.</summary>
        private static Func<string> Listed(MainViewModel model)
        {
            CadRefEditRequest request = null;
            model.Session.UiRequested += (s, e) =>
            {
                if (e.Name == "REFEDIT")
                {
                    request = e.Payload as CadRefEditRequest;
                }
            };
            return () => request == null ? null : string.Join("; ", request.Levels.Select(l => l.Path));
        }

        [Theory]
        [InlineData(false, "site")] // a block of the reference's drawing is not edited in place, typed or double-clicked
        [InlineData(true, "site; site > INNER")]
        public void ADoubleClickOnANestedReference_ListsWhatATypedPickLists(bool nestedXref, string levels)
        {
            string site = Site(nestedXref);
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(site, "site"))
                    )
                );
                Func<string> listed = Listed(model);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 110, 0));

                Assert.Equal("REFEDIT", model.Session.LastCommandName);
                Assert.Equal(levels, listed());

                model.Document.Selection.Set(new string[0]);
                model.StartCommand("REFEDIT");
                model.Session.Feed(new GeoPoint2(110, 0));
                Assert.Equal(levels, listed());
            });
        }

        [Fact]
        public void ADoubleClickOffTheNestedReference_ListsTheOuterReferenceAlone()
        {
            string site = Site(false);
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(site, "site"))
                    )
                );
                Func<string> listed = Listed(model);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 200, -50));

                Assert.Equal("site", listed());
            });
        }

        [Fact]
        public void ADoubleClickOnAMirroredAndScaledReference_ListsTheNestedReferenceWhereItIsDrawn()
        {
            string site = Site(true);
            PythonWindowKit.OnWindowThread(() =>
            {
                // Mirrored in the Y axis and twice as large about (400, 0): the circle at (100, 0) stands at (200, 0), of radius 20.
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(new GeoPoint3(400, 0, 0), database.AttachXref(site, "site"))
                        {
                            ScaleFactors = new GeoVector3(-2, 2, 2),
                        }
                    )
                );
                Func<string> listed = Listed(model);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 180, 0));

                Assert.Equal("site; site > INNER", listed());
            });
        }

        [Fact]
        public void ADoubleClickOnAnArrayedReference_StartsRefeditOnIt_AsATypedPickDoes()
        {
            string site = Site(false);
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                    database.ModelSpace.AppendEntity(
                        new DxfMInsertBlock(GeoPoint3.Origin, database.AttachXref(site, "site"), 2, 1, 200.0, 0.0)
                    )
                );
                Func<string> listed = Listed(model);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 110, 0));
                string doubleClicked = listed();

                model.Document.Selection.Set(new string[0]);
                model.StartCommand("REFEDIT");
                model.Session.Feed(new GeoPoint2(110, 0));

                Assert.Equal("site", doubleClicked);
                Assert.Equal(doubleClicked, listed());
            });
        }

        [Fact]
        public void WhereTwoReferencesOverlap_TheOneTheDoubleClickPickedIsEdited()
        {
            string site = Site(false);
            var other = new DxfDatabase("AC1027");
            other.ModelSpace.AppendEntity(new DxfCircle(new GeoPoint3(100, 0, 0), GeoVector3.ZAxis, 10));
            string plan = _folder.Write("plan.dxf", other);
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                {
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(site, "site"))
                    );
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(plan, "plan"))
                    );
                });
                Func<string> listed = Listed(model);
                string picked = null;
                canvas.ObjectDoubleClicked += (s, e) => picked = e.Handle;

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 110, 0));

                var insert = (DxfBlockReference)model.Document.FindEntity(picked);
                Assert.StartsWith(insert.Name, listed(), StringComparison.Ordinal);
            });
        }

        [Fact]
        public void ADoubleClickOnAReferenceOnALockedLayer_DoesWhatATypedPickDoes()
        {
            string site = Site(true);
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = Canvas(out MainViewModel model, database =>
                    database.ModelSpace.AppendEntity(
                        new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(site, "site"))
                    )
                );
                model.Execute("-LAYER");
                model.Execute("LOCK");
                model.Execute("0");
                model.Execute(string.Empty);
                Func<string> listed = Listed(model);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 110, 0));
                string doubleClicked = listed();

                model.Document.Selection.Set(new string[0]);
                model.StartCommand("REFEDIT");
                model.Session.Feed(new GeoPoint2(110, 0));

                Assert.Equal("site; site > INNER", doubleClicked);
                Assert.Equal(doubleClicked, listed());
            });
        }

        /// <summary>A canvas showing one multileader saying Hello, made from (0, 0) to the point given.</summary>
        private CadCanvas WithLeader(
            out MainViewModel model,
            out string handle,
            string landing,
            Action<MainViewModel> before
        )
        {
            CadCanvas canvas = Canvas(out model, database => { }, CadTemplate.CreateMetric());
            before?.Invoke(model);
            model.Execute("MLEADER");
            model.Execute("0,0");
            model.Execute(landing);
            model.Execute("Hello");
            handle = model.Document.ModelSpace.Block.OfType<DxfMLeader>().Single().Handle;
            model.Document.Selection.Set(new string[0]);
            return canvas;
        }

        /// <summary>Where the editor stands over a multileader's words, as the current annotation scale shows them.</summary>
        private static CadInPlaceEdit Words(MainViewModel model, string handle)
        {
            Assert.True(model.DoubleClickEditAt(handle));
            CadInPlaceEdit edit = model.TextEditor.Edit;
            model.CloseTextEditor(false);
            model.Session.Escape();
            model.Document.Selection.Set(new string[0]);
            return edit;
        }

        /// <summary>A point of the words, <paramref name="along"/> text heights along them from where they are held.</summary>
        private static GeoPoint2 OnWords(CadInPlaceEdit edit, double along)
        {
            double x = along * edit.Height;
            double y = (1 - (edit.Attachment - 1) / 3) * -edit.Height / 2.0;
            double cos = Math.Cos(edit.Rotation);
            double sin = Math.Sin(edit.Rotation);
            return new GeoPoint2(edit.Location.X + x * cos - y * sin, edit.Location.Y + x * sin + y * cos);
        }

        private static void DoubleClickAt(CadCanvas canvas, MainViewModel model, GeoPoint2 at)
        {
            model.Execute("ZOOM");
            model.Execute("E");
            canvas.RenderNow();
            CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, at.X, at.Y));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(Math.PI / 2.0)]
        public void ADoubleClickOnTheWordsOfAMultileader_OpensTheEditor(double rotation)
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = WithLeader(out MainViewModel model, out string handle, "30,20", null);
                var mleader = (DxfMLeader)model.Document.FindEntity(handle);
                DxfMText words = mleader.MText;
                words.Rotation = rotation;
                mleader.MText = words;

                DoubleClickAt(canvas, model, OnWords(Words(model, handle), 2.0));

                Assert.True(model.IsMTextEditorShown);
                Assert.Equal("Hello", model.TextEditor.Edit.Value);
            });
        }

        [Fact]
        public void ADoubleClickOnTheLeaderLine_RunsQuickProperties_AndOpensNoEditor()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = WithLeader(out MainViewModel model, out string handle, "30,20", null);

                DoubleClickAt(canvas, model, new GeoPoint2(15, 10));

                Assert.Equal("QUICKPROPERTIES", model.Session.LastCommandName);
                Assert.False(model.IsMTextEditorShown);
            });
        }

        [Fact]
        public void TheWordsOfAnAnnotativeMultileader_AreHitAsTheCurrentScaleShowsThem()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadCanvas canvas = WithLeader(out MainViewModel model, out string handle, "1000,700", m =>
                {
                    DxfObjectContextCollection scales = m.Document.Database.ObjectContextManager.GetContextCollection(
                        "ACDB_ANNOTATIONSCALES"
                    );

                    foreach (double d in new[] { 50.0, 100.0 })
                    {
                        string name = "1:" + d.ToString("0");

                        if (!scales.HasContext(name))
                        {
                            scales.AddContext(
                                new DxfAnnotationScale
                                {
                                    Name = name,
                                    PaperUnits = 1,
                                    DrawingUnits = d,
                                }
                            );
                        }
                    }

                    CadMLeaderStyleEditor
                        .Find(m.Document.Database, CadMLeaderStyleEditor.Current(m.Document.Database))
                        .Annotative = DxfAnnotativeStates.True;
                    m.Document.Database.Cannoscale = "1:50";
                });
                double at50 = Words(model, handle).Height;
                CadCommandSession session = model.Session;
                session.Start("-OBJECTSCALE");
                session.FeedSelection(new[] { handle });
                session.Feed(string.Empty);
                session.Feed("A");
                session.Feed("1:100");
                session.Feed(string.Empty);
                model.Document.Database.Cannoscale = "1:100";
                CadInPlaceEdit edit = Words(model, handle);
                Assert.Equal(at50 * 2.0, edit.Height, 6);

                // Five heights of 1:50 along the words: past their end at 1:50, on them at 1:100.
                DoubleClickAt(canvas, model, OnWords(edit, 2.5));

                Assert.True(model.IsMTextEditorShown);
                Assert.Equal("Hello", model.TextEditor.Edit.Value);
            });
        }

        /// <summary>The editor over the words of a multileader of width 20.</summary>
        private static MainViewModel Editing(out string handle)
        {
            MainViewModel model = Leader(out DxfMLeader mleader);
            DxfMText words = mleader.MText;
            words.Width = 20.0;
            mleader.MText = words;
            handle = mleader.Handle;
            Assert.True(model.DoubleClickEditAt(handle));
            return model;
        }

        [Fact]
        public void AWidthSetBeforeAHeight_IsWritten_AndAMultileaderTakesNoHeight()
        {
            MainViewModel model = Editing(out string handle);
            CadMTextEditor editor = model.TextEditor.Editor;

            editor.SetFrame(editor.Frame.WithWidth(35.0));
            editor.SetFrame(editor.Frame.WithHeight(30.0));

            Assert.Equal(0.0, editor.Frame.Height);
            model.CloseTextEditor(true);
            model.Session.Escape();
            var mleader = (DxfMLeader)model.Document.FindEntity(handle);
            Assert.Equal(35.0, mleader.MText.Width);
        }

        [Fact]
        public void AHeightAloneInTheEditorOfAMultileader_MakesNoUndoStep()
        {
            MainViewModel model = Editing(out string handle);
            CadMTextEditor editor = model.TextEditor.Editor;
            string before = model.Document.Database.ToText();

            editor.SetFrame(editor.Frame.WithHeight(30.0));
            model.CloseTextEditor(true);
            model.Session.Escape();

            Assert.Equal(before, model.Document.Database.ToText());
            Assert.True(model.Document.NextUndo.IsEmpty || model.Document.NextUndo.Name != "TEXTEDIT");
        }

        [Fact]
        public void FieldColumnsAndMtextHeight_AreGreyForAMultileader()
        {
            MainViewModel model = Editing(out _);
            TextEditorViewModel editor = model.TextEditor;
            model.ShowField = _ => false;

            Assert.False(editor.FieldCommand.CanExecute(null));
            Assert.False(editor.Menu("Editor").Single(i => i.Header.StartsWith("Insert Field")).IsEnabled);
            Assert.All(editor.Menu("Columns").Where(i => i.Header.Length > 0), i => Assert.False(i.IsEnabled));
            Assert.False(editor.Menu("Ruler").Single(i => i.Header.StartsWith("Set Mtext Height")).IsEnabled);
        }

        [Fact]
        public void ADoubleClickThroughAViewport_HitsTheWordsOfAMultileader_AndItsLeaderSeparately()
        {
            CanvasViewportDoubleClickTests.OnLayout(null, (model, canvas, viewport) =>
            {
                // As the workspace wires the canvas.
                canvas.ObjectDoubleClicked += (s, e) => model.DoubleClickEditAt(e.Handle, e.At, e.Aperture);
                model.Execute("SELECTIONCYCLING");
                model.Execute("0");
                CanvasViewportDoubleClickTests.DoubleClick(canvas, CanvasMouseTests.At(canvas, 150, 120));
                Assert.Equal(viewport, canvas.ThroughHandle);
                model.Execute("MLEADER");
                model.Execute("600,2200");
                model.Execute("1000,2600");
                model.Execute("Hello");
                var mleader = model.Document.ModelSpace.Block.OfType<DxfMLeader>().Single();
                mleader.TextHeight = 100.0;
                string handle = mleader.Handle;
                model.Document.Selection.Set(new string[0]);
                CadInPlaceEdit edit = Words(model, handle);
                canvas.RenderNow();

                // A point of the drawing on the paper: the view is 3000 high about (2000, 1500) on 150 mm about (150, 100).
                Point Screen(GeoPoint2 p) =>
                    CanvasMouseTests.At(canvas, 150 + (p.X - 2000) / 20, 100 + (p.Y - 1500) / 20);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, Screen(OnWords(edit, 2.0)));
                Assert.True(model.IsMTextEditorShown);
                model.CloseTextEditor(false);
                model.Session.Escape();
                model.Document.Selection.Set(new string[0]);

                CanvasViewportDoubleClickTests.DoubleClick(canvas, Screen(new GeoPoint2(800, 2400)));
                Assert.False(model.IsMTextEditorShown);
                Assert.Equal("QUICKPROPERTIES", model.Session.LastCommandName);
            });
        }

        private static MainViewModel Leader(out DxfMLeader mleader)
        {
            var model = new MainViewModel();
            model.NewDrawing();
            model.Execute("MLEADER");
            model.Execute("0,0");
            model.Execute("30,20");
            model.Execute("Hello");
            mleader = model.Document.ModelSpace.Block.OfType<DxfMLeader>().Single();
            model.Document.Selection.Set(new string[0]);
            return model;
        }

        [Fact]
        public void ADoubleClickOnAMultileadersWords_OpensTheMTextEditor_AndItsClosingWritesThem()
        {
            MainViewModel model = Leader(out DxfMLeader mleader);
            mleader.TextColor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);

            Assert.True(model.DoubleClickEditAt(mleader.Handle));

            Assert.True(model.IsMTextEditorShown);
            Assert.Equal("TEXTEDIT", model.Session.LastCommandName);
            Assert.Equal("Hello", model.TextEditor.Edit.Value);
            Assert.False(model.TextEditor.MaskCommand.CanExecute(null));
            Assert.Equal(0xFF0000, model.DrawnRgbOf(mleader.Handle));

            model.TextEditor.Editor.Select(0, 5);
            model.TextEditor.Editor.Type("Bye");
            model.CloseTextEditor(true);
            model.Session.Escape();

            Assert.Equal("Bye", mleader.MText.Contents);
            Assert.True(model.Document.Undo());
            // The undo puts the multileader back as another object of the same handle.
            Assert.Equal("Hello", ((DxfMLeader)model.Document.FindEntity(mleader.Handle)).MText.Contents);
        }

        [Fact]
        public void EscInTheEditor_LeavesTheMultileaderAsItWas()
        {
            MainViewModel model = Leader(out DxfMLeader mleader);
            string before = model.Document.Database.ToText();
            Assert.True(model.DoubleClickEditAt(mleader.Handle));

            model.CloseTextEditor(false);

            Assert.False(model.IsMTextEditorShown);
            Assert.Equal(before, model.Document.Database.ToText());
        }

        [Fact]
        public void ADoubleClickOnAMultileaderWithoutWords_RunsQuickProperties()
        {
            MainViewModel model = Leader(out DxfMLeader mleader);
            mleader.ContentType = DxfContentType.NoneContent;

            Assert.True(model.DoubleClickEditAt(mleader.Handle));

            Assert.Equal("QUICKPROPERTIES", model.Session.LastCommandName);
            Assert.False(model.IsMTextEditorShown);
        }
    }
}
