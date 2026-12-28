using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A leader made by LEADER or QLEADER stands where its note puts it: a change of the note that moves nothing (its colour)
    /// leaves it as it was, at every attachment of QLEADER's words, to the left and to the right, underlined or framed, to a
    /// frame and to a block, and annotative at each of its scales.
    /// </summary>
    public sealed class LeaderAsMadeKeepsItsPlaceTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static string Shape(DxfLeader leader) =>
            string.Join(
                " ",
                Enumerable
                    .Range(0, leader.NumVertices)
                    .Select(leader.VertexAt)
                    .Select(p => $"({p.X:0.####}, {p.Y:0.####})")
            ) + $" hook {leader.HasHookLine} {leader.AnnoHeight:0.####} {leader.AnnoWidth:0.####}";

        private static void Touch(CadCommandSession session, DxfEntity note) =>
            Run(session, "CHPROP", new[] { note.Handle }, Enter, "Color", "1", Enter);

        private static void KeepsItsPlace(CadCommandSession session)
        {
            DxfLeader leader = session.Document.ModelSpace.Block.OfType<DxfLeader>().Last();
            DxfEntity note = leader.Annotation;
            Assert.NotNull(note);
            string before = Shape(leader);
            Touch(session, note);
            Assert.Equal(1, note.Color.ColorIndex);
            Assert.Equal(before, Shape(leader));
        }

        [Theory]
        [InlineData(20, 20, 0, "ABC")]
        [InlineData(-20, 20, 0, "ABC")]
        [InlineData(20, 2, 0, "ABC")]
        [InlineData(20, 20, 1, "ABC")]
        [InlineData(-20, -20, 1, "ABC")]
        [InlineData(-20, -20, 0, "A longer line of words")]
        public void ALeaderOfTheLeaderCommand(double x, double y, int above, string words)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "made.dxf");
            document.Database.Dimtad = above;
            CadCommandSession session = Session(document);
            Run(session, "LEADER", P(0, 0), P(x, y), Enter, words, "DEF", Enter);
            KeepsItsPlace(session);
        }

        [Theory]
        [MemberData(nameof(Attachments))]
        public void ALeaderOfQLeader(CadQLeaderAttachment attachment, bool underline, bool justify, bool frame, int x)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "made.dxf");
            var settings = new CadQLeaderSettings
            {
                LeftSide = attachment,
                RightSide = attachment,
                Underline = underline,
                AlwaysLeftJustify = justify,
                FrameText = frame,
            };
            settings.Write(document.Database);
            CadCommandSession session = Session(document);
            Run(session, "QLEADER", P(0, 0), P(x, 20), P(x * 2, 20), "0", "Words", "More", Enter);
            KeepsItsPlace(session);
        }

        public static IEnumerable<object[]> Attachments()
        {
            foreach (CadQLeaderAttachment attachment in Enum.GetValues(typeof(CadQLeaderAttachment)))
            {
                yield return new object[] { attachment, false, false, false, 20 };
                yield return new object[] { attachment, false, false, false, -20 };
            }

            yield return new object[] { CadQLeaderAttachment.MiddleOfTopLine, true, false, false, 20 };
            yield return new object[] { CadQLeaderAttachment.MiddleOfTopLine, true, false, false, -20 };
            yield return new object[] { CadQLeaderAttachment.MiddleOfTopLine, false, true, false, -20 };
            yield return new object[] { CadQLeaderAttachment.MiddleOfTopLine, false, false, true, 20 };
            yield return new object[] { CadQLeaderAttachment.MiddleOfTopLine, false, false, true, -20 };
        }

        [Fact]
        public void ALeaderInATurnedUcs()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "made.dxf");
            CadCommandSession session = Session(document);
            Run(session, "UCS", "Z", "30");
            Run(session, "LEADER", P(0, 0), P(-20, 20), Enter, "ABC", Enter);
            KeepsItsPlace(session);
            Run(session, "QLEADER", P(0, 0), P(-20, 20), P(-40, 20), "0", "Words", Enter);
            KeepsItsPlace(session);
        }

        [Theory]
        [InlineData(20)]
        [InlineData(-20)]
        public void ALeaderToAFrame(double x)
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "made.dxf");
            var settings = new CadQLeaderSettings { Annotation = CadQLeaderAnnotation.Tolerance };
            settings.Write(document.Database);
            CadCommandSession session = Session(document);
            session.UiRequested += (_, e) =>
            {
                if (e.Payload is CadToleranceRequest request)
                {
                    request.Rows[0].Symbol = 'j';
                    request.Rows[0].Tolerance1.Value = "0.1";
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "QLEADER", P(0, 0), P(x, 20), P(x * 2, 20));
            KeepsItsPlace(session);
        }

        [Fact]
        public void ALeaderToABlockMadeAndOpened()
        {
            DxfDatabase database = CadTemplate.CreateMetric();
            var block = new DxfBlockTableRecord { Name = "B1", Origin = new GeoPoint3(0, 0, 0) };
            database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 1));
            CadCommandSession session = Session(CadDocument.From(database, "made.dxf"));
            Run(session, "LEADER", P(0, 0), P(20, 20), Enter, Enter, "B", "B1", P(25, 20), Enter, Enter, Enter);
            KeepsItsPlace(session);
        }
    }
}
