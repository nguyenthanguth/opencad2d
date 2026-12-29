using System;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    /// <summary>What the review of the functions calls: a question inside a transaction, calls of other functions.</summary>
    public class ReviewFunctions
    {
        /// <summary>What the last <c>m19asktr</c> was told; "thrown Type" where its question threw.</summary>
        public static string Told;

        private static OpenCAD2D.ApplicationServices.Document Document => Application.DocumentManager.MdiActiveDocument;

        private static ResultBuffer Call(string name, params object[] values)
        {
            var buffer = new ResultBuffer(new TypedValue((int)LispDataType.Text, name));

            foreach (object value in values)
            {
                buffer.Add(new TypedValue((int)LispDataType.Int16, Convert.ToInt16(value)));
            }

            return Application.Invoke(buffer);
        }

        /// <summary>Draws a line, asks inside the transaction and commits.</summary>
        [LispFunction("m19asktr")]
        public static object AskInTransaction(ResultBuffer arguments)
        {
            Database database = Document.Database;
            using Transaction transaction = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
            var line = new Line(new Point3d(0, 50, 0), new Point3d(10, 50, 0));
            space.AppendEntity(line);
            transaction.AddNewlyCreatedDBObject(line, true);
            Told = "nothing";

            try
            {
                PromptDoubleResult result = Document.Editor.GetDouble("\nAsk a number: ");
                Told = result.Status.ToString();
                transaction.Commit();
                return result.Value;
            }
            catch (System.Exception thrown)
            {
                Told += " thrown " + thrown.GetType().Name;
                throw;
            }
        }

        /// <summary>Calls <c>m19two</c>, a function of a tool, as AutoCAD 2021 lets a function do.</summary>
        [LispFunction("m19invoke")]
        public static object Invokes(ResultBuffer arguments) => Convert.ToInt32(Call("m19two").AsArray()[0].Value);

        [LispFunction("m19two")]
        public static object Two(ResultBuffer arguments) => 2;

        /// <summary>Calls itself through <c>Application.Invoke</c> as many times as the number given says.</summary>
        [LispFunction("m19rec")]
        public static object Recurse(ResultBuffer arguments)
        {
            int left = Convert.ToInt32(arguments.AsArray()[0].Value);
            return left <= 0 ? 0 : Convert.ToInt32(Call("m19rec", left - 1).AsArray()[0].Value) + 1;
        }

        /// <summary>Calls the function named, and gives the result codes of its answer.</summary>
        [LispFunction("m19call")]
        public static object Calls(ResultBuffer arguments)
        {
            ResultBuffer back = Call((string)arguments.AsArray()[0].Value);
            return back == null ? "null" : string.Join(" ", Array.ConvertAll(back.AsArray(), v => v.TypeCode));
        }

        [CommandMethod("M19CALL")]
        public void CallsFromACommand()
        {
            ResultBuffer back = Call("c:m19bad");
            Document.Editor.WriteMessage(
                "\ncalled " + string.Join(" ", Array.ConvertAll(back.AsArray(), v => v.TypeCode))
            );
        }

        /// <summary>Draws with <c>Editor.Command</c>, the second point asked of the user.</summary>
        [LispFunction("m19line")]
        public static void Draws(ResultBuffer arguments)
        {
            object end = arguments == null ? new Point3d(3, 0, 0) : "\\";
            Document.Editor.Command("_.LINE", Point3d.Origin, end, "");
        }

        [LispFunction("m19edgrouped")]
        public static void DrawsGrouped(ResultBuffer arguments) => Document.Editor.Command("M19GB.M19SAME");

        [CommandMethod("C")]
        public void NamedAsAnAlias() => Document.Editor.WriteMessage("\ntool C ran");

        [CommandMethod("M19GT", "M19CLEAR", CommandFlags.Transparent)]
        public void TransparentInAGroup() => Document.Editor.WriteMessage("\ntransparent ran");

        [CommandMethod("M19EDITOR")]
        public void RunsTheToolsCommands()
        {
            Document.Editor.Command("M19GB.M19SAME");
            Document.Editor.Command("C");
        }
    }
}
