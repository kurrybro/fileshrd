using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using System.ComponentModel;

[assembly:AssemblyTitle("fileshrd")]
[assembly:AssemblyDescription("Save audio from YouTube and SoundCloud")]
[assembly:AssemblyProduct("fileshrd")]

[assembly:AssemblyCompany("kurrybro")]
[assembly:AssemblyCopyright("Copyright (c) 2026 kurrybro")]
namespace Fileshrd {
    class Program {
        static void UseSecondMonitor(Window window) {
            var monitor = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(screen => !screen.Primary);
            if (monitor == null) return;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Loaded += (s,e) => {
                var area = monitor.WorkingArea;
                var transform = PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice;
                var center = transform.Transform(new Point(area.Left + area.Width / 2.0, area.Top + area.Height / 2.0));
                window.Left = center.X - window.ActualWidth / 2;
                window.Top = center.Y - window.ActualHeight / 2;
            };
        }

        [STAThread]
        public static void Main(string[] args) {
            try {
                var app = new Application();
                var view = new View();
                if (args.Contains("--second-monitor")) UseSecondMonitor(view.Window);
                EventHandler opened = null;
                opened = (sender,e) => {
                    view.Window.ContentRendered -= opened;
                    Release.SignalLaunch(args);
                    view.StartUpdateChecks();
                };
                view.Window.ContentRendered += opened;
                app.Run(view.Window);
            } catch (Exception ex) {
                MessageBox.Show(ex.GetBaseException().Message, "fileshrd", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
    internal enum State { Waiting, Active, NeedsFile, Saved, Failed, Cancelled }
    internal sealed class Entry {
        public Track Track;
        public string Folder;
        public State State;
        public TextBlock Title, Text;
        public Border Row;
        public Button Action, Other;
        public ProgressBar Bar;
        public CancellationTokenSource Stop;
        public string Error;
        public bool Pending { get { return State==State.Waiting || State==State.Active; } }
    }

    internal sealed partial class View {
        internal Window Window;
        readonly List<Entry> items = new List<Entry>();
        internal IEnumerable<Entry> Entries { get { return items; } }
        string folder, page="Form", last="Form";
        Format format;
        bool processing, closing, updating;
        TextBox input;
        const string FooterText = "Only download audio you own or have permission to save.";
        const string Success = "#54F58B", Warning = "#F1F4F2", Muted = "#ADB4B0";
        T Find<T>(string id) where T:class { return (T)Window.FindName(id); }
        Button Btn(string id) { return Find<Button>(id); }
        TextBlock Label(string id) { return Find<TextBlock>(id); }
        void On(string name, Action action) { Btn(name).Click += (s,e) => action(); }
        void Show(string id, bool show) { Find<UIElement>(id).Visibility = show ? Visibility.Visible : Visibility.Collapsed; }
        void Notice(string text) { MessageBox.Show(Window,text,"fileshrd",MessageBoxButton.OK, MessageBoxImage.Information); }
        string Settings { get { return Path.Combine(Tools.Home,"preferences.txt"); } }
        void Remember() {
            try {
                Directory.CreateDirectory(Tools.Home);
                File.WriteAllLines(Settings,new[]{folder,format.ToString()});
            } catch { /* preferences are optional */ }
        }
        void Restore() {
            string music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
            if (music=="") music=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Music");
            folder = Path.Combine(music,"fileshrd");
            format=Format.Original;
            try {
                var prefsPath = File.Exists(Settings) ? Settings : Path.Combine(Tools.PreviousHome, "preferences.txt");
                if (File.Exists(prefsPath)) {
                    var prefs=File.ReadAllLines(prefsPath);
                    if (prefs.Length==2) {
                        if (Path.IsPathRooted(prefs[0]) && prefs[0].Length<=200 &&
                            (prefsPath==Settings || !String.Equals(Path.GetFullPath(prefs[0]), Path.Combine(music,"Wavekeep"),
                                StringComparison.OrdinalIgnoreCase))) folder=Path.GetFullPath(prefs[0]);
                        if (Enum.IsDefined(typeof(Format),prefs[1])) format=(Format)Enum.Parse(typeof(Format),prefs[1]);
                    }
                }
            } catch { }
            Find<RadioButton>(format.ToString()).IsChecked=true;
            RefreshFormat();
            SetFolder(folder);
        }
        void RefreshFormat() {
            string[] hints = {
                "Keeps the original SoundCloud file or the best available YouTube audio.",
                "Plays on most devices. Converting to MP3 can lose some audio detail.",
                "Stores decoded audio in less space than WAV. Source quality still sets the limit.",
                "Uncompressed audio for editing. WAV files use the most disk space."
            };
            Label("Hint").Text=hints[(int)format];
        }
        void SetFolder(string path) {
            folder=path;
            Label("Destination").Text=folder;
            Label("Destination").ToolTip=folder;
        }
        void ChooseFolder() {
            try {
                string path=FolderDialog.Pick(Window,Directory.Exists(folder)?folder:Path.GetDirectoryName(folder));
                if(path==null) return;
                if(path.Length>200){ Notice("Choose a shorter folder path so there’s room for the title."); return; }
                SetFolder(path); Remember();
            } catch (Exception ex) { Notice(ex.Message); }
        }
        void OpenDirectory(string path) {
            try {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
            } catch (Exception ex) { Notice("Couldn’t open the folder.\n\n"+ex.Message); }
        }
        void OpenFile(Entry item,bool select) {
            try {
                var path=item.Track.FileName;
                if(!File.Exists(path)) { Notice("This audio file may have been moved or deleted."); return; }
                if (select) Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),
                    "/select,\""+path+"\""){UseShellExecute=false});
                else Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
            } catch (Exception ex) { Notice("Couldn’t open this audio file. Try opening its folder instead.\n\n"+ex.Message); }
        }

        void OpenTrack(Entry item) {
            try {
                string url = item.Track.Id;
                if (!Links.IsSoundCloud(url) || Links.Id(url) != url) return;
                Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
            } catch (Exception ex) { Notice("Couldn’t open SoundCloud.\n\n"+ex.Message); }
        }

        void ChooseSource(Entry item) {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Title = "Select the file you downloaded from SoundCloud",
                Filter = "Audio files|*.wav;*.flac;*.mp3;*.m4a;*.aac;*.ogg;*.opus;*.aif;*.aiff;*.wma;*.alac",
                CheckFileExists = true
            };
            try {
                if (dialog.ShowDialog(Window) == true) QueueFile(item, dialog.FileName);
            } catch(Exception ex) { Notice(ex.Message); }
        }
        internal void QueueFile(Entry item, string file) {
            if (item.Pending || !item.Track.IsSoundCloud || updating || closing || installing) return;
            item.Track = new Track(item.Track.Id,item.Track.Format) { LocalSource=file };
            item.State = State.Waiting; item.Error = null;
            Paint(item,"Queued",-1); RefreshList(); ProcessQueue();
        }

        public View() {
            using (var xml=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                Window=(Window)XamlReader.Load(xml);
            var area=SystemParameters.WorkArea;
            double scale=Math.Min(1,Math.Min((area.Height-12)/674,(area.Width-12)/940));
            if(scale < 1) Find<Border>("Frame").LayoutTransform=new ScaleTransform(Math.Max(.5,scale), Math.Max(.5,scale));
            Design.Draw(Find<Canvas>("Art"));
            input=Find<TextBox>("LinksBox");
            input.TextChanged += (s,e)=>InputChanged();
            input.GotKeyboardFocus += (s,e)=>BorderColor();
            input.LostKeyboardFocus += (s,e)=>BorderColor();
            input.PreviewDragOver += (s,e)=>{ e.Effects=e.Data.GetDataPresent(DataFormats.UnicodeText)?DragDropEffects.Copy:DragDropEffects.None; e.Handled=true; };
            input.PreviewDrop += (s,e)=>{ e.Handled=true; Append(e.Data.GetData(DataFormats.UnicodeText) as string); };
            input.AllowDrop=true;
            Find<Border>("LinkBorder").MouseLeftButtonDown += (s,e)=>{ if (!input.IsKeyboardFocusWithin) input.Focus(); };
            Restore();
            foreach(Format f in Enum.GetValues(typeof(Format))) {
                Format selected=f;
                Find<RadioButton>(f.ToString()).Checked += (s,e)=>{ format=selected; RefreshFormat(); Remember(); };
            }
            Find<Grid>("Header").MouseLeftButtonDown += (s,e)=>{ if (e.ButtonState==MouseButtonState.Pressed) Window.DragMove(); };
            On("Exit",()=>Window.Close());
            On("Minimize",()=>Window.WindowState=WindowState.Minimized);
            On("OpenFolder",()=>OpenDirectory(folder));
            On("Explore",()=>OpenDirectory(folder));
            On("Change",ChooseFolder);
            On("Paste",()=>{ try { Append(Clipboard.GetText()); } catch { Warn("Couldn’t read the clipboard. Try Ctrl+V."); } });
            On("Save",Submit);
            On("Navigate",()=>Navigate("Library"));
            On("Help",()=>Navigate("Guide"));
            On("Home",()=>Navigate("Form"));
            On("New",()=>Navigate("Form"));
            On("Update",Update);
            On("Licenses",Notices);
            On("Clear",()=>{
                foreach(var i in items.Where(i=>!i.Pending).ToArray()) {
                    Find<StackPanel>("Queue").Children.Remove(i.Row);
                    items.Remove(i);
                }
                RefreshList();
            });
            On("CancelAll",CancelAll);
            Window.PreviewKeyDown += (s,e)=>{
                if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.Control && page=="Form"){ e.Handled=true; Submit(); }
                if(e.Key==Key.Escape && page!="Form"){ e.Handled=true; Navigate(page=="Guide"?last:"Form"); }
            };
            Window.Closing += Closing;
            Find<StackPanel>("Brand").MouseLeftButtonDown += (s,e)=>Window.DragMove();
            InitializeUpdates();
            Navigate("Form");
            if(Tools.Ready) Label("UpdateStatus").Text="Audio tools are installed.";
            RefreshList();
        }

        void Closing(object sender, CancelEventArgs e) {
            if(installing){ e.Cancel=true; return; }
            if(updating){ e.Cancel=true; Notice("Wait for the audio tools to finish updating before closing fileshrd."); return; }
            if(!processing) return;
            e.Cancel=true;
            if(closing) return;
            if(MessageBox.Show(Window,"Cancel pending downloads and close fileshrd?","fileshrd",
                MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes) {
                if(!processing) { e.Cancel=false; return; }
                closing=true;
                Window.IsEnabled=false;
                CancelAll();
            }
        }
        void BorderColor() { Find<Border>("LinkBorder").BorderBrush=Design.Brush(input.IsKeyboardFocusWithin?"#54F58B":"#383E3A"); }
        void Warn(string warning) {
            input.Focus();
            Label("Footer").Text="!   "+warning; Label("Footer").Foreground=Design.Brush(Warning);
            Find<Border>("LinkBorder").BorderBrush=Design.Brush(Warning);
        }
        void InputChanged() {
            Show("Placeholder",input.Text.Length==0);
            Label("Footer").Text=FooterText; Label("Footer").Foreground=Design.Brush("#ADB4B0");
            BorderColor();
            var ids=input.Text.Split('\n').Select(Links.Id).Where(id=>id!=null).Distinct().ToList();
            if (ids.Any(Links.IsSoundCloud)) Label("Footer").Text="SoundCloud tracks need the creator’s Download file option.";
            int n=ids.Count;
            Label("SaveText").Text=n>1?"Save "+n+" audio files":"Save audio";
        }
        void Append(string text) {
            if(String.IsNullOrWhiteSpace(text)){Warn("Copy a link first, then click Paste."); return;}
            string next=String.IsNullOrWhiteSpace(input.Text)?text.Trim():input.Text.TrimEnd()+Environment.NewLine+text.Trim();
            if(next.Length>input.MaxLength){Warn("Paste fewer links at a time."); return;}
            input.Text=next;
            input.CaretIndex=input.Text.Length;
            input.Focus();
            input.ScrollToEnd();
        }
        void Navigate(string name) {
            if(name=="Guide" && page!="Guide") last=page;
            page=name;
            foreach(string id in new[]{"Form","Library","Guide"}) Show(id,page==id);
            var tabs = new[]{ "Home", "Navigate", "Help" };
            var panels = new[]{ "Form", "Library", "Guide" };
            for (int index = 0; index < tabs.Length; index++) {
                bool active = page == panels[index];
                var tab = Btn(tabs[index]);
                tab.Background = Design.Brush(active ? "#132E1D" : "Transparent");
                tab.Foreground = Design.Brush(active ? "#54F58B" : "#B3BBB6");
            }
            if(page=="Form") input.Focus();
            RefreshList();
        }
        void RefreshList() {
            int pending=items.Count(i=>i.Pending);
            int manual=items.Count(i=>i.State==State.NeedsFile);
            int saved=items.Count(i=>i.State==State.Saved);
            int failed=items.Count(i=>i.State==State.Failed);
            int canceled=items.Count(i=>i.State==State.Cancelled);
            var parts=new List<string>();
            if(pending>0) parts.Add(pending+" pending");
            if(manual>0) parts.Add(manual+" awaiting file");
            if(saved>0) parts.Add(saved+" saved");
            if(failed>0) parts.Add(failed+" failed");
            if(canceled>0) parts.Add(canceled+" canceled");
            Label("Summary").Text=parts.Count==0?"This session":String.Join("   ·   ",parts);
            Label("Count").Text=items.Count.ToString();
            Show("Badge",items.Count>0);
            Show("Empty",items.Count==0);
            Btn("Clear").Content=manual>0?"Clear inactive":"Clear finished";
            Show("Clear",items.Count>pending);
            Show("CancelAll",pending>0);
            Btn("Update").Content=Tools.Ready?"Update yt-dlp":"Set up audio tools";
            Btn("Update").IsEnabled=pending==0 && !updating;
            Btn("Update").ToolTip=pending>0?"Available when downloads finish":null;
            Btn("Save").IsEnabled=!updating;
            RefreshUpdates();
        }
        void Submit() {
            if (updating || closing || installing) return;
            List<string> ids;
            try {ids=Links.Parse(input.Text);}
            catch(FormatException ex){ Warn(ex.Message); return; }
            var add=ids.Where(id=>!items.Any(i=>(i.Pending || i.State==State.NeedsFile) && i.Track.Id==id && i.Track.Format==format && i.Folder==folder)).ToList();
            if(add.Count==0) {Warn("These links are already in Downloads.");return;}
            if (!ConfirmSetup()) return;
            foreach(string id in add) Add(new Track(id,format),folder);
            input.Clear(); Remember();
            Navigate("Library");
            Find<ScrollViewer>("QueueScroll").ScrollToEnd();
            ProcessQueue();
        }

        void Add(Track t, string destination) {
            var item=new Entry { Track=t, Folder=destination, State=State.Waiting };
            items.Add(item);
            var grid=new Grid();
            item.Row=new Border { Background=Design.Brush("#191C1A"),BorderBrush=Design.Brush("#363C38"),
                BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(11),Padding=new Thickness(16,14,14,14),
                Margin=new Thickness(0,0,4,10),Child=grid };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            var symbol=new System.Windows.Shapes.Path { Data=Geometry.Parse("M1 9 V15 M6 4 V20 M11 0 V24 M16 7 V17 M21 4 V20 M26 10 V14"),
                Stroke=Design.Brush(Success),StrokeThickness=2.3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
                VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left };
            grid.Children.Add(symbol);
            var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
            Grid.SetColumn(stack,1); grid.Children.Add(stack);
            item.Title=new TextBlock {FontSize=15,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
            item.Text=new TextBlock {Margin=new Thickness(0,4,0,0),FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis};
            item.Bar=new ProgressBar { Height=4,Minimum=0,Maximum=100,Margin=new Thickness(0,10,0,0),
                Foreground=Design.Brush(Success),Background=Design.Brush("#2B332F"),BorderThickness=new Thickness(0) };
            stack.Children.Add(item.Title); stack.Children.Add(item.Text); stack.Children.Add(item.Bar);
            var controls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(controls,2); grid.Children.Add(controls);
            item.Other=new Button { Style=(Style)Window.FindResource("Plain"),Margin=new Thickness(0,0,6,0) };
            item.Action=new Button();
            item.Other.Click += (s,e)=>{
                if(item.State==State.Saved) OpenFile(item,true);
                else if(item.State==State.NeedsFile) OpenTrack(item);
                else if(item.State==State.Failed) Notice(item.Error);
            };
            item.Action.Click += (s,e)=>{
                if(item.Pending) Cancel(item);
                else if(item.State==State.Saved) OpenFile(item,false);
                else if(!updating && !closing && !installing) {
                    if(!ConfirmSetup()) return;
                    if(item.State==State.NeedsFile || item.Track.LocalSource!=null) {
                        if (item.State==State.Failed) item.Folder=folder;
                        ChooseSource(item); return;
                    }
                    item.Track=new Track(item.Track.Id,item.Track.Format);
                    item.State=State.Waiting; item.Error=null; item.Folder=folder;
                    Paint(item,"Queued",-1); RefreshList(); ProcessQueue();
                } else if (updating) Notice("Try again when the update check finishes.");
            };
            controls.Children.Add(item.Other); controls.Children.Add(item.Action);
            Find<StackPanel>("Queue").Children.Add(item.Row);
            Paint(item,"Queued",-1);
        }

        void Paint(Entry i,string status,double pct) {
            bool done=i.State==State.Saved, bad=i.State==State.Failed, active=i.State==State.Active;
            i.Title.Text=i.Track.Title;
            i.Title.ToolTip=done?i.Track.FileName:i.Track.Title;
            bool manual=i.State==State.NeedsFile;
            bool choose=manual || (!done && !i.Pending && i.Track.LocalSource!=null);
            i.Text.Text=(done?"":i.Track.Format+"   ·   ")+status;
            i.Text.TextWrapping=manual?TextWrapping.Wrap:TextWrapping.NoWrap;
            i.Text.Foreground=Design.Brush(bad?Warning:done?Success:Muted);
            i.Text.ToolTip=i.Text.Text;
            i.Bar.Visibility=active?Visibility.Visible:Visibility.Collapsed;
            i.Bar.IsIndeterminate=active && pct<0;
            i.Bar.Value=Math.Min(100,Math.Max(0,pct));
            i.Action.Content=done?"Open":i.Pending?"Cancel":choose?"Choose file":"Retry";
            i.Action.ToolTip=done?"Open with your default player":i.Pending?"Cancel this link":
                choose?"Select the audio you downloaded from SoundCloud":"Retry using the current save folder";
            i.Other.Visibility=done||bad||manual?Visibility.Visible:Visibility.Collapsed;
            i.Other.Content=done?"Show in folder":manual?"Open track":"Details";
            i.Other.ToolTip=manual?"Open this track on SoundCloud in your browser":null;
        }
        void Cancel(Entry item) {
            if(item.State==State.Waiting) {
                item.State=State.Cancelled;
                Paint(item,"Canceled",0);
            } else if(item.State==State.Active && item.Stop!=null) {
                item.Stop.Cancel();
                Paint(item,"Canceling…",-1);
            }
            RefreshList();
        }
        void CancelAll() {
            foreach(var entry in items.Where(i=>i.Pending).ToList()) Cancel(entry);
        }
        static string Friendly(Exception ex, Track track) {
            string s=ex.Message.ToLowerInvariant();
            if(ex is UnauthorizedAccessException || s.Contains("access is denied")) return "Choose a writable save folder.";
            if(ex is PathTooLongException) return "Choose a shorter save folder path.";
            if(ex is FormatException) return ex.Message;
            if(track.IsSoundCloud) {
                if(s.Contains("timed out") || s.Contains("connection")) return "Check your connection and retry.";
                if(s.Contains("429")) return "SoundCloud is busy. Try again later.";
                if(track.LocalSource!=null && ex is InvalidOperationException) return "Check the audio file. See Details.";
                return "Couldn’t save this track. See Details.";
            }
            if(s.Contains("private video")) return "This video is private.";
            if(s.Contains("sign in")||s.Contains("age-restricted")) return "YouTube requires sign-in for this request.";
            if(s.Contains("unavailable")||s.Contains("not available")) return "Video or audio is unavailable.";
            if(s.Contains("403")||s.Contains("429")) return "YouTube declined the request. Try again later.";
            if(s.Contains("timed out")||s.Contains("network")||s.Contains("connection")) return "Check your connection and retry.";
            if(s.Contains("disk")||s.Contains("space")) return "Check the free space on your drive.";
            if(ex is InvalidDataException || s.Contains("live or upcoming")) return ex.Message;
            return "Couldn’t save audio. See Details.";
        }

        async void ProcessQueue() {
            if(processing || updating) return;
            processing=true;
            try {
                while(!closing) {
                    Entry item=items.FirstOrDefault(i=>i.State==State.Waiting);
                    if(item==null) break;
                    item.State=State.Active;
                    using(var stop=new CancellationTokenSource()) {
                        item.Stop=stop;
                        Paint(item,Tools.Ready?"Preparing audio…":"Preparing audio tools for first use…",-1);
                        RefreshList();
                        item.Row.BringIntoView();
                        try {
                            var token=stop.Token;
                            await Task.Run(()=>{
                                Tools.Prepare(token, stage => Window.Dispatcher.BeginInvoke(new Action(()=>{
                                    if(item.State==State.Active && !token.IsCancellationRequested) Paint(item,stage,-1);
                                })));
                                var engine = new Audio(Tools.Bin,token,(s,p)=>{
                                    Window.Dispatcher.BeginInvoke(new Action(()=>{
                                        if (item.State==State.Active && item.Stop==stop && !stop.IsCancellationRequested) Paint(item,s,p);
                                    }));
                                });
                                engine.Save(item.Track,item.Folder);
                            });
                            item.State=State.Saved;
                            var track=item.Track;
                            var duration=TimeSpan.FromSeconds(Math.Round(track.Duration));
                            var details=Path.GetExtension(track.FileName).TrimStart('.').ToUpperInvariant();
                            if(track.Format==Format.MP3) details+=" 320 kbps";
                            if(track.Format==Format.FLAC || track.Format==Format.WAV) details+=" 24-bit";
                            string size=track.Bytes>=1048576?(track.Bytes/1048576.0).ToString("0.0")+" MB":Math.Ceiling(track.Bytes/1024.0)+" KB";
                            if(duration.TotalSeconds>0) details+="   ·   "+duration.ToString(duration.TotalHours>=1?@"h\:mm\:ss":@"m\:ss");
                            Paint(item,"Saved   ·   "+details+"   ·   "+size,100);
                        } catch(SoundCloudFileRequired) {
                            item.State=State.NeedsFile;
                            Paint(item,"Open the track, sign in and select Download file if available. Then choose the saved file here.",0);
                        } catch(OperationCanceledException) {
                            item.State=State.Cancelled; Paint(item,"Canceled",0);
                        } catch(Exception ex) {
                            item.State=State.Failed;
                            string detail=ex.Message.Trim();
                            if(detail.Length>1300) detail="…"+detail.Substring(detail.Length-1300);
                            string help=item.Track.IsSoundCloud ?
                                (item.Track.LocalSource!=null ? "Choose a readable audio file from SoundCloud and check the save folder."
                                    : "Use a public SoundCloud track with downloads enabled. For a share link, try the full track URL.") :
                                "Check that this video plays without signing in. For repeated errors, try About → Update yt-dlp.";
                            item.Error=detail+"\n\n"+help;
                            Paint(item,Friendly(ex,item.Track),0);
                        } finally { item.Stop=null; }
                    }
                    RefreshList();
                }
            } finally {
                processing=false;
                if(closing) Window.Close();
            }
        }

        internal bool SetupAccepted;
        bool ConfirmSetup() {
            if (Tools.Ready || SetupAccepted) return true;
            SetupAccepted = MessageBox.Show(Window,
                "Set up yt-dlp, Deno and FFmpeg?\n\nfileshrd can reuse verified tools from earlier versions. It downloads missing tools from GitHub (up to 100 MB) and checks them before installing them under your Windows profile.",
                "Set up fileshrd", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
            return SetupAccepted;
        }
        async void Update() {
            if(processing || updating || !ConfirmSetup()) return;
            updating=true;
            RefreshList();
            var status=Label("UpdateStatus");
            try {
                if(Tools.Ready) {
                    status.Text="Checking the official yt-dlp release…";
                    status.Text=await Task.Run(()=>Tools.Update());
                } else {
                    await Task.Run(()=>Tools.Prepare(CancellationToken.None,
                        message => Window.Dispatcher.BeginInvoke(new Action(()=>status.Text=message))));
                    status.Text="Audio tools are ready.";
                }
            } catch(Exception ex) {
                status.Text="Couldn’t finish. Check your connection and try again.";
                Notice(ex.Message);
            } finally { updating=false; RefreshList(); }
        }
        static string Resource(string name) {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using(var text=new StreamReader(stream)) return text.ReadToEnd();
        }
        void Notices() {
            var box=new TextBox { IsReadOnly=true, Background=Design.Brush("#101211"), Foreground=Design.Brush("#F4F6F5"),
                TextWrapping=TextWrapping.Wrap, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Padding=new Thickness(22), FontSize=14, BorderThickness=new Thickness(0),
                Text=Resource("LICENSE")+"\r\n\r\n"+Resource("CREDITS.txt") };
            var credits=new Window { Title="License & credits", Owner=Window, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(SystemParameters.WorkArea.Width-20,620), Height=Math.Min(550,SystemParameters.WorkArea.Height-20), Content=box };
            credits.ShowDialog();
        }
    }
}
