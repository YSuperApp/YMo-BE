using YMo_BE.Helpers;

namespace YMo_BE.Dispatch;

/// <summary>Ranking for quote-bound customer bookings only; legacy dispatch order is unchanged.</summary>
public static class CustomerDispatchRanking
{
    public sealed record Candidate(PickupRoute Route, bool AutoAccept, int CompletedToday, decimal Rating);

    public static (DateTimeOffset Start, DateTimeOffset End) DayBounds(DateTimeOffset now) =>
        DriverTime.DayBounds(DriverTime.LocalDate(now));

    public static IReadOnlyList<PickupRoute> Order(IEnumerable<Candidate> candidates, int toleranceSeconds,
        Func<int, int>? nextRandom = null)
    {
        if (toleranceSeconds is < 0 or > 120) throw new ArgumentOutOfRangeException(nameof(toleranceSeconds));
        nextRandom ??= Random.Shared.Next;
        var ordered = candidates.Where(c => c.Route.Seconds >= 0 && c.Route.Meters >= 0 &&
            (!c.AutoAccept || (c.CompletedToday >= 0 && c.Rating is >= 0 and <= 5)))
            .OrderBy(c => c.Route.Seconds).ThenBy(c => c.Route.Meters).ThenBy(c => c.Route.DriverId).ToArray();
        // Anchor a non-overlapping ETA band at its nearest candidate. Retain the positions of
        // manual candidates in the existing queue; only reorder auto-accept slots in each band.
        for (var start = 0; start < ordered.Length;)
        {
            var end = start + 1;
            while (end < ordered.Length && (long)ordered[end].Route.Seconds - ordered[start].Route.Seconds <= toleranceSeconds) end++;
            var slots = Enumerable.Range(start, end - start).Where(i => ordered[i].AutoAccept).ToArray();
            var auto = slots.Select(i => ordered[i]).ToArray();
            // Shuffle before the stable semantic sort so only exact ties are randomized.
            for (var i = auto.Length - 1; i > 0; i--)
            {
                var j = nextRandom(i + 1);
                (auto[i], auto[j]) = (auto[j], auto[i]);
            }
            var ranked = auto.OrderBy(x => x.CompletedToday).ThenByDescending(x => x.Rating).ToArray();
            for (var i = 0; i < slots.Length; i++) ordered[slots[i]] = ranked[i];
            start = end;
        }
        return ordered.Select(c => c.Route).ToArray();
    }
}
