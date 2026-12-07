using System.Runtime.CompilerServices;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Scripting;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 702, two feats the engine has to do part of (tabletop rules only). Quick Recovery (Lords of Madness): a stunned or
/// dazed creature spends a move action to save again, against the save and difficulty the effect came with (one that came with
/// none: Will, 10 + half its maker's hit dice + its Charisma modifier). Verminfriend (Drow of the Underdark): a vermin about to
/// attack one with the creature int local OW_VERMINFRIEND is turned away by a Charisma check, DC 15 + a quarter of its hit
/// dice, and may not attack it for a day; attacking such a vermin ends the feat's good for a day. The save remembered with an
/// effect is not saved; the day's marks are creature locals and are.
/// </summary>
public static class ForkAberrantFeats
{
    public const string VerminfriendLocal = "OW_VERMINFRIEND";

    /// <summary>The Verminfriend feat's label in feat.2da.</summary>
    public const string VerminfriendFeat = "ZH_Verminfriend";

    /// <summary>Has the local, or the feat itself.</summary>
    static bool Friend(World w, Creature c)
    {
        if (c.Locals.Ints.GetValueOrDefault(VerminfriendLocal) > 0) return true;
        var feats = w.Resources.TwoDA("feat");
        return c.Feats.Any(f => feats.Get(f, "LABEL").Equals(VerminfriendFeat, StringComparison.OrdinalIgnoreCase));
    }
    const string Turned = "OW_VERMIN_TURNED_", Tried = "OW_VERMIN_TRIED_", Spoiled = "OW_VERMIN_SPOILED";
    const int Day = 86400;
    /// <summary><see cref="QuickRecovery"/> answers.</summary>
    public const int NoEffect = 0, Recovered = 1, Failed = 2, NoMove = 3;

    sealed record Came(int Save, int Dc);
    static readonly ConditionalWeakTable<Effect, Came> Remembered = new();

    /// <summary>Test hook for the dice.</summary>
    public static Func<int, int> Dice = sides => Random.Shared.Next(1, sides + 1);

    /// <summary>A stun or daze has landed: keep the save it was failed on just now.</summary>
    public static void Landed(World w, Creature c, Effect e)
    {
        var k = EffectConstants.Of(w);
        if (e.Type != k["EFFECT_TYPE_STUNNED"] && e.Type != k["EFFECT_TYPE_DAZED"]) return;
        var save = w.System<ForkRollLog>().Recent().LastOrDefault(r => r.Kind == ForkRollLog.Save && r.Roller == c.Id && !r.Success && w.GameTime - r.Time <= 1);
        if (save != null) Remembered.AddOrUpdate(e, new Came(save.SaveKind, save.Dc));
    }

    public static int QuickRecovery(World w, Creature c)
    {
        if (!ForkClassRules.Pnp(w)) return NoEffect;
        var k = EffectConstants.Of(w);
        var held = c.Effects.Where(e => e.Type == k["EFFECT_TYPE_STUNNED"] || e.Type == k["EFFECT_TYPE_DAZED"]).ToList();
        if (held.Count == 0) return NoEffect;
        if (TurnEconomy.Used(c, TurnEconomy.Move)) return NoMove;
        TurnEconomy.Note(w, c, TurnEconomy.Move);
        var first = held[0];
        var maker = w.Get(first.Creator) as Creature;
        var came = Remembered.TryGetValue(first, out var kept) ? kept
            : new Came(3, 10 + (maker == null ? 0 : maker.TotalLevel / 2 + CreatureRules.AbilityModifier(w, maker, NwRules.AbilityCha)));
        if (CreatureRules.RollSave(w, c, came.Save, came.Dc, versus: maker) == CreatureRules.SaveFailed) return Failed;
        w.System<EffectSystem>().RemoveWhere(c, e => held.Contains(e) || held.Any(h => h.LinkId.Length > 0 && e.LinkId == h.LinkId));
        return Recovered;
    }

    static bool Marked(World w, Creature c, string name) => c.Locals.Ints.GetValueOrDefault(name) > (int)w.GameTime;

    static void Mark(World w, Creature c, string name, int seconds)
    {
        c.Locals.Ints[name] = (int)w.GameTime + seconds;
        c.Locals.Touch(name);
    }

    /// <summary>
    /// One creature orders an attack on another: true when Verminfriend turns it away. It also notes the attacker attacking a
    /// vermin it had turned, which ends the feat for a day. One check for each vermin each round.
    /// </summary>
    public static bool TurnsAway(World w, Creature attacker, GameObject target)
    {
        if (target is not Creature t || !ForkClassRules.Pnp(w)) return false;
        if (Friend(w, attacker) && Marked(w, attacker, Turned + t.Id.ToString("X"))) Mark(w, attacker, Spoiled, Day);
        if (attacker.Race != CombatK.RaceVermin || !Friend(w, t) || Marked(w, t, Spoiled)) return false;
        string id = attacker.Id.ToString("X");
        if (Marked(w, t, Turned + id)) return true;
        if (Marked(w, t, Tried + id)) return false;
        Mark(w, t, Tried + id, 6);
        int roll = Dice(20), bonus = CreatureRules.AbilityModifier(w, t, NwRules.AbilityCha), dc = 15 + attacker.TotalLevel / 4;
        bool made = roll + bonus >= dc;
        w.Output?.SendMessage(t, $"〔虫之友〕魅力检定 {roll} + {bonus} = {roll + bonus}（DC {dc}）：{(made ? "它不再攻击你" : "失败")}");
        if (made) Mark(w, t, Turned + id, Day);
        return made;
    }
}
