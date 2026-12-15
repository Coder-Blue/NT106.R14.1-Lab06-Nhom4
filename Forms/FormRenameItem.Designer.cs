namespace NT106.R14._1_Lab06_Nhom4.Forms;

partial class FormRenameItem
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
        lblSku = new Label();
        txtSku = new TextBox();
        lblNewName = new Label();
        txtNewName = new TextBox();
        btnSave = new Button();
        btnCancel = new Button();
        SuspendLayout();
        //
        // lblSku
        //
        lblSku.AutoSize = true;
        lblSku.Location = new Point(20, 24);
        lblSku.Name = "lblSku";
        lblSku.Size = new Size(55, 15);
        lblSku.TabIndex = 0;
        lblSku.Text = "Mã SKU:";
        //
        // txtSku
        //
        txtSku.Location = new Point(116, 20);
        txtSku.Name = "txtSku";
        txtSku.ReadOnly = true;
        txtSku.Size = new Size(256, 23);
        txtSku.TabIndex = 1;
        txtSku.TabStop = false;
        //
        // lblNewName
        //
        lblNewName.AutoSize = true;
        lblNewName.Location = new Point(20, 62);
        lblNewName.Name = "lblNewName";
        lblNewName.Size = new Size(57, 15);
        lblNewName.TabIndex = 2;
        lblNewName.Text = "Tên mới:";
        //
        // txtNewName
        //
        txtNewName.Location = new Point(116, 58);
        txtNewName.Name = "txtNewName";
        txtNewName.Size = new Size(256, 23);
        txtNewName.TabIndex = 3;
        //
        // btnSave
        //
        btnSave.Location = new Point(188, 106);
        btnSave.Name = "btnSave";
        btnSave.Size = new Size(88, 30);
        btnSave.TabIndex = 4;
        btnSave.Text = "Lưu";
        btnSave.UseVisualStyleBackColor = true;
        btnSave.Click += btnSave_Click;
        //
        // btnCancel
        //
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Location = new Point(284, 106);
        btnCancel.Name = "btnCancel";
        btnCancel.Size = new Size(88, 30);
        btnCancel.TabIndex = 5;
        btnCancel.Text = "Hủy";
        btnCancel.UseVisualStyleBackColor = true;
        btnCancel.Click += btnCancel_Click;
        //
        // FormRenameItem
        //
        AcceptButton = btnSave;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnCancel;
        ClientSize = new Size(396, 156);
        Controls.Add(btnCancel);
        Controls.Add(btnSave);
        Controls.Add(txtNewName);
        Controls.Add(lblNewName);
        Controls.Add(txtSku);
        Controls.Add(lblSku);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FormRenameItem";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Đổi tên mặt hàng";
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private Label lblSku;
    private TextBox txtSku;
    private Label lblNewName;
    private TextBox txtNewName;
    private Button btnSave;
    private Button btnCancel;
}
