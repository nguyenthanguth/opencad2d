using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The layer and linetype records a host gets for the references nested in a reference, as AutoCAD 2021's console wrote
    /// them (2026-12-15, nb.dwg with layers WALLB green and ROOFB blue on DASHED, na.dwg with a layer WALLA and nb attached,
    /// the host attaching or overlaying na): <c>na|WALLA</c>, <c>nb|WALLB</c>, <c>nb|ROOFB</c> on <c>nb|DASHED</c> and the
    /// linetype <c>nb|DASHED</c>, each flagged 48 with 1071 0, named after the reference they are in and not after the one
    /// outside it. A nested reference overlaid, one no INSERT places and one whose file is not found bring none; a deeper
    /// one is brought; unloading na flags them 16 and detaching it takes them out.
    /// </summary>
    public class XrefNestedLayerRecordTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefnestrec-" + Guid.NewGuid().ToString("N")
        );

        public XrefNestedLayerRecordTests()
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

        private string PathOf(string name) => Path.Combine(_folder, "xref", name + ".dxf");

        /// <summary>nb.dxf: a line on WALLB (green) and a line on ROOFB (blue, linetype DASHED).</summary>
        private string Nb(string name = "nb", string wall = "WALLB", string roof = "ROOFB")
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var dashed = new DxfLinetypeTableRecord
            {
                Name = "DASHED",
                AsciiDescription = "Dashed",
                NumDashes = 2,
            };
            dashed.SetDashLengthAt(0, 12.0);
            dashed.SetDashLengthAt(1, -6.0);
            dashed.PatternLength = 18.0;
            database.LinetypeTable.Add(dashed);
            database.LayerTable.Add(new DxfLayerTableRecord { Name = wall, ColorIndex = 3 });
            database.LayerTable.Add(
                new DxfLayerTableRecord
                {
                    Name = roof,
                    ColorIndex = 5,
                    LinetypeName = "DASHED",
                }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = wall }
            );
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(1000, 100, 0)) { Layer = roof }
            );
            string path = PathOf(name);
            database.Save(path);
            return path;
        }

        /// <summary>
        /// na.dxf: a line on WALLA and the drawing named inner attached (or overlaid), placed by an INSERT unless it is not to
        /// be; with the records AutoCAD 2021 writes in na for the layers of nb where it is asked to.
        /// </summary>
        private string Na(
            string inner = "nb",
            bool overlay = false,
            bool placed = true,
            bool autocadRecords = false,
            string name = "na",
            string also = null,
            bool unloaded = false
        )
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLA", ColorIndex = 1 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(1000, 500, 0)) { Layer = "WALLA" }
            );
            DxfBlockTableRecord block = overlay
                ? database.OverlayXref(inner + ".dxf", inner)
                : database.AttachXref(inner + ".dxf", inner);

            if (unloaded)
            {
                CadXrefLayers.SetBlockUnloaded(database, inner, true, true);
            }

            if (also != null)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 2000, 0), database.AttachXref(also + ".dxf", also))
                );
            }

            if (placed)
            {
                database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 1000, 0), block));
            }

            string text = database.ToText();

            if (autocadRecords)
            {
                int table = text.IndexOf("  0\nTABLE\n  2\nLAYER\n", StringComparison.Ordinal);
                int end = text.IndexOf("  0\nENDTAB\n", table, StringComparison.Ordinal);
                string records = string.Concat(
                    new[] { ("nb|WALLB", 3), ("nb|ROOFB", 5) }.Select(
                        (r, i) =>
                            "  0\nLAYER\n  5\nFF"
                            + (10 + i)
                            + "\n330\n2\n100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n  2\n"
                            + r.Item1
                            + "\n 70\n48\n 62\n"
                            + r.Item2
                            + "\n  6\nContinuous\n370\n-3\n"
                    )
                );
                text = text.Insert(end, records);
            }

            string path = PathOf(name);
            File.WriteAllText(path, text);
            return path;
        }

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            string path = Path.Combine(_folder, "plans", "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static void Attach(CadDocument document, string option, string path)
        {
            Run(Session(document), "-XREF", option, path, P(0, 0), Enter, Enter, Enter);
        }

        /// <summary>The records of the layers and linetypes with a | in their name: name, flags, colour, linetype, bits of 1071.</summary>
        private static string Records(CadDocument document)
        {
            string layers = string.Join(
                " ",
                document
                    .Database.LayerTable.Cast<DxfLayerTableRecord>()
                    .Where(l => l.Name.IndexOf('|') >= 0)
                    .OrderBy(l => l.Name, StringComparer.Ordinal)
                    .Select(l =>
                        l.Name
                        + "["
                        + (l.IsDependent ? "D" : "")
                        + (l.IsResolved ? "R" : "")
                        + " "
                        + l.ColorIndex
                        + " "
                        + l.LinetypeName
                        + " "
                        + (CadXrefLayers.Overrides(l)?.ToString() ?? "-")
                        + "]"
                    )
            );
            string linetypes = string.Join(
                " ",
                document
                    .Database.LinetypeTable.Cast<DxfLinetypeTableRecord>()
                    .Where(l => l.Name.IndexOf('|') >= 0)
                    .OrderBy(l => l.Name, StringComparer.Ordinal)
                    .Select(l => l.Name + "[" + (l.IsDependent ? "D" : "") + (l.IsResolved ? "R" : "") + "]")
            );
            return layers + " / " + linetypes;
        }

        private const string Both =
            "na|WALLA[DR 1 Continuous 0] nb|ROOFB[DR 5 nb|DASHED 0] nb|WALLB[DR 3 Continuous 0] / nb|DASHED[DR]";

        [Fact]
        public void AttachingAReferenceThatPlacesAnother_BringsTheLayersOfBoth_NamedAfterTheReferenceTheyAreIn()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(Both, Records(document));
        }

        [Fact]
        public void AttachingAFileThatKeepsTheRecordsOfTheNestedLayers_BringsEachOnce()
        {
            Nb();
            string na = Na(autocadRecords: true);
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(Both, Records(document));
        }

        [Fact]
        public void OverlayingAReferenceThatAttachesAnother_BringsTheLayersOfBoth()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();

            Attach(document, "O", na);

            Assert.Equal(Both, Records(document));
        }

        [Fact]
        public void AReferenceNestedAsAnOverlay_BringsNoLayer()
        {
            Nb();
            string na = Na(overlay: true);
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal("na|WALLA[DR 1 Continuous 0] / ", Records(document));
        }

        [Fact]
        public void AReferenceNestedThatNoInsertPlaces_BringsNoLayer()
        {
            Nb();
            string na = Na(placed: false);
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal("na|WALLA[DR 1 Continuous 0] / ", Records(document));
        }

        [Fact]
        public void AReferenceNestedWhoseFileIsNotFound_BringsNoLayer()
        {
            string na = Na();
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal("na|WALLA[DR 1 Continuous 0] / ", Records(document));
        }

        [Fact]
        public void AReferenceNestedTwoDeep_BringsItsLayersNamedAfterItself()
        {
            string nc = Nb("nc", "WALLC", "ROOFC");
            Assert.True(File.Exists(nc));
            string nb = Na("nc", name: "nb");
            string na = Na("nb");
            Assert.True(File.Exists(nb));
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(
                "na|WALLA[DR 1 Continuous 0] nb|WALLA[DR 1 Continuous 0] nc|ROOFC[DR 5 nc|DASHED 0] nc|WALLC[DR 3 Continuous 0] / nc|DASHED[DR]",
                Records(document)
            );
        }

        [Fact]
        public void UnloadingTheReference_FlagsTheLayersOfTheNestedOneToo()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);

            Run(Session(document), "-XREF", "U", "na");

            Assert.Equal(
                "na|WALLA[D 1 Continuous 0] nb|ROOFB[D 5 nb|DASHED 0] nb|WALLB[D 3 Continuous 0] / nb|DASHED[D]",
                Records(document)
            );
        }

        [Fact]
        public void ReloadingTheReference_WritesTheRecordsOfTheNestedLayersTheDrawingLacks()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            Assert.Equal(Both, Records(document));

            // A drawing this program wrote before it kept them: only the reference's own layer.
            document.Database.LayerTable["nb|WALLB"].Erase();
            Assert.DoesNotContain("nb|WALLB", Records(document));

            Run(Session(document), "-XREF", "R", "na");

            Assert.Contains("nb|WALLB[DR 3 Continuous 0]", Records(document));
        }

        [Fact]
        public void DetachingTheReference_TakesTheRecordsOfTheNestedLayersOutToo()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            Assert.Equal(Both, Records(document));

            Run(Session(document), "-XREF", "D", "na");

            Assert.Equal(" / ", Records(document));
        }

        [Fact]
        public void DetachingTheReference_KeepsTheLayersOfANestedOneTheDrawingAttachesItself()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", nb);
            Attach(document, "A", na);
            Assert.Equal(Both, Records(document));

            Run(Session(document), "-XREF", "D", "na");

            Assert.Equal("nb|ROOFB[DR 5 nb|DASHED 0] nb|WALLB[DR 3 Continuous 0] / nb|DASHED[DR]", Records(document));
        }

        [Fact]
        public void UnloadingTheReference_KeepsTheLayersOfANestedOneTheDrawingAttachesItself()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", nb);
            Attach(document, "A", na);

            Run(Session(document), "-XREF", "U", "na");

            Assert.Equal(
                "na|WALLA[D 1 Continuous 0] nb|ROOFB[DR 5 nb|DASHED 0] nb|WALLB[DR 3 Continuous 0] / nb|DASHED[DR]",
                Records(document)
            );
        }

        [Fact]
        public void ThePickInsideTheNestedReference_TurnsOffItsLayerWithoutFallingBack()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            CadCommandSession session = Session(document);

            Run(session, "LAYOFF", P(500, 1000));

            Assert.True(document.Database.LayerTable["nb|WALLB"].IsOff);
            Assert.DoesNotContain(session.History, line => line.Contains("is not in the drawing"));
        }

        [Fact]
        public void DetachingTheReference_KeepsTheRecordsOfANestedOneTheDrawingHoldsUnloaded()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", nb);
            Attach(document, "A", na);
            Run(Session(document), "-XREF", "U", "nb");

            Run(Session(document), "-XREF", "D", "na");

            Assert.Equal("nb|ROOFB[D 5 nb|DASHED 0] nb|WALLB[D 3 Continuous 0] / nb|DASHED[D]", Records(document));
        }

        [Fact]
        public void AttachingAReferenceThatPlacesOneTheDrawingHoldsUnloaded_LeavesItsRecordsAsTheyWere()
        {
            // AutoCAD 2021 (accoreconsole): nb attached then unloaded, then na that places nb attached: nb|WALLB, nb|ROOFB and
            // nb|DASHED stay 16, na|WALLA is 48.
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", nb);
            Run(Session(document), "-XREF", "U", "nb");

            Attach(document, "A", na);

            Assert.Equal(
                "na|WALLA[DR 1 Continuous 0] nb|ROOFB[D 5 nb|DASHED 0] nb|WALLB[D 3 Continuous 0] / nb|DASHED[D]",
                Records(document)
            );
        }

        [Fact]
        public void AReferenceNestedThatItsDrawingHasUnloaded_BringsNoLayer()
        {
            // AutoCAD 2021 (accoreconsole): na saved with nb unloaded, attached to a host, brought na's layer alone.
            Nb();
            string na = Na(unloaded: true);
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal("na|WALLA[DR 1 Continuous 0] / ", Records(document));
        }

        [Fact]
        public void ReloadingTheReference_ReadsAgainTheNestedOneThatChanged()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            Assert.DoesNotContain("nb|ROOFNEW", Records(document));

            // nb gains a layer, its file written a minute on.
            Nb(roof: "ROOFNEW");
            File.SetLastWriteTimeUtc(nb, DateTime.UtcNow.AddMinutes(1));
            Run(Session(document), "-XREF", "R", "na");

            Assert.Contains("nb|ROOFNEW[DR 5 nb|DASHED 0]", Records(document));
        }

        [Fact]
        public void AReferenceTwoOthersPlace_IsBroughtOnce()
        {
            Nb("nd", "WALLD", "ROOFD");
            Na("nd", name: "nb");
            Na("nd", name: "nc");
            string na = Na("nb", also: "nc");
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(
                "na|WALLA[DR 1 Continuous 0] nb|WALLA[DR 1 Continuous 0] nc|WALLA[DR 1 Continuous 0] nd|ROOFD[DR 5 nd|DASHED 0] nd|WALLD[DR 3 Continuous 0] / nd|DASHED[DR]",
                Records(document)
            );
        }
    }
}
