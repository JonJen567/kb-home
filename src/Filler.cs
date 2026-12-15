// KB.Home: what fills a screen, such as a game. It still does when someone who plays in a borderless window clicks a chat or a
// widget on another screen, though it is then no longer the window in front.
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

class Filler
{
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);

    readonly Func<IntPtr, bool> fills;   // whether a window fills the screen, as the owner of this sees it
    readonly Func<Rectangle> where;      // that screen
    IntPtr game;
    public Filler(Func<IntPtr, bool> fills) : this(fills, () => Screen.PrimaryScreen.Bounds) { }
    public Filler(Func<IntPtr, bool> fills, Func<Rectangle> where) { this.fills = fills; this.where = where; }

    public bool Now(IntPtr front)
    {
        game = Next(game, front, fills(front), Elsewhere(front), game != IntPtr.Zero && Native.IsWindowVisible(game) && !IsIconic(game) && !BarWindow.Cloaked(game) && fills(game));
        return game != IntPtr.Zero;
    }

    // The window that fills the screen now. `kept` did so before, and `still` does. For a moment between two windows none is in front.
    public static IntPtr Next(IntPtr kept, IntPtr front, bool frontFills, bool frontElsewhere, bool still)
    {
        return frontFills ? front : still && (frontElsewhere || front == IntPtr.Zero) ? kept : IntPtr.Zero;
    }

    // The desktop is one window over all screens, so for that one the mouse tells where it was clicked.
    bool Elsewhere(IntPtr front)
    {
        Native.RECT r;
        Rectangle main = where();
        string kind = BarWindow.ClassOf(front);
        if (kind == "Progman" || kind == "WorkerW") return !main.Contains(Cursor.Position);
        return Native.GetWindowRect(front, out r) && !main.Contains((r.left + r.right) / 2, (r.top + r.bottom) / 2);
    }
}
