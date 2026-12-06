"""Audit 26 MEDIUM rows (tool): #47 cmd() and #48 pick_objects(message)."""

from __future__ import annotations

import json
import threading
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any

from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]


def test_row47_tool_cmd_with_no_args_raises_value_error(
    start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any, tmp_path: Path
) -> None:
    out = tmp_path / "err.txt"
    source = f'''
from opencad2d.cad import cmd, command

@command("BADCMD")
def bad_cmd():
    try:
        cmd()
    except ValueError as error:
        open({str(out)!r}, "w", encoding="utf-8").write(type(error).__name__)
'''
    tool, _, token = start_tool(tool_folder("BadCmd", source))
    tool.receive("ready")
    run_command(tool, "BADCMD", token)
    tool.receive("ended")
    assert out.is_file() and out.read_text(encoding="utf-8") == "ValueError"


def test_row48_tool_pick_objects_uses_custom_message(
    server: Any, start_tool: Started, tool_folder: Make, run_command: Run, drawing: Any, tmp_path: Path
) -> None:
    out = tmp_path / "picked.json"
    source = f'''
import json
from opencad2d.cad import _tool, active_drawing, command

asked = []
real_ask = _tool.ask

def spy_ask(name, kind, message, base, keywords, default):
    asked.append([kind, message])
    return real_ask(name, kind, message, base, keywords, default)

_tool.ask = spy_ask

@command("PICKMSG")
def pick_msg():
    chosen = active_drawing().pick_objects("Select beams")
    open({str(out)!r}, "w", encoding="utf-8").write(json.dumps({{"count": len(chosen), "asked": asked}}))
'''
    tool, _, token = start_tool(tool_folder("PickMsg", source))
    tool.receive("ready")

    def respond() -> None:
        time.sleep(0.5)
        server.send("type")

    thread = threading.Thread(target=respond)
    thread.start()
    run_command(tool, "PICKMSG", token)
    tool.receive("ended")
    thread.join()

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["count"] == 0
    assert data["asked"] == [["Selection", "Select beams"]]
