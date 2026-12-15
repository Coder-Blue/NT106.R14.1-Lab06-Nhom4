namespace NT106.R14._1_Lab06_Nhom4.Forms;

partial class FormMain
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
        DataGridViewCellStyle quantityCellStyle = new DataGridViewCellStyle();
        pnlTopStatus = new Panel();
        lblQueueCount = new Label();
        lblConnectionStatus = new Label();
        lblBranch = new Label();
        pnlLog = new Panel();
        lstLog = new ListBox();
        lblLogTitle = new Label();
        pnlActions = new Panel();
        btnAddItem = new Button();
        btnRename = new Button();
        btnRestock = new Button();
        btnSell = new Button();
        numQuantity = new NumericUpDown();
        lblQuantity = new Label();
        dgvInventory = new DataGridView();
        colSku = new DataGridViewTextBoxColumn();
        colName = new DataGridViewTextBoxColumn();
        colQuantity = new DataGridViewTextBoxColumn();
        colLastUpdated = new DataGridViewTextBoxColumn();
        pnlTopStatus.SuspendLayout();
        pnlLog.SuspendLayout();
        pnlActions.SuspendLayout();
        ((System.ComponentModel.ISupportInitialize)numQuantity).BeginInit();
        ((System.ComponentModel.ISupportInitialize)dgvInventory).BeginInit();
        SuspendLayout();
        //
        // pnlTopStatus
        //
        pnlTopStatus.BackColor = SystemColors.ControlLight;
        pnlTopStatus.Controls.Add(lblQueueCount);
        pnlTopStatus.Controls.Add(lblConnectionStatus);
        pnlTopStatus.Controls.Add(lblBranch);
        pnlTopStatus.Dock = DockStyle.Top;
        pnlTopStatus.Location = new Point(0, 0);
        pnlTopStatus.Name = "pnlTopStatus";
        pnlTopStatus.Size = new Size(884, 48);
        pnlTopStatus.TabIndex = 0;
        //
        // lblBranch
        //
        lblBranch.AutoSize = true;
        lblBranch.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        lblBranch.Location = new Point(16, 14);
        lblBranch.Name = "lblBranch";
        lblBranch.Size = new Size(106, 19);
        lblBranch.TabIndex = 0;
        lblBranch.Text = "Chi nhánh: --";
        //
        // lblConnectionStatus
        //
        lblConnectionStatus.BackColor = Color.FromArgb(220, 38, 38);
        lblConnectionStatus.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblConnectionStatus.ForeColor = Color.White;
        lblConnectionStatus.Location = new Point(260, 12);
        lblConnectionStatus.Name = "lblConnectionStatus";
        lblConnectionStatus.Size = new Size(132, 24);
        lblConnectionStatus.TabIndex = 1;
        lblConnectionStatus.Text = "Ngoại tuyến";
        lblConnectionStatus.TextAlign = ContentAlignment.MiddleCenter;
        //
        // lblQueueCount
        //
        lblQueueCount.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        lblQueueCount.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
        lblQueueCount.Location = new Point(648, 12);
        lblQueueCount.Name = "lblQueueCount";
        lblQueueCount.Size = new Size(220, 24);
        lblQueueCount.TabIndex = 2;
        lblQueueCount.Text = "Hàng chờ: 0 phiếu";
        lblQueueCount.TextAlign = ContentAlignment.MiddleRight;
        //
        // pnlLog
        //
        pnlLog.Controls.Add(lstLog);
        pnlLog.Controls.Add(lblLogTitle);
        pnlLog.Dock = DockStyle.Bottom;
        pnlLog.Location = new Point(0, 420);
        pnlLog.Name = "pnlLog";
        pnlLog.Padding = new Padding(12, 4, 12, 10);
        pnlLog.Size = new Size(884, 140);
        pnlLog.TabIndex = 3;
        //
        // lblLogTitle
        //
        lblLogTitle.Dock = DockStyle.Top;
        lblLogTitle.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        lblLogTitle.Location = new Point(12, 4);
        lblLogTitle.Name = "lblLogTitle";
        lblLogTitle.Size = new Size(860, 22);
        lblLogTitle.TabIndex = 0;
        lblLogTitle.Text = "Nhật ký đồng bộ và xung đột";
        lblLogTitle.TextAlign = ContentAlignment.MiddleLeft;
        //
        // lstLog
        //
        lstLog.Dock = DockStyle.Fill;
        lstLog.FormattingEnabled = true;
        lstLog.HorizontalScrollbar = true;
        lstLog.IntegralHeight = false;
        lstLog.ItemHeight = 15;
        lstLog.Location = new Point(12, 26);
        lstLog.Name = "lstLog";
        lstLog.Size = new Size(860, 104);
        lstLog.TabIndex = 1;
        //
        // pnlActions
        //
        pnlActions.BackColor = SystemColors.Control;
        pnlActions.Controls.Add(btnAddItem);
        pnlActions.Controls.Add(btnRename);
        pnlActions.Controls.Add(btnRestock);
        pnlActions.Controls.Add(btnSell);
        pnlActions.Controls.Add(numQuantity);
        pnlActions.Controls.Add(lblQuantity);
        pnlActions.Dock = DockStyle.Bottom;
        pnlActions.Location = new Point(0, 364);
        pnlActions.Name = "pnlActions";
        pnlActions.Size = new Size(884, 56);
        pnlActions.TabIndex = 2;
        //
        // lblQuantity
        //
        lblQuantity.AutoSize = true;
        lblQuantity.Location = new Point(16, 20);
        lblQuantity.Name = "lblQuantity";
        lblQuantity.Size = new Size(62, 15);
        lblQuantity.TabIndex = 0;
        lblQuantity.Text = "Số lượng:";
        //
        // numQuantity
        //
        numQuantity.Location = new Point(84, 16);
        numQuantity.Maximum = new decimal(new int[] { 100000, 0, 0, 0 });
        numQuantity.Minimum = new decimal(new int[] { 1, 0, 0, 0 });
        numQuantity.Name = "numQuantity";
        numQuantity.Size = new Size(92, 23);
        numQuantity.TabIndex = 1;
        numQuantity.Value = new decimal(new int[] { 1, 0, 0, 0 });
        //
        // btnSell
        //
        btnSell.Enabled = false;
        btnSell.Location = new Point(192, 12);
        btnSell.Name = "btnSell";
        btnSell.Size = new Size(112, 32);
        btnSell.TabIndex = 2;
        btnSell.Text = "Bán hàng";
        btnSell.UseVisualStyleBackColor = true;
        btnSell.Click += btnSell_Click;
        //
        // btnRestock
        //
        btnRestock.Enabled = false;
        btnRestock.Location = new Point(314, 12);
        btnRestock.Name = "btnRestock";
        btnRestock.Size = new Size(112, 32);
        btnRestock.TabIndex = 3;
        btnRestock.Text = "Nhập thêm";
        btnRestock.UseVisualStyleBackColor = true;
        btnRestock.Click += btnRestock_Click;
        //
        // btnRename
        //
        btnRename.Enabled = false;
        btnRename.Location = new Point(436, 12);
        btnRename.Name = "btnRename";
        btnRename.Size = new Size(112, 32);
        btnRename.TabIndex = 4;
        btnRename.Text = "Đổi tên";
        btnRename.UseVisualStyleBackColor = true;
        btnRename.Click += btnRename_Click;
        //
        // btnAddItem
        //
        btnAddItem.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        btnAddItem.Location = new Point(712, 12);
        btnAddItem.Name = "btnAddItem";
        btnAddItem.Size = new Size(156, 32);
        btnAddItem.TabIndex = 5;
        btnAddItem.Text = "+ Thêm mặt hàng";
        btnAddItem.UseVisualStyleBackColor = true;
        btnAddItem.Click += btnAddItem_Click;
        //
        // dgvInventory
        //
        dgvInventory.AllowUserToAddRows = false;
        dgvInventory.AllowUserToDeleteRows = false;
        dgvInventory.AllowUserToResizeRows = false;
        dgvInventory.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        dgvInventory.BackgroundColor = SystemColors.Window;
        dgvInventory.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
        dgvInventory.Columns.AddRange(new DataGridViewColumn[] { colSku, colName, colQuantity, colLastUpdated });
        dgvInventory.Dock = DockStyle.Fill;
        dgvInventory.Location = new Point(0, 48);
        dgvInventory.MultiSelect = false;
        dgvInventory.Name = "dgvInventory";
        dgvInventory.ReadOnly = true;
        dgvInventory.RowHeadersVisible = false;
        dgvInventory.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        dgvInventory.Size = new Size(884, 316);
        dgvInventory.TabIndex = 1;
        dgvInventory.SelectionChanged += dgvInventory_SelectionChanged;
        //
        // colSku
        //
        colSku.FillWeight = 18F;
        colSku.HeaderText = "Mã SKU";
        colSku.Name = "colSku";
        colSku.ReadOnly = true;
        //
        // colName
        //
        colName.FillWeight = 42F;
        colName.HeaderText = "Tên mặt hàng";
        colName.Name = "colName";
        colName.ReadOnly = true;
        //
        // colQuantity
        //
        quantityCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        colQuantity.DefaultCellStyle = quantityCellStyle;
        colQuantity.FillWeight = 15F;
        colQuantity.HeaderText = "Tồn kho";
        colQuantity.Name = "colQuantity";
        colQuantity.ReadOnly = true;
        //
        // colLastUpdated
        //
        colLastUpdated.FillWeight = 25F;
        colLastUpdated.HeaderText = "Cập nhật lần cuối";
        colLastUpdated.Name = "colLastUpdated";
        colLastUpdated.ReadOnly = true;
        //
        // FormMain
        //
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(884, 560);
        Controls.Add(dgvInventory);
        Controls.Add(pnlActions);
        Controls.Add(pnlLog);
        Controls.Add(pnlTopStatus);
        MinimumSize = new Size(780, 480);
        Name = "FormMain";
        StartPosition = FormStartPosition.CenterScreen;
        Text = "Quản lý kho hàng ngoại tuyến";
        Load += FormMain_Load;
        FormClosed += FormMain_FormClosed;
        pnlTopStatus.ResumeLayout(false);
        pnlTopStatus.PerformLayout();
        pnlLog.ResumeLayout(false);
        pnlActions.ResumeLayout(false);
        pnlActions.PerformLayout();
        ((System.ComponentModel.ISupportInitialize)numQuantity).EndInit();
        ((System.ComponentModel.ISupportInitialize)dgvInventory).EndInit();
        ResumeLayout(false);
    }

    #endregion

    private Panel pnlTopStatus;
    private Label lblBranch;
    private Label lblConnectionStatus;
    private Label lblQueueCount;
    private DataGridView dgvInventory;
    private DataGridViewTextBoxColumn colSku;
    private DataGridViewTextBoxColumn colName;
    private DataGridViewTextBoxColumn colQuantity;
    private DataGridViewTextBoxColumn colLastUpdated;
    private Panel pnlActions;
    private Label lblQuantity;
    private NumericUpDown numQuantity;
    private Button btnSell;
    private Button btnRestock;
    private Button btnRename;
    private Button btnAddItem;
    private Panel pnlLog;
    private Label lblLogTitle;
    private ListBox lstLog;
}
