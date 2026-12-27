// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

static partial class ScreenReader {
    static bool Red(Bitmap b,int x,int y,int w,int h){
        int n=0;
        for(int j=y;j<y+h;j+=2)for(int i=x;i<x+w;i+=2){
            Color c=b.GetPixel(i,j);
            if(c.R>=177 && c.G<103 && c.B<107 && ++n>=10)return true;
        }
        return false;
    }
    static int Gold(Bitmap b,int x,int y,int w,int h){
        int n=0;
        for(int j=y;j<y+h;j+=2)for(int i=x;i<x+w;i+=2){
            Color c=b.GetPixel(i,j);
            if(c.R>=210 && c.G>119 && c.B<161 && c.R>c.B+66 && c.R>c.G+6)n++;
        }
        return n;
    }
    // Identify the assignment and its own navigation button in the SAME column.
    // The daily cards reorder after a claim. A lone "前往" is never sufficient.
    static int AssignmentCard(Bitmap b){
        for(int i=0;i<4;i++){
            int x=374+298*i;
            if(!Active(b,x-40,788) || Gold(b,x-69,774,138,29)>=330)continue;
            if(!Match(b,x-126,467,252,147,@"派遣.{0,6}委[托託]|[收领]取.{0,5}委[托託].{0,2}奖励",2,1,3))continue;
            if(Match(b,x-24,764,87,48,@"^[^一-鿿]{0,2}前往$",3,2,1) ||
               Match(b,x-45,766,126,44,@"^[^一-鿿]{0,3}前往$",2,3))return i;
        }
        return -1;
    }
    static State AssignmentOrPhone(Bitmap b,string title,string center){
        // Both the page title and the controls use text, independent of the
        // material, elapsed time, characters or phone wallpaper.
        var heading=title+Clean(Area(b,24,22,460,106,2));
        string lower=Clean(Area(b,155,734,1507,310,1));
        bool identified=heading.Contains("委托") ||
            (Regex.IsMatch(lower,"委托派遣中|更换委托|修改委托|委托数量|委托上限|调整委托") &&
             Regex.IsMatch(center+lower,"每小时|领取奖励|委托派遣中|委托奖励"));
        if(identified){
            if(Regex.IsMatch(center,"确认更换|是否更换|请选择委托|确定放弃|是否放弃|确认派遣"))
                return new State(Page.Blocked,"委托设置或确认弹窗");
            foreach(int scale in new[]{2,1,3}){
                var words=Lines(b,905,710,766,331,scale);
                var claims=words.Where(a=>a.X>=1010 && a.X<1630 && a.Y>750 && a.Y<1018 &&
                    Regex.IsMatch(a.Text,@"^[^一-鿿]{0,4}(一键)?领取(委托)?奖励$")).ToArray();
                if(claims.Length>1)return new State(Page.Blocked,"委托领取按钮不唯一");
                if(claims.Length!=1)continue;
                Ink q=claims[0];
                if(words.Any(a=>Math.Abs(a.Y-q.Y)<40 && Math.Abs(a.X-q.X)<140 &&
                    Regex.IsMatch(a.Text,"购买|消耗|派遣|切换|修改|更换|放弃|取消|确认")))
                    return new State(Page.Blocked,"委托奖励旁有其他操作");
                if(Active(b,q.X-70,q.Y) || Active(b,q.X+67,q.Y) || Gold(b,q.X-80,q.Y-11,160,22)>150)
                    return new State(Page.Assignment){ClaimX=q.X,ClaimY=q.Y};
            }
            return new State(Page.Assignment,Regex.IsMatch(lower+center,"委托派遣中|暂无可领取|暂无奖励")?
                "当前无可领取奖励":"未见可用的领取奖励按钮");
        }
        return Phone(b)??new State(Page.Unknown,"等待实训、手机菜单或委托页");
    }
    static Point AppButton(Ink[] apps,params string[] names){
        var matches=apps.Where(a=>names.Contains(a.Text)).ToArray();
        if(matches.Length!=1)return Point.Empty;
        var label=matches[0];
        if(label.X<=935 || label.X>=1660 || label.Y<=235 || label.Y>=987)return Point.Empty;
        return new Point(label.X,label.Y-39);
    }
    // Do not assume the phone wallpaper, app order or season. Require several
    // independent app labels in the grid, then one unambiguous target.
    static State Phone(Bitmap b){
        State phone=null;
        int best=-1;
        foreach(int scale in new[]{1,2}){
            var apps=Lines(b,900,170,787,821,scale).ToArray();
            int labels=apps.Where(a=>Regex.IsMatch(a.Text,@"^(背包|任务|好友|智库|成就|角色|跃迁|队伍编成|短信|商店|旅情事记|书架|教程|合成|星际和平指南|指南|地图|无名勋礼|活动|拍照|委托)$"))
                .Select(a=>a.Text).Distinct().Count();
            if(labels<4)continue;
            var guide=AppButton(apps,"星际和平指南","指南");
            var pass=AppButton(apps,"无名勋礼");
            var assignment=AppButton(apps,"委托");
            int found=(guide.IsEmpty?0:1)+(pass.IsEmpty?0:1)+(assignment.IsEmpty?0:1);
            if(found<=best)continue;
            phone=new State(Page.Phone){GuideButton=guide,PassButton=pass};
            if(!assignment.IsEmpty){phone.ClaimX=assignment.X;phone.ClaimY=assignment.Y;}
            best=found;
            if(best==3)break;
        }
        return phone;
    }
    static State Training(Bitmap b){
        var s=new State(Page.Daily);
        int points=0;
        bool unclear=false;
        for(int i=0;i<5;i++){
            int x=566+i*216;
            bool note=Red(b,x+6,294,29,31);
            int mid=Gold(b,x-17,315,34,31);
            int total=Gold(b,x-25,305,50,50);
            // A pending gift has a filled gold disk and red notification.
            // A claimed gift only has a thin orange outline and checkmark.
            // An orange ring or checkmark alone is not a live gift. The red
            // badge distinguishes it from the already collected milestone.
            if(note && total>=110 && mid>=40){
                s.Gift=i;s.GiftMask|=1<<i;points=(i+1)*100;
            }
            else if(note){unclear=true;}
            else if(total>31 && mid>5){points=(i+1)*100;}
        }
        s.Points=unclear?-1:points;
        for(int i=0;i<4;i++){
            int x=374+i*298;
            if(Gold(b,x-69,774,138,29)<330)continue;
            if(!Match(b,x-24,768,84,40,"^[领領]取$",3,2,4,1) &&
               !Match(b,x-38,762,114,54,"^[领領]取$",2,3,1) && !Match(b,x-20,766,72,44,"^领取$",3,2)){
                unclear=true;
                continue;
            }
            s.CardMask|=1<<i;
            if(s.Card<0)s.Card=i;
        }
        s.Alert=Red(b,337,207,30,29);
        s.Unclear=unclear || (s.Card<0 && s.Gift<0 && s.Alert);
        if(s.Card<0 && s.Points<500 && s.Gift<4)s.AssignmentCard=AssignmentCard(b);
        return s;
    }
    static State Login(Bitmap b,string center){
        string prompt=Area(b,627,819,453,228,2);
        if(Regex.IsMatch(prompt,"点击进入|点击开始游戏|点击任意处进入|点击屏幕进入|点击开始|开始游戏|^点击入$") ||
           Match(b,737,929,232,127,"点击进入|点击开始游戏|开始游戏",3,1)){
            string right=Area(b,1460,74,244,806,1)+Area(b,1488,164,174,589,1);
            if(Regex.IsMatch(center+right,"账号登录|账号密码|手机登录|请输入|同意并|用户协议|切换服务器|下载资源|实名认证|验证码"))
                return new State(Page.Blocked,"需要手动登录或更新");
            if(Regex.IsMatch(prompt,"点击进入|点击任意处进入|点击屏幕进入")||Regex.IsMatch(right,"登出|反馈|设置|退出"))
                return new State(Page.Login);
        }
        return new State(Page.Unknown,"等待列车页或角色主界面");
    }
    static State Popup(Bitmap b,string center,Phase phase,bool afterSupply){
        // Restrict dismissal to game overlays with their own identifying text.
        string hint=Area(b,563,713,581,234,1);
        if(phase==Phase.Login){
            string headText=Area(b,540,85,626,322,1);
            string loginText=headText+center+hint;
            bool supply=Regex.IsMatch(loginText,"列车补给|今日补给|每日补给|今日物资");
            if((supply || afterSupply) && Regex.IsMatch(loginText,"购买|续费|开通|支付|解锁|充值|自选|确认消耗|是否使用|请选择"))
                return new State(Page.Blocked,"登录奖励界面出现需确认的选项");
            if(Regex.IsMatch(hint,"点击.{0,7}领取今日(补给|物资)") ||
               (supply && Regex.IsMatch(hint+center,"点击.{0,7}领取|点击空[白臼]处|剩余时间|剩余天数")))
                return new State(Page.Monthly);
        }
        const string dismiss="点击(任意)?空[白臼](处|区域)?(关闭|继续)";
        if(Regex.IsMatch(hint,dismiss) || Match(b,712,733,281,84,dismiss,2,1,3) ||
           Match(b,640,732,427,172,dismiss,2)){
            string head=Area(b,552,87,603,334,2);
            string all=head+center+Area(b,753,179,201,73,1)+Area(b,753,179,201,73,3);
            if(Regex.IsMatch(all+hint,"购买|支付|自选|选择奖励|充值|分解|未解锁|详情|确认消耗"))return new State(Page.Blocked,"需人工处理弹窗");
            if(phase==Phase.Pass && Regex.IsMatch(all,"勋礼等级|勋礼升级|等级提升|等级提高|等级上升|恭喜升级"))
                return new State(Page.LevelUp);
            const string earned="[获荻莰]得物品|获得奖励|获得道具|获得如下|获得以下|列车补给|无名客的经验";
            if(Regex.IsMatch(all,earned) || Match(b,758,238,191,79,earned,2,3,4,1))
                return new State(Page.Received);
            if(phase==Phase.Training && Regex.IsMatch(head,"委托报告|委托完成|委托结算|委托奖励") &&
               !Regex.IsMatch(all+hint,"确认|取消|更换|选择|再次派遣|解锁"))
                return new State(Page.Received,"委托奖励提示");
            // The reward animation can obscure the title while the dismissal instruction
            // is still readable. Only trust it in the known post-supply login sequence.
            if(phase==Phase.Login && afterSupply && !Regex.IsMatch(all+hint,"确定|确认|取消|选择|续费|开通|兑换"))
                return new State(Page.Received,"月卡后空白处提示");
        }
        return null;
    }
    // Used only after a normal close request to the verified game process.
    // An unknown or ambiguous dialog is left alone, including logout and shop dialogs.
    static State ExitDialog(Bitmap b){
        var unknown=new State(Page.Unknown,"未认出标准退出游戏确认框");
        var text=Clean(Area(b,355,260,995,565,1));
        if(Regex.IsMatch(text,"购买|支付|消耗|登录|账号|注销|切换|挑战|离开关卡|重新开始|放弃|战斗|分解|奖励|充值"))return unknown;
        if(!Regex.IsMatch(text,"(确定|确认|是否)(要|确定|确认)?退出游戏") &&
            !Match(b,486,323,735,258,"(确定|确认|是否)(要|确定|确认)?退出游戏",2,3))return unknown;
        foreach(int scale in new[]{2,1,3}){
            var lines=Lines(b,385,521,939,285,scale);
            var cancel=lines.Where(q=>q.X>=460 && q.X<=810 && Regex.IsMatch(q.Text,"^[^一-鿿]{0,3}取消$")).ToArray();
            var ok=lines.Where(q=>q.X>=885 && q.X<=1255 && Regex.IsMatch(q.Text,"^[^一-鿿]{0,3}(确定|确认|退出游戏)$")).ToArray();
            if(cancel.Length==1 && ok.Length==1 && Math.Abs(cancel[0].Y-ok[0].Y)<=10 &&
               Active(b,cancel[0].X-52,cancel[0].Y) && Active(b,ok[0].X-52,ok[0].Y))
                return new State(Page.ExitPrompt){X=ok[0].X-52,Y=ok[0].Y};
        }
        return unknown;
    }
    static int Underline(Bitmap b,int x){
        int best=0;
        for(int y=89;y<=116;y++){
            int n=0;
            for(int i=-34;i<=34;i++)if(Light(b,x+i,y)>199)n++;
            best=Math.Max(best,n);
        }
        return best;
    }
    static State Honor(Bitmap b,string title){
        string top=Clean(Area(b,0,0,540,167,1));
        string id=title+top;
        if(!id.Contains("无名勋礼") && !id.Contains("无名客的赠礼"))id+=Area(b,84,33,180,75,2);
        if(!id.Contains("无名勋礼") && !id.Contains("无名客的赠礼"))return new State(Page.Unknown,"等待无名勋礼");
        int left=Underline(b,768),right=Underline(b,853);
        bool levels=left>58 && right<31;
        bool tasks=right>58 && left<31;
        if(!levels && !tasks)return new State(Page.Unknown,"勋礼页签位置未核实");
        if((tasks && id.Contains("奖励"))||(levels && id.Contains("任务")))return new State(Page.Unknown,"勋礼切换中");
        var side=Area(b,95,292,345,510,1);
        string details=Area(b,273,165,1170,166,1);
        if(Regex.IsMatch(details,"本期已结束|本期勋礼已结束|勋礼已结束"))return new State(Page.Ended);
        if(tasks && !Regex.IsMatch(id+side,"任务|本周任务|本期任务"))return new State(Page.Unknown,"任务页内容不清晰");
        if(levels && !Regex.IsMatch(id+side,"奖励|无名客的赠礼|无名客的荣勋"))return new State(Page.Unknown,"奖励页内容不清晰");
        State s=new State(tasks?Page.Tasks:Page.Levels);
        s.TaskAlert=Red(b,858,28,45,40);
        s.Alert=tasks?s.TaskAlert:Red(b,773,28,45,40);
        // Use the text bounds, never the location or colour of the purchase or unlock button.
        foreach(int scale in new[]{2,1,3}){
            var lines=Lines(b,705,746,973,294,scale);
            var claims=lines.Where(q=>Regex.IsMatch(q.Text,@"^[^一-鿿]{0,4}(一键领取|全部领取)(奖励)?[^一-鿿]{0,3}$") &&
                q.X>=775 && q.X<1640 && q.Y>=770 && q.Y<=1015).ToArray();
            if(claims.Length>1)return new State(Page.Blocked,"有多个勋礼领取按钮");
            if(claims.Length==0)continue;
            Ink claim=claims[0];
            if(lines.Any(a=>Math.Abs(a.Y-claim.Y)<30 && Math.Abs(a.X-claim.X)<126 &&
                Regex.IsMatch(a.Text,"购买|解锁|荣勋|开通|升级|兑换")))return new State(Page.Blocked,"领奖按钮与付费区域重叠");
            // Ignore a disabled grey button. The click is inside the verified bright area,
            // to the left of the text so it will not mask the second recognition pass.
            int gold=Gold(b,claim.X-65,claim.Y-10,130,20);
            if(gold<155 && (!s.Alert || !Active(b,claim.X-54,claim.Y)))continue;
            s.ClaimX=claim.X;s.ClaimY=claim.Y;
            break;
        }
        if(s.ClaimX<0 && s.Alert)return new State(Page.Unknown,"勋礼有红点，但未核实一键领取");
        return s;
    }
}
