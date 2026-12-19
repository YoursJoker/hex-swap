using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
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

    static void Capture(Window w, string name)
    {
        w.UpdateLayout();
        var panel = (FrameworkElement)w.Content;
        var image = new RenderTargetBitmap((int)panel.ActualWidth,(int)panel.ActualHeight,96,96,PixelFormats.Pbgra32);
        image.Render(panel);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using (var f=File.Create("output/" + name + ".png")) encoder.Save(f);
        Console.WriteLine("Captured " + name);
    }
    static void Check(bool ok) { if (!ok) throw new Exception("Window check failed"); }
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
    [STAThread]
    static int Main()
    {
        var application=new Application();
        var app=new App(true);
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
                Check(delayBox.IsChecked==true && delayRange.IsEnabled && tip.Text.Contains("延迟模式"));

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
                    delayMax.Text="150";
                    delayMax.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
                    Check(delayMin.Text=="150" && delayMax.Text=="350" &&
                        app.options.DelayMinMs==150 && app.options.DelayMaxMs==350 &&
                        tip.Text.Contains("+150~350ms"));
                    var persisted=Options.Read(tempSettings);
                    Check(persisted.DelayMinMs==150 && persisted.DelayMaxMs==350);

                    delayMin.Text="180";
                    delayMax.Text="180";
                    delayMax.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent));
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
                Check(app.engine.Reserved==0 && tip.Text.Contains("延迟模式"));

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

                var pin=(Button)w.FindName("Pin");
                pin.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(w.Topmost);
                Capture(w,"after");
                await TestUpdates(app,grid);
                app.engine.Error=-3;
                app.engine.Bench=new int[0];
                app.engine.Current=0;
                app.engine.Changed();
                ((TextBlock)w.FindName("Connection")).Text="未连接";
                Capture(w,"offline");
                Check(grid.Children.Count==0);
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
