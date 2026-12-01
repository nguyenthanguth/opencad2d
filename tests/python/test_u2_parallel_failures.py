"""R14: an item of ``run_many`` that cannot give its value back, or leaves with ``SystemExit``, is that item's error in every mode
(a pool, the caller's own process, a run with a timeout) and the other items go on."""

import pytest

import opencad2d  # noqa: F401  (boots .NET and loads the assemblies)
from opencad2d.parallel import run_many

import parallel_scenarios as work


@pytest.mark.parametrize("timeout", [None, 60.0])
def test_a_value_the_parent_cannot_rebuild_is_that_items_error_and_the_others_go_on(timeout: float | None) -> None:
    outcomes = run_many(work.stubborn, [0, 1, 2], workers=2, timeout=timeout)

    assert [o.ok for o in outcomes] == [True, False, True]
    assert [o.value for o in outcomes if o.ok] == [0, 2]
    assert outcomes[1].error is not None and "cannot be rebuilt" in outcomes[1].error


@pytest.mark.parametrize(("workers", "timeout"), [(2, None), (1, None), (2, 60.0)])
def test_an_item_that_calls_sys_exit_is_that_items_error_in_every_mode_and_the_others_go_on(
    workers: int, timeout: float | None
) -> None:
    outcomes = run_many(work.leaves, [0, 1, 2], workers=workers, timeout=timeout)

    assert [o.ok for o in outcomes] == [True, False, True]
    assert [o.value for o in outcomes if o.ok] == [0, 2]
    assert outcomes[1].error is not None and "SystemExit" in outcomes[1].error


@pytest.mark.parametrize("timeout", [None, 60.0])
def test_a_value_the_parent_cannot_rebuild_keeps_the_seconds_it_took_in_every_mode(timeout: float | None) -> None:
    outcomes = run_many(work.stubborn_after_a_sleep, [0, 1, 2], workers=2, timeout=timeout)

    assert outcomes[1].error is not None and "cannot be rebuilt" in outcomes[1].error
    # The item sleeps 0.2 s; Windows' clock ticks every 15.6 ms, so a sleep can measure a tick short (0.187 on CI).
    assert outcomes[1].seconds >= 0.15
