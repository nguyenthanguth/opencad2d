using System;
using System.IO;
using System.Linq;
using GeometryHelper.Dxf;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using Xunit;
using Path = System.IO.Path;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Editor.Command, CommandAsync, SendStringToExecute, Invoke, the UCS and the file names.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class EditorCommandTests
    {
        private static int Count(CadCommandSession session) => session.Document.Database.ModelSpace.Count();

        private static CadCommandSession Run(Action<Editor> code, params string[] lines)
        {
            Exception thrown = null;
            CadCommandSession session = CommandRun.Session(ed =>
            {
                try
                {
                    code(ed);
                }
                catch (Exception exception)
                {
                    thrown = exception;
                }
            });
            session.Feed("Q");
            string said = Tool.Type(session, lines);
            Assert.True(thrown == null, thrown?.ToString() + "\n" + said);
            Tool.AssertEnded(session);
            return session;
        }

        [Fact]
        public void CommandsRunWithPointsNumbersAndIds_AllOfThemOneUndo()
        {
            CadCommandSession session = Run(ed =>
            {
                ed.Command("_.LINE", "0,0", new Point3d(10, 0, 0), "");
                ed.Command("_.CIRCLE", new Point2d(20, 0), (short)3);
                ObjectId last = ed.SelectLast().Value.GetObjectIds()[0];
                ed.Command("_.COPY", last, null, "0,0", "0,10");
            });

            Assert.Equal(3, Count(session));
            session.Feed("U");
            Assert.Equal(0, Count(session));
            session.Feed("REDO");
            Assert.Equal(3, Count(session));
        }

        [Fact]
        public void ACommandLeftAskingIsCancelled_WhatItMadeKept()
        {
            string after = null;
            CadCommandSession session = Run(ed =>
            {
                ed.Command("_.LINE", "0,0", "10,0");
                ed.Command("_.CIRCLE");
                after = "back";
            });

            Assert.Equal("back", after);
            Assert.Equal(1, Count(session));
            Assert.Contains(session.History, line => line.EndsWith("*Cancel*", StringComparison.Ordinal));
        }

        [Fact]
        public void WhatNoCommandTakes_IsRefused()
        {
            CadCommandSession session = Run(ed =>
            {
                Assert.Throws<ArgumentException>(() => ed.Command("_.CIRCLE", "0,0", 3.5f));
                Assert.Throws<ArgumentException>(() => ed.Command("_.ERASE", new ObjectId[0], ""));
                foreach (
                    object[] bad in new[]
                    {
                        new object[] { "_.NOSUCH" },
                        new object[] { "" },
                        new object[] { new Point3d(1, 1, 0) },
                        new object[] { "_.CIRCLE", "0,0", true },
                    }
                )
                {
                    Assert.Equal(
                        Runtime.ErrorStatus.InvalidInput,
                        Assert.Throws<Runtime.Exception>(() => ed.Command(bad)).ErrorStatus
                    );
                }

                Assert.Equal(
                    Runtime.ErrorStatus.NullObjectId,
                    Assert.Throws<Runtime.Exception>(() => ed.Command("_.ERASE", ObjectId.Null, "")).ErrorStatus
                );
                ed.Command();
                ed.Command(new object[] { null });
                ed.Command("_.LINE", "0,0", null, "");
            });

            Assert.Equal(0, Count(session));
        }

        [Fact]
        public void APause_LetsTheUserAnswer_EscEndsItWithUserBreak()
        {
            Runtime.Exception broke = null;
            CadCommandSession session = Run(
                ed =>
                {
                    ed.Command("_.LINE", "0,0", Editor.PauseToken, Editor.PauseToken, "");
                    try
                    {
                        ed.Command("_.CIRCLE", Editor.PauseToken, 5);
                    }
                    catch (Runtime.Exception exception)
                    {
                        broke = exception;
                    }
                },
                "5,5",
                "9,0",
                Tool.Esc
            );

            Assert.Equal(2, Count(session));
            Assert.Equal(Runtime.ErrorStatus.UserBreak, broke.ErrorStatus);
        }

        [Fact]
        public void AToolsCommandMayRunItself()
        {
            int depth = 0;
            string typed = null;
            Run(ed =>
            {
                if (depth++ == 0)
                {
                    ed.Command("Q", "inner");
                }
                else
                {
                    typed = ed.GetString("\nS").StringResult;
                }
            });

            Assert.Equal("inner", typed);
        }

        [Fact]
        public void CommandAsync_RunsWhenAwaited_AndWithoutAwaitAfterTheCode()
        {
            Editor.CommandResult result = null;
            int during = -1;
            CadCommandSession session = null;
            session = CommandRun.Session(ed =>
            {
                result = ed.CommandAsync("_.CIRCLE", "0,0", 2);
                during = Count(session);
                Assert.False(result.IsCompleted);
            });

            session.Feed("Q");

            Assert.Equal(0, during);
            Assert.True(result.IsCompleted);
            Assert.Equal(1, Count(session));
        }

        [Fact]
        public void ATextSent_IsTypedOnceTheCommandHasEnded()
        {
            int during = -1;
            CadCommandSession session = null;
            session = CommandRun.Session(ed =>
            {
                ed.Document.SendStringToExecute("_.LINE 0,0 10,0  ", true, false, true);
                during = Count(session);
                Assert.Throws<Runtime.Exception>(() => ed.Document.SendStringToExecute("", true, false, true));
            });

            session.Feed("Q");

            Assert.Equal(0, during);
            Assert.Equal(1, Count(session));
            Tool.AssertEnded(session);
        }

        [Fact]
        public void Invoke_CallsACommandOfAutoLisp_AndNothingElse()
        {
            CadCommandSession session = CommandRun.Session(_ =>
            {
                using var call = new ResultBuffer(new TypedValue(5005, "c:twice"), new TypedValue(5003, (short)21));
                using ResultBuffer value = ApplicationServices.Core.Application.Invoke(call);
                Assert.Equal((short)42, value.AsArray()[0].Value);
                foreach (string name in new[] { "plain", "+", "c:none" })
                {
                    using var bad = new ResultBuffer(new TypedValue(5005, name));
                    Assert.Throws<Runtime.Exception>(() => ApplicationServices.Core.Application.Invoke(bad));
                }
            });
            session.Lisp.Run("(defun c:twice (n) (* 2 n)) (defun plain () 1)");

            session.Feed("Q");

            Tool.AssertEnded(session);
            Assert.DoesNotContain(session.History, line => line.StartsWith("*Error*", StringComparison.Ordinal));
        }

        [Fact]
        public void TheUcsIsReadAndSet_AsAMatrix_AndUDoesNotTakeItBack()
        {
            Point3d picked = default;
            CadCommandSession session = Run(
                ed =>
                {
                    ed.CurrentUserCoordinateSystem =
                        Matrix3d.Displacement(new Vector3d(10, 20, 0))
                        * Matrix3d.Rotation(Math.PI / 2, Vector3d.ZAxis, Point3d.Origin);
                    Assert.Equal(10, ed.CurrentUserCoordinateSystem[0, 3], 9);
                    picked = ed.GetPoint("\nP").Value;
                },
                "1,0"
            );

            Assert.Equal(1.0, picked.X, 9);
            Assert.Equal(10, session.Ucs.Origin.X, 9);
            Assert.Equal(1, session.Ucs.XAxis.Y, 9);
            session.Feed("U");
            Assert.Equal(10, session.Ucs.Origin.X, 9);
        }

        [Fact]
        public void AScaledOrShearedMatrixIsMadeSquare_AndOneOfNoSystemIsTheWorld()
        {
            Run(ed =>
            {
                ed.CurrentUserCoordinateSystem = Matrix3d.Scaling(2, Point3d.Origin);
                Assert.True(ed.CurrentUserCoordinateSystem.IsEqualTo(Matrix3d.Identity));
                ed.CurrentUserCoordinateSystem = new Matrix3d(new double[16]);
                Assert.True(ed.CurrentUserCoordinateSystem.IsEqualTo(Matrix3d.Identity));
                Assert.Throws<Runtime.Exception>(() =>
                    ed.CurrentUserCoordinateSystem = Matrix3d.Rotation(1, Vector3d.XAxis, Point3d.Origin)
                );
            });
        }

        [Fact]
        public void SnapFindsTheModesPointOfTheObjectAtThePoint()
        {
            CadCommandSession session = null;
            session = CommandRun.Session(ed =>
            {
                ed.Command("_.LINE", "0,0", "100,0", "");
                Assert.Equal(new Point3d(100, 0, 0), ed.Snap("end", new Point3d(99.9, 0.1, 0)));
                Assert.Equal(new Point3d(50, 0, 0), ed.Snap("mid", new Point3d(99.9, 0.1, 0)));
                Assert.Equal(new Point3d(7, 7, 0), ed.Snap("non", new Point3d(7, 7, 0)));
                Assert.Throws<Runtime.Exception>(() => ed.Snap("end", new Point3d(500, 500, 0)));
                Assert.Throws<Runtime.Exception>(() => ed.Snap("bogus", new Point3d(0, 0, 0)));
            });
            var view = new CadView(1000, 500);
            view.ZoomTo(new DisplayBox(-50, -50, 150, 50), 0);
            session.View = view;

            session.Feed("Q");

            Tool.AssertEnded(session);
        }

        [Fact]
        public void InModelSpace_ThereIsATileAndNoViewportEntity()
        {
            Run(ed =>
            {
                Assert.False(ed.ActiveViewportId.IsNull);
                Assert.True(ed.CurrentViewportObjectId.IsNull);
                Assert.Throws<Runtime.Exception>(() => ed.SwitchToModelSpace());
                Assert.Throws<Runtime.Exception>(() => ed.SwitchToPaperSpace());
                Assert.False(ed.IsQuiescent);
                Assert.Equal(0, ed.InitCommandVersion(2));
                Assert.Equal(2, ed.InitCommandVersion(0));
                Assert.Equal(1, ed.GetCommandVersion());
                Assert.Throws<ArgumentException>(() => ed.StartUserInteraction((System.Windows.Window)null));
                using (ed.StartUserInteraction(IntPtr.Zero)) { }
            });
        }

        [Fact]
        public void FileNames_AreAskedOnTheCommandLine_AsAutoCadAsks()
        {
            string folder = Path.Combine(Path.GetTempPath(), "m16-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string there = Path.Combine(folder, "a.txt");
            File.WriteAllText(there, "text");

            try
            {
                PromptFileNameResult open = null;
                PromptFileNameResult kept = null;
                PromptFileNameResult offered = null;
                CadCommandSession session = Run(
                    ed =>
                    {
                        var options = new PromptOpenFileOptions("\nPick file") { Filter = "Text (*.txt)|*.txt" };
                        options.PreferCommandLine = true;
                        open = ed.GetFileNameForOpen(options);
                        var save = new PromptSaveFileOptions("\nSave to") { PreferCommandLine = true };
                        kept = ed.GetFileNameForSave(save);
                        save.InitialFileName = there;
                        save.Filter = "junk";
                        Assert.Throws<ArgumentException>(() => ed.GetFileNameForSave(save));
                        offered = ed.GetFileNameForOpen(
                            new PromptOpenFileOptions("Pick") { InitialFileName = there, PreferCommandLine = true }
                        );
                    },
                    "",
                    there.Substring(0, there.Length - 4).Replace('\\', '/'),
                    there,
                    "n",
                    ""
                );

                Assert.Equal(there, open.StringResult);
                Assert.Equal(PromptStatus.Cancel, kept.Status);
                Assert.Equal(there, offered.StringResult);
                Assert.Contains("Filename cannot be blank", session.History);
                Assert.Contains(session.History, line =>
                    line.StartsWith(there + " already exists, do you want to replace it?")
                );
            }
            finally
            {
                File.Delete(there);
                Directory.Delete(folder);
            }
        }
    }
}
