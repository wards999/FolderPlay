using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Collections.Generic;

public record SpeakerPreference(string Model=null,string Colour="Black");
public record SpeakerFile(int Version, Dictionary<string,SpeakerPreference> Speakers);
public sealed class SpeakerStore(string directory){
 public static readonly string[] Models={"Automatic","PLAY:1","PLAY:3","PLAY:5","One","One SL","Five","Era 100","Era 300","Move","Roam","Arc","Beam","Sub","Sub Mini","Amp","Port","SYMFONISK"};
 public static readonly string[] Colours={"Black","White"};
 string PathName=>Path.Combine(directory,"speakers.json");
 Dictionary<string,SpeakerPreference> cache;
 public static Dictionary<string,SpeakerPreference> Parse(string text){
 if(text.Length>1048576)throw new InvalidDataException("Speaker file is too large.");
 var file=JsonSerializer.Deserialize<SpeakerFile>(text);
 if(file?.Version!=1||file.Speakers==null||file.Speakers.Count>512)throw new InvalidDataException("Choose a FolderPlay speaker settings file.");
 var result=new Dictionary<string,SpeakerPreference>(StringComparer.OrdinalIgnoreCase);
 foreach(var (id,p) in file.Speakers){
 if(string.IsNullOrWhiteSpace(id)||id.Length>200||id.Any(char.IsControl)||p==null||!Colours.Contains(p.Colour)||(p.Model!=null&&Array.IndexOf(Models,p.Model)<1)||!result.TryAdd(id,p))throw new InvalidDataException("Invalid device ID, model or colour. No changes made.");
 }
 return result;
 }
 Dictionary<string,SpeakerPreference> Read(){
 if(cache!=null)return cache;
 if(File.Exists(PathName))return cache=Parse(File.ReadAllText(PathName));
 var old=Path.Combine(directory,"speaker-models.json");
 var entries=new Dictionary<string,SpeakerPreference>(StringComparer.OrdinalIgnoreCase);
 if(File.Exists(old)){
 var legacy=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(old));
 foreach(var (id,model) in legacy)entries[id]=new(model);
 Commit(entries);
 }
 return cache=entries;
 }
 static string Encode(Dictionary<string,SpeakerPreference> data)=>JsonSerializer.Serialize(new SpeakerFile(1,data),new JsonSerializerOptions{WriteIndented=true});
 public string Export()=>Encode(Read());
 public SpeakerPreference Get(string id)=>Read().TryGetValue(id,out var p)?p:new();
 public void Save(string id,SpeakerPreference choice)=>Import(Encode(new(){{id,choice}}));
 public void Import(string json){
 var incoming=Parse(json);
 var copy=new Dictionary<string,SpeakerPreference>(Read(),StringComparer.OrdinalIgnoreCase);
 foreach(var (id,choice) in incoming)copy[id]=choice;
 Commit(copy);
 }
 void Commit(Dictionary<string,SpeakerPreference> data){
 string json=Encode(data);
 var verified=Parse(json);
 Directory.CreateDirectory(directory);
 string temp=PathName+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{File.WriteAllText(temp,json);File.Move(temp,PathName,true);cache=verified;}
 finally{if(File.Exists(temp))File.Delete(temp);}
 }
}
