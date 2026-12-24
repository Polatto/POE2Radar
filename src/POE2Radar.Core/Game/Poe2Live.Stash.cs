namespace POE2Radar.Core.Game;

public sealed partial class Poe2Live
{
    /// <summary>One item in a stash or inventory slot. The rect is the slot's, in screen pixels.</summary>
    public readonly record struct StashItem(Rarity Rarity, string? Name, int Stack, float X, float Y, float W, float H);

    /// <summary>An open item window: "Stash", "Guild Stash" or "Inventory" (the title the game writes on it), its rect and what is in it now.</summary>
    public sealed record StashView(string Title, float X, float Y, float W, float H, IReadOnlyList<StashItem> Items);

    private static readonly string[] StashTitles = { "Stash", "Guild Stash", "Inventory" };
    private readonly Dictionary<nint, (Rarity Rarity, string? Name, nint StackComp)> _stashIdent = new();

    /// <summary>The stash and inventory windows on screen, with every visible item. They are found by the title the game puts on them
    /// (element "label_title"), never by a child index. Only the open tab counts: the pages of the others are hidden. World thread.</summary>
    public List<StashView> ReadStash(nint inGameState, float winW, float winH)
    {
        var views = new List<StashView>();
        var root = Ptr(inGameState + Poe2.InGameState.UiRoot);
        if (root == 0 || !ChildSpan(root, out var rf, out var rn)) return views;
        for (long i = 0; i < rn; i++)
        {
            var win = Ptr(rf + (nint)(i * 8));
            if (!UiVisible(win) || NamedChild(win, "label_title") is not (not 0 and var label)) continue;
            var title = ReadStdWString(label + Poe2.UiElement.Text).Trim();
            if (Array.IndexOf(StashTitles, title) < 0 || !TryUiElementRect(win, winW, winH, out var wx, out var wy, out var ww, out var wh)) continue;
            views.Add(new StashView(title, wx, wy, ww, wh, ItemsIn(win, winW, winH, wx, wy, ww, wh)));
        }
        if (views.Count == 0) _stashIdent.Clear();      // item addresses are reused: names live only while a window is open
        return views;
    }

    private List<StashItem> ItemsIn(nint window, float winW, float winH, float wx, float wy, float ww, float wh)
    {
        var items = new List<StashItem>(); var seen = new HashSet<nint>(); var queue = new Queue<nint>(); queue.Enqueue(window);
        while (queue.Count > 0 && seen.Count < 20000)
        {
            var el = queue.Dequeue();
            if (el == 0 || !seen.Add(el) || !UiVisible(el)) continue;
            if (ChildSpan(el, out var f, out var n)) for (long k = 0; k < n; k++) queue.Enqueue(Ptr(f + (nint)(k * 8)));
            var item = Ptr(el + Poe2.Ritual.TileSlotItem);
            if (item == 0) continue;
            if (!_stashIdent.TryGetValue(item, out var id))
            {
                if (ResolveComponent(item, "RenderItem") == 0) continue;
                var (rarity, _, _, name) = ReadIdentityFromItem(item);
                _stashIdent[item] = id = (rarity, name, ResolveComponent(item, "Stack"));
            }
            if (!TryUiElementRect(el, winW, winH, out var x, out var y, out var w, out var h)) continue;
            float cx = x + w * 0.5f, cy = y + h * 0.5f;
            if (cx < wx || cy < wy || cx > wx + ww || cy > wy + wh) continue;      // scrolled out of the window
            var stack = 0; if (id.StackComp != 0) _reader.TryReadStruct(id.StackComp + Poe2.StackComponent.Count, out stack);
            items.Add(new StashItem(id.Rarity, id.Name, Math.Max(1, stack), x, y, w, h));
        }
        return items;
    }
}
