using System.Numerics;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The parts of a bonded companion (Dragonkith's dragon) the module's scripts can't do: the energy resistance its
/// breath gives, Sorcerous Knack and Share Spells. The scripts keep the bond itself; the character's local object
/// <see cref="DragonLocal"/> names the dragon. Tabletop rules follow the book; classic rules keep the simpler versions.
/// </summary>
public static class ForkCompanion
{
    public const int FeatKnack = 27084, FeatShareSpells = 27085;

    /// <summary>On the character: the bonded dragon. On the dragon: who shared a spell with it, and which spells.</summary>
    public const string DragonLocal = "ZH_DK_DRAGON", SharedByLocal = "OW_SHARED_BY", SharedSpellsLocal = "OW_SHARED_SPELLS",
        KnackLocal = "OW_KNACK", ColorLocal = "ZH_DK_COLOR", OwnerLocal = "ZH_DK_OWNER", ShareOffLocal = "OW_SHARE_OFF",
        TrialLocal = "ZH_DK_TRIAL", ColdLocal = "ZH_DK_COLD";

    /// <summary>The module script that lets the player choose the knack's spell from the dragon's own (tabletop rules).</summary>
    public const string KnackPickScript = "zh_cl_dk_kpick";

    /// <summary>Run for the character after each rest while a dragon is bonded.</summary>
    public const string RestScript = "zh_cl_dk_rest";

    /// <summary>
    /// The DAMAGE_TYPE_* of the bonded dragon's breath, by colour number (brass, copper, bronze, silver, gold, red,
    /// blue, black, green, white; then the gem dragons amethyst, crystal, emerald, sapphire, topaz), or 0 with no dragon
    /// chosen or a breath that is no damage type here (crystal's light, topaz's dehydration). The local holds the number
    /// plus one. Amethyst's force counts as magical damage.
    /// </summary>
    public static int BreathType(Creature c)
    {
        const int Magical = CombatK.DamageMagical, Acid = CombatK.DamageAcid, Cold = CombatK.DamageCold,
            Electric = CombatK.DamageElectrical, Fire = CombatK.DamageFire, Sonic = CombatK.DamageSonic;
        int[] breath = [Fire, Acid, Electric, Cold, Fire, Fire, Electric, Acid, Acid, Cold, Magical, 0, Sonic, Sonic, 0];
        if (c.Locals.Ints.GetValueOrDefault(TrialLocal) != 0) return 0;      // the dragon hasn't accepted them yet
        int n = c.Locals.Ints.GetValueOrDefault(ColorLocal) - 1;
        return (uint)n < breath.Length ? breath[n] : 0;
    }

    /// <summary>
    /// Force Resistant (amethyst dragon): a creature with the local OW_FORCE_RESIST adds it to saves against force
    /// spells. The game has no force descriptor, so these are the spells: magic missile, the missile storms, Bigby's hands.
    /// </summary>
    public static int ForceSaveBonus(World w, Creature c, int spell)
    {
        int bonus = c.Locals.Ints.GetValueOrDefault("OW_FORCE_RESIST");
        return bonus > 0 && spell >= 0 && IsForceSpell(w.Resources.TwoDA("spells").Get(spell, "Label")) ? bonus : 0;
    }

    /// <summary>The game has no force descriptor: force spells are told by their spells.2da label.</summary>
    public static bool IsForceSpell(string label) =>
        new[] { "magic_missile", "magicmissile", "missile_storm", "missilestorm", "bigby", "force_missile", "forcemissile",
                "wall_of_force", "wallofforce", "forcecage", "force_cage", "forceful_hand" }
            .Any(k => label.Contains(k, StringComparison.OrdinalIgnoreCase));

    /// <summary>On a bonded dragon: the world time its breath is back.</summary>
    public const string RechargeLocal = "OW_RECHARGE_AT";

    /// <summary>
    /// Tabletop rules: a bonded dragon's breath has no uses a day; after each one it comes back 1d4 rounds later.
    /// Called when one of a creature's special abilities is spent. Classic rules keep the blueprint's uses.
    /// </summary>
    public static void BreathSpent(World w, Creature dragon)
    {
        if (ForkClassRules.Pnp(w) && dragon.Locals.Objects.ContainsKey(OwnerLocal))
            dragon.Locals.Floats[RechargeLocal] = (float)(w.Time + CombatSystem.RoundSeconds * (1 + Random.Shared.Next(4)));
    }

    public static void CheckRecharge(World w, Creature dragon)
    {
        if (!dragon.Locals.Floats.TryGetValue(RechargeLocal, out float at) || w.Time < at) return;
        foreach (var ability in dragon.SpellAbilities) ability.Ready = true;
        dragon.Locals.Floats.Remove(RechargeLocal);
    }

    /// <summary>The spell chosen for the knack, or -1.</summary>
    public static int KnackSpell(Creature c) => c.Locals.Ints.GetValueOrDefault(KnackLocal) - 1;

    /// <summary>fork_knacklist.2da (Color, Spell): the arcane spells each colour of dragon knows.</summary>
    public static bool DragonKnows(World w, Creature c, int spell)
    {
        var table = w.Resources.TwoDA("fork_knacklist");
        int color = c.Locals.Ints.GetValueOrDefault(ColorLocal) - 1;
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Color", -1) == color && table.GetInt(i, "Spell", -1) == spell) return true;
        return false;
    }

    /// <summary>Sharing a spell takes a touch; a lasting one ends when the two get more than 100 feet apart.</summary>
    public const float Touch = 2.5f, Apart = 30.48f;

    /// <summary>
    /// Why Sorcerous Knack can't cast <paramref name="spell"/>, or null when it can. The first spell ever cast with it
    /// is the choice, for good; the Charisma needed is 10 + the spell's level.
    /// </summary>
    public static string? KnackRefusal(World w, Creature c, int spell)
    {
        int chosen = KnackSpell(c);
        if (chosen >= 0 && chosen != spell) return "Your Sorcerous Knack is a different spell; that choice can't change.";
        if (ForkClassRules.Pnp(w) && c.Locals.Ints.GetValueOrDefault(TrialLocal) != 0) return "Your dragon hasn't accepted you yet.";
        // Tabletop rules: only a spell the bonded dragon knows.
        if (ForkClassRules.Pnp(w) && !DragonKnows(w, c, spell)) return "Your dragon doesn't know that spell.";
        int level = Math.Max(0, ForkSpellLevels.ColumnLevel(w, spell, "Wiz_Sorc") is >= 0 and var own ? own : SpellTable.Innate(w, spell));
        return CreatureRules.AbilityScore(w, c, NwRules.AbilityCha) < 10 + level
            ? $"You need Charisma {10 + level} for that spell." : null;
    }

    public static void KnackChosen(Creature c, int spell) => c.Locals.Ints[KnackLocal] = spell + 1;

    /// <summary>fork_knack.2da (Feat, Class): the class whose level is the knack's caster level.</summary>
    public static int KnackCasterLevel(World w, Creature c)
    {
        var table = w.Resources.TwoDA("fork_knack");
        for (int i = 0; i < table.RowCount; i++)
            if (table.GetInt(i, "Feat", -1) == FeatKnack) return Math.Max(1, CreatureRules.ClassLevel(c, table.GetInt(i, "Class", -1)));
        return c.TotalLevel;
    }

    /// <summary>
    /// Share Spells: a spell one of the two casts on itself also takes effect on the other, when they are touching.
    /// Tabletop rules: either way round, unless the character has turned sharing off. Classic rules: the character's
    /// spells reach the dragon, always. Called once the spell has gone off on its caster.
    /// </summary>
    public static void Share(World w, Creature caster, SpellCastInfo info, int spell, int feat)
    {
        if (info.Target != caster.Id || feat >= 0) return;
        bool pnp = ForkClassRules.Pnp(w);
        Creature? owner = caster, other = null;
        if (pnp && caster.Locals.Objects.TryGetValue(OwnerLocal, out uint ownerId))
        {
            owner = w.Get(ownerId) as Creature;
            if (owner?.Locals.Objects.GetValueOrDefault(DragonLocal, GameObject.InvalidId) == caster.Id) other = owner;
        }
        else other = w.Get(caster.Locals.Objects.GetValueOrDefault(DragonLocal, GameObject.InvalidId)) as Creature;
        if (owner == null || other == null || !CreatureRules.HasFeat(w, owner, FeatShareSpells, ignoreUses: true)
            || pnp && owner.Locals.Ints.GetValueOrDefault(ShareOffLocal) != 0
            || pnp && owner.Locals.Ints.GetValueOrDefault(ColdLocal) != 0          // the dragon is cold towards them
            || other.IsDead || other.Area == null || other.Area != caster.Area || Vector3.Distance(caster.Position, other.Position) > Touch) return;
        var again = info.Copy();
        again.Target = other.Id;
        again.TargetLocation = other.Location;
        w.System<SpellSystem>().RunImpact(caster, again);
        MarkShared(other, caster, spell);
    }

    // ------------------------------------------------------------------ a personal spell on the partner instead
    /// <summary>Caster's local int: 1 = their own ("You") spells and powers go onto the partner instead of themself.
    /// Caster's local object: the creature a script names as the partner for spells (a mount).</summary>
    public const string OntoLocal = "OW_SHARE_ONTO", OntoWithLocal = "OW_SHARE_ONTO_WITH";

    /// <summary>A spell whose target is "you": range P with no area. Powers need no UserType.</summary>
    static bool OfOneself(World w, int spell, bool power)
    {
        var t = SpellTable.Table(w);
        if (spell < 0 || !SpellTable.IsPersonal(w, spell) || !power && SpellTable.UserType(w, spell) != 1) return false;
        if (t.ColumnIndex("TargetShape") >= 0 && !t.IsEmpty(spell, "TargetShape")) return false;
        string raw = t.Get(spell, "TargetType").Trim();
        return !(raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(raw.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out int bits) && (bits & 4) != 0);
    }

    /// <summary>
    /// Who can take the caster's own spell in their place, being touched: for a power the psicrystal; for a spell the
    /// creature a script named, or else the familiar, or else the animal companion.
    /// </summary>
    static Creature? OntoPartner(World w, Creature caster, bool power)
    {
        if (power) return Rules.ForkPsicrystal.Of(w, caster) is { IsDead: false } crystal && Rules.ForkPsicrystal.Adjacent(crystal, caster) ? crystal : null;
        bool Touching(Creature x) => x != caster && !x.IsDead && !x.IsDestroyed && x.Area != null && x.Area == caster.Area
            && Vector3.Distance(caster.Position, x.Position) <= Touch;
        if (caster.Locals.Objects.TryGetValue(OntoWithLocal, out uint id) && id != GameObject.InvalidId)
            return w.Get(id) is Creature named && Touching(named) ? named : null;
        return w.AllObjects.OfType<Creature>()
            .Where(x => x.Master == caster.Id && x.AssociateType is NwRules.AssociateFamiliar or NwRules.AssociateCompanion && Touching(x))
            .OrderByDescending(x => x.AssociateType == NwRules.AssociateFamiliar).FirstOrDefault()
            ?? (Rules.ForkMountShare.MountOf(w, caster) is { } mount && Rules.ForkMountShare.Together(w, caster, mount) ? mount : null);   // request 737
    }

    /// <summary>
    /// Share Spells, the other half (PHB p.53; XPH p.22 for a psicrystal): a caster who has asked for it casts a spell
    /// whose target is "you" on the partner they touch instead, as a touch spell. Called as the spell takes effect; null
    /// when it stays on the caster. Run the spell with <see cref="Redirected.Info"/> and dispose afterwards: while it
    /// runs the partner counts as the caster's kind of creature, and what the script still put on the caster moves
    /// across. The book sets no distance on such a spell afterwards.
    /// </summary>
    public static Redirected? Onto(World w, Creature caster, SpellCastInfo info, int feat, bool power)
    {
        if (info.Target != caster.Id || feat >= 0 || caster.Locals.Ints.GetValueOrDefault(OntoLocal) == 0
            || !OfOneself(w, info.SpellId, power) || OntoPartner(w, caster, power) is not { } other) return null;
        var onto = info.Copy();
        onto.Target = other.Id;
        onto.TargetLocation = other.Location;
        var had = caster.Effects.Select(e => e.UniqueId).ToHashSet();
        var kind = ForkStack.AsRaceScope(other, caster.Race);
        return new Redirected(onto, () =>
        {
            kind.Dispose();
            var strays = CopyNew(w, caster, other, caster.Id, info.SpellId, had);
            if (strays.Count > 0) w.System<EffectSystem>().RemoveWhere(caster, e => strays.Contains(e.UniqueId));
        });
    }

    public sealed class Redirected(SpellCastInfo info, Action done) : IDisposable
    {
        public SpellCastInfo Info { get; } = info;
        public void Dispose() => done();
    }

    /// <summary>
    /// Puts on <paramref name="to"/> the lasting effects of a spell that appeared on <paramref name="from"/> since
    /// <paramref name="had"/> was taken, whatever the receiver is immune to; returns the originals' ids.
    /// </summary>
    public static HashSet<long> CopyNew(World w, Creature from, Creature to, uint creator, int spell, HashSet<long> had)
    {
        var k = EffectConstants.Of(w);
        var fresh = from.Effects.Where(e => !had.Contains(e.UniqueId) && !e.Hidden && e.SpellId == spell && e.Creator == creator
                && e.Type != k["EFFECT_TYPE_AREA_OF_EFFECT"] && e.Type != k["EFFECT_TYPE_SUMMON_CREATURE"])
            .GroupBy(e => e.LinkId).Select(g => g.ToList()).ToList();
        var originals = fresh.SelectMany(g => g).Select(e => e.UniqueId).ToHashSet();
        if (fresh.Count == 0 || to.IsDestroyed || to.IsDead) return [];
        var effects = w.System<EffectSystem>();
        effects.RemoveWhere(to, e => e.Creator == creator && e.SpellId == spell && !originals.Contains(e.UniqueId));
        foreach (var group in fresh)
        {
            var whole = group[0].Copy(false);
            whole.IgnoreImmunity = true;
            if (group.Count > 1)
                foreach (var part in group)
                {
                    var leaf = part.Copy(false);
                    leaf.IgnoreImmunity = true;
                    whole.Linked.Add(leaf);
                }
            float left = group[0].DurationType == k.Temporary ? (float)Math.Max(0.1, group[0].ExpiresAt - w.RuleTime) : 0;
            effects.Apply(whole, group[0].DurationType, to, left);
        }
        return originals;
    }

    /// <summary>Notes on the receiver who shared which spell, for <see cref="CheckShared"/>.</summary>
    public static void MarkShared(Creature other, Creature caster, int spell)
    {
        other.Locals.Objects[SharedByLocal] = caster.Id;
        var shared = Shared(other);
        shared.Add(spell);
        other.Locals.Strings[SharedSpellsLocal] = string.Join(",", shared);
    }

    static HashSet<int> Shared(Creature dragon) =>
        dragon.Locals.Strings.GetValueOrDefault(SharedSpellsLocal, "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(int.Parse).ToHashSet();

    /// <summary>Ends what was shared once the two are too far apart; coming back doesn't restore it.</summary>
    public static void CheckShared(World w, Creature dragon)
    {
        if (!dragon.Locals.Objects.TryGetValue(SharedByLocal, out uint id)) return;
        if (Rules.ForkPsicrystal.MasterOf(w, dragon) is { } owner && owner.Id == id)    // a psicrystal: adjacent
        {
            if (Rules.ForkPsicrystal.Adjacent(dragon, owner)) return;
        }
        else if (Rules.ForkMountShare.MasterOf(w, dragon) is { } rider && rider.Id == id)    // request 737: a special mount
        {
            if (Rules.ForkMountShare.Together(w, rider, dragon)) return;
        }
        else
        {
            float reach = ForkStack.SharedReach(w, dragon) ?? Apart;  // a companion familiar: 5 feet (tabletop), any distance (classic)
            if (w.Get(id) is Creature c && c.Area == dragon.Area && Vector3.Distance(c.Position, dragon.Position) <= reach) return;
        }
        var spells = Shared(dragon);
        w.System<EffectSystem>().RemoveWhere(dragon, e => e.Creator == id && spells.Contains(e.SpellId));
        dragon.Locals.Objects.Remove(SharedByLocal);
        dragon.Locals.Strings.Remove(SharedSpellsLocal);
    }
}
