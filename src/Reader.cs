// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

enum Page { Unknown, Blocked, Login, Monthly, Received, World, Daily, Index, List, Entry, Prep, Team,
    Manual, Auto, Success, Failed, Tasks, Levels, LevelUp, Ended, ExitPrompt, Phone, Assignment, Warp }
enum Phase { Login, Guide, Prepare, Combat, Return, Training, Pass, Closing }

sealed class State {
    public readonly Page Page;
    public readonly string Info;
    public int Power=-1, Runs=-1, Cost=-1, Y=-1, X=-1, RowHash;
    public int Card=-1, Gift=-1, Points=-1, ClaimX=-1, ClaimY=-1;
    public bool Plus,Minus,Refill,Alert,TaskAlert;
    public int CardMask,GiftMask,AssignmentCard=-1;
    public bool Unclear,IncompletePrep;
    public Point GuideButton,PassButton;
    public Point MenuButton(Command action){
        return action==Command.OpenGuide?GuideButton:action==Command.OpenPass?PassButton:Point.Empty;
    }
    // The page can be stable while an icon disappears or the phone grid moves.
    public void VerifyButtons(State prior){
        if(!MatchesAction(prior,Command.OpenGuide))GuideButton=Point.Empty;
        if(!MatchesAction(prior,Command.OpenPass))PassButton=Point.Empty;
    }
    public bool DailyReadyForExit {
        get{return Page==Page.Daily && Points>=0 && Points<=500 && !Alert && !Unclear &&
            Card<0 && Gift<0 && CardMask==0 && GiftMask==0;}
    }
    public int CloseX=-1,CloseY=-1;
    public State(Page page,string info=""){Page=page; Info=info;}
    public bool IsGuide {get {return Page==Page.Index||Page==Page.List||Page==Page.Entry;}}
    public bool IsPass {get {return Page==Page.Levels||Page==Page.Tasks;}}
    public bool PassReadyForExit {
        get{return (Page==Page.Levels || Page==Page.Ended) && !Alert && !TaskAlert && ClaimX<0 && ClaimY<0;}
    }
    // RowHash is only a hint for finding the end of a scrollable list. A hover outline
    // or a single animated pixel must not change the identity of the page or the target.
    string Identity(int y){
        return String.Join("|",Page,Power,Runs,Cost,y,X,Card,Gift,Points,ClaimX,ClaimY,Plus,Minus,Alert,Refill,Info,CardMask,GiftMask,TaskAlert,AssignmentCard,Unclear);
    }
    public string Token {get{return Identity(Y);}}
    // A flickering notification or an unreadable total does not invalidate a
    // positively recognized claim button. Both observations must identify the
    // same slot. Never reuse a gift location when a task is now available.
    public bool SameDailyTarget(State next){
        if(Page!=Page.Daily || next.Page!=Page.Daily)return false;
        if(Card>=0 && Card<4)return next.Card==Card && (CardMask & next.CardMask & (1<<Card))!=0;
        return Card<0 && next.Card<0 && Gift>=0 && Gift<5 && next.Gift==Gift &&
               (GiftMask & next.GiftMask & (1<<Gift))!=0;
    }
    public string DailyDescription {
        get{
            if(Page!=Page.Daily)return ToString();
            return "活跃度 "+(Points<0?"暂未读清":Points.ToString())+
                   "，任务卡 "+(Card<0?"无":(Card+1).ToString())+
                   "，可领礼盒 "+(Gift<0?"无":((Gift+1)*100)+" 档")+"，礼盒标记 "+GiftMask+
                   (AssignmentCard>=0?"，委托卡 "+(AssignmentCard+1):"")+(Unclear?"，部分奖励未读清":"");
        }
    }
    public bool SameAssignmentControl(State next){
        return (Page==Page.Phone || Page==Page.Assignment) && next.Page==Page && ClaimX>=0 && next.ClaimX>=0 &&
               Math.Abs(next.ClaimX-ClaimX)<=12 && Math.Abs(next.ClaimY-ClaimY)<=9;
    }
    public bool HasExit {get{return Page==Page.Success && X>=595 && X<=675 && Y>=925 && Y<=1005;}}
    public bool SameExit(State next){
        return HasExit && next.HasExit && Math.Abs(X-next.X)<=6 && Math.Abs(Y-next.Y)<=5;
    }
    public bool MatchesAction(State next,Command action){
        if(action==Command.OpenGuide || action==Command.OpenPass){
            if(next.Page!=Page || (Page!=Page.World && Page!=Page.Phone))return false;
            var a=MenuButton(action);var b=next.MenuButton(action);
            return !a.IsEmpty && !b.IsEmpty && Math.Abs(a.X-b.X)<=8 && Math.Abs(a.Y-b.Y)<=6;
        }
        if(action==Command.Leave)return SameExit(next) &&
            (Power<0 || next.Power<0 || next.Power==Power || next.Power==Power+1) &&
            (Runs<1 || next.Runs<1 || next.Runs==Runs);
        if(Token==next.Token)return true;
        if(action==Command.Collect && IsPass && next.Page==Page && ClaimX>=775 && next.ClaimX>=775 &&
           Math.Abs(ClaimX-next.ClaimX)<=8 && Math.Abs(ClaimY-next.ClaimY)<=6 &&
           Alert==next.Alert && TaskAlert==next.TaskAlert)return true;
        if(action==Command.Back && Page==next.Page){
            if(Page==Page.Daily)return Card==next.Card && Gift==next.Gift && AssignmentCard==next.AssignmentCard;
            if(Page==Page.Phone || Page==Page.Assignment)return true;
        }
        // When the pointer enters a tile, the text baseline can shift slightly.
        // Keep the full name, map, cost, power and all other fields exact.
        bool category=action==Command.SelectCategory && Page==Page.Index && Y>=318 && Y<820 && next.Y>=318 && next.Y<820;
        bool entry=action==Command.SelectRow && Page==Page.Entry && Y>=340 && Y<=804 && next.Y>=340 && next.Y<=804;
        return (category||entry) && Math.Abs(Y-next.Y)<=3 && Token==next.Identity(Y);
    }
    public override string ToString(){
        string value=Page.ToString();
        switch(Page){
            case Page.Unknown: value="等待识别";break;
            case Page.Blocked: value="请接管";break;
            case Page.Login: value="列车登录页";break;
            case Page.Monthly: value="列车补给";break;
            case Page.Received: value="获得物品";break;
            case Page.World: value="大世界";break;
            case Page.Warp: value="跃迁页";break;
            case Page.Daily: value="每日实训"+(Points>=0?" · 活跃度 "+Points:"");break;
            case Page.Index: value="生存索引";break;
            case Page.List: value="副本列表";break;
            case Page.Entry: value="已找到目标";break;
            case Page.Prep: value="挑战设置";break;
            case Page.Team: value="配队页";break;
            case Page.Manual: value="自动战斗未开启";break;
            case Page.Auto: value="自动战斗中";break;
            case Page.Success: value="挑战成功";break;
            case Page.Failed: value="挑战失败";break;
            case Page.Tasks: value="勋礼任务";break;
            case Page.Levels: value="勋礼奖励";break;
            case Page.LevelUp: value="勋礼升级";break;
            case Page.Ended: value="勋礼已结束";break;
            case Page.ExitPrompt: value="退出游戏确认";break;
            case Page.Assignment: value=ClaimX<0?"委托页":"委托页有领取奖励按钮";break;
            case Page.Phone: value="手机菜单";break;
        }
        return value+(Info==""?"":" · "+Info)+(Power<0?"":" · "+Power+"/300")+
            (Runs<1?"":" · "+Runs+" 次")+(Cost<0?"":" · "+Cost+" 点");
    }
}
static partial class ScreenReader {
    class Ink {
        public string Text;
        public int X,Y;
    }
    static string Clean(string a){
        return Regex.Replace(a,@"\s+","").Replace('／','/').Replace('燧','隧').Replace('（','(').Replace('）',')')
            .Replace("Ⅵ","VI").Replace("Ⅴ","V");
    }
    static List<Ink> Lines(Bitmap b,int x,int y,int w,int h,int scale=2){
        var found=new List<Ink>();
        using(var part=b.Clone(new Rectangle(x,y,w,h),b.PixelFormat))
        using(var zoom=new Bitmap(part,w*scale,h*scale)){
            Vision.Recognize(zoom,line=>{
                if(!line.Words.Any())return;
                var first=line.Words.First().BoundingRect;
                var end=line.Words.Last().BoundingRect;
                found.Add(new Ink{Text=Clean(line.Text),X=x+(int)((first.X+end.X+end.Width)/2/scale),
                    Y=y+(int)((first.Y+first.Height/2)/scale)});
            });
        }
        return found;
    }
    static int Hash(Bitmap b,int x,int y,int w,int h){
        int hash=7;
        for(int j=y;j<y+h;j+=7)for(int i=x;i<x+w;i+=7)
            hash=unchecked(hash*31+(Light(b,i,j)<128?1:0));
        return hash;
    }
    static bool Active(Bitmap b,int x,int y) {
        int count=0;
        for(int j=-6;j<=6;j+=3)for(int i=-15;i<=15;i+=3)if(Light(b,x+i,y+j)>175)count++;
        return count>28;
    }
    static bool Match(Bitmap b,int x,int y,int w,int h,string pattern,params int[] scales){
        foreach(int scale in scales)if(Regex.IsMatch(Clean(Area(b,x,y,w,h,scale)),pattern))return true;
        return false;
    }
    // The Simplified Chinese OCR engine sometimes drops the two-digit "10" entirely.
    // Require a slim vertical 1 and a closed 0 on the same baseline, no third digit.
    static bool Ten(Bitmap b,int y){
        var columns=new List<int>();
        int top=100,bottom=-100;
        for(int x=1158;x<=1204;x++){
            bool ink=false;
            for(int j=-15;j<=15;j++)if(Light(b,x,y+j)<139){
                ink=true;top=Math.Min(top,j);bottom=Math.Max(bottom,j);
            }
            if(ink)columns.Add(x);
        }
        if(columns.Count<10 || bottom-top<13 || bottom-top>22 || Math.Abs(top+bottom)>10)return false;
        int l=columns.First(),r=columns.Last(),split=0,gap=0;
        for(int i=1;i<columns.Count;i++)if(columns[i]-columns[i-1]>gap){gap=columns[i]-columns[i-1];split=i;}
        if(gap<3 || gap>11 || split<3 || split>9 || r-l<17 || r-l>26 || r-columns[split]<8 || r-columns[split]>14)return false;
        int middle=(r+columns[split])/2;
        int good=0;
        for(int j=top+4;j<=bottom-3;j++){
            int stem=0,a=0,c=0;
            for(int x=l;x<=columns[split-1];x++)if(Light(b,x,y+j)<149)stem++;
            for(int x=columns[split];x<middle;x++)if(Light(b,x,y+j)<149)a++;
            for(int x=middle+1;x<=r;x++)if(Light(b,x,y+j)<149)c++;
            if(stem>=1 && stem<=5 && a>=1 && c>=1 && Light(b,middle,y+j)>166)good++;
        }
        return good>=6 && Light(b,middle,y+top+1)<175 && Light(b,middle,y+bottom-1)<175;
    }
    static State FindTarget(Bitmap b,Target t,int power){
        int category=-1;
        foreach(int scale in new[]{1,2,3}){
            foreach(Ink l in Lines(b,254,305,236,532,scale)){
                if(l.Text.Contains(Clean(t.Category)) && l.Y>=318 && l.Y<820){category=l.Y;break;}
            }
            if(category!=-1)break;
        }
        bool chosen=category>0 && Light(b,467,category)<105 && Light(b,490,category+9)<105;
        if(!chosen){
            return new State(Page.Index,category<0?"寻找 "+t.Category:"定位 "+t.Category){
                Power=power,Y=category,RowHash=Hash(b,260,316,134,508)};
        }
        // The list can start at any offset. Read each caption and the map just below it.
        var rows=Lines(b,760,305,310,535,3);
        if(!rows.Any(z=>z.Text.Contains(t.Name))){
            rows=Lines(b,760,305,310,535,1);
            if(!rows.Any(z=>z.Text.Contains(t.Name)))rows=Lines(b,760,305,310,535,2);
        }
        var valid=new List<int>();
        foreach(var name in rows.Where(a=>a.Text.Contains(t.Name))){
            int y=name.Y+18;
            if(y<340||y>804)continue;
            if(!rows.Any(a=>a.Y>name.Y+19 && a.Y<name.Y+56 && a.Text.Contains(t.AreaKey)) &&
               !Match(b,800,y-3,266,45,Regex.Escape(t.AreaKey),2,3) &&
               !Match(b,801,y,Math.Min(265,44+t.AreaKey.Length*21),38,Regex.Escape(t.AreaKey),2,3,1))continue;
            string unit=t.Cave?@"^[4厶]0$":@"^10$";
            if(!Match(b,1155,y-22,52,44,unit,3,2,4,1) && !Match(b,1156,y-20,43,42,unit,3,2,4,1) &&
               (t.Cave || !Ten(b,y)))continue;
            if(!Match(b,1354,y-21,57,42,"^进入$",3,2,4) && !Match(b,1340,y-27,92,55,"^进入$",2,3,1))continue;
            if(!Active(b,1327,y))continue;
            valid.Add(y);
        }
        if(valid.Count>1)return new State(Page.Blocked,"找到两个相同的关卡入口");
        if(valid.Count==1)return new State(Page.Entry,t.Key){Y=valid[0],Power=power,Cost=t.Unit};
        return new State(Page.List,t.Category){Power=power,RowHash=Hash(b,775,352,206,467)};
    }
    static bool Heading(Bitmap b,Target t){
        string head="^"+t.Name+".{0,2}"+(t.Cave?"侵蚀隧洞":"拟造花萼(\\("+(t.Golden?"金":"赤")+"\\))?")+"难度"+t.Difficulty+"$";
        if(Match(b,1065,106,t.Cave?370:530,88,head,3,2,1))return true;
        return Match(b,1065,108,532,47,head.Split(new[]{"难度"},StringSplitOptions.None)[0]+"$",2,3) &&
               Match(b,1075,154,129,36,"^难度"+t.Difficulty+"$",3,2,4);
    }
    // Read the actual price independently of the slider. OCR sometimes drops
    // the 4 in ×240, or returns ×厶0, especially next to the resource icon.
    internal static int PriceText(string raw){
        return Count(Clean(raw).Replace('厶','4'),@"^[x×X]?([1-9][0-9]{1,2})$",240);
    }
    static int ReadPrice(Bitmap b,int width,int scale,bool digitsOnly){
        string text=digitsOnly?Area(b,1224,954,39,32,scale):Area(b,1207,950,63,39,scale);
        int value=PriceText(text);
        if(value<100 && width>24 || value>=100 && width<22)return -1;
        return value;
    }
    static int ChallengePrice(Bitmap b){
        int left=1263,right=1223;
        for(int x=1224;x<1263;x++){
            int ink=0;
            for(int y=958;y<=981;y++){
                // The separator is a column of dots, not a continuous stroke.
                ink=Light(b,x,y)<145?ink+1:0;
                if(ink>=4){left=Math.Min(left,x);right=x;break;}
            }
        }
        // Ignore the multiplier and dotted separator. A wide three-digit
        // price cannot be 20 even if two OCR scales omit the middle digit.
        int width=right-left+1;
        if(width<12 || width>37)return -1;
        int candidate=-1,votes=0;
        foreach(int scale in new[]{3,4,2,5,6}){
            int read=ReadPrice(b,width,scale,false);
            if(read<0)read=ReadPrice(b,width,scale,true);
            if(read<0)continue;
            if(candidate>=0 && read!=candidate)return -1;
            candidate=read;
            if(++votes==2)return candidate;
        }
        return -1;
    }
    internal static int RunsText(string raw,int max){
        return Count(Clean(raw).Replace('厶','4'),@"^挑战次数[：:]?([1-9]|1[0-9]|2[0-4])$",max);
    }
    static State Prepare(Bitmap b,Target t,bool returning){
        if(!Heading(b,t))return new State(Page.Unknown,"请核对 "+t.Name+" 和难度 "+t.Difficulty);
        if(returning)return new State(Page.Prep,t.Name+" · 已返回挑战设置");
        int runs=-1;
        foreach(int scale in new[]{3,2,4,1}){
            runs=RunsText(Area(b,1320,847,114,32,scale),t.Max);
            if(runs<1)runs=RunsText(Area(b,1298,846,151,34,scale),t.Max);
            if(runs>0)break;
        }
        int cost=ChallengePrice(b),p=Power(b);
        var issues=new List<string>();
        if(runs<1)issues.Add("未读清挑战次数");
        if(cost<1)issues.Add("未能确认挑战按钮左侧的费用");
        else if(runs>0 && cost!=runs*t.Unit)issues.Add("费用与次数不符，应为 "+runs*t.Unit+" 点");
        if(p<0)issues.Add("未读清右上角开拓力 /300");
        // The position is independent evidence for the number shown by OCR.
        if(t.Cave && runs>0){
            int pos=1195+(runs-1)*71;
            if(Light(b,pos,885)<190 || (runs==6 && Light(b,1618,885)>158) || Light(b,98,630)<160)
                issues.Add("滑块或难度不符");
        }
        if(issues.Count==0 && cost<=p && !(Active(b,1394,970) && Match(b,1410,943,126,54,"^挑战$",3,2,1)))
            issues.Add("未看到挑战按钮");
        if(issues.Count>0)
            return new State(Page.Unknown,String.Join("，",issues)){Power=p,Runs=runs,Cost=cost,IncompletePrep=true};
        var sw=b.GetPixel(1629,824);
        bool bright=sw.R>200 && sw.G>140 && sw.B<170 && Light(b,1653,823)>200;
        return new State(Page.Prep,t.Key){Power=p,Runs=runs,Cost=cost,Refill=bright,
            Plus=Active(b,1636,885),Minus=Active(b,1110,885)};
    }
    // All coordinates refer to the normalized 1707 x 1067 client. Allow for
    // resampling by measuring the brightest part of each stroke, not one pixel.
    static int Stroke(Bitmap b,int x,int y,bool vertical=true){
        int dx=vertical?1:0,dy=1-dx;
        return Math.Max(Light(b,x,y),Math.Max(Light(b,x-dx,y-dy),Light(b,x+dx,y+dy)));
    }
    static State Combat(Bitmap b,out string reason){
        int pause=0,flag=0;
        for(int y=36;y<=48;y++){
            int bars=Math.Min(Stroke(b,1649,y),Stroke(b,1659,y));
            if(bars>=155 && bars-Light(b,1654,y)>=65)pause++;
        }
        for(int y=16;y<=23;y++){
            int ink=Math.Min(Stroke(b,60,y),Stroke(b,70,y));
            int margin=Math.Max(Light(b,55,y),Light(b,76,y));
            if(ink>=155 && ink-margin>=75)flag++;
        }
        reason="";
        if(pause<9 || flag<5){
            reason=pause<9?"右上角暂停键未显示":"左上角战斗旗帜未显示";
            return null;
        }
        // A lit toggle can have a moving gold highlight over a grey outline.
        // Check colour before testing the shape of the unlit bow tie.
        int gold=0,warm=0,flash=0;
        for(int x=1547;x<1584;x++)for(int y=31;y<53;y++){
            Color c=b.GetPixel(x,y);
            if(c.R>185 && c.G>160 && c.R>c.B+36)gold++;
            if(c.R>140 && c.G>115 && c.R>c.B+27)warm++;
            if((c.R+c.G+c.B)/3>180)flash++;
        }
        if(gold>=40 && flash>=45 && flash<450)return new State(Page.Auto);
        int sides=0,diagonals=0;
        for(int side=-1;side<=1;side+=2){
            int gap=Light(b,1565+side*9,42);
            for(int y=36;y<=48;y++){
                int edge=Stroke(b,1565+side*14,y);
                if(edge>=76 && edge<180 && edge-gap>=30)sides++;
            }
            for(int d=5;d<=10;d++)for(int sign=-1;sign<=1;sign+=2){
                int line=Stroke(b,1565+side*d,42+sign*((d+1)/2),false);
                if(line>=74 && line<180 && line-gap>=25)diagonals++;
            }
        }
        if(gold<4 && warm<10 && flash<14 && sides>=19 && diagonals>=15)
            return new State(Page.Manual);
        reason="自动开关不清晰，金色 "+gold+"，亮点 "+flash+"，边线 "+sides+"/26，交叉线 "+diagonals+"/24";
        return null;
    }
    static State Team(Bitmap b){
        // Keep all four checks. Alternate crops avoid including the adjacent
        // elemental icons or the animated border of the start button.
        if(!Active(b,1400,968))return new State(Page.Unknown,"开始挑战按钮未亮起");
        if(!Match(b,1450,115,92,44,"建议属性",3,2,1) &&
           !Match(b,1448,120,97,32,"建议属性",4,2,1) &&
           !(Match(b,1450,115,92,44,"^建议[届屈]性$",3,4) &&
             Match(b,1448,120,97,32,"^建议[届屈]性$",2,5)))
            return new State(Page.Unknown,"未读清建议属性");
        if(!Match(b,1100,947,137,46,"编队",3,2) &&
           !Match(b,1111,952,119,36,"编队",4,2,1))
            return new State(Page.Unknown,"未读清快速编队");
        if(!Match(b,1422,944,140,50,"开始.?战",3,2) &&
           !Match(b,1434,951,111,36,"开始.?战",5,4,2,1) &&
           !Match(b,1429,948,119,44,"^开始挑?战$",5,3))
            return new State(Page.Unknown,"未读清开始挑战");
        return new State(Page.Team,"沿用当前已选队伍");
    }
    internal static void LocateGuideClose(Bitmap b,State state){
        // The four diagonal white arms surround a small gap. Reject icons with
        // bright horizontal or vertical strokes in the same area.
        if(state.Page!=Page.Daily)return;
        for(int dy=0;dy<=15;dy+=3)foreach(int sign in new[]{1,-1}){
            int y=68+sign*dy;
            for(int x=1640;x<=1670;x+=2){
                int good=0;
                for(int d=6;d<=14;d+=2){
                    if(Light(b,x+d,y)>170 || Light(b,x-d,y)>170 || Light(b,x,y+d)>170 || Light(b,x,y-d)>170)continue;
                    for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                        if(Stroke(b,x+i*d,y+j*d)>180)good++;
                }
                if(good>=16){state.CloseX=x;state.CloseY=y;return;}
            }
        }
    }
    static bool WarpScreen(Bitmap b,string title){
        // OCR can drop the short two-character heading. In that case require
        // both the single and ten-pull controls in the lower action bar.
        if(title.Length>0 && !title.Contains("迁"))return false;
        foreach(var scale in new[]{1,2}){
            var bar=Clean(Area(b,850,805,843,246,scale));
            bool single=Regex.IsMatch(bar,"跃迁(1|一)次"),ten=Regex.IsMatch(bar,"跃迁(10|十)次");
            if(!single && !ten)continue;
            return (single && ten) || title.Contains("跃迁") ||
                Match(b,24,22,460,106,"跃迁",2,1) || Match(b,70,40,90,40,"^跃迁$",4);
        }
        return false;
    }
    static bool UnsafePrompt(string center){
        return Regex.IsMatch(center,@"验证码|登录账号|重新登录|短信验证|扫码登录|安全验证|请输入密码|支付|补充开拓力|恢复开拓力|是否使用|确认购买|是否消耗|是否退出|是否.{0,10}(跃迁|兑换|购买)|确认(跃迁|兑换)|消耗.{0,10}(星琼|古老梦华|专票|通票)|网络异常|重试|背包已满|达到上限.{0,5}分解|资源更新|断开连接|自选奖励|请选择|取消.{0,15}(确定|确认)");
    }
    public static State Read(Bitmap b,Target t,Phase phase){
        return ReadWithContext(b,t,phase,false);
    }
    internal static State ReadWithContext(Bitmap b,Target t,Phase phase,bool afterSupply){
        if(b.Width!=1707 || b.Height!=1067)throw new InvalidOperationException("画面未按 16∶10 校准");
        if(phase==Phase.Combat || phase==Phase.Return || phase==Phase.Login){
            string resultInfo;
            var result=Settlement(b,out resultInfo);
            if(result!=null)return result;
            if(phase==Phase.Combat){
                string reason;
                var fight=Combat(b,out reason);
                if(fight!=null)return fight;
                if(Match(b,630,153,440,242,"挑战失败|战斗失败",1))return new State(Page.Failed);
                return new State(Page.Unknown,resultInfo+"，"+reason);
            }
        }
        if(phase==Phase.Closing)return ExitDialog(b);
        string center=Area(b,464,318,779,420,1);
        if(UnsafePrompt(center))
            return new State(Page.Blocked,"出现确认、验证或资源弹窗");
        if(phase==Phase.Login||phase==Phase.Training||phase==Phase.Pass){
            var popup=Popup(b,center,phase,afterSupply);
            if(popup!=null)return popup;
        }
        bool guideIcon=GuideButton(b);
        if(World(b,guideIcon))return new State(Page.World){
            GuideButton=guideIcon?GuideIcon:Point.Empty,
            PassButton=PassButton(b)?PassIcon:Point.Empty
        };
        string title=Clean(Area(b,36,43,168,59));
        // A blurred title may lose a character next to the icon. Read the
        // text on its own. The selected tab or stage heading is still required.
        bool guide=title.Contains("星际和平指南") ||
            ((title.Contains("每日实训") || title.Contains("生存索引")) && Match(b,82,37,118,32,"际和平指南",2,5));
        string category=t.Cave?"侵蚀隧洞":"拟造花萼";
        bool stage=title.Contains(category) ||
            ((phase==Phase.Prepare || phase==Phase.Return || phase==Phase.Login) &&
             !guide && !title.Contains("队伍") && Match(b,85,41,186,58,category,3,2,4));
        // Recover only from identified menus. A Warp screen can only authorize Esc.
        if(phase!=Phase.Prepare && !guide){
            if(title.Contains("无名勋礼") || title.Contains("无名客的赠礼"))return Honor(b,title);
            if(WarpScreen(b,title))return new State(Page.Warp);
            if(phase==Phase.Login){
                if(stage)return Prepare(b,t,true);
                var login=Login(b,center);
                return login.Page!=Page.Unknown?login:Phone(b)??login;
            }
            if(phase==Phase.Pass)return Phone(b)??Honor(b,title);
        }
        if(phase==Phase.Prepare||phase==Phase.Return){
            if(stage)return Prepare(b,t,phase==Phase.Return);
            if(phase==Phase.Prepare && !guide){
                if(title.Contains("队伍") || Match(b,86,41,61,29,"队伍",4,2,1))return Team(b);
                return new State(Page.Unknown,"未读清挑战设置或队伍标题");
            }
        }
        if(!guide){
            if(phase==Phase.Training)return AssignmentOrPhone(b,title,center);
            return Phone(b)??new State(Page.Unknown);
        }
        if(title.Contains("每日实训") && Light(b,280,232)>180 && Light(b,389,233)<110 &&
            new[]{612,836,1063,1305}.Count(x=>Light(b,x,358)>175)>=3)
        {
            State daily=phase==Phase.Training?Training(b):new State(Page.Daily);
            LocateGuideClose(b,daily);
            return daily;
        }
        if(title.Contains("生存索引") && Light(b,385,238)>180 && Light(b,290,231)<120)
            return phase==Phase.Guide || phase==Phase.Prepare?FindTarget(b,t,Power(b)):new State(Page.Index);
        return new State(Page.Unknown,"指南标签未核实");
    }
}
