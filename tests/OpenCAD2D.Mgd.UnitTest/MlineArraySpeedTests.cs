using System;
using System.Collections.Generic;
using System.Diagnostics;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using GeometryHelper.UnitTest;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;
using Xunit.Abstractions;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// 1,000 multilines and an array of 10,000 items through the wrappers against the app's own way, run in turns: the
    /// medians of five, each on a new drawing. A transaction costs more than the app's one edit: 1.3 to 1.5 times were
    /// measured, and twice is where this fails.
    /// </summary>
    [Collection(ViewerSpeedCollection.Name)]
    public sealed class MlineArraySpeedTests
    {
        private const int Runs = 5;

        private readonly ITestOutputHelper _output;

        public MlineArraySpeedTests(ITestOutputHelper output) => _output = output;

        private static (CadDocument, Database) Drawing()
        {
            var database = new DxfDatabase("AC1032");
            database.AddMlineStyle("Standard", new DxfMlineStyleSettings());
            CadDocument document = CadDocument.From(database);
            return (document, Database.Of(document));
        }

        private void Compare(string what, Func<Action> ours, Func<Action> app)
        {
            var mine = new List<double>();
            var theirs = new List<double>();
            ours()();
            app()();

            for (int run = 0; run < Runs; run++)
            {
                Action library = app();
                var clock = Stopwatch.StartNew();
                library();
                theirs.Add(clock.Elapsed.TotalMilliseconds);
                Action wrapped = ours();
                clock.Restart();
                wrapped();
                mine.Add(clock.Elapsed.TotalMilliseconds);
            }

            mine.Sort();
            theirs.Sort();
            _output.WriteLine(
                $"{what}: {mine[Runs / 2]:F1} ms through the wrappers, {theirs[Runs / 2]:F1} ms through the app"
            );
            Assert.True(mine[Runs / 2] <= (2.0 * theirs[Runs / 2]) + 50, what + " " + mine[Runs / 2]);
        }

        [Fact]
        [Trait("Category", "Timing")]
        public void AThousandMultilinesAreNotSlowerThanTheApps() =>
            Compare(
                "1,000 multilines",
                () =>
                {
                    (_, Database db) = Drawing();
                    return () =>
                    {
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                        var space = (BlockTableRecord)
                            tr.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                        ObjectId style = db.CmlstyleID;

                        for (int i = 0; i < 1000; i++)
                        {
                            var line = new Mline { Style = style, Normal = Vector3d.ZAxis };
                            line.AppendSegment(new Point3d(0, i * 10, 0));
                            line.AppendSegment(new Point3d(100, i * 10, 0));
                            line.AppendSegment(new Point3d(100, (i * 10) + 5, 0));
                            space.AppendEntity(line);
                            tr.AddNewlyCreatedDBObject(line, true);
                        }

                        tr.Commit();
                    };
                },
                () =>
                {
                    (CadDocument document, _) = Drawing();
                    return () => document.ApplyEdit("MLINE", null, scope =>
                        {
                            var style = (DxfMlineStyle)document.Database.CmlstyleID;

                            for (int i = 0; i < 1000; i++)
                            {
                                var builder = new DxfMlineBuilder(style) { Justification = DxfMlineJustification.Zero };
                                builder.Points.Add(new GeoPoint3(0, i * 10, 0));
                                builder.Points.Add(new GeoPoint3(100, i * 10, 0));
                                builder.Points.Add(new GeoPoint3(100, (i * 10) + 5, 0));
                                scope.Append(document.ModelSpace, builder.Build());
                            }
                        });
                }
            );

        [Fact]
        [Trait("Category", "Timing")]
        public void AnArrayOfTenThousandItemsIsNotSlowerThanTheApps() =>
            Compare(
                "array of 10,000 items made and changed",
                () =>
                {
                    (_, Database db) = Drawing();
                    ObjectId circle;

                    using (Transaction tr = db.TransactionManager.StartTransaction())
                    {
                        var table = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                        var space = (BlockTableRecord)
                            tr.GetObject(table[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
                        var made = new Circle(Point3d.Origin, Vector3d.ZAxis, 2);
                        circle = space.AppendEntity(made);
                        tr.AddNewlyCreatedDBObject(made, true);
                        tr.Commit();
                    }

                    return () =>
                    {
                        using Transaction tr = db.TransactionManager.StartTransaction();
                        AssocArray array = AssocArray.CreateArray(
                            new ObjectIdCollection { circle },
                            new VertexRef(Point3d.Origin),
                            new AssocArrayRectangularParameters(20, 30, 1, 100, 100, 1, 0, 90)
                        );
                        var parameters = (AssocArrayRectangularParameters)array.GetParameters();
                        parameters.ColumnSpacing = 25;
                        parameters.Commit();
                        tr.Commit();
                    };
                },
                () =>
                {
                    (CadDocument document, _) = Drawing();
                    var circle = new DxfCircle(GeoPoint3.Origin, GeoVector3.ZAxis, 2);
                    document.ApplyEdit("CIRCLE", null, scope => scope.Append(document.ModelSpace, circle));

                    return () =>
                    {
                        string handle = null;
                        document.ApplyEdit("ARRAYRECT", null, scope => handle = CadArrays
                                .Make(
                                    scope,
                                    document.ModelSpace,
                                    new CadAssocArray
                                    {
                                        Kind = CadArrayKind.Rectangular,
                                        Columns = 100,
                                        Rows = 100,
                                        ColumnSpacing = 20,
                                        RowSpacing = 30,
                                    },
                                    new DxfEntity[] { circle },
                                    null
                                )
                                .Handle);
                        CadArrays.Edit(document, handle, array => array.ColumnSpacing = 25);
                    };
                }
            );
    }
}
