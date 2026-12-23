using System.Net.NetworkInformation;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;

record Room(string Name,string Id,string IP,bool Stereo=false);
record Group(Room Lead,Room[] Members){
 public override string ToString()=>string.Join(" + ",Members.Select(m=>m.Name));
}
class Engine{
 public static string FolderCoverPath(string folder){
 if(string.IsNullOrEmpty(folder))return null;
 try{
 var names=new[]{"folder.jpg","folder.png","cover.jpg","cover.png"};
 var exact=Path.Combine(folder,names[0]);
 if(File.Exists(exact))return exact;
 var matches=new string[names.Length];
 foreach(var path in Directory.EnumerateFiles(folder,"*",new EnumerationOptions{
 AttributesToSkip=0,RecurseSubdirectories=false
 })){
 var name=Path.GetFileName(path);
 var index=Array.FindIndex(names,n=>string.Equals(n,name,StringComparison.OrdinalIgnoreCase));
 if(index<0)continue;
 if(index==0)return path;
 if(matches[index]==null||name==names[index])matches[index]=path;
 }
 return matches.FirstOrDefault(p=>p!=null);
 }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
 }
 // A previous address is only a hint. Never draw or control rooms from disk.
 public static async Task<Group[]> QuickRooms(Room[] previous,string manual,
     Func<string,System.Threading.CancellationToken,Task<Group[]>> query){
 if(previous==null||previous.Length==0||previous.Length>128||
    previous.Any(r=>r==null||string.IsNullOrWhiteSpace(r.Id)||string.IsNullOrEmpty(r.IP)||!LocalAddress(r.IP)))return null;
 if(manual!=""&&!previous.Any(r=>r.IP==manual))return null;
 using var limit=new System.Threading.CancellationTokenSource(850);
 var token=limit.Token;
 var expected=previous.Select(r=>r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
 async Task<Group[]> TryRoom(string ip){
 try{
 var groups=await query(ip,token);
 var live=groups.SelectMany(g=>g.Members).ToArray();
 if(live.All(r=>LocalAddress(r.IP))&&live.Any(r=>r.IP==ip)&&
    (manual==""||live.Any(r=>r.IP==manual))&&
    expected.IsSubsetOf(live.Select(r=>r.Id)))return groups;
 }catch(Exception){}
 return null;
 }
 var pending=previous.Select(r=>r.IP).Distinct().Take(4).Select(TryRoom).ToList();
 while(pending.Count>0&&!token.IsCancellationRequested){
 var done=await Task.WhenAny(pending);
 pending.Remove(done);
 var result=await done;
 if(result!=null){limit.Cancel();return result;}
 }
 return null;
 }
 public static async Task<Group[]> StartupRooms(string address,string directory,bool quick){
 var path=Path.Combine(directory,"discovery.json");
 Group[] list=null;
 if(quick)try{
 var old=System.Text.Json.JsonSerializer.Deserialize<Room[]>(File.ReadAllText(path));
 list=await QuickRooms(old,address,async (ip,ct)=>Parse(Get(await Call(ip,"GetZoneGroupState","","ZoneGroupTopology",ct),"ZoneGroupState")));
 }catch(Exception){}
 if(list==null)list=await Discover(address,true);
 else Report="Live rooms from a remembered speaker • "+string.Join(", ",list.SelectMany(g=>g.Members).Select(r=>r.Name+" ("+r.IP+")"));
 try{
 Directory.CreateDirectory(directory);
 var rooms=list.SelectMany(g=>g.Members).Select(r=>new Room("",r.Id,r.IP)).ToArray();
 File.WriteAllText(path,System.Text.Json.JsonSerializer.Serialize(rooms));
 }catch(Exception){}
 return list;
 }
 public static int RetrySeconds(int failures)=>failures<=0?0:1<<Math.Min(failures,5);
 public static bool ConfirmChange(Group old,Group next,Room room,bool add){
 if(next==null)return false;
 var expected=old.Members.Select(m=>m.Id).ToHashSet();
 if(add)expected.Add(room.Id);else expected.Remove(room.Id);
 return expected.SetEquals(next.Members.Select(m=>m.Id));
 }
 public static bool Finished(int duration,int elapsed,long ageMs,bool wasPlaying){
 if(!wasPlaying||duration<1||elapsed<0||ageMs>6500)return false;
 return elapsed+Math.Min(3,ageMs/1000.0+1.5)>=duration;
 }
 public static bool LocalAddress(string input){
 if(input.Split('.').Length!=4||!IPAddress.TryParse(input,out var ip)||ip.ToString()!=input)return false;
 var b=ip.GetAddressBytes();
 return b.Length==4&&(b[0]==10||b[0]==192&&b[1]==168||b[0]==172&&b[1]>=16&&b[1]<=31);
 }
 public static async Task<bool> Owns(string ip,string expected,System.Threading.CancellationToken ct=default){
 if(string.IsNullOrEmpty(expected))return false;
 var current=Get(await Call(ip,"GetPositionInfo",ct:ct),"TrackURI");
 if(current==""||current=="NOT_IMPLEMENTED")
 current=Get(await Call(ip,"GetMediaInfo",ct:ct),"CurrentURI");
 return current==expected;
 }
 public static async Task<bool> StopOwned(string ip,string expected,System.Threading.CancellationToken ct=default){
 if(!await Owns(ip,expected,ct))return false;
 await Call(ip,"Stop",ct:ct);return true;
 }
 public async Task Shutdown(){
 Clear();
 if(app==null)return;
 using var limit=new System.Threading.CancellationTokenSource(900);
 try{await app.StopAsync(limit.Token);}catch(OperationCanceledException){}
 }

 public static string ExplorerCommand(string executable)=>"\""+executable+"\" --play-folder \"%1\"";
 public static Group MatchRooms(Group[] groups,string[] ids)=>ids==null||ids.Length==0?null:groups.FirstOrDefault(g=>g.Members.Select(r=>r.Id).ToHashSet().SetEquals(ids));
 public record Device(string Model,string Firmware){
 public int Artwork(string colour)=>Icon+(colour=="White"?16:0);
 public int Icon{
 get{
 var key=new string(Model.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()).Replace("sonos","");
 if(key=="s1"||key=="playone")return 0;
 string[] families={"play1","play3","play5","one","era100","era300","move","roam","arc","beam","sub","submini","amp","port","symfonisk"};
 if(key.StartsWith("submini"))return 11;
 if(key.StartsWith("five"))return 2;
 if(key.StartsWith("playbar")||key.StartsWith("ray")||key.StartsWith("playbase"))return 9;
 if(key.StartsWith("connectamp"))return 12;
 if(key.StartsWith("connect"))return 13;
 var index=Array.FindIndex(families,k=>key.StartsWith(k,StringComparison.Ordinal));
 return index<0?15:index;
 }}
 }
 public static bool IsPair(string map){
 var parts=(map??"").Split(';').Select(v=>v.Split(':')).Where(v=>v.Length==2).ToArray();
 return parts.Any(l=>l[1].Split(',').All(x=>x=="LF")&&parts.Any(r=>r[0]!=l[0]&&r[1].Split(',').All(x=>x=="RF")));
 }
 public static Device Describe(string xml){
 var doc=XDocument.Parse(xml.TrimStart((char)0xfeff).Trim().TrimEnd((char)0));
 var device=doc.Root.DescendantsAndSelf().FirstOrDefault(e=>e.Name.LocalName.Equals("device",StringComparison.OrdinalIgnoreCase))??doc.Root;
 string Field(string name)=>device.Elements().FirstOrDefault(e=>e.Name.LocalName.Equals(name,StringComparison.OrdinalIgnoreCase))?.Value.Trim()??"";
 string model=Field("modelName"),code=Field("modelNumber"),firmware=Field("softwareVersion");
 var named=new Device(model,firmware);
 if(named.Icon!=15)return named;
 if(code.Equals("S1",StringComparison.OrdinalIgnoreCase)||model.Equals("S1",StringComparison.OrdinalIgnoreCase))return new Device("Sonos PLAY:1",firmware);
 foreach(var label in new[]{Field("modelDescription"),Field("friendlyName")}){
 var match=System.Text.RegularExpressions.Regex.Match(label,@"\b(?:Sonos\s+)?PLAY\s*:?\s*([135])\b",System.Text.RegularExpressions.RegexOptions.IgnoreCase);
 if(match.Success)return new Device("Sonos PLAY:"+match.Groups[1].Value,firmware);
 }
 return new Device(model.Length>0?model:code.Length>0?code:"Unknown model",firmware);
 }
 public static async Task<Device> Identify(Room room){
 for(int attempt=0;;attempt++){
 try{
 using var req=new HttpRequestMessage(HttpMethod.Get,$"http://{room.IP}:1400/xml/device_description.xml");
 req.Headers.UserAgent.ParseAdd("FolderPlay/2.0 UPnP/1.0");
 using var response=await http.SendAsync(req);
 response.EnsureSuccessStatusCode();
 var info=Describe(await response.Content.ReadAsStringAsync());
 if(info.Model!="Unknown model"||attempt>0)return info;
 }catch(Exception ex)when(attempt==0&&(ex is HttpRequestException or TaskCanceledException or System.Xml.XmlException)){}
 await Task.Delay(450);
 }
 }
 public static Task RoomVolume(Room room,int value)=>Call(room.IP,"SetVolume","<Channel>Master</Channel><DesiredVolume>"+Math.Clamp(value,0,100)+"</DesiredVolume>","RenderingControl");

 public static readonly Dictionary<string,string> Types=new(StringComparer.OrdinalIgnoreCase){
 {".mp3","audio/mpeg"},{".flac","audio/flac"},{".m4a","audio/mp4"},{".aac","audio/aac"},{".wav","audio/wav"},{".ogg","audio/ogg"},{".aiff","audio/aiff"},{".aif","audio/aiff"},{".wma","audio/x-ms-wma"}};
 public static IEnumerable<string> Files(string dir,bool deep)=>Directory.EnumerateFiles(dir,"*",new EnumerationOptions{RecurseSubdirectories=deep,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System}).Where(p=>Types.ContainsKey(Path.GetExtension(p))).OrderBy(p=>System.Text.RegularExpressions.Regex.Replace(p,@"\d+",m=>m.Value.PadLeft(15,'0')),StringComparer.OrdinalIgnoreCase);
 static HttpClient http=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(5)};
 public static string Get(XContainer x,string key)=>x.Descendants().FirstOrDefault(e=>e.Name.LocalName==key)?.Value??"";
 public static async Task<XDocument> Call(string ip,string action,string args="",string svc="AVTransport",System.Threading.CancellationToken ct=default){
 string ns="urn:schemas-upnp-org:service:"+svc+":1";
 string instance=svc=="ZoneGroupTopology"?"":"<InstanceID>0</InstanceID>";
 var content=new StringContent($"<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{action} xmlns:u=\"{ns}\">{instance}{args}</u:{action}></s:Body></s:Envelope>",Encoding.UTF8,"text/xml");
 using var req=new HttpRequestMessage(HttpMethod.Post,$"http://{ip}:1400/"+(svc=="ZoneGroupTopology"?"ZoneGroupTopology": "MediaRenderer/"+svc)+"/Control"){Content=content};
 req.Headers.TryAddWithoutValidation("SOAPACTION",$"\"{ns}#{action}\"");
 using var res=await http.SendAsync(req,ct);
 var body=(await res.Content.ReadAsStringAsync()).TrimStart((char)0xfeff).Trim();
 if(!res.IsSuccessStatusCode&&!body.Contains("errorCode"))throw new Exception($"HTTP {(int)res.StatusCode} from {ip} during {action}. Check Sonos UPnP access.");
 var doc=XDocument.Parse(body);
 if(!res.IsSuccessStatusCode)throw new Exception(action+" failed on "+ip+" (Sonos "+Get(doc,"errorCode")+"). Check Sonos UPnP access and refresh rooms.");
 return doc;
 }
 public static Group[] Parse(string xml){
 var result=new List<Group>();
 foreach(var g in XDocument.Parse(xml.TrimStart((char)0xfeff).Trim()).Descendants().Where(x=>x.Name.LocalName=="ZoneGroup")){
 var members=new List<Room>();Room lead=null;
 foreach(var e in g.Elements().Where(x=>x.Name.LocalName=="ZoneGroupMember")){
 if(!Uri.TryCreate((string)e.Attribute("Location"),UriKind.Absolute,out var loc)||!IPAddress.TryParse(loc.Host,out var addr)||addr.AddressFamily!=AddressFamily.InterNetwork)continue;
 var id=(string)e.Attribute("UUID");if(string.IsNullOrEmpty(id))continue;
 var room=new Room((string)e.Attribute("ZoneName")??addr.ToString(),id,addr.ToString(),IsPair((string)e.Attribute("ChannelMapSet")));
 if(id==(string)g.Attribute("Coordinator"))lead=room;
 if((string)e.Attribute("Invisible")!="1")members.Add(room);
 }
 if(lead!=null&&members.Count>0)result.Add(new(lead,members.ToArray()));
 }
 return result.OrderBy(g=>g.ToString()).ToArray();
 }
 public static string Report="";
 public static Func<Task<(string[] Ips,string Info)>> WindowsLookup;
 static async Task<(string[] Ips,string Info)> Probe(IPAddress local){
 var found=new HashSet<string>();
 try{
 using var u=new UdpClient(new IPEndPoint(local,0));
 u.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,local.GetAddressBytes());
 var dest=new IPEndPoint(IPAddress.Parse("239.255.255.250"),1900);
 using var c=new System.Threading.CancellationTokenSource(4100);
 async Task Send(){
 foreach(var st in new[]{"urn:schemas-upnp-org:device:ZonePlayer:1","ssdp:all","urn:schemas-upnp-org:device:ZonePlayer:1"}){
 var data=Encoding.ASCII.GetBytes($"M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: {st}\r\n\r\n");
 await u.SendAsync(data,data.Length,dest);await Task.Delay(700);
 }}
 var send=Send();
 try{while(true){
 var r=await u.ReceiveAsync(c.Token);string reply=Encoding.ASCII.GetString(r.Buffer);
 if(new[]{"ZonePlayer","RINCON_","Sonos"}.Any(k=>reply.Contains(k,StringComparison.OrdinalIgnoreCase)))found.Add(r.RemoteEndPoint.Address.ToString());
 }}catch(OperationCanceledException){}
 await send;
 return(found.ToArray(),local+" — "+found.Count+" Sonos responders");
 }catch(Exception ex){return(found.ToArray(),local+" — "+ex.Message);}
 }
 public static async Task<Group[]> Discover(string ip,bool includeNetwork=false){
 Report="";string[] ips;
 if(ip!=""){
 if(!IPAddress.TryParse(ip,out var addr)||addr.AddressFamily!=AddressFamily.InterNetwork||ip.Split('.').Length!=4)throw new Exception("Enter just the speaker IPv4 address, e.g. 192.168.1.42.");
 ip=addr.ToString();
 if(!includeNetwork)return await ReadAll(new[]{ip});
 }{
 var locals=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType!=NetworkInterfaceType.Loopback&&n.SupportsMulticast)
 .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address).Where(a=>a.AddressFamily==AddressFamily.InterNetwork).Distinct().ToArray();
 var windows=WindowsLookup?.Invoke();
 var responses=await Task.WhenAll(locals.Select(Probe));
 Report=string.Join(Environment.NewLine,responses.Select(r=>r.Info));
 ips=responses.SelectMany(r=>r.Ips).Distinct().ToArray();
 if(windows!=null){
 var extra=await windows;
 Report+="\n"+extra.Info;
 ips=ips.Concat(extra.Ips).Distinct().ToArray();
 }
 if(ip!="")ips=ips.Prepend(ip).Distinct().ToArray();
 if(ips.Length==0)throw new Exception($"No Sonos address from {locals.Length} adapter(s) or Windows. Click Details. Enter the Associated Product IP and click Find rooms.");
 }
 return await ReadAll(ips);
 }
 public static Group[] Merge(params Group[][] sources){
 var accepted=new List<Group>();
 var used=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 foreach(var list in sources)foreach(var g in list){
 var ids=g.Members.Append(g.Lead).Select(r=>r.Id).ToArray();
 if(ids.Any(used.Contains))continue;
 accepted.Add(g);used.UnionWith(ids);
 }
 return accepted.OrderBy(g=>g.ToString()).ToArray();
 }
 public static async Task<Group[]> ReadAll(IEnumerable<string> ips){
 using var limit=new System.Threading.SemaphoreSlim(6);
 var answers=await Task.WhenAll(ips.Distinct().Select(async a=>{
 await limit.WaitAsync();
 try{
 var response=await Call(a,"GetZoneGroupState","","ZoneGroupTopology");
 var xml=Get(response,"ZoneGroupState");
 if(string.IsNullOrWhiteSpace(xml))throw new Exception("Missing ZoneGroupState in Sonos reply.");
 var groups=Parse(xml);
 var entries=XDocument.Parse(xml.TrimStart((char)0xfeff).Trim()).Descendants()
 .Where(e=>e.Name.LocalName=="ZoneGroupMember"||e.Name.LocalName=="Satellite")
 .Select(e=>((string)e.Attribute("ZoneName")??"Unnamed")+
 (e.Name.LocalName=="Satellite"?" (satellite)":(string)e.Attribute("Invisible")=="1"?" (hidden by Sonos)":groups.Any(g=>g.Members.Any(m=>m.Id==(string)e.Attribute("UUID")))?"":" (missing group or address)"));
 return (Groups:groups,Line:a+" → "+(groups.Length==0?"No visible groups. ":"")+string.Join(", ",entries));
 }catch(Exception ex){
 return (Groups:Array.Empty<Group>(),Line:a+" → "+(ex is OperationCanceledException?"Timed out on TCP 1400":ex.GetBaseException().Message));
 }finally{limit.Release();}
 }));
 Report+="\n"+string.Join("\n",answers.Select(x=>x.Line));
 var result=Merge(answers.OrderByDescending(x=>x.Groups.Sum(g=>g.Members.Length)).Select(x=>x.Groups).ToArray());
 if(result.Length==0)throw new Exception("No visible rooms. Click Details for the replies from each speaker.");
 Report+="\nRooms shown • "+string.Join(", ",result.SelectMany(g=>g.Members).Select(r=>r.Name+" ("+r.IP+")"));
 return result;
 }
 WebApplication app;
 record StreamInfo(string Path,string Route,string[] Allowed);
 volatile StreamInfo current;
 public void Allow(IEnumerable<Room> rooms){
 if(current is StreamInfo f)current=f with{Allowed=rooms.Select(r=>r.IP).Distinct().ToArray()};
 }
 public static async Task<Group[]> Topology(string ip)=>Parse(Get(await Call(ip,"GetZoneGroupState","","ZoneGroupTopology"),"ZoneGroupState"));
 public static Task ChangeRoom(Group g,Room r,bool add){
 if(add)return Set(r.IP,"x-rincon:"+g.Lead.Id);
 if(r.Id!=g.Lead.Id)return Call(r.IP,"BecomeCoordinatorOfStandaloneGroup");
 var other=g.Members.First(m=>m.Id!=r.Id);
 return Call(r.IP,"DelegateGroupCoordinationTo","<NewCoordinator>"+WebUtility.HtmlEncode(other.Id)+"</NewCoordinator><RejoinGroup>0</RejoinGroup>");
 }
 public void Clear()=>current=null;
 public async Task<string> Serve(string path,Group group){
 if(!File.Exists(path)||!Types.ContainsKey(Path.GetExtension(path)))throw new Exception("Cannot play "+path);
 if(app==null){
 var b=WebApplication.CreateBuilder(Array.Empty<string>());b.Logging.ClearProviders();b.WebHost.UseUrls("http://0.0.0.0:0");
 var web=b.Build();
 web.Run(async ctx=>{
 var f=current;
 if(f==null||ctx.Request.Path.Value!=f.Route||!f.Allowed.Contains(ctx.Connection.RemoteIpAddress.ToString())||!(ctx.Request.Method is "GET" or "HEAD")){ctx.Response.StatusCode=404;return;}
 await Results.File(f.Path,Types[Path.GetExtension(f.Path)],enableRangeProcessing:true).ExecuteAsync(ctx);
 });
 await web.StartAsync();app=web;
 }
 using var socket=new UdpClient();socket.Connect(group.Lead.IP,1400);
 var local=((IPEndPoint)socket.Client.LocalEndPoint).Address;
 var route="/"+Guid.NewGuid().ToString("N")+Path.GetExtension(path).ToLowerInvariant();
 current=new(path,route,group.Members.Append(group.Lead).Select(m=>m.IP).ToArray());
 return $"http://{local}:{new Uri(app.Urls.First()).Port}{route}";
 }
 public static string Stamp(int seconds)=>$"{seconds/3600}:{seconds/60%60:00}:{seconds%60:00}";
 public static int Seconds(string value){
 var fields=value.Split(':');
 if(fields.Length!=3||!int.TryParse(fields[0],out int h)||h<0||h>9999||
 !int.TryParse(fields[1],out int m)||m<0||m>59||!int.TryParse(fields[2].Split('.')[0],out int sec)||sec<0||sec>59)return -1;
 return h*3600+m*60+sec;
 }
 public static Task SeekTo(string ip,int seconds,int duration){
 if(duration<2)throw new ArgumentOutOfRangeException(nameof(duration));
 return Call(ip,"Seek","<Unit>REL_TIME</Unit><Target>"+Stamp(Math.Clamp(seconds,0,duration-1))+"</Target>");
 }
 public static Task Set(string ip,string uri)=>Call(ip,"SetAVTransportURI","<CurrentURI>"+WebUtility.HtmlEncode(uri)+"</CurrentURI><CurrentURIMetaData/>");
}

public sealed class Track(string pathName) : System.ComponentModel.INotifyPropertyChanged {
 public string PathName {get;}=pathName;
 public string Label=>Path.GetFileName(PathName);
 bool included=true;
 public bool Included {
  get=>included;
  set{
   if(included==value)return;
   included=value;
   PropertyChanged?.Invoke(this,new(nameof(Included)));
  }
 }
 public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
 public static Track Pick(IList<Track> tracks,Track current,int step,bool shuffle,bool repeat,HashSet<Track> played,Random rng){
  if(shuffle&&step>0){
   if(current!=null)played.Add(current);
   var left=tracks.Where(t=>t.Included&&!played.Contains(t)).ToArray();
   if(left.Length==0&&repeat){
    played.Clear();
    left=tracks.Where(t=>t.Included).ToArray();
    if(left.Length>1)left=left.Where(t=>t!=current).ToArray();
   }
   return left.Length==0?null:left[rng.Next(left.Length)];
  }
  int index=current==null?-1:tracks.IndexOf(current);
  for(int i=0;i<tracks.Count;i++){
   index+=step;
   if(index>=tracks.Count||index<0){
    if(!repeat&&step>0)return null;
    index=step>0?0:tracks.Count-1;
   }
   if(tracks[index].Included)return tracks[index];
  }
  return null;
 }
}
