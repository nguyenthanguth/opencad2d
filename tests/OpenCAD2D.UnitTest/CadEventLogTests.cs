using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace OpenCAD2D.UnitTest
{
    /// <summary>
    /// The ring of recent events an app keeps for the programs that poll it (EV-7): numbered from 1, the newest <c>capacity</c>
    /// kept, a reader that holds the number of the last event it saw given exactly the ones after it, and told where the ring went
    /// round.
    /// </summary>
    public sealed class CadEventLogTests
    {
        private static CadLoggedEvent Event(string kind = "commandEnded", string command = "LINE") =>
            new CadLoggedEvent
            {
                Kind = kind,
                Document = "A-101.dwg",
                Command = command,
            };

        private static CadEventLog Filled(int capacity, int count)
        {
            var log = new CadEventLog(capacity);

            for (int i = 1; i <= count; i++)
            {
                log.Add(Event(command: "C" + i));
            }

            return log;
        }

        private static string[] Commands(IEnumerable<CadLoggedEvent> events) => events.Select(e => e.Command).ToArray();

        [Fact]
        public void A_new_log_is_empty_and_its_first_event_is_number_1()
        {
            var log = new CadEventLog(5);

            IReadOnlyList<CadLoggedEvent> none = log.Read(0, 10, null, out bool dropped, out long next);

            Assert.Empty(none);
            Assert.False(dropped);
            Assert.Equal(0, next);
            Assert.Equal(1, log.Add(Event()));
            Assert.Equal(2, log.Add(Event()));
            Assert.Equal(2, log.Last);
        }

        [Fact]
        public void Events_come_back_oldest_first_with_the_time_and_number_the_log_gave_them()
        {
            CadEventLog log = Filled(10, 3);

            IReadOnlyList<CadLoggedEvent> events = log.Read(0, 10, null, out bool dropped, out long next);

            Assert.Equal(new[] { "C1", "C2", "C3" }, Commands(events));
            Assert.Equal(new long[] { 1, 2, 3 }, events.Select(e => e.Sequence).ToArray());
            Assert.All(events, e => Assert.Equal(DateTimeKind.Utc, e.Time.Kind));
            Assert.False(dropped);
            Assert.Equal(3, next);
        }

        [Fact]
        public void Since_in_the_middle_gives_the_events_after_it_and_nothing_twice()
        {
            CadEventLog log = Filled(10, 6);

            IReadOnlyList<CadLoggedEvent> events = log.Read(4, 10, null, out bool dropped, out long next);
            IReadOnlyList<CadLoggedEvent> again = log.Read(next, 10, null, out bool droppedAgain, out long nextAgain);

            Assert.Equal(new[] { "C5", "C6" }, Commands(events));
            Assert.False(dropped);
            Assert.Equal(6, next);
            Assert.Empty(again);
            Assert.False(droppedAgain);
            Assert.Equal(6, nextAgain);
        }

        [Fact]
        public void Max_cuts_the_answer_and_next_is_the_last_event_given_so_the_rest_is_read_on()
        {
            CadEventLog log = Filled(10, 7);

            IReadOnlyList<CadLoggedEvent> first = log.Read(0, 3, null, out _, out long next);
            IReadOnlyList<CadLoggedEvent> second = log.Read(next, 3, null, out _, out long nextAgain);
            IReadOnlyList<CadLoggedEvent> third = log.Read(nextAgain, 3, null, out _, out long last);

            Assert.Equal(new[] { "C1", "C2", "C3" }, Commands(first));
            Assert.Equal(3, next);
            Assert.Equal(new[] { "C4", "C5", "C6" }, Commands(second));
            Assert.Equal(6, nextAgain);
            Assert.Equal(new[] { "C7" }, Commands(third));
            Assert.Equal(7, last);
        }

        [Fact]
        public void When_the_ring_goes_round_the_oldest_are_dropped_and_a_reader_who_missed_them_is_told()
        {
            CadEventLog log = Filled(5, 8);

            IReadOnlyList<CadLoggedEvent> all = log.Read(0, 10, null, out bool droppedAll, out long next);
            IReadOnlyList<CadLoggedEvent> late = log.Read(2, 10, null, out bool droppedLate, out _);

            Assert.Equal(new[] { "C4", "C5", "C6", "C7", "C8" }, Commands(all));
            Assert.True(droppedAll);
            Assert.Equal(8, next);
            Assert.Equal(Commands(all), Commands(late));
            Assert.True(droppedLate);
        }

        [Fact]
        public void A_reader_who_is_just_behind_the_oldest_kept_event_has_lost_nothing()
        {
            CadEventLog log = Filled(5, 8);

            IReadOnlyList<CadLoggedEvent> events = log.Read(3, 10, null, out bool dropped, out _);

            Assert.Equal(new[] { "C4", "C5", "C6", "C7", "C8" }, Commands(events));
            Assert.False(dropped);
        }

        [Fact]
        public void A_log_that_has_gone_round_many_times_keeps_exactly_the_newest_capacity()
        {
            CadEventLog log = Filled(4, 1003);

            IReadOnlyList<CadLoggedEvent> events = log.Read(1000, 10, null, out bool dropped, out long next);

            Assert.Equal(new[] { "C1001", "C1002", "C1003" }, Commands(events));
            Assert.False(dropped);
            Assert.Equal(1003, next);
            Assert.Equal(4, log.Read(0, 10, null, out bool droppedAll, out _).Count);
            Assert.True(droppedAll);
        }

        [Fact]
        public void A_reader_ahead_of_the_log_is_told_it_was_started_again_and_given_what_there_is()
        {
            CadEventLog log = Filled(5, 3);

            IReadOnlyList<CadLoggedEvent> events = log.Read(500, 10, null, out bool dropped, out long next);

            Assert.Equal(new[] { "C1", "C2", "C3" }, Commands(events));
            Assert.True(dropped);
            Assert.Equal(3, next);
        }

        [Fact]
        public void Kinds_pass_over_the_others_and_next_counts_them_as_seen()
        {
            var log = new CadEventLog(10);
            log.Add(Event("commandWillStart", "LINE"));
            log.Add(Event("objectAppended", "A"));
            log.Add(Event("commandEnded", "LINE"));
            log.Add(Event("objectAppended", "B"));
            log.Add(Event("commandWillStart", "ERASE"));
            var kinds = new HashSet<string> { "objectAppended" };

            IReadOnlyList<CadLoggedEvent> events = log.Read(0, 10, kinds, out _, out long next);
            IReadOnlyList<CadLoggedEvent> cut = log.Read(0, 1, kinds, out _, out long nextOfCut);

            Assert.Equal(new[] { "A", "B" }, Commands(events));
            Assert.Equal(5, next);
            Assert.Equal(new[] { "A" }, Commands(cut));
            Assert.Equal(2, nextOfCut);
        }

        [Fact]
        public void A_capacity_below_one_and_a_since_or_max_out_of_range_are_refused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new CadEventLog(0));
            CadEventLog log = Filled(3, 1);
            Assert.Throws<ArgumentOutOfRangeException>(() => log.Read(-1, 1, null, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => log.Read(0, 0, null, out _, out _));
        }

        [Fact]
        public void The_apps_log_keeps_ten_thousand_events()
        {
            var log = new CadEventLog();

            for (int i = 0; i < CadEventLog.DefaultCapacity + 5; i++)
            {
                log.Add(Event());
            }

            Assert.Equal(10000, CadEventLog.DefaultCapacity);
            Assert.Equal(CadEventLog.DefaultCapacity, log.Capacity);
            IReadOnlyList<CadLoggedEvent> kept = log.Read(0, int.MaxValue, null, out bool dropped, out _);
            Assert.Equal(CadEventLog.DefaultCapacity, kept.Count);
            Assert.Equal(6, kept[0].Sequence);
            Assert.True(dropped);
        }

        private sealed class Polled
        {
            public readonly List<long> Seen = new List<long>();
            public readonly List<string> Faults = new List<string>();
            public int Drops;
            public long Last;
        }

        // Writers add events of two kinds while a poller reads in pages of the given size, holding the next of each answer. Every page
        // is checked as it comes: after the number asked from, in order, of the kinds asked for, and with no gap unless dropped is true.
        private static async Task<Polled> PollWhileWriting(
            int capacity,
            int writers,
            int each,
            int page,
            ISet<string> kinds
        )
        {
            var log = new CadEventLog(capacity);
            var polled = new Polled();
            using (var done = new CancellationTokenSource())
            {
                Task poller = Task.Run(() =>
                {
                    long since = 0;

                    while (true)
                    {
                        bool finished = done.IsCancellationRequested;
                        IReadOnlyList<CadLoggedEvent> events = log.Read(
                            since,
                            page,
                            kinds,
                            out bool dropped,
                            out long next
                        );
                        long previous = since;
                        polled.Drops += dropped ? 1 : 0;

                        for (int i = 0; i < events.Count; i++)
                        {
                            CadLoggedEvent e = events[i];

                            if (e.Sequence <= previous)
                            {
                                polled.Faults.Add("event " + e.Sequence + " is not after " + previous);
                            }

                            if (kinds != null && !kinds.Contains(e.Kind))
                            {
                                polled.Faults.Add("event " + e.Sequence + " is of the kind " + e.Kind);
                            }

                            if (kinds == null && (!dropped || i > 0) && e.Sequence != previous + 1)
                            {
                                polled.Faults.Add(
                                    "gap from " + previous + " to " + e.Sequence + " with dropped " + dropped
                                );
                            }

                            polled.Seen.Add(e.Sequence);
                            previous = e.Sequence;
                        }

                        if (next < since && !dropped)
                        {
                            polled.Faults.Add("next went back from " + since + " to " + next);
                        }

                        since = next;

                        if (finished && events.Count == 0 && since == log.Last)
                        {
                            break;
                        }
                    }
                });
                Task[] tasks = Enumerable
                    .Range(0, writers)
                    .Select(_ =>
                        Task.Run(() =>
                        {
                            for (int i = 0; i < each; i++)
                            {
                                log.Add(Event(i % 3 == 0 ? "objectAppended" : "commandEnded"));
                            }
                        })
                    )
                    .ToArray();
                await Task.WhenAll(tasks);
                done.Cancel();
                await poller;
            }

            polled.Last = log.Last;
            return polled;
        }

        [Fact]
        public async Task A_poller_on_a_small_ring_sees_events_in_order_and_a_gap_only_where_dropped_is_true()
        {
            Polled polled = await PollWhileWriting(64, 4, 5000, 16, null);

            Assert.Equal(20000, polled.Last);
            Assert.Empty(polled.Faults);
            Assert.Equal(polled.Seen.OrderBy(n => n).ToArray(), polled.Seen.ToArray());
            Assert.Equal(polled.Seen.Count, polled.Seen.Distinct().Count());
            Assert.Equal(polled.Last, polled.Seen.Last());
        }

        [Fact]
        public async Task A_poller_on_a_ring_that_never_goes_round_is_never_told_dropped_and_misses_nothing()
        {
            Polled polled = await PollWhileWriting(20000, 4, 5000, 16, null);

            Assert.Empty(polled.Faults);
            Assert.Equal(0, polled.Drops);
            Assert.Equal(Enumerable.Range(1, 20000).Select(n => (long)n).ToArray(), polled.Seen.ToArray());
        }

        [Fact]
        public async Task A_poller_that_asks_for_one_event_at_a_time_reads_them_all_once()
        {
            Polled polled = await PollWhileWriting(10000, 3, 2000, 1, null);

            Assert.Empty(polled.Faults);
            Assert.Equal(0, polled.Drops);
            Assert.Equal(Enumerable.Range(1, 6000).Select(n => (long)n).ToArray(), polled.Seen.ToArray());
        }

        [Fact]
        public async Task A_poller_that_asks_for_a_kind_reads_every_event_of_it_once_whatever_the_page()
        {
            var kinds = new HashSet<string> { "objectAppended" };

            Polled one = await PollWhileWriting(10000, 3, 2000, 1, kinds);
            Polled many = await PollWhileWriting(10000, 3, 2000, 40, kinds);

            Assert.Empty(one.Faults);
            Assert.Empty(many.Faults);
            Assert.Equal(3 * 667, one.Seen.Count);
            Assert.Equal(one.Seen.Count, one.Seen.Distinct().Count());
            Assert.Equal(3 * 667, many.Seen.Count);
            Assert.Equal(many.Seen.Count, many.Seen.Distinct().Count());
        }
    }
}
