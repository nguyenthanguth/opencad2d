using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using OpenCAD2D.Lisp;
using Xunit;
using static OpenCAD2D.UnitTest.EditingDrawings;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// Esc while a routine of AutoLISP runs (E4-01). AutoCAD 2021 stops <c>(while T 1)</c> with <c>; error: Function
    /// cancelled</c>, calls <c>*error*</c> with that text and stays alive; here the window's thread waits for the
    /// evaluation, so the interpreter asks the host now and then (<see cref="LispInterpreter.InterruptPoll"/>) and a
    /// request (<see cref="LispInterpreter.Interrupt"/>) ends the evaluation at its next loop turn or function call.
    /// </summary>
    [Collection("LispSerial")]
    public sealed class LispInterruptTests : IDisposable
    {
        private const int TimeLimit = 5000;

        public LispInterruptTests()
        {
            LispApplication.Reset();
        }

        public void Dispose()
        {
            LispApplication.Reset();
            WaitingRoutines.EndAll();
        }

        // Feeds the line on a thread of its own, as the window's thread does, and sends the interrupt from here after a short
        // while; says whether the line came back in time. A hung one is left behind (a background thread).
        private static bool FeedThenInterrupt(CadCommandSession session, string line, out long milliseconds)
        {
            var thread = new Thread(() => session.Feed(line)) { IsBackground = true };
            thread.Start();
            Thread.Sleep(150);
            var watch = Stopwatch.StartNew();
            session.Lisp.Interrupt();
            bool done = thread.Join(TimeLimit);
            milliseconds = watch.ElapsedMilliseconds;
            return done;
        }

        [Fact]
        public void AnEndlessWhileLoop_EndsWithFunctionCancelledWhenInterrupted()
        {
            CadCommandSession session = Session(Blank());

            bool done = FeedThenInterrupt(session, "(while T 1)", out long milliseconds);

            Assert.True(done, "the loop did not end within " + TimeLimit + " ms");
            Assert.True(milliseconds < 1000, "took " + milliseconds + " ms");
            Assert.Contains(session.History, l => l.Contains("; error: Function cancelled"));
            Assert.False(session.Lisp.IsEvaluating);
            Assert.False(session.IsLispWaiting);
        }

        [Fact]
        public void TheErrorFunction_IsCalledWithFunctionCancelled()
        {
            CadCommandSession session = Run(Session(Blank()), "(defun *error* (m) (setq msg m) (princ))");

            bool done = FeedThenInterrupt(session, "(while T 1)", out _);

            Assert.True(done);
            Assert.Equal("Function cancelled", session.Lisp.GetValue("MSG"));
            Assert.DoesNotContain(session.History, l => l.Contains("Hard error"));
        }

        [Fact]
        public void AfterTheInterrupt_TheSessionEvaluatesAgain()
        {
            CadCommandSession session = Session(Blank());
            Assert.True(FeedThenInterrupt(session, "(while T 1)", out _));

            Run(session, "(setq after (+ 1 2))");

            Assert.Equal("3", LispInterpreter.Print(session.Lisp.GetValue("AFTER"), true));
        }

        [Fact]
        public void AnInterruptThatCameWhenNothingRuns_DoesNotCancelTheNextEvaluation()
        {
            var interpreter = new LispInterpreter();

            interpreter.Interrupt();
            LispResult result = interpreter.Run("(progn (setq n 0) (repeat 1000 (setq n (1+ n))) n)");

            Assert.False(result.Failed);
            Assert.Equal("1000", LispInterpreter.Print(result.Value, true));
        }

        [Theory]
        [InlineData("(repeat 2000000000 (setq x 1))")]
        [InlineData("(while T (vl-catch-all-apply '+ '(1 2)))")]
        [InlineData("(progn (defun spin () (while T (setq x (1+ (if x x 0))))) (spin))")]
        public void EveryKindOfLoop_EndsWhenInterrupted(string form)
        {
            var interpreter = new LispInterpreter();
            var reply = new List<LispResult>();
            var thread = new Thread(() => reply.Add(interpreter.Run(form))) { IsBackground = true };
            thread.Start();
            Thread.Sleep(150);

            interpreter.Interrupt();

            Assert.True(thread.Join(TimeLimit), "the evaluation did not end");
            Assert.Contains("Function cancelled", reply.Single().Output);
        }

        [Fact]
        public void TheHostPoll_IsAskedWhileTheEvaluationRuns_AndTrueEndsIt()
        {
            var interpreter = new LispInterpreter();
            int asked = 0;
            interpreter.InterruptPoll = () => Interlocked.Increment(ref asked) >= 3;
            var reply = new List<LispResult>();
            var thread = new Thread(() => reply.Add(interpreter.Run("(while T 1)"))) { IsBackground = true };
            thread.Start();

            Assert.True(thread.Join(TimeLimit), "the evaluation did not end");
            Assert.True(Volatile.Read(ref asked) >= 3);
            Assert.Contains("Function cancelled", reply.Single().Output);
        }

        [Fact]
        public void ARoutineThatFinishesQuickly_IsNeverCancelledByThePoll()
        {
            var interpreter = new LispInterpreter { InterruptPoll = () => false };

            LispResult result = interpreter.Run("(progn (setq n 0) (repeat 100 (setq n (1+ n))) n)");

            Assert.Equal("100", LispInterpreter.Print(result.Value, true));
        }

        [Fact]
        public void DeepRecursion_StillEndsAtTheStackLimit()
        {
            var interpreter = new LispInterpreter();

            LispResult result = interpreter.Run("(progn (defun down (n) (1+ (down (1+ n)))) (down 0))");

            Assert.Contains("internal stack limit reached", result.Output);
            Assert.False(interpreter.IsEvaluating);
        }

        [Fact]
        public void AnInterruptWhileTheRoutineWaitsForAPoint_DoesNotCancelItAfterTheAnswer()
        {
            CadCommandSession session = Run(Session(Blank()), "(setq p (getpoint \"P: \"))");
            Assert.True(session.IsLispWaiting);

            session.Lisp.Interrupt();
            Run(session, "1,2");

            Assert.False(session.IsLispWaiting);
            Assert.Equal("(1.0 2.0 0.0)", LispInterpreter.Print(session.Lisp.GetValue("P"), true));
        }
    }
}
