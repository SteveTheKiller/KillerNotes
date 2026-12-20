using System;

// ============================================================
// TABS IN THE TITLE BAR
//
// The sizes and the fit every app's title bar tabs share. Where the strip goes, what it must stay
// clear of and how it is drawn stay in each app.
//
// Rules:
//   - A tab is 2px shorter than the title bar, so it stands clear of the bar's top: 27px in the
//     family's 29px bar. Its foot still tucks into the page below (TabTuck).
//   - A tab is 165px at most. It shrinks to 120px as the title bar fills up, and to 100px once it
//     is crowded.
//   - A search box or the like beside the tabs gives up its room between those two steps: first the
//     tabs go to 120px, then the box gets narrower, then the tabs go to 100px. Room tells the app
//     how much the tabs ask for. The box is the app's own, and so is how far it shrinks or folds.
//     Work its width out from the window's width and the tabs, never from the width it has now, or
//     the two keep pushing each other at a boundary.
//   - One tab hides the strip and the second brings it back. An app whose tabs are fixed views
//     passes fixedViews and always shows them.
//   - At least 120px of title bar stays empty to drag the window by.
//   - When the tabs don't all fit, the strip stays in the title bar, shows as many as do and lists
//     the rest in its overflow menu. The open tab always shows; the app's strip sees to that.
//   - It drops into a row of its own only when not even one tab fits beside its buttons, and comes
//     back up once the window is wide enough again. A strip without an overflow menu drops as soon
//     as its tabs don't all fit.
//   - Each app has a switch that keeps the tabs in their own row, "Tabs in title bar" on the window
//     card, on at first and remembered.
//   - 98SE keeps its own rules, since a navy caption has no tabs in it. Each app checks for it.
//
// ---- Wiring it up -------------------------------------------------------------------------
//   1. Copy this file unchanged. The namespace is shared on purpose, like TabTuck, and nothing in
//      it belongs to WPF, so the Linux apps compile the same file.
//   2. Work out the stretch the strip may use, in the title bar's own units: from Grab past the
//      title's last control to Gap before the caption buttons, inside the page's rounded corners.
//   3. Pass it to Fit. False means the strip's own row. A strip drawn at the app size passes the
//      stretch divided by its scale and multiplies Left and Width back.
//   4. Set the strip's height from Height, not from the tabs' padding, which leaves them short.
//
// ---- What the apps still have to change ------------------------------------------------------
//   - KillerScan: its TitleTabMax is 150 and its fit is its own. Its five views are fixed, so it
//     passes fixedViews, and 0 for overflow. Its tab height is already right.
//   - KillerShot: its TitleTabMax is 150, it goes up only with room for three tabs, the strip shows
//     from its own TabsShown, and the band keeps its row's height in the title bar.
//   - KillerShell: its strips go up only in a maximized window, by lifting the panes, and each takes
//     its pane's width. Height and Shows apply. Fit does not: it lays out one right-aligned strip.
// ============================================================
namespace KillerFamily.Windowing
{
    /// <summary>A strip that fits the title bar: its left edge and width, one tab's width, and how many tabs show.</summary>
    public struct TitleTabStrip
    {
        public double Left, Width, TabWidth;
        public int Shown;
    }

    public static class TitleTabs
    {
        /// <summary>The widest a tab gets, the narrowest while anything else in the title bar can still give up room, and
        /// the narrowest of all.</summary>
        public const double Widest = 165, Narrowest = 120, Crowded = 100;
        /// <summary>The empty title bar left to drag the window by.</summary>
        public const double Grab = 120;
        /// <summary>The space between the strip and the caption buttons.</summary>
        public const double Gap = 8;
        /// <summary>How far a tab stands below the top of the title bar.</summary>
        public const double Clear = 2;

        /// <summary>How tall a tab is in a title bar of this height.</summary>
        public static double Height(double titleBar) => Math.Max(0, titleBar - Clear);

        /// <summary>Whether the strip shows at all with this many tabs.</summary>
        public static bool Shows(int tabs, bool fixedViews = false) => tabs > (fixedViews ? 0 : 1);

        /// <summary>The stretch that holds every tab at Narrowest, before they get crowded. See Fit for the rest.</summary>
        public static double Room(int tabs, double before, double button) =>
            Math.Max(1, tabs) * Narrowest + Math.Max(0, before) + Math.Max(0, button);

        /// <summary>
        /// Fits the strip between two points of the title bar, right-aligned on the second. False when it has to go in
        /// its own row.
        /// </summary>
        /// <param name="before">Room the strip needs at the ends of its tabs: a foot curve left of the first one and
        /// another right of the last, or the open tab loses a foot there.</param>
        /// <param name="button">Width of the new tab button, 0 without one.</param>
        /// <param name="overflow">Width of the overflow button, which takes its room only when not every tab fits. 0 for
        /// a strip without an overflow menu, where either all tabs fit or the strip goes in its own row.</param>
        public static bool Fit(double from, double to, int tabs, double before, double button, double overflow, out TitleTabStrip strip)
        {
            strip = default;
            int open = Math.Max(1, tabs);
            double forAll = to - from - Math.Max(0, before) - Math.Max(0, button), forSome = forAll - overflow;
            bool all = open * Crowded <= forAll;
            if (!all && !(overflow > 0 && Crowded <= forSome)) return false;

            double room = all ? forAll : forSome;
            strip.Shown = all ? open : Math.Max(1, (int)(room / Crowded));
            strip.TabWidth = Math.Min(Widest, room / strip.Shown);
            strip.Width = strip.TabWidth * strip.Shown + to - from - room;
            strip.Left = to - strip.Width;
            return true;
        }
    }
}
