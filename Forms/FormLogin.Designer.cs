namespace NT106.R14._1_Lab06_Nhom4.Forms;

partial class FormLogin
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
        lblTitle = new Label();
        lblServerIp = new Label();
        txtServerIp = new TextBox();
        lblPort = new Label();
        txtPort = new TextBox();
        lblBranchId = new Label();
        txtBranchId = new TextBox();
        lblStatus = new Label();
        btnConnect = new Button();
        btnExit = new Button();
        SuspendLayout();
        //
        // lblTitle
        //
        lblTitle.AutoSize = true;
        lblTitle.Font = new Font("Segoe UI", 12F, FontStyle.Bold);
        lblTitle.Location = new Point(24, 20);
        lblTitle.Name = "lblTitle";
        lblTitle.Size = new Size(276, 21);
        lblTitle.TabIndex = 0;
        lblTitle.Text = "Kết nối kho hàng chi nhánh";
        //
        // lblServerIp
        //
        lblServerIp.AutoSize = true;
        lblServerIp.Location = new Point(24, 64);
        lblServerIp.Name = "lblServerIp";
        lblServerIp.Size = new Size(76, 15);
        lblServerIp.TabIndex = 1;
        lblServerIp.Text = "IP máy chủ:";
        //
        // txtServerIp
        //
        txtServerIp.Location = new Point(140, 60);
        txtServerIp.Name = "txtServerIp";
        txtServerIp.PlaceholderText = "192.168.1.100";
        txtServerIp.Size = new Size(236, 23);
        txtServerIp.TabIndex = 2;
        //
        // lblPort
        //
        lblPort.AutoSize = true;
        lblPort.Location = new Point(24, 102);
        lblPort.Name = "lblPort";
        lblPort.Size = new Size(39, 15);
        lblPort.TabIndex = 3;
        lblPort.Text = "Cổng:";
        //
        // txtPort
        //
        txtPort.Location = new Point(140, 98);
        txtPort.Name = "txtPort";
        txtPort.Size = new Size(100, 23);
        txtPort.TabIndex = 4;
        txtPort.Text = "9000";
        //
        // lblBranchId
        //
        lblBranchId.AutoSize = true;
        lblBranchId.Location = new Point(24, 140);
        lblBranchId.Name = "lblBranchId";
        lblBranchId.Size = new Size(88, 15);
        lblBranchId.TabIndex = 5;
        lblBranchId.Text = "Tên chi nhánh:";
        //
        // txtBranchId
        //
        txtBranchId.Location = new Point(140, 136);
        txtBranchId.Name = "txtBranchId";
        txtBranchId.PlaceholderText = "BRANCH_A";
        txtBranchId.Size = new Size(236, 23);
        txtBranchId.TabIndex = 6;
        //
        // lblStatus
        //
        lblStatus.AutoSize = true;
        lblStatus.ForeColor = SystemColors.GrayText;
        lblStatus.Location = new Point(24, 174);
        lblStatus.Name = "lblStatus";
        lblStatus.Size = new Size(0, 15);
        lblStatus.TabIndex = 7;
        //
        // btnConnect
        //
        btnConnect.Location = new Point(176, 206);
        btnConnect.Name = "btnConnect";
        btnConnect.Size = new Size(96, 30);
        btnConnect.TabIndex = 8;
        btnConnect.Text = "Kết nối";
        btnConnect.UseVisualStyleBackColor = true;
        btnConnect.Click += btnConnect_Click;
        //
        // btnExit
        //
        btnExit.DialogResult = DialogResult.Cancel;
        btnExit.Location = new Point(280, 206);
        btnExit.Name = "btnExit";
        btnExit.Size = new Size(96, 30);
        btnExit.TabIndex = 9;
        btnExit.Text = "Thoát";
        btnExit.UseVisualStyleBackColor = true;
        btnExit.Click += btnExit_Click;
        //
        // FormLogin
        //
        AcceptButton = btnConnect;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnExit;
        ClientSize = new Size(404, 256);
        Controls.Add(btnExit);
        Controls.Add(btnConnect);
        Controls.Add(lblStatus);
        Controls.Add(txtBranchId);
        Controls.Add(lblBranchId);
        Controls.Add(txtPort);
        Controls.Add(lblPort);
        Controls.Add(txtServerIp);
        Controls.Add(lblServerIp);
        Controls.Add(lblTitle);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FormLogin";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Đăng nhập - Kết nối máy chủ";
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private Label lblTitle;
    private Label lblServerIp;
    private TextBox txtServerIp;
    private Label lblPort;
    private TextBox txtPort;
    private Label lblBranchId;
    private TextBox txtBranchId;
    private Label lblStatus;
    private Button btnConnect;
    private Button btnExit;
}
