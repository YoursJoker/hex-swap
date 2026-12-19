using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path = System.IO.Path;

[assembly: AssemblyTitle("海克斯秒换")]
[assembly: AssemblyProduct("HexSwap")]
[assembly: AssemblyVersion("1.2.0.0")]
[assembly: AssemblyFileVersion("1.2.0.0")]

namespace HexSwap
{
    internal sealed class App
    {
        internal readonly HeroCatalog heroes;
        readonly Dictionary<int,Action> refreshButtons = new Dictionary<int,Action>();
        readonly string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HexSwap", "settings.json");
        internal string SettingsFile { get; set; }
        internal readonly Window window;
        internal readonly Engine engine;
        internal readonly Options options;
        readonly bool demo;
        string lastStatus = "";
        int previousHero = -1, previousReserved = -1;
        Brush Mint { get { return (Brush)window.Resources["Mint"]; } }
        Brush Dim { get { return (Brush)window.Resources["Dim"]; } }
        Brush Gold { get { return (Brush)window.Resources["Gold"]; } }
        T Find<T>(string key) where T:class { return (T)window.FindName(key); }
        TextBlock Label(string key) { return Find<TextBlock>(key); }
        Button ButtonOf(string key) { return Find<Button>(key); }
        string Name(int id) { return heroes.Name(id); }

        [STAThread]
        static void Main(string[] args)
        {
            bool demo = args.Contains("--demo");
            bool first;
            using (var mutex = new Mutex(true,@"Local\HexSwap.Desktop" + (demo ? ".Demo" : ""),out first))
            {
                if (!first) { MessageBox.Show("工具已在运行，请查看任务栏。","海克斯秒换"); return; }
                var application = new Application();
                var app = new App(demo);
                app.window.Loaded += async delegate { await app.engine.Run(); };
                application.Run(app.window);
            }
        }

        internal App(bool demo)
        {
            this.demo = demo;
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))
                window = (Window)XamlReader.Load(input);
            options = demo ? new Options() : Options.Read(file);
            heroes = new HeroCatalog(demo ? null : Path.Combine(Path.GetDirectoryName(file),"heroes"));
            engine = new Engine(demo ? (Func<IClient>)(() => new Demo()) : LeagueClient.Connect,options);
            heroes.Updated = id => {
                if (id == 0 || id == engine.Current)
                {
                    previousHero = -1;
                    Render();
                }
                if (id == 0)
                    foreach (var update in refreshButtons.Values) update();
                else if (refreshButtons.ContainsKey(id)) refreshButtons[id]();
            };
            engine.Changed = async delegate {
                Render();
                await heroes.Sync(engine.Assets,engine.Supported && engine.Phase=="ChampSelect",
                    engine.Current,engine.Bench);
            };
            engine.Log = Log;
            engine.Name = Name;
            window.Closed += delegate { heroes.Updated = delegate {}; engine.Dispose(); };
            window.SourceInitialized += delegate {
                var work = SystemParameters.WorkArea;
                if (work.Height < window.Height || work.Width < window.Width)
                {
                    double scale = Math.Min(work.Width/window.Width,work.Height/window.Height);
                    ((FrameworkElement)window.Content).LayoutTransform = new ScaleTransform(scale,scale);
                    window.Height *= scale;
                    window.Width *= scale;
                }
            };
            Find<Grid>("TitleBar").MouseLeftButtonDown += delegate(object s,MouseButtonEventArgs e) {
                if (e.ButtonState == MouseButtonState.Pressed) window.DragMove();
            };
            ButtonOf("Exit").Click += delegate { window.Close(); };
            ButtonOf("Minimize").Click += delegate { window.WindowState=WindowState.Minimized; };
            ButtonOf("Pin").Click += delegate { options.Pinned=!options.Pinned; UpdatePin(); Save(); };
            ButtonOf("Help").Click += delegate { Help(); };
            UpdatePin();
            var autoAccept = Find<CheckBox>("AutoAccept");
            autoAccept.IsChecked = options.AutoAccept;
            RoutedEventHandler onAcceptToggle = delegate {
                options.AutoAccept = autoAccept.IsChecked == true;
                Log(options.AutoAccept ? "已开启自动接受对局" : "已关闭自动接受对局",false);
                Save();
                Render();
            };
            autoAccept.Checked += onAcceptToggle;
            autoAccept.Unchecked += onAcceptToggle;
            var autoReturn = Find<CheckBox>("AutoReturn");
            autoReturn.IsChecked = options.AutoReturn;
            RoutedEventHandler onReturnToggle = async delegate {
                options.AutoReturn = autoReturn.IsChecked == true;
                Log(options.AutoReturn ? "已开启自动返回房间" : "已关闭自动返回房间",false);
                Save();
                await engine.UpdateAutoReturn();
            };
            autoReturn.Checked += onReturnToggle;
            autoReturn.Unchecked += onReturnToggle;
            var delaySwap = Find<CheckBox>("DelaySwap");
            delaySwap.IsChecked = options.DelaySwap;
            RoutedEventHandler onDelayToggle = delegate {
                bool on = delaySwap.IsChecked == true;
                options.DelaySwap = on;
                if (!on) engine.CancelReservation();
                UpdateDelayControls();
                Log(on ? "已切换为延迟换人（默认）" : "已切换为立即换人",false);
                Save();
                Render();
            };
            delaySwap.Checked += onDelayToggle;
            delaySwap.Unchecked += onDelayToggle;
            foreach (string key in new[]{"DelayMin","DelayMax"})
            {
                var box = Find<TextBox>(key);
                box.Text = (key=="DelayMin" ? options.DelayMinMs : options.DelayMaxMs).ToString();
                box.PreviewTextInput += delegate(object s,TextCompositionEventArgs e) {
                    e.Handled = String.IsNullOrEmpty(e.Text) || e.Text.Any(ch => !Char.IsDigit(ch));
                };
                box.PreviewKeyDown += delegate(object s,KeyEventArgs e) {
                    if (e.Key == Key.Space) { e.Handled = true; return; }
                    if (e.Key == Key.Enter) { CommitDelayRange(); Keyboard.ClearFocus(); e.Handled = true; }
                };
                DataObject.AddPastingHandler(box, delegate(object s,DataObjectPastingEventArgs e) {
                    if (!e.DataObject.GetDataPresent(typeof(string))) { e.CancelCommand(); return; }
                    var pasted = (e.DataObject.GetData(typeof(string)) as string ?? "").Trim();
                    if (pasted.Length == 0 || pasted.Any(ch => !Char.IsDigit(ch))) e.CancelCommand();
                });
                box.LostFocus += delegate { CommitDelayRange(); };
            }
            UpdateDelayControls();
            Log(demo ? "演示模式，不会操作客户端" : "第三方自动化可能带来账号风险，详见使用说明",false);
            Render();
        }

        void Save()
        {
            string target = SettingsFile ?? (demo ? null : file);
            if (target == null) return;
            try { options.Save(target); }
            catch (Exception) { Log("无法保存，设置仅在本次运行有效",true); }
        }

        void UpdateDelayControls()
        {
            var range = Find<StackPanel>("DelayRange");
            range.IsEnabled = options.DelaySwap;
            range.Opacity = options.DelaySwap ? 1 : .45;
        }

        void CommitDelayRange()
        {
            var minBox = Find<TextBox>("DelayMin");
            var maxBox = Find<TextBox>("DelayMax");
            int minVal, maxVal;
            if (!Int32.TryParse((minBox.Text ?? "").Trim(), out minVal)) minVal = options.DelayMinMs;
            if (!Int32.TryParse((maxBox.Text ?? "").Trim(), out maxVal)) maxVal = options.DelayMaxMs;
            int oldMin = options.DelayMinMs, oldMax = options.DelayMaxMs;
            options.DelayMinMs = minVal;
            options.DelayMaxMs = maxVal;
            options.Normalize();
            minBox.Text = options.DelayMinMs.ToString();
            maxBox.Text = options.DelayMaxMs.ToString();
            if (options.DelayMinMs != oldMin || options.DelayMaxMs != oldMax)
            {
                Log(options.DelayMinMs == options.DelayMaxMs
                    ? "已设置附加延迟为 " + options.DelayMinMs + "ms"
                    : "已设置附加延迟为 " + options.DelayMinMs + "~" + options.DelayMaxMs + "ms", false);
                Save();
                Render();
            }
        }

        void UpdatePin()
        {
            window.Topmost = options.Pinned;
            ButtonOf("Pin").Foreground = options.Pinned ? Mint : Dim;
            ButtonOf("Pin").ToolTip = options.Pinned ? "取消置顶" : "窗口置顶";
        }

        void Log(string text,bool error)
        {
            var logs = Find<StackPanel>("Logs");
            var row = new StackPanel {Orientation=Orientation.Horizontal, Height=26};
            row.Children.Add(new TextBlock {Text=DateTime.Now.ToString("HH:mm:ss"),Width=68,
                VerticalAlignment=VerticalAlignment.Center,Foreground=Dim,FontSize=12});
            row.Children.Add(new TextBlock {Text=text,VerticalAlignment=VerticalAlignment.Center,
                Foreground=error ? Gold : Mint, FontSize=12});
            logs.Children.Insert(0,row);
            if (logs.Children.Count>30) logs.Children.RemoveAt(30);
            Find<ScrollViewer>("History").ScrollToTop();
        }

        void Help()
        {
            MessageBox.Show(window,
                "仅支持海克斯大乱斗与普通大乱斗。两种模式共用「自动接受对局」开关。最小化仍有效，关闭窗口即可停止。\n\n" +
                "「自动返回房间」默认关闭。开启后，两种大乱斗进入战绩结算页 3 秒后会自动返回房间，不会自动开始匹配。等待期间关闭开关即可取消。\n\n" +
                "开启「延迟换人」后，自己选完就能预约。即使我方 5 人已选完，也要等客户端确认初选阶段结束，首批候补英雄才统一开始 3 秒冷却。之后新上架的英雄单独计时。\n\n" +
                "冷却已结束的英雄，点击立即换人。提前预约时，冷却结束后再等待附加延迟（默认 120~200 毫秒，范围 0~1000 毫秒）。上下限相等时使用固定延迟。再次点击同一英雄可取消预约。关闭开关后立即换人。两次请求至少间隔 1 秒。\n\n" +
                "先在游戏里选择初始英雄，再点候补席头像。实际换人结果以客户端为准。\n\n" +
                "英雄名称和头像自动跟随本机游戏客户端更新。读取失败时优先使用缓存，其次使用内置资料。\n\n" +
                "若提示权限不足，请用相同权限运行客户端和工具。客户端更新可能导致连接失败。第三方自动化可能违反游戏规则，带来账号处罚风险。\n\n" +
                "启动时添加 --demo 参数可离线试用，不会修改正式设置。\n\n" +
                "HexSwap is not endorsed by Riot Games and does not reflect the views or opinions of Riot Games or anyone officially involved in producing or managing Riot Games properties. Riot Games and all associated properties are trademarks or registered trademarks of Riot Games, Inc.",
                "海克斯秒换 · 使用说明", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        void Empty(string title,string hint)
        {
            Label("Reason").Text=title;
            Label("Hint").Text=hint;
        }

        void Describe()
        {
            string phase = "等待选人";
            if (engine.Error != 0)
            {
                Label("Phase").Text="等待客户端";
                switch(engine.Error)
                {
                    case -5: Empty("正在连接客户端",""); break;
                    case -1: Empty("等待英雄联盟启动","登录游戏后将自动连接"); break;
                    case -2: Empty("检测到多个客户端","请只保留一个客户端，工具将自动重连"); break;
                    case -3: Empty("无法读取客户端连接信息","请用相同权限运行游戏和本工具。\n若游戏以管理员身份运行，请同样启动本工具。"); break;
                    case -4: Empty("当前客户端未提供连接信息","请确认已登录游戏，工具将自动重试"); break;
                    default: Empty("暂时无法连接","请确认游戏已启动，工具将自动重试"); break;
                }
            }
            else
            {
                string mode = engine.Queue==2400 ? "海克斯大乱斗" : engine.Queue==450 ? "普通大乱斗" : "";
                switch(engine.Phase)
                {
                    case "Lobby": phase="游戏大厅"; break;
                    case "Matchmaking": phase="匹配中"; break;
                    case "ReadyCheck": phase="匹配成功"; break;
                    case "ChampSelect": phase="选择英雄"; break;
                    case "InProgress": case "GameStart": case "Reconnect": phase="对局进行中"; break;
                    case "EndOfGame": case "PreEndOfGame": case "WaitingForStats": phase="对局结束"; break;
                }
                Label("Phase").Text = mode.Length>0 ? mode : "客户端已连接";
                if (engine.Phase=="ChampSelect" && engine.Supported)
                {
                    Empty("候补席暂时为空","有新英雄时会自动显示");
                    if (engine.Current==0) phase="等待初选";
                }
                else if (engine.Phase=="ReadyCheck")
                    Empty(phase,options.CanAutoAccept(engine.Queue) ? "请留意客户端的确认结果" : "请在游戏中手动确认对局");
                else if (!engine.Supported && (engine.Phase=="ChampSelect" || engine.Phase=="Matchmaking"))
                    Empty("当前队列未启用","仅支持海克斯大乱斗和普通大乱斗");
                else Empty("等待大乱斗选人","进入选人阶段后，候补英雄会自动显示");
            }
            Label("Current").Text = engine.Current>0 ? Name(engine.Current) : phase;
            Label("Current").FontSize = Label("Current").Text.Length>6 ? 16 : 20;
        }

        void Render()
        {
            var color = engine.Error==0 ? Mint : Gold;
            var status = demo ? "演示模式" : engine.Error==0 ? "已连接" : engine.Error==-5 ? "连接中" : "未连接";
            Label("Connection").Text=status;
            Label("Connection").Foreground=color;
            Find<Ellipse>("Light").Fill=color;
            if (status!=lastStatus && !demo && engine.Error!=-5)
                Log(engine.Error==0 ? "已连接英雄联盟客户端" : "客户端未连接，正在自动重试",engine.Error!=0);
            lastStatus=status;
            Describe();
            if (previousHero!=engine.Current)
            {
                previousHero=engine.Current;
                var picture=heroes.ImageOf(engine.Current);
                Find<Ellipse>("Portrait").Fill=picture==null ? null : new ImageBrush(picture);
                Find<Ellipse>("Ring").Stroke=picture==null ? Dim : Gold;
                Find<System.Windows.Shapes.Path>("Placeholder").Visibility=picture==null ? Visibility.Visible : Visibility.Hidden;
            }
            var grid = Find<System.Windows.Controls.Primitives.UniformGrid>("Bench");
            int count=engine.Bench.Length;
            Label("Count").Text=count.ToString();
            Find<StackPanel>("Empty").Visibility=count>0 ? Visibility.Collapsed : Visibility.Visible;
            var tip = Label("Tip");
            if (count==0) { tip.Text=""; tip.Foreground=Dim; }
            else if (engine.Pending!=0) { tip.Text="正在换英雄…"; tip.Foreground=Mint; }
            else if (engine.Reserved!=0)
            {
                tip.Text="已预约换为 " + Name(engine.Reserved) +
                    (engine.WaitingForInitialPicks ? " · 等待初选阶段结束（再次点击取消）" : "（再次点击取消）");
                tip.Foreground=Gold;
            }
            else if (engine.Current>0 && options.DelaySwap && engine.WaitingForInitialPicks)
            {
                tip.Text="可点击预约 · 客户端结束初选后，候补英雄统一冷却 3 秒";
                tip.Foreground=Dim;
            }
            else if (engine.Current>0)
            {
                string range=options.DelayMinMs==options.DelayMaxMs
                    ? options.DelayMinMs.ToString() : options.DelayMinMs + "~" + options.DelayMaxMs;
                tip.Text=options.DelaySwap
                    ? "延迟模式 · 已就绪立即换，提前预约等冷却结束 +" + range + "ms"
                    : "点击头像立即换英雄（立即模式）";
                tip.Foreground=Dim;
            }
            else { tip.Text="请先在游戏中选择初始英雄"; tip.Foreground=Gold; }
            grid.IsEnabled=engine.Pending==0 && engine.Current>0;
            grid.Opacity=grid.IsEnabled ? 1 : .62;
            // WPF sends Click on release. Detaching a pressed button on an unrelated
            // roster update loses its mouse capture. Replace only slots that changed.
            for (int slot=grid.Children.Count-1; slot>=0; slot--)
            {
                int oldId=(int)((Button)grid.Children[slot]).Tag;
                if (slot<count && engine.Bench[slot]==oldId) continue;
                refreshButtons.Remove(oldId);
                grid.Children.RemoveAt(slot);
            }
            for (int slot=0; slot<count; slot++)
            {
                int id=engine.Bench[slot];
                if (refreshButtons.ContainsKey(id)) continue;
                var portrait = new Border {Width=62, Height=62, CornerRadius=new CornerRadius(7)};
                var stack=new StackPanel();
                stack.Children.Add(portrait);
                var label = new TextBlock { FontSize=12, HorizontalAlignment=HorizontalAlignment.Center,
                    TextTrimming=TextTrimming.CharacterEllipsis, MaxWidth=80, Margin=new Thickness(0,4,0,0) };
                stack.Children.Add(label);
                var button = new Button {Tag=id, Content=stack, Height=93, Margin=new Thickness(1,0,1,4),
                    Foreground=Brushes.White};
                // Preserve focus and any click in progress while the image loads.
                refreshButtons[id] = delegate {
                    bool reserved = engine.Reserved == id;
                    var pic=heroes.ImageOf(id);
                    portrait.Background=pic==null ? (Brush)Brushes.DarkSlateGray : new ImageBrush(pic);
                    portrait.BorderBrush=reserved ? Gold : Brushes.Transparent;
                    portrait.BorderThickness=reserved ? new Thickness(2) : new Thickness(0);
                    label.Text=Name(id);
                    label.Foreground=reserved ? Gold : Brushes.White;
                    button.ToolTip=reserved
                        ? "已预约 " + label.Text + "（点击取消预约）"
                        : "换为 " + label.Text + "  " + heroes.Title(id);
                    System.Windows.Automation.AutomationProperties.SetName(button,
                        (reserved ? "取消预约" : "换为") + label.Text);
                };
                refreshButtons[id]();
                button.Click += async delegate { await engine.Swap(id); };
                grid.Children.Insert(slot,button);
            }
            if (previousReserved!=engine.Reserved)
            {
                if (refreshButtons.ContainsKey(previousReserved)) refreshButtons[previousReserved]();
                previousReserved=engine.Reserved;
                if (refreshButtons.ContainsKey(previousReserved)) refreshButtons[previousReserved]();
            }
        }
    }
}
