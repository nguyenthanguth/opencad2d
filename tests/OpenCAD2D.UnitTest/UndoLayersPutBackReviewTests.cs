using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The review's random lives of the layers written back: drawings of R12, R2000 and R2018, from DXF and from DWG, layer
    /// states, filters, viewport overrides, plot styles, descriptions, names beyond ASCII, scripts and LISP undo marks, the
    /// drawing written back beside the drawing read. REVIEW_FROM and REVIEW_LIVES choose more of them: 3 850 were alike.
    /// </summary>
    public sealed class UndoLayersPutBackReviewTests
    {
        private static int Env(string name, int otherwise) =>
            int.TryParse(Environment.GetEnvironmentVariable(name), out int value) ? value : otherwise;

        private sealed class Life
        {
            private readonly List<string> _names = new List<string>();
            private readonly string _folder;

            public Life(int seed, bool putsBack, string folder)
            {
                _folder = folder;
                Seed = seed;
                string version =
                    seed % 7 == 0 ? "AC1009"
                    : seed % 3 == 0 ? "AC1015"
                    : "AC1032";
                bool r12 = version == "AC1009";
                string prefix =
                    seed % 2 == 0 ? "L"
                    : seed % 4 == 1 ? "T\u01B0\u1EDDng "
                    : "\u00C9tage ";

                if (r12)
                {
                    prefix = "L";
                }

                var database = new DxfDatabase(r12 ? "AC1015" : version);

                for (int i = 1; i <= 6; i++)
                {
                    var layer = new DxfLayerTableRecord
                    {
                        Name = prefix + i.ToString(CultureInfo.InvariantCulture),
                        Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)i),
                    };
                    database.LayerTable.Add(layer);
                    _names.Add(layer.Name);
                }

                var block = new DxfBlockTableRecord { Name = "PART" };
                database.BlockTable.Add(block);
                block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)) { Layer = _names[0] });
                block.AppendEntity(new DxfCircle(new GeoPoint3(5, 5, 0), new GeoVector3(0, 0, 1), 3) { Layer = "0" });
                var random = new Random(seed * 31);

                for (int i = 0; i < 18; i++)
                {
                    double x = 20 * (i % 6);
                    double y = 20 * (i / 6);
                    string on = _names[random.Next(6)];

                    if (i % 4 == 0)
                    {
                        database.ModelSpace.AppendEntity(
                            new DxfBlockReference(new GeoPoint3(x, y, 0), block) { Layer = on }
                        );
                    }
                    else
                    {
                        database.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(x, y, 0), new GeoPoint3(x + 7, y + 5, 0)) { Layer = on }
                        );
                    }
                }

                string path = Path.Combine(folder, "life" + seed + (seed % 5 == 0 && !r12 ? ".dwg" : ".dxf"));

                if (r12)
                {
                    database.Save(path, "AC1009");
                }
                else
                {
                    database.Save(path);
                }

                Document = CadDocument.Open(path);
                Document.PutsLayersBack = putsBack;

                if (seed % 4 == 3)
                {
                    Document.LargeDrawingLimit = 1;
                }

                Session = EditingDrawings.Session(Document);

                // A third of the lives have an external reference, its layers in the table as "ref|R1".
                if (seed % 3 == 1)
                {
                    string referenced = Path.Combine(folder, "ref.dxf");

                    if (!File.Exists(referenced))
                    {
                        var source = new DxfDatabase("AC1015");
                        source.LayerTable.Add(
                            new DxfLayerTableRecord
                            {
                                Name = "R1",
                                Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 3),
                            }
                        );
                        source.ModelSpace.AppendEntity(
                            new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(5, 9, 0)) { Layer = "R1" }
                        );
                        source.Save(referenced);
                    }

                    Run(Session, "-XREF", "A", referenced, "150,0", "1", "1", "0");
                    Session.Escape();
                    Assert.True(Document.Database.LayerTable.Has("ref|R1"), string.Join("\n", Session.History));
                }

                Run(Session, "TILEMODE", "0");
                Run(Session, "MVIEW", P(0, 0), P(200, 200));
                Session.Escape();
                Run(Session, "TILEMODE", "1");
                Session.Escape();
                Document.GetDisplay(Document.ModelSpace);
                Document.Changed += (sender, e) =>
                    Told.Add(
                        e.Kind
                            + " "
                            + e.StepName
                            + " "
                            + e.TablesChanged
                            + " "
                            + e.Spaces?.Count
                            + " "
                            + string.Join(",", e.Handles ?? new string[0])
                            + " "
                            + string.Join(
                                ";",
                                e.Records?.Select(r => r.Kind + "/" + r.Property + "/" + r.OldValue + "/" + r.NewValue)
                                    ?? Enumerable.Empty<string>()
                            )
                    );
                Document.ObjectAppended += (s, e) => Told.Add("+ " + Object(e));
                Document.ObjectModified += (s, e) => Told.Add("~ " + Object(e));
                Document.ObjectErased += (s, e) => Told.Add("- " + e.Handle + " " + e.Erased + " " + e.Cause);
            }

            private static string Object(CadObjectEventArgs e) =>
                e.Handle + " " + e.Table + " " + e.Name + " " + e.Cause;

            public int Seed { get; }

            public CadDocument Document { get; }

            public CadCommandSession Session { get; }

            public List<string> Told { get; } = new List<string>();

            private string Layer(Random random)
            {
                string[] names = Document.Database.LayerTable.Select(l => l.Name).ToArray();
                return names[random.Next(names.Length)];
            }

            private void Lisp(string expression) => Run(Session, expression);

            private static void Let(CadDocument document) =>
                typeof(CadDocument)
                    .GetMethod("DropReads", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(document, null);

            public void Back(int count, bool forth)
            {
                Let(Document);

                for (int i = 0; i < count; i++)
                {
                    bool done = forth ? Document.Redo() : Document.Undo();
                    Told.Add("=" + done);
                    Let(Document);
                }
            }

            public string Step(Random random)
            {
                CadDocument document = Document;
                CadCommandSession session = Session;
                string layer = Layer(random);
                string other = Layer(random);
                string[] handles = document.CurrentSpace.Block.Select(e => e.Handle).ToArray();
                string handle = handles.Length == 0 ? "0" : handles[random.Next(handles.Length)];
                int what = random.Next(62);
                string name;
                int number = random.Next(1, 7);

                switch (what)
                {
                    case 0:
                    case 1:
                    case 2:
                    case 3:
                    case 4:
                    case 5:
                    case 6:
                    case 7:
                        Let(document);
                        Run(session, "U");
                        name = "U";
                        break;
                    case 8:
                    case 9:
                        Let(document);
                        Run(session, "U");
                        session.Escape();
                        Let(document);
                        Run(session, "REDO");
                        name = "U REDO";
                        break;
                    case 10:
                        Let(document);
                        Run(session, "UNDO", (2 + random.Next(4)).ToString(CultureInfo.InvariantCulture));
                        name = "UNDO n";
                        break;
                    case 11:
                    case 12:
                        CadLayerEditor.SetColor(document, layer, number);
                        name = "colour";
                        break;
                    case 13:
                        CadLayerEditor.SetOn(document, layer, random.Next(2) == 0);
                        name = "on/off";
                        break;
                    case 14:
                        CadLayerEditor.SetFrozen(document, layer, random.Next(2) == 0);
                        name = "freeze";
                        break;
                    case 15:
                        CadLayerEditor.SetLocked(document, layer, random.Next(2) == 0);
                        name = "lock";
                        break;
                    case 16:
                        CadLayerEditor.SetColor(
                            document,
                            layer,
                            DxfColor.FromRgb((byte)random.Next(256), (byte)random.Next(256), 7)
                        );
                        name = "true colour";
                        break;
                    case 17:
                        CadLayerEditor.SetTransparency(document, layer, random.Next(3) * 30);
                        name = "transparency";
                        break;
                    case 18:
                        CadLayerEditor.SetDescription(
                            document,
                            layer,
                            random.Next(3) == 0 ? "" : "walls " + number + " \u00B1"
                        );
                        name = "description";
                        break;
                    case 19:
                        CadLayerEditor.SetPlottable(document, layer, random.Next(2) == 0);
                        name = "plot";
                        break;
                    case 20:
                        CadLayerEditor.SetLineWeight(
                            document,
                            layer,
                            random.Next(2) == 0 ? DxfLineWeight.LineWeight050 : DxfLineWeight.LineWeight013
                        );
                        name = "lineweight";
                        break;
                    case 21:
                        CadLayerEditor.Rename(document, layer, "R" + random.Next(99));
                        name = "rename";
                        break;
                    case 22:
                        CadLayerEditor.Add(document, "N" + random.Next(99));
                        name = "add";
                        break;
                    case 23:
                        CadLayerEditor.Delete(document, layer);
                        name = "delete";
                        break;
                    case 24:
                        CadLayerEditor.Merge(document, new[] { layer }, other);
                        name = "merge";
                        break;
                    case 25:
                        Run(session, "-PURGE", "LA", "*", "N");
                        name = "purge";
                        break;
                    case 26:
                        CadLayerEditor.SetCurrent(document, layer);
                        name = "current";
                        break;
                    case 27:
                        Run(session, "-LAYER", "A", "S", "S" + random.Next(3), Enter, Enter, Enter);
                        name = "state save";
                        break;
                    case 28:
                        Run(session, "-LAYER", "A", "R", "S" + random.Next(3), Enter, Enter, Enter);
                        name = "state restore";
                        break;
                    case 29:
                        CadLayerFilters.AddProperty(
                            document,
                            new string[0],
                            "F" + random.Next(5),
                            "NAME==\"*" + number + "\""
                        );
                        name = "filter";
                        break;
                    case 30:
                    case 31:
                        DxfViewport viewport = CadViewportLayerEditor.LayoutViewports(document).FirstOrDefault();

                        if (viewport != null)
                        {
                            switch (random.Next(3))
                            {
                                case 0:
                                    CadViewportLayerEditor.SetColor(
                                        document,
                                        viewport.Handle,
                                        layer,
                                        DxfColor.FromColorIndex(DxfColorMethod.ByAci, (short)number)
                                    );
                                    break;
                                case 1:
                                    CadViewportLayerEditor.SetFrozen(
                                        document,
                                        new[] { viewport.Handle },
                                        new[] { layer },
                                        random.Next(2) == 0
                                    );
                                    break;
                                default:
                                    CadViewportLayerEditor.SetFrozenInNewViewports(
                                        document,
                                        layer,
                                        random.Next(2) == 0
                                    );
                                    break;
                            }
                        }

                        name = "viewport";
                        break;
                    case 32:
                        Run(session, "LAYOFF", new[] { handle }, Enter);
                        name = "LAYOFF";
                        break;
                    case 33:
                        Run(session, "LAYFRZ", new[] { handle }, Enter);
                        name = "LAYFRZ";
                        break;
                    case 34:
                        Run(session, random.Next(2) == 0 ? "LAYON" : "LAYTHW");
                        name = "LAYON";
                        break;
                    case 35:
                    case 36:
                        Run(session, "LAYERP");
                        name = "LAYERP";
                        break;
                    case 37:
                        Run(session, "LAYISO", new[] { handle }, Enter);
                        name = "LAYISO";
                        break;
                    case 38:
                        Run(session, "LAYUNISO");
                        name = "LAYUNISO";
                        break;
                    case 39:
                        Run(session, random.Next(2) == 0 ? "LAYLCK" : "LAYULK", new[] { handle }, Enter);
                        name = "LAYLCK";
                        break;
                    case 40:
                        Run(session, "ERASE", new[] { handle }, Enter);
                        name = "ERASE";
                        break;
                    case 41:
                        Run(session, "LINE", "0,0", random.Next(1, 90) + ",7", Enter);
                        name = "LINE";
                        break;
                    case 42:
                        Run(session, "MOVE", new[] { handle }, Enter, "0,0", "1," + number);
                        name = "MOVE";
                        break;
                    case 43:
                        // OOPS is not of these lives: after layers are written back it brings the erased object itself back, as
                        // AutoCAD 2021 does, where a drawing read back holds no erased object and gets a copy of a new handle.
                        Run(session, "LAYERP");
                        name = "LAYERP";
                        break;
                    case 44:
                        Run(session, "UNDO", random.Next(2) == 0 ? "M" : "B");
                        name = "mark/back";
                        break;
                    case 45:
                        if (document.BlockEditor == null)
                        {
                            Run(session, "-BEDIT", "PART");
                        }
                        else
                        {
                            Run(session, "BCLOSE", random.Next(2) == 0 ? "S" : "D");
                        }

                        name = "BEDIT";
                        break;
                    case 46:
                        if (document.BlockEditor == null)
                        {
                            Run(session, "CTAB", document.CurrentSpace.IsModel ? "Layout1" : "Model");
                        }

                        name = "CTAB";
                        break;
                    case 47:
                        if (document.RefEdit != null)
                        {
                            Run(session, "REFCLOSE", random.Next(2) == 0 ? "S" : "D");
                        }
                        else if (document.BlockEditor == null && document.CurrentSpace.IsModel)
                        {
                            var reference = document.ModelSpace.Block.OfType<DxfBlockReference>().FirstOrDefault();

                            if (reference != null)
                            {
                                Run(session, "-REFEDIT", P(reference.Position.X + 2, reference.Position.Y), "O", "A");
                            }
                        }

                        name = "REFEDIT";
                        break;
                    case 48:
                        Run(session, "UNDO", random.Next(2) == 0 ? "BE" : "E");
                        name = "begin/end";
                        break;
                    case 49:
                        if (random.Next(4) == 0)
                        {
                            Run(session, "UNDO", "C", "O");
                        }
                        else
                        {
                            Run(session, "UNDO", "C", "A");
                        }

                        name = "control";
                        break;
                    case 50:
                        Lisp("(command \"_.line\" \"0,0\" \"" + random.Next(1, 90) + ",3\" \"\")");
                        name = "LISP";
                        break;
                    case 51:
                        Lisp(
                            "(progn (command \"_.undo\" \"_be\") (command \"_.layer\" \"_color\" \""
                                + number
                                + "\" \""
                                + layer
                                + "\" \"\") (command \"_.undo\" \"_e\"))"
                        );
                        name = "LISP group";
                        break;
                    case 52:
                        Lisp(
                            "(progn (vl-load-com) (setq d (vla-get-ActiveDocument (vlax-get-acad-object))) (vla-StartUndoMark d) (command \"_.layer\" \"_color\" \""
                                + number
                                + "\" \""
                                + layer
                                + "\" \"\") (command \"_.layer\" \"_off\" \""
                                + other
                                + "\" \"\") (vla-EndUndoMark d))"
                        );
                        name = "vla mark";
                        break;
                    case 53:
                        string script = Path.Combine(_folder, "s" + Seed + ".scr");
                        File.WriteAllText(
                            script,
                            "_.-LAYER _C " + number + " " + Quoted(layer) + "\n\n_.U\n_.REDO\n_.-LAYER _LW 0.5 *\n\n",
                            new UTF8Encoding(false)
                        );
                        Let(document);
                        Run(session, "SCRIPT", script);
                        name = "SCRIPT";
                        break;
                    case 54:
                        document.BeginUndoGroup();
                        CadLayerEditor.SetColor(document, layer, number);
                        CadLayerEditor.SetOn(document, other, random.Next(2) == 0);
                        document.EndUndoGroup();
                        name = "group";
                        break;
                    case 55:
                        Run(session, "PSLTSCALE", random.Next(2).ToString(CultureInfo.InvariantCulture));
                        session.Escape();
                        Run(session, "LTSCALE", number.ToString(CultureInfo.InvariantCulture));
                        name = "setting";
                        break;
                    case 56:
                        Run(session, "ZOOM", P(0, 0), P(50 + number, 50));
                        name = "zoom";
                        break;
                    case 57:
                        Run(session, "-GROUP", "C", "G" + random.Next(9), "", new[] { handle }, Enter);
                        name = "group objects";
                        break;
                    default:
                        CadLayerEditor.SetColor(document, layer, number);
                        session.Escape();
                        CadLayerEditor.SetColor(document, other, number);
                        name = "two colours";
                        break;
                }

                session.Escape();
                return name + " " + layer;
            }

            private static string Quoted(string name) => name.IndexOf(' ') < 0 ? name : "\"" + name + "\"";
        }

        // Every public value of a record that reads as a value: what a tool can ask of a layer.
        private static string Values(object record) =>
            string.Join(
                " ",
                record
                    .GetType()
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p =>
                        p.GetIndexParameters().Length == 0
                        && (p.PropertyType.IsValueType || p.PropertyType == typeof(string))
                    )
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
                    .Select(p => p.Name + "=" + Value(record, p))
            );

        private static string Value(object record, PropertyInfo property)
        {
            try
            {
                return Convert.ToString(property.GetValue(record), CultureInfo.InvariantCulture);
            }
            catch (TargetInvocationException thrown)
            {
                return thrown.InnerException.GetType().Name;
            }
        }

        private static List<string> Asked(Life life)
        {
            CadDocument document = life.Document;
            var said = document.Database.LayerTable.Select(l => Values(l)).ToList();
            said.Add("clayer " + document.Database.Clayer + " space " + document.CurrentSpace.Name);
            said.Add("editor " + document.BlockEditor?.Name + " refedit " + (document.RefEdit != null));
            said.Add("dbmod " + document.Dbmod + " modified " + document.IsModified);
            said.Add("can " + document.CanUndo + " " + document.CanRedo + " " + document.TableNamesVersion);

            foreach (DxfEntity entity in document.ModelSpace.Block)
            {
                said.Add(
                    entity.Handle
                        + " "
                        + entity.GetType().Name
                        + " "
                        + entity.Layer
                        + " "
                        + (document.FindEntity(entity.Handle) != null)
                );
            }

            foreach (CadSpace space in new[] { document.ModelSpace, document.CurrentSpace })
            {
                said.AddRange(DisplayPatchTests.Describe(document.GetDisplay(space)));
            }

            foreach (DxfViewport viewport in CadViewportLayerEditor.LayoutViewports(document))
            {
                said.Add(Values(viewport));
            }

            return said;
        }

        private static byte[] State(CadDocument document)
        {
            var stream = new MemoryStream();
            BigDrawing.SaveState(document.Database, stream);
            return stream.ToArray();
        }

        private static byte[] Saved(CadDocument document, string path)
        {
            document.Database.Save(path);

            try
            {
                return File.ReadAllBytes(path);
            }
            finally
            {
                File.Delete(path);
            }
        }

        private static void Same(IReadOnlyList<string> read, IReadOnlyList<string> back, string what)
        {
            for (int i = 0; i < Math.Max(read.Count, back.Count); i++)
            {
                string one = i < read.Count ? read[i] : "(none)";
                string two = i < back.Count ? back[i] : "(none)";

                if (one != two)
                {
                    Assert.Fail(what + "\nline " + i + "\nread: " + one + "\nback: " + two);
                }
            }
        }

        private static void AssertAlike(Life back, Life read, string done, string folder, bool files)
        {
            Same(read.Told, back.Told, "told: " + done);
            Same(read.Session.History, back.Session.History, "history: " + done);
            Same(Asked(read), Asked(back), "asked: " + done);
            Assert.True(State(back.Document).SequenceEqual(State(read.Document)), "state: " + done);

            if (files)
            {
                string dxf = Path.Combine(folder, "out.dxf");
                Assert.True(Saved(back.Document, dxf).SequenceEqual(Saved(read.Document, dxf)), "DXF: " + done);

                if (back.Document.Database.Version != "AC1009")
                {
                    string dwg = Path.Combine(folder, "out.dwg");
                    Assert.True(Saved(back.Document, dwg).SequenceEqual(Saved(read.Document, dwg)), "DWG: " + done);
                }
            }
        }

        [Fact]
        public void TheReviewsLives_WrittenBack_AreTheLivesWithTheDrawingRead()
        {
            int from = Env("REVIEW_FROM", 1);
            int lives = Env("REVIEW_LIVES", 60);
            int put = 0;
            string folder = Path.Combine(Path.GetTempPath(), "c83r-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                for (int seed = from; seed < from + lives; seed++)
                {
                    var done = new StringBuilder("life " + seed + ":");

                    try
                    {
                        var back = new Life(seed, true, folder);
                        var read = new Life(seed, false, folder);
                        var one = new Random(seed);
                        var other = new Random(seed);

                        for (int step = 0; step < 30; step++)
                        {
                            done.Append(' ').Append(back.Step(one)).Append(';');
                            read.Step(other);
                            AssertAlike(back, read, done.ToString(), folder, step % 11 == 10);
                        }

                        for (int i = 0; i < 40 && back.Document.CanUndo; i++)
                        {
                            back.Back(1, false);
                            read.Back(1, false);
                            AssertAlike(back, read, done + " back " + i, folder, i % 9 == 8);
                        }

                        for (int i = 0; i < 40 && back.Document.CanRedo; i++)
                        {
                            back.Back(1, true);
                            read.Back(1, true);
                            AssertAlike(back, read, done + " forth " + i, folder, false);
                        }

                        AssertAlike(back, read, done + " end", folder, true);
                        put += back.Document.LayersPutBack;
                    }
                    catch (Exception thrown) when (!(thrown is Xunit.Sdk.XunitException))
                    {
                        Assert.Fail("threw: " + done + "\n" + thrown);
                    }
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }

            Assert.True(put > 2 * lives, "written back " + put + " times");
        }
    }
}
