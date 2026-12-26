using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("LXQuireCove")]
[assembly: AssemblyDescription("A read-only shelf for local EPUB collections")]
[assembly: AssemblyCompany("xytlx")]
[assembly: AssemblyVersion("0.1.0.0")]
[assembly: AssemblyFileVersion("0.1.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]

namespace Quire
{
    public sealed class Facet
    {
        public string Name { get; set; }
        public int Count { get; set; }
        public override string ToString() { return Name + " (" + Count + ")"; }
    }

    public sealed class Row
    {
        public Book Source { get; private set; }
        public string Display { get { return Source.Display; } }
        public string Path { get { return Source.Path; } }
        public string FileName { get { return Source.FileName; } }
        public string Byline { get; private set; }
        public string Group { get; private set; }
        public string Number { get; private set; }
        public string Color { get; private set; }
        static readonly string[] Cloths = {"#185348","#954D32","#435A70","#715339","#2D6667","#685064","#475936"};
        public Row(Book b, bool zh) {
            Source = b;
            int index = 0;
            foreach (char c in b.Display) index = (index * 31 + c) % Cloths.Length;
            Color = Cloths[index];
            Byline = b.Author == "" ? (zh ? "无作者信息" : "No author") : b.Author;
            Group = b.Series == "" ? "—" : b.Series;
            Number = b.Volume != "" ? b.Volume : (b.MissingVolume ? (zh ? "缺失" : "Missing") : "—");
            if (b.Reason != "") {
                Color = "#726351";
                Group = Number = "";
                Byline = Library.Explain(b.Reason,zh);
            }
        }
        public override string ToString() { return String.Join(", ", Display, Byline, Group, Number); }
    }

    public sealed class Shelf
    {
        public Grid Root { get; private set; }
        public bool Zh { get; private set; }
        public bool Busy { get { return scanning != null; } }
        public Action<ProcessStartInfo> Launch { get; set; }
        public Func<string> SavePath { get; set; }
        readonly string preference;
        readonly ListBox books, groups;
        readonly TextBox query;
        readonly ComboBox field;
        string[] roots = new string[0];
        Book[] all = new Book[0];
        string mode = "All";
        bool byAuthor, updating;
        CancellationTokenSource scanning;
        readonly System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer();
        int progress;
        string message = "";
        static readonly StringComparer Compare = StringComparer.OrdinalIgnoreCase;
        public BitmapSource Icon { get; private set; }

        [STAThread]
        public static void Main() {
            var app = new Application();
            string location = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            var shelf = new Shelf(location.Length == 0 ? "" : Path.Combine(location,"LXQuireCove","language"));
            var work = SystemParameters.WorkArea;
            var w = new Window {
                Title = "LXQuireCove", Content = shelf.Root, Icon = shelf.Icon,
                Width = Math.Min(work.Width,1232), Height = Math.Min(work.Height,810),
                MinWidth = 966, MinHeight = 620, WindowStartupLocation = WindowStartupLocation.CenterScreen
            };
            w.Closed += delegate { if (shelf.Busy) shelf.scanning.Cancel(); };
            app.Run(w);
        }

        T Get<T>(string name) where T : FrameworkElement { return (T)Root.FindName(name); }
        Button Btn(string name) { return Get<Button>(name); }
        TextBlock Label(string name) { return Get<TextBlock>(name); }
        string L(string en, string cn) { return Zh ? cn : en; }
        void Show(string name, bool visible) {
            Get<FrameworkElement>(name).Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }
        void On(string name, Action action) { Btn(name).Click += delegate { action(); }; }
        void Accessible(string name, string text) {
            AutomationProperties.SetName(Get<FrameworkElement>(name),text);
        }
        static Brush Paint(string value) {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(value);
        }

        public Shelf(string path) {
            preference = path;
            try {
                Zh = File.Exists(path) && new FileInfo(path).Length < 32 && File.ReadAllText(path) == "zh-CN";
            } catch { Zh = false; }
            var asm = typeof(Shelf).Assembly;
            using (var layout = asm.GetManifestResourceStream("Shelf.xaml")) Root = (Grid)XamlReader.Load(layout);
            using (var icon = asm.GetManifestResourceStream("app.ico")) {
                var decoder = new IconBitmapDecoder(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                Icon = decoder.Frames.Last();
            }
            Get<Image>("Logo").Source = Icon;
            Get<Image>("Etching").Source = Art.Cove();
            books = Get<ListBox>("Books");
            books.SizeChanged += delegate {
                // Reserve the scroll host inset, then divide the remaining height into whole rows.
                double room = Math.Max(72, books.ActualHeight - 2);
                var style = new Style(typeof(ListBoxItem), (Style)books.FindResource(typeof(ListBoxItem)));
                style.Setters.Add(new Setter(FrameworkElement.HeightProperty, Math.Floor(room / Math.Floor(room / 72))));
                books.ItemContainerStyle = style;
            };
            timer.Interval = TimeSpan.FromMilliseconds(350);
            timer.Tick += delegate { if (Busy) SetStatus(); };
            groups = Get<ListBox>("Groups");
            query = Get<TextBox>("Query");
            field = Get<ComboBox>("Field");
            Launch = info => Process.Start(info);
            SavePath = SelectFile;
            On("English", () => Language(false));
            On("Chinese", () => Language(true));
            On("Add", Choose);
            On("Choose", Choose);
            On("Cancel", () => { if (Busy) scanning.Cancel(); });
            On("Rescan", () => Start(roots));
            On("Clear", () => { all = new Book[0]; roots = new string[0]; Reset(); });
            On("Reset", Reset);
            On("Series", () => SwitchGroups(false));
            On("Authors", () => SwitchGroups(true));
            foreach (var id in new[] {"All","Missing","Skipped"}) {
                string key = id;
                On(key, () => { mode = key; ResetFilters(); });
            }
            On("Locate", Locate);
            On("PathToggle", () => TogglePath(Label("FullPath").Visibility != Visibility.Visible));
            On("Export", Export);
            On("Help", Help);
            query.TextChanged += delegate { if (!updating) Filter(false); };
            field.SelectionChanged += delegate { if (!updating) { UpdateGroups(true); Filter(true); } };
            groups.SelectionChanged += delegate { if (!updating) Filter(true); };
            books.SelectionChanged += delegate { if (!updating) Details(true); };
            Root.PreviewKeyDown += Keys;
            Root.PreviewDragOver += delegate(object sender, DragEventArgs e) {
                e.Effects = !Busy && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
                e.Handled = true;
            };
            Root.PreviewDrop += delegate(object sender, DragEventArgs e) {
                e.Handled = true;
                if (Busy) return;
                string[] items = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (items == null || items.Any(p => p.StartsWith(@"\\") || !Directory.Exists(p))) {
                    Notice("drop"); return;
                }
                Start(roots.Concat(items).ToArray());
            };
            Translate();
        }

        void Keys(object sender, KeyEventArgs e) {
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F && query.IsVisible) {
                query.Focus(); query.SelectAll();
            } else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.O && !Busy) Choose();
            else if (e.Key == Key.Escape && Busy) scanning.Cancel();
            else if (e.Key == Key.Escape) Reset();
            else if (e.Key == Key.F5 && roots.Length > 0 && !Busy) Start(roots);
            else if (e.Key == Key.F1) Help();
            else if (e.Key == Key.Enter && books.IsKeyboardFocusWithin && Btn("Locate").IsEnabled) Locate();
            else return;
            e.Handled = true;
        }

        void Help() {
            MessageBox.Show(Window.GetWindow(Root), L(
                "Choose a local folder or drop several folders. Include only unprotected EPUBs you may process. Nested folders are included. Links, protected books and unsafe packages are skipped.\n\nSelect an author or series, then search within the results. Volumes sort numerically within each series. Missing numbers come last. A missing series can mean a standalone book.\n\nExport creates a new CSV with visible rows and full paths. Keep it private. Clear shelf forgets the folder list without deleting books. Only the language choice is remembered.\n\nCtrl+O   Add folder     Ctrl+F   Search\nF5   Rescan     Esc   Cancel or reset filters\nEnter   Locate selected book in Explorer",
                "选择本地文件夹，也可拖入多个文件夹。仅处理你有权使用的无保护 EPUB。自动包含子文件夹，跳过链接、受保护的书籍和不安全的包。\n\n选择作者或丛书后，可在结果中继续搜索。卷号按数值排序，缺卷号的书排在本丛书末尾。无丛书信息也可能是独立作品。\n\n导出会新建 CSV，包含当前结果和完整路径，请注意保密。清空书架会忘记文件夹，不删除原书。仅记住语言选择。\n\nCtrl+O 添加文件夹     Ctrl+F 搜索\nF5 重新扫描     Esc 取消扫描或重置筛选\nEnter 在文件资源管理器中定位选中的书"),
                "LXQuireCove  ·  " + L("Help","帮助"),MessageBoxButton.OK,MessageBoxImage.Information);
        }

        void Choose() {
            using (var dialog = new Forms.FolderBrowserDialog()) {
                dialog.ShowNewFolderButton = false;
                dialog.Description = L("Choose a folder of authorized, unprotected EPUB files. Subfolders are included.",
                    "选择存放已获授权且无保护的 EPUB 的文件夹，包含子文件夹。");
                if (dialog.ShowDialog() == Forms.DialogResult.OK)
                    Start(roots.Concat(new[] {dialog.SelectedPath}).ToArray());
            }
        }

        string SelectFile() {
            var dialog = new Microsoft.Win32.SaveFileDialog {
                FileName = "LXQuireCove.csv", Filter = "CSV (*.csv)|*.csv", DefaultExt=".csv", AddExtension=true,
                Title = L("Save visible results with full paths to a new CSV","将当前结果和完整路径另存为新 CSV"),
                OverwritePrompt = false
            };
            return dialog.ShowDialog(Window.GetWindow(Root)) == true ? dialog.FileName : null;
        }
        void Export() {
            try {
                string file = SavePath();
                if (file == null) return;
                Library.Export(file,books.Items.Cast<Row>().Select(r => r.Source).ToArray(),Zh);
                Notice("saved");
            } catch { Notice("saveFailed"); }
        }

        void Locate() {
            var row = books.SelectedItem as Row;
            if (row == null || row.Source.Reason != "") return;
            try { Launch(Library.Reveal(row.Source)); Notice(""); }
            catch { Notice("missingFile"); }
        }

        public void Start(string[] paths) {
            if (Busy || paths.Length == 0) return;
            var wanted = paths.Distinct(Compare).ToArray();
            scanning = new CancellationTokenSource();
            var token = scanning.Token;
            progress = 0;
            timer.Start();
            MainState();
            Notice("");
            Task.Run(() => Library.Scan(wanted,token,n => Interlocked.Exchange(ref progress,n)), token)
                .ContinueWith(task => Root.Dispatcher.BeginInvoke(new Action(() => {
                    bool canceled = token.IsCancellationRequested || task.IsCanceled;
                    scanning.Dispose();
                    scanning = null;
                    timer.Stop();
                    if (task.Exception != null || canceled) {
                        MainState();
                        Notice(canceled ? "canceled" : "failed");
                        return;
                    }
                    bool refresh = roots.SequenceEqual(wanted,Compare);
                    roots = wanted;
                    all = task.Result;
                    if (refresh) { Translate(); Notice("refreshed"); }
                    else Reset();
                })));
        }

        void Language(bool chinese) {
            Zh = chinese;
            Translate();
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(preference));
                File.WriteAllText(preference, Zh ? "zh-CN" : "en");
                if (message == "preference") Notice("");
            } catch { Notice("preference"); }
        }

        void TranslateTags(DependencyObject parent) {
            var element = parent as FrameworkElement;
            if (element != null && element.Tag is string) {
                string[] pair = ((string)element.Tag).Split('|');
                string value = L(pair[0],pair[1]);
                if (element is Button) ((Button)element).Content = value;
                else if (element is TextBlock) ((TextBlock)element).Text = value;
            }
            if (element is ItemsControl) return;
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
                TranslateTags(child);
        }
        void Translate() {
            updating = true;
            Root.Language = XmlLanguage.GetLanguage(Zh ? "zh-CN" : "en");
            TextBlock.SetFontFamily(Root,new FontFamily(L("Segoe UI, Microsoft YaHei UI","Microsoft YaHei UI, Segoe UI")));
            TranslateTags(Root);
            int index = Math.Max(0,field.SelectedIndex);
            field.ItemsSource = Zh ? new[] {"全部缺失项","缺书名","缺作者","缺丛书","缺卷号"} :
                new[] {"All missing fields","No title","No author","No series","No volume"};
            field.SelectedIndex = index;
            Label("Placeholder").Text = L("Search titles, authors, series or files","搜索书名、作者、丛书或文件名");
            Label("LocateText").Text = L("Show in Explorer","定位原文件");
            foreach (string name in new[] {"All","Missing","Skipped","Add","Locate","Export"}) {
                int i = Array.IndexOf(new[] {"All","Missing","Skipped","Add","Locate","Export"},name);
                Accessible(name,Zh ? new[] {"全部书籍","缺失信息","已跳过","添加文件夹","定位原文件","导出 CSV"}[i] :
                    new[] {"All books","Missing info","Skipped","Add folder","Show in Explorer","Export CSV"}[i]);
            }
            Accessible("Query", Label("Placeholder").Text);
            Accessible("Field",L("Missing field","筛选缺失项"));
            Accessible("Books",L("Search results","搜索结果"));
            Btn("Clear").ToolTip = L("Forget all folders. Files stay in place.","移除所有文件夹，原文件保持不变。");
            Btn("Export").ToolTip = L("Write current rows and full paths to a new CSV.","将当前条目和完整路径写入新 CSV。");
            Btn("Reset").ToolTip = L("Show all books and clear filters (Esc)","显示全部书籍并重置筛选 (Esc)");
            Btn("Add").ToolTip = L("Scan a local folder and subfolders (Ctrl+O)","扫描本地文件夹和子文件夹 (Ctrl+O)");
            Highlight("English",!Zh,false);
            Highlight("Chinese",Zh,false);
            updating = false;
            UpdateGroups(true);
            Filter(false,true);
            SetStatus();
        }

        void Highlight(string id, bool active, bool dark) {
            var b = Btn(id);
            b.Background = Paint(dark ? (active ? "#346458" : "#133D36") : (active ? "#184E43" : "#FFFDF8"));
            b.BorderBrush = Paint(dark ? (active ? "#668A77" : "#133D36") : (active ? "#184E43" : "#C7CDC1"));
            b.Foreground = Paint(dark || active ? "#FFF8E8" : "#173F37");
            AutomationProperties.SetItemStatus(b,active ? L("Selected","已选中") : "");
        }

        void SwitchGroups(bool author) {
            byAuthor = author;
            if (mode == "Skipped") mode = "All";
            UpdateGroups(false);
            Filter(true);
        }
        void Reset() { mode = "All"; ResetFilters(); }
        void ResetFilters() {
            updating = true;
            field.SelectedIndex = 0;
            query.Clear();
            groups.SelectedIndex = -1;
            updating = false;
            UpdateGroups(false);
            Filter(true);
        }
        IEnumerable<Book> InMode() {
            var view = all.Where(b => mode == "Skipped" ? b.Reason != "" :
                b.Reason == "" && (mode != "Missing" || b.Missing));
            if (mode == "Missing") {
                switch (field.SelectedIndex) {
                    case 1: return view.Where(b=>b.Title=="");
                    case 2: return view.Where(b=>b.Author=="");
                    case 3: return view.Where(b=>b.Series=="");
                    case 4: return view.Where(b=>b.MissingVolume);
                }
            }
            return view;
        }
        void UpdateGroups(bool preserve) {
            updating = true;
            var prior = preserve ? groups.SelectedItem as Facet : null;
            double offset = Offset(groups);
            var names = InMode().SelectMany(b => byAuthor ? b.Authors : new[]{b.Series});
            var facets = names.Where(s=>s.Length>0).GroupBy(s=>s,Compare)
                .OrderBy(g=>g.Key,Compare).Select(g=>new Facet { Name=g.Key, Count=g.Count() }).ToArray();
            groups.ItemsSource = facets;
            if (prior != null) groups.SelectedItem = facets.FirstOrDefault(g => Compare.Equals(prior.Name,g.Name));
            if (preserve) Scroll(groups,offset);
            Highlight("Authors",byAuthor,true);
            Highlight("Series",!byAuthor,true);
            Accessible("Groups",byAuthor ? L("Authors","作者") : L("Series","丛书"));
            Label("GroupHint").Text = mode == "Skipped" ? L("Select a file to see why it was skipped.","选择文件可查看跳过原因。") :
                roots.Length == 0 ? L("Add a folder to browse its authors and series.","添加文件夹后即可浏览作者与丛书。") :
                L("No groups in this view.","当前视图中没有分组。");
            Show("GroupHint",facets.Length == 0);
            updating = false;
        }

        static ScrollViewer Viewer(DependencyObject parent) {
            if (parent is ScrollViewer) return (ScrollViewer)parent;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
                var viewer = Viewer(VisualTreeHelper.GetChild(parent,i));
                if (viewer != null) return viewer;
            }
            return null;
        }
        static double Offset(ListBox list) { var v = Viewer(list); return v == null ? 0 : v.VerticalOffset; }
        static void Scroll(ListBox list, double offset) {
            var viewer = Viewer(list);
            if (viewer != null) viewer.ScrollToVerticalOffset(offset);
        }
        void Filter(bool first, bool keep = false) {
            updating = true;
            var last = books.SelectedItem as Row;
            var selected = groups.SelectedItem as Facet;
            double offset = Offset(books);
            var view = InMode();
            if (selected != null) view = view.Where(b => byAuthor ?
                b.Authors.Contains(selected.Name,Compare) : Compare.Equals(b.Series,selected.Name));
            string term = query.Text.Trim();
            if (term != "") view = view.Where(b=>b.Matches(term));
            var rows = view.Select(b=>new Row(b,Zh)).ToArray();
            books.ItemsSource = rows;
            if (!first && last != null) books.SelectedItem = rows.FirstOrDefault(x => Compare.Equals(x.Path,last.Path));
            if (books.SelectedIndex == -1 && rows.Length != 0) books.SelectedIndex = 0;
            Scroll(books,keep ? offset : 0);
            updating = false;
            MainState();
            Details(!keep);
            if (!keep) Notice("");
        }

        void MainState() {
            bool skipped = mode == "Skipped", empty = all.Length == 0;
            foreach (string key in new[] {"All","Missing","Skipped"}) Highlight(key,mode == key,true);
            Label("AllCount").Text = all.Count(b => b.Reason == "").ToString();
            Label("MissingCount").Text = all.Count(b => b.Reason == "" && b.Missing).ToString();
            Label("SkippedCount").Text = all.Count(b => b.Reason != "").ToString();
            Label("Heading").Text = mode == "All" ? L("Bookshelf","我的书架") :
                skipped ? L("Skipped items","已跳过的项目") : L("Missing information","缺失信息");
            Label("Greeting").Text = Busy ? L("Scanning folders…","正在扫描文件夹…") :
                roots.Length == 0 ? L("Your books, in place","原地整理你的藏书") : L("No EPUB files found","未找到 EPUB 文件");
            Label("Intro").Text = Busy ? L("Reading local metadata. You can cancel this scan.","正在读取本地元数据，你可以取消扫描。") :
                roots.Length == 0 ? L("Browse EPUBs from different folders on one shelf.\nYour files stay where they are.",
                    "将不同文件夹里的 EPUB 汇集到同一书架。\n所有原书都保留在原处。") :
                L("Choose another folder or check the file extensions and rescan.","请选择其他文件夹，或检查文件扩展名后重新扫描。");
            Label("FolderCount").Text = roots.Length == 0 ? L("No folders added","尚未添加文件夹") :
                String.Format(L("Source folders   {0}","来源文件夹   {0}"), roots.Length);
            Label("FolderCount").ToolTip = roots.Length == 0 ? null : String.Join("\n", roots);
            Label("NameLabel").Text = skipped ? L("ITEM  /  REASON","项目  /  跳过原因") : L("TITLE  /  AUTHOR","书名  /  作者");
            Label("SeriesLabel").Text = skipped ? "" : L("SERIES","丛书");
            Label("VolumeLabel").Text = skipped ? "" : L("VOL. ↑","卷号 ↑");
            Label("NoBooks").Text = mode == "All" && all.Length > 0 && all.All(b => b.Reason != "") ?
                L("No readable books. Select Skipped to see why.","没有可读书籍，请在“已跳过”中查看原因。") :
                L("No matches. Reset the filters or try another search.","没有匹配项，请重置筛选或更换关键词。");
            Show("Welcome",empty); Show("Content",!empty); Show("Toolbar",!empty);
            Show("NoBooks",books.Items.Count == 0);
            Show("Field",mode == "Missing"); Show("Placeholder",query.Text.Length == 0);
            Show("SourceBar",roots.Length > 0); Show("Cancel",Busy);
            Btn("Export").IsEnabled = books.Items.Count > 0;
            foreach (string name in new[] {"Clear","Rescan","Add","Choose"}) Btn(name).IsEnabled = !Busy;
            foreach (string name in new[] {"All","Missing","Skipped","Authors","Series"}) Btn(name).IsEnabled = !empty;
        }

        void TogglePath(bool open) {
            Show("FullPath",open);
            Btn("PathToggle").Content = open ? L("Hide path","隐藏路径") : L("Show path","显示路径");
        }
        void Details(bool reset) {
            var row = books.SelectedItem as Row;
            Show("Detail",row != null);
            Btn("Locate").IsEnabled = row != null && row.Source.Reason == "";
            if (row == null) return;
            var b = row.Source;
            bool ok = b.Reason == "";
            Show("Cover",ok);
            Get<Border>("Cloth").Background = Paint(row.Color);
            Label("CoverTitle").Text = Label("Title").Text = row.Display;
            Label("CoverAuthor").Text = Label("By").Text = ok ? row.Byline : "";
            Label("CoverNumber").Text = b.Volume == "" ? "EPUB" : L("VOL.  ","第 ") + b.Volume + L(""," 卷");
            Label("Info").Text = ok ? L("Series   ","丛书   ") + row.Group + "\n" + L("Volume   ","卷号   ") + row.Number :
                L("Skipped. Check the file and rescan.","已跳过，请检查文件后重新扫描。");
            Label("Warning").Text = !ok ? row.Byline : !b.Missing ? "" : L("Missing ","缺失") + b.Issues(Zh);
            Label("Filename").Text = b.FileName;
            Label("FullPath").Text = b.Path;
            TogglePath(!reset && Label("FullPath").Visibility == Visibility.Visible);
            if (reset) Get<ScrollViewer>("DetailScroll").ScrollToTop();
        }

        void Notice(string code) { message = code; SetStatus(); }
        void SetStatus() {
            string text;
            switch(message) {
                case "canceled": text = L("Scan canceled. The previous shelf is unchanged.","扫描已取消，原书架保持不变。"); break;
                case "failed": text = L("Scan failed. Check the folders and try again.","扫描失败，请检查文件夹后重试。"); break;
                case "saved": text = L("New CSV saved. It includes full file paths.","已保存新 CSV，其中包含完整文件路径。"); break;
                case "saveFailed": text = L("Could not save. Choose a new .csv filename in a writable folder.","保存失败，请在可写文件夹中选用新的 .csv 文件名。"); break;
                case "preference": text = L("Language changed for this session. Could not save the preference.","本次切换已生效，无法保存语言偏好。"); break;
                case "missingFile": text = L("Cannot locate the file. Check its location and rescan.","无法定位文件，请检查文件位置并重新扫描。"); break;
                case "drop": text = L("Drop local folders only. Use Add folder to choose one.","仅支持拖入本地文件夹，也可点击“添加文件夹”。"); break;
                case "refreshed": text = L("Shelf refreshed. Original files unchanged.","书架已刷新，未更改原文件。"); break;
                default: text = roots.Length == 0 ? L("Read-only   ·   Use only unprotected EPUBs you have permission to scan.",
                    "只读扫描   ·   仅限你有权使用的无保护 EPUB。") :
                    String.Format(L("Showing {0}   ·   {1} books   ·   {2} skipped   ·   Read-only","当前显示 {0} 项   ·   共 {1} 本   ·   已跳过 {2} 项   ·   只读"),
                        books.Items.Count,Label("AllCount").Text,Label("SkippedCount").Text); break;
            }
            Label("Status").Text = Busy ? String.Format(L("Scanning folders…   {0} processed","正在扫描文件夹…   已处理 {0} 项"),
                Volatile.Read(ref progress)) : text;
        }
    }
}
