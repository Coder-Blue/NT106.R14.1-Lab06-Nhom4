using System.ComponentModel;
using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;

namespace NT106.R14._1_Lab06_Nhom4.Forms;

public partial class FormLogin : Form
{
    private readonly IInventoryClientService? _inventoryService;
    private readonly ClientConfigStore? _configStore;

    public FormLogin()
    {
        InitializeComponent();
    }

    public FormLogin(IInventoryClientService inventoryService, ClientConfigStore? configStore = null)
        : this()
    {
        _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
        _configStore = configStore;
        LoadSavedConfig();
    }

    public ConnectionConfig? SelectedConfig { get; private set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string, string>? ErrorDialogOverride { get; set; }

    private void LoadSavedConfig()
    {
        ConnectionConfig? saved = _configStore?.Load();
        if (saved is null)
        {
            txtPort.Text = ClientConfigStore.DefaultPort.ToString();
            return;
        }

        txtServerIp.Text = saved.ServerIp;
        txtPort.Text = saved.Port.ToString();
        txtBranchId.Text = saved.BranchId;
    }

    private async void btnConnect_Click(object? sender, EventArgs e)
    {
        try
        {
            bool connected = await TryConnectAsync();
            if (connected)
            {
                DialogResult = DialogResult.OK;
                Close();
            }
        }
        catch (Exception ex)
        {
            ShowError($"Không thể kết nối máy chủ: {ex.Message}", "Lỗi kết nối");
        }
    }

    private void btnExit_Click(object? sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    internal async Task<bool> TryConnectAsync()
    {
        string serverIp = txtServerIp.Text.Trim();
        if (string.IsNullOrWhiteSpace(serverIp))
        {
            ShowError("Vui lòng nhập địa chỉ IP máy chủ trong mạng LAN.", "Thiếu thông tin");
            txtServerIp.Focus();
            return false;
        }

        if (!int.TryParse(txtPort.Text.Trim(), out int port) || port is < 1 or > 65535)
        {
            ShowError("Cổng kết nối phải là số nguyên từ 1 đến 65535.", "Thông tin không hợp lệ");
            txtPort.Focus();
            return false;
        }

        string branchId = txtBranchId.Text.Trim();
        if (string.IsNullOrWhiteSpace(branchId))
        {
            ShowError("Vui lòng nhập tên chi nhánh (ví dụ: BRANCH_A).", "Thiếu thông tin");
            txtBranchId.Focus();
            return false;
        }

        var config = new ConnectionConfig(serverIp, port, branchId);
        if (_inventoryService is null)
        {
            SelectedConfig = config;
            return true;
        }

        SetBusy(true, "Đang kết nối và đồng bộ dữ liệu ban đầu...");
        try
        {
            ConnectResult result = await _inventoryService.ConnectAsync(config);
            if (!result.IsSuccess)
            {
                ShowError(result.ErrorMessage ?? "Kết nối đến máy chủ thất bại.", "Lỗi kết nối");
                return false;
            }

            SelectedConfig = config;
            _configStore?.Save(config);
            return true;
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private void SetBusy(bool isBusy, string statusText)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        txtServerIp.Enabled = !isBusy;
        txtPort.Enabled = !isBusy;
        txtBranchId.Enabled = !isBusy;
        btnConnect.Enabled = !isBusy;
        lblStatus.Text = statusText;
    }

    private void ShowError(string message, string title)
    {
        if (ErrorDialogOverride is not null)
        {
            ErrorDialogOverride(message, title);
            return;
        }

        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
