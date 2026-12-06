using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Familiar tables: NWN's classic hen_familiar vs PRC's PnP 3.5 prc_familiar.
/// The row ids are table-local; the creature stores which table it came from in the
/// "PnpFamiliar" local so a later toggle does not turn a bat into a panther.
/// </summary>
public static class FamiliarTables
{
    public const string Classic = "hen_familiar";
    public const string Pnp = "prc_familiar";
    public const string PnpLocal = "PnpFamiliar";

    public static bool PnpAvailable(World w) => w.Resources.TwoDA(Pnp).RowCount > 0;

    /// <summary>The table to use for a new pick: PnP only when asked for and the module has it.</summary>
    public static string Resolve(World w, bool pnp) => pnp && PnpAvailable(w) ? Pnp : Classic;

    /// <summary>Whether this creature was created with the PnP table (and that table still exists).</summary>
    public static bool IsPnp(World w, Creature c) =>
        c.Locals.Ints.GetValueOrDefault(PnpLocal) != 0 && PnpAvailable(w);

    /// <summary>
    /// The rule for the familiar a level gives: a character that already has one keeps the rule it was taken under
    /// (the rows of the two tables are different animals); a new one follows the host's (<see cref="PnpRule.Familiars"/>).
    /// </summary>
    /// <param name="before">The character before the level.</param>
    public static bool Rule(World w, Creature before) =>
        before.Feats.Contains(NwRules.FeatSummonFamiliar) ? IsPnp(w, before) : ForNew(w);

    /// <summary>As <see cref="Rule(World, Creature)"/>, but a new familiar follows the table the choice was made from.</summary>
    public static bool Rule(World w, Creature before, Progression.LevelChoice ch) =>
        before.Feats.Contains(NwRules.FeatSummonFamiliar) ? IsPnp(w, before) : NewRule(w, ch);

    /// <summary>The table a new familiar's row refers to: the one the player was shown, else the host's rule.</summary>
    public static bool NewRule(World w, Progression.LevelChoice ch) =>
        ch.PnpFamiliarsSet ? ch.PnpFamiliars && PnpAvailable(w) : ForNew(w);

    /// <summary>Whether new familiars are the 3.5 ones.</summary>
    public static bool ForNew(World w) => w.Pnp(PnpRule.Familiars) && PnpAvailable(w);

    public static string For(World w, Creature c) => IsPnp(w, c) ? Pnp : Classic;

    /// <summary>A row with a blueprint; rows 9-10 of PRC's table (lizard, toad) have none.</summary>
    public static bool Valid(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount && t.Get(row, "BASERESREF").Length > 0;
    }

    /// <summary>First usable row (0 for the classic table, 1 for PRC's; its row 0 is blank).</summary>
    public static int Default(World w, bool pnp)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "BASERESREF").Length > 0) return r;
        return 0;
    }

    /// <summary>The bonus the rat and the weasel give in the 3.5 rules; PRC's table has 3 for them.</summary>
    const int SaveBonus = 2;
    const int SummonFamiliarSpell = 318;

    /// <summary>
    /// What a tabletop familiar gives its master (BONUS/PARAM1/PARAM2 of prc_familiar.2da): "sk" a skill, "sv" a saving
    /// throw (1 fortitude, 2 reflex, 3 will), "hp" hit points. Null when its row says nothing.
    /// </summary>
    public static (string Kind, int Param, int Amount)? MasterBonus(World w, int row)
    {
        var t = w.Resources.TwoDA(Pnp);
        if (row < 0 || row >= t.RowCount) return null;
        int param = t.GetInt(row, "PARAM1", 0);
        return t.Get(row, "BONUS").ToLowerInvariant() switch
        {
            "sk" => ("sk", param, t.GetInt(row, "PARAM2", 0)),
            "sv" => ("sv", param, SaveBonus),
            "hp" => ("hp", 0, param),
            _ => null,
        };
    }

    /// <summary>Within the master's reach.</summary>
    const float Reach = 2.5f;

    /// <summary>
    /// The bonus the master has now from its familiar to one thing. The familiar must be alive and, for the book's mile,
    /// in the same area; a master PRC's own summoning script already gave the bonus to (an effect) has it once.
    /// </summary>
    public static int MasterBonus(World w, Creature master, string kind, int param = 0)
    {
        if (master.Area is not { } area || !IsPnp(w, master)) return 0;
        int amount = MasterBonus(w, master.FamiliarType) is var (k, p, a) && k == kind && p == param && !master.Effects.Any(e => e.SpellId == SummonFamiliarSpell) ? a : 0;
        // A master with its familiar within reach has Alertness.
        bool alert = kind == "sk" && param is Society.PerceptionSystem.SkillListen or Society.PerceptionSystem.SkillSpot
            && !CreatureRules.HasFeat(w, master, NwRules.FeatAlertness, ignoreUses: true);
        if (amount == 0 && !alert) return 0;
        foreach (var o in area.Objects)
            if (o is Creature f && f.Master == master.Id && f.AssociateType == NwRules.AssociateFamiliar && !f.IsDestroyed && !f.IsDead)
                return amount + (alert && System.Numerics.Vector3.Distance(f.Position, master.Position) <= Reach ? 2 : 0);
        return 0;
    }

    public static string BaseResRef(World w, bool pnp, int row)
    {
        var t = w.Resources.TwoDA(Resolve(w, pnp));
        return row >= 0 && row < t.RowCount ? t.Get(row, "BASERESREF").ToLowerInvariant() : "";
    }
}
