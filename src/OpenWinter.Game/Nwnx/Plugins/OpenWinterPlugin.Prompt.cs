using OpenWinter.Game.Objects;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Nwnx.Plugins;

/// <summary>Asking a player for a line of text or for a creature from a list (request 462, <see cref="ForkPrompt"/>).</summary>
public static partial class OpenWinterPlugin
{
    /// <summary>PromptText (push player, prompt, most characters, callback script; pops 1 asked, 0 not: no player or no room).</summary>
    [NwnxFunc("OpenWinter", "PromptText")]
    static void PromptText(NwnxCall n)
    {
        string callback = n.PopString();
        int max = n.PopInt();
        string prompt = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c != null && ForkPrompt.Text(n.World, c, prompt, max, callback) ? 1 : 0);
    }

    /// <summary>GetPromptText (push player; pops the line the player entered, "" when cancelled).</summary>
    [NwnxFunc("OpenWinter", "PromptAnswer")]
    static void GetPromptText(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Strings.GetValueOrDefault(ForkPrompt.TextLocal) ?? "");

    /// <summary>PickCreature (push player, most hit dice (0 any), callback script, table ("" for fork_pickcreature); pops how many creatures were offered, -1 when it could not ask).</summary>
    [NwnxFunc("OpenWinter", "PickCreature")]
    static void PickCreature(NwnxCall n)
    {
        string table = n.PopString(), callback = n.PopString();
        int maxHd = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : ForkPrompt.Pick(n.World, c, maxHd, callback, table));
    }

    /// <summary>GetPicked (push player; pops the blueprint resref of the creature picked, "" when none); PickedAppearance the appearance row of it (-1 none); PromptOk 1 when the last window was answered, 0 cancelled.</summary>
    [NwnxFunc("OpenWinter", "PickedCreature")]
    static void GetPicked(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Strings.GetValueOrDefault(ForkPrompt.PickedLocal) ?? "");

    [NwnxFunc("OpenWinter", "PickedLook")]
    static void GetPickedAppearance(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Ints.GetValueOrDefault(ForkPrompt.PickedAppearanceLocal, -1) ?? -1);

    [NwnxFunc("OpenWinter", "PromptOk")]
    static void PromptOk(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Ints.GetValueOrDefault(ForkPrompt.OkLocal) ?? 0);

    /// <summary>PickFromList (push player, title, rows (one a line, "key|text"), callback script; pops how many rows were offered, -1 when it could not ask). PickedKey / PickedIndex read the answer.</summary>
    [NwnxFunc("OpenWinter", "PickFromList")]
    static void PickFromList(NwnxCall n)
    {
        string callback = n.PopString(), rows = n.PopString(), title = n.PopString();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : ForkPrompt.PickFromList(n.World, c, title, rows, callback));
    }

    [NwnxFunc("OpenWinter", "PickedKey")]
    static void GetPickedKey(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Strings.GetValueOrDefault(ForkPrompt.PickedKeyLocal) ?? "");

    [NwnxFunc("OpenWinter", "PickedIndex")]
    static void GetPickedIndex(NwnxCall n) => n.Push(n.PopObject<Creature>()?.Locals.Ints.GetValueOrDefault(ForkPrompt.PickedIndexLocal, -1) ?? -1);

    /// <summary>SpendPrepared (push creature, class (-1 any), lowest level, highest level (-1 9); pops the level of the prepared spell used up, -1 none). Request 740 (2).</summary>
    [NwnxFunc("OpenWinter", "SpendPrepared")]
    static void SpendPrepared(NwnxCall n)
    {
        int max = n.PopInt(), min = n.PopInt(), cls = n.PopInt();
        var c = n.PopObject<Creature>();
        n.Push(c == null ? -1 : Spells.SpellSlots.SpendPrepared(n.World, c, cls, min, max));
    }

    /// <summary>SpendPreparedTotal (push creature, class (-1 any), total, title, callback). With a callback the player picks (pops 1 asked, 0 not); without one the lowest go at once (pops the sum, -1 none). Request 768.</summary>
    [NwnxFunc("OpenWinter", "SpendPreparedTotal")]
    static void SpendPreparedTotal(NwnxCall n)
    {
        string callback = n.PopString(), title = n.PopString();
        int total = n.PopInt(), cls = n.PopInt();
        var c = n.PopObject<Creature>();
        var world = n.World;
        if (c == null) { n.Push(callback.Length > 0 ? 0 : -1); return; }
        if (callback.Length == 0) { n.Push(Spells.SpellSlots.SpendPreparedTotal(world, c, cls, total)); return; }
        n.Push(Spells.SpellSlots.AskSpendPreparedTotal(world, c, cls, total, title, sum =>
        {
            c.Locals.Ints[Spells.SpellSlots.SpentLevelLocal] = sum;
            world.Scripts?.Run(callback, c.Id);
        }) ? 1 : 0);
    }

    /// <summary>SpendPreparedAsk (push player, class, lowest, highest, title, callback script; pops how many spells were offered, -1 when it could not ask). The callback reads OW_SPENT_LEVEL.</summary>
    [NwnxFunc("OpenWinter", "SpendPreparedAsk")]
    static void SpendPreparedAsk(NwnxCall n)
    {
        string callback = n.PopString(), title = n.PopString();
        int max = n.PopInt(), min = n.PopInt(), cls = n.PopInt();
        var c = n.PopObject<Creature>();
        if (c == null) { n.Push(-1); return; }
        var world = n.World;
        n.Push(Spells.SpellSlots.AskSpendPrepared(world, c, cls, min, max, title, level =>
        {
            c.Locals.Ints[Spells.SpellSlots.SpentLevelLocal] = level;
            if (callback.Length > 0) world.Scripts?.Run(callback, c.Id);
        }));
    }
}
