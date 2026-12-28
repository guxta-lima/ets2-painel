using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Ets2Painel;

/// Lê e grava o game.sii do ETS2. Aceita o formato criptografado (ScsC) e o texto puro (SiiNunit);
/// sempre grava em texto puro, que o jogo também carrega.
public static class SaveFile
{
    // Chave AES pública do formato ScsC (a mesma usada pelas ferramentas de decifrar save).
    static readonly byte[] Key =
    {
        0x2a,0x5f,0xcb,0x17,0x91,0xd2,0x2f,0xb6,0x02,0x45,0xb3,0xd8,0x36,0x9e,0xd0,0xb2,
        0xc2,0x73,0x71,0x56,0x3f,0xbf,0x1f,0x3c,0x9e,0xdf,0x6b,0x11,0x82,0x5a,0x5d,0x0a,
    };

    public static readonly string[] Skills = { "adr", "long_dist", "heavy", "fragile", "urgent", "mechanical" };
    public const int AdrMax = 63;   // ADR é bitmask das 6 classes
    public const int SkillMax = 6;

    const string BinaryHelp = "formato binário. No config.cfg do jogo, use: uset g_save_format \"2\" e salve de novo (veja o README).";

    static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    // Recusa bytes que não voltariam iguais na gravação, em vez de trocá-los por "?" sem avisar.
    static string Decode(byte[] b)
    {
        try { return Utf8.GetString(b); }
        catch (DecoderFallbackException) { throw new InvalidDataException("O save tem caracteres que o painel não consegue regravar."); }
    }

    public static string Read(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        string magic = Encoding.ASCII.GetString(b, 0, Math.Min(8, b.Length));
        if (magic.StartsWith("SiiNunit")) return Decode(b);
        if (magic.StartsWith("BSII")) throw new InvalidDataException(BinaryHelp);
        if (!magic.StartsWith("ScsC")) throw new InvalidDataException("Formato de save desconhecido.");

        // ScsC: magic(4) hmac(32) iv(16) tamanho(4) + AES-256-CBC(zlib(texto))
        using var aes = Aes.Create();
        aes.Key = Key;
        byte[] plain = aes.DecryptCbc(b.AsSpan(56), b.AsSpan(36, 16), PaddingMode.PKCS7);
        uint size = BitConverter.ToUInt32(b, 52);
        using var z = new ZLibStream(new MemoryStream(plain), CompressionMode.Decompress);
        using var o = new MemoryStream();
        z.CopyTo(o);
        if (o.Length != size) throw new InvalidDataException("Tamanho decifrado não confere; save corrompido?");
        var data = o.ToArray();
        if (data.AsSpan().StartsWith("BSII"u8)) throw new InvalidDataException(BinaryHelp);
        return Decode(data);
    }

    // Grava num arquivo ao lado e só então troca: se faltar luz ou espaço no meio, o save de antes continua inteiro.
    public static void Write(string path, string text)
    {
        var tmp = path + ".painel-tmp";
        try
        {
            using (var f = File.Create(tmp)) { f.Write(Utf8.GetBytes(text)); f.Flush(flushToDisk: true); }
            File.Move(tmp, path, overwrite: true);
        }
        catch { File.Delete(tmp); throw; }
    }

    public sealed class SaveChangedException() : Exception("o save mudou depois de aberto no painel");

    // Grava o save alterado e devolve a pasta do backup. "loaded" é o texto de onde as mudanças partiram:
    // se o jogo salvou nesse meio-tempo, para antes de apagar o progresso novo.
    public static string Commit(string saveDir, string loaded, string text, long? newTime)
    {
        string game = Path.Combine(saveDir, "game.sii"), info = Path.Combine(saveDir, "info.sii");
        if (Read(game) != loaded) throw new SaveChangedException();
        var newInfo = newTime is long nt && File.Exists(info) ? SetInfoTime(Read(info), nt) : null; // data na tela de carregar
        var backup = Backup(saveDir, "");
        Write(game, text);
        try { if (newInfo != null) Write(info, newInfo); }
        catch { File.Copy(Path.Combine(backup, "game.sii"), game, true); throw; }
        return backup;
    }

    // Fica fora de save\ para não aparecer como save no jogo nem no painel.
    public static string Backup(string saveDir, string tag)
    {
        saveDir = saveDir.TrimEnd('\\');
        var profile = Path.GetDirectoryName(Path.GetDirectoryName(saveDir))!;
        string backup;
        // o nome vai até o segundo: espera o próximo em vez de escrever por cima do backup anterior
        while (Directory.Exists(backup = Path.Combine(profile, "backups_painel",
            Path.GetFileName(saveDir) + tag + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss")))) Thread.Sleep(100);
        Directory.CreateDirectory(backup);
        foreach (var f in Directory.GetFiles(saveDir)) File.Copy(f, Path.Combine(backup, Path.GetFileName(f)));
        return backup;
    }

    // Trecho [início, fim) de uma unidade "tipo : id {" ... "}".
    static (int start, int end) Unit(string text, string headerPattern)
    {
        var m = Regex.Match(text, "^" + headerPattern + @" \{\r?$", RegexOptions.Multiline);
        if (!m.Success) throw new InvalidDataException($"Unidade não encontrada: {headerPattern}");
        var close = Regex.Match(text[m.Index..], @"^\}", RegexOptions.Multiline);
        return (m.Index, m.Index + close.Index);
    }

    static (int start, int end) Economy(string t) => Unit(t, @"economy : \S+");

    static (int start, int end) Bank(string t)
    {
        var (s, e) = Economy(t);
        var id = Regex.Match(t[s..e], @"^\s*bank: (\S+)\r?$", RegexOptions.Multiline);
        if (!id.Success) throw new InvalidDataException("Banco não encontrado no save.");
        return Unit(t, "bank : " + Regex.Escape(id.Groups[1].Value));
    }

    static Regex Field(string name) => new(@"^(\s*" + name + @": )(-?\d+)\r?$", RegexOptions.Multiline);

    static long Get(string t, (int start, int end) r, string name)
    {
        var m = Field(name).Match(t, r.start, r.end - r.start);
        if (!m.Success) throw new InvalidDataException($"Campo não encontrado: {name}");
        return long.Parse(m.Groups[2].Value);
    }

    static string Set(string t, (int start, int end) r, string name, long value)
    {
        var m = Field(name).Match(t, r.start, r.end - r.start);
        if (!m.Success) throw new InvalidDataException($"Campo não encontrado: {name}");
        var g = m.Groups[2];
        return t[..g.Index] + value + t[(g.Index + g.Length)..];
    }

    public static long GetMoney(string t) => Get(t, Bank(t), "money_account");
    public static string SetMoney(string t, long v) => Set(t, Bank(t), "money_account", v);
    public static long GetXp(string t) => Get(t, Economy(t), "experience_points");
    public static string SetXp(string t, long v) => Set(t, Economy(t), "experience_points", v);
    // Todas as cidades do mapa, tiradas das empresas e garagens que o próprio save registra.
    public static List<string> AllCities(string t) =>
        Regex.Matches(t, @"^(?:company : company\.volatile\.[^.\s]+|garage : garage)\.(\w+) \{", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value).Distinct().ToList();

    static readonly Regex VisitedBlock = new(
        @"^ visited_cities: \d+\r?\n(?: visited_cities\[\d+\]: (?<c>\S+)\r?\n)*" +
        @" visited_cities_count: \d+\r?\n(?: visited_cities_count\[\d+\]: (?<n>\d+)\r?\n)*",
        RegexOptions.Multiline);

    static Match Visited(string t)
    {
        var (s, e) = Economy(t);
        var m = VisitedBlock.Match(t, s, e - s);
        if (!m.Success) throw new InvalidDataException("Lista de cidades visitadas não encontrada.");
        return m;
    }

    public static int GetVisitedCount(string t) => Visited(t).Groups["c"].Captures.Count;

    // Marca todas as cidades como visitadas; as já visitadas mantêm a contagem de visitas.
    public static string VisitAllCities(string t)
    {
        var m = Visited(t);
        var cities = m.Groups["c"].Captures.Select(c => c.Value).ToList();
        var counts = m.Groups["n"].Captures.Select(c => c.Value).ToList();
        if (counts.Count != cities.Count) throw new InvalidDataException("Lista de cidades visitadas inconsistente.");
        foreach (var c in AllCities(t).Where(c => !cities.Contains(c))) { cities.Add(c); counts.Add("1"); }

        var nl = m.Value.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new StringBuilder();
        sb.Append($" visited_cities: {cities.Count}{nl}");
        for (int i = 0; i < cities.Count; i++) sb.Append($" visited_cities[{i}]: {cities[i]}{nl}");
        sb.Append($" visited_cities_count: {counts.Count}{nl}");
        for (int i = 0; i < counts.Count; i++) sb.Append($" visited_cities_count[{i}]: {counts[i]}{nl}");
        return t[..m.Index] + sb + t[(m.Index + m.Length)..];
    }

    // Lista "nome: N" + "nome[i]: valor" dentro da unidade economy.
    static Match ArrayBlock(string t, string name)
    {
        var (s, e) = Economy(t);
        var m = new Regex($@"^ {name}: \d+\r?\n(?: {name}\[\d+\]: (?<v>\S+)\r?\n)*", RegexOptions.Multiline).Match(t, s, e - s);
        if (!m.Success) throw new InvalidDataException($"Lista não encontrada no save: {name}");
        return m;
    }

    static int ArrayCount(string t, string name) => ArrayBlock(t, name).Groups["v"].Captures.Count;

    // Acrescenta os valores que faltam, mantendo os que já existem e a ordem deles.
    static string ArrayAddAll(string t, string name, IEnumerable<string> values)
    {
        var m = ArrayBlock(t, name);
        var list = m.Groups["v"].Captures.Select(c => c.Value).ToList();
        var have = list.ToHashSet();
        list.AddRange(values.Where(have.Add));
        var nl = m.Value.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new StringBuilder(list.Count * 48);
        sb.Append($" {name}: {list.Count}{nl}");
        for (int i = 0; i < list.Count; i++) sb.Append($" {name}[{i}]: {list[i]}{nl}");
        return t[..m.Index] + sb + t[(m.Index + m.Length)..];
    }

    public static int GetDiscoveredCount(string t) => ArrayCount(t, "discovered_items");
    public static int GetDealersCount(string t) => ArrayCount(t, "unlocked_dealers");
    public static int GetRecruitmentsCount(string t) => ArrayCount(t, "unlocked_recruitments");

    static List<string> ArrayValues(string t, string name) => ArrayBlock(t, name).Groups["v"].Captures.Select(c => c.Value).ToList();

    static string ArraySet(string t, string name, IList<string> list)
    {
        var m = ArrayBlock(t, name);
        var nl = m.Value.Contains("\r\n") ? "\r\n" : "\n";
        var sb = new StringBuilder(list.Count * 48);
        sb.Append($" {name}: {list.Count}{nl}");
        for (int i = 0; i < list.Count; i++) sb.Append($" {name}[{i}]: {list[i]}{nl}");
        return t[..m.Index] + sb + t[(m.Index + m.Length)..];
    }

    // Só as cidades que têm concessionária/agência no mapa desta cópia do jogo.
    // Liberar cidade sem agência faz o jogo travar ao abrir a lista de motoristas.
    public static List<string> DealerCities(string t, GameData g) => AllCities(t).Where(g.Dealers.Contains).ToList();
    public static List<string> AgencyCities(string t, GameData g) => AllCities(t).Where(g.Agencies.Contains).ToList();
    public static string UnlockAllDealers(string t, GameData g) => ArrayAddAll(t, "unlocked_dealers", DealerCities(t, g));
    public static string UnlockAllRecruitments(string t, GameData g) => ArrayAddAll(t, "unlocked_recruitments", AgencyCities(t, g));

    public record RepairResult(string Text, int Agencies, int Dealers);

    // Tira do save as agências/concessionárias liberadas em cidades que não têm uma (versões antigas do painel
    // liberavam todas as cidades). drivers_offer anda junto com unlocked_recruitments: a oferta da cidade
    // removida volta para o driver_pool.
    public static RepairResult RemoveInvalidUnlocks(string t, GameData g)
    {
        var rec = ArrayValues(t, "unlocked_recruitments");
        var bad = Enumerable.Range(0, rec.Count).Where(i => !g.Agencies.Contains(rec[i])).ToHashSet();
        if (bad.Count > 0)
        {
            var offers = ArrayValues(t, "drivers_offer");
            var back = offers.Where((_, i) => bad.Contains(i)).ToList();
            t = ArraySet(t, "unlocked_recruitments", rec.Where((_, i) => !bad.Contains(i)).ToList());
            t = ArraySet(t, "drivers_offer", offers.Where((_, i) => !bad.Contains(i)).ToList());
            var pool = ArrayValues(t, "driver_pool");
            t = ArraySet(t, "driver_pool", pool.Concat(back.Where(d => d != "null" && !pool.Contains(d))).ToList());
        }
        var dl = ArrayValues(t, "unlocked_dealers");
        var okDl = dl.Where(g.Dealers.Contains).ToList();
        if (okDl.Count != dl.Count) t = ArraySet(t, "unlocked_dealers", okDl);
        return new RepairResult(t, bad.Count, dl.Count - okDl.Count);
    }

    // Marca todas as estradas e prefabs do mapa como descobertos (mantém os já descobertos).
    public static string RevealMap(string t, GameData g) => ArrayAddAll(t, "discovered_items", g.MapIds);

    // ---------- garagens ----------
    // status do jogo: 0 = não comprada, 6 = pequena (1 vaga), 2 = média (3 vagas), 3 = grande (5 vagas)
    public static readonly (int status, int slots, string name)[] GarageSizes = { (6, 1, "Pequena"), (2, 3, "Média"), (3, 5, "Grande") };

    static readonly Regex GarageUnit = new(@"^garage : garage\.(?<city>\w+) \{\r?\n(?<body>(?:(?!\}).*\r?\n)*?)\}", RegexOptions.Multiline);

    // Cidade → status atual de cada garagem do mapa.
    public static Dictionary<string, int> Garages(string t) =>
        GarageUnit.Matches(t).ToDictionary(m => m.Groups["city"].Value,
            m => int.Parse(Regex.Match(m.Groups["body"].Value, @"^ status: (\d+)", RegexOptions.Multiline).Groups[1].Value));

    // Compra as garagens indicadas (só as que ainda não são suas), com vagas vazias.
    public static string BuyGarages(string t, IEnumerable<string> cities, int status)
    {
        int slots = GarageSizes.First(g => g.status == status).slots;
        var want = cities.ToHashSet();
        return GarageUnit.Replace(t, m =>
        {
            if (!want.Contains(m.Groups["city"].Value)) return m.Value;
            var body = m.Groups["body"].Value;
            if (!Regex.IsMatch(body, @"^ status: 0\r?$", RegexOptions.Multiline)) return m.Value; // já é sua
            var nl = m.Value.Contains("\r\n") ? "\r\n" : "\n";
            string Slots(string name) =>
                $" {name}: {slots}{nl}" + string.Concat(Enumerable.Range(0, slots).Select(i => $" {name}[{i}]: null{nl}"));
            body = Regex.Replace(body, @"^ vehicles: 0\r?\n", _ => Slots("vehicles"), RegexOptions.Multiline);
            body = Regex.Replace(body, @"^ drivers: 0\r?\n", _ => Slots("drivers"), RegexOptions.Multiline);
            body = Regex.Replace(body, @"^ status: 0(\r?)$", $" status: {status}$1", RegexOptions.Multiline);
            return $"garage : garage.{m.Groups["city"].Value} {{{nl}{body}}}";
        });
    }

    // ---------- utilitários de unidades (usados pelo perfil veterano) ----------

    static readonly Regex AnyUnit = new(@"^(?<type>\w+) : (?<id>\S+) \{\r?\n(?<body>.*?)^\}", RegexOptions.Multiline | RegexOptions.Singleline);

    static Regex ArrRx(string name) => new($@"^ {Regex.Escape(name)}: \d+\r?\n(?: {Regex.Escape(name)}\[\d+\]: [^\r\n]*\r?\n)*", RegexOptions.Multiline);

    static List<string> GetArr(string unit, string name) =>
        Regex.Matches(unit, $@"^ {Regex.Escape(name)}\[\d+\]: ([^\r\n]*)", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();

    static string SetArr(string unit, string name, IList<string> vals, string nl)
    {
        var rx = ArrRx(name);
        if (!rx.IsMatch(unit)) throw new InvalidDataException($"Lista não encontrada no save: {name}");
        var sb = new StringBuilder($" {name}: {vals.Count}{nl}");
        for (int i = 0; i < vals.Count; i++) sb.Append($" {name}[{i}]: {vals[i]}{nl}");
        return rx.Replace(unit, _ => sb.ToString(), 1);
    }

    static string GetVal(string unit, string name) =>
        Regex.Match(unit, $@"^ {Regex.Escape(name)}: ([^\r\n]*)", RegexOptions.Multiline).Groups[1].Value;

    static string SetVal(string unit, string name, string val)
    {
        var rx = new Regex($@"^( {Regex.Escape(name)}: )[^\r\n]*", RegexOptions.Multiline);
        if (!rx.IsMatch(unit)) throw new InvalidDataException($"Campo não encontrado no save: {name}");
        return rx.Replace(unit, m => m.Groups[1].Value + val, 1);
    }

    static string WithId(string unit, string id) =>
        Regex.Replace(unit, @"^(\w+ : )\S+( \{)", m => m.Groups[1].Value + id + m.Groups[2].Value);


    // ---------- perfil veterano ----------
    // Garagens lotadas (5 motoristas + 5 caminhões) até acabarem os motoristas do jogo, calendário avançado
    // e 14 dias de histórico de fretes (tirados das ofertas reais do save) em motoristas, garagens e caminhões.
    public record VeteranResult(string Text, int FullGarages, int Garages, int Drivers, int Hired, int Cloned, int Parked, int Jobs, int Week, long GameTime);

    static string AddNum(string unit, string field, long add) =>
        Regex.Replace(unit, $@"^( {Regex.Escape(field)}: )(\d+)", m => m.Groups[1].Value + (long.Parse(m.Groups[2].Value) + add), RegexOptions.Multiline);

    // Tudo que guarda horário absoluto do jogo anda junto com o relógio.
    static string ShiftTime(string type, string u, long minutes, int days) => type switch
    {
        "economy_event" => AddNum(u, "time", minutes),
        "job_offer_data" => AddNum(u, "expiration_time", minutes),
        "job_info" => Regex.Replace(u, @"^( start_time: )([1-9]\d*)", m => m.Groups[1].Value + (long.Parse(m.Groups[2].Value) + minutes), RegexOptions.Multiline),
        "delivery_log_entry" => Regex.Replace(u, @"^( params\[(?:0|15)\]: )([1-9]\d*)\r?$", m => m.Groups[1].Value + (long.Parse(m.Groups[2].Value) + minutes), RegexOptions.Multiline),
        "profit_log_entry" => AddNum(u, "timestamp_day", days),
        _ => u,
    };

    public static VeteranResult MakeVeteran(string t, int days)
    {
        const int Slots = 5, KeepInPool = 10, HistoryDays = 14, DriverDays = 7;
        var rnd = new Random(days * 7919 + t.Length);
        var nl = t.Contains("\r\n") ? "\r\n" : "\n";
        var all = AnyUnit.Matches(t).Select(m => (type: m.Groups["type"].Value, id: m.Groups["id"].Value, text: m.Value)).ToList();
        var units = all.ToDictionary(u => u.id, u => u.text);
        var changed = new Dictionary<string, string>();
        string U(string id) => changed.TryGetValue(id, out var v) ? v : units[id];
        int n = 0;
        string NewId()
        {
            string id;
            do { id = $"_nameless.2b0.{n >> 16:x4}.{n & 0xffff:x4}"; n++; } while (units.ContainsKey(id));
            return id;
        }
        var add = new StringBuilder();

        var ecoId = all.Single(u => u.type == "economy").id;
        var playerId = all.Single(u => u.type == "player").id;
        var player = U(playerId);
        var meId = all.FirstOrDefault(u => u.type == "driver_player").id ?? "";
        var myTruck = GetVal(player, "my_truck");
        var truckIds = GetArr(player, "trucks");
        var tmplId = myTruck is "" or "null" ? truckIds.FirstOrDefault() ?? "" : myTruck;
        if (!units.ContainsKey(tmplId)) throw new InvalidDataException("Você precisa ter pelo menos um caminhão para servir de modelo.");
        var tmplVeh = units[tmplId];
        var tmplAcc = GetArr(tmplVeh, "accessories").Select(a => units[a]).ToList();
        var newTrucks = new List<string>(); var newLogs = new List<string>();
        string CloneTruck(long odometer)
        {
            var acc = new List<string>();
            foreach (var a in tmplAcc)
            {
                var id = NewId(); acc.Add(id);
                add.Append(Regex.Replace(WithId(a, id), @"^ wear: [^\r\n]*", " wear: 0", RegexOptions.Multiline)).Append(nl).Append(nl);
            }
            var vid = NewId();
            var v = SetArr(WithId(tmplVeh, vid), "accessories", acc, nl);
            v = Regex.Replace(v, @"^ (odometer_float_part|trip_fuel|trip_distance): [^\r\n]*", m => $" {m.Groups[1].Value}: 0", RegexOptions.Multiline);
            v = SetVal(v, "odometer", odometer.ToString());
            add.Append(v).Append(nl).Append(nl);
            var log = NewId();
            add.Append($"profit_log : {log} {{{nl} stats_data: 0{nl} history_age: nil{nl}}}{nl}{nl}");
            newTrucks.Add(vid); newLogs.Add(log);
            return vid;
        }
        long Odo() => rnd.NextInt64(days * 250L, days * 900L + 1);

        // contrata do driver_pool (mesma regra do master: quem está nas agências não entra)
        var eco = U(ecoId);
        var poolIds = GetArr(eco, "driver_pool");
        var offered = GetArr(eco, "drivers_offer").ToHashSet();
        var free = poolIds.Where(d => !offered.Contains(d) && units.TryGetValue(d, out var x)
            && GetVal(x, "state") == "1" && GetVal(x, "hometown") == "\"\"").ToList();
        var hired = free.Take(Math.Max(0, free.Count - KeepInPool)).ToList();
        var hiredSet = hired.ToHashSet();
        eco = SetArr(eco, "driver_pool", poolIds.Where(d => !hiredSet.Contains(d)).ToList(), nl);

        var oldDrivers = GetArr(player, "drivers");
        var ai = oldDrivers.Where(d => d != meId && units.TryGetValue(d, out var x) && x.StartsWith("driver_ai")).Concat(hired).Distinct().ToList();

        // garagens: sede primeiro, depois as cidades com mais empresas
        var weight = all.Where(u => u.type == "company").Select(u => u.id.Split('.')).Where(p => p.Length == 4)
            .GroupBy(p => p[3]).ToDictionary(g => g.Key, g => g.Count());
        var hq = GetVal(player, "hq_city");
        var garages = all.Where(u => u.type == "garage").Select(u =>
        {
            var g = U(u.id); var veh = GetArr(g, "vehicles"); var drv = GetArr(g, "drivers");
            while (veh.Count < Slots) veh.Add("null");
            while (drv.Count < Slots) drv.Add("null");
            return (id: u.id, city: u.id["garage.".Length..], veh, drv);
        }).ToList();
        var trucksInGarages = new Queue<string>(garages.SelectMany(g => g.veh).Where(v => v != "null" && v != myTruck));
        var meGarage = garages.FirstOrDefault(g => g.drv.Contains(meId));
        int meSlot = meGarage.id == null ? -1 : meGarage.drv.IndexOf(meId);
        foreach (var g in garages) for (int s = 0; s < Slots; s++) { g.veh[s] = "null"; g.drv[s] = "null"; }
        if (meSlot >= 0) { meGarage.drv[meSlot] = meId; meGarage.veh[meSlot] = myTruck is "" or "null" ? "null" : myTruck; }
        var order = garages.OrderByDescending(g => g.id == meGarage.id).ThenByDescending(g => g.city == hq)
            .ThenByDescending(g => weight.GetValueOrDefault(g.city)).ThenBy(g => g.city).ToList();

        var placed = new List<(string driver, string truck, int gi)>();
        int di = 0, cloned = 0;
        for (int gi = 0; gi < order.Count && di < ai.Count; gi++)
            for (int s = 0; s < Slots && di < ai.Count; s++)
                if (order[gi].drv[s] == "null")
                {
                    var d = ai[di++];
                    order[gi].drv[s] = d;
                    string v;
                    if (trucksInGarages.Count > 0) { v = trucksInGarages.Dequeue(); changed[v] = SetVal(U(v), "odometer", Odo().ToString()); }
                    else { v = CloneTruck(Odo()); cloned++; }
                    order[gi].veh[s] = v;
                    placed.Add((d, v, gi));
                }
        // toda vaga ganha caminhão: os que sobraram e, faltando, cópias do modelo (ficam parados sem motorista)
        int parked = 0;
        foreach (var g in order)
            for (int s = 0; s < Slots; s++)
                if (g.veh[s] == "null")
                {
                    if (trucksInGarages.Count > 0) g.veh[s] = trucksInGarages.Dequeue();
                    else { g.veh[s] = CloneTruck(Odo()); cloned++; }
                    parked++;
                }
        int fullGarages = order.Count(g => g.drv.All(d => d != "null"));

        foreach (var g in garages)
            changed[g.id] = SetVal(SetArr(SetArr(U(g.id), "vehicles", g.veh, nl), "drivers", g.drv, nl), "status", "3");

        // motoristas veteranos: cidade da garagem, habilidades no máximo, experiência alta e variada
        foreach (var (d, _, gi) in placed)
        {
            var du = U(d);
            du = SetVal(du, "hometown", order[gi].city); du = SetVal(du, "current_city", order[gi].city);
            if (hiredSet.Contains(d)) { du = SetVal(du, "state", "4"); du = SetVal(du, "training_policy", "1"); }
            foreach (var s in Skills) du = SetVal(du, s, s == "adr" ? AdrMax.ToString() : SkillMax.ToString());
            changed[d] = SetVal(du, "experience_points", rnd.Next(150_000, 1_500_000).ToString());
        }

        player = SetArr(player, "trucks", truckIds.Concat(newTrucks).ToList(), nl);
        var truckLogs = GetArr(player, "truck_profit_logs").Concat(newLogs).ToList();
        player = SetArr(player, "truck_profit_logs", truckLogs, nl);
        player = SetArr(player, "drivers", oldDrivers.Concat(hired).ToList(), nl);
        player = SetArr(player, "driver_readiness_timer", GetArr(player, "driver_readiness_timer").Concat(hired.Select(_ => "0")).ToList(), nl);
        player = SetArr(player, "driver_quit_warned", GetArr(player, "driver_quit_warned").Concat(hired.Select(_ => "false")).ToList(), nl);
        changed[playerId] = player;
        var allTrucks = truckIds.Concat(newTrucks).ToList();
        var truckLog = allTrucks.Zip(truckLogs).ToDictionary(x => x.First, x => x.Second);

        // relógio
        long minutes = days * 1440L;
        long gameTime = long.Parse(GetVal(eco, "game_time")) + minutes;
        int today = (int)(gameTime / 1440);

        // fretes de verdade: as ofertas que as empresas do save têm agora
        var offerSrc = new Dictionary<string, string[]>();
        foreach (var c in all.Where(u => u.type == "company"))
        {
            var p = c.id.Split('.');
            if (p.Length == 4) foreach (var o in GetArr(c.text, "job_offer")) offerSrc[o] = p;
        }
        var jobs = all.Where(u => u.type == "job_offer_data" && offerSrc.ContainsKey(u.id)).Select(u =>
        {
            var cargo = GetVal(u.text, "cargo"); var target = GetVal(u.text, "target").Trim('"').Split('.');
            int.TryParse(GetVal(u.text, "shortest_distance_km"), out var km);
            return (src: offerSrc[u.id], cargo: cargo.StartsWith("cargo.") ? cargo[6..] : "", target, km);
        }).Where(j => j.cargo != "" && j.target.Length == 2 && j.km > 0).ToList();

        var logAdd = new Dictionary<string, List<(int day, string id)>>();
        void Entry(string log, int day, string body)
        {
            var id = NewId();
            add.Append($"profit_log_entry : {id} {{{nl}{body}}}{nl}{nl}");
            if (!logAdd.TryGetValue(log, out var l)) logAdd[log] = l = new();
            l.Add((day, id));
        }
        int jobCount = 0; long fleetKm = 0;
        if (jobs.Count > 0)
            foreach (var (d, v, gi) in placed)
            {
                var dLog = GetVal(U(d), "profit_log"); var gLog = GetVal(U(order[gi].id), "profit_log");
                truckLog.TryGetValue(v, out var tLog);
                for (int k = HistoryDays - 1; k >= 0; k--)
                {
                    if (rnd.NextDouble() < 0.1) continue; // folga
                    int count = rnd.NextDouble() < 0.35 ? 2 : 1;
                    for (int j = 0; j < count; j++)
                    {
                        var job = jobs[rnd.Next(jobs.Count)];
                        long rev = (long)(job.km * (24 + rnd.NextDouble() * 10)) + 400;
                        long wage = (long)(rev * (0.35 + rnd.NextDouble() * 0.1));
                        long fuel = (long)(job.km * (1.4 + rnd.NextDouble() * 0.4));
                        long maint = rnd.Next(120, 600);
                        int day = today - k;
                        var body = $" revenue: {rev}{nl} wage: {wage}{nl} maintenance: {maint}{nl} fuel: {fuel}{nl} distance: {job.km}{nl}" +
                                   $" distance_on_job: true{nl} cargo_count: 1{nl} cargo: {job.cargo}{nl}" +
                                   $" source_city: {job.src[3]}{nl} source_company: {job.src[2]}{nl}" +
                                   $" destination_city: {job.target[1]}{nl} destination_company: {job.target[0]}{nl} timestamp_day: {day}{nl}";
                        if (k < DriverDays && dLog is not ("" or "null")) Entry(dLog, day, body);
                        if (gLog is not ("" or "null")) Entry(gLog, day, body);
                        if (tLog != null) Entry(tLog, day, body);
                        jobCount++; fleetKm += job.km;
                    }
                }
            }
        // entradas novas (mais antigas) antes das que já existiam
        foreach (var (log, entries) in logAdd)
        {
            var lu = units.ContainsKey(log) || changed.ContainsKey(log) ? U(log) : null;
            if (lu == null) // log de caminhão clonado: está no texto novo
            {
                var cur = Regex.Match(add.ToString(), $@"^profit_log : {Regex.Escape(log)} \{{\r?\n.*?^\}}", RegexOptions.Multiline | RegexOptions.Singleline);
                var nu = SetArr(cur.Value, "stats_data", entries.OrderBy(e => e.day).Select(e => e.id).ToList(), nl);
                add.Replace(cur.Value, nu);
                continue;
            }
            changed[log] = SetArr(lu, "stats_data", entries.OrderBy(e => e.day).Select(e => e.id).Concat(GetArr(lu, "stats_data")).ToList(), nl);
        }

        // estatísticas do próprio jogador proporcionais à idade do perfil
        long myKm = days * (long)rnd.Next(280, 420), myJobs = myKm / 450;
        eco = SetVal(eco, "game_time", gameTime.ToString());
        eco = AddNum(eco, "total_distance", myKm);
        eco = AddNum(eco, "total_real_time", days * 40L);
        eco = AddNum(eco, "no_violation_distance_max", myKm / 3);
        eco = AddNum(eco, "clean_distance_max", myKm / 8);
        changed[ecoId] = eco;
        var gp = all.FirstOrDefault(u => u.type == "game_progress").id;
        if (gp != null)
        {
            var gen = GetVal(U(gp), "generic_transports");
            if (units.ContainsKey(gen))
            {
                var tu = AddNum(AddNum(AddNum(U(gen), "distance", myKm), "time", myKm * 11 / 10), "money", myKm * 28);
                var adr = GetArr(tu, "count_per_adr");
                if (adr.Count > 0) { adr[0] = (long.Parse(adr[0]) + myJobs).ToString(); tu = SetArr(tu, "count_per_adr", adr, nl); }
                changed[gen] = tu;
            }
        }

        var r = AnyUnit.Replace(t, m =>
        {
            var id = m.Groups["id"].Value;
            return ShiftTime(m.Groups["type"].Value, changed.TryGetValue(id, out var v) ? v : m.Value, minutes, days);
        });
        int end = r.LastIndexOf('}');
        r = r[..end] + add + r[end..];
        return new VeteranResult(r, fullGarages, garages.Count, placed.Count, hired.Count, cloned, parked, jobCount, today / 7 + 1, gameTime);
    }

    // Resumo da frota para a tela: garagens suas, vagas, caminhões nelas, motoristas contratados e quantos ainda dá pra contratar.
    public record Fleet(int Owned, int Slots, int Trucks, int Hired, int Available, int Offers);
    public static Fleet FleetInfo(string t)
    {
        int owned = 0, slots = 0, trucks = 0;
        foreach (Match m in GarageUnit.Matches(t))
        {
            var body = m.Groups["body"].Value;
            if (GetVal(body, "status") is "0" or "") continue;
            owned++;
            var veh = GetArr(body, "vehicles"); slots += veh.Count; trucks += veh.Count(v => v != "null");
        }
        var pl = AnyUnit.Matches(t).First(m => m.Groups["type"].Value == "player").Value;
        var me = Regex.Match(t, @"^driver_player : (\S+)", RegexOptions.Multiline).Groups[1].Value;
        int hired = GetArr(pl, "drivers").Count(d => d != me);
        var offers = ArrayValues(t, "drivers_offer");
        var off = offers.ToHashSet();
        int avail = ArrayValues(t, "driver_pool").Count(d => !off.Contains(d));
        return new Fleet(owned, slots, trucks, hired, avail, offers.Count);
    }

    // info.sii guarda o horário mostrado na tela de carregar
    public static string SetInfoTime(string info, long gameTime) => SetVal(info, "time", gameTime.ToString());

    // Conferência de integridade feita antes de gravar: ids únicos, referências existentes, listas paralelas do mesmo tamanho,
    // vagas de acordo com o tamanho da garagem. veteran: além disso, toda garagem grande e toda vaga com caminhão.
    public static List<string> CheckMaster(string t, bool veteran = false)
    {
        var p = new List<string>();
        var all = AnyUnit.Matches(t).Select(m => (type: m.Groups["type"].Value, id: m.Groups["id"].Value, text: m.Value)).ToList();
        foreach (var d in all.GroupBy(u => u.id).Where(g => g.Count() > 1)) p.Add("id repetido: " + d.Key);
        var ids = all.Select(u => u.id).ToHashSet();
        var me = all.FirstOrDefault(u => u.type == "driver_player").id; // perfil novo: o jogador ocupa a vaga antes de ter caminhão
        foreach (var g in all.Where(u => u.type == "garage"))
        {
            var st = GetVal(g.text, "status");
            int slots = st == "0" ? 0 : GarageSizes.FirstOrDefault(s => s.status.ToString() == st).slots;
            if (veteran && st != "3") p.Add($"{g.id} não é grande");
            var veh = GetArr(g.text, "vehicles");
            var drv = GetArr(g.text, "drivers");
            if (veh.Count != slots || drv.Count != slots) p.Add($"{g.id} vagas não batem com o tamanho");
            if (veh.Any(v => v != "null" && !ids.Contains(v))) p.Add($"{g.id} caminhão inexistente na vaga");
            if (drv.Any(d => d != "null" && !ids.Contains(d))) p.Add($"{g.id} motorista inexistente na vaga");
            if (veh.Count == drv.Count && Enumerable.Range(0, veh.Count).Any(i => drv[i] != "null" && drv[i] != me && veh[i] == "null")) p.Add($"{g.id} motorista sem caminhão");
            if (veteran && veh.Contains("null")) p.Add($"{g.id} vaga sem caminhão");
        }
        var allVeh = all.Where(u => u.type == "garage").SelectMany(u => GetArr(u.text, "vehicles")).Where(v => v != "null").ToList();
        if (allVeh.Count != allVeh.Distinct().Count()) p.Add("caminhão em duas vagas");
        foreach (var v in all.Where(u => u.type == "profit_log").SelectMany(u => GetArr(u.text, "stats_data"))) if (!ids.Contains(v)) p.Add("registro de lucro faltando: " + v);
        var ecoT = all.Single(u => u.type == "economy").text;
        int today = (int)(long.Parse(GetVal(ecoT, "game_time")) / 1440);
        foreach (var e in all.Where(u => u.type == "profit_log_entry"))
            if (int.TryParse(GetVal(e.text, "timestamp_day"), out var day) && day > today) { p.Add($"registro no futuro: dia {day} > {today}"); break; }
        var pl = all.Single(u => u.type == "player").text;
        var trucks = GetArr(pl, "trucks");
        if (trucks.Count != GetArr(pl, "truck_profit_logs").Count) p.Add("trucks x truck_profit_logs");
        var drivers = GetArr(pl, "drivers");
        if (drivers.Count != GetArr(pl, "driver_readiness_timer").Count || drivers.Count != GetArr(pl, "driver_quit_warned").Count) p.Add("drivers x listas");
        if (drivers.Count != drivers.Distinct().Count()) p.Add("motorista repetido no player");
        var eco = all.Single(u => u.type == "economy").text;
        var avail = GetArr(eco, "driver_pool").Concat(GetArr(eco, "drivers_offer")).ToHashSet();
        foreach (var d in drivers.Where(avail.Contains)) p.Add("contratado e também disponível na economia: " + d);
        var offersN = GetArr(eco, "drivers_offer").Count;
        if (offersN > GetArr(eco, "unlocked_recruitments").Count) p.Add("mais ofertas de motorista que agências liberadas");
        foreach (var v in trucks.Concat(GetArr(pl, "truck_profit_logs")).Concat(drivers)) if (!ids.Contains(v)) p.Add("referência quebrada: " + v);
        foreach (var v in all.Where(u => u.type == "vehicle").SelectMany(u => GetArr(u.text, "accessories"))) if (!ids.Contains(v)) p.Add("acessório faltando: " + v);
        var inGarages = all.Where(u => u.type == "garage").SelectMany(u => GetArr(u.text, "drivers")).Where(d => d != "null").ToList();
        if (inGarages.Count != inGarages.Distinct().Count()) p.Add("motorista em duas garagens");
        return p;
    }

    public static long GetSkill(string t, string s) => Get(t, Economy(t), s);
    public static string SetSkill(string t, string s, long v) => Set(t, Economy(t), s, v);
}
