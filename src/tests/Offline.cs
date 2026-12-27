// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Drawing;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows.Controls;

// Fake game, no live driver or real inputs. Each action must be valid for the preceding observation.
class Model : ILink {
    public bool FromTrain,Auto,Monthly,FromIndex,SkipXP,SkipLevels,WrongPower,WrongAmount,BadMap,Fail,Unchanged,BlockReward,StaleBalance;
    public int Balance=225,Count=1,Remaining=2,ClickAuto,Starts,Spent,Exit,Collects;
    public int SupplyTaps=1,SupplyReceipts=1,LostAuto,SkippedAuto,LostClaim,LostPlus,LostCategory,LostTeam,LostRow,LostLeave,BadSettlement;
    public bool BlockAfterSupply,AutoDropped,NoPowerAtEnd,WrongRuns,NoLeftButton;
    public Page AfterLeave=Page.Prep;
    Phase lastPhase;
    bool inSupply;
    public Page StartingPage=Page.World;
    public bool NeedLeftScroll,UnreadableIndex,UnreadableList;
    public int LostGuide,LostPass,LostTab,LostBack,MaxPoints=500,IgnoreClose;
    public bool ShowClose,HideGuide,HidePass,MissingPhoneApp,WarpInstead,ViaPhone;
    public static bool OpensGuide(Command c){return c==Command.OpenGuide;}
    public bool StuckClaim,StuckDaily,StaleTasks,ExtraReceipt,Ended,FirstTask,RejectExit,IgnorePassBack;
    public int PassBacks,CloseRequests;
    public int SkipDailyReads,LostCards,LostGifts,DailyReads;
    public bool BlockGift,StaleReceipt,RewardGone,AmbiguousGift;
    public bool AssignmentReady,HideCard,HidePhone,AssignmentBlocked,NoReceipt,WithoutCredit,Partial;
    public Page AssignmentReturn=Page.Daily;
    public int AssignmentClicks,AssignmentSlot=2,IgnoredAssignment,AssignmentPresses;
    public Page ExitPage=Page.Unknown;
    public string Result;
    bool firstRead=true;
    public readonly List<Command> Inputs=new List<Command>();
    public readonly List<Page> Awards=new List<Page>();
    public Plan Plan;
    Page page=Page.World,after;
    State seen;
    int scroll;
    public void Report(int stage,string text){}
    public State Wait(Phase phase,int seconds,params Page[] allowed){
        lastPhase=phase;
        if(firstRead){firstRead=false;page=StartingPage;}
        if(FromTrain){FromTrain=false;page=Page.Login;}
        if(!allowed.Contains(page))throw new InvalidOperationException("模拟拦截 "+page+" / "+phase);
        Target t=Plan.T;
        State s=new State(page,page==Page.Entry||page==Page.Prep?t.Key:"");
        if(page==Page.World){
            if(!HideGuide)s.GuideButton=ScreenReader.GuideIcon;
            if(!HidePass)s.PassButton=ScreenReader.PassIcon;
        }
        if(page==Page.Phone && !MissingPhoneApp){
            s.GuideButton=new Point(1190,410);s.PassButton=new Point(1350,410);
        }
        if(page==Page.Index){s.Power=UnreadableIndex?-1:Balance;s.Y=NeedLeftScroll?-1:628;}
        if(page==Page.List){s.Power=UnreadableList?-1:Balance;s.RowHash=scroll;}
        if(page==Page.Entry){
            if(BadMap)s=new State(Page.Entry,"另一个地图");
            s.Power=Balance;s.Cost=t.Unit;s.Y=620;
        }
        if(page==Page.Prep){
            s.Power=Balance+(StaleBalance?4:0);s.Runs=Count;s.Cost=Count*t.Unit+(WrongAmount?10:0);
            s.Plus=Count<t.Max;s.Minus=Count>1;s.Refill=true;
        }
        if(page==Page.Success){
            s.Power=NoPowerAtEnd?-1:Balance+(WrongPower || BadSettlement-->0?30:0);
            s.Runs=WrongRuns?Count+1:Count;
            if(!NoLeftButton){s.X=635;s.Y=973;}
        }
        if(page==Page.Daily){
            s.Card=Remaining>0?0:-1;s.Points=Remaining>0?MaxPoints-Remaining*100:MaxPoints;
            s.Gift=Remaining==0?MaxPoints/100-1:-1;
            if(ShowClose){s.CloseX=1655;s.CloseY=68;}
            if(s.Card>=0)s.CardMask=1<<s.Card;
            if(!HideCard && MaxPoints<500 && s.Card<0 && AssignmentClicks==0)s.AssignmentCard=AssignmentSlot;
            if(s.Gift>=0){s.GiftMask=(1<<(s.Gift+1))-1;if(AmbiguousGift)s.Points=-1;}
        }
        if(page==Page.Phone && !HidePhone){s.ClaimX=1120;s.ClaimY=492;}
        if(page==Page.Assignment){
            if(AssignmentReady){s.ClaimX=1325;s.ClaimY=890;}
            else s=new State(Page.Assignment,"当前无可领取奖励");
        }
        if(page==Page.Levels && StaleTasks && SkipXP)s.TaskAlert=true;
        if((page==Page.Tasks && !SkipXP)||(page==Page.Levels && !SkipLevels)){s.ClaimX=1440;s.ClaimY=868;}
        seen=s;
        if(page==Page.Auto)page=AutoDropped && ClickAuto==0?Page.Manual:Fail?Page.Failed:Page.Success;
        return s;
    }
    public bool TryDaily(State s,int attempt){
        if(attempt<0 || attempt>=Flow.MaxAttempts)throw new Exception("实训单项重试越界");
        if(s!=seen || !s.SameDailyTarget(s) || Plan.Check)throw new Exception("实训目标未核实");
        DailyReads++;
        if(SkipDailyReads>0){SkipDailyReads--;seen=null;return false;}
        if(RewardGone && s.Gift>=0){Remaining=-1;seen=null;return false;}
        if(BlockGift && s.Gift>=0)throw new InvalidOperationException("出现需确认的弹窗");
        Act(s,s.Card>=0?Command.Card:Command.Gift);
        return true;
    }
    public bool TryAuto(State s,int attempt){
        if(s!=seen || attempt!=ClickAuto || s.Page!=Page.Manual || Plan.Check)throw new Exception("不应切换自动战斗");
        if(SkippedAuto>0){SkippedAuto--;seen=null;return false;}
        Act(s,Command.EnableAuto);
        return true;
    }
    public void Act(State s,Command c){
        if(s!=seen)throw new Exception("没有刚核实的画面");
        seen=null;Inputs.Add(c);
        if(Inputs.Count>100)throw new Exception("循环");
        if(c==Command.SelectCategory && LostCategory-->0)return;
        if(c==Command.Challenge && LostTeam-->0)return;
        if(c==Command.SelectRow && LostRow-->0)return;
        if(c==Command.Plus && LostPlus-->0)return;
        if(c==Command.Leave && (!s.HasExit || Plan.Check || (Starts==0 && Plan.Limit>0)))
            throw new Exception("没有左侧退出按钮或错误模式");
        if(c==Command.Leave && LostLeave-->0)return;
        if(c==Command.Collect && LostClaim-->0)return;
        if(!Plan.IncludePass && (c==Command.OpenPass || c==Command.Collect || c==Command.Levels || c==Command.Tasks))
            throw new Exception("仅实训模式进入勋礼");
        if((c==Command.OpenGuide || c==Command.OpenPass) && !s.MatchesAction(s,c))throw new Exception("不可点击未核实的入口");
        if(s.Page==Page.Warp && c!=Command.Back && c!=Command.ScanBack)throw new Exception("跃迁页只允许 Esc");
        if(s.Page==Page.World && (c==Command.ScanBack || c==Command.Back))throw new Exception("已回到主界面，禁止多按 Esc");
        if(OpensGuide(c) && (Starts>0||Plan.Limit==0) && LostGuide>0){LostGuide--;return;}
        if(c==Command.OpenPass && LostPass>0){LostPass--;return;}
        if((c==Command.Tasks || c==Command.Levels || c==Command.ToDaily) && LostTab>0){LostTab--;return;}
        if(c==Command.Back && (s.IsPass || s.Page==Page.Ended)){
            PassBacks++;
            if(IgnorePassBack)return;
        }
        if(page==Page.Daily && (c==Command.CloseGuide || c==Command.ScanBack || c==Command.Back)
            && IgnoreClose>0){IgnoreClose--;return;}
        if(c==Command.Back && LostBack>0){LostBack--;return;}
        switch(c){
            case Command.Enter:page=Monthly?Page.Monthly:Page.World;break;
            case Command.Dismiss:
                if(page==Page.Monthly){
                    if(BlockAfterSupply)page=Page.Blocked;
                    else if(--SupplyTaps<=0){
                        inSupply=SupplyReceipts>0;
                        page=inSupply?Page.Received:Page.World;
                    }
                }
                else if(page==Page.Received && inSupply){
                    if(--SupplyReceipts<=0){inSupply=false;page=Page.World;}
                }
                else if(page==Page.LevelUp)page=Page.Received;
                else if(page==Page.Received && ExtraReceipt){ExtraReceipt=false;page=Page.Received;}
                else page=after;
                break;
            case Command.OpenGuide:
                if(WarpInstead && page==Page.World){page=Page.Warp;break;}
                page=FromIndex?Page.Index:Page.Daily;break;
            case Command.ToIndex:page=Page.Index;break;
            case Command.ToDaily:page=Page.Daily;break;
            case Command.SearchUp:case Command.SearchDown:NeedLeftScroll=false;break;
            case Command.SelectCategory:page=Page.List;break;
            case Command.ScrollUp:case Command.ScrollDown:if(++scroll==2)page=Page.Entry;break;
            case Command.SelectRow:page=Page.Prep;break;
            case Command.Plus:if(!Unchanged)Count++;break;
            case Command.Minus:Count--;break;
            case Command.Challenge:page=Page.Team;break;
            case Command.StartBattle:
                Starts++;Spent+=Count*Plan.T.Unit;Balance-=Spent;
                page=Auto?Page.Auto:Page.Manual;break;
            case Command.EnableAuto:
                if(s.Page!=Page.Manual || page!=Page.Manual || Starts!=1)throw new Exception("自动开关不在灰色状态");
                if(++ClickAuto>LostAuto)page=Page.Auto;
                break;
            case Command.Leave:page=AfterLeave;break;
            case Command.OpenPhone:
                if(page!=Page.World)throw new Exception("打开手机的状态错误");
                page=Page.Phone;break;
            case Command.ToAssignment:
                if(Plan.Check || !(page==Page.Phone && s.ClaimX>=0 || page==Page.Daily && s.AssignmentCard>=0))
                    throw new Exception("委托入口未验证");
                page=AssignmentBlocked?Page.Blocked:Page.Assignment;break;
            case Command.ClaimAssignment:
                if(page!=Page.Assignment || !AssignmentReady || s.ClaimX<0 || Plan.Check || ++AssignmentPresses>Flow.MaxAttempts)
                    throw new Exception("误领委托或重复领取");
                if(AssignmentPresses<=IgnoredAssignment)break;
                if(++AssignmentClicks>1)throw new Exception("重复收取");
                AssignmentReady=false;
                if(!WithoutCredit){MaxPoints+=100;Remaining=1;}
                page=NoReceipt?Page.Assignment:Page.Received;after=Page.Assignment;break;
            case Command.CloseGuide:case Command.ScanBack:
            case Command.Back:page=page==Page.Assignment?AssignmentReturn:ViaPhone && page!=Page.Phone?Page.Phone:Page.World;break;
            case Command.Card:
                if(LostCards>0){LostCards--;break;}
                if(!StuckDaily)Remaining--;break;
            case Command.Gift:
                if(LostGifts>0){LostGifts--;break;}
                if(!StaleReceipt)Remaining=-1;
                page=Page.Received;after=Page.Daily;break;
            case Command.OpenPass:page=Ended?Page.Ended:FirstTask?Page.Tasks:Page.Levels;break;
            case Command.Tasks:page=Page.Tasks;break;
            case Command.Levels:page=Page.Levels;break;
            case Command.Collect:
                Collects++;Awards.Add(page);
                if(StuckClaim)break;
                if(page==Page.Tasks)SkipXP=true;else SkipLevels=true;
                after=page;page=BlockReward?Page.Blocked:page==Page.Tasks?Page.LevelUp:Page.Received;break;
            case Command.Exit:
                CloseRequests++;ExitPage=page;
                bool canExit=Plan.IncludePass?lastPhase==Phase.Pass && s.PassReadyForExit && SkipXP && SkipLevels:
                    lastPhase==Phase.Training && s.DailyReadyForExit && Remaining==-1;
                if(Plan.Check || CloseRequests>1 || !canExit || (Remaining!=-1 && !Partial))
                    throw new Exception("不允许在检查模式、错误页面或领奖未核实时退出");
                if(RejectExit)throw new InvalidOperationException("客户端还在运行");
                Exit++;break;
            default:throw new Exception("未支持的动作 "+c);
        }
    }
}

class Offline {
    static Plan WithPass(Target t,int budget,bool check=false){return new Plan(t,budget,check,true);}
    static int simulations,cases;
    static void Require(bool ok,string description){if(!ok)throw new Exception(description);}
    static void Sim(Model m,Plan p,bool shouldStop=false){
        int n=p.Runs(m.Balance);
        int expectedClaims=(m.SkipXP?0:1)+(m.SkipLevels?0:1);
        m.Plan=p;
        bool stopped=false;
        try{m.Result=new Flow(p,m).Run();}catch(InvalidOperationException){stopped=true;if(!shouldStop)throw;}
        Require(stopped==shouldStop,"异常场景必须停下");
        Require(m.Starts<=1 && m.ClickAuto<=Math.Min(Flow.MaxAutoAttempts,m.LostAuto+1) && m.Spent<=n*p.T.Unit,"重复或超额");
        if(shouldStop){
            Require(m.Exit==0,"错误时保留游戏");
            if(m.WrongAmount||m.BadMap||m.StaleBalance||m.Unchanged)Require(m.Starts==0,"费用、地点或数量不符仍开始战斗");
        }else if(p.Check){
            Require(m.Inputs.All(Flow.PreviewAllowed) && m.Spent==0 && m.Exit==0 && m.Collects==0 &&
                    (n==0?!m.Inputs.Contains(Command.SelectRow):m.Count==n),"检查模式违规");
        }else if(!p.IncludePass){
            Require(m.Starts==(n==0?0:1) && m.Spent==n*p.T.Unit && (p.ExitAfter?m.Exit==1 && m.ExitPage==Page.Daily && m.CloseRequests==1:
                m.Exit==0 && m.CloseRequests==0 && !m.Inputs.Contains(Command.Exit) && m.Result.EndsWith("已按设置保留游戏。")) &&
                m.Collects==0 && m.Remaining==-1,"仅活跃度模式提交、领奖或下线错误");
        }else{
            Require(m.Starts==(n==0?0:1) && m.Spent==n*p.T.Unit && m.Exit==1,"提交、费用或退出不符");
            Require(m.CloseRequests==1 && m.ExitPage==(m.Ended?Page.Ended:Page.Levels) &&
                !m.Inputs.Skip(m.Inputs.LastIndexOf(Command.OpenPass)).Contains(Command.Back),
                "正式日常必须在核实勋礼后从当前页直接退出");
            Require(m.ClickAuto==((m.Auto && !m.AutoDropped)||n==0?0:m.LostAuto+1),"自动开关");
            Require(m.Collects==expectedClaims && (m.Partial || m.Remaining==-1),"漏奖");
            Require(m.Result.Contains("实训待补领")==m.Partial,"未如实报告待补领奖励");
            Require(m.Awards.Count<2 || (m.Awards[0]==Page.Tasks && m.Awards[1]==Page.Levels),"领奖顺序");
        }
        simulations++;
    }
    static void Startup(){
        var game=new IntPtr(1);var other=new IntPtr(2);var replacement=new IntPtr(3);
        var world=new State(Page.World);
        var strict=new LoginFocus();strict.Bind(game);
        strict.Observe(IntPtr.Zero,1);strict.Observe(game,21);
        Require(strict.Lost,"未点击进入时不能忽略前台变化");
        int traces=0;
        // Sweep loss times around the two recorded stops, including a single 20 ms tick.
        foreach(int when in new[]{0,3980,4000,4020,4700,5020,8100})
        foreach(int duration in new[]{20,300,3000,11600})
        foreach(IntPtr away in new[]{IntPtr.Zero,other})
        foreach(IntPtr back in new[]{game,replacement}){
            var g=new LoginFocus();g.Bind(game);g.Begin(0);
            Require(!g.Ready(0,game,true),"点击后不应立刻输入");
            if(when>5000){
                Require(g.Ready(5000,game,true) && !g.Confirm(g.Changes,game,world),"单帧不算登录成功");
            }
            g.Observe(away,when);
            Require(!g.Lost && !g.Ready(when,away,false) && g.Missing,"失焦时禁止读取");
            Require(!g.Confirm(g.Changes,away,world),"其他窗口不能完成登录");
            long returned=when+duration;
            g.Observe(back,returned);
            Require(!g.Ready(returned,back,true) && !g.Ready(returned+799,back,true),"刚回到游戏不能直接操作");
            long first=Math.Max(5000,returned+800);
            Require(g.Ready(first,back,true) && !g.Confirm(g.Changes,back,world),"恢复前的识别结果不可用");
            Require(g.Ready(first+200,back,true) && g.Confirm(g.Changes,back,world) && !g.Loading,"有两帧连续的原游戏画面才能恢复");
            g.Observe(back,first+250);
            Require(!g.Lost && g.Changes==2 && g.SawEmpty==(away==IntPtr.Zero),"前台变化记录有误");
            g.Observe(other,first+300);g.Observe(back,first+320);
            Require(g.Lost,"结束加载后切走必须停止");
            traces++;
        }
        var shortLoss=new LoginFocus();shortLoss.Bind(game);shortLoss.Begin(0);
        Require(!shortLoss.Ready(4999,game,true) && shortLoss.Ready(5000,game,true),"加载静默期");
        int before=shortLoss.Changes;
        shortLoss.Observe(other,5010);shortLoss.Observe(game,5030);
        Require(!shortLoss.Confirm(before,game,world) && !shortLoss.Ready(5500,game,true),"识别途中短暂切走应丢弃本帧");
        long at=6000;
        foreach(Page page in new[]{Page.Login,Page.Login,Page.Unknown,Page.Monthly,Page.World,Page.Unknown,Page.World}){
            at+=250;
            Require(shortLoss.Ready(at,game,true) && !shortLoss.Confirm(shortLoss.Changes,game,new State(page)),"未稳定或仍在列车页");
        }
        Require(shortLoss.Ready(at+250,game,true) && shortLoss.Confirm(shortLoss.Changes,game,world),"列车残留画面不应导致重复点击");
        var expired=new LoginFocus();expired.Bind(game);expired.Begin(0);expired.Observe(other,4000);
        Require(!expired.Ready(4000,other,false) && !expired.Ready(15999,other,false),"错误窗口应一直暂停");
        bool stopped=false;
        try{expired.Ready(16000,other,false);}catch(OperationCanceledException){stopped=true;}
        Require(stopped,"长时间离开须终止");
        var bad=new LoginFocus();bad.Bind(game);bad.Begin(0);bad.Observe(replacement,4000);
        Require(!bad.Ready(5050,replacement,false) && !bad.Confirm(bad.Changes,replacement,world),"无法核对身份的同名窗口不能恢复");
        var inspection=new Model{FromTrain=true,Balance=140};
        Sim(inspection,new Plan(Target.All[0],40,true));
        Require(inspection.Inputs.Count(c=>c==Command.Enter)==1 && inspection.Inputs[1]==Command.OpenGuide,"检查模式从列车到指南只能登录一次");
        Console.WriteLine("通过  "+traces+" 组登录失焦与恢复、加载超时、帧间切换、登录后切走以及检查模式登录");
    }
    static void LoginRewards(){
        var t=Target.All[0];int n=0;
        foreach(bool fromTrain in new[]{false,true})
        foreach(int budget in new[]{0,40}){
            for(int monthly=1;monthly<=Flow.MaxLoginPrompts;monthly++){
                for(int receipts=0;receipts<=Flow.MaxLoginPrompts-monthly;receipts++){
                    var m=new Model{FromTrain=fromTrain,Monthly=true,StartingPage=fromTrain?Page.World:Page.Monthly,
                        SupplyTaps=monthly,SupplyReceipts=receipts};
                    Sim(m,new Plan(t,budget));
                    var login=m.Inputs.TakeWhile(c=>c!=Command.OpenGuide).ToArray();
                    Require(login.Count(c=>c==Command.Enter)==(fromTrain?1:0) &&
                            login.Count(c=>c==Command.Dismiss)==monthly+receipts &&
                            login.Length==monthly+receipts+(fromTrain?1:0) && m.Spent==budget,
                        "月卡测试失败  列车="+fromTrain+" 补给="+monthly+" 弹窗="+receipts+" 预算="+budget+" 实际="+String.Join(",",login));
                    n++;
                }
            }
        }
        foreach(var m in new[]{new Model{FromTrain=true,Monthly=true,SupplyTaps=99},
                               new Model{FromTrain=true,Monthly=true,SupplyReceipts=99}}){
            Sim(m,new Plan(t,-1),true);
            Require(m.Inputs.Count(c=>c==Command.Dismiss)==Flow.MaxLoginPrompts &&
                m.Inputs.Count(c=>c==Command.Enter)==1 && m.Starts==0 && !m.Inputs.Contains(Command.OpenGuide),
                "登录奖励始终未消失时不能无限点击或开启副本");
        }
        var blocked=new Model{FromTrain=true,Monthly=true,BlockAfterSupply=true};
        Sim(blocked,new Plan(t,40),true);
        Require(blocked.Inputs.SequenceEqual(new[]{Command.Enter,Command.Dismiss}),"确认弹窗不能继续点击");
        var preview=new Model{StartingPage=Page.Monthly};
        Sim(preview,new Plan(t,40,true),true);
        Require(preview.Inputs.Count==0,"检查模式不能领取月卡");
        var plain=new Model{FromTrain=true};
        Sim(plain,new Plan(t,0));
        Require(plain.Inputs.Take(2).SequenceEqual(new[]{Command.Enter,Command.OpenGuide}),"无月卡时多点了空白处");
        Require(Driver.HoldMs(Phase.Login,Command.Dismiss,new State(Page.Monthly),new State(Page.Monthly))>=600 &&
                Driver.HoldMs(Phase.Login,Command.Dismiss,new State(Page.Received),new State(Page.World))>=1000,
                "同一个弹窗及返回主界面需要等画面稳定");
        Console.WriteLine("通过  "+n+" 组多次月卡与连续物品弹窗，以及卡住、危险提示、检查模式、无月卡");
    }
    static void GuideInputs(){
        var frost=Target.All[0];
        var index=new State(Page.Index,"寻找 侵蚀隧洞"){Power=143,RowHash=2021334197};
        var hover=new State(Page.Index,"寻找 侵蚀隧洞"){Power=143,RowHash=-1301522955};
        Require(index.RowHash!=hover.RowHash && index.Token==hover.Token &&
            index.MatchesAction(hover,Command.SearchDown) && index.MatchesAction(hover,Command.SearchUp),
            "生存索引左栏悬停不应中断滚动");
        hover.Power=144;
        Require(!index.MatchesAction(hover,Command.SearchDown),"开拓力数字变化未拦截");
        hover.Power=143;
        Require(!index.MatchesAction(new State(Page.Blocked),Command.SearchDown),"弹窗未拦截");
        var visible=new State(Page.Index,"定位 侵蚀隧洞"){Y=647,Power=143,RowHash=12};
        var shifted=new State(Page.Index,"定位 侵蚀隧洞"){Y=649,Power=143,RowHash=47};
        Require(!index.MatchesAction(visible,Command.SearchDown) && visible.MatchesAction(shifted,Command.SelectCategory),
            "分类已经出现时不能继续滚动，定位同一行时应允许轻微的字体变化");
        shifted.Y+=117;
        Require(!visible.MatchesAction(shifted,Command.SelectCategory),"目标分类换行必须停止");
        Require(!visible.MatchesAction(new State(Page.Index,"定位 拟造花萼（金）"){Power=143,Y=647},Command.SelectCategory),
            "分类名称变化未拦截");
        var list=new State(Page.List,frost.Category){Power=143,RowHash=113};
        var listHover=new State(Page.List,frost.Category){Power=143,RowHash=495};
        Require(list.MatchesAction(listHover,Command.ScrollDown) && list.Token==listHover.Token,"副本列表悬停");
        var entry=new State(Page.Entry,frost.Key){Y=780,Power=143,Cost=40};
        var entryHover=new State(Page.Entry,frost.Key){Y=782,Power=143,Cost=40};
        Require(!list.MatchesAction(entry,Command.ScrollDown) && entry.MatchesAction(entryHover,Command.SelectRow),"切换到匹配的入口");
        Require(!entry.MatchesAction(new State(Page.Entry,"霜风之径·其他地图"){Power=143,Cost=40,Y=780},Command.SelectRow),"地图改变");
        entryHover.Cost=10;
        Require(!entry.MatchesAction(entryHover,Command.SelectRow),"入口费用有变");
        entryHover.Cost=40;entryHover.Y=660;
        Require(!entry.MatchesAction(entryHover,Command.SelectRow),"入口移到另一行");
        var ready=new State(Page.Prep,frost.Key){Power=143,Cost=40,Runs=1};
        Require(!ready.MatchesAction(new State(Page.Prep,frost.Key){Power=143,Cost=80,Runs=2},Command.Challenge),"禁止超出一轮设置");
        foreach(int balance in new[]{275,315}){
            var run=new Model{StartingPage=Page.Index,NeedLeftScroll=true,Balance=balance};
            Sim(run,new Plan(frost,-1));
            Require(run.Starts==1 && run.Spent==240 && run.Balance==balance-240 &&
                    run.Inputs.Count(c=>c==Command.Plus)==5,"余额 "+balance+" 时六连战或结余错误");
        }
        Require(new Plan(frost,80).Runs(315)==2 && new Plan(frost,0).Runs(315)==0,"超出自然恢复上限不能突破预算");
        Require(ScreenReader.PowerText("315／300")==315 && ScreenReader.PowerText("315/12")==-1 &&
                ScreenReader.PowerText("1315/300")==-1 && ScreenReader.PowerText("31/30")==-1,"余额格式错误");
        Require(ScreenReader.RunsText("挑战次数 厶",6)==4 && ScreenReader.RunsText("挑战次数：2厶",24)==24 &&
                ScreenReader.RunsText("挑战次数：2厶",6)==-1,"次数范围错误");
        Require(ScreenReader.PriceText("×厶0")==40 && ScreenReader.PriceText("x2厶0")==240 &&
                ScreenReader.PriceText("×0")==-1 && ScreenReader.PriceText("×400")==-1,"费用格式错误");
        var check=new Model{StartingPage=Page.Index,NeedLeftScroll=true,Balance=143};
        Sim(check,WithPass(frost,40,true));
        Require(check.Inputs.Take(6).SequenceEqual(new[]{Command.SearchDown,Command.SelectCategory,Command.ScrollDown,
                Command.ScrollDown,Command.SelectRow,Command.Back}) && check.Inputs.Contains(Command.OpenPass) &&
                !check.Inputs.Contains(Command.Challenge) && check.Starts==0 && check.Spent==0,
                "从生存索引开始检查，应先定位副本，核对后返回，再检查实训与勋礼");
        var low=new Model{StartingPage=Page.Index,Balance=12};
        Sim(low,WithPass(frost,40,true));
        Require(!low.Inputs.Contains(Command.SelectRow)&&low.Inputs.Contains(Command.OpenPass),"不足时只检查菜单");
        var noDungeon=new Model{StartingPage=Page.Index,Balance=143};
        Sim(noDungeon,WithPass(frost,0,true));
        Require(!noDungeon.Inputs.Contains(Command.SelectRow) && noDungeon.Inputs.First()==Command.ToDaily,"零预算只检查实训与勋礼");
        Console.WriteLine("通过  生存索引 143/300 悬停、滚动、选行与错页、错位、错图、错费拦截");
    }
    static void AfterBattle(){
        var t=Target.All[0];var normal=WithPass(t,40);var awards=WithPass(t,0);
        for(int g=0;g<=2;g++)for(int p=0;p<=2;p++)foreach(bool index in new[]{true,false}){
            var m=new Model{Balance=144,LostGuide=g,LostPass=p,FromIndex=index,LostTab=1,LostBack=1,ExtraReceipt=true};
            Sim(m,normal);
            Require(m.Inputs.Count(Model.OpensGuide)==2+g && m.Inputs.Count(c=>c==Command.OpenPass)==1+p &&
                    m.Inputs.Count(c=>c==Command.StartBattle)==1 && m.Spent==40 && m.Inputs.Last()==Command.Exit,
                    "结算后打开菜单失败只能重试菜单，不能再开一轮");
        }
        foreach(Page first in new[]{Page.World,Page.Index,Page.Daily,Page.Tasks,Page.Levels})
        foreach(bool task in new[]{true,false})foreach(int points in new[]{200,300,500}){
            var m=new Model{StartingPage=first,FirstTask=task,MaxPoints=points,Remaining=2};
            Sim(m,awards);
            Require(!m.Inputs.Any(c=>c==Command.SelectRow||c==Command.Challenge||c==Command.StartBattle) &&
                    m.Result.Contains(points+"/500") && m.Inputs.Last()==Command.Exit,"只领奖、未满活跃度或勋礼顺序");
        }
        var already=new Model{Remaining=-1,SkipXP=true,SkipLevels=true};
        Sim(already,awards);
        Require(!already.Inputs.Any(c=>c==Command.Collect||c==Command.Gift||c==Command.Card),"奖励已领仍重复点击");
        Sim(new Model{Ended=true,SkipXP=true,SkipLevels=true},awards);
        foreach(var m in new[]{new Model{LostGuide=9},new Model{LostPass=9},new Model{LostTab=4},
            new Model{StuckClaim=true},new Model{StaleTasks=true},new Model{RejectExit=true}}){
            Sim(m,awards,true);
            Require(m.Collects<=4 && m.Inputs.Count(Model.OpensGuide)<=4 &&
                m.Inputs.Count(c=>c==Command.OpenPass)<=4 && m.Starts==0 &&
                (!m.StuckClaim || m.Collects==4) && (!m.StuckDaily || m.Inputs.Count(c=>c==Command.Card)==4),
                "超时重试次数或领取次数不正确");
        }
        var stop=new Model{LostGuide=4,Balance=144};
        Sim(stop,normal,true);
        Require(stop.Starts==1 && stop.Spent==40 && stop.Inputs.Count(Model.OpensGuide)==5 && stop.Collects==0,"重试耗尽时不得重复消耗");
        var w=new State(Page.World);
        Require(Driver.HoldMs(Phase.Training,Command.OpenGuide,w,w)>=3000 &&
                Driver.HoldMs(Phase.Pass,Command.OpenPass,w,w)>=3000 &&
                Driver.HoldMs(Phase.Return,Command.Back,new State(Page.Prep),w)>1500,"结算和菜单等待时间");
        var daily=new State(Page.Daily){Card=0,CardMask=1,Points=100};
        Require(Driver.HoldMs(Phase.Training,Command.Card,daily,daily)>=3500,"不能连点奖励");
        Console.WriteLine("通过  结算后图标未响应、任务页与等级页切换、连续弹窗、部分活跃度、只领奖与退出受阻");
    }
    static void DailyRewards(){
        var t=Target.All[0];
        var only=WithPass(t,0);
        var ready=new State(Page.Daily){Points=400,Gift=3,GiftMask=15,Alert=true};
        var transient=new State(Page.Daily){Points=-1,Gift=3,GiftMask=13};
        Require(ready.SameDailyTarget(transient) &&
            Driver.HoldMs(Phase.Training,Command.Gift,ready,transient)>=3500,
            "相同的 400 档仍可领时，不能因其他红点或总分变化误判为已领取");
        foreach(var stale in new[]{new State(Page.Daily){Points=400,Gift=3,GiftMask=7},
            new State(Page.Daily){Points=-1,Gift=2,GiftMask=7},new State(Page.Daily){Points=400},
            new State(Page.Daily){Card=1,CardMask=2,Gift=3,GiftMask=15},
            new State(Page.Received),new State(Page.Unknown),new State(Page.Blocked),
            new State(Page.Levels){Gift=3,GiftMask=15}}){
            Require(!ready.SameDailyTarget(stale),"已失效的礼盒坐标不得复用");
        }
        int n=0;
        foreach(int points in new[]{100,200,300,400,500})
        foreach(int missed in new[]{0,1,2})
        foreach(int flicker in new[]{0,1,3})
        foreach(bool uncertain in new[]{false,true}){
            var m=new Model{StartingPage=Page.Daily,Remaining=0,MaxPoints=points,LostGifts=missed,
                SkipDailyReads=flicker,AmbiguousGift=uncertain};
            Sim(m,only);
            Require(m.Inputs.Count(c=>c==Command.Gift)==1+missed && m.DailyReads==1+missed+flicker &&
                m.Starts==0 && m.Spent==0 && m.Result.Contains(points+"/500"),"礼盒漏点或进度抖动");
            n++;
        }
        var three=new Model{Remaining=3,MaxPoints=400,LostCards=2,LostGifts=1};
        Sim(three,only);
        Require(three.Inputs.Count(c=>c==Command.Card)==5 && three.Inputs.Count(c=>c==Command.Gift)==2 &&
            three.Result.Contains("400/500"),"任务到礼盒的重试流程");
        var gone=new Model{Remaining=0,RewardGone=true};
        Sim(gone,only);
        Require(!gone.Inputs.Contains(Command.Gift),"目标已消失时仍然点击");
        var blocked=new Model{Remaining=0,BlockGift=true};
        Sim(blocked,only,true);
        Require(!blocked.Inputs.Contains(Command.Gift),"出现确认框后不得点击");
        var stalledCard=new Model{StuckDaily=true,Partial=true};
        Sim(stalledCard,only);
        Require(stalledCard.Inputs.Count(c=>c==Command.Card)==4,"任务卡重试应有上限");
        var skipped=new Model{Remaining=0,SkipDailyReads=100,Partial=true};
        Sim(skipped,only);
        Require(skipped.DailyReads==6 && !skipped.Inputs.Contains(Command.Gift),"持续变化必须有界退出");
        var stuck=new Model{Remaining=0,LostGifts=100,MaxPoints=400,Partial=true};
        Sim(stuck,only);
        Require(stuck.Collects==2 && stuck.Exit==1 && stuck.Starts==0 && stuck.Inputs.Count(c=>c==Command.OpenGuide)==2,
            "400 档不响应时刷新指南、继续勋礼和退出，不进入副本");
        Require(stuck.Inputs.Count(c=>c==Command.Gift)==4,"最多四次");
        var staleReceipt=new Model{Remaining=0,StaleReceipt=true,Partial=true};
        Sim(staleReceipt,only);
        Require(staleReceipt.Inputs.Count(c=>c==Command.Gift)==1,"出现获得物品后不可重复领取同一礼盒");
        Console.WriteLine("通过  "+n+" 组各档礼盒重读、单次与两次漏点，另测任务卡、目标消失、确认框、重试上限与弹窗残留");
    }
    static void Assignments(){
        int scenarios=0;
        foreach(bool phone in new[]{true,false})
        foreach(int slot in new[]{0,1,2,3})
        foreach(bool receipt in new[]{true,false})
        foreach(bool credit in new[]{true,false})
        foreach(int budget in new[]{0,40})
        foreach(var back in new[]{Page.Daily,Page.Index,Page.Phone,Page.World}){
            var m=new Model{AssignmentReady=true,Remaining=0,MaxPoints=400,AssignmentReturn=back,
                HideCard=phone,AssignmentSlot=slot,NoReceipt=!receipt,WithoutCredit=!credit};
            Sim(m,new Plan(Target.All[0],budget));
            Require(m.AssignmentClicks==1 && m.Inputs.Contains(Command.OpenPhone)==phone &&
                m.Inputs.IndexOf(Command.ClaimAssignment)<m.Inputs.IndexOf(Command.Gift) &&
                m.Inputs.Contains(Command.Card)==credit && m.Result.Contains(credit?"500/500":"400/500") && m.Spent==budget,
                "委托领取、返回和实训顺序");
            scenarios++;
        }
        var p=new Plan(Target.All[0],0);
        foreach(var m in new[]{new Model{MaxPoints=400,Remaining=0},
            new Model{MaxPoints=400,Remaining=0,HideCard=true,HidePhone=true},
            new Model{MaxPoints=500,Remaining=0,AssignmentReady=true}}){
            Sim(m,p);
            Require(m.AssignmentClicks==0 && m.Inputs.Contains(Command.Gift) &&
              (m.MaxPoints<500 || !m.Inputs.Contains(Command.ToAssignment)),"无奖励或已满时的委托");
        }
        foreach(int ignored in new[]{1,2,3,4}){
            var lag=new Model{MaxPoints=400,Remaining=0,AssignmentReady=true,IgnoredAssignment=ignored};
            Sim(lag,p);
            Require(lag.AssignmentPresses==Math.Min(ignored+1,4) && lag.AssignmentClicks==(ignored<4?1:0) && lag.Inputs.Contains(Command.Gift) &&
                lag.Result.Contains(ignored<4?"500/500":"400/500"),"委托点击未生效时重试并继续");
        }
        var blocked=new Model{MaxPoints=400,Remaining=0,AssignmentReady=true,AssignmentBlocked=true};
        Sim(blocked,p,true);
        Require(blocked.AssignmentClicks==0 && blocked.Exit==0,"委托出现确认框必须停下");
        var preview=new Model{MaxPoints=400,Remaining=0,AssignmentReady=true};
        Sim(preview,new Plan(Target.All[0],0,true));
        Require(!preview.Inputs.Contains(Command.ToAssignment) && preview.AssignmentClicks==0,"检查模式不能收委托");
        Console.WriteLine("通过  "+scenarios+" 组委托位置、入口、奖励弹窗、返回路径、只领奖与战斗后收取");
    }
    static void PassExit(){
        var t=Target.All[0];
        foreach(int budget in new[]{0,40})foreach(bool noXP in new[]{false,true})
        foreach(bool noLevels in new[]{false,true}){
            var m=new Model{Balance=105,Remaining=-1,SkipXP=noXP,SkipLevels=noLevels,IgnorePassBack=true};
            Sim(m,WithPass(t,budget));
            Require(m.PassBacks==0 && m.Inputs.Last()==Command.Exit && m.ExitPage==Page.Levels,
                "勋礼页不响应 Esc 时仍须直接关闭");
        }
        var ended=new Model{Ended=true,SkipXP=true,SkipLevels=true,IgnorePassBack=true};
        Sim(ended,WithPass(t,0));
        Require(ended.PassBacks==0 && ended.ExitPage==Page.Ended,"本期已结束");
        foreach(int budget in new[]{0,40}){
            var check=new Model();
            Sim(check,WithPass(t,budget,true));
            Require(check.CloseRequests==0 && check.PassBacks==1 && check.Inputs.Last()==Command.Back,
                "检查结束只能返回，不能关闭游戏");
        }
        var refused=new Model{RejectExit=true,IgnorePassBack=true};
        Sim(refused,WithPass(t,0),true);
        Require(refused.PassBacks==0 && refused.CloseRequests==1 && refused.Exit==0 && refused.Result==null,
            "拒绝关闭不得强制退出或报告成功");
        foreach(var unsafeState in new[]{new State(Page.World),new State(Page.Tasks),new State(Page.Received),
            new State(Page.Blocked),new State(Page.Levels){ClaimX=1400,ClaimY=874},
            new State(Page.Levels){Alert=true},new State(Page.Levels){TaskAlert=true}})
            Require(!unsafeState.PassReadyForExit,"未核实的页面不能关闭游戏");
        Console.WriteLine("通过  勋礼页忽略 Esc、两页已领或未领、当期已结束、拒绝退出与检查模式保留游戏");
    }
    static void AutoBattle(){
        var t=Target.All[0];
        var plan=new Plan(t,-1);
        for(int missed=0;missed<=Flow.MaxAutoAttempts;missed++){
            var m=new Model{LostAuto=missed,Balance=252};
            Sim(m,plan,missed==Flow.MaxAutoAttempts);
            Require(m.Starts==1 && m.Spent==240 && m.ClickAuto==Math.Min(Flow.MaxAutoAttempts,missed+1),
                "每次只提交一次六连战，按钮未生效才重试");
        }
        var lit=new Model{Auto=true,Balance=252};
        Sim(lit,plan);
        Require(lit.ClickAuto==0 && lit.Starts==1,"已是金色时不可反向关闭");
        var dropped=new Model{Auto=true,AutoDropped=true,Balance=252};
        Sim(dropped,plan);
        Require(dropped.ClickAuto==1 && dropped.Starts==1,"金色持续变灰后重新开启，不可重复挑战");
        State off=new State(Page.Manual);
        Require(Driver.HoldMs(Phase.Combat,Command.EnableAuto,off,off)>=1600 &&
                Driver.HoldMs(Phase.Combat,Command.EnableAuto,off,new State(Page.Auto))==0,
                "只有连续灰色才能重试");
        Console.WriteLine("通过  六连战、已开启、漏点一次或两次、达到重试上限以及点击间隔");
    }
    static void Resume(){
        string dir=Path.Combine(Path.GetTempPath(),"RailDailyTest-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string run=Path.Combine(dir,"20261217-220043-246.log");
        string retry=Path.Combine(dir,"20261217-223400-000.log");
        try{
            var now=new DateTime(2026,12,17,23,0,0);
            File.WriteAllText(run,"22:00:43  v1.3  日常  霜风之径\n22:02:25  挑战成功，剩余 105 点。退出关卡\n22:02:51  已停止  超时");
            File.WriteAllText(retry,"22:34:00  v1.4  检查  霜风之径\n检查通过");
            Require(DailyResume.Find(dir,now)==PriorBattle.Settled && DailyResume.Find(dir,now.AddHours(4))==PriorBattle.Settled &&
                DailyResume.Find(dir,now.AddHours(5))==PriorBattle.None,"旧版结算后恢复与跨日逻辑");
            string header="22:00:43  v1.6  日常  霜风之径\n";
            File.WriteAllText(run,header+"22:01:00  开始挑战一次，等待战斗画面");
            Require(DailyResume.Find(dir,now)==PriorBattle.None,"尚未点击，不应视作提交");
            File.AppendAllText(run,"\n22:01:01  已经尝试提交挑战，请核实游戏内结算。请勿自动重跑。");
            Require(DailyResume.Find(dir,now)==PriorBattle.Unconfirmed,"旧版战斗中断后预选只领奖");
            File.WriteAllText(run,header+"22:01:01  已发送开始挑战点击");
            Require(DailyResume.Find(dir,now)==PriorBattle.Unconfirmed,"战斗中意外退出后预选只领奖");
            File.AppendAllText(run,"\n22:02:05  挑战成功，余额未读清。仅退出关卡，不再挑战");
            Require(DailyResume.Find(dir,now)==PriorBattle.Settled,"余额缺失时也能接续结算");
            File.WriteAllText(retry,"22:34:00  v1.4  日常  霜风之径\n22:35:00  本次未刷副本。游戏已退出。");
            Require(DailyResume.Find(dir,now)==PriorBattle.None,"顺利退出后不再提示未完成");
            File.WriteAllText(retry,header+"本轮仅检查每日实训\n实训 500/500。已按设置保留游戏。");
            Require(DailyResume.Find(dir,now)==PriorBattle.None,"保留游戏后不应误报待补领");
            File.WriteAllText(retry,header.TrimEnd()+"  ·  仅每日实训\n实训 500/500，领取任务卡 4 次，礼盒 1 次。本轮仅检查每日实训\n已按设置保留游戏。");
            Require(DailyResume.Find(dir,now)==PriorBattle.PendingPass,"旧版实训完成后补领勋礼");
            File.WriteAllText(retry,header+"实训待补领，400 档仍未确认。游戏已退出。");
            Require(DailyResume.Find(dir,now)==PriorBattle.PendingDaily,"已下线并且有遗漏，应默认只领奖");
            File.WriteAllText(retry,header+"已停止  400 档实训礼盒尝试 3 次仍未生效，可稍后选择只领奖继续。");
            Require(DailyResume.Find(dir,now)==PriorBattle.PendingDaily,"旧版 400 档中断记录");
            Console.WriteLine("通过  已结算记录、检查模式、完成记录和次日默认设置");
        }finally{File.Delete(run);File.Delete(retry);Directory.Delete(dir);}
    }
    static void Click(object item){
        var button=(Button)item;
        Require(button.IsEnabled,"无法点击 "+button.Name);
        button.RaiseEvent(new System.Windows.RoutedEventArgs(Button.ClickEvent));
    }
    static void PickerChecks(System.Windows.FrameworkElement ui){
        var kinds=(System.Windows.Controls.Primitives.UniformGrid)ui.FindName("Kinds");
        var filters=(System.Windows.Controls.Primitives.UniformGrid)ui.FindName("Filters");
        var results=(StackPanel)ui.FindName("Results");
        var back=(Button)ui.FindName("GoBack");
        var selected=(Button)ui.FindName("Dungeon");
        var power=(ComboBox)ui.FindName("Power");
        var search=(TextBox)ui.FindName("Search");
        var start=(Button)ui.FindName("Start");
        var check=(Button)ui.FindName("Check");
        bool available=start.IsEnabled;
        int[] counts={17,15,15,20,29,10},units={40,10,40,10,30,30},limits={6,24,6,24,8,3};
        Require(kinds.Children.Count==6 && power.Items.Count==8 && selected.Content==Target.All[0],"初始选择");
        Require(Target.Get("回忆之蕾·绘世学院").Filter=="角色经验" && Target.Get("藏珍之蕾·鸽川区").Filter=="信用点" &&
            Target.Get("以太之蕾·鸽川区").Filter=="光锥经验","二相乐园地图与材料对应");
        var seen=new HashSet<string>();
        for(int i=0;i<counts.Length;i++){
            var kind=FarmKind.All[i];
            var button=(Button)kinds.Children[i];
            Require(button.Tag==kind && kind.Unit==units[i] && kind.Max==limits[i],"一级分类及单价 "+kind.Label);
            var previous=power.SelectedItem;
            Click(button);
            Require(results.Children.Count==counts[i] && filters.Children.Count==kind.Filters.Length+1,"二级目标数量 "+kind.Label);
            int filtered=0;
            for(int f=1;f<filters.Children.Count;f++){
                Click(filters.Children[f]);
                Require(results.Children.Count>0 && results.Children.Cast<Button>().All(b=>((Target)b.Tag).Filter==kind.Filters[f-1]),"筛选结果");
                filtered+=results.Children.Count;
            }
            Require(kind.Filters.Length==0 || filtered==counts[i],"筛选覆盖全部目标");
            search.Text="不存在的关卡";
            Require(results.Children.Count==0,"无结果时不得保留旧项");
            Click(back);
            Require(power.SelectedItem==previous,"取消选择改变了原计划");
            for(int j=0;j<counts[i];j++){
                Click(button);
                Require(results.Children.Count==counts[i] && search.Text=="","二级页必须重置筛选");
                var entry=(Button)results.Children[j];
                var target=(Target)entry.Tag;
                Require(target.Kind==kind && seen.Add(target.Key) && Target.Get(target.Key)==target &&
                    target.Matches(target.Title) && target.Matches(target.Name) && target.Matches(target.Map),"目录重复或搜索失败 "+target.Key);
                int images=kind==FarmKind.Relic || kind==FarmKind.Planar?2:kind==FarmKind.Trace?3:
                    kind==FarmKind.Gold?(target.Filter=="角色经验"?2:target.Filter=="光锥经验"?3:1):1;
                Require(target.Drops.Length==images,"主掉落数量不符 "+target.Key);
                var parts=target.Title.Split('/');
                for(int p=0;p<images;p++){
                    var drop=target.Drops[p];
                    Require(drop.Name.EndsWith(parts[p].Split('·').Last().Trim(),StringComparison.Ordinal)
                        && target.Matches(drop.Name),"图标顺序或全名搜索错误 "+target.Key);
                    Require(drop.Picture.PixelWidth>=80 && drop.Picture.IsFrozen,"图标读取失败 "+drop.Name);
                }
                Click(entry);
                Require(selected.Content==target && power.Items.Count==limits[i]+2 && ((Plan)power.SelectedItem).T==target,"选择没有切换目标");
                for(int k=0;k<power.Items.Count;k++){
                    var p=(Plan)power.Items[k];
                    int budget=k==0?-1:k==limits[i]+1?0:k*units[i];
                    Require(p.T==target && p.Budget==budget && p.CanRun==(kind.CanFarm||budget==0),"用量不符 "+target.Key);
                }
                power.SelectedIndex=1;
                Require(start.IsEnabled==(available && kind.CanFarm) && check.IsEnabled==start.IsEnabled,"未适配副本可运行");
                power.SelectedIndex=power.Items.Count-1;
                Require(start.IsEnabled==available && check.IsEnabled==available && ((Plan)power.SelectedItem).Limit==0,"只领奖应可用");
                power.SelectedIndex=0;
            }
        }
        Require(seen.Count==Target.All.Length,"目录未完全覆盖");
        Click(kinds.Children[1]);search.Text="漫游指南 绘世";
        Require(results.Children.Count==1,"跨字段搜索角色经验");
        Click(results.Children[0]);power.SelectedIndex=2;
        Require(((Plan)power.SelectedItem).Budget==20 && ((Plan)power.SelectedItem).Runs(20)==2,"经验本 20 点应为 2 次");
        Click(kinds.Children[3]);search.Text="绒绒号典藏版合集";
        Require(results.Children.Count==1,"欢愉行迹材料全名");
        Click(ui.FindName("ClearSearch"));search.Text="银河沙盘";
        Require(results.Children.Count==1,"行迹材料按高品质名搜索");
        Click(results.Children[0]);
        Require(((Plan)power.SelectedItem).Budget==20 && ((Target)selected.Content).Map=="海原电视塔","同单价切换目标");
        power.SelectedIndex=12;
        Click(kinds.Children[0]);search.Text="翔鹰";Click(results.Children[0]);
        Require(((Plan)power.SelectedItem).Budget==120,"切换副本应保持合法预算");
        Click(kinds.Children[5]);Click(results.Children[0]);
        Require(((Plan)power.SelectedItem).Budget==90,"周本上限应截到 90");
        power.SelectedIndex=1;
        Click(kinds.Children[0]);Click(results.Children[0]);
        Require(((Plan)power.SelectedItem).Budget==0,"不足单次消耗不能自动提高上限");
        Click(selected);
        Require(results.Children.Count==17,"当前目标应能重新选择");
        Click(back);
        RailApp.FitView(ui,new System.Windows.Size(1280,672));
        ui.Measure(new System.Windows.Size(1280,672));
        Require(ui.DesiredSize.Height<=617 && ui.DesiredSize.Width<=600,"小屏或高缩放下底部操作应完整显示");
        Console.WriteLine("通过  六类 106 个目标逐条选择、搜索、筛选、返回、旧设置兼容、预算联动、预览限制和小屏尺寸");
    }
    static void Logic(){
        Require(Target.All.Select(t=>t.Key).Distinct().Count()==Target.All.Length,"重复副本");
        var frost=Target.All.First();
        foreach(Target t in Target.All){
            Require(t.Unit*t.Max==(t.Kind==FarmKind.Weekly?90:240),"上限错误");
            foreach(var v in Enumerable.Range(-1,t.Max+2)){
                var p=new Plan(t,v<0?-1:v*t.Unit);
                for(int a=0;a<=300;a++){
                    cases++;
                    int n=p.Runs(a);
                    Require(n==Math.Min(v<0?t.Max:v,a/t.Unit) && n*t.Unit<=a && n*t.Unit<=p.Limit,"预算计算");
                }
            }
            if(!t.Kind.CanFarm){
                foreach(bool check in new[]{false,true}){
                    var m=new Model();
                    m.Plan=new Plan(t,-1,check);
                    bool rejected=false;
                    try{new Flow(m.Plan,m).Run();}catch(InvalidOperationException err){rejected=err.Message.Contains("预览");}
                    Require(rejected && m.Inputs.Count==0 && m.Starts==0,"仅预览的副本不应操作游戏");
                    Sim(new Model(),new Plan(t,0,check));
                }
                continue;
            }
            Sim(new Model{FromTrain=true,Monthly=true,FromIndex=true,Balance=300},new Plan(t,-1));
            Sim(new Model{FromIndex=true,Count=t.Max,Balance=140,Auto=true},new Plan(t,t.Unit));
            Sim(new Model{SkipXP=true,Auto=true},new Plan(t,-1));
            Sim(new Model{SkipLevels=true},new Plan(t,-1,true));
        }
        Sim(new Model{Balance=39,SkipLevels=true},new Plan(frost,-1));
        Sim(new Model{Balance=0,SkipXP=true,SkipLevels=true},new Plan(frost,-1));
        Sim(new Model{FromIndex=true},new Plan(frost,0));
        foreach(var m in new[]{new Model{StaleBalance=true},new Model{BadMap=true},new Model{Fail=true},new Model{WrongPower=true},
            new Model{WrongAmount=true},new Model{Unchanged=true},new Model{BlockReward=true}})
            Sim(m,WithPass(frost,-1),true);
        Sim(new Model{FromTrain=true,Monthly=true},new Plan(frost,-1,true),true);
        foreach(bool hidden in new[]{false,true}){
            var retry=new Model{StartingPage=Page.Index,NeedLeftScroll=true,UnreadableIndex=hidden,Balance=133};
            Sim(retry,new Plan(frost,40));
            Require(retry.Inputs.Take(2).SequenceEqual(new[]{Command.SearchDown,Command.SelectCategory}) &&
                    retry.Spent==40,"生存索引重试须先向下找侵蚀隧洞，不能按 F3 关闭指南");
        }
        var fromDaily=new Model{StartingPage=Page.Daily};
        Sim(fromDaily,new Plan(frost,40));
        Require(fromDaily.Inputs.First()==Command.ToIndex,"从实训页直接切到生存索引");
        var rewards=new Model{StartingPage=Page.Index};
        Sim(rewards,new Plan(frost,0));
        Require(rewards.Inputs.First()==Command.ToDaily,"只领奖应切回实训页");
        var missing=new Model{StartingPage=Page.Index,NeedLeftScroll=true,UnreadableIndex=true,UnreadableList=true};
        Sim(missing,new Plan(frost,40),true);
        Require(!missing.Inputs.Contains(Command.SelectRow) && missing.Starts==0,"未读到体力不能进入副本");
        var inspection=new Model{StartingPage=Page.Index,NeedLeftScroll=true,FromIndex=true,Balance=133};
        Sim(inspection,WithPass(frost,40,true));
        Require(inspection.Starts==0 && inspection.Spent==0 && inspection.Inputs.Contains(Command.SearchDown),"菜单检查没有验证到目标");
        Console.WriteLine("通过  "+Target.All.Length+" 个目标，"+cases+" 组预算，"+simulations+" 条模拟流程");
    }
    static void BattleScreens(Bitmap source,Page expected){
        using(var hidden=new Bitmap(source)){
            using(var g=Graphics.FromImage(hidden))g.FillRectangle(Brushes.Black,80,5,75,31);
            foreach(int width in new[]{1280,1707,1920,2560}){
                using(var physical=new Bitmap(hidden,width,(int)Math.Round(width/1.6)))
                using(var b=new Bitmap(physical,1707,1067)){
                    var state=ScreenReader.Read(b,Target.All[0],Phase.Combat);
                    Require(state.Page==expected,"波次被遮挡 "+width+" 期望 "+expected+"，实际 "+state);
                }
            }
            if(expected!=Page.Manual)return;
            // Brighten the scene behind the unlit icon. Its outline stays grey.
            using(var bright=new Bitmap(hidden)){
                for(int x=1547;x<=1583;x++)for(int y=31;y<=52;y++){
                    var c=bright.GetPixel(x,y);
                    int l=(c.R+c.G+c.B)/3;
                    int v=Math.Min(174,82+(l*3)/5);
                    bright.SetPixel(x,y,Color.FromArgb(v,v,v));
                }
                Require(ScreenReader.Read(bright,Target.All[0],Phase.Combat).Page==Page.Manual,
                        "较亮背景下仍应识别灰色轮廓");
            }
            foreach(var rect in new[]{new Rectangle(1642,29,25,26),new Rectangle(47,6,37,30),
                                      new Rectangle(1547,31,37,22),new Rectangle(1554,31,22,22)}){
                using(var b=new Bitmap(hidden)){
                    using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Gray,rect);
                    Require(ScreenReader.Read(b,Target.All[0],Phase.Combat).Page==Page.Unknown,
                            "缺少暂停、旗帜或开关轮廓不应点击 "+rect);
                }
            }
        }
    }
    static void Screens(string path){
        var t=Target.All[0];
        int total=0;
        foreach(string name in new[]{"hud1","hud2","hud3","daily1","daily2","index1","index2","hover","hover2","prep1","prep6","prep6b","team","off","on2","on8","won"}){
            using(var b=new Bitmap(Path.Combine(path,name+".png"))){
                Phase phase=name.StartsWith("hud")?Phase.Login:name.StartsWith("daily")?Phase.Training:
                    name.StartsWith("prep")||name=="team"?Phase.Prepare:name.StartsWith("index")||name.StartsWith("hover")?Phase.Guide:Phase.Combat;
                State s=ScreenReader.Read(b,t,phase);
                Page expected=phase==Phase.Login?Page.World:phase==Phase.Training?Page.Daily:
                    phase==Phase.Guide?(name=="index1"||name=="hover"?Page.List:Page.Entry):
                    phase==Phase.Prepare?(name=="team"?Page.Team:Page.Prep):name=="off"?Page.Manual:name=="won"?Page.Success:Page.Auto;
                Require(s.Page==expected,name+" "+s);
                if(s.Page==Page.World)Require(s.PassButton==ScreenReader.PassIcon,"勋礼图标未识别 "+name);
                if(s.Page==Page.Auto || s.Page==Page.Manual)BattleScreens(b,s.Page);
                else if(phase!=Phase.Combat){
                    var other=ScreenReader.Read(b,t,Phase.Combat);
                    Require(other.Page!=Page.Manual && other.Page!=Page.Auto,"非战斗页不能操作开关 "+name);
                }
                if(s.Page==Page.Daily)Require(s.Card==0 && s.Gift==-1 && s.Points==0,"卡片或礼盒错误");
                if(name=="daily1"){
                    using(var noTasks=new Bitmap(b)){
                        using(var g=Graphics.FromImage(noTasks))g.FillRectangle(Brushes.Black,235,746,590,88);
                        var card=ScreenReader.Read(noTasks,t,Phase.Training);
                        Require(card.Page==Page.Daily && card.AssignmentCard==2,"实训第 3 张委托卡和同列前往");
                        using(var g=Graphics.FromImage(noTasks))g.FillRectangle(Brushes.Black,834,746,265,88);
                        Require(ScreenReader.Read(noTasks,t,Phase.Training).AssignmentCard<0,
                                "禁止使用旁边其他任务的前往按钮");
                    }
                }
                if(name=="index1"||name=="daily1"){
                    Page startup=ScreenReader.Read(b,t,Phase.Login).Page;
                    Require(startup==(name=="index1"?Page.Index:Page.Daily),"重试时未认出当前指南 "+name);
                }
                if(s.Page==Page.Prep){
                    Require(s.Power==300 && s.Runs==(name=="prep1"?1:6) && s.Cost==40*s.Runs && s.Refill && s.Plus==(s.Runs==1),"费用错误");
                    Require(ScreenReader.Read(b,Target.All[1],phase).Page!=Page.Prep,"误认错误副本");
                }
                if(name=="prep1" || name=="prep6" || name=="team"){
                    foreach(int width in new[]{1280,1920,2560})
                    using(var resized=new Bitmap(b,width,width*5/8))
                    using(var normalized=new Bitmap(resized,1707,1067)){
                        var view=ScreenReader.Read(normalized,t,Phase.Prepare);
                        Require(view.Page==s.Page && view.Cost==s.Cost && view.Runs==s.Runs &&
                                view.Power==s.Power && view.Plus==s.Plus,name+" 重采样 "+width+" "+view);
                    }
                    if(name=="prep1"){
                        using(var covered=new Bitmap(b)){
                            using(var g=Graphics.FromImage(covered))g.FillRectangle(Brushes.White,1223,949,41,40);
                            var missing=ScreenReader.Read(covered,t,Phase.Prepare);
                            Require(missing.Page==Page.Unknown && missing.IncompletePrep && missing.Cost<0 &&
                                    missing.Runs==1 && !missing.Plus,"不能按次数猜测费用");
                            using(var six=new Bitmap(Path.Combine(path,"prep6.png")))
                            using(var g=Graphics.FromImage(covered)){
                                var price=new Rectangle(1207,950,64,39);
                                g.DrawImage(six,price,price,GraphicsUnit.Pixel);
                            }
                            var mismatch=ScreenReader.Read(covered,t,Phase.Prepare);
                            Require(mismatch.Page==Page.Unknown && mismatch.Runs==1 && mismatch.Cost==240 &&
                                    !mismatch.Plus,"费用与次数不一致不得进入调次");
                        }
                    }
                }
                if(s.Page==Page.Success)Require(s.Power==60 && s.Runs==6,"结算错误");
                if(name=="index1"||name=="index2"){
                    var choices=name=="index1"?Target.All.Skip(1).Take(4):Target.All.Skip(14).Take(3);
                    int previous=0;
                    foreach(var c in choices){
                        var row=ScreenReader.Read(b,c,phase);
                        Require(row.Page==Page.Entry && row.Y>previous && row.Cost==40 && row.Info==c.Key,"列表错误 "+c.Name);
                        previous=row.Y;
                    }
                }
                Console.WriteLine("通过  "+name+"  "+s);total++;
            }
        }
        Console.WriteLine("通过  "+total+" 张脱敏游戏样本。");
    }
    static void AssignmentScreens(){
        Target t=Target.All[0];
        using(var b=new Bitmap(1707,1067))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("Microsoft YaHei UI",24,FontStyle.Bold,GraphicsUnit.Pixel)){
            var bg=Color.FromArgb(30,34,48);
            g.Clear(bg);
            g.FillRectangle(Brushes.White,1165,843,325,67);
            g.DrawString("领取奖励",font,Brushes.Black,1281,860);
            Require(ScreenReader.Read(b,t,Phase.Training).Page==Page.Unknown,"孤立领取按钮不能作为委托页");
            g.DrawString("委托",font,Brushes.Gold,95,41);
            g.DrawString("每小时奖励",font,Brushes.White,532,463);
            var a=ScreenReader.Read(b,t,Phase.Training);
            Require(a.Page==Page.Assignment && a.ClaimX>1250 && a.ClaimX<1430 && a.ClaimY>850 && a.ClaimY<909,"识别委托奖励");
            g.DrawString("是否消耗星琼",font,Brushes.White,719,520);
            Require(ScreenReader.Read(b,t,Phase.Training).Page==Page.Blocked,"消耗确认优先于委托");
            g.Clear(bg);
            g.DrawString("委托",font,Brushes.Gold,95,41);
            g.DrawString("委托派遣中",font,Brushes.White,1171,870);
            g.DrawString("更换委托",font,Brushes.White,271,884);
            var pending=ScreenReader.Read(b,t,Phase.Training);
            Require(pending.Page==Page.Assignment && pending.ClaimX<0 && !a.SameAssignmentControl(pending),
                    "派遣中或更换委托不能点击");
            g.Clear(bg);
            g.DrawString("委托报告",font,Brushes.Gold,797,240);
            g.DrawString("点击空白处关闭",font,Brushes.White,762,786);
            Require(ScreenReader.Read(b,t,Phase.Training).Page==Page.Received,"识别委托报告");
            g.Clear(bg);
            int k=0;
            foreach(var label in new[]{"商店","好友","成就","角色","背包","委托","智库","合成"}){
                g.DrawString(label,font,Brushes.White,1020+(k%4)*152,380+(k/4)*140);
                k++;
            }
            var phone=ScreenReader.Read(b,t,Phase.Training);
            Require(phone.Page==Page.Phone && Math.Abs(phone.ClaimX-1200)<18 && Math.Abs(phone.ClaimY-496)<15,
                    "手机委托入口");
            g.DrawString("星际和平指南",font,Brushes.White,1010,663);
            g.DrawString("无名勋礼",font,Brushes.White,1325,663);
            var apps=ScreenReader.Read(b,t,Phase.Guide);
            Require(apps.Page==Page.Phone && Math.Abs(apps.GuideButton.X-1082)<20 &&
                    Math.Abs(apps.PassButton.X-1375)<20 && ScreenReader.Read(b,t,Phase.Pass).Page==Page.Phone,
                    "手机菜单必须认出独立的指南和勋礼入口");
            g.Clear(bg);
            g.DrawString("跃迁",font,Brushes.Gold,95,46);
            Require(ScreenReader.Read(b,t,Phase.Login).Page==Page.Unknown,"孤立标题不能作为跃迁页处理");
            g.DrawString("跃迁10次",font,Brushes.White,1383,938);
            Require(ScreenReader.Read(b,t,Phase.Login).Page==Page.Warp,"已打开的跃迁页");
            g.DrawString("是否消耗星琼",font,Brushes.White,719,520);
            Require(ScreenReader.Read(b,t,Phase.Pass).Page==Page.Blocked,"跃迁确认框优先于菜单返回");
            Console.WriteLine("通过  委托页、领取按钮、非委托页、派遣中、确认弹窗、跃迁及手机菜单图片");
        }
    }
    static void MockScreens(){
        Target t=Target.All[0];
        using(var b=new Bitmap(1707,1067))
        using(var g=Graphics.FromImage(b))
        using(var font=new Font("Microsoft YaHei UI",24,FontStyle.Bold,GraphicsUnit.Pixel)){
            g.Clear(Color.FromArgb(30,34,48));
            foreach(Phase p in Enum.GetValues(typeof(Phase)))Require(ScreenReader.Read(b,t,p).Page==Page.Unknown,"黑屏误识别");
            using(var n=new Font("Microsoft YaHei UI",18,FontStyle.Bold,GraphicsUnit.Pixel)){
                g.DrawString("315/300",n,Brushes.White,1456,55);
                Require(ScreenReader.Power(b)==315,"超过自然恢复上限的余额应保留原值");
                g.Clear(Color.FromArgb(30,34,48));
                g.DrawString("0/12",n,Brushes.White,1480,55);
                Require(ScreenReader.Power(b)==-1,"不能把沉浸器数量当成开拓力");
                g.DrawString("133/300",n,Brushes.White,1308,55);
                Require(ScreenReader.Power(b)==133,"饰品提取页三栏布局未读出体力");
                g.Clear(Color.FromArgb(30,34,48));
                g.DrawString("133/300",n,Brushes.White,1308,55);
                g.DrawString("233/300",n,Brushes.White,1456,55);
                Require(ScreenReader.Power(b)==-1,"体力数字相互冲突时必须停止");
                g.Clear(Color.FromArgb(30,34,48));
            }
            g.DrawString("是否使用燃料补充开拓力",font,Brushes.White,670,475);
            Require(ScreenReader.Read(b,t,Phase.Prepare).Page==Page.Blocked,"补充体力误识别");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("无名勋礼",font,Brushes.Gold,94,37);g.DrawString("任务",font,Brushes.White,94,69);
            g.DrawString("本周任务",font,Brushes.White,146,363);g.FillRectangle(Brushes.White,812,101,82,5);
            g.FillRectangle(Brushes.Gold,1270,835,300,57);
            g.DrawString("一键领取",font,Brushes.Black,1380,847);
            State xp=ScreenReader.Read(b,t,Phase.Pass);
            Require(xp.Page==Page.Tasks && xp.ClaimX>1370 && xp.ClaimY>845,"模拟勋礼任务页识别失败 "+xp.Token);
            g.FillRectangle(Brushes.Gold,1270,835,300,57);g.DrawString("购买等级",font,Brushes.Black,1380,847);
            Require(ScreenReader.Read(b,t,Phase.Pass).ClaimX<0,"误点购买按钮");
            g.FillEllipse(Brushes.Red,864,36,18,18);
            Require(ScreenReader.Read(b,t,Phase.Pass).Page==Page.Unknown,"红点未消失时不能报成功");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("列车补给凭证",font,Brushes.Gold,716,230);
            g.DrawString("点击领取今日补给",font,Brushes.White,728,830);
            Require(ScreenReader.Read(b,t,Phase.Login).Page==Page.Monthly,"模拟月卡识别失败");
            g.DrawString("续费购买",font,Brushes.White,780,483);
            Require(ScreenReader.ReadWithContext(b,t,Phase.Login,true).Page==Page.Blocked,"含续费确认时不能点击");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("点击空白处关闭",font,Brushes.White,762,786);
            Require(ScreenReader.Read(b,t,Phase.Login).Page==Page.Unknown,"无来源的关闭提示不能点击");
            Require(ScreenReader.ReadWithContext(b,t,Phase.Login,true).Page==Page.Received,"月卡后的无标题奖励提示");
            Require(ScreenReader.ReadWithContext(b,t,Phase.Pass,true).Page==Page.Unknown,"不可把勋礼画面当月卡处理");
            g.DrawString("自选奖励",font,Brushes.White,807,245);
            Require(ScreenReader.ReadWithContext(b,t,Phase.Login,true).Page==Page.Blocked,"月卡后自选弹窗不能点");
            g.Clear(Color.FromArgb(30,34,48));
            Require(ScreenReader.ReadWithContext(b,t,Phase.Login,true).Page==Page.Unknown,"月卡后黑屏不能点击");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("勋礼等级提升",font,Brushes.Gold,770,214);
            g.DrawString("点击空白处继续",font,Brushes.White,762,786);
            Require(ScreenReader.Read(b,t,Phase.Pass).Page==Page.LevelUp,"升级提示识别");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("获得物品",font,Brushes.Gold,799,260);
            g.DrawString("点击空白处关闭",font,Brushes.White,762,786);
            foreach(var phase in new[]{Phase.Training,Phase.Pass})
                Require(ScreenReader.Read(b,t,phase).Page==Page.Received,"实训或勋礼奖励弹窗识别");
            g.DrawString("自选奖励",font,Brushes.White,760,453);
            Require(ScreenReader.Read(b,t,Phase.Pass).Page==Page.Blocked,"不允许自动处理自选奖励");
            g.Clear(Color.FromArgb(30,34,48));
            g.DrawString("是否退出游戏",font,Brushes.White,770,435);
            g.FillRectangle(Brushes.White,459,643,280,58);
            g.FillRectangle(Brushes.White,949,643,280,58);
            g.DrawString("取消",font,Brushes.Black,574,656);
            g.DrawString("确认",font,Brushes.Black,1064,656);
            var confirm=ScreenReader.Read(b,t,Phase.Closing);
            Require(confirm.Page==Page.ExitPrompt && confirm.X>960 && confirm.X<1220 && confirm.Y>645 && confirm.Y<700,"退出游戏确认识别");
            Require(ScreenReader.Read(b,t,Phase.Training).Page==Page.Blocked,"非关闭阶段遇退出提示必须停止");
            g.FillRectangle(Brushes.Black,450,623,310,98);
            Require(ScreenReader.Read(b,t,Phase.Closing).Page==Page.Unknown,"缺少取消按钮不能点确认");
            g.DrawString("取消",font,Brushes.White,574,656);
            g.DrawString("是否消耗星琼",font,Brushes.White,761,505);
            Require(ScreenReader.Read(b,t,Phase.Closing).Page==Page.Unknown,"非退出游戏确认框");
            Console.WriteLine("通过  领奖与勋礼升级提示、自选奖励拦截以及退出确认框的正反样本");
        }
        Console.WriteLine("通过  模拟黑屏、补给、月卡、勋礼、购买和残留红点");
    }
    static void Handoff(){
        using(var b=new Bitmap(1707,1067))
        using(var g=Graphics.FromImage(b))
        using(var pen=new Pen(Color.White,3)){
            var s=new State(Page.Daily);
            ScreenReader.LocateGuideClose(b,s);
            Require(s.CloseX<0,"空白不能当关闭按钮");
            g.DrawLine(pen,1639,52,1671,84);g.DrawLine(pen,1639,84,1671,52);
            ScreenReader.LocateGuideClose(b,s);
            Require(Math.Abs(s.CloseX-1655)<4 && Math.Abs(s.CloseY-68)<4,"指南关闭按钮");
        }
        foreach(var page in new[]{Page.World,Page.Daily,Page.Levels}){
            var m=new Model{StartingPage=page,Plan=WithPass(Target.All[0],0),Remaining=-1};
            new Flow(m.Plan,m,true).Run();
            Require(m.Exit==1 && m.Collects==2 && !m.Inputs.Contains(Command.OpenGuide) &&
                (page!=Page.World || m.Inputs.First()==Command.OpenPass),"续领勋礼");
        }
        foreach(int missed in new[]{0,2,3}){
            var m=new Model{ShowClose=true,IgnoreClose=missed,Remaining=-1};
            Sim(m,WithPass(Target.All[0],0));
            Require(m.Inputs.Contains(Command.CloseGuide) && m.Inputs.Contains(Command.OpenPass) &&
                m.Inputs.Contains(Command.ScanBack)==(missed==3),"实训退出后接勋礼");
        }
        Console.WriteLine("通过  关闭按钮、按键失效、直接续领勋礼与下线");
    }
    static void TeamRecheck(string folder){
        State team=new State(Page.Team,"沿用当前已选队伍");
        State miss=new State(Page.Unknown);
        if(folder!=null){
            using(var raw=new Bitmap(Path.Combine(folder,"team.png")))
            using(var native=new Bitmap(raw,2560,1600))
            using(var scaled=new Bitmap(native,1707,1067)){
                var target=Target.All[0];
                team=ScreenReader.Read(raw,target,Phase.Prepare);
                Require(team.Page==Page.Team && ScreenReader.Read(scaled,target,Phase.Prepare).Page==Page.Team,
                        "配队页原图与缩放图");
                using(var g=Graphics.FromImage(scaled))g.FillRectangle(Brushes.White,1420,946,147,47);
                miss=ScreenReader.Read(scaled,target,Phase.Prepare);
                Require(miss.Page==Page.Unknown && miss.Info.Contains("开始挑战"),"按钮文字被遮挡时不能点击");
                using(var prep=new Bitmap(Path.Combine(folder,"prep6.png")))
                    Require(ScreenReader.Read(prep,target,Phase.Prepare).Page==Page.Prep,"不能将挑战设置当成配队");
            }
        }
        var frames=new Queue<State>(new[]{miss,team,miss,team,team});
        Driver.ConfirmTeam(team,()=>frames.Dequeue(),()=>{},s=>{});
        Require(frames.Count==0,"遇到模糊帧后必须等到连续两次识别成功");
        foreach(var other in new[]{new State(Page.Blocked),new State(Page.Prep),new State(Page.World),miss}){
            int reads=0;bool rejected=false;
            try{Driver.ConfirmTeam(team,()=>{reads++;return other;},()=>{},s=>{});}
            catch(InvalidOperationException){rejected=true;}
            Require(rejected && reads==(other==miss?18:other.Page==Page.Blocked?1:2),"未知画面或切页后不得提交");
        }
        var model=new Model{Balance=300};
        Sim(model,new Plan(Target.All[0],-1));
        Require(model.Starts==1 && model.Spent==240,"六连战只允许一次提交");
        Console.WriteLine("通过  配队复核、瞬时遮挡、持续模糊、换页与弹窗拦截、六连战单次提交");
    }
    static void RetryChecks(){
        foreach(Command action in Enum.GetValues(typeof(Command))){
            var source=action==Command.OpenGuide || action==Command.OpenPass?
                new State(Page.World){GuideButton=ScreenReader.GuideIcon,PassButton=ScreenReader.PassIcon}:
                action==Command.Leave?new State(Page.Success){X=635,Y=973}:
                new State(action==Command.StartBattle?Page.Team:Page.Entry,"same");
            var queue=new Queue<State>(new[]{new State(Page.Unknown),source,new State(Page.Unknown),source,source});
            Driver.ConfirmFrame(source,action,()=>queue.Dequeue(),()=>{},msg=>{});
            Require(queue.Count==0,"丢帧后未连续复核 "+action);
        }
        var retry=new Model{Balance=300,LostCategory=3,LostTeam=3,LostRow=3,LostPlus=3,LostAuto=3,LostLeave=3,LostClaim=3,LostPass=3,LostGuide=3,LostTab=3,LostGifts=3};
        Sim(retry,WithPass(Target.All[0],-1));
        Require(retry.Starts==1 && retry.Inputs.Count(c=>c==Command.Challenge)==4 && retry.Exit==1,"前三次漏点后恢复，挑战只提交一次");
        var m=new Model{Balance=300,LostCategory=1,LostRow=1,LostPlus=2,LostAuto=3,SkippedAuto=4,
            LostLeave=1,LostClaim=2,BadSettlement=2};
        Sim(m,WithPass(Target.All[0],-1));
        Require(m.Starts==1 && m.ClickAuto==4 && m.Spent==240 && m.Exit==1 &&
            m.Inputs.Count(c=>c==Command.Leave)==2 && m.Inputs.Count(c=>c==Command.Collect)==4,
            "丢帧及漏点后应继续收尾，不重复提交");
        Console.WriteLine("通过  复核抖动、分类与选行漏点、调整次数、忽略未发送输入、自动战斗、结算、勋礼与退出");
    }
    static void SettlementFlow(){
        var t=Target.All[0];var claims=WithPass(t,0);var farm=WithPass(t,-1);
        foreach(var next in new[]{Page.Prep,Page.Index,Page.Daily,Page.World}){
            var m=new Model{StartingPage=Page.Success,LostLeave=1,AfterLeave=next,NoPowerAtEnd=true};
            Sim(m,claims);
            Require(m.Inputs.Take(2).All(x=>x==Command.Leave) && m.Starts==0 && m.Spent==0 &&
                m.Inputs.Count(x=>x==Command.Leave)==2 && m.Exit==1,"只领奖未能从成功页接续");
            if(next==Page.Index || next==Page.Daily)Require(!m.Inputs.Contains(Command.OpenGuide),"重复打开指南");
        }
        var prep=new Model{StartingPage=Page.Prep};
        Sim(prep,claims);
        Require(prep.Inputs.First()==Command.Back && prep.Starts==0,"只领奖从设置返回");
        var ended=new Model{StartingPage=Page.Ended,Ended=true,Remaining=-1,SkipXP=true,SkipLevels=true,Plan=claims};
        new Flow(ended.Plan,ended,true).Run();
        Require(ended.Exit==1 && ended.Inputs.Count==1,"期末续领应复核后下线");
        var missing=new Model{Balance=192,NoPowerAtEnd=true,LostLeave=2};
        Sim(missing,farm);
        Require(missing.Starts==1 && missing.Inputs.Count(x=>x==Command.Leave)==3 &&
            missing.Result.Contains("实际余额未读清") && !missing.Result.Contains("消耗 160"),"余额漏读时的实际消耗声明");
        foreach(var mode in new[]{farm,WithPass(t,0,true),WithPass(t,40,true)}){
            var m=new Model{StartingPage=Page.Success};Sim(m,mode,true);
            Require(m.Inputs.Count==0,"普通挑战或检查不得从结算页操作");
        }
        foreach(var bad in new[]{new Model{WrongPower=true},new Model{WrongRuns=true},new Model{NoLeftButton=true}}){
            Sim(bad,farm,true);
            Require(bad.Starts==1 && !bad.Inputs.Contains(Command.Leave),"结算矛盾或无按钮不应离开");
        }
        var stuck=new Model{LostLeave=9};Sim(stuck,farm,true);
        Require(stuck.Inputs.Count(x=>x==Command.Leave)==4 && stuck.Starts==1,"退出重试必须有上限");
        var state=new State(Page.Success){X=635,Y=974,Power=33,Runs=4};
        Require(state.MatchesAction(new State(Page.Success){X=635,Y=973},Command.Leave) &&
            !state.MatchesAction(new State(Page.Success){X=1072,Y=974},Command.Leave) &&
            !state.MatchesAction(new State(Page.Success){X=635,Y=974,Runs=6},Command.Leave) &&
            !state.MatchesAction(new State(Page.Prep),Command.Leave),"退出按钮复核");
        Console.WriteLine("通过  退出关卡重试、结算数据缺失与矛盾、只领奖续领、复用指南和勋礼结束页");
    }
    // Optional local regression from the Dec 20 user capture. No image is
    // bundled or written by this test. Recreate the missing last row/column.
    static void SettlementCapture(string path){
        using(var original=new Bitmap(path))
        using(var raw=new Bitmap(2560,1600,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(raw))g.DrawImageUnscaled(original,0,0);
            var t=Target.All[0];
            using(var b=new Bitmap(raw,1707,1067)){
                foreach(var phase in new[]{Phase.Combat,Phase.Login,Phase.Return}){
                    var s=ScreenReader.Read(b,t,phase);
                    Require(s.HasExit && s.Power==33 && s.Runs==4 && Math.Abs(s.Y-973)<=2,"结算截图 "+phase+" "+s);
                    Console.WriteLine("通过  "+phase+"  "+s+"  退出位置 "+s.X+" / "+s.Y);
                }
                foreach(var region in new[]{new Rectangle(456,932,364,80),new Rectangle(560,949,154,42),
                    new Rectangle(694,175,318,223)}){
                    using(var masked=new Bitmap(b)){
                        using(var g=Graphics.FromImage(masked))g.FillRectangle(Brushes.Black,region);
                        Require(ScreenReader.Read(masked,t,Phase.Combat).Page!=Page.Success,"缺少结算依据时不点击 "+region);
                    }
                }
                using(var popup=new Bitmap(b)){
                    using(var g=Graphics.FromImage(popup))
                    using(var font=new Font("Microsoft YaHei",24)){
                        g.FillRectangle(Brushes.Black,502,402,704,276);
                        g.DrawString("是否消耗星琼",font,Brushes.White,734,501);
                    }
                    Require(ScreenReader.Read(popup,t,Phase.Combat).Page==Page.Blocked,"结算被消耗弹窗覆盖");
                }
                using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Black,1150,31,472,78);
                var noPower=ScreenReader.Read(b,t,Phase.Combat);
                Require(noPower.HasExit && noPower.Power<0,"余额遮挡不能抹去成功证据");
                Console.WriteLine("通过  遮住标题、退出按钮、余额以及消耗确认弹窗的定向回放");
            }
        }
    }
    static void DailyOnly(){
        var t=Target.All[0];
        foreach(int budget in new[]{0,-1}){
            var m=new Model{Balance=276,NoPowerAtEnd=true,LostGuide=2,MaxPoints=400,Remaining=3,
                AssignmentReady=true,FromIndex=true};
            Sim(m,new Plan(t,budget));
            Require(m.Inputs.Count(Model.OpensGuide)==(budget==0?3:4) && m.Inputs.Contains(Command.OpenPhone) && m.AssignmentClicks==1 &&
                m.Inputs.Count(x=>x==Command.Gift)==1 && m.Result.Contains("500/500") &&
                m.ExitPage==Page.Daily && m.Spent==(budget==0?0:240),"战后及续领必须完成实训，不能操作勋礼");
        }
        foreach(int budget in new[]{0,-1}){
            var keep=new Model{Balance=276,MaxPoints=400,Remaining=3,AssignmentReady=true,FromIndex=true};
            Sim(keep,new Plan(t,budget).ForRun(false,false,false));
            Require(keep.AssignmentClicks==1 && keep.Inputs.Count(x=>x==Command.Gift)==1 && keep.Result.Contains("500/500"),"保留游戏时仍须领奖");
        }
        foreach(int budget in new[]{0,-1})foreach(bool close in new[]{false,true}){
            var m=new Model();
            m.Plan=new Plan(t,budget).ForRun(false,close,true);
            var result=new Flow(m.Plan,m).Run();
            Require(m.Starts==(budget==0?0:1) && m.Remaining==-1 && m.Inputs.IndexOf(Command.Gift)>=0 &&
                m.Inputs.IndexOf(Command.Gift)<m.Inputs.IndexOf(Command.OpenPass) &&
                m.Awards.SequenceEqual(new[]{Page.Tasks,Page.Levels}) && m.CloseRequests==(close?1:0) &&
                m.Exit==(close?1:0) && result.Contains("已按设置保留游戏")==!close,"正式流程领奖顺序或退出错误");
        }
        foreach(bool pass in new[]{true,false})foreach(bool close in new[]{true,false})foreach(int budget in new[]{0,-1}){
            var run=new Model();
            var selected=new Plan(t,budget).ForRun(false,close,pass);
            run.Plan=selected;
            new Flow(selected,run).Run();
            Require(run.Inputs.Contains(Command.OpenPass)==pass && run.Exit==(close?1:0) && run.Collects==(pass?2:0),"勋礼与退出设置必须独立");
            var preview=new Model();
            Sim(preview,new Plan(t,budget).ForRun(true,close,pass));
            Require(preview.Inputs.Contains(Command.OpenPass)==pass,"检查模式勋礼开关");
        }
        var resume=new Model{StartingPage=Page.Daily,Remaining=-1,Plan=new Plan(t,0).ForRun(false,false,true)};
        new Flow(resume.Plan,resume,true).Run();
        Require(resume.Spent==0 && resume.Exit==0 && resume.Collects==2,"补领勋礼不能刷本或忽略保留游戏");
        var oldResume=new Model{Plan=new Plan(t,0),StartingPage=Page.Daily};
        new Flow(oldResume.Plan,oldResume,true).Run();
        Require(oldResume.ExitPage==Page.Daily && oldResume.Inputs.Contains(Command.Gift) &&
            !oldResume.Inputs.Contains(Command.OpenPass),"旧版勋礼续领不得覆盖只领活跃度");
        var hidden=new Model{HideGuide=true,MissingPhoneApp=true};
        Sim(hidden,new Plan(t,0),true);
        Require(!hidden.Inputs.Contains(Command.OpenGuide) && !hidden.Inputs.Contains(Command.Exit),"图标不清不能盲点");
        var pending=new Model{LostGifts=9};
        Sim(pending,new Plan(t,0),true);
        Require(pending.Exit==0 && pending.CloseRequests==0,"实训未确认应保留游戏");
        var check=new Model{LostGuide=2};
        Sim(check,new Plan(t,0,true));
        Require(check.Exit==0 && !check.Inputs.Contains(Command.OpenPass) && check.Inputs.Contains(Command.OpenPhone),
            "检查模式不领勋礼、不下线");
        foreach(var s in new[]{new State(Page.World),new State(Page.Daily){Points=500,Gift=4},
            new State(Page.Daily){Points=500,Card=1},new State(Page.Daily){Points=500,Unclear=true},
            new State(Page.Daily){Points=500,Alert=true},new State(Page.Daily),new State(Page.Received)})
            Require(!s.DailyReadyForExit,"实训未核对不能退出");
        Console.WriteLine("通过  仅实训、无勋礼、图标未生效后切换手机菜单、已有委托、领盒后下线和未确认时保留游戏");
    }
    static void MenuRecovery(){
        var t=Target.All[0];
        var old=new Model{StartingPage=Page.Warp,LostBack=2,ViaPhone=true};
        Sim(old,new Plan(t,0));
        Require(old.Inputs.Take(5).SequenceEqual(new[]{Command.Back,Command.Back,Command.Back,Command.ScanBack,
                Command.OpenGuide}),"跃迁页返回上限及到达主界面后立即停止");
        var wrong=new Model{WarpInstead=true,ViaPhone=true,HidePass=true};
        Sim(wrong,WithPass(t,40,true));
        Require(wrong.Inputs.Take(5).SequenceEqual(new[]{Command.OpenGuide,Command.Back,Command.Back,
                Command.OpenPhone,Command.OpenGuide}) && wrong.Inputs.Contains(Command.OpenPass),"意外进入跃迁后换入口");
        var missing=new Model{HidePass=true,MissingPhoneApp=true};
        Sim(missing,WithPass(t,0),true);
        Require(missing.Collects==0 && !missing.Inputs.Contains(Command.OpenPass),"勋礼未解锁不得点击");
        var changed=new State(Page.Phone){GuideButton=new Point(1300,500),PassButton=new Point(1440,500)};
        changed.VerifyButtons(new State(Page.Phone){GuideButton=new Point(1302,503),PassButton=new Point(1300,500)});
        Require(changed.PassButton.IsEmpty && !changed.GuideButton.IsEmpty,"手机图标换位后禁止点击");
        Console.WriteLine("通过  跃迁返回、经手机菜单返回、指南和勋礼换入口、勋礼缺失及图标移位");
    }
    static void GuideCapture(string path){
        using(var shot=new Bitmap(path))
        using(var canvas=new Bitmap(2560,1600,System.Drawing.Imaging.PixelFormat.Format32bppRgb)){
            using(var g=Graphics.FromImage(canvas))g.DrawImageUnscaled(shot,0,0);
            using(var b=new Bitmap(canvas,1707,1067)){
                foreach(var p in new[]{Phase.Login,Phase.Return,Phase.Training,Phase.Guide}){
                    var s=ScreenReader.Read(b,Target.All[0],p);
                    Require(s.Page==Page.World && s.GuideButton==ScreenReader.GuideIcon && s.PassButton.IsEmpty,"无勋礼主界面 "+p+" "+s);
                }
                using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Black,1395,14,54,56);
                Require(!ScreenReader.GuideButton(b),"遮挡图标不能操作");
            }
        }
        Console.WriteLine("通过  无勋礼主界面及遮挡指南图标的截图回放");
    }
    // Check the actual unmanaged INPUT bytes, not the values obtained by
    // reading the same C# field declarations that wrote them.
    static void NativeInput(){
        Require(IntPtr.Size==8 && Marshal.SizeOf(typeof(Driver.Input))==40,"Win64 INPUT 大小");
        IntPtr bytes=Marshal.AllocHGlobal(40);
        try{
            foreach(ushort vk in new ushort[]{27,164}){
                ushort physical=(ushort)(vk==27?1:0x38);
                foreach(ushort scan in new ushort[]{0,physical})foreach(bool up in new[]{false,true}){
                    var key=Driver.Input.Key(vk,scan,up);
                    Marshal.StructureToPtr(key,bytes,false);
                    Require(Marshal.ReadInt32(bytes,0)==1 && Marshal.ReadInt16(bytes,8)==(scan==0?vk:0) &&
                        Marshal.ReadInt16(bytes,10)==scan && Marshal.ReadInt32(bytes,12)==((scan==0?0:8)|(up?2:0)) &&
                        Marshal.ReadInt32(bytes,16)==0 && Marshal.ReadInt64(bytes,24)==0,
                        "键盘输入布局错误 "+vk+" / "+scan+" up="+up);
                }
            }
            var mouse=new Driver.Input{wheel=-120,flags=2048};
            Marshal.StructureToPtr(mouse,bytes,false);
            Require(Marshal.ReadInt32(bytes,0)==0 && Marshal.ReadInt32(bytes,16)==-120 &&
                Marshal.ReadInt32(bytes,20)==2048,"滚轮及鼠标标记错位");
        }finally{Marshal.FreeHGlobal(bytes);}
        Console.WriteLine("通过  Win64 INPUT 原始字节，按下与松开、扫描码、时间戳及鼠标滚轮");
    }
    [STAThread] static int Main(string[] args){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{
            if(args.Length==1 && args[0]=="--picker"){
                var preview=new System.Windows.Application();
                PickerChecks(new RailApp(true).View);
                preview.Shutdown();
                return 0;
            }
            if(args.Length==1 && args[0]=="--menus"){
                MenuRecovery();
                Task.Run(()=>AssignmentScreens()).GetAwaiter().GetResult();
                return 0;
            }
            NativeInput();
            DailyOnly();
            MenuRecovery();
            if(args.Length>0 && args[0]=="--daily"){
                Task.Run(()=>GuideCapture(args[1])).GetAwaiter().GetResult();
                return 0;
            }
            SettlementFlow();
            if(args.Length>0 && args[0]=="--settlement"){
                Task.Run(()=>SettlementCapture(args[1])).GetAwaiter().GetResult();
                return 0;
            }
            if(args.Length>0 && args[0]=="--team"){
                Task.Run(()=>TeamRecheck(args.Length>1?args[1]:null)).GetAwaiter().GetResult();
                return 0;
            }
            RetryChecks();
            TeamRecheck(null);
            Handoff();
            if(args.Length>0 && args[0]=="--handoff"){
                if(args.Length>1)Require(DailyResume.Find(args[1],new DateTime(2026,12,18,18,39,10))==PriorBattle.PendingPass,"实际记录续领");
                return 0;
            }
            Startup();
            LoginRewards();
            AutoBattle();
            GuideInputs();
            AfterBattle();
            DailyRewards();
            Assignments();
            PassExit();
            Resume();
            Logic();
            var app=new System.Windows.Application();
            var ui=new RailApp(true).View;
            PickerChecks(ui);
            Task.Run(()=>{
                MockScreens();
                AssignmentScreens();
                if(args.Length>=1)Screens(args[0]);
                if(args.Length>=2)using(var raw=new Bitmap(args[1]))using(var bmp=new Bitmap(raw,1707,1067)){
                    var s=ScreenReader.Read(bmp,Target.All[0],Phase.Pass);
                    Require(s.Page==Page.Levels && s.ClaimX<0,"公开勋礼奖励页含购买按钮，不允许识别为可领");
                    Console.WriteLine("通过  公开勋礼奖励页，无可领按钮");
                }
            }).GetAwaiter().GetResult();
            app.Shutdown();return 0;
        }catch(Exception ex){Console.WriteLine("失败  "+ex);return 1;}
    }
}
