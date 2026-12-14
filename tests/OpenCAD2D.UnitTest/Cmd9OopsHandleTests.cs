using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// OOPS puts the objects back as AutoCAD 2021 does (accoreconsole, standard input): the same objects with their own
    /// handles, so that a group they were in, the dimension tied to them and everything that names the handle are tied to
    /// them again. A LINE 155 and a CIRCLE 156 in a group of two, one erased and OOPS: the group has two members again and the
    /// LINE is 155; BLOCK then OOPS gives 155 and 156 back; a dimension snapped to the ends of a line follows the line again
    /// after ERASE, OOPS and a MOVE.
    /// </summary>
    public class Cmd9OopsHandleTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tight)
        {
            Modes = CadSnapModes.Endpoint | CadSnapModes.Midpoint | CadSnapModes.Center | CadSnapModes.Quadrant,
        };

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static List<string> Handles(DxfGroup group) => group.GetAllEntityIds().Select(e => e.Handle).ToList();

        private static void AssertNoDuplicateHandles(CadDocument document)
        {
            List<string> records = HandlesOfRecords(document.Database.ToText());
            Assert.Equal(records.Count, records.Distinct(System.StringComparer.OrdinalIgnoreCase).Count());
        }

        // The value of the first group 5 of every record.
        private static List<string> HandlesOfRecords(string text)
        {
            string[] lines = text.Replace("\r\n", "\n").Split('\n');
            var found = new List<string>();
            bool seen = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                string code = lines[i].Trim();

                if (code == "0")
                {
                    seen = false;
                }
                else if (code == "5" && !seen)
                {
                    seen = true;
                    found.Add(lines[i + 1].Trim());
                }
            }

            return found;
        }

        [Fact]
        public void Oops_PutsTheEntityBackWithItsHandle_AsTheSameObject()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            DxfLine first = All<DxfLine>(document.ModelSpace)[0];
            string handle = first.Handle;

            Run(session, "ERASE", new[] { handle }, Enter);
            Assert.Null(document.FindEntity(handle));
            Run(session, "OOPS");

            Assert.Equal(2, All<DxfLine>(document.ModelSpace).Count);
            Assert.Same(first, document.FindEntity(handle));
            Assert.Equal(handle, first.Handle);
            Assert.False(first.IsErased);
            AssertNoDuplicateHandles(document);
            AssertReopens(document);
        }

        [Fact]
        public void Oops_PutsAMemberOfAGroupBackInThatGroup()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "CIRCLE", P(20, 0), "3");
            DxfLine line = Assert.Single(All<DxfLine>(document.ModelSpace));
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            var group = new DxfGroup("two", false);
            document.Database.GroupDictionary.SetAt("G1", group);
            group.Append(new DxfEntity[] { line, circle });
            string lineHandle = line.Handle;

            Run(session, "ERASE", new[] { lineHandle }, Enter);
            Assert.Equal(1, group.NumEntities);
            Run(session, "OOPS");

            Assert.Equal(2, group.NumEntities);
            Assert.Equal(new[] { lineHandle, circle.Handle }, Handles(group));
            Assert.Contains(group.Handle, line.GetPersistentReactorIds());
            AssertReopens(document);
        }

        [Fact]
        public void Oops_PutsADimensionsLineBack_AndTheDimensionFollowsItAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(100, 0), Enter);
            string line = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "DIMLINEAR");
            Snap(session, P(0.4, 0.3));
            Snap(session, P(99.6, -0.3));
            Run(session, P(50, 20));
            string handle = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace)).Handle;

            Run(session, "ERASE", new[] { line }, Enter);
            Run(session, "OOPS");
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 30));

            Assert.Equal(line, Assert.Single(All<DxfLine>(document.ModelSpace)).Handle);
            var dimension = Entity<DxfRotatedDimension>(document, handle);
            Assert.NotNull(dimension.DimAssoc);
            Assert.Contains(dimension.DimAssoc.Handle, Entity<DxfLine>(document, line).GetPersistentReactorIds());
            Assert.Equal(30.0, dimension.XLine1Point.Y, 6);
            Assert.Equal(30.0, dimension.XLine2Point.Y, 6);
            AssertReopens(document);
        }

        [Fact]
        public void Oops_PutsABoundaryBack_AndTheHatchItWasTiedToFollowsItAgain()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "RECTANG", P(0, 0), P(40, 30));
            string boundary = Assert.Single(All<DxfPolyline>(document.ModelSpace)).Handle;
            Run(session, "-HATCH", "P", "U", "0", "1", "N", "S", new[] { boundary }, Enter, Enter);
            DxfHatch hatch = Assert.Single(document.ModelSpace.Block.OfType<DxfHatch>());
            Assert.True(hatch.Associative);

            Run(session, "ERASE", new[] { boundary }, Enter);
            Assert.False(hatch.Associative);
            Run(session, "OOPS");

            Assert.True(hatch.Associative);
            Assert.Equal(boundary, Assert.Single(hatch.GetAssociatedObjectsAt(0)).Handle);
            Assert.Contains(hatch.Handle, Entity<DxfPolyline>(document, boundary).GetPersistentReactorIds());
            AssertReopens(document);
        }

        [Fact]
        public void Oops_AfterBlock_GivesBackTheSameObjectsWithTheirHandles()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            string[] both = All<DxfLine>(document.ModelSpace).Select(l => l.Handle).ToArray();

            Run(session, "-BLOCK", "B1", P(0, 0), both, Enter);
            Assert.Empty(document.ModelSpace.Block);
            Run(session, "OOPS");

            Assert.Equal(both, All<DxfLine>(document.ModelSpace).Select(l => l.Handle).OrderBy(h => h).ToArray());
            Assert.True(document.Database.BlockTable.Has("B1"));
            AssertNoDuplicateHandles(document);
        }

        [Fact]
        public void UndoAndRedoOfOops_TakeTheObjectsOutAndPutThemBackWithTheirHandles()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            string handle = Assert.Single(All<DxfLine>(document.ModelSpace)).Handle;
            Run(session, "ERASE", new[] { handle }, Enter);
            Run(session, "OOPS");
            Assert.Equal("OOPS", document.NextUndo.Name);

            Assert.True(document.Undo());
            Assert.Empty(All<DxfLine>(document.ModelSpace));
            Assert.True(document.Redo());

            Assert.Equal(handle, Assert.Single(All<DxfLine>(document.ModelSpace)).Handle);
            AssertNoDuplicateHandles(document);
        }

        [Fact]
        public void Oops_ThenSaveAndReopen_HasNoHandleTwice()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "LINE", P(0, 0), P(10, 0), Enter);
            Run(session, "LINE", P(0, 10), P(10, 10), Enter);
            string handle = All<DxfLine>(document.ModelSpace)[0].Handle;
            Run(session, "ERASE", new[] { handle }, Enter);
            Run(session, "OOPS");
            Run(session, "LINE", P(0, 20), P(10, 20), Enter);

            string text = document.Database.ToText();
            List<string> handles = HandlesOfRecords(text);
            Assert.Equal(handles.Count, handles.Distinct(System.StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(3, DxfDatabase.Parse(text).ModelSpace.OfType<DxfLine>().Count());
        }
    }
}
