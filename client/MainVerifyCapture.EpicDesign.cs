using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --verify-epicdesign: the epic spell window's "My spells" page (A4 zh-epicdesign, not merged here yet) handed what the
    /// engine's epic-designs and epic-design-result send: the designer with a priced draft, then a spell developed earlier.
    /// Shots 88_epicdesign_*.
    /// </summary>
    async Task VerifyEpicDesign(string dir)
    {
        if (FindNode(GetTree().Root, n => n is UI.EpicWindow) is not UI.EpicWindow w) return;
        if (FindNode(GetTree().Root, n => n is UI.Hud) is UI.Hud hud) HidePopups(hud);
        if (Spellbook.Visible) Spellbook.Toggle();
        void Feed(string kind, string json) => w.OnNotify(new OpenWinter.Net.NotifyMessage { Kind = kind, Subject = _session.ControlledId, Json = json });
        Feed("epic-state", """{"enabled":true,"caster":true,"learning":true,"slotsLeft":3,"slotsMax":4,"spellcraft":52,"gold":2500000,"xpSpare":900000,"radialMax":7,"radialCount":0,"seeds":[],"spells":[]}""");
        w.Open();
        await Wait(1.5);   // the real server answers epic-state and epic-designs first (the engine is merged); ours goes on top
        Feed("epic-state", """{"enabled":true,"caster":true,"learning":true,"slotsLeft":3,"slotsMax":4,"spellcraft":52,"gold":2500000,"xpSpare":900000,"radialMax":7,"radialCount":0,"seeds":[],"spells":[]}""");
        Feed("epic-designs", """
            {"seeds":[{"seed":0,"name":"折磨","dc":14,"known":true},{"seed":3,"name":"护甲","dc":14,"known":false},{"seed":10,"name":"毁灭","dc":29,"known":true},
                      {"seed":12,"name":"能量","dc":19,"known":true},{"seed":14,"name":"强化","dc":17,"known":true},{"seed":27,"name":"结界","dc":14,"known":true},
                      {"seed":7,"name":"造物","dc":21,"known":true},{"seed":9,"name":"幻象","dc":14,"known":true},{"seed":19,"name":"反射","dc":27,"known":true}],
             "designs":[{"slot":0,"dc":41,"design":{"name":"炎狱爆","parts":[{"seed":12,"choice":"fire","extra":5,"options":[]}],
                         "factors":{"area":"radius","saveDc":2,"backlash":10,"oneAction":false}}},
                        {"slot":1,"dc":38,"design":{"name":"Let Go of Me","book":"LETGO","parts":[]}}],
             "books":[{"book":"LETGO","name":"Let Go of Me","dc":38,"xp":0,"personal":true,"known":true},
                      {"book":"ANIMUS","name":"Animus Blast","dc":43,"xp":0,"personal":false,"known":false,"standIn":true}],
             "max":20}
            """);
        w.Page(3);
        await Wait(1.0);
        Feed("epic-design-result", """{"op":"price","code":0,"text":"","slot":-1,"dc":24,"gold":216000,"xp":8640,"days":5}""");
        await Wait(0.8);
        await Shot(dir, "88_epicdesign_designer");
        Feed("epic-design-result", """{"op":"price","code":10,"text":"You don't have the gold to develop it.","slot":-1,"dc":290,"gold":2610000,"xp":104400,"days":53}""");
        await Wait(0.4);
        await Shot(dir, "88_epicdesign_toodear");
        w.Page(3, 0);
        await Wait(0.8);
        await Shot(dir, "88_epicdesign_own");
        w.Page(3, 1);
        await Wait(0.8);
        await Shot(dir, "88_epicdesign_ownbook");
        w.VerifyBook("ANIMUS");
        await Wait(0.5);
        Feed("epic-design-result", """{"op":"price","code":6,"text":"You don't have all of the spell's seeds.","slot":-1,"dc":43,"gold":387000,"xp":15480,"days":8}""");
        await Wait(0.5);
        await Shot(dir, "88_epicdesign_book");
        w.VerifyMultiDraft("三重法", [(27, "magic", 3), (7, "armor", 0), (9, "", 2)], "noVerbal", "days");
        await Wait(0.5);
        Feed("epic-design-result", """{"op":"price","code":0,"text":"","slot":-1,"dc":97,"gold":873000,"xp":34920,"days":18}""");
        await Wait(0.5);
        await Shot(dir, "88_epicdesign_third");
        w.Page(3, 0);
        await Wait(0.5);
        Feed("epic-design-result", """{"op":"dismiss","code":0,"text":"","slot":2}""");
        await Wait(0.4);
        await Shot(dir, "88_epicdesign_dismiss");
        w.Visible = false;
    }
}
