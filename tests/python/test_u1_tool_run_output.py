"""R14: what a command printed without ending the line is ended with its run, whatever way the run ends, and never starts the
next command's first line. A fake app stands in for the channel of the tools: the runs only record what they are told."""

import sys
from typing import Any

import pytest

import opencad2d  # noqa: F401  (boots .NET and loads the assemblies)
from opencad2d import tool
from opencad2d.cad import _tool  # pyright: ignore[reportPrivateUsage]


class FakeRun:
    """The run of the channel: the lines written to it, whether it ended well, and what it was failed with."""

    def __init__(self, refuses_writes: bool = False) -> None:
        self.lines: list[str] = []
        self.failed: list[str] = []
        self.ended = False
        self._refuses = refuses_writes

    def Write(self, line: str) -> None:
        if self._refuses:
            raise RuntimeError("the app ended the run")
        self.lines.append(line)

    def End(self) -> None:
        self.ended = True

    def Fail(self, text: str) -> None:
        self.failed.append(text)


class FakeApp:
    """Hands out the runs in order."""

    def __init__(self, *runs: FakeRun) -> None:
        self._runs = list(runs)

    def JoinRun(self, run_id: int) -> FakeRun:
        return self._runs.pop(0)


def _tool_stdout(monkeypatch: pytest.MonkeyPatch, *runs: FakeRun) -> Any:
    runtime = _tool.Runtime(FakeApp(*runs))
    monkeypatch.setattr(_tool, "runtime", runtime)
    monkeypatch.setattr(sys, "stdout", _tool.RunOutput(sys.__stdout__))
    return runtime


def test_text_left_on_a_line_by_a_command_that_failed_goes_to_its_run_and_not_to_the_next_commands_first_line(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    first, second = FakeRun(), FakeRun()
    runtime = _tool_stdout(monkeypatch, first, second)
    runtime.begin(1, 1)
    print("abc", end="")
    tool._finish(runtime, "A: boom", False)  # pyright: ignore[reportPrivateUsage]

    runtime.begin(2, 1)
    print("hello")

    assert first.lines == ["abc"]
    assert first.failed == ["A: boom"]
    assert second.lines == ["hello"]


def test_text_left_on_a_line_by_a_command_the_app_ended_is_dropped_and_not_given_to_the_next_command(
    monkeypatch: pytest.MonkeyPatch,
) -> None:
    first, second = FakeRun(refuses_writes=True), FakeRun()
    runtime = _tool_stdout(monkeypatch, first, second)
    runtime.begin(1, 1)
    print("abc", end="")
    tool._finish(runtime, None, True)  # pyright: ignore[reportPrivateUsage]

    runtime.begin(2, 1)
    print("hello")

    assert second.lines == ["hello"]


class _FakeControl:
    """Records control messages sent by ``tool._execute``."""

    def __init__(self) -> None:
        self.sent: list[dict[str, Any]] = []

    def send(self, message: dict[str, Any]) -> None:
        self.sent.append(message)


class _FakeInterrupt:
    """No-op interrupt tracker for ``tool._execute`` unit tests."""

    def enter(self, _run_id: int) -> bool:
        return False

    def leave(self) -> None:
        pass


@pytest.mark.parametrize(
    "stop",
    [
        lambda: sys.exit(0),
        lambda: sys.exit(),
        lambda: exit(),
        lambda: quit(),
    ],
    ids=["sys_exit_0", "sys_exit_none", "exit", "quit"],
)
def test_a_command_ending_with_zero_or_none_system_exit_ends_normally_without_failing(
    monkeypatch: pytest.MonkeyPatch, stop: Any
) -> None:
    run = FakeRun()
    runtime = _tool_stdout(monkeypatch, run)
    runtime.commands.append(_tool.Command("NORMAL", None, None, stop, False))
    control = _FakeControl()

    tool._execute(  # pyright: ignore[reportPrivateUsage]
        runtime,
        _FakeInterrupt(),  # type: ignore[arg-type]
        control,  # type: ignore[arg-type]
        {"run": 7, "document": 1, "command": "NORMAL"},
        None,
    )

    assert run.ended is True
    assert run.failed == []
    assert runtime.run is None
    assert control.sent == [{"op": "ended", "run": 7}]


def test_a_command_ending_with_nonzero_system_exit_fails_its_run(monkeypatch: pytest.MonkeyPatch) -> None:
    run = FakeRun()
    runtime = _tool_stdout(monkeypatch, run)
    runtime.commands.append(_tool.Command("NONZERO", None, None, lambda: sys.exit(1), False))
    control = _FakeControl()

    tool._execute(  # pyright: ignore[reportPrivateUsage]
        runtime,
        _FakeInterrupt(),  # type: ignore[arg-type]
        control,  # type: ignore[arg-type]
        {"run": 8, "document": 1, "command": "NONZERO"},
        None,
    )

    assert run.ended is False
    assert len(run.failed) == 1
    assert "SystemExit: 1" in run.failed[0]
    assert control.sent == [{"op": "ended", "run": 8}]
