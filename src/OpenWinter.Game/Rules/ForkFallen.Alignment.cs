using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The books' ex-classes by alignment, under <see cref="PnpRule.ExClassAlignment"/> (group-friend wish, 12-07: "書上的都做").
/// <list type="bullet">
/// <item>Every ability and spell of the class: paladin, druid, cleric (PHB; a cleric more than one step from the deity's
/// alignment, fork_deity), hexblade (CW), healer (Miniatures Handbook), incarnate and soulborn (MoI), enlightened spirit and
/// holy scourge (CM), holy liberator (CD), the antipaladin (a paladin variant).</item>
/// <item>Part of it: a lawful barbarian loses rage (PHB), an unlawful samurai what rests on Charisma (CW).</item>
/// <item>An ex-bard and an ex-monk keep everything and take no more levels, which the level-up check does without this.</item>
/// </list>
/// Where the book asks an atonement the class stays fallen after the alignment comes back, until a spell whose spells.2da Label
/// holds "Atonement" lands (for a cleric or druid, from a caster of the same deity). A game with no such spell asks none.
/// Animal companions, mounts and familiars of a class that falls leave.
/// </summary>
public static partial class ForkFallen
{
    /// <summary>Local-name prefix of a class waiting for its atonement; the class row follows.</summary>
    public const string LapsedPrefix = "OW_LAPSED_";
    /// <summary>Local-name prefix of a fall already acted on (companions sent away, the player told).</summary>
    const string SeenPrefix = "OW_LAPSE_SEEN_";

    public const int ClassHexblade = 61, ClassHealer = 64, ClassIncarnate = 76, ClassSoulborn = 77, ClassCWSamurai = 132,
        ClassEnlightenedSpirit = 394, ClassHolyScourge = 407, ClassHolyLiberator = 408, ClassAntiPaladin = 518;

    /// <summary>Classes that lose everything; Atonement: the book asks one; Align: for a class classes.2da gives no restriction.</summary>
    static readonly Dictionary<int, (bool Atonement, string Align)> Falls = new()
    {
        [NwRules.ClassPaladin] = (true, ""), [NwRules.ClassDruid] = (true, ""), [NwRules.ClassCleric] = (true, ""),
        [ClassHealer] = (true, ""), [ClassIncarnate] = (true, ""), [ClassSoulborn] = (true, ""), [ClassHexblade] = (false, ""),
        [ClassEnlightenedSpirit] = (true, "GOOD"), [ClassHolyScourge] = (false, "GOOD"), [ClassHolyLiberator] = (false, "CG"),
        [ClassAntiPaladin] = (false, ""),
    };

    /// <summary>With the switch on, a creature with levels in a listed class whose alignment it does not have now.</summary>
    public static bool OutOfAlignment(World w, Creature c, int cls)
    {
        if (!w.Pnp(PnpRule.ExClassAlignment) || CreatureRules.ClassLevel(c, cls) <= 0) return false;
        // a cleric answers to the deity, not to classes.2da; a deity fork_deity doesn't know asks nothing
        if (cls == NwRules.ClassCleric) return c.Deity.Length > 0 && ForkDeity.Distance(w, c, c.Deity) > 1;
        if (Falls.TryGetValue(cls, out var f) && f.Align.Length > 0) return !ForkDeity.AlignmentAllowed(c, f.Align);
        return (Falls.ContainsKey(cls) || cls is NwRules.ClassBarbarian or ClassCWSamurai)
            && !ProgressionRules.AlignmentAllowed(w, cls, c.LawfulChaotic, c.GoodEvil);
    }

    /// <summary>Whether alignment has the whole class fallen: out of it now, or back but not yet atoned.</summary>
    public static bool Lapsed(World w, Creature c, int cls) =>
        Falls.TryGetValue(cls, out var f) && w.Pnp(PnpRule.ExClassAlignment)
        && (OutOfAlignment(w, c, cls)
            || f.Atonement && c.Locals.Ints.GetValueOrDefault(LapsedPrefix + cls) != 0 && CreatureRules.ClassLevel(c, cls) > 0 && HasAtonement(w));

    static readonly ConditionalWeakTable<World, StrongBox<bool>> Atonements = new();

    static bool HasAtonement(World w) => Atonements.GetValue(w, static world =>
    {
        var t = world.Resources.TwoDA("spells");
        for (int i = 0; i < t.RowCount; i++)
            if (IsAtonement(t.Get(i, "Label"))) return new StrongBox<bool>(true);
        return new StrongBox<bool>(false);
    }).Value;

    static bool IsAtonement(string label) => label.Contains("Atonement", StringComparison.OrdinalIgnoreCase);

    /// <summary>The feats alignment takes beyond a whole class's own: rage, the samurai's Charisma tricks, an ex-cleric's domain powers.</summary>
    static bool AlignmentTakes(World w, Creature c, int feat)
    {
        if (!w.Pnp(PnpRule.ExClassAlignment)) return false;
        if (feat == Combat.ForkClassRules.FeatBarbarianRage && OutOfAlignment(w, c, NwRules.ClassBarbarian)) return true;
        if (OutOfAlignment(w, c, ClassCWSamurai))
        {
            var feats = w.Resources.TwoDA("feat");
            if (feat >= 0 && feat < feats.RowCount && feats.Get(feat, "LABEL") is var label
                && (label.Contains("KIAI_SMITE", StringComparison.OrdinalIgnoreCase) || label.Contains("STAREDOWN", StringComparison.OrdinalIgnoreCase))) return true;
        }
        foreach (var k in c.Classes)
        {
            if (k.Class != NwRules.ClassCleric || !Is(w, c, k.Class)) continue;
            var domains = w.Resources.TwoDA("domains");
            foreach (int d in new[] { k.Domain1, k.Domain2 })
                if (d >= 0 && d < domains.RowCount && domains.GetInt(d, "GrantedFeat", -1) == feat) return true;
        }
        return false;
    }

    /// <summary>Once a second: marks a class that has just fallen, sends its companion away, and clears what no longer holds.</summary>
    public static void Poll(World w)
    {
        if (!w.Pnp(PnpRule.ExClassAlignment)) return;
        foreach (var area in w.Areas)
            foreach (var c in area.Objects.OfType<Creature>().ToList())
                if (!c.IsDead && !c.IsDestroyed) Look(w, c);
    }

    public static void Look(World w, Creature c)
    {
        foreach (var k in c.Classes.ToList())
        {
            int cls = k.Class;
            if (!Falls.TryGetValue(cls, out var f)) continue;
            string seen = SeenPrefix + cls;
            if (OutOfAlignment(w, c, cls))
            {
                if (f.Atonement) Mark(c, LapsedPrefix + cls, true);
                if (c.Locals.Ints.GetValueOrDefault(seen) != 0) continue;
                Mark(c, seen, true);
                SendAway(w, c, cls);
                if (c.IsPC) w.Output?.SendMessage(c, LostMessage);
            }
            else if (c.Locals.Ints.GetValueOrDefault(seen) != 0 && !Lapsed(w, c, cls))
            {
                Mark(c, seen, false);
                if (c.IsPC) w.Output?.SendMessage(c, RegainedMessage);
            }
        }
    }

    public const string LostMessage = "Your alignment no longer fits your class: its powers are lost.";
    public const string RegainedMessage = "The powers of your class are yours again.";

    static void Mark(Creature c, string key, bool on)
    {
        if (on == (c.Locals.Ints.GetValueOrDefault(key) != 0)) return;
        if (on) c.Locals.Ints[key] = 1; else c.Locals.Ints.Remove(key);
        c.Locals.Touch(key);
    }

    /// <summary>The druid's animal companion, the paladin's mount, the hexblade's familiar.</summary>
    static void SendAway(World w, Creature master, int cls)
    {
        int type = cls == NwRules.ClassDruid ? NwRules.AssociateCompanion : cls == ClassHexblade ? NwRules.AssociateFamiliar : -1;
        bool mount = cls is NwRules.ClassPaladin or ClassAntiPaladin;
        if (type < 0 && !mount) return;
        foreach (var a in w.AllObjects.OfType<Creature>().ToList())
            if (a.Master == master.Id && !a.IsDestroyed
                && (a.AssociateType == type || mount && a.Locals.Strings.GetValueOrDefault(ForkFollowers.KindLocal) == "Mount"))
                Society.AssociateService.Unsummon(w, master, a);
    }

    /// <summary>A spell landed: an atonement ends the wait of every class whose alignment the target has again.</summary>
    public static void SpellLanded(World w, GameObject target, uint caster, int spell)
    {
        if (target is not Creature c || spell < 0 || !w.Pnp(PnpRule.ExClassAlignment)) return;
        if (!IsAtonement(w.Resources.TwoDA("spells").Get(spell, "Label"))) return;
        var by = w.Get(caster) as Creature;
        foreach (var k in c.Classes.ToList())
        {
            if (c.Locals.Ints.GetValueOrDefault(LapsedPrefix + k.Class) == 0 || OutOfAlignment(w, c, k.Class)) continue;
            if (k.Class is NwRules.ClassCleric or NwRules.ClassDruid && c.Deity.Length > 0
                && (by == null || !string.Equals(by.Deity, c.Deity, StringComparison.OrdinalIgnoreCase))) continue;
            Mark(c, LapsedPrefix + k.Class, false);
        }
        Look(w, c);
    }
}
