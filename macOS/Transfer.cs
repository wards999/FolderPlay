using System;
using System.IO;
#if WINDOWS
using System.Windows;
#else
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
namespace FP;
#endif
public partial class Player{
 SpeakerStore speakerStore;
 SpeakerStore Store=>speakerStore??=OpenStore();
 SpeakerStore OpenStore(){
 var dir=Path.GetDirectoryName(config);
 if(OperatingSystem.IsMacOS()){
 var dest=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Library","Application Support","FolderPlay");
 var legacy=Path.Combine(dir,"speaker-models.json");
 if(!File.Exists(Path.Combine(dest,"speakers.json"))&&File.Exists(legacy)&&dir!=dest){Directory.CreateDirectory(dest);File.Copy(legacy,Path.Combine(dest,"speaker-models.json"),true);}
 dir=dest;
 }
 return new SpeakerStore(dir);
 }
 async void ExportSettings(object sender,RoutedEventArgs args){
 try{
 string data=Store.Export();
 const string name="FolderPlay-speakers.json";
#if WINDOWS
 var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Speaker settings|*.json",FileName=name,DefaultExt=".json"};
 if(dialog.ShowDialog(this)!=true)return;
 string path=dialog.FileName;
#else
 var file=await StorageProvider.SaveFilePickerAsync(new(){Title="Export speaker settings",SuggestedFileName=name,DefaultExtension="json"});
 if(file==null)return;
 string path=file.TryGetLocalPath()??throw new IOException("Choose a local file.");
#endif
 await File.WriteAllTextAsync(path,data);
 Status.Text="Exported "+SpeakerStore.Parse(data).Count+" saved speaker preferences.";
 }catch(Exception ex){Status.Text="Export failed. "+ex.Message;}
 }
 async void ImportSettings(object sender,RoutedEventArgs args){
 try{
#if WINDOWS
 var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Speaker settings|*.json"};
 if(dialog.ShowDialog(this)!=true)return;
 string path=dialog.FileName;
#else
 var files=await StorageProvider.OpenFilePickerAsync(new(){Title="Import speaker settings",AllowMultiple=false});
 if(files.Count==0)return;
 string path=files[0].TryGetLocalPath()??throw new IOException("Choose a local file.");
#endif
 if(new FileInfo(path).Length>1048576)throw new IOException("File too large.");
 var data=await File.ReadAllTextAsync(path);
 int count=SpeakerStore.Parse(data).Count;
 if(count==0){Status.Text="This file contains no saved speakers.";return;}
 string message="Import settings for "+count+" speaker(s)? Matching IDs will use the imported model and colour. Other speakers will keep their settings.";
#if WINDOWS
 if(MessageBox.Show(this,message,"FolderPlay",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
#else
 if(!await Ask(message,"FolderPlay",true))return;
#endif
 Store.Import(data);Draw(known,chosen);
 Status.Text="Imported settings for "+count+" speaker(s).";
 }catch(Exception ex){Status.Text="Import failed. "+ex.Message;}
 }
}
