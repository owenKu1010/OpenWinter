using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;
using OpenWinter.Game.Spells;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Utterances spoken natively while the native truename magic is played (request 621; ToM p.211–228). PRC8's real spells of an
/// utterance's normal and reverse forms (fork_utterance columns Normal, Reverse) are resolved here by the book: the Law of Sequence,
/// the Truespeak check (15 + twice the target's CR; one's own truename 15 + twice the HD + 2 with +4 on the check), the Law of
/// Resistance (+2 a success the same day), beating spell resistance for 5 more, the 20% failure in silence, spell resistance on a
/// reverse utterance, the save (10 + half the truenamer level + Charisma) and the effect.
/// <para>The effect is the row's <c>Effect</c> (normal) or <c>RevEffect</c> (reverse) cell, written in <see cref="ForkUtterEffects"/>;
/// a form whose cell is empty is left to PRC8's script (the handler returns false before doing anything), as is any utterance
/// spoken with Speak Unto the Masses or a metautterance switched on, until those are native too.</para>
/// <para>The Law of Sequence and the Law of Resistance keep PRC8's caster locals (PRC_LawOfSequence / PRC_LawOfResistance + the
/// normal form's spell), so the spellbook's lock and the rest that clears them work for both versions.</para>
/// </summary>
public static class ForkTruenamesCast
{
    public const int TruespeakSkill = 29;
    public const string SequenceLocal = "PRC_LawOfSequence", ResistanceLocal = "PRC_LawOfResistance", IgnoreSrLocal = "PRC_True_IgnoreSR",
        MassLocal = "PRC_True_SpeakMass";
    static readonly string[] MetaLocals = ["PRC_TrueMeta_Empower", "PRC_TrueMeta_Extend", "PRC_TrueMeta_Quicken"];

    /// <summary>PRC8's real utterance spells (3526–3639) and the fork's own (21422–21501): rows decide which are native.</summary>
    static readonly int[] Handled = [.. Enumerable.Range(3526, 3639 - 3526 + 1), .. Enumerable.Range(21422, 21501 - 21422 + 1)];

    [ModuleInitializer]
    internal static void Register() => ForkNativeSpells.Register(ForkTruenames.System, Speak, Handled);

    /// <summary>One fork_utterance row.</summary>
    public sealed record Row(string Label, ForkTruenames.Lexicon Lexicon, int Level, int Normal, int Reverse,
        int Rounds, int RevRounds, string Save, string RevSave, string Effect, string RevEffect);

    public static Row? RowOf(World w, int spell)
    {
        if (spell <= 0) return null;
        var t = w.Resources.TwoDA(ForkTruenames.UtteranceTable);
        for (int r = 0; r < t.RowCount; r++)
        {
            int normal = t.GetInt(r, "Normal", -1), reverse = t.GetInt(r, "Reverse", -1);
            if (normal != spell && reverse != spell) continue;
            string Cell(string col) { var s = t.Get(r, col).Trim(); return s == "****" ? "" : s; }
            return new Row(Cell("Label"), (ForkTruenames.Lexicon)t.GetInt(r, "Lexicon", 1), t.GetInt(r, "Level", 1), normal, reverse,
                t.GetInt(r, "Rounds", 0), t.GetInt(r, "RevRounds", 0), Cell("Save"), Cell("RevSave"), Cell("Effect"), Cell("RevEffect"));
        }
        return null;
    }

    /// <summary>The Truespeak DC against a creature, before the laws: one's own truename or 15 + twice its CR (a player's: its level).</summary>
    public static int BaseDc(Creature speaker, Creature target)
    {
        if (target == speaker) return ForkTruenames.SelfDc(Math.Max(1, speaker.TotalLevel)) - ForkTruenames.PersonalTruenameBonus;
        int cr = target.IsPC ? target.TotalLevel : (int)Math.Floor(target.ChallengeRating);
        return ForkTruenames.CreatureDc(cr);
    }

    static bool Speak(NativeSpell n)
    {
        var w = n.World;
        if (n.Caster is not Creature c) return false;
        var row = RowOf(w, n.SpellId);
        if (row == null || row.Normal <= 0) return false;
        bool reverse = n.SpellId == row.Reverse && row.Reverse != row.Normal;
        string spec = reverse ? row.RevEffect : row.Effect;
        if (spec.Length == 0 || !ForkUtterEffects.Parse(spec, out var parts)) return false;
        var l = c.Locals.Ints;
        if (l.GetValueOrDefault(MassLocal) != 0 || MetaLocals.Any(m => l.GetValueOrDefault(m) != 0)) return false;
        if (row.Lexicon != ForkTruenames.Lexicon.EvolvingMind || n.Target is not Creature target) return false;

        if (l.GetValueOrDefault(SequenceLocal + row.Normal) != 0)
        {
            Tell(w, c, "Law of Sequence: this utterance is still in effect.");
            return true;
        }
        if (c.Effects.Any(e => e.Type == EffectConstants.Of(w)["EFFECT_TYPE_SILENCE"]) && Random.Shared.Next(100) < ForkTruenames.SilenceFailurePercent)
        {
            Tell(w, c, "The silence garbles the truename: the utterance fails.");
            return true;
        }
        bool ignoreSr = l.GetValueOrDefault(IgnoreSrLocal) != 0;
        int dc = ForkTruenames.CheckDc(BaseDc(c, target), l.GetValueOrDefault(ResistanceLocal + row.Normal), ignoreSr);
        if (!CreatureRules.SkillCheck(w, c, TruespeakSkill, dc, versus: target))
        {
            Tell(w, c, $"Truespeak check failed (DC {dc}).");
            return true;
        }
        l[ResistanceLocal + row.Normal] = l.GetValueOrDefault(ResistanceLocal + row.Normal) + 1;
        if (reverse && !ignoreSr && target != c && n.Resisted(target)) return true;

        int level = Math.Max(1, PrcKnownLearning.Level(w, c, ForkTruenames.Truenamer));
        int saveDc = ForkTruenames.SaveDc(level, CreatureRules.AbilityModifier(w, c, NwRules.AbilityCha));
        int save = ForkUtterEffects.SaveOf(reverse ? row.RevSave : row.Save);
        if (save != 0 && n.Save(target, save, ForkUtterEffects.SaveTypeOf(parts), saveDc) != 0) return true;

        int rounds = reverse ? row.RevRounds : row.Rounds;
        ForkUtterEffects.Apply(n, target, parts, rounds, ForkTruenames.CasterLevel(level), saveDc);
        if (rounds > 0)
        {
            l[SequenceLocal + row.Normal] = 1;
            w.After(rounds * 6.0, () => c.Locals.Ints.Remove(SequenceLocal + row.Normal));
        }
        return true;
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.IsPC) w.Output?.SendMessage(c, text);
    }
}
