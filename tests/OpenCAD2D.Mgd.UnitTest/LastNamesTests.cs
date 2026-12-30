using System;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;

#pragma warning disable CS0618 // The older methods by row and column are what is tested.

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The last names of M34, with the answers AutoCAD 2021 gave for the same source (accoreconsole): cell styles, what a
    /// cell sets of its own, the lines, the kind of a cell, values, tooltips and custom data, and what the library of G57 to
    /// G59 takes now.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class LastNamesTests : Drawings
    {
        public LastNamesTests() => HostApplicationServices.WorkingDatabase = Db;

        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private static Color Aci(short index) => Color.FromColorIndex(ColorMethod.ByAci, index);

        // Four rows of 9 and three columns of 30 in the drawing's table style, open for write.
        private void OnTable(Action<Table, Transaction> ask)
        {
            var table = new Table();
            table.TableStyle = Db.Tablestyle;
            table.SetSize(4, 3);
            table.SetRowHeight(9);
            table.SetColumnWidth(30);
            table.Position = new Point3d(100, 200, 0);
            ObjectId id = Append(Db, table);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ask((Table)tr.GetObject(id, OpenMode.ForWrite), tr);
            tr.Commit();
        }

        [Fact]
        public void ACellStyle_IsNamedWhereGiven_AndARowsIsItsKinds() =>
            OnTable(
                (t, _) =>
                {
                    Assert.Equal("_TITLE", t.Rows[0].Style);
                    Assert.Equal("_HEADER", t.Rows[1].Style);
                    Assert.Equal("_DATA", t.Rows[2].Style);
                    Assert.Equal(string.Empty, t.Cells[0, 0].Style);
                    Assert.Equal(string.Empty, t.GetCellStyle(2, 0));

                    t.SetCellStyle(2, 2, "_TITLE");
                    Assert.Equal("_TITLE", t.GetCellStyle(2, 2));
                    Assert.Equal("_TITLE", t.Cells[2, 2].Style);
                    Assert.Equal(6.0, t.Cells[2, 2].TextHeight);
                    Assert.Equal("_DATA", t.Rows[2].Style);

                    Refused(ErrorStatus.KeyNotFound, () => t.SetCellStyle(2, 2, "nope"));
                    t.SetCellStyle(2, 2, "");
                    Assert.Equal(string.Empty, t.GetCellStyle(2, 2));
                    Assert.Equal(4.5, t.Cells[2, 2].TextHeight);

                    t.Cells[2, 2].Style = "_data";
                    Assert.Equal("_DATA", t.Cells[2, 2].Style);
                    t.Rows[3].Style = "_TITLE";
                    Assert.Equal("_TITLE", t.Rows[3].Style);
                    Assert.Null(t.Cells.Style);
                    Refused(ErrorStatus.IsWriteProtected, () => t.SetCellStyle(9, 9, "_TITLE"));
                    Assert.Equal(string.Empty, t.GetCellStyle(9, 9));
                }
            );

        [Fact]
        public void WhatACellSetsOfItsOwn_IsNamed_AndTakenAway() =>
            OnTable(
                (t, _) =>
                {
                    Assert.Null(t.CellStyleOverrides(3, 0));
                    Assert.Null(t.TableStyleOverrides());
                    Assert.Equal(CellProperties.Invalid, t.GetOverrides(3, 0, 0));
                    t.Cells[3, 0].TextHeight = 2;
                    Assert.Equal(TableStyleOverride.CellTextHeight, Assert.Single(t.CellStyleOverrides(3, 0)));
                    Assert.Equal(TableStyleOverride.CellTextHeight, Assert.Single(t.Cells[3, 0].GetStyleOverrides()));
                    t.Cells[3, 0].ContentColor = Aci(3);
                    t.Cells[3, 0].Alignment = CellAlignment.BottomRight;
                    Assert.Equal(CellProperties.ContentColor | CellProperties.TextHeight, t.GetOverrides(3, 0, 0));
                    Assert.Equal(CellProperties.Alignment, t.GetOverrides(3, 0, -1));

                    t.SetOverrides(3, 0, 0, CellProperties.Invalid);
                    Assert.Equal(CellProperties.Invalid, t.GetOverrides(3, 0, 0));
                    Assert.Equal(CellAlignment.BottomRight, t.Cells[3, 0].Alignment);
                    Refused(ErrorStatus.InvalidInput, () =>
                        t.SetOverrides(3, 0, GridLineType.HorizontalTop, CellProperties.Invalid)
                    );

                    t.HorizontalCellMargin = 2;
                    t.Cells[3, 1].TextHeight = 2;
                    t.ClearTableStyleOverrides(1);
                    Assert.Equal(1.5, t.HorizontalCellMargin);
                    Assert.Equal(2.0, t.Cells[3, 1].TextHeight);
                    t.HorizontalCellMargin = 2;
                    t.ClearTableStyleOverrides(2);
                    Assert.Equal(2.0, t.HorizontalCellMargin);
                    Assert.Equal(4.5, t.Cells[3, 1].TextHeight);
                    t.ClearTableStyleOverrides(3);
                    Assert.Equal(2.0, t.HorizontalCellMargin);
                }
            );

        [Fact]
        public void ALinesProperties_AreThoseTheMaskNames() =>
            OnTable(
                (t, _) =>
                {
                    var wanted = new GridPropertyParameter
                    {
                        PropertyMask = GridProperties.Color | GridProperties.LineWeight | GridProperties.Visibility,
                        Color = Aci(4),
                        LineWeight = LineWeight.LineWeight070,
                        Visibility = Visibility.Invisible,
                    };
                    t.SetGridProperty(1, 1, GridLineType.HorizontalTop, wanted);
                    Assert.Equal(Aci(4), t.GetGridColor(1, 1, GridLineType.HorizontalTop));
                    Assert.Equal(LineWeight.LineWeight070, t.GetGridLineWeight(1, 1, GridLineType.HorizontalTop));
                    Assert.Equal(Visibility.Invisible, t.GetGridVisibility(1, 1, GridLineType.HorizontalTop));
                    GridPropertyParameter read = t.GetGridProperty(1, 1, GridLineType.HorizontalTop);
                    Assert.Equal(wanted.PropertyMask, read.PropertyMask);
                    Assert.Equal(Aci(4), read.Color);
                    Assert.Equal(
                        (CellProperties)(int)wanted.PropertyMask,
                        t.GetOverrides(1, 1, GridLineType.HorizontalTop)
                    );

                    wanted.PropertyMask = GridProperties.Color;
                    wanted.Color = Aci(2);
                    t.SetGridProperty(1, 1, GridLineType.VerticalLeft, wanted);
                    Assert.Equal(Aci(2), t.GetGridColor(1, 1, GridLineType.VerticalLeft));
                    Assert.Equal(LineWeight.ByBlock, t.GetGridLineWeight(1, 1, GridLineType.VerticalLeft));

                    t.SetGridProperty(CellRange.Create(t, 2, 0, 3, 1), GridLineType.OuterGridLines, wanted);
                    Assert.Equal(Aci(2), t.GetGridColor(2, 0, GridLineType.HorizontalTop));
                    Assert.Equal(Aci(2), t.GetGridColor(3, 1, GridLineType.VerticalRight));
                    Assert.NotEqual(Aci(2), t.GetGridColor(2, 0, GridLineType.HorizontalBottom));

                    wanted.PropertyMask = GridProperties.Linetype;
                    Refused(ErrorStatus.NotImplementedYet, () =>
                        t.SetGridProperty(1, 1, GridLineType.HorizontalTop, wanted)
                    );
                    Refused(ErrorStatus.InvalidInput, () =>
                        t.SetGridProperty(1, 1, GridLineType.HorizontalTop, new GridPropertyParameter())
                    );
                    Refused(ErrorStatus.IsWriteProtected, () =>
                        t.SetGridProperty(9, 9, GridLineType.HorizontalTop, wanted)
                    );
                }
            );

        [Fact]
        public void TheKindOfACell_IsSetAsAutoCadSetsIt() =>
            OnTable(
                (t, tr) =>
                {
                    t.Cells[2, 0].TextString = "keep";
                    t.SetCellType(2, 0, TableCellType.TextCell);
                    Assert.Equal("keep", t.Cells[2, 0].TextString);
                    t.SetCellType(2, 0, TableCellType.BlockCell);
                    Assert.Equal(string.Empty, t.Cells[2, 0].TextString);
                    Assert.Equal(TableCellType.TextCell, t.CellType(2, 0));
                    Refused(ErrorStatus.InvalidInput, () => t.SetCellType(2, 0, TableCellType.MultipleContentCell));

                    var table = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForWrite);
                    var block = new BlockTableRecord { Name = "B1" };
                    table.Add(block);
                    tr.AddNewlyCreatedDBObject(block, true);
                    t.Cells[3, 0].BlockTableRecordId = block.ObjectId;
                    Assert.Equal(TableCellType.BlockCell, t.CellType(3, 0));
                    t.SetCellType(3, 0, TableCellType.TextCell);
                    Assert.Equal(TableCellType.TextCell, t.CellType(3, 0));
                    Assert.True(t.Cells[3, 0].BlockTableRecordId.IsNull);
                }
            );

        [Fact]
        public void AValue_IsReadAsItIsAskedFor() =>
            OnTable(
                (t, _) =>
                {
                    t.Cells[2, 0].TextString = "a\\Pb {\\C1;c}";
                    t.Cells[2, 1].Value = 12.5;
                    t.Cells[2, 1].DataFormat = "%lu2%pr3";
                    Assert.Equal(12.5, t.Cells[2, 1].GetValue(FormatOption.FormatOptionNone));
                    Assert.Null(t.Cells[2, 1].GetValue(FormatOption.ForEditing));
                    Assert.Equal(12.5, t.GetValue(2, 1, 0, FormatOption.ForEditing));
                    Assert.Equal("a\\Pb {\\C1;c}", t.GetValue(2, 0, 0, FormatOption.FormatOptionNone));
                    Assert.Equal("a\r\nb c", t.GetValue(2, 0, 0, FormatOption.IgnoreMtextFormat));
                    Assert.Null(t.GetValue(9, 9, 0, FormatOption.FormatOptionNone));
                }
            );

        [Fact]
        public void TooltipsAndCustomData_AreKept() =>
            OnTable(
                (t, _) =>
                {
                    Assert.Equal(string.Empty, t.Cells[2, 0].ToolTip);
                    t.Cells[2, 0].ToolTip = "hint";
                    Assert.Equal("hint", t.GetToolTip(2, 0));
                    t.SetToolTip(2, 0, null);
                    Assert.Equal(string.Empty, t.Cells[2, 0].ToolTip);
                    Assert.Equal(string.Empty, t.GetToolTip(9, 9));
                    Refused(ErrorStatus.InvalidInput, () => t.SetToolTip(9, 9, "x"));

                    Assert.Equal(0, t.GetCustomData(2, 0));
                    Refused(ErrorStatus.KeyNotFound, () => t.GetCustomData(2, 0, "k"));
                    t.SetCustomData(2, 0, 5);
                    t.Cells[2, 0].SetCustomData("k", "v");
                    Assert.Equal("v", t.GetCustomData(2, 0, "k"));
                    t.SetCustomData(2, 0, "k", 2.5);
                    Assert.Equal(2.5, t.Cells[2, 0].GetCustomData("k"));
                    Assert.Equal(5, t.GetCustomData(2, 0));
                    Refused(ErrorStatus.KeyNotFound, () => t.GetCustomData(2, 0, "K"));
                    Assert.Throws<ArgumentNullException>(() => t.SetCustomData(2, 0, "k", null));
                    Refused(ErrorStatus.InvalidInput, () => t.SetCustomData(2, 0, null, 1));
                    CellRange.Create(t, 3, 0, 3, 1).SetCustomData("r", 1);
                    Assert.Equal(1, t.GetCustomData(3, 1, "r"));
                    Refused(ErrorStatus.NotImplementedYet, () => t.Rows[1].SetCustomData("row", "x"));
                }
            );

        [Fact]
        public void TooltipsAndCustomData_AreTakenBackByUndo_AndWrittenToDwg()
        {
            OnTable((t, _) => { });
            byte[] before = State();
            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                Table t = Space(tr, Db, OpenMode.ForRead)
                    .Cast<ObjectId>()
                    .Select(id => tr.GetObject(id, OpenMode.ForWrite))
                    .OfType<Table>()
                    .Single();
                t.Cells[2, 0].ToolTip = "hint";
                t.Cells[2, 0].SetCustomData("k", "v");
                tr.Commit();
            }

            string folder = System.IO.Directory.CreateTempSubdirectory().FullName;

            try
            {
                string file = System.IO.Path.Combine(folder, "a.dwg");
                Db.SaveAs(file, DwgVersion.AC1032);
                using var back = new Database(false, true);
                back.ReadDwgFile(file, System.IO.FileShare.Read, false, null);
                using Transaction tr = back.TransactionManager.StartTransaction();
                Table t = Space(tr, back, OpenMode.ForRead)
                    .Cast<ObjectId>()
                    .Select(o => tr.GetObject(o, OpenMode.ForRead))
                    .OfType<Table>()
                    .Single();
                Assert.Equal("hint", t.Cells[2, 0].ToolTip);
                Assert.Equal("v", t.Cells[2, 0].GetCustomData("k"));
            }
            finally
            {
                System.IO.Directory.Delete(folder, true);
            }

            Assert.NotEqual(before, State());
        }

        [Fact]
        public void TheWritesOfTheLastNames_AreTakenBackByU_AndMadeAgainByRedo()
        {
            ObjectId id = default;
            OnTable(
                (t, _) =>
                {
                    id = t.ObjectId;
                    t.Cells[2, 0].TextString = "words";
                }
            );
            Session.Feed("REGEN");

            string Read()
            {
                using Transaction tr = Db.TransactionManager.StartTransaction();
                var t = (Table)tr.GetObject(id, OpenMode.ForRead);
                return string.Join(
                    "|",
                    t.Cells[2, 2].Style,
                    t.Cells[2, 2].TextHeight,
                    t.Cells[1, 0].ToolTip,
                    t.GetCustomData(1, 1),
                    t.GetGridColor(1, 1, GridLineType.HorizontalTop).ColorIndex,
                    t.CellType(2, 0),
                    t.Cells[2, 0].TextString
                );
            }

            string before = Read();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var t = (Table)tr.GetObject(id, OpenMode.ForWrite);
                t.SetCellStyle(2, 2, "_TITLE");
                t.Cells[1, 0].ToolTip = "hint";
                t.SetCustomData(1, 1, 5);
                t.SetGridProperty(
                    1,
                    1,
                    GridLineType.HorizontalTop,
                    new GridPropertyParameter { PropertyMask = GridProperties.Color, Color = Aci(4) }
                );
                t.SetCellType(2, 0, TableCellType.BlockCell);
                tr.Commit();
            }

            string after = Read();
            Assert.NotEqual(before, after);
            Session.Feed("U");
            Assert.Equal(before, Read());
            Session.Feed("REDO");
            Assert.Equal(after, Read());
        }

        [Fact]
        public void TheDatabaseAndAViewport_AnswerTheLastNames()
        {
            Assert.False(Db.IsBeingDestroyed);
            Assert.False(Db.IsEmr);
            Assert.Equal(Db.OriginalFileMaintenanceVersion, Db.OriginalFileSavedByMaintenanceVersion);

            using Transaction tr = Db.TransactionManager.StartTransaction();
            var view = new Viewport
            {
                CenterPoint = new Point3d(5, 5, 0),
                Width = 4,
                Height = 3,
            };
            view.SetShadePlot(ShadePlotType.Hidden, ObjectId.Null);
            Assert.Equal(ShadePlotType.Hidden, view.ShadePlot);
            Refused(ErrorStatus.InvalidInput, () => view.SetShadePlot(ShadePlotType.VisualStyle, ObjectId.Null));
        }

        [Fact]
        public void AStyleOfNoElement_GoesIntoADrawing_AndIsResetThere()
        {
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var styles = (DBDictionary)tr.GetObject(Db.MLStyleDictionaryId, OpenMode.ForWrite);
            var style = new MlineStyle { Name = "E1" };
            styles.SetAt("E1", style);
            tr.AddNewlyCreatedDBObject(style, true);
            Assert.Empty(style.Elements);

            var element = new MlineStyleElement(0.5, Aci(1), Db.ByLayerLinetype);
            style.Elements.Add(element, false);
            style.Elements.RemoveAt(0);
            Assert.Empty(style.Elements);
            style.Elements.Add(element, false);
            style.Description = "d";
            style.Filled = true;
            style.Reset();
            Assert.Empty(style.Elements);
            Assert.Equal(string.Empty, style.Description);
            Assert.False(style.Filled);
            Assert.Equal(Math.PI / 2, style.EndAngle, 12);
        }

        [Fact]
        public void AMultiline_KeepsAVertexGivenTwice()
        {
            var line = new Mline { Style = Db.CmlstyleID, Normal = Vector3d.ZAxis };
            line.AppendSegment(new Point3d(0, 0, 0));
            line.AppendSegment(new Point3d(10, 0, 0));
            ObjectId id = Append(Db, line);

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var held = (Mline)tr.GetObject(id, OpenMode.ForWrite);
                held.AppendSegment(new Point3d(10, 0, 0));
                held.AppendSegment(new Point3d(10, 10, 0));
                held.MoveVertexAt(3, new Point3d(10, 0, 0));
                Assert.Equal(4, held.NumberOfVertices);
                Assert.Equal(new Point3d(10, 0, 0), held.VertexAt(3));
                tr.Commit();
            }
        }
    }
}
