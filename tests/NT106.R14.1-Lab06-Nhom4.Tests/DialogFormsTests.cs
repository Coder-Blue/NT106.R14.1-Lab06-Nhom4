using NT106.R14._1_Lab06_Nhom4.Forms;
using NT106.R14._1_Lab06_Nhom4.Models;
using NT106.R14._1_Lab06_Nhom4.Services;
using Xunit;

namespace NT106.R14._1_Lab06_Nhom4.Tests;

public sealed class DialogFormsTests
{
    [Fact]
    public void FormLogin_DoesNotHardcodeLocalhost_AndDefaultsPortTo9000()
    {
        StaTestRunner.Run(() =>
        {
            string missingConfig = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json");
            using var service = new FakeInventoryClientService();
            using var form = new FormLogin(service, new ClientConfigStore(missingConfig));

            var txtServerIp = FindControl<TextBox>(form, "txtServerIp");
            var txtPort = FindControl<TextBox>(form, "txtPort");
            var txtBranchId = FindControl<TextBox>(form, "txtBranchId");

            Assert.Equal(string.Empty, txtServerIp.Text);
            Assert.NotEqual("127.0.0.1", txtServerIp.Text);
            Assert.Equal("9000", txtPort.Text);
            Assert.Equal(string.Empty, txtBranchId.Text);
        });
    }

    [Fact]
    public void FormLogin_TryConnectAsync_RejectsEmptyServerIp()
    {
        StaTestRunner.RunAsync(async () =>
        {
            string missingConfig = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json");
            using var service = new FakeInventoryClientService();
            using var form = new FormLogin(service, new ClientConfigStore(missingConfig));
            string? shownError = null;
            form.ErrorDialogOverride = (message, _) => shownError = message;

            FindControl<TextBox>(form, "txtServerIp").Text = "";
            FindControl<TextBox>(form, "txtPort").Text = "9000";
            FindControl<TextBox>(form, "txtBranchId").Text = "BRANCH_A";

            bool ok = await form.TryConnectAsync();

            Assert.False(ok);
            Assert.NotNull(shownError);
            Assert.Null(service.LastConnectConfig);
        });
    }

    [Fact]
    public void FormLogin_TryConnectAsync_WithValidLanInputs_ConnectsAndSavesConfig()
    {
        StaTestRunner.RunAsync(async () =>
        {
            string tempDir = Path.Combine(Path.GetTempPath(), $"login-test-{Guid.NewGuid():N}");
            Directory.CreateDirectory(tempDir);
            try
            {
                string configPath = Path.Combine(tempDir, "config.json");
                var configStore = new ClientConfigStore(configPath);
                using var service = new FakeInventoryClientService();
                using var form = new FormLogin(service, configStore);

                FindControl<TextBox>(form, "txtServerIp").Text = "192.168.1.50";
                FindControl<TextBox>(form, "txtPort").Text = "9000";
                FindControl<TextBox>(form, "txtBranchId").Text = "BRANCH_B";

                bool ok = await form.TryConnectAsync();

                Assert.True(ok);
                Assert.Equal(new ConnectionConfig("192.168.1.50", 9000, "BRANCH_B"), form.SelectedConfig);
                Assert.Equal(new ConnectionConfig("192.168.1.50", 9000, "BRANCH_B"), service.LastConnectConfig);
                Assert.Equal(new ConnectionConfig("192.168.1.50", 9000, "BRANCH_B"), configStore.Load());
            }
            finally
            {
                Directory.Delete(tempDir, recursive: true);
            }
        });
    }

    [Fact]
    public void FormAddItem_ValidatesRequiredFields_AndCapturesValues()
    {
        StaTestRunner.Run(() =>
        {
            using var form = new FormAddItem();
            string? shownError = null;
            form.ErrorDialogOverride = (message, _) => shownError = message;

            Assert.False(form.TryValidateAndAccept());
            Assert.NotNull(shownError);

            FindControl<TextBox>(form, "txtSku").Text = "SKU-200";
            FindControl<TextBox>(form, "txtItemName").Text = "Vo ghi chep";
            FindControl<NumericUpDown>(form, "numInitialQuantity").Value = 25;

            Assert.True(form.TryValidateAndAccept());
            Assert.Equal("SKU-200", form.Sku);
            Assert.Equal("Vo ghi chep", form.ItemName);
            Assert.Equal(25, form.InitialQuantity);
        });
    }

    [Fact]
    public void FormRenameItem_PrefillsCurrentName_AndRejectsUnchangedName()
    {
        StaTestRunner.Run(() =>
        {
            using var form = new FormRenameItem("SKU-100", "But bi");
            string? shownError = null;
            form.ErrorDialogOverride = (message, _) => shownError = message;

            var txtSku = FindControl<TextBox>(form, "txtSku");
            var txtNewName = FindControl<TextBox>(form, "txtNewName");

            Assert.True(txtSku.ReadOnly);
            Assert.Equal("SKU-100", txtSku.Text);
            Assert.Equal("But bi", txtNewName.Text);
            Assert.False(form.TryValidateAndAccept());
            Assert.NotNull(shownError);

            txtNewName.Text = "But bi xanh";
            Assert.True(form.TryValidateAndAccept());
            Assert.Equal("But bi xanh", form.NewName);
        });
    }

    [Fact]
    public void FormConflict_DisplaysBothNames_AndSetsSelectedChoiceOnButtonClick()
    {
        StaTestRunner.Run(() =>
        {
            using (var formKeepLocal = new FormConflict("SKU-100", "But bi xanh", "But bi xanh Thien Long", 2))
            {
                formKeepLocal.Show();
                Application.DoEvents();

                Assert.Equal("SKU-100", FindControl<TextBox>(formKeepLocal, "txtSku").Text);
                Assert.Equal("But bi xanh", FindControl<TextBox>(formKeepLocal, "txtLocalName").Text);
                Assert.Equal("But bi xanh Thien Long", FindControl<TextBox>(formKeepLocal, "txtServerName").Text);

                FindControl<Button>(formKeepLocal, "btnKeepLocal").PerformClick();
                Assert.Equal(NameConflictChoice.KeepLocal, formKeepLocal.SelectedChoice);
            }

            using (var formUseServer = new FormConflict("SKU-100", "But bi xanh", "But bi xanh Thien Long", 2))
            {
                formUseServer.Show();
                Application.DoEvents();

                FindControl<Button>(formUseServer, "btnUseServer").PerformClick();
                Assert.Equal(NameConflictChoice.UseServer, formUseServer.SelectedChoice);
            }
        });
    }

    private static T FindControl<T>(Control root, string name) where T : Control
    {
        Control[] found = root.Controls.Find(name, searchAllChildren: true);
        Assert.Single(found);
        return Assert.IsType<T>(found[0]);
    }
}
