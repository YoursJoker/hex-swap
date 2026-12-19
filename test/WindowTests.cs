using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HexSwap;

class WindowTests
{
    class Assets : IHeroAssets
    {
        public int Requests;
        public bool Bad;
        public byte[] Picture=File.ReadAllBytes("ui/icons/22.png");
        public TaskCompletionSource<byte[]> Delayed;
        public Task<HeroInfo[]> Heroes()
        {
            if (Bad) throw new IOException();
            return Task.FromResult(new[] {
                new HeroInfo { id=-1, name="无" },
                new HeroInfo { id=9999, name="测试称号", description="新英雄" },
                new HeroInfo { id=81, name="探险家", description="更新名称" }
            });
        }
        public Task<byte[]> Icon(int id)
        {
            Requests++;
            if (Delayed!=null) return Delayed.Task;
            return Task.FromResult(Bad ? new byte[10] : Picture);
        }
    }

    static async Task TestUpdates(App app, UniformGrid grid)
    {
        var assets=new Assets();
        int[] ids={9999};
        app.engine.Bench=ids;
        app.engine.Changed();
        var button=(Button)grid.Children[0];
        var stack=(StackPanel)button.Content;
        var text=(TextBlock)stack.Children[1];
        var portrait=(Border)stack.Children[0];
        Check(text.Text=="#9999");
        await app.heroes.Sync(assets,true,81,ids);
        Check(grid.Children[0]==button && text.Text=="新英雄" && portrait.Background is ImageBrush);
        Check(button.ToolTip.ToString().Contains("测试称号"));
        Check(((TextBlock)app.window.FindName("Current")).Text=="更新名称");
        var first=app.heroes.ImageOf(9999);
        await app.heroes.Sync(assets,true,81,ids);
        Check(assets.Requests==2);
        Console.WriteLine("PASS new champion, changed name, in-place rendering and deduplication");

        await app.heroes.Sync(assets,false,0,new int[0]);
        assets.Picture=File.ReadAllBytes("ui/icons/99.png");
        await app.heroes.Sync(assets,true,81,ids);
        var next=app.heroes.ImageOf(9999);
        Check(first!=next && ((ImageBrush)portrait.Background).ImageSource==next);
        var path=Path.Combine(Path.GetFullPath("output"),"heroes-"+Guid.NewGuid().ToString("N"));
        var cached=new HeroCatalog(path);
        await cached.Sync(assets,true,81,ids);
        Check(File.ReadAllBytes(Path.Combine(path,"9999.png")).SequenceEqual(assets.Picture));
        assets.Picture=File.ReadAllBytes("ui/icons/103.png");
        await cached.Sync(new Assets{Picture=assets.Picture},true,81,ids);
        Check(File.ReadAllBytes(Path.Combine(path,"9999.png")).SequenceEqual(assets.Picture));
        var restored=new HeroCatalog(path);
        Check(restored.ImageOf(9999)!=null && restored.Name(9999)=="新英雄");
        Console.WriteLine("PASS changed portraits with identical IDs, reconnect and persisted cache");

        var saved=restored.ImageOf(9999);
        await restored.Sync(new Assets{Bad=true},true,81,ids);
        Check(restored.ImageOf(9999)==saved && restored.Name(9999)=="新英雄");
        File.WriteAllText(Path.Combine(path,"heroes.json"),"{");
        File.WriteAllText(Path.Combine(path,"81.png"),"bad");
        var fallback=new HeroCatalog(path);
        Check(fallback.Name(81)=="伊泽瑞尔" && fallback.ImageOf(81)!=null);
        var slow=new Assets{Delayed=new TaskCompletionSource<byte[]>()};
        var loading=restored.Sync(slow,true,9999,new int[0]);
        await restored.Sync(null,false,0,new int[0]);
        slow.Delayed.SetResult(assets.Picture);
        await loading;
        Check(restored.ImageOf(9999)==saved);
        Console.WriteLine("PASS broken PNG and JSON, failed requests, discarded stale response");
        foreach (string file in new[]{"81.png","9999.png","heroes.json"}) File.Delete(Path.Combine(path,file));
        Directory.Delete(path);
    }

    static void Capture(Window w, string name, int scale=1)
    {
        w.UpdateLayout();
        var panel = (FrameworkElement)w.Content;
        var image = new RenderTargetBitmap((int)w.ActualWidth*scale,(int)w.ActualHeight*scale,96*scale,96*scale,PixelFormats.Pbgra32);
        image.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var f=File.Create("output/" + name + ".png")) encoder.Save(f);
        Console.WriteLine("Captured " + name);
    }
    static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line=0)
    {
        if (!ok) throw new Exception("Window check failed at line "+line);
    }
    static void MoveFocus(TextBox from, IInputElement to)
    {
        from.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,0,from,to)
            { RoutedEvent=Keyboard.LostKeyboardFocusEvent });
    }
    static void CheckHit(Window window, FrameworkElement control)
    {
        window.UpdateLayout();
        var point = control.TranslatePoint(new Point(control.ActualWidth/2, control.ActualHeight/2), window);
        var hit = window.InputHitTest(point) as DependencyObject;
        if (!control.IsEnabled || hit == null || (control != hit && !control.IsAncestorOf(hit)))
            throw new Exception("Unreachable control: " + control.Name);
    }
    static void UpdateBench(App app, params int[] ids)
    {
        app.engine.HandleEvent(new ClientEvent {
            Kind=EventKind.Select,
            Select=new Selection {
                localPlayerCellId=2, benchEnabled=true,
                myTeam=new[] { new Champion { cellId=2, championId=app.engine.Current } },
                benchChampions=ids.Select(id => new Champion { championId=id }).ToArray()
            }
        });
    }
    static async Task TestCompactWindow(App app, UniformGrid grid)
    {
        var w=app.window;
        var history=(ScrollViewer)w.FindName("History");
        history.ScrollToBottom();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        double previous=history.VerticalOffset;
        Check(previous>0);
        app.engine.Log("新消息",false);
        app.engine.Log("第二条新消息",false);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(history.VerticalOffset==previous+52);
        history.ScrollToTop();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        app.engine.Log("已回到最新记录",false);
        Check(history.VerticalOffset==0);
        Console.WriteLine("PASS history stays anchored while reviewing older entries");
        UpdateBench(app,888,222,99,157,22,64,51,202,412,55);
        app.FitWorkArea(new Size(390,378));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var input=(TextBox)w.FindName("DelayMax");
        Check(w.ActualWidth==390 && w.ActualHeight==378 && input.ActualHeight==24);
        Check(((FrameworkElement)w.Content).LayoutTransform.Value.IsIdentity);
        CheckHit(w,input);
        CheckHit(w,(Button)grid.Children[4]);
        Check(AutomationProperties.GetName((Button)grid.Children[0]).Contains("戈拉斯克"));
        Capture(w,"compact");
        Capture(w,"compact-2x",2);
        var scroll=(ScrollViewer)w.FindName("BenchScroll");
        var bar=(ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar",scroll);
        Check(bar.IsVisible && bar.Track!=null && bar.Track.Thumb.ActualHeight>0);
        ScrollBar.PageDownCommand.Execute(null,bar);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        CheckHit(w,(Button)grid.Children[9]);
        app.FitWorkArea(new Size(350,396));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(w.ActualWidth<=350 && w.ActualHeight<=396);
        CheckHit(w,input);
        Capture(w,"narrow");
        app.FitWorkArea(new Size(1024,768));
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(w.ActualWidth==466 && w.ActualHeight==528 && scroll.ScrollableHeight==0);
        Console.WriteLine("PASS compact mode keeps full-size inputs and both bench rows accessible");
    }

    sealed class Preview : Demo
    {
        public bool RejectReturn;
        public override Task PlayAgain()
        {
            if (RejectReturn) throw new ClientError(409);
            return base.PlayAgain();
        }
    }

    static async Task TestMatchStatus(App app, Preview demo)
    {
        var w=app.window;
        var engine=app.engine;
        var reason=(TextBlock)w.FindName("Reason");
        var accept=(CheckBox)w.FindName("AutoAccept");
        var autoReturn=(CheckBox)w.FindName("AutoReturn");
        Action<string> flow = phase => {
            demo.Session.phase=phase;
            engine.HandleEvent(new ClientEvent { Kind=EventKind.Flow, Flow=demo.Session });
        };
        accept.IsChecked=false;
        flow("ReadyCheck");
        Check(reason.Text.Contains("请在客户端"));
        var acceptGate=new TaskCompletionSource<bool>();
        engine.DelayAsync=(ms,ct)=>acceptGate.Task;
        accept.IsChecked=true;
        Check(engine.Accepting && reason.Text.Contains("正在自动确认"));
        Capture(w,"accepting");
        acceptGate.SetResult(true);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(engine.Accepted && reason.Text.Contains("已自动接受"));
        Console.WriteLine("PASS enabling during ReadyCheck starts acceptance without another event");
        flow("InProgress");
        autoReturn.IsChecked=true;
        flow("WaitingForStats");
        Check(reason.Text=="等待战绩结算");
        long now=100;
        engine.NowMs=()=>now;
        var returnGate=new TaskCompletionSource<bool>();
        engine.DelayAsync=(ms,ct)=>returnGate.Task;
        flow("PreEndOfGame");
        Check(reason.Text.Contains("3 秒"));
        now+=1000;
        app.UpdateTimers(true);
        Check(reason.Text.Contains("2 秒"));
        flow("EndOfGame");
        Check(reason.Text.Contains("2 秒"));
        Capture(w,"returning");
        autoReturn.IsChecked=false;
        returnGate.SetResult(true);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check(reason.Text=="战绩结算" && demo.Session.phase=="EndOfGame");
        engine.DelayAsync=(ms,ct)=>Task.FromResult(0);
        autoReturn.IsChecked=true;
        Check(reason.Text=="已请求返回房间" && demo.Session.phase=="Lobby");
        await engine.Poll();
        Check(engine.ReturnState==ReturnStatus.Idle && ((TextBlock)w.FindName("Current")).Text=="游戏大厅");
        Check(reason.Text=="已在房间");
        demo.RejectReturn=true;
        flow("InProgress");
        flow("PreEndOfGame");
        Check(reason.Text.Contains("等待战绩页") && ((TextBlock)w.FindName("Hint")).Text.Contains("取消重试"));
        flow("EndOfGame");
        Check(reason.Text=="自动返回房间失败" && ((TextBlock)w.FindName("Hint")).Text.Contains("手动返回"));
        Capture(w,"return-failed");
        Console.WriteLine("PASS countdown, cancellation, return request, lobby and recovery states");
    }
    [STAThread]
    static int Main()
    {
        var application=new Application();
        var demo=new Preview();
        var app=new App(true,demo);
        var w=app.window;
        w.ShowActivated=false;
        w.ShowInTaskbar=false;
        w.Left=-9000;
        w.Top=-9000;
        int result=1;
        w.Loaded += async delegate {
            try
            {
                await app.engine.Poll();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Capture(w,"demo");
                var grid=(UniformGrid)w.FindName("Bench");
                Check(grid.Children.Count==10 && app.engine.Current==103);

                // Five allies have picked, but LCU is still in BAN_PICK. Finish via HTTP snapshot.
                var tip=(TextBlock)w.FindName("Tip");
                app.engine.HandleEvent(new ClientEvent { Kind=EventKind.Select, Deleted=true });
                var initial=await new Demo().Select();
                initial.timer.phase="BAN_PICK";
                app.engine.HandleEvent(new ClientEvent { Kind=EventKind.Select, Select=initial });
                Check(tip.Text.Contains("可点击预约"));
                var hero=(Button)grid.Children[0];
                hero.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(app.engine.Reserved==81 && app.engine.Current==103 && tip.Text.Contains("等待初选阶段结束"));
                initial.timer=null;
                app.engine.HandleEvent(new ClientEvent { Kind=EventKind.Select, Select=initial });
                Check(app.engine.WaitingForInitialPicks && app.engine.Reserved==81);
                Capture(w,"initial-pending");
                var firstWait = System.Diagnostics.Stopwatch.StartNew();
                await app.engine.Poll();
                Check(!tip.Text.Contains("等待初选阶段结束") && app.engine.Reserved==81);
                Capture(w,"initial-cooling");
                while (app.engine.Current==103 && firstWait.ElapsedMilliseconds<5500) await Task.Delay(10);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(app.engine.Current==81 && firstWait.ElapsedMilliseconds>=3100);
                Console.WriteLine("PASS initial cooldown from FINALIZATION plus click delay " + firstWait.ElapsedMilliseconds + "ms");
                Capture(w,"swapped");

                var delayBox=(CheckBox)w.FindName("DelaySwap");
                var delayRange=(StackPanel)w.FindName("DelayRange");
                var delayMin=(TextBox)w.FindName("DelayMin");
                var delayMax=(TextBox)w.FindName("DelayMax");
                Check(delayBox!=null && delayBox.IsChecked==true);
                CheckHit(w, delayBox);
                Check(delayRange!=null && delayRange.IsEnabled && delayMin.Text=="120" && delayMax.Text=="200");
                Check(tip.Text.Contains("已就绪立即换") && tip.Text.Contains("+120~200ms"));
                // Layout check: window size preserved and DelayRange fits inside window bounds without clipping
                w.UpdateLayout();
                var rangePos = delayRange.TranslatePoint(new Point(0,0), w);
                Check((int)w.ActualWidth==466 && (int)w.ActualHeight==528 &&
                    rangePos.X > 0 && rangePos.X + delayRange.ActualWidth <= w.ActualWidth - 10);

                // Disabling DelaySwap disables DelayRange inputs
                ((IToggleProvider)new CheckBoxAutomationPeer(delayBox)).Toggle();
                Check(delayBox.IsChecked==false && !delayRange.IsEnabled && !delayMin.IsEnabled && !delayMax.IsEnabled &&
                    tip.Text.Contains("立即模式"));
                ((IToggleProvider)new CheckBoxAutomationPeer(delayBox)).Toggle();
                Check(delayBox.IsChecked==true && delayRange.IsEnabled && tip.Text.Contains("点击预约"));

                // Editing DelayMin/DelayMax normalizes, updates Tip, and persists to settings.json
                var tempSettings=Path.Combine(Path.GetFullPath("output"),"settings-"+Guid.NewGuid().ToString("N")+".json");
                app.SettingsFile=tempSettings;
                try
                {
                    var autoAccept=(CheckBox)w.FindName("AutoAccept");
                    CheckHit(w, autoAccept);
                    Check(autoAccept.IsChecked==true && w.FindName("Mayhem")==null && w.FindName("Aram")==null);
                    var acceptToggle=(IToggleProvider)new CheckBoxAutomationPeer(autoAccept);
                    acceptToggle.Toggle();
                    Check(!app.options.AutoAccept && !Options.Read(tempSettings).AutoAccept);
                    var autoReturn=(CheckBox)w.FindName("AutoReturn");
                    CheckHit(w, autoReturn);
                    Check(autoReturn.IsChecked==false);
                    var toggle=(IToggleProvider)new CheckBoxAutomationPeer(autoReturn);
                    toggle.Toggle();
                    Check(app.options.AutoReturn && Options.Read(tempSettings).AutoReturn && !app.options.AutoAccept);
                    acceptToggle.Toggle();
                    Check(app.options.AutoAccept && Options.Read(tempSettings).AutoAccept && app.options.AutoReturn);
                    toggle.Toggle();
                    Check(!app.options.AutoReturn && !Options.Read(tempSettings).AutoReturn);
                    Console.WriteLine("PASS independent auto-accept and auto-return switches and persistence");

                    delayMin.Text="350";
                    MoveFocus(delayMin,delayMax);
                    Check(delayMin.Text=="350" && delayMax.Text=="200");
                    delayMax.Text="500";
                    MoveFocus(delayMax,delayBox);
                    Check(Options.Read(tempSettings).DelayMinMs==350 && Options.Read(tempSettings).DelayMaxMs==500);
                    Capture(w,"range-saved");
                    Console.WriteLine("PASS editing minimum then maximum saves 350-500 together");
                    delayMax.Text="150";
                    MoveFocus(delayMax,delayBox);
                    Check(delayMin.Text=="150" && delayMax.Text=="350" &&
                        app.options.DelayMinMs==150 && app.options.DelayMaxMs==350 &&
                        tip.Text.Contains("+150~350ms"));
                    var persisted=Options.Read(tempSettings);
                    Check(persisted.DelayMinMs==150 && persisted.DelayMaxMs==350);

                    delayMin.Text="180";
                    delayMax.Text="180";
                    MoveFocus(delayMax,delayBox);
                    Check(tip.Text.Contains("+180ms") && Options.Read(tempSettings).DelayMinMs==180);
                }
                finally
                {
                    app.SettingsFile=null;
                    if (File.Exists(tempSettings)) File.Delete(tempSettings);
                }

                // New hero 55 arrives on bench -> enters 3000ms cooldown -> clicking reserves & highlights in UI
                long fakeNow=5000;
                app.engine.NowMs=() => fakeNow;
                var reserveGate=new TaskCompletionSource<bool>();
                app.engine.DelayAsync=async (ms,ct) => {
                    using (ct.Register(() => reserveGate.TrySetCanceled()))
                        await reserveGate.Task;
                };
                UpdateBench(app,103,222,99,157,22,64,51,202,45,55);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(app.engine.CooldownRemainingMs(55)==3000);
                var newHeroBtn=(Button)grid.Children[9];
                CheckHit(w, newHeroBtn);
                Check(AutomationProperties.GetName(newHeroBtn).Contains("预约换为") &&
                    AutomationProperties.GetName(newHeroBtn).Contains("3 秒"));
                Check(AutomationProperties.GetName((Button)grid.Children[0]).Contains("立即换为"));
                Capture(w,"mixed-cooldown");
                // A different slot can change between mouse-down and mouse-up.
                UpdateBench(app,103,222,99,157,22,64,51,202,412,55);
                CheckHit(w, newHeroBtn);
                if (grid.Children[9] != newHeroBtn || !newHeroBtn.IsLoaded)
                    throw new Exception("Refreshing a different slot detached the pressed hero");
                newHeroBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(app.engine.Reserved==55 && tip.Text.Contains("已预约换为") &&
                    newHeroBtn.ToolTip.ToString().Contains("已预约"));
                Capture(w,"reserved");
                // Clicking reserved hero again cancels reservation
                newHeroBtn.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(app.engine.Reserved==0 && tip.Text.Contains("点击预约"));
                fakeNow+=1000;
                app.UpdateTimers(true);
                Check(AutomationProperties.GetName(newHeroBtn).Contains("2 秒"));
                fakeNow-=1000;
                app.UpdateTimers(true);

                // Use the actual WPF dispatcher and delay timer through to confirmation.
                // 412 is also available in the demo client's backing roster.
                app.engine.DelayAsync = Task.Delay;
                var target=(Button)grid.Children[8];
                CheckHit(w, target);
                var elapsed = System.Diagnostics.Stopwatch.StartNew();
                app.engine.NowMs=() => fakeNow + elapsed.ElapsedMilliseconds;
                ((IInvokeProvider)new ButtonAutomationPeer(target)).Invoke();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                Check(app.engine.Reserved==412 && app.engine.Current==81);
                UpdateBench(app,103,222,99,157,22,64,51,202,412);
                Check(grid.Children[8]==target && app.engine.Reserved==412);
                while (app.engine.Current==81 && elapsed.ElapsedMilliseconds<5500) await Task.Delay(25);
                Check(app.engine.Current==412 && app.engine.Reserved==0 && app.engine.Pending==0);
                Check(elapsed.ElapsedMilliseconds >= 3150);
                Console.WriteLine("PASS WPF reservation survived roster updates and completed in " +
                    elapsed.ElapsedMilliseconds + "ms");
                fakeNow += 1000;
                var readyHero=grid.Children.OfType<Button>().Single(button => (int)button.Tag==81);
                readyHero.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(app.engine.Current==81 && app.engine.Reserved==0 && app.engine.Pending==0);
                Console.WriteLine("PASS WPF ready hero click bypasses configured reservation delay");

                var pin=(ToggleButton)w.FindName("Pin");
                var pinToggle=(IToggleProvider)new ToggleButtonAutomationPeer(pin);
                pinToggle.Toggle();
                Check(w.Topmost && pinToggle.ToggleState==ToggleState.On);
                Check(((RotateTransform)w.FindName("PinAngle")).Angle==0);
                Capture(w,"after");
                pinToggle.Toggle();
                Check(!w.Topmost && pinToggle.ToggleState==ToggleState.Off);
                Console.WriteLine("PASS pin exposes TogglePattern and changes angle");
                await TestCompactWindow(app,grid);
                await TestUpdates(app,grid);
                await TestMatchStatus(app,demo);
                app.engine.Error=-3;
                app.engine.Bench=new int[0];
                app.engine.Current=0;
                app.engine.Changed();
                ((TextBlock)w.FindName("Connection")).Text="未连接";
                Capture(w,"offline");
                Check(grid.Children.Count==0 && ((TextBlock)w.FindName("Current")).Text=="等待连接");
                Console.WriteLine("PASS WPF window, DelaySwap switch, reservation UI, bench, swap, switches, pin, disconnected state");
                result=0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); }
            finally { w.Close(); }
        };
        application.Run(w);
        return result;
    }
}
