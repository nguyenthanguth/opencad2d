using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D.Lisp
{
    /// <summary>
    /// What a routine does with a dynamic block through ActiveX, as AutoCAD 2021 answers it (measured in the full application on
    /// DOOR, SIGN, NEEDLE and PANEL made by <c>define_dynamic_block</c>): <c>GetDynamicBlockProperties</c> of a block reference
    /// gives its properties, <c>ResetBlock</c> and <c>ConvertToStaticBlock</c> change it, and a property
    /// (<c>IAcadDynamicBlockReferenceProperty</c>) has a name, a value, the values allowed, its units, whether it is read only,
    /// shown and described.
    /// </summary>
    internal sealed partial class LispActiveX
    {
        private const string DynamicPropertyInterface = "IAcadDynamicBlockReferenceProperty";

        /// <summary>
        /// Which property of a block reference a property value stands for: its place among the properties and its name. A new one
        /// at each read, so that two values of a property are not <c>equal</c>, as AutoCAD gives a new object each time.
        /// </summary>
        private sealed class LispAxDynamicProperty
        {
            internal LispAxDynamicProperty(int index, string name)
            {
                Index = index;
                Name = name;
            }

            internal int Index { get; }

            internal string Name { get; }
        }

        private void RegisterDynamicBlockMembers()
        {
            Func<LispVlaObject, bool> reference = OfInterfaces("IAcadBlockReference", "IAcadMInsertBlock");
            Func<LispVlaObject, bool> property = OfInterfaces(DynamicPropertyInterface);

            Method("GetDynamicBlockProperties", reference, 0, NoParameters, (o, a) =>
            {
                IReadOnlyList<DxfDynamicBlockReferenceProperty> properties = CadDynamicBlocks.PropertiesOf(
                    As<DxfBlockReference>(o)
                );
                var made = new List<LispVlaObject>(properties.Count);

                for (int i = 0; i < properties.Count; i++)
                {
                    made.Add(
                        new LispVlaObject(LispVlaKind.DynamicProperty, DynamicPropertyInterface, o.Key)
                        {
                            State = new LispAxDynamicProperty(i, properties[i].PropertyName),
                        }
                    );
                }

                return LispVariant.OfArray(LispSafeArray.Objects(made));
            });
            Method("ResetBlock", reference, 0, NoParameters, (o, a) =>
            {
                if (CadDynamicBlocks.IsDynamic(As<DxfBlockReference>(o)))
                {
                    Set<DxfBlockReference>(o, "Reset block", e => e.ResetBlock());
                }

                return null;
            });
            Method("ConvertToStaticBlock", reference, 1, new[] { LispAxType.String }, (o, a) =>
            {
                ConvertToStatic(o, (string)a[0]);
                return null;
            });

            Property("PropertyName", property, o => PropertyOf(o).PropertyName);
            Property("Description", property, o => PropertyOf(o).Description ?? string.Empty);
            Property("ReadOnly", property, o => PropertyOf(o).ReadOnly);
            Property("Show", property, o => PropertyOf(o).Show);
            Property("UnitsType", property, o => (int)PropertyOf(o).UnitsType);
            Property("AllowedValues", property, o => AllowedValuesOf(PropertyOf(o)));
            Property("Value", property, o => ValueOf(PropertyOf(o)), LispAxType.Any, PutDynamicValue);
        }

        /// <summary>The property of a block reference a value stands for, read anew; <c>Automation Error. Object was erased</c> where the block reference is gone or no longer has it.</summary>
        private DxfDynamicBlockReferenceProperty PropertyOf(LispVlaObject target)
        {
            var held = (LispAxDynamicProperty)target.State;
            return PropertyIn(EntityOf(target) as DxfBlockReference, held) ?? throw Automation("Object was erased");
        }

        private static DxfDynamicBlockReferenceProperty PropertyIn(DxfBlockReference insert, LispAxDynamicProperty held)
        {
            if (insert == null)
            {
                return null;
            }

            IReadOnlyList<DxfDynamicBlockReferenceProperty> properties = CadDynamicBlocks.PropertiesOf(insert);
            return held.Index < properties.Count && properties[held.Index].PropertyName == held.Name
                ? properties[held.Index]
                : properties.FirstOrDefault(p => p.PropertyName == held.Name);
        }

        /// <summary>The value of a property as a variant: a double 5, a flip's state 2, a state or a label 8, an origin an array of two doubles 8197.</summary>
        private static LispVariant ValueOf(DxfDynamicBlockReferenceProperty property) => VariantOf(property.Value);

        private static LispVariant VariantOf(object value)
        {
            switch (value)
            {
                case double number:
                    return LispVariantConversion.Scalar(5, number + 0.0);
                case short state:
                    return LispVariantConversion.Scalar(2, (int)state);
                case int whole:
                    return LispVariantConversion.Scalar(3, whole);
                case string text:
                    return LispVariantConversion.Scalar(8, text);
                case GeoPoint3 point:
                    return LispVariant.OfArray(LispSafeArray.Doubles(point.X + 0.0, point.Y + 0.0));
                default:
                    return LispVariantConversion.Scalar(0, null);
            }
        }

        /// <summary>The values a property allows as an array of variants, none (bounds 0 to -1) where it keeps no list.</summary>
        private static LispVariant AllowedValuesOf(DxfDynamicBlockReferenceProperty property)
        {
            object[] allowed = property.GetAllowedValues();
            var array = new LispSafeArray(12, new[] { 0 }, new[] { allowed.Length - 1 });

            for (int i = 0; i < allowed.Length; i++)
            {
                array.Items[i] = VariantOf(allowed[i]);
            }

            return LispVariant.OfArray(array);
        }

        /// <summary>
        /// Puts a value to a property, as AutoCAD's ActiveX takes it: a distance or an angle as a real or a variant of a double, a
        /// flip's state as a variant of an integer, a state or a label as a string; anything else, and any value of a read only
        /// property, is <c>Automation Error. Invalid input</c>, but for a property a block properties table holds (Width of a
        /// table to match with 200 in two rows), which reads read only and is set. A distance is taken to the value set; a state a visibility
        /// parameter has not is passed over, nothing changed and no error, while a label a lookup has not is refused.
        /// </summary>
        private void PutDynamicValue(LispVlaObject target, object given)
        {
            DxfDynamicBlockReferenceProperty property = PropertyOf(target);
            object value = ValueGiven(property, given) ?? throw Automation("Invalid input");

            if (value is string state && IsUnknownVisibilityState(target, property, state))
            {
                return;
            }

            var held = (LispAxDynamicProperty)target.State;
            ChangeEntity(target, "Dynamic property " + property.PropertyName, e =>
            {
                DxfDynamicBlockReferenceProperty now = PropertyIn((DxfBlockReference)e, held);

                try
                {
                    // Not asked ReadOnly first: a column of a table to match that holds a value twice reads read only, and
                    // AutoCAD 2021's ActiveX sets it all the same. The library refuses what is read only altogether.
                    now.Value = value;
                }
                catch (InvalidOperationException exception) when (now.ReadOnly)
                {
                    throw new InvalidOperationException("Invalid input", exception);
                }
                catch (NotSupportedException exception)
                {
                    throw new InvalidOperationException(exception.Message, exception);
                }
                catch (Exception exception) when (exception is ArgumentException)
                {
                    throw new InvalidOperationException("Invalid input", exception);
                }
            });
        }

        /// <summary>The CLR value a LISP value is for a property: null where its type is not the property's.</summary>
        private static object ValueGiven(DxfDynamicBlockReferenceProperty property, object given)
        {
            object raw = given is LispVariant variant ? variant.Value : given;

            switch (property.PropertyTypeCode)
            {
                case 1:
                    return raw is double number && !double.IsNaN(number) && !double.IsInfinity(number)
                        ? (object)number
                        : null;
                case 3:
                    return
                        raw is int whole && (given is LispVariant) && whole >= short.MinValue && whole <= short.MaxValue
                        ? (object)(short)whole
                        : null;
                case 5:
                    return raw as string;
                case 12:
                    return
                        raw is LispSafeArray array
                        && array.ElementType == 5
                        && array.Items.Length >= 2
                        && array.Items.Length <= 3
                        && array.Items.All(i => i is double)
                        ? (object)
                            new GeoPoint3(
                                (double)array.Items[0],
                                (double)array.Items[1],
                                array.Items.Length > 2 ? (double)array.Items[2] : 0.0
                            )
                        : null;
                default:
                    return null;
            }
        }

        /// <summary>Whether the property is a visibility parameter's and the text is no state of it.</summary>
        private bool IsUnknownVisibilityState(
            LispVlaObject target,
            DxfDynamicBlockReferenceProperty property,
            string state
        )
        {
            var insert = (DxfBlockReference)EntityOf(target);
            CadDynamicBlockInfo info = CadDynamicBlocks.Describe(insert.DynamicBlockTableRecord);

            return info != null
                && info.Parameters.Any(p =>
                    p.Kind == "Visibility parameter"
                    && p.Labels.Contains(property.PropertyName)
                    && !p.VisibilityStates.Any(s => string.Equals(s.Name, state, StringComparison.OrdinalIgnoreCase))
                );
        }

        /// <summary>
        /// <c>ConvertToStaticBlock</c>: the block reference places a block of the name that draws what it draws now. Where it places
        /// a dynamic block, as the library makes it static (an empty name making an anonymous block, as AutoCAD does); where it
        /// places none, a copy of its block under the name, as AutoCAD copies it, with the block's flags, comments and extended
        /// data (its annotative state among them). A name of a block the drawing has is <c>Automation Error. Duplicate key</c>,
        /// one AutoCAD does not take <c>Automation Error. Invalid input</c>. A name that starts with <c>*</c> makes an anonymous
        /// block, as AutoCAD 2021 does for <c>*X</c> (measured), except <c>*U</c> and digits, which it refuses.
        /// </summary>
        private void ConvertToStatic(LispVlaObject target, string name)
        {
            DxfDatabase database = Document.Database;

            if (name.StartsWith("*", StringComparison.Ordinal))
            {
                if (Regex.IsMatch(name, @"^\*[Uu][0-9]+$"))
                {
                    throw Automation("Invalid input");
                }

                name = string.Empty;
            }

            if (name.Length > 0)
            {
                try
                {
                    DxfSymbolTable.CheckName(name, nameof(name));
                }
                catch (ArgumentException)
                {
                    throw Automation("Invalid input");
                }

                if (database.BlockTable.Has(name))
                {
                    throw Automation("Duplicate key");
                }
            }

            Set<DxfBlockReference>(target, "Convert to static block", e =>
            {
                if (CadDynamicBlocks.IsDynamic(e))
                {
                    if (name.Length == 0)
                    {
                        e.ConvertToStaticBlock();
                    }
                    else
                    {
                        e.ConvertToStaticBlock(name);
                    }

                    return;
                }

                DxfBlockTableRecord source = e.BlockTableRecord;
                var copy = new DxfBlockTableRecord
                {
                    Name = name.Length == 0 ? database.BlockTable.FreeAnonymousName("*U") : name,
                    Origin = source.Origin,
                    Units = source.Units,
                    Explodable = source.Explodable,
                    BlockScaling = source.BlockScaling,
                    Comments = source.Comments,
                    MadeFlags = (source.HasAttributeDefinitions ? 2 : 0) | (name.Length == 0 ? 1 : 0),
                };

                if (name.Length == 0)
                {
                    database.BlockTable.AddAnonymous(copy);
                }
                else
                {
                    database.BlockTable.Add(copy);
                }

                if (source.XData.Count > 0)
                {
                    copy.WriteXData(source.XData, false);
                }

                database.WblockCloneObjects(source.Where(x => !x.IsErased).ToList(), copy);
                e.BlockTableRecord = copy;
            });
        }
    }
}
