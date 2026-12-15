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
    /// What a reload and the attach of a reference that places others leave in the drawing, as AutoCAD 2021's console did
    /// (2026-12-15, nb.dwg with layers WALLB and ROOFB on DASHED, nb attached in na, the host attaching na or nb): a reload takes out
    /// the layers its file no longer has (<c>nb|ROOFB</c> gone, <c>nb|ROOFNEW</c> written), also where a viewport freezes one,
    /// which then freezes nothing, and flags a linetype it no longer has 16 without taking it out; a reload of na says
    /// <c>Reload Xref "nb": nb.dwg</c> and <c>"nb" loaded: path</c> for a nested reference whose file changed;
    /// and the host holds a block <c>nb</c> (70 of 36, the path na holds for it) for each reference nested, and <c>*U1</c>
    /// (70 of 1) where na overlays one.
    /// </summary>
    public class XrefReloadParityTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefreload-" + Guid.NewGuid().ToString("N")
        );

        public XrefReloadParityTests()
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

        private int _stamp;

        /// <summary>
        /// nb.dxf: a line on WALLB (green) and one on each layer of <paramref name="roofs"/> (blue); the first of them on DASHED,
        /// which the drawing holds unless <paramref name="dashed"/> is false. The file is dated a minute later each time it is written.
        /// </summary>
        private string Nb(string name = "nb", string[] roofs = null, bool dashed = true)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            if (dashed)
            {
                var line = new DxfLinetypeTableRecord
                {
                    Name = "DASHED",
                    AsciiDescription = "Dashed",
                    NumDashes = 2,
                };
                line.SetDashLengthAt(0, 12.0);
                line.SetDashLengthAt(1, -6.0);
                line.PatternLength = 18.0;
                database.LinetypeTable.Add(line);
            }

            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLB", ColorIndex = 3 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALLB" }
            );

            foreach (string roof in roofs ?? new[] { "ROOFB" })
            {
                database.LayerTable.Add(
                    new DxfLayerTableRecord
                    {
                        Name = roof,
                        ColorIndex = 5,
                        LinetypeName = dashed ? "DASHED" : null,
                    }
                );
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 100, 0), new GeoPoint3(1000, 100, 0)) { Layer = roof }
                );
            }

            string path = PathOf(name);
            database.Save(path);
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(++_stamp));
            return path;
        }

        /// <summary>na.dxf: a line on WALLA, the drawing <paramref name="inner"/> attached and placed, or overlaid.</summary>
        private string Na(string inner = "nb", bool overlay = false, string name = "na", string also = null)
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLA", ColorIndex = 1 });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 500, 0), new GeoPoint3(1000, 500, 0)) { Layer = "WALLA" }
            );
            DxfBlockTableRecord block = overlay
                ? database.OverlayXref(inner + ".dxf", inner)
                : database.AttachXref(inner + ".dxf", inner);
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 1000, 0), block));

            if (also != null)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 2000, 0), database.OverlayXref(also + ".dxf", also))
                );
            }

            string path = PathOf(name);
            database.Save(path);
            return path;
        }

        private CadDocument Host()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            string path = Path.Combine(_folder, "plans", "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        private static void Attach(CadDocument document, string option, string path)
        {
            Run(Session(document), "-XREF", option, path, P(0, 0), Enter, Enter, Enter);
        }

        /// <summary>The layers and linetypes with a | in their name: name, flags (D dependent, R resolved), colour or nothing.</summary>
        private static string Records(CadDocument document)
        {
            string layers = string.Join(
                " ",
                document
                    .Database.LayerTable.Cast<DxfLayerTableRecord>()
                    .Where(l => l.Name.IndexOf('|') >= 0)
                    .OrderBy(l => l.Name, StringComparer.Ordinal)
                    .Select(l => l.Name + "[" + (l.IsDependent ? "D" : "") + (l.IsResolved ? "R" : "") + "]")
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

        [Fact]
        public void AReferenceReloaded_LosesTheLayersItsFileNoLongerHas_AndGainsTheNewOnes()
        {
            Nb();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));
            Assert.Equal("nb|ROOFB[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));

            Nb(roofs: new[] { "ROOFNEW" });
            Run(Session(document), "-XREF", "R", "nb");

            Assert.Equal("nb|ROOFNEW[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));
        }

        [Fact]
        public void AReferenceNestedInAReloadedOne_LosesTheLayersItsFileNoLongerHas()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            Assert.Equal("na|WALLA[DR] nb|ROOFB[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));

            Nb(roofs: new[] { "ROOFNEW" });
            Run(Session(document), "-XREF", "R", "na");

            Assert.Equal("na|WALLA[DR] nb|ROOFNEW[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));
        }

        [Fact]
        public void ALinetypeTheReloadedFileNoLongerHas_IsFlagged16AndKept()
        {
            Nb();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));

            Nb(roofs: new string[0], dashed: false);
            Run(Session(document), "-XREF", "R", "nb");

            Assert.Equal("nb|WALLB[DR] / nb|DASHED[D]", Records(document));
        }

        [Fact]
        public void TheReloadUndone_BringsTheLayersBack()
        {
            Nb();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));
            Nb(roofs: new[] { "ROOFNEW" });
            Run(Session(document), "-XREF", "R", "nb");
            Assert.DoesNotContain("nb|ROOFB", Records(document));

            Assert.True(document.Undo());

            Assert.Equal("nb|ROOFB[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));
        }

        [Fact]
        public void ALayerAViewportFreezes_IsTakenOutAllTheSame_AndTheViewportFreezesNothing()
        {
            Nb();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));
            CadSpace layout = document.Spaces.Single(s => !s.IsModel);
            string handle = null;
            document.ApplyEdit("VPORTS", null, s =>
            {
                var viewport = new DxfViewport
                {
                    CenterPoint = new GeoPoint3(100, 100, 0),
                    Width = 100,
                    Height = 100,
                };
                s.Append(layout, viewport);
                viewport.FreezeLayersInViewport(new[] { s.Database.LayerTable["nb|ROOFB"] });
                handle = viewport.Handle;
            });

            string Frozen() =>
                string.Join(",", ((DxfViewport)document.FindEntity(handle)).GetFrozenLayers().Select(l => l.Name));

            Assert.Equal("nb|ROOFB", Frozen());

            Nb(roofs: new[] { "ROOFNEW" });
            Run(Session(document), "-XREF", "R", "nb");

            Assert.Equal("nb|ROOFNEW[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));
            Assert.Equal("", Frozen());
            Assert.True(document.Undo());
            Assert.Equal("nb|ROOFB", Frozen());
        }

        [Fact]
        public void ALayerAnObjectIsOn_IsFlagged16AndKept_ItsObjectKeepsItsLayer()
        {
            Nb();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));

            // A line on the layer, as a file a program that does not keep objects off the layers of a reference wrote it.
            string text = document.Database.ToText();
            int end = text.IndexOf(
                "  0\nENDSEC\n",
                text.IndexOf("  2\nENTITIES\n", StringComparison.Ordinal),
                StringComparison.Ordinal
            );
            text = text.Insert(
                end,
                "  0\nLINE\n  5\nFFF\n  8\nnb|ROOFB\n 10\n0.0\n 20\n0.0\n 30\n0.0\n 11\n5.0\n 21\n5.0\n 31\n0.0\n"
            );
            string path = Path.Combine(_folder, "plans", "marked.dxf");
            File.WriteAllText(path, text);
            document = CadDocument.Open(path);
            DxfLine line = document.Database.ModelSpace.OfType<DxfLine>().Single();
            Assert.Equal("nb|ROOFB", line.Layer);

            Nb(roofs: new[] { "ROOFNEW" });
            Run(Session(document), "-XREF", "R", "nb");

            Assert.Equal("nb|ROOFB[D] nb|ROOFNEW[DR] nb|WALLB[DR] / nb|DASHED[DR]", Records(document));
            Assert.Equal("nb|ROOFB", line.Layer);
        }

        [Fact]
        public void TheReloadOfAParent_SaysEachNestedReferenceItReadsAnew_AsAReloadOfItsOwn()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            CadCommandSession session = Session(document);

            Nb(roofs: new[] { "ROOFNEW" });
            Run(session, "-XREF", "R", "na");

            string[] said = session.History.Skip(session.History.Count - 4).ToArray();
            Assert.Equal("Reload Xref \"na\": ..\\xref\\na.dxf", said[0]);
            Assert.Equal("Reload Xref \"nb\": nb.dxf", said[2]);
            Assert.Equal("\"nb\" loaded: " + Path.GetFullPath(nb), said[3]);
        }

        [Fact]
        public void TheReloadOfAParent_SaysEachLoadedNestedReference_ChangedOrNot()
        {
            string nb = Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "R", "na");

            string[] said = session.History.Skip(session.History.Count - 4).ToArray();
            Assert.Equal("Reload Xref \"na\": ..\\xref\\na.dxf", said[0]);
            Assert.Equal("Reload Xref \"nb\": nb.dxf", said[2]);
            Assert.Equal("\"nb\" loaded: " + Path.GetFullPath(nb), said[3]);
        }

        [Fact]
        public void TheReloadOfAParent_LeavesOutANestedReferenceTheDrawingHoldsUnloaded()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));
            Attach(document, "A", na);
            Run(Session(document), "-XREF", "U", "nb");
            CadCommandSession session = Session(document);

            Run(session, "-XREF", "R", "na");

            Assert.DoesNotContain(session.History, line =>
                line.StartsWith("Reload Xref \"nb\"", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void TheReloadOfAParent_LeavesTheLayersOfANestedNameTheHostAttachesFromAnotherFile()
        {
            Nb();
            string other = Path.Combine(_folder, "other");
            Directory.CreateDirectory(other);
            DxfDatabase inner = CadTemplate.CreateMetric();
            inner.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLB", ColorIndex = 3 });
            inner.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALLB" }
            );
            inner.Save(Path.Combine(other, "nb.dxf"));
            DxfDatabase outer = CadTemplate.CreateMetric();
            outer.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLA", ColorIndex = 1 });
            outer.ModelSpace.AppendEntity(
                new DxfBlockReference(new GeoPoint3(0, 1000, 0), outer.AttachXref("nb.dxf", "nb"))
            );
            string na = Path.Combine(other, "na.dxf");
            outer.Save(na);
            CadDocument document = Host();
            Attach(document, "A", PathOf("nb"));
            Attach(document, "A", na);
            string before = Records(document);
            Assert.Contains("nb|ROOFB[DR]", before);

            Run(Session(document), "-XREF", "R", "na");

            Assert.Equal(before, Records(document));
        }

        [Fact]
        public void TheReloadOfAParentInASubfolder_PrunesTheLayersOfItsNestedFile_WhateverFileOfThatNameLiesBesideTheHost()
        {
            // The host is in plans; na is in xref\\sub and attaches nb.dxf, which is xref\\sub\\nb.dxf; plans\\nb.dxf is another drawing.
            string sub = Path.Combine(_folder, "xref", "sub");
            Directory.CreateDirectory(sub);
            DxfDatabase beside = CadTemplate.CreateMetric();
            beside.LayerTable.Add(new DxfLayerTableRecord { Name = "OTHER" });
            beside.Save(Path.Combine(_folder, "plans", "nb.dxf"));

            void WriteNb(string roof, int minutes)
            {
                DxfDatabase nb = CadTemplate.CreateMetric();
                nb.LayerTable.Add(new DxfLayerTableRecord { Name = "WALLB", ColorIndex = 3 });
                nb.LayerTable.Add(new DxfLayerTableRecord { Name = roof, ColorIndex = 5 });
                nb.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1000, 0, 0)) { Layer = "WALLB" }
                );
                string path = Path.Combine(sub, "nb.dxf");
                nb.Save(path);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(minutes));
            }

            WriteNb("ROOFB", 1);
            DxfDatabase na = CadTemplate.CreateMetric();
            na.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 1000, 0), na.AttachXref("nb.dxf", "nb")));
            string naPath = Path.Combine(sub, "na.dxf");
            na.Save(naPath);
            CadDocument document = Host();
            Attach(document, "A", naPath);
            Assert.Contains("nb|ROOFB[DR]", Records(document));

            WriteNb("ROOFNEW", 2);
            Run(Session(document), "-XREF", "R", "na");

            Assert.Equal("nb|ROOFNEW[DR] nb|WALLB[DR] / ", Records(document));
        }

        private static string[] Blocks(CadDocument document) =>
            document
                .Database.BlockTable.Cast<DxfBlockTableRecord>()
                .Where(b => !b.IsLayout)
                .Select(b => b.Name + (b.IsFromExternalReference ? (b.IsResolved ? " 36 " : " 4 ") + b.PathName : ""))
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToArray();

        [Fact]
        public void AttachingAReferenceThatPlacesAnother_WritesTheBlockOfTheNestedOne_WithThePathTheParentHoldsForIt()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(new[] { "na 36 ..\\xref\\na.dxf", "nb 36 nb.dxf" }, Blocks(document));
            Assert.Equal(CadReferenceStatus.Loaded, document.Xrefs.GetReferences().First().Status);
            Assert.Equal(new[] { "na Loaded", "nb Loaded" }, document.Xrefs.GetReferences().Select(r => r.ToString()));
        }

        [Fact]
        public void TheBlockOfTheNestedReference_IsFlagged4WithNo71WhereItsParentIsUnloaded_And36OnceItIsReloaded()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);

            Run(Session(document), "-XREF", "U", "na");

            Assert.Equal(new[] { "na 4 ..\\xref\\na.dxf", "nb 4 nb.dxf" }, Blocks(document));
            Assert.False(CadXrefLayers.IsBlockUnloaded(document.Database, "nb"));
            Assert.True(CadXrefLayers.IsBlockUnloaded(document.Database, "na"));

            Run(Session(document), "-XREF", "R", "na");

            Assert.Equal(new[] { "na 36 ..\\xref\\na.dxf", "nb 36 nb.dxf" }, Blocks(document));
        }

        [Fact]
        public void DetachingTheParent_TakesTheBlockOfTheNestedReferenceOutToo()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);

            Run(Session(document), "-XREF", "D", "na");

            Assert.Empty(Blocks(document));
        }

        [Fact]
        public void AReferenceNestedAsAnOverlay_LeavesTheAnonymousBlockU1_AndNoBlockOfItsOwn()
        {
            Nb();
            string na = Na(overlay: true);
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(new[] { "*U1", "na 36 ..\\xref\\na.dxf" }, Blocks(document));
            Assert.True(document.Database.BlockTable["*U1"].IsAnonymous);
            Assert.Contains("*U1", document.Database.ToText());
        }

        [Fact]
        public void AReferenceWhoseNestedOneIsNotFound_WritesNoBlockOfIt()
        {
            string na = Na();
            CadDocument document = Host();

            Attach(document, "A", na);

            Assert.Equal(new[] { "na 36 ..\\xref\\na.dxf" }, Blocks(document));
        }

        [Fact]
        public void TheAttachedDrawing_ReadBackFromItsFile_HoldsTheBlockOfTheNestedReferenceAsAutoCadsDo()
        {
            Nb();
            string na = Na();
            CadDocument document = Host();
            Attach(document, "A", na);
            string saved = Path.Combine(_folder, "plans", "saved.dxf");
            document.Database.Save(saved);

            CadDocument again = CadDocument.Open(saved);

            Assert.Equal(new[] { "na 36 ..\\xref\\na.dxf", "nb 36 nb.dxf" }, Blocks(again));
            Assert.Equal(new[] { "na Loaded", "nb Loaded" }, again.Xrefs.GetReferences().Select(r => r.ToString()));
        }
    }
}
