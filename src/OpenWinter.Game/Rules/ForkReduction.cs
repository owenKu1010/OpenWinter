using System.Runtime.CompilerServices;
using OpenWinter.Aurora.Formats;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>What a blow counts as against damage reduction (SRD 3.5, Damage Reduction).</summary>
[Flags]
public enum BlowTraits
{
    None = 0, Magic = 1, Epic = 2, Good = 4, Evil = 8, Lawful = 16, Chaotic = 32,
    Silver = 64, ColdIron = 128, Adamantine = 256, Bludgeoning = 512, Piercing = 1024, Slashing = 2048,
    /// <summary>Damage of a spell: no damage reduction stops it.</summary>
    Spell = 4096,
    /// <summary>The attacker is not flying (request 393, E53): a reduction that "grounded" overcomes stops only a flier's blows.</summary>
    Grounded = 8192,
    /// <summary>The blow counts as having an element (request 423: elemental weapons and creatures' reductions name one).</summary>
    Air = 16384, Earth = 32768, Fire = 65536, Water = 131072,
    /// <summary>The blow counts as psionic (request 564 item 9: a psionic weapon, or a creature that counts as such; "10/psionic" is overcome by it).</summary>
    Psionic = 262144,
    /// <summary>Eberron (request 581): byeshk overcomes a daelkyr's reduction, targath an Aerenal deathless's.</summary>
    Byeshk = 524288, Targath = 1048576,
    /// <summary>The blow takes no notice of hardness (request 777: OW_Grant "HardnessIgnore"); nothing to do with damage reduction.</summary>
    IgnoresHardness = 2097152,
}

/// <summary>
/// What overcomes a damage reduction: any one of the alternatives, each of which needs all of its traits at once
/// ("10/silver or cold iron" has two, "10/silver and magic" one). No alternative is "10/-", which nothing overcomes.
/// </summary>
public sealed class ReductionBypass
{
    public static readonly ReductionBypass Nothing = new(), Anything = new(BlowTraits.None), Magic = new(BlowTraits.Magic), Epic = new(BlowTraits.Epic);

    readonly BlowTraits[] _any;
    public ReductionBypass(params BlowTraits[] any) => _any = any;

    public bool OvercomeBy(BlowTraits blow) => _any.Any(need => (need & blow) == need);

    /// <summary>Whether a trait is one of those that overcome it.</summary>
    public bool Names(BlowTraits trait) => _any.Any(need => (need & trait) != 0);

    /// <summary>"-" for nothing, else trait names joined with "+" (all of them) and "|" (or): "silver|coldiron", "good+silver". Null when it is none of that.</summary>
    public static ReductionBypass? Parse(string text)
    {
        if (text.Trim() == "-") return Nothing;
        var any = new List<BlowTraits>();
        foreach (var alternative in text.Split('|'))
        {
            var need = BlowTraits.None;
            foreach (var name in alternative.Split('+', StringSplitOptions.TrimEntries))
            {
                // Names only: a number would parse as an enum too, and a comma as several.
                if (name.Length == 0 || !name.All(char.IsAsciiLetter) || !Enum.TryParse<BlowTraits>(name, true, out var trait) || trait == BlowTraits.None) return null;
                need |= trait;
            }
            any.Add(need);
        }
        return new(any.ToArray());
    }
}

/// <summary>
/// A blow as damage reduction meets it. Under tabletop rules (SRD 3.5) its traits decide; in the classic game
/// (OW_RULES_CLASSIC) its damage power does, as in the original.
/// </summary>
public readonly record struct ReductionBlow(int Power, bool Tabletop, BlowTraits Traits)
{
    /// <summary>The damage power the blow comes to where only a power is known (a dragon's reduction).</summary>
    public int EffectivePower => !Tabletop ? Power : (Traits & (BlowTraits.Epic | BlowTraits.Spell)) != 0 ? ForkReduction.PowerPlus6 : (Traits & BlowTraits.Magic) != 0 ? 1 : 0;

    /// <summary>Whether a reduction that has only a damage power stops the blow.</summary>
    public bool StoppedBy(int power) => Tabletop ? (Traits & BlowTraits.Spell) == 0 && !ForkReduction.FromPower(power).OvercomeBy(Traits) : Power < power;

    /// <summary>Whether a reduction that this overcomes stops the blow (tabletop rules only).</summary>
    public bool StoppedBy(ReductionBypass bypass) => (Traits & BlowTraits.Spell) == 0 && !bypass.OvercomeBy(Traits);

    /// <summary>Whether an EffectDamageReduction stops the blow.</summary>
    public bool StoppedBy(Effect e) => Tabletop ? (Traits & BlowTraits.Spell) == 0 && !ForkReduction.Of(e).OvercomeBy(Traits) : Power < e.Ints[1];
}

/// <summary>
/// Damage reduction by the book (a fork addition, tabletop rules; the module local OW_RULES_CLASSIC turns it off): what
/// overcomes it is magic, epic, an alignment, a material or a kind of damage, not how many plusses. Sources: the SRD's
/// Damage Reduction, Magic Weapons, Special Materials and Monk.
/// </summary>
public static partial class ForkReduction
{
    /// <summary>DAMAGE_POWER_* counts +1 to +5, then ENERGY (6), then +6 (7) and up.</summary>
    public const int PowerEnergy = 6, PowerPlus6 = 7;
    /// <summary>Which of an EffectDamageReduction's strings says what overcomes it (<see cref="ReductionBypass.Parse"/>).</summary>
    public const int BypassString = 0;

    const int IpReduction = 22, IpHolyAvenger = 36, IpMaterial = 85;
    const int MaterialAdamantine = 1, MaterialColdIron = 5, MaterialSilver = 13, MaterialAlchemicalSilver = 14;   // iprp_material
    const int KiMagicLevel = 4, KiLawfulLevel = 10, KiAdamantineLevel = 16;

    /// <summary>
    /// What overcomes a reduction that says only a power ("+N"), which is what scripts, items and saved games have. The
    /// tabletop has no "+2" to "+5": this one function decides what they become.
    /// </summary>
    public static ReductionBypass FromPower(int power) =>
        power <= 0 ? ReductionBypass.Anything : power < PowerEnergy ? ReductionBypass.Magic : ReductionBypass.Epic;

    /// <summary>What overcomes a damage reduction effect: what it says itself, else what its power comes to.</summary>
    public static ReductionBypass Of(Effect e) =>
        e.Strings[BypassString] is { Length: > 0 } text && ReductionBypass.Parse(text) is { } own ? own : FromPower(e.Ints[1]);

    /// <summary>
    /// fork_reduction.2da (Kind, Id, Amount, Bypass): what the book says overcomes a spell's reduction (Kind "spell", Id
    /// its spells.2da row) or a monster's own (Kind "appearance", Id its appearance.2da row), where the game's data
    /// says only "+N". Amount, when given, replaces the game's. Kind "race" (Id a racialtypes.2da row) is the reduction a
    /// race has by birth, which the game puts on the character's skin: there Amount says which of the skin's reductions
    /// is the race's (the others are a class's or a feat's and stay as they are), and a row for what the creature looks
    /// like comes first. Kind "feat" (Id a feat.2da row) is a reduction the feat gives of itself, which the game's
    /// data doesn't: Amount and Bypass are all of it. Check, when given, is what the row's label (spells.2da Label, appearance.2da LABEL,
    /// racialtypes.2da Label, feat.2da LABEL) must contain, "+" for all of the words and "|" for either: another set of haks may have
    /// something else in that row. Without the file the engine's own table (<see cref="BuiltInText"/>) is used.
    /// Tabletop rules only.
    /// </summary>
    public const string Table = "fork_reduction";
    static readonly ConditionalWeakTable<TwoDA, Dictionary<(int Kind, int Id), (int Amount, string Text, ReductionBypass Bypass, string Check)>> Lists = new();
    static readonly TwoDA BuiltIn = TwoDA.Parse(System.Text.Encoding.ASCII.GetBytes(BuiltInText));

    const int KindSpell = 0, KindAppearance = 1, KindRace = 2, KindFeat = 3;
    static readonly string[] KindNames = ["spell", "appearance", "race", "feat"];

    static Dictionary<(int Kind, int Id), (int Amount, string Text, ReductionBypass Bypass, string Check)> List(World w)
    {
        var t = w.Resources.TwoDA(Table);
        if (t.RowCount == 0) t = BuiltIn;
        // Request 608: a table in the hak adds to the built-in rows (the same Kind and Id replaces its row) instead of replacing the whole list.
        return Lists.GetValue(t, static t =>
        {
            var d = new Dictionary<(int, int), (int, string, ReductionBypass, string)>();
            foreach (var table in ReferenceEquals(t, BuiltIn) ? new[] { t } : new[] { BuiltIn, t })
                for (int i = 0; i < table.RowCount; i++)
                {
                    string text = table.Get(i, "Bypass") ?? "";
                    int kind = Array.FindIndex(KindNames, name => name.Equals(table.Get(i, "Kind"), StringComparison.OrdinalIgnoreCase));
                    if (kind >= 0 && table.GetInt(i, "Id", -1) is >= 0 and var id && ReductionBypass.Parse(text) is { } bypass)
                        d[(kind, id)] = (table.GetInt(i, "Amount", 0), text, bypass, table.Get(i, "Check") ?? "");
                }
            return d;
        });
    }

    static (int Amount, string Text, ReductionBypass Bypass)? Listed(World w, int kind, int id)
    {
        if (!List(w).TryGetValue((kind, id), out var found)) return null;
        if (found.Check.Length > 0)
        {
            string label = (kind switch
            {
                KindSpell => w.Resources.TwoDA("spells").Get(id, "Label"),
                KindAppearance => w.Resources.TwoDA("appearance").Get(id, "LABEL"),
                KindFeat => w.Resources.TwoDA("feat").Get(id, "LABEL"),
                _ => w.Resources.TwoDA("racialtypes").Get(id, "Label"),
            }) ?? "";
            if (!found.Check.Split('|').Any(words => words.Split('+').All(word => label.Contains(word, StringComparison.OrdinalIgnoreCase)))) return null;
        }
        return (found.Amount, found.Text, found.Bypass);
    }

    /// <summary>What a script wrote overcomes a damage reduction property (<see cref="ItemProperty.Bypass"/>), or null: its power decides.</summary>
    public static ReductionBypass? Of(ItemProperty ip) => ip.Bypass.Length > 0 ? ReductionBypass.Parse(ip.Bypass) : null;

    /// <summary>
    /// A copy of a damage reduction effect, or of a damage reduction property, that <paramref name="text"/> overcomes
    /// (<see cref="ReductionBypass.Parse"/>; "" goes back to its power). Every reduction linked in an effect gets it.
    /// Null when there is no reduction in it or the text can't be read (<see cref="BypassNotReduction"/>,
    /// <see cref="BypassUnreadable"/>). Written in the classic game too, where only the power counts.
    /// </summary>
    public static (object? Copy, int Result) WithBypass(World w, object reduction, string text)
    {
        bool unreadable = text.Length > 0 && ReductionBypass.Parse(text) == null;
        switch (reduction)
        {
            case Effect e:
                int type = EffectConstants.Of(w).DamageReduction;
                if (!e.Leaves.Any(l => l.Type == type)) return (null, BypassNotReduction);
                if (unreadable) return (null, BypassUnreadable);
                var copy = e.Copy();
                foreach (var leaf in copy.Leaves.Where(l => l.Type == type)) leaf.Strings[BypassString] = text;
                return (copy, 1);
            case ItemProperty ip when ip.Valid && ip.Type == IpReduction:
                if (unreadable) return (null, BypassUnreadable);
                // A new property, as a script's ItemProperty* functions make: not the one on an item it was read from.
                var changed = ip.Clone();
                changed.Bypass = text;
                changed.Id = new ItemProperty().Id;
                changed.OnItem = false;
                return (changed, 1);
            default:
                return (null, BypassNotReduction);
        }
    }

    /// <summary>Results of <see cref="WithBypass"/>.</summary>
    public const int BypassNotReduction = -1, BypassUnreadable = -2;

    /// <summary>A spell's damage reduction being applied: what the book says overcomes it, unless the effect says itself.</summary>
    public static void Stamp(World w, Effect e)
    {
        if (e.SpellId < 0 || e.Type != EffectConstants.Of(w).DamageReduction || e.Strings[BypassString].Length > 0 || !Pnp(w)) return;
        if (Listed(w, KindSpell, e.SpellId) is not { } listed) return;
        e.Strings[BypassString] = listed.Text;
        if (listed.Amount > 0) e.Ints[0] = listed.Amount;
    }

    /// <summary>What the book says of the reduction of a creature that looks like this one (its hide's), or null.</summary>
    public static (int Amount, ReductionBypass Bypass)? Hide(World w, Creature c) =>
        Listed(w, KindAppearance, c.AppearanceType) is { } listed ? (listed.Amount, listed.Bypass) : null;

    /// <summary>
    /// The same for one reduction of <paramref name="amount"/> on its skin: what it looks like, or else what its race
    /// has by birth when the amount is the race's.
    /// </summary>
    public static (int Amount, ReductionBypass Bypass)? Hide(World w, Creature c, int amount) =>
        Hide(w, c) ?? (Listed(w, KindRace, c.Race) is { } born && (born.Amount <= 0 || born.Amount == amount) ? (born.Amount, born.Bypass) : null);

    /// <summary>The traits a blow has by its damage power alone (EffectDamage, NWNX DealDamage).</summary>
    public static BlowTraits TraitsOfPower(int power) =>
        power >= PowerEnergy ? BlowTraits.Magic | BlowTraits.Epic : power > 0 ? BlowTraits.Magic : BlowTraits.None;

    static BlowTraits Kinds(int damageTypes) =>
        ((damageTypes & CombatK.DamageBludgeoning) != 0 ? BlowTraits.Bludgeoning : 0)
        | ((damageTypes & CombatK.DamagePiercing) != 0 ? BlowTraits.Piercing : 0)
        | ((damageTypes & CombatK.DamageSlashing) != 0 ? BlowTraits.Slashing : 0);

    /// <summary>Whether damage reduction is played by the book: the tabletop rules without <see cref="PnpRule.DamageReduction"/> left out.</summary>
    static bool Pnp(World w) => w.Pnp(PnpRule.DamageReduction);

    /// <summary>A blow of this power and these DAMAGE_TYPE_* bits; <paramref name="traits"/> when a weapon struck it.</summary>
    public static ReductionBlow Blow(World w, int power, BlowTraits? traits, int damageTypes) =>
        Pnp(w) ? new(power, true, traits ?? TraitsOfPower(power) | Kinds(damageTypes)) : new(power, false, BlowTraits.None);

    /// <summary>What a weapon's blow counts as, or null in the classic game.</summary>
    public static BlowTraits? Traits(World w, CreatureCombatRules rules, AttackContext a, WeaponStats s)
    {
        if (!Pnp(w)) return null;
        var traits = Kinds(CreatureCombatRules.WeaponDamageBits(s));
        int enhancement = Math.Max(rules.Enhancement(a), rules.EnchantArrow(a));
        bool launched = a.Ranged && !a.Thrown;

        foreach (var p in rules.Props(a, rules.WeaponItem(a)))
        {
            traits |= Alignment(p);
            // In a paladin's hands a holy avenger is a holy weapon.
            if (p.Type == IpHolyAvenger && CreatureRules.EffectiveClassLevel(a.Attacker, NwRules.ClassPaladin) > 0) traits |= BlowTraits.Good;
            if (p.Type == (a.Ranged ? CombatK.IpExtraRangedDamageType : CombatK.IpExtraMeleeDamageType) && p.SubType is >= 0 and <= 2)
                traits |= Kinds(p.SubType switch { 0 => CombatK.DamageBludgeoning, 1 => CombatK.DamagePiercing, _ => CombatK.DamageSlashing });
            if (!launched) traits |= Material(p);
        }
        // Ammunition gains its launcher's magic and alignment; what it is made of and its own magic are its own.
        if (launched && a.Ammo != null)
            foreach (var p in rules.Props(a, a.Ammo))
            {
                traits |= Alignment(p) | Material(p);
                if (p.Type == CombatK.IpEnhancement) enhancement = Math.Max(enhancement, CreatureRules.PropertyValue(w, p));
            }
        // Request 581: the material row of the weapon (or of its ammunition) says what the blow counts as (DrBypass).
        traits |= ForkMaterial.Traits(w, launched && a.Ammo != null ? a.Ammo : rules.WeaponItem(a));
        if (enhancement >= 1 || ForkWeaponMarks.Magic(rules.WeaponItem(a))) traits |= BlowTraits.Magic;   // request 563 item 6: a weapon marked as magic
        if (ForkWeaponMarks.Psionic(rules.WeaponItem(a))) traits |= BlowTraits.Psionic;
        if (enhancement >= 6) traits |= BlowTraits.Epic;
        if (a.Weapon?.Locals.Ints.GetValueOrDefault(ForkRelicEffects.ClawLocal) == 1) traits |= BlowTraits.Magic;   // request 651: a relic's claws

        if (s.Unarmed || a.Unarmed) traits |= KiStrike(w, a.Attacker) | Fists(Combat.BrawlerRules.FistPower(w, a.Attacker));
        if (a.CreatureWeapon || s.Creature) traits |= Natural(w, a.Attacker);
        traits |= TemplateStrikes(w, a.Attacker);   // requests 696, 767
        if (a.Weapon != null && a.Weapon.Locals.Strings.TryGetValue(CountsAsLocal, out var ofWeapon)) traits |= Named(ofWeapon);   // request 704: fork_natural Bypass
        traits |= CountsAs(a.Attacker) | ForkBonuses.GrantedElements(w, a.Attacker);   // request 423: OW_Grant "Penetration|Element:Fire"
        traits |= ForkBonuses.StruckAs(w, a.Attacker, a.Ranged);   // request 777: OW_Grant "StrikeAs|Good", "HardnessIgnore"
        // Only when a row of the table asks about it, so that the blows of every other game stay what they were.
        if (!CreatureRules.IsFlying(a.Attacker) && List(w).Values.Any(v => v.Bypass.Names(BlowTraits.Grounded))) traits |= BlowTraits.Grounded;
        return traits;
    }

    /// <summary>
    /// Holy, unholy, axiomatic and anarchic: bonus damage against the opposite side (iprp_aligngrp: 2 lawful, 3 chaotic,
    /// 4 good, 5 evil). A bonus against one of the nine alignments says nothing.
    /// </summary>
    static BlowTraits Alignment(ItemProperty p) => p.Type != CombatK.IpDamageVsAlignGroup ? 0 : p.SubType switch
    {
        2 => BlowTraits.Chaotic, 3 => BlowTraits.Lawful, 4 => BlowTraits.Evil, 5 => BlowTraits.Good, _ => 0,
    };

    static BlowTraits Material(ItemProperty p) => p.Type != IpMaterial ? 0 : p.CostTableValue switch
    {
        MaterialAdamantine => BlowTraits.Adamantine,
        MaterialColdIron => BlowTraits.ColdIron,
        MaterialSilver or MaterialAlchemicalSilver => BlowTraits.Silver,
        _ => 0,
    };

    /// <summary>A brawler's fists count as a magic weapon, and from +6 as an epic one.</summary>
    static BlowTraits Fists(int power) => (power >= 1 ? BlowTraits.Magic : 0) | (power >= 6 ? BlowTraits.Epic : 0);

    /// <summary>A monk's fists: magic at 4th level, lawful at 10th, adamantine at 16th; the feats count for whoever else has them.</summary>
    static BlowTraits KiStrike(World w, Creature c)
    {
        bool Has(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
        int monk = ForkRelicEffects.AbilityLevel(w, c, NwRules.ClassMonk);   // request 598
        bool epic = Has(CombatK.FeatEpicKiStrike4) || Has(CombatK.FeatEpicKiStrike5);
        bool adamantine = monk >= KiAdamantineLevel || Has(CombatK.FeatKiStrike3);
        bool lawful = adamantine || monk >= KiLawfulLevel || Has(CombatK.FeatKiStrike2);
        bool magic = lawful || epic || monk >= KiMagicLevel || Has(CombatK.FeatKiStrike);
        return (magic ? BlowTraits.Magic : 0) | (lawful ? BlowTraits.Lawful : 0) | (adamantine ? BlowTraits.Adamantine : 0) | (epic ? BlowTraits.Epic : 0);
    }

    /// <summary>Creature string, and the tag prefix of an effect (OW_WEAPON_COUNTS_AS:Evil;Magic): what every blow of the creature counts as against damage reduction (request 396).</summary>
    public const string CountsAsLocal = "OW_WEAPON_COUNTS_AS", CountsAsTag = CountsAsLocal + ":";

    /// <summary>The traits a list of names says (as <see cref="CountsAsLocal"/> reads them).</summary>
    static BlowTraits Named(string text)
    {
        var traits = BlowTraits.None;
        foreach (var name in text.Split(new[] { ';', ',', '+', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (name.All(char.IsAsciiLetter) && Enum.TryParse<BlowTraits>(name, true, out var t) && t != BlowTraits.None && t != BlowTraits.Spell && t != BlowTraits.Grounded && t != BlowTraits.IgnoresHardness)
                traits |= t == BlowTraits.Epic ? BlowTraits.Magic | BlowTraits.Epic : t;
        return traits;
    }

    /// <summary>
    /// What the creature's weapons count as besides what they are (a "magic circle" aura, a spell like align weapon on the
    /// creature itself): trait names joined by ';' ',' '+' ('|' too): Magic, Epic, Good, Evil, Lawful, Chaotic, Silver, ColdIron,
    /// Adamantine, Bludgeoning, Piercing, Slashing, Air, Earth, Fire, Water. The creature string <see cref="CountsAsLocal"/> and the tags of its effects
    /// are all counted. Names that are not these are ignored. Tabletop rules (the caller).
    /// </summary>
    static BlowTraits CountsAs(Creature c)
    {
        var traits = BlowTraits.None;
        void Read(string text) => traits |= Named(text);
        if (c.Locals.Strings.TryGetValue(CountsAsLocal, out var own)) Read(own);
        foreach (var e in c.Effects)
            if (e.Tag.StartsWith(CountsAsTag, StringComparison.Ordinal)) Read(e.Tag[CountsAsTag.Length..]);
        return traits;
    }

    /// <summary>Creature string (request 469, "alignment attack (lawful)" of a clockwork repairer; PnP): the alignments its natural weapons count as against damage reduction, Lawful, Chaotic, Good, Evil joined by ';'.</summary>
    public const string AlignedAttackLocal = "OW_ALIGNED_ATTACK";

    static BlowTraits AlignedAttack(Creature c)
    {
        var traits = BlowTraits.None;
        if (!c.Locals.Strings.TryGetValue(AlignedAttackLocal, out var text)) return traits;
        foreach (var name in text.Split(new[] { ';', ',', '+', '|' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (name.All(char.IsAsciiLetter) && Enum.TryParse<BlowTraits>(name, true, out var t) && t is BlowTraits.Lawful or BlowTraits.Chaotic or BlowTraits.Good or BlowTraits.Evil)
                traits |= t;
        return traits;
    }

    /// <summary>fork_template StrikeAs (request 696): every blow of the creature, with a natural weapon, a fist or a weapon it holds (request 767).</summary>
    static BlowTraits TemplateStrikes(World w, Creature c)
    {
        var traits = BlowTraits.None;
        foreach (var name in ForkTemplates.StrikeAs(w, c))
            if (name.All(char.IsAsciiLetter) && Enum.TryParse<BlowTraits>(name, true, out var strike) && strike is BlowTraits.Magic or BlowTraits.Lawful or BlowTraits.Chaotic or BlowTraits.Good or BlowTraits.Evil)
                traits |= strike;
        return traits;
    }

    /// <summary>
    /// The natural weapons of a creature whose own reduction magic (or epic) weapons overcome count as such. Its own is
    /// its hide's, or a dragon's: a spell or a worn item doesn't make it so.
    /// </summary>
    static BlowTraits Natural(World w, Creature c)
    {
        var traits = BlowTraits.None;
        void Add(ReductionBypass own)
        {
            if (own.Names(BlowTraits.Epic)) traits |= BlowTraits.Magic | BlowTraits.Epic;
            else if (own.Names(BlowTraits.Magic)) traits |= BlowTraits.Magic;
        }
        if (c.Equipment.TryGetValue(EquipSlot.CreatureArmour, out var hide))
            foreach (var p in hide.Properties)
                if (p.Valid && p.Type == IpReduction)
                    Add(Of(p) ?? Hide(w, c, w.Resources.TwoDA("iprp_soakcost").GetInt(p.CostTableValue, "Amount", 0))?.Bypass ?? FromPower(ItemPropertyRules.ProtectionPower(p.SubType)));
        if (BaelnornRules.EmptyDice(w, c) > 0) traits |= BlowTraits.Magic;   // a Baelnorn's natural weapons are magic
        traits |= AlignedAttack(c);
        if (ForkTemplates.MagicNatural(w, c)) traits |= BlowTraits.Magic;   // request 696: a template's DR /magic
        if (ForkDragons.DamageReduction(w, c) > 0) Add(ForkDragons.DamageReduction(w, c, 1) > 0 ? ReductionBypass.Epic : ReductionBypass.Magic);
        return traits;
    }

    const int FeatBarbarian1 = 196, FeatBarbarian2 = 332, FeatBarbarian3 = 333, FeatBarbarian4 = 334, FeatBarbarianEpic = 1067;
    const int FeatDefender = 948, FeatPerfectSelf = 216, FeatEpic3 = 492, FeatEpic6 = 493, FeatEpic9 = 494;

    /// <summary>
    /// The reduction a class or a feat gives, against a blow. By the book (SRD Barbarian, Dwarven Defender, Monk, the
    /// epic feat Damage Reduction): a barbarian 1/- at 7th level and one more every three, a dwarven defender 3/- at 6th
    /// and three more every four, of which the better counts; the epic feat's 3, 6 or 9 adds to it; Perfect Self is
    /// 10/magic. In the classic game the feats decide as in the original: the barbarian's 1 to 4 at levels 11 to 20 and
    /// one more every three past 20, the defender's the same as by the book, Perfect Self 20/+1, and all of them add up.
    /// By the book the feats of fork_reduction.2da (Kind "feat") give theirs too.
    /// </summary>
    public static int OfClass(World w, GameObject o, ReductionBlow blow)
    {
        if (o is not Creature c || (blow.Traits & BlowTraits.Spell) != 0) return 0;
        bool Has(int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);
        int barbarian = CreatureRules.EffectiveClassLevel(c, NwRules.ClassBarbarian), defender = CreatureRules.EffectiveClassLevel(c, NwRules.ClassDwarvenDefender);
        int epic = Math.Max(Has(FeatEpic9) ? 9 : Has(FeatEpic6) ? 6 : Has(FeatEpic3) ? 3 : 0, Combat.BrawlerRules.Reduction(w, c));
        int ofDefender = defender >= 6 && (blow.Tabletop || Has(FeatDefender)) ? 3 + 3 * ((defender - 6) / 4) : 0;
        if (blow.Tabletop)
        {
            int always = Math.Max(barbarian >= 7 ? (barbarian - 4) / 3 : 0, ofDefender) + epic;
            int best = Math.Max(always, Has(FeatPerfectSelf) && blow.StoppedBy(ReductionBypass.Magic) ? 10 : 0);
            foreach (var ((kind, feat), _) in List(w))
            {
                // A feat's own, and what a race is born with whether or not the game's data put it on the skin (what it looks like comes first).
                if (!(kind == KindFeat ? Has(feat) : kind == KindRace && c.Race == feat && Hide(w, c) == null)) continue;
                if (Listed(w, kind, feat) is { Amount: > 0 } given && given.Amount > best && blow.StoppedBy(given.Bypass)) best = given.Amount;
            }
            return best;
        }
        int ofBarbarian = Has(FeatBarbarianEpic) ? 4 + Math.Max(0, (barbarian - 20) / 3) : Has(FeatBarbarian4) ? 4 : Has(FeatBarbarian3) ? 3 : Has(FeatBarbarian2) ? 2 : Has(FeatBarbarian1) ? 1 : 0;
        return Math.Max(ofBarbarian + ofDefender + epic, Has(FeatPerfectSelf) && blow.Power < 1 ? 20 : 0);
    }

    /// <summary>GetIsWeaponEffective by the book: whether the weapon overcomes every reduction the target has.</summary>
    public static bool WeaponEffective(World w, Creature attacker, Item? weapon, GameObject target, bool offHand)
    {
        var rules = new CreatureCombatRules(w);
        var a = rules.Context(attacker, target, weapon, offHand, w.System<CombatSystem>().Dice);
        var blow = ForkTemplates.SwapReduction(target, Blow(w, 0, Traits(w, rules, a, rules.Stats(weapon)), 0));
        if (ItemPropertyRules.ItemDamageReduction(w, target, blow) > 0) return false;
        return !EffectQueries.Active(target, EffectConstants.Of(w).DamageReduction, attacker).Any(e => blow.StoppedBy(e));
    }
}
