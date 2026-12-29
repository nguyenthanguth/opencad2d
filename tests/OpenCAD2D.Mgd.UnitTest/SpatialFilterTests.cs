using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.DatabaseServices.Filters;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>The clips of tools (SpatialFilter) as AutoCAD 2021 answers them (m31's probes q2 to q7 and s2).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class SpatialFilterTests : Drawings
    {
        private const double None = 1e300;

        private static Point2dCollection Points(params double[] v) =>
            new Point2dCollection(
                Enumerable.Range(0, v.Length / 2).Select(i => new Point2d(v[2 * i], v[2 * i + 1])).ToArray()
            );

        private static SpatialFilterDefinition Definition(
            Point2dCollection points,
            double front = None,
            double back = None,
            double elevation = 0
        ) => new SpatialFilterDefinition(points, Vector3d.ZAxis, elevation, front, back, true);

        // A block of three lines 100 long, at 0, 50 and 100.
        private static ObjectId Block(Database db, string name, Point3d origin)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForWrite);
            var block = new BlockTableRecord { Name = name, Origin = origin };
            ObjectId id = table.Add(block);
            tr.AddNewlyCreatedDBObject(block, true);

            foreach (double y in new[] { 0.0, 50.0, 100.0 })
            {
                var line = new Line(new Point3d(0, y, 0), new Point3d(100, y, 0));
                block.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
            }

            tr.Commit();
            return id;
        }

        private static ObjectId Insert(
            Database db,
            ObjectId block,
            Point3d at,
            double rotation = 0,
            double x = 1,
            double y = 1
        )
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr, db, OpenMode.ForWrite);
            var insert = new BlockReference(at, block) { Rotation = rotation, ScaleFactors = new Scale3d(x, y, 1) };
            ObjectId id = space.AppendEntity(insert);
            tr.AddNewlyCreatedDBObject(insert, true);
            tr.Commit();
            return id;
        }

        // The way the samples that are copied most write it.
        private static ObjectId Attach(Database db, ObjectId reference, SpatialFilter filter)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            var insert = (BlockReference)tr.GetObject(reference, OpenMode.ForWrite);

            if (insert.ExtensionDictionary.IsNull)
            {
                insert.CreateExtensionDictionary();
            }

            var extension = (DBDictionary)tr.GetObject(insert.ExtensionDictionary, OpenMode.ForWrite);
            var filters = new DBDictionary();
            extension.SetAt("ACAD_FILTER", filters);
            tr.AddNewlyCreatedDBObject(filters, true);
            ObjectId id = filters.SetAt("SPATIAL", filter);
            tr.AddNewlyCreatedDBObject(filter, true);
            tr.Commit();
            return id;
        }

        private static SpatialFilter Clip(Point2dCollection points)
        {
            var filter = new SpatialFilter();
            filter.Definition = Definition(points);
            return filter;
        }

        private static DxfBlockReference Drawn(Database db, ObjectId id) =>
            (DxfBlockReference)db.Drawing.ModelSpace.First(e => e.Handle == id.Handle.ToString());

        private List<DisplayClipRegion> Clips(ObjectId reference) =>
            Document
                .GetDisplay(Document.ModelSpace)
                .Items.Where(i => i.Handle == reference.Handle.ToString() && i.BlockClip != null && !i.IsClipFrame)
                .Select(i => i.BlockClip)
                .Distinct()
                .ToList();

        private static string P(Point3d p) =>
            FormattableString.Invariant($"{Math.Round(p.X, 6)},{Math.Round(p.Y, 6)},{Math.Round(p.Z, 6)}");

        [Fact]
        public void ANewFilterIsTheUnitSquare_WithNoPlanes()
        {
            var filter = new SpatialFilter();
            SpatialFilterDefinition definition = filter.Definition;

            Assert.Equal(new[] { new Point2d(0, 0), new Point2d(1, 1) }, definition.GetPoints().Cast<Point2d>());
            Assert.Equal(
                (None, None, 0.0, true),
                (definition.FrontClip, definition.BackClip, definition.Elevation, definition.Enabled)
            );
            Assert.Equal(Vector3d.ZAxis, definition.Normal);
            Assert.False(filter.Inverted);
            Assert.Equal(Matrix3d.Identity, filter.OriginalInverseBlockTransform);
            Assert.Equal("AcDbSpatialFilter", filter.GetRXClass().Name);
            Assert.Equal("AcDbFilter", RXObject.GetClass(typeof(Filter)).Name);
            Assert.Throws<ArgumentNullException>(() => default(SpatialFilterDefinition).GetPoints());
        }

        [Fact]
        public void ADefinitionIsRefused_AsAutoCadRefusesIt()
        {
            var filter = new SpatialFilter();

            foreach (var (front, back) in new[] { (0.0, 5.0), (-5.0, 10.0) })
            {
                Assert.Equal(
                    ErrorStatus.InvalidInput,
                    Assert
                        .Throws<Exception>(() => filter.Definition = Definition(Points(0, 0, 1, 1), front, back))
                        .ErrorStatus
                );
            }

            foreach (Point2dCollection points in new[] { Points(), Points(1, 2) })
            {
                Assert.Equal(
                    ErrorStatus.DegenerateGeometry,
                    Assert.Throws<Exception>(() => filter.Definition = Definition(points)).ErrorStatus
                );
            }

            Assert.Throws<Exception>(() => filter.Definition = Definition(Points(0, 0, 1, 1), double.NaN));
            filter.Definition = Definition(Points(0, 0, 1, 1), 5, 5);
            Assert.Equal((5.0, None), (filter.Definition.FrontClip, filter.Definition.BackClip));
        }

        [Fact]
        public void PutInTheReferencesDictionary_ItIsWrittenAsAutoCadWritesIt_AndTheReferenceIsClipped()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), new Point3d(500, 300, 0));
            Assert.Empty(Clips(insert));
            var filter = Clip(Points(20, 20, 60, 60));
            filter.Inverted = true;

            using (Transaction named = Db.TransactionManager.StartTransaction())
            {
                var applications = (RegAppTable)named.GetObject(Db.RegAppTableId, OpenMode.ForWrite);
                var application = new RegAppTableRecord { Name = "M31" };
                applications.Add(application);
                named.AddNewlyCreatedDBObject(application, true);
                named.Commit();
            }

            filter.XData = new ResultBuffer(new TypedValue(1001, "M31"), new TypedValue(1000, "kept"));
            ObjectId id = Attach(Db, insert, filter);

            Assert.Equal(id, filter.ObjectId);
            DxfSpatialFilter written = Drawn(Db, insert).SpatialFilter;
            Assert.Equal(new[] { new GeoPoint2(20, 20), new GeoPoint2(60, 60) }, written.Points);
            double[] identity = { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0 };
            Assert.Equal(identity, written.InverseBlockTransform);
            Assert.Equal(identity, written.WorldToClip.Select(v => v + 0.0));

            // What was set on the filter before it was in the drawing is lost, as in AutoCAD.
            Assert.False(written.IsInverted);

            // The boundary is in the block's coordinates: it stands where the reference does.
            DisplayClipRegion region = Assert.Single(Clips(insert));
            Assert.Equal(
                (520.0, 320.0, 560.0, 360.0),
                (region.Bounds.MinX, region.Bounds.MinY, region.Bounds.MaxX, region.Bounds.MaxY)
            );

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (SpatialFilter)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal("kept", read.XData.AsArray()[1].Value);
            Assert.Equal(filter.Definition.GetPoints().Cast<Point2d>(), read.Definition.GetPoints().Cast<Point2d>());
        }

        [Fact]
        public void TheLineOfTheBlockIsPickedInsideTheClipAlone()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            Assert.NotEmpty(Document.GetPickIndex(Document.ModelSpace).Pick(90, 50, 1));
            Attach(Db, insert, Clip(Points(20, 20, 60, 60)));

            Assert.Empty(Document.GetPickIndex(Document.ModelSpace).Pick(90, 50, 1));
            Assert.NotEmpty(Document.GetPickIndex(Document.ModelSpace).Pick(40, 50, 1));
        }

        [Fact]
        public void TheQueryBoundsOfATurnedAndScaledReference_AreAutoCads()
        {
            ObjectId insert = Insert(
                Db,
                Block(Db, "C", new Point3d(10, 20, 0)),
                new Point3d(500, 300, 0),
                Math.PI / 6,
                2,
                3
            );
            var filter = new SpatialFilter();
            filter.Definition = Definition(Points(520, 320, 560, 320, 540, 380), 10, -5);
            ObjectId id = Attach(Db, insert, filter);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (SpatialFilter)tr.GetObject(id, OpenMode.ForRead);
            Extents3d bounds = read.GetQueryBounds();
            Assert.Equal("912.627944,1589.422863,-5", P(bounds.MinPoint));
            Assert.Equal("933.345912,1785.307436,10", P(bounds.MaxPoint));
            Assert.Equal(bounds, read.GetQueryBounds((BlockReference)tr.GetObject(insert, OpenMode.ForRead)));
            Assert.Equal("540,350,-1", P(read.GetVolume().FromPoint));
            Assert.Equal(new Vector2d(40, 60), read.GetVolume().ViewField);
        }

        [Theory]
        [InlineData(25, 25, 100, 30, 30, 200, true)]
        [InlineData(50, 50, 0, 55, 55, 0, true)]
        [InlineData(60, 10, 0, 70, 20, 0, true)]
        [InlineData(0, 0, 0, 1, 1, 0, false)]
        [InlineData(110, 70, 0, 120, 80, 0, false)]
        public void IntersectsReadsTheBoxOfTheBoundaryAlone(
            double x0,
            double y0,
            double z0,
            double x1,
            double y1,
            double z1,
            bool meets
        )
        {
            var filter = new SpatialFilter();
            filter.Definition = Definition(Points(20, 20, 60, 20, 20, 60), 10, -5);
            Assert.Equal(
                meets,
                filter.ClipVolumeIntersectsExtents(new Extents3d(new Point3d(x0, y0, z0), new Point3d(x1, y1, z1)))
            );
        }

        [Fact]
        public void ATiltedPlaneAndAHeight_AreWrittenAsTheClipMatrixAutoCadWrites()
        {
            var filter = new SpatialFilter();
            filter.Definition = new SpatialFilterDefinition(
                Points(20, 220, 60, 260),
                new Vector3d(0, -0.5, 1),
                7,
                None,
                None,
                false
            );
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            ObjectId id = Attach(Db, insert, filter);

            IReadOnlyList<double> matrix = Drawn(Db, insert).SpatialFilter.WorldToClip;
            Assert.Equal(
                new[] { 1.0, 0, 0, 0, 0, 0.894427, 0.447214, 0, 0, -0.5, 1, -8.75 },
                matrix.Select(v => Math.Round(v, 6) + 0.0)
            );
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (SpatialFilter)tr.GetObject(id, OpenMode.ForRead);
            Assert.Equal(8.75, read.Definition.Elevation, 9);
            Assert.False(read.Definition.Enabled);
        }

        [Fact]
        public void InvertedIsWrittenAsXclipWritesIt_AndADefinitionTurnsItBack()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            ObjectId id = Attach(Db, insert, Clip(Points(20, 20, 60, 60)));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var filter = (SpatialFilter)tr.GetObject(id, OpenMode.ForWrite);
                filter.Inverted = true;
                Assert.True(filter.Inverted);
                Assert.Equal(2, filter.Definition.GetPoints().Count);
                tr.Commit();
            }

            Assert.Equal(11, Drawn(Db, insert).SpatialFilter.Points.Count);
            Assert.NotEmpty(Document.GetPickIndex(Document.ModelSpace).Pick(90, 50, 1));
            Assert.Empty(Document.GetPickIndex(Document.ModelSpace).Pick(40, 50, 1));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var filter = (SpatialFilter)tr.GetObject(id, OpenMode.ForWrite);
                filter.Definition = Definition(Points(30, 30, 50, 60));
                Assert.False(filter.Inverted);
                tr.Commit();
            }

            Assert.Equal(2, Drawn(Db, insert).SpatialFilter.Points.Count);
            Assert.Null(Drawn(Db, insert).SpatialFilter.ExtensionDictionary);
        }

        [Fact]
        public void ADefinitionKeepsTheMatrixOfABoundaryXclipMade()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), new Point3d(0, 500, 0));
            Drawn(Db, insert).ClipTo(new[] { new GeoPoint2(20, 520), new GeoPoint2(60, 560) }, GeoTransform3.Identity);
            ObjectId id = Db.GetObjectId(
                false,
                new Handle(Convert.ToInt64(Drawn(Db, insert).SpatialFilter.Handle, 16)),
                0
            );

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var filter = (SpatialFilter)tr.GetObject(id, OpenMode.ForWrite);
            Assert.Equal(-500, filter.OriginalInverseBlockTransform[1, 3]);
            filter.Definition = Definition(Points(20, 20, 60, 60));
            Assert.Equal(-500, filter.OriginalInverseBlockTransform[1, 3]);
        }

        [Fact]
        public void TakenOffByTheDictionaryOrErased_TheReferenceIsShownWhole()
        {
            ObjectId block = Block(Db, "B", Point3d.Origin);
            ObjectId first = Insert(Db, block, Point3d.Origin);
            ObjectId second = Insert(Db, block, new Point3d(0, 500, 0));
            Attach(Db, first, Clip(Points(20, 20, 60, 60)));
            ObjectId erased = Attach(Db, second, Clip(Points(20, 20, 60, 60)));
            Assert.Single(Clips(first));
            Assert.Single(Clips(second));

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var insert = (BlockReference)tr.GetObject(first, OpenMode.ForRead);
                var extension = (DBDictionary)tr.GetObject(insert.ExtensionDictionary, OpenMode.ForRead);
                var filters = (DBDictionary)tr.GetObject(extension.GetAt("ACAD_FILTER"), OpenMode.ForWrite);
                filters.Remove("SPATIAL");
                tr.GetObject(erased, OpenMode.ForWrite).Erase();
                tr.Commit();
            }

            Assert.Empty(Clips(first));
            Assert.Empty(Clips(second));
        }

        [Fact]
        public void AClipSetInACommand_IsTakenBackByUndo()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            Session.Registry.Add(
                new CadCommand("Q", c =>
                    CadCodeRun.Body(c, () => ToolRun.Run(() => Attach(Db, insert, Clip(Points(20, 20, 60, 60)))))
                )
            );
            Session.Feed("Q");
            Tool.AssertEnded(Session);
            Assert.Single(Clips(insert));

            Session.Feed("U");
            Assert.Empty(Clips(insert));
            Assert.Null(Drawn(Db, insert).SpatialFilter);
            Session.Feed("REDO");
            Assert.Single(Clips(insert));
        }

        [Fact]
        public void ANestedReferenceClippedInItsBlock_IsDrawnClipped()
        {
            ObjectId inner = Block(Db, "B", Point3d.Origin);
            ObjectId outer = Block(Db, "OUT", Point3d.Origin);
            ObjectId nested;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var record = (BlockTableRecord)tr.GetObject(outer, OpenMode.ForWrite);
                var insert = new BlockReference(new Point3d(0, 200, 0), inner);
                nested = record.AppendEntity(insert);
                tr.AddNewlyCreatedDBObject(insert, true);
                tr.Commit();
            }

            ObjectId top = Insert(Db, outer, Point3d.Origin);
            Attach(Db, nested, Clip(Points(20, 20, 60, 60)));

            Assert.Empty(Document.GetPickIndex(Document.ModelSpace).Pick(90, 250, 1));
            Assert.NotEmpty(Document.GetPickIndex(Document.ModelSpace).Pick(40, 250, 1));
        }

        [Fact]
        public void ATurnedAndScaledReference_IsClippedAsItStands_SnappedInside_AndXclipDrawsItsBoundary()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), new Point3d(500, 0, 0), Math.PI / 2, 2, 2);
            Attach(Db, insert, Clip(Points(20, 20, 60, 60)));

            // Turned a quarter and doubled: the block's (20, 20) to (60, 60) stands at x 380 to 460, y 40 to 120.
            DisplayClipRegion region = Assert.Single(Clips(insert));
            Assert.Equal(380, region.Bounds.MinX, 9);
            Assert.Equal(40, region.Bounds.MinY, 9);
            Assert.Equal(460, region.Bounds.MaxX, 9);
            Assert.Equal(120, region.Bounds.MaxY, 9);

            var snaps = new ObjectSnap(new GeometryHelper.Tolerance(1e-6, 1e-6)) { Modes = CadSnapModes.Endpoint };
            PickIndex index = Document.GetPickIndex(Document.ModelSpace);

            // The end of the block's line at (0, 50) is outside the clip and its line's visible part too far for it.
            Assert.Equal(CadSnapKind.None, snaps.Snap(index, new GeoPoint2(400, 2), 5).Kind);

            Session.Feed("XCLIP");
            Session.FeedSelection(new[] { insert.Handle.ToString() });
            Tool.Type(Session, "", "P");
            Tool.AssertEnded(Session);
            DxfPolyline drawn = Assert.Single(Document.Database.ModelSpace.OfType<DxfPolyline>());
            Assert.Equal(
                new[] { "380,120", "380,40", "460,120", "460,40" },
                Enumerable
                    .Range(0, drawn.NumberOfVertices)
                    .Select(i => drawn.GetPoint2dAt(i))
                    .Select(v => FormattableString.Invariant($"{Math.Round(v.X, 6)},{Math.Round(v.Y, 6)}"))
                    .OrderBy(t => t, StringComparer.Ordinal)
            );
        }

        // The block of an external reference holds nothing here: what an inverted clip shows goes as far as the drawing named.
        [Fact]
        public void AnExternalReferenceClippedInsideOut_ShowsAllThatLiesOutside()
        {
            string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "m31-" + Guid.NewGuid() + ".dxf");
            var other = new DxfDatabase("AC1032");

            foreach (double y in new[] { 0.0, 50.0, 100.0 })
            {
                other.ModelSpace.AppendEntity(
                    new DxfLine(
                        new GeometryHelper.Geometry.GeoPoint3(0, y, 0),
                        new GeometryHelper.Geometry.GeoPoint3(100, y, 0)
                    )
                );
            }

            other.Save(file);

            try
            {
                ObjectId insert = Insert(Db, Db.AttachXref(file, "OTHER"), Point3d.Origin);
                ObjectId id = Attach(Db, insert, Clip(Points(20, 20, 60, 60)));

                using (Transaction tr = Db.TransactionManager.StartTransaction())
                {
                    ((SpatialFilter)tr.GetObject(id, OpenMode.ForWrite)).Inverted = true;
                    tr.Commit();
                }

                PickIndex index = Document.GetPickIndex(Document.ModelSpace);
                Assert.Empty(index.Pick(40, 50, 1));
                Assert.NotEmpty(index.Pick(10, 50, 1));
                Assert.NotEmpty(index.Pick(90, 50, 1));
                Assert.NotEmpty(index.Pick(90, 100, 1));
            }
            finally
            {
                System.IO.File.Delete(file);
            }
        }

        // AutoCAD 2021's DeepCloneObjects gives the copy of a clipped INSERT its filter.
        [Fact]
        public void ADeepClonedReference_KeepsItsClip()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            Attach(Db, insert, Clip(Points(20, 20, 60, 60)));
            var map = new IdMapping();

            Db.DeepCloneObjects(
                new ObjectIdCollection(new[] { insert }),
                SymbolUtilityServices.GetBlockModelSpaceId(Db),
                map,
                false
            );

            ObjectId copy = map[insert].Value;
            Assert.NotNull(Drawn(Db, copy).SpatialFilter);
            Assert.Single(Clips(copy));
        }

        // AutoCAD 2021 keeps (0, 0, 2) as (0, 0, 1); another normal it keeps as given, and reads the height back times its length squared.
        [Fact]
        public void ANormalAlongZ_IsKeptOfLengthOne_SoThatTheHeightReadsAsGiven()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            var filter = new SpatialFilter();
            filter.Definition = new SpatialFilterDefinition(
                Points(0, 0, 10, 20),
                new Vector3d(0, 0, 2),
                7,
                None,
                None,
                true
            );
            ObjectId id = Attach(Db, insert, filter);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var read = (SpatialFilter)tr.GetObject(id, OpenMode.ForWrite);
            read.Definition = read.Definition;
            Assert.Equal(7, read.Definition.Elevation, 9);
            Assert.Equal(1, read.Definition.Normal.Z, 12);
        }

        [Fact]
        public void AChangeOfAClipInACommand_IsTakenBackByUndo()
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            ObjectId id = Attach(Db, insert, Clip(Points(20, 20, 60, 60)));
            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, () => ToolRun.Run(() =>
                        {
                            using Transaction tr = Db.TransactionManager.StartTransaction();
                            var filter = (SpatialFilter)tr.GetObject(id, OpenMode.ForWrite);
                            filter.Definition = Definition(Points(0, 0, 100, 100));
                            filter.Inverted = true;
                            tr.Commit();
                        }))));
            Session.Feed("Q");
            Tool.AssertEnded(Session);
            Assert.True(Drawn(Db, insert).SpatialFilter.IsInverted);

            Session.Feed("U");
            Assert.False(Drawn(Db, insert).SpatialFilter.IsInverted);
            Assert.Equal(
                new[] { new GeoPoint2(20, 20), new GeoPoint2(60, 60) },
                Drawn(Db, insert).SpatialFilter.Points
            );
            Session.Feed("REDO");
            Assert.True(Drawn(Db, insert).SpatialFilter.IsInverted);
        }

        [Theory]
        [InlineData(DwgVersion.AC1024, false)]
        [InlineData(DwgVersion.AC1032, false)]
        [InlineData(DwgVersion.AC1024, true)]
        [InlineData(DwgVersion.AC1032, true)]
        public void TheClipIsReadAgainFromADwgAndADxf(DwgVersion version, bool dxf)
        {
            ObjectId insert = Insert(Db, Block(Db, "B", Point3d.Origin), Point3d.Origin);
            var filter = new SpatialFilter();
            filter.Definition = Definition(Points(20, 20, 60, 20, 20, 60), 10, -5);
            Attach(Db, insert, filter);
            string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + (dxf ? ".dxf" : ".dwg"));

            try
            {
                if (dxf)
                {
                    Db.DxfOut(file, 16, version);
                }
                else
                {
                    Db.SaveAs(file, version);
                }

                DxfDatabase read = CadDocument.Open(file).Database;
                DxfSpatialFilter clip = read.ModelSpace.OfType<DxfBlockReference>().Single().SpatialFilter;
                Assert.Equal(3, clip.Points.Count);
                Assert.Equal((10.0, -5.0), (clip.FrontClip, clip.BackClip));
            }
            finally
            {
                File.Delete(file);
            }
        }
    }
}
