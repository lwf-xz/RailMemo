// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

// 同名物品只保留一个实例。打开对应分类时才解码，搜索和切换地图均复用已冻结的图片。
sealed class DropIcon {
    static readonly Dictionary<string,DropIcon> catalog=new Dictionary<string,DropIcon>();
    readonly Lazy<BitmapSource> image;
    public string Name {get; private set;}
    public BitmapSource Picture {get{return image.Value;}}
    DropIcon(string name){
        Name=name;
        image=new Lazy<BitmapSource>(Load);
    }
    public static DropIcon For(string name){
        DropIcon item;
        if(!catalog.TryGetValue(name,out item))catalog.Add(name,item=new DropIcon(name));
        return item;
    }
    // 未内嵌本地图片时，用物品名绘制文字标识。相同前缀的材料优先显示有区分度的部分。
    BitmapSource Badge(){
        string label=Name.Replace("《绒绒号》","").Replace("，","");
        if(label.StartsWith("法吉娜之"))label=label.Substring(3);
        if(label.StartsWith("往日之影的"))label=label.Substring(5);
        if(label.Length>2)label=label.Substring(0,2);
        int hue=0;
        foreach(char c in Name)hue=(hue*31+c)%997;
        var palette=new[]{Color.FromRgb(32,101,135),Color.FromRgb(38,112,106),
            Color.FromRgb(107,83,145),Color.FromRgb(144,79,69),Color.FromRgb(66,89,142)};
        Color ink=palette[hue%palette.Length];
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(248,251,254)),null,new Rect(0,0,104,104));
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(35,ink.R,ink.G,ink.B)),null,new Rect(0,0,104,104));
            dc.DrawRectangle(new SolidColorBrush(ink),null,new Rect(0,96,104,8));
            var text=new FormattedText(label,System.Globalization.CultureInfo.GetCultureInfo("zh-CN"),
                FlowDirection.LeftToRight,new Typeface(new FontFamily("Microsoft YaHei UI"),
                FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),39,new SolidColorBrush(ink),1.0);
            dc.DrawText(text,new Point((104-text.Width)/2,(97-text.Height)/2));
        }
        var bitmap=new RenderTargetBitmap(104,104,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
    BitmapSource Load(){
        using(var stream=typeof(DropIcon).Assembly.GetManifestResourceStream("Drops."+Name+".png")){
            if(stream==null)return Badge();
            var bitmap=new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption=BitmapCacheOption.OnLoad;
            bitmap.StreamSource=stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
    }
}


// 浏览、切换筛选和返回均不改计划，只有选中一行才提交给主界面。
sealed class TargetPicker {
    readonly Grid view,home;
    readonly Border picker;
    readonly Button dungeon;
    readonly UniformGrid kinds,filters;
    readonly StackPanel results;
    readonly TextBox search;
    readonly Action<Target> choose;
    readonly DataTemplate row;
    FarmKind browsing;
    Target current;
    string filter="";
    T UI<T>(string name) where T:FrameworkElement{return (T)view.FindName(name);}
    static Brush Ink(string hex){return (Brush)new BrushConverter().ConvertFromString(hex);}
    static readonly Brush teal=Ink("#087A6C"),navy=Ink("#35546A"),mist=Ink("#F1F5F8"),
        line=Ink("#DFE8EF"),selected=Ink("#E6F7F3"),subtle=Ink("#F7FAFC");
    static void Paint(Button b,bool active){
        b.Foreground=active?Brushes.White:navy;
        b.Background=active?teal:mist;
        b.BorderBrush=active?teal:line;
        b.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
    }
    public TargetPicker(Grid root,Action<Target> onChoice){
        view=root;choose=onChoice;
        home=UI<Grid>("Home");picker=UI<Border>("Picker");
        kinds=UI<UniformGrid>("Kinds");filters=UI<UniformGrid>("Filters");
        search=UI<TextBox>("Search");results=UI<StackPanel>("Results");
        dungeon=UI<Button>("Dungeon");
        row=(DataTemplate)view.FindResource("MaterialLabel");
        foreach(var category in FarmKind.All){
            var kind=category;
            var b=new Button{Content=kind.Label,Tag=kind,Margin=new Thickness(3),FontSize=14,
                ToolTip=kind.Category+"  ·  "+kind.Rate+(kind.CanFarm?"":"  ·  仅预览")};
            b.Click+=(s,e)=>Open(kind);
            kinds.Children.Add(b);
        }
        dungeon.Click+=(s,e)=>Open(current.Kind);
        UI<Button>("GoBack").Click+=(s,e)=>Close();
        UI<Button>("ClearSearch").Click+=(s,e)=>{search.Clear();search.Focus();};
        search.TextChanged+=(s,e)=>{if(browsing!=null)Render();};
        picker.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;Close();}
            else if(search.IsKeyboardFocused && e.Key==Key.Down && results.Children.Count>0){
                e.Handled=true;results.Children[0].Focus();
            }else if(search.IsKeyboardFocused && e.Key==Key.Enter && results.Children.Count==1){
                e.Handled=true;Select((Target)((Button)results.Children[0]).Tag);
            }else if((e.Key==Key.Down || e.Key==Key.Up) && Keyboard.FocusedElement is Button){
                int index=results.Children.IndexOf((Button)Keyboard.FocusedElement);
                if(index<0)return;
                int next=index+(e.Key==Key.Down?1:-1);
                if(next<0)search.Focus();
                else if(next<results.Children.Count)results.Children[next].Focus();
                e.Handled=true;
            }
        };
    }
    public void ShowSelection(Target t){
        current=t;
        foreach(Button b in kinds.Children)Paint(b,b.Tag==t.Kind);
        dungeon.Content=t;
        System.Windows.Automation.AutomationProperties.SetName(dungeon,"更换刷取目标，"+t);
        var label=UI<TextBlock>("Category");
        label.Text=t.Category+(t.Kind.CanFarm?"   ·   难度 "+t.Difficulty:"   ·   仅预览");
        label.Foreground=t.Kind.CanFarm?navy:Ink("#A45620");
        UI<TextBlock>("Rate").Text=t.Kind.Rate;
    }
    void Open(FarmKind kind){
        browsing=null;search.Clear();filter="";
        browsing=kind;
        UI<TextBlock>("PickerTitle").Text=kind.Label;
        UI<TextBlock>("PickerRate").Text=kind.Rate;
        UI<TextBlock>("SearchHint").Text=kind==FarmKind.Gold?"搜索经验材料、信用点或地图":
            kind==FarmKind.Relic || kind==FarmKind.Planar?"搜索任一套装或关卡名":
            kind==FarmKind.Trace?"搜索行迹材料、命途或地图":"搜索材料、关卡或敌人名称";
        UI<TextBlock>("PickerTip").Text=kind==FarmKind.Gold?"主奖励相同，附加掉落随地图变化":
            kind==FarmKind.Trace?"每行列出同一关卡的三种材料":
            kind==FarmKind.Planar?"同一关卡可获取两套位面饰品":kind==FarmKind.Relic?"同一关卡可获取两套隧洞遗器":"点击材料即可选中对应关卡";
        UI<TextBlock>("PickerFooter").Text=kind==FarmKind.Weekly?"仅预览用量。所有历战余响每周共享 3 次领奖机会。":
            kind==FarmKind.Planar?"仅预览用量。按开拓力计算，未折算沉浸器。":
            !kind.CanFarm?"仅预览材料和开拓力用量，暂未接入自动挑战。":"选中后返回主界面，确认开拓力用量再开始。";
        filters.Children.Clear();
        filters.Visibility=kind.Filters.Length>0?Visibility.Visible:Visibility.Collapsed;
        filters.Columns=kind.Filters.Length+1;
        foreach(var entry in new[]{""}.Concat(kind.Filters)){
            string tag=entry;
            var b=new Button{Content=tag==""?"全部":tag,Tag=tag,Margin=new Thickness(2,0,2,0),
                Padding=new Thickness(1),FontSize=13};
            b.Click+=(s,e)=>{filter=tag;Render();};
            filters.Children.Add(b);
        }
        Render();
        home.Visibility=Visibility.Collapsed;picker.Visibility=Visibility.Visible;
        search.Focus();
    }
    void Close(){
        browsing=null;
        picker.Visibility=Visibility.Collapsed;home.Visibility=Visibility.Visible;
        dungeon.Focus();
    }
    void Select(Target t){
        Close();
        choose(t);
    }
    void Render(){
        foreach(Button b in filters.Children)Paint(b,(string)b.Tag==filter);
        UI<TextBlock>("SearchHint").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;
        UI<Button>("ClearSearch").Visibility=search.Text.Length>0?Visibility.Visible:Visibility.Hidden;
        results.Children.Clear();
        var list=Target.All.Where(t=>t.Kind==browsing && (filter=="" || t.Filter==filter) && t.Matches(search.Text));
        foreach(var target in list){
            var t=target;
            var b=new Button{Content=t,Tag=t,ContentTemplate=row,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                Height=browsing.Filters.Length>0?55:63,Margin=new Thickness(0,0,5,6),Background=t==current?selected:subtle,
                BorderBrush=t==current?teal:line,ToolTip=t.ToString()};
            System.Windows.Automation.AutomationProperties.SetName(b,t.ToString());
            b.Click+=(s,e)=>Select(t);
            results.Children.Add(b);
        }
        int count=results.Children.Count;
        UI<TextBlock>("ResultCount").Text=browsing.Category+"   ·   "+count+" 项";
        UI<TextBlock>("NoMatch").Visibility=count==0?Visibility.Visible:Visibility.Collapsed;
        UI<ScrollViewer>("ResultScroll").ScrollToTop();
    }
}
