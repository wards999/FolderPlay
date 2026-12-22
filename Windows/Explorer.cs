using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

static class Explorer{
 public static async Task<(string[] Ips,string Info)> Find(){
 var result=new TaskCompletionSource<(string[],string)>(TaskCreationOptions.RunContinuationsAsynchronously);
 var thread=new Thread(()=>{
 var ips=new HashSet<string>();var lines=new List<string>();
 try{
 dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application",true));
 dynamic folder=shell.NameSpace(18);
 foreach(dynamic item in folder.Items()){
 try{
 string Read(string field){
 try{object v=item.ExtendedProperty(field);return v is Array a?string.Join(" ",System.Linq.Enumerable.Cast<object>(a)):v?.ToString()??"";}catch{return "";}
 }
 string name=item.Name;
 string identity=name+" "+Read("System.Devices.Manufacturer")+" "+Read("System.Devices.ModelName")+" "+Read("System.Devices.DiscoveryMethod")+" "+Read("System.ParsingPath");
 if(!identity.Contains("Sonos",StringComparison.OrdinalIgnoreCase)&&!identity.Contains("RINCON_",StringComparison.OrdinalIgnoreCase))continue;
 string values=Read("System.Devices.IpAddress")+" "+Read("System.Devices.PresentationUrl");
 var addresses=new List<string>();
 foreach(var value in values.Split(new[]{' ',',',';'},StringSplitOptions.RemoveEmptyEntries)){
 string host=Uri.TryCreate(value,UriKind.Absolute,out var url)?url.Host:value;
 if(IPAddress.TryParse(host,out var ip)&&ip.AddressFamily==AddressFamily.InterNetwork&&!IPAddress.IsLoopback(ip)){ips.Add(ip.ToString());addresses.Add(ip.ToString());}
 }
 lines.Add("Explorer • "+name+" — "+(addresses.Count==0?"no IPv4 address supplied":addresses[0]));
 }catch(Exception ex){lines.Add("Explorer item — "+ex.Message);}
 }
 if(lines.Count==0)lines.Add("Explorer supplied no identifiable Sonos entries.");
 }catch(Exception ex){lines.Add("Explorer — "+ex.Message);}
 result.TrySetResult((new List<string>(ips).ToArray(),string.Join(Environment.NewLine,lines)));
 }){IsBackground=true};
 thread.SetApartmentState(ApartmentState.STA);thread.Start();
 if(await Task.WhenAny(result.Task,Task.Delay(6000))==result.Task)return await result.Task;
 return(Array.Empty<string>(),"Explorer lookup timed out.");
 }
}
