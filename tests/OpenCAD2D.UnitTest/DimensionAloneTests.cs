using System.Collections.Generic;
using System.Linq;
using System.Reflection;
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
    }
}
