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
        using IInventoryClientService inventoryService = new SyncEngineInventoryClientService();

        using var loginForm = new FormLogin(inventoryService, configStore);
        if (loginForm.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        using var mainForm = new FormMain(inventoryService);
        Application.Run(mainForm);
    }
}
