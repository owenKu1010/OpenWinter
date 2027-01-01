using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Spells;
using OpenWinter.Game.WorldObjects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Aboleth glyphs (request 653; Lords of Madness p.22). A glyph is a placeable tagged <see cref="Tag"/>, saved with its area, that a rogue can find
/// with Search and suppress with Disable Device (the game's own trap rules, DC 25 + spell level).
/// <list type="bullet">
/// <item>A plain glyph stores a spell as a spell glyph of warding does: an enemy that is not an aboleth coming within 5 feet has it cast on it,
/// and the glyph is ready again a minute later.</item>
/// <item>A master glyph (<see cref="Table"/>: Label Name Radius CL Price MakeSpells Effect, optional DC and Appearance) works on whoever stands in
/// it. Effect: DROWN (an air breather that fails Fortitude drowns: 0 hit points, then -1, then death; healing above 0 or a Heal check of 15
/// ends it), ENFEEBLE (Will, or -6 Strength, Dexterity and Constitution, 1d4 rounds past the edge), LAW (nonlawful: -1 attack, damage and
/// saves), GLORY (the slaves of aboleths: +2 morale Strength, Constitution and Will;
/// one that attacks another takes 10d6 force, Reflex half, and loses the glyph until it comes in again), SLIME (-4 on saves against aboleth slime), EXTEND
/// (aboleths inside get <see cref="ExtendLocal"/> = 1 for the scripts that enslave). All but GLORY and EXTEND spare aboleths.</item>
/// <item>Dispelling or Disable Device suppresses a glyph for a minute; only Mordenkainen's disjunction or breaking it destroys it.</item>
/// </list>
/// Tabletop rules only.
/// </summary>
public sealed class ForkAbolethGlyph : IWorldSystem
{
    public const string Tag = "OW_ABGLYPH", Table = "fork_abolethglyph", EffectTagPrefix = "OW_ABG_";
    public const string LabelLocal = "OW_ABGLYPH_LABEL", SpellLocal = "OW_ABGLYPH_SPELL", LevelLocal = "OW_ABGLYPH_CL", DcLocal = "OW_ABGLYPH_DC",
        MakerLocal = "OW_ABGLYPH_MAKER", ReadyLocal = "OW_ABGLYPH_READY", SuppressedLocal = "OW_ABGLYPH_OFF";
    public const string AbolethLocal = "OW_ABOLETH", DrownLocal = "OW_GLYPH_DROWN", DrownNextLocal = "OW_GLYPH_DROWN_NEXT", ExtendLocal = "OW_GLYPH_EXTEND";
    public const int AbolethRace = 292, DefaultAppearance = 157, HitPointsOfStone = 60, Disjunction = 122;
    static readonly int[] Dispels = { 94, 41, 67 };
    const float Foot = 0.3048f, Minute = 60f, Round = 6f;

    readonly World _world;
    float _clock;
    /// <summary>Who stands in which master glyph (it saves once on the way in).</summary>
    readonly HashSet<(uint Glyph, uint Creature)> _inside = new(), _betrayed = new();

    public ForkAbolethGlyph(World world) { _world = world; }

    public int Order => 61;

    public static bool IsAboleth(Creature c) => c.IsRace(AbolethRace) || c.Locals.Ints.GetValueOrDefault(AbolethLocal) != 0;

    // ------------------------------------------------------------------ making one

    static int Row(World w, string label)
    {
        var t = w.Resources.TwoDA(Table);
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Trim().Equals(label.Trim(), StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static string Cell(World w, int row, string column)
    {
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || Array.IndexOf(t.Columns, column) < 0) return "";
        return t.Get(row, column).Trim() is var s && s != "****" ? s : "";
    }

    static int Number(World w, int row, string column, int otherwise) => int.TryParse(Cell(w, row, column), out int n) ? n : otherwise;

    /// <summary>A plain glyph holding <paramref name="spell"/>. Null: no such spell or place, or the classic rules.</summary>
    public static Placeable? Create(World w, Location at, Creature? maker, int spell, int casterLevel)
    {
        if (w.ClassicRules || spell < 0 || SpellTable.Get(w, spell, "ImpactScript").Length == 0) return null;
        int level = int.TryParse(SpellTable.Get(w, spell, "Innate"), out int innate) ? innate : 1;
        int dc = 10 + level + (maker == null ? 0 : Math.Max(0, CreatureRules.AbilityModifier(w, maker, NwRules.AbilityCha)));
        var p = Put(w, at, maker, "底栖魔鱼符印", DefaultAppearance, 25 + level);
        if (p == null) return null;
        p.Locals.Ints[SpellLocal] = spell;
        p.Locals.Ints[LevelLocal] = Math.Max(1, casterLevel);
        p.Locals.Ints[DcLocal] = dc;
        return p;
    }

    /// <summary>The master glyph the table calls <paramref name="label"/>. Null: no such row or place, or the classic rules.</summary>
    public static Placeable? CreateMaster(World w, Location at, Creature? maker, string label)
    {
        int row = Row(w, label);
        if (w.ClassicRules || row < 0) return null;
        string name = Cell(w, row, "Name") is { Length: > 0 } n ? n : Cell(w, row, "Label");
        var p = Put(w, at, maker, name, Number(w, row, "Appearance", DefaultAppearance), 34);   // PHB glyph DC 25 + the 9th level a master glyph's craft amounts to
        if (p == null) return null;
        p.Locals.Strings[LabelLocal] = Cell(w, row, "Label");
        return p;
    }

    static Placeable? Put(World w, Location at, Creature? maker, string name, int appearance, int trapDc)
    {
        if (w.Get(at.Area) is not Areas.Area area) return null;
        var p = new Placeable { Tag = Tag, Name = new Aurora.Formats.LocString(name), Appearance = appearance, Static = false, HitPoints = HitPointsOfStone, CurrentHitPoints = HitPointsOfStone };
        p.Template.SetInt("Appearance", appearance);
        int trap0 = -1;
        if (maker != null)
        {
            p.Locals.Ints[MakerLocal] = unchecked((int)maker.Id);
            trap0 = w.Factions.FactionOf(maker) ?? maker.Faction;
        }
        var trap = (ITrappable)p;
        trap.IsTrapped = true;
        trap.TrapBaseType = 255;                    // no trap script: the glyph's own rules are all it does
        trap.TrapDetectDCValue = trapDc;
        trap.TrapDisarmDCValue = trapDc;
        trap.Trap.OneShot = false;
        trap.Trap.Recoverable = false;
        if (trap0 >= 0) trap.Trap.Faction = trap0;
        w.Register(p);
        w.AddToArea(p, area, at.Position, GameObject.BearingFor(at.FacingDegrees * MathF.PI / 180f), exact: true, enterEvent: false);
        return p;
    }

    public static IEnumerable<Placeable> Glyphs(Areas.Area area) =>
        area.Objects.OfType<Placeable>().Where(p => !p.IsDestroyed && p.Tag == Tag && p.CurrentHitPoints > 0);

    static Creature? Maker(World w, Placeable p) => p.Locals.Ints.TryGetValue(MakerLocal, out int id) ? w.Get(unchecked((uint)id)) as Creature : null;

    static float Flat(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Y), new(b.X, b.Y));

    public static bool Suppressed(World w, Placeable p) => p.Locals.Floats.GetValueOrDefault(SuppressedLocal) > w.RuleTime;

    /// <summary>Off for a minute (dispelled or disabled).</summary>
    public static void Suppress(World w, Placeable p) => p.Locals.Floats[SuppressedLocal] = (float)w.RuleTime + Minute;

    /// <summary>A spell's EventSpellCastAt reached something: disjunction ends a glyph, a dispel puts it out for a minute.</summary>
    public static void SpellLanded(World w, GameObject target, int spell)
    {
        if (target is not Placeable { Tag: Tag } p || p.IsDestroyed) return;
        if (spell == Disjunction) w.Destroy(p);
        else if (Array.IndexOf(Dispels, spell) >= 0) Suppress(w, p);
    }

    /// <summary>What a slime glyph adds to the DC of aboleth slime against this creature.</summary>
    public static int SlimePenalty(World w, Creature c) => !IsAboleth(c) && Standing(w, c, "SLIME") ? 4 : 0;

    static bool Standing(World w, Creature c, string effect) => c.Area is { } area && Glyphs(area).Any(p =>
        !Suppressed(w, p) && p.Locals.Strings.TryGetValue(LabelLocal, out var label) && Row(w, label) is >= 0 and var row
        && Cell(w, row, "Effect").Equals(effect, StringComparison.OrdinalIgnoreCase) && Flat(p.Position, c.Position) <= Number(w, row, "Radius", 20) * Foot);

    /// <summary>A Heal check of 15 on one drowning from a glyph clears its lungs. False when it fails or there is nothing to treat.</summary>
    public static bool TreatDrowning(World w, Creature healer, Creature target)
    {
        if (!target.Locals.Ints.ContainsKey(DrownLocal) || !CreatureRules.SkillCheck(w, healer, SkillIds.Heal, 15)) return false;
        EndDrowning(w, target);
        if (HitPoints.Current(target) < 0) target.CurrentHitPoints -= HitPoints.Current(target);
        return true;
    }

    static void EndDrowning(World w, Creature c)
    {
        c.Locals.Ints.Remove(DrownLocal);
        c.Locals.Floats.Remove(DrownNextLocal);
        c.Locals.Ints.Remove(CreatureRules.LocalDrowning);
    }

    // ------------------------------------------------------------------ the step

    public void Step(float dt)
    {
        _clock += dt;
        if (_clock < 1f) return;
        _clock = 0f;
        if (_world.ClassicRules) return;
        var now = _world.RuleTime;
        var standing = new HashSet<(uint, uint)>();
        var wanted = new Dictionary<Creature, HashSet<string>>();
        foreach (var area in _world.Areas.ToList())
        {
            var creatures = area.Objects.OfType<Creature>().ToList();
            foreach (var c in creatures)
            {
                if (c.Locals.Ints.ContainsKey(DrownLocal)) StepDrowning(c);
                if (c.Effects.Any(e => e.Tag.StartsWith(EffectTagPrefix, StringComparison.Ordinal)) || c.Locals.Ints.ContainsKey(ExtendLocal)) wanted.TryAdd(c, new());
            }
            foreach (var p in Glyphs(area).ToList())
            {
                var trap = (ITrappable)p;
                if (!trap.IsTrapped)                                    // disabled: off for a minute, then it is back
                {
                    if (p.Locals.Floats.GetValueOrDefault(SuppressedLocal) == 0) Suppress(_world, p);
                    else if (!Suppressed(_world, p)) { trap.IsTrapped = true; p.Locals.Floats.Remove(SuppressedLocal); }
                }
                if (Suppressed(_world, p)) continue;
                if (p.Locals.Strings.TryGetValue(LabelLocal, out var label))
                {
                    int row = Row(_world, label);
                    if (row < 0) continue;
                    float reach = Number(_world, row, "Radius", 20) * Foot;
                    string effect = Cell(_world, row, "Effect").ToUpperInvariant();
                    foreach (var c in creatures.Where(c => !c.IsDead && Flat(p.Position, c.Position) <= reach))
                    {
                        bool entering = !_inside.Contains((p.Id, c.Id));
                        standing.Add((p.Id, c.Id));
                        if (!wanted.TryGetValue(c, out var set)) wanted[c] = set = new();
                        Work(p, c, effect, row, entering, set);
                    }
                }
                else if (p.Locals.Floats.GetValueOrDefault(ReadyLocal) <= now) Spring(p, creatures);
            }
        }
        _inside.Clear();
        _inside.UnionWith(standing);
        foreach (var (c, set) in wanted) Leave(c, set);
    }

    void Spring(Placeable p, List<Creature> creatures)
    {
        var maker = Maker(_world, p);
        foreach (var c in creatures)
        {
            if (c.IsDead || IsAboleth(c) || c == maker || Flat(p.Position, c.Position) > 5 * Foot + 0.5f) continue;
            if (maker != null ? !_world.Factions.IsEnemy(maker, c) : !WorldObjects.TrapSystem.IsPlayerSide(_world, c)) continue;   // a lair glyph with no maker waits for the party
            if (c.Actions.Count > 0 && c.Actions[0] is UseSkillAction { Skill: SkillIds.DisableTrap } a && a.Target == p.Id) continue;   // the one at work on it
            var at = new Location(p.Area!.Id, p.Position, 0);
            ForkCastAs.Cast(_world, p, p.Locals.Ints.GetValueOrDefault(SpellLocal), c, at, p.Locals.Ints.GetValueOrDefault(LevelLocal), dc: p.Locals.Ints.GetValueOrDefault(DcLocal));
            p.Locals.Floats[ReadyLocal] = (float)_world.RuleTime + Minute;
            return;
        }
    }

    void Work(Placeable p, Creature c, string effect, int row, bool entering, HashSet<string> set)
    {
        string tag = EffectTagPrefix + effect;
        bool aboleth = IsAboleth(c);
        switch (effect)
        {
            case "DROWN":
                if (aboleth || !entering || c.Locals.Ints.ContainsKey(DrownLocal) || !CreatureRules.NeedsBreath(_world, c) || CreatureRules.BreathesWater(_world, c)) return;
                if (CreatureRules.RollSpellSave(_world, c, NwRules.SaveFort, Number(_world, row, "DC", 19), NwRules.SaveTypeAll, p, -1) != 0) return;
                c.Locals.Ints[DrownLocal] = 1;
                c.Locals.Floats[DrownNextLocal] = (float)_world.RuleTime;
                StepDrowning(c);
                return;
            case "ENFEEBLE":
                if (aboleth) return;
                set.Add(tag);
                if (entering && !c.Effects.Any(e => e.Tag == tag) && CreatureRules.RollSpellSave(_world, c, NwRules.SaveWill, Number(_world, row, "DC", 16), NwRules.SaveTypeAll, p, -1) == 0)
                    foreach (int ability in new[] { NwRules.AbilityStr, NwRules.AbilityDex, NwRules.AbilityCon })
                        Lay(c, tag, "ABILITY_DECREASE", ability, 6);
                else Hold(c, tag);
                return;
            case "LAW":
                if (aboleth || CreatureRules.LawChaos(c.LawfulChaotic) == NwRules.AlignLawful) return;
                set.Add(tag);
                if (c.Effects.Any(e => e.Tag == tag)) return;
                Lay(c, tag, "ATTACK_DECREASE", 1, 0);
                Lay(c, tag, "DAMAGE_DECREASE", 1, EffectConstants.Of(_world)["DAMAGE_TYPE_BLUDGEONING"]);
                Lay(c, tag, "SAVING_THROW_DECREASE", NwRules.SaveAll, 1, NwRules.SaveTypeAll);
                return;
            case "GLORY":
                if (!Slave(c)) return;
                if (_betrayed.Contains((p.Id, c.Id)) && !entering) return;         // lost until it leaves and comes back
                _betrayed.Remove((p.Id, c.Id));
                if (c.Actions.Count > 0 && c.Actions[0] is Combat.AttackAction blow && _world.Get(blow.Target) is Creature other && other != c && Slave(other))
                {
                    Punish(p, c, Number(_world, row, "DC", 16));
                    _betrayed.Add((p.Id, c.Id));
                    return;
                }
                set.Add(tag);
                if (c.Effects.Any(e => e.Tag == tag)) return;
                Lay(c, tag, "ABILITY_INCREASE", NwRules.AbilityStr, 2);
                Lay(c, tag, "ABILITY_INCREASE", NwRules.AbilityCon, 2);
                Lay(c, tag, "SAVING_THROW_INCREASE", NwRules.SaveWill, 2, NwRules.SaveTypeAll);
                return;
            case "EXTEND":
                if (!aboleth) return;
                set.Add(ExtendLocal);
                c.Locals.Ints[ExtendLocal] = 1;
                return;
        }
    }

    bool Slave(Creature c) => _world.Get(c.Master) is Creature master && IsAboleth(master);

    /// <summary>A slave that turns on another inside a glory glyph: 10d6 force, Reflex for half.</summary>
    void Punish(Placeable p, Creature c, int dc)
    {
        int amount = 0;
        for (int i = 0; i < 10; i++) amount += Random.Shared.Next(1, 7);
        if (CreatureRules.RollSpellSave(_world, c, NwRules.SaveReflex, dc, NwRules.SaveTypeAll, p, -1) != 0) amount /= 2;
        HitPoints.Damage(_world, c, p.Id, new Dictionary<int, int> { [8] = amount }, 0);   // DAMAGE_TYPE_MAGICAL: force
    }

    void Lay(Creature c, string tag, string type, params int[] ints)
    {
        var k = EffectConstants.Of(_world);
        var e = new Effect { Type = k["EFFECT_TYPE_" + type], SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = tag };
        for (int i = 0; i < ints.Length && i < e.Ints.Length; i++) e.Ints[i] = ints[i];
        _world.System<EffectSystem>().Apply(e, k.Permanent, c, 0);
    }

    /// <summary>Back inside before the lingering rounds ran out: the effect lasts as long as it stands there again.</summary>
    void Hold(Creature c, string tag)
    {
        var k = EffectConstants.Of(_world);
        var lingering = c.Effects.Where(e => e.Tag == tag && e.DurationType == k.Temporary).ToList();
        if (lingering.Count == 0) return;
        var sys = _world.System<EffectSystem>();
        foreach (var e in lingering) { sys.RemoveOnly(c, e); Lay(c, tag, "ABILITY_DECREASE", e.Ints[0], e.Ints[1]); }
    }

    /// <summary>Takes off what the glyphs it has left gave; the enfeeblement lingers 1d4 rounds.</summary>
    void Leave(Creature c, HashSet<string> keep)
    {
        if (!keep.Contains(ExtendLocal)) c.Locals.Ints.Remove(ExtendLocal);
        var k = EffectConstants.Of(_world);
        var sys = _world.System<EffectSystem>();
        var gone = c.Effects.Where(e => e.Tag.StartsWith(EffectTagPrefix, StringComparison.Ordinal) && !keep.Contains(e.Tag) && e.DurationType == k.Permanent).ToList();
        if (gone.Count == 0) return;
        float linger = Random.Shared.Next(1, 5) * Round;
        foreach (var e in gone)
        {
            sys.RemoveOnly(c, e);
            if (e.Tag != EffectTagPrefix + "ENFEEBLE") continue;
            var later = new Effect { Type = e.Type, SubType = e.SubType, Creator = e.Creator, SpellId = -1, Tag = e.Tag };
            Array.Copy(e.Ints, later.Ints, Math.Min(e.Ints.Length, later.Ints.Length));
            sys.Apply(later, k.Temporary, c, linger);
        }
    }

    void StepDrowning(Creature c)
    {
        int stage = c.Locals.Ints.GetValueOrDefault(DrownLocal);
        if (c.IsDead || stage > 1 && HitPoints.Current(c) > 0) { EndDrowning(_world, c); return; }   // healed above 0: it coughs the water up
        if (c.Locals.Floats.GetValueOrDefault(DrownNextLocal) > _world.RuleTime) return;
        c.Locals.Ints[CreatureRules.LocalDrowning] = stage - 1;
        c.Locals.Ints[DrownLocal] = stage + 1;
        c.Locals.Floats[DrownNextLocal] = (float)_world.RuleTime + Round;
        _world.System<SwimmingSystem>().Drown(c, "水灌满了你的肺！");
    }

    // ------------------------------------------------------------------ scripts

    /// <summary>AbolethGlyphCreate (push maker, place, spell row, caster level): pops the glyph.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "AbolethGlyphCreate")]
    static void CreateCall(Nwnx.NwnxCall n)
    {
        int level = n.PopInt();
        int spell = n.PopInt();
        var at = n.PopLocation();
        var maker = n.PopObject<Creature>();
        n.PushObject(Create(n.World, at, maker, spell, level)?.Id ?? GameObject.InvalidId);
    }

    /// <summary>AbolethGlyphMaster (push maker, place, the label of fork_abolethglyph): pops the glyph.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "AbolethGlyphMaster")]
    static void MasterCall(Nwnx.NwnxCall n)
    {
        string label = n.PopString();
        var at = n.PopLocation();
        var maker = n.PopObject<Creature>();
        n.PushObject(CreateMaster(n.World, at, maker, label)?.Id ?? GameObject.InvalidId);
    }
}
