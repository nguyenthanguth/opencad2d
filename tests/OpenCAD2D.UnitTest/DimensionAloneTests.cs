using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A dimension edited without its objects keeps its tie only to the points that still lie on them, as AutoCAD 2021 does
    /// (its DIMASSOC read after each command of a dimension of a line from (0, 0) to (100, 0)): moved, mirrored or aligned
    /// away it is untied, turned or scaled about its first point it stays tied there, and copied by BLOCK, INSERT and EXPLODE
    /// elsewhere it is untied. UNDO brings the tie back.
    /// </summary>
    public class DimensionAloneTests
    {
        public static TheoryData<string, CadDimAssociationState> Cases() =>
            new TheoryData<string, CadDimAssociationState>
            {
                { "MOVE", CadDimAssociationState.None },
                { "MOVE both", CadDimAssociationState.Full },
                { "MOVE nowhere", CadDimAssociationState.Full },
                { "ROTATE", CadDimAssociationState.Partial },
                { "SCALE", CadDimAssociationState.Partial },
                { "STRETCH", CadDimAssociationState.None },
                { "ALIGN", CadDimAssociationState.None },
                { "MIRROR erasing", CadDimAssociationState.Partial },
                { "MIRROR away erasing", CadDimAssociationState.None },
                { "MIRROR keeping", CadDimAssociationState.Full },
                { "CHPROP", CadDimAssociationState.Full },
                { "DRAWORDER", CadDimAssociationState.Full },
                { "BLOCK INSERT EXPLODE elsewhere", CadDimAssociationState.None },
            };

        /// <summary>The states of <see cref="CadDimAssociation.AssociativityState"/>, which a public test cannot name.</summary>
        public enum CadDimAssociationState
        {
            None,
            Partial,
            Full,
        }

        private static CadDimAssociationState StateOf(CadDocument document, string handle) =>
            (CadDimAssociationState)(int)CadDimAssociation.StateOf((DxfDimension)document.FindEntity(handle));

        [Theory]
        [MemberData(nameof(Cases))]
        public void ADimensionEditedAloneKeepsItsTieOnlyWhereItsPointsStayOnTheObjects(
            string command,
            CadDimAssociationState expected
        )
        {
            CadDocument document = TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            string line = handles[0];
            string dimension = handles[1];
            string[] alone = { dimension };
            Assert.Equal(CadDimAssociationState.Full, StateOf(document, dimension));

            switch (command)
            {
                case "MOVE":
                    Run(session, "MOVE", alone, Enter, P(0, 0), P(0, 50));
                    break;
                case "MOVE both":
                    Run(session, "MOVE", new[] { line, dimension }, Enter, P(0, 0), P(0, 50));
                    break;
                case "MOVE nowhere":
                    Run(session, "MOVE", alone, Enter, P(0, 0), P(0, 0));
                    break;
                case "ROTATE":
                    Run(session, "ROTATE", alone, Enter, P(0, 0), "30");
                    break;
                case "SCALE":
                    Run(session, "SCALE", alone, Enter, P(0, 0), "2");
                    break;
                case "STRETCH":
                    Run(session, "STRETCH", alone, Enter, P(0, 0), P(0, -50));
                    break;
                case "ALIGN":
                    Run(session, "ALIGN", alone, Enter, P(0, 0), P(0, 50), Enter);
                    break;
                case "MIRROR erasing":
                    Run(session, "MIRROR", alone, Enter, P(0, 0), P(0, 10), "Yes");
                    break;
                case "MIRROR away erasing":
                    Run(session, "MIRROR", alone, Enter, P(0, 100), P(100, 100), "Yes");
                    break;
                case "MIRROR keeping":
                    Run(session, "MIRROR", alone, Enter, P(0, 0), P(0, 10), "No");
                    break;
                case "CHPROP":
                    Run(session, "CHPROP", alone, Enter, "Color", "1", Enter);
                    break;
                case "DRAWORDER":
                    Run(session, "DRAWORDER", alone, Enter, "Back");
                    break;
                default:
                    Run(session, "-BLOCK", "BB", P(0, 0), alone, Enter);
                    Run(session, "-INSERT", "BB", P(400, 0), "1", "1", "0");
                    Run(
                        session,
                        "EXPLODE",
                        new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle },
                        Enter
                    );
                    dimension = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;
                    break;
            }

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            Assert.Equal(expected, StateOf(document, dimension));

            if (command.StartsWith("BLOCK"))
            {
                return;
            }

            Run(session, "UNDO", "1");
            Assert.Equal(CadDimAssociationState.Full, StateOf(document, handles[1]));
        }

        // A LEADER from the start of a line, at (0, 0), to (30, 40), tied there as AutoCAD 2021's QLEADER ties one.
        [Theory]
        [InlineData("MOVE", false)]
        [InlineData("MOVE both", true)]
        [InlineData("ROTATE about the arrow", true)]
        [InlineData("ROTATE about the tail", false)]
        [InlineData("SCALE about the arrow", true)]
        [InlineData("CHPROP", true)]
        public void ALeaderEditedAloneStaysTiedOnlyWithItsArrowOnItsObject(string command, bool tied)
        {
            var database = new DxfDatabase("AC1032");
            var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(line);
            var leader = new DxfLeader();
            leader.AppendVertex(line.StartPoint);
            leader.AppendVertex(new GeoPoint3(30, 40, 0));
            database.ModelSpace.AppendEntity(leader);
            var references = new List<DxfOsnapPointRef>
            {
                new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, line.Handle, 0, 0.0, line.StartPoint, null),
            };
            // The library ties a leader only for its own readers.
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { leader, references });
            CadDocument document = CadDocument.From(database, "leader.dxf");
            CadCommandSession session = Session(document);
            string[] alone = { leader.Handle };

            bool Tied() =>
                ((DxfLeader)document.FindEntity(alone[0])).ExtensionDictionary?.Contains("ACAD_DIMASSOC") == true;

            Assert.True(Tied());

            switch (command)
            {
                case "MOVE":
                    Run(session, "MOVE", alone, Enter, P(0, 0), P(0, 50));
                    break;
                case "MOVE both":
                    Run(session, "MOVE", new[] { line.Handle, leader.Handle }, Enter, P(0, 0), P(0, 50));
                    break;
                case "ROTATE about the arrow":
                    Run(session, "ROTATE", alone, Enter, P(0, 0), "30");
                    break;
                case "ROTATE about the tail":
                    Run(session, "ROTATE", alone, Enter, P(30, 40), "30");
                    break;
                case "SCALE about the arrow":
                    Run(session, "SCALE", alone, Enter, P(0, 0), "2");
                    break;
                default:
                    Run(session, "CHPROP", alone, Enter, "Color", "1", Enter);
                    break;
            }

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            Assert.Equal(tied, Tied());
            Run(session, "UNDO", "1");
            Assert.True(Tied());
        }

        // AutoCAD 2021 ties an exploded dimension again where its points lie on their objects (its DIMASSOC read after each):
        // exploded in place it keeps its tie to the line, blocked with its line it is tied to the line's copy.
        [Theory]
        [InlineData("dimension in place", CadDimAssociationState.Full, null)]
        [InlineData("line and dimension in place", CadDimAssociationState.Full, null)]
        [InlineData("line and dimension elsewhere", CadDimAssociationState.Full, null)]
        [InlineData("line and dimension scaled 2", CadDimAssociationState.Full, null)]
        [InlineData("inserted exploded", CadDimAssociationState.Full, null)]
        [InlineData("dimension elsewhere", CadDimAssociationState.None, "Dimension disassociated.")]
        [InlineData("line erased meanwhile", CadDimAssociationState.None, null)]
        [InlineData("dimension turned", CadDimAssociationState.Partial, "Dimension extension disassociated.")]
        public void AnExplodedDimensionIsTiedWhereItsPointsLie(
            string how,
            CadDimAssociationState expected,
            string notice
        )
        {
            CadDocument document = TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            bool withLine = how.StartsWith("line and", System.StringComparison.Ordinal);
            string[] taken = withLine ? handles : new[] { handles[1] };
            Run(session, "-BLOCK", "BB", P(0, 0), taken, Enter);

            if (how == "line erased meanwhile")
            {
                Run(session, "ERASE", new[] { handles[0] }, Enter);
            }

            GeoPoint2 at = how.EndsWith("elsewhere", System.StringComparison.Ordinal) ? P(0, 300) : P(0, 0);
            string factor = how.EndsWith("scaled 2", System.StringComparison.Ordinal) ? "2" : "1";
            string turn = how == "dimension turned" ? "90" : "0";

            if (how == "inserted exploded")
            {
                Run(session, "-INSERT", "*BB", at, factor, turn);
            }
            else
            {
                Run(session, "-INSERT", "BB", at, factor, factor, turn);
                Run(session, "EXPLODE", new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle }, Enter);
            }

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            string dimension = All<DxfRotatedDimension>(document.ModelSpace).Single().Handle;
            Assert.Equal(expected, StateOf(document, dimension));

            if (notice != null)
            {
                Assert.Contains(notice, session.History);
            }

            if (expected == CadDimAssociationState.Full)
            {
                // The tie is to the line there is: it moves the dimension's origins with it.
                string line = All<DxfLine>(document.ModelSpace).Single().Handle;
                var before = (DxfRotatedDimension)document.FindEntity(dimension);
                double y = before.XLine1Point.Y;
                Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 7));
                Assert.Equal(y + 7.0, ((DxfRotatedDimension)document.FindEntity(dimension)).XLine1Point.Y, 9);
            }
        }

        // Two dimensions of one block, turned about the first point of the line: each keeps the one point that stays on it,
        // the second not given its other point back by the tying of the first.
        [Fact]
        public void EachDimensionOfAnExplodedBlockKeepsItsOwnPoints()
        {
            CadDocument document = TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            Run(session, "COPY", handles, Enter, P(0, 0), P(0, 0), Enter);
            string[] dimensions = All<DxfRotatedDimension>(document.ModelSpace).Select(d => d.Handle).ToArray();
            Assert.Equal(2, dimensions.Length);
            Run(session, "-BLOCK", "BB", P(0, 0), dimensions, Enter);
            Run(session, "-INSERT", "BB", P(0, 0), "1", "1", "90");
            Run(session, "EXPLODE", new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle }, Enter);

            Assert.All(All<DxfRotatedDimension>(document.ModelSpace), d =>
                Assert.Equal(CadDimAssociationState.Partial, StateOf(document, d.Handle))
            );
        }

        [Fact]
        public void TwoReferencesOfOneBlockExplodedTogetherEachKeepTheirTie()
        {
            CadDocument document = TiedDimension(out string[] handles);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "BB", P(0, 0), handles, Enter);
            Run(session, "-INSERT", "BB", P(0, 0), "1", "1", "0");
            Run(session, "-INSERT", "BB", P(0, 300), "1", "1", "0");
            string[] inserts = All<DxfBlockReference>(document.ModelSpace).Select(i => i.Handle).ToArray();
            Run(session, "EXPLODE", inserts, Enter);

            List<DxfRotatedDimension> made = All<DxfRotatedDimension>(document.ModelSpace);
            Assert.Equal(2, made.Count);
            Assert.All(made, d => Assert.Equal(CadDimAssociationState.Full, StateOf(document, d.Handle)));
        }

        private static CadDocument TiedLeader(out string line, out string leader)
        {
            var database = new DxfDatabase("AC1032");
            var drawn = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
            database.ModelSpace.AppendEntity(drawn);
            var made = new DxfLeader();
            made.AppendVertex(drawn.StartPoint);
            made.AppendVertex(new GeoPoint3(30, 40, 0));
            database.ModelSpace.AppendEntity(made);
            var references = new List<DxfOsnapPointRef>
            {
                new DxfOsnapPointRef(0, DxfOsnapType.StartPoint, drawn.Handle, 0, 0.0, drawn.StartPoint, null),
            };
            // The library ties a leader only for its own readers.
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { made, references });
            line = drawn.Handle;
            leader = made.Handle;
            return CadDocument.From(database, "leader.dxf");
        }

        private static bool IsTied(CadDocument document, string leader) =>
            ((DxfLeader)document.FindEntity(leader)).ExtensionDictionary?.Contains("ACAD_DIMASSOC") == true;

        // AutoCAD 2021: the arrow of a tied leader goes with its object, the tail where it was; moved back without its
        // object the leader is untied with AutoCAD's notice, though its arrow is where it was tied first.
        [Fact]
        public void TheArrowOfATiedLeaderFollowsItsObject()
        {
            CadDocument document = TiedLeader(out string line, out string leader);
            CadCommandSession session = Session(document);

            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 20));
            var moved = (DxfLeader)document.FindEntity(leader);
            Assert.Equal(20.0, moved.FirstVertex.Y, 9);
            Assert.Equal(40.0, moved.LastVertex.Y, 9);
            Assert.True(IsTied(document, leader));

            Run(session, "UNDO", "1");
            Assert.Equal(0.0, ((DxfLeader)document.FindEntity(leader)).FirstVertex.Y, 9);

            Run(session, "MOVE", new[] { line, leader }, Enter, P(0, 0), P(0, 20));
            Assert.True(IsTied(document, leader));
            Run(session, "MOVE", new[] { leader }, Enter, P(0, 20), P(0, 0));
            Assert.False(IsTied(document, leader));
            Assert.Contains("Dimension disassociated.", session.History);
            Run(session, "UNDO", "1");
            Assert.True(IsTied(document, leader));
        }

        [Fact]
        public void AnExplodedLeaderInPlaceKeepsItsTie()
        {
            CadDocument document = TiedLeader(out string line, out string leader);
            CadCommandSession session = Session(document);
            Run(session, "-BLOCK", "LB", P(0, 0), new[] { leader }, Enter);
            Run(session, "-INSERT", "LB", P(0, 0), "1", "1", "0");
            Run(session, "EXPLODE", new[] { All<DxfBlockReference>(document.ModelSpace).Single().Handle }, Enter);

            Assert.False(session.IsRunning, string.Join("\n", session.History));
            string made = All<DxfLeader>(document.ModelSpace).Single().Handle;
            Assert.True(IsTied(document, made));
            Run(session, "MOVE", new[] { line }, Enter, P(0, 0), P(0, 20));
            Assert.Equal(20.0, ((DxfLeader)document.FindEntity(made)).FirstVertex.Y, 9);
        }

        // A LEADER tied to a line inside a block reference: the arrow goes with the INSERT, and the leader moved back
        // without it is untied.
        [Fact]
        public void TheArrowOfALeaderTiedIntoABlockFollowsTheInsert()
        {
            var database = new DxfDatabase("AC1032");
            var block = new DxfBlockTableRecord { Name = "PART", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0)));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            database.ModelSpace.AppendEntity(insert);
            var made = new DxfLeader();
            made.AppendVertex(new GeoPoint3(0, 0, 0));
            made.AppendVertex(new GeoPoint3(30, 40, 0));
            database.ModelSpace.AppendEntity(made);
            CadDocument document = CadDocument.From(database, "nested.dxf");
            CadDimAssociation.Leaf leaf = CadDimAssociation.PickInside(document, insert, new GeoPoint2(1, 0), out _);
            DxfOsnapPointRef[] references = CadDimAssociation.Nest(
                new[]
                {
                    // Named by the copy the pick made, which Nest gives its object in the block.
                    new DxfOsnapPointRef(
                        0,
                        DxfOsnapType.StartPoint,
                        "~" + RuntimeHelpers.GetHashCode(leaf.World),
                        0,
                        0.0,
                        made.FirstVertex,
                        null
                    ),
                },
                new[] { leaf }
            );
            typeof(DxfDimension)
                .GetMethod("Tie", BindingFlags.NonPublic | BindingFlags.Static)
                .Invoke(null, new object[] { made, references.ToList() });
            CadCommandSession session = Session(document);
            string leader = made.Handle;

            Run(session, "MOVE", new[] { insert.Handle }, Enter, P(0, 0), P(0, 20));
            Assert.Equal(20.0, ((DxfLeader)document.FindEntity(leader)).FirstVertex.Y, 9);
            Assert.True(IsTied(document, leader));

            Run(session, "MOVE", new[] { leader }, Enter, P(0, 20), P(0, 0));
            Assert.False(IsTied(document, leader));
        }
    }
}
