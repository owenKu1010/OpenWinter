using System.Text.Json;
using OpenWinter.Client.Gameplay;
using OpenWinter.Client.UI.Classic;
using OpenWinter.Client.UI.Kit;
using Godot;

namespace OpenWinter.Client.UI;

/// <summary>
/// Player report: right-click an inventory item to open its ring, close the ring with Escape, then hover
/// another item — the tooltip kept showing the item the ring was opened on. The ring has to let its opening
/// right-button release reach the GUI, or Godot keeps its GUI mouse focus on the opening slot and every later
/// motion updates the tooltip for that slot.
/// </summary>
public static class RadialTooltipCapture
{
    public static async Task Run(string directory, ClientSession session, Interaction interaction, InventoryPanel inventory,
        RadialMenu radial, Func<string, string, Task> shot, Func<double, Task> wait, Action<int> quit)
    {
        Directory.CreateDirectory(directory);
        var checks = new List<string>();
        void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
            checks.Add(label);
        }
        void Pointer(Vector2 at, MouseButtonMask held = 0)
        {
            interaction.PointerOverride = at;
            Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, ButtonMask = held });
        }
        void Button(MouseButton button, Vector2 at, bool down) => Input.ParseInputEvent(new InputEventMouseButton
        {
            ButtonIndex = button, Pressed = down, Position = at, GlobalPosition = at,
            ButtonMask = down ? (button == MouseButton.Left ? MouseButtonMask.Left : MouseButtonMask.Right) : 0,
        });
        void Key(Key key)
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        }
        Vector2 ItemPoint(ItemEntry item)
        {
            if (ClassicInventory.Current is { } classic)
            {
                if (item.Slot >= 0) return classic.Inventory.Slots[item.Slot].GetGlobalRect().GetCenter();
                var grid = classic.Inventory.Grid;
                return grid.GetGlobalTransform() * new Vector2((item.X + item.W * .5f) * grid.Cell.X,
                    (grid.Rows - item.Y % grid.Rows - item.H * .5f) * grid.Cell.Y);
            }
            var tile = inventory.FindChildren("*", "Control", true, false).OfType<ItemSlot>()
                .Single(control => control.IsVisibleInTree() && control.Item?.Id == item.Id);
            return tile.GetGlobalRect().GetCenter();
        }
        List<string> Tooltip()
        {
            var texts = new List<string>();
            foreach (var node in inventory.GetTree().Root.FindChildren("*", "PopupPanel", true, false))
            {
                if (node is Window { Visible: false }) continue;
                texts.AddRange(node.FindChildren("*", "RichTextLabel", true, false).OfType<RichTextLabel>().Select(l => l.Text));
                texts.AddRange(node.FindChildren("*", "Label", true, false).OfType<Label>().Select(l => l.Text));
            }
            return texts;
        }
        try
        {
            interaction.PointerOverride = Vector2.Zero;
            await wait(4);
            Key(Godot.Key.I);
            await wait(.5);
            session.Request("inventory");
            await wait(.6);
            var items = inventory.Carried.Where(i => i.Info?.Plot != true).ToList();
            var opener = items[0];
            var hovered = items.First(i => i.Name != opener.Name);
            var a = ItemPoint(opener);
            var b = ItemPoint(hovered);

            Pointer(a);
            await wait(.8);
            Button(MouseButton.Right, a, true);
            await wait(.5);
            Check(radial.IsOpen && radial.TargetItemArt?.Id == opener.Id, "right press opens the ring on " + opener.Name);
            Button(MouseButton.Right, radial.Centre, false);
            await wait(.3);
            Check(radial.IsOpen, "the opening release at the ring centre keeps it open");
            Key(Godot.Key.Escape);
            await wait(.3);
            Check(!radial.IsOpen, "Escape closes the ring");

            if (ClassicInventory.Current == null)
            {
                // The classic interface draws its own item hovers instead of Godot's tooltip popup; this checks the modern one.
                Pointer(b);
                await wait(1.2);
                string shown = string.Join(" | ", Tooltip());
                Check(shown.Contains(hovered.Name) && !shown.Contains(opener.Name),
                    "hovering " + hovered.Name + " after Escape shows its own tooltip, not " + opener.Name + "'s (" + shown + ")");
            }
            await shot(directory, "after_escape_hover");
            File.WriteAllText(Path.Combine(directory, "result.json"),
                JsonSerializer.Serialize(new { display = DisplayServer.GetName(), checks }, new JsonSerializerOptions { WriteIndented = true }));
            GD.Print($"[radial-tooltip] {checks.Count} checks passed");
            quit(0);
        }
        catch (Exception exception)
        {
            await shot(directory, "failed");
            File.WriteAllText(Path.Combine(directory, "failure.txt"), exception.ToString());
            GD.PrintErr("[radial-tooltip] " + exception);
            quit(2);
        }
    }
}
