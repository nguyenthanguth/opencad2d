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
    /// A double click on an object, as AutoCAD 2021 runs the "Double Click Actions" of its CUI for the kind of object: PEDIT on a
    /// polyline, SPLINEDIT on a spline, the Hatch Editor tab for a hatch, BEDIT on a block, EATTEDIT on a block with attributes,
    /// REFEDIT on an external reference, TEXTEDIT on an attribute definition, IMAGEADJUST on an image, MLEDIT on a multiline,
    /// and Quick Properties for a line, a circle, an arc, a multileader, a table and the rest of the kinds that list it; the
    /// text, dimension and feature control frame keep their in-place edit. DBLCLKEDIT 0 gives none of it, and nothing happens
    /// while a command runs.
    /// </summary>
    public sealed class DoubleClickActionTests : IDisposable
    {
        private readonly TestFolder _folder = new TestFolder();

        public void Dispose() => _folder.Dispose();

        /// <summary>One of each kind, 200 apart along the X axis in a row or two, the handle of each by name.</summary>
        private MainViewModel Drawing(out Dictionary<string, string> handles)
        {
            var model = new MainViewModel();
            model.NewDrawing();
            DxfDatabase database = model.Document.Database;
            var names = new Dictionary<string, DxfEntity>();

            void Add(string name, DxfEntity entity)
            {
                database.ModelSpace.AppendEntity(entity);
                names[name] = entity;
            }

            Add("line", new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            Add("circle", new DxfCircle(new GeoPoint3(200, 0, 0), GeoVector3.ZAxis, 30));
            Add("arc", new DxfArc(new GeoPoint3(400, 0, 0), GeoVector3.ZAxis, 30, 0.0, Math.PI / 2));

            var lightweight = new DxfPolyline();
            lightweight.AddVertexAt(0, new GeoPoint2(600, 0), 0.0, 0.0, 0.0);
            lightweight.AddVertexAt(1, new GeoPoint2(700, 0), 0.0, 0.0, 0.0);
            lightweight.AddVertexAt(2, new GeoPoint2(700, 50), 0.0, 0.0, 0.0);
            Add("lwpolyline", lightweight);

            Add(
                "polyline2d",
                new DxfPolyline2d(
                    DxfPoly2dType.SimplePoly,
                    new[] { new GeoPoint3(800, 0, 0), new GeoPoint3(900, 0, 0), new GeoPoint3(900, 50, 0) },
                    0.0,
                    false,
                    0.0,
                    0.0,
                    null
                )
            );
            Add(
                "polyline3d",
                new DxfPolyline3d(
                    DxfPoly3dType.SimplePoly,
                    new[] { new GeoPoint3(1000, 0, 0), new GeoPoint3(1100, 0, 10), new GeoPoint3(1100, 50, 20) },
                    false
                )
            );
            Add(
                "spline",
                new DxfSpline(
                    3,
                    false,
                    false,
                    false,
                    new[]
                    {
                        new GeoPoint3(1200, 0, 0),
                        new GeoPoint3(1250, 50, 0),
                        new GeoPoint3(1300, -50, 0),
                        new GeoPoint3(1350, 0, 0),
                    },
                    new[] { 0.0, 0.0, 0.0, 0.0, 1.0, 1.0, 1.0, 1.0 },
                    null,
                    0.0,
                    0.0
                )
            );

            var door = new DxfBlockTableRecord { Name = "DOOR" };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));
            Add("block", new DxfBlockReference(new GeoPoint3(1500, 0, 0), door));

            var tag = new DxfBlockTableRecord { Name = "TAG" };
            database.BlockTable.Add(tag);
            tag.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));
            var tagged = new DxfBlockReference(new GeoPoint3(1700, 0, 0), tag);
            tagged.AttributeCollection.AppendAttribute(
                new DxfAttributeReference(new GeoPoint3(1700, 0, 0), "A1", "ID", null) { Height = 2.5 }
            );
            Add("attributed block", tagged);

            var source = new DxfDatabase("AC1027");
            source.ModelSpace.AppendEntity(new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 10));
            string sitePath = _folder.Write("site.dxf", source);
            DxfBlockTableRecord site = database.AttachXref(sitePath, "site");
            Add("xref", new DxfBlockReference(new GeoPoint3(1900, 0, 0), site));

            Add(
                "attdef",
                new DxfAttributeDefinition(new GeoPoint3(2100, 0, 0), "D", "TITLE", "Title?", null) { Height = 5.0 }
            );
            Add("mleader", new DxfMLeader());
            Add("table", new DxfTable(new GeoPoint3(2300, 0, 0), 2, 2, 10.0, 20.0));

            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(database);
            var definition = new DxfRasterImageDef("logo.png", new GeoVector2(200, 150));
            images.SetAt("logo", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(2600, 0, 0), new GeoVector3(100, 0, 0), new GeoVector3(0, 75, 0));
            Add("image", image);

            Add(
                "mtext",
                new DxfMText
                {
                    Location = new GeoPoint3(2800, 100, 0),
                    TextHeight = 5.0,
                    Width = 100.0,
                    Contents = "WALL",
                }
            );
            // A polygon mesh is a POLYLINE of AutoCAD's table, which PEDIT here does not edit.
            Add("mesh", new DxfPolygonMesh());

            Add("array source", new DxfLine(new GeoPoint3(3200, 200, 0), new GeoPoint3(3210, 200, 0)));
            Add("mark source", new DxfCircle(new GeoPoint3(3400, 200, 0), GeoVector3.ZAxis, 20));

            // A plate 100 by 60 to hatch.
            GeoPoint3[] corners =
            {
                new GeoPoint3(3000, 0, 0),
                new GeoPoint3(3100, 0, 0),
                new GeoPoint3(3100, 60, 0),
                new GeoPoint3(3000, 60, 0),
            };

            for (int i = 0; i < 4; i++)
            {
                database.ModelSpace.AppendEntity(new DxfLine(corners[i], corners[(i + 1) % 4]));
            }

            string path = Path.Combine(_folder.FullPath, "kinds.dxf");
            database.Save(path);
            Assert.True(model.Open(path));
            model.Execute("HATCH");
            model.Execute("3005,5");
            model.Execute(string.Empty);
            Assert.False(model.Session.IsRunning);
            handles = names.ToDictionary(p => p.Key, p => p.Value.Handle);
            handles["hatch"] = model.Document.ModelSpace.Block.OfType<DxfHatch>().Single().Handle;

            // An associative array and a center mark, the two INSERTs of anonymous blocks AutoCAD's table gives Quick Properties.
            model.StartCommand("ARRAYRECT");
            Assert.True(model.Session.FeedSelection(new[] { handles["array source"] }));
            model.Session.Enter();
            model.Session.Enter();
            Assert.False(model.Session.IsRunning);
            handles["array"] = AnonymousInsert(model, handles);
            model.StartCommand("CENTERMARK");
            Assert.True(model.Session.FeedSelection(new[] { handles["mark source"] }));
            model.Session.Enter();
            Assert.False(model.Session.IsRunning);
            handles["center mark"] = AnonymousInsert(model, handles);

            model.Execute("MLINE");
            model.Execute("3200,0");
            model.Execute("3300,0");
            model.Execute(string.Empty);
            Assert.False(model.Session.IsRunning);
            handles["mline"] = model
                .Document.ModelSpace.Block.OfType<DxfEntity>()
                .Single(e => e.DxfName == "MLINE")
                .Handle;
            model.Document.Selection.Set(new string[0]);
            return model;
        }

        /// <summary>The one INSERT of an anonymous block the drawing holds beyond those already named in <paramref name="handles"/>.</summary>
        private static string AnonymousInsert(MainViewModel model, Dictionary<string, string> handles) =>
            model
                .Document.ModelSpace.Block.OfType<DxfBlockReference>()
                .Single(i => i.Name.StartsWith("*U", StringComparison.Ordinal) && !handles.ContainsValue(i.Handle))
                .Handle;

        private static string Last(MainViewModel model) => model.Session.LastCommandName;

        [Theory]
        [InlineData("line")]
        [InlineData("circle")]
        [InlineData("arc")]
        [InlineData("mleader")]
        [InlineData("table")]
        [InlineData("array")]
        [InlineData("center mark")]
        public void ADoubleClickOnAKindThatListsQuickProperties_RunsQuickPropertiesOnIt(string kind)
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            bool shown = false;
            model.Session.UiRequested += (s, e) => shown |= e.Name == "QUICKPROPERTIES";

            Assert.True(model.DoubleClickEditAt(handles[kind]));

            Assert.Equal("QUICKPROPERTIES", Last(model));
            Assert.True(shown);
            Assert.Equal(new[] { handles[kind] }, model.Document.Selection.Handles.ToArray());
        }

        [Theory]
        [InlineData("lwpolyline")]
        [InlineData("polyline2d")]
        [InlineData("polyline3d")]
        public void ADoubleClickOnAPolyline_StartsPedit_OnIt(string kind)
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);

            Assert.True(model.DoubleClickEditAt(handles[kind]));

            Assert.Equal("PEDIT", Last(model));
            Assert.True(model.Session.IsRunning);
            Assert.StartsWith("Enter an option", model.Prompt, StringComparison.Ordinal);
        }

        [Fact]
        public void ADoubleClickOnASpline_StartsSplinedit_OnIt()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);

            Assert.True(model.DoubleClickEditAt(handles["spline"]));

            Assert.Equal("SPLINEDIT", Last(model));
            Assert.True(model.Session.IsRunning);
            Assert.StartsWith("Enter an option", model.Prompt, StringComparison.Ordinal);
        }

        [Fact]
        public void ADoubleClickOnAHatch_ShowsAndSelectsTheHatchEditorTab_OnIt_WithNoCommand()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            Assert.False(model.HatchEditorTab.IsTabVisible);

            Assert.True(model.DoubleClickEditAt(handles["hatch"]));

            Assert.False(model.Session.IsRunning);
            Assert.True(model.HatchEditorTab.IsTabVisible);
            Assert.True(model.HatchTab.IsEditor);
            Assert.Equal(new[] { handles["hatch"] }, model.HatchTab.Handles.ToArray());
            Assert.Same(model.HatchEditorTab, model.SelectedTab);
        }

        [Fact]
        public void ADoubleClickOnAHatch_BringsTheHatchEditorTabBack_WhenAnotherTabWasShowing()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            Assert.True(model.DoubleClickEditAt(handles["hatch"]));
            model.SelectedTab = null;

            Assert.True(model.DoubleClickEditAt(handles["hatch"]));

            Assert.Same(model.HatchEditorTab, model.SelectedTab);
        }

        [Fact]
        public void ADoubleClickOnABlock_StartsBedit_OfferingItsDefinition()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            CadBlockEditRequest request = null;
            model.Session.UiRequested += (s, e) =>
            {
                if (e.Name == "BEDIT")
                {
                    request = e.Payload as CadBlockEditRequest;
                }
            };

            Assert.True(model.DoubleClickEditAt(handles["block"]));

            Assert.Equal("BEDIT", Last(model));
            Assert.NotNull(request);
            Assert.Equal("DOOR", request.Name);
        }

        [Fact]
        public void ADoubleClickOnABlock_WithBLOCKEDITLOCKOn_OpensProperties_NotTheBlockEditor()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            model.Execute("BLOCKEDITLOCK");
            model.Execute("1");

            bool shown = false;
            model.Session.UiRequested += (s, e) => shown |= e.Name == "PROPERTIES";

            Assert.True(model.DoubleClickEditAt(handles["block"]));

            Assert.Equal("PROPERTIES", Last(model));
            Assert.True(shown);
            Assert.Null(model.Document.BlockEditor);
        }

        [Fact]
        public void ADoubleClickOnABlockWithAttributes_StartsEatteditOnIt()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            string asked = null;
            model.Session.UiRequested += (s, e) =>
            {
                if (e.Name == "EATTEDIT")
                {
                    asked = e.Name;
                }
            };

            Assert.True(model.DoubleClickEditAt(handles["attributed block"]));

            Assert.Equal("EATTEDIT", Last(model));
            Assert.Equal("EATTEDIT", asked);
        }

        [Fact]
        public void ADoubleClickOnAnExternalReference_StartsRefeditOnIt()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            CadRefEditRequest request = null;
            model.Session.UiRequested += (s, e) =>
            {
                if (e.Name == "REFEDIT")
                {
                    request = e.Payload as CadRefEditRequest;
                }
            };

            Assert.True(model.DoubleClickEditAt(handles["xref"]));

            Assert.Equal("REFEDIT", Last(model));
            Assert.NotNull(request);
            Assert.Contains(request.Levels, l => l.IsExternalReference && l.Name == "site");
        }

        [Fact]
        public void ADoubleClickOnAnAttributeDefinition_StartsTextedit_OnIt()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            string shown = null;
            model.Session.UiRequested += (s, e) =>
            {
                if (e.Name == "PROPERTIES")
                {
                    shown = string.Join(",", model.Document.Selection.Handles);
                }
            };

            Assert.True(model.DoubleClickEditAt(handles["attdef"]));

            // TEXTEDIT has no dialog for an attribute definition here: it shows Properties, the definition selected.
            Assert.Equal("TEXTEDIT", Last(model));
            Assert.Equal(handles["attdef"], shown);
        }

        [Fact]
        public void ADoubleClickOnAMultiline_StartsMledit()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            bool asked = false;
            model.Session.UiRequested += (s, e) => asked |= e.Name == "MLEDIT";

            Assert.True(model.DoubleClickEditAt(handles["mline"]));

            Assert.Equal("MLEDIT", Last(model));
            Assert.True(asked);
        }

        [Theory]
        [InlineData("array")]
        [InlineData("center mark")]
        public void ADoubleClickOnAnArrayOrACenterMark_NeverOpensTheBlockEditor(string kind)
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            string block = ((DxfBlockReference)model.Document.FindEntity(handles[kind])).Name;
            Assert.StartsWith("*U", block, StringComparison.Ordinal);

            Assert.True(model.DoubleClickEditAt(handles[kind]));

            Assert.Equal("QUICKPROPERTIES", Last(model));
            Assert.Null(model.Document.BlockEditor);
        }

        [Theory]
        [InlineData("block", true)]
        [InlineData("array", false)]
        [InlineData("center mark", false)]
        public void TheRightClickMenu_OffersTheBlockEditor_OnlyForABlockAndNotForAnArrayOrACenterMark(
            string kind,
            bool offered
        )
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            model.Document.Selection.Set(new[] { handles[kind] });

            bool found = HasItem(model.CanvasMenu(), "Block Editor");

            Assert.Equal(offered, found);
        }

        private static bool HasItem(IEnumerable<CadMenuItemViewModel> items, string header) =>
            items != null && items.Any(i => i.Header == header || (i.Items != null && HasItem(i.Items, header)));

        [Fact]
        public void ADoubleClickOnAnImage_StartsImageadjust_OnIt()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            bool asked = false;
            model.Session.UiRequested += (s, e) => asked |= e.Name == "IMAGEADJUST";

            Assert.True(model.DoubleClickEditAt(handles["image"]));

            Assert.Equal("IMAGEADJUST", Last(model));
            Assert.True(asked);
        }

        [Fact]
        public void ADoubleClickOnAnMText_StillEditsItInPlace()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);

            Assert.True(model.DoubleClickEditAt(handles["mtext"]));

            Assert.Equal("TEXTEDIT", Last(model));
            Assert.NotNull(model.Session.Prompt?.InPlace);
        }

        [Fact]
        public void ADoubleClick_WhileACommandRuns_DoesNothing()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            model.StartCommand("LINE");
            Assert.True(model.Session.IsRunning);

            Assert.False(model.DoubleClickEditAt(handles["lwpolyline"]));
            Assert.False(model.DoubleClickEditAt(handles["hatch"]));
            Assert.False(model.DoubleClickEditAt(handles["line"]));

            Assert.Equal("LINE", Last(model));
            Assert.True(model.Session.IsRunning);
            Assert.Empty(model.Document.Selection.Handles);
            Assert.False(model.HatchEditorTab.IsTabVisible);
        }

        [Fact]
        public void ADoubleClickOnAKindWithNoCommand_LeavesTheSelectionAsItWas()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            model.Document.Selection.Set(new[] { handles["line"], handles["circle"] });

            // A mesh has no command here.
            Assert.False(model.DoubleClickEditAt(handles["mesh"]));

            Assert.Equal(
                new[] { handles["circle"], handles["line"] }.OrderBy(h => h, StringComparer.OrdinalIgnoreCase),
                model.Document.Selection.Handles.OrderBy(h => h, StringComparer.OrdinalIgnoreCase)
            );
        }

        [Fact]
        public void ADoubleClickOnABlock_InTheBlockEditor_IsRefusedWithTheSelectionKept()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            Assert.True(model.Document.OpenBlockEditor("DOOR").Succeeded);
            DxfEntity inside = model.Document.BlockEditor.Space.Block.OfType<DxfEntity>().First();
            model.Document.Selection.Set(new[] { inside.Handle });

            Assert.False(model.DoubleClickEditAt(handles["block"]));

            Assert.Equal(new[] { inside.Handle }, model.Document.Selection.Handles.ToArray());
            Assert.Equal(CadBlockEditor.NotAllowed, model.Session.History.Last());
        }

        [Fact]
        public void ADoubleClickOnAKindWithNoAction_DoesNothing()
        {
            MainViewModel model = Drawing(out Dictionary<string, string> handles);
            string before = Last(model);

            Assert.False(model.DoubleClickEditAt(handles["mesh"]));
            Assert.False(model.DoubleClickEditAt("FFFF"));

            Assert.Equal(before, Last(model));
            Assert.False(model.Session.IsRunning);
        }

        private CadWorkspace Workspace(out MainViewModel model)
        {
            _ = PackUriHelper.UriSchemePack;
            string path = Path.Combine(_folder.FullPath, "kinds.dxf");
            var database = new DxfDatabase("AC1027");
            var plate = new DxfPolyline();
            plate.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            plate.AddVertexAt(1, new GeoPoint2(100, 0), 0.0, 0.0, 0.0);
            plate.AddVertexAt(2, new GeoPoint2(100, 50), 0.0, 0.0, 0.0);
            database.ModelSpace.AppendEntity(plate);
            database.Extmin = new GeoPoint3(0, 0, 0);
            database.Extmax = new GeoPoint3(100, 50, 0);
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

        [Fact]
        public void TheCanvasDoubleClick_OnAPolyline_StartsPedit_ButNotWithDBLCLKEDITOff()
        {
            PythonWindowKit.OnWindowThread(() =>
            {
                CadWorkspace workspace = Workspace(out MainViewModel model);
                CadCanvas canvas = workspace.CanvasView;
                canvas.Measure(new Size(800, 600));
                canvas.Arrange(new Rect(0, 0, 800, 600));
                canvas.RenderNow();
                model.Execute("ZOOM");
                model.Execute("E");
                canvas.RenderNow();
                // The upright leg of the polyline, from 100,0 to 100,50, short of its middle grip.
                Point onThePolyline = CanvasMouseTests.At(canvas, 100, 10);

                model.Execute("DBLCLKEDIT");
                model.Execute("0");
                CanvasViewportDoubleClickTests.DoubleClick(canvas, onThePolyline);
                Assert.NotEqual("PEDIT", model.Session.LastCommandName);
                Assert.False(model.Session.IsRunning);

                model.Execute("DBLCLKEDIT");
                model.Execute("1");
                model.ClearSelection();
                CanvasViewportDoubleClickTests.DoubleClick(canvas, onThePolyline);

                Assert.Equal("PEDIT", model.Session.LastCommandName);
                Assert.True(model.Session.IsRunning);
            });
        }
    }
}
