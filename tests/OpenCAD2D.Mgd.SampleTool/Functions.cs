using System;
using System.Linq;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Application = OpenCAD2D.ApplicationServices.Core.Application;

namespace SampleTool
{
    /// <summary>Functions of AutoLISP, called by the tests from the command line.</summary>
    public class Functions
    {
        private int _calls;

        private static OpenCAD2D.ApplicationServices.Document Document => Application.DocumentManager.MdiActiveDocument;

        /// <summary>The arguments given, each as "code:value".</summary>
        [LispFunction("m19kinds")]
        public static string Kinds(ResultBuffer arguments) =>
            arguments == null
                ? "none"
                : string.Join(
                    " ",
                    arguments
                        .AsArray()
                        .Select(v =>
                            v.TypeCode
                            + ":"
                            + (
                                v.Value is byte[] bytes ? Convert.ToHexString(bytes)
                                : v.Value is ObjectId or SelectionSet ? v.Value.GetType().Name
                                : Convert.ToString(v.Value, System.Globalization.CultureInfo.InvariantCulture)
                            )
                        )
                );

        /// <summary>The arguments given, given back.</summary>
        [LispFunction("m19echo")]
        public static ResultBuffer Echo(ResultBuffer arguments) => arguments;

        [LispFunction("m19answer")]
        public static object Answer(ResultBuffer arguments)
        {
            string which = (string)arguments.AsArray()[0].Value;
            return which switch
            {
                "int" => 7,
                "big" => 100000,
                "true" => true,
                "false" => false,
                "point" => new Point3d(1, 2, 3),
                "value" => new TypedValue((int)LispDataType.Double, 2.5),
                "one" => new ResultBuffer(new TypedValue((int)LispDataType.Int16, (short)1)),
                "dot" => Buffer((5016, -1), (5003, (short)1), (5003, (short)2), (5018, -1)),
                "groups" => Buffer((5016, -1), (10, new Point3d(1, 2, 3)), (8, "0"), (5017, -1)),
                "nil" => Buffer((5019, null)),
                "open" => Buffer((5016, -1), (5003, (short)1)),
                "extra" => Buffer((5003, (short)1), (5017, -1)),
                "short" => (short)1,
                "list" => new[] { 1, 2 },
                _ => null,
            };
        }

        private static ResultBuffer Buffer(params (int Code, object Value)[] items) =>
            new ResultBuffer(items.Select(i => new TypedValue(i.Code, i.Value)).ToArray());

        [LispFunction("m19nothing")]
        public static void Nothing(ResultBuffer arguments) { }

        [LispFunction("m19wrong")]
        public static int Wrong(int x) => x;

        [LispFunction("m19hidden")]
        private static int Hidden(ResultBuffer arguments) => 1;

        /// <summary>One object for the drawing keeps its count.</summary>
        [LispFunction("m19count")]
        [LispFunction("m19tally")]
        public int Count(ResultBuffer arguments) => ++_calls;

        [LispFunction("m19throw")]
        public static object Throw(ResultBuffer arguments) => throw new InvalidOperationException("boom here");

        [LispFunction("c:m19lcmd")]
        public static void Typed(ResultBuffer arguments) => Document.Editor.WriteMessage("\ntyped");

        [LispFunction("atoms-family")]
        public static string Takes(ResultBuffer arguments) => "the tool's";

        [LispFunction("m19ask")]
        public static object Ask(ResultBuffer arguments)
        {
            PromptDoubleResult result = Document.Editor.GetDouble("\nHow much: ");
            return result.Status == PromptStatus.OK ? result.Value : result.Status.ToString();
        }

        [LispFunction("m19add")]
        public static ObjectId Add(ResultBuffer arguments)
        {
            Database database = Document.Database;
            using Transaction transaction = database.TransactionManager.StartTransaction();
            var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
            var line = new Line(Point3d.Origin, new Point3d(5, 0, 0));
            ObjectId id = space.AppendEntity(line);
            transaction.AddNewlyCreatedDBObject(line, true);
            transaction.Commit();
            return id;
        }

        [LispFunction("m19command")]
        public static void RunsACommand(ResultBuffer arguments) =>
            Document.Editor.Command("_.LINE", new Point3d(0, 0, 0), new Point3d(3, 0, 0), "");

        /// <summary>Sets symbols and reads them back.</summary>
        [CommandMethod("M19SYMBOLS")]
        public void Symbols()
        {
            OpenCAD2D.ApplicationServices.Document document = Document;
            var text = new System.Text.StringBuilder();

            foreach (
                object value in new object[]
                {
                    7,
                    100000,
                    2.5,
                    "a",
                    true,
                    new Point3d(1, 2, 3),
                    new Point2d(4, 5),
                    null,
                }
            )
            {
                document.SetLispSymbol("m19s", value);
                object back = document.GetLispSymbol("M19S");
                text.Append(
                    back == null
                        ? "null"
                        : back.GetType().Name
                            + "="
                            + Convert.ToString(back, System.Globalization.CultureInfo.InvariantCulture)
                );
                text.Append("; ");
            }

            foreach (object refused in new object[] { 1.5f, false, ObjectId.Null, new Vector3d(1, 2, 3) })
            {
                try
                {
                    document.SetLispSymbol("m19s", refused);
                    text.Append("taken; ");
                }
                catch (System.Exception exception)
                {
                    text.Append(
                        exception.GetType().Name + " " + (exception as OpenCAD2D.Runtime.Exception)?.ErrorStatus + "; "
                    );
                }
            }

            text.Append(document.GetLispSymbol("a b") == null ? "null; " : "value; ");
            Document.Editor.WriteMessage("\n" + text);
        }

        /// <summary>Calls functions with Application.Invoke.</summary>
        [CommandMethod("M19INVOKE")]
        public void Invoke()
        {
            var text = new System.Text.StringBuilder();

            foreach (
                string name in new[]
                {
                    "m19kinds",
                    "c:m19lcmd",
                    "c:m19made",
                    "m19offered",
                    "m19plain",
                    "c:nothing",
                    "M19TT",
                }
            )
            {
                try
                {
                    ResultBuffer answer = Application.Invoke(
                        new ResultBuffer(
                            new TypedValue((int)LispDataType.Text, name),
                            new TypedValue((int)LispDataType.Int16, (short)4)
                        )
                    );
                    text.Append(
                        name + "=" + (answer == null ? "null" : string.Join(",", answer.AsArray().Select(v => v.Value)))
                    );
                }
                catch (OpenCAD2D.Runtime.Exception exception)
                {
                    text.Append(name + "=" + exception.ErrorStatus);
                }

                text.Append("; ");
            }

            Document.Editor.WriteMessage("\n" + text);
        }

        [CommandMethod("M19DEFUN", CommandFlags.Defun)]
        public void Defun() => Document.Editor.WriteMessage("\ndefun ran");
    }
}
