using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.SheetSets;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>A picture or an underlay of a bound reference left out of the package keeps the path it had, not the sender's.</summary>
    public sealed class EtransmitUntickedBoundPictureTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "etransmit-" + Guid.NewGuid().ToString("N")
        );

        public void Dispose()
        {
            try
            {
                Directory.Delete(CadSettingsFile.LongDirectoryIfNeeded(_folder), true);
            }
            catch (IOException)
            {
                // A file a watcher still holds is left for the system to clear.
            }
        }

        private static void Bytes(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
        }

        private static string Save(DxfDatabase database, string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            CadDocument.From(database, Path.GetFileName(path)).SaveAs(path);
            return path;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Bind_AnUntickedPictureOfTheReference_KeepsThePathItHad(bool insert)
        {
            string project = Path.Combine(_folder, "Projects", "Tower");
            Bytes(Path.Combine(project, "Model", "logo.png"), "GRID PICTURE");
            Bytes(Path.Combine(project, "Model", "site.pdf"), "%PDF GRID");
            DxfDatabase grid = SheetSetTestDrawings.Build("Sheet");
            DxfDBDictionary images = DxfRasterImageDef.CreateImageDictionary(grid);
            var picture = new DxfRasterImageDef("logo.png", new GeoVector2(40, 30));
            images.SetAt("gridlogo", picture);
            grid.ModelSpace.AppendEntity(new DxfRasterImage(picture));
            var definition = new DxfPdfDefinition("site.pdf", "1");
            DxfPdfDefinition.CreatePdfDictionary(grid).SetAt("gridsite", definition);
            grid.ModelSpace.AppendEntity(new DxfPdfUnderlay(definition));
            Save(grid, Path.Combine(project, "Model", "grid.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            plan.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 0, 0), plan.AttachXref("Model\\grid.dwg", "grid"))
            );
            string path = Save(plan, Path.Combine(project, "plan.dwg"));
            var setup = new CadTransmittalSetup
            {
                PackageType = CadTransmittalPackageType.Folder,
                IncludeFonts = false,
                BindExternalReferences = true,
                BindAsInsert = insert,
            };
            var transmittal = CadTransmittal.ForDrawing(CadDocument.Open(path), setup, _folder);
            var files = transmittal.Gather(null);

            foreach (
                CadTransmittalFile file in files.Where(f =>
                    f.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                    || f.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)
                )
            )
            {
                file.IsIncluded = false;
            }

            string folder = Path.Combine(_folder, "out");
            transmittal.Write(files, folder);

            DxfDatabase copy = CadDrawingFile.Open(Path.Combine(folder, "plan.dwg"));
            string bound = insert ? string.Empty : "grid$0$";
            Assert.Equal(
                "logo.png",
                ((DxfRasterImageDef)CadXrefManager.Images(copy)[bound + "gridlogo"]).SourceFileName
            );
            Assert.Equal("site.pdf", ((DxfPdfDefinition)CadXrefManager.Pdfs(copy)[bound + "gridsite"]).SourceFileName);
        }

        // A picture of a drawing, named by the text given.
        private static void Picture(DxfDatabase database, string key, string text)
        {
            var picture = new DxfRasterImageDef(text, new GeoVector2(40, 30));
            DxfRasterImageDef.CreateImageDictionary(database).SetAt(key, picture);
            database.ModelSpace.AppendEntity(new DxfRasterImage(picture));
        }

        // A drawing in a folder of its own with a logo.png beside it that it names.
        private static DxfDatabase Reference(string folder, string key)
        {
            Bytes(Path.Combine(folder, "logo.png"), key);
            DxfDatabase database = SheetSetTestDrawings.Build("Sheet");
            Picture(database, key, "logo.png");
            return database;
        }

        private static void Attach(DxfDatabase host, string text, string name) =>
            host.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), host.AttachXref(text, name)));

        // Writes the package with every reference bound, the pictures the predicate picks left out, and opens its copy.
        private CadDocument Send(string path, Func<CadTransmittalFile, bool> unticked)
        {
            var setup = new CadTransmittalSetup
            {
                PackageType = CadTransmittalPackageType.Folder,
                IncludeFonts = false,
                BindExternalReferences = true,
            };
            var transmittal = CadTransmittal.ForDrawing(CadDocument.Open(path), setup, _folder);
            var files = transmittal.Gather(null);

            foreach (CadTransmittalFile file in files.Where(unticked))
            {
                file.IsIncluded = false;
            }

            string folder = Path.Combine(_folder, "out");
            transmittal.Write(files, folder);
            return CadDocument.Open(Path.Combine(folder, "plan.dwg"));
        }

        private static string NamedBy(CadDocument copy, string key) =>
            ((DxfRasterImageDef)CadXrefManager.Images(copy.Database)[key]).SourceFileName;

        private static bool Png(CadTransmittalFile file) =>
            file.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase);

        // The drawing has a logo.png of its own, sent beside the copy: the one left out must not show it.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Bind_AnUntickedPictureNamedAsOneSent_IsNamedSoThatNothingIsFound(bool nested)
        {
            string project = Path.Combine(_folder, "Projects", "Tower");
            Bytes(Path.Combine(project, "logo.png"), "OWN PICTURE");
            DxfDatabase grid;

            if (nested)
            {
                string deep = Path.Combine(project, "Model", "Inner");
                Save(Reference(deep, "deeplogo"), Path.Combine(deep, "inner.dwg"));
                grid = SheetSetTestDrawings.Build("Sheet");
                Attach(grid, "Inner\\inner.dwg", "inner");
            }
            else
            {
                grid = Reference(Path.Combine(project, "Model"), "gridlogo");
            }

            Save(grid, Path.Combine(project, "Model", "grid.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Picture(plan, "own", "logo.png");
            Attach(plan, "Model\\grid.dwg", "grid");
            string own = Path.Combine(project, "logo.png");

            CadDocument copy = Send(Save(plan, Path.Combine(project, "plan.dwg")), f =>
                Png(f) && !CadSheetSetDrawings.Same(f.Source, own)
            );

            string key = nested ? "inner$0$deeplogo" : "grid$0$gridlogo";
            string named = NamedBy(copy, key);
            Assert.Equal(nested ? "Inner\\logo (not sent).png" : "Model\\logo (not sent).png", named);
            Assert.Null(copy.Xrefs.Locate(named));
            Assert.NotNull(copy.Xrefs.Locate(NamedBy(copy, "own")));
        }

        // Two references each with a logo.png of its own: with one sent, the other's must not show it; with neither,
        // there is nothing to find and each keeps its path.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Bind_TwoReferencesOfOnePictureName(bool oneSent)
        {
            string project = Path.Combine(_folder, "Projects", "Tower");
            string north = Path.Combine(project, "North");
            string south = Path.Combine(project, "South");
            Save(Reference(north, "northlogo"), Path.Combine(north, "north.dwg"));
            Save(Reference(south, "southlogo"), Path.Combine(south, "south.dwg"));
            DxfDatabase plan = SheetSetTestDrawings.Build("Sheet");
            Attach(plan, "North\\north.dwg", "north");
            Attach(plan, "South\\south.dwg", "south");
            string sent = Path.Combine(north, "logo.png");

            CadDocument copy = Send(Save(plan, Path.Combine(project, "plan.dwg")), f =>
                Png(f) && !(oneSent && CadSheetSetDrawings.Same(f.Source, sent))
            );

            string other = NamedBy(copy, "south$0$southlogo");
            Assert.Equal(oneSent ? "South\\logo (not sent).png" : "logo.png", other);
            Assert.Null(copy.Xrefs.Locate(other));

            if (oneSent)
            {
                Assert.NotNull(copy.Xrefs.Locate(NamedBy(copy, "north$0$northlogo")));
            }
            else
            {
                Assert.Equal("logo.png", NamedBy(copy, "north$0$northlogo"));
            }
        }
    }
}
