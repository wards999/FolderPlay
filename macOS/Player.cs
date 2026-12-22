using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
using static Engine;

namespace FP;
class App:Application{
 public override void Initialize(){Styles.Add(new FluentTheme());RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Light;}
 public override void OnFrameworkInitializationCompleted(){
 if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)desktop.MainWindow=new Player();
 base.OnFrameworkInitializationCompleted();
 }
}
record Track(string PathName){public string Label=>Path.GetFileName(PathName);}
record Prefs(List<string> Stars,List<string> Recent);
public partial class Player:Window{
 [STAThread] public static void Main(){AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(Environment.GetCommandLineArgs().Skip(1).ToArray());}
 readonly Engine server=new();
 readonly ObservableCollection<Track> queue=new();
 readonly string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FolderPlay","settings.json");
 Prefs prefs=new(new(),new());
 string LastIP=>Path.Combine(Path.GetDirectoryName(config),"speaker.txt");
 async void Diagnostics(object sender,RoutedEventArgs e)=>await Ask(Status.Text+"\n\n"+Engine.Report+"\n\nFor manual connection, open Sonos on your phone → Settings → General Settings → About Your System. Enter the Associated Product IP beside Find rooms.","FolderPlay 1.3 • Connection details");
 string dir="",url="",state="";
 Track playing;
 Group target;
 bool busy,polling,started;
 int waits,scan;
 Random random=new();
 List<Track> history=new();
 async Task<bool> Ask(string text,string title,bool confirm=false){
 var w=new Window{Title=title,Width=490,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
 var panel=new StackPanel{Margin=new Thickness(20),Spacing=14};
 panel.Children.Add(new TextBlock{Text=text,TextWrapping=Avalonia.Media.TextWrapping.Wrap});
 var row=new StackPanel{Orientation=Orientation.Horizontal,Spacing=12};
 var ok=new Button{Content=confirm?"Continue":"Close"};ok.Click+=(_,_)=>w.Close(true);row.Children.Add(ok);
 if(confirm){var cancel=new Button{Content="Cancel"};cancel.Click+=(_,_)=>w.Close(false);row.Children.Add(cancel);}
 panel.Children.Add(row);w.Content=panel;return await w.ShowDialog<bool>(this);
 }
 public Player(){
 InitializeComponent();
 AddHandler(DragDrop.DropEvent,Dropped);
 try{IP.Text=File.ReadAllText(LastIP).Trim();}catch{}
 try{prefs=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(config))??prefs;}catch{}
 Tracks.ItemsSource=queue;
 queue.CollectionChanged+=(_,_)=>Count.Text="Queue   ·   "+queue.Count;
 Places.SelectionChanged+=(_,_)=>{if(Places.SelectedItem is string s)Load(s.Substring(3));};
 RefreshPlaces();
 Deep.Click+=(_,_)=>{if(dir!="")Load(dir);};
 Volumes.SelectionChanged+=async (_,_)=>{
 if(chosen is not Group g||Volumes.SelectedIndex<0)return;
 int i=Volumes.SelectedIndex;
 try{var v=await ReadVolume(i==0?g.Lead:g.Members[i-1],i==0);
 if(ReferenceEquals(chosen,g)&&Volumes.SelectedIndex==i)Volume.Value=v;}catch{Status.Text="Could not read the volume.";}
 };
 Loaded+=(_,_)=>{var a=Environment.GetCommandLineArgs().Skip(1).ToArray();if(a.Length>0)Accept(a);Find(null,null);};
 var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(950)};timer.Tick+=Poll;timer.Start();
 }
 void RefreshPlaces(){
 Places.ItemsSource=prefs.Stars.Select(p=>"★  "+p).Concat(prefs.Recent.Except(prefs.Stars).Select(p=>"•  "+p)).ToArray();
 Places.PlaceholderText="Favourites and recent folders";
 Star.Content=prefs.Stars.Contains(dir)?"Unfavourite":"Favourite";
 try{Directory.CreateDirectory(Path.GetDirectoryName(config));File.WriteAllText(config,JsonSerializer.Serialize(prefs));}catch{Status.Text="Could not save preferences.";}
 }
 void Favourite(object s,RoutedEventArgs e){if(dir=="")return;if(!prefs.Stars.Remove(dir))prefs.Stars.Add(dir);RefreshPlaces();}
 async void Browse(object s,RoutedEventArgs e){
 var items=await StorageProvider.OpenFolderPickerAsync(new(){Title="Choose a music folder"});
 if(items.FirstOrDefault()?.TryGetLocalPath() is string path)Load(path);
 }
 async void Load(string folder){
 if(playing!=null||target!=null){Status.Text="Stop playback before replacing the queue.";return;}
 int id=++scan;bool deep=Deep.IsChecked==true;Status.Text="Reading folder…";
 try{
 var files=await Task.Run(()=>Files(folder,deep).ToArray());
 if(id!=scan||playing!=null)return;
 dir=folder;LocationLabel.Text=folder;queue.Clear();history.Clear();
 foreach(var p in files)queue.Add(new(p));
 prefs.Recent.Remove(dir);prefs.Recent.Insert(0,dir);prefs.Recent.RemoveRange(Math.Min(10,prefs.Recent.Count),Math.Max(0,prefs.Recent.Count-10));RefreshPlaces();
 Status.Text=files.Length==0?"No supported files in this folder. Try Include subfolders.":"Select a room or group and press Play folder.";
 }catch(Exception ex){Status.Text=ex.Message;}
 }
 void Accept(string[] paths){
 if(paths.Length==1&&Directory.Exists(paths[0])){Load(paths[0]);return;}
 foreach(var p in paths.Where(p=>File.Exists(p)&&Types.ContainsKey(Path.GetExtension(p))))queue.Add(new(Path.GetFullPath(p)));
 }
 void Dropped(object s,DragEventArgs e){var files=e.DataTransfer.TryGetFiles();if(files!=null)Accept(files.Select(x=>x.TryGetLocalPath()).Where(x=>x!=null).ToArray());}
 async void Add(object s,RoutedEventArgs e){
 var files=await StorageProvider.OpenFilePickerAsync(new(){AllowMultiple=true,Title="Add audio files"});
 Accept(files.Select(x=>x.TryGetLocalPath()).Where(x=>x!=null).ToArray());
 }
 void Move(int delta){int i=Tracks.SelectedIndex;if(i>=0&&i+delta>=0&&i+delta<queue.Count){queue.Move(i,i+delta);Tracks.SelectedIndex=i+delta;}}
 void Up(object s,RoutedEventArgs e)=>Move(-1);
 void Down(object s,RoutedEventArgs e)=>Move(1);
 void Remove(object s,RoutedEventArgs e){if(Tracks.SelectedItem is Track t&&t!=playing&&!busy)queue.RemoveAt(Tracks.SelectedIndex);else Status.Text="Stop before removing the current track.";}
 void ClearQueue(object s,RoutedEventArgs e){if(playing==null&&!busy){scan++;queue.Clear();dir="";LocationLabel.Text="Drop a folder or audio files here";}else Status.Text="Stop playback before clearing the queue.";}
 async void Run(Func<Task> job){
 if(busy){Status.Text="Please wait for the previous command.";return;}busy=true;Rooms.IsEnabled=false;
 try{await job();}catch(Exception ex){Status.Text=ex.Message;}finally{busy=false;Rooms.IsEnabled=true;}
 }
 Group[] known=Array.Empty<Group>();
 Group chosen;
 int refresh;
 static bool Has(Group g,string id)=>g!=null&&g.Members.Any(r=>r.Id==id);
 static Group Locate(Group[] list,string id)=>list.FirstOrDefault(g=>Has(g,id)||g.Lead.Id==id);
 Group Selected()=>chosen??throw new Exception("Tick a room first.");
 void Draw(Group[] list,Group g){
 var old=chosen;
 known=list;chosen=g;
 if(target!=null&&g!=null){target=g;server.Allow(g.Members.Append(g.Lead));}
 Rooms.Children.Clear();
 foreach(var room in list.SelectMany(x=>x.Members).OrderBy(x=>x.Name)){
 var box=new CheckBox{Content=room.Name,Tag=room,IsChecked=Has(g,room.Id),Padding=new Thickness(6,0,0,0),Margin=new Thickness(10,9,4,9),VerticalContentAlignment=VerticalAlignment.Center};
 box.Click+=TickRoom;Rooms.Children.Add(box);
 }
 RoomHint.Text=g==null?"Tick a room to choose its Sonos group.":(playing==null?"Selected":state=="PAUSED_PLAYBACK"?"Paused":"Playing")+"  ·  "+g;
 if(old?.Lead.Id!=g?.Lead.Id||old?.ToString()!=g?.ToString()){
 Volumes.ItemsSource=g==null?null:new[]{"All rooms in group"}.Concat(g.Members.Select(m=>m.Name));
 Volumes.SelectedIndex=g==null?-1:0;
 }
 }
 void TickRoom(object sender,RoutedEventArgs e){
 var box=(CheckBox)sender;var r=(Room)box.Tag;
 bool add=box.IsChecked==true;box.IsChecked=!add;
 if(busy)return;
 Run(async()=>{
 if(chosen==null){Draw(known,Locate(known,r.Id));Status.Text="Selected "+chosen;return;}
 var g=chosen;
 if(!add&&g.Members.Length==1){
 if(target!=null){await Call(g.Lead.IP,"Stop");Reset();}
 Draw(known,null);Status.Text="No rooms selected.";return;
 }
 var anchor=add?g.Lead:g.Members.First(m=>m.Id!=r.Id);
 Status.Text=(add?"Adding ":"Removing ")+r.Name+"…";
 Group[] actual=null;
 try{
 var before=await Topology(g.Lead.IP);
 var same=Locate(before,g.Lead.Id);
 if(same==null||same.Lead.Id!=g.Lead.Id||!same.Members.ToHashSet().SetEquals(g.Members)){
 actual=before;throw new Exception("Sonos grouping changed. Check the rooms and try again.");
 }
 var source=Locate(before,r.Id);
 if(source==null)throw new Exception("Room unavailable. Find rooms again.");
 if(add&&source.Members.Length>1&&await Ask("Move "+r.Name+" out of "+source+"? This changes the other group.","FolderPlay",true)==false){Status.Text="Room selection unchanged.";return;}
 if(add)server.Allow(g.Members.Append(g.Lead).Append(r));
 await ChangeRoom(g,r,add);
 for(int i=0;i<9;i++){
 await Task.Delay(350);
 actual=await Topology(anchor.IP);
 var next=Locate(actual,anchor.Id);
 if(next!=null&&Has(next,r.Id)==add&&g.Members.Where(m=>m.Id!=r.Id).All(m=>Has(next,m.Id))){
 Draw(actual,next);Status.Text=(playing==null?"Selected ":"Current rooms • ")+next;return;
 }
 }
 throw new Exception("Sonos has not confirmed the change. Showing the latest room list.");
 }catch{
 if(actual==null)try{actual=await Topology(g.Lead.IP);}catch{}
 var latest=actual==null?null:Locate(actual,g.Lead.Id);
 if(latest!=null)Draw(actual,latest);else Draw(known,g);
 throw;
 }
 });
 }
 async Task Search(string address,string select=""){
 Status.Text="Looking for Sonos rooms…";
 var list=await Discover(address);
 try{File.WriteAllText(LastIP,IP.Text.Trim());}catch{}
 var next=Locate(list,select??chosen?.Lead.Id);
 if(target!=null&&next==null)throw new Exception("Current playback room missing. Keeping previous selection.");
 Draw(list,next);
 Status.Text=list.Sum(g=>g.Members.Length)+" rooms found. Tick a room to select its group. Ticks change Sonos grouping.";
 }
 void Find(object s,RoutedEventArgs e)=>Run(()=>Search(IP.Text.Trim(),target?.Lead.Id));
 static async Task<int> ReadVolume(Room r,bool all)=>int.Parse(Get(await Call(r.IP,all?"GetGroupVolume":"GetVolume",all?"":"<Channel>Master</Channel>",all?"GroupRenderingControl":"RenderingControl"),"CurrentVolume"));
 void VolumeSet(object s,RoutedEventArgs e)=>Run(async()=>{
 var g=Selected();int i=Volumes.SelectedIndex;bool all=i==0;var room=all?g.Lead:g.Members[i-1];int level=(int)Volume.Value;
 if(Volume.Value>50&&await Ask("Set volume to "+Volume.Value+"?","FolderPlay",true)==false)return;
 if(all)await Call(room.IP,"SnapshotGroupVolume","","GroupRenderingControl");
 await Call(room.IP,all?"SetGroupVolume":"SetVolume",(all?"":"<Channel>Master</Channel>")+"<DesiredVolume>"+level+"</DesiredVolume>",all?"GroupRenderingControl":"RenderingControl");
 Status.Text="Volume updated.";
 });
 void Reset(){
 server.Clear();playing=null;target=null;url="";state="";PlayButton.Content="Play folder";TitleLine.Text="Ready to play";Detail.Text=Clock.Text="";Art.Source=null;history.Clear();Draw(known,chosen);
 }
 async Task Start(Track t){
 var g=target??Selected();
 try{
 if(target==null){
 var fresh=await Topology(g.Lead.IP);var actual=Locate(fresh,g.Lead.Id);
 if(actual==null)throw new Exception("Room missing. Find rooms again.");
 Draw(fresh,actual);
 if(!actual.Members.ToHashSet().SetEquals(g.Members))throw new Exception("Room selection changed in Sonos. Check ticks before playing.");
 g=actual;
 }
 target=g;playing=t;RoomHint.Text="Playing  ·  "+g;started=false;waits=0;
 url=await server.Serve(t.PathName,g);
 await Set(g.Lead.IP,url);await Call(g.Lead.IP,"Play","<Speed>1</Speed>");
 state="PLAYING";PlayButton.Content="Pause";Tracks.SelectedItem=t;Tracks.ScrollIntoView(t);
 TitleLine.Text=Path.GetFileNameWithoutExtension(t.PathName);Detail.Text="";Clock.Text="";Art.Source=null;Status.Text="Playing on "+g;
 try{
 using var tag=TagLib.File.Create(t.PathName);
 TitleLine.Text=tag.Tag.Title??TitleLine.Text;Detail.Text=string.Join("   ·   ",new[]{tag.Tag.FirstPerformer,tag.Tag.Album}.Where(x=>!string.IsNullOrWhiteSpace(x)));
 var bytes=tag.Tag.Pictures.FirstOrDefault()?.Data.Data;
 var jpg=Path.Combine(Path.GetDirectoryName(t.PathName),"folder.jpg");
 if(bytes==null&&File.Exists(jpg))bytes=File.ReadAllBytes(jpg);
 if(bytes!=null){using var ms=new MemoryStream(bytes);Art.Source=Bitmap.DecodeToWidth(ms,180);}
 }catch{}
 }catch{Reset();throw;}
 }
 void Play(object s,RoutedEventArgs e)=>Run(async()=>{
 if(playing==null){if(queue.Count==0)throw new Exception("Open a music folder first.");await Start(queue[Shuffle.IsChecked==true?random.Next(queue.Count):0]);return;}
 bool resume=state=="PAUSED_PLAYBACK";
 await Call(target.Lead.IP,resume?"Play":"Pause",resume?"<Speed>1</Speed>":"");state=resume?"PLAYING":"PAUSED_PLAYBACK";PlayButton.Content=resume?"Pause":"Resume";
 });
 void TrackClick(object s,TappedEventArgs e){if(Tracks.SelectedItem is Track t)Run(()=>Start(t));}
 void Stop(object s,RoutedEventArgs e)=>Run(async()=>{try{if(target!=null)await Call(target.Lead.IP,"Stop");}finally{Reset();}Status.Text="Stopped.";});
 async Task Advance(int step){
 if(playing==null)return;
 int n=queue.IndexOf(playing)+step;
 if(Shuffle.IsChecked==true&&step>0){
 history.Add(playing);var left=queue.Except(history).ToArray();
 if(left.Length==0&&Repeat.IsChecked==true){history.Clear();left=queue.ToArray();}
 n=left.Length==0?queue.Count:queue.IndexOf(left[random.Next(left.Length)]);
 }
 if(n>=queue.Count&&Repeat.IsChecked!=true){if(state!="STOPPED")await Call(target.Lead.IP,"Stop");Reset();Status.Text="End of queue.";return;}
 await Start(queue[(n+queue.Count)%queue.Count]);
 }
 void Prev(object s,RoutedEventArgs e)=>Run(()=>Advance(-1));
 void Next(object s,RoutedEventArgs e)=>Run(()=>Advance(1));
 async void Poll(object s,EventArgs e){
 if(busy||polling||chosen==null)return;
 polling=true;var token=url;
 try{
 if(++refresh%4==0){
 var previous=chosen;
 var fresh=await Topology(previous.Lead.IP);
 if(busy||token!=url||chosen!=previous)return;
 var latest=Locate(fresh,previous.Lead.Id);
 if(latest!=null&&(!latest.Members.ToHashSet().SetEquals(previous.Members)||latest.Lead!=previous.Lead||!known.SelectMany(x=>x.Members).ToHashSet().SetEquals(fresh.SelectMany(x=>x.Members)))){
 Draw(fresh,latest);Status.Text="Rooms updated from Sonos.";
 }
 }
 if(playing==null)return;
 var ip=target.Lead.IP;
 var tr=await Call(ip,"GetTransportInfo");var pos=await Call(ip,"GetPositionInfo");
 if(busy||token!=url||ip!=target?.Lead.IP)return;
 var uri=Get(pos,"TrackURI");
 if(uri!=""&&uri!="NOT_IMPLEMENTED"&&uri!=url){Reset();Status.Text="Another source took over playback.";return;}
 state=Get(tr,"CurrentTransportState");RoomHint.Text=(state=="PAUSED_PLAYBACK"?"Paused":"Playing")+"  ·  "+target;Clock.Text=Get(pos,"RelTime")+"   /   "+Get(pos,"TrackDuration");
 if(state=="PLAYING"){started=true;PlayButton.Content="Pause";}
 if(state=="PAUSED_PLAYBACK")PlayButton.Content="Resume";
 if(state=="STOPPED"){
 if(started&&Get(tr,"CurrentTransportStatus")!="ERROR_OCCURRED")Run(()=>Advance(1));
 else if(++waits>=5){Reset();Status.Text="Speaker could not play the file. Check private network firewall access and format.";}
 }
 }catch(Exception ex){if(token==url)Status.Text="Playback check failed. "+ex.Message;}finally{polling=false;}
 }
}
