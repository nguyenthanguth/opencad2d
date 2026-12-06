"""Audit 26 LOW rows: #63, #64, #65, #66."""

from __future__ import annotations

import numpy as np
import pytest


def test_row63_is_normal_exit_rejects_float_zero_and_runtime_end_keeps_run_on_error() -> None:
    from opencad2d.cad import _tool
    from opencad2d.tool import _is_normal_exit  # type: ignore[attr-defined]

    assert _is_normal_exit(SystemExit())
    assert _is_normal_exit(SystemExit(None))
    assert _is_normal_exit(SystemExit(0))
    assert not _is_normal_exit(SystemExit(0.0))
    assert not _is_normal_exit(SystemExit(1))
    assert not _is_normal_exit(SystemExit("err"))

    class FakeRun:
        def End(self) -> None:
            raise KeyboardInterrupt

    rt = _tool.Runtime(None)
    fake = FakeRun()
    rt.run = fake
    with pytest.raises(KeyboardInterrupt):
        rt.end()
    # self.run must still reference fake so _finish() can call run.Fail(...)
    assert rt.run is fake


def test_row64_to_doubles_rejects_0d_scalar_and_variable_overflow_raises_value_error() -> None:
    from opencad2d import arrays
    from opencad2d.cad._drawing import variable_value
    from opencad2d.cad import _tool

    with pytest.raises(ValueError):
        arrays.to_doubles(np.array(3.0))

    with pytest.raises(ValueError):
        variable_value("LUNITS", 10**20)
    with pytest.raises(ValueError):
        variable_value("INSBASE", (10**400, 0.0, 0.0))

    with pytest.raises(ValueError):
        _tool.put_setting("count", 10**20)


def test_row65_layout_validates_path_and_existence_before_commit() -> None:
    from opencad2d.cad import new_file
    from opencad2d.cad._drawing import Layout

    d = new_file()
    d.add_line((0, 0), (10, 0))

    sheet = d.layouts["Layout1"]
    with pytest.raises(TypeError):
        sheet.plot_pdf(123)  # type: ignore[arg-type]
    assert len(d.entities()) == 0

    missing = Layout(d, "NoSuchLayout")
    with pytest.raises(KeyError):
        missing.paper = "A4"
    assert len(d.entities()) == 0

    with pytest.raises(KeyError):
        missing.add_viewport((10, 10, 100, 100), "1:10")
    assert len(d.entities()) == 0


def test_row66_get_string_spaces_false_truncates_at_first_whitespace(monkeypatch: pytest.MonkeyPatch) -> None:
    from opencad2d import cad
    from opencad2d.cad import _tool

    class FakeKind:
        def ToString(self) -> str:
            return "Text"

    def make_answer(text: str) -> object:
        class FakeAnswer:
            Kind = FakeKind()
            Text = text

        return FakeAnswer()

    monkeypatch.setattr(_tool, "in_tool", lambda: True)

    monkeypatch.setattr(_tool, "ask", lambda *args: make_answer("   "))
    assert cad.get_string("Tag", spaces=False) == ""
    assert cad.get_string("Tag", spaces=True) == "   "

    monkeypatch.setattr(_tool, "ask", lambda *args: make_answer("  abc"))
    assert cad.get_string("Tag", spaces=False) == ""

    monkeypatch.setattr(_tool, "ask", lambda *args: make_answer("one two"))
    assert cad.get_string("Tag", spaces=False) == "one"
