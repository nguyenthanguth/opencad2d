using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// System variables tools and LISP programs use, as AutoCAD 2021 keeps them (measured in accoreconsole): USERS1 to
    /// USERS5, the drafting aids of a session with no window, the Z of INSBASE, real variables kept as they are set, and the
    /// events of a value set again.
    /// </summary>
    public sealed class SystemVariableC63Tests
    {
        private static CadCommandSession NewSession() =>
            new CadCommandSession(CadDocument.From(new DxfDatabase("AC1032"), "c63.dxf"));

        private static object Get(CadCommandSession session, string name) => session.Editor.GetVariable(name);

        private static void Set(CadCommandSession session, string name, object value) =>
            session.Editor.SetVariable(name, value);

        private static void Type(CadCommandSession session, params string[] words)
        {
            session.Start(words[0]);

            foreach (string word in words.Skip(1))
            {
                session.Feed(word);
            }
        }

        [Theory]
        [InlineData("USERS1")]
        [InlineData("USERS2")]
        [InlineData("USERS3")]
        [InlineData("USERS4")]
        [InlineData("USERS5")]
        public void A_USERS_variable_holds_words_of_any_length_and_starts_empty(string name)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(string.Empty, Get(session, name));

            var words = new string('x', 1024);
            Set(session, name, words);
            Assert.Equal(words, Get(session, name));

            Set(session, name, "  spaced  ");
            Assert.Equal("  spaced  ", Get(session, name));

            Set(session, name, "none");
            Set(session, name, ".");
            Assert.Equal(string.Empty, Get(session, name));

            Assert.Throws<ArgumentException>(() => Set(session, name, 5));
            Assert.Throws<ArgumentException>(() => Set(session, name, 2.5));
        }

        [Fact]
        public void USERS_typed_at_SETVAR_keeps_its_spaces_a_period_empties_it_and_Enter_keeps_it()
        {
            CadCommandSession session = NewSession();
            Type(session, "SETVAR", "USERS1", "typed words here");
            Assert.Equal("typed words here", Get(session, "USERS1"));
            Type(session, "SETVAR", "USERS1", string.Empty);
            Assert.Equal("typed words here", Get(session, "USERS1"));
            Type(session, "USERS1", ".");
            Assert.Equal(string.Empty, Get(session, "USERS1"));
        }

        [Fact]
        public void USERS_is_undone_and_redone_and_leaves_the_drawing_unmodified()
        {
            CadCommandSession session = NewSession();
            Type(session, "SETVAR", "USERS2", "none");
            Type(session, "SETVAR", "USERS2", "two");
            Assert.False(session.Document.IsModified);
            session.Start("U");
            Assert.Equal("none", Get(session, "USERS2"));
            session.Start("REDO");
            Assert.Equal("two", Get(session, "USERS2"));
        }

        [Theory]
        [InlineData("PICKBOX", 3, 0, 50)]
        [InlineData("APERTURE", 10, 1, 50)]
        [InlineData("AUTOSNAP", 63, -32768, 32767)]
        [InlineData("CURSORSIZE", 5, 1, 100)]
        [InlineData("POLARMODE", 0, 0, 15)]
        [InlineData("DYNMODE", 3, -3, 3)]
        public void A_session_with_no_window_keeps_the_drafting_aids(string name, int start, int least, int most)
        {
            CadCommandSession session = NewSession();
            Assert.Equal(start, Get(session, name));
            Set(session, name, least);
            Assert.Equal(least, Get(session, name));
            Set(session, name, most);
            Assert.Equal(most, Get(session, name));
            Assert.Throws<ArgumentException>(() => Set(session, name, most + 1));
            Assert.Throws<ArgumentException>(() => Set(session, name, least - 1));
            Assert.False(session.Document.IsModified);
        }

        [Fact]
        public void POLARANG_is_kept_in_radians_with_no_window()
        {
            CadCommandSession session = NewSession();
            Assert.Equal(Math.PI / 2, (double)Get(session, "POLARANG"), 12);
            Set(session, "POLARANG", 0.5);
            Assert.Equal(0.5, (double)Get(session, "POLARANG"), 12);
        }

        [Fact]
        public void INSBASE_keeps_its_Z()
        {
            CadCommandSession session = NewSession();
            Set(session, "INSBASE", new[] { 1.0, 2.0, 3.0 });
            Assert.Equal(new[] { 1.0, 2.0, 3.0 }, Get(session, "INSBASE"));
            Set(session, "INSBASE", new[] { 4.0, 5.0 });
            Assert.Equal(new[] { 4.0, 5.0, 0.0 }, Get(session, "INSBASE"));

            Type(session, "SETVAR", "INSBASE", "8,9,10");
            Assert.Equal(new[] { 8.0, 9.0, 10.0 }, Get(session, "INSBASE"));

            // A point of two coordinates takes the elevation, as AutoCAD.
            Set(session, "ELEVATION", 2.0);
            Type(session, "SETVAR", "INSBASE", "11,12");
            Assert.Equal(new[] { 11.0, 12.0, 2.0 }, Get(session, "INSBASE"));

            session.Start("U");
            Assert.Equal(new[] { 8.0, 9.0, 10.0 }, Get(session, "INSBASE"));
            session.Start("REDO");
            Assert.Equal(new[] { 11.0, 12.0, 2.0 }, Get(session, "INSBASE"));
        }

        // The reals AutoCAD 2021 reads back bit for bit after setvar, whatever their sign and size.
        private static readonly double[] Given =
        {
            0.1,
            0.5,
            1.0 / 3.0,
            -1.0,
            7.0,
            100.0,
            1.0000000000000002,
            123456789.1234568,
            57.29577951308232,
            359.999999999,
            1.0e-12,
        };

        [Theory]
        [InlineData("HPANG")]
        [InlineData("GFANG")]
        [InlineData("ANGBASE")]
        [InlineData("CHAMFERD")]
        [InlineData("CENTEREXE")]
        public void A_real_variable_set_by_a_program_reads_back_as_it_was_set(string name)
        {
            CadCommandSession session = NewSession();
            var wrong = new List<string>();

            foreach (double value in Given)
            {
                Set(session, name, value);
                double got = (double)Get(session, name);

                if (BitConverter.DoubleToInt64Bits(got) != BitConverter.DoubleToInt64Bits(value))
                {
                    wrong.Add(
                        value.ToString("R", CultureInfo.InvariantCulture)
                            + " reads "
                            + got.ToString("R", CultureInfo.InvariantCulture)
                    );
                }
            }

            Assert.Empty(wrong);
        }

        [Fact]
        public void The_drawing_holds_ANGBASE_and_CHAMFERD_within_one_turn()
        {
            CadCommandSession session = NewSession();
            Set(session, "ANGBASE", -1.0);
            Set(session, "CHAMFERD", 100.0);
            Assert.Equal(2.0 * Math.PI - 1.0, session.Document.Database.Angbase, 12);
            Assert.InRange(session.Document.Database.Chamferd, 0.0, 2.0 * Math.PI);
            Assert.Equal(-1.0, Get(session, "ANGBASE"));
            Set(session, "ANGBASE", 2.0 * Math.PI);
            session.Start("U");
            Assert.Equal(-1.0, Get(session, "ANGBASE"));
            Set(session, "ANGBASE", 0.0);
            Assert.Equal(0.0, Get(session, "ANGBASE"));
        }

        [Fact]
        public void CENTERLTSCALE_reads_back_as_it_was_set()
        {
            CadCommandSession session = NewSession();
            Set(session, "CENTERLTSCALE", 1.0 / 3.0);
            Assert.Equal(1.0 / 3.0, Get(session, "CENTERLTSCALE"));
        }

        [Theory]
        [InlineData("HPANG")]
        [InlineData("CENTEREXE")]
        [InlineData("ANGBASE")]
        public void A_real_variable_is_undone_to_what_it_was_set_to(string name)
        {
            CadCommandSession session = NewSession();
            Set(session, name, 1.0 / 3.0);
            session.Feed("(setvar \"" + name + "\" 0.7)");
            session.Start("U");
            Assert.Equal(1.0 / 3.0, Get(session, name));
            session.Start("REDO");
            Assert.Equal(0.7, Get(session, name));
        }

        [Fact]
        public void HPANG_set_by_a_program_still_hatches_at_the_angle_in_degrees()
        {
            CadCommandSession session = NewSession();
            Set(session, "HPANG", Math.PI / 4);
            Assert.Equal(45.0, session.Document.HatchSettings.Angle);
            session.Document.HatchSettings.Angle = 30.0;
            Assert.Equal(30.0 * Math.PI / 180.0, Get(session, "HPANG"));
        }

        [Fact]
        public void DIMJOGANG_refuses_an_angle_outside_its_range_without_turning_it_round()
        {
            CadCommandSession session = NewSession();
            object before = Get(session, "DIMJOGANG");
            Assert.Throws<ArgumentException>(() => Set(session, "DIMJOGANG", 100.0));
            Assert.Throws<ArgumentException>(() => Set(session, "DIMJOGANG", 123456789.1234568));
            Assert.Equal(before, Get(session, "DIMJOGANG"));
            Set(session, "DIMJOGANG", 1.0);
            Assert.Equal(1.0, (double)Get(session, "DIMJOGANG"), 12);
        }

        [Theory]
        [InlineData("SETVAR|USERI2|0", "USERI2")]
        [InlineData("USERI2|0", "USERI2")]
        [InlineData("SETVAR|LTSCALE|1", "LTSCALE")]
        [InlineData("LTSCALE|1", "LTSCALE")]
        [InlineData("SETVAR|ELEVATION|0", "ELEVATION")]
        [InlineData("SETVAR|INSBASE|0,0,0", "INSBASE")]
        [InlineData("SETVAR|USERS1|.", "USERS1")]
        [InlineData("SETVAR|CLAYER|0", "CLAYER")]
        [InlineData("SETVAR|PICKSTYLE|1", "PICKSTYLE")]
        [InlineData("SETVAR|ANGBASE|0", "ANGBASE")]
        [InlineData("SETVAR|CECOLOR|BYLAYER", "CECOLOR")]
        public void SETVAR_to_the_value_a_variable_has_is_told_as_AutoCAD_tells_it(string typed, string name)
        {
            CadCommandSession session = NewSession();
            var told = new List<string>();
            session.SystemVariableChanging += (s, e) => told.Add("changing " + e.Name);
            session.SystemVariableChanged += (s, e) => told.Add("changed " + e);

            Type(session, typed.Split('|'));

            Assert.Equal(new[] { "changing " + name, "changed " + name }, told);

            // CLAYER writes the header again, as it did before: what that marks is not what is asked here.
            Assert.False(name != "CLAYER" && session.Document.IsModified);
        }

        [Theory]
        [InlineData("SETVAR|USERI2|")]
        [InlineData("SETVAR|LTSCALE|")]
        [InlineData("SETVAR|USERS1|")]
        [InlineData("SETVAR|INSBASE|")]
        [InlineData("LTSCALE|")]
        public void Enter_at_the_prompt_of_a_variable_tells_nothing(string typed)
        {
            CadCommandSession session = NewSession();
            var told = new List<string>();
            session.SystemVariableChanged += (s, e) => told.Add(e);

            Type(session, typed.Split('|'));

            Assert.Empty(told);
        }

        // Review of C63: the reals kept beside the drawing when another command writes the same variable.
        [Fact]
        public void A_real_variable_written_by_UNITS_reads_as_UNITS_wrote_it_and_U_reads_what_was_set()
        {
            CadCommandSession session = NewSession();
            Set(session, "ANGBASE", -Math.PI / 2.0);
            Type(session, "-UNITS", "2", "4", "1", "4", "0", "N");
            Assert.Equal(0.0, Get(session, "ANGBASE"));
            session.Start("U");
            Assert.Equal(-Math.PI / 2.0, Get(session, "ANGBASE"));
            session.Start("REDO");
            Type(session, "-UNITS", "2", "4", "1", "4", "270", "N");
            Assert.Equal(1.5 * Math.PI, (double)Get(session, "ANGBASE"), 9);
            Assert.True((double)Get(session, "ANGBASE") > 0.0);
        }

        [Fact]
        public void CHAMFERD_typed_at_CHAMFER_reads_as_it_was_typed()
        {
            CadCommandSession session = NewSession();
            Set(session, "CHAMFERD", -1.5 * Math.PI);
            Type(session, "CHAMFER", "A", "1", "30");
            session.Escape();
            Assert.Equal(Math.PI / 6.0, (double)Get(session, "CHAMFERD"), 9);
            Type(session, "CHAMFER", "A", "1", "90");
            session.Escape();
            Assert.Equal(Math.PI / 2.0, (double)Get(session, "CHAMFERD"), 9);
            Assert.True((double)Get(session, "CHAMFERD") > 0.0);
        }

        [Fact]
        public void USERS_set_first_is_undone_to_empty_and_keeps_its_quotes()
        {
            CadCommandSession session = NewSession();
            Set(session, "USERS1", "\"quoted\"");
            session.Feed("(setvar \"USERS1\" \"other\")");
            session.Start("U");
            Assert.Equal("\"quoted\"", Get(session, "USERS1"));
            Type(session, "SETVAR", "USERS3", "a");
            session.Start("U");
            Assert.Equal(string.Empty, Get(session, "USERS3"));
        }

        [Fact]
        public void DBMOD_says_what_of_the_drawing_is_not_saved()
        {
            string folder = NewFolder();

            try
            {
                CadCommandSession session = NewSession();
                Assert.Equal(0, Get(session, "DBMOD"));
                Set(session, "USERS1", "kept nowhere");
                Set(session, "PICKBOX", 8);
                Assert.Equal(0, Get(session, "DBMOD"));
                Set(session, "LTSCALE", 2.0);
                Assert.Equal(4, Get(session, "DBMOD"));
                Type(session, "LINE", "0,0", "10,10", string.Empty);
                Assert.Equal(5, Get(session, "DBMOD"));
                session.Start("U");
                session.Start("U");
                Assert.Equal(5, Get(session, "DBMOD"));
                session.Document.SaveAs(Path.Combine(folder, "dbmod.dxf"));
                Assert.Equal(0, Get(session, "DBMOD"));
                Type(session, "LINE", "0,0", "10,10", string.Empty);
                Assert.Equal(5, Get(session, "DBMOD"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void DWGTITLED_and_SAVENAME_tell_of_the_file_and_the_last_save()
        {
            string folder = NewFolder();

            try
            {
                CadCommandSession session = NewSession();
                Assert.Equal(0, Get(session, "DWGTITLED"));
                Assert.Equal(string.Empty, Get(session, "SAVENAME"));
                string path = Path.Combine(folder, "titled.dxf");
                session.Document.SaveAs(path);
                Assert.Equal(1, Get(session, "DWGTITLED"));
                Assert.Equal(path, Get(session, "SAVENAME"));

                // A copy is no save of the drawing: AutoCAD 2021's DXFOUT leaves SAVENAME.
                session.Document.SaveCopy(Path.Combine(folder, "copy.dxf"), "AC1032");
                Assert.Equal(path, Get(session, "SAVENAME"));
                string second = Path.Combine(folder, "second.dwg");
                session.Document.SaveAs(second);
                session.Document.Save();
                Assert.Equal(second, Get(session, "SAVENAME"));

                var opened = new CadCommandSession(CadDocument.Open(path));
                Assert.Equal(1, Get(opened, "DWGTITLED"));
                Assert.Equal(string.Empty, Get(opened, "SAVENAME"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public void TEMPPREFIX_LOGINNAME_and_SAVEFILE_answer_with_no_window()
        {
            CadCommandSession session = NewSession();
            Assert.Equal(Path.GetTempPath(), Get(session, "TEMPPREFIX"));
            Assert.Equal(Environment.UserName, Get(session, "LOGINNAME"));
            Assert.Equal(string.Empty, Get(session, "SAVEFILE"));
        }

        [Theory]
        [InlineData("DBMOD")]
        [InlineData("DWGTITLED")]
        [InlineData("TEMPPREFIX")]
        [InlineData("LOGINNAME")]
        [InlineData("SAVEFILE")]
        [InlineData("SAVENAME")]
        public void What_tells_of_the_drawing_and_the_computer_is_read_only(string name)
        {
            CadCommandSession session = NewSession();
            object before = Get(session, name);
            Assert.ThrowsAny<Exception>(() => Set(session, name, before));
            Type(session, "SETVAR", name);
            Assert.False(session.IsRunning);
            Assert.Contains(session.History, line => line.EndsWith("(read only)", StringComparison.Ordinal));
        }

        [Fact]
        public void HPANG_set_by_a_program_reads_back_bit_for_bit_after_a_hatch_angle_is_undone()
        {
            CadCommandSession session = NewSession();
            Set(session, "HPANG", 0.5);
            Type(session, "-HATCH", "P", "ANSI31", "1", "30", string.Empty);
            Assert.Equal(30.0 * Math.PI / 180.0, (double)Get(session, "HPANG"), 12);
            session.Start("U");
            Assert.Equal(0.5, Get(session, "HPANG"));
            session.Start("REDO");
            Assert.Equal(30.0 * Math.PI / 180.0, (double)Get(session, "HPANG"), 12);

            Set(session, "HPANG", 0.5);
            Type(session, "SETVAR", "HPANG", "40");
            session.Start("U");
            Assert.Equal(0.5, Get(session, "HPANG"));
            session.Start("REDO");
            Assert.Equal(40.0 * Math.PI / 180.0, (double)Get(session, "HPANG"), 12);
        }

        private static string NewFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "c63_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }
    }
}
