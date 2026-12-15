using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DogSC.Windows;

namespace DogSC.Replica {
 public partial class Studio {
  string ParityRevision { get { return mcpSession + ":" + mcpRevision; } }

  bool TryParityMcp(string name, Dictionary<string, object> args, out string result) {
   object response;
   switch (name) {
    case "template_read": response = ReadMotionTemplate(args); break;
    case "media_list":
     response = ListProjectMedia(args);
     break;
    case "project_summary":
     response = ProjectSummary(Doc,position,ParityRevision);
     break;
    case "timeline_get":
     response = TimelineState(Doc);
     break;
    case "timeline_inspect":
     var ids = args.ContainsKey("ids") ? Strings(args, "ids") : null;
     response = InspectTimeline(Doc,ids,ParityRevision);
     break;
    case "pointer_events":
     double from = OptionalNumber(args, "from", 0), to = OptionalNumber(args, "to", Doc.Length);
     Interval(from, to, Doc.Length);
     var kinds = args.ContainsKey("kinds") ? Strings(args, "kinds") : new HashSet<string> {"click"};
     response = new { events = Doc.TimelinePointer().Where(p => p.Visible && p.Time >= from && p.Time <= to &&
      kinds.Contains(p.Click ? "click" : "move")).Select(p => new { t = p.Time, x = p.X, y = p.Y, kind = p.Click ? "click" : "move" }).ToArray() };
     break;
    case "subtitles_get":
     response = CaptionState();
     break;
    case "subtitles_set_from_words":
     CaptionsFromSpeech(args);
     response = CaptionState();
     break;
    case "subtitles_import_srt":
     CommitParity(args, d => ImportSrt(d, LocalPath(args, "path", ".srt", null)));
     response = CaptionState();
     break;
    case "subtitles_export_srt":
     string captionPath = LocalPath(args, "path", ".srt", null);
     WriteSubtitleFile(Doc,captionPath);
     response = new { path = captionPath, count = Doc.Subtitles.Count };
     break;
    case "canvas_snapshot":
     response = ParitySnapshot(args);
     break;
    case "settings_set":
     CommitParity(args, d => PatchSettings(d, Map(args["patch"])));
     response = SettingsState();
     break;
    case "settings_get":
     response = SettingsState();
     break;
    case "app_help":
     response = new { help = "Open a Windows project, then choose 启用 MCP 编辑 from the folder menu. Ctrl+Z undoes an edit and Ctrl+S saves. Use the toolbar export button for MP4." };
     break;
    case "subtitles_style":
     if (!args.Keys.Any(key => key != "revision")) { response = CaptionState(); break; }
     CommitParity(args,d=>PatchSubtitleStyle(d.CaptionStyle,args));
     response = CaptionState();
     break;
    case "subtitles_set":
    case "subtitles_update_text":
     CommitParity(args, d => EditCaptions(d, args, name == "subtitles_set"));
     response = CaptionState();
     break;
    case "timeline_cut":
     response = SpeechCut(args);
     break;
    case "timeline_insert_black":
    case "timeline_remove":
    case "timeline_update":
    case "zoom_add":
    case "motion3d_add":
    case "camera_motion_add":
    case "camera_layout_apply":
    case "highlight_add":
    case "timeline_add_sticker":
     CommitParity(args, d => EditParityTimeline(d, name, args, name=="timeline_update"?NewVideoCameraMode():"pictureInPicture"));
     response = TimelineState(Doc);
     break;
    default:
     result = null;
     return false;
   }
   result = McpPipe.Json().Serialize(response);
   return true;
  }

  static string LocalPath(Dictionary<string, object> args, string key, string extension, string fallback) {
   string path = StringArg(args, key, fallback);
   if (!Path.IsPathRooted(path) || path.StartsWith(@"\\") || !Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Provide an absolute local " + extension + " path.");
   return Path.GetFullPath(path);
  }

  static void WriteSubtitleLanguageFiles(EditDocument doc,string path){
   string translation=Path.ChangeExtension(path,".secondary.srt");
   bool hasSecondary=doc.Subtitles.Any(c=>!String.IsNullOrWhiteSpace(c.Secondary));
   if(String.Equals(path,translation,StringComparison.OrdinalIgnoreCase)&&hasSecondary)
    throw new ArgumentException("Choose a different base name for paired subtitle export.");
   if(File.Exists(path)||hasSecondary&&File.Exists(translation))
    throw new IOException("Choose a new name so neither subtitle file is overwritten.");
   WriteSubtitleFile(doc,path,"primary");
   if(hasSecondary)WriteSubtitleFile(doc,translation,"secondary");
  }
  static void WriteSubtitleFile(EditDocument doc,string path,string language="combined"){
   using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))
   using(var writer=new StreamWriter(stream,new UTF8Encoding(false))){
    int i=0;
    foreach(var cue in doc.Subtitles.OrderBy(c=>c.Start)){
     ++i;
     if(language=="secondary"&&String.IsNullOrWhiteSpace(cue.Secondary))continue;
     writer.WriteLine(i);writer.WriteLine(SrtTime(cue.Start)+" --> "+SrtTime(cue.End));
     writer.WriteLine(language=="secondary"?cue.Secondary:cue.Text);
     if(language=="combined"&&!String.IsNullOrEmpty(cue.Secondary))writer.WriteLine(cue.Secondary);
     writer.WriteLine();
    }
   }
  }

  static string SrtTime(double seconds) {
   var time = TimeSpan.FromMilliseconds(Math.Round(seconds * 1000));
   return ((int)time.TotalHours).ToString("00", CultureInfo.InvariantCulture) +
    time.ToString(@"\:mm\:ss\,fff", CultureInfo.InvariantCulture);
  }

  static double ReadSrtTime(string timestamp) {
   var parts = timestamp.Trim().Replace(',', ':').Split(':');
   int hours, minutes, seconds, ms;
   if (parts.Length != 4 || !int.TryParse(parts[0], out hours) ||
       !int.TryParse(parts[1], out minutes) || !int.TryParse(parts[2], out seconds) ||
       !int.TryParse(parts[3], out ms) || hours < 0 || minutes < 0 || minutes > 59 ||
       seconds < 0 || seconds > 59 || ms < 0 || ms > 999 || parts[3].Length != 3)
    throw new ArgumentException("Invalid SRT timestamp.");
   return hours * 3600.0 + minutes * 60 + seconds + ms / 1000.0;
  }

  static void ImportSrt(EditDocument d, string path) {
   if (!File.Exists(path) || new FileInfo(path).Length > 4 * 1024 * 1024)
    throw new ArgumentException("Choose an existing SRT of at most 4 MB.");
   string text = File.ReadAllText(path, new UTF8Encoding(false, true)).Replace("\r\n", "\n").Replace("\r", "\n").Trim();
   var cues = new List<SubtitleCue>();
   if (text.Length != 0) {
    foreach (string entry in Regex.Split(text, @"\n[ \t]*\n")) {
     var lines = entry.Split('\n');
     int index;
     if (lines.Length < 3 || !int.TryParse(lines[0], out index)) throw new ArgumentException("Invalid SRT cue.");
     var range = lines[1].Split(new[] {"-->"}, StringSplitOptions.None);
     if (range.Length != 2) throw new ArgumentException("Invalid SRT range.");
     cues.Add(new SubtitleCue { Start = ReadSrtTime(range[0]), End = ReadSrtTime(range[1]),
      Text = lines[2], Secondary = string.Join("\n", lines.Skip(3)) });
    }
   }
   d.Subtitles = cues.OrderBy(c => c.Start).ToList();
   SubtitleTrack.Validate(d);
  }

  async Task<string> ExportParityAudio(Dictionary<string, object> args) {
   var doc = EditDocument.Deserialize(Doc.Serialize());
   doc.RequireRelinkedMedia();
   if (!doc.Audio && !ProjectAudio.HasMix(doc)) return McpError("The project has no audio track.");
   string path = LocalPath(args, "path", ".m4a", Path.Combine(Path.GetTempPath(),
    "DogSC-" + Guid.NewGuid().ToString("N") + ".m4a"));
   if (File.Exists(path)) return McpError("Choose a new M4A output file.");
   await Task.Run(() => {
    string temporary = Path.Combine(Path.GetDirectoryName(path), ".dogsc-audio-" + Guid.NewGuid().ToString("N"));
    string media = temporary + ".m4a";
    try {
     ProjectAudio.Render(doc,media,CancellationToken.None);
     File.Move(media, path);
    } finally {
     if (File.Exists(media)) File.Delete(media);
    }
   });
   return McpPipe.Json().Serialize(new { path, duration = doc.Length });
  }

  static readonly string[][] CursorAssetIds={
   new[]{"automatic","system.automatic"},new[]{"arrow","system.arrow"},
   new[]{"hand","system.pointing-hand"},new[]{"crosshair","system.crosshair"},
   new[]{"ibeam","system.ibeam"},new[]{"openHand","system.open-hand"},
   new[]{"closedHand","system.closed-hand"},new[]{"notAllowed","system.not-allowed"},
   new[]{"dot","system.touch-dot"},new[]{"hidden","system.hidden"}
  };

  static VideoClip SettingsCamera(EditDocument doc,string recordingId=null){
   if(recordingId!=null){
    var recording=doc.Recordings.FirstOrDefault(a=>a.Id==recordingId);
    return recording==null?null:recording.Camera;
   }
   var manual=doc.VideoClips.LastOrDefault(clip=>clip.IsCamera);
   if(manual!=null)return manual;
   var sources=doc.Recordings.Where(a=>a.Camera!=null).Take(2).ToArray();
   return sources.Length==1?sources[0].Camera:null;
  }
  static object CameraSettingsValue(VideoClip camera){
   if(camera==null)return null;
   return new {
    position=new {x=camera.X,y=camera.Y},size=camera.Width,roundness=camera.MaskCornerRadius,shape=camera.MaskShape,
    isMirrored=camera.Mirror,isHidden=camera.Hidden,isFullscreen=camera.Fullscreen,contentScale=camera.ContentScale,
    borderWidth=camera.BorderWidth,shadowStrength=camera.ShadowStrength,
    scaleDuringZoom=camera.MacDockedCamera?(double?)camera.MacScaleDuringZoom:null,
    beauty=new{smoothing=camera.BeautySmoothing,whitening=camera.BeautyWhitening},
    contentPosition=new {x=camera.ContentX,y=camera.ContentY}
   };
  }
  static object ExportSettingsValue(EditDocument doc){
   var size=doc.ExportDimensions(doc.ExportShortEdge(doc.ExportResolution));
   return new {frameRate=doc.EffectiveExportFrameRate,resolution=doc.ExportResolution,videoCodec=doc.ExportVideoCodec,
    quality=doc.ExportQuality,outputWidth=size[0],outputHeight=size[1]};
  }
  object SettingsState() {
   var a = Doc.Style;
   var c=Doc.Cursor;
   var camera=SettingsCamera(Doc);
   return new { revision = ParityRevision, canvas = new { ratio=a.Ratio,aspectRatio=a.Ratio,customAspectRatio=new {width=a.RatioWidth,height=a.RatioHeight},background=a.Background,
    padding = a.Padding, radius = a.Radius, shadow = a.Shadow, frame = a.Frame,
    colorA=a.ColorA,colorB=a.ColorB,border=a.Border,scale=a.Scale,x=a.X,y=a.Y,
    crop=new {x=a.Crop.X,y=a.Crop.Y,width=a.Crop.Width,height=a.Crop.Height},
    imagePath=a.ImagePath,videoBackgroundPath=a.VideoBackgroundPath,backgroundBlur=a.BackgroundBlur,patternScale=a.PatternScale,patternOpacity=a.PatternOpacity,borderColor=a.BorderColor,borderWidth=a.Border,insetOpacity=a.BorderOpacity,cornerRadius=a.Radius,
    contentScale=a.Scale,contentPosition=new {x=a.X,y=a.Y},
    screenFrame=a.Frame=="dark"?"windowDark":a.Frame=="window"?"windowLight":a.Frame,
    screenFrameTitle=a.FrameTitle,screenFrameBrowserAddress=a.BrowserAddress,
    screenFrameScale=a.ScreenFrameScale,screenFrameToolbarScale=a.ScreenFrameToolbarScale,
    screenFrameOuterCornerRadius=a.ScreenFrameOuterCornerRadius,screenFrameContentCornerRadius=a.ScreenFrameContentCornerRadius }, audio = new { volume=a.Volume,microphoneVolume=a.Volume,systemVolume=a.SystemVolume,
     isMicrophoneMuted=a.IsMicrophoneMuted,isSystemMuted=a.IsSystemMuted },
    camera=CameraSettingsValue(camera),
    recordingCameras=Doc.Recordings.Where(recording=>recording.Camera!=null).Select(recording=>new {recordingID=recording.Id,name=recording.Name,settings=CameraSettingsValue(recording.Camera)}).ToArray(),
    exportSettings=ExportSettingsValue(Doc),
    motion=new {zoomScreenCard=a.ZoomScreenCard,defaultZoomScale=a.ZoomScale,defaultZoomTransitionDuration=a.ZoomTransition,defaultZoomEasing=a.ZoomEasing,
     screenSpringMass=(Doc.MacDefaultSpring??new ImportedSpring()).Mass,
     screenSpringStiffness=(Doc.MacDefaultSpring??new ImportedSpring()).Stiffness,
     screenSpringDamping=(Doc.MacDefaultSpring??new ImportedSpring()).Damping,
     cursor=Doc.MacDefaultCursorMotion==null?null:Doc.MacDefaultCursorMotion.Mode,
     cursorSpringMass=(Doc.MacDefaultCursorMotion??new ImportedCursorMotion()).Mass,
     cursorSpringStiffness=(Doc.MacDefaultCursorMotion??new ImportedCursorMotion()).Stiffness,
     cursorSpringDamping=(Doc.MacDefaultCursorMotion??new ImportedCursorMotion()).Damping},
    cursorStyle=new {
     assetID=(CursorAssetIds.FirstOrDefault(asset=>asset[0]==c.Asset)??CursorAssetIds[0])[1],
     size=c.Size,hideWhenIdle=c.HideWhenIdle,idleDelay=c.IdleDelay,
     clickEffectStyle=c.ClickEffect,clickColor=c.ClickColor,clickOpacity=c.ClickOpacity,clickScale=c.ClickScale,
     motionTiltStrength=c.TiltStrength,tilt=c.Tilt,pressesOnClick=c.PressesOnClick
    },
    cursor=new {available=Doc.HasPointerEvents,timeOffset=c.TimeOffset,smoothing=c.Smoothing} };
  }

  static void PatchSettings(EditDocument d, Dictionary<string, object> patch) {
   Keys(patch, "canvas", "audio", "cursor", "camera", "cursorStyle", "motion", "exportSettings");
   if(patch.ContainsKey("exportSettings")){
    var export=Map(patch["exportSettings"]);
    Keys(export,"frameRate","resolution","videoCodec","quality");
    if(export.ContainsKey("frameRate")){
     double rate=McpNumber(export,"frameRate");
     if(!EditDocument.ExportFrameRates.Any(fps=>fps==rate))throw new ArgumentException("Use 30, 60 or 90 FPS.");
     d.ExportFrameRate=(int)rate;
    }
    d.ExportResolution=StringArg(export,"resolution",d.ExportResolution);
    if(!EditDocument.ExportResolutions.Contains(d.ExportResolution))throw new ArgumentException("Unsupported export resolution.");
    d.ExportVideoCodec=StringArg(export,"videoCodec",d.ExportVideoCodec);
    d.ExportQuality=StringArg(export,"quality",d.ExportQuality);
    if(!EditDocument.ExportCodecs.Any(choice=>choice[1]==d.ExportVideoCodec))throw new ArgumentException("Use h264 or hevc.");
    if(!EditDocument.ExportQualities.Any(choice=>choice[1]==d.ExportQuality))throw new ArgumentException("Use compact, high or maximum.");
   }
   if(patch.ContainsKey("motion")){
    var motion=Map(patch["motion"]);
    Keys(motion,"defaultZoomScale","defaultZoomTransitionDuration","defaultZoomEasing","zoomScreenCard",
     "screenSpringMass","screenSpringStiffness","screenSpringDamping","cursor","cursorSpringMass","cursorSpringStiffness","cursorSpringDamping");
    if(HasScreenSpringFields(motion))d.MacDefaultSpring=PatchSpring(d.MacDefaultSpring,motion);
    if(HasCursorMotionFields(motion))
     d.MacDefaultCursorMotion=motion.ContainsKey("cursor")&&motion["cursor"]==null?null:ReadMacCursorMotion(motion,d.MacDefaultCursorMotion);
    var style=d.Style;
    style.ZoomScreenCard=SettingFlag(motion,"zoomScreenCard",style.ZoomScreenCard);
    style.ZoomScale=Bounded(motion,"defaultZoomScale",style.ZoomScale,1,4);
    style.ZoomTransition=Bounded(motion,"defaultZoomTransitionDuration",style.ZoomTransition,0,5);
    var easing=StringArg(motion,"defaultZoomEasing",style.ZoomEasing);
    var choice=ZoomEasings.FirstOrDefault(option=>option[0]==easing||option[1]==easing);
    if(choice==null)throw new ArgumentException("Unsupported default zoom easing.");
    style.ZoomEasing=choice[1];
   }
   if(patch.ContainsKey("cursorStyle"))PatchCursorStyle(d.Cursor,Map(patch["cursorStyle"]));
   if(patch.ContainsKey("camera"))PatchCameraSettings(d,Map(patch["camera"]));
   if (patch.ContainsKey("canvas")) {
    var canvas = Map(patch["canvas"]);
    Keys(canvas, "ratio", "aspectRatio", "customAspectRatio", "padding", "radius", "shadow", "background", "colorA", "colorB", "frame", "border", "scale", "x", "y", "imagePath", "videoBackgroundPath", "borderColor", "borderWidth", "insetOpacity", "cornerRadius",
     "contentScale", "contentPosition", "screenFrame", "patternScale", "patternOpacity", "crop", "screenFrameTitle", "screenFrameBrowserAddress",
     "screenFrameScale", "screenFrameToolbarScale", "screenFrameOuterCornerRadius", "screenFrameContentCornerRadius", "backgroundBlur");
    var a = d.Style;
    if(canvas.ContainsKey("crop")){
     var fields=Map(canvas["crop"]);
     Keys(fields,"x","y","width","height");
     var crop=new CanvasCrop{
      X=OptionalNumber(fields,"x",a.Crop.X),Y=OptionalNumber(fields,"y",a.Crop.Y),
      Width=OptionalNumber(fields,"width",a.Crop.Width),Height=OptionalNumber(fields,"height",a.Crop.Height)
     };
     if(!crop.Valid)throw new ArgumentException("Crop must stay inside the source and keep at least 0.02 on each axis.");
     a.Crop=crop;
    }
    string ratio = StringArg(canvas, "ratio", a.Ratio);
    ratio=StringArg(canvas,"aspectRatio",ratio);
    if (!SceneLayout.AspectRatios.Contains(ratio))
     throw new ArgumentException("Unsupported canvas aspect ratio.");
    a.Ratio = ratio;
    if(canvas.ContainsKey("customAspectRatio")){
     var custom=Map(canvas["customAspectRatio"]);
     Keys(custom,"width","height");
     a.RatioWidth=OptionalNumber(custom,"width",a.RatioWidth);
     a.RatioHeight=OptionalNumber(custom,"height",a.RatioHeight);
     if(a.RatioWidth<=0||a.RatioHeight<=0)throw new ArgumentException("Canvas aspect dimensions must be positive.");
    }
    a.Padding = Bounded(canvas, "padding", a.Padding, 0, 180);
    a.PatternScale=Bounded(canvas,"patternScale",a.PatternScale,.4,6);
    a.PatternOpacity=Bounded(canvas,"patternOpacity",a.PatternOpacity,0,1);
    a.BackgroundBlur=Bounded(canvas,"backgroundBlur",a.BackgroundBlur,0,40);
    a.Radius = Bounded(canvas, "radius", a.Radius, 0, 80);
    a.Radius = Bounded(canvas,"cornerRadius",a.Radius,0,80);
    a.Shadow = Bounded(canvas, "shadow", a.Shadow, 0, 60);
    if(canvas.ContainsKey("imagePath")){
     string image=StringArg(canvas,"imagePath");
     if(image.Length>0){
      if(!Path.IsPathRooted(image)||Path.GetPathRoot(image).Length!=3||!File.Exists(image))
       throw new ArgumentException("Provide an existing absolute local background image path.");
      try{using(var decoded=System.Drawing.Image.FromFile(image)){}}
      catch(Exception){throw new ArgumentException("The background image could not be decoded.");}
      a.Background="image";
     }
     a.ImagePath=image;
    }
    if(canvas.ContainsKey("videoBackgroundPath")){
     string path=StringArg(canvas,"videoBackgroundPath");
     if(!string.IsNullOrEmpty(path)){
      if(!Path.IsPathRooted(path)||Path.GetPathRoot(path).Length!=3||!File.Exists(path))
       throw new ArgumentException("Provide an existing absolute local background video path.");
      ProjectVideo.Probe(path);
      a.Background="video";
     }
     a.VideoBackgroundPath=path;
    }
    if(canvas.ContainsKey("background")){
     string background=StringArg(canvas,"background");
     if(!CanvasBackgroundPresets.Known(background)&&!new[]{"solid","gradient","dots","image","video"}.Contains(background))
      throw new ArgumentException("Unsupported canvas background.");
     a.Background=CanvasBackgroundPresets.Canonical(background);
    }
    if(canvas.ContainsKey("frame")){
     string frame=StringArg(canvas,"frame");
     if(!Appearance.IsDeviceFrame(frame)&&!new[]{"none","window","dark","browserLight","browserDark"}.Contains(frame))
      throw new ArgumentException("Unsupported Windows frame style.");
     a.Frame=frame;
    }
    if(a.Background=="image"&&string.IsNullOrEmpty(a.ImagePath))
     throw new ArgumentException("An image background requires imagePath.");
    if(a.Background=="video"&&string.IsNullOrEmpty(a.VideoBackgroundPath))
     throw new ArgumentException("A video background requires videoBackgroundPath.");
    if(canvas.ContainsKey("screenFrame")){
     string frame=StringArg(canvas,"screenFrame");
     if(!Appearance.IsDeviceFrame(frame)&&!new[]{"none","windowLight","windowDark","browserLight","browserDark"}.Contains(frame))
      throw new ArgumentException("Unsupported screenFrame style.");
     a.Frame=frame=="windowLight"?"window":frame=="windowDark"?"dark":frame;
    }
    a.ScreenFrameScale=Bounded(canvas,"screenFrameScale",a.ScreenFrameScale,.6,1.6);
    a.ScreenFrameToolbarScale=Bounded(canvas,"screenFrameToolbarScale",a.ScreenFrameToolbarScale,.65,1.6);
    object frameCorner;
    if(canvas.TryGetValue("screenFrameOuterCornerRadius",out frameCorner))
     a.ScreenFrameOuterCornerRadius=frameCorner==null?(double?)null:Bounded(canvas,"screenFrameOuterCornerRadius",22,0,160);
    if(canvas.TryGetValue("screenFrameContentCornerRadius",out frameCorner))
     a.ScreenFrameContentCornerRadius=frameCorner==null?(double?)null:Bounded(canvas,"screenFrameContentCornerRadius",0,0,160);
    a.FrameTitle=StringArg(canvas,"screenFrameTitle",a.FrameTitle??"");
    a.BrowserAddress=StringArg(canvas,"screenFrameBrowserAddress",a.BrowserAddress??"");
    if(a.FrameTitle.Length>120||a.BrowserAddress.Length>240)throw new ArgumentException("Frame title or address is too long.");
    if(canvas.ContainsKey("borderColor")){
     string color=StringArg(canvas,"borderColor");
     if(color.Length==0)a.BorderColor="";
     else if(!TryInspectorColor(color,out a.BorderColor))
      throw new ArgumentException("Use a hexadecimal color for borderColor.");
    }
    if(canvas.ContainsKey("colorA")&&!TryInspectorColor(StringArg(canvas,"colorA"),out a.ColorA))
     throw new ArgumentException("Use a hexadecimal color for colorA.");
    if(canvas.ContainsKey("colorB")&&!TryInspectorColor(StringArg(canvas,"colorB"),out a.ColorB))
     throw new ArgumentException("Use a hexadecimal color for colorB.");
    a.Border=Bounded(canvas,"border",a.Border,0,8);
    a.Border=Bounded(canvas,"borderWidth",a.Border,0,8);
    a.BorderOpacity=Bounded(canvas,"insetOpacity",a.BorderOpacity,0,1);
    a.Scale=Bounded(canvas,"scale",a.Scale,.5,1.5);
    a.Scale=Bounded(canvas,"contentScale",a.Scale,.5,1.5);
    a.X=Bounded(canvas,"x",a.X,0,1);
    a.Y=Bounded(canvas,"y",a.Y,0,1);
    if(canvas.ContainsKey("contentPosition")){
     var position=Map(canvas["contentPosition"]);
     Keys(position,"x","y");
     a.X=Bounded(position,"x",a.X,0,1);
     a.Y=Bounded(position,"y",a.Y,0,1);
    }
    if(d.ScreenBase!=null&&d.ScreenMotions.Any(m=>m.PostRoll)){
     if(canvas.ContainsKey("scale")||canvas.ContainsKey("contentScale"))d.ScreenBase.Scale=a.Scale;
     if(canvas.ContainsKey("x")||canvas.ContainsKey("contentPosition"))d.ScreenBase.X=a.X;
     if(canvas.ContainsKey("y")||canvas.ContainsKey("contentPosition"))d.ScreenBase.Y=a.Y;
    }
   }
   if (patch.ContainsKey("audio")) {
    var audio = Map(patch["audio"]);
    Keys(audio,"volume","microphoneVolume","systemVolume","isMicrophoneMuted","isSystemMuted");
    var style=d.Style;
    style.Volume=Bounded(audio,"volume",style.Volume,0,1);
    style.Volume=Bounded(audio,"microphoneVolume",style.Volume,0,1);
    style.SystemVolume=Bounded(audio,"systemVolume",style.SystemVolume,0,1);
    style.IsMicrophoneMuted=SettingFlag(audio,"isMicrophoneMuted",style.IsMicrophoneMuted);
    style.IsSystemMuted=SettingFlag(audio,"isSystemMuted",style.IsSystemMuted);
   }
   if(patch.ContainsKey("cursor")){
    var cursor=Map(patch["cursor"]);
    Keys(cursor,"timeOffset","smoothing");
    d.Cursor.TimeOffset=Bounded(cursor,"timeOffset",d.Cursor.TimeOffset,-2,2);
    d.Cursor.Smoothing=Bounded(cursor,"smoothing",d.Cursor.Smoothing,0,1);
   }
  }

  static Dictionary<string,object> SceneCanvasValue(Appearance style){
   return new Dictionary<string,object>{
    {"padding",style.Padding*1.5},{"cornerRadius",style.Radius*1.5},{"shadowStrength",style.Shadow/100},
    {"borderWidth",style.Border*1.5},{"insetOpacity",style.BorderOpacity},{"borderHex",String.IsNullOrWhiteSpace(style.BorderColor)?"#FFFFFF":style.BorderColor},{"contentScale",style.Scale},
    {"contentPosition",new{x=style.X,y=style.Y}},{"patternScale",style.PatternScale},{"patternOpacity",style.PatternOpacity},
    {"backgroundBlur",style.BackgroundBlur},{"screenFrame",style.Frame=="dark"?"windowDark":style.Frame=="window"?"windowLight":style.Frame},
    {"screenFrameTitle",style.FrameTitle??""},{"screenFrameBrowserAddress",style.BrowserAddress??""},{"screenFrameScale",style.ScreenFrameScale},
    {"screenFrameToolbarScale",style.ScreenFrameToolbarScale},{"screenFrameOuterCornerRadius",style.ScreenFrameOuterCornerRadius},
    {"screenFrameContentCornerRadius",style.ScreenFrameContentCornerRadius}
   };
  }

  static object SceneStyleValue(Cut cut){
   var fields=new Dictionary<string,object>();
   if(cut.MacSegmentCanvasStyle!=null){
    var style=cut.MacSegmentCanvasStyle;var canvas=SceneCanvasValue(style);
    if(cut.MacInsertedMedia)canvas["crop"]=CropValue(style.Crop??new CanvasCrop());
    if(CanvasBackgroundPresets.Known(style.Background))canvas["backgroundSource"]=new {kind="pattern",patternPreset=style.Background};
    fields["canvas"]=canvas;
   }
   if(cut.MacSegmentCameraStyle!=null){
    var camera=cut.MacSegmentCameraStyle;
    fields["camera"]=new{shape=camera.MaskShape,size=camera.Width,position=new{x=camera.X,y=camera.Y},
     roundness=camera.MaskCornerRadius*2,isMirrored=camera.Mirror,isHidden=camera.Hidden,isFullscreen=camera.Fullscreen,
     contentScale=camera.ContentScale,contentPosition=new{x=camera.ContentX,y=camera.ContentY},borderWidth=camera.BorderWidth,
     shadowStrength=camera.ShadowStrength,scaleDuringZoom=camera.MacScaleDuringZoom,
     beauty=new{smoothing=camera.BeautySmoothing,whitening=camera.BeautyWhitening}};
   }
   if(cut.MacSegmentCursorStyle!=null)fields["cursor"]=CursorStyleFields(cut.MacSegmentCursorStyle);
   var motion=ClipMotionFields(cut);if(motion!=null)fields["motion"]=motion;
   if(cut.MacScenePresetId!=null)fields["presetID"]=cut.MacScenePresetId;
   if(cut.MacScenePresetName!=null)fields["presetName"]=cut.MacScenePresetName;
   return fields.Count==0?null:fields;
  }

  static Appearance PatchSceneCanvas(Appearance before,Dictionary<string,object> fields,bool inserted=false){
   Keys(fields,"padding","cornerRadius","shadowStrength","borderWidth","borderHex","borderColor","insetOpacity","contentScale","contentPosition",
    "backgroundSource","patternScale","patternOpacity","backgroundBlur","screenFrame","screenFrameTitle","screenFrameBrowserAddress",
    "screenFrameScale","screenFrameToolbarScale","screenFrameOuterCornerRadius","screenFrameContentCornerRadius","crop");
   var style=before.Copy();
   object cropValue;
   if(fields.TryGetValue("crop",out cropValue)){
    if(!inserted)throw new ArgumentException("Use crop or recordingCrop on a recording; sceneStyle.canvas.crop belongs to inserted media.");
    if(cropValue==null)throw new ArgumentException("Crop must be an object; use {x:0,y:0,width:1,height:1} to reset.");
    var crop=Map(cropValue);Keys(crop,"x","y","width","height");
    var current=style.Crop??new CanvasCrop();
    style.Crop=new CanvasCrop{X=OptionalNumber(crop,"x",current.X),Y=OptionalNumber(crop,"y",current.Y),
     Width=OptionalNumber(crop,"width",current.Width),Height=OptionalNumber(crop,"height",current.Height)};
    if(!style.Crop.Valid)throw new ArgumentException("Crop must stay inside the inserted asset.");
   }
   style.Padding=Bounded(fields,"padding",style.Padding*1.5,0,270)/1.5;
   style.Scale=Bounded(fields,"contentScale",style.Scale,.5,1.5);
   style.PatternScale=Bounded(fields,"patternScale",style.PatternScale,.4,6);
   style.PatternOpacity=Bounded(fields,"patternOpacity",style.PatternOpacity,0,1);
   style.BackgroundBlur=Bounded(fields,"backgroundBlur",style.BackgroundBlur,0,40);
   if(fields.ContainsKey("contentPosition")){
    var point=Map(fields["contentPosition"]);Keys(point,"x","y");
    style.X=Bounded(point,"x",style.X,0,1);style.Y=Bounded(point,"y",style.Y,0,1);
   }
   if(fields.ContainsKey("backgroundSource")){
    var source=Map(fields["backgroundSource"]);
    string kind=StringArg(source,"kind");
    if(kind!="pattern"&&kind!="dynamicFlow")throw new ArgumentException("Use a built-in scene background preset.");
    string id=StringArg(source,kind=="pattern"?"patternPreset":"dynamicPreset");
    if(!CanvasBackgroundPresets.Known(id))throw new ArgumentException("Unsupported scene background preset.");
    style.Background=CanvasBackgroundPresets.Canonical(id);
   }
   var frameKeys=new[]{"cornerRadius","shadowStrength","borderWidth","borderHex","borderColor","insetOpacity","screenFrame",
    "screenFrameTitle","screenFrameBrowserAddress","screenFrameScale","screenFrameToolbarScale",
    "screenFrameOuterCornerRadius","screenFrameContentCornerRadius"};
   if(frameKeys.Any(fields.ContainsKey)){
    var decoration=SceneCanvasValue(style);
    foreach(string key in frameKeys)if(fields.ContainsKey(key))decoration[key]=fields[key];
    if(fields.ContainsKey("borderColor")&&!fields.ContainsKey("borderHex"))decoration["borderHex"]=fields["borderColor"];
    if(decoration["screenFrameOuterCornerRadius"]==null)style.ScreenFrameOuterCornerRadius=null;
    if(decoration["screenFrameContentCornerRadius"]==null)style.ScreenFrameContentCornerRadius=null;
    ReadMacScreenDecoration(style,decoration);
   }
   return style;
  }

  static void PatchRecordingScene(EditDocument d,Cut cut,object raw){
   var motion=d.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
   bool inserted=cut.StillImagePath!=null||motion!=null;
   if(cut.Black&&!inserted)throw new ArgumentException("Select a recording or inserted media clip for its scene style.");
   if(raw==null){
    cut.MacSegmentCanvasStyle=null;cut.MacSegmentCameraStyle=null;cut.MacSegmentCursorStyle=null;
    cut.MacSegmentSpring=null;cut.MacSegmentCursorMotion=null;cut.MacScenePresetId=null;cut.MacScenePresetName=null;return;
   }
   var scene=Map(raw);Keys(scene,"canvas","camera","cursor","motion","presetID","presetName");
   object value;bool modifiesInsertCrop=false;
   if(scene.TryGetValue("canvas",out value)){
    var canvas=value==null?null:Map(value);
    modifiesInsertCrop=canvas!=null&&canvas.ContainsKey("crop")&&cut.MacInsertedMedia;
    var basis=cut.MacSegmentCanvasStyle??d.Style;
    if(modifiesInsertCrop&&cut.MacSegmentCanvasStyle==null){
     basis=basis.Copy();basis.Crop=new CanvasCrop();
     if(cut.InsertedScreenAppearance!=null){
      var a=cut.InsertedScreenAppearance;
      basis.Radius=a.Radius;basis.Shadow=a.Shadow;basis.Border=a.Border;basis.BorderOpacity=a.BorderOpacity;basis.BorderColor=a.BorderColor;
      basis.Frame=a.Frame;basis.FrameTitle=a.FrameTitle;basis.BrowserAddress=a.BrowserAddress;basis.MacFrameGeometry=a.MacFrameGeometry;
      basis.ScreenFrameScale=a.ScreenFrameScale;basis.ScreenFrameToolbarScale=a.ScreenFrameToolbarScale;
      basis.ScreenFrameOuterCornerRadius=a.ScreenFrameOuterCornerRadius;basis.ScreenFrameContentCornerRadius=a.ScreenFrameContentCornerRadius;
     }
     if(cut.StillImagePath!=null?!cut.StillFramed:motion!=null?!motion.Framed:cut.UsesCover){
      basis.Scale=1;basis.X=basis.Y=.5;
      if(cut.StillImagePath!=null)basis.Padding=0;
     }
    }
    cut.MacSegmentCanvasStyle=canvas==null?null:PatchSceneCanvas(basis,canvas,cut.MacInsertedMedia);
   }
   if(scene.TryGetValue("camera",out value)){
    if(value==null)cut.MacSegmentCameraStyle=null;
    else{
     var effective=ProjectVideo.CameraForCut(d,cut)??cut.MacSegmentCameraStyle??SettingsCamera(d)??new VideoClip{IsCamera=true,MacDockedCamera=true};
     var target=new VideoClip{IsCamera=true,MacDockedCamera=true}.WithMacAppearance(effective);
     target.MacDockedCamera=true;
     var camera=new Dictionary<string,object>(Map(value));
     if(camera.ContainsKey("roundness"))camera["roundness"]=Bounded(camera,"roundness",target.MaskCornerRadius*2,0,1)*.5;
     PatchCameraAppearance(d,target,camera);cut.MacSegmentCameraStyle=target;
    }
   }
   if(scene.TryGetValue("cursor",out value)){
    if(value==null)cut.MacSegmentCursorStyle=null;
    else{
     var json=EditDocument.Serializer();
     var target=json.Deserialize<CursorSettings>(json.Serialize(cut.MacSegmentCursorStyle??d.Cursor));
     PatchCursorStyle(target,Map(value));cut.MacSegmentCursorStyle=target;
    }
   }
   if(scene.TryGetValue("motion",out value))PatchRecordingMotion(d,cut,value,false);
   if(scene.TryGetValue("presetID",out value))cut.MacScenePresetId=value==null?null:StringArg(scene,"presetID");
   if(scene.TryGetValue("presetName",out value))cut.MacScenePresetName=value==null?null:StringArg(scene,"presetName");
   if(!modifiesInsertCrop){
    if(cut.StillImagePath!=null)cut.StillFramed=true;
    if(motion!=null)motion.Framed=true;
   }
  }
  static void PatchRecordingMotion(EditDocument d,Cut cut,object value,bool requiresPointer=true){
   if(value==null){cut.MacSegmentSpring=null;cut.MacSegmentCursorMotion=null;return;}
   var fields=Map(value);
   Keys(fields,"screenSpringMass","screenSpringStiffness","screenSpringDamping","cursor","cursorSpringMass","cursorSpringStiffness","cursorSpringDamping");
   if(HasScreenSpringFields(fields))cut.MacSegmentSpring=PatchSpring(cut.MacSegmentSpring??d.MacDefaultSpring,fields);
   if(HasCursorMotionFields(fields)){
    if(requiresPointer&&!d.EditableCursorAt(cut))throw new ArgumentException("Select a recording clip with an independent cursor.");
    cut.MacSegmentCursorMotion=fields.ContainsKey("cursor")&&fields["cursor"]==null?null:
     ReadMacCursorMotion(fields,cut.MacSegmentCursorMotion??d.MacDefaultCursorMotion);
   }
  }

  static object CursorStyleFields(CursorSettings style){
   if(style==null)return null;
   return new {
    assetID=(CursorAssetIds.FirstOrDefault(pair=>pair[0]==style.Asset)??CursorAssetIds[0])[1],
    size=style.Size,hideWhenIdle=style.HideWhenIdle,idleDelay=style.IdleDelay,
    clickEffectStyle=style.ClickEffect,clickColor=style.ClickColor,clickOpacity=style.ClickOpacity,clickScale=style.ClickScale,
    motionTiltStrength=style.TiltStrength,tilt=style.Tilt,pressesOnClick=style.PressesOnClick
   };
  }

  static void PatchCursorStyle(CursorSettings cursor,Dictionary<string,object> fields){
   Keys(fields,"assetID","size","hideWhenIdle","idleDelay","clickEffectStyle","clickColor","clickOpacity",
    "clickScale","motionTiltStrength","tilt","pressesOnClick");
   if(fields.ContainsKey("assetID")){
    string id=StringArg(fields,"assetID");
    var asset=CursorAssetIds.FirstOrDefault(pair=>pair[1]==id);
    if(asset==null)throw new ArgumentException("Unsupported cursor asset ID.");
    cursor.Asset=asset[0];
   }
   cursor.Size=Bounded(fields,"size",cursor.Size,.25,6);
   cursor.HideWhenIdle=SettingFlag(fields,"hideWhenIdle",cursor.HideWhenIdle);
   cursor.IdleDelay=Bounded(fields,"idleDelay",cursor.IdleDelay,.2,8);
   string effect=StringArg(fields,"clickEffectStyle",cursor.ClickEffect);
   if(!new[]{"ripple","glow","pulse","burst","none"}.Contains(effect))
    throw new ArgumentException("Unsupported cursor click effect.");
   cursor.ClickEffect=effect;
   object color;
   if(fields.TryGetValue("clickColor",out color)){
    if(color==null)cursor.ClickColor=new CursorSettings().ClickColor;
    else if(!(color is string)||!TryInspectorColor((string)color,out cursor.ClickColor))
     throw new ArgumentException("Use a hexadecimal color for clickColor.");
   }
   cursor.ClickOpacity=Bounded(fields,"clickOpacity",cursor.ClickOpacity,0,1);
   cursor.ClickScale=Bounded(fields,"clickScale",cursor.ClickScale,.4,3);
   cursor.TiltStrength=Bounded(fields,"motionTiltStrength",cursor.TiltStrength,2,4);
   cursor.Tilt=SettingFlag(fields,"tilt",cursor.Tilt);
   cursor.PressesOnClick=SettingFlag(fields,"pressesOnClick",cursor.PressesOnClick);
  }

  static void PatchCameraSettings(EditDocument d,Dictionary<string,object> fields){
   var camera=SettingsCamera(d,fields.ContainsKey("recordingID")?StringArg(fields,"recordingID"):null);
   if(camera==null)throw new ArgumentException("No unambiguous camera selected; use recordingID for an imported recording camera.");
   PatchCameraAppearance(d,camera,fields,true);
  }

  static void PatchCameraAppearance(EditDocument d,VideoClip camera,Dictionary<string,object> fields,bool global=false){
   Keys(fields,"position","size","roundness","shape","isMirrored","isHidden","isFullscreen","contentScale","contentPosition",
    "borderWidth","shadowStrength","recordingID","scaleDuringZoom","beauty");
   if(!global&&fields.ContainsKey("recordingID"))throw new ArgumentException("Use the selected clip to specify its recording camera.");
   if(fields.ContainsKey("scaleDuringZoom")){
    if(!camera.MacDockedCamera)throw new ArgumentException("scaleDuringZoom applies to a Mac-style recording camera.");
    camera.MacScaleDuringZoom=Bounded(fields,"scaleDuringZoom",camera.MacScaleDuringZoom,.1,2);
   }
   var patch=new Dictionary<string,object>();
   foreach(var pair in new[]{new[]{"size","width"},new[]{"roundness","maskCornerRadius"},new[]{"shape","maskShape"},
    new[]{"isMirrored","mirror"},new[]{"contentScale","contentScale"},new[]{"contentPosition","contentPosition"}}){
    if(fields.ContainsKey(pair[0]))patch[pair[1]]=fields[pair[0]];
   }
   if(fields.ContainsKey("position")){
    var position=Map(fields["position"]);
    Keys(position,"x","y");
    foreach(var axis in position)patch[axis.Key]=axis.Value;
   }
   camera.Hidden=SettingFlag(fields,"isHidden",camera.Hidden);
   camera.Fullscreen=SettingFlag(fields,"isFullscreen",camera.Fullscreen);
   camera.BorderWidth=Bounded(fields,"borderWidth",camera.BorderWidth,0,18);
   camera.ShadowStrength=Bounded(fields,"shadowStrength",camera.ShadowStrength,0,1);
   if(fields.ContainsKey("beauty")){
    var effect=Map(fields["beauty"]);Keys(effect,"smoothing","whitening");
    camera.BeautySmoothing=Bounded(effect,"smoothing",camera.BeautySmoothing,0,1);
    camera.BeautyWhitening=Bounded(effect,"whitening",camera.BeautyWhitening,0,1);
   }
   PatchVideo(d,camera,patch);
  }

  static ImportedSpring PatchSpring(ImportedSpring baseline,Dictionary<string,object> fields){
   baseline=baseline??new ImportedSpring();
   return new ImportedSpring{Mass=Bounded(fields,"screenSpringMass",baseline.Mass,.1,1000),
    Stiffness=Bounded(fields,"screenSpringStiffness",baseline.Stiffness,.1,1000),
    Damping=Bounded(fields,"screenSpringDamping",baseline.Damping,.1,1000)};
  }
  static bool HasScreenSpringFields(Dictionary<string,object> fields){
   return fields.ContainsKey("screenSpringMass")||fields.ContainsKey("screenSpringStiffness")||fields.ContainsKey("screenSpringDamping");
  }
  static bool HasCursorMotionFields(Dictionary<string,object> fields){
   return fields.ContainsKey("cursor")||fields.ContainsKey("cursorSpringMass")||fields.ContainsKey("cursorSpringStiffness")||fields.ContainsKey("cursorSpringDamping");
  }
  static object ClipMotionFields(Cut cut){
   if(cut.MacSegmentSpring==null&&cut.MacSegmentCursorMotion==null)return null;
   var fields=new Dictionary<string,object>();
   var spring=cut.MacSegmentSpring;
   if(spring!=null){
    fields["screenSpringMass"]=spring.Mass;fields["screenSpringStiffness"]=spring.Stiffness;fields["screenSpringDamping"]=spring.Damping;
   }
   var cursor=cut.MacSegmentCursorMotion;
   if(cursor!=null){
    fields["cursor"]=cursor.Mode;fields["cursorSpringMass"]=cursor.Mass;
    fields["cursorSpringStiffness"]=cursor.Stiffness;fields["cursorSpringDamping"]=cursor.Damping;
   }
   return fields;
  }

  static SegmentAudioMix PatchSegmentAudio(SegmentAudioMix before,Dictionary<string,object> fields){
   Keys(fields,"systemVolume","microphoneVolume","isSystemMuted","isMicrophoneMuted");
   var current=before??new SegmentAudioMix();
   Func<string,double?,double?> number=(key,old)=>{
    object raw;if(!fields.TryGetValue(key,out raw))return old;
    return raw==null?(double?)null:Bounded(fields,key,0,0,1);
   };
   Func<string,bool?,bool?> flag=(key,old)=>{
    object raw;if(!fields.TryGetValue(key,out raw))return old;
    return raw==null?(bool?)null:SettingFlag(fields,key,false);
   };
   var result=new SegmentAudioMix{SystemVolume=number("systemVolume",current.SystemVolume),
    MicrophoneVolume=number("microphoneVolume",current.MicrophoneVolume),
    IsSystemMuted=flag("isSystemMuted",current.IsSystemMuted),IsMicrophoneMuted=flag("isMicrophoneMuted",current.IsMicrophoneMuted)};
   return result.Empty?null:result;
  }

  static object SegmentAudioValue(SegmentAudioMix mix){
   return mix==null?null:new {systemVolume=mix.SystemVolume,microphoneVolume=mix.MicrophoneVolume,
    isSystemMuted=mix.IsSystemMuted,isMicrophoneMuted=mix.IsMicrophoneMuted};
  }

  static bool SettingFlag(Dictionary<string,object> fields,string key,bool fallback){
   object value;
   if(!fields.TryGetValue(key,out value))return fallback;
   if(!(value is bool))throw new ArgumentException(key+" must be true or false.");
   return (bool)value;
  }

  object ParitySnapshot(Dictionary<string, object> args) {
   double requestedTime = Bounded(args, "time", position, 0, Doc.Length);
   double time=Math.Min(requestedTime,Math.Max(0,Doc.Length-1e-6));
   string view = StringArg(args, "view", "canvas");
   if (view != "canvas" && view != "source") throw new ArgumentException("Use canvas or source.");
   int limit = (int)Bounded(args, "maxDimension", 1280, 64, 8192);
   int clip;
   double sourceTime = Doc.SourceTime(time, out clip);
   bool black = Doc.Cuts[clip].Black;
   string sourcePath=black?null:Doc.RecordingPath(Doc.Cuts[clip]);
   int frameWidth=Math.Max(2,(int)Math.Floor(Doc.Width*Math.Min(1,limit/(double)Math.Max(Doc.Width,Doc.Height))));
   double? decodedSourceTime=null;
   var scopedCrop=view=="canvas"?Doc.ScopedCrop(Doc.Cuts[clip]):null;
   int frameHeight=view=="canvas"&&(Doc.Cuts[clip].SourcePath!=null||scopedCrop!=null)?
    Math.Max(2,(int)Math.Round(frameWidth*(double)Doc.Height/Doc.Width)):0;
   var frame = black ? null : StudioMedia.Frame(sourcePath, sourceTime, frameWidth,
    timestamp:decoded=>decodedSourceTime=decoded,height:frameHeight,maxDimension:view=="source"?limit:0,crop:scopedCrop);
   string path = Path.Combine(Path.GetTempPath(), "DogSC-" + Guid.NewGuid().ToString("N") + ".png");
   using (var bytes = frame == null ? null : new MemoryStream(frame))
   using (var bitmap = frame == null ? NewBlackFrame(Doc,limit) : new System.Drawing.Bitmap(bytes)) {
    if (view == "source") {
     bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
     return new { path,view,requestedTime,time,sourcePath,sourceTime,decodedSourceTime,revision=ParityRevision,projectChangedDuringRead=false,
      segmentId=Doc.Cuts[clip].Id,clipId=Doc.Cuts[clip].Id,width=bitmap.Width,height=bitmap.Height,
      geometry=new {canvasWidth=bitmap.Width,canvasHeight=bitmap.Height,coordinates="Uncropped source pixels, top-left origin."} };
    }
    double ratio = SceneLayout.Aspect(Doc);
    int width = Math.Max(2, (int)Math.Round(limit * Math.Min(1, ratio)));
    int height = Math.Max(2, (int)Math.Round(limit * Math.Min(1, 1 / ratio)));
    var image = Compose(bitmap, Doc, time, new System.Drawing.Size(width, height));
    var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
    encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
    using (var output = File.Create(path)) encoder.Save(output);
    System.Drawing.RectangleF? caption;
    using(var measure=new System.Drawing.Bitmap(1,1))
    using(var graphics=System.Drawing.Graphics.FromImage(measure))
     caption=SubtitleTrack.Draw(graphics,Doc,time,width,height,false);
    var cue=Doc.Subtitles.FirstOrDefault(item=>time>=item.Start&&time<item.End);
    var camera=ProjectVideo.CameraBounds(Doc,time,width,height);
    using(var motion=new MotionEvaluator(Doc)) {
     var layout=SceneLayout.Make(Doc,width,height,motion.At(time),time);
     var projection=new ScreenProjection(layout.ProjectionFrame,ScreenMotionModels.At(Doc,time),width,height);
     return new {path,view,requestedTime,time,sourcePath,sourceTime,decodedSourceTime,revision=ParityRevision,projectChangedDuringRead=false,
      segmentId=Doc.Cuts[clip].Id,clipId=Doc.Cuts[clip].Id,width,height,
      geometry=new {canvasWidth=width,canvasHeight=height,
       screenQuad=black?null:SnapshotQuad(projection,layout.Frame),contentQuad=black?null:SnapshotQuad(projection,layout.Video),
       coordinates="Snapshot canvas pixels, top-left origin."},
      subtitleRestingRect=caption.HasValue?new {x=caption.Value.X,y=caption.Value.Y,width=caption.Value.Width,height=caption.Value.Height}:null,
      cameraRect=camera.HasValue?new {x=camera.Value.X,y=camera.Value.Y,width=camera.Value.Width,height=camera.Value.Height}:null,
      subtitleCueId=cue==null?null:cue.Id};
    }
   }
  }

  static object[] SnapshotQuad(ScreenProjection projection,System.Drawing.RectangleF rect) {
   return new[]{projection.Project(rect.Left,rect.Top),projection.Project(rect.Right,rect.Top),
     projection.Project(rect.Right,rect.Bottom),projection.Project(rect.Left,rect.Bottom)}
    .Select(p=>(object)new {x=p.X,y=p.Y}).ToArray();
  }

  static System.Drawing.Bitmap NewBlackFrame(EditDocument doc,int limit) {
   double scale = Math.Min(1,limit/(double)Math.Max(doc.Width,doc.Height));
   var frame = new System.Drawing.Bitmap(Math.Max(2,(int)(doc.Width*scale)),Math.Max(2,(int)(doc.Height*scale)));
   using(var graphics=System.Drawing.Graphics.FromImage(frame))graphics.Clear(System.Drawing.Color.Black);
   return frame;
  }

  sealed class TimelineObject {
   public string id { get; set; }
   public string kind { get; set; }
   public object value { get; set; }
  }

  async Task<string> AddTimelineRecording(Dictionary<string,object> args){
   string revision=StringArg(args,"revision");
   if(revision!=ParityRevision)throw new ArgumentException("The project changed. Read the timeline before retrying.");
   string path=StringArg(args,"path");
   if(!Path.IsPathRooted(path)||path.StartsWith(@"\\")||!File.Exists(path))
    throw new ArgumentException("Choose an existing local recording.");
   double at=Bounded(args,"start",Doc.Length,0,Doc.Length);
   var media=await Task.Run(()=>StudioMedia.Import(path));
   if(mcpPipe==null||revision!=ParityRevision||McpEditorBusy())
    throw new ArgumentException("The project changed or the editor is busy. Read the timeline before retrying.");
   var added=CreateRecordingCut(media);
   CommitParity(args,d=>{
    var placeholder=InsertBlack(d,at,added.Length);
    d.Cuts[d.Cuts.IndexOf(placeholder)]=added;
   });
   LoadThumbnails();
   return McpPipe.Json().Serialize(new {id=added.Id,revision=ParityRevision,timeline=TimelineState(Doc)});
  }

  static readonly string[] MediaDecorationKeys={"cornerRadius","borderWidth","borderColor","shadowStrength","insetOpacity","screenFrame",
   "screenFrameScale","screenFrameToolbarScale","screenFrameOuterCornerRadius","screenFrameContentCornerRadius",
   "screenFrameTitle","screenFrameBrowserAddress"};

  static object MediaDecorationValue(Appearance style){
   if(style==null)return null;
   var data=SceneCanvasValue(style);
   data["borderColor"]=data["borderHex"];
   return MediaDecorationKeys.ToDictionary(key=>key,key=>data[key]);
  }

  static void PatchMediaDecoration(Cut cut,Dictionary<string,object> fields){
   object raw;
   if(!fields.TryGetValue("screenAppearance",out raw))return;
   if(raw==null){cut.InsertedScreenAppearance=null;return;}
   var patch=Map(raw);Keys(patch,MediaDecorationKeys);
   var appearance=cut.InsertedScreenAppearance==null?new Appearance():cut.InsertedScreenAppearance.Copy();
   var values=(Dictionary<string,object>)MediaDecorationValue(cut.InsertedScreenAppearance);
   if(values==null)values=new Dictionary<string,object>();
   foreach(var pair in patch)values[pair.Key]=pair.Value;
   if(values.ContainsKey("screenFrameOuterCornerRadius")&&values["screenFrameOuterCornerRadius"]==null)appearance.ScreenFrameOuterCornerRadius=null;
   if(values.ContainsKey("screenFrameContentCornerRadius")&&values["screenFrameContentCornerRadius"]==null)appearance.ScreenFrameContentCornerRadius=null;
   ReadMacScreenDecoration(appearance,values);
   cut.InsertedScreenAppearance=appearance;
  }

  static object MainMediaValue(EditDocument d,Cut cut){
   var motion=d.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
   if(motion!=null)return new{kind="html",path=motion.TemplatePath,name=motion.Name,fileDuration=motion.SourceDuration,
    usesFrameStyle=motion.Framed,sourceAspectRatio=motion.MainSourceAspect,soundtrackUnavailable=motion.SoundtrackUnavailable,
    properties=motion.Properties,elementEdits=motion.ElementEdits,cameraSlot=motion.CameraSlot,
    screenAppearance=MediaDecorationValue(cut.InsertedScreenAppearance)};
   if(cut.StillImagePath!=null)return new{kind="image",path=cut.StillImagePath,imagePath=cut.StillImagePath,
    name=cut.StillImageName,usesFrameStyle=cut.StillFramed,screenAppearance=MediaDecorationValue(cut.InsertedScreenAppearance)};
   if(cut.OverlayVideoOrigin!=null)return new{kind="video",path=d.RecordingPath(cut),name=cut.OverlayVideoOrigin.Name,
    usesFrameStyle=cut.MainVideoFramed,sourceAspectRatio=cut.InsertedVideoAspect,soundtrackUnavailable=cut.VideoSoundUnavailable,
    screenAppearance=MediaDecorationValue(cut.InsertedScreenAppearance)};
   return new{kind=cut.Black?"black":"recording",path=cut.Black?null:d.RecordingPath(cut)};
  }

  static double? ReadMainSourceAspect(Dictionary<string,object> fields){
   if(fields["sourceAspectRatio"]==null)return null;
   double ratio=McpNumber(fields,"sourceAspectRatio");
   if(ratio<=0)throw new ArgumentException("sourceAspectRatio must be positive, or null to use the default.");
   return ratio;
  }

  static void PatchMainMedia(EditDocument d,Cut cut,Dictionary<string,object> fields){
   var motion=d.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
   if(motion!=null){
    Keys(fields,"usesFrameStyle","name","properties","elementEdits","cameraSlot","soundtrack","sourceAspectRatio","screenAppearance");
    PatchMediaDecoration(cut,fields);
    if(fields.ContainsKey("sourceAspectRatio")){
     if(!cut.MacInsertedMedia)throw new ArgumentException("Select a Mac main-track HTML insert to set its sourceAspectRatio.");
     motion.MainSourceAspect=ReadMainSourceAspect(fields);
    }
    var patch=new Dictionary<string,object>();
    foreach(var pair in fields)if(pair.Key!="name"&&pair.Key!="sourceAspectRatio"&&pair.Key!="screenAppearance")patch[pair.Key=="usesFrameStyle"?"framed":pair.Key]=pair.Value;
    if(fields.ContainsKey("name"))motion.Name=StringArg(fields,"name");
    PatchMotion(d,motion,patch);return;
   }
   if(cut.StillImagePath!=null){
    Keys(fields,"usesFrameStyle","name","screenAppearance");
    PatchMediaDecoration(cut,fields);
    cut.StillFramed=SettingFlag(fields,"usesFrameStyle",cut.StillFramed);
    if(fields.ContainsKey("name"))cut.StillImageName=StringArg(fields,"name");
    return;
   }
   if(cut.OverlayVideoOrigin!=null){
    Keys(fields,"usesFrameStyle","name","sourceAspectRatio","screenAppearance");
    PatchMediaDecoration(cut,fields);
    if(fields.ContainsKey("sourceAspectRatio"))cut.InsertedVideoAspect=ReadMainSourceAspect(fields);
    cut.OverlayVideoOrigin=cut.OverlayVideoOrigin.Copy();
    if(fields.ContainsKey("name"))cut.OverlayVideoOrigin.Name=StringArg(fields,"name");
    if(fields.ContainsKey("usesFrameStyle"))cut.VideoUsesFrameStyle=SettingFlag(fields,"usesFrameStyle",cut.MainVideoFramed);
    return;
   }
   throw new ArgumentException("Select an inserted main-track video, image or HTML motion.");
  }

  static object MotionSummaryEdit(object raw) {
   var fields=Map(raw);
   var result=fields.Where(field=>new[]{"dx","dy","hidden","text","fontFamily","fontWeight"}.Contains(field.Key))
    .ToDictionary(field=>field.Key,field=>field.Value);
   object value;
   var moved=fields.TryGetValue("movedBy",out value)?value as Dictionary<string,object>:null;
   var from=moved??fields;
   Func<string,double> coordinate=key=>{
    double number;
    return from.TryGetValue(key,out value)&&double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),
     NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&EditDocument.Finite(number)?number:0;
   };
   var x=coordinate(moved==null?"dx":"x");var y=coordinate(moved==null?"dy":"y");
   if(x!=0||y!=0)result["movedBy"]=new {x,y};
   return result;
  }
  object ProjectSummary(EditDocument doc,double playhead,string revision){
   var size=SceneLayout.OutputSize(doc,720);
   int viewportWidth,viewportHeight;
   MotionViewport(doc,out viewportWidth,out viewportHeight);
   var motions=doc.MotionClips.Select(m=>new{
    placement=m.MainId==null?"overlay":"main",segmentId=m.MainId,clipId=m.MainId==null?m.Id:null,name=m.Name,
    path=MotionAssetPath(doc,m),assetId=m.AssetId,templatePath=m.TemplatePath,start=m.Start,duration=m.Duration,
    userEdits=m.ElementEdits.ToDictionary(pair=>pair.Key,pair=>MotionSummaryEdit(pair.Value))}).ToArray();
   var usage=motions.GroupBy(m=>string.IsNullOrEmpty(m.templatePath)?m.path:m.templatePath,StringComparer.OrdinalIgnoreCase).OrderBy(g=>g.Key)
    .Select(g=>new {source=g.Key,count=g.Count(),starts=g.Select(m=>m.start).OrderBy(at=>at).ToArray()}).ToArray();
   return new{title=doc.Name,outputDuration=doc.Length,playhead,revision,footage=ProjectFootage(doc),
    canvas=new{width=size[0],height=size[1],htmlViewport=new{width=viewportWidth,height=viewportHeight}},
    animations=doc.MotionClips.Count,audioClips=doc.AudioClips.Count,stickers=doc.Overlays.Count(o=>o.Kind=="sticker"),
    subtitles=doc.Subtitles.Count,media=doc.Assets.Count(a=>!a.HiddenFromBin),motions,motionUsage=usage,
    clipCounts=new{main=doc.Cuts.Count,zooms=doc.Zooms.Count,overlays=doc.Overlays.Count,subtitles=doc.Subtitles.Count}};
  }
  internal static object ProjectFootage(EditDocument doc,double from=0,double? until=null){
   double to=Math.Min(until??doc.Length,doc.Length);
   var sources=new Dictionary<string,object>(StringComparer.Ordinal);
   var looseSources=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   var main=new List<Dictionary<string,object>>();
   double offset=0;
   foreach(var cut in doc.Cuts){
    double start=Math.Max(from,offset),end=Math.Min(to,offset+cut.Length);
    offset+=cut.Length;
    var motion=doc.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
    bool isRecording=!cut.Black&&cut.OverlayVideoOrigin==null&&motion==null&&cut.StillImagePath==null;
    string sourceId=null;
    if(isRecording){
     var asset=doc.RecordingSource(cut);string source=doc.RecordingPath(cut);
     sourceId=asset==null?null:asset.Id;
     if(sourceId==null&&!looseSources.TryGetValue(source,out sourceId)){
      sourceId=cut.SourcePath==null?"primary":cut.Id;
      looseSources[source]=sourceId;
     }
     if(!sources.ContainsKey(sourceId)){
      string captureMode=(asset==null?(cut.SourcePath==null?doc.CaptureMode:null):asset.CaptureMode)??"unknown";
      bool cameraOnly=captureMode=="cameraOnly";
      sources.Add(sourceId,new {id=sourceId,name=asset==null?(cut.SourcePath==null?doc.Name:Path.GetFileNameWithoutExtension(source)):asset.Name,
       captureMode,screenRecording=!cameraOnly,camera=cameraOnly||(asset==null?cut.SourcePath==null&&doc.VideoClips.Any(v=>v.IsCamera&&v.FollowsRecording):asset.Camera!=null),
       microphone=doc.RecordingHasAudio(cut)||asset!=null&&asset.Microphone!=null});
     }
    }
    if(start>=end)continue;
    var previous=main.LastOrDefault();object prior;
    if(sourceId!=null&&previous!=null&&previous.TryGetValue("sourceId",out prior)&&Equals(prior,sourceId)){
     previous["end"]=end;
     continue;
    }
    var row=new Dictionary<string,object>{{"start",start},{"end",end},{"id",cut.Id}};
    if(isRecording){row["kind"]="recording";row["sourceId"]=sourceId;}
    else if(motion!=null){row["kind"]="animation";row["name"]=motion.Name;}
    else if(cut.StillImagePath!=null){row["kind"]="image";row["name"]=cut.StillImageName;}
    else if(cut.OverlayVideoOrigin!=null){row["kind"]="insertedVideo";row["name"]=cut.OverlayVideoOrigin.Name;}
    else row["kind"]="black";
    main.Add(row);
   }
   foreach(var asset in doc.Recordings.Where(r=>r!=null&&!sources.ContainsKey(r.Id))){
    var mode=asset.CaptureMode??"unknown";bool only=mode=="cameraOnly";
    sources.Add(asset.Id,new{id=asset.Id,name=asset.Name,captureMode=mode,screenRecording=!only,camera=only||asset.Camera!=null,
     microphone=asset.Microphone!=null||asset.Source!=null&&asset.Source.SourceAudio});
   }
   var overlays=new List<object>();
   Action<string,string,double,double,double> add=(kind,id,start,end,opacity)=>{
    start=Math.Max(start,from);end=Math.Min(end,to);
    if(opacity>0&&start<end)overlays.Add(new {kind,id,start,end});
   };
   foreach(var clip in doc.VideoClips.Where(clip=>!clip.IsCamera&&!clip.FollowsRecording))
    add("video",clip.Id,clip.Start,clip.End,clip.Opacity);
   foreach(var clip in doc.Overlays.Where(clip=>clip.Kind=="sticker"))add("image",clip.Id,clip.Start,clip.End,clip.Opacity);
   foreach(var clip in doc.MotionClips.Where(clip=>clip.MainId==null))add("animation",clip.Id,clip.Start,clip.End,clip.Opacity);
   return new{recordingSources=sources.Values.ToArray(),timelineAvailable=true,mainTrack=main,overlays};
  }
  static object InspectTimeline(EditDocument doc,HashSet<string> ids,string revision){
   var rows=TimelineObjects(doc).Where(item=>ids==null||ids.Contains(item.id)).ToArray();
   if(ids!=null&&!ids.SetEquals(rows.Select(row=>row.id)))
    throw new ArgumentException("Some IDs are no longer on the timeline. Read the current timeline.");
   double now=0;
   var cuts=new Dictionary<string,Tuple<Cut,double>>(StringComparer.Ordinal);
   foreach(var cut in doc.Cuts){cuts.Add(cut.Id,Tuple.Create(cut,now));now+=cut.Length;}
   var objects=rows.Select(row=>{
    Tuple<Cut,double> primary;
    if(row.kind!="main"||!cuts.TryGetValue(row.id,out primary))return (object)row;
    var clip=primary.Item1;
    var src=new Dictionary<string,object>{{"start",clip.Start},{"end",clip.End},{"speed",clip.Speed}};
    if(clip.OverlayVideoOrigin!=null)src["mediaPath"]=doc.RecordingPath(clip);
    else if(!clip.Black)src["id"]=clip.RecordingAssetId??(clip.SourcePath==null?"primary":clip.Id);
    return new {row.id,row.kind,row.value,start=primary.Item2,end=primary.Item2+clip.Length,source=src,
     availableSource=new{start=0,end=doc.CutSourceLimit(clip)}};
   }).ToArray();
   return new{revision,visualLayerOrder=VisualLayerOrderValue(doc),objects};
  }
  static IEnumerable<TimelineObject> TimelineObjects(EditDocument d) {
   foreach (var clip in d.Cuts) yield return new TimelineObject { id = clip.Id, kind = "main", value = new {
    source = new { start = clip.Start, end = clip.End, speed = clip.Speed },
    crop=CropValue(clip.Crop),recordingCrop=CropValue(d.RecordingCrop(clip)),motion=ClipMotionFields(clip),cursorStyle=CursorStyleFields(clip.MacSegmentCursorStyle),camera=CameraSettingsValue(clip.MacSegmentCameraStyle),sceneStyle=SceneStyleValue(clip),audio=SegmentAudioValue(clip.AudioOverride),audioDetached=clip.DetachedPrimaryAudio!=null,audioReattached=clip.ReattachedPrimaryAudio!=null,
    media=MainMediaValue(d,clip),
    availableSource = new { start = 0, end = d.CutSourceLimit(clip) }
   }};
   foreach (var z in d.Zooms) yield return new TimelineObject { id = z.Id, kind = "zoom", value = new {
    startTime = z.Start, endTime = z.End, scale = z.Scale, focus = new { x = z.X, y = z.Y },
    enterDuration = z.EnterDuration??z.Transition, exitDuration = z.ExitDuration??z.Transition, automatic = z.Automatic, target = z.Target,
    easing=z.Easing,curve=z.Curve==null?null:new {x1=z.Curve.X1,y1=z.Curve.Y1,x2=z.Curve.X2,y2=z.Curve.Y2},
    returnAfterEnd=z.ReturnAfterEnd,focusEffect=FocusFields(z.FocusEffect)
   }};
   foreach (var clip in d.ScreenMotions) yield return new TimelineObject { id = clip.Id, kind = "3d", value = clip };
   foreach (var move in d.CameraMoves) yield return new TimelineObject { id=move.Id,kind="cameraMotion",value=new {
    start=move.Start,end=move.End,x=move.X,y=move.Y,width=move.Width,roundness=move.Roundness,
    opacity=move.Opacity,enter=move.Enter,exit=move.Exit,layout=move.Layout,easing=move.Easing,groupID=move.GroupId,
    curve=move.Easing!="custom"||move.Curve==null?null:new {x1=move.Curve.X1,y1=move.Curve.Y1,x2=move.Curve.X2,y2=move.Curve.Y2}
   }};
   foreach (var clip in d.Overlays) yield return new TimelineObject { id = clip.Id, kind = clip.Kind, value = new {
    start = clip.Start, end = clip.End, x = clip.X, y = clip.Y, width = clip.Width, height = clip.Height,
    opacity = clip.Opacity, dim = clip.Dimming, name = clip.Name
   }};
   foreach (var v in d.VideoClips) yield return new TimelineObject { id=v.Id, kind="video", value=VideoValue(v,d.VideoClips.IndexOf(v)) };
   foreach (var m in d.MotionClips) yield return new TimelineObject { id=m.Id, kind="motion", value=MotionValue(d,m) };
   foreach (var audio in d.AudioClips) yield return new TimelineObject { id=audio.Id, kind="audio", value=AudioValue(audio) };
   foreach (var cue in d.Subtitles) yield return new TimelineObject { id = cue.Id, kind = "subtitle", value = Cue(cue) };
  }

  static object VisualLayerOrderValue(EditDocument d) {
   return d.VisualLayerKeys().Select((key, index) => new {
    id = key.Substring(2), kind = key[0]=='v' ? "video" : key[0]=='s' ? "sticker" : "motion",
    visualLayerIndex = index
   }).ToArray();
  }

  object TimelineState(EditDocument d) {
   double offset = 0;
   var mainTrack = d.Cuts.Select(c => {
    double start = offset;
    offset += c.Length;
    return new { id = c.Id, kind = d.MotionClips.Any(m=>m.MainId==c.Id) ? "html" : c.StillImagePath!=null ? "image" : c.Black ? "black" : "recording",
     start, end = offset, source = new { start = c.Start, end = c.End, speed = c.Speed,
      path=c.Black?null:d.RecordingPath(c) } };
   }).ToArray();
   var objects = TimelineObjects(d).Where(item => item.kind != "main").ToArray();
   return new { revision = ParityRevision, outputDuration = d.Length, mainTrack, recordingMarkers=d.TimelineMarkers().ToArray(), visualLayerOrder = VisualLayerOrderValue(d),
    zooms = objects.Where(item => item.kind == "zoom"), zoomJoins=ZoomJoins(d), motion3d = objects.Where(item => item.kind == "3d"),
    cameraMotion=objects.Where(item=>item.kind=="cameraMotion"),
    overlays = objects.Where(item => item.kind != "zoom" && item.kind != "3d" && item.kind!="cameraMotion" && item.kind != "subtitle" && item.kind != "audio"),
    audio = objects.Where(item => item.kind == "audio"),
    subtitles = d.Subtitles.Select(Cue) };
  }

  static IEnumerable<object> ZoomJoins(EditDocument d){
   foreach(var group in d.Zooms.Where(z=>MotionEvaluator.ZoomEnabled(d,z)).GroupBy(z=>z.Target)){
    var ordered=group.OrderBy(z=>z.Start).ToArray();
    for(int i=1;i<ordered.Length;i++){
     var left=ordered[i-1];var right=ordered[i];
     bool continuous=MotionEvaluator.TouchingZooms(d,left,right);
     double leftEnd,leftEnter,leftExit,rightEnd,rightEnter,rightExit;
     MotionEvaluator.ZoomWindow(d,left,out leftEnd,out leftEnter,out leftExit);
     MotionEvaluator.ZoomWindow(d,right,out rightEnd,out rightEnter,out rightExit);
     double gap=right.Start-left.End;
     yield return new {leftId=left.Id,rightId=right.Id,target=group.Key,gap,continuous,
      leftExitDuration=leftExit,rightEnterDuration=rightEnter,
      fullFrameHold=Math.Max(0,right.Start-leftEnd-leftExit)};
    }
   }
  }

  static object Cue(SubtitleCue c) { return new { id = c.Id, start = c.Start, end = c.End, text = c.Text, secondary = c.Secondary }; }

  static void PatchSubtitleStyle(SubtitleStyle style,Dictionary<string,object> fields,bool macLayout=false){
   Keys(fields,"fontScale","bottomMargin","backgroundOpacity","showsSecondary","font","fontFamily","textColor","bold","entrance","revision");
   style.FontScale=Bounded(fields,"fontScale",style.FontScale,.01,.15);
   style.BottomMargin=Bounded(fields,"bottomMargin",style.BottomMargin,0,.5);
   style.BackgroundOpacity=Bounded(fields,"backgroundOpacity",style.BackgroundOpacity,0,1);
   style.ShowsSecondary=BooleanArg(fields,"showsSecondary",style.ShowsSecondary);
   style.Bold=BooleanArg(fields,"bold",style.Bold);
   if(fields.ContainsKey("font")){
    style.Font=StringArg(fields,"font");if(!SubtitleTrack.Fonts.Contains(style.Font))throw new ArgumentException("Unknown subtitle font design.");
   }
   if(fields.ContainsKey("fontFamily"))style.FontFamily=fields["fontFamily"]==null?null:StringArg(fields,"fontFamily");
   if(fields.ContainsKey("textColor"))style.TextColor=SubtitleTrack.CanonicalColor(StringArg(fields,"textColor"));
   if(fields.ContainsKey("entrance")){
    style.Entrance=StringArg(fields,"entrance");if(!SubtitleTrack.Entrances.Contains(style.Entrance))throw new ArgumentException("Unknown subtitle entrance.");
   }
   if(macLayout||new[]{"font","fontFamily","textColor","bold","entrance"}.Any(fields.ContainsKey))style.UseMacLayout=true;
  }

  object CaptionState() {
   var style = Doc.CaptionStyle;
   return new { revision = ParityRevision, cues = Doc.Subtitles.Select(Cue), style = new {
    fontScale = style.FontScale, bottomMargin = style.BottomMargin, backgroundOpacity = style.BackgroundOpacity,
    showsSecondary = style.ShowsSecondary,font=style.Font,fontFamily=style.FontFamily,textColor=style.TextColor,
    bold=style.Bold,entrance=style.Entrance
   }};
  }

  void CommitParity(Dictionary<string, object> args, Action<EditDocument> edit, bool relinkingMedia=false) {
   object revision;
   if (args.TryGetValue("revision", out revision) && !Equals(revision, ParityRevision))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   var draft = EditDocument.Deserialize(Doc.Serialize());
   edit(draft);
   ProjectMotion.SyncSoundtracks(draft);
   try { draft.Validate(relinkingMedia?Doc.MissingRelinkableMedia():null); }
   catch (Exception ex) { throw new ArgumentException(ex.Message); }
   if(playing)Pause();
   Checkpoint();
   Doc = draft;
   selectedCut = selectedZoom = selectedOverlay = selectedScreen = -1;
   Changed();
   BuildRail();
   BuildInspector();
  }

  static double OptionalNumber(Dictionary<string, object> args, string key, double fallback) {
   return args.ContainsKey(key) ? McpNumber(args, key) : fallback;
  }

  static double Bounded(Dictionary<string, object> args, string key, double fallback, double min, double max) {
   double value = OptionalNumber(args, key, fallback);
   if (value < min || value > max) throw new ArgumentException(key + " is outside its supported range.");
   return value;
  }

  static string StringArg(Dictionary<string, object> args, string key, string fallback = null) {
   object value;
   if (!args.TryGetValue(key, out value) && fallback != null) return fallback;
   if (!(value is string)) throw new ArgumentException(key + " must be a string.");
   return (string)value;
  }

  static ArrayList Items(Dictionary<string, object> args, string key) {
   object value;
   if (!args.TryGetValue(key, out value) || !(value is ArrayList))
    throw new ArgumentException(key + " must be an array.");
   return (ArrayList)value;
  }

  static Dictionary<string, object> Map(object item) {
   var map = item as Dictionary<string, object>;
   if (map == null) throw new ArgumentException("Expected an object.");
   return map;
  }

  static HashSet<string> Strings(Dictionary<string, object> args, string key) {
   var items = Items(args, key);
   if (items.Cast<object>().Any(item => !(item is string))) throw new ArgumentException(key + " needs strings.");
   return new HashSet<string>(items.Cast<string>());
  }

  static void Interval(double start, double end, double length) {
   if (start < 0 || end <= start || end > length + 1e-8)
    throw new ArgumentException("The interval must be inside the edited timeline.");
  }

  static void EditCaptions(EditDocument d, Dictionary<string, object> args, bool replace) {
   if (replace) d.Subtitles.Clear();
   foreach (var value in Items(args, "cues")) {
    var fields = Map(value);
    if (replace) {
     var cue = new SubtitleCue {
      Start = McpNumber(fields, "start"), End = McpNumber(fields, "end"),
      Text = StringArg(fields, "text"), Secondary = StringArg(fields, "secondary", "")
     };
     cue.Id = StringArg(fields, "id", cue.Id);
     Interval(cue.Start, cue.End, d.Length);
     d.Subtitles.Add(cue);
    } else {
     var cue = d.Subtitles.FirstOrDefault(c => c.Id == StringArg(fields, "id"));
     if (cue == null) throw new ArgumentException("Unknown subtitle ID.");
     cue.Text = StringArg(fields, "text", cue.Text);
     cue.Secondary = StringArg(fields, "secondary", cue.Secondary);
    }
   }
   if(replace)d.Subtitles.Sort((a, b) => a.Start.CompareTo(b.Start));
   SubtitleTrack.Validate(d,allowOverlap:!replace);
  }

  static void EditParityTimeline(EditDocument d, string name, Dictionary<string, object> args, string newVideoCameraMode="pictureInPicture") {
   if(name=="camera_layout_apply"){
    double at=Bounded(args,"time",0,0,Math.Max(0,d.Length-1e-8));
    var source=args.ContainsKey("recordingID")?SettingsCamera(d,StringArg(args,"recordingID")):
     ProjectVideo.CameraForCut(d,d.CutAt(at))??SettingsCamera(d);
    if(source==null)throw new ArgumentException("Choose a camera that is available for the project.");
    var target=CreateCameraMove(source,0,0);
    target.Layout=StringArg(args,"layout",source.Fullscreen?"fullscreen":CameraShapeLayout(source.MaskShape));
    if(!CameraMove.ValidLayout(target.Layout))throw new ArgumentException("Unsupported camera layout.");
    bool full=target.Layout=="fullscreen";
    target.X=Bounded(args,"x",full?.5:target.X,0,1);
    target.Y=Bounded(args,"y",full?.5:target.Y,0,1);
    target.Width=Bounded(args,"width",full?1:target.Width,.02,1.5);
    target.Roundness=Bounded(args,"roundness",target.Roundness,0,.5);
    target.Opacity=Bounded(args,"opacity",1,0,1);
    ScreenMotionState companion=null;
    if(args.ContainsKey("screen")){
     var values=Map(args["screen"]);Keys(values,"x","y","scale");
     var cut=d.CutAt(at);var style=(cut==null?null:cut.MacSegmentCanvasStyle)??d.Style;
     companion=new ScreenMotionState{X=Bounded(values,"x",style.X,0,1),Y=Bounded(values,"y",style.Y,0,1),
      Scale=Bounded(values,"scale",style.Scale,.25,4)};
    }
    if(ApplyCameraLayout(d,at,target,companion)==null)throw new ArgumentException("No compatible space for the layout on the selected tracks.");
    return;
   }
   if (name == "timeline_insert_black") {
    InsertBlack(d, Bounded(args,"start",0,0,d.Length), Bounded(args,"duration",2,.05,3600));
    return;
   }
   if (name == "timeline_remove") {
    var ids = Strings(args, "ids");
    var known = new HashSet<string>(TimelineObjects(d).Select(item => item.id));
    if (!ids.IsSubsetOf(known)) throw new ArgumentException("Unknown timeline ID.");
    double offset = 0;
    var ranges = new List<CutRange>();
    foreach (var c in d.Cuts) {
     if (ids.Contains(c.Id)||d.MotionClips.Any(m=>m.MainId==c.Id&&ids.Contains(m.Id))) ranges.Add(new CutRange(offset, offset + c.Length));
     offset += c.Length;
    }
    d.Zooms.RemoveAll(z => ids.Contains(z.Id));
    RemoveMotionClips(d,ids);
    d.Overlays.RemoveAll(c => ids.Contains(c.Id));
    d.Subtitles.RemoveAll(c => ids.Contains(c.Id));
    var removedMotion = d.MotionClips.Where(c=>ids.Contains(c.Id)||ids.Contains(c.MainId)).ToArray();
    d.MotionClips.RemoveAll(c=>removedMotion.Contains(c));
    d.VideoClips.RemoveAll(c=>ids.Contains(c.Id));
    d.AudioClips.RemoveAll(c => ids.Contains(c.Id)||removedMotion.Any(m=>m.AudioId==c.Id));
    if (ranges.Count != 0) RippleCut(d, ranges);
    return;
   }
   if (name == "timeline_update") {
    bool retimedCaption=false;
    foreach (var item in Items(args, "changes")) {
     var fields = Map(item);
     string id = StringArg(fields, "id");
     var patch = Map(fields["patch"]);
     retimedCaption|=patch.ContainsKey("timing")&&d.Subtitles.Any(c=>c.Id==id);
     if (!patch.ContainsKey("visualLayerIndex")) {
      PatchTimelineObject(d, id, patch, newVideoCameraMode);
      continue;
     }
     if (patch.ContainsKey("layerIndex")) throw new ArgumentException("Use only one layer index per patch.");
     double index = McpNumber(patch, "visualLayerIndex");
     var rest = new Dictionary<string,object>(patch);
     rest.Remove("visualLayerIndex");
     if (rest.Count != 0) PatchTimelineObject(d, id, rest, newVideoCameraMode);
     var keys = d.VisualLayerKeys().ToList();
     int previous = keys.FindIndex(key => key.Substring(2) == id);
     if (previous < 0) throw new ArgumentException("Only ordinary video, stickers and independent floating HTML support visualLayerIndex.");
     if (index < 0 || index >= keys.Count || Math.Truncate(index) != index)
      throw new ArgumentException("visualLayerIndex must be an integer within visualLayerOrder.");
     if (previous != (int)index) {
      string key = keys[previous];
      keys.RemoveAt(previous);
      keys.Insert((int)index, key);
      d.SetVisualLayerKeys(keys);
     }
    }
    if(retimedCaption)d.Subtitles.Sort((left, right) => left.Start.CompareTo(right.Start));
    SubtitleTrack.Validate(d,allowOverlap:!retimedCaption);
    return;
   }
   double start = McpNumber(args, "start"), end = McpNumber(args, "end");
   Interval(start, end, d.Length);
   if (name == "zoom_add") {
    string target = StringArg(args, "target", "recording");
    d.Zooms.Add(new Zoom { Start = start, End = end, Target = target, ReturnAfterEnd=true,
     X = Bounded(args, "x", .5, 0, 1), Y = Bounded(args, "y", .5, 0, 1),
     Scale = Bounded(args, "scale", Math.Max(1.05,d.Style.ZoomScale), 1.05, 4),
     Easing=d.Style.ZoomEasing,Transition = Bounded(args, "transition", d.Style.ZoomTransition, 0, 5) });
   } else if(name=="camera_motion_add"){
    var camera=args.ContainsKey("recordingID")?SettingsCamera(d,StringArg(args,"recordingID")):
     ProjectVideo.CameraForCut(d,d.CutAt(start))??SettingsCamera(d);
    if(camera==null)throw new ArgumentException("Choose an available recorded camera or add a camera track.");
    var move=CreateCameraMove(camera,start,end);
    PatchCameraMove(d,move,args);
    d.CameraMoves.Add(move);
   } else if (name == "motion3d_add") {
    var c = new ScreenMotionClip { Start = start, End = end };
    c.Transition = Bounded(args, "leadIn", c.Transition, 0, 5);
    c.Target.X = Bounded(args, "x", c.Target.X, 0, 1);
    c.Target.Y = Bounded(args, "y", c.Target.Y, 0, 1);
    c.Target.Scale = OptionalNumber(args, "scale", c.Target.Scale);
    c.Target.RotationX = OptionalNumber(args, "rotationX", c.Target.RotationX);
    c.Target.RotationY = OptionalNumber(args, "rotationY", c.Target.RotationY);
    c.Target.RotationZ = OptionalNumber(args, "rotationZ", c.Target.RotationZ);
    d.ScreenMotions.Add(c);
   } else if (name == "highlight_add") {
    string kind = StringArg(args, "style", "spotlight");
    if (kind != "blur" && kind != "spotlight") throw new ArgumentException("Use blur or spotlight.");
    double x = McpNumber(args, "x"), y = McpNumber(args, "y");
    d.Overlays.Add(new OverlayClip { Kind = kind, Name = kind, Start = start, End = end, X = x, Y = y,
     Width = Bounded(args, "width", .3, .01, 1 - x), Height = Bounded(args, "height", .2, .01, 1 - y),
     Dimming = Bounded(args, "dim", .22, 0, .75) });
   } else {
    string path = StringArg(args, "path");
    if (!Path.IsPathRooted(path) || path.StartsWith(@"\\") || !File.Exists(path))
     throw new ArgumentException("Provide an existing absolute local image path.");
    var sticker = OverlayClip.Image(path, start, end);
    sticker.X = Bounded(args, "x", .5, 0, 1);
    sticker.Y = Bounded(args, "y", .5, 0, 1);
    sticker.Width = Bounded(args, "width", .38, .02, 1.5);
    sticker.Opacity = Bounded(args, "opacity", 1, 0, 1);
    d.Overlays.Add(sticker);
   }
  }

  static void RemoveMotionClips(EditDocument doc,HashSet<string> ids){
   RestoreReturnsAfterRemoval(doc.ScreenMotions,ids,item=>item.Id,item=>item.Start,item=>item.End,(item,gap)=>{
    if(item.PostRoll)RestoreMotionReturn(gap,item.Transition,ref item.PreferredLeadInDuration,
     ref item.PreferredReturnDuration,ref item.Return,ref item.ReturnOffset,doc.Style.ZoomTransition);
   });
   doc.ScreenMotions.RemoveAll(clip=>ids.Contains(clip.Id));
   RestoreReturnsAfterRemoval(doc.CameraMoves,ids,item=>item.Id,item=>item.Start,item=>item.End,(item,gap)=>{
    if(item.MacTiming)RestoreMotionReturn(gap,item.Enter,ref item.PreferredLeadInDuration,
     ref item.PreferredReturnDuration,ref item.Exit,ref item.ReturnOffset,doc.Style.ZoomTransition);
   });
   doc.CameraMoves.RemoveAll(clip=>ids.Contains(clip.Id));
  }

  static CanvasCrop ReadScopedCrop(object value){
   if(value==null)return null;
   var fields=Map(value);
   Keys(fields,"x","y","width","height");
   var crop=new CanvasCrop{X=McpNumber(fields,"x"),Y=McpNumber(fields,"y"),
    Width=McpNumber(fields,"width"),Height=McpNumber(fields,"height")};
   if(!crop.Valid)throw new ArgumentException("Crop must stay inside the original recording.");
   return crop;
  }
  internal static void EnsureCropDimensions(EditDocument d,Cut cut){
   if(cut.SourcePath==null||cut.SourceWidth>0&&cut.SourceHeight>0)return;
   var media=StudioMedia.Import(d.RecordingPath(cut));
   foreach(var match in d.Cuts.Where(c=>string.Equals(c.SourcePath,cut.SourcePath,StringComparison.OrdinalIgnoreCase))){
    match.SourceWidth=media.Width;match.SourceHeight=media.Height;
   }
  }
  internal static void SetRecordingCrop(EditDocument d,Cut cut,CanvasCrop crop){
   if(cut.SourcePath==null){d.Style.Crop=crop??new CanvasCrop();return;}
   var recording=d.RecordingSource(cut);
   var key=recording!=null?EditDocument.RecordingCropKey(recording):
    d.RecordingCrops.Keys.FirstOrDefault(path=>string.Equals(path,cut.SourcePath,StringComparison.OrdinalIgnoreCase))??cut.SourcePath;
   if(crop==null)d.RecordingCrops.Remove(key);
   else{EnsureCropDimensions(d,cut);d.RecordingCrops[key]=crop;}
  }
  static object CropValue(CanvasCrop crop){return crop==null?null:new {x=crop.X,y=crop.Y,width=crop.Width,height=crop.Height};}
  static object FocusFields(ImportedFocusEffect effect){
   return effect==null?null:new {shape=effect.Shape,target=effect.Target,center=new{x=effect.X,y=effect.Y},
    size=effect.Size,softness=effect.Softness,blur=effect.Blur,dimming=effect.Dimming,angleDegrees=effect.Angle};
  }

  static void PatchTimelineObject(EditDocument d, string id, Dictionary<string, object> patch, string newVideoCameraMode="pictureInPicture") {
   if(patch.ContainsKey("stickerBackdrop")){
    Keys(patch,"stickerBackdrop");
    var sticker=d.Overlays.FirstOrDefault(o=>o.Id==id&&o.Kind=="sticker");
    if(sticker==null)throw new ArgumentException("Select an image sticker.");
    var fields=Map(patch["stickerBackdrop"]);Keys(fields,"hideScreen","hideCamera","blurIncludesCamera","blur");
    sticker.HideScreen=BooleanArg(fields,"hideScreen",sticker.HideScreen);
    sticker.HideCamera=BooleanArg(fields,"hideCamera",sticker.HideCamera);
    sticker.BackdropBlurIncludesCamera=BooleanArg(fields,"blurIncludesCamera",sticker.BackdropBlurIncludesCamera);
    sticker.BackdropBlur=Bounded(fields,"blur",sticker.BackdropBlur,0,60);
    return;
   }
   if(patch.ContainsKey("stickerPlacement")){
    Keys(patch,"stickerPlacement");var placement=Map(patch["stickerPlacement"]);Keys(placement,"track","start");
    string track=StringArg(placement,"track");
    if(track=="main")PromoteStickerLayer(d,id,Bounded(placement,"start",d.Length,0,d.Length));
    else if(track=="overlay")DemoteMainStill(d,id,Bounded(placement,"start",0,0,d.Length));
    else throw new ArgumentException("Use main or overlay for the sticker placement.");
    return;
   }
   if(patch.ContainsKey("motionPlacement")){
    Keys(patch,"motionPlacement");var placement=Map(patch["motionPlacement"]);Keys(placement,"track","start");
    string track=StringArg(placement,"track");
    if(track=="main")PromoteMotionLayer(d,id,Bounded(placement,"start",d.Length,0,d.Length));
    else if(track=="overlay")DemoteMainMotion(d,id,Bounded(placement,"start",0,0,d.Length));
    else throw new ArgumentException("Use main or overlay for the motion placement.");
    return;
   }
   if(patch.ContainsKey("videoPlacement")){
    Keys(patch,"videoPlacement");
    var placement=Map(patch["videoPlacement"]);
    Keys(placement,"track","start");
    string track=StringArg(placement,"track");
    if(track=="main")PromoteVideoLayer(d,id,Bounded(placement,"start",d.Length,0,d.Length));
    else if(track=="overlay")DemoteMainVideo(d,id,Bounded(placement,"start",0,0,d.Length),newVideoCameraMode);
    else throw new ArgumentException("Use main or overlay for the video placement.");
    return;
   }
   var cut = d.Cuts.FirstOrDefault(c => c.Id == id);
   if (cut != null) {
    if(patch.ContainsKey("audioLink")){
     Keys(patch,"audioLink");string action=StringArg(patch,"audioLink");
     if(action=="detach")DetachPrimaryAudio(d,cut);
     else if(action=="reattach")ReattachPrimaryAudio(d,cut);
     else throw new ArgumentException("Use detach or reattach for the audioLink action.");
     return;
    }
    Keys(patch,"source","crop","recordingCrop","motion","cursorStyle","camera","audio","sceneStyle","media");
    if(ProjectAudio.HasPrimaryAttachment(cut)&&cut.OverlayVideoOrigin==null&&patch.ContainsKey("media"))
     throw new ArgumentException("Remove the current audio attachment before replacing the main media.");
    object sceneOverride;
    if(patch.TryGetValue("sceneStyle",out sceneOverride)){
     if(patch.ContainsKey("camera")||patch.ContainsKey("cursorStyle")||patch.ContainsKey("motion"))
      throw new ArgumentException("Use sceneStyle or separate camera, cursorStyle and motion fields, not both.");
     PatchRecordingScene(d,cut,sceneOverride);
    }
    object audioOverride;
    if(patch.TryGetValue("audio",out audioOverride)){
     if(cut.Black)throw new ArgumentException("Select a recording clip for its audio mix.");
     cut.AudioOverride=audioOverride==null?null:PatchSegmentAudio(cut.AudioOverride,Map(audioOverride));
    }
    object cameraOverride;
    if(patch.TryGetValue("camera",out cameraOverride)){
     if(RecordingCameraForInspector(d,cut)==null)throw new ArgumentException("Select a recording clip with its own camera.");
     if(cameraOverride==null)cut.MacSegmentCameraStyle=null;
     else PatchCameraAppearance(d,RecordingCameraForInspector(d,cut,true),Map(cameraOverride));
    }
    object cursorOverride;
    if(patch.TryGetValue("cursorStyle",out cursorOverride)){
     if(cut.Black||d.MotionClips.Any(clip=>clip.MainId==cut.Id)||!d.EditableCursorAt(cut))
      throw new ArgumentException("Select a recording clip with an independent cursor.");
     if(cursorOverride==null)cut.MacSegmentCursorStyle=null;
     else{
      var json=EditDocument.Serializer();
      var style=json.Deserialize<CursorSettings>(json.Serialize(cut.MacSegmentCursorStyle??d.Cursor));
      PatchCursorStyle(style,Map(cursorOverride));
      cut.MacSegmentCursorStyle=style;
     }
    }
    object motionOverride;
    if(patch.TryGetValue("motion",out motionOverride)){
     if(cut.Black)throw new ArgumentException("Select a recording clip.");
     PatchRecordingMotion(d,cut,motionOverride);
    }
    if(patch.ContainsKey("media"))PatchMainMedia(d,cut,Map(patch["media"]));
    if(patch.ContainsKey("crop")||patch.ContainsKey("recordingCrop")){
     if(cut.Black||d.MotionClips.Any(clip=>clip.MainId==cut.Id))throw new ArgumentException("Select a recording clip.");
     if(patch.ContainsKey("recordingCrop"))SetRecordingCrop(d,cut,ReadScopedCrop(patch["recordingCrop"]));
     if(patch.ContainsKey("crop")){
      cut.Crop=ReadScopedCrop(patch["crop"]);
      if(cut.Crop!=null)EnsureCropDimensions(d,cut);
     }
    }
    if(!patch.ContainsKey("source"))return;
    var source = Map(patch["source"]);
    Keys(source, "start", "end", "speed");
    double start = Bounded(source, "start", cut.Start, 0, d.CutSourceLimit(cut));
    double end = Bounded(source, "end", cut.End, start + .05, d.CutSourceLimit(cut));
    double speed = Bounded(source, "speed", cut.Speed, .5, Cut.MaxSpeed);
    ApplyPrimarySourceEdit(d,cut,start,end,speed);
    return;
   }
   var cameraMove=d.CameraMoves.FirstOrDefault(c=>c.Id==id);
   if(cameraMove!=null){
    Keys(patch,"start","end","x","y","width","roundness","opacity","enter","exit","layout","easing","curve","groupID");
    object unchangedGroup;
    if(patch.TryGetValue("groupID",out unchangedGroup)&&!Object.Equals(unchangedGroup,cameraMove.GroupId))
     throw new ArgumentException("This edit cannot change the camera motion group.");
    double cameraStart=cameraMove.Start,cameraEnd=cameraMove.End;
    PatchCameraMove(d,cameraMove,patch);
    SyncMotionGroup(d,cameraMove.GroupId,cameraMove.Id,cameraMove.Start-cameraStart,cameraMove.End-cameraEnd);
    return;
   }
   var zoom = d.Zooms.FirstOrDefault(c => c.Id == id);
   if (zoom != null) {
    Keys(patch, "startTime", "endTime", "scale", "focus", "enterDuration", "exitDuration", "target","easing","curve","focusEffect");
    if(patch.ContainsKey("focusEffect"))zoom.FocusEffect=ReadMacFocusEffect(patch,false);
    double newStart = OptionalNumber(patch, "startTime", zoom.Start);
    double newEnd = OptionalNumber(patch, "endTime", zoom.End);
    zoom.Scale = Bounded(patch, "scale", zoom.Scale, 1, 4);
    zoom.Target = StringArg(patch, "target", zoom.Target);
    if(patch.ContainsKey("enterDuration")) zoom.EnterDuration=zoom.PreferredEnterDuration=Bounded(patch,"enterDuration",zoom.Transition,0,5);
    if(patch.ContainsKey("exitDuration")) zoom.ExitDuration=zoom.PreferredExitDuration=Bounded(patch,"exitDuration",zoom.Transition,0,5);
    if(patch.ContainsKey("easing")){
     string easing=StringArg(patch,"easing");
     var choice=ZoomEasings.FirstOrDefault(option=>option[0]==easing||option[1]==easing);
     if(choice==null)throw new ArgumentException("Unsupported zoom easing.");
     zoom.Easing=choice[1];
    }
    if(patch.ContainsKey("curve")){
     zoom.Curve=PatchCurve(zoom.Curve,Map(patch["curve"]));
     zoom.Easing="custom";
    }


    if (patch.ContainsKey("focus")) {
     var focus = Map(patch["focus"]);
     Keys(focus, "x", "y");
     zoom.X = Bounded(focus, "x", zoom.X, 0, 1);
     zoom.Y = Bounded(focus, "y", zoom.Y, 0, 1);
    }
    Interval(newStart, newEnd, d.Length);
    if(patch.ContainsKey("startTime")||patch.ContainsKey("endTime"))SetDirectZoomBounds(d,zoom,newStart,newEnd);
    return;
   }
   var movement = d.ScreenMotions.FirstOrDefault(c => c.Id == id);
   if (movement != null) {
    Keys(patch, "start", "end", "rotationX", "rotationY", "rotationZ", "scale", "x", "y", "leadIn","focusEffect");
    if(patch.ContainsKey("focusEffect"))movement.FocusEffect=ReadMacFocusEffect(patch,true);
    double motionStart=movement.Start,motionEnd=movement.End;
    if (patch.ContainsKey("start")) movement.AnimationStart = null;
    if (patch.ContainsKey("end")) movement.AnimationEnd = null;
    movement.Start = OptionalNumber(patch, "start", movement.Start);
    movement.End = OptionalNumber(patch, "end", movement.End);
    movement.Transition = Bounded(patch, "leadIn", movement.Transition, 0, 5);
    var target = movement.Target;
    target.RotationX = OptionalNumber(patch, "rotationX", target.RotationX);
    target.RotationY = OptionalNumber(patch, "rotationY", target.RotationY);
    target.RotationZ = OptionalNumber(patch, "rotationZ", target.RotationZ);
    target.Scale = OptionalNumber(patch, "scale", target.Scale);
    target.X = Bounded(patch, "x", target.X, 0, 1);
    target.Y = Bounded(patch, "y", target.Y, 0, 1);
    Interval(movement.Start, movement.End, d.Length);
    SyncMotionGroup(d,movement.GroupId,movement.Id,movement.Start-motionStart,movement.End-motionEnd);
    return;
   }
   var overlay = d.Overlays.FirstOrDefault(c => c.Id == id);
   if (overlay != null) {
    Keys(patch, "start", "end", "x", "y", "width", "height", "opacity", "dim");
    overlay.Start = OptionalNumber(patch, "start", overlay.Start);
    overlay.End = OptionalNumber(patch, "end", overlay.End);
    overlay.X = Bounded(patch, "x", overlay.X, 0, 1);
    overlay.Y = Bounded(patch, "y", overlay.Y, 0, 1);
    double maxWidth = overlay.Kind == "sticker" ? 1.5 : 1 - overlay.X;
    double maxHeight = overlay.Kind == "sticker" ? 1 : 1 - overlay.Y;
    overlay.Width = Bounded(patch, "width", overlay.Width, .01, maxWidth);
    overlay.Height = Bounded(patch, "height", overlay.Height, .01, maxHeight);
    overlay.Opacity = Bounded(patch, "opacity", overlay.Opacity, 0, 1);
    overlay.Dimming = Bounded(patch, "dim", overlay.Dimming, 0, .75);
    Interval(overlay.Start, overlay.End, d.Length);
    return;
   }
   var v = d.VideoClips.FirstOrDefault(c=>c.Id==id); if(v!=null){PatchVideo(d,v,patch);return;}
   var m = d.MotionClips.FirstOrDefault(c=>c.Id==id); if(m!=null){PatchMotion(d,m,patch);return;}
   var audio = d.AudioClips.FirstOrDefault(c => c.Id == id);
   if(audio != null){PatchAudio(d,audio,patch);return;}
   var cue = d.Subtitles.FirstOrDefault(c => c.Id == id);
   if (cue != null) {
    Keys(patch, "text", "secondary", "timing");
    cue.Text = StringArg(patch, "text", cue.Text);
    cue.Secondary = StringArg(patch, "secondary", cue.Secondary);
    if (patch.ContainsKey("timing")) {
     var timing = Map(patch["timing"]);
     Keys(timing, "start", "duration");
     double duration = OptionalNumber(timing, "duration", cue.End - cue.Start);
     cue.Start = OptionalNumber(timing, "start", cue.Start);
     cue.End = cue.Start + duration;
    }
    return;
   }
   throw new ArgumentException("The timeline ID is missing or this object type cannot be patched yet.");
  }

  static Action CaptureMotionPartners(EditDocument d,string group,string source){
   if(String.IsNullOrEmpty(group))return ()=>{};
   var screens=d.ScreenMotions.Where(m=>m.GroupId==group&&m.Id!=source)
    .Select(m=>new {Clip=m,m.Start,m.End,m.AnimationStart,m.AnimationEnd}).ToArray();
   var cameras=d.CameraMoves.Where(m=>m.GroupId==group&&m.Id!=source)
    .Select(m=>new {Clip=m,m.Start,m.End}).ToArray();
   return ()=>{
    foreach(var value in screens){
     value.Clip.Start=value.Start;value.Clip.End=value.End;
     value.Clip.AnimationStart=value.AnimationStart;value.Clip.AnimationEnd=value.AnimationEnd;
    }
    foreach(var value in cameras){value.Clip.Start=value.Start;value.Clip.End=value.End;}
   };
  }

  static void SyncMotionGroup(EditDocument d,string group,string source,double deltaStart,double deltaEnd){
   if(Math.Abs(deltaStart)+Math.Abs(deltaEnd)<1e-8)return;
   if(!String.IsNullOrEmpty(group)){
   foreach(var partner in d.ScreenMotions.Where(m=>m.GroupId==group&&m.Id!=source)){
    double before=d.ScreenMotions.Where(m=>m!=partner&&m.End<=partner.Start+.0001).Select(m=>m.End).DefaultIfEmpty(0).Max();
    double after=d.ScreenMotions.Where(m=>m!=partner&&m.Start>=partner.End-.0001).Select(m=>m.Start).DefaultIfEmpty(d.Length).Min();
    var range=LinkedMotionRange(partner.Start,partner.End,deltaStart,deltaEnd,before,after);
    if(Math.Abs(partner.Start-range.Item1)+Math.Abs(partner.End-range.Item2)<1e-8)continue;
    partner.Start=range.Item1;partner.End=range.Item2;
    partner.AnimationStart=partner.AnimationEnd=null;
   }
   foreach(var partner in d.CameraMoves.Where(m=>m.GroupId==group&&m.Id!=source)){
    double before=d.CameraMoves.Where(m=>m!=partner&&m.End<=partner.Start+.0001).Select(m=>m.End).DefaultIfEmpty(0).Max();
    double after=d.CameraMoves.Where(m=>m!=partner&&m.Start>=partner.End-.0001).Select(m=>m.Start).DefaultIfEmpty(d.Length).Min();
    var range=LinkedMotionRange(partner.Start,partner.End,deltaStart,deltaEnd,before,after);
    partner.Start=range.Item1;partner.End=range.Item2;
   }
   }
   NormalizeEditedMotionReturns(d.ScreenMotions,m=>m.Id,m=>m.GroupId,m=>m.Start,m=>m.End,source,group,(item,gap)=>{
    if(item.PostRoll)RestoreMotionReturn(gap,item.Transition,ref item.PreferredLeadInDuration,
     ref item.PreferredReturnDuration,ref item.Return,ref item.ReturnOffset,d.Style.ZoomTransition);
   });
   NormalizeEditedMotionReturns(d.CameraMoves,m=>m.Id,m=>m.GroupId,m=>m.Start,m=>m.End,source,group,(item,gap)=>{
    if(item.MacTiming)RestoreMotionReturn(gap,item.Enter,ref item.PreferredLeadInDuration,
     ref item.PreferredReturnDuration,ref item.Exit,ref item.ReturnOffset,d.Style.ZoomTransition);
   });
  }

  static void NormalizeEditedMotionReturns<T>(IEnumerable<T> clips,Func<T,string> id,Func<T,string> groupId,
   Func<T,double> start,Func<T,double> end,string source,string group,Action<T,double> restore){
   var ordered=clips.OrderBy(start).ThenBy(id,StringComparer.OrdinalIgnoreCase).ToArray();
   var affected=new HashSet<int>();
   for(int i=0;i<ordered.Length;i++){
    if(id(ordered[i])!=source&&(String.IsNullOrEmpty(group)||groupId(ordered[i])!=group))continue;
    affected.Add(i);
    if(i>0)affected.Add(i-1);
   }
   foreach(int index in affected){
    var clip=ordered[index];
    double gap=index+1<ordered.Length?start(ordered[index+1])-end(clip):Double.PositiveInfinity;
    if(Math.Abs(gap)>1d/120)restore(clip,Math.Max(0,gap));
   }
  }

  static Tuple<double,double> LinkedMotionRange(double start,double end,double deltaStart,double deltaEnd,double before,double after){
   double length=end-start;
   double placement=EditDocument.Clamp(start+deltaStart,before,Math.Max(before,after-length));
   double newEnd=EditDocument.Clamp(end+deltaEnd,Math.Min(after,placement+Math.Min(length,.05)),after);
   return Tuple.Create(placement,newEnd);
  }

  static void PatchCameraMove(EditDocument d,CameraMove move,Dictionary<string,object> fields){
   move.Start=OptionalNumber(fields,"start",move.Start);
   move.End=OptionalNumber(fields,"end",move.End);
   Interval(move.Start,move.End,d.Length);
   move.X=Bounded(fields,"x",move.X,0,1);move.Y=Bounded(fields,"y",move.Y,0,1);
   move.Width=Bounded(fields,"width",move.Width,.02,1.5);
   move.Roundness=Bounded(fields,"roundness",move.Roundness,0,.5);
   move.Opacity=Bounded(fields,"opacity",move.Opacity,0,1);
   move.Enter=Bounded(fields,"enter",move.Enter,0,5);
   move.Exit=Bounded(fields,"exit",move.Exit,0,5);
   string layout=StringArg(fields,"layout",move.Layout);
   if(!CameraMove.ValidLayout(layout))throw new ArgumentException("Unsupported camera motion layout.");
   move.Layout=layout;
   string easing=StringArg(fields,"easing",move.Easing);
   var choice=ZoomEasings.FirstOrDefault(option=>option[0]==easing||option[1]==easing);
   if(choice==null)throw new ArgumentException("Unsupported camera motion easing.");
   move.Easing=choice[1];
   object curve;
   if(fields.TryGetValue("curve",out curve)){
    move.Curve=curve==null?null:PatchCurve(move.Curve,Map(curve));
    if(move.Curve!=null)move.Easing="custom";
   }
  }
  static ZoomCurve PatchCurve(ZoomCurve current,Dictionary<string,object> fields){
   Keys(fields,"x1","y1","x2","y2");
   current=current??new ZoomCurve();
   return new ZoomCurve{
    X1=Bounded(fields,"x1",current.X1,0,1),Y1=Bounded(fields,"y1",current.Y1,0,1),
    X2=Bounded(fields,"x2",current.X2,0,1),Y2=Bounded(fields,"y2",current.Y2,0,1)
   };
  }
  static void Keys(Dictionary<string, object> fields, params string[] allowed) {
   var unknown = fields.Keys.FirstOrDefault(key => !allowed.Contains(key));
   if (unknown != null) throw new ArgumentException("Unsupported patch field: " + unknown);
  }

  sealed class CutRange {
   internal readonly double Start, End;
   internal CutRange(double start, double end) { Start = start; End = end; }
  }

  static Cut InsertBlack(EditDocument d, double time, double duration) {
   var black = new Cut { Black = true, End = duration };
   InsertMainCut(d,time,black);
   return black;
  }


  static VideoClip OverlayVideoFromCut(Cut cut,string name){
   return new VideoClip{Id=cut.Id,Path=cut.SourcePath,Name=name,HasAudio=cut.SourceAudio,SourceWidth=cut.SourceWidth,
    SourceHeight=cut.SourceHeight,SourceDuration=cut.SourceDuration,SourceStart=cut.Start,PlaybackRate=cut.Speed,Duration=cut.Length,Width=1,UseCameraPreferenceOnFirstOverlay=true};
  }  static List<AudioClip> PullDetachedVideoSound(EditDocument doc,string group){
   if(group==null)return new List<AudioClip>();
   var tracks=doc.AudioClips.Where(a=>a.DetachedVideoGroup==group).ToList();
   doc.AudioClips.RemoveAll(a=>a.DetachedVideoGroup==group);
   return tracks;
  }
  static void PlaceDetachedVideoSound(EditDocument doc,string group,List<AudioClip> tracks,double delta){
   if(tracks.Count==0)return;
   if(doc.Cuts.Any(c=>c.DetachedPrimaryAudio==group)||doc.VideoClips.Any(v=>v.DetachedAudioGroup==group))delta=0;
   double begin=tracks.Min(a=>a.Start),end=tracks.Max(a=>a.End);
   if(end-begin<=doc.Length)delta=EditDocument.Clamp(delta,-begin,doc.Length-end);
   foreach(var audio in tracks){
    audio.Start=EditDocument.Clamp(audio.Start+delta,0,Math.Max(0,doc.Length-audio.Duration));
    doc.AudioClips.Add(audio);
   }
  }
  static void PromoteVideoLayer(EditDocument doc,string id,double at){
   var video=doc.VideoClips.FirstOrDefault(c=>c.Id==id&&!c.IsCamera&&!c.FollowsRecording);
   if(video==null||video.StreamIndex!=0)throw new ArgumentException("Select a standard video overlay.");
   if(video.PlaybackRate<.5)throw new ArgumentException("The main track needs video speed of at least 0.5x.");
   var origin=video.Copy();
   origin.ReattachedAudio=null;origin.OriginalDetachedAudio=null;origin.DetachedAudioGroup=null;
   var cut=new Cut{Id=id,SourcePath=video.Path,SourceWidth=video.SourceWidth,SourceHeight=video.SourceHeight,
    SourceDuration=video.SourceDuration,SourceAudio=video.HasAudio,Start=video.SourceStart,
    End=video.SourceStart+video.Duration*video.PlaybackRate,Speed=video.PlaybackRate,OverlayVideoOrigin=origin,
    MacSegmentCanvasStyle=video.MainTrackCanvasStyle??new Appearance{Frame="none",Padding=0,Radius=0,Shadow=0,Background="solid"},
    AudioOverride=new SegmentAudioMix{SystemVolume=video.Volume,MicrophoneVolume=video.Volume,IsSystemMuted=false,IsMicrophoneMuted=false},
    DetachedPrimaryAudio=video.DetachedAudioGroup,OriginalDetachedPrimaryAudio=video.OriginalDetachedAudio};
   if(video.ReattachedAudio!=null){
    cut.ReattachedPrimaryAudio=video.ReattachedAudio.Select(part=>{
     double rate=part.MediaSecondsPerVideoSecond,media=part.MediaStart??part.SourceStart;
     return new AudioClip{Path=part.MediaPath??video.Path,Name=video.Name,Kind="effect",DetachedVideoGroup=Guid.NewGuid().ToString("N"),
      Start=part.SourceStart,SourceStart=media,SourceDuration=part.MediaDuration??video.SourceDuration,
      Duration=part.SourceEnd-part.SourceStart,PlaybackRate=rate,Volume=part.Volume,FadeIn=part.FadeIn,FadeOut=part.FadeOut,IsMuted=part.IsMuted,
      VideoSecondsPerAudioSecond=1/rate,VideoTimeAtAudioZero=part.SourceStart-media/rate};
    }).ToList();
   }
   if(video.MainTrackStyle!=null){
    video.MainTrackStyle.Apply(cut);
    cut.VideoUsesFrameStyle=video.MainTrackStyle.UsesFrameStyle;
   }else cut.VideoUsesFrameStyle=video.MainTrackCanvasStyle!=null&&video.MainTrackCanvasStyle.Frame!="none";
   var loose=PullDetachedVideoSound(doc,video.DetachedAudioGroup);
   doc.VideoClips.Remove(video);
   InsertMainCut(doc,at,cut);
   // Do not count the newly inserted owner as another split occurrence.
   cut.DetachedPrimaryAudio=null;
   PlaceDetachedVideoSound(doc,video.DetachedAudioGroup,loose,at-video.Start);
   cut.DetachedPrimaryAudio=video.DetachedAudioGroup;
  }
  static void DemoteMainVideo(EditDocument doc,string id,double at,string newCameraMode="pictureInPicture"){
   var cut=doc.Cuts.FirstOrDefault(c=>c.Id==id&&c.OverlayVideoOrigin!=null);
   if(cut==null)throw new ArgumentException("Select an inserted main-track video.");
   if(doc.Length-2*cut.Length<-1e-8)
    throw new ArgumentException("The overlay needs enough remaining program time.");
   double origin=doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   var video=cut.OverlayVideoOrigin.Copy();
   if(video.UseCameraPreferenceOnFirstOverlay){
    video.CameraMode=newCameraMode;
    video.UseCameraPreferenceOnFirstOverlay=false;
   }
   video.Id=cut.Id;video.Path=cut.SourcePath;video.HasAudio=cut.SourceAudio;
   video.SourceStart=cut.Start;video.PlaybackRate=cut.Speed;video.Duration=cut.Length;
   video.MainTrackCanvasStyle=cut.MacSegmentCanvasStyle;
   video.MainTrackStyle=TransferredSceneStyle.FromCut(cut,cut.MainVideoFramed);
   var mix=cut.AudioOverride;
   if(mix!=null)video.Volume=(mix.IsSystemMuted??false)?0:mix.SystemVolume??video.Volume;
   video.DetachedAudioGroup=cut.DetachedPrimaryAudio;video.OriginalDetachedAudio=cut.OriginalDetachedPrimaryAudio;
   if(cut.ReattachedPrimaryAudio!=null||cut.InsertedVideoSound!=null&&cut.DetachedPrimaryAudio==null){
    video.Volume=1;
    var parts=cut.ReattachedPrimaryAudio;
    if(parts==null){parts=ProjectAudio.DetachablePrimaryParts(doc,cut).ToList();mix=null;}
    video.ReattachedAudio=parts.Select(p=>{
     double rate=p.VideoRateAtDetach??p.PlaybackRate*p.VideoSecondsPerAudioSecond;
     double atVideo=p.VideoTimeAtAudioZero+p.SourceStart*p.VideoSecondsPerAudioSecond;
     double from=Math.Max(0,atVideo),to=Math.Min(video.SourceDuration,atVideo+p.Duration*rate);
     double mappedRate=p.PlaybackRate/rate;
     double gain=mix==null?1:p.DetachedMicrophone?((mix.IsMicrophoneMuted??false)?0:mix.MicrophoneVolume??1):((mix.IsSystemMuted??false)?0:mix.SystemVolume??1);
     return new LinkedVideoAudioPart{SourceStart=from,SourceEnd=to,MediaStart=p.SourceStart+(from-atVideo)*mappedRate,
      MediaPath=p.Path,MediaDuration=p.SourceDuration,MediaSecondsPerVideoSecond=mappedRate,Volume=gain*p.Volume,
      IsMuted=p.IsMuted,FadeIn=Math.Max(0,p.FadeIn*rate-(from-atVideo)),FadeOut=Math.Max(0,p.FadeOut*rate-(atVideo+p.Duration*rate-to))};
    }).Where(p=>p.SourceEnd>p.SourceStart).ToList();
   }
   var loose=PullDetachedVideoSound(doc,video.DetachedAudioGroup);
   RippleCut(doc,new List<CutRange>{new CutRange(origin,origin+cut.Length)});
   video.Start=EditDocument.Clamp(at,0,Math.Max(0,doc.Length-video.Duration));
   PlaceDetachedVideoSound(doc,video.DetachedAudioGroup,loose,video.Start-origin);
   doc.VideoClips.Add(video);
  }
  void ChangeVideoTrack(string id,bool main,double? desired=null){
   if(Doc==null)return;
   try{
    double target=main?MainTrackPlacementTime(desired??position):desired??position;
    CommitParity(new Dictionary<string,object>(),d=>{if(main)PromoteVideoLayer(d,id,target);else DemoteMainVideo(d,id,target,NewVideoCameraMode());});
    if(main){SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==id),System.Windows.Input.ModifierKeys.None,target);}
    else {
     RevealVisualLayers();
     SetTimelineTrackVisibility(TimelineOptionalTrack.Effects,true);
     SelectVideoLayer(id,position);
    }
   }catch(ArgumentException err){Status(err.Message);}
  }
  static void PromoteMotionLayer(EditDocument doc,string id,double at){
   var motion=doc.MotionClips.FirstOrDefault(c=>c.Id==id&&c.MainId==null);
   if(motion==null)throw new ArgumentException("Select an overlay animation.");
   var sound=doc.AudioClips.FirstOrDefault(c=>motion.AudioId!=null&&c.Id==motion.AudioId);
   doc.MotionClips.Remove(motion);
   if(sound!=null)doc.AudioClips.Remove(sound);
   var cut=new Cut{Id=motion.Id,Black=true,Start=motion.SourceStart,End=motion.SourceStart+motion.Duration*motion.PlaybackRate,Speed=motion.PlaybackRate};
   if(motion.MainTrackStyle!=null){motion.MainTrackStyle.Apply(cut);motion.Framed=motion.MainTrackStyle.UsesFrameStyle;}
   InsertMainCut(doc,at,cut);
   motion.MainId=cut.Id;
   doc.MotionClips.Add(motion);
   if(sound!=null)doc.AudioClips.Add(sound);
   ProjectMotion.SyncSoundtracks(doc);
  }
  static void DemoteMainMotion(EditDocument doc,string id,double at){
   var motion=doc.MotionClips.FirstOrDefault(c=>(c.Id==id||c.MainId==id)&&c.MainId!=null);
   var cut=motion==null?null:doc.Cuts.FirstOrDefault(c=>c.Id==motion.MainId);
   if(cut==null||doc.Length-2*cut.Length<-1e-8)throw new ArgumentException("Select a main animation that fits over the remaining timeline.");
   double origin=doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   var sound=doc.AudioClips.FirstOrDefault(c=>motion.AudioId!=null&&c.Id==motion.AudioId);
   doc.MotionClips.Remove(motion);
   if(sound!=null)doc.AudioClips.Remove(sound);
   RippleCut(doc,new List<CutRange>{new CutRange(origin,origin+cut.Length)});
   motion.MainTrackStyle=TransferredSceneStyle.FromCut(cut,motion.Framed);
   motion.Framed=false;
   motion.MainId=null;motion.Start=EditDocument.Clamp(at,0,Math.Max(0,doc.Length-cut.Length));
   motion.Duration=cut.Length;motion.SourceStart=cut.Start;motion.PlaybackRate=cut.Speed;
   doc.MotionClips.Add(motion);
   if(sound!=null)doc.AudioClips.Add(sound);
   ProjectMotion.SyncSoundtracks(doc);
  }
  void ChangeMotionTrack(string id,bool main,double? desired=null){
   if(Doc==null)return;
   try{
    double at=main?MainTrackPlacementTime(desired??position):desired??position;
    CommitParity(new Dictionary<string,object>(),d=>{if(main)PromoteMotionLayer(d,id,at);else DemoteMainMotion(d,id,at);});
    var moved=Doc.MotionClips.FirstOrDefault(m=>m.Id==id);
    if(moved!=null){
     if(moved.MainId!=null){SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==moved.MainId),System.Windows.Input.ModifierKeys.None,at);}
     else SelectMotionLayer(moved.Id);
    }
   }catch(ArgumentException err){Status(err.Message);}
  }
  static string StoreStillFromSticker(EditDocument doc,OverlayClip sticker,string testFolder){
   var bytes=Convert.FromBase64String(sticker.ImageData);
   if(bytes.Length>32*1024*1024)throw new ArgumentException("This sticker is too large to use on the main track.");
   string digest;
   using(var input=new MemoryStream(bytes))digest=MediaDigest(input);
   string name=digest+".png",folder=testFolder??ProjectMediaDirectory(doc);
   Directory.CreateDirectory(folder);
   string path=Path.Combine(folder,name);
   if(!File.Exists(path)){
    try{using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))output.Write(bytes,0,bytes.Length);}
    catch(IOException){if(!File.Exists(path))throw;}
   }
   using(var input=File.OpenRead(path))
    if(!String.Equals(digest,MediaDigest(input),StringComparison.Ordinal))
     throw new InvalidDataException("The project sticker does not match its content.");
   if(!doc.Assets.Any(a=>a.Id==name))doc.Assets.Add(new ProjectMedia{Id=name,FileName=name,Kind="image",Name=sticker.Name,PortablePath=testFolder==null?null:path});
   return path;
  }
  static void PromoteStickerLayer(EditDocument doc,string id,double at,string testFolder=null){
   var sticker=doc.Overlays.FirstOrDefault(o=>o.Id==id&&o.Kind=="sticker");
   if(sticker==null)throw new ArgumentException("Select an image sticker.");
   string path=StoreStillFromSticker(doc,sticker,testFolder);
   var cut=new Cut{Id=sticker.Id,Black=true,Start=sticker.SourceStart,End=sticker.SourceStart+(sticker.End-sticker.Start)*sticker.PlaybackRate,Speed=sticker.PlaybackRate,
    StillImagePath=path,StillImageName=sticker.Name,StillFramed=sticker.MainTrackFramed,OverlayStickerOrigin=sticker.Copy()};
   if(sticker.MainTrackStyle!=null){sticker.MainTrackStyle.Apply(cut);cut.StillFramed=sticker.MainTrackStyle.UsesFrameStyle;}
   doc.Overlays.Remove(sticker);
   InsertMainCut(doc,at,cut);
  }
  static void DemoteMainStill(EditDocument doc,string id,double at){
   var cut=doc.Cuts.FirstOrDefault(c=>c.Id==id&&c.StillImagePath!=null);
   if(cut==null||doc.Length-2*cut.Length<-1e-8)throw new ArgumentException("Select a main image that fits over the remaining timeline.");
   double origin=doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   var sticker=cut.OverlayStickerOrigin==null?OverlayClip.Image(cut.StillImagePath,0,cut.Length):cut.OverlayStickerOrigin.Copy();
   sticker.Name=cut.StillImageName??sticker.Name;sticker.Id=cut.Id;sticker.MainTrackFramed=cut.StillFramed;
   sticker.SourceStart=cut.Start;sticker.PlaybackRate=cut.Speed;
   sticker.MainTrackStyle=TransferredSceneStyle.FromCut(cut,cut.StillFramed);
   RippleCut(doc,new List<CutRange>{new CutRange(origin,origin+cut.Length)});
   sticker.Start=EditDocument.Clamp(at,0,Math.Max(0,doc.Length-cut.Length));sticker.End=sticker.Start+cut.Length;
   doc.Overlays.Add(sticker);
  }
  void ChangeStickerTrack(string id,bool main,double? desired=null){
   if(Doc==null)return;
   try{
    double at=main?MainTrackPlacementTime(desired??position):desired??position;
    CommitParity(new Dictionary<string,object>(),d=>{if(main)PromoteStickerLayer(d,id,at);else DemoteMainStill(d,id,at);});
    if(main){SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==id),System.Windows.Input.ModifierKeys.None,at);}
    else{int index=Doc.Overlays.FindIndex(o=>o.Id==id);if(index>=0)SelectEffect(index);}
   }catch(ArgumentException err){Status(err.Message);}
  }
  static void InsertMainCut(EditDocument d,double time,Cut inserted) {
   double duration=inserted.Length;
   if(time >= d.Length) d.Cuts.Add(inserted);
   else {
    int index;
    double source = d.SourceTime(time, out index);
    var cut = d.Cuts[index];
    if(source - cut.Start < 1e-8) d.Cuts.Insert(index,inserted);
    else {
     if(source-cut.Start < .05 || cut.End-source < .05)
      throw new ArgumentException("Insert on a boundary or leave 0.05 seconds of source on each side.");
     var right = cut.CopyRange(source,cut.End);
     cut.End = source;
     d.Cuts.Insert(index+1,inserted);
     d.Cuts.Insert(index+2,right);
     ProjectMotion.CopyMainMotion(d,cut,right);
    }
   }
   InsertTimedGap(d,time,duration);
  }
  static void InsertTimedGap(EditDocument d,double time,double duration){
   // An inserted main segment opens a real gap in video overlays, not more source footage.
   var layers=d.VideoClips.Where(v=>!v.IsCamera&&!v.FollowsRecording&&v.Start<time-1e-8&&v.End>time+1e-8).ToArray();
   if(layers.Length>0){
    var order=d.VisualLayerKeys().ToList();
    foreach(var head in layers){
     double elapsed=time-head.Start;
     var tail=head.Copy();tail.Id=Guid.NewGuid().ToString("N");tail.Start=time;tail.Duration=head.End-time;
     tail.SourceStart+=elapsed*head.PlaybackRate;head.Duration=elapsed;
     d.VideoClips.Add(tail);order.Insert(order.IndexOf("v:"+head.Id)+1,"v:"+tail.Id);
    }
    d.SetVisualLayerKeys(order);
   }
   ShiftTracks(d, t=>t>=time?t+duration:t, t=>t>time?t+duration:t);
  }

  static double RemovedTrackPrefix(double time,double end,List<CutRange> ranges){
   double at=time;
   foreach(var range in ranges){
    if(range.Start>at+1e-8)break;
    if(range.End>at)at=Math.Min(range.End,end);
    if(at>=end)break;
   }
   return at-time;
  }

  static void RippleCut(EditDocument d, List<CutRange> ranges,double? minimumOutputPiece=null) {
   double duration = d.Length, last = 0;
   var keep = new List<CutRange>();
   foreach (var range in ranges) {
    Interval(range.Start, range.End, duration);
    if (range.Start < last) throw new ArgumentException("Cut ranges overlap.");
    if (range.Start > last) keep.Add(new CutRange(last, range.Start));
    last = range.End;
   }
   if (last < duration) keep.Add(new CutRange(last, duration));
   var output = new List<Cut>();
   double offset = 0;
   foreach (var c in d.Cuts) {
    bool first = true;
    foreach (var length in keep) {
     double start = Math.Max(length.Start, offset), end = Math.Min(length.End, offset + c.Length);
     if (end <= start) continue;
     double sourceStart = c.Start + (start - offset) * c.Speed;
     double sourceEnd = Math.Min(c.End, c.Start + (end - offset) * c.Speed);
     if(minimumOutputPiece.HasValue){
      bool shortened=start>offset+1e-8||end<offset+c.Length-1e-8;
      if(shortened&&end-start<minimumOutputPiece.Value-1e-8)
       throw new ArgumentException("A cut would leave a piece shorter than one frame.");
     }else if(sourceEnd-sourceStart<.05-1e-8)
      throw new ArgumentException("A cut would leave a piece shorter than 0.05 seconds of source.");
     var part = c.CopyRange(sourceStart,sourceEnd);
     if (first) part.Id = c.Id;
     else ProjectMotion.CopyMainMotion(d,c,part);
     output.Add(part);
     first = false;
    }
    offset += c.Length;
   }
   if (output.Count == 0) throw new ArgumentException("Keep at least one recording clip.");
   d.Cuts=output;
   ApplyTimedDeletion(d,ranges,duration);
  }
  static void ApplyTimedDeletion(EditDocument d,List<CutRange> ranges,double oldDuration){
   var restoreMacTiming=ranges.Any(r=>r.End<oldDuration-1e-8);
   var zoomTiming=d.Zooms.Where(z=>restoreMacTiming&&(!z.Automatic||d.PreserveAuthoredAutomaticZooms))
    .ToDictionary(z=>z,z=>new { Start=z.Start, End=z.End, Enter=Math.Min(z.EnterDuration??z.Transition,z.End-z.Start),
     RequestedEnter=z.PreferredEnterDuration??z.EnterDuration??z.Transition,
     Exit=z.ExitDuration??z.Transition, RequestedExit=z.PreferredExitDuration??z.ExitDuration??z.Transition });
   var cameraTiming=d.CameraMoves.Where(m=>restoreMacTiming&&m.MacTiming&&(m.PreferredLeadInDuration.HasValue||m.PreferredReturnDuration.HasValue))
    .ToDictionary(m=>m,m=>new MacRippleTiming(m.Start,m.End,m.Enter,m.Exit));
   var screenTiming=d.ScreenMotions.Where(m=>restoreMacTiming&&m.PostRoll&&(m.PreferredLeadInDuration.HasValue||m.PreferredReturnDuration.HasValue))
    .ToDictionary(m=>m,m=>new MacRippleTiming(m.Start,m.End,m.Transition,m.Return));
   foreach(var video in d.VideoClips.Where(v=>!v.IsCamera&&!v.FollowsRecording))
    video.SourceStart+=RemovedTrackPrefix(video.Start,video.End,ranges)*video.PlaybackRate;
   if(ranges.Count>0&&ranges.Last().End>=oldDuration-1e-8){
    double tail=ranges.Last().Start;
    foreach(var audio in d.AudioClips.Where(a=>a.DetachedVideoGroup!=null))
     audio.Duration=Math.Min(audio.Duration,Math.Max(0,tail-audio.Start));
   }
   foreach(var audio in d.AudioClips.Where(a=>!a.FollowsRecording&&!d.MotionClips.Any(m=>m.AudioId==a.Id))){
    double removed=RemovedTrackPrefix(audio.Start,audio.End,ranges);
    audio.SourceStart+=removed*audio.PlaybackRate;
    audio.FadeIn=Math.Max(0,audio.FadeIn-removed);
   }
   RetimeTracks(d, time => time - ranges.Sum(r => Math.Max(0, Math.Min(time, r.End) - r.Start)));
   foreach(var track in d.Zooms.Where(z=>!z.Automatic||d.PreserveAuthoredAutomaticZooms).GroupBy(z=>z.Target)){
    var ordered=track.OrderBy(z=>z.Start).ThenBy(z=>z.Id,StringComparer.Ordinal).ToArray();
    for(int i=0;i<ordered.Length;i++){
     var z=ordered[i];
     if(!zoomTiming.ContainsKey(z))continue;
     var timing=zoomTiming[z];
     z.PreferredEnterDuration=timing.RequestedEnter;
     z.PreferredExitDuration=timing.RequestedExit;
     if(timing.Enter>1e-8&&ranges.Any(r=>timing.Start<r.End-1e-8&&timing.Start+timing.Enter>r.Start+1e-8)){
      z.EnterDuration=Math.Min(timing.RequestedEnter,z.End-z.Start);
      if(ranges.Any(r=>timing.Start>=r.Start-1e-8&&timing.Start<r.End-1e-8))z.EnterProgressOffset=0;
     }
     if(z.ReturnAfterEnd){
      double gap=i+1<ordered.Length?Math.Max(0,ordered[i+1].Start-z.End):Double.PositiveInfinity;
      if(gap>1d/120){
       z.ExitDuration=Math.Min(timing.RequestedExit,gap);
       if(timing.Exit<=1e-8||ranges.Any(r=>timing.End>=r.Start-1e-8&&timing.End<r.End-1e-8))z.ExitProgressOffset=0;
      }
     }
    }
   }
   if(cameraTiming.Count>0){
    var track=d.CameraMoves.OrderBy(m=>m.Start).ToArray();
    for(int i=0;i<track.Length;i++){
     var m=track[i];MacRippleTiming timing;
     if(cameraTiming.TryGetValue(m,out timing))
      timing.Restore(ranges,m.End-m.Start,i+1<track.Length?track[i+1].Start-m.End:Double.PositiveInfinity,
       m.PreferredLeadInDuration,m.PreferredReturnDuration,ref m.Enter,ref m.Exit,ref m.LeadOffset,ref m.ReturnOffset);
    }
   }
   if(screenTiming.Count>0){
    var track=d.ScreenMotions.OrderBy(m=>m.Start).ToArray();
    for(int i=0;i<track.Length;i++){
     var m=track[i];MacRippleTiming timing;
     if(screenTiming.TryGetValue(m,out timing))
      timing.Restore(ranges,m.End-m.Start,i+1<track.Length?track[i+1].Start-m.End:Double.PositiveInfinity,
       m.PreferredLeadInDuration,m.PreferredReturnDuration,ref m.Transition,ref m.Return,ref m.LeadOffset,ref m.ReturnOffset);
    }
   }
  }

  struct MacRippleTiming {
   readonly double start,end,entry,exit;
   internal MacRippleTiming(double start,double end,double entry,double exit){
    this.start=start;this.end=end;this.entry=Math.Min(entry,end-start);this.exit=exit;
   }
   internal void Restore(List<CutRange> ranges,double duration,double gap,double? preferredEntry,double? preferredExit,
    ref double entryDuration,ref double exitDuration,ref double entryOffset,ref double exitOffset){
    const double epsilon=1e-8;
    double entryStart=start,entryEnd=start+entry,returnStart=end;
    if(preferredEntry.HasValue&&entry>epsilon&&ranges.Any(r=>entryStart<r.End-epsilon&&entryEnd>r.Start+epsilon)){
     entryDuration=EditDocument.Clamp(preferredEntry.Value,0,Math.Min(5,duration));
     if(ranges.Any(r=>entryStart>=r.Start-epsilon&&entryStart<r.End-epsilon))entryOffset=0;
    }
    // Adjacent motions still transition directly into one another.
    if(preferredExit.HasValue&&gap>1d/120){
     exitDuration=EditDocument.Clamp(preferredExit.Value,0,Math.Min(5,gap));
     if(exit<=epsilon||ranges.Any(r=>returnStart>=r.Start-epsilon&&returnStart<r.End-epsilon))exitOffset=0;
    }
   }
  }

  static void ApplyPrimarySourceEdit(EditDocument d,Cut cut,double start,double end,double speed){
   double oldStart=cut.Start,oldEnd=cut.End,oldSpeed=cut.Speed,oldLength=cut.Length,oldDuration=d.Length;
   if(oldStart==start&&cut.End==end&&oldSpeed==speed)return;
   if(!new[]{start,end,speed}.All(EditDocument.Finite)||start<0||end-start<.05-1e-8||end>d.CutSourceLimit(cut)+1e-8||
    speed<.5||speed>Cut.MaxSpeed)throw new ArgumentException("Invalid main-track source bounds or speed.");
   double offset=d.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   cut.Start=start;cut.End=end;cut.Speed=speed;
   if(oldSpeed==speed&&(oldStart==start)!=(oldEnd==end)){
    double delta=cut.Length-oldLength;
    // A one-edge trim inserts or removes time at that edge; source frames on unrelated tracks do not stretch.
    double edge=oldEnd==end?offset:offset+Math.Min(oldLength,cut.Length);
    if(delta>1e-8){InsertTimedGap(d,edge,delta);return;}
    if(delta< -1e-8){ApplyTimedDeletion(d,new List<CutRange>{new CutRange(edge,edge-delta)},oldDuration);return;}
   }
   RetimeTracks(d,time=>time<=offset?time:time>=offset+oldLength?time+cut.Length-oldLength:
    offset+EditDocument.Clamp((oldStart+(time-offset)*oldSpeed-start)/speed,0,cut.Length));
  }
  static void RetimeTracks(EditDocument d, Func<double, double> map) {
   ShiftTracks(d, map, map);
  }

  static void ShiftTracks(EditDocument d, Func<double,double> mapStart, Func<double,double> mapEnd) {
   foreach (var z in d.Zooms) { z.Start = mapStart(z.Start); z.End = mapEnd(z.End); }
   foreach(var move in d.CameraMoves){
    double effectiveEnter=Math.Min(move.Enter,move.End-move.Start);
    double unusedEnter=move.Enter-effectiveEnter;
    double entryEnd=mapEnd(move.Start+effectiveEnter);
    double returnEnd=mapEnd(move.End+move.Exit);
    move.Start=mapStart(move.Start);
    move.End=mapEnd(move.End);
    move.Enter=EditDocument.Clamp(Math.Max(0,entryEnd-move.Start)+unusedEnter,0,5);
    // Zero is an authored hold. A return removed by a cut still returns to base.
    if(move.Exit>0)move.Exit=EditDocument.Clamp(returnEnd-move.End,1e-8,5);
   }
   d.CameraMoves.RemoveAll(move=>move.End<=move.Start+1e-8);
   foreach (var c in d.Overlays) { c.Start = mapStart(c.Start); c.End = mapEnd(c.End); }
   foreach (var c in d.ScreenMotions) {
    c.Start = mapStart(c.Start); c.End = mapEnd(c.End);
    if (c.AnimationStart.HasValue) c.AnimationStart = mapStart(c.AnimationStart.Value);
    if (c.AnimationEnd.HasValue) c.AnimationEnd = mapEnd(c.AnimationEnd.Value);
   }
   foreach (var c in d.Subtitles) { c.Start = mapStart(c.Start); c.End = mapEnd(c.End); }
   d.Zooms.RemoveAll(c => c.End <= c.Start + 1e-8);
   d.Overlays.RemoveAll(c => c.End <= c.Start + 1e-8);
   d.ScreenMotions.RemoveAll(c => c.End <= c.Start + 1e-8);
   d.Subtitles.RemoveAll(c => c.End <= c.Start + 1e-8);
   d.Subtitles.Sort((left, right) => left.Start.CompareTo(right.Start));
   foreach(var v in d.VideoClips){if(v.FollowsRecording)continue;double end=mapEnd(v.End);v.Start=mapStart(v.Start);v.Duration=Math.Min((v.SourceDuration-v.SourceStart)/v.PlaybackRate,end-v.Start);}
   d.VideoClips.RemoveAll(v=>v.Duration<=1e-8);
   foreach(var m in d.MotionClips){if(m.MainId!=null)continue;double end=mapEnd(m.End);m.Start=mapStart(m.Start);m.Duration=Math.Min((m.SourceDuration-m.SourceStart)/m.PlaybackRate,end-m.Start);}
   foreach(var removed in d.MotionClips.Where(m=>m.Duration<=1e-8).ToArray()){
    d.MotionClips.Remove(removed);
    d.AudioClips.RemoveAll(a=>a.Id==removed.AudioId);
   }
   ProjectMotion.TrimToProgram(d);
   foreach(var audio in d.AudioClips){
    if(audio.FollowsRecording||d.MotionClips.Any(m=>m.AudioId==audio.Id))continue;
    double end=mapEnd(audio.End);
    audio.Start=mapStart(audio.Start);
    audio.Duration=Math.Min((audio.SourceDuration-audio.SourceStart)/audio.PlaybackRate,end-audio.Start);
    audio.FadeIn=Math.Min(audio.FadeIn,audio.Duration);
    audio.FadeOut=Math.Min(audio.FadeOut,audio.Duration);
   }
   d.AudioClips.RemoveAll(a=>a.Duration<=1e-8&&!d.MotionClips.Any(m=>m.AudioId==a.Id));
   ProjectAudio.TrimToProgram(d);
   d.GenerateZooms();
  }
 }
}
