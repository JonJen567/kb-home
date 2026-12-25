using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

// Lets the arrow keys and a controller use what the mouse can press on a board: from button to button, and along a slider.
// Everything that can be pressed in KB.Home has the hand as its pointer, so that is what is looked for.
class Reach
{
    readonly FrameworkElement area;
    FrameworkElement at;
    Rect last;       // where the mark was, for when what it stood on has been drawn again
    Ring ring;

    public Reach(FrameworkElement where) { area = where; }
    public bool Marked { get { return ring != null; } }
    public FrameworkElement At { get { return at; } }

    // The next one in a direction: the nearest, where being off to the side counts more than being far. -1 when there is none.
    public static int Next(IList<Rect> all, Rect from, int x, int y)
    {
        int best = -1; double least = double.MaxValue;
        for (int i = 0; i < all.Count; i++)
        {
            Rect r = all[i];
            double ahead = x != 0 ? x * (Middle(r).X - Middle(from).X) : y * (Middle(r).Y - Middle(from).Y);
            if (r == from || ahead < 1) continue;
            // Up and down only to another row, not to a neighbour that stands a little higher.
            if (y != 0 && (y > 0 ? r.Top < from.Bottom - Math.Min(r.Height, from.Height) / 2 : r.Bottom > from.Top + Math.Min(r.Height, from.Height) / 2)) continue;
            // Left and right stays in the row.
            if (x != 0 && Apart(r.Top, r.Bottom, from.Top, from.Bottom) > 0) continue;
            double gap = x != 0 ? Apart(r.Left, r.Right, from.Left, from.Right) : Apart(r.Top, r.Bottom, from.Top, from.Bottom);
            double aside = x != 0 ? Math.Abs(Middle(r).Y - Middle(from).Y) : Apart(r.Left, r.Right, from.Left, from.Right) * 2 + Math.Abs(Middle(r).X - Middle(from).X) * 0.2;
            double far = gap + aside + ahead * 0.05;
            if (far < least) { least = far; best = i; }
        }
        if (best >= 0 || x == 0) return best;
        // Nobody else in the row: the nearest one on that side, higher or lower. Otherwise nobody would come to a widget
        // that stands by itself in a corner.
        for (int i = 0; i < all.Count; i++)
        {
            Rect r = all[i];
            if (x > 0 ? r.Left < from.Right : r.Right > from.Left) continue;
            double far = Apart(r.Left, r.Right, from.Left, from.Right) + Apart(r.Top, r.Bottom, from.Top, from.Bottom) * 2;
            if (far < least) { least = far; best = i; }
        }
        return best;
    }
    static Point Middle(Rect r) { return new Point(r.X + r.Width / 2, r.Y + r.Height / 2); }
    static double Apart(double a1, double a2, double b1, double b2) { return Math.Max(0, Math.Max(a1, b1) - Math.Min(a2, b2)); }

    List<FrameworkElement> Stops()
    {
        var found = new List<FrameworkElement>();
        Look(area, found);
        return found;
    }
    static void Look(DependencyObject under, List<FrameworkElement> found)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var e = VisualTreeHelper.GetChild(under, i) as FrameworkElement;
            if (e == null || !e.IsVisible || !e.IsHitTestVisible || !e.IsEnabled) continue;
            if (e is TextBox || e.ReadLocalValue(FrameworkElement.CursorProperty) == Cursors.Hand && e.ActualWidth > 0) found.Add(e);
            if (!(e is TextBox)) Look(e, found);
        }
    }
    Rect Place(FrameworkElement e) { return e.TransformToAncestor(area).TransformBounds(new Rect(0, 0, e.ActualWidth, e.ActualHeight)); }

    // Moves the mark. False when there is nothing that way, so that it can leave the board. On a slider left and right turn it.
    public bool Move(int x, int y)
    {
        List<FrameworkElement> all = Stops();
        if (all.Count == 0) { Clear(); return false; }
        var slider = at as Level;
        if (x != 0 && slider != null && Marked && all.Contains(at)) { slider.Step(x * 0.05); return true; }
        List<Rect> places = all.Select(Place).ToList();
        if (!Marked)
        {
            // Where it was last, or the one nearest to the corner where reading starts. From below it comes in at the bottom.
            Rect near = last.Width > 0 ? last : new Rect(0, y < 0 ? area.ActualHeight : 0, 0, 0);
            Mark(all[Nearest(places, near)]);
            return true;
        }
        Rect from = all.Contains(at) ? Place(at) : last;
        int to = Next(places, from, x, y);
        if (to < 0) { if (!all.Contains(at)) Mark(all[Nearest(places, last)]); return false; }
        Mark(all[to]);
        return true;
    }
    static int Nearest(List<Rect> places, Rect to)
    {
        int best = 0;
        for (int i = 1; i < places.Count; i++) if ((Middle(places[i]) - Middle(to)).LengthSquared < (Middle(places[best]) - Middle(to)).LengthSquared) best = i;
        return best;
    }

    // Presses what is marked, as the mouse does.
    public bool Press()
    {
        if (!Marked) return Move(0, 1);
        if (!Stops().Contains(at)) { Mark(null); return Move(0, 1); }
        if (at is TextBox) { at.Focus(); return true; }
        if (at is Level) return true;
        at.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent, Source = at });
        // What it does may draw the board again: the mark then stands on the one that took its place.
        area.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(delegate
        {
            if (!Marked) return;
            List<FrameworkElement> all = Stops();
            if (all.Count == 0) Clear(); else if (!all.Contains(at)) Mark(all[Nearest(all.Select(Place).ToList(), last)]);
        }));
        return true;
    }

    // Takes the mark away. The next time it starts where it was.
    public void Clear() { Mark(null); }

    void Mark(FrameworkElement to)
    {
        if (ring != null) { ring.Leave(); ring = null; }
        at = to;
        if (at == null) return;
        at.BringIntoView();
        last = Place(at);
        AdornerLayer layer = AdornerLayer.GetAdornerLayer(at);
        ring = new Ring(at, layer);
        if (layer != null) layer.Add(ring);
    }

    // The same ring as around the marked app on the home screen.
    class Ring : Adorner
    {
        readonly AdornerLayer layer;
        public Ring(UIElement what, AdornerLayer on) : base(what) { layer = on; IsHitTestVisible = false; }
        public void Leave() { if (layer != null) layer.Remove(this); }
        protected override void OnRender(DrawingContext d)
        {
            var b = AdornedElement as Border;
            double round = b == null ? 10 : Math.Min(b.CornerRadius.TopLeft, AdornedElement.RenderSize.Height / 2);
            var place = new Rect(AdornedElement.RenderSize);
            place.Inflate(5, 5);
            d.DrawRoundedRectangle(null, new Pen(Ui.Fore, 3), place, round + 5, round + 5);
        }
    }
}
