using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// What each annotation scale of a dimension keeps for itself, against AutoCAD 2021's (probes c8 p2 to p6 in
    /// accoreconsole: a DIMLINEAR 2000 long with its line at 400, annotative, of the scales 1:50 (the default), 1:100 and 1:20,
    /// its words put by DIMTEDIT at (700, 900) at 1:100 and at (1400, 600) at 1:50, left at 1:20).
    /// </summary>
    public class AnnotativeDimensionScaleWordsTests
    {
        private static DxfDimension Made(out CadDocument document, string current = "1:100")
        {
            document = AnnotativeDimensionTests.Scaled();
            document
                .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:20",
                        PaperUnits = 1,
                        DrawingUnits = 20,
                    }
                );
            CadCommandSession session = Run(Session(document), "DIMLINEAR", P(0, 0), P(2000, 0), P(1000, 400));
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));

            foreach (string scale in new[] { "1:100", "1:20" })
            {
                Run(Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", scale), Enter);
            }

            document.Database.Cannoscale = "1:100";
            TextEdit(document, dimension, P(700, 900));
            document.Database.Cannoscale = "1:50";
            TextEdit(document, dimension, P(1400, 600));
            document.Database.Cannoscale = current;
            return dimension;
        }

        private static void TextEdit(CadDocument document, DxfDimension dimension, object to) =>
            Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, to);

        /// <summary>What a scale's context holds: "words x,y line x,y flag angle".</summary>
        private static string At(CadDocument document, DxfDimension dimension, string name)
        {
            CadCommands.AnnotationScaleContextInfo context = Context(dimension, name);
            Dictionary<int, string> words = CadCommands.ReadContextValues(
                context.Item,
                "AcDbDimensionObjectContextData",
                new[] { 10, 20, 294, 140 }
            );
            Dictionary<int, string> line = CadCommands.ReadContextValues(
                context.Item,
                "AcDbAlignedDimensionObjectContextData",
                new[] { 11, 21 }
            );
            return Text(words, 10, 20)
                + " line "
                + Text(line, 11, 21)
                + " "
                + words[294].Trim()
                + " "
                + Number(words, 140);
        }

        /// <summary>The context of a scale: they are listed as the dimension's contexts are.</summary>
        private static CadCommands.AnnotationScaleContextInfo Context(DxfDimension dimension, string name) =>
            CadCommands.ReadAnnotationScaleContexts(dimension)[
                Array.IndexOf(dimension.GetContexts().Select(c => c.Name).ToArray(), name)
            ];

        /// <summary>The words of the picture a scale's context names.</summary>
        private static DxfMText PictureWords(CadDocument document, DxfDimension dimension, string name)
        {
            string block = CadCommands
                .ReadContextValues(Context(dimension, name).Item, "AcDbDimensionObjectContextData", new[] { 2 })[2]
                .Trim();

            return Assert.Single(document.Database.BlockTable[block].OfType<DxfMText>());
        }

        private static string Number(Dictionary<int, string> values, int code) =>
            Math.Round(double.Parse(values[code], CultureInfo.InvariantCulture), 4)
                .ToString(CultureInfo.InvariantCulture);

        private static string Text(Dictionary<int, string> values, int x, int y) =>
            Number(values, x) + "," + Number(values, y);

        private static void Holds(
            CadDocument document,
            DxfDimension dimension,
            string fifty,
            string hundred,
            string twenty
        )
        {
            Assert.Equal(
                new[] { fifty, hundred, twenty },
                new[] { "1:50", "1:100", "1:20" }.Select(n => At(document, dimension, n)).ToArray()
            );
        }

        private const string Fifty = "1400,600 line 2000,600 0 0";
        private const string Hundred = "700,900 line 2000,900 0 0";
        private const string Twenty = "1000,400 line 2000,400 1 0";

        [Fact]
        public void WordsPutByDimtedit_AreTheCurrentScalesAlone_TheRecordTheDefaults()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Holds(document, dimension, Fifty, Hundred, Twenty);
            Assert.Equal(1400.0, dimension.TextPosition.X, 6);
            Assert.Equal(600.0, dimension.TextPosition.Y, 6);
            Assert.Equal(600.0, ((DxfRotatedDimension)dimension).DimLinePoint.Y, 6);
            Assert.False(dimension.UsingDefaultTextPosition);
        }

        [Theory]
        [InlineData("Home")]
        [InlineData("Center")]
        public void DimteditHomeAndCenter_AtAnotherScale_LeaveTheWordsOfTheOthers(string option)
        {
            DxfDimension dimension = Made(out CadDocument document);

            TextEdit(document, dimension, option);

            // AutoCAD 2021: the words at their default place along the line, the line where it was.
            Holds(document, dimension, Fifty, "1000,900 line 2000,900 1 0", Twenty);
        }

        [Fact]
        public void DimeditHome_AtAnotherScale_LeavesTheWordsOfTheOthers()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "DIMEDIT", "H", new[] { dimension.Handle }, Enter);

            Holds(document, dimension, Fifty, "1000,900 line 2000,900 1 0", Twenty);
        }

        [Theory]
        [InlineData("DIMTEDIT")]
        [InlineData("DIMEDIT")]
        public void AnAngleOfTheWords_IsTheCurrentScalesAlone(string command)
        {
            DxfDimension dimension = Made(out CadDocument document);

            if (command == "DIMTEDIT")
            {
                Run(Session(document), "DIMTEDIT", new[] { dimension.Handle }, "A", "30");
            }
            else
            {
                Run(Session(document), "DIMEDIT", "R", "30", new[] { dimension.Handle }, Enter);
            }

            Holds(document, dimension, Fifty, "700,900 line 2000,900 0 0.5236", Twenty);
            Assert.Equal(0.0, dimension.TextRotation, 6);
        }

        [Fact]
        public void TheTextOfADimension_IsEveryScales_TheirWordsWhereTheyStood()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "DIMEDIT", "N", "X<>Y", new[] { dimension.Handle }, Enter);

            Holds(document, dimension, Fifty, Hundred, Twenty);
            Assert.All(new[] { "1:50", "1:100", "1:20" }, n =>
                Assert.Contains("X", PictureWords(document, dimension, n).Contents, StringComparison.Ordinal)
            );
        }

        [Fact]
        public void EveryPicture_HoldsItsOwnScalesWords()
        {
            DxfDimension dimension = Made(out CadDocument document);

            string[] pictures = new[] { "1:50", "1:100", "1:20" }
                .Select(n =>
                {
                    GeoPoint3 at = PictureWords(document, dimension, n).Location;
                    return n + " " + Math.Round(at.X, 3) + "," + Math.Round(at.Y, 3);
                })
                .ToArray();

            Assert.Equal(new[] { "1:50 1400,600", "1:100 700,900", "1:20 1000,400" }, pictures);
        }

        [Fact]
        public void Move_TakesEveryScalesWordsAndLine()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "MOVE", new[] { dimension.Handle }, Enter, P(0, 0), P(100, 50));

            Holds(
                document,
                dimension,
                "1500,650 line 2100,650 0 0",
                "800,950 line 2100,950 0 0",
                "1100,450 line 2100,450 1 0"
            );
        }

        [Fact]
        public void Rotate_TakesEveryScalesWordsAndLine()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "ROTATE", new[] { dimension.Handle }, Enter, P(0, 0), "30");

            Holds(
                document,
                dimension,
                "912.4356,1219.6152 line 1432.0508,1519.6152 0 0",
                "156.2178,1129.4229 line 1282.0508,1779.4229 0 0",
                "666.0254,846.4102 line 1532.0508,1346.4102 1 0"
            );
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void StretchOfAnOrigin_MovesEveryLinesEnd_PlacedWordsStay(bool atCurrent)
        {
            DxfDimension dimension = Made(out CadDocument document, atCurrent ? "1:100" : "1:20");

            Run(Session(document), "STRETCH", "C", P(1900, -100), P(2100, 100), Enter, P(0, 0), P(500, 0));

            Holds(
                document,
                dimension,
                "1400,600 line 2500,600 0 0",
                "700,900 line 2500,900 0 0",
                "1250,400 line 2500,400 1 0"
            );
        }

        [Fact]
        public void StretchOfTheLine_MovesTheCurrentScalesAlone()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "STRETCH", "C", P(1900, 850), P(2100, 950), Enter, P(0, 0), P(0, 300));

            Holds(document, dimension, Fifty, "700,900 line 2000,1200 0 0", Twenty);
        }

        [Fact]
        public void ALineGrip_MovesTheCurrentScalesAlone_AndItsGripsStandWhereThatScaleDoes()
        {
            DxfDimension dimension = Made(out CadDocument document);

            IReadOnlyList<CadGrip> grips = CadGrips.Of(dimension);
            Assert.Equal(900.0, grips[2].Point.Y, 6);
            Assert.Equal(700.0, grips[4].Point.X, 6);
            Assert.Equal(900.0, grips[4].Point.Y, 6);

            Assert.True(CadGrips.Drag(document, dimension.Handle, 3, P(2000, 1100)).Succeeded);

            Assert.Equal(1100.0, CadGrips.Of(dimension)[2].Point.Y, 6);
            Holds(document, dimension, Fifty, "700,1100 line 2000,1100 0 0", Twenty);
        }

        [Fact]
        public void AnOriginGrip_MovesTheOriginOfEveryScale_PlacedWordsStay()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Assert.True(CadGrips.Drag(document, dimension.Handle, 1, P(2500, 0)).Succeeded);

            Holds(
                document,
                dimension,
                "1400,600 line 2500,600 0 0",
                "700,900 line 2500,900 0 0",
                "1250,400 line 2500,400 1 0"
            );
        }

        [Fact]
        public void AScaleAdded_TakesTheDefaultsPlacedWordsAndLine()
        {
            DxfDimension dimension = Made(out CadDocument document);
            document
                .Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:2",
                        PaperUnits = 1,
                        DrawingUnits = 2,
                    }
                );

            Run(Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", "1:2"), Enter);

            Assert.Equal(Fifty, At(document, dimension, "1:2"));
            Holds(document, dimension, Fifty, Hundred, Twenty);
        }

        [Fact]
        public void TheDefaultTakenAway_LeavesTheRecordTheNextScalesWordsAndLine()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Run(Session(document), "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "D", "1:50"), Enter);

            Assert.Equal(Hundred, At(document, dimension, "1:100"));
            Assert.Equal(Twenty, At(document, dimension, "1:20"));
            Assert.Equal(700.0, dimension.TextPosition.X, 6);
            Assert.Equal(900.0, dimension.TextPosition.Y, 6);
            Assert.Equal(900.0, ((DxfRotatedDimension)dimension).DimLinePoint.Y, 6);
            Assert.False(dimension.UsingDefaultTextPosition);
        }

        [Fact]
        public void Annoreset_GivesEveryScaleTheCurrentOnes()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "ANNORESET", new[] { dimension.Handle }, Enter);

            Holds(document, dimension, Hundred, Hundred, Hundred);
            Assert.Equal(700.0, dimension.TextPosition.X, 6);
        }

        [Fact]
        public void Annoreset_AtAScaleOfWordsAtTheirDefaultPlace_PutsEveryScalesBack()
        {
            DxfDimension dimension = Made(out CadDocument document, "1:20");

            Run(Session(document), "ANNORESET", new[] { dimension.Handle }, Enter);

            Holds(document, dimension, Twenty, Twenty, Twenty);
            Assert.True(dimension.UsingDefaultTextPosition);
        }

        [Fact]
        public void CopyAndUndo_KeepEveryScalesOwn()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "COPY", new[] { dimension.Handle }, Enter, P(0, 0), P(3000, 0), Enter);
            DxfDimension copy = All<DxfDimension>(document.ModelSpace).Single(d => d.Handle != dimension.Handle);

            Holds(
                document,
                copy,
                "4400,600 line 5000,600 0 0",
                "3700,900 line 5000,900 0 0",
                "4000,400 line 5000,400 1 0"
            );
            TextEdit(document, dimension, P(300, 700));
            Holds(document, dimension, Fifty, "300,700 line 2000,700 0 0", Twenty);
            Assert.True(document.Undo());
            dimension = (DxfDimension)document.FindEntity(dimension.Handle);
            Holds(document, dimension, Fifty, Hundred, Twenty);
            Assert.True(document.Redo());
            dimension = (DxfDimension)document.FindEntity(dimension.Handle);
            Holds(document, dimension, Fifty, "300,700 line 2000,700 0 0", Twenty);
        }

        [Fact]
        public void TextPositionOfTheProperties_IsTheCurrentScalesAlone()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Assert.True(
                CadPropertyEditor.Set(document, new[] { dimension.Handle }, "Text position X", "800").Succeeded
            );

            Holds(document, dimension, Fifty, "800,900 line 2000,900 0 0", Twenty);
        }

        [Fact]
        public void ABlockExploded_TakesEveryScalesWordsAndLineAsItWasPlaced()
        {
            DxfDimension dimension = Made(out CadDocument document);

            Run(Session(document), "-BLOCK", "B1", P(0, 0), new[] { dimension.Handle }, Enter);
            Run(Session(document), "-INSERT", "B1", P(0, 8000), "1", "1", "0");
            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Run(Session(document), "EXPLODE", new[] { insert.Handle }, Enter);

            Holds(
                document,
                Assert.Single(All<DxfDimension>(document.ModelSpace)),
                "1400,8600 line 2000,8600 0 0",
                "700,8900 line 2000,8900 0 0",
                "1000,8400 line 2000,8400 1 0"
            );
        }

        [Fact]
        public void ADimensionWrittenByWblockAndInsertedAgain_HasThePictureOfEveryScale()
        {
            DxfDimension dimension = Made(out CadDocument document);
            string file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".dxf");

            try
            {
                Run(Session(document), "-WBLOCK", file, "", P(0, 0), new[] { dimension.Handle }, Enter);

                DxfDatabase written = CadDrawingFile.Open(file);
                Pictured(written, Assert.Single(written.ModelSpace.OfType<DxfDimension>()));

                CadDocument host = Blank();
                Run(Session(host), "-INSERT", file, P(0, 0), "1", "1", "0");
                Pictured(
                    host.Database,
                    Assert.Single(host.Database.BlockTable.SelectMany(block => block.OfType<DxfDimension>()))
                );
            }
            finally
            {
                File.Delete(file);
            }
        }

        /// <summary>Every context of a dimension names a block of the drawing with its words where the context has them.</summary>
        private static void Pictured(DxfDatabase database, DxfDimension dimension)
        {
            IReadOnlyList<CadCommands.AnnotationScaleContextInfo> contexts = CadCommands.ReadAnnotationScaleContexts(
                dimension
            );
            Assert.Equal(3, contexts.Count);

            Assert.All(contexts, context =>
            {
                Dictionary<int, string> held = CadCommands.ReadContextValues(
                    context.Item,
                    "AcDbDimensionObjectContextData",
                    new[] { 2, 10, 20 }
                );
                DxfMText words = Assert.Single(database.BlockTable[held[2].Trim()].OfType<DxfMText>());
                Assert.Equal(double.Parse(held[10], CultureInfo.InvariantCulture), words.Location.X, 6);
                Assert.Equal(double.Parse(held[20], CultureInfo.InvariantCulture), words.Location.Y, 6);
            });
        }

        [Theory]
        [InlineData("1:50", 1400.0, 600.0)]
        [InlineData("1:100", 700.0, 900.0)]
        [InlineData("1:20", 1000.0, 400.0)]
        public void AViewportOfAScale_DrawsTheWordsWhereThatScaleHasThem(string scale, double x, double y)
        {
            DxfDimension dimension = Made(out CadDocument document, "1:50");
            DxfDatabase database = document.Database;
            CadSpace layout = document.Spaces.First(s => !s.IsModel);
            var viewport = new DxfViewport
            {
                CenterPoint = new GeoPoint3(100, 100, 0),
                Width = 200,
                Height = 200,
            };
            layout.Block.AppendEntity(viewport);
            viewport.ViewCenter = new GeoPoint2(1000, 500);
            viewport.ViewHeight = 4000;
            viewport.On = true;
            viewport.CreateExtensionDictionary();
            viewport.ExtensionDictionary.SetAt(
                "ASDK_XREC_ANNOTATION_SCALE_INFO",
                new DxfXrecord
                {
                    Data = new[]
                    {
                        new DxfTypedValue(90, "1"),
                        new DxfTypedValue(340, Context(dimension, scale).ScaleHandle),
                    },
                }
            );

            var builder = new DisplayBuilder(database, document);
            builder.Build(database.ModelSpace, true);
            DisplayViewport2 drawn = builder.Build(layout.Block, false).Items.OfType<DisplayViewport2>().Single();
            DisplayText2 words = Assert.Single(drawn.Model.Items.OfType<DisplayText2>());

            // The middle of the words' box: they are 2.5 high on paper, 50 to 250 in the model.
            Assert.InRange((words.Bounds.MinX + words.Bounds.MaxX) / 2, x - 60, x + 60);
            Assert.InRange((words.Bounds.MinY + words.Bounds.MaxY) / 2, y - 60, y + 60);
        }

        /// <summary>A drawing of the scales 1:1 (current), 1:2 and 1:20, its annotative style of 2.5 high words and arrows.</summary>
        private static CadDocument Small()
        {
            CadDocument document = AnnotativeDimensionTests.Scaled();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );

            foreach (double units in new[] { 2.0, 20.0 })
            {
                scales.AddContext(
                    new DxfAnnotationScale
                    {
                        Name = "1:" + units.ToString("0", CultureInfo.InvariantCulture),
                        PaperUnits = 1,
                        DrawingUnits = units,
                    }
                );
            }

            DxfDimStyleTableRecord style = document.Database.DimStyleTable["Annotative"];
            style.Dimtxt = 2.5;
            style.Dimasz = 2.5;
            style.Dimgap = 0.625;
            style.Dimexo = 0.625;
            style.Dimexe = 1.25;
            document.Database.SetDimstyleData(style);
            document.Database.Cannoscale = "1:1";
            return document;
        }

        private static DxfDimension Shown(CadDocument document, CadCommandSession session)
        {
            DxfDimension dimension = Assert.Single(All<DxfDimension>(document.ModelSpace));

            foreach (string scale in new[] { "1:2", "1:20" })
            {
                Run(Run(session, "-OBJECTSCALE", new[] { dimension.Handle }, Enter, "A", scale), Enter);
            }

            return dimension;
        }

        [Fact]
        public void ARadiusWhoseWordsTheNewSizeTakesElsewhere_HasThemAtTheirDefaultPlaceThere()
        {
            CadDocument document = Small();
            CadCommandSession session = Run(Session(document), "CIRCLE", P(0, 0), "10");
            DxfCircle circle = Assert.Single(All<DxfCircle>(document.ModelSpace));
            double at = 18.0 * Math.Sqrt(0.5);
            Run(session, "DIMRADIUS", new[] { circle.Handle }, P(at, at));

            DxfDimension dimension = Shown(document, session);

            // AutoCAD 2021: the words stay where they were put at 1:1; at 1:2 and 1:20 they are at their default place, level
            // with the leader's knee 10 + 2 arrows out (14.14 and 77.78 up).
            string[] held = new[] { "1:1", "1:2", "1:20" }
                .Select(n =>
                {
                    Dictionary<int, string> words = CadCommands.ReadContextValues(
                        Context(dimension, n).Item,
                        "AcDbDimensionObjectContextData",
                        new[] { 10, 20, 294 }
                    );
                    return Math.Round(double.Parse(words[20], CultureInfo.InvariantCulture), 2)
                            .ToString(CultureInfo.InvariantCulture)
                        + " "
                        + words[294].Trim();
                })
                .ToArray();
            Assert.Equal(new[] { "12.73 0", "14.14 1", "77.78 1" }, held);
        }

        [Fact]
        public void EveryScaleOfAThreePointAngle_HasItsArcPointAndItsDefinitionPoints()
        {
            CadDocument document = Small();
            CadCommandSession session = Run(
                Session(document),
                "DIMANGULAR",
                Enter,
                P(0, 0),
                P(80, 0),
                P(56.5685, 56.5685),
                P(55.4328, 22.961)
            );

            DxfDimension dimension = Shown(document, session);

            Assert.All(new[] { "1:1", "1:2", "1:20" }, n =>
            {
                // AutoCAD 2021 writes the arc point of each scale in its context, on the arc 60 out.
                Dictionary<int, string> arc = CadCommands.ReadContextValues(
                    Context(dimension, n).Item,
                    "AcDbAngularDimensionObjectContextData",
                    new[] { 11, 21 }
                );
                double x = double.Parse(arc[11], CultureInfo.InvariantCulture);
                double y = double.Parse(arc[21], CultureInfo.InvariantCulture);
                Assert.Equal(60.0, Math.Sqrt(x * x + y * y), 3);
                string block = CadCommands
                    .ReadContextValues(Context(dimension, n).Item, "AcDbDimensionObjectContextData", new[] { 2 })[2]
                    .Trim();
                Assert.Equal(n + " 4", n + " " + document.Database.BlockTable[block].OfType<DxfDBPoint>().Count());
            });
        }
    }
}
