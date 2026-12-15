
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace DogSC.Replica {
 public sealed class SavedScenePreset {
  public string Id=Guid.NewGuid().ToString("N"),Name;
  public Appearance Canvas;
  public CanvasCrop SourceCrop;
  public VideoClip Camera;
  public CursorSettings Cursor;
  public ImportedSpring ScreenMotion;
  public ImportedCursorMotion CursorMotion;

  static T Duplicate<T>(T value) where T:class {
   if(value==null)return null;
   var json=EditDocument.Serializer();return json.Deserialize<T>(json.Serialize(value));
  }
  internal static bool Supports(EditDocument doc,Cut cut){
   return cut!=null&&(!cut.Black||cut.StillImagePath!=null||doc.MotionClips.Any(m=>m.MainId==cut.Id));
  }
  internal static SavedScenePreset Capture(EditDocument doc,Cut cut,string name,VideoClip fallbackCamera=null,bool includeCrop=false){
   var currentCamera=ProjectVideo.CameraForCut(doc,cut)??fallbackCamera;
   var canvas=(cut==null?null:cut.MacSegmentCanvasStyle)??doc.Style;
   var preset=new SavedScenePreset{Name=name.Trim(),Canvas=canvas.Copy(),
    Camera=currentCamera==null?null:new VideoClip{IsCamera=true}.WithMacAppearance(currentCamera),
    Cursor=Duplicate((cut==null?null:cut.MacSegmentCursorStyle)??doc.Cursor),
    ScreenMotion=Duplicate((cut==null?null:cut.MacSegmentSpring)??doc.MacDefaultSpring),
    CursorMotion=Duplicate((cut==null?null:cut.MacSegmentCursorMotion)??doc.MacDefaultCursorMotion)};
   preset.Canvas.Crop=new CanvasCrop();
   if(includeCrop&&cut!=null&&!cut.Black){
    var crop=doc.ScopedCrop(cut)??doc.Style.Crop;
    if(crop!=null)preset.SourceCrop=crop.Copy();
   }
   return preset;
  }

  internal void ApplyToNewRecording(EditDocument doc){
   if(Canvas.Background=="image"&&!File.Exists(Canvas.ImagePath)||Canvas.Background=="video"&&!File.Exists(Canvas.VideoBackgroundPath))
    throw new FileNotFoundException("The default scene background is no longer available.");
   var original=doc.Style;var style=Canvas.Copy();
   style.Crop=(SourceCrop??original.Crop).Copy();style.Volume=original.Volume;style.SystemVolume=original.SystemVolume;
   style.IsSystemMuted=original.IsSystemMuted;style.IsMicrophoneMuted=original.IsMicrophoneMuted;
   doc.Style=style;
   if(Cursor!=null)doc.Cursor=Duplicate(Cursor);
   if(ScreenMotion!=null)doc.MacDefaultSpring=Duplicate(ScreenMotion);
   if(CursorMotion!=null)doc.MacDefaultCursorMotion=Duplicate(CursorMotion);
   int index=doc.VideoClips.FindIndex(c=>c.IsCamera&&c.FollowsRecording);
   if(index>=0&&Camera!=null){
    var raw=doc.VideoClips[index];var styled=raw.WithMacAppearance(Camera);
    // Camera look was chosen explicitly when preparing this recording.
    styled.BeautySmoothing=raw.BeautySmoothing;styled.BeautyWhitening=raw.BeautyWhitening;
    doc.VideoClips[index]=styled;
   }
  }

  internal void Apply(EditDocument doc,IEnumerable<string> ids){
   var selected=new HashSet<string>(ids,StringComparer.Ordinal);
   if(selected.Count==0)return;
   var targets=doc.Cuts.Where(c=>selected.Contains(c.Id)&&Supports(doc,c)).ToArray();
   if(targets.Length!=selected.Count)throw new ArgumentException("Select valid media clips for the scene preset.");
   if(SourceCrop!=null&&!SourceCrop.Valid)throw new ArgumentException("Invalid scene-preset crop.");
   if(Canvas.Background=="image"&&!File.Exists(Canvas.ImagePath)||Canvas.Background=="video"&&!File.Exists(Canvas.VideoBackgroundPath))
    throw new FileNotFoundException("The preset background is no longer available.");
   foreach(var cut in targets){
    var canvas=Canvas.Copy();canvas.Ratio=doc.Style.Ratio;canvas.RatioWidth=doc.Style.RatioWidth;canvas.RatioHeight=doc.Style.RatioHeight;
    canvas.Crop=new CanvasCrop();
    cut.MacSegmentCanvasStyle=canvas;cut.MacSegmentCameraStyle=Duplicate(Camera);cut.MacSegmentCursorStyle=Duplicate(Cursor);
    cut.MacSegmentSpring=Duplicate(ScreenMotion);cut.MacSegmentCursorMotion=Duplicate(CursorMotion);
    cut.MacScenePresetId=Id;cut.MacScenePresetName=Name;
    if(cut.StillImagePath!=null)cut.StillFramed=true;
    var motion=doc.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);if(motion!=null)motion.Framed=true;
    if(SourceCrop!=null&&!cut.Black){
     if(cut.Crop!=null){Studio.EnsureCropDimensions(doc,cut);cut.Crop=SourceCrop.Copy();}
     else Studio.SetRecordingCrop(doc,cut,SourceCrop.Copy());
    }
   }
  }
 }

 internal static class ScenePresetStore {
  internal static string Preference {
   get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","scene-presets.json");}
  }
  internal static List<SavedScenePreset> Read(string path){
   if(!File.Exists(path))return new List<SavedScenePreset>();
   var items=EditDocument.Serializer().Deserialize<List<SavedScenePreset>>(File.ReadAllText(path));
   if(items==null||items.Any(p=>p==null||p.Canvas==null||String.IsNullOrWhiteSpace(p.Name)||String.IsNullOrWhiteSpace(p.Id)))
    throw new InvalidDataException("Invalid saved scene presets.");
   return items;
  }
  internal static void Write(string path,List<SavedScenePreset> items){
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(temporary,EditDocument.Serializer().Serialize(items));
    if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
   }finally{if(File.Exists(temporary))File.Delete(temporary);}
  }
  internal static string DefaultId(string path){
   string file=path+".default";
   return File.Exists(file)?File.ReadAllText(file).Trim():null;
  }
  internal static void SetDefault(string path,string id){
   Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path+".default",id??"");
  }
  internal static EditDocument ApplyDefault(string path,EditDocument original){
   if(!File.Exists(path+".default"))return original;
   try{
    string id=DefaultId(path);
    if(String.IsNullOrEmpty(id))return original;
    var preset=Read(path).FirstOrDefault(entry=>entry.Id==id);
    if(preset==null)return original;
    var draft=EditDocument.Deserialize(original.Serialize());
    preset.ApplyToNewRecording(draft);draft.Validate();return draft;
   }catch(OutOfMemoryException){throw;}catch(Exception){return original;}
  }

  internal static void Replace(string path,SavedScenePreset replacement){
   var items=Read(path);int index=items.FindIndex(p=>p.Id==replacement.Id);
   if(index<0)throw new ArgumentException("The scene preset has already been removed.");
   items[index]=replacement;Write(path,items);
  }
  internal static void RetainBackground(SavedScenePreset preset,string path){
   bool video=preset.Canvas.Background=="video";
   if(!video&&preset.Canvas.Background!="image")return;
   string source=video?preset.Canvas.VideoBackgroundPath:preset.Canvas.ImagePath;
   if(String.IsNullOrWhiteSpace(source)||!File.Exists(source))throw new FileNotFoundException("The scene background is unavailable.");
   string folder=Path.Combine(Path.GetDirectoryName(path),"scene-preset-backgrounds");
   Directory.CreateDirectory(folder);
   string copy=Path.Combine(folder,Guid.NewGuid().ToString("N")+Path.GetExtension(source));
   File.Copy(source,copy);
   if(video)preset.Canvas.VideoBackgroundPath=copy;else preset.Canvas.ImagePath=copy;
  }
 }

 public partial class Studio {
  bool EditableScenePresetCut(Cut cut){return SavedScenePreset.Supports(Doc,cut);}
  Cut ScenePresetCut(){
   if(selectedCut>=0&&selectedCut<Doc.Cuts.Count&&EditableScenePresetCut(Doc.Cuts[selectedCut]))return Doc.Cuts[selectedCut];
   var current=Doc.CutAt(position);return EditableScenePresetCut(current)?current:Doc.Cuts.FirstOrDefault(EditableScenePresetCut);
  }
  static HashSet<string> InitialScenePresetTargets(IEnumerable<Cut> eligible,IEnumerable<string> selected,string fallback){
   var allowed=new HashSet<string>(eligible.Select(c=>c.Id),StringComparer.Ordinal);
   var chosen=new HashSet<string>(selected.Where(allowed.Contains),StringComparer.Ordinal);
   if(chosen.Count==0&&fallback!=null&&allowed.Contains(fallback))chosen.Add(fallback);
   return chosen;
  }
  void RequestScenePreset(SavedScenePreset preset){
   Pause();
   var all=Doc.Cuts.Where(EditableScenePresetCut).ToArray();
   if(all.Length==0){Status("没有可应用预设的录制片段。");return;}
   var current=ScenePresetCut();
   var initial=InitialScenePresetTargets(all,CurrentPrimarySelection(),current==null?null:current.Id);
   string[] ids;
   if(all.Length==1)ids=new[]{all[0].Id};
   else{
    var range=new Window{Owner=Window,Title=AgentUi("Apply Scene Preset","应用场景预设"),Width=410,
     SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
     WindowStartupLocation=WindowStartupLocation.CenterOwner,FontFamily=Window.FontFamily,Resources=Window.Resources};
    var content=new StackPanel{Margin=new Thickness(18)};range.Content=content;
    content.Children.Add(UI.Text(AgentUi("Apply to selected clips: ","应用到所选片段：")+preset.Name,13));
    var checks=new StackPanel();var toggle=new CheckBox{Content=AgentUi("All compatible clips","所有可应用片段"),Margin=new Thickness(0,9,0,7)};
    content.Children.Add(toggle);
    content.Children.Add(new ScrollViewer{Content=checks,MaxHeight=260,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
    double at=0;int index=0;foreach(var cut in Doc.Cuts){
     if(EditableScenePresetCut(cut))
      checks.Children.Add(new CheckBox{Content=(index+1).ToString()+"   "+UI.Time(at)+" - "+UI.Time(at+cut.Length),
       Tag=cut.Id,IsChecked=initial.Contains(cut.Id),Margin=new Thickness(0,3,0,3)});
     at+=cut.Length;index++;
    }
    toggle.Click+=(s,e)=>{bool checkAll=toggle.IsChecked==true;foreach(var entry in checks.Children.OfType<CheckBox>())entry.IsChecked=checkAll;};
    var apply=UI.Button(EditorLanguage.T("应用"),()=>range.DialogResult=true);apply.IsDefault=true;content.Children.Add(apply);
    Action enable=()=>{int count=checks.Children.OfType<CheckBox>().Count(box=>box.IsChecked==true);apply.IsEnabled=count>0;toggle.IsChecked=count==all.Length;};
    foreach(var box in checks.Children.OfType<CheckBox>()){box.Checked+=(s,e)=>enable();box.Unchecked+=(s,e)=>enable();}
    enable();if(range.ShowDialog()!=true)return;
    ids=checks.Children.OfType<CheckBox>().Where(box=>box.IsChecked==true).Select(box=>(string)box.Tag).ToArray();
   }
   CommitParity(new Dictionary<string,object>(),d=>preset.Apply(d,ids));
   Status("已应用场景："+preset.Name);
  }

  void FillScenePresetMenu(MenuItem folder){
   folder.Items.Clear();
   try{
    string path=ScenePresetStore.Preference;
    var items=ScenePresetStore.Read(path);
    Action<string,Action> add=(text,run)=>{
     var item=new MenuItem{Header=text};item.Click+=(s,e)=>{try{run();}catch(Exception problem){Error(problem);}};
     folder.Items.Add(item);
    };
    var defaultId=ScenePresetStore.DefaultId(path);
    foreach(var entry in items){
     var item=entry;add((item.Id==defaultId?"★ ":"")+item.Name,()=>RequestScenePreset(item));
    }
    if(items.Count>0)folder.Items.Add(new Separator());
    add("保存当前场景",()=>{
     Pause();var cut=ScenePresetCut();if(cut==null)return;
     var actions=new List<DialogAction>{new DialogAction("cancel","取消"),new DialogAction("save","保存样式",true,true)};
     if(!cut.Black)actions.Add(new DialogAction("saveCrop","连裁切一起保存",false,true));
     var dialog=new AppDialogWindow(Window,"场景预设名称",
      "连裁切一起保存时，下次应用会更改对应录制或片段的裁切。",
      actions.ToArray(),input:"");
     dialog.ShowDialog();if(dialog.Result!="save"&&dialog.Result!="saveCrop")return;
     var saved=SavedScenePreset.Capture(Doc,cut,dialog.Input.Text,SettingsCamera(Doc),dialog.Result=="saveCrop");
     var existing=ScenePresetStore.Read(path);
     if(existing.Any(v=>v.Name==saved.Name))throw new ArgumentException("已有同名预设，请换一个名称。");
     ScenePresetStore.RetainBackground(saved,path);existing.Add(saved);ScenePresetStore.Write(path,existing);
     Status("场景预设已保存。");
    });
    foreach(var entry in items){
     var item=entry;
     add("用当前场景更新 "+item.Name,()=>{
      var cut=ScenePresetCut();if(cut==null)return;Pause();
      var card=new AppDialogWindow(Window,"更新场景预设","保留原名称和默认设置，用当前片段的场景替换样式。",
       new[]{new DialogAction("cancel","取消"),new DialogAction("update","更新",true)},item.Name);
      card.ShowDialog();if(card.Result!="update")return;
      var updated=SavedScenePreset.Capture(Doc,cut,item.Name,SettingsCamera(Doc),item.SourceCrop!=null);updated.Id=item.Id;
      if(cut.Black&&item.SourceCrop!=null)updated.SourceCrop=item.SourceCrop.Copy();
      ScenePresetStore.RetainBackground(updated,path);ScenePresetStore.Replace(path,updated);
     });
     add((item.Id==defaultId?"取消常用 ":"设为新录制默认 ")+item.Name,()=>{
      ScenePresetStore.SetDefault(path,item.Id==defaultId?null:item.Id);
     });
     add("删除 "+item.Name,()=>{
      var saved=ScenePresetStore.Read(path);saved.RemoveAll(v=>v.Id==item.Id);ScenePresetStore.Write(path,saved);
      if(ScenePresetStore.DefaultId(path)==item.Id)ScenePresetStore.SetDefault(path,null);
     });
    }
   }catch(Exception problem){Error(problem);}
  }
 }
}
