using System.ComponentModel;
using System.Windows;

namespace App.Library.Styling
{
    /// <summary>
    /// Follows the contrast themes of Windows (Settings > Accessibility > Contrast themes).
    /// A user who needs such a theme has chosen its colors; the application then uses those
    /// instead of its own, like Windows itself does.
    /// </summary>
    public static class HighContrast
    {
        private static ResourceDictionary? colors;

        /// <summary>
        /// Uses the colors of the contrast theme when one is on, now and when the user turns it on or off
        /// </summary>
        public static void Follow(Application application)
        {
            Apply(application);

            SystemParameters.StaticPropertyChanged += (object? sender, PropertyChangedEventArgs e) =>
            {
                if (e.PropertyName == nameof(SystemParameters.HighContrast))
                {
                    application.Dispatcher.BeginInvoke(new System.Action(() => Apply(application)));
                }
            };
        }

        private static void Apply(Application application)
        {
            var dictionaries = application.Resources.MergedDictionaries;

            if (colors != null)
            {
                dictionaries.Remove(colors);
                colors = null;
            }

            if (SystemParameters.HighContrast)
            {
                // Added last, so it is found before the colors of the application
                colors = CreateColors();
                dictionaries.Add(colors);
            }
        }

        /// <summary>
        /// The brushes of Styling/Colors.xaml in the colors of the theme: text on the window,
        /// and the highlight of the theme for what is the main action or selected.
        /// Borders get the color of the text, a theme has no separate color for them.
        /// </summary>
        private static ResourceDictionary CreateColors() => new()
        {
            ["BackgroundBrush"] = SystemColors.WindowBrush,
            ["SubtleBrush"] = SystemColors.WindowBrush,
            ["SurfaceBrush"] = SystemColors.WindowBrush,
            ["ControlBorderBrush"] = SystemColors.WindowTextBrush,
            ["ControlBorderHoverBrush"] = SystemColors.HighlightBrush,
            ["DividerBrush"] = SystemColors.WindowTextBrush,

            ["TextBrush"] = SystemColors.WindowTextBrush,
            ["SecondaryTextBrush"] = SystemColors.WindowTextBrush,
            ["DisabledTextBrush"] = SystemColors.GrayTextBrush,
            ["LinkBrush"] = SystemColors.HotTrackBrush,

            ["PrimaryBrush"] = SystemColors.HighlightBrush,
            ["PrimaryHoverBrush"] = SystemColors.HighlightBrush,
            ["PrimaryPressedBrush"] = SystemColors.HighlightBrush,
            ["PrimaryTextBrush"] = SystemColors.HighlightTextBrush,
            ["SelectionBrush"] = SystemColors.HighlightBrush,
            ["SelectionTextBrush"] = SystemColors.HighlightTextBrush,
            ["SecondaryBrush"] = SystemColors.WindowBrush,

            // No tint over the background: it would change the contrast the user asked for
            ["SubtleHoverBrush"] = System.Windows.Media.Brushes.Transparent,
            ["SubtlePressedBrush"] = System.Windows.Media.Brushes.Transparent,
            ["DisabledBrush"] = SystemColors.WindowBrush,

            ["RedBrush"] = SystemColors.HighlightBrush,
            ["RedHoverBrush"] = SystemColors.HighlightBrush,
            ["RedPressedBrush"] = SystemColors.HighlightBrush,

            ["NotificationBrush"] = SystemColors.WindowBrush,
            ["NotificationBorderBrush"] = SystemColors.WindowTextBrush,
        };
    }
}
