using System.Collections.Generic;
using System.ComponentModel;
using System.Text.Json.Serialization;

namespace OpenCAD2D.Mcp
{
    /// <summary>What <c>plot_pdf</c> answers.</summary>
    internal sealed class PlotResult
    {
        /// <summary>Gets or sets the full path of the PDF written.</summary>
        public string Path { get; set; }

        public string Layout { get; set; }

        public long Bytes { get; set; }

        /// <summary>Gets or sets the sheet as the plot laid it, <c>[width, height]</c> in millimetres.</summary>
        public double[] Sheet { get; set; }

        /// <summary>Gets or sets the scale the drawing was plotted at, as <c>1:10</c>.</summary>
        public string Scale { get; set; }

        /// <summary>Gets or sets the part of the drawing on the page, <c>[minX, minY, maxX, maxY]</c>; null for an empty page.</summary>
        public double[] Area { get; set; }

        /// <summary>Gets or sets what the plot had to say, as that its plot style table's server did not answer; null for nothing.</summary>
        public string Warning { get; set; }
    }

    /// <summary>One sheet of a <c>publish_pdf</c>: what <c>plot_pdf</c> takes to plot one page.</summary>
    internal sealed class PublishSheet
    {
        /// <summary>Gets or sets the layout, or <c>Model</c>; model space where left out.</summary>
        [Description("The layout, or Model; model space where left out, as in the other tools.")]
        public string Layout { get; set; }

        /// <summary>Gets or sets the window to plot, <c>[minX, minY, maxX, maxY]</c>.</summary>
        [Description(
            "The window to plot, [minX, minY, maxX, maxY] in the units of the layout (millimetres, as the other boxes), the corners in either order, wider and higher than 0.001; the plot area the layout's setup has where left out."
        )]
        public double[] Box { get; set; }

        /// <summary>Gets or sets the sheet, as <c>A3</c>.</summary>
        [Description("The sheet, as A3 or ISO A3.")]
        public string Paper { get; set; }

        /// <summary>Gets or sets the scale, as <c>1:100</c>.</summary>
        [Description("The scale, as 1:10 (paper millimetres to drawing units).")]
        public string Scale { get; set; }

        /// <summary>Gets or sets whether the plot is fitted to the sheet.</summary>
        [Description("True to fit the plot to the sheet.")]
        public bool Fit { get; set; }

        /// <summary>Gets or sets the plot style table of this sheet, as <c>monochrome.ctb</c>, or <c>none</c>; the one of the call where left out.</summary>
        [Description(
            "The plot style table of this sheet: monochrome.ctb, grayscale.ctb, a table of the drawing's plot style folder or none; the call's plot_style where left out."
        )]
        [JsonPropertyName("plot_style")]
        public string PlotStyle { get; set; }
    }

    /// <summary>One page of what <c>publish_pdf</c> answers.</summary>
    internal sealed class PublishedPage
    {
        /// <summary>Gets or sets the page's place, counted from 1, which is the sheet's place in the call.</summary>
        public int Page { get; set; }

        public string Layout { get; set; }

        /// <summary>Gets or sets the sheet as the plot laid it, <c>[width, height]</c> in millimetres.</summary>
        public double[] Sheet { get; set; }

        /// <summary>Gets or sets the scale the drawing was plotted at, as <c>1:100</c>.</summary>
        public string Scale { get; set; }

        /// <summary>Gets or sets the part of the drawing on the page, <c>[minX, minY, maxX, maxY]</c>; null for an empty page.</summary>
        public double[] Area { get; set; }

        /// <summary>Gets or sets what the plot had to say, as that its plot style table's server did not answer; null for nothing.</summary>
        public string Warning { get; set; }
    }

    /// <summary>What <c>publish_pdf</c> answers.</summary>
    internal sealed class PublishResult
    {
        /// <summary>Gets or sets the full path of the PDF written.</summary>
        public string Path { get; set; }

        public long Bytes { get; set; }

        /// <summary>Gets or sets the pages, in the order of the sheets given.</summary>
        public IReadOnlyList<PublishedPage> Pages { get; set; }
    }

    /// <summary>What <c>export_svg</c> answers.</summary>
    internal sealed class FileResult
    {
        public string Path { get; set; }

        public string Layout { get; set; }

        public long Bytes { get; set; }
    }

    /// <summary>What <c>save_as</c> answers.</summary>
    internal sealed class SaveAsResult
    {
        public string Path { get; set; }

        /// <summary>Gets or sets <c>dxf</c> or <c>dwg</c>.</summary>
        public string Format { get; set; }

        /// <summary>Gets or sets the version written, as <c>AC1032</c>.</summary>
        public string Version { get; set; }

        public long Bytes { get; set; }

        /// <summary>Gets or sets what the version could not hold, a sentence each.</summary>
        public IReadOnlyList<string> LeftOut { get; set; }
    }

    /// <summary>What <c>purge</c> answers.</summary>
    internal sealed class PurgeResult
    {
        /// <summary>Gets or sets how many of each kind were purged, kinds in alphabetical order; a kind with none is not listed.</summary>
        public SortedDictionary<string, int> Purged { get; set; }

        public int Total { get; set; }

        /// <summary>Gets or sets what the command line said.</summary>
        public IReadOnlyList<string> Messages { get; set; }
    }

    /// <summary>What <c>audit</c> answers.</summary>
    internal sealed class AuditResult
    {
        /// <summary>Gets or sets how many errors the audit found.</summary>
        public int Found { get; set; }

        /// <summary>Gets or sets whether a fix was asked for.</summary>
        public bool Fixed { get; set; }

        /// <summary>Gets or sets how many errors are still there after the audit: all of them without a fix.</summary>
        public int Remaining { get; set; }

        /// <summary>Gets or sets how many errors of each kind were found, kinds in alphabetical order.</summary>
        public SortedDictionary<string, int> Kinds { get; set; }

        /// <summary>Gets or sets the first sentences the audit said, up to 20.</summary>
        public IReadOnlyList<string> Messages { get; set; }
    }

    /// <summary>What <c>zoom_extents</c>, <c>zoom_window</c> and <c>zoom_object</c> answer.</summary>
    internal sealed class ZoomResult
    {
        /// <summary>Gets or sets <c>app</c> for the view of the running app, <c>render</c> for the view <c>render_png</c> draws.</summary>
        public string View { get; set; }

        /// <summary>Gets or sets the part of the drawing now shown, <c>[minX, minY, maxX, maxY]</c>; null for an empty layout.</summary>
        public double[] Box { get; set; }
    }

    /// <summary>What <c>command_history</c> answers.</summary>
    internal sealed class HistoryResult
    {
        /// <summary>Gets or sets the lines, the oldest first.</summary>
        public IReadOnlyList<string> Lines { get; set; }

        /// <summary>Gets or sets how many lines the command line holds in all.</summary>
        public int Total { get; set; }

        public bool Running { get; set; }

        /// <summary>Gets or sets the prompt a running command waits at.</summary>
        public string Prompt { get; set; }
    }

    /// <summary>One fault in <c>last_errors</c>.</summary>
    internal sealed class ErrorRow
    {
        public string Time { get; set; }

        /// <summary>Gets or sets where it came from: <c>crash log</c>, <c>app request</c> or <c>tool</c>.</summary>
        public string Source { get; set; }

        /// <summary>Gets or sets the command the app ran last, the request it could not answer or the tool that failed.</summary>
        public string Where { get; set; }

        public bool Fatal { get; set; }

        /// <summary>Gets or sets the message and the head of the stack.</summary>
        public IReadOnlyList<string> Text { get; set; }
    }

    /// <summary>What <c>last_errors</c> answers.</summary>
    internal sealed class ErrorsResult
    {
        /// <summary>Gets or sets the file the app writes its crash log to; null in file mode or where the app writes none.</summary>
        public string CrashLog { get; set; }

        /// <summary>Gets or sets the app's faults: its crash log entries then the requests it could not answer, each newest first.</summary>
        public IReadOnlyList<ErrorRow> App { get; set; }

        /// <summary>Gets or sets the tool calls this server could not do, the newest first.</summary>
        public IReadOnlyList<ErrorRow> Server { get; set; }

        /// <summary>Gets or sets a sentence where the app could not be asked (a version that does not know the request).</summary>
        public string Note { get; set; }
    }

    /// <summary>One event in <c>get_events</c>: the words of its kind are filled, the others left out.</summary>
    internal sealed class EventRow
    {
        /// <summary>Gets or sets its number in the app's log.</summary>
        public long Seq { get; set; }

        /// <summary>Gets or sets what happened, as <c>commandWillStart</c> or <c>objectAppended</c>.</summary>
        public string Kind { get; set; }

        /// <summary>Gets or sets the title of the drawing it happened in; empty for <c>beginQuit</c>.</summary>
        public string Document { get; set; }

        /// <summary>Gets or sets the full path of the drawing's file; empty where the drawing has no file yet and for <c>beginQuit</c>.</summary>
        public string Path { get; set; }

        /// <summary>Gets or sets the time the app logged it, UTC, as <c>2026-12-14T08:30:00.125Z</c>.</summary>
        public string Time { get; set; }

        /// <summary>Gets or sets the command's name in capitals, for the command events.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Command { get; set; }

        /// <summary>Gets or sets the name of the system variable, for <c>systemVariableChanged</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Variable { get; set; }

        /// <summary>Gets or sets the handle of the object, for the object events.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Handle { get; set; }

        /// <summary>Gets or sets the DXF name of the entity, as <c>LINE</c>; left out for a table record and where the entity is no longer there to read (an erase by U, an entity taken out of a block definition).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Entity { get; set; }

        /// <summary>Gets or sets the table of a record, as <c>LAYER</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Table { get; set; }

        /// <summary>Gets or sets the name of a record of a table.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Name { get; set; }

        /// <summary>Gets or sets the block definition an entity is inside.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Block { get; set; }

        /// <summary>Gets or sets what changed the drawing: <c>edit</c>, <c>undo</c>, <c>redo</c> or <c>rollback</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Cause { get; set; }

        /// <summary>Gets or sets whether an <c>objectErased</c> erased the object (true) or brought it back (false).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Erased { get; set; }

        /// <summary>Gets or sets the file's full path, for the save events and <c>documentDestroyed</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string File { get; set; }

        /// <summary>Gets or sets the first line of an AutoLISP form, for <c>lispWillStart</c>.</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string Text { get; set; }

        /// <summary>Makes the row of an event the app logged.</summary>
        /// <param name="entry">The event.</param>
        /// <returns>The row.</returns>
        public static EventRow Of(OpenCAD2D.Remote.CadRemoteEvent entry) =>
            new EventRow
            {
                Seq = entry.Sequence,
                Kind = entry.Kind,
                Document = entry.Document,
                Path = entry.Path,
                Time = entry.Time.ToString(
                    "yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
                    System.Globalization.CultureInfo.InvariantCulture
                ),
                Command = entry.Command,
                Variable = entry.Variable,
                Handle = entry.Handle,
                Entity = entry.Entity,
                Table = entry.Table,
                Name = entry.Name,
                Block = entry.Block,
                Cause = entry.Cause,
                Erased = entry.Erased,
                File = entry.File,
                Text = entry.Text,
            };
    }

    /// <summary>What <c>get_events</c> answers.</summary>
    internal sealed class EventsResult
    {
        /// <summary>Gets or sets the events, the oldest first.</summary>
        public IReadOnlyList<EventRow> Events { get; set; }

        /// <summary>Gets or sets the number to give as <c>since</c> next time.</summary>
        public long Next { get; set; }

        /// <summary>Gets or sets whether events after <c>since</c> were lost because the app's log went round.</summary>
        public bool Dropped { get; set; }
    }

    /// <summary>What <c>dump_drawing</c> answers.</summary>
    internal sealed class DumpResult
    {
        public string Path { get; set; }

        public long Bytes { get; set; }

        public string Mode { get; set; }
    }

    /// <summary>One object in <c>compare_drawings</c>.</summary>
    internal sealed class ChangeRow
    {
        public string Handle { get; set; }

        public string Kind { get; set; }

        public string Layout { get; set; }

        public string Layer { get; set; }

        /// <summary>Gets or sets the names of what differs, for a changed object.</summary>
        public IReadOnlyList<string> Properties { get; set; }

        /// <summary>Gets or sets the box before, <c>[minX, minY, maxX, maxY]</c>; null for an added object.</summary>
        public double[] BoxBefore { get; set; }

        /// <summary>Gets or sets the box after; null for a removed object.</summary>
        public double[] BoxAfter { get; set; }

        /// <summary>Gets or sets how far the box moved, <c>[dx, dy]</c>, where it kept its size and moved.</summary>
        public double[] MovedBy { get; set; }
    }

    /// <summary>What <c>compare_drawings</c> answers.</summary>
    internal sealed class DiffResult
    {
        public string A { get; set; }

        public string B { get; set; }

        public bool Same { get; set; }

        public int AddedCount { get; set; }

        public int RemovedCount { get; set; }

        public int ChangedCount { get; set; }

        public int Unchanged { get; set; }

        /// <summary>Gets or sets whether a list was cut at <c>max_rows</c>.</summary>
        public bool Truncated { get; set; }

        public IReadOnlyList<ChangeRow> Added { get; set; }

        public IReadOnlyList<ChangeRow> Removed { get; set; }

        public IReadOnlyList<ChangeRow> Changed { get; set; }
    }

    /// <summary>What <c>timings</c> answers.</summary>
    internal sealed class TimingResult
    {
        public string What { get; set; }

        public string Mode { get; set; }

        /// <summary>Gets or sets the layout a render was of; null for the others.</summary>
        public string Layout { get; set; }

        /// <summary>Gets or sets the milliseconds of each run, in order; the first often includes warming up.</summary>
        public double[] Ms { get; set; }

        public double MedianMs { get; set; }

        /// <summary>Gets or sets how many entities the drawing's space holds, to read the time against.</summary>
        public int Entities { get; set; }

        /// <summary>Gets or sets what the time includes.</summary>
        public string Note { get; set; }
    }
}
