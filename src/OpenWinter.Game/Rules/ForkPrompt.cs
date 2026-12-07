using System.Runtime.CompilerServices;
using OpenWinter.Game.Objects;

namespace OpenWinter.Game.Rules;

/// <summary>
/// Request 462 (A3): asking a player for one line of text or for one creature from a list, from a script. The script calls
/// <c>OW_PromptText</c> or <c>OW_PickCreature</c>; the client shows a window (notifications <c>prompt-text</c>
/// {id,prompt,max} and <c>pick-creature</c> {id,list:[{index,resref,name,hd,appearance}]}) and answers with the requests
/// <c>prompt-text-answer</c> {id,text,cancel} and <c>pick-creature-answer</c> {id,index,cancel}. When the answer comes the callback
/// script runs with OBJECT_SELF the player; <c>OW_GetPromptText (NWNX PromptAnswer)</c> and <c>OW_GetPicked</c> / <c>OW_GetPickedAppearance</c> give the
/// answer ("" and -1 when cancelled or the window was closed; <c>OW_PromptOk</c> tells which). A second ask replaces the first
/// (its callback never runs). The creature list is a 2da (default <see cref="PickTable"/>) with Resref or Appearance, Name and HD (or
/// MaxHD) columns, filtered by hit dice.
/// </summary>
public static class ForkPrompt
{
    public const string PickTable = "fork_pickcreature";
    public const string TextLocal = "OW_PROMPT_TEXT", PickedLocal = "OW_PICKED", PickedAppearanceLocal = "OW_PICKED_APPEARANCE", OkLocal = "OW_PROMPT_OK";

    sealed class Pending
    {
        public int Id;
        public bool IsPick;
        public int Max;
        public string Callback = "";
        public List<(string Resref, string Name, int Hd, int Appearance)> List = new();
        public Action<int>? Then;
        public Action<string?>? TextThen;
        public int Options;
        public Action? Cancelled;
    }

    static readonly ConditionalWeakTable<Creature, Pending> Waiting = new();
    static int _next;

    /// <summary>The id of the window asked last (what the client echoes back).</summary>
    public static int LastId => _next;

    /// <summary>Asks the player for a line of at most <paramref name="max"/> characters; false when the creature has no player.</summary>
    public static bool Text(World w, Creature player, string prompt, int max, string callback)
    {
        if (!player.HasPlayer || max <= 0 || w.Output == null) return false;
        var p = new Pending { Id = ++_next, Max = max, Callback = callback };
        Waiting.AddOrUpdate(player, p);
        w.Output.Notify("prompt-text", player, new { id = p.Id, prompt, max }, player);
        return true;
    }

    /// <summary>
    /// Asks the player for a line of at most <paramref name="max"/> characters and hands the answer to <paramref name="then"/> (null
    /// when cancelled or the window was closed). False when the creature has no player.
    /// </summary>
    public static bool Text(World w, Creature player, string prompt, int max, Action<string?> then)
    {
        if (!player.HasPlayer || max <= 0 || w.Output == null) return false;
        var p = new Pending { Id = ++_next, Max = max, TextThen = then };
        Waiting.AddOrUpdate(player, p);
        w.Output.Notify("prompt-text", player, new { id = p.Id, prompt, max }, player);
        return true;
    }

    /// <summary>Offers the player the creatures of the table (default <see cref="PickTable"/>) with at most <paramref name="maxHd"/> hit dice (0: any).</summary>
    public static int Pick(World w, Creature player, int maxHd, string callback, string table = "")
    {
        if (!player.HasPlayer || w.Output == null) return -1;
        var t = w.Resources.TwoDA(table.Length > 0 ? table : PickTable);
        var p = new Pending { Id = ++_next, IsPick = true, Callback = callback };
        for (int i = 0; i < t.RowCount; i++)
        {
            int hd = t.GetInt(i, "HD", t.GetInt(i, "MaxHD", 0));
            if (maxHd > 0 && hd > maxHd) continue;
            string resref = t.Get(i, "Resref");
            string name = t.Get(i, "Name");
            p.List.Add((resref == "****" ? "" : resref, name.Length == 0 || name == "****" ? resref : name, hd, t.GetInt(i, "Appearance", -1)));
        }
        Waiting.AddOrUpdate(player, p);
        w.Output.Notify("pick-creature", player, new
        {
            id = p.Id, maxHd,
            list = p.List.Select((e, i) => new { index = i, resref = e.Resref, name = e.Name, hd = e.Hd, appearance = e.Appearance }).ToList(),
        }, player);
        return p.List.Count;
    }

    /// <summary>
    /// Request 397 (rods with several powers): the engine asks the player to choose one of some lines (notify <c>prompt-choice</c>
    /// {id, prompt, options:[{index, text}]}, answered by the request <c>prompt-choice-answer</c> {id, index, cancel}); <paramref name="then"/>
    /// gets the index, or nothing when cancelled. The lines are English, localized by the client like any line. False with no player.
    /// </summary>
    public static bool Choose(World w, Creature player, string prompt, IReadOnlyList<string> options, Action<int> then, Action? cancelled = null)
    {
        if (!player.HasPlayer || w.Output == null || options.Count == 0) return false;
        var p = new Pending { Id = ++_next, Then = then, Options = options.Count, Cancelled = cancelled };
        Waiting.AddOrUpdate(player, p);
        w.Output.Notify("prompt-choice", player, new { id = p.Id, prompt, options = options.Select((o, i) => new { index = i, text = o }).ToList() }, player);
        return true;
    }

    /// <summary>The answer to <see cref="Choose"/>; false when nothing of that id is waiting.</summary>
    public static bool AnswerChoice(Creature player, int id, int index, bool cancel)
    {
        if (!Waiting.TryGetValue(player, out var p) || p.Id != id || p.Then == null) return false;
        Waiting.Remove(player);
        if (!cancel && index >= 0 && index < p.Options) p.Then(index);
        else p.Cancelled?.Invoke();
        return true;
    }

    public const string PickedKeyLocal = "OW_PICKED_KEY", PickedIndexLocal = "OW_PICKED_INDEX";
    public const int MaxListRows = 200;

    /// <summary>
    /// Request 578 item 2 (OW_PickFromList): the script hands the player a list it made up just now (<paramref name="rows"/>: one row a line,
    /// each "key|text", or just "text" whose key is its number) to pick one from, in the same window as <see cref="Choose"/>. The callback runs with the
    /// player as OBJECT_SELF, the key in the string local <see cref="PickedKeyLocal"/> and the row number in the int <see cref="PickedIndexLocal"/>
    /// ("" and -1 when cancelled; <see cref="OkLocal"/> 1 or 0). Returns how many rows were offered, -1 when it could not ask (no player, no rows).
    /// </summary>
    public static int PickFromList(World w, Creature player, string title, string rows, string callback)
    {
        var keys = new List<string>();
        var texts = new List<string>();
        foreach (var line in rows.Replace("\r", "").Split('\n'))
        {
            if (line.Trim().Length == 0 || keys.Count >= MaxListRows) continue;
            int bar = line.IndexOf('|');
            keys.Add(bar >= 0 ? line[..bar].Trim() : keys.Count.ToString());
            texts.Add(bar >= 0 ? line[(bar + 1)..].Trim() : line.Trim());
        }
        void Finish(int index)
        {
            player.Locals.Strings[PickedKeyLocal] = index >= 0 ? keys[index] : "";
            player.Locals.Ints[PickedIndexLocal] = index;
            player.Locals.Ints[OkLocal] = index >= 0 ? 1 : 0;
            if (callback.Length > 0) w.Scripts?.Run(callback, player.Id);
        }
        return Choose(w, player, title, texts, Finish, () => Finish(-1)) ? keys.Count : -1;
    }

    /// <summary>The player's answer: runs the callback. False when it answers nothing that is waiting (a stale id, the other kind of window).</summary>
    public static bool Answer(World w, Creature player, int id, bool pick, string text, int index, bool cancel)
    {
        if (!Waiting.TryGetValue(player, out var p) || p.Id != id || p.IsPick != pick || p.Then != null) return false;
        Waiting.Remove(player);
        bool ok = !cancel;
        if (p.TextThen != null) { p.TextThen(ok ? text : null); return true; }
        if (pick)
        {
            ok &= index >= 0 && index < p.List.Count;
            player.Locals.Strings[PickedLocal] = ok ? p.List[index].Resref : "";
            player.Locals.Ints[PickedAppearanceLocal] = ok ? p.List[index].Appearance : -1;
        }
        else
        {
            if (text.Length > p.Max) text = text[..p.Max];
            player.Locals.Strings[TextLocal] = ok ? text : "";
        }
        player.Locals.Ints[OkLocal] = ok ? 1 : 0;
        if (p.Callback.Length > 0) w.Scripts?.Run(p.Callback, player.Id);
        return true;
    }
}
