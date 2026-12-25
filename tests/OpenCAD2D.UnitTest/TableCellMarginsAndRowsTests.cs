using System;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The margins a table's style gives one kind of row are those the rows and columns of the table are sized by, and a
    /// table drawn anew keeps the rows the app's own measure gave it.
    /// </summary>
    public class TableCellMarginsAndRowsTests
    {
        // A table of three rows 5 high and two columns of 30 whose style has margins of 1 by 0.8 and whose map gives the data
        // rows 2.5 by 4, as AutoCAD's Table Style dialog sets them; the third row is data.
        private static CadDocument DataMargins(out string handle)
        {
            var db = new DxfDatabase("AC1032");
            db.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));

            if (db.TableStyleDictionary == null)
            {
                db.NamedObjectsDictionary.SetAt("ACAD_TABLESTYLE", new DxfDBDictionary());
            }

            var style = new DxfTableStyle { HorizontalCellMargin = 1.0, VerticalCellMargin = 0.8 };
            db.TableStyleDictionary.SetAt("Standard", style);
            // A cell style of the user's makes the style hold its CELLSTYLEMAP.
            style.AddCellStyle("Notes", "Data");
            var table = new DxfTable(GeoPoint3.Origin, 3, 2, 5.0, 30.0);
            db.ModelSpace.AppendEntity(table);
            string[] lines = db.ToText().Split('\n');

            for (int i = 0; i + 9 < lines.Length; i++)
            {
                if (
                    lines[i].Trim() == "CELLMARGIN_BEGIN"
                    && lines
                        .Skip(i)
                        .Select(l => l.Trim())
                        .FirstOrDefault(l => l == "_TITLE" || l == "_HEADER" || l == "_DATA") == "_DATA"
                )
                {
                    for (int n = 0; n < 4; n++)
                    {
                        lines[i + 2 + 2 * n] = (n % 2 == 0 ? "4.0" : "2.5") + "\r";
                    }
                }
            }

            CadDocument document = CadDocument.From(DxfDatabase.Parse(string.Join("\n", lines)), "margins.dxf");
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            handle = table.Handle;
            return document;
        }

        [Fact]
        public void ARow_IsAsHighAsItsWordsAndTheMarginsOfItsKind()
        {
            CadDocument document = DataMargins(out string handle);

            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "x").Succeeded);

            // One line of 4.5, four thirds of it, and 4 above and below; the style's own margins would give 7.6.
            Assert.Equal(14.0, ((DxfTable)document.FindEntity(handle)).RowHeight(2), 6);
        }

        [Fact]
        public void TheLeastWidthOfAColumn_HasTheWidestMarginsOfItsCells()
        {
            CadDocument document = DataMargins(out string handle);
            var table = (DxfTable)document.FindEntity(handle);

            // The data rows' 2.5 either side and the title's text of 6.
            Assert.Equal(11.0, CadTableEditor.MinimumColumnWidth(table, 0), 6);
        }

        // What a table scaled where it stands was given as its own, margins and the heights of its rows' words, goes when it
        // is scaled back; what the table it was copied from held stays.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ATableScaledAndBack_HoldsOfItsOwnWhatTheOriginalDid(bool ownMargins)
        {
            var db = new DxfDatabase("AC1032");
            var original = new DxfTable(GeoPoint3.Origin, 3, 2, 8.0, 30.0);
            db.ModelSpace.AppendEntity(original);

            if (ownMargins)
            {
                original.TransformBy(GeoTransform3.Scaling(0.5, 0.5, 0.5));
            }

            DxfTableStyleOverride[] before = original.TableStyleOverrides();
            var back = (DxfTable)original.Clone();
            db.ModelSpace.AppendEntity(back);
            back.TransformBy(GeoTransform3.Scaling(2.0, 2.0, 2.0));
            back.TransformBy(GeoTransform3.Scaling(0.5, 0.5, 0.5));

            CadTableEditor.UnscaleStyledWords(original, back, GeoTransform3.Scaling(0.5, 0.5, 0.5));

            Assert.Equal(before, back.TableStyleOverrides());
        }

        [Fact]
        public void ATableDrawnAnewKeepingItsRows_IsNotRaisedForItsWords()
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var table = new DxfTable(GeoPoint3.Origin, 3, 2, 8.0, 30.0);
            db.ModelSpace.AppendEntity(table);
            table.SetTextString(2, 1, "many words that cannot stand on one line of so narrow a column of the table");
            CadDocument document = CadDocument.From(db, "kept.dxf");
            db.FontSearchPath = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);

            CadTableEditor.RedrawKeepingRows(table, document);

            Assert.Equal(8.0, table.RowHeight(2), 9);
        }

        // AutoCAD 2021 breaks a word too long for its cell between its letters and raises the row for the lines, which the
        // app's own measure does not see.
        [Fact]
        public void AWordTooLongForItsCell_RaisesTheRowAsTheLibraryBreaksIt()
        {
            CadDocument document = Arial(out string handle);

            Assert.True(CadTableEditor.SetText(document, handle, 1, 1, new string('M', 40)).Succeeded);

            Assert.Equal(60.0, ((DxfTable)document.FindEntity(handle)).RowHeight(1), 6);
        }

        // Words turned a quarter wrap in the cell's height and ask nothing of the row.
        [Theory]
        [InlineData(DxfRotationAngle.Degrees090)]
        [InlineData(DxfRotationAngle.Degrees270)]
        public void WordsTurnedAQuarter_DoNotRaiseTheirRow(DxfRotationAngle turn)
        {
            CadDocument document = Arial(out string handle);
            var table = (DxfTable)document.FindEntity(handle);
            table.SetTextString(1, 1, "HEA300 S355 with end plates both sides");
            table.SetTextRotation(1, 1, turn);

            Assert.True(CadTableEditor.SetText(document, handle, 2, 0, "x").Succeeded);

            Assert.Equal(10.0, table.RowHeight(1), 6);
            // The first cell's one line of 4.5 and the margins of 1.5.
            Assert.Equal(9.0, CadTableEditor.RowNeeds(document, table)[1], 6);
        }

        [Fact]
        public void TheEditorOfACell_IsAsWideAsTheCellLessItsOwnMargins()
        {
            CadDocument document = DataMargins(out string handle);

            CadInPlaceEdit edit = CadCommands.CellEdit((DxfTable)document.FindEntity(handle), 2, 0);

            // A column of 30 less the data rows' 2.5 either side; the style's own margins would leave 28.
            Assert.Equal(25.0, edit.Width, 6);
        }

        // A table of three rows 10 high and two columns of 30 in Arial.
        private static CadDocument Arial(out string handle)
        {
            var db = new DxfDatabase("AC1032");
            db.TextStyleTable["Standard"].FileName = "arial.ttf";
            var table = new DxfTable(GeoPoint3.Origin, 3, 2, 10.0, 30.0);
            db.ModelSpace.AppendEntity(table);
            CadDocument document = CadDocument.From(db, "arial.dxf");
            document.Fonts = new CadFonts(null, CadFonts.BuiltInName, null);
            handle = table.Handle;
            return document;
        }
    }
}
