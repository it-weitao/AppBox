using AppBox.Core;
using System.Threading;
using System.Threading.Tasks;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;
partial class Demo {
 Window w; List<Item> apps=new List<Item>(); int page;bool sort;List<Button> nav=new List<Button>();string blue="#6545D8",ink="#232436",gray="#77798D";
 T F<T>(string n) where T:FrameworkElement{return (T)w.FindName(n);}

 readonly Dictionary<string,string[]> palette=new Dictionary<string,string[]>{
  {"#FEFEFF",new[]{"Surface","#202126"}},
  {"#FFFFFF",new[]{"Panel","#2B2C33"}},
  {"#CFFFFFFF",new[]{"FrameEdge","#17FFFFFF"}},
  {"#292535",new[]{"MainText","#F5F4FA"}},
  {"#232436",new[]{"Text","#F1F1F6"}},
  {"#77798D",new[]{"Secondary","#ACB0BE"}},
  {"#546078",new[]{"Toolbar","#C6CAD7"}},
  {"#746C87",new[]{"Muted","#B7B1C7"}},
  {"#443F5C",new[]{"Navigation","#E0DDEC"}},
  {"#C0FFFFFF",new[]{"Selected","#23FFFFFF"}},
  {"#6545D8",new[]{"Accent","#C4B6FF"}},
  {"#292735",new[]{"Primary","#7059D9"}},
  {"#F0EDFF",new[]{"Tab","#40375C"}},
  {"#F6F6FA",new[]{"Summary","#2B2C34"}},
  {"#55566A",new[]{"Legend","#C4C4CF"}},
  {"#656578",new[]{"Label","#C0BFCC"}},
  {"#F5F7FA",new[]{"Search","#303138"}},
  {"#73809A",new[]{"SearchIcon","#B2B6C6"}},
  {"#8993A6",new[]{"Hint","#A9AEBD"}},
  {"#18243B",new[]{"Input","#F6F6FA"}},
  {"#104662E6",new[]{"Hover","#17FFFFFF"}},
  {"#204662E6",new[]{"Pressed","#2BFFFFFF"}},
  {"#DEE4EF",new[]{"Scroll","#50525E"}},
  {"#FAFAFC",new[]{"Header","#27282E"}},
  {"#F8FAFF",new[]{"RowHover","#2C2D35"}},
  {"#EFF2F7",new[]{"Separator","#35363E"}},
  {"#F1F4F8",new[]{"Stop","#363842"}},
  {"#F2EFFF",new[]{"Run","#403757"}},
  {"#BCC5D4",new[]{"Inactive","#858B9A"}},
  {"#108961",new[]{"Running","#68D9AF"}},
  {"#FCFAFAFE",new[]{"SearchSheet","#FC292A31"}},
  {"#EDEDF3",new[]{"Key","#41424D"}},
  {"#9797A5",new[]{"Placeholder","#B9BAC7"}},
  {"#797988",new[]{"Magnifier","#B9BDCB"}},
  {"#E2E2EA",new[]{"Line","#484A55"}},
  {"#F4F7FC",new[]{"Import","#383A44"}},
  {"#56132043",new[]{"Overlay","#89030711"}},
  {"#FEFFFFFF",new[]{"SheetEdge","#34FFFFFF"}},
  {"#6545D9",new[]{"Highlight","#6951D6"}},
  {"#DEDDFB",new[]{"Sky","#35334B"}},
  {"#EFECF9",new[]{"Mist","#2C2E3D"}},
  {"#FADAD2",new[]{"Rose","#40313B"}},
  {"#EDD3E5",new[]{"Dusk","#392F41"}},
  {"#171329",new[]{"ShadowColor","#000000"}},
  {"#423568",new[]{"InnerShadow","#07070A"}},
 };
 readonly Dictionary<string,SolidColorBrush> brushes=new Dictionary<string,SolidColorBrush>();
 bool dark;
 Color Tone(string key){return (Color)ColorConverter.ConvertFromString(dark&&palette.ContainsKey(key)?palette[key][1]:key);}
 Brush C(string c){
 SolidColorBrush b;
 if(!brushes.TryGetValue(c,out b)) brushes[c]=b=new SolidColorBrush(Tone(c));
 return b;
 }
 bool SystemDark(){
 return Convert.ToInt32(Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize","AppsUseLightTheme",1))==0;
 }
 void Theme(bool night){
 dark=night;
 foreach(var p in palette){
 var key=p.Value[0];var tone=Tone(p.Key);
 switch(key){
 case "Sky":case "Mist":case "Rose":case "Dusk":case "ShadowColor":case "InnerShadow":
 Application.Current.Resources[key]=tone;break;
 default:Application.Current.Resources[key]=new SolidColorBrush(tone);break;
 }
 SolidColorBrush b;
 if(brushes.TryGetValue(p.Key,out b)&&!b.IsFrozen)b.Color=tone;
 }
 }
 void PreferenceChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs args){
 w.Dispatcher.BeginInvoke(new Action(()=>{bool next=SystemDark();if(next!=dark)Theme(next);}));
 }

 TextBlock T(string s,double size=14,string color="#232436",bool bold=false){return new TextBlock{Text=s,FontSize=size,Foreground=C(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};}
 TextBlock I(string s,double size=16){var a=T(s,size);a.FontFamily=new FontFamily("Segoe MDL2 Assets");a.ClearValue(TextBlock.ForegroundProperty);return a;}
 StackPanel H(params UIElement[] items){var p=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};foreach(var e in items)p.Children.Add(e);return p;}
 Button B(object label,Action click){var b=new Button{Content=label};b.Click+=(s,e)=>click();return b;}
 void Put(string name,UIElement a){F<Panel>(name).Children.Add(a);}


 async void ShowEngine(){
   Dialog("引擎状态","正在读取本机服务和驱动状态…");
   var body=(TextBlock)F<StackPanel>("Modal").Children[1];
   body.TextWrapping=TextWrapping.Wrap;
   var vm=await AppBox.Desktop.EngineStatusViewModel.ReadAsync();
   if(!body.IsVisible)return;
   body.Text=vm.Title+"\n\n"+vm.Description;
   if(vm.Title!="引擎可用"){
    Put("Modal",T("安装官方 Sandboxie Plus 后，按提示完成驱动安装并重新检查。",13,gray));
    Put("Modal",H(B("官方下载",()=>Shell("https://sandboxie-plus.com/downloads/")),B("重新检查",ShowEngine)));
   }
 }
 void Draw(){
 var root=F<Grid>("Root");var shadow=F<Border>("Shadow");
 Action layout=()=>{
 bool full=w.WindowState==WindowState.Maximized;
 shadow.Visibility=full?Visibility.Collapsed:Visibility.Visible;
 root.Margin=full?new Thickness(0):new Thickness(28);
 root.Clip=full?null:new RectangleGeometry(new Rect(0,0,root.ActualWidth,root.ActualHeight),16,16);
 };
 root.SizeChanged+=(s,e)=>layout();w.StateChanged+=(s,e)=>layout();layout();
 }
 class Item{public DateTime measured;public Action execute;public int uses;public AppBox.Core.Package pkg;public long programBytes,dataBytes,cacheBytes;public string issue;public string name,cat,path,tags="";public bool manual;public double size;public bool live,fav;public ImageSource img;}
 [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern uint ExtractIconEx(string f,int i,out IntPtr l,IntPtr s,uint n);
 [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr h);
 void A(string name,string file,double size,bool run,bool fav){
 var a=new Item{name=name,path=file,size=size,live=run,fav=fav};apps.Add(a);a.programBytes=(long)(size*1073741824);a.size=a.programBytes;IntPtr h;
 if(File.Exists(file)&&ExtractIconEx(file,0,out h,IntPtr.Zero,1)>0&&h!=IntPtr.Zero){a.img=Imaging.CreateBitmapSourceFromHIcon(h,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());DestroyIcon(h);}
 }
 FrameworkElement Icon(Item a){if(a.img!=null)return new Image{Source=a.img,Width=32,Height=32};return new Border{Width=32,Height=32,CornerRadius=new CornerRadius(8),Background=C("#6545D9"),Child=T("  "+a.name[0],16,"White",true)};}
 void Nav(string label,string glyph,int n,string target="Nav"){
 var txt=T(label,14);txt.ClearValue(TextBlock.ForegroundProperty);txt.Margin=new Thickness(14,0,0,0);
 var b=B(H(I(glyph,17),txt),()=>{if(n==5){Launcher();return;}if(n==7){WindowsSettings();return;}if(n==8){BackupCenter();return;}if(n==6){ShowEngine();return;}page=n;selected=null;F<TextBox>("Search").Clear();Refresh();});
 b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Height=40;b.Margin=new Thickness(0,2,0,2);b.Padding=new Thickness(15,0,0,0);nav.Add(b);Put(target,b);}
 void Group(string s){var t=T(s,12,"#746C87");t.Margin=new Thickness(14,23,0,9);Put("Nav",t);}
 void Cells(Grid g,params FrameworkElement[] v){int i=0;foreach(var x in v){g.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(new[]{2.12,1,1,.91,1.22}[i],GridUnitType.Star)});Grid.SetColumn(x,i++);x.Margin=new Thickness(14,0,0,0);g.Children.Add(x);}}
 string Size(Item a)=>a.pkg?.Native==true?"未统计":Human(a.size);
 void Refresh(){
 Summary();
 foreach(var b in nav){bool on=nav.IndexOf(b)==page;b.Tag=on?"Filled":null;b.Foreground=C(on?blue:"#443F5C");b.Background=C(on?"#C0FFFFFF":"Transparent");b.FontWeight=on?FontWeights.SemiBold:FontWeights.Normal;}
 F<TextBlock>("Heading").Text=new[]{"应用库","正在运行","我的收藏","文件管理","空间分析"}[page];
 var source=apps.Where(a=>(page!=1||a.live)&&(page!=2||a.fav)).ToList();
 Tabs(source);
 var q=source.Where(a=>(selected==null||a.cat==selected)&&Matches(a,F<TextBox>("Search").Text));
 F<Button>("Sort").Content=H(I("\uE8CB",14),T(sort?"  名称排序":"  占用从大到小",13,gray));
 var cols=F<Grid>("Cols");cols.Children.Clear();cols.ColumnDefinitions.Clear();Cells(cols,new[]{page==3?"应用文件夹":"应用名称","分类",page==4?"可清缓存":"状态","占用空间","操作"}.Select(s=>T(s,12,gray)).ToArray());
 var rows=F<StackPanel>("Rows");rows.Children.Clear();F<ScrollViewer>("Scroll").ScrollToTop();

 foreach(var a in sort?q.OrderBy(x=>x.name):q.OrderByDescending(x=>x.size)){
 var row=new Grid{Height=55,Background=Brushes.Transparent};row.MouseEnter+=(s,e)=>row.Background=C("#F8FAFF");row.MouseLeave+=(s,e)=>row.Background=Brushes.Transparent;
 var name=T(a.name,15,ink,true);name.Margin=new Thickness(13,0,6,0);var title=H(page==3?(FrameworkElement)I("\uE8B7",25):Icon(a),name);
 name.MaxWidth=145;name.ToolTip=Tip(a.name);if(a.fav){var star=I("\uE735",12);star.Foreground=C("#F5AC30");title.Children.Add(star);}
 var status=H(new Border{Background=C(a.live?"#22B483":"#BCC5D4"),Width=7,Height=7,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,8,0)},T(a.live?"运行中":"已停止",13,a.live?"#108961":gray));
 if(a.pkg?.Native==true||a.pkg?.Compatible==true)title.Children.Add(T(a.pkg.Native?"  原生":"  兼容",11,gray));
 if(a.issue!=null)status=H(T(a.issue,13,gray));
 bool inspect=page==3||page==4||a.issue!=null||a.live&&a.pkg?.Native==true;
 var run=B(inspect?"查看":a.live?"停止":"启动",()=>{if(page>=3 && a.pkg is { Native:false, State:"ready" })FilesPanel(a);else if(inspect)Details(a);else Toggle(a);});run.Tag="Filled";run.Foreground=C(a.live&&page!=3?"#546078":blue);run.Background=C(a.live&&page!=3?"#F1F4F8":"#F2EFFF");run.FontSize=13;run.Height=31;run.MinWidth=54;run.Padding=new Thickness(12,3,12,3);
 var more=B(I("\uE712"),()=>Details(a));System.Windows.Automation.AutomationProperties.SetName(more,"应用详情 "+a.name);more.ToolTip=Tip("应用详情");more.Margin=new Thickness(10,0,0,0);more.Width=34;more.Height=31;more.Padding=new Thickness(0);
 var category=T(Label(a.cat),13,gray);if(Label(a.cat).Length>5)category.ToolTip=Tip(Label(a.cat));Cells(row,title,category,page==4?(FrameworkElement)T(a.pkg?.Native==true?"—":Human(a.cacheBytes),14,blue):status,T(Size(a)),H(run,more));
 row.MouseLeftButtonDown+=(s,e)=>{if(e.ClickCount==2)Details(a);};
 rows.Children.Add(new Border{Child=row,BorderThickness=new Thickness(0,0,0,1),BorderBrush=C("#EFF2F7")});}
 if(apps.Count==0&&page==0)EmptyLibrary();else if(!q.Any())rows.Children.Add(new TextBlock{Text="暂无匹配的应用",HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,45,0,0),Foreground=C(gray)});
 }
 void Close(){F<Grid>("Shade").Visibility=Visibility.Collapsed;F<StackPanel>("Modal").Children.Clear();Keyboard.ClearFocus();}
 void Dialog(string title,string desc){
 Close();F<Grid>("Shade").Visibility=Visibility.Visible;var head=new DockPanel();var x=B(I("\uE711",13),Close);DockPanel.SetDock(x,Dock.Right);head.Children.Add(x);head.Children.Add(T(title,20,ink,true));Put("Modal",head);var d=T(desc,14,gray);d.Margin=new Thickness(0,16,0,18);Put("Modal",d);}
 void Details(Item a){
 var p=a.pkg;
 var location=p?.Native==true?Path.GetDirectoryName(p.Exe):p?.DirectoryPath??a.path;
 Dialog(a.name,p?.Native==true?"原生管理   ·   不经过沙盒，空间未计入统计\n\n"+location:Label(a.cat)+"   ·   "+(p?.Version??"")+"   ·   "+Size(a)+"\n\n程序   "+Human(a.programBytes)+"     数据   "+Human(a.dataBytes)+"     缓存   "+Human(a.cacheBytes)+"\n\n"+location);
 ((TextBlock)F<StackPanel>("Modal").Children[1]).TextWrapping=TextWrapping.Wrap;
 if(a.tags.Length>0){var tags=T("#"+a.tags.Replace("，","   #"),13,blue);tags.Margin=new Thickness(0,0,0,15);tags.TextWrapping=TextWrapping.Wrap;Put("Modal",tags);}
 var actions=H(B("分类与标签",()=>EditItem(a)),B(a.fav?"取消收藏":"加入收藏",()=>{a.fav=!a.fav;if(!Store())a.fav=!a.fav;Close();Refresh();}));
 if(p!=null){
 var entry=T("入口   "+p.Entry,13,gray);entry.ToolTip=Tip(p.Exe);entry.Margin=new Thickness(0,0,0,14);Put("Modal",entry);
 if(!p.Native && p.State=="ready"){
 var mode=B(p.Compatible?"兼容沙盒 · 切换为标准":"标准沙盒 · 切换为兼容",()=>{
 if(!p.Compatible&&MessageBox.Show(w,"允许该沙盒中的所有进程访问其他窗口，可能影响其他应用的输入与界面。仅对可信应用开启。","启用兼容模式",MessageBoxButton.OKCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
 Work("更新窗口权限",async()=>{await catalog.ChangeModeAsync(p,!p.Compatible);Reload();});
 });
 mode.IsEnabled=!a.live;mode.Foreground=C(blue);mode.Margin=new Thickness(0,0,0,10);mode.HorizontalAlignment=HorizontalAlignment.Left;
 Put("Modal",H(mode,B("文件与空间",()=>FilesPanel(a)),B("快照与导出",()=>Snapshots(p))));}
 if(Directory.Exists(location))actions.Children.Add(B("打开目录",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){ArgumentList={location}})));
 if(p.State=="ready"&&!(p.Native&&a.live))actions.Children.Add(B(a.live?"停止":"启动",()=>Toggle(a)));
 var delete=B(p.Native?"移除":p.State=="ready"?"卸载":"重试清理",()=>Remove(a));delete.Foreground=C("#E85D65");actions.Children.Add(delete);}
 Put("Modal",actions);}
 Window spot;TextBox query;bool testing;Action<string> snap;
 void Launcher(){
 if(spot!=null){spot.Activate();query.Focus();return;}
 var host=new Grid();
 var sheet=new Border{Padding=new Thickness(9),Margin=new Thickness(32),Background=C("#FCFAFAFE"),CornerRadius=new CornerRadius(21),BorderBrush=C("#FEFFFFFF"),BorderThickness=new Thickness(1),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=29,ShadowDepth=7,Opacity=.24,Color=Color.FromRgb(31,25,66)}};
 host.Children.Add(sheet);
 var stack=new StackPanel();sheet.Child=stack;
 var bar=new DockPanel{Height=48,Margin=new Thickness(12,0,12,0)};
 var glass=I("\uE721",23);glass.Foreground=C("#797988");glass.Margin=new Thickness(0,0,15,0);bar.Children.Add(glass);
 var key=new Border{Background=C("#EDEDF3"),CornerRadius=new CornerRadius(6),VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(7,3,7,3),Child=T("esc",13,gray)};
 DockPanel.SetDock(key,Dock.Right);bar.Children.Add(key);
 var field=new Grid{Margin=new Thickness(0,0,10,0)};var hint=T("搜索应用、文件或计算…",21,"#9797A5");field.Children.Add(hint);
 var input=query=new TextBox{FontSize=22,CaretBrush=C(blue),VerticalAlignment=VerticalAlignment.Center,Padding=new Thickness(0)};field.Children.Add(input);bar.Children.Add(field);stack.Children.Add(bar);
 var list=new StackPanel();stack.Children.Add(list);
 var area=SystemParameters.WorkArea;
 var win=spot=new Window{Content=host,Owner=w.IsVisible&&w.WindowState!=WindowState.Minimized?w:null,Width=Math.Min(694,area.Width),SizeToContent=SizeToContent.Height,WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.Manual,FontFamily=w.FontFamily,Language=w.Language,UseLayoutRounding=true};
 win.Resources=w.Resources;
 var point=w.PointToScreen(new Point(0,0));var origin=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(point);win.Left=origin.X+(w.ActualWidth-win.Width)/2;win.Top=origin.Y+Math.Min(174,w.ActualHeight-465);
 if(win.Owner==null){win.Left=area.Left+(area.Width-win.Width)/2;win.Top=area.Top+area.Height*.22;win.Topmost=true;}
 if(testing){win.Opacity=0;win.ShowActivated=false;}
 int index=0;List<Item> choices=new List<Item>();
 string[] found=[];CancellationTokenSource pending=null;
 Action<Item> launch=a=>{win.Close();try{if(a.execute!=null)a.execute();else {if(a.live||a.issue!=null)Reveal();Toggle(a,true);}}catch(Exception error){MessageBox.Show(error.Message,"AppBox");}};
 Action render=()=>{
 list.Children.Clear();var text=input.Text.Trim();hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
 choices=Results(text,found);
 if(text.Length==0){choices.Clear();return;}
 list.Children.Add(new Border{Height=1,Margin=new Thickness(10,6,10,7),Background=C("#E2E2EA")});
 int n=0;foreach(var a in choices){
 bool active=n++==index;var line=new DockPanel{Height=43};
 var tail=active?I("\uE751",16):T(a.execute!=null?a.cat:Label(a.cat),12,gray);if(active)tail.Foreground=Brushes.White;DockPanel.SetDock(tail,Dock.Right);line.Children.Add(tail);
 var icon=Icon(a);icon.Width=icon.Height=27;line.Children.Add(icon);var title=T(a.name,16,active?"White":ink,true);title.Margin=new Thickness(13,0,0,0);line.Children.Add(title);
 var b=B(line,()=>launch(a));if(a.path!=null)b.ToolTip=Tip(a.path);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Tag=active?"Filled":null;b.Background=active?C("#6545D9"):Brushes.Transparent;b.Padding=new Thickness(13,1,14,1);b.Focusable=false;list.Children.Add(b);}
 if(choices.Count==0){var empty=T("没有匹配结果",14,gray);empty.Margin=new Thickness(14,10,0,14);list.Children.Add(empty);}
 };
 input.TextChanged+=async(s,e)=>{
 pending?.Cancel();pending?.Dispose();pending=null;found=[];index=0;render();
 string text=input.Text.Trim();
 if(testing||text.Length==0||text[0] is '/' or '!'||QuickSearch.Calculate(text)!=null)return;
 text=text.TrimStart('?').Trim();if(text.Length==0)return;
 pending=new CancellationTokenSource();var token=pending.Token;
 try{await Task.Delay(200,token);
 var paths=await Task.Run(()=>QuickSearch.LocalFiles(text,token).Take(6).ToArray(),token);
 if(!token.IsCancellationRequested&&win.IsVisible){found=paths;render();}}
 catch(Exception ex)when(ex is OperationCanceledException or IOException or UnauthorizedAccessException){}
 };
 win.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;win.Close();return;}if(choices.Count==0)return;
 if(e.Key==Key.Up||e.Key==Key.Down){index=(index+choices.Count+(e.Key==Key.Down?1:-1))%choices.Count;render();e.Handled=true;}
 if(e.Key==Key.Enter){e.Handled=true;launch(choices[index]);}};
 win.Closed+=(s,e)=>{pending?.Cancel();pending?.Dispose();spot=null;query=null;snap=null;};
 if(!testing)win.Deactivated+=(s,e)=>win.Dispatcher.BeginInvoke(new Action(()=>{if(win.IsVisible&&!win.IsActive)win.Close();}));
 snap=file=>{win.UpdateLayout();host.Measure(new Size(win.Width,double.PositiveInfinity));host.Arrange(new Rect(0,0,win.Width,host.DesiredSize.Height));host.UpdateLayout();Capture(host,file);};
 win.Show();if(!testing){win.Activate();input.Focus();Keyboard.Focus(input);}
 }
 void Save(string file){w.UpdateLayout();Capture(F<Grid>("Frame"),file);} void Capture(FrameworkElement root,string file){var r=new RenderTargetBitmap((int)root.ActualWidth,(int)root.ActualHeight,96,96,PixelFormats.Pbgra32);r.Render(root);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(r));using(var st=File.Create(file))png.Save(st);}
 void Start(bool preview){
 var app=new Application();Theme(!preview&&SystemDark());w=(Window)XamlReader.Load(Assembly.GetExecutingAssembly().GetManifestResourceStream("App.xaml"));w.Icon=BitmapFrame.Create(new Uri("pack://application:,,,/AppBox.ico"));w.Language=System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
 testing=preview;
 if(preview){
 A("Google Chrome",@"C:\Program Files\Google\Chrome\Application\chrome.exe",5.4,true,true);
 A("T3 Code",Environment.ExpandEnvironmentVariables(@"%LOCALAPPDATA%\Programs\t3code\T3 Code (Beta).exe"),4.2,true,true);
 A("PotPlayer",@"D:\PotPlayer\PotPlayerMini64.exe",3.3,false,false);
 A("Snipaste",@"D:\Snipaste\Snipaste.exe",2.1,true,true);
 A("Magpie",@"D:\magpie\magpie.exe",1.8,false,false);
 A("qBittorrent",@"D:\qBittorrent\qbittorrent.exe",1.2,false,false);
 A("7-Zip",@"D:\7-Zip\7zFM.exe",.39,false,false);
 A("TrafficMonitor",@"D:\TrafficMonitor\TrafficMonitor.exe",.21,false,false);
 LoadLibrary();}else Connect();
 Nav("应用库","\uECAA",0);Nav("正在运行","\uE768",1);Nav("我的收藏","\uE734",2);Group("管理");Nav("文件管理","\uE838",3);Nav("空间分析","\uE9D9",4);
 Nav("备份与恢复","\uE898",8);Draw();Nav("快捷启动    Ctrl K","\uE721",5,"Bottom");Nav("引擎状态","\uE946",6,"Bottom");Nav("设置","\uE713",7,"Bottom");
 Action maximize=()=>w.WindowState=w.WindowState==WindowState.Normal?WindowState.Maximized:WindowState.Normal;
 Put("WinBtns",B(I("\uE921",11),()=>w.WindowState=WindowState.Minimized));Put("WinBtns",B(I("\uE922",11),maximize));Put("WinBtns",B(I("\uE8BB",11),()=>w.Close()));
 MouseButtonEventHandler drag=(s,e)=>{if(e.ChangedButton!=MouseButton.Left)return;if(e.ClickCount==2)maximize();else w.DragMove();};
 F<Grid>("Bar").MouseLeftButtonDown+=drag;F<StackPanel>("Brand").MouseLeftButtonDown+=drag;
 F<Grid>("Shade").MouseLeftButtonDown+=(s,e)=>{if(!busy&&e.OriginalSource==F<Grid>("Shade"))Close();};
 F<Button>("Sort").Click+=(s,e)=>{sort=!sort;Refresh();};F<Button>("Add").Click+=(s,e)=>PickSource();
 F<TextBox>("Search").TextChanged+=(s,e)=>{F<TextBlock>("Hint").Visibility=F<TextBox>("Search").Text==""?Visibility.Visible:Visibility.Hidden;Refresh();};
 w.PreviewKeyDown+=(s,e)=>{if(busy){e.Handled=true;return;}if(e.Key==Key.Escape){if(F<Grid>("Shade").IsVisible)Close();else F<TextBox>("Search").Clear();}if(!F<Grid>("Shade").IsVisible&&e.Key==Key.K&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;Launcher();}};
 Refresh();
 if(preview){w.Opacity=0;w.ShowInTaskbar=false;w.ShowActivated=false;w.ContentRendered+=(s,e)=>{Save("Home.png");PickSource();Save("Sources.png");Close();Launcher();snap("Launcher.png");query.Text="p";snap("Matches.png");query.Text="";spot.Close();Launcher();query.Text="no match";spot.Close();Theme(true);Save("Dark.png");PickSource();Save("DarkSources.png");Close();WindowsSettings();Save("WindowsSettings.png");Close();QuickSettings();Save("QuickSettings.png");Close();page=4;Refresh();Save("Space.png");page=0;Refresh();Launcher();snap("DarkLauncher.png");query.Text="p";snap("DarkMatches.png");spot.Close();Details(apps[0]);Save("DarkDetails.png");EditItem(apps[0]);Save("Tags.png");Manage();Save("Categories.png");Close();Theme(false);Save("LightCheck.png");w.Close();};}
 if(!preview)Microsoft.Win32.SystemEvents.UserPreferenceChanged+=PreferenceChanged;
 app.Run(w);
 if(!preview)Microsoft.Win32.SystemEvents.UserPreferenceChanged-=PreferenceChanged;}
 [STAThread]static void Main(string[] args){try{using var instance=new Mutex(true,@"Local\AppBoxDesktopStage1",out var first);if(first||args.Contains("--preview"))new Demo().Start(args.Contains("--preview"));else Forward(args);}catch(Exception e){if(args.Contains("--preview"))File.WriteAllText("error.txt",e.ToString());else MessageBox.Show(e.Message,"AppBox");Environment.ExitCode=1;}}
}
