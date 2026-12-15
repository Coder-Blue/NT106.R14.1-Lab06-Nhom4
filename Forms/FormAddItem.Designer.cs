namespace NT106.R14._1_Lab06_Nhom4.Forms;

partial class FormAddItem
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
        lblItemName = new Label();
        txtItemName = new TextBox();
        lblInitialQuantity = new Label();
        numInitialQuantity = new NumericUpDown();
        btnSave = new Button();
        btnCancel = new Button();
        ((System.ComponentModel.ISupportInitialize)numInitialQuantity).BeginInit();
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
        txtSku.Location = new Point(140, 20);
        txtSku.Name = "txtSku";
        txtSku.PlaceholderText = "SKU-101";
        txtSku.Size = new Size(220, 23);
        txtSku.TabIndex = 1;
        //
        // lblItemName
        //
        lblItemName.AutoSize = true;
        lblItemName.Location = new Point(20, 62);
        lblItemName.Name = "lblItemName";
        lblItemName.Size = new Size(84, 15);
        lblItemName.TabIndex = 2;
        lblItemName.Text = "Tên mặt hàng:";
        //
        // txtItemName
        //
        txtItemName.Location = new Point(140, 58);
        txtItemName.Name = "txtItemName";
        txtItemName.Size = new Size(220, 23);
        txtItemName.TabIndex = 3;
        //
        // lblInitialQuantity
        //
        lblInitialQuantity.AutoSize = true;
        lblInitialQuantity.Location = new Point(20, 100);
        lblInitialQuantity.Name = "lblInitialQuantity";
        lblInitialQuantity.Size = new Size(100, 15);
        lblInitialQuantity.TabIndex = 4;
        lblInitialQuantity.Text = "Tồn kho ban đầu:";
        //
        // numInitialQuantity
        //
        numInitialQuantity.Location = new Point(140, 96);
        numInitialQuantity.Maximum = new decimal(new int[] { 1000000, 0, 0, 0 });
        numInitialQuantity.Minimum = new decimal(new int[] { 0, 0, 0, 0 });
        numInitialQuantity.Name = "numInitialQuantity";
        numInitialQuantity.Size = new Size(120, 23);
        numInitialQuantity.TabIndex = 5;
        //
        // btnSave
        //
        btnSave.Location = new Point(176, 144);
        btnSave.Name = "btnSave";
        btnSave.Size = new Size(88, 30);
        btnSave.TabIndex = 6;
        btnSave.Text = "Lưu";
        btnSave.UseVisualStyleBackColor = true;
        btnSave.Click += btnSave_Click;
        //
        // btnCancel
        //
        btnCancel.DialogResult = DialogResult.Cancel;
        btnCancel.Location = new Point(272, 144);
        btnCancel.Name = "btnCancel";
        btnCancel.Size = new Size(88, 30);
        btnCancel.TabIndex = 7;
        btnCancel.Text = "Hủy";
        btnCancel.UseVisualStyleBackColor = true;
        btnCancel.Click += btnCancel_Click;
        //
        // FormAddItem
        //
        AcceptButton = btnSave;
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        CancelButton = btnCancel;
        ClientSize = new Size(384, 192);
        Controls.Add(btnCancel);
        Controls.Add(btnSave);
        Controls.Add(numInitialQuantity);
        Controls.Add(lblInitialQuantity);
        Controls.Add(txtItemName);
        Controls.Add(lblItemName);
        Controls.Add(txtSku);
        Controls.Add(lblSku);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        Name = "FormAddItem";
        StartPosition = FormStartPosition.CenterParent;
        Text = "Thêm mặt hàng mới";
        ((System.ComponentModel.ISupportInitialize)numInitialQuantity).EndInit();
        ResumeLayout(false);
        PerformLayout();
    }

    #endregion

    private Label lblSku;
    private TextBox txtSku;
    private Label lblItemName;
    private TextBox txtItemName;
    private Label lblInitialQuantity;
    private NumericUpDown numInitialQuantity;
    private Button btnSave;
    private Button btnCancel;
}
