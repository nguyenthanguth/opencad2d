using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using GeometryHelper;

namespace OpenCAD2D.Remote
{
    /// <summary>
    /// The words of the channel. A request is <c>{"id":7,"op":"commit","doc":2,...}</c>, its answer
    /// <c>{"id":7,"ok":true,...}</c> or <c>{"id":7,"ok":false,"error":"..."}</c>; the members beside <c>op</c> and
    /// <c>doc</c> belong to the operation. A new operation is a new word here, and an app that does not know one answers
    /// with an error, so that an old client and a new app (or the other way about) keep working for what they share.
    /// </summary>
    internal static class RemoteOps
    {
        /// <summary>The version of the protocol; an app and a client of different versions refuse each other.</summary>
        public const int Version = 1;

        /// <summary>The first request of a connection: the app answers with its version, process id and title.</summary>
        public const string Hello = "hello";

        /// <summary>The open drawings: id, name, path, whether active, whether changed.</summary>
        public const string Documents = "documents";

        /// <summary>Opens a drawing from a file, or shows it where it is open already.</summary>
        public const string Open = "open";

        /// <summary>Starts a new drawing, from a template where one is named.</summary>
        public const string New = "new";

        /// <summary>Shows a drawing.</summary>
        public const string Activate = "activate";

        /// <summary>Reads objects by handle.</summary>
        public const string Get = "get";

        /// <summary>Reads the objects that match a filter (<c>kind</c>, <c>dxfType</c>, <c>layer</c>, <c>layout</c>); an app that announces the feature <c>queryDxfType</c> takes <c>dxfType</c>, an older one ignores it.</summary>
        public const string Query = "query";

        /// <summary>
        /// Asks how far the work of a request that named it (<c>work</c>) has got, and with <c>stop</c> asks it to stop; answered
        /// while that request is done. An app that announces the feature <c>work</c> takes it.
        /// </summary>
        public const string Work = "work";

        /// <summary>The handles of the objects selected.</summary>
        public const string Selected = "selected";

        /// <summary>Selects objects by handle.</summary>
        public const string Select = "select";

        /// <summary>Applies the queued inserts, modifies and deletes as one undo step.</summary>
        public const string Commit = "commit";

        /// <summary>Types text on the drawing's command line.</summary>
        public const string Command = "command";

        /// <summary>Saves a drawing to its file.</summary>
        public const string Save = "save";

        /// <summary>Saves a drawing to a file of a name.</summary>
        public const string SaveAs = "saveAs";

        /// <summary>The text styles of a drawing, in a fragment, with the names in order.</summary>
        public const string TextStyles = "textStyles";

        /// <summary>The dimension styles of a drawing, in a fragment, with the names in order.</summary>
        public const string DimStyles = "dimStyles";

        /// <summary>The multileader styles and the table styles of a drawing, as lists of their settings.</summary>
        public const string AnnotationStyles = "annotationStyles";

        /// <summary>The layouts of a drawing in tab order, with their sheet settings, entity counts and viewports.</summary>
        public const string LayoutDetails = "layoutDetails";

        /// <summary>The linetypes of a drawing, by name, with their descriptions, pattern lengths and dashes.</summary>
        public const string LinetypeDetails = "linetypeDetails";

        /// <summary>
        /// The blocks of a drawing an INSERT can place (no layout, anonymous block, external reference or xref-dependent block),
        /// by name, with the entity count of each.
        /// </summary>
        public const string BlockSummaries = "blockSummaries";

        /// <summary>The blocks of a drawing that are no layout and not anonymous, in a fragment, with the names in order.</summary>
        public const string Blocks = "blocks";

        /// <summary>The names of the linetypes of a drawing, in the order of its table.</summary>
        public const string Linetypes = "linetypes";

        /// <summary>
        /// The names of the linetypes, text styles and dimension styles of a drawing (<c>linetypes</c>, <c>textStyles</c>,
        /// <c>dimStyles</c>), those of an external reference left out; announced as the feature <c>tableNames</c>.
        /// </summary>
        public const string TableNames = "tableNames";

        /// <summary>Reads or sets the current dimension style of a drawing.</summary>
        public const string CurrentDimStyle = "currentDimStyle";

        /// <summary>
        /// The events of the app logged after a number (<c>since</c>, 0 for the first; <c>max</c>, 1 to 1000; <c>kinds</c>, the kinds wanted, all where left out):
        /// <c>events</c>, each with <c>seq</c>, <c>kind</c>, <c>document</c>, <c>time</c> and the words of its kind, <c>next</c>, the number to ask from next time, and
        /// <c>dropped</c>, true where events after <c>since</c> were lost. The first request makes the app start logging; announced as the feature <c>events</c>.
        /// </summary>
        public const string Events = "events";

        /// <summary>The drawing as JSON, or as a graph, in millimetres, block references walked down to what they draw.</summary>
        public const string Export = "export";

        /// <summary>Closes a drawing without saving; refused where it has changes not saved, unless told to discard them.</summary>
        public const string Close = "close";

        /// <summary>Waits for the user to pick a point, an object or objects in a drawing.</summary>
        public const string Pick = "pick";

        /// <summary>The layers of a drawing with their looks.</summary>
        public const string Layers = "layers";

        /// <summary>Reads or sets the current layer of a drawing.</summary>
        public const string CurrentLayer = "currentLayer";

        /// <summary>
        /// Asks the user a question inside a run of a tool (a point, a distance, an angle, a number, a text, a keyword, an
        /// object or objects) and waits for the answer without holding up any other client. Only on the channel of the tools.
        /// </summary>
        public const string Ask = "ask";

        /// <summary>
        /// Runs a command inside a run, with the answers its prompts are given (text, a point, a list of handles; a backslash
        /// leaves a prompt to the user), and waits for the command to end. Only on the channel of the tools.
        /// </summary>
        public const string Feed = "feed";

        /// <summary>
        /// Reads a setting the tool declares in its plugin.json (<c>name</c>): the answer holds its <c>value</c> and its <c>kind</c>.
        /// Only on the channel of the tools, answered without waiting for the app's window thread.
        /// </summary>
        public const string ToolSetting = "toolSetting";

        /// <summary>
        /// Sets a setting the tool declares in its plugin.json (<c>name</c>, <c>value</c>); the app keeps it in the settings file.
        /// Only on the channel of the tools, answered without waiting for the app's window thread.
        /// </summary>
        public const string SetToolSetting = "setToolSetting";

        /// <summary>Writes a line on the command line of the drawing a run works in.</summary>
        public const string Write = "write";

        /// <summary>Ends a run well: the changes it made stay, as one undo step named after the command.</summary>
        public const string End = "end";

        /// <summary>Ends a run that failed: the changes it made are taken back and the line it gives is written.</summary>
        public const string Fail = "fail";

        /// <summary>The names of the model tab and the layouts of a drawing, in the order of the tabs.</summary>
        public const string Layouts = "layouts";

        /// <summary>Reads or sets the layout a drawing shows.</summary>
        public const string CurrentLayout = "currentLayout";

        /// <summary>Reads the extents the header of a drawing holds (<c>EXTMIN</c> and <c>EXTMAX</c>).</summary>
        public const string Extents = "extents";

        /// <summary>Zooms the view of the drawing shown: extents, window, objects, center, scaled or previous (<c>how</c>).</summary>
        public const string Zoom = "zoom";

        /// <summary>Pans the view of the drawing shown by a displacement (<c>dx</c>, <c>dy</c>).</summary>
        public const string Pan = "pan";

        /// <summary>Regenerates a drawing, as REGEN does.</summary>
        public const string Regen = "regen";

        /// <summary>Reads the view of the drawing shown (<c>min</c>, <c>max</c>, <c>window</c>), or sets it where <c>min</c> and <c>max</c> are given.</summary>
        public const string View = "view";

        /// <summary>The names of the named views of a drawing.</summary>
        public const string NamedViews = "namedViews";

        /// <summary>Saves the view on screen under a name.</summary>
        public const string SaveView = "saveView";

        /// <summary>Shows a named view.</summary>
        public const string RestoreView = "restoreView";

        /// <summary>Erases a named view.</summary>
        public const string DeleteView = "deleteView";

        /// <summary>Reads a system variable of a drawing, or sets it where <c>value</c> is given.</summary>
        public const string Variable = "variable";

        /// <summary>The objects a window or a crossing window takes, or all of the working space (<c>how</c>), as <see cref="Get"/> answers.</summary>
        public const string SelectArea = "selectArea";

        /// <summary>
        /// The boxes of the entities of a space as they are drawn (<c>layout</c>), or of the handles asked (<c>handles</c>): <c>handles</c> and
        /// <c>boxes</c>, four numbers a handle. With <c>skip</c> and <c>take</c> only that page of the rows is answered, and <c>total</c> is the number of rows there are.
        /// </summary>
        public const string Bounds = "bounds";

        /// <summary>The entities whose words overlap what is drawn near them (<c>layout</c>, <c>words</c>, <c>over</c>, <c>handles</c>, <c>tolerance</c>): <c>words</c>, <c>others</c> and <c>boxes</c>.</summary>
        public const string Overlaps = "overlaps";

        /// <summary>The whole drawing as the app has it now, with changes not saved: <c>text</c>, the DXF text of its database.</summary>
        public const string Database = "database";

        /// <summary>The box and word frames of an object (<c>fragment</c>, a small drawing holding it) as it would be drawn once added, without adding it: <c>box</c> and <c>frames</c>.</summary>
        public const string Measure = "measure";

        /// <summary>The same for a multileader of words (<c>style</c>, <c>arrow</c>, <c>landing</c>, <c>words</c>, <c>scale</c>).</summary>
        public const string MeasureLeader = "measureLeader";

        /// <summary>The empty rectangles of a frame (<c>layout</c>, <c>frame</c>, <c>kinds</c>, <c>margin</c>, <c>minWidth</c>, <c>minHeight</c>, <c>tolerance</c>): <c>boxes</c>, four numbers a rectangle.</summary>
        public const string FreeSpace = "freeSpace";

        /// <summary>Whether a candidate place is free (<c>layout</c>, <c>candidate</c>, <c>kinds</c>, <c>margin</c>, <c>tolerance</c>): <c>fits</c>.</summary>
        public const string Fits = "fits";

        /// <summary>A drawing checked against a drawing standard (<c>standard</c>, its JSON text; <c>modelScale</c>, <c>tolerance</c>): <c>name</c>, <c>total</c>, <c>rules</c> and <c>violations</c>.</summary>
        public const string CheckStandard = "check";

        /// <summary>
        /// The CAD standards of a drawing, its .dws files (<c>action</c>: report, associate, fix, fix_all, ignore or unignore;
        /// <c>files</c>, <c>number</c>, <c>replacement</c>): <c>report</c>, the report afterwards.
        /// </summary>
        public const string CadStandards = "cadStandards";

        /// <summary>Keeps a drawing as it stands: <c>snapshot</c>, the number to reset it with.</summary>
        public const string Snapshot = "snapshot";

        /// <summary>Puts a drawing back as a snapshot (<c>snapshot</c>, its number) kept it; the steps made since are forgotten.</summary>
        public const string Reset = "reset";

        /// <summary>Lets the app forget a snapshot (<c>snapshot</c>, its number) and the memory it holds.</summary>
        public const string ReleaseSnapshot = "releaseSnapshot";

        /// <summary>An edit the core makes in one call (<c>what</c> and <c>args</c>, as <c>CadMake</c> takes them): <c>results</c>, the texts it gives back.</summary>
        public const string Make = "make";

        /// <summary>Answers the object prompt of the command that is running with objects of the drawing (<c>handles</c>), as a pick does: <c>taken</c>, <c>completed</c> and <c>output</c>.</summary>
        public const string FeedSelection = "feedSelection";

        /// <summary>What the Properties palette shows for entities (<c>handles</c>): <c>label</c> and <c>groups</c>, each with a <c>title</c> and <c>rows</c> of <c>label</c>, <c>value</c> and <c>readOnly</c>.</summary>
        public const string Properties = "properties";

        /// <summary>The handles an area takes in a space, whole and not held to the view (<c>layout</c>, <c>how</c> as window, crossing, fence, wpolygon, cpolygon or point, <c>points</c>, <c>tolerance</c>): <c>handles</c>.</summary>
        public const string SelectGeometry = "selectGeometry";

        /// <summary>The lines LIST writes for entities (<c>handles</c>), run in a command session of its own: <c>lines</c>.</summary>
        public const string List = "list";

        /// <summary>The layouts of a drawing made and set up (<c>action</c>: <c>list</c>, <c>add</c>, <c>setup</c>, <c>viewport</c>, with the arguments of each): <c>layouts</c>, <c>layout</c> or <c>handle</c>.</summary>
        public const string Sheets = "sheets";

        /// <summary>
        /// Reads objects by handle with the blocks they place left out (<c>handles</c>, at most 500): an INSERT comes with a block of its
        /// name that holds only the attribute definitions, a viewport comes too, and the handles there is no object for are in
        /// <c>missing</c>. Announced as the feature <c>objectsShallow</c>, which a <c>commit</c> with <c>shallow</c> set also needs.
        /// </summary>
        public const string ObjectsShallow = "objectsShallow";

        /// <summary>
        /// Reads a block of the drawing a page at a time (<c>name</c>, <c>skip</c>, <c>take</c> up to 500): the block with its attribute
        /// definitions and the entities of the page, <c>total</c> the entities that are not attribute definitions; <c>found</c> is false
        /// where the drawing has no such block. Announced as the feature <c>block</c>.
        /// </summary>
        public const string Block = "block";

        /// <summary>
        /// Filters, counts, groups and pages the entities of a layout in the app (<c>layout</c>, <c>kinds</c>, <c>layers</c>, <c>colors</c>,
        /// <c>linetypes</c>, <c>box</c>, <c>rows</c> as entities, texts or dimensions, <c>styles</c>, <c>contains</c>, <c>types</c>, <c>groupBy</c>,
        /// <c>measure</c>, <c>handles</c>, <c>like</c> with <c>match</c>, <c>selectable</c>, <c>skip</c>, <c>take</c> up to 500, <c>with</c> objects and boxes, <c>extents</c>):
        /// <c>total</c>, <c>layout</c>, <c>groups</c>, the page's <c>handles</c> (with <c>rowIndex</c> for texts), <c>boxes</c> and <c>noBox</c>, <c>extents</c>, and the page's objects as <see cref="ObjectsShallow"/> gives them
        /// (<c>fragment</c>, <c>refs</c>, <c>stubs</c>). Announced as the feature <c>find</c>, which the paged <c>bounds</c> goes with.
        /// </summary>
        public const string Find = "find";

        /// <summary>
        /// Draws a layout of the drawing as it stands in the app to a PNG, from the display list the app has (<c>layout</c>, <c>box</c>,
        /// <c>width</c>, <c>height</c>, <c>dpi</c>, <c>background</c> as white or dark, <c>text</c> as canvas, full or a pixel height): <c>png</c> as base64,
        /// <c>width</c> and <c>height</c>. Announced as the feature <c>renderPng</c>; a host with no drawing of its own refuses it.
        /// </summary>
        public const string RenderPng = "renderPng";

        /// <summary>
        /// Plots a layout of the drawing to a one-page PDF file the app writes (<c>path</c>, <c>overwrite</c>, <c>layout</c>, <c>paper</c>,
        /// <c>scale</c>, <c>fit</c>, <c>box</c>): <c>path</c>, <c>bytes</c> and <c>pages</c>, one with its <c>sheet</c>, <c>scale</c> and <c>area</c>.
        /// Announced as the feature <c>plotPdf</c>.
        /// </summary>
        public const string PlotPdf = "plotPdf";

        /// <summary>
        /// Plots several sheets to one PDF file the app writes (<c>path</c>, <c>overwrite</c>, <c>sheets</c>, each with the members of
        /// <see cref="PlotPdf"/> beside <c>path</c>): <c>path</c>, <c>bytes</c> and <c>pages</c>. Announced as the feature <c>publishPdf</c>.
        /// </summary>
        public const string PublishPdf = "publishPdf";

        /// <summary>Draws a layout to an SVG file the app writes (the members of <see cref="RenderPng"/>, <c>path</c> and <c>overwrite</c>): <c>path</c> and <c>bytes</c>. Announced as the feature <c>exportSvg</c>.</summary>
        public const string ExportSvg = "exportSvg";

        /// <summary>
        /// Writes a copy of the drawing as it stands to a DXF or DWG file the app writes (<c>path</c>, <c>overwrite</c>, <c>format</c>,
        /// <c>version</c> as <c>AC1027</c>), the open drawing left as it is: <c>path</c>, <c>bytes</c> and <c>leftOut</c>, what a DWG cannot hold.
        /// Announced as the feature <c>saveCopy</c>.
        /// </summary>
        public const string SaveCopy = "saveCopy";

        /// <summary>
        /// Checks the drawing as AUDIT does and fixes nothing: <c>found</c>, <c>kinds</c> (the count of each kind) and <c>messages</c>, the
        /// first 20 sentences. Announced as the feature <c>audit</c>.
        /// </summary>
        public const string Audit = "audit";

        /// <summary>
        /// Times <c>runs</c> (1 to 20) of <c>what</c>, <c>regen</c> or <c>render</c> (of <c>layout</c>), in the app: <c>ms</c>, one number for each run.
        /// Announced as the feature <c>timings</c>.
        /// </summary>
        public const string Timings = "timings";

        /// <summary>
        /// Takes back <c>count</c> steps (1 where left out) of the drawing's undo list, as U does, and writes nothing on the command
        /// line: <c>done</c> is true where at least one step was taken back, <c>name</c> the names of the steps as U writes them
        /// ("LINE", "GROUP LINE CIRCLE"). Refused while a command of the user runs. Announced as the feature <c>undo</c>.
        /// </summary>
        public const string Undo = "undo";

        /// <summary>
        /// Puts forward again the step an undo took back, as REDO does, and writes nothing on the command line: <c>done</c> and
        /// <c>name</c> as <see cref="Undo"/>. Refused while a command of the user runs. Announced as the feature <c>redo</c>.
        /// </summary>
        public const string Redo = "redo";

        /// <summary>
        /// Begins, ends or cancels a group of undo steps (<c>action</c> <c>begin</c>, <c>end</c> or <c>cancel</c>), as UNDO BEgin and UNDO End do, and writes
        /// nothing on the command line: the steps made from the begin to the end are taken back and put again as one. A begin is
        /// refused while a command of the user runs; an end never is, so that a group is always closed. A <c>cancel</c> ends the group
        /// the connection began and takes back the steps it made, forgetting them (answers <c>taken</c>: whether any were); an app that
        /// announces the feature <c>undoGroupCancel</c> does it, an older one refuses the action. Announced as the feature
        /// <c>undoGroup</c>.
        /// </summary>
        public const string UndoGroup = "undoGroup";

        /// <summary>
        /// Begins or ends a dry run on the drawing (<c>action</c> <c>begin</c> or <c>end</c>): while active, every save, export,
        /// and plot to a file of the drawing is refused at runtime. Announced as the feature <c>dryRun</c>.
        /// </summary>
        public const string DryRun = "dryRun";
    }

    /// <summary>One app that has announced itself in the instance folder.</summary>
    internal sealed class RemoteInstance
    {
        /// <summary>Gets or sets the process id of the app.</summary>
        public int ProcessId { get; set; }

        /// <summary>Gets or sets the title of the app's window.</summary>
        public string Title { get; set; }

        /// <summary>Gets or sets the time the user last activated the app, in UTC.</summary>
        public DateTime LastActivated { get; set; }

        /// <summary>Gets or sets the time the app's process started, in UTC, which a client compares with the process that has the id now; <see cref="DateTime.MinValue"/> for a file that does not say.</summary>
        public DateTime ProcessStarted { get; set; }

        /// <summary>Gets or sets the name of the app's pipe.</summary>
        public string Pipe { get; set; }

        /// <summary>Gets or sets the file the instance was read from or is written to.</summary>
        public string FilePath { get; set; }

        /// <summary>The folder the apps announce themselves in: <c>%LocalAppData%\OpenCAD2D\Remote</c>.</summary>
        public static string DefaultFolder() =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "OpenCAD2D",
                "Remote"
            );

        /// <summary>The pipe of an app: <c>OpenCAD2D.&lt;process id&gt;</c>, with <c>.&lt;instance&gt;</c> after it for a second server of one process.</summary>
        public static string PipeName(int processId, string instance) =>
            "OpenCAD2D." + processId.ToString(CultureInfo.InvariantCulture) + Suffix(instance);

        /// <summary>The file of an app: <c>&lt;process id&gt;.json</c>, with <c>.&lt;instance&gt;</c> before the extension for a second server of one process.</summary>
        public static string FileName(int processId, string instance) =>
            processId.ToString(CultureInfo.InvariantCulture) + Suffix(instance) + ".json";

        private static string Suffix(string instance) => string.IsNullOrEmpty(instance) ? string.Empty : "." + instance;

        /// <summary>Writes the instance to its file, whole or not at all.</summary>
        public void Write()
        {
            string json = RemoteJson.Write(
                new JsonObject()
                    .Set("protocol", (long)RemoteOps.Version)
                    .Set("processId", (long)ProcessId)
                    .Set("title", Title ?? string.Empty)
                    .Set("lastActivated", LastActivated.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture))
                    .Set("pipe", Pipe)
                    .Set(
                        "processStarted",
                        ProcessStarted == DateTime.MinValue
                            ? null
                            : ProcessStarted.ToUniversalTime().ToString("o", CultureInfo.InvariantCulture)
                    )
            );
            string folder = Path.GetDirectoryName(FilePath);

            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            string temporary = FilePath + ".tmp";
            bool moved = false;

            try
            {
                File.WriteAllText(temporary, json, new UTF8Encoding(false));

                if (File.Exists(FilePath))
                {
                    try
                    {
                        File.Replace(temporary, FilePath, null);
                    }
                    catch (FileNotFoundException)
                    {
                        File.Move(temporary, FilePath);
                    }
                }
                else
                {
                    try
                    {
                        File.Move(temporary, FilePath);
                    }
                    catch (IOException) when (File.Exists(FilePath))
                    {
                        File.Replace(temporary, FilePath, null);
                    }
                }

                moved = true;
            }
            finally
            {
                if (!moved)
                {
                    try
                    {
                        if (File.Exists(temporary))
                        {
                            File.Delete(temporary);
                        }
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                    {
                        GeometryHelperLog.Debug("Remote: " + temporary + " could not be deleted: " + ex.Message);
                    }
                }
            }
        }

        /// <summary>Takes the instance's file away, as the app does on exit; a file already gone is no error.</summary>
        public void Delete()
        {
            try
            {
                File.Delete(FilePath);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                GeometryHelperLog.Debug("Remote: " + FilePath + " could not be deleted: " + ex.Message);
            }
        }

        /// <summary>
        /// The apps running now, the last activated first (a tie by process id, then by file name): the files of the folder
        /// whose process is alive. A file of a process that is gone, of a process id another program took since, or one that does not read,
        /// is taken away; one whose process Windows does not let this one look at is left alone and not listed.
        /// </summary>
        public static List<RemoteInstance> ReadAll(string folder)
        {
            var found = new List<RemoteInstance>();

            if (!Directory.Exists(folder))
            {
                return found;
            }

            string[] files = Directory.GetFiles(folder, "*.json");
            Array.Sort(files, StringComparer.Ordinal);

            foreach (string file in files)
            {
                RemoteInstance instance = TryRead(file);

                // A file that does not read, or is of another protocol, may be a newer app's: it is left alone.
                if (instance == null)
                {
                    continue;
                }

                ProcessState state = StateOf(instance);

                if (state == ProcessState.Gone)
                {
                    instance.Delete();
                    continue;
                }

                if (state == ProcessState.Foreign)
                {
                    continue;
                }

                found.Add(instance);
            }

            found.Sort(
                (a, b) =>
                {
                    int order = b.LastActivated.CompareTo(a.LastActivated);
                    order = order != 0 ? order : a.ProcessId.CompareTo(b.ProcessId);
                    return order != 0 ? order : string.CompareOrdinal(a.FilePath, b.FilePath);
                }
            );
            return found;
        }

        /// <summary>Gets whether a pipe name is a plain local named-pipe name (non-empty, no path separators, traversal or control characters).</summary>
        internal static bool IsValidPipeName(string pipe)
        {
            if (
                string.IsNullOrWhiteSpace(pipe)
                || string.Equals(pipe, ".", StringComparison.Ordinal)
                || pipe.IndexOf("..", StringComparison.Ordinal) >= 0
            )
            {
                return false;
            }

            foreach (char c in pipe)
            {
                if (c == '\\' || c == '/' || c < ' ' || c == '\x7f')
                {
                    return false;
                }
            }

            return true;
        }

        private static RemoteInstance TryRead(string file)
        {
            try
            {
                var o = RemoteJson.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject;
                string pipe = o?.GetString("pipe");

                if (!IsValidPipeName(pipe) || o.GetLong("protocol") != RemoteOps.Version)
                {
                    return null;
                }

                object rawPid = o.Get("processId");
                long pid =
                    rawPid is long whole ? whole
                    : rawPid is int small ? small
                    : -1;

                if (pid <= 0 || pid > int.MaxValue)
                {
                    return null;
                }

                return new RemoteInstance
                {
                    ProcessId = (int)pid,
                    Title = o.GetString("title") ?? string.Empty,
                    LastActivated = DateTime.TryParse(
                        o.GetString("lastActivated"),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out DateTime when
                    )
                        ? when
                        : DateTime.MinValue,
                    ProcessStarted = DateTime.TryParse(
                        o.GetString("processStarted"),
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                        out DateTime began
                    )
                        ? began
                        : DateTime.MinValue,
                    Pipe = pipe,
                    FilePath = file,
                };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                GeometryHelperLog.Debug("Remote: " + file + " does not read: " + ex.Message);
                return null;
            }
        }

        /// <summary>
        /// Whether a process that started at one time is the one a file says started at another: the same to within the clock's
        /// second or two, as a process started at 10:00:00 is the one announced at 10:00:01 and not the one that took its id at 10:05.
        /// </summary>
        /// <param name="started">When the process that has the id now started, in UTC.</param>
        /// <param name="announced">When the file says its process started, in UTC.</param>
        /// <returns>Whether they are the same process.</returns>
        internal static bool StartedTogether(DateTime started, DateTime announced) =>
            Math.Abs((started - announced).TotalSeconds) <= 2;

        /// <summary>What a process id of an instance file is now.</summary>
        private enum ProcessState
        {
            /// <summary>The app that wrote the file.</summary>
            Ours,

            /// <summary>No process, or another program that took the id since: the file is stale.</summary>
            Gone,

            /// <summary>A process Windows does not let this one look at (System, a service, another user's).</summary>
            Foreign,
        }

        /// <summary>
        /// What the process of an instance file is: the app that wrote it, gone (or another program that took the process id
        /// since), or a process Windows does not let this one look at. That is not the app, which the user started and owns:
        /// its file is left alone, not deleted, and not listed.
        /// </summary>
        private static ProcessState StateOf(RemoteInstance instance)
        {
            try
            {
                using (Process process = Process.GetProcessById(instance.ProcessId))
                {
                    if (process.HasExited)
                    {
                        return ProcessState.Gone;
                    }

                    // A file that says when its process started is for the process that started then, to within the clock's
                    // second or two: another program with the same id started at another time. An older file does not say, and
                    // is judged by its write time: the file is written after the app started and again each time it is
                    // activated, so a process that started later than the file is another program.
                    DateTime started = process.StartTime.ToUniversalTime();
                    bool same =
                        instance.ProcessStarted != DateTime.MinValue
                            ? StartedTogether(started, instance.ProcessStarted)
                            : started <= File.GetLastWriteTimeUtc(instance.FilePath).AddSeconds(5);
                    return same ? ProcessState.Ours : ProcessState.Gone;
                }
            }
            catch (ArgumentException)
            {
                return ProcessState.Gone;
            }
            catch (InvalidOperationException)
            {
                return ProcessState.Gone;
            }
            catch (Win32Exception ex)
            {
                GeometryHelperLog.Debug(
                    "Remote: process " + instance.ProcessId + " cannot be looked at: " + ex.Message
                );
                return ProcessState.Foreign;
            }
        }
    }
}
