"""FP8: the reads of the Python API cost what they ask for. ``entities("CIRCLE")`` is answered by the app with the circles
alone (D1-12), and ``get_selection()`` of a tool reads the objects it selected in one call to the app, not two calls for
each (D1-11).

``get_selection`` is run here as a tool runs it: ``_tool.runtime`` stands in for the one the app begins, and the prompt
``Select objects`` is answered with the handles of the objects, as the app answers it; every call to the drawing is counted.
"""

from collections.abc import Iterator
from types import SimpleNamespace
from typing import Any

import pytest

from opencad2d.cad import _tool  # pyright: ignore[reportPrivateUsage]
from OpenCAD2D.Remote import CadRemoteException  # noqa: F401  (loads the assembly the stubs name)


@pytest.fixture
def cad_app(app: Any) -> Iterator[Any]:
    """The ``opencad2d.cad`` App over this test's connection."""
    from opencad2d.cad import App

    with App(app) as made:
        yield made


class _Counted:
    """Passes every call to the drawing of the app on and counts it by the name of the method."""

    def __init__(self, target: Any, calls: dict[str, int]) -> None:
        self._target = target
        self._calls = calls

    def __getattr__(self, name: str) -> Any:
        value = getattr(self._target, name)
        if not callable(value):
            return value

        def call(*arguments: Any) -> Any:
            self._calls[name] = self._calls.get(name, 0) + 1
            return value(*arguments)

        return call


def _five_lines_and_a_circle(cad_app: Any) -> Any:
    from GeometryHelper.Geometry import GeoPoint2

    drawing = cad_app.new()
    for y in range(5):
        drawing.add_line((0, 10 * y), (100, 10 * y))
    drawing.add_circle(GeoPoint2(50, 100), 7)
    drawing.commit()
    return drawing


def test_entities_of_a_dxf_type_come_from_the_app_as_those_objects_alone(
    cad_app: Any, monkeypatch: pytest.MonkeyPatch
) -> None:
    drawing = _five_lines_and_a_circle(cad_app)
    backend = drawing._backend  # pyright: ignore[reportPrivateUsage]
    arrived: list[int] = []
    pairs = backend._pairs  # pyright: ignore[reportPrivateUsage]

    def spy(entities: Any) -> Any:
        items = list(entities)
        arrived.append(len(items))
        return pairs(items)

    monkeypatch.setattr(backend, "_pairs", spy)

    found = drawing.entities("circle")

    assert [entity.dxf_type for entity in found] == ["CIRCLE"]
    assert arrived == [1]


def test_get_selection_reads_the_selected_objects_with_one_call_and_gives_them_in_the_order_selected(
    cad_app: Any, monkeypatch: pytest.MonkeyPatch
) -> None:
    from opencad2d import cad

    drawing = _five_lines_and_a_circle(cad_app)
    everything = drawing.entities()
    chosen = [everything[3], everything[0], everything[5], everything[1]]
    calls: dict[str, int] = {}
    backend = drawing._backend  # pyright: ignore[reportPrivateUsage]
    backend._document = _Counted(backend._document, calls)  # pyright: ignore[reportPrivateUsage]
    answer = SimpleNamespace(Handles=[entity.handle for entity in chosen])
    run = SimpleNamespace(
        app=SimpleNamespace(Documents=[SimpleNamespace(Id=0)]),
        document=0,
        run=object(),
        drawing_of=lambda document: drawing,
    )
    monkeypatch.setattr(_tool, "runtime", run)
    monkeypatch.setattr(_tool, "ask", lambda *arguments: answer)

    selected = cad.get_selection()

    assert [entity.handle for entity in selected] == [entity.handle for entity in chosen]
    assert [entity.dxf_type for entity in selected] == ["LINE", "LINE", "CIRCLE", "LINE"]
    assert calls.get("GetObject", 0) == 0
    assert calls.get("GetObjectsWithBlocks", 0) == 1


def test_get_selection_of_a_handle_the_drawing_has_no_object_of_says_so_as_entity_does(
    cad_app: Any, monkeypatch: pytest.MonkeyPatch
) -> None:
    from opencad2d import cad

    drawing = _five_lines_and_a_circle(cad_app)
    run = SimpleNamespace(
        app=SimpleNamespace(Documents=[SimpleNamespace(Id=0)]),
        document=0,
        run=object(),
        drawing_of=lambda document: drawing,
    )
    monkeypatch.setattr(_tool, "runtime", run)
    monkeypatch.setattr(_tool, "ask", lambda *arguments: SimpleNamespace(Handles=["FFFFF"]))

    with pytest.raises(KeyError, match="has no object 'FFFFF'"):
        cad.get_selection()
