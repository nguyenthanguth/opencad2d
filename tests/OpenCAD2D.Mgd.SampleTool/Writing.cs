using System;
using System.Threading;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Exception = OpenCAD2D.Runtime.Exception;

namespace SampleTool
{
    /// <summary>Commands that write through transactions, as a tool written for AutoCAD does.</summary>
    public class Writing
    {
        /// <summary>What the last commit of <c>WWAIT</c> answered: OK, or the error status.</summary>
        public static string Committed;

        /// <summary>What a thread of the tool's own was told when it read the drawing.</summary>
        public static string Elsewhere;

        /// <summary>Lines <c>WMANY</c> makes.</summary>
        public const int Many = 10000;

        private static Document Doc => Application.DocumentManager.MdiActiveDocument;

        private static BlockTableRecord Space(Transaction tr)
        {
            var bt = (BlockTable)tr.GetObject(Doc.Database.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        }

        private static void Draw(Transaction tr, double y)
        {
            var line = new Line(new Point3d(0, y, 0), new Point3d(10, y, 0));
            Space(tr).AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        [CommandMethod("WONE")]
        public void One()
        {
            using Transaction tr = Doc.TransactionManager.StartTransaction();
            Draw(tr, 1);
            tr.Commit();
        }

        [CommandMethod("WMANY")]
        public void WriteMany()
        {
            using Transaction tr = Doc.TransactionManager.StartTransaction();
            BlockTableRecord space = Space(tr);

            for (int i = 0; i < Many; i++)
            {
                var line = new Line(new Point3d(0, i, 0), new Point3d(10, i, 0));
                space.AppendEntity(line);
                tr.AddNewlyCreatedDBObject(line, true);
            }

            tr.Commit();
        }

        // Commits one line, then fails with a second transaction open.
        [CommandMethod("WFAIL")]
        public void Fail()
        {
            using (Transaction first = Doc.TransactionManager.StartTransaction())
            {
                Draw(first, 1);
                first.Commit();
            }

            Transaction open = Doc.TransactionManager.StartTransaction();
            Draw(open, 2);
            throw new InvalidOperationException("boom");
        }

        // A line, a question with the transaction open, another line, a commit.
        [CommandMethod("WWAIT")]
        public void Wait()
        {
            Committed = null;
            Editor ed = Doc.Editor;
            using Transaction tr = Doc.TransactionManager.StartTransaction();
            Draw(tr, 1);
            PromptPointResult r = ed.GetPoint("\nSecond: ");

            try
            {
                Draw(tr, r.Status == PromptStatus.OK ? r.Value.Y : 2);
                tr.Commit();
                Committed = "OK " + r.Status;
            }
            catch (Exception refused)
            {
                Committed = refused.ErrorStatus + " " + r.Status;
            }
        }

        [CommandMethod("WTHREAD")]
        public void ReadElsewhere()
        {
            Database db = Doc.Database;
            ObjectId layers = db.LayerTableId;
            var thread = new Thread(() =>
            {
                try
                {
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    tr.GetObject(layers, OpenMode.ForRead);
                    Elsewhere = "read";
                }
                catch (System.Exception refused)
                {
                    Elsewhere = refused.GetType().Name;
                }
            });
            thread.Start();
            thread.Join();
        }

        /// <summary>What a button of the tool's own window does: writes, asks, and takes it back.</summary>
        public static void WriteAskAndAbort()
        {
            using DocumentLock held = Doc.LockDocument();
            using Transaction tr = Doc.TransactionManager.StartTransaction();
            Draw(tr, 1);
            Doc.Editor.GetPoint("\nThen: ");
            tr.Abort();
        }
    }
}
