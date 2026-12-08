using System.Drawing.Drawing2D;

namespace Ets2Painel;

/// Cores e fontes no estilo da interface do ETS2: fundo grafite, destaque amarelo.
static class Theme
{
    public static readonly Color Bg = Color.FromArgb(12, 15, 21);
    public static readonly Color Card = Color.FromArgb(22, 26, 34);
    public static readonly Color Border = Color.FromArgb(42, 48, 61);
    public static readonly Color Input = Color.FromArgb(31, 36, 47);
    public static readonly Color Accent = Color.FromArgb(255, 136, 0);
    public static readonly Color AccentHover = Color.FromArgb(255, 166, 60);
    public static readonly Color Text = Color.FromArgb(240, 242, 246);
    public static readonly Color Muted = Color.FromArgb(138, 147, 163);
    public static readonly Color Bad = Color.FromArgb(229, 72, 77);
    public static readonly Color Good = Color.FromArgb(70, 190, 100);
    public static readonly Color Nav = Color.FromArgb(17, 20, 27);
    public static readonly Color Warn = Color.FromArgb(255, 196, 80);

    public static Font F(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);
    public static Font H(float size) => new("Bahnschrift", size, FontStyle.Bold);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static Button Btn(string text, bool primary = false)
    {
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, AutoSize = true, Cursor = Cursors.Hand,
            BackColor = primary ? Accent : Color.FromArgb(38, 44, 57), ForeColor = primary ? Color.Black : Text,
            Font = primary ? H(13) : F(9.5f), Padding = primary ? new Padding(22, 8, 22, 8) : new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 0, 8, 0),
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = primary ? AccentHover : Color.FromArgb(54, 62, 80);
        return b;
    }

    public static NumBox Num(long max) => new(max);

    // desenhada à mão: a ComboBox padrão fica branca no modo lista
    public static ComboBox Combo()
    {
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Width = 360,
            BackColor = Input, ForeColor = Text, Font = F(10.5f), Margin = new Padding(0, 2, 8, 2),
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 24, Cursor = Cursors.Hand,
        };
        c.DrawItem += (_, e) =>
        {
            bool sel = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using var bg = new SolidBrush(sel ? Color.FromArgb(90, 48, 0) : Input);
            e.Graphics.FillRectangle(bg, e.Bounds);
            if (e.Index >= 0)
                TextRenderer.DrawText(e.Graphics, c.Items[e.Index]!.ToString(), c.Font,
                    new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height), sel ? Accent : Text,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        };
        return c;
    }

    // "chip" liga/desliga (usado no ADR): contorno discreto, amarelo só no texto e na borda quando ligado
    public static CheckBox Chip(string text)
    {
        var dim = Color.FromArgb(66, 36, 0);
        var c = new CheckBox
        {
            Text = text, Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Size = new Size(110, 28),
            BackColor = Input, ForeColor = Muted, Font = F(9), Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 6, 6), TextAlign = ContentAlignment.MiddleCenter,
        };
        c.FlatAppearance.BorderSize = 1;
        c.FlatAppearance.BorderColor = Border;
        c.FlatAppearance.CheckedBackColor = dim;
        c.FlatAppearance.MouseOverBackColor = Color.FromArgb(44, 51, 66);
        c.CheckedChanged += (_, _) =>
        {
            c.ForeColor = c.Checked ? Accent : Muted;
            c.FlatAppearance.BorderColor = c.Checked ? Accent : Border;
            c.FlatAppearance.MouseOverBackColor = c.Checked ? Color.FromArgb(90, 50, 5) : Color.FromArgb(44, 51, 66);
        };
        return c;
    }

    public static Label Lbl(string text, Color? color = null, Font? font = null) => new()
    {
        Text = text, AutoSize = true, ForeColor = color ?? Muted, Font = font ?? F(10),
        Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 14, 6),
    };

    // texto corrido que quebra linha na largura dada
    public static Label Para(string text, int width, Color? color = null, Font? font = null) => new()
    {
        Text = text, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = color ?? Muted, Font = font ?? F(9.5f),
        Margin = new Padding(0, 4, 0, 8),
    };

    public static FlowLayoutPanel Flow(params Control[] cs)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty, BackColor = Color.Transparent };
        f.Controls.AddRange(cs);
        return f;
    }
}

/// Cartão com título amarelo e linhas "rótulo | controle".
sealed class Card : Panel
{
    readonly TableLayoutPanel body = new() { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, BackColor = Color.Transparent };

    public Card(string title)
    {
        BackColor = Theme.Card; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(20, 16, 20, 16); Margin = new Padding(0, 0, 14, 14);
        DoubleBuffered = true;
        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Margin = Padding.Empty, BackColor = Color.Transparent, Location = new Point(Padding.Left, Padding.Top),
        };
        stack.Controls.Add(new Label { Text = title.ToUpperInvariant(), AutoSize = true, Font = Theme.H(12), ForeColor = Theme.Accent, Margin = new Padding(0, 0, 0, 10) });
        stack.Controls.Add(body);
        Controls.Add(stack);
    }

    public void Row(string label, Control c)
    {
        body.Controls.Add(Theme.Lbl(label, Theme.Text));
        body.Controls.Add(c);
    }

    public void Full(Control c)
    {
        body.Controls.Add(c);
        body.SetColumnSpan(c, 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(Theme.Border);
        using var path = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8);
        e.Graphics.DrawPath(pen, path);
        using var bar = new SolidBrush(Theme.Accent);
        e.Graphics.FillRectangle(bar, 0, 18, 3, 22);
    }
}

/// Nível de habilidade como os blocos do jogo: clique para escolher; clicar no nível atual diminui um.
sealed class LevelBar : Control
{
    const int W = 30, H = 18, Gap = 5, Max = 6;
    int value;
    public event Action? Changed;

    public LevelBar()
    {
        DoubleBuffered = true; Cursor = Cursors.Hand; BackColor = Theme.Card;
        Size = new Size(Max * (W + Gap) + 40, H + 4); Margin = new Padding(0, 6, 0, 6);
    }

    public int Value
    {
        get => value;
        set { this.value = Math.Clamp(value, 0, Max); Invalidate(); Changed?.Invoke(); }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < Max; i++)
        {
            var on = i < value;
            var c = on ? (Enabled ? Theme.Accent : Color.FromArgb(120, 70, 20)) : Theme.Input;
            using var b = new SolidBrush(c);
            using var p = Theme.Round(new RectangleF(i * (W + Gap), 2, W, H), 3);
            g.FillPath(b, p);
        }
        TextRenderer.DrawText(g, $"{value}/{Max}", Theme.F(9.5f), new Point(Max * (W + Gap) + 2, 1), Theme.Muted);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (!Enabled || e.X >= Max * (W + Gap)) return;
        int i = e.X / (W + Gap) + 1;
        Value = i == value ? i - 1 : i;
    }

    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
}

/// Interruptor liga/desliga com título e linha de detalhe.
sealed class Toggle : Control
{
    bool on;
    string sub = "";

    public Toggle(string title)
    {
        Text = title; DoubleBuffered = true; Cursor = Cursors.Hand; BackColor = Theme.Card;
        Size = new Size(420, 46); Margin = new Padding(0, 4, 0, 4);
    }

    public bool Checked { get => on; set { on = value; Invalidate(); } }
    public string Sub { get => sub; set { sub = value; Invalidate(); } }
    bool done;
    // já está tudo feito no save: mostra selo verde e não liga mais
    public bool Done { get => done; set { done = value; if (value) on = false; Cursor = value ? Cursors.Default : Cursors.Hand; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (done)
        {
            using (var b = new SolidBrush(Color.FromArgb(25, 50, 30))) using (var p = Theme.Round(new RectangleF(0, 10, 46, 24), 12)) g.FillPath(b, p);
            TextRenderer.DrawText(g, "✓", Theme.F(11, FontStyle.Bold), new Rectangle(0, 10, 46, 24), Theme.Good,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            const string badge = "COMPLETO";
            var bf = Theme.F(8, FontStyle.Bold);
            int bw = TextRenderer.MeasureText(badge, bf).Width + 14;
            var br = new RectangleF(Width - bw - 1, 3, bw, 20);
            using (var b = new SolidBrush(Color.FromArgb(25, 50, 30))) using (var p = Theme.Round(br, 10)) g.FillPath(b, p);
            TextRenderer.DrawText(g, badge, bf, Rectangle.Round(br), Theme.Good, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, Text, Theme.F(10.5f, FontStyle.Bold), new Point(58, 3), Theme.Text);
            TextRenderer.DrawText(g, sub, Theme.F(9), new Point(58, 24), Theme.Muted);
            return;
        }
        var track = on && Enabled ? Theme.Accent : Theme.Input;
        using (var b = new SolidBrush(track)) using (var p = Theme.Round(new RectangleF(0, 10, 46, 24), 12)) g.FillPath(b, p);
        using (var k = new SolidBrush(on && Enabled ? Color.Black : Color.FromArgb(150, 150, 150)))
            g.FillEllipse(k, on ? 25 : 3, 13, 18, 18);
        TextRenderer.DrawText(g, Text, Theme.F(10.5f, FontStyle.Bold), new Point(58, 3), Enabled ? Theme.Text : Theme.Muted);
        TextRenderer.DrawText(g, sub, Theme.F(9), new Point(58, 24), Theme.Muted);
    }

    protected override void OnClick(EventArgs e) { if (Enabled && !done) Checked = !Checked; base.OnClick(e); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
}

/// Campo numérico escuro com separador de milhar (substitui o NumericUpDown, que tem setas brancas).
sealed class NumBox : Panel
{
    readonly TextBox box = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Text, Font = Theme.F(13) };
    public long Maximum { get; }

    public NumBox(long max)
    {
        Maximum = max; BackColor = Theme.Input; DoubleBuffered = true; Cursor = Cursors.IBeam;
        Size = new Size(210, box.PreferredHeight + 14); Margin = new Padding(0, 2, 8, 2);
        box.SetBounds(10, 7, Width - 20, box.PreferredHeight);
        box.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        Controls.Add(box);
        box.KeyPress += (_, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
        box.Leave += (_, _) => { Value = Value; Invalidate(); };
        box.Enter += (_, _) => Invalidate();
        Click += (_, _) => box.Focus();
        Value = 0;
    }

    public long Value
    {
        get
        {
            var d = new string(box.Text.Where(char.IsDigit).ToArray());
            if (d.Length == 0) return 0;
            return long.TryParse(d, out var v) ? Math.Min(v, Maximum) : Maximum;
        }
        set => box.Text = Math.Clamp(value, 0, Maximum).ToString("N0");
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var pen = new Pen(box.Focused ? Theme.Accent : Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        box.ForeColor = Enabled ? Theme.Text : Theme.Muted;
    }
}

/// Bloco de resumo do save no topo (rótulo pequeno + valor grande).
sealed class Stat : Control
{
    string value = "—";

    public Stat(string title)
    {
        Text = title; DoubleBuffered = true; BackColor = Theme.Bg;
        Size = new Size(230, 66); Margin = new Padding(0, 0, 12, 14);
    }

    public string Value { get => value; set { this.value = value; Invalidate(); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(Theme.Card)) using (var p = Theme.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 8))
        {
            g.FillPath(b, p);
            using var pen = new Pen(Theme.Border); g.DrawPath(pen, p);
        }
        using (var bar = new SolidBrush(Theme.Accent)) g.FillRectangle(bar, 0, 14, 3, Height - 28);
        TextRenderer.DrawText(g, Text.ToUpperInvariant(), Theme.F(8, FontStyle.Bold), new Point(16, 10), Theme.Muted);
        TextRenderer.DrawText(g, value, Theme.H(16), new Point(14, 28), Theme.Text);
    }
}

/// Item do menu lateral: ícone + nome, barra laranja no selecionado e ponto quando a seção tem mudança pendente.
sealed class NavButton : Control
{
    readonly string icon;
    bool selected, badge, hover;

    public NavButton(string icon, string text)
    {
        this.icon = icon; Text = text; DoubleBuffered = true; Cursor = Cursors.Hand;
        BackColor = Theme.Nav; Size = new Size(212, 42); Margin = new Padding(0, 0, 0, 2);
    }

    public bool Selected { get => selected; set { selected = value; Invalidate(); } }
    public bool Badge { get => badge; set { if (badge != value) { badge = value; Invalidate(); } } }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        if (selected || hover)
            using (var b = new SolidBrush(selected ? Color.FromArgb(34, 39, 51) : Color.FromArgb(26, 30, 40)))
            using (var p = Theme.Round(new RectangleF(8, 2, Width - 16, Height - 4), 6)) g.FillPath(b, p);
        if (selected) using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 8, 10, 3, Height - 20);
        var fg = selected ? Theme.Text : Color.FromArgb(190, 196, 208);
        TextRenderer.DrawText(g, icon, Theme.F(12), new Rectangle(20, 0, 30, Height), selected ? Theme.Accent : Theme.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, Text, Theme.F(10.5f, selected ? FontStyle.Bold : FontStyle.Regular), new Rectangle(56, 0, Width - 80, Height), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        if (badge) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Width - 28, Height / 2 - 4, 8, 8);
    }
}
