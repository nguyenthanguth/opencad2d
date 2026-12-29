using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;
using Xunit;
using Circle = OpenCAD2D.DatabaseServices.Circle;
using Line = OpenCAD2D.DatabaseServices.Line;
using Polyline = OpenCAD2D.DatabaseServices.Polyline;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Overrules of drawing: what is looked at is as they draw it, what is picked and measured stays the object's own. The
    /// behaviour is as AutoCAD 2021's console drew it (m23/ACAD.md).
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class OverruleTests : Drawings
    {
        private sealed class Drawer : DrawableOverrule
        {
            public Func<Drawable, WorldDraw, Drawer, bool> World { get; set; }

            public Action<Drawable, ViewportDraw> View { get; set; }

            public Action<Drawable, DrawableTraits> Traits { get; set; }

            public List<string> Calls { get; } = new();

            public string Name { get; set; } = "a";

            public List<string> Order { get; set; }

            public bool Applies { get; set; } = true;

            public Action Asking { get; set; }

            public int Asked { get; private set; }

            public override bool IsApplicable(RXObject overruledSubject)
            {
                Asked++;
                Asking?.Invoke();
                return Applies;
            }

            public bool Base(Drawable d, WorldDraw wd) => base.WorldDraw(d, wd);

            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                Calls.Add(((Entity)drawable).Handle.ToString());
                Order?.Add(Name);
                return World == null ? base.WorldDraw(drawable, wd) : World(drawable, wd, this);
            }

            public override void ViewportDraw(Drawable drawable, ViewportDraw vd) => View?.Invoke(drawable, vd);

            public override int SetAttributes(Drawable drawable, DrawableTraits traits)
            {
                int flags = base.SetAttributes(drawable, traits);
                Traits?.Invoke(drawable, traits);
                return flags;
            }
        }

        private readonly List<(RXClass, Overrule)> _added = new();

        public override void Dispose()
        {
            foreach ((RXClass target, Overrule overrule) in _added)
            {
                Overrule.RemoveOverrule(target, overrule);
            }

            Overrule.Overruling = true;
            base.Dispose();
        }

        private Drawer Add(Drawer overrule, Type target = null, bool last = false)
        {
            RXClass of = RXObject.GetClass(target ?? typeof(Line));
            Overrule.AddOverrule(of, overrule, last);
            _added.Add((of, overrule));
            return overrule;
        }

        private IReadOnlyList<DisplayItem2> Shown() => Document.GetShownDisplay(Document.ModelSpace).Items.ToList();

        private IReadOnlyList<DisplayItem2> Own() => Document.GetDisplay(Document.ModelSpace).Items.ToList();

        private static string Hex(ObjectId id) => id.Handle.ToString();

        private static int Rgb(DisplayItem2 item) => item.Style.Rgb;

        private static bool Draws(Drawable d, WorldDraw wd, Drawer me) => me.Base(d, wd);

        [Fact]
        public void WithNoOverruleTheListShownIsTheListOfTheObjects()
        {
            Append(Db, NewLine(0));
            Assert.Same(Document.GetDisplay(Document.ModelSpace), Document.GetShownDisplay(Document.ModelSpace));
            Assert.Same(Document.GetPickIndex(Document.ModelSpace), Document.GetShownIndex(Document.ModelSpace));
        }

        [Fact]
        public void WhatAnOverruleDrawsIsShownUnderTheObjectsHandle_AndNeitherPickedNorInTheExtents()
        {
            ObjectId id = Append(Db, NewLine(0));
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        me.Base(d, wd);
                        wd.Geometry.Circle(new Point3d(5, 0, 0), 100, Vector3d.ZAxis);
                        return true;
                    },
                }
            );

            Assert.Equal(2, Shown().Count);
            Assert.All(Shown(), i => Assert.Equal(Hex(id), i.Handle));
            Assert.Single(Own());
            Assert.Equal(10.0, Document.GetDisplay(Document.ModelSpace).Bounds.Width, 6);
            Assert.Equal(200.0, Document.GetShownDisplay(Document.ModelSpace).Bounds.Width, 6);
            Assert.Empty(Document.GetPickIndex(Document.ModelSpace).Pick(5, 100, 1));
        }

        [Fact]
        public void WithoutTheBaseTheObjectIsNotShown_AndIsAgainAfterRemoveOverrule()
        {
            Append(Db, NewLine(0));
            var hide = Add(new Drawer { World = (d, wd, me) => true });

            Assert.Empty(Shown());
            Assert.Single(Own());

            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), hide);
            Assert.Single(Shown());
            Assert.Same(Document.GetDisplay(Document.ModelSpace), Document.GetShownDisplay(Document.ModelSpace));
        }

        [Fact]
        public void OnlyWhatAnEditChangedIsAskedAgain()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId second = Append(Db, NewLine(1));
            Drawer drawer = Add(new Drawer());

            Shown();
            Assert.Equal(new[] { Hex(first), Hex(second) }, drawer.Calls);
            drawer.Calls.Clear();
            Shown();
            Assert.Empty(drawer.Calls);

            Change(Db, second, l => l.ColorIndex = 3);
            Assert.Equal(2, Shown().Count);
            Assert.Equal(new[] { Hex(second) }, drawer.Calls);
            drawer.Calls.Clear();

            ObjectId third = Append(Db, NewLine(2));
            Assert.Equal(3, Shown().Count);
            Assert.Equal(new[] { Hex(third) }, drawer.Calls);
            drawer.Calls.Clear();

            Document.Undo();
            Assert.Equal(2, Shown().Count);
            Assert.Empty(drawer.Calls);

            Document.Redo();
            Assert.Equal(3, Shown().Count);
            Assert.Equal(new[] { Hex(third) }, drawer.Calls);
        }

        [Fact]
        public void TraitsSetBeforeTheBaseHoldForTheObjectsOwnDrawing_AndForTheShapes()
        {
            ObjectId id = Append(Db, NewLine(0));
            Change(Db, id, l => l.ColorIndex = 3);
            var seen = new List<string>();
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        seen.Add($"{wd.SubEntityTraits.Color} {wd.SubEntityTraits.FillType}");
                        wd.SubEntityTraits.Color = 1;
                        me.Base(d, wd);
                        wd.Geometry.WorldLine(new Point3d(0, 5, 0), new Point3d(10, 5, 0));
                        wd.SubEntityTraits.Color = 5;
                        wd.Geometry.WorldLine(new Point3d(0, 6, 0), new Point3d(10, 6, 0));
                        return true;
                    },
                }
            );

            Assert.Equal(new[] { 0xFF0000, 0xFF0000, 0x0000FF }, Shown().Select(Rgb));
            Assert.Equal(new[] { "3 FillNever" }, seen);
            Assert.Equal(0x00FF00, Rgb(Own()[0]));
        }

        [Fact]
        public void ShapesTakeTheLookOfTheObject_AndSetAttributesChangesItsColour()
        {
            ObjectId id = Append(Db, NewLine(0));
            Change(Db, id, l => l.ColorIndex = 3);
            Drawer drawer = Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        wd.Geometry.WorldLine(new Point3d(0, 5, 0), new Point3d(10, 5, 0));
                        return true;
                    },
                }
            );
            Assert.Equal(0x00FF00, Rgb(Assert.Single(Shown())));

            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), drawer);
            Add(new Drawer { Traits = (d, t) => t.Color = 1 });
            Assert.Equal(0xFF0000, Rgb(Assert.Single(Shown())));
            Assert.Equal(3, Read<Line>(Db, id, l => l).ColorIndex);
        }

        [Fact]
        public void TheChainIsAskedLastAddedFirst_AtLastAtTheEnd_AndClassesDoNotOrderIt()
        {
            Append(Db, NewLine(0));
            var order = new List<string>();
            Add(new Drawer { Name = "a", Order = order });
            Add(new Drawer { Name = "b", Order = order }, typeof(Entity));
            Add(new Drawer { Name = "z", Order = order }, typeof(Curve), last: true);

            Assert.Single(Shown());
            Assert.Equal(new[] { "b", "a", "z" }, order);
        }

        [Fact]
        public void AnOverruleOfAClassTakesTheClassesBelowOnly()
        {
            Append(Db, NewLine(0));
            Append(Db, new Circle(Point3d.Origin, Vector3d.ZAxis, 1));
            Drawer drawer = Add(new Drawer { World = (d, wd, me) => true }, typeof(Circle));

            Assert.Single(Shown());
            Assert.Single(drawer.Calls);
        }

        [Fact]
        public void TheFiltersTakeWhatAutoCadsDo()
        {
            ObjectId line = Append(Db, NewLine(0));
            ObjectId circle = Append(Db, new Circle(Point3d.Origin, Vector3d.ZAxis, 1));
            Drawer drawer = Add(new Drawer(), typeof(Entity));
            RXClass overrules = RXObject.GetClass(typeof(DrawableOverrule));
            bool Has(ObjectId id)
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                return Overrule.HasOverrule(tr.GetObject(id, OpenMode.ForRead), overrules);
            }

            Assert.Equal("AcGiDrawableOverrule", overrules.Name);
            Assert.Equal((true, true), (Has(line), Has(circle)));
            drawer.SetIdFilter(new[] { line });
            Assert.Equal((true, false), (Has(line), Has(circle)));
            drawer.SetIdFilter(Array.Empty<ObjectId>());
            Assert.Equal((false, false), (Has(line), Has(circle)));
            Assert.Throws<ArgumentNullException>(() => drawer.SetIdFilter(null));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var apps = (RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForWrite);
                var app = new RegAppTableRecord { Name = "M23APP" };
                apps.Add(app);
                tr.AddNewlyCreatedDBObject(app, true);
                var entity = (Entity)tr.GetObject(circle, OpenMode.ForWrite);
                entity.XData = new ResultBuffer(new TypedValue(1001, "M23APP"), new TypedValue(1000, "x"));
                var held = (Entity)tr.GetObject(line, OpenMode.ForWrite);
                held.CreateExtensionDictionary();
                var dictionary = (DBDictionary)tr.GetObject(held.ExtensionDictionary, OpenMode.ForWrite);
                var record = new Xrecord();
                dictionary.SetAt("M23KEY", record);
                tr.AddNewlyCreatedDBObject(record, true);
                tr.Commit();
            }

            drawer.SetXDataFilter("m23app");
            Assert.Equal((false, true), (Has(line), Has(circle)));
            drawer.SetXDataFilter(null);
            Assert.Equal((false, false), (Has(line), Has(circle)));
            drawer.SetExtensionDictionaryEntryFilter("M23KEY");
            Assert.Equal((true, false), (Has(line), Has(circle)));
            drawer.Applies = false;
            drawer.SetNoFilter();
            Assert.Equal((true, true), (Has(line), Has(circle)));
            Assert.Equal(0, drawer.Asked);
            drawer.SetCustomFilter();
            Assert.Equal((false, false), (Has(line), Has(circle)));
            Assert.Equal(2, drawer.Asked);
        }

        [Fact]
        public void AddOverruleRefusesTheSameTwice_AndRemoveOfWhatIsNotThereIsNothing()
        {
            var drawer = Add(new Drawer());
            RXClass line = RXObject.GetClass(typeof(Line));

            var refused = Assert.Throws<OpenCAD2D.Runtime.Exception>(() => Overrule.AddOverrule(line, drawer, false));
            Assert.Equal(ErrorStatus.DuplicateKey, refused.ErrorStatus);
            Overrule.RemoveOverrule(line, drawer);
            Overrule.RemoveOverrule(line, drawer);
            Assert.Throws<ArgumentNullException>(() => Overrule.AddOverrule(null, drawer, false));
            Assert.Throws<ArgumentNullException>(() => Overrule.AddOverrule(line, null, false));
        }

        [Fact]
        public void OverrulingFalseStopsThemAll()
        {
            Append(Db, NewLine(0));
            Add(new Drawer { World = (d, wd, me) => true });
            Assert.Empty(Shown());
            Overrule.Overruling = false;
            Assert.Single(Shown());
            Overrule.Overruling = true;
            Assert.Empty(Shown());
        }

        [Fact]
        public void ViewportDrawIsAskedWhereWorldDrawGivesFalse()
        {
            Append(Db, NewLine(0));
            double pixels = 0;
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        me.Base(d, wd);
                        return false;
                    },
                    View = (d, vd) =>
                    {
                        pixels = vd.Viewport.GetNumPixelsInUnitSquare(Point3d.Origin).X;
                        vd.Geometry.WorldLine(new Point3d(0, 3, 0), new Point3d(1, 3, 0));
                    },
                }
            );

            Assert.Equal(2, Shown().Count);
            Assert.True(pixels > 0);
        }

        [Fact]
        public void TheOverruleOfAnEntityOfABlockIsAskedForEachInsertOfIt()
        {
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "B1" };
                blocks.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                var line = new Line(Point3d.Origin, new Point3d(10, 10, 0));
                block.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
                BlockTableRecord space = Space(tr, Db, OpenMode.ForWrite);

                foreach (double x in new[] { 200.0, 300.0 })
                {
                    var insert = new BlockReference(new Point3d(x, 0, 0), block.ObjectId);
                    space.AppendEntity(insert);
                    tr.AddNewlyCreatedDBObject(insert, true);
                }

                tr.Commit();
            }

            var nested = new List<bool>();
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        nested.Add(wd.Context.IsNesting);
                        me.Base(d, wd);
                        wd.Geometry.WorldLine(Point3d.Origin, new Point3d(0, 1, 0));
                        return true;
                    },
                }
            );

            IReadOnlyList<DisplayItem2> shown = Shown();
            Assert.Equal(new[] { true, true }, nested);
            Assert.Equal(4, shown.Count);
            Assert.Equal(new[] { 200.0, 200.0, 300.0, 300.0 }, shown.Select(i => i.Bounds.MinX));
            Assert.Equal(2, shown.Select(i => i.Handle).Distinct().Count());
        }

        [Fact]
        public void AnEntityOnALayerFrozenOrInvisibleIsNotAsked()
        {
            ObjectId hidden = Append(Db, NewLine(0));
            Change(Db, hidden, l => l.Visible = false);
            Drawer drawer = Add(new Drawer());
            Assert.Empty(Shown());
            Assert.Empty(drawer.Calls);
        }

        [Fact]
        public void AnExceptionIsWrittenOnce_AndTheObjectShownAsItIs()
        {
            Append(Db, NewLine(0));
            Append(Db, NewLine(1));
            Add(new Drawer { World = (d, wd, me) => throw new InvalidOperationException("boom") });

            Assert.Equal(2, Shown().Count);
            Assert.Single(Session.History, l => l.Contains("boom", StringComparison.Ordinal));
        }

        [Fact]
        public void AWriteToTheDrawingInWorldDrawIsRefused_AndTheDrawingStays()
        {
            ObjectId first = Append(Db, NewLine(0));
            ObjectId other = Append(Db, NewLine(1));
            var refusals = new List<ErrorStatus>();
            void Try(Action write)
            {
                try
                {
                    write();
                }
                catch (OpenCAD2D.Runtime.Exception e)
                {
                    refusals.Add(e.ErrorStatus);
                }
            }

            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        if (refusals.Count == 0)
                        {
                            Try(() =>
                            {
                                ((Entity)d).UpgradeOpen();
                                ((Entity)d).ColorIndex = 2;
                            });
                            Try(() => Append(Db, NewLine(7)));
                            Try(() => Change(Db, other, l => l.ColorIndex = 2));
                        }

                        return me.Base(d, wd);
                    },
                }
            );
            byte[] before = State();

            Assert.Equal(2, Shown().Count);
            Assert.Equal(3, refusals.Count);
            Assert.All(refusals, r => Assert.Equal(ErrorStatus.WasNotifying, r));
            Assert.Equal(before, State());
            Change(Db, first, l => l.ColorIndex = 1);
        }

        [Fact]
        public void EscStopsAToolThatDrawsWithoutEnd()
        {
            Append(Db, NewLine(0));
            Append(Db, NewLine(1));
            int shapes = 0;
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        while (true)
                        {
                            shapes++;
                            wd.Geometry.WorldLine(Point3d.Origin, new Point3d(1, 0, 0));
                        }
                    },
                }
            );
            CadDrawOverrules.EscapeAsked = () => shapes >= 1000;

            try
            {
                IReadOnlyList<DisplayItem2> shown = Shown();
                Assert.InRange(shapes, 1000, 1300);
                // The second line is shown as it is.
                Assert.True(shown.Count <= shapes + 2);
            }
            finally
            {
                CadDrawOverrules.EscapeAsked = null;
            }
        }

        [Fact]
        public void TenThousandShapesOfOneObjectAreShown()
        {
            Append(Db, NewLine(0));
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        for (int i = 0; i < 10000; i++)
                        {
                            wd.Geometry.WorldLine(new Point3d(i, 0, 0), new Point3d(i, 1, 0));
                        }

                        return true;
                    },
                }
            );

            Assert.Equal(10000, Shown().Count);
        }

        [Fact]
        public void APipeAlongAPolyline_FilledShapes_AndTextsHidden()
        {
            var path = new Polyline();
            path.AddVertexAt(0, new Point2d(0, 0), 0, 0, 0);
            path.AddVertexAt(1, new Point2d(100, 0), 0, 0, 0);
            path.AddVertexAt(2, new Point2d(100, 50), 0, 0, 0);
            ObjectId pipe = Append(Db, path);
            var text = new DBText
            {
                Position = new Point3d(0, 20, 0),
                Height = 5,
                TextString = "hidden",
            };
            Append(Db, text);
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        var run = (Polyline)d;

                        for (int i = 0; i < run.NumberOfVertices; i++)
                        {
                            wd.Geometry.Circle(run.GetPoint3dAt(i), 3, Vector3d.ZAxis);
                        }

                        wd.SubEntityTraits.FillType = FillType.FillAlways;
                        wd.Geometry.Polygon(
                            new Point3dCollection { Point3d.Origin, new Point3d(4, 0, 0), new Point3d(4, 4, 0) }
                        );
                        return me.Base(d, wd);
                    },
                },
                typeof(Polyline)
            );
            Add(new Drawer { World = (d, wd, me) => true }, typeof(DBText));

            IReadOnlyList<DisplayItem2> shown = Shown();
            Assert.All(shown, i => Assert.Equal(Hex(pipe), i.Handle));
            Assert.Single(shown.OfType<DisplayFill2>());
            Assert.Equal(-3.0, Document.GetShownDisplay(Document.ModelSpace).Bounds.MinX, 6);
            Assert.Equal(2, Own().Count);
        }

        [Fact]
        public void APlotListAndALayoutsViewportShowWhatTheOverruleDraws()
        {
            Append(Db, NewLine(0));
            Add(new Drawer { World = (d, wd, me) => true });

            Assert.Empty(Document.GetPlotDisplay(Document.ModelSpace, false).Items);
            Assert.Single(Own());
        }

        [Fact]
        public void APictureShowsWhatTheOverruleDraws()
        {
            Append(Db, NewLine(0));
            Add(new Drawer { Traits = (d, t) => t.Color = 1 });
            OpenCAD2D.CadRenderImage picture = OpenCAD2D.CadRender.Draw(
                Document,
                new OpenCAD2D.CadRenderOptions { Width = 200 }
            );
            int red = 0;

            for (int i = 0; i < picture.Rgb.Length; i += 3)
            {
                red += picture.Rgb[i] > 180 && picture.Rgb[i + 1] < 80 && picture.Rgb[i + 2] < 80 ? 1 : 0;
            }

            Assert.InRange(red, 100, 2000);
        }

        [Fact]
        public void ALayoutsViewportShowsModelSpaceAsTheOverruleDrawsIt_AlsoAfterAnEdit()
        {
            CadSpace layout = Document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeometryHelper.Geometry.GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            layout.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeometryHelper.Geometry.GeoPoint2(0, 0);
            viewport.ViewHeight = 100;
            viewport.On = true;
            ObjectId id = Append(Db, NewLine(0));
            Add(new Drawer());
            int Inside() =>
                Document.GetShownDisplay(layout).Items.OfType<DisplayViewport2>().Single().Model.Items.Count;

            Assert.Equal(1, Inside());
            Overrule.RemoveOverrule(RXObject.GetClass(typeof(Line)), _added[0].Item2);
            Add(new Drawer { World = (d, wd, me) => wd.SubEntityTraits.Color != 3 || me.Base(d, wd) });
            Assert.Equal(0, Inside());
            Change(Db, id, l => l.ColorIndex = 3);
            Assert.Equal(1, Inside());
            Change(Db, id, l => l.ColorIndex = 4);
            Assert.Equal(0, Inside());
            // Picking reads the model as it is.
            Assert.Single(Document.GetDisplay(layout).Items.OfType<DisplayViewport2>().Single().Model.Items);
        }

        [Fact]
        public void AViewportWithItsOwnLayerColourShowsModelSpaceAsTheOverruleDrawsIt()
        {
            CadSpace layout = Document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeometryHelper.Geometry.GeoPoint3(100, 100, 0),
                Width = 100,
                Height = 100,
            };
            layout.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeometryHelper.Geometry.GeoPoint2(0, 0);
            viewport.ViewHeight = 100;
            viewport.On = true;
            Append(Db, NewLine(0));
            Document.Database.LayerTable["0"].GetViewportOverrides(viewport).Color = DxfColor.FromColorIndex(
                DxfColorMethod.ByAci,
                5
            );
            Add(new Drawer { World = (d, wd, me) => true });
            Document.Regen();

            Assert.Empty(Document.GetShownDisplay(layout).Items.OfType<DisplayViewport2>().Single().Model.Items);
            // The list of the objects themselves has the line, in the viewport's colour.
            Assert.Equal(
                0x0000FF,
                Rgb(Assert.Single(Document.GetDisplay(layout).Items.OfType<DisplayViewport2>().Single().Model.Items))
            );
        }

        [Fact]
        public void TurningTheObjectsLayerOffTakesAwayShapesDrawnOnAnother()
        {
            ObjectId marks;
            ObjectId runs;
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var first = new LayerTableRecord { Name = "MARKS" };
                var second = new LayerTableRecord { Name = "RUNS" };
                marks = layers.Add(first);
                runs = layers.Add(second);
                tr.AddNewlyCreatedDBObject(first, true);
                tr.AddNewlyCreatedDBObject(second, true);
                tr.Commit();
            }

            ObjectId id = Append(Db, NewLine(0));
            Change(Db, id, l => l.LayerId = runs);
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        wd.SubEntityTraits.Layer = marks;
                        wd.Geometry.WorldLine(Point3d.Origin, new Point3d(1, 1, 0));
                        return true;
                    },
                }
            );
            Assert.Single(Shown());

            // The command of the app, which mends the list where the entity read the layer.
            Tool.Type(Session, "-LAYER", "_OFF", "RUNS", "");
            Assert.Contains(Document.Database.LayerTable, l => l.Name == "RUNS" && l.IsOff);
            Assert.Empty(Shown());
        }

        [Fact]
        public void AnEntityOfAReferencedDrawingIsAskedAsItself_AndStaysShown()
        {
            string file = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "m23x-" + Guid.NewGuid().ToString("N") + ".dxf"
            );
            var other = new DxfDatabase("AC1032");
            var drawn = new DxfLine(
                new GeometryHelper.Geometry.GeoPoint3(0, 0, 0),
                new GeometryHelper.Geometry.GeoPoint3(0, 10, 0)
            );
            other.ModelSpace.AppendEntity(drawn);
            other.Save(file);

            try
            {
                Tool.Type(Session, "-XREF", "A", file, "300,0", "", "", "");
                var seen = new List<string>();
                Add(
                    new Drawer
                    {
                        World = (d, wd, me) =>
                        {
                            var line = (Line)d;
                            using Transaction tr = line.Database.TransactionManager.StartTransaction();
                            var held = (Line)tr.GetObject(line.ObjectId, OpenMode.ForRead);
                            seen.Add($"{line.Database == Db} {held.EndPoint.Y} {wd.Context.Database == line.Database}");
                            wd.SubEntityTraits.Color = 1;
                            return me.Base(d, wd);
                        },
                    }
                );

                DisplayItem2 item = Assert.Single(Shown());
                Assert.Equal(new[] { "False 10 True" }, seen);
                Assert.Equal(0xFF0000, Rgb(item));
                Assert.Equal(300.0, item.Bounds.MinX, 6);
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        [Fact]
        public void AChangeOfTheLayerOfAFillDrawsTheObjectAgain()
        {
            ObjectId marks;
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var layers = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var record = new LayerTableRecord { Name = "MARKS" };
                marks = layers.Add(record);
                tr.AddNewlyCreatedDBObject(record, true);
                tr.Commit();
            }

            Append(Db, NewLine(0));
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        wd.SubEntityTraits.Layer = marks;
                        wd.SubEntityTraits.Color = 256;
                        wd.SubEntityTraits.FillType = FillType.FillAlways;
                        wd.Geometry.Polygon(
                            new Point3dCollection { Point3d.Origin, new Point3d(4, 0, 0), new Point3d(4, 4, 0) }
                        );
                        return true;
                    },
                }
            );
            Assert.Equal(0xFFFFFF, Rgb(Assert.Single(Shown().OfType<DisplayFill2>())));

            Tool.Type(Session, "-LAYER", "_COLOR", "3", "MARKS", "");
            Assert.Equal(0x00FF00, Rgb(Assert.Single(Shown().OfType<DisplayFill2>())));
            Tool.Type(Session, "-LAYER", "_OFF", "MARKS", "");
            Assert.Empty(Shown().OfType<DisplayFill2>());
        }

        [Fact]
        public void ATransientOfALineShownFromItsOverruleStopsInsteadOfTakingTheAppWithIt()
        {
            Append(Db, NewLine(0));
            var shown = new List<Line>();
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        var marker = NewLine(5);
                        shown.Add(marker);
                        TransientManager.CurrentTransientManager.AddTransient(
                            marker,
                            TransientDrawingMode.Main,
                            0,
                            new IntegerCollection()
                        );
                        return me.Base(d, wd);
                    },
                }
            );

            try
            {
                Assert.Single(Shown());
                Assert.InRange(shown.Count, 2, 40);
                Assert.Contains(Session.History, l => l.Contains("without end", StringComparison.Ordinal));
            }
            finally
            {
                foreach (Line marker in shown)
                {
                    TransientManager.CurrentTransientManager.EraseTransient(marker, new IntegerCollection());
                }
            }
        }

        [Fact]
        public void WorldDrawAsksNoRegen_AndAnOverruleItAddsAsksForNoDrawing()
        {
            Append(Db, NewLine(0));
            int told = 0;
            Drawer late = new();
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        if (!Overrule.HasOverrule(d, RXObject.GetClass(typeof(DrawableOverrule))))
                        {
                            return me.Base(d, wd);
                        }

                        new ApplicationServices.Document(Session).Editor.Regen();
                        return me.Base(d, wd);
                    },
                }
            );

            Assert.Single(Shown());
            Assert.Contains(Session.History, l => l.Contains("No REGEN", StringComparison.Ordinal));

            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        Add(late = new Drawer());
                        return me.Base(d, wd);
                    },
                }
            );
            Document.ShownChanged += (_, _) => told++;

            // Inside a command, where the drawing is one that is told of a change of what overrules.
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => Assert.Single(Shown()))));
            told = 0;
            Tool.Type(Session, "Q");
            Assert.NotNull(late);
            Assert.Equal(0, told);
        }

        [Fact]
        public void TheIndexOfWhatIsShownFollowsAnEdit()
        {
            var ids = Enumerable.Range(0, 100).Select(i => Append(Db, NewLine(i))).ToArray();
            Add(new Drawer());
            PickIndex before = Document.GetShownIndex(Document.ModelSpace);

            Change(Db, ids[50], l => l.EndPoint = new Point3d(500, 50, 0));

            PickIndex after = Document.GetShownIndex(Document.ModelSpace);
            Assert.Same(Document.GetShownDisplay(Document.ModelSpace), after.List);
            Assert.NotSame(Document.GetPickIndex(Document.ModelSpace), after);
            Assert.Single(after.IndicesIn(new DisplayBox(400, 40, 450, 60)));
            Assert.Same(before, after);
        }

        [Fact]
        public void ACustomFilterThatThrowsIsToldOnce_AndTheObjectsShownAsTheyAre()
        {
            Append(Db, NewLine(0));
            Append(Db, NewLine(1));
            Drawer drawer = Add(new Drawer { World = (d, wd, me) => true });
            drawer.Asking = () => throw new InvalidOperationException("boom");
            drawer.SetCustomFilter();

            Assert.Equal(2, Shown().Count);
            Assert.Single(Session.History, l => l.Contains("boom", StringComparison.Ordinal));
        }

        [Fact]
        public void ADrawingWrittenIsNoOtherForTheOverrules()
        {
            Append(Db, NewLine(0));
            byte[] before = State();
            Add(
                new Drawer
                {
                    World = (d, wd, me) =>
                    {
                        wd.Geometry.Circle(Point3d.Origin, 3, Vector3d.ZAxis);
                        return me.Base(d, wd);
                    },
                }
            );
            Shown();
            Assert.Equal(before, State());
        }
    }
}
