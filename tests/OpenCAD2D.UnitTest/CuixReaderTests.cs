using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Plugins;
using OpenCAD2D.Tests;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>The reading of a CUIX (M32): what a tool's partial customization file holds, and what a bad one does.</summary>
    public sealed class CuixReaderTests : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "m32-" + Guid.NewGuid().ToString("N"));

        public CuixReaderTests() => Directory.CreateDirectory(_folder);

        public void Dispose() => Directory.Delete(_folder, true);

        private string At(string name) => Path.Combine(_folder, name);

        private static CadCuix Read(string path)
        {
            Assert.True(CadCuix.TryRead(path, out CadCuix cuix, out string refused), refused);
            return cuix;
        }

        private static string Refused(string path)
        {
            Assert.False(CadCuix.TryRead(path, out CadCuix cuix, out string refused));
            Assert.Null(cuix);
            return refused;
        }

        [Fact]
        public void TheMenus_AreThoseThatAreNotSubmenus_InTheFilesOrder()
        {
            CadCuix cuix = Read(CuixFiles.Steelwork().Write(At("steelwork.cuix")));

            Assert.Equal("STEELWORK", cuix.Name);
            Assert.Equal(new[] { "&Members", "Help" }, cuix.Menus.Select(m => m.Title));
            List<CadCuixMenuItem> members = cuix.Menus[0].Items;
            Assert.Equal(4, members.Count);
            Assert.Equal("&Column", members[0].Text);
            Assert.Equal("^C^C_CIRCLE;0,0;5;", members[0].Macro.Command);
            Assert.Equal("Draws a column", members[0].Macro.Help);
            Assert.True(members[2].IsSeparator);
            Assert.Equal("Bolt &groups", members[3].Submenu.Title);
            Assert.Equal("Two bolts", members[3].Submenu.Items.Single().Text);
            Assert.Equal(4, cuix.Macros.Count);
            Assert.Empty(cuix.Faults);
        }

        [Fact]
        public void TheRibbon_HasTabsPanelsRowsSubPanelsListsAndTheSlideOut()
        {
            var file = new CuixFiles("STEEL")
                .Macro("ID_A", "Alpha", "^C^CLINE")
                .Macro("ID_B", "Beta", "^C^CCIRCLE")
                .Panel(
                    "P1",
                    "Members",
                    CuixFiles.Launcher("ID_B"),
                    CuixFiles.Row(
                        CuixFiles.Button("ID_A", "LargeWithText", "Alpha\nbeam"),
                        CuixFiles.Button("ID_B", "LargeWithoutText"),
                        CuixFiles.Separator,
                        CuixFiles.SubPanel(
                            CuixFiles.Row(CuixFiles.Button("ID_A", "SmallWithText")),
                            CuixFiles.Row(CuixFiles.Toggle("ID_B", "Snap")),
                            CuixFiles.Row(
                                CuixFiles.Split(
                                    "Bolts",
                                    "SplitFollow",
                                    CuixFiles.Button("ID_A", "SmallWithoutText", "Two"),
                                    CuixFiles.Button("ID_B", "SmallWithoutText", "Four")
                                )
                            )
                        ),
                        CuixFiles.Split("Lines", "DropDownFollow", CuixFiles.Button("ID_A", "SmallWithText"))
                    ),
                    CuixFiles.Break,
                    CuixFiles.Row(CuixFiles.Button("ID_B", "SmallWithoutText"))
                )
                .Tab("T1", "Steel plan", "P1", "NOPE");

            CadCuix cuix = Read(file.Write(At("steel.cuix")));

            CadCuixTab tab = Assert.Single(cuix.Tabs);
            Assert.Equal("Steel plan", tab.Title);
            CadCuixPanel panel = Assert.Single(tab.Panels);
            Assert.Equal("Members", panel.Title);
            Assert.Equal("Beta", panel.Launcher.Name);
            List<CadCuixItem> row = Assert.Single(panel.Rows);
            Assert.Equal(
                new[]
                {
                    CadCuixItemKind.Button,
                    CadCuixItemKind.Button,
                    CadCuixItemKind.Separator,
                    CadCuixItemKind.SubPanel,
                    CadCuixItemKind.List,
                },
                row.Select(i => i.Kind)
            );
            Assert.Equal("Alpha\nbeam", row[0].Text);
            Assert.True(row[0].IsLarge && row[0].ShowText);
            Assert.True(row[1].IsLarge && !row[1].ShowText);
            Assert.Equal(3, row[3].Rows.Count);
            Assert.Equal(CadCuixItemKind.Toggle, row[3].Rows[1].Single().Kind);
            CadCuixItem split = row[3].Rows[2].Single();
            Assert.True(split.IsSplit && split.FollowsPick);
            Assert.Equal(new[] { "Two", "Four" }, split.Items.Select(i => i.Text));
            Assert.False(row[4].IsSplit);
            Assert.Single(Assert.Single(panel.SlideOutRows));
            Assert.Equal("the tab Steel plan has no panel NOPE", Assert.Single(cuix.Faults));
        }

        [Fact]
        public void WhatTheAppDoesNotShow_IsCountedByKind()
        {
            var file = new CuixFiles("K")
                .Macro("ID_A", "Alpha", "^C^CLINE")
                .Menu("PM_C", "Context", "POP501", CuixFiles.Item("Alpha", "ID_A"))
                .Menu("PM_M", "Real", null, CuixFiles.Item("Alpha", "ID_A"))
                .Panel(
                    "P",
                    "P",
                    CuixFiles.Row(
                        "<RibbonControl UID=\"C\" Id=\"AcLayerCombo\"/>",
                        "<RibbonCommandButton UID=\"D\" Text=\"Own of AutoCAD\"/>",
                        CuixFiles.Button("ID_A")
                    )
                )
                .Tab("T", "Shown", "P")
                .Tab("ID_Ctx", "Contextual", "P")
                .Contextual("ID_Ctx")
                .Part("ToolbarRoot.cui", "<ToolbarRoot><Toolbar UID=\"1\"/><Toolbar UID=\"2\"/></ToolbarRoot>")
                .Part("DoubleClickRoot.cui", "<DoubleClickRoot><DoubleClickAction UID=\"1\"/></DoubleClickRoot>");

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Equal(new[] { "Real" }, cuix.Menus.Select(m => m.Title));
            Assert.Equal("Shown", Assert.Single(cuix.Tabs).Title);
            Dictionary<string, int> counted = cuix.Ignored.ToDictionary(k => k.Key, k => k.Value);
            Assert.Equal(2, counted["toolbar"]);
            Assert.Equal(1, counted["double click action"]);
            Assert.Equal(1, counted["contextual tab"]);
            Assert.Equal(1, counted["shortcut menu"]);
            Assert.Equal(2, counted["system control"]);
        }

        [Fact]
        public void AReferenceToNothing_IsLeftOutAndNamed()
        {
            var file = new CuixFiles("K")
                .Macro("ID_A", "Alpha", "^C^CLINE")
                .Menu(
                    "PM",
                    "Real",
                    null,
                    CuixFiles.Item("Alpha", "ID_A"),
                    CuixFiles.Item("Lost", "ID_NONE"),
                    CuixFiles.Submenu("PM_NONE")
                );

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Single(cuix.Menus[0].Items);
            Assert.Equal(
                new[] { "the menu item Lost has no macro ID_NONE", "the menu Real has no submenu PM_NONE" },
                cuix.Faults
            );
        }

        [Fact]
        public void AMenuThatHoldsItself_Ends()
        {
            var file = new CuixFiles("K")
                .Macro("ID_A", "Alpha", "^C^CLINE")
                .Menu("TOP", "Top", null, CuixFiles.Submenu("A"))
                .Menu("A", "A", null, CuixFiles.Item("Alpha", "ID_A"), CuixFiles.Submenu("A"));

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Equal("the menu A holds itself", Assert.Single(cuix.Faults));
            Assert.Single(cuix.Menus[0].Items[0].Submenu.Items);
        }

        [Fact]
        public void SubmenusThatDoubleAtEveryLevel_EndAtTheMost()
        {
            var file = new CuixFiles("K").Macro("ID_A", "Alpha", "^C^CLINE");
            file.Menu("TOP", "Top", null, CuixFiles.Submenu("L0"), CuixFiles.Submenu("L0"));

            for (int i = 0; i < 15; i++)
            {
                file.Menu("L" + i, "L" + i, null, CuixFiles.Submenu("L" + (i + 1)), CuixFiles.Submenu("L" + (i + 1)));
            }

            file.Menu("L15", "L15", null, CuixFiles.Item("Alpha", "ID_A"));

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Contains(cuix.Faults, f => f.Contains("more than 20000 items"));
        }

        [Fact]
        public void AMacroOfAHundredThousandCharacters_IsLeftOutAndNamed()
        {
            var file = new CuixFiles("K")
                .Macro("ID_Long", "Long one", new string('x', 100000))
                .Macro("ID_A", "Alpha", "^C^CLINE")
                .Menu("PM", "Real", null, CuixFiles.Item("Alpha", "ID_A"), CuixFiles.Item("Long", "ID_Long"));

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Equal("Alpha", Assert.Single(cuix.Menus[0].Items).Text);
            Assert.Equal("the macro of Long one is 100,000 characters long", cuix.Faults[0]);
        }

        [Fact]
        public void APictureNamedByAPath_IsNotRead()
        {
            File.WriteAllBytes(At("secret.bmp"), new byte[] { 1, 2, 3 });
            var file = new CuixFiles("K")
                .Macro("ID_A", "Alpha", "^C^CLINE", "..\\secret.bmp", "C:/secret.bmp")
                .Macro("ID_B", "Beta", "^C^CLINE", "RCDATA_16_LINE", "gone.bmp")
                .Menu("PM", "Real", null, CuixFiles.Item("Alpha", "ID_A"));

            CadCuix cuix = Read(file.Write(At("sub" + Path.DirectorySeparatorChar + "k.cuix")));

            Assert.Empty(cuix.Images);
            Assert.Equal(
                new[]
                {
                    "the picture ..\\secret.bmp is a path outside the file",
                    "the picture C:/secret.bmp is a path outside the file",
                    "the picture gone.bmp cannot be read",
                },
                cuix.Faults
            );
        }

        [Fact]
        public void APicture_IsTakenFromTheFileElseFromBesideIt()
        {
            File.WriteAllBytes(At("beside.png"), new byte[] { 9 });
            var file = new CuixFiles("K")
                .Macro("ID_A", "Alpha", "^C^CLINE", "inside.bmp", "beside.png")
                .Part("inside.bmp", new byte[] { 1, 2 });

            CadCuix cuix = Read(file.Write(At("k.cuix")));

            Assert.Equal(new byte[] { 1, 2 }, cuix.Images["inside.bmp"]);
            Assert.Equal(new byte[] { 9 }, cuix.Images["beside.png"]);
        }

        [Theory]
        [InlineData("old.cui", "<CustSection/>", "old menu file")]
        [InlineData("old.mnu", "***MENUGROUP=OLD", "old menu file")]
        [InlineData("bad.cuix", "not a zip", "is not a CUIX file, or it is damaged")]
        [InlineData("empty.cuix", "", "is not a CUIX file, or it is damaged")]
        public void WhatIsNoCuix_IsRefusedInWords(string name, string content, string words)
        {
            File.WriteAllText(At(name), content);

            Assert.Contains(words, Refused(At(name)));
        }

        [Fact]
        public void AFileThatIsNotThere_IsRefused() => Assert.Contains("was not found", Refused(At("none.cuix")));

        [Fact]
        public void ACutOffFile_IsRefused()
        {
            string path = CuixFiles.Steelwork().Write(At("cut.cuix"));
            byte[] whole = File.ReadAllBytes(path);
            File.WriteAllBytes(path, whole.Take(whole.Length / 2).ToArray());

            Assert.Contains("cut.cuix", Refused(path));
        }

        [Fact]
        public void AZipWithNoMenuGroup_IsRefused()
        {
            string path = CuixFiles.Steelwork().Part("MenuGroup.cui", (byte[])null).Write(At("m.cuix"));

            Assert.Equal("m.cuix holds no MenuGroup.cui: it is not a CUIX file.", Refused(path));
        }

        [Fact]
        public void AnEntityBomb_IsRefused()
        {
            var bomb = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE b [<!ENTITY a0 \"aaaaaaaaaa\">");

            for (int i = 1; i < 10; i++)
            {
                bomb.Append("<!ENTITY a" + i + " \"");

                for (int j = 0; j < 10; j++)
                {
                    bomb.Append("&a" + (i - 1) + ";");
                }

                bomb.Append("\">");
            }

            bomb.Append("]><MenuGroup Name=\"&a9;\"/>");
            string path = CuixFiles.Steelwork().Part("MenuGroup.cui", bomb.ToString()).Write(At("b.cuix"));

            Assert.StartsWith("b.cuix cannot be read:", Refused(path));
        }

        [Fact]
        public void ADamagedRibbonPart_LeavesTheMenus()
        {
            string path = CuixFiles.Steelwork().Part("RibbonRoot.cui", "<RibbonRoot><oops").Write(At("s.cuix"));

            CadCuix cuix = Read(path);

            Assert.Equal(2, cuix.Menus.Count);
            Assert.StartsWith("RibbonRoot.cui cannot be read:", Assert.Single(cuix.Faults));
        }

        [Fact]
        public void APartOfMoreThan16Megabytes_IsNotTakenApart()
        {
            string path = CuixFiles
                .Steelwork()
                .Part("PopMenuRoot.cui", "<PopMenuRoot>" + new string(' ', 17 * 1024 * 1024) + "</PopMenuRoot>")
                .Write(At("big.cuix"));

            CadCuix cuix = Read(path);

            Assert.Empty(cuix.Menus);
            Assert.Contains("larger than 16 MB", Assert.Single(cuix.Faults));
        }

        [Fact]
        public void TheCustomizationOfAutoCadItself_IsRefused()
        {
            string path = new CuixFiles("ACAD").Write(At("acad.cuix"));

            Assert.Equal("It is AutoCAD's own customization; OpenCAD2D has its own ribbon.", Refused(path));
        }

        [Fact]
        public void AGroupLoaded_IsNotLoadedTwice_AndANewerFileTakesItsPlace()
        {
            var store = new CadCustomizations(p => true);
            string path = CuixFiles.Steelwork().Write(At("steelwork.cuix"));

            CadCustomizationResult first = store.Load(path);

            Assert.Equal(new[] { "Customization group STEELWORK loaded: 2 menus, 4 commands." }, first.Lines);
            Assert.Equal(new[] { "Customization group STEELWORK is loaded already." }, store.Load(path).Lines);

            store.Load(new CuixFiles("OTHER").Write(At("other.cuix")));
            string newer = new CuixFiles("steelwork").Write(At("newer.cuix"));
            CadCustomizationResult second = store.Load(newer);

            Assert.True(second.Succeeded);
            Assert.Equal(path, second.Replaced);
            Assert.Equal(new[] { "steelwork", "OTHER" }, store.Groups.Select(g => g.Name));

            Assert.True(store.Unload("STEELWORK").Succeeded);
            Assert.Equal(new[] { "OTHER" }, store.Groups.Select(g => g.Name));
            Assert.Equal(new[] { "Customization group STEELWORK is not loaded." }, store.Unload("STEELWORK").Lines);
        }

        [Fact]
        public void TheLineNamesWhatIsNotShown()
        {
            string path = CuixFiles
                .Steelwork()
                .Part("ToolbarRoot.cui", "<ToolbarRoot><Toolbar UID=\"1\"/></ToolbarRoot>")
                .Write(At("s.cuix"));

            Assert.Equal(
                "Customization group STEELWORK loaded: 2 menus, 4 commands. 1 toolbar is not shown.",
                new CadCustomizations(p => true).Load(path).Lines.Single()
            );
        }

        [Fact]
        public void AFileThatIsNotTrusted_IsNotRead_AndABundlesGroupStays()
        {
            string path = CuixFiles.Steelwork().Write(At("s.cuix"));
            var refusing = new CadCustomizations(p => false);

            Assert.False(refusing.Load(path).Succeeded);
            Assert.Empty(refusing.Groups);

            var store = new CadCustomizations(p => true);
            store.Load(path, At("Steel.bundle"));

            Assert.Equal(
                new[] { "Customization group STEELWORK comes and goes with Steel.bundle." },
                store.Unload("STEELWORK").Lines
            );
            Assert.Single(store.Groups);
        }
    }
}
