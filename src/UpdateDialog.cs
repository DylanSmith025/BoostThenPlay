using System.Drawing;
using System.Windows.Forms;

namespace GameBoost {
    internal sealed class UpdateDialog : Form {
        internal UpdateDialog(StartupUpdate.Release release) {
            Text="发现新版本";
            ClientSize=new Size(560,384);
            StartPosition=FormStartPosition.CenterParent;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            MinimizeBox=false;
            ShowInTaskbar=false;
            BackColor=Theme.Canvas;
            Font=Theme.Font(10);
            AutoScaleDimensions=new SizeF(96,96);
            AutoScaleMode=AutoScaleMode.Dpi;

            var body=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=4,Padding=new Padding(24,14,24,0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,44));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,28));
            body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
            body.RowStyles.Add(new RowStyle(SizeType.Absolute,release.Signature==null?26:0));
            var version=Theme.Label("发现新版本 "+release.Tag,18,true);
            version.Dock=DockStyle.Fill;
            version.Margin=Padding.Empty;
            body.Controls.Add(version,0,0);
            var notesHeading=Theme.Label("更新说明",10,true);
            notesHeading.Dock=DockStyle.Fill;
            notesHeading.Margin=Padding.Empty;
            body.Controls.Add(notesHeading,0,1);
            var notes=new RichTextBox { Text=string.IsNullOrWhiteSpace(release.Notes)?"此版本未提供更新说明。":release.Notes,
                ReadOnly=true,DetectUrls=false,BackColor=Theme.Rail,ForeColor=Theme.Ink,Dock=DockStyle.Fill,Margin=Padding.Empty,
                BorderStyle=BorderStyle.FixedSingle,ScrollBars=RichTextBoxScrollBars.Vertical,AccessibleName="更新说明" };
            body.Controls.Add(notes,0,2);
            if(release.Signature==null) {
                var hint=Theme.Label("此版本缺少发布签名，暂时无法在程序内安装。",9,false);
                hint.Dock=DockStyle.Fill;
                body.Controls.Add(hint,0,3);
            }

            var later=Theme.Button("稍后",false);
            later.Width=90;
            later.DialogResult=DialogResult.Cancel;
            var install=Theme.Button("立即更新",true);
            install.DialogResult=DialogResult.OK;
            install.Enabled=release.Signature!=null;
            var footer=Theme.Footer();
            footer.Controls.Add(Theme.ButtonGroup(DockStyle.Right,later,install));
            Controls.Add(body);
            Controls.Add(footer);
            AcceptButton=install;
            CancelButton=later;
        }
    }
}
