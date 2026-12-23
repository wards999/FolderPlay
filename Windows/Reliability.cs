using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using static Engine;
#if WINDOWS
using System.Windows;
#else
using Avalonia.Interactivity;
namespace FP;
#endif
public partial class Player{
 bool exiting,finishedClose;
 int failures,lastTime=-1,lastLength=-1;
 long retryAt,lastSample;
 string LogPath=>Path.Combine(Path.GetDirectoryName(config),"playback.log");
 void Log(string message){
 try{
 Directory.CreateDirectory(Path.GetDirectoryName(config));
 if(File.Exists(LogPath)&&new FileInfo(LogPath).Length>128*1024)File.Move(LogPath,LogPath+".old",true);
 File.AppendAllText(LogPath,DateTimeOffset.Now.ToString("u")+" "+message+Environment.NewLine);
 }catch{}
 }
 void ViewLog(object s,RoutedEventArgs e){
 try{
 if(!File.Exists(LogPath))Log("Log opened");
 System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LogPath){UseShellExecute=true});
 }catch{Status.Text="Log location • "+LogPath;}
 }
 void CheckIP(object s,RoutedEventArgs e)=>Run(async()=>{
 string ip=IP.Text.Trim();
 if(!LocalAddress(ip))throw new Exception("Enter the speaker’s private IPv4 address beside Find rooms, then press Check IP.");
 Status.Text="Checking "+ip+"…";
 string result="";
 try{
 var info=await Identify(new Room("","",ip)).WaitAsync(TimeSpan.FromSeconds(6));
 result=info.Model+" at "+ip+" responded.";
 }catch{result="No device description from "+ip+".";}
 try{
 var list=await Topology(ip);
 var found=list.SelectMany(x=>x.Members).FirstOrDefault(r=>r.IP==ip);
 result+=found==null?" Sonos replied but the address is not listed as a visible room.":" Room • "+found.Name+".";
 if(target==null&&list.Length>0){
 var combined=Merge(list,known);
 Draw(combined,Locate(combined,chosen?.Lead.Id),true);
 }else if(target!=null)result+=" Use Find rooms to refresh.";
 }catch(Exception ex){result+=" Room list unavailable. "+ex.GetBaseException().Message;}
 Status.Text=result;Report+="\n"+result;Log(result);
 });
 void ResetHealth(){
 failures=0;retryAt=0;lastSample=0;lastTime=lastLength=-1;
 }
 void Failure(Exception ex){
 failures++;
 int seconds=RetrySeconds(failures);
 retryAt=Environment.TickCount64+seconds*1000L;
 Status.Text="No response from "+chosen?.Lead.Name+". Retrying in "+seconds+"s. Use Find rooms to retry now.";
 if(failures<=5||failures%10==0)Log("Check failed • "+chosen?.Lead.IP+" • "+ex.GetType().Name+" • retry "+seconds+"s");
 state="UNKNOWN";ShowActivity();RoomHint.Text="Reconnecting • "+chosen;
 }
 async Task RequireOwner(){
 if(target==null||!await Owns(target.Lead.IP,url)){
 Log("Source changed or ownership could not be confirmed");
 Reset();throw new Exception("FolderPlay no longer controls this source. Playback left untouched.");
 }
 }
 async Task Release(){
 var group=target;
 if(group==null)return;
 bool stopped=await StopOwned(group.Lead.IP,url);
 Log(stopped?"Stopped own stream":"Skipped Stop • source changed or unknown");
 }
 void ConfigureClose(){
 Closing+=async (_,e)=>{
 if(finishedClose)return;
 e.Cancel=true;
 if(exiting)return;
 exiting=true;IsEnabled=false;Status.Text="Closing FolderPlay…";
 await Task.Yield();
 try{
 for(int i=0;busy&&i<30;i++)await Task.Delay(50);
 if(target!=null){
 using var limit=new System.Threading.CancellationTokenSource(3000);
 bool stopped=await StopOwned(target.Lead.IP,url,limit.Token);
 Log(stopped?"Exit • own stream stopped":"Exit • source unconfirmed, no Stop sent");
 }
 }catch(Exception ex){Log("Exit • unable to confirm stop • "+ex.GetType().Name);}
 try{await server.Shutdown();}catch(Exception ex){Log("Server shutdown • "+ex.GetType().Name);}
 finishedClose=true;Close();
 };
 }
}
