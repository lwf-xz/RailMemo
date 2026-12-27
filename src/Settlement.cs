// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Drawing;
using System.Text.RegularExpressions;

static partial class ScreenReader {
    // In the 16:10 client the two buttons share a baseline. Probe only the
    // two blank ends of the left pill. Never take a position from the right.
    static int LeftButtonY(Bitmap b){
        int top=-1;
        for(int y=886;y<=1044;y+=2){
            if(Light(b,520,y)>175 && Light(b,748,y)>175){
                if(top<0)top=y;
            }else if(top>=0){
                int h=y-top,mid=top+h/2;
                if(h>=30 && h<=62 && mid>=925 && mid<=1005 &&
                   Active(b,520,mid) && Active(b,748,mid))return mid;
                top=-1;
            }
        }
        return -1;
    }
    // The event banner shifts the victory text vertically. Locate the large
    // gold strokes, then crop tightly enough to exclude the duration below.
    static int VictoryTextY(Bitmap b){
        int top=-1,last=-1;
        for(int y=145;y<=380;y+=2){
            int ink=0;
            for(int x=743;x<=963;x+=3){
                var c=b.GetPixel(x,y);
                if(c.R>=165 && c.G>=130 && c.R-c.B>=40 && c.R-c.G>=6)ink++;
            }
            if(ink>=5){
                if(top<0)top=y;
                last=y;
            }
            if(top>=0 && (y-last>=8 || y>=379)){
                if(last-top>=32 && last-top<=62)return (top+last)/2;
                top=-1;
            }
        }
        return -1;
    }
    static string VictoryEvidence(Bitmap b,int cy){
        if(cy>0 && (Match(b,712,cy-35,274,70,"^挑战成功$",3,2,1,4) ||
                    Match(b,735,cy-32,235,65,"^挑战成功$",2,3,1)))return "成功标题";
        // Preserve both earlier layouts, including resampled or less saturated text.
        if(Match(b,712,236,274,76,"挑战成功",2,3,1) ||
           Match(b,712,201,274,76,"挑战成功",3,2,1) ||
           Match(b,700,202,306,165,"挑战成功",3,2,1))return "成功标题";
        // A partial title alone is never sufficient. Require the gold heading,
        // the success reward caption AND a second independent result-page label.
        if(cy>0 && Match(b,758,cy+78,190,43,"^成功奖励$",2,3,1) &&
           (Match(b,734,cy+35,238,44,"战斗耗时",2,3,1) ||
            Match(b,1048,949,144,47,"^再来一次$",2,3,1)))return "成功奖励及结算控件";
        return null;
    }
    static int ResultRuns(Bitmap b,int buttonY){
        foreach(int delta in new[]{-112,-107,-77,-67}){
            foreach(int scale in new[]{3,2,5}){
                var line=Clean(Area(b,975,buttonY+delta,199,40,scale));
                // On the actual four-run screen Chinese OCR returns 厶 for 4.
                // Normalize it only in the numeric suffix of the last-run label.
                var m=Regex.Match(line,@"上轮挑战(波次|次数)[：:]?([0-9厶]{1,2})$");
                if(!m.Success)continue;
                int runs;
                if(int.TryParse(m.Groups[2].Value.Replace('厶','4'),out runs) && runs>=1 && runs<=24)return runs;
            }
        }
        return -1;
    }
    static State Settlement(Bitmap b,out string detail){
        int y=LeftButtonY(b);
        detail="未看到左侧退出按钮";
        if(y<0)return null;
        if(!Match(b,557,y-21,164,42,"^退出关卡$",3,2,1) &&
           !Match(b,575,y-22,120,43,"^退出关卡$",2,4,3,1) &&
           !Match(b,557,952,164,41,"^退出关卡$",3,2)){
            detail="左侧按钮可见，未读到退出关卡";
            return null;
        }
        int cy=VictoryTextY(b);
        string evidence=VictoryEvidence(b,cy);
        if(evidence==null){
            detail="已读到退出关卡，未确认成功标题或成功奖励";
            return null;
        }
        var center=Area(b,454,302,799,490,1);
        if(UnsafePrompt(center) || Regex.IsMatch(center,"确认分解|选择奖励|自选|是否放弃|确认退出|取消|再次挑战|消耗道具"))
            return new State(Page.Blocked,"结算页有待确认的弹窗，未点击退出关卡");
        int runs=ResultRuns(b,y);
        int power=Power(b);
        return new State(Page.Success,evidence+"、左侧退出关卡已核实"+
            (runs<0?"，次数未读清":"")+(power<0?"，余额未读清":"")){X=635,Y=y,Power=power,Runs=runs};
    }
}
