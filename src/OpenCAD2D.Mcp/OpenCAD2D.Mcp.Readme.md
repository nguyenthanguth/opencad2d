# OpenCAD2D.Mcp.exe

This is the MCP server of OpenCAD2D. An AI program that speaks the [Model Context Protocol](https://modelcontextprotocol.io)
(Claude Desktop, Claude Code, Cursor) starts it and talks to it over its standard input and output, to open a drawing, read
what is in it, draw and change things, look at the result as a picture and plot it. It needs nothing else: no Python, no
.NET installed, no window and no network port.

You do not run it yourself. You tell your AI program where it is, and the program starts it.

## The five arguments

| Argument | What it does |
|---|---|
| `--file <path>` | opens that DXF or DWG file in the server's own process; no app is needed |
| `--attach` | works on the drawing open in the running OpenCAD2D app instead, so what the agent draws appears in its window |
| `--pid <n>` | with `--attach`, the process id of the app to work with (by default the one activated last) |
| `--read-only` | refuses every tool that writes |
| `--allow-scripts` | allows `run_command`, which types free command, AutoLISP or script text |

With neither `--file` nor `--attach` the server starts with no drawing open, and the agent opens one with `open_drawing`.
`OpenCAD2D.Mcp.exe --help` lists the options and `--version` the version.

## Registering it

Add one of these to the `mcpServers` of your client's settings. The path is where the setup puts the server by default; change
it if you installed OpenCAD2D elsewhere.

The running app (it must allow other programs to connect, in its settings):

```json
{
  "mcpServers": {
    "opencad2d": {
      "command": "C:\\Users\\you\\AppData\\Local\\Programs\\OpenCAD2D\\OpenCAD2D.Mcp.exe",
      "args": ["--attach"]
    }
  }
}
```

A drawing file, with no app:

```json
{
  "mcpServers": {
    "opencad2d": {
      "command": "C:\\Users\\you\\AppData\\Local\\Programs\\OpenCAD2D\\OpenCAD2D.Mcp.exe",
      "args": ["--file", "C:\\plans\\plate.dxf"]
    }
  }
}
```

In the app, the **Copy MCP Config** button (Manage tab, Applications panel, or the command `MCPCONFIG`) copies the first block
with the right path for you.

## The guide

The whole guide is inside the server, so an agent has the one of the version installed, with no network. It calls the tool
`help` (with no topic it lists the topics; `help(topic="safety")` gives one section) or reads the resource
`opencad2d://guide`. The same guide is on the web:
https://nguyenthanguth.github.io/opencad2d/guides/presenter/mcp.html
