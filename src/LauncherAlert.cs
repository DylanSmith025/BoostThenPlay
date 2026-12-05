using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameBoost {
    internal sealed class LauncherAlert : Form {
        internal const int DefaultHorizontalInset=24;

        internal static void ShowTimed(IWin32Window owner,string heading,string message,int timeoutMs=5000) {
            using(var alert=new LauncherAlert(heading,message))
            using(var timeout=new Timer { Interval=timeoutMs }) {
                if(owner==null) {
                    alert.StartPosition=FormStartPosition.CenterScreen;
                    alert.TopMost=true;
                }
                timeout.Tick+=(s,e)=>{timeout.Stop();alert.Close();};
                alert.Shown+=(s,e)=>timeout.Start();
                alert.ShowDialog(owner);
            }
        }

        internal LauncherAlert(string heading,string message,string action=null,int horizontalInset=DefaultHorizontalInset,int headingGap=0,int clientHeight=248,int topInset=16,Point? closePosition=null) {
            SuspendLayout();
            Text=Program.DisplayName;
            ClientSize=new Size(480,clientHeight);
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            MinimizeBox=false;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            BackColor=Theme.Canvas;
            Font=Theme.Font(10);
            Icon=Theme.CreateIcon();

            var body=new Panel { Dock=DockStyle.Fill,Padding=new Padding(horizontalInset,topInset,horizontalInset,12) };
            var title=Theme.Label(heading,16,true);
            title.Height=44+headingGap;
            title.Padding=new Padding(0,0,0,headingGap);
            title.Dock=DockStyle.Top;
            var details=new Panel { Dock=DockStyle.Fill,AutoScroll=true };
            var copy=Theme.Label(message,10,false);
            copy.AutoSize=true;
            copy.MaximumSize=new Size(408,0);
            copy.AutoEllipsis=false;
            copy.TextAlign=ContentAlignment.TopLeft;
            copy.ForeColor=Theme.Ink;
            if(horizontalInset!=DefaultHorizontalInset)
                details.ClientSizeChanged+=(sender,args)=>copy.MaximumSize=new Size(Math.Max(1,details.ClientSize.Width),0);
            details.Controls.Add(copy);
            body.Controls.Add(details);
            body.Controls.Add(title);

            var footer=Theme.Footer();
            footer.Padding=new Padding(horizontalInset,footer.Padding.Top,horizontalInset,footer.Padding.Bottom);
            var close=Theme.Button(action==null?"知道了":"取消",action==null);
            close.DialogResult=DialogResult.Cancel;
            if(action==null) {
                if(closePosition.HasValue) {
                    var point=closePosition.Value;
                    close.Location=new Point(point.X,point.Y-(clientHeight-footer.Height));
                    footer.Controls.Add(close);
                } else footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,close));
            }
            else {
                var confirm=Theme.Button(action,false);
                confirm.ForeColor=Theme.ErrorText;
                confirm.DialogResult=DialogResult.OK;
                footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,close,confirm));
            }
            AcceptButton=CancelButton=close;
            Shown+=(sender,args)=>close.Select();
            Controls.Add(body);
            Controls.Add(footer);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;
            ResumeLayout(true);
        }
    }
}
