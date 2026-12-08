using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Ets2Painel;

/// Janela principal: menu lateral com uma seção por função, conteúdo rolável e barra fixa de aplicar.
sealed class MainForm : Form
{
    static readonly string ProfilesDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Euro Truck Simulator 2", "profiles");
    static readonly string ConfigFile = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Painel Cheat ETS2", "pasta_jogo.txt");

    const long XpMax = 99_999_999;
    const int PadX = 28, PadY = 22, MinW = 470, MaxW = 900;

    record Item(string Path, string Label) { public override string ToString() => Label; }

    static readonly (string key, string name)[] SkillRows =
    {
        ("long_dist", "Longa distância"), ("heavy", "Carga pesada"), ("fragile", "Carga frágil"),
        ("urgent", "Entrega urgente"), ("mechanical", "Direção econômica"),
    };
    static readonly string[] AdrNames = { "Explosivos", "Gases", "Inflam. líquidos", "Inflam. sólidos", "Tóxicos", "Corrosivos" };
    static readonly (string name, int days)[] Ages = { ("3 meses", 90), ("6 meses", 180), ("1 ano", 365), ("2 anos", 730) };

    // controles de entrada
    readonly ComboBox profile = Theme.Combo();
    readonly ComboBox save = Theme.Combo();
    readonly NumBox money = Theme.Num(2_000_000_000);
    readonly NumBox xp = Theme.Num(2_000_000_000);
    readonly Dictionary<string, LevelBar> skills = SkillRows.ToDictionary(s => s.key, _ => new LevelBar());
    readonly CheckBox[] adr = AdrNames.Select(Theme.Chip).ToArray();
    readonly Toggle cities = new("Descobrir todas as cidades");
    readonly Toggle map = new("Revelar o mapa inteiro");
    readonly Toggle dealers = new("Liberar as concessionárias");
    readonly Toggle recruits = new("Liberar as agências de recrutamento");
    readonly Toggle veteran = new("★ Transformar em perfil veterano") { Sub = "Todas as garagens grandes e lotadas, motoristas experientes e histórico de fretes" };
    readonly ComboBox age = Theme.Combo();
    readonly List<Control> inputs = new();

    // informação
    readonly Stat sMoney = new("Dinheiro no banco"), sXp = new("Experiência"), sCities = new("Cidades visitadas"), sGarages = new("Garagens suas");
    readonly Label garageInfo = Theme.Lbl("", Theme.Muted, Theme.F(10));
    readonly Label fleetInfo = Theme.Lbl("", Theme.Muted, Theme.F(10));
    readonly Label repairInfo = Theme.Lbl("", Theme.Warn, Theme.F(10, FontStyle.Bold));
    readonly Label homeRepair = Theme.Lbl("", Theme.Warn, Theme.F(10, FontStyle.Bold));
    readonly Label gamePath = Theme.Lbl("", Theme.Text, Theme.F(10, FontStyle.Bold));
    readonly Label gameInfo = Theme.Lbl("", Theme.Muted, Theme.F(10));
    readonly Label homeGame = Theme.Lbl("", Theme.Muted, Theme.F(10));
    readonly ListBox backupList = new()
    {
        BorderStyle = BorderStyle.None, BackColor = Theme.Input, ForeColor = Theme.Text, Font = Theme.F(10.5f),
        Height = 300, IntegralHeight = false, Margin = new Padding(0, 4, 0, 10),
    };
    readonly Label gamePill = new() { AutoSize = true, Font = Theme.F(10, FontStyle.Bold), Padding = new Padding(12, 6, 12, 6), Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 14, 0) };
    // altura fixa de 2 linhas; texto longo termina em "…" e aparece inteiro ao passar o mouse
    readonly Label status = new() { AutoSize = false, Height = 44, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = Theme.F(10), ForeColor = Theme.Muted, Anchor = AnchorStyles.Left };
    readonly ToolTip tip = new();
    readonly Button apply = Theme.Btn("APLICAR NO SAVE", primary: true);
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1000 };

    // layout
    readonly Panel nav = new() { Dock = DockStyle.Left, Width = 228, BackColor = Theme.Nav, Padding = new Padding(0, 18, 0, 0) };
    readonly Panel scroller = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg };
    readonly FlowLayoutPanel host = new() { FlowDirection = FlowDirection.TopDown, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
    readonly Panel bar = new() { Dock = DockStyle.Bottom, Height = 78, BackColor = Theme.Nav };
    readonly TableLayoutPanel footer = new() { ColumnCount = 3, AutoSize = true, BackColor = Color.Transparent };
    readonly List<(NavButton button, List<Control> page)> pages = new();
    int current = -1;

    // estado
    string? text;               // save carregado
    long loadedMoney, loadedXp, loadedAdr;
    Dictionary<string, int> loadedSkills = new();
    List<string> garageBuy = new();
    int garageStatus = 3;       // grande
    GameData? game;
    bool gameLoading, gameRunning;
    SaveFile.RepairResult? repair;

    public MainForm()
    {
        Text = "Painel Cheat · Euro Truck Simulator 2";
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.F(10);
        StartPosition = FormStartPosition.Manual; MinimumSize = new Size(820, 560);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        foreach (var a in Ages) age.Items.Add(a.name);
        age.SelectedIndex = 2; age.Width = 160;

        BuildNav();
        AddPage("🏠", "Início", HomePage());
        AddPage("€", "Dinheiro e XP", MoneyPage());
        AddPage("🎓", "Habilidades", SkillsPage());
        AddPage("🗺", "Mapa e cidades", MapPage());
        AddPage("🏭", "Garagens", GaragesPage());
        AddPage("★", "Perfil veterano", VeteranPage());
        AddPage("💾", "Backups", BackupsPage());
        AddPage("⚙", "Pasta do jogo", GamePage());

        scroller.Controls.Add(host);
        host.Location = new Point(PadX, PadY);
        BuildFooter();
        Controls.Add(scroller);
        Controls.Add(nav);
        Controls.Add(bar);
        scroller.HandleCreated += (_, _) => SetWindowTheme(scroller.Handle, "DarkMode_Explorer", null);
        backupList.HandleCreated += (_, _) => SetWindowTheme(backupList.Handle, "DarkMode_Explorer", null);
        scroller.Resize += (_, _) => FitContent();
        bar.Resize += (_, _) => FitFooter();
        bar.Paint += (_, e) => { using var p = new Pen(Theme.Border); e.Graphics.DrawLine(p, 0, 0, bar.Width, 0); };

        profile.SelectedIndexChanged += (_, _) => { LoadSaves(); LoadBackups(); };
        save.SelectedIndexChanged += (_, _) => LoadSave();
        apply.Click += (_, _) => Apply();
        timer.Tick += (_, _) => Tick();
        Load += (_, _) => { ShowPage(0); LoadProfiles(); FitToScreen(); StartGameData(GameData.Detect(ReadConfig())); };
        Shown += (_, _) => { Tick(); timer.Start(); };
        SetEnabled(false);
    }

    // ---------- estrutura ----------

    void BuildNav()
    {
        var title = new Label { Text = "PAINEL CHEAT", Font = Theme.H(15), ForeColor = Theme.Accent, AutoSize = true, Location = new Point(22, 18) };
        var sub = new Label { Text = "EURO TRUCK SIMULATOR 2", Font = Theme.F(8, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, 46) };
        nav.Controls.Add(title); nav.Controls.Add(sub);
        nav.Paint += (_, e) => { using var p = new Pen(Theme.Border); e.Graphics.DrawLine(p, nav.Width - 1, 0, nav.Width - 1, nav.Height); };
    }

    void AddPage(string icon, string name, List<Control> page)
    {
        var b = new NavButton(icon, name) { Location = new Point(8, 84 + pages.Count * 44) };
        int index = pages.Count;
        b.Click += (_, _) => ShowPage(index);
        nav.Controls.Add(b);
        pages.Add((b, page));
    }

    public string Debug() => $"scroller {scroller.ClientSize} display {scroller.DisplayRectangle} host {host.Bounds} vs={scroller.VerticalScroll.Visible}";

    public void ShowPage(int i)
    {
        if (i == current) return;
        current = i;
        for (int k = 0; k < pages.Count; k++) pages[k].button.Selected = k == i;
        host.SuspendLayout();
        host.Controls.Clear();
        host.Controls.AddRange(pages[i].page.ToArray());
        host.ResumeLayout();
        scroller.AutoScrollPosition = Point.Empty;
        FitContent();
    }

    static List<Control> Page(string title, string subtitle, params Control[] body)
    {
        var l = new List<Control>
        {
            new Label { Text = title, AutoSize = true, Font = Theme.H(20), ForeColor = Theme.Text, Margin = new Padding(0, 0, 0, 2) },
            new Label { Text = subtitle, AutoSize = true, Font = Theme.F(10), ForeColor = Theme.Muted, Margin = new Padding(0, 0, 0, 16), Tag = "wrap" },
        };
        l.AddRange(body);
        return l;
    }

    // largura do conteúdo acompanha a janela, entre MinW e MaxW
    // desconta a barra de rolagem sempre, para o conteúdo não passar da largura quando ela aparece
    int ContentW => Math.Clamp(scroller.ClientSize.Width - 2 * PadX - (scroller.VerticalScroll.Visible ? 0 : SystemInformation.VerticalScrollBarWidth), MinW, MaxW);

    void FitContent()
    {
        if (current < 0) return;
        int w = ContentW;
        host.SuspendLayout();
        foreach (Control c in host.Controls)
        {
            if (c is Card or Banner) { if (c.MinimumSize.Width != w) c.MinimumSize = new Size(w, 0); if (c is Banner && c.Width != w) c.Width = w; }
            else if (c is Label { Tag: "wrap" } l) l.MaximumSize = new Size(w, 0);
            else if (c is FlowLayoutPanel { Tag: "stats" } f) FitStats(f, w);
            WrapLabels(c, w - 60);
        }
        host.ResumeLayout();
        int x = Math.Max(PadX, (scroller.ClientSize.Width - w) / 2);
        host.Location = new Point(x + scroller.AutoScrollPosition.X, PadY + scroller.AutoScrollPosition.Y);
        FitFooter();
    }

    static void WrapLabels(Control c, int w)
    {
        foreach (Control k in c.Controls)
        {
            if (k is Label { Tag: "wrap" } l && l.MaximumSize.Width != w) l.MaximumSize = new Size(w, 0);
            if (k is ListBox lb && lb.Width != w) lb.Width = w;
            if (k is Toggle tg && tg.Width != w) tg.Width = w;
            WrapLabels(k, w);
        }
    }

    // resumo: 4 blocos numa linha ou 2×2 quando estreito
    static void FitStats(FlowLayoutPanel f, int w)
    {
        bool narrow = w < 760;
        int sw = narrow ? (w - 12) / 2 : (w - 36) / 4;
        var tiles = f.Controls.Cast<Control>().ToList();
        for (int i = 0; i < tiles.Count; i++)
        {
            tiles[i].Width = sw;
            tiles[i].Margin = new Padding(0, 0, i == tiles.Count - 1 || (narrow && i % 2 == 1) ? 0 : 12, 12);
        }
        f.WrapContents = narrow;
        f.MaximumSize = new Size(w, 0);
    }

    void FitToScreen()
    {
        var work = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = new Size(Math.Min(1220, work.Width), Math.Min(860, work.Height));
        Location = new Point(work.X + (work.Width - Width) / 2, work.Y + (work.Height - Height) / 2);
    }

    void BuildFooter()
    {
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        apply.Anchor = AnchorStyles.Right; apply.Margin = Padding.Empty;
        footer.Controls.Add(status); footer.Controls.Add(gamePill); footer.Controls.Add(apply);
        bar.Controls.Add(footer);
    }

    void FitFooter()
    {
        int fw = bar.ClientSize.Width - nav.Width - 2 * PadX;
        if (fw <= 0) return;
        var fs = new Size(fw, 0);
        if (footer.MinimumSize != fs) { footer.MinimumSize = fs; footer.MaximumSize = fs; }
        int sw = Math.Max(120, fw - gamePill.Width - apply.Width - 40);
        if (status.Width != sw) status.Width = sw;
        footer.Location = new Point(nav.Width + PadX, (bar.Height - footer.Height) / 2);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1; // barra de título escura (Windows 10 20H1+ / 11)
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }

    // ---------- páginas ----------

    static Label Wrap(string s, Color? c = null, Font? f = null) { var l = Theme.Para(s, 600, c, f); l.Tag = "wrap"; return l; }
    static Label Wrap(Label l) { l.Tag = "wrap"; l.AutoSize = true; return l; }

    List<Control> HomePage()
    {
        var banner = new Banner(Icon != null ? new Icon(Icon, 128, 128).ToBitmap() : null) { Margin = new Padding(0, 0, 0, 16) };
        var stats = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 4), Tag = "stats" };
        stats.Controls.AddRange(new Control[] { sMoney, sXp, sCities, sGarages });

        var c = new Card("Seu save");
        var reload = Theme.Btn("↻ Recarregar");
        reload.Click += (_, _) => LoadProfiles();
        c.Row("Perfil", profile);
        c.Row("Save", save);
        c.Row("", reload);
        c.Full(Wrap("O save mais recente já vem selecionado: é ele que você carrega no jogo depois de aplicar.", Theme.Muted, Theme.F(9.5f)));
        c.Full(Wrap(homeRepair));

        var how = new Card("Como usar");
        how.Full(Wrap("1. Feche o jogo (ele grava por cima do save).\n2. Escolha o perfil e o save acima.\n3. Ajuste o que quiser nas seções do menu ao lado; o ponto laranja mostra onde há mudança.\n4. Clique em APLICAR NO SAVE. O painel faz backup antes de gravar.", Theme.Text, Theme.F(10)));
        how.Full(Wrap(homeGame));
        return new List<Control> { banner, stats, c, how };
    }

    List<Control> MoneyPage()
    {
        var c = new Card("Dinheiro");
        var quick = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 0) };
        foreach (var (label, add) in new[] { ("+1 mi", 1_000_000), ("+10 mi", 10_000_000), ("+100 mi", 100_000_000) })
        {
            var b = Theme.Btn(label);
            b.Click += (_, _) => money.Value = Math.Min(money.Maximum, money.Value + add);
            quick.Controls.Add(b); inputs.Add(b);
        }
        c.Row("No banco (€)", money);
        c.Row("", quick);
        inputs.Add(money);

        var x = new Card("Experiência");
        var xpMax = Theme.Btn("Máximo");
        xpMax.Click += (_, _) => xp.Value = XpMax;
        x.Row("XP", Theme.Flow(xp, xpMax));
        x.Full(Wrap("Com XP alto você sobe de nível e ganha pontos de habilidade para distribuir no jogo.", Theme.Muted, Theme.F(9.5f)));
        inputs.Add(xp); inputs.Add(xpMax);
        return Page("Dinheiro e XP", "Valores do banco e da experiência do motorista.", c, x);
    }

    List<Control> SkillsPage()
    {
        var c = new Card("Habilidades do motorista");
        foreach (var (key, name) in SkillRows) { c.Row(name, skills[key]); inputs.Add(skills[key]); }
        var adrGrid = new FlowLayoutPanel { AutoSize = true, MaximumSize = new Size(350, 0), Margin = new Padding(0, 8, 0, 2) };
        foreach (var a in adr) { adrGrid.Controls.Add(a); inputs.Add(a); }
        c.Row("ADR", adrGrid);
        var all = Theme.Btn("★ Tudo no máximo");
        all.Margin = new Padding(0, 10, 0, 0);
        all.Click += (_, _) =>
        {
            xp.Value = XpMax;
            foreach (var s in skills.Values) s.Value = SaveFile.SkillMax;
            foreach (var a in adr) a.Checked = true;
        };
        c.Row("", all);
        inputs.Add(all);
        return Page("Habilidades", "Clique nos blocos para escolher o nível. ADR libera as cargas perigosas.", c);
    }

    List<Control> MapPage()
    {
        var c = new Card("Mundo");
        foreach (var tg in new[] { cities, map, dealers, recruits }) { c.Full(tg); inputs.Add(tg); }
        c.Full(Wrap(repairInfo));
        c.Full(Wrap("Concessionárias e agências só existem em algumas cidades. O painel lê da pasta do jogo quais são " +
                    "e libera só essas: liberar cidade sem agência faz o jogo travar ao abrir a lista de motoristas.", Theme.Muted, Theme.F(9.5f)));
        return Page("Mapa e cidades", "Cidades visitadas, mapa descoberto, concessionárias e agências.", c);
    }

    List<Control> GaragesPage()
    {
        var c = new Card("Comprar garagens");
        var choose = Theme.Btn("🏭 Escolher garagens para comprar…");
        choose.Click += (_, _) => ChooseGarages();
        c.Full(Wrap(garageInfo));
        c.Full(choose);
        inputs.Add(choose);
        return Page("Garagens", "Compre garagens em qualquer cidade sem precisar ir até lá.", c);
    }

    List<Control> VeteranPage()
    {
        var c = new Card("Perfil veterano");
        c.Full(veteran);
        var ageRow = Theme.Flow(Theme.Lbl("Idade do perfil", Theme.Text), age);
        ageRow.Margin = new Padding(58, 0, 0, 8);
        c.Full(ageRow);
        inputs.Add(veteran); inputs.Add(age);
        c.Full(Wrap(fleetInfo));
        c.Full(Wrap("O que acontece:\n• todas as garagens do mapa viram suas, no tamanho grande (5 vagas);\n" +
                    "• toda vaga recebe um caminhão (cópia do seu caminhão atual);\n" +
                    "• os motoristas livres do jogo são contratados e enchem as garagens uma a uma, com habilidades no máximo;\n" +
                    "• o calendário avança e cada motorista ganha 14 dias de histórico de fretes, lucro e quilometragem.\n\n" +
                    "Limite do jogo: existem 256 motoristas no total e uma parte fica nas agências (1 por agência liberada). " +
                    "As vagas que passam desse limite ficam com caminhão parado, como num perfil real.", Theme.Muted, Theme.F(9.5f)));
        return Page("Perfil veterano", "Deixa o perfil com cara de conta antiga, com frota trabalhando e rendendo.", c);
    }

    List<Control> BackupsPage()
    {
        var c = new Card("Backups deste perfil");
        backupList.Width = 600; backupList.Tag = "list";
        var restore = Theme.Btn("↺ Restaurar o selecionado");
        restore.Click += (_, _) => RestoreBackup();
        var open = Theme.Btn("📂 Abrir pasta");
        open.Click += (_, _) => OpenBackups();
        c.Full(Wrap("Antes de cada gravação o painel copia o save para backups_painel, dentro da pasta do perfil. " +
                    "Restaurar põe o save de volta como estava (o atual também ganha backup antes).", Theme.Muted, Theme.F(9.5f)));
        c.Full(backupList);
        c.Full(Theme.Flow(restore, open));
        return Page("Backups", "Volte o save para qualquer ponto anterior.", c);
    }

    List<Control> GamePage()
    {
        var c = new Card("Pasta do jogo");
        var choose = Theme.Btn("📁 Escolher pasta…");
        choose.Click += (_, _) => ChooseGameFolder();
        var detect = Theme.Btn("↻ Ler de novo");
        detect.Click += (_, _) => StartGameData(game?.Folder ?? GameData.Detect(ReadConfig()));
        c.Full(Wrap(gamePath));
        c.Full(Wrap(gameInfo));
        c.Full(Theme.Flow(choose, detect));
        c.Full(Wrap("É a pasta onde estão base.scs e def.scs (a que tem a pasta bin). O painel só LÊ esses arquivos para saber " +
                    "quais cidades têm agência, concessionária e quais trechos o mapa tem. Ele nunca altera o jogo: só o save do perfil, " +
                    "em Documentos\\Euro Truck Simulator 2\\profiles. Cada cópia do jogo que você extrair pode ser escolhida aqui.", Theme.Muted, Theme.F(9.5f)));
        return Page("Pasta do jogo", "De onde o painel tira cidades, agências, concessionárias e o mapa.", c);
    }

    // ---------- pasta do jogo ----------

    static string? ReadConfig() { try { return File.Exists(ConfigFile) ? File.ReadAllText(ConfigFile).Trim() : null; } catch { return null; } }
    static void WriteConfig(string dir) { try { Directory.CreateDirectory(Path.GetDirectoryName(ConfigFile)!); File.WriteAllText(ConfigFile, dir); } catch { } }

    void ChooseGameFolder()
    {
        using var d = new FolderBrowserDialog { Description = "Pasta do Euro Truck Simulator 2 (a que tem base.scs e def.scs)", UseDescriptionForTitle = true };
        if (game != null) d.InitialDirectory = game.Folder;
        if (d.ShowDialog(this) != DialogResult.OK) return;
        // escolheu bin\win_x64 ou bin: sobe até achar o jogo
        string? dir = d.SelectedPath;
        while (dir != null && !GameData.LooksLikeGame(dir)) dir = Path.GetDirectoryName(dir);
        if (dir == null) { MessageBox.Show(this, "Essa pasta não tem base.scs e def.scs do jogo.", "Pasta do jogo", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        StartGameData(dir);
    }

    async void StartGameData(string? dir)
    {
        if (dir == null)
        {
            game = null;
            gamePath.Text = "Pasta do jogo não encontrada.";
            gameInfo.Text = "Clique em Escolher pasta e aponte a pasta do Euro Truck Simulator 2.";
            UpdateGameTexts();
            return;
        }
        gameLoading = true;
        gamePath.Text = dir; gameInfo.Text = "Lendo os arquivos do jogo…";
        UpdateGameTexts();
        try
        {
            var g = await Task.Run(() => GameData.Load(dir));
            game = g; WriteConfig(dir);
            gameInfo.Text = $"Mapas: {string.Join(", ", g.MapPacks.Select(p => p.Replace("dlc_", "DLC ")))}\n" +
                            $"{g.Cities.Count} cidades · {g.Agencies.Count} com agência de recrutamento · {g.Dealers.Count} com concessionária · {g.MapIds.Count:N0} trechos de mapa";
        }
        catch (Exception e) { game = null; gameInfo.Text = "Não consegui ler: " + e.Message; }
        gameLoading = false;
        UpdateGameTexts();
        if (text != null) RefreshWorld(text);
        FitContent();
    }

    void UpdateGameTexts()
    {
        homeGame.Text = game != null ? $"Pasta do jogo: {game.Folder}"
            : gameLoading ? "Lendo os arquivos do jogo…"
            : "⚠ Escolha a pasta do jogo (seção Pasta do jogo) para liberar mapa, agências e concessionárias.";
        homeGame.ForeColor = game != null || gameLoading ? Theme.Muted : Theme.Warn;
        pages[^1].button.Badge = game == null && !gameLoading;
        foreach (var tg in new[] { map, dealers, recruits }) tg.Enabled = text != null && game != null;
        if (game == null) foreach (var tg in new[] { map, dealers, recruits }) { tg.Checked = false; tg.Sub = gameLoading ? "Lendo os arquivos do jogo…" : "Precisa da pasta do jogo (menu Pasta do jogo)"; }
    }

    // ---------- estado ----------

    void Tick()
    {
        gameRunning = Process.GetProcessesByName("eurotrucks2").Length > 0;
        gamePill.Text = gameRunning ? "●  JOGO ABERTO" : "●  JOGO FECHADO";
        gamePill.ForeColor = gameRunning ? Theme.Bad : Theme.Good;
        gamePill.BackColor = gameRunning ? Color.FromArgb(60, 25, 25) : Color.FromArgb(25, 50, 30);
        apply.Enabled = text != null && !gameRunning;
        apply.Text = gameRunning ? "FECHE O JOGO PARA APLICAR" : "APLICAR NO SAVE";
        apply.BackColor = apply.Enabled ? Theme.Accent : Color.FromArgb(70, 70, 70);
        // ponto laranja nas seções com mudança
        if (text == null) return;
        pages[1].button.Badge = money.Value != loadedMoney || xp.Value != loadedXp;
        pages[2].button.Badge = skills.Any(s => s.Value.Value != loadedSkills.GetValueOrDefault(s.Key)) || AdrBits() != loadedAdr;
        pages[3].button.Badge = cities.Checked || map.Checked || dealers.Checked || recruits.Checked || (repair is { } r && r.Agencies + r.Dealers > 0);
        pages[4].button.Badge = garageBuy.Count > 0;
        pages[5].button.Badge = veteran.Checked;
    }

    long AdrBits()
    {
        long bits = 0;
        for (int i = 0; i < adr.Length; i++) if (adr[i].Checked) bits |= 1L << i;
        return bits;
    }

    void SetEnabled(bool on)
    {
        foreach (var c in inputs) c.Enabled = on;
        UpdateGameTexts();
        Tick();
    }

    // "Perfil · Empresa", lidos do profile.sii (o nome da empresa é o que o jogo mostra junto do perfil).
    // Sem profile.sii legível, usa o nome da pasta, que é o nome do perfil em hexadecimal (4A6F616F = "Joao").
    public static string ProfileName(string dir)
    {
        string hex = Path.GetFileName(dir), name;
        try { name = Encoding.UTF8.GetString(Convert.FromHexString(hex)); } catch { name = hex; }
        try
        {
            var p = SaveFile.Read(Path.Combine(dir, "profile.sii"));
            string Field(string f) => System.Text.RegularExpressions.Regex.Match(p, $@"^\s*{f}: ""?(.*?)""?\r?$",
                System.Text.RegularExpressions.RegexOptions.Multiline).Groups[1].Value.Trim();
            if (Field("profile_name") is { Length: > 0 } pn) name = pn;
            if (Field("company_name") is { Length: > 0 } cn && cn != name) name += " · " + cn;
        }
        catch { }
        return name;
    }

    void LoadProfiles()
    {
        profile.Items.Clear();
        if (!Directory.Exists(ProfilesDir)) { Status($"Pasta de perfis não encontrada: {ProfilesDir}", true); return; }
        foreach (var d in Directory.GetDirectories(ProfilesDir).OrderByDescending(Directory.GetLastWriteTime))
            profile.Items.Add(new Item(d, ProfileName(d)));
        if (profile.Items.Count > 0) profile.SelectedIndex = 0;
        else Status("Nenhum perfil encontrado.", true);
    }

    void LoadSaves()
    {
        save.Items.Clear();
        if (profile.SelectedItem is not Item p) return;
        var dir = Path.Combine(p.Path, "save");
        if (!Directory.Exists(dir)) { Status("Esse perfil não tem saves.", true); return; }
        var saves = Directory.GetDirectories(dir)
            .Where(d => File.Exists(Path.Combine(d, "game.sii")))
            .OrderByDescending(d => File.GetLastWriteTime(Path.Combine(d, "game.sii")));
        foreach (var d in saves)
        {
            var name = Path.GetFileName(d);
            var when = File.GetLastWriteTime(Path.Combine(d, "game.sii")).ToString("dd/MM HH:mm");
            var kind = name.StartsWith("autosave") ? "automático" : "manual";
            save.Items.Add(new Item(d, $"{when}   ·   {kind} ({name})"));
        }
        if (save.Items.Count > 0) save.SelectedIndex = 0;
    }

    void LoadSave()
    {
        text = null;
        SetEnabled(false);
        if (save.SelectedItem is not Item s) return;
        try
        {
            Status("Lendo o save…", false);
            Application.DoEvents();
            text = SaveFile.Read(Path.Combine(s.Path, "game.sii"));
            money.Value = loadedMoney = SaveFile.GetMoney(text);
            xp.Value = loadedXp = SaveFile.GetXp(text);
            loadedSkills = SkillRows.ToDictionary(r => r.key, r => (int)SaveFile.GetSkill(text, r.key));
            foreach (var (k, b) in skills) b.Value = loadedSkills[k];
            loadedAdr = SaveFile.GetSkill(text, "adr");
            for (int i = 0; i < adr.Length; i++) adr[i].Checked = (loadedAdr & (1 << i)) != 0;
            RefreshWorld(text);
            SetEnabled(true);
            Status("Save carregado. Ajuste nas seções do menu e clique em APLICAR NO SAVE.", false);
        }
        catch (Exception e) { text = null; Status("Não consegui ler esse save: " + e.Message, true); }
    }

    void RefreshWorld(string t)
    {
        cities.Checked = map.Checked = dealers.Checked = recruits.Checked = veteran.Checked = false;
        garageBuy = new();
        RefreshGarages(t);
        int total = SaveFile.AllCities(t).Count;
        int visited = SaveFile.GetVisitedCount(t), found = SaveFile.GetDiscoveredCount(t);
        int dl = SaveFile.GetDealersCount(t), rc = SaveFile.GetRecruitmentsCount(t);
        cities.Sub = $"{visited} de {total} cidades visitadas · libera comprar garagem em todas";
        cities.Done = visited >= total;

        repair = game == null ? null : SaveFile.RemoveInvalidUnlocks(t, game);
        if (game != null)
        {
            int dTot = SaveFile.DealerCities(t, game).Count, rTot = SaveFile.AgencyCities(t, game).Count;
            int dOk = dl - repair!.Dealers, rOk = rc - repair.Agencies;
            map.Sub = $"{found:N0} de {game.MapIds.Count:N0} trechos de estrada descobertos";
            dealers.Sub = $"{dOk} de {dTot} cidades com concessionária liberadas";
            recruits.Sub = $"{rOk} de {rTot} cidades com agência liberadas";
            map.Done = found >= game.MapIds.Count;
            dealers.Done = dOk >= dTot && repair.Dealers == 0;
            recruits.Done = rOk >= rTot && repair.Agencies == 0;
        }
        var bad = repair is { } r && r.Agencies + r.Dealers > 0
            ? $"⚠ Este save tem {r.Agencies} agências e {r.Dealers} concessionárias liberadas em cidades que não têm (é isso que trava o jogo). " +
              "Ao aplicar, o painel corrige sozinho."
            : "";
        repairInfo.Text = homeRepair.Text = bad;
        repairInfo.Visible = homeRepair.Visible = bad != "";

        var f = SaveFile.FleetInfo(repair?.Text ?? t); // como fica depois da correção automática
        fleetInfo.Text = $"Hoje: {f.Owned} garagens suas, {f.Trucks} de {f.Slots} vagas com caminhão, {f.Hired} motoristas contratados, " +
                         $"{f.Available} livres para contratar ({f.Offers} esperando nas agências).";

        var g = SaveFile.Garages(t);
        sMoney.Value = $"€ {SaveFile.GetMoney(t):N0}";
        sXp.Value = $"{SaveFile.GetXp(t):N0} XP";
        sCities.Value = $"{visited} / {total}";
        sGarages.Value = $"{g.Count(x => x.Value != 0)} / {g.Count}";
        UpdateGameTexts();
        Tick();
    }

    void ChooseGarages()
    {
        if (text is null) return;
        var available = SaveFile.Garages(text).Where(g => g.Value == 0).Select(g => g.Key);
        using var d = new GaragesDialog(available, garageBuy, garageStatus);
        if (d.ShowDialog(this) != DialogResult.OK) return;
        garageBuy = d.Selected; garageStatus = d.Status;
        RefreshGarages(text);
    }

    void RefreshGarages(string t)
    {
        var g = SaveFile.Garages(t);
        var owned = g.Where(x => x.Value != 0).Select(x => GaragesDialog.Pretty(x.Key)).OrderBy(x => x).ToList();
        var mine = owned.Count == 0 ? "Você ainda não tem garagem."
            : owned.Count <= 6 ? $"Suas: {string.Join(", ", owned)}."
            : $"Você tem {owned.Count} garagens: {string.Join(", ", owned.Take(4))} e mais {owned.Count - 4}.";
        var size = SaveFile.GarageSizes.First(s => s.status == garageStatus).name.ToLowerInvariant();
        garageInfo.Text = garageBuy.Count == 0
            ? $"{mine}\n{g.Count - owned.Count} garagens disponíveis para comprar."
            : $"{mine}\n→ {garageBuy.Count} garagens marcadas para comprar ({size}). Clique em APLICAR NO SAVE.";
        garageInfo.ForeColor = garageBuy.Count == 0 ? Theme.Muted : Theme.Accent;
    }

    void Apply()
    {
        if (text is null || save.SelectedItem is not Item s) { Status("Escolha um save válido primeiro.", true); return; }
        Tick();
        if (gameRunning) { Status("Feche o Euro Truck Simulator 2 antes de aplicar (o jogo grava por cima do save).", true); return; }
        try
        {
            var t = SaveFile.SetMoney(text, money.Value);
            t = SaveFile.SetXp(t, xp.Value);
            foreach (var (k, b) in skills) t = SaveFile.SetSkill(t, k, b.Value);
            t = SaveFile.SetSkill(t, "adr", AdrBits());
            var done = new List<string>();
            if (game != null)
            {
                var r = SaveFile.RemoveInvalidUnlocks(t, game); t = r.Text;
                if (r.Agencies + r.Dealers > 0) done.Add($"corrigidas {r.Agencies} agências e {r.Dealers} concessionárias inválidas");
            }
            if (cities.Checked) t = SaveFile.VisitAllCities(t);
            if (game != null && map.Checked) t = SaveFile.RevealMap(t, game);
            if (game != null && dealers.Checked) t = SaveFile.UnlockAllDealers(t, game);
            if (game != null && recruits.Checked) t = SaveFile.UnlockAllRecruitments(t, game);
            if (garageBuy.Count > 0) t = SaveFile.BuyGarages(t, garageBuy, garageStatus);
            long? newTime = null;
            if (veteran.Checked)
            {
                var v = SaveFile.MakeVeteran(t, Ages[age.SelectedIndex].days);
                t = v.Text; newTime = v.GameTime;
                done.Add($"veterano: {v.Garages} garagens, {v.FullGarages} lotadas, {v.Drivers} motoristas, {v.Jobs:N0} fretes no histórico");
            }
            var problems = SaveFile.CheckMaster(t, veteran.Checked);
            if (problems.Count > 0) throw new InvalidDataException("conferência falhou (" + problems[0] + ")");

            // fora de save\ para não aparecer como save no jogo nem no painel
            var backup = BackupNow(s.Path, "");
            SaveFile.Write(Path.Combine(s.Path, "game.sii"), t);
            var info = Path.Combine(s.Path, "info.sii");
            if (newTime is long nt && File.Exists(info)) SaveFile.Write(info, SaveFile.SetInfoTime(SaveFile.Read(info), nt)); // data na tela de carregar
            LoadSave();
            LoadBackups();
            Status($"✔ Pronto! {(done.Count > 0 ? string.Join("; ", done) + ". " : "")}Abra o jogo e carregue este save. Backup: {Path.GetFileName(backup)}.", false, Theme.Good);
        }
        catch (Exception e) { Status("Erro, nada foi gravado: " + e.Message, true); }
    }

    // ---------- backups ----------

    static string ProfileDirOf(string saveDir) => Path.GetDirectoryName(Path.GetDirectoryName(saveDir.TrimEnd('\\')))!;

    static string BackupNow(string saveDir, string tag)
    {
        var backup = Path.Combine(ProfileDirOf(saveDir), "backups_painel",
            Path.GetFileName(saveDir.TrimEnd('\\')) + tag + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        Directory.CreateDirectory(backup);
        foreach (var f in Directory.GetFiles(saveDir)) File.Copy(f, Path.Combine(backup, Path.GetFileName(f)), true);
        return backup;
    }

    void LoadBackups()
    {
        backupList.Items.Clear();
        if (profile.SelectedItem is not Item p) return;
        var dir = Path.Combine(p.Path, "backups_painel");
        if (!Directory.Exists(dir)) return;
        foreach (var d in Directory.GetDirectories(dir).Where(d => File.Exists(Path.Combine(d, "game.sii"))).OrderByDescending(Directory.GetCreationTime))
        {
            var (saveName, when) = ParseBackup(Path.GetFileName(d));
            backupList.Items.Add(new Item(d, $"{when}   ·   {saveName}"));
        }
    }

    // "autosave-20261207-211955" → ("autosave", "07/12/2026 21:19"); nomes fora do padrão ficam como estão
    static (string save, string when) ParseBackup(string name)
    {
        if (name.Length > 16 && DateTime.TryParseExact(name[^15..], "yyyyMMdd-HHmmss", null, System.Globalization.DateTimeStyles.None, out var dt))
            return (name[..^16], dt.ToString("dd/MM/yyyy HH:mm"));
        return (name, "");
    }

    void RestoreBackup()
    {
        if (backupList.SelectedItem is not Item b || profile.SelectedItem is not Item p) { Status("Selecione um backup na lista.", true); return; }
        Tick();
        if (gameRunning) { Status("Feche o jogo antes de restaurar.", true); return; }
        var (saveName, when) = ParseBackup(Path.GetFileName(b.Path));
        saveName = saveName.Replace("-antes-de-restaurar", "");
        var target = Path.Combine(p.Path, "save", saveName);
        if (MessageBox.Show(this, $"Voltar o save \"{saveName}\" para como estava em {when}?\nO save atual ganha um backup antes.",
                "Restaurar backup", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            Directory.CreateDirectory(target);
            if (File.Exists(Path.Combine(target, "game.sii"))) BackupNow(target, "-antes-de-restaurar");
            foreach (var f in Directory.GetFiles(b.Path)) File.Copy(f, Path.Combine(target, Path.GetFileName(f)), true);
            LoadSaves(); LoadBackups();
            Status($"✔ Save \"{saveName}\" restaurado ({when}).", false, Theme.Good);
        }
        catch (Exception e) { Status("Não consegui restaurar: " + e.Message, true); }
    }

    void OpenBackups()
    {
        if (profile.SelectedItem is not Item p) return;
        var dir = Path.Combine(p.Path, "backups_painel");
        Directory.CreateDirectory(dir);
        Process.Start("explorer.exe", dir);
    }

    void Status(string msg, bool error, Color? color = null)
    {
        status.Text = msg;
        tip.SetToolTip(status, msg);
        status.ForeColor = color ?? (error ? Theme.Bad : Theme.Muted);
    }
}
