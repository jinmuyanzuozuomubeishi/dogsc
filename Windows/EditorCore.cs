using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using DogSC.Windows;

namespace DogSC.Replica {
 public sealed class RecordingAsset {
  public string Id=Guid.NewGuid().ToString("N");
  public string Name, ImportIdentity, CaptureMode;
  public Cut Source;
  public VideoClip Camera;
  public Appearance ScreenAppearance;
  public List<AudioClip> SystemAudio=new List<AudioClip>();
  public RecordingMicrophone Microphone;
  public List<PointerSample> Pointer=new List<PointerSample>();
  public List<double> Markers=new List<double>();
 }
 public sealed class TransferredSceneStyle {
  public bool UsesFrameStyle, MacInsertedMedia;
  public double? InsertedVideoAspect;
  public Appearance Canvas, InsertedScreenAppearance;
  public VideoClip Camera;
  public CursorSettings Cursor;
  public ImportedSpring Spring;
  public ImportedCursorMotion Motion;
  public string PresetId,PresetName;
  internal static TransferredSceneStyle FromCut(Cut cut,bool usesFrameStyle){
   return new TransferredSceneStyle{MacInsertedMedia=cut.MacInsertedMedia,InsertedVideoAspect=cut.InsertedVideoAspect,
    Canvas=cut.MacSegmentCanvasStyle,InsertedScreenAppearance=cut.InsertedScreenAppearance,Camera=cut.MacSegmentCameraStyle,Cursor=cut.MacSegmentCursorStyle,
    Spring=cut.MacSegmentSpring,Motion=cut.MacSegmentCursorMotion,PresetId=cut.MacScenePresetId,PresetName=cut.MacScenePresetName,UsesFrameStyle=usesFrameStyle};
  }
  internal void Apply(Cut cut){
   cut.MacSegmentCanvasStyle=Canvas;cut.InsertedScreenAppearance=InsertedScreenAppearance;cut.MacInsertedMedia=MacInsertedMedia;
   cut.InsertedVideoAspect=InsertedVideoAspect;
   cut.MacSegmentCameraStyle=Camera;cut.MacSegmentCursorStyle=Cursor;
   cut.MacSegmentSpring=Spring;cut.MacSegmentCursorMotion=Motion;
   cut.MacScenePresetId=PresetId;cut.MacScenePresetName=PresetName;
  }
 }
 public class Cut {
  internal const double MaxSpeed=100;
  public string Id=Guid.NewGuid().ToString("N"); public bool Black;
  public string SourcePath, RecordingAssetId, StillImagePath, StillImageName;
  public bool StillFramed, MacInsertedMedia;
  internal bool MacFlatDefault {get{return MacInsertedMedia&&MacSegmentCanvasStyle==null;}}
  public bool? VideoUsesFrameStyle;
  public double? InsertedVideoAspect;
  public OverlayClip OverlayStickerOrigin;
  public VideoClip MacSegmentCameraStyle, OverlayVideoOrigin;
  public Appearance MacSegmentCanvasStyle, InsertedScreenAppearance;
  public CursorSettings MacSegmentCursorStyle;
  public ImportedSpring MacSegmentSpring;
  public ImportedCursorMotion MacSegmentCursorMotion;
  public string MacScenePresetId,MacScenePresetName;
  public SegmentAudioMix AudioOverride;
  public AudioClip InsertedVideoSound;
  internal bool VideoSoundUnavailable {get{return InsertedVideoSound!=null&&InsertedVideoSound.Path==null;}}
  public string DetachedPrimaryAudio;
  public List<AudioClip> ReattachedPrimaryAudio, OriginalDetachedPrimaryAudio;
  public CanvasCrop Crop;
  public int SourceWidth,SourceHeight;
  public double SourceDuration,SourceFrameRate;
  public bool SourceAudio;
  public double Start; public double End; public double Speed=1;
  // Older Windows projects inferred the switch from the decoration preset; keep that fallback only for them.
  internal bool MainVideoFramed {get{return VideoUsesFrameStyle??(MacSegmentCanvasStyle==null||MacSegmentCanvasStyle.Frame!="none");}}
  internal bool UsesCover {get{return OverlayVideoOrigin!=null&&!MainVideoFramed;}}
  internal CanvasCrop InsertedVisualCrop {get{return Crop??(MacSegmentCanvasStyle==null?null:MacSegmentCanvasStyle.Crop)??new CanvasCrop();}}
  public double SourceLimit(double duration) { return Black ? 3600 : SourcePath==null?duration:SourceDuration; }
  public double Length { get { return (End-Start)/Speed; } }
  public Cut CopyRange(double start,double end) {
   return new Cut {Start=start,End=end,Speed=Speed,Black=Black,SourcePath=SourcePath,RecordingAssetId=RecordingAssetId,
    StillImagePath=StillImagePath,StillImageName=StillImageName,StillFramed=StillFramed,MacInsertedMedia=MacInsertedMedia,VideoUsesFrameStyle=VideoUsesFrameStyle,InsertedVideoAspect=InsertedVideoAspect,OverlayStickerOrigin=OverlayStickerOrigin,MacSegmentCameraStyle=MacSegmentCameraStyle,OverlayVideoOrigin=OverlayVideoOrigin,MacSegmentCanvasStyle=MacSegmentCanvasStyle,InsertedScreenAppearance=InsertedScreenAppearance,MacSegmentCursorStyle=MacSegmentCursorStyle,MacSegmentSpring=MacSegmentSpring,MacSegmentCursorMotion=MacSegmentCursorMotion,MacScenePresetId=MacScenePresetId,MacScenePresetName=MacScenePresetName,AudioOverride=AudioOverride,InsertedVideoSound=InsertedVideoSound==null?null:InsertedVideoSound.Copy(),DetachedPrimaryAudio=DetachedPrimaryAudio,ReattachedPrimaryAudio=ReattachedPrimaryAudio,OriginalDetachedPrimaryAudio=OriginalDetachedPrimaryAudio,
    SourceDuration=SourceDuration,SourceFrameRate=SourceFrameRate,SourceAudio=SourceAudio,Crop=Crop==null?null:Crop.Copy(),SourceWidth=SourceWidth,SourceHeight=SourceHeight};
  }
 }
 public sealed class ImportedCursorMotion {
  public string Mode="smooth";
  public double Mass=2.8,Stiffness=450,Damping=66;
  internal bool Valid {get{return new[]{"smooth","medium","rapid","none"}.Contains(Mode)&&EditDocument.Finite(Mass)&&
   EditDocument.Finite(Stiffness)&&EditDocument.Finite(Damping)&&Mass>=.2&&Mass<=8&&Stiffness>=40&&Stiffness<=1200&&Damping>=4&&Damping<=220;}}
 }
 public sealed class ImportedSpring {
  public double Mass=2.4,Stiffness=210,Damping=42;
  internal bool Valid {
   get{return new[]{Mass,Stiffness,Damping}.All(v=>EditDocument.Finite(v)&&v>=.1&&v<=1000);}
  }
 }
 public class ZoomCurve {
  public double X1=.65,Y1=0,X2=.35,Y2=1;
  internal bool Valid {get{return new[]{X1,Y1,X2,Y2}.All(value=>EditDocument.Finite(value)&&value>=0&&value<=1);}}
 }
 public class Zoom { public string Id=Guid.NewGuid().ToString("N"); public double Start; public double End; public double Scale=1.6; public double X=.5; public double Y=.5; public bool Automatic,ReturnAfterEnd; public double Transition=.7; public double? EnterDuration,ExitDuration,PreferredEnterDuration,PreferredExitDuration; public double EnterProgressOffset,ExitProgressOffset; public string Easing="spring",Target="recording"; public ZoomCurve Curve; public ImportedFocusEffect FocusEffect; }
 public sealed class CanvasCrop {
  public double X,Y,Width=1,Height=1;
  internal CanvasCrop Copy(){return (CanvasCrop)MemberwiseClone();}
  internal bool Valid {get{return new[]{X,Y,Width,Height}.All(EditDocument.Finite)&&
   X>=0&&Y>=0&&Width>=.02-1e-9&&Height>=.02-1e-9&&X+Width<=1+1e-9&&Y+Height<=1+1e-9;}}
 }
 public class Appearance {
  public CanvasCrop Crop=new CanvasCrop();
  public bool ZoomScreenCard;
  public string Ratio="16:9"; public double RatioWidth=16, RatioHeight=9; public string Background="dots"; public string ImagePath="", VideoBackgroundPath=""; public double PatternScale=1, PatternOpacity=1, BackgroundBlur;
  public string ColorA="#F5F6F7"; public string ColorB="#F5F6F7";
  public double Padding=70; public double Radius=16; public double Shadow=25; public double Border=0,BorderOpacity=1; public string BorderColor="";
  public double Scale=1; public double X=.5; public double Y=.5; public string Frame="window", FrameTitle="", BrowserAddress="";
  public bool MacFrameGeometry;
  public double ScreenFrameScale=1,ScreenFrameToolbarScale=1;
  public double? ScreenFrameOuterCornerRadius,ScreenFrameContentCornerRadius;
  internal Appearance Copy(){return (Appearance)MemberwiseClone();}
  internal bool BrowserFrame {get{return Frame=="browserLight"||Frame=="browserDark";}}
  internal bool DarkFrame {get{return Frame=="dark"||Frame=="browserDark";}}
  internal static bool IsDeviceFrame(string value){
   return value=="devicePhone"||value=="devicePhonePortrait"||value=="devicePhoneLandscape"||
    value=="deviceTablet"||value=="deviceTabletPortrait"||value=="deviceTabletLandscape";
  }
  internal bool DeviceFrame {get{return IsDeviceFrame(Frame);}}
  internal bool PhoneFrame {get{return DeviceFrame&&Frame.StartsWith("devicePhone",StringComparison.Ordinal);}}
  internal string FrameFamily {get{return DeviceFrame?(PhoneFrame?"devicePhone":"deviceTablet"):Frame;}}
  internal bool DeviceLandscape(RectangleF content){
   if(Frame.EndsWith("Landscape",StringComparison.Ordinal))return true;
   if(Frame.EndsWith("Portrait",StringComparison.Ordinal))return false;
   return content.Width>=content.Height;
  }
  public bool AutoZoom=true; public bool Follow=true; public double ZoomScale=1.6, ZoomTransition=.7; public string ZoomEasing="spring";
  public double Volume=1, SystemVolume=1; public double Opening=0;
  public bool IsMicrophoneMuted, IsSystemMuted;
  internal double RecordingGain {get{return IsMicrophoneMuted?0:Volume;}}
  internal double SystemGain {get{return IsSystemMuted?0:SystemVolume;}}
 }
 public class EditDocument {
  public int ExportFrameRate;
  public string ExportResolution="1080p", ExportVideoCodec="h264", ExportQuality="high";
  internal static readonly string[][] ExportCodecs={new[]{"H.264","h264"},new[]{"HEVC","hevc"}};
  internal static readonly string[][] ExportQualities={new[]{"体积优先","compact"},new[]{"高质量","high"},new[]{"极致","maximum"}};
  internal static readonly string[] ExportResolutions={"原始素材","720p","1080p","1440p","4K"};
  internal static readonly int[] ExportFrameRates={30,60,90};
  internal int EffectiveExportFrameRate {get{return ExportFrameRate!=0?ExportFrameRate:FrameRate<45?30:FrameRate<75?60:90;}}
  internal int[] ExportDimensions(int shortEdge){
   var requested=SceneLayout.OutputSize(this,shortEdge);
   int longest=Math.Max(requested[0],requested[1]);
   if(ExportVideoCodec!="h264"||longest<=4096)return requested;
   double scale=4096.0/longest;
   return requested.Select(edge=>Math.Max(2,(int)Math.Round(edge*scale/2,MidpointRounding.AwayFromZero)*2)).ToArray();
  }
  internal int ExportShortEdge(string resolution){
   double ratio=SceneLayout.Aspect(this);
   if(resolution=="原始素材"){
    double width=Math.Min(Width*Style.Crop.Width,Height*Style.Crop.Height*ratio);
    return Math.Max(2,(int)(Math.Min(width,width/ratio)/2)*2);
   }
   int edge=resolution=="4K"?2160:int.Parse(resolution.TrimEnd('p'),CultureInfo.InvariantCulture);
   if(Style.Ratio=="2.39:1"||Style.Ratio=="1:2.39"||Style.Ratio=="自定义")
    return Math.Max(2,(int)Math.Round(edge*16.0/9*Math.Min(ratio,1/ratio)/2)*2);
   return edge;
  }
  internal int MacDroppedSourceSegments;
  internal bool RecoveredMacPreviousRevision;
  public string Format="dogsc-windows-editor"; public int Version=2; public string Name="未命名项目";
  public string CaptureMode;
  public string Source; public int Width; public int Height; public double Duration; public bool Audio;public double FrameRate=30;
  public ProjectOpening OpeningSequence;
  public ImportedSpring MacDefaultSpring;
  public ImportedCursorMotion MacDefaultCursorMotion;
  public Appearance Style=new Appearance(); public List<Cut> Cuts=new List<Cut>();public bool IndependentCursor=false;public CursorSettings Cursor=new CursorSettings();public List<OverlayClip> Overlays=new List<OverlayClip>();
  public List<PointerSample> Pointer=new List<PointerSample>(); public List<Zoom> Zooms=new List<Zoom>();
  // Imported authored automatic timing remains the source of truth, even if every clip is later removed.
  public bool PreserveAuthoredAutomaticZooms;
  public ScreenMotionState ScreenBase;public List<ScreenMotionClip> ScreenMotions=new List<ScreenMotionClip>();
  public string AssetWorkspaceId=Guid.NewGuid().ToString("N"); public List<ProjectMedia> Assets=new List<ProjectMedia>();
  public List<RecordingAsset> Recordings=new List<RecordingAsset>();
  public List<AudioClip> AudioClips=new List<AudioClip>();
  public List<VideoClip> VideoClips=new List<VideoClip>();
  public List<CameraMove> CameraMoves=new List<CameraMove>();
  public List<HtmlMotionClip> MotionClips=new List<HtmlMotionClip>();
  // Null preserves the legacy video, sticker, then motion passes.
  public List<string> MixedLayerOrder;

  internal string VisualTimelineLane(string key){
   string id=key.Substring(2),lane;
   switch(key[0]){
    case 's':lane=Overlays.First(item=>item.Id==id).TimelineLane;break;
    case 'v':lane=VideoClips.First(item=>item.Id==id).TimelineLane;break;
    default:lane=MotionClips.First(item=>item.Id==id).TimelineLane;break;
   }
   return lane??key;
  }

  internal void StackVisualDrop(string key,string lane){
   if(lane==null)return;
   var order=VisualLayerKeys().ToList();
   if(!order.Remove(key))return;
   int anchor=order.FindLastIndex(candidate=>VisualTimelineLane(candidate)==lane);
   order.Insert(anchor<0?order.Count:anchor+1,key);
   SetVisualLayerKeys(order);
  }

  internal string[] VisualLayerKeys(){
   var video=VideoClips.Where(v=>!v.IsCamera).Select(v=>"v:"+v.Id).ToArray();
   var sticker=Overlays.Where(s=>s.Kind=="sticker").Select(s=>"s:"+s.Id).ToArray();
   var html=MotionClips.Where(ProjectMotion.CanReorder).Select(m=>"m:"+m.Id).ToArray();
   var natural=video.Concat(sticker).Concat(html).ToArray();
   if(MixedLayerOrder==null||MixedLayerOrder.Count==0)return natural;
   var known=new HashSet<string>(natural);
   var slots=MixedLayerOrder.Concat(natural).Where(known.Contains).Distinct().ToArray();
   // Keep each category's order in sync with existing edits and MCP indices.
   int vi=0,si=0,mi=0;
   for(int i=0;i<slots.Length;i++)slots[i]=slots[i][0]=='v'?video[vi++]:slots[i][0]=='s'?sticker[si++]:html[mi++];
   return slots;
  }

  internal void SetVisualLayerKeys(IList<string> keys){
   var video=VideoClips.Where(v=>!v.IsCamera).ToDictionary(v=>"v:"+v.Id);
   var sticker=Overlays.Where(s=>s.Kind=="sticker").ToDictionary(s=>"s:"+s.Id);
   var html=MotionClips.Where(ProjectMotion.CanReorder).ToDictionary(m=>"m:"+m.Id);
   var motions=new Queue<HtmlMotionClip>(keys.Where(html.ContainsKey).Select(key=>html[key]));
   var videos=new Queue<VideoClip>(keys.Where(video.ContainsKey).Select(key=>video[key]));
   var stickers=new Queue<OverlayClip>(keys.Where(sticker.ContainsKey).Select(key=>sticker[key]));
   for(int i=0;i<VideoClips.Count;i++)if(!VideoClips[i].IsCamera)VideoClips[i]=videos.Dequeue();
   for(int i=0;i<Overlays.Count;i++)if(Overlays[i].Kind=="sticker")Overlays[i]=stickers.Dequeue();
   for(int i=0;i<MotionClips.Count;i++)if(ProjectMotion.CanReorder(MotionClips[i]))MotionClips[i]=motions.Dequeue();
   bool mixed=false;int band=0;
   foreach(string key in keys){
    int current=key[0]=='v'?0:key[0]=='s'?1:2;
    if(current<band)mixed=true;
    band=current;
   }
   MixedLayerOrder=mixed?keys.ToList():null;
  }
  public List<SubtitleCue> Subtitles=new List<SubtitleCue>(); public SubtitleStyle CaptionStyle=new SubtitleStyle();
  public double Length { get { return Cuts.Sum(c=>c.Length); } }
  public string RecordingPath(Cut cut) {return cut.SourcePath??Source;}
  internal RecordingAsset RecordingSource(Cut cut){
   return cut.RecordingAssetId==null?null:Recordings.FirstOrDefault(a=>a.Id==cut.RecordingAssetId);
  }
  internal bool HasVideoLayers {get{return VideoClips.Count!=0||Recordings.Any(r=>r.Camera!=null);}}
  public Dictionary<string,CanvasCrop> RecordingCrops=new Dictionary<string,CanvasCrop>();
  internal CanvasCrop ScopedCrop(Cut cut){
   if(cut==null||cut.Black)return null;
   if(cut.Crop!=null)return cut.Crop;
   return cut.SourcePath==null?null:RecordingCrop(cut,false);
  }
  internal static string RecordingCropKey(RecordingAsset asset){return "recording:"+asset.Id;}
  internal bool SharesRecording(Cut first,Cut second){
   if(first.Black||second.Black)return false;
   if(first.RecordingAssetId!=null||second.RecordingAssetId!=null)
    return String.Equals(first.RecordingAssetId,second.RecordingAssetId,StringComparison.Ordinal);
   return String.Equals(RecordingPath(first),RecordingPath(second),StringComparison.OrdinalIgnoreCase);
  }
  internal CanvasCrop RecordingCrop(Cut cut,bool fallback=true){
   if(cut.Black)return null;
   if(cut.SourcePath==null)return Style.Crop;
   var recording=RecordingSource(cut);
   CanvasCrop saved;
   if(recording!=null&&RecordingCrops.TryGetValue(RecordingCropKey(recording),out saved))return saved;
   return RecordingCrops.FirstOrDefault(pair=>
    string.Equals(pair.Key,cut.SourcePath,StringComparison.OrdinalIgnoreCase)).Value??(recording==null||recording.Source==null?null:recording.Source.Crop)??(fallback?Style.Crop:null);
  }
  internal Cut CutAt(double time){
   int index;SourceTime(time,out index);
   return Cuts.Count==0?null:Cuts[index];
  }
  internal CanvasCrop CropAt(double time){return ScopedCrop(CutAt(time))??Style.Crop;}
  internal ImportedSpring SpringAt(double time){
   var cut=CutAt(time);
   return cut==null?MacDefaultSpring:cut.MacSegmentSpring??MacDefaultSpring;
  }
  internal ImportedCursorMotion CursorMotionAt(double time){
   var cut=CutAt(time);return cut==null?MacDefaultCursorMotion:cut.MacSegmentCursorMotion??MacDefaultCursorMotion;
  }
  internal CursorSettings CursorStyleAt(double time){
   var cut=CutAt(time);
   return cut==null?Cursor:cut.MacSegmentCursorStyle??Cursor;
  }
  internal Appearance CanvasStyleAt(double time){
   var cut=CutAt(time);
   if(cut==null)return Style;
   var authored=cut.MacSegmentCanvasStyle??Style;
   if(cut.Black||cut.UsesCover)return authored;
   int index=Cuts.IndexOf(cut);
   if(index<=0||Cuts[index-1].Black)return authored;
   var previous=Cuts[index-1].MacSegmentCanvasStyle??Style;
   if(Object.ReferenceEquals(previous,authored))return authored;
   double start=0;
   for(int i=0;i<index;i++)start+=Cuts[i].Length;
   double elapsed=time-start;
   if(elapsed<-.0000001||elapsed>=.24)return authored;
   double t=Math.Max(elapsed,0)/.24;t=t*t*(3-2*t);
   Func<double,double,double> mix=(a,b)=>a+(b-a)*t;
   var styled=authored.Copy();
   styled.Padding=mix(previous.Padding,authored.Padding);styled.Scale=mix(previous.Scale,authored.Scale);
   styled.X=mix(previous.X,authored.X);styled.Y=mix(previous.Y,authored.Y);
   styled.Radius=mix(previous.Radius,authored.Radius);styled.Border=mix(previous.Border,authored.Border);
   styled.BorderOpacity=mix(previous.BorderOpacity,authored.BorderOpacity);
   styled.Shadow=mix(previous.Shadow,authored.Shadow);styled.BackgroundBlur=mix(previous.BackgroundBlur,authored.BackgroundBlur);
   if(!String.IsNullOrEmpty(previous.BorderColor)&&!String.IsNullOrEmpty(authored.BorderColor)){
    var a=StudioRenderer.ColorOf(previous.BorderColor);var b=StudioRenderer.ColorOf(authored.BorderColor);
    styled.BorderColor=String.Format(CultureInfo.InvariantCulture,"#{0:X2}{1:X2}{2:X2}",
     (int)Math.Round(mix(a.R,b.R)),(int)Math.Round(mix(a.G,b.G)),(int)Math.Round(mix(a.B,b.B)));
   }
   if(previous.Background==authored.Background&&previous.ImagePath==authored.ImagePath&&previous.VideoBackgroundPath==authored.VideoBackgroundPath){
    styled.PatternScale=mix(previous.PatternScale,authored.PatternScale);
    styled.PatternOpacity=mix(previous.PatternOpacity,authored.PatternOpacity);
   }
   if(previous.Frame==authored.Frame){
    styled.ScreenFrameScale=mix(previous.ScreenFrameScale,authored.ScreenFrameScale);
    styled.ScreenFrameToolbarScale=mix(previous.ScreenFrameToolbarScale,authored.ScreenFrameToolbarScale);
    if(previous.ScreenFrameOuterCornerRadius.HasValue&&authored.ScreenFrameOuterCornerRadius.HasValue)
     styled.ScreenFrameOuterCornerRadius=mix(previous.ScreenFrameOuterCornerRadius.Value,authored.ScreenFrameOuterCornerRadius.Value);
    if(previous.ScreenFrameContentCornerRadius.HasValue&&authored.ScreenFrameContentCornerRadius.HasValue)
     styled.ScreenFrameContentCornerRadius=mix(previous.ScreenFrameContentCornerRadius.Value,authored.ScreenFrameContentCornerRadius.Value);
   }
   return styled;
  }
  public bool RecordingHasAudio(Cut cut) {return !cut.Black&&(cut.SourcePath==null?Audio:cut.SourceAudio);}
  public List<double> RecordingMarkers=new List<double>();
  internal List<PointerSample> PointerForCut(Cut cut){
   if(cut.Black)return null;
   if(cut.SourcePath==null)return Pointer;
   var asset=RecordingSource(cut);
   return asset==null?null:asset.Pointer;
  }
  internal bool EditableCursorAt(Cut cut){
   if(cut==null||cut.Black)return false;
   if(cut.SourcePath==null)return IndependentCursor;
   var pointer=PointerForCut(cut);
   return pointer!=null&&pointer.Count>0;
  }
  internal bool HasEditableCursor {get{return Cuts.Any(EditableCursorAt);}}
  internal bool HasPointerEvents {get{return Cuts.Any(c=>{
   var pointer=PointerForCut(c);return EditableCursorAt(c)&&pointer!=null&&pointer.Count>0;
  });}}
  public IEnumerable<double> TimelineMarkers(){
   double offset=0;
   foreach(var cut in Cuts){
    if(!cut.Black){
     var asset=RecordingSource(cut);
     var markers=cut.SourcePath==null?RecordingMarkers:asset==null?null:asset.Markers;
     if(markers!=null)
      foreach(double marker in markers.Where(t=>t>=cut.Start&&t<cut.End).OrderBy(t=>t))
       yield return offset+(marker-cut.Start)/cut.Speed;
    }
    offset+=cut.Length;
   }
  }
  public static JavaScriptSerializer Serializer() { return new JavaScriptSerializer { MaxJsonLength=int.MaxValue }; }
  public string Serialize() { return Serializer().Serialize(this); }
  public static EditDocument Deserialize(string text) { return Serializer().Deserialize<EditDocument>(text); }
  public static EditDocument ReadProject(string path,string json=null){
   var doc=Deserialize(json??File.ReadAllText(path));
   if(doc.Source!=null&&doc.Source.StartsWith("assets/recordings/",StringComparison.Ordinal))
    doc.Source=ResolveProjectMedia(path,doc.Source,"recordings");
   var portable=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var asset in doc.Assets.Where(a=>a!=null&&!string.IsNullOrEmpty(a.PortablePath))){
    string reference=asset.PortablePath;
    if(Path.IsPathRooted(reference))throw new ArgumentException("Project-owned media must use a relative path.");
    asset.PortablePath=ResolveProjectMedia(path,reference,"media");
    portable[reference]=asset.PortablePath;
   }
   doc.RemapBinMedia(portable);
   doc.RemapAttachmentMedia(reference=>{
    if(string.IsNullOrEmpty(reference)||Path.IsPathRooted(reference))return reference;
    var kind=reference.StartsWith("assets/recordings/",StringComparison.Ordinal)?"recordings":"audio-attachments";
    return ResolveProjectMedia(path,reference,kind);
   });
   if(doc.Style!=null){
    string video=doc.Style.VideoBackgroundPath;
    doc.Style.VideoBackgroundPath=ResolveProjectMedia(path,video,"backgrounds");
   }
   foreach(var cut in doc.Cuts.Where(c=>c!=null&&c.MacSegmentCanvasStyle!=null)){
    var scene=cut.MacSegmentCanvasStyle;
    scene.VideoBackgroundPath=ResolveProjectMedia(path,scene.VideoBackgroundPath,"backgrounds");
   }
   foreach(var overlay in doc.StoredOverlayCanvases())overlay.VideoBackgroundPath=ResolveProjectMedia(path,overlay.VideoBackgroundPath,"backgrounds");
   if(doc.VideoClips!=null)
    foreach(var clip in doc.VideoClips.Where(v=>v!=null&&v.CameraSourceReplacement))
     clip.Path=ResolveProjectMedia(path,clip.Path,"camera-replacements");
   var recordings=doc.Recordings.Where(a=>a!=null&&a.Source!=null).Select(a=>a.Source).ToArray();
   var references=recordings.Select(c=>c.SourcePath).Where(p=>p!=null).Distinct(StringComparer.OrdinalIgnoreCase)
    .ToDictionary(p=>p,p=>ResolveProjectMedia(path,p,"recordings"),StringComparer.OrdinalIgnoreCase);
   foreach(var cut in doc.Cuts.Where(c=>c!=null&&c.SourcePath!=null&&references.ContainsKey(c.SourcePath)).Concat(recordings))
    cut.SourcePath=cut.SourcePath==null?null:references[cut.SourcePath];
   doc.RemapRecordingCropPaths(references);
   foreach(var asset in doc.Recordings.Where(a=>a!=null)){
    if(asset.Camera!=null)asset.Camera.Path=ResolveProjectMedia(path,asset.Camera.Path,"recording-cameras");
    if(asset.Microphone!=null)asset.Microphone.Path=ResolveProjectMedia(path,asset.Microphone.Path,"recording-audio");
    if(asset.SystemAudio!=null)
     foreach(var track in asset.SystemAudio.Where(a=>a!=null))
      track.Path=String.Equals(track.Path,asset.Source.SourcePath,StringComparison.OrdinalIgnoreCase)
       ? asset.Source.SourcePath
       : track.Path.StartsWith("assets/recordings/",StringComparison.Ordinal)&&
         String.Equals(ResolveProjectMedia(path,track.Path,"recordings"),asset.Source.SourcePath,StringComparison.OrdinalIgnoreCase)
        ? asset.Source.SourcePath : ResolveProjectMedia(path,track.Path,"recording-audio");
   }
   return doc;
  }
  internal static string ResolveProjectMedia(string project,string reference,string kind){
   if(string.IsNullOrEmpty(reference)||Path.IsPathRooted(reference))return reference;
   if(!System.Text.RegularExpressions.Regex.IsMatch(reference,@"\Aassets/"+kind+@"/[0-9a-f]{64}\.[a-z0-9]{1,12}\z"))
    throw new ArgumentException("Invalid project-relative "+kind+" media.");
   return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(project)),reference));
  }
  internal static string ProjectMediaReference(string project,string source,string kind){
   if(string.IsNullOrEmpty(source)||!Path.IsPathRooted(source))return source;
   string folder=Path.Combine(Path.GetDirectoryName(project),"assets",kind);
   string full=Path.GetFullPath(source),leaf=Path.GetFileName(full);
   if(string.Equals(Path.GetDirectoryName(full),folder,StringComparison.OrdinalIgnoreCase)&&
      System.Text.RegularExpressions.Regex.IsMatch(leaf,@"\A[0-9a-f]{64}\.[a-z0-9]{1,12}\z"))
    return "assets/"+kind+"/"+leaf;
   if(!File.Exists(full))return source;
   using(var input=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read)){
    using(var sha=System.Security.Cryptography.SHA256.Create()){
     string ext=Path.GetExtension(full).ToLowerInvariant();
     if(!System.Text.RegularExpressions.Regex.IsMatch(ext,@"\A\.[a-z0-9]{1,12}\z"))ext=".video";
     string digest=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();
     leaf=digest+ext;
     Directory.CreateDirectory(folder);
     string target=Path.Combine(folder,leaf);
     if(!File.Exists(target)){
      string pending=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
      try{
       input.Position=0;
       using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
       File.Move(pending,target);
      }finally{if(File.Exists(pending))File.Delete(pending);}
     }else using(var copy=File.OpenRead(target)){
      if(!string.Equals(BitConverter.ToString(sha.ComputeHash(copy)).Replace("-",""),digest,StringComparison.OrdinalIgnoreCase))
       throw new IOException("The project media copy does not match its content ID.");
     }
     return "assets/"+kind+"/"+leaf;
    }
   }
  }
  IEnumerable<Appearance> StoredOverlayCanvases(){
   Func<TransferredSceneStyle,Appearance> canvas=style=>style==null?null:style.Canvas;
   return VideoClips.SelectMany(v=>new[]{v.MainTrackCanvasStyle,canvas(v.MainTrackStyle)})
    .Concat(MotionClips.Select(v=>canvas(v.MainTrackStyle))).Concat(Overlays.Select(v=>canvas(v.MainTrackStyle)))
    .Concat(Cuts.SelectMany(c=>new[]{c.OverlayVideoOrigin==null?null:canvas(c.OverlayVideoOrigin.MainTrackStyle),
      c.OverlayStickerOrigin==null?null:canvas(c.OverlayStickerOrigin.MainTrackStyle)}))
    .Where(a=>a!=null).Distinct();
  }
  IEnumerable<AudioClip> AttachmentAudioPaths(){
   return AudioClips.Where(c=>c!=null&&c.DetachedVideoGroup!=null)
    .Concat(Cuts.Select(c=>c.InsertedVideoSound))
    .Concat(Cuts.SelectMany(c=>(c.ReattachedPrimaryAudio??Enumerable.Empty<AudioClip>()).Concat(c.OriginalDetachedPrimaryAudio??Enumerable.Empty<AudioClip>())))
    .Concat(VideoClips.SelectMany(c=>c.OriginalDetachedAudio??Enumerable.Empty<AudioClip>()))
    .Concat(Cuts.Where(c=>c.OverlayVideoOrigin!=null).SelectMany(c=>c.OverlayVideoOrigin.OriginalDetachedAudio??Enumerable.Empty<AudioClip>()))
    .Where(c=>c!=null);
  }
  IEnumerable<LinkedVideoAudioPart> LinkedOverlaySoundPaths(){
   return VideoClips.Concat(Cuts.Select(c=>c.OverlayVideoOrigin).Where(c=>c!=null))
    .SelectMany(c=>c.ReattachedAudio??Enumerable.Empty<LinkedVideoAudioPart>())
    .Where(c=>c!=null&&!String.IsNullOrEmpty(c.MediaPath));
  }
  void RemapAttachmentMedia(Func<string,string> remap){
   foreach(var part in AttachmentAudioPaths())part.Path=remap(part.Path);
   foreach(var part in LinkedOverlaySoundPaths())part.MediaPath=remap(part.MediaPath);
  }
  void RemapRecordingCropPaths(Dictionary<string,string> paths){
   if(RecordingCrops==null)return;
   foreach(var key in RecordingCrops.Keys.ToArray()){
    string mapped;
    if(!paths.TryGetValue(key,out mapped)||String.Equals(key,mapped,StringComparison.OrdinalIgnoreCase))continue;
    if(!RecordingCrops.ContainsKey(mapped))RecordingCrops[mapped]=RecordingCrops[key];
    RecordingCrops.Remove(key);
   }
  }
  void RemapBinMedia(Dictionary<string,string> paths){
   if(paths.Count==0)return;
   Func<string,string> remap=value=>{
    string mapped;
    return value!=null&&paths.TryGetValue(value,out mapped)?mapped:value;
   };
   Source=remap(Source);
   RemapRecordingCropPaths(paths);
   if(Style!=null){
    Style.ImagePath=remap(Style.ImagePath);
    Style.VideoBackgroundPath=remap(Style.VideoBackgroundPath);
   }
   foreach(var cut in Cuts.Where(c=>c!=null)){
    cut.SourcePath=remap(cut.SourcePath);cut.StillImagePath=remap(cut.StillImagePath);
    if(cut.OverlayVideoOrigin!=null)cut.OverlayVideoOrigin.Path=remap(cut.OverlayVideoOrigin.Path);
    if(cut.MacSegmentCanvasStyle!=null)cut.MacSegmentCanvasStyle.ImagePath=remap(cut.MacSegmentCanvasStyle.ImagePath);
   }
   foreach(var track in AudioClips.Where(a=>a!=null))track.Path=remap(track.Path);
   RemapAttachmentMedia(remap);
   foreach(var overlay in StoredOverlayCanvases()){overlay.ImagePath=remap(overlay.ImagePath);overlay.VideoBackgroundPath=remap(overlay.VideoBackgroundPath);}
   foreach(var track in VideoClips.Where(a=>a!=null))track.Path=remap(track.Path);
   foreach(var motion in MotionClips.Where(m=>m!=null&&m.ElementEdits!=null))
    foreach(var edit in motion.ElementEdits.Values.OfType<IDictionary<string,object>>()){
     object image;
     if(edit.TryGetValue("image",out image)&&image is string)edit["image"]=remap((string)image);
    }
  }

  internal bool BinMediaHasProjectReference(ProjectMedia asset,string path){
   if(MotionClips.Any(m=>m.AssetId==asset.Id))return true;
   if(string.IsNullOrEmpty(path))return false;
   Func<string,bool> matches=value=>String.Equals(value,path,StringComparison.OrdinalIgnoreCase);
   Func<Appearance,bool> usesAppearance=style=>style!=null&&(matches(style.ImagePath)||matches(style.VideoBackgroundPath));
   return matches(Source)||usesAppearance(Style)||RecordingCrops.ContainsKey(path)||
    Recordings.Any(r=>matches(r.Source.SourcePath)||r.Camera!=null&&matches(r.Camera.Path))||
    Cuts.Any(c=>matches(c.SourcePath)||matches(c.StillImagePath)||usesAppearance(c.MacSegmentCanvasStyle)||
     c.OverlayVideoOrigin!=null&&matches(c.OverlayVideoOrigin.Path))||
    AudioClips.Any(a=>matches(a.Path))||AttachmentAudioPaths().Any(a=>matches(a.Path))||
    LinkedOverlaySoundPaths().Any(a=>matches(a.MediaPath))||VideoClips.Any(v=>matches(v.Path))||
    StoredOverlayCanvases().Any(usesAppearance)||MotionClips.SelectMany(m=>m.ElementEdits.Values.OfType<IDictionary<string,object>>())
     .Any(edit=>edit.ContainsKey("image")&&matches(edit["image"] as string));
  }

  internal void RelinkBinMedia(string id,string oldPath,string path,VideoClip replacement,double audioDuration){
   var asset=Assets.SingleOrDefault(a=>a.Id==id);
   if(asset==null||!String.Equals(oldPath,Studio.ProjectAssetPath(asset,Studio.ProjectMediaDirectory(this)),StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("The project media entry changed.");
   Func<string,bool> matches=value=>String.Equals(value,oldPath,StringComparison.OrdinalIgnoreCase);
   const string tooShort="The replacement cannot cover the existing clip range or soundtrack.";
   foreach(var cut in Cuts.Where(c=>matches(c.SourcePath)&&c.OverlayVideoOrigin!=null)){
    if(replacement==null||replacement.StreamIndex!=0||cut.End>replacement.SourceDuration+1e-8||
      cut.SourceAudio&&audioDuration+1e-8<cut.End)throw new ArgumentException(tooShort);
    cut.SourcePath=path;cut.SourceDuration=replacement.SourceDuration;
    cut.SourceWidth=replacement.SourceWidth;cut.SourceHeight=replacement.SourceHeight;
    var origin=cut.OverlayVideoOrigin;
    origin.Path=path;origin.SourceDuration=replacement.SourceDuration;origin.StreamIndex=replacement.StreamIndex;
    origin.SourceWidth=replacement.SourceWidth;origin.SourceHeight=replacement.SourceHeight;
   }
   foreach(var clip in VideoClips.Where(c=>!c.IsCamera&&matches(c.Path))){
    double end=clip.SourceStart+clip.Duration*clip.PlaybackRate;
    if(replacement==null||end>replacement.SourceDuration+1e-8||clip.HasAudio&&audioDuration+1e-8<end)
     throw new ArgumentException(tooShort);
    clip.Path=path;clip.SourceDuration=replacement.SourceDuration;clip.StreamIndex=replacement.StreamIndex;
    clip.SourceWidth=replacement.SourceWidth;clip.SourceHeight=replacement.SourceHeight;
   }
   foreach(var cut in Cuts.Where(c=>c.InsertedVideoSound!=null&&matches(c.InsertedVideoSound.Path))){
    if(audioDuration<=0||audioDuration+1e-8<Math.Min(cut.End,cut.InsertedVideoSound.SourceDuration))
     throw new ArgumentException(tooShort);
    cut.InsertedVideoSound.Path=path;cut.InsertedVideoSound.SourceDuration=audioDuration;
   }
   foreach(var track in AudioClips.Where(a=>!a.FollowsRecording).Concat(AttachmentAudioPaths()).Distinct().Where(a=>matches(a.Path))){
    if(audioDuration<=0||track.SourceStart+track.Duration*ProjectMotion.SoundtrackSpeed(this,track.Id,track.PlaybackRate)>audioDuration+1e-8)
     throw new ArgumentException(tooShort);
    track.Path=path;track.SourceDuration=audioDuration;
   }
   foreach(var part in LinkedOverlaySoundPaths().Where(p=>matches(p.MediaPath))){
    if(audioDuration<=0||(part.MediaStart??part.SourceStart)+(part.SourceEnd-part.SourceStart)*part.MediaSecondsPerVideoSecond>audioDuration+1e-8)
     throw new ArgumentException(tooShort);
    part.MediaPath=path;part.MediaDuration=audioDuration;
   }
   asset.PortablePath=path;
  }

  void SaveBinMedia(string path){
   if(Assets.Count==0)return;
   string legacy=Studio.ProjectMediaDirectory(this);
   var paths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var asset in Assets){
    string file=Studio.ProjectAssetPath(asset,legacy);
    // A legacy missing item remains missing rather than preventing unrelated edits from being saved.
    if(!File.Exists(file)){
     asset.PortablePath=string.IsNullOrEmpty(asset.PortablePath)?null:"assets/media/"+Path.GetFileName(file);
    }else{
     string portable;
     if(!paths.TryGetValue(file,out portable)){
      portable=ProjectMediaReference(path,file,"media");
      if(Path.IsPathRooted(portable))throw new IOException("The project media could not be copied: "+asset.Name);
      paths.Add(file,portable);
     }
     asset.PortablePath=portable;
    }
    if(!string.IsNullOrEmpty(asset.PortablePath))paths[file]=asset.PortablePath;
   }
   RemapBinMedia(paths);
  }

  public void Save(string path) {
   path=Path.GetFullPath(path);
   string source=Style==null?null:Style.VideoBackgroundPath;
   string reference=Style!=null&&Style.Background=="video"?ProjectMediaReference(path,source,"backgrounds"):source;
   var replacements=VideoClips.Where(v=>v.CameraSourceReplacement).ToDictionary(v=>v.Id,
    v=>ProjectMediaReference(path,v.Path,"camera-replacements"));
   var recordings=Recordings.Select(a=>a.Source.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(
    file=>file,file=>ProjectMediaReference(path,file,"recordings"),StringComparer.OrdinalIgnoreCase);
   string json;
   if(reference==source&&replacements.Count==0&&recordings.Count==0&&Assets.Count==0&&!Cuts.Any(c=>c.MacSegmentCanvasStyle!=null)&&
    !AttachmentAudioPaths().Any()&&!LinkedOverlaySoundPaths().Any()&&!StoredOverlayCanvases().Any())json=Serialize();
   else{
    var saved=Deserialize(Serialize());
    if(saved.Style!=null)saved.Style.VideoBackgroundPath=reference;
    foreach(var cut in saved.Cuts.Where(c=>c.MacSegmentCanvasStyle!=null&&c.MacSegmentCanvasStyle.Background=="video")){
     var scene=cut.MacSegmentCanvasStyle;
     scene.VideoBackgroundPath=ProjectMediaReference(path,scene.VideoBackgroundPath,"backgrounds");
    }
    foreach(var clip in saved.VideoClips.Where(v=>v.CameraSourceReplacement))clip.Path=replacements[clip.Id];
    foreach(var asset in saved.Recordings){
     if(asset.Camera!=null)asset.Camera.Path=ProjectMediaReference(path,asset.Camera.Path,"recording-cameras");
     if(asset.Microphone!=null)asset.Microphone.Path=ProjectMediaReference(path,asset.Microphone.Path,"recording-audio");
     foreach(var track in asset.SystemAudio)
      track.Path=String.Equals(track.Path,asset.Source.SourcePath,StringComparison.OrdinalIgnoreCase)
       ? recordings[asset.Source.SourcePath] : ProjectMediaReference(path,track.Path,"recording-audio");
    }
    string mainRecording;
    if(!String.IsNullOrEmpty(saved.Source)&&recordings.TryGetValue(saved.Source,out mainRecording))saved.Source=mainRecording;
    foreach(var cut in saved.Cuts.Concat(saved.Recordings.Select(a=>a.Source))){
     string recording;
     if(cut.SourcePath!=null&&recordings.TryGetValue(cut.SourcePath,out recording))cut.SourcePath=recording;
    }
    saved.RemapRecordingCropPaths(recordings);
    saved.SaveBinMedia(path);
    foreach(var overlay in saved.StoredOverlayCanvases().Where(a=>a.Background=="video"))
     overlay.VideoBackgroundPath=ProjectMediaReference(path,overlay.VideoBackgroundPath,"backgrounds");
    foreach(var cut in saved.Cuts.Where(c=>c.OverlayVideoOrigin!=null))cut.OverlayVideoOrigin.Path=cut.SourcePath;
    var attachments=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    saved.RemapAttachmentMedia(sourcePath=>{
     if(string.IsNullOrEmpty(sourcePath)||!Path.IsPathRooted(sourcePath))return sourcePath;
     string portable;
     if(recordings.TryGetValue(sourcePath,out portable)||attachments.TryGetValue(sourcePath,out portable))return portable;
     portable=ProjectMediaReference(path,sourcePath,"audio-attachments");
     attachments[sourcePath]=portable;
     return portable;
    });
    json=saved.Serialize();
   }
   string pending=path+".tmp"; File.WriteAllText(pending,json,new UTF8Encoding(false));
   if(File.Exists(path)) File.Replace(pending,path,null); else File.Move(pending,path);
   if(reference!=source)Style.VideoBackgroundPath=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path),reference));
  }
  public double CutSourceLimit(Cut cut) {
   var motion=MotionClips==null?null:MotionClips.FirstOrDefault(m=>m!=null&&m.MainId==cut.Id);
   return motion==null?cut.SourceLimit(Duration):motion.SourceDuration;
  }
  internal HashSet<string> MissingRelinkableMedia(){
   var linked=Cuts.Where(c=>c.RecordingAssetId==null&&c.OverlayVideoOrigin!=null).Select(c=>c.SourcePath)
    .Concat(VideoClips.Where(c=>!c.IsCamera).Select(c=>c.Path))
    .Concat(AudioClips.Where(a=>!a.FollowsRecording).Select(a=>a.Path))
    .Concat(AttachmentAudioPaths().Select(a=>a.Path)).Concat(LinkedOverlaySoundPaths().Select(a=>a.MediaPath));
   var used=new HashSet<string>(linked,StringComparer.OrdinalIgnoreCase);
   var missing=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var asset in Assets.Where(a=>a!=null&&(a.Kind=="audio"||a.Kind=="video"))){
    string path=Studio.ProjectAssetPath(asset,Studio.ProjectMediaDirectory(this));
    if(used.Contains(path)&&Path.IsPathRooted(path)&&!path.StartsWith(@"\\")&&
      String.Equals(Path.GetFullPath(path),path,StringComparison.OrdinalIgnoreCase)&&!File.Exists(path))missing.Add(path);
   }
   return missing;
  }

  internal void RequireRelinkedMedia(){
   if(MissingRelinkableMedia().Count!=0)
    throw new InvalidDataException("项目素材缺失。请在项目素材库重新关联后再保存或导出。");
  }

  public void Validate(){Validate(null);}
  internal void Validate(HashSet<string> repairMedia) {
   if(Format!="dogsc-windows-editor"||Version!=2||!File.Exists(Source)||Width<2||Height<2||!Finite(Duration)||Duration<=0||Style==null||Cuts==null||Cuts.Count==0||Pointer==null||Zooms==null) throw new Exception("项目不完整、版本不支持，或找不到视频素材。");
   var ids=new HashSet<string>(StringComparer.Ordinal);
   if(Recordings==null||Recordings.Any(a=>a==null||string.IsNullOrWhiteSpace(a.Id)||!ids.Add(a.Id)||
    string.IsNullOrWhiteSpace(a.Name)||a.Source==null||a.Source.Black||string.IsNullOrWhiteSpace(a.Source.SourcePath)||
    !Path.IsPathRooted(a.Source.SourcePath)||!File.Exists(a.Source.SourcePath)||
    !Finite(a.Source.SourceDuration)||a.Source.SourceDuration<=0||a.Source.SourceHeight<2||a.Source.SourceWidth<2||
    a.Source.Start!=0||a.Source.End!=a.Source.SourceDuration||a.Source.Speed!=1||
    (a.Source.Crop!=null&&!a.Source.Crop.Valid)||
    a.Markers==null||a.Markers.Any(t=>!Finite(t)||t<0||t>a.Source.SourceDuration+.1)||
    a.Pointer==null||a.Pointer.Any(p=>p==null||!Finite(p.Time)||!Finite(p.X)||!Finite(p.Y))||
    (a.Camera!=null&&(!a.Camera.IsCamera||!a.Camera.FollowsRecording||a.Camera.HasAudio||!File.Exists(a.Camera.Path)))))
    throw new ArgumentException("Invalid recording library entry.");
   if(Cuts.Any(c=>c.RecordingAssetId!=null&&(c.Black||!ids.Contains(c.RecordingAssetId)||
    !string.Equals(RecordingSource(c).Source.SourcePath,c.SourcePath,StringComparison.OrdinalIgnoreCase))))
    throw new ArgumentException("Timeline clip does not match its recording source.");
   if(!Finite(FrameRate)||FrameRate<=0||FrameRate>240)FrameRate=30;
   if(RecordingMarkers==null||RecordingMarkers.Any(t=>!Finite(t)||t<0||t>Duration+.1))
    throw new Exception("录制标记时间无效。");
   if(Cuts.Any(c=>!Finite(c.Start)||!Finite(c.End)||!Finite(c.Speed)||c.Start<0||c.End>CutSourceLimit(c)+.1||c.End<=c.Start||c.Speed<.5||c.Speed>Cut.MaxSpeed)) throw new Exception("项目的剪辑范围无效。");
   if(Cuts.Any(c=>c.SourcePath!=null&&(c.Black||!Path.IsPathRooted(c.SourcePath)||
      !File.Exists(c.SourcePath)&&!(repairMedia!=null&&c.RecordingAssetId==null&&c.OverlayVideoOrigin!=null&&repairMedia.Contains(c.SourcePath))||
      !Finite(c.SourceDuration)||c.SourceDuration<=0)))
    throw new Exception("项目引用的附加录屏素材无效或不存在。");
   if(Cuts.Any(c=>c.StillImagePath!=null&&(!c.Black||!File.Exists(c.StillImagePath)||
     !Assets.Any(a=>a.Kind=="image"&&String.Equals(a.PortablePath,c.StillImagePath,StringComparison.OrdinalIgnoreCase)))))
    throw new InvalidDataException("Invalid main-track still image.");
   if(Pointer.Any(p=>!Finite(p.Time)||!Finite(p.X)||!Finite(p.Y)))throw new Exception("鼠标轨迹无效。");
   if(!ExportResolutions.Contains(ExportResolution)||(ExportFrameRate!=0&&ExportFrameRate!=120&&!ExportFrameRates.Contains(ExportFrameRate))||
      !ExportCodecs.Any(choice=>choice[1]==ExportVideoCodec)||!ExportQualities.Any(choice=>choice[1]==ExportQuality))
    throw new Exception("导出设置无效。");
   if(Zooms.Any(z=>!Finite(z.Start)||!Finite(z.End)||!Finite(z.Scale)||!Finite(z.X)||!Finite(z.Y)||!Finite(z.Transition)||!ValidZoomDuration(z.EnterDuration)||!ValidZoomDuration(z.ExitDuration)||!ValidZoomDuration(z.PreferredEnterDuration)||!ValidZoomDuration(z.PreferredExitDuration)||!ValidZoomProgress(z.EnterProgressOffset)||!ValidZoomProgress(z.ExitProgressOffset)||(z.Curve!=null&&!z.Curve.Valid)||(z.FocusEffect!=null&&!z.FocusEffect.Valid)||z.End<=z.Start||z.Start<0||z.Scale<1||z.Scale>4||(z.Target!="recording"&&z.Target!="overlayVideo")||z.Transition<0||z.Transition>5))throw new Exception("运镜参数无效。");
   if(OpeningSequence!=null)OpeningSequence.Validate();
   double[] values={Style.Padding,Style.Radius,Style.Shadow,Style.Border,Style.BorderOpacity,Style.Scale,Style.X,Style.Y,Style.Volume,Style.SystemVolume,Style.ZoomScale,Style.ZoomTransition,Style.Opening,Style.RatioWidth,Style.RatioHeight,Style.PatternScale,Style.PatternOpacity,Style.BackgroundBlur,Style.ScreenFrameScale,Style.ScreenFrameToolbarScale};
   if(values.Any(v=>!Finite(v)))throw new Exception("画面参数无效。");
   Style.Padding=Clamp(Style.Padding,0,180);Style.Radius=Clamp(Style.Radius,0,80);Style.Scale=Clamp(Style.Scale,.5,1.5);Style.X=Clamp(Style.X,0,1);Style.Y=Clamp(Style.Y,0,1);Style.Volume=Clamp(Style.Volume,0,1);Style.SystemVolume=Clamp(Style.SystemVolume,0,1);Style.ZoomScale=Clamp(Style.ZoomScale,1,4);
   Style.BorderOpacity=Clamp(Style.BorderOpacity,0,1);
   Style.PatternScale=Clamp(Style.PatternScale,.4,6);Style.PatternOpacity=Clamp(Style.PatternOpacity,0,1);
   Style.BackgroundBlur=Clamp(Style.BackgroundBlur,0,40);
   Style.ScreenFrameScale=Clamp(Style.ScreenFrameScale,.6,1.6);Style.ScreenFrameToolbarScale=Clamp(Style.ScreenFrameToolbarScale,.65,1.6);
   Style.ScreenFrameOuterCornerRadius=FrameCorner(Style.ScreenFrameOuterCornerRadius);
   Style.ScreenFrameContentCornerRadius=FrameCorner(Style.ScreenFrameContentCornerRadius);
   foreach(var a in Recordings.Where(r=>r!=null).Select(r=>r.ScreenAppearance).Concat(Cuts.Select(c=>c.InsertedScreenAppearance)).Where(x=>x!=null)){
    if(!new[]{a.Radius,a.Border,a.BorderOpacity,a.Shadow,a.ScreenFrameScale,a.ScreenFrameToolbarScale}.All(Finite)||
     a.Radius<0||a.Radius>80||a.Border<0||a.Border>40||a.BorderOpacity<0||a.BorderOpacity>1||a.Shadow<0||a.Shadow>100||
     a.ScreenFrameScale<.6||a.ScreenFrameScale>1.6||a.ScreenFrameToolbarScale<.65||a.ScreenFrameToolbarScale>1.6||
     !Appearance.IsDeviceFrame(a.Frame)&&!new[]{"none","window","dark","browserLight","browserDark"}.Contains(a.Frame))
      throw new InvalidDataException("Invalid recording screen appearance.");
    a.ScreenFrameOuterCornerRadius=FrameCorner(a.ScreenFrameOuterCornerRadius);
    a.ScreenFrameContentCornerRadius=FrameCorner(a.ScreenFrameContentCornerRadius);
   }
   if(RecordingCrops==null||RecordingCrops.Any(pair=>pair.Value==null||!pair.Value.Valid)||
      Cuts.Any(c=>c.Crop!=null&&(c.Black||!c.Crop.Valid)))throw new Exception("片段裁切范围无效。");
   foreach(var segment in Cuts.Where(c=>c.MacSegmentCanvasStyle!=null)){
    var scoped=segment.MacSegmentCanvasStyle;
    if(!new[]{scoped.Padding,scoped.Scale,scoped.X,scoped.Y,scoped.BackgroundBlur,scoped.PatternScale,
      scoped.PatternOpacity,scoped.Radius,scoped.Border,scoped.BorderOpacity,scoped.Shadow,scoped.ScreenFrameScale,scoped.ScreenFrameToolbarScale}.All(Finite)||
     scoped.Padding<0||scoped.Padding>180||scoped.Scale<.5||scoped.Scale>1.5||
     scoped.X<0||scoped.X>1||scoped.Y<0||scoped.Y>1||scoped.BackgroundBlur<0||scoped.BackgroundBlur>40||
     scoped.PatternScale<.4||scoped.PatternScale>6||scoped.PatternOpacity<0||scoped.PatternOpacity>1||
     scoped.Radius<0||scoped.Radius>80||scoped.Border<0||scoped.Border>40||scoped.BorderOpacity<0||scoped.BorderOpacity>1||scoped.Shadow<0||scoped.Shadow>100||
     scoped.ScreenFrameScale<.6||scoped.ScreenFrameScale>1.6||scoped.ScreenFrameToolbarScale<.65||scoped.ScreenFrameToolbarScale>1.6||
     !Appearance.IsDeviceFrame(scoped.Frame)&&!new[]{"none","window","dark","browserLight","browserDark"}.Contains(scoped.Frame))
      throw new InvalidDataException("Invalid per-segment Mac canvas appearance.");
    scoped.ScreenFrameOuterCornerRadius=FrameCorner(scoped.ScreenFrameOuterCornerRadius);
    scoped.ScreenFrameContentCornerRadius=FrameCorner(scoped.ScreenFrameContentCornerRadius);
   }
   if(Style.Crop==null||!Style.Crop.Valid)throw new Exception("画布裁切范围无效。");
   if(!SceneLayout.AspectRatios.Contains(Style.Ratio)||Style.RatioWidth<=0||Style.RatioHeight<=0)throw new Exception("画布比例无效。");
   if(!ValidZoomDuration(Style.ZoomTransition)||!Studio.ZoomEasings.Any(choice=>choice[1]==Style.ZoomEasing))throw new Exception("默认运镜参数无效。");
   if(MacDefaultSpring!=null&&!MacDefaultSpring.Valid||Cuts.Any(c=>c.MacSegmentSpring!=null&&!c.MacSegmentSpring.Valid))
    throw new InvalidDataException("Invalid Mac screen spring settings.");
   if(MacDefaultCursorMotion!=null&&!MacDefaultCursorMotion.Valid||Cuts.Any(c=>c.MacSegmentCursorMotion!=null&&!c.MacSegmentCursorMotion.Valid))
    throw new InvalidDataException("Invalid Mac cursor motion settings.");
   EffectModels.Validate(this);ScreenMotionModels.Validate(this);SubtitleTrack.Validate(this,allowOverlap:true);ProjectAudio.Validate(this,repairMedia);ProjectVideo.Validate(this,repairMedia);ProjectMotion.Validate(this);
  }
  static double? FrameCorner(double? value){
   if(value.HasValue&&!Finite(value.Value))throw new InvalidDataException("Invalid screen frame corner radius.");
   return value.HasValue?(double?)Clamp(value.Value,0,160):null;
  }
  static bool ValidZoomProgress(double value){return Finite(value)&&value>=0&&value<=1;}
  static bool ValidZoomDuration(double? value) { return !value.HasValue || (Finite(value.Value) && value.Value>=0 && value.Value<=5); }
  public static bool Finite(double n) {return !double.IsNaN(n)&&!double.IsInfinity(n);}
  public static double Clamp(double n,double lo,double hi) {return Math.Max(lo,Math.Min(hi,n));}
  public double SourceTime(double time,out int index) { double offset=0;index=0;foreach(var c in Cuts){if(time<offset+c.Length||index==Cuts.Count-1)return c.Start+Clamp(time-offset,0,c.Length)*c.Speed;offset+=c.Length;index++;}return 0; }
  public bool IsBlack(double time) {
   int index;
   SourceTime(time,out index);
   return Cuts.Count != 0 && Cuts[index].Black;
  }
  public List<PointerSample> TimelinePointer() {
   var result=new List<PointerSample>(); double offset=0;
   int segment=0;
   foreach(var cut in Cuts){
    var pointer=PointerForCut(cut);
    var prior=pointer==null?null:pointer.LastOrDefault(p=>p.Time<=cut.Start);
    if(prior!=null)result.Add(new PointerSample {Time=offset,X=prior.X,Y=prior.Y,Visible=prior.Visible,
     CursorKind=prior.CursorKind,Segment=segment*100000+prior.Segment});
    else if(cut.SourcePath!=null||cut.Black)result.Add(new PointerSample{Time=offset,Visible=false,Segment=segment*100000});
    if(pointer!=null)
     foreach(var p in pointer.Where(p=>p.Time>=cut.Start&&p.Time<cut.End))
      result.Add(new PointerSample {Time=offset+(p.Time-cut.Start)/cut.Speed,X=p.X,Y=p.Y,Click=p.Click,
       Visible=p.Visible,CursorKind=p.CursorKind,Segment=segment*100000+p.Segment});
    offset+=cut.Length;segment++;
   }
   return result.OrderBy(p=>p.Time).ToList();
  }
  public void GenerateZooms(bool replaceAuthored=false) {
   if(PreserveAuthoredAutomaticZooms&&!replaceAuthored){
    Zooms=Zooms.OrderBy(z=>z.Start).ToList();
    return;
   }
   PreserveAuthoredAutomaticZooms=false;
   Zooms.RemoveAll(z=>z.Automatic);var events=TimelinePointer().Where(p=>p.Visible).ToList();var clicks=events.Where(p=>p.Click).ToList();int index=0;
   // Port of the current planner's temporal grouping, lead time, hold extension,
   // and connected envelopes (RecorderCore/AutoZoomPlanner.swift).
   while(index<clicks.Count) {
    var first=clicks[index];var last=first;index++;
    while(index<clicks.Count&&clicks[index].Time-last.Time<=1.4)last=clicks[index++];
    double start=Math.Max(0,first.Time-.7*.18),hold=Math.Max(last.Time+.9,start+.7);
    double activity=last.Time;PointerSample previous=last;
    foreach(var p in events.Where(p=>p.Time>last.Time)) {
     if(p.Time-activity>1.4)break;
     if(p.Click||Math.Abs(p.X-previous.X)+Math.Abs(p.Y-previous.Y)>.001){activity=p.Time;previous=p;}
    }
    hold=Math.Max(hold,activity+.55);if(index<clicks.Count)hold=Math.Min(hold,Math.Max(start+.1,clicks[index].Time-.126));
    var z=new Zoom {Start=start,End=Math.Min(Length,hold+.7),X=Clamp(first.X,.12,.88),Y=Clamp(first.Y,.12,.88),Automatic=true,Scale=Style.ZoomScale,Transition=Style.ZoomTransition,Easing=Style.ZoomEasing};
    if(z.End-z.Start>.02)Zooms.Add(z);
   }
   Zooms=Zooms.OrderBy(z=>z.Start).ToList();
  }
 }
 public class Pose { public double Zoom=1,X=.5,Y=.5; public double Opacity=1; public double OpeningScale=1; internal OpeningSample Opening=OpeningSample.Identity; internal double Framing=1; internal Zoom PreviousZoom,TargetZoom; internal double? EvaluatedTargetX,EvaluatedTargetY,EvaluatedPreviousX,EvaluatedPreviousY,HandoffBlend,ReturnFocusBoundary; }
 public partial class MotionEvaluator {
  readonly EditDocument doc; readonly List<PointerSample> pointers;readonly PointerSample[] clicks;readonly StableFollow follow;
  const double MacSourceSeamEpsilon=.0001;
  sealed class RetainedRecordingSpan {
   public Cut Cut;
   public double Start,End;
   public bool Discontinuity;
  }
  sealed class RetainedAutomaticEntry {
   public double FollowUntil;
   public PointerSample Anchor;
  }
  readonly RetainedRecordingSpan[] retainedSpans;
  readonly Dictionary<Zoom,RetainedAutomaticEntry> retainedEntries;
  public MotionEvaluator(EditDocument d){
   doc=d;pointers=d.TimelinePointer();clicks=pointers.Where(p=>p.Click&&p.Visible).ToArray();
   if(d.Style!=null&&d.Style.AutoZoom&&d.Style.Follow&&d.Zooms!=null&&d.Zooms.Any(z=>z.Automatic))follow=new StableFollow(pointers);
   var eligible=d.Zooms.Where(z=>z.Automatic&&z.ReturnAfterEnd&&z.Target=="recording").OrderBy(z=>z.Start).ToArray();
   retainedSpans=eligible.Length!=0||pointers.Count!=0?RetainedRecordingSpans(d).ToArray():new RetainedRecordingSpan[0];
   retainedEntries=RetainedAutomaticEntries(d,retainedSpans,eligible);
  }
  static IEnumerable<RetainedRecordingSpan> RetainedRecordingSpans(EditDocument doc){
   double offset=0,previousEnd=0;string previousIdentity=null;bool hadRecording=false;
   foreach(var cut in doc.Cuts){
    double end=offset+cut.Length;
    // Inserted media occupies output time, but neither owns a recording
    // pointer nor replaces the preceding recording's source clock.
    if(!cut.Black&&!cut.MacInsertedMedia&&cut.OverlayVideoOrigin==null&&cut.StillImagePath==null){
     string identity=RetainedRecordingIdentity(doc,cut);
     bool discontinuity=Math.Abs(cut.Start-previousEnd)>MacSourceSeamEpsilon||
      (hadRecording&&!String.Equals(identity,previousIdentity,StringComparison.OrdinalIgnoreCase));
     yield return new RetainedRecordingSpan{Cut=cut,Start=offset,End=end,Discontinuity=discontinuity};
     previousEnd=cut.End;previousIdentity=identity;hadRecording=true;
    }
    offset=end;
   }
  }
  static Dictionary<Zoom,RetainedAutomaticEntry> RetainedAutomaticEntries(EditDocument doc,RetainedRecordingSpan[] spans,Zoom[] eligible){
   var entries=new Dictionary<Zoom,RetainedAutomaticEntry>();int index=0;
   foreach(var span in spans){
    if(!span.Discontinuity)continue;
    var cut=span.Cut;double offset=span.Start,end=span.End;
    while(index<eligible.Length&&eligible[index].Start<offset-1e-9)index++;
    for(int i=index;i<eligible.Length&&eligible[i].Start<end&&eligible[i].Start<=offset+MacSourceSeamEpsilon;i++){
     var zoom=eligible[i];
     double enter=Math.Min(zoom.End-zoom.Start,zoom.EnterDuration??zoom.Transition);
     double sourceStart=cut.Start+Math.Max(0,zoom.Start-offset)*cut.Speed;
     double until=Math.Min(end,zoom.Start+enter);
     entries[zoom]=new RetainedAutomaticEntry{FollowUntil=until,
      Anchor=RetainedEntryPointer(doc.PointerForCut(cut),cut,sourceStart,cut.Start+(until-offset)*cut.Speed)};
    }
   }
   return entries;
  }
  bool TryOutgoingFocusTime(Zoom zoom,double end,out double time){
   time=0;int low=0,high=retainedSpans.Length;
   while(low<high){
    int mid=(low+high)/2;
    if(retainedSpans[mid].Start<end)low=mid+1;else high=mid;
   }
   if(low==0)return false;
   var outgoing=retainedSpans[low-1];
   double cap=Math.Min(end,outgoing.End);
   if(cap<=Math.Max(outgoing.Start,zoom.Start))return false;
   // At a cut-time tie, choose the outgoing half-open interval, not
   // the first input from the next take. Inserted spans carry no pointer.
   time=Math.Max(zoom.Start,BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(cap)-1));
   return true;
  }
  static PointerSample RetainedEntryPointer(List<PointerSample> samples,Cut cut,double start,double entryEnd){
   if(samples==null||samples.Count==0)return null;
   int lo=0,hi=samples.Count;
   while(lo<hi){int middle=(lo+hi)/2;if(samples[middle].Time<start)lo=middle+1;else hi=middle;}
   int first=lo;
   for(int i=first;i<samples.Count&&samples[i].Time<=entryEnd&&samples[i].Time<cut.End;i++)
    if(samples[i].Visible&&samples[i].Click)return samples[i];
   PointerSample raw=null;
   if(first<samples.Count&&samples[first].Time<cut.End&&Math.Abs(samples[first].Time-start)<1e-6)raw=samples[first];
   else if(first>0)raw=samples[first-1]; // same source's cursor seed, not the preceding output segment
   else if(first<samples.Count&&samples[first].Time<cut.End)raw=samples[first];
   return raw!=null&&raw.Visible?raw:null;
  }
  public static double Ease(double t,string easing){t=EditDocument.Clamp(t,0,1);if(t==0||t==1)return t;if(easing=="linear")return t;if(easing=="smooth")return t*t*(3-2*t);
   // RecorderCore/ZoomAnimation.swift springProgress, original MotionStyle defaults.
   const double mass=2.4,stiffness=210,damping=42;double omega=Math.Sqrt(stiffness/mass),zeta=Math.Min(damping/(2*Math.Sqrt(stiffness*mass)),.9999),wd=omega*Math.Sqrt(1-zeta*zeta);
   Func<double,double> response=s=>1-Math.Exp(-zeta*omega*s)*(Math.Cos(wd*s)+zeta*omega/wd*Math.Sin(wd*s));return EditDocument.Clamp(response(t*.72)/response(.72),0,1);
  }
  internal static bool TouchingZooms(EditDocument doc,Zoom left,Zoom right){
   if(left==right||left.Target!=right.Target||Math.Abs(left.End-right.Start)>1e-6)return false;
   if(left.Target=="overlayVideo"){
    var a=doc.VideoClips.LastOrDefault(v=>!v.IsCamera&&v.Start<left.End&&v.End>=left.End);
    var b=doc.VideoClips.LastOrDefault(v=>!v.IsCamera&&v.Start<=right.Start&&v.End>right.Start);
    return a!=null&&a==b;
   }
   int i,j;
   doc.SourceTime(Math.Max(left.Start,left.End-1e-7),out i);
   doc.SourceTime(right.Start,out j);
   return !doc.Cuts[i].Black&&!doc.Cuts[j].Black&&
    string.Equals(doc.RecordingPath(doc.Cuts[i]),doc.RecordingPath(doc.Cuts[j]),StringComparison.OrdinalIgnoreCase);
  }
  internal static bool ZoomEnabled(EditDocument doc,Zoom z){return !z.Automatic||doc.Style.AutoZoom;}
  internal static double ZoomTransition(Zoom z,bool entering,bool joinedAfter) {
   double enter=z.EnterDuration??z.Transition, exit=z.ExitDuration??z.Transition;
   if(joinedAfter)exit=0;
   double length=z.End-z.Start;
   double fit=enter+exit>length?length/(enter+exit):1;
   return (entering?enter:exit)*fit;
  }
  internal static void ZoomWindow(EditDocument doc,Zoom z,out double end,out double enter,out double exit){
   end=z.End;
   if(!z.ReturnAfterEnd){
    bool joined=doc.Zooms.Any(other=>ZoomEnabled(doc,other)&&TouchingZooms(doc,z,other));
    enter=ZoomTransition(z,true,joined);
    exit=ZoomTransition(z,false,joined);
    end-=exit;
    return;
   }
   var next=doc.Zooms.Where(other=>other.Target==z.Target&&other.Start>z.Start&&ZoomEnabled(doc,other))
    .OrderBy(other=>other.Start).FirstOrDefault();
   double requestedEnter=z.EnterDuration??z.Transition;
   double requestedExit=z.ExitDuration??z.Transition;
   double available=Math.Max(0,doc.Length-z.Start);
   if(next!=null)exit=TouchingZooms(doc,z,next)?0:Math.Min(requestedExit,Math.Max(0,next.Start-end));
   else{
    exit=Math.Min(requestedExit,Math.Max(0,available-Math.Min(requestedEnter,available*.5)));
    end=Math.Min(end,doc.Length-exit);
    exit=Math.Min(requestedExit,Math.Max(0,doc.Length-end));
   }
   enter=Math.Min(requestedEnter,Math.Max(0,end-z.Start));
  }
  static Pose ZoomAt(EditDocument doc,Zoom z,double t,bool reanchor=false) {
   if(t>z.End+(z.ReturnAfterEnd?(z.ExitDuration??z.Transition):0))return null;
   double end,enter,exit;
   ZoomWindow(doc,z,out end,out enter,out exit);
   if(t>end+exit)return null;
   var before=doc.Zooms.FirstOrDefault(other=>ZoomEnabled(doc,other)&&TouchingZooms(doc,other,z));
   double entryOffset=reanchor?0:z.EnterProgressOffset;
   double progress=t<z.Start+enter?ZoomProgress(z,entryOffset+(1-entryOffset)*(t-z.Start)/enter,doc.SpringAt(t)):1;
   if(exit>0&&t>end)
    {
     double remaining=1-ZoomProgress(z,z.ExitProgressOffset+(1-z.ExitProgressOffset)*(t-end)/exit,doc.SpringAt(t));
     return new Pose {Zoom=1+(z.Scale-1)*remaining,X=z.X,Y=z.Y,Framing=remaining,TargetZoom=z,ReturnFocusBoundary=z.Automatic&&z.ReturnAfterEnd?(double?)end:null};
    }
   double start=before==null?1:before.Scale;
   return new Pose {Zoom=start+(z.Scale-start)*progress,Framing=progress,PreviousZoom=before,TargetZoom=z,ReturnFocusBoundary=z.Automatic&&z.ReturnAfterEnd&&exit>0&&t>=end?(double?)end:null,
    X=before==null?z.X:before.X+(z.X-before.X)*progress,
    Y=before==null?z.Y:before.Y+(z.Y-before.Y)*progress};
  }
  internal static double ZoomProgress(Zoom zoom,double time,ImportedSpring spring=null){return EasedProgress(zoom.Easing,zoom.Curve,time,spring);}
  internal static double EasedProgress(string easing,ZoomCurve customCurve,double time,ImportedSpring spring=null){
   if(time<=0||time>=1)return EditDocument.Clamp(time,0,1);
   if(easing=="spring"&&spring!=null&&spring.Valid){
    double m=spring.Mass,k=spring.Stiffness,c=spring.Damping;
    double omega=Math.Sqrt(k/m),zeta=Math.Min(c/(2*Math.Sqrt(k*m)),.9999),wd=omega*Math.Sqrt(1-zeta*zeta);
    Func<double,double> response=s=>1-Math.Exp(-zeta*omega*s)*(Math.Cos(wd*s)+zeta*omega/wd*Math.Sin(wd*s));
    return EditDocument.Clamp(response(time*.72)/response(.72),0,1);
   }
   double x1,x2,y1=0,y2=1;
   switch(easing){
    case "quadratic":x1=.45;x2=.55;break;
    case "cubic":x1=.65;x2=.35;break;
    case "quintic":x1=.82;x2=.18;break;
    case "custom":
     var curve=customCurve??new ZoomCurve();
     x1=curve.X1;x2=curve.X2;y1=curve.Y1;y2=curve.Y2;
     break;
    default:return Ease(time,easing);
   }
   double lo=0,hi=1;
   for(int i=0;i<24;i++){
    double t=(lo+hi)/2;
    if(Bezier(t,x1,x2)<time)lo=t;else hi=t;
   }
   return Bezier((lo+hi)/2,y1,y2);
  }
  static double Bezier(double t,double first,double second){
   double u=1-t;
   return 3*u*u*t*first+3*u*t*t*second+t*t*t;
  }
  internal static Pose VideoAt(EditDocument doc,double t) {
   var pose=new Pose();
   foreach(var z in doc.Zooms){
    if(z.Target!="overlayVideo"||t<z.Start||!ZoomEnabled(doc,z))continue;
    var zoom=ZoomAt(doc,z,t);
    if(zoom==null||zoom.Zoom<pose.Zoom)continue;
    pose.Zoom=zoom.Zoom;pose.X=zoom.X;pose.Y=zoom.Y;
   }
   ClampFocus(pose);
   return pose;
  }
  static void ClampFocus(Pose pose) {
   double half=.5/pose.Zoom;pose.X=EditDocument.Clamp(pose.X,half,1-half);pose.Y=EditDocument.Clamp(pose.Y,half,1-half);
  }
  static string RetainedRecordingIdentity(EditDocument doc,Cut cut){
   return cut.RecordingAssetId!=null?"id:"+cut.RecordingAssetId:"path:"+doc.RecordingPath(cut);
  }
  bool SameRecordingHandoff(Zoom previous,Zoom next){
   int left,right;
   doc.SourceTime(Math.Max(previous.Start,previous.End-1e-7),out left);
   doc.SourceTime(next.Start,out right);
   return String.Equals(RetainedRecordingIdentity(doc,doc.Cuts[left]),
    RetainedRecordingIdentity(doc,doc.Cuts[right]),StringComparison.OrdinalIgnoreCase);
  }
  bool TryAutomaticFocus(Zoom zoom,double time,double? outgoingBoundary,out double x,out double y,out bool anchored){
   x=zoom.X;y=zoom.Y;anchored=false;
   if(follow==null)return false;
   if(outgoingBoundary.HasValue&&!TryOutgoingFocusTime(zoom,outgoingBoundary.Value,out time))return false;
   RetainedAutomaticEntry entry;
   if(retainedEntries.TryGetValue(zoom,out entry)&&time<=entry.FollowUntil+1e-9){
    anchored=true;
    if(entry.Anchor!=null){x=entry.Anchor.X;y=entry.Anchor.Y;}
    return true;
   }
   double fx,fy;
   if(!follow.At(time,out fx,out fy))return false;
   x=fx;y=fy;return true;
  }
  public Pose At(double t) {
   var pose=new Pose();
   foreach(var z in doc.Zooms){if(z.Target=="overlayVideo"||t<z.Start||(z.Automatic&&!doc.Style.AutoZoom))continue;
    RetainedAutomaticEntry entry;
    bool reanchor=retainedEntries.TryGetValue(z,out entry);
    var zoom=ZoomAt(doc,z,t,reanchor);if(zoom==null||zoom.Zoom<pose.Zoom)continue;pose=zoom;
    var before=pose.PreviousZoom;
    double inheritedX,inheritedY;bool inheritedAnchor;
    if(before!=null&&before.Automatic&&before.ReturnAfterEnd&&z.ReturnAfterEnd&&follow!=null&&SameRecordingHandoff(before,z)){
     double beforeEnd,entryDuration,returnDuration;
     ZoomWindow(doc,before,out beforeEnd,out entryDuration,out returnDuration);
     if(TryAutomaticFocus(before,beforeEnd,beforeEnd,out inheritedX,out inheritedY,out inheritedAnchor)){
      double targetX=z.X,targetY=z.Y;bool targetAnchor;
      if(z.Automatic)TryAutomaticFocus(z,t,pose.ReturnFocusBoundary,out targetX,out targetY,out targetAnchor);
      double blend=pose.Framing;
      pose.EvaluatedPreviousX=inheritedX;pose.EvaluatedPreviousY=inheritedY;
      pose.EvaluatedTargetX=targetX;pose.EvaluatedTargetY=targetY;
      pose.HandoffBlend=blend;pose.Framing=1;
      pose.X=inheritedX+(targetX-inheritedX)*blend;pose.Y=inheritedY+(targetY-inheritedY)*blend;
      continue;
     }
    }
    if(z.Automatic&&doc.Style.Follow&&pointers.Count>0){
     double x,y;bool anchored;
     if(!TryAutomaticFocus(z,t,pose.ReturnFocusBoundary,out x,out y,out anchored))continue;
     if(anchored){
      pose.EvaluatedTargetX=x;pose.EvaluatedTargetY=y;
      pose.X=before==null?x:before.X+(x-before.X)*pose.Framing;
      pose.Y=before==null?y:before.Y+(y-before.Y)*pose.Framing;
     }else{pose.X=x;pose.Y=y;}
    }
   }
   if(!doc.Style.ZoomScreenCard&&doc.CropAt(t).Width==1&&doc.CropAt(t).Height==1)ClampFocus(pose);
   pose.Opening=ProjectOpening.At(doc,t,"screen");pose.Opacity*=pose.Opening.Opacity;
   if((doc.OpeningSequence==null||!doc.OpeningSequence.Enabled)&&doc.Style.Opening>0&&t<doc.Style.Opening){double f=EditDocument.Clamp(t/doc.Style.Opening,0,1);f=f*f*(3-2*f);pose.Opacity=f;pose.OpeningScale=.92+.08*f;}
   return pose;
  }
 }
 public class SceneLayout {
  public RectangleF Frame; public RectangleF Video; internal RectangleF ProjectionFrame;
  internal ScreenMotionState MacProjectionPose;
  internal PointF? MacProjectionPivot;
  internal Appearance Decoration;
  internal OpeningSample OpeningTilt;
  internal ScreenProjection ScreenProjector(EditDocument d,double time,int width,int height){
   var pose=MacProjectionPose??ScreenMotionModels.At(d,time);
   if(OpeningTilt.RotationX!=0||OpeningTilt.RotationY!=0){
    pose=(pose??new ScreenMotionState{Perspective=0}).Copy();
    pose.RotationX+=OpeningTilt.RotationX;pose.RotationY+=OpeningTilt.RotationY;
    pose.Perspective=EditDocument.Clamp(pose.Perspective+OpeningTilt.Perspective,0,2);
   }
   return MacProjectionPose==null?new ScreenProjection(ProjectionFrame,pose,width,height):
    new ScreenProjection(Frame,pose,width,height,MacProjectionPivot);
  } public float Radius; public float Header; internal float DeviceContentRadius;
  double sourceLeft,sourceTop,zoom;
  internal double SourceScaleX {get{return Video.Width*zoom/crop.Width;}}
  internal double SourceScaleY {get{return Video.Height*zoom/crop.Height;}}
  CanvasCrop crop=new CanvasCrop();
  bool decodedCrop;
  internal bool ContainsSource(double x,double y){return x>=crop.X&&y>=crop.Y&&x<=crop.X+crop.Width&&y<=crop.Y+crop.Height;}
  internal PointF SourceToContent(double sourceX,double sourceY){
   return new PointF((float)(Video.X+(sourceX-sourceLeft)*SourceScaleX),
    (float)(Video.Y+(sourceY-sourceTop)*SourceScaleY));
  }
  internal PointF ContentToSource(double contentX,double contentY){
   return new PointF((float)(sourceLeft+(contentX-Video.X)/SourceScaleX),
    (float)(sourceTop+(contentY-Video.Y)/SourceScaleY));
  }
  internal RectangleF SourcePixels(int width,int height){
   if(decodedCrop)return new RectangleF((float)((sourceLeft-crop.X)/crop.Width*width),
    (float)((sourceTop-crop.Y)/crop.Height*height),(float)(width/zoom),(float)(height/zoom));
   return new RectangleF((float)(sourceLeft*width),(float)(sourceTop*height),
    (float)(width*crop.Width/zoom),(float)(height*crop.Height/zoom));
  }
  internal static readonly string[] AspectRatios={"适应","16:9","4:3","1:1","9:16","3:4","2.39:1","1:2.39","自定义"};
  public static double Aspect(EditDocument d){
   switch(d.Style.Ratio){
    case "1:1":return 1;
    case "9:16":return 9.0/16;
    case "4:3":return 4.0/3;
    case "3:4":return .75;
    case "2.39:1":return 2.39;
    case "1:2.39":return 1/2.39;
    case "自定义":return EditDocument.Clamp(d.Style.RatioWidth/d.Style.RatioHeight,.1,10);
    case "适应":return d.Width*d.Style.Crop.Width/(d.Height*d.Style.Crop.Height);
    default:return 16.0/9;
   }
  }
  public static int[] OutputSize(EditDocument d,int shortEdge){double ratio=Aspect(d);return ratio>=1?new[]{(int)Math.Round(shortEdge*ratio/2)*2,shortEdge}:new[]{shortEdge,(int)Math.Round(shortEdge/ratio/2)*2};}
  public static SceneLayout Make(EditDocument d,int width,int height,Pose p,double time=0) {
   return Make(d,width,height,p,time,null,false);
  }
  internal static SceneLayout Make(EditDocument d,int width,int height,Pose p,double time,double? stillAspect,bool flatStill) {
   var cut=d.CutAt(time);var recording=d.RecordingSource(cut);
   var canvas=d.CanvasStyleAt(time);
   var decoration=cut.MacSegmentCanvasStyle!=null?canvas:
    cut.InsertedScreenAppearance??(recording==null?canvas:recording.ScreenAppearance??canvas);
   if(flatStill&&cut.MacFlatDefault){
    canvas=canvas.Copy();canvas.Padding=0;canvas.Scale=1;canvas.X=canvas.Y=.5;
   }
   if(flatStill||cut.UsesCover){
    decoration=decoration.Copy();decoration.Frame="none";decoration.Radius=0;decoration.Border=0;decoration.Shadow=0;
   }
   double unit=Math.Min(width,height)/720.0,pad=cut.UsesCover?0:canvas.Padding*unit;
   double availableW=Math.Max(16,width-pad*2),availableH=Math.Max(16,height-pad*2),header=decoration.Frame=="none"||decoration.DeviceFrame?0:(decoration.BrowserFrame?36:24)*unit;
   var scoped=d.ScopedCrop(cut);
   var crop=stillAspect.HasValue?new CanvasCrop():scoped??d.Style.Crop;
   int sourceWidth=scoped!=null&&cut.SourceWidth>0?cut.SourceWidth:d.Width;
   int sourceHeight=scoped!=null&&cut.SourceHeight>0?cut.SourceHeight:d.Height;
   double ratio=stillAspect??(cut.UsesCover?(double)width/height:sourceWidth*crop.Width/(sourceHeight*crop.Height));
   if(header>0){
    double adjustment=decoration.ScreenFrameScale*decoration.ScreenFrameToolbarScale;
    if(decoration.MacFrameGeometry){
     double authoredUnit=Math.Min(width,height)/1080.0;
     header=EditDocument.Clamp(46*authoredUnit*adjustment,4*authoredUnit,
      Math.Max(Math.Min(availableH,availableW/ratio)*.25,4*authoredUnit));
    }else header*=adjustment;
   }
   double h=Math.Min(availableH-header,availableW/ratio),w=h*ratio;
   double bezel=0;
   if(decoration.DeviceFrame){
    double ratioOfShort=(decoration.PhoneFrame?.036:.046)*decoration.ScreenFrameScale, maxOfShort=decoration.PhoneFrame?.08:.09;
    double shortEdge=Math.Min(w,h);
    double reserve=Math.Min(Math.Max(shortEdge*ratioOfShort,2*unit*2/3),shortEdge*maxOfShort);
    h=Math.Min(availableH-2*reserve,(availableW-2*reserve)/ratio);w=h*ratio;
    shortEdge=Math.Min(w,h);
    bezel=Math.Min(Math.Max(shortEdge*ratioOfShort,2*unit*2/3),shortEdge*maxOfShort);
   }
   var mac=ScreenMotionModels.SampleMacLayout(d,time,canvas);
   PointF? macCenter=mac==null?(PointF?)null:mac.ContentCenter(width,height,w,h,decoration.Border*unit,header,bezel);
   double scale=(mac==null?canvas.Scale:mac.Pose.Scale)*p.OpeningScale;w*=scale;h*=scale;header*=scale;bezel*=scale;
   double x=macCenter.HasValue?macCenter.Value.X-w/2:(width-w-2*bezel)*canvas.X+bezel;
   double y=macCenter.HasValue?macCenter.Value.Y-h/2-header:(height-h-header-2*bezel)*canvas.Y+bezel;
   var baseFrame=new RectangleF((float)(x-bezel),(float)(y-bezel),(float)(w+2*bezel),(float)(h+header+2*bezel));
   double radius=decoration.Radius*unit;
   double chromeRadiusUnit=unit*2/3*decoration.ScreenFrameScale*scale;
   bool authoredChrome=header>0&&(decoration.MacFrameGeometry||decoration.ScreenFrameOuterCornerRadius.HasValue);
   if(authoredChrome)radius=(decoration.ScreenFrameOuterCornerRadius??22)*chromeRadiusUnit;
   bool cardZoom=d.Style.ZoomScreenCard;
   if(cardZoom&&p.Zoom>1){
    bool covers=decoration.Frame=="none"&&d.ScreenBase==null&&!d.ScreenMotions.Any(m=>m.Start<=time&&m.End>time)&&
     x<=0&&y<=0&&x+w>=width&&y+h>=height;
    double minX=(width-x)/w,maxX=-x/w,minY=(height-y)/h,maxY=-y/h;
    double tx,ty;
    if(p.PreviousZoom!=null&&p.TargetZoom!=null&&!p.TargetZoom.Automatic){
     var from=p.PreviousZoom;var to=p.TargetZoom;
     double ax=CardOffset(p.EvaluatedPreviousX??from.X,crop.X,crop.Width,from.Scale,1,covers,minX,maxX);
     double ay=CardOffset(p.EvaluatedPreviousY??from.Y,crop.Y,crop.Height,from.Scale,1,covers,minY,maxY);
     tx=ax+(CardOffset(p.EvaluatedTargetX??to.X,crop.X,crop.Width,to.Scale,1,covers,minX,maxX)-ax)*(p.HandoffBlend??p.Framing);
     ty=ay+(CardOffset(p.EvaluatedTargetY??to.Y,crop.Y,crop.Height,to.Scale,1,covers,minY,maxY)-ay)*(p.HandoffBlend??p.Framing);
    }else{
     tx=CardOffset(p.X,crop.X,crop.Width,p.Zoom,p.Framing,covers,minX,maxX);
     ty=CardOffset(p.Y,crop.Y,crop.Height,p.Zoom,p.Framing,covers,minY,maxY);
    }
    x+=w*(.5-p.Zoom*.5+tx);
    y+=(h+header)*(.5-p.Zoom*.5)+h*ty;
    w*=p.Zoom;h*=p.Zoom;header*=p.Zoom;bezel*=p.Zoom;
    radius=covers?0:radius*p.Zoom;
   }
   double deviceRadius=0;
   if(decoration.DeviceFrame){
    double natural=Math.Min(w,h)*(decoration.PhoneFrame?.145:.034);
    double expectedOuter=decoration.PhoneFrame?64:48,expectedInner=decoration.PhoneFrame?40:24;
    deviceRadius=natural*(decoration.ScreenFrameContentCornerRadius??expectedInner)/expectedInner;
    radius=(natural+bezel)*(decoration.ScreenFrameOuterCornerRadius??expectedOuter)/expectedOuter;
   }else if(header>0&&decoration.ScreenFrameContentCornerRadius.HasValue)
    deviceRadius=decoration.ScreenFrameContentCornerRadius.Value*chromeRadiusUnit*(cardZoom?p.Zoom:1);
   if(p.Opening.Moved){
    var moved=p.Opening.Move(new RectangleF((float)(x-bezel),(float)(y-bezel),(float)(w+2*bezel),(float)(h+header+2*bezel)),width,height);
    baseFrame=p.Opening.Move(baseFrame,width,height);
    double entranceScale=p.Opening.Scale;
    bezel*=entranceScale;w*=entranceScale;h*=entranceScale;header*=entranceScale;radius*=entranceScale;deviceRadius*=entranceScale;
    x=moved.X+bezel;y=moved.Y+bezel;
   }
   ScreenMotionState macPose=null;PointF? macPivot=null;
   if(mac!=null){
    macPose=mac.Pose;macPose.Scale=1;
    macPivot=new PointF((float)(x+w*mac.AnchorX),(float)(y+header+h*mac.AnchorY));
   }
   return new SceneLayout {Decoration=decoration,OpeningTilt=p.Opening,MacProjectionPose=macPose,MacProjectionPivot=macPivot,ProjectionFrame=baseFrame,Frame=new RectangleF((float)(x-bezel),(float)(y-bezel),(float)(w+2*bezel),(float)(h+header+2*bezel)),Video=new RectangleF((float)x,(float)(y+header),(float)w,(float)h),Radius=(float)radius,Header=(float)header,DeviceContentRadius=(float)deviceRadius,
    sourceLeft=cardZoom?crop.X:EditDocument.Clamp(p.X-crop.Width*.5/p.Zoom,crop.X,crop.X+crop.Width*(1-1/p.Zoom)),
    sourceTop=cardZoom?crop.Y:EditDocument.Clamp(p.Y-crop.Height*.5/p.Zoom,crop.Y,crop.Y+crop.Height*(1-1/p.Zoom)),
    zoom=cardZoom?1:p.Zoom,crop=crop,decodedCrop=scoped!=null};
  }
  static double CardOffset(double focus,double origin,double span,double scale,double progress,bool covers,double min,double max){
   double local=EditDocument.Clamp((focus-origin)/span,0,1);
   double target=local+(EditDocument.Clamp(local,.3,.7)-local)*progress;
   double translation=target-(.5+scale*(local-.5));
   return covers?EditDocument.Clamp(translation,min-.5-scale*.5,max-.5+scale*.5):translation;
  }
 }
 internal static class CanvasBackgroundPresets {
  static readonly string[] ids={"obsidianGrid","engineeringWhiteGrid","midnightDots","architecturalDots","isometricMesh","cyberDriftGrid","starfieldDots","auroraFluid"};
  static readonly string[] raw={"\u9ed1\u66dc\u77f3\u7f51\u683c","\u5de5\u7a0b\u767d\u7f51\u683c","\u6697\u591c\u661f\u9635","\u5efa\u7b51\u6781\u7b80\u70b9","\u7acb\u4f53\u7b49\u89d2\u7f51","\u8d5b\u535a\u5fae\u6d41\u7f51\u683c","\u661f\u8f89\u6f2b\u6b65\u70b9\u9635","\u6781\u5149\u6d41\u4f53\u661f\u4e91"};
  internal static readonly string[][] Patterns={new[]{"\u6df1\u8272\u7f51\u683c",ids[0]},new[]{"\u6d45\u8272\u7f51\u683c",ids[1]},new[]{"\u6df1\u8272\u70b9\u9635",ids[2]},new[]{"\u6d45\u8272\u70b9\u9635",ids[3]},new[]{"\u7b49\u89d2\u7f51\u683c",ids[4]}};
  internal static readonly string[][] Flows={new[]{"\u6d41\u52a8\u7f51\u683c",ids[5]},new[]{"\u6d41\u52a8\u70b9\u9635",ids[6]},new[]{"\u6d41\u4f53\u6e10\u53d8",ids[7]}};
  static int Index(string value){
   int i=Array.IndexOf(ids,value);
   if(i<0)i=Array.IndexOf(raw,value);
   if(i<0&&value=="\u65cb\u8f6c\u5341\u5b57\u661f\u9635")i=5;
   return i;
  }
  internal static bool Known(string value){return Index(value)>=0;}
  internal static bool Animated(string value){return Index(value)>=5;}
  internal static string Canonical(string value){int i=Index(value);return i<0?value:ids[i];}

  static readonly double[] fractions={.0425,.040,.032,.030,.050};
  static readonly Color[] bases={Color.FromArgb(15,15,15),Color.FromArgb(247,247,247),Color.FromArgb(17,17,17),Color.FromArgb(249,249,249),Color.FromArgb(19,19,19)};
  static readonly Color[] marks={Color.FromArgb(61,61,61),Color.FromArgb(201,201,201),Color.FromArgb(230,194,173,138),Color.FromArgb(191,148,148,148),Color.FromArgb(79,74,66)};
  internal static void Draw(Graphics g,Appearance style,int width,int height,double time){
   int i=Index(style.Background);
   if(i==7){Aurora(g,style,width,height,time);return;}
   int pattern=i==5?0:i==6?2:i;
   g.Clear(bases[pattern]);
   if(style.PatternOpacity<=0)return;
   float step=(float)(Math.Round(Math.Max(9,Math.Min(width,height)*fractions[pattern]*style.PatternScale)*2)/2);
   float dx=(float)(i>=5?(time*step*(i==5?.10:.07))%step:0);
   float dy=(float)(i>=5?-(time*step*(i==5?.065:.04))%step:0);
   Color ink=Color.FromArgb((int)Math.Round(marks[pattern].A*style.PatternOpacity),marks[pattern]);
   if(pattern==2||pattern==3){
    float radius=Math.Max(.8f,step*.026f);
    using(var fill=new SolidBrush(ink))
     for(float y=dy-step/2;y<=height+radius;y+=step)
      for(float x=dx-step/2;x<=width+radius;x+=step)g.FillEllipse(fill,x-radius,y-radius,radius*2,radius*2);
   }else using(var pen=new Pen(ink,Math.Max(.75f,step*.008f))){
    if(pattern==4)
     for(float y=dy-step;y<height;y+=step)
      for(float x=dx-step;x<width;x+=step){
       g.DrawLine(pen,x,y,x+step,y+step);g.DrawLine(pen,x,y+step,x+step,y);
      }
    else{
     for(float x=dx-step;x<=width;x+=step)g.DrawLine(pen,x,0,x,height);
     for(float y=dy-step;y<=height;y+=step)g.DrawLine(pen,0,y,width,y);
    }
   }
  }
  static readonly double[,] auroraPhases={{.19,.27,.56,.82},{.14,.22,.42,.62},{.11,.17,.32,.70}};
  static readonly Color[] auroraColors={Color.FromArgb(20,107,245),Color.FromArgb(20,212,245),Color.FromArgb(230,247,255)};
  static void Aurora(Graphics g,Appearance style,int width,int height,double time){
   using(var fill=new LinearGradientBrush(new Point(0,height),new Point(width,0),Color.FromArgb(6,22,51),Color.FromArgb(4,7,19)))
    g.FillRectangle(fill,0,0,width,height);
   if(style.PatternOpacity<=0)return;
   for(int i=0;i<3;i++){
    double phase=i*2.18;
    float x=(float)(width*(.5+Math.Cos(time*auroraPhases[i,0]+phase)*.36)),
     y=(float)(height*(.5-Math.Sin(time*auroraPhases[i,1]+phase*.73)*.34)),
     radius=(float)(Math.Min(width,height)*auroraPhases[i,2]*style.PatternScale);
    using(var path=new GraphicsPath()){
     path.AddEllipse(x-radius,y-radius,radius*2,radius*2);
     using(var glow=new PathGradientBrush(path)){
      glow.CenterPoint=new PointF(x,y);
      var c=auroraColors[i];double alpha=255*style.PatternOpacity*auroraPhases[i,3];
      glow.InterpolationColors=new ColorBlend{Positions=new[]{0f,.33f,.66f,1f},Colors=new[]{
       Color.FromArgb(0,c),Color.FromArgb((int)(alpha*.14),c),Color.FromArgb((int)(alpha*.60),c),Color.FromArgb((int)alpha,c)}};
      g.FillPath(glow,path);
     }
    }
   }
  }
 }

 static class StudioMedia {
  public static EditDocument Import(string path) {
   using(var p=Media.Start("ffprobe","-v error -show_entries stream=codec_type,width,height,avg_frame_rate:format=duration -of json "+Media.Q(path),true)) {
    var err=p.StandardError.ReadToEndAsync();string text=p.StandardOutput.ReadToEnd();p.WaitForExit();if(p.ExitCode!=0)throw new Exception(err.Result);
    var json=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(text);var streams=(System.Collections.ArrayList)json["streams"];
    var video=streams.Cast<Dictionary<string,object>>().FirstOrDefault(s=>(string)s["codec_type"]=="video");if(video==null)throw new Exception("文件中没有视频轨道。");
    var format=(Dictionary<string,object>)json["format"];double duration=double.Parse(format["duration"].ToString(),CultureInfo.InvariantCulture);
    var d=new EditDocument {Source=Path.GetFullPath(path),Name=Path.GetFileNameWithoutExtension(path),Width=Convert.ToInt32(video["width"]),Height=Convert.ToInt32(video["height"]),Duration=duration,Audio=streams.Cast<Dictionary<string,object>>().Any(s=>(string)s["codec_type"]=="audio")};
    object rate;if(video.TryGetValue("avg_frame_rate",out rate)){var parts=rate.ToString().Split('/');double numerator,denominator;if(parts.Length==2&&double.TryParse(parts[0],NumberStyles.Float,CultureInfo.InvariantCulture,out numerator)&&double.TryParse(parts[1],NumberStyles.Float,CultureInfo.InvariantCulture,out denominator)&&denominator>0&&numerator>0)d.FrameRate=numerator/denominator;}
    d.Style.ZoomScreenCard=true;d.Cuts.Add(new Cut {Start=0,End=duration});return d;
   }
  }
  public static void Run(string args,CancellationToken token) {
   using(var p=Media.Start("ffmpeg",args,false))using(token.Register(()=>{try{p.Kill();}catch{}})) {var errors=p.StandardError.ReadToEndAsync();p.StandardInput.Close();p.WaitForExit();token.ThrowIfCancellationRequested();if(p.ExitCode!=0)throw new Exception(errors.Result);}
  }
  public static byte[] Frame(string path,double time,int width,CancellationToken token=default(CancellationToken),Action<double> timestamp=null,int height=0,int maxDimension=0,CanvasCrop crop=null,Appearance cover=null) {
   string diagnostics=timestamp==null?"-v error":"-v info -copyts -start_at_zero";
   string scale=maxDimension>0
    ? "scale=w='min(iw,"+maxDimension+")':h='min(ih,"+maxDimension+")':force_original_aspect_ratio=decrease"
    : height==0?"scale="+width+":-2":FitRecording(width,height);
   if(cover!=null&&height>0)scale=(crop!=null?CropFilter(crop):"")+CoverRecording(width,height,cover);
   else if(crop!=null)scale=CropFilter(crop)+"scale="+width+":"+height;
   string filter=scale+(timestamp==null?"":",showinfo");
   token.ThrowIfCancellationRequested();using(var p=Media.Start("ffmpeg",diagnostics+" -threads 2 -filter_threads 1 -ss "+Media.N(Math.Max(0,time))+" -i "+Media.Q(path)+" -frames:v 1 -vf "+filter+" -threads 1 -f image2pipe -vcodec png pipe:1",true))using(token.Register(()=>{try{if(!p.HasExited)p.Kill();}catch{}})) {
    var errors=p.StandardError.ReadToEndAsync();using(var ms=new MemoryStream()){
     p.StandardOutput.BaseStream.CopyTo(ms);p.WaitForExit();token.ThrowIfCancellationRequested();
     if(p.ExitCode!=0)throw new Exception(errors.Result);
     if(timestamp!=null){
      var match=System.Text.RegularExpressions.Regex.Match(errors.Result,@"showinfo[^\r\n]*\bn:\s*0\s+pts:\s*(-?\d+)\s+pts_time:\s*([-+\d.eE]+)");
      var baseTime=System.Text.RegularExpressions.Regex.Match(errors.Result,@"showinfo[^\r\n]*time_base:\s*(\d+)/(\d+)");
      long pts,num,den;
      if(match.Success&&baseTime.Success&&long.TryParse(match.Groups[1].Value,out pts)&&
       long.TryParse(baseTime.Groups[1].Value,out num)&&long.TryParse(baseTime.Groups[2].Value,out den)&&den>0)
       timestamp(pts*(double)num/den);
     }
     return ms.ToArray();
    }
   }
  }
  internal static string CropFilter(CanvasCrop crop){
   return "crop=iw*"+Media.N(crop.Width)+":ih*"+Media.N(crop.Height)+":iw*"+Media.N(crop.X)+":ih*"+Media.N(crop.Y)+":exact=1,";
  }
  internal static string FitRecording(int width,int height){
   return "scale="+width+":"+height+":force_original_aspect_ratio=decrease,pad="+width+":"+height+":(ow-iw)/2:(oh-ih)/2,setsar=1";
  }
  internal static string CoverRecording(int width,int height,Appearance style){
   string x=Media.N(EditDocument.Clamp(style.X,0,1)),y=Media.N(EditDocument.Clamp(style.Y,0,1));
   return "scale="+width+":"+height+":force_original_aspect_ratio=increase,crop="+width+":"+height+
    ":'(iw-ow)*"+x+"':'(ih-oh)*"+y+"':exact=1,setsar=1";
  }
  internal static string NormalizeCutVideo(EditDocument doc,Cut cut,int width,int height){
   var crop=doc.ScopedCrop(cut);
   if(cut.UsesCover)return (crop==null?"":CropFilter(crop))+CoverRecording(width,height,cut.MacSegmentCanvasStyle??doc.Style);
   return crop!=null?CropFilter(crop)+"scale="+width+":"+height+",setsar=1":FitRecording(width,height);
  }
  public static string AudioSpan(Cut cut, int input = 0,bool silent=false) {
   if(cut.Black||silent)return "anullsrc=r=48000:cl=stereo:d="+Media.N(cut.Length);
   return "["+input+":a:0]atrim=start="+Media.N(cut.Start)+":end="+Media.N(cut.End)+
    ",asetpts=PTS-STARTPTS"+AudioTempo(cut.Speed)+",apad,atrim=duration="+Media.N(cut.Length);
  }
  internal static string AudioTempo(double speed){
   if(!EditDocument.Finite(speed)||speed<=0)throw new ArgumentException("Invalid audio speed.");
   var chain=new StringBuilder();
   while(speed>2){chain.Append(",atempo=2");speed/=2;}
   while(speed<.5){chain.Append(",atempo=0.5");speed*=2;}
   return chain.Append(",atempo=").Append(Media.N(speed)).ToString();
  }
  internal static string[] RecordingInputs(EditDocument doc) {
   return new[]{doc.Source}.Concat(doc.Cuts.Select(doc.RecordingPath)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  }
  internal static string RecordingInputArguments(string[] inputs) {
   return string.Join(" ",inputs.Select(path=>"-i "+Media.Q(path)));
  }
  internal static int RecordingInputIndex(EditDocument doc,Cut cut,string[] inputs) {
   return Array.FindIndex(inputs,p=>string.Equals(p,doc.RecordingPath(cut),StringComparison.OrdinalIgnoreCase));
  }
  public static string Filter(EditDocument doc,bool audio) {
   var s=new StringBuilder();var tracks=new StringBuilder();
   var inputs=RecordingInputs(doc);
   bool normalize=inputs.Length>1||doc.Cuts.Any(c=>doc.ScopedCrop(c)!=null||c.UsesCover);
   bool hasBlack=doc.Cuts.Any(c=>c.Black||c.OverlayVideoOrigin!=null);
   for(int i=0;i<doc.Cuts.Count;i++){
    var c=doc.Cuts[i];
    int input=RecordingInputIndex(doc,c,inputs);
    if(c.Black||c.OverlayVideoOrigin!=null) s.Append("color=c=black:s="+doc.Width+"x"+doc.Height+":r="+Media.N(doc.FrameRate)+":d="+Media.N(c.Length)+",format=yuv444p,setsar=1");
    else s.Append("["+input+":v]trim=start="+Media.N(c.Start)+":end="+Media.N(c.End)+",setpts=(PTS-STARTPTS)/"+Media.N(c.Speed)+
     (normalize?","+NormalizeCutVideo(doc,c,doc.Width,doc.Height):"")+
     (normalize||hasBlack?",format=yuv444p,setsar=1":""));
    s.Append("[v"+i+"];\n");tracks.Append("[v"+i+"]");
    if(audio){s.Append(AudioSpan(c,input,!doc.RecordingHasAudio(c))+"[a"+i+"];\n");tracks.Append("[a"+i+"]");}
   }
   s.Append(tracks+"concat=n="+doc.Cuts.Count+":v=1:a="+(audio?1:0)+"[video]"+(audio?"[audio]":"")+"\n");return s.ToString();
  }
 }
 static class StudioRenderer {
  sealed class ShadowCache:IDisposable {
   Bitmap layer;RectangleF previous;float radius,unit;double strength,opacity;bool seen;
   public bool Draw(Graphics target,RectangleF frame,float corner,float scale,double shadow,double alpha,int width,int height){bool same=seen&&previous==frame&&radius==corner&&unit==scale&&strength==shadow&&opacity==alpha;if(!same){if(layer!=null){layer.Dispose();layer=null;}previous=frame;radius=corner;unit=scale;strength=shadow;opacity=alpha;seen=true;return false;}if(layer==null){layer=new Bitmap(width,height,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(layer)){g.SmoothingMode=target.SmoothingMode;DrawShadow(g,frame,corner,scale,shadow,alpha);}}target.DrawImageUnscaled(layer,0,0);return true;}
   public void Dispose(){if(layer!=null)layer.Dispose();}
  }
  internal static void DrawShadow(Graphics g,RectangleF frame,float radius,float unit,double shadow,double opacity){for(int i=10;i>=1;i--){var r=frame;float spread=i*unit*1.2f;r.Inflate(spread,spread);r.Y+=5*unit;using(var path=Round(r,radius+spread))using(var b=new SolidBrush(Color.FromArgb((int)(shadow*.13*opacity),0,0,0)))g.FillPath(b,path);}}
  public static GraphicsPath Round(RectangleF r,float radius) {if(radius<.1){var p=new GraphicsPath();p.AddRectangle(r);return p;}return Renderer.Rounded(r,Math.Min(radius,Math.Min(r.Width,r.Height)/2));}
  public static Color ColorOf(string hex){try{return ColorTranslator.FromHtml(hex);}catch{return Color.White;}}
  static void DrawBackground(Graphics g,EditDocument doc,int width,int height,Image wallpaper,double time=0,Appearance scoped=null){
   var a=scoped??doc.Style;if(CanvasBackgroundPresets.Known(a.Background)){CanvasBackgroundPresets.Draw(g,a,width,height,time);return;}g.Clear(ColorOf(a.ColorA));
   if(a.Background=="gradient")using(var brush=new LinearGradientBrush(new Rectangle(0,0,width,height),ColorOf(a.ColorA),ColorOf(a.ColorB),45))g.FillRectangle(brush,0,0,width,height);
   else if(a.Background=="image"&&wallpaper!=null){double s=Math.Max((double)width/wallpaper.Width,(double)height/wallpaper.Height);g.DrawImage(wallpaper,new RectangleF((float)((width-wallpaper.Width*s)/2),(float)((height-wallpaper.Height*s)/2),(float)(wallpaper.Width*s),(float)(wallpaper.Height*s)));}
   if(a.Background=="dots"&&a.PatternOpacity>0){
    float step=(float)(Math.Max(8,width/80f)*a.PatternScale);
    float diameter=(float)(1.2*a.PatternScale);
    using(var dot=new SolidBrush(Color.FromArgb((int)(48*a.PatternOpacity),80,85,88)))
     for(float x=step/2;x<width;x+=step)
      for(float y=step/2;y<height;y+=step)g.FillEllipse(dot,x,y,diameter,diameter);
   }
  }
  static double BackgroundSigma(EditDocument doc,int width,int height){
   return doc.Style.BackgroundBlur*Math.Min(width,height)/1080;
  }
  static void BlurBackground(Graphics graphics,Bitmap canvas,EditDocument doc,int width,int height,Appearance scoped=null){
   double sigma=scoped==null?BackgroundSigma(doc,width,height):scoped.BackgroundBlur*Math.Min(width,height)/1080;
   if(canvas==null||sigma<.2)return;
   graphics.Flush();
   using(var image=canvas.Clone(new Rectangle(0,0,width,height),PixelFormat.Format32bppArgb)){
    EffectRenderer.Gaussian(image,sigma);graphics.DrawImageUnscaled(image,0,0);
   }
  }
  internal sealed class SceneCache:IDisposable {
   readonly Bitmap background;readonly ShadowCache shadow=new ShadowCache();readonly ProjectVideo.Frames videos;
   public SceneCache(EditDocument doc,int width,int height,Image wallpaper,int fps,CancellationToken token){videos=new ProjectVideo.Frames(fps,token);background=new Bitmap(width,height,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(background)){g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.SmoothingMode=SmoothingMode.AntiAlias;DrawBackground(g,doc,width,height,wallpaper);}EffectRenderer.Gaussian(background,BackgroundSigma(doc,width,height));}
   public void Render(Graphics g,Bitmap frame,EditDocument doc,MotionEvaluator motion,double time,int width,int height,Image wallpaper,Bitmap canvas){DrawCore(g,frame,doc,motion,time,width,height,wallpaper,canvas,background,shadow,videos);}
   public void Dispose(){videos.Dispose();shadow.Dispose();background.Dispose();}
  }
  public static void Draw(Graphics g,Bitmap frame,EditDocument doc,MotionEvaluator motion,double time,int width,int height,Image wallpaper,Bitmap canvas=null,CancellationToken token=default(CancellationToken)){
   using(var videos=!doc.HasVideoLayers&&doc.CutAt(time).OverlayVideoOrigin==null&&doc.CanvasStyleAt(time).Background!="video"?null:new ProjectVideo.Frames(doc.FrameRate,token))
    DrawCore(g,frame,doc,motion,time,width,height,wallpaper,canvas,null,null,videos);
  }
  internal static RectangleF FlatMainBounds(EditDocument doc,double time,int width,int height,Cut cut,double sourceAspect,CanvasCrop crop){
   var style=doc.CanvasStyleAt(time);
   double aspect=EditDocument.Clamp(sourceAspect*crop.Width/crop.Height,.001,1000);
   double scale=cut.MacFlatDefault?1:style.Scale,x=cut.MacFlatDefault?.5:style.X,y=cut.MacFlatDefault?.5:style.Y;
   float w=(float)(Math.Max(width,height*aspect)*scale),h=(float)(w/aspect);
   return new RectangleF((float)((width-w)*x),(float)((height-h)*y),w,h);
  }
  internal static void DrawFlatMainSource(Graphics g,Image image,EditDocument doc,double time,int width,int height,
   double sourceAspect,double opacity){
   if(opacity<=.001)return;
   // Only the segment owns a crop. The recording's crop never applies to this source.
   var cut=doc.CutAt(time);
   var crop=cut.InsertedVisualCrop;
   var bounds=FlatMainBounds(doc,time,width,height,cut,sourceAspect,crop);
   var visible=RectangleF.Intersect(bounds,new RectangleF(0,0,width,height));
   if(visible.Width<=0||visible.Height<=0)return;
   // Preserve the cover transform but restrict the temporary alpha surface to the canvas.
   var pixels=new RectangleF((float)(crop.X*image.Width),(float)(crop.Y*image.Height),
    (float)(crop.Width*image.Width),(float)(crop.Height*image.Height));
   CompositeInserted(g,visible,width,height,opacity,null,target=>{
    target.FillRectangle(Brushes.Black,visible);
    target.DrawImage(image,bounds,pixels,GraphicsUnit.Pixel);
   });
  }
  static void CompositeInserted(Graphics g,RectangleF bounds,int width,int height,double alpha,ScreenProjection projection,Action<Graphics> draw){
   if(projection==null&&alpha>=.999){draw(g);return;}
   var local=Rectangle.FromLTRB((int)Math.Floor(bounds.Left)-1,(int)Math.Floor(bounds.Top)-1,
    (int)Math.Ceiling(bounds.Right)+1,(int)Math.Ceiling(bounds.Bottom)+1);
   using(var surface=new Bitmap(local.Width,local.Height,PixelFormat.Format32bppPArgb)){
    using(var paint=Graphics.FromImage(surface)){
     paint.InterpolationMode=g.InterpolationMode;paint.SmoothingMode=g.SmoothingMode;
     paint.TranslateTransform(-local.X,-local.Y);draw(paint);
    }
    using(var warped=projection==null?null:projection.Warp(surface,local,width,height)){
     var source=warped??surface;
     var dest=warped==null?local:new Rectangle(0,0,width,height);
     if(alpha>=.999)g.DrawImageUnscaled(source,dest.X,dest.Y);
     else using(var attrs=new ImageAttributes()){
      attrs.SetColorMatrix(new ColorMatrix {Matrix33=(float)alpha});
      g.DrawImage(source,dest,0,0,source.Width,source.Height,GraphicsUnit.Pixel,attrs);
     }
    }
   }
  }
  internal static SceneLayout InsertedCardLayout(EditDocument doc,double time,int width,int height,Pose pose,
   double? aspect,CanvasCrop crop,bool flatStill=false){
   if(aspect.HasValue&&crop!=null)aspect=EditDocument.Clamp(aspect.Value*crop.Width/crop.Height,.001,1000);
   return SceneLayout.Make(doc,width,height,pose,time,aspect,flatStill);
  }
  internal static ScreenProjection InsertedCardProjection(EditDocument doc,double time,int width,int height,SceneLayout layout){
   // The scoped inserted card is already positioned; project about its own center.
   if(layout.MacProjectionPose==null){
    layout.MacProjectionPose=ScreenMotionModels.At(doc,time).Copy();
    layout.MacProjectionPivot=new PointF(layout.Frame.X+layout.Frame.Width/2,layout.Frame.Y+layout.Frame.Height/2);
   }
   return layout.ScreenProjector(doc,time,width,height);
  }

  internal static void DrawInsertedCard(Graphics g,Image image,EditDocument doc,double time,int width,int height,
   OpeningSample opening,bool still,bool framed,double opacity=1,double? sourceAspect=null,CanvasCrop sourceCrop=null){
   double alpha=opening.Opacity*opacity;
   if(alpha<=.001)return;
   var pose=new Pose {Opening=opening};
   double? aspect=sourceAspect??(still?(double?)image.Width/image.Height:null);
   var layout=InsertedCardLayout(doc,time,width,height,pose,aspect,sourceCrop,still&&!framed);
   var projection=InsertedCardProjection(doc,time,width,height,layout);
   bool identity=projection.Identity(layout.Frame);
   Action<Graphics,RectangleF> content=(target,dest)=>{
    if(!still)target.FillRectangle(Brushes.Black,dest);
    if(sourceCrop!=null)target.DrawImage(image,dest,new RectangleF((float)(sourceCrop.X*image.Width),(float)(sourceCrop.Y*image.Height),
     (float)(sourceCrop.Width*image.Width),(float)(sourceCrop.Height*image.Height)),GraphicsUnit.Pixel);
    else target.DrawImage(image,dest);
   };
   Action<Graphics> paint=target=>{
    if(framed){
     DrawScreen(target,null,doc,null,time,width,height,pose,layout,insertedContent:content);
     DrawScreenForeground(target,doc,time,layout,pose,width,height,true);
    }else content(target,layout.Video);
   };
   var bounds=layout.Frame;
   if(framed){
    float extra=(float)((20+layout.Decoration.Border)*Math.Min(width,height)/720);
    bounds.Inflate(extra,extra);
   }
   CompositeInserted(g,bounds,width,height,alpha,identity?null:projection,paint);
  }
  static void DrawCore(Graphics g,Bitmap frame,EditDocument doc,MotionEvaluator motion,double time,int width,int height,Image wallpaper,Bitmap canvas,Bitmap background,ShadowCache shadowCache,ProjectVideo.Frames videos) {
   if(doc.IsBlack(time)){
    g.Clear(Color.Black);
    int index;doc.SourceTime(time,out index);
    var cut=doc.Cuts[index];
    var card=doc.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id&&m.Start<=time&&time<m.End);
    var sequence=doc.OpeningSequence;
    bool layered=(card!=null||cut.StillImagePath!=null)&&sequence!=null&&sequence.Enabled&&sequence.Included.Contains("screen");
    var opening=layered?ProjectOpening.At(doc,time,"screen"):OpeningSample.Identity;
    if(card!=null||cut.StillImagePath!=null){
     var cardStyle=doc.CanvasStyleAt(time);
     if(cardStyle.Background=="video"){
      if(videos==null||!videos.DrawWallpaper(g,cardStyle.VideoBackgroundPath,time,width,height))g.Clear(ColorOf(cardStyle.ColorA));
      BlurBackground(g,canvas,doc,width,height,cardStyle);
     }else if(background!=null&&Object.ReferenceEquals(cardStyle,doc.Style)&&!CanvasBackgroundPresets.Animated(cardStyle.Background))g.DrawImageUnscaled(background,0,0);
     else {
      bool scopedCard=!Object.ReferenceEquals(cardStyle,doc.Style);
      using(var selected=scopedCard&&cardStyle.Background=="image"&&File.Exists(cardStyle.ImagePath)?Image.FromFile(cardStyle.ImagePath):null)
       DrawBackground(g,doc,width,height,scopedCard?selected:wallpaper,time,cardStyle);
      BlurBackground(g,canvas,doc,width,height,cardStyle);
     }
    }
    if(cut.StillImagePath!=null){
     var origin=cut.OverlayStickerOrigin;
    var still=origin!=null&&!String.IsNullOrEmpty(origin.AnimatedGif)?
     motion.StickerImage(origin,doc.SourceTime(time,out index)):motion.StillImage(cut.StillImagePath);
     var crop=cut.MacSegmentCanvasStyle==null?null:cut.MacSegmentCanvasStyle.Crop;
     if(crop!=null&&crop.X==0&&crop.Y==0&&crop.Width==1&&crop.Height==1)crop=null;
     DrawInsertedCard(g,still,doc,time,width,height,opening,true,cut.StillFramed,sourceCrop:crop);
    }
    bool drawMain=card!=null;
    if(drawMain)ProjectMotion.DrawOne(g,doc,card,time,width,height,opening);
    DrawPlacedVisuals(g,doc,motion,time,width,height,videos,drawMain?card.Id:null);
    return;
   }
   var a=doc.CanvasStyleAt(time);
   bool scoped=!Object.ReferenceEquals(a,doc.Style);
   if(a.Background=="video"){
    if(videos==null||!videos.DrawWallpaper(g,a.VideoBackgroundPath,time,width,height))g.Clear(ColorOf(a.ColorA));
    BlurBackground(g,canvas,doc,width,height,a);
   }else if(scoped||background==null||CanvasBackgroundPresets.Animated(a.Background)){
    using(var selected=scoped&&a.Background=="image"&&File.Exists(a.ImagePath)?Image.FromFile(a.ImagePath):null)
     DrawBackground(g,doc,width,height,scoped?selected:wallpaper,time,a);
    BlurBackground(g,canvas,doc,width,height,a);
   }else g.DrawImageUnscaled(background,0,0);
   var active=doc.CutAt(time);
   if(active.OverlayVideoOrigin!=null){
    var opening=ProjectOpening.At(doc,time,"screen");
    double screenVisibility=1-EffectRenderer.Suppression(doc,time),alpha=opening.Opacity*screenVisibility;
    if(alpha>.001){
     int cutIndex;double sourceTime=doc.SourceTime(time,out cutIndex),aspect;
     var uncut=videos.ReadInsertedMainFrame(doc,active,cutIndex,sourceTime,width,height,out aspect);
     if(active.UsesCover)DrawFlatMainSource(g,uncut,doc,time,width,height,aspect,alpha);
     else DrawInsertedCard(g,uncut,doc,time,width,height,opening,false,true,screenVisibility,aspect,active.InsertedVisualCrop);
    }
    EffectRenderer.Backdrop(g,canvas,doc,time,width,height);
    DrawPlacedVisuals(g,doc,motion,time,width,height,videos);
    return;
   }
   var pose=motion.At(time);pose.Opacity*=1-EffectRenderer.Suppression(doc,time);var layout=SceneLayout.Make(doc,width,height,pose,time);float unit=Math.Min(width,height)/720f;
   var projection=layout.ScreenProjector(doc,time,width,height);
   if(pose.Opacity>.001&&projection.Identity(layout.Frame)){DrawScreen(g,frame,doc,motion,time,width,height,pose,layout,shadowCache);DrawScreenForeground(g,doc,time,layout,pose,width,height);}
   else if(pose.Opacity>.001){var r=layout.Frame;float expansion=(16+(float)layout.Decoration.Border)*unit;r.Inflate(expansion,expansion);var bounds=Rectangle.FromLTRB((int)Math.Floor(r.Left),(int)Math.Floor(r.Top),(int)Math.Ceiling(r.Right),(int)Math.Ceiling(r.Bottom));using(var card=new Bitmap(bounds.Width,bounds.Height,PixelFormat.Format32bppPArgb)){
    using(var cg=Graphics.FromImage(card)){cg.Clear(Color.Transparent);cg.TranslateTransform(-bounds.X,-bounds.Y);cg.InterpolationMode=g.InterpolationMode;cg.SmoothingMode=g.SmoothingMode;DrawScreen(cg,frame,doc,motion,time,width,height,pose,layout);using(var mask=Round(layout.Frame,layout.Radius)){cg.SetClip(mask);DrawScreenForeground(cg,doc,time,layout,pose,width,height);}}
    using(var projected=projection.Warp(card,bounds,width,height))g.DrawImageUnscaled(projected,0,0);
   }
   }
   if(pose.Opacity>.001&&active.OverlayVideoOrigin==null)EffectRenderer.DrawImportedFocus(g,canvas,doc,motion,time,layout,projection,width,height);
   EffectRenderer.Backdrop(g,canvas,doc,time,width,height);DrawPlacedVisuals(g,doc,motion,time,width,height,videos);
  }
  static void DrawPlacedVisuals(Graphics g,EditDocument doc,MotionEvaluator motion,double time,int width,int height,ProjectVideo.Frames videos,string drawnMainHtml=null) {
   double screenZoom=videos!=null&&doc.Zooms.Count>0?motion.At(time).Zoom:1;
   HashSet<string> earlyHtml=null;
   if(doc.MixedLayerOrder==null||doc.MixedLayerOrder.Count==0){
    if(videos!=null)videos.Draw(g,doc,time,width,height,screenZoom:screenZoom);
    EffectRenderer.Stickers(g,doc,motion,time,width,height);
   }else{
    var layers=doc.VisualLayerKeys();
    var ranks=layers.Select((key,i)=>new {key,i}).ToDictionary(item=>item.key,item=>item.i);
    var stickers=doc.Overlays.Where(o=>o.Kind=="sticker"&&o.Contains(time))
     .ToDictionary(o=>"s:"+o.Id);
    int lastOther=Array.FindLastIndex(layers,k=>k[0]!='m');
    var early=doc.MotionClips.Where(m=>ProjectMotion.CanReorder(m)&&m.Start<=time&&time<m.End&&ranks["m:"+m.Id]<lastOther)
     .ToDictionary(m=>"m:"+m.Id);
    earlyHtml=new HashSet<string>(early.Values.Select(m=>m.Id));
    int next=0;
    Action<int> drawLayersBefore=rank=>{
     while(next<rank){
      string key=layers[next++];
      OverlayClip sticker;HtmlMotionClip clip;
      if(stickers.TryGetValue(key,out sticker))EffectRenderer.Sticker(g,sticker,motion,time,width,height,doc);
      else if(early.TryGetValue(key,out clip))ProjectMotion.DrawOne(g,doc,clip,time,width,height);
     }
    };
    if(videos!=null)videos.Draw(g,doc,time,width,height,beforeVideo:v=>drawLayersBefore(ranks["v:"+v.Id]),screenZoom:screenZoom);
    drawLayersBefore(layers.Length);
   }
   if(drawnMainHtml!=null){
    if(earlyHtml==null)earlyHtml=new HashSet<string>();
    earlyHtml.Add(drawnMainHtml);
   }
   ProjectMotion.Draw(g,doc,time,width,height,earlyHtml);
   if(videos!=null)videos.Draw(g,doc,time,width,height,true,screenZoom:screenZoom);
   SubtitleTrack.Draw(g,doc,time,width,height);
  }
  static void DrawScreen(Graphics g,Bitmap frame,EditDocument doc,MotionEvaluator motion,double time,int width,int height,Pose pose,SceneLayout layout,ShadowCache shadowCache=null,Action<Graphics,RectangleF> insertedContent=null) {
   var a=layout.Decoration??doc.Style;float unit=Math.Min(width,height)/720f;
   if(pose.Opacity>.001){
   if(a.Shadow>0&&(shadowCache==null||!shadowCache.Draw(g,layout.Frame,layout.Radius,unit,a.Shadow,pose.Opacity,width,height)))DrawShadow(g,layout.Frame,layout.Radius,unit,a.Shadow,pose.Opacity);
   using(var outline=Round(layout.Frame,layout.Radius)){
    var state=g.Save();g.SetClip(outline);using(var b=new SolidBrush(Color.FromArgb((int)(255*pose.Opacity),a.DeviceFrame?Color.FromArgb(30,30,33):a.DarkFrame?Color.FromArgb(42,43,45):Color.FromArgb(243,243,245))))g.FillRectangle(b,layout.Frame);
    if(a.DeviceFrame){
     float rim=(layout.Video.Left-layout.Frame.Left)*.24f;
     var metal=layout.Frame;metal.Inflate(-rim/2,-rim/2);
     int alpha=(int)(255*pose.Opacity);
     using(var edge=Round(metal,Math.Max(0,layout.Radius-rim/2)))
     using(var pen=new Pen(Color.FromArgb(alpha,135,139,146),Math.Max(.5f,rim)))g.DrawPath(pen,edge);
     if(a.PhoneFrame)DrawDeviceButtons(g,a.DeviceLandscape(layout.Video),layout.Frame,rim,alpha);
    }
    var contentState=g.Save();
    if(a.DeviceFrame||layout.DeviceContentRadius>0)using(var inner=Round(layout.Video,layout.DeviceContentRadius))g.SetClip(inner,CombineMode.Intersect);
    var v=layout.Video;
    if(insertedContent!=null)insertedContent(g,v);
    else {
    var crop=layout.SourcePixels(frame.Width,frame.Height);
    using(var softened=doc.CutAt(time).OverlayVideoOrigin==null?EffectRenderer.ApplyBlur(frame,doc,time):null){var source=softened??frame;if(pose.Opacity<.999){using(var attrs=new ImageAttributes()){var matrix=new ColorMatrix();matrix.Matrix33=(float)pose.Opacity;attrs.SetColorMatrix(matrix);g.DrawImage(source,Rectangle.Round(v),crop.X,crop.Y,crop.Width,crop.Height,GraphicsUnit.Pixel,attrs);}}else g.DrawImage(source,v,crop,GraphicsUnit.Pixel);}
    EffectRenderer.Cursor(g,doc,motion,time,layout,pose,width,height);
    }
    g.Restore(contentState);
    if(layout.Header>0){float chromeUnit=layout.Header/(a.BrowserFrame?36:24);Color[] colors={Color.FromArgb(255,96,86),Color.FromArgb(255,188,46),Color.FromArgb(40,200,64)};for(int i=0;i<3;i++)using(var b=new SolidBrush(Color.FromArgb((int)(255*pose.Opacity),colors[i])))g.FillEllipse(b,layout.Frame.X+(9+10*i)*chromeUnit,layout.Frame.Y+layout.Header/2-3*chromeUnit,6*chromeUnit,6*chromeUnit);
     string title=string.IsNullOrEmpty(a.FrameTitle)?doc.Name:a.FrameTitle;
     using(var font=new Font("Microsoft YaHei UI",8*chromeUnit,GraphicsUnit.Pixel))
     using(var ink=new SolidBrush(Color.FromArgb((int)(255*pose.Opacity),a.DarkFrame?Color.Gainsboro:Color.DimGray)))
     using(var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,
      Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap}){
      var text=new RectangleF(layout.Frame.X+45*chromeUnit,layout.Frame.Y,
       Math.Max(1,layout.Frame.Width-90*chromeUnit),a.BrowserFrame?14*chromeUnit:layout.Header);
      g.DrawString(title,font,ink,text,format);
      if(a.BrowserFrame){
       var address=new RectangleF(text.X,layout.Frame.Y+15*chromeUnit,text.Width,16*chromeUnit);
       using(var path=Round(address,6*chromeUnit))
       using(var fill=new SolidBrush(Color.FromArgb((int)(255*pose.Opacity),a.DarkFrame?Color.FromArgb(62,65,70):Color.White)))
        g.FillPath(fill,path);
       g.DrawString(a.BrowserAddress??"",font,ink,address,format);
      }
     }
    }
    g.Restore(state);
    if(a.Border>0&&a.BorderOpacity>0){
     var color=string.IsNullOrEmpty(a.BorderColor)?Color.FromArgb(100,90,90,95):ColorOf(a.BorderColor);
     using(var pen=new Pen(Color.FromArgb((int)Math.Round(color.A*pose.Opacity*a.BorderOpacity),color),(float)(a.Border*unit*(doc.Style.ZoomScreenCard?pose.Zoom:1))))g.DrawPath(pen,outline);
    }
   }
   }
  }
  static void DrawDeviceButtons(Graphics g,bool landscape,RectangleF outer,float rim,int alpha){
   if(rim<.25f)return;
   var starts=new[]{.175f,.255f,.345f,.270f};
   var lengths=new[]{.037f,.067f,.067f,.115f};
   using(var fill=new SolidBrush(Color.FromArgb(alpha,145,147,151))){
    for(int i=0;i<starts.Length;i++){
     bool leading=i<3;
     var r=landscape?new RectangleF(outer.Left+outer.Width*starts[i],leading?outer.Bottom-rim:outer.Top,outer.Width*lengths[i],rim):
      new RectangleF(leading?outer.Left:outer.Right-rim,outer.Top+outer.Height*starts[i],rim,outer.Height*lengths[i]);
     using(var path=Round(r,rim/2))g.FillPath(fill,path);
    }
   }
  }
  static void DrawScreenForeground(Graphics g,EditDocument doc,double time,SceneLayout layout,Pose pose,int width,int height,bool inserted=false){
   var a=layout.Decoration??doc.Style;
   if(!a.DeviceFrame){if(!inserted)EffectRenderer.Spotlights(g,doc,time,layout,pose,width,height);return;}
   if(pose.Opacity<=.001)return;
   var state=g.Save();
   var v=layout.Video;var outer=layout.Frame;
   float shortEdge=Math.Min(v.Width,v.Height),longEdge=Math.Max(v.Width,v.Height);
   using(var inner=Round(v,layout.DeviceContentRadius))g.SetClip(inner,CombineMode.Intersect);
   if(!inserted)EffectRenderer.Spotlights(g,doc,time,layout,pose,width,height);
   int alpha=(int)(255*pose.Opacity);
   if(a.PhoneFrame&&shortEdge>4&&longEdge/shortEdge>=1.75){
    float length=shortEdge*.32f,thickness=shortEdge*.095f,gap=shortEdge*.028f;
    bool landscape=a.DeviceLandscape(v);
    var island=landscape?new RectangleF(v.Left+gap,v.Top+(v.Height-length)/2,thickness,length):
     new RectangleF(v.Left+(v.Width-length)/2,v.Top+gap,length,thickness);
    using(var path=Round(island,thickness/2))
    using(var fill=new SolidBrush(Color.FromArgb(alpha,0,0,0)))g.FillPath(fill,path);
    float lens=thickness*.40f,lx=landscape?island.Left+island.Width/2:island.Right-thickness/2,
     ly=landscape?island.Top+thickness/2:island.Top+island.Height/2;
    using(var fill=new SolidBrush(Color.FromArgb(alpha,18,20,31)))g.FillEllipse(fill,lx-lens/2,ly-lens/2,lens,lens);
   }
   g.Restore(state);
   if(!a.PhoneFrame){
    float diameter=Math.Max((v.Top-outer.Top)*.26f,1);
    using(var fill=new SolidBrush(Color.FromArgb(alpha,10,13,20)))
     g.FillEllipse(fill,v.Left+(v.Width-diameter)/2,(outer.Top+v.Top-diameter)/2,diameter,diameter);
   }
  }
  internal static string ExportInputRange(double start,double duration){
   return (start>0?"-ss "+Media.N(start)+" ":"")+"-t "+Media.N(duration)+" ";
  }

  public static void Export(EditDocument doc,string output,int height,int fps,Action<double,string> progress,CancellationToken token,Action<string> diagnostics=null,double rangeStart=0,double? rangeEnd=null) {
   doc.RequireRelinkedMedia();
   doc.Validate();
   double stop=rangeEnd??doc.Length;
   if(!EditDocument.Finite(rangeStart)||!EditDocument.Finite(stop)||rangeStart<0||stop<=rangeStart||stop>doc.Length+1e-8)
    throw new ArgumentException("The export interval must be inside the program.");
   double exportLength=Math.Min(stop,doc.Length)-rangeStart;
   bool partial=rangeStart>1e-8||stop<doc.Length-1e-8;if(File.Exists(output))throw new Exception("请选择一个新的导出文件名。");
   var size=doc.ExportDimensions(height);int width=size[0];height=size[1];
   string work=Path.Combine(Path.GetDirectoryName(output),".dogsc-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
   Process decoder=null,encoder=null;
   try {
    string timeline=Path.Combine(work,"timeline.mp4"),filter=Path.Combine(work,"timeline.txt"),result=Path.Combine(work,"result.mp4");
    progress(0,"整理时间线");bool direct=doc.Cuts.Count==1&&!doc.Cuts[0].Black&&doc.Cuts[0].OverlayVideoOrigin==null&&doc.Cuts[0].SourcePath==null&&Math.Abs(doc.Cuts[0].Speed-1)<.000001&&doc.ScopedCrop(doc.Cuts[0])==null;string media=direct?doc.Source:timeline;string selection=direct?ExportInputRange(rangeStart+doc.Cuts[0].Start,exportLength):"";
    string intermediateRange=!direct&&partial?ExportInputRange(rangeStart,exportLength):"";
    if(!direct){File.WriteAllText(filter,StudioMedia.Filter(doc,doc.Audio),new UTF8Encoding(false));StudioMedia.Run("-v error -y "+StudioMedia.RecordingInputArguments(StudioMedia.RecordingInputs(doc))+" -/filter_complex "+Media.Q(filter)+" -map [video] "+(doc.Audio?"-map [audio] -c:a aac ":"")+intermediateRange+"-c:v libx264 -preset ultrafast -crf 16 -pix_fmt yuv420p -r "+fps+" "+Media.Q(timeline),token);}
    bool hasMix=ProjectAudio.HasMix(doc);
    string mix=Path.Combine(work,"program.m4a");
    if(hasMix)ProjectAudio.Render(doc,mix,token,rangeStart,rangeEnd);
    token.ThrowIfCancellationRequested();progress(.1,"渲染画面与运镜");
    int dw=Math.Min(doc.Width,width);dw-=dw%2;int dh=Math.Max(2,(int)Math.Round((double)dw*doc.Height/doc.Width/2)*2);
    decoder=Media.Start("ffmpeg","-v error "+selection+"-i "+Media.Q(media)+" -an -vf "+(direct?"fps="+fps+",":"")+"scale="+dw+":"+dh+" -pix_fmt bgra -f rawvideo pipe:1",true);var decodeError=decoder.StandardError.ReadToEndAsync();
    string videoEncoder=doc.ExportVideoCodec=="hevc"?"libx265 -tag:v hvc1":"libx264";
    int crf=doc.ExportQuality=="compact"?25:doc.ExportQuality=="maximum"?13:18;
    encoder=Media.Start("ffmpeg","-v error -y -f rawvideo -pixel_format bgra -video_size "+width+"x"+height+" -framerate "+fps+" -i pipe:0 "+(hasMix?"-i "+Media.Q(mix)+" ":selection+"-i "+Media.Q(media)+" ")+"-map 0:v "+
     (hasMix?"-map 1:a:0 -c:a copy ":doc.Audio?"-map 1:a:0 -af volume="+Media.N(doc.Style.RecordingGain)+" -c:a aac ":"-an ")+"-c:v "+videoEncoder+" -preset veryfast -crf "+crf+" -pix_fmt yuv420p -t "+Media.N(exportLength)+" -movflags +faststart "+Media.Q(result),false);var encodeError=encoder.StandardError.ReadToEndAsync();
    using(token.Register(()=>{try{decoder.Kill();}catch{}try{encoder.Kill();}catch{}}))
    using(var source=new Bitmap(dw,dh,PixelFormat.Format32bppArgb))using(var canvas=new Bitmap(width,height,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(canvas))
    using(var wall=doc.Style.Background=="image"&&File.Exists(doc.Style.ImagePath)?Image.FromFile(doc.Style.ImagePath):null)
    using(var background=new Bitmap(width,height,PixelFormat.Format32bppArgb))using(var shadowCache=new ShadowCache())
    using(var videos=new ProjectVideo.Frames(fps,token)){
     g.InterpolationMode=InterpolationMode.HighQualityBicubic;g.SmoothingMode=SmoothingMode.AntiAlias;
     using(var bg=Graphics.FromImage(background)){bg.InterpolationMode=g.InterpolationMode;bg.SmoothingMode=g.SmoothingMode;DrawBackground(bg,doc,width,height,wall);}
     var input=new byte[dw*dh*4];var bytes=new byte[width*height*4];int frame=0;long drawTicks=0,writeTicks=0;using(var motion=new MotionEvaluator(doc)){
     while(true){token.ThrowIfCancellationRequested();int filled=0,count;while(filled<input.Length&&(count=decoder.StandardOutput.BaseStream.Read(input,filled,input.Length-filled))>0)filled+=count;
      if(filled==0)break;if(filled!=input.Length)throw new Exception("解码帧不完整。");
      // The intermediate concatenation can round up individual segments; drain its excess frames.
      if(frame/(double)fps>=exportLength-1e-8)continue;
      var data=source.LockBits(new Rectangle(0,0,dw,dh),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);try{Marshal.Copy(input,0,data.Scan0,input.Length);}finally{source.UnlockBits(data);}
      long timeStart=diagnostics==null?0:Stopwatch.GetTimestamp();DrawCore(g,source,doc,motion,rangeStart+frame/(double)fps,width,height,wall,canvas,background,shadowCache,videos);if(diagnostics!=null)drawTicks+=Stopwatch.GetTimestamp()-timeStart;
      data=canvas.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);try{Marshal.Copy(data.Scan0,bytes,0,bytes.Length);}finally{canvas.UnlockBits(data);}
      timeStart=diagnostics==null?0:Stopwatch.GetTimestamp();encoder.StandardInput.BaseStream.Write(bytes,0,bytes.Length);if(diagnostics!=null)writeTicks+=Stopwatch.GetTimestamp()-timeStart;frame++;if(frame%15==0)progress(.1+.88*Math.Min(1,frame/(exportLength*fps)),"渲染画面与运镜");
     }
     encoder.StandardInput.Close();decoder.WaitForExit();encoder.WaitForExit();token.ThrowIfCancellationRequested();
     if(frame==0||decoder.ExitCode!=0||encoder.ExitCode!=0)throw new Exception("导出失败："+decodeError.Result+encodeError.Result);if(diagnostics!=null)diagnostics("Frames: "+frame+"; rendering: "+(drawTicks/(double)Stopwatch.Frequency).ToString("F2")+" seconds; encoder input wait: "+(writeTicks/(double)Stopwatch.Frequency).ToString("F2")+" seconds.");}
    }
    File.Move(result,output);progress(1,"导出完成");
   }catch{token.ThrowIfCancellationRequested();throw;}finally{
    foreach(var p in new[]{decoder,encoder})if(p!=null){try{if(!p.HasExited)p.Kill();p.WaitForExit();}catch{}p.Dispose();}
    // Only delete the unique, explicitly created transaction directory.
    try{if(Directory.Exists(work))Directory.Delete(work,true);}catch{}
   }
  }
 }
}
