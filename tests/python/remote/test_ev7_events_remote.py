"""EV7: the event log of the app, polled from a script with ``App.events``. The app records nothing until the first call, numbers
what it records, and a script that holds the ``Next`` of the last answer is given exactly what came after it.
"""

from typing import Any

import pytest

from opencad2d.cad import App


def test_the_first_call_starts_the_log_and_a_line_typed_afterwards_is_read_in_order(app: Any) -> None:
    cad = App(app)
    drawing = cad.new()

    start = cad.events()
    cad.run_command(drawing, "LINE 0,0 100,0\n\n")
    seen = cad.events(start.Next)

    assert list(start.Events) == [] and start.Next == 0 and not start.Dropped
    assert [e.Kind for e in seen.Events] == ["commandWillStart", "objectAppended", "commandEnded"]
    assert [e.Sequence for e in seen.Events] == [1, 2, 3]
    assert seen.Events[0].Command == "LINE"
    assert seen.Events[1].Entity == "LINE" and seen.Events[1].Handle and seen.Events[1].Table is None
    assert seen.Events[1].Document == drawing.name
    assert all(e.Path == "" for e in seen.Events)  # a new drawing has no file yet
    assert seen.Next == 3 and not seen.Dropped
    assert list(cad.events(seen.Next).Events) == []


def test_kinds_and_max_cut_the_answer_and_next_reads_on(app: Any) -> None:
    cad = App(app)
    drawing = cad.new()
    cad.events()
    cad.run_command(drawing, "LINE 0,0 100,0\n\n")

    only = cad.events(0, 1000, ["objectAppended"])
    first = cad.events(0, 1)
    rest = cad.events(first.Next)

    assert [e.Kind for e in only.Events] == ["objectAppended"]
    assert only.Next == 3
    assert [e.Kind for e in first.Events] == ["commandWillStart"] and first.Next == 1
    assert [e.Kind for e in rest.Events] == ["objectAppended", "commandEnded"]


def test_a_bad_since_max_or_kind_raises_value_error(app: Any) -> None:
    cad = App(app)

    with pytest.raises(ValueError, match="since"):
        cad.events(-1)
    with pytest.raises(ValueError, match="1 to 1000"):
        cad.events(0, 0)
    with pytest.raises(ValueError, match="There is no event kind idle"):
        cad.events(0, 10, ["idle"])
