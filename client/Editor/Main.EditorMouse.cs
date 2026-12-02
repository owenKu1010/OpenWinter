using Godot;
using OpenWinter.Client.Editor;
using OpenWinter.Editor.Commands;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --editor-mouse: what is done by dragging, done with mouse events through the window as a
    /// hand would — the figure beside a sheet turned, a conversation's line dragged over another,
    /// several goods of a store picked with Ctrl and dragged — and a line's sound played.
    /// Run after --editor-twentytwo, whose plot wizard makes the conversation ow_ring.
    /// </summary>
    async Task CaptureEditorMouse(string dir, EditorScreen editor, EditorStage stage)
    {
        // ---- the figure, turned ----
        string creature = editor.DevFirstFile(2027);
        GD.Print($"[mouse] creature {creature}: chosen {editor.DevChooseBlueprint(creature)}, sheet {editor.DevOpenSheet()}");
        await Wait(2.0);
        var figure = editor.DevSheetFigure;
        var middle = figure.GetGlobalTransformWithCanvas() * new Vector2(figure.Size.X / 2, Math.Min(figure.Size.Y / 2, 200));
        float before = figure.Yaw;
        await Drag(middle, middle + new Vector2(150, 0));
        await Wait(0.8);
        GD.Print($"[mouse] figure at {middle}: turned from {before:0.00} to {figure.Yaw:0.00}");
        await Shot(dir, "mouse_1_figure_turned");
        editor.DevHideSheet();

        // ---- a line dragged over the line beside it ----
        if (editor.DevOpenDialog("ow_ring"))
        {
            await Wait(0.8);
            var lines = editor.DevLineTree;
            TreeItem? Offer() => Rows(lines.GetRoot()).FirstOrDefault(r => r.GetChildCount() == 2 && r.GetText(0).Contains("戒指"));
            var offer = Offer();
            if (offer != null)
            {
                offer.Collapsed = false;
                await Wait(0.3);
                string Order() => Offer() is { } o ? string.Join(" / ", Enumerable.Range(0, o.GetChildCount()).Select(i => o.GetChild(i).GetText(0))) : "no offer line";
                GD.Print($"[mouse] offer '{offer.GetText(0)}' answers: {Order()}");
                var from = Centre(lines, offer.GetChild(1));
                var onto = Centre(lines, offer.GetChild(0));
                await Drag(from, onto);
                await Wait(0.8);
                GD.Print($"[mouse] dragged {from} onto {onto}: {Order()}; {editor.DevStatus}");
                await Shot(dir, "mouse_2_line_dragged");
                editor.DevUndo();
                await Wait(0.3);
                GD.Print($"[mouse] undone: {Order()}");
            }
            else GD.Print("[mouse] no offer line");

            // ---- a line's sound ----
            foreach (string sound in new[] { "it_coins", "gui_select", "as_cv_bell1", "gui_dmbutton" })
            {
                var (playing, length) = editor.DevPlaySound(sound);
                GD.Print($"[mouse] sound {sound}: playing {playing}, {length:0.00} s; {editor.DevStatus}");
                if (playing) break;
            }
            editor.DevHideDialog();
        }
        else GD.Print("[mouse] no conversation ow_ring");

        // ---- several goods picked with Ctrl and dragged ----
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
        OpenWinter.Editor.Browse.AreaObject? store = editor.DevObjects.FirstOrDefault(o => StoreEdit.IsStore(o.Node));
        foreach (string resref in editor.DevAreaNames.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (store != null) break;
            await Shown(() => editor.DevShowArea(resref));
            store = editor.DevObjects.FirstOrDefault(o => StoreEdit.IsStore(o.Node));
        }
        if (store == null) { GD.Print("[mouse] no store"); return; }
        editor.DevSelect(store);
        await Wait(0.5);
        GD.Print($"[mouse] store '{store.Tag}' opens {editor.DevOpenStore()}");
        await Wait(0.8);
        var goods = editor.DevGoodsTree;
        var page = Rows(goods.GetRoot()).FirstOrDefault(r => r.GetChildCount() >= 4);
        if (page == null) { GD.Print("[mouse] no page of four goods"); return; }
        page.Collapsed = false;
        goods.ScrollToItem(page);
        await Wait(0.3);
        TreeItem? Page() => Rows(goods.GetRoot()).FirstOrDefault(r => r.GetChildCount() >= 4);
        string Goods() => Page() is { } p ? string.Join(" / ", Enumerable.Range(0, Math.Min(6, p.GetChildCount())).Select(i => p.GetChild(i).GetText(0))) : "no page";
        GD.Print($"[mouse] goods: {Goods()}");
        await Click(Centre(goods, page.GetChild(0)), false);
        await Click(Centre(goods, page.GetChild(1)), true);
        GD.Print($"[mouse] picked with Ctrl: {string.Join(",", Enumerable.Range(0, page.GetChildCount()).Where(i => page.GetChild(i).IsSelected(0)))}");
        await Drag(Centre(goods, page.GetChild(1)), Centre(goods, page.GetChild(3)));
        await Wait(0.8);
        GD.Print($"[mouse] dragged two onto the fourth: {Goods()}; {editor.DevStatus}");
        await Shot(dir, "mouse_3_goods_dragged");
        editor.DevUndo();
        await Wait(0.3);
        GD.Print($"[mouse] undone: {Goods()}");
        editor.DevHideStore();
    }

    static IEnumerable<TreeItem> Rows(TreeItem? root)
    {
        if (root == null) yield break;
        for (var c = root.GetFirstChild(); c != null; c = c.GetNext())
        {
            yield return c;
            foreach (var d in Rows(c)) yield return d;
        }
    }

    static Vector2 Centre(Tree tree, TreeItem item)
    {
        tree.ScrollToItem(item);
        var area = tree.GetItemAreaRect(item, 0);
        return tree.GetGlobalTransformWithCanvas() * (area.Position + new Vector2(Math.Min(area.Size.X, 120), area.Size.Y) / 2);
    }

    /// <summary>A press, a move in steps with the button held, and a release, as a hand drags.</summary>
    async Task Drag(Vector2 from, Vector2 to)
    {
        // Godot follows the real pointer while a drag is on, so the pointer is moved along too.
        Input.WarpMouse(from);
        Input.ParseInputEvent(new InputEventMouseMotion { Position = from, GlobalPosition = from });
        await Wait(0.1);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = from, GlobalPosition = from, ButtonMask = MouseButtonMask.Left });
        await Wait(0.1);
        var was = from;
        for (int i = 1; i <= 10; i++)
        {
            var at = from.Lerp(to, i / 10f);
            Input.WarpMouse(at);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = at - was, ButtonMask = MouseButtonMask.Left });
            was = at;
            await Wait(0.05);
        }
        await Wait(0.2);
        GD.Print($"[mouse] dragging before the release: {GetViewport().GuiIsDragging()}; under the mouse {GetViewport().GuiGetHoveredControl()?.GetType().Name}");
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = to, GlobalPosition = to });
        await Wait(0.2);
    }

    async Task Click(Vector2 at, bool ctrl)
    {
        Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at });
        await Wait(0.05);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at, CtrlPressed = ctrl, ButtonMask = MouseButtonMask.Left });
        await Wait(0.05);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at, CtrlPressed = ctrl });
        await Wait(0.3);
    }
}
