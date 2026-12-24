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
    /// Dimensions snapped to the objects inside block references, tied as AutoCAD 2021 ties them (its console): groups 331 of
    /// the INSERT, of the INSERTs inside and of the object of the definition, the DIMASSOC among the reactors of the first
    /// INSERT alone; followed when the INSERT moves, its block is redefined or edited or its dynamic property changes.
    /// </summary>
    public class DimensionIntoBlockTests
    {
        private static readonly ObjectSnap Snaps = new ObjectSnap(Tight)
        {
            Modes =
                CadSnapModes.Endpoint
                | CadSnapModes.Midpoint
                | CadSnapModes.Center
                | CadSnapModes.Quadrant
                | CadSnapModes.Intersection,
        };

        private static void Snap(CadCommandSession session, GeoPoint2 cursor)
        {
            CadSnapResult result = Snaps.Snap(session.Document.GetPickIndex(session.Document.ModelSpace), cursor, 2.0);
            Assert.NotEqual(CadSnapKind.None, result.Kind);
            Assert.True(session.Feed(result, false));
        }

        private static DxfLine L(double x1, double y1, double x2, double y2) =>
            new DxfLine(new GeoPoint3(x1, y1, 0), new GeoPoint3(x2, y2, 0));

        /// <summary>
        /// B1: a line from (0, 0) to (100, 0), one up to (0, 50) from the same corner, one across the first at x 20, a circle of
        /// 20 about (150, 30); B2 holding B1 at (10, 10). <paramref name="inserts"/>: B1 at (1000, 500), B1 mirrored at
        /// (2000, 500), B2 at (3000, 500), B1 scaled 2 by 1 at (1000, 800).
        /// </summary>
        private static CadDocument Blocks(out CadCommandSession session, out string[] inserts, out string[] lines)
        {
            var database = new DxfDatabase("AC1032");
            var b1 = new DxfBlockTableRecord { Name = "B1" };
            database.BlockTable.Add(b1);
            var entities = new DxfEntity[]
            {
                L(0, 0, 100, 0),
                L(0, 0, 0, 50),
                L(20, -20, 20, 40),
                new DxfCircle(new GeoPoint3(150, 30, 0), new GeoVector3(0, 0, 1), 20),
            };

            foreach (DxfEntity entity in entities)
            {
                b1.AppendEntity(entity);
            }

            var b2 = new DxfBlockTableRecord { Name = "B2" };
            database.BlockTable.Add(b2);
            var nested = new DxfBlockReference(new GeoPoint3(10, 10, 0), b1);
            b2.AppendEntity(nested);

            var placed = new[]
            {
                new DxfBlockReference(new GeoPoint3(1000, 500, 0), b1),
                new DxfBlockReference(new GeoPoint3(2000, 500, 0), b1),
                new DxfBlockReference(new GeoPoint3(3000, 500, 0), b2),
                new DxfBlockReference(new GeoPoint3(1000, 800, 0), b1),
            };
            placed[1].ScaleFactors = new GeoVector3(-1, 1, 1);
            placed[3].ScaleFactors = new GeoVector3(2, 1, 1);

            foreach (DxfBlockReference insert in placed)
            {
                database.ModelSpace.AppendEntity(insert);
            }

            CadDocument document = CadDocument.From(database, "blocks.dxf");
            session = Session(document);
            inserts = All<DxfBlockReference>(document.ModelSpace).Select(i => i.Handle).ToArray();
            lines = new[]
            {
                entities[0].Handle,
                entities[1].Handle,
                entities[2].Handle,
                entities[3].Handle,
                nested.Handle,
            };
            return document;
        }

        private static string Linear(CadCommandSession session, string command, GeoPoint2 a, GeoPoint2 b, GeoPoint2 at)
        {
            Run(session, command);
            Snap(session, a);
            Snap(session, b);
            Run(session, at);
            return All<DxfDimension>(session.Document.ModelSpace).Last().Handle;
        }

        /// <summary>The handles each point of a DIMASSOC names with a group of a code, as the file writes them, its 331s or its 301s.</summary>
        private static List<List<string>> Named(CadDocument document, string dimension, int code)
        {
            string assoc = Entity<DxfDimension>(document, dimension).DimAssoc.Handle;
            string[] lines = document.Database.ToText().Replace("\r", string.Empty).Split('\n');
            var points = new List<List<string>>();
            bool mine = false;

            for (int i = 0; i + 1 < lines.Length; i += 2)
            {
                int group = int.Parse(lines[i].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                string value = lines[i + 1].Trim();

                if (group == 0)
                {
                    if (mine && points.Count > 0)
                    {
                        break;
                    }

                    mine = false;
                }
                else if (group == 5 && string.Equals(value, assoc, StringComparison.OrdinalIgnoreCase))
                {
                    mine = true;
                }
                else if (mine && group == 1 && value == "AcDbOsnapPointRef")
                {
                    points.Add(new List<string>());
                }
                else if (mine && group == code && points.Count > 0)
                {
                    points[points.Count - 1].Add(value);
                }
            }

            return points;
        }

        private static DxfOsnapPointRef[] Refs(CadDocument document, string dimension) =>
            Entity<DxfDimension>(document, dimension).DimAssoc.PointReferences.ToArray();

        private static void TiedInto(CadDocument document, string dimension, string insert, params string[] inside)
        {
            DxfDimAssoc assoc = Entity<DxfDimension>(document, dimension).DimAssoc;
            Assert.NotNull(assoc);
            Assert.Contains(assoc.Handle, Entity<DxfBlockReference>(document, insert).GetPersistentReactorIds());

            Assert.All(Named(document, dimension, 331), path => Assert.Equal(insert, path[0]));

            foreach (DxfOsnapPointRef reference in assoc.PointReferences)
            {
                Assert.Contains(reference.ObjectHandle, inside);
                Assert.DoesNotContain(
                    assoc.Handle,
                    ((DxfEntity)Object(document, reference.ObjectHandle)).GetPersistentReactorIds()
                );
            }
        }

        private static DxfDBObject Object(CadDocument document, string handle)
        {
            Assert.True(document.Database.TryGetObject(handle, out DxfDBObject found));
            return found;
        }

        private static (GeoPoint3, GeoPoint3) Origins(CadDocument document, string handle)
        {
            DxfDimension dimension = Entity<DxfDimension>(document, handle);
            return dimension is DxfAlignedDimension aligned
                ? (aligned.XLine1Point, aligned.XLine2Point)
                : (((DxfRotatedDimension)dimension).XLine1Point, ((DxfRotatedDimension)dimension).XLine2Point);
        }

        private static void At(CadDocument document, string handle, double x1, double y1, double x2, double y2)
        {
            (GeoPoint3 a, GeoPoint3 b) = Origins(document, handle);
            Near(new GeoPoint3(x1, y1, 0), a, 1E-6);
            Near(new GeoPoint3(x2, y2, 0), b, 1E-6);
        }

        [Fact]
        public void ADimLinearOnTheEndsOfALineInABlock_IsTiedThroughTheInsert_AndFollowsItsMove()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));

            TiedInto(document, handle, inserts[0], lines[0]);
            Assert.Equal(
                new[] { DxfOsnapType.StartPoint, DxfOsnapType.Endpoint },
                Refs(document, handle).Select(r => r.OsnapType)
            );
            AssertReopens(document);
            string before = document.Database.ToText();

            Run(session, "MOVE", new[] { inserts[0] }, Enter, P(0, 0), P(0, 100));

            At(document, handle, 1000, 600, 1100, 600);
            Assert.True(document.Undo());
            Assert.Equal(before, document.Database.ToText());
        }

        [Fact]
        public void InAMirroredAndInANestedInsert_TheDimensionFollows()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string mirrored = Linear(session, "DIMALIGNED", P(2000, 500), P(1900, 500), P(1950, 450));
            string nested = Linear(session, "DIMLINEAR", P(3010, 510), P(3110, 510), P(3060, 460));

            TiedInto(document, mirrored, inserts[1], lines[0]);
            TiedInto(document, nested, inserts[2], lines[0]);
            Assert.All(Named(document, nested, 331), r => Assert.Equal(new[] { inserts[2], lines[4], lines[0] }, r));

            Run(session, "MOVE", new[] { inserts[1], inserts[2] }, Enter, P(0, 0), P(0, 100));

            At(document, mirrored, 2000, 600, 1900, 600);
            At(document, nested, 3010, 610, 3110, 610);
            AssertReopens(document);
        }

        [Fact]
        public void AnInsertScaledDifferentlyInXAndY_IsNotTiedInto()
        {
            CadDocument document = Blocks(out CadCommandSession session, out _, out _);
            string handle = Linear(session, "DIMALIGNED", P(1000, 800), P(1200, 800), P(1100, 750));

            Assert.Null(Entity<DxfDimension>(document, handle).DimAssoc);
        }

        [Fact]
        public void TheCrossingOfTwoLinesOfABlock_IsTiedToTheOneMadeFirstThenTheOther()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string handle = Linear(session, "DIMALIGNED", P(1020, 500), P(1100, 500), P(1060, 450));

            DxfOsnapPointRef crossing = Refs(document, handle)[0];
            Assert.Equal(DxfOsnapType.Intersection, crossing.OsnapType);
            Assert.Equal(lines[0], crossing.ObjectHandle);
            Assert.Equal(lines[2], crossing.IntersectionObjectHandle);
            Run(session, "MOVE", new[] { inserts[0] }, Enter, P(0, 0), P(0, 100));
            At(document, handle, 1020, 600, 1100, 600);
            AssertReopens(document);
        }

        [Fact]
        public void DimRadiusAndDimDiameter_PickACircleInsideAnInsert_AndFollowIt()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            Run(session, "DIMRADIUS");
            session.FeedPickedObject(inserts[0], P(1170, 530));
            Run(session, P(1200, 570));
            Run(session, "DIMDIAMETER");
            session.FeedPickedObject(inserts[1], P(1870, 530));
            Run(session, P(1900, 570));
            string radius = Assert.Single(All<DxfRadialDimension>(document.ModelSpace)).Handle;
            string diameter = Assert.Single(All<DxfDiametricDimension>(document.ModelSpace)).Handle;

            TiedInto(document, radius, inserts[0], lines[3]);
            TiedInto(document, diameter, inserts[1], lines[3]);
            Assert.Equal(DxfOsnapType.Center, Refs(document, radius).Single().OsnapType);

            Run(session, "MOVE", new[] { inserts[0], inserts[1] }, Enter, P(0, 0), P(0, 100));

            Near(new GeoPoint3(1150, 630, 0), Entity<DxfRadialDimension>(document, radius).Center, 1E-6);
            Assert.Contains("R20", Words(document, radius), StringComparison.Ordinal);
            AssertReopens(document);
        }

        private static string Words(CadDocument document, string handle) =>
            Entity<DxfDimension>(document, handle).DimBlock.OfType<DxfMText>().Single(m => !m.IsErased).Contents;

        [Fact]
        public void DimRadius_OfAnInsertScaledDifferentlyInXAndY_IsRefusedInAutoCadsWords()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out _);
            Run(session, "DIMRADIUS");
            session.FeedPickedObject(inserts[3], P(1340, 830));

            Assert.Contains("Mirrored or non-uniformly scaled block references are not permitted.", session.History);
            Assert.Empty(All<DxfRadialDimension>(document.ModelSpace));
        }

        [Theory]
        [InlineData("DIMLINEAR", true)]
        [InlineData("DIMALIGNED", true)]
        [InlineData("DIMANGULAR", false)]
        public void ALineOfAnInsertScaledDifferentlyInXAndY_IsRefusedInAutoCadsWords_AndAskedAgain(
            string command,
            bool enter
        )
        {
            Blocks(out CadCommandSession session, out string[] inserts, out _);
            Run(session, command);

            if (enter)
            {
                Run(session, Enter);
            }

            string asked = session.Prompt.Text;
            session.FeedPickedObject(inserts[3], P(1050, 800));

            Assert.Contains("Mirrored or non-uniformly scaled block references are not permitted.", session.History);
            Assert.DoesNotContain("Object selected is not a line, arc or circle.", session.History);
            Assert.Equal(asked, session.Prompt.Text);
        }

        [Theory]
        [InlineData("DIMRADIUS", 20.0)]
        [InlineData("DIMDIAMETER", 40.0)]
        public void ACircleOfAMirroredInsert_IsTaken_AsAutoCadTakesIt(string command, double measured)
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            Run(session, command);
            session.FeedPickedObject(inserts[1], P(1870, 530));
            Run(session, P(1900, 570));

            DxfDimension made = Assert.Single(All<DxfDimension>(document.ModelSpace));
            Assert.Equal(measured, made.Measurement, 6);
            TiedInto(document, made.Handle, inserts[1], lines[3]);
        }

        [Fact]
        public void DimAngular_OfTwoLinesInsideAnInsert_IsTiedAndFollowsIt()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            Run(session, "DIMANGULAR");
            session.FeedPickedObject(inserts[0], P(1060, 500));
            session.FeedPickedObject(inserts[0], P(1000, 540));
            Run(session, P(1030, 520));
            string handle = Assert.Single(All<DxfLineAngularDimension2>(document.ModelSpace)).Handle;

            TiedInto(document, handle, inserts[0], lines[0], lines[1]);
            Assert.Equal(4, Refs(document, handle).Length);
            Run(session, "MOVE", new[] { inserts[0] }, Enter, P(0, 0), P(0, 100));
            var angle = Entity<DxfLineAngularDimension2>(document, handle);
            Near(new GeoPoint3(1000, 600, 0), angle.XLine1Start, 1E-6);
            AssertReopens(document);
        }

        [Fact]
        public void TheInsertErasedOrExploded_UntiesTheDimension_ItsPointsStaying()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out _);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));
            string other = Linear(session, "DIMALIGNED", P(2000, 500), P(1900, 500), P(1950, 450));

            Run(session, "ERASE", new[] { inserts[0] }, Enter);
            Run(session, "EXPLODE", new[] { inserts[1] }, Enter);

            Assert.Null(Entity<DxfDimension>(document, handle).DimAssoc);
            Assert.Null(Entity<DxfDimension>(document, other).DimAssoc);
            At(document, handle, 1000, 500, 1100, 500);
            AssertReopens(document);
        }

        [Fact]
        public void DimDisassociate_TakesTheInsertsReactor_AndDimReassociate_TiesItAgain()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));
            string assoc = Entity<DxfDimension>(document, handle).DimAssoc.Handle;

            Run(session, "DIMDISASSOCIATE", new[] { handle }, Enter);

            Assert.Null(Entity<DxfDimension>(document, handle).DimAssoc);
            Assert.DoesNotContain(assoc, Entity<DxfBlockReference>(document, inserts[0]).GetPersistentReactorIds());
            AssertReopens(document);

            Run(session, "DIMREASSOCIATE", new[] { handle }, Enter, "S");
            session.FeedPickedObject(inserts[0], P(1060, 500));
            session.Enter();

            TiedInto(document, handle, inserts[0], lines[0]);
        }

        [Fact]
        public void TheInsertCopiedWithItsDimension_TiesTheCopyToTheCopy()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));

            Run(session, "COPY", new[] { inserts[0], handle }, Enter, P(0, 0), P(0, -200), Enter);

            string copy = All<DxfRotatedDimension>(document.ModelSpace).Last().Handle;
            string made = All<DxfBlockReference>(document.ModelSpace).Last().Handle;
            Assert.NotEqual(handle, copy);
            TiedInto(document, copy, made, lines[0]);
            TiedInto(document, handle, inserts[0], lines[0]);
            Run(session, "MOVE", new[] { made }, Enter, P(0, 0), P(0, -50));
            At(document, copy, 1000, 250, 1100, 250);
            At(document, handle, 1000, 500, 1100, 500);
            AssertReopens(document);
        }

        [Fact]
        public void ABlockRedefinedWithOtherObjects_UntiesTheDimensions_AsAutoCadDoes()
        {
            CadDocument document = Blocks(out CadCommandSession session, out _, out _);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));
            Run(session, "LINE", P(0, 0), P(1, 1), Enter);
            string line = All<DxfLine>(document.ModelSpace).Single().Handle;

            Run(session, "-BLOCK", "B1", "Y", P(0, 0), new[] { line }, Enter);

            Assert.Null(Entity<DxfDimension>(document, handle).DimAssoc);
        }

        [Fact]
        public void TheBlockEditedInTheBlockEditor_CarriesTheDimensionsOfItsInserts()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out string[] lines);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));
            string nested = Linear(session, "DIMLINEAR", P(3010, 510), P(3110, 510), P(3060, 460));
            string before = document.Database.ToText();

            Assert.True(document.OpenBlockEditor("B1").Succeeded);
            Run(session, "STRETCH", P(110, 10), P(90, -10), Enter, P(0, 0), P(30, 0));
            Run(session, "BCLOSE", "S");

            At(document, handle, 1000, 500, 1130, 500);
            At(document, nested, 3010, 510, 3140, 510);
            TiedInto(document, handle, inserts[0], lines[0]);
            AssertReopens(document);
        }

        [Fact]
        public void TheBlockEditedInPlace_CarriesTheDimensionsOfItsInserts()
        {
            CadDocument document = Blocks(out CadCommandSession session, out string[] inserts, out _);
            string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));

            Assert.True(document.OpenRefEdit(new[] { inserts[1] }, null).Succeeded);
            Run(session, "STRETCH", P(1910, 510), P(1890, 490), Enter, P(0, 0), P(-30, 0));
            Assert.True(document.CloseRefEdit(save: true).Succeeded);

            At(document, handle, 1000, 500, 1130, 500);
            string back = document.Database.BlockTable["B1"].OfType<DxfLine>().Single(l => l.EndPoint.X > 120).Handle;
            TiedInto(document, handle, inserts[0], back);
            Run(session, "MOVE", new[] { inserts[0] }, Enter, P(0, 0), P(0, 100));
            At(document, handle, 1000, 600, 1130, 600);
            AssertReopens(document);
        }

        [Fact]
        public void ADynamicPropertyChanged_CarriesTheDimension_TiedToTheObjectOfTheDefinition()
        {
            DxfDatabase database = DynamicBlockDrawings.Door(out string insert);
            CadDocument document = CadDocument.From(database, "door.dxf");
            CadCommandSession session = Session(document);
            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "1000").Succeeded);
            string handle = Linear(session, "DIMLINEAR", P(0, 0), P(1000, 0), P(500, -100));

            DxfBlockTableRecord door = document.Database.BlockTable["DOOR"];
            Assert.All(Refs(document, handle), r => Assert.Contains(r.ObjectHandle, door.Select(e => e.Handle)));
            Assert.All(Named(document, handle, 331), r => Assert.Equal(insert, r[0]));

            Assert.True(CadDynamicBlocks.SetProperty(document, new[] { insert }, "Width", "1200").Succeeded);

            At(document, handle, 0, 0, 1200, 0);
            Assert.Contains("1200", Words(document, handle), StringComparison.Ordinal);
            AssertReopens(document);
        }

        [Fact]
        public void AnExternalReference_IsTiedByTheHandlesOfItsFile_AndFollowsItsInsert()
        {
            string folder = Path.Combine(Path.GetTempPath(), "oc-dimxref-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);

            try
            {
                DxfDatabase part = CadTemplate.CreateMetric();
                var line = new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(100, 0, 0));
                part.ModelSpace.AppendEntity(line);
                part.Save(Path.Combine(folder, "part.dxf"));
                DxfDatabase host = CadTemplate.CreateMetric();
                var insert = new DxfBlockReference(new GeoPoint3(1000, 500, 0), host.AttachXref(".\\part.dxf", "PART"));
                host.ModelSpace.AppendEntity(insert);
                string hostPath = Path.Combine(folder, "host.dxf");
                host.Save(hostPath);
                CadDocument document = CadDocument.Open(hostPath);
                CadCommandSession session = Session(document);
                string placed = All<DxfBlockReference>(document.ModelSpace).Single().Handle;
                document.GetPickIndex(document.ModelSpace);

                string handle = Linear(session, "DIMLINEAR", P(1000, 500), P(1100, 500), P(1050, 450));

                Assert.All(Refs(document, handle), r => Assert.Equal(placed, r.ObjectHandle));
                Assert.All(Named(document, handle, 301), r => Assert.Equal(new[] { line.Handle }, r));
                Run(session, "MOVE", new[] { placed }, Enter, P(0, 0), P(0, 100));
                At(document, handle, 1000, 600, 1100, 600);
                AssertReopens(document);
            }
            finally
            {
                try
                {
                    Directory.Delete(folder, true);
                }
                catch (IOException) { }
            }
        }
    }
}
