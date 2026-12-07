using System.Numerics;
using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The kobold's rite of draconic power, server side (request 436; Races of the Dragon, "Kobold Life": Dragon Rite, Greater Dragon
/// Rite, the feat Draconic Power Storage; tabletop rules only). The player's client sends the request "kobold-rite"
/// {kind: "rite" | "greater", spell, gem}: with no kind it answers with the state, with one it begins the rite (conditions checked
/// again, nothing paid yet). "kobold-rite-abandon" gives it up. Both are answered with the "kobold-rite" notify (docs/NOTIFY.md).
/// <para>
/// The rite runs on the game clock: a fast (9 days; 3 days where the place the kobold stands in is 40 degrees Fahrenheit or hotter, OW_HEAT
/// from a trigger or zone; with <see cref="PnpRule.KoboldRiteFast"/> played, one game hour), then a 24 hour trance whose start needs a
/// Concentration check (DC 10, greater rite DC 20: a failed check starts the fast again). Fighting breaks either part, and moving or
/// leaving the area breaks the trance: the rite is cancelled (nothing was paid). At the end of the trance the gem (worth 100 gold,
/// greater rite 1000) is used up, 1 hit point (greater rite 3) is lost for good, the mark is set, and the rite is done.
/// </para>
/// <para>
/// The rite gives the chosen 1st-level sorcerer spell as a spell-like ability, once a day (3 with the feat of the table fork_koboldrite,
/// Label storage), made ready by resting (the daily meditation), caster level = character level. The greater rite gives +1 sorcerer
/// level for spell slots, spells known and caster level, through <see cref="ForkExtraCasterLevels.Providers"/>, nothing else of a level.
/// Each can be had once. Marks (creature ints): OW_KOBOLD_RITE (1 once done), OW_KOBOLD_RITE_GREATER (1), OW_KOBOLD_RITE_SPELL (the spell).
/// </para>
/// </summary>
public sealed class ForkKoboldRite : IWorldSystem
{
    public const string NotifyKind = "kobold-rite", Table = "fork_koboldrite";
    public const string DoneLocal = "OW_KOBOLD_RITE", GreaterLocal = "OW_KOBOLD_RITE_GREATER", SpellLocal = "OW_KOBOLD_RITE_SPELL",
        StageLocal = "OW_KOBOLD_RITE_STAGE", KindLocal = "OW_KOBOLD_RITE_KIND", GemLocal = "OW_KOBOLD_RITE_GEM", ProgressLocal = "OW_KOBOLD_RITE_HOURS";
    public const int RiteGem = 100, GreaterGem = 1000, TranceHours = 24, FastDays = 9, WarmFastDays = 3, WarmDegrees = 40, ExtraSpellLevel = 1, GemBase = 77, DefaultStorageFeat = 26682;
    public const int RiteDc = 10, GreaterDc = 20, GreaterMinHitDice = 6, RiteHp = 1, GreaterHp = 3, SpellRow = -2;

    /// <summary>Why a start was refused.</summary>
    public enum Refusal { None, Classic, Busy, Conditions }

    sealed class Watch { public long Ms; public Vector3 At; public uint Area; public string Json = ""; }

    readonly World _world;
    readonly Dictionary<uint, Watch> _watch = new();
    float _timer, _sync;

    static ForkKoboldRite()
    {
        ForkExtraCasterLevels.Providers.Add((w, c, cls) =>
            cls == NwRules.ClassSorcerer && c.Locals.Ints.Count > 0 && c.Locals.Ints.GetValueOrDefault(GreaterLocal) != 0
            && ForkRaceGaps.Tabletop(w) && CreatureRules.ClassLevel(c, cls) > 0 ? ExtraSpellLevel : 0);
    }

    public ForkKoboldRite(World world) { _world = world; }

    public int Order => 105;

    // ---------------------------------------------------------------------------------------------------- data

    public static bool Classic(World w) => !ForkRaceGaps.Tabletop(w);

    public static bool IsKobold(World w, Creature c) =>
        w.Resources.TwoDA("racialtypes").Get(c.Race, "Label").Contains("kobold", StringComparison.OrdinalIgnoreCase)
        || c.Subrace.Contains("kobold", StringComparison.OrdinalIgnoreCase)
        || ForkRaceOverlay.TraitRace(c) is >= 0 and var trait && w.Resources.TwoDA("racialtypes").Get(trait, "Label").Contains("kobold", StringComparison.OrdinalIgnoreCase);

    /// <summary>The feat row of the table (Label storage): Draconic Reservoir; <see cref="DefaultStorageFeat"/> (26682) when the table lacks it.</summary>
    public static int StorageFeat(World w)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Equals("storage", StringComparison.OrdinalIgnoreCase)) return t.GetInt(r, "Feat", DefaultStorageFeat);
        return DefaultStorageFeat;
    }

    public static bool HasRite(Creature c) => c.Locals.Ints.GetValueOrDefault(DoneLocal) != 0;
    public static bool HasGreater(Creature c) => c.Locals.Ints.GetValueOrDefault(GreaterLocal) != 0;

    /// <summary>0 not begun, 1 fasting, 2 in trance.</summary>
    public static int Stage(Creature c) => c.Locals.Ints.GetValueOrDefault(StageLocal);

    /// <summary>The hours of the fast: 9 days, 3 where it is 40 degrees Fahrenheit or hotter, 1 with the sub-rule.</summary>
    public static int FastHours(World w, Creature c)
    {
        if (w.Pnp(PnpRule.KoboldRiteFast)) return 1;
        bool warm = c.Area != null && ForkTerrain.Marked(c.Area, c.Position, ForkWeatherSystem.HeatLocal, lowest: true) >= WarmDegrees;
        return (warm ? WarmFastDays : FastDays) * 24;
    }

    static int GemValue(World w, Item i) => w.Inventory.Rules.GoldValue(i) / Math.Max(1, i.StackSize);

    /// <summary>Gems the character carries (base item gem), with the value of one.</summary>
    public static List<(Item Item, int Value)> Gems(World w, Creature c) =>
        w.Inventory.AllItems(c).Where(i => !i.IsDestroyed && i.BaseItem == GemBase && !c.Equipment.ContainsValue(i)).Select(i => (i, GemValue(w, i))).ToList();

    /// <summary>1st-level sorcerer spells the rite may give.</summary>
    public static List<(int Spell, string Name)> Spells(World w)
    {
        var list = new List<(int, string)>();
        var t = Spells2da(w);
        for (int s = 0; s < t.RowCount; s++)
        {
            if (!Game.Spells.SpellTable.Exists(w, s) || CreatureRules.SpellLevelForClass(w, NwRules.ClassSorcerer, s) != 1) continue;
            uint strref = uint.TryParse(t.Get(s, "Name"), out uint n) ? n : 0;
            list.Add((s, strref > 0 && w.Resources.TlkString(strref) is { Length: > 0 } name ? name : t.Get(s, "Label")));
        }
        return list;
    }

    static Aurora.Formats.TwoDA Spells2da(World w) => Game.Spells.SpellTable.Table(w);

    /// <summary>The conditions of one rite, each with whether it holds and what is lacking.</summary>
    public static List<(string Code, bool Ok, string Need)> Checks(World w, Creature c, bool greater, int spell = -1, Item? gem = null)
    {
        int need = greater ? GreaterGem : RiteGem;
        var list = new List<(string, bool, string)>
        {
            ("pnp", !Classic(w), "The rite is for the tabletop rules"),
            ("race", IsKobold(w, c), "Only a kobold can take the rite"),
            ("once", greater ? !HasGreater(c) : !HasRite(c), "Each rite can be taken only once"),
            ("gem", gem != null ? !gem.IsDestroyed && gem.BaseItem == GemBase && GemValue(w, gem) >= need
                : Gems(w, c).Any(g => g.Value >= need), $"A gem worth {need} gold"),
        };
        if (greater)
        {
            int feat = StorageFeat(w);
            list.Add(("rite", HasRite(c), "The Dragon Rite first"));
            list.Add(("hd", c.TotalLevel >= GreaterMinHitDice, $"{GreaterMinHitDice} Hit Dice"));
            list.Add(("sorcerer", CreatureRules.ClassLevel(c, NwRules.ClassSorcerer) > 0, "A level of sorcerer"));
            list.Add(("feat", feat >= 0 && CreatureRules.HasFeat(w, c, feat, ignoreUses: true), "The feat Draconic Power Storage"));
        }
        else
            list.Add(("spell", spell < 0 || Game.Spells.SpellTable.Exists(w, spell) && CreatureRules.SpellLevelForClass(w, NwRules.ClassSorcerer, spell) == 1, "A 1st-level sorcerer spell"));
        return list;
    }

    // ---------------------------------------------------------------------------------------------------- state

    public static Dictionary<string, object?> Describe(World w, Creature c)
    {
        var d = new Dictionary<string, object?>();
        if (Classic(w)) { d["stage"] = "classic"; return d; }
        int stage = Stage(c);
        d["stage"] = stage == 2 ? "trance" : stage == 1 ? "fasting" : "check";
        d["kobold"] = IsKobold(w, c);
        d["rite"] = HasRite(c);
        d["greater"] = HasGreater(c);
        d["spell"] = c.Locals.Ints.GetValueOrDefault(SpellLocal) - 1;
        d["fastOption"] = w.Pnp(PnpRule.KoboldRiteFast);
        d["fastHours"] = FastHours(w, c);
        d["tranceHours"] = TranceHours;
        if (stage != 0)
        {
            d["kind"] = c.Locals.Ints.GetValueOrDefault(KindLocal) == 2 ? "greater" : "rite";
            d["done"] = c.Locals.Ints.GetValueOrDefault(ProgressLocal) / 1000;
        }
        else
        {
            d["checks"] = new
            {
                rite = Checks(w, c, false).Select(k => new { code = k.Code, ok = k.Ok, need = k.Ok ? "" : k.Need }).ToList(),
                greater = Checks(w, c, true).Select(k => new { code = k.Code, ok = k.Ok, need = k.Ok ? "" : k.Need }).ToList(),
            };
            d["gems"] = Gems(w, c).Select(g => new { item = g.Item.Id, name = g.Item.Name, value = g.Value }).ToList();
            d["spells"] = Spells(w).Select(s => new { id = s.Spell, name = s.Name }).ToList();
        }
        return d;
    }

    public static void Send(World w, Creature c)
    {
        if (!c.HasPlayer) return;
        var data = Describe(w, c);
        if (w.System<ForkKoboldRite>()._watch.TryGetValue(c.Id, out var seen)) seen.Json = JsonSerializer.Serialize(data);
        w.Output?.Notify(NotifyKind, c, data, c);
    }

    // ---------------------------------------------------------------------------------------------------- actions

    /// <summary>Begins the rite when every condition holds (nothing is paid yet).</summary>
    public static Refusal Start(World w, Creature c, bool greater, int spell, uint gem)
    {
        if (Classic(w)) return Refusal.Classic;
        if (Stage(c) != 0 || c.IsDead || c.Area == null) return Refusal.Busy;
        var item = gem != GameObject.InvalidId ? w.Get<Item>(gem) : null;
        if (item == null || !w.Inventory.AllItems(c).Contains(item) || Checks(w, c, greater, greater ? -1 : spell, item).Any(k => !k.Ok)
            || !greater && !Game.Spells.SpellTable.Exists(w, spell)) return Refusal.Conditions;
        c.Locals.Ints[StageLocal] = 1;
        c.Locals.Ints[KindLocal] = greater ? 2 : 1;
        c.Locals.Ints[GemLocal] = (int)item.Id;
        c.Locals.Ints[ProgressLocal] = 0;
        if (!greater) c.Locals.Ints[SpellLocal] = spell + 1;
        foreach (var name in new[] { StageLocal, KindLocal, GemLocal, ProgressLocal, SpellLocal }) c.Locals.Touch(name);
        w.System<ForkKoboldRite>()._watch.Remove(c.Id);
        return Refusal.None;
    }

    /// <summary>Gives the rite up (nothing was paid).</summary>
    public static bool Abandon(World w, Creature c)
    {
        if (Stage(c) == 0) return false;
        Clear(c, keepSpell: HasRite(c));
        w.System<ForkKoboldRite>()._watch.Remove(c.Id);
        return true;
    }

    static void Clear(Creature c, bool keepSpell)
    {
        foreach (var name in new[] { StageLocal, KindLocal, GemLocal, ProgressLocal }) { c.Locals.Ints.Remove(name); c.Locals.Touch(name); }
        if (!keepSpell) { c.Locals.Ints.Remove(SpellLocal); c.Locals.Touch(SpellLocal); }
    }

    /// <summary>Request 687 M: a rite under way ends now as a finished trance does (it still needs its gem).</summary>
    public bool FinishNow(Creature c)
    {
        if (Stage(c) == 0) return false;
        Finish(c);
        return true;
    }

    /// <summary>The trance is over: pays the gem and the hit points, marks the rite done.</summary>
    void Finish(Creature c)
    {
        bool greater = c.Locals.Ints.GetValueOrDefault(KindLocal) == 2;
        var gem = _world.Get<Item>((uint)c.Locals.Ints.GetValueOrDefault(GemLocal));
        bool pays = gem != null && !gem.IsDestroyed && _world.Inventory.AllItems(c).Contains(gem) && GemValue(_world, gem) >= (greater ? GreaterGem : RiteGem);
        if (!pays || Checks(_world, c, greater, -1, gem).Any(k => !k.Ok && k.Code != "spell"))
        {
            Clear(c, keepSpell: HasRite(c));
            _world.Output?.SendMessage(c, "The rite fails: you no longer have what it needs.");
            Send(_world, c);
            return;
        }
        if (gem!.StackSize > 1) { gem.StackSize--; _world.MarkChanged(gem); }
        else _world.Inventory.DestroyItem(gem);
        c.HitPointOffset -= greater ? GreaterHp : RiteHp;
        CreatureRules.SyncHitPoints(_world, c);
        c.Locals.Ints[greater ? GreaterLocal : DoneLocal] = 1;
        c.Locals.Touch(greater ? GreaterLocal : DoneLocal);
        Clear(c, keepSpell: true);
        _world.System<ForkKoboldRite>()._watch.Remove(c.Id);
        _world.MarkChanged(c);
        Sync(c);
        _world.Output?.SendMessage(c, greater ? "The Greater Dragon Rite is complete." : "The Dragon Rite is complete.");
        Send(_world, c);
    }

    // ---------------------------------------------------------------------------------------------------- the ability

    /// <summary>Brings the creature's rite ability in line with its marks: one entry a day, three with the feat; none under classic rules.</summary>
    public void Sync(Creature c)
    {
        if (c.IsDestroyed) return;
        int spell = c.Locals.Ints.GetValueOrDefault(SpellLocal) - 1;
        bool on = !Classic(_world) && HasRite(c) && spell >= 0 && Game.Spells.SpellTable.Exists(_world, spell);
        if (!on && !c.SpellAbilities.Any(a => a.TableRow == SpellRow)) return;
        int feat = StorageFeat(_world);
        int uses = on ? (feat >= 0 && c.TotalLevel >= 3 && IsKobold(_world, c) && CreatureRules.HasFeat(_world, c, feat, ignoreUses: true) ? 3 : 1) : 0;
        int level = Math.Max(1, c.TotalLevel);
        var have = c.SpellAbilities.Where(a => a.TableRow == SpellRow).ToList();
        bool changed = false;
        foreach (var a in have)
        {
            if (a.Spell != spell || a.CasterLevel != level) changed = true;
            a.Spell = spell; a.CasterLevel = level;
        }
        for (int i = have.Count - 1; i >= uses; i--) { c.SpellAbilities.Remove(have[i]); changed = true; }
        for (int i = have.Count; i < uses; i++) { c.SpellAbilities.Add(new SpellAbility { Spell = spell, CasterLevel = level, TableRow = SpellRow, Ready = true }); changed = true; }
        if (changed) _world.MarkChanged(c);
    }

    // ---------------------------------------------------------------------------------------------------- time

    public void Step(float dt)
    {
        if ((_sync -= dt) <= 0)
        {
            _sync = 2f;
            foreach (var c in _world.AllObjects.OfType<Creature>().ToList())
                if (!c.IsDestroyed && c.Locals.Ints.Count > 0 && (c.Locals.Ints.ContainsKey(SpellLocal) || c.SpellAbilities.Any(a => a.TableRow == SpellRow))) Sync(c);
        }
        _timer -= dt;
        if (_timer > 0 || _world.Output == null) return;
        _timer = 1f;
        var live = new HashSet<uint>();
        foreach (var pc in _world.ConnectedPCs.ToList())
        {
            if (pc.IsDestroyed || pc.IsDMAvatar || !pc.HasPlayer || Stage(pc) == 0) continue;
            live.Add(pc.Id);
            Tick(pc);
        }
        foreach (var id in _watch.Keys.ToList()) if (!live.Contains(id)) _watch.Remove(id);
    }

    void Cancel(Creature c, string why)
    {
        Clear(c, keepSpell: HasRite(c));
        _watch.Remove(c.Id);
        _world.Output?.SendMessage(c, why);
        Send(_world, c);
    }

    /// <summary>One look at a character whose rite runs: the game time that passed counts, or the rite is broken.</summary>
    public void Tick(Creature c)
    {
        if (Stage(c) == 0) return;
        if (Classic(_world)) { Cancel(c, "The rite is broken."); return; }
        long now = _world.Clock.TotalMs;
        bool fresh = !_watch.TryGetValue(c.Id, out var s);
        s ??= _watch[c.Id] = new Watch { Ms = now, At = c.Position, Area = c.Area?.Id ?? 0 };
        long passed = Math.Max(0, now - s.Ms);
        s.Ms = now;
        if (c.IsDead || c.Area == null) return;
        bool moved = !fresh && (c.Area.Id != s.Area || Vector3.Distance(c.Position, s.At) > 0.75f);
        int stage = Stage(c);
        if (_world.System<SkillSystem>().InCombat(c)) { Cancel(c, "The rite is broken by the fight."); return; }
        if (stage == 2 && moved) { Cancel(c, "The trance is broken: the rite is lost."); return; }
        s.At = c.Position; s.Area = c.Area.Id;
        bool greater = c.Locals.Ints.GetValueOrDefault(KindLocal) == 2;
        long total = c.Locals.Ints.GetValueOrDefault(ProgressLocal) + passed * 1000 / Math.Max(1, _world.Clock.HourMs);
        if (stage == 1)
        {
            if (total >= FastHours(_world, c) * 1000L)
            {
                c.Locals.Ints[ProgressLocal] = 0;
                var roll = _world.System<SkillSystem>().Check(c, SkillIds.Concentration, greater ? GreaterDc : RiteDc);
                if (roll.Success) c.Locals.Ints[StageLocal] = 2;
                else _world.Output?.SendMessage(c, "You cannot gather your mind: the fast must begin again.");
                c.Locals.Touch(StageLocal); c.Locals.Touch(ProgressLocal);
                Send(_world, c);
                return;
            }
        }
        else if (total >= TranceHours * 1000L) { Finish(c); return; }
        c.Locals.Ints[ProgressLocal] = (int)Math.Min(int.MaxValue, total);
        c.Locals.Touch(ProgressLocal);
        if (JsonSerializer.Serialize(Describe(_world, c)) != s.Json) Send(_world, c);
    }

    // ---------------------------------------------------------------------------------------------------- requests

    [ClientRequest(NotifyKind)]
    static void Ask(Request r)
    {
        string kind = r.Str("kind");
        if (kind.Length == 0) { Send(r.World, r.Player); return; }
        bool greater = kind.Equals("greater", StringComparison.OrdinalIgnoreCase);
        if (!greater && !kind.Equals("rite", StringComparison.OrdinalIgnoreCase)) { Send(r.World, r.Player); return; }
        if (Start(r.World, r.Player, greater, r.Int("spell", -1), (uint)r.Int("gem", -1)) != Refusal.None)
            r.World.Output?.SendMessage(r.Player, "You can't begin the rite.");
        Send(r.World, r.Player);
    }

    [ClientRequest("kobold-rite-abandon")]
    static void AbandonIt(Request r)
    {
        Abandon(r.World, r.Player);
        Send(r.World, r.Player);
    }
}
