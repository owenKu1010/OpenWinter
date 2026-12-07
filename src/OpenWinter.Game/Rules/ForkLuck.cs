using System.Globalization;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Dice intervention (request 100; Races of the Wild pp. 118–119, the luckstealer). Tabletop rules only; under
/// classic rules nothing here acts. All of it is creature local variables, so saves and old characters are untouched.
/// <para>① Before the roll — the luck pool: <see cref="Pool"/> holds the points (the script adds them, caps them and
/// lets them lapse). <see cref="Spend"/> N declared with <see cref="Kinds"/> (bits as request 76: 1 attack rolls,
/// touch attacks included; 2 saving throws; 8 skill checks; 16 ability checks; 0 any) adds up to N from the pool to the
/// next such roll and takes it from the pool. The declaration is used up even when the pool is empty.</para>
/// <para>② Spell dice: <see cref="LuckyDice"/> K on a caster lets one die in every K (at least one) of each dice roll
/// its spell scripts make (d2–d12) be rolled again, keeping the new value. The engine picks the lowest dice; with
/// <see cref="DiceScript"/> set, that script runs on the caster with the faces in <see cref="DiceRolled"/> ("3;1;6")
/// and the number allowed in <see cref="DiceMax"/>, and writes the 1-based dice to roll again in
/// <see cref="DiceReroll"/> ("2;3"; empty: none).</para>
/// <para>③ After the roll — Fate's Proof: <see cref="Fate"/> uses left, <see cref="FateKinds"/> 1 (a hit against the
/// creature: the attacker rolls the attack again, after its damage is known) and 2 (the creature's own failed saving
/// throw is rolled again). <see cref="FateWhen"/> sets when it is used by itself: 0 every time, 1 only when the blow
/// would bring it to 0 hit points or fewer (saves: every time), 2 never (only the script). <see cref="FateScript"/>, if
/// given, runs on the creature first with <see cref="FateAsk"/> (1 attack, 2 save), <see cref="FateAmount"/> (the
/// blow's damage, or the save's DC), <see cref="FateVersus"/> (the attacker or the save's source) and the engine's
/// choice in <see cref="FateUse"/>, which it may change. Used: <see cref="Fate"/> goes down by one,
/// <see cref="FateCost"/> points come out of the pool — when there are not enough the pool is emptied and
/// <see cref="FateUsed"/> is 2 instead of 1, for the script to give the penalty. The new roll stands, worse or not.</para>
/// </summary>
public static class ForkLuck
{
    public const string Pool = "OW_LUCK_POOL", Spend = "OW_LUCK_SPEND", Kinds = "OW_LUCK_KINDS", Used = "OW_LUCK_USED", Script = "OW_LUCK_SCRIPT";
    public const string LuckyDice = "OW_LUCKY_DICE", DiceScript = "OW_DICE_SCRIPT", DiceRolled = "OW_DICE_ROLLED",
        DiceMax = "OW_DICE_REROLL_MAX", DiceReroll = "OW_DICE_REROLL";
    public const string Fate = "OW_FATE", FateKinds = "OW_FATE_KINDS", FateWhen = "OW_FATE_WHEN", FateCost = "OW_FATE_COST",
        FateScript = "OW_FATE_SCRIPT", FateAsk = "OW_FATE_ASK", FateAmount = "OW_FATE_AMOUNT", FateVersus = "OW_FATE_VERSUS",
        FateUse = "OW_FATE_USE", FateUsed = "OW_FATE_USED";
    public const int Attack = ForkOnceBonus.Attack, Save = ForkOnceBonus.Save, Skill = ForkOnceBonus.Skill, Check = ForkOnceBonus.Check;
    public const int FateAttack = 1, FateSave = 2;

    static bool Tabletop(World w) => w.Module.Locals.Ints.GetValueOrDefault(Skills.SkillSystem.ClassicRulesVariable) == 0;

    static void Set(Creature c, string name, int value) { c.Locals.Ints[name] = value; c.Locals.Touch(name); }
    static void Clear(Creature c, string name) { if (c.Locals.Ints.Remove(name)) c.Locals.Touch(name); }

    // ------------------------------------------------------------------ ① the luck pool

    /// <summary>The luck declared for the next roll of this kind: taken from the pool and returned; 0 none.</summary>
    public static int TakeLuck(World w, Creature c, int kind)
    {
        int n = c.Locals.Ints.GetValueOrDefault(Spend);
        if (n <= 0 || !Tabletop(w) || ForkLegendLoc.NoLuck(w, c)) return 0;   // request 730
        int kinds = c.Locals.Ints.GetValueOrDefault(Kinds);
        if (kinds != 0 && (kinds & kind) == 0) return 0;
        int pool = Math.Max(0, c.Locals.Ints.GetValueOrDefault(Pool));
        int luck = Math.Min(n, pool);
        Clear(c, Spend);
        Clear(c, Kinds);
        Set(c, Pool, pool - luck);
        Set(c, Used, kind);
        if (c.HasPlayer) w.Output?.SendMessage(c, $"Luck: +{luck} on this roll.");
        if (c.Locals.Strings.GetValueOrDefault(Script) is { Length: > 0 } script) w.Scripts?.Run(script, c.Id);
        return luck;
    }

    // ------------------------------------------------------------------ ② spell dice

    /// <summary>How many of <paramref name="count"/> dice the caster may roll again; 0 none.</summary>
    public static int Rerolls(World w, Creature caster, int count)
    {
        int k = caster.Locals.Ints.GetValueOrDefault(LuckyDice);
        return k > 0 && Tabletop(w) && !ForkLegendLoc.NoLuck(w, caster) ? Math.Max(1, Math.Max(1, count) / k) : 0;
    }

    /// <summary>A spell script's dice roll (d6(n) and the like), with the caster's lucky rerolls; returns the total.</summary>
    public static int RollSpellDice(World w, Creature caster, int sides, int count, Func<int, int>? random = null)
    {
        random ??= n => Random.Shared.Next(n);
        var faces = new int[Math.Max(1, count)];
        for (int i = 0; i < faces.Length; i++) faces[i] = random(sides) + 1;
        int allowed = Rerolls(w, caster, faces.Length);
        if (allowed > 0)
            foreach (int i in Chosen(w, caster, faces, allowed))
                faces[i] = random(sides) + 1;
        return faces.Sum();
    }

    static IEnumerable<int> Chosen(World w, Creature caster, int[] faces, int allowed)
    {
        if (caster.Locals.Strings.GetValueOrDefault(DiceScript) is not { Length: > 0 } script)
            return Enumerable.Range(0, faces.Length).OrderBy(i => faces[i]).Take(allowed).ToList();
        caster.Locals.Strings[DiceRolled] = string.Join(";", faces); caster.Locals.Touch(DiceRolled);
        Set(caster, DiceMax, allowed);
        if (caster.Locals.Strings.Remove(DiceReroll)) caster.Locals.Touch(DiceReroll);
        w.Scripts?.Run(script, caster.Id);
        string picked = caster.Locals.Strings.GetValueOrDefault(DiceReroll) ?? "";
        return picked.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int d) ? d - 1 : -1)
            .Where(i => i >= 0 && i < faces.Length).Distinct().Take(allowed).ToList();
    }

    /// <summary>The caster whose spell a script's dice belong to: the creature running its spell script, or an area's maker.</summary>
    public static Creature? SpellCaster(World w, GameObject? self, bool spellEvent) => self switch
    {
        Creature c when spellEvent => c,
        AreaOfEffect aoe => w.Get(aoe.Creator) as Creature,
        _ => null,
    };

    // ------------------------------------------------------------------ ③ Fate's Proof

    /// <summary>
    /// A hit landed on, or a save failed by, <paramref name="c"/>: whether Fate's Proof makes it rolled again. Spends a
    /// use and the pool's cost when it does.
    /// </summary>
    public static bool TakeFate(World w, Creature c, int kind, int amount, GameObject? versus, int miss = -1)
    {
        if (!Tabletop(w) || c.Locals.Ints.GetValueOrDefault(Fate) <= 0 || (c.Locals.Ints.GetValueOrDefault(FateKinds) & kind) == 0) return false;
        int when = c.Locals.Ints.GetValueOrDefault(FateWhen);
        bool use = when switch
        {
            0 => true,
            1 => kind == FateSave || amount >= Math.Max(0, c.CurrentHitPoints),
            // 3: a blow on a player is asked (WantsAsk); a save can't wait for an answer, so it follows the player's standing answer (request fate-save, default use).
            3 => kind == FateSave && c.Locals.Ints.GetValueOrDefault(FateSaveUse, 1) != 0,
            _ => false,
        };
        if (use && kind == FateSave && !SaveWorthIt(c, amount, miss)) use = false;
        if (c.Locals.Strings.GetValueOrDefault(FateScript) is { Length: > 0 } script)
        {
            Set(c, FateAsk, kind);
            Set(c, FateAmount, amount);
            c.Locals.Objects[FateVersus] = versus?.Id ?? GameObject.InvalidId; c.Locals.Touch(FateVersus);
            Set(c, FateUse, use ? 1 : 0);
            w.Scripts?.Run(script, c.Id);
            use = c.Locals.Ints.GetValueOrDefault(FateUse) != 0;
        }
        return use && SpendFate(w, c, kind);
    }

    /// <summary>
    /// Whether Fate's Proof for a hit on this player waits for the player's answer (<see cref="FateWhen"/> 3, request 100): the combat system
    /// then holds the blow for <see cref="FateAskSeconds"/> and asks (<c>fate-ask</c> notify, <c>fate-answer</c> request). Creatures that are
    /// not a player's use it as 2 (only the script).
    /// </summary>
    public static bool WantsAsk(World w, Creature c, int kind) =>
        Tabletop(w) && c.HasPlayer && c.Locals.Ints.GetValueOrDefault(Fate) > 0 && (c.Locals.Ints.GetValueOrDefault(FateKinds) & kind) != 0
        && c.Locals.Ints.GetValueOrDefault(FateWhen) == 3;

    /// <summary>
    /// The player's standing limits on saves that are rolled again by themselves (request 100, a save can't wait for an answer): <see cref="FateSaveMaxMiss"/> N
    /// (above 0) uses Fate's Proof only when the save failed by N or less (a roll that far off is worth the try), <see cref="FateSaveMinDc"/> N (above 0) only
    /// when the save's DC is N or more (the dangerous spells). Set with the request <c>fate-save</c> {use, maxMiss, minDc}; the script may still change the answer.
    /// </summary>
    public const string FateSaveMaxMiss = "OW_FATE_SAVE_MISS", FateSaveMinDc = "OW_FATE_SAVE_DC";

    static bool SaveWorthIt(Creature c, int dc, int miss)
    {
        int minDc = c.Locals.Ints.GetValueOrDefault(FateSaveMinDc), maxMiss = c.Locals.Ints.GetValueOrDefault(FateSaveMaxMiss);
        return (minDc <= 0 || dc >= minDc) && (maxMiss <= 0 || miss < 0 || miss <= maxMiss);
    }

    /// <summary>The player's standing answer for saves under <see cref="FateWhen"/> 3: 0 don't use, anything else (the default) use. Set by the request <c>fate-save</c> {use}.</summary>
    public const string FateSaveUse = "OW_FATE_SAVE_USE";

    /// <summary>Seconds the player has to answer.</summary>
    public const float FateAskSeconds = 6f;

    /// <summary>Uses up one Fate's Proof: a use, the pool's cost, the message; true.</summary>
    public static bool SpendFate(World w, Creature c, int kind)
    {
        Set(c, Fate, c.Locals.Ints.GetValueOrDefault(Fate) - 1);
        int cost = Math.Max(0, c.Locals.Ints.GetValueOrDefault(FateCost)), pool = Math.Max(0, c.Locals.Ints.GetValueOrDefault(Pool));
        bool paid = pool >= cost;
        Set(c, Pool, paid ? pool - cost : 0);
        Set(c, FateUsed, paid ? 1 : 2);
        if (c.HasPlayer) w.Output?.SendMessage(c, kind == FateAttack ? "Fate's Proof: the attack is rolled again." : "Fate's Proof: the saving throw is rolled again.");
        return true;
    }
}
