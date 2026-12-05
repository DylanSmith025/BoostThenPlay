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
                crossOverlap*2>=.65*(crossExpected+crossActual);
        }

        internal static Rectangle FindClose(Bitmap image,int dpi) {
            int safeTop=(int)Math.Ceiling(48*dpi/96.0);
            int maxSize=(int)Math.Ceiling(110*Math.Max(1,dpi/96.0));
            var pixels=BrightPixels(image);
            int width=image.Width,height=image.Height;
            var pending=new Queue<int>();
            var match=Rectangle.Empty;
            for(int index=0;index<pixels.Length;index++) {
                if(pixels[index]!=1)continue;
                var candidate=Outline(pixels,width,height,index,pending);
                if(candidate.Top<safeTop || candidate.Width<22 || candidate.Width>maxSize ||
                    candidate.Height<22 || candidate.Height>maxSize ||
                    Math.Abs(candidate.Width-candidate.Height)>candidate.Width*.12)continue;
                if(!Matches(pixels,width,candidate))continue;
                if(!match.IsEmpty)return Rectangle.Empty;
                match=candidate;
            }
            return match.IsEmpty?FindPosterClose(image,safeTop):match;
        }

        static Rectangle FindMaskedPoster(Bitmap image) {
            int stride=Math.Max(2,Math.Min(image.Width,image.Height)/160);
            var columns=new int[image.Width];
            var rows=new int[image.Height];
            int visible=0;
            for(int y=stride*2;y<image.Height-stride*2;y+=stride) {
                for(int x=stride*2;x<image.Width-stride*2;x+=stride) {
                    var color=image.GetPixel(x,y);
                    if(Math.Max(color.R,Math.Max(color.G,color.B))<110)continue;
                    columns[x]++;rows[y]++;visible++;
                }
            }
            // A dimmed page leaves one broad area of bright pixels in the center.
            int columnThreshold=Math.Max(1,image.Height/(8*stride));
            int rowThreshold=Math.Max(1,image.Width/(10*stride));
            int left=Array.FindIndex(columns,count=>count>=columnThreshold);
            int right=Array.FindLastIndex(columns,count=>count>=columnThreshold);
            int top=Array.FindIndex(rows,count=>count>=rowThreshold);
            int bottom=Array.FindLastIndex(rows,count=>count>=rowThreshold);
            if(left<0 || top<0)return Rectangle.Empty;
            var poster=Rectangle.FromLTRB(left,top,right+stride,bottom+stride);
            if(poster.Width<image.Width*.35 || poster.Width>image.Width*.8 ||
                poster.Height<image.Height*.28 || poster.Height>image.Height*.8 ||
                Math.Abs(poster.Left+poster.Right-image.Width)>image.Width*.16 ||
                Math.Abs(poster.Top+poster.Bottom-image.Height)>image.Height*.16)return Rectangle.Empty;

            int outside=0;
            for(int x=0;x<columns.Length;x++)if(x<poster.Left || x>=poster.Right)outside+=columns[x];
            for(int y=0;y<rows.Length;y++)if(y<poster.Top || y>=poster.Bottom)outside+=rows[y];
            return outside<=visible*.15?poster:Rectangle.Empty;
        }

        static int Lightness(Bitmap image,int x,int y) {
            var color=image.GetPixel(x,y);
            return Math.Min(color.R,Math.Min(color.G,color.B));
        }

        static bool PosterCross(Bitmap image,int x,int y,int arm) {
            if(Lightness(image,x,y)<Bright)return false;
            int inner=arm*3/4;
            foreach(int dx in new[]{-1,1})foreach(int dy in new[]{-1,1}) {
                if(Lightness(image,x+dx*inner,y+dy*inner)<Bright ||
                    Lightness(image,x+dx*arm,y+dy*arm)<Bright)return false;
            }
            if(Lightness(image,x-arm,y)>=Bright || Lightness(image,x+arm,y)>=Bright ||
                Lightness(image,x,y-arm)>=Bright || Lightness(image,x,y+arm)>=Bright)return false;

            // The gaps continue into a dark disk, with a brighter rim just outside it.
            int disk=arm*2,rim=arm*3;
            if(Lightness(image,x-disk,y)>=Bright || Lightness(image,x+disk,y)>=Bright ||
                Lightness(image,x,y-disk)>=Bright || Lightness(image,x,y+disk)>=Bright)return false;
            int brightRim=0;
            foreach(var direction in new[]{new Point(-1,0),new Point(1,0),new Point(0,-1),new Point(0,1)}) {
                for(int offset=-1;offset<=1;offset++) {
                    int distance=rim+offset;
                    if(Lightness(image,x+direction.X*distance,y+direction.Y*distance)<Bright)continue;
                    brightRim++;
                    break;
                }
            }
            return brightRim>=3;
        }

        static Rectangle FindPosterClose(Bitmap image,int safeTop) {
            var poster=FindMaskedPoster(image);
            if(poster.IsEmpty)return Rectangle.Empty;
            int arm=Math.Max(3,(int)Math.Round(poster.Width/128.0));
            int radius=arm*3;
            var search=Rectangle.FromLTRB(
                Math.Max(radius+1,poster.Right-poster.Width/12),
                Math.Max(safeTop+radius,poster.Top+poster.Height/35),
                Math.Min(image.Width-radius-1,poster.Right-poster.Width/48),
                Math.Min(image.Height-radius-1,poster.Top+poster.Height/9));
            int count=0,sumX=0,sumY=0;
            var cluster=Rectangle.Empty;
            for(int y=search.Top;y<search.Bottom;y++)for(int x=search.Left;x<search.Right;x++) {
                if(!PosterCross(image,x,y,arm))continue;
                var point=new Rectangle(x,y,1,1);
                cluster=count==0?point:Rectangle.Union(cluster,point);
                if(cluster.Width>arm || cluster.Height>arm)return Rectangle.Empty;
                count++;sumX+=x;sumY+=y;
            }
            if(count==0)return Rectangle.Empty;
            int centerX=sumX/count,centerY=sumY/count;
            return new Rectangle(centerX-radius,centerY-radius,2*radius+1,2*radius+1);
        }


        internal static bool TryClose(IntPtr window,CancellationToken cancellation,Action beforeClick=null) {
            cancellation.ThrowIfCancellationRequested();
            IntPtr previousDpi=Desktop.UsePerMonitorCoordinates();
            try {
                int dpi=Desktop.WindowDpi(window);
                Point origin;
                Rectangle target;
                using(var first=Desktop.Capture(window,out origin,fullWindow:true))target=FindClose(first,dpi);
                if(target.IsEmpty)return false;
                if(cancellation.WaitHandle.WaitOne(120))cancellation.ThrowIfCancellationRequested();
                Point currentOrigin;
                Rectangle current;
                using(var frame=Desktop.Capture(window,out currentOrigin,fullWindow:true))current=FindClose(frame,Desktop.WindowDpi(window));
                if(currentOrigin!=origin || current!=target)return false;
                cancellation.ThrowIfCancellationRequested();
                if(beforeClick!=null)beforeClick();
                Desktop.Click(window,origin,target);
                return true;
            } catch(InvalidOperationException) { return false; }
            catch(ExternalException) { return false; }
            finally { Desktop.RestoreDpiContext(previousDpi); }
        }
    }
}
