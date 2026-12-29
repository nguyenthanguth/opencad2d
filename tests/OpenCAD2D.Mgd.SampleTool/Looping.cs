using System;
using System.Collections.Generic;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Exception = OpenCAD2D.Runtime.Exception;

namespace SampleTool
{
    /// <summary>A tool that asks in a loop and does with its transactions what the answer says, and a window's button.</summary>
    public class Looping
    {
        /// <summary>What <c>WHOOK</c> runs.</summary>
        public static Action Hook;

        private static Document Doc => Application.DocumentManager.MdiActiveDocument;

        /// <summary>A line at the height, appended and told to the innermost transaction.</summary>
        public static void Draw(Database db, Transaction tr, double y)
        {
            var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var space = (BlockTableRecord)tr.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
            var line = new Line(new Point3d(0, y, 0), new Point3d(10, y, 0));
            space.AppendEntity(line);
            tr.AddNewlyCreatedDBObject(line, true);
        }

        /// <summary>What a button of the tool's own window does: one line in a transaction of its own.</summary>
        public static void Button(double y)
        {
            Database db = Doc.Database;
            using Transaction tr = db.TransactionManager.StartTransaction();
            Draw(db, tr, y);
            tr.Commit();
        }

        // B begins a transaction, D<y> draws in the innermost, C commits it, A aborts it; Q, Esc and another command commit
        // all; L returns with them open; T throws.
        [CommandMethod("WLOOP")]
        public void Loop()
        {
            Document doc = Doc;
            Database db = doc.Database;
            var open = new Stack<Transaction>();

            while (true)
            {
                PromptResult answer = doc.Editor.GetString("\nDo: ");
                string word = answer.Status == PromptStatus.OK ? answer.StringResult.ToUpperInvariant() : "Q";

                try
                {
                    if (word == "Q")
                    {
                        while (open.Count > 0)
                        {
                            using Transaction done = open.Pop();
                            done.Commit();
                        }

                        return;
                    }

                    if (word == "L")
                    {
                        return;
                    }

                    if (word == "T")
                    {
                        throw new InvalidOperationException("thrown");
                    }

                    if (word == "B")
                    {
                        open.Push(db.TransactionManager.StartTransaction());
                    }
                    else if (word[0] == 'D' && open.Count > 0)
                    {
                        Draw(db, open.Peek(), double.Parse(word.AsSpan(1)));
                    }
                    else if (word == "C" && open.Count > 0)
                    {
                        using Transaction done = open.Pop();
                        done.Commit();
                    }
                    else if (word == "A" && open.Count > 0)
                    {
                        using Transaction done = open.Pop();
                        done.Abort();
                    }
                }
                catch (Exception) when (answer.Status != PromptStatus.OK)
                {
                    // Ended under the code: its writes are refused.
                    return;
                }
            }
        }

        [CommandMethod("WHOOK")]
        public void Hooked() => Hook();
    }
}
