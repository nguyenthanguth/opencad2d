using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What the Intersection, Geometric Center and Insertion snaps answer over a block reference, which the heavy-block work
    /// of pfs2 must leave as it was: the same point, the same handle, for the same cases as before.
    /// </summary>
    public sealed class Pfs2SnapHeavyBlockTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);

        private static readonly GeoPoint2 Crossing = new GeoPoint2(0, 0);

        private static ObjectSnap SnapOf(CadDocument doc, CadSnapModes modes) =>
            new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = modes,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

        private static DxfLine Line(double x0, double y0, double z0, double x1, double y1, double z1) =>
            new DxfLine(new GeoPoint3(x0, y0, z0), new GeoPoint3(x1, y1, z1));

        // The reference the old SameZ answered by: every line of the block placed as a copy, those whose box and distance reach
        // the point give their height there, and two curves of one INSERT meet when a height of the one is a height of the other.

        private static void CollectCopies(DxfBlockReference reference, GeoTransform3 placing, List<DxfLine> copies)
        {
            foreach (DxfEntity inside in reference.BlockTableRecord)
            {
                if (inside is DxfBlockReference nested)
                {
                    CollectCopies(nested, placing.Multiply(nested.BlockTransform), copies);
                }
                else if (inside is DxfLine line)
                {
                    copies.Add((DxfLine)line.GetTransformedCopy(placing));
                }
            }
        }

        private static double DistanceToSegment(GeoPoint2 p, DxfLine line)
        {
            double ax = line.StartPoint.X;
            double ay = line.StartPoint.Y;
            double vx = line.EndPoint.X - ax;
            double vy = line.EndPoint.Y - ay;
            double len2 = vx * vx + vy * vy;
            double t = len2 <= 1e-18 ? 0.0 : Math.Max(0.0, Math.Min(1.0, ((p.X - ax) * vx + (p.Y - ay) * vy) / len2));
            double dx = p.X - (ax + t * vx);
            double dy = p.Y - (ay + t * vy);
            return Math.Sqrt(dx * dx + dy * dy);
        }

        private static List<double> HeightsAt(DxfEntity entity, GeoPoint2 at, double tolerance)
        {
            var heights = new List<double>();

            if (entity is DxfBlockReference reference)
            {
                var copies = new List<DxfLine>();
                CollectCopies(reference, reference.BlockTransform, copies);

                foreach (DxfLine copy in copies)
                {
                    if (DistanceToSegment(at, copy) <= tolerance && CadCommands.TryEntityZAt(copy, at, out double z))
                    {
                        heights.Add(z);
                    }
                }
            }
            else if (CadCommands.TryEntityZAt(entity, at, out double z))
            {
                heights.Add(z);
            }

            return heights;
        }

        private static bool OldSameZ(DxfEntity a, DxfEntity b, GeoPoint2 at)
        {
            List<double> zsA = HeightsAt(a, at, 1e-4);
            List<double> zsB = HeightsAt(b, at, 1e-4);

            if (zsA.Count == 0 || zsB.Count == 0)
            {
                return true;
            }

            foreach (double za in zsA)
            {
                foreach (double zb in zsB)
                {
                    if (Math.Abs(za - zb) <= Tol.EqualPoint)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private sealed class ZCase
        {
            public string Name;

            // The block "B" is made of the lines A (along X through the origin) and V (along Y through it) as the case lays them.
            public Action<DxfDatabase, DxfBlockTableRecord, bool> Fill;
            public Func<DxfBlockTableRecord, DxfBlockReference> Place;

            // Whether the two lines A and V stand at one height where they cross, as the case lays and places them.
            public bool Meets;
        }

        private static IEnumerable<ZCase> ZCases()
        {
            yield return new ZCase
            {
                Name = "one height",
                Meets = true,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 0, 0, 50, 0));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 3), block),
            };
            yield return new ZCase
            {
                Name = "two heights",
                Meets = false,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 2, 0, 50, 2));
                    block.AppendEntity(Line(500, 500, 9, 520, 500, 9));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block),
            };
            yield return new ZCase
            {
                Name = "a line that slopes",
                Meets = true,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, -5, 0, 50, 5));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block),
            };
            yield return new ZCase
            {
                Name = "a block in a block",
                Meets = false,
                Fill = (db, block, both) =>
                {
                    var inner = new DxfBlockTableRecord { Name = "INNER" };
                    db.BlockTable.Add(inner);
                    inner.AppendEntity(Line(-10, -50, 4, -10, 50, 4));
                    inner.AppendEntity(Line(900, 900, 4, 910, 900, 4));
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(new DxfBlockReference(new GeoPoint3(10, 0, 1), inner));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block),
            };
            yield return new ZCase
            {
                Name = "scaled in height",
                Meets = false,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 3, 0, 50, 3));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 1), block)
                {
                    ScaleFactors = new GeoVector3(1, 1, 2),
                },
            };
            yield return new ZCase
            {
                Name = "turned out of the plane",
                Meets = false,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 6, 0, 50, 6));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
                {
                    Normal = new GeoVector3(0, Math.Sin(0.5), Math.Cos(0.5)),
                },
            };
            yield return new ZCase
            {
                Name = "an extrusion pointing down",
                Meets = false,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 5, 0, 50, 5));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
                {
                    Normal = new GeoVector3(0, 0, -1),
                },
            };
            yield return new ZCase
            {
                Name = "turned and scaled",
                Meets = true,
                Fill = (db, block, both) =>
                {
                    if (both)
                    {
                        block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
                    }
                    block.AppendEntity(Line(0, -50, 0, 0, 50, 0));
                },
                Place = block => new DxfBlockReference(new GeoPoint3(0, 0, 0), block)
                {
                    Rotation = 0.3,
                    ScaleFactors = new GeoVector3(2, 2, 3),
                    Normal = new GeoVector3(0.1, 0.2, 0.97),
                },
            };
        }

        [Fact]
        public void TwoLinesOfOneReferenceMeetAtTheirCrossingWhereTheirHeightsAgreeInEveryCase()
        {
            foreach (ZCase zcase in ZCases())
            {
                var db = new DxfDatabase("AC1027");
                var block = new DxfBlockTableRecord { Name = "B" };
                db.BlockTable.Add(block);
                zcase.Fill(db, block, true);
                DxfBlockReference insert = zcase.Place(block);
                db.ModelSpace.AppendEntity(insert);
                CadDocument doc = CadDocument.From(db, "pfs2-z.dxf");
                CadSnapResult result = SnapOf(doc, CadSnapModes.Intersection)
                    .Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);

                // The crossing of the block's two lines is where the plan view puts it; the question is whether the heights agree
                // there. The routine before fint1 took two curves of one reference to meet whatever heights they stood at.
                bool expected = zcase.Meets;
                bool crossed = result != null && result.Kind == CadSnapKind.Intersection;
                Assert.True(crossed == expected, zcase.Name + ": snap kind " + result?.Kind);

                if (crossed)
                {
                    Assert.True(result.Point.IsEqualTo(Crossing, Tol), zcase.Name + ": at " + result.Point);
                    Assert.Equal(insert.Handle, result.Handle);
                }
            }
        }

        [Fact]
        public void ALineOfTheDrawingAndALineOfAReferenceMeetWhenTheOldRoutineSaidTheirHeightsAgree()
        {
            int met = 0;
            int apart = 0;

            foreach (ZCase zcase in ZCases())
            {
                foreach (double height in new[] { 0.0, 1.0, 3.0, 5.0 })
                {
                    var db = new DxfDatabase("AC1027");
                    var block = new DxfBlockTableRecord { Name = "B" };
                    db.BlockTable.Add(block);
                    zcase.Fill(db, block, false);
                    DxfBlockReference insert = zcase.Place(block);
                    db.ModelSpace.AppendEntity(insert);
                    var outside = Line(-50, 0, height, 50, 0, height);
                    db.ModelSpace.AppendEntity(outside);
                    CadDocument doc = CadDocument.From(db, "pfs2-z.dxf");
                    CadSnapResult result = SnapOf(doc, CadSnapModes.Intersection)
                        .Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);

                    // What the snap may offer: the crossing of the outside line with the reference's line along Y, when heights agree.
                    // Lines of the block along X lie on the outside line and cross nothing; only the crossing at the origin is judged.
                    bool expected = OldSameZ(insert, outside, Crossing);
                    string label = zcase.Name + ", outside line at " + height.ToString(CultureInfo.InvariantCulture);

                    if (result.Kind == CadSnapKind.Intersection && result.Point.IsEqualTo(Crossing, Tol))
                    {
                        Assert.True(expected, label + ": met although the old routine said the heights differ");
                        met++;
                    }
                    else
                    {
                        Assert.False(expected, label + ": no crossing although the old routine said the heights agree");
                        apart++;
                    }
                }
            }

            Assert.True(met > 0 && apart > 0, "both answers should occur: " + met + " met, " + apart + " apart");
        }

        /// <summary>A block "LEAF" of lines laid at two heights, and "HEAVY" holding crossing lines at the origin, and <paramref name="leaves"/> references to "LEAF" (20 lines each, and with <paramref name="closedPolylines"/> a closed polyline with a bulge); with <paramref name="withAttributes"/> the reference carries 120 attributes.</summary>
        internal static CadDocument HeavyDrawing(
            bool withAttributes,
            int leaves,
            bool closedPolylines,
            out DxfBlockReference heavy
        )
        {
            var db = new DxfDatabase("AC1027");
            var leaf = new DxfBlockTableRecord { Name = "LEAF" };
            db.BlockTable.Add(leaf);

            for (int i = 0; i < 20; i++)
            {
                double z = (i & 1) == 0 ? 0.0 : 5.0;
                leaf.AppendEntity(Line(0, i, z, 15, i + 5, z));
            }

            if (closedPolylines)
            {
                leaf.AppendEntity(Pocket(20, 30, true));
            }

            var block = new DxfBlockTableRecord { Name = "HEAVY" };
            db.BlockTable.Add(block);
            block.AppendEntity(Line(-50, 0, 0, 50, 0, 0));
            block.AppendEntity(Line(0, -50, 0, 0, 50, 0));
            var definitions = new List<DxfAttributeDefinition>();

            if (withAttributes)
            {
                for (int i = 0; i < 120; i++)
                {
                    var definition = new DxfAttributeDefinition(
                        new GeoPoint3(100 + i, -40, 0),
                        "T" + i.ToString(CultureInfo.InvariantCulture),
                        "V",
                        "Value",
                        null
                    )
                    {
                        Height = 2.5,
                    };
                    block.AppendEntity(definition);
                    definitions.Add(definition);
                }
            }

            for (int i = 0; i < leaves; i++)
            {
                block.AppendEntity(
                    new DxfBlockReference(new GeoPoint3(100 + (i % 40) * 20.0, 100 + (i / 40) * 30.0, 0), leaf)
                );
            }

            heavy = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            db.ModelSpace.AppendEntity(heavy);

            foreach (DxfAttributeDefinition definition in definitions)
            {
                var attribute = new DxfAttributeReference();
                attribute.SetAttributeFromBlock(definition, heavy.BlockTransform);
                attribute.TextString = "x";
                heavy.AttributeCollection.AppendAttribute(attribute);
            }

            return CadDocument.From(db, "pfs2-heavy.dxf");
        }

        // The Geometric Center of a closed bulge polyline inside a block, found through the reference.

        private static DxfPolyline Pocket(double x, double y, bool closed)
        {
            var polyline = new DxfPolyline();
            polyline.AddVertexAt(0, new GeoPoint2(x, y), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(1, new GeoPoint2(x + 10, y), 1.0, 0.0, 0.0);
            polyline.AddVertexAt(2, new GeoPoint2(x + 10, y + 10), 0.0, 0.0, 0.0);
            polyline.AddVertexAt(3, new GeoPoint2(x, y + 10), 0.0, 0.0, 0.0);
            polyline.Closed = closed;
            return polyline;
        }

        private static GeoPoint2 CentroidOfPlaced(DxfPolyline pocket, GeoTransform3 placing)
        {
            DxfEntity copy = pocket.GetTransformedCopy(placing);
            Assert.True(DisplaySnapMeta.TryEntityBulgeCentroid(copy, out GeoPoint2 centroid));
            return centroid;
        }

        private static GeoPoint2 OnBoundary(GeoTransform3 placing, double x, double y)
        {
            GeoPoint3 at = placing.Transform(new GeoPoint3(x, y, 0));
            return new GeoPoint2(at.X, at.Y);
        }

        [Fact]
        public void AClosedBulgePolylineTwoBlocksDeepGivesItsCentroidThroughTheReference()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var middle = new DxfBlockTableRecord { Name = "MIDDLE" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(middle);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(2, 3, true);
            inner.AppendEntity(pocket);
            var viaMiddle = new DxfBlockReference(new GeoPoint3(20, 5, 0), inner)
            {
                Rotation = 0.6,
                ScaleFactors = new GeoVector3(1.5, 1.5, 1.5),
            };
            middle.AppendEntity(viaMiddle);
            middle.AppendEntity(Line(0, 0, 0, 5, 5, 0));
            var viaOuter = new DxfBlockReference(new GeoPoint3(-7, 11, 0), middle) { Rotation = -0.4 };
            outer.AppendEntity(viaOuter);
            var reference = new DxfBlockReference(new GeoPoint3(100, 200, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            GeoTransform3 placing = reference
                .BlockTransform.Multiply(viaOuter.BlockTransform)
                .Multiply(viaMiddle.BlockTransform);
            GeoPoint2 expected = CentroidOfPlaced(pocket, placing);
            GeoPoint2 cursor = OnBoundary(placing, 2, 8);

            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 0.5, out GeoPoint2 found));
            Assert.True(found.IsEqualTo(expected, Tol));

            // The same call twice, and a cursor far from the polyline.
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 0.5, out GeoPoint2 again));
            Assert.True(again.IsEqualTo(expected, Tol));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(0, 0), 0.5, out _));
        }

        [Fact]
        public void ABlockOfLinesAndAnOpenPolylineGivesNoCentroid()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            inner.AppendEntity(Pocket(0, 0, false));
            inner.AppendEntity(Line(0, 0, 0, 10, 10, 0));
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(0, 5), 1.0, out _));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(5, 5), 20.0, out _));
        }

        [Fact]
        public void ClosingAnOpenPolylineInsideTheBlockAfterANoAnswerMakesTheNextCallFindIt()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, false);
            inner.AppendEntity(pocket);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");
            var cursor = new GeoPoint2(0, 5);

            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            pocket.Closed = true;
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out GeoPoint2 closed));
            Assert.True(closed.IsEqualTo(CentroidOfPlaced(pocket, reference.BlockTransform), Tol));

            pocket.Closed = false;
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));
        }

        [Fact]
        public void AppendingAClosedPolylineToANestedBlockAfterANoAnswerMakesTheNextCallFindIt()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            inner.AppendEntity(Line(0, 0, 0, 10, 0, 0));
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");
            var cursor = new GeoPoint2(0, 5);

            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out GeoPoint2 found));
            Assert.True(found.IsEqualTo(CentroidOfPlaced(pocket, reference.BlockTransform), Tol));
        }

        [Fact]
        public void HidingErasingAndShowingTheClosedPolylineAfterACallChangesWhatTheNextCallFinds()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, true);
            DxfPolyline second = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");
            var cursor = new GeoPoint2(0, 5);

            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            pocket.Visible = false;
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            pocket.Visible = true;
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            pocket.Erase();
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));

            inner.AppendEntity(second);
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 1.0, out _));
        }

        [Fact]
        public void MovingTheClosedPolylineAfterACallMakesTheNextCallFindItWhereItIsNow()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            outer.AppendEntity(new DxfBlockReference(new GeoPoint3(0, 0, 0), inner));
            var reference = new DxfBlockReference(new GeoPoint3(0, 0, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(0, 5), 1.0, out _));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(100, 5), 1.0, out _));

            pocket.TransformBy(GeoTransform3.Translation(new GeoVector3(100, 0, 0)));

            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(0, 5), 1.0, out _));
            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(100, 5), 1.0, out GeoPoint2 found));
            Assert.True(found.IsEqualTo(CentroidOfPlaced(pocket, reference.BlockTransform), Tol));
        }

        // A square 10 across whose lower side is a half circle: the distance from a point to its boundary, by sampling the arc.
        private static double DistanceToBoundary(DxfPolyline polyline, GeoPoint2 at)
        {
            double best = double.PositiveInfinity;
            int n = polyline.NumberOfVertices;

            for (int i = 0; i < n; i++)
            {
                GeoPoint3 p0 = polyline.GetPoint3dAt(i);
                GeoPoint3 p1 = polyline.GetPoint3dAt((i + 1) % n);
                double bulge = polyline.GetBulgeAt(i);
                double dx = p1.X - p0.X;
                double dy = p1.Y - p0.Y;
                double length = Math.Sqrt(dx * dx + dy * dy);
                var samples = new List<GeoPoint2>();

                if (Math.Abs(bulge) < 1e-12)
                {
                    samples.Add(new GeoPoint2(p0.X, p0.Y));
                    samples.Add(new GeoPoint2(p1.X, p1.Y));
                }
                else
                {
                    double centreAlong = length * (1 - bulge * bulge) / (4 * bulge);
                    double radius = length * (1 + bulge * bulge) / (4 * Math.Abs(bulge));
                    double cx = (p0.X + p1.X) / 2 - dy / length * centreAlong;
                    double cy = (p0.Y + p1.Y) / 2 + dx / length * centreAlong;
                    double start = Math.Atan2(p0.Y - cy, p0.X - cx);
                    double sweep = 4 * Math.Atan(bulge);

                    for (int k = 0; k <= 400; k++)
                    {
                        double angle = start + sweep * k / 400.0;
                        samples.Add(new GeoPoint2(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
                    }
                }

                for (int k = 0; k + 1 < samples.Count; k++)
                {
                    GeoVector2 along = samples[k + 1] - samples[k];
                    double len2 = along.X * along.X + along.Y * along.Y;
                    double t =
                        len2 <= 1e-18
                            ? 0.0
                            : Math.Max(
                                0.0,
                                Math.Min(
                                    1.0,
                                    ((at.X - samples[k].X) * along.X + (at.Y - samples[k].Y) * along.Y) / len2
                                )
                            );
                    GeoPoint2 foot = samples[k] + along * t;
                    best = Math.Min(best, (at - foot).Length);
                }
            }

            return best;
        }

        private static void PlaceLeaves(DxfBlockReference reference, GeoTransform3 placing, List<DxfPolyline> closed)
        {
            foreach (DxfEntity inside in reference.BlockTableRecord)
            {
                if (inside is DxfBlockReference nested)
                {
                    PlaceLeaves(nested, placing.Multiply(nested.BlockTransform), closed);
                }
                else if (inside is DxfPolyline polyline && polyline.Closed)
                {
                    closed.Add((DxfPolyline)polyline.GetTransformedCopy(placing));
                }
            }
        }

        [Fact]
        public void TheCentroidThroughBlocksTurnedScaledAndMirroredIsTheOneASearchOfEveryPolylineGives()
        {
            var random = new Random(7);
            var db = new DxfDatabase("AC1027");
            var leaf = new DxfBlockTableRecord { Name = "LEAF" };
            var mid = new DxfBlockTableRecord { Name = "MID" };
            var top = new DxfBlockTableRecord { Name = "TOP" };
            db.BlockTable.Add(leaf);
            db.BlockTable.Add(mid);
            db.BlockTable.Add(top);
            leaf.AppendEntity(Pocket(0, 0, true));
            leaf.AppendEntity(Pocket(30, 0, false));
            leaf.AppendEntity(Line(0, 20, 0, 40, 25, 0));
            var noPolylines = new DxfBlockTableRecord { Name = "PLAIN" };
            db.BlockTable.Add(noPolylines);
            noPolylines.AppendEntity(Line(0, 0, 0, 5, 5, 0));
            noPolylines.AppendEntity(Pocket(60, 0, false));

            DxfBlockReference Turned(GeoPoint3 at, DxfBlockTableRecord record)
            {
                double scale = 0.5 + random.NextDouble() * 1.5;
                bool mirrored = random.Next(3) == 0;
                return new DxfBlockReference(at, record)
                {
                    Rotation = random.NextDouble() * 2 * Math.PI,
                    ScaleFactors = new GeoVector3(mirrored ? -scale : scale, scale, scale),
                };
            }

            for (int i = 0; i < 6; i++)
            {
                mid.AppendEntity(Turned(new GeoPoint3(i * 100, 0, 0), leaf));
                mid.AppendEntity(Turned(new GeoPoint3(i * 100, 80, 0), noPolylines));
            }

            for (int j = 0; j < 4; j++)
            {
                top.AppendEntity(Turned(new GeoPoint3(j * 2000, 0, 0), mid));
            }

            DxfBlockReference reference = Turned(new GeoPoint3(500, -300, 0), top);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            var polylines = new List<DxfPolyline>();
            PlaceLeaves(reference, reference.BlockTransform, polylines);
            Assert.Equal(24, polylines.Count);
            int found = 0;
            const double aperture = 1.0;

            for (int trial = 0; trial < 120; trial++)
            {
                GeoPoint2 cursor;

                if (trial % 4 == 3)
                {
                    cursor = new GeoPoint2(random.NextDouble() * 12000 - 2000, random.NextDouble() * 4000 - 2000);
                }
                else
                {
                    // Off the third side (the straight one across the top) of a polyline, 0.3 outside it.
                    DxfPolyline target = polylines[random.Next(polylines.Count)];
                    GeoPoint3 a = target.GetPoint3dAt(2);
                    GeoPoint3 b = target.GetPoint3dAt(3);
                    GeoPoint3 inside = target.GetPoint3dAt(0);
                    var side = new GeoPoint2((a.X + b.X) / 2, (a.Y + b.Y) / 2);
                    GeoVector2 outward = side - new GeoPoint2(inside.X, inside.Y);
                    cursor = side + outward * (0.3 / outward.Length);
                }

                DxfPolyline expected = null;
                double nearest = aperture + 1e-6;

                foreach (DxfPolyline candidate in polylines)
                {
                    double distance = DistanceToBoundary(candidate, cursor);

                    if (distance <= nearest)
                    {
                        nearest = distance;
                        expected = candidate;
                    }
                }

                bool got = CadCommands.TryBlockBulgeCentroid(reference, cursor, aperture, out GeoPoint2 centroid);
                Assert.True(got == (expected != null), "trial " + trial + " at " + cursor);

                if (expected != null)
                {
                    Assert.True(DisplaySnapMeta.TryEntityBulgeCentroid(expected, out GeoPoint2 want));
                    Assert.True(centroid.IsEqualTo(want, Tol), "trial " + trial + ": " + centroid + " not " + want);
                    found++;
                }
            }

            Assert.True(found >= 80, "the trials should mostly find a polyline: " + found);
        }

        // A MINSERT in a block draws its block in every cell, and the Geometric Center of each is found, as at AutoCAD.

        [Fact]
        public void EveryCellOfAnArrayInABlockGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 2, 2, 50.0, 40.0);
            outer.AppendEntity(array);
            var reference = new DxfBlockReference(new GeoPoint3(100, 200, 0), outer) { Rotation = 0.4 };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            GeoPoint2 firstCell = CentroidOfPlaced(pocket, array.BlockTransform);

            for (int row = 0; row < 2; row++)
            {
                for (int column = 0; column < 2; column++)
                {
                    var offset = new GeoVector3(column * 50.0, row * 40.0, 0);
                    GeoPoint3 centre = reference.BlockTransform.Transform(
                        new GeoPoint3(firstCell.X + offset.X, firstCell.Y + offset.Y, 0)
                    );
                    GeoPoint3 onEdge = reference.BlockTransform.Transform(new GeoPoint3(offset.X, 5 + offset.Y, 0));

                    Assert.True(
                        CadCommands.TryBlockBulgeCentroid(
                            reference,
                            new GeoPoint2(onEdge.X, onEdge.Y),
                            0.5,
                            out GeoPoint2 found
                        ),
                        "cell " + column + ", " + row
                    );
                    Assert.True(
                        found.IsEqualTo(new GeoPoint2(centre.X, centre.Y), Tol),
                        "cell " + column + ", " + row + ": " + found
                    );
                }
            }

            GeoPoint3 between = reference.BlockTransform.Transform(new GeoPoint3(30, 5, 0));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(between.X, between.Y), 0.5, out _));
        }

        [Fact]
        public void EveryCellOfATurnedArrayInABlockGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);

            // Turned a quarter, the array's columns run up the plan: the second cell stands 50 above the first.
            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 2, 1, 50.0, 40.0) { Rotation = Math.PI / 2 };
            outer.AppendEntity(array);
            var reference = new DxfBlockReference(new GeoPoint3(-30, 10, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            GeoPoint2 firstCell = CentroidOfPlaced(pocket, array.BlockTransform);

            // The left side of the pocket, turned a quarter, lies along the plan's X axis, 5 along it.
            for (int column = 0; column < 2; column++)
            {
                var cursor = new GeoPoint2(-30 - 5, 10 + column * 50.0);
                var expected = new GeoPoint2(-30 + firstCell.X, 10 + firstCell.Y + column * 50.0);

                Assert.True(
                    CadCommands.TryBlockBulgeCentroid(reference, cursor, 0.5, out GeoPoint2 found),
                    "cell " + column
                );
                Assert.True(found.IsEqualTo(expected, Tol), "cell " + column + ": " + found);
            }
        }

        [Fact]
        public void ABlockHoldingACircleUnderAScaleAfterATurnStillGivesTheCentroidOfItsSquare()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);

            // A square 10 across, with no arc, so that it can be sheared.
            var pocket = new DxfPolyline();
            pocket.AddVertexAt(0, new GeoPoint2(0, 0), 0.0, 0.0, 0.0);
            pocket.AddVertexAt(1, new GeoPoint2(10, 0), 0.0, 0.0, 0.0);
            pocket.AddVertexAt(2, new GeoPoint2(10, 10), 0.0, 0.0, 0.0);
            pocket.AddVertexAt(3, new GeoPoint2(0, 10), 0.0, 0.0, 0.0);
            pocket.Closed = true;
            inner.AppendEntity(pocket);

            // A circle cannot be given a box once the scale of the outer reference follows the turn of the inner one.
            inner.AppendEntity(new DxfCircle(new GeoPoint3(30, 0, 0), new GeoVector3(0, 0, 1), 4.0));
            var turned = new DxfBlockReference(new GeoPoint3(5, 5, 0), inner) { Rotation = 0.5 };
            outer.AppendEntity(turned);
            var reference = new DxfBlockReference(new GeoPoint3(100, 200, 0), outer)
            {
                ScaleFactors = new GeoVector3(2.0, 1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            GeoTransform3 placing = reference.BlockTransform.Multiply(turned.BlockTransform);
            GeoPoint2 expected = CentroidOfPlaced(pocket, placing);
            GeoPoint2 cursor = OnBoundary(placing, 0, 5);

            Assert.True(CadCommands.TryBlockBulgeCentroid(reference, cursor, 0.5, out GeoPoint2 found));
            Assert.True(found.IsEqualTo(expected, Tol));
        }

        // An array placed straight in the drawing, or in a block, turned, in a reference turned and scaled: every cell's pocket.

        private static void AssertEveryCellGivesItsPocket(
            DxfBlockReference reference,
            DxfMInsertBlock array,
            DxfPolyline pocket,
            int columns,
            int rows,
            double columnSpacing,
            double rowSpacing,
            GeoTransform3 outside
        )
        {
            GeoPoint2 firstCell = CentroidOfPlaced(pocket, array.BlockTransform);
            double cos = Math.Cos(array.Rotation);
            double sin = Math.Sin(array.Rotation);
            GeoPoint3 edge = array.BlockTransform.Transform(new GeoPoint3(0, 5, 0));

            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    double dx = column * columnSpacing;
                    double dy = row * rowSpacing;
                    double moveX = dx * cos - dy * sin;
                    double moveY = dx * sin + dy * cos;
                    GeoPoint3 cursor = outside.Transform(new GeoPoint3(edge.X + moveX, edge.Y + moveY, 0));
                    GeoPoint3 centre = outside.Transform(new GeoPoint3(firstCell.X + moveX, firstCell.Y + moveY, 0));

                    Assert.True(
                        CadCommands.TryBlockBulgeCentroid(
                            reference,
                            new GeoPoint2(cursor.X, cursor.Y),
                            0.5,
                            out GeoPoint2 found
                        ),
                        "cell " + column + ", " + row
                    );
                    Assert.True(
                        found.IsEqualTo(new GeoPoint2(centre.X, centre.Y), Tol),
                        "cell " + column + ", " + row + ": " + found
                    );
                }
            }

            // Between the cells, and well off the array, there is none.
            GeoPoint3 between = outside.Transform(
                new GeoPoint3(edge.X + columnSpacing / 2, edge.Y + rowSpacing / 2, 0)
            );
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(between.X, between.Y), 0.5, out _));
            Assert.False(CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(1e6, -1e6), 0.5, out _));
        }

        [Fact]
        public void EveryCellOfAnArrayPlacedInTheDrawingGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            db.BlockTable.Add(inner);
            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            var array = new DxfMInsertBlock(new GeoPoint3(100, 200, 0), inner, 7, 4, 35.0, 45.0) { Rotation = 0.7 };
            db.ModelSpace.AppendEntity(array);
            CadDocument.From(db, "pfs2-gce.dxf");

            AssertEveryCellGivesItsPocket(array, array, pocket, 7, 4, 35.0, 45.0, GeoTransform3.Identity);
        }

        [Fact]
        public void EveryCellOfATurnedArrayInATurnedAndScaledReferenceGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            DxfPolyline pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            var array = new DxfMInsertBlock(new GeoPoint3(10, -5, 0), inner, 6, 5, 40.0, 30.0) { Rotation = -0.5 };
            outer.AppendEntity(array);
            var reference = new DxfBlockReference(new GeoPoint3(-300, 80, 0), outer)
            {
                Rotation = 0.9,
                ScaleFactors = new GeoVector3(1.5, 1.5, 1.5),
            };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");

            AssertEveryCellGivesItsPocket(reference, array, pocket, 6, 5, 40.0, 30.0, reference.BlockTransform);
        }

        private static DxfBlockReference MirroredReferenceOfArray(
            DxfDatabase db,
            short columns,
            short rows,
            double columnSpacing,
            double rowSpacing,
            out DxfMInsertBlock array,
            out DxfPolyline pocket
        )
        {
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(inner);
            db.BlockTable.Add(outer);
            pocket = Pocket(0, 0, true);
            inner.AppendEntity(pocket);
            array = new DxfMInsertBlock(new GeoPoint3(10, -5, 0), inner, columns, rows, columnSpacing, rowSpacing)
            {
                Rotation = 0.3,
            };
            outer.AppendEntity(array);
            var reference = new DxfBlockReference(new GeoPoint3(500, 80, 0), outer)
            {
                Rotation = 0.6,
                ScaleFactors = new GeoVector3(-1.0, 1.0, 1.0),
            };
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-gce.dxf");
            return reference;
        }

        [Fact]
        public void EveryCellOfAnArrayWithNegativeColumnSpacingInAMirroredReferenceGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            DxfBlockReference reference = MirroredReferenceOfArray(
                db,
                5,
                3,
                -40.0,
                35.0,
                out DxfMInsertBlock array,
                out DxfPolyline pocket
            );

            AssertEveryCellGivesItsPocket(reference, array, pocket, 5, 3, -40.0, 35.0, reference.BlockTransform);
        }

        [Fact]
        public void EveryCellOfAOneRowArrayInAMirroredReferenceGivesTheCentroidOfThePocketInThatCell()
        {
            var db = new DxfDatabase("AC1027");
            DxfBlockReference reference = MirroredReferenceOfArray(
                db,
                6,
                1,
                -30.0,
                0.0,
                out DxfMInsertBlock array,
                out DxfPolyline pocket
            );

            AssertEveryCellGivesItsPocket(reference, array, pocket, 6, 1, -30.0, 0.0, reference.BlockTransform);
        }

        [Fact]
        public void AnApertureOfInfinityOrOfDoubleMaxValueGivesTheSameCentroidAsOneOfAMillion()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "INNER" };
            db.BlockTable.Add(inner);
            inner.AppendEntity(Pocket(0, 0, true));
            var array = new DxfMInsertBlock(new GeoPoint3(100, 200, 0), inner, 20, 20, 35.0, 45.0) { Rotation = 0.4 };
            db.ModelSpace.AppendEntity(array);
            CadDocument.From(db, "pfs2-gce.dxf");
            var cursor = new GeoPoint2(100 + 35.0 * 7 + 1, 200 + 45.0 * 11 + 6);

            Assert.True(CadCommands.TryBlockBulgeCentroid(array, cursor, 1E6, out GeoPoint2 expected));

            foreach (double aperture in new[] { double.PositiveInfinity, double.MaxValue, 1E306 })
            {
                Assert.True(
                    CadCommands.TryBlockBulgeCentroid(array, cursor, aperture, out GeoPoint2 found),
                    "aperture " + aperture
                );
                Assert.True(found.IsEqualTo(expected, Tol), "aperture " + aperture + ": " + found);
            }
        }

        // The Insertion snap over a reference that draws many items and has many points.

        [Fact]
        public void TheInsertionOfTheReferenceWhoseItemIsNearestWinsHoweverTheItemsAreOrdered()
        {
            foreach (bool nearerFirst in new[] { false, true })
            {
                var db = new DxfDatabase("AC1027");

                // Two references over the cursor at (50, 0), far from both insertion points; the lines of A lie 0.5, 0.1 and 0.4 off
                // it and those of B 0.3, 0.2 and 0.35 off it, so that A is the nearest and B the one whose first line is nearer.
                double[] offsetsA = nearerFirst ? new[] { 0.1, 0.5, 0.4 } : new[] { 0.5, 0.4, 0.1 };
                double[] offsetsB = nearerFirst ? new[] { 0.3, 0.2, 0.35 } : new[] { 0.35, 0.3, 0.2 };
                var a = new DxfBlockTableRecord { Name = "A" };
                var b = new DxfBlockTableRecord { Name = "B" };
                db.BlockTable.Add(a);
                db.BlockTable.Add(b);

                foreach (double offset in offsetsA)
                {
                    a.AppendEntity(Line(0, offset - 100, 0, 100, offset - 100, 0));
                }

                foreach (double offset in offsetsB)
                {
                    b.AppendEntity(Line(0, -offset - 200, 0, 100, -offset - 200, 0));
                }

                var referenceB = new DxfBlockReference(new GeoPoint3(0, 200, 0), b);
                var referenceA = new DxfBlockReference(new GeoPoint3(0, 100, 0), a);
                db.ModelSpace.AppendEntity(nearerFirst ? referenceA : referenceB);
                db.ModelSpace.AppendEntity(nearerFirst ? referenceB : referenceA);
                CadDocument doc = CadDocument.From(db, "pfs2-ins.dxf");

                CadSnapResult result = SnapOf(doc, CadSnapModes.Insertion)
                    .Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(50, 0), 1.0);

                Assert.Equal(CadSnapKind.Insertion, result.Kind);
                Assert.Equal(referenceA.Handle, result.Handle);
                Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 100), Tol));
            }
        }

        [Fact]
        public void TheInsertionPointsOfOneReferenceAreOfferedOnceWhateverNumberOfItemsItDraws()
        {
            CadDocument doc = HeavyDrawing(true, 1000, false, out DxfBlockReference heavy);

            // Far from the reference's own point (0, 0) and the attribute points beside it, over a line of a nested leaf.
            CadSnapResult result = SnapOf(doc, CadSnapModes.Insertion)
                .Snap(doc.GetPickIndex(doc.ModelSpace), new GeoPoint2(107.5, 100 + 7.5 * 5.0 / 15.0), 30.0);

            Assert.Equal(CadSnapKind.Insertion, result.Kind);
            Assert.Equal(heavy.Handle, result.Handle);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol), "the point chosen was " + result.Point);
        }
    }

    /// <summary>
    /// The first Intersection snap, the Geometric Center and the Insertion over a reference of a block of about 20 000
    /// entities nested two deep, timed. They sit in <see cref="ViewerSpeedCollection"/>, which runs alone.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class Pfs2SnapHeavyBlockSpeedTests
    {
        private static readonly Tolerance Tol = new Tolerance(1e-6, 1e-6);
        private readonly ITestOutputHelper _output;

        public Pfs2SnapHeavyBlockSpeedTests(ITestOutputHelper output)
        {
            _output = output;

            // The code of the three snaps is compiled before anything is timed, with a block of a few entities.
            CadDocument small = Pfs2SnapHeavyBlockTests.HeavyDrawing(true, 2, true, out _);

            foreach (
                CadSnapModes modes in new[]
                {
                    CadSnapModes.Intersection,
                    CadSnapModes.GeometricCenter,
                    CadSnapModes.Insertion,
                }
            )
            {
                SnapOf(small, modes).Snap(small.GetPickIndex(small.ModelSpace), new GeoPoint2(0.3, 0.2), 5.0);
            }
        }

        private static ObjectSnap SnapOf(CadDocument doc, CadSnapModes modes) =>
            new ObjectSnap(Tol)
            {
                IsOn = true,
                Modes = modes,
                EntityOf = doc.FindEntity,
                Document = doc,
            };

        private double Ms(
            string what,
            CadDocument doc,
            CadSnapModes modes,
            GeoPoint2 at,
            double aperture,
            out CadSnapResult result
        )
        {
            ObjectSnap snap = SnapOf(doc, modes);
            PickIndex pick = doc.GetPickIndex(doc.ModelSpace);
            var watch = Stopwatch.StartNew();
            result = snap.Snap(pick, at, aperture);
            double ms = watch.Elapsed.TotalMilliseconds;
            _output.WriteLine(what + ": " + ms.ToString("F1", CultureInfo.InvariantCulture) + " ms");
            return ms;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheFirstIntersectionSnapAtACrossingInsideAHeavyBlockTakesUnder50Milliseconds()
        {
            CadDocument doc = Pfs2SnapHeavyBlockTests.HeavyDrawing(false, 1000, false, out DxfBlockReference heavy);
            double cold = Ms(
                "cold Intersection",
                doc,
                CadSnapModes.Intersection,
                new GeoPoint2(0.3, 0.2),
                5.0,
                out CadSnapResult result
            );

            Assert.Equal(CadSnapKind.Intersection, result.Kind);
            Assert.True(result.Point.IsEqualTo(new GeoPoint2(0, 0), Tol));
            Assert.Equal(heavy.Handle, result.Handle);
            Assert.True(cold < 50.0, "the cold snap took " + cold.ToString("F1", CultureInfo.InvariantCulture) + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGeometricCenterCallOverAHeavyBlockWithNoClosedPolylineTakesUnder50Milliseconds()
        {
            CadDocument doc = Pfs2SnapHeavyBlockTests.HeavyDrawing(false, 3000, false, out DxfBlockReference heavy);
            double first = Ms(
                "GeometricCenter, first",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(0.3, 0.2),
                5.0,
                out CadSnapResult result
            );
            double second = Ms(
                "GeometricCenter, second",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(0.3, 0.2),
                5.0,
                out _
            );

            var watch = Stopwatch.StartNew();
            bool found = CadCommands.TryBlockBulgeCentroid(heavy, new GeoPoint2(0.3, 0.2), 5.0, out _);
            double direct = watch.Elapsed.TotalMilliseconds;
            _output.WriteLine("TryBlockBulgeCentroid: " + direct.ToString("F1", CultureInfo.InvariantCulture) + " ms");
            Assert.False(found);
            Assert.True(
                direct < 50.0,
                "the direct call took " + direct.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );

            Assert.Equal(CadSnapKind.None, result.Kind);
            Assert.True(
                first < 50.0,
                "the first call took " + first.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
            Assert.True(
                second < 50.0,
                "the second call took " + second.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGeometricCenterCallOverAHeavyBlockWhoseLeavesHoldClosedPolylinesFarOffTakesUnder50Milliseconds()
        {
            CadDocument doc = Pfs2SnapHeavyBlockTests.HeavyDrawing(false, 3000, true, out DxfBlockReference heavy);
            double first = Ms(
                "GeometricCenter with closed polylines, first",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(0.3, 0.2),
                5.0,
                out CadSnapResult result
            );
            double second = Ms(
                "GeometricCenter with closed polylines, second",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(0.3, 0.2),
                5.0,
                out _
            );

            Assert.Equal(CadSnapKind.None, result.Kind);
            Assert.False(CadCommands.TryBlockBulgeCentroid(heavy, new GeoPoint2(0.3, 0.2), 5.0, out _));
            Assert.True(
                first < 50.0,
                "the first call took " + first.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
            Assert.True(
                second < 50.0,
                "the second call took " + second.ToString("F1", CultureInfo.InvariantCulture) + " ms"
            );
        }

        // A block of 50 closed pockets, to be drawn by an array of columns by rows cells 200 apart (pockets 10 across).
        private static DxfBlockTableRecord FiftyPockets(DxfDatabase db)
        {
            var inner = new DxfBlockTableRecord { Name = "PADS" };
            db.BlockTable.Add(inner);

            for (int i = 0; i < 50; i++)
            {
                double x = (i % 10) * 15.0;
                double y = (i / 10) * 15.0;
                var pocket = new DxfPolyline();
                pocket.AddVertexAt(0, new GeoPoint2(x, y), 0.0, 0.0, 0.0);
                pocket.AddVertexAt(1, new GeoPoint2(x + 10, y), 1.0, 0.0, 0.0);
                pocket.AddVertexAt(2, new GeoPoint2(x + 10, y + 10), 0.0, 0.0, 0.0);
                pocket.AddVertexAt(3, new GeoPoint2(x, y + 10), 0.0, 0.0, 0.0);
                pocket.Closed = true;
                inner.AppendEntity(pocket);
            }

            return inner;
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGeometricCenterCallOverALargeArrayInTheDrawingTakesUnder50Milliseconds()
        {
            var db = new DxfDatabase("AC1027");
            DxfBlockTableRecord inner = FiftyPockets(db);
            var array = new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 300, 300, 200.0, 200.0);
            db.ModelSpace.AppendEntity(array);
            CadDocument.From(db, "pfs2-array.dxf");

            // Far from every cell, then on the left side of a pocket far along the array, then in the gap between cells.
            var watch = Stopwatch.StartNew();
            bool far = CadCommands.TryBlockBulgeCentroid(array, new GeoPoint2(-5000, -5000), 1.0, out _);
            double farMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            bool on = CadCommands.TryBlockBulgeCentroid(
                array,
                new GeoPoint2(200.0 * 123, 200.0 * 211 + 5),
                1.0,
                out GeoPoint2 found
            );
            double onMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            bool gap = CadCommands.TryBlockBulgeCentroid(
                array,
                new GeoPoint2(200.0 * 50 + 100, 200.0 * 50 + 100),
                1.0,
                out _
            );
            double gapMs = watch.Elapsed.TotalMilliseconds;
            _output.WriteLine(
                "array in the drawing: far "
                    + farMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, on "
                    + onMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, gap "
                    + gapMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms"
            );

            Assert.False(far);
            Assert.True(on);
            Assert.False(gap);
            Assert.True(
                found.X > 200.0 * 123
                    && found.X < 200.0 * 123 + 10
                    && found.Y > 200.0 * 211
                    && found.Y < 200.0 * 211 + 10
            );
            Assert.True(
                farMs < 50.0 && onMs < 50.0 && gapMs < 50.0,
                "far " + farMs + ", on " + onMs + ", gap " + gapMs + " ms"
            );
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGeometricCenterCallOverALargeArrayInABlockTakesUnder50Milliseconds()
        {
            var db = new DxfDatabase("AC1027");
            DxfBlockTableRecord inner = FiftyPockets(db);
            var outer = new DxfBlockTableRecord { Name = "OUTER" };
            db.BlockTable.Add(outer);
            outer.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 300, 300, 200.0, 200.0));
            var reference = new DxfBlockReference(new GeoPoint3(1000, 2000, 0), outer);
            db.ModelSpace.AppendEntity(reference);
            CadDocument.From(db, "pfs2-array.dxf");

            var watch = Stopwatch.StartNew();
            bool far = CadCommands.TryBlockBulgeCentroid(reference, new GeoPoint2(-5000, -5000), 1.0, out _);
            double farMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart();
            bool on = CadCommands.TryBlockBulgeCentroid(
                reference,
                new GeoPoint2(1000 + 200.0 * 123, 2000 + 200.0 * 211 + 5),
                1.0,
                out GeoPoint2 found
            );
            double onMs = watch.Elapsed.TotalMilliseconds;
            _output.WriteLine(
                "array in a block: far "
                    + farMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms, on "
                    + onMs.ToString("F1", CultureInfo.InvariantCulture)
                    + " ms"
            );

            Assert.False(far);
            Assert.True(on);
            Assert.True(found.X > 1000 + 200.0 * 123 && found.X < 1000 + 200.0 * 123 + 10);
            Assert.True(farMs < 50.0 && onMs < 50.0, "far " + farMs + ", on " + onMs + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheGeometricCenterSnapOverALargeArrayInTheDrawingTakesUnder50Milliseconds()
        {
            var db = new DxfDatabase("AC1027");
            var inner = new DxfBlockTableRecord { Name = "PADS" };
            db.BlockTable.Add(inner);

            for (int i = 0; i < 5; i++)
            {
                var pocket = new DxfPolyline();
                pocket.AddVertexAt(0, new GeoPoint2(i * 15, 0), 0.0, 0.0, 0.0);
                pocket.AddVertexAt(1, new GeoPoint2(i * 15 + 10, 0), 1.0, 0.0, 0.0);
                pocket.AddVertexAt(2, new GeoPoint2(i * 15 + 10, 10), 0.0, 0.0, 0.0);
                pocket.AddVertexAt(3, new GeoPoint2(i * 15, 10), 0.0, 0.0, 0.0);
                pocket.Closed = true;
                inner.AppendEntity(pocket);
            }

            db.ModelSpace.AppendEntity(new DxfMInsertBlock(new GeoPoint3(0, 0, 0), inner, 100, 100, 30.0, 30.0));
            CadDocument doc = CadDocument.From(db, "pfs2-array.dxf");

            double ms = Ms(
                "Geometric Center over an array of 100 by 100",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(1500, 1500),
                1.0,
                out _
            );
            double again = Ms(
                "Geometric Center over an array of 100 by 100, again",
                doc,
                CadSnapModes.GeometricCenter,
                new GeoPoint2(1503, 1502),
                1.0,
                out _
            );

            Assert.True(ms < 50.0 && again < 50.0, "the snap took " + ms + " and then " + again + " ms");
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void TheInsertionSnapOverAHeavyBlockWithManyPointsTakesUnder50Milliseconds()
        {
            CadDocument doc = Pfs2SnapHeavyBlockTests.HeavyDrawing(true, 1000, false, out DxfBlockReference heavy);

            // The aperture takes in every item of the reference; the cursor is on a line of one of the nested leaves.
            var at = new GeoPoint2(107.5, 100 + 7.5 * 5.0 / 15.0);
            Ms("Insertion, first", doc, CadSnapModes.Insertion, at, 2000.0, out CadSnapResult first);
            double warm = Ms("Insertion, second", doc, CadSnapModes.Insertion, at, 2000.0, out CadSnapResult second);

            Assert.Equal(CadSnapKind.Insertion, first.Kind);
            Assert.Equal(heavy.Handle, first.Handle);
            Assert.Equal(first.Point, second.Point);
            Assert.True(warm < 50.0, "the snap took " + warm.ToString("F1", CultureInfo.InvariantCulture) + " ms");
        }
    }
}
