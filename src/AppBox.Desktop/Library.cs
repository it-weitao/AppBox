using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;

partial class Demo {
 class Category { public string id,label; }
 List<Category> categories=new List<Category>();
 string selected;
 string storage=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AppBoxPrototype","library.xml");
 static readonly string[] defaultNames={"效率工具","开发工具","浏览器","社交通讯","网络工具","影音娱乐","设计创意","办公学习","游戏娱乐","下载传输","系统工具","文件管理","其他"};
 static readonly string[] matchRules={"snipaste|everything|utools","code|t3 code|git|magpie|devenv","chrome|msedge|firefox","wechat|weixin|qq|telegram","apex|clash|clash party","potplayermini64|potplayer|jellyfin|vlc","photoshop|figma","winword|excel|wps|notion","steam|eadesktop","qbittorrent|thunder|baidunetdisk","trafficmonitor|diskgenius","7zfm|7-zip|winrar"};
 string Guess(Item a){
 var exe=Path.GetFileNameWithoutExtension(a.path);
 for(int n=0;n<matchRules.Length;n++)
 if(matchRules[n].Split('|').Any(s=>s.Equals(exe,StringComparison.OrdinalIgnoreCase)||s.Equals(a.name,StringComparison.OrdinalIgnoreCase)))return defaultNames[n];
 return defaultNames.Last();
 }
 string Label(string id){return categories.First(c=>c.id==id).label;}
 void LoadLibrary(){
 categories=defaultNames.Select(s=>new Category{id=s,label=s}).ToList();
 foreach(var a in apps)a.cat=Guess(a);
 if(testing)return;
 try{
 var xml=catalog.Get("library");if(xml==null&&!File.Exists(storage))return;
 var root=xml!=null?XElement.Parse(xml):XElement.Load(storage);
 var saved=root.Elements("group").Select(x=>new Category{id=(string)x.Attribute("id"),label=x.Value}).ToList();
 if(saved.Any(c=>String.IsNullOrWhiteSpace(c.id)||String.IsNullOrWhiteSpace(c.label))||saved.Select(c=>c.id).Distinct().Count()!=saved.Count)throw new InvalidDataException();
 categories=saved.Concat(categories.Where(c=>!saved.Any(u=>u.id==c.id))).ToList();
 foreach(var x in root.Elements("app")){
 var a=apps.FirstOrDefault(t=>x.Attribute("id")!=null?t.pkg.Id==(string)x.Attribute("id"):t.name==(string)x.Attribute("name"));if(a==null)continue;
 string id=(string)x.Attribute("override");
 if(categories.Any(c=>c.id==id)){a.cat=id;a.manual=true;}
 a.tags=x.Value;a.fav=(bool?)x.Attribute("fav")??false;
 }
 }catch(Exception){MessageBox.Show("无法读取分类设置，已加载默认分类。");}
 }
 bool Store(){
 try{

 var root=new XElement("library",categories.Select(c=>new XElement("group",new XAttribute("id",c.id),c.label)),apps.Select(a=>new XElement("app",new XAttribute("id",a.pkg.Id),new XAttribute("fav",a.fav),new XAttribute("name",a.name),new XAttribute("override",a.manual?a.cat:""),a.tags)));
 catalog.Set("library",root.ToString(SaveOptions.DisableFormatting));
 return true;
 }catch(Exception e){MessageBox.Show("分类设置保存失败\n"+e.Message);return false;}
 }
 bool Matches(Item a,string text){
 string q=text.Trim();
 if(q.StartsWith("#"))return a.tags.Length>0&&a.tags.IndexOf(q.Substring(1),StringComparison.OrdinalIgnoreCase)>=0;
 return new[]{a.name,Label(a.cat),a.tags}.Any(v=>AppBox.Core.QuickSearch.Key(v).Contains(q,StringComparison.OrdinalIgnoreCase));
 }
 ToolTip Tip(string text){
 return new ToolTip{Content=text,Style=(Style)w.FindResource("AppTip"),Placement=PlacementMode.Bottom,VerticalOffset=4};
 }
 Button Pill(string title,bool active,Action action){
 var b=B(T(title,13,active?blue:gray,active),action);
 b.Tag=active?"Filled":null;b.Background=C(active?"#F0EDFF":"Transparent");b.Margin=new Thickness(0,0,4,0);b.Padding=new Thickness(11,7,11,7);
 b.MaxWidth=100;return b;
 }
 void SelectCategory(string id){selected=id;Refresh();}
 void Tabs(List<Item> source){
 var tabs=F<StackPanel>("Tabs");tabs.Children.Clear();
 var used=categories.Where(c=>source.Any(a=>a.cat==c.id)).ToList();
 if(!used.Any(c=>c.id==selected))selected=null;
 tabs.Children.Add(Pill("全部  "+source.Count,selected==null,()=>SelectCategory(null)));
 var top=used.Take(4).ToList();
 if(selected!=null&&!top.Any(c=>c.id==selected))top[3]=used.First(c=>c.id==selected);
 foreach(var cat in top){
 var b=Pill(cat.label,selected==cat.id,()=>SelectCategory(cat.id));
 if(cat.label.Length>5)b.ToolTip=Tip(cat.label);tabs.Children.Add(b);}
 Button more=null;more=Pill("更多",false,()=>{
 var panel=new StackPanel();
 foreach(var c in used.Except(top)){
 var choice=B(T(c.label+"    "+source.Count(a=>a.cat==c.id),13),()=>SelectCategory(c.id));
 choice.HorizontalContentAlignment=HorizontalAlignment.Left;panel.Children.Add(choice);}
 if(panel.Children.Count>0)panel.Children.Add(new Border{Height=1,Background=C("#E2E2EA"),Margin=new Thickness(5,6,5,6)});
 var manage=B(T("管理分类…",13,blue),Manage);manage.HorizontalContentAlignment=HorizontalAlignment.Left;panel.Children.Add(manage);
 ShowMenu(more,panel);
 });more.Content=H(T("更多  ",13,gray),I("\uE70D",10));tabs.Children.Add(more);
 }
 void ShowMenu(Button target,StackPanel items){
 var menu=new Popup{PlacementTarget=target,Placement=PlacementMode.Bottom,VerticalOffset=3,AllowsTransparency=true,StaysOpen=false};
 var surface=new Border{Background=C("#FCFAFAFE"),BorderBrush=C("#E2E2EA"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=new Thickness(6),Width=204,Margin=new Thickness(10),Effect=new System.Windows.Media.Effects.DropShadowEffect{ShadowDepth=3,BlurRadius=10,Opacity=.18}};
 surface.Child=new ScrollViewer{Content=items,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=280};
 surface.Resources=w.Resources;surface.AddHandler(Button.ClickEvent,new RoutedEventHandler((s,e)=>menu.IsOpen=false));
 surface.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){menu.IsOpen=false;e.Handled=true;target.Focus();}};
 menu.Child=surface;menu.IsOpen=true;items.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
 }
 void Manage(){
 Dialog("管理分类","前四个有应用的分类显示在顶部。空分类自动隐藏。");
 var list=new StackPanel();
 var scroll=new ScrollViewer{Content=list,Height=247,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 Put("Modal",scroll);
 var input=new TextBox{MaxLength=16,Width=210,Height=32};
 var field=new Border{Background=C("#F4F7FC"),Padding=new Thickness(10,2,10,2),CornerRadius=new CornerRadius(8),Child=input};
 var status=T("输入新分类名称，或点击已有名称重命名",12,gray);
 status.Margin=new Thickness(0,12,0,7);Put("Modal",status);
 Category editing=null;Button submit=null;
 Action reset=()=>{editing=null;input.Clear();submit.Content="新建";status.Text="输入新分类名称，或点击已有名称重命名";};
 Action fill=null;
 fill=()=>{
 list.Children.Clear();
 foreach(var c in categories){
 var row=new DockPanel{Height=40};
 foreach(int step in new[]{1,-1}){
 int delta=step;
 var move=B(I(delta==1?"\uE70D":"\uE70E",12),()=>{
 int i=categories.IndexOf(c),j=i+delta;
 if(j<0||j>=categories.Count)return;
 categories.RemoveAt(i);categories.Insert(j,c);
 if(!Store()){categories.RemoveAt(j);categories.Insert(i,c);}fill();Refresh();scroll.ScrollToVerticalOffset(Math.Max(0,j*40-100));});
 move.IsEnabled=categories.IndexOf(c)+delta>=0&&categories.IndexOf(c)+delta<categories.Count;
 move.Opacity=move.IsEnabled?1:.2;move.ToolTip=Tip(delta==1?"下移":"上移");DockPanel.SetDock(move,Dock.Right);row.Children.Add(move);}
 var edit=B(T(c.label+"   ·   "+apps.Count(a=>a.cat==c.id),14),()=>{editing=c;input.Text=c.label;input.Focus();input.SelectAll();submit.Content="保存";status.Text="重命名「"+c.label+"」";});
 edit.HorizontalContentAlignment=HorizontalAlignment.Left;row.Children.Add(edit);list.Children.Add(row);}
 };
 submit=B("新建",()=>{
 var value=input.Text.Trim();
 if(value==""||value=="全部"||value=="更多"||categories.Any(c=>c!=editing&&String.Equals(c.label,value,StringComparison.OrdinalIgnoreCase))){status.Text="请输入不重复的分类名称";return;}
 var item=editing??new Category{id=Guid.NewGuid().ToString("N")};string old=item.label;item.label=value;
 if(editing==null)categories.Add(item);
 if(!Store()){if(editing==null)categories.Remove(item);else item.label=old;return;}
 bool added=editing==null;reset();fill();Refresh();if(added)scroll.ScrollToEnd();
 });
 submit.Foreground=C(blue);submit.Margin=new Thickness(8,0,0,0);
 Put("Modal",H(field,submit,B("重置输入",reset),B("完成",Close)));fill();
 }
 void EditItem(Item a){
 Dialog("分类与标签",a.name);
 string manual=a.manual?a.cat:null;
 Button pick=null;Action title=()=>pick.Content=H(T((manual==null?"自动识别  ·  "+Label(Guess(a)):Label(manual))+"    ",14),I("\uE70D",11));
 pick=B(null,()=>{
 var choices=new StackPanel();
 Action<string,string> add=(id,label)=>{
 var opt=B(T(label,13,id==manual?blue:ink),()=>{manual=id;title();});opt.HorizontalContentAlignment=HorizontalAlignment.Left;choices.Children.Add(opt);};
 add(null,"自动识别");foreach(var c in categories)add(c.id,c.label);
 ShowMenu(pick,choices);
 });title();pick.Background=C("#F4F7FC");pick.HorizontalContentAlignment=HorizontalAlignment.Left;pick.Height=40;
 Put("Modal",pick);
 var hint=T("标签用逗号分隔，可输入 #标签 搜索",13,gray);hint.Margin=new Thickness(0,20,0,8);Put("Modal",hint);
 var tags=new TextBox{Text=a.tags,MaxLength=100,Height=36};
 Put("Modal",new Border{Child=tags,CornerRadius=new CornerRadius(9),Background=C("#F4F7FC"),Padding=new Thickness(12,2,12,2)});
 var save=B("保存",()=>{
 var old=a.cat;bool flag=a.manual;string oldTags=a.tags;
 a.manual=manual!=null;a.cat=manual??Guess(a);
 a.tags=String.Join("，",tags.Text.Split(',','，','、').Select(v=>v.Trim().TrimStart('#').Trim()).Where(v=>v.Length>0).Distinct(StringComparer.OrdinalIgnoreCase));
 if(!Store()){a.cat=old;a.manual=flag;a.tags=oldTags;return;}
 Close();if(selected!=null&&selected!=a.cat)selected=null;Refresh();});
 save.Foreground=C(blue);var actions=H(B("取消",Close),save);actions.HorizontalAlignment=HorizontalAlignment.Right;actions.Margin=new Thickness(0,16,0,0);Put("Modal",actions);
 }
}
