using System;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Esc poll an endless AutoLISP loop is stopped with (E4-01): a press is a change from up to down, so that an Esc still
    /// held from the question just ended does not cancel the routine that follows; the Esc it stopped the routine with, still in
    /// the window's queue, is dropped and the ones after it are not; and the ghost Windows shows over a window that does not
    /// answer counts as the program's own.
    /// </summary>
    public sealed class CadEscapePollTests
    {
        [Fact]
        public void AKeyThatGoesDown_IsOnePressUntilItIsReleased()
        {
            bool down = false;
            var poll = new CadEscapePoll(() => down, () => 0);

            Assert.False(poll.Pressed());
            down = true;
            Assert.True(poll.Pressed());
            Assert.False(poll.Pressed());
            Assert.False(poll.Pressed());
            down = false;
            Assert.False(poll.Pressed());
            down = true;
            Assert.True(poll.Pressed());
        }

        [Fact]
        public void AKeyAlreadyDownAtTheFirstAsk_IsNotAPressWhenTheStartIsAskedFirst()
        {
            var poll = new CadEscapePoll(() => true, () => 0);

            poll.Pressed();

            Assert.False(poll.Pressed());
            Assert.False(poll.Pressed());
        }

        [Fact]
        public void ANullKeyReaderOrClock_IsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => new CadEscapePoll(null, () => 0));
            Assert.Throws<ArgumentNullException>(() => new CadEscapePoll(() => false, null));
        }

        [Fact]
        public void TheEscThatStoppedTheRoutine_IsDroppedWhenItsMessageIsTaken_AndALaterOneIsNot()
        {
            bool down = false;
            int now = 5000;
            var poll = new CadEscapePoll(() => down, () => now);

            poll.Pressed();
            now = 5100;
            down = true;
            Assert.True(poll.Pressed());
            now = 5150;
            down = false;
            poll.Pressed();
            now = 5160;
            poll.Ended();

            // The message of the press was posted at 5100, the key repeat at 5140; one typed after the routine ended is later.
            Assert.True(poll.IsQueuedPress(5100));
            Assert.True(poll.IsQueuedPress(5140));
            Assert.True(poll.IsQueuedPress(5160));
            Assert.False(poll.IsQueuedPress(5161));
            Assert.False(poll.IsQueuedPress(9000));
        }

        [Fact]
        public void AnEvaluationThatSawNoEsc_DropsNothing()
        {
            int now = 5000;
            var poll = new CadEscapePoll(() => false, () => now);

            poll.Pressed();
            poll.Ended();

            Assert.False(poll.IsQueuedPress(0));
            Assert.False(poll.IsQueuedPress(4999));
        }

        [Fact]
        public void TheDroppingStopsAtTheEndOfTheEvaluationThatSawEsc_NotAfterTheNextOne()
        {
            bool down = true;
            int now = 100;
            var poll = new CadEscapePoll(() => down, () => now);
            poll.Pressed();
            poll.Ended();
            down = false;
            now = 500;
            poll.Pressed();
            poll.Ended();

            // The second evaluation saw no Esc: the mark of the first stays, and does not reach the messages after it.
            Assert.True(poll.IsQueuedPress(100));
            Assert.False(poll.IsQueuedPress(101));
        }

        [Fact]
        public void TheClockWrapping_DoesNotMakeALaterMessageLookQueued()
        {
            int now = int.MaxValue - 10;
            var poll = new CadEscapePoll(() => true, () => now);
            poll.Pressed();
            poll.Ended();

            Assert.True(poll.IsQueuedPress(int.MaxValue - 20));
            Assert.False(poll.IsQueuedPress(int.MinValue + 5));
        }

        [Fact]
        public void TheFirstEscAfterTheMark_EndsIt_SoAnEscWeeksLaterIsNotTakenForAQueuedOne()
        {
            int now = 1000;
            var poll = new CadEscapePoll(() => true, () => now);
            poll.Pressed();
            poll.Ended();

            Assert.True(poll.IsQueuedPress(990));
            Assert.False(poll.IsQueuedPress(1100));
            Assert.False(poll.IsQueuedPress(unchecked(1000 + int.MaxValue + 5)));
        }

        [Fact]
        public void TheWindowInFront_IsOwnWhenItIsOfTheProcess_OrAGhostWhileAWindowOfTheProgramHangs()
        {
            Assert.True(CadEscapePoll.IsOwnForeground(42, "WpfWindow", 42, () => false));
            Assert.False(CadEscapePoll.IsOwnForeground(7, "Notepad", 42, () => true));
            Assert.True(CadEscapePoll.IsOwnForeground(7, "Ghost", 42, () => true));
            Assert.False(CadEscapePoll.IsOwnForeground(7, "Ghost", 42, () => false));
            Assert.False(CadEscapePoll.IsOwnForeground(7, "ghost", 42, () => true));
        }
    }
}
