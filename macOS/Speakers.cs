using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using static Engine;
#if WINDOWS
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
#else
using Avalonia;
using FrameworkElement=Avalonia.Controls.Control;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Layout;
namespace FP;
#endif
public partial class Player{
 readonly Dictionary<string,Device> devices=new();
 readonly Dictionary<string,TextBlock> lamps=new();
 readonly List<Action> refreshLevels=new();
 int drawId;
 void ShowActivity(){
 foreach(var pair in lamps){
 bool active=target!=null&&Has(target,pair.Key)&&state=="PLAYING";
 pair.Value.Text=active?"●":"";
 }
 }
 static void Hint(FrameworkElement item,string text){
#if WINDOWS
 item.ToolTip=text;
#else
 ToolTip.SetTip(item,text);
#endif
 }
 static void Quality(Image image){
#if WINDOWS
 image.SnapsToDevicePixels=true;image.UseLayoutRounding=true;
 RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
#else
 Avalonia.Media.RenderOptions.SetBitmapInterpolationMode(image,Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
#endif
 }
 static void Picture(Image image,int index){
 Quality(image);
 using var stream=typeof(Player).Assembly.GetManifestResourceStream($"Speaker{index}.png");
 if(stream==null)return;
#if WINDOWS
 var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=stream;b.EndInit();b.Freeze();image.Source=b;
#else
 image.Source=new Bitmap(stream);
#endif
 }
 void SpeakerRow(Room room,CheckBox box){
 int generation=drawId;
 var panel=new StackPanel{Margin=new Thickness(8,5,8,5)};
 var line=new DockPanel();
 box.Content=null;box.Margin=new Thickness(0);box.Padding=new Thickness(0);box.VerticalAlignment=VerticalAlignment.Center;
 box.Width=24;
 var picture=new Image{Width=58,Height=62,Margin=new Thickness(0,0,6,0)};
 var lamp=new TextBlock{FontSize=15,Foreground=new SolidColorBrush(Color.FromRgb(15,158,103)),VerticalAlignment=VerticalAlignment.Center};
 lamps[room.Id]=lamp;Hint(lamp,"Playing via FolderPlay");
 var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
 var name=new TextBlock{Text=room.Name,FontWeight=Avalonia.Media.FontWeight.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
 var model=new TextBlock{Text="Looking up speaker…",FontSize=12,Foreground=new SolidColorBrush(Color.FromRgb(72,95,112)),TextTrimming=TextTrimming.CharacterEllipsis};
 labels.Children.Add(name);labels.Children.Add(model);
#if WINDOWS
 System.Windows.Automation.AutomationProperties.SetName(box,room.Name);
 labels.MouseLeftButtonUp+=(_,_)=>Toggle();
 picture.MouseLeftButtonUp+=(_,_)=>Toggle();
#else
 Avalonia.Automation.AutomationProperties.SetName(box,room.Name);
 labels.Tapped+=(_,_)=>Toggle();
 picture.Tapped+=(_,_)=>Toggle();
#endif
 void Toggle(){if(!busy){box.IsChecked=box.IsChecked!=true;TickRoom(box,null);}}
 DockPanel.SetDock(lamp,Dock.Right);
 var edit=new Button{Content="Edit",FontSize=11,Padding=new Thickness(5,3,5,3),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,0,0)};
 Hint(edit,"Choose the model and colour for "+room.Name);
 DockPanel.SetDock(edit,Dock.Right);line.Children.Add(edit);
 line.Children.Add(box);line.Children.Add(picture);line.Children.Add(lamp);line.Children.Add(labels);
 panel.Children.Add(line);
 var bottom=new DockPanel{Margin=new Thickness(24,0,0,0)};
 var number=new TextBlock{Text="–",Width=30,TextAlignment=TextAlignment.Right,VerticalAlignment=VerticalAlignment.Center,FontSize=12};
 DockPanel.SetDock(number,Dock.Right);bottom.Children.Add(number);
 var range=new Slider{Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true,IsEnabled=false,Height=30,VerticalAlignment=VerticalAlignment.Center};
#if WINDOWS
 range.IsMoveToPointEnabled=true;
 System.Windows.Automation.AutomationProperties.SetName(range,room.Name+" volume");
#else
 Avalonia.Automation.AutomationProperties.SetName(range,room.Name+" volume");
#endif
 Hint(range,"Volume for "+room.Name);
 bottom.Children.Add(range);panel.Children.Add(bottom);
 var tile=new Border{Child=panel,Background=Brushes.White,CornerRadius=new CornerRadius(7),Margin=new Thickness(2,2,2,3)};
 Rooms.Children.Add(tile);
 int revision=0,last=0;
 bool syncing=false,changing=false;
 void Update(int value){
 syncing=true;last=value;range.Value=value;number.Text=value.ToString();range.IsEnabled=true;syncing=false;
 }
 async void Read(){
 if(changing)return;int version=revision;
 try{int v=await ReadVolume(room,false);if(generation==drawId&&revision==version)Update(v);}
 catch{if(generation==drawId&&revision==version){range.IsEnabled=false;number.Text="–";Hint(range,"Volume unavailable. Try Find rooms again.");}}
 }
 refreshLevels.Add(Read);
 range.ValueChanged+=async (_,_)=>{
 if(syncing)return;
 int version=++revision;changing=true;
 int value=(int)Math.Round(range.Value);number.Text=value.ToString();
 await Task.Delay(350);
 if(version!=revision||generation!=drawId)return;
 range.IsEnabled=false;
 try{
 if(value>50&&value>last){
#if WINDOWS
 bool yes=MessageBox.Show("Set "+room.Name+" volume to "+value+"?","FolderPlay",MessageBoxButton.YesNo)==MessageBoxResult.Yes;
#else
 bool yes=await Ask("Set "+room.Name+" volume to "+value+"?","FolderPlay",true);
#endif
 if(!yes||generation!=drawId){Update(last);return;}
 }
 await RoomVolume(room,value);Update(value);
 if(Has(chosen,room.Id)&&Volumes.SelectedIndex>=0){
 var selected=chosen;int i=Volumes.SelectedIndex;
 if(i==0||selected.Members[i-1].Id==room.Id){
 int actual=i==0?await ReadVolume(selected.Lead,true):value;
 if(generation==drawId&&Volumes.SelectedIndex==i)Volume.Value=actual;
 }
 }
 }catch(Exception ex){Update(last);Status.Text="Volume • "+ex.Message;}
 finally{changing=false;range.IsEnabled=true;}
 };
 Read();
 string key=room.Id+"@"+room.IP;
 Device detected=null;
 string error="",manual=null;
 string colour="Black";
 try{var choice=Store.Get(room.Id);manual=choice.Model;colour=choice.Colour;}catch(Exception ex){Status.Text=ex.Message;}
 var preview=new Image{Width=98,Height=98,HorizontalAlignment=HorizontalAlignment.Center};
 void Render(){
 if(generation!=drawId)return;
 var info=manual!=null?new Device(manual,detected?.Firmware??""):detected;
 if(info==null){model.Text="Looking up speaker…";return;}
 model.Text=(info.Icon==0?"PLAY:1":info.Model)+" · "+colour+(room.Stereo?"  ·  Stereo pair":"");
 Hint(tile,room.Name+"  •  "+model.Text+(manual==null?"":" (manual)")+"\nIP  "+room.IP+"\nFirmware  "+(info.Firmware==""?"Unavailable":info.Firmware)+error);
 try{picture.Width=info.Icon==8||info.Icon==9?80:62;Quality(preview);Picture(picture,info.Artwork(colour));preview.Source=picture.Source;}catch{picture.Width=0;}
 }
 int lookup=0;
 async void Details(){
 int n=++lookup;
 if(!devices.TryGetValue(key,out var info)){
 try{
 info=await Identify(room);
 if(n!=lookup||generation!=drawId)return;
 if(info.Model!="Unknown model")devices[key]=info;
 else error="\nNo model in speaker reply. Choose Edit to set it.";
 }catch(Exception ex){
 if(n!=lookup||generation!=drawId)return;
 info=new Device("Model unavailable","");error="\n"+ex.GetBaseException().Message+"\nChoose Edit to set the model.";
 }
 }
 detected=info;Render();
 }
 var picker=new ComboBox{ItemsSource=SpeakerStore.Models,SelectedIndex=Math.Max(0,Array.IndexOf(SpeakerStore.Models,manual)),HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,3,0,3)};
 var finish=new ComboBox{ItemsSource=SpeakerStore.Colours,SelectedItem=colour,HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new Thickness(0,3,0,3)};
 var editor=new StackPanel{Margin=new Thickness(24,5,0,5)};

 editor.Children.Add(preview);
 editor.Children.Add(new TextBlock{Text="Speaker model",FontSize=12});
 editor.Children.Add(picker);
 editor.Children.Add(new TextBlock{Text="Colour",FontSize=12});
 editor.Children.Add(finish);
 panel.Children.Insert(1,editor);
 void OpenEditor(bool open){
#if WINDOWS
 editor.Visibility=open?Visibility.Visible:Visibility.Collapsed;
#else
 editor.IsVisible=open;
#endif
 edit.Content=open?"Done":"Edit";
 }
 OpenEditor(false);
 bool reverting=false;
 finish.SelectionChanged+=(_,_)=>{
 if(reverting||generation!=drawId||finish.SelectedItem is not string value||value==colour)return;
 try{
 Store.Save(room.Id,new(manual,value));colour=value;Render();
 Status.Text=room.Name+" • "+colour+" saved";
 }catch(Exception ex){reverting=true;finish.SelectedItem=colour;reverting=false;Status.Text="Could not save colour. "+ex.Message;}
 };
 edit.Click+=(_,_)=>OpenEditor((string)edit.Content=="Edit");
 picker.SelectionChanged+=(_,_)=>{
 if(reverting||picker.SelectedIndex<0||generation!=drawId)return;
 try{
 var value=picker.SelectedIndex==0?null:(string)picker.SelectedItem;
 Store.Save(room.Id,new(value,colour));manual=value;
 if(value==null){devices.Remove(key);detected=null;error="";Details();}
 Render();
 Status.Text=room.Name+" • "+(manual??"Automatic detection");
 }catch(Exception ex){reverting=true;picker.SelectedIndex=Math.Max(0,Array.IndexOf(SpeakerStore.Models,manual));reverting=false;Status.Text="Could not save model. "+ex.Message;}
 };
 Render();
 Details();
 }
}
