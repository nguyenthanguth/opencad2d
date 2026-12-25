using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layer, linetype, colour and lineweight of the parts of a dimension taken apart, as AutoCAD 2021 gives them in
    /// accoreconsole: by EXPLODE the dimension's layer, and its linetype where the style names none for a line; under
    /// DIMASSOC 0 the current layer, linetype, colour and lineweight.
    /// </summary>
    public class DimensionPartsPropertiesAcadTests
    {
        private static CadCommandSession Current()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "parts.dxf");
            DxfDatabase database = document.Database;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "DIMS" });
            database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = "DASHED" });
            StandardCurrent(database);
            database.Clayer = "DIMS";
            database.Celtype = "DASHED";
            return Session(document);
        }

        private static List<DxfEntity> Parts(CadCommandSession session) =>
            session.Document.ModelSpace.Block.Where(e => !e.IsErased && !(e is DxfDimension)).ToList();

        private static List<DxfEntity> Exploded(CadCommandSession session)
        {
            Run(session, "DIMLINEAR", "0,0", "100,0", "50,20");
            DxfDimension dimension = session.Document.ModelSpace.Block.OfType<DxfDimension>().Last();
            Run(session, "EXPLODE", new[] { dimension.Handle }, Enter);
            return Parts(session);
        }

        [Fact]
        public void EveryPartExplodedTakesTheLinetypeOfADimensionWhoseStyleNamesNone()
        {
            List<DxfEntity> parts = Exploded(Current());

            Assert.NotEmpty(parts.OfType<DxfLine>());
            Assert.NotEmpty(parts.OfType<DxfMText>());
            Assert.All(parts, part => Assert.Equal("DIMS", part.Layer));
            Assert.All(parts, part => Assert.Equal("DASHED", part.Linetype, ignoreCase: true));
        }

        [Fact]
        public void LinesOfAStyleThatNamesByLayerStayByLayerAndTheWordsTakeTheDimensionsLinetype()
        {
            CadCommandSession session = Current();
            DxfDatabase database = session.Document.Database;
            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            style.Dimltype = database.LinetypeTable["ByLayer"];
            style.Dimltex1 = database.LinetypeTable["ByLayer"];
            style.Dimltex2 = database.LinetypeTable["ByLayer"];
            StandardCurrent(database);

            List<DxfEntity> parts = Exploded(session);

            Assert.All(parts.OfType<DxfLine>(), line => Assert.Equal("ByLayer", line.Linetype, ignoreCase: true));
            Assert.All(parts.OfType<DxfMText>(), words => Assert.Equal("DASHED", words.Linetype, ignoreCase: true));
        }

        [Fact]
        public void TheLinesOfADimensionOfNoLinetypeOfItsOwnStayByLayer()
        {
            CadCommandSession session = Current();
            session.Document.Database.Celtype = "ByLayer";

            Assert.All(Exploded(session), part => Assert.Equal("ByLayer", part.Linetype, ignoreCase: true));
        }

        [Fact]
        public void UnderDimassocNoughtThePartsTakeTheCurrentProperties()
        {
            CadCommandSession session = Current();
            DxfDatabase database = session.Document.Database;
            database.DimAssoc = 0;
            database.Cecolor = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6);
            database.Celweight = DxfLineWeight.LineWeight030;

            Run(session, "DIMLINEAR", "0,0", "100,0", "50,20", Enter);
            List<DxfEntity> parts = Parts(session);

            Assert.NotEmpty(parts);
            Assert.All(parts, part => Assert.Equal("DIMS", part.Layer));
            Assert.All(parts, part => Assert.Equal("DASHED", part.Linetype, ignoreCase: true));
            Assert.All(parts, part => Assert.Equal(DxfColor.FromColorIndex(DxfColorMethod.ByAci, 6), part.Color));
            Assert.All(parts, part => Assert.Equal(DxfLineWeight.LineWeight030, part.LineWeight));
        }

        [Fact]
        public void TheArrowheadsAndWordsExplodedTakeTheLineweightOfTheDimension()
        {
            CadCommandSession session = Current();
            session.Document.Database.Celweight = DxfLineWeight.LineWeight070;

            List<DxfEntity> parts = Exploded(session);

            Assert.NotEmpty(parts.OfType<DxfSolid>());
            Assert.NotEmpty(parts.OfType<DxfMText>());
            Assert.All(parts, part => Assert.Equal(DxfLineWeight.LineWeight070, part.LineWeight));
        }

        // AutoCAD 2021 keeps a dimension line ByLayer under DIMLWD ByLayer and gives its arrowheads and words the dimension's.
        [Fact]
        public void TheLinesOfAStyleOfLineweightByLayerStayByLayer()
        {
            CadCommandSession session = Current();
            DxfDatabase database = session.Document.Database;
            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            style.Dimlwd = DxfLineWeight.ByLayer;
            style.Dimlwe = DxfLineWeight.ByLayer;
            StandardCurrent(database);
            database.Celweight = DxfLineWeight.LineWeight070;

            List<DxfEntity> parts = Exploded(session);

            Assert.All(parts.OfType<DxfLine>(), line => Assert.Equal(DxfLineWeight.ByLayer, line.LineWeight));
            Assert.All(parts.OfType<DxfSolid>(), solid => Assert.Equal(DxfLineWeight.LineWeight070, solid.LineWeight));
        }

        [Theory]
        [InlineData("ByLayer")]
        [InlineData("CENTER")]
        public void UnderDimassocNoughtTheCurrentLinetypeGoesOverThatOfTheStyle(string named)
        {
            CadCommandSession session = Current();
            DxfDatabase database = session.Document.Database;

            if (!database.LinetypeTable.Has(named))
            {
                database.LinetypeTable.Add(new DxfLinetypeTableRecord { Name = named });
            }

            DxfDimStyleTableRecord style = database.DimStyleTable["Standard"];
            style.Dimltype = database.LinetypeTable[named];
            style.Dimltex1 = database.LinetypeTable[named];
            style.Dimltex2 = database.LinetypeTable[named];
            StandardCurrent(database);
            database.DimAssoc = 0;

            Run(session, "DIMLINEAR", "0,0", "100,0", "50,20", Enter);

            Assert.All(Parts(session), part => Assert.Equal("DASHED", part.Linetype, ignoreCase: true));
        }
    }
}
