using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Lies (a fork addition): who has lied this round, the Bluff that tells one, and what sees through it. A lie is
/// told with <see cref="Bluff"/> (a script) or by a player's chat marked as one; it stays on the liar for a round.
/// Sense Motive is the skills.2da row labelled SenseMotive, else a Wisdom check.
/// </summary>
public static class ForkLies
{
    /// <summary>A local float on the liar: the world's time when it last lied.</summary>
    public const string Local = "OW_LIED";
    /// <summary>A local int or an effect's tag (OW_GLIB_12): glibness on the liar, the caster level of it. Magic that tells lies must beat 15 + that.</summary>
    public const string GlibName = "OW_GLIB";
    public const int HunchDc = 20;
    /// <summary>A local string on the liar: the creatures that saw through its bluffs (";12;40;", object ids) until trust is won back.</summary>
    public const string SeenLocal = "OW_SEEN_THROUGH";
    const float Round = 6f;

    /// <summary>The d20; a test fixes it.</summary>
    public static Func<int> Dice = () => Random.Shared.Next(1, 21);

    public static void Mark(World w, Creature liar) => liar.Locals.Floats[Local] = (float)w.Time + 0.001f;

    /// <summary>Whether the creature has lied within the last round.</summary>
    public static bool Lied(World w, Creature c) =>
        c.Locals.Floats.GetValueOrDefault(Local) is > 0 and var at && w.Time - at <= Round;

    public static int SenseMotive(World w, Creature c, Creature? speaker = null)
    {
        var t = w.Resources.TwoDA("skills");
        for (int r = 0; r < t.RowCount; r++)
            if (t.Get(r, "Label").Replace("_", "").Equals("SenseMotive", StringComparison.OrdinalIgnoreCase))
                return CreatureRules.SkillRank(w, c, r) + ForkVersusCreature.SkillBonus(w, c, r, speaker);   // 接口 289
        return CreatureRules.Modifier(CreatureRules.AbilityScore(w, c, NwRules.AbilityWis));
    }

    /// <summary>
    /// The speaker lies to the listener: Bluff against Sense Motive, the listener adding <paramref name="doubt"/>
    /// (the lie is believable 0, a little hard to believe 5, hard 10, way out there 20; the listener wants to
    /// believe it -5). True when the lie is believed. Either way the speaker has lied this round, unless it can't lie
    /// (<see cref="ForkTruthZones.CannotLie"/>): then nothing is rolled and it has not lied.
    /// </summary>
    public static bool Bluff(World w, Creature speaker, Creature listener, int doubt = 0)
    {
        if (ForkTruthZones.CannotLie(w, speaker)) return false;   // 接口 260: it can't tell the lie at all
        Mark(w, speaker);
        int bluff = CreatureRules.SkillRank(w, speaker, Skills.SkillIds.Bluff) + ForkVersusCreature.SkillBonus(w, speaker, Skills.SkillIds.Bluff, listener),
            sense = SenseMotive(w, listener, speaker) + doubt
            - Combat.KensaiRules.DoubtPenalty(w, speaker, listener, Skills.SkillIds.Bluff);   // 278: doubted once, +10 against
        bluff += ForkLanguageEffects.TakeSkillPenalty(w, speaker, listener, Skills.SkillIds.Bluff);   // request 348 L4: a spoken lie
        int a = Dice() + bluff, b = Dice() + sense;
        bool believed = a > b || a == b && bluff >= sense;
        if (!believed) SawThrough(speaker, listener);
        return believed;
    }

    /// <summary>The listener saw through the speaker's bluff (a feint too, for what calls it); kept until <see cref="Trust"/>.</summary>
    public static void SawThrough(Creature speaker, Creature listener)
    {
        if (speaker == listener || Doubts(speaker, listener)) return;
        string seen = speaker.Locals.Strings.GetValueOrDefault(SeenLocal) ?? "";
        speaker.Locals.Strings[SeenLocal] = (seen.Length == 0 ? ";" : seen) + listener.Id + ";";
        speaker.Locals.Touch(SeenLocal);
    }

    /// <summary>Whether the listener once saw through the speaker's bluff and has not been won back.</summary>
    public static bool Doubts(Creature speaker, Creature listener) =>
        speaker.Locals.Strings.GetValueOrDefault(SeenLocal) is { Length: > 0 } seen && seen.Contains($";{listener.Id};", StringComparison.Ordinal);

    /// <summary>Trust won back: the listener no longer counts as having seen through the speaker. What wins it is the scripts'.</summary>
    public static void Trust(Creature speaker, Creature listener)
    {
        if (!Doubts(speaker, listener)) return;
        string seen = speaker.Locals.Strings[SeenLocal].Replace($";{listener.Id};", ";", StringComparison.Ordinal);
        if (seen == ";") speaker.Locals.Strings.Remove(SeenLocal); else speaker.Locals.Strings[SeenLocal] = seen;
        speaker.Locals.Touch(SeenLocal);
    }

    /// <summary>A hunch (Sense Motive against 20, anyone may try): true when it comes and the speaker has lied this round.</summary>
    public static bool Hunch(World w, Creature listener, Creature speaker) =>
        listener != speaker && Lied(w, speaker) && Dice() + SenseMotive(w, listener, speaker) >= HunchDc;

    /// <summary>Whether magic of that caster level gets past the creature's glibness: a caster level check against 15 + the glibness's.</summary>
    public static bool Pierces(World w, int casterLevel, Creature target) =>
        ForkSenses.Named(target, GlibName) is var glib && (glib <= 0 || Dice() + casterLevel >= 15 + glib);

    /// <summary>Discern lies and the like: whether the caster learns that the target has lied this round.</summary>
    public static bool Detect(World w, int casterLevel, Creature target) => Lied(w, target) && Pierces(w, casterLevel, target);
}
