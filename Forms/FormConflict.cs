using NT106.R14._1_Lab06_Nhom4.Models;

namespace NT106.R14._1_Lab06_Nhom4.Forms;

public partial class FormConflict : Form
{
    public FormConflict()
    {
        InitializeComponent();
    }

    public FormConflict(string sku, string localName, string serverName, int serverVersion)
        : this()
    {
        txtSku.Text = sku ?? string.Empty;
        txtLocalName.Text = localName ?? string.Empty;
        txtServerName.Text = serverName ?? string.Empty;
        lblServerVersion.Text = $"Phiên bản máy chủ hiện tại: v{serverVersion}";
    }

    public NameConflictChoice SelectedChoice { get; private set; } = NameConflictChoice.UseServer;

    private void btnKeepLocal_Click(object? sender, EventArgs e)
    {
        SelectedChoice = NameConflictChoice.KeepLocal;
        DialogResult = DialogResult.OK;
        Close();
    }

    private void btnUseServer_Click(object? sender, EventArgs e)
    {
        SelectedChoice = NameConflictChoice.UseServer;
        DialogResult = DialogResult.OK;
        Close();
    }
}
