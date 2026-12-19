using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace Optimizer {
    partial class UpdateForm {
        private IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
            if (disposing && _changelogFont != null)
            {
                _changelogFont.Dispose();
            }
        }

        private void InitializeComponent()
        {
            this.lblEyebrow = new Optimizer.FluentLabel(Typography.Get(8.5f, Typography.Weight.Semibold), LabelTone.Accent);
            this.lblMessageTitle = new Optimizer.FluentLabel(Typography.Get(14f, Typography.Weight.Semibold), LabelTone.Primary);
            this.lblMessageDetail = new Optimizer.FluentLabel(Typography.Get(9.5f, Typography.Weight.Regular), LabelTone.Secondary);
            this.pnlVersions = new Optimizer.CardPanel();
            this.lblCurrentCaption = new Optimizer.FluentLabel(Typography.Get(8.25f, Typography.Weight.Semibold), LabelTone.Secondary);
            this.lblCurrentVersion = new Optimizer.FluentLabel(Typography.Get(15f, Typography.Weight.Semibold), LabelTone.Primary);
            this.lblLatestCaption = new Optimizer.FluentLabel(Typography.Get(8.25f, Typography.Weight.Semibold), LabelTone.Secondary);
            this.lblLatestVersion = new Optimizer.FluentLabel(Typography.Get(15f, Typography.Weight.Semibold), LabelTone.Primary);
            this.lblChanges = new Optimizer.FluentLabel(Typography.Get(11f, Typography.Weight.Semibold), LabelTone.Primary);
            this.pnlChanges = new Optimizer.CardPanel();
            this.txtInfo = new System.Windows.Forms.TextBox();
            this.btnOK = new Optimizer.FluentButton();
            this.btnNo = new Optimizer.FluentButton();
            this.pnlVersions.SuspendLayout();
            this.pnlChanges.SuspendLayout();
            this.SuspendLayout();
            // 
            // lblEyebrow
            // 
            this.lblEyebrow.AutoSize = false;
            this.lblEyebrow.Margin = System.Windows.Forms.Padding.Empty;
            this.lblEyebrow.Name = "lblEyebrow";
            this.lblEyebrow.Size = new System.Drawing.Size(300, 16);
            this.lblEyebrow.TabIndex = 0;
            this.lblEyebrow.Text = "UPDATE AVAILABLE";
            this.lblEyebrow.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // lblMessageTitle
            // 
            this.lblMessageTitle.AutoEllipsis = true;
            this.lblMessageTitle.AutoSize = false;
            this.lblMessageTitle.Margin = System.Windows.Forms.Padding.Empty;
            this.lblMessageTitle.Name = "lblMessageTitle";
            this.lblMessageTitle.Size = new System.Drawing.Size(700, 36);
            this.lblMessageTitle.TabIndex = 1;
            this.lblMessageTitle.Text = "There is a new version available!";
            this.lblMessageTitle.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // lblMessageDetail
            // 
            this.lblMessageDetail.AutoEllipsis = true;
            this.lblMessageDetail.AutoSize = false;
            this.lblMessageDetail.Margin = System.Windows.Forms.Padding.Empty;
            this.lblMessageDetail.Name = "lblMessageDetail";
            this.lblMessageDetail.Size = new System.Drawing.Size(700, 22);
            this.lblMessageDetail.TabIndex = 2;
            this.lblMessageDetail.Text = "The app will restart after updating.";
            this.lblMessageDetail.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // pnlVersions
            // 
            this.pnlVersions.Controls.Add(this.lblCurrentCaption);
            this.pnlVersions.Controls.Add(this.lblCurrentVersion);
            this.pnlVersions.Controls.Add(this.lblLatestCaption);
            this.pnlVersions.Controls.Add(this.lblLatestVersion);
            this.pnlVersions.Margin = System.Windows.Forms.Padding.Empty;
            this.pnlVersions.Name = "pnlVersions";
            this.pnlVersions.Padding = new System.Windows.Forms.Padding(0);
            this.pnlVersions.Size = new System.Drawing.Size(700, 92);
            this.pnlVersions.TabIndex = 3;
            // 
            // lblCurrentCaption
            // 
            this.lblCurrentCaption.AutoEllipsis = true;
            this.lblCurrentCaption.AutoSize = false;
            this.lblCurrentCaption.Margin = System.Windows.Forms.Padding.Empty;
            this.lblCurrentCaption.Name = "lblCurrentCaption";
            this.lblCurrentCaption.Size = new System.Drawing.Size(240, 16);
            this.lblCurrentCaption.TabIndex = 0;
            this.lblCurrentCaption.Text = "CURRENT VERSION";
            // 
            // lblCurrentVersion
            // 
            this.lblCurrentVersion.AutoEllipsis = true;
            this.lblCurrentVersion.AutoSize = false;
            this.lblCurrentVersion.Margin = System.Windows.Forms.Padding.Empty;
            this.lblCurrentVersion.Name = "lblCurrentVersion";
            this.lblCurrentVersion.Size = new System.Drawing.Size(240, 36);
            this.lblCurrentVersion.TabIndex = 1;
            this.lblCurrentVersion.Text = "17.3";
            // 
            // lblLatestCaption
            // 
            this.lblLatestCaption.AutoEllipsis = true;
            this.lblLatestCaption.AutoSize = false;
            this.lblLatestCaption.Margin = System.Windows.Forms.Padding.Empty;
            this.lblLatestCaption.Name = "lblLatestCaption";
            this.lblLatestCaption.Size = new System.Drawing.Size(240, 16);
            this.lblLatestCaption.TabIndex = 3;
            this.lblLatestCaption.Text = "LATEST VERSION";
            // 
            // lblLatestVersion
            // 
            this.lblLatestVersion.AutoEllipsis = true;
            this.lblLatestVersion.AutoSize = false;
            this.lblLatestVersion.Margin = System.Windows.Forms.Padding.Empty;
            this.lblLatestVersion.Name = "lblLatestVersion";
            this.lblLatestVersion.Size = new System.Drawing.Size(240, 36);
            this.lblLatestVersion.TabIndex = 4;
            this.lblLatestVersion.Text = "17.4";
            // 
            // lblChanges
            // 
            this.lblChanges.AutoSize = false;
            this.lblChanges.Margin = System.Windows.Forms.Padding.Empty;
            this.lblChanges.Name = "lblChanges";
            this.lblChanges.Size = new System.Drawing.Size(700, 22);
            this.lblChanges.TabIndex = 4;
            this.lblChanges.Text = "What's new";
            this.lblChanges.TextAlign = System.Drawing.ContentAlignment.MiddleLeft;
            // 
            // pnlChanges
            // 
            this.pnlChanges.Controls.Add(this.txtInfo);
            this.pnlChanges.Margin = System.Windows.Forms.Padding.Empty;
            this.pnlChanges.Name = "pnlChanges";
            this.pnlChanges.Padding = new System.Windows.Forms.Padding(0);
            this.pnlChanges.Size = new System.Drawing.Size(700, 300);
            this.pnlChanges.TabIndex = 5;
            // 
            // txtInfo
            // 
            this.txtInfo.BackColor = System.Drawing.Color.FromArgb(((int)(((byte)(46)))), ((int)(((byte)(46)))), ((int)(((byte)(46)))));
            this.txtInfo.BorderStyle = System.Windows.Forms.BorderStyle.None;
            this.txtInfo.Font = Typography.Get(9.5f, Typography.Weight.Regular);
            this.txtInfo.ForeColor = System.Drawing.Color.White;
            this.txtInfo.Margin = System.Windows.Forms.Padding.Empty;
            this.txtInfo.Multiline = true;
            this.txtInfo.Name = "txtInfo";
            this.txtInfo.ReadOnly = true;
            this.txtInfo.ScrollBars = System.Windows.Forms.ScrollBars.Vertical;
            this.txtInfo.ShortcutsEnabled = true;
            this.txtInfo.Size = new System.Drawing.Size(680, 280);
            this.txtInfo.TabIndex = 0;
            this.txtInfo.WordWrap = true;
            // 
            // btnOK
            // 
            this.btnOK.Font = Typography.Get(9.5f, Typography.Weight.Semibold);
            this.btnOK.Kind = Optimizer.ButtonKind.Primary;
            this.btnOK.Margin = System.Windows.Forms.Padding.Empty;
            this.btnOK.Name = "btnOK";
            this.btnOK.Size = new System.Drawing.Size(168, 38);
            this.btnOK.TabIndex = 6;
            this.btnOK.Text = "Download update";
            this.btnOK.UseVisualStyleBackColor = true;
            // 
            // btnNo
            // 
            this.btnNo.Font = Typography.Get(9.5f, Typography.Weight.Semibold);
            this.btnNo.Kind = Optimizer.ButtonKind.Standard;
            this.btnNo.Margin = System.Windows.Forms.Padding.Empty;
            this.btnNo.Name = "btnNo";
            this.btnNo.Size = new System.Drawing.Size(120, 38);
            this.btnNo.TabIndex = 7;
            this.btnNo.Text = "Later";
            this.btnNo.UseVisualStyleBackColor = true;
            // 
            // UpdateForm
            // 
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.None;
            this.ClientSize = new System.Drawing.Size(760, 650);
            this.Controls.Add(this.pnlVersions);
            this.Controls.Add(this.pnlChanges);
            this.Controls.Add(this.lblEyebrow);
            this.Controls.Add(this.lblMessageTitle);
            this.Controls.Add(this.lblMessageDetail);
            this.Controls.Add(this.lblChanges);
            this.Controls.Add(this.btnNo);
            this.Controls.Add(this.btnOK);
            this.DoubleBuffered = true;
            this.Name = "UpdateForm";
            this.ShowIcon = false;
            this.ShowInTaskbar = false;
            this.SizeGripStyle = System.Windows.Forms.SizeGripStyle.Show;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterScreen;
            this.pnlVersions.ResumeLayout(false);
            this.pnlChanges.ResumeLayout(false);
            this.pnlChanges.PerformLayout();
            this.ResumeLayout(false);
        }

        private Optimizer.FluentLabel lblEyebrow;
        private Optimizer.FluentLabel lblMessageTitle;
        private Optimizer.FluentLabel lblMessageDetail;
        private Optimizer.CardPanel pnlVersions;
        private Optimizer.FluentLabel lblCurrentCaption;
        private Optimizer.FluentLabel lblCurrentVersion;
        private Optimizer.FluentLabel lblLatestCaption;
        private Optimizer.FluentLabel lblLatestVersion;
        private Optimizer.FluentLabel lblChanges;
        private Optimizer.CardPanel pnlChanges;
        private System.Windows.Forms.TextBox txtInfo;
        private Optimizer.FluentButton btnOK;
        private Optimizer.FluentButton btnNo;
    }
}
