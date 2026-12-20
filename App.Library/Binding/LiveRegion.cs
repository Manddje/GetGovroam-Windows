using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace App.Library.Binding
{
    /// <summary>
    /// Makes a screen reader read a text when it changes, without the user moving to it:
    /// the title of the page that is shown, the result of connecting, a notification.
    /// Without it a user who cannot see the window does not know that something happened.
    /// </summary>
    public static class LiveRegion
    {
        public static readonly DependencyProperty AnnounceProperty =
            DependencyProperty.RegisterAttached(
                "Announce", typeof(bool), typeof(LiveRegion),
                new UIPropertyMetadata(false, OnAnnounceChanged));

        public static bool GetAnnounce(DependencyObject obj) => (bool)obj.GetValue(AnnounceProperty);

        public static void SetAnnounce(DependencyObject obj, bool value) => obj.SetValue(AnnounceProperty, value);

        private static void OnAnnounceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not TextBlock textBlock || !(bool)e.NewValue)
            {
                return;
            }

            // Polite: read after what is being read now, not instead of it
            AutomationProperties.SetLiveSetting(textBlock, AutomationLiveSetting.Polite);

            var text = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
            void OnTextChanged(object? sender, System.EventArgs args) => Announce(textBlock);

            textBlock.Loaded += (sender, args) =>
            {
                text.RemoveValueChanged(textBlock, OnTextChanged);
                text.AddValueChanged(textBlock, OnTextChanged);
            };
            textBlock.Unloaded += (sender, args) => text.RemoveValueChanged(textBlock, OnTextChanged);
        }

        private static void Announce(TextBlock textBlock)
        {
            if (string.IsNullOrWhiteSpace(textBlock.Text) || !textBlock.IsVisible)
            {
                return;
            }

            // Only when a screen reader or another assistive tool is listening
            if (AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            {
                UIElementAutomationPeer.CreatePeerForElement(textBlock)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
        }
    }
}
