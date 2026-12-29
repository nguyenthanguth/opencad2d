using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.ExceptionServices;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The drawing AutoCAD 2021's answers of choosing were measured on, each object with a colour of its own by which it is
    /// named: 1 a line at y 0 from x 0 to 10, 2 a circle at (20,0) of radius 3, 3 a line from 30 to 40, 4 a line at y 10 on a
    /// locked layer, 5 one at y 20 on a layer turned off, 6 one at y 30 on a frozen layer, 7 an insert of INNER at (50,0) with
    /// the attribute 17, 8 an insert of OUTER at (70,0) scaled 2, 9 a line at y -10, 10 a vertical line at x 5 from -15 to -5,
    /// 30 a text at (90,0), 31 a line of paper space. INNER holds the line 11, the circle 12 and the attribute definition 13;
    /// OUTER holds an insert 14 of INNER and the line 15.
    /// </summary>
    public abstract class SelectionDrawing : IDisposable
    {
        private static readonly string[] Setup =
        {
            "(defun mk (l) (entmake l))",
            "(mk '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"LOCKED\") (70 . 0) (62 . 7)))",
            "(mk '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"OFF\") (70 . 0) (62 . 7)))",
            "(mk '((0 . \"LAYER\") (100 . \"AcDbSymbolTableRecord\") (100 . \"AcDbLayerTableRecord\") (2 . \"FRZ\") (70 . 0) (62 . 7)))",
            "(mk '((0 . \"LINE\") (62 . 1) (10 0 0 0) (11 10 0 0)))",
            "(mk '((0 . \"CIRCLE\") (62 . 2) (10 20 0 0) (40 . 3)))",
            "(mk '((0 . \"LINE\") (62 . 3) (10 30 0 0) (11 40 0 0)))",
            "(mk '((0 . \"LINE\") (62 . 4) (8 . \"LOCKED\") (10 0 10 0) (11 10 10 0)))",
            "(mk '((0 . \"LINE\") (62 . 5) (8 . \"OFF\") (10 0 20 0) (11 10 20 0)))",
            "(mk '((0 . \"LINE\") (62 . 6) (8 . \"FRZ\") (10 0 30 0) (11 10 30 0)))",
            "(mk '((0 . \"BLOCK\") (2 . \"INNER\") (70 . 2) (10 0 0 0)))",
            "(mk '((0 . \"LINE\") (62 . 11) (10 0 0 0) (11 5 0 0)))",
            "(mk '((0 . \"CIRCLE\") (62 . 12) (10 2 3 0) (40 . 1)))",
            "(mk '((0 . \"ATTDEF\") (62 . 13) (10 0 6 0) (40 . 2) (1 . \"d\") (3 . \"p\") (2 . \"TAG\") (70 . 0)))",
            "(mk '((0 . \"ENDBLK\")))",
            "(mk '((0 . \"BLOCK\") (2 . \"OUTER\") (70 . 0) (10 0 0 0)))",
            "(mk '((0 . \"INSERT\") (62 . 14) (2 . \"INNER\") (10 1 1 0)))",
            "(mk '((0 . \"LINE\") (62 . 15) (10 0 -3 0) (11 5 -3 0)))",
            "(mk '((0 . \"ENDBLK\")))",
            "(mk '((0 . \"INSERT\") (62 . 7) (66 . 1) (2 . \"INNER\") (10 50 0 0)))",
            "(mk '((0 . \"ATTRIB\") (62 . 17) (10 50 6 0) (40 . 2) (1 . \"VAL\") (2 . \"TAG\") (70 . 0)))",
            "(mk '((0 . \"SEQEND\")))",
            "(mk '((0 . \"INSERT\") (62 . 8) (2 . \"OUTER\") (10 70 0 0) (41 . 2) (42 . 2) (43 . 2)))",
            "(mk '((0 . \"LINE\") (62 . 9) (10 0 -10 0) (11 10 -10 0)))",
            "(mk '((0 . \"LINE\") (62 . 10) (10 5 -15 0) (11 5 -5 0)))",
            "(mk '((0 . \"TEXT\") (62 . 30) (10 90 0 0) (40 . 3) (1 . \"HELLO\")))",
            "(mk '((0 . \"LINE\") (62 . 31) (67 . 1) (410 . \"Layout1\") (10 0 0 0) (11 10 10 0)))",
            "(command \"_.-LAYER\" \"_LOCK\" \"LOCKED\" \"_OFF\" \"OFF\" \"_FREEZE\" \"FRZ\" \"\")",
        };

        private Action<Editor> _code;
        private ExceptionDispatchInfo _failed;

        protected SelectionDrawing()
        {
            Session = Tool.Session();
            var view = new CadView(1131, 530);
            view.ZoomTo(new DisplayBox(-30, -30, 130, 60), 0);
            Session.View = view;
            Session.PickAperture = 3 / view.PixelsPerUnit;
            Document = new ApplicationServices.Document(Session);
            HostApplicationServices.ActiveDocument = () => Session.Document;
            HostApplicationServices.SessionOf = d => d == Session.Document ? Session : null;

            foreach (string line in Setup)
            {
                Session.Feed(line);
            }

            Session.Registry.Add(new CadCommand("Q", c => CadCodeRun.Body(c, Code)));
            Session.Registry.Add(new CadCommand("QU", c => CadCodeRun.Body(c, Code), usesSelection: true));
        }

        // The command line catches what a tool throws, so a failed assertion of the code is kept and thrown after it.
        private void Code()
        {
            try
            {
                _code(Document.Editor);
            }
            catch (Xunit.Sdk.XunitException failed)
            {
                _failed = ExceptionDispatchInfo.Capture(failed);
            }
        }

        protected CadCommandSession Session { get; }

        protected ApplicationServices.Document Document { get; }

        protected Database Db => Document.Database;

        public void Dispose()
        {
            HostApplicationServices.ActiveDocument = null;
            HostApplicationServices.SessionOf = null;
            HostApplicationServices.WorkingDatabase = null;
            GC.SuppressFinalize(this);
        }

        // Runs code as the command Q of a tool and types the lines; gives what the command line wrote.
        protected string Run(Action<Editor> code, params string[] lines) => RunAs("Q", code, lines);

        protected string RunAs(string command, Action<Editor> code, params string[] lines)
        {
            _code = code;
            int from = Session.History.Count;
            Session.Feed(command);
            Type(lines);
            _failed?.Throw();
            string said = string.Join("\n", Session.History.Skip(from));
            Assert.False(Session.IsRunning, said);
            Assert.Equal(0, CadCodeRun.Threads);
            return said;
        }

        protected void Type(params string[] lines) => Tool.Type(Session, lines);

        // What GetSelection or another call for objects gave: the status and the colours.
        protected string Choose(Func<Editor, PromptSelectionResult> call, params string[] lines)
        {
            PromptSelectionResult result = null;
            Run(ed => result = call(ed), lines);
            return Names(result);
        }

        protected string Names(PromptSelectionResult result) =>
            result.Value == null ? result.Status.ToString() : Names(result.Value.GetObjectIds());

        protected string Names(IEnumerable<ObjectId> ids) => string.Join(" ", ids.Select(Name));

        protected string Name(ObjectId id)
        {
            if (id.IsNull)
            {
                return "null";
            }

            using Transaction tr = Db.TransactionManager.StartTransaction();
            return ((Entity)tr.GetObject(id, OpenMode.ForRead, true)).ColorIndex.ToString();
        }

        protected static Point3d At(double x, double y) => new Point3d(x, y, 0);

        protected static Point3dCollection Points(params double[] numbers)
        {
            var points = new Point3dCollection();

            for (int i = 0; i < numbers.Length; i += 2)
            {
                points.Add(At(numbers[i], numbers[i + 1]));
            }

            return points;
        }

        protected static SelectionFilter Filter(params (int Code, object Value)[] groups) =>
            new SelectionFilter(groups.Select(g => new TypedValue(g.Code, g.Value)).ToArray());
    }
}
