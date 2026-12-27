// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Diagnostics;

static partial class ScreenReader {
    public static string Area(Bitmap b,int x,int y,int w,int h,int scale=3){
        using(var cut=b.Clone(new Rectangle(x,y,w,h), PixelFormat.Format32bppArgb))
        using(var zoom=new Bitmap(cut,w*scale,h*scale))
            return Regex.Replace(Vision.Recognize(zoom),@"\s+","").Replace('／','/');
    }
    static int Light(Bitmap b,int x,int y){
        var c=b.GetPixel(x,y);
        return (c.R+c.G+c.B)/3;
    }
    static int Distance(Bitmap b,int x,int y,int w,int h,ulong expected){
        ulong a=0;
        for(int r=0;r<8;r++) for(int c=0;c<8;c++){
            int s=0;
            for(int j=0;j<h/8;j++)for(int i=0;i<w/8;i++)
                s+=Light(b,x+c*w/8+i,y+r*h/8+j);
            a=(a<<1) | (s>158*w*h/64 ? 1UL : 0UL);
        }
        int d=0;
        for(ulong v=a^expected;v!=0;v&=v-1)d++;
        return d;
    }
    // Per-cell brightness at five fixed HUD locations, collected from the owner's local captures.
    // Compare foreground to nearby background so a brighter outdoor scene still works.
    static readonly string[] masks={
        "00F841F85FF85FF85FE05FA05FA05F805FA050A0472040207FE079E07FE00000",
        "000002400C30138824044E744E62D6C2D3CA53C663D42B8413880C3003C00100",
        "0000681E4662418A5E7A4FF22CB4042416682C340DF25E7A5C3A42427C3E0000",
        "07E0042000000FF80FF017E80BD0324C324C33CC342C37EC37EC37EC37EC0000",
        "00007FF86BD87FF803000000000007000F802F800700020007000F8000000000"
    };
    static bool Shape(Bitmap b,int x,int y,int id){
        int fg=0,bg=0,n=0,k=0,white=0;
        for(int j=0;j<16;j++){
            int mask=Convert.ToInt32(masks[id].Substring(j*4,4),16);
            for(int i=0;i<16;i++){
                int a=Light(b,x+3*i+1,y+3*j+1);
                if((mask&(32768>>i))!=0){fg+=a;n++;if(a>165)white++;}
                else{bg+=a;k++;}
            }
        }
        return white*100>=n*69 && fg/n>174 && fg/n-bg/k>53;
    }
    // The guide book stays between Warp and the bag when the pass disappears.
    // Use strokes and gaps shared by the two local captures. Ignore the badge.
    internal static readonly Point GuideIcon=new Point(1420,41),PassIcon=new Point(1274,41);
    // The pass can disappear between seasons. Require its own crest and
    // the neighbouring Warp and bag shapes before exposing this position.
    internal static bool PassButton(Bitmap b){
        return Shape(b,PassIcon.X-24,PassIcon.Y-24,1) && Shape(b,1323,17,2) && Shape(b,1470,17,3);
    }
    static readonly ushort[] bookInk={0,0x1FF0,0x07F0,0x07F0,0x0730,0x0600,0x0731,0x0732,
        0x07E0,0x0210,0x0780,0x7F30,0x0670,0x00F0,0x1000,0};
    static readonly ushort[] bookGap={0xFFE0,0xE000,0xE000,0xE000,0xE000,0xE1E0,0xE082,0x8005,
        0xA003,0x6147,0x6023,0x8083,0xE803,0xE203,0xE003,0xFFFF};
    internal static bool GuideButton(Bitmap b){
        int ink=0,gap=0,white=0,dark=0;
        for(int j=0;j<16;j++)for(int i=0;i<16;i++){
            int bit=32768>>i;
            if(((bookInk[j]|bookGap[j])&bit)==0)continue;
            Color c=b.GetPixel(GuideIcon.X-23+3*i,GuideIcon.Y-23+3*j);
            int v=Math.Min(c.R,Math.Min(c.G,c.B));
            if((bookInk[j]&bit)!=0){ink+=v;if(v>160)white++;}
            else {gap+=v;if(v<155)dark++;}
        }
        return white>=57 && dark>=63 && ink/73>=177 && ink/73-gap/91>=66;
    }
    static bool World(Bitmap b,bool guideIcon){
        if(Shape(b,23,936,4) && Shape(b,20,40,0)){
            bool bag=Shape(b,1470,17,3);
            if(bag && guideIcon)return true;
            if(Convert.ToInt32(Shape(b,1250,17,1))+Convert.ToInt32(Shape(b,1323,17,2))+Convert.ToInt32(bag)>=2)return true;
        }
        return Distance(b,1250,17,48,48,0x001072b8985a1018UL)<=7 &&
               Distance(b,1323,17,48,48,0x00003c24243c0000UL)<=6 &&
               Distance(b,1470,17,48,48,0x003c3c5a5a7e7e00UL)<=7 &&
               Distance(b,23,936,48,48,0x7cfc001030103000UL)<=8;
    }
    static int Count(string s,string pattern,int max){
        var m=Regex.Match(s,pattern);
        int n;
        if(m.Success && Int32.TryParse(m.Groups[1].Value,out n) && n<=max)return n;
        return -1;
    }
    internal static int PowerText(string raw){
        var clean=Clean(raw).TrimEnd('\\','+','＋').Replace('厶','4');
        return Count(clean,@"^([0-9]{1,3})/300$",Plan.MaxReadablePower);
    }
    // Ornament extraction adds a resource with a 12-unit cap to the right of power.
    // Check the denominator, and accept only matching reads at two different scales.
    public static int Power(Bitmap b){
        int candidate=-1,votes=0;
        foreach(int scale in new[]{3,2,4,1,5}){
            int a=PowerText(Area(b,1454,49,96,39,scale));
            int b2=PowerText(Area(b,1305,49,96,39,scale));
            if(a>=0 && b2>=0 && a!=b2)return -1;
            int current=Math.Max(a,b2);
            if(current<0){
                foreach(var line in Lines(b,1165,42,415,56,scale)){
                    int value=PowerText(line.Text);
                    if(value<0 || line.X<1190 || line.X>1550 || line.Y<55 || line.Y>82)continue;
                    if(current>=0 && value!=current)return -1;
                    current=value;
                }
            }
            if(current<0)continue;
            if(candidate>=0 && current!=candidate)return -1;
            candidate=current;
            if(++votes>=2)return candidate;
        }
        return -1;
    }
}
