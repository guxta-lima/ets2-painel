using System.Drawing.Drawing2D;

namespace Ets2Painel;

/// Faixa do topo: estrada em perspectiva, carreta laranja e o nome do painel.
sealed class Banner : Panel
{
    readonly Image? logo;

    public Banner(Image? logo)
    {
        this.logo = logo;
        DoubleBuffered = true; BackColor = Theme.Bg;
        Height = 132; Margin = new Padding(0, 0, 14, 14);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var clip = Theme.Round(r, 10);

        // fundo: grafite → âmbar queimado, como pôr do sol na estrada
        using (var bg = new LinearGradientBrush(r, Color.FromArgb(20, 24, 33), Color.FromArgb(92, 44, 6), 0f))
        {
            bg.InterpolationColors = new ColorBlend
            {
                Colors = new[] { Color.FromArgb(20, 24, 33), Color.FromArgb(24, 27, 36), Color.FromArgb(70, 36, 10), Color.FromArgb(120, 58, 4) },
                Positions = new[] { 0f, 0.45f, 0.8f, 1f },
            };
            g.FillPath(bg, clip);
        }
        g.SetClip(clip);

        // asfalto e faixas tracejadas
        float roadY = Height - 26;
        using (var asphalt = new SolidBrush(Color.FromArgb(150, 10, 12, 16))) g.FillRectangle(asphalt, 0, roadY, Width, Height - roadY);
        using (var lane = new SolidBrush(Color.FromArgb(200, 255, 200, 90)))
            for (float x = Width * 0.42f; x < Width; x += 46) g.FillRectangle(lane, x, roadY + 12, 26, 3);

        // carreta à direita, apoiada na estrada
        float tw = Math.Min(380, Width * 0.38f), th = tw * 110 / 400;
        if (Width >= 800) Truck.Draw(g, new RectangleF(Width - tw - 26, roadY - th + 12, tw, th)); // estreito: o texto ocupa o espaço
        g.ResetClip();

        using (var pen = new Pen(Theme.Border)) g.DrawPath(pen, clip);

        // logo + título
        if (logo != null) g.DrawImage(logo, 22, 24, 62, 62);
        var big = Theme.H(28);
        var w1 = TextRenderer.MeasureText(g, "PAINEL ", big, Size.Empty, TextFormatFlags.NoPadding).Width;
        TextRenderer.DrawText(g, "PAINEL ", big, new Point(98, 20), Theme.Text, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "CHEAT", big, new Point(98 + w1, 20), Theme.Accent, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "EURO TRUCK SIMULATOR 2", Theme.F(9, FontStyle.Bold), new Point(100, 66), Theme.AccentHover, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, "Dinheiro, XP, habilidades, mapa e garagens direto no seu save", Theme.F(9.5f), new Point(100, 86), Theme.Muted, TextFormatFlags.NoPadding);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Invalidate(); }
}

/// Cavalo-mecânico europeu (cabine sobre o motor) com semirreboque, de perfil, virado para a esquerda.
static class Truck
{
    public static void Draw(Graphics g, RectangleF r)
    {
        var st = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 400f, r.Height / 110f);

        var dark = Color.FromArgb(16, 18, 24);
        using var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0));
        g.FillEllipse(shadow, 6, 92, 392, 14);

        // semirreboque
        using (var body = new LinearGradientBrush(new RectangleF(118, 6, 280, 76), Color.FromArgb(232, 236, 242), Color.FromArgb(160, 168, 182), 90f))
        using (var p = Theme.Round(new RectangleF(118, 6, 280, 74), 4)) g.FillPath(body, p);
        using (var stripe = new SolidBrush(Theme.Accent)) g.FillRectangle(stripe, 118, 58, 280, 8);
        using (var rib = new Pen(Color.FromArgb(60, 0, 0, 0), 1.2f))
            for (float x = 140; x < 398; x += 22) g.DrawLine(rib, x, 10, x, 56);
        using (var chassis = new SolidBrush(dark)) { g.FillRectangle(chassis, 14, 80, 384, 7); g.FillRectangle(chassis, 300, 74, 98, 10); }

        // cabine
        using (var cab = new LinearGradientBrush(new RectangleF(14, 10, 104, 74), Theme.AccentHover, Color.FromArgb(214, 96, 0), 90f))
        using (var p = new GraphicsPath())
        {
            p.AddLine(30, 12, 108, 12); p.AddLine(108, 12, 112, 18); p.AddLine(112, 18, 112, 82);
            p.AddLine(112, 82, 16, 82); p.AddLine(16, 82, 16, 40); p.AddLine(16, 40, 22, 18);
            p.CloseFigure(); g.FillPath(cab, p);
        }
        using (var glass = new LinearGradientBrush(new RectangleF(20, 20, 50, 28), Color.FromArgb(120, 170, 220), Color.FromArgb(30, 46, 70), 90f))
        using (var p = new GraphicsPath())
        {
            p.AddLine(26, 20, 66, 20); p.AddLine(66, 20, 66, 46); p.AddLine(66, 46, 20, 46); p.AddLine(20, 46, 24, 26);
            p.CloseFigure(); g.FillPath(glass, p);
        }
        using (var trim = new SolidBrush(dark))
        {
            g.FillRectangle(trim, 74, 20, 4, 54);            // porta
            g.FillRectangle(trim, 16, 60, 26, 14);           // grade
            g.FillRectangle(trim, 112, 30, 8, 52);           // engate
        }
        using (var lamp = new SolidBrush(Color.FromArgb(255, 236, 170))) g.FillRectangle(lamp, 16, 64, 7, 6);
        using (var roof = new SolidBrush(Color.FromArgb(200, 90, 0))) g.FillRectangle(roof, 34, 6, 66, 6);

        // rodas
        foreach (var cx in new[] { 40f, 94f, 318f, 346f, 374f })
        {
            using var tire = new SolidBrush(dark); g.FillEllipse(tire, cx - 14, 74, 28, 28);
            using var hub = new SolidBrush(Color.FromArgb(170, 176, 188)); g.FillEllipse(hub, cx - 6, 82, 12, 12);
        }
        g.Restore(st);
    }
}
