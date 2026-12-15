using System.ComponentModel;

namespace NT106.R14._1_Lab06_Nhom4.Forms;

public partial class FormRenameItem : Form
{
    private readonly string _currentName = string.Empty;

    public FormRenameItem()
    {
        InitializeComponent();
    }

    public FormRenameItem(string sku, string currentName)
        : this()
    {
        _currentName = currentName ?? string.Empty;
        txtSku.Text = sku ?? string.Empty;
        txtNewName.Text = _currentName;
        txtNewName.SelectAll();
    }

    public string Sku => txtSku.Text.Trim();

    public string NewName => txtNewName.Text.Trim();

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
        string trimmed = txtNewName.Text.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ShowError("Vui lòng nhập tên mới cho mặt hàng.", "Thiếu thông tin");
            txtNewName.Focus();
            return false;
        }

        if (string.Equals(trimmed, _currentName.Trim(), StringComparison.Ordinal))
        {
            ShowError("Tên mới phải khác tên hiện tại.", "Không có thay đổi");
            txtNewName.Focus();
            txtNewName.SelectAll();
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
