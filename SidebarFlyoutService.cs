using System;
using System.Windows.Forms;

namespace MusicBeePlugin
{
    // MusicBee's FileNewTab command (found by decompiling MusicBee.exe): when the
    // current layout has no Navigator panel docked (i.e. the left sidebar is
    // hidden), it pops the left sidebar out as a temporary flyout so the user can
    // pick what to open in the empty tab. We fill the tab straight away, so that
    // flyout just gets in the way. This closes it the same way pressing Escape
    // does (the flyout's own close method, which puts the docked panels back).
    internal static class SidebarFlyoutService
    {
        private static MusicBeeInternals.SidebarFlyout _members;
        private static bool _membersSearched;

        public static bool IsOpen() => GetFlyout() != null;

        public static void Close()
        {
            try
            {
                var flyout = GetFlyout();
                if (flyout == null) return;

                _members.Close.Invoke(flyout, null);
            }
            catch (Exception ex)
            {
                Logger.Error("Error closing sidebar flyout", ex);
            }
        }

        private static Form GetFlyout()
        {
            if (!_membersSearched)
            {
                var mainFormType = ReflectionHelper.MainWindow?.GetType();
                if (mainFormType == null) return null;

                _membersSearched = true;
                _members = MusicBeeInternals.TryFind("SidebarFlyout", () => MusicBeeInternals.FindSidebarFlyout(mainFormType));
            }

            return _members?.Current.GetValue(null) as Form;
        }
    }
}
