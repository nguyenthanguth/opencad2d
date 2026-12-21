using System;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Package fp6: PURGE and the block the Block Editor has open, the Standard multileader and table styles every drawing
    /// has, MLEADERSCALE and a modified current style, a dimension style renamed with its children, TEXTEDIT on a
    /// locked layer, and the multiline attribute through ATTSYNC, ATTREDEF, the Enhanced Attribute Editor and ATTIPEDIT.
    /// </summary>
    public sealed class Fp6StylesAttributesBlockEditorTests : IDisposable
    {
        public void Dispose() => WaitingRoutines.EndAll();

        private static CadDocument WithBlocks(out DxfBlockTableRecord door)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            door = new DxfBlockTableRecord { Name = "DOOR_900" };
            db.BlockTable.Add(door);
            door.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(900, 0, 0)));
            var spare = new DxfBlockTableRecord { Name = "SPARE" };
            db.BlockTable.Add(spare);
            spare.AppendEntity(new DxfLine(new GeoPoint3(0, 0, 0), new GeoPoint3(10, 0, 0)));
            return document;
        }

        [Fact]
        public void PurgeBlocksWithNoVerify_InsideTheBlockEditor_KeepsTheBlockBeingEdited()
        {
            CadDocument document = WithBlocks(out DxfBlockTableRecord door);
            Assert.True(document.OpenBlockEditor("DOOR_900").Succeeded);
            CadCommandSession session = Run(Session(document), "-PURGE", "Blocks", "*", "No");

            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("DOOR_900"));
            Assert.False(document.Database.BlockTable.Has("SPARE"));
            Assert.Contains("Deleting block \"SPARE\".", session.History);
            Assert.DoesNotContain(session.History, line => line.Contains("DOOR_900"));
            Assert.Single(door);
        }

        [Fact]
        public void PurgeBlocksWithVerify_InsideTheBlockEditor_DoesNotOfferTheBlockBeingEdited()
        {
            CadDocument document = WithBlocks(out _);
            Assert.True(document.OpenBlockEditor("DOOR_900").Succeeded);
            CadCommandSession session = Run(Session(document), "-PURGE", "Blocks", "*", "Yes");

            Assert.StartsWith("Purge block \"SPARE\"?", session.PromptText);
            Run(session, "Yes");
            Assert.False(session.IsRunning);
            Assert.True(document.Database.BlockTable.Has("DOOR_900"));
            Assert.False(document.Database.BlockTable.Has("SPARE"));
        }

        [Fact]
        public void PurgeAll_InsideTheBlockEditor_KeepsTheBlockBeingEdited_AndTheBlockSurvivesBclose()
        {
            CadDocument document = WithBlocks(out _);
            Assert.True(document.OpenBlockEditor("DOOR_900").Succeeded);
            CadCommandSession session = Run(Session(document), "-PURGE", "All", "*", "No");
            Assert.False(session.IsRunning);

            Run(session, "BCLOSE");
            Assert.True(document.Database.BlockTable.Has("DOOR_900"));
            Assert.Single(document.Database.BlockTable["DOOR_900"]);
        }

        [Fact]
        public void ThePurgeDialog_InsideTheBlockEditor_ListsTheBlockBeingEditedAsInUse()
        {
            CadDocument document = WithBlocks(out _);
            Assert.True(document.OpenBlockEditor("DOOR_900").Succeeded);
            CadPurgeRequest shown = null;
            CadCommandSession session = Session(document);
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "PURGE")
                {
                    shown = (CadPurgeRequest)e.Payload;
                    e.Handled = true;
                }
            };
            Run(session, "PURGE");

            Assert.NotNull(shown);
            CadPurgeCategory purgeable = Assert.Single(shown.Purgeable, k => k.Name == "Blocks");
            Assert.Equal(new[] { "SPARE" }, purgeable.Items.Select(i => i.Name));
            CadPurgeCategory inUse = Assert.Single(shown.InUse, k => k.Name == "Blocks");
            CadPurgeItem edited = Assert.Single(inUse.Items, i => i.Name == "DOOR_900");
            Assert.Contains(edited.Reasons, r => r.Contains("Block Editor"));
        }

        [Fact]
        public void PurgeInAnotherBlocksEditor_StillPurgesAnUnusedBlock()
        {
            CadDocument document = WithBlocks(out _);
            document.Database.BlockTable.Add(new DxfBlockTableRecord { Name = "OTHER" });
            Assert.True(document.OpenBlockEditor("OTHER").Succeeded);
            Run(Session(document), "-PURGE", "Blocks", "DOOR_900", "No");

            Assert.False(document.Database.BlockTable.Has("DOOR_900"));
            Assert.True(document.Database.BlockTable.Has("OTHER"));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void ANewDrawing_HasTheStandardMultileaderAndTableStyles_AsAcadDwtHasThem(bool metric)
        {
            DxfDatabase database = metric ? CadTemplate.CreateMetric() : CadTemplate.CreateImperial();
            CadDocument document = CadDocument.From(database, "new.dxf");

            Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Standard"));
            Assert.Equal("Standard", CadMLeaderStyleEditor.Current(document.Database));
            Assert.Equal("Standard", CadTableStyleEditor.Current(document.Database));

            CadCommandSession session = Session(document);
            Run(session, "CMLEADERSTYLE", "Standard");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("*Invalid*", session.History);
            Run(session, "CTABLESTYLE", "Standard");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("*Invalid*", session.History);

            DxfDatabase again = DxfDatabase.Parse(document.Database.ToText());
            Assert.NotNull(CadMLeaderStyleEditor.Find(again, "Standard"));
            Assert.NotNull(CadTableStyleEditor.Find(again, "Standard"));
            AssertReopens(document);
        }

        [Fact]
        public void TheStandardStylesOfANewDrawing_AreNotPurgedAndNotListedAsPurgeable()
        {
            CadDocument document = CadDocument.From(CadTemplate.CreateMetric(), "new.dxf");
            CadCommandSession session = Run(Session(document), "-PURGE", "All", "*", "No");

            Assert.False(session.IsRunning);
            Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Standard"));
        }

        [Fact]
        public void SettingTheStandardStyles_OnADrawingThatHasNone_MakesThemAsAutoCadHasThemOnOpen_InOneUndoStepEach()
        {
            CadDocument document = Blank();
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            Assert.Null(CadTableStyleEditor.Find(document.Database, "Standard"));
            CadCommandSession session = Session(document);

            Run(session, "CMLEADERSTYLE", "Standard");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("*Invalid*", session.History);
            Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Standard"));

            Run(session, "SETVAR", "CTABLESTYLE", "Standard");
            Assert.False(session.IsRunning);
            Assert.DoesNotContain("*Invalid*", session.History);
            Assert.NotNull(CadTableStyleEditor.Find(document.Database, "Standard"));
            AssertReopens(document);

            Assert.True(document.Undo());
            Assert.Null(CadTableStyleEditor.Find(document.Database, "Standard"));
            Assert.True(document.Undo());
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
        }

        [Fact]
        public void ANameOfNoStyle_IsStillRefused_OnADrawingThatHasNoStandard()
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "CMLEADERSTYLE", "Nope");
            Assert.Equal("*Invalid*", session.History.Last());
            Run(session, "CTABLESTYLE", "Nope");
            Assert.Equal("*Invalid*", session.History.Last());
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            Assert.Null(CadTableStyleEditor.Find(document.Database, "Standard"));
        }

        private static CadDocument WithStyleOfFive()
        {
            CadDocument document = BlankWithMLeaderStyle();
            Assert.True(CadMLeaderStyleEditor.Add(document, "Five", "Standard").Succeeded);
            var five = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Five"));
            five.Scale = 5;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Five", five).Succeeded);
            return document;
        }

        [Fact]
        public void ModifyingTheScaleOfTheCurrentMultileaderStyle_LeavesMLeaderscaleAsItWas()
        {
            // AutoCAD 2021 (ms1 m3b V1, m3e A1): a new scale of the current style leaves MLEADERSCALE alone; the earlier
            // "follows" of this test was unmeasured. Setting the style current again gives the scale (MLeaderScaleTests).
            CadDocument document = WithStyleOfFive();
            Run(Session(document), "CMLEADERSTYLE", "Five");
            Assert.Equal(5.0, document.Database.MLeaderscale);

            var settings = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Five"));
            settings.Scale = 3.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Five", settings).Succeeded);
            Assert.Equal(5.0, document.Database.MLeaderscale);
            Assert.Equal(3.0, CadMLeaderStyleEditor.Find(document.Database, "Five").Scale);

            Assert.True(document.Undo());
            Assert.Equal(5.0, document.Database.MLeaderscale);
            Assert.Equal(5.0, CadMLeaderStyleEditor.Find(document.Database, "Five").Scale);
        }

        [Fact]
        public void MakingTheCurrentMultileaderStyleAnnotative_MakesMLeaderscaleReadNought_AndKeepsItsValue()
        {
            CadDocument document = WithStyleOfFive();
            Run(Session(document), "CMLEADERSTYLE", "Five");
            var settings = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Five"));
            settings.Annotative = true;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Five", settings).Succeeded);
            Assert.Equal(0.0, CadMLeaderStyleEditor.ScaleVariable(document.Database));
            Assert.Equal(5.0, document.Database.MLeaderscale);
        }

        [Fact]
        public void ModifyingAnotherStyle_OrAnotherValueOfTheCurrentOne_LeavesMLeaderscaleAlone()
        {
            CadDocument document = WithStyleOfFive();
            Run(Session(document), "CMLEADERSTYLE", "Five");
            Run(Session(document), "MLEADERSCALE", "2");
            Assert.Equal(2.0, document.Database.MLeaderscale);

            var other = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            other.Scale = 7.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Standard", other).Succeeded);
            Assert.Equal(2.0, document.Database.MLeaderscale);

            var current = CadMLeaderStyleSettings.Of(CadMLeaderStyleEditor.Find(document.Database, "Five"));
            current.TextHeight = current.TextHeight + 1.0;
            Assert.True(CadMLeaderStyleEditor.Apply(document, "Five", current).Succeeded);
            Assert.Equal(2.0, document.Database.MLeaderscale);
        }

        private static CadDocument WithChildStyles()
        {
            CadDocument document = Blank();
            foreach (string name in new[] { "PARENT", "PARENT$4", "PARENT$0", "PARENTAL$4" })
            {
                document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = name });
            }

            document.Regen();
            return document;
        }

        [Fact]
        public void RenamingADimensionStyle_KeepsItsChildrenWithIt_InOneUndoStep()
        {
            CadDocument document = WithChildStyles();
            CadEditResult renamed = CadDimStyleEditor.Rename(document, "PARENT", "RENAMED");
            Assert.True(renamed.Succeeded, renamed.Message);

            DxfSymbolTable styles = document.Database.DimStyleTable;
            Assert.True(styles.Has("RENAMED"));
            Assert.True(styles.Has("RENAMED$4"));
            Assert.True(styles.Has("RENAMED$0"));
            Assert.False(styles.Has("PARENT"));
            Assert.False(styles.Has("PARENT$4"));
            Assert.False(styles.Has("PARENT$0"));

            // A style of a name that only begins as the parent's does is not its child.
            Assert.True(styles.Has("PARENTAL$4"));

            Assert.True(document.Undo());
            styles = document.Database.DimStyleTable;
            Assert.True(styles.Has("PARENT"));
            Assert.True(styles.Has("PARENT$4"));
            Assert.True(styles.Has("PARENT$0"));
            Assert.False(styles.Has("RENAMED$4"));
        }

        [Fact]
        public void ADimensionDrawnInAChildStyle_FollowsTheRenamedChild()
        {
            CadDocument document = WithChildStyles();
            DxfDatabase db = document.Database;
            CadCommandSession session = Run(Session(document), "DLI", P(0, 0), P(50, 0), P(25, 20));
            DxfRotatedDimension dim = Assert.Single(All<DxfRotatedDimension>(document.ModelSpace));
            dim.DimensionStyle = db.DimStyleTable["PARENT$0"];
            Assert.False(session.IsRunning);

            CadEditResult renamed = CadDimStyleEditor.Rename(document, "PARENT", "RENAMED");
            Assert.True(renamed.Succeeded, renamed.Message);
            Assert.Equal("RENAMED$0", dim.DimensionStyle.Name);
        }

        [Fact]
        public void RenamingADimensionStyle_IsRefused_WhenAChildsNewNameIsTaken()
        {
            CadDocument document = WithChildStyles();
            document.Database.DimStyleTable.Add(new DxfDimStyleTableRecord { Name = "RENAMED$4" });
            CadEditResult result = CadDimStyleEditor.Rename(document, "PARENT", "RENAMED");

            Assert.False(result.Succeeded);
            Assert.True(document.Database.DimStyleTable.Has("PARENT"));
            Assert.True(document.Database.DimStyleTable.Has("PARENT$4"));
            Assert.False(document.Database.DimStyleTable.Has("RENAMED"));
        }

        private static CadDocument OnALockedLayer(out string text, out string mtext)
        {
            CadDocument document = Blank();
            DxfDatabase db = document.Database;
            db.LayerTable.Add(new DxfLayerTableRecord { Name = "LK", IsLocked = true });
            var words = new DxfMText
            {
                Location = new GeoPoint3(0, 10, 0),
                TextHeight = 2.5,
                Width = 50.0,
                Contents = "mtext words",
                Layer = "LK",
            };
            db.ModelSpace.AppendEntity(words);
            var line = new DxfDBText
            {
                Position = new GeoPoint3(0, 0, 0),
                TextString = "hello",
                Height = 2.5,
                Layer = "LK",
            };
            db.ModelSpace.AppendEntity(line);
            mtext = words.Handle;
            text = line.Handle;
            return document;
        }

        [Fact]
        public void TextEditOfAnMTextOnALockedLayer_IsRefusedAsAutoCadRefusesIt_AndAsksForTheNextObject()
        {
            // Measured in AutoCAD 2021 (accoreconsole): TEXTEDIT of an MTEXT on a locked layer says "The object is on a locked
            // layer." and asks "Select an annotation object or [Mode]:" again.
            CadDocument document = OnALockedLayer(out _, out string mtext);
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { mtext });

            Assert.Null(session.Prompt.InPlace);
            Assert.Contains("The object is on a locked layer.", session.History);
            Assert.True(session.IsRunning);
            Assert.StartsWith("Select an annotation object", session.PromptText);
            UndoSteps.AssertNoEdit(document);

            Run(session, Enter);
            Assert.False(session.IsRunning);
            Assert.Equal("mtext words", Entity<DxfMText>(document, mtext).Contents);
        }

        [Fact]
        public void TextEditOfATextOnALockedLayer_IsRefusedBeforeTheEditorOpens()
        {
            CadDocument document = OnALockedLayer(out string text, out _);
            CadCommandSession session = Run(Session(document), "TEXTEDIT", new[] { text });

            Assert.Null(session.Prompt.InPlace);
            Assert.Contains("The object is on a locked layer.", session.History);
            Run(session, Enter);
            Assert.Equal("hello", Entity<DxfDBText>(document, text).TextString);
        }

        [Fact]
        public void MTextEditOnALockedLayer_IsRefusedToo_AndAnUnlockedMTextIsStillEdited()
        {
            CadDocument document = OnALockedLayer(out _, out string mtext);
            CadCommandSession session = Run(Session(document), "MTEDIT", new[] { mtext });
            Assert.Null(session.Prompt.InPlace);
            Assert.Contains("The object is on a locked layer.", session.History);
            session.Escape();

            document.Database.LayerTable["LK"].IsLocked = false;
            session = Run(Session(document), "MTEDIT", new[] { mtext });
            Assert.NotNull(session.Prompt.InPlace);
            session.Escape();
        }

        /// <summary>
        /// A drawing with the block B_ML, one multiline attribute (lines Line1 and Line2), inserted once at (40, 0) with the
        /// value "Alpha" and "Beta" on two lines.
        /// </summary>
        private static CadDocument MultilineInsert(out string insertHandle)
        {
            CadDocument document = Blank();
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "TM", "Prompt", "Line1", "Line2", Enter, P(0, 0), P(25, -10));
            Assert.False(session.IsRunning);
            Run(session, "-BLOCK", "B_ML", "0,0", "L", Enter);
            Run(session, "ATTREQ", "0");
            Run(session, "-INSERT", "B_ML", "40,0", "1", "1", "0");
            Assert.False(session.IsRunning);

            DxfBlockReference insert = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            Assert.True(Assert.Single(insert.AttributeCollection).IsMTextAttribute);
            insertHandle = insert.Handle;
            string handle = insertHandle;

            // The value is set in an edit of its own, so that an undo of a later edit goes back to it.
            Assert.True(
                document
                    .ApplyEdit(
                        "TEST",
                        new[]
                        {
                            new CadEditRecord(CadEditRecordKind.PropertyChanged, handle, "Attributes", null, null),
                        },
                        s =>
                        {
                            DxfAttributeReference attribute = Entity<DxfBlockReference>(s.Document, handle)
                                .AttributeCollection.Single();
                            DxfMText mtext = attribute.MTextAttribute;
                            mtext.Contents = "Alpha\\PBeta";
                            attribute.MTextAttribute = mtext;
                        }
                    )
                    .Succeeded
            );
            Assert.Equal("Alpha\\PBeta", TheAttribute(document, handle).MTextAttribute.Contents);
            return document;
        }

        private static DxfAttributeReference TheAttribute(CadDocument document, string insertHandle) =>
            Entity<DxfBlockReference>(document, insertHandle).AttributeCollection.Single();

        [Fact]
        public void Attsync_KeepsTheLinesOfAMultilineAttribute()
        {
            CadDocument document = MultilineInsert(out string insert);
            DxfAttributeDefinition definition = document
                .Database.BlockTable["B_ML"]
                .OfType<DxfAttributeDefinition>()
                .Single();
            definition.Height = definition.Height + 1.0;
            CadCommandSession session = Run(Session(document), "ATTSYNC", "N", "B_ML");

            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = TheAttribute(document, insert);
            Assert.True(attribute.IsMTextAttribute);
            Assert.Equal("Alpha\\PBeta", attribute.MTextAttribute.Contents);
        }

        [Fact]
        public void Attredef_KeepsTheLinesOfAMultilineAttribute()
        {
            CadDocument document = MultilineInsert(out string insert);
            CadCommandSession session = Session(document);
            Run(session, "-ATTDEF", "M", Enter, "TM", "Prompt", "New1", "New2", Enter, P(100, 0), P(125, -10));
            Assert.False(session.IsRunning);
            string definition = All<DxfAttributeDefinition>(document.ModelSpace).Single().Handle;

            Run(session, "ATTREDEF", "B_ML", new[] { definition }, Enter, P(100, 0));
            Assert.False(session.IsRunning);

            DxfBlockReference remade = Assert.Single(All<DxfBlockReference>(document.ModelSpace));
            DxfAttributeReference attribute = Assert.Single(remade.AttributeCollection);
            Assert.True(attribute.IsMTextAttribute);
            Assert.Equal("Alpha\\PBeta", attribute.MTextAttribute.Contents);
            Assert.NotEqual(insert, remade.Handle);
        }

        [Fact]
        public void TheEnhancedAttributeEditor_ShowsAndWritesTheLinesOfAMultilineAttribute()
        {
            CadDocument document = MultilineInsert(out string insert);
            Assert.Equal("Alpha\\PBeta", CadCommands.Rows(document, insert).Rows.Single().Value);

            CadCommandSession session = Session(document);
            string shown = null;
            session.UiRequested += (sender, e) =>
            {
                if (e.Name == "EATTEDIT" && e.Payload is CadAttributeEditRequest request)
                {
                    shown = request.Rows[0].Value;
                    request.Rows[0].Value = "Gamma\r\nDelta";
                    request.Action = CadDialogAction.Ok;
                    e.Handled = true;
                }
            };
            Run(session, "EATTEDIT", new[] { insert });

            Assert.Equal("Alpha\\PBeta", shown);
            DxfAttributeReference attribute = TheAttribute(document, insert);
            Assert.True(attribute.IsMTextAttribute);
            Assert.Equal("Gamma\\PDelta", attribute.MTextAttribute.Contents);
            Assert.True(document.Undo());
            Assert.Equal("Alpha\\PBeta", TheAttribute(document, insert).MTextAttribute.Contents);
        }

        [Fact]
        public void Attipedit_OfAMultilineAttribute_OffersItsLines_AndKeepsThemWhenTheValueIsWrittenBack()
        {
            CadDocument document = MultilineInsert(out string insert);
            CadCommandSession session = Run(Session(document), "ATTIPEDIT", new[] { insert });

            CadInPlaceEdit edit = session.Prompt.InPlace;
            Assert.NotNull(edit);
            Assert.Equal("Alpha\\PBeta", edit.Value);

            Run(session, "Gamma\\PDelta");
            Assert.False(session.IsRunning);
            DxfAttributeReference attribute = TheAttribute(document, insert);
            Assert.True(attribute.IsMTextAttribute);
            Assert.Equal("Gamma\\PDelta", attribute.MTextAttribute.Contents);
        }

        [Fact]
        public void AddStandard_KeepsTheCurrentStyle_WhereItNamesAStyleTheDrawingHas()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.Add(document, "PLAN-NOTE", null).Succeeded);
            Assert.True(CadMLeaderStyleEditor.SetCurrent(document, "PLAN-NOTE").Succeeded);
            Assert.Null(CadMLeaderStyleEditor.Find(document.Database, "Standard"));

            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);

            Assert.NotNull(CadMLeaderStyleEditor.Find(document.Database, "Standard"));
            Assert.Equal("PLAN-NOTE", CadMLeaderStyleEditor.Current(document.Database));
            Assert.Equal("PLAN-NOTE", document.Database.MLeaderstyle);
        }

        [Fact]
        public void AddStandard_MakesStandardCurrent_WhereTheDrawingNamesNoStyleOfItsOwn()
        {
            CadDocument document = Blank();
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);

            Assert.Equal("Standard", CadMLeaderStyleEditor.Current(document.Database));
            Assert.Equal("Standard", document.Database.MLeaderstyle);
        }

        [Fact]
        public void ADrawingOpenedWithNoStyle_IsGivenAutoCadsNoStyleStandard_InMillimetresToo()
        {
            // Measured in AutoCAD 2021 (accoreconsole, a DXF with MEASUREMENT 1 and no multileader style): text and arrows 4, gap 2,
            // landing 0.36, break 0.125 and right attachment 178 = 6.
            var seed = new DxfDatabase("AC1027");
            seed.SetHeader("$MEASUREMENT", new DxfTypedValue(70, "1"));
            CadDocument document = CadDocument.From(seed, "metric.dxf");
            Assert.True(CadMLeaderStyleEditor.AddStandard(document).Succeeded);

            DxfMLeaderStyle standard = CadMLeaderStyleEditor.Find(document.Database, "Standard");
            Assert.Equal(4.0, standard.ArrowSize);
            Assert.Equal(4.0, standard.TextHeight);
            Assert.Equal(2.0, standard.LandingGap);
            Assert.Equal(0.36, standard.DoglegLength, 9);
            Assert.Equal(0.125, standard.BreakSize, 9);
            Assert.Equal(
                DxfTextAttachmentType.AttachmentBottomOfTopLine,
                standard.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );
        }

        [Fact]
        public void TheMetricTemplate_HasAcadisoDwtsStandard_AndTheImperialOneAcadDwts()
        {
            // Measured in AutoCAD 2021 (accoreconsole on acadiso.dwt and acad.dwt): right attachment 178 = 1 in both.
            DxfMLeaderStyle metric = CadMLeaderStyleEditor.Find(CadTemplate.CreateMetric(), "Standard");
            Assert.Equal(4.0, metric.ArrowSize);
            Assert.Equal(4.0, metric.TextHeight);
            Assert.Equal(2.0, metric.LandingGap);
            Assert.Equal(8.0, metric.DoglegLength);
            Assert.Equal(3.75, metric.BreakSize);
            Assert.Equal(
                DxfTextAttachmentType.AttachmentMiddleOfTop,
                metric.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );

            DxfMLeaderStyle imperial = CadMLeaderStyleEditor.Find(CadTemplate.CreateImperial(), "Standard");
            Assert.Equal(0.18, imperial.ArrowSize, 9);
            Assert.Equal(0.18, imperial.TextHeight, 9);
            Assert.Equal(0.09, imperial.LandingGap, 9);
            Assert.Equal(0.36, imperial.DoglegLength, 9);
            Assert.Equal(0.125, imperial.BreakSize, 9);
            Assert.Equal(
                DxfTextAttachmentType.AttachmentMiddleOfTop,
                imperial.GetTextAttachmentType(DxfLeaderDirectionType.RightLeader)
            );
        }

        [Fact]
        public void TheShippedTemplates_HoldTheStandardMultileaderAndTableStyles()
        {
            string sample = System.IO.Path.Combine(
                CadSupportFolders.Default.FolderOf(CadSupportKind.DrawingTemplates),
                CadTemplate.SampleFileName
            );
            string sheets = System.IO.Path.Combine(
                OpenCAD2D.SheetSets.CadSheetSetExamples.ShippedFolder,
                OpenCAD2D.SheetSets.CadSheetSetExamples.TemplateFileName
            );

            foreach (string path in new[] { sample, sheets })
            {
                DxfDatabase shipped = CadDrawingFile.Open(path);
                Assert.NotNull(CadMLeaderStyleEditor.Find(shipped, "Standard"));
                Assert.NotNull(CadTableStyleEditor.Find(shipped, "Standard"));
            }
        }
    }
}
