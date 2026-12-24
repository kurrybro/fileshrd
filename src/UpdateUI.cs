using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Fileshrd {
    internal sealed partial class View {
        readonly DispatcherTimer updateTimer = new DispatcherTimer { Interval=TimeSpan.FromHours(1) };
        Release available;
        bool checking, installing;
        string dismissed;
        string AutoFile { get { return Path.Combine(Tools.Home, "auto-update"); } }
        bool Automatic { get { return Find<CheckBox>("AutoInstall").IsChecked == true; } }

        void InitializeUpdates() {
            Label("AppVersion").Text = "Version " + Release.Current.ToString(3) + "   /   Windows x64";
            var auto = Find<CheckBox>("AutoInstall");
            auto.IsChecked = File.Exists(AutoFile);
            auto.Click += (s,e) => {
                try {
                    Directory.CreateDirectory(Tools.Home);
                    if (Automatic) File.WriteAllText(AutoFile,"enabled");
                    else File.Delete(AutoFile);
                    Label("AppStatus").Text = Automatic
                        ? "Automatic updates start at the next check with an empty queue and no pasted links."
                        : "You’ll be asked before fileshrd restarts.";
                } catch (Exception ex) {
                    auto.IsChecked = File.Exists(AutoFile);
                    Notice(ex.Message);
                }
            };
            On("InstallNow", () => InstallApp(false));
            On("Later", () => {
                if (available != null) dismissed = available.Tag;
                Show("UpgradeCard",false);
                Label("AppStatus").Text="Update postponed. You can still install it from this page.";
            });
            On("AppUpdate", () => {
                if (available == null) CheckApp(true);
                else InstallApp(false);
            });
            Window.Closed += (s,e) => { closing=true; updateTimer.Stop(); };
        }

        // Deliberately separate from construction so tests never contact GitHub.
        internal void StartUpdateChecks() {
            updateTimer.Tick += (s,e) => CheckApp(false);
            updateTimer.Start();
            CheckApp(false);
        }
        void RefreshUpdates() {
            bool busy = installing || updating || items.Any(entry => entry.Pending);
            Btn("AppUpdate").Content = checking ? "Checking…" : installing ? "Updating…" :
                available == null ? "Check for updates" : "Update & restart";
            Btn("AppUpdate").IsEnabled = !checking && !busy;
            Btn("InstallNow").IsEnabled = !busy && !checking;
            Btn("InstallNow").ToolTip = busy ? "Available after downloads finish" : null;
        }
        internal void Offer(Release next) {
            available = next;
            Show("UpgradeCard", next != null && dismissed != next.Tag);
            if (next == null) {
                Label("AppStatus").Text="You have the latest stable version.";
            } else {
                Label("UpgradeVersion").Text="fileshrd " + next.Version.ToString(3);
                Label("AppStatus").Text="fileshrd " + next.Version.ToString(3) + " is available. Your saved files and preferences will stay in place.";
            }
            RefreshUpdates();
        }
        async void CheckApp(bool manual) {
            if (checking || installing || closing) return;
            checking = true;
            RefreshUpdates();
            Label("AppStatus").Text="Checking GitHub for a stable release…";
            try {
                var next=await Task.Run(() => { Release.PruneCache(); return Release.Check(); });
                if (closing) return;
                Offer(next);
                if (!manual && Automatic && next != null && dismissed != next.Tag &&
                    Window.IsEnabled && !updating && !processing && items.Count==0 &&
                    String.IsNullOrWhiteSpace(input.Text)) InstallApp(true);
            } catch (WebException e) {
                using (var response=e.Response as HttpWebResponse) {
                    Label("AppStatus").Text=response!=null && response.StatusCode==HttpStatusCode.NotFound
                        ? "No public release found yet. fileshrd will check again later."
                        : "GitHub is unavailable. You can keep using fileshrd and check again later.";
                }
            } catch (Exception e) {
                Label("AppStatus").Text=e is InvalidDataException ? e.Message : "The release could not be verified.";
            } finally { checking=false; RefreshUpdates(); }
        }
        async void InstallApp(bool automatic) {
            if (installing || closing || available==null || processing || updating || items.Any(i=>i.Pending)) return;
            if (!String.IsNullOrWhiteSpace(input.Text)) {
                if (!automatic) Notice("Save or clear your pasted links before restarting.");
                return;
            }
            var release=available;
            installing=true;
            Window.IsEnabled=false;
            RefreshUpdates();
            Label("AppStatus").Text="Downloading and verifying fileshrd " + release.Tag + "…";
            Label("UpgradeVersion").Text="Installing " + release.Tag + "…";
            try {
                await Task.Run(() => release.StartInstall(release.Download()));
                closing=true;
                installing=false;
                updateTimer.Stop();
                Window.Close();
            } catch (Exception e) {
                Window.IsEnabled=true;
                installing=false;
                dismissed=release.Tag;
                Label("UpgradeVersion").Text="Retry " + release.Tag;
                Label("AppStatus").Text="Update failed. The current app was kept. Check your connection and folder permissions.";
                RefreshUpdates();
                if (!automatic) Notice("Couldn’t install the update.\n\n" + e.Message);
            }
        }
    }
}
