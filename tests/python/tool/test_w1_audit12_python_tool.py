"""Regression tests for audit12 findings in ``src/python`` over the Tool backend."""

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


def test_row2_and_row25_and_row26_tool_backend(
    server: Any,
    start_tool: Started,
    tool_folder: Make,
    run_command: Run,
    drawing: Any,
    tmp_path: Path,
) -> None:
    """Rows #2, #25, #26 in a Python tool:
    - Row #2: entity returned by add_line can have color changed and be moved after commit().
    - Row #25: cmd() with no arguments raises ValueError (not IndexError).
    - Row #26: active_drawing().pick_objects(message) forwards the custom message to run.Ask.
    """
    out = tmp_path / "tool_result.json"
    asking = tmp_path / "asking.flag"
    source = f'''
import json
from pathlib import Path
import opencad2d.cad as cad
from opencad2d.cad import _tool, active_drawing, command

@command("AUDIT12")
def audit12():
    d = active_drawing()
    # Row #2
    ln = d.add_line((0.0, 0.0), (100.0, 0.0))
    d.commit()
    ln.color = 1
    d.commit()
    moved = d.move([ln], (10.0, 5.0))
    moved_start = [moved[0].net.StartPoint.X, moved[0].net.StartPoint.Y]
    reloaded_color = d.entity(ln.handle).color

    # Row #25: cmd() with no args -> ValueError
    try:
        cad.cmd()
        cmd_err = "no error"
    except Exception as exc:
        cmd_err = type(exc).__name__

    # Row #26: pick_objects forwards custom message
    seen_messages = []
    real_ask = _tool.ask
    def spy_ask(name, kind, message, base, keywords, default):
        seen_messages.append((kind, message))
        Path({str(asking)!r}).write_text("ready", encoding="utf-8")
        return real_ask(name, kind, message, base, keywords, default)
    _tool.ask = spy_ask
    try:
        picked = d.pick_objects("Select beams")
    finally:
        _tool.ask = real_ask

    with open({str(out)!r}, "w", encoding="utf-8") as fh:
        json.dump({{
            "color": reloaded_color,
            "moved_start": moved_start,
            "cmd_err": cmd_err,
            "seen_messages": seen_messages,
            "picked_count": len(picked),
        }}, fh)
'''
    tool, _, token = start_tool(tool_folder("Audit12Tool", source))
    tool.receive("ready")

    # Wait until the tool is right about to call real_ask, then press Enter to finish pick_objects.
    def answer_selection() -> None:
        deadline = time.monotonic() + 20.0
        while not asking.exists() and time.monotonic() < deadline:
            time.sleep(0.05)
        time.sleep(0.3)
        server.send("type")

    answering = threading.Thread(target=answer_selection, daemon=True)
    answering.start()
    run_command(tool, "AUDIT12", token)
    tool.receive("ended", timeout=30.0)
    answering.join(timeout=5.0)

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["color"] == 1
    assert data["moved_start"] == [10.0, 5.0]
    assert data["cmd_err"] == "ValueError"
    assert data["seen_messages"] == [["Selection", "Select beams"]]
    assert data["picked_count"] == 0
