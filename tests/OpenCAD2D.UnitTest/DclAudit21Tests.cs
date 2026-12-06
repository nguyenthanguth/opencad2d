using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using OpenCAD2D.Dcl;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    public sealed class DclAudit21Tests : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "oc2d-dcl-a21-" + Guid.NewGuid().ToString("N")
        );

        public DclAudit21Tests()
        {
            Directory.CreateDirectory(_root);
        }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                {
                    Directory.Delete(_root, true);
                }
            }
            catch { }
        }

        private static DclFile Parse(string text, IDictionary<string, string> files = null) =>
            DclParser.Parse(text, @"C:\dcl\test.dcl", (name, from) =>
                files != null && files.TryGetValue(name, out string body)
                    ? new KeyValuePair<string, string>(@"C:\dcl\" + name, body)
                    : (KeyValuePair<string, string>?)null
            );

        // Row #16: Overflowing layout dimensions (width = 1e308, height / aspect_ratio = +Inf) stay finite and valid.
        [Fact]
        public void DclLayout_AndScriptHost_ClampOverflowingDimensionsAndNeverProduceNaNOrInfinity()
        {
            DclFile file = Parse(
                "d : dialog { "
                    + ": image { key = \"im\"; height = 10; aspect_ratio = 1e-308; fixed_width = true; alignment = centered; } "
                    + ": button { key = \"b\"; width = 1e308; label = \"Go\"; } "
                    + "ok_only; }"
            );
            var dialog = new DclDialog(file.NewDialog("d"), 1, "d", null);
            dialog.Initialise();

            IReadOnlyDictionary<DclTile, DclRect> placed = DclLayout.Arrange(dialog.Root, new DclMetrics());

            foreach (DclRect rect in placed.Values)
            {
                Assert.False(double.IsNaN(rect.X) || double.IsInfinity(rect.X));
                Assert.False(double.IsNaN(rect.Y) || double.IsInfinity(rect.Y));
                Assert.False(double.IsNaN(rect.Width) || double.IsInfinity(rect.Width));
                Assert.False(double.IsNaN(rect.Height) || double.IsInfinity(rect.Height));
                Assert.True(rect.Width >= 0 && rect.Height >= 0);
            }

            var host = new DclScriptHost(new[] { "click b", "esc" });
            host.Open(dialog);
            DclEvent ev = host.Next(dialog);
            Assert.Equal(DclEventKind.Tile, ev.Kind);
            Assert.True(ev.X >= 0 && ev.Y >= 0);
        }

        // Row #55: Self-extending a tile 2+ times in the same file (or after @include) does not falsely report a loop.
        [Fact]
        public void DclParser_SupportsMultipleSameFileSelfExtensions()
        {
            DclFile file = Parse(
                "b : button { label = \"One\"; }\n"
                    + "b : b { width = 10; }\n"
                    + "b : b { height = 2; }\n"
                    + "d : dialog { : b { key = \"k\"; } ok_only; }"
            );
            DclTile k = file.NewDialog("d").Find("k");
            Assert.Equal("One", k.Get("label"));
            Assert.Equal(10, k.GetInteger("width"));
            Assert.Equal(2, k.GetInteger("height"));

            var files = new Dictionary<string, string> { ["base_ext.dcl"] = "b : button { label = \"Inc\"; }" };
            DclFile incExt = Parse(
                "@include \"base_ext.dcl\"\n"
                    + "b : b { width = 8; }\n"
                    + "b : b { height = 3; }\n"
                    + "d : dialog { : b { key = \"k\"; } ok_only; }",
                files
            );
            DclTile k2 = incExt.NewDialog("d").Find("k");
            Assert.Equal("Inc", k2.Get("label"));
            Assert.Equal(8, k2.GetInteger("width"));
            Assert.Equal(3, k2.GetInteger("height"));

            // S1: self-extension written before a later non-cyclic definition parses as on base (last definition wins),
            // while real self-extension cycles still report "Tile \"b\" loops.".
            DclFile forward = Parse(
                "b : b { key = \"bb\"; label = \"x\"; }\n"
                    + "b : button { label = \"y\"; }\n"
                    + "d : dialog { b; ok_only; }"
            );
            DclTile fb = forward.NewDialog("d").Children[0];
            Assert.Equal("button", fb.Kind);
            Assert.Equal("y", fb.Get("label"));

            DclException singleLoop = Assert.Throws<DclException>(() => Parse("b : b { }"));
            Assert.Equal("Tile \"b\" loops.", singleLoop.What);
            DclException doubleLoop = Assert.Throws<DclException>(() =>
                Parse("b : b { label = \"1\"; }\nb : b { label = \"2\"; }")
            );
            Assert.Equal("Tile \"b\" loops.", doubleLoop.What);
        }

        // Row #56 (part 1) & S2: Definitions before @include are visible inside the included file and resolve in the outer file's scope.
        [Fact]
        public void DclParser_ExposesDefinitionsBeforeIncludeToIncludedFile()
        {
            var files = new Dictionary<string, string>
            {
                ["dlg.dcl"] = "d : dialog { my_btn; ok_only; }",
                ["inc.dcl"] = "base_x : toggle { label = \"inner\"; }\nk : my_btn { key = \"kk\"; }",
            };
            DclFile file = Parse("my_btn : button { label = \"Before\"; width = 12; }\n@include \"dlg.dcl\"", files);

            DclTile dialog = file.NewDialog("d");
            Assert.NotNull(dialog);
            Assert.Contains(dialog.Descendants(), t =>
                t.Kind == "button" && t.Get("label") == "Before" && t.GetInteger("width") == 12
            );

            // S2: my_btn defined in outer resolves its parent base_x in outer's scope (button/outer), not inc.dcl's (toggle/inner).
            DclFile scoped = Parse(
                "base_x : button { label = \"outer\"; }\n"
                    + "my_btn : base_x { }\n"
                    + "@include \"inc.dcl\"\n"
                    + "d : dialog { k; : my_btn { key = \"mm\"; } ok_only; }",
                files
            );
            DclTile scopedDialog = scoped.NewDialog("d");
            DclTile kk = scopedDialog.Find("kk");
            DclTile mm = scopedDialog.Find("mm");
            Assert.Equal("button", kk.Kind);
            Assert.Equal("outer", kk.Get("label"));
            Assert.Equal("button", mm.Kind);
            Assert.Equal("outer", mm.Get("label"));
        }

        // Row #57: radio_button initial value normalized to "0"/"1" and mutual exclusion enforced in radio_cluster.
        [Fact]
        public void DclDialog_NormalizesRadioButtonInitialValueAndEnforcesMutualExclusion()
        {
            DclFile file = Parse(
                "d : dialog { "
                    + ": radio_column { key = \"rc\"; "
                    + "  : radio_button { key = \"r1\"; value = \"1\"; } "
                    + "  : radio_button { key = \"r2\"; value = \"1\"; } "
                    + "} "
                    + ": radio_column { key = \"rc2\"; "
                    + "  : radio_button { key = \"r3\"; value = \"2\"; } "
                    + "} ok_only; }"
            );
            var dialog = new DclDialog(file.NewDialog("d"), 1, "d", null);
            dialog.Initialise();

            Assert.Equal("0", dialog.GetValue(dialog.Find("r1")));
            Assert.Equal("1", dialog.GetValue(dialog.Find("r2")));
            Assert.Equal("r2", dialog.GetValue(dialog.Find("rc")));
            Assert.Equal("0", dialog.GetValue(dialog.Find("r3")));
        }

        // Row #58: DclLibrary rejects root-relative/drive-relative paths and continues past invalid support folders.
        [Fact]
        public void DclLibrary_RejectsRootRelativePathsAndSkipsInvalidFolders()
        {
            string validPath = Path.Combine(_root, "valid.dcl");
            File.WriteAllText(validPath, "d : dialog { ok_only; }", new UTF8Encoding(false));

            // Invalid folder containing '|' before valid folder must not abort the search.
            var libWithBad = new DclLibrary(() => new[] { @"C:\bad|dir", _root });
            int id = libWithBad.Load("valid.dcl");
            Assert.True(id > 0);

            // Root-relative path must not resolve against CWD / drive root even when folders list is non-empty.
            string rootRelative = validPath.Substring(Path.GetPathRoot(validPath).Length - 1);
            Assert.StartsWith("\\", rootRelative, StringComparison.Ordinal);
            string prevCwd = Environment.CurrentDirectory;

            try
            {
                Environment.CurrentDirectory = _root;
                var libRoot = new DclLibrary(() => new[] { Path.Combine(_root, "other") });
                Assert.Equal(-1, libRoot.Load(rootRelative));

                // Drive-relative path (e.g. D:valid.dcl) resolves as on base (AutoCAD findfile resolves drive-relative paths).
                string drivePrefix = Path.GetPathRoot(validPath).Substring(0, 2);
                Assert.True(libRoot.Load(drivePrefix + "valid.dcl") > 0);
            }
            finally
            {
                Environment.CurrentDirectory = prevCwd;
            }
        }

        // Row #72: Nested radio_cluster isolation, SetValue(tile, null) safety, slider scientific/overflow clamping.
        [Fact]
        public void DclDialog_IsolatesNestedRadioClustersGuardsNullAndClampsSliderScientificOrOverflow()
        {
            DclFile file = Parse(
                "d : dialog { "
                    + ": radio_column { key = \"outer\"; "
                    + "  : radio_button { key = \"r1\"; } "
                    + "  : radio_row { key = \"inner\"; "
                    + "    : radio_button { key = \"r2\"; value = \"1\"; } "
                    + "  } "
                    + "} "
                    + ": list_box { key = \"lb\"; list = \"a\\nb\"; } "
                    + ": slider { key = \"sl\"; min_value = 0; max_value = 100; value = 1e2; } "
                    + "ok_only; }"
            );
            var dialog = new DclDialog(file.NewDialog("d"), 1, "d", null);
            dialog.Initialise();

            // (1) Nested radio_cluster isolation.
            Assert.Equal(string.Empty, dialog.GetValue(dialog.Find("outer")));
            Assert.Equal("r2", dialog.GetValue(dialog.Find("inner")));
            dialog.SetValue(dialog.Find("r1"), "1");
            Assert.Equal("r1", dialog.GetValue(dialog.Find("outer")));
            Assert.Equal("1", dialog.GetValue(dialog.Find("r2")));
            Assert.Equal("r2", dialog.GetValue(dialog.Find("inner")));

            // (2) SetValue(tile, null) does not throw NullReferenceException.
            dialog.SetValue(dialog.Find("outer"), null);
            Assert.Equal(string.Empty, dialog.GetValue(dialog.Find("outer")));
            dialog.SetValue(dialog.Find("lb"), null);
            Assert.Equal(string.Empty, dialog.GetValue(dialog.Find("lb")));

            // (3) Slider parses scientific notation and clamps integer overflow to max/min.
            Assert.Equal("100", dialog.GetValue(dialog.Find("sl")));
            dialog.SetValue(dialog.Find("sl"), "99999999999");
            Assert.Equal("100", dialog.GetValue(dialog.Find("sl")));
            dialog.SetValue(dialog.Find("sl"), "-99999999999");
            Assert.Equal("0", dialog.GetValue(dialog.Find("sl")));
        }

        // Row #73: Include depth limit, bottom-up inheritance limit, DclScriptHost focus tracking & Type leave ordering.
        [Fact]
        public void DclParser_LimitsIncludeDepthAndBottomUpInheritance_AndScriptHostUpdatesFocusAndDefersTypeAfterLeave()
        {
            // (1a) Deep @include chain (> 128) throws DclException instead of StackOverflowException.
            Assert.Throws<DclException>(() => DclParser.Parse("@include \"f1.dcl\"", @"C:\dcl\f0.dcl", (name, from) =>
                {
                    int n = int.Parse(name.Substring(1, name.Length - 5));
                    string body = n < 200 ? "@include \"f" + (n + 1) + ".dcl\"" : "d : dialog { ok_only; }";
                    return new KeyValuePair<string, string>(@"C:\dcl\" + name, body);
                }));

            // (1b) Bottom-up inheritance chain (> 128) throws DclException just like top-down.
            var bottomUp = new StringBuilder("t0 : text { label = \"x\"; }\n");
            for (int i = 1; i <= 150; i++)
            {
                bottomUp.Append("t").Append(i).Append(" : t").Append(i - 1).Append(" { }\n");
            }
            Assert.Throws<DclException>(() => Parse(bottomUp.ToString()));

            // (2a) DclScriptHost updates FocusKey on click so subsequent "enter" activates the clicked button.
            string dclPath = Path.Combine(_root, "focus.dcl");
            File.WriteAllText(
                dclPath,
                "f : dialog { "
                    + ": edit_box { key = \"eb\"; } "
                    + ": edit_box { key = \"eb2\"; } "
                    + ": button { key = \"b1\"; label = \"B1\"; } "
                    + "ok_cancel; }",
                new UTF8Encoding(false)
            );
            string slashed = dclPath.Replace('\\', '/');

            CadCommandSession sess1 = Session(Blank());
            sess1.DclHost = new DclScriptHost(new[] { "type eb \"hi\"", "click b1", "enter", "esc" });
            LispResult r1 = sess1.Lisp.Run(
                "(setq id (load_dialog \""
                    + slashed
                    + "\")) (new_dialog \"f\" id) "
                    + "(action_tile \"eb\" \"(setq EVLOG (cons (list 'eb $reason) EVLOG))\") "
                    + "(action_tile \"b1\" \"(setq EVLOG (cons (list 'b1 $reason) EVLOG))\") "
                    + "(start_dialog) (reverse EVLOG)"
            );
            Assert.False(r1.Failed, r1.Error);
            // eb left (reason 2), b1 clicked (reason 1), enter pressed b1 again (reason 1) — NOT eb!
            Assert.Equal("((EB 2) (B1 1) (B1 1))", LispInterpreter.Print(r1.Value, true));

            // (2b) DclScriptHost runs eb's leave action ($reason = 2) BEFORE mutating eb2's value.
            CadCommandSession sess2 = Session(Blank());
            sess2.DclHost = new DclScriptHost(new[] { "type eb \"1\"", "type eb2 \"2\"", "esc" });
            LispResult r2 = sess2.Lisp.Run(
                "(setq id (load_dialog \""
                    + slashed
                    + "\")) (new_dialog \"f\" id) "
                    + "(action_tile \"eb\" \"(setq SEEN (get_tile \\\"eb2\\\"))\") "
                    + "(action_tile \"eb2\" \"(setq FINAL $value)\") "
                    + "(start_dialog) (list SEEN FINAL)"
            );
            Assert.False(r2.Failed, r2.Error);
            Assert.Equal("(\"\" \"2\")", LispInterpreter.Print(r2.Value, true));
        }
    }
}
