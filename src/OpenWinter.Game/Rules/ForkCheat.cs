using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 459 batch 4: the cheat console. Only a single-player host (<c>GameServer.Options.SaveGames</c>) or a dungeon
/// master may use it. Every change is written to a log on the player (<see cref="LogLocal"/>, JSON) with what it was
/// before, and <see cref="Undo"/> puts the last (or a numbered) change back. A change is one key on one object:
/// <c>xp gold lc ge hp ability:N skill:N feat:N known:class:spell know:list:id:class charges flag:NAME identify iprp visual:N</c>, values as text.
/// Experience goes through <see cref="CreatureRules.SetXP"/> (levels are lost, the level-up notice comes). Item properties are logged whole,
/// so taking a change back keeps what was temporary temporary, with its tag, uses and maker (request 687).
/// </summary>
public static class ForkCheat
{
    public const string LogLocal = "OW_CHEAT_LOG";
    /// <summary>A creature int set by the cheat key flag:noprereq: class and feat prerequisites do not hold it back at level-up.</summary>
    public const string NoPrereqLocal = "OW_CHEAT_NOPREREQ";
    /// <summary>
    /// A creature int set by the cheat key flag:nocost (cheat-nocost, request 687): nothing it does is paid for - spell slots, power
    /// points, daily uses, maneuvers, epic slots, charges, material components, gold and XP of a cast. Each place that takes one asks <see cref="NoCost"/>.
    /// </summary>
    public const string NoCostLocal = "OW_CHEAT_NOCOST";

    public static bool NoCost(Creature c) => c.Locals.Ints.Count != 0 && c.Locals.Ints.GetValueOrDefault(NoCostLocal) != 0;

    /// <summary>
    /// PRC8's new spellbook counts the casts left of a class down by writing its persistent array NewSpellbookMem_class_index (a
    /// string: in the character's database for a player's own character, a local for others). While nothing is to be paid, a
    /// lower number written there keeps what was there.
    /// </summary>
    public static string CastsLeft(World w, GameObject? owner, string name, string value) =>
        name.StartsWith("NewSpellbookMem_", StringComparison.Ordinal) && owner is Creature c && NoCost(c)
        && int.TryParse(value, out int now) && int.TryParse(PrcPsionics.ReadText(w, c, name), out int had) && now < had
            ? had.ToString(System.Globalization.CultureInfo.InvariantCulture) : value;
    static readonly JsonSerializerOptions Whole = new() { IncludeFields = true };
    public static readonly string[] Flags = ["plot", "immortal", "droppable", "cursed", "stolen", "pickpocketable"];

    public sealed class Entry
    {
        public int N { get; set; }
        public uint Target { get; set; }
        public string Key { get; set; } = "";
        public string Before { get; set; } = "";
        public string After { get; set; } = "";
        /// <summary>For item properties: both lists in words.</summary>
        public string BeforeText { get; set; } = "";
        public string AfterText { get; set; } = "";
        /// <summary>For item properties: the list as it was, whole.</summary>
        public string BeforeWhole { get; set; } = "";
    }

    public static bool Allowed(World w, Creature player) =>
        player.Player?.IsDM == true || player.IsDMAvatar || (w.Output is GameServer s && s.Options.SaveGames);

    public static List<Entry> Log(Creature player) =>
        player.Locals.Strings.TryGetValue(LogLocal, out var s) && s.Length > 0 ? JsonSerializer.Deserialize<List<Entry>>(s) ?? [] : [];

    static void Save(Creature player, List<Entry> log) => player.Locals.Strings[LogLocal] = JsonSerializer.Serialize(log);

    /// <summary>Reads one key as text; null when the object has no such key.</summary>
    public static string? Read(World w, GameObject o, string key)
    {
        if (o is Creature c)
        {
            if (key == "xp") return c.Experience.ToString();
            if (key == "gold") return c.Gold.ToString();
            if (key == "lc") return c.LawfulChaotic.ToString();
            if (key == "ge") return c.GoodEvil.ToString();
            if (key == "hp") return c.CurrentHitPoints.ToString();
            if (key == "flag:noprereq") return c.Locals.Ints.GetValueOrDefault(NoPrereqLocal) != 0 ? "1" : "0";
            if (key == "flag:nocost") return NoCost(c) ? "1" : "0";
            if (key.StartsWith("ability:") && int.TryParse(key[8..], out int ab) && ab is >= 0 and < 6) return c.Abilities[ab].ToString();
            if (key.StartsWith("know:")) return Knowing(key) is var (system, id, _) && ForkCheatSystems.Catalog(w, system).Any(x => x.Id == id) ? ForkCheatSystems.Has(w, c, system, id) ? "1" : "0" : null;
            if (Known(c, key) is var (book, learnt) && book != null) return book.KnownSpells.Any(l => l.Contains(learnt)) ? "1" : "0";
            if (key.StartsWith("skill:") && int.TryParse(key[6..], out int sk) && sk >= 0 && sk < c.Skills.Length) return c.Skills[sk].ToString();
            if (key.StartsWith("feat:") && int.TryParse(key[5..], out int ft) && ft >= 0) return c.Feats.Contains(ft) ? "1" : "0";
        }
        if (o is Item it)
        {
            if (key == "charges") return it.Charges.ToString();
            if (key == "identify") return it.Identified ? "1" : "0";
            if (key == "flag:plot") return it.Plot ? "1" : "0";
            if (key == "flag:droppable") return it.Droppable ? "1" : "0";
            if (key == "flag:cursed") return it.Cursed ? "1" : "0";
            if (key == "flag:stolen") return it.Stolen ? "1" : "0";
            if (key == "flag:pickpocketable") return it.Pickpocketable ? "1" : "0";
            if (key == "iprp") return Short(it.Properties);
        }
        if (o is Creature cc && key == "flag:plot") return cc.Plot ? "1" : "0";
        if (o is Creature ci && key == "flag:immortal") return ci.IsImmortal ? "1" : "0";
        if (key.StartsWith("visual:") && int.TryParse(key[7..], out int tr))
            return (o.VisualTransforms?.TryGetValue((0, tr), out var vt) == true ? vt.To : WorldObjects.VisualTransform.Default(tr)).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return null;
    }

    static (CreatureClass? Book, int Spell) Known(Creature c, string key)
    {
        var p = key.Split(':');
        return p.Length == 3 && p[0] == "known" && int.TryParse(p[1], out int cls) && int.TryParse(p[2], out int spell) && spell >= 0
            ? (c.Classes.FirstOrDefault(k => k.Class == cls), spell) : (null, -1);
    }

    /// <summary>The parts of a key "know:list:id:class" (class -1: whichever has it); ("", -1, -1) when it is not one.</summary>
    static (string System, int Id, int Class) Knowing(string key)
    {
        var p = key.Split(':');
        return p.Length == 4 && p[0] == "know" && int.TryParse(p[2], out int id) && int.TryParse(p[3], out int cls) ? (p[1], id, cls) : ("", -1, -1);
    }

    static string Short(IEnumerable<ItemProperty> list) => string.Join(";", list.Select(p => $"{p.Type},{p.SubType},{p.CostTable},{p.CostTableValue},{p.Param1},{p.Param1Value}"));

    /// <summary>The properties in words, as examining the item names them.</summary>
    public static string InWords(World w, IEnumerable<ItemProperty> list) => string.Join("、", list.Select(p => Requests.Examine.PropertyText(w, p)).Where(t => t.Length > 0));

    /// <summary>Writes one key; false when the key does not fit the object or the value is out of range.</summary>
    public static bool Write(World w, GameObject o, string key, string value)
    {
        int.TryParse(value, out int n);
        bool flag = value is "1" or "true";
        if (o is Creature c)
        {
            switch (key)
            {
                case "xp": if (n < 0) return false; CreatureRules.SetXP(w, c, n); w.MarkChanged(c); return true;
                case "hp": if (n < 1 || n > c.MaxHitPoints && n > c.CurrentHitPoints || c.IsDead) return false; c.CurrentHitPoints = n; w.MarkChanged(c); return true;
                case "flag:nocost":
                    if (flag) c.Locals.Ints[NoCostLocal] = 1; else c.Locals.Ints.Remove(NoCostLocal);
                    c.Locals.Touch(NoCostLocal);
                    return true;
                case "flag:noprereq":
                    if (flag) c.Locals.Ints[NoPrereqLocal] = 1; else c.Locals.Ints.Remove(NoPrereqLocal);
                    c.Locals.Touch(NoPrereqLocal);
                    return true;
                case "gold": if (n < 0) return false; c.Gold = n; w.MarkChanged(c); return true;
                case "lc": if (n is < 0 or > 100) return false; c.LawfulChaotic = n; w.MarkChanged(c); return true;
                case "ge": if (n is < 0 or > 100) return false; c.GoodEvil = n; w.MarkChanged(c); return true;
                case "flag:plot": c.Plot = flag; return true;
                case "flag:immortal": c.IsImmortal = flag; return true;
            }
            if (key.StartsWith("ability:") && int.TryParse(key[8..], out int ab) && ab is >= 0 and < 6)
            {
                if (n is < 1 or > 100) return false;
                c.Abilities[ab] = n;
                CreatureRules.SyncHitPoints(w, c);
                w.MarkChanged(c);
                return true;
            }
            if (key.StartsWith("know:")) return Knowing(key) is var (system, id, cls) && ForkCheatSystems.Set(w, c, system, id, cls, flag);
            if (Known(c, key) is var (book, learnt) && book != null)
            {
                if (!flag) foreach (var level in book.KnownSpells) level.Remove(learnt);
                else if (!book.KnownSpells.Any(l => l.Contains(learnt)))
                {
                    int at = Spells.ForkSpellLevels.ClassLevel(w, learnt, book.Class);
                    book.KnownSpells[Math.Clamp(at >= 0 ? at : Spells.SpellTable.Innate(w, learnt), 0, 9)].Add(learnt);
                }
                w.MarkChanged(c);
                return true;
            }
            if (key.StartsWith("skill:") && int.TryParse(key[6..], out int sk) && sk >= 0 && sk < c.Skills.Length && n >= 0) { c.Skills[sk] = n; w.MarkChanged(c); return true; }
            if (key.StartsWith("feat:") && int.TryParse(key[5..], out int ft) && ft >= 0)
            {
                if (flag && !c.Feats.Contains(ft)) c.Feats.Add(ft); else if (!flag) c.Feats.RemoveAll(f => f == ft);
                w.MarkChanged(c); return true;
            }
        }
        if (o is Item it)
        {
            switch (key)
            {
                case "charges": if (n < 0) return false; it.Charges = n; w.MarkChanged(it); return true;
                case "identify": it.Identified = flag; w.MarkChanged(it); return true;
                case "flag:plot": it.Plot = flag; return true;
                case "flag:droppable": it.Droppable = flag; return true;
                case "flag:cursed": it.Cursed = flag; return true;
                case "flag:stolen": it.Stolen = flag; return true;
                case "flag:pickpocketable": it.Pickpocketable = flag; return true;
                case "iprp": return SetProperties(w, it, value);
            }
        }
        if (key.StartsWith("visual:") && int.TryParse(key[7..], out int tr) && float.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, out float f)
            && o is Creature or Item or Placeable && tr is 10 or (>= 11 and <= 13) or (>= 21 and <= 23) or (>= 31 and <= 33))
        { ForkLook.SetTransform(w, o, tr, f); return true; }
        return false;
    }

    /// <summary>Item properties as "type,sub,costTable,costValue,p1,p1v" entries joined by ';': replaces the whole list. One the item has already is kept as it is.</summary>
    static bool SetProperties(World w, Item it, string text) => Parse(it, text) is { } list && Put(w, it, list);

    static List<ItemProperty>? Parse(Item it, string text)
    {
        var list = new List<ItemProperty>();
        var had = it.Properties.ToList();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var f = part.Split(',');
            if (f.Length != 6 || !f.All(x => int.TryParse(x, out _))) return null;
            var v = f.Select(int.Parse).ToArray();
            int same = had.FindIndex(p => p.Type == v[0] && p.SubType == v[1] && p.CostTable == v[2] && p.CostTableValue == v[3] && p.Param1 == v[4] && p.Param1Value == v[5]);
            if (same >= 0) { list.Add(had[same]); had.RemoveAt(same); }
            else list.Add(new ItemProperty { Type = v[0], SubType = v[1], CostTable = v[2], CostTableValue = v[3], Param1 = v[4], Param1Value = v[5], OnItem = true, DurationType = 2 });
        }
        return list;
    }

    static bool Put(World w, Item it, List<ItemProperty> list)
    {
        it.Properties.Clear(); it.Properties.AddRange(list);
        it.Reprice();
        w.System<EffectSystem>().TrackTemporaryProperties(it);
        w.MarkChanged(it);
        if (w.Get<Creature>(it.Possessor) is { } wearer && wearer.Equipment.ContainsValue(it)) w.MarkChanged(wearer);
        return true;
    }

    /// <summary>Gives an item this list of properties, and logs it so that it can be taken back whole.</summary>
    public static string ChangeProperties(World w, Creature player, Item it, List<ItemProperty> list)
    {
        if (!Allowed(w, player)) return "disabled";
        var was = it.Properties.ToList();
        var entry = new Entry
        {
            Target = it.Id, Key = "iprp", Before = Short(was), After = Short(list),
            BeforeText = InWords(w, was), AfterText = InWords(w, list), BeforeWhole = JsonSerializer.Serialize(was, Whole),
        };
        Put(w, it, list);
        Add(player, entry);
        return "";
    }

    static void Add(Creature player, Entry entry)
    {
        var log = Log(player);
        entry.N = (log.Count == 0 ? 0 : log[^1].N) + 1;
        log.Add(entry);
        if (log.Count > 200) log.RemoveRange(0, log.Count - 200);
        Save(player, log);
    }

    /// <summary>Makes one change and records it. Returns "" or the reason (disabled, no-target, bad-key, bad-value).</summary>
    public static string Change(World w, Creature player, GameObject? o, string key, string value)
    {
        if (!Allowed(w, player)) return "disabled";
        if (o == null) return "no-target";
        if (key == "iprp" && o is Item it) return Parse(it, value) is { } list ? ChangeProperties(w, player, it, list) : "bad-value";
        if (Read(w, o, key) is not { } before) return "bad-key";
        if (!Write(w, o, key, value)) return "bad-value";
        Add(player, new Entry { Target = o.Id, Key = key, Before = before, After = value });
        return "";
    }

    /// <summary>Takes back the change numbered <paramref name="n"/> (0: the last). Returns "" or the reason.</summary>
    public static string Undo(World w, Creature player, int n)
    {
        if (!Allowed(w, player)) return "disabled";
        var log = Log(player);
        var e = n == 0 ? log.LastOrDefault() : log.FirstOrDefault(x => x.N == n);
        if (e == null) return "none";
        if (w.Get(e.Target) is not { } o) return "gone";
        if (o is Item it && e.Key == "iprp" && e.BeforeWhole.Length > 0) Put(w, it, JsonSerializer.Deserialize<List<ItemProperty>>(e.BeforeWhole, Whole) ?? []);
        else if (!Write(w, o, e.Key, e.Before)) return "gone";
        log.Remove(e);
        Save(player, log);
        return "";
    }

    /// <summary>Rings and amulets are one kind for a swap (the original CCOH's help gives a ring with an amulet as its example); any other item is its slots.</summary>
    static int Kind(int slots) => slots != 0 && (slots & ~0x380) == 0 ? 0x380 : slots;   // LeftRing 0x80, RightRing 0x100, Neck 0x200

    /// <summary>
    /// cheat-swap: the item properties of two items of the same kind (the same equipable slots) change places, and the player pays what the two are
    /// worth more afterwards (refused with "gold" when short). <paramref name="flags"/> swaps the cursed, plot and stolen flags too. Each part is a
    /// change of the log (gold, properties of both, flags), so each can be undone. Henchmen are targets only for the player's own items.
    /// Returns "" or the reason: disabled, no-target, kind, gold.
    /// </summary>
    public static string Swap(World w, Creature player, Creature target, Item? a, Item? b, bool flags)
    {
        if (!Allowed(w, player)) return "disabled";
        if (a == null || b == null || a == b || w.Inventory.Owner(a) != target || w.Inventory.Owner(b) != target) return "no-target";
        var rules = w.Inventory.Rules;
        if (Kind(rules.EquipableSlots(a.BaseItem)) != Kind(rules.EquipableSlots(b.BaseItem))) return "kind";
        int before = rules.GoldValue(a) + rules.GoldValue(b);
        var (fa, fb) = (a.Properties.ToList(), b.Properties.ToList());
        a.Properties.Clear(); a.Properties.AddRange(fb);
        b.Properties.Clear(); b.Properties.AddRange(fa);
        int after = rules.GoldValue(a) + rules.GoldValue(b);
        a.Properties.Clear(); a.Properties.AddRange(fa);
        b.Properties.Clear(); b.Properties.AddRange(fb);
        int cost = Math.Max(0, after - before);
        if (cost > player.Gold) return "gold";
        string why = cost > 0 ? Change(w, player, player, "gold", (player.Gold - cost).ToString()) : "";
        if (why.Length == 0) why = ChangeProperties(w, player, a, fb);   // the properties themselves move, whole
        if (why.Length == 0) why = ChangeProperties(w, player, b, fa);
        if (why.Length == 0 && flags)
            foreach (var flag in new[] { "flag:cursed", "flag:plot", "flag:stolen" })
            {
                string va = Read(w, a, flag) ?? "0", vb = Read(w, b, flag) ?? "0";
                if (va == vb) continue;
                why = Change(w, player, a, flag, vb);
                if (why.Length == 0) why = Change(w, player, b, flag, va);
                if (why.Length > 0) break;
            }
        return why;
    }

    /// <summary>cheat-store with no store: every store in the module (id, name, area).</summary>
    public static List<object> Stores(World w) =>
        w.AllObjects.OfType<Store>().Where(s => !s.IsDestroyed)
            .Select(s => (object)new { id = s.Id, name = s.Name.Resolve(w.Resources.Talk), area = s.Area?.Name.Resolve(w.Resources.Talk) ?? "" }).ToList();
}
