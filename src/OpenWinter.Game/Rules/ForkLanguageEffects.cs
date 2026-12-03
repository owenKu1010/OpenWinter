using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Skills;

namespace OpenWinter.Game.Rules;

/// <summary>
/// What not sharing a language costs (request 348; tabletop rules with languages only, nothing under the classic ones).
/// L1: a save against a language-dependent spell cast by one the target doesn't understand gets +4; such a spell that
/// allows no save (fork_lang_spells NoSave 1) grants a Will save where it asks about spell resistance. L2-L4: Persuade
/// -5, Intimidate -2 and a spoken Bluff -5 against a creature that doesn't understand the speaker (a feint is body
/// language and costs nothing). Tongues, comprehend languages and telepathy spare it as they do speech.
/// </summary>
public static class ForkLanguageEffects
{
    /// <summary>Spell: a spells.2da row that depends on language; NoSave 1: it allows no save of its own.</summary>
    public const string SpellTable = "fork_lang_spells";
    /// <summary>prc_spells.2da Descriptor: Language-Dependent.</summary>
    const int LanguageDependentBit = 0x2000;
    public const int SaveBonusAmount = 4, PersuadePenalty = -5, IntimidatePenalty = -2, BluffPenalty = -5;
    const int SkillPersuade = 12, SkillIntimidate = 24;

    /// <summary>
    /// Whether the listener can't understand what the speaker says to it: the language the speaker chose to speak, or,
    /// when it chose none, any it has (and telepathy, tongues). A speaker with no language isn't using words: false.
    /// </summary>
    public static bool NotUnderstood(World w, Creature speaker, Creature listener)
    {
        if (speaker == listener) return false;
        int language = ForkSpeech.Language(w, speaker);                   // -1: no language rules, or no language
        if (language < 0 || ForkSpeech.Hears(w, speaker, listener, language)) return false;
        bool chose = speaker.Locals.Ints.GetValueOrDefault(ForkLanguages.SpeakingLocal) - 1 == language;
        return chose || !ForkLanguages.CanTalk(w, speaker, listener);
    }

    /// <summary>What the language costs a check of the skill made by talking to the listener: 0 or a penalty.</summary>
    public static int SkillPenalty(World w, Creature speaker, GameObject? listener, int skill)
    {
        int penalty = skill switch { SkillPersuade => PersuadePenalty, SkillIntimidate => IntimidatePenalty, SkillIds.Bluff => BluffPenalty, _ => 0 };
        return penalty != 0 && listener is Creature other && NotUnderstood(w, speaker, other) ? penalty : 0;
    }

    /// <summary><see cref="SkillPenalty"/>, telling both sides in the log when there is one.</summary>
    public static int TakeSkillPenalty(World w, Creature speaker, GameObject? listener, int skill)
    {
        int penalty = SkillPenalty(w, speaker, listener, skill);
        if (penalty != 0) Tell(w, speaker, (Creature)listener!, $"{Name(w, speaker)} 对 {Name(w, (Creature)listener!)} : 语言不通 : 检定 {penalty}");
        return penalty;
    }

    /// <summary>The spell's row in <see cref="SpellTable"/>, -1 for none.</summary>
    static int Row(World w, int spell)
    {
        var t = w.Resources.TwoDA(SpellTable);
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Spell", -1) == spell) return r;
        return -1;
    }

    /// <summary>Whether the spell depends on language: a row of fork_lang_spells, or the descriptor in prc_spells.</summary>
    public static bool LanguageDependent(World w, int spell)
    {
        if (spell < 0) return false;
        if (Row(w, spell) >= 0) return true;
        var t = w.Resources.TwoDA("prc_spells");
        return spell < t.RowCount && (CreatureRules.Hex(t.Get(spell, "Descriptor")) & LanguageDependentBit) != 0;
    }

    static bool AllowsNoSave(World w, int spell) => Row(w, spell) is >= 0 and var r && w.Resources.TwoDA(SpellTable).GetInt(r, "NoSave", 0) != 0;

    static Creature? CasterOf(World w, GameObject? o) => o as Creature ?? (o is AreaOfEffect cloud ? w.Get(cloud.Creator) as Creature : null);

    /// <summary>L1: the bonus on a save against the spell, 4 or 0.</summary>
    public static int SaveBonus(World w, Creature target, GameObject? versus, int spell) =>
        LanguageDependent(w, spell) && !AllowsNoSave(w, spell) && CasterOf(w, versus) is { } caster && NotUnderstood(w, caster, target) ? SaveBonusAmount : 0;

    /// <summary><see cref="SaveBonus"/>, with a line in the log when there is one.</summary>
    public static int TakeSaveBonus(World w, Creature target, GameObject? versus, int spell)
    {
        int bonus = SaveBonus(w, target, versus, spell);
        if (bonus != 0) Tell(w, target, CasterOf(w, versus)!, $"{Name(w, target)} : 听不懂施法者的语言 : 豁免 +{bonus}");
        return bonus;
    }

    /// <summary>L1 for a spell with no save of its own: true when the target, not understanding, makes the Will save it gets.</summary>
    public static bool Shrugs(World w, GameObject caster, GameObject target, int spell)
    {
        if (target is not Creature c || !AllowsNoSave(w, spell) || CasterOf(w, caster) is not { } by || !NotUnderstood(w, by, c)) return false;
        Tell(w, c, by, $"{Name(w, c)} : 听不懂施法者的语言 : 可做意志豁免");
        return CreatureRules.RollSpellSave(w, c, NwRules.SaveWill, CreatureRules.SpellSaveDC(w, by), NwRules.SaveTypeAll, by, spell) != CreatureRules.SaveFailed;
    }

    static string Name(World w, Creature c) => c.Name.Resolve(w.Resources.Talk);

    static void Tell(World w, Creature a, Creature b, string text)
    {
        if (w.Output == null) return;
        if (a.HasPlayer) w.Output.SendFeedback(a, text, FeedbackKind.SavingThrow);
        if (b.HasPlayer && b != a) w.Output.SendFeedback(b, text, FeedbackKind.SavingThrow);
    }

    /// <summary>LanguagePenalty (push the speaker, the listener, the skill; pops the status, then 0 or the penalty).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "LanguagePenalty")]
    static void PenaltyCall(Nwnx.NwnxCall n)
    {
        int skill = n.PopInt();
        var listener = n.PopObject<Creature>();
        var speaker = n.PopObject<Creature>();
        bool ok = speaker != null && listener != null;
        n.Push(ok ? SkillPenalty(n.World, speaker!, listener, skill) : 0);
        n.Push(ok ? 1 : 2);
    }
}
