namespace NT106.R14._1_Lab06_Nhom4.Forms;

partial class FormConflict
{
    private System.ComponentModel.IContainer components = null;

    protected override void Dispose(bool disposing)
    {
        if (disposing && (components != null))
        {
            components.Dispose();
        }
        base.Dispose(disposing);
    }

    #region Windows Form Designer generated code

    private void InitializeComponent()
    {
        lblDescription = new Label();
        lblSku = new Label();
        txtSku = new TextBox();
        lblLocalName = new Label();
        txtLocalName = new TextBox();
        lblServerName = new Label();
        txtServerName = new TextBox();
        lblServerVersion = new Label();
        btnKeepLocal = new Button();
        btnUseServer = new Button();
        SuspendLayout();
        //
        // lblDescription
        //
        lblDescription.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblDescription.Location = new Point(20, 16);
        lblDescription.Name = "lblDescription";
        lblDescription.Size = new Size(440, 38);
        lblDescription.TabIndex = 0;
        lblDescription.Text = "Phát hiện xung đột đổi tên khi đồng bộ. Vui lòng chọn tên muốn giữ lại:";
        //
        // lblSku
        //
        lblSku.AutoSize = true;
        lblSku.Location = new Point(20, 66);
        lblSku.Name = "lblSku";
        lblSku.Size = new Size(55, 15);
        lblSku.TabIndex = 1;
        lblSku.Text = "Mã SKU:";
        //
        // txtSku
        //
        txtSku.Location = new Point(160, 62);
        txtSku.Name = "txtSku";
        txtSku.ReadOnly = true;
        txtSku.Size = new Size(300, 23);
        txtSku.TabIndex = 2;
        txtSku.TabStop = false;
        //
        // lblLocalName
        //
        lblLocalName.AutoSize = true;
        lblLocalName.Location = new Point(20, 104);
        lblLocalName.Name = "lblLocalName";
        lblLocalName.Size = new Size(101, 15);
        lblLocalName.TabIndex = 3;
        lblLocalName.Text = "Tên trên máy này:";
        //
        // txtLocalName
        //
        txtLocalName.Location = new Point(160, 100);
        txtLocalName.Name = "txtLocalName";
        txtLocalName.ReadOnly = true;
        txtLocalName.Size = new Size(300, 23);
        txtLocalName.TabIndex = 4;
        txtLocalName.TabStop = false;
        //
        // lblServerName
        //
        lblServerName.AutoSize = true;
        lblServerName.Location = new Point(20, 142);
        lblServerName.Name = "lblServerName";
        lblServerName.Size = new Size(105, 15);
        lblServerName.TabIndex = 5;
        lblServerName.Text = "Tên trên máy chủ:";
        //
        // txtServerName
        //
        txtServerName.Location = new Point(160, 138);
        txtServerName.Name = "txtServerName";
        txtServerName.ReadOnly = true;
        txtServerName.Size = new Size(300, 23);
        txtServerName.TabIndex = 6;
        txtServerName.TabStop = false;
        //
        // lblServerVersion
        //
        lblServerVersion.AutoSize = true;
        lblServerVersion.ForeColor = SystemColors.GrayText;
        lblServerVersion.Location = new Point(160, 168);
        lblServerVersion.Name = "lblServerVersion";
        lblServerVersion.Size = new Size(116, 15);
        lblServerVersion.TabIndex = 7;
        lblServerVersion.Text = "Phiên bản máy chủ:";
        //
        // btnKeepLocal
        //
        btnKeepLocal.Location = new Point(136, 200);
        btnKeepLocal.Name = "btnKeepLocal";
        btnKeepLocal.Size = new Size(156, 32);
        btnKeepLocal.TabIndex = 8;
        btnKeepLocal.Text = "Giữ tên máy này";
        btnKeepLocal.UseVisualStyleBackColor = true;
        btnKeepLocal.Click += btnKeepLocal_Click;
        //
        // btnUseServer
        //
        btnUseServer.Location = new Point(304, 200);
        btnUseServer.Name = "btnUseServer";
        btnUseServer.Size = new Size(156, 32);
        btnUseServer.TabIndex = 9;
        btnUseServer.Text = "Dùng tên máy chủ";
        btnUseServer.UseVisualStyleBackColor = true;
        btnUseServer.Click += btnUseServer_Click;
        //
        // FormConflict
        //
        AcceptButton = btnUseServer;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnUseServer;
        ClientSize = new Size(480, 252);
        Controls.Add(btnUseServer);
        Controls.Add(btnKeepLocal);
        Controls.Add(lblServerVersion);
        Controls.Add(txtServerName);
        Controls.Add(lblServerName);
        Controls.Add(txtLocalName);
        Controls.Add(lblLocalName);
        Controls.Add(txtSku);
        Controls.Add(lblSku);
        Controls.Add(lblDescription);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FormConflict";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Xử lý xung đột đổi tên";
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private Label lblDescription;
    private Label lblSku;
    private TextBox txtSku;
    private Label lblLocalName;
    private TextBox txtLocalName;
    private Label lblServerName;
    private TextBox txtServerName;
    private Label lblServerVersion;
    private Button btnKeepLocal;
    private Button btnUseServer;
}
