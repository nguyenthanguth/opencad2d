using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using Xunit;
using Exception = OpenCAD2D.Runtime.Exception;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>What a review of the parameters of tools attacked (m15's part3).</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class AssocVariableReviewTests : Drawings
    {
        // A drawing of its own with its commands, as Drawings makes the first.
        private sealed class Sheet
        {
            internal Sheet()
            {
                Document = CadDocument.From(new DxfDatabase("AC1032"));
                Session = new CadCommandSession(Document);
            }

            internal CadDocument Document { get; }

            internal CadCommandSession Session { get; }

            internal void Feed(params string[] typed)
            {
                foreach (string line in typed)
                {
                    Session.Feed(line);
                }
            }
        }

        // A line, a circle and two lines at an angle, each with a dimensional constraint: d1, rad1 and ang1.
        private static Sheet Measured()
        {
            var sheet = new Sheet();
            DxfBlockTableRecord space = sheet.Document.Database.ModelSpace;
            sheet.Document.ApplyEdit("LINE", null, s =>
            {
                foreach (DxfEntity entity in Figure())
                {
                    space.AppendEntity(entity);
                    s.Added(sheet.Document.ModelSpace, entity);
                }
            });
            sheet.Feed("DCHORIZONTAL", "0,0", "100,0", "50,-20", "");
            sheet.Feed("DCRADIUS", "320,0", "340,20", "");
            sheet.Feed("DCANGULAR", "50,200", "35,235", "90,220", "");
            return sheet;
        }

        private static DxfEntity[] Figure() =>
            new DxfEntity[]
            {
                new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)),
                new DxfCircle(new GeoPoint3(300, 0, 0), new GeoVector3(0, 0, 1), 20),
                new DxfLine(new GeoPoint3(0, 200, 0), new GeoPoint3(100, 200, 0)),
                new DxfLine(new GeoPoint3(0, 200, 0), new GeoPoint3(70, 270, 0)),
            };

        private static List<string> Names(Sheet sheet) =>
            CadParameters.Rows(sheet.Document).Select(r => r.Name).ToList();

        private static List<string> Geometry(Sheet sheet) =>
            sheet
                .Document.Database.ModelSpace.Where(e => !e.IsErased)
                .Select(e =>
                    e switch
                    {
                        DxfLine l => F(l.StartPoint.X, l.StartPoint.Y, l.EndPoint.X, l.EndPoint.Y),
                        DxfCircle c => F(c.Center.X, c.Center.Y, c.Radius),
                        _ => null,
                    }
                )
                .Where(s => s != null)
                .ToList();

        private static string F(params double[] numbers) =>
            string.Join(" ", numbers.Select(n => (Math.Round(n, 6) + 0.0).ToString(CultureInfo.InvariantCulture)));

        private static IEnumerable<ObjectId> Actions(Transaction tr, Database db, string space)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            ObjectId network = AssocNetwork.GetInstanceFromObject(bt[space], false, true, "");
            return ((AssocNetwork)tr.GetObject(network, OpenMode.ForRead)).GetActions.Cast<ObjectId>();
        }

        private static AssocVariable Variable(
            Transaction tr,
            Database db,
            string name,
            string space = "*Model_Space"
        ) =>
            Actions(tr, db, space)
                .Select(id => tr.GetObject(id, OpenMode.ForWrite))
                .OfType<AssocVariable>()
                .Single(v => v.Name == name);

        private static void Set(Database db, string name, string expression, string space = "*Model_Space")
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            string message = "";
            Variable(tr, db, name, space).SetExpression(expression, "", true, true, ref message, true);
            tr.Commit();
        }

        [Theory]
        [InlineData("d1", "40")]
        [InlineData("d1", "rad1*3")]
        [InlineData("rad1", "35")]
        [InlineData("rad1", "d1/8")]
        [InlineData("ang1", "60")]
        [InlineData("ang1", "rad1+100")]
        public void EveryKindOfDimensionFollows_AsTheAppsOwnEditDoes(string name, string expression)
        {
            Sheet tool = Measured();
            Sheet app = Measured();
            Assert.Equal(new[] { "d1", "rad1", "ang1" }.OrderBy(n => n), Names(tool).OrderBy(n => n));
            Set(Database.Of(tool.Document), name, expression);
            Assert.True(CadParameters.Edit(app.Document, name, expression).Succeeded);
            Assert.Equal(Geometry(app), Geometry(tool));
        }

        [Theory]
        [InlineData("d1", "0")]
        [InlineData("d1", "-5")]
        [InlineData("rad1", "0")]
        [InlineData("rad1", "-3")]
        [InlineData("d1", "1/0")]
        [InlineData("ang1", "ang1+1")]
        [InlineData("d1", "")]
        public void AValueThatCannotBeIsRefused_TheDrawingAsBefore(string name, string expression)
        {
            Sheet tool = Measured();
            Sheet app = Measured();
            bool refused = !CadParameters.Edit(app.Document, name, expression).Succeeded;
            var before = Geometry(tool);
            Database db = Database.Of(tool.Document);
            using Transaction tr = db.TransactionManager.StartTransaction();
            AssocVariable variable = Variable(tr, db, name);
            string was = variable.Expression;
            string message = "";

            if (refused)
            {
                Assert.Throws<Exception>(() => variable.SetExpression(expression, "", true, true, ref message, true));
                Assert.Equal(was, variable.Expression);
                Assert.Equal(before, Geometry(tool));
                Assert.NotEmpty(message);
            }
            else
            {
                variable.SetExpression(expression, "", true, true, ref message, true);
                Assert.Equal(Geometry(app), Geometry(tool));
            }
        }

        // A name of another script, and an expression that reads it.
        [Fact]
        public void NamesOfOtherScriptsAreKeptAndRead()
        {
            Sheet sheet = Measured();
            Database db = Database.Of(sheet.Document);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                Variable(tr, db, "d1").SetName("Länge_宽", true);
                tr.Commit();
            }

            Set(db, "rad1", "Länge_宽/4");
            Assert.Equal(25, ((DxfCircle)sheet.Document.Database.ModelSpace.First(e => e is DxfCircle)).Radius, 9);
            var bytes = new MemoryStream();
            sheet.Document.Database.Save(bytes);
            bytes.Position = 0;
            CadDocument read = CadDocument.From(DxfDatabase.Open(bytes));
            Assert.Contains(CadParameters.Rows(read), r => r.Name == "Länge_宽");
            Assert.Contains(CadParameters.Rows(read), r => r.Expression == "Länge_宽/4");
        }

        [Fact]
        public void AParameterOfPaperSpaceIsReadAndSet()
        {
            var sheet = new Sheet();
            sheet.Feed("TILEMODE", "0", "LINE", "0,0", "100,0", "");
            sheet.Feed("DCHORIZONTAL", "0,0", "100,0", "50,-20", "");
            DxfBlockTableRecord paper = sheet.Document.CurrentSpace.Block;
            Assert.NotEqual("*Model_Space", paper.Name);
            sheet.Feed("TILEMODE", "1");
            Database db = Database.Of(sheet.Document);
            Set(db, "d1", "40", paper.Name);
            var line = (DxfLine)paper.First(e => e is DxfLine && !e.IsErased);
            Assert.Equal(40, Math.Abs(line.EndPoint.X - line.StartPoint.X), 6);

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                Assert.Equal("40", Variable(tr, db, "d1", paper.Name).Expression);
            }

            Assert.True(sheet.Document.Undo());
            line = (DxfLine)
                sheet
                    .Document.Spaces.Single(s => s.Block.Name == paper.Name)
                    .Block.First(e => e is DxfLine && !e.IsErased);
            Assert.Equal(100, Math.Abs(line.EndPoint.X - line.StartPoint.X), 6);
        }

        [Fact]
        public void ADrawingReadInTheBackgroundTakesANewExpression_AndSavesIt()
        {
            Sheet sheet = Measured();
            string folder = Directory.CreateTempSubdirectory("m15").FullName;

            try
            {
                string file = Path.Combine(folder, "a.dwg");
                Database.Of(sheet.Document).SaveAs(file, DwgVersion.Current);

                using (var db = new Database(false, true))
                {
                    db.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                    Set(db, "d1", "40");

                    db.SaveAs(file, DwgVersion.Current);
                }

                using (var db = new Database(false, true))
                {
                    db.ReadDwgFile(file, FileOpenMode.OpenForReadAndAllShare, false, null);
                    using Transaction tr = db.TransactionManager.StartTransaction();
                    Assert.Equal("40", Variable(tr, db, "d1").Expression);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        // What a tool hangs on a variable or on the group stays when the drawing is solved, as its handle does.
        [Fact]
        public void WhatIsHungOnTheObjectsOfTheConstraintsStaysThroughASolve()
        {
            Sheet sheet = Measured();
            Database db = Database.Of(sheet.Document);
            var hung = new List<(ObjectId Owner, ObjectId Dictionary)>();

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                var apps = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForWrite);
                var app = new RegAppTableRecord { Name = "M15" };
                apps.Add(app);
                tr.AddNewlyCreatedDBObject(app, true);

                foreach (ObjectId id in Actions(tr, db, "*Model_Space").ToList())
                {
                    DBObject held = tr.GetObject(id, OpenMode.ForWrite);
                    held.CreateExtensionDictionary();
                    held.XData = new ResultBuffer(new TypedValue(1001, "M15"), new TypedValue(1000, "kept"));
                    hung.Add((id, held.ExtensionDictionary));
                }

                tr.Commit();
            }

            Assert.Equal(4, hung.Count);
            Set(db, "d1", "40");

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                foreach ((ObjectId owner, ObjectId dictionary) in hung)
                {
                    DBObject held = tr.GetObject(owner, OpenMode.ForRead);
                    Assert.Equal(dictionary, held.ExtensionDictionary);
                    Assert.Equal("kept", held.XData.AsArray()[1].Value);
                }
            }
        }

        [Fact]
        public void AHundredLivesOfExpressionsAreUndoneAndDoneAgain()
        {
            var random = new Random(15);

            for (int life = 0; life < 100; life++)
            {
                Sheet sheet = Measured();
                Database db = Database.Of(sheet.Document);
                var states = new List<string> { State(sheet, db) };

                for (int step = 0; step < 4; step++)
                {
                    string name = new[] { "d1", "rad1", "ang1" }[random.Next(3)];
                    string expression = (random.Next(20, 80) + (random.Next(2) == 0 ? 0 : 0.5)).ToString(
                        CultureInfo.InvariantCulture
                    );

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        string message = "";
                        AssocVariable variable = Variable(tr, db, name);

                        if (variable.Expression == expression)
                        {
                            continue;
                        }

                        variable.SetExpression(expression, "", true, true, ref message, true);

                        if (random.Next(4) == 0)
                        {
                            tr.Abort();
                            Assert.Equal(states[^1], State(sheet, db));
                            continue;
                        }

                        tr.Commit();
                    }

                    states.Add(State(sheet, db));
                }

                for (int at = states.Count - 2; at >= 0; at--)
                {
                    Assert.True(sheet.Document.Undo());
                    Assert.Equal(states[at], State(sheet, db));
                }

                for (int at = 1; at < states.Count; at++)
                {
                    Assert.True(sheet.Document.Redo());
                    Assert.Equal(states[at], State(sheet, db));
                }
            }
        }

        // The geometry, the parameters and the ids of the network.
        private static string State(Sheet sheet, Database db)
        {
            using Transaction tr = db.TransactionManager.StartTransaction();
            return string.Join(";", Geometry(sheet))
                + "|"
                + string.Join(";", CadParameters.Rows(sheet.Document).Select(r => r.Name + "=" + r.Expression))
                + "|"
                + string.Join(";", Actions(tr, db, "*Model_Space").Select(i => i.Handle.Value).OrderBy(n => n));
        }

        [Fact]
        public void ReachingAShownDrawingDoesNotTellItAsChanged()
        {
            var sheet = new Sheet();
            Database.Of(sheet.Document);
            Assert.NotNull(sheet.Document.Database.MLStyleDictionary);
            Assert.False(sheet.Document.IsModified);
            Assert.False(sheet.Document.CanUndo);
        }

        // A shown drawing with no STANDARD is given it when a tool first reaches it, after the user's edits too: nothing
        // is told as changed, and U and REDO of what was done before leave the drawing whole.
        [Fact]
        public void TheStandardMlineStyleGivenToAShownDrawing_LeavesUAndRedoWhole()
        {
            var sheet = new Sheet();
            Assert.Null(sheet.Document.Database.MLStyleDictionary);
            sheet.Feed("LINE", "0,0", "100,0", "", "GCHORIZONTAL", "50,0");
            Database db = Database.Of(sheet.Document);
            Assert.NotNull(sheet.Document.Database.MLStyleDictionary);

            while (sheet.Document.Undo()) { }

            while (sheet.Document.Redo()) { }

            var bytes = new MemoryStream();
            sheet.Document.Database.Save(bytes);
            bytes.Position = 0;
            DxfDatabase read = DxfDatabase.Open(bytes);
            Assert.Single(read.ModelSpace);
            Assert.True(read.MLStyleDictionary == null || read.MLStyleDictionary.Contains("Standard"));
            Assert.NotNull(AssocNetwork.GetInstanceFromDatabase(db, false, "").Database);
        }
    }
}
