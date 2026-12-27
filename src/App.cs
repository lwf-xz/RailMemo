// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Controls;

[assembly: AssemblyTitle("星穹便笺")]
[assembly: AssemblyProduct("RailMemo")]
[assembly: AssemblyVersion("1.0.2.0")]
[assembly: AssemblyFileVersion("1.0.2.0")]
[assembly: AssemblyInformationalVersion("1.0.2")]

enum PriorBattle { None, Unconfirmed, Settled, PendingDaily, PendingPass }
// Do not preselect another stamina spend after an interrupted submission.
// Read only this assistant's own current-day logs. The switch is visible and reversible.
static class DailyResume {
    internal static PriorBattle DailyOnly(string directory,DateTime now){
        var prior=Find(directory,now);
        return prior==PriorBattle.PendingPass?PriorBattle.PendingDaily:prior;
    }
    internal static PriorBattle Find(string directory,DateTime now){
        if(!Directory.Exists(directory))return PriorBattle.None;
        var start=now.AddHours(-4).Date.AddHours(4);
        foreach(string path in Directory.EnumerateFiles(directory,"*.log").OrderByDescending(x=>x,StringComparer.Ordinal)){
            DateTime stamp;
            if(!DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path),"yyyyMMdd-HHmmss-fff",
                System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out stamp)
                || stamp<start || stamp>now)continue;
            var lines=File.ReadAllLines(path,Encoding.UTF8);
            if(lines.Length==0 || !lines[0].Contains("  日常  "))continue;
            if(lines.Any(x=>x.Contains("实训待补领") || x.Contains("实训礼盒尝试 3 次仍未生效")))return PriorBattle.PendingDaily;
            if(!lines[0].Contains("勋礼关闭") && lines[0].Contains("仅每日实训") && lines.Any(x=>x.Contains("实训 500/500，领取任务卡 ") &&
                x.EndsWith("本轮仅检查每日实训")) && lines.Any(x=>x.EndsWith("游戏已退出。") || x.EndsWith("已按设置保留游戏。")))
                return PriorBattle.PendingPass;
            if(lines.Any(x=>x.EndsWith("已按设置保留游戏。") || x.EndsWith("游戏已退出。") || x.EndsWith("已确认原游戏进程退出")))return PriorBattle.None;
            if(lines.Any(x=>x.EndsWith("本轮仅检查每日实训")))return PriorBattle.PendingDaily;
            if(lines.Any(x=>x.Contains("实训 500/500，领取任务卡 ") && x.EndsWith("继续检查勋礼") ||
                            x.EndsWith("当日实训 500/500 已领完，直接继续无名勋礼")))return PriorBattle.PendingPass;
            if(lines.Any(x=>(x.Contains("挑战成功，剩余 ") && x.EndsWith("点。退出关卡")) ||
                            x.EndsWith("挑战成功，余额未读清。仅退出关卡，不再挑战") ||
                            x.Contains("已离开结算页，当前")))return PriorBattle.Settled;
            if(lines.Any(x=>x.Contains("已经尝试提交挑战") || x.EndsWith("已发送开始挑战点击")))
                return PriorBattle.Unconfirmed;
        }
        return PriorBattle.None;
    }
}

sealed class RailApp {
    readonly Grid view;
    readonly ComboBox power;
    readonly TargetPicker picker;
    readonly Button start,check;
    readonly TextBlock detail;
    readonly string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"RailDailyLocal");
    Window window;
    CancellationTokenSource stop;
    bool available,changing,firstRun;
    PriorBattle previous;
    bool recovery {get{return previous!=PriorBattle.None;}}
    public FrameworkElement View {get{return view;}}
    string Preferences {get{return Path.Combine(data,"选择.txt");}}
    T UI<T>(string name) where T:FrameworkElement{return (T)view.FindName(name);}
    static Brush BrushOf(string value){return (Brush)new BrushConverter().ConvertFromString(value);}
    public RailApp(bool preview=false){
        using(Stream stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("DailyView")){
            view=(Grid)XamlReader.Load(stream);
        }
        power=UI<ComboBox>("Power");
        detail=UI<TextBlock>("Detail");start=UI<Button>("Start");check=UI<Button>("Check");
        var target=Target.All[0];int budget=-1;
        firstRun=!preview && !File.Exists(Preferences);
        if(!preview && !firstRun){
            try{
                var lines=File.ReadAllLines(Preferences,Encoding.UTF8);
                var p=new Plan(Target.Get(lines[0]),int.Parse(lines[1]));
                target=p.T;budget=p.Budget;
            }catch(Exception){budget=0;detail.Text="无法读取上次的副本设置，已改为只领奖。";}
        }
        if(!preview){
            try{previous=DailyResume.Find(data,DateTime.Now);}
            catch(IOException){budget=0;}
            catch(UnauthorizedAccessException){budget=0;}
            if(recovery)budget=0;
        }
        var pass=UI<CheckBox>("IncludePass");
        string passSetting=Path.Combine(data,"领取无名勋礼.txt");
        if(!preview){
            try{if(File.Exists(passSetting))pass.IsChecked=File.ReadAllText(passSetting).Trim()=="1";}
            catch(Exception){pass.IsChecked=false;detail.Text="无法读取勋礼设置，本次跳过勋礼。";}
        }
        pass.Click+=(s,e)=>{
            Rule();
            if(preview)return;
            try{
                Directory.CreateDirectory(data);
                File.WriteAllText(passSetting,pass.IsChecked==true?"1":"0");
            }catch(Exception){detail.Text="勋礼选项本次已生效，但未保存。下次启动时请检查。";}
        };
        var exit=UI<CheckBox>("ExitAfter");
        string setting=Path.Combine(data,"领奖后退出.txt");
        if(!preview){
            try{if(File.Exists(setting))exit.IsChecked=File.ReadAllText(setting).Trim()=="1";}
            catch(Exception){exit.IsChecked=false;detail.Text="无法读取退出设置，本次默认保留游戏。";}
        }
        Action refresh=()=>UI<TextBlock>("LastStep").Text=exit.IsChecked==true?"退出游戏":"保留游戏";
        refresh();
        exit.Click+=(s,e)=>{
            refresh();
            if(preview)return;
            try{
                Directory.CreateDirectory(data);
                File.WriteAllText(setting,exit.IsChecked==true?"1":"0");
            }catch(Exception){detail.Text="本次选择已生效，但无法保存。下次启动时请确认退出设置。";}
        };
        picker=new TargetPicker(view,t=>{
            var old=(Plan)power.SelectedItem;
            int next=t.Kind.Fit(old.Budget);
            FillMode(t,next);
            if(next!=old.Budget && available && ((Plan)power.SelectedItem).CanRun){
                string message=next==0?"原上限不足一次挑战，已切换到只领奖。":"原上限 "+old.Budget+" 点，已按新副本调整为 "+next+" 点。";
                Update("请确认用量",message+(recovery && next>0?" 再次挑战会消耗开拓力。":""),-1,"#A45620");
            }
        });
        FillMode(target,budget);
        power.SelectionChanged+=(s,e)=>{if(!changing)Rule();};
        start.Click+=(s,e)=>{if(stop!=null)stop.Cancel();else Begin(false);};
        check.Click+=(s,e)=>Begin(true);
        UI<Button>("Records").Click+=(s,e)=>LogView();
        UI<Button>("GamePath").Click+=(s,e)=>ChooseGame(preview);
        RefreshGame();
    }
    void ChooseGame(bool preview){
        if(stop!=null)return;
        var picker=new Microsoft.Win32.OpenFileDialog{
            Title="选择国服客户端 StarRail.exe",Filter="国服客户端|StarRail.exe",
            CheckFileExists=true,Multiselect=false
        };
        if(File.Exists(Game.Selected))picker.InitialDirectory=Path.GetDirectoryName(Game.Selected);
        if(picker.ShowDialog(window)!=true)return;
        try{
            string path=GameLocation.Verify(picker.FileName);
            if(!preview)GameLocation.Save(path);
            Game.Selected=path;
            RefreshGame();
        }catch(Exception ex){
            MessageBox.Show(window,ex.GetBaseException().Message,"未更换游戏路径");
        }
    }
    void RefreshGame(){
        available=false;
        UI<Button>("GamePath").ToolTip=String.IsNullOrEmpty(Game.Selected)?"选择 StarRail.exe":Game.Selected;
        try{
            UI<TextBlock>("SystemInfo").Text=Driver.Preflight();
            available=true;
        }catch(Exception e){
            UI<TextBlock>("SystemInfo").Text="请先检查本机环境";
            Update("暂时无法运行",e.GetBaseException().Message,-1,"#AD552D");
            check.IsEnabled=start.IsEnabled=false;
        }
        Progress(-1);
        if(available)Rule();
    }
    void FillMode(Target t,int budget){
        changing=true;
        var options=new[]{-1}.Concat(Enumerable.Range(1,t.Max).Select(n=>n*t.Unit)).Concat(new[]{0}).Select(v=>new Plan(t,v)).ToArray();
        power.ItemsSource=options;power.SelectedItem=options.First(v=>v.Budget==budget);
        changing=false;
        picker.ShowSelection(t);
        Rule();
    }
    void Rule(){
        var plan=(Plan)power.SelectedItem;
        if(plan==null)return;
        bool pass=UI<CheckBox>("IncludePass").IsChecked==true;
        UI<TextBlock>("PassStep").Text=pass?"无名勋礼":"跳过勋礼";
        if(stop==null){
            start.IsEnabled=check.IsEnabled=available && plan.CanRun;
            start.Content=plan.Budget==0?"开始领奖":plan.CanRun?"开始日常":"暂未适配";
        }
        UI<TextBlock>("Rule").Text=plan.Budget==0 && !pass?"跳过副本和无名勋礼，只领取每日实训奖励。":
            plan.Budget==0?"跳过副本，先领每日实训奖励，再领无名勋礼经验和等级奖励。":
            plan.T.Kind==FarmKind.Weekly?"所有周本共用奖励次数，请以游戏内剩余次数为准。":
            plan.T.Kind==FarmKind.Planar?"按开拓力计算，每次也可使用 1 个沉浸器。此处不折算沉浸器。":
            plan.Budget==-1?"按余额计算挑战次数，最多用 "+plan.Limit+" 点。不动用储备、燃料和星琼。":
            "余额不足就少刷，低于 "+plan.T.Unit+" 点只领奖。不补充开拓力。";
        if(available && stop==null){
            if(!plan.CanRun){
                Update("仅预览 · "+plan.T.Category,"已列出材料和用量，自动挑战待适配。选择「只领奖」仍可领取日常奖励。",-1,"#A45620");
                return;
            }
            string title=previous==PriorBattle.PendingPass?"勋礼待检查":previous==PriorBattle.PendingDaily?"实训待补领":previous==PriorBattle.Settled?"上次战斗已结算":"上次结算未确认";
            if(previous==PriorBattle.PendingPass && !pass && plan.Budget==0)
                Update("实训已完成","已关闭无名勋礼。本次只复核实训，不消耗开拓力。",-1,"#108474");
            else if(previous==PriorBattle.PendingPass && plan.Budget==0)
                Update("无名勋礼待检查","已选只领奖。当天实训已领完，直接检查勋礼经验和等级奖励。",-1,"#108474");
            else if(previous==PriorBattle.PendingDaily && plan.Budget==0)
                Update(title,"已选只领奖。开始后会重新检查实训和已有委托，不消耗开拓力。",-1,"#B25125");
            else if(recovery && plan.Budget==0)Update(title,previous==PriorBattle.Settled?
                "已选只领奖。可从成功结算页、对应副本设置或主界面继续。":
                "已选只领奖。战斗结束后可从成功结算页直接开始，不再刷本。",-1,"#108474");
            else if(recovery)Update(title,"当前设置将再次消耗开拓力。若只需继续收尾，请选只领奖。",-1,"#B25125");
            else if(plan.Budget==0)Update("只领奖","本次跳过副本，不会消耗开拓力。按 F12 停止。",-1,"#108474");
            else if(firstRun)Update("首次使用","建议先选「只领奖」并点「不耗体力检查」。请核对是否勾选领奖后退出。",-1,"#108474");
            else Update("准备就绪","使用当前队伍。登录加载时请保持游戏在前台，按 F12 停止。",-1,"#108474");
        }
    }
    void Progress(int step){

        int i=0;
        foreach(TextBlock text in UI<System.Windows.Controls.Primitives.UniformGrid>("Route").Children){
            text.Foreground=BrushOf(step<0?"#38536B":i==step?"#087A6C":i<step?"#32635D":"#8393A1");
            text.FontWeight=step==i?FontWeights.Bold:FontWeights.Normal;
            i++;
        }
    }
    void Update(string title,string text,int step,string color){
        UI<TextBlock>("Status").Text=title;UI<System.Windows.Shapes.Ellipse>("Dot").Fill=BrushOf(color);
        detail.Text=text;detail.ToolTip=text;Progress(step);
    }
    void Busy(bool value){
        UI<CheckBox>("IncludePass").IsEnabled=UI<CheckBox>("ExitAfter").IsEnabled=UI<System.Windows.Controls.Primitives.UniformGrid>("Kinds").IsEnabled=
            UI<Button>("Dungeon").IsEnabled=power.IsEnabled=UI<Button>("GamePath").IsEnabled=UI<Button>("Records").IsEnabled=!value;
        var choice=(Plan)power.SelectedItem;
        check.IsEnabled=!value && available && choice.CanRun;
        start.IsEnabled=value || check.IsEnabled;
        start.Content=value?"停止操作     F12":choice.Budget==0?"开始领奖":"开始日常";
        start.Background=BrushOf(value?"#A64B39":"#087A6C");
    }
    async void Begin(bool inspect){
        if(!available || stop!=null)return;
        Plan original=(Plan)power.SelectedItem;
        if(original==null || !original.CanRun)return;
        Plan task=original.ForRun(inspect,UI<CheckBox>("ExitAfter").IsChecked==true,UI<CheckBox>("IncludePass").IsChecked==true);
        string running=inspect?"正在检查":"正在运行";
        int currentStep=0;
        stop=new CancellationTokenSource();
        Busy(true);
        try{
            Directory.CreateDirectory(data);
            if(!recovery || task.Budget!=0)
                File.WriteAllLines(Preferences,new[]{task.T.Key,task.Budget.ToString()},Encoding.UTF8);
            firstRun=false;
            string log=Path.Combine(data,DateTime.Now.ToString("yyyyMMdd-HHmmss-fff")+".log");
            Update(running,"准备切换到崩铁。按 F12 停止。",0,"#108474");
            var cancel=stop.Token;
            Action<int,string> progress=(i,s)=>view.Dispatcher.Invoke(new Action(()=>{
                currentStep=i;Update(running,s,i,"#108474");
            }));
            // Stay in the foreground until the game can receive focus.
            string result=await Task.Run(()=>{
                using(var driver=new Driver(task,progress,cancel,log))return driver.Run(previous==PriorBattle.PendingPass);
            });
            bool partial=!inspect && result.Contains("实训待补领");
            if(!inspect)previous=partial?PriorBattle.PendingDaily:PriorBattle.None;
            if(partial)FillMode(task.T,0);
            Update(inspect?"检查完成":partial?"实训待补领":"本次结束",result,inspect?-1:6,partial?"#B25125":"#108474");
        }catch(Exception e){
            bool cancelled=e.GetBaseException() is OperationCanceledException;
            if(!inspect){
                try{previous=DailyResume.Find(data,DateTime.Now);}
                catch(IOException){previous=PriorBattle.Unconfirmed;}
                catch(UnauthorizedAccessException){previous=PriorBattle.Unconfirmed;}
                if(recovery)FillMode(task.T,0);
            }
            string[] stages={"登录","副本设置","挑战","实训","勋礼","退出游戏"};
            string problem=currentStep>=0 && currentStep<stages.Length?stages[currentStep]+"未完成":"运行中断";
            Update(cancelled?"已停止":problem,e.GetBaseException().Message+(!inspect && recovery?" 已切到只领奖。":""),-1,"#B25125");
        }finally{
            Busy(false);
            stop.Dispose();stop=null;
            if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;
            if(UI<TextBlock>("Status").Text!="已停止")window.Activate();
        }
    }
    void LogView(){
        try{
            var files=Directory.Exists(data)?Directory.GetFiles(data,"*.log").OrderByDescending(f=>f).Take(15).ToArray():new string[0];
            var s=new StringBuilder();
            foreach(string f in files){
                s.AppendLine(Path.GetFileNameWithoutExtension(f)).AppendLine(File.ReadAllText(f,Encoding.UTF8)).AppendLine();
            }
            if(files.Length==0)s.Append("还没有运行记录。");
            var field=new TextBox{Text=s.ToString(),FontSize=14,Padding=new Thickness(16),IsReadOnly=true,
                TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,BorderThickness=new Thickness(0)};
            var w=new Window{Owner=window,Title="最近 15 次运行记录",Width=620,Height=590,Content=field,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            w.ShowDialog();
        }catch(Exception e){MessageBox.Show(e.Message,"读取记录失败");}
    }
    internal static void FitView(FrameworkElement root,Size workArea){
        // WPF work area and the fixed design size are both in device-independent units.
        double scale=Math.Min(1,Math.Min((workArea.Width-32)/root.Width,(workArea.Height-56)/root.Height));
        if(scale>0 && scale<1)root.LayoutTransform=new ScaleTransform(scale,scale);
    }
    public void Show(Application app){
        FitView(view,SystemParameters.WorkArea.Size);
        window=new Window{Title="星穹便笺  v1.0.2",Content=view,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.CanMinimize,Background=BrushOf("#F2F5F7")};
        window.Closing+=(s,e)=>{if(stop!=null){stop.Cancel();e.Cancel=true;}};
        app.Run(window);
    }
    [STAThread] public static int Main(){
        bool first;
        using(var single=new Mutex(true,@"Local\RailDailyLocal_2412",out first)){
            if(!first){MessageBox.Show("星穹便笺已经打开。若刚更新，请先关闭旧版助手，再打开新版。游戏不用关。","星穹便笺 v1.0.2");return 1;}
            try{
                var application=new Application();
                new RailApp().Show(application);
                return 0;
            }catch(Exception e){
                MessageBox.Show(e.GetBaseException().Message,"星穹便笺启动失败");return 1;
            }
        }
    }
}
