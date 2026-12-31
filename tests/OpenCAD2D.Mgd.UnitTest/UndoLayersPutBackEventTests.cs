using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// A tool is told of the U and REDO of a layer change, and reads through what it holds, the same where the layer's
    /// record is written back into the open drawing as where the drawing is read again.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class UndoLayersPutBackEventTests : Drawings
    {
        private void LetReadingsGo() =>
            typeof(CadDocument)
                .GetMethod("DropReads", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Document, null);

        private List<string> Run(bool putsBack)
        {
            var log = new List<string>();
            Document.PutsLayersBack = putsBack;
            ObjectId id;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                var table = (LayerTable)tr.GetObject(Db.LayerTableId, OpenMode.ForWrite);
                var made = new LayerTableRecord { Name = "A" + (putsBack ? 1 : 2) };
                id = table.Add(made);
                tr.AddNewlyCreatedDBObject(made, true);
                tr.Commit();
            }

            void Say(string what, DBObject of) =>
                log.Add(
                    what
                        + " "
                        + of.GetType().Name
                        + (
                            of is LayerTableRecord layer
                                ? " " + layer.Color.ColorIndex + " " + layer.IsOff
                                : string.Empty
                        )
                        + (of.IsUndoing ? " undoing" : string.Empty)
                );

            Db.ObjectOpenedForModify += (s, e) => Say("opening", e.DBObject);
            Db.ObjectModified += (s, e) => Say("modified", e.DBObject);

            LayerTableRecord held;

            using (Transaction tr = Db.TransactionManager.StartTransaction())
            {
                held = (LayerTableRecord)tr.GetObject(id, OpenMode.ForRead);
                tr.Commit();
            }

            held.Modified += (s, e) => Say("held modified", held);
            held.ModifyUndone += (s, e) => Say("held undone", held);

            // The app's own layer commands make the steps that are written back; a transaction's writes are read back.
            string name = held.Name;
            Document.BeginUndoGroup();
            Assert.True(CadLayerEditor.SetColor(Document, name, 3).Succeeded);
            Assert.True(CadLayerEditor.SetOn(Document, name, false).Succeeded);
            Document.EndUndoGroup();

            log.Add("-- U");
            LetReadingsGo();
            Assert.True(Document.Undo());
            log.Add("held " + held.Color.ColorIndex + " " + held.IsOff);
            log.Add("-- REDO");
            LetReadingsGo();
            Assert.True(Document.Redo());
            log.Add("held " + held.Color.ColorIndex + " " + held.IsOff);
            return log;
        }

        [Fact]
        public void TheUndoAndRedoOfALayerChange_AreToldAsWithTheDrawingReadAgain()
        {
            List<string> read;

            using (var other = new UndoLayersPutBackEventTests())
            {
                read = other.Run(false);
                Assert.Equal(0, other.Document.LayersPutBack);
            }

            // The other drawing took the application's: this one takes it back.
            HostApplicationServices.ActiveDocument = () => Document;
            HostApplicationServices.SessionOf = d => d == Document ? Session : null;
            List<string> back = Run(true);

            Assert.Equal(2, Document.LayersPutBack);
            Assert.Contains(back, l => l.StartsWith("held") && l.Contains("undone"));
            Assert.Contains("held 7 False", back);
            Assert.Equal(read.Select(l => l.Replace("A2", "A1")), back);
        }
    }
}
