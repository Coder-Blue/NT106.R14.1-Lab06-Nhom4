using System.ComponentModel;
using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;

namespace NT106.R14._1_Lab06_Nhom4.Forms;

public partial class FormMain : Form
{
    private const int MaxLogEntries = 500;
    private static readonly Color OnlineBadgeColor = Color.FromArgb(22, 163, 74);
    private static readonly Color OfflineBadgeColor = Color.FromArgb(220, 38, 38);
    private static readonly Color PendingQueueColor = Color.FromArgb(180, 83, 9);

    private readonly IInventoryClientService? _inventoryService;
    private readonly Queue<NameConflictEventArgs> _pendingConflicts = new();
    private bool _isRefreshingGrid;
    private bool _isShowingConflictDialog;
    private bool? _lastKnownOnlineState;

    public FormMain()
    {
        InitializeComponent();
    }

    public FormMain(IInventoryClientService inventoryService)
        : this()
    {
        _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<NameConflictEventArgs, NameConflictChoice>? ConflictPromptOverride { get; set; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string, string>? ErrorDialogOverride { get; set; }

    private void SubscribeToService()
    {
        if (_inventoryService is null)
        {
            return;
        }

        _inventoryService.InventoryChanged += OnInventoryChanged;
        _inventoryService.ConnectionStatusChanged += OnConnectionStatusChanged;
        _inventoryService.QueueCountChanged += OnQueueCountChanged;
        _inventoryService.NameConflictDetected += OnNameConflictDetected;
        _inventoryService.ActivityLogged += OnActivityLogged;
    }

    private void UnsubscribeFromService()
    {
        if (_inventoryService is null)
        {
            return;
        }

        _inventoryService.InventoryChanged -= OnInventoryChanged;
        _inventoryService.ConnectionStatusChanged -= OnConnectionStatusChanged;
        _inventoryService.QueueCountChanged -= OnQueueCountChanged;
        _inventoryService.NameConflictDetected -= OnNameConflictDetected;
        _inventoryService.ActivityLogged -= OnActivityLogged;
    }

    private void FormMain_Load(object? sender, EventArgs e)
    {
        if (_inventoryService is null)
        {
            UpdateActionButtons();
            return;
        }

        // Subscribe after handle creation so background socket events always have a valid UI handle.
        SubscribeToService();

        lblBranch.Text = $"Chi nhánh: {_inventoryService.BranchId}";
        UpdateConnectionStatus(_inventoryService.IsOnline, reason: null, logChange: false);
        UpdateQueueCount(_inventoryService.PendingQueueCount);
        RefreshInventoryGrid(_inventoryService.GetCurrentItems());

        string initialState = _inventoryService.IsOnline ? "Trực tuyến" : "Ngoại tuyến";
        AppendLog($"Khởi động chi nhánh {_inventoryService.BranchId} ({initialState}).");
    }

    private void FormMain_FormClosed(object? sender, FormClosedEventArgs e)
    {
        UnsubscribeFromService();
    }

    private void dgvInventory_SelectionChanged(object? sender, EventArgs e)
    {
        if (_isRefreshingGrid)
        {
            return;
        }

        UpdateActionButtons();
    }

    private void UpdateActionButtons()
    {
        bool hasSelection = GetSelectedItem() is not null;
        btnSell.Enabled = hasSelection;
        btnRestock.Enabled = hasSelection;
        btnRename.Enabled = hasSelection;
    }

    private async void btnSell_Click(object? sender, EventArgs e)
    {
        await SellSelectedAsync();
    }

    private async void btnRestock_Click(object? sender, EventArgs e)
    {
        await RestockSelectedAsync();
    }

    private async void btnRename_Click(object? sender, EventArgs e)
    {
        InventoryItem? selected = GetSelectedItem();
        if (selected is null)
        {
            return;
        }

        using var dialog = new FormRenameItem(selected.Sku, selected.Name);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await RenameSelectedAsync(dialog.NewName);
        }
    }

    private async void btnAddItem_Click(object? sender, EventArgs e)
    {
        using var dialog = new FormAddItem();
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await AddNewItemAsync(dialog.Sku, dialog.ItemName, dialog.InitialQuantity);
        }
    }

    internal Task SellSelectedAsync()
    {
        int quantity = (int)numQuantity.Value;
        return SubmitStockChangeAsync(-quantity, "Bán hàng", "Không thể thực hiện bán hàng");
    }

    internal Task RestockSelectedAsync()
    {
        int quantity = (int)numQuantity.Value;
        return SubmitStockChangeAsync(quantity, "Nhập thêm", "Không thể nhập thêm hàng");
    }

    private async Task SubmitStockChangeAsync(int delta, string actionLabel, string errorTitle)
    {
        InventoryItem? selected = GetSelectedItem();
        if (selected is null || _inventoryService is null)
        {
            return;
        }

        await ExecuteServiceActionAsync(async () =>
        {
            // Always submit a signed delta, never an absolute stock total.
            await _inventoryService.SubmitStockDeltaAsync(selected.Sku, delta);
            string signedText = delta > 0 ? $"+{delta}" : delta.ToString();
            string suffix = _inventoryService.IsOnline ? "đã gửi đồng bộ" : "đã lưu vào hàng chờ ngoại tuyến";
            AppendLog($"{actionLabel} {selected.Sku} (số lượng {signedText}) - {suffix}.");
        }, errorTitle);
    }

    internal async Task RenameSelectedAsync(string newName)
    {
        InventoryItem? selected = GetSelectedItem();
        if (selected is null || _inventoryService is null)
        {
            return;
        }

        await ExecuteServiceActionAsync(async () =>
        {
            await _inventoryService.RenameItemAsync(selected.Sku, newName, selected.Version);
            string suffix = _inventoryService.IsOnline ? "đã gửi yêu cầu đổi tên" : "đã lưu vào hàng chờ ngoại tuyến";
            AppendLog($"Đổi tên {selected.Sku}: \"{selected.Name}\" -> \"{newName}\" (v{selected.Version}) - {suffix}.");
        }, "Không thể đổi tên mặt hàng");
    }

    internal async Task AddNewItemAsync(string sku, string name, int initialQuantity)
    {
        if (_inventoryService is null)
        {
            return;
        }

        await ExecuteServiceActionAsync(async () =>
        {
            await _inventoryService.AddItemAsync(sku, name, initialQuantity);
            string suffix = _inventoryService.IsOnline ? "đã gửi đồng bộ" : "đã lưu vào hàng chờ ngoại tuyến";
            AppendLog($"Thêm mặt hàng mới {sku} - \"{name}\" (tồn ban đầu: {initialQuantity}) - {suffix}.");
        }, "Không thể thêm mặt hàng mới");
    }

    private async Task ExecuteServiceActionAsync(Func<Task> action, string errorTitle)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppendLog($"Lỗi: {ex.Message}");
            ShowError(ex.Message, errorTitle);
        }
    }

    private void OnInventoryChanged(object? sender, InventoryUpdatedEventArgs e)
    {
        RefreshInventoryGrid(e.Items);
    }

    private void OnConnectionStatusChanged(object? sender, ConnectionStatusChangedEventArgs e)
    {
        UpdateConnectionStatus(e.IsOnline, e.Reason, logChange: true);
    }

    private void OnQueueCountChanged(object? sender, QueueCountChangedEventArgs e)
    {
        UpdateQueueCount(e.PendingQueueCount);
    }

    private void OnNameConflictDetected(object? sender, NameConflictEventArgs e)
    {
        EnqueueConflict(e);
    }

    private void OnActivityLogged(object? sender, ActivityLogEventArgs e)
    {
        AppendLog(e.Message, e.Timestamp);
    }

    private void RefreshInventoryGrid(IReadOnlyList<InventoryItem> items)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => RefreshInventoryGrid(items)));
            return;
        }

        string? selectedSku = GetSelectedSku();
        int firstDisplayedRow = dgvInventory.FirstDisplayedScrollingRowIndex;

        _isRefreshingGrid = true;
        try
        {
            dgvInventory.Rows.Clear();

            DataGridViewRow? rowToReselect = null;
            foreach (InventoryItem item in items)
            {
                int rowIndex = dgvInventory.Rows.Add(
                    item.Sku,
                    item.Name,
                    item.Quantity,
                    item.LastUpdated.ToLocalTime().ToString("HH:mm:ss dd/MM/yyyy"));

                DataGridViewRow row = dgvInventory.Rows[rowIndex];
                row.Tag = item;

                if (selectedSku is not null &&
                    string.Equals(item.Sku, selectedSku, StringComparison.OrdinalIgnoreCase))
                {
                    rowToReselect = row;
                }
            }

            dgvInventory.ClearSelection();
            if (rowToReselect is not null)
            {
                rowToReselect.Selected = true;
                dgvInventory.CurrentCell = rowToReselect.Cells[0];
            }

            if (firstDisplayedRow >= 0 && firstDisplayedRow < dgvInventory.RowCount)
            {
                dgvInventory.FirstDisplayedScrollingRowIndex = firstDisplayedRow;
            }
        }
        finally
        {
            _isRefreshingGrid = false;
            UpdateActionButtons();
        }
    }

    private void UpdateConnectionStatus(bool isOnline, string? reason, bool logChange)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => UpdateConnectionStatus(isOnline, reason, logChange)));
            return;
        }

        lblConnectionStatus.Text = isOnline ? "Trực tuyến" : "Ngoại tuyến";
        lblConnectionStatus.BackColor = isOnline ? OnlineBadgeColor : OfflineBadgeColor;
        lblConnectionStatus.ForeColor = Color.White;

        if (logChange && _lastKnownOnlineState != isOnline)
        {
            string statusText = isOnline ? "Đã kết nối trực tuyến với máy chủ" : "Mất kết nối - chuyển sang chế độ ngoại tuyến";
            string detail = string.IsNullOrWhiteSpace(reason) ? string.Empty : $" ({reason})";
            AppendLog($"{statusText}{detail}.");
        }

        _lastKnownOnlineState = isOnline;
    }

    private void UpdateQueueCount(int pendingQueueCount)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => UpdateQueueCount(pendingQueueCount)));
            return;
        }

        lblQueueCount.Text = $"Hàng chờ: {pendingQueueCount} phiếu";
        lblQueueCount.ForeColor = pendingQueueCount > 0 ? PendingQueueColor : SystemColors.ControlText;
    }

    private void EnqueueConflict(NameConflictEventArgs conflict)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => EnqueueConflict(conflict)));
            return;
        }

        _pendingConflicts.Enqueue(conflict);
        if (!_isShowingConflictDialog)
        {
            _ = ProcessPendingConflictsAsync();
        }
    }

    private async Task ProcessPendingConflictsAsync()
    {
        if (_isShowingConflictDialog || _inventoryService is null)
        {
            return;
        }

        _isShowingConflictDialog = true;
        try
        {
            while (_pendingConflicts.Count > 0 && !IsDisposed && !Disposing)
            {
                NameConflictEventArgs conflict = _pendingConflicts.Dequeue();
                AppendLog(
                    $"Phát hiện xung đột đổi tên {conflict.Sku}: máy này \"{conflict.LocalName}\" vs máy chủ \"{conflict.ServerName}\" (v{conflict.ServerVersion}).");

                NameConflictChoice choice = PromptConflictChoice(conflict);
                string resolvedName = choice == NameConflictChoice.KeepLocal
                    ? conflict.LocalName
                    : conflict.ServerName;

                var resolution = new NameConflictResolution(
                    conflict.TxId,
                    conflict.Sku,
                    choice,
                    resolvedName,
                    conflict.ServerVersion);

                await ExecuteServiceActionAsync(async () =>
                {
                    await _inventoryService.ResolveNameConflictAsync(resolution);
                    string choiceLabel = choice == NameConflictChoice.KeepLocal
                        ? "Giữ tên máy này"
                        : "Dùng tên máy chủ";
                    AppendLog($"Đã xử lý xung đột {conflict.Sku}: {choiceLabel} -> \"{resolvedName}\".");
                }, "Không thể gửi kết quả xử lý xung đột");
            }
        }
        finally
        {
            _isShowingConflictDialog = false;
        }
    }

    private NameConflictChoice PromptConflictChoice(NameConflictEventArgs conflict)
    {
        if (ConflictPromptOverride is not null)
        {
            return ConflictPromptOverride(conflict);
        }

        using var dialog = new FormConflict(
            conflict.Sku,
            conflict.LocalName,
            conflict.ServerName,
            conflict.ServerVersion);

        dialog.ShowDialog(this);
        return dialog.SelectedChoice;
    }

    private void AppendLog(string message, DateTimeOffset? timestamp = null)
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => AppendLog(message, timestamp)));
            return;
        }

        DateTimeOffset time = (timestamp ?? DateTimeOffset.Now).ToLocalTime();
        string formatted = $"[{time:HH:mm:ss}] {message}";

        if (lstLog.Items.Count >= MaxLogEntries)
        {
            lstLog.Items.RemoveAt(0);
        }

        lstLog.Items.Add(formatted);
        if (lstLog.Items.Count > 0)
        {
            lstLog.TopIndex = lstLog.Items.Count - 1;
        }
    }

    private InventoryItem? GetSelectedItem()
    {
        if (dgvInventory.SelectedRows.Count == 0)
        {
            return null;
        }

        return dgvInventory.SelectedRows[0].Tag as InventoryItem;
    }

    private string? GetSelectedSku()
    {
        return GetSelectedItem()?.Sku;
    }

    private void ShowError(string message, string title)
    {
        if (ErrorDialogOverride is not null)
        {
            ErrorDialogOverride(message, title);
            return;
        }

        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
