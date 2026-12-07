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
}
