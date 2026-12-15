using NT106.R14._1_Lab06_Nhom4.Forms;
using NT106.R14._1_Lab06_Nhom4.Models;
using Xunit;

namespace NT106.R14._1_Lab06_Nhom4.Tests;

public sealed class FormMainTests
{
    [Fact]
    public void FormMain_ConfiguresDataGridViewAndDockedPanelsProperly()
    {
        StaTestRunner.Run(() =>
        {
            using var service = new FakeInventoryClientService();
            using var form = new FormMain(service);
            form.CreateControl();
            form.PerformLayout();

            var dgv = FindControl<DataGridView>(form, "dgvInventory");
            var pnlTopStatus = FindControl<Panel>(form, "pnlTopStatus");
            var pnlActions = FindControl<Panel>(form, "pnlActions");
            var pnlLog = FindControl<Panel>(form, "pnlLog");

            Assert.True(dgv.ReadOnly);
            Assert.Equal(DataGridViewSelectionMode.FullRowSelect, dgv.SelectionMode);
            Assert.False(dgv.MultiSelect);
            Assert.False(dgv.AllowUserToAddRows);
            Assert.False(dgv.AllowUserToDeleteRows);
            Assert.False(dgv.RowHeadersVisible);
            Assert.Equal(DataGridViewAutoSizeColumnsMode.Fill, dgv.AutoSizeColumnsMode);
            Assert.Equal(4, dgv.Columns.Count);
            Assert.Equal("Mã SKU", dgv.Columns[0].HeaderText);
            Assert.Equal("Tên mặt hàng", dgv.Columns[1].HeaderText);
            Assert.Equal("Tồn kho", dgv.Columns[2].HeaderText);
            Assert.Equal("Cập nhật lần cuối", dgv.Columns[3].HeaderText);

            Assert.Equal(pnlTopStatus.Bottom, dgv.Top);
            Assert.Equal(pnlActions.Top, dgv.Bottom);
            Assert.Equal(pnlLog.Top, pnlActions.Bottom);

            // Verify controls do not overlap at MinimumSize.
            form.Size = form.MinimumSize;
            form.PerformLayout();
            var lblConnectionStatus = FindControl<Label>(form, "lblConnectionStatus");
            var lblQueueCount = FindControl<Label>(form, "lblQueueCount");
            var btnRename = FindControl<Button>(form, "btnRename");
            var btnAddItem = FindControl<Button>(form, "btnAddItem");

            Assert.True(lblConnectionStatus.Right < lblQueueCount.Left);
            Assert.True(btnRename.Right < btnAddItem.Left);
        });
    }

    [Fact]
    public void FormMain_ActionButtonsEnableOnlyWhenRowSelected_AddItemAlwaysEnabled()
    {
        StaTestRunner.Run(() =>
        {
            using var service = new FakeInventoryClientService();
            service.SeedItems(
            [
                new InventoryItem("SKU-100", "But bi", 50, 1, DateTimeOffset.Now)
            ]);

            using var form = new FormMain(service);
            form.Show();
            Application.DoEvents();

            var dgv = FindControl<DataGridView>(form, "dgvInventory");
            var btnSell = FindControl<Button>(form, "btnSell");
            var btnRestock = FindControl<Button>(form, "btnRestock");
            var btnRename = FindControl<Button>(form, "btnRename");
            var btnAddItem = FindControl<Button>(form, "btnAddItem");

            dgv.ClearSelection();
            Application.DoEvents();

            Assert.False(btnSell.Enabled);
            Assert.False(btnRestock.Enabled);
            Assert.False(btnRename.Enabled);
            Assert.True(btnAddItem.Enabled);

            dgv.Rows[0].Selected = true;
            dgv.CurrentCell = dgv.Rows[0].Cells[0];
            Application.DoEvents();

            Assert.True(btnSell.Enabled);
            Assert.True(btnRestock.Enabled);
            Assert.True(btnRename.Enabled);
            Assert.True(btnAddItem.Enabled);

            form.Close();
        });
    }

    [Fact]
    public void FormMain_SellAndRestock_SendSignedDeltas_AndPreserveSelectedSkuAcross20RapidSales()
    {
        StaTestRunner.RunAsync(async () =>
        {
            using var service = new FakeInventoryClientService { IsOnline = false };
            service.SeedItems(
            [
                new InventoryItem("SKU-100", "But bi", 50, 1, DateTimeOffset.Now),
                new InventoryItem("SKU-200", "Thuoc ke", 30, 1, DateTimeOffset.Now)
            ]);

            using var form = new FormMain(service);
            form.Show();
            Application.DoEvents();

            var dgv = FindControl<DataGridView>(form, "dgvInventory");
            var numQuantity = FindControl<NumericUpDown>(form, "numQuantity");

            dgv.ClearSelection();
            dgv.Rows[1].Selected = true;
            dgv.CurrentCell = dgv.Rows[1].Cells[0];
            numQuantity.Value = 1;

            for (int i = 0; i < 20; i++)
            {
                await form.SellSelectedAsync();
            }

            Assert.Equal(20, service.SubmittedDeltas.Count);
            Assert.All(service.SubmittedDeltas, entry =>
            {
                Assert.Equal("SKU-200", entry.Sku);
                Assert.Equal(-1, entry.Delta);
            });
            Assert.Equal("SKU-200", dgv.SelectedRows[0].Cells[0].Value?.ToString());
            Assert.Equal(10, Convert.ToInt32(dgv.SelectedRows[0].Cells[2].Value));

            numQuantity.Value = 5;
            await form.RestockSelectedAsync();

            Assert.Equal(("SKU-200", 5), service.SubmittedDeltas[^1]);
            Assert.Equal("SKU-200", dgv.SelectedRows[0].Cells[0].Value?.ToString());
            Assert.Equal(15, Convert.ToInt32(dgv.SelectedRows[0].Cells[2].Value));

            form.Close();
        });
    }

    [Fact]
    public void FormMain_BackgroundEvents_MarshalSafelyToUiThread()
    {
        StaTestRunner.Run(() =>
        {
            using var service = new FakeInventoryClientService { IsOnline = true };
            using var form = new FormMain(service);
            form.Show();
            Application.DoEvents();

            var lblStatus = FindControl<Label>(form, "lblConnectionStatus");
            var lblQueue = FindControl<Label>(form, "lblQueueCount");
            var dgv = FindControl<DataGridView>(form, "dgvInventory");

            Task background = Task.Run(() =>
            {
                service.RaiseConnectionStatusChanged(false, "Mat ket noi mang");
                service.RaiseQueueCountChanged(5);
                service.RaiseInventoryChanged(
                [
                    new InventoryItem("SKU-100", "But bi", 37, 2, DateTimeOffset.Now)
                ]);
            });
            background.Wait();

            StaTestRunner.PumpUntil(() =>
                lblStatus.Text.Contains("Ngoại tuyến", StringComparison.Ordinal) &&
                lblQueue.Text.Contains("5", StringComparison.Ordinal) &&
                dgv.Rows.Count == 1);

            Assert.Contains("Ngoại tuyến", lblStatus.Text);
            Assert.Contains("5", lblQueue.Text);
            Assert.Equal(37, Convert.ToInt32(dgv.Rows[0].Cells[2].Value));

            form.Close();
        });
    }

    [Fact]
    public void FormMain_NameConflictDetected_ResolvesViaPromptAndWritesAuditLog()
    {
        StaTestRunner.Run(() =>
        {
            using var service = new FakeInventoryClientService { IsOnline = true };
            using var form = new FormMain(service);
            var promptedSkus = new List<string>();
            form.ConflictPromptOverride = args =>
            {
                promptedSkus.Add(args.Sku);
                return args.Sku == "SKU-100"
                    ? NameConflictChoice.KeepLocal
                    : NameConflictChoice.UseServer;
            };

            form.Show();
            Application.DoEvents();

            var lstLog = FindControl<ListBox>(form, "lstLog");

            Task background = Task.Run(() =>
            {
                service.RaiseNameConflict(new NameConflictEventArgs("tx-1", "SKU-100", "But bi xanh", "But bi xanh Thien Long", 2));
                service.RaiseNameConflict(new NameConflictEventArgs("tx-2", "SKU-200", "Thuoc nhua", "Thuoc go", 4));
            });
            background.Wait();

            StaTestRunner.PumpUntil(() => service.SubmittedConflictResolutions.Count == 2);

            Assert.Equal(["SKU-100", "SKU-200"], promptedSkus);
            Assert.Equal(2, service.SubmittedConflictResolutions.Count);
            Assert.Equal(NameConflictChoice.KeepLocal, service.SubmittedConflictResolutions[0].Choice);
            Assert.Equal("But bi xanh", service.SubmittedConflictResolutions[0].ResolvedName);
            Assert.Equal(2, service.SubmittedConflictResolutions[0].ServerVersion);

            Assert.Equal(NameConflictChoice.UseServer, service.SubmittedConflictResolutions[1].Choice);
            Assert.Equal("Thuoc go", service.SubmittedConflictResolutions[1].ResolvedName);
            Assert.Equal(4, service.SubmittedConflictResolutions[1].ServerVersion);

            string fullLog = string.Join(Environment.NewLine, lstLog.Items.Cast<object>().Select(x => x.ToString()));
            Assert.Contains("SKU-100", fullLog);
            Assert.Contains("SKU-200", fullLog);

            form.Close();
        });
    }

    [Fact]
    public void FormMain_RenameAndAddItem_SendBaseVersionAndUpdateGrid()
    {
        StaTestRunner.RunAsync(async () =>
        {
            using var service = new FakeInventoryClientService { IsOnline = true };
            service.SeedItems(
            [
                new InventoryItem("SKU-100", "But bi", 50, 3, DateTimeOffset.Now)
            ]);

            using var form = new FormMain(service);
            form.Show();
            Application.DoEvents();

            var dgv = FindControl<DataGridView>(form, "dgvInventory");
            dgv.Rows[0].Selected = true;
            dgv.CurrentCell = dgv.Rows[0].Cells[0];

            await form.RenameSelectedAsync("But bi xanh");

            Assert.Single(service.SubmittedRenames);
            Assert.Equal(("SKU-100", "But bi xanh", 3), service.SubmittedRenames[0]);
            Assert.Equal("But bi xanh", dgv.Rows[0].Cells[1].Value?.ToString());

            await form.AddNewItemAsync("SKU-300", "Tay chi", 15);

            Assert.Single(service.SubmittedNewItems);
            Assert.Equal(("SKU-300", "Tay chi", 15), service.SubmittedNewItems[0]);
            Assert.Equal(2, dgv.Rows.Count);

            form.Close();
        });
    }

    [Fact]
    public void FormMain_AfterClosing_BackgroundEventsDoNotThrow()
    {
        StaTestRunner.Run(() =>
        {
            using var service = new FakeInventoryClientService { IsOnline = true };
            using var form = new FormMain(service);
            form.Show();
            Application.DoEvents();
            form.Close();
            Application.DoEvents();

            Exception? ex = Record.Exception(() =>
            {
                service.RaiseConnectionStatusChanged(false, "Disconnected after close");
                service.RaiseQueueCountChanged(3);
                service.RaiseInventoryChanged([]);
                service.RaiseActivityLog("Late event");
            });

            Assert.Null(ex);
        });
    }

    [Fact]
    public void AllForms_UseOnlyStandardBuiltInWinFormsControls_AndSupportDesignerParameterlessConstructor()
    {
        StaTestRunner.Run(() =>
        {
            Type[] allowedTypes =
            [
                typeof(Panel),
                typeof(Label),
                typeof(TextBox),
                typeof(Button),
                typeof(DataGridView),
                typeof(NumericUpDown),
                typeof(ListBox)
            ];

            Form[] forms =
            [
                new FormLogin(),
                new FormMain(),
                new FormAddItem(),
                new FormRenameItem(),
                new FormConflict()
            ];

            foreach (Form form in forms)
            {
                using (form)
                {
                    AssertOnlyAllowedControls(form, allowedTypes);
                }
            }
        });
    }

    private static void AssertOnlyAllowedControls(Control parent, Type[] allowedTypes)
    {
        foreach (Control child in parent.Controls)
        {
            Assert.Contains(child.GetType(), allowedTypes);
            if (child is Panel)
            {
                AssertOnlyAllowedControls(child, allowedTypes);
            }
        }
    }

    private static T FindControl<T>(Control root, string name) where T : Control
    {
        Control[] found = root.Controls.Find(name, searchAllChildren: true);
        Assert.Single(found);
        return Assert.IsType<T>(found[0]);
    }
}
