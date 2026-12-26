using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GeometryHelper.Dxf;
using GeometryHelper.Geometry;

namespace OpenCAD2D
{
    /// <summary>
    /// The associative arrays of ARRAYRECT, ARRAYPOLAR and ARRAYPATH as AutoCAD 2021 stores them (read from what its
    /// <c>AssocArray</c> API and its commands wrote, and checked by loading what is written here into AutoCAD): an INSERT of
    /// an anonymous block that holds one INSERT of the source block for each item, the source block holding the source
    /// objects as they lie from the base point; and in the drawing's associative network an <c>ACDBASSOCACTION</c> with an
    /// <c>ACDBASSOCARRAYACTIONBODY</c> (the kind of parameters, the items with their matrices and the INSERT that draws each),
    /// the values of the parameters by name, dependencies on the two blocks, on the INSERT and, for a path array, on the
    /// path curve, and the parameters of the action: the base normal, the origin, the base point and, where the array has a
    /// row axis angle or a path, the edge that is its profile.
    /// </summary>
    internal static partial class CadArrays
    {
        internal const string BodyType = "ACDBASSOCARRAYACTIONBODY";
        internal const string ModifyBodyType = "ACDBASSOCARRAYMODIFYACTIONBODY";
        private const int InsertStatus = int.MinValue;

        private static readonly string[] Classes =
        {
            "ACDBASSOCNETWORK|AcDbAssocNetwork",
            "ACDBASSOCACTION|AcDbAssocAction",
            "ACDBASSOCDEPENDENCY|AcDbAssocDependency",
            "ACDBASSOCARRAYACTIONBODY|AcDbAssocArrayActionBody",
            "ACDBASSOCVERTEXACTIONPARAM|AcDbAssocVertexActionParam",
            "ACDBASSOCEDGEACTIONPARAM|AcDbAssocEdgeActionParam",
        };

        private static readonly string[] ModifyClasses =
        {
            "ACDBASSOCARRAYMODIFYACTIONBODY|AcDbAssocArrayModifyActionBody",
            "ACDBASSOCARRAYMODIFYPARAMETERS|AcDbAssocArrayModifyParameters",
        };

        private static readonly string[] ParameterClasses =
        {
            "ACDBASSOCARRAYRECTANGULARPARAMETERS|AcDbAssocArrayRectangularParameters",
            "ACDBASSOCARRAYPOLARPARAMETERS|AcDbAssocArrayPolarParameters",
            "ACDBASSOCARRAYPATHPARAMETERS|AcDbAssocArrayPathParameters",
        };

        /// <summary>The objects of one array in the drawing: its action, body, dependencies and parameters, the blocks and the INSERT.</summary>
        internal sealed class Record
        {
            internal DxfItem Action;
            internal DxfItem Body;
            internal List<DxfItem> Dependencies = new List<DxfItem>();
            internal List<DxfItem> Parameters = new List<DxfItem>();
            internal string OuterBlockHandle;
            internal string SourceBlockHandle;
            internal string InsertHandle;
            internal DxfItem InsertDependency;
            internal string PathHandle;
            internal DxfItem PathDependency;
            internal DxfItem ProfileEdge;
            internal List<DxfItem> ModifyActions = new List<DxfItem>();
        }

        /// <summary>Whether the drawing holds an associative network, so that an array may be there.</summary>
        internal static bool Holds(DxfDatabase database)
        {
            try
            {
                return database.File.HoldsObjects
                    && database.NamedObjectsDictionary.Contains(CadCenterMarks.NetworkKey);
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        /// <summary>The name of the parameters' class in the body of an array of a kind.</summary>
        internal static string ParametersName(CadArrayKind kind) =>
            kind == CadArrayKind.Rectangular ? "AcDbAssocArrayRectangularParameters"
            : kind == CadArrayKind.Polar ? "AcDbAssocArrayPolarParameters"
            : "AcDbAssocArrayPathParameters";

        /// <summary>
        /// The array an INSERT is, read from the drawing's network: its record where the INSERT carries a dependency of an
        /// action whose body is an array's and that names the INSERT; null for any other entity.
        /// </summary>
        internal static Record Find(DxfDatabase database, DxfEntity entity, bool collectModifyActions = true)
        {
            if (!(entity is DxfBlockReference) || !database.File.HoldsObjects)
            {
                return null;
            }

            DxfFile file = database.File;

            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                DxfItem dependency = file.ObjectItem(reactor);

                if (dependency == null || dependency.IsRemoved || dependency.Type != "ACDBASSOCDEPENDENCY")
                {
                    continue;
                }

                DxfItem action = file.ObjectItem(file.OwnerOf(dependency) ?? string.Empty);

                if (action == null || action.IsRemoved || action.Type != "ACDBASSOCACTION")
                {
                    continue;
                }

                Record record = Read(file, action, collectModifyActions);

                if (
                    record != null
                    && string.Equals(record.InsertHandle, entity.Handle, StringComparison.OrdinalIgnoreCase)
                )
                {
                    return record;
                }
            }

            return null;
        }

        /// <summary>An action read; null where its body is not an array's or it has no dependency on an INSERT.</summary>
        private static Record Read(DxfFile file, DxfItem action, bool collectModifyActions = true)
        {
            var record = new Record { Action = action };
            CollectOwned(file, action, record);

            if (record.Body == null)
            {
                return null;
            }

            // R2010 (AC1024) stores action parameters under AcDbAssocParamBasedActionBody on the body instead of the action.
            if (record.Parameters.Count == 0)
            {
                CollectOwned(file, record.Body, record, stopAtSubclass: "AcDbAssocArrayActionBody");
            }

            if (collectModifyActions)
            {
                // Collect any ACDBASSOCARRAYMODIFYACTIONBODY actions referenced by overridden items.
                var seenModify = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (DxfTypedValue group in record.Body.Groups)
                {
                    if (group.TypeCode != 330)
                    {
                        continue;
                    }

                    string h = group.Value.Trim();

                    if (h == "0" || !seenModify.Add(h))
                    {
                        continue;
                    }

                    DxfItem modBody = file.ObjectItem(h);

                    if (modBody == null || modBody.IsRemoved || modBody.Type != ModifyBodyType)
                    {
                        continue;
                    }

                    DxfItem modAction = file.ObjectItem(file.OwnerOf(modBody) ?? string.Empty);

                    if (modAction != null && !modAction.IsRemoved && modAction.Type == "ACDBASSOCACTION")
                    {
                        record.ModifyActions.Add(modAction);
                    }
                }
            }

            // The dependencies as AutoCAD writes them: the path (of a linked path array only), the block of items, the source block, and
            // last the INSERT, which carries the status AutoCAD gives it (an INSERT is no object, so it is told by that).
            foreach (DxfItem dependency in record.Dependencies)
            {
                int at = CadCenterMarks.Start(dependency.Groups, "AcDbAssocDependency");

                if (
                    at >= 0
                    && at + 6 < dependency.Groups.Count
                    && dependency.Groups[at + 6].Value.Trim() == InsertStatus.ToString(CultureInfo.InvariantCulture)
                )
                {
                    record.InsertHandle = ObjectOf(dependency);
                    record.InsertDependency = dependency;
                }
            }

            if (record.InsertDependency != null)
            {
                if (record.Dependencies.Count == 4)
                {
                    record.PathDependency = record.Dependencies[0];
                    record.PathHandle = ObjectOf(record.PathDependency);
                    record.OuterBlockHandle = ObjectOf(record.Dependencies[1]);
                    record.SourceBlockHandle = ObjectOf(record.Dependencies[2]);
                }
                else if (record.Dependencies.Count == 3)
                {
                    record.OuterBlockHandle = ObjectOf(record.Dependencies[0]);
                    record.SourceBlockHandle = ObjectOf(record.Dependencies[1]);
                }
            }

            return record.InsertHandle == null ? null : record;
        }

        private static void CollectOwned(DxfFile file, DxfItem owner, Record record, string stopAtSubclass = null)
        {
            foreach (DxfTypedValue group in owner.Groups)
            {
                if (stopAtSubclass != null && group.TypeCode == 100 && group.Value.Trim() == stopAtSubclass)
                {
                    break;
                }

                if (group.TypeCode != 360)
                {
                    continue;
                }

                DxfItem item = file.ObjectItem(group.Value.Trim());

                if (item == null || item.IsRemoved)
                {
                    continue;
                }

                switch (item.Type)
                {
                    case BodyType:
                        record.Body = item;
                        break;
                    case "ACDBASSOCDEPENDENCY":
                        record.Dependencies.Add(item);
                        break;
                    case "ACDBASSOCVERTEXACTIONPARAM":
                        record.Parameters.Add(item);
                        break;
                    case "ACDBASSOCEDGEACTIONPARAM":
                        record.Parameters.Add(item);
                        record.ProfileEdge = item;
                        break;
                }
            }
        }

        /// <summary>The handle of the object a dependency is on: the first 330 after the group 90 that follows its flags.</summary>
        internal static string ObjectOf(DxfItem dependency)
        {
            int at = CadCenterMarks.Start(dependency.Groups, "AcDbAssocDependency");
            return at >= 0 && at + 7 < dependency.Groups.Count && dependency.Groups[at + 7].TypeCode == 330
                ? dependency.Groups[at + 7].Value.Trim()
                : null;
        }

        /// <summary>The dependencies of the drawing on an entity, in the order of its persistent reactors.</summary>
        private static string LastDependency(DxfFile file, DxfEntity entity)
        {
            string last = "0";

            foreach (string reactor in entity.GetPersistentReactorIds())
            {
                if (
                    file.ObjectItem(reactor) is DxfItem item
                    && !item.IsRemoved
                    && (item.Type == "ACDBASSOCGEOMDEPENDENCY" || item.Type == "ACDBASSOCDEPENDENCY")
                )
                {
                    last = item.Handle;
                }
            }

            return last;
        }

        /// <summary>
        /// Makes the array's objects (see the class) for an INSERT already in a space, over the source block and the block of
        /// items given: the classes listed, the action in the network of the space, its body with the items, and the
        /// dependencies, parameters and reactors. Returns what it made.
        /// </summary>
        internal static Record WriteObjects(
            DxfDatabase database,
            DxfBlockTableRecord space,
            CadAssocArray array,
            DxfBlockReference insert,
            DxfBlockTableRecord source,
            DxfBlockTableRecord block,
            IReadOnlyList<CadArrayItem> items
        )
        {
            DxfFile file = database.File;

            foreach (string name in Classes)
            {
                string[] parts = name.Split('|');
                file.AddClass(parts[0], parts[1], 1025);
                file.CountClass(parts[0]);
            }

            foreach (string name in ParameterClasses)
            {
                string[] parts = name.Split('|');
                file.AddClass(parts[0], parts[1], 1025);
            }

            bool r2010 = CadCenterMarks.IsR2010(database);
            DxfItem network = CadCenterMarks.EnsureNetwork(database, space, out _);
            int index = CadCenterMarks.HighestIndex(network) + 1;

            // The action and body first and empty, so that what they own can name them; written whole at the end.
            DxfItem action = file.AddObject("ACDBASSOCACTION", null, b =>
            {
                b.Group(330, network.Handle);
                b.Group(100, "AcDbAssocAction");
            });
            DxfItem bodyItem = file.AddObject(BodyType, null, b =>
            {
                b.Group(330, action.Handle);
                b.Group(100, "AcDbAssocActionBody");
            });

            // The dependencies, in the order AutoCAD writes them: the path (if linked), the block of items, the source block, the INSERT.
            var dependencies = new List<string>();
            int order = 0;
            string pathDependency = null;

            if (
                array.Kind == CadArrayKind.Path
                && !array.PathUnlinked
                && (array.PathEntity ?? array.Path) is DxfCurve tied
                && tied.Item != null
            )
            {
                pathDependency = AddDependency(file, action, tied, 1, 0, 0, ++order);
                dependencies.Add(pathDependency);
            }

            string blockDependency = AddDependency(file, action, block.Item, 0, 1, 0, ++order);
            dependencies.Add(blockDependency);
            string sourceDependency = AddDependency(file, action, source.Item, 1, 0, 0, ++order);
            dependencies.Add(sourceDependency);
            string insertDependency = AddDependency(file, action, insert, 1, 1, InsertStatus, ++order);
            dependencies.Add(insertDependency);

            // Emit ACDBASSOCARRAYMODIFYACTIONBODY actions for any individually replaced items.
            var modifyActions = new List<string>();
            var replacedGroups = new List<KeyValuePair<DxfBlockTableRecord, List<CadArrayItem>>>();

            foreach (CadArrayItem item in items)
            {
                item.ModifyBodyHandle = null;

                if (item.Erased || item.ReplacementBlock == null)
                {
                    continue;
                }

                int existing = replacedGroups.FindIndex(g => ReferenceEquals(g.Key, item.ReplacementBlock));

                if (existing >= 0)
                {
                    replacedGroups[existing].Value.Add(item);
                }
                else
                {
                    replacedGroups.Add(
                        new KeyValuePair<DxfBlockTableRecord, List<CadArrayItem>>(
                            item.ReplacementBlock,
                            new List<CadArrayItem> { item }
                        )
                    );
                }
            }

            if (replacedGroups.Count > 0)
            {
                foreach (string name in ModifyClasses)
                {
                    string[] parts = name.Split('|');
                    file.AddClass(parts[0], parts[1], 1025);
                    file.CountClass(parts[0]);
                }

                string prevBlockDep = blockDependency;
                int nextActionIndex = index;

                foreach (KeyValuePair<DxfBlockTableRecord, List<CadArrayItem>> group in replacedGroups)
                {
                    string modActionHandle = WriteModifyAction(
                        file,
                        network,
                        ++nextActionIndex,
                        block,
                        group.Key,
                        group.Value,
                        ref prevBlockDep,
                        r2010
                    );
                    modifyActions.Add(modActionHandle);
                }
            }

            // The parameters: base normal, origin, base point, and the profile edge of a row angle or a path.
            string paramOwner = r2010 ? bodyItem.Handle : action.Handle;
            GeoPoint3 origin = array.Kind == CadArrayKind.Polar ? array.Origin : GeoPoint3.Origin;
            var parameters = new List<string>();
            parameters.Add(VertexParameter(file, paramOwner, "BaseNormal", 0.0, 0.0, 1.0, r2010));
            parameters.Add(VertexParameter(file, paramOwner, "Origin", origin.X, origin.Y, origin.Z, r2010));

            if (array.Kind == CadArrayKind.Path)
            {
                parameters.Add(ProfileParameter(file, paramOwner, array, pathDependency, r2010));
                parameters.Add(VertexParameter(file, paramOwner, "basePoint", 0.0, 0.0, 0.0, r2010));
            }
            else
            {
                parameters.Add(VertexParameter(file, paramOwner, "basePoint", 0.0, 0.0, 0.0, r2010));

                if (array.Kind == CadArrayKind.Rectangular && Math.Abs(array.RowAngle) > 1E-12)
                {
                    parameters.Add(ProfileParameter(file, paramOwner, array, null, r2010));
                }
            }

            List<KeyValuePair<string, object>> values = Values(array);

            // The body: optional R2010 AcDbAssocParamBasedActionBody, then the kind of parameters, the items, and the INSERT transform.
            var body = new CadCenterMarks.Gs();
            body.G(5, bodyItem.Handle);
            body.G(330, action.Handle);
            body.G(100, "AcDbAssocActionBody");
            body.G(90, r2010 ? 1 : 2);

            if (r2010)
            {
                body.G(100, "AcDbAssocParamBasedActionBody");
                body.G(90, 0);
                body.G(90, 0);
                body.G(90, parameters.Count);

                foreach (string handle in parameters)
                {
                    body.G(360, handle);
                }

                body.G(90, 0);
                body.G(90, values.Count);

                foreach (KeyValuePair<string, object> value in values)
                {
                    Value(body, value.Key, value.Value);
                }
            }

            body.G(100, "AcDbAssocArrayActionBody");
            body.G(90, 1);
            body.G(1, ParametersName(array.Kind));
            body.G(90, 0);
            body.G(90, items.Count);
            body.G(1, "AcDbAssocArrayItem");

            foreach (CadArrayItem item in items)
            {
                EmitArrayItem(body, item);
            }

            Matrix(body, insert.BlockTransform);
            file.ReplaceTail(bodyItem, 0, body);

            var whole = new CadCenterMarks.Gs();
            whole.G(5, action.Handle);
            whole.G(330, network.Handle);
            whole.G(100, "AcDbAssocAction");
            whole.G(90, r2010 ? 1 : 2);
            whole.G(90, 0);
            whole.G(330, network.Handle);
            whole.G(360, bodyItem.Handle);
            whole.G(90, index);
            whole.G(90, dependencies.Count);
            whole.G(90, dependencies.Count);

            foreach (string handle in dependencies)
            {
                whole.G(360, handle);
            }

            if (!r2010)
            {
                whole.G(90, 0);
                whole.G(90, parameters.Count);

                foreach (string handle in parameters)
                {
                    whole.G(360, handle);
                }

                whole.G(90, 0);
                whole.G(90, values.Count);

                foreach (KeyValuePair<string, object> value in values)
                {
                    Value(whole, value.Key, value.Value);
                }
            }

            file.ReplaceTail(action, 0, whole);
            CadCenterMarks.List(file, network, 360, action.Handle);

            foreach (string modHandle in modifyActions)
            {
                CadCenterMarks.List(file, network, 360, modHandle);
            }

            return Read(file, action);
        }

        private static void EmitArrayItem(CadCenterMarks.Gs body, CadArrayItem item)
        {
            body.G(100, "AcDbAssocArrayItem");
            body.G(90, 0);
            body.G(90, item.Index);
            body.G(90, item.Row);
            body.G(90, item.Level);
            bool hasMatrix = !item.IsTranslation;
            int flags =
                (hasMatrix ? 12 : 8)
                | (item.Erased ? 1 : 0)
                | (item.Own != null ? 2 : 0)
                | (item.ModifyBodyHandle != null ? 16 : 0);
            body.G(90, flags);

            if (!hasMatrix)
            {
                body.P(11, item.Matrix[0, 3], item.Matrix[1, 3], item.Matrix[2, 3]);
            }
            else
            {
                Matrix(body, item.Matrix);
            }

            foreach (double value in item.Own ?? Array.Empty<double>())
            {
                body.G(40, value);
            }

            body.G(330, item.Handle ?? "0");

            if (item.ModifyBodyHandle != null)
            {
                body.G(330, item.ModifyBodyHandle);
            }
        }

        private static string WriteModifyAction(
            DxfFile file,
            DxfItem network,
            int index,
            DxfBlockTableRecord outerBlock,
            DxfBlockTableRecord replacementBlock,
            List<CadArrayItem> items,
            ref string prevBlockDep,
            bool r2010
        )
        {
            DxfItem modAction = file.AddObject("ACDBASSOCACTION", null, b =>
            {
                b.Group(330, network.Handle);
                b.Group(100, "AcDbAssocAction");
            });
            DxfItem modBody = file.AddObject(ModifyBodyType, null, b =>
            {
                b.Group(330, modAction.Handle);
                b.Group(100, "AcDbAssocActionBody");
            });

            foreach (CadArrayItem item in items)
            {
                item.ModifyBodyHandle = modBody.Handle;
            }

            string blockDep = AddDependency(file, modAction, outerBlock.Item, 1, 1, 0, 1, prevBlockDep);
            prevBlockDep = blockDep;
            string repDep = AddDependency(file, modAction, replacementBlock.Item, 1, 0, 0, 2);
            string baseParam = VertexParameter(
                file,
                r2010 ? modBody.Handle : modAction.Handle,
                "basePoint",
                0.0,
                0.0,
                0.0,
                r2010
            );

            var body = new CadCenterMarks.Gs();
            body.G(5, modBody.Handle);
            body.G(330, modAction.Handle);
            body.G(100, "AcDbAssocActionBody");
            body.G(90, r2010 ? 1 : 2);

            if (r2010)
            {
                body.G(100, "AcDbAssocParamBasedActionBody");
                body.G(90, 0);
                body.G(90, 0);
                body.G(90, 1);
                body.G(360, baseParam);
                body.G(90, 0);
                body.G(90, 0);
            }

            body.G(100, "AcDbAssocArrayActionBody");
            body.G(90, 1);
            body.G(1, "AcDbAssocArrayModifyParameters");
            body.G(90, 0);
            body.G(90, items.Count);
            body.G(1, "AcDbAssocArrayItem");

            foreach (CadArrayItem item in items)
            {
                EmitArrayItem(body, item);
            }

            Matrix(body, GeoTransform3.Identity);
            body.G(100, "AcDbAssocArrayModifyActionBody");
            body.G(90, 0);
            body.G(90, items.Count);

            foreach (CadArrayItem item in items)
            {
                body.G(90, item.Index);
                body.G(90, item.Row);
                body.G(90, item.Level);
            }

            file.ReplaceTail(modBody, 0, body);

            var whole = new CadCenterMarks.Gs();
            whole.G(5, modAction.Handle);
            whole.G(330, network.Handle);
            whole.G(100, "AcDbAssocAction");
            whole.G(90, r2010 ? 1 : 2);
            whole.G(90, 0);
            whole.G(330, network.Handle);
            whole.G(360, modBody.Handle);
            whole.G(90, index);
            whole.G(90, 2);
            whole.G(90, 2);
            whole.G(360, blockDep);
            whole.G(360, repDep);

            if (!r2010)
            {
                whole.G(90, 0);
                whole.G(90, 1);
                whole.G(360, baseParam);
                whole.G(90, 0);
                whole.G(90, 0);
            }

            file.ReplaceTail(modAction, 0, whole);
            return modAction.Handle;
        }

        private static void Matrix(CadCenterMarks.Gs g, GeoTransform3 matrix)
        {
            for (int r = 0; r < 4; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    g.G(40, matrix[r, c]);
                }
            }
        }

        /// <summary>
        /// Adds a dependency of the action on an object, linked after the last of the dependencies the object already carries,
        /// and sets it among the object's reactors. The flags are the four AutoCAD gives each kind of target: (1, 0, 1, 1) for
        /// a path curve and the source block, (0, 1, 1, 1) for the block of items and (1, 1, 1, 1) with a status for the INSERT.
        /// </summary>
        private static string AddDependency(
            DxfFile file,
            DxfItem action,
            object target,
            int first,
            int second,
            int status,
            int order,
            string explicitPrevious = null
        )
        {
            DxfItem on = target is DxfItem item ? item : ((DxfEntity)target).Item;
            string handle = on.Handle;
            string previous =
                explicitPrevious != null ? explicitPrevious
                : target is DxfEntity entity ? LastDependency(file, entity)
                : "0";
            var g = new CadCenterMarks.Gs();
            g.G(330, action.Handle);
            g.G(100, "AcDbAssocDependency");
            g.G(90, 2);
            g.G(90, 0);
            g.G(290, first);
            g.G(290, second);
            g.G(290, 1);
            g.G(290, 1);
            g.G(90, status);
            g.G(330, handle);
            g.G(290, 0);
            g.G(330, previous);
            g.G(330, "0");
            g.G(360, "0");
            g.G(90, order);
            DxfItem made = file.AddObject("ACDBASSOCDEPENDENCY", null, g.Emit);

            if (previous != "0" && file.ObjectItem(previous) is DxfItem before)
            {
                int at = CadCenterMarks.Start(before.Groups, "AcDbAssocDependency");

                if (at >= 0)
                {
                    file.SetValueAt(before, at + 10, made.Handle);
                }
            }

            file.SetReactor(on, made.Handle, true);
            return made.Handle;
        }

        private static string VertexParameter(
            DxfFile file,
            string ownerHandle,
            string name,
            double x,
            double y,
            double z,
            bool r2010
        )
        {
            var g = new CadCenterMarks.Gs();
            g.G(330, ownerHandle);
            g.G(100, "AcDbAssocActionParam");

            if (!r2010)
            {
                g.G(90, 1);
            }

            g.G(90, 0);
            g.G(1, name);
            g.G(100, "AcDbAssocSingleDependencyActionParam");
            g.G(90, 0);
            g.G(330, "0");
            g.G(100, "AcDbAssocVertexActionParam");
            g.G(90, 0);
            g.P(10, x, y, z);
            return file.AddObject("ACDBASSOCVERTEXACTIONPARAM", null, g.Emit).Handle;
        }

        /// <summary>
        /// The row profile: for a path array the path curve as an edge, held by the dependency on it; for a rectangular array
        /// the line from the origin along its column axis, which is how AutoCAD keeps a row axis angle.
        /// </summary>
        private static string ProfileParameter(
            DxfFile file,
            string ownerHandle,
            CadAssocArray array,
            string dependency,
            bool r2010
        )
        {
            var g = new CadCenterMarks.Gs();
            g.G(330, ownerHandle);
            g.G(100, "AcDbAssocActionParam");

            if (!r2010)
            {
                g.G(90, 1);
            }

            g.G(90, 0);
            g.G(1, "RowProfile");
            g.G(100, "AcDbAssocSingleDependencyActionParam");
            g.G(90, 0);
            g.G(330, dependency ?? "0");
            g.G(100, "AcDbAssocEdgeActionParam");
            g.G(90, 0);
            g.G(330, "0");
            g.G(290, 1);

            if (array.Kind == CadArrayKind.Path)
            {
                // As AutoCAD 2021 keeps it: the curve of the drawing where it is while the array is tied to it, else in the
                // frame of the INSERT.
                Edge(g, dependency == null ? array.Path : array.PathBefore ?? array.PathEntity ?? array.Path, r2010);
            }
            else
            {
                g.G(90, 19);
                g.P(10, 0.0, 0.0, 0.0);
                g.P(10, Math.Cos(array.RowAngle), Math.Sin(array.RowAngle), 0.0);
            }

            return file.AddObject("ACDBASSOCEDGEACTIONPARAM", null, g.Emit).Handle;
        }

        /// <summary>Whether a curve may be the path of an associative array: a line, arc, circle, ellipse, planar polyline or valid spline.</summary>
        internal static bool CanBePath(DxfCurve curve)
        {
            switch (curve)
            {
                case DxfLine _:
                case DxfArc _:
                case DxfCircle _:
                    return true;
                case DxfEllipse ellipse:
                    return !ellipse.IsNull;
                case DxfPolyline polyline:
                    return polyline.NumberOfVertices >= 2
                        && Math.Abs(polyline.Normal.X) < 1E-12
                        && Math.Abs(polyline.Normal.Y) < 1E-12;
                case DxfPolyline3d solid:
                    // A fitted 3D polyline runs along its curve, which the chain of its vertices would not.
                    return solid.PolyType == DxfPoly3dType.SimplePoly
                        && solid.Cast<DxfPolylineVertex3d>().Skip(1).Any();
                case DxfSpline spline:
                    if (spline.IsNull)
                    {
                        return false;
                    }

                    try
                    {
                        DxfNurbsData data = spline.NurbsData;
                        IReadOnlyList<GeoPoint3> points = data.GetControlPoints();
                        IReadOnlyList<double> knots = data.GetKnots();
                        return data.Degree >= 1
                            && points.Count >= data.Degree + 1
                            && knots.Count == points.Count + data.Degree + 1
                            && (!data.Rational || data.GetWeights().Count == points.Count);
                    }
                    catch (Exception e) when (e is InvalidOperationException || e is ArgumentException)
                    {
                        return false;
                    }

                default:
                    return false;
            }
        }

        /// <summary>The geometry of a path curve as AutoCAD keeps it: its kind (23 a line, 11 an arc or circle, 17 an ellipse, 42 a NURBS spline, 47 a chain) and the numbers of each. An arc and an ellipse end with a nought that AutoCAD 2021 leaves out in a drawing of R2010, and reads no such drawing that has one.</summary>
        private static void Edge(CadCenterMarks.Gs g, DxfCurve curve, bool r2010)
        {
            switch (curve)
            {
                case DxfLine line:
                    g.G(90, 23);
                    LineEdge(g, line.StartPoint, line.EndPoint);
                    break;
                case DxfCircle circle:
                    g.G(90, 11);
                    ArcEdge(g, circle.Center, circle.Normal, circle.Radius, 0.0, 2.0 * Math.PI, r2010);
                    break;
                case DxfArc arc:
                    g.G(90, 11);
                    ArcEdge(g, arc.Center, arc.Normal, arc.Radius, arc.StartAngle, arc.EndAngle, r2010);
                    break;
                case DxfEllipse ellipse:
                    EllipseEdge(g, ellipse, r2010);
                    break;
                case DxfPolyline polyline:
                    Chain(g, polyline, r2010);
                    break;
                case DxfPolyline3d solid:
                    Chain(g, solid);
                    break;
                case DxfSpline spline:
                    SplineEdge(g, spline);
                    break;
                default:
                    throw new NotSupportedException(
                        "The path is not a line, arc, circle, ellipse, polyline or spline."
                    );
            }
        }

        private static void EllipseEdge(CadCenterMarks.Gs g, DxfEllipse ellipse, bool r2010)
        {
            double majorRadius = ellipse.MajorRadius;
            double minorRadius = ellipse.MinorRadius;
            GeoVector3 major = majorRadius > 1E-12 ? ellipse.MajorAxis.Divide(majorRadius) : GeoVector3.XAxis;
            GeoVector3 minor = minorRadius > 1E-12 ? ellipse.MinorAxis.Divide(minorRadius) : GeoVector3.YAxis;
            GeoPoint3 centre = ellipse.Center;
            g.G(90, 17);
            g.P(10, centre.X, centre.Y, centre.Z);
            g.P(10, major.X, major.Y, major.Z);
            g.P(10, minor.X, minor.Y, minor.Z);
            g.G(40, majorRadius);
            g.G(40, minorRadius);
            g.G(40, ellipse.StartParam);
            g.G(40, ellipse.EndParam);
            Nought(g, r2010);
        }

        private static void SplineEdge(CadCenterMarks.Gs g, DxfSpline spline)
        {
            DxfNurbsData data = spline.NurbsData;
            IReadOnlyList<double> knots = data.GetKnots();
            IReadOnlyList<GeoPoint3> points = data.GetControlPoints();
            IReadOnlyList<double> weights = data.Rational ? data.GetWeights() : Array.Empty<double>();
            double knotTolerance = data.KnotTolerance > 0.0 ? data.KnotTolerance : 1E-9;
            int Capacity(int count) => count == 0 ? 0 : Math.Max(count, 8);

            g.G(90, 42);
            g.G(70, 0);
            g.G(70, 0);
            g.G(90, data.Degree);
            g.G(40, knotTolerance);
            g.G(90, knots.Count);
            g.G(90, Capacity(knots.Count));
            g.G(90, 8);

            foreach (double knot in knots)
            {
                g.G(40, knot);
            }

            g.G(90, weights.Count);
            g.G(90, Capacity(weights.Count));
            g.G(90, 8);

            foreach (double weight in weights)
            {
                g.G(40, weight);
            }

            g.G(90, points.Count);
            g.G(90, Capacity(points.Count));
            g.G(90, 8);

            foreach (GeoPoint3 point in points)
            {
                g.P(10, point.X, point.Y, point.Z);
            }
        }

        private static void LineEdge(CadCenterMarks.Gs g, GeoPoint3 start, GeoPoint3 end)
        {
            g.P(10, start.X, start.Y, start.Z);
            g.P(10, end.X - start.X, end.Y - start.Y, end.Z - start.Z);
        }

        private static void ArcEdge(
            CadCenterMarks.Gs g,
            GeoPoint3 centre,
            GeoVector3 normal,
            double radius,
            double start,
            double end,
            bool r2010
        )
        {
            GeoVector3 axis = CadCenterMarks.AxisOf(normal);
            g.P(10, centre.X, centre.Y, centre.Z);
            g.P(10, normal.X, normal.Y, normal.Z);
            g.P(10, axis.X, axis.Y, axis.Z);
            g.G(40, radius);
            g.G(40, start);
            g.G(40, end > start ? end : end + 2.0 * Math.PI);
            Nought(g, r2010);
        }

        // What closes an arc or an ellipse of a curve after R2010.
        internal static void Nought(CadCenterMarks.Gs g, bool r2010)
        {
            if (!r2010)
            {
                g.G(40, 0.0);
            }
        }

        /// <summary>A 3D polyline as a chain of lines in space, as AutoCAD 2021 keeps one.</summary>
        private static void Chain(CadCenterMarks.Gs g, DxfPolyline3d polyline)
        {
            List<GeoPoint3> points = polyline.Cast<DxfPolylineVertex3d>().Select(v => v.Position).ToList();
            int segments = polyline.Closed ? points.Count : points.Count - 1;
            g.G(90, 47);
            g.G(90, segments);

            for (int i = 0; i < segments; i++)
            {
                g.G(90, 23);
                LineEdge(g, points[i], points[(i + 1) % points.Count]);
            }
        }

        /// <summary>
        /// A polyline in the plan as a chain of lines and arcs, in world coordinates as AutoCAD 2021 keeps them: a segment with
        /// a bulge is the arc it bends, counterclockwise about Z or clockwise about -Z. Of a polyline whose normal is -Z, each
        /// point has x and z turned about and each bulge the other sign: (100, 0) at elevation 12 is (-100, 0, -12).
        /// </summary>
        private static void Chain(CadCenterMarks.Gs g, DxfPolyline polyline, bool r2010)
        {
            int count = polyline.NumberOfVertices;
            int segments = polyline.Closed ? count : count - 1;
            double side = polyline.Normal.Z < 0.0 ? -1.0 : 1.0;
            double z = side * polyline.Elevation;
            g.G(90, 47);
            g.G(90, segments);

            for (int i = 0; i < segments; i++)
            {
                GeoPoint2 a = polyline.GetPoint2dAt(i);
                GeoPoint2 b = polyline.GetPoint2dAt((i + 1) % count);
                a = new GeoPoint2(side * a.X, a.Y);
                b = new GeoPoint2(side * b.X, b.Y);
                double bulge = side * polyline.GetBulgeAt(i);

                double vx = b.X - a.X;
                double vy = b.Y - a.Y;
                double length = Math.Sqrt(vx * vx + vy * vy);

                if (Math.Abs(bulge) <= 1E-12 || length <= 1E-12)
                {
                    g.G(90, 23);
                    LineEdge(g, new GeoPoint3(a.X, a.Y, z), new GeoPoint3(b.X, b.Y, z));
                    continue;
                }

                double angle = 4.0 * Math.Atan(bulge);
                double half = length / 2.0 / Math.Tan(angle / 2.0);
                var centre = new GeoPoint2(
                    (a.X + b.X) / 2.0 - vy / length * half,
                    (a.Y + b.Y) / 2.0 + vx / length * half
                );
                double radius = Math.Abs(length / 2.0 / Math.Sin(angle / 2.0));
                double from = Math.Atan2(a.Y - centre.Y, a.X - centre.X);
                g.G(90, 11);
                g.P(10, centre.X, centre.Y, z);

                if (bulge > 0.0)
                {
                    g.P(10, 0.0, 0.0, 1.0);
                    g.P(10, 1.0, 0.0, 0.0);
                    g.G(40, radius);
                    g.G(40, from);
                    g.G(40, from + angle);
                }
                else
                {
                    g.P(10, 0.0, 0.0, -1.0);
                    g.P(10, 1.0, 0.0, 0.0);
                    g.G(40, radius);
                    g.G(40, -from);
                    g.G(40, -from - angle);
                }

                Nought(g, r2010);
            }
        }

        /// <summary>The values of the action by name, in the order AutoCAD writes them for the kind of array.</summary>
        private static List<KeyValuePair<string, object>> Values(CadAssocArray a)
        {
            var values = new List<KeyValuePair<string, object>>();

            void Add(string name, object value) => values.Add(new KeyValuePair<string, object>(name, value));

            switch (a.Kind)
            {
                case CadArrayKind.Rectangular:
                    Add("AlignItems", 0);
                    Add("AxesAngle", Angle(a.AxesAngle));
                    Add("ItemSpacing", Length(a.ColumnSpacing));
                    Add("Items", a.Columns);
                    Add("LevelSpacing", Length(a.LevelSpacing));
                    Add("Levels", a.Levels);
                    Add("RowElevation", Length(a.RowElevation));
                    Add("RowSpacing", Length(a.RowSpacing));
                    Add("Rows", a.Rows);
                    break;
                case CadArrayKind.Polar:
                    Add("FillAngle", Angle(Math.Abs(a.Fill)));
                    Add("ItemSpacing", Angle(a.Between));
                    Add("Items", a.Items);
                    Add("LevelSpacing", Length(a.LevelSpacing));
                    Add("Levels", a.Levels);
                    Add("RowElevation", Length(a.RowElevation));
                    Add("RowSpacing", Length(a.RowSpacing));
                    Add("Rows", a.Rows);
                    Add("Radius", Length(a.Radius));
                    Add("StartAngle", Angle(a.StartAngle));

                    Add("Direction", a.Clockwise ? 0 : 1);

                    if (!a.Rotate)
                    {
                        Add("AlignItems", 0);
                    }

                    break;
                default:
                    Add("ItemSpacing", Length(a.Spacing));
                    Add("Items", a.Items);
                    Add("LevelSpacing", Length(a.LevelSpacing));
                    Add("Levels", a.Levels);
                    Add("RowElevation", Length(a.RowElevation));
                    Add("RowSpacing", Length(a.RowSpacing));
                    Add("Rows", a.Rows);
                    Add("AlignItems", a.Align ? 1 : 0);
                    Add("FillPath", !a.Divide && a.FillPath ? 1.0 : 0.0);
                    Add("MaintainZ", a.MaintainZ ? 1.0 : 0.0);
                    Add("Orientation", a.Tangent == CadPathTangent.Normal ? 2 : 1);

                    // Bit 1 is the way along the curve; AutoCAD 2021 sets bit 2 where the INSERT was turned or mirrored with
                    // the curve, and takes the curve into the frame of the INSERT by it (without it, it puts the items off the curve).
                    int direction = (a.FromEnd ^ a.PathReversed ? 0 : 1) | (a.PathEntity != null ? 2 : 0);

                    if (direction != 1)
                    {
                        Add("PathDirection", direction);
                    }

                    if (a.Divide)
                    {
                        Add("Method", 0);
                    }

                    Add("TangentOrientationAngle", a.Tangent == CadPathTangent.Vector ? a.TangentAngle : 0.0);

                    break;
            }

            return values;
        }

        /// <summary>A value that is an angle in radians, to be written with the unit AutoCAD gives it.</summary>
        private sealed class AngleValue
        {
            internal double Radians;
        }

        /// <summary>A value that is a distance.</summary>
        private sealed class LengthValue
        {
            internal double Distance;
        }

        private static AngleValue Angle(double radians) => new AngleValue { Radians = radians };

        private static LengthValue Length(double distance) => new LengthValue { Distance = distance };

        /// <summary>One value of the action: its name, its unit (1 a distance, 2 an angle, 0 none) and whether it is there, then the number.</summary>
        private static void Value(CadCenterMarks.Gs g, string name, object value)
        {
            g.G(90, 0);
            g.G(1, name);

            switch (value)
            {
                case int whole:
                    g.G(90, 0);
                    g.G(90, 1);
                    g.G(90, whole);
                    break;
                case double real:
                    g.G(90, 0);
                    g.G(90, 1);
                    g.G(40, real);
                    break;
                case LengthValue distance:
                    g.G(90, 1);
                    g.G(90, 1);
                    g.G(40, distance.Distance);
                    break;
                case AngleValue angle:
                    g.G(90, 2);
                    g.G(90, 1);
                    g.G(40, angle.Radians);
                    break;
            }

            g.G(330, "0");
            g.G(330, "0");
        }
    }
}
