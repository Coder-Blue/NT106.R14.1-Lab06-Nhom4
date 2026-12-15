using NT106.R14._1_Lab06_Nhom4.Forms;
using NT106.R14._1_Lab06_Nhom4.Services;

namespace NT106.R14._1_Lab06_Nhom4;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        var configStore = new ClientConfigStore();

        // TODO(F2): Replace PlaceholderInventoryClientService with the real TCP + disk outbox IInventoryClientService implementation.
        using IInventoryClientService inventoryService = new PlaceholderInventoryClientService();

        using var loginForm = new FormLogin(inventoryService, configStore);
        if (loginForm.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        using var mainForm = new FormMain(inventoryService);
        Application.Run(mainForm);
    }
}
