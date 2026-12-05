using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Skills;
using OpenWinter.Game.Society;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Language effects of the fork's own (request 349), played only while <see cref="PnpRule.LanguageExtras"/> is (it
/// belongs to <see cref="PnpRule.Languages"/>): classic rules and the part left out change nothing.
/// <list type="bullet">
/// <item>X1, war cry: a foe going into combat against a player shouts in its own language (a line of fork_lang_cry);
/// who understands it has +2 initiative that round against them and +1 on its first save against them.</item>
/// <item>X2, parley (<see cref="Parley"/>, scripts call it): a Persuade check to a hostile creature, +2 in its own
/// language; made, it stops fighting.</item>
/// <item>X3, kinship in trade: in a merchant's own language (not Common) one buys 5% cheaper and sells 5% dearer.</item>
/// <item>X4, guessing (<see cref="Guess"/>): a secret dialogue choice may be guessed with a DC 20 Intelligence check.</item>
/// </list>
/// </summary>
public static class ForkLanguageExtras
{
    /// <summary>Language: a fork_language row; Line: what its speakers cry (text with _ for spaces, or a strref).</summary>
    public const string CryTable = "fork_lang_cry";
    /// <summary>On a listener: the foes whose cry it understood (";id;id;"), when, and whether the save bonus is left.</summary>
    public const string CryFromLocal = "OW_CRY_FROM", CryAtLocal = "OW_CRY_AT", CrySaveLocal = "OW_CRY_SAVE";
    /// <summary>On a foe: who has tried to talk it down (";id;"). On the world's creature: when its side last cried.</summary>
    public const string ParleyLocal = "OW_PARLEY_TRIED", CriedLocal = "OW_CRIED_AT";
    /// <summary>On a store: the creature that keeps it (set as the store is opened from its script; a module may set it).</summary>
    public const string KeeperLocal = "OW_STORE_KEEPER";
    const string GuessPrefix = "OW_LANG_GUESS_";

    public const int CryInitiative = 2, CrySave = 1, ParleyBonus = 2, ParleyDc = 25, RushedPenalty = -10, TradePercent = 5, GuessDc = 20;
    const float CryRange = 30f, FirstRound = 6f, CryAgain = 60f;
    const double ParleyPeace = 600;
    const int SkillPersuade = 12;

    public static bool On(World w) => w.Pnp(PnpRule.LanguageExtras);

    static bool PlayerSide(World w, Creature c) => c.IsPC || w.Get<Creature>(c.Master) is { IsPC: true };

    // ------------------------------------------------------------------ X1 war cry

    /// <summary>A creature goes into combat: a foe of the players cries out, once in a while for its side.</summary>
    public static void Entered(World w, Creature c, GameObject? foe)
    {
        if (!On(w) || c.IsDead || c.Area == null || PlayerSide(w, c) || foe is not Creature target || !PlayerSide(w, target)) return;
        var side = w.AllObjects.OfType<Creature>()
            .Where(x => x.Area == c.Area && !x.IsDead && x.Faction == c.Faction && !PlayerSide(w, x) && System.Numerics.Vector3.Distance(x.Position, c.Position) <= CryRange)
            .ToList();
        double now = w.Time;
        if (side.Any(x => x.Locals.Floats.GetValueOrDefault(CriedLocal) is > 0 and var at && now - at < CryAgain)) return;
        int language = ForkLanguages.Native(w, c);
        if (language < 0 || !ForkLanguages.CanSpeak(w, c, language)) return;
        var t = w.Resources.TwoDA(CryTable);
        var lines = new List<string>();
        for (int r = 0; r < t.RowCount; r++)
            if (t.GetInt(r, "Language", -1) == language && t.Get(r, "Line") is { Length: > 0 } cell) lines.Add(ForkSpeech.Cell(w, cell));
        if (lines.Count == 0) return;                                     // no data: nobody cries
        c.Locals.Floats[CriedLocal] = (float)now + 0.001f;
        int was = c.Locals.Ints.GetValueOrDefault(ForkLanguages.SpeakingLocal);
        c.Locals.Ints[ForkLanguages.SpeakingLocal] = language + 1;
        w.Speak(c, lines[Random.Shared.Next(lines.Count)], 0);
        if (was == 0) c.Locals.Ints.Remove(ForkLanguages.SpeakingLocal);
        else c.Locals.Ints[ForkLanguages.SpeakingLocal] = was;
        foreach (var listener in w.AllObjects.OfType<Creature>().Where(x => x.IsPC && x.Area == c.Area && !x.IsDead
                     && System.Numerics.Vector3.Distance(x.Position, c.Position) <= CryRange).ToList())
            if (ForkSpeech.Hears(w, c, listener, language)) Warn(w, listener, side);
    }

    /// <summary>The listener understood the cry of these.</summary>
    public static void Warn(World w, Creature listener, IEnumerable<Creature> foes)
    {
        listener.Locals.Strings[CryFromLocal] = ";" + string.Concat(foes.Select(x => x.Id + ";"));
        listener.Locals.Floats[CryAtLocal] = (float)w.Time + 0.001f;
        listener.Locals.Ints[CrySaveLocal] = 1;
        Tell(w, listener, "你听懂了敌人的战吼：这一轮先攻 +2，对他们的第一次豁免 +1");
    }

    /// <summary>+2 within the round of a cry the creature understood.</summary>
    public static int InitiativeBonus(World w, Creature c) =>
        On(w) && c.Locals.Floats.GetValueOrDefault(CryAtLocal) is > 0 and var at && w.Time - at <= FirstRound ? CryInitiative : 0;

    /// <summary>+1 on the first save against one whose cry the creature understood; spends it.</summary>
    public static int TakeSave(World w, Creature c, GameObject? versus)
    {
        if (c.Locals.Ints.GetValueOrDefault(CrySaveLocal) == 0 || !On(w) || versus == null) return 0;
        uint foe = versus is AreaOfEffect cloud ? cloud.Creator : versus.Id;
        if (!(c.Locals.Strings.GetValueOrDefault(CryFromLocal) ?? "").Contains($";{foe};", StringComparison.Ordinal)) return 0;
        c.Locals.Ints.Remove(CrySaveLocal);
        Tell(w, c, "听懂了战吼：豁免 +1");
        return CrySave;
    }

    // ------------------------------------------------------------------ X2 parley

    /// <summary>
    /// The speaker talks a hostile creature down: Persuade against <paramref name="dc"/> (0: 25), +2 when it speaks the
    /// target's own language, the penalty of <see cref="ForkLanguageEffects"/> when it isn't understood, -10 (rushed)
    /// when the target already fights. 1 made (the target is at peace with the speaker and its party), 0 failed,
    /// -1 not to be tried (the part is left out, not hostile, mindless, tried before).
    /// </summary>
    public static int Parley(World w, Creature speaker, Creature target, int dc = 0)
    {
        if (!On(w) || speaker == target || target.IsDead || target.IsPC || CreatureRules.AbilityScore(w, target, NwRules.AbilityInt) < 3) return -1;
        if (!w.Factions.IsEnemyOf(target, speaker)) return -1;
        string tried = target.Locals.Strings.GetValueOrDefault(ParleyLocal) ?? ";";
        if (tried.Contains($";{speaker.Id};", StringComparison.Ordinal)) return -1;
        target.Locals.Strings[ParleyLocal] = tried + speaker.Id + ";";
        int native = ForkLanguages.Native(w, target);
        bool theirs = native >= 0 && ForkLanguages.CanSpeak(w, speaker, native);
        int bonus = (theirs ? ParleyBonus : ForkLanguageEffects.SkillPenalty(w, speaker, target, SkillPersuade))
            + (target.InCombat ? RushedPenalty : 0);
        var roll = w.System<SkillSystem>().Check(speaker, SkillPersuade, dc > 0 ? dc : ParleyDc, bonus, versus: target);
        if (!roll.Success) return 0;
        var side = Society.PartyService.Of(w).PartyOf(speaker).Append(speaker).Distinct().ToList();
        foreach (var member in side)
        {
            w.Factions.SetTemporary(target, member, 50, false, ParleyPeace);
            w.Factions.SetTemporary(member, target, 50, false, ParleyPeace);
            w.System<CombatSystem>().StopBetween(member, target);
        }
        return 1;
    }

    // ------------------------------------------------------------------ X3 kinship in trade

    /// <summary>The percent the keeper's countryman gets off buying and on top selling: 5 or 0.</summary>
    public static int Kinship(World w, Creature? customer, GameObject store)
    {
        if (customer == null || !On(w) || !store.Locals.Objects.TryGetValue(KeeperLocal, out var id) || w.Get<Creature>(id) is not { } keeper || keeper == customer) return 0;
        int native = ForkLanguages.Native(w, keeper);
        return native >= 0 && native != ForkLanguages.Common(w) && ForkLanguages.CanSpeak(w, customer, native) ? TradePercent : 0;
    }

    // ------------------------------------------------------------------ X4 guessing

    /// <summary>
    /// Whether a creature may take what is said in a language: 1 it understands, 2 it guessed (DC 20 Intelligence check,
    /// rolled once for this speaker and language), 0 neither.
    /// </summary>
    public static int Guess(World w, Creature c, int language, GameObject? speaker = null, Func<int>? die = null)
    {
        if (ForkLanguages.Understands(w, c, language)) return 1;
        if (!On(w)) return 0;
        string key = GuessPrefix + language + "_" + (speaker?.Tag ?? "");
        int had = c.Locals.Ints.GetValueOrDefault(key);
        if (had == 0)
        {
            int roll = die?.Invoke() ?? Random.Shared.Next(1, 21), mod = CreatureRules.AbilityModifier(w, c, NwRules.AbilityInt);
            had = roll + mod >= GuessDc ? 2 : 1;                         // kept: 2 guessed, 1 missed
            c.Locals.Ints[key] = had;
            Tell(w, c, $"猜测{ForkLanguages.Name(w, language)}：{roll} + {mod} = {roll + mod}，难度 {GuessDc}，{(had == 2 ? "猜中了" : "没猜出来")}");
        }
        return had == 2 ? 2 : 0;
    }

    static void Tell(World w, Creature c, string text)
    {
        if (c.HasPlayer) w.Output?.SendFeedback(c, text, FeedbackKind.SavingThrow);
    }

    /// <summary>Parley (push the speaker, the target, the DC (0: 25); pops the result of <see cref="Parley"/>, then the status).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "LanguageParley")]
    static void ParleyCall(Nwnx.NwnxCall n)
    {
        int dc = n.PopInt();
        var target = n.PopObject<Creature>();
        var speaker = n.PopObject<Creature>();
        bool ok = speaker != null && target != null;
        n.Push(ok ? Parley(n.World, speaker!, target!, dc) : -1);
        n.Push(ok ? 1 : 2);
    }

    /// <summary>LanguageGuess (push the creature, the fork_language row, the speaker; pops the status, then 0, 1 or 2).</summary>
    [Nwnx.NwnxFunc("OpenWinter", "LanguageGuess")]
    static void GuessCall(Nwnx.NwnxCall n)
    {
        var speaker = n.PopObject<GameObject>();
        int language = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c != null ? Guess(n.World, c, language, speaker) : 0);
        n.Push(c != null ? 1 : 2);
    }
}

/// <summary>Listens for creatures going into combat (request 349, X1).</summary>
public sealed class ForkWarCrySystem(World world) : IWorldSystem
{
    bool _listening;

    public void Step(float dt)
    {
        if (_listening) return;
        _listening = true;
        world.System<CombatSystem>().CombatEntered += (c, foe) => ForkLanguageExtras.Entered(world, c, foe);
    }
}
