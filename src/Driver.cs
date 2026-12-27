// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading;
using System.Diagnostics;

// This is the only layer with real keyboard, mouse, window capture or game process operations.
sealed class Driver : ILink,IDisposable {
    readonly Game game=new Game();
    readonly Plan plan;
    readonly Action<int,string> status;
    readonly CancellationToken stop;
    readonly Stopwatch elapsed=Stopwatch.StartNew();
    readonly StreamWriter log;
    readonly Timer watch;
    readonly LoginFocus focus=new LoginFocus();
    volatile bool abort;

    IntPtr window;
    int processId;
    DateTime processStart;
    Rectangle box;
    State stable;
    Phase phase;
    bool didStart,didExit,settled,sawSupply;
    int loginClicks;
    Command? lastAction;
    State beforeAction;
    int level;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle,out int pid);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr win);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr win,int mode);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr win);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
    // INPUT on Windows x64 has a union at byte 8. KEYBDINPUT.dwFlags is
    // at byte 12 of INPUT. Byte 16 is the keyboard timestamp / mouse wheel.
    [StructLayout(LayoutKind.Sequential)] internal struct KeyData {
        public ushort vk,scan;
        public uint flags,time;
        public UIntPtr extra;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)] internal struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public int x;
        [FieldOffset(12)] public int y;
        [FieldOffset(16)] public int wheel;
        [FieldOffset(20)] public uint flags;
        [FieldOffset(8)] public KeyData keyboard;
        public static Input Key(ushort vk,ushort scan,bool up){
            const uint KeyUp=2,ScanCode=8;
            return new Input{type=1,keyboard=new KeyData{
                vk=scan==0?vk:(ushort)0,scan=scan,
                flags=(scan==0?0u:ScanCode)|(up?KeyUp:0u)}};
        }
    }
    static readonly int InputSize=Marshal.SizeOf(typeof(Input));
    public Driver(Plan p,Action<int,string> update,CancellationToken cancel,string logPath){
        plan=p;status=update;stop=cancel;
        log=new StreamWriter(new FileStream(logPath,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(true));
        log.AutoFlush=true;
        watch=new Timer(_=>{
            if(Down(123))abort=true;
            lock(focus){
                focus.Observe(GetForegroundWindow(),elapsed.ElapsedMilliseconds);

            }
        },null,0,20);
    }
    public void Dispose(){watch.Dispose();log.Dispose();}
    void Write(string msg){log.WriteLine(DateTime.Now.ToString("HH:mm:ss")+"  "+msg);}
    public void Report(int step,string message){level=step;Write(message);status(step,message);}
    static bool Down(int key){return GetAsyncKeyState(key)<0;}
    static void Check(bool ok,string msg){if(!ok)throw new InvalidOperationException(msg);}
    void Cancel(){
        if(stop.IsCancellationRequested || abort || Down(123))throw new OperationCanceledException("已中止后续输入，游戏保持现场。");
        if(focus.Lost)throw new OperationCanceledException("游戏离开前台，已停止后续输入。");
        Check(elapsed.Elapsed.TotalMinutes<=28,"总时间超过 28 分钟，停止。");
    }
    void Guard(){
        Cancel();
        Check(!focus.Loading,"登录加载期间禁止操作。");
        int pid;
        Check(GetWindowThreadProcessId(window,out pid)!=0 && pid==processId && Desktop.Bounds(game,window)==box,
              "游戏进程、前台或窗口尺寸变化。");

    }
    void Pause(int ms,bool locked=true){
        var watch=Stopwatch.StartNew();
        do {if(locked)Guard();else Cancel();Thread.Sleep(Math.Min(40,ms));}while(watch.ElapsedMilliseconds<ms);
    }
    public static string Preflight(){
        var g=new Game();
        Check(Environment.Is64BitProcess,"只支持 Windows x64。");
        GameLocation.Verify(g.exe);
        var version=g.InstalledVersion();
        Check(version.Length>0,"未能读取游戏版本，请检查游戏目录的 config.ini。");
        Check(version==Game.Supported,"检测到国服 "+version+"，本版助手支持 "+Game.Supported+"，请更新助手。");
        Check(Vision.Available,"Windows 缺少简体中文 OCR。请安装简体中文的文字识别功能，重启助手后再试。");
        return "国服 "+Game.Supported+"   ·   中文识别可用";
    }
    void Launch(){
        Desktop.Init();
        Report(0,Preflight());
        Cancel();
        int sid=Process.GetCurrentProcess().SessionId;
        var clients=Process.GetProcessesByName("StarRail").Where(q=>q.SessionId==sid).ToArray();
        Check(clients.Length<=1,"存在多个崩铁窗口，请只保留一个。");
        bool fresh=clients.Length==0;
        Report(0,fresh?"正在启动崩铁":"正在切换到已打开的崩铁");
        using(Process client=fresh?Process.Start(new ProcessStartInfo(game.exe){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(game.exe)
        }):clients[0]){
            Check(client!=null,"启动游戏失败。");
            processId=client.Id;
            var timer=Stopwatch.StartNew();
            bool tried=false;
            string reason="等待游戏窗口就绪";
            int matched=0;
            var wrongSize=new Stopwatch();
            while(timer.Elapsed.TotalSeconds<110){
                Pause(240,false);
                client.Refresh();
                Check(!client.HasExited,"客户端已退出，请检查是否需要更新。");
                var win=client.MainWindowHandle;
                if(win==IntPtr.Zero)continue;
                if(!tried){
                    if(IsIconic(win))ShowWindowAsync(win,9);
                    SetForegroundWindow(win);tried=true;
                    Report(0,"等待崩铁位于主屏前台");
                }
                if(win!=GetForegroundWindow()){matched=0;reason="崩铁没有切到前台。请手动切回游戏。";continue;}
                Rectangle candidate;
                try{candidate=Desktop.Bounds(game,win);}
                catch(InvalidOperationException ex){reason=ex.Message;matched=0;continue;}
                if(candidate.Width<1280 || Math.Abs((double)candidate.Width/candidate.Height-1.6)>.005){
                    reason="游戏客户区为 "+candidate.Width+" × "+candidate.Height+"。请在主屏选择 16∶10，宽度至少 1280，例如 1280 × 800 窗口。";
                    if(!wrongSize.IsRunning || box!=candidate || window!=win){
                        wrongSize.Restart();box=candidate;window=win;
                        Report(0,reason);
                    }
                    // Allow the launch splash to resize, but avoid a 110 s wait on a fixed 16:9 client.
                    Check(wrongSize.Elapsed.TotalSeconds<(fresh?25:6),reason);
                    matched=0;continue;
                }
                wrongSize.Reset();
                if(win==window && box==candidate)matched++;else matched=0;
                box=candidate;window=win;
                if(matched>=4){
                    processStart=client.StartTime.ToUniversalTime();
                    lock(focus)focus.Bind(window);
                    Report(0,"已锁定国服窗口 "+box.Width+" × "+box.Height);Guard();return;
                }
            }
            throw new InvalidOperationException(reason);
        }
    }
    public string Run(bool honorOnly=false){
        plan.RequireRunnable();
        Write("v1.0.2  "+(plan.Check?"检查":"日常")+"  "+plan.T.Key+"  "+plan.Label+
            (plan.IncludePass?"  ·  实训和无名勋礼":"  ·  仅每日实训（勋礼关闭）")+(plan.Check?"":plan.ExitAfter?"  ·  领奖后退出":"  ·  保留游戏"));
        try{
            Launch();
            var result=new Flow(plan,this,honorOnly).Run();
            Write(result);return result;
        }catch(Exception ex){
            Write("已停止  "+ex.GetBaseException().Message);
            if(settled)Write("战斗已结算。后续未完成，选择只领奖可继续，不必重复挑战。");
            else if(didStart)Write("已经尝试提交挑战，请核实游戏内结算。请勿自动重跑。");
            throw;
        }
    }
    State Read(){return ReadVerified(()=>{Guard();return true;});}
    // For actions whose caller can safely replan, retry only the observation.
    // A known different page goes straight back to the caller.
    State Fresh(){
        State current=Read();
        if(current.Page!=Page.Unknown)return current;
        Write("操作前画面未读清，暂停输入并重新识别  "+current);
        State prior=null;
        for(int i=0;i<6;i++){
            Pause(300);current=Read();
            if(current.Page!=Page.Unknown && prior!=null && (current.Token==prior.Token ||
                prior.MatchesAction(current,Command.Leave)))return current;
            prior=current;
        }
        return new State(Page.Unknown,"画面尚未稳定");
    }
    State ReadVerified(Func<bool> verified){
        using(var raw=new Bitmap(box.Width,box.Height,PixelFormat.Format32bppRgb)){
            if(!verified())return null;
            using(var g=Graphics.FromImage(raw))g.CopyFromScreen(box.Location,Point.Empty,box.Size);
            if(!verified())return null;
            using(var scaled=new Bitmap(raw,1707,1067)){
                State result;
                try{result=ScreenReader.ReadWithContext(scaled,plan.T,phase,sawSupply && phase==Phase.Login);}
                catch(TimeoutException){result=new State(Page.Unknown,"本机文字识别超时");}
                if(!verified())return null;
                if(result.Page==Page.Blocked || result.Page==Page.Failed)throw new InvalidOperationException(result.ToString());
                return result;
            }
        }
    }
    bool CheckArrival(Process client,out IntPtr candidate,out int revision){
        Cancel();
        client.Refresh();
        Check(!client.HasExited,"登录时游戏已退出。");
        candidate=GetForegroundWindow();
        int pid;
        bool verified=candidate!=IntPtr.Zero && GetWindowThreadProcessId(candidate,out pid)!=0 &&
                      pid==processId && client.MainWindowHandle==candidate;
        if(verified){
            try{verified=Desktop.Bounds(game,candidate)==box;}
            catch(InvalidOperationException){verified=false;}
        }
        lock(focus){
            focus.Observe(GetForegroundWindow(),elapsed.ElapsedMilliseconds);
            revision=focus.Changes;
            return focus.Ready(elapsed.ElapsedMilliseconds,candidate,verified);
        }
    }
    State WaitForArrival(int seconds,Page[] allowed){
        var timer=Stopwatch.StartNew();
        Report(0,"登录加载中，等待原游戏窗口和画面稳定。按 F12 停止。");
        bool missing=false,reported=false;
        State last=null;
        using(var client=Process.GetProcessById(processId)){
            Check(client.StartTime.ToUniversalTime()==processStart,"登录时游戏进程发生变化。");
            while(timer.Elapsed.TotalSeconds<seconds){
                Pause(200,false);
                IntPtr candidate;
                int revision;
                bool ready=CheckArrival(client,out candidate,out revision);
                if(focus.Missing!=missing){
                    missing=focus.Missing;
                    Report(0,missing?"登录时暂未确认原游戏窗口，暂停输入，最多等待 12 秒。":"原游戏已回到前台，正在核对画面。");
                }
                if(!ready)continue;
                last=ReadVerified(()=>{
                    IntPtr current;
                    int stamp;
                    return CheckArrival(client,out current,out stamp) && current==candidate && stamp==revision;
                });
                if(last==null)continue;
                if(!reported && timer.Elapsed.TotalSeconds>12){
                    reported=true;Report(0,"等待登录完成，当前识别为"+last);
                }
                lock(focus){
                    Cancel();
                    focus.Observe(GetForegroundWindow(),elapsed.ElapsedMilliseconds);
                    if(!focus.Confirm(revision,candidate,last))continue;
                    window=candidate;
                }
                Guard();
                Check(allowed.Contains(last.Page),"登录后出现非预期页面。");
                Write("登录稳定  "+last+"  前台变化 "+focus.Changes+" 次"+
                      (focus.SawEmpty?"，曾无前台窗口":"")+"，用时 "+timer.Elapsed.TotalSeconds.ToString("0.0")+" 秒");
                stable=last;
                return last;
            }
        }
        throw new InvalidOperationException("登录超时，未重复点击。最后识别到"+(last==null?"空白":last.ToString())+"。");
    }
    // Give the world time to become interactive after a teleport. A retry is only
    // available after the *same* source page has been visible continuously.
    internal static int HoldMs(Phase phase,Command? action,State from,State now){
        if(from!=null && action.HasValue && now.Page==from.Page){
            switch(action.Value){
                case Command.Dismiss:if(phase==Phase.Login)return 650;break;
                case Command.EnableAuto:if(phase==Phase.Combat && now.Page==Page.Manual)return 2000;break;
                case Command.Challenge:case Command.SelectCategory:case Command.SelectRow:case Command.Leave:return 3200;
                case Command.Plus:case Command.Minus:if(now.Runs==from.Runs)return 2100;break;
                case Command.OpenGuide:
                case Command.OpenPass:case Command.OpenPhone:return 3000;
                case Command.ToAssignment:case Command.ClaimAssignment:return 3600;
                case Command.CloseGuide:case Command.ScanBack:
                case Command.ToDaily:case Command.ToIndex:case Command.Tasks:case Command.Levels:case Command.Back:return 2400;
                case Command.Card:case Command.Gift:
                    if(phase==Phase.Training && from.SameDailyTarget(now)){
                        if(action==Command.Card && from.Points>=0 && now.Points>from.Points)return 500;
                        return 3500;
                    }
                    break;
                case Command.Collect:
                    if(now.ClaimX>=0)return 3600;
                    break;
            }
        }
        if(phase==Phase.Login && action==Command.Dismiss && now.Page==Page.World)return 1200;
        if(now.Page==Page.World && action==Command.Leave)return 2100;
        if(now.Page==Page.World && (action==Command.Back || action==Command.CloseGuide ||
            action==Command.ScanBack))return 1750;
        if(now.Page==Page.Warp)return 1100;
        if(now.Page==Page.Phone)return now.ClaimX<0 && now.GuideButton.IsEmpty && now.PassButton.IsEmpty?1800:700;
        if(phase==Phase.Training){
            if(action==Command.ToAssignment && now.Page==Page.World)return 2500;
            if(now.Page==Page.Assignment)return now.ClaimX<0?1700:400;
            if(now.Page==Page.Daily && now.Card<0)
                return now.Unclear || action==Command.Dismiss?1700:now.Gift<0?1100:600;
        }
        if(phase==Phase.Pass && now.IsPass && now.ClaimX<0)return 1100;
        return 0;
    }
    public State Wait(Phase current,int seconds,params Page[] allowed){
        bool wasAuto=current==Phase.Combat && stable!=null && stable.Page==Page.Auto;
        phase=current;stable=null;
        Command? action=lastAction;State from=beforeAction;lastAction=null;beforeAction=null;
        if(focus.Loading){
            Check(current==Phase.Login,"登录未完成，已停止后续操作。");
            return WaitForArrival(seconds,allowed);
        }
        var timer=Stopwatch.StartNew();
        State prior=null,now=null;
        long since=0;
        long missingPowerSince=-1,incompleteSince=-1,nextPrepLog=0;
        bool pending=false;
        long nextCombatLog=3500;
        while(timer.Elapsed.TotalSeconds<seconds){
            Pause(current==Phase.Combat?350:260);
            now=Read();
            // Scrolling the left categories is free. A verified balance is mandatory
            // once the selected category is visible, before entering any dungeon.
            if(current==Phase.Guide && (now.Page==Page.List||now.Page==Page.Entry) && now.Power<0){
                if(missingPowerSince<0){
                    missingPowerSince=timer.ElapsedMilliseconds;
                    Report(level,"已定位副本分类，正在复核右上角开拓力");
                }
                if(timer.ElapsedMilliseconds-missingPowerSince>=10000)throw new InvalidOperationException("副本列表已打开，但没有读到一致的开拓力 /300。未进入挑战。");
                prior=null;continue;
            }
            missingPowerSince=-1;
            // Only shorten the wait for a recognized target and difficulty.
            // Teleportation and loading screens keep the full timeout.
            if(current==Phase.Prepare && now.IncompletePrep){
                long ms=timer.ElapsedMilliseconds;
                if(incompleteSince<0){incompleteSince=ms;nextPrepLog=ms+1800;}
                if(ms-incompleteSince>=10000)
                    throw new InvalidOperationException("挑战设置连续 10 秒未能核实，"+now+"。未提交挑战。");
                if(ms>=nextPrepLog){
                    Report(level,"正在复核挑战设置，"+now+"，暂不点击");
                    pending=true;nextPrepLog=ms+4000;
                }
            }else incompleteSince=-1;
            if(current==Phase.Combat && timer.ElapsedMilliseconds>=nextCombatLog){
                nextCombatLog=timer.ElapsedMilliseconds+8000;
                Report(level,now.Page==Page.Unknown?"正在核对战斗和结算，"+now.Info:"当前"+now);
            }
            if(!pending && timer.Elapsed.TotalSeconds>5 && current!=Phase.Combat){
                pending=true;Report(level,"等待"+Expect(current)+"，当前识别为"+now);
            }
            bool same=prior!=null && (prior.SameExit(now) || prior.Token==now.Token ||
                (current==Phase.Pass && prior.MatchesAction(now,Command.Collect)) ||
                (current==Phase.Training && (prior.SameDailyTarget(now) || prior.SameAssignmentControl(now))));
            if(!same)since=timer.ElapsedMilliseconds;
            // During effects the gold highlight may disappear briefly. After a
            // confirmed Auto, require a much longer unbroken grey interval.
            int hold=wasAuto && now.Page==Page.Manual?2500:HoldMs(current,action,from,now);
            if(allowed.Contains(now.Page) && same && timer.ElapsedMilliseconds-since>=hold){
                if(now.Page==Page.World || now.Page==Page.Phone)now.VerifyButtons(prior);
                stable=now;
                if(now.Page!=Page.Auto)Write("核实  "+(now.Page==Page.Daily && current==Phase.Training?
                    "每日实训 · "+now.DailyDescription:now.ToString())+
                    (now.Page==Page.World || now.Page==Page.Phone?
                        (now.GuideButton.IsEmpty?" · 指南未读清":" · 指南已确认")+
                        (now.PassButton.IsEmpty?" · 勋礼未读清":" · 勋礼已确认"):""));
                return now;
            }
            prior=now;
        }
        if(current==Phase.Combat){
            Write("战斗识别超时，最后画面 "+now);
            throw new InvalidOperationException("未确认战斗或结算。最后看到"+now+"。请勿重开，结算后选只领奖。");
        }
        throw new InvalidOperationException("超时，未能确认"+Expect(current)+"。最后识别到"+(now==null?"空白":now.ToString())+"。");
    }
    static string Expect(Phase p){
        switch(p){
            case Phase.Guide:return "指南或目标副本";
            case Phase.Prepare:return "挑战设置或队伍";
            case Phase.Combat:return "战斗状态或成功结算";
            case Phase.Training:return "实训与活跃度奖励";
            case Phase.Pass:return "无名勋礼";
            case Phase.Login:return "列车、角色主界面、指南或上次结算页";
            default:return "返回后的游戏界面";
        }
    }
    void Send(Input e){Guard();Check(SendInput(1,new[]{e},InputSize)==1,"Windows 未接受按键或鼠标操作。");}
    // A release belongs to the matching press even if F12 or focus loss
    // prevents any new actions. Never repeat a successful down event.
    static void Release(Input up){
        if(SendInput(1,new[]{up},InputSize)==1)return;
        Thread.Sleep(20);
        Check(SendInput(1,new[]{up},InputSize)==1,"Windows 未接受松开操作，已停止。");
    }
    static string KeyName(ushort vk){
        return vk==27?"Esc":vk==164?"左 Alt":"按键 "+vk;
    }
    void CheckReleased(ushort vk,ushort scan){
        // The async state can lag briefly. Do not infer which device caused it.
        for(int n=0;n<25 && Down(vk);n++)Thread.Sleep(20);
        var name=KeyName(vk)+(scan==0?"":" 扫描码");
        Check(!Down(vk),name+" 已发送松开事件，但系统仍显示按下，已暂停后续输入。");
        Write(name+" 按下和松开事件已提交，已确认键位松开");
    }
    void TapKey(ushort vk,ushort scan=0){
        if(Down(vk))throw new OperationCanceledException(KeyName(vk)+" 已处于按下状态，未追加按键。");
        Tap(Input.Key(vk,scan,false),Input.Key(vk,scan,true));
        CheckReleased(vk,scan);
    }
    void Tap(Input press,Input release,bool enter=false){
        if(enter){
            // Arm only after the verified login press succeeds, before its release.
            lock(focus){
                Send(press);

                focus.Begin(elapsed.ElapsedMilliseconds);
            }
        }else Send(press);
        try{Thread.Sleep(85);}
        finally{
            Release(release);
        }
    }
    Point Move(int x,int y){
        Guard();
        var p=new Point(box.X+box.Width*x/1707,box.Y+box.Height*y/1067);
        Check(box.Contains(p) && WindowFromPoint(p)==window,"目标被遮挡。");
        Send(new Input{x=p.X*65536/Desktop.Primary.Width+1,y=p.Y*65536/Desktop.Primary.Height+1,flags=0x8001});
        return p;
    }
    void Pointer(Point p){Check(TryPointer(p),"无法定位目标，未点击。");}
    bool TryPointer(Point p){
        Point q;
        for(int attempt=0;attempt<Flow.MaxAttempts;attempt++){
            Guard();
            if(GetCursorPos(out q) && Math.Abs(p.X-q.X)<=2 && Math.Abs(p.Y-q.Y)<=2 && WindowFromPoint(q)==window)return true;
            if(attempt+1==Flow.MaxAttempts)break;
            Check(box.Contains(p) && WindowFromPoint(p)==window,"目标被遮挡。");
            Send(new Input{x=p.X*65536/Desktop.Primary.Width+1,y=p.Y*65536/Desktop.Primary.Height+1,flags=0x8001});
            Pause(55);
        }
        return false;
    }
    // The source page was already stable. A mismatch breaks the streak:
    // require two fresh matches before authorizing a single input. Never
    // replay a click here or infer success from an unreadable frame.
    internal static void ConfirmFrame(State expected,Command action,Func<State> read,Action wait,Action<string> note){
        int streak=1;
        State prior=null;
        var timer=Stopwatch.StartNew();
        for(int i=0;i<18 && timer.ElapsedMilliseconds<10000;i++){
            if(i>0)wait();
            State now=read();
            if(now.Page==Page.Blocked || now.Page==Page.Failed)
                throw new InvalidOperationException(now.ToString());
            if(now.Page!=Page.Unknown && expected.MatchesAction(now,action)){
                if(++streak>=2){
                    if(i>0)note("已重新确认 "+now);
                    return;
                }
            }else{
                streak=0;
                if(i==0)note("操作前重新识别，预期 "+expected+"，当前 "+now);
                if(now.Page!=Page.Unknown && now.Page!=expected.Page && prior!=null && prior.Token==now.Token &&
                    !(expected.Page==Page.Entry && now.Page==Page.List))
                    throw new InvalidOperationException("页面已从"+expected+"切换到"+now+"，已取消原操作。");
            }
            prior=now;
        }
        throw new InvalidOperationException("多次复核仍未确认"+expected+"，最后看到"+prior+"。未执行本次操作。");
    }
    internal static void ConfirmTeam(State expected,Func<State> read,Action wait,Action<string> note){
        Check(expected.Page==Page.Team,"没有已确认的配队页。");
        ConfirmFrame(expected,Command.StartBattle,read,wait,note);
    }
    void Recheck(State expected,Command action){
        ConfirmFrame(expected,action,Read,()=>Pause(300),msg=>Write(action+"  "+msg));
    }
    void CloseGame(State expected){
        Recheck(expected,Command.Exit);Guard();
        using(var p=Process.GetProcessById(processId)){
            Check(p.MainWindowHandle==window && !didExit && p.StartTime.ToUniversalTime()==processStart,"关闭前窗口不一致。");
            didExit=true;
            lock(focus)focus.Bind(IntPtr.Zero);
            Guard();
            Check(p.CloseMainWindow(),"游戏没有接受正常关闭请求。");
            Write("已从"+expected+"发送一次正常关闭请求，等待游戏进程退出");
            var waiting=Stopwatch.StartNew();
            State prior=null;
            bool confirmed=false;
            phase=Phase.Closing;
            while(waiting.Elapsed.TotalSeconds<20){
                if(p.WaitForExit(300)){Write("已确认原游戏进程退出");return;}
                Cancel();
                if(confirmed || waiting.ElapsedMilliseconds<900)continue;
                // A normal exit can remove the foreground window before the process ends.
                // Once it loses foreground, only wait for termination, never grab it back.
                if(GetForegroundWindow()!=window){confirmed=true;continue;}
                State dialog;
                try{dialog=Read();}
                catch(InvalidOperationException ex){
                    // The client can hide/destroy its window during OCR well
                    // before exiting. Never resume input after losing verification.
                    confirmed=true;prior=null;
                    Write("关闭后无法继续核实原窗口，仅等待原进程结束。"+ex.Message);
                    continue;
                }
                if(dialog.Page==Page.ExitPrompt && prior!=null && prior.Token==dialog.Token){
                    lock(focus)focus.Bind(window);
                    Guard();
                    var point=Move(dialog.X,dialog.Y);
                    Pause(160);
                    Recheck(dialog,Command.Exit);Pointer(point);
                    Write("两次确认游戏内退出提示，点击确认一次");
                    lock(focus)focus.Bind(IntPtr.Zero);
                    Tap(new Input{flags=2},new Input{flags=4});
                    confirmed=true;
                }
                prior=dialog;
            }
            throw new InvalidOperationException("领奖已检查，未确认游戏退出。请查看客户端，未强制结束。");
        }
    }
    // Alternate between the lower margins outside the reward icons and prompt.
    // One stable observation authorizes at most one mouse press.
    void DismissLogin(State expected){
        Check(!plan.Check && (expected.Page==Page.Monthly || expected.Page==Page.Received) &&
              loginClicks<Flow.MaxLoginPrompts,"未核实可关闭的登录奖励。");
        if(expected.Page==Page.Monthly)sawSupply=true;
        int x=loginClicks%2==0?520:1185;
        int y=loginClicks%4<2?858:904;
        Point p=Move(x,y);Pause(135);
        var fresh=Fresh();
        if(fresh.Token!=expected.Token){
            // The overlay may finish its animation between pointer placement and the click.
            // Discard the old action and let EnterWorld classify the new screen normally.
            Write("登录奖励画面已从"+expected+"变为"+fresh+"，跳过本次点击，重新识别");
            return;
        }
        Pointer(p);
        Tap(new Input{flags=2},new Input{flags=4});
        loginClicks++;
        Write("登录奖励  "+expected+"  第 "+loginClicks+" 次点击"+(x<850?"左":"右")+"下方空白处");
        Pause(850);
    }
    public bool TryAuto(State expected,int attempt){
        Check(stable==expected && phase==Phase.Combat && didStart && !settled && !plan.Check &&
              plan.Limit>0 && expected.Page==Page.Manual && attempt>=0 && attempt<Flow.MaxAutoAttempts,
              "没有可开启自动战斗的挑战。");
        stable=null;lastAction=null;beforeAction=null;
        Guard();
        State fresh=Read();
        if(fresh.Page!=Page.Manual){
            Write("自动开关已变化，跳过输入并重新识别  "+fresh);
            return false;
        }
        Point p=Move(1565,43);
        Pause(130);
        if(Read().Page!=Page.Manual){
            Write("移动鼠标后自动战斗状态已变化，未点击");
            Move(949,181);return false;
        }
        Pointer(p);
        Tap(new Input{flags=2},new Input{flags=4});
        Write("已点击右上角自动战斗，等待金色开关");
        Pause(280);Move(949,181);
        lastAction=Command.EnableAuto;beforeAction=expected;
        Pause(1750);
        return true;
    }
    // Only daily reward buttons are eligible here. Recheck off the control,
    // before hover can cover its red dot or change the colour of its disk.
    public bool TryDaily(State s,int attempt){
        Check(phase==Phase.Training && stable==s && !plan.Check && s.SameDailyTarget(s),
            "未确认可领取的实训任务或礼盒。");
        stable=null;lastAction=null;beforeAction=null;
        Guard();
        Move(949,181);Pause(130);
        State fresh=Fresh();
        if(!s.SameDailyTarget(fresh)){
            Write("实训目标变化，本次未点击，重新识别。原先 "+s.DailyDescription+"，现在 "+fresh.DailyDescription);
            return false;
        }
        bool card=s.Card>=0;
        // Any unlocked gift opens the batch. If one slot did not respond,
        // prefer a different slot positively identified in both frames.
        int slot=s.Gift;
        if(!card && attempt>0){
            int both=s.GiftMask & fresh.GiftMask;
            for(int i=0;i<s.Gift;i++)if((both & (1<<i))!=0){slot=i;break;}
        }
        int dx=attempt==0?0:attempt==1?-9:8;
        Point point=card?Move(338+s.Card*298+dx,788):Move(566+slot*216+dx,330);
        Pause(165);Pointer(point);
        Tap(new Input{flags=2},new Input{flags=4});
        lastAction=card?Command.Card:Command.Gift;beforeAction=s;
        Write(card?"已点击第 "+(s.Card+1)+" 张任务卡的领取按钮":"已点击 "+(slot+1)*100+" 档实训礼盒，核对 "+s.DailyDescription);
        Pause(260);Move(949,181);Pause(820);
        return true;
    }
    void AssignmentInput(State expected,Command command){
        Check(!plan.Check && phase==Phase.Training,"当前不允许进入或领取委托。");
        Move(949,181);Pause(130);
        State live=Fresh();
        int x=-1,y=-1;
        if(command==Command.ToAssignment && expected.Page==Page.Daily && live.Page==Page.Daily &&
           expected.AssignmentCard>=0 && expected.AssignmentCard<4 && expected.AssignmentCard==live.AssignmentCard &&
           live.Card<0 && live.Points<500){
            x=338+live.AssignmentCard*298;y=788;
        }
        if(expected.SameAssignmentControl(live) &&
           ((command==Command.ToAssignment && expected.Page==Page.Phone) ||
            (command==Command.ClaimAssignment && expected.Page==Page.Assignment))){
            x=live.ClaimX;y=live.ClaimY;
        }
        if(x<0 || y<0){
            Write("委托目标已变化，未点击。当前 "+live.DailyDescription);
            lastAction=null;beforeAction=null;
            return;
        }
        Point p=Move(x,y);Pause(150);Pointer(p);
        Tap(new Input{flags=2},new Input{flags=4});
        Write((command==Command.ToAssignment?"已点击委托入口":"已点击委托的领取奖励")+"  "+x+" / "+y);
        Pause(280);Move(949,181);Pause(780);
    }
    void OpenMenu(State expected,Command command){
        bool pass=command==Command.OpenPass;
        string name=pass?"无名勋礼":"星际和平指南";
        Check(pass?phase==Phase.Pass && plan.IncludePass:phase==Phase.Training || phase==Phase.Guide,
              "不在打开"+name+"的阶段。");
        Check(expected.MatchesAction(expected,command),"没有核实"+name+"图标。");
        bool world=expected.Page==Page.World;
        var button=expected.MenuButton(command);
        if(!expected.MatchesAction(Fresh(),command)){
            Write("入口已变化，跳过点击并重新识别");return;
        }
        if(world){
            Check(!Down(164) && !Down(165),"Alt 已处于按下状态，取消点击。");
            Send(Input.Key(164,0x38,false));
        }
        try{
            if(world){
                Pause(180);
                if(!Down(164)){Write("未确认左 Alt，取消点击");return;}
            }
            var point=Move(button.X,button.Y);
            Pause(130);
            if(!expected.MatchesAction(Read(),command) || (world && !Down(164))){
                Write(name+"图标或页面已变化，取消点击");return;
            }
            if(!TryPointer(point)){
                Write("鼠标未到达"+name+"入口，未点击");return;
            }
            Tap(new Input{flags=2},new Input{flags=4});
            Write("已点击"+(world?"主界面":"手机菜单的")+name+"图标");
        }finally{
            if(world){
                Release(Input.Key(164,0x38,true));CheckReleased(164,0x38);
            }
        }
        Pause(820);
    }
    public void Act(State s,Command c){
        Check(stable==s && (!plan.Check||Flow.PreviewAllowed(c)),"缺少稳定画面或本次为检查模式。");
        stable=null;
        Guard();
        lastAction=c;beforeAction=s;
        if(!plan.IncludePass)Check(c!=Command.OpenPass && c!=Command.Tasks && c!=Command.Levels &&
            c!=Command.Collect,"本轮不操作勋礼。");
        if(c==Command.OpenGuide || c==Command.OpenPass){OpenMenu(s,c);return;}
        if(phase==Phase.Login && c==Command.Dismiss){DismissLogin(s);return;}
        Check(c!=Command.EnableAuto,"自动开关需要独立复核。");
        if(s.Page==Page.Daily && c==Command.CloseGuide){
            State live=Fresh();
            if(live.Page!=Page.Daily){Write("实训页面已变化，跳过关闭动作");return;}
            if(live.CloseX<0 || s.CloseX<0 || Math.Abs(live.CloseX-s.CloseX)>5 || Math.Abs(live.CloseY-s.CloseY)>5)return;
            Point button=Move(live.CloseX,live.CloseY);
            Pause(140);Pointer(button);
            Tap(new Input{flags=2},new Input{flags=4});
            Write("已点击指南右上角关闭按钮");
            Pause(800);return;
        }
        if(c==Command.ToAssignment || c==Command.ClaimAssignment){AssignmentInput(s,c);return;}
        if(c==Command.Leave){
            Check(!plan.Check && s.HasExit && ((didStart && (phase==Phase.Combat || phase==Phase.Return)) ||
                (!didStart && plan.Limit==0 && (phase==Phase.Login || phase==Phase.Return))),
                "未核实成功页左侧退出关卡，取消点击。");
            Move(949,181);Pause(115);
            var live=Fresh();
            if(!s.MatchesAction(live,c)){
                Write("退出前画面变化，取消本次点击并核对去向  "+live);
                return;
            }
            if(didStart)settled=true;
            var button=Move(live.X,live.Y);
            Pause(110);Pointer(button);
            Tap(new Input{flags=2},new Input{flags=4});
            Write("已点击左侧退出关卡，等待返回");
            Pause(450);Move(949,181);Pause(400);
            return;
        }
        if(plan.Limit==0)Check(c!=Command.Challenge && c!=Command.StartBattle && c!=Command.SelectRow &&
                              c!=Command.Plus && c!=Command.Minus,"只领奖模式禁止进入副本。");
        int x=-1,y=-1,delta=0;
        ushort key=0;
        switch(c){
            case Command.Enter: if(s.Page==Page.Login){x=717;y=990;}break;
            case Command.Dismiss:
                if(s.Page==Page.Received||s.Page==Page.LevelUp){x=565;y=858;}break;
            case Command.OpenPhone:
                if(s.Page==Page.World && (phase==Phase.Guide || phase==Phase.Training || phase==Phase.Pass))key=27;
                break;
            case Command.ScanBack:
            case Command.Back: if(s.IsGuide||s.IsPass||s.Page==Page.Daily||s.Page==Page.Prep||s.Page==Page.Ended||
                s.Page==Page.Assignment||s.Page==Page.Phone||s.Page==Page.Warp)key=27;break;
            case Command.ToIndex: if(s.Page==Page.Daily){x=404;y=241;}break;
            case Command.ToDaily: if(s.IsGuide){x=290;y=241;}break;
            case Command.SelectCategory: if(s.Page==Page.Index && s.Y>=318 && s.Y<820){x=512;y=s.Y;}break;
            case Command.SearchUp: case Command.SearchDown:
                if(s.Page==Page.Index){x=507;y=562;delta=c==Command.SearchUp?3:-3;}break;
            case Command.ScrollUp: case Command.ScrollDown:
                if(s.Page==Page.List){x=1094;y=558;delta=(c==Command.ScrollUp?1:-1)*(plan.T.Name=="霜风之径"?8:2);}break;
            case Command.SelectRow:
                if(s.Page==Page.Entry && s.Info==plan.T.Key && s.Cost==plan.T.Unit && s.Y>=340 && s.Y<=804){x=1417;y=s.Y;}break;
            case Command.Plus: if(s.Page==Page.Prep && s.Plus && s.Runs<plan.Runs(s.Power)){x=1620;y=885;}break;
            case Command.Minus: if(s.Page==Page.Prep && s.Minus && s.Runs>1){x=1096;y=885;}break;
            case Command.Challenge:
                if(s.Page==Page.Prep && s.Info==plan.T.Key && !didStart && s.Runs>=1 &&
                   s.Cost==s.Runs*plan.T.Unit && s.Cost<=Math.Min(plan.Limit,s.Power)){x=1398;y=968;}break;
            case Command.StartBattle: if(s.Page==Page.Team && !didStart){x=1400;y=968;}break;
            case Command.Tasks: if(s.Page==Page.Levels){x=853;y=65;}break;
            case Command.Levels: if(s.Page==Page.Tasks){x=768;y=65;}break;
            case Command.Collect: if(s.IsPass && s.ClaimX>=775 && s.ClaimX<1640 && s.ClaimY>=770 && s.ClaimY<=1015){x=s.ClaimX-54;y=s.ClaimY;}break;
            case Command.Exit:
                Check(!plan.Check && level==5 && (!didStart || settled) &&
                      (plan.IncludePass ? phase==Phase.Pass && s.PassReadyForExit :
                       phase==Phase.Training && s.DailyReadyForExit),
                    "未确认本轮领奖流程已结束，保留游戏。");
                Check(plan.ExitAfter,"本次未启用领奖后退出游戏。");
                CloseGame(s);return;
        }
        if(key!=0){
            Recheck(s,c);
            TapKey(key,(ushort)(c==Command.ScanBack?1:0));
            Write(c==Command.OpenPhone?"已按 Esc 打开手机菜单":"已按 Esc 从"+s+"返回");
            Pause(810);
            return;
        }
        Check(x>0 && y>0 && x<1707 && y<1067,"当前画面禁止该操作。");
        if(c==Command.StartBattle){
            Check(phase==Phase.Prepare && !didStart && !plan.Check && plan.Limit>0,"禁止重复提交挑战。");
            Move(949,181);Pause(150);
            ConfirmTeam(s,Read,()=>Pause(330),message=>Report(level,message));
            Point button=Move(x,y);Pause(65);Pointer(button);
            didStart=true;
            Tap(new Input{flags=2},new Input{flags=4});
            Write("已发送开始挑战点击");
            Pause(1550);
            return;
        }
        bool dismiss=c==Command.Dismiss && (phase==Phase.Training || phase==Phase.Pass);
        if(!dismiss){
            Move(949,181);Pause(110);
            Recheck(s,c);
        }
        Point p=Move(x,y);Pause(115);
        if(dismiss){
            var fresh=Fresh();
            if(!s.MatchesAction(fresh,c)){
                Write("奖励弹窗已变化，跳过点击并核对新画面  "+fresh);
                lastAction=null;beforeAction=null;
                Move(949,181);
                return;
            }
        }
        Pointer(p);
        if(delta!=0){
            for(int i=0;i<Math.Abs(delta);i++){
                Pointer(p);Send(new Input{flags=2048,wheel=120*Math.Sign(delta)});Pause(69);
            }
            Write((s.Page==Page.Index?"左侧分类":"右侧副本列表")+"已发送"+(delta<0?"向下":"向上")+"滚动 "+Math.Abs(delta)+" 格，等待核对页面");
            Pause(640);
        }else{
            Tap(new Input{flags=2},new Input{flags=4},c==Command.Enter);
            if(c==Command.Enter)return;
            Pause(c==Command.Plus||c==Command.Minus?380:850);
        }
        Move(949,181);
    }
}
