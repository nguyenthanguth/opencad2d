using System;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The Esc poll an endless AutoLISP loop is stopped with (E4-01): a press is a change from up to down, so that an Esc still
    /// held from the question just ended does not cancel the routine that follows.
    /// </summary>
    public sealed class CadEscapePollTests
    {
        [Fact]
        public void AKeyThatGoesDown_IsOnePressUntilItIsReleased()
        {
            bool down = false;
            var poll = new CadEscapePoll(() => down);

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
            var poll = new CadEscapePoll(() => true);

            poll.Pressed();

            Assert.False(poll.Pressed());
            Assert.False(poll.Pressed());
        }

        [Fact]
        public void ANullKeyReader_IsRefused()
        {
            Assert.Throws<ArgumentNullException>(() => new CadEscapePoll(null));
        }
    }
}
