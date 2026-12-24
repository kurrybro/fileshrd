using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Fileshrd {
    class InterfaceTests {
        static View view;
        static Window win;
        static void Press(string id) { ((Button)win.FindName(id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        static void Snapshot(string name,double scale) {
            var target = (Border)win.FindName("Frame");
            target.LayoutTransform=new ScaleTransform(scale,scale);
            win.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(940*scale),(int)Math.Ceiling(674*scale),96,96,PixelFormats.Pbgra32);
            var draw=new DrawingVisual();
            using(var c=draw.RenderOpen()) {
                c.PushTransform(new ScaleTransform(scale,scale));
                c.DrawRectangle(new VisualBrush(target), null, new Rect(0,0,940,674));
            }
            bmp.Render(draw);
            var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
            using(var f=File.Create(name+".png")) png.Save(f);
            Console.WriteLine("Rendered "+name);
        }
        [STAThread]
        static int Main(string[] args) {
            Tools.Home=Path.GetFullPath("sandbox-"+Guid.NewGuid().ToString("N").Substring(0,8));
            var app = new Application();
            try {
                view = new View(); win=view.Window;
                view.SetupAccepted=true;
                ((TextBlock)win.FindName("Destination")).Text=@"Music\fileshrd";
                win.WindowStartupLocation=WindowStartupLocation.Manual;
                win.ShowInTaskbar=false; win.ShowActivated=false;
                win.Left=-13000; win.Top=-13000; win.Opacity=0;
                win.ContentRendered += Start;
                return app.Run(win);
            } catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }

        static async void Start(object s,EventArgs e) {
            win.ContentRendered-=Start;
            try {
                Snapshot("form",1); Snapshot("small",.82); Snapshot("scaled",1.5);
                Snapshot("form",1);
                if (!((RadioButton)win.FindName("Original")).IsChecked.GetValueOrDefault())
                    throw new Exception("Unexpected default format");
                Press("Help"); Snapshot("help",1);
                var version = Release.Current;
                var newer = new Version(version.Major,version.Minor,version.Build+1,0);
                view.Offer(new Release(newer, new String('0',64),1024));
                Snapshot("update",1);
                Press("Later");
                if (((FrameworkElement)win.FindName("UpgradeCard")).Visibility != Visibility.Collapsed)
                    throw new Exception("Update prompt was not postponed.");
                view.Offer(null);
                Press("Home"); Press("Navigate"); Snapshot("empty",1);
                Press("New");
                var url=(TextBox)win.FindName("LinksBox");
                url.Text="https://www.youtube.com/watch?v=DTi8wZ1a1TA\nhttps://youtu.be/DTi8wZ1a1TA?si=test\nhttps://example.com/12345678901";
                Press("Save"); Snapshot("invalid",1);
                if(view.Entries.Any()) throw new Exception("Invalid entry should prevent submitting.");
                if(Environment.GetCommandLineArgs().Length>1){
                    Tools.Home=Path.GetFullPath(Environment.GetCommandLineArgs()[1]);
                    var destination=Directory.CreateDirectory(Path.Combine(Tools.Home,"music-"+Guid.NewGuid().ToString("N"))).FullName;
                    typeof(View).GetMethod("SetFolder",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(view,new object[]{destination});
                    url.Text="https://www.youtube.com/watch?v=DTi8wZ1a1TA\nhttps://youtu.be/DTi8wZ1a1TA?si=test";
                    Press("Save");
                    if(view.Entries.Count()!=1) throw new Exception("Queue count");
                    Snapshot("running",1);
                    Press("New"); ((RadioButton)win.FindName("MP3")).IsChecked=true;
                    url.Text="https://youtu.be/DTi8wZ1a1TA"; Press("Save");
                    DateTime limit=DateTime.Now.AddMinutes(3);
                    while(view.Entries.Any(i=>i.Pending) && DateTime.Now<limit) await Task.Delay(200);
                    Snapshot("saved",1);
                    foreach(var item in view.Entries) {
                        Console.WriteLine(item.State+" "+item.Track.FileName+" "+item.Error);
                        if(item.State!=State.Saved || !File.Exists(item.Track.FileName)) throw new Exception("Save failed");
                    }
                    Press("Clear");
                    if(Directory.GetFiles(destination).Length!=2 || view.Entries.Any()) throw new Exception("Clear failed");
                    Press("New");
                    url.Text="https://youtu.be/DTi8wZ1a1TA"; Press("Save");
                    await Task.Delay(350); Press("CancelAll");
                    while(view.Entries.Any(i=>i.Pending) && DateTime.Now<limit) await Task.Delay(100);
                    if(view.Entries.First().State!=State.Cancelled || Directory.GetFiles(destination).Length!=2)throw new Exception("Cancel failed");
                    Console.WriteLine("Clear and cancel passed");
                }
                Application.Current.Shutdown(0);
            } catch(Exception ex) {Console.Error.WriteLine(ex); Application.Current.Shutdown(1);}
        }
    }
}
