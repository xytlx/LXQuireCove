using System;
using System.Windows;
using System.Windows.Media;

namespace Quire
{
    // A small engraved landscape drawn in device-independent units.
    internal static class Art
    {
        static Brush Paint(string hex) {
            var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            b.Freeze();
            return b;
        }

        public static DrawingImage Cove() {
            var drawing = new DrawingGroup();
            var forest = Paint("#174A40");
            var leaf = Paint("#3B7160");
            var blue = Paint("#A7BEB0");
            var rust = Paint("#3F6DC7");
            var brass = Paint("#8BA9E3");
            var cream = Paint("#BEF4F9");
            var paper = Paint("#F6F8FC");
            var ink = new Pen(forest, 1.4);
            var gilt = new Pen(cream, 1.25);
            using (var dc = drawing.Open()) {
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,440,204));
                dc.PushClip(Geometry.Parse("M96,177 A123,123 0 1 1 340,177 Z"));
                dc.DrawRectangle(Paint("#D0EFF1"),null,new Rect(76,0,280,188));
                dc.DrawEllipse(Paint("#789CE2"),null,new Point(249,75),35,35);
                for (int i = 0; i < 12; i++)
                    dc.DrawLine(new Pen(cream,.9), new Point(204,73+i*3),new Point(294,73+i*3));
                dc.DrawGeometry(blue,null,Geometry.Parse("M64,75 L128,62 164,81 180,77 231,108 279,86 291,89 341,50 377,84 V170 H64 Z"));
                dc.DrawGeometry(leaf,null,Geometry.Parse("M75,85 L127,77 148,92 169,88 206,110 244,122 283,98 302,100 357,73 V160 H75 Z"));
                dc.DrawRectangle(cream,null,new Rect(87,122,270,66));
                dc.DrawGeometry(forest,null,Geometry.Parse("M76,89 L113,93 145,113 173,115 222,133 H73 Z M264,127 L296,113 335,108 363,80 V130 H264 Z"));
                for (int i = 0; i < 11; ++i) {
                    double a = 199 + 9*Math.Sin(i);
                    double b = 275 + 11*Math.Cos(i*.8);
                    dc.DrawLine(new Pen(i%3==1?brass:leaf,1.2),new Point(a,i*4+134),new Point(b,i*4+134));
                }
                dc.DrawGeometry(null,ink,Geometry.Parse("M153,50 Q161,49 164,55 Q168,49 176,47 M174,38 Q180,38 183,42 Q186,38 191,38 M274,47 Q279,47 282,51 Q285,46 291,46"));
                dc.Pop();
                dc.DrawGeometry(null,new Pen(brass,1),Geometry.Parse("M91,128 A128,128 0 0 1 347,128"));
                for (int i=0;i<5;++i) {
                    double y=180+i*4;
                    dc.DrawLine(new Pen(i%2==0?forest:brass,i==0?2:1),new Point(19+i*18,y),new Point(420-i*19,y));
                }
                int[] x={49,85,108,142,185,314,344,370};
                int[] height={94,123,111,139,108,114,139,101};
                int[] width={32,20,30,29,22,27,23,30};
                Brush[] cloth={rust,forest,brass,forest,leaf,rust,forest,leaf};
                for (int i=0;i<x.Length;i++) {
                    double w=width[i], h=height[i];
                    dc.PushTransform(new TranslateTransform(x[i],178));
                    if(i==4 || i==5) dc.PushTransform(new RotateTransform(i==4?-6:-12,0,0));
                    dc.DrawRoundedRectangle(cloth[i],new Pen(paper,1),new Rect(0,-h,w,h),3,3);
                    dc.DrawRectangle(Paint("#22000000"),null,new Rect(2,3-h,3,h-6));
                    foreach(double y in new[]{8-h,12-h,-12,-8})
                        dc.DrawLine(gilt,new Point(3,y),new Point(w-3,y));
                    if (i%2==1) {
                        dc.DrawRectangle(null,gilt,new Rect(5,19-h,w-10,29));
                        for(int k=0;k<4;k++) dc.DrawLine(gilt,new Point(8,26-h+k*4),new Point(w-8,26-h+k*4));
                    }
                    else {
                        dc.DrawEllipse(null,gilt,new Point(w/2,33-h),w/4,10);
                        dc.DrawLine(gilt,new Point(w/2,19-h),new Point(w/2,47-h));
                    }
                    dc.DrawGeometry(cream,null,new LineGeometry(new Point(0,0),new Point(w,0)));
                    for(int k=-1;k<=1;k++) dc.DrawEllipse(cream,null,new Point(w/2+k*4,-24),1.15,1.15);
                    if(i==4 || i==5) dc.Pop();
                    dc.Pop();
                }
                for (int i=0;i<2;i++) {
                    int a=210+i*8,y=162-i*18;
                    dc.DrawRoundedRectangle(i==0?rust:forest,null,new Rect(a,y,104-i*11,17),4,4);
                    dc.DrawRectangle(cream,null,new Rect(a+6,y+3,97-i*11,11));
                    dc.DrawLine(new Pen(brass,1),new Point(a+9,y+8),new Point(a+94-i*11,y+8));
                }
            }
            drawing.Freeze();
            return new DrawingImage(drawing);
        }
    }
}
