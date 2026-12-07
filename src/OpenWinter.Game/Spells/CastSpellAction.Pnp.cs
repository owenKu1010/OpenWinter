using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Spells;

/// <summary>
/// Quickened and spontaneous casting by the book (a fork addition; <see cref="Skills.SkillSystem.ClassicRulesVariable"/>
/// keeps the way the game plays). Decided here, where every cast passes, so it holds for the quickbar, the radial menu,
/// item targets, creatures and scripts alike:
/// one quickened spell a round (a prepared quickened spell waits for the next one; Automatic and Sudden Quicken simply
/// leave a second spell unquickened and are not used up); metamagic on a spontaneous spell makes it a full-round cast;
/// a quickened spell never draws an attack of opportunity. That a spontaneous caster can't quicken at all is in
/// <see cref="SpellSlots"/>. A round is six seconds from the last quickened spell. Spell-like abilities, feats and items
/// have no metamagic and are untouched.
/// </summary>
public sealed partial class CastSpellAction
{
    const float QuickRound = CombatSystem.RoundSeconds;

    /// <summary>This cast mustn't take the free Quicken: the round's quickened spell is used.</summary>
    bool _noQuicken;

    /// <summary>The free metamagic this cast mustn't take: a second Quicken in the round, Silent on a bard spell.</summary>
    int Held(World w) =>
        IsPower ? ~0 :                                   // no metamagic of any kind rides on a psionic power
        (_noQuicken ? NwRules.MetaQuicken : 0)
        | (_slot != null && SpellSlots.BardMayNotSilence(w, _slot.Class) ? NwRules.MetaSilent : 0);

    int Allowed(World w, int meta) => meta & ~Held(w);

    /// <summary>A psionic power of the fork's psionics: no verbal or somatic parts, no counterspelling, its own script.</summary>
    bool IsPower => _slot?.Kind == SlotKind.Power;

    static bool QuickSpent(World w, GameObject owner) =>
        w.Pnp(PnpRule.Metamagic) && owner is Creature c && w.Time - c.LastQuickCastAt < QuickRound;

    /// <summary>A prepared quickened spell can't go off yet: the caster's quickened spell this round is used.</summary>
    bool QuickMustWait(World w, GameObject owner) =>
        (_slot != null || StolenId > 0) && FeatId < 0 && !IsItem && !Fake && ((_slot?.Meta ?? SlotlessMeta) & NwRules.MetaQuicken) != 0 && QuickSpent(w, owner);

    /// <summary>Request 733: this cast used one of the day's times that metamagic takes no extra time.</summary>
    bool _fastMeta;

    /// <summary>Metamagic on a spontaneously cast spell: the cast takes the whole round, Haste or not.</summary>
    bool FullRoundSpontaneous(World w, GameObject owner) =>
        !_fastMeta && _slot != null && FeatId < 0 && !IsItem && (_slot.Song || (IsPower ? owner is Creature m && Rules.ForkPsionics.TakesRound(w, Spell, m, Class)
            : w.Pnp(PnpRule.Metamagic) && (_slot.Kind == SlotKind.Known || _slot.Spontaneous) && _slot.Meta != NwRules.MetaNone
              && (_slot.Meta & ~(owner is Creature c ? Rules.ForkMetaMagic.QuickSpontaneous(w, c) : 0)) != 0));

    /// <summary>
    /// Whether Haste speeds up casting, as in the original (two spells a round). By the book (3.5) it gives an extra attack,
    /// speed and bonuses, no further spell: part of the <see cref="PnpRule.Metamagic"/> choice.
    /// </summary>
    public static bool HasteSpeedsCasting(World w) => (!w.Pnp(PnpRule.Metamagic) || Rules.ForkEdition.Is30(w)) && !Combat.RulesToggles.HasteNoDoubleCast;

    static bool Rushed(World w, GameObject owner) => owner is Creature c && HasteSpeedsCasting(w) && CreatureRules.IsHasted(c);

    /// <summary>Whether casting a quickened spell draws attacks of opportunity (only the original's hasted casters do).</summary>
    public static bool QuickenedProvokes(World w, bool hasted) => hasted && !w.Pnp(PnpRule.Metamagic);

    /// <summary>接口 282: this manifestation rides the round's bonus action.</summary>
    bool _bonus;

    /// <summary>Whether this cast, as asked, manifests a psionic power of the creature's own.</summary>
    bool WouldManifest(World w, Creature c) => !Fake && !IsItem && !Cheat && !FormAbility && FeatId < 0
        && SpellSlots.Find(w, c, Spell, MetaMagic, Class, DomainLevel, Spontaneous, anyMetaInClass: FromPlayer) is { Kind: SlotKind.Power };

    /// <summary>A power that takes the whole round is no business of the bonus action, unless it is quickened (<paramref name="cost"/> swift).</summary>
    int ManifestCost(World w, Creature c, int cost) => cost == Combat.TurnEconomy.Standard && Rules.ForkPsionics.TakesRound(w, Spell, c, Class) ? Combat.TurnEconomy.FullRound : cost;

    /// <summary>接口 282: whether this cast would take the bonus action instead of <paramref name="cost"/>.</summary>
    public bool RidesBonus(World w, Creature c, int cost) => WouldManifest(w, c) && Rules.ForkPsionics.BonusReady(w, c, ManifestCost(w, c, cost));

    /// <summary>Request 599: why this cast, if it manifests a power with <paramref name="cost"/>, is refused by the extra-action rule; null when it is not.</summary>
    public string? MultitaskRefusal(World w, Creature c, int cost) => WouldManifest(w, c) ? Rules.ForkPsionics.MultitaskRefusal(w, c, ManifestCost(w, c, cost)) : null;

    /// <summary>The cast starts: a power counts as the round's; true when it rides the bonus action.</summary>
    public bool StartsManifest(World w, Creature c, int cost) => _bonus = WouldManifest(w, c) && Rules.ForkPsionics.NoteManifest(w, c, ManifestCost(w, c, cost));

    /// <summary>
    /// Whether this cast would be quickened, by its slot or for free: the turn-rules option counts it as a swift action.
    /// </summary>
    public bool WouldQuicken(World w, Creature c)
    {
        if (ForkQuickBreath.Applies(w, c, Spell)) return true;   // request 643
        var slot = SpellSlots.Find(w, c, Spell, MetaMagic, Class, DomainLevel, Spontaneous, anyMetaInClass: FromPlayer);
        if (slot is { Kind: SlotKind.Ability, Ability.Swift: true }) return true;     // a swift granted ability (接口 242)
        if (slot is { Kind: SlotKind.Power }) return (slot.Options & (int)Rules.ForkPsionics.Option.Quicken) != 0;   // Quicken Power
        if (slot == null || slot.Kind == SlotKind.Ability) return MetaMagic != SpellSlots.MetaAny && (MetaMagic & NwRules.MetaQuicken) != 0;
        int own = CreatureRules.SpellLevelFor(w, c, slot.Class, Spell);
        int free = QuickSpent(w, c) ? 0 : (slot.SpellLevel >= 0 ? ForkMetaMagic.AutoMeta(w, c, slot.SpellLevel) : 0)
            | ForkMetaMagic.PendingSudden(w, c, Spell, slot.Meta, slot.SpellLevel >= 0 ? slot.SpellLevel : own >= 0 ? own : SpellTable.Innate(w, Spell))
            | ForkIncantatrix.PendingInstant(w, c, Spell, slot.Class, own >= 0 ? own : SpellTable.Innate(w, Spell), slot.Meta)
            | (QuickSpent(w, c) ? 0 : ForkRuneCircleCasting.Quicken(w, c));
        return ((slot.Meta | free) & NwRules.MetaQuicken) != 0;
    }
}
