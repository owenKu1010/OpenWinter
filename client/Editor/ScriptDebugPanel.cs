using System;
using System.Collections.Generic;
using Godot;
using OpenWinter.Game.Scripting;
using static OpenWinter.Client.UI.Kit.UiLanguage;

namespace OpenWinter.Client.Editor;

/// <summary>
/// What shows while a script is stopped: where, the call stack, the variables, and the keys that go on. The game's
/// tick waits inside the script, so the scene tree does not run and a Control would never redraw: this draws straight
/// to a canvas item and reads the keys itself, from <see cref="ScriptDebugSession.Pump"/>.
/// F5 continue, F11 step into, F10 step over, Shift+F11 step out, Ctrl+Up / Ctrl+Down choose a call, Esc abort the script.
/// </summary>
public sealed class ScriptDebugPanel
{
    const int Width = 600, Margin = 12, LineHeight = 20, FontSize = 15;

    readonly Rid _canvas;
    readonly Rid _item;
    readonly Font _font = ThemeDB.FallbackFont;
    ScriptPause? _pause;
    int _frame;
    bool _drawn;
    readonly HashSet<Key> _down = new();

    public ScriptDebugPanel(Rid canvas)
    {
        _canvas = canvas;
        _item = RenderingServer.CanvasItemCreate();
        RenderingServer.CanvasItemSetParent(_item, canvas);
        RenderingServer.CanvasItemSetZIndex(_item, 4000);
        RenderingServer.CanvasItemSetVisible(_item, false);
    }

    public ScriptPause? Pause => _pause;
    public int Frame => _frame;

    public void Show(ScriptPause pause)
    {
        _pause = pause;
        _frame = 0;
        _down.Clear();
        Redraw();
    }

    public void Hide()
    {
        _pause = null;
        RenderingServer.CanvasItemClear(_item);
        RenderingServer.CanvasItemSetVisible(_item, false);
    }

    public void Free() { Hide(); RenderingServer.FreeRid(_item); }

    /// <summary>The lines of the panel, in order (also what a development run prints).</summary>
    public List<string> Lines()
    {
        var lines = new List<string>();
        if (_pause == null) return lines;
        var f = _pause.Frames[Math.Min(_frame, _pause.Frames.Count - 1)];
        lines.Add(T("Script stopped"));
        lines.Add(F("{0}, line {1}, in {2}; OBJECT_SELF {3}", f.Script, f.Line, f.Function.Length > 0 ? f.Function : "?", f.SelfText));
        string? text = f.Line > 0 ? ScriptDebugSession.Source?.Invoke(f.Script) : null;
        var src = text?.Replace("\r", "").Split('\n');
        lines.Add(src != null && f.Line <= src.Length ? "> " + src[f.Line - 1].Trim() : "");
        lines.Add("F5 " + T("Continue") + "   F11 " + T("Step into") + "   F10 " + T("Step over") + "   Shift+F11 " + T("Step out") + "   Esc " + T("Abort script"));
        lines.Add("");
        lines.Add(T("Call stack"));
        for (int i = 0; i < _pause.Frames.Count; i++)
        {
            var c = _pause.Frames[i];
            lines.Add($"{(i == _frame ? ">" : " ")} {(c.Function.Length > 0 ? c.Function : "?")}  {c.Script}:{c.Line}");
        }
        lines.Add("");
        lines.Add(T("Locals"));
        foreach (var v in f.Locals) Variable(lines, v, 1);
        lines.Add(T("Globals"));
        foreach (var v in f.Globals) Variable(lines, v, 1);
        return lines;
    }

    static void Variable(List<string> lines, ScriptVariableValue v, int depth)
    {
        lines.Add($"{new string(' ', depth * 2)}{v.Name}  [{v.Type}]  {v.Text}");
        if (v.Fields != null && depth < 4) foreach (var c in v.Fields) Variable(lines, c, depth + 1);
    }

    void Redraw()
    {
        if (_pause == null) return;
        var lines = Lines();
        var view = ((SceneTree)Engine.GetMainLoop()).Root.GetVisibleRect().Size;
        int height = Math.Min((int)view.Y - 2 * Margin, lines.Count * LineHeight + 2 * Margin);
        float left = view.X - Width - Margin, top = Margin;
        RenderingServer.CanvasItemClear(_item);
        RenderingServer.CanvasItemAddRect(_item, new Rect2(left, top, Width, height), new Color(0.05f, 0.05f, 0.07f, 0.94f));
        RenderingServer.CanvasItemAddRect(_item, new Rect2(left, top, Width, 3), new Color(0.95f, 0.65f, 0.15f));
        int rows = (height - 2 * Margin) / LineHeight;
        for (int i = 0; i < Math.Min(rows, lines.Count); i++)
        {
            var color = i == 0 ? new Color(0.95f, 0.65f, 0.15f) : i == 2 ? new Color(0.6f, 0.9f, 0.6f) : new Color(0.88f, 0.88f, 0.9f);
            _font.DrawString(_item, new Vector2(left + Margin, top + Margin + (i + 1) * LineHeight - 5), lines[i], HorizontalAlignment.Left, Width - 2 * Margin, FontSize, color);
        }
        RenderingServer.CanvasItemSetVisible(_item, true);
        _drawn = true;
    }

    bool Pressed(Key key)
    {
        bool now = Input.IsKeyPressed(key);
        bool was = !_down.Add(key);
        if (!now) _down.Remove(key);
        return now && !was;
    }

    /// <summary>Called by the pump while the script waits: shows the panel and takes the keys.</summary>
    public void Poll()
    {
        if (_pause == null) return;
        if (!_drawn) Redraw();
        var d = ScriptDebugSession.Debugger;
        bool shift = Input.IsKeyPressed(Key.Shift), ctrl = Input.IsKeyPressed(Key.Ctrl);
        if (Pressed(Key.F5)) d.Resume();
        else if (Pressed(Key.F11)) { if (shift) d.StepOut(); else d.StepInto(); }
        else if (Pressed(Key.F10)) d.StepOver();
        else if (Pressed(Key.Escape)) d.Abort();
        else if (ctrl && Pressed(Key.Down) && _frame + 1 < _pause.Frames.Count) { _frame++; Redraw(); }
        else if (ctrl && Pressed(Key.Up) && _frame > 0) { _frame--; Redraw(); }
    }
}
