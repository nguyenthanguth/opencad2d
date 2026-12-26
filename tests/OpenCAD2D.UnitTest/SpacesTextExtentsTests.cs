using System;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The extents of a TEXT of spaces alone, as AutoCAD 2021 has them (EXTMIN and EXTMAX asked in the console).
    /// </summary>
    public sealed class SpacesTextExtentsTests
    {
        [Fact]
        public void ATrueTypeTextOfSpaces_ReachesAsFarAsItsAdvancesAndItsCell()
        {
            DisplayBox box = Extents("arial.ttf");

            Assert.Equal(111.644, box.MaxX, 2);
            Assert.Equal(62.647, box.MaxY, 2);
        }

        [Fact]
        public void AnShxTextOfSpaces_TakesNoRoom()
        {
            DisplayBox box = Extents("opencad2d.shx");

            Assert.Equal(10.0, box.MaxX, 6);
            Assert.Equal(1.0, box.MaxY, 6);
        }

        // The extents of a line from (0, 0) to (10, 1) and a TEXT of three spaces 10 high at (100, 50).
        private static DisplayBox Extents(string font)
        {
            var database = CadTemplate.CreateMetric();
            database.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "Face", FileName = font });
            CadDocument document = CadDocument.From(database);
            document.Fonts = new CadFonts(
                new[] { Environment.GetFolderPath(Environment.SpecialFolder.Fonts) },
                null,
                null
            );
            var session = new CadCommandSession(document);
            session.Feed("!(entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 10.0 1.0 0.0)))");
            session.Feed("!(entmake '((0 . \"TEXT\") (1 . \"   \") (7 . \"Face\") (40 . 10.0) (10 100.0 50.0 0.0)))");
            Assert.Equal(2, database.ModelSpace.Count());
            return document.GetDisplay(document.ModelSpace).ExtentsBounds;
        }
    }
}
