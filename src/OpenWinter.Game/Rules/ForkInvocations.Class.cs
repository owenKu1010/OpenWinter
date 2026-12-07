using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using CombatK = OpenWinter.Game.Combat.CombatK;

namespace OpenWinter.Game.Rules;

/// <summary>
/// The warlock's passive class features under the native invocations (CAr p.7–8): damage reduction x/cold iron, energy
/// resistance against the two energies picked at 10th level (PRC8's picks, feats 4461–4465, stay the record of the choice),
/// and Deceive Item (take 10 on Use Magic Device). Kept about once a second by <see cref="ForkPassive"/>; PRC8's
/// inv_warlock (which gave DR /+3 and item-property resistances) is not run while the native version is played
/// (fork_system PrcScripts), so what else it gave is kept here too: the hellfire warlock's fire resistance 10 from its 2nd
/// level and its hellfire shape feats for the shapes known, the Shadowmaster's shades feat, and Paragon Visionary's senses
/// (ultravision, see invisibility, Spot / Listen / Sense Motive + twice Wisdom, at least 6). When the native version isn't
/// played, or under the classic rules, everything here is taken back.
/// </summary>
public static class ForkInvocationsClass
{
    public const int Warlock = 112, HellfireWarlock = 162;
    public const int Shadowmaster = 4473, ShadowmasterShades = 4485, ParagonVisionary = 4472;
    /// <summary>The hellfire warlock's shape feats and the shape invocation (PRC8's real spell) each goes with.</summary>
    public static readonly (int Invocation, int Feat)[] HellfireShapes =
        [(18058, 23533), (18056, 23534), (18062, 23535), (18099, 23536), (18125, 23537), (18126, 23538), (18142, 23539)];
    public const string FeatsLocal = "OW_INV_FEATS";
    /// <summary>PRC8's energy resistance picks: acid, cold, electricity, fire, sonic.</summary>
    public const int ResistAcid = 4461, ResistCold = 4462, ResistElectrical = 4463, ResistFire = 4464, ResistSonic = 4465;
    public const string EffectTag = "OW_INV_CLASS", SignLocal = "OW_INV_CLASS_SIGN", TakeTenMarker = "OW_INV_TAKE10";
    const string UseMagicDevice = "UseMagicDevice";

    static readonly (int Feat, int Damage)[] Resistances =
    [
        (ResistAcid, CombatK.DamageAcid), (ResistCold, CombatK.DamageCold), (ResistElectrical, CombatK.DamageElectrical),
        (ResistFire, CombatK.DamageFire), (ResistSonic, CombatK.DamageSonic),
    ];

    /// <summary>What the class features come to: reduction, (damage type, amount) resistances, take 10 on Use Magic Device.</summary>
    public readonly record struct Wanted(int Reduction, (int Damage, int Amount)[] Resist, bool DeceiveItem, int VisionarySkill = 0)
    {
        public string Sign => $"{Reduction}|{string.Join(',', Resist.Select(r => $"{r.Damage}:{r.Amount}"))}|{(DeceiveItem ? 1 : 0)}|{VisionarySkill}";
        public int EffectCount => (Reduction > 0 ? 1 : 0) + Resist.Length + (VisionarySkill > 0 ? 5 : 0);
    }

    /// <summary>The features a warlock of this level with these feats has (pure; <see cref="Sync"/> applies them).</summary>
    public static Wanted Of(int warlockLevel, Func<int, bool> hasFeat, int hellfireLevel = 0, int wisdomModifier = 0)
    {
        int resist = ForkInvocations.EnergyResistance(warlockLevel);
        var picked = Resistances.Select(r => (r.Damage, Amount: (resist > 0 && hasFeat(r.Feat) ? resist : 0)
            + (r.Damage == CombatK.DamageFire && hellfireLevel >= 2 ? 10 : 0))).Where(r => r.Amount > 0).ToArray();
        int visionary = hasFeat(ParagonVisionary) ? Math.Max(2 * wisdomModifier, 6) : 0;
        return new Wanted(ForkInvocations.ColdIronReduction(warlockLevel), picked, warlockLevel >= 4, visionary);
    }

    /// <summary>The feats given here: hellfire shapes for the shapes known, the Shadowmaster's shades.</summary>
    public static List<int> FeatsOf(int hellfireLevel, ICollection<int> knownInvocations, Func<int, bool> hasFeat)
    {
        var want = new List<int>();
        if (hellfireLevel > 0) want.AddRange(HellfireShapes.Where(h => knownInvocations.Contains(h.Invocation)).Select(h => h.Feat));
        if (hasFeat(Shadowmaster)) want.Add(ShadowmasterShades);
        return want;
    }

    public static void Sync(World w, Creature c)
    {
        if (c.IsDestroyed) return;
        int level = CreatureRules.ClassLevel(c, Warlock), hellfire = CreatureRules.ClassLevel(c, HellfireWarlock);
        bool on = level > 0 && ForkInvocations.On(w);
        var given = Given(c);
        bool Has(int f) => c.Feats.Contains(f) && !given.Contains(f);
        var want = on ? Of(level, Has, hellfire, CreatureRules.AbilityModifier(w, c, 4)) : new Wanted(0, [], false);
        ApplyEffects(w, c, want);
        TakeTen(c, want.DeceiveItem);
        GiveFeats(w, c, on ? FeatsOf(hellfire, KnownReal(w, c), Has) : [], given);
    }

    /// <summary>
    /// The cold iron reduction and the energy resistances come from the class (CAr p.7): request 637 adds a heritage feat's to them
    /// (fork_feat_stack, Fey Skin and Fiendish Resistance) when the effect's tag names <see cref="ForkFeatStack.ClassSourceTag"/>.
    /// </summary>
    static readonly string SourcedTag = EffectTag + " " + ForkFeatStack.ClassSourceTag;

    /// <summary>One of the effects the class lays (tagged either way).</summary>
    public static bool Mine(Effect e) => e.Tag == EffectTag || e.Tag == SourcedTag;

    static void ApplyEffects(World w, Creature c, Wanted want)
    {
        string sign = want.Sign;
        int count = want.EffectCount - (want.VisionarySkill > 0 && SenseMotive(w) < 0 ? 1 : 0);
        if (sign == c.Locals.Strings.GetValueOrDefault(SignLocal, "") && c.Effects.Count(Mine) == count) return;
        var system = w.System<EffectSystem>();
        system.RemoveWhere(c, Mine, includeHidden: true);
        var k = EffectConstants.Of(w);
        if (want.Reduction > 0)
        {
            var dr = new Effect { Type = k.DamageReduction, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = SourcedTag };
            dr.Ints[0] = want.Reduction;
            dr.Strings[ForkReduction.BypassString] = "coldiron";
            system.Apply(dr, k.Permanent, c, 0);
        }
        foreach (var (damage, amount) in want.Resist)
        {
            var e = new Effect { Type = k.DamageResistance, SubType = k.Supernatural, Creator = c.Id, SpellId = -1, Tag = SourcedTag };
            e.Ints[0] = damage; e.Ints[1] = amount;
            system.Apply(e, k.Permanent, c, 0);
        }
        if (want.VisionarySkill > 0)
        {
            Apply(new Effect { Type = CombatK.EffectUltravision });
            Apply(new Effect { Type = CombatK.EffectSeeInvisible });
            foreach (int skill in new[] { Skills.SkillIds.Spot, Skills.SkillIds.Listen, SenseMotive(w) })
            {
                if (skill < 0) continue;
                var e = new Effect { Type = NwRules.EffectSkillIncrease };
                e.Ints[0] = skill; e.Ints[1] = want.VisionarySkill;
                Apply(e);
            }
        }
        if (count == 0) c.Locals.Strings.Remove(SignLocal); else c.Locals.Strings[SignLocal] = sign;

        void Apply(Effect e)
        {
            e.SubType = k.Extraordinary; e.Creator = c.Id; e.SpellId = -1; e.Tag = EffectTag;
            system.Apply(e, k.Permanent, c, 0);
        }
    }

    static int SenseMotive(World w)
    {
        var t = w.Resources.TwoDA("skills");
        for (int r = 0; r < t.RowCount; r++) if (t.Get(r, "Label").Replace(" ", "").Equals("SenseMotive", StringComparison.OrdinalIgnoreCase)) return r;
        return -1;
    }

    static List<int> KnownReal(World w, Creature c)
    {
        var list = new List<int>();
        foreach (int cls in new[] { Warlock, HellfireWarlock })
            if (PrcKnownLearning.SystemOf(cls) != null)
                foreach (var (_, spell, _) in PrcKnownLearning.Known(w, c, cls)) list.Add(PrcKnownLearning.RealSpell(w, cls, spell));
        return list;
    }

    static List<int> Given(Creature c) =>
        (c.Locals.Strings.GetValueOrDefault(FeatsLocal) ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();

    // As a monster class's feats are kept (ForkMonsterClass.SyncFeats): only the feats put there here are taken out again.
    static void GiveFeats(World w, Creature c, List<int> want, List<int> given)
    {
        if (want.Count == 0 && given.Count == 0) return;
        bool changed = false;
        foreach (int f in given.Where(f => !want.Contains(f)).ToList()) { c.Feats.Remove(f); given.Remove(f); changed = true; }
        foreach (int f in want)
            if (!given.Contains(f) && !c.Feats.Contains(f)) { c.Feats.Add(f); given.Add(f); changed = true; }
        if (!changed) return;
        if (given.Count > 0) c.Locals.Strings[FeatsLocal] = string.Join(';', given); else c.Locals.Strings.Remove(FeatsLocal);
        c.Locals.Touch(FeatsLocal);
        w.MarkChanged(c);
    }

    // Deceive Item: Use Magic Device joins OW_TAKE10; only the entry put there here is taken out again.
    static void TakeTen(Creature c, bool want)
    {
        bool given = c.Locals.Ints.GetValueOrDefault(TakeTenMarker) != 0;
        if (want == given) return;
        var parts = (c.Locals.Strings.GetValueOrDefault(ForkSkillIf.TakeTenLocal) ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (want)
        {
            if (parts.Any(p => p.Equals(UseMagicDevice, StringComparison.OrdinalIgnoreCase))) return;   // someone else's already: not ours to take back
            parts.Add(UseMagicDevice);
            c.Locals.Ints[TakeTenMarker] = 1;
        }
        else
        {
            int at = parts.FindLastIndex(p => p.Equals(UseMagicDevice, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) parts.RemoveAt(at);
            c.Locals.Ints.Remove(TakeTenMarker);
        }
        if (parts.Count == 0) c.Locals.Strings.Remove(ForkSkillIf.TakeTenLocal);
        else c.Locals.Strings[ForkSkillIf.TakeTenLocal] = string.Join(';', parts);
        c.Locals.Touch(ForkSkillIf.TakeTenLocal);
        c.Locals.Touch(TakeTenMarker);
    }
}
