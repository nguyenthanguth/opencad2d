using System;
using System.IO;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// -XREF Unload of a reference under VISRETAIN 0 takes out the layers and linetypes the drawing does not use, as AutoCAD
    /// 2021's console took out <c>x|WALL</c> and <c>x|DASHED</c>, and keeps those an object of the drawing is on, draws with or
    /// points at, flagged unresolved; one undo step brings them all back.
    /// </summary>
    public class XrefUnloadRecordsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefunloadrecords-" + Guid.NewGuid().ToString("N")
        );

        public XrefUnloadRecordsTests()
        {
            Directory.CreateDirectory(Path.Combine(_folder, "xref"));
            Directory.CreateDirectory(Path.Combine(_folder, "plans"));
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

        /// <summary>
        /// Saves a drawing with the names its objects have in the placeholders given by those of the records of a reference
        /// (<c>grid|L5</c>), as the API takes no object on a layer with a | in its name.
        /// </summary>
        internal static void SaveNaming(DxfDatabase database, string path, params string[] placeholdersAndNames)
        {
            string text = database.ToText();

            for (int i = 0; i < placeholdersAndNames.Length; i += 2)
            {
                text = text.Replace("\n" + placeholdersAndNames[i] + "\n", "\n" + placeholdersAndNames[i + 1] + "\n");
            }

            // AutoCAD opens no DXF whose record x|NAME is not flagged as a reference's.
            File.WriteAllText(path, TestDrawings.FlaggedAsOfReferences(text));
        }

        private static DxfLinetypeTableRecord Dashed(string name)
        {
            var linetype = new DxfLinetypeTableRecord { Name = name, NumDashes = 2 };
            linetype.SetDashLengthAt(0, 4);
            linetype.SetDashLengthAt(1, -2);
            return linetype;
        }

        /// <summary>
        /// grid.dxf with the linetypes G_DASH, G_CENT, G_DOT and G_SPARE and the layers G0 (G_DASH), G1 (G_CENT), G2 (G_DASH) and
        /// G3 (G_DOT).
        /// </summary>
        private string Grid()
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            foreach (string name in new[] { "G_DASH", "G_CENT", "G_DOT", "G_SPARE" })
            {
                database.LinetypeTable.Add(Dashed(name));
            }

            database.LayerTable.Add(new DxfLayerTableRecord { Name = "G0", LinetypeName = "G_DASH" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "G1", LinetypeName = "G_CENT" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "G2", LinetypeName = "G_DASH" });
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "G3", LinetypeName = "G_DOT" });
            string path = Path.Combine(_folder, "xref", "grid.dxf");
            database.Save(path);
            return path;
        }

        /// <summary>
        /// A drawing under VISRETAIN 0 with a line on <c>grid|G1</c>, which
        /// attaches grid.
        /// </summary>
        private CadDocument Host(string grid, out CadCommandSession session)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Visretain = false;
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "ZZ_G1" }
            );
            string path = Path.Combine(_folder, "plans", "host.dxf");
            SaveNaming(database, path, "ZZ_G1", "grid|G1");
            CadDocument document = CadDocument.Open(path);
            session = Session(document);
            Run(session, "-XREF", "A", grid, P(0, 0), Enter, Enter, Enter);
            return document;
        }

        [Fact]
        public void UnloadingUnderVisretainZero_TakesOutTheLayersAndLinetypesNothingUses_AndKeepsTheRestFlaggedUnresolved()
        {
            CadDocument document = Host(Grid(), out CadCommandSession session);
            string attached = document.Database.ToText();
            Assert.True(document.Database.LayerTable["grid|G0"].IsResolved);

            Run(session, "-XREF", "U", "grid");

            DxfDatabase database = document.Database;
            Assert.False(database.LayerTable.Has("grid|G0"));
            Assert.False(database.LayerTable.Has("grid|G2"));
            Assert.False(database.LayerTable.Has("grid|G3"));
            Assert.False(database.LinetypeTable.Has("grid|G_DASH"));
            Assert.False(database.LinetypeTable.Has("grid|G_SPARE"));

            // The line on grid|G1 keeps it, and the linetype it draws with, which nothing of the drawing is on by itself.
            Assert.True(database.LayerTable["grid|G1"].IsDependent);
            Assert.False(database.LayerTable["grid|G1"].IsResolved);
            Assert.True(database.LinetypeTable["grid|G_CENT"].IsDependent);
            Assert.False(database.LinetypeTable["grid|G_CENT"].IsResolved);
            // The layer G3 is gone, and G_DOT, which only it drew with, with it.
            Assert.False(database.LinetypeTable.Has("grid|G_DOT"));

            Assert.Equal("-XREF", document.NextUndo.Name);
            Assert.True(document.Undo());
            Assert.Equal(attached, document.Database.ToText());
            Assert.True(document.Database.LayerTable["grid|G0"].IsResolved);
            Assert.True(document.Database.LayerTable["grid|G1"].IsResolved);
            Assert.True(document.Database.LinetypeTable["grid|G_SPARE"].IsResolved);
        }

        [Fact]
        public void UnloadingUnderVisretainOne_FlagsTheRecordsAndTakesNoneOut()
        {
            CadDocument document = Host(Grid(), out CadCommandSession session);
            document.Database.Visretain = true;

            Run(session, "-XREF", "U", "grid");

            Assert.True(document.Database.LayerTable.Has("grid|G0"));
            Assert.False(document.Database.LayerTable["grid|G0"].IsResolved);
            Assert.True(document.Database.LinetypeTable.Has("grid|G_SPARE"));
            Assert.False(document.Database.LinetypeTable["grid|G_SPARE"].IsResolved);
        }
    }
}
