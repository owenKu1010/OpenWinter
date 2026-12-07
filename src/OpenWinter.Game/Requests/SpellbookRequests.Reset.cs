using System.Text.Json;
using OpenWinter.Game.Objects;
using OpenWinter.Game.Progression;
using OpenWinter.Game.Rules;

namespace OpenWinter.Game.Requests;

public static partial class SpellbookRequests
{
    /// <summary>
    /// Request 682 (the adventurer's handbook card 12, made native): "spellbook-reset {class}" empties a class's PRC8 spellbook
    /// (class -1: every one) and answers "spellbook-reset-result {class, code}" (0 done, 1 in combat, 2 no such book, 3 busy);
    /// {action:"offer"} answers "spellbook-reset-offer" with what the class is owed, and {action:"learn", spells} learns from it
    /// without a level. Today's casts left stay as they are.
    /// </summary>
    [ClientRequest("spellbook-reset")]
    static void Reset(Request r)
    {
        var (w, pc) = (r.World, r.Player);
        int cls = r.Int("class", -1);
        string action = r.Str("action") ?? "";
        void Result(int code) => w.Output?.Notify("spellbook-reset-result", pc, new { @class = cls, code }, pc);
        if (!pc.IsPC) return;

        if (action is "offer" or "learn")
        {
            var cc = pc.Classes.FirstOrDefault(k => k.Class == cls);
            if (action == "learn")
            {
                if (pc.IsDead) { Result(3); return; }
                if (pc.InCombat) { Result(1); return; }
                var spells = r.Element("spells") is { ValueKind: JsonValueKind.Array } a
                    ? a.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number).Select(e => e.GetInt32()).ToList() : [];
                if (cc == null || !SpellbookReset.Learn(w, pc, cc, spells)) { Result(2); return; }
                w.MarkChanged(pc);
            }
            var (levels, advancedCount, advanced) = cc == null ? ([], 0, []) : SpellbookReset.Owed(w, pc, cc);
            w.Output?.Notify("spellbook-reset-offer", pc, new
            {
                @class = cls,
                levels = levels.Select(l => new { level = l.Level, count = l.Count, choices = l.Choices }).ToList(),
                advanced = new { count = advancedCount, choices = advanced.Select(x => x.Spell).ToList() },
            }, pc);
            if (action == "learn") SendBook(r);
            return;
        }

        if (pc.IsDead) { Result(3); return; }
        if (pc.InCombat) { Result(1); return; }
        var wanted = cls >= 0
            ? pc.Classes.Where(k => k.Class == cls && SpellbookReset.Has(w, k.Class)).ToList()
            : pc.Classes.Where(k => SpellbookReset.Has(w, k.Class) && PrcSpellLists.Exists(w, k.Class)).ToList();
        int done = 0;
        foreach (var cc in wanted)
            if (SpellbookReset.Clear(w, pc, cc)) done++;
        if (done == 0) { Result(2); return; }
        w.MarkChanged(pc);
        Result(0);
        SendBook(r);
    }
}
