using RegKeeper.Core;
using RegKeeper.Modules;

namespace RegKeeper.Tests;

public sealed class DiskScanTests : IDisposable
{
    readonly string _root = Path.Combine(Path.GetTempPath(), "RegKeeperDisk_" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    string Touch(string relative)
    {
        var path = Path.Combine(_root, relative);
        Assert.True(Leftovers.IsSameOrInside(Path.GetFullPath(path), _root));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[13]);
        return path;
    }

    [Fact]
    public void ExtraRules_AreOptInInBothLanguages_AndGroupedWithTheirProduct()
    {
        var language = L.Current;
        try
        {
            foreach (var lang in new[] { L.Ru, L.En })
            {
                L.Current = lang;
                var rules = Winapp2.Parse(Winapp2.AdditionalRules);
                Assert.Equal(30, rules.Count);
                Assert.Equal(rules.Count, rules.DistinctBy(r => r.Key).Count());
                Assert.Equal(7, rules.Count(r => DiskCleanupView.Kind(r) == "browser"));
                Assert.Equal(6, rules.Count(r => DiskCleanupView.Kind(r) == "games"));
                Assert.Equal(8, rules.Count(r => DiskCleanupView.Subcategory(r) == L.T("Разработка")));
                foreach (var r in rules)
                {
                    Assert.False(r.DefaultOn || r.Checked || r.Force || r.RecycleBin || r.ComponentStore);
                    Assert.Empty(r.RegKeys);
                    Assert.NotEmpty(r.DetectFile);
                    Assert.NotEmpty(r.Files);
                    Assert.All(r.Files, f => Assert.False(f.RemoveSelf));
                    Assert.False(string.IsNullOrEmpty(r.Warning));
                    if (lang == L.En) Assert.NotEqual(r.Key, r.Name);
                    if (DiskCleanupView.Kind(r) != "windows") Assert.NotEqual(r.Key, DiskCleanupView.Subcategory(r));
                }
                Assert.Equal("Steam", DiskCleanupView.Subcategory(rules.Single(r => r.Key.Contains("Steam"))));
                Assert.Equal("Google Chrome", DiskCleanupView.Subcategory(rules.Single(r => r.Key.Contains("Chrome"))));
            }
        }
        finally { L.Current = language; }
    }

    [Fact]
    public void ExtraRules_DetectScanAndCleanOnlyTheirOwnFiles()
    {
        // Exercise the real globs in a private tree. No environment variable may reach the real machine.
        var text = Winapp2.AdditionalRules;
        foreach (var variable in new[] { "LocalAppData", "AppData", "WinDir", "ProgramData" })
            text = text.Replace($"%{variable}%", Path.Combine(_root, variable));
        Assert.DoesNotContain('%', text);
        var rules = Winapp2.Parse(text);
        Assert.All(rules, r => Assert.False(Winapp2.Applies(r)));
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in rules.SelectMany(r => r.Files))
        {
            var dir = file.Dir.Replace("*", "Default").Replace("?", "4");
            foreach (var pattern in file.Patterns)
            {
                var name = pattern.Replace("*", "sample").Replace("?", "1");
                targets.Add(Touch(Path.Combine(dir, name)));
                if (file.Recurse) targets.Add(Touch(Path.Combine(dir, "nested", name)));
            }
        }
        string[] keep =
        [
            @"LocalAppData\Google\Chrome\User Data\Default\Network\Cookies",
            @"LocalAppData\Google\Chrome\User Data\Default\Login Data",
            @"LocalAppData\Google\Chrome\User Data\Default\IndexedDB\https_site\0003.ldb",
            @"LocalAppData\Microsoft\Edge\User Data\Default\History",
            @"LocalAppData\Mozilla\Firefox\Profiles\default\places.sqlite",
            @"AppData\discord\Local Storage\leveldb\00001.ldb",
            @"LocalAppData\Spotify\Storage\offline\song.file",
            @"LocalAppData\Spotify\Browser\Network\Cookies",
            @"AppData\obs-studio\basic\scenes\stream.json",
            @"AppData\obs-studio\logs\notes.txt",
            @"LocalAppData\Steam\htmlcache\Default\Network\Cookies",
            @"LocalAppData\EpicGamesLauncher\Saved\Config\Windows\GameUserSettings.ini",
            @"LocalAppData\FortniteGame\Saved\Demos\last.replay",
            @"AppData\.minecraft\saves\World\level.dat",
            @"AppData\.minecraft\logs\private.txt",
            @"LocalAppData\Roblox\ClientSettings\ClientAppSettings.json",
            @"LocalAppData\Roblox\logs\config.json",
            @"LocalAppData\npm-cache\_npx\tool\package.json",
            @"LocalAppData\pnpm-cache\v12\metadata-private\private.jsonl",
            @"LocalAppData\pip\Cache\wheels\offline.whl",
            @"LocalAppData\NuGet\packages\offline.nupkg",
            @"AppData\Code\User\settings.json",
            @"AppData\Code\Backups\unsaved",
            @"LocalAppData\UnrealEngine\Common\DerivedDataCache\project.uasset",
            @"WinDir\Logs\MoSetup\CompatData.xml",
            @"WinDir\Logs\WindowsUpdate\diagnostics.xml",
        ];
        var protectedFiles = keep.Select(Touch).ToArray();
        foreach (var rule in rules)
        {
            Assert.True(Winapp2.Applies(rule), rule.Key);
            Winapp2.Analyze(rule, []);
            Assert.NotEmpty(rule.Found);
            Assert.All(rule.Found, item => Assert.Contains(item.Path, targets));
        }
        Assert.Equal((13L * targets.Count, (long)targets.Count), Winapp2.Totals(rules));
        using var tx = UndoTx.Begin("isolated catalog test");
        Assert.Equal((13L * targets.Count, 0), Winapp2.Clean(rules, tx));
        Assert.All(targets, path => Assert.False(File.Exists(path), path));
        Assert.All(protectedFiles, path => Assert.True(File.Exists(path), path));
    }

    [Fact]
    public void SavedSelection_AnOldDismTickIsNeverRestored()
    {
        var path = Path.Combine(AppPaths.Data, "cleanup_checked.txt");
        var old = File.Exists(path) ? File.ReadAllBytes(path) : null;
        try
        {
            File.WriteAllLines(path, ["Устаревшие компоненты обновлений", "Временные файлы пользователя"]);
            var catalog = Winapp2.Load();
            Assert.False(Assert.Single(catalog, r => r.ComponentStore).Checked);
            Assert.Equal("Временные файлы пользователя", Assert.Single(catalog, r => r.Checked).Key);
        }
        finally
        {
            if (old == null) File.Delete(path);
            else File.WriteAllBytes(path, old);
        }
    }

    [Fact]
    public void Totals_DeduplicateByKindPathAndValueName_AndRespectChecks()
    {
        var first = new CleanRule { Analyzed = true, Found =
        [
            new() { Kind = "Файл", Path = @"C:\Cache\x", Size = 34 },
            new() { Kind = "Файл", Path = @"C:\Cache\other", Size = 11, Checked = false },
            new() { Kind = "Папка", Path = @"C:\Cache" },
            new() { Kind = "Значение реестра", Path = @"HKCU\test", ValueName = "a" }
        ] };
        var second = new CleanRule { Analyzed = true, Found =
        [
            new() { Kind = "Файл", Path = @"c:\cache\X", Size = 34 },
            new() { Kind = "Значение реестра", Path = @"HKCU\Test\", ValueName = "A" },
            new() { Kind = "Значение реестра", Path = @"HKCU\test", ValueName = "b" },
            new() { Kind = "Ключ реестра", Path = @"HKCU\test" }
        ] };
        var recycle = new CleanRule { Analyzed = true, RecycleBin = true, Size = 12, Count = 2 };
        Assert.Equal((46L, 6L), Winapp2.Totals([first, second, recycle, recycle]));
        second.Found[0].Checked = false;
        Assert.Equal((34L, 4L), Winapp2.Totals([first, second]));
        first.Found[0].Checked = false;
        Assert.Equal((0L, 3L), Winapp2.Totals([first, second]));
    }

    [Fact]
    public void Reanalysis_CancelDoesNotExposeOrDeleteStaleResults()
    {
        var file = Touch(@"Cache\keep.tmp");
        var rule = Winapp2.Parse($"[T]\nFileKey1={_root}\\Cache|*").Single();
        Winapp2.Analyze(rule, []);
        Assert.Equal((13L, 1L), Winapp2.Totals([rule]));
        Assert.ThrowsAny<OperationCanceledException>(() => Winapp2.Analyze(rule, [], new CancellationToken(true)));
        Assert.False(rule.Analyzed);
        Assert.Equal((0L, 0L), Winapp2.Totals([rule]));
        using var tx = UndoTx.Begin("cancelled scan");
        Assert.Equal((0L, 0), Winapp2.Clean([rule], tx));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public void Glob_LiteralsWildcardsAndFiles_HonorCancellation()
    {
        var file = Touch(@"App\Profile 1\Cache\x.tmp");
        Touch(@"App\Profile 12\Cache\y.tmp");
        Assert.Equal(file, Assert.Single(Winapp2.Glob(file, files: true)));
        Assert.Empty(Winapp2.Glob(file));
        Assert.Equal(file, Assert.Single(Winapp2.Glob(_root + @"\Ap*\profile ?\Cache\*.TMP", files: true)), ignoreCase: true);
        Assert.Equal(2, Winapp2.Glob(_root + @"\App\Profile *\Cache\").Count);
        Assert.Empty(Winapp2.Glob(@"relative\*"));
        Assert.ThrowsAny<OperationCanceledException>(() => Winapp2.Glob(_root + @"\*", ct: new CancellationToken(true)));
    }

    [Fact]
    public void Scan_SkipsIgnoredTreesAndMatchesOnlyWholePathsAndPatterns()
    {
        Touch(@"logs\ignore\deep\reject.log");
        Touch(@"logs\reject.log");
        Touch(@"logs\sub\skip.txt");
        Touch(@"logs\sub\secret.log");
        var keep = Touch(@"logs\ignore-other\include.LOG");
        var rule = Winapp2.Parse($"""
            [Logs]
            FileKey1={_root}\logs|*.log;*.bak|RECURSE
            FileKey2={_root}\logs\*|*.log|RECURSE
            ExcludeKey1=PATH|{_root}\logs\|secret.log
            """).Single();
        Winapp2.Analyze(rule, [_root + @"\LOGS\ignore\", _root + @"\logs\reject.log"]);
        Assert.Equal(keep, Assert.Single(rule.Found).Path);
        Assert.Equal((13L, 1L), (rule.Size, rule.Count));
    }

    [Fact]
    public void RemoveSelfWildcard_ScansChildrenOnly_AndKeepsIgnoredFolders()
    {
        var direct = Touch(@"Temp\root.tmp");
        var child = Touch(@"Temp\one\file.tmp");
        var deep = Touch(@"Temp\two\nested\file.tmp");
        var ignored = Touch(@"Temp\ignore\keep.tmp");
        var other = Touch(@"Temp\one\other.txt");
        var rule = Winapp2.Parse($"""
            [Children only]
            FileKey1={_root}\Temp\*|*.tmp|REMOVESELF
            """).Single();
        Winapp2.Analyze(rule, [_root + @"\Temp\ignore"]);
        Assert.Equal((26L, 2L), (rule.Size, rule.Count));
        Assert.Equal(4, rule.Found.Count);
        Assert.Equal(new[] { "one", "two" }, rule.Found.Where(i => i.Kind == "Папка").Select(i => Path.GetFileName(i.Path)).Order());
        using var tx = UndoTx.Begin("private child tree");
        Assert.Equal((26L, 0), Winapp2.Clean([rule], tx));
        Assert.True(File.Exists(direct));
        Assert.True(File.Exists(ignored));
        Assert.True(File.Exists(other));
        Assert.False(File.Exists(child));
        Assert.False(File.Exists(deep));
        Assert.False(Directory.Exists(Path.Combine(_root, "Temp", "two")));
    }

    [Fact]
    public void Clean_RespectsNestedEmptyExclusionsAndNewExclusionsAfterScan()
    {
        var old = Path.Combine(_root, @"Temp\cache\keep\empty");
        Directory.CreateDirectory(old);
        var keep = Touch(@"Temp\logs\important.tmp");
        var remove = Touch(@"Temp\cache\junk.tmp");
        var rule = Winapp2.Parse($"[Temp]\nFileKey1={_root}\\Temp\\*|*|REMOVESELF").Single();
        Winapp2.Analyze(rule, [old]);
        Assert.Equal(2, rule.Count);
        var saved = File.Exists(Winapp2.IgnorePath) ? File.ReadAllBytes(Winapp2.IgnorePath) : null;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Winapp2.IgnorePath)!);
            File.WriteAllLines(Winapp2.IgnorePath, [keep]);
            using var tx = UndoTx.Begin("private exclusions");
            Assert.Equal((13L, 0), Winapp2.Clean([rule], tx));
            Assert.False(File.Exists(remove));
            Assert.True(Directory.Exists(old));
            Assert.True(File.Exists(keep));
        }
        finally
        {
            if (saved == null) File.Delete(Winapp2.IgnorePath);
            else File.WriteAllBytes(Winapp2.IgnorePath, saved);
        }
    }

    [Fact]
    public void Clean_SkipsAProfileReplacedByAJunctionAfterAnalysis()
    {
        var keep = Touch(@"outside\logs\file.tmp");
        var temp = Touch(@"profile\logs\file.tmp");
        var empty = Path.Combine(_root, @"outside\logs\empty");
        Directory.CreateDirectory(empty);
        var rule = Winapp2.Parse($"[Logs]\nFileKey1={_root}\\profile\\logs|*|REMOVESELF").Single();
        Winapp2.Analyze(rule, []);
        Assert.Equal(1, rule.Count);
        File.Delete(temp);
        Directory.Delete(Path.GetDirectoryName(temp)!);
        var link = Path.Combine(_root, "profile");
        Directory.Delete(link);
        CreateJunction(link, Path.Combine(_root, "outside"));
        try
        {
            using var tx = UndoTx.Begin("private junction");
            Assert.Equal(0, Winapp2.Clean([rule], tx).Freed);
            Assert.True(File.Exists(keep));
            Assert.True(Directory.Exists(empty));
        }
        finally { Directory.Delete(link); }
    }

    static void CreateJunction(string link, string target)
    {
        using var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
            new[] { "/c", "mklink", "/J", link, target }) { CreateNoWindow = true })!;
        proc.WaitForExit();
        Assert.Equal(0, proc.ExitCode);
    }

    [Fact]
    public void FileKeys_CannotReachAFileThroughALiteralJunction()
    {
        var keep = Touch(@"outside\logs\precious.log");
        var link = Path.Combine(_root, "link");
        CreateJunction(link, Path.Combine(_root, "outside"));
        try
        {
            var rule = Winapp2.Parse($"[Test]\nFileKey1={link}\\logs|*.log|REMOVESELF\nFileKey2={link}|*|RECURSE").Single();
            Winapp2.Analyze(rule, []);
            Assert.Empty(rule.Found);
            Assert.True(File.Exists(keep));
        }
        finally { Directory.Delete(link); }
    }
}
