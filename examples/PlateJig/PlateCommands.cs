using System;
using System.Globalization;
using System.Windows.Input;
#if AUTOCAD
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.Runtime;
using Autodesk.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;
#else
using OpenCAD2D.ApplicationServices;
using OpenCAD2D.DatabaseServices;
using OpenCAD2D.EditorInput;
using OpenCAD2D.Geometry;
using OpenCAD2D.Runtime;
using OpenCAD2D.UI;
using AcApp = OpenCAD2D.ApplicationServices.Core.Application;
#endif

[assembly: ExtensionApplication(typeof(PlateJig.PlateApplication))]

namespace PlateJig
{
    /// <summary>Puts the tab Plates on the ribbon, once there is one.</summary>
    public sealed class PlateApplication : IExtensionApplication
    {
        private const string TabId = "PLATEJIG";

        /// <summary>Makes the tab now, or when the window has made its ribbon.</summary>
        public void Initialize()
        {
            if (ComponentManager.Ribbon == null)
            {
                ComponentManager.ItemInitialized += OnItemInitialized;
            }
            else
            {
                MakeTab();
            }
        }

        /// <summary>Takes the tab away.</summary>
        public void Terminate()
        {
            ComponentManager.ItemInitialized -= OnItemInitialized;
            RibbonTab tab = ComponentManager.Ribbon?.FindTab(TabId);

            if (tab != null)
            {
                ComponentManager.Ribbon.Tabs.Remove(tab);
            }
        }

        private void OnItemInitialized(object sender, RibbonItemEventArgs e)
        {
            if (ComponentManager.Ribbon != null)
            {
                ComponentManager.ItemInitialized -= OnItemInitialized;
                MakeTab();
            }
        }

        private static void MakeTab()
        {
            var source = new RibbonPanelSource { Title = "Plates" };
            source.Items.Add(Button("Place plate", "PLATE "));
            source.Items.Add(Button("Settings", "PLATEPALETTE "));
            var tab = new RibbonTab { Title = "Plates", Id = TabId };
            tab.Panels.Add(new RibbonPanel { Source = source });
            ComponentManager.Ribbon.Tabs.Add(tab);
        }

        private static RibbonButton Button(string text, string command) =>
            new RibbonButton
            {
                Text = text,
                ShowText = true,
                CommandHandler = new Send(),
                CommandParameter = command,
            };

        private sealed class Send : ICommand
        {
            public event EventHandler CanExecuteChanged
            {
                add { }
                remove { }
            }

            public bool CanExecute(object parameter) => true;

            public void Execute(object parameter)
            {
                if (parameter is RibbonCommandItem item)
                {
                    AcApp.DocumentManager.MdiActiveDocument?.SendStringToExecute(
                        "\x03\x03" + item.CommandParameter,
                        true,
                        false,
                        false
                    );
                }
            }
        }
    }

    /// <summary>What the tool keeps from one session to the next.</summary>
    public static class PlateSettings
    {
        /// <summary>Gets or sets how much is cut off each corner of a plate, in drawing units; 0 for square corners.</summary>
        public static double Chamfer
        {
            get =>
                double.TryParse(
                    Read("Chamfer", "0"),
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double value
                )
                && value >= 0
                    ? value
                    : 0;
            set => Write("Chamfer", value.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Gets or sets the layer plates are drawn on.</summary>
        public static string Layer
        {
            get => Read("Layer", "PLATES");
            set => Write("Layer", value);
        }

        private static IConfigurationSection Open(IConfigurationSection profile) =>
            profile.ContainsSubsection("PlateJig")
                ? profile.OpenSubsection("PlateJig")
                : profile.CreateSubsection("PlateJig");

        private static string Read(string name, string usual)
        {
            using (IConfigurationSection profile = AcApp.UserConfigurationManager.OpenCurrentProfile())
            using (IConfigurationSection mine = Open(profile))
            {
                return (string)mine.ReadProperty(name, usual);
            }
        }

        private static void Write(string name, string value)
        {
            using (IConfigurationSection profile = AcApp.UserConfigurationManager.OpenCurrentProfile())
            using (IConfigurationSection mine = Open(profile))
            {
                mine.WriteProperty(name, value);
            }
        }
    }

    /// <summary>PLATE places a rectangular plate, dragged by its second corner.</summary>
    public sealed class PlateCommands
    {
        /// <summary>Asks for a corner, drags the other, and draws the plate with the chamfer and on the layer kept.</summary>
        [CommandMethod("PLATE")]
        public void Place()
        {
            Document document = AcApp.DocumentManager.MdiActiveDocument;
            Editor editor = document.Editor;
            PromptPointResult first;

            while (true)
            {
                first = editor.GetPoint(new PromptPointOptions("\nFirst corner or [Chamfer]: ", "Chamfer"));

                if (first.Status != PromptStatus.Keyword)
                {
                    break;
                }

                var ask = new PromptDistanceOptions("\nChamfer: ")
                {
                    AllowNegative = false,
                    DefaultValue = PlateSettings.Chamfer,
                    UseDefaultValue = true,
                };
                PromptDoubleResult given = editor.GetDistance(ask);

                if (given.Status == PromptStatus.OK)
                {
                    PlateSettings.Chamfer = given.Value;
                }
            }

            if (first.Status != PromptStatus.OK)
            {
                return;
            }

            var jig = new Rectangle(first.Value, editor.CurrentUserCoordinateSystem, PlateSettings.Chamfer);

            if (editor.Drag(jig).Status != PromptStatus.OK)
            {
                jig.Plate.Dispose();
                return;
            }

            Database database = document.Database;

            using (Transaction transaction = database.TransactionManager.StartTransaction())
            {
                jig.Plate.LayerId = Layer(database, transaction, PlateSettings.Layer);
                var space = (BlockTableRecord)transaction.GetObject(database.CurrentSpaceId, OpenMode.ForWrite);
                space.AppendEntity(jig.Plate);
                transaction.AddNewlyCreatedDBObject(jig.Plate, true);
                transaction.Commit();
            }
        }

        private static ObjectId Layer(Database database, Transaction transaction, string name)
        {
            var layers = (LayerTable)transaction.GetObject(database.LayerTableId, OpenMode.ForRead);

            if (layers.Has(name))
            {
                return layers[name];
            }

            layers.UpgradeOpen();
            var layer = new LayerTableRecord { Name = name };
            ObjectId id = layers.Add(layer);
            transaction.AddNewlyCreatedDBObject(layer, true);
            return id;
        }

        private sealed class Rectangle : EntityJig
        {
            private readonly Point3d _first;
            private readonly Matrix3d _ucs;
            private readonly double _chamfer;
            private Point3d _other;

            internal Rectangle(Point3d first, Matrix3d ucs, double chamfer)
                : base(new Polyline())
            {
                _first = first;
                _ucs = ucs;
                _chamfer = chamfer;
                _other = first;
                Shape();
            }

            internal Polyline Plate => (Polyline)Entity;

            protected override SamplerStatus Sampler(JigPrompts prompts)
            {
                var ask = new JigPromptPointOptions("\nOpposite corner: ")
                {
                    UserInputControls = UserInputControls.Accept3dCoordinates,
                };
                PromptPointResult given = prompts.AcquirePoint(ask);

                if (given.Status != PromptStatus.OK)
                {
                    return SamplerStatus.Cancel;
                }

                // A jig's points are world coordinates.
                Point3d other = given.Value.TransformBy(_ucs.Inverse());

                if (other.IsEqualTo(_other))
                {
                    return SamplerStatus.NoChange;
                }

                _other = other;
                return SamplerStatus.OK;
            }

            protected override bool Update()
            {
                Shape();
                return true;
            }

            // The corners in the UCS, each cut by the chamfer where the sides are long enough, given to the polyline in the
            // coordinates of its own plane.
            private void Shape()
            {
                double x1 = Math.Min(_first.X, _other.X);
                double x2 = Math.Max(_first.X, _other.X);
                double y1 = Math.Min(_first.Y, _other.Y);
                double y2 = Math.Max(_first.Y, _other.Y);
                double c = Math.Min(_chamfer, Math.Min(x2 - x1, y2 - y1) / 2);
                double[,] corners =
                    c > 0
                        ? new[,]
                        {
                            { x1 + c, y1 },
                            { x2 - c, y1 },
                            { x2, y1 + c },
                            { x2, y2 - c },
                            { x2 - c, y2 },
                            { x1 + c, y2 },
                            { x1, y2 - c },
                            { x1, y1 + c },
                        }
                        : new[,]
                        {
                            { x1, y1 },
                            { x2, y1 },
                            { x2, y2 },
                            { x1, y2 },
                        };

                Vector3d normal = _ucs.CoordinateSystem3d.Zaxis;
                var plane = new Plane(Point3d.Origin, normal);
                Polyline plate = Plate;
                plate.Normal = normal;
                int count = corners.GetLength(0);

                while (plate.NumberOfVertices > count)
                {
                    plate.RemoveVertexAt(plate.NumberOfVertices - 1);
                }

                for (int i = 0; i < count; i++)
                {
                    Point3d world = new Point3d(corners[i, 0], corners[i, 1], _first.Z).TransformBy(_ucs);
                    Point2d flat = world.Convert2d(plane);

                    if (i == 0)
                    {
                        plate.Elevation = (world - Point3d.Origin).DotProduct(normal);
                    }

                    if (i < plate.NumberOfVertices)
                    {
                        plate.SetPointAt(i, flat);
                    }
                    else
                    {
                        plate.AddVertexAt(i, flat, 0, 0, 0);
                    }
                }

                plate.Closed = true;
            }
        }
    }
}
