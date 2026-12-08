namespace Ets2Painel;

/// Janela para escolher quais garagens comprar e de que tamanho.
sealed class GaragesDialog : Form
{
    readonly CheckedListBox list = new()
    {
        Width = 380, Height = 360, CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false,
        BackColor = Theme.Input, ForeColor = Theme.Text, Font = Theme.F(10.5f), MultiColumn = false,
    };
    readonly ComboBox size = Theme.Combo();
    readonly Label count = Theme.Lbl("", Theme.Muted, Theme.F(9.5f));

    public List<string> Selected { get; private set; } = new();
    public int Status { get; private set; }

    public GaragesDialog(IEnumerable<string> available, IEnumerable<string> selected, int status)
    {
        Text = "Comprar garagens à distância";
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(10);
        FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20);

        var sel = selected.ToHashSet();
        foreach (var c in available.OrderBy(Pretty)) list.Items.Add(new City(c), sel.Contains(c));
        list.ItemCheck += (_, _) => BeginInvoke(UpdateCount);

        foreach (var g in SaveFile.GarageSizes) size.Items.Add($"{g.name} ({g.slots} {(g.slots == 1 ? "vaga" : "vagas")})");
        size.SelectedIndex = Math.Max(0, Array.FindIndex(SaveFile.GarageSizes, g => g.status == status));
        size.Width = 220;

        var all = Theme.Btn("Marcar todas");
        all.Click += (_, _) => SetAll(true);
        var none = Theme.Btn("Desmarcar");
        none.Click += (_, _) => SetAll(false);
        var ok = Theme.Btn("CONFIRMAR", primary: true);
        ok.Font = Theme.H(11);
        ok.Click += (_, _) =>
        {
            Selected = list.CheckedItems.Cast<City>().Select(c => c.Id).ToList();
            Status = SaveFile.GarageSizes[size.SelectedIndex].status;
            DialogResult = DialogResult.OK;
        };
        var cancel = Theme.Btn("Cancelar");
        cancel.Click += (_, _) => DialogResult = DialogResult.Cancel;
        CancelButton = cancel;

        var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, Location = new Point(20, 16) };
        stack.Controls.Add(new Label { Text = "GARAGENS DISPONÍVEIS", AutoSize = true, Font = Theme.H(12), ForeColor = Theme.Accent, Margin = new Padding(0, 0, 0, 4) });
        stack.Controls.Add(Theme.Lbl("Marque as cidades onde quer ter garagem. As que já são suas não aparecem.", Theme.Muted, Theme.F(9.5f)));
        stack.Controls.Add(Theme.Flow(all, none, count));
        stack.Controls.Add(list);
        stack.Controls.Add(Theme.Flow(Theme.Lbl("Tamanho", Theme.Text), size));
        stack.Controls.Add(Theme.Flow(ok, cancel));
        list.Margin = new Padding(0, 8, 0, 10);
        Controls.Add(stack);
        UpdateCount();
    }

    void SetAll(bool on)
    {
        for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, on);
        UpdateCount();
    }

    void UpdateCount() => count.Text = $"{list.CheckedItems.Count} de {list.Items.Count} marcadas";

    // "koln" → "Koln", "la_rochelle" → "La Rochelle"
    public static string Pretty(string id) =>
        string.Join(' ', id.Split('_').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));

    sealed record City(string Id) { public override string ToString() => Pretty(Id); }
}
