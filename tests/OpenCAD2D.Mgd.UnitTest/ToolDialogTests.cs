using System;
using System.Collections.Generic;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.Colors;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Windows;
using Xunit;
using Application = OpenCAD2D.ApplicationServices.Core.Application;
using Forms = System.Windows.Forms;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>
    /// The dialogs of colour, linetype, lineweight and files a tool shows. No window is shown: the drawing's command line
    /// answers what the app's window would.
    /// </summary>
    [Collection(DrawingCollection.Name)]
    public sealed class ToolDialogTests : Drawings
    {
        private readonly List<string> _asked = new();
        private Func<CadUiRequestEventArgs, bool> _window = _ => false;

        public ToolDialogTests()
        {
            CadCodeHost.ActiveSession = () => Session;
            CadCodeHost.MainWindow = new IntPtr(1234);
            Session.UiRequested += Answer;
        }

        public override void Dispose()
        {
            Session.UiRequested -= Answer;
            CadCodeHost.ActiveSession = null;
            CadCodeHost.MainWindow = IntPtr.Zero;
            base.Dispose();
        }

        private void Answer(object sender, CadUiRequestEventArgs e)
        {
            if (e.Name == "TOOLPICK" || e.Name == "GETFILED")
            {
                _asked.Add(e.Name);
                e.Handled = _window(e);
            }
        }

        private void Picks(Action<CadToolPick> choose) =>
            _window = e =>
            {
                var pick = (CadToolPick)e.Payload;
                pick.Accepted = true;
                choose(pick);
                return true;
            };

        private void Cancels() => _window = _ => true;

        [Fact]
        public void A_colour_dialog_starts_on_ByLayer_and_gives_back_what_is_chosen()
        {
            var dialog = new ColorDialog();
            Assert.True(dialog.Color.IsByLayer);
            Assert.True(dialog.IncludeByBlockByLayer);

            Picks(pick =>
            {
                Assert.Equal(CadToolPickKind.Color, pick.Kind);
                Assert.True(pick.Color.IsByLayer);
                Assert.True(pick.OffersByLayerAndByBlock && pick.IndexTab && pick.TrueColorTab);
                pick.Color = DxfColor.FromColorIndex(DxfColorMethod.ByAci, 1);
            });

            Assert.Equal(Forms.DialogResult.OK, dialog.ShowDialog());
            Assert.Equal((short)1, dialog.Color.ColorIndex);
            Assert.Equal(ColorMethod.ByAci, dialog.Color.ColorMethod);

            Picks(pick => pick.Color = DxfColor.FromRgb(10, 20, 30));
            Assert.True(dialog.ShowModal());
            Assert.Equal(Color.FromRgb(10, 20, 30), dialog.Color);
        }

        [Fact]
        public void A_cancelled_colour_dialog_keeps_the_colour_and_one_closed_on_it_keeps_the_object()
        {
            var book = new ColorDialog { Color = Color.FromRgb(1, 2, 3) };
            Color before = book.Color;

            Cancels();
            Assert.Equal(Forms.DialogResult.Cancel, book.ShowDialog());
            Assert.False(book.ShowModal());
            Assert.Same(before, book.Color);

            Picks(_ => { });
            Assert.Equal(Forms.DialogResult.OK, book.ShowDialog());
            Assert.Same(before, book.Color);
        }

        [Fact]
        public void The_tabs_and_ByBlock_ByLayer_are_told_to_the_window()
        {
            var dialog = new ColorDialog { IncludeByBlockByLayer = false };
            var seen = new List<string>();
            Picks(pick => seen.Add($"{pick.IndexTab} {pick.TrueColorTab} {pick.OffersByLayerAndByBlock}"));

            dialog.SetDialogTabs(ColorDialog.ColorTabs.ACITab);
            dialog.ShowDialog();
            dialog.SetDialogTabs(ColorDialog.ColorTabs.TrueColorTab);
            dialog.ShowDialog();
            dialog.SetDialogTabs(ColorDialog.ColorTabs.ColorBookTab);
            dialog.ShowDialog();

            Assert.Equal(new[] { "True False False", "False True False", "True True False" }, seen);
            Assert.Throws<ArgumentNullException>(() => dialog.Color = null);
        }

        [Fact]
        public void A_linetype_dialog_gives_the_id_of_the_drawings_linetype()
        {
            Database db = HostApplicationServices.WorkingDatabase;
            var dialog = new LinetypeDialog();
            Assert.True(dialog.Linetype.IsNull);
            Assert.True(dialog.IncludeByBlockByLayer);

            Picks(pick =>
            {
                Assert.Equal(CadToolPickKind.Linetype, pick.Kind);
                Assert.Null(pick.Linetype);
                pick.Linetype = "BYLAYER";
            });
            Assert.Equal(Forms.DialogResult.OK, dialog.ShowDialog());
            Assert.Equal(db.ByLayerLinetype, dialog.Linetype);

            // Shown again it opens on what it holds.
            Picks(pick =>
            {
                Assert.Equal("ByLayer", pick.Linetype);
                pick.Linetype = "Continuous";
            });
            Assert.True(dialog.ShowModal());
            Assert.Equal(db.ContinuousLinetype, dialog.Linetype);

            Cancels();
            Assert.Equal(Forms.DialogResult.Cancel, dialog.ShowDialog());
            Assert.Equal(db.ContinuousLinetype, dialog.Linetype);

            // A side database made the working one is not what the window lists.
            using var side = new Database(true, true);
            HostApplicationServices.WorkingDatabase = side;
            Picks(pick => pick.Linetype = "ByBlock");
            dialog.ShowDialog();
            Assert.Same(db, dialog.Linetype.Database);
        }

        [Fact]
        public void A_lineweight_dialog_gives_the_width_chosen()
        {
            var dialog = new LineWeightDialog();
            Assert.Equal(LineWeight.ByLayer, dialog.LineWeight);

            foreach (LineWeight weight in Enum.GetValues<LineWeight>())
            {
                dialog.LineWeight = weight;
                Picks(pick => Assert.Equal((int)weight, (int)pick.Lineweight));
                Assert.Equal(Forms.DialogResult.OK, dialog.ShowDialog());
                Assert.Equal(weight, dialog.LineWeight);
            }

            Picks(pick => pick.Lineweight = (DxfLineWeight)50);
            Assert.True(dialog.ShowModal());
            Assert.Equal(LineWeight.LineWeight050, dialog.LineWeight);

            Cancels();
            Assert.False(dialog.ShowModal());
            Assert.Equal(LineWeight.LineWeight050, dialog.LineWeight);
        }

        [Fact]
        public void A_file_to_open_is_asked_with_the_flags_of_getfiled()
        {
            var dialog = new OpenFileDialog(
                "Pick lists",
                "D:\\lists\\a.txt",
                "txt;csv",
                "Lists",
                OpenFileDialog.OpenFileDialogFlags.AllowMultiple | OpenFileDialog.OpenFileDialogFlags.AllowAnyExtension
            );
            Assert.Equal(string.Empty, dialog.Filename);
            Assert.Empty(dialog.GetFilenames());

            _window = e =>
            {
                CadGetFileRequest request = e.GetFile;
                Assert.Equal(
                    "Pick lists|D:\\lists\\a.txt|txt;csv",
                    $"{request.Title}|{request.DefaultName}|{request.Extension}"
                );
                Assert.Equal(4, request.Flags & 0x1F);
                Assert.True(request.AllowsMultiple);
                Assert.False(request.FoldersOnly);
                e.Answer = "D:\\lists\\a.txt|D:\\lists\\b.csv";
                return true;
            };

            Assert.Equal(Forms.DialogResult.OK, dialog.ShowDialog());
            Assert.Equal("D:\\lists\\a.txt", dialog.Filename);
            Assert.Equal(new[] { "D:\\lists\\a.txt", "D:\\lists\\b.csv" }, dialog.GetFilenames());

            // Cancel forgets what was chosen before.
            _window = _ => true;
            Assert.False(dialog.ShowModal());
            Assert.Equal(string.Empty, dialog.Filename);
            Assert.Empty(dialog.GetFilenames());
        }

        [Fact]
        public void A_folder_is_asked_for_as_a_folder_and_a_file_to_write_as_a_new_file()
        {
            var folders = new OpenFileDialog(
                null,
                null,
                null,
                null,
                OpenFileDialog.OpenFileDialogFlags.AllowFoldersOnly
            );
            _window = e =>
            {
                Assert.True(e.GetFile.FoldersOnly);
                Assert.Equal(0, e.GetFile.Flags & 1);
                e.Answer = "D:\\out";
                return true;
            };
            Assert.Equal(Forms.DialogResult.OK, folders.ShowDialog());
            Assert.Equal("D:\\out", folders.Filename);

            var save = new SaveFileDialog(
                "Write",
                "b.txt",
                "txt",
                "Out",
                SaveFileDialog.SaveFileDialogFlags.DoNotWarnIfFileExist
            );
            _window = e =>
            {
                Assert.Equal(33, e.GetFile.Flags);
                Assert.False(e.GetFile.AllowsMultiple);
                e.Answer = "D:\\out\\b.txt";
                return true;
            };
            Assert.True(save.ShowModal());
            Assert.Equal("D:\\out\\b.txt", save.Filename);
        }

        private static IEnumerable<Action> EveryDialog() =>
            new Action[]
            {
                () => new ColorDialog().ShowDialog(),
                () => new LinetypeDialog().ShowDialog(),
                () => new LineWeightDialog().ShowDialog(),
                () => new OpenFileDialog("t", "", "", "n", 0).ShowDialog(),
                () => new SaveFileDialog("t", "", "", "n", 0).ShowDialog(),
            };

        [Fact]
        public void With_no_window_or_a_program_driving_the_app_each_is_refused_in_words()
        {
            Picks(_ => { });
            CadCodeHost.MainWindow = IntPtr.Zero;

            foreach (Action show in EveryDialog())
            {
                var refused = Assert.Throws<InvalidOperationException>(show);
                Assert.Contains("needs the window of OpenCAD2D", refused.Message);
            }

            CadCodeHost.MainWindow = new IntPtr(1234);
            Session.FeedForProgram(() =>
            {
                foreach (Action show in EveryDialog())
                {
                    Assert.Throws<InvalidOperationException>(show);
                }

                return true;
            });
            Assert.Empty(_asked);

            // A window that shows none, a test's: told too, never a result made up.
            _window = _ => false;

            foreach (Action show in EveryDialog())
            {
                Assert.Throws<InvalidOperationException>(show);
            }
        }

        [Fact]
        public void A_dialog_is_shown_from_a_command_and_from_Idle_and_is_told_as_modal()
        {
            var told = new List<string>();
            Picks(_ => told.Add("asked"));
            EventHandler enter = (s, e) => told.Add("enter");
            EventHandler leave = (s, e) => told.Add("leave");
            Application.EnterModal += enter;
            Application.LeaveModal += leave;

            try
            {
                Command(() => new ColorDialog().ShowDialog());
                new LineWeightDialog().ShowDialog();
            }
            finally
            {
                Application.EnterModal -= enter;
                Application.LeaveModal -= leave;
            }

            Assert.Equal(new[] { "enter", "asked", "leave", "enter", "asked", "leave" }, told);
        }

        [Fact]
        public void A_commands_dialog_is_asked_of_the_window_on_the_drawings_thread()
        {
            var threads = new List<int>();
            var chosen = new List<Forms.DialogResult>();
            CadCommandSession session = CommandRun.Session(_ => chosen.Add(new ColorDialog().ShowDialog()));
            CadCodeHost.ActiveSession = () => session;
            session.UiRequested += (s, e) =>
            {
                if (e.Name == "TOOLPICK")
                {
                    threads.Add(Environment.CurrentManagedThreadId);
                    e.Handled = true;
                }
            };

            session.Feed("Q");

            Assert.Equal(new[] { Environment.CurrentManagedThreadId }, threads);
            Assert.Equal(new[] { Forms.DialogResult.Cancel }, chosen);
            Tool.AssertEnded(session);
        }

        [Fact]
        public void A_dialog_from_a_thread_of_its_own_is_refused_and_none_is_asked()
        {
            Picks(_ => { });
            Exception thrown = null;
            var thread = new System.Threading.Thread(() =>
                thrown = Record.Exception(() => new ColorDialog().ShowDialog())
            );
            thread.Start();
            thread.Join();

            Assert.NotNull(thrown);
            Assert.Empty(_asked);
        }
    }
}
