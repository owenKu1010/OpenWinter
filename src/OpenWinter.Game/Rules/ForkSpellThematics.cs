using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Requests;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 686, both rule sets: the feat Spell Thematics (Player's Guide to Faerun p.44), found by its feat.2da LABEL
/// <see cref="Label"/>. Spellcraft to identify or counter its owner's spells is 4 harder; one chosen spell of each level
/// (creature int OW_THEME_SPELL_0..9, spells.2da row + 1, fixed once chosen) is cast at +1 caster level, not from items.
/// Request 688: the look of its spells is chosen in three parts from fork_spellfx.2da (Slot CAST/PROJ/IMPACT, Label Name Head
/// Hand Ground CastHand Model Sound Vfx; creature ints OW_THEME_CAST, _PROJ, _IMPACT, row + 1, 0 the spell's own):
/// CAST replaces the conjuring effects (and a vca_out* release), PROJ the projectile's model and sound, IMPACT adds a visual
/// effect at the target. fork_spelltheme.2da (Label Name Cast Proj Impact) holds ready-made sets. Client requests
/// thematic-list and thematic-set {spell}, {slot, row} or {theme}, answered by the notice <see cref="Notice"/>.
/// </summary>
public static class ForkSpellThematics
{
    public const string Label = "ZH_SpellThematics", Table = "fork_spelltheme", Notice = "thematic-state";
    public const string SpellLocal = "OW_THEME_SPELL_", Parts = "fork_spellfx";
    public const int Cast = 0, Projectile = 1, Impact = 2;
    public static readonly string[] Slots = ["cast", "proj", "impact"];
    public static readonly string[] SlotLocals = ["OW_THEME_CAST", "OW_THEME_PROJ", "OW_THEME_IMPACT"];
    public const int Harder = 4;

    static readonly ConditionalWeakTable<TwoDA, StrongBox<int>> Rows = new();

    static int Feat(World w) => Rows.GetValue(w.Resources.TwoDA("feat"), t =>
    {
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "LABEL").Equals(Label, StringComparison.OrdinalIgnoreCase)) return new StrongBox<int>(r);
        return new StrongBox<int>(-1);
    }).Value;

    public static bool Has(World w, GameObject? o) =>
        o is Creature c && Feat(w) is >= 0 and var feat && CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    /// <summary>What identifying or countering this caster's spell adds to the Spellcraft DC.</summary>
    public static int Dc(World w, GameObject? caster) => Has(w, caster) ? Harder : 0;

    /// <summary>The chosen spell of that level, or -1.</summary>
    public static int Chosen(Creature c, int level) => c.Locals.Ints.GetValueOrDefault(SpellLocal + level) - 1;

    /// <summary>+1 when the spell (or the radial master it belongs to) is one of the chosen ones.</summary>
    public static int Bonus(World w, Creature c, int spell)
    {
        if (spell < 0 || !Has(w, c)) return 0;
        int master = SpellTable.Table(w).GetInt(spell, "Master", -1);
        for (int level = 0; level <= 9; level++)
            if (Chosen(c, level) is >= 0 and var chosen && (chosen == spell || chosen == master)) return 1;
        return 0;
    }

    static bool Fits(World w, int row, int slot) =>
        row >= 0 && w.Resources.TwoDA(Parts).Get(row, "Slot").Equals(Slots[slot], StringComparison.OrdinalIgnoreCase);

    /// <summary>The fork_spellfx row the creature's spells take for that part, or -1 (its own look).</summary>
    public static int Part(World w, Creature c, int slot)
    {
        int row = c.Locals.Ints.GetValueOrDefault(SlotLocals[slot]) - 1;
        return Fits(w, row, slot) && Has(w, c) ? row : -1;
    }

    /// <summary>The part's cell in place of the spell's own value; the spell's own when the creature chose nothing or the cell is empty.</summary>
    public static string Look(World w, Creature? c, int slot, string column, string own) =>
        c != null && Part(w, c, slot) is >= 0 and var row && w.Resources.TwoDA(Parts).Get(row, column) is { Length: > 0 } v ? v : own;

    /// <summary>The impact part: its visual effect once more on the creature aimed at, else at the spot.</summary>
    public static void Hit(World w, Creature c, GameObject? target, Location at)
    {
        int row = Part(w, c, Impact);
        if (row < 0 || w.Resources.TwoDA(Parts).GetInt(row, "Vfx", -1) is not (>= 0 and var vfx)) return;
        var k = EffectConstants.Of(w);
        var effect = new Effect { Type = k.VisualEffect, Creator = c.Id };
        effect.Ints[0] = vfx;
        effect.Floats[0] = 1;
        if (target is Creature hit) w.System<EffectSystem>().Apply(effect, k.Instant, hit, 0);
        else if (w.Get(at.Area) != null) w.System<EffectSystem>().ApplyAtLocation(effect, k.Instant, at, 0);
    }

    /// <summary>The model a missile a spell script draws itself (a visual effect of the projectile kind) should fly as, or null.</summary>
    public static string? Missile(World w, uint creator) =>
        w.Get(creator) is Creature c && (c.LastSpell?.CastItem ?? GameObject.InvalidId) == GameObject.InvalidId
        && Look(w, c, Projectile, "Model", "") is { Length: > 0 } model ? model : null;

    /// <summary>The spells the creature knows (spellbook and prepared), by their own level.</summary>
    public static SortedSet<int>[] Known(World w, Creature c)
    {
        var levels = Enumerable.Range(0, 10).Select(_ => new SortedSet<int>()).ToArray();
        foreach (var cc in c.Classes)
        {
            foreach (int spell in cc.KnownSpells.SelectMany(l => l).Concat(cc.Memorized.SelectMany(l => l).Select(m => (int)m.Spell)))
                if (CreatureRules.SpellLevelFor(w, c, cc.Class, spell) is >= 0 and <= 9 and var level) levels[level].Add(spell);
        }
        return levels;
    }

    /// <summary>Chooses the spell for its level. Null when done, else why not (player text).</summary>
    public static string? ChooseSpell(World w, Creature c, int spell)
    {
        if (!Has(w, c)) return "你没有“法术专旨”专长。";
        var known = Known(w, c);
        for (int level = 0; level <= 9; level++)
        {
            if (!known[level].Contains(spell)) continue;
            if (Chosen(c, level) >= 0) continue;
            c.Locals.Ints[SpellLocal + level] = spell + 1;
            c.Locals.Touch(SpellLocal + level);
            return null;
        }
        return known.Any(l => l.Contains(spell)) ? "这一环已经选定了专旨法术。" : "你不会这个法术。";
    }

    /// <summary>Chooses one part of the look (a fork_spellfx row of that slot; -1 the spell's own). Null when done, else why not.</summary>
    public static string? ChoosePart(World w, Creature c, int slot, int row)
    {
        if (!Has(w, c)) return "你没有“法术专旨”专长。";
        if (slot < 0 || slot >= Slots.Length || row >= 0 && !Fits(w, row, slot)) return "没有这种外观。";
        c.Locals.Ints[SlotLocals[slot]] = Math.Max(0, row + 1);
        c.Locals.Touch(SlotLocals[slot]);
        return null;
    }

    /// <summary>Takes a ready-made set (a fork_spelltheme row; -1 all three back to the spell's own).</summary>
    public static string? ChooseTheme(World w, Creature c, int row)
    {
        if (!Has(w, c)) return "你没有“法术专旨”专长。";
        var t = w.Resources.TwoDA(Table);
        if (row >= t.RowCount) return "没有这种主题。";
        string[] columns = ["Cast", "Proj", "Impact"];
        for (int slot = 0; slot < Slots.Length; slot++)
        {
            int part = row < 0 ? -1 : t.GetInt(row, columns[slot], -1);
            ChoosePart(w, c, slot, Fits(w, part, slot) ? part : -1);
        }
        return null;
    }

    static string SpellName(World w, int spell) =>
        int.TryParse(SpellTable.Table(w).Get(spell, "Name"), out var strref) && w.TlkStringOverridden(strref) is { Length: > 0 } s
            ? s : SpellTable.Table(w).Get(spell, "Label");

    public static object State(World w, Creature c)
    {
        bool has = Has(w, c);
        var known = has ? Known(w, c) : [];
        var sets = w.Resources.TwoDA(Table);
        var fx = w.Resources.TwoDA(Parts);
        return new
        {
            has,
            levels = Enumerable.Range(0, known.Length).Where(l => known[l].Count > 0 || Chosen(c, l) >= 0).Select(l => new
            {
                level = l,
                chosen = Chosen(c, l),
                chosenName = Chosen(c, l) >= 0 ? SpellName(w, Chosen(c, l)) : "",
                options = Chosen(c, l) >= 0 ? [] : known[l].Select(s => new { spell = s, name = SpellName(w, s) }).ToArray(),
            }).ToArray(),
            // the cells go along so that the screen can show each choice
            parts = !has ? [] : Enumerable.Range(0, Slots.Length).Select(slot => new
            {
                slot = Slots[slot],
                chosen = Part(w, c, slot),
                options = Enumerable.Range(0, fx.RowCount).Where(r => Fits(w, r, slot)).Select(r => new
                {
                    row = r, name = fx.Get(r, "Name"), head = fx.Get(r, "Head"), hand = fx.Get(r, "Hand"), ground = fx.Get(r, "Ground"),
                    castHand = fx.Get(r, "CastHand"), model = fx.Get(r, "Model"), sound = fx.Get(r, "Sound"), vfx = fx.GetInt(r, "Vfx", -1),
                }).ToArray(),
            }).ToArray(),
            themes = !has ? [] : Enumerable.Range(0, sets.RowCount)
                .Select(r => new { row = r, name = sets.Get(r, "Name"), cast = sets.GetInt(r, "Cast", -1), proj = sets.GetInt(r, "Proj", -1), impact = sets.GetInt(r, "Impact", -1) }).ToArray(),
        };
    }

    static void Send(World w, Creature c) => w.Output?.Notify(Notice, c, State(w, c), c);

    [ClientRequest("thematic-list")]
    static void List(Request r) => Send(r.World, r.Player);

    [ClientRequest("thematic-set")]
    static void Set(Request r)
    {
        var why = r.Int("spell", -1) is >= 0 and var spell ? ChooseSpell(r.World, r.Player, spell)
            : r.Str("slot") is { Length: > 0 } slot
                ? ChoosePart(r.World, r.Player, Array.FindIndex(Slots, x => x.Equals(slot, StringComparison.OrdinalIgnoreCase)), r.Int("row", -1))
                : ChooseTheme(r.World, r.Player, r.Int("theme", -1));
        if (why != null) r.World.Output?.SendMessage(r.Player, why);
        Send(r.World, r.Player);
    }
}
