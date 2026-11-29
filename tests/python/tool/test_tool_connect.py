"""R14: ``connect()`` inside a tool is the channel of the tools, the app that started the tool, with no setting to allow it."""

from collections.abc import Callable
from pathlib import Path
from typing import Any

from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]

SOURCE = '''
import sys
from opencad2d.cad import command, connect

@command("LIST")
def listing():
    with connect() as app:
        print("documents", [d.name for d in app.documents], file=sys.stderr)

@command("ELSEWHERE")
def elsewhere():
    try:
        connect(pid=1)
    except Exception as error:
        print("elsewhere", type(error).__name__, file=sys.stderr)
'''


def _line(tool: ToolProcess, start: str) -> str:
    found = [line for line in tool.stderr if line.startswith(start)]
    assert found, f"The tool never wrote {start!r}: {tool.stderr}"
    return found[0]


def test_connect_in_a_command_reaches_the_app_that_started_the_tool_by_its_private_channel(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any
) -> None:
    tool, _, token = start_tool(tool_folder("Lister", SOURCE))
    tool.receive("ready")

    run_command(tool, "LIST", token)

    tool.receive("ended")
    assert _line(tool, "documents") == "documents ['Drawing1.dxf']"


def test_connect_with_a_process_id_still_looks_for_that_running_app(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any
) -> None:
    tool, _, token = start_tool(tool_folder("Lister", SOURCE))
    tool.receive("ready")

    run_command(tool, "ELSEWHERE", token)

    tool.receive("ended")
    assert _line(tool, "elsewhere") == "elsewhere RuntimeError"
