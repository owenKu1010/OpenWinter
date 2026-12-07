using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 412 (a creature type's spell-like abilities from a table), tabletop rules only: fork_spelllike.2da
/// (Race, Feat, Spell, AtWill, Uses, CL, DcAbility, MinHD). Spell may be "choice:Label", the spell picked in the fork_choice row of that Label (request 685). A creature of the racialtypes row Race, or holding the feat
/// Feat, or a Template (request 587: fork_template labels, ";" between, all needed) (give several and it needs all; at least one), with at least MinHD hit dice, has Spell as a spell-like ability:
/// AtWill 1 = as often as it likes (a use is never spent, resting or not), else Uses uses a day (empty = 1, "AGE" = the dragon's age category number, request 460), made ready
/// by resting. CL (above 0) is the caster level, "AGE" the higher of the dragon's age category number and its sorcerer levels, "HALF" (or "HD/2") half its hit dice rounded down, at least 1 (request 470: githyanki,
/// githzerai), else its hit dice; OW_SLA_CL (<see cref="ForkSpellLikeAbility"/>) still
/// raises it. DcAbility (0 Strength ... 5 Charisma, empty = Charisma) is the ability whose modifier is in the save DC
/// (10 + the spell's innate level + the modifier). The entries join the creature's special abilities (the spellbook's
/// special abilities, casting, GetHasSpell) and are looked at about once a second, so a gained feat or level is picked up
/// and a lost one takes its entries away; under classic rules they are all taken away. Not saved: they come back from the table.
/// Request 600: fork_psigrant.2da rows with a Race (and no Class) give a race a psi-like ability the same way: Race (racialtypes row),
/// Level (the hit dice it comes at), Spell, Uses (a day; empty = 1; a creature without a manifesting class has no power points to spend),
/// ManifesterLevel ("HD/2" or "HALF" half the hit dice, at least 1; a number; empty = the hit dice), optional DcAbility.
/// Casting one leaves OW_PSI_ML (the manifester level) and OW_PSI_LEVEL on the creature for the power's script, as a manifested power does.
/// </summary>
public static class ForkSpellLikeTable
{
    public const string Table = "fork_spelllike";
    /// <summary>The marker of the entries a fork_psigrant row gives: this plus the row.</summary>
    public const int PsiRowBase = 100000;

    /// <summary>Whether fork_psigrant.2da has a Race column with rows (request 600).</summary>
    public static bool HasRaceGrants(World w) => w.Resources.TwoDA(ForkPsionics.GrantTable) is { RowCount: > 0 } g && g.ColumnIndex("Race") >= 0;

    /// <summary>Brings the creature's table entries in line with the table: adds what's missing, takes back what no longer applies.</summary>
    public static void Sync(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        var t = w.Resources.TwoDA(Table);
        bool pnp = Combat.ForkClassRules.Pnp(w);
        bool on = t.RowCount > 0 && pnp, psi = pnp && HasRaceGrants(w);
        if (!on && !psi && !c.SpellAbilities.Any(a => a.TableRow >= 0)) return;
        CreatureRules.EnsureInit(w, c);
        var want = new Dictionary<int, (int Spell, bool AtWill, int Uses, int Level, int Dc)>();
        var psionic = new HashSet<int>();
        var swift = new HashSet<int>(); var supernatural = new HashSet<int>(); var weekly = new HashSet<int>(); var pools = new Dictionary<int, string>();
        if (psi)
        {
            var g = w.Resources.TwoDA(ForkPsionics.GrantTable);
            for (int r = 0; r < g.RowCount; r++)
            {
                int race = g.GetInt(r, "Race", -1), spell = g.GetInt(r, "Spell", -1);
                if (race < 0 || spell < 0 || !g.IsEmpty(r, "Class") || !Spells.SpellTable.Exists(w, spell)) continue;
                if (c.Race != race && ForkRaceOverlay.TraitRace(c) != race) continue;
                if (c.TotalLevel < Math.Max(1, g.GetInt(r, "Level", 1))) continue;
                string ml = g.Get(r, "ManifesterLevel").Trim().ToUpperInvariant();
                int cl = ml is "HALF" or "HD/2" ? Math.Max(1, c.TotalLevel / 2) : g.GetInt(r, "ManifesterLevel", 0) is > 0 and var fixedLevel ? fixedLevel : Math.Max(1, c.TotalLevel);
                int dc = g.GetInt(r, "DcAbility", -1);
                want[PsiRowBase + r] = (spell, false, Math.Max(1, g.GetInt(r, "Uses", 1)), cl, dc is >= 0 and <= 5 ? dc : -1);
                psionic.Add(PsiRowBase + r);
            }
        }
        if (on)
            for (int r = 0; r < t.RowCount; r++)
            {
                if (!Gives(w, c, t, r, out int spell, out int cl)) continue;
                bool atWill = t.GetInt(r, "AtWill", 0) != 0;
                int dc = t.GetInt(r, "DcAbility", -1);
                string usesText = t.Get(r, "Uses").Trim();
                int uses = atWill ? 1 : Math.Max(1, usesText.Length > 0 && usesText != "****" && ForkReq.Amount(w, c, usesText) is { } counted ? counted : 1);
                want[r] = (spell, atWill, uses, cl, dc is >= 0 and <= 5 ? dc : -1);
                if (t.GetInt(r, "Swift", 0) != 0) swift.Add(r);
                if (t.ColumnIndex("Su") >= 0 && t.GetInt(r, "Su", 0) != 0) supernatural.Add(r);   // request 731
                if (t.Get(r, "Per").Trim().Equals("week", StringComparison.OrdinalIgnoreCase) || t.GetInt(r, "EveryDays", 0) > 0) weekly.Add(r);
                if (t.Get(r, "Pool").Trim() is { Length: > 0 } pool && pool != "****") pools[r] = pool;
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
                a.Spell = g.Spell; a.AtWill = g.AtWill; a.CasterLevel = g.Level; a.DcAbility = g.Dc; a.Psionic = psionic.Contains(row);
                a.Swift = swift.Contains(row); a.Supernatural = supernatural.Contains(row); a.Weekly = weekly.Contains(row); a.Pool = pools.GetValueOrDefault(row, "");
                if (g.AtWill) a.Ready = true;
            }
            for (int i = have.Count - 1; i >= g.Uses; i--) { c.SpellAbilities.Remove(have[i]); changed = true; }
            for (int i = have.Count; i < g.Uses; i++)
            {
                c.SpellAbilities.Add(new SpellAbility { Spell = g.Spell, AtWill = g.AtWill, CasterLevel = g.Level, DcAbility = g.Dc, TableRow = row, Ready = true, Psionic = psionic.Contains(row), Swift = swift.Contains(row), Supernatural = supernatural.Contains(row), Weekly = weekly.Contains(row), Pool = pools.GetValueOrDefault(row, "") });
                changed = true;
            }
        }
        if (changed) w.MarkChanged(c);
    }

    /// <summary>MinAbil ("Int:8;Wis:8"): any one of the ability scores reaches its number; empty always.</summary>
    static bool MeetsAbility(World w, Creature c, Aurora.Formats.TwoDA t, int r)
    {
        if (t.ColumnIndex("MinAbil") < 0 || t.Get(r, "MinAbil").Trim() is not { Length: > 0 } cell || cell == "****") return true;
        string[] names = ["Str", "Dex", "Con", "Int", "Wis", "Cha"];
        return cell.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(part =>
            part.Split(':') is [var name, var score] && Array.FindIndex(names, n => n.Equals(name, StringComparison.OrdinalIgnoreCase)) is >= 0 and var a
            && int.TryParse(score, out int min) && CreatureRules.AbilityScore(w, c, a, effects: false) >= min);
    }

    /// <summary>Whether row <paramref name="r"/> of the table gives the creature an ability now, with its spell and caster level.</summary>
    static bool Gives(World w, Creature c, Aurora.Formats.TwoDA t, int r, out int spell, out int cl)
    {
        spell = -1; cl = 0;
        string cell = t.Get(r, "Spell").Trim();
        if (cell.StartsWith("choice:", StringComparison.OrdinalIgnoreCase)) spell = Progression.ForkChoice.Values(c, cell[7..].Trim()).FirstOrDefault(-1);   // request 685: the spell picked
        else if (!int.TryParse(cell, out spell)) spell = -1;
        if (spell < 0 || !Spells.SpellTable.Exists(w, spell)) return false;
        int race = t.GetInt(r, "Race", -1), feat = t.GetInt(r, "Feat", -1);
        // Request 587: Template names fork_template labels (";" between); it needs all of them, like Race and Feat.
        string[] templates = (t.Get(r, "Template") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(x => x != "****").ToArray();
        string variant = t.Get(r, "Variant").Trim();
        if (variant == "****") variant = "";
        if (race < 0 && feat < 0 && templates.Length == 0 && variant.Length == 0) return false;
        if (templates.Any(label => !ForkTemplates.Has(c, label))) return false;
        if (variant.Length > 0 && !ForkReq.Took(c, variant)) return false;
        if (t.Get(r, "Req").Trim() is { Length: > 0 } req && req != "****" && !ForkReq.Meets(w, c, req)) return false;
        if (race >= 0 && c.Race != race && ForkRaceOverlay.TraitRace(c) != race) return false;
        if (feat >= 0 && !CreatureRules.HasFeat(w, c, feat, ignoreUses: true)) return false;
        // request 592 StripKind; request 731: also the rows of a race's feat (a class's own abilities stay)
        if (templates.Length == 0 && variant.Length == 0 && (race >= 0 && feat < 0 || feat >= 0 && Progression.ProgressionRules.RaceFeats(w, c.Race).Contains(feat))
            && ForkTemplates.StripsKind(w, c, "SP")) return false;
        if (c.TotalLevel < t.GetInt(r, "MinHD", 0)) return false;
        if (!MeetsAbility(w, c, t, r)) return false;   // request 672: MinAbil
        string clText = t.Get(r, "CL").Trim().ToUpperInvariant();
        cl = clText == "AGE" ? Math.Max(ForkDragons.Age(w, c), CreatureRules.ClassLevel(c, NwRules.ClassSorcerer))
            : clText is "HALF" or "HD/2" ? Math.Max(1, c.TotalLevel / 2)
            : t.GetInt(r, "CL", 0) is > 0 and var fixedCl ? fixedCl
            : clText.Length > 0 && clText != "****" && ForkReq.Amount(w, c, clText) is { } formula ? formula : 0;
        if (cl <= 0) cl = Math.Max(1, c.TotalLevel);
        return true;
    }

    /// <summary>The highest caster level among the abilities the table gives the creature (request 634); 0 for none (and under the classic rules).</summary>
    public static int HighestCasterLevel(World w, Creature c)
    {
        var t = w.Resources.TwoDA(Table);
        int best = 0;
        if (t.RowCount == 0 || !Combat.ForkClassRules.Pnp(w)) return 0;
        for (int r = 0; r < t.RowCount; r++)
            if (Gives(w, c, t, r, out _, out int cl)) best = Math.Max(best, cl);
        return best;
    }

    /// <summary>
    /// Request 617: an ability of the table was used (its Ready just went false). A Per=week one is back a game week later, not with a rest;
    /// one with a Pool spends one entry of every other row of the pool too (the swashbuckler's "1 + Int times a day" of five tricks).
    /// </summary>
    public static void Spent(World w, Creature c, SpellAbility used)
    {
        if (used.Weekly)   // back after a week, or after EveryDays game days (request 707)
            used.NextReadyMs = w.Clock.TotalMs + (w.Resources.TwoDA(Table).GetInt(used.TableRow, "EveryDays", 0) is > 0 and var days ? days : 7) * 24 * w.Clock.HourMs;
        if (used.Pool.Length == 0) return;
        var rows = new HashSet<int> { used.TableRow };
        foreach (var other in c.SpellAbilities)
            if (other != used && other.Pool == used.Pool && rows.Add(other.TableRow) && c.SpellAbilities.FirstOrDefault(a => a.TableRow == other.TableRow && a.Ready) is { } entry)
            {
                entry.Ready = false;
                if (entry.Weekly) entry.NextReadyMs = used.NextReadyMs;
            }
    }

    /// <summary>
    /// Request 733: the row's optional Rounds column, how long what the ability's spell leaves may last: ";"-separated "amount" or
    /// "requirement=amount" (<see cref="ForkReq"/>), the last that holds counts ("1;Swashbuckler:11=2;Swashbuckler:20=3"). 0: no limit of its own.
    /// </summary>
    public static int Rounds(World w, Creature c, int row)
    {
        var t = w.Resources.TwoDA(Table);
        if (row < 0 || row >= t.RowCount || t.ColumnIndex("Rounds") < 0 || t.Get(row, "Rounds").Trim() is var cell && (cell.Length == 0 || cell == "****")) return 0;
        int rounds = 0;
        foreach (var part in t.Get(row, "Rounds").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int eq = part.IndexOf('=');
            if (eq >= 0 && !ForkReq.Meets(w, c, part[..eq])) continue;
            if (ForkReq.Amount(w, c, part[(eq + 1)..]) is { } n) rounds = n;
        }
        return rounds;
    }

    /// <summary>An ability of the table is about to go off: one with Rounds leaves nothing that lasts longer.</summary>
    public static void LimitRounds(World w, Creature c, SpellAbility used)
    {
        if (used.TableRow is >= 0 and < PsiRowBase && Rounds(w, c, used.TableRow) is > 0 and var rounds)
            ForkCastAs.CapNext(w, c.Id, used.Spell, rounds * Combat.CombatSystem.RoundSeconds);
    }

    /// <summary>A rest readies the creature's abilities, except those of a week that has not gone by (request 617).</summary>
    public static void Rested(World w, Creature c)
    {
        foreach (var a in c.SpellAbilities)
            if (!a.Weekly || a.NextReadyMs <= w.Clock.TotalMs) a.Ready = true;
        ForkMetaMagic.RestedFast(c);   // request 733
    }
}
