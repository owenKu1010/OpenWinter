using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 412 (a creature type's spell-like abilities from a table), tabletop rules only: fork_spelllike.2da
/// (Race, Feat, Spell, AtWill, Uses, CL, DcAbility, MinHD). A creature of the racialtypes row Race, or holding the feat
/// Feat, or a Template (request 587: fork_template labels, ";" between, all needed) (give several and it needs all; at least one), with at least MinHD hit dice, has Spell as a spell-like ability:
/// AtWill 1 = as often as it likes (a use is never spent, resting or not), else Uses uses a day (empty = 1, "AGE" = the dragon's age category number, request 460), made ready
/// by resting. CL (above 0) is the caster level, "AGE" the higher of the dragon's age category number and its sorcerer levels, "HALF" (or "HD/2") half its hit dice rounded down, at least 1 (request 470: githyanki,
/// githzerai), else its hit dice; OW_SLA_CL (<see cref="ForkSpellLikeAbility"/>) still
/// raises it. DcAbility (0 Strength ... 5 Charisma, empty = Charisma) is the ability whose modifier is in the save DC
/// (10 + the spell's innate level + the modifier). The entries join the creature's special abilities (the spellbook's
/// special abilities, casting, GetHasSpell) and are looked at about once a second, so a gained feat or level is picked up
/// and a lost one takes its entries away; under classic rules they are all taken away. Not saved: they come back from the table.
/// </summary>
public static class ForkSpellLikeTable
{
    public const string Table = "fork_spelllike";

    /// <summary>Brings the creature's table entries in line with the table: adds what's missing, takes back what no longer applies.</summary>
    public static void Sync(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        var t = w.Resources.TwoDA(Table);
        bool on = t.RowCount > 0 && Combat.ForkClassRules.Pnp(w);
        if (!on && !c.SpellAbilities.Any(a => a.TableRow >= 0)) return;
        CreatureRules.EnsureInit(w, c);
        var want = new Dictionary<int, (int Spell, bool AtWill, int Uses, int Level, int Dc)>();
        if (on)
            for (int r = 0; r < t.RowCount; r++)
            {
                if (!int.TryParse(t.Get(r, "Spell").Trim(), out int spell) || !Spells.SpellTable.Exists(w, spell)) continue;
                int race = t.GetInt(r, "Race", -1), feat = t.GetInt(r, "Feat", -1);
                // Request 587: Template names fork_template labels (";" between); it needs all of them, like Race and Feat.
                string[] templates = (t.Get(r, "Template") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x != "****").ToArray();
                if (race < 0 && feat < 0 && templates.Length == 0) continue;
                if (templates.Any(label => !ForkTemplates.Has(c, label))) continue;
                if (race >= 0 && c.Race != race && ForkRaceOverlay.TraitRace(c) != race) continue;
                if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) continue;
                if (race >= 0 && feat < 0 && templates.Length == 0 && ForkTemplates.StripsKind(w, c, "SP")) continue;   // request 592: StripKind
                if (c.TotalLevel < t.GetInt(r, "MinHD", 0)) continue;
                bool atWill = t.GetInt(r, "AtWill", 0) != 0;
                string clText = t.Get(r, "CL").Trim().ToUpperInvariant();
                int cl = clText == "AGE" ? Math.Max(ForkDragons.Age(w, c), CreatureRules.ClassLevel(c, NwRules.ClassSorcerer))
                    : clText is "HALF" or "HD/2" ? Math.Max(1, c.TotalLevel / 2)
                    : t.GetInt(r, "CL", 0);
                int dc = t.GetInt(r, "DcAbility", -1);
                want[r] = (spell, atWill, atWill ? 1 : Math.Max(1, t.Get(r, "Uses").Trim().Equals("AGE", StringComparison.OrdinalIgnoreCase) ? ForkDragons.Age(w, c) : t.GetInt(r, "Uses", 1)), cl > 0 ? cl : Math.Max(1, c.TotalLevel), dc is >= 0 and <= 5 ? dc : -1);
            }
        bool changed = false;
        foreach (var gone in c.SpellAbilities.Where(a => a.TableRow >= 0 && !want.ContainsKey(a.TableRow)).ToList())
        { c.SpellAbilities.Remove(gone); changed = true; }
        foreach (var (row, g) in want)
        {
            var have = c.SpellAbilities.Where(a => a.TableRow == row).ToList();
            foreach (var a in have)
            {
                if (a.Spell != g.Spell || a.AtWill != g.AtWill || a.CasterLevel != g.Level || a.DcAbility != g.Dc) changed = true;
                a.Spell = g.Spell; a.AtWill = g.AtWill; a.CasterLevel = g.Level; a.DcAbility = g.Dc;
                if (g.AtWill) a.Ready = true;
            }
            for (int i = have.Count - 1; i >= g.Uses; i--) { c.SpellAbilities.Remove(have[i]); changed = true; }
            for (int i = have.Count; i < g.Uses; i++)
            {
                c.SpellAbilities.Add(new SpellAbility { Spell = g.Spell, AtWill = g.AtWill, CasterLevel = g.Level, DcAbility = g.Dc, TableRow = row, Ready = true });
                changed = true;
            }
        }
        if (changed) w.MarkChanged(c);
    }
}
