using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.GraphicsInterface;
using OpenCAD2D.Runtime;
using Xunit;
using Line = OpenCAD2D.DatabaseServices.Line;
using Path = System.IO.Path;
using Point3d = OpenCAD2D.Geometry.Point3d;
using Polyline = OpenCAD2D.DatabaseServices.Polyline;
using Vector3d = OpenCAD2D.Geometry.Vector3d;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// Common overrules of the public forums, written here: a line drawn as a pipe with grips and snaps of its own, objects
    /// that may not be erased, a tooltip of an object's extended data, and words that keep their angle when their block is
    /// turned. Each goes through the app's commands, U and REDO, and the drawing is read back without the tool.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class OverruleSampleTests : Drawings
    {
        private sealed class PipeDraw : DrawableOverrule
        {
            public override bool WorldDraw(Drawable drawable, WorldDraw wd)
            {
                var line = (Line)drawable;
                Vector3d side = line.Delta.GetNormal().GetPerpendicularVector() * 2;
                wd.Geometry.WorldLine(line.StartPoint + side, line.EndPoint + side);
                wd.Geometry.WorldLine(line.StartPoint - side, line.EndPoint - side);
                return base.WorldDraw(drawable, wd);
            }
        }

        private sealed class PipeGrips : GripOverrule
        {
            public override void GetGripPoints(
                Entity entity,
                Point3dCollection gripPoints,
                IntegerCollection snapModes,
                IntegerCollection geometryIds
            )
            {
                var line = (Line)entity;
                gripPoints.Add(line.StartPoint);
                gripPoints.Add(line.EndPoint);
            }

            public override void MoveGripPointsAt(Entity entity, IntegerCollection indices, Vector3d offset)
            {
                var line = (Line)entity;

                foreach (int index in indices)
                {
                    if (index == 0)
                    {
                        line.StartPoint += offset;
                    }
                    else
                    {
                        line.EndPoint += offset;
                    }
                }
            }
        }

        private sealed class PipeSnaps : OsnapOverrule
        {
            public override void GetObjectSnapPoints(
                Entity entity,
                ObjectSnapModes snapMode,
                IntPtr gsSelectionMark,
                Point3d pickPoint,
                Point3d lastPoint,
                Matrix3d viewTransform,
                Point3dCollection snapPoints,
                IntegerCollection geometryIds
            )
            {
                base.GetObjectSnapPoints(
                    entity,
                    snapMode,
                    gsSelectionMark,
                    pickPoint,
                    lastPoint,
                    viewTransform,
                    snapPoints,
                    geometryIds
                );

                if (snapMode == ObjectSnapModes.ModeEnd)
                {
                    var line = (Line)entity;
                    snapPoints.Add(line.StartPoint + new Vector3d(0, 2, 0));
                }
            }
        }

        private sealed class NotErased : ObjectOverrule
        {
            public override void Erase(DBObject dbObject, bool erasing)
            {
                if (erasing)
                {
                    throw new Runtime.Exception(ErrorStatus.NotApplicable);
                }
            }
        }

        private sealed class UprightWords : TransformOverrule
        {
            public override void TransformBy(Entity entity, Matrix3d transform)
            {
                base.TransformBy(entity, transform);
                var block = (BlockReference)entity;

                using Transaction tr = entity.Database.TransactionManager.StartTransaction();

                foreach (ObjectId id in block.AttributeCollection)
                {
                    ((AttributeReference)tr.GetObject(id, OpenMode.ForWrite)).Rotation = 0;
                }

                tr.Commit();
            }
        }

        private readonly List<(RXClass, Overrule)> _added = new();

        public override void Dispose()
        {
            foreach ((RXClass target, Overrule overrule) in _added)
            {
                Overrule.RemoveOverrule(target, overrule);
            }

            CadCodeHost.ActiveSession = null;
            base.Dispose();
        }

        private void Add(Overrule overrule, Type target)
        {
            RXClass of = RXObject.GetClass(target);
            Overrule.AddOverrule(of, overrule, false);
            _added.Add((of, overrule));
        }

        private string Type(params string[] lines) => Tool.Type(Session, lines);

        private void Select(params string[] handles) => Document.Selection.Add(handles);

        private List<string> Lines() =>
            Document
                .Database.ModelSpace.Where(e => !e.IsErased)
                .OfType<DxfLine>()
                .Select(l =>
                    Math.Round(l.StartPoint.X, 6)
                    + ","
                    + Math.Round(l.StartPoint.Y, 6)
                    + " "
                    + Math.Round(l.EndPoint.X, 6)
                    + ","
                    + Math.Round(l.EndPoint.Y, 6)
                )
                .ToList();

        // Saved as DXF and DWG of R2010 and R2018 and read back, which no tool is needed for. Where M24_OUT names a folder
        // the files are left there to be audited.
        private void SavedAndReadBack(string name)
        {
            string folder = Environment.GetEnvironmentVariable("M24_OUT");
            bool kept = !string.IsNullOrEmpty(folder);
            folder = kept ? folder : Path.Combine(Path.GetTempPath(), "m24-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            int count = Entities().Count;

            foreach (string version in new[] { "AC1024", "AC1032" })
            {
                foreach (string kind in new[] { "dxf", "dwg" })
                {
                    string path = Path.Combine(folder, name + "-" + version + "." + kind);
                    CadDrawingFile.Save(Document.Database, path, version, new List<string>(), null);
                    DxfDatabase read = CadDocument.Open(path).Database;
                    Assert.Equal(count, read.ModelSpace.Count(e => !e.IsErased));
                }
            }

            if (!kept)
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void APipeWithItsOwnGripsAndSnaps()
        {
            ObjectId id = Append(Db, NewLine(0));
            string handle = id.Handle.ToString();
            Add(new PipeDraw(), typeof(Line));
            Add(new PipeGrips(), typeof(Line));
            Add(new PipeSnaps(), typeof(Line));
            Assert.Equal(3, Document.GetShownDisplay(Document.ModelSpace).Items.Count());
            Assert.Equal(2, CadGrips.ShownAt(Document, Document.FindEntity(handle), 0.1).Count);

            Select(handle);
            Type("MOVE", "0,0", "0,5");
            Assert.Equal(new[] { "0,5 10,5" }, Lines());
            Assert.True(CadGrips.Drag(Document, handle, 1, new GeoPoint2(10, 15)).Succeeded);
            Assert.Equal(new[] { "0,5 10,15" }, Lines());
            Select(handle);
            Type("COPY", "0,0", "20,0", "");
            Assert.Equal(new[] { "0,5 10,15", "20,5 30,15" }, Lines());

            Type("U");
            Assert.Equal(new[] { "0,5 10,15" }, Lines());
            Type("REDO");
            Assert.Equal(2, Lines().Count);

            // The pipe's side is what is pointed at: the end it gives there is found.
            Type("LINE", "end", "0,7", "0,30", "");
            Assert.Contains("0,7 0,30", Lines());
            SavedAndReadBack("pipe");
        }

        [Fact]
        public void ObjectsThatMayNotBeErased()
        {
            string handle = Append(Db, NewLine(0)).Handle.ToString();
            Add(new NotErased(), typeof(Line));

            Select(handle);
            Type("ERASE");
            Assert.Single(Lines());
            Select(handle);
            Type("MOVE", "0,0", "0,5");
            Select(handle);
            Type("COPY", "0,0", "0,5", "");
            Assert.True(CadGrips.Drag(Document, handle, 1, new GeoPoint2(20, 5)).Succeeded);
            Assert.Equal(new[] { "0,5 20,5", "0,10 10,10" }, Lines());
            Type("U", "U", "U");
            Assert.Equal(new[] { "0,0 10,0" }, Lines());
            Type("REDO");
            Assert.Equal(new[] { "0,5 10,5" }, Lines());
            SavedAndReadBack("kept");
        }

        [Fact]
        public void ATooltipOfAnObjectsExtendedDataUnderTheCursor()
        {
            var line = NewLine(0);
            ObjectId id = Append(Db, line);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var apps = (RegAppTable)tr.GetObject(Db.RegAppTableId, OpenMode.ForWrite);
                var app = new RegAppTableRecord { Name = "PIPE" };
                apps.Add(app);
                tr.AddNewlyCreatedDBObject(app, true);
                ((Line)tr.GetObject(id, OpenMode.ForWrite)).XData = new ResultBuffer(
                    new TypedValue(1001, "PIPE"),
                    new TypedValue(1000, "DN100")
                );
                tr.Commit();
            }

            var editor = new ApplicationServices.Document(Session).Editor;
            CadCodeHost.ActiveSession = () => Session;
            PointMonitorEventHandler tell = (_, e) =>
            {
                foreach (FullSubentityPath path in e.Context.GetPickedEntities())
                {
                    using Transaction tr = Db.TransactionManager.StartTransaction();
                    var entity = (Entity)tr.GetObject(path.GetObjectIds()[0], OpenMode.ForRead);

                    if (entity.GetXDataForApplication("PIPE") is { } data)
                    {
                        e.AppendToolTipText((string)data.AsArray()[1].Value);
                    }
                }
            };
            editor.PointMonitor += tell;

            try
            {
                string handle = id.Handle.ToString();

                GeoPoint2 Over(double x, double y)
                {
                    var at = new GeoPoint2(x, y);
                    return Session.WatchCursor(
                        new CadPointAt
                        {
                            Raw = at,
                            Computed = at,
                            Aperture = 0.5,
                        },
                        null
                    );
                }

                Over(5, 0);
                Assert.Equal("DN100", Session.PointSeen.ToolTip);
                Select(handle);
                Type("MOVE", "0,0", "0,5");
                Over(5, 5);
                Assert.Equal("DN100", Session.PointSeen.ToolTip);
                Select(handle);
                Type("COPY", "0,0", "0,5", "");
                Over(5, 10);
                Assert.Equal("DN100", Session.PointSeen.ToolTip);
                Type("U");
                Over(5, 10);
                Assert.Null(Session.PointSeen.ToolTip);
                Type("REDO");
                Over(5, 10);
                Assert.Equal("DN100", Session.PointSeen.ToolTip);
                SavedAndReadBack("tip");
            }
            finally
            {
                editor.PointMonitor -= tell;
            }
        }

        [Fact]
        public void WordsThatKeepTheirAngleWhenTheirBlockIsTurned()
        {
            ObjectId insert;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                var block = new BlockTableRecord { Name = "TAG" };
                blocks.Add(block);
                tr.AddNewlyCreatedDBObject(block, true);
                var reference = new BlockReference(Point3d.Origin, block.ObjectId);
                Space(tr, Db, OpenMode.ForWrite).AppendEntity(reference);
                tr.AddNewlyCreatedDBObject(reference, true);
                var words = new AttributeReference
                {
                    Position = new Point3d(5, 0, 0),
                    Height = 2.5,
                    Tag = "NAME",
                    TextString = "P1",
                };
                reference.AttributeCollection.AppendAttribute(words);
                tr.AddNewlyCreatedDBObject(words, true);
                insert = reference.ObjectId;
                tr.Commit();
            }

            Add(new UprightWords(), typeof(BlockReference));
            string handle = insert.Handle.ToString();

            DxfBlockReference Block() => (DxfBlockReference)Document.FindEntity(handle);
            string Seen() =>
                Math.Round(Block().Rotation, 6)
                + " "
                + Math.Round(Block().AttributeCollection.Single().Rotation, 6)
                + " "
                + Math.Round(Block().AttributeCollection.Single().Position.Y, 6);

            double quarter = Math.Round(Math.PI / 2, 6);
            Select(handle);
            Type("ROTATE", "0,0", "90");
            Assert.Equal(quarter + " 0 5", Seen());
            Type("U");
            Assert.Equal("0 0 0", Seen());
            Type("REDO");
            Assert.Equal(quarter + " 0 5", Seen());
            Select(handle);
            Type("MOVE", "0,0", "0,5");
            Assert.Equal(quarter + " 0 10", Seen());
            Select(handle);
            Type("COPY", "0,0", "20,0", "");
            Assert.Equal(2, Entities().Count);
            Assert.All(Document.Database.ModelSpace.Where(e => !e.IsErased).Cast<DxfBlockReference>(), b =>
                Assert.Equal(0.0, b.AttributeCollection.Single().Rotation, 6)
            );
            SavedAndReadBack("words");
        }
    }
}
