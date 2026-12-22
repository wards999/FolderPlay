using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Linq;
using System.Xml.Linq;
static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
var folder=Directory.CreateTempSubdirectory().FullName;
Directory.CreateDirectory(folder+"/nested");
foreach(var name in new[]{"10.mp3","2.MP3","nested/test.flac","skip.txt"})File.WriteAllText(folder+"/"+name,"0123456789");
Check(Engine.Files(folder,false).Count()==2&&Engine.Files(folder,false).First().EndsWith("2.MP3")&&Engine.Files(folder,true).Count()==3,"folder scope, numeric order and filtering");
using var mock=new HttpListener();mock.Prefixes.Add("http://127.0.0.1:1400/");mock.Start();
var task=Task.Run(async()=>{
foreach(var action in new[]{"GetZoneGroupState","SetAVTransportURI","Play","Pause","Stop","SetAVTransportURI","BecomeCoordinatorOfStandaloneGroup","DelegateGroupCoordinationTo"}){
var x=await mock.GetContextAsync();
var doc=XDocument.Parse(await new StreamReader(x.Request.InputStream).ReadToEndAsync());
Check(x.Request.Headers["SOAPACTION"].Contains("#"+action)&&doc.Descendants().Any(a=>a.Name.LocalName==action),action);
if(action=="DelegateGroupCoordinationTo")Check(Engine.Get(doc,"NewCoordinator")=="B"&&Engine.Get(doc,"RejoinGroup")=="0","handover excludes old coordinator");
var result=new XElement("Body",new XElement("ZoneGroupState","<ZoneGroups><ZoneGroup Coordinator='A'><ZoneGroupMember UUID='A' ZoneName='Kitchen' Location='http://127.0.0.1:1400/x'/><ZoneGroupMember UUID='B' ZoneName='Study' Location='http://127.0.0.2:1400/x'/></ZoneGroup></ZoneGroups>"));
var bytes=System.Text.Encoding.UTF8.GetBytes(result.ToString());x.Response.Close(bytes,false);
}});
var g=(await Engine.Discover("127.0.0.1")).Single();
Check(g.ToString()=="Kitchen + Study","group topology");
var e=new Engine();var path=folder+"/10.mp3";var url=await e.Serve(path,g);
await Engine.Set(g.Lead.IP,url);
foreach(var a in new[]{"Play","Pause","Stop"})await Engine.Call(g.Lead.IP,a,a=="Play"?"<Speed>1</Speed>":"");
var member=new Room("Study","B","127.0.0.1");
var group=new Group(g.Lead,new[]{g.Lead,member});
await Engine.ChangeRoom(group,member,true);
await Engine.ChangeRoom(group,member,false);
await Engine.ChangeRoom(group,g.Lead,false);
await task;
using var http=new HttpClient(new HttpClientHandler{UseProxy=false});
Check(await http.GetStringAsync(url)=="0123456789","audio GET");
var req=new HttpRequestMessage(HttpMethod.Get,url);req.Headers.Range=new(2,5);
var res=await http.SendAsync(req);Check((int)res.StatusCode==206&&await res.Content.ReadAsStringAsync()=="2345","byte range");
Check((await http.SendAsync(new(HttpMethod.Head,url))).Content.Headers.ContentLength==10,"HEAD");
Check((int)(await http.GetAsync(url+"x")).StatusCode==404,"unknown URL");
e.Allow(new[]{new Room("Other","C","127.0.0.2")});
Check((int)(await http.GetAsync(url)).StatusCode==404,"removed room loses access");
e.Allow(group.Members);
Check(await http.GetStringAsync(url)=="0123456789","room rejoins same stream");
e.Clear();Check((int)(await http.GetAsync(url)).StatusCode==404,"revoked URL");
var other=new Room("Other","C","127.0.0.2");var denied=await e.Serve(path,new(other,new[]{other}));
Check((int)(await http.GetAsync(denied)).StatusCode==404,"unselected client");
Directory.Delete(folder,true);
Check(Engine.Parse("<ZoneGroupState xmlns='test'><ZoneGroups><ZoneGroup Coordinator='A'><ZoneGroupMember UUID='B' Location='bad'/><ZoneGroupMember UUID='A' ZoneName='Kitchen' Location='http://127.0.0.1:1400/x'/></ZoneGroup></ZoneGroups></ZoneGroupState>").Single().ToString()=="Kitchen","namespaced topology with invalid member");
try{await Engine.Discover("bad");throw new Exception("accepted invalid input");}catch(Exception ex){Check(ex.Message.Contains("IPv4"),"invalid address feedback");}
