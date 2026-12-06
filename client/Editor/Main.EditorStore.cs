using OpenWinter.Client.Editor;
using OpenWinter.Editor.Browse;
using OpenWinter.Editor.Commands;
using Godot;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// Development (--editor-store): lists where a quest of the module is used and goes to
    /// one of the places; shows a conversation line with tokens as the game shows it; then
    /// finds a store placed in an area, shows its goods, adds an item (--editor-item names
    /// its blueprint), marks it as never running out, changes the prices and takes all of
    /// that back.
    /// </summary>
    async Task CaptureEditorStore(string dir, EditorScreen editor, EditorStage stage)
    {
        async Task<string> Shown(Func<bool> act)
        {
            var shown = new TaskCompletionSource<string?>();
            void OnShown(string _, string? error) => shown.TrySetResult(error);
            stage.Shown += OnShown;
            bool did = act();
            if (did) await Task.WhenAny(shown.Task, Task.Delay(120_000));
            stage.Shown -= OnShown;
            await Wait(1.0);
            return !did ? "not done" : shown.Task.IsCompleted ? shown.Task.Result ?? "shown" : "not shown in two minutes";
        }

        // ---- where a quest is used ----
        if (editor.DevOpenJournal())
        {
            for (int quest = 0; quest < 40 && editor.DevChooseJournal(quest); quest++)
            {
                string uses = editor.DevQuestUses();
                if (uses.StartsWith("0 ", StringComparison.Ordinal)) continue;
                GD.Print($"[editor] quest {quest} is used: {uses}; {editor.DevStatus}");
                await Wait(0.5);
                await Shot(dir, "store_1_quest_uses");
                GD.Print($"[editor] gone to the first place: {editor.DevGoToQuestUse(0)}; journal {editor.DevJournal}; {editor.DevStatus}");
                await Wait(0.5);
                await Shot(dir, "store_2_quest_use_shown");
                break;
            }
            editor.DevHideJournal();
        }

        // ---- a line as the game shows it ----
        if (editor.DevDialogNames.FirstOrDefault() is { } dialog && editor.DevOpenDialog(dialog) && editor.DevChooseLine("0"))
        {
            const string line = "Well met, <FirstName>. <StartAction>[He bows.]</Start> A <race> <class> such as <him/her> is welcome, <sir/madam>. <NoSuchToken> <CUSTOM1001>";
            GD.Print($"[editor] line preview: {editor.DevLinePreview(line, false)}");
            await Wait(0.4);
            await Shot(dir, "store_3_line_preview");
            GD.Print($"[editor] as a woman: {editor.DevLinePreview(line, true)}");
            await Wait(0.4);
            await Shot(dir, "store_4_line_preview_woman");
            GD.Print($"[editor] no token: {editor.DevLinePreview("Plain words.", false)}; nothing typed into the line; unsaved {editor.Dirty}");
            editor.DevHideDialog();
        }

        // ---- a store ----
        AreaObject? store = null;
        foreach (string resref in editor.DevAreaNames.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (editor.DevObjects.FirstOrDefault(o => StoreEdit.IsStore(o.Node)) is { } here) { store = here; break; }
            string result = await Shown(() => editor.DevShowArea(resref));
            if (editor.DevObjects.FirstOrDefault(o => StoreEdit.IsStore(o.Node)) is { } found) { store = found; GD.Print($"[editor] store in {resref} ({result})"); break; }
        }
        if (store == null) { GD.Print("[editor] no area of the module has a store"); await CaptureEditorEncounter(dir, editor, Shown); return; }
        editor.DevSelect(store);
        await Wait(0.5);
        GD.Print($"[editor] store '{store.Tag}' opens: {editor.DevOpenStore()}; {editor.DevStore}");
        GD.Print($"[editor] goods: {editor.DevGoods(30)}");
        await Wait(0.5);
        await Shot(dir, "store_5_open");

        string item = _args.GetValueOrDefault("editor-item", "nw_wswls001");
        editor.DevAddGoods();
        await Wait(0.3);
        if (editor.DevForm is { } form)
        {
            form.DevSet(0, "no_such_item_x");
            GD.Print($"[editor] an item there is not: taken {form.DevTake()}; {form.DevNote}");
            form.DevSet(0, item);
            await Wait(0.2);
            await Shot(dir, "store_6_add_form");
            GD.Print($"[editor] {item}: taken {form.DevTake()}; {editor.DevStore}; {editor.DevStatus}");
        }
        editor.DevToggleInfinite();
        GD.Print($"[editor] never runs out: {editor.DevStatus}; {editor.DevGoods(60)}");
        editor.DevStoreType(0, "x");
        GD.Print($"[editor] a price that is no number: {editor.DevStatus}");
        editor.DevStoreType(0, "175", false);
        GD.Print($"[editor] sells at 175, no black market: {editor.DevStore}; {editor.DevStatus}");
        await Wait(0.5);
        await Shot(dir, "store_7_changed");
        editor.DevRemoveGoods();
        GD.Print($"[editor] item removed: {editor.DevStore}; {editor.DevStatus}");
        for (int i = 0; i < 4; i++) editor.DevUndo();
        GD.Print($"[editor] all four taken back: {editor.DevStore}; unsaved {editor.Dirty}");
        for (int i = 0; i < 3; i++) editor.DevRedo();
        GD.Print($"[editor] three done again: {editor.DevStore}; unsaved {editor.Dirty}");
        await Wait(0.4);
        await Shot(dir, "store_8_redone");

        // ---- an item chosen from the list ----
        string before = editor.DevGoods(400);
        editor.DevAddGoods();
        await Wait(0.3);
        if (editor.DevForm is { } pick)
        {
            pick.DevSet(0, "wswdg");
            await Wait(0.3);
            await Shot(dir, "store_9_pick_list");
            GD.Print($"[editor] typed 'wswdg', clicked nw_wswdg001 in the list: {pick.DevSet(1, "nw_wswdg001")}; {pick.DevNote}; taken {pick.DevTake()}; {editor.DevStore}; {editor.DevStatus}");
            editor.DevUndo();
            GD.Print($"[editor] taken back: same as before {editor.DevGoods(400) == before}");
        }

        // ---- what the store does not buy ----
        GD.Print($"[editor] buying before: {editor.DevBuying}");
        editor.DevChooseBuying(false);
        await Wait(0.3);
        if (editor.DevForm is { } buy)
        {
            bool first = buy.DevSet(0, "dagger") || buy.DevSet(0, "匕首"), second = buy.DevSet(0, "arrow") || buy.DevSet(0, "箭");
            await Wait(0.3);
            await Shot(dir, "store_10_will_not_buy");
            GD.Print($"[editor] two kinds ticked ({first}, {second}): {buy.DevNote}; taken {buy.DevTake()}; {editor.DevBuying}; {editor.DevStatus}");
        }
        editor.DevChooseBuying(false);
        await Wait(0.3);
        if (editor.DevForm is { } again)
        {
            bool off = again.DevSet(0, "dagger") || again.DevSet(0, "匕首");
            GD.Print($"[editor] one unticked ({off}): {again.DevNote}; taken {again.DevTake()}; {editor.DevBuying}; {editor.DevStatus}");
        }
        editor.DevUndo();
        editor.DevUndo();
        GD.Print($"[editor] both taken back: {editor.DevBuying}; same as before {editor.DevGoods(400) == before}");
        editor.DevRedo();
        GD.Print($"[editor] one done again: {editor.DevBuying}; unsaved {editor.Dirty}");

        // ---- goods put in order and on another page ----
        string order = editor.DevGoods(400);
        for (uint p = 0; p < 5; p++)
        {
            if (!editor.DevChooseGoods(p, 1) || !editor.DevChooseGoods(p, 0)) continue;
            editor.DevMoveGoods(1);
            GD.Print($"[editor] first item of page {p} moved down: changed {editor.DevGoods(400) != order}; {editor.DevStatus}");
            editor.DevChooseGoods(p, 1);
            editor.DevMoveGoodsToPage();
            await Wait(0.3);
            if (editor.DevForm is { } move)
            {
                await Shot(dir, "store_11_to_page");
                GD.Print($"[editor] to another page: {move.DevNote}; taken {move.DevTake()}; {editor.DevStatus}");
            }
            await Wait(0.3);
            await Shot(dir, "store_12_moved");
            GD.Print($"[editor] goods now: {editor.DevGoods(12)}");
            editor.DevUndo();
            editor.DevUndo();
            GD.Print($"[editor] both moves taken back: same as before {editor.DevGoods(400) == order}");
            editor.DevRedo();
            break;
        }
        editor.DevHideStore();
        await CaptureEditorEncounter(dir, editor, Shown);
    }

    /// <summary>
    /// Development, after the store: finds an encounter placed in an area, shows its
    /// creatures, adds one chosen from the list, marks it as made once only, changes the
    /// numbers and takes that back.
    /// </summary>
    async Task CaptureEditorEncounter(string dir, EditorScreen editor, Func<Func<bool>, Task<string>> shown)
    {
        AreaObject? encounter = null;
        foreach (string resref in editor.DevAreaNames.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (editor.DevObjects.FirstOrDefault(o => EncounterEdit.IsEncounter(o.Node)) is { } here) { encounter = here; break; }
            string result = await shown(() => editor.DevShowArea(resref));
            if (editor.DevObjects.FirstOrDefault(o => EncounterEdit.IsEncounter(o.Node)) is { } found) { encounter = found; GD.Print($"[editor] encounter in {resref} ({result})"); break; }
        }
        if (encounter == null) { GD.Print("[editor] no area of the module has an encounter"); return; }
        editor.DevSelect(encounter);
        await Wait(0.5);
        GD.Print($"[editor] encounter '{encounter.Tag}' opens: {editor.DevOpenEncounter()}; {editor.DevEncounter}");
        GD.Print($"[editor] creatures: {editor.DevFoes}");
        static string Numbers(string all) => all[all.IndexOf("difficulty", StringComparison.Ordinal)..];
        string before = Numbers(editor.DevEncounter) + editor.DevFoes;
        await Wait(0.5);
        await Shot(dir, "encounter_1_open");

        editor.DevAddFoe();
        await Wait(0.3);
        if (editor.DevForm is { } form)
        {
            form.DevSet(0, "no_such_creature");
            GD.Print($"[editor] a creature there is not: taken {form.DevTake()}; {form.DevNote}");
            form.DevSet(0, "goblin");
            await Wait(0.3);
            await Shot(dir, "encounter_2_add_form");
            GD.Print($"[editor] typed 'goblin', clicked nw_goblina: {form.DevSet(1, "nw_goblina")}; {form.DevNote}; taken {form.DevTake()}; {editor.DevEncounter}; {editor.DevStatus}");
        }
        editor.DevToggleSingle();
        GD.Print($"[editor] one only: {editor.DevStatus}; {editor.DevFoes}");
        editor.DevEncounterType(least: "0");
        GD.Print($"[editor] fewest 0: {editor.DevStatus}");
        editor.DevEncounterType(least: "2", most: "x");
        GD.Print($"[editor] most that is no number: {editor.DevStatus}");
        editor.DevEncounterType(least: "2", most: "5", difficulty: 3, continuous: false);
        GD.Print($"[editor] 2 to 5, hard, once: {editor.DevEncounter}; {editor.DevStatus}");
        await Wait(0.5);
        await Shot(dir, "encounter_3_changed");
        editor.DevRemoveFoe();
        GD.Print($"[editor] creature removed: {editor.DevEncounter}; {editor.DevStatus}");
        for (int i = 0; i < 4; i++) editor.DevUndo();
        GD.Print($"[editor] all four taken back: same as before {Numbers(editor.DevEncounter) + editor.DevFoes == before}; {editor.DevEncounter}");
        for (int i = 0; i < 3; i++) editor.DevRedo();
        GD.Print($"[editor] three done again: {editor.DevEncounter}; {editor.DevFoes}; unsaved {editor.Dirty}");
        await Wait(0.4);
        await Shot(dir, "encounter_4_redone");

        // ---- the creature put earlier, with another challenge rating ----
        string foes = editor.DevFoes;
        int last = foes.Split(" | ").Length - 1;
        if (last > 0 && editor.DevChooseFoe(last))
        {
            editor.DevMoveFoe(-1);
            GD.Print($"[editor] last creature moved up: {editor.DevStatus}; {editor.DevFoes}");
            editor.DevChooseFoe(last - 1);
            editor.DevChangeFoeCr();
            await Wait(0.3);
            if (editor.DevForm is { } rating)
            {
                rating.DevSet(0, "-1");
                GD.Print($"[editor] challenge rating -1: taken {rating.DevTake()}; {rating.DevNote}");
                rating.DevSet(0, "2.5");
                await Shot(dir, "encounter_5_challenge");
                GD.Print($"[editor] challenge rating 2.5: taken {rating.DevTake()}; {editor.DevStatus}; {editor.DevFoes}");
            }
            editor.DevUndo();
            editor.DevUndo();
            GD.Print($"[editor] both taken back: same as before {editor.DevFoes == foes}");
            editor.DevRedo();
            editor.DevRedo();
            await Wait(0.3);
            await Shot(dir, "encounter_6_moved");
        }
        editor.DevHideEncounter();

        // ---- a store and an encounter made from nothing ----
        foreach (bool store in new[] { true, false })
        {
            string file = store ? "n13_shop" : "n13_wolves";
            editor.DevNewBlueprint(store);
            await Wait(0.3);
            if (editor.DevForm is not { } made) continue;
            made.DevSet(0, "Bad Name");
            GD.Print($"[editor] new {(store ? "store" : "encounter")} 'Bad Name': taken {made.DevTake()}; {made.DevNote}");
            made.DevSet(0, file);
            made.DevSet(1, store ? "Test shop" : "Test wolves");
            GD.Print($"[editor] new {file}: taken {made.DevTake()}; {editor.DevStatus}; {(store ? editor.DevStore : editor.DevEncounter)}");
            await Wait(0.4);
            await Shot(dir, store ? "new_1_store" : "new_2_encounter");
            if (store) editor.DevHideStore(); else editor.DevHideEncounter();
        }
    }
}
