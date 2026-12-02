using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Tabletop (3.5) familiars, summoned by the engine rather than by PRC's script and its choice window. What a familiar
/// has from its master (Player's Handbook, "Familiars") is worked out when it is asked for, so it follows the master's
/// levels and nothing is stored on the creature.
/// </summary>
public static class FamiliarStats
{
    const string PrcScript = "nw_s2_familiar";
    const string PrcMasterLocal = "oMaster", PrcTypeLocal = "iAssocType";
    const int FeatPseudonaturalFamiliar = 24217, FeatShadowFamiliar = 23800;

    /// <summary>Classes with a familiar of their own (or that change it), whose PRC script still makes it, and from which level.</summary>
    static readonly (string Label, int Level)[] OwnFamiliar =
        { ("MasterOfShadow", 1), ("BondedSummoner", 1), ("DreadNecromancer", 7), ("CelebrantSharess", 1), ("Diabolist", 2) };

    /// <summary>Prestige classes whose levels count for the familiar without giving one.</summary>
    static readonly string[] Stacking = { "Alienist", "Fleshwarper" };

    /// <summary>The master's level for its familiar: the levels of the classes that gave it one, and of those that add to them.</summary>
    public static int Level(World w, Creature master) => CountedClasses(w, master).Sum(cls => CreatureRules.ClassLevel(master, cls));

    /// <summary>The classes whose levels <see cref="Level"/> counts.</summary>
    public static List<int> CountedClasses(World w, Creature master)
    {
        var list = new List<int>();
        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in master.Classes)
            if (ProgressionRules.ClassFeats(w, cc.Class).TryGetValue(NwRules.FeatSummonFamiliar, out var f) && f.Granted > 0 && f.Granted <= cc.Level
                || Stacking.Contains(classes.Get(cc.Class, "Label"), StringComparer.OrdinalIgnoreCase))
                list.Add(cc.Class);
        return list;
    }

    /// <summary>The master of a tabletop familiar; null for any other creature.</summary>
    public static Creature? MasterOf(World w, Creature c) =>
        c.AssociateType == NwRules.AssociateFamiliar && w.Get(c.Master) is Creature m && m != c && FamiliarTables.IsPnp(w, m) ? m : null;

    /// <summary>The master whose base attack, saves, skill ranks and hit points a familiar or a psicrystal (<see cref="ForkPsicrystal"/>, 接口 257) follows.</summary>
    public static Creature? BondMaster(World w, Creature c) => MasterOf(w, c) ?? ForkPsicrystal.MasterOf(w, c);

    /// <summary>The master's living familiar, wherever it is; null when it has none.</summary>
    public static Creature? Of(World w, Creature master) => w.AllObjects.OfType<Creature>()
        .FirstOrDefault(f => f.Master == master.Id && f.AssociateType == NwRules.AssociateFamiliar && !f.IsDestroyed && !f.IsDead);

    /// <summary>Steps of the familiar table the master is past the first (levels 1-2): +1 natural armour and Intelligence each.</summary>
    static int Steps(World w, Creature master) => Math.Max(0, (Level(w, master) - 1) / 2);

    /// <summary>The blueprints have the first step's natural armour already.</summary>
    public static int NaturalArmor(World w, Creature c) => MasterOf(w, c) is { } m ? Steps(w, m) : ForkPsicrystal.NaturalArmor(w, c);

    /// <summary>A familiar's Intelligence: 6 at the first step (PRC's cat says 3), one more each step.</summary>
    public static int Intelligence(World w, Creature c, int own) => MasterOf(w, c) is { } m ? Math.Max(own, 6 + Steps(w, m)) : ForkPsicrystal.Intelligence(w, c, own);

    public static int SpellResistance(World w, Creature c) => MasterOf(w, c) is { } m && Level(w, m) is >= 11 and var level ? level + 5 : 0;

    /// <summary>The better of the two's ranks.</summary>
    public static int Ranks(World w, Creature c, int skill, int own) =>
        BondMaster(w, c) is { } m ? Math.Max(own, CreatureRules.SkillRankBase(m, skill)) : own;

    /// <summary>The familiar of a master whose hit points changed has half of them.</summary>
    public static void SyncHitPoints(World w, Creature familiar)
    {
        if (familiar.IsDead) return;
        int max = CreatureRules.MaxHitPoints(w, familiar), was = familiar.MaxHitPoints;
        if (max == was) return;
        familiar.MaxHitPoints = max;
        // Losing some of its master's doesn't kill it.
        if (familiar.CurrentHitPoints > 0) familiar.CurrentHitPoints = Math.Clamp(familiar.CurrentHitPoints + max - was, 1, max);
        w.MarkChanged(familiar);
    }

    /// <summary>Whether a class or feat of the master makes or changes its familiar in PRC's script.</summary>
    public static bool HasOwnKind(World w, Creature c)
    {
        var classes = w.Resources.TwoDA("classes");
        foreach (var cc in c.Classes)
        {
            string label = classes.Get(cc.Class, "Label");
            foreach (var (own, level) in OwnFamiliar)
                if (cc.Level >= level && label.Equals(own, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return c.Feats.Contains(FeatPseudonaturalFamiliar) || c.Feats.Contains(FeatShadowFamiliar);
    }

    /// <summary>
    /// The Summon Familiar feat's effect in a module with PRC: the familiar picked at character creation or level-up, with
    /// no window. False when the script is to do it.
    /// </summary>
    public static bool SummonByFeat(World w, Creature c, int feat, string script)
    {
        if (feat != NwRules.FeatSummonFamiliar || !FamiliarTables.PnpAvailable(w) || !script.Equals(PrcScript, StringComparison.OrdinalIgnoreCase)) return false;
        if (HasOwnKind(w, c))
        {
            TellPrc(w, c);
            return false;
        }
        bool pnp = FamiliarTables.IsPnp(w, c);
        // The tabletop feat isn't used up (PRC's script gives the use back too); so a living one isn't made anew, healed.
        if (pnp)
        {
            CreatureRules.AdjustFeatUses(w, c, feat, 1);
            if (Of(w, c) != null)
            {
                if (c.IsPC) w.Output?.SendMessage(c, "Your familiar is already with you.");
                return true;
            }
        }
        // One PRC's script made, in a game saved before.
        foreach (var old in w.AllObjects.OfType<Creature>().ToList())
            if (old != c && old.Locals.Ints.GetValueOrDefault(PrcTypeLocal) == NwRules.AssociateFamiliar && old.Locals.Objects.GetValueOrDefault(PrcMasterLocal) == c.Id)
                w.Destroy(old);
        CreatureRules.SummonAssociate(w, c, NwRules.AssociateFamiliar);
        return true;
    }

    /// <summary>The familiar the character picked, where PRC's script looks for the one picked in its own window.</summary>
    static void TellPrc(World w, Creature c)
    {
        bool pnp = FamiliarTables.IsPnp(w, c);
        if (!c.IsPC || c.FamiliarType is < 0 or 255 || !FamiliarTables.Valid(w, pnp, c.FamiliarType)) return;
        if (w.System<PersistenceSystem>().ObjectDb(c) is not { } db) return;
        // PRC's script numbers the classic familiars from 1.
        var (name, value) = pnp ? ("PnPFamiliarType", c.FamiliarType) : ("FamiliarType", c.FamiliarType + 1);
        db.Exec("CREATE TABLE IF NOT EXISTS sqlocalsplayer_table (type INTEGER, varname TEXT, value TEXT, timestamp INTEGER, PRIMARY KEY(type, varname));"
            + $"INSERT OR REPLACE INTO sqlocalsplayer_table (type, varname, value, timestamp) VALUES (1, '{name}', '{value}', strftime('%s','now'));");
    }
}
