// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;

enum Command {
    Enter, Dismiss, OpenGuide, OpenPass, Back, ToIndex, ToDaily, SelectCategory,
    SearchUp, SearchDown, ScrollUp, ScrollDown, SelectRow, Plus, Minus, Challenge, StartBattle,
    EnableAuto, Leave, Card, Gift, Tasks, Levels, Collect, Exit, OpenPhone, ToAssignment, ClaimAssignment,
    CloseGuide, ScanBack
}

interface ILink {
    State Wait(Phase phase,int seconds,params Page[] allowed);
    void Act(State expected,Command action);
    bool TryDaily(State expected,int attempt);
    bool TryAuto(State expected,int attempt);
    void Report(int step,string message);
}

sealed class Flow {
    readonly Plan plan;
    readonly Target t;
    readonly ILink io;
    int step,spent,activity=-1;
    bool submitted,settled,guideOpen,dailyFinished,missingBalance;
    State verifiedExit;
    string summary="",assignmentNote="",pendingDaily="";
    readonly bool resumePass;
    State existingPass;
    public Flow(Plan config,ILink link,bool honorOnly=false){
        plan=config;t=config.T;io=link;
        resumePass=plan.IncludePass && honorOnly && !plan.Check && plan.Limit==0;
    }
    void Tell(string text){io.Report(step,text);}
    static void Require(bool condition,string reason){if(!condition)throw new InvalidOperationException(reason);}
    void Act(State s,Command c){
        Require(!plan.Check || PreviewAllowed(c),"检查模式禁止此操作。");
        if(plan.Limit==0)Require(c!=Command.Challenge && c!=Command.StartBattle && c!=Command.SelectRow &&
            c!=Command.Plus && c!=Command.Minus,"只领奖模式禁止进入挑战");
        if(c==Command.StartBattle){
            Require(!submitted && spent>0 && s.Page==Page.Team,"阻止重复挑战");
        }
        if(!plan.IncludePass)Require(c!=Command.OpenPass && c!=Command.Tasks && c!=Command.Levels &&
            c!=Command.Collect,"当前只检查每日实训，禁止操作勋礼。");
        if(c==Command.Exit)Require(plan.ExitAfter && step==5 && dailyFinished && s==verifiedExit &&
            (plan.IncludePass?s.PassReadyForExit:s.DailyReadyForExit && pendingDaily=="") &&
            (!submitted || settled),"流程未核实，不关闭游戏");
        io.Act(s,c);
        if(c==Command.StartBattle)submitted=true;
    }
    public static bool PreviewAllowed(Command c){
        return c==Command.CloseGuide || c==Command.ScanBack || c==Command.OpenPhone ||
               c==Command.Enter || c==Command.OpenGuide || c==Command.OpenPass || c==Command.ToIndex ||
               c==Command.Back || c==Command.Tasks || c==Command.Levels || c==Command.ToDaily ||
               c==Command.SearchUp || c==Command.SearchDown || c==Command.ScrollUp || c==Command.ScrollDown ||
               c==Command.SelectCategory || c==Command.SelectRow || c==Command.Plus || c==Command.Minus;
    }
    public string Run(){
        plan.RequireRunnable();
        Tell(plan.Limit==0 && !plan.Check?"只领奖，检查上次结算、角色主界面或已打开的菜单":"识别角色主界面或已打开的指南");
        EnterWorld();
        if(plan.Check)Tell("检查模式只核对页面。不挑战、不领奖、不下线。");
        if(plan.Limit>0){
            step=1; Tell("核对 "+t.Category+" · "+t.Key);
            var prep=Locate();
            if(prep!=null){
                var ready=Adjust(prep);
                if(plan.Check){
                    Tell("副本检查通过，已核实 "+t.Key+" · "+t.Difficulty+"，返回主界面检查实训");
                    BackToWorld(ready);
                    Inspect();
                    return "检查通过，"+t.Name+" 计划 "+ready.Runs+" 次，共 "+ready.Cost+" 点。已返回主界面，未提交挑战。";
                }
                Battle(ready);
            }
        }
        if(plan.Check){
            Inspect();
            return plan.Limit>0?"体力不足一次，只检查了菜单，未验证挑战页。":"已检查菜单，未提交挑战、未点击领奖。";
        }
        step=3;
        if(resumePass){
            Tell("当日实训 500/500 已领完，直接继续无名勋礼");
            if(guideOpen)BackToWorld(io.Wait(Phase.Training,15,Page.Daily,Page.Index));
            activity=500;dailyFinished=true;
        }else CollectDaily();
        if(plan.IncludePass){
            step=4;
            verifiedExit=CollectPass(false);
        }
        step=5;
        if(plan.ExitAfter){
            Tell(!plan.IncludePass?"每日实训已核对，跳过无名勋礼，从实训页正常退出游戏":
                pendingDaily==""?"实训和勋礼均已检查，从无名勋礼直接退出游戏":"实训待补领，勋礼已检查，按设置下线");
            Act(verifiedExit,Command.Exit);
        }else Tell("奖励检查完成，保留游戏");
        return (spent==0?"本次未刷副本":missingBalance?t.Name+" 已结算，计划 "+spent+" 点，实际余额未读清":
            t.Name+" "+(spent/t.Unit)+" 次，消耗 "+spent+" 点")+
            "。实训 "+(activity<0?"进度未确认":activity+"/500")+"。"+assignmentNote+
            (pendingDaily==""?"":"实训待补领，"+pendingDaily+"。")+(summary==""?"":summary+"。")+(plan.ExitAfter?"游戏已退出。":"已按设置保留游戏。");
    }
    internal const int MaxLoginPrompts=8;
    void EnterWorld(){
        bool login=false;
        int attempts=0;
        var prompts=new Stopwatch();
        while(true){
            int timeout=150;
            if(prompts.IsRunning){
                timeout=Math.Min(25,60-(int)prompts.Elapsed.TotalSeconds);
                Require(timeout>0,"登录奖励处理超过 60 秒，已停止点击。");
            }
            var s=io.Wait(Phase.Login,timeout,Page.World,Page.Login,Page.Monthly,Page.Received,Page.Index,Page.Daily,Page.Tasks,Page.Levels,Page.Ended,Page.Success,Page.Prep,Page.Warp,Page.Phone);
            if(s.Page==Page.Warp || s.Page==Page.Phone){
                Tell("当前在"+s+"，先返回角色主界面");BackToWorld(s);return;
            }
            if(s.Page==Page.Success || s.Page==Page.Prep){
                Require(!plan.Check && plan.Limit==0,"已在上次结算或副本设置页。请选只领奖继续，未提交挑战。");
                Tell("只领奖，从"+s+"继续，不发起挑战");
                FinishDungeon(s);return;
            }
            if(s.IsPass || s.Page==Page.Ended){
                Require(plan.Limit==0,"当前在无名勋礼。如需继续领奖，请选择只领奖。");
                if(resumePass){existingPass=s;return;}
                Tell("从勋礼页返回，重新核对每日实训");BackToWorld(s);return;
            }
            if(s.Page==Page.Index || s.Page==Page.Daily){
                guideOpen=true;
                Tell("已在"+s+"，从当前页继续");
                return;
            }
            if(s.Page==Page.World){Tell("已确认角色主界面");return;}
            if(s.Page==Page.Login){
                Require(!login && attempts==0,"列车页未进入，停止重复点击");
                Tell("识别到列车登录页，点击进入");
                Act(s,Command.Enter);login=true;
            }else{
                Require(!plan.Check,"检查模式遇到登录奖励，未点击。可手动处理后重新检查。");
                Require(s.Page==Page.Monthly || s.Page==Page.Received,"无法核实登录奖励。");
                Require(s.Page==Page.Monthly || login || attempts>0 || plan.Limit==0,"尚未核实物品弹窗来源。");
                if(!prompts.IsRunning)prompts.Start();
                Require(attempts<MaxLoginPrompts && prompts.Elapsed.TotalSeconds<60,
                    "多次复核后仍为"+s+"，已停止点击，未进入挑战。");
                attempts++;
                Tell("复核"+s+"，准备点击空白处（"+attempts+"/"+MaxLoginPrompts+"）");
                Act(s,Command.Dismiss);
            }
        }
    }
    // Only repeat reversible navigation. Driver waits for a sustained, verified
    // source page and checks it again just before each input.
    State Navigate(State from,Command command,Phase phase,string label,params Page[] goal){
        var pages=goal.Concat(new[]{from.Page}).ToArray();
        State current=from;
        for(int attempt=1;attempt<=MaxAttempts;attempt++){
            if(attempt>1)Tell("仍在"+current+"，再次"+label+"（"+attempt+"/"+MaxAttempts+"）");
            Act(current,command);
            current=io.Wait(phase,command==Command.Back?35:22,pages);
            if(goal.Contains(current.Page))return current;
            Require(current.Token==from.Token,label+"时原页面内容已变，停止重复操作。");
        }
        throw new InvalidOperationException(label+"未生效，仍在"+current+"。"+(settled?"已结算，可选只领奖继续。":""));
    }
    static readonly Page[] Menus={Page.World,Page.Phone,Page.Warp,Page.Daily,Page.Index,Page.Tasks,Page.Levels,Page.Ended};
    State OpenMenu(Phase phase,Command command,params Page[] goal){
        bool pass=command==Command.OpenPass;
        string name=pass?"无名勋礼":"星际和平指南";
        var pages=goal.Union(Menus).ToArray();
        var s=io.Wait(phase,20,pages);
        int clicks=0,phoneOpens=0;
        bool usePhone=false;
        while(!goal.Contains(s.Page)){
            if(s.Page!=Page.World && s.Page!=Page.Phone){
                Tell("打开"+name+"时识别到"+s+"，先返回角色主界面");
                BackToWorld(s);
                Require(phoneOpens==0,"手机菜单打开了非预期页面，未重试。请手动核对"+name+"入口。");
                usePhone=true;
                s=io.Wait(phase,20,Page.World);
                continue;
            }
            Require(clicks<MaxAttempts,"未能打开"+name+"，请检查游戏内入口是否可用。");
            if(s.Page==Page.World && (usePhone || clicks>=2 || s.MenuButton(command).IsEmpty)){
                Require(phoneOpens<2,"未能打开手机菜单，请检查 Esc 和游戏内键鼠设置。");
                usePhone=true;phoneOpens++;
                Tell("从手机菜单查找"+name);
                Act(s,Command.OpenPhone);
            }else{
                if(s.MenuButton(command).IsEmpty){
                    BackToWorld(s);
                    throw new InvalidOperationException(pass?"未找到无名勋礼。若尚未解锁或正在换期，请取消勾选勋礼后选只领奖。":
                        "未找到星际和平指南，请确认已解锁并手动打开每日实训。");
                }
                Tell("复核并点击"+(s.Page==Page.World?"右上角":"手机菜单中的")+name+"图标");
                Act(s,command);clicks++;
            }
            s=io.Wait(phase,22,pages);
        }
        return s;
    }
    State Guide(bool daily){
        var phase=daily?Phase.Training:Phase.Guide;
        var targets=new[]{Page.Daily,Page.Index,Page.List,Page.Entry};
        var s=guideOpen?io.Wait(phase,20,targets):OpenMenu(phase,Command.OpenGuide,targets);
        guideOpen=false;
        if(daily && s.IsGuide)s=Navigate(s,Command.ToDaily,phase,"切到每日实训",Page.Daily);
        if(!daily && !s.IsGuide)s=Navigate(s,Command.ToIndex,phase,"切到生存索引",Page.Index,Page.List,Page.Entry);
        return s;
    }
    void BackToWorld(State s){
        // Every individual Esc needs a fresh, recognized source. Stop on the
        // first stable world frame, including when returning via the phone.
        var pages=s.Page==Page.Prep?Menus.Concat(new[]{Page.Prep}).ToArray():Menus;
        for(int i=0;i<MaxAttempts;i++){
            if(s.Page==Page.World)return;
            Require(pages.Contains(s.Page) || s.IsGuide,"当前画面不能自动返回主界面。");
            bool close=i==0 && s.Page==Page.Daily && s.CloseX>=0;
            var input=close?Command.CloseGuide:i==MaxAttempts-1?Command.ScanBack:Command.Back;
            Tell("从"+s+"返回主界面（"+(i+1)+"/"+MaxAttempts+"）");
            Act(s,input);
            s=io.Wait(Phase.Return,25,pages);
        }
        Require(s.Page==Page.World,"多次返回后仍在"+s+"，已停止。请手动回到角色主界面。");
    }
    void Inspect(){
        State s=Guide(true);Tell("实训页已识别，未领取");
        BackToWorld(s);
        if(plan.IncludePass)BackToWorld(CollectPass(true));
    }
    State Locate(){
        State s=Guide(false);
        int first=s.Power;
        if(first>=0 && plan.Runs(first)==0){Tell("当前 "+first+"/300，不足一次，跳过消耗");BackToWorld(s);return null;}
        if(s.Page==Page.Index)Tell((first>=0?"当前 "+first+"/300，":"")+"在左栏寻找"+t.Category);
        int last=0;
        // In the default ornament view the cavern is below the visible categories.
        bool up=!t.Cave,changed=false;
        for(int i=0;i<10 && s.Page==Page.Index;i++){
            if(s.Y>0){
                Tell("已找到"+t.Category+"，切换分类");
                s=Navigate(s,Command.SelectCategory,Phase.Guide,"选择副本分类",Page.List,Page.Entry);
                break;
            }
            if(i>0 && (last==s.RowHash||(!changed && i==4))){
                if(changed && last==s.RowHash && i>=6)break;
                if(!changed){up=!up;changed=true;}
            }
            Tell((up?"向上":"向下")+"查看副本分类，寻找"+t.Category);
            last=s.RowHash;
            Act(s,up?Command.SearchUp:Command.SearchDown);
            s=io.Wait(Phase.Guide,12,Page.Index,Page.List,Page.Entry);
        }
        Require(s.Page==Page.List||s.Page==Page.Entry,"找不到左栏 "+t.Category);
        int basis=s.Power;
        Require(basis>=0 && (first<0 || (basis>=first && basis<=first+2)),"切换分类前后开拓力读数不一致，未进入副本。");
        int n=plan.Runs(basis);
        Tell("当前 "+basis+"/300，计划 "+n+" 次，共 "+n*t.Unit+" 点");
        if(n==0){Tell("不足一次，跳过消耗");BackToWorld(s);return null;}
        // Scroll in short overlapping steps. If the list was restored partway down, search both ways.
        up=t.Name!="霜风之径";
        bool reversed=false;
        int same=0;
        for(int i=0;i<44 && s.Page==Page.List;i++){
            Tell("在"+t.Category+"右侧列表"+(up?"向上":"向下")+"查找 "+t.Key+"，第 "+(i+1)+" 次");
            last=s.RowHash;
            Act(s,up?Command.ScrollUp:Command.ScrollDown);
            s=io.Wait(Phase.Guide,15,Page.List,Page.Entry);
            if(s.Page==Page.Entry)break;
            same=last==s.RowHash?same+1:0;
            if(same>=2||(!reversed && i==20)){
                if(reversed)break;
                reversed=true;up=!up;same=0;
            }
        }
        Require(s.Page==Page.Entry && s.Info==t.Key && s.Cost==t.Unit,"没有找到同时匹配名称、地图、费用和进入按钮的 "+t.Key);
        Require(s.Power>=basis && s.Power-basis<=2,"列表滑动期间，开拓力读数异常。");
        Tell("进入 "+s.Info+"，核对难度 "+t.Difficulty);
        Act(s,Command.SelectRow);
        State screen=io.Wait(Phase.Prepare,55,Page.Prep,Page.Entry);
        for(int attempt=1;screen.Page==Page.Entry && attempt<MaxAttempts;attempt++){
            Require(s.MatchesAction(screen,Command.SelectRow),"目标或费用发生变化，未再次进入。");
            Tell("副本列表仍停在原目标，重新进入一次");
            Act(screen,Command.SelectRow);
            screen=io.Wait(Phase.Prepare,55,Page.Prep,Page.Entry);
        }
        Require(screen.Page==Page.Prep && screen.Info==t.Key && screen.Power>=s.Power && screen.Power<=s.Power+1,"列表和挑战页的副本或开拓力不一致。");
        requested=n; initialPower=screen.Power;
        return screen;
    }
    int requested,initialPower;
    State Adjust(State s){
        if(s.Refill)Tell("快捷补充已亮，保持原状。仅使用当前开拓力。");
        for(int i=0;i<=t.Max;i++){
            Require(s.Page==Page.Prep && s.Info==t.Key && s.Runs>=1 && s.Runs<=t.Max &&
                    s.Cost==s.Runs*t.Unit && s.Power>=initialPower && s.Power<=initialPower+2,
                    "挑战页发生变化，没有提交。");
            if(s.Runs==requested){
                Require(s.Cost<=plan.Limit && s.Cost<=s.Power && s.Cost<=initialPower,"挑战费用超出预算或余额。");
                Tell("已确认 "+s.Runs+" 次，共 "+s.Cost+" 点");
                return s;
            }
            bool add=s.Runs<requested;
            Require(add?s.Plus:s.Minus,"次数按钮未亮起");
            int next=s.Runs+(add?1:-1);
            Require(!add || next*t.Unit<=Math.Min(initialPower,plan.Limit),"不允许增加到余额或上限之外。");
            Command change=add?Command.Plus:Command.Minus;
            State before=s;
            for(int retry=0;retry<MaxAttempts;retry++){
                if(retry>0)Tell("原次数仍未变化，重新调整到 "+next+" 次");
                Act(s,change);
                s=io.Wait(Phase.Prepare,13,Page.Prep);
                if(s.Runs==next)break;
                Require(before.MatchesAction(s,change),"次数或费用发生意外变化，未提交。");
            }
            Require(s.Runs==next,"次数按钮多次未生效，未提交挑战。");
            Tell("已核实挑战次数 "+next+" / "+requested);
        }
        throw new InvalidOperationException("调整次数超时");
    }
    internal const int MaxAttempts=4; // 首次操作加三次未生效重试
    internal const int MaxAutoAttempts=MaxAttempts;
    void Battle(State ready){
        step=2;
        Require(!submitted && ready.Runs==requested && ready.Cost==requested*t.Unit &&
            ready.Cost<=Math.Min(ready.Power,plan.Limit) && ready.Info==t.Key,"禁止提交未经核实的挑战");
        Tell("核对配队页，沿用上次选中的队伍");
        var team=Navigate(ready,Command.Challenge,Phase.Prepare,"进入配队页",Page.Team);
        spent=ready.Cost;
        Tell("正在复核配队页和开始挑战按钮，尚未提交");
        Act(team,Command.StartBattle);
        Tell("已点击开始挑战，等待战斗画面");
        var timer=Stopwatch.StartNew();
        bool enabled=false;
        int attempts=0,skipped=0,badBalance=0;
        int graceReads=0;
        while(timer.Elapsed.TotalMinutes<13){
            var state=io.Wait(Phase.Combat,enabled?120:60,Page.Auto,Page.Manual,Page.Success);
            if(state.Page==Page.Manual){
                if(enabled)Tell("自动图标持续变灰，重新核实开关");
                enabled=false;
                if(attempts>=MaxAutoAttempts){
                    if(++graceReads<=10)continue;
                    throw new InvalidOperationException("未能开启自动战斗。请手动开启，结算后只领奖。");
                }
                Tell("自动战斗仍为灰色，准备点击右上角图标（"+(attempts+1)+"/"+MaxAutoAttempts+"）");
                if(io.TryAuto(state,attempts)){attempts++;skipped=0;}
                else Require(++skipped<10,"自动战斗开关持续变化，未继续操作。");
            }else if(state.Page==Page.Auto){
                if(!enabled)Tell("自动战斗已开启，等待挑战成功");
                enabled=true;
            }else{
                Require(state.HasExit,"未核实成功页左侧退出关卡。");
                bool balance=state.Power>=ready.Power-spent &&
                    state.Power<=ready.Power-spent+1+(int)timer.Elapsed.TotalMinutes/6;
                if((state.Power>=0 && !balance) || (state.Runs>0 && state.Runs!=requested)){
                    Require(++badBalance<4,"挑战成功，但多次核对结算余额或次数仍与计划不符，请勿重跑。");
                    Tell("正在重读结算，预计剩余约 "+(ready.Power-spent)+" 点、"+requested+" 次，当前"+state);
                    continue;
                }
                if(state.Power<0){
                    Require(badBalance==0,"此前结算数据与计划不符，未能再次核实。请勿重跑。");
                    if(!missingBalance){
                        missingBalance=true;
                        Tell("已核实成功和退出关卡，再读一次余额");continue;
                    }
                }else missingBalance=false;
                Tell(missingBalance?"挑战成功，余额未读清。仅退出关卡，不再挑战":"挑战成功，剩余 "+state.Power+" 点。退出关卡");
                settled=true;
                FinishDungeon(state);
                return;
            }
        }
        throw new InvalidOperationException("战斗等待超时，不再提交。");
    }
    // Shared by this run's verified battle and reward-only recovery. Neither
    // path authorizes starting or repeating a battle from a result screen.
    void FinishDungeon(State s){
        Require(!plan.Check && ((submitted && settled) || (!submitted && plan.Limit==0)),
            "未获准从当前页面退出关卡。");
        State first=s;
        for(int i=0;s.Page==Page.Success && i<MaxAttempts;i++){
            Require(first.MatchesAction(s,Command.Leave),"结算页或退出按钮发生变化，取消重复操作。");
            if(i>0)Tell("仍在相同的成功页，再次核实左侧退出关卡（"+(i+1)+"/"+MaxAttempts+"）");
            Act(s,Command.Leave);
            s=io.Wait(Phase.Return,55,Page.World,Page.Prep,Page.Index,Page.Daily,Page.Success);
        }
        Require(s.Page!=Page.Success,"退出关卡未生效，已保留结算页。可用只领奖继续。");
        if(first.Page==Page.Success)Tell("已离开结算页，当前"+s);
        if(s.Page==Page.Prep)
            s=Navigate(s,Command.Back,Phase.Return,"从挑战设置返回",Page.World,Page.Index,Page.Daily);
        if(s.Page==Page.Index || s.Page==Page.Daily)guideOpen=true;
        else Require(s.Page==Page.World,"未确认退出关卡后的页面。");
    }
    State WaitRewardPage(){
        return io.Wait(Phase.Training,20,Page.Assignment,Page.Phone,Page.Daily,Page.Index,Page.World,Page.Received);
    }
    State NavigateReward(State source,Command command){
        var current=source;
        for(int attempt=0;attempt<MaxAttempts;attempt++){
            Act(current,command);
            current=WaitRewardPage();
            if(current.Page!=source.Page || !source.MatchesAction(current,command))break;
        }
        return current;
    }
    State OpenAssignment(State s){
        if(s.AssignmentCard>=0){
            Tell("活跃度未满，从委托任务卡前往领取奖励");
            s=NavigateReward(s,Command.ToAssignment);
            if(s.Page==Page.Daily && (s.Card>=0 || s.Points>=500))return s;
        }
        if(s.Page==Page.Daily || s.Page==Page.Index){
            Tell("实训中没有可用的委托入口，改从手机菜单查找");
            BackToWorld(s);
            s=io.Wait(Phase.Training,15,Page.World);
        }
        if(s.Page==Page.World){
            s=NavigateReward(s,Command.OpenPhone);
        }
        if(s.Page==Page.Phone && s.ClaimX>=0){
            Tell("手机菜单已找到委托");
            s=NavigateReward(s,Command.ToAssignment);
        }
        return s;
    }
    State CheckAssignment(State daily){
        State s=OpenAssignment(daily);
        int attempts=0;
        bool received=false;
        for(int i=0;i<MaxAttempts+4;i++){
            if(s.Page==Page.Received){
                received=true;
                Act(s,Command.Dismiss);
                s=WaitRewardPage();
                continue;
            }
            if(s.Page!=Page.Assignment || s.ClaimX<0 || received || attempts>=MaxAttempts)break;
            Tell(attempts==0?"收取已有委托的奖励，不修改委托配置":"仍显示领取奖励，重新核实后再试一次");
            Act(s,Command.ClaimAssignment);attempts++;
            s=WaitRewardPage();
        }
        bool reset=s.Page==Page.Assignment && s.ClaimX<0;
        if(received || (attempts>0 && reset && s.Info.Contains("当前无")))assignmentNote="已收取委托奖励。";
        else if(reset && s.Info.Contains("当前无"))assignmentNote="委托暂无奖励。";
        else assignmentNote="未确认委托奖励。";
        Tell(assignmentNote+"返回每日实训，重新检查任务卡");
        for(int i=0;i<4 && (s.Page==Page.Phone || s.Page==Page.Assignment);i++){
            Act(s,Command.Back);
            s=WaitRewardPage();
        }
        if(s.Page==Page.Daily || s.Page==Page.Index)guideOpen=true;
        else Require(s.Page==Page.World,"委托页未能返回实训，保留当前画面。");
        return Guide(true);
    }
    State RefreshTraining(State daily){
        Tell("实训进度没有更新，重新打开指南核实一次");
        BackToWorld(daily);
        return Guide(true);
    }
    void FinishDaily(State s,int cards,int gifts,string pending){
        Require(s.Page==Page.Daily,"未确认实训页，无法退出菜单。");
        activity=s.Points;
        pendingDaily=pending;
        Tell("实训 "+(activity<0?"进度未确认":activity+"/500")+"，领取任务卡 "+cards+" 次，礼盒 "+gifts+" 次。"+
             (pending==""?"":"实训待补领，"+pending+"。")+(plan.IncludePass?"继续检查勋礼":"本轮仅检查每日实训"));
        if(plan.IncludePass)BackToWorld(s);
        else{
            Require(pending=="" && s.DailyReadyForExit,"实训待补领，"+(pending==""?"仍有奖励未核实":pending)+"，保留游戏。");
            verifiedExit=s;
        }
        dailyFinished=true;
    }
    void CollectDaily(){
        Tell("检查每日实训、委托和活跃度礼盒");
        var s=Guide(true);
        int cards=0,gifts=0,misses=0,skipped=0;
        bool assignmentChecked=false,refreshed=false;
        int highest=s.Points;
        Tell("已打开每日实训，"+(s.Points<0?"等待核对进度":"当前 "+s.Points+"/500"));
        for(int i=0;i<40;i++){
            Require(!plan.Check && s.Page==Page.Daily,"未回到实训页。");
            if(s.Points>=0 && s.Points<highest){
                if(++skipped>3){FinishDaily(s,cards,gifts,"实训进度读数回退");return;}
                Tell("进度暂时低于已确认的 "+highest+" 点，等实训页刷新");
                s=io.Wait(Phase.Training,12,Page.Daily);
                continue;
            }
            highest=Math.Max(highest,s.Points);
            bool card=s.Card>=0;
            if(!card && !assignmentChecked && highest<500 && s.Gift<4){
                assignmentChecked=true;
                s=CheckAssignment(s);
                misses=skipped=0;
                continue;
            }
            if(!card && s.Gift<0){
                bool uncertain=s.Alert || s.Unclear || s.Points<0;
                if(uncertain && !refreshed){refreshed=true;s=RefreshTraining(s);continue;}
                FinishDaily(s,cards,gifts,uncertain?"有实训提示未读清":"");return;
            }
            string label=card?"第 "+(s.Card+1)+" 张实训任务卡":(s.Gift+1)*100+" 档实训礼盒";
            if(card?cards>=8:gifts>=5){FinishDaily(s,cards,gifts,label+"未确认");return;}
            Tell((misses==0?"核对 ":"再次核对 ")+label);
            bool clicked=io.TryDaily(s,misses);
            if(!clicked){
                skipped++;
                Tell("实训奖励正在刷新，重新确认可领取的目标");
            }
            State next=io.Wait(Phase.Training,18,Page.Daily,Page.Received);
            bool receipt=next.Page==Page.Received;
            for(int n=0;n<4 && next.Page==Page.Received;n++){
                Act(next,Command.Dismiss);
                next=io.Wait(Phase.Training,15,Page.Daily,Page.Received);
            }
            Require(next.Page==Page.Daily,"实训奖励弹窗未关闭。");
            bool unchanged=s.SameDailyTarget(next) && !(card && s.Points>=0 && next.Points>s.Points);
            if(clicked && unchanged){
                if(receipt){
                    // A receipt is stronger evidence than a lingering red dot.
                    // Refresh the list, never click that same slot again here.
                    next=RefreshTraining(next);
                    if(s.SameDailyTarget(next)){FinishDaily(next,cards,gifts,label+"出现获得物品后仍有提示");return;}
                    unchanged=false;
                }else misses++;
            }
            if(!unchanged){
                if(clicked){if(card)cards++;else gifts++;}
                misses=skipped=0;
            }
            if(clicked)skipped=0;
            s=next;
            if(!refreshed && (misses==2 || skipped==3)){
                refreshed=true;s=RefreshTraining(s);
                if(!next.SameDailyTarget(s))misses=skipped=0;
            }else if(misses>=MaxAttempts || skipped>=6){
                FinishDaily(s,cards,gifts,label+"未确认领取");return;
            }
        }
        FinishDaily(s,cards,gifts,"实训页仍在变化");
    }
    State Visit(State s,Page tab,bool check){
        if(s.Page!=tab){
            s=Navigate(s,tab==Page.Tasks?Command.Tasks:Command.Levels,Phase.Pass,
                tab==Page.Tasks?"切到勋礼任务页":"切到勋礼奖励页",tab);
        }
        string label=tab==Page.Tasks?"勋礼经验":"等级奖励";
        if(check){Tell("已检查"+label+"页，未领取");return s;}
        if(s.ClaimX<0){
            Require(!s.Alert,"勋礼页仍有红点");
            Tell(label+"页无可领提示");return s;
        }
        bool receipt=false;
        int presses=0;
        for(int i=0;i<10;i++){
            if(s.Page==tab){
                if(s.ClaimX<0 && !s.Alert){Tell(label+"已领取并复核");return s;}
                if(receipt){
                    Tell("已出现获得物品，等"+label+"刷新，不重复点击");
                }else{
                    Require(s.ClaimX>=0 && presses<MaxAttempts,label+"一键领取仍未生效，保留游戏。");
                    Tell((presses==0?"点击":"重新核实后点击")+label+"页的一键领取");
                    Act(s,Command.Collect);
                    presses++;
                }
            }else{
                receipt=true;
                Act(s,Command.Dismiss);
            }
            s=io.Wait(Phase.Pass,22,tab,Page.LevelUp,Page.Received);
        }
        throw new InvalidOperationException("勋礼弹窗超出预期。");
    }
    State CollectPass(bool check){
        var s=existingPass!=null?io.Wait(Phase.Pass,18,Page.Tasks,Page.Levels,Page.Ended):
            OpenMenu(Phase.Pass,Command.OpenPass,Page.Tasks,Page.Levels,Page.Ended);
        if(s.Page!=Page.Ended){
            s=Visit(s,Page.Tasks,check);
            s=Visit(s,Page.Levels,check);
            summary="已检查勋礼经验和等级奖励";
        }else summary="本期勋礼已结束";
        Require(check || s.PassReadyForExit,"勋礼仍有可领取提示，保留游戏。");
        // Keep the verified frame for the final recheck. Esc can leave this tab open.
        return s;
    }
}
