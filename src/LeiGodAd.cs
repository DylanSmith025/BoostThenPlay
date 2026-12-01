using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameBoost.Visual {
    internal static class LeiGodAd {
        const int Bright=145;
        static readonly Lazy<Tuple<Size,byte[]>> CloseIcon=new Lazy<Tuple<Size,byte[]>>(()=> {
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("ad-close.png"))
            using(var image=new Bitmap(stream))return Tuple.Create(image.Size,BrightPixels(image));
        });

        static byte[] BrightPixels(Bitmap image) {
            var bounds=new Rectangle(Point.Empty,image.Size);
            var pixels=new byte[image.Width*image.Height];
            var data=image.LockBits(bounds,ImageLockMode.ReadOnly,PixelFormat.Format24bppRgb);
            try {
                var row=new byte[image.Width*3];
                for(int y=0;y<image.Height;y++) {
                    Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),row,0,row.Length);
                    for(int x=0;x<image.Width;x++) {
                        int offset=x*3;
                        if(row[offset]>=Bright && row[offset+1]>=Bright && row[offset+2]>=Bright)
                            pixels[y*image.Width+x]=1;
                    }
                }
            } finally { image.UnlockBits(data); }
            return pixels;
        }

        static Rectangle Outline(byte[] pixels,int width,int height,int start,Queue<int> pending) {
            int left=width,top=height,right=0,bottom=0;
            pixels[start]=2;
            pending.Enqueue(start);
            while(pending.Count>0) {
                int index=pending.Dequeue(),x=index%width,y=index/width;
                left=Math.Min(left,x);right=Math.Max(right,x);
                top=Math.Min(top,y);bottom=Math.Max(bottom,y);
                for(int ny=Math.Max(0,y-1);ny<=Math.Min(height-1,y+1);ny++)
                    for(int nx=Math.Max(0,x-1);nx<=Math.Min(width-1,x+1);nx++) {
                        int next=ny*width+nx;
                        if(pixels[next]!=1)continue;
                        pixels[next]=2;
                        pending.Enqueue(next);
                    }
            }
            return Rectangle.FromLTRB(left,top,right+1,bottom+1);
        }

        static bool Matches(byte[] pixels,int width,Rectangle bounds) {
            var icon=CloseIcon.Value.Item1;
            var template=CloseIcon.Value.Item2;
            int ringExpected=0,ringActual=0,ringOverlap=0,crossExpected=0,crossActual=0,crossOverlap=0;
            for(int y=0;y<icon.Height;y++)for(int x=0;x<icon.Width;x++) {
                int px=bounds.X+(int)((x+.5)*bounds.Width/icon.Width);
                int py=bounds.Y+(int)((y+.5)*bounds.Height/icon.Height);
                bool expected=template[y*icon.Width+x]!=0,actual=pixels[py*width+px]!=0;
                // Score the cross independently so the ring cannot make a circled plus pass.
                bool interior=x>=8 && y>=8 && x<icon.Width-8 && y<icon.Height-8;
                if(interior) {
                    if(expected)crossExpected++;
                    if(actual)crossActual++;
                    if(expected && actual)crossOverlap++;
                } else {
                    if(expected)ringExpected++;
                    if(actual)ringActual++;
                    if(expected && actual)ringOverlap++;
                }
            }
            return ringOverlap*2>=.64*(ringExpected+ringActual) &&
                crossOverlap*2>=.68*(crossExpected+crossActual);
        }

        internal static Rectangle FindClose(Bitmap image) {
            var pixels=BrightPixels(image);
            int width=image.Width,height=image.Height;
            var pending=new Queue<int>();
            var match=Rectangle.Empty;
            for(int index=0;index<pixels.Length;index++) {
                if(pixels[index]!=1)continue;
                var candidate=Outline(pixels,width,height,index,pending);
                if(candidate.Top<48 || candidate.Width<22 || candidate.Width>110 ||
                    candidate.Height<22 || candidate.Height>110 ||
                    Math.Abs(candidate.Width-candidate.Height)>candidate.Width*.12)continue;
                if(!Matches(pixels,width,candidate))continue;
                if(!match.IsEmpty)return Rectangle.Empty;
                match=candidate;
            }
            return match;
        }

        internal static bool TryClose(IntPtr window,CancellationToken cancellation,Action beforeClick=null) {
            cancellation.ThrowIfCancellationRequested();
            try {
                Point origin;
                Rectangle target;
                using(var first=Desktop.Capture(window,out origin,fullWindow:true))target=FindClose(first);
                if(target.IsEmpty)return false;
                if(cancellation.WaitHandle.WaitOne(120))cancellation.ThrowIfCancellationRequested();
                Point currentOrigin;
                Rectangle current;
                using(var frame=Desktop.Capture(window,out currentOrigin,fullWindow:true))current=FindClose(frame);
                if(currentOrigin!=origin || current!=target)return false;
                cancellation.ThrowIfCancellationRequested();
                if(beforeClick!=null)beforeClick();
                Desktop.Click(window,origin,target);
                return true;
            } catch(InvalidOperationException) { return false; }
            catch(ExternalException) { return false; }
        }
    }
}
