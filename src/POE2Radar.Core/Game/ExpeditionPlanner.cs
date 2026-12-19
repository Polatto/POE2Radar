
namespace POE2Radar.Core.Game;

using NVec2 = System.Numerics.Vector2;

/// <summary>
/// Grand Expedition route planner (v1). PURE LOGIC — no memory reads: given the detonator / placed-explosive chain,
/// the Verisium remnants (with their propagated runes), the unearth targets (ExpeditionMarker / ExpeditionRelic
/// positions) and the explosive budget, it plans where to put the remaining explosives.
///
/// <para>Model (validated live 2026-12-19, all distances in GRID units): each explosive must be within
/// <c>Range</c> of the previous one (the first one from the detonator); an explosion activates a remnant / unearths a
/// marker when it is within <c>Radius</c> of the explosive. Chain order = placement order.</para>
///
/// <para>Algorithm: (1) remnants/targets already inside a placed explosion are done; their propagated runes count as
/// used. (2) Order the pending remnants by minimising <c>explosives + TierWeight·Σ position·marginalTier</c>
/// (exhaustive for ≤7 remnants, else nearest-neighbour + swap/relocate local search) — i.e. shortest chain, but
/// high-tier propagating remnants (Fubgun tiers, a repeated rune counts 0) pulled earlier. (3) Walk the order: each
/// leg needs k = ⌈(d − cover)/Range⌉ explosives; every step samples candidate points around the evenly-spaced straight
/// line point that keep the rest of the leg reachable and picks the one unearthing the most not-yet-covered targets.
/// (4) Over budget → drop the lowest-value remnant and re-plan. (5) Leftover explosives greedily chase marker clusters.</para>
/// </summary>
public static class ExpeditionPlanner
{
    // ── rune tiers (Fubgun 1.0): Opulent SS; Power/Death/Bond S; Time/Oath/Rebirth A; other rare B; other normal C ──
    private static readonly HashSet<string> RareRunes = new(StringComparer.OrdinalIgnoreCase)
        { "Power", "Death", "Bond", "Time", "Oath", "Soul", "Life", "Sky", "Earth", "Ward", "Bait" };

    /// <summary>Tier score of a rune by name: SS=5, S=4, A=3, B=2 (other rare), C=1 (other normal), 0 = unknown.</summary>
    public static int RuneTier(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.StartsWith('#')) return 0;
        return name.ToLowerInvariant() switch
        {
            "opulent" => 5,
            "power" or "death" or "bond" => 4,
            "time" or "oath" or "rebirth" => 3,
            _ => RareRunes.Contains(name) ? 2 : 1,
        };
    }

    public static string TierLabel(int t) => t switch { 5 => "SS", 4 => "S", 3 => "A", 2 => "B", 1 => "C", _ => "?" };

    /// <summary>A pending remnant. <see cref="PropRunes"/> = catalog rune indices that propagate (-1 = unknown);
    /// <see cref="Value"/> = how much it is worth keeping when the budget is short (caller-defined, e.g. reward ex).</summary>
    public sealed record Remnant(uint Id, NVec2 Pos, IReadOnlyList<int> PropRunes, IReadOnlyList<int> PropTiers, double Value);

    /// <summary>An unearth target (marker weight 1, relic heavier).</summary>
    public readonly record struct Target(uint Id, NVec2 Pos, float Weight);

    public sealed record Input(
        NVec2 Detonator, IReadOnlyList<NVec2> Placed, IReadOnlyList<Remnant> Remnants, IReadOnlyList<Target> Targets,
        int Budget, float Range, float Radius, float TierWeight = 0.15f);

    /// <summary>One planned explosive (1-based <see cref="Number"/> within the plan) and what it newly covers.</summary>
    public sealed record Step(int Number, NVec2 Pos, IReadOnlyList<uint> Remnants, int Targets, float Weight);

    public sealed record Plan(
        IReadOnlyList<Step> Steps,
        IReadOnlyList<uint> Order,            // remnants in planned activation order (pending only)
        IReadOnlyList<uint> AlreadyCovered,   // remnants inside an already-placed explosion, placement order
        IReadOnlyList<uint> Dropped,          // remnants dropped for budget
        IReadOnlyList<(uint Id, int Rune)> DuplicateProps, // remnant propagating a rune that an earlier one already propagates
        int TargetsCovered, int TargetsTotal, int TargetsAlready, int Used, int Left, NVec2 Start)
    {
        public static readonly Plan Empty = new(Array.Empty<Step>(), Array.Empty<uint>(), Array.Empty<uint>(),
            Array.Empty<uint>(), Array.Empty<(uint, int)>(), 0, 0, 0, 0, 0, NVec2.Zero);
    }

    private const float CoverMargin = 0.85f;   // aim the covering explosive inside 85% of the radius (position noise)

    public static Plan Compute(Input inp)
    {
        var range = MathF.Max(10f, inp.Range);
        var radius = MathF.Max(5f, inp.Radius);
        var cover = radius * CoverMargin;

        // (1) what the already-placed chain covers
        var placed = inp.Placed;
        var start = placed.Count > 0 ? placed[^1] : inp.Detonator;
        var startExplodes = placed.Count > 0;
        var targetCovered = new bool[inp.Targets.Count];
        var already = 0;
        for (var t = 0; t < inp.Targets.Count; t++)
            foreach (var p in placed)
                if (NVec2.Distance(p, inp.Targets[t].Pos) <= radius) { targetCovered[t] = true; already++; break; }

        var alreadyRem = new List<(uint id, int idx)>();
        var pending = new List<Remnant>();
        foreach (var r in inp.Remnants)
        {
            var first = -1;
            for (var i = 0; i < placed.Count; i++) if (NVec2.Distance(placed[i], r.Pos) <= radius) { first = i; break; }
            if (first >= 0) alreadyRem.Add((r.Id, first)); else pending.Add(r);
        }
        alreadyRem.Sort((a, b) => a.idx != b.idx ? a.idx.CompareTo(b.idx) : a.id.CompareTo(b.id));
        var usedRunes = new HashSet<int>();
        var byId = inp.Remnants.ToDictionary(r => r.Id);
        foreach (var (id, _) in alreadyRem) foreach (var ru in byId[id].PropRunes) if (ru >= 0) usedRunes.Add(ru);

        // (2)+(3)+(4) order, build, drop until it fits the budget
        var dropped = new List<uint>();
        List<Remnant> order; BuildResult built;
        while (true)
        {
            order = OrderRemnants(pending, start, startExplodes, range, cover, inp.TierWeight, usedRunes);
            built = Build(order, start, startExplodes, range, radius, cover, inp.Targets, (bool[])targetCovered.Clone(), int.MaxValue);
            if (built.Steps.Count <= Math.Max(0, inp.Budget) || pending.Count == 0) break;
            // drop the lowest-value remnant (tie: farthest from the start), then re-plan
            var worst = pending.OrderBy(r => r.Value).ThenByDescending(r => NVec2.Distance(start, r.Pos)).ThenBy(r => r.Id).First();
            pending.Remove(worst); dropped.Add(worst.Id);
        }

        // (5) leftover explosives → greedy marker clusters
        var steps = built.Steps;
        var covered = built.Covered;
        var left = Math.Max(0, inp.Budget) - steps.Count;
        var cur = steps.Count > 0 ? steps[^1].Pos : start;
        while (left > 0)
        {
            NVec2 best = cur; float bestW = 0f;
            foreach (var c in Ring(cur, range))
            {
                var w = Score(c, radius, inp.Targets, covered);
                if (w > bestW + 1e-3f) { bestW = w; best = c; }
            }
            if (bestW < 1f) break;
            var (n, wsum) = Mark(best, radius, inp.Targets, covered);
            steps.Add(new Step(steps.Count + 1, best, Array.Empty<uint>(), n, wsum));
            cur = best; left--;
        }

        // duplicate propagation along the final chain (already-covered first, then the planned order)
        var dups = new List<(uint, int)>();
        var seen = new HashSet<int>();
        foreach (var (id, _) in alreadyRem) foreach (var ru in byId[id].PropRunes) if (ru >= 0 && !seen.Add(ru)) dups.Add((id, ru));
        foreach (var id in built.ActivationOrder) foreach (var ru in byId[id].PropRunes) if (ru >= 0 && !seen.Add(ru)) dups.Add((id, ru));

        var coveredCount = 0;
        for (var t = 0; t < covered.Length; t++) if (covered[t] && !targetCovered[t]) coveredCount++;
        return new Plan(steps, built.ActivationOrder, alreadyRem.Select(a => a.id).ToList(), dropped, dups,
            coveredCount, inp.Targets.Count, already, steps.Count, Math.Max(0, inp.Budget - steps.Count), start);
    }

    // ── ordering ───────────────────────────────────────────────────────────────────────────────────────
    private static int LegCount(NVec2 from, bool fromExplodes, NVec2 to, float range, float cover)
    {
        var d = NVec2.Distance(from, to);
        if (fromExplodes && d <= cover) return 0;
        return Math.Max(1, (int)MathF.Ceiling(MathF.Max(0f, d - cover) / range));
    }

    /// <summary>Approximate end point of a leg (where its covering explosive lands): on the straight line, `cover` short.</summary>
    private static NVec2 LegEnd(NVec2 from, NVec2 to, float cover, int k)
    {
        if (k == 0) return from;
        var d = NVec2.Distance(from, to);
        if (d <= cover || d < 1e-3f) return from;
        return from + (to - from) * ((d - cover) / d);
    }

    private static double OrderCost(IReadOnlyList<Remnant> o, NVec2 start, bool startExplodes, float range, float cover,
                                    float tierWeight, HashSet<int> usedRunes)
    {
        double cost = 0;
        var cur = start; var curExp = startExplodes;
        var used = new HashSet<int>(usedRunes);
        for (var i = 0; i < o.Count; i++)
        {
            var k = LegCount(cur, curExp, o[i].Pos, range, cover);
            cost += k;
            cur = LegEnd(cur, o[i].Pos, cover, k); curExp = curExp || k > 0;
            var tier = 0;
            for (var j = 0; j < o[i].PropRunes.Count; j++)
            {
                var ru = o[i].PropRunes[j];
                if (ru >= 0 && !used.Add(ru)) continue;      // repeated rune: no value
                tier += j < o[i].PropTiers.Count ? o[i].PropTiers[j] : 0;
            }
            cost += tierWeight * i * tier;
        }
        return cost;
    }

    private static List<Remnant> OrderRemnants(List<Remnant> rem, NVec2 start, bool startExplodes, float range, float cover,
                                               float tierWeight, HashSet<int> usedRunes)
    {
        var items = rem.OrderBy(r => r.Id).ToList();   // deterministic base order
        if (items.Count <= 1) return items;
        double Cost(List<Remnant> o) => OrderCost(o, start, startExplodes, range, cover, tierWeight, usedRunes);

        if (items.Count <= 7)
        {
            List<Remnant>? best = null; var bestC = double.MaxValue;
            foreach (var perm in Permutations(items))
            {
                var c = Cost(perm);
                if (c < bestC - 1e-9) { bestC = c; best = perm; }
            }
            return best ?? items;
        }

        // nearest neighbour from the start
        var nn = new List<Remnant>(); var left = new List<Remnant>(items); var cur = start;
        while (left.Count > 0)
        {
            var nx = left.OrderBy(r => NVec2.DistanceSquared(cur, r.Pos)).ThenBy(r => r.Id).First();
            nn.Add(nx); left.Remove(nx); cur = nx.Pos;
        }
        // local search: pair swaps + single relocations until no improvement
        var bestOrder = nn; var bc = Cost(nn);
        for (var iter = 0; iter < 200; iter++)
        {
            var improved = false;
            for (var i = 0; i < bestOrder.Count && !improved; i++)
                for (var j = 0; j < bestOrder.Count && !improved; j++)
                {
                    if (i == j) continue;
                    var sw = new List<Remnant>(bestOrder); (sw[i], sw[j]) = (sw[j], sw[i]);
                    var c = Cost(sw);
                    if (c < bc - 1e-9) { bestOrder = sw; bc = c; improved = true; continue; }
                    var mv = new List<Remnant>(bestOrder); var x = mv[i]; mv.RemoveAt(i); mv.Insert(j, x);
                    c = Cost(mv);
                    if (c < bc - 1e-9) { bestOrder = mv; bc = c; improved = true; }
                }
            if (!improved) break;
        }
        return bestOrder;
    }

    private static IEnumerable<List<Remnant>> Permutations(List<Remnant> items)
    {
        var n = items.Count; var idx = Enumerable.Range(0, n).ToArray(); var c = new int[n];
        yield return idx.Select(i => items[i]).ToList();
        var k = 0;
        while (k < n)
        {
            if (c[k] < k)
            {
                if (k % 2 == 0) (idx[0], idx[k]) = (idx[k], idx[0]); else (idx[c[k]], idx[k]) = (idx[k], idx[c[k]]);
                yield return idx.Select(i => items[i]).ToList();
                c[k]++; k = 0;
            }
            else { c[k] = 0; k++; }
        }
    }

    // ── building the explosive chain ───────────────────────────────────────────────────────────────────
    private sealed record BuildResult(List<Step> Steps, bool[] Covered, List<uint> ActivationOrder);

    private static BuildResult Build(List<Remnant> order, NVec2 start, bool startExplodes, float range, float radius, float cover,
                                     IReadOnlyList<Target> targets, bool[] covered, int cap)
    {
        var steps = new List<Step>();
        var remDone = new HashSet<uint>();
        var activation = new List<uint>();
        var cur = start; var curExp = startExplodes;
        foreach (var r in order)
        {
            if (remDone.Contains(r.Id)) continue;
            var k = LegCount(cur, curExp, r.Pos, range, cover);
            for (var i = 1; i <= k && steps.Count < cap; i++)
            {
                var remainAfter = k - i;
                var d = NVec2.Distance(cur, r.Pos);
                var s = MathF.Max(0f, d - cover) / (remainAfter + 1);
                var ideal = d < 1e-3f ? cur : cur + (r.Pos - cur) * (s / d);
                var maxToR = cover + remainAfter * range;
                NVec2 best = ideal; var bestW = Score(ideal, radius, targets, covered); var bestDr = NVec2.Distance(ideal, r.Pos);
                foreach (var c in Around(ideal, range))
                {
                    if (NVec2.Distance(c, cur) > range || NVec2.Distance(c, r.Pos) > maxToR) continue;
                    var w = Score(c, radius, targets, covered);
                    var dr = NVec2.Distance(c, r.Pos);
                    if (w > bestW + 1e-3f || (MathF.Abs(w - bestW) <= 1e-3f && dr < bestDr - 0.5f)) { best = c; bestW = w; bestDr = dr; }
                }
                var (n, wsum) = Mark(best, radius, targets, covered);
                var hit = new List<uint>();
                foreach (var o in order)
                    if (!remDone.Contains(o.Id) && NVec2.Distance(best, o.Pos) <= radius) { remDone.Add(o.Id); hit.Add(o.Id); activation.Add(o.Id); }
                steps.Add(new Step(steps.Count + 1, best, hit, n, wsum));
                cur = best; curExp = true;
                if (remDone.Contains(r.Id)) break;   // reached early through a detour
            }
            if (k == 0 && !remDone.Contains(r.Id)) { remDone.Add(r.Id); activation.Add(r.Id); }   // covered by the previous blast
        }
        return new BuildResult(steps, covered, activation);
    }

    private static float Score(NVec2 c, float radius, IReadOnlyList<Target> targets, bool[] covered)
    {
        var r2 = radius * radius; float w = 0f;
        for (var t = 0; t < targets.Count; t++)
            if (!covered[t] && NVec2.DistanceSquared(c, targets[t].Pos) <= r2) w += targets[t].Weight;
        return w;
    }

    private static (int n, float w) Mark(NVec2 c, float radius, IReadOnlyList<Target> targets, bool[] covered)
    {
        var r2 = radius * radius; var n = 0; float w = 0f;
        for (var t = 0; t < targets.Count; t++)
            if (!covered[t] && NVec2.DistanceSquared(c, targets[t].Pos) <= r2) { covered[t] = true; n++; w += targets[t].Weight; }
        return (n, w);
    }

    /// <summary>Candidate points around the ideal straight-line point: rings at up to half the range, 12 bearings.</summary>
    private static IEnumerable<NVec2> Around(NVec2 ideal, float range)
    {
        for (var ring = 1; ring <= 4; ring++)
        {
            var rr = range * 0.125f * ring;
            for (var a = 0; a < 12; a++)
            {
                var ang = a * MathF.PI / 6f + ring * 0.26f;
                yield return ideal + new NVec2(MathF.Cos(ang), MathF.Sin(ang)) * rr;
            }
        }
    }

    /// <summary>Candidate points for a free (leftover) explosive: rings around the previous one, up to the range.</summary>
    private static IEnumerable<NVec2> Ring(NVec2 from, float range)
    {
        foreach (var f in new[] { 0.35f, 0.6f, 0.8f, 0.98f })
            for (var a = 0; a < 16; a++)
            {
                var ang = a * MathF.PI / 8f + f;
                yield return from + new NVec2(MathF.Cos(ang), MathF.Sin(ang)) * (range * f);
            }
    }
}
