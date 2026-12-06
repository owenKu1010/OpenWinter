using OpenWinter.Game.Inventory;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Persistence;
using OpenWinter.Game.Rules;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Combat;

/// <summary>
/// The Occult Slayer (Complete Warrior 66-68; a fork addition). The class level behind its feats is fork_classfeat.2da's. Which
/// feats are spell-like abilities is decided by fork_sla.2da: a feat whose spell runs a script that starts with one of the
/// Script entries is one.
/// </summary>
public static class OccultSlayerRules
{
    public const int FeatDefense = 27296, FeatBond = 27297, FeatVicious = 27298, FeatCloak = 27301;
    public const string BlankTag = "ZH_OS_BLANK";
    /// <summary>PRC8's nondetection spell: its detecting and scrying scripts ask whether the target is under it.</summary>
    public const int SpellNondetection = 2077;
    const string OwnerLocal = "ZH_OS_OWNER", ItemLocal = "ZH_OS_ITEM", TypeLocal = "ZH_OS_TYPE", Table = "fork_sla";
    /// <summary>prc_spells.2da Descriptor: mind-affecting.</summary>
    const int MindAffecting = 0x10000;

    /// <summary>What a weapon's bonding would take (or why it can't be).</summary>
    public const int BondNow = 1, BondByPractice = 2, NotSlayer = -1, WrongWeapon = -2, Bonded = -3, WrongType = -4, OldStillHeld = -5, NotMasterwork = -10;

    static bool Has(World w, Creature c, int feat) => CreatureRules.HasFeat(w, c, feat, ignoreUses: true);

    static CreatureCombatRules Rules(World w) => (CreatureCombatRules)w.System<CombatSystem>().Rules;

    static string Uuid(World w, GameObject o) => w.System<PersistenceSystem>().GetUuid(o);

    // ------------------------------------------------------------------ magic and those who use it

    static bool IsAbilityScript(World w, string script)
    {
        if (script.Length == 0) return false;
        var t = w.Resources.TwoDA(Table);
        for (int i = 0; i < t.RowCount; i++)
            if (t.Get(i, "Script") is { Length: > 0 } start && script.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>A spell or a spell-like ability, not another kind of feat.</summary>
    public static bool IsMagic(World w, int spell)
    {
        if (spell < 0) return false;
        var t = SpellTable.Table(w);
        return spell < t.RowCount && (t.GetInt(spell, "UserType", 0) == 1 || IsAbilityScript(w, t.Get(spell, "ImpactScript")));
    }

    /// <summary>The creature can cast spells, manifests powers or has a spell-like ability.</summary>
    public static bool IsCaster(World w, Creature c)
    {
        foreach (var a in c.SpellAbilities)
            if (IsMagic(w, a.Spell)) return true;
        var psionic = w.Resources.TwoDA("fork_psionics");
        foreach (var cls in c.Classes)
        {
            for (int row = 0; row < psionic.RowCount; row++)
                if (psionic.GetInt(row, "Class", -1) == cls.Class) return true;
            if (!CreatureRules.IsSpellCaster(w, cls.Class)) continue;
            for (int level = 0; level <= 9; level++)
                if (cls.KnownSpells[level].Count > 0 || cls.Memorized[level].Any(m => m.Spell >= 0) || CreatureRules.SpellSlots(w, c, cls.Class, level) > 0) return true;
        }
        var feats = w.Resources.TwoDA("feat");
        var spells = SpellTable.Table(w);
        foreach (int feat in c.Feats)
            if (feats.GetInt(feat, "SPELLID", -1) is >= 0 and var spell && spell < spells.RowCount && IsAbilityScript(w, spells.Get(spell, "ImpactScript"))) return true;
        return false;
    }

    /// <summary>Magical Defense: +1, +2 and +3 (at 3rd and 5th level) on saves against spells and spell-like abilities.</summary>
    public static int SaveBonus(World w, Creature c, int spell) =>
        spell >= 0 && Has(w, c, FeatDefense) && DervishRules.Level(w, c, FeatDefense) is > 0 and var level && IsMagic(w, spell) ? (level + 1) / 2 : 0;

    // ------------------------------------------------------------------ the weapon bond

    /// <summary>A creature's lasting variables sit on its skin too, which travels between modules where the variables don't.</summary>
    static Item? Skin(Creature c) => c.Equipment.GetValueOrDefault(EquipSlot.CreatureArmour);

    static string Chosen(Creature c) =>
        c.Locals.Strings.GetValueOrDefault(ItemLocal) ?? Skin(c)?.Locals.Strings.GetValueOrDefault(ItemLocal) ?? "";

    /// <summary>The base item of the bonded weapon + 1, 0 before the first.</summary>
    static int ChosenType(Creature c) =>
        c.Locals.Ints.TryGetValue(TypeLocal, out int v) ? v : Skin(c)?.Locals.Ints.GetValueOrDefault(TypeLocal) ?? 0;

    public static bool IsBonded(World w, Creature c, Item? weapon) =>
        weapon != null && weapon.Locals.Strings.GetValueOrDefault(OwnerLocal) is { Length: > 0 } owner && Has(w, c, FeatBond)
        && owner == Uuid(w, c) && (Chosen(c) is not { Length: > 0 } chosen || chosen == Uuid(w, weapon));

    /// <summary>A hit with the bonded weapon (or with what it shoots) on a caster deals 1d6 more.</summary>
    public static bool BondStrikes(World w, AttackContext a) =>
        a.Target is Creature t && IsBonded(w, a.Attacker, a.Weapon) && IsCaster(w, t);

    static bool Holds(World w, Creature c, string uuid) =>
        w.System<PersistenceSystem>().ByUuid(uuid) is Item item && w.System<InventorySystem>().Owner(item) == c;

    /// <summary>Properties that are no magic: limits on who uses the item, weight, quality, material, looks, tools and traps.</summary>
    public static bool IsMundane(int type) => type is 55 or 62 or 63 or 64 or 65 or 66 or 70 or 79 or 80 or 81 or 83 or 86;

    static bool LabelIs(World w, string table, int row, params string[] words)
    {
        var t = w.Resources.TwoDA(table);
        return row >= 0 && row < t.RowCount && t.Get(row, "Label") is { Length: > 0 } label
            && words.Any(x => label.Contains(x, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Masterwork or better: it has the quality, is of a material that is always masterwork (DMG 283-284), or has any lasting
    /// magical property (a magic weapon is always masterwork).
    /// </summary>
    public static bool IsMasterwork(World w, Item item) => item.Properties.Any(p => p.DurationType == ItemRules.DurationPermanent && p.Type switch
    {
        86 => LabelIs(w, "iprp_qualcost", p.CostTableValue, "masterwork", "godlike"),
        79 => LabelIs(w, "iprp_matcost", p.CostTableValue, "adamant", "mithr", "darkwood", "dragonhide"),
        _ => !IsMundane(p.Type),
    });

    /// <summary>
    /// What bonding the weapon in the main hand takes. The first is bonded at once; when it is lost another of the same type can
    /// take its place, after a day of practice for each character level. By the book it has to be masterwork at least.
    /// </summary>
    public static int Quote(World w, Creature c)
    {
        if (!Has(w, c, FeatBond)) return NotSlayer;
        var item = c.Equipment.GetValueOrDefault(EquipSlot.RightHand);
        if (item == null || !Rules(w).IsWeapon(item) || item.StackSize > 1) return WrongWeapon;
        if (IsBonded(w, c, item)) return Bonded;
        if (ForkClassRules.Pnp(w) && !IsMasterwork(w, item)) return NotMasterwork;
        int type = ChosenType(c);
        if (type == 0) return BondNow;
        if (type != item.BaseItem + 1) return WrongType;
        return Chosen(c) is { Length: > 0 } old && Holds(w, c, old) ? OldStillHeld : BondByPractice;
    }

    /// <summary>Bonds the weapon in the main hand (the script has seen to the practice).</summary>
    public static int Bond(World w, Creature c)
    {
        int how = Quote(w, c);
        if (how < 0) return how;
        var item = c.Equipment[EquipSlot.RightHand];
        if (Chosen(c) is { Length: > 0 } old && w.System<PersistenceSystem>().ByUuid(old) is Item gone) gone.Locals.Strings.Remove(OwnerLocal);
        item.Locals.Strings[OwnerLocal] = Uuid(w, c);
        string id = Uuid(w, item);
        foreach (GameObject? o in new GameObject?[] { c, Skin(c) })
        {
            if (o == null) continue;
            o.Locals.Strings[ItemLocal] = id;
            o.Locals.Ints[TypeLocal] = item.BaseItem + 1;
        }
        return how;
    }

    // ------------------------------------------------------------------ the mind and the cloak

    static bool Blank(GameObject o)
    {
        foreach (var e in o.Effects)
            if (e.Tag == BlankTag) return true;
        return false;
    }

    /// <summary>Blank Thoughts: no mind-affecting magic works, fear included.</summary>
    public static bool Immune(Creature c, int immunity) => immunity is NwRules.ImmunityMind or NwRules.ImmunityFear && Blank(c);

    /// <summary>Blank Thoughts keeps off an effect of a mind-affecting spell, helpful ones too.</summary>
    public static bool Refuses(World w, GameObject target, Effect e)
    {
        if (e.SpellId < 0 || e.Tag == BlankTag || !Blank(target) || e.Type == EffectConstants.Of(w).VisualEffect) return false;
        var t = w.Resources.TwoDA("prc_spells");
        return e.SpellId < t.RowCount && (CreatureRules.Hex(t.Get(e.SpellId, "Descriptor")) & MindAffecting) != 0;
    }

    static Creature? Cloaked(World w, GameObject? o)
    {
        var c = o as Creature ?? (o is Item item ? w.System<InventorySystem>().Owner(item) as Creature : null);
        return c != null && Has(w, c, FeatCloak) ? c : null;
    }

    static bool IsDivination(World w, int spell) => spell >= 0 && SpellTable.Get(w, spell, "School").Equals("D", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Nondetection Cloak: a divination aimed at the slayer (or at something it carries) fails unless its caster makes a caster
    /// level check against 11 + the class level. An ally's helpful divination isn't kept off.
    /// </summary>
    public static bool Cloaks(World w, GameObject caster, SpellCastInfo info)
    {
        if (!IsDivination(w, info.SpellId) || !IsMagic(w, info.SpellId)) return false;
        if (w.Get(info.Target) is Creature blind && blind != caster && ForkPsiClassRules.Blind(w, blind)
            && (SpellTable.Hostile(w, info.SpellId) || caster is not Creature || !w.Factions.IsFriendOf(caster, blind))) return true;
        if (Cloaked(w, w.Get(info.Target)) is not { } c || c == caster) return false;
        if (!SpellTable.Hostile(w, info.SpellId) && caster is Creature && w.Factions.IsFriendOf(caster, c)) return false;
        return w.System<CombatSystem>().Dice.Roll(20) + Math.Max(1, info.CasterLevel) < 11 + DervishRules.Level(w, c, FeatCloak);
    }

    /// <summary>
    /// GetHasSpellEffect for the spell scripts that detect or scry: the slayer is always under nondetection. Not for a
    /// spell aimed at the slayer, which <see cref="Cloaks"/> has already judged.
    /// </summary>
    public static bool SeemsUndetectable(World w, GameObject? asking, GameObject o, int spell) =>
        spell == SpellNondetection && asking != null && asking != o && o is Creature seen && (ForkPsiClassRules.Blind(w, seen) || Cloaked(w, o) != null)
        && !(asking.LastSpell is { } cast && cast.Target == o.Id && IsDivination(w, cast.SpellId));

    // ------------------------------------------------------------------ for the scripts

    /// <summary>OccultBondQuote (push the slayer): 1 bonds at once, 2 after practice, negative why not.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "OccultBondQuote")]
    static void QuoteCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c ? Quote(n.World, c) : NotSlayer);

    /// <summary>OccultBond (push the slayer): bonds the weapon in its main hand; the answers of OccultBondQuote.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "OccultBond")]
    static void BondCall(Nwnx.NwnxCall n) => n.Push(n.PopObject() is Creature c ? Bond(n.World, c) : NotSlayer);

    /// <summary>OccultReady (push the slayer, then the caster): 1 when the strike is readied, -1 when it can't be.</summary>
    [Nwnx.NwnxFunc("OpenWinter", "OccultReady")]
    static void ReadyCall(Nwnx.NwnxCall n)
    {
        var target = n.PopObject();
        n.Push(n.PopObject() is Creature c && target is Creature t && n.World.System<CombatSystem>().ReadyViciousStrike(c, t) ? 1 : -1);
    }
}
