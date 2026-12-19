using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using RegKeeper.Core;

namespace RegKeeper.Modules;

/// <summary>One group of cleanup rules: a tri-state tick over its rules, folded unless opened.</summary>
public sealed class CleanGroup : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public string Name { get; init; } = "";
    public string Glyph { get; init; } = "";
    public List<CleanRule> Items { get; init; } = new();
    /// <summary>The two columns of rules; fresh lists on every read, so a raised change re-creates the rows.</summary>
    public List<CleanRule> Left => Items.Take((Items.Count + 1) / 2).ToList();
    public List<CleanRule> Right => Items.Skip((Items.Count + 1) / 2).ToList();
    bool _open;
    public bool Open { get => _open; set { _open = value; Raise(nameof(Open)); } }
    public bool? State
    {
        get => Items.All(r => r.Checked) ? true : Items.Any(r => r.Checked) ? null : false;
        set { foreach (var r in Items) r.Checked = value == true; Raise(); }
    }
    long Found => Winapp2.Totals(Items.Where(r => r.Checked)).Size;
    public string SizeText => Items.Any(r => r.Analyzed) ? Sys.Size(Found) : "-";
    public string Summary => L.T($"Правил: {Items.Count} · отмечено {Items.Count(r => r.Checked)}");
    public void Raise(params string[] names) { foreach (var n in names.Append(nameof(State)).Append(nameof(SizeText)).Append(nameof(Summary))) PropertyChanged?.Invoke(this, new(n)); }
}

public partial class DiskCleanupView : UserControl
{
    List<CleanRule> _all = new();
    List<CleanRule> _visible = new();
    List<CleanGroup> _groups = new();
    List<CleanGroup> _tiles = new();
    CleanRule? _components;
    long? _free;
    string? _activity;
    string _kind = "browser";
    readonly Dictionary<string, string> _subcategories = new();
    readonly Action _bar;

    public DiskCleanupView()
    {
        InitializeComponent();
        L.Apply(this);
        BrowserTab.IsChecked = true;
        _bar = Ui.Bar(Groups, Bar, BarText, () => _all.Count(r => r.Checked),
                      n => L.T($"Отмечено: {n}") + (_free is { } f ? " · " + Sys.Size(f) : ""));
        SizeChanged += (_, e) =>
        {
            // Reserve a usable viewport for rules and their warnings even at the minimum window height.
            var compact = e.NewSize.Height < 650;
            var narrow = e.NewSize.Width < 880;
            Description.Visibility = compact || narrow ? Visibility.Collapsed : Visibility.Visible;
            Overview.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
            CompactSummary.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
            CategoryScroll.MaxHeight = compact ? 72 : 108;
            TotalPanel.Width = narrow ? 170 : 250;
            Search.Width = narrow ? 170 : 290;
        };
        Loaded += async (_, _) => { if (_all.Count == 0 && IsEnabled) await Reload(); };
    }

    void Columns_Changed(object sender, SizeChangedEventArgs e)
    {
        if (!e.WidthChanged) return;
        var columns = (Grid)sender;
        var stack = e.NewSize.Width < 830;
        Grid.SetColumnSpan(columns.Children[0], stack ? 2 : 1);
        Grid.SetColumnSpan(columns.Children[1], stack ? 2 : 1);
        Grid.SetColumn(columns.Children[1], stack ? 0 : 1);
        Grid.SetRow(columns.Children[1], stack ? 1 : 0);
    }

    async Task Reload() => await Ui.Busy(this, async () =>
    {
        var catalog = await Task.Run(Winapp2.Load);
        // DISM can take minutes. Keep it outside every bulk action, even with a tick from an older version.
        _components = catalog.First(r => r.ComponentStore);
        _all = catalog.Where(r => !r.ComponentStore).ToList();
        _tiles = Kinds.Select(k => new CleanGroup { Name = k.Name, Glyph = k.Glyph, Items = _all.Where(r => Kind(r) == k.Id).ToList() }).ToList();
        Tiles.ItemsSource = _tiles;
        ApplyFilter();
        UpdateStatus();
        Status.Visibility = File.Exists(Winapp2.IniPath) ? Visibility.Collapsed : Visibility.Visible;
    });

    static (string Id, string Name, string Glyph)[] Kinds =>
        [("browser", L.T("Браузер"), ""), ("games", L.T("Игры"), ""), ("windows", L.T("Windows"), "")];

    internal static string Kind(CleanRule r) =>
        r.Category == L.T("Windows") || r.ComponentStore || r.RecycleBin ? "windows"
        : r.Category == L.T("Браузеры") || r.Category == L.T("Интернет") || r.Category is "Firefox" or "Google Chrome" or "Microsoft Edge" ? "browser"
        : r.Category == L.T("Игры") ? "games" : "windows";

    internal static string Subcategory(CleanRule r)
    {
        if (Kind(r) != "windows") return r.Product.Length > 0 ? r.Product : r.Name;
        if (r.Category == L.T("Разработка") || r.Category == L.T("Приложения")) return r.Category;
        if (r.ComponentStore || r.Key.Contains("Windows Update", StringComparison.OrdinalIgnoreCase)
            || r.Key is "Предыдущая версия Windows (Windows.old)" or "Загрузки Windows Update" or "Кэш оптимизации доставки" or "Журналы оркестратора обновлений") return L.T("Обновления Windows"); // i18n: keep (stable rule keys)
        if (r.RecycleBin) return L.T("Корзина");
        if (r.Key.Contains("временные файлы", StringComparison.OrdinalIgnoreCase)) return L.T("Временные файлы"); // i18n: keep
        if (r.Key is "Дампы памяти" or "Отчёты об ошибках Windows" or "Дампы ядра LiveKernelReports" or "Временные отчёты об ошибках Windows") return L.T("Ошибки и отчёты"); // i18n: keep
        if (r.Key.Contains("журналы", StringComparison.OrdinalIgnoreCase) || r.Key is "Диагностические трассы Windows" or "Отчёты производительности Windows") return L.T("Журналы и диагностика"); // i18n: keep
        if (r.Key.Contains("кэш", StringComparison.OrdinalIgnoreCase)) return L.T("Кэш Windows"); // i18n: keep
        return r.Category == L.T("Windows") ? L.T("Система") : r.Category;
    }

    void ApplyFilter()
    {
        if (Search == null || Subtabs == null) return;
        var q = Search.Text.Trim();
        var matches = _all.Where(r => Kind(r) == _kind && (q == ""
            || (r.Name + " " + r.Category + " " + Subcategory(r)).Contains(q, StringComparison.OrdinalIgnoreCase))).ToList();
        var categories = matches.Select(Subcategory).Distinct().OrderBy(c => c).ToList();
        var selected = _subcategories.GetValueOrDefault(_kind, "");
        if (!categories.Contains(selected)) selected = categories.FirstOrDefault() ?? "";
        // A search may temporarily hide the remembered subtab.
        if (q == "") _subcategories[_kind] = selected;
        Subtabs.Children.Clear();
        foreach (var category in categories)
        {
            var tab = new RadioButton { Content = category, Tag = category, GroupName = "DiskSubtabs",
                Style = (Style)FindResource("Segment"), IsChecked = category == selected,
                Margin = new Thickness(0, 0, 6, 6) };
            tab.Checked += Subtab_Checked;
            Subtabs.Children.Add(tab);
        }
        ShowRules(matches.Where(r => Subcategory(r) == selected).ToList());
    }

    void ShowRules(List<CleanRule> rules)
    {
        _visible = rules;
        _groups = rules.GroupBy(r => r.Category).Select(g => new CleanGroup
        {
            Name = g.Key, Items = g.ToList(), Open = true
        }).ToList();
        Groups.ItemsSource = _groups;
        RuleScroll.ScrollToTop();
    }

    void Kind_Checked(object s, RoutedEventArgs e)
    {
        _kind = (string)((FrameworkElement)s).Tag;
        ComponentsBtn.Visibility = _kind == "windows" ? Visibility.Visible : Visibility.Collapsed;
        ApplyFilter();
    }

    void Subtab_Checked(object s, RoutedEventArgs e)
    {
        var category = (string)((FrameworkElement)s).Tag;
        _subcategories[_kind] = category;
        var q = Search.Text.Trim();
        ShowRules(_all.Where(r => Kind(r) == _kind && Subcategory(r) == category && (q == ""
            || (r.Name + " " + r.Category + " " + category).Contains(q, StringComparison.OrdinalIgnoreCase))).ToList());
    }

    void UpdateStatus()
    {
        var free = _free = _all.Any(r => r.Analyzed) ? Winapp2.Totals(_all.Where(r => r.Checked)).Size : null;
        FreeText.Text = free is { } f ? Sys.Size(f) : "-";
        FreeHint.Text = _activity ?? (free == null ? L.T("Размер появится после анализа") : L.T($"По отмеченным правилам: {_all.Count(r => r.Checked)}"));
        CleanBtn.Content = free is > 0 ? L.T($"Очистить {Sys.Size(free.Value)}") : L.T("Очистить");
        foreach (var tile in _tiles) tile.Raise();
        _bar?.Invoke();
        if (free == null || _activity != null) return;
        // the sidebar counter and the Windows Apps "can be freed" card read this
        Microsoft.Win32.Registry.SetValue(MainWindow.Key, "LastFreeable", free.Value.ToString());
        MainWindow.SetBadge(typeof(DiskCleanupView), free > 0 ? Sys.Size(free.Value) : null);
    }

    void Search_TextChanged(object s, TextChangedEventArgs e) => ApplyFilter();

    void Group_Click(object s, RoutedEventArgs e) => UpdateStatus(); // the State binding has already ticked the rules

    void Rule_Click(object s, RoutedEventArgs e)
    {
        var r = (CleanRule)((FrameworkElement)s).DataContext;
        _groups.FirstOrDefault(g => g.Items.Contains(r))?.Raise();
        UpdateStatus();
    }

    void Fold_Click(object s, RoutedEventArgs e)
    {
        var g = (CleanGroup)((FrameworkElement)s).DataContext;
        g.Open = !g.Open;
    }

    /// <summary>Group sums and the hero after sizes or ticks changed; the rows follow their rules themselves.</summary>
    void Refresh()
    {
        foreach (var g in _groups) g.Raise();
        UpdateStatus();
    }

    /// <summary>
    /// Only the action buttons wait (Actions disabled): the list, the search and the other tabs stay usable.
    /// Each rule shows its size as soon as its own walk ends.
    /// </summary>
    async Task<bool> Analyze(List<CleanRule> rules)
    {
        Winapp2.SaveChecked(_all);
        if (rules.Count == 0) return true;
        foreach (var r in rules)
        {
            r.Analyzed = false;
            r.Scanning = true;
        }
        // Rows publish their own sizes. Bound the work on the dispatcher even on very large catalogs.
        var completed = 0;
        var shown = 0;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            var done = Volatile.Read(ref completed);
            if (shown == done) return;
            shown = done;
            _activity = L.T($"Проверено {done} из {rules.Count}");
            Refresh();
        };
        _activity = L.T("Идёт анализ…");
        Refresh();
        timer.Start();
        try
        {
            return await Ui.Busy(Actions, ct => Task.Run(() =>
            {
                var ignore = Winapp2.LoadIgnore();
                var queue = System.Collections.Concurrent.Partitioner.Create(rules, System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering);
                Parallel.ForEach(queue, new ParallelOptions { CancellationToken = ct }, r =>
                {
                    Winapp2.Analyze(r, ignore, ct);
                    Interlocked.Increment(ref completed);
                });
            }, ct));
        }
        finally
        {
            timer.Stop();
            _activity = null;
            foreach (var r in rules) r.Scanning = false;
            Refresh();
        }
    }

    async void Analyze_Click(object s, RoutedEventArgs e) { if (Actions.IsEnabled) await Analyze(_all.Where(r => r.Checked).ToList()); }
    async void AnalyzeAll_Click(object s, RoutedEventArgs e) { if (Actions.IsEnabled) await Analyze(_all); }

    async void Components_Click(object s, RoutedEventArgs e)
    {
        if (!Actions.IsEnabled || _components is not { } rule) return;
        _activity = L.T("DISM проверяет компоненты…");
        FreeHint.Text = _activity;
        try
        {
            if (!await Ui.Busy(Actions, ct => Task.Run(() => Winapp2.Analyze(rule, [], ct), ct))) return;
            if (rule.Count == 0) { Ui.Info(L.T("Устаревших компонентов Windows не найдено.")); return; }
            // DISM's backup size includes disabled features. It is not a promise of reclaimable space.
            if (!Ui.Confirm(L.T("DISM нашёл устаревшие компоненты Windows. Очистить их?\n\nОчистка может занять несколько минут. Остановить её после запуска нельзя."))) return;
            _activity = L.T("DISM очищает компоненты…");
            FreeHint.Text = _activity;
            await CleanRules([rule]);
        }
        finally
        {
            _activity = null;
            UpdateStatus();
        }
    }

    async void Clean_Click(object s, RoutedEventArgs e)
    {
        if (!Actions.IsEnabled) return; // the dock's button while a run goes
        if (_all.Where(r => r.Checked && !r.Analyzed).ToList() is { Count: > 0 } fresh && !await Analyze(fresh)) return;
        var rules = _all.Where(r => r.Checked && r.Analyzed && r.Count > 0).ToList();
        if (rules.Count == 0) { Ui.Info(L.T("Нечего удалять.")); return; }
        var warn = rules.Where(r => r.Warning != null).Select(r => $"• {r.Name}: {r.Warning}").ToList();
        var totals = Winapp2.Totals(rules);
        if (!Ui.Confirm(L.T($"Удалить {totals.Count} объектов ({Sys.Size(totals.Size)}) по {rules.Count} правилам?\n") +
                        L.T("Файлы удаляются без корзины.") + (warn.Count > 0 ? L.T("\n\nВнимание:\n") + string.Join("\n", warn) : ""))) return;

        await CleanRules(rules);
    }

    async Task CleanRules(List<CleanRule> rules)
    {
        (long Freed, int Failed)? result = null;
        await Ui.Busy(Actions, () => Task.Run(() =>
        {
            using var tx = UndoTx.Begin(L.T("Очистка диска: ") + string.Join(", ", rules.Select(r => r.Name).Take(10)));
            result = Winapp2.Clean(rules, tx);
        }));
        if (result is { } res)
            Ui.Info(L.T($"Освобождено: {Sys.Size(res.Freed)}") + (res.Failed > 0 ? L.T($"\nПропущено (заняты или нет доступа): {res.Failed}") : ""));
        Refresh();
    }

    void Details_Click(object s, RoutedEventArgs e)
    {
        if (((FrameworkElement)s).DataContext is not CleanRule { Analyzed: true } r) return; // "…": still being walked
        if (r.Found.Count == 0) { Ui.Info(L.T("Ничего не найдено.")); return; }
        ChecklistWindow.Ask(r.Name, L.T("Снимите галочки с того, что нужно оставить. Папки удаляются, только если опустели."), r.Found, L.T("Готово"));
        r.Size = r.Found.Where(l => l.Checked).Sum(l => l.Size);
        Refresh();
    }

    void All_Click(object s, RoutedEventArgs e) => SetChecked(_visible, true);
    void None_Click(object s, RoutedEventArgs e) => SetChecked(_all, false);

    void SetChecked(List<CleanRule> rules, bool v)
    {
        rules.ForEach(r => r.Checked = v);
        Refresh();
    }

    async void Download_Click(object s, RoutedEventArgs e)
    {
        var count = 0;
        await Ui.Busy(this, async ct => count = await Winapp2.Download(ct));
        if (count == 0) return;
        Ui.Info(L.T($"winapp2.ini обновлён, правил в базе: {count}."));
        await Reload();
    }

    void Ignore_Click(object s, RoutedEventArgs e)
    {
        if (!File.Exists(Winapp2.IgnorePath))
            File.WriteAllText(Winapp2.IgnorePath, L.T("; Пути (папки или файлы), которые очистка никогда не трогает. По одному на строку.\r\n"));
        Sys.Open(Winapp2.IgnorePath);
    }
}
