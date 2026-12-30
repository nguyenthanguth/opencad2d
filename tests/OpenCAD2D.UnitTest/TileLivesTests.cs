using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Random lives of a drawing with tiles: after every action each tile's record holds what was given to that tile and to no
    /// other, and U and REDO give the tiles back as they were before and after the step.
    /// </summary>
    public sealed class TileLivesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c80-lives-" + Guid.NewGuid().ToString("N"));

        public TileLivesTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // The settings of one tile, as its record holds them.
        private sealed class Own
        {
            public Dictionary<int, string> Values = new Dictionary<int, string>();

            public override string ToString() =>
                string.Join(" ", Values.OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value));
        }

        private static readonly int[] Codes = { 75, 76, 14, 15, 74, 111, 121, 146 };

        private static string Real(string text) =>
            Math.Round(double.Parse(text, CultureInfo.InvariantCulture), 6).ToString(CultureInfo.InvariantCulture);

        private SortedDictionary<string, string> Observe(CadDocument document)
        {
            string path = Path.Combine(_folder, "look.dxf");
            document.Database.Save(path);
            string[] lines = File.ReadAllLines(path);
            var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
            bool first = true;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                if (lines[i].Trim() != "0" || lines[i + 1].Trim() != "VPORT")
                {
                    continue;
                }

                var groups = new Dictionary<int, string>();

                for (int k = i + 2; k + 1 < lines.Length && lines[k].Trim() != "0"; k += 2)
                {
                    groups[int.Parse(lines[k].Trim(), CultureInfo.InvariantCulture)] = lines[k + 1].Trim();
                }

                if (
                    !groups.TryGetValue(2, out string name)
                    || !string.Equals(name, "*Active", StringComparison.OrdinalIgnoreCase)
                )
                {
                    continue;
                }

                string Get(int code, string otherwise) => Real(groups.TryGetValue(code, out string v) ? v : otherwise);
                string corners = string.Join(",", Get(10, "0"), Get(20, "0"), Get(11, "1"), Get(21, "1"));
                double x = double.Parse(Get(111, "1"), CultureInfo.InvariantCulture);
                double y = double.Parse(Get(121, "0"), CultureInfo.InvariantCulture);
                string elevation = Get(146, "0");
                string icon = (int.Parse(Get(74, "3"), CultureInfo.InvariantCulture) & 1).ToString(
                    CultureInfo.InvariantCulture
                );

                // The UCS and elevation shown are written into the current tile's record when it is left or saved.
                if (first)
                {
                    x = Math.Round(document.Ucs.Model.XAxis.X, 6);
                    y = Math.Round(document.Ucs.Model.XAxis.Y, 6);
                    elevation = Real(document.Database.Elevation.ToString("R", CultureInfo.InvariantCulture));
                    icon = document.Ucs.IconOnOf(document.ModelSpace) ? "1" : "0";
                    first = false;
                }

                map[corners] = string.Join(
                    " ",
                    "snap" + Get(75, "0"),
                    "grid" + Get(76, "0"),
                    "unit" + Get(14, "0"),
                    "gunit" + Get(15, "0"),
                    "icon" + icon,
                    "ucs" + Math.Round(Math.Atan2(y, x) * 180.0 / Math.PI, 3).ToString(CultureInfo.InvariantCulture),
                    "elev" + elevation
                );
            }

            return map;
        }

        private static string Corners(CadTiledViewport t) =>
            string.Join(
                ",",
                new[] { t.Left, t.Bottom, t.Right, t.Top }.Select(v =>
                    Math.Round(v, 6).ToString(CultureInfo.InvariantCulture)
                )
            );

        private static string Text(SortedDictionary<string, string> map) =>
            string.Join("\n      ", map.Select(p => p.Key + ": " + p.Value));

        private static bool Same(SortedDictionary<string, string> a, SortedDictionary<string, string> b) =>
            a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out string v) && v == p.Value);

        private CadDocument Start(out CadCommandSession session)
        {
            var db = new DxfDatabase("AC1032");
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument document = CadDocument.From(db, Path.Combine(_folder, "start.dxf"));
            session = Session(document);
            return document;
        }

        private string Life(int seed, int actions)
        {
            var random = new Random(seed);
            CadDocument document = Start(out CadCommandSession session);
            var trace = new List<string>();
            var done =
                new List<(
                    CadUndoStep Step,
                    SortedDictionary<string, string> Before,
                    SortedDictionary<string, string> After
                )>();
            // Each entry is what one U or UNDO took back, the newest step first, which one REDO puts back.
            var undone =
                new List<
                    List<(
                        CadUndoStep Step,
                        SortedDictionary<string, string> Before,
                        SortedDictionary<string, string> After
                    )>
                >();
            var views = new List<string>();
            var configurations = new List<string>();
            SortedDictionary<string, string> map = Observe(document);
            SortedDictionary<string, string> previous = map;

            void Type(params string[] lines)
            {
                trace.Add(string.Join(" ", lines.Select(l => l.Length == 0 ? "<enter>" : l)));

                foreach (string line in lines)
                {
                    session.FeedLine(line);
                }
            }

            string Fail(string what, SortedDictionary<string, string> expected) =>
                what
                + " seed "
                + seed
                + "\n    "
                + string.Join(" | ", trace)
                + "\n    expected\n      "
                + Text(expected)
                + "\n    got\n      "
                + Text(map)
                + "\n    before\n      "
                + Text(previous);

            for (int a = 0; a < actions; a++)
            {
                previous = map;
                CadUndoStep last = document.LastStep;
                string current = Corners(document.TiledViewports.Current);
                int kind = random.Next(23);
                string field = null;
                bool unchanged = false;
                bool isUndo = false;
                bool two = false;
                bool restored = false;
                IReadOnlyList<CadTiledViewport> tiles = document.TiledViewports.Tiles;

                switch (kind)
                {
                    case 0:
                    case 1:
                    case 2:
                        int id = tiles[random.Next(tiles.Count)].Id;
                        trace.Add("click " + id);
                        document.TiledViewports.MakeCurrent(id);
                        unchanged = true;
                        break;
                    case 3:
                        field = "grid";
                        Type("GRIDMODE", random.Next(2).ToString());
                        break;
                    case 4:
                        field = "snap";
                        Type("SNAPMODE", random.Next(2).ToString());
                        break;
                    case 5:
                        field = "unit";
                        string u = (1 + random.Next(9)).ToString();
                        Type("SNAPUNIT", u + "," + u);
                        break;
                    case 6:
                        field = "icon";
                        Type("UCSICON", random.Next(2) == 0 ? "ON" : "OFF");
                        break;
                    case 7:
                        field = "ucs";

                        if (random.Next(3) == 0)
                        {
                            Type("UCS", "W");
                        }
                        else
                        {
                            Type("UCS", "Z", (15 * (1 + random.Next(5))).ToString());
                        }

                        break;
                    case 8:
                        field = "elev";
                        Type("ELEVATION", random.Next(9).ToString());
                        break;
                    case 9:
                        unchanged = true;
                        Type("LINE", "0,0", "1,1", "");
                        break;
                    case 10:
                        if (tiles.Count < 6)
                        {
                            Type("-VPORTS", "2", random.Next(2) == 0 ? "Vertical" : "Horizontal");
                        }

                        break;
                    case 11:
                        if (random.Next(3) == 0)
                        {
                            Type("-VPORTS", "SI");
                        }
                        else
                        {
                            CadTiledViewport dominant = tiles[random.Next(tiles.Count)];
                            CadTiledViewport other = tiles[random.Next(tiles.Count)];
                            trace.Add("join " + dominant.Id + " " + other.Id);
                            document.TiledViewports.Join(dominant.Id, other.Id);
                        }

                        break;
                    case 12:
                        if (random.Next(2) == 0 || configurations.Count == 0)
                        {
                            string name = "c" + random.Next(3);
                            unchanged = true;
                            Type("-VPORTS", "Save", name);

                            if (!configurations.Contains(name))
                            {
                                configurations.Add(name);
                            }
                            else
                            {
                                // AutoCAD asks before it replaces one.
                                session.Escape();
                            }
                        }
                        else
                        {
                            Type("-VPORTS", "Restore", configurations[random.Next(configurations.Count)]);
                        }

                        break;
                    case 13:
                        unchanged = true;
                        Type("CTAB", "Layout1");

                        if (!ReferenceEquals(document.LastStep, last) && document.LastStep != null)
                        {
                            done.Add((document.LastStep, previous, previous));
                            undone.Clear();
                            last = document.LastStep;
                        }

                        Type("CTAB", "Model");
                        break;
                    case 14:
                    case 15:
                    case 16:
                        isUndo = true;

                        if (done.Count > 0)
                        {
                            Type("U");
                        }

                        break;
                    case 17:
                        isUndo = true;

                        if (undone.Count > 0)
                        {
                            Type("REDO");
                        }

                        break;
                    case 18:
                        string extension = random.Next(2) == 0 ? ".dxf" : ".dwg";
                        string version = random.Next(2) == 0 ? "AC1024" : "AC1032";
                        string path = Path.Combine(_folder, "again-" + seed + "-" + a + extension);
                        bool reopen = random.Next(2) == 0;
                        trace.Add("save " + extension + " " + version + (reopen ? " reopen" : ""));
                        document.SaveAs(path, version, null);
                        CadDocument again = CadDocument.Open(path);
                        map = Observe(again);

                        if (!Same(map, previous))
                        {
                            return Fail("saved", previous);
                        }

                        if (reopen)
                        {
                            document = again;
                            session = Session(document);
                            done.Clear();
                            undone.Clear();
                            configurations.RemoveAll(n => document.TiledViewports.Saved(n) == null);
                        }

                        unchanged = true;
                        break;
                    case 19:
                        // A command that waits while another tile is clicked.
                        unchanged = true;
                        Type("LINE", "0,0");
                        int clicked = tiles[random.Next(tiles.Count)].Id;
                        trace.Add("click " + clicked);
                        document.TiledViewports.MakeCurrent(clicked);
                        Type("5,5", "");
                        break;
                    case 20:
                        string view = "v" + random.Next(3);

                        if (random.Next(2) == 0)
                        {
                            unchanged = true;

                            if (!views.Contains(view))
                            {
                                views.Add(view);
                                Type("-VIEW", "Save", view);
                            }
                        }
                        else if (document.Database.ViewTable.Has(view))
                        {
                            restored = true;
                            Type("-VIEW", "Restore", view);
                        }

                        break;
                    case 21:
                        if (done.Count > 1)
                        {
                            isUndo = true;
                            two = true;
                            Type("UNDO", "2");
                        }

                        break;
                    default:
                        unchanged = true;
                        break;
                }

                if (session.Prompt != null)
                {
                    session.Escape();
                }

                map = Observe(document);
                current = Corners(document.TiledViewports.Current);

                if (map.Count != document.TiledViewports.Tiles.Count)
                {
                    return Fail("records", previous);
                }

                if (unchanged && !Same(map, previous))
                {
                    return Fail("changed", previous);
                }

                if (field != null)
                {
                    foreach (KeyValuePair<string, string> pair in previous)
                    {
                        string[] was = pair.Value.Split(' ');
                        string[] now = map.TryGetValue(pair.Key, out string v) ? v.Split(' ') : null;

                        for (int i = 0; now != null && i < was.Length; i++)
                        {
                            if (
                                was[i] != now[i]
                                && (pair.Key != current || !was[i].StartsWith(field, StringComparison.Ordinal))
                            )
                            {
                                return Fail("other setting or tile", previous);
                            }
                        }
                    }
                }

                if (restored)
                {
                    foreach (KeyValuePair<string, string> pair in previous.Where(p => p.Key != current))
                    {
                        if (map[pair.Key] != pair.Value)
                        {
                            return Fail("view", previous);
                        }
                    }
                }

                if (isUndo)
                {
                    CadUndoStep now = document.LastStep;

                    // A REDO that redoes nothing: only the last U or UNDO is redone.
                    if (kind == 17 && ReferenceEquals(document.LastStep, last))
                    {
                        undone.Clear();
                    }

                    if (kind == 17 && undone.Count > 0)
                    {
                        var entries = undone[undone.Count - 1];
                        undone.RemoveAt(undone.Count - 1);
                        done.AddRange(Enumerable.Reverse(entries));

                        if (!Same(map, entries[0].After))
                        {
                            return Fail("redo", entries[0].After);
                        }
                    }
                    else if (kind != 17 && done.Count > 0)
                    {
                        var entries = Enumerable.Reverse(done).Take(two ? 2 : 1).ToList();
                        done.RemoveRange(done.Count - entries.Count, entries.Count);
                        undone.Add(entries);

                        if (!Same(map, entries[entries.Count - 1].Before))
                        {
                            return Fail("undo", entries[entries.Count - 1].Before);
                        }
                    }
                }
                else if (!ReferenceEquals(document.LastStep, last) && document.LastStep != null)
                {
                    done.Add((document.LastStep, previous, map));
                    undone.Clear();
                }

                // A U of a switch of spaces can leave the session on the layout, where the tiles are not worked in.
                if (!document.CurrentSpace.IsModel)
                {
                    Type("CTAB", "Model");
                    map = Observe(document);
                    done.Add((document.LastStep, map, map));
                    undone.Clear();
                }
            }

            return null;
        }

        // Two tiles made by -VPORTS 2 Vertical, 2 the right half and 3 the left, after a line so that a state is kept.
        private CadDocument Two(out CadCommandSession session)
        {
            CadDocument document = Start(out session);
            Feed(session, "-VPORTS", "2", "Vertical");
            return document;
        }

        private static void Feed(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.FeedLine(line);
            }
        }

        private static void Click(CadDocument document, int tile) =>
            Assert.True(document.TiledViewports.MakeCurrent(tile));

        private const string Left = "0,0,0.5,1";
        private const string Right = "0.5,0,1,1";

        private void Holds(CadDocument document, string left, string right)
        {
            SortedDictionary<string, string> map = Observe(document);
            Assert.Contains(left, map[Left]);
            Assert.Contains(right, map[Right]);
        }

        [Theory]
        [InlineData("GRIDMODE", "1", "grid0", "grid1")]
        [InlineData("SNAPMODE", "1", "snap0", "snap1")]
        [InlineData("SNAPUNIT", "3,3", "unit10", "unit3")]
        [InlineData("ELEVATION", "7", "elev0", "elev7")]
        public void UndoOfAnEdit_DoesNotGiveOneTilesSettingToAnother(string name, string value, string was, string now)
        {
            CadDocument document = Two(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "");
            Click(document, 3);
            Feed(session, name, value);
            Click(document, 2);
            Feed(session, "LINE", "0,0", "2,2", "");

            Feed(session, "U");
            Holds(document, now, was);

            Feed(session, "REDO");
            Holds(document, now, was);
        }

        [Theory]
        [InlineData("GRIDMODE", "1", "grid0", "grid1")]
        [InlineData("ELEVATION", "7", "elev0", "elev7")]
        public void UndoOfAnEdit_KeepsWhatATileWasGivenAfterTheSplit(string name, string value, string was, string now)
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "", "-VPORTS", "2", "Vertical", name, value);
            Click(document, 3);
            Feed(session, "LINE", "0,0", "2,2", "");
            Click(document, 2);
            Feed(session, "LINE", "0,0", "3,3", "");

            Feed(session, "U");

            Assert.Equal(2, document.TiledViewports.Current.Id);
            Holds(document, was, now);
        }

        [Theory]
        [InlineData("GRIDMODE", "1", "grid0")]
        [InlineData("ELEVATION", "7", "elev0")]
        [InlineData("SNAPUNIT", "3,3", "unit10")]
        public void UndoOfTwoStepsOfTwoTiles_TakesEachFromItsOwn(string name, string value, string was)
        {
            CadDocument document = Two(out CadCommandSession session);
            Feed(session, name, value);
            Click(document, 3);
            Feed(session, name, value);

            Feed(session, "UNDO", "2");

            Holds(document, was, was);
        }

        // The split is a step that keeps no drawing of its own, so an undo of a later edit puts it on the drawing read again.
        [Theory]
        [InlineData("ELEVATION", "7", "elev0", "elev7")]
        [InlineData("GRIDMODE", "1", "grid0", "grid1")]
        public void UndoOfAnEditAfterASplit_KeepsTheOtherTilesSetting(string name, string value, string was, string now)
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "", "-VPORTS", "2", "Vertical");
            Click(document, 3);
            Feed(session, name, value);
            Click(document, 2);
            Feed(session, "LINE", "0,0", "2,2", "");

            Feed(session, "U");

            Assert.Equal(2, document.TiledViewports.Current.Id);
            Holds(document, now, was);
        }

        [Fact]
        public void UndoOfAnEditAfterASplit_LeavesTheTileClickedCurrent()
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "", "-VPORTS", "2", "Vertical");
            Click(document, 3);
            Feed(session, "LINE", "0,0", "2,2", "");

            Feed(session, "U");

            Assert.Equal(3, document.TiledViewports.Current.Id);
        }

        [Fact]
        public void UndoOfTwoElevations_GivesTheFirstOne()
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "", "ELEVATION", "1", "ELEVATION", "2", "UNDO", "2");
            Assert.Equal(0.0, document.Database.Elevation);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(3)]
        public void UndoOfAnElevationAndASplit_GivesTheElevationBefore(int clicked)
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "LINE", "0,0", "1,1", "", "ELEVATION", "8", "-VPORTS", "2", "Vertical");
            Click(document, clicked);

            Feed(session, "UNDO", "2");

            Assert.Equal(0.0, document.Database.Elevation);
            Assert.Contains("elev0", Observe(document)["0,0,1,1"]);
        }

        // A file of three tiles, -VPORTS 3 Right, with a block; then the file as a save of it unchanged writes it.
        private string ThreeFile()
        {
            string path = Path.Combine(_folder, "three.dxf");
            CadDocument made = Start(out CadCommandSession session);
            var block = new DxfBlockTableRecord { Name = "PANEL" };
            made.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            Feed(session, "-VPORTS", "3", "Right");

            // Every record with the groups of a UCS and an elevation, as AutoCAD writes them.
            foreach (int tile in new[] { 2, 3, 4, 2 })
            {
                Click(made, tile);
                Feed(session, "UCS", "Z", "10", "ELEVATION", "1");
                Click(made, tile == 2 ? 3 : 2);
                Click(made, tile);
                Feed(session, "UCS", "W", "ELEVATION", "0");
            }

            made.SaveAs(path, "AC1032", null);
            return path;
        }

        private string Bytes(CadDocument document, string name)
        {
            string path = Path.Combine(_folder, name);
            document.SaveAs(path, "AC1032", null);
            List<string> lines = File.ReadAllLines(path).ToList();

            // The times, ids and next handle every save or edit moves on.
            for (int i = 0; i + 3 < lines.Count; i++)
            {
                if (
                    lines[i].Trim() == "9"
                    && (lines[i + 1].StartsWith("$TD") || lines[i + 1] == "$HANDSEED" || lines[i + 1].EndsWith("GUID"))
                )
                {
                    lines[i + 3] = "x";
                }

                // A save after a click writes the other tiles' records anew, with handles of their own.
                if (lines[i] == "VPORT" && lines[i + 1].Trim() == "5")
                {
                    lines[i + 2] = "x";
                }
            }

            return string.Join("\n", lines);
        }

        [Fact]
        public void UndoToTheStart_GivesATiledFileAsItWas()
        {
            string path = ThreeFile();
            string plain = Bytes(CadDocument.Open(path), "plain.dxf");
            CadDocument document = CadDocument.Open(path);
            CadCommandSession session = Session(document);
            Feed(session, "GRIDMODE", "1");
            Click(document, 3);
            Feed(session, "LINE", "0,0", "1,1", "", "UCS", "Z", "30", "ELEVATION", "7");
            Click(document, 4);
            Feed(session, "SNAPUNIT", "3,3", "SNAPMODE", "1");
            Click(document, 2);

            for (int i = 0; i < 12 && document.CanUndo; i++)
            {
                Feed(session, "U");
            }

            Click(document, 2);
            Assert.Equal(plain, Bytes(document, "undone.dxf"));
        }

        // What a tool writes into the record of a tile that is not current stands through a switch of tiles.
        [Fact]
        public void AToolsWriteIntoAnotherTilesRecord_Stands()
        {
            CadDocument document = CadDocument.Open(ThreeFile());
            // The record of the tile at the upper left, not current.
            DxfViewportTableRecord Other() =>
                document.Database.ViewportTable.Single(r => r.Name == "*Active" && r.LowerLeftCorner.Y == 0.5);
            Assert.Equal(3, document.TiledViewports.Tiles.Count);
            Other().SnapEnabled = true;

            Click(document, 4);
            Click(document, 2);

            Assert.True(Other().SnapEnabled);
        }

        // A drawing made here has no UCS in its one record; the header holds it, and a save leaves the record so.
        [Fact]
        public void ASaveOfOneTileWithNoUcsInItsRecord_GivesItNone()
        {
            CadDocument document = Start(out CadCommandSession session);
            Assert.NotNull(document.TiledViewports.Current);
            Feed(session, "UCS", "Z", "30");
            string path = Path.Combine(_folder, "one.dxf");

            document.SaveAs(path, "AC1032", null);

            string[] lines = File.ReadAllLines(path);
            int at = Array.FindIndex(lines, l => l == "AcDbViewportTableRecord");
            int end = Array.FindIndex(lines, at, l => l == "ENDTAB");
            Assert.DoesNotContain(
                "111",
                lines.Skip(at).Take(end - at).Where((_, i) => i % 2 == 1).Select(l => l.Trim())
            );
        }

        // A configuration's record is a copy of the current tile's: it takes every group of its tile, the copied one lacking it.
        [Fact]
        public void ASavedConfiguration_KeepsATileWithoutAUcsOfItsOwn()
        {
            CadDocument document = Start(out CadCommandSession session);
            Feed(session, "UCSVP", "0", "-VPORTS", "Save", "a");
            string path = Path.Combine(_folder, "saved.dxf");
            document.SaveAs(path, "AC1032", null);

            CadDocument again = CadDocument.Open(path);

            Assert.Equal(
                document.TiledViewports.Saved("a").Select(t => t.UcsPerViewport),
                again.TiledViewports.Saved("a").Select(t => t.UcsPerViewport)
            );
        }

        // AUTOSAVE while a command waits and another tile has been clicked, then BEDIT and WBLOCK: no tile takes another's.
        [Fact]
        public void CopiesAndTheBlockEditor_LeaveEveryTileItsOwn()
        {
            CadDocument document = CadDocument.Open(ThreeFile());
            CadCommandSession session = Session(document);
            Feed(session, "GRIDMODE", "1", "UCS", "Z", "30");
            Click(document, 3);
            Feed(session, "SNAPMODE", "1", "ELEVATION", "7");
            Click(document, 2);
            SortedDictionary<string, string> map = Observe(document);

            Feed(session, "LINE", "0,0", "1,1");
            Click(document, 3);
            using (document.ReadiedForCopy())
            {
                string copy = Path.Combine(_folder, "autosave.dxf");
                document.Database.Save(copy);
                Assert.Equal(map.Values, Observe(CadDocument.Open(copy)).Values);
            }

            session.Escape();
            Feed(session, "-BEDIT", "PANEL");
            Assert.True(document.CurrentSpace.IsBlockEditor);
            Feed(session, "LINE", "0,0", "5,5", "", "BCLOSE", "S");
            Feed(session, "-WBLOCK", Path.Combine(_folder, "block.dxf"), "PANEL");
            Assert.True(File.Exists(Path.Combine(_folder, "block.dxf")));
            Click(document, 2);

            Assert.Equal(map, Observe(document));
        }

        // Four parts of 250, so that each can be run alone.
        [Fact]
        public void RandomLivesA_GiveEveryTileItsOwn() => Lives(0, 250);

        [Fact]
        public void RandomLivesB_GiveEveryTileItsOwn() => Lives(250, 250);

        [Fact]
        public void RandomLivesC_GiveEveryTileItsOwn() => Lives(500, 250);

        [Fact]
        public void RandomLivesD_GiveEveryTileItsOwn() => Lives(750, 250);

        private void Lives(int from, int count)
        {
            var found = new SortedDictionary<string, string>(StringComparer.Ordinal);
            var tally = new SortedDictionary<string, int>(StringComparer.Ordinal);

            for (int seed = from; seed < from + count; seed++)
            {
                string failure;

                try
                {
                    failure = Life(seed, 30);
                }
                catch (Exception e)
                {
                    failure = "threw seed " + seed + " " + e;
                }

                if (failure != null)
                {
                    string kind = failure.Split(' ')[0];
                    tally[kind] = tally.TryGetValue(kind, out int n) ? n + 1 : 1;

                    // The shortest life of each kind.
                    if (!found.TryGetValue(kind, out string held) || failure.Length < held.Length)
                    {
                        found[kind] = failure;
                    }
                }
            }

            Assert.True(
                found.Count == 0,
                string.Join(", ", tally.Select(p => p.Key + " " + p.Value)) + "\n" + string.Join("\n", found.Values)
            );
        }
    }
}
