"""Regression tests for audit12 findings in ``src/python`` over the Tool backend."""

from __future__ import annotations

import json
import time
from collections.abc import Callable
from pathlib import Path
from typing import Any

import pytest
from tool_process import ToolProcess

Started = Callable[..., tuple[ToolProcess, str, str]]
Make = Callable[[str, str], Path]
Run = Callable[[ToolProcess, str, str], int]


def _wait_stderr(tool: ToolProcess, marker: str, timeout: float = 30.0) -> None:
    """Waits until ``marker`` appears on the tool's stderr."""
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if marker in tool.stderr:
            return
        time.sleep(0.05)
    pytest.fail(f"The tool never reached {marker!r} within {timeout} s. stderr: {tool.stderr}")


def _typed_until(tool: ToolProcess, server: Any, text: str, marker: str, timeout: float = 30.0) -> None:
    """Types ``text`` on the drawing's command line until ``marker`` appears on the tool's stderr."""
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        server.send("type " + text)
        settled = time.monotonic() + 0.5
        while time.monotonic() < settled:
            if marker in tool.stderr:
                return
            time.sleep(0.05)
    pytest.fail(f"The tool never reached {marker!r} within {timeout} s. stderr: {tool.stderr}")


def test_row2_added_entity_can_be_modified_and_moved_in_tool(
    start_tool: Started,
    tool_folder: Make,
    run_command: Run,
    drawing: Any,
    tmp_path: Path,
) -> None:
    """Row #2 in a Python tool: entity returned by add_line can have color changed and be moved after commit()."""
    out = tmp_path / "row2.json"
    source = f'''
import json
from opencad2d.cad import active_drawing, command

@command("ROW2TOOL")
def row2_tool():
    d = active_drawing()
    ln = d.add_line((0.0, 0.0), (100.0, 0.0))
    d.commit()
    ln.color = 1
    d.commit()
    moved = d.move([ln], (10.0, 5.0))
    with open({str(out)!r}, "w", encoding="utf-8") as fh:
        json.dump({{
            "color": d.entity(ln.handle).color,
            "moved_start": [moved[0].net.StartPoint.X, moved[0].net.StartPoint.Y],
        }}, fh)
'''
    tool, _, token = start_tool(tool_folder("Row2Tool", source))
    tool.receive("ready")
    run_command(tool, "ROW2TOOL", token)
    tool.receive("ended", timeout=30.0)

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["color"] == 1
    assert data["moved_start"] == [10.0, 5.0]


def test_row25_cmd_with_no_arguments_raises_value_error_in_tool(
    start_tool: Started,
    tool_folder: Make,
    run_command: Run,
    drawing: Any,
    tmp_path: Path,
) -> None:
    """Row #25 in a Python tool: cmd() with no arguments raises ValueError (not IndexError)."""
    out = tmp_path / "row25.json"
    source = f'''
import json
import opencad2d.cad as cad
from opencad2d.cad import command

@command("ROW25TOOL")
def row25_tool():
    try:
        cad.cmd()
        err = "no error"
    except Exception as exc:
        err = type(exc).__name__
    with open({str(out)!r}, "w", encoding="utf-8") as fh:
        json.dump({{"cmd_err": err}}, fh)
'''
    tool, _, token = start_tool(tool_folder("Row25Tool", source))
    tool.receive("ready")
    run_command(tool, "ROW25TOOL", token)
    tool.receive("ended", timeout=30.0)

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["cmd_err"] == "ValueError"


def test_row26_pick_objects_forwards_custom_message_in_tool(
    server: Any,
    start_tool: Started,
    tool_folder: Make,
    run_command: Run,
    drawing: Any,
    tmp_path: Path,
) -> None:
    """Row #26 in a Python tool: active_drawing().pick_objects(message) forwards the custom message to run.Ask."""
    out = tmp_path / "row26.json"
    done = tmp_path / "done.flag"
    source = f'''
import json
import sys
import time
from pathlib import Path
from opencad2d.cad import _tool, active_drawing, command

@command("ROW26TOOL")
def row26_tool():
    d = active_drawing()
    seen_messages = []
    real_ask = _tool.ask
    def spy_ask(name, kind, message, base, keywords, default):
        seen_messages.append((kind, message))
        print("asking", file=sys.stderr, flush=True)
        return real_ask(name, kind, message, base, keywords, default)
    _tool.ask = spy_ask
    try:
        picked = d.pick_objects("Select beams")
    finally:
        _tool.ask = real_ask
    print("picked", file=sys.stderr, flush=True)
    # Stay inside the run until the test stops polling Enter so a stray Enter can never repeat ROW26TOOL.
    deadline = time.monotonic() + 10.0
    flag = Path({str(done)!r})
    while not flag.exists() and time.monotonic() < deadline:
        time.sleep(0.05)
    with open({str(out)!r}, "w", encoding="utf-8") as fh:
        json.dump({{"seen_messages": seen_messages, "picked_count": len(picked)}}, fh)
'''
    tool, _, token = start_tool(tool_folder("Row26Tool", source))
    tool.receive("ready")

    run_command(tool, "ROW26TOOL", token)
    _wait_stderr(tool, "asking")
    _typed_until(tool, server, "", "picked")
    done.write_text("go", encoding="utf-8")
    tool.receive("ended", timeout=30.0)

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["seen_messages"] == [["Selection", "Select beams"]]
    assert data["picked_count"] == 0
