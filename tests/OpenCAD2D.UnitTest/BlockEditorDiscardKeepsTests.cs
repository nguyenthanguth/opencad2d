using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// BCLOSE with Discard takes back the block's definition alone, as AutoCAD 2021's window does: styles, layers and
    /// variables changed in the Block Editor stay.
    /// </summary>
    public sealed class BlockEditorDiscardKeepsTests
    {
        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        private static CadDocument Door()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), door));
            return CadDocument.From(database, "door.dxf");
        }

        private static string Block(CadDocument document) =>
            string.Join(
                ";",
                document
                    .Database.BlockTable["DOOR"]
                    .Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l => l.Handle + " " + l.StartPoint + " " + l.EndPoint)
            );

        private static void Change(CadCommandSession session) =>
            Run(
                session,
                "MOVE",
                P(450, 0),
                Enter,
                P(0, 0),
                P(0, 100),
                "LINE",
                P(0, 0),
                P(0, 2100),
                Enter,
                "DIMTXT",
                "7",
                "-LAYER",
                "M",
                "L1",
                Enter,
                "-STYLE",
                "NEWTS",
                "txt",
                "9",
                "0.8",
                "0",
                "N",
                "N",
                "N"
            );

        private static void AssertKept(CadDocument document)
        {
            Assert.True(document.Database.LayerTable.Has("L1"));
            Assert.True(document.Database.TextStyleTable.Has("NEWTS"));
            Assert.Equal(7.0, document.Database.Dimtxt, 6);
            Assert.Equal("L1", document.Database.Clayer);
            Assert.Equal("NEWTS", document.Database.Textstyle);
        }

        [Fact]
        public void TheBlockGoesBackAndTheRestStays()
        {
            CadDocument document = Door();
            string block = Block(document);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Change(session);

            Run(session, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            Assert.Equal(block, Block(document));
            AssertKept(document);
            Assert.True(document.IsModified);
            AssertReopens(document);
        }

        [Fact]
        public void UTakesBackWhatStayedAndRedoPutsItAgain()
        {
            CadDocument document = Door();
            string block = Block(document);
            CadCommandSession session = Start(document, "-BEDIT", "DOOR");
            Change(session);
            Run(session, "BCLOSE", "D");

            Run(session, "U");

            Assert.False(document.Database.LayerTable.Has("L1"));
            Assert.False(document.Database.TextStyleTable.Has("NEWTS"));
            Assert.Equal(block, Block(document));
            Run(session, "REDO");
            AssertKept(document);
            Assert.Equal(block, Block(document));
        }

        [Fact]
        public void AfterABsaveTheSavedBlockStaysAndWhatCameLaterGoes()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "LINE", P(0, 0), P(0, 2100), Enter, "BSAVE");
            string saved = Block(document);
            Run(session, "ERASE", P(450, 0), Enter, "-LAYER", "M", "L1", Enter);

            Run(session, "BCLOSE", "D");

            Assert.Equal(saved, Block(document));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }

        [Fact]
        public void ADimensionAddedOrMovedInTheEditorGoesBackWithItsPicture()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "DOOR", "DIMLINEAR", P(0, 0), P(900, 0), P(450, 200));
            Run(session, "BSAVE");
            DxfDimension dimension = document.Database.BlockTable["DOOR"].OfType<DxfDimension>().Single();
            string picture = Picture(document, dimension);

            Run(session, "MOVE", new[] { dimension.Handle }, Enter, P(0, 0), P(0, 300), "-LAYER", "M", "L1", Enter);
            Run(session, "BCLOSE", "D");

            DxfDimension back = document.Database.BlockTable["DOOR"].OfType<DxfDimension>().Single(d => !d.IsErased);
            Assert.Equal(picture, Picture(document, back));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }

        private static string Picture(CadDocument document, DxfDimension dimension)
        {
            string picture = string.Join(
                ";",
                dimension
                    .DimBlock.Where(e => !e.IsErased)
                    .OfType<DxfLine>()
                    .Select(l => l.StartPoint + " " + l.EndPoint)
            );
            Assert.NotEmpty(picture);
            return picture;
        }

        [Fact]
        public void ANewBlockNeverSavedIsNotMadeAndTheLayerStays()
        {
            CadDocument document = Door();
            CadCommandSession session = Start(document, "-BEDIT", "NEWB", "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "-LAYER", "M", "L1", Enter);

            Run(session, "BCLOSE", "D");

            Assert.False(document.Database.BlockTable.Has("NEWB"));
            Assert.True(document.Database.LayerTable.Has("L1"));
            AssertReopens(document);
        }
    }
}
