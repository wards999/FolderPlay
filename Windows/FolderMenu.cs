using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using static Engine;

public partial class Player {
 const string MenuKey=@"Software\Classes\Directory\shell\FolderPlay.PlayFolder";
 static string Command=>ExplorerCommand(Environment.ProcessPath);
 static string PipeName=>"FolderPlay17-"+System.Security.Principal.WindowsIdentity.GetCurrent().User.Value+"-"+System.Diagnostics.Process.GetCurrentProcess().SessionId;
 string SavedRooms=>Path.Combine(Path.GetDirectoryName(config),"last-rooms.json");
 static bool Registered(){
 using var key=Registry.CurrentUser.OpenSubKey(MenuKey+@"\command");
 return string.Equals(key?.GetValue("") as string,Command,StringComparison.OrdinalIgnoreCase);
 }
 void MenuChanged(object sender,RoutedEventArgs args){
 try{
 if(ExplorerMenu.IsChecked==true){
 using var key=Registry.CurrentUser.CreateSubKey(MenuKey);
 key.SetValue("","Play folder on Sonos");
 key.SetValue("Icon",$"\"{Environment.ProcessPath}\",0");
 key.SetValue("MultiSelectModel","Single");
 using var verb=key.CreateSubKey("command");
 verb.SetValue("",Command);
 Status.Text="Right-click a folder in Explorer and choose Play folder on Sonos. On Windows 11 look under Show more options.";
 }else{
 if(Registered())Registry.CurrentUser.DeleteSubKeyTree(MenuKey,false);
 Status.Text="Removed the FolderPlay menu entry.";
 }
 }catch(Exception ex){ExplorerMenu.IsChecked=ExplorerMenu.IsChecked!=true;Status.Text=ex.Message;}
 }
 static void Launch(){
 var args=Environment.GetCommandLineArgs().Skip(1).ToArray();
 if(args.Length==2&&args[0]=="--play-folder"){
 try{
 using var client=new NamedPipeClientStream(".",PipeName,PipeDirection.Out,PipeOptions.CurrentUserOnly);
 client.Connect(400);
 using var writer=new BinaryWriter(client);
 writer.Write(args[1]);return;
 }catch(TimeoutException){}catch(IOException){}
 }
 new Application().Run(new Player());
 }
 async Task Listen(){
 while(true){
 try{
 using var pipe=new NamedPipeServerStream(PipeName,PipeDirection.In,1,PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
 await pipe.WaitForConnectionAsync().ConfigureAwait(false);
 using var reader=new BinaryReader(pipe);
 var folder=reader.ReadString();
 Dispatcher.InvokeAsync(()=>PlayExplorer(folder)).Task.GetAwaiter().GetResult();
 }catch(UnauthorizedAccessException){return;}catch(IOException){await Task.Delay(200).ConfigureAwait(false);}
 catch{return;}
 }
 }
 void Ready(object sender,RoutedEventArgs args){
 Loaded-=Ready;
 try{ExplorerMenu.IsChecked=Registered();}catch{}
 _=Task.Run(Listen);
 var a=Environment.GetCommandLineArgs().Skip(1).ToArray();
 if(a.Length==2&&a[0]=="--play-folder"){PlayExplorer(a[1]);return;}
 if(a.Length>0)Accept(a);
 Run(()=>Search(IP.Text.Trim(),"",true));
 }
 void Remember(Group g){
 try{File.WriteAllText(SavedRooms,JsonSerializer.Serialize(g.Members.Select(r=>r.Id).ToArray()));}catch(IOException){}catch(UnauthorizedAccessException){}
 }
 async void PlayExplorer(string path){
 Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();
 for(int i=0;busy&&i<150;i++)await Task.Delay(100);
 Run(async()=>{
 if(!Path.IsPathFullyQualified(path))throw new Exception("Choose a folder in Explorer.");
 Status.Text="Reading "+path;
 var files=await Task.Run(()=>Files(path,false).ToArray());
 if(files.Length==0)throw new Exception("No supported songs directly in this folder. Current queue unchanged.");
 string[] ids=chosen?.Members.Select(r=>r.Id).ToArray();
 if(ids==null)try{ids=JsonSerializer.Deserialize<string[]>(File.ReadAllText(SavedRooms));}catch{}
 Group[] groups=null;Group match=null;
 try{
 groups=chosen==null?await StartupRooms(IP.Text.Trim(),Path.GetDirectoryName(config),true):await Topology(chosen.Lead.IP);
 match=MatchRooms(groups,ids);
 }catch(Exception ex)when(playing==null){Status.Text=ex.Message;}
 if(playing!=null){
 if(match==null||target.Lead.Id!=match.Lead.Id)throw new Exception("The Sonos group changed. Stop playback and check the rooms first.");
 await Release();Reset();
 }
 ++scan;Deep.IsChecked=false;dir=path;ShowFolderCover(dir);LocationLabel.Text=path;queue.Clear();history.Clear();
 foreach(var file in files)queue.Add(new(file));
 prefs.Recent.Remove(path);prefs.Recent.Insert(0,path);if(prefs.Recent.Count>10)prefs.Recent.RemoveAt(10);RefreshPlaces();
 if(groups==null){Status.Text="Folder loaded. Find rooms, tick a room and press Play folder. See Details for connection information.";return;}
 Draw(groups,match);
 if(match==null){Status.Text="Tick the rooms you want and press Play folder. Explorer will remember them.";return;}
 await Start(Pick(1));
 });
 }
}
