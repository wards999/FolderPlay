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

record Room(string Name,string Id,string IP);
record Group(Room Lead,Room[] Members){
 public override string ToString()=>string.Join(" + ",Members.Select(m=>m.Name));
}
class Engine{
 public static readonly Dictionary<string,string> Types=new(StringComparer.OrdinalIgnoreCase){
 {".mp3","audio/mpeg"},{".flac","audio/flac"},{".m4a","audio/mp4"},{".aac","audio/aac"},{".wav","audio/wav"},{".ogg","audio/ogg"},{".aiff","audio/aiff"},{".aif","audio/aiff"},{".wma","audio/x-ms-wma"}};
 public static IEnumerable<string> Files(string dir,bool deep)=>Directory.EnumerateFiles(dir,"*",new EnumerationOptions{RecurseSubdirectories=deep,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System}).Where(p=>Types.ContainsKey(Path.GetExtension(p))).OrderBy(p=>System.Text.RegularExpressions.Regex.Replace(p,@"\d+",m=>m.Value.PadLeft(15,'0')),StringComparer.OrdinalIgnoreCase);
 static HttpClient http=new(new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(5)};
 public static string Get(XContainer x,string key)=>x.Descendants().FirstOrDefault(e=>e.Name.LocalName==key)?.Value??"";
 public static async Task<XDocument> Call(string ip,string action,string args="",string svc="AVTransport"){
 string ns="urn:schemas-upnp-org:service:"+svc+":1";
 string instance=svc=="ZoneGroupTopology"?"":"<InstanceID>0</InstanceID>";
 var content=new StringContent($"<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\"><s:Body><u:{action} xmlns:u=\"{ns}\">{instance}{args}</u:{action}></s:Body></s:Envelope>",Encoding.UTF8,"text/xml");
 using var req=new HttpRequestMessage(HttpMethod.Post,$"http://{ip}:1400/"+(svc=="ZoneGroupTopology"?"ZoneGroupTopology": "MediaRenderer/"+svc)+"/Control"){Content=content};
 req.Headers.TryAddWithoutValidation("SOAPACTION",$"\"{ns}#{action}\"");
 using var res=await http.SendAsync(req);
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
 var room=new Room((string)e.Attribute("ZoneName")??addr.ToString(),id,addr.ToString());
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
 public static async Task<Group[]> Discover(string ip){
 Report="";string[] ips;
 if(ip!=""){
 if(!IPAddress.TryParse(ip,out var addr)||addr.AddressFamily!=AddressFamily.InterNetwork||ip.Split('.').Length!=4)throw new Exception("Enter just the speaker IPv4 address, e.g. 192.168.1.42.");
 ips=new[]{addr.ToString()};
 }else{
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
 if(ips.Length==0)throw new Exception($"No Sonos address from {locals.Length} adapter(s) or Windows. Click Details. Enter the Associated Product IP and click Find rooms.");
 }
 string failure="";
 foreach(var a in ips.Take(4)){
 try{
 var response=await Call(a,"GetZoneGroupState","","ZoneGroupTopology");
 var xml=Get(response,"ZoneGroupState");
 if(string.IsNullOrWhiteSpace(xml))throw new Exception("Missing ZoneGroupState in Sonos reply.");
 var groups=Parse(xml);
 if(groups.Length==0)throw new Exception("Sonos returned no visible room coordinators.");
 Report+="\n"+a+" — "+groups.Length+" destinations";return groups;
 }catch(Exception ex){
 failure=a+" — "+(ex is OperationCanceledException?"Timed out contacting Sonos on TCP 1400. Check IP and network.":ex.GetBaseException().Message);
 Report+="\n"+failure;
 }}
 throw new Exception((ip==""?"Sonos replied to discovery. ":"")+failure);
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
 public static Task Set(string ip,string uri)=>Call(ip,"SetAVTransportURI","<CurrentURI>"+WebUtility.HtmlEncode(uri)+"</CurrentURI><CurrentURIMetaData/>");
}
