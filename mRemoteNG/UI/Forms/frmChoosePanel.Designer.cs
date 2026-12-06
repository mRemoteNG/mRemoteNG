using mRemoteNG.UI.Controls;
using mRemoteNG.Resources.Language;

namespace mRemoteNG.UI.Forms
{
	
    public partial class FrmChoosePanel : System.Windows.Forms.Form
	{
		//Form overrides dispose to clean up the component list.
		[System.Diagnostics.DebuggerNonUserCode()]protected override void Dispose(bool disposing)
		{
			try
			{
				if (disposing && components != null)
				{
					components.Dispose();
				}
			}
			finally
			{
				base.Dispose(disposing);
			}
		}
		
		//Required by the Windows Form Designer
		private System.ComponentModel.Container components = null;
		
		//NOTE: The following procedure is required by the Windows Form Designer
		//It can be modified using the Windows Form Designer.
		//Do not modify it using the code editor.
		[System.Diagnostics.DebuggerStepThrough()]private void InitializeComponent()
		{
            this.cbPanels = new MrngComboBox();
            this.btnOK = new MrngButton();
            this.lblDescription = new mRemoteNG.UI.Controls.MrngLabel();
            this.btnNew = new MrngButton();
            this.chkSaveAsConnectionPanel = new MrngCheckBox();
            this.SuspendLayout();
            // 
            // cbPanels
            // 
            this.cbPanels._mice = MrngComboBox.MouseState.HOVER;
            this.cbPanels.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.cbPanels.FormattingEnabled = true;
            this.cbPanels.Location = new System.Drawing.Point(12, 56);
            this.cbPanels.Name = "cbPanels";
            this.cbPanels.Size = new System.Drawing.Size(224, 21);
            this.cbPanels.TabIndex = 10;
            // 
            // btnOK
            // 
            this.btnOK._mice = MrngButton.MouseState.HOVER;
            this.btnOK.Location = new System.Drawing.Point(161, 111);
            this.btnOK.Name = "btnOK";
            this.btnOK.Size = new System.Drawing.Size(75, 24);
            this.btnOK.TabIndex = 20;
            this.btnOK.Text = Language._Ok;
            this.btnOK.UseVisualStyleBackColor = true;
            this.btnOK.Click += new System.EventHandler(this.btnOK_Click);
            // 
            // lblDescription
            // 
            this.lblDescription.Location = new System.Drawing.Point(12, 9);
            this.lblDescription.Name = "lblDescription";
            this.lblDescription.Size = new System.Drawing.Size(224, 42);
            this.lblDescription.TabIndex = 0;
            this.lblDescription.Text = "Select a panel from the list below or click New to add a new one. Click OK to con" +
    "tinue.";
            // 
            // btnNew
            // 
            this.btnNew._mice = MrngButton.MouseState.HOVER;
            this.btnNew.Image = global::mRemoteNG.Properties.Resources.InsertPanel_16x;
            this.btnNew.ImageAlign = System.Drawing.ContentAlignment.MiddleLeft;
            this.btnNew.TextImageRelation = System.Windows.Forms.TextImageRelation.ImageBeforeText;
            this.btnNew.Location = new System.Drawing.Point(80, 111);
            this.btnNew.Name = "btnNew";
            this.btnNew.Size = new System.Drawing.Size(75, 24);
            this.btnNew.TabIndex = 40;
            this.btnNew.Text = Language._New;
            this.btnNew.UseVisualStyleBackColor = true;
            this.btnNew.Click += new System.EventHandler(this.btnNew_Click);
            // 
            // chkSaveAsConnectionPanel
            // 
            this.chkSaveAsConnectionPanel._mice = MrngCheckBox.MouseState.OUT;
            this.chkSaveAsConnectionPanel.AutoSize = false;
            this.chkSaveAsConnectionPanel.Location = new System.Drawing.Point(12, 84);
            this.chkSaveAsConnectionPanel.Name = "chkSaveAsConnectionPanel";
            this.chkSaveAsConnectionPanel.Size = new System.Drawing.Size(224, 21);
            this.chkSaveAsConnectionPanel.TabIndex = 15;
            this.chkSaveAsConnectionPanel.Text = "Save as this connection's panel";
            this.chkSaveAsConnectionPanel.UseVisualStyleBackColor = true;
            // 
            // FrmChoosePanel
            // 
            this.AcceptButton = this.btnOK;
            this.AutoScaleDimensions = new System.Drawing.SizeF(96F, 96F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;
            this.ClientSize = new System.Drawing.Size(248, 147);
            this.Controls.Add(this.lblDescription);
            this.Controls.Add(this.btnNew);
            this.Controls.Add(this.btnOK);
            this.Controls.Add(this.cbPanels);
            this.Controls.Add(this.chkSaveAsConnectionPanel);
            this.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));
            this.FormBorderStyle = System.Windows.Forms.FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.Name = "FrmChoosePanel";
            this.ShowInTaskbar = false;
            this.StartPosition = System.Windows.Forms.FormStartPosition.CenterParent;
            this.Text = "Select Panel";
            this.Load += new System.EventHandler(this.frmChoosePanel_Load);
            this.ResumeLayout(false);
            this.PerformLayout();

		}
		internal MrngComboBox cbPanels;
		internal MrngButton btnOK;
		internal Controls.MrngLabel lblDescription;
		internal MrngButton btnNew;
		internal MrngCheckBox chkSaveAsConnectionPanel;
	}
}
