// KB.Home: what a screen reader is told. Windows leaves plain boxes out, so a box that can be pressed says here that it is a button,
// and a bar that can be dragged that it is a slider. Nothing of this is made before a screen reader asks for it.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// A box that does something when it is pressed.
class PressBox : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() { return new Told(this); }

    class Told : FrameworkElementAutomationPeer, IInvokeProvider
    {
        public Told(PressBox box) : base(box) { }
        protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Button; }
        protected override string GetClassNameCore() { return "Button"; }
        public override object GetPattern(PatternInterface what) { return what == PatternInterface.Invoke ? this : base.GetPattern(what); }
        // Without a name of its own it is called by the words in it. The signs are letters of another font and say nothing.
        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            return !string.IsNullOrEmpty(name) ? name : string.Join(" ", Words(Owner).Where(t => t.FontFamily != Ui.Icons && t.Text.Trim() != "").Select(t => t.Text));
        }
        static IEnumerable<TextBlock> Words(DependencyObject part)
        {
            var text = part as TextBlock;
            if (text != null) { yield return text; yield break; }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++) foreach (TextBlock t in Words(VisualTreeHelper.GetChild(part, i))) yield return t;
        }
        // The same as a press with the mouse. Later, as the screen reader waits for this to return, and a press can open a window.
        public void Invoke()
        {
            if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
            Owner.Dispatcher.BeginInvoke(new Action(delegate { Owner.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent }); }));
        }
    }
}

// The level of a volume or a lamp, in percent.
class LevelTold : FrameworkElementAutomationPeer, IRangeValueProvider
{
    readonly Level level;
    public LevelTold(Level level) : base(level) { this.level = level; }
    protected override AutomationControlType GetAutomationControlTypeCore() { return level.Fixed ? AutomationControlType.ProgressBar : AutomationControlType.Slider; }
    protected override string GetClassNameCore() { return level.Fixed ? "ProgressBar" : "Slider"; }
    public override object GetPattern(PatternInterface what) { return what == PatternInterface.RangeValue ? this : base.GetPattern(what); }
    public double Value { get { return Math.Round(level.Value * 100); } }
    public double Minimum { get { return 0; } }
    public double Maximum { get { return 100; } }
    public double SmallChange { get { return 5; } }
    public double LargeChange { get { return 20; } }
    public bool IsReadOnly { get { return level.Fixed || !level.IsEnabled; } }
    public void SetValue(double percent) { if (IsReadOnly) throw new System.Windows.Automation.ElementNotEnabledException(); level.Step(percent / 100 - level.Value); }
}
