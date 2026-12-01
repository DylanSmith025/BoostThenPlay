using System.Drawing;
using System.Windows.Forms;

namespace GameBoost {
    internal sealed class LauncherAlert : Form {
        internal LauncherAlert(string heading,string message,string action=null) {
            Text=Program.DisplayName;
            ClientSize=new Size(480,248);
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            MinimizeBox=false;
            ShowInTaskbar=false;
            StartPosition=FormStartPosition.CenterParent;
            BackColor=Theme.Canvas;
            Font=Theme.Font(10);
            Icon=Theme.CreateIcon();
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;

            var body=new Panel { Dock=DockStyle.Fill,Padding=new Padding(24,16,24,12) };
            var title=Theme.Label(heading,16,true);
            title.Height=44;
            title.Dock=DockStyle.Top;
            var details=new Panel { Dock=DockStyle.Fill,AutoScroll=true };
            var copy=Theme.Label(message,10,false);
            copy.AutoSize=true;
            copy.MaximumSize=new Size(408,0);
            copy.AutoEllipsis=false;
            copy.TextAlign=ContentAlignment.TopLeft;
            copy.ForeColor=Theme.Ink;
            details.Controls.Add(copy);
            body.Controls.Add(details);
            body.Controls.Add(title);

            var footer=Theme.Footer();
            var close=Theme.Button(action==null?"知道了":"取消",action==null);
            close.DialogResult=DialogResult.Cancel;
            if(action==null)footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,close));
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
        }
    }
}
