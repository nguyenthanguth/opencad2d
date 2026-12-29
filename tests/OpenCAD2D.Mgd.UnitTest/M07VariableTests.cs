using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.Geometry;
using Xunit;

namespace OpenCAD2D.Mgd.UnitTest
{
    /// <summary>Every variable of Database written into a document's drawing: the app says the same, and U takes it back.</summary>
    [Collection(DrawingCollection.Name)]
    public sealed class M07VariableTests : Drawings
    {
        private static IEnumerable<object> Candidates(Type type, object now)
        {
            if (type == typeof(bool))
            {
                yield return !(bool)now;
            }
            else if (type == typeof(int) || type == typeof(short) || type == typeof(byte))
            {
                int n = Convert.ToInt32(now, CultureInfo.InvariantCulture);

                foreach (int value in new[] { n + 1, n == 0 ? 2 : n - 1, 1, 0 })
                {
                    if (value >= 0)
                    {
                        yield return Convert.ChangeType(value, type, CultureInfo.InvariantCulture);
                    }
                }
            }
            else if (type == typeof(double))
            {
                yield return (double)now + 0.25;
                yield return 0.5;
            }
            else if (type == typeof(Point3d))
            {
                yield return new Point3d(1.5, 2.5, 3.5);
            }
            else if (type == typeof(Point2d))
            {
                yield return new Point2d(1.5, 2.5);
            }
            else if (type.IsEnum)
            {
                foreach (object value in Enum.GetValues(type))
                {
                    yield return value;
                }
            }
        }

        private string Said(string name)
        {
            try
            {
                object value = Session.Editor.GetVariable(name);
                return value is double[] point
                    ? string.Join(" ", point.Select(c => c.ToString("R", CultureInfo.InvariantCulture)))
                    : Convert.ToString(value, CultureInfo.InvariantCulture);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }

        [Fact]
        public void EveryVariableSet_IsWhatGetvarSays_AndOneUTakesItBack()
        {
            var wrong = new List<string>();
            int set = 0;
            int shown = 0;

            foreach (
                PropertyInfo property in typeof(Database)
                    .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.CanRead && p.GetSetMethod() != null && p.PropertyType != typeof(ObjectId))
                    .OrderBy(p => p.Name, StringComparer.Ordinal)
            )
            {
                object before = property.GetValue(Db);
                string name = property.Name.ToUpperInvariant();
                string said = Said(name);
                object taken = null;

                foreach (object value in Candidates(property.PropertyType, before))
                {
                    try
                    {
                        property.SetValue(Db, value);
                    }
                    catch (TargetInvocationException)
                    {
                        continue;
                    }

                    if (!Equals(property.GetValue(Db), before))
                    {
                        taken = property.GetValue(Db);
                        break;
                    }
                }

                if (taken == null)
                {
                    continue;
                }

                set++;

                // HPINHERIT: the app keeps it with its own settings, not with the drawing.
                if (said != null && name != "HPINHERIT")
                {
                    shown++;

                    if (Said(name) == said)
                    {
                        wrong.Add(name + " is shown as " + said + " still");
                    }
                }

                if (!Document.Undo())
                {
                    wrong.Add(name + " made no undo step");
                }
                else if (!Equals(property.GetValue(Db), before) || Said(name) != said)
                {
                    wrong.Add(name + " was not taken back: " + property.GetValue(Db) + " for " + before);
                }
            }

            Assert.Empty(wrong);
            Assert.True(set > 150 && shown > 100, set + " set, " + shown + " shown");
        }
    }
}
