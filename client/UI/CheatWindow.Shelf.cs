using System.Text.Json;
using Godot;
using OpenWinter.Client.UI.Kit;

namespace OpenWinter.Client.UI;

/// <summary>
/// 作弊台的收藏与最近用过（各清单分开记，存在本机 user://cheat-shelf.json），以及战斗测试场页。
/// 收藏的是服务端给的整行（原样存下），所以离开清单也能直接用同一排按钮。
/// </summary>
public partial class CheatWindow
{
    const string ShelfPath = "user://cheat-shelf.json";
    const int MostRecent = 20;

    sealed class Shelf
    {
        public Dictionary<string, List<string>> Starred { get; set; } = [];
        public Dictionary<string, List<string>> Recent { get; set; } = [];
        public Dictionary<string, List<Step>> Kits { get; set; } = [];
    }

    static Shelf? _shelf;
    static readonly string[] Views = ["All", "Favorites", "Recently used"];

    static Shelf Kept
    {
        get
        {
            if (_shelf != null) return _shelf;
            try
            {
                using var f = Godot.FileAccess.Open(ShelfPath, Godot.FileAccess.ModeFlags.Read);
                if (f != null) _shelf = JsonSerializer.Deserialize<Shelf>(f.GetAsText());
            }
            catch (JsonException) { }   // a broken file starts afresh
            return _shelf ??= new Shelf();
        }
    }

    static void SaveShelf()
    {
        using var f = Godot.FileAccess.Open(ShelfPath, Godot.FileAccess.ModeFlags.Write);
        f?.StoreString(JsonSerializer.Serialize(Kept));
    }

    /// <summary>What tells two rows of a list apart: the blueprint's resref, else the row number.</summary>
    static string Key(string raw)
    {
        using var d = JsonDocument.Parse(raw);
        var r = d.RootElement;
        return Str(r, "resref") is { Length: > 0 } resref ? resref : Str(r, "id");
    }

    static List<string> Of(Dictionary<string, List<string>> from, string list) => from.TryGetValue(list, out var l) ? l : from[list] = [];

    static bool Starred(string list, string raw) { string key = Key(raw); return Of(Kept.Starred, list).Any(r => Key(r) == key); }

    static void Used(string list, string raw)
    {
        string key = Key(raw);
        var recent = Of(Kept.Recent, list);
        recent.RemoveAll(r => Key(r) == key);
        recent.Insert(0, raw);
        if (recent.Count > MostRecent) recent.RemoveRange(MostRecent, recent.Count - MostRecent);
        SaveShelf();
    }

    /// <summary>Adds the star to a row, and notes the row as used when one of its buttons is pressed.</summary>
    void Shelve(HBoxContainer row, string list, string raw)
    {
        foreach (var b in row.GetChildren().OfType<Button>().Where(b => b.TooltipText != UiLanguage.T("Show the description")))
            b.Pressed += () => Used(list, raw);
        Button? star = null;
        star = Ui.Ghost(Starred(list, raw) ? "★" : "☆", () =>
        {
            var starred = Of(Kept.Starred, list);
            string key = Key(raw);
            if (starred.RemoveAll(r => Key(r) == key) == 0) starred.Add(raw);
            SaveShelf();
            star!.Text = Starred(list, raw) ? "★" : "☆";
        });
        star.TooltipText = UiLanguage.T("Favorite");
        star.Name = "CheatStar_" + Key(raw);
        row.AddChild(star);
        row.MoveChild(star, 0);
    }

    OptionButton ViewPicker(string name, int chosen, Action<int> pick)
    {
        var o = new OptionButton { Name = name, FocusMode = FocusModeEnum.None };
        for (int i = 0; i < Views.Length; i++) o.AddItem(UiLanguage.T(Views[i]), i);
        o.Select(chosen);
        o.ItemSelected += i => pick((int)i);
        return o;
    }

    /// <summary>The rows kept on a shelf (1 favorites, 2 recent) that the search box's text matches.</summary>
    static IEnumerable<(JsonElement Row, string Raw)> Shelved(string list, int view, string search)
    {
        search = search.Trim();
        foreach (var raw in Of(view == 1 ? Kept.Starred : Kept.Recent, list).ToList())
        {
            using var d = JsonDocument.Parse(raw);
            var row = d.RootElement.Clone();
            if (search.Length == 0 || Str(row, "name").Contains(search, StringComparison.OrdinalIgnoreCase) || Str(row, "resref").Contains(search, StringComparison.OrdinalIgnoreCase))
                yield return (row, raw);
        }
    }

    // ------------------------------------------------------------------ the arena

    /// <summary>Whether a nearby object is hostile to the player (the host sets it).</summary>
    public static Func<uint, bool>? IsHostile;

    Action? _afterLook;   // what to do when the next look around has been answered

    /// <summary>Looks around, then does <paramref name="act"/> to each of the creatures chosen.</summary>
    void ToNearby(Func<uint, bool> which, string action)
    {
        _afterLook = () =>
        {
            var chosen = _nearby.Where(n => n.Creature && n.Id != _session.ControlledId && which(n.Id)).ToList();
            foreach (var (id, _, _) in chosen) Do("cheat-creature", new { target = id, action });
            _changing = false;   // each creature's own answer must not paint over the count
            Say(UiLanguage.F("Done to {0} creatures.", chosen.Count), chosen.Count > 0 ? Palette.Success : Palette.TextSecondary);
        };
        _session.Request("cheat-nearby");
    }

    void BuildArena()
    {
        _body.AddChild(Note("Everything here reaches creatures within 20 m of you.", Palette.TextSecondary));
        void Add(string name, string label, Action press, string tip = "")
        {
            var b = Ui.Button(label, press);
            b.Name = name;
            if (tip.Length > 0) b.TooltipText = UiLanguage.T(tip);
            _body.AddChild(b);
        }
        _body.AddChild(Ui.Section("Fight"));
        Add("CheatKillHostiles", "Kill all hostiles", () => ToNearby(id => IsHostile?.Invoke(id) == true, "kill"));
        Add("CheatAllAi", "Switch everyone's AI", () => ToNearby(_ => true, "ai"), "Each creature's AI is switched over: pressing it again switches it back.");
        Add("CheatHealAll", "Heal everyone", () => ToNearby(_ => true, "heal"));
        Add("CheatArenaDespawn", "Remove all spawned here", () => Do("cheat-despawn", new { }));
        Add("CheatArenaSelf", "Restore yourself", () => Do("cheat-restore", new { target = _session.ControlledId }));
        _body.AddChild(Ui.Section("Opponents"));
        Add("CheatDummies", "Find training dummies", () => { var c = CatalogueOf("creature"); c.Search = "dummy"; c.Page = 0; _shelfView["creature"] = 0; Tab((int)Page.Creatures); });
        Add("CheatFavoriteFoes", "My favorite creatures", () => { _shelfView["creature"] = 1; CatalogueOf("creature").Search = ""; Tab((int)Page.Creatures); });
        _body.AddChild(Ui.Section("Doors and traps"));
        Add("CheatUnlock", "Unlock and disarm everything near", () => Do("cheat-unlock", new { }));
    }
}
