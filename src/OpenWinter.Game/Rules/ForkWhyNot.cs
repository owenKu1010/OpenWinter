using OpenWinter.Game.Capabilities;
using OpenWinter.Game.Combat;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Requests;

namespace OpenWinter.Game.Rules;

/// <summary>One thing in the way: a stable key for the client to word, its arguments, and the engine's own English words.</summary>
public sealed record WhyNotReason(string Key, string[] Args, string Text);

/// <summary>
/// Request 744 item 2: why a creature can't use something now. It asks the checks the engine itself goes by (the turn economy,
/// feat uses and prerequisites, spell slots, skill training, the equip rules) and says nothing of its own; an empty list: nothing
/// known stands in the way. The client asks with "why-not" {what: feat|spell|skill|equip|action, id, item, slot, cost, token}
/// and is answered by the "why-not" notify {what, id, token, reasons: [{key, args, text}]}.
/// </summary>
public static class ForkWhyNot
{
    public const string Kind = "why-not";

    static WhyNotReason R(string key, string text, params object[] args) => new(key, args.Select(a => a.ToString() ?? "").ToArray(), text);

    static int CostOf(string cost) => cost.ToLowerInvariant() switch
    {
        "standard" => TurnEconomy.Standard, "move" => TurnEconomy.Move, "full" => TurnEconomy.FullRound,
        "swift" => TurnEconomy.Swift, "immediate" => TurnEconomy.Immediate, _ => -1,
    };

    static void Acting(World w, Creature c, string cost, List<WhyNotReason> found)
    {
        if (c.IsDead) { found.Add(R("dead", "You are dead.")); return; }
        int kind = CostOf(cost);
        if (kind < 0) return;
        if (kind != TurnEconomy.Immediate && w.ActGates.Ask(c).HasFlag(ActHold.Hold)) found.Add(R("not-your-turn", "It is not your turn: only an immediate action can be taken now."));
        if (TurnEconomy.Check(w, c, kind, ForkClassRules.Pnp(w)) is { Length: > 0 } why) found.Add(R("action", why, cost.ToLowerInvariant()));
    }

    public static List<WhyNotReason> Action(World w, Creature c, string cost)
    {
        var found = new List<WhyNotReason>();
        Acting(w, c, cost, found);
        return found;
    }

    /// <summary>A feat held: its uses and the action it takes. A feat not held: what taking it still asks for.</summary>
    public static List<WhyNotReason> Feat(World w, Creature c, int feat, string cost = "")
    {
        var found = new List<WhyNotReason>();
        Acting(w, c, cost, found);
        if (CreatureRules.OwnsFeat(w, c, feat))
        {
            if (!CreatureRules.HasFeat(w, c, feat)) found.Add(R("no-uses", "You have no uses of that feat left."));
            return found;
        }
        foreach (var error in ProgressionRules.FeatPrerequisiteErrors(w, c, feat, c.Feats.ToList()))
            found.Add(Prerequisite(w, c, error.Message));
        if (found.Count == 0) found.Add(R("not-owned", "You don't have that feat."));
        return found;
    }

    /// <summary>"requires STR 13." becomes the key "ability" with the score needed and had.</summary>
    static WhyNotReason Prerequisite(World w, Creature c, string message)
    {
        int at = message.IndexOf(": ", StringComparison.Ordinal);
        string why = at < 0 ? message : message[(at + 2)..];
        var words = why.TrimEnd('.').Split(' ');
        if (words is ["requires", var name, var need] && int.TryParse(need, out int wanted)
            && Array.IndexOf(new[] { "STR", "DEX", "CON", "INT", "WIS", "CHA" }, name) is >= 0 and var a)
            return R("ability", why, name, wanted, CreatureRules.AbilityScore(w, c, a, baseOnly: true));
        return R("prereq", why);
    }

    public static List<WhyNotReason> Spell(World w, Creature c, int spell, string cost = "standard")
    {
        var found = new List<WhyNotReason>();
        Acting(w, c, cost, found);
        if (Spells.SpellSlots.Find(w, c, spell, Spells.SpellSlots.MetaAny, -1, 0, false, anyMetaInClass: true) != null
            || Spells.SpellSlots.Find(w, c, spell, Spells.SpellSlots.MetaAny, NwRules.ClassInvalid, 0, false) != null) return found;
        bool listed = c.Classes.Any(cc => CreatureRules.SpellLevelForClass(w, cc.Class, spell) >= 0) || c.SpellAbilities.Any(a => a.Spell == spell);
        found.Add(listed ? R("no-slots", "You have no use of that spell left.") : R("not-known", "You can't cast that spell."));
        return found;
    }

    public static List<WhyNotReason> Skill(World w, Creature c, int skill)
    {
        var found = new List<WhyNotReason>();
        Acting(w, c, "", found);
        if (!CreatureRules.HasSkill(w, c, skill)) found.Add(R("untrained", "That skill needs training you don't have."));
        return found;
    }

    public static List<WhyNotReason> Equip(World w, Creature c, Item item, int slot)
    {
        var found = new List<WhyNotReason>();
        if (c.IsDead) found.Add(R("dead", "You are dead."));
        if (w.Inventory.EquipRefusal(c, item, slot) is { } key)
            found.Add(R(key, key switch
            {
                "polymorphed" => "Nothing can be equipped in this shape.",
                "mounted" => "That item is a mount just now.",
                "slot" => "It doesn't go there.",
                "level" => "Your level is too low for it.",
                "proficiency" => "You lack the proficiency for it.",
                "restriction" => "You may not use that item.",
                "size" => "It is the wrong size for you.",
                "hands" => "You have no hands to hold or wear it.",
                "locked" => "It is being worked on.",
                "ruined" => "It is broken.",
                _ => "It can't be equipped.",
            }));
        return found;
    }

    static List<WhyNotReason> Ask(World w, Creature c, string what, int id, Item? item, int slot, string cost) => what switch
    {
        "feat" => Feat(w, c, id, cost),
        "spell" => Spell(w, c, id, cost.Length > 0 ? cost : "standard"),
        "skill" => Skill(w, c, id),
        "equip" when item != null => Equip(w, c, item, slot),
        "action" => Action(w, c, cost),
        _ => [],
    };

    [ClientRequest(Kind)]
    static void Request(Request r)
    {
        string what = r.Str("what");
        int id = r.Int("id", -1);
        var reasons = Ask(r.World, r.Player, what, id, r.Obj<Item>("item"), r.Int("slot", -1), r.Str("cost"));
        r.World.Output?.Notify(Kind, r.Player, new { what, id, token = r.Str("token"), reasons = reasons.Select(x => new { key = x.Key, args = x.Args, text = x.Text }).ToArray() }, r.Player);
    }

    /// <summary>The AI DM's card (493 §14).</summary>
    public sealed class Card : IAiDmCapability
    {
        public string Name => "why_not";
        public string Summary => "Ask why a character can't use a feat, spell, skill, item or action right now, from the engine's own checks.";
        public IReadOnlyList<Type> Covers => [typeof(ForkWhyNot)];
        public string Guide => "Ask before you tell a player why something fails, instead of guessing. what=feat, spell or skill needs id: " +
            "the row number in feat.2da, spells.2da or skills.2da. Use only a number the engine or another tool has given you; never invent one. " +
            "what=equip needs item (the item's object id), and slot if a particular place is meant. what=action needs cost " +
            "(standard, move, full, swift or immediate); cost may also be added to feat or spell to include the action it takes. " +
            "Give the player the engine's reason in your own words; an empty answer does not promise success.";
        public IReadOnlyList<AiDmToolSpec> Tools =>
        [
            new("why_not", 1, "List what stands in a character's way; an empty answer means nothing known does.",
                [
                    new AiDmParam("who", AiDmType.ObjectId, "The character."),
                    new AiDmParam("what", AiDmType.String, "feat, spell, skill, equip or action") { Choices = ["feat", "spell", "skill", "equip", "action"] },
                    new AiDmParam("id", AiDmType.Integer, "The feat, spell or skill row.") { Required = false },
                    new AiDmParam("item", AiDmType.ObjectId, "The item, for equip.") { Required = false },
                    new AiDmParam("slot", AiDmType.Integer, "The inventory slot, for equip.") { Required = false },
                    new AiDmParam("cost", AiDmType.String, "standard, move, full, swift or immediate") { Required = false, Choices = ["standard", "move", "full", "swift", "immediate"] },
                ],
                Check: (_, a) => a.Object("who") is not Creature ? "no such character" : a.Str("what") switch
                {
                    "feat" or "spell" or "skill" when !a.Has("id") => a.Str("what") + " needs id (the " + a.Str("what") + " row)",
                    "equip" when a.Object("item") is not Item => "equip needs item",
                    "action" when a.Str("cost").Length == 0 => "action needs cost",
                    _ => null,
                },
                Execute: (ctx, a) =>
                {
                    var reasons = Ask(ctx.World, (Creature)a.Object("who")!, a.Str("what"), a.Has("id") ? a.Int("id") : -1, a.Object("item") as Item, a.Has("slot") ? a.Int("slot") : -1, a.Str("cost"));
                    return AiDmDone.Ok(reasons.Count == 0 ? "nothing known stands in the way" : string.Join(" ", reasons.Select(x => x.Text)));
                }),
        ];
    }
}
