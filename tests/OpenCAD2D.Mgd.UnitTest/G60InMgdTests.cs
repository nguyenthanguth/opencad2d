using System;
using System.Drawing;
using System.Drawing.Imaging;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Color = OpenCAD2D.Colors.Color;
using ColorMethod = OpenCAD2D.Colors.ColorMethod;
using Entity = OpenCAD2D.DatabaseServices.Entity;
using Exception = OpenCAD2D.Runtime.Exception;

#pragma warning disable CS0618 // AutoCAD's methods by row and column, which tools still call.

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// What the library of G60 lets a tool do (plot styles by their object, the preview picture given, shade plots by a
    /// visual style), and the table members of M34 where its review found them unlike AutoCAD 2021, as measured in it.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class G60InMgdTests : Drawings
    {
        public G60InMgdTests() => HostApplicationServices.WorkingDatabase = Db;

        private static void Refused(ErrorStatus status, Action act) =>
            Assert.Equal(status, Assert.Throws<Exception>(act).ErrorStatus);

        private static Color Aci(short index) => Color.FromColorIndex(ColorMethod.ByAci, index);

        // The drawing made one plotted by named plot styles, as $PSTYLEMODE 0.
        private ObjectId Named()
        {
            Document.Database.SetHeader("$PSTYLEMODE", new DxfTypedValue(290, "0"));
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var names = (DBDictionary)tr.GetObject(Db.PlotStyleNameDictionaryId, OpenMode.ForRead);
            ObjectId normal = names.GetAt("Normal");
            tr.Commit();
            return normal;
        }

        private ObjectId Line() => Append(Db, new Line(new Point3d(0, 0, 0), new Point3d(1, 1, 0)));

        [Fact]
        public void APlotStyle_IsNamedByItsObject_AsAutoCad()
        {
            ObjectId normal = Named();
            ObjectId id = Line();

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var line = (Entity)tr.GetObject(id, OpenMode.ForWrite);
                Assert.Equal(PlotStyleNameType.PlotStyleNameByLayer, line.PlotStyleNameId.Type);
                Assert.True(line.PlotStyleNameId.Id.IsNull);

                line.PlotStyleNameId = new PlotStyleDescriptor(normal, PlotStyleNameType.PlotStyleNameByBlock);
                Assert.Equal(PlotStyleNameType.PlotStyleNameByBlock, line.PlotStyleNameId.Type);
                Assert.True(line.PlotStyleNameId.Id.IsNull);
                Assert.Equal("ByBlock", line.PlotStyleName);

                // The dictionary's default reads back by its object.
                line.PlotStyleNameId = new PlotStyleDescriptor(
                    ObjectId.Null,
                    PlotStyleNameType.PlotStyleNameIsDictionaryDefault
                );
                Assert.Equal(
                    new PlotStyleDescriptor(normal, PlotStyleNameType.PlotStyleNameById),
                    line.PlotStyleNameId
                );
                Assert.Equal("Normal", line.PlotStyleName);

                line.PlotStyleName = "ByLayer";
                Assert.Equal(PlotStyleNameType.PlotStyleNameByLayer, line.PlotStyleNameId.Type);
                line.PlotStyleName = "Normal";
                Assert.True(line.PlotStyleNameId.Id == normal);
                Refused(ErrorStatus.KeyNotFound, () => line.PlotStyleName = "none such");

                Refused(ErrorStatus.NotThatKindOfClass, () =>
                    line.PlotStyleNameId = new PlotStyleDescriptor(Db.Clayer, PlotStyleNameType.PlotStyleNameById)
                );

                // By its object with none is by layer.
                line.PlotStyleNameId = new PlotStyleDescriptor(ObjectId.Null, PlotStyleNameType.PlotStyleNameById);
                Assert.Equal(PlotStyleNameType.PlotStyleNameByLayer, line.PlotStyleNameId.Type);
                tr.Commit();
            }

            Db.PlotStyleNameId = new PlotStyleDescriptor(normal, PlotStyleNameType.PlotStyleNameById);
            Assert.True(Db.PlotStyleNameId.Id == normal);
            Db.PlotStyleNameId = new PlotStyleDescriptor(normal, PlotStyleNameType.PlotStyleNameByBlock);
            Assert.Equal(PlotStyleNameType.PlotStyleNameByBlock, Db.PlotStyleNameId.Type);
            Assert.True(Db.PlotStyleNameId.Id.IsNull);
            Refused(ErrorStatus.InvalidInput, () =>
                Db.PlotStyleNameId = new PlotStyleDescriptor(ObjectId.Null, PlotStyleNameType.PlotStyleNameById)
            );

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var zero = (LayerTableRecord)tr.GetObject(Db.LayerZero, OpenMode.ForWrite);
                zero.PlotStyleNameId = normal;
                Assert.True(zero.PlotStyleNameId == normal);
                zero.PlotStyleNameId = ObjectId.Null;
                Assert.True(zero.PlotStyleNameId == normal);
                Refused(ErrorStatus.WrongObjectType, () => zero.PlotStyleNameId = Db.Clayer);
                tr.Commit();
            }
        }

        [Fact]
        public void ADrawingPlottedByColour_TakesNoPlotStyleOfAnEntity()
        {
            ObjectId id = Line();
            using Transaction tr = Db.TransactionManager.StartTransaction();
            var line = (Entity)tr.GetObject(id, OpenMode.ForWrite);

            Assert.Equal(PlotStyleNameType.PlotStyleNameByLayer, line.PlotStyleNameId.Type);
            Refused(ErrorStatus.PlotStyleInColorDependentMode, () =>
                line.PlotStyleNameId = new PlotStyleDescriptor(ObjectId.Null, PlotStyleNameType.PlotStyleNameByBlock)
            );
            Db.PlotStyleNameId = new PlotStyleDescriptor(ObjectId.Null, PlotStyleNameType.PlotStyleNameByBlock);
            Assert.Equal(PlotStyleNameType.PlotStyleNameByBlock, Db.PlotStyleNameId.Type);
            tr.Commit();
        }

        [Fact]
        public void APreviewPicture_IsGivenAndTaken()
        {
            Assert.Null(Db.ThumbnailBitmap);

            using (var picture = new Bitmap(17, 9, PixelFormat.Format24bppRgb))
            {
                Db.ThumbnailBitmap = picture;
            }

            using (Bitmap held = Db.ThumbnailBitmap)
            {
                Assert.Equal((17, 9), (held.Width, held.Height));
            }

            Assert.Equal(8, BitConverter.ToInt16(Document.Database.ThumbnailBitmap, 14));
            Db.ThumbnailBitmap = null;
            Assert.Null(Db.ThumbnailBitmap);
        }

        // A drawing with a visual style, Conceptual, as one of AutoCAD's has: the library makes none.
        private static DxfDatabase WithVisualStyle()
        {
            var db = new DxfDatabase("AC1032");
            db.NamedObjectsDictionary.SetAt("ACAD_VISUALSTYLE", new DxfDBDictionary());
            ((DxfDBDictionary)db.NamedObjectsDictionary.GetAt("ACAD_VISUALSTYLE")).SetAt(
                "Conceptual",
                new DxfXrecord()
            );
            string handle = db.VisualStyleDictionary.GetAt("Conceptual").Handle;
            string text = db.ToText().Replace("\r\n", "\n");
            int record = text.IndexOf("\n  5\n" + handle + "\n", StringComparison.Ordinal);
            int at = text.LastIndexOf("\n  0\nXRECORD\n", record, StringComparison.Ordinal);
            int body = text.IndexOf("\n100\nAcDbXrecord\n", at, StringComparison.Ordinal);
            int end = text.IndexOf("\n  0\n", body, StringComparison.Ordinal);
            return DxfDatabase.Parse(
                text.Substring(0, at)
                    + text.Substring(at, body - at).Replace("XRECORD", "VISUALSTYLE")
                    + "\n100\nAcDbVisualStyle\n  2\nConceptual\n 70\n     9"
                    + text.Substring(end)
            );
        }

        [Fact]
        public void AShadePlot_IsByAVisualStyle_AsAutoCad()
        {
            CadDocument document = CadDocument.From(WithVisualStyle());
            var session = new CadCommandSession(document);
            HostApplicationServices.ActiveDocument = () => document;
            HostApplicationServices.SessionOf = d => d == document ? session : null;
            DatabaseServices.Database Db = DatabaseServices.Database.Of(document);
            HostApplicationServices.WorkingDatabase = Db;
            var view = new Viewport();
            ObjectId viewId;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var blocks = (BlockTable)tr.GetObject(Db.BlockTableId, OpenMode.ForRead);
                var paper = (BlockTableRecord)tr.GetObject(blocks[BlockTableRecord.PaperSpace], OpenMode.ForWrite);
                viewId = paper.AppendEntity(view);
                tr.AddNewlyCreatedDBObject(view, true);
                var styles = (DBDictionary)tr.GetObject(Db.VisualStyleDictionaryId, OpenMode.ForRead);
                ObjectId conceptual = styles.GetAt("Conceptual");

                view.SetShadePlot(ShadePlotType.VisualStyle, conceptual);
                Assert.Equal(ShadePlotType.VisualStyle, view.ShadePlot);
                Assert.True(view.ShadePlotId == conceptual);
                Refused(ErrorStatus.InvalidInput, () => view.SetShadePlot(ShadePlotType.VisualStyle, ObjectId.Null));
                Refused(ErrorStatus.InvalidInput, () => view.SetShadePlot(ShadePlotType.VisualStyle, Db.Clayer));
                Refused(ErrorStatus.InvalidInput, () => view.SetShadePlot(ShadePlotType.RenderPreset, ObjectId.Null));
                view.SetShadePlot(ShadePlotType.Wireframe, conceptual);
                Assert.Equal(ShadePlotType.Wireframe, view.ShadePlot);
                Assert.True(view.ShadePlotId.IsNull);

                var layouts = (DBDictionary)tr.GetObject(Db.LayoutDictionaryId, OpenMode.ForRead);
                var setup = (Layout)tr.GetObject(layouts.GetAt("Layout1"), OpenMode.ForWrite);
                setup.SetShadePlot(PlotSettingsShadePlotType.VisualStyle, conceptual);
                Assert.Equal(PlotSettingsShadePlotType.VisualStyle, setup.ShadePlot);
                Assert.True(setup.ShadePlotId == conceptual);
                Refused(ErrorStatus.InvalidInput, () =>
                    setup.SetShadePlot(PlotSettingsShadePlotType.VisualStyle, Db.Clayer)
                );
                setup.SetShadePlot(PlotSettingsShadePlotType.Hidden, conceptual);
                Assert.True(setup.ShadePlotId.IsNull);
                tr.Commit();
            }
        }

        // Four rows of 9 and three columns of 30, the title's cells merged, open for write.
        private void OnTable(Action<Table> ask)
        {
            var table = new Table();
            table.TableStyle = Db.Tablestyle;
            table.SetSize(4, 3);
            table.SetRowHeight(9);
            table.SetColumnWidth(30);
            table.Position = new Point3d(100, 200, 0);
            ObjectId id = Append(Db, table);
            using Transaction tr = Db.TransactionManager.StartTransaction();
            ask((Table)tr.GetObject(id, OpenMode.ForWrite));
            tr.Commit();
        }

        [Fact]
        public void AColumnAndAHiddenCell_ReadNoStyle() =>
            OnTable(t =>
            {
                t.Cells[2, 1].Style = "_HEADER";
                Assert.Equal(string.Empty, t.Columns[1].Style);
                Assert.Equal(string.Empty, t.GetCellStyle(0, 1));
                Assert.Null(CellRange.Create(t, 1, 1, 2, 2).Style);
            });

        [Fact]
        public void OverridesOfAnotherContent_AreTakenAsAutoCadTakesThem() =>
            OnTable(t =>
            {
                t.SetOverrides(2, 1, 1, CellProperties.ContentColor);
                Assert.Equal(CellProperties.ContentColor, t.GetOverrides(2, 1, 0));
                Refused(ErrorStatus.InvalidInput, () => t.SetOverrides(2, 1, 1, CellProperties.Alignment));

                // -1 adds the cell's own to what its content has.
                t.SetOverrides(2, 1, -1, CellProperties.Alignment);
                Assert.Equal(CellProperties.ContentColor, t.GetOverrides(2, 1, 0));
                Assert.Equal(CellProperties.Alignment, t.GetOverrides(2, 1, -1));
                Refused(ErrorStatus.InvalidInput, () => t.SetOverrides(2, 1, -1, CellProperties.TextHeight));
            });

        [Fact]
        public void TheInsideLinesOfOneCell_ArePassedOver() =>
            OnTable(t =>
            {
                var wanted = new GridPropertyParameter { PropertyMask = GridProperties.Color, Color = Aci(2) };

                foreach (GridLineType inside in new[] { GridLineType.HorizontalInside, GridLineType.VerticalInside })
                {
                    t.SetGridProperty(2, 1, inside, wanted);
                    t.SetGridColor(2, 1, inside, Aci(3));
                    t.SetGridLineWeight(2, 1, inside, LineWeight.LineWeight050);
                    t.SetGridVisibility(2, 1, inside, Visibility.Invisible);
                    Assert.Equal((GridProperties)0, t.GetGridProperty(2, 1, inside).PropertyMask);
                    Assert.Equal((CellProperties)0, t.GetOverrides(2, 1, inside));
                }

                Assert.Null(t.CellStyleOverrides(2, 1));
                t.SetGridColor(2, 1, GridLineType.HorizontalTop | GridLineType.VerticalInside, Aci(3));
                Assert.Equal(Aci(3), t.GetGridColor(2, 1, GridLineType.HorizontalTop));

                // A range of one row has no line inside across it, nor one of one column down it.
                Refused(ErrorStatus.InvalidInput, () =>
                    t.SetGridProperty(CellRange.Create(t, 2, 0, 2, 2), GridLineType.HorizontalInside, wanted)
                );
                Refused(ErrorStatus.InvalidInput, () =>
                    t.SetGridProperty(CellRange.Create(t, 1, 2, 3, 2), GridLineType.VerticalInside, wanted)
                );
                t.SetGridProperty(CellRange.Create(t, 2, 1, 2, 1), GridLineType.VerticalInside, wanted);
            });

        [Fact]
        public void ARangesLines_GoRoundAMergedCell() =>
            OnTable(t =>
            {
                var wanted = new GridPropertyParameter { PropertyMask = GridProperties.Color, Color = Aci(2) };
                t.SetGridProperty(CellRange.Create(t, 0, 0, 1, 1), GridLineType.VerticalRight, wanted);
                Assert.Equal(Aci(2), t.GetGridColor(1, 1, GridLineType.VerticalRight));
            });

        [Fact]
        public void CustomData_OfAShortIsAWholeNumber_AndOfSeveralCellsNone() =>
            OnTable(t =>
            {
                t.SetCustomData(2, 1, "k", (short)3);
                Assert.Equal(3, t.GetCustomData(2, 1, "k"));
                CellRange.Create(t, 1, 0, 2, 1).SetCustomData("k", 9);
                Assert.Null(CellRange.Create(t, 1, 0, 2, 1).GetCustomData("k"));
                Assert.Null(CellRange.Create(t, 1, 0, 1, 1).GetCustomData("k"));
                Assert.Equal(9, CellRange.Create(t, 1, 0, 1, 0).GetCustomData("k"));
                Assert.Equal(9, t.Cells[2, 1].GetCustomData("k"));
            });

        // AutoCAD 2021 takes the write of an erased object back with a U of its own: the first U leaves it erased, the
        // second takes the ERASE back.
        [Fact]
        public void AWriteToAnErasedObject_IsAStepOfItsOwn()
        {
            ObjectId id = Line();
            Session.Feed("REGEN");
            Session.Feed("(command \"_.ERASE\" (entlast) \"\")");

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                ((Entity)tr.GetObject(id, OpenMode.ForWrite, true)).ColorIndex = 3;
                tr.Commit();
            }

            Session.Feed("U");
            Assert.Empty(Document.Database.ModelSpace);
            Session.Feed("U");
            Assert.Equal(256, Assert.Single(Document.Database.ModelSpace).ColorIndex);
        }
    }
}
