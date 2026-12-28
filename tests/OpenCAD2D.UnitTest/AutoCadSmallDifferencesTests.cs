using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.TestSupport;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Small differences from AutoCAD 2021 that reviews named and its console measured: what AutoLISP writes, how typed
    /// forms are undone, MTEXT of width 0, STLOUT of meshes, OFFSET of a tilted spline, the sheet of a new layout of an
    /// imperial drawing, header variables a file lacks, what XREF Reload lost, and a savepoint of a group.
    /// </summary>
    public sealed class AutoCadSmallDifferencesTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "c26-" + Guid.NewGuid().ToString("N"));

        public AutoCadSmallDifferencesTests() => Directory.CreateDirectory(_folder);

        public void Dispose()
        {
            WaitingRoutines.EndAll();
            Directory.Delete(_folder, true);
        }

        private string At(string file) => Path.Combine(_folder, file);

        // A drawing as AutoCAD's console opens one in the probes: imperial, TEXTSIZE 0.2, no step made yet.
        private static CadCommandSession Start()
        {
            CadCommandSession session = Session(CadDocument.From(new DxfDatabase("AC1027"), "blank.dxf"));
            Feed(session, "(progn (vl-load-com) (arxload \"AcApp.crx\") (princ))");
            return session;
        }

        // Feeds a line and gives what it wrote after its echo.
        private static string Feed(CadCommandSession session, string line)
        {
            int before = session.History.Count;
            session.Feed(line);
            return string.Join(
                "\n",
                session.History.Skip(before + 1).Select(l => l.TrimEnd()).Where(l => l.Length > 0)
            );
        }

        private static string Line(CadCommandSession session, string handle, double x) =>
            Feed(
                session,
                "(progn (entmake '((0 . \"LINE\") (10 "
                    + x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                    + " 0.0 0.0) (11 0.0 5.0 0.0))) (setq "
                    + handle
                    + " (entlast)) (princ))"
            );

        #region AutoLISP writes

        [Fact]
        public void ALayerNameWithABarIsTakenByEntmodAndEntmake()
        {
            CadCommandSession session = Start();
            Line(session, "l", 1.0);

            Feed(session, "(entmod (subst '(8 . \"x|y\") (assoc 8 (entget l)) (entget l)))");
            Assert.Equal("\"x|y\"", Feed(session, "(cdr (assoc 8 (entget l)))"));
            Assert.Equal("0", Feed(session, "(cdr (assoc 70 (tblsearch \"LAYER\" \"x|y\")))"));
            Feed(session, "(entmake '((0 . \"LINE\") (8 . \"u|v\") (10 0.0 1.0 0.0) (11 5.0 1.0 0.0)))");
            Assert.Equal("\"u|v\"", Feed(session, "(cdr (assoc 2 (tblsearch \"LAYER\" \"u|v\")))"));
            Assert.Equal("\"u|v\"", Feed(session, "(cdr (assoc 8 (entget (entlast))))"));
            Feed(session, "(entmake '((0 . \"TEXT\") (8 . \"p|q\") (10 0.0 2.0 0.0) (40 . 1.0) (1 . \"T\")))");
            Assert.Equal("\"p|q\"", Feed(session, "(cdr (assoc 8 (entget (entlast))))"));
            Assert.Equal("0", Feed(session, "(cdr (assoc 70 (tblsearch \"LAYER\" \"p|q\")))"));
            Run(session, "U", "U");
            Assert.Equal("nil", Feed(session, "(tblsearch \"LAYER\" \"u|v\")"));
        }

        [Theory]
        [InlineData("(0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . 0.0) (1 . \"z\")")]
        [InlineData("(0 . \"TEXT\") (10 0.0 0.0 0.0) (40 . -2.0) (1 . \"z\")")]
        [InlineData(
            "(0 . \"MTEXT\") (100 . \"AcDbEntity\") (100 . \"AcDbMText\") (10 0.0 0.0 0.0) (40 . 0.0) (1 . \"z\")"
        )]
        [InlineData("(0 . \"ATTDEF\") (10 0.0 0.0 0.0) (40 . 0.0) (1 . \"d\") (2 . \"T\") (3 . \"P\") (70 . 0)")]
        public void WordsEntmadeWithNoHeightTakeTextsize(string groups)
        {
            CadCommandSession session = Start();
            Feed(session, "(setvar \"TEXTSIZE\" 3.5)");

            Feed(session, "(entmake '(" + groups + "))");

            Assert.Equal("3.5", Feed(session, "(cdr (assoc 40 (entget (entlast))))"));
        }

        [Fact]
        public void ALayersColorBelowNoughtTurnsItOff_AndAColorTurnsItOn()
        {
            CadCommandSession session = Start();
            Run(session, "-LAYER", "_N", "L1", Enter);
            Feed(session, "(setq la (tblobjname \"LAYER\" \"L1\"))");

            Feed(session, "(setpropertyvalue la \"Color\" -5)");
            Assert.Equal("-5", Feed(session, "(cdr (assoc 62 (entget la)))"));
            Feed(session, "(setpropertyvalue la \"Color\" 3)");
            Assert.Equal("3", Feed(session, "(cdr (assoc 62 (entget la)))"));
            Assert.Contains("ADS request error", Feed(session, "(setpropertyvalue la \"Color\" -256)"));
        }

        [Theory]
        [InlineData("nil", "-1")]
        [InlineData("T", "-1")]
        [InlineData("(list 1.0 2.0 3.0)", "0")]
        public void ALineweightOfNilTOrAPointIsTaken(string value, string kept)
        {
            CadCommandSession session = Start();
            Run(session, "-LAYER", "_N", "L1", Enter);
            Line(session, "l", 1.0);
            Feed(session, "(setq la (tblobjname \"LAYER\" \"L1\"))");
            Feed(session, "(setpropertyvalue l \"LineWeight\" 25)");
            Feed(session, "(setpropertyvalue la \"LineWeight\" 25)");

            Feed(session, "(setpropertyvalue l \"LineWeight\" " + value + ")");
            Feed(session, "(setpropertyvalue la \"LineWeight\" " + value + ")");

            Assert.Equal(kept, Feed(session, "(getpropertyvalue l \"LineWeight\")"));
            Assert.Equal(kept, Feed(session, "(getpropertyvalue la \"LineWeight\")"));

            // By layer is no group 370 in the line's list.
            Assert.Equal(kept == "-1" ? "nil" : "(370 . 0)", Feed(session, "(assoc 370 (entget l))"));
        }

        [Fact]
        public void ATablesRotationIsTaken_AndTheTableStays()
        {
            CadCommandSession session = Start();
            Run(session, "-TABLE", "3", "2", P(110, 190));
            Feed(session, "(setq tb (entlast))");
            string before = Feed(session, "(entget tb)");

            Assert.Equal("nil", Feed(session, "(setpropertyvalue tb \"Rotation\" 0.5)"));

            Assert.Equal(before, Feed(session, "(entget tb)"));
            Assert.Contains("ADS request error", Feed(session, "(setpropertyvalue tb \"Rotation\" \"x\")"));
        }

        [Fact]
        public void ScalesNoAttributeCanFollowAreTaken()
        {
            CadCommandSession session = Start();
            Feed(
                session,
                "(progn (entmake '((0 . \"BLOCK\") (2 . \"AB\") (70 . 2) (10 0.0 0.0 0.0)))"
                    + " (entmake '((0 . \"ATTDEF\") (10 1.0 1.0 0.0) (40 . 1.0) (1 . \"d\") (2 . \"T\") (3 . \"P\") (70 . 0)))"
                    + " (entmake '((0 . \"ENDBLK\"))) (princ))"
            );
            Run(session, "-INSERT", "AB", P(20, 20), "1", "1", "0", "v");
            Feed(session, "(setq in (entlast))");

            Assert.Equal("nil", Feed(session, "(setpropertyvalue in \"ScaleFactors\" (list 1e300 1e300 1e300))"));
            Assert.Equal("1.0e+300", Feed(session, "(cdr (assoc 41 (entget in)))"));
        }

        [Fact]
        public void AWriteToAnErasedObjectIsKeptForEntdel_AndUDropsIt()
        {
            CadCommandSession session = Start();
            Run(session, "REGEN");
            Feed(
                session,
                "(progn (entmake '((0 . \"CIRCLE\") (10 9.0 9.0 0.0) (40 . 1.0))) (setq c (entlast)) (princ))"
            );
            Run(session, "REGEN");
            Feed(session, "(progn (entdel c) (princ))");
            Run(session, "REGEN");

            Assert.Equal("nil", Feed(session, "(setpropertyvalue c \"Radius\" 9.0)"));
            Assert.Equal("9.0", Feed(session, "(getpropertyvalue c \"Radius\")"));
            Assert.Equal("nil", Feed(session, "(entget c)"));
            Run(session, "U");

            Assert.Equal("1.0", Feed(session, "(getpropertyvalue c \"Radius\")"));
            Run(session, "REDO");
            Feed(session, "(progn (entdel c) (princ))");
            Assert.Equal("9.0", Feed(session, "(cdr (assoc 40 (entget c)))"));
        }

        [Fact]
        public void AnObjectEntdelBroughtBackIsWalkedWhereItStood()
        {
            CadCommandSession session = Start();
            Line(session, "a", 1.0);
            Feed(session, "(progn (entmake '((0 . \"POINT\") (10 7.0 7.0 0.0))) (setq p (entlast)) (princ))");
            Feed(
                session,
                "(progn (entdel p) (entmake '((0 . \"CIRCLE\") (10 9.0 9.0 0.0) (40 . 1.0))) (entdel p) (princ))"
            );

            Assert.Equal(
                "(\"LINE\" \"POINT\" \"CIRCLE\")",
                Feed(
                    session,
                    "(progn (setq e (entnext) r nil) (while e (setq r (cons (cdr (assoc 0 (entget e))) r)"
                        + " e (entnext e))) (reverse r))"
                )
            );
        }

        [Theory]
        [InlineData("(10 0.0 0.0 0.0) (10 5.0 10.0 4.0) (10 10.0 0.0 0.0)", "0.0 -0.371391 0.928477")]
        [InlineData("(10 0.0 0.0 0.0) (10 5.0 0.0 4.0) (10 10.0 0.0 0.0)", "0.0 1.0 0.0")]
        [InlineData("(10 0.0 0.0 0.0) (10 0.0 5.0 4.0) (10 0.0 10.0 0.0)", "1.0 0.0 0.0")]
        public void EntgetOfAPlanarSplineGivesItsNormal(string points, string normal)
        {
            CadCommandSession session = Start();
            Feed(
                session,
                "(entmake '((0 . \"SPLINE\") (100 . \"AcDbEntity\") (100 . \"AcDbSpline\") (70 . 0) (71 . 2) (72 . 6)"
                    + " (73 . 3) (74 . 0) (40 . 0.0) (40 . 0.0) (40 . 0.0) (40 . 1.0) (40 . 1.0) (40 . 1.0) "
                    + points
                    + "))"
            );

            string given = Feed(
                session,
                "(progn (setq n (cdr (assoc 210 (entget (entlast))))) (strcat (rtos (car n) 2 6) \" \" (rtos (cadr n) 2 6)"
                    + " \" \" (rtos (caddr n) 2 6)))"
            );

            double[] numbers = given.Trim('"').Split(' ').Select(t => Numbers(t)).ToArray();
            double[] wanted = normal.Split(' ').Select(t => Numbers(t)).ToArray();

            for (int i = 0; i < 3; i++)
            {
                Assert.Equal(wanted[i], numbers[i], 5);
            }
        }

        private static double Numbers(string text) =>
            double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        [Theory]
        [InlineData("(progn (entdel a) (princ))", "(progn (entdel a) (princ))", "1 2 3")]
        [InlineData("(progn (entdel a) (entdel a) (entdel b) (princ))", "(progn (entdel b) (princ))", "1 2 3")]
        public void AWriteToAnErasedObjectLeavesTheWalkAsItWas(string erase, string back, string walk)
        {
            CadCommandSession session = Start();
            Line(session, "a", 1.0);
            Line(session, "b", 2.0);
            Line(session, "c", 3.0);
            Feed(session, erase);
            Feed(session, "(progn (setpropertyvalue a \"Color\" 3) (setpropertyvalue b \"Color\" 4) (princ))");
            Feed(session, back);

            Assert.Equal(
                "(" + walk + ")",
                Feed(
                    session,
                    "(progn (setq e (entnext) r nil) (while e (setq r (cons (fix (cadr (assoc 10 (entget e)))) r))"
                        + " (setq e (entnext e))) (reverse r))"
                )
            );
        }

        [Fact]
        public void TheOnlyObjectOfAFileBroughtBackIsStillTheFirstOfTheWalk()
        {
            var drawn = new DxfDatabase("AC1027");
            drawn.ModelSpace.AppendEntity(
                new DxfLine { StartPoint = new GeoPoint3(7, 0, 0), EndPoint = new GeoPoint3(7, 5, 0) }
            );
            drawn.Save(At("one.dxf"));
            CadCommandSession session = Session(CadDocument.Open(At("one.dxf")));
            Feed(session, "(setq a (entnext))");
            Feed(session, "(progn (entdel a) (entdel a) (princ))");

            Assert.Equal("7.0", Feed(session, "(cadr (assoc 10 (entget (entnext))))"));
        }

        [Fact]
        public void EntlastIsTheLastOfTheWalkWhereAnEarlierOneWasBroughtBack()
        {
            CadCommandSession session = Start();
            Line(session, "a", 1.0);
            Line(session, "b", 2.0);
            Feed(session, "(progn (entdel a) (entdel a) (princ))");

            Assert.Equal("2.0", Feed(session, "(cadr (assoc 10 (entget (entlast))))"));
            Line(session, "c", 3.0);
            Assert.Equal("3.0", Feed(session, "(cadr (assoc 10 (entget (entlast))))"));
        }

        [Fact]
        public void TheFirstObjectOfAFileBroughtBackIsStillTheFirstOfTheWalk()
        {
            var drawn = new DxfDatabase("AC1027");

            foreach (double x in new[] { 7.0, 8.0 })
            {
                drawn.ModelSpace.AppendEntity(
                    new DxfLine { StartPoint = new GeoPoint3(x, 0, 0), EndPoint = new GeoPoint3(x, 5, 0) }
                );
            }

            drawn.Save(At("two.dxf"));
            CadCommandSession session = Session(CadDocument.Open(At("two.dxf")));
            Feed(session, "(setq a (entnext))");
            Feed(session, "(progn (entdel a) (entdel a) (princ))");

            Assert.Equal("7.0", Feed(session, "(cadr (assoc 10 (entget (entnext))))"));
            Assert.Equal("8.0", Feed(session, "(cadr (assoc 10 (entget (entnext (entnext)))))"));
        }

        [Fact]
        public void AWriteToAnErasedObjectOnALayerSinceLockedLeavesItErased()
        {
            CadCommandSession session = Start();
            Line(session, "a", 1.0);
            Feed(session, "(progn (entdel a) (princ))");
            Run(session, "_.-LAYER", "_LOck", "0", Enter);

            Feed(session, "(setq r (vl-catch-all-apply 'setpropertyvalue (list a \"Color\" 3)))");

            Assert.Empty(session.Document.ModelSpace.Block);
        }

        #endregion

        #region Undo of typed forms

        [Theory]
        [InlineData("(progn (entmake '((0 . \"LINE\") (10 0.0 0.0 0.0) (11 0.0 5.0 0.0))) (princ))")]
        [InlineData("(progn (setvar \"LTSCALE\" 3.0) (princ))")]
        public void WhatIsTypedBeforeTheFirstStepIsNotRedone(string form)
        {
            CadCommandSession session = Start();
            Feed(session, form);

            Assert.Equal("Everything has been undone", Feed(session, "U"));
            Assert.Equal("REDO must immediately follow the U or UNDO command.", Feed(session, "REDO"));
            Assert.Empty(session.Document.ModelSpace.Block);
            Assert.Equal("Nothing to undo", Feed(session, "U"));
        }

        [Theory]
        [InlineData("(setvar \"CMDECHO\" (getvar \"CMDECHO\"))", "Nothing to redo")]
        [InlineData("(setvar \"CLAYER\" \"0\")", "Nothing to redo")]
        [InlineData("(getvar \"CMDECHO\")", "LINE\nEverything has been redone")]
        public void ASetvarEndsTheRedo(string form, string said)
        {
            CadCommandSession session = Start();
            Run(session, "_.LINE", P(1, 0), P(1, 5), Enter);
            Run(session, "U");
            Feed(session, form);

            Assert.Equal(said, Feed(session, "REDO"));
        }

        // The x of the lines of the drawing, in the order they were made, as the probes of AutoCAD read them.
        private static string Xs(CadCommandSession session) =>
            string.Join(
                " ",
                session
                    .Document.ModelSpace.Block.OfType<DxfLine>()
                    .Select(l => l.StartPoint.X.ToString("0", System.Globalization.CultureInfo.InvariantCulture))
            );

        private static void MRedo(CadCommandSession session, string count)
        {
            Feed(session, "MREDO");
            Feed(session, count);
        }

        private static CadCommandSession TypedThenDrawn(params double[] drawn)
        {
            CadCommandSession session = Start();
            Line(session, "l", 9.0);

            foreach (double x in drawn)
            {
                Run(session, "_.LINE", P(x, 0), P(x, 5), Enter);
            }

            return session;
        }

        [Fact]
        public void UndoPastWhatWasTypedFirstKeepsEveryRedo()
        {
            CadCommandSession session = TypedThenDrawn(1, 2);
            Feed(session, "U");
            Feed(session, "U");

            Assert.Equal("Everything has been undone", Feed(session, "U"));
            Assert.Equal("REDO must immediately follow the U or UNDO command.", Feed(session, "REDO"));
            Assert.Equal("Nothing to undo", Feed(session, "U"));
            MRedo(session, "A");
            Assert.Equal("9 1 2", Xs(session));
        }

        [Fact]
        public void TheFirstMRedoPutsBackWhatWasTypedFirstWithTheStepAfterIt()
        {
            CadCommandSession session = TypedThenDrawn(1, 2);
            Feed(session, "U");
            Feed(session, "U");
            Feed(session, "U");

            MRedo(session, "1");
            Assert.Equal("9 1", Xs(session));
            MRedo(session, "1");
            Assert.Equal("9 1 2", Xs(session));
        }

        [Theory]
        [InlineData("UNDO 10")]
        [InlineData("UNDO B Y")]
        public void RedoPutsBackAllThatOneUndoTookWithWhatWasTypedFirst(string undo)
        {
            CadCommandSession session = TypedThenDrawn(1, 2);

            foreach (string part in undo.Split(' '))
            {
                Feed(session, part);
            }

            Assert.Equal("", Xs(session));
            Feed(session, "REDO");
            Assert.Equal("9 1 2", Xs(session));
        }

        [Fact]
        public void WhatIsTypedAfterAllWasUndoneIsSaidToBeUndone()
        {
            CadCommandSession session = TypedThenDrawn();
            Feed(session, "U");
            Line(session, "m", 7.0);

            Assert.Equal("Everything has been undone", Feed(session, "U"));
            MRedo(session, "A");
            Assert.Equal("7", Xs(session));
        }

        #endregion

        #region MTEXT

        private static List<string> Exploded(string contents, double width)
        {
            var database = new DxfDatabase("AC1027");
            database.ModelSpace.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(0, 0, 0),
                    TextHeight = 2.0,
                    Width = width,
                    Contents = contents,
                }
            );
            CadCommandSession session = Session(CadDocument.From(database, "m.dxf"));
            Run(session, "EXPLODE", new[] { session.Document.ModelSpace.Block.First().Handle }, Enter);
            return session
                .Document.ModelSpace.Block.OfType<DxfDBText>()
                .Select(t => FormattableString.Invariant($"{t.Position.X:0.0}:{t.TextString}"))
                .ToList();
        }

        [Fact]
        public void AnMTextOfNoWidthTakesNoIndent() =>
            Assert.Equal(Exploded("abc", 0.0), Exploded("\\pxi3,l2,r3;abc", 0.0));

        [Fact]
        public void ARightJustifiedLineTheIndentsPushPastTheEdge_EndsWhereItStarts()
        {
            // 20 wide, indents of 12 and 6 and a right one of 6: the line starts at 18, right of 14, and ends there.
            double flush = double.Parse(
                Exploded("\\pxqr;kkkkk", 20.0).Single().Split(':')[0],
                System.Globalization.CultureInfo.InvariantCulture
            );
            double pushed = double.Parse(
                Exploded("\\pxi6,l3,r3,qr;kkkkk", 20.0).Single().Split(':')[0],
                System.Globalization.CultureInfo.InvariantCulture
            );

            Assert.Equal(-2.0, pushed - flush, 1);
        }

        #endregion

        #region STLOUT of meshes

        // A MESH of the corners of a cube of side 10 from x, with the faces given, at a level of smoothing.
        private static string Mesh(double x, string handle, int level, params int[][] faces)
        {
            var text = new StringBuilder();
            text.Append("0\nMESH\n5\n")
                .Append(handle)
                .Append("\n100\nAcDbEntity\n8\n0\n100\nAcDbSubDMesh\n71\n2\n72\n0\n");
            text.Append("91\n").Append(level).Append("\n92\n8\n");

            foreach (
                int[] c in new[]
                {
                    new[] { 0, 0, 0 },
                    new[] { 1, 0, 0 },
                    new[] { 1, 1, 0 },
                    new[] { 0, 1, 0 },
                    new[] { 0, 0, 1 },
                    new[] { 1, 0, 1 },
                    new[] { 1, 1, 1 },
                    new[] { 0, 1, 1 },
                }
            )
            {
                text.Append("10\n").Append((int)x + 10 * c[0]).Append("\n20\n").Append(10 + 10 * c[1]);
                text.Append("\n30\n").Append(10 * c[2]).Append('\n');
            }

            text.Append("93\n").Append(faces.Sum(f => f.Length + 1)).Append('\n');

            foreach (int[] face in faces)
            {
                text.Append("90\n").Append(face.Length).Append('\n');

                foreach (int i in face)
                {
                    text.Append("90\n").Append(i).Append('\n');
                }
            }

            return text.Append("94\n0\n95\n0\n90\n0\n").ToString();
        }

        private static readonly int[][] Cube =
        {
            new[] { 0, 3, 2, 1 },
            new[] { 4, 5, 6, 7 },
            new[] { 0, 1, 5, 4 },
            new[] { 1, 2, 6, 5 },
            new[] { 2, 3, 7, 6 },
            new[] { 3, 0, 4, 7 },
        };

        private static CadCommandSession Meshes(params string[] meshes)
        {
            string dxf = "0\nSECTION\n2\nENTITIES\n" + string.Concat(meshes) + "0\nENDSEC\n0\nEOF\n";
            return Session(CadDocument.From(DxfDatabase.Parse(dxf), "mesh.dxf"));
        }

        [Fact]
        public void StlOutWritesAWatertightMeshTurnedOutwards_AndLeavesAnOpenOne()
        {
            // The first face of the closed one is given the other way round.
            int[][] turned = new[] { new[] { 0, 1, 2, 3 } }.Concat(Cube.Skip(1)).ToArray();
            CadCommandSession session = Meshes(Mesh(10, "A1", 0, turned), Mesh(40, "A2", 0, Cube.Skip(1).ToArray()));

            Run(session, "STLOUT", new[] { "A1", "A2" }, Enter);
            Assert.Contains("1 was filtered out", session.History);
            Run(session, "_No", At("cube.stl"));

            double[][] v = File.ReadAllLines(At("cube.stl"))
                .Select(l => l.Trim())
                .Where(l => l.StartsWith("vertex", StringComparison.Ordinal))
                .Select(l =>
                    l.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                        .Skip(1)
                        .Select(t => Numbers(t))
                        .ToArray()
                )
                .ToArray();
            Assert.Equal(36, v.Length);
            double volume = 0.0;

            for (int i = 0; i < v.Length; i += 3)
            {
                var a = new GeoVector3(v[i][0], v[i][1], v[i][2]);
                var b = new GeoVector3(v[i + 1][0], v[i + 1][1], v[i + 1][2]);
                var c = new GeoVector3(v[i + 2][0], v[i + 2][1], v[i + 2][2]);
                volume += a.DotProduct(b.CrossProduct(c)) / 6.0;
            }

            Assert.Equal(1000.0, volume, 6);
        }

        [Fact]
        public void StlOutSaysItDoesNotWriteASmoothedMesh()
        {
            CadCommandSession session = Meshes(Mesh(10, "A1", 1, Cube));

            Run(session, "STLOUT", new[] { "A1" }, Enter);

            Assert.Contains("A smoothed mesh is not written: lower its smoothness to none.", session.History);
            Assert.True(session.IsRunning);
            Run(session, Esc);
        }

        #endregion

        #region OFFSET of a tilted spline

        private static CadCommandSession Tilted(string points)
        {
            CadCommandSession session = Start();
            Feed(session, "(command \"_.SPLINE\" " + points + " \"\" \"\" \"\")");
            return session;
        }

        [Fact]
        public void ASplineOfATiltedPlaneIsOffsetInIt()
        {
            CadCommandSession session = Tilted("\"0,0,0\" \"10,8,8\" \"20,0,0\" \"30,8,8\"");
            DxfSpline source = session.Document.ModelSpace.Block.OfType<DxfSpline>().Single();

            Run(session, "OFFSET", "2", new[] { source.Handle }, P(15, 30), Enter);

            // AutoCAD 2021: from (-1.7669, 0.662589, 0.662589) to (28.2331, 8.66259, 8.66259), in the plane z = y.
            DxfSpline made = session
                .Document.ModelSpace.Block.OfType<DxfSpline>()
                .Single(s => s.Handle != source.Handle);
            var tolerance = new Tolerance(1E-3, 1E-6);
            Assert.True(made.StartPoint.IsEqualTo(new GeoPoint3(-1.7669, 0.662589, 0.662589), tolerance));
            Assert.True(made.EndPoint.IsEqualTo(new GeoPoint3(28.2331, 8.66259, 8.66259), tolerance));
        }

        [Fact]
        public void ASplineSeenEdgeOnIsRefusedInAutoCadsWords()
        {
            CadCommandSession session = Tilted("\"0,0,0\" \"10,0,8\" \"20,0,0\" \"30,0,8\"");
            string handle = session.Document.ModelSpace.Block.OfType<DxfSpline>().Single().Handle;

            Run(session, "OFFSET", "2", new[] { handle });

            Assert.Contains("Cannot offset that object at current view direction.", session.History);
            Run(session, Enter);
        }

        #endregion

        #region Layouts, headers, losses, savepoints

        [Fact]
        public void ANewLayoutOfAnImperialDrawingHasALetterSheetInInches()
        {
            CadDocument document = CadDocument.From(new DxfDatabase("AC1027"), "imperial.dxf");
            document.Database.Measurement = DxfMeasurementValue.English;
            CadCommandSession session = Session(document);

            Run(session, "-LAYOUT", "_New", "Sheet");

            CadSpace sheet = document.Spaces.Single(s => s.Name == "Sheet");
            CadPlotSettings settings = CadPlotSettings.Read(document, sheet);
            Assert.Equal("ANSI A", settings.Paper.Name);
            Assert.True(settings.Landscape);
            Assert.Equal(25.4, settings.PaperUnits, 9);
            Assert.Equal(DxfPlotPaperUnit.Inches, settings.PaperUnitsKind);
        }

        [Fact]
        public void ADxfWithNoHeaderReadsCeltypeByLayer_AndKeepsItSaved()
        {
            File.WriteAllText(
                At("bare.dxf"),
                "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n10\n0\n20\n0\n11\n5\n21\n5\n0\nENDSEC\n0\nEOF\n"
            );
            CadDocument document = CadDocument.Open(At("bare.dxf"));
            Assert.Equal("ByLayer", document.Database.Celtype);

            document.SaveAs(At("saved.dxf"));

            Assert.Equal("ByLayer", CadDocument.Open(At("saved.dxf")).Database.Celtype);
        }

        [Fact]
        public void XrefReloadSaysWhatTheFileLost()
        {
            DamagedDwg.Write(At("lost.dwg"));
            CadCommandSession session = Session(Blank());
            Run(session, "-XREF", "A", At("lost.dwg"), P(0, 0), Enter, Enter, Enter);

            int before = session.History.Count;
            Run(session, "-XREF", "_R", "lost");

            Assert.Contains("1 object of lost.dwg could not be read (damaged 1).", session.History.Skip(before));
        }

        [Fact]
        public void ALossWithNoHandleIsCountedToo()
        {
            DxfRepair Lost(string handle) =>
                (DxfRepair)
                    Activator.CreateInstance(
                        typeof(DxfRepair),
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
                        null,
                        new object[]
                        {
                            DxfRepairKind.LostData,
                            "lost",
                            0,
                            handle,
                            false,
                            DxfRepairAction.Reported,
                            false,
                            null,
                            null,
                            null,
                            null,
                            null,
                        },
                        null
                    );

            // Two entries of one object, and two sections that were passed over.
            Assert.Equal(3, CadReadLoss.Broken(new[] { Lost("2A"), Lost("2a"), Lost(null), Lost(null) }));
        }

        [Fact]
        public void ASavepointKeepsAnEarlierEditThatLeftNoRecord()
        {
            CadDocument document = Blank();
            document.BeginGroup("TEST");
            CadLayouts.Written(
                document.ApplyEdit("TEST", null, s => s.Database.TextStyleTable["Standard"].PriorSize = 7.0)
            );
            CadGroupMark mark = document.MarkGroup();
            CadLayouts.Written(
                document.ApplyEdit("TEST", null, s =>
                    s.Append(document.CurrentSpace, new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(1, 0, 0)))
                )
            );

            document.BackTo(mark);
            document.EndGroup();

            Assert.Empty(document.ModelSpace.Block);
            Assert.Equal(7.0, document.Database.TextStyleTable["Standard"].PriorSize, 9);
        }

        #endregion
    }
}
