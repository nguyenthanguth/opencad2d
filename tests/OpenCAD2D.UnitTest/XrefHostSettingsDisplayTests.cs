using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What an attached drawing takes from the drawing that shows it, as AutoCAD 2021 plots it: the annotation scale and
    /// ANNOALLVISIBLE, the linetype scale of model space, PDMODE, PDSIZE, FILLMODE and QTEXTMODE.
    /// </summary>
    public sealed class XrefHostSettingsDisplayTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "d1-xref-" + Guid.NewGuid().ToString("N"));

        public XrefHostSettingsDisplayTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private static DxfAnnotationScale Scale(DxfDatabase database, string name) =>
            (DxfAnnotationScale)
                database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").GetContext(name);

        // "ABC", 5 high at 1:1 and shown at 1:2 too, and "ONE" shown at 1:1 alone.
        private static void Annotate(DxfDatabase database)
        {
            database.Cannoscale = "1:1";
            var both = new DxfDBText
            {
                Position = new GeoPoint3(10, 40, 0),
                TextString = "ABC",
                Height = 5.0,
            };
            var one = new DxfDBText
            {
                Position = new GeoPoint3(10, 10, 0),
                TextString = "ONE",
                Height = 5.0,
            };
            database.ModelSpace.AppendEntity(both);
            database.ModelSpace.AppendEntity(one);
            both.Annotative = DxfAnnotativeStates.True;
            both.AddContext(Scale(database, "1:2"));
            one.Annotative = DxfAnnotativeStates.True;
        }

        private static void Draw(DxfDatabase database)
        {
            database.ModelSpace.AppendEntity(new DxfDBPoint(new GeoPoint3(60, 20, 0)));
            var wide = new DxfPolyline();
            wide.AddVertexAt(0, new GeoPoint2(40, 60), 0.0, 4.0, 4.0);
            wide.AddVertexAt(1, new GeoPoint2(80, 60), 0.0, 4.0, 4.0);
            database.ModelSpace.AppendEntity(wide);
            database.ModelSpace.AppendEntity(
                new DxfDBText
                {
                    Position = new GeoPoint3(10, 80, 0),
                    TextString = "PLAIN",
                    Height = 5.0,
                }
            );
            var dashed = new DxfLine(new GeoPoint3(30, 30, 0), new GeoPoint3(110, 30, 0));
            database.ModelSpace.AppendEntity(dashed);
            CadLinetypes.Load(
                CadDocument.From(database, "content.dxf"),
                CadLinetypeFile.BuiltIn.Where(t => t.Name == "CENTER"),
                CadLinetypeFile.BuiltInName
            );
            dashed.Linetype = "CENTER";
        }

        private CadDocument Attach(Action<DxfDatabase> content, Action<DxfDatabase> host)
        {
            DxfDatabase child = CadTemplate.CreateMetric();
            content(child);
            child.Save(Path.Combine(_folder, "child.dxf"));

            DxfDatabase database = CadTemplate.CreateMetric();
            database.ModelSpace.AppendEntity(
                new DxfBlockReference(GeoPoint3.Origin, database.AttachXref(".\\child.dxf", "child"))
            );
            host(database);
            string path = Path.Combine(_folder, "host.dxf");
            database.Save(path);
            return CadDocument.Open(path);
        }

        // Each item's kind, box and dashes, and whether words are the boxes QTEXT draws.
        private static List<string> Summary(CadDocument document) =>
            new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.Select(item =>
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} {1:0.###} {2:0.###} {3:0.###} {4:0.###} [{5}] {6}",
                        item.GetType().Name,
                        item.Bounds.MinX,
                        item.Bounds.MinY,
                        item.Bounds.MaxX,
                        item.Bounds.MaxY,
                        string.Join(
                            " ",
                            (item.Style.Dashes ?? new double[0]).Select(d =>
                                d.ToString("0.###", CultureInfo.InvariantCulture)
                            )
                        ),
                        (item as DisplayText2)?.IsQuick
                    )
                )
                .OrderBy(line => line, StringComparer.Ordinal)
                .ToList();

        private static List<string> Words(CadDocument document) =>
            new DisplayBuilder(document.Database, document)
                .Build(document.Database.ModelSpace, true)
                .Items.OfType<DisplayText2>()
                .Select(t => t.Text + " " + t.Height.ToString("0.###", CultureInfo.InvariantCulture))
                .OrderBy(line => line, StringComparer.Ordinal)
                .ToList();

        [Theory]
        [InlineData("1:1", false, "ABC 5|ONE 5")]
        [InlineData("1:2", false, "ABC 10")]
        [InlineData("1:2", true, "ABC 10|ONE 5")]
        [InlineData("1:10", false, "")]
        public void AnnotativeTextFollowsTheScaleOfTheDrawingThatShowsIt(string scale, bool allVisible, string shown)
        {
            CadDocument document = Attach(Annotate, host =>
            {
                host.Cannoscale = scale;
                host.AnnoAllVisible = allVisible;
            });

            Assert.Equal(shown, string.Join("|", Words(document)));
        }

        [Fact]
        public void AViewportShowsItAtTheViewportsScale()
        {
            CadDocument document = Attach(Annotate, host => host.AnnoAllVisible = false);
            DxfBlockTableRecord paper = document.Database.PaperSpace;
            paper.AppendEntity(new DxfViewport { Width = 297, Height = 210 });
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 200,
                Height = 200,
                ViewCenter = new GeoPoint2(50, 50),
                ViewHeight = 400,
            };
            paper.AppendEntity(viewport);
            viewport.On = true;
            viewport.CustomScale = 0.5;

            var builder = new DisplayBuilder(document.Database, document);
            builder.Build(document.Database.ModelSpace, true);
            DisplayViewport2 drawn = builder
                .Build(paper, false)
                .Items.OfType<DisplayViewport2>()
                .Single(v => v.Model.Count > 0);

            Assert.Equal(
                "ABC 10",
                string.Join(
                    "|",
                    drawn
                        .Model.Items.OfType<DisplayText2>()
                        .Select(t => t.Text + " " + t.Height.ToString("0.###", CultureInfo.InvariantCulture))
                )
            );
        }

        [Theory]
        [InlineData("PDMODE")]
        [InlineData("FILLMODE")]
        [InlineData("QTEXTMODE")]
        [InlineData("CANNOSCALE")]
        public void ItIsDrawnAsTheSameObjectsOfTheDrawingThatShowsIt(string variable)
        {
            void Set(DxfDatabase database)
            {
                switch (variable)
                {
                    case "PDMODE":
                        database.Pdmode = 34;
                        database.Pdsize = 6.0;
                        break;
                    case "FILLMODE":
                        database.Fillmode = false;
                        break;
                    case "QTEXTMODE":
                        database.Qtextmode = true;
                        break;
                    default:
                        database.Cannoscale = "1:10";
                        break;
                }
            }

            CadDocument attached = Attach(Draw, Set);
            DxfDatabase direct = CadTemplate.CreateMetric();
            Draw(direct);
            Set(direct);

            Assert.Equal(Summary(CadDocument.From(direct, "direct.dxf")), Summary(attached));
        }
    }
}
