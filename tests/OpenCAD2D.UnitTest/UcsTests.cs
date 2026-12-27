using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// User coordinate systems (C7): the conversions, the UCS command and its options, points typed in a UCS, the grid, ortho
    /// and polar along it, the commands that measure and make objects in it, and the systems saved as AutoCAD saves them.
    /// </summary>
    public class UcsTests
    {
        private static readonly double Cos30 = Math.Cos(Math.PI / 6.0);

        /// <summary>Saves a document into a folder of its own under %TEMP%\gk\drawing\ucs-tests and reads the file back.</summary>
        private static DxfDatabase Saved(CadDocument document)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "saved.dxf");
                document.SaveAs(path);
                return DxfDatabase.Parse(File.ReadAllText(path));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void AUcsTurned30DegreesAt100And50_TakesPointsToTheWorldAndBack()
        {
            CadUcs ucs = CadUcs.InPlane(P(100, 50), Math.PI / 6.0);

            Near(P(100 + 10 * Cos30, 55), ucs.ToWorld(P(10, 0)));
            Near(P(5, 10 * Cos30), ucs.ToUcs(P(100, 60)));
            Near(P(-37.5, 12.25), ucs.ToUcs(ucs.ToWorld(P(-37.5, 12.25))));
            Near(new GeoPoint3(5, 10 * Cos30, 7), ucs.ToUcs(new GeoPoint3(100, 60, 7)));
            Assert.Equal(Math.PI / 3.0, ucs.AngleToWorld(Math.PI / 6.0), 12);
            Assert.Equal(0.0, ucs.AngleToUcs(Math.PI / 6.0), 12);
            Assert.True(ucs.IsPlanar);
            Assert.False(ucs.IsWorld);
            Assert.True(CadUcs.World.IsWorld);

            // A system whose Y axis stands up out of the plan is not one the view from above can work in.
            Assert.False(new CadUcs(GeoPoint3.Origin, GeoVector3.XAxis, GeoVector3.ZAxis).IsPlanar);
            Assert.Throws<ArgumentException>(() =>
                new CadUcs(GeoPoint3.Origin, GeoVector3.XAxis, new GeoVector3(2, 0, 0))
            );
        }

        [Fact]
        public void ALineTypedAt100Degrees0_InAUcsTurnedAQuarter_IsUprightInTheWorld()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "100,50", Enter, "UCS", "Z", "90");
            Run(session, "LINE", "0,0", "@100<0", Enter, "LINE", "100,0", "-20,0", Enter);

            var lines = All<DxfLine>(document.ModelSpace);
            Assert.Equal(2, lines.Count);
            Near(new GeoPoint3(100, 50, 0), lines[0].StartPoint);
            Near(new GeoPoint3(100, 150, 0), lines[0].EndPoint);
            Near(new GeoPoint3(100, 150, 0), lines[1].StartPoint);
            Near(new GeoPoint3(100, 30, 0), lines[1].EndPoint);
        }

        [Fact]
        public void APointTypedAfterAStar_IsInWorldCoordinates_AndIdSaysThePointInTheUcs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "100,50", Enter, "UCS", "Z", "90");
            Run(session, "LINE", "*0,0", "@*5,0", Enter);

            DxfLine line = All<DxfLine>(document.ModelSpace).Single();
            Near(new GeoPoint3(0, 0, 0), line.StartPoint);
            Near(new GeoPoint3(5, 0, 0), line.EndPoint);

            // The world point (100, 60) is 10 along the X axis of the UCS, which points up the world's Y.
            Run(session, "ID", P(100, 60));
            Assert.Equal(" X = 10.0000     Y = 0.0000     Z = 0.0000", session.History.Last());
            Run(session, "DIST", P(100, 50), P(100, 60));
            Assert.Contains(session.History, l =>
                l.StartsWith("Delta X = 10.0000,  Delta Y = 0.0000", StringComparison.Ordinal)
            );
        }

        [Fact]
        public void APointTakenAsADisplacement_IsMeasuredAlongTheAxesOfTheUcs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "*100,0", Enter, "UCS", "Z", "90", "LINE", "*0,0", "*10,0", Enter);
            string handle = All<DxfLine>(document.ModelSpace).Single().Handle;

            // 10,0 typed and Enter: 10 along the X axis of the UCS, which points up the world's Y.
            Run(session, "MOVE", new[] { handle }, Enter, "10,0", Enter);
            DxfLine line = Entity<DxfLine>(document, handle);
            Near(new GeoPoint3(0, 10, 0), line.StartPoint);
            Near(new GeoPoint3(10, 10, 0), line.EndPoint);
        }

        [Fact]
        public void OrthoGridSnapAndPolar_FollowTheAxesOfTheUcs()
        {
            CadDocument blank = Blank();
            PickIndex index = blank.GetPickIndex(blank.ModelSpace);
            CadUcs ucs = CadUcs.InPlane(P(0, 0), Math.PI / 6.0);
            var snap = new ObjectSnap(Tight)
            {
                IsOn = false,
                Ortho = true,
                Ucs = ucs,
            };

            CadSnapResult held = snap.Snap(index, ucs.ToWorld(P(100, 10)), 1.0, ucs.ToWorld(P(0, 0)));
            Assert.Equal(CadSnapKind.Ortho, held.Kind);
            Near(ucs.ToWorld(P(100, 0)), held.Point);

            snap.Ortho = false;
            snap.GridSnap = true;
            CadSnapResult gridded = snap.Snap(index, ucs.ToWorld(P(12, 18)), 1.0);
            Assert.Equal(CadSnapKind.Grid, gridded.Kind);
            Near(ucs.ToWorld(P(10, 20)), gridded.Point);

            snap.GridSnap = false;
            snap.Polar = true;
            snap.PolarAngle = Math.PI / 4.0;
            double off = 44.0 * Math.PI / 180.0;
            CadSnapResult tracked = snap.Snap(
                index,
                ucs.ToWorld(P(100 * Math.Cos(off), 100 * Math.Sin(off))),
                5.0,
                ucs.ToWorld(P(0, 0))
            );
            double along = 100 * Math.Cos(Math.PI / 180.0);
            Assert.Equal(CadSnapKind.Polar, tracked.Kind);
            Near(ucs.ToWorld(P(along * Math.Cos(Math.PI / 4.0), along * Math.Sin(Math.PI / 4.0))), tracked.Point);
        }

        [Fact]
        public void UcsPreviousRestoreAndDelete_GoBackThroughTheSystems()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            CadUcsManager systems = document.Ucs;

            Run(session, "UCS", "Z", "30", "UCS", "NA", "S", "Tilted30");
            Assert.Equal("Tilted30", systems.Current.Name);
            Assert.Equal(Math.PI / 6.0, systems.Current.Angle, 12);

            Run(session, "UCS", Enter);
            Assert.True(systems.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal("Tilted30", systems.Current.Name);

            Run(session, "UCS", "W", "UCS", "NA", "R", "tilted30");
            Assert.Equal("Tilted30", systems.Current.Name);
            Run(session, "UCS", "NA", "R", "Nothing", Enter);
            Assert.Contains("Cannot find UCS \"Nothing\".", session.History);

            Run(session, "UCS", "NA", "D", "T*");
            Assert.Equal("Deleted 1 UCS name.", session.History.Last());
            Assert.Empty(systems.Named);
            Assert.Null(systems.Current.Name);
            Assert.Equal(Math.PI / 6.0, systems.Current.Angle, 12);

            for (int i = 0; i < 12; i++)
            {
                Run(session, "UCS", "P");
            }

            Assert.Equal("No previous coordinate system saved.", session.History.Last());
            Assert.True(systems.Current.IsWorld);
        }

        [Fact]
        public void UcsObject_AlignsToALineFromTheEndNearerThePick_AndToACircleThroughThePick()
        {
            CadDocument document = Plan();
            CadCommandSession session = Session(document);

            // The line A2 from (0, 0) to (0, 50), picked near its top: the origin at the top, the X axis down the line.
            Run(session, "UCS", "OB", P(0, 45));
            Near(new GeoPoint3(0, 50, 0), document.Ucs.Current.Origin);
            Assert.Equal(-Math.PI / 2.0, document.Ucs.Current.Angle, 12);

            // The circle A3 of radius 10 about (200, 0), picked at its top.
            Run(session, "UCS", "OB", P(200, 10));
            Near(new GeoPoint3(200, 0, 0), document.Ucs.Current.Origin);
            Assert.Equal(Math.PI / 2.0, document.Ucs.Current.Angle, 12);

            // The arc A4 of radius 20 about (300, 0) from 0 to 90 degrees, picked near its end at 90.
            Run(session, "UCS", "OB", P(301, 20));
            Assert.Equal(Math.PI / 2.0, document.Ucs.Current.Angle, 12);
        }

        [Fact]
        public void ALinearDimensionInAUcsTurned30Degrees_IsARotatedDimensionOf30Degrees()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            CadUcs ucs = document.Ucs.Current;
            Run(session, "DIMLINEAR", ucs.ToWorld(P(0, 0)), ucs.ToWorld(P(100, 20)), ucs.ToWorld(P(50, 60)));

            DxfRotatedDimension dimension = All<DxfRotatedDimension>(document.ModelSpace).Single();
            Assert.Equal(Math.PI / 6.0, dimension.Rotation, 9);
            Assert.Contains(session.History, l => l.StartsWith("Dimension text = 100", StringComparison.Ordinal));
        }

        [Fact]
        public void TextAndARectangle_TakeTheTurnOfTheUcs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Run(session, "TEXT", "0,0", "2.5", "0", "ABC", Enter);
            Run(session, "RECTANG", "0,0", "100,50");

            Assert.Equal(Math.PI / 6.0, All<DxfDBText>(document.ModelSpace).Single().Rotation, 9);
            DxfPolyline rectangle = All<DxfPolyline>(document.ModelSpace).Single();
            Near(document.Ucs.Current.ToWorld(P(100, 0)), rectangle.GetPoint2dAt(1));
            Near(document.Ucs.Current.ToWorld(P(100, 50)), rectangle.GetPoint2dAt(2));
        }

        [Fact]
        public void UndoOfACommandDrawnInAUcs_LeavesTheUcsAsItWas()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Assert.True(document.CanUndo);
            Assert.True(document.IsModified);

            Run(session, "LINE", "0,0", "@100<0", Enter);
            Near(new GeoPoint3(100 * Cos30, 50, 0), All<DxfLine>(document.ModelSpace).Single().EndPoint);
            Run(session, "U");

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Assert.Equal(Math.PI / 6.0, session.Ucs.Angle, 12);
        }

        [Fact]
        public void ARotatedUcs_UndoneByU_GivesTheWorldAndTheStackAsBefore()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);

            Run(session, "U");

            Assert.True(document.Ucs.Current.IsWorld);
            Assert.True(session.Ucs.IsWorld);
            Assert.False(document.CanUndo);
            Assert.True(document.IsModified);
            Run(session, "UCS", "P");
            Assert.Equal("No previous coordinate system saved.", session.History.Last());
        }

        [Fact]
        public void AUcsUndoneByU_IsPutBackWithItsStackByRedo()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30", "U");
            Assert.True(document.Ucs.Current.IsWorld);

            Run(session, "REDO");

            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Assert.True(document.IsModified);
            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal("No previous coordinate system saved.", session.History.Last());
        }

        [Fact]
        public void ThreePointThenWorldThenUndoRedoUndo_ThenPrevious_GivesTheWorldAsAutoCad2021Does()
        {
            // AutoCAD 2021 (accoreconsole, ucsprev probe3): 3point, W, U, REDO, U, UCS P gives World, and a second P finds none.
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "3", "0,0", "10,5", "0,10");
            double angle = Math.Atan2(5, 10);
            Assert.Equal(angle, document.Ucs.Current.Angle, 9);
            Run(session, "UCS", "W");
            Assert.True(document.Ucs.Current.IsWorld);

            Run(session, "U");
            Assert.Equal(angle, document.Ucs.Current.Angle, 9);
            Run(session, "REDO");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "U");
            Assert.Equal(angle, document.Ucs.Current.Angle, 9);

            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal("No previous coordinate system saved.", session.History.Last());
            Assert.True(document.Ucs.Current.IsWorld);
        }

        [Fact]
        public void AUcsChangedInARoutine_IsUndoneWithTheRoutine()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            session.Feed("(defun c:ghu () (command \"UCS\" \"Z\" \"30\") (princ))");
            Run(session, "GHU");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);

            Run(session, "U");

            Assert.True(document.Ucs.Current.IsWorld);
            Assert.False(document.CanUndo);
            Run(session, "REDO");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
        }

        [Fact]
        public void AUcsChangedBesideAnEditInOneGroup_IsUndoneAndRedoneWithTheEdit()
        {
            CadDocument document = Blank();
            document.BeginGroup("ROUTINE");
            document.Ucs.SetCurrent(CadUcs.InPlane(P(10, 20), Math.PI / 6.0));
            document.ApplyEdit("LINE", null, s =>
                s.Append(document.ModelSpace, new DxfLine { EndPoint = new GeoPoint3(5, 5, 0) })
            );
            document.EndGroup();
            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);

            Assert.True(document.Undo());

            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Ucs.Current.IsWorld);
            Assert.False(document.Ucs.Previous());

            Assert.True(document.Redo());

            Assert.Single(All<DxfLine>(document.ModelSpace));
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Assert.True(document.Ucs.Previous());
            Assert.True(document.Ucs.Current.IsWorld);
        }

        [Fact]
        public void AnEditUndoneOrRedoneAroundUcsChanges_LeavesTheUcsToTheStepsOfTheUcs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", "0,0", "10,0", Enter, "UCS", "Z", "30", "LINE", "0,0", "10,0", Enter);

            Run(session, "U");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "U");
            Assert.True(document.Ucs.Current.IsWorld);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "U");
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Ucs.Current.IsWorld);

            Run(session, "MREDO", "2");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Assert.Single(All<DxfLine>(document.ModelSpace));

            Run(session, "MREDO", "1");
            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
        }

        [Fact]
        public void TheSaveOfANamedUcs_UndoneByU_RemovesTheName()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30", "UCS", "NA", "S", "Slab");
            Assert.Equal("Slab", document.Ucs.Current.Name);
            Assert.Single(document.Ucs.Named);

            Run(session, "U");

            Assert.Empty(document.Ucs.Named);
            Assert.Null(document.Ucs.Current.Name);
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);

            Run(session, "REDO");

            Assert.Equal("Slab", document.Ucs.Current.Name);
            Assert.Single(document.Ucs.Named);
        }

        [Fact]
        public void TheDeleteOfANamedUcs_UndoneByU_GivesTheNameBack()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30", "UCS", "NA", "S", "Slab", "UCS", "NA", "D", "Slab");
            Assert.Empty(document.Ucs.Named);
            Assert.Null(document.Ucs.Current.Name);

            Run(session, "U");

            Assert.Equal("Slab", Assert.Single(document.Ucs.Named).Name);
            Assert.Equal("Slab", document.Ucs.Current.Name);
        }

        [Fact]
        public void ADrawingSavedAfterAUcsAndItsNameAreUndone_HasTheDrawingsOwnSystem()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30", "UCS", "NA", "S", "Slab", "U", "U");

            DxfDatabase saved = Saved(document);

            Assert.Null(saved.Ucsname);
            Near(new GeoPoint3(1, 0, 0), GeoPoint3.Origin + saved.Ucsxdir);
            Assert.Empty(saved.UcsTable);
        }

        [Fact]
        public void ANamedUcs_IsSavedAsAutoCadWritesIt_AndReadBack()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string path = Path.Combine(folder, "slab.dxf");
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "UCS", "100,50", Enter, "UCS", "Z", "30", "UCS", "NA", "S", "Slab");
                document.SaveAs(path);
                Assert.False(document.IsModified);

                string text = string.Join("\n", File.ReadAllLines(path).Select(l => l.Trim()));
                Assert.Contains(
                    "AcDbSymbolTableRecord\n100\nAcDbUCSTableRecord\n2\nSlab\n70\n0\n10\n100\n20\n50\n30\n0\n11\n0.866025403784",
                    text,
                    StringComparison.Ordinal
                );
                Assert.Contains("\n79\n0\n146\n0\n0\n", text, StringComparison.Ordinal);
                Assert.Contains("$UCSNAME\n2\nSlab\n", text, StringComparison.Ordinal);

                DxfDatabase saved = DxfDatabase.Open(path);
                Assert.Equal("Slab", saved.Ucsname);
                Near(new GeoPoint3(100, 50, 0), saved.Ucsorg);
                Near(new GeoPoint3(Cos30, 0.5, 0), GeoPoint3.Origin + saved.UcsTable["Slab"].XAxis);
                Near(new GeoPoint3(-0.5, Cos30, 0), GeoPoint3.Origin + saved.Ucsydir);

                CadDocument again = CadDocument.Open(path);
                Assert.Equal("Slab", again.Ucs.Current.Name);
                Assert.Equal(Math.PI / 6.0, again.Ucs.Current.Angle, 12);
                Assert.Single(again.Ucs.Named);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void ModelSpaceAndPaperSpace_EachHaveTheirOwnUcs()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            document.CurrentSpace = document.Spaces[1];
            Run(session, "UCS", "Z", "45");
            Assert.Equal(Math.PI / 4.0, document.Ucs.Paper.Angle, 12);
            Assert.True(document.Ucs.Model.IsWorld);

            document.CurrentSpace = document.ModelSpace;
            Assert.True(session.Ucs.IsWorld);
            Run(session, "UCS", "Z", "-30");
            DxfDatabase saved = Saved(document);

            Near(new GeoPoint3(Math.Cos(Math.PI / 4.0), Math.Sin(Math.PI / 4.0), 0), GeoPoint3.Origin + saved.Pucsxdir);
            Near(new GeoPoint3(Cos30, -0.5, 0), GeoPoint3.Origin + saved.Ucsxdir);
        }

        [Fact]
        public void AUcsOfTheFileOutOfThePlan_IsListedAndKept_NotMadeCurrent()
        {
            var database = new DxfDatabase("AC1027");
            database.UcsTable.Add(
                new DxfUcsTableRecord
                {
                    Name = "Front",
                    XAxis = GeoVector3.XAxis,
                    YAxis = GeoVector3.ZAxis,
                }
            );
            database.Ucs = new GeoCoordinateSystem3(GeoPoint3.Origin, GeoVector3.XAxis, GeoVector3.ZAxis);
            database.Ucsname = "Front";
            string before = database.ToText();
            CadDocument document = CadDocument.From(database, "front.dxf");
            CadCommandSession session = Session(document);

            Assert.False(document.Ucs.Current.IsPlanar);
            Assert.True(session.Ucs.IsWorld);

            Run(session, "UCS", "NA", "R", "Front");
            Assert.Contains("not parallel to the view", session.History.Last(), StringComparison.Ordinal);
            Run(session, "UCS", "?", Enter);
            Assert.Contains(session.History, l => l.StartsWith("\"Front\"  (not parallel", StringComparison.Ordinal));
            Assert.False(document.IsModified);

            DxfDatabase saved = Saved(document);
            Assert.Equal(before, document.Database.ToText());
            Assert.Equal("Front", saved.Ucsname);
        }

        /// <summary>A metric drawing with the block DOOR (a sill 900 long) placed once, for the tests of the Block Editor.</summary>
        private static CadDocument DoorDrawing()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var door = new DxfBlockTableRecord { Name = "DOOR", Origin = GeoPoint3.Origin };
            database.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            database.ModelSpace.AppendEntity(new DxfBlockReference(GeoPoint3.Origin, door));
            return CadDocument.From(database, "door.dxf");
        }

        /// <summary>The door drawing with the UCS "Front" turned 30 degrees at (100, 50) current, and the Block Editor open on DOOR.</summary>
        private static CadCommandSession InTheEditorFrom(out CadDocument document)
        {
            document = DoorDrawing();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "100,50", Enter, "UCS", "Z", "30", "UCS", "NA", "S", "Front");
            Assert.Equal("Front", document.Ucs.Current.Name);
            Run(session, "-BEDIT", "DOOR");
            Assert.NotNull(document.BlockEditor);
            return session;
        }

        private static void AssertFront(CadDocument document, CadCommandSession session)
        {
            Assert.Null(document.Ucs.Current.Name);
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Near(P(100, 50), P(document.Ucs.Current.Origin.X, document.Ucs.Current.Origin.Y));
            Assert.Equal(Math.PI / 6.0, session.Ucs.Angle, 12);
        }

        [Fact]
        public void TheBlockEditor_OpensInTheWorldUcs_WhateverTheUcsWas()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);

            Assert.True(document.Ucs.Current.IsWorld);
            Assert.True(session.Ucs.IsWorld);
        }

        [Theory]
        [InlineData("UCS", "** UCS command not allowed in block editor. **")]
        [InlineData("UCSMAN", "** UCSMAN command not allowed in block editor. **")]
        [InlineData("DDUCS", "** UCSMAN command not allowed in block editor. **")]
        public void UcsAndUcsmanInTheBlockEditor_AreRefused_AndChangeNothing(string command, string refusal)
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);
            int steps = document.UndoPosition;

            Run(session, command);

            Assert.Equal(refusal, session.History.Last());
            Assert.False(session.IsRunning);
            Assert.True(document.Ucs.Current.IsWorld);
            Assert.Equal(steps, document.UndoPosition);
        }

        [Fact]
        public void UcsTypedInALispCommandInTheBlockEditor_IsRefusedToo()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);

            Run(session, "(command \"_.UCS\" \"Z\" \"45\")");

            Assert.Contains("** UCS command not allowed in block editor. **", session.History);
            Assert.True(document.Ucs.Current.IsWorld);
        }

        [Fact]
        public void BcloseDiscard_PutsTheUcsBackUnnamed()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);
            Run(session, "LINE", P(0, 0), P(0, 2100), Enter, "BCLOSE", "D");

            Assert.Null(document.BlockEditor);
            AssertFront(document, session);
        }

        [Fact]
        public void BcloseSave_PutsTheUcsBackUnnamed()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);
            Run(session, "LINE", P(0, 0), P(0, 2100), Enter, "BCLOSE", "S");

            Assert.Null(document.BlockEditor);
            AssertFront(document, session);
        }

        [Fact]
        public void BcloseWithNoEdit_PutsTheUcsBackUnnamed()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);
            Run(session, "BCLOSE");

            Assert.Null(document.BlockEditor);
            AssertFront(document, session);
        }

        [Fact]
        public void UcsPreviousAfterBclose_GivesWorld_ThenTheUcsBeforeBedit()
        {
            CadCommandSession session = InTheEditorFrom(out CadDocument document);
            Run(session, "LINE", P(0, 0), P(0, 2100), Enter, "BCLOSE", "D");

            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);

            Run(session, "UCS", "P");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Near(P(100, 50), P(document.Ucs.Current.Origin.X, document.Ucs.Current.Origin.Y));
        }

        [Fact]
        public void TheEarlierSystems_AreKeptAsTheyWereBeforeBedit_BelowTheTwoAddedByIt()
        {
            CadDocument document = DoorDrawing();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "10", "UCS", "Z", "20", "-BEDIT", "DOOR", "BCLOSE");

            // The stack was World, 10 degrees; BEDIT kept the 30 degrees one, BCLOSE the World.
            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Run(session, "UCS", "P");
            Assert.Equal(Math.PI / 18.0, document.Ucs.Current.Angle, 12);
            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
        }

        [Fact]
        public void ADiscardThatReplaysTheSystemsOfEarlierSteps_LeavesTheStackAsBedit()
        {
            // A drawing step after the systems were set: the discard replays settings, which must not touch the systems.
            CadDocument document = DoorDrawing();
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Run(session, "-BEDIT", "DOOR", "LINE", P(0, 0), P(0, 2100), Enter, "BCLOSE", "D");

            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal(Math.PI / 6.0, document.Ucs.Current.Angle, 12);
            Run(session, "UCS", "P");
            Assert.True(document.Ucs.Current.IsWorld);
            Run(session, "UCS", "P");
            Assert.Equal("No previous coordinate system saved.", session.History.Last());
        }

        [Fact]
        public void UcsIconVariable_ReadsAndSetsBits_RefusesOutOfRange_AndUndoesWithUcsIconCommand()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // AutoCAD 2021 default is 3 (bit 1 On, bit 2 Origin).
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("3", session.History.Last());

            // (setvar "UCSICON" 1), UCSICON OFF gives 0, U gives back 1, U gives back 3 (measured in accoreconsole).
            Run(session, "(setvar \"UCSICON\" 1)");
            Assert.Equal("1", session.History.Last());
            Assert.True(document.Ucs.IconOn);
            Assert.False(document.Ucs.IconAtOrigin);

            Run(session, "UCSICON", "OFF");
            Assert.False(document.Ucs.IconOn);
            Assert.False(document.Ucs.IconAtOrigin);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("0", session.History.Last());

            Run(session, "U");
            Assert.True(document.Ucs.IconOn);
            Assert.False(document.Ucs.IconAtOrigin);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("1", session.History.Last());

            Run(session, "U");
            Assert.True(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("3", session.History.Last());

            // Out-of-range values are rejected in AutoLISP as AutoCAD rejects (setvar "UCSICON" 4) and -1.
            Run(session, "(setvar \"UCSICON\" 4)");
            Assert.Contains("AutoCAD variable setting rejected: \"UCSICON\" 4", session.History.Last());
            Run(session, "(setvar \"UCSICON\" -1)");
            Assert.Contains("AutoCAD variable setting rejected: \"UCSICON\" -1", session.History.Last());

            // SETVAR prompts with AutoCAD's range refusal, sets bit 2 alone (2), UCSICON ON makes 3, and U undoes each.
            Run(session, "SETVAR", "UCSICON", "4", "2");
            Assert.Contains("Requires an integer between 0 and 3.", session.History);
            Assert.False(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);

            Run(session, "UCSICON", "ON");
            Assert.True(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);

            Run(session, "U");
            Assert.False(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);

            Run(session, "U");
            Assert.True(document.Ucs.IconOn);
            Assert.True(document.Ucs.IconAtOrigin);
        }

        [Theory]
        [InlineData(".dxf", false, false, 0)]
        [InlineData(".dxf", true, false, 1)]
        [InlineData(".dxf", false, true, 2)]
        [InlineData(".dxf", true, true, 3)]
        [InlineData(".dwg", false, false, 0)]
        [InlineData(".dwg", true, false, 1)]
        [InlineData(".dwg", false, true, 2)]
        [InlineData(".dwg", true, true, 3)]
        public void UcsIcon_SavedToDxfAndDwg_ReopensWithTheSameState(
            string extension,
            bool on,
            bool atOrigin,
            int expectedBits
        )
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "UCSICON", on ? "ON" : "OFF");
                Run(session, "UCSICON", atOrigin ? "OR" : "N");

                string path = Path.Combine(folder, "icon" + extension);
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                Assert.Equal(on, reopened.Ucs.IconOn);
                Assert.Equal(atOrigin, reopened.Ucs.IconAtOrigin);
                Assert.False(reopened.IsModified);

                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal(
                    expectedBits.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    reopenedSession.History.Last()
                );

                // Undoing back to default 3 and saving again writes 3 back to *Active VPORT.
                if (expectedBits != 3)
                {
                    Run(session, "U");

                    // The icon off needs the step of the first command taken back too: that of the second, at the origin, changed nothing
                    // (a step of no edits: AutoCAD 2021 makes one of every command), or was the first command off as well.
                    if (!on)
                    {
                        Run(session, "U");
                    }
                    document.SaveAs(path);
                    CadDocument afterUndo = CadDocument.Open(path);
                    Assert.True(afterUndo.Ucs.IconOn);
                    Assert.True(afterUndo.Ucs.IconAtOrigin);
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void DrawingWithActiveVportGroup74Zero_OpensWithUcsIconOff(string extension)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                // AutoCAD 2021 writes group 74 = 0 in the *Active VPORT when UCSICON is 0 (OFF, Noorigin).
                var db = new DxfDatabase("AC1032");
                DxfViewportTableRecord active = db.ViewportTable["*Active"];
                active.IconEnabled = false;
                active.IconAtOrigin = false;

                string path = Path.Combine(folder, "acad-icon0" + extension);

                if (extension == ".dwg")
                {
                    GeometryHelper.Dwg.DwgWriter.Write(db, path);
                }
                else
                {
                    File.WriteAllText(path, db.ToText());
                }

                CadDocument opened = CadDocument.Open(path);
                Assert.False(opened.Ucs.IconOn);
                Assert.False(opened.Ucs.IconAtOrigin);
                Assert.False(opened.IsModified);

                CadCommandSession session = Session(opened);
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("0", session.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void UcsIcon_OffOnLayout1_LeavesModelOn_AcrossDxfAndDwg(string extension)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Assert.True(document.Ucs.IconOn);
                Assert.True(document.Ucs.IconAtOrigin);

                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Assert.Equal("Layout1", document.CurrentSpace.Name);
                Assert.True(document.Ucs.IconOn);
                Assert.False(document.Ucs.IconAtOrigin);

                Run(session, "UCSICON", "OFF");
                Assert.False(document.Ucs.IconOn);
                Assert.False(document.Ucs.IconAtOrigin);

                // Model space keeps its own UCSICON unchanged.
                Run(session, "(setvar \"CTAB\" \"Model\")");
                Assert.True(document.Ucs.IconOn);
                Assert.True(document.Ucs.IconAtOrigin);

                string path = Path.Combine(folder, "layout-off" + extension);
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                Assert.False(reopened.IsModified);
                Assert.True(reopened.Ucs.IconOn);
                Assert.True(reopened.Ucs.IconAtOrigin);

                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"Layout1\")");
                Assert.False(reopened.Ucs.IconOn);
                Assert.False(reopened.Ucs.IconAtOrigin);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", reopenedSession.History.Last());

                DxfViewportTableRecord active = reopened.Database.ViewportTable["*Active"];
                Assert.True(active.IconEnabled);
                Assert.True(active.IconAtOrigin);

                DxfViewport sheet = reopened
                    .CurrentSpace.Layout.GetViewports()
                    .Single(v => !v.IsErased && v.Number == 1);
                Assert.False(sheet.UcsIconVisible);
                Assert.False(sheet.UcsIconAtOrigin);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void UcsIcon_OffInModel_LeavesLayout1On_AcrossDxfAndDwg(string extension)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "(setvar \"UCSICON\" 0)");
                Assert.False(document.Ucs.IconOn);
                Assert.False(document.Ucs.IconAtOrigin);

                // Layout1 keeps its own UCSICON (1 by default) and can be set independently (e.g. 3).
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Assert.True(document.Ucs.IconOn);
                Assert.False(document.Ucs.IconAtOrigin);

                Run(session, "UCSICON", "OR");
                Assert.True(document.Ucs.IconOn);
                Assert.True(document.Ucs.IconAtOrigin);

                string path = Path.Combine(folder, "model-off" + extension);
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                Assert.False(reopened.IsModified);
                Assert.Equal("Layout1", reopened.CurrentSpace.Name);
                Assert.True(reopened.Ucs.IconOn);
                Assert.True(reopened.Ucs.IconAtOrigin);

                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"Model\")");
                Assert.False(reopened.Ucs.IconOn);
                Assert.False(reopened.Ucs.IconAtOrigin);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", reopenedSession.History.Last());

                // Undoing Layout1's OR change after save restores 1 on Layout1 while keeping Model at 0.
                Run(session, "U");
                Assert.True(document.IsModified);
                Assert.True(document.Ucs.IconOn);
                Assert.False(document.Ucs.IconAtOrigin);

                document.SaveAs(path);
                CadDocument afterUndo = CadDocument.Open(path);
                Assert.Equal("Layout1", afterUndo.CurrentSpace.Name);
                Assert.True(afterUndo.Ucs.IconOn);
                Assert.False(afterUndo.Ucs.IconAtOrigin);

                CadCommandSession afterUndoSession = Session(afterUndo);
                Run(afterUndoSession, "(getvar \"UCSICON\")");
                Assert.Equal("1", afterUndoSession.History.Last());

                Run(afterUndoSession, "(setvar \"CTAB\" \"Model\")");
                Assert.False(afterUndo.Ucs.IconOn);
                Assert.False(afterUndo.Ucs.IconAtOrigin);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_SwitchingTabsAndRenamingLayout_KeepsEachSpacesIcon()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "LAYOUT", "New", "Layout2");

                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Run(session, "(setvar \"UCSICON\" 0)");

                Run(session, "(setvar \"CTAB\" \"Layout2\")");
                Run(session, "(setvar \"UCSICON\" 2)");

                CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
                CadSpace layout2 = document.Spaces.Single(s => s.Name == "Layout2");
                string Shows(CadSpace space, string label) =>
                    CadProperties
                        .Describe(document, space, Array.Empty<string>())
                        .Groups.Single(g => g.Title == "Misc")
                        .Rows.Single(r => r.Label == label)
                        .Value;

                Assert.Equal("Yes", Shows(document.ModelSpace, "UCS icon On"));
                Assert.Equal("Yes", Shows(document.ModelSpace, "UCS icon at origin"));
                Assert.Equal("No", Shows(layout1, "UCS icon On"));
                Assert.Equal("No", Shows(layout1, "UCS icon at origin"));
                Assert.Equal("No", Shows(layout2, "UCS icon On"));
                Assert.Equal("Yes", Shows(layout2, "UCS icon at origin"));

                Run(session, "LAYOUT", "Rename", "Layout1", "SheetA");

                string path = Path.Combine(folder, "renamed.dxf");
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "(setvar \"CTAB\" \"Model\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"SheetA\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"Layout2\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", reopenedSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void UcsIcon_OffInsideLayoutViewport_LeavesModelAndPaperOn_AcrossDxfAndDwg(string extension)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                // Reviewer's AutoCAD 2021 sequence: blank, REC 0,0 2000,1000, CTAB Layout1, MV 10,10 210,110,
                // MSPACE (3) -> UCSICON OFF (2), PSPACE (1), CTAB Model (3).
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "REC", P(0, 0), P(2000, 1000));
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Run(session, "MV", P(10, 10), P(210, 110));
                Run(session, "MSPACE");
                Assert.NotNull(document.ActiveViewport);

                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("3", session.History.Last());

                Run(session, "UCSICON", "OFF");
                Assert.False(document.Ucs.IconOn);
                Assert.True(document.Ucs.IconAtOrigin);
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("2", session.History.Last());

                // Properties palette reflects the active viewport's icon, not model space's.
                CadPropertyGroup misc = CadProperties
                    .Describe(document, document.CurrentSpace, Array.Empty<string>())
                    .Groups.Single(g => g.Title == "Misc");
                Assert.Equal("No", misc.Rows.Single(r => r.Label == "UCS icon On").Value);
                Assert.Equal("Yes", misc.Rows.Single(r => r.Label == "UCS icon at origin").Value);

                // Paper space of Layout1 stays 1, and Model tab stays 3.
                Run(session, "PSPACE");
                Assert.Null(document.ActiveViewport);
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("1", session.History.Last());

                Run(session, "(setvar \"CTAB\" \"Model\")");
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("3", session.History.Last());

                string path = Path.Combine(folder, "mspace-off" + extension);
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                Assert.False(reopened.IsModified);
                CadCommandSession reopenedSession = Session(reopened);

                // Model space's *Active VPORT group 74 is untouched (3).
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());
                DxfViewportTableRecord active = reopened.Database.ViewportTable["*Active"];
                Assert.True(active.IconEnabled);
                Assert.True(active.IconAtOrigin);

                // Layout1 paper space is 1; entering the floating viewport reads back 2.
                Run(reopenedSession, "(setvar \"CTAB\" \"Layout1\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("1", reopenedSession.History.Last());

                Run(reopenedSession, "MSPACE");
                Assert.NotNull(reopened.ActiveViewport);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", reopenedSession.History.Last());
                Assert.False(reopened.ActiveViewport.UcsIconVisible);
                Assert.True(reopened.ActiveViewport.UcsIconAtOrigin);

                // Undo/Redo inside the viewport flips its bits between 3 and 2 and updates Ucs.IsModified cleanly.
                Assert.False(reopened.Ucs.IsModified);
                Run(reopenedSession, "UCSICON", "ON");
                Assert.True(reopened.Ucs.IsModified);
                Assert.True(reopened.ActiveViewport.UcsIconVisible);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "U");
                Assert.False(reopened.Ucs.IsModified);
                Assert.False(reopened.ActiveViewport.UcsIconVisible);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", reopenedSession.History.Last());

                Run(reopenedSession, "REDO");
                Assert.True(reopened.Ucs.IsModified);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "U");
                Assert.False(reopened.Ucs.IsModified);
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", reopenedSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Theory]
        [InlineData(".dxf")]
        [InlineData(".dwg")]
        public void UcsIcon_OffOnLayout1_LayoutCopyCarriesZeroBeforeAndAfterSaveReopen(string extension)
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Run(session, "UCSICON", "OFF");
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("0", session.History.Last());

                Run(session, "LAYOUT", "Copy", "Layout1", "L1c");
                Run(session, "(setvar \"CTAB\" \"L1c\")");
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("0", session.History.Last());

                string path = Path.Combine(folder, "layout-copy" + extension);
                document.SaveAs(path);

                CadDocument reopened = CadDocument.Open(path);
                CadCommandSession reopenedSession = Session(reopened);
                Run(reopenedSession, "(setvar \"CTAB\" \"Model\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"Layout1\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", reopenedSession.History.Last());

                Run(reopenedSession, "(setvar \"CTAB\" \"L1c\")");
                Run(reopenedSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", reopenedSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_OffOnLayout1_LayoutSaveAsTemplateCarriesZero()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Run(session, "UCSICON", "OFF");
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("0", session.History.Last());

                string templatePath = Path.Combine(folder, "sheet-off.dwt");
                Run(session, "-LAYOUT", "SA", "Layout1", templatePath);
                Assert.True(File.Exists(templatePath));

                CadDocument template = CadDocument.Open(templatePath);
                CadCommandSession templateSession = Session(template);
                Run(templateSession, "(setvar \"CTAB\" \"Layout1\")");
                Run(templateSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", templateSession.History.Last());

                // Importing that template layout via LAYOUT Template also preserves UCSICON 0.
                CadDocument target = Blank();
                CadCommandSession targetSession = Session(target);
                Run(targetSession, "-LAYOUT", "T", templatePath, "Layout1");
                CadSpace imported = target.Spaces.Single(s =>
                    !s.IsModel && !string.Equals(s.Name, "Layout1", StringComparison.OrdinalIgnoreCase)
                );
                Run(targetSession, "(setvar \"CTAB\" \"" + imported.Name + "\")");
                Run(targetSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", targetSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        /// <summary>
        /// A drawing whose Layout1 already carries a configured sheet at load with no paper-space viewport 1, so
        /// switching CTAB to Layout1 leaves it without viewport 1 until UCSICON or MVIEW creates it.
        /// </summary>
        private static CadDocument ConfiguredWithoutViewport1()
        {
            var database = new DxfDatabase("AC1027");
            CadTemplate.UseMillimetreSheet(database);
            return CadDocument.From(database, "configured-no-vp1.dxf");
        }

        [Fact]
        public void UcsIcon_OffOnUninitializedLayout_AddsViewport1InsideUndoStepAndNotifiesDisplay()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            Assert.Empty(layout1.Layout.GetViewports());

            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Assert.Empty(layout1.Layout.GetViewports());

            CadDocumentChangedEventArgs lastChange = null;
            document.Changed += (_, e) => lastChange = e;

            Run(session, "UCSICON", "OFF");
            DxfViewport sheet = Assert.Single(layout1.Layout.GetViewports());
            Assert.Equal(1, sheet.Number);
            Assert.False(sheet.UcsIconVisible);
            Assert.False(sheet.UcsIconAtOrigin);
            Assert.NotNull(lastChange);
            Assert.Equal(CadChangeKind.Edit, lastChange.Kind);
            Assert.Contains(sheet.Handle, lastChange.Handles);
            Assert.Contains(layout1, lastChange.Spaces);
            Assert.Contains(lastChange.Records, r => r.Kind == CadEditRecordKind.Added && r.Handle == sheet.Handle);
            Assert.True(document.Ucs.IsModified);

            // U removes viewport 1 from the layout and tells the display.
            lastChange = null;
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            Assert.NotNull(lastChange);
            Assert.Equal(CadChangeKind.Undo, lastChange.Kind);
            Assert.Contains(layout1, lastChange.Spaces);
            Assert.False(document.Ucs.IsModified);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("1", session.History.Last());

            // REDO restores viewport 1 with bits 0.
            lastChange = null;
            Run(session, "REDO");
            DxfViewport restored = Assert.Single(layout1.Layout.GetViewports());
            Assert.Equal(1, restored.Number);
            Assert.False(restored.UcsIconVisible);
            Assert.False(restored.UcsIconAtOrigin);
            Assert.NotNull(lastChange);
            Assert.Equal(CadChangeKind.Redo, lastChange.Kind);
            Assert.Contains(layout1, lastChange.Spaces);
            Assert.True(document.Ucs.IsModified);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("0", session.History.Last());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void UcsIcon_SetvarOnUninitializedLayout_AddsViewport1InsideUndoStepAndNotifiesDisplay(bool viaLisp)
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Assert.Empty(layout1.Layout.GetViewports());

            CadDocumentChangedEventArgs lastChange = null;
            document.Changed += (_, e) => lastChange = e;

            if (viaLisp)
            {
                Run(session, "(setvar \"UCSICON\" 0)");
            }
            else
            {
                Run(session, "SETVAR", "UCSICON", "0");
            }

            DxfViewport sheet = Assert.Single(layout1.Layout.GetViewports());
            Assert.Equal(1, sheet.Number);
            Assert.False(sheet.UcsIconVisible);
            Assert.NotNull(lastChange);
            Assert.Contains(sheet.Handle, lastChange.Handles);
            Assert.Contains(layout1, lastChange.Spaces);
            Assert.Contains(lastChange.Records, r => r.Kind == CadEditRecordKind.Added && r.Handle == sheet.Handle);

            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            Assert.False(document.Ucs.IsModified);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("1", session.History.Last());

            Run(session, "REDO");
            DxfViewport restored = Assert.Single(layout1.Layout.GetViewports());
            Assert.Equal(1, restored.Number);
            Assert.False(restored.UcsIconVisible);
            Assert.True(document.Ucs.IsModified);
        }

        [Fact]
        public void UcsIcon_InGroupOnUninitializedLayout_SecondChangeAndUndo_RemovesViewport1()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Assert.Empty(layout1.Layout.GetViewports());

            document.BeginGroup("ICONBATCH");
            document.Ucs.ChangeIconOn(false);
            document.Ucs.ChangeIconAtOrigin(true);
            document.EndGroup();

            DxfViewport sheet = Assert.Single(layout1.Layout.GetViewports());
            Assert.False(sheet.UcsIconVisible);
            Assert.True(sheet.UcsIconAtOrigin);

            // Undoing the group must remove viewport 1 rather than recreating it during MoveUcs replay.
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            Assert.False(document.Ucs.IsModified);
            Run(session, "(getvar \"UCSICON\")");
            Assert.Equal("1", session.History.Last());

            Run(session, "REDO");
            DxfViewport restored = Assert.Single(layout1.Layout.GetViewports());
            Assert.False(restored.UcsIconVisible);
            Assert.True(restored.UcsIconAtOrigin);
            Assert.True(document.Ucs.IsModified);
        }

        [Fact]
        public void UcsIcon_IsModified_TracksInitializedUninitializedAndSavedPastUndo()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = Blank();
                CadCommandSession session = Session(document);
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                Assert.False(document.Ucs.IsModified);

                // Uninitialized layout modified to 0, then saved, then undone past save.
                Run(session, "UCSICON", "OFF");
                Assert.True(document.Ucs.IsModified);

                string path = Path.Combine(folder, "icon-saved.dxf");
                document.SaveAs(path);
                Assert.False(document.Ucs.IsModified);
                Assert.False(document.IsModified);

                // Undo past save removes viewport 1 (bits back to default 1 != saved 0).
                Run(session, "U");
                Assert.True(document.Ucs.IsModified);
                Assert.True(document.IsModified);

                // Redo back to saved state clears Ucs.IsModified while document.IsModified stays true (AutoCAD DBMOD).
                Run(session, "REDO");
                Assert.False(document.Ucs.IsModified);
                Assert.True(document.IsModified);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_IsModified_WithNoHandleIndex_TracksChangesWithoutBuildingIndex()
        {
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                CadDocument document = ConfiguredWithoutViewport1();
                CadCommandSession session = Session(document);
                Run(session, "(setvar \"CTAB\" \"Layout1\")");
                // Add a floating viewport (which also initializes viewport 1) and save.
                Run(session, "MVIEW", P(10, 10), P(100, 100));
                CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
                DxfViewport sheet = layout1.Layout.GetViewports().Single(v => v.Number == 1);
                DxfViewport floating = layout1.Layout.GetViewports().Single(v => v.Number > 1);
                string sheetHandle = sheet.Handle;
                string floatingHandle = floating.Handle;

                // Change viewport 1 to OFF, save, and drop the handle index.
                Run(session, "UCSICON", "OFF");
                string path = Path.Combine(folder, "no-index.dxf");
                document.SaveAs(path);
                document.InvalidateHandles();
                Assert.False(document.TryPeekKept(sheetHandle, out _));

                // Unchanged with no handle index: stays false without building the index.
                Assert.False(document.Ucs.IsModified);
                Assert.False(document.IsModified);
                Assert.False(document.TryPeekKept(sheetHandle, out _));

                // Modify floating viewport while in MSPACE, drop index, check IsModified.
                Run(session, "MSPACE");
                Run(session, "UCSICON", "OFF");
                document.InvalidateHandles();
                Assert.True(document.Ucs.IsModified);
                Assert.False(document.TryPeekKept(floatingHandle, out _));

                // Undo floating viewport change and MSPACE, drop index, back to unmodified at save point.
                Run(session, "U");
                Run(session, "U");
                Assert.Null(document.ActiveViewport);
                document.InvalidateHandles();
                Assert.False(document.Ucs.IsModified);
                Assert.False(document.TryPeekKept(floatingHandle, out _));

                // Erase floating viewport: Ucs.IsModified stays false (does not compare missing floating viewport to viewport 1).
                Run(session, "ERASE", new[] { floatingHandle }, Enter);
                Assert.Single(layout1.Layout.GetViewports());
                document.InvalidateHandles();
                Assert.False(document.Ucs.IsModified);
                Assert.False(document.TryPeekKept(sheetHandle, out _));

                // Undo erase, then undo past save (back to before UCSICON OFF on viewport 1): Ucs.IsModified is true without building index.
                Run(session, "U");
                Assert.Equal(2, layout1.Layout.GetViewports().Count);
                Run(session, "U");
                document.InvalidateHandles();
                Assert.True(document.Ucs.IsModified);
                Assert.False(document.TryPeekKept(sheetHandle, out _));

                // Undo MVIEW too (removes viewport 1 entirely, past save): fallback to layout default 1 != saved 0 without building index.
                Run(session, "U");
                Assert.Empty(layout1.Layout.GetViewports());
                document.InvalidateHandles();
                Assert.True(document.Ucs.IsModified);
                Assert.False(document.TryPeekKept(sheetHandle, out _));

                // Also verify a fresh uninitialized layout: UCSICON OFF and U both work with no handle index.
                CadDocument fresh = ConfiguredWithoutViewport1();
                CadCommandSession freshSession = Session(fresh);
                Run(freshSession, "(setvar \"CTAB\" \"Layout1\")");
                Assert.False(fresh.Ucs.IsModified);
                Run(freshSession, "UCSICON", "OFF");
                CadSpace freshLayout1 = fresh.Spaces.Single(s => s.Name == "Layout1");
                string addedSheetHandle = Assert.Single(freshLayout1.Layout.GetViewports()).Handle;
                fresh.InvalidateHandles();
                Assert.True(fresh.Ucs.IsModified);
                Assert.False(fresh.TryPeekKept(addedSheetHandle, out _));

                Run(freshSession, "U");
                fresh.InvalidateHandles();
                Assert.False(fresh.Ucs.IsModified);
                Assert.False(fresh.TryPeekKept(addedSheetHandle, out _));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_ZeroOnTablesLessDxf_SavesAndReopensAsZeroInDxfAndDwg()
        {
            const string MinimalDxf =
                "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n10\n0.0\n20\n0.0\n11\n10.0\n21\n0.0\n0\nENDSEC\n0\nEOF\n";
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string sourcePath = Path.Combine(folder, "minimal.dxf");
                File.WriteAllText(sourcePath, MinimalDxf);

                CadDocument document = CadDocument.Open(sourcePath);
                CadCommandSession session = Session(document);
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("3", session.History.Last());

                Run(session, "(setvar \"UCSICON\" 0)");
                Assert.True(document.IsModified);
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("0", session.History.Last());

                string dxfPath = Path.Combine(folder, "saved.dxf");
                document.SaveAs(dxfPath);
                CadDocument reopenedDxf = CadDocument.Open(dxfPath);
                Assert.Single(reopenedDxf.Database.ModelSpace.OfType<DxfLine>());
                CadCommandSession dxfSession = Session(reopenedDxf);
                Run(dxfSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", dxfSession.History.Last());

                string dwgPath = Path.Combine(folder, "saved.dwg");
                document.SaveAs(dwgPath);
                CadDocument reopenedDwg = CadDocument.Open(dwgPath);
                Assert.Single(reopenedDwg.Database.ModelSpace.OfType<DxfLine>());
                CadCommandSession dwgSession = Session(reopenedDwg);
                Run(dwgSession, "(getvar \"UCSICON\")");
                Assert.Equal("0", dwgSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_OffOnTablesLessDxf_SavesAndReopensAsTwoInDxfAndDwg()
        {
            const string MinimalDxf =
                "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n10\n0.0\n20\n0.0\n11\n10.0\n21\n0.0\n0\nENDSEC\n0\nEOF\n";
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string sourcePath = Path.Combine(folder, "minimal.dxf");
                File.WriteAllText(sourcePath, MinimalDxf);

                CadDocument document = CadDocument.Open(sourcePath);
                CadCommandSession session = Session(document);
                Run(session, "UCSICON", "OFF");
                Run(session, "(getvar \"UCSICON\")");
                Assert.Equal("2", session.History.Last());

                string dxfPath = Path.Combine(folder, "saved-off.dxf");
                document.SaveAs(dxfPath);
                CadDocument reopenedDxf = CadDocument.Open(dxfPath);
                Assert.Single(reopenedDxf.Database.ModelSpace.OfType<DxfLine>());
                CadCommandSession dxfSession = Session(reopenedDxf);
                Run(dxfSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", dxfSession.History.Last());

                string dwgPath = Path.Combine(folder, "saved-off.dwg");
                document.SaveAs(dwgPath);
                CadDocument reopenedDwg = CadDocument.Open(dwgPath);
                Assert.Single(reopenedDwg.Database.ModelSpace.OfType<DxfLine>());
                CadCommandSession dwgSession = Session(reopenedDwg);
                Run(dwgSession, "(getvar \"UCSICON\")");
                Assert.Equal("2", dwgSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TablesLessDxf_Unmodified_SavesAsDwgAndReopensAtThree()
        {
            const string MinimalDxf =
                "0\nSECTION\n2\nENTITIES\n0\nLINE\n8\n0\n10\n0.0\n20\n0.0\n11\n10.0\n21\n0.0\n0\nENDSEC\n0\nEOF\n";
            string folder = Path.Combine(
                Path.GetTempPath(),
                "gk",
                "drawing",
                "ucs-tests",
                Guid.NewGuid().ToString("N")
            );
            Directory.CreateDirectory(folder);

            try
            {
                string sourcePath = Path.Combine(folder, "minimal.dxf");
                File.WriteAllText(sourcePath, MinimalDxf);

                CadDocument document = CadDocument.Open(sourcePath);
                string dwgPath = Path.Combine(folder, "unmodified.dwg");
                document.SaveAs(dwgPath);

                CadDocument reopenedDwg = CadDocument.Open(dwgPath);
                Assert.Single(reopenedDwg.Database.ModelSpace.OfType<DxfLine>());
                CadCommandSession dwgSession = Session(reopenedDwg);
                Run(dwgSession, "(getvar \"UCSICON\")");
                Assert.Equal("3", dwgSession.History.Last());
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void UcsIcon_IsModified_TracksDefaultLayoutSheetMadeAfterAFloatingViewportIsUndone()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);

            // Layout1 starts uninitialized (default bits 1); Layout2 starts initialized with sheet viewport 1.
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // LAYOUTCREATEVIEWPORT 1 gives a new layout a viewport of its own; this test adds its viewport itself, on an empty layout.
            Run(session, "LAYOUT", "New", "Layout2");
            Run(session, "(setvar \"CTAB\" \"Layout2\")");
            Run(session, "MVIEW", P(10, 10), P(100, 100));

            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            CadSpace layout2 = document.Spaces.Single(s => s.Name == "Layout2");
            Assert.Empty(layout1.Layout.GetViewports());
            string floatingHandle = layout2.Layout.GetViewports().Single(v => v.Number > 1).Handle;

            // Save with the floating viewport present on Layout2 and no sheet viewport on Layout1.
            Saved(document);
            Assert.False(document.Ucs.IsModified);

            // Undo past the save takes the floating viewport away. Its handle is not given again, as in AutoCAD 2021, so that
            // no name kept of it points at another object (HandleNeverGivenAgainTests).
            Run(session, "U");
            Assert.Single(layout2.Layout.GetViewports());

            // UCSICON OFF on uninitialized Layout1 creates viewport 1.
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Run(session, "UCSICON", "OFF");
            DxfViewport reusedSheet = Assert.Single(layout1.Layout.GetViewports());
            Assert.Equal(1, reusedSheet.Number);
            Assert.NotEqual(floatingHandle, reusedSheet.Handle);

            // With no handle index, IsModified must still see Layout1 changed (saved 1 -> now 0) without indexing.
            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(reusedSheet.Handle, out _));
            Assert.True(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(reusedSheet.Handle, out _));

            // With the handle index built, IsModified agrees.
            Assert.NotNull(document.FindEntity(reusedSheet.Handle));
            Assert.True(document.Ucs.IsModified);

            // Undoing UCSICON OFF on Layout1 returns Layout1 to default 1 (matches save), index-free.
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            document.InvalidateHandles();
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(reusedSheet.Handle, out _));
        }

        private static CadDocument BlankWithExtraUninitializedLayout(string name = "Sheet2")
        {
            var database = new DxfDatabase("AC1027");
            CadTemplate.UseMillimetreSheet(database);
            var extra = new DxfLayout { LayoutName = name };
            extra.AddToLayoutDictionary(database, null);
            return CadDocument.From(database, "two-layouts.dxf");
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UcsIcon_IsModified_KeepsSavedSheetBitsWhenAnotherLayoutIsGivenASheetAfterItIsUndone(
            bool undoOnSecondLayout
        )
        {
            CadDocument document = BlankWithExtraUninitializedLayout();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            CadSpace sheet2 = document.Spaces.Single(s => s.Name == "Sheet2");
            Assert.Empty(layout1.Layout.GetViewports());
            Assert.Empty(sheet2.Layout.GetViewports());

            // Save with Layout1's sheet viewport at bits 0 and Sheet2 uninitialized (default 1).
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Run(session, "UCSICON", "OFF");
            string savedSheetHandle = Assert.Single(layout1.Layout.GetViewports()).Handle;
            Saved(document);
            Assert.False(document.Ucs.IsModified);

            // Undo past the save frees Layout1's sheet handle; Layout1 returns to default 1 (!= saved 0).
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());

            // Sheet2 is given its sheet, under a handle of its own, then returns to its own saved default 1.
            Run(session, "(setvar \"CTAB\" \"Sheet2\")");
            Run(session, "UCSICON", "OFF");
            DxfViewport reusedSheet = Assert.Single(sheet2.Layout.GetViewports());
            Assert.NotEqual(savedSheetHandle, reusedSheet.Handle);

            if (undoOnSecondLayout)
            {
                Run(session, "U");
                Assert.Empty(sheet2.Layout.GetViewports());
            }
            else
            {
                Run(session, "UCSICON", "ON");
            }

            // Layout1 is still at 1 (saved 0), so Ucs.IsModified must be true both without and with the handle index.
            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(savedSheetHandle, out _));
            Assert.True(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(savedSheetHandle, out _));

            document.FindEntity("1");
            Assert.True(document.TryPeekKept(savedSheetHandle, out _));
            Assert.True(document.Ucs.IsModified);
        }

        [Fact]
        public void UcsIcon_IsModified_IgnoresTheSheetOfACopiedLayoutWhenIndexBuilt()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            Saved(document);
            Assert.False(document.Ucs.IsModified);

            // Layout1 starts uninitialized (saved 1); switch to it before copying so two U steps undo both Copy and UCSICON.
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Run(session, "LAYOUT", "Copy", "Layout1", "C2");
            Run(session, "UCSICON", "OFF");
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            string undoneSheetHandle = Assert.Single(layout1.Layout.GetViewports()).Handle;
            Run(session, "U");
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            Assert.DoesNotContain(document.Spaces, s => s.Name == "C2");

            // A newly copied layout is given a sheet of its own and changes its UCSICON to 3.
            Run(session, "LAYOUT", "Copy", "Layout1", "C3");
            Run(session, "(setvar \"CTAB\" \"C3\")");
            Run(session, "UCSICON", "ORigin");
            CadSpace c3 = document.Spaces.Single(s => s.Name == "C3");
            DxfViewport c3Sheet = Assert.Single(c3.Layout.GetViewports());
            Assert.NotEqual(undoneSheetHandle, c3Sheet.Handle);

            // C3 did not exist at save and Layout1 is at its saved 1, so Ucs.IsModified is false with and without index.
            Assert.NotNull(document.FindEntity(c3Sheet.Handle));
            Assert.False(document.Ucs.IsModified);

            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(c3Sheet.Handle, out _));
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(c3Sheet.Handle, out _));
        }

        [Fact]
        public void UcsIcon_IsModified_IgnoresAViewportOfAnotherLayoutMadeAfterASavedOneIsUndoneWhenIndexBuilt()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Layout2 and Layout3 both start initialized; Layout2 gets a floating viewport (bits 3) before save.
            Run(session, "SETVAR", "LAYOUTCREATEVIEWPORT", "0"); // LAYOUTCREATEVIEWPORT 1 gives a new layout a viewport of its own; this test adds its viewport itself, on an empty layout.
            Run(session, "LAYOUT", "New", "Layout2");
            Run(session, "LAYOUT", "New", "Layout3");
            Run(session, "(setvar \"CTAB\" \"Layout2\")");
            Run(session, "MVIEW", P(10, 10), P(100, 100));
            CadSpace layout2 = document.Spaces.Single(s => s.Name == "Layout2");
            CadSpace layout3 = document.Spaces.Single(s => s.Name == "Layout3");
            string savedFloatingHandle = layout2.Layout.GetViewports().Single(v => v.Number > 1).Handle;
            Saved(document);
            Assert.False(document.Ucs.IsModified);

            // Undo past the save frees Layout2's floating viewport handle.
            Run(session, "U");
            Assert.Single(layout2.Layout.GetViewports());

            // Layout3 creates a new floating viewport and turns its UCSICON off.
            Run(session, "(setvar \"CTAB\" \"Layout3\")");
            Run(session, "MVIEW", P(10, 10), P(100, 100));
            DxfViewport reusedFloating = layout3.Layout.GetViewports().Single(v => v.Number > 1);
            Assert.NotEqual(savedFloatingHandle, reusedFloating.Handle);
            Run(session, "MSPACE");
            Run(session, "UCSICON", "OFF");
            Run(session, "PSPACE");

            // Layout3's floating viewport was not saved and Layout2's saved floating viewport is gone, so false on both paths.
            Assert.NotNull(document.FindEntity(reusedFloating.Handle));
            Assert.False(document.Ucs.IsModified);

            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(reusedFloating.Handle, out _));
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(reusedFloating.Handle, out _));
        }

        [Fact]
        public void UcsIcon_IsModified_ComparesSavedSheetBitsWhenAFloatingViewportIsMadeAfterTheSheetIsUndone()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UCSICON", "ORigin");
            DxfViewport savedSheet = Assert.Single(layout1.Layout.GetViewports());
            string savedSheetHandle = savedSheet.Handle;
            Assert.True(savedSheet.UcsIconVisible && savedSheet.UcsIconAtOrigin);
            Saved(document);
            Assert.False(document.Ucs.IsModified);
            Run(session, "U");
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());
            Run(session, "MVIEW", P(10, 10), P(100, 100));
            DxfViewport sheet = layout1.Layout.GetViewports().Single(v => v.Number == 1);
            DxfViewport floating = layout1.Layout.GetViewports().Single(v => v.Number > 1);
            Assert.NotEqual(savedSheetHandle, floating.Handle);
            Assert.True(sheet.UcsIconVisible && !sheet.UcsIconAtOrigin);
            Assert.True(floating.UcsIconVisible && floating.UcsIconAtOrigin);
            document.InvalidateHandles();
            Assert.True(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(floating.Handle, out _));
            Assert.NotNull(document.FindEntity(floating.Handle));
            Assert.True(document.Ucs.IsModified);
        }

        [Fact]
        public void UcsIcon_IsModified_IgnoresAFloatingViewportMadeOnTheLayoutAfterItsSheetIsUndone()
        {
            CadDocument document = ConfiguredWithoutViewport1();
            CadCommandSession session = Session(document);
            CadSpace layout1 = document.Spaces.Single(s => s.Name == "Layout1");
            Assert.Empty(layout1.Layout.GetViewports());

            // Touch Layout1's default sheet viewport after a line so its handle is second in the freed pair.
            Run(session, "(setvar \"CTAB\" \"Layout1\")");
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "UCSICON", "OFF");
            string undoneSheetHandle = Assert.Single(layout1.Layout.GetViewports()).Handle;

            // Undo both steps, then MVIEW on the same layout: sheet takes the first handle, floating takes the second.
            Run(session, "U");
            Run(session, "U");
            Assert.Empty(layout1.Layout.GetViewports());

            Run(session, "MVIEW", P(10, 10), P(100, 100));
            DxfViewport sheet = layout1.Layout.GetViewports().Single(v => v.Number == 1);
            DxfViewport floating = layout1.Layout.GetViewports().Single(v => v.Number > 1);
            Assert.NotEqual(undoneSheetHandle, floating.Handle);
            Assert.True(sheet.UcsIconVisible && !sheet.UcsIconAtOrigin);
            Assert.True(floating.UcsIconVisible && floating.UcsIconAtOrigin);

            // Layout1's sheet is still at its saved default 1 and the floating viewport was not saved: false on both paths.
            document.InvalidateHandles();
            Assert.False(document.TryPeekKept(floating.Handle, out _));
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(floating.Handle, out _));

            Assert.NotNull(document.FindEntity(floating.Handle));
            Assert.False(document.Ucs.IsModified);
        }

        [Fact]
        public void UcsIcon_IsModified_AgreesAcrossSeveralLayoutsIncludingRenamedAndCopied_WithAndWithoutHandleIndex()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            // Build several layouts with sheet and floating viewports, then rename one and copy two.
            Run(session, "LAYOUT", "New", "Layout2");
            Run(session, "LAYOUT", "New", "Layout3");

            foreach (string tab in new[] { "Layout1", "Layout2", "Layout3" })
            {
                Run(session, "(setvar \"CTAB\" \"" + tab + "\")");
                Run(session, "MVIEW", P(10, 10), P(100, 100));
            }

            Run(session, "LAYOUT", "Rename", "Layout2", "PlanSheet");
            Run(session, "LAYOUT", "Copy", "PlanSheet", "PlanCopy");
            Run(session, "LAYOUT", "Copy", "Layout1", "Layout1Copy");

            string[] layoutNames = { "Layout1", "PlanSheet", "Layout3", "PlanCopy", "Layout1Copy" };

            // FindSpace must resolve every sheet and floating viewport to the exact CadSpace owning its block.
            foreach (string name in layoutNames)
            {
                CadSpace space = document.Spaces.Single(s => s.Name == name);
                DxfViewport[] viewports = space.Layout.GetViewports().ToArray();
                Assert.True(viewports.Length >= 2, name + " should have both sheet and floating viewports.");

                foreach (DxfViewport vp in viewports)
                {
                    Assert.Same(space, document.FindSpace(vp.Handle));
                    Assert.Equal(space.Block.Handle, vp.OwnerHandle);
                }
            }

            Saved(document);
            Assert.False(document.Ucs.IsModified);

            // Both index-dropped and index-built paths report unmodified on the saved multi-layout drawing.
            document.InvalidateHandles();
            string sampleHandle = document
                .Spaces.Single(s => s.Name == "PlanCopy")
                .Layout.GetViewports()
                .First()
                .Handle;
            Assert.False(document.TryPeekKept(sampleHandle, out _));
            Assert.False(document.Ucs.IsModified);
            Assert.False(document.TryPeekKept(sampleHandle, out _));
            Assert.NotNull(document.FindEntity(sampleHandle));
            Assert.False(document.Ucs.IsModified);

            // Modifying either sheet or floating viewport UCSICON on each layout (original, renamed, copied) marks modified
            // and undoing restores unmodified on both index-dropped and index-built paths.
            foreach (string name in layoutNames)
            {
                Run(session, "(setvar \"CTAB\" \"" + name + "\")");

                // Sheet viewport.
                Run(session, "UCSICON", "OFF");
                document.InvalidateHandles();
                Assert.True(document.Ucs.IsModified, name + " sheet (index dropped)");
                Assert.False(document.TryPeekKept(sampleHandle, out _));
                Assert.NotNull(document.FindEntity(sampleHandle));
                Assert.True(document.Ucs.IsModified, name + " sheet (index built)");

                Run(session, "U");
                document.InvalidateHandles();
                Assert.False(document.Ucs.IsModified, name + " sheet undone (index dropped)");
                Assert.NotNull(document.FindEntity(sampleHandle));
                Assert.False(document.Ucs.IsModified, name + " sheet undone (index built)");

                // Floating viewport.
                Run(session, "MSPACE");
                Run(session, "UCSICON", "OFF");
                Run(session, "PSPACE");
                document.InvalidateHandles();
                Assert.True(document.Ucs.IsModified, name + " floating (index dropped)");
                Assert.NotNull(document.FindEntity(sampleHandle));
                Assert.True(document.Ucs.IsModified, name + " floating (index built)");

                Run(session, "U");
                Run(session, "U");
                Run(session, "U");
                document.InvalidateHandles();
                Assert.False(document.Ucs.IsModified, name + " floating undone (index dropped)");
                Assert.NotNull(document.FindEntity(sampleHandle));
                Assert.False(document.Ucs.IsModified, name + " floating undone (index built)");
            }

            // Undo/redo of a rename (triggering Rebind) keeps FindSpace and Ucs.IsModified consistent.
            Run(session, "LAYOUT", "Rename", "PlanSheet", "PlanRenamed");
            Run(session, "(setvar \"CTAB\" \"PlanRenamed\")");
            Run(session, "UCSICON", "OFF");
            Assert.NotNull(document.FindEntity(sampleHandle));
            Assert.True(document.Ucs.IsModified);
            Run(session, "U");
            Run(session, "U");
            Run(session, "U");
            Assert.NotNull(document.Spaces.Single(s => s.Name == "PlanSheet"));
            Assert.NotNull(document.FindEntity(sampleHandle));
            Assert.False(document.Ucs.IsModified);
        }
    }
}
