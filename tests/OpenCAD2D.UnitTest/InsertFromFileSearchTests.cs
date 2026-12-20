using System;
using System.IO;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// <c>-INSERT</c> of a name that is no block of the drawing looks for <c>name.dwg</c> as AutoCAD 2021 looks (measured in
    /// accoreconsole): in the folder of the drawing, then in the support folders; a path may be quoted and may hold spaces.
    /// AutoCAD looks for the <c>.dwg</c> only, and <c>*"path"</c> is invalid in AutoCAD too, so neither is taken here.
    /// </summary>
    public sealed class InsertFromFileSearchTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "insertsearch-" + Guid.NewGuid().ToString("N")
        );

        public InsertFromFileSearchTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
            Directory.CreateDirectory(Path.Combine(_folder, "library"));
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_folder, true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        /// <summary>Writes a drawing of <paramref name="lines"/> lines 100 long, from (0, 0) up, as the file <paramref name="path"/>.</summary>
        private static void WriteDrawing(string path, int lines)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < lines; i++)
            {
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 10 * i, 0), new GeoPoint3(100, 10 * i, 0))
                );
            }

            Assert.Equal(string.Empty, CadDrawingFile.Save(database, path, null, null, null));
        }

        /// <summary>The drawing plans/plan.dxf, saved and opened from its file, so that it has a folder.</summary>
        private CadDocument Plan(Action<DxfDatabase> more = null)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            more?.Invoke(database);
            string path = Path.Combine(_folder, "plans", "plan.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static CadCommandSession Start(CadDocument document, params object[] inputs)
        {
            CadCommandSession session = Session(document);
            session.Tolerance = Tolerance.Default;
            return Run(session, inputs);
        }

        [Fact]
        public void AName_NotInTheBlockTable_IsLookedForAsADwgInTheFolderOfTheDrawing()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "detail1.dwg"), 2);
            CadDocument document = Plan();

            CadCommandSession session = Start(document, "-INSERT", "detail1", P(500, 0), "1", "1", "0");

            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("detail1"));
            Assert.Equal(2, document.Database.BlockTable["detail1"].Count(e => !e.IsErased));
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal("detail1", insert.Name);
            Near(new GeoPoint3(500, 0, 0), insert.Position);
        }

        [Fact]
        public void AName_NotInTheBlockTable_IsLookedForInTheSupportFoldersAfterTheFolderOfTheDrawing()
        {
            WriteDrawing(Path.Combine(_folder, "library", "door.dwg"), 3);
            WriteDrawing(Path.Combine(_folder, "library", "detail1.dwg"), 3);
            WriteDrawing(Path.Combine(_folder, "plans", "detail1.dwg"), 1);
            CadDocument document = Plan();
            document.SupportFolders = new[] { Path.Combine(_folder, "library") };

            Start(document, "-INSERT", "door", P(0, 0), "1", "1", "0");
            Start(document, "-INSERT", "detail1", P(0, 0), "1", "1", "0");

            // A name only the support folder has is found there; one both have comes from the folder of the drawing.
            Assert.Equal(3, document.Database.BlockTable["door"].Count(e => !e.IsErased));
            Assert.Equal(1, document.Database.BlockTable["detail1"].Count(e => !e.IsErased));
        }

        [Fact]
        public void ABlockOfTheDrawingOfThatName_IsInsertedWhateverFileThereIs()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "detail1.dwg"), 2);
            CadDocument document = Plan(d =>
            {
                var own = new DxfBlockTableRecord { Name = "detail1", Origin = new GeoPoint3(0, 0, 0) };
                d.BlockTable.Add(own);
                own.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 0, 0)));
            });

            Start(document, "-INSERT", "detail1", P(0, 0), "1", "1", "0");

            Assert.Equal(1, document.Database.BlockTable["detail1"].Count(e => !e.IsErased));
        }

        [Fact]
        public void AName_WithOnlyADxfBesideTheDrawing_IsNotFound_AsAutoCadLooksForTheDwgOnly()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "detail2.dxf"), 2);
            CadDocument document = Plan();

            CadCommandSession session = Start(document, "-INSERT", "detail2");

            Assert.Contains("\"detail2.dwg\": Can't find file in search path:", session.History);
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.False(document.Database.BlockTable.Has("detail2"));
        }

        [Fact]
        public void APathWithSpaces_Quoted_IsInserted_AndSoIsARelativePathFromTheFolderOfTheDrawing()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "my blocks", "door x.dwg"), 2);
            CadDocument document = Plan();

            Start(
                document,
                "-INSERT",
                "\"" + Path.Combine(_folder, "plans", "my blocks", "door x.dwg").Replace('\\', '/') + "\"",
                P(0, 0),
                "1",
                "1",
                "0"
            );
            Assert.True(document.Database.BlockTable.Has("door x"));

            CadDocument other = Plan();
            Start(other, "-INSERT", "my blocks/door x", P(0, 0), "1", "1", "0");
            Assert.True(other.Database.BlockTable.Has("door x"));
        }

        [Fact]
        public void APathWithAFolderThatIsNotThere_IsNotSearchedForByItsFileNameAlone_AsAutoCadDoesNot()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "door.dwg"), 2);
            WriteDrawing(Path.Combine(_folder, "library", "door2.dwg"), 2);
            CadDocument document = Plan();
            document.SupportFolders = new[] { Path.Combine(_folder, "library") };

            // AutoCAD 2021: "door.dwg": Can't find file in search path, though a door.dwg is in the folder of the drawing.
            Start(document, "-INSERT", Path.Combine(_folder, "no", "such", "door.dwg").Replace('\\', '/'), P(0, 0));
            Start(document, "-INSERT", "no/such/door.dwg", P(0, 0));
            Start(document, "-INSERT", "no/such/door2", P(0, 0));

            Assert.False(document.Database.BlockTable.Has("door"));
            Assert.False(document.Database.BlockTable.Has("door2"));
            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
        }

        [Fact]
        public void AnExplodedInsertOfAName_FoundInTheFolderOfTheDrawing_PlacesItsObjectsLoose()
        {
            WriteDrawing(Path.Combine(_folder, "plans", "detail1.dwg"), 2);
            CadDocument document = Plan();

            Start(document, "-INSERT", "*detail1", P(500, 0), "1", "0");

            Assert.Empty(All<DxfBlockReference>(document.ModelSpace));
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
        }
    }
}
