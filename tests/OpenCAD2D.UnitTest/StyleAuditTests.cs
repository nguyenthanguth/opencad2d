using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Regression tests for the audit2 findings in <c>src/OpenCAD2D.Core/Styles/</c> (style editors, style samples,
    /// arrowheads, and dimension picture redraws), each shown red before its fix.
    /// </summary>
    public sealed class StyleAuditTests
    {
        private static readonly Tolerance Tol = new Tolerance(1E-6, 1E-6);

        // Row 11: Dimasz == 0 with non-default Dimldrblk in SymbolsAndArrows sample.
        [Fact]
        public void Row11_DimStyleSampleSymbolsAndArrows_ZeroDimaszWithLeaderBlock_DoesNotThrow()
        {
            CadDocument document = Blank();
            SortedDictionary<string, object> values = CadDimStyleEditor.Read(
                document.Database.DimStyleTable[CadDimStyleEditor.Current(document.Database)]
            );
            values["Dimasz"] = 0.0;
            values["Dimldrblk"] = "Dot";

            CadStyleSample sample = CadDimStyleEditor.Sample(
                document.Database,
                values,
                CadDimSampleKind.SymbolsAndArrows
            );

            Assert.NotNull(sample);
            Assert.NotEmpty(sample.Database.ModelSpace);
        }

        // Row 12: ObliqueOf returning 0.0 when LineAngle + Oblique == 0 rad (horizontal extension lines).
        [Fact]
        public void Row12_AlignedDimensionObliquedToZeroRadians_DrawsHorizontalExtensionLines()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DAL", P(0, 0), P(10, -10), P(10, 10));
            DxfAlignedDimension dimension = Assert.Single(All<DxfAlignedDimension>(document.ModelSpace));

            Run(session, "DIMEDIT", "O", new[] { dimension.Handle }, Enter, "0");

            dimension = Entity<DxfAlignedDimension>(document, dimension.Handle);
            List<DxfLine> lines = dimension.DimBlock.OfType<DxfLine>().ToList();
            List<DxfLine> horizontal = lines
                .Where(l =>
                    Math.Abs(l.StartPoint.Y - l.EndPoint.Y) <= Tol.EqualPoint
                    && Math.Abs(l.StartPoint.X - l.EndPoint.X) > 1.0
                )
                .ToList();
            Assert.Equal(2, horizontal.Count);
        }

        // Row 13: DimStyle PreviewDrawing must copy modified Standard text style from source.
        [Fact]
        public void Row13_DimStyleSample_CopiesModifiedStandardTextStyleFromSource()
        {
            var source = new DxfDatabase("AC1027");
            DxfTextStyleTableRecord std = source.TextStyleTable["Standard"];
            std.FileName = "arial.ttf";
            std.Font = new DxfFontDescriptor("Arial", false, false, 0, 34);
            std.XScale = 0.75;
            std.ObliquingAngle = 10.0 * Math.PI / 180.0;

            SortedDictionary<string, object> values = CadDimStyleEditor.Read(source.DimStyleTable["Standard"]);
            values["Dimtxsty"] = "Standard";

            DxfDatabase preview = CadDimStyleEditor.Samples(source, values);
            DxfTextStyleTableRecord copied = preview.TextStyleTable["Standard"];

            Assert.Equal("arial.ttf", copied.FileName);
            Assert.Equal("Arial", copied.Font.TypeFace);
            Assert.True(Math.Abs(copied.XScale - 0.75) <= Tol.EqualPoint);
            Assert.True(Math.Abs(copied.ObliquingAngle - 10.0 * Math.PI / 180.0) <= Tol.EqualPoint);
        }

        // Row 14a: New DLI dimension and its redrawn picture agree on "<> (=[])" with DIMALT on (LEFT: waits for one shared formatter with Words).
        [Fact]
        public void Row14a_NewDimensionAndRedrawnDimension_AgreeWithAlternateBrackets()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable[
                CadDimStyleEditor.Current(document.Database)
            ];
            style.Dimdec = 2;
            style.Dimzin = 8;
            style.Dimdsep = '.';
            style.Dimalt = true;
            style.Dimaltf = 0.03937007874;
            style.Dimaltd = 2;
            style.Dimaltz = 8;
            document.Database.SetDimstyleData(style);

            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), "Text", "<> (=[])", P(50, 20));
            DxfRotatedDimension dimension = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            string before = dimension.DimBlock.OfType<DxfMText>().Single().Contents;

            Assert.True(CadCommands.Redraw(dimension, document.Database));

            string after = dimension.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(before, after);
        }

        // Row 14: New dimensions (DLI/DRA/DAN) and their redrawn pictures must agree under DIMTOL/DIMLIM, DIMPOST "<>", and repeated "<>".
        [Fact]
        public void Row14_NewDimensionAndRedrawnDimension_AgreeUnderDimtolAndDimpostPrefix()
        {
            CadDocument document = Blank();
            DxfDimStyleTableRecord style = document.Database.DimStyleTable[
                CadDimStyleEditor.Current(document.Database)
            ];
            style.Dimdec = 2;
            style.Dimtdec = 2;
            style.Dimzin = 8;
            style.Dimtzin = 0;
            style.Dimdsep = '.';
            style.Dimtfac = 1.0;
            style.Dimtolj = 1;
            style.Dimtol = true;
            style.Dimlim = false;
            style.Dimtp = 0.05;
            style.Dimtm = 0.05;
            document.Database.SetDimstyleData(style);

            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension linear = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            string linearBefore = linear.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.True(CadCommands.Redraw(linear, document.Database));
            string linearAfter = linear.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(linearBefore, linearAfter);

            // Limits mode agrees too.
            style.Dimtol = false;
            style.Dimlim = true;
            style.Dimtm = 0.02;
            document.Database.SetDimstyleData(style);
            Run(session, "DLI", P(0, 40), P(100, 40), P(50, 60));
            DxfRotatedDimension limited = All<DxfRotatedDimension>(document.ModelSpace).Last();
            string limitedBefore = limited.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.True(CadCommands.Redraw(limited, document.Database));
            string limitedAfter = limited.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(limitedBefore, limitedAfter);

            // Radial dimension with DIMPOST containing "<>" agrees between DRA and Redraw.
            style.Dimlim = false;
            style.Dimpost = "TYP <>";
            document.Database.SetDimstyleData(style);
            Run(session, "C", P(0, 0), "10");
            Run(session, "DRA", P(10, 0), P(20, 0));
            DxfRadialDimension radial = Assert.Single(All<DxfRadialDimension>(document.ModelSpace));
            string radialBefore = radial.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.True(CadCommands.Redraw(radial, document.Database));
            string radialAfter = radial.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(radialBefore, radialAfter);

            // Repeated "<>" placeholders with DIMALT off agree between DLI/DAN creation and Redraw (AutoCAD 2021 replaces only the first "<>").
            style.Dimpost = string.Empty;
            style.Dimalt = false;
            document.Database.SetDimstyleData(style);

            Run(session, "DLI", P(0, 80), P(100, 80), "Text", "<> / <>", P(50, 100));
            DxfRotatedDimension repeatedLinear = All<DxfRotatedDimension>(document.ModelSpace).Last();
            string repeatedLinearBefore = repeatedLinear.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal("\\A1;100 / <>", repeatedLinearBefore);
            Assert.True(CadCommands.Redraw(repeatedLinear, document.Database));
            string repeatedLinearAfter = repeatedLinear.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(repeatedLinearBefore, repeatedLinearAfter);

            Run(session, "DAN", Enter, P(0, 0), P(100, 0), P(0, 100), "Text", "<> / <>", P(40, 40));
            DxfPoint3AngularDimension repeatedAngular = Assert.Single(
                All<DxfPoint3AngularDimension>(document.ModelSpace)
            );
            string repeatedAngularBefore = repeatedAngular.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.EndsWith(" / <>", repeatedAngularBefore, StringComparison.Ordinal);
            Assert.True(CadCommands.Redraw(repeatedAngular, document.Database));
            string repeatedAngularAfter = repeatedAngular.DimBlock.OfType<DxfMText>().Single().Contents;
            Assert.Equal(repeatedAngularBefore, repeatedAngularAfter);
        }

        // Row 15: CadMLeaderStyleEditor.Apply preserves mleader.Scale when modifying unrelated style properties.
        [Fact]
        public void Row15_MLeaderStyleApply_PreservesMLeaderScaleOverride()
        {
            CadDocument document = BlankWithMLeaderStyle();
            CadCommandSession session = Session(document);
            Run(session, "MLEADERSCALE", "5");
            Run(session, "MLD", P(0, 0), P(50, 50), "SCALED");

            DxfMLeader mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            double originalScale = mleader.Scale;
            double originalHeight = mleader.MText.TextHeight;
            Assert.True(
                Math.Abs(CadMLeaderStyleEditor.Find(document.Database, "Standard").Scale - 1.0) <= Tol.EqualPoint
            );
            Assert.True(Math.Abs(originalScale - 5.0) <= Tol.EqualPoint);

            CadMLeaderStyleSettings settings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            settings.ArrowSize = 6.0;

            CadEditResult result = CadMLeaderStyleEditor.Apply(document, "Standard", settings);
            Assert.True(result.Succeeded, result.Message);

            mleader = Assert.Single(All<DxfMLeader>(document.ModelSpace));
            Assert.True(
                Math.Abs(mleader.Scale - originalScale) <= Tol.EqualPoint,
                "Expected mleader.Scale " + originalScale + ", got " + mleader.Scale
            );
            Assert.True(
                Math.Abs(mleader.ArrowSize - 6.0) <= Tol.EqualPoint,
                "Expected mleader.ArrowSize 6, got " + mleader.ArrowSize
            );
            Assert.True(
                Math.Abs(mleader.MText.TextHeight - originalHeight) <= Tol.EqualPoint,
                "Expected text height " + originalHeight + ", got " + mleader.MText.TextHeight
            );
        }

        // Row 16: R12 drawing (NamedObjectsDictionary == null) must return Refused instead of Fail(NRE).
        [Fact]
        public void Row16_R12DrawingWithoutNamedObjectsDictionary_RefusesMLeaderAndTableStyleAdd()
        {
            string r12 = string.Join(
                "\n",
                "0",
                "SECTION",
                "2",
                "HEADER",
                "9",
                "$ACADVER",
                "1",
                "AC1009",
                "0",
                "ENDSEC",
                "0",
                "SECTION",
                "2",
                "ENTITIES",
                "0",
                "ENDSEC",
                "0",
                "EOF",
                string.Empty
            );
            CadDocument document = CadDocument.From(DxfDatabase.Parse(r12), "r12.dxf");
            Assert.Null(document.Database.NamedObjectsDictionary);

            CadEditResult mlAdd = CadMLeaderStyleEditor.Add(document, "Detail", null);
            Assert.True(mlAdd.Refused, "Expected Refused for MLeaderStyle Add, got: " + mlAdd.Message);

            CadEditResult mlStd = CadMLeaderStyleEditor.AddStandard(document);
            Assert.True(mlStd.Refused, "Expected Refused for MLeaderStyle AddStandard, got: " + mlStd.Message);

            CadEditResult tblAdd = CadTableStyleEditor.Add(document, "Schedule", null);
            Assert.True(tblAdd.Refused, "Expected Refused for TableStyle Add, got: " + tblAdd.Message);

            CadEditResult tblStd = CadTableStyleEditor.AddStandard(document);
            Assert.True(tblStd.Refused, "Expected Refused for TableStyle AddStandard, got: " + tblStd.Message);
        }

        // Row 17: CadTextStyleEditor.CountUses counts ATTRIB and Delete refuses styles used by ATTRIB, another style, a table cell, or $DIMTXSTY.
        [Fact]
        public void Row17_TextStyleCountUsesAndDelete_AccountForAttributesAndStyleReferences()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Add(document, "AttrStyle", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "DimRefStyle", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "TableCellStyle", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "HeaderRefStyle", "Standard").Succeeded);

            var block = new DxfBlockTableRecord { Name = "TAGBLK" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 5.0));
            var insert = new DxfBlockReference(new GeoPoint3(0, 0, 0), block);
            document.Database.ModelSpace.AppendEntity(insert);
            var attrib = new DxfAttributeReference
            {
                Tag = "ID",
                TextString = "A1",
                Position = new GeoPoint3(0, 0, 0),
                Height = 2.5,
                TextStyleName = "AttrStyle",
            };
            insert.AttributeCollection.AppendAttribute(attrib);

            Assert.Equal(1, CadTextStyleEditor.CountUses(document.Database, "AttrStyle"));
            CadEditResult delAttr = CadTextStyleEditor.Delete(document, "AttrStyle");
            Assert.True(delAttr.Refused, "Expected Refused for AttrStyle, got: " + delAttr.Message);
            Assert.Equal("Style \"AttrStyle\" is in use by 1 text, and cannot be deleted.", delAttr.Message);

            Assert.True(
                CadDimStyleEditor
                    .Add(
                        document,
                        "UseText",
                        CadDimStyleEditor.Current(document.Database),
                        new Dictionary<string, object> { ["Dimtxsty"] = "DimRefStyle" }
                    )
                    .Succeeded
            );
            CadEditResult delDimRef = CadTextStyleEditor.Delete(document, "DimRefStyle");
            Assert.True(delDimRef.Refused, "Expected Refused for DimRefStyle, got: " + delDimRef.Message);
            Assert.Equal("Style \"DimRefStyle\" is in use by another style, and cannot be deleted.", delDimRef.Message);

            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10.0, 20.0);
            document.Database.ModelSpace.AppendEntity(table);
            table.SetTextStyle(1, 0, document.Database.TextStyleTable["TableCellStyle"]);
            CadEditResult delTableCell = CadTextStyleEditor.Delete(document, "TableCellStyle");
            Assert.True(delTableCell.Refused, "Expected Refused for TableCellStyle, got: " + delTableCell.Message);
            Assert.Equal(
                "Style \"TableCellStyle\" is in use by a table cell, and cannot be deleted.",
                delTableCell.Message
            );

            document.Database.Dimtxsty = document.Database.TextStyleTable["HeaderRefStyle"];
            CadEditResult delHeader = CadTextStyleEditor.Delete(document, "HeaderRefStyle");
            Assert.True(delHeader.Refused, "Expected Refused for HeaderRefStyle, got: " + delHeader.Message);
            Assert.Equal(
                "Style \"HeaderRefStyle\" is in use by the DIMTXSTY header variable, and cannot be deleted.",
                delHeader.Message
            );
        }

        // Row 40: CadDimStyleEditor.Apply with unchanged subset or empty dictionary must be a no-op (no undo step).
        [Fact]
        public void Row40_DimStyleApply_UnchangedSubsetOrEmptyDictionary_CreatesNoUndoStep()
        {
            CadDocument document = Blank();
            string style = CadDimStyleEditor.Current(document.Database);
            double currentDimasz = document.Database.DimStyleTable[style].Dimasz;
            Assert.False(document.CanUndo);

            CadEditResult same = CadDimStyleEditor.Apply(
                document,
                style,
                new Dictionary<string, object> { ["Dimasz"] = currentDimasz }
            );
            Assert.True(same.Succeeded);
            Assert.Empty(same.Records);
            Assert.False(document.CanUndo);

            CadEditResult empty = CadDimStyleEditor.Apply(document, style, new Dictionary<string, object>());
            Assert.True(empty.Succeeded);
            Assert.Empty(empty.Records);
            Assert.False(document.CanUndo);
        }

        // Row 41: CadDimStyleEditor.Override and Apply must split shared anonymous *D block via OwnPicture.
        [Fact]
        public void Row41_DimStyleOverrideAndApply_SplitSharedAnonymousPictureBlock()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            string style = CadDimStyleEditor.Current(document.Database);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension first = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            // Create a second dimension deliberately sharing first's *D block (as imported DXFs can).
            var second = (DxfRotatedDimension)first.Clone();
            second.XLine1Point = new GeoPoint3(0, 50, 0);
            second.XLine2Point = new GeoPoint3(200, 50, 0);
            second.DimLinePoint = new GeoPoint3(100, 70, 0);
            document.Database.ModelSpace.AppendEntity(second);
            second.DimBlock = first.DimBlock;
            Assert.Equal(first.DimBlock.Name, second.DimBlock.Name);

            CadEditResult over = CadDimStyleEditor.Override(
                document,
                new[] { first.Handle },
                new Dictionary<string, object> { ["Dimasz"] = 5.0 }
            );
            Assert.True(over.Succeeded, over.Message);

            first = Entity<DxfRotatedDimension>(document, first.Handle);
            second = Entity<DxfRotatedDimension>(document, second.Handle);
            Assert.NotEqual(first.DimBlock.Name, second.DimBlock.Name);

            // Re-share and test Apply too.
            second.DimBlock = first.DimBlock;
            Assert.Equal(first.DimBlock.Name, second.DimBlock.Name);
            CadEditResult apply = CadDimStyleEditor.Apply(
                document,
                style,
                new Dictionary<string, object> { ["Dimtxt"] = 4.0 }
            );
            Assert.True(apply.Succeeded, apply.Message);
            first = Entity<DxfRotatedDimension>(document, first.Handle);
            second = Entity<DxfRotatedDimension>(document, second.Handle);
            Assert.NotEqual(first.DimBlock.Name, second.DimBlock.Name);
        }

        // Row 42: CadDimStyleEditor.CountUses and Delete must include owner-locked dimensions, DxfLeader, and DxfFcf.
        [Fact]
        public void Row42_DimStyleCountUsesAndDelete_CountLockedDimensionsLeadersAndTolerances()
        {
            CadDocument document = Blank();
            string current = CadDimStyleEditor.Current(document.Database);
            Assert.True(CadDimStyleEditor.Add(document, "LeaderStyle", current, null).Succeeded);
            Assert.True(CadDimStyleEditor.Add(document, "FcfStyle", current, null).Succeeded);
            Assert.True(CadDimStyleEditor.Add(document, "LockedStyle", current, null).Succeeded);

            var leader = new DxfLeader { DimensionStyleName = "LeaderStyle" };
            leader.AppendVertex(new GeoPoint3(0, 0, 0));
            leader.AppendVertex(new GeoPoint3(10, 10, 0));
            document.Database.ModelSpace.AppendEntity(leader);

            var fcf = new DxfTolerance
            {
                Location = new GeoPoint3(0, 0, 0),
                Text = "{\\Fgdt;j}%%v0.05",
                DimensionStyleName = "FcfStyle",
            };
            document.Database.ModelSpace.AppendEntity(fcf);

            var dimBlock = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(dimBlock);
            var dim = new DxfRotatedDimension(
                0.0,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                new GeoPoint3(5, 5, 0),
                string.Empty,
                document.Database.DimStyleTable["LockedStyle"]
            )
            {
                DimBlock = dimBlock,
            };
            document.Database.ModelSpace.AppendEntity(dim);
            new CadOwnerTag("Model", "view-1").WriteTo(dim);
            document.Owners.Register(new ModelOwner(CadEditRule.MoveOnly));

            Assert.Equal(1, CadDimStyleEditor.CountUses(document, "LeaderStyle"));
            Assert.True(CadDimStyleEditor.Delete(document, "LeaderStyle").Refused);

            Assert.Equal(1, CadDimStyleEditor.CountUses(document, "FcfStyle"));
            Assert.True(CadDimStyleEditor.Delete(document, "FcfStyle").Refused);

            Assert.Equal(1, CadDimStyleEditor.CountUses(document, "LockedStyle"));
            Assert.True(CadDimStyleEditor.Delete(document, "LockedStyle").Refused);
        }

        // Row 43: -STYLE ? must filter by the wildcard pattern typed by the user.
        [Fact]
        public void Row43_DashStyleQuestionMark_FiltersStylesByWildcardPattern()
        {
            CadDocument document = Blank();
            Assert.True(CadTextStyleEditor.Add(document, "Alpha", "Standard").Succeeded);
            Assert.True(CadTextStyleEditor.Add(document, "Beta", "Standard").Succeeded);
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "?", "A*");
            Assert.Contains(session.History, l => l.Contains("Style name: \"Alpha\""));
            Assert.DoesNotContain(session.History, l => l.Contains("Style name: \"Beta\""));
            Assert.DoesNotContain(session.History, l => l.Contains("Style name: \"Standard\""));

            int before = session.History.Count;
            Run(session, "-STYLE", "?", "NoSuch*");
            List<string> recent = session.History.Skip(before).ToList();
            Assert.DoesNotContain(recent, l => l.Contains("Style name:"));
            Assert.Contains(recent, l =>
                l.IndexOf("No matching text styles found.", StringComparison.OrdinalIgnoreCase) >= 0
            );
        }

        // Row 44: -STYLE with invalid width factor or oblique angle must not leave an orphan new style.
        [Fact]
        public void Row44_DashStyleInvalidWidthOrOblique_DoesNotLeaveOrphanNewStyle()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);

            Run(session, "-STYLE", "BadWidth", "txt", "0", "-1", "0", "N", "N", "N");
            Assert.False(document.Database.TextStyleTable.Has("BadWidth"));

            Run(session, "-STYLE", "BadOblique", "txt", "0", "1", "90", "N", "N", "N");
            Assert.False(document.Database.TextStyleTable.Has("BadOblique"));
        }

        // Row 47: CadMLeaderStyleEditor.PreviewSample with BlockContent and empty BlockName must tag arrow as Arrow, not Block.
        [Fact]
        public void Row47_MLeaderPreviewSample_BlockContentWithEmptyBlockName_TagsArrowCorrectly()
        {
            CadDocument document = Blank();
            var settings = new CadMLeaderStyleSettings
            {
                ContentType = DxfContentType.BlockContent,
                BlockName = string.Empty,
                Arrowhead = "Dot",
            };

            CadStyleSample sample = CadMLeaderStyleEditor.PreviewSample(document.Database, settings);

            Assert.Contains(sample.Parts, p => p.Part == CadStylePart.Arrow && p.Handles.Count > 0);
            Assert.DoesNotContain(sample.Parts, p => p.Part == CadStylePart.Block);
        }

        // Row 48: PlaceBlock respects BlockConnectionType.ConnectBase and !EnableDogleg / !EnableLanding.
        [Fact]
        public void Row48_MLeaderPlaceBlock_RespectsConnectBaseAndDisabledDogleg()
        {
            CadDocument document = BlankWithMLeaderStyle();
            var block = new DxfBlockTableRecord { Name = "OFFCIRC" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(10, 10, 0), new GeoVector3(0, 0, 1), 5.0));

            CadMLeaderStyleSettings baseSettings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            baseSettings.ContentType = DxfContentType.BlockContent;
            baseSettings.BlockName = "OFFCIRC";
            baseSettings.BlockConnection = DxfBlockConnectionType.ConnectBase;
            baseSettings.IncludeLanding = true;
            baseSettings.SetLandingDistance = true;
            baseSettings.LandingDistance = 8.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", baseSettings).Succeeded);

            DxfMLeaderStyle style = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            DxfMLeader mleader = CadMLeaderStyleEditor.Make(
                style,
                1.0,
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(20, 10, 0),
                null
            );
            document.Database.ModelSpace.AppendEntity(mleader);
            mleader.BlockContent = block;
            mleader.SetFromStyle();
            CadMLeaderStyleEditor.PlaceBlock(mleader, block, new GeoPoint3(0, 0, 0), new GeoPoint3(20, 10, 0));

            // ConnectBase with dogleg=8 places insertion point at (20+8, 10, 0) without bounding-box offset.
            Near(new GeoPoint3(28, 10, 0), mleader.BlockPosition, Tol.EqualPoint);

            // Disabled dogleg adds no dogleg offset.
            mleader.EnableDogleg = false;
            CadMLeaderStyleEditor.PlaceBlock(mleader, block, new GeoPoint3(0, 0, 0), new GeoPoint3(20, 10, 0));
            Near(new GeoPoint3(20, 10, 0), mleader.BlockPosition, Tol.EqualPoint);
        }

        // Row 49: CadTextStyleEditor.Add and Rename validate AutoCAD symbol names and Rename to same name is a no-op.
        [Fact]
        public void Row49_TextStyleAddAndRename_ValidateNameCharactersAndSameNameNoOp()
        {
            CadDocument document = Blank();

            CadEditResult comma = CadTextStyleEditor.Add(document, "a,b", null);
            Assert.True(comma.Refused, "Expected Refused for comma name, got: " + comma.Message);
            Assert.False(document.Database.TextStyleTable.Has("a,b"));

            CadEditResult angle = CadTextStyleEditor.Add(document, "a<b", null);
            Assert.True(angle.Refused, "Expected Refused for '<' name, got: " + angle.Message);

            Assert.True(CadTextStyleEditor.Add(document, "S1", null).Succeeded);
            CadEditResult badRename = CadTextStyleEditor.Rename(document, "S1", "a\nb");
            Assert.True(badRename.Refused, "Expected Refused for newline rename, got: " + badRename.Message);

            // Clear undo by recording before-count via fresh document.
            CadDocument fresh = Blank();
            Assert.True(CadTextStyleEditor.Add(fresh, "S1", null).Succeeded);
            CadEditResult sameRename = CadTextStyleEditor.Rename(fresh, "S1", "S1");
            Assert.True(sameRename.Succeeded);
            Assert.Empty(sameRename.Records);
        }

        // Row 50: MLeaderStyleEditor and TableStyleEditor WhyNotNew/Add must refuse control characters.
        [Fact]
        public void Row50_MLeaderAndTableStyleAdd_RefuseControlCharactersInName()
        {
            CadDocument document = Blank();

            CadEditResult mlNewline = CadMLeaderStyleEditor.Add(document, "A\nB", null);
            Assert.True(mlNewline.Refused, "Expected Refused for MLeaderStyle newline, got: " + mlNewline.Message);

            CadEditResult tblTab = CadTableStyleEditor.Add(document, "A\tB", null);
            Assert.True(tblTab.Refused, "Expected Refused for TableStyle tab, got: " + tblTab.Message);
        }

        // Row 51: MLeaderStyleEditor Check rejects layout blocks & unknown arrowheads, and Write handles empty BlockName.
        [Fact]
        public void Row51_MLeaderStyleApply_ChecksLayoutBlockAndArrowheadAndWritesEmptyBlockSettings()
        {
            CadDocument document = BlankWithMLeaderStyle();
            var block = new DxfBlockTableRecord { Name = "TAG" };
            document.Database.BlockTable.Add(block);
            block.AppendEntity(new DxfCircle(new GeoPoint3(0, 0, 0), new GeoVector3(0, 0, 1), 2.0));

            CadMLeaderStyleSettings layoutSettings = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            layoutSettings.ContentType = DxfContentType.BlockContent;
            layoutSettings.BlockName = "*Model_Space";
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", layoutSettings).Refused);

            CadMLeaderStyleSettings badArrow = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            badArrow.Arrowhead = "NoSuchArrowhead";
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", badArrow).Refused);

            // Set BlockName="TAG", then clear BlockName="" and change BlockScale=2.0 -> must clear Block and write BlockScale.
            CadMLeaderStyleSettings withBlock = CadMLeaderStyleSettings.Of(
                CadMLeaderStyleEditor.Find(document.Database, "Standard")
            );
            withBlock.ContentType = DxfContentType.BlockContent;
            withBlock.BlockName = "TAG";
            withBlock.BlockScale = 1.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", withBlock).Succeeded);
            Assert.Equal("TAG", CadMLeaderStyleEditor.Find(document.Database, "Standard").Block.Name);

            withBlock.BlockName = string.Empty;
            withBlock.BlockScale = 2.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", withBlock).Succeeded);
            DxfMLeaderStyle updated = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            Assert.Null(updated.Block);
            Assert.True(Math.Abs(updated.BlockScale.X - 2.0) <= Tol.EqualPoint);
        }

        // Row 78: RadialPicture guards null DimBlock and overflowing words.Location.
        [Fact]
        public void Row78_AddDimensionScaleOnRadialDimensionWithNullDimBlockOrHugeWords_DoesNotCrash()
        {
            CadDocument document = Blank();
            DxfObjectContextCollection scales = document.Database.ObjectContextManager.GetContextCollection(
                "ACDB_ANNOTATIONSCALES"
            );
            var scale1 = new DxfAnnotationScale
            {
                Name = "1:1",
                PaperUnits = 1,
                DrawingUnits = 1,
            };
            var scale2 = new DxfAnnotationScale
            {
                Name = "1:2",
                PaperUnits = 1,
                DrawingUnits = 2,
            };
            scales.AddContext(scale1);
            scales.AddContext(scale2);
            document.Database.Cannoscale = scale1.Name;

            var block = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(block);
            var radial = new DxfRadialDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(10, 0, 0),
                1.0,
                string.Empty,
                document.Database.DimStyleTable[CadDimStyleEditor.Current(document.Database)]
            )
            {
                DimBlock = block,
            };
            document.Database.ModelSpace.AppendEntity(radial);
            Assert.Null(CadCommands.MakeDimensionAnnotative(document.Database, radial, true));

            string dxf = document.Database.ToText();
            int dimAt = dxf.IndexOf("\nDIMENSION\n", StringComparison.Ordinal);
            int at = dxf.IndexOf("\n" + block.Name + "\n", dimAt, StringComparison.Ordinal);
            Assert.True(at >= 0);
            dxf = dxf.Substring(0, at) + "\n*DMISSING\n" + dxf.Substring(at + block.Name.Length + 2);
            DxfDatabase missingBlock = DxfDatabase.Parse(dxf);
            DxfRadialDimension loaded = missingBlock.ModelSpace.OfType<DxfRadialDimension>().Single();
            Assert.Null(loaded.DimBlock);
            DxfAnnotationScale loadedScale2 = missingBlock
                .ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES")
                .OfType<DxfAnnotationScale>()
                .Single(s => s.Name == "1:2");

            CadCommands.AddDimensionScale(missingBlock, loaded, loadedScale2);
            Assert.True(loaded.HasContext(loadedScale2));

            // Huge words.Location causing (loc - center).Length to overflow to Infinity.
            var hugeBlock = new DxfBlockTableRecord { Name = "*D" };
            document.Database.BlockTable.Add(hugeBlock);
            hugeBlock.AppendEntity(
                new DxfMText
                {
                    Location = new GeoPoint3(1E308, 1E308, 0),
                    TextHeight = 2.5,
                    Contents = "R10",
                }
            );
            var centered = new DxfRadialDimension(
                new GeoPoint3(0, 0, 0),
                new GeoPoint3(0, 0, 0),
                5.0,
                string.Empty,
                document.Database.DimStyleTable[CadDimStyleEditor.Current(document.Database)]
            )
            {
                DimBlock = hugeBlock,
            };
            document.Database.ModelSpace.AppendEntity(centered);
            // Must not throw ArgumentException/NaN when redrawing.
            CadCommands.Redraw(centered, document.Database);
        }

        // Row 79: CadArrowheads.Shape with negative size (Dimasz < 0) does not throw ArgumentOutOfRangeException.
        [Fact]
        public void Row79_ArrowheadsShapeWithNegativeSize_DoesNotThrow()
        {
            foreach (
                string blockName in new[]
                {
                    "_Origin",
                    "_Origin2",
                    "_DotBlank",
                    "_Small",
                    "_Integral",
                    "_Dot",
                    "_ArchTick",
                }
            )
            {
                List<DxfEntity> entities = CadArrowheads.Shape(
                    blockName,
                    new GeoPoint2(0, 0),
                    new GeoVector2(1, 0),
                    -2.5
                );
                Assert.NotNull(entities);
            }
        }

        // Row 81: Public null checks on CadDimStyleEditor.Override, Samples, and CountUses throw ArgumentNullException.
        [Fact]
        public void Row81_DimStyleEditorPublicApis_ThrowArgumentNullExceptionOnNullArguments()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));

            Assert.Throws<ArgumentNullException>(() =>
                CadDimStyleEditor.Override(document, new[] { dim.Handle }, null)
            );
            Assert.Throws<ArgumentNullException>(() => CadDimStyleEditor.Samples(document.Database, null));
            Assert.Throws<ArgumentNullException>(() => CadDimStyleEditor.CountUses(null, "Standard"));
        }

        // Row 82: DimensionScales guards against 1.0 / scale.Scale overflowing to Infinity.
        [Fact]
        public void Row82_DimensionScalesWithUnderflowingAnnotationScale_DoesNotThrowOverflow()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "DLI", P(0, 0), P(100, 0), P(50, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            var tiny = new DxfAnnotationScale
            {
                Name = "Tiny",
                PaperUnits = 1E-300,
                DrawingUnits = 1E30,
            };
            document.Database.ObjectContextManager.GetContextCollection("ACDB_ANNOTATIONSCALES").AddContext(tiny);

            Assert.Throws<NotSupportedException>(() => CadCommands.AddDimensionScale(document.Database, dim, tiny));
        }

        // Row 83: SetCurrent("Standard") repairs broken CMLEADERSTYLE / CTABLESTYLE pointing to a missing style.
        [Fact]
        public void Row83_MLeaderAndTableStyleSetCurrentStandard_RepairsDanglingStyleVariable()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);
            Assert.True(CadMLeaderStyleEditor.Add(document, "TempML", "Standard").Succeeded);
            Assert.True(CadMLeaderStyleEditor.SetCurrent(document, "TempML").Succeeded);
            document.Database.MLeaderStyleDictionary.Remove("TempML");

            Assert.True(CadTableStyleEditor.Add(document, "TempTbl", "Standard").Succeeded);
            Assert.True(CadTableStyleEditor.SetCurrent(document, "TempTbl").Succeeded);
            document.Database.TableStyleDictionary.Remove("TempTbl");

            CadEditResult ml = CadMLeaderStyleEditor.SetCurrent(document, "Standard");
            Assert.True(ml.Succeeded, ml.Message);
            Assert.Equal("Standard", document.Database.MLeaderstyle);

            CadEditResult tbl = CadTableStyleEditor.SetCurrent(document, "Standard");
            Assert.True(tbl.Succeeded, tbl.Message);
            Assert.Equal("Standard", document.Database.Tablestyle);
        }

        // Row 84: Current throws ArgumentNullException on null database and TableStyleEditor.Current ignores non-DxfTableStyle entries.
        [Fact]
        public void Row84_TableAndTextStyleCurrent_GuardNullDatabaseAndNonStyleDictionaryEntry()
        {
            Assert.Throws<ArgumentNullException>(() => CadTableStyleEditor.Current(null));
            Assert.Throws<ArgumentNullException>(() => CadTextStyleEditor.Current(null));

            CadDocument document = Blank();
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);
            document.Database.TableStyleDictionary.SetAt("NotAStyle", new DxfXrecord());
            document.Database.Tablestyle = "NotAStyle";

            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));
        }

        // Row 85: MLeaderStyleEditor Measures and Sample guard against +Infinity Scale / XScale.
        [Fact]
        public void Row85_MLeaderMeasuresAndSample_GuardPositiveInfinityScaleAndXScale()
        {
            CadDocument document = Blank();
            document.Database.TextStyleTable["Standard"].XScale = 1.23456;
            string dxf = document.Database.ToText().Replace("1.23456", "1E400");
            DxfDatabase corrupted = DxfDatabase.Parse(dxf);
            var settings = new CadMLeaderStyleSettings { Scale = double.PositiveInfinity };

            CadStyleSample sample = CadMLeaderStyleEditor.PreviewSample(corrupted, settings);
            Assert.False(double.IsInfinity(sample.Database.TextStyleTable["Standard"].XScale));

            IReadOnlyList<CadStyleMeasure> measures = CadMLeaderStyleEditor.Measures(sample, settings, "ArrowSize");
            Assert.NotEmpty(measures);
            Assert.All(measures, m =>
            {
                Assert.False(double.IsInfinity(m.To.X) || double.IsNaN(m.To.X));
                Assert.False(double.IsInfinity(m.To.Y) || double.IsNaN(m.To.Y));
            });
        }

        // Row 86: CadTableStyleEditor.CountUses(db, null) returns 0 even if a table has TableStyleName == null.
        [Fact]
        public void Row86_TableStyleCountUsesWithNullName_ReturnsZero()
        {
            CadDocument document = Blank();
            var table = new DxfTable(new GeoPoint3(0, 0, 0), 2, 2, 10.0, 5.0);
            document.Database.ModelSpace.AppendEntity(table);

            Assert.Equal(0, CadTableStyleEditor.CountUses(document.Database, null));
        }

        // Row 87: CadTableStyleEditor.Apply refuses TrueColor (ByColor) before ApplyEdit instead of Fail(ArgumentException).
        [Fact]
        public void Row87_TableStyleApplyWithTrueColor_ReturnsRefusedNotFail()
        {
            CadDocument document = Blank();
            Assert.True(CadTableStyleEditor.AddStandard(document).Succeeded);

            CadTableStyleSettings settings = CadTableStyleSettings.Of(
                CadTableStyleEditor.Find(document.Database, "Standard")
            );
            settings.Data.TextColor = DxfColor.FromRgb(255, 0, 0);

            CadEditResult result = CadTableStyleEditor.Apply(document, "Standard", settings);
            Assert.True(result.Refused, "Expected Refused for TrueColor TextColor, got: " + result.Message);
        }
    }
}
