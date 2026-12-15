# F3 UI integration guide (F2 client core)

> Integrated state: F3 now talks to F2 through
> `Services/SyncEngineInventoryClientService.cs` (`IInventoryClientService`);
> `Program.cs` composes it. The snippets below remain the direct backend API
> reference for future screens/tests.

This guide shows how Member 3 (F3) wires the F2 client backend into
`Form1.cs`. The backend lives in the `Client/` folder under namespace
`NT106.R14._1_Lab06_Nhom4.Client`. Keep layout, copy, dialogs, and
marshalling in the WinForms layer; keep stock arithmetic, queue persistence,
socket I/O, and conflict detection in the backend.

## Files and responsibilities

| File | Responsibility |
| --- | --- |
| `Client/Models.cs` | `ClientConfig`, `Product`, `OutboxItem`, `TcpEnvelope`, `NameConflict`, protocol constants |
| `Client/LocalStore.cs` | Crash-safe `products.json` and `outbox.json` persistence |
| `Client/TcpSyncClient.cs` | Raw LAN TCP socket, newline JSON framing, PING/PONG, reconnect |
| `Client/SyncEngine.cs` | Offline queue, FIFO flush, snapshot/bootstrap, conflict event, MockMode |

## Wiring in Form1

Add the namespace import and keep one engine instance for the lifetime of the
form. Initialize it in `Load` or the constructor after `InitializeComponent()`,
and dispose it when the form closes.

```csharp
using NT106.R14._1_Lab06_Nhom4.Client;

public partial class Form1 : Form
{
    private readonly SyncEngine _syncEngine = new();

    public Form1()
    {
        InitializeComponent();
    }
}
```

Load `config.json` to prefill the connection fields. Never prefill
`127.0.0.1` or `localhost`; ask for the server LAN IPv4 address, port, and
branch id.

```csharp
private void Form1_Load(object? sender, EventArgs e)
{
    ClientConfig config = ClientConfig.Load();
    txtServerIp.Text = config.ServerIp;
    txtServerPort.Text = config.ServerPort.ToString();
    txtBranchId.Text = config.BranchId;
    RenderProducts(_syncEngine.GetProducts());
}

private async void Form1_FormClosing(object? sender, FormClosingEventArgs e)
{
    await _syncEngine.StopAsync();

}
```

Prefer awaiting `StopAsync` in an `async void FormClosing` handler with
`e.Cancel = true` while shutdown completes if the UI must not block. Do not
call blocking socket code on the UI thread.

## Subscribe to backend events

Event handlers run on a background thread and are delivered in order. Use
`Control.InvokeAsync` (preferred) or `BeginInvoke`; never touch controls
directly from these callbacks.

```csharp
private void SubscribeEvents()
{
    _syncEngine.OnConnectionStatusChanged += isOnline =>
    {
        BeginInvoke(() =>
        {
            lblStatus.Text = isOnline ? "Trực tuyến" : "Ngoại tuyến";
            lblStatus.ForeColor = isOnline ? Color.ForestGreen : Color.Firebrick;
        });
    };

    _syncEngine.OnProductsUpdated += products =>
    {
        BeginInvoke(() => RenderProducts(products));
    };

    _syncEngine.OnSyncLog += message =>
    {
        BeginInvoke(() => lstLog.Items.Add(message));
    };

    _syncEngine.OnNameConflict += conflict =>
    {
        BeginInvoke(() => ResolveNameConflict(conflict));
    };
}
```

Use a `BindingList<Product>` or clear/refill the `DataGridView` inside
`RenderProducts`. Set `DataGridView.AutoGenerateColumns = true` or define
columns for `Sku`, `Name`, `Qty`, `Version`.

```csharp
private void RenderProducts(IReadOnlyList<Product> products)
{
    dgvInventory.DataSource = null;
    dgvInventory.DataSource = products.ToList();
}
```

## Start the backend

The Start button saves the LAN configuration and starts the connection and
sync loops in the background. It returns immediately; the UI stays usable
while offline.

```csharp
private void btnStart_Click(object? sender, EventArgs e)
{
    if (!int.TryParse(txtServerPort.Text, out int port))
    {
        MessageBox.Show("Cổng không hợp lệ.", "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return;
    }

    try
    {
        _syncEngine.Start(txtServerIp.Text, port, txtBranchId.Text);
    }
    catch (ArgumentException ex)
    {
        MessageBox.Show("Cấu hình máy chủ không hợp lệ. Vui lòng kiểm tra IP, cổng và mã chi nhánh.", "Cấu hình không hợp lệ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
```

For UI testing before the F1 LAN server is ready, set
`_syncEngine.MockMode = true` before calling `Start`. MockMode uses no
network sockets and seeds `SKU-100` (`But bi`, 50, version 1) only when the
local store is empty.

```csharp
_syncEngine.MockMode = true; // remove or set false when F1 server is available
_syncEngine.Start(txtServerIp.Text, port, txtBranchId.Text);
```

## Selling, importing, and renaming

Buttons delegate to the engine. Stock changes are signed deltas, never
absolute totals. The engine updates the local cache immediately, persists
the outbox, and syncs when online.

```csharp
private void btnSell_Click(object? sender, EventArgs e)
{
    if (dgvInventory.CurrentRow?.DataBoundItem is not Product product)
    {
        return;
    }

    try
    {
        _syncEngine.EnqueueInventoryDelta(product.Sku, -1);
    }
    catch (Exception ex) when (ex is KeyNotFoundException or ArgumentException)
    {
        MessageBox.Show("Không thể bán mặt hàng đã chọn. Vui lòng thử lại.", "Không thể bán", MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}

private void btnImport_Click(object? sender, EventArgs e)
{
    if (dgvInventory.CurrentRow?.DataBoundItem is not Product product)
    {
        return;
    }

    _syncEngine.EnqueueInventoryDelta(product.Sku, 10);
}

private void btnRename_Click(object? sender, EventArgs e)
{
    if (dgvInventory.CurrentRow?.DataBoundItem is not Product product)
    {
        return;
    }

    string? newName = PromptForText("Tên sản phẩm mới", "Đổi tên", product.Name);
    if (string.IsNullOrWhiteSpace(newName))
    {
        return;
    }

    _syncEngine.EnqueueRename(product.Sku, newName);
}
```

`OnProductsUpdated` fires after each optimistic local edit, snapshot, and
broadcast, so `Enqueue*` click handlers do not need to refresh the grid
manually.

## Rename conflict handling (D4)

The published rule is never silent: when the server reports a version
mismatch through `CONFLICT_NAME`, the engine removes the conflicted outbox
item, adopts the server name/version as truth, logs the conflict through
`OnSyncLog`, and raises `OnNameConflict`. F3 must show both names and let the
user choose explicitly.

```csharp
private void ResolveNameConflict(NameConflict conflict)
{
    DialogResult keepLocal = MessageBox.Show(
        $"Xung đột tên cho {conflict.Sku}.\n" +
        $"Tên cục bộ: {conflict.LocalName}\n" +
        $"Tên máy chủ: {conflict.ServerName} (phiên bản {conflict.ServerVersion})\n" +
        "Chọn Có để giữ tên cục bộ, Không để giữ tên máy chủ.",
        "Xung đột tên sản phẩm",
        MessageBoxButtons.YesNo,
        MessageBoxIcon.Warning);

    if (keepLocal == DialogResult.Yes)
    {
        // Re-enqueue the local name against the current server version.
        _syncEngine.EnqueueRename(conflict.Sku, conflict.LocalName);
    }

    lstLog.Items.Add(
        $"Xử lý xung đột {conflict.Sku}: " +
        (keepLocal == DialogResult.Yes ? "giữ tên cục bộ" : "giữ tên máy chủ"));
}
```

If the user keeps the local name, `EnqueueRename` uses the server version now
present in local state so the follow-up rename succeeds and broadcasts to
peers. The server name is already adopted in local state when the user keeps
the server name. Record the user's choice in the visible log to preserve an
audit trace.

## Validation checklist for F3

- Status label changes to `Ngoại tuyến` within 5 seconds after network loss
  and still allows selling.
- Selling works while offline and updates the grid immediately.
- `DataGridView` updates without a manual refresh when peers broadcast.
- Rename conflict dialog always appears or logs a documented resolution.
- Fresh client with empty local data loads the full snapshot on connect.
- Config fields accept LAN server IPv4, port, and unique branch id; no
  localhost default is hardcoded.
