using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Requests;

/// <summary>
/// Request 459 batch 4: the cheat console and <c>transform</c>. One <c>cheat</c> request carries {target, key, value}
/// (keys in <see cref="ForkCheat"/>); <c>cheat-undo</c> {n} takes one back; <c>cheat-log</c> lists them. Each answers
/// with a <c>cheat-result</c> {ok, reason, log:[{n,target,key,before,after}]}. Level is just xp (<c>cheat-level</c> maps a
/// level to its xp), identify/charges/flags/iprp are keys of an item target, feat and skill keys of a creature.
/// Request 687: <c>cheat-restore</c>, <c>cheat-clear</c>, <c>cheat-list</c>, <c>cheat-cast</c>, <c>cheat-learn</c>, <c>cheat-give</c>,
/// <c>cheat-item</c>, <c>cheat-itemtype</c>, <c>cheat-prop</c>, <c>cheat-systems</c>, <c>cheat-know</c>, <c>cheat-forget</c>.
/// </summary>
static partial class CheatRequests
{
    [ClientRequest("cheat")]
    static void Cheat(Request r) =>
        Answer(r, ForkCheat.Change(r.World, r.Player, r.World.Get(r.Id("target")), r.Str("key"), r.Str("value")));

    [ClientRequest("cheat-level")]
    static void Level(Request r)
    {
        int level = r.Int("level"), xp = level < 1 || level > CreatureRules.MaxLevel ? int.MaxValue : CreatureRules.XPForLevel(r.World, level);
        Answer(r, xp == int.MaxValue ? "bad-value" : ForkCheat.Change(r.World, r.Player, r.World.Get(r.Id("target")), "xp", xp.ToString()));
    }

    [ClientRequest("cheat-undo")]
    static void Undo(Request r) => Answer(r, ForkCheat.Undo(r.World, r.Player, r.Int("n")));

    [ClientRequest("cheat-log")]
    static void Log(Request r) => Answer(r, ForkCheat.Allowed(r.World, r.Player) ? "" : "disabled");

    /// <summary>Scale, rotation and translation of a creature, item or placeable; <c>reset</c> puts every channel back to its default.</summary>
    [ClientRequest("transform")]
    static void Transform(Request r)
    {
        var o = r.World.Get(r.Id("target"));
        if (o is not (Creature or Item or Placeable)) { Answer(r, "no-target"); return; }
        string why = "";
        void Set(int channel, string name)
        {
            if (why.Length > 0 || r.Element(name) is not { ValueKind: System.Text.Json.JsonValueKind.Number } v) return;
            why = ForkCheat.Change(r.World, r.Player, o, $"visual:{channel}", v.GetSingle().ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        if (r.Bool("reset"))
        {
            foreach (int ch in new[] { 10, 11, 12, 13, 21, 22, 23, 31, 32, 33 })
                if (why.Length == 0 && ForkCheat.Read(r.World, o, $"visual:{ch}") != WorldObjects.VisualTransform.Default(ch).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    why = ForkCheat.Change(r.World, r.Player, o, $"visual:{ch}", WorldObjects.VisualTransform.Default(ch).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        else
        {
            Set(10, "scale"); Set(11, "scaleX"); Set(12, "scaleY"); Set(13, "scaleZ");
            Set(21, "rotX"); Set(22, "rotY"); Set(23, "rotZ");
            Set(31, "transX"); Set(32, "transY"); Set(33, "transZ");
        }
        Answer(r, why);
    }

    /// <summary>cheat-swap {target,a,b,flags?}: see <see cref="ForkCheat.Swap"/>. The player only (a henchman cannot be the one who pays).</summary>
    [ClientRequest("cheat-swap")]
    static void Swap(Request r)
    {
        var target = ForkLook.Target(r.World, r.Player, r.Id("target"));
        Answer(r, target == null ? "no-target" : ForkCheat.Swap(r.World, r.Player, target, r.Obj<Item>("a"), r.Obj<Item>("b"), r.Bool("flags")));
    }

    /// <summary>
    /// cheat-store {store?}: with no store, a <c>cheat-stores</c> notification {stores:[{id,name,area}]}; with one, that store opens for the player.
    /// Henchmen cannot use it. A store made from a palette blueprint is not offered. appraise is not read: the engine has no appraise checks
    /// of its own to switch.
    /// </summary>
    [ClientRequest("cheat-store")]
    static void Store(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        if (r.Id("target") != r.Player.Id && r.Id("target") != GameObject.InvalidId) { Answer(r, "no-target"); return; }
        if (r.Id("store") == GameObject.InvalidId)
        {
            r.World.Output?.Notify("cheat-stores", r.Player, new { stores = ForkCheat.Stores(r.World) }, r.Player);
            return;
        }
        if (r.Obj<Store>("store") is not { } store) { Answer(r, "no-target"); return; }
        r.World.Inventory.OpenStore(store, r.Player, 0, 0);
    }

    // ------------------------------------------------------------------ request 687: the character

    /// <summary>The creature a request names ("target", the player itself when left out); null with the answer given when the console is not for this player or there is none.</summary>
    static Creature? Subject(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return null; }
        var c = r.Id("target") == GameObject.InvalidId ? r.Player : r.World.Get<Creature>(r.Id("target"));
        if (c == null) Answer(r, "no-target");
        return c;
    }

    /// <summary>cheat-restore {target?}: all a finished rest gives back, at once, anywhere, with no time passing.</summary>
    [ClientRequest("cheat-restore")]
    static void Restore(Request r)
    {
        if (Subject(r) is not { } c) return;
        if (c.IsDead) { Answer(r, "dead"); return; }
        var w = r.World;
        CreatureRules.Rest(w, c);
        ForkIncarnum.Rested(w, c);
        ManeuverRecovery.RecoverEverything(w, c);
        if (c.IsPC) Spells.RestAction.ModuleEvent(w, c, Spells.RestAction.RestFinished);   // the module's own rest script restores PRC8's counters
        ForkCheatSystems.Restore(w, c);
        Answer(r, "");
    }

    /// <summary>cheat-clear {target?}: effects, diseases, poisons and negative levels go; what a rest would leave (a race's own) stays.</summary>
    [ClientRequest("cheat-clear")]
    static void Clear(Request r)
    {
        if (Subject(r) is not { } c) return;
        var k = Scripting.EffectConstants.Of(r.World);
        int disease = k["EFFECT_TYPE_DISEASE"], poison = k["EFFECT_TYPE_POISON"], level = k["EFFECT_TYPE_NEGATIVELEVEL"];
        var effects = r.World.System<EffectSystem>();
        effects.RemoveWhere(c, e => e.Type == disease || e.Type == poison || e.Type == level || e.SubType != k.Unyielding && !(e.SubType == k.Supernatural && e.DurationType == k.Permanent));
        effects.FinishPolymorphEnd(c);
        ForkFatigue.Cure(r.World, c);   // cheat-effect's fatigue is the creature's own count, not an effect
        r.World.MarkChanged(c);
        Answer(r, "");
    }

    // ------------------------------------------------------------------ spells

    /// <summary>
    /// cheat-cast {spell, target?, pos?:{x,y,z}, cl?}: the player casts it at once, free, knowing it or not, at the object or the spot
    /// (neither: itself). cl: the caster level (left out: the character's level), for PRC8's spells too (PRC_CASTERLEVEL_OVERRIDE, taken off after a round).
    /// </summary>
    [ClientRequest("cheat-cast")]
    static void Cast(Request r)
    {
        var w = r.World;
        var c = r.Player;
        if (!ForkCheat.Allowed(w, c)) { Answer(r, "disabled"); return; }
        int spell = r.Int("spell", -1);
        var spells = w.Resources.TwoDA("spells");
        if (spell < 0 || spell >= spells.RowCount || spells.Get(spell, "Label").Length == 0) { Answer(r, "bad-value"); return; }
        var target = r.Id("target");
        var at = Location.Invalid;
        if (r.Element("pos") != null && c.Area != null) at = new Location(c.Area.Id, r.Vec("pos"), 0);
        else if (target == GameObject.InvalidId) target = c.Id;
        else if (w.Get(target) == null) { Answer(r, "no-target"); return; }
        int level = r.Int("cl") > 0 ? r.Int("cl") : Math.Max(1, c.TotalLevel);
        c.Locals.Ints["PRC_CASTERLEVEL_OVERRIDE"] = level;
        w.After(6, () => c.Locals.Ints.Remove("PRC_CASTERLEVEL_OVERRIDE"));
        c.Actions.Add(new Spells.CastSpellAction { Spell = spell, Target = at == Location.Invalid ? target : GameObject.InvalidId, TargetLocation = at, Cheat = true, Free = true, Instant = true, CasterLevel = level });
        Answer(r, "");
    }

    /// <summary>
    /// cheat-nocost {target?, on?}: while on, the creature pays for nothing (see <see cref="ForkCheat.NoCostLocal"/>); logged, so it can be undone.
    /// Without on: a <c>cheat-nocost</c> {target, on}.
    /// </summary>
    [ClientRequest("cheat-nocost")]
    static void NoCost(Request r)
    {
        if (Subject(r) is not { } c) return;
        if (r.Element("on") == null) { r.World.Output?.Notify("cheat-nocost", r.Player, new { target = c.Id, on = ForkCheat.NoCost(c) }, r.Player); return; }
        Answer(r, ForkCheat.Change(r.World, r.Player, c, "flag:nocost", r.Bool("on") ? "1" : "0"));
    }

    /// <summary>cheat-learn {target?, spell, class, forget?}: into the book (or known list) of that class of the creature's, at the class's level for it.</summary>
    [ClientRequest("cheat-learn")]
    static void Learn(Request r)
    {
        if (Subject(r) is not { } c) return;
        int cls = r.Int("class", -1), spell = r.Int("spell", -1);
        if (c.Classes.All(k => k.Class != cls)) { Answer(r, "no-class"); return; }
        var spells = r.World.Resources.TwoDA("spells");
        if (spell < 0 || spell >= spells.RowCount || spells.Get(spell, "Label").Length == 0) { Answer(r, "bad-value"); return; }
        Answer(r, ForkCheat.Change(r.World, r.Player, c, $"known:{cls}:{spell}", r.Bool("forget") ? "0" : "1"));
    }

    // ------------------------------------------------------------------ the other systems

    /// <summary>cheat-systems {target?}: a <c>cheat-systems</c> {target, systems, windows} (see <see cref="ForkCheatSystems.Of"/>).</summary>
    [ClientRequest("cheat-systems")]
    static void Systems(Request r)
    {
        if (Subject(r) is not { } c) return;
        r.World.Output?.Notify("cheat-systems", r.Player, new { target = c.Id, systems = ForkCheatSystems.Of(r.World, c), windows = ClassResources.Windows(r.World, c) }, r.Player);
    }

    /// <summary>cheat-know {target?, system, id, class?}: gives one thing of the list <c>system</c>, logged so it can be taken back.</summary>
    [ClientRequest("cheat-know")]
    static void Know(Request r) => Teach(r, true);

    /// <summary>cheat-forget {target?, system, id}: takes it away again.</summary>
    [ClientRequest("cheat-forget")]
    static void Forget(Request r) => Teach(r, false);

    static void Teach(Request r, bool on)
    {
        if (Subject(r) is not { } c) return;
        string system = r.Str("system");
        int id = r.Int("id", -1), cls = r.Element("class") == null ? -1 : r.Int("class", -1);
        string why = ForkCheatSystems.Why(r.World, c, system, id, cls, on);
        Answer(r, why.Length > 0 ? why : ForkCheat.Change(r.World, r.Player, c, $"know:{system}:{id}:{cls}", on ? "1" : "0"));
    }

    // ------------------------------------------------------------------ items

    /// <summary>cheat-give {target?, resref, count?}: identified items from a blueprint, to the player or one of its companions (1–100).</summary>
    [ClientRequest("cheat-give")]
    static void Give(Request r)
    {
        var w = r.World;
        if (!ForkCheat.Allowed(w, r.Player)) { Answer(r, "disabled"); return; }
        var c = r.Id("target") == GameObject.InvalidId ? r.Player : ForkLook.Target(w, r.Player, r.Id("target"));
        if (c == null) { Answer(r, "no-target"); return; }
        string resref = r.Str("resref").ToLowerInvariant();
        if (resref.Length is 0 or > 16 || w.Items.FromBlueprint(resref) is not { } sample) { Answer(r, "bad-value"); return; }
        int most = Math.Max(1, w.Inventory.Rules.MaxStack(sample.BaseItem));
        for (int left = Math.Clamp(r.Int("count", 1), 1, 100); left > 0; left -= most)
            if (w.Inventory.CreateOn(resref, c, Math.Min(left, most), "", i => i.Identified = true) == null) break;
        Answer(r, "");
    }

    /// <summary>An item the player or one of its companions carries; null with the answer given otherwise.</summary>
    static Item? Held(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return null; }
        if (r.Obj<Item>("item") is { } item && r.World.Inventory.Owner(item) is { } owner && ForkLook.Target(r.World, r.Player, owner.Id) != null) return item;
        Answer(r, "no-target");
        return null;
    }

    /// <summary>cheat-item {item}: a <c>cheat-item</c> {item,name,value,props:[{n,text,temporary,tag}],types:[{type,name,subs}]}.</summary>
    [ClientRequest("cheat-item")]
    static void ItemInfo(Request r)
    {
        if (Held(r) is not { } item) return;
        var w = r.World;
        int temporary = Scripting.EffectConstants.Of(w).Temporary;
        w.Output?.Notify("cheat-item", r.Player, new
        {
            item = item.Id, name = item.Name.Resolve(w.Resources.Talk), value = w.Inventory.Rules.GoldValue(item),
            props = item.Properties.Select((p, n) => new { n, text = Examine.PropertyText(w, p), temporary = p.DurationType == temporary, tag = p.Tag }).ToArray(),
            types = ItemProperties.Choices(w, item.BaseItem, item)
                .Select(c => new { type = c.Type, name = EnchantRequests.TypeName(w, c.Type), subs = c.SubTypes.Length == 1 && c.SubTypes[0] < 0 ? 0 : c.SubTypes.Length })
                .Where(t => t.name.Length > 0).ToArray(),
        }, r.Player);
    }

    /// <summary>cheat-itemtype {item,type}: a <c>cheat-itemtype</c> shaped as <c>enchant-type</c>.</summary>
    [ClientRequest("cheat-itemtype")]
    static void ItemType(Request r)
    {
        if (Held(r) is not { } item) return;
        if (EnchantRequests.TypePayload(r.World, item, r.Int("type", -1)) is { } values) r.World.Output?.Notify("cheat-itemtype", r.Player, values, r.Player);
        else Answer(r, "bad-value");
    }

    /// <summary>
    /// cheat-prop {item, add:"type,sub,costTable,costValue,p1,p1v"} or {item, remove:n}: the player pays what the item is worth more
    /// afterwards ("gold" when short; nothing back for taking off). Both the gold and the properties are logged and can be taken back.
    /// </summary>
    [ClientRequest("cheat-prop")]
    static void Prop(Request r)
    {
        if (Held(r) is not { } item) return;
        var w = r.World;
        var was = item.Properties.ToList();
        var now = was.ToList();
        if (r.Element("add") != null)
        {
            var f = r.Str("add").Split(',');
            var v = f.Select(x => int.TryParse(x, out int n) ? n : int.MinValue).ToArray();
            if (v.Length != 6 || v.Contains(int.MinValue) || v[0] < 0 || v[0] >= w.Resources.TwoDA("itempropdef").RowCount) { Answer(r, "bad-value"); return; }
            now.Add(new ItemProperty { Type = v[0], SubType = v[1], CostTable = v[2], CostTableValue = v[3], Param1 = v[4], Param1Value = v[5], OnItem = true, DurationType = Scripting.EffectConstants.Of(w).Permanent });
        }
        else
        {
            int n = r.Int("remove", -1);
            if (n < 0 || n >= now.Count) { Answer(r, "bad-value"); return; }
            now.RemoveAt(n);
        }
        var rules = w.Inventory.Rules;
        int before = rules.GoldValue(item);
        item.Properties.Clear(); item.Properties.AddRange(now);
        int cost = Math.Max(0, rules.GoldValue(item) - before);
        item.Properties.Clear(); item.Properties.AddRange(was);
        if (cost > r.Player.Gold) { Answer(r, "gold"); return; }
        string why = cost > 0 ? ForkCheat.Change(w, r.Player, r.Player, "gold", (r.Player.Gold - cost).ToString()) : "";
        Answer(r, why.Length > 0 ? why : ForkCheat.ChangeProperties(w, r.Player, item, now));
    }

    // ------------------------------------------------------------------ lists

    /// <summary>cheat-list {list, search?, source?, group?, level?, page?}: see <see cref="ForkCheatList"/>.</summary>
    [ClientRequest("cheat-list")]
    static void List(Request r)
    {
        if (!ForkCheat.Allowed(r.World, r.Player)) { Answer(r, "disabled"); return; }
        var answer = ForkCheatList.Query(r.World, r.Str("list"), r.Str("search"), r.Str("source"), r.Str("group"), r.Element("level") == null ? -1 : r.Int("level", -1), r.Int("page"));
        if (answer == null) Answer(r, "bad-value");
        else r.World.Output?.Notify("cheat-list", r.Player, answer, r.Player);
    }

    static void Answer(Request r, string reason) =>
        r.World.Output?.Notify("cheat-result", r.Player, new
        {
            ok = reason.Length == 0, reason,
            log = ForkCheat.Log(r.Player).Select(e => new { n = e.N, target = e.Target, key = e.Key, before = e.Before, after = e.After, beforeText = e.BeforeText, afterText = e.AfterText }).ToArray(),
        }, r.Player);
}
