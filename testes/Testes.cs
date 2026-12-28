// Testes da gravação, com um save inventado (nada do jogo nem de jogador real).
// Rodar: dotnet run --project testes
using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Ets2Painel;

int falhas = 0;
var raiz = Directory.CreateTempSubdirectory("ets2-painel-teste-").FullName;

void Teste(string nome, Action corpo)
{
    try { corpo(); Console.WriteLine("ok      " + nome); }
    catch (Exception e) { falhas++; Console.WriteLine($"FALHOU  {nome}: {e.Message}"); }
}
void Igual<T>(T esperado, T veio) { if (!Equals(esperado, veio)) throw new Exception($"esperava {esperado}, veio {veio}"); }
T Erro<T>(Action a) where T : Exception
{
    try { a(); } catch (T e) { return e; }
    throw new Exception("devia ter dado " + typeof(T).Name);
}
string NovoSave(string texto)
{
    var dir = Path.Combine(raiz, Guid.NewGuid().ToString("N"), "save", "autosave");
    Directory.CreateDirectory(dir);
    File.WriteAllText(Path.Combine(dir, "game.sii"), texto);
    File.WriteAllText(Path.Combine(dir, "info.sii"), "SiiNunit\r\n{\r\nsave_container : _nameless.1 {\r\n time: 1818\r\n}\r\n\r\n}\r\n");
    return dir;
}
string Game(string dir) => Path.Combine(dir, "game.sii");

Teste("só muda o campo pedido", () =>
{
    var t = Exemplo.Save();
    Igual(t.Replace("money_account: 5000", "money_account: 777"), SaveFile.SetMoney(t, 777));
    Igual(t.Replace("experience_points: 1530", "experience_points: 9"), SaveFile.SetXp(t, 9)); // e não a do motorista
});
Teste("gravar e ler devolve o mesmo texto, com acento e CRLF", () =>
{
    var t = Exemplo.Save().Replace("time_zone_name: \"\"", "time_zone_name: \"São João\"");
    var dir = NovoSave("x"); SaveFile.Write(Game(dir), t);
    Igual(t, SaveFile.Read(Game(dir)));
});
Teste("lê o save criptografado", () =>
{
    var dir = NovoSave("x"); File.WriteAllBytes(Game(dir), Exemplo.Criptografar(Encoding.UTF8.GetBytes(Exemplo.Save())));
    Igual(Exemplo.Save(), SaveFile.Read(Game(dir)));
});
Teste("save binário explica o que fazer", () =>
{
    var dir = NovoSave("BSII...");
    Igual(true, Erro<InvalidDataException>(() => SaveFile.Read(Game(dir))).Message.Contains("g_save_format"));
    File.WriteAllBytes(Game(dir), Exemplo.Criptografar(Encoding.ASCII.GetBytes("BSII...")));
    Igual(true, Erro<InvalidDataException>(() => SaveFile.Read(Game(dir))).Message.Contains("g_save_format"));
});
Teste("recusa bytes que não saberia regravar", () =>
{
    var dir = NovoSave("x"); File.WriteAllBytes(Game(dir), [.. "SiiNunit"u8, 0xff, 0xfe]);
    Erro<InvalidDataException>(() => SaveFile.Read(Game(dir)));
});
Teste("aplicar grava o save, a data e guarda o original", () =>
{
    var t = Exemplo.Save(); var dir = NovoSave(t);
    var backup = SaveFile.Commit(dir, t, SaveFile.SetMoney(t, 777), 99);
    Igual(777L, SaveFile.GetMoney(SaveFile.Read(Game(dir))));
    Igual(true, File.ReadAllText(Path.Combine(dir, "info.sii")).Contains(" time: 99\r\n"));
    Igual(t, File.ReadAllText(Path.Combine(backup, "game.sii")));
    Igual(2, Directory.GetFiles(dir).Length); // sem arquivo temporário sobrando
});
Teste("não apaga o progresso salvo pelo jogo com o painel aberto", () =>
{
    var t = Exemplo.Save(); var dir = NovoSave(t);
    var novo = SaveFile.SetXp(t, 2000); File.WriteAllText(Game(dir), novo);
    Erro<SaveFile.SaveChangedException>(() => SaveFile.Commit(dir, t, SaveFile.SetMoney(t, 777), null));
    Igual(novo, File.ReadAllText(Game(dir)));
});
Teste("duas aplicações seguidas guardam dois backups", () =>
{
    var t = Exemplo.Save(); var dir = NovoSave(t); var t2 = SaveFile.SetMoney(t, 1);
    var b1 = SaveFile.Commit(dir, t, t2, null); var b2 = SaveFile.Commit(dir, t2, SaveFile.SetMoney(t, 2), null);
    Igual(false, b1 == b2);
    Igual(t, File.ReadAllText(Path.Combine(b1, "game.sii")));
    Igual(t2, File.ReadAllText(Path.Combine(b2, "game.sii")));
});
Teste("falha ao gravar deixa o save como estava", () =>
{
    var t = Exemplo.Save(); var dir = NovoSave(t);
    foreach (var preso in new[] { "game.sii", "info.sii" })
    {
        using (new FileStream(Path.Combine(dir, preso), FileMode.Open, FileAccess.Read, FileShare.Read))
            try { SaveFile.Commit(dir, t, SaveFile.SetMoney(t, 777), 99); throw new InvalidOperationException("devia ter falhado: " + preso); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Igual(t, File.ReadAllText(Game(dir)));
        Igual(2, Directory.GetFiles(dir).Length);
    }
});
Teste("perfil novo, sem caminhão, pode ser alterado", () => Igual("", string.Join("; ", SaveFile.CheckMaster(Exemplo.Save(caminhao: false)))));
Teste("a conferência pega motorista contratado sem caminhão e referência quebrada", () =>
{
    var t = Exemplo.Save();
    Igual(true, SaveFile.CheckMaster(t.Replace("drivers[1]: null", "drivers[1]: driver.1")).Contains("garage.berlin motorista sem caminhão"));
    Igual(true, SaveFile.CheckMaster(t.Replace("accessories[0]: _nameless.a", "accessories[0]: _nameless.sumiu")).Count > 0);
});
Teste("compra garagem só onde ainda não tem", () =>
{
    var t = SaveFile.BuyGarages(Exemplo.Save(), ["berlin", "oslo"], 3); var g = SaveFile.Garages(t);
    Igual(2, g["berlin"]); Igual(3, g["oslo"]); Igual(0, g["koln"]);
    Igual(0, SaveFile.CheckMaster(t).Count);
});
Teste("libera só cidades que têm agência e tira as inválidas", () =>
{
    var jogo = new GameData(""); jogo.Agencies.UnionWith(["berlin", "oslo"]); jogo.Dealers.Add("koln"); jogo.MapIds.Add("123");
    var ruim = Exemplo.Save().Replace(" unlocked_recruitments: 0\r\n", " unlocked_recruitments: 1\r\n unlocked_recruitments[0]: koln\r\n")
        .Replace(" drivers_offer: 0\r\n", " drivers_offer: 1\r\n drivers_offer[0]: driver.1\r\n").Replace(" driver_pool[0]: driver.1\r\n", " driver_pool[0]: driver.2\r\n").Replace("driver_pool[1]: driver.2", "driver_pool[1]: driver.3").Replace("driver_pool[2]: driver.3", "driver_pool[2]: driver.4");
    var r = SaveFile.RemoveInvalidUnlocks(ruim, jogo);
    Igual(1, r.Agencies); Igual(0, SaveFile.GetRecruitmentsCount(r.Text)); Igual(true, r.Text.Contains("]: driver.1\r\n"));
    var t = SaveFile.RevealMap(SaveFile.UnlockAllDealers(SaveFile.UnlockAllRecruitments(SaveFile.VisitAllCities(r.Text), jogo), jogo), jogo);
    Igual(2, SaveFile.GetRecruitmentsCount(t)); Igual(1, SaveFile.GetDealersCount(t)); Igual(1, SaveFile.GetDiscoveredCount(t)); Igual(3, SaveFile.GetVisitedCount(t));
});
Teste("perfil veterano sai íntegro e com toda vaga ocupada", () =>
{
    var v = SaveFile.MakeVeteran(Exemplo.Save(), 365);
    Igual("", string.Join("; ", SaveFile.CheckMaster(v.Text, veteran: true)));
    Igual(3, v.Garages); Igual(4, v.Hired); Igual(1818L + 365 * 1440, v.GameTime);
    Igual(true, v.Jobs > 0);
});
Teste("veterano sem caminhão avisa em vez de quebrar", () => Erro<InvalidDataException>(() => SaveFile.MakeVeteran(Exemplo.Save(caminhao: false), 365)));

Directory.Delete(raiz, true);
Console.WriteLine(falhas == 0 ? "Tudo certo." : $"{falhas} falha(s).");
return falhas;

static class Exemplo
{
    public static string Save(bool caminhao = true)
    {
        var s = new StringBuilder("SiiNunit\n{\n");
        void U(string cab, params string[] linhas) => s.Append(cab).Append(" {\n").Append(string.Concat(linhas.Select(l => " " + l + "\n"))).Append("}\n\n");
        string L(string nome, params string[] v) => string.Join("\n ", v.Select((x, i) => $"{nome}[{i}]: {x}").Prepend($"{nome}: {v.Length}"));
        var ai = Enumerable.Range(1, 14).Select(i => "driver." + i).ToArray();
        string[] hab = ["adr: 0", "long_dist: 1", "heavy: 0", "fragile: 0", "urgent: 0", "mechanical: 0"];
        U("economy : _nameless.eco", ["bank: _nameless.bank", "player: _nameless.player", "game_progress: _nameless.gp", "game_time: 1818", "time_zone_name: \"\"",
            "total_distance: 10", "experience_points: 1530", .. hab, L("visited_cities", "berlin"), L("visited_cities_count", "4"), L("discovered_items"),
            L("drivers_offer"), L("driver_pool", ai), L("unlocked_dealers"), L("unlocked_recruitments"), "total_real_time: 5", "no_violation_distance_max: 1", "clean_distance_max: 1"]);
        U("bank : _nameless.bank", "money_account: 5000");
        var tem = caminhao ? new[] { "_nameless.truck" } : [];
        U("player : _nameless.player", "hq_city: berlin", "my_truck: " + (caminhao ? tem[0] : "null"), L("trucks", tem), L("truck_profit_logs", caminhao ? ["_nameless.tl"] : []),
            L("drivers", "driver.0"), L("driver_readiness_timer", "0"), L("driver_quit_warned", "false"));
        if (caminhao)
        {
            U("vehicle : _nameless.truck", "odometer: 100", "odometer_float_part: 0", L("accessories", "_nameless.a"));
            U("vehicle_accessory : _nameless.a", "wear: &3bd3845a");
            U("profit_log : _nameless.tl", L("stats_data"), "history_age: nil");
        }
        U("driver_player : driver.0", "profit_log: _nameless.l0");
        U("profit_log : _nameless.l0", L("stats_data"), "history_age: nil");
        foreach (var d in ai)
        {
            U("driver_ai : " + d, [.. hab, "hometown: \"\"", "current_city: \"\"", "state: 1", "experience_points: 405", "training_policy: 0", "profit_log: _nameless.l" + d[7..]]);
            U("profit_log : _nameless.l" + d[7..], L("stats_data"), "history_age: nil");
        }
        U("garage : garage.berlin", L("vehicles", caminhao ? tem[0] : "null", "null", "null"), L("drivers", "driver.0", "null", "null"), "status: 2", "profit_log: _nameless.gb");
        U("profit_log : _nameless.gb", L("stats_data"), "history_age: nil");
        foreach (var c in new[] { "oslo", "koln" })
        {
            U("garage : garage." + c, L("vehicles"), L("drivers"), "status: 0", "profit_log: _nameless.g" + c);
            U("profit_log : _nameless.g" + c, L("stats_data"), "history_age: nil");
        }
        U("company : company.volatile.firma.berlin", L("job_offer", "_nameless.job"));
        U("job_offer_data : _nameless.job", "cargo: cargo.areia", "target: \"firma.oslo\"", "expiration_time: 3000", "shortest_distance_km: 800");
        U("game_progress : _nameless.gp", "generic_transports: null");
        return s.Append("}\n").Replace("\n", "\r\n").ToString();
    }

    // Mesmo formato do jogo: ScsC, hmac (não conferido na leitura), iv, tamanho, AES(zlib(dados))
    public static byte[] Criptografar(byte[] dados)
    {
        using var z = new MemoryStream();
        using (var c = new ZLibStream(z, CompressionLevel.Fastest, true)) c.Write(dados);
        using var aes = Aes.Create();
        aes.Key = Convert.FromHexString("2a5fcb1791d22fb60245b3d8369ed0b2c27371563fbf1f3c9edf6b11825a5d0a");
        var tam = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(tam, dados.Length);
        return [.. "ScsC"u8, .. new byte[32], .. aes.IV, .. tam, .. aes.EncryptCbc(z.ToArray(), aes.IV)];
    }
}
