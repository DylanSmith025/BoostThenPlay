using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameBoost.Visual {
    public sealed class ForegroundUnavailableException : InvalidOperationException {
        public ForegroundUnavailableException(string message):base(message) {}
    }
    public sealed class Match {
        public Rectangle Bounds; public double Score; public bool Paused;
    }
    public static class Recognition {
        static bool Background(Color c,bool paused) {
            return paused?c.R>165 && c.G>165 && c.B>165 && Math.Abs(c.R-c.G)<28 && Math.Abs(c.G-c.B)<28
                :c.R>140 && c.R>c.G*1.7 && c.G<110 && c.B<130;
        }
        public static List<Rectangle> Regions(Bitmap image,bool paused) {
            int w=image.Width,h=image.Height;var mask=new bool[w*h];var seen=new bool[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)mask[y*w+x]=Background(image.GetPixel(x,y),paused);
            var result=new List<Rectangle>();var queue=new Queue<int>();
            for(int i=0;i<mask.Length;i++) {
                if(!mask[i]||seen[i])continue;seen[i]=true;queue.Enqueue(i);int minX=w,minY=h,maxX=0,maxY=0,area=0;
                while(queue.Count>0){int p=queue.Dequeue(),x=p%w,y=p/w;area++;minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
                    foreach(int n in new[]{x>0?p-1:-1,x<w-1?p+1:-1,y>0?p-w:-1,y<h-1?p+w:-1})if(n>=0&&mask[n]&&!seen[n]){seen[n]=true;queue.Enqueue(n);}}
                int rw=maxX-minX+1,rh=maxY-minY+1;
                if(area>200&&rw>=45&&rh>=17&&rh<=100&&rw/(double)rh>1.8&&rw/(double)rh<4.1&&area/(double)(rw*rh)>.55)result.Add(new Rectangle(minX,minY,rw,rh));
            }
            return result;
        }
        static bool[] Glyphs(Bitmap image,Rectangle bounds,bool paused) {
            const int w=96,h=36;var mask=new bool[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                int px=bounds.X+Math.Min(bounds.Width-1,(int)((x+.5)*bounds.Width/w)),py=bounds.Y+Math.Min(bounds.Height-1,(int)((y+.5)*bounds.Height/h));
                var c=image.GetPixel(px,py);
                mask[y*w+x]=paused?c.R<125&&c.G<125&&c.B<125:c.R>175&&c.G>145&&c.B>145;
            }
            return mask;
        }
        static double Coverage(bool[] source,bool[] target) {
            int total=0,found=0;
            for(int y=0;y<36;y++)for(int x=0;x<96;x++)if(source[y*96+x]){
                total++;bool yes=false;
                for(int dy=-1;dy<=1&&!yes;dy++)for(int dx=-1;dx<=1;dx++)if(x+dx>=0&&x+dx<96&&y+dy>=0&&y+dy<36&&target[(y+dy)*96+x+dx]){yes=true;break;}
                if(yes)found++;
            }
            return total<20?0:found/(double)total;
        }
        public static Match Find(Bitmap image,Bitmap template,bool paused) {
            var templateRegions=Regions(template,paused);if(templateRegions.Count!=1)throw new InvalidOperationException("按钮模板边界不明确。");
            var expected=Glyphs(template,templateRegions[0],paused);Match best=null;
            foreach(var bounds in Regions(image,paused)) {
                var actual=Glyphs(image,bounds,paused);double score=Math.Min(Coverage(actual,expected),Coverage(expected,actual));
                if(best==null||score>best.Score)best=new Match{Bounds=bounds,Score=score,Paused=paused};
            }
            return best!=null&&best.Score>=.86?best:null;
        }
    }
    public static class Desktop {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int index);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Point p);
        [StructLayout(LayoutKind.Sequential)]
        struct MouseInput {
            public int X,Y;
            public uint Data,Flags,Time;
            public UIntPtr ExtraInfo;
        }
        [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort Key,Scan;public uint Flags,Time;public UIntPtr ExtraInfo; }
        [StructLayout(LayoutKind.Explicit)] struct InputData {
            [FieldOffset(0)] public MouseInput Mouse;
            [FieldOffset(0)] public KeyboardInput Keyboard;
        }
        [StructLayout(LayoutKind.Sequential)] struct Input {
            public uint Type;
            public InputData Data;
        }
        const uint LeftDown=0x0002,LeftUp=0x0004,RootWindow=2;
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window,uint flag);
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        public static IntPtr Window() {
            IntPtr window=FindWindow();
            if(window==IntPtr.Zero)throw new InvalidOperationException("没有找到唯一的雷神主窗口。");
            return window;
        }
        internal static IntPtr FindWindow() {
            var windows=Process.GetProcessesByName("leigod").Select(p=>p.MainWindowHandle).Where(h=>h!=IntPtr.Zero).Distinct().ToArray();
            if(windows.Length>1)throw new InvalidOperationException("没有找到唯一的雷神主窗口。");
            return windows.SingleOrDefault();
        }
        internal static Rectangle WindowBounds(IntPtr window) {
            Rect bounds;
            if(!GetWindowRect(window,out bounds))throw new InvalidOperationException("无法读取雷神窗口位置。");
            return Rectangle.FromLTRB(bounds.Left,bounds.Top,bounds.Right,bounds.Bottom);
        }
        internal static bool IsTopMost(IntPtr window) { return (GetWindowLongW(window,-20)&8)!=0; }
        internal static bool SetTopMost(IntPtr window,bool topMost) {
            const uint noSize=1,noMove=2,noActivate=0x10,noOwnerOrder=0x200;
            return SetWindowPos(window,new IntPtr(topMost?-1:-2),0,0,0,0,noSize|noMove|noActivate|noOwnerOrder);
        }
        internal static bool ReturnFocus(IntPtr from,IntPtr to,string name,bool minimizeIfTopMost) {
            if(GetForegroundWindow()!=from||!Front(to,true,name))return false;
            const int minimizeWithoutActivation=7;
            if(minimizeIfTopMost&&IsTopMost(from))ShowWindowAsync(from,minimizeWithoutActivation);
            return true;
        }
        internal static bool SendToBackground(IntPtr window) {
            const int minimizeAndActivateNextWindow=6;
            return GetForegroundWindow()==window&&ShowWindowAsync(window,minimizeAndActivateNextWindow);
        }
        internal static bool CanHandOffForeground(IntPtr actual,IntPtr expected) {
            return expected!=IntPtr.Zero && actual==expected;
        }
        internal static bool FrontFrom(IntPtr window,IntPtr expectedForeground) {
            return CanHandOffForeground(GetForegroundWindow(),expectedForeground) && Front(window);
        }
        public static bool Front(IntPtr window,bool assist=false) {
            return Front(window,assist,"雷神");
        }
        internal static bool Front(IntPtr window,bool assist,string name) {
            if(IsIconic(window))ShowWindowAsync(window,9);
            IntPtr before=GetForegroundWindow();
            bool accepted=SetForegroundWindow(window);
            if(assist && GetForegroundWindow()!=window) {
                bool modifiers=false;foreach(int key in new[]{0x10,0x11,0x12,0x5B,0x5C})if((GetAsyncKeyState(key)&0x8000)!=0)modifiers=true;
                if(!modifiers) {
                    var alt=new[]{
                        new Input{Type=1,Data=new InputData{Keyboard=new KeyboardInput{Key=0x12,ExtraInfo=new UIntPtr(PauseInputGuard.AutomationMarker)}}},
                        new Input{Type=1,Data=new InputData{Keyboard=new KeyboardInput{Key=0x12,Flags=2,ExtraInfo=new UIntPtr(PauseInputGuard.AutomationMarker)}}}
                    };
                    uint sent=SendInput(2,alt,Marshal.SizeOf(typeof(Input)));
                    if(sent==1)SendInput(1,new[]{alt[1]},Marshal.SizeOf(typeof(Input)));
                    accepted=SetForegroundWindow(window);
                    RunLog.Write(name+"前台激活重试：Alt 事件 "+sent+"/2；切窗返回="+accepted+"。");
                }
            }
            if(assist)RunLog.Write(name+"切窗核对：原窗口="+before+"；目标="+window+"；当前="+GetForegroundWindow()+"；返回="+accepted+"。");
            return GetForegroundWindow()==window;
        }
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
        internal static IntPtr UsePerMonitorCoordinates() {
            try { return SetThreadDpiAwarenessContext(new IntPtr(-3)); }
            catch(EntryPointNotFoundException) { return IntPtr.Zero; }
        }
        internal static void RestoreDpiContext(IntPtr previous) {
            if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous);
        }
        internal static int WindowDpi(IntPtr window) {
            try {
                uint dpi=GetDpiForWindow(window);
                return dpi==0?96:(int)dpi;
            } catch(EntryPointNotFoundException) { return 96; }
        }
        public static Bitmap Capture(IntPtr window,out Point origin,bool fullWindow=false) {
            if(GetForegroundWindow()!=window)throw new ForegroundUnavailableException("雷神不在前台，已停止，避免点击其他窗口。");
            var bounds=WindowBounds(window);
            origin=bounds.Location;int width=bounds.Width,height=bounds.Height;
            if(!fullWindow)height=Math.Min(height,150);
            if(width<500||width>6000||height<45||height>6000)throw new InvalidOperationException("雷神窗口尺寸异常。");
            var image=new Bitmap(width,height,PixelFormat.Format24bppRgb);
            try { using(var g=Graphics.FromImage(image))g.CopyFromScreen(origin,Point.Empty,image.Size,CopyPixelOperation.SourceCopy); }
            catch { image.Dispose();throw; }
            return image;
        }
        public static void Click(IntPtr window,Point origin,Rectangle bounds) {
            if(GetForegroundWindow()!=window)throw new ForegroundUnavailableException("点击前窗口焦点已改变，未点击。");
            Rect rect;
            if(!GetWindowRect(window,out rect)||rect.Left!=origin.X||rect.Top!=origin.Y)
                throw new InvalidOperationException("雷神窗口位置已改变，未提交鼠标事件。");
            Point target=new Point(origin.X+bounds.X+bounds.Width/2,origin.Y+bounds.Y+bounds.Height/2);
            Point old;
            if(!GetCursorPos(out old)||!SetCursorPos(target.X,target.Y))
                throw new InvalidOperationException("无法将鼠标移到目标按钮，未提交鼠标事件。");
            try {
                Point actual;
                if(GetForegroundWindow()!=window||!GetCursorPos(out actual)||actual!=target||
                    GetAncestor(WindowFromPoint(target),RootWindow)!=window)
                    throw new ForegroundUnavailableException("按钮位置未通过窗口校验，未提交鼠标事件。");
                var inputs=new[]{new Input{Data=new InputData{Mouse=new MouseInput{Flags=LeftDown,ExtraInfo=new UIntPtr(PauseInputGuard.AutomationMarker)}}},new Input{Data=new InputData{Mouse=new MouseInput{Flags=LeftUp,ExtraInfo=new UIntPtr(PauseInputGuard.AutomationMarker)}}}};
                int size=Marshal.SizeOf(typeof(Input));
                uint accepted=SendInput((uint)inputs.Length,inputs,size);
                if(accepted==1)SendInput(1,new[]{inputs[1]},size);
                if(accepted!=inputs.Length)
                    throw new InvalidOperationException("Windows 只接收了 "+accepted+" / "+inputs.Length+" 个鼠标事件，暂停未确认。");
            } finally {
                Point actual;
                if(GetCursorPos(out actual)&&actual==target)SetCursorPos(old.X,old.Y);
            }
        }
    }
}
