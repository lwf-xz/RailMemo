// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Collections.Generic;

// 一级选择、费用、连刷上限与对应的游戏入口。未适配的类型只允许看预算和只领奖。
sealed class FarmKind {
    public readonly string Label, Category, Difficulty;
    public readonly int Unit, Max;
    public readonly bool CanFarm;
    public readonly string[] Filters;
    FarmKind(string label,string category,int unit,int max,string difficulty,bool canFarm,params string[] filters){
        Label=label; Category=category; Unit=unit; Max=max; Difficulty=difficulty; CanFarm=canFarm; Filters=filters;
    }
    public static readonly FarmKind Relic=new FarmKind("遗器","侵蚀隧洞",40,6,"VI",true);
    public static readonly FarmKind Gold=new FarmKind("经验与信用点","拟造花萼（金）",10,24,"V",true,"角色经验","光锥经验","信用点");
    public static readonly FarmKind Planar=new FarmKind("位面饰品","饰品提取",40,6,"V",false);
    public static readonly FarmKind Trace=new FarmKind("行迹材料","拟造花萼（赤）",10,24,"VI",true,
        "毁灭","巡猎","智识","同谐","虚无","存护","丰饶","记忆","欢愉");
    public static readonly FarmKind Ascension=new FarmKind("角色晋阶材料","凝滞虚影",30,8,"IV",false,
        "物理","火","冰","雷","风","量子","虚数");
    public static readonly FarmKind Weekly=new FarmKind("行迹高级材料","历战余响",30,3,"VI",false);
    public static readonly FarmKind[] All={Relic,Gold,Planar,Trace,Ascension,Weekly};
    public string Rate {
        get {return Unit+" 点 / 次   ·   "+(this==Weekly?"每周共享 3 次奖励":"最多 "+Max+" 次连续挑战");}
    }
    public int Fit(int oldBudget){
        return oldBudget<=0?oldBudget:Math.Min(oldBudget/Unit,Max)*Unit;
    }
}

sealed class Target {
    // 不用界面文案做识别。保留原版的地图短名和关卡键以兼容旧设置。
    public readonly FarmKind Kind;
    public readonly string Name, Map, AreaKey, Filter;
    public string Title {get; private set;}
    public string Detail {get; private set;}
    public DropIcon[] Drops {get; private set;}
    readonly string search;
    public int Unit {get{return Kind.Unit;}}
    public int Max {get{return Kind.Max;}}
    public string Category {get{return Kind.Category;}}
    public string Difficulty {get{return Kind.Difficulty;}}
    public bool Cave {get{return Kind==FarmKind.Relic;}}
    public bool Golden {get{return Kind==FarmKind.Gold;}}
    public string Key {get{return Map==""?Category+"·"+Name:Name+"·"+Map;}}
    public override string ToString(){return Title+"    "+Detail;}
    static string Clean(string s){
        return new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
    }
    public bool Matches(string query){
        return (query??"").Split((char[])null,StringSplitOptions.RemoveEmptyEntries)
            .All(term=>search.Contains(Clean(term)));
    }
    Target(FarmKind kind,string name,string map,string title,string detail,string rewards,string filter="",string areaKey=null,string aliases=""){
        Kind=kind; Name=name; Map=map; AreaKey=areaKey??map;
        Title=title; Detail=detail; Filter=filter;
        Drops=rewards.Split('/').Select(item=>DropIcon.For(item.Trim())).ToArray();
        search=Clean(title+" "+detail+" "+filter+" "+name+" "+map+" "+aliases+" "+rewards);
    }
    static Target CaveOf(string name,string map,string sets,string key=null,string fullMap=null,string aliases=""){
        return new Target(FarmKind.Relic,name+"之径",map,sets,name+"之径   ·   "+(fullMap??map),sets,"",key,aliases);
    }
    static void Gold(List<Target> list,string name,string type,string drops,string aliases,params string[] maps){
        string[] worlds={"二相乐园","翁法罗斯","匹诺康尼","仙舟「罗浮」","雅利洛-Ⅵ"};
        for(int i=0;i<worlds.Length;i++){
            string[] parts=maps[i].Split('|');
            string place=parts.Length>1?parts[1]:parts[0];
            string title=type+(drops.Length==0?"":"   ·   "+drops);
            list.Add(new Target(FarmKind.Gold,name+"之蕾",parts[0],title,name+"之蕾   ·   "+worlds[i]+"   ·   "+place,
                drops.Length==0?type:drops,type,parts.Length>2?parts[2]:null,aliases));
        }
    }
    static Target Red(string path,string map,string drops,string key=null,string fullMap=null,string aliases=""){
        // 共享书名只显示一次，图标提示和搜索保留材料全名。
        string title=drops.Replace(" / 《绒绒号》"," / ");
        return new Target(FarmKind.Trace,path+"之蕾",map,title,path+"之蕾   ·   "+(fullMap??map),drops,path,key,aliases);
    }
    static Target Ornament(string stage,string sets){
        return new Target(FarmKind.Planar,stage,"",sets,stage+"   ·   位面球 / 连结绳",sets);
    }
    static Target Shadow(string element,string material,string shape,string enemy){
        return new Target(FarmKind.Ascension,shape+"之形","",element+"   ·   "+material,shape+"之形   ·   "+enemy,material,element);
    }
    static Target Echo(string material,string stage,string enemy){
        return new Target(FarmKind.Weekly,stage,"",material,stage+"   ·   "+enemy,material);
    }
    static Target[] GetTargets(){
        var t=new List<Target>{
            CaveOf("霜风","收容舱段","密林卧雪的猎人 / 晨昏交界的翔鹰",null,null,"冰套 风套"),
            CaveOf("密伶","生研院","戏梦点星的伶人 / 贪噬禁果的异端"),
            CaveOf("观火","观览云岛站","星如我见的领航员 / 叩问天工的名冶"),
            CaveOf("魔占","绘世学院","闪耀功勋的魔法少女 / 应天涉远的卜者"),
            CaveOf("隐救","无名泰坦大墓","再创天地的救世主 / 自匿星芒的隐士","泰坦大墓","「全世矩阵」无名泰坦大墓"),
            CaveOf("雳涌","晨昏之眼","恶海逐波的船长 / 烈阳惊雷的女武神",null,"「云端遗堡」晨昏之眼"),
            CaveOf("弦歌","悬锋城","凯歌祝捷的英豪 / 哀歌覆国的诗人",null,"「浴血战端」悬锋城"),
            CaveOf("迷识","幽囚狱","重循苦旅的司铎 / 识海迷坠的学者"),
            CaveOf("勇骑","匹诺康尼大剧院","荡除蠹灾的铁骑 / 风举云飞的勇烈","大剧院"),
            CaveOf("梦潜","白日梦酒店 · 梦境","死水深潜的先驱 / 机心戏梦的钟表匠","白日梦","「白日梦」酒店-梦境"),
            CaveOf("幽冥","绥园","毁烬焚骨的大公 / 幽锁深牢的系囚"),
            CaveOf("药使","丹鼎司","宝命长存的莳者 / 骇域漫游的信使"),
            CaveOf("野焰","迴星港","熔岩锻铸的火匠 / 盗匪荒漠的废土客","星港",null,"火套 虚数套 回星港"),
            CaveOf("圣颂","流云渡","净庭教宗的圣骑士 / 激奏雷电的乐队",null,null,"防御套 雷套"),
            CaveOf("睿治","永冬岭","戍卫风雪的铁卫 / 繁星璀璨的天才",null,null,"量子套"),
            CaveOf("漂泊","残响回廊","云无留迹的过客 / 野穗伴行的快枪手",null,null,"治疗套"),
            CaveOf("迅拳","铁卫禁区","街头出身的拳王 / 流星追迹的怪盗",null,null,"物理套 击破套")
        };
        Gold(t,"回忆","角色经验","漫游指南 / 冒险记录","经验书 大紫书 紫书",
            "绘世学院","雅努萨波利斯|「神谕圣地」雅努萨波利斯|波利斯","筑梦边境","流云渡","城郊雪原");
        Gold(t,"以太","光锥经验","提纯以太 / 凝缩以太 / 稀薄以太","光锥强化 狗粮",
            "鸽川区","悬锋城|「纷争荒墟」悬锋城","稚子的梦","太卜司","边缘通路");
        Gold(t,"藏珍","信用点","","金币 钱",
            "鸽川区","神悟树庭|「呓语密林」神悟树庭","白日梦酒店 · 梦境|「白日梦」酒店-梦境|白日梦","工造司","大矿区");
        t.AddRange(new[]{
            Red("欢愉","世界尽头酒馆","《绒绒号》手绘分镜稿 / 《绒绒号》连载纪念刊 / 《绒绒号》典藏版合集","世界尽头","「世界尽头」酒馆"),
            Red("记忆","悬锋城","思量的种 / 末那芽苗 / 阿赖耶华",null,"「纷争荒墟」悬锋城"),
            Red("虚无","神悟树庭","法吉娜之泪 / 法吉娜之酒 / 法吉娜之心",null,"「辉痕圣林」神悟树庭"),
            Red("虚无","丹鼎司","炽情之灵 / 星火之精 / 焚天之魔"),
            Red("虚无","大矿区","黯淡黑曜 / 虚空黑曜 / 沉沦黑曜"),
            Red("同谐","白日梦酒店 · 梦境","云际音符 / 空际小节 / 天外乐章","白日梦","「白日梦」酒店-梦境"),
            Red("同谐","机械聚落","谐乐小调 / 家族颂歌 / 群星乐章"),
            Red("智识","海原电视塔","天体模型 / 星系框架 / 银河沙盘"),
            Red("智识","匹诺康尼大剧院","凌乱草图 / 动态线稿 / 精致色稿","大剧院"),
            Red("智识","铆钉镇","灵感之钥 / 启迪之钥 / 智识之钥"),
            Red("丰饶","绥园","异木种籽 / 滋长花蜜 / 万相果实"),
            Red("丰饶","边缘通路","丰饶之种 / 生命之芽 / 永恒之花"),
            Red("巡猎","时光归墟","纷争血尘 / 战魂血珀 / 天谴血矛",null,"「葬忆彼岸」时光归墟"),
            Red("巡猎","苏乐达热砂海选会场","陨铁弹丸 / 命定死因 / 逆时一击","热砂海选","苏乐达™热砂海选会场"),
            Red("巡猎","城郊雪原","猎兽之矢 / 屠魔之矢 / 逐星之矢"),
            Red("存护","克劳克影视乐园","散逸星砂 / 流星棱晶 / 神体琥珀","影视乐园"),
            Red("存护","支援舱段","青铜的执着 / 寒铁的誓言 / 琥珀的坚守"),
            Red("毁灭","渡画泉隐","四相，过河照君 / 六合，王手飞车 / 万色，愚者自将"),
            Red("毁灭","鳞渊境","步离犬牙 / 狼毒锯牙 / 月狂獠牙"),
            Red("毁灭","收容舱段","破碎残刃 / 无生残刃 / 净世残刃"),
            Ornament("戏剧中人","神的瞬息欢愉 / 亚空异容所"),
            Ornament("虫虫来袭","寰宇生研院 / 坠星启航地"),
            Ornament("鎏金追忆","零号关卡朋克洛德 / 千星荟萃之城"),
            Ornament("西风丛中","永恒之地翁法罗斯 / 天国@直播间"),
            Ornament("月下朱殿","妖精织梦的乐园 / 沉欢醉饮的海隅"),
            Ornament("纷争不休","谧宁拾骨地 / 渊思寂虑的巨树"),
            Ornament("蠹役饥肠","沉陆海域露莎卡 / 奇想蕉乐园"),
            Ornament("永恒笑剧","奔狼的都蓝王朝 / 劫火莲灯铸炼宫"),
            Ornament("伴你入眠","无主荒星茨冈尼亚 / 出云显世与高天神国"),
            Ornament("天剑如雨","苍穹战线格拉默 / 梦想之地匹诺康尼"),
            Ornament("孽果盘生","繁星竞技场 / 折断的龙骨"),
            Ornament("百年冻土","筑城者的贝洛伯格 / 停转的萨尔索图"),
            Ornament("温柔话语","泛银河商业公司 / 星体差分机"),
            Ornament("浴火钢心","盗贼公国塔利亚 / 生命的翁瓦克"),
            Ornament("坚城不倒","太空封印站 / 不老者的仙舟"),
            Shadow("物理","侵略凝块","溟簇","黑潮蚀魔"),
            Shadow("物理","星际和平工作证","职司","资深员工·组长"),
            Shadow("物理","幽府通令","幽府","金人勾魂使"),
            Shadow("物理","铁狼碎齿","锋芒","自动机兵·齿狼"),
            Shadow("火","明辉日珥","残灰","正阳狮鹫"),
            Shadow("火","忿火之心","嗔怒","忆域迷因「狂怒褪去之壳」"),
            Shadow("火","过热钢刃","燔灼","炽燃徘徊者"),
            Shadow("火","恒温晶壳","炎华","外宇宙之炎"),
            Shadow("冰","海妖残鳍","塞壬","波涛夫人"),
            Shadow("冰","冷藏梦箱","冰酿","惊梦剧团的甜猿泰山"),
            Shadow("冰","苦寒晶壳","冰棱","外宇宙之冰"),
            Shadow("冰","风雪之角","霜晶","深寒徘徊者"),
            Shadow("雷","狂雷扫弦","音爆","摇滚狂徒"),
            Shadow("雷","兽棺之钉","机狼","咆哮灵柩"),
            Shadow("雷","炼形者雷枝","震厄","「药王秘传」炼形者"),
            Shadow("雷","往日之影的雷冠","鸣雷","守护者之影"),
            Shadow("风","暮晖烬蕾","烬日","黑日狮鹫"),
            Shadow("风","一杯酩酊的时代","今宵","「醉于盛会的此刻」"),
            Shadow("风","天人遗垢","天人","承露天人"),
            Shadow("风","暴风之眼","巽风","兴风者"),
            Shadow("量子","嗤笑丑面","吞噬","吞神子嗣"),
            Shadow("量子","暗帷月华","凛月","月夜天马"),
            Shadow("量子","炙梦喷枪","焦炙","惊梦剧团的十七分熟"),
            Shadow("量子","苍猿之钉","孽兽","丰饶灵兽·长右"),
            Shadow("量子","虚幻铸铁","空海","虚卒·践踏者"),
            Shadow("虚数","纷争先兆","役轮","天谴先锋"),
            Shadow("虚数","一曲合弦的幻景","弦音","「同音共律的来日」"),
            Shadow("虚数","镇灵敕符","偃偶","金人司阍"),
            Shadow("虚数","往日之影的金饰","幻光","蚕食者之影"),
            Echo("饥饿的乳牙","贪欢的月亮","贪欢的神颅"),
            Echo("伪觉者的期许","坏灭的喜剧","万色返空主，归寂"),
            Echo("灭流绝溢的缄默","铁骸的锈冢","反造物主，流溢之恨"),
            Echo("阳雷的遥想","晨昏的回眸","至高，至阳，天空的化身"),
            Echo("吉光片羽","心兽的战场","「飞霄」之影"),
            Echo("同愿的遗音","尘梦的赞礼","「齐响诗班」神主日"),
            Echo("蛀星孕灾的旧恶","蛀星的旧魇","碎星王虫·斯喀拉卡巴兹（拟造）"),
            Echo("无穷假身的遗恨","不死的神实","不死神实·幻胧"),
            Echo("守护者的悲愿","寒潮的落幕","可可利亚，虚妄之母"),
            Echo("毁灭者的末路","毁灭的开端","末日兽")
        });
        return t.ToArray();
    }
    public static readonly Target[] All=GetTargets();
    public static Target Get(string key){
        return All.Single(x=>x.Key==key);
    }
}

sealed class Plan {
    public readonly Target T;
    public readonly int Budget;
    public readonly bool Check,IncludePass,ExitAfter;
    public Plan(Target t,int budget,bool check=false,bool includePass=false,bool exitAfter=true){
        if(t==null || (budget!=-1 && (budget<0 || budget>t.Unit*t.Max || budget%t.Unit!=0)))
            throw new ArgumentException("开拓力上限与副本不符。");
        T=t; Budget=budget; Check=check; IncludePass=includePass; ExitAfter=!check && exitAfter;
    }
    public bool CanRun {get{return Budget==0 || T.Kind.CanFarm;}}
    public void RequireRunnable(){
        if(!CanRun)throw new InvalidOperationException(T.Category+"暂时只能预览材料和用量，请选择只领奖或更换副本。");
    }
    public Plan ForRun(bool inspect,bool exitAfter,bool includePass){
        return new Plan(T,Budget,inspect,includePass:includePass,exitAfter:exitAfter);
    }
    public int Limit {get{return Budget<0?T.Max*T.Unit:Budget;}}
    // The HUD shows up to three digits before /300. Natural recovery and
    // the spending limit are independent of the displayed balance.
    internal const int MaxReadablePower=999;
    public int Runs(int power){
        if(power<0 || power>MaxReadablePower)throw new InvalidOperationException("未能核实当前开拓力。");
        return Math.Min(power,Limit)/T.Unit;
    }
    public string Label {
        get{
            if(Budget<0)return "按当前开拓力   ·   最多 "+T.Max+" 次 / "+Limit+" 点";
            if(Budget==0)return "只领奖   ·   不消耗开拓力";
            return Budget+" 点   ·   "+(Budget/T.Unit)+" 次挑战";
        }
    }
    public override string ToString(){return Label;}
}
