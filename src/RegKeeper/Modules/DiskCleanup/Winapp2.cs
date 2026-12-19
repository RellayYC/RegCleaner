using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Media;
using RegKeeper.Core;

namespace RegKeeper.Modules;

public sealed record FileKey(string Dir, string[] Patterns, bool Recurse, bool RemoveSelf);

/// <summary>One cleanup entry in winapp2.ini terms (our built-ins use the same syntax).</summary>
public sealed class CleanRule : System.ComponentModel.INotifyPropertyChanged
{
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    /// <summary>The section name as written in the ini: ticks are saved by it, whatever the interface language.</summary>
    public string Key { get; init; } = "";
    public string Name { get; init; } = "";
    public string Category { get; set; } = "";
    public string Product { get; set; } = "";
    public string? Warning { get; set; }
    bool _checked;
    public bool Checked { get => _checked; set { _checked = value; Raise(nameof(Checked)); } }
    public bool DefaultOn { get; set; }
    public bool RecycleBin { get; set; }
    /// <summary>Our extension: delete past ACLs (Windows.old belongs to TrustedInstaller) and drop junctions as links.</summary>
    public bool Force { get; set; }
    /// <summary>Our extension: superseded Windows Update components, cleaned by DISM.</summary>
    public bool ComponentStore { get; set; }
    public List<string> Detect { get; } = new();
    public List<string> DetectFile { get; } = new();
    public List<FileKey> Files { get; } = new();
    public List<string> Excludes { get; } = new();
    public List<string> RegKeys { get; } = new();
    /// <summary>The detected program's own icon; rows without one show <see cref="Glyph"/>.</summary>
    public ImageSource? Icon { get; set; }
    public string Glyph =>
        Category == L.T("Windows") || ComponentStore || RecycleBin ? "\uE713"
        : Category == L.T("Мультимедиа") ? "\uE8D6"
        : Category == L.T("Утилиты") ? "\uE90F"
        : Category == L.T("Приложения") || Category == L.T("Прочее") ? "\uE71D"
        : "\uE774"; // browsers and the rest of the internet sections

    bool _analyzed, _scanning;
    long _size;
    public bool Analyzed { get => _analyzed; set { _analyzed = value; Raise(nameof(Analyzed), nameof(SizeText)); } }
    /// <summary>Queued or being walked right now; the row shows an ellipsis instead of a size.</summary>
    public bool Scanning { get => _scanning; set { _scanning = value; Raise(nameof(SizeText)); } }
    public List<Leftover> Found { get; set; } = new();
    internal IReadOnlyList<string> IgnoredPaths { get; set; } = [];
    public long Size { get => _size; set { _size = value; Raise(nameof(SizeText)); } }
    public long Count { get; set; }
    public string SizeText => Analyzed ? Sys.Size(Size) : Scanning ? "…" : "";
    public string CountText => Analyzed ? Count.ToString() : "";

    void Raise(params string[] names) { foreach (var n in names) PropertyChanged?.Invoke(this, new(n)); }
}

/// <summary>
/// winapp2.ini (CCleaner-format cleanup database, CC-BY-SA, github.com/MoscaDotTo/Winapp2) parser and executor.
/// Only files matching FileKey patterns are deleted; REMOVESELF folders go only once they are empty.
/// </summary>
public static partial class Winapp2
{
    public const string Url = "https://raw.githubusercontent.com/MoscaDotTo/Winapp2/master/Winapp2.ini";
    public static readonly string IniPath = Path.Combine(AppPaths.Data, "winapp2.ini");
    public static readonly string IgnorePath = Path.Combine(AppPaths.Data, "cleanup_ignore.txt");
    static readonly string CheckedPath = Path.Combine(AppPaths.Data, "cleanup_checked.txt");

    internal const string Builtin = """
        [Временные файлы пользователя]
        Section=Windows
        Default=1
        FileKey1=%Temp%|*
        FileKey2=%Temp%\*|*|REMOVESELF
        [Временные файлы Windows]
        Section=Windows
        Default=1
        FileKey1=%WinDir%\Temp|*
        FileKey2=%WinDir%\Temp\*|*|REMOVESELF
        [Загрузки Windows Update]
        Section=Windows
        Default=1
        FileKey1=%WinDir%\SoftwareDistribution\Download|*
        FileKey2=%WinDir%\SoftwareDistribution\Download\*|*|REMOVESELF
        [Дампы памяти]
        Section=Windows
        Default=1
        FileKey1=%WinDir%|MEMORY.DMP
        FileKey2=%WinDir%\Minidump|*.dmp
        FileKey3=%LocalAppData%\CrashDumps|*.dmp
        [Отчёты об ошибках Windows]
        Section=Windows
        Default=1
        FileKey1=%ProgramData%\Microsoft\Windows\WER\ReportArchive\*|*|REMOVESELF
        FileKey2=%ProgramData%\Microsoft\Windows\WER\ReportQueue\*|*|REMOVESELF
        FileKey3=%LocalAppData%\Microsoft\Windows\WER\ReportArchive\*|*|REMOVESELF
        FileKey4=%LocalAppData%\Microsoft\Windows\WER\ReportQueue\*|*|REMOVESELF
        [Кэш эскизов и значков]
        Section=Windows
        FileKey1=%LocalAppData%\Microsoft\Windows\Explorer|thumbcache_*.db;iconcache_*.db
        [Корзина]
        Section=Windows
        RecycleBin=1
        [Предыдущая версия Windows (Windows.old)]
        Section=Windows
        Warning=вернуться к прошлой версии Windows будет нельзя
        Force=1
        DetectFile=%SystemDrive%\Windows.old
        FileKey1=%SystemDrive%\Windows.old|*|REMOVESELF
        [Кэш шейдеров DirectX]
        Section=Windows
        DetectFile=%LocalAppData%\D3DSCache
        Warning=кэш восстановится; первый запуск игр может быть медленнее
        FileKey1=%LocalAppData%\D3DSCache|*|RECURSE
        [Кэш шейдеров NVIDIA]
        Section=Windows
        DetectFile1=%LocalAppData%\NVIDIA
        DetectFile2=%LocalLowAppData%\NVIDIA
        DetectFile3=%LocalAppData%\NVIDIA Corporation\NV_Cache
        Warning=кэш восстановится; первый запуск игр может быть медленнее
        FileKey1=%LocalAppData%\NVIDIA\DXCache|*|RECURSE
        FileKey2=%LocalAppData%\NVIDIA\GLCache|*|RECURSE
        FileKey3=%LocalAppData%\NVIDIA\ComputeCache|*|RECURSE
        FileKey4=%LocalAppData%\NVIDIA Corporation\NV_Cache|*|RECURSE
        FileKey5=%LocalLowAppData%\NVIDIA\DXCache|*|RECURSE
        FileKey6=%LocalLowAppData%\NVIDIA\PerDriverVersion\DXCache|*|RECURSE
        FileKey7=%AppData%\NVIDIA\ComputeCache|*|RECURSE
        [Кэш шейдеров AMD]
        Section=Windows
        DetectFile=%LocalAppData%\AMD
        Warning=кэш восстановится; первый запуск игр может быть медленнее
        FileKey1=%LocalAppData%\AMD\DxCache|*|RECURSE
        FileKey2=%LocalAppData%\AMD\DxcCache|*|RECURSE
        FileKey3=%LocalAppData%\AMD\GLCache|*|RECURSE
        FileKey4=%LocalAppData%\AMD\VkCache|*|RECURSE
        [Кэш шейдеров Intel]
        Section=Windows
        DetectFile1=%LocalLowAppData%\Intel\ShaderCache
        DetectFile2=%ProgramData%\Intel\ShaderCache
        Warning=кэш восстановится; первый запуск игр может быть медленнее
        FileKey1=%LocalLowAppData%\Intel\ShaderCache|*|RECURSE
        FileKey2=%ProgramData%\Intel\ShaderCache|*|RECURSE
        [Кэш оптимизации доставки]
        Section=Windows
        DetectFile=%WinDir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache
        FileKey1=%WinDir%\ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache|*|RECURSE
        [Архивные журналы обслуживания CBS]
        Section=Windows
        DetectFile=%WinDir%\Logs\CBS
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\Logs\CBS|CbsPersist_*.log;CbsPersist_*.cab
        [Журналы DISM]
        Section=Windows
        DetectFile=%WinDir%\Logs\DISM
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\Logs\DISM|*.log;*.bak
        [Журналы установки Windows]
        Section=Windows
        DetectFile=%WinDir%\Panther
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\Panther|*.log;*.etl|RECURSE
        [Журналы установки устройств]
        Section=Windows
        DetectFile=%WinDir%\INF
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\INF|setupapi*.log;setupapi*.log.*
        [Отладочные журналы Windows]
        Section=Windows
        DetectFile=%WinDir%\debug
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%WinDir%\debug|*.log;*.bak|RECURSE
        [Диагностические трассы Windows]
        Section=Windows
        DetectFile=%ProgramData%\Microsoft\Diagnosis\ETLLogs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%ProgramData%\Microsoft\Diagnosis\ETLLogs|*.etl|RECURSE
        [Отчёты производительности Windows]
        Section=Windows
        DetectFile=%SystemDrive%\PerfLogs\System
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%SystemDrive%\PerfLogs\System\Diagnostics|*.html;*.xml;*.etl;*.blg|RECURSE
        FileKey2=%SystemDrive%\PerfLogs\System\Performance|*.html;*.xml;*.etl;*.blg|RECURSE
        [Дампы ядра LiveKernelReports]
        Section=Windows
        DetectFile=%WinDir%\LiveKernelReports
        Warning=дампы могут понадобиться для диагностики сбоев
        FileKey1=%WinDir%\LiveKernelReports|*.dmp|RECURSE
        [Временные файлы служб Windows]
        Section=Windows
        DetectFile=%WinDir%\ServiceProfiles\*\AppData\Local\Temp
        FileKey1=%WinDir%\ServiceProfiles\*\AppData\Local\Temp|*|RECURSE
        [Системные временные файлы Windows]
        Section=Windows
        DetectFile=%WinDir%\SystemTemp
        FileKey1=%WinDir%\SystemTemp|*|RECURSE
        [Временные файлы Интернета]
        Section=Windows
        DetectFile=%LocalAppData%\Microsoft\Windows\INetCache
        FileKey1=%LocalAppData%\Microsoft\Windows\INetCache|*|RECURSE
        [Временные файлы приложений Store]
        Section=Windows
        DetectFile=%LocalAppData%\Packages\*\TempState
        Warning=закройте приложения Store перед очисткой
        FileKey1=%LocalAppData%\Packages\*\TempState|*|RECURSE
        [Интернет-кэш приложений Store]
        Section=Windows
        DetectFile=%LocalAppData%\Packages\*\AC\INetCache
        Warning=закройте приложения Store перед очисткой
        FileKey1=%LocalAppData%\Packages\*\AC\INetCache|*|RECURSE
        [Журналы winget]
        Section=Windows
        DetectFile=%LocalAppData%\Packages\Microsoft.DesktopAppInstaller_*\LocalState\DiagOutputDir
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%LocalAppData%\Packages\Microsoft.DesktopAppInstaller_*\LocalState\DiagOutputDir|*.log;*.txt
        [Журналы оркестратора обновлений]
        Section=Windows
        DetectFile=%ProgramData%\USOShared\Logs
        Warning=журналы могут понадобиться для диагностики неполадок
        FileKey1=%ProgramData%\USOShared\Logs|*.log;*.etl|RECURSE
        [Устаревшие компоненты обновлений]
        Section=Windows
        ComponentStore=1
        """ + "\n" + AdditionalRules;

    static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static readonly string Pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    static readonly string Pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
    static readonly string Win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);

    /// <summary>winapp2 variables. %ProgramFiles% and %CommonProgramFiles% mean both bitness folders.</summary>
    static readonly Dictionary<string, string[]> Vars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["%LocalAppData%"] = new[] { Local },
        ["%AppData%"] = new[] { Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
        ["%LocalLowAppData%"] = new[] { Path.Combine(Path.GetDirectoryName(Local)!, "LocalLow") },
        ["%ProgramFiles%"] = new[] { Pf, Pf86 },
        ["%CommonProgramFiles%"] = new[] { Path.Combine(Pf, "Common Files"), Path.Combine(Pf86, "Common Files") },
        ["%ProgramData%"] = new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) },
        ["%UserProfile%"] = new[] { Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) },
        ["%WinDir%"] = new[] { Win },
        ["%SystemDrive%"] = new[] { Path.GetPathRoot(Win)!.TrimEnd('\\') },
        ["%Public%"] = new[] { Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public" },
        ["%Temp%"] = new[] { Path.GetTempPath().TrimEnd('\\') },
        ["%Documents%"] = new[] { Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
        ["%UserName%"] = new[] { Environment.UserName },
    };

    // translated where a category is assigned: static fields would keep the language they were created in
    static readonly Dictionary<string, string> LangSec = new()
    {
        ["3021"] = "Приложения", ["3022"] = "Интернет", ["3023"] = "Мультимедиа", ["3024"] = "Утилиты", ["3025"] = "Windows", // i18n: keep
        ["3026"] = "Firefox", ["3029"] = "Google Chrome", ["3030"] = "Thunderbird", ["3006"] = "Microsoft Edge", ["3036"] = "Мультимедиа", // i18n: keep
    };

    static readonly EnumerationOptions Shallow = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
    static readonly EnumerationOptions Deep = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint, RecurseSubdirectories = true };

    public static List<CleanRule> Parse(string text)
    {
        var rules = new List<CleanRule>();
        CleanRule? r = null;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line == "" || line.StartsWith(';')) continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                var key = line[1..^1].TrimEnd(' ', '*');
                rules.Add(r = new CleanRule { Key = key, Name = Ru(L.T(key)), Product = ProductName(key) }); // our built-ins use Russian names as keys
                continue;
            }
            var eq = line.IndexOf('=');
            if (r == null || eq < 0) continue;
            var val = line[(eq + 1)..].Trim();
            switch (line[..eq].TrimEnd("0123456789".ToCharArray()).ToLowerInvariant())
            {
                case "detect": r.Detect.Add(val); break;
                case "detectfile": r.DetectFile.Add(val); break;
                case "filekey": r.Files.Add(ParseFileKey(val)); break;
                case "excludekey": r.Excludes.Add(val); break;
                case "regkey": r.RegKeys.Add(val); break;
                case "warning": r.Warning = Ru(L.T(val)); break;
                case "section":
                    if (val.EndsWith(" Web Browser", StringComparison.OrdinalIgnoreCase))
                        r.Product = val[..^" Web Browser".Length];
                    r.Category = val.Equals("Games", StringComparison.OrdinalIgnoreCase) ? L.T("Игры")
                        : val == "Development" ? L.T("Разработка")
                        : val.EndsWith(" Web Browser", StringComparison.OrdinalIgnoreCase) ? L.T("Браузеры") : val; // the browser is in the rule name
                    break;
                case "product": r.Product = val; break;
                case "langsecref" when r.Category == "": r.Category = L.T(LangSec.GetValueOrDefault(val, "Браузеры")); break; // i18n: keep
                case "default": r.DefaultOn = val == "1"; break;
                case "recyclebin": r.RecycleBin = val == "1"; break;
                case "force": r.Force = val == "1"; break;
                case "componentstore": r.ComponentStore = val == "1"; break;
            }
        }
        foreach (var x in rules.Where(x => x.Category == "")) x.Category = L.T("Прочее");
        return rules;
    }

    static string ProductName(string key)
    {
        foreach (var (tail, _) in RuTails.Value)
            if (key.Length > tail.Length && key.EndsWith(tail, StringComparison.OrdinalIgnoreCase))
                return key[..^tail.Length];
        return key;
    }

    static FileKey ParseFileKey(string val)
    {
        var p = val.Split('|');
        var flags = p.Length > 2 ? p[2].ToUpperInvariant() : "";
        var patterns = p.Length > 1 && p[1] != "" ? p[1].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : new[] { "*" };
        return new FileKey(p[0].TrimEnd('\\'), patterns, flags.Contains("RECURSE"), flags.Contains("REMOVESELF"));
    }

    /// <summary>
    /// winapp2 is English: a Russian interface gets Data\winapp2-ru.json - whole names and warnings, or a known tail
    /// ("* Caches") after a product name, which stays as is: "Yandex Browser Caches" → "Yandex Browser: кэш".
    /// </summary>
    static string Ru(string s)
    {
        if (L.Current != L.Ru || RuMap.Value.Count == 0) return s;
        if (RuMap.Value.TryGetValue(s, out var ru)) return ru;
        foreach (var (tail, t) in RuTails.Value)
            if (s.Length > tail.Length && s.EndsWith(tail, StringComparison.Ordinal)) return s[..^tail.Length] + ": " + t;
        return s;
    }

    static readonly Lazy<Dictionary<string, string>> RuMap = new(() =>
        Path.Combine(AppContext.BaseDirectory, "Data", "winapp2-ru.json") is var p && File.Exists(p)
            ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(p))! : new());

    // longest first, so "Web Browsing Session Backups" wins over "Backups"
    static readonly Lazy<List<(string Tail, string Ru)>> RuTails = new(() =>
        RuMap.Value.Where(kv => kv.Key.StartsWith("* ")).Select(kv => (kv.Key[1..], kv.Value)).OrderByDescending(x => x.Item1.Length).ToList());

    /// <summary>Built-ins plus winapp2.ini (if downloaded), only the entries that apply to this PC, with saved ticks.</summary>
    public static List<CleanRule> Load()
    {
        var rules = Parse(Builtin);
        if (File.Exists(IniPath)) rules.AddRange(Parse(File.ReadAllText(IniPath)));
        var saved = File.Exists(CheckedPath) ? File.ReadAllLines(CheckedPath).ToHashSet() : null;
        // Several sections of a product share one detection path. Never keep results across reloads.
        var files = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var keys = new ConcurrentDictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        rules = DeduplicateRules(rules.AsParallel().AsOrdered().Where(r =>
            Applies(r, path => files.GetOrAdd(path, DetectPath), key => keys.GetOrAdd(key, DetectKey))));
        var icons = new Dictionary<string, ImageSource?>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rules)
        {
            r.Checked = !r.ComponentStore && (saved == null ? r.DefaultOn : saved.Contains(r.Key) || saved.Contains(r.Name)); // older versions saved the shown name
            var exe = r.DetectFile.Where(d => d.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).SelectMany(ExpandVars).FirstOrDefault(File.Exists);
            if (exe == null) continue;
            if (!icons.TryGetValue(exe, out var icon)) icons[exe] = icon = Inventory.LoadIcon(exe);
            r.Icon = icon;
        }
        return rules;
    }

    internal static List<CleanRule> DeduplicateRules(IEnumerable<CleanRule> rules)
    {
        // The built-in comes first; keep its reviewed scope instead of showing the same cache twice.
        static string Key(CleanRule r) => r.Key switch
        {
            "Microsoft DirectX Shader Cache" => "Кэш шейдеров DirectX", // i18n: keep (stable keys)
            "NVIDIA Shader Cache" => "Кэш шейдеров NVIDIA", // i18n: keep
            "Intel Shader Cache" => "Кэш шейдеров Intel", // i18n: keep
            "Microsoft NuGet Package Cache" => "HTTP-кэш NuGet", // i18n: keep
            _ => r.Key
        };
        return rules.DistinctBy(Key, StringComparer.OrdinalIgnoreCase).ToList();
    }

    // File paths have no NUL. Keep the existing string for the common case instead of copying every path.
    static string ObjectId(Leftover l) => l.Kind == "Файл" ? l.Path.TrimEnd('\\') // i18n: keep
        : l.Kind + "\0" + l.Path.TrimEnd('\\') + "\0" + l.ValueName;

    /// <summary>Rules can overlap (including the community database). Count each selected object only once.</summary>
    internal static (long Size, long Count) Totals(IEnumerable<CleanRule> rules)
    {
        long size = 0, count = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var special = new HashSet<(bool, bool)>();
        foreach (var r in rules)
        {
            if (!r.Analyzed) continue;
            if (r.RecycleBin || r.ComponentStore)
            {
                if (!special.Add((r.RecycleBin, r.ComponentStore))) continue;
                size += r.Size;
                count += r.Count;
                continue;
            }
            foreach (var item in r.Found)
            {
                if (!item.Checked || item.Kind == "Папка" || !seen.Add(ObjectId(item))) continue; // i18n: keep
                size += item.Size;
                count++;
            }
        }
        return (size, count);
    }

    public static void SaveChecked(IEnumerable<CleanRule> rules) =>
        File.WriteAllLines(CheckedPath, rules.Where(r => r.Checked).Select(r => r.Key));

    public static async Task<int> Download(CancellationToken ct = default)
    {
        // 1.7 MB: the default 100 s is not enough on a slow link
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        string text;
        try { text = await http.GetStringAsync(Url, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        { throw new IOException(L.T("Не удалось скачать winapp2.ini с GitHub, проверьте подключение к интернету.\n") + e.Message, e); }
        var count = Parse(text).Count;
        if (count < 500) throw new InvalidDataException(L.T($"Загруженный файл не похож на winapp2.ini (правил: {count})."));
        await File.WriteAllTextAsync(IniPath, text, CancellationToken.None); // never half a file
        return count;
    }

    /// <summary>No detection keys = always applies; otherwise any Detect key or DetectFile path must exist.</summary>
    public static bool Applies(CleanRule r) => Applies(r, DetectPath, DetectKey);

    static bool DetectKey(string key) => Reg.Exists(Reg.Normalize(key));
    static bool DetectPath(string path) => ExpandVars(path).Any(p => Glob(p, true).Count != 0);

    static bool Applies(CleanRule r, Func<string, bool> file, Func<string, bool> key) =>
        r.RecycleBin || r.ComponentStore || r.Detect.Count + r.DetectFile.Count == 0
        || r.Detect.Any(key) || r.DetectFile.Any(file);

    /// <summary>Expands winapp2 variables; multi-valued ones (%ProgramFiles%) produce several paths.</summary>
    public static IEnumerable<string> ExpandVars(string s)
    {
        var m = VarRx().Match(s);
        if (!m.Success) return new[] { s };
        var vals = Vars.TryGetValue(m.Value, out var v) ? v : new[] { Environment.ExpandEnvironmentVariables(m.Value) };
        if (vals[0] == m.Value) return Array.Empty<string>(); // unknown variable: path can't exist
        return vals.Distinct(StringComparer.OrdinalIgnoreCase).SelectMany(x => ExpandVars(s[..m.Index] + x + s[(m.Index + m.Length)..]));
    }

    [GeneratedRegex("%[^%]+%")]
    private static partial Regex VarRx();

    /// <summary>Existing directories (and files, if asked) matching a path with * or ? in any segment.</summary>
    public static List<string> Glob(string pattern, bool files = false, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        pattern = pattern.TrimEnd('\\');
        if (pattern.Length < 2 || !char.IsAsciiLetter(pattern[0]) || pattern[1] != ':' || pattern.Length > 2 && pattern[2] != '\\') return [];
        if (pattern.Length == 2) pattern += "\\";
        // Probe a literal path once. Most DetectFile and FileKey paths have no wildcards.
        var wildcard = pattern.AsSpan().IndexOfAny('*', '?');
        if (wildcard < 0) return (files ? Path.Exists(pattern) : Directory.Exists(pattern)) ? [pattern] : [];
        var split = pattern.LastIndexOf('\\', wildcard);
        var cur = new List<string> { pattern[..(split + 1)] };
        var parts = pattern[(split + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length && cur.Count != 0; i++)
        {
            var seg = parts[i];
            var last = i == parts.Length - 1 && files;
            var next = new List<string>();
            foreach (var dir in cur)
            {
                ct.ThrowIfCancellationRequested();
                if (seg.AsSpan().IndexOfAny('*', '?') < 0)
                {
                    var path = Path.Combine(dir, seg);
                    if (last ? Path.Exists(path) : Directory.Exists(path)) next.Add(path);
                    continue;
                }
                try
                {
                    var entries = last ? Directory.EnumerateFileSystemEntries(dir, seg, Shallow) : Directory.EnumerateDirectories(dir, seg, Shallow);
                    foreach (var entry in entries) { ct.ThrowIfCancellationRequested(); next.Add(entry); }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            }
            cur = next;
        }
        return cur;
    }

    /// <summary>ExcludeKey: "FILE|dir\|name;name" or "PATH|dir\|pattern" (anything below dir). REG excludes are ignored.</summary>
    static List<Regex> ExcludeRegexes(CleanRule r)
    {
        static string W(string s) => Regex.Escape(s).Replace(@"\*", @"[^\\]*").Replace(@"\?", @"[^\\]");
        var list = new List<Regex>();
        foreach (var x in r.Excludes)
        {
            var p = x.Split('|');
            if (p.Length < 2 || p[0].Equals("REG", StringComparison.OrdinalIgnoreCase)) continue;
            var isFile = p[0].Equals("FILE", StringComparison.OrdinalIgnoreCase);
            var dir = p[1].TrimEnd('\\');
            var pat = p.Length > 2 && p[2] != "" ? p[2] : "*";
            if (isFile && p.Length == 2) { pat = Path.GetFileName(dir); dir = Path.GetDirectoryName(dir) ?? dir; }
            var names = string.Join("|", pat.Split(';').Select(W));
            foreach (var d in ExpandVars(dir))
                list.Add(new Regex("^" + W(d) + (isFile ? @"\\" : @"(\\.*)?\\") + "(" + names + ")$", RegexOptions.IgnoreCase));
        }
        return list;
    }

    public static List<string> LoadIgnore() =>
        File.Exists(IgnorePath) ? File.ReadAllLines(IgnorePath).Select(l => l.Trim()).Where(l => l != "" && !l.StartsWith(';')).ToList() : new();

    static bool Ignored(string path, IReadOnlyList<string> ignore)
    {
        for (var i = 0; i < ignore.Count; i++)
        {
            var parent = ignore[i].AsSpan().TrimEnd('\\');
            if (path.AsSpan().StartsWith(parent, StringComparison.OrdinalIgnoreCase)
                && (path.Length == parent.Length || path[parent.Length] == '\\')) return true;
        }
        return false;
    }

    /// <summary>Never remove a variable root itself (%Temp%, %WinDir%...), only what's inside.</summary>
    static readonly HashSet<string> Roots = Vars.Values.SelectMany(v => v).Select(v => v.TrimEnd('\\')).ToHashSet(StringComparer.OrdinalIgnoreCase);
    static bool IsRoot(string dir) => dir.TrimEnd('\\').Length <= 3 || Roots.Contains(dir.TrimEnd('\\'));

    // Enumeration skips links below its root, but literal FileKey paths can themselves cross a junction.
    static bool IsPlainDirectory(string dir, HashSet<string>? safe = null)
    {
        if (safe?.Contains(dir) == true) return true;
        if (Path.GetDirectoryName(dir) is { } parent && !IsPlainDirectory(parent, safe)) return false;
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return false;
        safe?.Add(dir);
        return true;
    }

    static bool Matches(string[] patterns, ReadOnlySpan<char> name)
    {
        foreach (var pattern in patterns)
            if (pattern == "*" || FileSystemName.MatchesSimpleExpression(pattern, name)) return true;
        return false;
    }

    /// <summary>Fills Found/Size/Count, then flags the rule analyzed, so a row reading it mid-walk never sees half a list.
    /// A cancelled walk throws and leaves the rule unanalyzed.</summary>
    public static void Analyze(CleanRule r, IReadOnlyList<string> ignore, CancellationToken ct = default)
    {
        if (r.Analyzed) r.Analyzed = false;
        ct.ThrowIfCancellationRequested();
        Walk(r, ignore, ct);
        ct.ThrowIfCancellationRequested();
        r.Analyzed = true;
    }

    static void Walk(CleanRule r, IReadOnlyList<string> ignore, CancellationToken ct)
    {
        if (r.RecycleBin)
        {
            var info = new SHQUERYRBINFO { cbSize = Marshal.SizeOf<SHQUERYRBINFO>() };
            SHQueryRecycleBin(null, ref info);
            (r.Size, r.Count) = (info.i64Size, info.i64NumItems);
            return;
        }
        if (r.ComponentStore)
        {
            (r.Size, r.Count) = ParseComponentStore(Dism("/AnalyzeComponentStore", ct));
            return;
        }

        var excl = ExcludeRegexes(r);
        bool Excluded(string path)
        {
            foreach (var regex in excl)
                if (regex.IsMatch(path)) return true;
            return Ignored(path, ignore);
        }
        var safe = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<Leftover>();
        var dirs = new List<Leftover>();
        long bytes = 0;
        foreach (var fk in r.Files)
        {
            // Temp\*|...|REMOVESELF is common. One walk below Temp avoids opening every top-level
            // directory twice. Only those child directories are candidates for removal, never Temp.
            var childrenOnly = fk.RemoveSelf && fk.Dir.EndsWith(@"\*", StringComparison.Ordinal);
            var root = childrenOnly ? fk.Dir[..^2] : fk.Dir;
            foreach (var dir in ExpandVars(root).SelectMany(d => Glob(d, ct: ct)))
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    if (Ignored(dir, ignore) || !IsPlainDirectory(dir, safe)) continue;
                    // Match against the directory entry. Allocate paths only for matching files and use
                    // the length returned by the same enumeration, without creating a FileInfo per entry.
                    var entries = new FileSystemEnumerable<(string Path, long Size, bool Folder)>(dir,
                        (ref FileSystemEntry entry) => (entry.ToFullPath(), entry.Length, entry.IsDirectory), fk.Recurse || fk.RemoveSelf ? Deep : Shallow)
                    {
                        ShouldIncludePredicate = (ref FileSystemEntry entry) =>
                        {
                            ct.ThrowIfCancellationRequested();
                            if (childrenOnly && entry.Directory.Length == entry.RootDirectory.Length) return entry.IsDirectory;
                            return !entry.IsDirectory && Matches(fk.Patterns, entry.FileName);
                        },
                        ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                        {
                            ct.ThrowIfCancellationRequested();
                            return ignore.Count == 0 || !Ignored(entry.ToFullPath(), ignore);
                        }
                    };
                    foreach (var (path, size, folder) in entries)
                    {
                        if (folder)
                        {
                            if (!IsRoot(path) && !Ignored(path, ignore) && seen.Add(path))
                                dirs.Add(new Leftover { Kind = "Папка", Path = path }); // i18n: keep
                            continue;
                        }
                        if (Excluded(path) || !seen.Add(path)) continue;
                        found.Add(new Leftover { Kind = "Файл", Path = path, Size = size }); // i18n: keep
                        bytes += size;
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { continue; }
                if (fk.RemoveSelf && !childrenOnly && !IsRoot(dir) && seen.Add(dir))
                    dirs.Add(new Leftover { Kind = "Папка", Path = dir }); // i18n: keep
            }
        }

        long count = found.Count;
        found.AddRange(dirs);
        foreach (var rk in r.RegKeys)
        {
            ct.ThrowIfCancellationRequested();
            var p = rk.Split('|');
            var key = Reg.Normalize(p[0]);
            if (p.Length > 1 && p[1] != "")
            {
                if (Reg.Read(key, p[1]) == null) continue;
                found.Add(new Leftover { Kind = "Значение реестра", Path = key, ValueName = p[1] }); // i18n: keep
            }
            else if (Reg.Exists(key)) found.Add(new Leftover { Kind = "Ключ реестра", Path = key }); // i18n: keep
            else continue;
            count++;
        }

        r.Found = found;
        r.IgnoredPaths = ignore.ToArray();
        r.Count = count;
        r.Size = bytes;
    }

    /// <summary>Deletes checked items of analyzed rules. Files are deleted for good (it's junk); registry goes through undo.</summary>
    public static (long Freed, int Failed) Clean(IEnumerable<CleanRule> rules, UndoTx tx)
    {
        long freed = 0;
        var failed = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var specials = new HashSet<(bool, bool)>();
        var current = LoadIgnore();
        foreach (var r in rules)
        {
            if (!r.Analyzed) continue;
            if ((r.RecycleBin || r.ComponentStore) && !specials.Add((r.RecycleBin, r.ComponentStore))) continue;
            if (r.RecycleBin)
            {
                if (r.Count > 0 && SHEmptyRecycleBin(IntPtr.Zero, null, SHERB_NOCONFIRMATION | SHERB_NOPROGRESSUI | SHERB_NOSOUND) == 0) freed += r.Size;
                continue;
            }
            if (r.ComponentStore)
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!);
                var before = drive.AvailableFreeSpace;
                Dism("/StartComponentCleanup");
                freed += Math.Max(0, drive.AvailableFreeSpace - before);
                r.Analyzed = false;
                continue;
            }
            // Keep exclusions from the preview, and honor any added before confirmation.
            var ignore = r.IgnoredPaths.Concat(current).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            var files = r.Found.Where(l => l.Checked && l.Kind == "Файл" && !Ignored(l.Path, ignore) && seen.Add(ObjectId(l))).ToList(); // i18n: keep
            // A profile may have been redirected since the scan. Validate parents again per worker.
            using var safe = new ThreadLocal<HashSet<string>>(() => new(StringComparer.OrdinalIgnoreCase));
            Parallel.ForEach(files, l =>
            {
                try
                {
                    if (Protect.IsProtectedPath(l.Path) || !IsPlainDirectory(Path.GetDirectoryName(l.Path)!, safe.Value)
                        || (File.GetAttributes(l.Path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    { Interlocked.Increment(ref failed); return; }
                    Remove(l.Path, r.Force);
                    Interlocked.Add(ref freed, l.Size);
                }
                catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { } // already removed
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Interlocked.Increment(ref failed); }
            });
            foreach (var l in r.Found.Where(l => l.Checked && l.Kind != "Файл" && seen.Add(ObjectId(l)))) // i18n: keep
            {
                try
                {
                    switch (l.Kind)
                    {
                        case "Папка": // i18n: keep
                            if (Directory.Exists(l.Path) && IsPlainDirectory(l.Path)) DeleteEmptyTree(l.Path, r.Force, ignore);
                            break;
                        case "Ключ реестра": tx.DeleteKey(l.Path); break; // i18n: keep
                        case "Значение реестра": tx.DeleteValue(l.Path, l.ValueName!); break; // i18n: keep
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed++; }
            }
            r.Analyzed = false;
            r.Found = new();
        }
        return (freed, failed + tx.Errors.Count);
    }

    /// <summary>Removes empty folders bottom-up; anything still holding a file (locked, excluded, unticked) stays.</summary>
    static void DeleteEmptyTree(string dir, bool force, IReadOnlyList<string> ignore)
    {
        if (Ignored(dir, ignore)) return;
        foreach (var sub in Directory.EnumerateDirectories(dir, "*", Shallow)) DeleteEmptyTree(sub, force, ignore);
        // Shallow skips junctions, so their targets are never walked; Force rules drop the links themselves
        if (force)
            foreach (var link in new DirectoryInfo(dir).EnumerateDirectories().Where(d => d.Attributes.HasFlag(FileAttributes.ReparsePoint)))
                if (!Ignored(link.FullName, ignore)) Remove(link.FullName, true);
        if (!Protect.IsProtectedPath(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Remove(dir, force);
    }

    /// <summary>A file, an empty folder or a junction (only the link goes); Force retries past ACLs.</summary>
    static void Remove(string path, bool force)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path);
            else
                try { File.Delete(path); }
                catch (UnauthorizedAccessException) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); } // read-only: one extra call only then
        }
        catch (UnauthorizedAccessException) when (force) { ForceDelete(path); }
    }

    /// <summary>Backup semantics + SeRestorePrivilege grant DELETE whatever the ACL says (admin only).</summary>
    static void ForceDelete(string path)
    {
        Compaction.EnablePrivilege("SeRestorePrivilege");
        using var h = CreateFileW(path, DELETE, 7, IntPtr.Zero, 3, FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero);
        var flags = FILE_DISPOSITION_DELETE | FILE_DISPOSITION_POSIX_SEMANTICS | FILE_DISPOSITION_IGNORE_READONLY_ATTRIBUTE;
        if (h.IsInvalid || !SetFileInformationByHandle(h, FileDispositionInfoEx, ref flags, 4))
            throw new UnauthorizedAccessException($"{path}: {new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()).Message}");
    }

    /// <summary>dism.exe /Online /Cleanup-Image with a fixed operation; English output so it can be parsed.
    /// Cancelling kills dism and its DismHost; only the read-only analysis passes a token.</summary>
    internal static string Dism(string op, CancellationToken ct = default)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "dism.exe"))
            { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in new[] { "/English", "/Online", "/Cleanup-Image", op }) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        using var kill = ct.Register(() => { try { p.Kill(true); } catch (InvalidOperationException) { } });
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        ct.ThrowIfCancellationRequested();
        return p.ExitCode == 0 ? output : throw new IOException(L.T($"DISM {op}: код {p.ExitCode}\n{output.Trim()}"));
    }

    /// <summary>DISM reports backup overhead and a reclaimable package count, not the exact bytes cleanup will free.</summary>
    public static (long Size, long Count) ParseComponentStore(string text)
    {
        static string? Field(string text, string name) => Regex.Match(text, "^\\s*" + name + "\\s*:\\s*(.+?)\\s*$", RegexOptions.Multiline) is { Success: true } m ? m.Groups[1].Value : null;
        long size = 0;
        if (Field(text, "Backups and Disabled Features") is { } s && Regex.Match(s, @"^([\d.]+)\s*(bytes|KB|MB|GB|TB)$", RegexOptions.IgnoreCase) is { Success: true } m)
            size = (long)(double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)
                          * Math.Pow(1024, Array.IndexOf(new[] { "BYTES", "KB", "MB", "GB", "TB" }, m.Groups[2].Value.ToUpperInvariant())));
        long.TryParse(Field(text, "Number of Reclaimable Packages"), out var packages);
        var recommended = Field(text, "Component Store Cleanup Recommended") == "Yes";
        return (size, recommended ? Math.Max(packages, 1) : packages);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SHQUERYRBINFO
    {
        public int cbSize;
        public long i64Size;
        public long i64NumItems;
    }

    const uint SHERB_NOCONFIRMATION = 1, SHERB_NOPROGRESSUI = 2, SHERB_NOSOUND = 4;
    const uint DELETE = 0x10000, FILE_FLAG_BACKUP_SEMANTICS = 0x02000000, FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;
    const int FileDispositionInfoEx = 21;
    const int FILE_DISPOSITION_DELETE = 1, FILE_DISPOSITION_POSIX_SEMANTICS = 2, FILE_DISPOSITION_IGNORE_READONLY_ATTRIBUTE = 0x10;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle h, int infoClass, ref int info, int size);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHQueryRecycleBin(string? root, ref SHQUERYRBINFO info);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHEmptyRecycleBin(IntPtr hwnd, string? root, uint flags);
}
