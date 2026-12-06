using Godot;
using OpenWinter.Game.Rules;

namespace OpenWinter.Client;

public partial class Main
{
    /// <summary>
    /// --capture-moon dir: on the local game, moves the module's moon through its eight phases (OW_MOON_OFFSET) and shoots
    /// the HUD at each, so the dial on the clock line can be looked at; also a full-moon day and a moon that is never full.
    /// The server's "game-time" notify carries each change to the dial, as in play.
    /// </summary>
    async Task CaptureMoon(string dir)
    {
        System.IO.Directory.CreateDirectory(dir);
        Settings.Current.Gameplay.PauseOnFocusLoss = false;
        await Wait(2.0);
        if (_server?.World is not { } w) { GD.Print("[moon] no local world"); GetTree().Quit(1); return; }
        int cycle = ForkMoon.Cycle(w);
        void SetDay(int day) => w.Module.Locals.Ints[ForkMoon.OffsetLocal] = (int)(((day - w.Clock.DayNumber) % cycle + cycle) % cycle);
        var strip = new List<Image>();
        int[] days = [0, 4, 7, 11, 14, 18, 21, 25];
        for (int p = 0; p < 8; p++)
        {
            SetDay(days[p]);
            await Wait(1.2);
            GD.Print($"[moon] phase {p}: server {ForkMoon.Phase(w)} full {ForkMoon.IsFull(w)} to-full {ForkMoon.DaysToFull(w)}");
            await Shot(dir, $"moon_{p}");
            strip.Add(GetViewport().GetTexture().GetImage().GetRegion(new Rect2I(1110, 230, 150, 34)));
        }
        // All eight side by side, four times as large: the dial's drawing is small.
        var sheet = Image.CreateEmpty(600, 68 * 4, false, Image.Format.Rgba8);
        sheet.Fill(Colors.Black);
        for (int i = 0; i < strip.Count; i++)
        {
            strip[i].Convert(Image.Format.Rgba8);
            strip[i].Resize(150 * 2, 34 * 2, Image.Interpolation.Lanczos);
            sheet.BlitRect(strip[i], new Rect2I(0, 0, 300, 68), new Vector2I((i % 2) * 300, i / 2 * 68));
        }
        sheet.SavePng(System.IO.Path.Combine(dir, "moon_sheet.png"));
        SetDay(9);
        await Wait(1.2);
        await Shot(dir, "moon_days_to_full");
        w.Module.Locals.Ints[ForkMoon.FullDaysLocal] = 0;
        await Wait(1.2);
        GD.Print($"[moon] never full: to-full {ForkMoon.DaysToFull(w)}");
        await Shot(dir, "moon_never_full");
        GetTree().Quit(0);
    }
}
