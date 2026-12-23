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
record Prefs(List<string> Stars,List<string> Recent);
public partial class Player:Window{
 [STAThread] public static void Main(){AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(Environment.GetCommandLineArgs().Skip(1).ToArray());}
 readonly Engine server=new();
 readonly ObservableCollection<Track> queue=new();
 readonly string config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FolderPlay","settings.json");
 Prefs prefs=new(new(),new());
 string LastIP=>Path.Combine(Path.GetDirectoryName(config),"speaker.txt");
 async void Diagnostics(object sender,RoutedEventArgs e)=>await Ask(Status.Text+"\n\n"+Engine.Report+"\n\nFor manual connection, open Sonos on your phone → Settings → General Settings → About Your System. Enter the missing speaker’s own IP beside Find rooms to include it in the search.","FolderPlay 2.1.6 • Connection details");
 string dir="",url="",state="";
 int coverRequest;
 async void ShowFolderCover(string folder){
 int request=++coverRequest;
#if WINDOWS
 FolderCover.Visibility=Visibility.Collapsed;
#else
 FolderCover.IsVisible=false;
 (FolderCover.Source as Bitmap)?.Dispose();
#endif
 FolderCover.Source=null;
 if(string.IsNullOrEmpty(folder))return;
 try{
 var image=await Task.Run(()=>{
 var path=FolderCoverPath(folder);
 if(path==null)return null;
 using var stream=File.OpenRead(path);
#if WINDOWS
 var bitmap=new BitmapImage();
 bitmap.BeginInit();
 bitmap.CacheOption=BitmapCacheOption.OnLoad;
 bitmap.DecodePixelWidth=192;
 bitmap.StreamSource=stream;
 bitmap.EndInit();
 bitmap.Freeze();
 return bitmap;
#else
 return Bitmap.DecodeToWidth(stream,192);
#endif
 });
 if(image==null)return;
 if(request!=coverRequest){
#if !WINDOWS
 image.Dispose();
#endif
 return;
 }
 Quality(FolderCover);
 FolderCover.Source=image;
#if WINDOWS
 FolderCover.Visibility=Visibility.Visible;
#else
 FolderCover.IsVisible=true;
#endif
 }catch(Exception ex){Log("Folder cover unavailable • "+ex.GetType().Name);}
 }
 Track playing;
 Group target;
 bool busy,polling,started;
 int waits,scan;
 Random random=new();
 HashSet<Track> history=new();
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
 InitializeComponent();ConfigureClose();
 Timeline.AddHandler(InputElement.PointerPressedEvent,(_,_)=>holding=true,RoutingStrategies.Tunnel,true);
 Timeline.AddHandler(InputElement.PointerReleasedEvent,(_,_)=>holding=false,RoutingStrategies.Tunnel,true);
 Timeline.AddHandler(InputElement.PointerCaptureLostEvent,(_,_)=>holding=false,RoutingStrategies.Bubble,true);
 Timeline.ValueChanged+=(_,_)=>{if(!updating&&Timeline.IsEnabled)RequestSeek();};
 Deactivated+=(_,_)=>holding=false;
 AddHandler(DragDrop.DropEvent,Dropped);
 try{IP.Text=File.ReadAllText(LastIP).Trim();}catch{}
 try{prefs=JsonSerializer.Deserialize<Prefs>(File.ReadAllText(config))??prefs;}catch{}
 Tracks.ItemsSource=queue;
 queue.CollectionChanged+=(_,change)=>{
 if(change.OldItems!=null)foreach(Track t in change.OldItems)t.PropertyChanged-=Changed;
 if(change.NewItems!=null)foreach(Track t in change.NewItems)t.PropertyChanged+=Changed;
 RefreshCount();
 };
 Repeat.Click+=(_,_)=>Repeat.Content=Repeat.IsChecked==true?"Repeat on":"Repeat off";
 Shuffle.Click+=(_,_)=>history.Clear();
 Places.SelectionChanged+=(_,_)=>{if(Places.SelectedItem is string s)Load(s.Substring(3));};
 RefreshPlaces();
 Deep.Click+=(_,_)=>{if(dir!="")Load(dir);};
 Volumes.SelectionChanged+=async (_,_)=>{
 if(chosen is not Group g||Volumes.SelectedIndex<0)return;
 int i=Volumes.SelectedIndex;
 try{var v=await ReadVolume(i==0?g.Lead:g.Members[i-1],i==0);
 if(ReferenceEquals(chosen,g)&&Volumes.SelectedIndex==i)Volume.Value=v;}catch{Status.Text="Could not read the volume.";}
 };
 Loaded+=(_,_)=>{var a=Environment.GetCommandLineArgs().Skip(1).ToArray();if(a.Length>0)Accept(a);Run(()=>Search(IP.Text.Trim(),"",true));};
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
 dir=folder;ShowFolderCover(dir);LocationLabel.Text=folder;queue.Clear();history.Clear();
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
 bool countPending;
 async void RefreshCount(){
 if(countPending)return;
 countPending=true;
 await Task.Yield();
 countPending=false;
 Count.Text=$"Queue   ·   {queue.Count(t=>t.Included)} of {queue.Count} ticked";
 }
 void Changed(object sender,System.ComponentModel.PropertyChangedEventArgs e){
 RefreshCount();
 if(sender is Track t){
 if(t.Included)history.Remove(t);
 if(t==playing)Status.Text=t.Included?"Current song included.":"This song will finish, then playback will skip unticked songs.";
 }
 }
 void TickAll(object s,RoutedEventArgs e){foreach(var t in queue)t.Included=true;}
 void TickNone(object s,RoutedEventArgs e){foreach(var t in queue)t.Included=false;}
 Track Pick(int step)=>Track.Pick(queue,playing,step,Shuffle.IsChecked==true,Repeat.IsChecked==true,history,random);
 void Move(int delta){int i=Tracks.SelectedIndex;if(i>=0&&i+delta>=0&&i+delta<queue.Count){queue.Move(i,i+delta);Tracks.SelectedIndex=i+delta;}}
 void Up(object s,RoutedEventArgs e)=>Move(-1);
 void Down(object s,RoutedEventArgs e)=>Move(1);
 void Remove(object s,RoutedEventArgs e){if(Tracks.SelectedItem is Track t&&t!=playing&&!busy)queue.RemoveAt(Tracks.SelectedIndex);else Status.Text="Stop before removing the current track.";}
 void ClearQueue(object s,RoutedEventArgs e){if(playing==null&&!busy){scan++;queue.Clear();dir="";ShowFolderCover(dir);LocationLabel.Text="Drop a folder or audio files here";}else Status.Text="Stop playback before clearing the queue.";}
 async void Run(Func<Task> job){
 if(exiting)return;
 if(busy){Status.Text="Please wait for the previous command.";return;}busy=true;Rooms.IsEnabled=false;
 try{await job();}catch(Exception ex){Log("Command failed • "+ex.GetType().Name);Status.Text=ex.Message;}finally{busy=false;Rooms.IsEnabled=true;}
 }
 Group[] known=Array.Empty<Group>();
 Group chosen;
 int refresh;
 static bool Has(Group g,string id)=>g!=null&&g.Members.Any(r=>r.Id==id);
 static Group Locate(Group[] list,string id)=>list.FirstOrDefault(g=>Has(g,id)||g.Lead.Id==id);
 Group Selected()=>chosen??throw new Exception("Tick a room first.");
 void Draw(Group[] list,Group g,bool fullScan=false){
 if(!fullScan&&list!=known)list=Merge(list,known);

 var old=chosen;
 known=list;chosen=g;
 if(target!=null&&g!=null){target=g;server.Allow(g.Members.Append(g.Lead));}
 drawId++;lamps.Clear();refreshLevels.Clear();Rooms.Children.Clear();
 foreach(var room in list.SelectMany(x=>x.Members).OrderBy(x=>x.Name)){
 var box=new CheckBox{Content=room.Name,Tag=room,IsChecked=Has(g,room.Id),Padding=new Thickness(6,0,0,0),Margin=new Thickness(10,9,4,9),VerticalContentAlignment=VerticalAlignment.Center};
 box.Click+=TickRoom;SpeakerRow(room,box);
 }
 ShowActivity();RoomHint.Text=g==null?"Tick a room to choose its Sonos group.":(playing==null?"Selected":state=="PAUSED_PLAYBACK"?"Paused":"Playing")+"  ·  "+g;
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
 if(target!=null){await Release();Reset();}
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
 if(target!=null)await RequireOwner();
 Log("Request room "+(add?"join":"leave")+" • "+r.Name);
 await ChangeRoom(g,r,add);
 for(int i=0;i<9;i++){
 await Task.Delay(350);
 actual=await Topology(anchor.IP);
 var next=Locate(actual,anchor.Id);
 if(ConfirmChange(g,next,r,add)){
 Log("Confirmed room "+(add?"join":"leave")+" • "+r.Name);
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
 async Task Search(string address,string select="",bool startup=false){
 Status.Text="Looking for Sonos rooms…";
 retryAt=0;var list=await StartupRooms(address,Path.GetDirectoryName(config),startup);Log("Discovery • "+Report);devices.Clear();
 try{File.WriteAllText(LastIP,IP.Text.Trim());}catch{}
 var next=Locate(list,select??chosen?.Lead.Id);
 if(target!=null&&next==null)throw new Exception("Current playback room missing. Keeping previous selection.");
 Draw(list,next,true);
 Status.Text=list.Sum(g=>g.Members.Length)+" rooms found • "+string.Join(", ",list.SelectMany(g=>g.Members).Select(r=>r.Name))+". Scroll the room list to see more.";
 }
 void Find(object s,RoutedEventArgs e)=>Run(()=>Search(IP.Text.Trim(),target?.Lead.Id));
 static async Task<int> ReadVolume(Room r,bool all)=>int.Parse(Get(await Call(r.IP,all?"GetGroupVolume":"GetVolume",all?"":"<Channel>Master</Channel>",all?"GroupRenderingControl":"RenderingControl"),"CurrentVolume"));
 void VolumeSet(object s,RoutedEventArgs e)=>Run(async()=>{
 var g=Selected();int i=Volumes.SelectedIndex;bool all=i==0;var room=all?g.Lead:g.Members[i-1];int level=(int)Volume.Value;
 if(Volume.Value>50&&await Ask("Set volume to "+Volume.Value+"?","FolderPlay",true)==false)return;
 if(all)await Call(room.IP,"SnapshotGroupVolume","","GroupRenderingControl");
 await Call(room.IP,all?"SetGroupVolume":"SetVolume",(all?"":"<Channel>Master</Channel>")+"<DesiredVolume>"+level+"</DesiredVolume>",all?"GroupRenderingControl":"RenderingControl");
 foreach(var update in refreshLevels)update();Status.Text="Volume updated.";
 });
 int duration,seekVersion;
 bool updating,holding,pending;
 string DisplayTime(int seconds)=>seconds>=3600?Stamp(seconds):$"{seconds/60}:{seconds%60:00}";
 void UpdateTimeline(int elapsed,int length){
 updating=true;
 try{
 duration=Math.Max(0,length);
 Timeline.IsEnabled=length>1&&elapsed>=0;
 Timeline.Maximum=Math.Max(1,length);
 Timeline.Value=Math.Clamp(elapsed,0,duration);
 Clock.Text=DisplayTime(Math.Max(0,elapsed))+" / "+(duration>0?DisplayTime(duration):"–:––");
 }finally{updating=false;}
 }
 void ResetPosition(){
 seekVersion++;holding=pending=false;UpdateTimeline(0,0);
 }
 async void RequestSeek(){
 int version=++seekVersion;
 int destination=Math.Clamp((int)Math.Round(Timeline.Value),0,duration-1);
 pending=true;
 Clock.Text=DisplayTime(destination)+" / "+DisplayTime(duration);
 await Task.Delay(180);
 while(version==seekVersion&&(holding||busy))await Task.Delay(50);
 if(version!=seekVersion)return;
 if(target==null||playing==null){ResetPosition();return;}
 Run(async()=>{
 try{
 await RequireOwner();await SeekTo(target.Lead.IP,destination,duration);lastTime=destination;lastSample=Environment.TickCount64;Log("Seek • "+destination+"s");
 Status.Text="Playing position • "+DisplayTime(destination);
 }catch(Exception ex){Status.Text="Unable to seek. "+ex.Message;}
 finally{if(version==seekVersion){pending=false;seekVersion++;}}
 });
 }
 void Reset(){
 ResetHealth();ResetPosition();server.Clear();playing=null;target=null;url="";state="";PlayButton.Content="Play folder";TitleLine.Text="Ready to play";Detail.Text=Clock.Text="";Art.Source=null;history.Clear();Draw(known,chosen);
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
 if(exiting)return;ResetHealth();ResetPosition();target=g;playing=t;RoomHint.Text="Playing  ·  "+g;started=false;waits=0;
 url=await server.Serve(t.PathName,g);
 if(exiting)return;await Set(g.Lead.IP,url);if(exiting)return;await Call(g.Lead.IP,"Play","<Speed>1</Speed>");Log("Play • "+g);
 state="PLAYING";PlayButton.Content="Pause";Tracks.SelectedItem=t;Tracks.ScrollIntoView(t);
 TitleLine.Text=Path.GetFileNameWithoutExtension(t.PathName);Detail.Text="";Clock.Text="";Art.Source=null;Status.Text="Playing on "+g;
 try{
 using var tag=TagLib.File.Create(t.PathName);
 TitleLine.Text=tag.Tag.Title??TitleLine.Text;Detail.Text=string.Join("   ·   ",new[]{tag.Tag.FirstPerformer,tag.Tag.Album}.Where(x=>!string.IsNullOrWhiteSpace(x)));
 var bytes=tag.Tag.Pictures.FirstOrDefault()?.Data.Data;
 var cover=bytes==null?await Task.Run(()=>FolderCoverPath(Path.GetDirectoryName(t.PathName))):null;
 if(cover!=null)bytes=await File.ReadAllBytesAsync(cover);if(playing!=t)return;
 if(bytes!=null){using var ms=new MemoryStream(bytes);Art.Source=Bitmap.DecodeToWidth(ms,180);}
 }catch{}
 }catch{Reset();throw;}
 }
 void Play(object s,RoutedEventArgs e)=>Run(async()=>{
 if(playing==null){if(queue.Count==0)throw new Exception("Open a music folder first.");history.Clear();await Start(Pick(1)??throw new Exception("Tick at least one song to play."));return;}
 await RequireOwner();bool resume=state=="PAUSED_PLAYBACK";
 await Call(target.Lead.IP,resume?"Play":"Pause",resume?"<Speed>1</Speed>":"");state=resume?"PLAYING":"PAUSED_PLAYBACK";PlayButton.Content=resume?"Pause":"Resume";
 });
 void TrackClick(object s,TappedEventArgs e){if(s is TextBlock {DataContext:Track t}){
 if(!t.Included){Status.Text="Tick this song before playing it.";return;}
 Run(()=>Start(t));
 }}
 void Stop(object s,RoutedEventArgs e)=>Run(async()=>{try{await Release();}finally{Reset();}Status.Text="Stopped.";});
 async Task Advance(int step){
 if(playing==null)return;
 var next=Pick(step);
 if(next==null){
 if(state!="STOPPED")await Release();
 Reset();Status.Text="End of selected songs.";return;
 }
 await Start(next);
 }
 void Prev(object s,RoutedEventArgs e)=>Run(()=>Advance(-1));
 void Next(object s,RoutedEventArgs e)=>Run(()=>Advance(1));
 async void Poll(object s,EventArgs e){
 if(exiting||busy||polling||chosen==null||pending||holding||Environment.TickCount64<retryAt)return;
 int version=seekVersion;
 polling=true;var token=url;
 try{
 if(++refresh%4==0||failures>0){
 var previous=chosen;
 var fresh=Merge(await Topology(previous.Lead.IP),known);
 if(exiting||busy||token!=url||chosen!=previous)return;
 var latest=Locate(fresh,previous.Lead.Id);
 if(latest!=null&&(!latest.Members.ToHashSet().SetEquals(previous.Members)||latest.Lead!=previous.Lead||!known.SelectMany(x=>x.Members).ToHashSet().SetEquals(fresh.SelectMany(x=>x.Members)))){
 Draw(fresh,latest);Status.Text="Rooms updated from Sonos.";
 }
 }
 if(playing==null){if(failures>0){ResetHealth();Status.Text="Room reconnected.";RoomHint.Text="Selected • "+chosen;}return;}
 var ip=target.Lead.IP;
 var tr=await Call(ip,"GetTransportInfo");var pos=await Call(ip,"GetPositionInfo");
 if(exiting||busy||token!=url||ip!=target?.Lead.IP||version!=seekVersion||holding||pending)return;
 if(failures>0){Log("Connection restored • "+ip);failures=0;retryAt=0;Status.Text="Connected • "+target;}
 var uri=Get(pos,"TrackURI");
 if(uri!=""&&uri!="NOT_IMPLEMENTED"&&uri!=url){Reset();Status.Text="Another source took over playback.";return;}
 state=Get(tr,"CurrentTransportState");ShowActivity();RoomHint.Text=(state=="PAUSED_PLAYBACK"?"Paused":"Playing")+"  ·  "+target;UpdateTimeline(Seconds(Get(pos,"RelTime")),Seconds(Get(pos,"TrackDuration")));
 if(state=="PLAYING"){
 lastTime=Seconds(Get(pos,"RelTime"));lastLength=Seconds(Get(pos,"TrackDuration"));lastSample=Environment.TickCount64;
 started=true;PlayButton.Content="Pause";}
 if(state=="PAUSED_PLAYBACK"){lastTime=-1;PlayButton.Content="Resume";}
 if(state=="STOPPED"){
 if(started&&Get(tr,"CurrentTransportStatus")!="ERROR_OCCURRED"){
 if(Finished(lastLength,lastTime,Environment.TickCount64-lastSample,true)){
 Run(async()=>{await RequireOwner();await Advance(1);});
 }else{Log("Stopped before confirmed end of track");Reset();Status.Text="Playback stopped. Queue retained.";}
 }
 else if(++waits>=5){Reset();Status.Text="Speaker could not play the file. Check private network firewall access and format.";}
 }
 }catch(Exception ex){if(!exiting&&!busy&&token==url)Failure(ex);}finally{polling=false;}
 }
}
