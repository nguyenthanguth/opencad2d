using System;
using GeometryHelper.Dxf;
using OpenCAD2D.Runtime;
using Exception = OpenCAD2D.Runtime.Exception;

namespace OpenCAD2D.DatabaseServices
{
    /// <content>The fields of an object's properties.</content>
    public abstract partial class DBObject
    {
        // The property a text shows the field of.
        private const string TextProperty = "TEXT";

        /// <summary>Gets whether a property of the object shows a field.</summary>
        public bool HasFields => Dxf.GetField() != null;

        /// <summary>Gets the field of the object's words.</summary>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">eKeyNotFound where there is none.</exception>
        public ObjectId GetField() => GetField(TextProperty);

        /// <summary>Gets the field of a property.</summary>
        /// <param name="propertyName">The property, as TEXT.</param>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">eKeyNotFound where there is none.</exception>
        public ObjectId GetField(string propertyName)
        {
            DxfField field = Dxf.GetField(propertyName) ?? throw new Exception(ErrorStatus.KeyNotFound);
            return Home.IdOf(field);
        }

        /// <summary>Gives the object's words a field.</summary>
        /// <param name="field">The field, in no drawing.</param>
        /// <returns>Its id.</returns>
        public ObjectId SetField(Field field) => SetField(TextProperty, field);

        /// <summary>Gives a property a field. Tell the transaction of the field as of any new object.</summary>
        /// <param name="propertyName">The property, as TEXT.</param>
        /// <param name="field">The field, in no drawing.</param>
        /// <returns>Its id.</returns>
        /// <exception cref="Runtime.Exception">eNoDatabase for an object in no drawing, eAlreadyInDb for a field in one.</exception>
        public ObjectId SetField(string propertyName, Field field)
        {
            ArgumentNullException.ThrowIfNull(field);

            if (Home == null)
            {
                throw new Exception(ErrorStatus.NoDatabase);
            }

            if (field.Home != null)
            {
                throw new Exception(ErrorStatus.AlreadyInDB);
            }

            var made = (DxfField)field.Dxf;
            string codes = field.Marked();
            CadDocument document = Home.Document;
            Change<DxfDBObject>(holder =>
            {
                // A text is given its field as FIELD gives one, worked out at once.
                if (
                    document == null
                    || propertyName != TextProperty
                    || !(holder is DxfDBText || holder is DxfMText)
                    || !codes.Contains("%<", StringComparison.Ordinal)
                    || !CadFields.Set(
                        (DxfEntity)holder,
                        codes,
                        Database.FieldContext(document, CadFieldContexts.Demand)
                    )
                )
                {
                    holder.SetField(propertyName, made);
                }
            });
            DxfField kept = Dxf.GetField(propertyName);
            Home.OnOwner(() => Home.Adopt(field, kept));
            return field.ObjectId;
        }

        /// <summary>Takes the field of the object's words away.</summary>
        /// <returns>The id it had.</returns>
        public ObjectId RemoveField() => RemoveField(TextProperty);

        /// <summary>Takes the field of a property away.</summary>
        /// <param name="propertyName">The property.</param>
        /// <returns>The id it had.</returns>
        /// <exception cref="Runtime.Exception">eKeyNotFound where there is none.</exception>
        public ObjectId RemoveField(string propertyName)
        {
            ObjectId id = GetField(propertyName);
            Change<DxfDBObject>(holder => holder.RemoveField(propertyName));
            return id;
        }

        /// <summary>Takes a field of the object away.</summary>
        /// <param name="id">The field.</param>
        /// <exception cref="Runtime.Exception">eNotThatKindOfClass for an id of no field.</exception>
        public void RemoveField(ObjectId id)
        {
            DxfField field = Home?.Find(id.Number) as DxfField ?? throw new Exception(ErrorStatus.NotThatKindOfClass);
            Change<DxfDBObject>(holder => holder.RemoveField(field));
        }
    }
}
