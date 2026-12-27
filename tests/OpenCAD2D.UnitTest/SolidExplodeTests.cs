using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// EXPLODE of 3D solids and of blocks that hold them, as AutoCAD 2021 does it: flat faces come out as REGIONs and curved
    /// ones as SURFACEs with the solid's look; a block scaled unlike along its axes keeps its solids.
    /// </summary>
    public class SolidExplodeTests
    {
        private static CadCommandSession Start(DxfDatabase database) =>
            Session(CadDocument.From(database, "solids.dxf"));

        private static string[] Kinds(CadCommandSession session) =>
            session.Document.ModelSpace.Block.Select(Name).ToArray();

        private static string Name(DxfEntity entity) =>
            entity is DxfUnknownEntity unknown ? unknown.DxfName
            : entity is DxfBlockReference ? "INSERT"
            : entity is DxfLine ? "LINE"
            : entity.GetType().Name;

        private static void Explode(CadCommandSession session, params string[] handles)
        {
            Run(session, "EXPLODE");
            Run(session, handles, Enter);
            Assert.False(session.IsRunning);
        }

        // A drawing of one INSERT, scaled as given, of the block PART, whose base point is (10, 0): the box of the samples,
        // and with the line a line from (0, 50) to (10, 50).
        private static DxfDatabase Inserted(double x, double y, double z, bool line)
        {
            DxfDatabase database = SolidSamples.Drawing(SolidSamples.Box);
            var block = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(10, 0, 0) };
            database.BlockTable.Add(block);
            DxfEntity solid = database.ModelSpace.First();
            block.AppendEntity((DxfEntity)solid.Clone());
            solid.Erase();

            if (line)
            {
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 50, 0), new GeoPoint3(10, 50, 0)));
            }

            database.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(100, 0, 0), block) { ScaleFactors = new GeoVector3(x, y, z) }
            );
            return database;
        }

        private static string Handle(CadCommandSession session) => session.Document.ModelSpace.Block.Last().Handle;

        [Fact]
        public void Explode_ABoxGivesSixRegionsOfTheSolidsLook_AndUTakesThemBack()
        {
            DxfDatabase database = SolidSamples.Drawing(SolidSamples.Box);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "sol" });
            DxfEntity solid = database.ModelSpace.First();
            solid.Layer = "sol";
            solid.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            solid.LineWeight = DxfLineWeight.LineWeight030;
            CadCommandSession session = Start(database);

            Explode(session, Handle(session));

            Assert.Equal(Enumerable.Repeat("REGION", 6), Kinds(session));
            Assert.All(session.Document.ModelSpace.Block, face =>
                Assert.Equal(("sol", 1, DxfLineWeight.LineWeight030), Look(face))
            );
            Run(session, "U");
            Assert.Equal(new[] { "3DSOLID" }, Kinds(session));
        }

        private static (string, int, DxfLineWeight) Look(DxfEntity e) => (e.Layer, e.Color.ColorIndex, e.LineWeight);

        [Fact]
        public void Explode_ACylinderGivesASurfaceAndTwoRegions_AndASurfaceSaysWhyItStays()
        {
            CadCommandSession session = Start(SolidSamples.Drawing(SolidSamples.Cylinder));

            Explode(session, Handle(session));

            Assert.Equal(
                new[] { "REGION", "REGION", "SURFACE" },
                Kinds(session).OrderBy(k => k, StringComparer.Ordinal)
            );
            DxfEntity surface = session.Document.ModelSpace.Block.First(e => Name(e) == "SURFACE");

            Explode(session, surface.Handle);

            Assert.Contains(session.History, line => line.Contains("is broken by AutoCAD's solid modeler"));
            Assert.Contains("1 was not able to be exploded.", session.History);
        }

        [Theory]
        [InlineData(2, 2, 2)]
        [InlineData(-1, 1, 1)]
        public void Explode_AnEvenlyScaledBlockGivesItsSolid(double x, double y, double z)
        {
            CadCommandSession session = Start(Inserted(x, y, z, line: false));

            Explode(session, Handle(session));

            Assert.Equal(new[] { "3DSOLID" }, Kinds(session));
        }

        [Fact]
        public void Explode_ABlockOfSolidsScaledUnevenlyCannotBeExploded()
        {
            CadCommandSession session = Start(Inserted(2, 3, 2, line: false));

            Explode(session, Handle(session));

            Assert.Equal(new[] { "INSERT" }, Kinds(session));
            Assert.Contains("Cannot explode that block.", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("not able to be exploded"));
        }

        [Fact]
        public void Explode_AnUnevenlyScaledBlockGivesWhatItCanAndKeepsItsSolidsInABlockOfTheirOwn()
        {
            CadCommandSession session = Start(Inserted(2, 3, 2, line: true));
            string before = Handle(session);

            Explode(session, before);

            Assert.Equal(new[] { "INSERT", "LINE" }, Kinds(session));
            Assert.Contains("1 was not able to be exploded.", session.History);
            var left = (DxfBlockReference)session.Document.ModelSpace.Block.First();
            var line = (DxfLine)session.Document.ModelSpace.Block.Last();
            Assert.StartsWith("*E", left.Name);
            Assert.Equal(new GeoVector3(2, 3, 2), left.ScaleFactors);
            Assert.Equal(new GeoPoint3(100, 0, 0), left.Position);
            Assert.Equal(new GeoPoint3(80, 150, 0), line.StartPoint);
            Assert.Equal(new[] { "3DSOLID" }, left.BlockTableRecord.Select(Name));
            // The box from -10 to 10 about the block's base point (10, 0), twice as wide and three times as deep.
            Assert.Equal(new GeoPoint3(60, -30, -10), left.GeometricExtents.Min);
            Assert.Equal(new GeoPoint3(100, 30, 10), left.GeometricExtents.Max);

            Run(session, "U");
            Assert.Equal(new[] { "INSERT" }, Kinds(session));
            Assert.Equal("PART", ((DxfBlockReference)session.Document.ModelSpace.Block.Single()).Name);
        }

        [Fact]
        public void XPlode_ABlockOfSolidsScaledUnevenlyCannotBeExploded()
        {
            CadCommandSession session = Start(Inserted(2, 3, 2, line: false));

            Run(session, "XPLODE");
            Run(session, new[] { Handle(session) }, Enter);
            Run(session, "E");

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "INSERT" }, Kinds(session));
            Assert.Contains("Cannot explode that block.", session.History);
        }

        [Fact]
        public void XPlode_GivesItsColourToThePiecesAndToTheSolidsLeft()
        {
            CadCommandSession session = Start(Inserted(2, 3, 2, line: true));

            Run(session, "XPLODE");
            Run(session, new[] { Handle(session) }, Enter);
            Run(session, "C", "1");

            Assert.False(session.IsRunning);
            Assert.Equal(new[] { "INSERT", "LINE" }, Kinds(session));
            Assert.All(session.Document.ModelSpace.Block, e => Assert.Equal(1, e.Color.ColorIndex));
            Assert.Contains("1 was not able to be exploded.", session.History);
            Assert.Contains("Object exploded with color of red.", session.History);
            Run(session, "U");
            Assert.Equal("PART", ((DxfBlockReference)session.Document.ModelSpace.Block.Single()).Name);
        }

        [Fact]
        public void Explode_TheBlockOfTheSolidsLeftIsReadBackFromDxfAndDwg()
        {
            CadCommandSession session = Start(Inserted(2, 3, 2, line: true));
            Explode(session, Handle(session));
            string folder = Path.Combine(Path.GetTempPath(), "explode-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                foreach (string extension in new[] { ".dxf", ".dwg" })
                {
                    string path = Path.Combine(folder, "left" + extension);
                    CadDrawingFile.Save(session.Document.Database, path);
                    DxfDatabase read = CadDrawingFile.Open(path);
                    var left = (DxfBlockReference)read.ModelSpace.First();
                    Assert.Equal(new[] { "3DSOLID" }, left.BlockTableRecord.Select(Name));
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
