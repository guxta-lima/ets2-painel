namespace Ets2Painel;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // autoteste: --teste <game.sii> <saida.sii> <pastaDoJogo>  (nunca altera o original)
        if (args is ["--teste", var src, var dst, var jogo])
        {
            var gd = GameData.Load(jogo);
            var orig = SaveFile.Read(src);
            var t = SaveFile.SetMoney(orig, 12345678);
            t = SaveFile.SetXp(t, 99_999_999);
            foreach (var s in SaveFile.Skills) t = SaveFile.SetSkill(t, s, s == "adr" ? SaveFile.AdrMax : SaveFile.SkillMax);
            var rep = SaveFile.RemoveInvalidUnlocks(t, gd); t = rep.Text;
            t = SaveFile.VisitAllCities(t);
            t = SaveFile.RevealMap(t, gd);
            t = SaveFile.UnlockAllRecruitments(SaveFile.UnlockAllDealers(t, gd), gd);
            SaveFile.Write(dst, t);
            var r = SaveFile.Read(dst);
            var pr = SaveFile.CheckMaster(r);
            bool ok = SaveFile.GetMoney(r) == 12345678 && SaveFile.GetXp(r) == 99_999_999
                && SaveFile.GetVisitedCount(r) == SaveFile.AllCities(r).Count
                && SaveFile.GetDiscoveredCount(r) >= gd.MapIds.Count
                && SaveFile.GetRecruitmentsCount(r) == SaveFile.AgencyCities(r, gd).Count
                && SaveFile.GetDealersCount(r) == SaveFile.DealerCities(r, gd).Count
                && SaveFile.RemoveInvalidUnlocks(r, gd).Text == r // nada inválido sobrou
                && pr.Count == 0;
            File.WriteAllText(dst + ".resultado", (ok ? "OK" : "FALHOU") +
                $"\nreparo: {rep.Agencies} agencias e {rep.Dealers} concessionarias invalidas removidas" +
                $"\nagencias {SaveFile.GetRecruitmentsCount(orig)} -> {SaveFile.GetRecruitmentsCount(r)} | conc {SaveFile.GetDealersCount(orig)} -> {SaveFile.GetDealersCount(r)} | mapa {SaveFile.GetDiscoveredCount(orig)} -> {SaveFile.GetDiscoveredCount(r)}" +
                "\n" + string.Join("\n", pr.Take(10)));
            return;
        }
        // dados lidos da pasta do jogo: --dados <pastaDoJogo> <saida.txt>
        if (args is ["--dados", var jdir, var jout])
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var gd = GameData.Load(jdir);
            File.WriteAllText(jout, $"{sw.ElapsedMilliseconds} ms | pacotes de mapa: {string.Join(", ", gd.MapPacks)}\ncidades {gd.Cities.Count}, trechos do mapa {gd.MapIds.Count}" +
                $"\nagencias [{gd.Agencies.Count}]: {string.Join(" ", gd.Agencies.Order())}\nconcessionarias [{gd.Dealers.Count}]: {string.Join(" ", gd.Dealers.Order())}");
            File.WriteAllLines(jout + ".mapa", gd.MapIds);
            return;
        }
        if (args is ["--decifrar", var dsrc, var ddst]) { SaveFile.Write(ddst, SaveFile.Read(dsrc)); return; }
        // nomes dos perfis como o painel mostra: --perfis <saida.txt>
        if (args is ["--perfis", var pout])
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Euro Truck Simulator 2", "profiles");
            File.WriteAllLines(pout, Directory.GetDirectories(dir).Select(d => Path.GetFileName(d) + " = " + MainForm.ProfileName(d)));
            return;
        }
        // só confere a integridade de um save: --checar <game.sii> <saida.txt>
        if (args is ["--checar", var csrc, var cout])
        {
            var pr = SaveFile.CheckMaster(SaveFile.Read(csrc));
            File.WriteAllText(cout, $"{pr.Count} problemas\n" + string.Join("\n", pr.Take(15)));
            return;
        }
        // autoteste do perfil veterano: --veterano <game.sii> <saida.sii> <dias> <pastaDoJogo>
        if (args is ["--veterano", var vsrc, var vdst, var vdays, var vjogo])
        {
            var orig = SaveFile.Read(vsrc);
            var res = SaveFile.MakeVeteran(SaveFile.RemoveInvalidUnlocks(orig, GameData.Load(vjogo)).Text, int.Parse(vdays));
            SaveFile.Write(vdst, res.Text);
            var r = SaveFile.Read(vdst);
            var problems = SaveFile.CheckMaster(r, veteran: true);
            File.WriteAllText(vdst + ".resultado",
                (problems.Count == 0 ? "OK" : "FALHOU\n" + string.Join("\n", problems.Take(20))) +
                $"\ngaragens {res.Garages}, lotadas {res.FullGarages}, motoristas {res.Drivers} (+{res.Hired} contratados), clonados {res.Cloned}, parados {res.Parked}, fretes {res.Jobs}, semana {res.Week}" +
                $"\ntamanho {orig.Length / 1024} KB -> {r.Length / 1024} KB");
            return;
        }
        // captura da tela para conferência: ETS2 Painel.exe --print <saida.png>
        if (args is ["--print", var png, ..])
        {
            ApplicationConfiguration.Initialize();
            var f = new MainForm();
            f.Shown += async (_, _) =>
            {
                f.Location = new Point(-4000, 0);
                if (args.Length >= 4) f.Size = new Size(int.Parse(args[2]), int.Parse(args[3])); // --print <png> <largura> <altura> [seção]
                if (args.Length >= 5) f.ShowPage(int.Parse(args[4]));
                await Task.Delay(2500); // dá tempo de ler a pasta do jogo
                using var bmp = new Bitmap(f.Width, f.Height);
                f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                bmp.Save(png);
                File.WriteAllText(png + ".txt", f.Debug());
                f.Close();
            };
            Application.Run(f);
            return;
        }
        if (args is ["--print-garagens", var png2]) // conferência da janela de garagens
        {
            ApplicationConfiguration.Initialize();
            var d = new GaragesDialog(new[] { "berlin", "amsterdam", "la_rochelle", "oslo", "koln", "wien" }, new[] { "berlin", "oslo" }, 3)
                { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, 0) };
            d.Shown += async (_, _) =>
            {
                await Task.Delay(500);
                using var bmp = new Bitmap(d.Width, d.Height);
                d.DrawToBitmap(bmp, new Rectangle(Point.Empty, d.Size));
                bmp.Save(png2);
                d.Close();
            };
            Application.Run(d);
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
