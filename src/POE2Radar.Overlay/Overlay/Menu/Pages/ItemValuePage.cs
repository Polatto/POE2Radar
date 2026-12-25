using POE2Radar.Overlay.Config;

namespace POE2Radar.Overlay.Menu;

/// <summary>ITEM VALUE: the control panel's Prices page — general pricing, ground loot, hover chip, reward screens,
/// monoliths and the currency-exchange panel. The price league is text (phase 2) and shown read-only.</summary>
internal sealed class ItemValuePage : MenuPage
{
    public override string Title => "Item Value";

    // Control panel groundItems.categories order: setting value → chip label.
    private static readonly string[] CatIds =
    {
        "Uniques", "Currency", "Runes", "SoulCores", "UncutGems", "Essences", "Fragments",
        "Tablets", "Delirium", "Idols", "Abyss", "Ritual", "Breach", "Expedition",
    };
    private static readonly string[] CatLabels =
    {
        "Uniques", "Currency", "Runes", "Soul Cores", "Uncut Gems", "Essences", "Fragments",
        "Tablets", "Delirium", "Idols", "Abyss", "Ritual", "Breach", "Expedition",
    };

    // PriceBook.Units (hotkey cycle order) → short chip labels; the long names are PriceBook.UnitName.
    private static readonly string[] UnitIds = { "Auto", "AutoChaos", "Exalted", "Chaos", "Divine" };
    private static readonly string[] UnitLabels = { "Ex + Div", "Chaos + Div", "Exalted", "Chaos", "Divine" };

    public override void Draw(MenuUi ui, IMenuHost host)
    {
        var s = host.Settings;
        var gi = s.GroundItems;
        var hp = s.HoverPrice;

        ui.SectionHeader("Prices (general)");
        var unitSel = Array.IndexOf(UnitIds, Pricing.PriceBook.NormalizeUnit(hp.PriceUnit));
        if (ui.Segmented("Price currency", "Every price on screen; two currencies turn to divine from 1 div (F11 cycles)", UnitLabels, unitSel, out var u) && u >= 0)
            EditHover(host, c => c.PriceUnit = UnitIds[u]);
        ui.InfoRow("League", "Blank = your character's league — edit in the control panel",
            string.IsNullOrWhiteSpace(gi.League) ? "auto" : gi.League, MenuTheme.AccentLight);
        if (ui.Slider("gi.minQty", "Mark as unsure below", "A price with fewer listings gets a \"?\"; 0 never warns", gi.MinQuantity, 0f, 50f, 1f, Int, out var mq))
            EditGround(host, c => c.MinQuantity = (int)MathF.Round(mq));

        ui.SectionHeader("Items on the ground");
        bool v;
        if (ui.Toggle("Ground loot values", "Value label on dropped items", gi.Enabled, out v)) EditGround(host, c => c.Enabled = v);
        if (ui.Toggle("Anchor values to loot tags", "Value chip on the game's own item label", gi.AnchorValuesToTags, out v)) EditGround(host, c => c.AnchorValuesToTags = v);
        if (ui.Toggle("Only with the mouse on the item", "Anything with a price shows it, whatever its value or type", gi.OnlyOnHover, out v)) EditGround(host, c => c.OnlyOnHover = v);
        ui.Hint("Types priced on the ground:");
        var cats = gi.Categories ?? new List<string>();
        var hit = ui.Chips(CatLabels, i => cats.Exists(c => string.Equals(c, CatIds[i], StringComparison.OrdinalIgnoreCase)));
        if (hit >= 0)
        {
            var id = CatIds[hit];
            // Copy-on-write: build a NEW list (the live one may be iterated by the world thread).
            var next = cats.Where(c => !string.Equals(c, id, StringComparison.OrdinalIgnoreCase)).ToList();
            if (next.Count == cats.Count) next.Add(id);
            EditGround(host, c => c.Categories = next);
        }
        if (ui.Slider("gi.unique", "Uniques from", "Hides uniques below this", (float)gi.UniqueMinEx, 0f, 100f, 1f, Ex, out var f))
            EditGround(host, c => c.UniqueMinEx = f);
        if (ui.Slider("gi.currency", "Currency from", "Hides currency below this", (float)gi.CurrencyMinEx, 0f, 50f, 0.5f, Ex, out f))
            EditGround(host, c => c.CurrencyMinEx = f);
        if (ui.Slider("gi.other", "Everything else from", "Runes, essences, fragments and others", (float)gi.OtherMinEx, 0f, 50f, 0.5f, Ex, out f))
            EditGround(host, c => c.OtherMinEx = f);
        if (ui.Slider("gi.highlight", "Highlight from", "Border/emphasis from this value", (float)gi.HighlightMinEx, 0f, 200f, 1f, Ex, out f))
            EditGround(host, c => c.HighlightMinEx = f);

        ui.SectionHeader("With the mouse on an item");
        if (ui.Toggle("Price on hover", "In the inventory, the stash, vendors and rewards", hp.Enabled, out v)) EditHover(host, c => c.Enabled = v);
        if (ui.Slider("hv.highlight", "Highlight the hover price from", "Stack value that highlights the chip", (float)hp.HighlightMinEx, 0f, 200f, 1f, Ex, out f))
            EditHover(host, c => c.HighlightMinEx = f);
        if (ui.Toggle("No repeat in the Ritual window", "Hides the hover price when the item already shows its own", hp.SuppressOnRitualTiles, out v))
            EditHover(host, c => c.SuppressOnRitualTiles = v);

        var pc = s.PriceCheck;
        var ms = s.MarketScout;
        ui.SectionHeader("Price check and market scout");
        Feature(ui, host, "priceCheck.enabled", "Price check", (pc.Hotkey > 0 ? "Point at an item and press " + FeatureToggles.VkName(pc.Hotkey) : "Point at an item and press its key") + ": the radar searches the trade site");
        Feature(ui, host, "regexMenu.enabled", "Regex menu in the game", "Lists your starred searches; picking one copies it");
        if (ui.Slider("pc.scale", "Size of the price and regex windows", null, (float)pc.Scale,
                (float)SettingsLimits.PriceScaleMin, (float)SettingsLimits.PriceScaleMax, 0.05f, v2 => v2.ToString("0.00", Inv) + "×", out f))
            EditPriceCheck(host, c => c.Scale = Math.Round(f, 2));
        Feature(ui, host, "marketScout.enabled", "Market scout", "Off, it stops asking the trade site; your searches stay");
        if (ui.Toggle("Scout box over the game", "What the scout is doing and what it found", ms.ShowBox, out v)) EditScout(host, c => c.ShowBox = v);
        if (ui.Toggle("Scout sound", "Two soft notes when something shows up", ms.Sound, out v)) EditScout(host, c => c.Sound = v);
        if (ui.Slider("ms.volume", "Scout volume", null, ms.Volume, SettingsLimits.ScoutVolumeMin, SettingsLimits.ScoutVolumeMax, 5f, v2 => Int(v2) + "%", out f))
            EditScout(host, c => c.Volume = (int)MathF.Round(f));
        ui.Hint("The scout's searches, the listings used and your account name: in the control panel (F3).");

        ui.SectionHeader("Reward screens");
        if (ui.Toggle("Ritual prices", "Chips on the tribute shop items", gi.ShowRitual, out v)) EditGround(host, c => c.ShowRitual = v);
        if (ui.Toggle("Ritual guide", "Arrow on the next click: take, defer, reroll or give the tribute to the king", gi.RitualGuide, out v)) EditGround(host, c => c.RitualGuide = v);
        if (ui.Toggle("Runeforge prices", "Chips on the rune-crafting rewards", gi.ShowRuneforge, out v)) EditGround(host, c => c.ShowRuneforge = v);

        var mo = s.Monoliths;
        ui.SectionHeader("Monolith rewards");
        if (ui.Toggle("Monolith rewards", "Reads and prices the monoliths' rewards", mo.Enabled, out v)) EditMonoliths(host, c => c.Enabled = v);
        if (ui.Slider("mono.minValue", "Minimum value (show / auto-route)", "Below this the monolith is hidden; 0 = all", (float)mo.MinValueEx, 0f, 200f, 1f, Ex, out f))
            EditMonoliths(host, c => c.MinValueEx = f);
        if (ui.Slider("mono.highlight", "Highlight from", "Green band from this value", (float)mo.HighlightMinEx, 0f, 200f, 1f, Ex, out f))
            EditMonoliths(host, c => c.HighlightMinEx = f);
        if (ui.Toggle("Hide collected monoliths", null, mo.HideCollected, out v)) EditMonoliths(host, c => c.HideCollected = v);
        if (ui.Toggle("Reward panel", "List of the nearby monoliths", mo.ShowPanel, out v)) EditMonoliths(host, c => c.ShowPanel = v);
        if (ui.Toggle("Panel collapsed", "Title bar only", mo.PanelCollapsed, out v)) EditMonoliths(host, c => c.PanelCollapsed = v);
        if (ui.Toggle("Lv20 gem prices (trade)", "Official trade API, rate-limited + 60 min cache", mo.TradeGemPrices, out v)) EditMonoliths(host, c => c.TradeGemPrices = v);
        if (ui.Toggle("Map labels", "Value + best reward on the icon", mo.ShowMapLabel, out v)) EditMonoliths(host, c => c.ShowMapLabel = v);

        var ce = s.CurrencyExchange;
        ui.SectionHeader("Currency Exchange");
        if (ui.Toggle("Panel with the best rates", "Shows up when you open the Currency Exchange", ce.Enabled, out v)) EditExchange(host, c => c.Enabled = v);
        if (ui.Toggle("Panel collapsed", "Shrinks to a small tab", ce.Collapsed, out v)) EditExchange(host, c => c.Collapsed = v);
        if (ui.Slider("ce.rows", "Rows", "Rows per side", ce.MaxRows, SettingsLimits.ExchangeRowsMin, SettingsLimits.ExchangeRowsMax, 1f, Int, out f))
            EditExchange(host, c => c.MaxRows = (int)MathF.Round(f));
    }
}
