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


def test_row2_round4_polyline_text_mtext_dimension_and_queue_survival_in_tool(
    start_tool: Started,
    tool_folder: Make,
    run_command: Run,
    drawing: Any,
    tmp_path: Path,
) -> None:
    """Round 4 Lead #1 in a Python tool: added LWPOLYLINE (.color), TEXT and MTEXT (style change), DIMENSION,
    and a line queued in the same batch (including survival after a carry ValueError)."""
    out = tmp_path / "row2_r4.json"
    source = f'''
import json
from GeometryHelper.Geometry import GeoPoint2, GeoPoint3
from opencad2d.cad import active_drawing, command

@command("ROW2R4TOOL")
def row2_r4_tool():
    d = active_drawing()
    d.text_styles.add("NOTE", font="romans.shx")
    d.commit()

    poly = d.add_polyline([(0.0, 0.0), (10.0, 0.0)], closed=False)
    txt = d.add_text("hi", (0.0, 20.0), 2.5)
    mt = d.add_mtext("hello", (0.0, 40.0), 2.5)
    dim = d.add_aligned_dim((0.0, 0.0), (10.0, 0.0), (5.0, 5.0))
    d.commit()

    poly.color = 3
    txt.net.TextStyleName = "NOTE"
    d.modify(txt)
    mt.net.TextStyleName = "NOTE"
    d.modify(mt)
    dim.color = 5
    dim.net.XLine2Point = GeoPoint3(20.0, 0.0, 0.0)
    d.modify(dim)
    batch_line = d.add_line((0.0, 60.0), (20.0, 60.0))
    batch_handles = d.commit()

    surviving = d.add_line((0.0, 100.0), (30.0, 100.0))
    txt.net.TextStyleName = "NO_SUCH_STYLE"
    d.modify(txt)
    try:
        d.commit()
        err = "no error"
    except Exception as exc:
        err = type(exc).__name__
    survived_handles = d.commit()

    with open({str(out)!r}, "w", encoding="utf-8") as fh:
        json.dump({{
            "poly_color": d.entity(poly.handle).color,
            "text_style": d.entity(txt.handle).net.TextStyleName,
            "mtext_style": d.entity(mt.handle).net.TextStyleName,
            "dim_color": d.entity(dim.handle).color,
            "dim_meas": d.entity(dim.handle).net.Measurement,
            "batch_ok": batch_handles == [batch_line.handle],
            "err": err,
            "survived_ok": survived_handles == [surviving.handle],
        }}, fh)
'''
    tool, _, token = start_tool(tool_folder("Row2R4Tool", source))
    tool.receive("ready")
    run_command(tool, "ROW2R4TOOL", token)
    tool.receive("ended", timeout=30.0)

    data = json.loads(out.read_text(encoding="utf-8"))
    assert data["poly_color"] == 3
    assert data["text_style"] == "NOTE"
    assert data["mtext_style"] == "NOTE"
    assert data["dim_color"] == 5
    assert data["dim_meas"] == pytest.approx(20.0)
    assert data["batch_ok"] is True
    assert data["err"] == "ValueError"
    assert data["survived_ok"] is True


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
