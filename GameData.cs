using System.IO.Compression;
using System.Text;
using Microsoft.Win32;

namespace Ets2Painel;

/// O que o painel precisa saber do jogo, lido dos .scs da pasta escolhida (nada é gravado lá):
/// cidades com agência de recrutamento, cidades com concessionária e os trechos do mapa.
/// Assim cada cópia/versão do jogo usa os próprios dados, sem lista fixa embutida.
public sealed class GameData
{
    public string Folder { get; }
    public HashSet<string> Cities { get; } = new();
    public HashSet<string> Agencies { get; } = new();
    public HashSet<string> Dealers { get; } = new();
    public List<string> MapIds { get; } = new();
    public List<string> MapPacks { get; } = new(); // base + DLCs de mapa encontradas

    internal GameData(string folder) => Folder = folder;

    public static bool LooksLikeGame(string? dir) =>
        dir != null && File.Exists(Path.Combine(dir, "base.scs")) && File.Exists(Path.Combine(dir, "def.scs"));

    // Pasta lembrada, jogo aberto agora ou instalação da Steam.
    public static string? Detect(string? remembered)
    {
        if (LooksLikeGame(remembered)) return remembered;
        try
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("eurotrucks2"))
            {
                var exe = p.MainModule?.FileName; // ...\bin\win_x64\eurotrucks2.exe
                var dir = exe == null ? null : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!, "..", ".."));
                if (LooksLikeGame(dir)) return dir;
            }
        }
        catch { }
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is string steam)
            {
                var libs = new List<string> { steam };
                var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
                if (File.Exists(vdf))
                    libs.AddRange(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")
                        .Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
                foreach (var l in libs)
                {
                    var dir = Path.Combine(l, "steamapps", "common", "Euro Truck Simulator 2");
                    if (LooksLikeGame(dir)) return dir;
                }
            }
        }
        catch { }
        return null;
    }

    public static GameData Load(string folder)
    {
        if (!LooksLikeGame(folder)) throw new InvalidDataException("Essa pasta não tem base.scs e def.scs do Euro Truck Simulator 2.");
        var g = new GameData(folder);
        var category = new Dictionary<ulong, HashSet<string>>(); // token do prefab → cidades que recebem
        var sectors = new List<(string name, byte[] data)>();
        foreach (var scs in Directory.GetFiles(folder, "*.scs").OrderBy(f => f))
        {
            HashFs fs;
            try { fs = new HashFs(scs); } catch { continue; } // .scs em outro formato: ignora
            string[] Ls(string dir) => Encoding.UTF8.GetString(fs.Read(dir) ?? []).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            foreach (var nm in Ls("def/world").Where(x => x.StartsWith("prefab") && x.EndsWith(".sii")))
            {
                string? id = null;
                foreach (var raw in Encoding.UTF8.GetString(fs.Read("def/world/" + nm) ?? []).Split('\n'))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("prefab_model")) id = line.Split(':', 2)[1].Trim().TrimEnd('{').Trim().Replace("prefab.", "");
                    else if (id != null && line.StartsWith("prefab_desc"))
                    {
                        var set = line.Contains("/recruitment_agency") ? g.Agencies : line.Contains("/truck_dealer") ? g.Dealers : null;
                        if (set != null) (category.TryGetValue(Token(id), out var l) ? l : category[Token(id)] = new()).Add(set == g.Agencies ? "a" : "d");
                        id = null;
                    }
                }
            }
            foreach (var nm in Ls("def/city").Where(x => x.EndsWith(".sii"))) g.Cities.Add(nm.Split('.')[0]);
            var secs = Ls("map/europe").Where(x => x.EndsWith(".base")).ToList();
            if (secs.Count > 0) g.MapPacks.Add(Path.GetFileNameWithoutExtension(scs));
            foreach (var nm in secs) if (fs.Read("map/europe/" + nm) is { } b) sectors.Add((nm, b));
        }
        if (sectors.Count == 0) throw new InvalidDataException("Não achei o mapa (map/europe) nos arquivos dessa pasta.");

        // Itens do setor: tipo(4) uid(8) caixa(10 floats) flags(4) distância(1) e o token em +57.
        // Prefab = 4, cidade = 12. A agência/concessionária pertence à área de cidade mais próxima.
        var areas = new List<(string city, float x0, float z0, float x1, float z1)>();
        var places = new List<(string kind, float x, float z)>();
        var ids = new HashSet<ulong>();
        foreach (var (name, b) in sectors)
        {
            var (sx, sz) = SectorXZ(name);
            for (int i = 20; i + 80 <= b.Length; i++)
            {
                uint type = BitConverter.ToUInt32(b, i);
                if (type is not (3 or 4 or 12)) continue;
                ulong uid = BitConverter.ToUInt64(b, i + 4);
                if (uid >> 48 == 0) continue;
                float x0 = BitConverter.ToSingle(b, i + 12), z0 = BitConverter.ToSingle(b, i + 20);
                if (!Plausible(b, i + 12, 6)) continue;
                // trechos de estrada (3) e prefabs (4) dentro do setor: são os "discovered_items" do save
                if (type is 3 or 4 && x0 >= sx * 4000 - 3000 && x0 <= (sx + 1) * 4000 + 3000 && z0 >= sz * 4000 - 3000 && z0 <= (sz + 1) * 4000 + 3000)
                    ids.Add(uid);
                if (!Plausible(b, i + 32, 3)) continue;
                float x1 = BitConverter.ToSingle(b, i + 32), z1 = BitConverter.ToSingle(b, i + 40);
                ulong tk = BitConverter.ToUInt64(b, i + 57);
                if (type == 4 && category.TryGetValue(tk, out var kinds))
                    foreach (var k in kinds) places.Add((k, (x0 + x1) / 2, (z0 + z1) / 2));
                if (type == 12 && Untoken(tk) is { } city && g.Cities.Contains(city))
                    areas.Add((city, Math.Min(x0, x1), Math.Min(z0, z1), Math.Max(x0, x1), Math.Max(z0, z1)));
            }
        }
        g.MapIds.AddRange(ids.Select(x => x.ToString()));
        if (areas.Count > 0)
            foreach (var (kind, x, z) in places)
            {
                var near = areas.MinBy(a => Math.Max(0, Math.Max(a.x0 - x, x - a.x1)) + Math.Max(0, Math.Max(a.z0 - z, z - a.z1)));
                (kind == "a" ? g.Agencies : g.Dealers).Add(near.city);
            }
        return g;
    }

    static bool Plausible(byte[] b, int at, int n)
    {
        for (int k = 0; k < n; k++)
        {
            float v = BitConverter.ToSingle(b, at + 4 * k);
            if (!float.IsFinite(v) || Math.Abs(v) >= 300000 || (Math.Abs(v) <= 0.001f && v != 0)) return false;
        }
        return true;
    }

    // "sec+0004-0005.base" → (4, -5): cada setor cobre 4000 m em x e em z
    static (int, int) SectorXZ(string name)
    {
        var s = Path.GetFileNameWithoutExtension(name); s = s[(s.IndexOf("sec") + 3)..];
        return (int.Parse(s[..5]), int.Parse(s[5..]));
    }

    const string TokenChars = " 0123456789abcdefghijklmnopqrstuvwxyz_"; // índice 0 = fim

    static ulong Token(string s)
    {
        ulong v = 0, m = 1;
        foreach (var c in s) { int i = TokenChars.IndexOf(c); if (i <= 0) return 0; v += (ulong)i * m; m *= 38; }
        return v;
    }

    static string? Untoken(ulong v)
    {
        var sb = new StringBuilder();
        while (v > 0) { int i = (int)(v % 38); v /= 38; if (i == 0) return null; sb.Append(TokenChars[i]); }
        return sb.Length == 0 ? null : sb.ToString();
    }
}

/// Leitor do arquivo .scs (HashFS v1, o formato do ETS2 1.x): índice de entradas por hash do caminho.
sealed class HashFs
{
    readonly string path;
    readonly Dictionary<ulong, (long off, uint flags, uint size, uint zsize)> e = new();

    public HashFs(string p)
    {
        path = p;
        using var r = new BinaryReader(File.OpenRead(p));
        if (r.ReadUInt32() != 0x23534353) throw new InvalidDataException("não é HashFS"); // "SCS#"
        r.ReadBytes(8); uint n = r.ReadUInt32(); long start = (long)r.ReadUInt64();
        r.BaseStream.Position = start;
        for (int i = 0; i < n; i++)
        {
            ulong h = r.ReadUInt64(); long off = (long)r.ReadUInt64(); uint fl = r.ReadUInt32(); r.ReadUInt32();
            uint sz = r.ReadUInt32(); uint zs = r.ReadUInt32(); e[h] = (off, fl, sz, zs);
        }
    }

    public byte[]? Read(string p)
    {
        if (!e.TryGetValue(CityHash.Hash64(Encoding.UTF8.GetBytes(p)), out var x)) return null;
        using var f = File.OpenRead(path); f.Position = x.off;
        var buf = new byte[x.zsize]; f.ReadExactly(buf);
        if ((x.flags & 2) == 0) return buf;
        using var z = new ZLibStream(new MemoryStream(buf), CompressionMode.Decompress);
        var o = new byte[x.size]; z.ReadExactly(o); return o;
    }
}

/// CityHash64 (Google), usado pelo HashFS para indexar caminhos.
static class CityHash
{
    const ulong k0 = 0xc3a5c85c97cb3127, k1 = 0xb492b66fbe98f273, k2 = 0x9ae16a3b2f90404f, k3 = 0xc949d7c7509e6557;
    static ulong F64(byte[] s, int i) => BitConverter.ToUInt64(s, i);
    static ulong F32(byte[] s, int i) => BitConverter.ToUInt32(s, i);
    static ulong Rot(ulong v, int s) => s == 0 ? v : (v >> s) | (v << (64 - s));
    static ulong Rot1(ulong v, int s) => (v >> s) | (v << (64 - s));
    static ulong SM(ulong v) => v ^ (v >> 47);
    static ulong H16(ulong u, ulong v)
    {
        const ulong m = 0x9ddfea08eb382d69;
        ulong a = (u ^ v) * m; a ^= a >> 47; ulong b = (v ^ a) * m; b ^= b >> 47; return b * m;
    }
    static ulong L0to16(byte[] s, int len)
    {
        if (len > 8) { ulong a = F64(s, 0), b = F64(s, len - 8); return H16(a, Rot1(b + (ulong)len, len)) ^ b; }
        if (len >= 4) { ulong a = F32(s, 0); return H16((ulong)len + (a << 3), F32(s, len - 4)); }
        if (len > 0) { ulong a = s[0], b = s[len >> 1], c = s[len - 1]; ulong y = a + (b << 8), z = (ulong)len + (c << 2); return SM(y * k2 ^ z * k3) * k2; }
        return k2;
    }
    static ulong L17to32(byte[] s, int len)
    {
        ulong a = F64(s, 0) * k1, b = F64(s, 8), c = F64(s, len - 8) * k2, d = F64(s, len - 16) * k0;
        return H16(Rot(a - b, 43) + Rot(c, 30) + d, a + Rot(b ^ k3, 20) - c + (ulong)len);
    }
    static (ulong, ulong) W(ulong w, ulong x, ulong y, ulong z, ulong a, ulong b)
    {
        a += w; b = Rot(b + a + z, 21); ulong c = a; a += x; a += y; b += Rot(a, 44); return (a + z, b + c);
    }
    static (ulong, ulong) W(byte[] s, int i, ulong a, ulong b) => W(F64(s, i), F64(s, i + 8), F64(s, i + 16), F64(s, i + 24), a, b);
    static ulong L33to64(byte[] s, int len)
    {
        ulong z = F64(s, 24), a = F64(s, 0) + ((ulong)len + F64(s, len - 16)) * k0, b = Rot(a + z, 52), c = Rot(a, 37);
        a += F64(s, 8); c += Rot(a, 7); a += F64(s, 16); ulong vf = a + z, vs = b + Rot(a, 31) + c;
        a = F64(s, 16) + F64(s, len - 32); z = F64(s, len - 8); b = Rot(a + z, 52); c = Rot(a, 37);
        a += F64(s, len - 24); c += Rot(a, 7); a += F64(s, len - 16); ulong wf = a + z, ws = b + Rot(a, 31) + c;
        ulong r = SM((vf + ws) * k2 + (wf + vs) * k0); return SM(r * k0 + vs) * k2;
    }
    public static ulong Hash64(byte[] s)
    {
        int len = s.Length;
        if (len <= 32) return len <= 16 ? L0to16(s, len) : L17to32(s, len);
        if (len <= 64) return L33to64(s, len);
        ulong x = F64(s, len - 40), y = F64(s, len - 16) + F64(s, len - 56), z = H16(F64(s, len - 48) + (ulong)len, F64(s, len - 24));
        var v = W(s, len - 64, (ulong)len, z); var w = W(s, len - 32, y + k1, x);
        x = x * k1 + F64(s, 0);
        int n = (len - 1) & ~63, i = 0;
        do
        {
            x = Rot(x + y + v.Item1 + F64(s, i + 8), 37) * k1; y = Rot(y + v.Item2 + F64(s, i + 48), 42) * k1;
            x ^= w.Item2; y += v.Item1 + F64(s, i + 40); z = Rot(z + w.Item1, 33) * k1;
            v = W(s, i, v.Item2 * k1, x + w.Item1); w = W(s, i + 32, z + w.Item2, y + F64(s, i + 16));
            (z, x) = (x, z); i += 64; n -= 64;
        } while (n != 0);
        return H16(H16(v.Item1, w.Item1) + SM(y) * k1 + z, H16(v.Item2, w.Item2) + x);
    }
}
