using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// A drawing has a list of scales from the start, as AutoCAD 2021's: the 17 metric scales 1:1 to 100:1 in a metric
    /// drawing, 1:1 and the 16 imperial ones in an imperial one or one whose header has no MEASUREMENT (accoreconsole lists
    /// those 17 for a DXF with no ACAD_SCALELIST). The templates the program makes, the sample template that ships and a DXF
    /// read without the list all carry it, and CANNOSCALE takes any of its scales.
    /// </summary>
    public sealed class DefaultScaleListTests : IDisposable
    {
        private static readonly string[] Metric =
        {
            "1:1",
            "1:2",
            "1:4",
            "1:5",
            "1:8",
            "1:10",
            "1:16",
            "1:20",
            "1:30",
            "1:40",
            "1:50",
            "1:100",
            "2:1",
            "4:1",
            "8:1",
            "10:1",
            "100:1",
        };

        private static readonly string[] Imperial =
        {
            "1:1",
            "1/128\" = 1'-0\"",
            "1/64\" = 1'-0\"",
            "1/32\" = 1'-0\"",
            "1/16\" = 1'-0\"",
            "3/32\" = 1'-0\"",
            "1/8\" = 1'-0\"",
            "3/16\" = 1'-0\"",
            "1/4\" = 1'-0\"",
            "3/8\" = 1'-0\"",
            "1/2\" = 1'-0\"",
            "3/4\" = 1'-0\"",
            "1\" = 1'-0\"",
            "1-1/2\" = 1'-0\"",
            "3\" = 1'-0\"",
            "6\" = 1'-0\"",
            "1'-0\" = 1'-0\"",
        };

        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "gh-scale-list-" + Guid.NewGuid().ToString("N")
        );

        public DefaultScaleListTests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(_root, true);
            }
            catch (IOException) { }
        }

        private static string[] NamesOf(DxfDatabase database) =>
            database
                .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .OfType<DxfAnnotationScale>()
                .Select(s => s.Name)
                .ToArray();

        [Fact]
        public void TheMetricTemplate_HasTheSeventeenMetricScales_InAutoCadsOrder()
        {
            Assert.Equal(Metric, NamesOf(CadTemplate.CreateMetric()));
        }

        [Fact]
        public void TheImperialTemplate_HasOneToOneAndTheSixteenImperialScales()
        {
            Assert.Equal(Imperial, NamesOf(CadTemplate.CreateImperial()));
        }

        [Fact]
        public void TheSampleTemplate_InCodeAndAsItShips_HasTheMetricScales()
        {
            Assert.Equal(Metric, NamesOf(CadTemplate.CreateSample()));

            string shipped = Path.Combine(
                CadSupportFolders.Default.FolderOf(CadSupportKind.DrawingTemplates),
                CadTemplate.SampleFileName
            );
            Assert.Equal(Metric, NamesOf(CadDrawingFile.Open(shipped)));
        }

        [Fact]
        public void ADxfWithNoScaleList_OpenedAsAFile_HasTheMetricScales_WhereItsHeaderSaysMetric()
        {
            var database = new DxfDatabase("AC1027");
            database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            string path = Path.Combine(_root, "plain.dxf");
            database.Save(path);
            Assert.Empty(NamesOf(CadDrawingFile.Open(path)));

            CadDocument document = CadDocument.Open(path);

            Assert.Equal(Metric, NamesOf(document.Database));
            Assert.Equal("1:1", document.Database.Cannoscale);
        }

        [Fact]
        public void ADxfWithNoScaleList_AndNoMeasurement_HasTheImperialScales_AsAutoCadReadsIt()
        {
            DxfDatabase database = EditingDrawings.NoMeasurement(
                new DxfDatabase("AC1027") { Insunits = DxfUnits.Undefined }
            );
            string path = Path.Combine(_root, "bare.dxf");
            database.Save(path);

            Assert.Equal(Imperial, NamesOf(CadDocument.Open(path).Database));
        }

        [Fact]
        public void ADxfWithNoScaleList_OpenedFromAStream_HasTheScalesToo()
        {
            var database = new DxfDatabase("AC1027");
            database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            string path = Path.Combine(_root, "stream.dxf");
            database.Save(path);

            using (FileStream stream = File.OpenRead(path))
            {
                Assert.Equal(Metric, NamesOf(CadDocument.Open(stream, "stream.dxf").Database));
            }
        }

        [Fact]
        public void ADrawingWithAListOfItsOwn_KeepsIt()
        {
            var database = new DxfDatabase("AC1027");
            database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            database
                .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:7",
                        PaperUnits = 1,
                        DrawingUnits = 7,
                    }
                );
            string path = Path.Combine(_root, "own.dxf");
            database.Save(path);

            Assert.Equal(new[] { "1:7" }, NamesOf(CadDocument.Open(path).Database));
        }

        [Fact]
        public void TheListIsWrittenIntoTheFile_AndReadBackInOrder()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            string path = Path.Combine(_root, "new.dxf");
            document.SaveAs(path);

            Assert.Equal(Metric, NamesOf(CadDrawingFile.Open(path)));
        }

        private string Saved(string name, DxfUnits? units, bool measurement)
        {
            var database = new DxfDatabase("AC1027");

            if (units.HasValue)
            {
                database.Insunits = units.Value;
            }

            if (measurement)
            {
                database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "0"));
            }
            else
            {
                database = EditingDrawings.NoMeasurement(database);
            }

            string path = Path.Combine(_root, name);
            database.Save(path);
            return path;
        }

        [Theory]
        [InlineData(DxfUnits.Millimeters)]
        [InlineData(DxfUnits.Centimeters)]
        [InlineData(DxfUnits.Meters)]
        [InlineData(DxfUnits.Kilometers)]
        [InlineData(DxfUnits.Microns)]
        public void ADxfWithNoMeasurementAndAMetricInsunits_HasTheMetricScales_AndKeepsMeasurementZero(DxfUnits units)
        {
            CadDocument document = CadDocument.Open(Saved("metric-" + units + ".dxf", units, false));

            Assert.Equal(Metric, NamesOf(document.Database));
            Assert.Equal(DxfMeasurementValue.English, document.Database.Measurement);
        }

        [Theory]
        [InlineData(DxfUnits.Inches)]
        [InlineData(DxfUnits.Feet)]
        [InlineData(DxfUnits.Yards)]
        [InlineData(DxfUnits.Undefined)]
        public void ADxfWithNoMeasurementAndAnImperialOrNoInsunits_HasTheImperialScales(DxfUnits units)
        {
            Assert.Equal(
                Imperial,
                NamesOf(CadDocument.Open(Saved("imperial-" + units + ".dxf", units, false)).Database)
            );
        }

        [Fact]
        public void ADxfThatSaysMeasurementZero_HasTheImperialScales_WhateverItsInsunits()
        {
            Assert.Equal(
                Imperial,
                NamesOf(CadDocument.Open(Saved("zero-mm.dxf", DxfUnits.Millimeters, true)).Database)
            );
        }

        [Fact]
        public void ResetOfAScaleListEdit_GivesTheListTheDrawingGotOnOpening_ByItsInsunits()
        {
            foreach (DxfUnits units in new[] { DxfUnits.Millimeters, DxfUnits.Inches })
            {
                CadDocument document = CadDocument.Open(Saved("reset-" + units + ".dxf", units, false));
                CadCommandSession session = EditingDrawings.Session(document);

                EditingDrawings.Run(session, "-SCALELISTEDIT", "D", "*", "R", "Y", "E");

                Assert.Equal(units == DxfUnits.Millimeters ? Metric : Imperial, NamesOf(document.Database));
            }
        }

        [Fact]
        public void ADwgWithNoScaleList_OpenedThroughTheCore_HasTheScalesAndTakesCannoscale150()
        {
            var database = new DxfDatabase("AC1027");
            database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            string path = Path.Combine(_root, "plain.dwg");
            CadDocument.From(database, "plain.dwg").SaveAs(path);
            Assert.True(CadDrawingFile.IsDwg(path));
            Assert.Empty(NamesOf(CadDrawingFile.Open(path)));

            CadDocument document = CadDocument.Open(path);

            Assert.Equal(Metric, NamesOf(document.Database));
            CadAnnotationScale.Set(document.Database, "1:50", 0);
            Assert.Equal("1:50", document.Database.Cannoscale);
        }

        [Fact]
        public void ARecoveredDrawingWithNoScaleList_IsGivenTheScalesToo()
        {
            var database = new DxfDatabase("AC1027");
            database.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            string path = Path.Combine(_root, "recover.dxf");
            database.Save(path);

            CadDocument document = CadRecovery.Open(path, out _);

            Assert.Equal(Metric, NamesOf(document.Database));
        }

        [Fact]
        public void ADrawingOfR2000_CannotHoldAList_AndKeepsOneToOne()
        {
            var database = new DxfDatabase("AC1015");
            string path = Path.Combine(_root, "old.dxf");
            database.Save(path);

            CadDocument document = CadDocument.Open(path);

            Assert.Equal("1:1", document.Database.Cannoscale);
        }

        [Fact]
        public void CannoscaleTakesAScaleOfTheDefaultList_InANewDrawing()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");

            CadAnnotationScale.Set(document.Database, "1:50", 0);

            Assert.Equal("1:50", document.Database.Cannoscale);
        }
    }
}
