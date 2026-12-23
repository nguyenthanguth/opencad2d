using System;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Options' "Save as" for WBLOCK, DXFOUT and the Save As of a drawing that is a DXF, as AutoCAD 2021 has them
    /// (accoreconsole, FILEDIA 0, the profile's DefaultFormatForSave set and put back): WBLOCK writes its version, after a
    /// SAVEAS 2000 too; DXFOUT writes the version SAVEAS chose, else its; a DXF drawing's SAVEAS offers its type.
    /// </summary>
    public class SaveFormatExportTests : IDisposable
    {
        private const string Dwg2010 = "AutoCAD 2010/LT2010 Drawing (*.dwg)";
        private const string Dxf2004 = "AutoCAD 2004/LT2004 DXF (*.dxf)";

        private readonly string _folder = Path.Combine(Path.GetTempPath(), "gk", "fs2-" + Guid.NewGuid().ToString("N"));

        public SaveFormatExportTests() => Directory.CreateDirectory(_folder);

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

        private string InFolder(string name) => Path.Combine(_folder, name);

        private CadDocument Named(string name)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            string source = InFolder("source-" + Guid.NewGuid().ToString("N") + ".dxf");
            database.Save(source);
            CadDocument document = CadDocument.Open(source);
            document.SaveAs(InFolder(name));
            return CadDocument.Open(InFolder(name));
        }

        private static string Version(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 6);

        private static string DxfVersion(string path)
        {
            string[] lines = File.ReadAllLines(path);
            return lines[Array.IndexOf(lines, "$ACADVER") + 2];
        }

        [Fact]
        public void Wblock_WritesTheVersionOfSaveAs_WhateverSaveAsChose()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;
            CadCommandSession session = Session(document);

            Run(session, "-WBLOCK", InFolder("whole.dwg"), "*");
            Assert.Equal("AC1024", Version(InFolder("whole.dwg")));

            Run(session, "SAVEAS", "2000", InFolder("named.dwg"));
            Run(session, "-WBLOCK", InFolder("after.dwg"), "*");
            Assert.Equal("AC1024", Version(InFolder("after.dwg")));
        }

        [Fact]
        public void Wblock_UnderADxfTypeOfSaveAs_WritesADwgOfItsVersion()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dxf2004;

            Run(Session(document), "-WBLOCK", InFolder("whole.dwg"), "*");

            Assert.Equal("AC1018", Version(InFolder("whole.dwg")));
        }

        [Theory]
        [InlineData(Dwg2010, "AC1032")]
        [InlineData(Dxf2004, "AC1018")]
        [InlineData("AutoCAD R12/LT2 DXF (*.dxf)", "AC1009")]
        public void Wblock_ToADxfName_WritesADxfOf2018UnderADwgType_AndOfADxfTypeItsVersion(string type, string version)
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => type;

            Run(Session(document), "-WBLOCK", InFolder("whole.dxf"), "*");

            Assert.Equal(version, DxfVersion(InFolder("whole.dxf")));
        }

        [Fact]
        public void Dxfout_UnderADwgType_WritesADxfOfItsVersion_WhereWblockWrites2018()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dwg2010;

            Run(Session(document), "DXFOUT", InFolder("out.dxf"), Enter);

            Assert.Equal("AC1024", DxfVersion(InFolder("out.dxf")));
        }

        [Fact]
        public void Dxfout_WritesTheVersionOfSaveAs_AndAfterASaveAsItsVersion()
        {
            CadDocument document = Named("master.dwg");
            document.DefaultSaveType = () => Dxf2004;
            CadCommandSession session = Session(document);

            Run(session, "DXFOUT", InFolder("first.dxf"), Enter);
            Assert.Equal("AC1018", DxfVersion(InFolder("first.dxf")));

            Run(session, "SAVEAS", "2000", InFolder("named.dwg"));
            Run(session, "DXFOUT", InFolder("second.dxf"), Enter);
            Assert.Equal("AC1015", DxfVersion(InFolder("second.dxf")));
        }

        [Fact]
        public void SaveAs_OfADxfDrawing_OffersTheDwgTypeOfSaveAs()
        {
            CadDocument document = Named("plan.dxf");
            document.DefaultSaveType = () => Dwg2010;
            CadCommandSession session = Session(document);

            Run(session, "SAVEAS", Enter, InFolder("out"));

            Assert.Contains("Current file format: AutoCAD 2010(LT2010) Drawing", session.History);
            Assert.Equal("AC1024", Version(InFolder("out.dwg")));
        }

        [Fact]
        public void SaveAs_OfADxfDrawing_OffersTheDxfTypeOfSaveAs()
        {
            CadDocument document = Named("plan.dxf");
            document.DefaultSaveType = () => Dxf2004;
            CadCommandSession session = Session(document);

            Run(session, "SAVEAS", Enter, Enter, InFolder("out"));

            Assert.Contains("Current file format: AutoCAD 2004 DXF Format", session.History);
            Assert.Equal("AC1018", DxfVersion(InFolder("out.dxf")));
        }

        [Fact]
        public void WithNoSaveAsOption_WblockAndDxfoutAreAsBefore()
        {
            CadDocument document = Named("master.dwg");
            CadCommandSession session = Session(document);

            Run(session, "-WBLOCK", InFolder("whole.dwg"), "*");
            Run(session, "DXFOUT", InFolder("out.dxf"), Enter);

            Assert.Equal("AC1032", Version(InFolder("whole.dwg")));
            Assert.Equal("AC1032", DxfVersion(InFolder("out.dxf")));
        }
    }
}
