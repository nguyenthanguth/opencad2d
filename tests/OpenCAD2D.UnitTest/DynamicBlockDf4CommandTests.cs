using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The commands on an INSERT a flip has moved, as AutoCAD 2021 left one (full application, the door of
    /// <see cref="FlipDoorDrawing"/> flipped): the INSERT at x 750, FREE at (30, 40) and HELD, locked, at (500, 60).
    /// </summary>
    public sealed class DynamicBlockDf4CommandTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument Flipped(out string insert)
        {
            CadDocument document = CadDocument.From(FlipDoorDrawing.Door(out insert, true, true), "f.dxf");
            CadEditResult set = CadDynamicBlocks.SetProperty(document, new[] { insert }, "Hinge", "1");
            Assert.True(set.Succeeded, set.Message);
            return document;
        }

        private static List<DxfBlockReference> Inserts(CadDocument document) =>
            document.ModelSpace.Block.OfType<DxfBlockReference>().Where(i => !i.IsErased).ToList();

        private static string Stands(DxfBlockReference insert) =>
            FormattableString.Invariant($"at {insert.Position.X:0.##},{insert.Position.Y:0.##}")
            + string.Concat(
                insert
                    .AttributeCollection.Where(a => !a.IsErased)
                    .OrderBy(a => a.Tag, StringComparer.Ordinal)
                    .Select(a => FormattableString.Invariant($" {a.Tag} {a.Position.X:0.##},{a.Position.Y:0.##}"))
            );

        [Fact]
        public void CopyAndMirrorTakeTheAttributesWithTheInsert()
        {
            CadDocument document = Flipped(out string insert);

            Run(Session(document), "COPY", new[] { insert }, Enter, P(0, 0), P(0, 1000), Enter);
            Run(Session(document), "MIRROR", new[] { insert }, Enter, P(2000, 0), P(2000, 1), "N");

            List<DxfBlockReference> inserts = Inserts(document);
            Assert.Equal("at 750,1000 FREE 30,1040 HELD 500,1060", Stands(inserts[1]));
            Assert.Equal(3250.0, inserts[2].Position.X, 6);
        }

        [Fact]
        public void AttsyncLeavesThemWhereTheyStand_AndAfterResetblockPlacesThemByTheDefinitions()
        {
            CadDocument document = Flipped(out string insert);

            Run(Session(document), "ATTSYNC", "N", "HINGED");
            Assert.Equal("at 750,0 FREE 30,40 HELD 500,60", Stands(Inserts(document).Single()));

            Assert.True(CadDynamicBlocks.ResetBlock(document, new[] { insert }).Succeeded);
            Assert.Equal(750.0, Inserts(document).Single().Position.X, 6);
            Run(Session(document), "ATTSYNC", "N", "HINGED");

            Assert.Equal("at 750,0 FREE 780,40 HELD 1250,60", Stands(Inserts(document).Single()));
        }

        [Fact]
        public void ExplodeAndBurstPutTheGeometryWhereItIsDrawn()
        {
            foreach (string command in new[] { "EXPLODE", "BURST" })
            {
                CadDocument document = Flipped(out string insert);

                Run(Session(document), command, new[] { insert }, Enter);

                double[] lines = document
                    .ModelSpace.Block.OfType<DxfLine>()
                    .Where(l => !l.IsErased)
                    .Select(l => Math.Round(l.StartPoint.X, 6) + 0.0)
                    .OrderBy(x => x)
                    .ToArray();
                Assert.Equal(new[] { 0.0, 750.0 }, lines);

                if (command == "BURST")
                {
                    double[] words = document
                        .ModelSpace.Block.OfType<DxfDBText>()
                        .Where(t => !t.IsErased)
                        .Select(t => Math.Round(t.Position.X, 6))
                        .OrderBy(x => x)
                        .ToArray();
                    Assert.Equal(new[] { 30.0, 500.0 }, words);
                }
            }
        }

        [Fact]
        public void BeditSavedLeavesTheInsertAndItsAttributes()
        {
            CadDocument document = Flipped(out _);

            Run(Session(document), "-BEDIT", "HINGED", "BCLOSE", "S");

            Assert.Equal("at 750,0 FREE 30,40 HELD 500,60", Stands(Inserts(document).Single()));
        }

        [Fact]
        public void WblockOfTheFlippedInsertKeepsIt()
        {
            CadDocument document = Flipped(out string insert);
            string path = Path.Combine(Path.GetTempPath(), "df4a-" + Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Run(Session(document), "-WBLOCK", path, Enter, P(0, 0), new[] { insert }, Enter);
                DxfDatabase written = DxfDatabase.Open(path);

                Assert.Equal(
                    "at 750,0 FREE 30,40 HELD 500,60",
                    Stands(written.ModelSpace.OfType<DxfBlockReference>().Single())
                );
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Theory]
        [InlineData("ATTSYNC")]
        [InlineData("BATTMAN")]
        public void ASyncPutsAnAttributeMovedAwayBackWhereTheFlippedInsertHasIt(string command)
        {
            CadDocument document = Flipped(out _);
            Inserts(document).Single().AttributeCollection.First(a => a.Tag == "FREE").Position = new GeoPoint3(
                9,
                9,
                0
            );
            CadCommandSession session = Session(document);

            if (command == "ATTSYNC")
            {
                Run(session, "ATTSYNC", "N", "HINGED");
            }
            else
            {
                session.UiRequested += (sender, e) =>
                {
                    if (e.Name == "BATTMAN" && e.Payload is CadAttributeManagerRequest request)
                    {
                        request.Showing("HINGED");
                        request.Settings.ApplyToExistingReferences = true;
                        request.Rows.First(r => r.Tag == "FREE").Prompt = "Free text";
                        request.Action = CadDialogAction.Ok;
                        e.Handled = true;
                    }
                };
                session.Feed("BATTMAN");
            }

            Assert.Equal("at 750,0 FREE 30,40 HELD 500,60", Stands(Inserts(document).Single()));
        }

        [Fact]
        public void EatteditWritesAValueAndLeavesTheFlippedInsertStanding()
        {
            CadDocument document = Flipped(out string insert);
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "EATTEDIT" && e.Payload is CadAttributeEditRequest request)
                {
                    request.Rows[0].Value = "typed";
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };

            Run(session, "EATTEDIT", new[] { insert });

            Assert.Equal("typed", Inserts(document).Single().AttributeCollection.First().TextString);
            Assert.Equal("at 750,0 FREE 30,40 HELD 500,60", Stands(Inserts(document).Single()));
        }
    }
}
