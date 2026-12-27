using System;
using System.IO;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A .ttf file beside the drawing that Windows has not installed is drawn in the drawing font and listed as missing, where
    /// the fonts have a replacement: as AutoCAD 2021 draws it, and as the library measures it.
    /// </summary>
    public sealed class UninstalledFontFileTests
    {
        private const string Name = "ghnotinstalled.ttf";

        [Theory]
        [InlineData(CadFonts.BuiltInName, true)]
        [InlineData("", false)]
        public void ItIsMissingOnlyWhereThereIsAReplacement(string replacement, bool missing)
        {
            string folder = Path.Combine(Path.GetTempPath(), "c24-font-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string arial = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf");
                File.Copy(arial, Path.Combine(folder, Name));
                var database = new DxfDatabase("AC1027");
                database.TextStyleTable["Standard"].FileName = CadFonts.BuiltInName + ".shx";
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "T", FileName = Name });
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "A", FileName = "arial.ttf" });
                CadDocument document = CadDocument.From(database, Path.Combine(folder, "plan.dxf"));
                document.Fonts = new CadFonts(new[] { folder }, replacement, null, family => family == "Arial");

                string[] listed = missing ? new[] { Name } : new string[0];
                Assert.Equal(listed, document.FindMissingTrueTypeFonts());
                string drawn = document.Fonts.FaceOf(Name, null, null, folder).Name;
                Assert.Equal(missing ? Name : Path.Combine(folder, Name), drawn, ignoreCase: true);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // AutoCAD 2021 (accoreconsole): a copy of comic.ttf named by its full path draws in its replacement; one whose file
        // name Windows has installed draws.
        [Theory]
        [InlineData(Name, true)]
        [InlineData("arial.ttf", false)]
        public void AFullPathIsMissingWhereWindowsHasNoFileOfItsName(string file, bool missing)
        {
            string folder = Path.Combine(Path.GetTempPath(), "c24-font-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, file);
                File.Copy(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"), path);
                var database = new DxfDatabase("AC1027");
                database.TextStyleTable["Standard"].FileName = CadFonts.BuiltInName + ".shx";
                database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = "T", FileName = path });
                CadDocument document = CadDocument.From(database, Path.Combine(folder, "plan.dxf"));
                document.Fonts = new CadFonts(new string[0], CadFonts.BuiltInName, null, family => family == "Arial");

                Assert.Equal(missing ? 1 : 0, document.FindMissingTrueTypeFonts().Count);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
