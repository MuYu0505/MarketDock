using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace MarketDock
{
    /// <summary>
    /// A custom-drawn button that still behaves like a real button: mouse click, keyboard
    /// (Tab, Enter, Space), visible focus cue and a UI Automation Invoke pattern.
    /// </summary>
    public class ActionBorder : Border
    {
        public event Action Activated;
        private Effect _normalEffect;
        private bool _hasNormalEffect;
        private bool _pressedHere;

        public ActionBorder()
        {
            Cursor = Cursors.Hand;
            Focusable = true;
            FocusVisualStyle = null; // use the custom blue focus glow instead of a dotted theme rectangle
            KeyboardNavigation.SetIsTabStop(this, true);
            GotKeyboardFocus += OnGotFocus;
            LostKeyboardFocus += OnLostFocus;
        }

        public void InvokeFromAutomation()
        {
            var handler = Activated;
            if (handler != null) handler();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            _pressedHere = !e.Handled;
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            _pressedHere = false;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool pressed = _pressedHere;
            _pressedHere = false;
            if (pressed && !e.Handled)
            {
                base.OnMouseLeftButtonUp(e);
                e.Handled = true;
                InvokeFromAutomation();
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Enter || e.Key == Key.Space)
            {
                e.Handled = true;
                InvokeFromAutomation();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return new ActionBorderAutomationPeer(this);
        }

        private void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            _normalEffect = Effect;
            _hasNormalEffect = true;
            Effect = new DropShadowEffect
            {
                Color = (Color)ColorConverter.ConvertFromString("#628DEE"),
                BlurRadius = 10, ShadowDepth = 0, Opacity = 0.55,
                RenderingBias = RenderingBias.Performance
            };
        }

        private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (_hasNormalEffect)
            {
                Effect = _normalEffect;
                _hasNormalEffect = false;
            }
        }
    }

    internal sealed class ActionBorderAutomationPeer : FrameworkElementAutomationPeer, IInvokeProvider
    {
        private readonly ActionBorder _target;

        public ActionBorderAutomationPeer(ActionBorder owner) : base(owner)
        {
            _target = owner;
        }

        protected override AutomationControlType GetAutomationControlTypeCore()
        {
            return AutomationControlType.Button;
        }

        protected override string GetClassNameCore()
        {
            return "ActionBorder";
        }

        protected override bool IsControlElementCore()
        {
            return true;
        }

        protected override bool IsContentElementCore()
        {
            return true;
        }

        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            if (!string.IsNullOrWhiteSpace(name)) return name;
            return AutomationProperties.GetName(_target);
        }

        public override object GetPattern(PatternInterface patternInterface)
        {
            if (patternInterface == PatternInterface.Invoke) return this;
            return base.GetPattern(patternInterface);
        }

        public void Invoke()
        {
            if (!_target.IsEnabled) throw new ElementNotEnabledException();
            _target.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(_target.InvokeFromAutomation));
        }
    }
}
