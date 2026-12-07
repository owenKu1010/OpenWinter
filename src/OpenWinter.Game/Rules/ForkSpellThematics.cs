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
/// (creature int OW_THEME_SPELL_0..9, spells.2da row + 1, fixed once chosen) is cast at +1 caster level, not from items; a
/// look chosen from fork_spelltheme.2da (Label Name Vfx; creature int OW_SPELL_THEME, row + 1) plays on the caster with each
/// spell. Client requests thematic-list and thematic-set {spell} or {theme}, answered by the notice <see cref="Notice"/>.
/// </summary>
public static class ForkSpellThematics
{
    public const string Label = "ZH_SpellThematics", Table = "fork_spelltheme", Notice = "thematic-state";
    public const string SpellLocal = "OW_THEME_SPELL_", ThemeLocal = "OW_SPELL_THEME";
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

    /// <summary>The look: the theme's visual effect on the caster as a spell is cast.</summary>
    public static void Casting(World w, Creature c)
    {
        int row = c.Locals.Ints.GetValueOrDefault(ThemeLocal) - 1;
        if (row < 0 || !Has(w, c)) return;
        int vfx = w.Resources.TwoDA(Table).GetInt(row, "Vfx", -1);
        if (vfx < 0) return;
        var k = EffectConstants.Of(w);
        var effect = new Effect { Type = k.VisualEffect, Creator = c.Id };
        effect.Ints[0] = vfx;
        effect.Floats[0] = 1;
        w.System<EffectSystem>().Apply(effect, k.Instant, c, 0);
    }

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

    /// <summary>Chooses the look (a fork_spelltheme row; -1 none). Null when done, else why not.</summary>
    public static string? ChooseTheme(World w, Creature c, int row)
    {
        if (!Has(w, c)) return "你没有“法术专旨”专长。";
        if (row >= 0 && w.Resources.TwoDA(Table).GetInt(row, "Vfx", -1) < 0) return "没有这种主题。";
        c.Locals.Ints[ThemeLocal] = Math.Max(0, row + 1);
        c.Locals.Touch(ThemeLocal);
        return null;
    }

    static string SpellName(World w, int spell) =>
        int.TryParse(SpellTable.Table(w).Get(spell, "Name"), out var strref) && w.TlkStringOverridden(strref) is { Length: > 0 } s
            ? s : SpellTable.Table(w).Get(spell, "Label");

    public static object State(World w, Creature c)
    {
        bool has = Has(w, c);
        var known = has ? Known(w, c) : [];
        var table = w.Resources.TwoDA(Table);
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
            theme = c.Locals.Ints.GetValueOrDefault(ThemeLocal) - 1,
            themes = !has ? [] : Enumerable.Range(0, table.RowCount).Where(r => table.GetInt(r, "Vfx", -1) >= 0)
                .Select(r => new { row = r, name = table.Get(r, "Name") }).ToArray(),
        };
    }

    static void Send(World w, Creature c) => w.Output?.Notify(Notice, c, State(w, c), c);

    [ClientRequest("thematic-list")]
    static void List(Request r) => Send(r.World, r.Player);

    [ClientRequest("thematic-set")]
    static void Set(Request r)
    {
        var why = r.Int("spell", -1) is >= 0 and var spell ? ChooseSpell(r.World, r.Player, spell)
            : ChooseTheme(r.World, r.Player, r.Int("theme", -1));
        if (why != null) r.World.Output?.SendMessage(r.Player, why);
        Send(r.World, r.Player);
    }
}
