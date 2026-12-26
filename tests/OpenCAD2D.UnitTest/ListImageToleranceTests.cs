using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// LIST of an image, a wipeout and a tolerance as AutoCAD 2021 writes it (measured in accoreconsole), and a leader's
    /// Dim scale overall of 0.
    /// </summary>
    public class ListImageToleranceTests
    {
        // A picture of 20 by 10 pixels placed at (30, 30), 10 wide and 5 high.
        private static DxfRasterImage Picture(CadDocument document)
        {
            DxfDBDictionary dictionary = DxfRasterImageDef.CreateImageDictionary(document.Database);
            var definition = new DxfRasterImageDef("pic.png", new GeoVector2(20, 10));
            dictionary.SetAt("pic", definition);
            var image = new DxfRasterImage(definition);
            image.SetOrientation(new GeoPoint3(30, 30, 0), new GeoVector3(10, 0, 0), new GeoVector3(0, 5, 0));
            document.ApplyEdit("Add", null, s => s.Append(document.ModelSpace, image));
            return image;
        }

        // The lines LIST writes of an object, from the first after its handle.
        private static string[] Listing(CadCommandSession session, DxfEntity entity)
        {
            int before = session.History.Count;
            Run(session, "LIST", new[] { entity.Handle }, Enter);
            string[] said = session.History.Skip(before).ToArray();
            int handle = Array.FindIndex(said, l => l.Contains("Handle = "));
            return said.Skip(handle + 1).ToArray();
        }

        // AutoCAD 2021: a leader from (0, 100) to (10, 110) with words keeps the hook line's start as a vertex of its own,
        // (9.82, 110), and LIST writes the two picked points only.
        [Fact]
        public void ALeadersHookLineIsNotListedAsAVertex()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 100), P(10, 110), Enter, "note", Enter);
            DxfLeader leader = document.Database.ModelSpace.OfType<DxfLeader>().Single();
            Assert.Equal(3, leader.NumVertices);

            Assert.Equal(
                new[]
                {
                    "Vertex:        X=   0.0000  Y= 100.0000  Z=   0.0000",
                    "Vertex:        X=  10.0000  Y= 110.0000  Z=   0.0000",
                },
                Listing(session, leader).Where(l => l.StartsWith("Vertex:", StringComparison.Ordinal))
            );
        }

        // Without a hook line, a last segment a little off level, every vertex is listed.
        [Fact]
        public void ALeaderWithNoHookLineListsEveryVertex()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 250), P(10, 260), P(30, 265), Enter, "note", Enter);
            DxfLeader leader = document.Database.ModelSpace.OfType<DxfLeader>().Single();

            Assert.Equal(3, Listing(session, leader).Count(l => l.StartsWith("Vertex:", StringComparison.Ordinal)));
        }

        [Fact]
        public void AnImageIsListedAsAutoCadListsIt()
        {
            CadDocument document = Blank();
            DxfRasterImage image = Picture(document);
            CadCommandSession session = Session(document);

            Assert.Equal(
                new[]
                {
                    "Image:                   pic",
                    "Insertion:               X=  30.0000,  Y=  30.0000,  Z=   0.0000",
                    "Scale:                   10.0000",
                    "Rotation angle:          0",
                    "Brightness:              50",
                    "Contrast:                50",
                    "Fade:                    0",
                    "Show image:              Yes",
                    "Show non-ortho:          Yes",
                    "Background Transparency: Off",
                    "Clipping:                On",
                    "Clip boundary type:      Rectangular",
                    "Number of boundary points: 4",
                    "       at point, X=  30.0000,  Y=  30.0000,  Z=   0.0000",
                    "       at point, X=  30.0000,  Y=  35.0000,  Z=   0.0000",
                    "       at point, X=  40.0000,  Y=  35.0000,  Z=   0.0000",
                    "       at point, X=  40.0000,  Y=  30.0000,  Z=   0.0000",
                },
                Listing(session, image)
            );
        }

        [Fact]
        public void AnImageWhoseDefinitionIsGoneIsStillListed()
        {
            CadDocument document = Blank();
            DxfRasterImage image = Picture(document);

            // A file whose image points at a definition it does not hold: group 340 of a handle nothing has.
            string text = document.Database.ToText();
            string points = "340\n" + image.ImageDef.Handle + "\n";
            Assert.Contains(points, text);
            document = CadDocument.From(DxfDatabase.Parse(text.Replace(points, "340\nFFFFF\n")), "lost.dxf");
            image = All<DxfRasterImage>(document.ModelSpace).Single();
            CadCommandSession session = Session(document);

            string[] said = Listing(session, image);

            Assert.Contains(said, l => l.StartsWith("Image:", StringComparison.Ordinal));
            Assert.Contains("Clip boundary type:      Rectangular", said);
        }

        [Fact]
        public void AnImageIsListedInTheUcs()
        {
            CadDocument document = Blank();
            DxfRasterImage image = Picture(document);
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");

            string[] said = Listing(session, image);

            // World (30, 30) seen from a UCS turned 30, the picture itself turned back by as much.
            Assert.Contains("Insertion:               X=  40.9808,  Y=  10.9808,  Z=   0.0000", said);
            Assert.Contains("Rotation angle:          330", said);
        }

        [Fact]
        public void AWipeoutIsListedByItsCorners()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "WIPEOUT", "0,0", "10,0", "10,5", "0,7", Enter);

            Assert.Equal(
                new[]
                {
                    "Number of boundary points: 4",
                    "       at point, X=   0.0000,  Y=   0.0000,  Z=   0.0000",
                    "       at point, X=  10.0000,  Y=   0.0000,  Z=   0.0000",
                    "       at point, X=  10.0000,  Y=   5.0000,  Z=   0.0000",
                    "       at point, X=   0.0000,  Y=   7.0000,  Z=   0.0000",
                },
                Listing(session, All<DxfEntity>(document.ModelSpace).Last())
            );
        }

        [Fact]
        public void AToleranceIsListedWithItsOverrides()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(
                session,
                "(entmake '((0 . \"TOLERANCE\") (100 . \"AcDbEntity\") (100 . \"AcDbFcf\") (3 . \"Standard\")"
                    + " (10 20.0 20.0 0.0) (1 . \"abc\") (11 1.0 0.0 0.0)))"
            );
            DxfTolerance frame = All<DxfTolerance>(document.ModelSpace).Single();
            CadEditResult set = CadPropertyEditor.Set(document, new[] { frame.Handle }, "Dim scale overall", "2");
            Assert.True(set.Succeeded, set.Message);

            Assert.Equal(
                new[]
                {
                    "                   location X=  20.0000  Y=  20.0000  Z=   0.0000",
                    "                   text abc",
                    "dimension style: \"Standard\"",
                    "dimension style overrides:",
                    " DIMSCALE    2.0000",
                    "                   Annotative: No",
                },
                Listing(session, frame)
            );
        }

        // AutoCAD 2021 takes 0 as the scale of the space, 1: under a style of 1 and under one of 3 the leader reads 1.
        [Theory]
        [InlineData(1.0)]
        [InlineData(3.0)]
        public void ALeadersDimScaleOverallOfNoughtIsOne(double styled)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.ApplyEdit("Scale", null, s =>
                document.Database.DimStyleTable[document.Database.Dimstyle].Dimscale = styled
            );
            Run(session, "LEADER", "0,0", "10,10", Enter, "note", Enter);
            DxfLeader leader = All<DxfLeader>(document.ModelSpace).Single();

            CadEditResult set = CadPropertyEditor.Set(document, new[] { leader.Handle }, "Dim scale overall", "0");

            Assert.True(set.Succeeded, set.Message);
            Assert.Equal(1.0, leader.Dimscale);
            Assert.False(CadPropertyEditor.Set(document, new[] { leader.Handle }, "Dim scale overall", "-1").Succeeded);
        }
    }
}
