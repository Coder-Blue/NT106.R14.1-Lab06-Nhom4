using System.ComponentModel;

namespace NT106.R14._1_Lab06_Nhom4.Forms;

public partial class FormAddItem : Form
{
    public FormAddItem()
    {
        InitializeComponent();
    }

    public string Sku => txtSku.Text.Trim();

    public string ItemName => txtItemName.Text.Trim();

    public int InitialQuantity => (int)numInitialQuantity.Value;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string, string>? ErrorDialogOverride { get; set; }

    private void btnSave_Click(object? sender, EventArgs e)
    {
        if (TryValidateAndAccept())
        {
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    private void btnCancel_Click(object? sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    internal bool TryValidateAndAccept()
    {
        if (string.IsNullOrWhiteSpace(txtSku.Text))
        {
            ShowError("Vui lòng nhập mã SKU.", "Thiếu thông tin");
            txtSku.Focus();
            return false;
        }

        if (string.IsNullOrWhiteSpace(txtItemName.Text))
        {
            ShowError("Vui lòng nhập tên mặt hàng.", "Thiếu thông tin");
            txtItemName.Focus();
            return false;
        }

        return true;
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
