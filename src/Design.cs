using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;

namespace Fileshrd {
    static class Design {
        public static SolidColorBrush Brush(string value) {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
        static void Star(DrawingContext dc, int x, int y, double radius, string color) {
            var path = Geometry.Parse("M0 -1 Q0 0 0.82 0 Q0 0 0 1 Q0 0 -0.82 0 Q0 0 0 -1Z");
            dc.PushTransform(new TranslateTransform(x,y));
            dc.PushTransform(new ScaleTransform(radius,radius));
            dc.DrawGeometry(Brush(color),null,path);
            dc.Pop(); dc.Pop();
        }
        public static void Draw(Canvas canvas) {
            var art = new DrawingGroup();
            using (var dc = art.Open()) {
                dc.PushClip(new RectangleGeometry(new Rect(0,0,207,340)));
                dc.DrawRectangle(Brush("#080A09"),null,new Rect(0,0,207,340));
                Star(dc,32,58,10,"#8B9B90");
                Star(dc,57,41,5,"#54F58B");
                Star(dc,158,95,19,"#55D984");
                Star(dc,184,63,6,"#5A7461");
                dc.Pop();
            }
            art.Freeze();
            canvas.Children.Add(new Image { Source=new DrawingImage(art), Width=207,Height=340, Stretch=Stretch.Fill });
        }
    }
}
