using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The settings of each tile of the Model tab, as AutoCAD 2021 keeps them in the VPORT records (measured in accoreconsole
    /// with three tiles that differ in each): view direction, lens, snap, grid, UCSICON, UCS and elevation stay the tile's own
    /// through a switch, a save, -VPORTS SIngle, 2, Join and Restore, and U takes a change back from the tile that got it.
    /// </summary>
    public sealed class TileSettingsTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c80-tiles-" + Guid.NewGuid().ToString("N"));

        public TileSettingsTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        // Three tiles, -VPORTS 3 Right: 2 the right half, 3 the upper left, 4 the lower left; each with its own settings.
        private string Three(string version = "AC1032")
        {
            string path = Path.Combine(_folder, "three-" + version + ".dxf");
            var db = new DxfDatabase(version);
            db.ModelSpace.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(300, 200, 0)));
            CadDocument made = CadDocument.From(db, path);
            Type(Session(made), "-VPORTS", "3", "Right");
            made.Database.Save(path);
            DxfDatabase three = DxfDatabase.Open(path);
            List<DxfViewportTableRecord> tiles = Tiles(three);
            Assert.Equal(3, tiles.Count);

            Set(tiles[0], snap: true, grid: true, unit: 2, icon: false, lens: 40, direction: new GeoVector3(0, 0, 1));
            Set(tiles[1], snap: false, grid: false, unit: 3, icon: true, lens: 60, direction: new GeoVector3(1, -1, 1));
            Set(tiles[2], snap: false, grid: true, unit: 4, icon: true, lens: 70, direction: new GeoVector3(0, 0, 1));
            three.Save(path);
            return path;
        }

        private static void Set(
            DxfViewportTableRecord record,
            bool snap,
            bool grid,
            double unit,
            bool icon,
            double lens,
            GeoVector3 direction
        )
        {
            record.SnapEnabled = snap;
            record.GridEnabled = grid;
            record.SnapIncrements = new GeoVector2(unit, unit);
            record.IconEnabled = icon;
            record.LensLength = lens;
            record.ViewDirection = direction;
        }

        private static List<DxfViewportTableRecord> Tiles(DxfDatabase database) =>
            database.ViewportTable.Where(r => r.Name == "*Active").ToList();

        private static void Type(CadCommandSession session, params string[] lines)
        {
            foreach (string line in lines)
            {
                session.FeedLine(line);
            }
        }

        private static string Own(DxfViewportTableRecord r) =>
            FormattableString.Invariant(
                $"snap {r.SnapEnabled} grid {r.GridEnabled} unit {r.SnapIncrements.X} icon {r.IconEnabled} lens {r.LensLength} from {r.ViewDirection.X},{r.ViewDirection.Y}"
            );

        private const string Right = "snap True grid True unit 2 icon False lens 40 from 0,0";
        private const string Upper = "snap False grid False unit 3 icon True lens 60 from 1,-1";
        private const string Lower = "snap False grid True unit 4 icon True lens 70 from 0,0";

        private static string Line(double left, double bottom, DxfViewportTableRecord r) =>
            FormattableString.Invariant($"{left},{bottom}: ") + Own(r);

        private static string[] Kept(DxfDatabase database) =>
            Tiles(database).Select(r => Line(r.LowerLeftCorner.X, r.LowerLeftCorner.Y, r)).ToArray();

        private string[] SavedAs(CadDocument document, string extension, string version)
        {
            string path = Path.Combine(_folder, "saved-" + Guid.NewGuid().ToString("N") + extension);
            document.SaveAs(path, version, null);
            return Kept(CadDocument.Open(path).Database);
        }

        [Theory]
        [InlineData(".dxf", "AC1024")]
        [InlineData(".dxf", "AC1032")]
        [InlineData(".dwg", "AC1024")]
        [InlineData(".dwg", "AC1032")]
        public void ASave_WritesEveryTileWithItsOwnSettings(string extension, string version)
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);

            Assert.Equal(
                new[] { "0.5,0: " + Right, "0,0.5: " + Upper, "0,0: " + Lower },
                SavedAs(document, extension, version)
            );

            Type(session, "CVPORT", "3");

            // The one clicked is first, and nothing is given to another.
            Assert.Equal(
                new[] { "0,0.5: " + Upper, "0.5,0: " + Right, "0,0: " + Lower },
                SavedAs(document, extension, version)
            );
        }

        private static string Values(CadCommandSession session)
        {
            Type(
                session,
                "(princ (strcat \"\\n#\" (itoa (getvar \"SNAPMODE\")) \" \" (itoa (getvar \"GRIDMODE\")) \" \" (rtos (car (getvar \"SNAPUNIT\")) 2 0) \" \" (itoa (getvar \"UCSICON\")) \" \" (rtos (cadr (getvar \"UCSXDIR\")) 2 3) \" \" (rtos (getvar \"ELEVATION\") 2 0))) (princ)"
            );
            MatchCollection found = Regex.Matches(
                string.Join("\n", session.History),
                "^#([0-9][^\"\n]*)",
                RegexOptions.Multiline
            );
            return found[found.Count - 1].Groups[1].Value.TrimEnd('\r');
        }

        private static void Click(CadDocument document, int tile) =>
            Assert.True(document.TiledViewports.MakeCurrent(tile));

        [Fact]
        public void ASwitch_BringsTheTilesOwnVariables()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);

            Assert.Equal("1 1 2 2 0 0", Values(session));
            Type(session, "UCS", "Z", "30", "ELEVATION", "7");
            Assert.Equal("1 1 2 2 0.5 7", Values(session));

            Type(session, "CVPORT", "3");
            Assert.Equal("0 0 3 3 0 0", Values(session));
            Type(session, "GRIDMODE", "1", "UCS", "Z", "90", "ELEVATION", "9");
            Assert.Equal("0 1 3 3 1 9", Values(session));

            Type(session, "CVPORT", "2");
            Assert.Equal("1 1 2 2 0.5 7", Values(session));

            string path = Path.Combine(_folder, "ucs.dxf");
            document.SaveAs(path, "AC1032", null);
            DxfDatabase saved = DxfDatabase.Open(path);
            Assert.Equal(0.5, saved.Ucsxdir.Y, 6);
            Assert.Equal(7.0, saved.Elevation, 6);
            CadDocument again = CadDocument.Open(path);
            CadCommandSession second = Session(again);
            Assert.Equal("1 1 2 2 0.5 7", Values(second));
            Type(second, "CVPORT", "3");
            Assert.Equal("0 1 3 3 1 9", Values(second));
        }

        [Fact]
        public void ATileWithNoUcsOfItsOwn_ShowsTheOneBeforeAndGivesItsChangeToNone()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Type(session, "CVPORT", "4", "UCSVP", "0", "CVPORT", "2", "UCS", "Z", "30", "CVPORT", "4");
            Assert.EndsWith("0.5 0", Values(session));

            Type(session, "UCS", "Z", "60", "CVPORT", "2");

            Assert.EndsWith("0.5 0", Values(session));
        }

        [Fact]
        public void SingleKeepsTheCurrentTiles_AndASplitCopiesThem()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Type(session, "CVPORT", "3", "-VPORTS", "SI");

            Assert.Equal(new[] { "0,0: " + Upper }, SavedAs(document, ".dxf", "AC1032"));

            Type(session, "-VPORTS", "2", "Vertical");

            Assert.Equal(new[] { "0.5,0: " + Upper, "0,0: " + Upper }, SavedAs(document, ".dxf", "AC1032"));
        }

        [Fact]
        public void JoinKeepsTheDominantTiles_AndRestoreBringsEachItsOwn()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Type(session, "-VPORTS", "Save", "Three", "CVPORT", "3", "GRIDMODE", "1", "CVPORT", "2");
            Assert.Null(document.TiledViewports.Join(3, 4));

            string changed = Upper.Replace("grid False", "grid True");
            Assert.Equal(new[] { "0,0: " + changed, "0.5,0: " + Right }, SavedAs(document, ".dxf", "AC1032"));

            Type(session, "-VPORTS", "Restore", "Three");

            Assert.Equal(
                new[] { "0.5,0: " + Right, "0,0.5: " + Upper, "0,0: " + Lower },
                SavedAs(document, ".dxf", "AC1032")
            );
        }

        [Theory]
        [InlineData("GRIDMODE", "0")]
        [InlineData("SNAPMODE", "0")]
        [InlineData("UCSICON", "ON")]
        [InlineData("UCS", "Z")]
        public void UndoAfterAClickElsewhere_TakesTheChangeBackFromTheTileThatGotIt(string command, string answer)
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            string right = Values(session);
            Click(document, 3);
            string upper = Values(session);
            Click(document, 2);
            Type(session, command, answer);

            if (command == "UCS")
            {
                Type(session, "45");
            }

            string after = Values(session);
            Assert.NotEqual(right, after);

            Click(document, 3);
            Assert.Equal(upper, Values(session));
            Type(session, "U");

            Assert.Equal(2, document.TiledViewports.Current.Id);
            Assert.Equal(right, Values(session));
            Type(session, "REDO");
            Assert.Equal(after, Values(session));
            Click(document, 3);
            Assert.Equal(upper, Values(session));
        }

        [Fact]
        public void UndoOfAnEdit_LeavesTheTilesTheirSettings()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Click(document, 3);
            Type(session, "LINE", "0,0", "1,1", "");
            Click(document, 2);
            string right = Values(session);

            Type(session, "U");

            Assert.Equal(right, Values(session));
            Assert.Equal(
                new[] { "0.5,0: " + Right, "0,0.5: " + Upper, "0,0: " + Lower },
                SavedAs(document, ".dxf", "AC1032")
            );
        }

        [Fact]
        public void AViewSavedInATile_IsSeenAsTheTileIs()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Click(document, 3);

            Type(session, "ELEVATION", "7", "-VIEW", "Save", "upper");

            DxfViewTableRecord view = document.Database.ViewTable["upper"];
            Assert.Equal(60.0, view.LensLength);
            Assert.Equal(1.0, view.ViewDirection.X);
            Assert.Equal(-1.0, view.ViewDirection.Y);
            Assert.Equal(7.0, view.Elevation);
        }

        [Fact]
        public void UndoOfASplit_AndRedo_KeepEachTilesSettings()
        {
            CadDocument document = CadDocument.Open(Three());
            CadCommandSession session = Session(document);
            Type(session, "-VPORTS", "SI", "U");

            Assert.Equal(
                new[] { "0.5,0: " + Right, "0,0.5: " + Upper, "0,0: " + Lower },
                SavedAs(document, ".dxf", "AC1032")
            );
            Type(session, "REDO");
            Assert.Equal(new[] { "0,0: " + Right }, SavedAs(document, ".dxf", "AC1032"));
        }
    }
}
