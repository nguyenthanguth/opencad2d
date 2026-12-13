using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

namespace OpenCAD2D.Wpf.UnitTest
{
    /// <summary>
    /// The keys held down are one state for every thread of the test process: a test that sets them with
    /// <c>SetKeyboardState</c> for a few milliseconds (Ctrl for a shortcut, say) is read by <c>Keyboard.Modifiers</c> on the
    /// thread of any test beside it, and the Enter of the Find Text box, whose <c>KeyBinding</c> matches only with no
    /// modifier, then starts no command. Measured: 24 of 2 000 reads on a second thread saw a Ctrl set on the first. A
    /// class that sets the keyboard state therefore sits in <see cref="ViewerSpeedCollection"/>, which runs alone.
    /// </summary>
    public sealed class KeyboardStateCollectionTests
    {
        [Fact]
        public void EveryClassThatSetsTheKeyboardState_SitsInTheCollectionThatRunsAlone()
        {
            var outside = new List<string>();

            foreach (Type type in typeof(KeyboardStateCollectionTests).Assembly.GetTypes())
            {
                Type owner = type.DeclaringType ?? type;
                bool sets = type.GetMethods(
                        BindingFlags.Public
                            | BindingFlags.NonPublic
                            | BindingFlags.Static
                            | BindingFlags.Instance
                            | BindingFlags.DeclaredOnly
                    )
                    .Any(m =>
                        (m.Attributes & MethodAttributes.PinvokeImpl) != 0
                        && (m.Name == "SetKeyboardState" || m.Name == "keybd_event" || m.Name == "SendInput")
                    );
                bool alone = owner
                    .GetCustomAttributesData()
                    .Any(a =>
                        a.AttributeType == typeof(CollectionAttribute)
                        && (string)a.ConstructorArguments[0].Value == ViewerSpeedCollection.Name
                    );

                if (sets && !alone)
                {
                    outside.Add(owner.Name);
                }
            }

            Assert.Empty(outside.Distinct().OrderBy(n => n, StringComparer.Ordinal));
        }
    }
}
