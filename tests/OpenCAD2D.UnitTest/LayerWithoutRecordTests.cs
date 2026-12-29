using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A layer a drawing gets with no record of an edit (the Defpoints of a first dimension, the layers of objects pasted or
    /// of an exploded insert, a name an entity is put on in code) is known to the display list kept and mended: what stands on
    /// it is drawn as a list built anew draws it, right away and after the layer is changed.
    /// </summary>
    public sealed class LayerWithoutRecordTests : IDisposable
    {
        private readonly string _folder = TestRun.Folder("layers-no-record-" + Guid.NewGuid().ToString("N"));

        public LayerWithoutRecordTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // A line on each of R (red), F (green, frozen), O (blue, off), D (dashed, of a linetype no other drawing has) and 0.
        private static DxfDatabase Source()
        {
            var database = new DxfDatabase("AC1027");
            var dashed = new DxfLinetypeTableRecord { Name = "SRC-DASH", PatternLength = 3 };
            dashed.NumDashes = 2;
            dashed.SetDashLengthAt(0, 2);
            dashed.SetDashLengthAt(1, -1);
            database.LinetypeTable.Add(dashed);
            string[] names = { "R", "F", "O", "D", "0" };

            for (int i = 0; i < names.Length; i++)
            {
                if (names[i] != "0")
                {
                    var layer = new DxfLayerTableRecord { Name = names[i], ColorIndex = 1 + i };
                    database.LayerTable.Add(layer);
                    layer.IsFrozen = names[i] == "F";
                    layer.IsOff = names[i] == "O";

                    if (names[i] == "D")
                    {
                        layer.LinetypeName = dashed.Name;
                    }
                }

                var line = new DxfLine(new GeoPoint3(0, 5 * i, 0), new GeoPoint3(30, 5 * i, 0));
                database.ModelSpace.AppendEntity(line);
                line.Layer = names[i];
            }

            return database;
        }

        private static List<string> Kept(CadDocument document) =>
            DisplayPatchTests.Describe(document.GetDisplay(document.ModelSpace));

        private static List<string> Anew(CadDocument document) =>
            DisplayPatchTests.Describe(
                new DisplayBuilder(document.Database, document, resolveAlpha: true).Build(
                    document.Database.ModelSpace,
                    true
                )
            );

        private static void Same(CadDocument document, string after)
        {
            List<string> kept = Kept(document);
            List<string> anew = Anew(document);
            kept.Sort(StringComparer.Ordinal);
            anew.Sort(StringComparer.Ordinal);
            Assert.True(kept.SequenceEqual(anew), after + "\nkept:\n" + string.Join("\n", kept.Except(anew)));
        }

        private CadDocument Target(out CadCommandSession session)
        {
            CadDocument target = Blank();
            var line = new DxfLine(new GeoPoint3(0, -10, 0), new GeoPoint3(30, -10, 0));
            target.Database.ModelSpace.AppendEntity(line);
            Kept(target);
            session = Session(target);
            return target;
        }

        private void Make(CadDocument target, CadCommandSession session, string way)
        {
            switch (way)
            {
                case "PASTECLIP":
                case "PASTEBLOCK":
                case "PASTEORIG":
                    var clipboard = new CadMemoryClipboard();
                    CadCommandSession from = Session(CadDocument.From(Source(), "src.dxf"));
                    from.Clipboard = clipboard;
                    Run(from, "COPYCLIP", "ALL", Enter);
                    session.Clipboard = clipboard;

                    if (way == "PASTEORIG")
                    {
                        Run(session, way);
                    }
                    else
                    {
                        Run(session, way, "5,5");
                    }

                    break;
                case "INSERT":
                case "*INSERT":
                    string path = Path.Combine(_folder, "src.dxf");
                    CadDrawingFile.Save(Source(), path);

                    if (way == "INSERT")
                    {
                        Run(session, "-INSERT", path, P(0, 0), "1", "1", "0");
                    }
                    else
                    {
                        Run(session, "-INSERT", "*" + path, P(0, 0), "1", "0");
                    }

                    break;
                case "DIMLINEAR":
                    Run(session, "DIMLINEAR", P(0, 30), P(30, 30), P(15, 40));
                    break;
                case "ENTMAKE":
                    session.Feed("(entmake '((0 . \"LINE\") (8 . \"R\") (10 0 0 0) (11 30 30 0)))");
                    break;
                default:
                    // An entity a program puts on a name the drawing has not: the library makes the layer.
                    target.ApplyEdit("TEST", new CadEditRecord[0], s =>
                        s.Append(s.Document.ModelSpace, new DxfDBPoint(new GeoPoint3(1, 1, 0)) { Layer = "R" })
                    );
                    break;
            }
        }

        [Theory]
        [InlineData("PASTECLIP")]
        [InlineData("PASTEBLOCK")]
        [InlineData("PASTEORIG")]
        [InlineData("INSERT")]
        [InlineData("*INSERT")]
        [InlineData("DIMLINEAR")]
        [InlineData("ENTMAKE")]
        [InlineData("CODE")]
        public void WhatStandsOnItIsDrawnByTheLayer(string way)
        {
            CadDocument target = Target(out CadCommandSession session);
            int before = target.Database.ModelSpace.Count();

            Make(target, session, way);

            Assert.True(target.Database.ModelSpace.Count() > before, string.Join(" | ", session.History));
            Same(target, way);
        }

        // Pasted, a red line is red at once, and the line of a layer frozen or off is not there.
        [Theory]
        [InlineData("PASTECLIP")]
        [InlineData("PASTEORIG")]
        public void APastedLayerIsDrawnWithItsLook(string way)
        {
            CadDocument target = Target(out CadCommandSession session);

            Make(target, session, way);

            var drawn = target.GetDisplay(target.ModelSpace).Items.ToList();
            Assert.Contains(drawn, i => i.Layer == "R" && i.Style.Rgb == 0xFF0000);
            Assert.DoesNotContain(drawn, i => i.Layer == "F" || i.Layer == "O");
        }

        private static readonly string[] Ways =
        {
            "PASTECLIP",
            "PASTEBLOCK",
            "PASTEORIG",
            "INSERT",
            "*INSERT",
            "DIMLINEAR",
            "ENTMAKE",
            "CODE",
        };

        private static void Change(CadDocument document, CadCommandSession session, Random random)
        {
            List<string> layers = document
                .Database.LayerTable.Select(l => l.Name)
                .Where(n => n != "0")
                .OrderBy(n => n, StringComparer.Ordinal)
                .ToList();
            string layer = layers.Count == 0 ? "0" : layers[random.Next(layers.Count)];

            switch (random.Next(12))
            {
                case 0:
                    Run(session, "-LAYER", "Freeze", layer, Enter);
                    break;
                case 1:
                    Run(session, "-LAYER", "Thaw", layer, Enter);
                    break;
                case 2:
                    Run(session, "-LAYER", "OFf", layer, Enter);
                    break;
                case 3:
                    Run(session, "-LAYER", "ON", layer, Enter);
                    break;
                case 4:
                    Run(session, "-LAYER", "Color", (1 + random.Next(6)).ToString(), layer, Enter);
                    break;
                case 5:
                    Run(session, "-LAYER", "LOck", layer, Enter);
                    break;
                case 6:
                    Run(session, "-RENAME", "LAyer", layer, "N" + random.Next(1000));
                    break;
                case 7:
                    Run(session, "-LAYER", "LWeight", "0.5", layer, Enter);
                    break;
                case 8:
                    document.Undo();
                    break;
                case 9:
                    document.Redo();
                    break;
                case 10:
                    Run(session, "ERASE", "Last", Enter);
                    break;
                default:
                    Run(session, "-LAYER", "Unlock", layer, Enter);
                    break;
            }
        }

        [Fact]
        public void ThreeHundredRandomRunsKeepTheListAsBuiltAnew()
        {
            var random = new Random(69);

            for (int run = 0; run < 300; run++)
            {
                CadDocument target = Target(out CadCommandSession session);
                var told = new List<string>();

                for (int step = 0; step < 6; step++)
                {
                    if (step == 0 || random.Next(4) == 0)
                    {
                        string way = Ways[random.Next(Ways.Length)];
                        told.Add(way);
                        Make(target, session, way);
                    }
                    else
                    {
                        Change(target, session, random);
                        told.Add(session.History.LastOrDefault());
                    }

                    Same(target, "run " + run + ": " + string.Join(" / ", told));
                }
            }
        }
    }
}
