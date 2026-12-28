using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dwg;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Undo and redo of -XREF Unload and -XREF Detach give the drawing back text for text: the text of the drawing after the
    /// undo is the text before the command, and after the redo the text after it.
    /// </summary>
    public class XrefUndoTextTests : IDisposable
    {
        private readonly string _folder = Path.Combine(
            Path.GetTempPath(),
            "gk",
            "xrefundotext-" + Guid.NewGuid().ToString("N")
        );

        public XrefUndoTextTests()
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

        private static DxfLinetypeTableRecord Dashed(string name)
        {
            var linetype = new DxfLinetypeTableRecord { Name = name, NumDashes = 2 };
            linetype.SetDashLengthAt(0, 4);
            linetype.SetDashLengthAt(1, -2);
            return linetype;
        }

        private string Reference(string name, int layers, string nested)
        {
            DxfDatabase database = CadTemplate.CreateMetric();

            for (int i = 0; i < layers; i++)
            {
                string linetype = name + "_LT" + i;
                database.LinetypeTable.Add(Dashed(linetype));
                database.LayerTable.Add(new DxfLayerTableRecord { Name = name + "L" + i, LinetypeName = linetype });
                database.ModelSpace.AppendEntity(
                    new DxfLine(new GeoPoint3(0, i * 10, 0), new GeoPoint3(100, i * 10, 0)) { Layer = name + "L" + i }
                );
            }

            database.TextStyleTable.Add(new DxfTextStyleTableRecord { Name = name + "STY", FileName = "arial.ttf" });
            database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name + "DIM", Dimtxt = 4.0 });
            var block = new DxfBlockTableRecord { Name = name + "BLK" };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 5, 0)) { Layer = name + "L0" });
            database.ModelSpace.AppendEntity(new DxfBlockReference(new GeoPoint3(50, 50, 0), block));

            if (nested != null)
            {
                database.ModelSpace.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(0, 500, 0), database.AttachXref(nested + ".dxf", nested))
                );
            }

            string path = Path.Combine(_folder, "xref", name + ".dxf");
            database.Save(path);
            return path;
        }

        private CadDocument Host(bool visretain, bool dwg, out CadCommandSession session)
        {
            Reference("inner", 3, null);
            string outer = Reference("outer", 5, "inner");
            DxfDatabase database = CadTemplate.CreateMetric();
            database.Visretain = visretain;
            database.LayerTable.Add(new DxfLayerTableRecord { Name = "HOSTL" });
            database.ModelSpace.AppendEntity(
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = "ZZ_O1" }
            );
            string path = Path.Combine(_folder, "plans", "host.dxf");
            XrefUnloadRecordsTests.SaveNaming(database, path, "ZZ_O1", "outer|outerL1");

            if (dwg)
            {
                // The same drawing as a DWG: what a real drawing is read from.
                string dwgPath = Path.ChangeExtension(path, ".dwg");
                DwgWriter.Write(CadDrawingFile.Open(path), dwgPath);
                path = dwgPath;
            }

            CadDocument document = CadDocument.Open(path);
            session = Session(document);
            Run(session, "-XREF", "A", outer, P(0, 0), Enter, Enter, Enter);

            // A viewport of a layout that freezes layers of the reference.
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            document.CurrentSpace = layout;
            Run(session, "MVIEW", P(10, 10), P(190, 140));
            Run(session, "MSPACE");
            Assert.True(
                CadViewportLayerEditor
                    .SetFrozenInAllViewports(
                        document,
                        new[] { "outer|outerL2", "outer|outerL3", "inner|innerL1" },
                        true
                    )
                    .Succeeded
            );
            Assert.True(CadViewportLayerEditor.SetFrozenInNewViewports(document, "outer|outerL4", true).Succeeded);
            document.CurrentSpace = document.ModelSpace;

            // A step in Model space, so that the state an undo goes back to is of the tab shown ($TILEMODE).
            Run(session, "LINE", P(1, 1), P(2, 2), Enter);
            document.Regen();
            return document;
        }

        private static string FirstDifference(string expected, string actual)
        {
            if (expected == actual)
            {
                return null;
            }

            string[] a = expected.Split('\n');
            string[] b = actual.Split('\n');
            int i = 0;

            while (i < a.Length && i < b.Length && a[i] == b[i])
            {
                i++;
            }

            int from = Math.Max(0, i - 6);
            return "length "
                + expected.Length
                + " vs "
                + actual.Length
                + ", line "
                + i
                + ":\n"
                + string.Join("\n", a.Skip(from).Take(14))
                + "\n---- vs ----\n"
                + string.Join("\n", b.Skip(from).Take(14));
        }

        [Theory]
        [InlineData("U", "outer", false, false)]
        [InlineData("U", "outer", false, true)]
        [InlineData("U", "outer", true, false)]
        [InlineData("U", "outer", true, true)]
        [InlineData("U", "inner", false, false)]
        [InlineData("U", "inner", false, true)]
        [InlineData("D", "outer", false, false)]
        [InlineData("D", "outer", false, true)]
        [InlineData("D", "outer", true, false)]
        [InlineData("D", "outer", true, true)]
        public void UndoAndRedo_GiveTheTextBackExactly(string option, string name, bool visretain, bool dwg)
        {
            CadDocument document = Host(visretain, dwg, out CadCommandSession session);
            string before = document.Database.ToText();

            Run(session, "-XREF", option, name);
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);

            Assert.True(document.Undo());
            Assert.Null(FirstDifference(before, document.Database.ToText()));

            Assert.True(document.Redo());
            Assert.Null(FirstDifference(after, document.Database.ToText()));
        }

        [Theory]
        [InlineData("U")]
        [InlineData("D")]
        public void UndoOfTheFirstStepOfASession_GivesTheDrawingBack_AsASaveWritesIt(string option)
        {
            CadDocument attached = Host(false, false, out _);
            string path = Path.Combine(_folder, "plans", "saved.dxf");
            attached.SaveAs(path);
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);

            // AutoCAD 2021 makes the records of a reference's styles as it opens: here they are made when first looked for.
            document.EnsureReferenceStyles();
            string before = document.Database.ToText();

            Run(session, "-XREF", option, "outer");
            string after = document.Database.ToText();
            Assert.NotEqual(before, after);

            Assert.True(document.Undo());
            Assert.Null(FirstDifference(before, document.Database.ToText()));

            Assert.True(document.Redo());
            Assert.Null(FirstDifference(after, document.Database.ToText()));
        }
    }
}
