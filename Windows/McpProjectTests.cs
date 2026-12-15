using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DogSC.Windows;

namespace DogSC.Replica {
 public partial class Studio {
  static object OrderedJsonObject(object item){
   var fields=item as IDictionary<string,object>;
   if(fields!=null){
    var ordered=new SortedDictionary<string,object>(StringComparer.Ordinal);
    foreach(var pair in fields)ordered[pair.Key]=OrderedJsonObject(pair.Value);
    return ordered;
   }
   var list=item as System.Collections.IList;
   return list==null?item:list.Cast<object>().Select(OrderedJsonObject).ToArray();
  }
  static bool SameProjectJson(string one,string two){
   if(one==two)return true;
   var json=EditDocument.Serializer();
   return json.Serialize(OrderedJsonObject(json.DeserializeObject(one)))==
    json.Serialize(OrderedJsonObject(json.DeserializeObject(two)));
  }

  internal void VerifyCameraMotionInspector(string motionCameraSource){
   var originalMoves=Doc.CameraMoves;
   try{
    double unit=Doc.Length/5.0;
    var trim=new CameraMove{Start=2*unit,End=3*unit};
    Doc.CameraMoves=new List<CameraMove>{new CameraMove{Start=0,End=unit},trim,
     new CameraMove{Start=4*unit,End=5*unit}};
    ResizeCameraMove(trim,true,0);
    ResizeCameraMove(trim,false,Doc.Length);
    RequireMcp(trim.Start==unit&&trim.End==4*unit,"camera handles stop at adjacent motion boundaries");
    ResizeCameraMove(trim,false,trim.Start);
    RequireMcp(Math.Abs(trim.End-trim.Start-.05)<1e-8,"camera handles preserve the minimum length");
    var move=new CameraMove{Start=0,End=3*unit,Enter=unit,Exit=unit};
    Doc.CameraMoves=new List<CameraMove>{move};
    double junction=3.5*unit;
    var rippleCandidate=EditDocument.Deserialize(Doc.Serialize());
    RetimeTracks(rippleCandidate,t=>t-Math.Max(0,Math.Min(t-junction,.25*unit)));
    var mapped=rippleCandidate.CameraMoves.Single();
    RequireMcp(Math.Abs(mapped.Exit-.75*unit)<1e-8&&Math.Abs(mapped.Enter-unit)<1e-8,
     "camera return follows a ripple deletion inside the return phase");
   }finally{Doc.CameraMoves=originalMoves;}
   var sample=EditDocument.Deserialize(Doc.Serialize());
   sample.Cuts=new List<Cut>{new Cut{End=1}};
   sample.CameraMoves=new List<CameraMove>{new CameraMove{Start=.2,End=.6,Enter=.15,Exit=.2,Width=.4,Easing="linear"}};
   // Do not let the preceding HTML camera-slot case alter the native motion baseline.
   sample.MotionClips.Clear();
   sample.VideoClips.RemoveAll(clip=>!clip.IsCamera);
   var camera=sample.VideoClips.First(clip=>clip.IsCamera);
   camera.Path=motionCameraSource;camera.SourceDuration=ProjectVideo.Probe(motionCameraSource).SourceDuration;
   camera.Start=0;camera.Duration=1;
   var baseline=ProjectVideo.CameraBounds(sample,.1,160,90).Value;
   var target=ProjectVideo.CameraBounds(sample,.5,160,90).Value;
   RippleCut(sample,new List<CutRange>{new CutRange(.65,.75)});
   var before=ProjectVideo.CameraBounds(sample,.65-1.0/120,160,90).Value;
   var after=ProjectVideo.CameraBounds(sample,.65+1.0/120,160,90).Value;
   RequireMcp(before.Width>target.Width&&after.Width>before.Width&&after.Width<baseline.Width&&
    ProjectVideo.CameraBounds(sample,.71,160,90).Value==baseline,
    "camera return progresses across a ripple join and finishes at the original position");
   using(var bitmap=new System.Drawing.Bitmap(160,90))
   using(var painter=System.Drawing.Graphics.FromImage(bitmap))
   using(var frames=new ProjectVideo.Frames(120,CancellationToken.None)){
    foreach(double time in new[]{.65-1.0/120,.65+1.0/120,.71}){
     painter.Clear(System.Drawing.Color.Black);
     frames.Draw(painter,sample,time,bitmap.Width,bitmap.Height,true);
     var bounds=ProjectVideo.CameraBounds(sample,time,bitmap.Width,bitmap.Height).Value;
     int y=(int)(bounds.Top+bounds.Height/2);
     var red=Enumerable.Range(0,bitmap.Width).Where(x=>{
      var pixel=bitmap.GetPixel(x,y);
      return pixel.R>170&&pixel.G<75;
     }).ToArray();
     RequireMcp(red.Length>0&&Math.Abs(red.First()-Math.Max(0,bounds.Left))<=2&&
      Math.Abs(red.Last()+1-Math.Min(bitmap.Width,bounds.Right))<=2,
      "rendered camera frame follows the expected bounds around the ripple join");
    }
   }
   var cameraPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"camera\":{\"isHidden\":true,\"isMirrored\":true,\"position\":{\"x\":0.35},\"contentScale\":1.5}}");
   PatchSettings(sample,cameraPatch);
   sample=EditDocument.Deserialize(sample.Serialize());
   camera=sample.VideoClips.Single(clip=>clip.IsCamera);
   RequireMcp(camera.Hidden&&camera.Mirror&&camera.X==.35&&camera.ContentScale==1.5&&
    !ProjectVideo.CameraBounds(sample,.1,160,90).HasValue,"camera settings persist and affect the shared renderer");
   var cursorPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"cursorStyle\":{\"assetID\":\"system.touch-dot\",\"size\":2,\"clickEffectStyle\":\"none\",\"hideWhenIdle\":true}}");
   PatchSettings(sample,cursorPatch);
   var cursor=EditDocument.Deserialize(sample.Serialize()).Cursor;
   RequireMcp(cursor.Asset=="dot"&&cursor.Size==2&&cursor.ClickEffect=="none"&&cursor.HideWhenIdle,
    "Mac cursor style fields map to saved Windows cursor settings");
   sample.IndependentCursor=true;
   sample.Pointer=new List<PointerSample>{
    new PointerSample{Time=.2,X=.4,Y=.5,Visible=true,Click=true}
   };
   sample.Cursor.ClickEffect="none";
   sample.Cursor.PressesOnClick=true;
   sample.Cursor.TimeOffset=0;
   using(var motion=new MotionEvaluator(sample)){
    var pressed=motion.CursorAt(.28);
    RequireMcp(pressed.Visible&&Math.Abs(pressed.PressScale-.82)<1e-8&&pressed.X==.4&&
     motion.CursorAt(.49).PressScale==1,"cursor press scales around the hotspot independently of ripple");
   }
   var motionPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"motion\":{\"defaultZoomScale\":3.4,\"defaultZoomTransitionDuration\":0.4,\"defaultZoomEasing\":\"线性\"}}");
   PatchSettings(sample,motionPatch);
   sample.GenerateZooms();
   var auto=sample.Zooms.Single(zoom=>zoom.Automatic);
   RequireMcp(auto.Scale==3.4&&auto.Transition==.4&&auto.Easing=="linear",
    "automatic zoom creation honors the project zoom defaults");
   sample.Zooms.Clear();
   sample.Zooms.Add(new Zoom{Start=.2,End=.4,Scale=2,Transition=0,ReturnAfterEnd=true});
   sample.Validate();
   using(var zoom=new MotionEvaluator(sample))
    RequireMcp(zoom.At(.199).Zoom==1&&zoom.At(.2).Zoom==2&&zoom.At(.4).Zoom==2&&zoom.At(.401).Zoom==1,
     "zero-duration zoom cuts in at the start and resets immediately after the end");
   var exportPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"exportSettings\":{\"frameRate\":60,\"resolution\":\"原始素材\"}}");
   PatchSettings(sample,exportPatch);
   var savedExport=EditDocument.Deserialize(sample.Serialize());
   RequireMcp(savedExport.EffectiveExportFrameRate==60&&
    savedExport.ExportShortEdge(savedExport.ExportResolution)==Math.Min(sample.Width,sample.Height)/2*2,
    "project export settings persist and resolve the source dimensions");
   var audioPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"audio\":{\"microphoneVolume\":0.7,\"systemVolume\":0.3,\"isMicrophoneMuted\":true}}");
   PatchSettings(sample,audioPatch);
   var audioStyle=EditDocument.Deserialize(sample.Serialize()).Style;
   RequireMcp(audioStyle.Volume==.7&&audioStyle.RecordingGain==0&&audioStyle.SystemGain==.3,
    "recording mute preserves its level and leaves the system mix independently adjustable");
   var canvasPatch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"canvas\":{\"aspectRatio\":\"自定义\",\"customAspectRatio\":{\"width\":5,\"height\":2}}}");
   PatchSettings(sample,canvasPatch);
   var customCanvas=EditDocument.Deserialize(sample.Serialize());
   RequireMcp(SceneLayout.Aspect(customCanvas)==2.5&&
    SceneLayout.OutputSize(customCanvas,customCanvas.ExportShortEdge("1080p")).SequenceEqual(new[]{1920,768}),
    "custom canvas ratio persists and fits the 1080p preset envelope");
   var appearance=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
    "{\"canvas\":{\"borderColor\":\"#E45\",\"borderWidth\":4,\"contentPosition\":{\"x\":0.2},\"screenFrame\":\"windowDark\"}}");
   PatchSettings(sample,appearance);
   RequireMcp(sample.Style.BorderColor=="#EE4455"&&sample.Style.Border==4&&sample.Style.X==.2&&sample.Style.Frame=="dark",
    "Mac canvas appearance fields update the native Windows renderer settings");
   var legacyZoom=EditDocument.Deserialize(sample.Serialize());
   legacyZoom.Style.ZoomScreenCard=false;
   legacyZoom.Style.Crop=new CanvasCrop();
   foreach(double scale in new[]{1,1.5,2}){
    var pose=new Pose{X=.5,Y=.5,Zoom=scale};
    var layout=SceneLayout.Make(legacyZoom,1920,1080,pose);
    var content=layout.SourceToContent(.35,.45);
    var roundTrip=layout.ContentToSource(content.X,content.Y);
    var source=layout.SourcePixels(1920,1080);
    RequireMcp(Math.Abs(roundTrip.X-.35)<1e-6&&Math.Abs(roundTrip.Y-.45)<1e-6&&
     Math.Abs(source.Left-(960-960/scale))<.01,"shared source mapping preserves legacy zoom geometry");
   }
   sample.CameraMoves.Single().Enter=.9;
   RippleCut(sample,new List<CutRange>{new CutRange(.72,.78)});
   RequireMcp(Math.Abs(sample.CameraMoves.Single().Enter-.9)<1e-8,
    "cuts outside the camera entry retain its authored duration");
   tab="摄像头";
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedCameraMoveId=null;
   int original=Doc.CameraMoves.Count;
   Seek(.02);
   BuildInspector();
   var add=UI.Descendants<System.Windows.Controls.Button>(inspector)
    .Single(b=>Equals(b.Content,"＋ 添加摄像头运镜"));
   add.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.CameraMoves.Count==original+1,"camera inspector creates a timeline motion");
   RequireMcp(timeline.Children.OfType<System.Windows.Controls.Border>()
    .Count(b=>b.Cursor==System.Windows.Input.Cursors.SizeWE)==2,"selected camera motion displays both trim handles");
   var width=UI.Descendants<System.Windows.Controls.Slider>(inspector).Single(slider=>Equals(slider.Tag,"目标宽度"));
   width.Value=.42;
   RequireMcp(Doc.CameraMoves.Last().Width==.42,"camera inspector updates the authored target");
   var easing=UI.Descendants<System.Windows.Controls.ComboBox>(inspector)
    .Single(combo=>combo.Items.Contains("自定义曲线"));
   easing.SelectedItem="自定义曲线";
   var control=UI.Descendants<System.Windows.Controls.Slider>(inspector)
    .Single(slider=>Equals(slider.Tag,"控制点 X1"));
   control.Value=.31;
   RequireMcp(Doc.CameraMoves.Last().Curve.X1==.31,"camera inspector updates the custom curve");
   var copied=Doc.CameraMoves.Last();
   var json=EditDocument.Serializer();
   var snapshot=TimelineObjects(Doc).Single(item=>item.id==copied.Id);
   var patch=json.Deserialize<Dictionary<string,object>>(json.Serialize(snapshot.value));
   var candidate=EditDocument.Deserialize(Doc.Serialize());
   PatchTimelineObject(candidate,copied.Id,patch);
   var readBack=candidate.CameraMoves.Single(move=>move.Id==copied.Id);
   RequireMcp(readBack.Easing=="custom"&&readBack.Curve.X1==.31,"camera motion readback is a valid timeline update patch");
   double start=copied.Start,end=copied.End;
   string id=copied.Id;
   RequireMcp(CopyTimelineEffect(),"camera motion exposes its settings for copy");
   copied.Width=.67;
   RequireMcp(PasteTimelineEffect(true),"camera motion properties can be pasted");
   var pasted=Doc.CameraMoves.Last();
   RequireMcp(pasted.Id==id&&pasted.Start==start&&pasted.End==end&&pasted.Width==.42,
    "camera property paste preserves the destination ID and timing");
   var delete=UI.Descendants<System.Windows.Controls.Button>(inspector)
    .Single(b=>Equals(b.Content,"删除摄像头运镜"));
   delete.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.CameraMoves.Count==original,"camera inspector deletes the selected motion");
   History(false);
   RequireMcp(Doc.CameraMoves.Last().Width==.42,"undo restores deleted camera motion");
   History(false);
   RequireMcp(Doc.CameraMoves.Last().Width==.67,"undo restores camera properties before paste");
   History(false);
   RequireMcp(Doc.CameraMoves.Last().Curve==null,"undo restores the original control points");
   History(false);
   RequireMcp(Doc.CameraMoves.Last().Easing=="smooth","undo restores the original easing");
   History(false);
   History(false);
   RequireMcp(Doc.CameraMoves.Count==original,"undo restores the original camera track");
  }
  internal static void VerifyCameraMotionExport(string fixture,string output){
   var sample=StudioMedia.Import(fixture);
   sample.Cuts=new List<Cut>{new Cut{Start=1,End=2}};
   var camera=ProjectVideo.Probe(fixture);
   camera.IsCamera=true;camera.Duration=1;camera.Y=.78;camera.Width=.6;
   sample.VideoClips.Add(camera);
   sample.CameraMoves.Add(new CameraMove{Start=.2,End=.6,Enter=.15,Exit=.2,Width=.4,Y=.78,Easing="linear"});
   RippleCut(sample,new List<CutRange>{new CutRange(.65,.75)});
   sample.IndependentCursor=true;
   sample.Pointer=new List<PointerSample>{
    new PointerSample{Time=1.05,X=.5,Y=.25,Visible=true},
    new PointerSample{Time=1.2,X=.5,Y=.25,Visible=true,Click=true}
   };
   sample.Style.Opening=0;sample.Style.AutoZoom=false;sample.Style.Follow=false;
   sample.Cursor.Asset="dot";
   sample.Cursor.Size=6;
   sample.Cursor.ClickEffect="none";
   sample.Cursor.PressesOnClick=true;
   StudioRenderer.Export(sample,output,180,60,(progress,status)=>{},CancellationToken.None);
   VerifyExportCodec(sample,output,"h264");
   string hevc=Path.ChangeExtension(output,"hevc.mp4");
   try{
    var patch=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(
     "{\"exportSettings\":{\"videoCodec\":\"hevc\",\"quality\":\"compact\"}}");
    PatchSettings(sample,patch);
    StudioRenderer.Export(sample,hevc,180,30,(progress,status)=>{},CancellationToken.None);
    VerifyExportCodec(sample,hevc,"hevc");
   }finally{if(File.Exists(hevc))File.Delete(hevc);}
   var cursorAreas=new List<int>();
   foreach(int frame in new[]{9,17,32}){
    using(var data=new MemoryStream(StudioMedia.Frame(output,frame/60.0,320)))
    using(var bitmap=new System.Drawing.Bitmap(data)){
     var video=SceneLayout.Make(sample,bitmap.Width,bitmap.Height,new Pose()).Video;
     int cx=(int)(video.Left+.5*video.Width),cy=(int)(video.Top+.25*video.Height);
     int area=0;
     for(int y=cy-12;y<=cy+12;y++)
      for(int x=cx-12;x<=cx+12;x++){
       var pixel=bitmap.GetPixel(x,y);
       if(pixel.R<65&&pixel.G<65&&pixel.B<65)area++;
      }
     cursorAreas.Add(area);
    }
   }
   RequireMcp(cursorAreas[1]>10&&cursorAreas[1]<cursorAreas[0]*.85&&
    Math.Abs(cursorAreas[2]-cursorAreas[0])<cursorAreas[0]*.1,
    "encoded cursor shrinks and returns to its original size without a click ripple: "+string.Join(",",cursorAreas));
   foreach(int frame in new[]{38,40,44}){
    double time=frame/60.0;
    using(var data=new MemoryStream(StudioMedia.Frame(output,time,320)))
    using(var bitmap=new System.Drawing.Bitmap(data)){
     var bounds=ProjectVideo.CameraBounds(sample,time,bitmap.Width,bitmap.Height).Value;
     int y=(int)(bounds.Top+bounds.Height/2);
     var red=Enumerable.Range(0,bitmap.Width).Where(x=>{
      var pixel=bitmap.GetPixel(x,y);
      return pixel.R>170&&pixel.G<75;
     }).ToArray();
     RequireMcp(red.Length>0&&Math.Abs(red.First()-Math.Max(0,bounds.Left))<=5&&
      Math.Abs(red.Last()+1-Math.Min(bitmap.Width,bounds.Right))<=5,
      "encoded camera bounds near ripple join, frame "+frame);
    }
   }
  }
  internal static void VerifyImageBackgroundExport(string fixture,string output){
   var sample=StudioMedia.Import(fixture);
   sample.Cuts=new List<Cut>{new Cut{End=.3}};
   string background=Path.ChangeExtension(output,"bmp");
   try{
    using(var bitmap=new System.Drawing.Bitmap(16,16))
    using(var painter=System.Drawing.Graphics.FromImage(bitmap)){
     painter.Clear(System.Drawing.Color.Blue);
     bitmap.Save(background,System.Drawing.Imaging.ImageFormat.Bmp);
    }
    var canvas=new Dictionary<string,object>{{"imagePath",background},{"padding",150.0},{"patternOpacity",.3},{"patternScale",2.0}};
    PatchSettings(sample,new Dictionary<string,object>{{"canvas",canvas}});
    sample=EditDocument.Deserialize(sample.Serialize());
    RequireMcp(sample.Style.PatternScale==2&&sample.Style.PatternOpacity==.3,"background pattern controls persist");
    StudioRenderer.Export(sample,output,180,30,(progress,status)=>{},CancellationToken.None);
    using(var data=new MemoryStream(StudioMedia.Frame(output,.1,320)))
    using(var frame=new System.Drawing.Bitmap(data)){
     var corner=frame.GetPixel(5,5);
     RequireMcp(corner.B>210&&corner.R<40&&corner.G<40,"the selected background image is visible in the encoded canvas");
    }
   }finally{
    if(File.Exists(background))File.Delete(background);
    if(File.Exists(output))File.Delete(output);
   }
  }

  internal static void VerifyIndependentAudioMute(string recording,string system,string output){
   var sample=StudioMedia.Import(recording);
   sample.Cuts=new List<Cut>{new Cut{End=.8}};
   sample.AudioClips.Add(new AudioClip{Path=system,Name="System gain fixture",Kind="effect",
    Volume=1,Duration=.8,SourceDuration=1,FollowsRecording=true});
   sample.Style.Volume=.7;
   sample.Style.SystemVolume=.3;
   var levels=new List<double[]>();
   for(int mute=0;mute<3;mute++){
    sample.Style.IsMicrophoneMuted=mute==1;
    sample.Style.IsSystemMuted=mute==2;
    try{
     if(Path.GetExtension(output).Equals(".mp4",StringComparison.OrdinalIgnoreCase))
      StudioRenderer.Export(sample,output,180,30,(progress,status)=>{},CancellationToken.None);
     else ProjectAudio.Render(sample,output,CancellationToken.None);
     using(var decode=Media.Start("ffmpeg","-v error -ss 0.2 -i "+Media.Q(output)+
      " -t 0.4 -ac 2 -ar 48000 -f s16le pipe:1",true))
     using(var stream=new MemoryStream()){
      var errors=decode.StandardError.ReadToEndAsync();
      decode.StandardOutput.BaseStream.CopyTo(stream);
      decode.WaitForExit();
      RequireMcp(decode.ExitCode==0,"decode mixed audio: "+errors.Result);
      byte[] pcm=stream.ToArray();
      levels.Add(new[]{StereoTone(pcm,0,440),StereoTone(pcm,0,880)});
     }
    }finally{if(File.Exists(output))File.Delete(output);}
   }
   for(int track=0;track<2;track++){
    double unmuted=levels[0][track];
    double muted=levels[track+1][track];
    double otherMuted=levels[2-track][track];
    RequireMcp(unmuted>10000&&muted<unmuted*.02&&Math.Abs(otherMuted/unmuted-1)<.08,
     "independent microphone and system mute, track "+track);
   }
  }

  static void VerifyExportCodec(EditDocument doc,string output,string expected){
   using(var probe=Media.Start("ffprobe","-v error -select_streams v:0 -show_entries stream=codec_name -of csv=p=0 "+Media.Q(output),true)){
    var errors=probe.StandardError.ReadToEndAsync();
    var codec=probe.StandardOutput.ReadToEnd().Trim();
    probe.WaitForExit();
    RequireMcp(probe.ExitCode==0&&codec==expected,"encoded video codec: "+codec+" "+errors.Result);
   }
  }
  internal async Task VerifyMcpProject(string folder) {
   Directory.CreateDirectory(folder);
   string source = Path.Combine(folder, "source.mp4");
   string project = Path.Combine(folder, "test.dogscwin");

   await Task.Run(() => StudioMedia.Run(
    "-v error -y -f lavfi -i testsrc2=size=320x180:rate=30 -f lavfi -i sine=frequency=440:sample_rate=48000 -t 6 -c:a aac -c:v libx264 -pix_fmt yuv420p " + Media.Q(source),
    CancellationToken.None));
   var doc = StudioMedia.Import(source);
   doc.Cuts[0].Speed = 2;
   doc.Save(project);
   var original = File.ReadAllBytes(source);
   await Load(project);
   RequireMcp(mcpPipe == null && Doc != null, "MCP defaults to off");

   var start = new ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "DogSC.Mcp.exe")) {
    UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
    StandardOutputEncoding = McpPipe.Utf8
   };
   using (var client = Process.Start(start)) {
    try {
     var result = await McpExchange(client, "initialize", new { protocolVersion = "2025-11-25" });
     RequireMcp((string)result["protocolVersion"] == "2025-11-25", "MCP initializes");
     result = await McpExchange(client, "tools/list", new { });
     RequireMcp(((System.Collections.ArrayList)result["tools"]).Count >= 21, "legacy and expanded tools listed");
     await McpTestCall(client, "get_project", new { }, true);
     ToggleMcp();
     RequireMcp(mcpPipe != null, "listener can be enabled");

     var second = new Studio();
     try {
      second.ToggleMcp();
      RequireMcp(second.mcpPipe == null, "second editor cannot claim listener");
     } finally { second.Window.Close(); }

     await McpTestCall(client, "get_project", new { });
     long revision = mcpRevision;
     await McpTestCall(client, "delete_clip", new { project_session_id = mcpSession, revision, clip_index = 0 }, true);
     RequireMcp(undo.Count == 0 && mcpRevision == revision, "invalid deletion creates no edit");

     await McpTestCall(client, "trim_clip", new {
      project_session_id = mcpSession, revision, clip_index = 0, start_seconds = .5, end_seconds = 2.5
     });
     RequireMcp(Doc.Cuts[0].Start == 1 && Doc.Cuts[0].End == 5 && Doc.Length == 2, "trim converts 2x playback time");
     await McpTestCall(client, "split_clip", new { project_session_id = mcpSession, revision, time_seconds = 1 }, true);
     RequireMcp(Doc.Cuts.Count == 1 && undo.Count == 1, "stale edit creates no edit");

     Seek(1);
     Split();
     RequireMcp(Doc.Cuts.Count == 2, "manual split works");
     await McpTestCall(client, "add_zoom", new {
      project_session_id = mcpSession, revision = revision + 1, start_seconds = .1, end_seconds = .5, scale = 2
     }, true);
     History(false);
     RequireMcp(Doc.Cuts.Count == 1, "undo restores manual split");
     await McpTestCall(client, "split_clip", new { project_session_id = mcpSession, revision = mcpRevision, time_seconds = 1 });
     await McpTestCall(client, "delete_clip", new { project_session_id = mcpSession, revision = mcpRevision, clip_index = 1 });
     await McpTestCall(client, "add_zoom", new {
      project_session_id = mcpSession, revision = mcpRevision, start_seconds = .1, end_seconds = .95, scale = 2
     });
     RequireMcp(Doc.Cuts.Count == 1 && Doc.Cuts[0].End == 3 && Doc.Zooms.Exists(z => !z.Automatic), "edits are visible");

     mcpExporting = true;
     try {
      await McpTestCall(client, "split_clip", new { project_session_id = mcpSession, revision = mcpRevision, time_seconds = .5 }, true);
     } finally { mcpExporting = false; }
     RequireMcp(undo.Count == 4, "one undo per MCP mutation");
     string edited = Doc.Serialize();
     History(false);
     RequireMcp(!Doc.Zooms.Exists(z => !z.Automatic), "undo zoom");
     History(false);
     RequireMcp(Doc.Cuts.Count == 2, "undo delete");
     History(false);
     RequireMcp(Doc.Cuts.Count == 1 && Doc.Length == 2, "undo split");
     History(false);
     RequireMcp(Doc.Cuts.Count == 1 && Doc.Length == 3, "undo trim");
     for (int i = 0; i < 4; i++) History(true);
     RequireMcpState(Doc.Serialize(),edited,folder,"redo");
     RequireMcp(Save(), "save after redo succeeds");

     string previousSession = mcpSession;
     await Load(project);
     RequireMcp(mcpSession != previousSession, "reopen renews project session");
     RequireMcpState(Doc.Serialize(),edited,folder,"reopen");
     await McpTestCall(client, "split_clip", new { project_session_id = previousSession, revision = mcpRevision, time_seconds = .5 }, true);

     string output = Path.Combine(folder, "edited.mp4");
     string comparison = Path.Combine(folder, "without-zoom.mp4");
     var withoutZoom = EditDocument.Deserialize(edited);
     withoutZoom.Zooms.RemoveAll(z => !z.Automatic);
     await Task.Run(() => {
      StudioRenderer.Export(Doc, output, 180, 30, (value, text) => { }, CancellationToken.None);
      StudioRenderer.Export(withoutZoom, comparison, 180, 30, (value, text) => { }, CancellationToken.None);
     });
     RequireMcp(Math.Abs(StudioMedia.Import(output).Duration - 1) < .08, "export follows the edited timeline duration");
     RequireMcp(!System.Linq.Enumerable.SequenceEqual(
      StudioMedia.Frame(output, .7, 200, CancellationToken.None),
      StudioMedia.Frame(comparison, .7, 200, CancellationToken.None)), "zoom changes exported video pixels");
     RequireMcp(System.Linq.Enumerable.SequenceEqual(original, File.ReadAllBytes(source)), "source video remains byte-identical");
     await McpTestCall(client, "timeline_get", new { });
     var overviewResult=await McpExchange(client,"tools/call",new {name="project_summary",arguments=new{}});
     RequireMcp(Equals(overviewResult["isError"],false),"MCP can get the expanded footage overview");
     var overview=McpPipe.Json().Deserialize<Dictionary<string,object>>(
      (string)Map(((System.Collections.ArrayList)overviewResult["content"])[0])["text"]);
     RequireMcp(Map(overview["footage"]).ContainsKey("recordingSources")&&Map(overview["canvas"]).ContainsKey("htmlViewport")&&
      overview.ContainsKey("motionUsage")&&overview.ContainsKey("clipCounts"),"MCP retains old counts and returns native footage and template usage");
     string mainId = Doc.Cuts[0].Id;
     await McpTestCall(client, "subtitles_set", new { cues = new[] {
      new { id = "test-caption", start = .4, end = .9, text = "DogSC", secondary = "Windows" }
     }});
     await McpTestCall(client, "subtitles_update_text", new { cues = new[] {
      new { id = "test-caption", text = "Project edit" }
     }});
     RequireMcp(Doc.Subtitles[0].Start == .4 && Doc.Subtitles[0].Text == "Project edit", "caption text-only update");
     string beforeInvalid = Doc.Serialize();
     var beforeInvalidRevision = ParityRevision;
     await McpTestCall(client, "timeline_update", new { changes = new object[] {
      new { id = "test-caption", patch = new { text = "discarded" } },
      new { id = "does-not-exist", patch = new { text = "invalid" } }
     }}, true);
     RequireMcp(SameProjectJson(Doc.Serialize(),beforeInvalid) && ParityRevision == beforeInvalidRevision, "invalid batch rolls back");
     await McpTestCall(client, "timeline_cut", new { revision = ParityRevision, ranges = new[] {
      new { start = .2, end = .3 }
     }});
     RequireMcp(Doc.Cuts.Count == 2 && Doc.Cuts[0].Id == mainId &&
      Math.Abs(Doc.Subtitles[0].Start - .3) < 1e-8 && Math.Abs(Doc.Length - .9) < 1e-8, "ripple cut moves subtitle");
     await McpTestCall(client, "timeline_remove", new { ids = new[] { "test-caption" }, revision = beforeInvalidRevision }, true);
     await McpTestCall(client, "motion3d_add", new { start = .04, end = .6, rotationX = 18 });
     await McpTestCall(client, "highlight_add", new { start = .1, end = .7, x = .2, y = .2, width = .3, height = .3 });
     await McpTestCall(client, "settings_set", new { patch = new { canvas = new { padding = 10 } } });
     string canvasRevision=ParityRevision;
     await McpTestCall(client,"settings_set",new {revision=canvasRevision,patch=new {canvas=new {background="gradient",colorA="invalid"}}},true);
     RequireMcp(ParityRevision==canvasRevision&&Doc.Style.Background!="gradient","invalid canvas colors leave the entire settings patch unapplied");
     await McpTestCall(client,"settings_set",new {revision=canvasRevision,patch=new {canvas=new {
      background="gradient",colorA="#123",colorB="#ABCDEF",frame="dark",border=2,scale=1.2,x=.3,y=.7,screenFrameScale=1.2,screenFrameToolbarScale=.8,screenFrameOuterCornerRadius=25,screenFrameContentCornerRadius=10,backgroundBlur=8
     }}});
     RequireMcp(Doc.Style.Background=="gradient"&&Doc.Style.ColorA=="#112233"&&Doc.Style.ColorB=="#ABCDEF"&&
      Doc.Style.Frame=="dark"&&Doc.Style.Border==2&&Doc.Style.Scale==1.2&&Doc.Style.X==.3&&Doc.Style.Y==.7&&
      Doc.Style.ScreenFrameScale==1.2&&Doc.Style.ScreenFrameToolbarScale==.8&&
      Doc.Style.ScreenFrameOuterCornerRadius==25&&Doc.Style.ScreenFrameContentCornerRadius==10&&Doc.Style.BackgroundBlur==8,
      "canvas settings update the renderer's appearance model");
     History(false);
     RequireMcp(Doc.ScreenMotions.Count == 1 && Doc.Overlays.Count == 1 && Doc.Style.Padding == 10, "native effects and settings applied");
     double smoothing=Doc.Cursor.Smoothing;
     string cursorRevision=ParityRevision;
     await McpTestCall(client,"settings_set",new {revision=cursorRevision,patch=new {cursor=new {timeOffset=2.01}}},true);
     RequireMcp(ParityRevision==cursorRevision&&Doc.Cursor.TimeOffset==0,"invalid cursor timing makes no edit");
     await McpTestCall(client,"settings_set",new {revision=cursorRevision,patch=new {cursor=new {timeOffset=-.125}}});
     RequireMcp(Doc.Cursor.TimeOffset==-.125&&Doc.Cursor.Smoothing==smoothing,"cursor calibration is independent of smoothing");
     History(false);
     RequireMcp(Doc.Cursor.TimeOffset==0,"cursor calibration is individually undoable");
     await McpTestCall(client,"settings_set",new {revision=ParityRevision,patch=new {cursor=new {timeOffset=-.125}}});
     RequireMcp(Save(), "save expanded project");
     await Load(project);
     RequireMcp(Doc.Cursor.TimeOffset==-.125&&Doc.Cursor.Smoothing==smoothing,"cursor calibration survives reopening");
     RequireMcp(Doc.Cuts[0].Id == mainId && Doc.Subtitles[0].Id == "test-caption", "stable IDs survive reopening");

     var snap = await McpExchange(client, "tools/call", new {
      name = "canvas_snapshot", arguments = new { time = .55, maxDimension = 320 }
     });
     RequireMcp(Equals(snap["isError"], false), "canvas snapshot succeeds");
     var inline = (Dictionary<string, object>)((System.Collections.ArrayList)snap["content"])[1];
     var png = Convert.FromBase64String((string)inline["data"]);
     RequireMcp(Equals(inline["type"], "image") && Equals(inline["mimeType"], "image/png") &&
      png.Take(4).SequenceEqual(new byte[] { 137, 80, 78, 71 }), "canvas snapshot returns an inline PNG");
     var block = (Dictionary<string, object>)((System.Collections.ArrayList)snap["content"])[0];
     var snapData = McpPipe.Json().Deserialize<Dictionary<string, object>>((string)block["text"]);
     double frameTime=McpNumber(snapData,"decodedSourceTime");
     RequireMcp(Math.Abs(frameTime-McpNumber(snapData,"sourceTime"))<.04 &&
      Math.Abs(frameTime*30-Math.Round(frameTime*30))<1e-8,"snapshot reports the decoded frame PTS");
     var snapGeometry=Map(snapData["geometry"]);
     var captionBox=Map(snapData["subtitleRestingRect"]);
     RequireMcp(Items(snapGeometry,"screenQuad").Count==4 && Items(snapGeometry,"contentQuad").Count==4 &&
      McpNumber(captionBox,"width")>0 && McpNumber(captionBox,"y")+McpNumber(captionBox,"height")<=McpNumber(snapData,"height"),
      "snapshot returns matching visual and subtitle geometry");
     string snapshot = (string)snapData["path"];
     RequireMcp(File.Exists(snapshot), "snapshot PNG exists");
     File.Copy(snapshot, Path.Combine(folder, "caption-snapshot.png"));
     File.Delete(snapshot);

     string variableRate=Path.Combine(folder,"snapshot-vfr.mkv");
     await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i testsrc2=size=96x64:rate=25:duration=0.4 " +
      "-vf \"select='eq(n,0)+eq(n,2)+eq(n,8)+eq(n,9)'\" -fps_mode vfr -c:v ffv1 "+Media.Q(variableRate),
      CancellationToken.None));
     double decodedVariable=-1;
     var variableFrame=StudioMedia.Frame(variableRate,.13,96,timestamp:value=>decodedVariable=value);
     var atKnownTime=StudioMedia.Frame(variableRate,.32,96);
     RequireMcp(Math.Abs(decodedVariable-.32)<1e-8 && variableFrame.SequenceEqual(atKnownTime),
      "VFR snapshot returns the next actual decoded frame after a timestamp gap");

     var captionDoc = EditDocument.Deserialize(Doc.Serialize());
     var cleanDoc = EditDocument.Deserialize(Doc.Serialize());
     cleanDoc.Subtitles.Clear();
     string captionOutput = Path.Combine(folder, "with-caption.mp4");
     string cleanOutput = Path.Combine(folder, "without-caption.mp4");
     await Task.Run(() => {
      StudioRenderer.Export(captionDoc, captionOutput, 180, 30, (value, text) => { }, CancellationToken.None);
      StudioRenderer.Export(cleanDoc, cleanOutput, 180, 30, (value, text) => { }, CancellationToken.None);
     });
     RequireMcp(!System.Linq.Enumerable.SequenceEqual(
      StudioMedia.Frame(captionOutput, .55, 200), StudioMedia.Frame(cleanOutput, .55, 200)), "caption changes exported pixels");
     string srt = Path.Combine(folder, "captions.srt");
     await McpTestCall(client, "subtitles_export_srt", new { path = srt });
     await McpTestCall(client, "subtitles_import_srt", new { path = srt });
     RequireMcp(Doc.Subtitles[0].Text == "Project edit" && Doc.Subtitles[0].Secondary == "Windows", "SRT round trip");
     string audioPath = Path.Combine(folder, "edited.m4a");
     await McpTestCall(client, "audio_export", new { path = audioPath });
     RequireMcp(Math.Abs(Media.Duration(audioPath) - .9) < .08, "M4A follows edited output timing");

     string wave = Path.Combine(folder, "speech-wave-test.wav");
     await Task.Run(() => StudioMedia.Run(
      "-v error -n -f lavfi -i anullsrc=r=16000:cl=mono -t 0.7 -c:a pcm_s16le " + Media.Q(wave),
      CancellationToken.None));
     var fixture = new SpeechResult { session = mcpSession, key = SpeechKey(Doc), duration = .7, language = "en" };
     ReadSpeechWave(wave, fixture);
     RequireMcp(fixture.waveform.Count == 28 && fixture.pauses.Count == 1 &&
      Math.Abs(fixture.pauses[0].end - .7) < 1e-8, "waveform bins and measured silence");
     var burstLevels=Enumerable.Repeat(-90d,20).Concat(Enumerable.Repeat(-20d,3))
      .Concat(Enumerable.Repeat(-90d,20)).Concat(Enumerable.Repeat(-20d,5))
      .Concat(Enumerable.Repeat(-90d,20)).ToList();
     var burstGroups=GroupSpeechPauses(burstLevels);
     RequireMcp(burstGroups.Count==2 && Math.Abs(burstGroups[0].briefActivitySeconds-.015)<1e-8,
      "group bridges 15 ms activity and preserves the 25 ms boundary");
     var burstFixture=new SpeechResult {duration=burstLevels.Count*.005,pauseGroups=burstGroups};
     var afterBurst=McpPipe.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>(McpPipe.Json().Serialize(
      RemainingSpeechPauses(burstFixture,new System.Collections.Generic.List<CutRange>{new CutRange(.1,.115)},30)));
     var firstRetained=Map(Items(afterBurst,"candidates")[0]);
     RequireMcp(Equals(firstRetained["containsBriefActivity"],false) &&
      Math.Abs(McpNumber(firstRetained,"duration")-.2)<1e-8,
      "removing the transient preserves merged quiet but clears activity metadata");
     fixture.words.Add(new SpeechWord { i = 1, s = .15, e = .23, t = "sample" });
     fixture.words.Add(new SpeechWord { i = 2, s = .28, e = .36, t = "film" });
     speechResult = fixture;
     await McpTestCall(client, "subtitles_set_from_words", new {
      analysisId = fixture.id, cues = new[] { new { from = 1, to = 2 } }
     });
     RequireMcp(Doc.Subtitles.Count == 1 && Doc.Subtitles[0].Text == "sample film", "word IDs build a subtitle");
     var cutResponse = await McpExchange(client, "tools/call", new {
      name="timeline_cut",arguments=new {analysisId = fixture.id, wordRanges = new[] { new { from = 1, to = 2 } }}
     });
     RequireMcp(Equals(cutResponse["isError"],false),"word cut succeeds");
     var cutText=Map(((System.Collections.ArrayList)cutResponse["content"])[0]);
     var cutState=McpPipe.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>((string)cutText["text"]);
     var review=Map(cutState["cutReview"]);
     var join=Map(Items(review,"joins")[0]);
     var remaining=Map(review["remainingPauses"]);
     var pauseAfterCut=Map(Items(remaining,"candidates")[0]);
     RequireMcp(Math.Abs(McpNumber(pauseAfterCut,"end")-.49)<1e-8 &&
      Items(pauseAfterCut,"originalPieces").Count==2,"retained silence maps to edited time and preserves original pieces");
     RequireMcp(Math.Abs(McpNumber(join,"time")-.15)<1e-8 && Items(join,"leftWaveform").Count==30 &&
      McpNumber(review,"measurementStep")==.005 &&
      McpNumber(join,"retainedQuietFrames")>0 && (string)Map(join["left"])["id"]!= (string)Map(join["right"])["id"],
      "word cut returns its waveform and retained edges");
     RequireMcp(Math.Abs(Doc.Length - .69) < 1e-8, "recognized word range ripples the timeline");
     await McpTestCall(client, "subtitles_set_from_words", new {
      analysisId = fixture.id, cues = new[] { new { from = 1, to = 1 } }
     }, true);
     fixture.key=SpeechKey(Doc);
     fixture.duration=Doc.Length;
     fixture.requestedLanguage="en";
     speechResult=fixture;
     var existingResponse=await McpExchange(client,"tools/call",new {
      name="audio_analyze_edits",arguments=new {language="en",from=.1,to=.2,includeWaveform=false}
     });
     RequireMcp(Equals(existingResponse["isError"],false),"cached speech analysis succeeds");
     var existingText=Map(((System.Collections.ArrayList)existingResponse["content"])[0]);
     var existing=McpPipe.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>((string)existingText["text"]);
     var existingJoins=Items(existing,"joins");
     RequireMcp(Items(existing,"pauseGroups").Count==1,"speech analysis returns its measured pause group");
     RequireMcp(existingJoins.Count==1 && Math.Abs(McpNumber(Map(existingJoins[0]),"time")-.15)<1e-8 &&
      Items(Map(existingJoins[0]),"rightWaveform").Count>0,"existing join waveform is returned inside the requested page");
     await McpTestCall(client, "subtitles_set", new { cues = new[] {
      new { id = "after-black", start = .3, end = .5, text = "After insert" }
     }});
     double beforeBlack = Doc.Length;
     int undoBeforeBlack = undo.Count;
     await McpTestCall(client, "timeline_insert_black", new { start = 0, duration = .4, revision = ParityRevision });
     RequireMcp(Doc.Cuts[0].Black && Doc.IsBlack(.2) && !Doc.IsBlack(.5) &&
      Math.Abs(Doc.Length - beforeBlack - .4) < 1e-8 &&
      Math.Abs(Doc.Subtitles[0].Start - .7) < 1e-8 && undo.Count == undoBeforeBlack + 1,
      "black insertion shifts the timeline and is one undo");
     RequireMcp(Save(), "save black insertion");
     await Load(project);
     RequireMcp(Doc.Cuts[0].Black, "black insertion persists");
     var blackDoc = EditDocument.Deserialize(Doc.Serialize());
     string blackOutput = Path.Combine(folder, "with-black.mp4");
     await Task.Run(() => StudioRenderer.Export(blackDoc, blackOutput, 180, 30, (value, text) => { }, CancellationToken.None));
     using(var still = new MemoryStream(StudioMedia.Frame(blackOutput, .2, 160)))
     using(var blackImage = new System.Drawing.Bitmap(still)) {
      RequireMcp(new[]{0, blackImage.Width / 2, blackImage.Width - 1}.All(x => {
       var pixel = blackImage.GetPixel(x, blackImage.Height / 2);
       return pixel.R <= 8 && pixel.G <= 8 && pixel.B <= 8;
      }), "export renders black across the full frame");
     }
     RequireMcp(Math.Abs(Media.Duration(blackOutput) - blackDoc.Length) < .08, "black insertion extends export");
     string imageAsset = Path.Combine(folder, "caption-snapshot.png");
     await McpTestCall(client, "media_import", new { paths = new[] { imageAsset, audioPath }, revision = ParityRevision });
     RequireMcp(Doc.Assets.Count == 2, "media imported into project bin");
     var importedImage = Doc.Assets.Single(asset => asset.Kind == "image");
     string copiedImage = Path.Combine(ProjectMediaDirectory(Doc), importedImage.FileName);
     RequireMcp(copiedImage != imageAsset &&
      File.ReadAllBytes(copiedImage).SequenceEqual(File.ReadAllBytes(imageAsset)), "asset copy preserves original bytes");
     int beforeDuplicate = undo.Count;
     await McpTestCall(client, "media_import", new { paths = new[] { imageAsset } });
     RequireMcp(Doc.Assets.Count == 2 && undo.Count == beforeDuplicate, "retry reuses media and undo state");
     History(false);
     RequireMcp(Doc.Assets.Count == 0 && File.Exists(copiedImage), "undo removes bin entries and preserves redo media");
     History(true);
     RequireMcp(Save(), "save imported media");
     await Load(project);
     RequireMcp(Doc.Assets.Any(a => a.Id == importedImage.Id), "media IDs survive save and reopen");
     var provenance = new DownloadedMediaSource { Url = "https://example.com/image.png", SourceURL = "https://example.com/" };
     var importArgs = new System.Collections.Generic.Dictionary<string,object> { { "paths", new System.Collections.ArrayList { copiedImage } } };
     await ImportProjectMedia(importArgs, "Test source", provenance);
     var credited = Doc.Assets.Single(a => a.Id == importedImage.Id);
     RequireMcp(Doc.Assets.Count == 2 && credited.RemoteSource.SourceURL == provenance.SourceURL,
      "identical local asset gains source metadata without duplication");
     string creditedRevision = ParityRevision;
     await ImportProjectMedia(importArgs, "Test source", provenance);
     RequireMcp(ParityRevision == creditedRevision, "credited import retry is a no-op");
     await McpTestCall(client, "media_list", new { scope = "project", kind = "image" });

     string music = Path.Combine(folder, "music.wav");
     string recordedSound = Path.Combine(folder, "recorded-system.wav");
     string recordedMix = Path.Combine(folder, "recorded-system.m4a");
     string recordedPcm = Path.Combine(folder, "recorded-system.pcm");
     await Task.Run(() => {
      StudioMedia.Run("-v error -n -f lavfi -i \"aevalsrc=if(between(t\\,2\\,4)\\,0.3*sin(2*PI*660*t)\\,0):s=48000\" -t 6 " +
       Media.Q(recordedSound), CancellationToken.None);
      var soundDoc = StudioMedia.Import(source);
      soundDoc.Audio = false;
      soundDoc.AudioClips.Add(new AudioClip { Path=recordedSound, Name="System audio", Kind="effect",
       SourceDuration=6, Duration=soundDoc.Length, FollowsRecording=true, Volume=1 });
      soundDoc.Cuts = new List<Cut> {
       new Cut { Start=2, End=4, Speed=2 }, new Cut { Start=0, End=1, Black=true },
       new Cut { Start=4.5, End=5.5 }
      };
      ProjectAudio.TrimToProgram(soundDoc);
      soundDoc = EditDocument.Deserialize(soundDoc.Serialize());
      ProjectAudio.Render(soundDoc, recordedMix, CancellationToken.None);
      StudioMedia.Run("-v error -n -i " + Media.Q(recordedMix) + " -ac 1 -ar 48000 -f s16le " +
       Media.Q(recordedPcm), CancellationToken.None);
      byte[] signal = File.ReadAllBytes(recordedPcm);
      RequireMcp(signal.Length >= 3*96000 &&
       Enumerable.Range(9600, 24000).Any(i => Math.Abs((int)BitConverter.ToInt16(signal, 2*i)) > 3000) &&
       Enumerable.Range(57600, 76800).All(i => Math.Abs((int)BitConverter.ToInt16(signal, 2*i)) < 128),
       "recorded system sound follows trimmed and sped-up source, then remains silent on black and quiet cuts");
     });
     Checkpoint();
     Doc.AudioClips.Add(new AudioClip {Path=recordedSound,Name="系统声音",Kind="effect",SourceDuration=6,
      Duration=Doc.Length,FollowsRecording=true,Volume=1});
     Changed();
     var soundTab=UI.Descendants<System.Windows.Controls.Button>(Find<System.Windows.Controls.StackPanel>("RailItems"))
      .Single(b=>UI.Descendants<System.Windows.Controls.TextBlock>(b).Any(t=>t.Text=="声音"));
     soundTab.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     var systemVolume=UI.Descendants<System.Windows.Controls.Slider>(inspector)
      .Single(c=>Equals(c.Tag,"系统声音音量"));
     double sourceVolume=Doc.Style.Volume;
     systemVolume.Value=.3;
     RequireMcp(Doc.AudioClips.Single(c=>c.FollowsRecording).Volume==.3&&Doc.Style.Volume==sourceVolume,
      "Windows sound inspector lowers system audio independently");
     History(false);
     RequireMcp(Doc.AudioClips.Single(c=>c.FollowsRecording).Volume==1,"system audio volume is undoable");
     selectedCut=Doc.Cuts.FindIndex(c=>!c.Black&&c.SourcePath==null);
     RequireMcp(selectedCut>=0,"there is a recorded cut for a scoped audio edit");
     string audioCutId=Doc.Cuts[selectedCut].Id;
     BuildInspector();
     var cutVolume=UI.Descendants<System.Windows.Controls.Slider>(inspector)
      .Single(c=>Equals(c.Tag,"当前片段系统声音量"));
     double globalSystem=Doc.Style.SystemVolume;
     cutVolume.Value=.42;
     RequireMcp(Doc.Cuts.Single(c=>c.Id==audioCutId).AudioOverride.SystemVolume==.42&&Doc.Style.SystemVolume==globalSystem,
      "Windows sound inspector scopes a mix to the selected cut without editing global system sound");
     History(false);
     RequireMcp(Doc.Cuts.Single(c=>c.Id==audioCutId).AudioOverride==null,"one undo restores the inherited cut mix");
     History(false);
     await Task.Run(() => StudioMedia.Run(
      "-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000 -t 1 -c:a pcm_s16le " + Media.Q(music),
      CancellationToken.None));
     await Task.Run(()=>{
      VerifyIndependentAudioMute(source,music,Path.Combine(folder,"audio-mute-probe.m4a"));
      VerifyIndependentAudioMute(source,music,Path.Combine(folder,"audio-mute-probe.mp4"));
     });
     await McpTestCall(client, "timeline_add_audio", new { path = music, start = .12, kind = "music", volume = .6, fadeIn = .06 });
     var audioDialog=new ExportWindow(this,Doc,null);
     audioDialog.Show();
     try{await audioDialog.VerifyAudioExport(folder);}
     finally{audioDialog.Close();}
     var placedMusic = Doc.AudioClips.Single();
     await McpTestCall(client, "timeline_add_audio", new { path = music, start = .12, kind = "music" });
     RequireMcp(Doc.AudioClips.Count == 1 && Doc.AudioClips[0].Volume == .6, "music retry does not duplicate or overwrite");
     await McpTestCall(client, "timeline_update", new { changes = new[] {
      new { id = placedMusic.Id, patch = new { fadeOut = .08, volume = .7 } }
     }});
     await McpTestCall(client, "timeline_add_audio", new { path = music, start = .52, kind = "effect", volume = .2 });
     RequireMcp(Save(), "save audio track edits");
     await Load(project);
     RequireMcp(Doc.AudioClips.Count == 2 && Doc.AudioClips[0].FadeOut == .08, "mix state survives reopen");
     string mixM4a = Path.Combine(folder, "mixed.m4a");
     await McpTestCall(client, "audio_export", new { path = mixM4a });
     var mixDoc = EditDocument.Deserialize(Doc.Serialize());
     string mixMp4 = Path.Combine(folder, "mixed.mp4");
     string mixProbe = Path.Combine(folder, "mixed-probe.wav");
     await Task.Run(() => {
      StudioRenderer.Export(mixDoc, mixMp4, 180, 30, (value, text) => { }, CancellationToken.None);
      StudioMedia.Run("-v error -n -i " + Media.Q(mixMp4) + " -vn -ar 16000 -ac 1 " + Media.Q(mixProbe), CancellationToken.None);
     });
     var measured = new SpeechResult { duration = Doc.Length };
     ReadSpeechWave(mixProbe, measured);
     RequireMcp(measured.waveform[0] < -50 && measured.waveform.Skip(8).Take(4).Max() > -35,
      "music is silent before placement and audible over black in MP4");
     RequireMcp(Math.Abs(Media.Duration(mixM4a) - Doc.Length) < .08, "mixed M4A duration follows the project");
     Play();
     for (int attempt = 0; attempt < 100 && playing && position <= .15; attempt++)
      await Task.Delay(50);
     RequireMcp(mixedPlayback != null && position > .15, "WPF preview plays the mixed track against the timeline");
     Pause();
     for (int attempt = 0; attempt < 100 && playbackJobs > 0; attempt++) await Task.Delay(25);
     RequireMcp(playbackJobs == 0 && mixedPlayback == null, "mixed playback releases its temporary audio");
     await McpTestCall(client,"sound_create",new {name="Test effect",events=new[]{new {type="ding",at=0d}},start=.15});
     RequireMcp(Doc.AudioClips.Count==3,"sound generator places a real clip");
     await McpTestCall(client,"timeline_add_video",new {path=source,start=.1,width=.4,volume=.3});
     RequireMcp(Doc.VideoClips.Count==1,"video overlay added");
     await McpTestCall(client,"zoom_add",new {start=.15,end=.38,x=.5,y=.5,scale=4,target="overlayVideo"});
     RequireMcp(Doc.Zooms.Any(z=>z.Target=="overlayVideo"&&z.Scale==4),"MCP targets overlay video at up to 4x");
     var overlayZoom = Doc.Zooms.First(z=>z.Target=="overlayVideo");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=overlayZoom.Id,patch=new {enterDuration=.05,exitDuration=.12}}}});
     overlayZoom=EditDocument.Deserialize(Doc.Serialize()).Zooms.First(z=>z.Target=="overlayVideo");
     RequireMcp(overlayZoom.EnterDuration==.05 && overlayZoom.ExitDuration==.12,"independent zoom transitions survive serialization");
     await McpTestCall(client,"canvas_snapshot",new {time=.3,maxDimension=320});
     await McpTestCall(client,"template_read",new {});
     string samplePath = Path.Combine(folder, "motion-sample.wav");
     await Task.Run(() => StudioMedia.Run("-v error -n -f lavfi -i \"aevalsrc=0.2*sin(2*PI*510*t)|0.2*sin(2*PI*900*t):s=24000\" -t 0.15 -c:a pcm_s16le " +
      Media.Q(samplePath), CancellationToken.None));
     const string slotJson="{\"x\":0.1,\"y\":0.5,\"width\":0.3,\"height\":0.4,\"aspect\":1.777778,\"radius\":0.1,\"aboveGraphics\":true,\"contentScale\":1.5}";
     const string slotScript="<script type='application/json' id='dogsc-camera-slot'>";
     string motionHtml = ReadHtml(TemplatePath("Title.html")).Replace("</head>",
      "<script type='application/json' id='dogsc-sound'>[{\"type\":\"sample\",\"at\":0}]</script>" +
      "<script type='application/json' id='dogsc-samples'>{\"sample\":\"data:audio/wav;base64," +
      Convert.ToBase64String(File.ReadAllBytes(samplePath)) + "\"}</script>"+
      slotScript+slotJson+"</script></head>");
     RequireMcp(ReadMotionCameraSlot(slotScript+slotJson.Replace("0.3","1.3")+"</script>")==null,
      "out-of-canvas camera slot is rejected");
     var templateSamples = SampleScript.Match(motionHtml).Groups[2];
     var byReference = motionHtml.Remove(templateSamples.Index,templateSamples.Length).Insert(templateSamples.Index,
      "{\"$template\":\"nested/Stereo.html\"}");
     RequireMcp(EmbedReferencedSamples(byReference,path => path == "nested/Stereo.html" ? motionHtml : "") == motionHtml,
      "Mac template sample reference restores the original PCM payload");
     string packName="McpTest-"+Guid.NewGuid().ToString("N");
     string packFolder=Path.Combine(UserMotionTemplates,packName);
     string savedTemplate=Path.Combine(packFolder,"Stereo.dmhtml");
     string savedGuide=Path.Combine(packFolder,"README.md");
     string macReference=packName+"/Stereo.dmhtml";
     string libraryReference="library/"+macReference;
     Directory.CreateDirectory(packFolder);
     try {
      File.WriteAllText(savedTemplate,motionHtml);
      File.WriteAllText(savedGuide,"# Test pack\n\nPack introduction.\n\n# Details\nLong notes.");
      var templateResponse=await McpExchange(client,"tools/call",new {
       name="template_read",arguments=new {path=libraryReference,includeSource=true}
      });
      RequireMcp(Equals(templateResponse["isError"],false),"user template metadata is returned");
      var templateText=Map(((System.Collections.ArrayList)templateResponse["content"])[0]);
      var metadata=McpPipe.Json().Deserialize<System.Collections.Generic.Dictionary<string,object>>((string)templateText["text"]);
      var slot=Map(metadata["cameraSlot"]);
      RequireMcp(McpNumber(slot,"width")==.3 && McpNumber(slot,"contentScale")==1.5 &&
       Equals(slot["aboveGraphics"],true),"template exposes normalized camera slot metadata");
      RequireMcp(Items(metadata,"soundCues").Count==1 && Items(metadata,"styleGuides").Cast<object>()
       .Any(guide=>Equals(Map(guide)["introduction"],"Pack introduction.")),"template reports its sound cue and inherited style guide");
      RequireMcp(EmbedReferencedSamples(byReference.Replace("nested/Stereo.html",libraryReference),
       path=>ReadHtml(TemplatePath(path)))==motionHtml,"user library resolves Mac-style sample references");
      RequireMcp(EmbedReferencedSamples(byReference.Replace("nested/Stereo.html",macReference),
       path=>ReadHtml(TemplatePath(path)))==motionHtml,"Mac-relative .dmhtml sample references resolve in Windows");
      await McpTestCall(client,"template_read",new {path=macReference,includeSource=true});
      await McpTestCall(client,"html_create",new {name="Mac format fixture",templatePath=macReference,
       placement="overlay",start=0,duration=.5});
      RequireMcp(Doc.MotionClips.Count==1&&Doc.AudioClips.Any(a=>a.Id==Doc.MotionClips[0].AudioId),
       "a .dmhtml template opens, previews and renders its embedded score");
      History(false);
      await McpTestCall(client,"template_read",new {path="library/../Title.html"},true);
     } finally {
      File.Delete(savedTemplate);
      File.Delete(savedGuide);
      Directory.Delete(packFolder);
     }
     string mainMotionHtml=motionHtml.Replace("\"at\":0","\"at\":0.3").Replace("</body>",
      "<div id='speed-check' style='position:fixed;inset:0;z-index:99999'></div>"+
      "<script>window.dogsc={seek(t){document.getElementById('speed-check').style.background=t<0.3?'red':'lime'}}</script></body>");
     await McpTestCall(client,"html_create",new {name="main speed check",html=mainMotionHtml,placement="main",start=.1,duration=.5});
     var mainMotion=Doc.MotionClips.Single();
     string mainMotionId=mainMotion.MainId;
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=mainMotionId,
      patch=new {source=new {start=.1,end=.5,speed=2}}}}});
     var sped=EditDocument.Deserialize(Doc.Serialize());
     sped.Validate();
     var spedMotion=sped.MotionClips.Single();
     var spedAudio=sped.AudioClips.Single(a=>a.Id==spedMotion.AudioId);
     RequireMcp(spedMotion.SourceStart==.1&&spedMotion.Duration==.2&&spedAudio.SourceStart==.1&&
      spedAudio.Duration==.2&&ProjectMotion.SoundtrackSpeed(sped,spedAudio.Id)==2,"main motion and soundtrack use the same trimmed source and speed");
     await Task.Run(()=>{
      int mainIndex=sped.Cuts.FindIndex(c=>c.Id==mainMotionId);
      var speedFixture=StudioMedia.Import(source);
      speedFixture.Audio=false;
      speedFixture.AudioClips.Add(spedAudio);
      speedFixture.MotionClips.Add(spedMotion);
      speedFixture.Cuts=sped.Cuts.Take(mainIndex+1).ToList();
      string spedExport=Path.Combine(folder,"main-motion-2x.mp4");
      StudioRenderer.Export(speedFixture,spedExport,180,30,(progress,message)=>{},CancellationToken.None);
      string colorsPath=Path.Combine(folder,"main-motion-2x.rgb");
      StudioMedia.Run("-v error -n -i "+Media.Q(spedExport)+" -vf crop=2:2 -pix_fmt rgb24 -an -f rawvideo "+
       Media.Q(colorsPath),CancellationToken.None);
      byte[] colors=File.ReadAllBytes(colorsPath);
      int firstMotionFrame=(int)Math.Ceiling(spedMotion.Start*30-1e-7);
      var sampledFrames=Enumerable.Range(firstMotionFrame,colors.Length/12-firstMotionFrame);
      int greenFrame=sampledFrames.FirstOrDefault(i=>colors[i*12+1]>170&&colors[i*12]<80);
      RequireMcp(greenFrame>firstMotionFrame&&Math.Abs(greenFrame/30.0-.2)<.034&&
       sampledFrames.TakeWhile(i=>i<greenFrame).Any(i=>colors[i*12]>170&&colors[i*12+1]<80),
       "exported main HTML follows the 2x source clock");
      string spedSignal=Path.Combine(folder,"main-motion-2x.pcm");
      StudioMedia.Run("-v error -n -i "+Media.Q(spedExport)+" -ac 1 -ar 48000 -f s16le "+Media.Q(spedSignal),CancellationToken.None);
      byte[] pcm=File.ReadAllBytes(spedSignal);
      int onset=Enumerable.Range(0,pcm.Length/2).FirstOrDefault(i=>Math.Abs((int)BitConverter.ToInt16(pcm,i*2))>650);
      RequireMcp(Math.Abs(onset/48000.0-greenFrame/30.0)<.034,
       "exported soundtrack onset follows the visual change within one frame: audio "+onset/48000.0+", video "+greenFrame/30.0);
     });
     RequireMcp(SplitCutAt(.2)&&Doc.MotionClips.Count==2&&
      Doc.MotionClips.All(m=>Doc.AudioClips.Any(a=>a.Id==m.AudioId&&Math.Abs(a.SourceStart-m.SourceStart)<1e-8)),
      "splitting a main motion preserves the right-hand visual and soundtrack");
     History(false);
     History(false);
     History(false);
     await McpTestCall(client,"html_create",new {name="caption animation",html=motionHtml,placement="overlay",start=0,duration=.5});
     RequireMcp(Doc.MotionClips.Count==1,"HTML motion added");
     RequireMcp(Doc.AudioClips.Any(a => a.Id == Doc.MotionClips[0].AudioId && File.Exists(a.Path)),
      "embedded HTML score generates an audio clip");
     var motionId=Doc.MotionClips[0].Id;
     var originalScore=Doc.AudioClips.Single(a=>a.Id==Doc.MotionClips[0].AudioId);
     var movedScoreHtml=motionHtml.Replace("\"at\":0","\"at\":0.25");
     await McpTestCall(client,"html_update",new {id=motionId,html=movedScoreHtml});
     var revisedMotion=EditDocument.Deserialize(Doc.Serialize());
     var revisedScore=revisedMotion.AudioClips.Single(a=>a.Id==revisedMotion.MotionClips[0].AudioId);
     RequireMcp(revisedMotion.MotionClips[0].Id==motionId&&revisedScore.Id==originalScore.Id&&
      revisedScore.Path!=originalScore.Path&&File.Exists(revisedScore.Path),
      "HTML source replacement updates the embedded soundtrack without replacing the timeline instance");
     string updatedScorePcm=Path.Combine(folder,"updated-motion-score.pcm");
     await Task.Run(()=>StudioMedia.Run("-v error -n -i "+Media.Q(revisedScore.Path)+
      " -ac 1 -ar 24000 -f s16le "+Media.Q(updatedScorePcm),CancellationToken.None));
     byte[] updatedSignal=File.ReadAllBytes(updatedScorePcm);
     RequireMcp(Enumerable.Range(0,3600).All(i=>Math.Abs((int)BitConverter.ToInt16(updatedSignal,i*2))<64)&&
      Enumerable.Range(6600,1800).Any(i=>Math.Abs((int)BitConverter.ToInt16(updatedSignal,i*2))>1000),
      "updated cue moves the actual soundtrack samples");
     History(false);
     RequireMcp(Doc.AudioClips.Single(a=>a.Id==originalScore.Id).Path==originalScore.Path&&
      Doc.MotionClips[0].Html==motionHtml,"one undo restores HTML and sound together");
     string mutedMotionHtml=motionHtml.Replace("[{\"type\":\"sample\",\"at\":0}]","[]");
     await McpTestCall(client,"html_update",new {id=motionId,html=mutedMotionHtml});
     RequireMcp(Doc.MotionClips[0].AudioId==null&&!Doc.AudioClips.Any(a=>a.Id==originalScore.Id),
      "an empty replacement score removes the linked soundtrack");
     History(false);
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=motionId,patch=new {
      timing=new {start=.1,duration=.2},sourceStart=.11,soundtrack=new {volume=.35}
     }}}});
     var retimedAudio=Doc.AudioClips.Single(a=>a.Id==originalScore.Id);
     RequireMcp(retimedAudio.Start==.1&&retimedAudio.Duration==.2&&retimedAudio.SourceStart==.11&&
      retimedAudio.Volume==.35,"overlay motion timing, source trim and independent gain follow one patch");
     History(false);
     RequireMcp(Doc.AudioClips.Single(a=>a.Id==originalScore.Id).Start==0&&
      Doc.AudioClips.Single(a=>a.Id==originalScore.Id).Volume==1,"retimed soundtrack and gain undo with the motion");
     var motionPath=MotionSourcePath(Doc,Doc.MotionClips[0].Html,Doc.MotionClips[0].AssetId);
     var preview = await McpExchange(client, "tools/call", new {
      name = "html_preview", arguments = new { path=motionPath, times=new[]{0d,.3} }
     });
     RequireMcp(Equals(preview["isError"], false), "HTML preview succeeds");
     var frames = ((System.Collections.ArrayList)preview["content"]).Cast<Dictionary<string,object>>()
      .Where(frame => Equals(frame["type"], "image")).ToArray();
     RequireMcp(frames.Length == 2 && frames.All(frame => Equals(frame["mimeType"], "image/png")) &&
      !Equals(frames[0]["data"], frames[1]["data"]), "HTML preview returns two distinct inline PNGs");
     string cameraSource=Path.Combine(folder,"camera-test.mp4");
     string linkedSource=Path.Combine(folder,"camera-linked-test.mp4");
     await Task.Run(()=>{
      StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=96x64:r=30:d=1 "+
       "-f lavfi -i color=c=lime:s=96x64:r=30:d=1 -filter_complex concat=n=2:v=1:a=0 "+
       "-c:v libx264 -pix_fmt yuv420p "+Media.Q(linkedSource),CancellationToken.None);
      var linkedDoc=StudioMedia.Import(source);
      var clip=ProjectVideo.Probe(linkedSource);
      clip.IsCamera=true;clip.FollowsRecording=true;
      linkedDoc.VideoClips.Add(clip);
      linkedDoc.Cuts=new List<Cut> {
       new Cut { Start=.5,End=1.8,Speed=2 },new Cut { Start=0,End=.4,Black=true },
       new Cut { Start=.1,End=.5 }
      };
      ProjectVideo.TrimToProgram(linkedDoc);
      linkedDoc=EditDocument.Deserialize(linkedDoc.Serialize());
      using(var reader=new ProjectVideo.Frames(30,CancellationToken.None))
      using(var bitmap=new System.Drawing.Bitmap(160,90))
      using(var graphics=System.Drawing.Graphics.FromImage(bitmap)){
       reader.Draw(graphics,linkedDoc,.10,160,90,true);
       var red=bitmap.GetPixel(80,45);
       reader.Draw(graphics,linkedDoc,.45,160,90,true);
       var green=bitmap.GetPixel(80,45);
       graphics.Clear(System.Drawing.Color.Black);
       reader.Draw(graphics,linkedDoc,.85,160,90,true);
       var black=bitmap.GetPixel(80,45);
       reader.Draw(graphics,linkedDoc,1.15,160,90,true);
       var reordered=bitmap.GetPixel(80,45);
       RequireMcp(red.R>170&&green.G>170&&black.R+black.G+black.B==0&&reordered.R>170&&
        !ProjectVideo.CameraBounds(linkedDoc,.85,160,90).HasValue,
        "recorded camera follows cut speed, hides on black, and rewinds on a reordered cut");
      }
     });
     await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=96x64:r=30:d=0.6 "+
      "-vf drawbox=x=0:y=0:w=30:h=64:color=blue:t=fill "+
      "-c:v libx264 -pix_fmt yuv420p "+Media.Q(cameraSource),CancellationToken.None));
     await McpTestCall(client,"timeline_add_video",new {path=cameraSource,start=0d,role="camera",volume=0d});
     RequireMcp(Doc.VideoClips.Count(v=>v.IsCamera)==1,"video can act as an independent camera");
     VerifyCameraMotionInspector(linkedSource);
     string cameraId=Doc.VideoClips.Single(v=>v.IsCamera).Id;
     string slotBefore=Doc.Serialize();
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=motionId,patch=new {cameraSlot=new {width=1}}}}},true);
     string slotAfter=Doc.Serialize();
     if(slotBefore!=slotAfter){
      File.WriteAllText(Path.Combine(folder,"invalid-slot-before.json"),slotBefore);
      File.WriteAllText(Path.Combine(folder,"invalid-slot-after.json"),slotAfter);
     }
     RequireMcp(SameProjectJson(slotAfter,slotBefore),"invalid camera slot edit leaves the project unchanged");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=motionId,patch=new {
      cameraSlot=new {width=.2,contentScale=(object)null}
     }}}});
     var slotDoc=EditDocument.Deserialize(Doc.Serialize());
     var slotCamera=slotDoc.VideoClips.Single(c=>c.IsCamera);
     slotCamera.ContentScale=2;
     slotCamera.ContentX=.3;
     slotCamera.ContentY=.7;
     var inheritedSlot=ActiveCameraSlot(slotDoc,.25,320,180,slotCamera);
     RequireMcp(Math.Abs(inheritedSlot.Rect.Width-64)<.01&&inheritedSlot.ContentScale==2&&
      inheritedSlot.ContentX==.3&&inheritedSlot.ContentY==.7,"camera slot edit persists and inherits framing omitted from its metadata");
     History(false);
     RequireMcp(Doc.MotionClips.Single(m=>m.Id==motionId).CameraSlot==null,"camera slot edit is undoable");
     var cameraTab=UI.Descendants<System.Windows.Controls.Button>(Find<System.Windows.Controls.StackPanel>("RailItems"))
      .Single(b=>UI.Descendants<System.Windows.Controls.TextBlock>(b).Any(t=>t.Text=="摄像头"));
     cameraTab.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     var mirrorControl=UI.Descendants<System.Windows.Controls.CheckBox>(inspector).Single(c=>Equals(c.Content,"水平镜像"));
     mirrorControl.IsChecked=true;
     mirrorControl.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     var scaleControl=UI.Descendants<System.Windows.Controls.Slider>(inspector).Single(c=>Equals(c.Tag,"取景倍率"));
     scaleControl.Value=2;
     RequireMcp(Doc.VideoClips.Single(v=>v.IsCamera).Mirror&&Doc.VideoClips.Single(v=>v.IsCamera).ContentScale==2,
      "Windows camera inspector changes the live project");
     History(false);
     RequireMcp(Doc.VideoClips.Single(v=>v.IsCamera).ContentScale==1,"camera inspector scale is undoable");
     History(false);
     RequireMcp(!Doc.VideoClips.Single(v=>v.IsCamera).Mirror,"camera inspector mirror is undoable");
     string beforeFraming=Doc.Serialize();
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=cameraId,patch=new {contentScale=5}}}},true);
     RequireMcp(SameProjectJson(Doc.Serialize(),beforeFraming),"invalid camera framing leaves the project unchanged");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=cameraId,
      patch=new {contentScale=4,contentPosition=new {x=0,y=.5}}}}});
     var framed=EditDocument.Deserialize(Doc.Serialize());
     framed.VideoClips.RemoveAll(v=>!v.IsCamera);
     framed.MotionClips.Clear();
     var cameraFrame=ProjectVideo.CameraBounds(framed,.25,160,90).Value;
     using(var reader=new ProjectVideo.Frames(30,CancellationToken.None))
     using(var bitmap=new System.Drawing.Bitmap(160,90))
     using(var device=System.Drawing.Graphics.FromImage(bitmap)){
      reader.Draw(device,framed,.25,160,90,true);
      var center=bitmap.GetPixel((int)(cameraFrame.Left+cameraFrame.Width/2),(int)(cameraFrame.Top+cameraFrame.Height/2));
      RequireMcp(center.B>160&&center.G<70,"camera framing samples the selected source area after reopening");
     }
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=cameraId,
      patch=new {contentScale=1,contentPosition=new {x=.5,y=.5}}}}});
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=cameraId,patch=new {mirror=true}}}});
     var mirrored=EditDocument.Deserialize(Doc.Serialize());
     RequireMcp(mirrored.VideoClips.Single(v=>v.IsCamera).Mirror,"camera mirror survives project reopen");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new {id=cameraId,patch=new {mirror=false}}}});
     var native=EditDocument.Deserialize(Doc.Serialize());
     foreach(var sample in new[]{mirrored,native}){
      bool flipped=sample.VideoClips.Single(v=>v.IsCamera).Mirror;
      sample.VideoClips.RemoveAll(v=>!v.IsCamera);
      sample.MotionClips.Clear();
      var bounds=ProjectVideo.CameraBounds(sample,.25,160,90).Value;
      using(var reader=new ProjectVideo.Frames(30,CancellationToken.None))
      using(var bitmap=new System.Drawing.Bitmap(160,90))
      using(var device=System.Drawing.Graphics.FromImage(bitmap)){
       reader.Draw(device,sample,.25,160,90,true);
       var left=bitmap.GetPixel((int)(bounds.Left+bounds.Width*.18),(int)(bounds.Top+bounds.Height*.5));
       var right=bitmap.GetPixel((int)(bounds.Left+bounds.Width*.82),(int)(bounds.Top+bounds.Height*.5));
       RequireMcp(flipped?left.G>160&&right.B>160:left.B>160&&right.G>160,
        "camera mirror flips the content inside its existing rectangle");
      }
     }
     var cameraResponse=await McpExchange(client,"tools/call",new {
      name="canvas_snapshot",arguments=new {time=.25,maxDimension=320}
     });
     RequireMcp(Equals(cameraResponse["isError"],false),"camera slot snapshot succeeds");
     var cameraText=Map(((System.Collections.ArrayList)cameraResponse["content"])[0]);
     var cameraInfo=McpPipe.Json().Deserialize<Dictionary<string,object>>((string)cameraText["text"]);
     var cameraRect=Map(cameraInfo["cameraRect"]);
     RequireMcp(Math.Abs(McpNumber(cameraRect,"x")-32)<.1 &&
      Math.Abs(McpNumber(cameraRect,"width")-96)<.1,"snapshot exposes the projected camera slot rectangle");
     var entering=ProjectVideo.CameraBounds(Doc,.125,320,180);
     var leaving=ProjectVideo.CameraBounds(Doc,.375,320,180);
     RequireMcp(entering.HasValue&&leaving.HasValue&&Math.Abs(entering.Value.Width-168)<.1&&
      Math.Abs(leaving.Value.Width-168)<.1,"camera eases between the inset and slot on entry and exit");
     var overlapDoc=EditDocument.Deserialize(Doc.Serialize());
     overlapDoc.MotionClips.Add(new HtmlMotionClip {Name="Overlap",Start=.2,Duration=.15,SourceDuration=.15,
      Html=overlapDoc.MotionClips[0].Html.Replace("\"width\":0.3","\"width\":0.2")});
     var beforeOverlap=ProjectVideo.CameraBounds(overlapDoc,.199999,320,180).Value;
     var atOverlap=ProjectVideo.CameraBounds(overlapDoc,.2,320,180).Value;
     var middleOverlap=ProjectVideo.CameraBounds(overlapDoc,.275,320,180).Value;
     var endOverlap=ProjectVideo.CameraBounds(overlapDoc,.349999,320,180).Value;
     var afterOverlap=ProjectVideo.CameraBounds(overlapDoc,.350001,320,180).Value;
     RequireMcp(Math.Abs(beforeOverlap.Width-atOverlap.Width)<.1 && Math.Abs(middleOverlap.Width-64)<.1 &&
      Math.Abs(endOverlap.Width-afterOverlap.Width)<.1,"overlapping motion slots hand off the camera without jumping");
     var cameraWithoutSlot=ProjectVideo.CameraBounds(Doc,.55,320,180);
     RequireMcp(cameraWithoutSlot.HasValue && Math.Abs(cameraWithoutSlot.Value.Width-240)<.1 &&
      Math.Abs(cameraWithoutSlot.Value.X-40)<.1,"outside the slot the camera exposes its normal bounds");
     var hiddenCameraDoc=EditDocument.Deserialize(Doc.Serialize());
     hiddenCameraDoc.VideoClips.Single(v=>!v.IsCamera).CameraMode="hidden";
     RequireMcp(!ProjectVideo.CameraBounds(hiddenCameraDoc,.3,320,180).HasValue,"foreground hidden mode removes camera geometry");
     var layeredDoc=EditDocument.Deserialize(Doc.Serialize());
     layeredDoc.Audio = false;
     layeredDoc.AudioClips.RemoveAll(a => a.Id != layeredDoc.MotionClips[0].AudioId);
     foreach(var overlay in layeredDoc.VideoClips) overlay.Volume = 0;
     string layeredOutput = Path.Combine(folder, "video-and-html.mp4");
     string videoOutput = Path.Combine(folder, "video-only.mp4");
     string stereoPcm = Path.Combine(folder, "motion-stereo.pcm");
     await Task.Run(() => {
      StudioRenderer.Export(layeredDoc, layeredOutput, 180, 30, (value, text) => { }, CancellationToken.None);
      StudioMedia.Run("-v error -n -ss 0.025 -i " + Media.Q(layeredOutput) +
       " -t 0.1 -map 0:a:0 -ar 48000 -ac 2 -f s16le " + Media.Q(stereoPcm), CancellationToken.None);
      layeredDoc.MotionClips[0].Html=layeredDoc.MotionClips[0].Html.Replace("</head>","<style>h1{visibility:hidden}</style></head>");
      layeredDoc.MotionClips[0].AudioId=null;
      layeredDoc.AudioClips.Clear();
      StudioRenderer.Export(layeredDoc, videoOutput, 180, 30, (value, text) => { }, CancellationToken.None);
     });
     var stereo = File.ReadAllBytes(stereoPcm);
     RequireMcp(stereo.Length >= 16000 &&
      StereoTone(stereo,0,510) > 5 * Math.Max(1,StereoTone(stereo,1,510)) &&
      StereoTone(stereo,1,900) > 5 * Math.Max(1,StereoTone(stereo,0,900)),
      "embedded stereo WAV preserves distinct left and right channels in MP4");
     using (var full = new MemoryStream(StudioMedia.Frame(layeredOutput, .3, 320)))
     using (var videoOnly = new MemoryStream(StudioMedia.Frame(videoOutput, .3, 320)))
     using (var fullFrame = new System.Drawing.Bitmap(full))
     using (var videoFrame = new System.Drawing.Bitmap(videoOnly)) {
      var cameraPixel=fullFrame.GetPixel(80,126);
      RequireMcp(cameraPixel.G>160&&cameraPixel.R<75&&cameraPixel.B<75,"camera slot is visible at the declared location in MP4");
      int videoPixels = 0, changedPixels = 0;
      for (int y = 0; y < videoFrame.Height; y++)
       for (int x = 0; x < videoFrame.Width; x++) {
        var v = videoFrame.GetPixel(x,y);
        var f = fullFrame.GetPixel(x,y);
        if (Math.Max(v.R, Math.Max(v.G,v.B)) > 32) videoPixels++;
        if (Math.Abs(f.R-v.R)+Math.Abs(f.G-v.G)+Math.Abs(f.B-v.B) > 45) changedPixels++;
       }
      RequireMcp(videoPixels > 500, "overlay video is visible during black main-track span");
      RequireMcp(changedPixels > 100, "HTML motion contributes pixels to exported MP4");
     }
     string addedRecording=Path.Combine(folder,"second-recording.mp4");
     await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x240:r=24:d=1 "+
      "-f lavfi -i sine=frequency=997:sample_rate=48000:duration=1 -c:a aac "+
      "-c:v libx264 -pix_fmt yuv420p "+Media.Q(addedRecording),CancellationToken.None));
     var multiSource=StudioMedia.Import(source);
     multiSource.Cuts[0].End=.4;
     SetDocument(multiSource);
     await AppendRecording(addedRecording);
     RequireMcp(Doc.Cuts.Count==2&&Doc.RecordingPath(Doc.Cuts[1])==addedRecording,"appending references a second original recording");
     History(false);
     string multiRevision=ParityRevision;
     string beforeBadAdd=Doc.Serialize();
     await McpTestCall(client,"timeline_add_recording",new {path=addedRecording,revision="stale"},true);
     await McpTestCall(client,"timeline_add_recording",new {path=addedRecording,start=.01,revision=multiRevision},true);
     RequireMcp(SameProjectJson(Doc.Serialize(),beforeBadAdd)&&ParityRevision==multiRevision,"rejected recording insertions leave state and revision intact");
     await McpTestCall(client,"timeline_add_recording",new {path=addedRecording,start=.2,revision=multiRevision});
     RequireMcp(Doc.Cuts.Count==3&&Doc.Cuts[1].SourcePath==addedRecording&&
      Math.Abs(Doc.Cuts[0].End-.2)<1e-8&&Math.Abs(Doc.Cuts[2].Start-.2)<1e-8,
      "MCP inserts an independent recording between two retained parts of the original");
     History(false);
     await McpTestCall(client,"timeline_add_recording",new {path=addedRecording,revision=ParityRevision});
     RequireMcp(Doc.Cuts.Count==2&&Doc.Cuts[1].SourcePath==addedRecording,"MCP appends when start is omitted");
     var sourceSnapshot=await McpExchange(client,"tools/call",new {
      name="canvas_snapshot",arguments=new {time=.75,view="source",maxDimension=96}
     });
     RequireMcp(Equals(sourceSnapshot["isError"],false),"appended portrait source snapshot succeeds");
     var sourcePayload=Map(((System.Collections.ArrayList)sourceSnapshot["content"])[0]);
     var sourceMetadata=Map(McpPipe.Json().DeserializeObject((string)sourcePayload["text"]));
     string frameFile=(string)sourceMetadata["path"];
     try{
      RequireMcp(Equals(sourceMetadata["sourcePath"],addedRecording)&&
       McpNumber(sourceMetadata,"width")==64&&McpNumber(sourceMetadata,"height")==96,
       "a portrait source returns its own path and fits the requested longest edge: "+sourcePayload["text"]);
      using(var portrait=new System.Drawing.Bitmap(frameFile))
       RequireMcp(portrait.Width==64&&portrait.Height==96&&portrait.GetPixel(32,48).G>160,
        "portrait snapshot preserves source pixels and aspect ratio");
     }finally{File.Delete(frameFile);}
     RequireMcp(SplitCutAt(.8)&&Doc.Cuts.Skip(1).All(c=>c.SourcePath==addedRecording),"split preserves the appended recording reference");
     var multiPath=Path.Combine(folder,"multiple-recordings.dogscwin");
     await Task.Run(()=>{
      string cameraFixture=Path.Combine(folder,"camera-linked-test.mp4");
      EffectsTests.VerifyCameraPixels(cameraFixture,addedRecording);
      VerifyCameraMotionExport(cameraFixture,Path.Combine(folder,"camera-motion-ripple.mp4"));
      VerifyImageBackgroundExport(cameraFixture,Path.Combine(folder,"image-background.mp4"));
     });
     Doc.Save(multiPath);
     var reopenedMulti=EditDocument.Deserialize(File.ReadAllText(multiPath));
     reopenedMulti.Validate();
     dirty=false;
     await Load(multiPath);
     RecordingFilm firstFilm=null,secondFilm=null;
     for(int attempt=0;attempt<100;attempt++){
      if(recordingFilms.TryGetValue(source,out firstFilm)&&recordingFilms.TryGetValue(addedRecording,out secondFilm)&&
        firstFilm.Frames.Count==8&&secondFilm.Frames.Count==8&&firstFilm.Wave!=null&&secondFilm.Wave!=null)break;
      await Task.Delay(50);
     }
     RequireMcp(firstFilm!=null&&secondFilm!=null&&firstFilm.Frames.Count==8&&secondFilm.Frames.Count==8&&
      firstFilm.Wave!=null&&secondFilm.Wave!=null,"both sources restore independent thumbnail and waveform caches after reopening");
     var thumbnail=new System.Windows.Media.Imaging.FormatConvertedBitmap(secondFilm.Frames[0],
      System.Windows.Media.PixelFormats.Bgr32,null,0);
     var color=new byte[4];
     thumbnail.CopyPixels(new System.Windows.Int32Rect(80,80,1,1),color,4,0);
     RequireMcp(color[1]>160&&color[2]<80,"the appended source thumbnail is decoded from its own file");
     var joinFixture=new SpeechResult {session=mcpSession,key=SpeechKey(Doc),duration=Doc.Length,language="en"};
     var firstJoin=Map(McpPipe.Json().DeserializeObject(McpPipe.Json().Serialize(
      ExistingSpeechJoins(Doc,joinFixture,0,Doc.Length).First())));
     RequireMcp(Equals(Map(firstJoin["left"])["sourcePath"],source)&&
      Equals(Map(firstJoin["right"])["sourcePath"],addedRecording),"speech splice review identifies both recording files");
     string replacedRecording=Path.Combine(folder,"replacement-recording.mp4");
     File.Copy(addedRecording,replacedRecording);
     File.SetLastWriteTimeUtc(replacedRecording,File.GetLastWriteTimeUtc(addedRecording));
     speechResult=joinFixture;
     Checkpoint();
     foreach(var added in Doc.Cuts.Where(c=>c.SourcePath==addedRecording))added.SourcePath=replacedRecording;
     Changed();
     RequireMcp(speechResult==null&&SpeechKey(Doc)!=joinFixture.key,
      "replacing an auxiliary recording invalidates speech analysis with identical durations and timestamps");
     History(false);
     var multiExport=Path.Combine(folder,"multiple-recordings.mp4");
     await Task.Run(()=>StudioRenderer.Export(reopenedMulti,multiExport,180,30,(fraction,phase)=>{},CancellationToken.None));
     using(var raw=new MemoryStream(StudioMedia.Frame(multiExport,.75,160)))
     using(var image=new System.Drawing.Bitmap(raw)){
      var center=image.GetPixel(80,45);
      RequireMcp(center.G>160&&center.R<80,"mixed-dimension second recording contributes pixels to the exported main track");
     }
     var splitZoom=new Zoom {Start=.10,End=.70,Scale=2,EnterDuration=0,ExitDuration=.2,Easing="linear",ReturnAfterEnd=true};
     Doc.Zooms.Add(splitZoom);
     selectedCut=selectedOverlay=selectedScreen=-1;
     selectedVideoLayerId=selectedMotionLayerId=selectedProjectAudioId=selectedSubtitleId=null;
     selectedZoom=Doc.Zooms.IndexOf(splitZoom);
     int primaryCount=Doc.Cuts.Count,zoomCount=Doc.Zooms.Count,undoBeforeZoomSplit=undo.Count;
     Seek(.18);
     Find<System.Windows.Controls.Button>("Split").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(Doc.Zooms.Count==zoomCount&&Doc.Cuts.Count==primaryCount&&undo.Count==undoBeforeZoomSplit,
      "split button rejects a zoom-side shorter than 0.16 seconds without touching the main track");
     Seek(.30);
     Find<System.Windows.Controls.Button>("Split").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(Doc.Zooms.Count==zoomCount+1&&Doc.Cuts.Count==primaryCount&&undo.Count==undoBeforeZoomSplit+1,
      "split button adds one zoom clip, leaves the main track intact and creates one undo");
     var rightZoom=Doc.Zooms[selectedZoom];
     RequireMcp(splitZoom.End==.30&&splitZoom.ExitDuration==0&&rightZoom.Id!=splitZoom.Id&&rightZoom.Start==.30&&
      rightZoom.End==.70&&rightZoom.EnterDuration==.15&&rightZoom.PreferredEnterDuration==0&&rightZoom.ExitDuration==.2,
      "split keeps the left ID, retains authored durations and selects the new right zoom");
     string splitProject=Path.Combine(folder,"split-manual-zoom.dogscwin");
     Doc.Save(splitProject);
     var reopenedSplit=EditDocument.ReadProject(splitProject);
     var savedRight=reopenedSplit.Zooms.Single(z=>z.Id==rightZoom.Id);
     RequireMcp(reopenedSplit.Zooms.Single(z=>z.Id==splitZoom.Id).ExitDuration==0&&savedRight.EnterDuration==.15,
      "save and reopen retain the dormant left return and right hand-off duration");
     using(var evaluation=new MotionEvaluator(reopenedSplit)){
      RequireMcp(Math.Abs(evaluation.At(.299).Zoom-evaluation.At(.301).Zoom)<.001,
       "touching split zooms preserve the held viewport at their junction");
      savedRight.Scale=3;
      RequireMcp(Math.Abs(evaluation.At(.375).Zoom-2.5)<.01,
       "retargeted right zoom pans from the preceding split half across its hand-off");
     }
     History(false);
     RequireMcp(Doc.Zooms.Count==zoomCount&&Doc.Zooms.Single(z=>z.Id==splitZoom.Id).End==.70,
      "one undo restores the unsplit zoom");
     Doc.Zooms.RemoveAll(z=>z.Id==splitZoom.Id);
     var phaseSplit=new Zoom {Start=.10,End=.70,Scale=2,X=.53,EnterDuration=.4,ExitDuration=.2,
      PreferredEnterDuration=.4,PreferredExitDuration=.2,EnterProgressOffset=.25,ExitProgressOffset=.50,Easing="linear",ReturnAfterEnd=true};
     Doc.Zooms.Add(phaseSplit);
     selectedZoom=Doc.Zooms.IndexOf(phaseSplit);
     int pendingUndo=undo.Count;
     using(var unsplit=new MotionEvaluator(Doc))
      RequireMcp(Math.Abs(unsplit.At(.30).Zoom-1.625)<1e-8,"nonzero-phase fixture playhead is inside the original entrance");
     Seek(.30);
     Find<System.Windows.Controls.Button>("Split").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(Doc.Cuts.Count==primaryCount&&Doc.Zooms.Count==zoomCount+1&&undo.Count==pendingUndo+1,
      "nonzero-phase split edits only the zoom track in one transaction");
     string splitPhaseId=Doc.Zooms[selectedZoom].Id;
     string phaseSplitProject=Path.Combine(folder,"split-nonzero-zoom-entrance.dogscwin");
     Doc.Save(phaseSplitProject);
     var savedPhaseSplit=EditDocument.ReadProject(phaseSplitProject);
     var phaseLeft=savedPhaseSplit.Zooms.Single(z=>z.Id==phaseSplit.Id);
     var phaseRight=savedPhaseSplit.Zooms.Single(z=>z.Id==splitPhaseId);
     RequireMcp(phaseLeft.End==.30&&phaseLeft.EnterDuration==.4&&phaseLeft.ExitDuration==0&&phaseLeft.EnterProgressOffset==.25&&
      phaseRight.Start==.30&&phaseRight.EnterDuration==.4&&phaseRight.PreferredEnterDuration==.4&&
      phaseRight.EnterProgressOffset==.25&&phaseRight.ExitDuration==.2&&phaseRight.ExitProgressOffset==.50,
      "Mac split clocks and phase offsets survive save and reopen on both sides");
     using(var evaluator=new MotionEvaluator(savedPhaseSplit)){
      RequireMcp(Math.Abs(evaluator.At(.20).Zoom-1.625)<1e-8&&Math.Abs(evaluator.At(.2999).Zoom-1.999625)<1e-8&&
       Math.Abs(evaluator.At(.30).Zoom-2)<1e-8&&Math.Abs(evaluator.At(.3001).Zoom-2)<1e-8&&
       Math.Abs(evaluator.At(.8).Zoom-1.25)<1e-8,
       "left uses the .2-second retained clock, right inherits the held pose and retains the nonzero return");
      phaseRight.Scale=3;phaseRight.X=.61;
      var handoff=evaluator.At(.40);
      RequireMcp(handoff.PreviousZoom==phaseLeft&&Math.Abs(handoff.Zoom-2.4375)<1e-8&&Math.Abs(handoff.X-.565)<1e-8,
       "retargeted right side uses its own nonzero .4-second phase clock and the left target");
     }
     History(false);
     var undonePhase=Doc.Zooms.Single(z=>z.Id==phaseSplit.Id);
     RequireMcp(Doc.Zooms.Count==zoomCount&&undonePhase.End==.70&&undonePhase.EnterProgressOffset==.25&&undonePhase.ExitProgressOffset==.50,
      "one undo restores the original nonzero entrance and return offsets");
     Doc.Zooms.RemoveAll(z=>z.Id==phaseSplit.Id);
     var editPhase=new Zoom {Start=.10,End=.65,Scale=2,EnterDuration=.25,ExitDuration=.2,
      EnterProgressOffset=.25,ExitProgressOffset=.50,Easing="linear",ReturnAfterEnd=true};
     Doc.Zooms.Add(editPhase);selectedZoom=Doc.Zooms.IndexOf(editPhase);
     tab="\u8fd0\u955c";motionTab="\u7f29\u653e";BuildInspector();
     var startField=inspector.Children.OfType<System.Windows.Controls.DockPanel>()
      .SelectMany(row=>row.Children.OfType<System.Windows.Controls.TextBox>()).Single(box=>box.Text=="0.1");
     startField.Text="0.15";
     startField.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,Environment.TickCount,startField,null)
      {RoutedEvent=System.Windows.Input.Keyboard.LostKeyboardFocusEvent});
     RequireMcp(Math.Abs(editPhase.Start-.15)<1e-8&&editPhase.EnterProgressOffset==0&&editPhase.ExitProgressOffset==.50,
      "the actual zoom inspector numeric commit resets only the edited start");
     History(false);
     var restoredPhase=Doc.Zooms.Single(z=>z.Id==editPhase.Id);
     RequireMcp(restoredPhase.EnterProgressOffset==.25&&restoredPhase.ExitProgressOffset==.50,
      "undo restores the inspector phase edit");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new{id=editPhase.Id,patch=new {startTime=.10,endTime=.65,scale=2.2}}}});
     restoredPhase=Doc.Zooms.Single(z=>z.Id==editPhase.Id);
     RequireMcp(restoredPhase.EnterProgressOffset==.25&&restoredPhase.ExitProgressOffset==.50,
      "actual MCP same-bound visual update retains both zoom phase offsets");
     await McpTestCall(client,"timeline_update",new {changes=new[]{new{id=editPhase.Id,patch=new {startTime=.20,endTime=.75}}}});
     restoredPhase=Doc.Zooms.Single(z=>z.Id==editPhase.Id);
     RequireMcp(restoredPhase.Start==.20&&restoredPhase.End==.75&&restoredPhase.EnterProgressOffset==0&&restoredPhase.ExitProgressOffset==0,
      "actual MCP whole-window move resets both zoom phase offsets");
     string directPhaseProject=Path.Combine(folder,"direct-zoom-phase-edit.dogscwin");
     Doc.Save(directPhaseProject);
     var persistedDirectPhase=EditDocument.ReadProject(directPhaseProject).Zooms.Single(z=>z.Id==editPhase.Id);
     RequireMcp(persistedDirectPhase.EnterProgressOffset==0&&persistedDirectPhase.ExitProgressOffset==0,
      "directly reset phase offsets persist after reopen");
     Doc.Zooms.RemoveAll(z=>z.Id==editPhase.Id);
     var dragPhase=new Zoom {Start=.20,End=.45,Scale=2,EnterDuration=.25,ExitDuration=.15,
      PreferredExitDuration=.15,EnterProgressOffset=.25,ExitProgressOffset=.50,Easing="linear",ReturnAfterEnd=true};
     var dragNeighbour=new Zoom {Start=.90,End=1.10,Scale=1.5,ExitDuration=.05,ReturnAfterEnd=true};
     Doc.Zooms.Add(dragPhase);Doc.Zooms.Add(dragNeighbour);
     RequireMcp(Math.Abs(ResolveZoomMoveStart(Doc,dragPhase,-3))<1e-8&&Math.Abs(ResolveZoomMoveStart(Doc,dragPhase,2)-.65)<1e-8&&
      Math.Abs(ResolveZoomMoveStart(Doc,dragPhase,.62)-.65)<1e-8,
      "zoom drag geometry clips to bounds and snaps out of a forbidden return gap");
     DrawTimeline();
     Func<System.Windows.Controls.Primitives.Thumb> moveGrip=()=>UI.Descendants<System.Windows.Controls.Primitives.Thumb>(timeline)
      .Single(grip=>Equals(grip.Tag,"zoom-move:"+dragPhase.Id));
     Action<System.Windows.Controls.Primitives.Thumb> startDrag=grip=>grip.RaiseEvent(
      new System.Windows.Controls.Primitives.DragStartedEventArgs(8,5){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
     Action<System.Windows.Controls.Primitives.Thumb,double> deltaDrag=(grip,delta)=>grip.RaiseEvent(
      new System.Windows.Controls.Primitives.DragDeltaEventArgs(delta,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
     Action<System.Windows.Controls.Primitives.Thumb,bool> finishDrag=(grip,cancelled)=>grip.RaiseEvent(
      new System.Windows.Controls.Primitives.DragCompletedEventArgs(0,0,cancelled){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
     int dragUndo=undo.Count;
     double zoomPixelsPerSecond=TimelineWidth/Doc.Length;
     bool priorSnap=this.snap;this.snap=true;
     var dragThumb=moveGrip();startDrag(dragThumb);finishDrag(dragThumb,false);
     RequireMcp(Doc.Zooms[selectedZoom].Id==dragPhase.Id&&Math.Abs(position-(.20+8/zoomPixelsPerSecond))<1e-8&&undo.Count==dragUndo,
      "click on the thumb selects and seeks without an undo item");
     zoomPixelsPerSecond=TimelineWidth/Doc.Length;
     dragThumb=moveGrip();startDrag(dragThumb);deltaDrag(dragThumb,0);finishDrag(dragThumb,false);
     RequireMcp(undo.Count==dragUndo&&dragPhase.EnterProgressOffset==.25&&dragPhase.ExitProgressOffset==.50,
      "zero-motion thumb gesture does not clear offsets or add undo");
     double requestedMove=(.65-.20)*zoomPixelsPerSecond-2;
     dragThumb=moveGrip();startDrag(dragThumb);deltaDrag(dragThumb,requestedMove);
     RequireMcp(dragPhase.Start==.20&&cancelPrimaryDrag!=null,"drag preview does not mutate the project and exposes Esc cancellation");
     cancelPrimaryDrag();finishDrag(dragThumb,true);
     RequireMcp(cancelPrimaryDrag==null&&dragPhase.Start==.20&&undo.Count==dragUndo,
      "the Esc cancellation callback discards the ghost and retains project state");
     dragThumb=moveGrip();startDrag(dragThumb);deltaDrag(dragThumb,requestedMove);finishDrag(dragThumb,true);
     RequireMcp(cancelPrimaryDrag==null&&dragPhase.ExitProgressOffset==.50&&undo.Count==dragUndo,
      "WPF canceled completion (including capture loss) leaves offsets and history untouched");
     dragThumb=moveGrip();startDrag(dragThumb);deltaDrag(dragThumb,requestedMove-35);deltaDrag(dragThumb,requestedMove);finishDrag(dragThumb,false);
     this.snap=priorSnap;
     RequireMcp(Math.Abs(dragPhase.Start-.65)<1e-8&&Math.Abs(dragPhase.End-.90)<1e-8&&dragPhase.Scale==2&&
      dragPhase.EnterProgressOffset==0&&dragPhase.ExitProgressOffset==0&&dragNeighbour.Start==.90&&undo.Count==dragUndo+1,
      "the WPF move aligns the trailing edge, preserves clip identity and duration, and creates exactly one undo");
     string dragPhasePath=Path.Combine(folder,"whole-manual-zoom-drag.dogscwin");
     Doc.Save(dragPhasePath);
     var savedDragPhase=EditDocument.ReadProject(dragPhasePath).Zooms.Single(z=>z.Id==dragPhase.Id);
     RequireMcp(Math.Abs(savedDragPhase.Start-.65)<1e-8&&savedDragPhase.EnterProgressOffset==0&&savedDragPhase.ExitProgressOffset==0,
      "save and reopen retain the moved zoom window and reset offsets");
     History(false);
     var undoneDrag=Doc.Zooms.Single(z=>z.Id==dragPhase.Id);
     RequireMcp(undoneDrag.Start==.20&&undoneDrag.End==.45&&undoneDrag.EnterProgressOffset==.25&&undoneDrag.ExitProgressOffset==.50,
      "one undo restores the original dragged zoom window and both offsets");
     Doc.Zooms.RemoveAll(z=>z.Id==dragPhase.Id||z.Id==dragNeighbour.Id);
     var snapFixture=new EditDocument {Duration=2};
     snapFixture.Cuts.Add(new Cut {Start=.20,End=.80,Speed=2});
     snapFixture.Cuts.Add(new Cut {Start=1.20,End=1.80});
     snapFixture.RecordingMarkers.AddRange(new[]{.40,.95,1.35,1.85});
     var snapZoom=new Zoom {Start=.02,End=.17,Scale=2};
     snapFixture.Zooms.Add(snapZoom);
     snapFixture.ScreenMotions.Add(new ScreenMotionClip {Start=.22,End=.29});
     snapFixture.CameraMoves.Add(new CameraMove {Start=.52,End=.61});
     snapFixture.AudioClips.Add(new AudioClip {Start=.63,Duration=.12,Kind="effect"});
     snapFixture.AudioClips.Add(new AudioClip {Start=.69,Duration=.07,FollowsRecording=true});
     snapFixture.AudioClips.Add(new AudioClip {Start=.85,Duration=.40,Kind="music"});
     var snapTargets=ZoomMoveSnapTargets(snapFixture,snapZoom,.05);
     Func<double,bool> hasTarget=seconds=>snapTargets.Any(v=>Math.Abs(v-seconds)<1e-8);
     RequireMcp(new[]{0d,.05,.10,.22,.29,.30,.45,.52,.61,.63,.75,.85,.90}.All(hasTarget)&&
      new[]{.02,.17,.40,.69,.76,.95,1.25,1.35,1.85}.All(v=>!hasTarget(v)),
      "zoom snap targets include authored motion and overlay audio plus rate-adjusted retained markers only within the program");
     var actualSnapZoom=new Zoom {Start=.15,End=.34,Scale=2,ExitDuration=.15,EnterProgressOffset=.25,ReturnAfterEnd=true};
     var screenSnapTarget=new ScreenMotionClip {Start=.53,End=.99,Target=new ScreenMotionState()};
     Doc.Zooms.Add(actualSnapZoom);Doc.ScreenMotions.Add(screenSnapTarget);DrawTimeline();
     var snapThumb=UI.Descendants<System.Windows.Controls.Primitives.Thumb>(timeline)
      .Single(grip=>Equals(grip.Tag,"zoom-move:"+actualSnapZoom.Id));
     double laneSnapPixels=TimelineWidth/Doc.Length;
     bool previousLaneSnap=this.snap;this.snap=true;
     startDrag(snapThumb);deltaDrag(snapThumb,(.53-.15)*laneSnapPixels-3);finishDrag(snapThumb,false);
     this.snap=previousLaneSnap;
     RequireMcp(Math.Abs(actualSnapZoom.Start-.53)<1e-8&&Math.Abs(actualSnapZoom.End-.72)<1e-8&&actualSnapZoom.EnterProgressOffset==0,
      "real WPF zoom drag handler magnets the leading edge to the authored screen motion lane");
     History(false);
     Doc.Zooms.RemoveAll(z=>z.Id==actualSnapZoom.Id);
     Doc.ScreenMotions.RemoveAll(v=>v.Id==screenSnapTarget.Id);
     var resizePhase=new Zoom {Start=.20,End=.72,Scale=2,EnterDuration=.25,ExitDuration=.15,
      EnterProgressOffset=.25,ExitProgressOffset=.50,Easing="linear",ReturnAfterEnd=true};
     var resizeMarker=new ScreenMotionClip {Start=.31,End=.99,Target=new ScreenMotionState()};
     Doc.Zooms.Add(resizePhase);Doc.ScreenMotions.Add(resizeMarker);
     RequireMcp(Math.Abs(ResolveZoomResizeEdge(Doc,resizePhase,.70,true)-.56)<1e-8&&
      Math.Abs(ResolveZoomResizeEdge(Doc,resizePhase,.3,false)-.36)<1e-8,
      "manual zoom resize clamps the active edge to the Mac .16-second minimum");
     Action pickResize=()=>{selectedZoom=Doc.Zooms.FindIndex(v=>v.Id==resizePhase.Id);DrawTimeline();};
     Func<bool,System.Windows.Controls.Primitives.Thumb> resizeGrip=leading=>UI.Descendants<System.Windows.Controls.Primitives.Thumb>(timeline)
      .Single(g=>Equals(g.Tag,(leading?"zoom-leading:":"zoom-trailing:")+resizePhase.Id));
     var snapBeforeResize=this.snap;this.snap=true;
     pickResize();
     int oldResizeUndo=undo.Count;
     double resizePx=TimelineWidth/Doc.Length;
     var leftResize=resizeGrip(true);
     startDrag(leftResize);deltaDrag(leftResize,0);finishDrag(leftResize,false);
     RequireMcp(undo.Count==oldResizeUndo&&resizePhase.EnterProgressOffset==.25&&resizePhase.ExitProgressOffset==.50,
      "no-op leading resize does not create undo or clear existing phase");
     startDrag(leftResize);deltaDrag(leftResize,(.31-.20)*resizePx-3);
     RequireMcp(resizePhase.Start==.20&&cancelPrimaryDrag!=null,"edge ghost is preview-only before commit");
     cancelPrimaryDrag();finishDrag(leftResize,true);
     RequireMcp(resizePhase.Start==.20&&undo.Count==oldResizeUndo,"Esc/cancelled edge resize does not change timing or history");
     startDrag(leftResize);deltaDrag(leftResize,(.31-.20)*resizePx-3);finishDrag(leftResize,false);
     RequireMcp(Math.Abs(resizePhase.Start-.31)<1e-8&&resizePhase.End==.72&&resizePhase.EnterProgressOffset==0&&
      resizePhase.ExitProgressOffset==.50&&undo.Count==oldResizeUndo+1,
      "leading resize snaps only the active edge, resets entrance only, and creates one undo");
     History(false);pickResize();
     var rightResize=resizeGrip(false);
     startDrag(rightResize);deltaDrag(rightResize,(.99-.72)*resizePx-3);finishDrag(rightResize,false);
     this.snap=snapBeforeResize;
     var trimmedPhase=Doc.Zooms.Single(z=>z.Id==resizePhase.Id);
     RequireMcp(trimmedPhase.Start==.20&&Math.Abs(trimmedPhase.End-.99)<1e-8&&trimmedPhase.EnterProgressOffset==.25&&
      trimmedPhase.ExitProgressOffset==0&&undo.Count==oldResizeUndo+1,
      "trailing resize snaps only the active edge, resets exit only, and creates one undo");
     string resizePath=Path.Combine(folder,"magnetic-manual-zoom-edge.dogscwin");
     Doc.Save(resizePath);
     var savedResize=EditDocument.ReadProject(resizePath).Zooms.Single(z=>z.Id==resizePhase.Id);
     RequireMcp(savedResize.Start==.20&&Math.Abs(savedResize.End-.99)<1e-8&&savedResize.EnterProgressOffset==.25&&savedResize.ExitProgressOffset==0,
      "magnetically resized edge and its surviving phase reopen unchanged");
     History(false);
     var restoreResize=Doc.Zooms.Single(z=>z.Id==resizePhase.Id);
     RequireMcp(restoreResize.Start==.20&&restoreResize.End==.72&&restoreResize.EnterProgressOffset==.25&&restoreResize.ExitProgressOffset==.50,
      "one undo restores both original edge timings and phase offsets");
     Doc.Zooms.RemoveAll(v=>v.Id==resizePhase.Id);
     Doc.ScreenMotions.RemoveAll(v=>v.Id==resizeMarker.Id);
     var beforeReturn=new Zoom {Start=.05,End=.20,Scale=2,EnterDuration=.04,ExitDuration=0,PreferredExitDuration=.12,
      ExitProgressOffset=.50,ReturnAfterEnd=true,Easing="linear"};
     var movingReturn=new Zoom {Start=.20,End=.52,Scale=2,EnterDuration=.15,ExitDuration=.12,ReturnAfterEnd=true,Easing="linear"};
     var otherReturn=new Zoom {Start=.20,End=.45,Scale=2,ExitDuration=0,PreferredExitDuration=.11,
      ExitProgressOffset=.50,ReturnAfterEnd=true,Target="overlayVideo"};
     Doc.Zooms.AddRange(new[]{beforeReturn,movingReturn,otherReturn});
     using(var evaluator=new MotionEvaluator(Doc))
      RequireMcp(Math.Abs(evaluator.At(.205).Zoom-2)<1e-8,"adjacent same-target zooms suppress predecessor return and carry its held pose");
     selectedZoom=Doc.Zooms.IndexOf(movingReturn);DrawTimeline();
     var returnGrip=UI.Descendants<System.Windows.Controls.Primitives.Thumb>(timeline).Single(g=>Equals(g.Tag,"zoom-leading:"+movingReturn.Id));
     double returnPx=TimelineWidth/Doc.Length;
     bool previousReturnSnap=this.snap;this.snap=false;
     int returnUndo=undo.Count;
     startDrag(returnGrip);finishDrag(returnGrip,false);
     RequireMcp(beforeReturn.ExitDuration==0&&beforeReturn.ExitProgressOffset==.50&&undo.Count==returnUndo,
      "unchanged move does not normalize a touching predecessor");
     startDrag(returnGrip);deltaDrag(returnGrip,.16*returnPx);cancelPrimaryDrag();finishDrag(returnGrip,true);
     RequireMcp(beforeReturn.ExitDuration==0&&beforeReturn.ExitProgressOffset==.50&&undo.Count==returnUndo,
      "cancelled neighboring drag does not expose a predecessor return");
     startDrag(returnGrip);deltaDrag(returnGrip,.16*returnPx);finishDrag(returnGrip,false);
     this.snap=previousReturnSnap;
     RequireMcp(Math.Abs(movingReturn.Start-.36)<1e-8&&Math.Abs(beforeReturn.ExitDuration.Value-.12)<1e-8&&
      beforeReturn.ExitProgressOffset==0&&otherReturn.ExitDuration==0&&otherReturn.ExitProgressOffset==.50&&undo.Count==returnUndo+1,
      "opening the adjacency restores intended predecessor return, not another target, in one transaction");
     using(var evaluator=new MotionEvaluator(Doc))
      RequireMcp(Math.Abs(evaluator.At(.26).Zoom-1.5)<1e-8&&Math.Abs(evaluator.At(.34).Zoom-1)<1e-8,
       "predecessor now animates and reaches base before the moved neighbor");
     string separatedZooms=Path.Combine(folder,"separated-zoom-return.dogscwin");
     Doc.Save(separatedZooms);
     var restoredReturnProject=EditDocument.ReadProject(separatedZooms);
     RequireMcp(restoredReturnProject.Zooms.Single(z=>z.Id==beforeReturn.Id).ExitDuration==.12&&
      restoredReturnProject.Zooms.Single(z=>z.Id==movingReturn.Id).Start>.35,
      "restored predecessor return and moved neighbor both persist");
     History(false);
     var backPredecessor=Doc.Zooms.Single(z=>z.Id==beforeReturn.Id);
     RequireMcp(Doc.Zooms.Single(z=>z.Id==movingReturn.Id).Start==.20&&backPredecessor.ExitDuration==0&&backPredecessor.ExitProgressOffset==.50,
      "one undo restores both predecessor return and neighboring timing");
     Doc.Zooms.RemoveAll(v=>v.Id==beforeReturn.Id||v.Id==movingReturn.Id||v.Id==otherReturn.Id);
     var returnFixture=new EditDocument {Duration=2};
     returnFixture.Cuts.Add(new Cut {Start=0,End=2});
     returnFixture.Style.ZoomTransition=.3;
     var fallbackReturn=new Zoom {Start=.1,End=.4,ExitDuration=0,ExitProgressOffset=.5,ReturnAfterEnd=true};
     var returnNeighbor=new Zoom {Start=.4,End=.9,ExitDuration=.2,ReturnAfterEnd=true};
     returnFixture.Zooms.AddRange(new[]{fallbackReturn,returnNeighbor});
     SetDirectZoomBounds(returnFixture,returnNeighbor,.46,.9);
     RequireMcp(fallbackReturn.PreferredExitDuration==.3&&Math.Abs(fallbackReturn.ExitDuration.Value-.06)<1e-8&&fallbackReturn.ExitProgressOffset==0,
      "a legacy resolved zero uses authored project fallback and clamps to a short available gap");
     fallbackReturn.PreferredExitDuration=0;fallbackReturn.ExitDuration=0;fallbackReturn.ExitProgressOffset=.4;
     SetDirectZoomBounds(returnFixture,returnNeighbor,.55,.9);
     RequireMcp(fallbackReturn.ExitDuration==0&&fallbackReturn.PreferredExitDuration==0&&fallbackReturn.ExitProgressOffset==.4,
      "explicit authored zero stays zero and does not reset its phase when a gap widens");

     var copiedZoom=new Zoom {Start=.1,End=.35,Scale=2.4};
     var destinationZoom=new Zoom {Start=.5,End=.85,Scale=1.3};
     Doc.Zooms.Add(copiedZoom);Doc.Zooms.Add(destinationZoom);
     selectedCut=selectedScreen=selectedOverlay=-1;
     selectedZoom=Doc.Zooms.IndexOf(copiedZoom);
     RequireMcp(CopyTimelineEffect(),"selected zoom can be copied");
     selectedZoom=Doc.Zooms.IndexOf(destinationZoom);
     RequireMcp(PasteTimelineEffect(true),"zoom properties can be pasted");
     var modifiedZoom=Doc.Zooms.Single(z=>z.Id==destinationZoom.Id);
     RequireMcp(modifiedZoom.Scale==2.4&&modifiedZoom.Start==.5&&modifiedZoom.End==.85,
      "property paste preserves the destination ID and interval");
     int zoomTotal=Doc.Zooms.Count;
     RequireMcp(PasteTimelineEffect(false)&&Doc.Zooms.Count==zoomTotal+1&&
      Doc.Zooms[selectedZoom].Id!=copiedZoom.Id&&Math.Abs(Doc.Zooms[selectedZoom].End-Doc.Zooms[selectedZoom].Start-.25)<1e-8,
      "effect paste creates an independent clip with its copied duration");
     History(false);
     RequireMcp(Doc.Zooms.Count==zoomTotal,"pasted effect can be undone");
     var source3d=new ScreenMotionClip {Start=.1,End=.3,Target=new ScreenMotionState {RotationY=18,Scale=.8}};
     var destination3d=new ScreenMotionClip {Start=.5,End=.8,AnimationStart=.45,AnimationEnd=.85};
     Doc.ScreenMotions.Add(source3d);
     Doc.ScreenMotions.Add(destination3d);
     selectedScreen=Doc.ScreenMotions.IndexOf(source3d);
     RequireMcp(CopyTimelineEffect(),"screen 3D can be copied");
     selectedScreen=Doc.ScreenMotions.IndexOf(destination3d);
     RequireMcp(PasteTimelineEffect(true),"screen 3D properties can be pasted");
     var pasted3d=Doc.ScreenMotions.Single(m=>m.Id==destination3d.Id);
     RequireMcp(pasted3d.Start==.5&&pasted3d.End==.8&&pasted3d.AnimationStart==.45&&
      pasted3d.AnimationEnd==.85&&pasted3d.Target.RotationY==18&&pasted3d.Target.Scale==.8,
      "screen 3D transform copies without moving the destination or its animation window");
     var sourceBlur=new OverlayClip {Kind="blur",Start=.1,End=.3,Intensity=.73};
     var destinationBlur=new OverlayClip {Kind="blur",Start=.5,End=.9,Intensity=.25};
     using(var image=new System.Drawing.Bitmap(8,8)){
      string stickerFile=Path.Combine(folder,"copy-test-sticker.png");
      image.Save(stickerFile,System.Drawing.Imaging.ImageFormat.Png);
      var sourceSticker=OverlayClip.Image(stickerFile,.1,.3);
      sourceSticker.Opacity=.7;
      string destinationFile=Path.Combine(folder,"copy-test-target.png");
      using(var targetImage=new System.Drawing.Bitmap(14,11))
      using(var targetGraphics=System.Drawing.Graphics.FromImage(targetImage)){
       targetGraphics.Clear(System.Drawing.Color.Blue);
       targetImage.Save(destinationFile,System.Drawing.Imaging.ImageFormat.Png);
      }
      var destinationSticker=OverlayClip.Image(destinationFile,.4,.65);
      destinationSticker.SourceStart=.05;destinationSticker.PlaybackRate=1.5;
      Doc.Overlays.AddRange(new[]{sourceBlur,destinationBlur,sourceSticker,destinationSticker});
      selectedZoom=selectedScreen=-1;
      selectedOverlay=Doc.Overlays.IndexOf(sourceBlur);
      RequireMcp(CopyTimelineEffect(),"blur can be copied");
      selectedOverlay=Doc.Overlays.IndexOf(destinationSticker);
      int undoBeforeWrongKind=undo.Count;
      RequireMcp(!PasteTimelineEffect(true)&&undo.Count==undoBeforeWrongKind,
       "pasting blur properties to a sticker makes no edit");
      selectedOverlay=Doc.Overlays.IndexOf(destinationBlur);
      RequireMcp(PasteTimelineEffect(true)&&Doc.Overlays[selectedOverlay].Intensity==.73&&
       Doc.Overlays[selectedOverlay].Start==.5&&Doc.Overlays[selectedOverlay].End==.9,"blur properties copy within the same kind");
      selectedOverlay=Doc.Overlays.IndexOf(sourceSticker);
      RequireMcp(CopyTimelineEffect(),"sticker can be copied");
      selectedOverlay=Doc.Overlays.IndexOf(destinationSticker);
      int stickerHistory=undo.Count;
      RequireMcp(PasteTimelineEffect(true),"sticker attributes can be pasted");
      var styledSticker=Doc.Overlays[selectedOverlay];
      RequireMcp(undo.Count==stickerHistory+1&&styledSticker.Opacity==.7&&styledSticker.Start==.4&&styledSticker.End==.65&&
       styledSticker.Id==destinationSticker.Id&&styledSticker.Name==destinationSticker.Name&&
       styledSticker.ImageData==destinationSticker.ImageData&&styledSticker.ImageWidth==14&&styledSticker.ImageHeight==11&&
       styledSticker.SourceStart==.05&&styledSticker.PlaybackRate==1.5,"sticker attributes preserve target picture, placement and source time");
      History(false);
      RequireMcp(Doc.Overlays.Single(o=>o.Id==destinationSticker.Id).Opacity==destinationSticker.Opacity,"one undo restores the sticker's original style");
     }
     await VerifyDeviceFrames(client,folder);
     await VerifyMacBackgroundPresets(client,folder,source);
     await VerifyVideoBackground(client,folder,source);
     await Task.Run(()=>VerifyDeviceCropProjection(folder));
     await Task.Run(()=>VerifySourceFileExport(folder,source));
     if(Environment.GetEnvironmentVariable("DOGSC_MCP_ONLINE_FIXTURES")=="1")await VerifyLiveMcpDownloads(client,folder);
     await VerifyRecordedCameraReplacement(folder,cameraSource,linkedSource);
     await VerifyRecordingLibrary(folder,cameraSource,linkedSource);
     await VerifyImportedRecordingCamera(folder,cameraSource,linkedSource);
     await VerifyImportedRecordingSystemAudio(folder);
     await VerifyImportedPointerAndMarkers(folder,Doc.Source);
     await VerifyMacRecordingPackage(folder,Doc.Source,cameraSource);
     await VerifyMultiRecordingImport(folder,Doc.Source,cameraSource,linkedSource);
     await VerifyRecordingFavorites(client,folder,Doc.Source);
     await VerifyPortableProjectBin(client,folder,Doc.Source,imageAsset);
     Doc.Validate();
     dirty = false;
     ToggleMcp();
     await McpTestCall(client, "get_project", new { }, true);
     await VerifyManualProjectMediaLibrary(folder,Doc.Source,imageAsset);
     await VerifyManualProjectPlacement(folder,Doc.Source,client);
     await VerifyOverlayAudioDetach(folder);
     await VerifyPrimaryAudioDetach(folder);
     await VerifyMacTimeLapse(folder);
     VerifyCameraPrompterLayout();
     VerifyCameraPrompterWpf(folder);
     await VerifySeparateMicrophoneSpeech(folder);
     await VerifyCaptionMusicDucking(folder);
     await VerifySelectedRangeExport(folder);
     await VerifyEditorAgentApprovedActions(folder,Doc.Source);
     await VerifyMacAuthoredZoomOpening(folder);
     await VerifyMacAutomaticCutEntry(folder);
     await VerifyMacAutomaticReturnFocus(folder);
     await VerifyMacAdjacentAutomaticHandoff(folder);
     await VerifyMacCursorCutBridge(folder);
     await VerifyMacQuietCursorActivity(folder);
    } finally {
     StopMcp();
     client.StandardInput.Close();
     if (!client.WaitForExit(1000)) client.Kill();
     dirty = false;
    }
   }
  }

  async Task VerifyMacAuthoredZoomOpening(string folder){
   string work=Path.Combine(folder,"mac-authored-auto-zoom");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"Authored.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json"),pointer=Path.Combine(package,"pointer.jsonl");
   var json=EditDocument.Serializer();
   File.WriteAllLines(pointer,new[]{json.Serialize(new {time=.34,kind="leftClick",location=new{x=.75,y=.5}}),
    json.Serialize(new {time=.49,kind="move",location=new{x=.72,y=.53}})});
   string authoredId="f1c63a93-3fb5-4504-9edc-3c4914ab4e7f",manualId="a76fae4f-a8fe-44cc-a604-8d1b75818d3b",overlayId="81695a47-928c-4aba-a055-4d3eda7cfb3c";
   var media=new {screen=new {relativePath="screen.mp4"},pointerEvents=new {relativePath="pointer.jsonl"}};
   File.WriteAllText(manifest,json.Serialize(new {version=28,media=media,
    timeline=new {sourceSequence=new{kind="fullRecording"},zoomClips=new object[]{
     new {id=authoredId,origin="automatic",target="recording",startTime=.25,endTime=.60,scale=1.8,
      focus=new{x=.40,y=.5},easing="linear",enterDuration=.10,exitDuration=.10,enterProgressOffset=.25},
     new {id=manualId,startTime=.73,endTime=.89,scale=2.4,focus=new{x=.5,y=.5},easing="linear",enterDuration=.03,exitDuration=.03},
     new {id=overlayId,origin="automatic",target="overlayVideo",startTime=.05,endTime=.13,scale=1.5,
      focus=new{x=.5,y=.5},easing="linear",enterDuration=.03,exitDuration=.03}
    }}}));
   byte[] original=File.ReadAllBytes(manifest);
   dirty=false;await Load(package);
   RequireMcp(Doc.PreserveAuthoredAutomaticZooms&&Doc.Style.AutoZoom&&Doc.Zooms.Single(z=>z.Id==authoredId).Automatic&&
    !Doc.Zooms.Single(z=>z.Id==manualId).Automatic&&!Doc.Zooms.Single(z=>z.Id==overlayId).Automatic,
    "editor project-open restores automatic origin; absent origin and overlayVideo remain manual");
   var importedAuto=Doc.Zooms.Single(z=>z.Id==authoredId);
   RequireMcp(importedAuto.X==.40&&importedAuto.EnterProgressOffset==.25&&Doc.TimelinePointer().Any(v=>v.Click),
    "Mac project-open keeps authored focus and offsets alongside the pointer source");
   using(var dynamicMotion=new MotionEvaluator(Doc))
    RequireMcp(Math.Abs(dynamicMotion.At(.50).Zoom-1.8)<1e-8&&Math.Abs(dynamicMotion.At(.50).X-.40)>.02,
     "imported automatic zoom uses the existing pointer-follow renderer");
   var fallback=EditDocument.Deserialize(Doc.Serialize());fallback.Style.Follow=false;
   using(var stillFocus=new MotionEvaluator(fallback))
    RequireMcp(Math.Abs(stillFocus.At(.50).X-.40)<1e-8,"automatic zoom uses authored focus when Windows Follow is off");
   tab="\u8fd0\u955c";motionTab="\u7f29\u653e";BuildInspector();
   var toggle=inspector.Children.OfType<System.Windows.Controls.CheckBox>()
    .Single(v=>Equals(v.Content,EditorLanguage.T("\u542f\u7528\u81ea\u52a8\u7f29\u653e")));
   toggle.IsChecked=false;
   toggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.CheckBox.ClickEvent));
   using(var toggled=new MotionEvaluator(Doc))
    RequireMcp(!Doc.Style.AutoZoom&&Math.Abs(toggled.At(.50).Zoom-1)<1e-8&&Math.Abs(toggled.At(.80).Zoom-2.4)<1e-8&&
     Doc.Zooms.Any(z=>z.Id==authoredId&&z.Automatic),"real automatic toggle hides only the automatic zoom without deleting it");
   string saved=Path.Combine(work,"Authored-off.dogscwin");Doc.Save(saved);dirty=false;await Load(saved);
   RequireMcp(Doc.PreserveAuthoredAutomaticZooms&&!Doc.Style.AutoZoom&&Doc.Zooms.Any(z=>z.Id==authoredId&&z.X==.40),
    "native save and reopen preserve authored origin, focus, and playback toggle");
   var shifted=EditDocument.Deserialize(Doc.Serialize());
   RippleCut(shifted,new List<CutRange>{new CutRange(.05,.15)});
   RequireMcp(shifted.Zooms.Count(z=>z.Automatic)==1&&shifted.Zooms.Any(z=>z.Id==authoredId&&Math.Abs(z.Start-.15)<1e-8),
    "routine ripple projects authored automatic time rather than generating another clip");
   shifted.Zooms.RemoveAll(z=>z.Automatic);shifted.GenerateZooms();
   RequireMcp(shifted.PreserveAuthoredAutomaticZooms&&!shifted.Zooms.Any(z=>z.Automatic),
    "routine generation does not resurrect a deleted last authored automatic zoom");
   RequireMcp(SplitCutAt(.95),"split the first recording before reordering");
   selectedPrimaryIds.Clear();selectedCut=0;
   Find<System.Windows.Controls.Button>("MoveRight").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   var movedAuthored=Doc.Zooms.SingleOrDefault(z=>z.Id==authoredId);
   RequireMcp(movedAuthored!=null&&Doc.Zooms.Count(z=>z.Automatic)==1&&Math.Abs(movedAuthored.Start-1.30)<1e-8&&Math.Abs(movedAuthored.End-1.65)<1e-8,
    "real primary reorder remaps authored automatic zoom without regenerating");
   tab="\u8fd0\u955c";motionTab="\u7f29\u653e";BuildInspector();
   SelectZoomFromTimeline(movedAuthored,null);
   var regenerate=inspector.Children.OfType<System.Windows.Controls.Button>()
    .SingleOrDefault(v=>Equals(v.Tag,"regenerate-automatic-zoom"));
   RequireMcp(regenerate!=null,"automatic regeneration button is present in the actual inspector");int regenerateUndo=undo.Count;
   regenerate.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(!Doc.PreserveAuthoredAutomaticZooms&&!Doc.Zooms.Any(z=>z.Id==authoredId)&&Doc.Zooms.Any(z=>z.Automatic)&&
    Doc.Zooms.Any(z=>z.Id==manualId)&&undo.Count==regenerateUndo+1,
    "real explicit regenerate replaces authored autos with pointer-driven zooms, preserves manual and creates one undo");
   History(false);
   RequireMcp(Doc.PreserveAuthoredAutomaticZooms&&Doc.Zooms.Any(z=>z.Id==authoredId),"one undo restores authorship and the automatic clip");
   RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"editing the imported project does not modify the Mac manifest");
   string empty=Path.Combine(work,"Empty.dogscproject");Directory.CreateDirectory(empty);
   File.Copy(screen,Path.Combine(empty,"screen.mp4"));File.Copy(pointer,Path.Combine(empty,"pointer.jsonl"));
   File.WriteAllText(Path.Combine(empty,"project.json"),json.Serialize(new{version=28,media=media,
    timeline=new{sourceSequence=new{kind="fullRecording"},zoomClips=new object[0]}}));
   var emptyDoc=OpenMacTimeline(empty);emptyDoc.GenerateZooms();
   RequireMcp(emptyDoc.PreserveAuthoredAutomaticZooms&&!emptyDoc.Style.AutoZoom&&emptyDoc.Zooms.Count==0,
    "an explicitly empty authored Mac list suppresses regeneration despite pointer clicks");
   dirty=false;
  }

  async Task VerifyMacAutomaticCutEntry(string folder){
   string work=Path.Combine(folder,"mac-automatic-cut-entry");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"CutEntry.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i testsrc2=size=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json"),pointer=Path.Combine(package,"pointer.jsonl");
   var json=EditDocument.Serializer();
   File.WriteAllLines(pointer,new[]{
    json.Serialize(new {time=.23,kind="move",location=new{x=.23,y=.5}}),
    json.Serialize(new {time=.44,kind="leftClick",location=new{x=.24,y=.5}}),
    json.Serialize(new {time=1d,kind="move",location=new{x=.62,y=.5}}),
    json.Serialize(new {time=1.10,kind="leftClick",location=new{x=.75,y=.5}}),
    json.Serialize(new {time=1.22,kind="move",location=new{x=.70,y=.5}})});
   string zoomId="712fc5f3-a84b-4e26-ba52-23aa82b2d1ca";
   File.WriteAllText(manifest,json.Serialize(new{version=28,media=new {screen=new{relativePath="screen.mp4"},pointerEvents=new{relativePath="pointer.jsonl"}},motion=new{cursor="none"},
    timeline=new{sourceSequence=new{kind="edited",segments=new[]{
     new{id="eef5578b-45bb-48c2-aca7-714fe63535fc",sourceStart=0d,sourceDuration=.5,playbackRate=1d},
     new{id="43db8035-465f-4b66-ab7c-79d2f527af99",sourceStart=1d,sourceDuration=.6,playbackRate=1d}}},
     zoomClips=new[]{new{id=zoomId,origin="automatic",target="recording",startTime=.50,endTime=.90,scale=3d,
      focus=new{x=.42,y=.5},easing="linear",enterDuration=.20,exitDuration=.10,enterProgressOffset=.60}}}}));
   byte[] macBytes=File.ReadAllBytes(manifest);
   dirty=false;await Load(package);
   var clip=Doc.Zooms.Single(z=>z.Id==zoomId);
   RequireMcp(clip.Automatic&&clip.EnterProgressOffset==.60&&Doc.Cuts.Count==2&&Doc.Cuts[1].Start==1,
    "actual editor opens the Mac automatic clip with its authored phase and discontinuous source ranges");
   Doc.Style.ZoomScreenCard=true;
   using(var evaluator=new MotionEvaluator(Doc)){
    var opening=evaluator.At(.50);var midpoint=evaluator.At(.60);var cutCursor=evaluator.CursorAt(.50);
    RequireMcp(Math.Abs(opening.Zoom-1)<1e-8&&Math.Abs(midpoint.Zoom-2)<1e-8&&Math.Abs(midpoint.X-.75)<1e-8,
     "automatic seam restarts at phase zero and anticipates only the retained segment's click");
    RequireMcp(cutCursor.Visible&&Math.Abs(cutCursor.X-.62)<1e-8,
     "cursor at the new shot reads its incoming raw pointer, not the outgoing .24 cursor or anticipated .75 camera target");
   }
   RequireMcp(clip.EnterProgressOffset==.60,"evaluation never rewrites stored Mac phase");
   string portable=Path.Combine(work,"CutEntry.dogscwin");Doc.Save(portable);dirty=false;await Load(portable);
   var pristine=Doc.Serialize();var reopened=Doc.Zooms.Single(z=>z.Id==zoomId);
   using(var evaluator=new MotionEvaluator(Doc))
    RequireMcp(reopened.EnterProgressOffset==.60&&Math.Abs(evaluator.At(.60).Zoom-2)<1e-8&&Math.Abs(evaluator.At(.60).X-.75)<1e-8,
     "save and actual reopen retain authored phase and independently reconstruct the cut entry");
   var continuous=EditDocument.Deserialize(pristine);continuous.Cuts[1].Start=.50;continuous.Cuts[1].End=1.10;
   using(var evaluator=new MotionEvaluator(continuous))
    RequireMcp(Math.Abs(evaluator.At(.50).Zoom-2.2)<1e-8,"a source-contiguous split does not zero authored phase");
   var different=EditDocument.Deserialize(continuous.Serialize());
   var originalSource=different.Recordings[0];
   var duplicateSource=new RecordingAsset{Source=originalSource.Source,Pointer=new List<PointerSample>{
    new PointerSample{Time=.56,X=.29,Y=.5,Click=true}}};
   different.Recordings.Add(duplicateSource);different.Cuts[1].RecordingAssetId=duplicateSource.Id;
   using(var evaluator=new MotionEvaluator(different))
    RequireMcp(Math.Abs(evaluator.At(.60).Zoom-2)<1e-8&&Math.Abs(evaluator.At(.60).X-.29)<1e-8,
     "different recording identity breaks continuity even with matching source timestamps and the same physical file");
   var inserted=EditDocument.Deserialize(continuous.Serialize());
   inserted.Cuts.Insert(1,new Cut {Black=true,Start=0,End=.10});inserted.Zooms.Single().Start=.60;inserted.Zooms.Single().End=1;
   using(var evaluator=new MotionEvaluator(inserted))
    RequireMcp(Math.Abs(evaluator.At(.60).Zoom-2.2)<1e-8,"inserted non-recording media alone does not create a source-time discontinuity");
   var trimmedFirst=EditDocument.Deserialize(pristine);
   trimmedFirst.Cuts.RemoveAt(0);trimmedFirst.Zooms.Single().Start=0;trimmedFirst.Zooms.Single().End=.4;
   using(var evaluator=new MotionEvaluator(trimmedFirst))
    RequireMcp(Math.Abs(evaluator.At(.10).Zoom-2)<1e-8&&Math.Abs(evaluator.At(.10).X-.75)<1e-8,
     "program beginning expects source zero; trimming its head reanchors to the retained first recording");
   var manual=EditDocument.Deserialize(pristine);manual.Zooms.Single().Automatic=false;
   using(var evaluator=new MotionEvaluator(manual))
    RequireMcp(Math.Abs(evaluator.At(.50).Zoom-2.2)<1e-8&&Math.Abs(evaluator.At(.60).X-.42)<1e-8,
     "a manual scene at the same cut keeps both authored phase and focus");
   var followOff=EditDocument.Deserialize(pristine);followOff.Style.Follow=false;
   using(var evaluator=new MotionEvaluator(followOff))
    RequireMcp(Math.Abs(evaluator.At(.60).Zoom-2)<1e-8&&Math.Abs(evaluator.At(.60).X-.42)<1e-8,
     "Follow off still resets the entrance phase but keeps the authored camera focus");
   var anchorFallback=EditDocument.Deserialize(pristine);
   anchorFallback.Recordings[0].Pointer.RemoveAll(v=>v.Click&&v.Time>=1);
   using(var evaluator=new MotionEvaluator(anchorFallback))
    RequireMcp(Math.Abs(evaluator.At(.60).X-.62)<1e-8,"without a retained entry click the cut uses its raw pointer seed");
   string automaticOutput=Path.Combine(work,"automatic-entry.mp4"),manualOutput=Path.Combine(work,"manual-entry.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(followOff,automaticOutput,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.5,rangeEnd:.75);
    StudioRenderer.Export(manual,manualOutput,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.5,rangeEnd:.75);
   });
   RequireMcp(!StudioMedia.Frame(automaticOutput,.067,160).SequenceEqual(StudioMedia.Frame(manualOutput,.067,160)),
    "actual exports show distinct cut entry and authored manual phase on the same source frames");
   RequireMcp(macBytes.SequenceEqual(File.ReadAllBytes(manifest)),"automatic cut evaluation/render does not modify Mac manifest");
   dirty=false;
  }

  async Task VerifyMacAutomaticReturnFocus(string folder){
   string work=Path.Combine(folder,"mac-automatic-return-focus");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"ReturnFocus.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i testsrc2=size=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json"),pointer=Path.Combine(package,"pointer.jsonl");
   var json=EditDocument.Serializer();
   File.WriteAllLines(pointer,new[]{
    json.Serialize(new {time=.05,kind="move",location=new{x=.22,y=.5}}),
    json.Serialize(new {time=.36,kind="move",location=new{x=.22,y=.5}}),
    json.Serialize(new {time=1d,kind="move",location=new{x=.78,y=.5}}),
    json.Serialize(new {time=1.4,kind="move",location=new{x=.78,y=.5}})});
   string outgoingId="732ff70d-a9e1-4047-8bf8-dc8b6260b76c",incomingId="6c67e7f7-d4e9-43e0-9917-ec41245dd0ce";
   File.WriteAllText(manifest,json.Serialize(new{version=28,media=new {screen=new{relativePath="screen.mp4"},pointerEvents=new{relativePath="pointer.jsonl"}},
    timeline=new{sourceSequence=new{kind="edited",segments=new[]{
     new{id="17452f04-d2d0-4666-a5b9-fe545ad28876",sourceStart=0d,sourceDuration=.54,playbackRate=1d},
     new{id="c9a74dec-99ef-4e27-9cf6-787fc1675a1d",sourceStart=1d,sourceDuration=.65,playbackRate=1d}}},
     zoomClips=new[]{
      new{id=outgoingId,origin="automatic",target="recording",startTime=.12,endTime=.54,scale=3d,
       focus=new{x=.4,y=.5},easing="linear",enterDuration=.08,exitDuration=.26,exitProgressOffset=0d},
      new{id=incomingId,origin="automatic",target="recording",startTime=.86,endTime=1.08,scale=2d,
       focus=new{x=.6,y=.5},easing="linear",enterDuration=.04,exitDuration=.08,exitProgressOffset=0d}
     }}}));
   byte[] sourceBytes=File.ReadAllBytes(manifest);
   dirty=false;await Load(package);Doc.Style.ZoomScreenCard=true;
   var originalZoom=Doc.Zooms.Single(z=>z.Id==outgoingId);
   var unchanged=json.Serialize(originalZoom);
   using(var evaluator=new MotionEvaluator(Doc)){
    RequireMcp(Math.Abs(evaluator.At(.50).X-.22)<1e-8&&Math.Abs(evaluator.At(.54).X-.22)<1e-8&&
     Math.Abs(evaluator.At(.66).X-.22)<1e-8&&Math.Abs(evaluator.At(.75).X-.22)<1e-8,
     "auto return keeps the outgoing observed focus before, exactly at, and after a cut to a dissimilar pointer");
    RequireMcp(Math.Abs(evaluator.At(.94).X-.78)<1e-8&&evaluator.At(.94).Zoom>1.99,
     "next automatic clip uses its own active recording pointer after the prior return");
   }
   RequireMcp(json.Serialize(originalZoom)==unchanged,"return evaluation never changes serialized zoom settings");
   string native=Path.Combine(work,"ReturnFocus.dogscwin");Doc.Save(native);dirty=false;await Load(native);
   var saved=Doc.Serialize();
   using(var evaluator=new MotionEvaluator(Doc))
    RequireMcp(Math.Abs(evaluator.At(.66).X-.22)<1e-8&&Math.Abs(evaluator.At(.94).X-.78)<1e-8,
     "actual Windows reopen independently preserves outgoing and incoming auto focus distinction");
   var inserted=EditDocument.Deserialize(saved);inserted.Cuts.Insert(1,new Cut {Black=true,Start=0,End=.10});
   inserted.Zooms.Single(z=>z.Id==outgoingId).End=.58;
   inserted.Zooms.Single(z=>z.Id==incomingId).Start=.96;inserted.Zooms.Single(z=>z.Id==incomingId).End=1.18;
   using(var evaluator=new MotionEvaluator(inserted))
    RequireMcp(Math.Abs(evaluator.At(.70).X-.22)<1e-8,"outgoing focus resolves to retained recording before an inserted tail");
   var clipped=EditDocument.Deserialize(saved);
   clipped.Cuts[0].End=.95;clipped.Cuts[1].End=1.25;
   clipped.Zooms.RemoveAll(z=>z.Id==incomingId);var tail=clipped.Zooms.Single();
   tail.End=1.15;tail.ExitDuration=.30;
   double resolved,lead,exit;MotionEvaluator.ZoomWindow(clipped,tail,out resolved,out lead,out exit);
   using(var evaluator=new MotionEvaluator(clipped))
    RequireMcp(Math.Abs(resolved-.90)<1e-8&&Math.Abs(evaluator.At(1.02).Zoom-2.2)<1e-8&&Math.Abs(evaluator.At(1.02).X-.22)<1e-8,
     "return anchors to the render-resolved .90 end instead of stored 1.15 hold crossing another recording span");
   var followOff=EditDocument.Deserialize(saved);followOff.Style.Follow=false;
   using(var evaluator=new MotionEvaluator(followOff))
    RequireMcp(Math.Abs(evaluator.At(.66).X-.40)<1e-8,"Follow off returns around the author's static focus");
   var expected=EditDocument.Deserialize(saved);var outgoing=expected.Zooms.Single(z=>z.Id==outgoingId);outgoing.Automatic=false;outgoing.X=.22;
   var wrong=EditDocument.Deserialize(expected.Serialize());wrong.Zooms.Single(z=>z.Id==outgoingId).X=.78;
   string rendered=Path.Combine(work,"outgoing-capped.mp4"),authored=Path.Combine(work,"expected-left.mp4"),downstream=Path.Combine(work,"wrong-right.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(Doc,rendered,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.58,rangeEnd:.78);
    StudioRenderer.Export(expected,authored,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.58,rangeEnd:.78);
    StudioRenderer.Export(wrong,downstream,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.58,rangeEnd:.78);
   });
   double leftError=ReturnFocusPixelDifference(rendered,authored,.067),rightError=ReturnFocusPixelDifference(rendered,downstream,.067);
   File.WriteAllText(Path.Combine(work,"outgoing-focus-pixels.txt"),String.Format(System.Globalization.CultureInfo.InvariantCulture,
    "mean absolute RGB error; same source frame at 0.067 s: left={0:F3}, downstream={1:F3}",leftError,rightError));
   RequireMcp(leftError<1&&rightError>5,"decoded automatic return matches outgoing anchor pixels, not the positive downstream-focus control");
   RequireMcp(sourceBytes.SequenceEqual(File.ReadAllBytes(manifest)),"automatic return editing/rendering never rewrites Mac manifest");
   dirty=false;
  }
  static double ReturnFocusPixelDifference(string first,string second,double time){
   using(var a=new MemoryStream(StudioMedia.Frame(first,time,160)))
   using(var b=new MemoryStream(StudioMedia.Frame(second,time,160)))
   using(var left=new System.Drawing.Bitmap(a))using(var right=new System.Drawing.Bitmap(b)){
    double total=0;
    for(int y=0;y<left.Height;y++)for(int x=0;x<left.Width;x++){
     var l=left.GetPixel(x,y);var r=right.GetPixel(x,y);
     total+=Math.Abs(l.R-r.R)+Math.Abs(l.G-r.G)+Math.Abs(l.B-r.B);
    }
    return total/(3*left.Width*left.Height);
   }
  }

  async Task VerifyMacAdjacentAutomaticHandoff(string folder){
   string work=Path.Combine(folder,"mac-adjacent-automatic-handoff");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"Adjacent.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i testsrc2=size=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json"),pointer=Path.Combine(package,"pointer.jsonl");
   var json=EditDocument.Serializer();
   File.WriteAllLines(pointer,new[]{
    json.Serialize(new {time=.05,kind="move",location=new{x=.22,y=.32}}),
    json.Serialize(new {time=.45,kind="move",location=new{x=.22,y=.32}}),
    json.Serialize(new {time=.60,kind="move",location=new{x=.78,y=.68}}),
    json.Serialize(new {time=.95,kind="move",location=new{x=.78,y=.68}})});
   string previousId="b71212aa-5444-4f07-bce1-c928ee461434",nextId="270c182d-2606-40ac-9d8d-2d8199641260";
   File.WriteAllText(manifest,json.Serialize(new{version=28,media=new {screen=new{relativePath="screen.mp4"},pointerEvents=new{relativePath="pointer.jsonl"}},
    timeline=new{sourceSequence=new{kind="edited",segments=new[]{
     new{id="dd00db9f-7e72-4585-9ca7-c5b33628e30c",sourceStart=0d,sourceDuration=.60,playbackRate=1d},
     new{id="fa5c2d5d-1433-4bb7-a640-a9d7e7969972",sourceStart=.60,sourceDuration=.70,playbackRate=1d}}},
     zoomClips=new[]{
      new{id=previousId,origin="automatic",target="recording",startTime=.10,endTime=.60,scale=3d,
       focus=new{x=.38,y=.5},easing="linear",enterDuration=.08,exitDuration=.10},
      new{id=nextId,origin="manual",target="recording",startTime=.60,endTime=.98,scale=2d,
       focus=new{x=.72,y=.65},easing="linear",enterDuration=.24,exitDuration=.10}
     }}}));
   var macBytes=File.ReadAllBytes(manifest);
   dirty=false;await Load(package);Doc.Style.ZoomScreenCard=true;Doc.Style.Frame="none";Doc.Style.Padding=25;
   var previous=Doc.Zooms.Single(z=>z.Id==previousId);var next=Doc.Zooms.Single(z=>z.Id==nextId);
   string previousAuthored=json.Serialize(previous),nextAuthored=json.Serialize(next);
   using(var evaluator=new MotionEvaluator(Doc)){
    var last=evaluator.At(.59);var seam=evaluator.At(.60);var middle=evaluator.At(.72);var finish=evaluator.At(.84);
    RequireMcp(Math.Abs(last.X-.22)<1e-8&&Math.Abs(last.Y-.32)<1e-8&&Math.Abs(seam.X-.22)<1e-8&&Math.Abs(seam.Y-.32)<1e-8&&
     Math.Abs(seam.Zoom-3)<1e-8&&seam.HandoffBlend==0&&seam.Framing==1,
     "exact seamless automatic-to-manual entry inherits actual outgoing focus and held framing instead of persisted focus");
    RequireMcp(Math.Abs(middle.Zoom-2.5)<1e-8&&Math.Abs(middle.X-.47)<1e-8&&Math.Abs(middle.Y-.485)<1e-8&&
     Math.Abs(middle.HandoffBlend.Value-.5)<1e-8&&middle.Framing==1,
     "halfway camera blends from outgoing automatic focus while scale and held framing remain independent");
    RequireMcp(Math.Abs(finish.Zoom-2)<1e-8&&Math.Abs(finish.X-.72)<1e-8&&Math.Abs(finish.Y-.65)<1e-8,
     "handoff reaches the incoming authored manual endpoint");
   }
   RequireMcp(previousAuthored==json.Serialize(previous)&&nextAuthored==json.Serialize(next),
    "handoff evaluation does not rewrite either stored focus");
   string native=Path.Combine(work,"Adjacent.dogscwin");Doc.Save(native);dirty=false;await Load(native);
   var saved=Doc.Serialize();
   using(var evaluator=new MotionEvaluator(Doc))
    RequireMcp(Doc.Zooms.Single(z=>z.Id==previousId).X==.38&&Math.Abs(evaluator.At(.72).X-.47)<1e-8,
     "actual save and reopen reconstruct inherited focus without rewriting stored .38");
   var autoToAuto=EditDocument.Deserialize(saved);autoToAuto.Zooms.Single(z=>z.Id==nextId).Automatic=true;
   using(var evaluator=new MotionEvaluator(autoToAuto)){
    var seam=evaluator.At(.60);var middle=evaluator.At(.72);var finish=evaluator.At(.84);
    RequireMcp(Math.Abs(seam.X-.22)<1e-8&&Math.Abs(middle.X-.50)<1e-8&&Math.Abs(middle.Y-.50)<1e-8&&
     Math.Abs(finish.X-.78)<1e-8&&middle.Framing==1,
     "auto-to-auto same-recording handoff blends actual endpoints rather than snapping to the incoming pointer");
   }
   var disabled=EditDocument.Deserialize(saved);disabled.Style.Follow=false;
   using(var evaluator=new MotionEvaluator(disabled))
    RequireMcp(Math.Abs(evaluator.At(.60).X-.38)<1e-8&&evaluator.At(.60).HandoffBlend==null,
     "Follow off uses the stored focus and leaves existing manual handoff behavior intact");
   var expected=EditDocument.Deserialize(saved);var expectedPrevious=expected.Zooms.Single(z=>z.Id==previousId);
   expectedPrevious.Automatic=false;expectedPrevious.X=.22;expectedPrevious.Y=.32;
   var stale=EditDocument.Deserialize(expected.Serialize());var stalePrevious=stale.Zooms.Single(z=>z.Id==previousId);stalePrevious.X=.38;stalePrevious.Y=.50;
   using(var evaluator=new MotionEvaluator(expected))
    RequireMcp(Math.Abs(evaluator.At(.72).X-.47)<1e-8&&evaluator.At(.72).HandoffBlend==null,
     "manual-to-manual endpoint geometry is unchanged");
   string rendered=Path.Combine(work,"actual-handoff.mp4"),right=Path.Combine(work,"expected-rendered-focus.mp4"),wrong=Path.Combine(work,"stale-stored-focus.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(Doc,rendered,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.6,rangeEnd:.9);
    StudioRenderer.Export(expected,right,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.6,rangeEnd:.9);
    StudioRenderer.Export(stale,wrong,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.6,rangeEnd:.9);
   });
   double matching=ReturnFocusPixelDifference(rendered,right,.10),staleError=ReturnFocusPixelDifference(rendered,wrong,.10);
   File.WriteAllText(Path.Combine(work,"adjacent-focus-pixels.txt"),String.Format(System.Globalization.CultureInfo.InvariantCulture,
    "decoded RGB mean absolute error at 0.10s; prior rendered focus={0:F3}, stale stored focus={1:F3}",matching,staleError));
   RequireMcp(matching<1&&staleError>5,"manual-card composition uses actual inherited endpoint, not the stale stored focus");
   RequireMcp(macBytes.SequenceEqual(File.ReadAllBytes(manifest)),"handoff preview and export leave Mac source unchanged");
   dirty=false;
  }

  async Task VerifyMacCursorCutBridge(string folder){
   string work=Path.Combine(folder,"mac-cursor-cut-bridge");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"CursorBridge.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json");
   var json=EditDocument.Serializer();
   File.WriteAllLines(Path.Combine(package,"pointer.jsonl"),new[]{
    json.Serialize(new {time=.15,kind="move",location=new{x=.22,y=.5}}),
    json.Serialize(new {time=.42,kind="move",location=new{x=.22,y=.5}}),
    json.Serialize(new {time=.76,kind="move",location=new{x=.94,y=.5}}),
    json.Serialize(new {time=1d,kind="move",location=new{x=.78,y=.5}}),
    json.Serialize(new {time=1.12,kind="leftClick",location=new{x=.72,y=.5}}),
    json.Serialize(new {time=1.22,kind="move",location=new{x=.75,y=.5}})});
   File.WriteAllText(manifest,json.Serialize(new{version=28,
    media=new{screen=new{relativePath="screen.mp4"},pointerEvents=new{relativePath="pointer.jsonl"}},
    motion=new{cursor="none"},cursorStyle=new{assetID="system.touch-dot",size=2d,clickEffectStyle="none"},
    timeline=new{sourceSequence=new{kind="fullRecording"},zoomClips=new object[0]}}));
   byte[] macBytes=File.ReadAllBytes(manifest);dirty=false;await Load(package);
   Doc.Style.Frame="none";Doc.Style.Padding=0;Doc.Style.Radius=0;Doc.Style.Shadow=0;Doc.Style.Scale=1;Doc.Style.Ratio="16:9";
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedMotionLayerId=selectedVideoLayerId=selectedProjectAudioId=selectedSubtitleId=null;
   var splitButton=Find<System.Windows.Controls.Button>("Split");
   Seek(.50);splitButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   Seek(1d);splitButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.Cuts.Count==3,"real toolbar splits isolate the deleted cursor path");
   selectedPrimaryIds.Clear();selectedCut=1;
   Find<System.Windows.Controls.Button>("Delete").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.Cuts.Count==2&&Doc.Cuts[0].End==.50&&Doc.Cuts[1].Start==1d,
    "actual toolbar deletion creates the retained same-recording seam");
   double firstClick=Doc.TimelinePointer().Single(v=>v.Click).Time;
   using(var evaluator=new MotionEvaluator(Doc)){
    var seam=evaluator.CursorAt(.50);var quarter=evaluator.CursorAt(.53);var middle=evaluator.CursorAt(.56);
    var click=evaluator.CursorAt(firstClick);
    RequireMcp(seam.Visible&&Math.Abs(seam.X-.22)<1e-8&&Math.Abs(quarter.X-.2717578125)<1e-8&&Math.Abs(middle.X-.47)<1e-8,
     "bridge starts on outgoing raw endpoint, applies quintic quarter and midpoint rather than replaying deleted .94");
    RequireMcp(Math.Abs(click.X-.72)<1e-8&&evaluator.RecentClicks(firstClick,.03).Any(v=>v.Time==firstClick&&v.X==.72),
     "first retained click cuts the bridge short and keeps original cursor and click geometry");
   }
   string native=Path.Combine(work,"CursorBridge.dogscwin");Doc.Save(native);dirty=false;await Load(native);
   var saved=Doc.Serialize();
   using(var evaluator=new MotionEvaluator(Doc))
    RequireMcp(Math.Abs(evaluator.CursorAt(.56).X-.47)<1e-8,"actual Windows reopen reconstructs bridge from retained cuts");
   var different=EditDocument.Deserialize(saved);var original=different.Recordings[0];
   var revised=new RecordingAsset{Name="Separate recording identity control",Source=original.Source,Pointer=original.Pointer};
   different.Recordings.Add(revised);different.Cuts[1].RecordingAssetId=revised.Id;
   using(var evaluator=new MotionEvaluator(different))
    RequireMcp(Math.Abs(evaluator.CursorAt(.50).X-.78)<1e-8,"same file with different recording IDs must not bridge");
   var inserted=EditDocument.Deserialize(saved);inserted.Cuts.Insert(1,new Cut {Black=true,Start=0,End=.10});
   using(var evaluator=new MotionEvaluator(inserted))
    RequireMcp(!evaluator.CursorAt(.55).Visible&&Math.Abs(evaluator.CursorAt(.60).X-.78)<1e-8,
     "inserted media breaks adjacency and has no borrowed cursor");
   var anchored=EditDocument.Deserialize(saved);anchored.Style.AutoZoom=true;
   anchored.Zooms.Add(new Zoom {Start=.5,End=.9,Automatic=true,ReturnAfterEnd=true,Scale=2,EnterDuration=.14,ExitDuration=.1,
    EnterProgressOffset=.60,Easing="linear"});
   using(var evaluator=new MotionEvaluator(anchored))
    RequireMcp(Math.Abs(evaluator.At(.50).Zoom-1)<1e-8&&Math.Abs(evaluator.CursorAt(.50).X-.78)<1e-8,
     "a true rendered automatic reanchor bypasses the ordinary cursor bridge");
   var noClick=EditDocument.Deserialize(saved);noClick.Recordings[0].Pointer.RemoveAll(v=>v.Click);
   using(var evaluator=new MotionEvaluator(noClick)){
    RequireMcp(Math.Abs(evaluator.CursorAt(.64).X-.485)<1e-8&&Math.Abs(evaluator.CursorAt(.78).X-.75)<1e-8,
     "when there is no early click, bridge uses its .28-second limit");
   }
   var shortCut=EditDocument.Deserialize(saved);shortCut.Cuts[1].End=1.06;
   using(var evaluator=new MotionEvaluator(shortCut))
    RequireMcp(Math.Abs(evaluator.CursorAt(.53).X-.50)<1e-8,"bridge cannot sample beyond the incoming recording slice");
   var atClick=EditDocument.Deserialize(saved);atClick.Recordings[0].Pointer.Single(v=>v.Time==1).Click=true;
   using(var evaluator=new MotionEvaluator(atClick))
    RequireMcp(Math.Abs(evaluator.CursorAt(.50).X-.78)<1e-8,"a click on the incoming cut frame bypasses bridge");
   var offsetCursor=EditDocument.Deserialize(saved);offsetCursor.Cursor.TimeOffset=.04;
   using(var evaluator=new MotionEvaluator(offsetCursor))
    RequireMcp(!evaluator.CursorAt(.50).Visible&&Math.Abs(evaluator.CursorAt(.54).X-.22)<1e-8,
     "Windows offset still gates visibility and shifts the bridge clock");
   offsetCursor.Cursor.Asset="hidden";
   using(var evaluator=new MotionEvaluator(offsetCursor))
    RequireMcp(!evaluator.CursorAt(.60).Visible,"hidden cursor is not exposed by a cut bridge");
   string smoothed=Path.Combine(work,"bridged-cursor.mp4"),jump=Path.Combine(work,"unbridged-different-recording.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(Doc,smoothed,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.50,rangeEnd:.74);
    StudioRenderer.Export(different,jump,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.50,rangeEnd:.74);
   });
   double actualX=FindDecodedDarkCursorCenter(smoothed,.04),jumpX=FindDecodedDarkCursorCenter(jump,.04);
   File.WriteAllText(Path.Combine(work,"cursor-bridge-pixels.txt"),String.Format(System.Globalization.CultureInfo.InvariantCulture,
    "same frame normalized decoded dot center: same-recording bridge={0:F3}, different-recording no-bridge control={1:F3}",actualX,jumpX));
   RequireMcp(actualX>.35&&actualX<.62&&jumpX>.67&&jumpX<.85&&jumpX-actualX>.10,
    "decoded MP4 shows the bridged dot crossing smoothly instead of immediately appearing on the other side");
   RequireMcp(macBytes.SequenceEqual(File.ReadAllBytes(manifest)),"live Windows edit/export does not change the original Mac package");
   dirty=false;
  }
  static double FindDecodedDarkCursorCenter(string path,double time){
   using(var bytes=new MemoryStream(StudioMedia.Frame(path,time,160)))
   using(var bitmap=new System.Drawing.Bitmap(bytes)){
    double weighted=0;int count=0;
    for(int y=bitmap.Height/3;y<2*bitmap.Height/3;y++)for(int x=bitmap.Width/20;x<19*bitmap.Width/20;x++){
     var pixel=bitmap.GetPixel(x,y);
     if(pixel.R<100&&pixel.G<100&&pixel.B<100){weighted+=x;count++;}
    }
    RequireMcp(count>=3,"a visible dark cursor dot was decoded from green contrast footage: "+path);
    return weighted/count/bitmap.Width;
   }
  }

  async Task VerifyMacQuietCursorActivity(string folder){
   string work=Path.Combine(folder,"mac-quiet-cursor-activity");Directory.CreateDirectory(work);
   string package=Path.Combine(work,"Quiet.dogscproject");Directory.CreateDirectory(package);
   string screen=Path.Combine(package,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None));
   string manifest=Path.Combine(package,"project.json");
   var json=EditDocument.Serializer();
   File.WriteAllLines(Path.Combine(package,"pointer.jsonl"),new[]{
    json.Serialize(new{time=.05,kind="move",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=.10,kind="leftClick",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=.27,kind="move",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=.95,kind="leftClick",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=1.30,kind="move",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=1.45,kind="move",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=1.45,kind="leftClick",location=new{x=.4,y=.5}}),
    json.Serialize(new{time=1.45,kind="move",location=new{x=.4,y=.5}})});
   File.WriteAllText(manifest,json.Serialize(new{version=28,
    media=new{screen=new{relativePath="screen.mp4"},pointerEvents=new{relativePath="pointer.jsonl"}},
    motion=new{cursor="none"},cursorStyle=new{assetID="system.touch-dot",size=3.5,clickEffectStyle="none",pressesOnClick=false,hideWhenIdle=true,idleDelay=.25},
    timeline=new{sourceSequence=new{kind="fullRecording"},zoomClips=new object[0]}}));
   byte[] macBytes=File.ReadAllBytes(manifest);dirty=false;await Load(package);
   Doc.Style.Frame="none";Doc.Style.Padding=0;Doc.Style.Radius=0;Doc.Style.Shadow=0;Doc.Style.Scale=1;Doc.Style.Ratio="16:9";
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedMotionLayerId=selectedVideoLayerId=selectedProjectAudioId=selectedSubtitleId=null;
   var splitButton=Find<System.Windows.Controls.Button>("Split");
   Seek(.75);splitButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   Seek(1.15);splitButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.Cuts.Count==3,"actual Split toolbar isolates discarded pointer samples");
   selectedPrimaryIds.Clear();selectedCut=1;
   Find<System.Windows.Controls.Button>("Delete").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.Cuts.Count==2&&Doc.Cuts[0].End==.75&&Math.Abs(Doc.Cuts[1].Start-1.15)<1e-8&&Doc.Cursor.HideWhenIdle,
    "real Delete produces a stationary retained same-recording cut with imported idle preference");
   double laterClick=Doc.TimelinePointer().Single(v=>v.Click&&v.Time>.75).Time;
   using(var evaluator=new MotionEvaluator(Doc)){
    RequireMcp(Math.Abs(evaluator.CursorAt(.40).Opacity-2d/3)<1e-8,
     "Windows keeps its existing .15-second fade after the idle hold");
    RequireMcp(!evaluator.CursorAt(.74).Visible&&!evaluator.CursorAt(.75).Visible&&!evaluator.CursorAt(.85).Visible&&
     !evaluator.RecentClicks(.80,.2).Any(),"stationary seed and deleted click cannot revive an already idle cursor");
    RequireMcp(evaluator.CursorAt(laterClick).Visible&&evaluator.CursorAt(laterClick).Opacity==1&&
     evaluator.RecentClicks(laterClick,.1).Any(v=>v.Time==laterClick),
     "real same-timestamp click between stationary move events immediately wakes the cursor");
   }
   string native=Path.Combine(work,"Quiet.dogscwin");Doc.Save(native);dirty=false;await Load(native);
   string saved=Doc.Serialize();
   using(var evaluator=new MotionEvaluator(Doc))
    RequireMcp(!evaluator.CursorAt(.78).Visible&&evaluator.CursorAt(laterClick).Visible,
     "real Windows reopen reconstructs idle continuity and click wake");
   var moved=EditDocument.Deserialize(saved);moved.Recordings[0].Pointer.Single(v=>v.Time==.95).X=.72;
   using(var evaluator=new MotionEvaluator(moved))
    RequireMcp(evaluator.CursorAt(.75).Visible&&!evaluator.RecentClicks(.76,.1).Any(),
     "a changed-position incoming seed counts as repositioning, not as a deleted physical click");
   var foreign=EditDocument.Deserialize(saved);var original=foreign.Recordings[0];
   var other=new RecordingAsset{Name="Independent quiet recording",Source=original.Source,Pointer=original.Pointer};
   foreign.Recordings.Add(other);foreign.Cuts[1].RecordingAssetId=other.Id;
   using(var evaluator=new MotionEvaluator(foreign))
    RequireMcp(evaluator.CursorAt(.75).Visible,"a recording identity change resets activity even on the same physical file");
   var gap=EditDocument.Deserialize(saved);gap.Cuts.Insert(1,new Cut{Black=true,Start=0,End=.10});
   using(var evaluator=new MotionEvaluator(gap))
    RequireMcp(!evaluator.CursorAt(.80).Visible&&evaluator.CursorAt(.86).Visible,"inserted output gap begins a new cursor activity run");
   var delayed=EditDocument.Deserialize(saved);delayed.Cursor.TimeOffset=.05;
   using(var evaluator=new MotionEvaluator(delayed))
    RequireMcp(!evaluator.CursorAt(.76).Visible&&!evaluator.CursorAt(.82).Visible&&!evaluator.CursorAt(laterClick+.049).Visible&&
     evaluator.CursorAt(laterClick+.050001).Visible,"Windows time offset shifts click wake and preserves cut visibility boundaries");
   string quiet=Path.Combine(work,"quiet-cut.mp4"),identity=Path.Combine(work,"independent-recording-control.mp4"),wake=Path.Combine(work,"click-wake.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(Doc,quiet,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.75,rangeEnd:.90);
    StudioRenderer.Export(foreign,identity,90,30,(p,s)=>{},CancellationToken.None,rangeStart:.75,rangeEnd:.90);
    StudioRenderer.Export(Doc,wake,90,30,(p,s)=>{},CancellationToken.None,rangeStart:laterClick,rangeEnd:laterClick+.14);
   });
   int hidden=CountDecodedDarkCursorPixels(quiet,.04),reset=CountDecodedDarkCursorPixels(identity,.04),clicked=CountDecodedDarkCursorPixels(wake,.04);
   File.WriteAllText(Path.Combine(work,"idle-cut-pixels.txt"),String.Format(System.Globalization.CultureInfo.InvariantCulture,
    "dark cursor pixels: quiet={0}, new-identity reset={1}, real click wake={2}",hidden,reset,clicked));
   RequireMcp(hidden==0&&reset>=3&&clicked>=3,"decoded exported MP4 proves no stationary-cut flash and visible identity reset/real click wake");
   RequireMcp(macBytes.SequenceEqual(File.ReadAllBytes(manifest)),"idle preview/export leaves original Mac manifest unchanged");
   dirty=false;
  }
  static int CountDecodedDarkCursorPixels(string path,double time){
   using(var bytes=new MemoryStream(StudioMedia.Frame(path,time,160)))
   using(var bitmap=new System.Drawing.Bitmap(bytes)){
    int count=0;
    for(int y=bitmap.Height/3;y<2*bitmap.Height/3;y++)for(int x=bitmap.Width/20;x<19*bitmap.Width/20;x++){
     var p=bitmap.GetPixel(x,y);if(p.R<100&&p.G<100&&p.B<100)count++;
    }
    return count;
   }
  }

  static async Task VerifySelectedRangeExport(string folder){
   string root=Path.Combine(folder,"selected-range-export");Directory.CreateDirectory(root);
   string source=Path.Combine(root,"two-colors.mp4"),audio=Path.Combine(root,"two-tones.wav"),output=Path.Combine(root,"only-second.mp4");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=0.7 -f lavfi -i color=c=blue:s=160x90:r=30:d=0.7 "+
     "-filter_complex [0:v][1:v]concat=n=2:v=1:a=0 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=440:sample_rate=48000:duration=0.7 "+
     "-f lavfi -i sine=frequency=930:sample_rate=48000:duration=0.7 -filter_complex [0:a][1:a]concat=n=2:v=0:a=1 "+
     "-c:a pcm_s16le "+Media.Q(audio),CancellationToken.None);
    var program=StudioMedia.Import(source);
    program.Cuts=new List<Cut>{new Cut{Start=0,End=.7},new Cut{Start=.7,End=1.4}};
    program.AudioClips.Add(new AudioClip{Kind="effect",Name="Two tones",Path=audio,Start=0,Duration=1.4,SourceDuration=1.4});
    program.GenerateZooms();
    var original=program.Serialize();
    StudioRenderer.Export(program,output,160,30,(percent,title)=>{},CancellationToken.None,rangeStart:.7,rangeEnd:1.4);
    RequireMcp(Math.Abs(StudioMedia.Import(output).Duration-.7)<.08&&original==program.Serialize(),
     "encoding only the selected output range does not change the open project");
    using(var stream=new MemoryStream(StudioMedia.Frame(output,.14,160)))using(var frame=new System.Drawing.Bitmap(stream)){
     var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(pixel.B>150&&pixel.R<90,"selected export starts on the original second clip, not the start of the program");
    }
    byte[] samples=DecodeSystemAudio(output);
    RequireMcp(SystemTone(samples,.1,930)>.009&&SystemTone(samples,.1,440)<.004,
     "selected export retains audio from the original program time");
    string selectedAudio=Path.Combine(root,"only-second.m4a");
    ProjectAudio.Render(program,selectedAudio,CancellationToken.None,.7,1.4);
    var audioSlice=DecodeSystemAudio(selectedAudio);
    RequireMcp(Math.Abs(ProjectAudio.ProbeAudio(selectedAudio)-.7)<.08&&SystemTone(audioSlice,.1,930)>.009&&
     SystemTone(audioSlice,.1,440)<.004,"M4A range is rendered on the original timeline and starts at zero in the export");
   });
  }


  internal static void RunMacProjectAudioTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-project-audio-results.txt");
   string work=Path.Combine(bin,"mac-project-audio-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string package=Path.Combine(work,"Mix.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),mic=Path.Combine(package,"microphone.wav"),clip=Path.Combine(package,"insert.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1.3 -f lavfi -i sine=frequency=440:sample_rate=48000:duration=1.3 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000:duration=1.3 -c:a pcm_s16le "+Media.Q(mic),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=green:s=160x90:r=30:d=0.7 -f lavfi -i sine=frequency=1320:sample_rate=48000:duration=0.7 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "+Media.Q(clip),CancellationToken.None);
    string id1="ea76d653-e47d-4fd2-b794-ff8c9678ed08",id2="cd4ad2d9-b4a0-413d-9326-581cda25610f",id3="fde33503-cdcf-4e83-be6c-96a272d4de71";
    var json=EditDocument.Serializer();
    var media=new {screen=new {relativePath="screen.mp4"},microphone=new {relativePath="microphone.wav"}};
    var segments=new object[]{
     new {id=id1,sourceStart=0.0,sourceDuration=.6,playbackRate=1},
     new {id=id2,sourceStart=.6,sourceDuration=.6,playbackRate=1},
     new {id=id3,sourceStart=0.0,sourceDuration=.6,playbackRate=1,media=new {path="insert.mp4",name="Added media",transferSound=new {volume=.3}}}
    };
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,json.Serialize(new {version=28,title="Mix",media,
     audio=new {systemVolume=.46,microphoneVolume=.32,isSystemMuted=true,isMicrophoneMuted=false},
     timeline=new {sourceSequence=new {kind="edited",segments},primarySegmentAudioOverrides=new object[]{
      id2,new {systemVolume=.7,isSystemMuted=false,isMicrophoneMuted=true},id3,new {microphoneVolume=.1}
     }}}));
    byte[] original=File.ReadAllBytes(manifest);
    var imported=OpenMacTimeline(package);
    RequireMcp(imported.Style.SystemVolume==.46&&imported.Style.Volume==.32&&imported.Style.IsSystemMuted&&!imported.Style.IsMicrophoneMuted,
     "Mac project mix imports global levels and separate mute flags");
    RequireMcp(imported.Cuts[0].AudioOverride==null&&imported.Cuts[1].AudioOverride.SystemVolume==.7&&
      imported.Cuts[2].AudioOverride.SystemVolume==.3&&imported.Cuts[2].AudioOverride.IsSystemMuted==false,
     "recording overrides inherit Mac globals; inserted video keeps its own sound despite a partial override");
    string windows=Path.Combine(work,"Mix.dogscwin");imported.Save(windows);
    var reopened=EditDocument.ReadProject(windows);
    RequireMcp(reopened.Style.SystemVolume==.46&&reopened.Style.Volume==.32&&reopened.Style.IsSystemMuted&&!reopened.Style.IsMicrophoneMuted,
     "Windows save and reopen retain the authored Mac project mix");
    string output=Path.Combine(work,"mix.mp4");
    StudioRenderer.Export(reopened,output,90,30,(_,message)=>{},CancellationToken.None);
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,.16,440)<.003&&SystemTone(pcm,.16,880)>.01&&
      SystemTone(pcm,.76,440)>.015&&SystemTone(pcm,.76,880)<.003&&SystemTone(pcm,1.36,1320)>.007,
     "actual MP4 keeps microphone, system, and inserted source independently audible according to the authored mix");
    string interop=Path.Combine(work,"interop");
    RunMacInteropSample(package,interop);
    var summary=Map(json.DeserializeObject(File.ReadAllText(Path.Combine(interop,"windows-timeline.json"))));
    var mix=Map(summary["recordingMix"]);
    RequireMcp(Convert.ToDouble(mix["SystemVolume"])==.46&&Convert.ToDouble(mix["Volume"])==.32&&
     original.SequenceEqual(File.ReadAllBytes(manifest)),"interop records the authored mix without changing the Mac project");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media,timeline=new {sourceSequence=new {kind="fullRecording"},
     primarySegmentAudioOverrides=new object[]{"00000000-0000-4000-8000-000000000001",new {isMicrophoneMuted=true}}}}));
    var whole=OpenMacTimeline(package);
    RequireMcp(whole.Style.SystemVolume==.82&&whole.Style.Volume==.9&&!whole.Style.IsSystemMuted&&!whole.Style.IsMicrophoneMuted&&
      whole.Cuts.Single().AudioOverride.IsMicrophoneMuted==true,"missing audio object uses Mac defaults and implicit full recording retains its audio override");
    File.WriteAllText(report,"PASS: Mac global recording mix, implicit full-recording audio override, independent inserted sound, Windows reopen and actual MP4 channels.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }


  internal static void RunMacProjectExportTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-project-export-results.txt");
   string work=Path.Combine(bin,"mac-project-export-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string package=Path.Combine(work,"Export.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=0.4 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var media=new {screen=new {relativePath="screen.mp4"}};
    var timeline=new {sourceSequence=new {kind="fullRecording"}};
    var json=EditDocument.Serializer();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media,timeline,exportSettings=new{
     frameRate=60,resolution=EditDocument.ExportResolutions[0],videoCodec="hevc",quality="compact"
    }}));
    var original=File.ReadAllBytes(manifest);
    string portable=Path.Combine(work,"Export.dogscwin");
    OpenMacTimeline(package).Save(portable);
    var doc=EditDocument.ReadProject(portable);
    RequireMcp(doc.FrameRate==30&&doc.Width==160&&doc.Height==90&&doc.ExportResolution==EditDocument.ExportResolutions[0]&&
      doc.EffectiveExportFrameRate==60&&doc.ExportVideoCodec=="hevc"&&doc.ExportQuality=="compact",
      "Mac export settings survive migration without changing capture metadata");
    string output=Path.Combine(work,"requested-hevc.mp4");
    StudioRenderer.Export(doc,output,doc.ExportShortEdge(doc.ExportResolution),doc.EffectiveExportFrameRate,(_,message)=>{},CancellationToken.None);
    using(var probe=Media.Start("ffprobe","-v error -select_streams v:0 -show_entries stream=codec_name,width,height,avg_frame_rate -of default=nw=1 "+Media.Q(output),true)){
     var errors=probe.StandardError.ReadToEndAsync();string details=probe.StandardOutput.ReadToEnd();probe.WaitForExit();
     RequireMcp(probe.ExitCode==0&&details.Contains("codec_name=hevc")&&details.Contains("width=160")&&details.Contains("height=90")&&details.Contains("avg_frame_rate=60/1"),
       "real export uses migrated HEVC/source pixels/60 FPS: "+details+errors.Result);
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"exporting the Windows copy must not modify the Mac settings");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media,timeline,exportSettings=new {frameRate=120,resolution="1440p",quality="maximum"}}));
    var legacy=OpenMacTimeline(package);
    RequireMcp(legacy.EffectiveExportFrameRate==120&&legacy.ExportResolution=="1440p"&&legacy.ExportQuality=="maximum"&&legacy.ExportVideoCodec=="h264",
     "legacy Mac explicit FPS and quality survive; omitted codec means H.264");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media,timeline}));
    var defaults=OpenMacTimeline(package);
    RequireMcp(defaults.EffectiveExportFrameRate==60&&defaults.ExportVideoCodec=="h264"&&defaults.ExportQuality=="high"&&defaults.ExportResolution==EditDocument.ExportResolutions[0],
      "missing export settings use Mac defaults, not Windows capture-derived settings");
    File.WriteAllText(report,"PASS: Mac export settings round-trip; actual native-size HEVC at 60 FPS; capture metadata and source manifest unchanged; Mac defaults and legacy 120 FPS state.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }


  internal static void RunMacProjectOpeningTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-project-opening-results.txt");
   string work=Path.Combine(bin,"mac-project-opening-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string package=Path.Combine(work,"Opening.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),camera=Path.Combine(package,"camera.mp4"),image=Path.Combine(package,"sticker.png");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=96x72:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(camera),CancellationToken.None);
    using(var pic=new System.Drawing.Bitmap(48,48))using(var paint=System.Drawing.Graphics.FromImage(pic)){
     paint.Clear(System.Drawing.Color.Red);pic.Save(image,System.Drawing.Imaging.ImageFormat.Png);
    }
    string manifest=Path.Combine(package,"project.json");
    var json=EditDocument.Serializer();
    string screenLabel="\u5c4f\u5e55",cameraLabel="\u6444\u50cf\u5934",stickerLabel="\u8d34\u56fe";
    var sequence=new {isEnabled=true,preset="\u4fa7\u6ed1",motionCurve="swift",duration=1.5,stagger=.4,
     includedElements=new[]{screenLabel,cameraLabel,stickerLabel},elementOrder=new[]{stickerLabel,screenLabel,cameraLabel}};
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"},camera=new {relativePath="camera.mp4"}},
     openingSequence=sequence,timeline=new {sourceSequence=new {kind="fullRecording"},stickerClips=new[]{
      new {relativePath="sticker.png",timing=new {startTime=0,duration=1.9},position=new {x=.55,y=.45},width=.24,
       animation="slideRight",enterDuration=.9,exitAnimation="none",backdropBlur=0,shadowOpacity=0,layerIndex=1}
    }}}));
    var raw=File.ReadAllBytes(manifest);
    string portable=Path.Combine(work,"Opening.dogscwin");
    var imported=OpenMacTimeline(package);
    imported.Style.Background="solid";imported.Style.ColorA="#101010";imported.Style.ColorB="#101010";
    imported.Save(portable);
    var doc=EditDocument.ReadProject(portable);
    RequireMcp(doc.OpeningSequence.Order.SequenceEqual(new[]{"stickers","screen","camera"})&&doc.OpeningSequence.Duration==1.5&&
     doc.OpeningSequence.Stagger==.4&&doc.OpeningSequence.Preset=="sideSlide","Mac opening settings survive Windows save and reopen");
    RequireMcp(ProjectOpening.At(doc,.29,"stickers").Opacity>.9&&ProjectOpening.At(doc,.29,"screen").Opacity==0&&
     ProjectOpening.At(doc,.65,"screen").Opacity>.6&&ProjectOpening.At(doc,.65,"camera").Opacity==0&&
     ProjectOpening.At(doc,1.5,"camera").Opacity==1,"separate elements enter in authored order without a final jump");
    var side=ProjectOpening.At(doc,.53,"screen");
    doc.OpeningSequence.Preset="converge";
    var converge=ProjectOpening.At(doc,.53,"screen");
    doc.OpeningSequence.Preset="light3D";
    var tilted=ProjectOpening.At(doc,.53,"screen");
    RequireMcp(side.Y==0&&converge.Y<0&&tilted.RotationY<0&&tilted.Perspective>0,"distinct opening presets retain direction and screen 3D tilt");
    using(var evaluator=new MotionEvaluator(doc)){
     var geometry=SceneLayout.Make(doc,160,90,evaluator.At(.65),.65);
     var finished=SceneLayout.Make(doc,160,90,evaluator.At(1.60),1.60);
     RequireMcp(!geometry.ScreenProjector(doc,.65,160,90).Identity(geometry.Frame)&&
      finished.ScreenProjector(doc,1.60,160,90).Identity(finished.Frame),"Light 3D drives the native renderer's perspective and settles at identity");
    }
    string tiltedOutput=Path.Combine(work,"opening-light-3d.mp4");
    StudioRenderer.Export(doc,tiltedOutput,90,30,(_,message)=>{},CancellationToken.None);
    doc.OpeningSequence.Preset="sideSlide";
    string output=Path.Combine(work,"opening.mp4");
    StudioRenderer.Export(doc,output,90,30,(_,message)=>{},CancellationToken.None);
    var early=OpeningColorCounts(output,.34);var mid=OpeningColorCounts(output,.74);var late=OpeningColorCounts(output,1.6);
    RequireMcp(early[0]>35&&early[1]<10&&early[2]<10&&mid[0]>50&&mid[1]<10&&mid[2]>250&&late[0]>50&&late[1]>45&&late[2]>250,
     "actual MP4 shows sticker then screen then camera: "+String.Join(",",early)+" / "+String.Join(",",mid)+" / "+String.Join(",",late));
    var tiltedEarly=OpeningColorCounts(tiltedOutput,.65);var slideEarly=OpeningColorCounts(output,.65);
    var tiltedLate=OpeningColorCounts(tiltedOutput,1.60);
    RequireMcp(tiltedEarly[2]>250&&Math.Abs(tiltedEarly[2]-slideEarly[2])>100&&
     Math.Abs(tiltedLate[2]-late[2])<75,"Light 3D and side slide produce distinct rendered frames, then settle identically");
    RequireMcp(!ProjectVideo.CameraBounds(doc,.70,160,90).HasValue&&ProjectVideo.CameraBounds(doc,1.60,160,90).HasValue,
     "camera layout readback follows the same opening timing as export");
    doc.OpeningSequence.Included=new[]{"screen"};
    doc.OpeningSequence.Validate();
    RequireMcp(ProjectOpening.At(doc,.25,"screen").Opacity>0&&ProjectOpening.At(doc,0,"stickers").Opacity==1&&
     !ProjectOpening.OwnsStickerEntry(doc,doc.Overlays.Single()),"unselected opening layers retain their ordinary animation");
    RequireMcp(raw.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac opening metadata remains unchanged");
    string phasePackage=Path.Combine(work,"ZoomPhase.dogscproject");Directory.CreateDirectory(phasePackage);
    File.Copy(screen,Path.Combine(phasePackage,"screen.mp4"));
    string phaseManifest=Path.Combine(phasePackage,"project.json");
    var phaseTimeline=new {sourceSequence=new {kind="fullRecording"},zoomClips=new[]{
     new {id=Guid.NewGuid().ToString(),startTime=.2,endTime=1.2,scale=3d,origin="manual",target="recording",
      focus=new {x=.5,y=.5},easing="linear",enterDuration=.4,exitDuration=.4,
      enterProgressOffset=.25,exitProgressOffset=.5}
    }};
    File.WriteAllText(phaseManifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},timeline=phaseTimeline}));
    var phaseBytes=File.ReadAllBytes(phaseManifest);
    var phaseDoc=OpenMacTimeline(phasePackage);
    string phaseProject=Path.Combine(work,"ZoomPhase.dogscwin");
    phaseDoc.Save(phaseProject);
    var reopenedPhase=EditDocument.ReadProject(phaseProject);
    var phaseZoom=reopenedPhase.Zooms.Single();
    RequireMcp(phaseZoom.EnterProgressOffset==.25&&phaseZoom.ExitProgressOffset==.5,
     "Mac manual zoom offsets survive native save and reopen without rewriting the Mac manifest");
    using(var evaluator=new MotionEvaluator(reopenedPhase)){
     RequireMcp(Math.Abs(evaluator.At(.2).Zoom-1.5)<1e-8&&Math.Abs(evaluator.At(.4).Zoom-2.25)<1e-8&&
      Math.Abs(evaluator.At(.8).Zoom-3)<1e-8&&Math.Abs(evaluator.At(1.4).Zoom-1.5)<1e-8&&Math.Abs(evaluator.At(1.6).Zoom-1)<1e-8,
      "imported standalone manual zoom enters at its authored phase, holds, and resumes its authored return");
     phaseZoom.Easing="quadratic";
     phaseZoom.EnterProgressOffset=1d/3;
     RequireMcp(Math.Abs(evaluator.At(.3).Zoom-2)<.00001,"zoom phase offset is applied before easing, not after it");
    }
    var baselineManifest=json.Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="fullRecording"},zoomClips=new[]{
      new {id=Guid.NewGuid().ToString(),startTime=.2,endTime=1.2,scale=3d,focus=new {x=.5,y=.5},
       easing="linear",enterDuration=.4,exitDuration=.4}
     }}});
    RequireMcp(phaseBytes.SequenceEqual(File.ReadAllBytes(phaseManifest)),"phase evaluation leaves Mac source bytes unchanged");
    File.WriteAllText(phaseManifest,baselineManifest);
    var legacyPhase=OpenMacTimeline(phasePackage);
    using(var evaluator=new MotionEvaluator(legacyPhase))
     RequireMcp(legacyPhase.Zooms.Single().EnterProgressOffset==0&&legacyPhase.Zooms.Single().ExitProgressOffset==0&&
      Math.Abs(evaluator.At(.4).Zoom-2)<1e-8&&Math.Abs(evaluator.At(1.4).Zoom-2)<1e-8,
      "legacy Mac zoom with no phase keys retains the existing zero-phase curve");
    File.WriteAllBytes(phaseManifest,phaseBytes);
    File.WriteAllText(report,"PASS: Mac layered opening travels with its authored preset, easing and sequence; Windows reopen and actual MP4 show sticker, screen and camera entrants.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacInsertedOpeningTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-inserted-opening-results.txt");
   string work=Path.Combine(bin,"mac-inserted-opening-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string screen=Path.Combine(work,"screen.mp4"),still=Path.Combine(work,"title.png"),html=Path.Combine(work,"title.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1.1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    using(var image=new System.Drawing.Bitmap(160,90)){
     using(var g=System.Drawing.Graphics.FromImage(image)){
      g.Clear(System.Drawing.Color.Red);g.FillRectangle(System.Drawing.Brushes.White,115,12,18,62);
     }
     image.Save(still,System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#00ff00}i{position:absolute;left:72%;top:14%;width:11%;height:69%;background:#fff}</style><i></i>");
    var json=EditDocument.Serializer();
    var observations=new List<string>();
    foreach(bool useHtml in new[]{false,true}){
     string kind=useHtml?"html":"still";
     string package=Path.Combine(work,kind+".dogscproject");Directory.CreateDirectory(package);
     File.Copy(screen,Path.Combine(package,"screen.mp4"));File.Copy(still,Path.Combine(package,"title.png"));File.Copy(html,Path.Combine(package,"title.html"));
     string manifest=Path.Combine(package,"project.json");
     var media=new {path="screen.mp4",motionPath=useHtml?"title.html":null,imagePath=useHtml?null:"title.png",name=kind,fileDuration=1.1,usesFrameStyle=useHtml};
     var sequence=new {isEnabled=true,preset="\u8f7b 3D",motionCurve="swift",duration=.64,stagger=0,
      includedElements=new[]{"\u5c4f\u5e55"},elementOrder=new[]{"\u5c4f\u5e55"}};
     File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},openingSequence=sequence,
      timeline=new {sourceSequence=new {kind="edited",segments=new[]{
       new {id=Guid.NewGuid().ToString(),sourceStart=0,sourceDuration=1.03,playbackRate=1,media=media}
      }}}}));
     byte[] original=File.ReadAllBytes(manifest);
     var doc=OpenMacTimeline(package);doc.Style.Background="solid";doc.Style.ColorA="#e1bf15";doc.Style.ColorB=doc.Style.ColorA;
     RequireMcp(doc.Cuts.Count==1&&doc.Cuts[0].Black&&(useHtml?doc.MotionClips.Single().Framed:doc.Cuts[0].StillImagePath!=null&&!doc.Cuts[0].StillFramed),
      kind+" imports as the intended main-track source");
     string project=Path.Combine(work,kind+".dogscwin");doc.Save(project);doc=EditDocument.ReadProject(project);
     string tilted=Path.Combine(work,kind+"-3d.mp4"),slide=Path.Combine(work,kind+"-slide.mp4");
     StudioRenderer.Export(doc,tilted,90,30,(_,message)=>{},CancellationToken.None);
     doc.OpeningSequence.Preset="sideSlide";
     StudioRenderer.Export(doc,slide,90,30,(_,message)=>{},CancellationToken.None);
     int color=useHtml?1:0;
     var early=OpeningColorCounts(tilted,.02);var mid=OpeningColorCounts(tilted,.17);
     var late=OpeningColorCounts(tilted,.83);var slideMid=OpeningColorCounts(slide,.17);var slideLate=OpeningColorCounts(slide,.83);
     RequireMcp(early[color]<15&&mid[color]>300&&late[color]>3200&&mid[color]<late[color]-400&&early[2]<15,
      kind+" enters instead of showing the placeholder: "+early[color]+" / "+mid[color]+" / "+late[color]);
     int travel=InsertedOpeningFrameDifference(tilted,slide,.17),settled=InsertedOpeningFrameDifference(tilted,slide,.83);
     RequireMcp(travel>300&&settled<100,
      kind+" slide and Light 3D differ in position and settle the same: "+travel+" / "+settled);
     using(var source=new MemoryStream(StudioMedia.Frame(tilted,.02,160)))
     using(var frame=new System.Drawing.Bitmap(source)){
      var pixel=frame.GetPixel(80,44);
      RequireMcp(pixel.R>140&&pixel.G>120&&pixel.B<70,kind+" reveals the authored backdrop before the card enters");
     }
     RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),kind+" left the Mac manifest untouched");
     observations.Add(kind+": early="+early[color]+", 3D-mid="+mid[color]+", slide-mid="+slideMid[color]+", settled="+late[color]+", geometry differences during/after="+travel+"/"+settled);
    }
    File.WriteAllText(report,"PASS: imported full-canvas still and framed HTML open over the authored backdrop, with distinct 3D and slide geometry in real MP4 frames.\n"+
     String.Join("\n",observations)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacInsertedFramingTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-inserted-framing-results.txt");
   string work=Path.Combine(bin,"mac-inserted-framing-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Cards.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),still=Path.Combine(package,"title.png"),html=Path.Combine(package,"title.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1.1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    using(var image=new System.Drawing.Bitmap(90,90)){
     using(var g=System.Drawing.Graphics.FromImage(image))g.Clear(System.Drawing.Color.Magenta);
     image.Save(still,System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#ff00ff}</style>");
    var authored=new {canvas=new {padding=180d,contentScale=.72,contentPosition=new {x=.25,y=.66},cornerRadius=36d,
     borderWidth=12d,insetOpacity=1d,borderHex="#00FFFF",screenFrame="windowLight",screenFrameTitle="Card",shadowStrength=.95,screenFrameToolbarScale=1.5}};
    var segments=Enumerable.Range(0,4).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0,sourceDuration=.33,
     playbackRate=1,sceneStyle=authored,media=new {path="screen.mp4",fileDuration=1.1,name="Card "+i,
      usesFrameStyle=i>0,imagePath=i!=2?"title.png":null,motionPath=i==2?"title.html":null}}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    foreach(var cut in doc.Cuts){
     cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#ffe89f";
    }
    doc.Cuts[3].MacSegmentCanvasStyle.Shadow=0;
    string saved=Path.Combine(work,"Cards.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(!doc.Cuts[0].StillFramed&&doc.Cuts[1].StillFramed&&doc.MotionClips.Single().Framed,
     "Mac per-card use-frame settings survive save and reopen");
    string output=Path.Combine(work,"inserted-framing.mp4");
    StudioRenderer.Export(doc,output,360,30,(_,message)=>{},CancellationToken.None);
    var observations=new List<string>();
    for(int i=0;i<4;i++){
     double time=.16+.33*i;
     using(var stream=new MemoryStream(StudioMedia.Frame(output,time,640)))
     using(var frame=new System.Drawing.Bitmap(stream)){
      int left=640,top=360,right=0,bottom=0,cyan=0,chrome=0,shade=0;
      for(int y=0;y<360;y++)for(int x=0;x<640;x++){
       var p=frame.GetPixel(x,y);
       if(p.R>145&&p.B>135&&p.G<85){left=Math.Min(left,x);top=Math.Min(top,y);right=Math.Max(right,x);bottom=Math.Max(bottom,y);}
       if(p.G>120&&p.B>125&&p.R<95)cyan++;
      }
      var layout=SceneLayout.Make(doc,640,360,new Pose(),time,i!=2?(double?)1:null,i==0);
      int center=(int)(layout.Frame.Left+layout.Frame.Width/2);
      for(int y=Math.Max(0,(int)Math.Ceiling(layout.Frame.Top+3));y<layout.Video.Top;y++)
       for(int x=center-9;x<=center+9;x++){
        var p=frame.GetPixel(x,y);
        if(p.R>140&&Math.Abs(p.R-p.G)<15&&Math.Abs(p.R-p.B)<20)chrome++;
       }
      for(int y=(int)layout.Frame.Bottom+7;y<(int)layout.Frame.Bottom+19;y++)
       for(int x=center-12;x<=center+12;x++){
        var p=frame.GetPixel(x,y);
        if(p.R<242&&p.R>70&&p.G>50&&p.B<p.G-16)shade++;
       }
      RequireMcp(Math.Abs(left-layout.Video.Left)<6&&Math.Abs(top-layout.Video.Top)<7&&
       Math.Abs(right-layout.Video.Right)<7&&Math.Abs(bottom-layout.Video.Bottom)<7,
       "encoded insert respects authored padding, placement and source aspect: "+i+" "+left+","+top+","+right+","+bottom+" expected "+layout.Video);
      RequireMcp(i==0?cyan<15&&chrome==0&&shade<12:cyan>200&&chrome>18&&(i==3?shade<12:shade>20),
       "framed clips show cyan border, native title bar and independent shadow, while flat clip omits all: "+i+" "+cyan+"/"+chrome+"/"+shade);
      observations.Add(i+": bounds="+left+","+top+","+right+","+bottom+" border/titlebar/shadow="+cyan+"/"+chrome+"/"+shade);
     }
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: actual MP4 shows authored fit and placement without chrome on a flat still, and actual borders, title bars and shadows on framed still and HTML.\n"+
     String.Join("\n",observations)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacFlatHtmlTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-flat-html-results.txt");
   string work=Path.Combine(bin,"mac-flat-html-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"FlatHtml.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"split.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;height:100%;background:#00ff00}i{display:block;width:50%;height:100%;background:#ff0000}</style><i></i>");
    var clip=new {path="screen.mp4",fileDuration=1d,name="Split",usesFrameStyle=false,motionPath="split.html",sourceAspectRatio=1d};
    var segments=new object[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.54,playbackRate=1,media=clip,
      sceneStyle=new {canvas=new {contentScale=.5,contentPosition=new {x=.75,y=.25},crop=new {x=.5,y=0,width=.5,height=1}}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.22,playbackRate=1,media=clip,
      sceneStyle=new {canvas=new {contentScale=.5,contentPosition=new {x=.75,y=.25}}}}
    };
    var sequence=new {isEnabled=true,preset="\u4fa7\u6ed1",motionCurve="swift",duration=.4,stagger=0,
     includedElements=new[]{"\u5c4f\u5e55"},elementOrder=new[]{"\u5c4f\u5e55"}};
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     openingSequence=sequence,timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Crop=new CanvasCrop {X=.5,Width=.5};
    foreach(var cut in doc.Cuts){
     cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#314cdb";
    }
    string saved=Path.Combine(work,"FlatHtml.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.MotionClips.Count==2&&doc.MotionClips.All(m=>m.MainSourceAspect==1&&!m.Framed),"portable geometry survives reopening");
    string output=Path.Combine(work,"flat-html.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    Func<System.Drawing.Color,bool> blue=p=>p.B>135&&p.B>p.R+65&&p.B>p.G+45;
    Func<System.Drawing.Color,bool> green=p=>p.G>155&&p.G>p.R+95&&p.G>p.B+65;
    Func<System.Drawing.Color,bool> red=p=>p.R>155&&p.R>p.G+95&&p.R>p.B+65;
    foreach(double t in new[]{0d,.02,.16,.47,.66}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,t,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
      if(t==0)RequireMcp(blue(frame.GetPixel(160,90)),"the first frame leaves backdrop visible");
      else if(t<.03){
       var blend=frame.GetPixel(160,90);
       RequireMcp(blend.B>70&&blend.G>100&&blend.G<225,"opening fades at the final placement rather than moving the card");
      }
      else if(t<.54){
       RequireMcp(blue(frame.GetPixel(102,90))&&blue(frame.GetPixel(293,90))&&green(frame.GetPixel(134,10))&&
        green(frame.GetPixel(266,169)),"cropped right half at x120..280 keeps the Mac cover rect and does not slide at "+t);
      }else{
       RequireMcp(red(frame.GetPixel(134,90))&&green(frame.GetPixel(259,90))&&blue(frame.GetPixel(134,3)),
        "uncropped clip shows both halves and the full-source fit despite the recording crop");
      }
     }
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: unframed main HTML uses its own crop, source aspect, authored position and scale, and keeps only opening opacity. A neighboring unscoped clip never inherits recording crop.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacVideoTransferAspectTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-video-transfer-aspect-results.txt");
   string work=Path.Combine(bin,"mac-video-transfer-aspect-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"VideoTransfer.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"red.mp4"),screen=Path.Combine(package,"blue.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    string movedId=Guid.NewGuid().ToString(),manifest=Path.Combine(package,"project.json");
    var segments=new object[]{
     new {id=movedId,sourceStart=.1,sourceDuration=.32,playbackRate=1d,
      media=new {path="red.mp4",fileDuration=1d,name="Keep aspect",usesFrameStyle=true,sourceAspectRatio=1.25,
       screenAppearance=new {borderWidth=30,borderColor="#FFFF00",insetOpacity=1,shadowStrength=0,screenFrame="none"}},
      sceneStyle=new {canvas=new {padding=90,cornerRadius=0,shadowStrength=0,borderWidth=30,borderColor="#FFFF00",insetOpacity=1,
       crop=new {x=0,y=0,width=.5,height=1}}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.65,playbackRate=1d}
    };
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="blue.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    var original=File.ReadAllBytes(manifest);var sourceBytes=File.ReadAllBytes(source);var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Cuts[0].MacSegmentCanvasStyle.Background="solid";doc.Cuts[0].MacSegmentCanvasStyle.ColorA="#303030";
    var initial=doc.Cuts.Single(c=>c.Id==movedId);
    RequireMcp(initial.InsertedVideoAspect==1.25&&initial.InsertedVisualCrop.Width==.5,"original aspect and independent crop imported");
    DemoteMainVideo(doc,movedId,.2,"videoInFront");doc.Validate();
    var overlay=doc.VideoClips.Single();var width=overlay.Width;var point=overlay.X;
    RequireMcp(overlay.CameraMode=="videoInFront","first demotion adopts the manual camera order");
    var roundTrip=EditDocument.Deserialize(doc.Serialize());
    PromoteVideoLayer(roundTrip,movedId,.2);
    DemoteMainVideo(roundTrip,movedId,.2,"pictureInPicture");
    RequireMcp(roundTrip.VideoClips.Single().CameraMode=="videoInFront","return to overlay preserves the saved camera order");
    RequireMcp(overlay.Id==movedId&&Math.Abs(overlay.SourceStart-.1)<1e-8&&Math.Abs(overlay.Duration-.32)<1e-8&&
     overlay.MainTrackStyle.Canvas.Crop.Width==.5&&overlay.MainTrackStyle.InsertedScreenAppearance.BorderColor=="#FFFF00",
     "demotion retains identity and scopes main-track crop and border");
    string between=Path.Combine(work,"Overlay.dogscwin");doc.Save(between);doc=EditDocument.ReadProject(between);
    RequireMcp(doc.VideoClips.Single().Width==width&&doc.VideoClips.Single().X==point,"overlay geometry unchanged across saving");
    PromoteVideoLayer(doc,movedId,.2);doc.Validate();
    string saved=Path.Combine(work,"Promoted.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var restored=doc.Cuts.Single(c=>c.Id==movedId);
    RequireMcp(restored.InsertedVideoAspect==1.25,"edited aspect must survive overlay roundtrip, got "+restored.InsertedVideoAspect);
    RequireMcp(restored.InsertedVisualCrop.Width==.5&&restored.MainVideoFramed&&restored.InsertedScreenAppearance.BorderColor=="#FFFF00"&&
     doc.VideoClips.Count==0&&sourceBytes.SequenceEqual(File.ReadAllBytes(doc.RecordingPath(restored))),"style and original content survive restoring the same clip");
    string output=Path.Combine(work,"transfer-aspect.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    int w=0,h=0;
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,.34,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     Func<System.Drawing.Color,bool> red=p=>p.R>170&&p.G<65&&p.B<65;
     w=Enumerable.Range(0,320).Count(x=>red(frame.GetPixel(x,90)));
     h=Enumerable.Range(0,180).Count(y=>red(frame.GetPixel(160,y)));
    }
    RequireMcp(h>130&&Math.Abs(w-.625*h)<=3,"actual framed content uses fixed aspect and crop: "+w+"x"+h);
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&sourceBytes.SequenceEqual(File.ReadAllBytes(source)),"original Mac manifest and video untouched");
    File.WriteAllText(report,"PASS: an authored video aspect survives main/overlay/main with save and reopen on each track. Actual cropped MP4 content "+w+"x"+h+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMcpMediaDecorationTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-mcp-media-decoration-results.txt");
   string work=Path.Combine(bin,"mac-mcp-media-decoration-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   try{
    string package=Path.Combine(work,"DecorationEdit.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"blue.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    using(var bitmap=new System.Drawing.Bitmap(160,90)){
     using(var g=System.Drawing.Graphics.FromImage(bitmap))g.Clear(System.Drawing.Color.Blue);
     bitmap.Save(Path.Combine(package,"still.png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    var segments=Enumerable.Range(0,3).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.28,playbackRate=1d,
     media=new {path="blue.mp4",fileDuration=1d,name="Card "+i,usesFrameStyle=true,imagePath=i==2?null:"still.png",
      screenAppearance=new {screenFrame="none",borderWidth=30,cornerRadius=0,shadowStrength=0,insetOpacity=1,borderColor="#00FFFF"}},
     sceneStyle=i==1?new {canvas=new {screenFrame="none",padding=115,borderColor="#00FF00",borderWidth=30,cornerRadius=0,shadowStrength=0,insetOpacity=1}}:null}).ToArray();
    var json=McpPipe.Json();string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="blue.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    doc.Style.Frame="none";doc.Style.Border=20;doc.Style.BorderColor="#FFFF00";doc.Style.BorderOpacity=1;doc.Style.Radius=0;doc.Style.Shadow=0;
    doc.Style.Background="solid";doc.Style.ColorA="#202020";
    editor=new Studio(Path.Combine(work,"decoration-memo.json"));editor.recordingWorkSuspended=true;editor.Doc=doc;
    Func<string,object,Dictionary<string,object>> call=(op,args)=>{
     string response;RequireMcp(editor.TryParityMcp(op,json.Deserialize<Dictionary<string,object>>(json.Serialize(args)),out response),op+" dispatches");
     return Map(json.DeserializeObject(response));
    };
    Func<int,object,object> update=(i,value)=>new {id=segments[i].id,patch=new {media=new {screenAppearance=value}}};
    Func<int,object> inspect=i=>{
     var reply=call("timeline_inspect",new {ids=new[]{segments[i].id}});
     var entry=Map(((System.Collections.IList)reply["objects"])[0]);return Map(Map(entry["value"])["media"])["screenAppearance"];
    };
    RequireMcp(Equals(Map(inspect(0))["borderColor"],"#00FFFF"),"read initial asset border");
    call("timeline_update",new {revision=editor.ParityRevision,
     changes=new[]{update(0,new {borderColor="#FF0000"}),update(1,new {borderColor="#FF0000"}),update(2,null)}});
    string rev=editor.ParityRevision,state=editor.Doc.Serialize();int undo=editor.undo.Count;bool invalid=false;
    try{call("timeline_update",new {revision=rev,changes=new[]{update(0,new {borderWidth=10}),update(1,new {insetOpacity=3})}});}
    catch(ArgumentException ex){invalid=ex.Message.Contains("insetOpacity");}
    RequireMcp(invalid&&editor.ParityRevision==rev&&editor.undo.Count==undo&&editor.Doc.Serialize()==state,"out-of-range batch is atomic");
    var appearance=Map(inspect(0));
    RequireMcp(Equals(appearance["borderColor"],"#FF0000")&&Math.Abs(McpNumber(appearance,"borderWidth")-30)<.001&&
     McpNumber(appearance,"insetOpacity")==1&&inspect(2)==null,"partial patch preserved related authored fields and clear is visible");
    string saved=Path.Combine(work,"DecorationEdit.dogscwin");editor.Doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts[0].InsertedScreenAppearance.BorderColor=="#FF0000"&&doc.Cuts[1].InsertedScreenAppearance.BorderColor=="#FF0000"&&
     doc.Cuts[1].MacSegmentCanvasStyle.BorderColor=="#00FF00"&&doc.Cuts[2].InsertedScreenAppearance==null&&doc.Style.BorderColor=="#FFFF00",
     "asset, segment and global settings remain independent");
    string output=Path.Combine(work,"mcp-media-decoration.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var observations=new List<string>();
    for(int i=0;i<3;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.13+i*.28,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     var counts=new int[3];
     for(int y=20;y<160;y++)for(int x=20;x<300;x++){
      var p=frame.GetPixel(x,y);
      if(p.B<90){if(p.R>145&&p.G<90)counts[0]++;else if(p.G>145&&p.R<90)counts[1]++;else if(p.R>145&&p.G>145)counts[2]++;}
     }
     observations.Add(String.Join("/",counts));
     RequireMcp(counts[i]>500&&counts.Where((v,n)=>n!=i).All(v=>v<100),"distinct asset/segment/global borders: "+observations.Last());
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: MCP asset appearance reads, edits and clears independently of segment and global styles. Invalid batch is atomic. Actual MP4 red/green/yellow counts: "+String.Join(", ",observations)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}}
  }
  internal static void RunMacMcpMediaAspectTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-mcp-media-aspect-results.txt");
   string work=Path.Combine(bin,"mac-mcp-media-aspect-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   try{
    string package=Path.Combine(work,"MediaAspect.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"red.mp4"),html=Path.Combine(package,"responsive.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#ff00ff}@media(max-aspect-ratio:3/4){html,body{background:#00ff00}}</style>");
    var segments=Enumerable.Range(0,4).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1,
     media=new {path="red.mp4",fileDuration=1d,name="Media "+i,usesFrameStyle=true,motionPath=i<2?"responsive.html":null,sourceAspectRatio=2d},
     sceneStyle=new {canvas=new {padding=90,cornerRadius=0,shadowStrength=0}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");var json=McpPipe.Json();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="red.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    foreach(var cut in doc.Cuts){cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#314cdb";}
    editor=new Studio(Path.Combine(work,"aspect-memo.json"));editor.recordingWorkSuspended=true;editor.Doc=doc;
    Func<string,object,Dictionary<string,object>> call=(op,args)=>{
     string response;
     RequireMcp(editor.TryParityMcp(op,json.Deserialize<Dictionary<string,object>>(json.Serialize(args)),out response),op+" dispatches");
     return Map(json.DeserializeObject(response));
    };
    Func<int,object,object> change=(i,value)=>new {id=segments[i].id,patch=new {media=new {sourceAspectRatio=value}}};
    Func<int,object> read=i=>{
     var reply=call("timeline_inspect",new {ids=new[]{segments[i].id}});
     var entry=Map(((System.Collections.IList)reply["objects"])[0]);return Map(Map(entry["value"])["media"])["sourceAspectRatio"];
    };
    RequireMcp(Convert.ToDouble(read(0))==2&&Convert.ToDouble(read(2))==2,"both imported aspect overrides are inspectable");
    call("timeline_update",new {revision=editor.ParityRevision,changes=new[]{change(0,.6),change(2,1d),change(3,null)}});
    var revision=editor.ParityRevision;var state=editor.Doc.Serialize();int undo=editor.undo.Count;bool invalid=false;
    try{call("timeline_update",new {revision,changes=new[]{change(0,1.5),change(2,-1)}});}
    catch(ArgumentException ex){invalid=ex.Message.Contains("sourceAspectRatio");}
    RequireMcp(invalid&&revision==editor.ParityRevision&&undo==editor.undo.Count&&state==editor.Doc.Serialize(),"invalid ratio leaves the entire batch unpublished");
    RequireMcp(Convert.ToDouble(read(0))==.6&&Convert.ToDouble(read(1))==2&&Convert.ToDouble(read(2))==1&&read(3)==null,"inspect reflects overrides and reset");
    string saved=Path.Combine(work,"MediaAspect.dogscwin");editor.Doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.MotionClips[0].MainSourceAspect==.6&&doc.Cuts[2].InsertedVideoAspect==1&&!doc.Cuts[3].InsertedVideoAspect.HasValue,"save/reopen preserves overrides and fallback");
    string output=Path.Combine(work,"mcp-media-aspect.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var ranges=new List<int>();
    for(int i=0;i<4;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.11+i*.23,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     var p=frame.GetPixel(160,90);
     if(i==0)RequireMcp(p.G>180&&p.R<60&&p.B<60,"HTML override triggers portrait CSS");
     if(i==1)RequireMcp(p.R>180&&p.B>180&&p.G<60,"neighbor HTML keeps landscape CSS");
     if(i>=2)ranges.Add(Enumerable.Range(0,320).Count(x=>{var c=frame.GetPixel(x,90);return c.R>170&&c.B<60&&c.G<60;}));
    }
    RequireMcp(ranges[0]>=135&&ranges[0]<=160&&Math.Abs(ranges[1]-(16d/9)*ranges[0])<=3,
     "reset restores the decoded 16:9 width at the same fitted height: "+String.Join("/",ranges));
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original manifest unchanged");
    File.WriteAllText(report,"PASS: MCP media aspect read/write and null reset, invalid batch atomicity, HTML responsive CSS and video decoded aspect after save and MP4 export.\nVideo pixel widths "+String.Join("/",ranges)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}}
  }
  internal static void RunMacMcpInsertCropTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-mcp-insert-crop-results.txt");
   string work=Path.Combine(bin,"mac-mcp-insert-crop-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   try{
    string package=Path.Combine(work,"CropEdit.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),image=Path.Combine(package,"split.png");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    using(var bitmap=new System.Drawing.Bitmap(160,80)){
     using(var g=System.Drawing.Graphics.FromImage(bitmap)){g.Clear(System.Drawing.Color.Lime);g.FillRectangle(System.Drawing.Brushes.Red,0,0,80,80);}
     bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
    }
    var segments=Enumerable.Range(0,2).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1,
     media=new {path="screen.mp4",fileDuration=1d,name="Still "+i,usesFrameStyle=false,imagePath="split.png"}}).ToArray();
    string manifest=Path.Combine(package,"project.json");var json=EditDocument.Serializer();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest),asset=File.ReadAllBytes(image);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";doc.Style.Crop=new CanvasCrop {X=.125,Width=.25};
    doc.Style.Scale=.55;doc.Style.X=.1;doc.Style.Y=.8;doc.Style.Padding=145;doc.Style.Background="solid";doc.Style.ColorA="#314cdb";
    editor=new Studio(Path.Combine(work,"mcp-crop-memo.json"));editor.recordingWorkSuspended=true;editor.Doc=doc;
    Func<string,object,object> change=(id,fields)=>new {id,patch=new {sceneStyle=new {canvas=new {crop=fields}}}};
    Action<string,object> call=(tool,args)=>{
     string result;RequireMcp(editor.TryParityMcp(tool,McpPipe.Json().Deserialize<Dictionary<string,object>>(json.Serialize(args)),out result),tool+" dispatches");
    };
    string first=doc.Cuts[0].Id,second=doc.Cuts[1].Id;
    call("timeline_update",new {revision=editor.ParityRevision,changes=new[]{change(first,new {x=.5,width=.5})}});
    string before=editor.Doc.Serialize(),revision=editor.ParityRevision;int undo=editor.undo.Count;
    bool rejected=false;
    try{call("timeline_update",new {revision,changes=new[]{change(first,new {x=0}),change(second,new {x=.8,width=.6})}});}
    catch(ArgumentException ex){rejected=ex.Message.Contains("Crop");}
    RequireMcp(rejected&&editor.ParityRevision==revision&&editor.undo.Count==undo&&editor.Doc.Serialize()==before,
     "invalid second crop rejects the whole MCP edit without changing project, revision or undo");
    string outputJson;editor.TryParityMcp("timeline_inspect",McpPipe.Json().Deserialize<Dictionary<string,object>>(json.Serialize(new {ids=new[]{first}})),out outputJson);
    var entry=Map(((System.Collections.IList)Map(json.DeserializeObject(outputJson))["objects"])[0]);
    var scoped=Map(Map(Map(Map(entry["value"])["sceneStyle"])["canvas"])["crop"]);
    RequireMcp(McpNumber(scoped,"x")==.5&&McpNumber(scoped,"y")==0&&McpNumber(scoped,"width")==.5&&McpNumber(scoped,"height")==1,
     "MCP inspection returns the edited rectangle including inherited-in-rectangle coordinates");
    string saved=Path.Combine(work,"CropEdit.dogscwin");editor.Doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Style.Crop.X==.125&&doc.Style.Crop.Width==.25&&doc.Cuts[0].Crop==null&&
     doc.Cuts[0].InsertedVisualCrop.X==.5&&!doc.Cuts[0].StillFramed&&doc.Cuts[1].MacFlatDefault,"recording crop and neighboring defaults are unchanged");
    string output=Path.Combine(work,"mcp-insert-crop.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    Func<System.Drawing.Color,bool> red=p=>p.R>170&&p.G<75&&p.B<75;
    Func<System.Drawing.Color,bool> green=p=>p.G>170&&p.R<75&&p.B<75;
    var evidence=new List<string>();
    for(int i=0;i<2;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.15+i*.3,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     var left=frame.GetPixel(i==0?85:35,90);var right=frame.GetPixel(i==0?235:285,90);var top=frame.GetPixel(160,8);
     RequireMcp(i==0?green(left)&&green(right)&&green(top):red(left)&&green(right)&&!green(top),
      "export renders the edited right half at full centered fit; the other still remains full");
     evidence.Add("phase "+i+": "+left+" "+right+" "+top);
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&asset.SequenceEqual(File.ReadAllBytes(image)),"original manifest and PNG unchanged");
    File.WriteAllText(report,"PASS: MCP timeline updates and inspects insert crop; an invalid batch preserves project, revision and undo. MP4 verified after save and reopen.\n"+String.Join("\n",evidence)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}}
  }
  internal static void RunMotionElementCanvasTest(bool main=false,bool drag=false,bool keys=false,bool pick=false,bool multi=false,bool marquee=false,bool textStyle=false,bool shapeStyle=false,bool quickText=false,bool imageStyle=false,bool backgroundStyle=false){
   string prefix=backgroundStyle?"motion-element-background":imageStyle?"motion-element-image":quickText?"motion-element-quick-text":shapeStyle?"motion-element-shape":textStyle?"motion-element-text":marquee?"motion-element-marquee":multi?"motion-element-multi":pick?"motion-element-pick":keys?"motion-element-keys":main&&drag?"main-motion-element-drag":drag?"motion-element-drag":main?"main-motion-element-canvas":"motion-element-canvas";
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,prefix+"-results.txt");
   string work=Path.Combine(bin,prefix+"-test",Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(work);
   Studio editor=null;
   var oldContext=SynchronizationContext.Current;
   SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
   try{
    var evidence=new List<string>();
    foreach(string mode in textStyle||shapeStyle||quickText||imageStyle||backgroundStyle?new[]{"overlay","projected"}:marquee?new[]{"overlay","framed","projected"}:pick?new[]{"overlay","projected"}:keys?new[]{"overlay","framed"}:main?new[]{"flat","framed","projected"}:new[]{"overlay"}){
    main=mode!="overlay";
    var cut=new Cut{Start=0,End=3,Black=true};
    var doc=new EditDocument{Width=320,Height=180,Cuts=new List<Cut>{cut}};
    doc.Style.Ratio="16:9";
    if(backgroundStyle){
     doc.Source=Path.Combine(work,"background-source.mp4");doc.Duration=3;
     if(!File.Exists(doc.Source))StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=3 -an -c:v libx264 -pix_fmt yuv420p "+
      Media.Q(doc.Source),CancellationToken.None);
    }
    var clip=new HtmlMotionClip{Id="test-html",Name="HTML test",Width=.48,X=.63,Y=.61,Opacity=.75,
     Start=.15,Duration=1,SourceStart=.25,SourceDuration=4,PlaybackRate=2,
     Html=@"<!doctype html><style>body{margin:0}i{position:absolute;left:15%;top:24%;width:22%;height:30%;background:red}
#hidden{visibility:hidden}</style><i id='sample'></i><i id='hidden'></i>
<script>window.dogsc={seek(t){document.getElementById('sample').style.transform='translateX('+(t*50)+'px)';}};</script>"};
    if(main){
     cut.Speed=1.25;cut.Start=.15;cut.MacInsertedMedia=true;
     cut.MacSegmentCanvasStyle=new Appearance{Background="solid",ColorA="#000000",Padding=70,Radius=0,Shadow=0,Frame="window",
      Crop=new CanvasCrop{X=.2,Y=.11,Width=.7,Height=.78}};
     clip.Html=clip.Html.Replace("#hidden{visibility:hidden}","#hidden{visibility:hidden}#out{left:1%;width:4%;background:lime}")
      .Replace("<i id='hidden'></i>","<i id='hidden'></i><i id='out'></i>");
     clip.MainId=cut.Id;clip.Framed=mode!="flat";clip.MainSourceAspect=2;
     if(mode=="projected")doc.ScreenBase=new ScreenMotionState{RotationX=15,RotationY=-18,RotationZ=14,Perspective=.9};
    }
    if(pick)clip.Html=clip.Html.Replace("#hidden{visibility:hidden}",
     "#hidden{visibility:hidden}#under{left:8%;top:12%;width:72%;height:64%;background:blue}")
     .Replace("<i id='sample'></i>","<i id='under'></i><i id='sample'></i>");
    if(textStyle||quickText)clip.Html=clip.Html.Replace("<i id='sample'></i>","<i id='sample' style='left:29%;width:45%;background:black;font:bold 36px monospace;color:white'>III</i>");
    string imageFile=Path.Combine(work,"replacement.png");
    if(imageStyle||backgroundStyle){
     using(var bitmap=new System.Drawing.Bitmap(12,12))
     using(var graphics=System.Drawing.Graphics.FromImage(bitmap))
     using(var stream=new MemoryStream()){
      graphics.Clear(System.Drawing.Color.Red);
      bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
      string image="data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());
      if(backgroundStyle)clip.Html=clip.Html.Replace("body{margin:0}","body{margin:0;background:red}")
       .Replace("<i id='sample'></i>","<i id='sample' style='background:white'></i>");
      else clip.Html=clip.Html.Replace("<i id='sample'></i>",mode=="overlay"?
       "<img id='sample' style='position:absolute;left:29%;top:24%;width:35%;height:30%' src='"+image+"'>":
       "<i id='sample' style='left:29%;width:35%;background-image:url("+image+");background-size:cover'></i>");
      graphics.Clear(System.Drawing.Color.Lime);
      bitmap.Save(imageFile,System.Drawing.Imaging.ImageFormat.Png);
     }
    }
    doc.MotionClips.Add(clip);
    if(drag){
     clip.ElementEdits["#sample"]=new Dictionary<string,object>{{"dx",24d},{"dy",9d},{"fill","#ff0000"}};
     if(main)clip.Html=clip.Html.Replace("left:15%","left:29%");
     var twin=EditDocument.Serializer().Deserialize<HtmlMotionClip>(EditDocument.Serializer().Serialize(clip));
     twin.Id="twin";twin.MainId=null;twin.Start=1.4;twin.Duration=.3;doc.MotionClips.Add(twin);
    }
    if(main)ProjectMotion.SyncSoundtracks(doc);
    editor=new Studio(Path.Combine(work,mode+"-selection-memo.json"));
    var stage=editor.Find<System.Windows.Controls.Grid>("Stage");
    stage.Width=580;stage.Height=410;
    stage.Measure(new System.Windows.Size(580,410));stage.Arrange(new System.Windows.Rect(0,0,580,410));
    editor.Doc=doc;
    if(main)editor.SelectPrimaryFromTimeline(0,System.Windows.Input.ModifierKeys.None,.35);
    else {editor.tab=MotionLayerTab;editor.selectedMotionLayerId=clip.Id;editor.position=.35;editor.BuildInspector();}
    Action<Task> wait=task=>{
     if(!task.IsCompleted){
      var loop=new System.Windows.Threading.DispatcherFrame();
      task.ContinueWith(_=>{loop.Continue=false;},TaskScheduler.Default);
      System.Windows.Threading.Dispatcher.PushFrame(loop);
     }
     task.GetAwaiter().GetResult();
    };
    editor.RefreshPreview();
    var settle=new System.Windows.Threading.DispatcherFrame();
    var poll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
    var deadline=Stopwatch.StartNew();
    poll.Tick+=(s,e)=>{
     if((!editor.rendering&&editor.displayedPreviewVersion==editor.renderVersion)||deadline.Elapsed.TotalSeconds>=20)
      settle.Continue=false;
    };
    Action settlePreview=()=>{
     if(!editor.rendering&&editor.displayedPreviewVersion==editor.renderVersion)return;
     deadline.Restart();settle=new System.Windows.Threading.DispatcherFrame();
     poll.Start();System.Windows.Threading.Dispatcher.PushFrame(settle);poll.Stop();
    };
    settlePreview();
    RequireMcp(editor.displayedPreviewVersion==editor.renderVersion,"actual preview frame published "+
     editor.displayedPreviewVersion+"/"+editor.renderVersion+": "+editor.Find<System.Windows.Controls.TextBlock>("Status").Text);
    var list=editor.motionElements;
    var button=editor.inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Name=="InspectMotionElements");
    string original=doc.Serialize(),revision=editor.ParityRevision;
    int history=editor.undo.Count;
    button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    if(!button.IsEnabled){
     var pending=new System.Windows.Threading.DispatcherFrame();
     System.Windows.DependencyPropertyChangedEventHandler completed=(s,e)=>{if(button.IsEnabled)pending.Continue=false;};
     button.IsEnabledChanged+=completed;
     System.Windows.Threading.Dispatcher.PushFrame(pending);
     button.IsEnabledChanged-=completed;
    }
    RequireMcp(list.Items.Count==(pick?3:2),"inspector exposes visible elements plus the page background: "+editor.motionElementStatus.Text);
    Action flushSelection=()=>{
     var selected=new System.Windows.Threading.DispatcherFrame();
     list.Dispatcher.BeginInvoke(new Action(()=>selected.Continue=false),System.Windows.Threading.DispatcherPriority.Background);
     System.Windows.Threading.Dispatcher.PushFrame(selected);
    };
    if(imageStyle||backgroundStyle){
     string imageKey=backgroundStyle?"background":"#sample";
     list.SelectedItem=list.Items.Cast<object>().Single(item=>MotionElementKey(item)==imageKey);
     var replace=editor.inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Name=="ReplaceMotionElementImage");
     var reset=editor.inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Name=="ResetMotionElementImage");
     RequireMcp(replace.Visibility==System.Windows.Visibility.Visible&&reset.Visibility==System.Windows.Visibility.Collapsed,"image row offers replacement");
     Func<int,int> count=channel=>{
      settlePreview();
      RequireMcp(editor.displayedPreviewVersion==editor.renderVersion,"image preview published: "+mode);
      var frame=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
       System.Windows.Media.PixelFormats.Bgra32,null,0);
      int stride=frame.PixelWidth*4;
      var bytes=new byte[stride*frame.PixelHeight];frame.CopyPixels(bytes,stride,0);
      return Enumerable.Range(0,bytes.Length/4).Count(i=>bytes[4*i+channel]>120&&
       bytes[4*i+(channel+1)%3]<65&&bytes[4*i+(channel+2)%3]<65);
     };
     var sourceBytes=File.ReadAllBytes(imageFile);
     int originalRed=count(2),originalGreen=count(1);
     RequireMcp(originalRed>100,"original image is red: "+mode+" red="+originalRed+" green="+originalGreen);
     int steps=0,priorRed=originalRed,priorGreen=originalGreen,priorBlue=count(0);
     if(backgroundStyle){
      var panel=editor.inspector.Children.OfType<System.Windows.Controls.StackPanel>()
       .Single(p=>p.Children.OfType<System.Windows.Controls.Button>().Any(b=>b.Name=="ApplyMotionElementText"));
      var fill=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementFill");
      var apply=panel.Children.OfType<System.Windows.Controls.Button>().Single();
      RequireMcp(MotionElementBox(editor.motionInspection,MotionElementFields(list.SelectedItem)).IsEmpty&&
       panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementSize").Visibility==System.Windows.Visibility.Collapsed,
       "background is editable from inspector and excluded from canvas hits and transforms");
      fill.Text="#0000FF";apply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
      wait(editor.InspectMotionElements(clip,list,editor.motionElementStatus,new[]{imageKey},imageKey));
      priorRed=count(2);priorGreen=count(1);int blue=count(0);
      RequireMcp(blue>priorBlue+100&&priorRed<originalRed-100&&editor.undo.Count==history+1,"background fill changes actual pixels to blue");
      priorBlue=blue;steps++;
     }
     wait(editor.ReplaceMotionElementImage(editor.motionInspection,imageKey,imageFile));
     int editedRed=count(2),editedGreen=count(1);
     RequireMcp(editedGreen>originalGreen+100&&(backgroundStyle?count(0)<priorBlue-100:editedRed<originalRed-100)&&editor.undo.Count==history+steps+1&&doc.Assets.Count==1&&
      reset.Visibility==System.Windows.Visibility.Visible,"new image is green, import and override share one undo entry: "+mode);
     wait(editor.ReplaceMotionElementImage(editor.motionInspection,imageKey,imageFile));
     RequireMcp(editor.undo.Count==history+steps+1,"same file is a no-op");
     var imageProject=Path.Combine(work,mode+"-image.dogscwin");
     editor.Doc.Save(imageProject);
     editor.History(false);
     RequireMcp(count(2)==priorRed&&count(1)==priorGreen&&count(0)==priorBlue&&editor.undo.Count==history+steps&&editor.Doc.Assets.Count==0&&
      editor.Doc.MotionClips.Single().ElementEdits.Count==steps,"one undo removes replacement and import");
     if(backgroundStyle){editor.History(false);RequireMcp(count(2)==originalRed,"second undo restores original background");}
     var reopenedImage=EditDocument.ReadProject(imageProject);
     string owned=(string)Map(reopenedImage.MotionClips.Single().ElementEdits[imageKey])["image"];
     RequireMcp(!String.Equals(imageFile,owned,StringComparison.OrdinalIgnoreCase)&&File.ReadAllBytes(owned).SequenceEqual(sourceBytes)&&
      File.ReadAllBytes(imageFile).SequenceEqual(sourceBytes),"reopened project owns an unchanged copy");
     editor.Doc=reopenedImage;editor.RefreshPreview();
     RequireMcp(count(1)==editedGreen&&count(2)==editedRed,"reopened image renders: "+mode);
     if(backgroundStyle){
      var reopenedClip=reopenedImage.MotionClips.Single();
      var serializer=EditDocument.Serializer();
      var unchanged=serializer.Deserialize<HtmlMotionClip>(serializer.Serialize(reopenedClip));
      unchanged.Id="unchanged-background";unchanged.ElementEdits.Clear();unchanged.Duration=.4;
      unchanged.Start=1.4;
      if(main){
       unchanged.Start=reopenedImage.Length;
       var firstCut=reopenedImage.Cuts.Single();
       var secondCut=firstCut.CopyRange(firstCut.Start,firstCut.Start+unchanged.Duration*firstCut.Speed);
       reopenedImage.Cuts.Add(secondCut);unchanged.MainId=secondCut.Id;
      }
      reopenedImage.MotionClips.Add(unchanged);
      string mp4=Path.Combine(work,mode+"-background.mp4");
      StudioRenderer.Export(reopenedImage,mp4,180,30,(_,message)=>{},CancellationToken.None);
      Func<double,int,int> countColor=(time,channel)=>{
       using(var frameStream=new MemoryStream(StudioMedia.Frame(mp4,time,320)))
       using(var bitmap=new System.Drawing.Bitmap(frameStream)){
        int total=0;
        for(int y=0;y<bitmap.Height;y+=2)for(int x=0;x<bitmap.Width;x+=2){
         var pixel=bitmap.GetPixel(x,y);
         if(channel==1?pixel.G>100&&pixel.R<75&&pixel.B<75:pixel.R>100&&pixel.G<75&&pixel.B<75)total++;
        }
        return total;
       }
      };
      int replaced=countColor(.35,1),unmodified=countColor(unchanged.Start+.2,2);
      RequireMcp(replaced>100&&unmodified>100&&countColor(.35,2)<replaced/4&&
       countColor(unchanged.Start+.2,1)<unmodified/4,"encoded image replacement does not leak to same-HTML clip: "+mode);
      evidence.Add(mode+" MP4: "+replaced+" green samples in edited clip; "+unmodified+" red samples in unchanged clip");
     }
     evidence.Add(mode+(backgroundStyle?": original red, fill blue, replacement green, sequential undo, reopened portable image green":
      ": original red, replacement green, one undo restores red, reopened portable image green"));
     editor.Doc=null;editor.closing=true;editor.Window.Close();editor=null;
     continue;
    }
    if(textStyle||shapeStyle||quickText){
     list.SelectedIndex=0;
     var panel=editor.inspector.Children.OfType<System.Windows.Controls.StackPanel>()
      .Single(x=>x.Children.OfType<System.Windows.Controls.Button>().Any(b=>b.Name=="ApplyMotionElementText"));
     var input=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementText");
     var color=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementColor");
     var font=panel.Children.OfType<System.Windows.Controls.ComboBox>().Single(x=>x.Name=="MotionElementFont");
     var bold=panel.Children.OfType<System.Windows.Controls.CheckBox>().Single(x=>x.Name=="MotionElementBold");
     var size=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementSize");
     var fill=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementFill");
     var stroke=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementStroke");
     var width=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementStrokeWidth");
     var rotation=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementRotation");
     var opacity=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementOpacity");
     var radius=panel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementRadius");
     var apply=panel.Children.OfType<System.Windows.Controls.Button>().Single();
     Action click=()=>apply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
     Func<byte[]> previewBytes=()=>{
      settlePreview();
      RequireMcp(editor.displayedPreviewVersion==editor.renderVersion,"text style preview published: "+mode);
      var bitmap=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
       System.Windows.Media.PixelFormats.Bgra32,null,0);
      int stride=bitmap.PixelWidth*4;
      var bytes=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(bytes,stride,0);return bytes;
     };
     RequireMcp(size.Text=="100"&&panel.Visibility==System.Windows.Visibility.Visible&&
      (shapeStyle?input.Visibility==System.Windows.Visibility.Collapsed&&fill.Visibility==System.Windows.Visibility.Visible:
       input.Text=="III"&&bold.IsChecked==true),"loads selected DOM style");
     double initialWidth=McpNumber(MotionElementFields(list.SelectedItem),"w");
     double initialHeight=McpNumber(MotionElementFields(list.SelectedItem),"h");
     var before=previewBytes();
     click();
     if(quickText){
      var sample=editor.motionInspection;
      double textScale;
      var view=MotionPreviewRect(stage,sample,out textScale);
      var textBox=MotionElementBox(sample,MotionElementFields(list.SelectedItem));
      double x=textBox.Left+textBox.Width/2,y=textBox.Top+textBox.Height/2;
      if(sample.Projection!=null){var projected=sample.Projection.Project(x,y);x=projected.X;y=projected.Y;}
      var point=new System.Windows.Point(view.Left+x*textScale,view.Top+y*textScale);
      Action<string,bool> submit=(value,cancel)=>{
       flushSelection();
       RequireMcp(editor.TryPickMotionElement(stage,point,editor.motionElementHandle,false,true,true)&&editor.motionTextPopup==null&&
        editor.ReleaseMotionTextPress()&&editor.motionTextPopup!=null,
        "double-click on selected text handle opens canvas editor on release: "+mode);
       var content=(System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)editor.motionTextPopup.Child).Child;
       var popupInput=content.Children.OfType<System.Windows.Controls.TextBox>().Single();
       RequireMcp(popupInput.Text=="III","canvas editor starts with current text");
       popupInput.Text=value;
       var popupButton=content.Children.OfType<System.Windows.Controls.StackPanel>().Single().Children
        .OfType<System.Windows.Controls.Button>().Single(b=>b.Name==(cancel?"CancelMotionCanvasText":"ApplyMotionCanvasText"));
       popupButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
       flushSelection();
      };
      submit("Cancelled",true);submit("III",false);
      RequireMcp(doc.Serialize()==original&&editor.undo.Count==history,"cancel and unchanged canvas text leave history unchanged");
      submit("WWW",false);
      settlePreview();
      if(editor.motionElements.SelectedItem==null)wait(editor.InspectMotionElements(clip,list,editor.motionElementStatus,new[]{"#sample"},"#sample"));
     }else if(shapeStyle){
      fill.Text="#00FF00";stroke.Text="#0000FF";size.Text="125";width.Text="25";click();
      RequireMcp(doc.Serialize()==original&&editor.undo.Count==history,"rejects out-of-range stroke before applying any field");
      width.Text="6";rotation.Text="181";opacity.Text="80";radius.Text="10";click();
      RequireMcp(doc.Serialize()==original&&editor.undo.Count==history,"rejects out-of-range rotation before applying any field");
      rotation.Text="30";click();
     }else{
     input.Text="WWW";color.Text="not-a-color";click();
     RequireMcp(doc.Serialize()==original&&editor.undo.Count==history&&editor.ParityRevision==revision,"no-op and invalid color leave history unchanged");
     color.Text="#00FF00";size.Text="301";click();
     RequireMcp(doc.Serialize()==original&&editor.undo.Count==history,"rejects out-of-range size before applying any field");
     font.Text="Arial";bold.IsChecked=false;size.Text="125";click();
     }
     if(!apply.IsEnabled){
      var applied=new System.Windows.Threading.DispatcherFrame();
      System.Windows.DependencyPropertyChangedEventHandler finished=(s,e)=>{if(apply.IsEnabled)applied.Continue=false;};
      apply.IsEnabledChanged+=finished;
      System.Windows.Threading.Dispatcher.PushFrame(applied);
      apply.IsEnabledChanged-=finished;
     }
     var measured=MotionElementFields(list.SelectedItem);
     double expectedWidth=quickText?initialWidth:1.25*(shapeStyle?initialWidth*Math.Sqrt(3)/2+initialHeight/2:initialWidth);
     RequireMcp(Math.Abs(McpNumber(measured,"w")-expectedWidth)<.5&&
      (shapeStyle?Equals(measured["fill"],"rgb(0, 255, 0)"):
       input.Text=="WWW"&&Equals(measured["text"],"WWW")&&(quickText||
        Convert.ToString(measured["fontFamily"]).Contains("Arial")&&McpNumber(measured,"fontWeight")==400)),
      "browser reinspection reads changed style and scaled bounds: "+mode);
     var after=previewBytes();
     int green=0;
     int blue=0;
     for(int i=0;i<after.Length;i+=4)if(after[i+1]>100&&after[i+1]>after[i]+35&&after[i+1]>after[i+2]+35)green++;
     if(shapeStyle)for(int i=0;i<after.Length;i+=4)if(after[i]>100&&after[i]>after[i+1]+35&&after[i]>after[i+2]+35)blue++;
     RequireMcp((quickText||green>12)&&(!shapeStyle||blue>12)&&!before.SequenceEqual(after)&&editor.undo.Count==history+1,
      "visible style colors and one history entry: "+mode+" green="+green+" blue="+blue);
     var saved=Path.Combine(work,mode+".dogscwin");
     editor.Doc.Save(saved);
     editor.History(false);
     RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),original)&&before.SequenceEqual(previewBytes()),"one undo restores document and rendered pixels: "+mode);
     var reopened=EditDocument.ReadProject(saved);
     var savedPatch=Map(reopened.MotionClips.Single().ElementEdits["#sample"]);
     RequireMcp(quickText?Equals(savedPatch["text"],"WWW"):McpNumber(savedPatch,"scale")==1.25&&
      (shapeStyle?Equals(savedPatch["fill"],"#00FF00")&&Equals(savedPatch["strokeColor"],"#0000FF")&&McpNumber(savedPatch,"strokeWidth")==6&&
       McpNumber(savedPatch,"rotation")==30&&McpNumber(savedPatch,"opacity")==.8&&McpNumber(savedPatch,"radius")==10:
       Equals(savedPatch["text"],"WWW")&&Equals(savedPatch["color"],"#00FF00")&&Equals(savedPatch["fontFamily"],"Arial")&&McpNumber(savedPatch,"fontWeight")==400),
      "reopened project retains style overrides");
     editor.Doc=reopened;editor.RefreshPreview();
     RequireMcp(after.SequenceEqual(previewBytes()),"save/reopen restores actual preview: "+mode);
     if(shapeStyle){
      var comparison=EditDocument.ReadProject(saved);
      var comparisonPatch=Map(comparison.MotionClips.Single().ElementEdits["#sample"]);
      comparisonPatch.Remove("radius");
      editor.Doc=comparison;editor.RefreshPreview();
      RequireMcp(!after.SequenceEqual(previewBytes()),"removing radius alone changes rendered corners: "+mode);
      comparisonPatch["radius"]=10;
      comparisonPatch.Remove("opacity");
      editor.RefreshPreview();
      var opaque=previewBytes();
      RequireMcp(Enumerable.Range(0,opaque.Length/4).Count(i=>after[i*4+1]>100&&after[i*4+1]>after[i*4]+35&&
       after[i*4+1]>after[i*4+2]+35&&opaque[i*4+1]>after[i*4+1]+20)>12,"removing opacity alone brightens rendered fill: "+mode);
     }
     evidence.Add(mode+(quickText?": canvas text changed from III to WWW; cancel and unchanged apply discarded":
      ": 125% measured; "+green+" green pixels"+(shapeStyle?", "+blue+" blue stroke pixels; 30 degree bounds, 80% opacity and 10 px radius verified in preview":"; Arial 400"))+
      "; one undo and save/reopen match preview");
     editor.Doc=null;editor.closing=true;editor.Window.Close();editor=null;
     continue;
    }
    if(pick){
     var sample=editor.motionInspection;
     double stageScale=Math.Min(stage.ActualWidth/sample.Pixels.Width,stage.ActualHeight/sample.Pixels.Height);
     Func<double,double,System.Windows.Point> toStage=(x,y)=>{
      if(sample.Projection!=null){var p=sample.Projection.Project(x,y);x=p.X;y=p.Y;}
      return new System.Windows.Point((stage.ActualWidth-sample.Pixels.Width*stageScale)/2+x*stageScale,
       (stage.ActualHeight-sample.Pixels.Height*stageScale)/2+y*stageScale);
     };
     Func<object,Dictionary<string,object>> fields=o=>((KeyValuePair<Dictionary<string,object>,string>)o).Key;
     Func<string,System.Windows.Rect> byKey=key=>MotionElementBox(sample,list.Items.Cast<object>().Select(fields).Single(el=>Equals(el["key"],key)));
     var under=byKey("#under");var smaller=byKey("#sample");
     var overlap=toStage(smaller.X+smaller.Width*.5,smaller.Y+smaller.Height*.5);
     var bigOnly=toStage((smaller.Right+under.Right)*.5,under.Y+under.Height*.5);
     var blank=toStage(under.X+under.Width*.5,under.Y-7);
     RequireMcp(!editor.TryPickMotionElement(stage,overlap,editor.timeline),"timeline surfaces do not route to HTML picking");
     RequireMcp(editor.TryPickMotionElement(stage,bigOnly,editor.preview)&&Equals(fields(list.SelectedItem)["key"],"#under"),
      "non-overlapping point selects the larger element: "+mode);
     flushSelection();
     RequireMcp(editor.TryPickMotionElement(stage,overlap,editor.motionElementHandle)&&Equals(fields(list.SelectedItem)["key"],"#sample"),
      "smallest visible element wins even when the larger handle already owns the click: "+mode);
     flushSelection();
     RequireMcp(!editor.TryPickMotionElement(stage,overlap,editor.motionElementHandle),
      "existing selected element handle still receives drag click");
     RequireMcp(!editor.TryPickMotionElement(stage,blank,editor.preview)&&!editor.TryPickMotionElement(stage,new System.Windows.Point(-1,-1),editor.preview)&&
      Equals(fields(list.SelectedItem)["key"],"#sample"),"blank and off-viewport clicks pass through without changing selection");
     editor.position=.55;
     RequireMcp(!editor.TryPickMotionElement(stage,overlap,editor.preview),"stale frame cannot pick an element");
     editor.position=.35;
     if(marquee){
      var seed=toStage((under.Right+sample.Layer.Right)*.5,under.Top+under.Height*.05);
      RequireMcp(!editor.CanBeginMotionMarquee(stage,bigOnly,editor.preview)&&
       !editor.CanBeginMotionMarquee(stage,seed,editor.timeline)&&
       !editor.CanBeginMotionMarquee(stage,new System.Windows.Point(-1,-1),editor.preview),"element, timeline and off-canvas presses do not start a marquee");
      if(!main)RequireMcp(!editor.BeginMotionMarquee(stage,seed,editor.preview),"independent overlay empty space still passes through");
      else{
       var end=new System.Windows.Point(-10,stage.ActualHeight+10);
       RequireMcp(editor.BeginMotionMarquee(stage,seed,editor.preview),"main blank area starts marquee: "+mode);
       var gesture=editor.motionMarquee;
       var rect=editor.UpdateMotionMarquee(end);
       RequireMcp(!rect.IsEmpty&&rect.Left>=gesture.Preview.Left&&rect.Bottom<=gesture.Preview.Bottom&&
        gesture.Outline!=null&&!gesture.Outline.IsHitTestVisible&&editor.overlayGuides.Children.Contains(gesture.Outline)&&
        editor.motionSelectedKeys.SetEquals(new[]{"#sample"}),"live rectangle is clipped to preview and does not yet change selection");
       editor.CancelMotionMarquee();
       RequireMcp(!editor.overlayGuides.Children.Contains(gesture.Outline)&&editor.motionSelectedKeys.SetEquals(new[]{"#sample"}),
        "cancel removes only the transient rectangle");
       RequireMcp(editor.BeginMotionMarquee(stage,seed,editor.preview),"start a blank click");
       editor.FinishMotionMarquee(seed,true);
       RequireMcp(editor.motionSelectedKeys.SetEquals(new[]{"#sample"}),"Shift click on blank preserves prior selection");
       RequireMcp(editor.BeginMotionMarquee(stage,seed,editor.preview),"start real marquee again");
       editor.FinishMotionMarquee(end,false);
       flushSelection();
       RequireMcp(editor.motionSelectedKeys.SetEquals(new[]{"#sample","#under"})&&editor.motionGuides.Count==2,
        "release selects both intersecting elements and produces two guides: "+mode);
       RequireMcp(editor.BeginMotionMarquee(stage,seed,editor.preview),"start stale gesture");
       editor.position=.55;editor.FinishMotionMarquee(end,false);editor.position=.35;
       RequireMcp(editor.motionMarquee==null&&editor.motionSelectedKeys.Count==2,"changing frame cancels stale marquee without changing selection");
       if(mode=="projected"){
        var a=toStage(under.Left,under.Top);var b=toStage(under.Right,under.Top);
        var c=toStage(under.Right,under.Bottom);var d=toStage(under.Left,under.Bottom);
        var poly=new[]{a,b,c,d};
        var bb=new System.Windows.Rect(new System.Windows.Point(poly.Min(p=>p.X),poly.Min(p=>p.Y)),
         new System.Windows.Point(poly.Max(p=>p.X),poly.Max(p=>p.Y)));
        var corner=new System.Windows.Media.RectangleGeometry(new System.Windows.Rect(bb.Left+.2,bb.Top+.2,1,1));
        RequireMcp(!MotionMarqueeIntersects(gesture,under,corner),"perspective corner inside bounding box but outside polygon is not selected");
       }
       RequireMcp(editor.BeginMotionMarquee(stage,seed,editor.preview),"start plain blank click");
       editor.FinishMotionMarquee(seed,false);flushSelection();
       RequireMcp(editor.motionSelectedKeys.Count==0&&editor.motionGuides.Count==0&&doc.Serialize()==original&&
        editor.undo.Count==history,"plain blank click clears selection without changing scene or undo");
       RequireMcp(editor.TryPickMotionElement(stage,overlap,editor.preview),"single-click picking still works after marquee");
      }
     }
     if(multi){
      RequireMcp(editor.TryPickMotionElement(stage,bigOnly,editor.preview,true)&&
       editor.motionSelectedKeys.SetEquals(new[]{"#sample","#under"}),"Shift adds without replacing the smaller selection");
      flushSelection();
      RequireMcp(editor.motionGuides.Count==2&&editor.motionHandles.Count==2,"each selection has its own outline");
      RequireMcp(editor.TryPickMotionElement(stage,overlap,editor.motionHandles["#sample"],true)&&
       editor.motionSelectedKeys.SetEquals(new[]{"#under"}),"Shift removes just the element under pointer");
      flushSelection();
      RequireMcp(editor.TryPickMotionElement(stage,overlap,editor.motionHandles["#under"],true)&&
       editor.motionSelectedKeys.SetEquals(new[]{"#sample","#under"}),"Shift re-adds smaller element through larger handle");
      flushSelection();
      RequireMcp(!editor.TryPickMotionElement(stage,overlap,editor.motionHandles["#under"])&&editor.motionSelectedKeys.Count==2,
       "plain drag from a selected handle will move the group rather than collapse it");
     }
    }else list.SelectedIndex=0;
    flushSelection();
    settlePreview();
    var box=editor.motionElementGuide;
    RequireMcp(box!=null&&!box.IsHitTestVisible&&editor.overlayGuides.Children.Contains(box),"selection draws a non-interactive guide "+
     editor.displayedPreviewVersion+"/"+editor.renderVersion+"; selected="+list.SelectedIndex+
     "; stage="+stage.ActualWidth+"x"+stage.ActualHeight+"; current="+editor.CurrentMotionInspection(editor.motionInspection)+
     "; box="+(box!=null)+"; children="+editor.overlayGuides.Children.Count+"; measured="+
     McpPipe.Json().Serialize(((KeyValuePair<Dictionary<string,object>,string>)list.SelectedItem).Key));
    var pixels=editor.PreviewSize(doc);
    double scale=Math.Min(stage.ActualWidth/pixels.Width,stage.ActualHeight/pixels.Height);
    var polygon=box as System.Windows.Shapes.Polygon;
    RequireMcp((polygon!=null)==(mode=="projected"),"polygon only used for perspective: "+mode);
    double l=polygon==null?System.Windows.Controls.Canvas.GetLeft(box):polygon.Points.Min(p=>p.X);
    double top=polygon==null?System.Windows.Controls.Canvas.GetTop(box):polygon.Points.Min(p=>p.Y);
    double spanX=polygon==null?box.Width:polygon.Points.Max(p=>p.X)-l;
    double spanY=polygon==null?box.Height:polygon.Points.Max(p=>p.Y)-top;
    double rasterX=(l-(stage.ActualWidth-pixels.Width*scale)/2)/scale;
    double rasterY=(top-(stage.ActualHeight-pixels.Height*scale)/2)/scale;
    var bounds=System.Drawing.Rectangle.Empty;
    {
     var image=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
      System.Windows.Media.PixelFormats.Bgra32,null,0);
     int stride=pixels.Width*4;
     var data=new byte[stride*pixels.Height];image.CopyPixels(data,stride,0);
     int minX=pixels.Width,minY=pixels.Height,maxX=-1,maxY=-1;
     for(int y=0;y<pixels.Height;y++)for(int x=0;x<pixels.Width;x++){
      int at=y*stride+x*4;
      if(data[at+2]<135||data[at+1]>=65||data[at]>=65)continue;
      minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);
     }
     RequireMcp(maxX>=0,"editor preview contains red fixture: "+mode);
     bounds=System.Drawing.Rectangle.FromLTRB(minX,minY,maxX+1,maxY+1);
     double tolerance=polygon==null?2:4;
     RequireMcp(Math.Abs(rasterX-bounds.X)<tolerance&&Math.Abs(rasterY-bounds.Y)<tolerance&&
      Math.Abs(rasterX+spanX/scale-bounds.Right)<tolerance&&Math.Abs(rasterY+spanY/scale-bounds.Bottom)<tolerance,
      "WPF guide matches painted bounds for "+mode+": "+rasterX+"/"+rasterY+"/"+spanX/scale+"/"+spanY/scale+
       " vs "+bounds);
     if(polygon!=null){
      double margin=2.5*scale;
      var path=new System.Windows.Media.StreamGeometry();
      using(var ctx=path.Open()){
       ctx.BeginFigure(polygon.Points[0],true,true);
       ctx.PolyLineTo(polygon.Points.Skip(1).ToArray(),true,false);
      }
      int painted=0,outside=0;
      for(int y=minY;y<=maxY;y++)for(int x=minX;x<=maxX;x++){
       int at=y*stride+x*4;
       if(data[at+2]<135||data[at+1]>=65||data[at]>=65)continue;
       painted++;
       var q=new System.Windows.Point((stage.ActualWidth-pixels.Width*scale)/2+(x+.5)*scale,
        (stage.ActualHeight-pixels.Height*scale)/2+(y+.5)*scale);
       if(!path.FillContains(q)&&!path.StrokeContains(new System.Windows.Media.Pen(System.Windows.Media.Brushes.Black,2*margin),q))outside++;
      }
      RequireMcp(outside==0&&painted>100,"painted perspective pixels land inside the guide, not just its bounding box");
     }
    }
    RequireMcp(editor.motionElementHandle!=null&&editor.motionElementHandle.IsHitTestVisible&&
     ((editor.motionElementHandle is System.Windows.Shapes.Polygon)==(polygon!=null)),"drag hit area matches the guide shape");
    if(multi){
     var sample=editor.motionInspection;
     var guides=editor.motionGuides.ToDictionary(p=>p.Key,p=>p.Value);
     Func<System.Windows.FrameworkElement,System.Windows.Point> anchor=g=>{
      var shape=g as System.Windows.Shapes.Polygon;
      return shape==null?new System.Windows.Point(System.Windows.Controls.Canvas.GetLeft(g),System.Windows.Controls.Canvas.GetTop(g)):shape.Points[0];
     };
     var before=guides.ToDictionary(p=>p.Key,p=>anchor(p.Value));
     var start=new System.Windows.Point(l+spanX/2,top+spanY/2);
     RequireMcp(editor.BeginMotionElementDrag(sample,"#under",start,scale),"non-primary handle can drag entire selection");
     var gesture=editor.motionElementDrag;
     var dragOrigin=MotionDragCanvasPoint(gesture,start);
     var pageCenter=new System.Windows.Point(sample.Layer.Left+sample.Layer.Width/2d,sample.Layer.Top+sample.Layer.Height/2d);
     var centerOffset=pageCenter-gesture.SelectionCenter;
     var nearCenter=MotionDragStagePoint(gesture,dragOrigin+centerOffset+new System.Windows.Vector(1/scale,1/scale));
     editor.MoveMotionElementDrag(nearCenter);
     RequireMcp(gesture.VerticalSnap!=null&&gesture.HorizontalSnap!=null&&
      !gesture.VerticalSnap.IsHitTestVisible&&!gesture.HorizontalSnap.IsHitTestVisible,"both page center guides visible without intercepting input");
     var away=MotionDragStagePoint(gesture,dragOrigin+centerOffset+new System.Windows.Vector(20/scale,20/scale));
     editor.MoveMotionElementDrag(away);
     RequireMcp(gesture.VerticalSnap==null&&gesture.HorizontalSnap==null,"leaving snap range removes both guides");
     RequireMcp(guides.All(p=>(anchor(p.Value)-before[p.Key]).Length>2)&&doc.Serialize()==original,"both outlines move before commit");
     editor.MoveMotionElementDrag(nearCenter);
     var cancelledLine=gesture.VerticalSnap;
     editor.CancelMotionElementDrag();
     RequireMcp(cancelledLine!=null&&!editor.overlayGuides.Children.Contains(cancelledLine)&&
      guides.All(p=>anchor(p.Value)==before[p.Key])&&editor.undo.Count==history,"cancel restores both without guides or history");
     RequireMcp(editor.BeginMotionElementDrag(sample,"#sample",start,scale),"restart group drag");
     editor.MoveMotionElementDrag(nearCenter);
     var committedLine=editor.motionElementDrag.VerticalSnap;
     var snapCrop=sample.Crop??new CanvasCrop();
     double snappedX=centerOffset.X*sample.CssViewport.Width*snapCrop.Width/sample.Layer.Width;
     double snappedY=centerOffset.Y*sample.CssViewport.Height*snapCrop.Height/sample.Layer.Height;
     var live=guides.ToDictionary(p=>p.Key,p=>anchor(p.Value));
     wait(editor.CommitMotionElementDrag());settlePreview();flushSelection();
     RequireMcp(committedLine!=null&&!editor.overlayGuides.Children.Contains(committedLine)&&editor.motionSelectedKeys.Count==2&&
      doc.MotionClips.Single().ElementEdits.Count==2&&editor.undo.Count==history+1,
      "both elements stay selected and save in one undo entry");
     var updates=clip.ElementEdits.Values.Select(x=>Map(Map(x)["movedBy"])).ToArray();
     RequireMcp(updates.All(m=>Math.Abs(McpNumber(m,"x")-snappedX)<.01&&Math.Abs(McpNumber(m,"y")-snappedY)<.01)&&
      editor.motionGuides.All(p=>(anchor(p.Value)-live[p.Key]).Length<1.5),
      "both persisted CSS offsets match the page center snap and final guides");
     editor.motionKeyboardClipId=clip.Id;
     Task hide;
     RequireMcp(editor.TryMotionElementShortcut(System.Windows.Input.Key.Delete,System.Windows.Input.ModifierKeys.None,stage,out hide),"batch hide key");
     wait(hide);settlePreview();flushSelection();
     RequireMcp(clip.ElementEdits.Values.All(x=>Equals(Map(x)["hidden"],true))&&list.Items.Count==3&&
      list.Items.Cast<object>().Count(item=>Equals(MotionElementFields(item)["hidden"],true))==2&&editor.undo.Count==history+2,
      "one delete hides both elements in a single undo step");
     Func<bool> blueOrRed=()=>{
      var bmp=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
       System.Windows.Media.PixelFormats.Bgra32,null,0);
      var frame=new byte[bmp.PixelWidth*bmp.PixelHeight*4];bmp.CopyPixels(frame,bmp.PixelWidth*4,0);
      for(int i=0;i<frame.Length;i+=4)if(frame[i+1]<65&&(frame[i+2]>=135&&frame[i]<65||frame[i]>=135&&frame[i+2]<65))return true;
      return false;
     };
     RequireMcp(!blueOrRed(),"actual preview hides both selected colors");
     editor.History(false);settlePreview();
     RequireMcp(blueOrRed()&&editor.Doc.MotionClips.Single().ElementEdits.Values.All(x=>!Map(x).ContainsKey("hidden")),"undo restores both elements");
     editor.History(false);settlePreview();
     RequireMcp(SameProjectJson(editor.Doc.Serialize(),original)&&editor.undo.Count==history,"one further undo restores both original positions");
     clip=editor.Doc.MotionClips.Single();
     if(main)editor.SelectPrimaryFromTimeline(0,System.Windows.Input.ModifierKeys.None,.35);
     else{editor.tab=MotionLayerTab;editor.selectedMotionLayerId=clip.Id;editor.position=.35;editor.BuildInspector();}
     settlePreview();list=editor.motionElements;
     wait(editor.InspectMotionElements(clip,list,editor.motionElementStatus,new[]{"#sample","#under"},"#sample"));
     RequireMcp(editor.motionSelectedKeys.Count==2,"both elements selected for group size");
     var groupPanel=editor.inspector.Children.OfType<System.Windows.Controls.StackPanel>()
      .Single(p=>p.Children.OfType<System.Windows.Controls.Button>().Any(b=>b.Name=="ApplyMotionElementText"));
     var groupSize=groupPanel.Children.OfType<System.Windows.Controls.TextBox>().Single(x=>x.Name=="MotionElementSize");
     var groupApply=groupPanel.Children.OfType<System.Windows.Controls.Button>().Single();
     var widths=list.Items.Cast<object>().Select(MotionElementFields).ToDictionary(el=>(string)el["key"],el=>McpNumber(el,"w"));
     RequireMcp(groupPanel.Visibility==System.Windows.Visibility.Visible&&groupSize.Text=="100","group size visible with common default");
     Action resize=()=>groupApply.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
     groupSize.Text="24";resize();
     RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),original),"invalid group scale is atomic");
     groupSize.Text="120";resize();
     if(!groupApply.IsEnabled){
      var pending=new System.Windows.Threading.DispatcherFrame();
      System.Windows.DependencyPropertyChangedEventHandler completed=(s,e)=>{if(groupApply.IsEnabled)pending.Continue=false;};
      groupApply.IsEnabledChanged+=completed;System.Windows.Threading.Dispatcher.PushFrame(pending);groupApply.IsEnabledChanged-=completed;
     }
     settlePreview();
     RequireMcp(editor.undo.Count==history+1&&editor.motionSelectedKeys.Count==2&&
      list.Items.Cast<object>().Where(item=>MotionElementKey(item)!="background").Select(MotionElementFields)
       .All(el=>Math.Abs(McpNumber(el,"w")/widths[(string)el["key"]]-1.2)<.01),
      "one group change scales both browser bounds and retains selection");
     string groupFile=Path.Combine(work,mode+"-group-size.dogscwin");
     editor.Doc.Save(groupFile);
     var savedGroup=EditDocument.ReadProject(groupFile).MotionClips.Single().ElementEdits;
     RequireMcp(savedGroup.Count==2&&savedGroup.Values.All(e=>McpNumber(Map(e),"scale")==1.2),"both scales survive save and reopen");
     wait(editor.ApplyMotionElementEdit(editor.motionInspection,new[]{"#sample","#under"},"#sample",new System.Windows.Vector(),true));
     settlePreview();
     RequireMcp(!blueOrRed(),"both hidden after group style edit");
     list.SelectedItem=list.Items.Cast<object>().Single(item=>MotionElementKey(item)=="#sample");
     Action<string> restore=name=>{
      var restoreButton=editor.inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Name==name);
      RequireMcp(restoreButton.IsEnabled,"restore action enabled: "+name);
      restoreButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
      var pending=new System.Windows.Threading.DispatcherFrame();
      var pollRestore=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
      var restoreDeadline=Stopwatch.StartNew();
      pollRestore.Tick+=(s,e)=>{if(list.ItemsSource!=null||restoreDeadline.Elapsed.TotalSeconds>=20)pending.Continue=false;};
      if(list.ItemsSource==null){pollRestore.Start();System.Windows.Threading.Dispatcher.PushFrame(pending);pollRestore.Stop();}
      RequireMcp(list.ItemsSource!=null,"restored DOM measurement published");
      settlePreview();
     };
     restore("ShowMotionElements");
     RequireMcp(blueOrRed()&&McpNumber(Map(clip.ElementEdits["#sample"]),"scale")==1.2&&
      Equals(Map(clip.ElementEdits["#under"])["hidden"],true)&&editor.undo.Count==history+3,"show restores pixels and preserves other overrides");
     restore("ResetMotionElements");
     RequireMcp(!clip.ElementEdits.ContainsKey("#sample")&&clip.ElementEdits.ContainsKey("#under")&&editor.undo.Count==history+4,
      "reset selected only clears the selected element");
     restore("ResetAllMotionElements");
     RequireMcp(clip.ElementEdits.Count==0&&editor.undo.Count==history+5&&list.Items.Count==3&&
      list.Items.Cast<object>().All(item=>!Equals(MotionElementFields(item)["hidden"],true)),"reset all restores both visible elements");
     string resetFile=Path.Combine(work,mode+"-reset.dogscwin");
     editor.Doc.Save(resetFile);
     RequireMcp(EditDocument.ReadProject(resetFile).MotionClips.Single().ElementEdits.Count==0,"reset all survives save and reopen");
     editor.History(false);settlePreview();
     RequireMcp(editor.Doc.MotionClips.Single().ElementEdits.Count==1&&
      Equals(Map(editor.Doc.MotionClips.Single().ElementEdits["#under"])["hidden"],true),"one undo restores pre-reset overrides");
     editor.History(false);editor.History(false);editor.History(false);settlePreview();
     editor.History(false);settlePreview();
     RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),original),"one undo restores both original sizes");
     evidence.Add(mode+": group snap and 120% sizing; hidden rows, show preserves scale, reset selected/all, undo and reopen pass");
    }else if(keys){
     var keyType=System.Windows.Input.Key.Delete;
     var none=System.Windows.Input.ModifierKeys.None;
     var shift=System.Windows.Input.ModifierKeys.Shift;
     Task action;
     RequireMcp(!editor.TryMotionElementShortcut(keyType,none,stage,out action),"element keyboard focus is explicit");
     editor.motionKeyboardClipId=clip.Id;
     RequireMcp(!editor.TryMotionElementShortcut(keyType,none,list,out action)&&
      !editor.TryMotionElementShortcut(keyType,none,new System.Windows.Controls.TextBox(),out action)&&
      !editor.TryMotionElementShortcut(keyType,none,editor.timeline,out action)&&
      !editor.TryMotionElementShortcut(System.Windows.Input.Key.Left,System.Windows.Input.ModifierKeys.Control,stage,out action),
      "controls, timeline and unrelated modifiers do not route to the HTML element");
     RequireMcp(editor.TryMotionElementShortcut(System.Windows.Input.Key.Escape,none,stage,out action)&&
      list.SelectedIndex==-1&&doc.Serialize()==original&&editor.undo.Count==history,"Escape clears selection without mutation");
     list.SelectedIndex=0;
     RequireMcp(editor.TryMotionElementShortcut(System.Windows.Input.Key.Right,none,stage,out action),"right routes to element");
     wait(action);settlePreview();
     var first=Map(Map(clip.ElementEdits["#sample"])["movedBy"]);
     RequireMcp(McpNumber(first,"x")==1&&McpNumber(first,"y")==0,"right moves by one CSS pixel");
     RequireMcp(editor.TryMotionElementShortcut(System.Windows.Input.Key.Down,shift,stage,out action),"shift-down routes");
     wait(action);settlePreview();
     var next=Map(Map(clip.ElementEdits["#sample"])["movedBy"]);
     RequireMcp(McpNumber(next,"x")==1&&McpNumber(next,"y")==10&&editor.undo.Count==history+2&&editor.position==.35,
      "shift-down moves ten CSS pixels without moving timeline playhead");
     string moved=doc.Serialize();
     RequireMcp(editor.TryMotionElementShortcut(keyType,none,stage,out action),"Delete routes to element");
     Task repeat;
     RequireMcp(editor.TryMotionElementShortcut(keyType,none,stage,out repeat),"pending delete repeat is consumed");
     wait(action);settlePreview();
     RequireMcp(Equals(Map(clip.ElementEdits["#sample"])["hidden"],true)&&list.Items.Count==2&&
      Equals(MotionElementFields(list.Items[0])["hidden"],true)&&
      doc.Cuts.Count==1&&doc.MotionClips.Count==1&&editor.undo.Count==history+3,"Delete hides only the element");
     RequireMcp(editor.TryMotionElementShortcut(keyType,none,stage,out action)&&editor.undo.Count==history+3,
      "repeat with empty selection does not delete the clip");
     Func<bool> redVisible=()=>{
      var bmp=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
       System.Windows.Media.PixelFormats.Bgra32,null,0);
      var data=new byte[bmp.PixelWidth*bmp.PixelHeight*4];bmp.CopyPixels(data,bmp.PixelWidth*4,0);
      for(int i=0;i<data.Length;i+=4)if(data[i+2]>=135&&data[i+1]<65&&data[i]<65)return true;
      return false;
     };
     RequireMcp(!redVisible(),"renderer no longer contains the hidden element");
     editor.History(false);settlePreview();
     RequireMcp(SameProjectJson(editor.Doc.Serialize(),moved)&&redVisible(),"one undo restores the element in actual preview");
     RequireMcp(!editor.TryMotionElementShortcut(keyType,none,editor.timeline,out action)&&EditorShortcut(keyType,none)=="delete",
      "timeline still owns the global Delete shortcut");
     evidence.Add(mode+": 1x10 CSS nudge; hidden and restored in preview; no timeline mutation");
    }else if(drag){
     RequireMcp(editor.motionElementHandle.IsHitTestVisible,"drag surface can receive pointer input");
     var sample=editor.motionInspection;
     var start=polygon==null?new System.Windows.Point(l+spanX/2,top+spanY/2):
      new System.Windows.Point(polygon.Points.Average(p=>p.X),polygon.Points.Average(p=>p.Y));
     Func<System.Windows.FrameworkElement,System.Windows.Rect> guideRect=g=>{
      var shape=g as System.Windows.Shapes.Polygon;
      if(shape==null)return new System.Windows.Rect(System.Windows.Controls.Canvas.GetLeft(g),
       System.Windows.Controls.Canvas.GetTop(g),g.Width,g.Height);
      return new System.Windows.Rect(new System.Windows.Point(shape.Points.Min(p=>p.X),shape.Points.Min(p=>p.Y)),
       new System.Windows.Point(shape.Points.Max(p=>p.X),shape.Points.Max(p=>p.Y)));
     };
     var originalGuide=guideRect(box);
     RequireMcp(editor.BeginMotionElementDrag(sample,"#sample",start,scale),"start selected element drag");
     editor.MoveMotionElementDrag(new System.Windows.Point(start.X+15,start.Y+8));
     RequireMcp((guideRect(box).Location-originalGuide.Location).Length>5&&doc.Serialize()==original,
      "drag previews outline without mutating document");
     editor.CancelMotionElementDrag();
     wait(editor.CommitMotionElementDrag());
     RequireMcp(doc.Serialize()==original&&editor.undo.Count==history&&editor.ParityRevision==revision&&
      guideRect(box)==originalGuide,"cancel discards displacement and history");
     RequireMcp(editor.BeginMotionElementDrag(sample,"#sample",start,scale),"start drag again");
     editor.MoveMotionElementDrag(new System.Windows.Point(start.X+8,start.Y+3));
     var end=new System.Windows.Point(start.X+18,start.Y+10);
     editor.MoveMotionElementDrag(end);
     var live=guideRect(box);
     var previewLeft=(stage.ActualWidth-pixels.Width*scale)/2;var previewTop=(stage.ActualHeight-pixels.Height*scale)/2;
     var origin=new System.Drawing.PointF((float)((start.X-previewLeft)/scale),(float)((start.Y-previewTop)/scale));
     var target=new System.Drawing.PointF((float)((end.X-previewLeft)/scale),(float)((end.Y-previewTop)/scale));
     if(sample.Projection!=null){
      origin=sample.Projection.Unproject(origin.X,origin.Y);target=sample.Projection.Unproject(target.X,target.Y);
     }
     var crop=sample.Crop??new CanvasCrop();
     double expectedX=(target.X-origin.X)*sample.CssViewport.Width*crop.Width/sample.Layer.Width;
     double expectedY=(target.Y-origin.Y)*sample.CssViewport.Height*crop.Height/sample.Layer.Height;
     if(polygon!=null)RequireMcp(Math.Abs(live.Width-originalGuide.Width)>.02||Math.Abs(live.Height-originalGuide.Height)>.02,
      "perspective drag reprojects the guide rather than simply translating it");
     wait(editor.CommitMotionElementDrag());settlePreview();
     var patch=Map(doc.MotionClips[0].ElementEdits["#sample"]);
     var offset=Map(patch["movedBy"]);
     RequireMcp(editor.undo.Count==history+1&&Equals(patch["fill"],"#ff0000")&&!patch.ContainsKey("dx")&&
      Math.Abs(McpNumber(offset,"x")-(24+expectedX))<.01&&
      Math.Abs(McpNumber(offset,"y")-(9+expectedY))<.01&&
      McpNumber(Map(doc.MotionClips[1].ElementEdits["#sample"]),"dx")==24,
      "commit keeps style, converts delta to CSS once, and leaves the same-source twin unchanged");
     var movedBox=editor.motionElementGuide;
     RequireMcp(movedBox!=null,"committed element is reselected: "+mode);
     var committed=guideRect(movedBox);
     RequireMcp((committed.Location-live.Location).Length<1.4&&Math.Abs(committed.Width-live.Width)<1.4&&
      Math.Abs(committed.Height-live.Height)<1.4,"reselected guide matches the last dragged outline: "+mode);
     var bmp=new System.Windows.Media.Imaging.FormatConvertedBitmap((System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,
      System.Windows.Media.PixelFormats.Bgra32,null,0);
     var frame=new byte[pixels.Width*pixels.Height*4];bmp.CopyPixels(frame,pixels.Width*4,0);
     int minX=pixels.Width,minY=pixels.Height,maxX=-1,maxY=-1;
     for(int y=0;y<pixels.Height;y++)for(int x=0;x<pixels.Width;x++){
      int i=(y*pixels.Width+x)*4;
      if(frame[i+2]<135||frame[i+1]>=65||frame[i]>=65)continue;
      minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);
     }
     var after=System.Drawing.Rectangle.FromLTRB(minX,minY,maxX+1,maxY+1);
     double tolerance=polygon==null?2.5:4;
     RequireMcp(after!=bounds&&Math.Abs((committed.Left-previewLeft)/scale-after.Left)<tolerance&&
      Math.Abs((committed.Top-previewTop)/scale-after.Top)<tolerance&&Math.Abs((committed.Right-previewLeft)/scale-after.Right)<tolerance&&
      Math.Abs((committed.Bottom-previewTop)/scale-after.Bottom)<tolerance,"actual editor preview moved to the new guide: "+mode+" "+after);
     string edited=doc.Serialize();
     editor.History(false);settlePreview();
     RequireMcp(SameProjectJson(editor.Doc.Serialize(),original)&&editor.undo.Count==history,"one undo restores pre-drag document");
     editor.History(true);settlePreview();
     RequireMcp(SameProjectJson(editor.Doc.Serialize(),edited),"redo restores moved element");
     string saved=Path.Combine(work,"Dragged.dogscwin");
     editor.Doc.Save(saved);
     RequireMcp(SameProjectJson(EditDocument.ReadProject(saved).Serialize(),editor.Doc.Serialize()),"saved project preserves authored drag");
     evidence.Add(mode+" moved "+bounds+" -> "+after+"; cancel/undo/redo/reopen pass");
    }else{
    editor.position=.55;editor.ClearStaleMotionInspection();
    RequireMcp(list.Items.Count==0&&!editor.overlayGuides.Children.Contains(box),"moving playhead immediately clears selection");
    var read=editor.InspectMotionElements(clip,list,editor.motionElementStatus);
    editor.selectedCut=-1;editor.selectedMotionLayerId="other";editor.BuildInspector();wait(read);
    RequireMcp(editor.motionInspection==null&&list.Items.Count==0,"late result cannot populate another clip's inspector");
    RequireMcp(doc.Serialize()==original&&editor.ParityRevision==revision&&editor.undo.Count==history,
     "WPF selection does not change project, revision or undo");
    evidence.Add(mode+": "+bounds+(marquee?(main?"; marquee selects on release, cancel and clip pass":"; overlay blank passes through"):pick?"; overlap prioritizes smallest, blank passes through":""));
    }
    editor.Doc=null;editor.closing=true;editor.Window.Close();editor=null;
    }
    File.WriteAllText(report,(backgroundStyle?"PASS: HTML page background fill and image. ":imageStyle?"PASS: HTML element image replacement. ":quickText?"PASS: HTML canvas quick text. ":shapeStyle?"PASS: HTML element scale, fill and stroke. ":textStyle?"PASS: HTML text and color inspector. ":"PASS: WPF selection outline matches actual preview pixels; stale selection is discarded. ")+String.Join("; ",evidence)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{
    if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}
    SynchronizationContext.SetSynchronizationContext(oldContext);
   }
  }

  internal static void RunMacMcpHtmlElementsTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-mcp-html-elements-results.txt");
   string work=Path.Combine(bin,"mac-mcp-html-elements-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   try{
    string package=Path.Combine(work,"Elements.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"elements.html"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,@"<!doctype html><style>html,body{margin:0;background:#000}i{position:absolute;left:20%;top:20%;width:20%;height:30%;background:red}</style><i></i><script>
window.dogsc={seek(t){document.querySelector('i').style.transform='translateX('+(t*300)+'px)';}};</script>");
    string cutId=Guid.NewGuid().ToString();
    var segment=new {id=cutId,sourceStart=.05,sourceDuration=.3,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,usesFrameStyle=false,motionPath="elements.html",sourceAspectRatio=1.25},
     sceneStyle=new {canvas=new {crop=new {x=0,y=0,width=.5,height=1d}}}};
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=new[]{segment}}}}));
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";string saved=Path.Combine(work,"Elements.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    editor=new Studio(Path.Combine(work,"elements-memo.json"));editor.Doc=doc;
    string revision=editor.ParityRevision, original=doc.Serialize();int undoCount=editor.undo.Count;
    Func<string,object,Dictionary<string,object>> call=(name,args)=>{
     var task=editor.HandleMcp(McpPipe.Json().Serialize(new {name,arguments=args}));
     if(!task.IsCompleted){
      var loop=new System.Windows.Threading.DispatcherFrame();
      task.ContinueWith(_=>{loop.Continue=false;},TaskScheduler.Default);
      System.Windows.Threading.Dispatcher.PushFrame(loop);
     }
     return McpPipe.Json().Deserialize<Dictionary<string,object>>(task.GetAwaiter().GetResult());
    };
    var result=call("html_elements",new {id=cutId,time=.15});
    RequireMcp(!result.ContainsKey("error"),"MCP html_elements: "+McpPipe.Json().Serialize(result));
    var element=Items(result,"elements").Cast<object>().Select(Map).Single(e=>Equals(e["key"],"path:0"));
    double w=McpNumber(result,"width"),h=McpNumber(result,"height"),x=McpNumber(element,"x"),size=McpNumber(element,"w");
    RequireMcp(Math.Abs(w/h-.625)<.008&&Equals(result["motionId"],doc.MotionClips.Single().Id)&&Math.Abs(x-(w*.2+45))<2,
     "cropped CSS viewport and requested source-time key");
    var defaults=call("html_elements",new {id=doc.MotionClips.Single().Id});
    RequireMcp(Math.Abs(McpNumber(defaults,"sourceTime")-.05)<.0001,"omitted time starts at media trim, not zero");
    RequireMcp(call("html_elements",new {id="unknown"}).ContainsKey("error"),"unknown clip rejected");
    var defaultFrames=Items(call("html_preview",new {id=cutId}),"paths").Cast<string>().ToArray();
    try{RequireMcp(defaultFrames.Length==3&&defaultFrames.All(File.Exists),"omitted preview times render the three Mac defaults");}
    finally{foreach(string sample in defaultFrames)File.Delete(sample);}
    var frames=call("html_preview",new {id=cutId,times=new[]{.15}});
    string path=(string)Items(frames,"paths")[0];string evidence;
    try{
     using(var png=new System.Drawing.Bitmap(path)){
      int y=png.Height/3;
      var red=Enumerable.Range(0,png.Width).Where(at=>{var p=png.GetPixel(at,y);return p.R>170&&p.G<65&&p.B<65;}).ToArray();
      RequireMcp(red.Length>0&&Math.Abs(x*png.Width/w-red.First())<2&&Math.Abs(size*png.Width/w-red.Length)<2,
       "rect returned by MCP matches pixels from html_preview");
      evidence="CSS "+w+"x"+h+"; left/width "+red.First()+"/"+red.Length+".";
     }
    }finally{File.Delete(path);}
    RequireMcp(Equals(result["revision"],revision)&&editor.ParityRevision==revision&&doc.Serialize()==original&&editor.undo.Count==undoCount,
     "inspection and preview do not change document, revision or undo");
    File.WriteAllText(report,"PASS: MCP reports stable HTML keys and clipped viewport geometry on the source clock without modifying the project. "+evidence+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}}
  }
  internal static void RunMotionElementMeasureTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"motion-element-measure-results.txt");
   string work=Path.Combine(bin,"motion-element-measure-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
   try{
    string html=@"<!doctype html><style>html,body{margin:0}body{background:#111}
#backdrop{position:fixed;inset:0;background:#000}
section{display:contents}i{position:absolute;width:20%;height:20%;top:25%}
#moving{left:10%;background:red}i:nth-child(2){left:65%;background:blue}
span[data-param]{position:absolute;left:30%;top:65%;font:72px Arial;color:white}
#off{display:none}</style><body><div id='backdrop'></div><section><i id='moving'></i><!-- comment --><i></i><div id='off'>not drawn</div></section>
<span data-param='caption' data-split='chars'>Label</span><script>window.dogsc={seek(t){document.getElementById('moving').style.transform='translateX('+(216*t)+'px)';}};</script></body>";
    var edits=new Dictionary<string,object>{{"#moving",new {dx=108,dy=0}},{"path:1.1",new {hidden=true}}};
    var facts=new List<string>();
    foreach(var sample in new[]{new {time=.25,w=320,h=180},new {time=.75,w=180,h=320}}){
     var measured=MotionBrowser.Measure(html,sample.time,sample.w,sample.h,null,edits);
     var elements=Items(measured,"elements").Cast<object>().Select(Map).ToDictionary(e=>(string)e["key"]);
     RequireMcp(elements.Count==4&&elements.ContainsKey("background")&&!elements.ContainsKey("#backdrop")&&!elements.ContainsKey("#off"),
      "one background and three selectable objects; split-text spans and layout wrappers excluded: "+String.Join("/",elements.Keys));
     var moving=elements["#moving"];
     RequireMcp(Equals(elements["param:caption"]["text"],"Label")&&Equals(elements["path:1.1"]["hidden"],true),
      "Mac key forms resolve to measured text and anonymous hidden shape");
     var bytes=MotionBrowser.Render(html,sample.time,sample.w,sample.h,null,edits);
     File.WriteAllBytes(Path.Combine(work,"frame-"+sample.w+".png"),bytes);
     using(var img=ProjectMotion.Decode(bytes)){
      int y=img.Height/3;
      var red=Enumerable.Range(0,img.Width).Where(x=>{var p=img.GetPixel(x,y);return p.R>180&&p.G<60&&p.B<60;}).ToArray();
      RequireMcp(red.Length>0&&Enumerable.Range(0,img.Width).All(x=>img.GetPixel(x,y).B<80),"PNG shows edited red object and hides the blue object");
      double cssWidth=McpNumber(measured,"width"),px=McpNumber(moving,"x")*img.Width/cssWidth,ww=McpNumber(moving,"w")*img.Width/cssWidth;
      double expected=img.Width*.1+(216*sample.time+108)*img.Width/cssWidth;
      facts.Add(sample.w+"x"+sample.h+": measured "+px+"/"+ww+"; rendered "+red.First()+"/"+red.Length);
      RequireMcp(Math.Abs(px-red.First())<2&&Math.Abs(ww-red.Length)<2&&Math.Abs(px-expected)<2,
       "edited CSS box maps to actual PNG at requested time: "+facts.Last());
     }
    }
    File.WriteAllText(report,"PASS: current-frame element keys and bounds match actual PNGs at both viewport orientations.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMotionBackgroundImageTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-motion-background-image-results.txt");
   string work=Path.Combine(bin,"mac-motion-background-image-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"BackgroundImage.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"motion.html"),manifest=Path.Combine(package,"project.json");
    string image=Path.Combine(package,"replacement.png");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    string authored;
    using(var bitmap=new System.Drawing.Bitmap(16,16))using(var g=System.Drawing.Graphics.FromImage(bitmap))using(var stream=new MemoryStream()){
     g.Clear(System.Drawing.Color.Blue);bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
     authored="data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());
     g.Clear(System.Drawing.Color.Lime);bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#000}div,img{position:absolute;top:20%;width:32%;height:60%}"+
     "div{left:5%;background-size:cover;background-image:url('"+authored+"')}img{left:55%}</style>"+
     "<div id='texture'></div><img id='photo' src='"+authored+"'>");
    var edits=new Dictionary<string,object>{{"#texture",new {image="replacement.png"}},{"#photo",new {image="replacement.png"}}};
    var segments=Enumerable.Range(0,2).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,usesFrameStyle=false,motionPath="motion.html",sourceAspectRatio=16d/9,elementEdits=i==0?edits:null}}).ToArray();
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments}}}));
    byte[] original=File.ReadAllBytes(manifest),originalHtml=File.ReadAllBytes(html),originalImage=File.ReadAllBytes(image);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    string saved=Path.Combine(work,"BackgroundImage.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var facts=new List<string>();
    Action<System.Drawing.Bitmap,int,string> check=(img,i,stage)=>{
     Func<int,string> color=x=>{var p=img.GetPixel(x,90);return p.G>160&&p.B<60?"green":p.B>160&&p.G<60?"blue":"other("+p.R+","+p.G+","+p.B+")";};
     var observed=color(70)+"/"+color(225);facts.Add(stage+" "+i+": "+observed);
     RequireMcp(observed==(i==0?"green/green":"blue/blue"),"background and IMG replacement are scoped to the edited clip: "+facts.Last());
    };
    using(var motion=new MotionEvaluator(doc))
    using(var bitmap=new System.Drawing.Bitmap(320,180))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     foreach(int i in new[]{0,1,0}){
      StudioRenderer.Draw(g,null,doc,motion,.1+i*.23,320,180,null,bitmap);check(bitmap,i,"preview");
     }
    }
    string output=Path.Combine(work,"background-image.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    for(int i=0;i<2;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.1+i*.23,320)))
    using(var img=new System.Drawing.Bitmap(bytes))check(img,i,"MP4");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&originalHtml.SequenceEqual(File.ReadAllBytes(html))&&
     originalImage.SequenceEqual(File.ReadAllBytes(image)),"original Mac assets unchanged");
    File.WriteAllText(report,"PASS: Mac project-owned image replaces CSS background and IMG after reopening without leaking to unedited copies.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMotionPaintTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-motion-paint-results.txt");
   string work=Path.Combine(bin,"mac-motion-paint-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Paint.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"paint.html"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#000}div,svg{position:absolute;box-sizing:border-box;top:120px;width:384px;height:360px}"+
     "#box{left:120px;background:red}#ring{left:660px;border:36px solid blue}svg{left:1200px;fill:blue}span{position:absolute;left:120px;top:600px;font:180px Arial;color:white}</style>"+
     "<div id='box'></div><div id='ring'></div><svg id='shape' viewBox='0 0 64 60'><rect x='8' y='8' width='48' height='44'/></svg><span id='label'>H</span>");
    var edits=new Dictionary<string,object>{{"#box",new {fill="#00ff00",strokeWidth=36,strokeColor="#ffff00",radius=132}},
     {"#ring",new {fill="#ff0000"}},{"#shape",new {fill="#00ff00",strokeWidth=6,strokeColor="#ffff00"}},{"#label",new {color="#ff00ff"}}};
    var segments=Enumerable.Range(0,2).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,usesFrameStyle=false,motionPath="paint.html",sourceAspectRatio=16d/9,elementEdits=i==0?edits:null}}).ToArray();
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments}}}));
    byte[] original=File.ReadAllBytes(manifest),originalHtml=File.ReadAllBytes(html);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    string saved=Path.Combine(work,"Paint.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var facts=new List<string>();
    Action<System.Drawing.Bitmap,int,string> check=(img,i,stage)=>{
     Func<int,int,int> rgb=(x,y)=>{var p=img.GetPixel(x,y);return (p.R>145?4:0)|(p.G>145?2:0)|(p.B>145?1:0);};
     int glyph=0;for(int y=100;y<149;y++)for(int x=20;x<60;x++)glyph|=rgb(x,y);
     int[] values={rgb(22,22),rgb(52,23),rgb(52,50),rgb(113,50),rgb(142,50),rgb(207,50),rgb(232,50),glyph};
     facts.Add(stage+" "+i+": "+String.Join("/",values));
     RequireMcp(values.SequenceEqual(i==0?new[]{0,6,2,4,0,6,2,5}:new[]{4,4,4,1,0,0,1,7}),
      "authored vs Mac edited box corner/outline/fill, border-only ring, SVG stroke/fill and text: "+facts.Last());
    };
    using(var motion=new MotionEvaluator(doc))
    using(var bitmap=new System.Drawing.Bitmap(320,180))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     foreach(int i in new[]{0,1,0}){
      StudioRenderer.Draw(g,null,doc,motion,.1+i*.23,320,180,null,bitmap);
      bitmap.Save(Path.Combine(work,"preview-"+i+".png"),System.Drawing.Imaging.ImageFormat.Png);check(bitmap,i,"preview");
     }
    }
    string output=Path.Combine(work,"paint.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    for(int i=0;i<2;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.1+i*.23,320)))
    using(var img=new System.Drawing.Bitmap(bytes))check(img,i,"MP4");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&originalHtml.SequenceEqual(File.ReadAllBytes(html)),"original Mac package unchanged");
    File.WriteAllText(report,"PASS: Mac element paint edits render in preview and exported MP4, and authored colors return on a shared-source unedited clip.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMotionElementPathTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-motion-element-path-results.txt");
   string work=Path.Combine(bin,"mac-motion-element-path-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"ElementPath.dogscproject");Directory.CreateDirectory(package);
    string media=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"elements.html"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(media),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#000}i{position:absolute;top:20%;width:20%;height:60%}</style><body>"+
     "<div> <!-- ignored sibling --> <i style='left:0;background:#f00'></i> <!-- not an element --> <i style='left:25%;background:#00f'></i></div>"+
     "<i id='stable' style='left:50%;background:#0f0'></i><i data-param='fourth' style='left:75%;background:#ff0'></i></body>");
    var edits=new Dictionary<string,object>{
     {"path:0.1",new {hidden=true}},{"path:0.99",new {hidden=true}},{"path:0.-1",new {hidden=true}},
     {"path:1",new {hidden=true}},{"param:fourth",new {hidden=true}}};
    var segments=Enumerable.Range(0,2).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,usesFrameStyle=false,sourceAspectRatio=16d/9,motionPath="elements.html",elementEdits=i==0?edits:null}}).ToArray();
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments}}}));
    byte[] original=File.ReadAllBytes(manifest),originalHtml=File.ReadAllBytes(html);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    string saved=Path.Combine(work,"ElementPath.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.MotionClips[0].ElementEdits.ContainsKey("path:0.1"),"imported structural key survives save and reopen");
    var facts=new List<int>();
    using(var motion=new MotionEvaluator(doc))
    using(var bitmap=new System.Drawing.Bitmap(320,180))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     foreach(int i in new[]{0,1,0}){
      StudioRenderer.Draw(g,null,doc,motion,.1+i*.23,320,180,null,bitmap);
      int visible=0;
      for(int j=0;j<4;j++){var p=bitmap.GetPixel(32+j*80,90);if(Math.Max(p.R,Math.Max(p.G,p.B))>160)visible|=1<<j;}
      facts.Add(visible);
     }
    }
    RequireMcp(facts.SequenceEqual(new[]{5,15,5}),"PNG visibility mask must affect the anonymous target and param, not neighboring named or anonymous elements: "+String.Join("/",facts));
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&originalHtml.SequenceEqual(File.ReadAllBytes(html)),"original Mac files unchanged");
    File.WriteAllText(report,"PASS: Mac structural keys resolve only the intended unnamed element after reopening; invalid paths and named siblings are unaffected. "+String.Join("/",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMotionTransformTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-motion-transform-results.txt");
   string work=Path.Combine(bin,"mac-motion-transform-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"MotionTransform.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"transform.html"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#000}b{position:absolute;left:40%;top:40%;width:20%;height:10%;background:red;transform:translateX(108px)}</style><b id='shape' style='opacity:.8!important'></b>");
    var segments=Enumerable.Range(0,3).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,usesFrameStyle=false,motionPath="transform.html",sourceAspectRatio=16d/9,
      elementEdits=i==1?null:new Dictionary<string,object>{{"#shape",new {scale=1.5,rotation=90,opacity=i==0?.4:0}}}}}).ToArray();
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments}}}));
    byte[] original=File.ReadAllBytes(manifest), originalHtml=File.ReadAllBytes(html);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";string saved=Path.Combine(work,"Transform.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var facts=new List<string>();
    Action<System.Drawing.Bitmap,int,string> check=(img,i,stage)=>{
     int minX=img.Width,minY=img.Height,maxX=-1,maxY=-1,peak=0;
     for(int y=0;y<img.Height;y++)for(int x=0;x<img.Width;x++){
      var p=img.GetPixel(x,y);if(p.R<50||p.G>35||p.B>35)continue;
      minX=Math.Min(minX,x);minY=Math.Min(minY,y);maxX=Math.Max(maxX,x);maxY=Math.Max(maxY,y);peak=Math.Max(peak,p.R);
     }
     int w=maxX-minX+1,h=maxY-minY+1;double cx=(minX+maxX)/2d,cy=(minY+maxY)/2d;
     facts.Add(stage+" "+i+": "+w+"x"+h+" center "+cx+"/"+cy+" red "+peak);
     RequireMcp(i==0?Math.Abs(w-27)<=4&&Math.Abs(h-96)<=5&&Math.Abs(cx-160)<4&&Math.Abs(cy-108)<4&&peak>=90&&peak<=120:
      i==1?Math.Abs(w-64)<=4&&Math.Abs(h-18)<=4&&Math.Abs(cx-178)<4&&Math.Abs(cy-81)<4&&peak>=190&&peak<=215:peak==0,
      "Mac element edit composes with authored transform and opacity: "+facts.Last());
    };
    using(var motion=new MotionEvaluator(doc))
    using(var bitmap=new System.Drawing.Bitmap(320,180))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     foreach(int i in new[]{0,1,2,0}){
      StudioRenderer.Draw(g,null,doc,motion,.1+i*.23,320,180,null,bitmap);
      bitmap.Save(Path.Combine(work,"preview-"+i+".png"),System.Drawing.Imaging.ImageFormat.Png);check(bitmap,i,"preview");
     }
    }
    string output=Path.Combine(work,"motion-transform.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    for(int i=0;i<3;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.1+i*.23,320)))
    using(var img=new System.Drawing.Bitmap(bytes))check(img,i,"MP4");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&originalHtml.SequenceEqual(File.ReadAllBytes(html)),"source package is unchanged");
    File.WriteAllText(report,"PASS: Mac element scale, rotation and opacity compose with authored CSS, both in preview and exported MP4, after reopening.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMotionEditIsolationTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"motion-edit-isolation-results.txt");
   string work=Path.Combine(bin,"motion-edit-isolation-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
   try{
    Func<System.Drawing.Color,string> picture=color=>{
     using(var bitmap=new System.Drawing.Bitmap(8,8))using(var g=System.Drawing.Graphics.FromImage(bitmap))using(var stream=new MemoryStream()){
      g.Clear(color);bitmap.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
      return "data:image/png;base64,"+Convert.ToBase64String(stream.ToArray());
     }
    };
    var original=picture(System.Drawing.Color.Red);var replacement=picture(System.Drawing.Color.Lime);
    string html=@"<!doctype html><style>html,body{background:#000;margin:0}.probe{position:absolute;top:0;width:20%;height:20%}
#photo{position:absolute;top:50%;left:0;width:25%;height:25%}
#copy,#flag{position:absolute;left:90%;top:50%}</style>
<div class='probe' style='left:0%'></div><div class='probe' style='left:20%'></div><div class='probe' style='left:40%'></div><div class='probe' style='left:60%'></div>
<span id='copy' style='font-family:serif!important;font-weight:300!important'><b>Authored</b></span>
<span id='flag' style='visibility:visible!important'>Visible</span>
<img id='photo' src='"+original+@"'><script>window.dogsc={seek(){
 const copy=document.getElementById('copy'), flag=document.getElementById('flag'), cs=getComputedStyle(copy);
 const checks=[copy.textContent==='Authored'&&!!copy.querySelector('b'),getComputedStyle(flag).visibility==='visible',cs.fontFamily==='serif',cs.fontWeight==='300'];
 document.querySelectorAll('.probe').forEach((node,i)=>node.style.background=checks[i]?'#0f0':'#f00');
}};</script>";
    var edits=new Dictionary<string,object>{
     {"#copy",new Dictionary<string,object>{{"text","Override"},{"fontFamily","monospace"},{"fontWeight",900}}},
     {"#flag",new Dictionary<string,object>{{"hidden",true}}},
     {"#photo",new Dictionary<string,object>{{"image",replacement}}}
    };
    var checksByFrame=new List<string>();
    for(int i=0;i<4;i++){
     var bytes=MotionBrowser.Render(html,.1,320,180,null,i%2==1?edits:null);File.WriteAllBytes(Path.Combine(work,"frame-"+i+".png"),bytes);
     using(var img=ProjectMotion.Decode(bytes)){
      int mask=0;for(int j=0;j<4;j++)if(img.GetPixel((1+2*j)*img.Width/10,img.Height/10).G>200)mask|=1<<j;
      bool greenImage=img.GetPixel(img.Width/8,img.Height*5/8).G>200;
      checksByFrame.Add(mask+"/"+(greenImage?"green":"red"));
     }
    }
    string observed=String.Join(", ",checksByFrame);
    RequireMcp(observed=="15/red, 0/green, 15/red, 0/green","actual PNGs must restore HTML markup, visibility, font family/weight and image across same-source clips: "+observed);
    File.WriteAllText(report,"PASS: shared HTML restores original markup, visibility, typography and image on alternating clip frames. "+observed+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMotionSummaryTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-motion-summary-results.txt");
   string work=Path.Combine(bin,"mac-motion-summary-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   try{
    string package=Path.Combine(work,"MotionSummary.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"shared.html"),manifest=Path.Combine(package,"project.json");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#000}#target{position:absolute;left:5%;top:20%;width:12%;height:30%;background:red;translate:54px 0}</style><i id='target'></i>");
    var segments=Enumerable.Range(0,2).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1d,
     media=new {path="screen.mp4",name="Shared "+i,fileDuration=1d,usesFrameStyle=false,motionPath="shared.html",
      elementEdits=i==0?new Dictionary<string,object>{{"#target",new {dx=540,dy=0,text="moved",hidden=false}}}:null}}).ToArray();
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments}}}));
    byte[] original=File.ReadAllBytes(manifest),originalHtml=File.ReadAllBytes(html);
    var doc=OpenMacTimeline(package);string saved=Path.Combine(work,"Summary.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    editor=new Studio(Path.Combine(work,"summary-memo.json"));editor.recordingWorkSuspended=true;editor.Doc=doc;
    string response;
    RequireMcp(editor.TryParityMcp("project_summary",new Dictionary<string,object>(),out response),"project_summary responds");
    var summary=McpPipe.Json().Deserialize<Dictionary<string,object>>(response);
    var motions=Items(summary,"motions").Cast<object>().Select(Map).ToArray();
    RequireMcp(motions.Length==2,"one independent summary entry per placement");
    string path=motions[0]["path"] as string;
    RequireMcp(!string.IsNullOrEmpty(path)&&path==(string)motions[1]["path"]&&ProjectMotionHtml(doc,path)==doc.MotionClips[0].Html,
     "summary identifies the actual reusable source for both clips");
    var edit=Map(Map(motions[0]["userEdits"])["#target"]);
    RequireMcp(McpNumber(Map(edit["movedBy"]),"x")==540&&McpNumber(Map(edit["movedBy"]),"y")==0&&
     McpNumber(edit,"dx")==540&&Equals(edit["text"],"moved")&&Map(motions[1]["userEdits"]).Count==0,
     "Mac displacement and legacy fields are exposed only for the edited instance");
    RequireMcp(Items(summary,"motionUsage").Count==1&&McpNumber(Map(Items(summary,"motionUsage")[0]),"count")==2,
     "untemplated copies of the same source share one usage entry");
    string sameHtml=doc.MotionClips[0].Html;int[] left=new int[3];
    for(int i=0;i<3;i++){
     var motion=doc.MotionClips[i%2];
     using(var img=ProjectMotion.Decode(MotionBrowser.Render(sameHtml,.1,320,180,motion.Properties,RenderMotionEdits(doc,motion.ElementEdits)))){
      left[i]=Enumerable.Range(0,img.Width).First(x=>img.GetPixel(x,img.Height/3).R>200);
     }
    }
    RequireMcp(left[0]>=103&&left[0]<=108&&left[1]>=23&&left[1]<=26&&left[2]==left[0],
     "actual PNG displacement and authored translate restore across same-source instances: "+String.Join("/",left));
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&originalHtml.SequenceEqual(File.ReadAllBytes(html)),"original Mac project unchanged");
    File.WriteAllText(report,"PASS: summary source and Mac displacement are usable after reopening, and shared HTML keeps independent edits. Left edges: "+String.Join("/",left)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}}
  }
  internal static void RunMacHtmlViewportTest(bool mcp=false){
   string caseName=mcp?"mac-mcp-html-viewport":"mac-html-viewport";
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,caseName+"-results.txt");
   string work=Path.Combine(bin,caseName+"-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Viewport.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"responsive.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;background:#ff0000}@media (max-aspect-ratio: 3/4){html,body{background:#00ff00}}</style>");
    var segments=Enumerable.Range(0,3).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1,
     media=new {path="screen.mp4",fileDuration=1d,name="Responsive "+i,usesFrameStyle=i!=2,motionPath="responsive.html",sourceAspectRatio=1.25},
     sceneStyle=new {canvas=new {padding=90,cornerRadius=0,shadowStrength=0,
      crop=new {x=0,y=0,width=i==0?1d:.5,height=1}}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    string assetId=Guid.NewGuid().ToString("N");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments},mediaAssets=new[]{
      new {id=assetId,path=Path.GetFileName(html),kind="animation",name="Responsive HTML"}}}}));
    byte[] original=File.ReadAllBytes(manifest),htmlBytes=File.ReadAllBytes(html);var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";
    foreach(var cut in doc.Cuts){cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#314cdb";}
    string saved=Path.Combine(work,"Viewport.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var facts=new List<string>();
    Action<System.Drawing.Color,int,string> check=(p,i,stage)=>{
     facts.Add(stage+" "+i+": "+p.R+"/"+p.G+"/"+p.B);
     RequireMcp(i==0?p.R>160&&p.G<80&&p.B<80:p.G>160&&p.R<80&&p.B<80,
      "HTML @media must see the final content orientation: "+facts.Last());
    };
    using(var motion=new MotionEvaluator(doc))
    using(var bitmap=new System.Drawing.Bitmap(320,180))
    using(var g=System.Drawing.Graphics.FromImage(bitmap)){
     for(int i=0;i<3;i++){
      StudioRenderer.Draw(g,null,doc,motion,.1+i*.23,320,180,null,bitmap);
      check(bitmap.GetPixel(160,90),i,"preview");
     }
    }
    if(mcp){
     var editor=new Studio(Path.Combine(work,"motion-preview-memo.json"));editor.recordingWorkSuspended=true;editor.Doc=doc;
     try{
      Action<Dictionary<string,object>,int> verify=(args,i)=>{
       args["times"]=new System.Collections.ArrayList{.1,1d};
       var task=editor.PreviewMotion(args);
       if(!task.IsCompleted){
        var loop=new System.Windows.Threading.DispatcherFrame();
        task.ContinueWith(_=>{loop.Continue=false;},TaskScheduler.Default);
        System.Windows.Threading.Dispatcher.PushFrame(loop);
       }
       var reply=McpPipe.Json().Deserialize<Dictionary<string,object>>(task.GetAwaiter().GetResult());
       var paths=((System.Collections.IEnumerable)reply["paths"]).Cast<string>().ToArray();
       try{
        RequireMcp(paths.Length==2,"two PNGs for each request");
        foreach(string path in paths)using(var image=new System.Drawing.Bitmap(path))
         check(image.GetPixel(image.Width/2,image.Height/2),i,args.ContainsKey("id")?"MCP by id":"MCP by path");
       }finally{foreach(string path in paths)File.Delete(path);}
      };
      var shared=MotionAssetPath(doc,doc.MotionClips[0]);
      RequireMcp(doc.Assets.Single(a=>a.Kind=="animation").Id==assetId&&doc.MotionClips.All(m=>
       m.AssetId==assetId&&MotionAssetPath(doc,m)==shared),
       "Mac main and overlay placements share a source ID and path");
      verify(new Dictionary<string,object>{{"path",shared}},0);
      for(int i=0;i<3;i++)verify(new Dictionary<string,object>{{"id",i==2?doc.MotionClips[i].MainId:doc.MotionClips[i].Id}},i);
     }finally{editor.Doc=null;editor.closing=true;editor.Window.Close();}
    }
    string output=Path.Combine(work,"mac-html-viewport.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    for(int i=0;i<3;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.1+i*.23,320)))using(var frame=new System.Drawing.Bitmap(bytes))
     check(frame.GetPixel(160,90),i,"MP4");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&htmlBytes.SequenceEqual(File.ReadAllBytes(html)),"original manifest and HTML unchanged");
    File.WriteAllText(report,"PASS: main-track HTML evaluates the responsive layout against its final content area in preview and MP4, both framed and flat.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacFramedHtmlCropTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-framed-html-crop-results.txt");
   string work=Path.Combine(bin,"mac-framed-html-crop-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"FramedHtml.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),html=Path.Combine(package,"split.html");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    File.WriteAllText(html,"<!doctype html><style>html,body{margin:0;height:100%;background:#00ff00}i{display:block;width:50%;height:100%;background:#ff0000}</style><i></i>");
    var segments=Enumerable.Range(0,3).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.35,playbackRate=1,
     media=new {path="screen.mp4",fileDuration=1d,name="HTML "+i,usesFrameStyle=i!=2,motionPath="split.html",sourceAspectRatio=2d},
     sceneStyle=i==0?null:new {canvas=new {padding=90,cornerRadius=0,shadowStrength=0,borderWidth=36,insetOpacity=1,borderHex="#FFFF00",
      crop=new {x=.5,y=0,width=.5,height=1}}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    var original=File.ReadAllBytes(manifest);var htmlBytes=File.ReadAllBytes(html);var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Padding=60;doc.Style.Radius=0;doc.Style.Shadow=0;
    doc.Style.Crop=new CanvasCrop {Width=.5};doc.Style.Background="solid";doc.Style.ColorA="#314cdb";
    foreach(var style in doc.Cuts.Select(c=>c.MacSegmentCanvasStyle).Where(s=>s!=null)){
     style.Background=doc.Style.Background;style.ColorA=doc.Style.ColorA;
    }
    string saved=Path.Combine(work,"FramedHtml.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.MotionClips.Count==3&&doc.MotionClips.All(m=>m.MainSourceAspect==2)&&
     doc.MotionClips.Select(m=>m.Framed).SequenceEqual(new[]{true,true,false})&&doc.Cuts[1].InsertedVisualCrop.X==.5,"main-track HTML crop and frame survive reopening");
    string output=Path.Combine(work,"framed-html.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var facts=new List<string>();
    for(int i=0;i<3;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.17+i*.35,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     int reds=0,greens=0,yellow=0,minX=frame.Width,minY=frame.Height,maxX=-1,maxY=-1;
     for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++){
      var p=frame.GetPixel(x,y);bool red=p.R>160&&p.G<75&&p.B<75,green=p.G>160&&p.R<75&&p.B<75;
      if(p.R>150&&p.G>150&&p.B<85)yellow++;
      if(!red&&!green)continue;
      if(red)reds++;if(green)greens++;
      minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
     }
     int w=maxX-minX+1,h=maxY-minY+1;
     facts.Add("phase "+i+": red/green/border "+reds+"/"+greens+"/"+yellow+", bounds "+w+"x"+h);
     RequireMcp(i==0?reds>15000&&greens>15000&&Math.Abs(w-2*h)<8:
      i==1?reds<80&&greens>14000&&yellow>500&&Math.Abs(w-h)<5&&w>=130&&w<=160:
      reds<400&&greens>55000&&yellow==0&&w==320&&h==180,"HTML must use its own pixel crop and aspect: "+facts.Last());
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&htmlBytes.SequenceEqual(File.ReadAllBytes(html)),"original manifest and HTML unchanged");
    File.WriteAllText(report,"PASS: framed main HTML uses its own crop and aspect, ignoring recording crop. Flat cover stays unchanged. Checked actual MP4 after save and reopen.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacVideoFrameFlagTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-video-frame-flag-results.txt");
   string work=Path.Combine(bin,"mac-video-frame-flag-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"VideoFrame.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"red.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    var segments=Enumerable.Range(0,3).Select(i=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,
     playbackRate=1,media=new {path="red.mp4",fileDuration=1d,name="Video "+i,usesFrameStyle=i==1},
     sceneStyle=new {canvas=new {padding=168d,cornerRadius=26d,borderWidth=16d,insetOpacity=1d,borderHex="#00FFFF",
      screenFrame=i==1?"none":"windowLight",screenFrameTitle="Original title",screenFrameToolbarScale=1.4,shadowStrength=.4}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");var json=EditDocument.Serializer();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="red.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    foreach(var cut in doc.Cuts){
     cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#f7d218";
    }
    var cut2=doc.Cuts[2];var style=cut2.MacSegmentCanvasStyle;
    RequireMcp(doc.Cuts[0].UsesCover&&!doc.Cuts[1].UsesCover&&cut2.UsesCover,"Mac boolean wins over the contradictory preset title bar");
    RequireMcp(cut2.CopyRange(0,.15).UsesCover,"splitting retains the authoritative toggle");
    var enable=new Dictionary<string,object>{{"media",new Dictionary<string,object>{{"usesFrameStyle",true}}}};
    var disable=new Dictionary<string,object>{{"media",new Dictionary<string,object>{{"usesFrameStyle",false}}}};
    PatchTimelineObject(doc,cut2.Id,enable);
    PatchTimelineObject(doc,cut2.Id,disable);
    PatchTimelineObject(doc,cut2.Id,enable);
    RequireMcp(Object.ReferenceEquals(style,cut2.MacSegmentCanvasStyle)&&style.FrameTitle=="Original title"&&style.Padding>75,
     "toggle changes no dormant scene styling");
    string saved=Path.Combine(work,"VideoFrame.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts.Select(c=>c.UsesCover).SequenceEqual(new[]{true,false,false})&&doc.Cuts[1].MacSegmentCanvasStyle.Frame=="none",
     "portable save restores independent frame booleans");
    var values=doc.Cuts.Select(c=>Convert.ToBoolean(json.Deserialize<Dictionary<string,object>>(json.Serialize(MainMediaValue(doc,c)))["usesFrameStyle"]));
    RequireMcp(values.SequenceEqual(new[]{false,true,true}),"MCP reports the intended switch, not a decoration inference");
    string output=Path.Combine(work,"video-frame-flag.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var cues=new List<string>();
    for(int i=0;i<3;i++){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,.14+.30*i,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
      int border=0,chrome=0;var corner=frame.GetPixel(8,8);
      for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++){
       var p=frame.GetPixel(x,y);
       if(p.G>140&&p.B>145&&p.R<80)border++;
       if(p.R>210&&p.G>210&&p.B>215&&Math.Abs(p.R-p.B)<23)chrome++;
      }
      RequireMcp(i==0?corner.R>180&&corner.G<65&&border<10&&chrome<10:
       corner.R>180&&corner.G>140&&corner.B<80&&border>170&&(i==1?chrome<10:chrome>30),
       "actual video: cover, frame without title bar, then frame with restored title bar: "+i+" "+corner+" border="+border+" titlebar="+chrome);
      cues.Add(i+": "+corner+" border="+border+" titlebar="+chrome);
     }
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"Mac source manifest unchanged");
    File.WriteAllText(report,"PASS: Mac video frame toggle survives Windows project save and MCP edits; actual MP4 distinguishes flat, framed without toolbar and framed with restored toolbar.\n"+String.Join("\n",cues)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacFlatVideoTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-flat-video-results.txt");
   string work=Path.Combine(bin,"mac-flat-video-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"FlatVideo.dogscproject");Directory.CreateDirectory(package);
    string screen=Path.Combine(package,"screen.mp4"),media=Path.Combine(package,"bands.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=144x180:r=30:d=1 -vf drawbox=x=0:y=0:w=iw:h=45:color=red:t=fill,drawbox=x=0:y=135:w=iw:h=45:color=blue:t=fill -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(media),CancellationToken.None);
    var insert=new {path="bands.mp4",fileDuration=1d,name="Bands",usesFrameStyle=false};
    var cuts=new object[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1,media=insert,
      sceneStyle=new {canvas=new {contentScale=1d,contentPosition=new {x=.5,y=.5}}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1,media=insert,
      sceneStyle=new {canvas=new {contentScale=.5,contentPosition=new {x=.5,y=.5}}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1,media=insert,
      sceneStyle=new {canvas=new {contentScale=.5,contentPosition=new {x=.75,y=.25},crop=new {x=0,y=.25,width=1,height=.5}}}}
    };
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=cuts}}}));
    using(var sha=System.Security.Cryptography.SHA256.Create()){
     byte[] original=File.ReadAllBytes(manifest),hash=sha.ComputeHash(File.ReadAllBytes(media));
     var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
     doc.Style.Crop=new CanvasCrop {Y=.25,Height=.5};
     foreach(var cut in doc.Cuts){
      cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#f5d718";
     }
     string saved=Path.Combine(work,"FlatVideo.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
     string output=Path.Combine(work,"flat-video.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
     for(int i=0;i<3;i++){
      double time=.13+i*.3;
      using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,320)))using(var encoded=new System.Drawing.Bitmap(bytes))
      using(var preview=new System.Drawing.Bitmap(320,180))using(var placeholder=new System.Drawing.Bitmap(2,2))
      using(var graphics=System.Drawing.Graphics.FromImage(preview))using(var evaluator=new MotionEvaluator(doc)){
       StudioRenderer.Draw(graphics,placeholder,doc,evaluator,time,320,180,null,preview);
       foreach(var rendered in new[]{preview,encoded}){
        var top=rendered.GetPixel(160,16);var middle=rendered.GetPixel(160,90);var bottom=rendered.GetPixel(160,164);var left=rendered.GetPixel(28,90);
        Func<System.Drawing.Color,bool> green=p=>p.G>170&&p.R<70&&p.B<75;
        Func<System.Drawing.Color,bool> background=p=>p.R>180&&p.G>145&&p.B<90;
        RequireMcp(i==0?green(top)&&green(bottom)&&green(left):
         i==1?top.R>175&&top.G<70&&bottom.B>180&&bottom.R<65&&green(middle)&&background(left):
         background(top)&&background(bottom)&&green(middle)&&background(left),
         "preview and MP4 preserve the full source when reduced and only apply the chosen crop: "+i+" "+top+" / "+middle+" / "+bottom+" / "+left);
       }
      }
     }
     RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&hash.SequenceEqual(sha.ComputeHash(File.ReadAllBytes(media))),"Mac media and manifest are unchanged");
    }
    File.WriteAllText(report,"PASS: cover hides the edge bands at full scale, reducing the same source reveals both bands, and a segment crop explicitly removes them. Shared preview renderer and actual MP4 agree.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacVideoSoundTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-video-sound-results.txt");
   string work=Path.Combine(bin,"mac-video-sound-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"VideoSound.dogscproject");Directory.CreateDirectory(package);
    string video=Path.Combine(package,"video.mp4"),main=Path.Combine(package,"replacement.wav"),fallback=Path.Combine(package,"fallback.wav");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=2 -f lavfi -i sine=frequency=440:sample_rate=48000:duration=2 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "+Media.Q(video),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i "+Media.Q(@"aevalsrc=0.13*if(lt(t\,0.20)\,sin(2*PI*350*t)\,sin(2*PI*880*t)):s=48000:d=2")+" -c:a pcm_s16le "+Media.Q(main),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=1250:sample_rate=48000:duration=2 -c:a pcm_s16le "+Media.Q(fallback),CancellationToken.None);
    var segments=new[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=.22,sourceDuration=1.05,playbackRate=1.5,
      media=new {path="video.mp4",fileDuration=2d,name="Replacement",soundPath="fallback.wav",
       transferSound=(object)new {path="replacement.wav",volume=.7,fadeIn=.18,fadeOut=.22}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=.1,sourceDuration=.31,playbackRate=1d,
      media=new {path="video.mp4",fileDuration=2d,name="Legacy path",soundPath="fallback.wav",transferSound=(object)null}},
     new {id=Guid.NewGuid().ToString(),sourceStart=.1,sourceDuration=.3,playbackRate=1d,
      media=new {path="video.mp4",fileDuration=2d,name="Embedded",soundPath=(string)null,transferSound=(object)new {path="video.mp4",volume=.8,fadeIn=.1,fadeOut=0d}}}
    };
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="video.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] raw=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    string saved=Path.Combine(work,"VideoSound.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var layers=ProjectAudio.PrimarySound(doc).ToArray();
    RequireMcp(layers.Length==3&&layers[0].PlaybackRate==1.5&&Math.Abs(layers[0].SourceStart-.22)<1e-8&&
     Math.Abs(layers[0].Duration-.7)<1e-8&&layers[0].FadeIn==.18&&layers[0].FadeOut==.22&&layers[0].DucksUnderSpeech==false,
     "portable primary soundtrack follows trim, rate, and output-time envelope");
    RequireMcp(layers[0].Path!=doc.RecordingPath(doc.Cuts[0])&&layers[1].Path!=layers[0].Path&&
     String.Equals(layers[2].Path,doc.RecordingPath(doc.Cuts[2]),StringComparison.OrdinalIgnoreCase),
     "replacement overrides the legacy path, which overrides embedded media");
    var part=ProjectAudio.DetachablePrimaryParts(doc,doc.Cuts[0]).Single();
    RequireMcp(part.Path==layers[0].Path&&part.FadeOut==.22&&ProjectAudio.CanDetachPrimary(doc,doc.Cuts[0]),
     "detaching selects the same replacement rather than the embedded audio");
    string output=Path.Combine(work,"video-sound.mp4"),signal=Path.Combine(work,"export.pcm");
    StudioRenderer.Export(doc,output,90,30,(_,message)=>{},CancellationToken.None);
    StudioMedia.Run("-v error -n -i "+Media.Q(output)+" -map 0:a:0 -ac 1 -ar 48000 -f s16le "+Media.Q(signal),CancellationToken.None);
    var pcm=File.ReadAllBytes(signal);
    double rise=SystemTone(pcm,.015,880),middle=SystemTone(pcm,.27,880),fall=SystemTone(pcm,.58,880);
    double embeddedLeak=SystemTone(pcm,.27,440),legacyLeak=SystemTone(pcm,.27,1250),beforeTrim=SystemTone(pcm,.27,350);
    double legacy=SystemTone(pcm,.79,1250),embedded=SystemTone(pcm,1.15,440);
    RequireMcp(middle>.04&&rise>.005&&fall>.005&&middle>rise*1.8&&middle>fall*1.8&&middle>12*Math.Max(.0001,Math.Max(beforeTrim,Math.Max(embeddedLeak,legacyLeak)))&&legacy>.025&&embedded>.025,
     "actual MP4 track contains authored fades and distinct tones, without mixing the replaced tracks: "+middle+" / "+rise+" / "+fall+" / "+embeddedLeak+" / "+legacyLeak+" / "+legacy+" / "+embedded);
    RequireMcp(raw.SequenceEqual(File.ReadAllBytes(manifest)),"source manifest unchanged");
    File.WriteAllText(report,"PASS: exported MP4 samples verify transfer soundtrack priority, legacy path, embedded fallback, trim, playback rate and both fades.\n"+
     "880 Hz normalized lead/middle/tail: "+rise.ToString("F3")+"/"+middle.ToString("F3")+"/"+fall.ToString("F3")+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMissingVideoSoundTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-missing-video-sound-results.txt");
   string work=Path.Combine(bin,"mac-missing-video-sound-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"MissingVideoSound.dogscproject");Directory.CreateDirectory(package);
    string video=Path.Combine(package,"video.mp4"),replacement=Path.Combine(package,"valid.wav");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=1 -f lavfi -i sine=frequency=440:sample_rate=48000:duration=1 -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest "+Media.Q(video),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(replacement),CancellationToken.None);
    File.WriteAllText(Path.Combine(package,"unreadable.wav"),"This is a local non-audio test fixture.");
    var segments=new[]{"audio/missing.wav","unreadable.wav","valid.wav",null}.Select(refName=>new {id=Guid.NewGuid().ToString(),
     sourceStart=0d,sourceDuration=.3,playbackRate=1d,media=new {path="video.mp4",fileDuration=1d,name=refName??"Embedded",
     soundPath=refName==null?null:"valid.wav",transferSound=refName==null?null:new {path=refName,volume=1d}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");var json=EditDocument.Serializer();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="video.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    var original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    string saved=Path.Combine(work,"Recovered.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts.Count==4&&doc.Cuts.Select(c=>c.VideoSoundUnavailable).SequenceEqual(new[]{true,true,false,false}),
     "all cuts survive and only unavailable explicit replacements persist as silent");
    RequireMcp(!ProjectAudio.CanDetachPrimary(doc,doc.Cuts[0])&&!ProjectAudio.CanDetachPrimary(doc,doc.Cuts[1]),
     "unavailable replacement does not expose the video's original audio for detachment");
    var state=json.Deserialize<Dictionary<string,object>>(json.Serialize(MainMediaValue(doc,doc.Cuts[0])));
    RequireMcp(Convert.ToBoolean(state["soundtrackUnavailable"]),"MCP identifies the silent clip");
    bool rejected=false;
    try{
     ReadMacVideoSound(doc.Cuts[0].CopyRange(0,.3),new Dictionary<string,object>{{"soundPath",replacement}},package,work,video,video);
    }catch(InvalidDataException){rejected=true;}
    RequireMcp(rejected,"even an existing absolute reference fails the Mac package path boundary");
    string output=Path.Combine(work,"missing-video-sound.mp4"),signal=Path.Combine(work,"export.pcm");
    StudioRenderer.Export(doc,output,90,30,(_,message)=>{},CancellationToken.None);
    StudioMedia.Run("-v error -n -i "+Media.Q(output)+" -map 0:a:0 -ac 1 -ar 48000 -f s16le "+Media.Q(signal),CancellationToken.None);
    var pcm=File.ReadAllBytes(signal);
    foreach(double at in new[]{.09,.39})
     RequireMcp(SystemTone(pcm,at,440)<.001&&SystemTone(pcm,at,880)<.001,"no fallback or embedded audio in a missing/unreadable span");
    RequireMcp(SystemTone(pcm,.70,880)>.04&&SystemTone(pcm,1.0,440)>.04,"valid replacement and embedded controls still render");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"source project untouched");
    File.WriteAllText(report,"PASS: safe missing or unreadable replacement sound keeps picture and explicit silence even after reopen. MP4 controls remain audible; invalid package paths still fail.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacMissingHtmlSoundTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-missing-html-sound-results.txt");
   string work=Path.Combine(bin,"mac-missing-html-sound-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"HtmlSound.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"red.mp4"),wave=Path.Combine(package,"valid.wav");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=920:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(wave),CancellationToken.None);
    File.WriteAllText(Path.Combine(package,"main.html"),"<!doctype html><style>html,body{margin:0;background:#00ff00}</style>");
    File.WriteAllText(Path.Combine(package,"overlay.html"),"<!doctype html><style>html,body{margin:0;background:#0000ff}</style>");
    File.WriteAllText(Path.Combine(package,"damaged.wav"),"local unreadable test");
    var segments=new object[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.3,playbackRate=1d,media=new {
      path="red.mp4",fileDuration=1d,name="Main motion",motionPath="main.html",soundPath="valid.wav",
      transferSound=new {path="audio/missing.wav",volume=1d}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.6,playbackRate=1d}
    };
    var placed=new[]{"damaged.wav","valid.wav"}.Select((file,n)=>new {id=Guid.NewGuid().ToString(),sourcePath="overlay.html",
     timing=new {startTime=.3+n*.3,duration=.28},position=new {x=.5,y=.5},width=.45,layerIndex=n+1,
     soundtrack=new {path=file,volume=1d}}).ToArray();
    string manifest=Path.Combine(package,"project.json");var json=EditDocument.Serializer();
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="red.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments},animationClips=placed}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    string saved=Path.Combine(work,"HtmlSound.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    var motions=doc.MotionClips.OrderBy(m=>m.Start).ToArray();
    RequireMcp(motions.Length==3&&motions[0].MainId!=null&&motions[1].MainId==null&&
     motions[0].SoundtrackUnavailable&&motions[1].SoundtrackUnavailable&&!motions[2].SoundtrackUnavailable&&
     motions[0].AudioId==null&&motions[1].AudioId==null&&doc.AudioClips.Single().Id==motions[2].AudioId,
     "portable reopen keeps two unavailable markers and the healthy linked track");
    RequireMcp(motions.All(m=>m.CustomSoundtrack),"Mac explicit motion audio remains custom after save and reopen");
    var state=json.Deserialize<Dictionary<string,object>>(json.Serialize(MotionValue(doc,motions[1])));
    RequireMcp(Convert.ToBoolean(state["soundtrackUnavailable"]),"MCP reports the unavailable overlay soundtrack");
    string output=Path.Combine(work,"missing-html-sound.mp4"),signal=Path.Combine(work,"export.pcm");
    StudioRenderer.Export(doc,output,90,30,(_,message)=>{},CancellationToken.None);
    for(int k=0;k<3;k++)using(var stream=new MemoryStream(StudioMedia.Frame(output,.12+k*.3,160)))
     using(var frame=new System.Drawing.Bitmap(stream)){
      var p=frame.GetPixel(80,45);
      RequireMcp(k==0?p.G>160&&p.R<60:p.B>150&&p.R<70,"actual MP4 keeps main/overlay pixels: "+p);
     }
    StudioMedia.Run("-v error -n -i "+Media.Q(output)+" -map 0:a:0 -ac 1 -ar 48000 -f s16le "+Media.Q(signal),CancellationToken.None);
    var pcm=File.ReadAllBytes(signal);
    RequireMcp(SystemTone(pcm,.08,920)<.001&&SystemTone(pcm,.38,920)<.001&&SystemTone(pcm,.67,920)>.04,
     "actual MP4 keeps missing/unreadable spans silent and the healthy overlay audible");
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: missing main motion sound and unreadable overlay sound preserve visuals, stay silent after reopen and are identified in MCP. A healthy linked soundtrack exports normally.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacInsertedEffectScopeTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-inserted-effect-scope-results.txt");
   string work=Path.Combine(bin,"mac-inserted-effect-scope-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"EffectScope.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"pattern.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i testsrc2=s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    var segments=new object[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.4,playbackRate=1d},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.4,playbackRate=1d,media=new {
      path="pattern.mp4",fileDuration=1d,name="Framed insert",usesFrameStyle=true}}
    };
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="pattern.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments},
      mosaicClips=new[]{new {id=Guid.NewGuid().ToString(),timing=new {startTime=.02,duration=.74},
       sourceRect=new {x=.10,y=.09,width=.66,height=.65},style="blur",intensity=1d,cornerRadius=0d,transitionStyle="none"}}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Padding=78;doc.Style.Frame="window";
    doc.ScreenMotions.Add(new ScreenMotionClip{Start=.02,End=.77,Transition=.03,Return=0,Easing="linear",
     Target=new ScreenMotionState(),
     FocusEffect=new ImportedFocusEffect{Shape="radial",Target="fixed",X=.5,Y=.5,Size=.30,Softness=.2,Dimming=.62}});
    string saved=Path.Combine(work,"EffectScope.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Overlays.Single().End>.65&&doc.ScreenMotions.Single().FocusEffect.Valid&&doc.Cuts[1].OverlayVideoOrigin!=null&&!doc.Cuts[1].UsesCover,
     "effects cross the cut and inserted video actually uses the framed renderer");
    var mosaicOnly=EditDocument.Deserialize(doc.Serialize());mosaicOnly.ScreenMotions.Single().FocusEffect=null;
    var clean=EditDocument.Deserialize(mosaicOnly.Serialize());clean.Overlays.Clear();
    string both=Path.Combine(work,"both.mp4"),mosaic=Path.Combine(work,"mosaic.mp4"),baseline=Path.Combine(work,"baseline.mp4");
    StudioRenderer.Export(doc,both,180,30,(_,message)=>{},CancellationToken.None);
    StudioRenderer.Export(mosaicOnly,mosaic,180,30,(_,message)=>{},CancellationToken.None);
    StudioRenderer.Export(clean,baseline,180,30,(_,message)=>{},CancellationToken.None);
    var blurRecording=MeanFrameDifference(mosaic,baseline,.2);var focusRecording=MeanFrameDifference(both,mosaic,.2);
    var blurInsert=MeanFrameDifference(mosaic,baseline,.61);var focusInsert=MeanFrameDifference(both,mosaic,.61);
    RequireMcp(blurRecording>3&&focusRecording>5&&blurInsert<1.6&&focusInsert<1.6,
     "blur and focus are visible on recording and absent on framed insert: "+blurRecording+"/"+focusRecording+" vs "+blurInsert+"/"+focusInsert);
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"Mac manifest unchanged");
    File.WriteAllText(report,"PASS: recorded content keeps both screen effects and an inserted framed clip stays clean. MP4 mean deltas blur/focus recording vs insert: "+
     blurRecording.ToString("F2")+"/"+focusRecording.ToString("F2")+" vs "+blurInsert.ToString("F2")+"/"+focusInsert.ToString("F2")+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacFramedVideoAspectTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-framed-video-aspect-results.txt");
   string work=Path.Combine(bin,"mac-framed-video-aspect-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Aspect.dogscproject");Directory.CreateDirectory(package);
    string primary=Path.Combine(package,"landscape.mp4"),vertical=Path.Combine(package,"portrait.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(primary),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=magenta:s=90x160:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(vertical),CancellationToken.None);
    var media=new {path="portrait.mp4",fileDuration=1d,name="Portrait",usesFrameStyle=true};
    var segments=new object[]{
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.33,playbackRate=1d,media=media,
      sceneStyle=new {canvas=new {padding=90d,screenFrame="windowLight",cornerRadius=24d,borderWidth=18d,insetOpacity=1d,borderHex="#00FFFF",shadowStrength=0d,contentPosition=new {x=.42,y=.5}}}},
     new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.33,playbackRate=1d,media=media,
      sceneStyle=new {canvas=new {padding=90d,screenFrame="windowLight",cornerRadius=24d,borderWidth=18d,insetOpacity=1d,borderHex="#00FFFF",shadowStrength=0d,contentPosition=new {x=.42,y=.5},
       crop=new {x=0,y=.25,width=1,height=.5}}}}
    };
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="landscape.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Crop=new CanvasCrop{X=.5,Width=.5};
    foreach(var cut in doc.Cuts){
     cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#ffe500";
    }
    string saved=Path.Combine(work,"Aspect.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    string output=Path.Combine(work,"framed-portrait.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var ratios=new List<string>();
    for(int n=0;n<2;n++){
     double t=.16+.33*n;
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,t,320)))using(var actual=new System.Drawing.Bitmap(bytes))
     using(var preview=new System.Drawing.Bitmap(320,180))using(var g=System.Drawing.Graphics.FromImage(preview))
     using(var filler=new System.Drawing.Bitmap(2,2))using(var evaluator=new MotionEvaluator(doc)){
      StudioRenderer.Draw(g,filler,doc,evaluator,t,320,180,null,preview);
      foreach(var sample in new[]{preview,actual}){
       int left=320,right=0,top=180,bottom=0,black=0,cyan=0;
       for(int y=8;y<172;y++)for(int x=8;x<312;x++){
        var p=sample.GetPixel(x,y);
        if(p.R>140&&p.B>140&&p.G<90){left=Math.Min(left,x);right=Math.Max(right,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);}
        if(p.R+p.G+p.B<72)black++;
        if(p.G>150&&p.B>150&&p.R<75)cyan++;
       }
       double ratio=(right-left+1d)/(bottom-top+1d),expected=n==0?90d/160:90d/80;
       var side=sample.GetPixel(20,90);
       RequireMcp(Math.Abs(ratio-expected)<.07&&side.R>190&&side.G>160&&side.B<80&&black<50&&cyan>150&&
        Math.Abs(left-(320-(right-left+1))*.42)<9,
        "actual portrait/cropped frame keeps source ratio, its position, yellow canvas and no black bars: "+ratio+" black="+black+" cyan="+cyan);
       ratios.Add(ratio.ToString("F3"));
      }
     }
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"Mac source manifest unchanged");
    File.WriteAllText(report,"PASS: framed portrait keeps the source aspect and own crop without pillarboxing in both preview renderer and real MP4. Preview/MP4 ratios: "+String.Join(", ",ratios)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacInsertedDecorationTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-inserted-decoration-results.txt");
   string work=Path.Combine(bin,"mac-inserted-decoration-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Decoration.dogscproject");Directory.CreateDirectory(package);
    string primary=Path.Combine(package,"screen.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(primary),CancellationToken.None);
    using(var pic=new System.Drawing.Bitmap(160,90)){
     using(var g=System.Drawing.Graphics.FromImage(pic))g.Clear(System.Drawing.Color.Magenta);
     pic.Save(Path.Combine(package,"still.png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(Path.Combine(package,"card.html"),"<!doctype html><style>html,body{margin:0;background:#ff00ff}</style>");
    var decoration=new {screenFrame="windowLight",screenFrameTitle="Asset title",borderColor="#00ffff",insetOpacity=1d,borderWidth=25d,shadowStrength=0d};
    var scene=new {canvas=new {screenFrame="windowDark",screenFrameTitle="Scene title",padding=115d,borderHex="#00ff00",insetOpacity=1d,borderWidth=25d,shadowStrength=0d}};
    var segments=Enumerable.Range(0,4).Select(n=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="screen.mp4",fileDuration=1d,name="Card "+n,usesFrameStyle=true,screenAppearance=decoration,
      imagePath=n%2==0?"still.png":null,motionPath=n%2==1?"card.html":null},
     sceneStyle=n>=2?scene:null}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);
    var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    string saved=Path.Combine(work,"Decoration.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts.All(c=>c.InsertedScreenAppearance.FrameTitle=="Asset title")&&doc.Cuts[0].MacSegmentCanvasStyle==null&&
     doc.Cuts[1].MacSegmentCanvasStyle==null&&doc.Cuts[2].MacSegmentCanvasStyle.FrameTitle=="Scene title"&&doc.Cuts[3].MacSegmentCanvasStyle.FrameTitle=="Scene title",
     "dedicated default and scene override remain distinct through portable reopen");
    var style=TransferredSceneStyle.FromCut(doc.Cuts[1],true);var transfer=new Cut();style.Apply(transfer);
    RequireMcp(transfer.InsertedScreenAppearance.BorderColor=="#00FFFF"&&transfer.MacSegmentCanvasStyle==null,
     "transfer preserves the independently stored asset appearance");
    string output=Path.Combine(work,"inserted-decoration.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var observations=new List<string>();
    for(int i=0;i<4;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.105+i*.23,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     int cyan=0,green=0;
     for(int y=20;y<160;y++)for(int x=20;x<300;x++){
      var p=frame.GetPixel(x,y);
      if(p.R<95&&p.G>145){if(p.B>150)cyan++;else if(p.B<95)green++;}
     }
     RequireMcp(i<2?cyan>270&&green<80:green>270&&cyan<80,"encoded border uses the expected style: "+i+" "+cyan+"/"+green);
     observations.Add(cyan+"/"+green);
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"source manifest unchanged");
    File.WriteAllText(report,"PASS: asset decoration on still/HTML, and per-segment overrides take precedence while the own styles remain saved. MP4 cyan/green counts: "+
     String.Join(", ",observations)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacBorderOpacityTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-border-opacity-results.txt");
   string work=Path.Combine(bin,"mac-border-opacity-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"BorderOpacity.dogscproject");Directory.CreateDirectory(package);
    string video=Path.Combine(package,"card.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=white:s=320x180:r=30:d=1.2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(video),CancellationToken.None);
    var json=EditDocument.Serializer();
    var cuts=new List<object>();
    foreach(double? opacity in new double?[]{0,null,.4,.6}){
     var style=new Dictionary<string,object>{{"padding",105d},{"borderWidth",28d},{"borderHex","#ff0000"},
      {"shadowStrength",0d},{"cornerRadius",0d},{"screenFrame","none"}};
     if(opacity.HasValue)style["insetOpacity"]=opacity.Value;
     cuts.Add(new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.26,playbackRate=1d,
      media=new {path="card.mp4",fileDuration=1.2,name="Card",usesFrameStyle=true},sceneStyle=new {canvas=style}});
    }
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {screen=new {relativePath="card.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=cuts}}}));
    byte[] original=File.ReadAllBytes(manifest);var doc=OpenMacTimeline(package);doc.Style.Ratio="16:9";
    foreach(var cut in doc.Cuts){cut.MacSegmentCanvasStyle.Background="solid";cut.MacSegmentCanvasStyle.ColorA="#000000";}
    PatchSettings(doc,new Dictionary<string,object>{{"canvas",new Dictionary<string,object>{{"insetOpacity",.22d}}}});
    PatchTimelineObject(doc,doc.Cuts[3].Id,new Dictionary<string,object>{{"sceneStyle",new Dictionary<string,object>{
     {"canvas",new Dictionary<string,object>{{"insetOpacity",1d}}}}}});
    string saved=Path.Combine(work,"BorderOpacity.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Style.BorderOpacity==.22&&doc.Cuts.Select(c=>c.MacSegmentCanvasStyle.BorderOpacity).SequenceEqual(new[]{0d,.125,.4,1d})&&
     Convert.ToDouble(SceneCanvasValue(doc.Cuts[3].MacSegmentCanvasStyle)["insetOpacity"])==1,
     "separate authored and MCP-editable alpha survives save/reopen; Mac omitted default is .125");
    RequireMcp(new Appearance().BorderOpacity==1,"native legacy Windows default stays solid");
    string output=Path.Combine(work,"border-opacity.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    var levels=new List<double>();
    for(int k=0;k<4;k++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.13+.26*k,320)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var red=new List<int>();
      for(int x=22;x<298;x++)for(int y=7;y<173;y++){
       var color=frame.GetPixel(x,y);red.Add(color.R-Math.Max(color.G,color.B));
      }
      levels.Add(red.OrderByDescending(v=>v).Take(100).Average());
      RequireMcp(frame.GetPixel(160,90).R>225&&frame.GetPixel(160,90).G>225,"opacity affects the border, not the insert");
     }
    RequireMcp(levels[0]<7&&levels[1]>12&&levels[2]>levels[1]+35&&levels[3]>levels[2]+65,
     "actual red border changes from transparent to default, partial and full: "+String.Join(", ",levels.Select(v=>v.ToString("F1"))));
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: border alpha imports, edits, survives save/reopen and changes actual exported border without fading the content. MP4 edge signal: "+
     String.Join(", ",levels.Select(v=>v.ToString("F1")))+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacFlatDefaultsTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-flat-defaults-results.txt");
   string work=Path.Combine(bin,"mac-flat-defaults-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"Defaults.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"red.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    using(var pic=new System.Drawing.Bitmap(120,120)){
     using(var g=System.Drawing.Graphics.FromImage(pic))g.Clear(System.Drawing.Color.Magenta);
     pic.Save(Path.Combine(package,"still.png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(Path.Combine(package,"shape.html"),"<!doctype html><style>html,body{margin:0;background:#00ff00}</style>");
    var scoped=new {canvas=new {contentScale=.5,contentPosition=new {x=.8,y=.5}}};
    var segments=Enumerable.Range(0,4).Select(n=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.23,playbackRate=1d,
     media=new {path="red.mp4",fileDuration=1d,name="Card "+n,usesFrameStyle=false,
      imagePath=n==0?"still.png":null,motionPath=n==1?"shape.html":null},
     sceneStyle=n==3?scoped:null}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="red.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest);var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Scale=.55;doc.Style.X=.1;doc.Style.Y=.8;doc.Style.Padding=145;
    doc.Style.Background="solid";doc.Style.ColorA="#ffe500";
    doc.Cuts[3].MacSegmentCanvasStyle.Background="solid";doc.Cuts[3].MacSegmentCanvasStyle.ColorA="#ffe500";
    string saved=Path.Combine(work,"Defaults.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts.Select(c=>c.MacFlatDefault).SequenceEqual(new[]{true,true,true,false})&&doc.Style.Scale==.55&&
     doc.Cuts[3].MacSegmentCanvasStyle.Scale==.5&&!new Cut().MacFlatDefault,"portable reopening keeps Mac defaults distinct from authored scene and native Windows");
    string output=Path.Combine(work,"mac-flat-defaults.mp4");StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    Func<System.Drawing.Color,bool> yellow=p=>p.R>180&&p.G>160&&p.B<80;
    Func<System.Drawing.Color,bool> magenta=p=>p.R>160&&p.G<80&&p.B>160;
    Func<System.Drawing.Color,bool> green=p=>p.G>170&&p.R<70&&p.B<70;
    Func<System.Drawing.Color,bool> red=p=>p.R>170&&p.G<70&&p.B<70;
    for(int i=0;i<4;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.11+i*.23,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     var left=frame.GetPixel(22,90);var top=frame.GetPixel(160,8);var right=frame.GetPixel(297,90);
     RequireMcp(i==0?yellow(left)&&yellow(right)&&magenta(top):i==1?green(left)&&green(top)&&green(right):
      i==2?red(left)&&red(top)&&red(right):yellow(left)&&yellow(top)&&red(frame.GetPixel(250,90)),
      "expected full-scale centered default or explicit position at "+i+": "+left+" / "+top+" / "+right);
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest)),"original Mac manifest unchanged");
    File.WriteAllText(report,"PASS: Mac flat still, HTML and video ignore unrelated recording offsets/scale; an explicit segment stays reduced and offset. Actual MP4 verified after save and reopen.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  internal static void RunMacInsertedStillCropTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-inserted-still-crop-results.txt");
   string work=Path.Combine(bin,"mac-inserted-still-crop-test",Guid.NewGuid().ToString("N"));
   try{
    string package=Path.Combine(work,"StillCrop.dogscproject");Directory.CreateDirectory(package);
    string source=Path.Combine(package,"recording.mp4"),image=Path.Combine(package,"split.png");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=320x180:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    using(var bitmap=new System.Drawing.Bitmap(160,80)){
     using(var g=System.Drawing.Graphics.FromImage(bitmap)){
      g.Clear(System.Drawing.Color.Lime);g.FillRectangle(System.Drawing.Brushes.Red,0,0,80,80);
     }
     bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
    }
    var segments=Enumerable.Range(0,3).Select(n=>new {id=Guid.NewGuid().ToString(),sourceStart=0d,sourceDuration=.4,playbackRate=1d,
     media=new {path="recording.mp4",fileDuration=1d,name="Still "+n,usesFrameStyle=n==2,imagePath="split.png"},
     sceneStyle=n==0?null:new {canvas=new {padding=n==2?90:0,cornerRadius=0,shadowStrength=0,
      borderWidth=n==2?36:0,insetOpacity=1,borderHex="#FFFF00",crop=new {x=n==1?.5:0,y=0,width=.5,height=1}}}}).ToArray();
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new {version=28,media=new {screen=new {relativePath="recording.mp4"}},
     timeline=new {sourceSequence=new {kind="edited",segments=segments}}}));
    byte[] original=File.ReadAllBytes(manifest),imageBytes=File.ReadAllBytes(image);
    var doc=OpenMacTimeline(package);
    doc.Style.Ratio="16:9";doc.Style.Crop=new CanvasCrop{X=.25,Width=.25};doc.Style.Background="solid";doc.Style.ColorA="#143481";
    foreach(var style in doc.Cuts.Select(c=>c.MacSegmentCanvasStyle).Where(s=>s!=null)){
     style.Background=doc.Style.Background;style.ColorA=doc.Style.ColorA;
    }
    string saved=Path.Combine(work,"StillCrop.dogscwin");doc.Save(saved);doc=EditDocument.ReadProject(saved);
    RequireMcp(doc.Cuts.All(c=>c.Black&&c.StillImagePath!=null)&&!doc.Cuts[1].StillFramed&&doc.Cuts[2].StillFramed&&
     doc.Cuts[0].InsertedVisualCrop.Width==1&&doc.Cuts[1].InsertedVisualCrop.X==.5&&doc.Cuts[2].InsertedVisualCrop.Width==.5,
     "three static images and their independent crop settings survived reopening");
    string output=Path.Combine(work,"mac-inserted-still-crop.mp4");
    StudioRenderer.Export(doc,output,180,30,(_,message)=>{},CancellationToken.None);
    Func<System.Drawing.Color,bool> red=p=>p.R>170&&p.G<70&&p.B<70;
    Func<System.Drawing.Color,bool> green=p=>p.G>170&&p.R<70&&p.B<70;
    Func<System.Drawing.Color,bool> yellow=p=>p.R>150&&p.G>150&&p.B<85;
    var facts=new List<string>();
    for(int i=0;i<3;i++)using(var bytes=new MemoryStream(StudioMedia.Frame(output,.2+i*.4,320)))using(var frame=new System.Drawing.Bitmap(bytes)){
     int redCount=0,greenCount=0,yellowCount=0,minX=frame.Width,minY=frame.Height,maxX=-1,maxY=-1;
     for(int y=0;y<frame.Height;y++)for(int x=0;x<frame.Width;x++){
      var p=frame.GetPixel(x,y);bool r=red(p),g=green(p);if(yellow(p))yellowCount++;
      if(!r&&!g)continue;
      if(r)redCount++;if(g)greenCount++;
      minX=Math.Min(minX,x);maxX=Math.Max(maxX,x);minY=Math.Min(minY,y);maxY=Math.Max(maxY,y);
     }
     int w=maxX-minX+1,h=maxY-minY+1;
     facts.Add("phase "+i+": red/green/border "+redCount+"/"+greenCount+"/"+yellowCount+", bounds "+w+"x"+h);
     RequireMcp(i==0?redCount>15000&&greenCount>15000&&w==320&&h>148&&h<168:
      i==1?redCount<80&&greenCount>26000&&Math.Abs(w-h)<5&&w>=170&&w<=182:
      greenCount<80&&redCount>12000&&yellowCount>500&&Math.Abs(w-h)<5&&w>=130&&w<=160,
      "recording crop must not leak; per-image crop must preserve aspect: "+facts.Last());
    }
    RequireMcp(original.SequenceEqual(File.ReadAllBytes(manifest))&&imageBytes.SequenceEqual(File.ReadAllBytes(image)),"original Mac project and PNG unchanged");
    File.WriteAllText(report,"PASS: inserted stills keep independent crop and aspect in actual MP4 after save/reopen. Unscoped, flat crop and framed crop verified.\n"+String.Join("\n",facts)+"\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }
  static double MeanFrameDifference(string a,string b,double time){
   using(var x=new MemoryStream(StudioMedia.Frame(a,time,320)))using(var y=new MemoryStream(StudioMedia.Frame(b,time,320)))
   using(var first=new System.Drawing.Bitmap(x))using(var second=new System.Drawing.Bitmap(y)){
    double amount=0;
    for(int i=8;i<first.Width-8;i++)for(int j=8;j<first.Height-8;j++){
     var p=first.GetPixel(i,j);var q=second.GetPixel(i,j);
     amount+=Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B);
    }
    return amount/(3*(first.Width-16)*(first.Height-16));
   }
  }
  static int InsertedOpeningFrameDifference(string first,string second,double time){
   int changed=0;
   using(var a=new MemoryStream(StudioMedia.Frame(first,time,160)))using(var b=new MemoryStream(StudioMedia.Frame(second,time,160)))
   using(var left=new System.Drawing.Bitmap(a))using(var right=new System.Drawing.Bitmap(b)){
    for(int y=0;y<left.Height;y++)for(int x=0;x<left.Width;x++){
     var p=left.GetPixel(x,y);var q=right.GetPixel(x,y);
     if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>180)changed++;
    }
   }
   return changed;
  }
  static int[] OpeningColorCounts(string output,double time){
   var result=new int[3];
   using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))using(var sample=new System.Drawing.Bitmap(bytes)){
    for(int y=0;y<sample.Height;y++)for(int x=0;x<sample.Width;x++){
     var rgb=sample.GetPixel(x,y);
     if(rgb.R>100&&rgb.R>rgb.G+55&&rgb.R>rgb.B+55)result[0]++;
     if(rgb.G>100&&rgb.G>rgb.R+55&&rgb.G>rgb.B+55)result[1]++;
     if(rgb.B>100&&rgb.B>rgb.R+55&&rgb.B>rgb.G+55)result[2]++;
    }
   }
   return result;
  }


  async Task VerifyCameraSyncAuditionPlayback(string recording){
   var sample=StudioMedia.Import(recording);
   sample.Audio=false;
   SetDocument(sample);
   const double anchor=1;
   var range=CameraSyncAuditionRange(anchor,Doc.Length);
   Seek(range.Start);
   Play(range.End,anchor);
   var deadline=Stopwatch.StartNew();
   double furthest=position;
   while(playing&&deadline.Elapsed.TotalSeconds<12){
    await Task.Delay(20);
    furthest=Math.Max(furthest,position);
   }
   RequireMcp(!playing&&Math.Abs(position-anchor)<.002&&furthest>=range.End-.15,
    "actual preview plays through the audition range and returns to the anchor");
   Seek(range.Start);Play(range.End,anchor);
   deadline.Restart();
   while(playing&&position<range.Start+.15&&deadline.Elapsed.TotalSeconds<12)await Task.Delay(20);
   RequireMcp(playing&&position>=range.Start+.15,"audition playback advances before cancellation");
   Pause();
   double stopped=position;
   while(playbackJobs>0&&deadline.Elapsed.TotalSeconds<12)await Task.Delay(20);
   RequireMcp(!playing&&playbackJobs==0&&Math.Abs(position-stopped)<.002,
    "manually pausing an audition does not jump back to the anchor");
  }

  static void VerifyCropSeamsAndOverlaySource(Studio editor,string recording,string work,string audioPath){
   var doc=StudioMedia.Import(recording);
   doc.Style.Crop=new CanvasCrop{X=.15,Width=.85};
   doc.Style.AutoZoom=false;
   doc.Cuts=new List<Cut>{new Cut{Start=0,End=.8,Crop=new CanvasCrop{X=.35,Width=.65}},new Cut{Start=.8,End=1.8}};
   editor.Doc=doc;
   RequireMcp(PrimaryJunctionAction(doc,1)==null,"a merge must not silently erase a different occurrence crop");
   RequireMcp(editor.SplitCutAt(.4)&&editor.Doc.Cuts[1].Crop.X==.35&&editor.Doc.Cuts[2].Crop==null,
    "split copies the explicit crop only to the new occurrence of the same clip");
   editor.History(false);doc=editor.Doc;
   string red=Path.Combine(work,"crop-seam-overlay-red.mp4");
   StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(red),CancellationToken.None);
   var crossing=ProjectVideo.Probe(red);
   crossing.Start=.25;crossing.Duration=.9;crossing.SourceStart=.1;crossing.PlaybackRate=1.25;
   crossing.Width=.45;crossing.CameraMode="videoInFront";
   doc.VideoClips.Add(crossing);
   var overlayAfterDelete=ProjectVideo.Probe(red);
   overlayAfterDelete.Start=.9;overlayAfterDelete.Duration=.45;overlayAfterDelete.SourceStart=.2;
   doc.VideoClips.Add(overlayAfterDelete);
   var sound=new AudioClip{Path=audioPath,Kind="effect",Start=.9,Duration=.5,SourceStart=.1,SourceDuration=2,
    PlaybackRate=1.25,FadeIn=.3,DucksUnderSpeech=false};
   doc.AudioClips.Add(sound);
   var before=doc.Serialize();
   RippleCut(doc,new List<CutRange>{new CutRange(.8,1.05)});
   RequireMcp(doc.Cuts[0].Crop.X==.35&&doc.Cuts[1].Crop==null&&Math.Abs(doc.CropAt(1).X-.15)<.00001,
    "ripple cut preserves both explicit and inherited crop scope");
   RequireMcp(Math.Abs(overlayAfterDelete.SourceStart-.35)<.00001&&Math.Abs(sound.SourceStart-.2875)<.00001&&
    Math.Abs(sound.FadeIn-.15)<.00001,"ripple advances the trimmed video and audio source offsets and reduces the consumed fade");
   editor.Doc=EditDocument.Deserialize(before);
   editor.Doc.VideoClips.RemoveAll(v=>v.Id==overlayAfterDelete.Id);
   editor.Doc.AudioClips.Clear();
   // A gap between two parts of one recording restores from the left occurrence's authored crop.
   editor.Doc.Cuts[1].Start=1.05;
   string beforeRestore=editor.Doc.Serialize();int steps=editor.undo.Count;
   RequireMcp(editor.ApplyPrimaryJunction(1)&&editor.undo.Count==steps+1,"restore the primary gap through the editor command");
   var restored=editor.Doc;
   RequireMcp(restored.Cuts[1].Crop.X==.35&&restored.Cuts[2].Crop==null&&Math.Abs(restored.CropAt(1.2).X-.15)<.00001,
    "restored gap carries the preceding crop without changing the next inherited occurrence");
   var overlays=restored.VideoClips.OrderBy(v=>v.Start).ToArray();
   RequireMcp(overlays.Length==2&&overlays[0].Id==crossing.Id&&overlays[1].Id!=crossing.Id&&
    Math.Abs(overlays[0].End-.8)<.00001&&Math.Abs(overlays[1].Start-1.05)<.00001&&Math.Abs(overlays[1].SourceStart-.7875)<.00001,
    "restoring source creates a true video-overlay gap and resumes exactly the next source frame");
   string saved=Path.Combine(work,"crop-seam-restored.dogscwin"),output=Path.Combine(work,"crop-seam-restored.mp4");
   restored.Save(saved);
   var restoredCopy=EditDocument.ReadProject(saved);
   RequireMcp(restoredCopy.Cuts[1].Crop.X==.35&&restoredCopy.Cuts[2].Crop==null&&restoredCopy.VideoClips.Count==2,
    "the restored crop scopes and overlay split survive project reopening");
   StudioRenderer.Export(restoredCopy,output,90,30,(progress,message)=>{},CancellationToken.None);
   foreach(double at in new[]{.5,.9,1.2}){
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,at,160)))
    using(var bitmap=new System.Drawing.Bitmap(bytes)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(at==.9?pixel.R<45&&pixel.G<45&&pixel.B<45:pixel.R>180&&pixel.G<70&&pixel.B<70,
      "actual video overlay disappears only over the restored source gap");
    }
   }
   editor.History(false);
   RequireMcp(SameProjectJson(editor.Doc.Serialize(),beforeRestore),"one undo restores the original crops and unsplit video overlay");
   var extended=EditDocument.Deserialize(before);
   var endClip=extended.Cuts[0];
   ApplyPrimarySourceEdit(extended,endClip,endClip.Start,1,1);
   var pieces=extended.VideoClips.Where(v=>v.Id==crossing.Id||Math.Abs(v.SourceStart-.7875)<1e-8).OrderBy(v=>v.Start).ToArray();
   RequireMcp(pieces.Length==2&&Math.Abs(pieces[0].End-.8)<.00001&&Math.Abs(pieces[1].Start-1)<.00001&&endClip.Crop.X==.35,
    "lengthening only the right edge opens an overlay gap without stretching footage or changing crop");
   var shortened=EditDocument.Deserialize(before);
   var startClip=shortened.Cuts[1];
   ApplyPrimarySourceEdit(shortened,startClip,1.05,startClip.End,1);
   var moved=shortened.VideoClips.Single(v=>v.Id==overlayAfterDelete.Id);
   RequireMcp(Math.Abs(moved.Start-.8)<.00001&&Math.Abs(moved.SourceStart-.35)<.00001&&startClip.Crop==null&&
    Math.Abs(shortened.CropAt(.9).X-.15)<.00001,
    "shortening only the left edge advances overlapping video and retains the recording crop");
  }

  internal static void RunTimelineAttributesTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"timeline-attributes-results.txt");
   string work=Path.Combine(bin,"timeline-attributes-test",Guid.NewGuid().ToString("N"));
   Studio editor=null;
   var previousContext=SynchronizationContext.Current;
   SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
   try{
    Directory.CreateDirectory(work);
    editor=new Studio(Path.Combine(work,"memo.json"));
    const string sourceHtml="<b id='title'>Source</b>",targetHtml="<span id='title' style='position:absolute;inset:25%;background:blue'>Target</span>";
    var source=new HtmlMotionClip{Html=sourceHtml,Name="source",Duration=.4,SourceDuration=2,Width=.5,Opacity=.8};
    source.ElementEdits["#title"]=new Dictionary<string,object>{{"fill","#00FF00"}};
    var target=new HtmlMotionClip{Html=targetHtml,Name="target",Start=.6,Duration=.4,SourceStart=.2,SourceDuration=2,PlaybackRate=1.5};
    var audio=new AudioClip{Kind="effect",Path=Path.Combine(work,"source.wav"),Duration=.6,SourceDuration=1,Volume=.7,FadeIn=.5,FadeOut=.2};
    var targetAudio=new AudioClip{Path=Path.Combine(work,"target.wav"),Start=.7,Duration=.4,SourceStart=.1,SourceDuration=2,PlaybackRate=1.25,IsMuted=true};
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=500:duration=2 -c:a pcm_s16le "+Media.Q(audio.Path),CancellationToken.None);
    File.Copy(audio.Path,targetAudio.Path);
    var linked=audio.Copy();linked.Id=Guid.NewGuid().ToString("N");linked.Duration=source.Duration;linked.FadeIn=.2;source.AudioId=linked.Id;
    var doc=new EditDocument{Width=320,Height=180,Cuts=new List<Cut>{new Cut{Start=0,End=2,Black=true}}};
    doc.AudioClips.AddRange(new[]{audio,targetAudio,linked});doc.MotionClips.AddRange(new[]{source,target});
    editor.Doc=doc;editor.tab=ProjectAudioTab;editor.selectedProjectAudioId=audio.Id;
    int history=editor.undo.Count;
    RequireMcp(editor.CopyTimelineEffect(),"copy audio");
    editor.tab=MotionLayerTab;editor.selectedMotionLayerId=target.Id;
    RequireMcp(!editor.PasteTimelineEffect(true)&&editor.undo.Count==history,"audio properties reject HTML target");
    editor.tab=ProjectAudioTab;editor.selectedProjectAudioId=targetAudio.Id;
    string targetPath=targetAudio.Path;
    RequireMcp(editor.PasteTimelineEffect(true)&&editor.undo.Count==history+1&&targetAudio.Kind=="effect"&&targetAudio.Volume==.7&&
     targetAudio.FadeIn==.4&&targetAudio.FadeOut==.2&&targetAudio.Path==targetPath&&targetAudio.Start==.7&&
     targetAudio.Duration==.4&&targetAudio.PlaybackRate==1.25&&targetAudio.SourceStart==.1&&targetAudio.IsMuted,
     "copy audio mix attributes while retaining source, placement, rate and mute: "+
     String.Join("/",new object[]{editor.undo.Count-history,targetAudio.Kind,targetAudio.Volume,targetAudio.FadeIn,targetAudio.FadeOut,
      targetAudio.Path==targetPath,targetAudio.Start,targetAudio.Duration,targetAudio.PlaybackRate,targetAudio.SourceStart,targetAudio.IsMuted}));
    editor.tab=MotionLayerTab;editor.selectedMotionLayerId=source.Id;
    RequireMcp(editor.CopyTimelineEffect(),"copy HTML");
    editor.selectedMotionLayerId=target.Id;
    RequireMcp(editor.PasteTimelineEffect(true)&&editor.undo.Count==history+2&&target.Html==targetHtml&&target.Name=="target"&&
     target.Start==.6&&target.Duration==.4&&target.SourceStart==.2&&target.PlaybackRate==1.5&&target.Width==.5&&target.Opacity==.8&&
     Equals(Map(target.ElementEdits["#title"])["fill"],"#00FF00"),"copy HTML edits and appearance while retaining source and timing");
    string saved=Path.Combine(work,"attributes.dogscwin");doc.Save(saved);
    var reopened=EditDocument.ReadProject(saved);
    RequireMcp(reopened.AudioClips.Single(a=>a.Id==targetAudio.Id).Volume==.7&&
     Equals(Map(reopened.MotionClips.Single(m=>m.Id==target.Id).ElementEdits["#title"])["fill"],"#00FF00"),"pasted properties persist on reopening");
    editor.History(false);
    RequireMcp(editor.Doc.MotionClips.Single(m=>m.Id==target.Id).ElementEdits.Count==0,"one undo restores HTML properties");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.AudioClips.Single(a=>a.Id==targetAudio.Id).Volume==.4,"one undo restores audio properties");
    editor.tab=ProjectAudioTab;editor.selectedProjectAudioId=audio.Id;editor.position=1.8;editor.snap=false;
    RequireMcp(editor.CopyTimelineEffect()&&editor.PasteTimelineEffect(false),"standalone audio copies as a full clip");
    var audioCopy=editor.Doc.AudioClips.Single(a=>a.Id==editor.selectedProjectAudioId);
    RequireMcp(audioCopy.Id!=audio.Id&&Math.Abs(audioCopy.Start-1.4)<.0001&&audioCopy.Duration==audio.Duration&&
     audioCopy.Path==audio.Path&&audioCopy.Volume==audio.Volume,"audio paste preserves source and duration, clamps start to program end");
    editor.tab=MotionLayerTab;editor.selectedMotionLayerId=source.Id;editor.position=1.15;
    RequireMcp(editor.CopyTimelineEffect()&&editor.PasteTimelineEffect(false),"HTML copies as a full clip");
    var htmlCopy=editor.Doc.MotionClips.Single(m=>m.Id==editor.selectedMotionLayerId);
    var soundCopy=editor.Doc.AudioClips.Single(a=>a.Id==htmlCopy.AudioId);
    RequireMcp(htmlCopy.Id!=source.Id&&htmlCopy.Html==sourceHtml&&htmlCopy.Start==1.15&&htmlCopy.Duration==source.Duration&&
     soundCopy.Id!=linked.Id&&soundCopy.Start==htmlCopy.Start&&soundCopy.Duration==htmlCopy.Duration&&soundCopy.Volume==linked.Volume&&
     editor.Doc.AudioClips.Single(a=>a.Id==linked.Id).Start==source.Start,"HTML paste copies and resynchronizes an independent soundtrack");
    string duplicated=Path.Combine(work,"duplicated.dogscwin");editor.Doc.Save(duplicated);
    var duplicatedDoc=EditDocument.ReadProject(duplicated);
    RequireMcp(duplicatedDoc.MotionClips.Single(m=>m.Id==htmlCopy.Id).AudioId==soundCopy.Id&&
     duplicatedDoc.AudioClips.Any(a=>a.Id==audioCopy.Id),"full clip duplication survives reopening");
    editor.History(false);
    RequireMcp(editor.Doc.MotionClips.All(m=>m.Id!=htmlCopy.Id)&&editor.Doc.AudioClips.All(a=>a.Id!=soundCopy.Id)&&
     editor.Doc.AudioClips.Any(a=>a.Id==linked.Id),"one undo removes copied HTML and sound, retaining original");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.AudioClips.All(a=>a.Id!=audioCopy.Id),"one undo removes copied audio");
    string originalImage=Path.Combine(work,"source-image.png");
    using(var bitmap=new System.Drawing.Bitmap(12,12))
    using(var graphics=System.Drawing.Graphics.FromImage(bitmap)){
     graphics.Clear(System.Drawing.Color.Lime);
     bitmap.Save(originalImage,System.Drawing.Imaging.ImageFormat.Png);
    }
    editor.Doc.Assets.Add(new ProjectMedia{Id="clipboard-image",Kind="image",Name="clipboard",FileName="source-image.png",PortablePath=originalImage});
    var withImage=editor.Doc.MotionClips.Single(m=>m.Id==source.Id);
    Map(withImage.ElementEdits["#title"])["image"]=originalImage;
    editor.tab=MotionLayerTab;editor.selectedMotionLayerId=source.Id;
    RequireMcp(editor.CopyTimelineEffect(),"copy HTML with a project-owned image");
    var sourceProject=editor.Doc;
    var destination=new EditDocument{Width=320,Height=180,Cuts=new List<Cut>{new Cut{Start=0,End=2,Black=true}}};
    destination.MotionClips.Add(new HtmlMotionClip{Html=targetHtml,Name="destination",Duration=.4,SourceDuration=2});
    editor.Doc=destination;editor.tab=MotionLayerTab;editor.selectedMotionLayerId=destination.MotionClips[0].Id;
    RequireMcp(editor.PasteTimelineEffect(true)&&destination.Assets.Count==1&&editor.undo.Count==history+1,"paste imports the image as part of the same edit");
    var sharedPatch=Map(destination.MotionClips[0].ElementEdits["#title"]);
    string owned=(string)sharedPatch["image"];
    RequireMcp(owned!=originalImage&&File.ReadAllBytes(owned).SequenceEqual(File.ReadAllBytes(originalImage)),
     "target owns its own exact image copy");
    editor.position=.7;
    RequireMcp(editor.PasteTimelineEffect(false)&&destination.Assets.Count==1&&destination.MotionClips.Count==2&&
     Equals(Map(destination.MotionClips[1].ElementEdits["#title"])["image"],owned),"whole clip paste reuses imported image");
    string migrated=Path.Combine(work,"migrated.dogscwin");destination.Save(migrated);
    var restored=EditDocument.ReadProject(migrated);
    RequireMcp(restored.MotionClips.All(m=>RenderMotionEdits(restored,m.ElementEdits).Count==1),"both pasted images resolve after save and reopen");
    editor.History(false);editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.Assets.Count==0&&editor.Doc.MotionClips.Count==1&&
     editor.Doc.MotionClips[0].ElementEdits.Count==0&&File.Exists(originalImage),"undo removes pasted overrides and target asset, keeps original");
    string recording=Path.Combine(work,"primary-source.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=3 -i "+Media.Q(audio.Path)+
     " -map 0:v -map 1:a -c:a aac -c:v libx264 -pix_fmt yuv420p "+
     Media.Q(recording),CancellationToken.None);
    var emptyTarget=editor.Doc;
    emptyTarget.Source=recording;emptyTarget.Duration=3;
    editor.Doc=sourceProject;editor.tab=MotionLayerTab;editor.selectedMotionLayerId=withImage.Id;
    var groupSticker=OverlayClip.Image(originalImage,withImage.Start,withImage.Start+.2);
    groupSticker.X=.25;groupSticker.Animation="none";
    sourceProject.Overlays.Add(groupSticker);
    RequireMcp(editor.TogglePrimaryClipboardExtra(groupSticker.Id)&&editor.CopyTimelineEffect(),"copy HTML and sticker from source project");
    editor.Doc=emptyTarget;editor.position=.8;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1&&editor.Doc.Assets.Count==1&&
     editor.Doc.MotionClips.Count==2&&editor.Doc.Overlays.Count==1,"paste timed assets into a different project: "+editor.Find<System.Windows.Controls.TextBlock>("Status").Text);
    var imported=editor.Doc.MotionClips.Single(m=>m.Id!=emptyTarget.MotionClips[0].Id);
    string importedImage=(string)Map(imported.ElementEdits["#title"])["image"];
    RequireMcp(importedImage!=originalImage&&File.ReadAllBytes(importedImage).SequenceEqual(File.ReadAllBytes(originalImage))&&
     Math.Abs(imported.Start-editor.Doc.Overlays[0].Start)<.0001,"copied group keeps its offsets and a target-owned image");
    string crossFile=Path.Combine(work,"cross-project-group.dogscwin");editor.Doc.Save(crossFile);
    var crossGroup=EditDocument.ReadProject(crossFile);
    RequireMcp(RenderMotionEdits(crossGroup,crossGroup.MotionClips.Single(m=>m.Id==imported.Id).ElementEdits).Count==1,
     "target image resolves after reopening the group");
    string crossMp4=Path.Combine(work,"cross-project-group.mp4");
    StudioRenderer.Export(crossGroup,crossMp4,180,30,(progress,message)=>{},CancellationToken.None);
    double frameTime=imported.Start+.1;
    var fullFrame=StudioMedia.Frame(crossMp4,frameTime,160);
    var withoutHtml=EditDocument.ReadProject(crossFile);
    withoutHtml.MotionClips.RemoveAll(m=>m.Id==imported.Id);
    string withoutHtmlMp4=Path.Combine(work,"cross-project-without-html.mp4");
    StudioRenderer.Export(withoutHtml,withoutHtmlMp4,180,30,(progress,message)=>{},CancellationToken.None);
    RequireMcp(!fullFrame.SequenceEqual(StudioMedia.Frame(withoutHtmlMp4,frameTime,160)),
     "pasted HTML changes the exported pixels");
    crossGroup.Overlays.Clear();
    string withoutStickerMp4=Path.Combine(work,"cross-project-without-sticker.mp4");
    StudioRenderer.Export(crossGroup,withoutStickerMp4,180,30,(progress,message)=>{},CancellationToken.None);
    RequireMcp(!fullFrame.SequenceEqual(StudioMedia.Frame(withoutStickerMp4,frameTime,160)),
     "pasted sticker changes the exported pixels");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.Assets.Count==0&&editor.Doc.Overlays.Count==0&&File.Exists(originalImage),
     "one undo removes cross-project effects and preserves source image");
    var primary=StudioMedia.Import(recording);
    primary.Cuts=new List<Cut>{new Cut{Start=0,End=.5},new Cut{Start=.7,End=1.2},new Cut{Start=1.4,End=1.8,Speed=2}};
    primary.Subtitles.Add(new SubtitleCue{Text="later",Start=.6,End=.8});
    editor.Doc=primary;
    string beforeJunction=editor.Doc.Serialize();
    RequireMcp(editor.ApplyPrimaryJunction(1)&&editor.undo.Count==history+1&&editor.Doc.Cuts.Count==4&&
     Math.Abs(editor.Doc.Cuts[1].Start-.5)<.0001&&Math.Abs(editor.Doc.Cuts[1].End-.7)<.0001&&
     Math.Abs(editor.Doc.Subtitles.Single().Start-.8)<.0001,"restoring a source gap ripples later timed tracks");
    editor.Doc.Cuts[1].Speed=2;
    RequireMcp(PrimaryJunctionAction(editor.Doc,1)==null,"different playback rates cannot merge");
    editor.Doc.Cuts[1].Speed=1;
    RequireMcp(editor.ApplyPrimaryJunction(1)&&editor.Doc.Cuts.Count==3&&Math.Abs(editor.Doc.Cuts[0].End-.7)<.0001&&
     Math.Abs(editor.Doc.Subtitles.Single().Start-.8)<.0001,"merging a contiguous seam preserves output timing");
    editor.History(false);editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeJunction,editor.Doc.Serialize()),"both junction edits undo separately");
    editor.Doc=EditDocument.Deserialize(beforeJunction);
    editor.Doc.Cuts[0].Start=.1;
    editor.Doc.Cuts[0].Crop=new CanvasCrop{X=.1,Width=.9};
    string beforeEdgeRestore=editor.Doc.Serialize();
    RequireMcp(editor.ApplyPrimaryJunction(0)&&editor.Doc.Cuts[0].Start==0&&
     Math.Abs(editor.Doc.Cuts[0].End-.1)<.0001&&editor.Doc.Cuts[0].Crop.X==.1&&
     Math.Abs(editor.Doc.Subtitles.Single().Start-.7)<.0001,"restore opening source and ripple following tracks");
    RequireMcp(editor.ApplyPrimaryJunction(editor.Doc.Cuts.Count)&&editor.Doc.Cuts.Last().End==primary.Duration&&
     editor.Doc.Cuts.Last().Speed==1&&Math.Abs(editor.Doc.Subtitles.Single().Start-.7)<.0001,
     "restore ending source without moving existing timed tracks");
    RequireMcp(PrimaryJunctionAction(editor.Doc,0)==null&&PrimaryJunctionAction(editor.Doc,editor.Doc.Cuts.Count)==null,
     "source edges cannot be restored twice");
    editor.History(false);editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeEdgeRestore,editor.Doc.Serialize()),"both source edges undo separately");
    VerifyCropSeamsAndOverlaySource(editor,recording,work,audio.Path);
    editor.Doc=primary;editor.tab="画面";editor.selectedCut=2;
    editor.selectedZoom=editor.selectedOverlay=editor.selectedScreen=-1;
    editor.selectedPrimaryIds.Clear();editor.selectedPrimaryIds.UnionWith(new[]{primary.Cuts[0].Id,primary.Cuts[2].Id});
    string primaryBefore=primary.Serialize();
    RequireMcp(editor.CopyTimelineEffect(),"copy non-contiguous primary selection");
    editor.position=.02;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history&&editor.Doc.Serialize()==primaryBefore,
     "refuse invalid insertion edge without mutation");
    editor.position=.25;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1,"paste primary group in one step");
    var placed=editor.CurrentPrimarySelection().ToArray();
    RequireMcp(placed.Length==2&&editor.Doc.Cuts.Count==6&&editor.Doc.Cuts[1].Id==placed[0]&&editor.Doc.Cuts[2].Id==placed[1]&&
     editor.Doc.Cuts[1].Start==0&&editor.Doc.Cuts[1].End==.5&&editor.Doc.Cuts[2].Start==1.4&&editor.Doc.Cuts[2].Speed==2&&
     Math.Abs(editor.Doc.Subtitles.Single().Start-1.3)<.0001,"copies selected source ranges in order and shifts later timing");
    string grouped=Path.Combine(work,"primary-group.dogscwin");editor.Doc.Save(grouped);
    RequireMcp(EditDocument.ReadProject(grouped).Cuts.Select(c=>c.Id).SequenceEqual(editor.Doc.Cuts.Select(c=>c.Id)),"primary paste survives reopen");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),primaryBefore),"one undo removes both copied cuts and restores timing");
    var cue=editor.Doc.Subtitles.Single();cue.Secondary="译文";
    editor.ChooseSubtitle(cue,false);editor.snap=true;
    string subtitleBefore=editor.Doc.Serialize();
    RequireMcp(editor.CopyTimelineEffect(),"copy bilingual subtitle");
    editor.position=.67;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history&&editor.Doc.Serialize()==subtitleBefore,
     "overlapping subtitle paste rejected without mutation");
    editor.position=.805;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1,"paste subtitle right after existing one");
    var pastedCue=editor.Doc.Subtitles.Last();
    RequireMcp(pastedCue.Id!=cue.Id&&pastedCue.Start==cue.End&&Math.Abs(pastedCue.End-pastedCue.Start-(cue.End-cue.Start))<.0001&&
     pastedCue.Text==cue.Text&&pastedCue.Secondary=="译文"&&editor.ActiveSubtitle==pastedCue,"subtitle paste preserves both languages and duration");
    string subtitleFile=Path.Combine(work,"subtitle-copy.dogscwin");editor.Doc.Save(subtitleFile);
    RequireMcp(EditDocument.ReadProject(subtitleFile).Subtitles.Single(c=>c.Id==pastedCue.Id).Secondary=="译文","subtitle paste survives reopen");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),subtitleBefore),"one undo restores pre-paste subtitles");
    editor.tab="画面";editor.selectedCut=2;
    editor.selectedPrimaryIds.Clear();
    editor.selectedPrimaryIds.UnionWith(new[]{editor.Doc.Cuts[0].Id,editor.Doc.Cuts[2].Id});
    var contextCue=editor.Doc.Subtitles.Single();
    bool priorClipboardLanguage=EditorLanguage.English;
    try{
     foreach(bool english in new[]{true,false}){
      EditorLanguage.English=english;
      var localized=editor.BuildTimelineClipboardMenu(editor.timeline,contextCue.Id,.25);
      string[] expected=english?new[]{"Copy Clip","Paste Clip","Paste Attributes","Split at Playhead","Add Subtitle at Playhead",
       "Insert Black at Playhead","Organize Tracks","Show All Tracks"}:new[]{"复制片段","粘贴片段","粘贴属性","在播放头分割",
       "在播放头添加字幕","在播放头插入黑场","整理轨道","显示全部轨道"};
      RequireMcp(localized.Items.OfType<System.Windows.Controls.MenuItem>().Select(item=>(string)item.Header)
       .SequenceEqual(expected),"timeline clipboard menu matches the selected language");
     }
    }finally{EditorLanguage.English=priorClipboardLanguage;}
    var copyMenu=editor.BuildTimelineClipboardMenu(editor.timeline,contextCue.Id,.25);
    var copyItem=copyMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(command=>command.InputGestureText=="Ctrl+C");
    RequireMcp(copyItem.IsEnabled,"context menu can copy the clicked unselected subtitle");
    copyItem.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    var pasteMenu=editor.BuildTimelineClipboardMenu(editor.timeline,null,.25);
    var pasteCommands=pasteMenu.Items.OfType<System.Windows.Controls.MenuItem>();
    var pasteItem=pasteCommands.Single(command=>command.InputGestureText=="Ctrl+V");
    RequireMcp(pasteItem.IsEnabled&&!pasteCommands.Single(command=>command.InputGestureText=="Ctrl+Shift+V").IsEnabled,
     "blank timeline offers whole clip paste only");
    editor.position=0;
    pasteItem.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    RequireMcp(editor.undo.Count==history+1&&editor.Doc.Subtitles.Any(c=>c.Id!=contextCue.Id&&Math.Abs(c.Start-.25)<.02),
     "context paste uses the captured timeline coordinate instead of the playhead");
    editor.History(false);
    RequireMcp(SameProjectJson(editor.Doc.Serialize(),subtitleBefore),"one undo restores context paste");
    editor.tab="画面";editor.selectedCut=2;
    editor.selectedPrimaryIds.Clear();
    editor.selectedPrimaryIds.UnionWith(new[]{editor.Doc.Cuts[0].Id,editor.Doc.Cuts[2].Id});
    var mixedCue=editor.Doc.Subtitles.Single();
    RequireMcp(editor.TogglePrimaryClipboardExtra(mixedCue.Id)&&editor.primaryClipboardExtras.Contains(mixedCue.Id)&&
     editor.CopyTimelineEffect(),"add a subtitle to a non-contiguous main selection");
    editor.position=.58;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),subtitleBefore),
     "mixed paste with subtitle conflict does not leave inserted primary segments");
    editor.position=.25;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1,"insert mixed primary and subtitle group");
    string[] mixedIds=editor.CurrentPrimarySelection().ToArray();
    var mixedStarts=editor.Doc.Cuts.Select((c,i)=>new{c.Id,Time=editor.Doc.Cuts.Take(i).Sum(part=>part.Length)})
     .Where(x=>mixedIds.Contains(x.Id)).Select(x=>x.Time).ToArray();
    var newMixedCue=editor.Doc.Subtitles.Single(c=>editor.primaryClipboardExtras.Contains(c.Id));
    RequireMcp(mixedStarts.Length==2&&Math.Abs(mixedStarts[0]-.25)<.0001&&Math.Abs(mixedStarts[1]-1.25)<.0001&&
     Math.Abs(newMixedCue.Start-.85)<.0001&&newMixedCue.Id!=mixedCue.Id&&newMixedCue.Secondary=="译文",
     "mixed clipboard preserves original relative timing instead of packing primary gaps");
    string mixedFile=Path.Combine(work,"mixed-clipboard.dogscwin");editor.Doc.Save(mixedFile);
    var mixedReopened=EditDocument.ReadProject(mixedFile);
    RequireMcp(mixedReopened.Subtitles.Any(c=>c.Id==newMixedCue.Id),"mixed copy survives reopen");
    string mixedExport=Path.Combine(work,"mixed-clipboard.mp4");
    StudioRenderer.Export(mixedReopened,mixedExport,180,30,(progress,message)=>{},CancellationToken.None);
    RequireMcp(Math.Abs(StudioMedia.Import(mixedExport).Duration-mixedReopened.Length)<.08,
     "export duration includes pasted main clips");
    string captionFrames=Path.Combine(work,"pasted-caption.rgb");
    StudioMedia.Run("-v error -n -i "+Media.Q(mixedExport)+
     " -vf \"select=eq(n\\,17)+eq(n\\,28),scale=160:90,format=rgb24\" -fps_mode passthrough -an -f rawvideo "+Media.Q(captionFrames),
     CancellationToken.None);
    byte[] rendered=File.ReadAllBytes(captionFrames);
    int frameBytes=160*90*3;
    RequireMcp(rendered.Length==2*frameBytes&&Enumerable.Range(0,frameBytes)
     .Count(i=>rendered[i+frameBytes]-rendered[i]>80)>10,"pasted subtitle is rendered in the exported MP4");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),subtitleBefore),"one undo removes mixed group");
    string mixedAudioPath=Path.Combine(work,"mixed-tone.wav"),mixedVideoPath=Path.Combine(work,"mixed-red.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=1300:duration=2 -c:a pcm_s16le "+Media.Q(mixedAudioPath),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=3 -c:v libx264 -pix_fmt yuv420p "+
     Media.Q(mixedVideoPath),CancellationToken.None);
    var mixedAudio=new AudioClip{Path=mixedAudioPath,Name="mixed audio",Start=.15,Duration=.25,SourceDuration=2};
    var mixedHtml=new HtmlMotionClip{Html=sourceHtml,Name="mixed HTML",Start=.3,Duration=.25,SourceDuration=2};
    var mixedVideo=new VideoClip{Path=mixedVideoPath,Name="mixed video",SourceWidth=160,SourceHeight=90,SourceDuration=3,Start=.45,Duration=.25};
    editor.Doc.AudioClips.Add(mixedAudio);editor.Doc.MotionClips.Add(mixedHtml);editor.Doc.VideoClips.Add(mixedVideo);
    editor.tab="画面";editor.selectedCut=0;editor.selectedPrimaryIds.Clear();editor.primaryClipboardExtras.Clear();
    foreach(var id in new[]{mixedAudio.Id,mixedHtml.Id,mixedVideo.Id})
     RequireMcp(editor.TogglePrimaryClipboardExtra(id),"add timed track to main selection");
    RequireMcp(editor.CopyTimelineEffect(),"copy primary and three timed tracks");
    editor.position=.25;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1&&
     Math.Abs(editor.Doc.AudioClips.Single(a=>a.Id!=mixedAudio.Id).Start-.4)<.0001&&
     Math.Abs(editor.Doc.MotionClips.Single(m=>m.Id!=mixedHtml.Id).Start-.55)<.0001&&
     Math.Abs(editor.Doc.VideoClips.Single(v=>v.Id!=mixedVideo.Id).Start-.7)<.0001,"three mixed tracks preserve common offsets");
    string extraFile=Path.Combine(work,"mixed-extra-tracks.dogscwin");editor.Doc.Save(extraFile);
    var extraReopened=EditDocument.ReadProject(extraFile);
    RequireMcp(extraReopened.AudioClips.Count==2&&extraReopened.VideoClips.Count==2&&extraReopened.MotionClips.Count==2,"mixed extra tracks survive reopen");
    string extraExport=Path.Combine(work,"mixed-extra-tracks.mp4");
    StudioRenderer.Export(extraReopened,extraExport,180,30,(progress,message)=>{},CancellationToken.None);
    byte[] extraPcm=DecodeSystemAudio(extraExport);
    RequireMcp(SystemTone(extraPcm,.48,1300)>.01&&SystemTone(extraPcm,1.03,1300)<.003,
     "pasted independent audio is audible only within its intended range");
    using(var activeStream=new MemoryStream(StudioMedia.Frame(extraExport,.86,160)))
    using(var inactiveStream=new MemoryStream(StudioMedia.Frame(extraExport,1.32,160)))
    using(var activeFrame=new System.Drawing.Bitmap(activeStream))
    using(var inactiveFrame=new System.Drawing.Bitmap(inactiveStream)){
     var activePixel=activeFrame.GetPixel(activeFrame.Width/2,activeFrame.Height/2);
     var inactivePixel=inactiveFrame.GetPixel(inactiveFrame.Width/2,inactiveFrame.Height/2);
     RequireMcp(activePixel.R-activePixel.G>100&&inactivePixel.R-inactivePixel.G<30,
      "pasted video is visible at its timeline position and ends before the comparison frame");
    }
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.AudioClips.Count==1&&editor.Doc.VideoClips.Count==1&&
     editor.Doc.MotionClips.Count==1,"one undo restores original mixed tracks");
    editor.Doc.AudioClips.Clear();editor.Doc.VideoClips.Clear();editor.Doc.MotionClips.Clear();
    string motionSource=Path.Combine(work,"motion-grid.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i testsrc2=s=160x90:r=30:d=3 -c:v libx264 -pix_fmt yuv420p "+
     Media.Q(motionSource),CancellationToken.None);
    editor.Doc.Source=motionSource;editor.Doc.Audio=false;
    var cameraTrack=new VideoClip{Path=mixedVideoPath,Name="test camera",IsCamera=true,FollowsRecording=true,
     SourceWidth=160,SourceHeight=90,SourceDuration=3,Duration=editor.Doc.Length,X=.15,Y=.8,Width=.25};
    editor.Doc.VideoClips.Add(cameraTrack);
    string motionGroup=Guid.NewGuid().ToString("N");
    var screenMove=new ScreenMotionClip{Start=.1,End=.3,Transition=.02,Return=.02,GroupId=motionGroup};
    var cameraMove=new CameraMove{Start=.1,End=.3,Enter=.02,Exit=.02,X=.8,Y=.22,Width=.3,GroupId=motionGroup};
    var zoom=new Zoom{Start=.1,End=.3,Scale=1.5,Transition=.02};
    var blur=new OverlayClip{Start=.1,End=.3};
    var sticker=OverlayClip.Image(originalImage,.1,.3);
    editor.Doc.ScreenMotions.Add(screenMove);editor.Doc.CameraMoves.Add(cameraMove);editor.Doc.Zooms.Add(zoom);
    editor.Doc.Overlays.AddRange(new[]{blur,sticker});
    editor.tab="画面";editor.selectedCut=0;editor.selectedPrimaryIds.Clear();editor.primaryClipboardExtras.Clear();
    foreach(string effectId in new[]{screenMove.Id,cameraMove.Id,zoom.Id,blur.Id,sticker.Id})
     RequireMcp(editor.TogglePrimaryClipboardExtra(effectId),"add an effect to main selection");
    var fittedZoom=FitDraggedZoom(editor.Doc,.61,.31);
    RequireMcp(fittedZoom!=null&&Math.Abs(fittedZoom.Start-.3)<.0001&&Math.Abs(fittedZoom.End-.6)<.0001&&
     fittedZoom.ReturnAfterEnd,"zoom creation fits a backward drag against the preceding return window");
    var crampedZoom=FitDraggedZoom(editor.Doc,editor.Doc.Length+.01,editor.Doc.Length+.04);
    RequireMcp(crampedZoom!=null&&crampedZoom.End<=editor.Doc.Length&&crampedZoom.End-crampedZoom.Start>=.0799,
     "zoom creation preserves a minimum range at the program edge");
    var fittedScreen=FitDraggedScreenMotion(editor.Doc,.61,.31);
    RequireMcp(fittedScreen!=null&&Math.Abs(fittedScreen.Start-.3)<.0001&&Math.Abs(fittedScreen.End-.6)<.0001&&
     fittedScreen.PostRoll&&fittedScreen.Target.Scale==1.2&&fittedScreen.Transition<=.3001,"screen creation fits the reverse drag and default transition");
    var probeScreen=new ScreenMotionClip(){Start=.4,End=.5};
    editor.Doc.ScreenMotions.Add(probeScreen);
    RequireMcp(FitDraggedScreenMotion(editor.Doc,.33,.39)==null,"screen creation rejects gaps below the Mac minimum");
    editor.Doc.ScreenMotions.Remove(probeScreen);
    editor.timelineZoomTrackVisible=editor.timelineScreenTrackVisible=editor.timelineCameraTrackVisible=false;
    editor.timelineEffectsVisible=editor.timelineLayersVisible=false;
    editor.layersFolded=editor.effectsFolded=true;
    editor.DrawTimeline();
    string beforeEffects=editor.Doc.Serialize();
    RequireMcp(editor.CopyTimelineEffect(),"copy primary and effects together");
    editor.position=.2;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),beforeEffects),
     "overlap of an exclusive effect rejects entire group");
    RequireMcp(!editor.timelineZoomTrackVisible&&!editor.timelineScreenTrackVisible&&!editor.timelineCameraTrackVisible&&
     !editor.timelineEffectsVisible&&!editor.timelineLayersVisible&&editor.layersFolded&&editor.effectsFolded,
     "rejected group paste leaves track visibility intact");
    editor.position=editor.Doc.Length;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1&&editor.Doc.Zooms.Count==2&&editor.Doc.Overlays.Count==4,
     "paste primary, zoom, blur and sticker as a group");
    RequireMcp(editor.timelineZoomTrackVisible&&editor.timelineScreenTrackVisible&&editor.timelineCameraTrackVisible&&
     editor.timelineEffectsVisible&&editor.timelineLayersVisible&&!editor.layersFolded&&!editor.effectsFolded&&editor.showAllVisualLayers,
     "successful group paste reveals only affected tracks and unfolds both groups");
    var screenCopy=editor.Doc.ScreenMotions.Single(m=>m.Id!=screenMove.Id);
    var cameraCopy=editor.Doc.CameraMoves.Single(m=>m.Id!=cameraMove.Id);
    RequireMcp(screenCopy.GroupId!=null&&screenCopy.GroupId==cameraCopy.GroupId&&screenCopy.GroupId!=motionGroup&&
     Math.Abs(screenCopy.Start-1.3)<.0001&&screenCopy.Start==cameraCopy.Start,"copied effect pair shares a fresh group and retains offsets");
    string effectsFile=Path.Combine(work,"mixed-effects.dogscwin");editor.Doc.Save(effectsFile);
    var effectsReopened=EditDocument.ReadProject(effectsFile);
    RequireMcp(effectsReopened.ScreenMotions.Any(m=>m.GroupId==screenCopy.GroupId)&&
     effectsReopened.CameraMoves.Any(m=>m.GroupId==screenCopy.GroupId),"paired clipboard effects survive reopen");
    string effectsMp4=Path.Combine(work,"mixed-effects.mp4");
    StudioRenderer.Export(effectsReopened,effectsMp4,180,30,(progress,message)=>{},CancellationToken.None,
     rangeStart:1.3,rangeEnd:1.5);
    byte[] effectFrame=StudioMedia.Frame(effectsMp4,.1,160);
    foreach(string omitted in new[]{"zoom","screen","camera"}){
     var comparison=EditDocument.ReadProject(effectsFile);
     if(omitted=="zoom")comparison.Zooms.RemoveAll(z=>z.Id!=zoom.Id);
     else if(omitted=="screen")comparison.ScreenMotions.RemoveAll(m=>m.Id==screenCopy.Id);
     else comparison.CameraMoves.RemoveAll(m=>m.Id==cameraCopy.Id);
     string comparisonMp4=Path.Combine(work,"mixed-effects-without-"+omitted+".mp4");
     StudioRenderer.Export(comparison,comparisonMp4,180,30,(progress,message)=>{},CancellationToken.None,
      rangeStart:1.3,rangeEnd:1.5);
     RequireMcp(!effectFrame.SequenceEqual(StudioMedia.Frame(comparisonMp4,.1,160)),
      "pasted "+omitted+" contributes to the exported frame");
    }
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),beforeEffects),"one undo removes pasted effects and primary");
    editor.tab="运镜";editor.selectedZoom=0;
    RequireMcp(editor.TogglePrimaryClipboardExtra(blur.Id)&&editor.primaryClipboardExtras.Contains(zoom.Id)&&
     editor.CopyTimelineEffect(),"start a mixed clipboard selection from the zoom track");
    editor.position=.75;
    int cutCount=editor.Doc.Cuts.Count;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1&&editor.Doc.Cuts.Count==cutCount&&
     editor.Doc.Zooms.Count==2&&editor.Doc.Overlays.Count==3,"paste timed effects without inserting a primary clip");
    var timedZoom=editor.Doc.Zooms.Single(z=>z.Id!=zoom.Id);
    var timedBlur=editor.Doc.Overlays.Single(o=>o.Id!=blur.Id&&o.Id!=sticker.Id);
    RequireMcp(Math.Abs(timedZoom.Start-.75)<.0001&&timedZoom.Start==timedBlur.Start,"timed group keeps relative positions");
    string timedFile=Path.Combine(work,"timed-clipboard.dogscwin");editor.Doc.Save(timedFile);
    RequireMcp(EditDocument.ReadProject(timedFile).Overlays.Any(o=>o.Id==timedBlur.Id),"timed group survives reopen");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),beforeEffects),"one undo restores timed group");
    var draggedCamera=FitDraggedCameraMove(editor.Doc,.61,.31);
    RequireMcp(draggedCamera!=null&&Math.Abs(draggedCamera.Start-.3)<.0001&&Math.Abs(draggedCamera.End-.6)<.0001&&
     Math.Abs(draggedCamera.Width-.3125)<.0001&&draggedCamera.MacTiming&&draggedCamera.Layout=="roundedRectangle",
     "camera creation uses the fitted interval and inherited layout with Mac enlargement");
    editor.AddManualZoom(fittedZoom);
    editor.AddScreenMotion(fittedScreen);
    editor.AddCameraMove(draggedCamera);
    RequireMcp(editor.undo.Count==history+3&&editor.Doc.Zooms.Count==2&&editor.Doc.ScreenMotions.Count==2&&
     editor.Doc.CameraMoves.Count==2,"each creation commits one edit");
    string createdMotionPath=Path.Combine(work,"created-motion-lanes.dogscwin");
    editor.Doc.Save(createdMotionPath);
    var createdMotion=EditDocument.ReadProject(createdMotionPath);
    RequireMcp(createdMotion.Zooms.Any(z=>z.Id==fittedZoom.Id&&z.ReturnAfterEnd)&&
     createdMotion.ScreenMotions.Any(m=>m.Id==fittedScreen.Id&&m.PostRoll)&&
     createdMotion.CameraMoves.Any(m=>m.Id==draggedCamera.Id&&m.MacTiming),
     "all newly created motion lanes retain their timing models on reopen");
    editor.History(false);editor.History(false);editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),beforeEffects),"creation undoes once per motion");
    string syncMedia=Path.Combine(work,"sync-red-green.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=100:d=1.2 "+
     "-f lavfi -i color=c=lime:s=160x90:r=100:d=1.9 -filter_complex [0:v][1:v]concat=n=2:v=1:a=0 "+
     "-c:v libx264 -pix_fmt yuv420p "+Media.Q(syncMedia),CancellationToken.None);
    var syncCamera=editor.Doc.VideoClips.Single(v=>v.IsCamera);
    syncCamera.Path=syncMedia;syncCamera.X=.65;syncCamera.Y=.58;
    syncCamera.RecordingSyncAnchors=new List<RecordingSyncAnchor>{
     new RecordingSyncAnchor{Time=.7,Offset=.1},new RecordingSyncAnchor{Time=1.2,Offset=.3}};
    var audition=CameraSyncAuditionRange(.5,3);
    var edgeAudition=CameraSyncAuditionRange(.1,1);
    RequireMcp(Math.Abs(audition.Start-.15)<1e-8&&audition.End==1.75&&edgeAudition.Start==0&&edgeAudition.End==1,
     "camera sync audition uses the Mac window and stays within the timeline");
    string beforeSync=editor.Doc.Serialize();
    RequireMcp(editor.AddCameraSyncAnchor(.75)&&editor.undo.Count==history+1,"camera synchronization insertion is one edit");
    var syncAnchors=editor.Doc.VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors;
    RequireMcp(syncAnchors.Count==3&&Math.Abs(syncAnchors[1].Time-.95)<.0001&&Math.Abs(syncAnchors[1].Offset-.2)<.0001&&
     !editor.AddCameraSyncAnchor(.75)&&editor.undo.Count==history+1,"sync insertion maps through the edit and preserves the correction curve");
    var originalSync=EditDocument.Deserialize(editor.Doc.Serialize());
    var syncMenu=editor.CameraSyncMenu(editor.timeline,editor.Doc.VideoClips.Single(v=>v.IsCamera),.75);
    var advance=(System.Windows.Controls.MenuItem)syncMenu.Items[1];
    RequireMcp(((string)advance.Header).Contains("40 ms"),"camera sync menu uses the Mac adjustment floor");
    advance.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    RequireMcp(editor.undo.Count==history+2&&Math.Abs(editor.Doc.VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors[1].Offset-.24)<.0001,
     "advancing camera updates the anchor without moving source time");
    string syncPath=Path.Combine(work,"camera-sync-point.dogscwin");editor.Doc.Save(syncPath);
    RequireMcp(Math.Abs(EditDocument.ReadProject(syncPath).VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors[1].Offset-.24)<.0001,
     "edited camera sync offset survives reopening");
    string syncBeforeMp4=Path.Combine(work,"camera-sync-before.mp4");
    string syncAfterMp4=Path.Combine(work,"camera-sync-after.mp4");
    StudioRenderer.Export(originalSync,syncBeforeMp4,90,30,(_,message)=>{},CancellationToken.None,rangeStart:.75,rangeEnd:1.02);
    StudioRenderer.Export(EditDocument.ReadProject(syncPath),syncAfterMp4,90,30,(_,message)=>{},CancellationToken.None,
     rangeStart:.75,rangeEnd:1.02);
    using(var beforeFrame=new MemoryStream(StudioMedia.Frame(syncBeforeMp4,0,160)))
    using(var afterFrame=new MemoryStream(StudioMedia.Frame(syncAfterMp4,0,160)))
    using(var beforeBitmap=new System.Drawing.Bitmap(beforeFrame))
    using(var afterBitmap=new System.Drawing.Bitmap(afterFrame)){
     RequireMcp(IsImportedCameraColor(beforeBitmap.GetPixel(104,52),'r')&&
      IsImportedCameraColor(afterBitmap.GetPixel(104,52),'g'),"camera offset edit changes the source frame of the actual exported MP4");
    }
    var deleteSync=(System.Windows.Controls.MenuItem)syncMenu.Items[3];
    deleteSync.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    RequireMcp(editor.undo.Count==history+3&&editor.Doc.VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors.Count==2,
     "deleting a camera sync anchor removes only the selected point");
    editor.History(false);
    RequireMcp(editor.Doc.VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors.Count==3,"one undo restores deleted camera sync point");
    editor.History(false);editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(editor.Doc.Serialize(),beforeSync),"camera sync edits undo independently");
    RequireMcp(editor.AddCameraSyncAnchor(.75)&&editor.EditCameraSyncAnchor(.75,.03,.8),"move a sync point in output time and offset");
    var movedSync=editor.Doc.VideoClips.Single(v=>v.IsCamera).RecordingSyncAnchors[1];
    RequireMcp(Math.Abs(movedSync.Time-1)<.0001&&Math.Abs(movedSync.Offset-.23)<.0001&&
     !editor.EditCameraSyncAnchor(.8,0,.5)&&editor.undo.Count==history+2,"sync drag maps source time and rejects another anchor");
    editor.History(false);editor.History(false);
    RequireMcp(SameProjectJson(editor.Doc.Serialize(),beforeSync),"sync drag and insertion undo separately");
    editor.ChooseSubtitle(editor.Doc.Subtitles.Single(),false);
    editor.SelectPrimaryFromTimeline(0,System.Windows.Input.ModifierKeys.Control,0);
    var reverseGroup=editor.SelectedTimelineEffect();
    RequireMcp(reverseGroup.Primary.Length==1&&reverseGroup.PrimarySubtitles.Length==1,"start with a subtitle and Ctrl-select a main clip");
    editor.Doc.VideoClips.Clear();editor.Doc.ScreenMotions.Clear();editor.Doc.CameraMoves.Clear();editor.Doc.Zooms.Clear();editor.Doc.Overlays.Clear();
    var overlay=new VideoClip{Path=recording,Name="source overlay",SourceWidth=160,SourceHeight=90,SourceDuration=3,
     HasAudio=true,Start=.1,Duration=.3,SourceStart=.2,PlaybackRate=1.5,Width=.37,Opacity=.61,MaskCornerRadius=.2};
    editor.Doc.VideoClips.Add(overlay);
    string audioId=DetachOverlayAudio(editor.Doc,overlay);
    var sourceSound=editor.Doc.AudioClips.Single(a=>a.Id==audioId);
    sourceSound.Start+=.05;
    editor.SelectVideoLayer(overlay.Id,overlay.Start);
    RequireMcp(editor.CopyTimelineEffect()&&!editor.PasteTimelineEffect(true),"copy video clip; no unsupported attributes paste");
    editor.position=.7;editor.snap=false;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+1,"copy video and independent audio in a single step");
    var overlayCopy=editor.SelectedVideoLayer;
    var overlayCopySound=editor.Doc.AudioClips.Single(a=>a.DetachedVideoGroup==overlayCopy.DetachedAudioGroup);
    RequireMcp(overlayCopy.Id!=overlay.Id&&overlayCopy.Path==overlay.Path&&overlayCopy.SourceStart==.2&&overlayCopy.Duration==.3&&
     overlayCopy.PlaybackRate==1.5&&overlayCopy.Width==.37&&overlayCopy.Opacity==.61&&overlayCopy.MaskCornerRadius==.2&&
     overlayCopy.DetachedAudioGroup!=overlay.DetachedAudioGroup&&overlayCopySound.Id!=sourceSound.Id&&
     Math.Abs(overlayCopySound.Start-overlayCopy.Start-(sourceSound.Start-overlay.Start))<.0001,"copy keeps image settings and relative sound timing");
    string videoFile=Path.Combine(work,"overlay-copy.dogscwin");editor.Doc.Save(videoFile);
    var overlayReopened=EditDocument.ReadProject(videoFile);
    RequireMcp(overlayReopened.VideoClips.Count==2&&overlayReopened.AudioClips.Count==2&&
     overlayReopened.VideoClips.Single(v=>v.Id==overlayCopy.Id).DetachedAudioGroup==overlayCopySound.DetachedVideoGroup,"copied video sound remains linked after reopen");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&editor.Doc.VideoClips.Single().Id==overlay.Id&&editor.Doc.AudioClips.Single().Id==audioId,
     "one undo removes copied video and copied audio without touching originals");
    string beforeVideoSplit=editor.Doc.Serialize();
    editor.SelectVideoLayer(overlay.Id,.105);editor.Split();
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeVideoSplit,editor.Doc.Serialize()),"video edge split is rejected");
    editor.position=.2;editor.Split();
    var videoTail=editor.SelectedVideoLayer;
    RequireMcp(videoTail!=null&&videoTail.Id!=overlay.Id&&Math.Abs(videoTail.SourceStart-.35)<.0001&&
     Math.Abs(videoTail.Start-.2)<.0001&&Math.Abs(videoTail.Duration-.2)<.0001&&
     videoTail.DetachedAudioGroup==overlay.DetachedAudioGroup&&editor.Doc.AudioClips.Single().Id==audioId&&
     editor.undo.Count==history+1,"video split keeps its source phase, layer order and independent sound");
    string splitVideoPath=Path.Combine(work,"split-video.dogscwin");editor.Doc.Save(splitVideoPath);
    var splitVideoReopened=EditDocument.ReadProject(splitVideoPath);
    RequireMcp(splitVideoReopened.VideoClips.Last().Id==videoTail.Id&&
     splitVideoReopened.AudioClips.Single().DetachedVideoGroup==videoTail.DetachedAudioGroup,
     "video split and shared detached soundtrack survive reopen");
    string afterVideoSplit=editor.Doc.Serialize();
    RequireMcp(editor.TogglePrimaryClipboardExtra(overlay.Id)&&editor.CopyTimelineEffect(),"copy both halves of the split overlay");
    editor.position=.65;
    RequireMcp(editor.PasteTimelineEffect(false)&&editor.undo.Count==history+2,"paste split overlay as a group");
    var pastedHalves=editor.Doc.VideoClips.Where(v=>v.Id!=overlay.Id&&v.Id!=videoTail.Id).ToArray();
    var pastedSound=editor.Doc.AudioClips.Single(a=>a.Id!=audioId);
    RequireMcp(pastedHalves.Length==2&&pastedHalves.All(v=>v.DetachedAudioGroup==pastedSound.DetachedVideoGroup)&&
     pastedSound.DetachedVideoGroup!=overlay.DetachedAudioGroup&&Math.Abs(pastedSound.Start-.7)<.0001,
     "both pasted halves share one distinct copy of the detached soundtrack");
    editor.History(false);
    RequireMcp(editor.undo.Count==history+1&&SameProjectJson(afterVideoSplit,editor.Doc.Serialize()),
     "one undo removes both pasted halves and the one copied soundtrack");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeVideoSplit,editor.Doc.Serialize()),"split video is a single undo");
    var splitMotion=new HtmlMotionClip{AssetId=Guid.NewGuid().ToString("N"),Html=sourceHtml,Name="split motion",Start=.2,Duration=.4,
     SourceStart=.1,SourceDuration=2,PlaybackRate=1.5};
    var splitSound=audio.Copy();splitSound.Id=Guid.NewGuid().ToString("N");
    splitMotion.AudioId=splitSound.Id;editor.Doc.MotionClips.Add(splitMotion);editor.Doc.AudioClips.Add(splitSound);
    ProjectMotion.SyncSoundtracks(editor.Doc);
    string beforeSplit=editor.Doc.Serialize();
    editor.tab=MotionLayerTab;editor.selectedMotionLayerId=splitMotion.Id;
    editor.position=.205;editor.Split();
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeSplit,editor.Doc.Serialize()),"motion edge split must not split the primary");
    editor.position=.4;editor.Split();
    var splitTail=editor.Doc.MotionClips.Single(m=>m.Id==editor.selectedMotionLayerId);
    var splitTailSound=editor.Doc.AudioClips.Single(a=>a.Id==splitTail.AudioId);
    RequireMcp(splitTail.Id!=splitMotion.Id&&Math.Abs(splitTail.SourceStart-.4)<.0001&&
     Math.Abs(splitTailSound.SourceStart-.4)<.0001&&splitTailSound.Id!=splitSound.Id&&editor.undo.Count==history+1,
     "S splits HTML and continues its soundtrack in source time at the authored speed");
    RequireMcp(splitTail.AssetId==splitMotion.AssetId&&FindMotion(editor.Doc,splitTail.AssetId,null)!=null,
     "splitting a motion preserves its addressable asset identity");
    RequireMcp(MotionSourcePath(editor.Doc,sourceHtml,splitTail.AssetId)!=MotionSourcePath(editor.Doc,sourceHtml,Guid.NewGuid().ToString("N")),
     "independent assets with identical HTML have distinct source paths");
    string splitPath=Path.Combine(work,"split-html.dogscwin");editor.Doc.Save(splitPath);
    RequireMcp(EditDocument.ReadProject(splitPath).MotionClips.Any(m=>m.Id==splitTail.Id&&m.AudioId==splitTailSound.Id&&m.AssetId==splitMotion.AssetId),
     "split HTML and audio survive reopen");
    editor.History(false);
    RequireMcp(editor.undo.Count==history&&SameProjectJson(beforeSplit,editor.Doc.Serialize()),"split HTML is a single undo");
    editor.Doc=StudioMedia.Import(recording);
    var mainMotionCut=new Cut{Black=true,Start=.1,End=.9,Speed=1.5};
    editor.Doc.Cuts=new List<Cut>{mainMotionCut};
    var mainHtml=new HtmlMotionClip{MainId=mainMotionCut.Id,Name="main motion",Html="<body style='margin:0;background:lime'></body>",
     SourceDuration=2,SourceStart=.1,Duration=mainMotionCut.Length};
    var mainSound=audio.Copy();mainSound.Id=Guid.NewGuid().ToString("N");mainSound.FadeIn=mainSound.FadeOut=0;
    mainHtml.AudioId=mainSound.Id;editor.Doc.MotionClips.Add(mainHtml);editor.Doc.AudioClips.Add(mainSound);
    ProjectMotion.SyncSoundtracks(editor.Doc);
    double mainMotionLength=editor.Doc.Length;
    RequireMcp(editor.SplitCutAt(.25)&&PrimaryJunctionAction(editor.Doc,1)=="merge","split main HTML has a mergeable source seam");
    editor.Doc.MotionClips.Last().Opacity=.5;
    RequireMcp(PrimaryJunctionAction(editor.Doc,1)==null,"different HTML styles cannot merge");
    editor.Doc.MotionClips.Last().Opacity=mainHtml.Opacity;
    string beforeHtmlMerge=editor.Doc.Serialize();
    RequireMcp(editor.ApplyPrimaryJunction(1)&&editor.Doc.Cuts.Count==1&&editor.Doc.MotionClips.Count==1&&
     editor.Doc.AudioClips.Count==1&&Math.Abs(editor.Doc.AudioClips[0].Duration-mainMotionLength)<.0001&&
     Math.Abs(editor.Doc.Length-mainMotionLength)<.0001,"merged HTML keeps the full original sound and duration");
    string splitHtmlMp4=Path.Combine(work,"main-html-before-merge.mp4");
    string mergedHtmlMp4=Path.Combine(work,"main-html-after-merge.mp4");
    string mergedHtmlProject=Path.Combine(work,"main-html-merged.dogscwin");
    editor.Doc.Save(mergedHtmlProject);
    StudioRenderer.Export(EditDocument.Deserialize(beforeHtmlMerge),splitHtmlMp4,90,30,(progress,message)=>{},CancellationToken.None);
    StudioRenderer.Export(EditDocument.ReadProject(mergedHtmlProject),mergedHtmlMp4,90,30,(progress,message)=>{},CancellationToken.None);
    var splitVideoInfo=StudioMedia.Import(splitHtmlMp4);
    var mergedVideoInfo=StudioMedia.Import(mergedHtmlMp4);
    RequireMcp(Math.Abs(splitVideoInfo.Duration-mergedVideoInfo.Duration)<.04,"main HTML merge preserves MP4 duration");
    byte[] splitPcm=DecodeSystemAudio(splitHtmlMp4),mergedPcm=DecodeSystemAudio(mergedHtmlMp4);
    foreach(double time in new[]{.1,.34}){
     var splitFrame=StudioMedia.Frame(splitHtmlMp4,time,160);
     var mergedFrame=StudioMedia.Frame(mergedHtmlMp4,time,160);
     using(var stream=new MemoryStream(mergedFrame))
     using(var bitmap=new System.Drawing.Bitmap(stream)){
      var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
      RequireMcp(pixel.G>pixel.R+80&&splitFrame.SequenceEqual(mergedFrame),"HTML frames before and after the seam are unchanged");
     }
     double splitTone=SystemTone(splitPcm,time,500),mergedTone=SystemTone(mergedPcm,time,500);
     RequireMcp(splitTone>.015&&Math.Abs(splitTone-mergedTone)<.02,"HTML soundtrack survives merge at comparable volume");
    }
    editor.History(false);
    RequireMcp(SameProjectJson(beforeHtmlMerge,editor.Doc.Serialize()),"main HTML merge undoes separately from the split");
    var auditionPlayback=editor.VerifyCameraSyncAuditionPlayback(recording);
    var auditionLoop=new System.Windows.Threading.DispatcherFrame();
    auditionPlayback.ContinueWith(t=>auditionLoop.Continue=false,TaskScheduler.FromCurrentSynchronizationContext());
    System.Windows.Threading.Dispatcher.PushFrame(auditionLoop);
    auditionPlayback.GetAwaiter().GetResult();
    var currentTranscript=new SpeechResult{session=editor.mcpSession,key=SpeechKey(editor.Doc),duration=editor.Doc.Length,language="en"};
    currentTranscript.words.Add(new SpeechWord{i=1,s=.1,e=.2,t="current"});
    editor.speechResult=currentTranscript;
    var fromWords=McpPipe.Json().Deserialize<Dictionary<string,object>>("{\"cues\":[{\"from\":1,\"to\":1}]}");
    editor.CaptionsFromSpeech(fromWords);
    RequireMcp(editor.Doc.Subtitles.Single().Text=="current","omitting analysisId uses the current transcript");
    currentTranscript.words.Add(new SpeechWord{i=2,s=.25,e=.35,t="second"});
    fromWords["wordIndexBase"]=0;
    editor.CaptionsFromSpeech(fromWords);
    RequireMcp(editor.Doc.Subtitles.Single().Text=="second","Mac index 1 selects the second word, while legacy index 1 selects the first");
    currentTranscript.pauseGroups.Add(new SpeechPauseGroup{start=.08,end=.15});
    currentTranscript.pauseGroups.Add(new SpeechPauseGroup{start=.30,end=.38});
    var syllableGap=new List<SpeechPauseGroup>{new SpeechPauseGroup{start=.23,end=.33}};
    var chineseWord=new SpeechWord{i=1,s=.1,e=.5,t="你"};
    RequireMcp(Math.Abs(RefinedSpeechEdges(.1,.5,syllableGap,chineseWord).Start-.31)<.0001&&
     RefinedSpeechEdges(.1,.5,syllableGap,new SpeechWord{i=1,s=.1,e=.5,t="你好"}).Start==.1&&
     RefinedSpeechEdges(.1,.5,syllableGap,new SpeechWord{i=1,s=.1,e=.5,t="A"}).Start==.1,
     "only a single non-ASCII spoken character can shed a preceding syllable across measured silence");
    string extendedCharacter=Char.ConvertFromUtf32(0x20000);
    var extendedWord=new SpeechWord{i=1,s=.1,e=.5,t=extendedCharacter};
    RequireMcp(SpeechLetterIndexes(extendedCharacter).Single()==0&&
     Math.Abs(RefinedSpeechEdges(.1,.5,syllableGap,extendedWord).Start-.31)<.0001,
     "a supplementary CJK character survives speech filtering and is treated as one letter");
    var timedWords=McpPipe.Json().Deserialize<Dictionary<string,object>>("{\"cues\":[{\"from\":1,\"to\":2,\"start\":0.11}]}");
    editor.CaptionsFromSpeech(timedWords);
    var refinedCue=editor.Doc.Subtitles.Single();
    RequireMcp(Math.Abs(refinedCue.Start-.11)<.0001&&Math.Abs(refinedCue.End-.32)<.0001,
     "word captions use measured quiet edges and honor explicitly supplied timing");
    editor.History(false);
    editor.speechResult=currentTranscript;
    currentTranscript.pauseGroups.Clear();
    int speechUndo=editor.undo.Count;
    fromWords["analysisId"]="different";
    bool rejected=false;
    try{editor.CaptionsFromSpeech(fromWords);}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected&&editor.undo.Count==speechUndo,"an explicit stale analysisId is rejected before editing");
    fromWords.Remove("analysisId");
    var anchorArgs=new Dictionary<string,object>{
     {"name","Word anchored motion"},{"placement","overlay"},{"html","<b>Second word</b>"},{"duration",.2},
     {"speechAnchor",new Dictionary<string,object>{{"analysisId",currentTranscript.id},{"word",1},{"wordIndexBase",0},{"localTime",.05}}}
    };
    var motionTask=editor.CreateMotion(anchorArgs,true);
    var motionLoop=new System.Windows.Threading.DispatcherFrame();
    motionTask.ContinueWith(t=>motionLoop.Continue=false,TaskScheduler.FromCurrentSynchronizationContext());
    System.Windows.Threading.Dispatcher.PushFrame(motionLoop);
    motionTask.GetAwaiter().GetResult();
    RequireMcp(Math.Abs(editor.Doc.MotionClips.Single().Start-.20)<.0001,"HTML anchors the local beat to Mac index 1");
    editor.History(false);
    editor.speechResult=currentTranscript;
    var wordCut=new Dictionary<string,object>{{"analysisId",currentTranscript.id},{"wordIndexBase",0},
     {"wordRanges",new System.Collections.ArrayList{new Dictionary<string,object>{{"from",1},{"to",1}}}}};
    var cutResult=Map(editor.SpeechCut(wordCut));
    var serializedCut=McpPipe.Json().Deserialize<Dictionary<string,object>>(McpPipe.Json().Serialize(cutResult));
    var cutRange=Map(Items(serializedCut,"appliedRanges")[0]);
    RequireMcp(Math.Abs(McpNumber(cutRange,"start")-.25)<.0001&&Math.Abs(McpNumber(cutRange,"end")-.35)<.0001,
     "word cut resolves Mac index 1 to the second word interval");
    editor.History(false);
    editor.speechResult=currentTranscript;
    currentTranscript.pauses.Add(new SpeechRange{id="pause-1",start=.5,end=.9});
    var pauseArgs=new Dictionary<string,object>{{"analysisId",currentTranscript.id},
     {"pauses",new System.Collections.ArrayList{new Dictionary<string,object>{{"id",0},{"keep",.2}}}}};
    double uncut=editor.Doc.Length;
    var pauseList=Items(pauseArgs,"pauses");
    var pause=Map(pauseList[0]);
    pause["keep"]=uncut+1;
    var unchangedCut=McpPipe.Json().Deserialize<Dictionary<string,object>>(McpPipe.Json().Serialize(editor.SpeechCut(pauseArgs)));
    RequireMcp(McpNumber(unchangedCut,"removedSeconds")==0&&editor.undo.Count==speechUndo,
     "keeping the whole pause succeeds without a timeline edit");
    pauseList.Add(new Dictionary<string,object>{{"id","pause-1"}});
    rejected=false;
    try{editor.SpeechCut(pauseArgs);}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected&&editor.undo.Count==speechUndo&&editor.Doc.Length==uncut,
     "legacy and numeric aliases for the same pause cannot appear twice");
    pauseList.RemoveAt(1);pause["keep"]=.2;
    editor.SpeechCut(pauseArgs);
    RequireMcp(Math.Abs(editor.Doc.Length-(uncut-.2))<.0001,"numeric Mac pause ID applies the requested ripple cut");
    editor.History(false);
    editor.speechResult=currentTranscript;
    editor.Doc.Cuts[0].Speed=2;
    rejected=false;
    try{editor.CaptionsFromSpeech(fromWords);}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected&&editor.undo.Count==speechUndo,"omission does not permit stale audio analysis");
    editor.Doc.Audio=true;
    string beforeAudioExport=editor.Doc.Serialize();
    var audioExportTask=editor.ExportParityAudio(new Dictionary<string,object>());
    var audioExportLoop=new System.Windows.Threading.DispatcherFrame();
    audioExportTask.ContinueWith(t=>audioExportLoop.Continue=false,TaskScheduler.FromCurrentSynchronizationContext());
    System.Windows.Threading.Dispatcher.PushFrame(audioExportLoop);
    var defaultAudio=Map(McpPipe.Json().DeserializeObject(audioExportTask.GetAwaiter().GetResult()));
    string defaultAudioPath=(string)defaultAudio["path"];
    try{
     RequireMcp(Path.GetExtension(defaultAudioPath)==".m4a"&&
      Math.Abs(ProjectAudio.ProbeAudio(defaultAudioPath)-editor.Doc.Length)<.08&&
      SystemTone(DecodeSystemAudio(defaultAudioPath),.1,500)>.01,"default audio_export writes the edited audible program");
     byte[] existingAudio=File.ReadAllBytes(defaultAudioPath);
     string conflict=editor.ExportParityAudio(new Dictionary<string,object>{{"path",defaultAudioPath}}).GetAwaiter().GetResult();
     RequireMcp(conflict.Contains("Choose a new M4A")&&existingAudio.SequenceEqual(File.ReadAllBytes(defaultAudioPath))&&
      editor.Doc.Serialize()==beforeAudioExport,"audio_export leaves the occupied file and current project untouched");
    }finally{File.Delete(defaultAudioPath);}
    string alignSource=Path.Combine(work,"caption-align.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 "+
     "-f lavfi -i \"aevalsrc=if(between(t\\,0.2\\,0.55)\\,0.4*sin(2*PI*500*t)\\,0):s=48000\":d=1 "+
     "-t 1 -c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(alignSource),CancellationToken.None);
    editor.SetDocument(StudioMedia.Import(alignSource));
    editor.Doc.Subtitles.Add(new SubtitleCue{Start=.05,End=.8,Text="voice",Secondary="translation"});
    editor.Doc.Subtitles.Add(new SubtitleCue{Start=.82,End=.98,Text="silent"});
    string beforeAlign=editor.Doc.Serialize();
    int beforeAlignUndo=editor.undo.Count;
    var alignTask=editor.AlignCaptionsToSpeech(new Dictionary<string,object>());
    var alignLoop=new System.Windows.Threading.DispatcherFrame();
    alignTask.ContinueWith(t=>alignLoop.Continue=false,TaskScheduler.FromCurrentSynchronizationContext());
    System.Windows.Threading.Dispatcher.PushFrame(alignLoop);
    alignTask.GetAwaiter().GetResult();
    var aligned=editor.Doc.Subtitles[0];
    var silent=editor.Doc.Subtitles[1];
    RequireMcp(silent.Start==.82&&silent.End==.98,"a fully quiet neighboring cue is left intact");
    RequireMcp(aligned.Start>.10&&aligned.Start<.25&&aligned.End>.5&&aligned.End<.7&&
     aligned.Text=="voice"&&aligned.Secondary=="translation"&&editor.undo.Count==beforeAlignUndo+1,
     "caption alignment measures fresh speech without a transcript and trims quiet edges only");
    editor.History(false);
    RequireMcp(SameProjectJson(beforeAlign,editor.Doc.Serialize()),"fresh alignment is one undo");
    File.WriteAllText(report,"PASS: Timeline clipboard including mixed main and timed-only offsets, atomic conflict rejection, reopen, MP4 export and undo.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
   finally{
    if(editor!=null){editor.Doc=null;editor.closing=true;editor.Window.Close();}
    SynchronizationContext.SetSynchronizationContext(previousContext);
   }
  }

  static object MacInteropTimeline(EditDocument doc){
   return new {
    duration=doc.Length,projectCrop=doc.Style.Crop,recordingCrops=doc.RecordingCrops,
    sourceCrops=doc.Recordings.Select(r=>new{r.Id,r.Source.Crop}).ToArray(),
    recordingMix=new{doc.Style.SystemVolume,doc.Style.Volume,doc.Style.IsSystemMuted,doc.Style.IsMicrophoneMuted},
    cuts=doc.Cuts.Select(c=>new{c.Id,c.Start,c.End,c.Speed,c.AudioOverride,c.Crop,effectiveCrop=doc.ScopedCrop(c)}).ToArray(),
    videos=doc.VideoClips.Select(v=>new{v.Id,v.Start,v.Duration,v.SourceStart,v.PlaybackRate,v.IsCamera}).ToArray(),
    audio=doc.AudioClips.Select(a=>new{a.Id,a.Start,a.Duration,a.SourceStart,a.PlaybackRate,a.Volume,a.FadeIn,a.FadeOut,a.IsMuted}).ToArray(),
    html=doc.MotionClips.Select(m=>new{m.Id,m.Start,m.Duration,m.SourceStart,m.PlaybackRate,m.AudioId}).ToArray(),
    captions=doc.Subtitles.Select(c=>new{c.Id,c.Start,c.End,c.Text,c.Secondary}).ToArray(),
    zoom=doc.Zooms.Select(z=>new{z.Id,z.Start,z.End,z.Scale}).ToArray(),
    screen=doc.ScreenMotions.Select(m=>new{m.Id,m.Start,m.End,m.GroupId,m.Target,m.Curve,m.Easing,m.Transition,m.Return,m.LeadOffset,m.ReturnOffset,m.PreferredLeadInDuration,m.PreferredReturnDuration}).ToArray(),
    camera=doc.CameraMoves.Select(m=>new{m.Id,m.Start,m.End,m.GroupId,m.X,m.Y,m.Width,m.Opacity,m.Roundness,m.Layout,m.Curve,m.Easing,m.Enter,m.Exit,m.LeadOffset,m.ReturnOffset,m.PreferredLeadInDuration,m.PreferredReturnDuration}).ToArray(),
    overlays=doc.Overlays.Select(o=>new{o.Id,o.Start,o.End,o.Kind}).ToArray()
   };
  }

  internal static void RunMacMotionDurationImportTest(){
   var doc=new EditDocument();
   doc.Cuts.Add(new Cut{Start=0,End=8});
   var json=new System.Web.Script.Serialization.JavaScriptSerializer();
   string source="{\"screenMotionClips\":[{\"id\":\"screen\",\"timing\":{\"startTime\":1,\"duration\":1,\"leadInDuration\":0.2,\"returnDuration\":0.1,\"preferredLeadInDuration\":0.8,\"preferredReturnDuration\":0},\"target\":{\"position\":{\"x\":0.5,\"y\":0.5}}},{\"id\":\"legacy\",\"timing\":{\"startTime\":3,\"duration\":1,\"preferredLeadInDuration\":null},\"target\":{\"position\":{\"x\":0.5,\"y\":0.5}}}],\"cameraMotionClips\":[{\"id\":\"camera\",\"timing\":{\"startTime\":1,\"duration\":1,\"leadInDuration\":0.2,\"returnDuration\":0.1,\"preferredLeadInDuration\":0.7,\"preferredReturnDuration\":0.6},\"target\":{\"layout\":{\"kind\":\"fullscreen\"},\"position\":{\"x\":0.5,\"y\":0.5}}}]}";
   var timeline=json.Deserialize<Dictionary<string,object>>(source);
   ReadMacScreenMoves(doc,timeline);
   ReadMacCameraMoves(doc,timeline);
   var reopened=EditDocument.Deserialize(doc.Serialize());
   foreach(var item in new[]{doc,reopened}){
    var screen=item.ScreenMotions[0];var legacy=item.ScreenMotions[1];var camera=item.CameraMoves.Single();
    RequireMcp(screen.Transition==.2&&screen.Return==.1&&screen.PreferredLeadInDuration==.8&&screen.PreferredReturnDuration==0,
     "Mac screen motion preserves effective and authored durations as distinct values, including explicit zero");
    RequireMcp(legacy.PreferredLeadInDuration==null&&legacy.PreferredReturnDuration==null,
     "Legacy motions retain missing/null duration intent instead of generating a zero");
    RequireMcp(camera.Enter==.2&&camera.Exit==.1&&camera.PreferredLeadInDuration==.7&&camera.PreferredReturnDuration==.6,
     "Mac camera motion retains authored durations without changing current playback");
   }
   var edited=EditDocument.Deserialize(doc.Serialize());
   edited.CameraMoves.Add(new CameraMove{Start=2.4,End=2.8,MacTiming=true});
   RippleCut(edited,new List<CutRange>{new CutRange(.95,1.1)});
   var editedCamera=edited.CameraMoves[0];var editedScreen=edited.ScreenMotions[0];
   RequireMcp(Math.Abs(editedCamera.Enter-.7)<1e-8&&Math.Abs(editedCamera.Exit-.4)<1e-8,
    "Mac ripple restores the authored camera entry and limits the return to the next camera clip");
   RequireMcp(Math.Abs(editedScreen.Transition-.8)<1e-8&&editedScreen.Return==0,
    "Mac ripple restores the authored screen entry and maintains explicit hold");
   RequireMcp(!edited.ScreenMotions[1].PreferredReturnDuration.HasValue,
    "Mac ripple does not invent a preferred return for a legacy screen clip");
   var saved=EditDocument.Deserialize(edited.Serialize());
   RequireMcp(Math.Abs(saved.CameraMoves[0].Exit-.4)<1e-8&&saved.CameraMoves[0].PreferredReturnDuration==.6,
    "After ripple the effective camera return and original intent remain distinct on reopen");
  }

  internal static void RunMacCropScopeTest(string package,string savePath){
   var doc=OpenMacTimeline(package);
   RequireMcp(doc.Cuts.Count==3&&doc.Cuts[0].SourcePath==doc.Cuts[2].SourcePath&&
    doc.SharesRecording(doc.Cuts[0],doc.Cuts[1])&&!doc.SharesRecording(doc.Cuts[0],doc.Cuts[2]),
    "The crop inspector groups by recording identity rather than the deduplicated media path");
   var legacy=EditDocument.Deserialize(doc.Serialize());
   legacy.RecordingCrops[legacy.Cuts[0].SourcePath]=new CanvasCrop{X=.18,Y=.15,Width=.6,Height=.7};
   string source=legacy.Cuts[0].SourcePath;
   string legacyPath=Path.Combine(Path.GetDirectoryName(savePath),"legacy.dogscwin");
   legacy.Save(legacyPath);
   var relocated=EditDocument.ReadProject(legacyPath);
   RequireMcp(!String.Equals(source,relocated.Cuts[0].SourcePath,StringComparison.OrdinalIgnoreCase)&&
    relocated.RecordingCrops.ContainsKey(relocated.Cuts[0].SourcePath)&&relocated.ScopedCrop(relocated.Cuts[0]).X==.18&&
    relocated.ScopedCrop(relocated.Cuts[1]).X==.05,"Legacy path-based crop follows relocated material but does not override an occurrence crop");
   RequireMcp(doc.Cuts.Count==3&&doc.Cuts[0].Crop==null&&doc.Cuts[1].Crop!=null&&doc.Cuts[1].Crop.X==.05&&doc.Cuts[2].Crop==null,
    "An imported recording crop must not become an occurrence override");
   RequireMcp(doc.ScopedCrop(doc.Cuts[0])!=null&&doc.ScopedCrop(doc.Cuts[0]).X==.55&&doc.ScopedCrop(doc.Cuts[2])!=null&&doc.ScopedCrop(doc.Cuts[2]).X==.05,
    "Each inherited occurrence uses its own recording's authored crop");
   PatchTimelineObject(doc,doc.Cuts[0].Id,new Dictionary<string,object>{
    {"recordingCrop",new Dictionary<string,object>{{"x",.35},{"y",.1},{"width",.4},{"height",.8}}}});
   RequireMcp(doc.ScopedCrop(doc.Cuts[0]).X==.35&&doc.ScopedCrop(doc.Cuts[2]).X==.05,
    "Two recording identities sharing identical media do not share their crop controls");
   doc.Save(savePath);
   var reopened=EditDocument.ReadProject(savePath);
   RequireMcp(reopened.ScopedCrop(reopened.Cuts[0])!=null&&reopened.ScopedCrop(reopened.Cuts[0]).X==.35&&reopened.ScopedCrop(reopened.Cuts[1])!=null&&reopened.ScopedCrop(reopened.Cuts[1]).X==.05&&
    reopened.ScopedCrop(reopened.Cuts[2])!=null&&reopened.ScopedCrop(reopened.Cuts[2]).X==.05,"Recording crop edit survives reopening without leaking to another recording or an override");
   PatchTimelineObject(reopened,reopened.Cuts[1].Id,new Dictionary<string,object>{{"crop",null}});
   RequireMcp(reopened.Cuts[1].Crop==null&&reopened.ScopedCrop(reopened.Cuts[1])!=null&&reopened.ScopedCrop(reopened.Cuts[1]).X==.35,
    "Clearing an occurrence override follows the edited recording again");
  }

  internal static void RunMacInteropSample(string package,string output){
   try{
    package=Path.GetFullPath(package).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    output=Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    if(!Directory.Exists(package)||!String.Equals(Path.GetExtension(package),".dogscproject",StringComparison.OrdinalIgnoreCase))
     throw new ArgumentException("Choose an existing .dogscproject directory.");
    if(Directory.Exists(output)||File.Exists(output)||output.StartsWith(package+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
     throw new ArgumentException("Choose a new output directory outside the Mac project.");
    var doc=OpenMacTimeline(package);
    doc.Validate();
    var serializer=EditDocument.Serializer();
    string timelineBefore=serializer.Serialize(MacInteropTimeline(doc));
    Directory.CreateDirectory(output);
    string saved=Path.Combine(output,"windows.dogscwin"),video=Path.Combine(output,"windows.mp4");
    doc.Save(saved);
    var reopened=EditDocument.ReadProject(saved);
    string timelineAfter=serializer.Serialize(MacInteropTimeline(reopened));
    RequireMcp(SameProjectJson(timelineBefore,timelineAfter),"track identities, timing, captions and linked motion survive reopen");
    StudioRenderer.Export(reopened,video,reopened.ExportShortEdge(reopened.ExportResolution),reopened.EffectiveExportFrameRate,
     (progress,message)=>{},CancellationToken.None);
    var encoded=StudioMedia.Import(video);
    RequireMcp(Math.Abs(encoded.Duration-reopened.Length)<=2/encoded.FrameRate,"export duration matches reopened timeline");
    File.WriteAllText(Path.Combine(output,"windows-timeline.json"),timelineAfter);
    File.WriteAllText(Path.Combine(output,"windows-results.txt"),
     "PASS: Windows imported, saved, reopened and exported the supplied project. Compare the Windows MP4 with the Mac reference separately.\n"+
     "Cuts: "+reopened.Cuts.Count+"; HTML: "+reopened.MotionClips.Count+"; subtitle cues: "+reopened.Subtitles.Count+
     "; video: "+encoded.Width+"x"+encoded.Height+" at "+encoded.FrameRate+" FPS; duration: "+encoded.Duration+" s\n");
   }catch(Exception ex){
    Console.Error.WriteLine(ex.Message);
    Environment.ExitCode=1;
   }
  }

  internal static void RunMacProjectRelocationTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-project-relocation-results.txt");
   string work=Path.Combine(bin,"mac-project-relocation-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string package=Path.Combine(work,"Moved.dogscproject"),moved=Path.Combine(package,"media","recovered"),
     events=Path.Combine(package,"events","recovered"),art=Path.Combine(package,"assets","recovered");
    Directory.CreateDirectory(moved);Directory.CreateDirectory(events);Directory.CreateDirectory(art);
    string screen=Path.Combine(moved,"capture.mp4"),pointer=Path.Combine(events,"pointer.jsonl"),sticker=Path.Combine(art,"sticker.png");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    using(var frame=new System.Drawing.Bitmap(32,32))using(var pen=System.Drawing.Graphics.FromImage(frame)){
     pen.Clear(System.Drawing.Color.Orange);frame.Save(sticker,System.Drawing.Imaging.ImageFormat.Png);
    }
    var json=EditDocument.Serializer();
    File.WriteAllText(pointer,json.Serialize(new {time=.25,kind="leftClick",location=new {x=.31,y=.72}})+"\n");
    string manifest=Path.Combine(package,"project.json");
    File.WriteAllText(manifest,json.Serialize(new {version=28,media=new {
      screen=new {relativePath="media/original/capture.mp4"},pointerEvents=new {relativePath="events/original/pointer.jsonl"}},
     timeline=new {sourceSequence=new {kind="fullRecording"},stickerClips=new[]{
      new {relativePath="assets/original/sticker.png",timing=new {startTime=.1,duration=.5}}
    }}}));
    var original=File.ReadAllBytes(manifest);var captureBytes=File.ReadAllBytes(screen);
    var outsideAllowed=Path.Combine(package,"archives");Directory.CreateDirectory(outsideAllowed);
    File.WriteAllText(Path.Combine(outsideAllowed,"capture.mp4"),"not a media candidate");
    var first=OpenMacTimeline(package);
    string portable=Path.Combine(work,"Recovered.dogscwin");first.Save(portable);
    var doc=EditDocument.ReadProject(portable);
    RequireMcp(captureBytes.SequenceEqual(File.ReadAllBytes(doc.Source))&&doc.Recordings.Single().Pointer.Single().Click&&
     OverlayClip.Image(sticker,.1,.6).ImageData==doc.Overlays.Single().ImageData,
     "Windows opens and reopens uniquely relocated video, independent pointer track, and sticker");
    string duplicate=Path.Combine(package,"media","second");Directory.CreateDirectory(duplicate);
    File.Copy(screen,Path.Combine(duplicate,"capture.mp4"));
    bool rejected=false;
    try{OpenMacTimeline(package);}
    catch(InvalidDataException ex){rejected=ex.Message.Contains("Several Mac project files");}
    RequireMcp(rejected,"multiple same-name media files must not silently select a candidate");
    string directFolder=Path.Combine(package,"media","original");Directory.CreateDirectory(directFolder);
    File.Copy(screen,Path.Combine(directFolder,"capture.mp4"));
    var direct=OpenMacTimeline(package);
    RequireMcp(captureBytes.SequenceEqual(File.ReadAllBytes(direct.Source))&&original.SequenceEqual(File.ReadAllBytes(manifest)),
     "the exact authored path takes priority, and recovery leaves the source manifest unchanged");
    File.WriteAllText(report,"PASS: uniquely relocated in-package Mac recording, pointer and sticker reopen; unrelated folders ignored; duplicate matches rejected; authored exact path takes precedence.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }


  internal static void RunMacExportLimitTest(){
   string bin=Path.Combine(Media.Root,"bin"),report=Path.Combine(bin,"mac-export-limit-results.txt");
   string work=Path.Combine(bin,"mac-export-limit-test",Guid.NewGuid().ToString("N"));
   try{
    Directory.CreateDirectory(work);
    string screen=Path.Combine(work,"wide-source.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=5120x720:r=30:d=0.14 -an -c:v libx264 -preset ultrafast -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var sourceBytes=File.ReadAllBytes(screen);
    var doc=StudioMedia.Import(screen);doc.Style.AutoZoom=false;doc.Style.Ratio="\u9002\u5e94";
    doc.ExportResolution=EditDocument.ExportResolutions[0];doc.ExportFrameRate=30;
    int edge=doc.ExportShortEdge(doc.ExportResolution);
    RequireMcp(edge==720&&SceneLayout.OutputSize(doc,edge).SequenceEqual(new[]{5120,720}),"canvas retains its requested geometry");
    RequireMcp(doc.ExportDimensions(edge).SequenceEqual(new[]{4096,576}),"H.264 preserves the wide aspect ratio under the long-edge cap");
    var json=EditDocument.Serializer();
    var readout=json.Deserialize<Dictionary<string,object>>(json.Serialize(ExportSettingsValue(doc)));
    RequireMcp((int)readout["outputWidth"]==4096&&(int)readout["outputHeight"]==576&&
     (string)readout["resolution"]==doc.ExportResolution,"MCP reports actual encode dimensions without changing the authored preset");
    string h264=Path.Combine(work,"limited-h264.mp4"),hevc=Path.Combine(work,"original-hevc.mp4");
    StudioRenderer.Export(doc,h264,edge,30,(_,message)=>{},CancellationToken.None);
    var limited=StudioMedia.Import(h264);
    RequireMcp(limited.Width==4096&&limited.Height==576,"actual H.264 output matches the dimensions shown to the user");
    doc.ExportVideoCodec="hevc";
    var restored=json.Deserialize<Dictionary<string,object>>(json.Serialize(ExportSettingsValue(doc)));
    RequireMcp((int)restored["outputWidth"]==5120&&(int)restored["outputHeight"]==720,"switching to HEVC restores native export pixels");
    StudioRenderer.Export(doc,hevc,edge,30,(_,message)=>{},CancellationToken.None);
    var native=StudioMedia.Import(hevc);
    RequireMcp(native.Width==5120&&native.Height==720&&sourceBytes.SequenceEqual(File.ReadAllBytes(screen)),"actual HEVC output is native size, source unchanged");
    doc.ExportVideoCodec="h264";
    doc.Width=720;doc.Height=5120;
    RequireMcp(doc.ExportDimensions(720).SequenceEqual(new[]{576,4096}),"the same rule caps vertical video");
    doc.Width=1920;doc.Height=1080;
    RequireMcp(doc.ExportDimensions(1080).SequenceEqual(new[]{1920,1080}),"ordinary exports retain their existing dimensions");
    File.WriteAllText(report,"PASS: H.264 actual 4096x576 and native HEVC 5120x720; portrait rule, ordinary exports, MCP dimensions, and original-source preservation.\n"+work+"\n");
   }catch(Exception ex){File.WriteAllText(report,"FAIL: "+ex+"\n"+work+"\n");Environment.ExitCode=1;}
  }

  static void VerifyCameraPrompterWpf(string folder){
   string path=Path.Combine(folder,"mock-prompter-draft.json");
   var memo=new MemoController(path);
   memo.Store.Draft.Text="First short cue.\r\nSecond short cue.\r\n下一句。";
   var owner=new System.Windows.Window{Width=500,Height=430};
   var panel=new MemoWindow(memo,owner);
   try{
    panel.ConfigurePrompter(true);
    var root=(System.Windows.FrameworkElement)panel.Content;
    root.Measure(new System.Windows.Size(390,420));
    root.Arrange(new System.Windows.Rect(0,0,390,420));
    root.UpdateLayout();
    var rows=panel.PrompterRows.Children.OfType<System.Windows.Controls.TextBlock>().ToArray();
    RequireMcp(!panel.IsVisible&&rows.Length==3&&rows[0].Text==""&&rows[1].Text=="First short cue."&&rows[2].Text=="Second short cue."&&
     rows[1].FontWeight==System.Windows.FontWeights.SemiBold&&rows[0].ActualHeight==rows[1].ActualHeight,
     "offscreen native prompter renders the current cue in the centered highlighted row");
    UI.SaveImage(root,Path.Combine(folder,"camera-prompter-offscreen.png"));
   }finally{panel.DisposeWindow();owner.Close();}
  }

  static void VerifyCameraPrompterLayout(){
   using(var input=new PrompterPcm()){
    byte[] source={1,2,3,4,5,6},read=new byte[6];
    input.Push(source,source.Length);source[0]=99;
    RequireMcp(input.Read(read,0,2)==2&&input.Read(read,2,4)==4&&read.SequenceEqual(new byte[]{1,2,3,4,5,6}),
     "recognizer input accepts detached copies of buffered recorded PCM");
    input.Complete();RequireMcp(input.Read(read,0,6)==0,"recognizer input closes cleanly");
   }
   string pipe=CaptureEngine.PrompterAudioOutput("-progress pipe:1 -map 0:v -map 1:a recording.mp4",1);
   RequireMcp(pipe.Contains("-progress pipe:2")&&pipe.Contains("recording.mp4 -map 1:a:0")&&pipe.EndsWith("-f s16le pipe:1",StringComparison.Ordinal),
    "capture branches selected microphone PCM after normal recording output and does not reopen the mic");
   string preview=CaptureEngine.CameraPreviewOutput("-progress pipe:1 -map 0:v -map 1:a recording.mp4",0);
   string both=CaptureEngine.PrompterAudioOutput(preview,1,"test-dogsc");
   RequireMcp(both.Contains("-map 0:v -an -vf")&&both.Contains("-f rawvideo pipe:1")&&
    both.Contains(@"file:\\.\pipe\test-dogsc")&&both.Contains("-progress pipe:2"),
    "camera preview and microphone PCM use separate local channels and do not replace the recorded MP4");
   var prompt=new CameraPrompter();
   string script="First line.\r\nSecond line.\r\n第三句。";
   prompt.Layout(script,s=>s.Length<=16,0);
   RequireMcp(prompt.Lines.Count==3&&prompt.Lines[2].Text=="第三句。"&&prompt.Visible(3).SequenceEqual(new[]{-1,0,1}),
    "prompter preserves multilingual text and leaves a blank row above the current cue");
   prompt.Hear("first line");
   RequireMcp(prompt.Index==1&&prompt.Visible(3).SequenceEqual(new[]{0,1,2}),"completed spoken line advances the center row");
   prompt.Hear("first line");
   RequireMcp(prompt.Index==1,"repeated hypothesis does not advance twice");
   prompt.NewUtterance();prompt.Hear("second line");
   RequireMcp(prompt.Index==2&&prompt.Visible(3).SequenceEqual(new[]{1,2,3}),"last current line remains centered");
   int offset=prompt.Offset;prompt.Layout(script,s=>s.Length<=11,offset);
   RequireMcp(prompt.Lines[prompt.Index].Text=="第三句。"&&prompt.Offset==offset&&prompt.Visible(1).Length==1,"reflow preserves UTF-16 source position and row preference");
  }

  static async Task VerifyMacTimeLapse(string folder){
   string root=Path.Combine(folder,"mac-100x-speed");Directory.CreateDirectory(root);
   string file=Path.Combine(root,"time-lapse.mp4"),audio=Path.Combine(root,"voice.m4a");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=14 -f lavfi -i sine=frequency=520:duration=14 "+
     "-map 0:v -map 1:a -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac "+Media.Q(file),CancellationToken.None);
    var doc=StudioMedia.Import(file);
    var cut=doc.Cuts.Single();cut.Speed=Cut.MaxSpeed;
    doc.GenerateZooms();doc.Validate();
    RequireMcp(Math.Abs(doc.Length-.14)<.001&&ProjectAudio.HasMix(doc)&&
     StudioMedia.AudioTempo(100).Split(',').Skip(1).Select(step=>Double.Parse(step.Split('=')[1],System.Globalization.CultureInfo.InvariantCulture))
      .All(rate=>rate>=.5&&rate<=2),"100x main source is accepted and retains an audio filter made of supported pitch-preserving steps");
    ProjectAudio.Render(doc,audio,CancellationToken.None);
    var waveform=DecodeSystemAudio(audio);
    RequireMcp(waveform.Length>=12000&&waveform.Length<=20000&&SystemTone(waveform,.01,520)>.005,
     "100x native audio exports at the shortened timeline length with a recognizable original pitch");
    var placed=StudioMedia.Import(file);
    var overlay=ProjectVideo.Probe(file);overlay.Start=.3;overlay.Duration=4;placed.VideoClips.Add(overlay);
    PatchVideo(placed,overlay,new Dictionary<string,object>{{"playbackRate",100d}});
    var foreground=ProjectAudio.VideoSound(overlay).Single();
    RequireMcp(Math.Abs(overlay.Duration-.04)<1e-8&&foreground.PlaybackRate==100&&
     Math.Abs(foreground.Duration*foreground.PlaybackRate-4)<1e-8,
     "overlay fast-forward preserves the original source frames and keeps audio playback in sync");
    placed.Validate();
    string movie=Path.Combine(root,"100x.mp4");
    StudioRenderer.Export(doc,movie,90,30,(progress,text)=>{},CancellationToken.None);
    var output=StudioMedia.Import(movie);
    RequireMcp(output.Audio&&Math.Abs(output.Duration-.14)<.055&&output.Width>=160,"100x export decodes as an actual short MP4 with audio");
    RequireMcp(Math.Abs(EditDocument.Deserialize(doc.Serialize()).Cuts.Single().Speed-100)<1e-8,
     "Mac high-speed settings survive the Windows project format");
   });
  }

  static async Task VerifyPrimaryAudioDetach(string folder){
   string root=Path.Combine(folder,"primary-audio-roundtrip");Directory.CreateDirectory(root);
   string source=Path.Combine(root,"primary.mp4"),free=Path.Combine(root,"free.m4a"),
    linked=Path.Combine(root,"linked.m4a"),mic=Path.Combine(root,"mic.wav"),system=Path.Combine(root,"system.wav"),
    recording=Path.Combine(root,"recording.m4a");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -f lavfi -i sine=frequency=440:duration=1 "+
     "-f lavfi -i sine=frequency=880:duration=1 -filter_complex [1:a][2:a]concat=n=2:v=0:a=1[a] -map 0:v -map [a] "+
     "-c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(source),CancellationToken.None);
    var doc=StudioMedia.Import(source);var cut=doc.Cuts.Single();
    var before=File.ReadAllBytes(source);
    cut.Start=.25;cut.End=1.7;cut.AudioOverride=new SegmentAudioMix{MicrophoneVolume=.63};
    DetachPrimaryAudio(doc,cut);
    doc.AudioClips.Single().Start=.02;
    ReattachPrimaryAudio(doc,cut);
    RequireMcp(cut.ReattachedPrimaryAudio==null&&cut.DetachedPrimaryAudio==null&&Math.Abs(cut.AudioOverride.MicrophoneVolume.Value-.63)<1e-8,
     "moving an otherwise untouched main audio clip restores the original native mix");
    cut.Start=0;cut.End=doc.Duration;cut.AudioOverride=null;
    string id=DetachPrimaryAudio(doc,cut);
    var part=doc.AudioClips.Single();
    RequireMcp(part.Id==id&&part.DetachedMicrophone&&CutValueForCheck(cut),"main video sound becomes a voice track that owns its embedded source clock");
    string beforeAudioEdit=SpeechKey(doc);
    part.Start=.08;part.SourceStart=1.1;part.Duration=.35;part.Volume=.48;part.FadeIn=.035;part.PlaybackRate=1.25;
    RequireMcp(SpeechKey(doc)!=beforeAudioEdit,"moving or trimming detached microphone speech invalidates the cached transcript");
    string movedSpeech=Path.Combine(root,"moved-speech.wav"),movedFilter=Path.Combine(root,"moved-speech.txt");
    ProjectAudio.RenderSpeechWave(doc,movedSpeech,movedFilter,CancellationToken.None);
    var movedWave=DecodeSystemAudio(movedSpeech);
    RequireMcp(SystemTone(movedWave,.17,880)>.008&&SystemTone(movedWave,.62,440)<.003,
     "speech analysis follows the moved microphone waveform and does not double the original");
    ProjectAudio.Render(doc,free,CancellationToken.None);
    var loose=DecodeSystemAudio(free);
    RequireMcp(SystemTone(loose,.17,880)>.008&&SystemTone(loose,.57,440)<.003,"detached main sound plays at edited placement without the embedded duplicate");
    var tail=cut.CopyRange(1.25,cut.End);cut.End=1.25;doc.Cuts.Add(tail);
    ReattachPrimaryAudio(doc,cut);
    var restored=EditDocument.Deserialize(doc.Serialize());
    RequireMcp(restored.AudioClips.Count==0&&restored.Cuts.All(v=>v.DetachedPrimaryAudio==null&&v.ReattachedPrimaryAudio.Count==1),
     "all split copies of the owner reattach and preserve their edit across reopen");
    ProjectAudio.Render(restored,linked,CancellationToken.None);
    RequireMcp(ProjectAudio.PrimarySound(restored).All(linkedPart=>Math.Abs(linkedPart.PlaybackRate-1.25)<1e-8),
     "primary reattachment preserves audio playback speed relative to video");
    var attached=DecodeSystemAudio(linked);
    RequireMcp(SystemTone(attached,1.34,880)>.008&&SystemTone(attached,.57,440)<.003&&before.SequenceEqual(File.ReadAllBytes(source)),
     "reattached main sound crosses split using the original source position; original bytes remain unchanged");
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=620:duration=2 -c:a pcm_s16le "+Media.Q(mic),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=330:duration=2 -c:a pcm_s16le "+Media.Q(system),CancellationToken.None);
    var browserSpeech=StudioMedia.Import(source);browserSpeech.Audio=false;
    browserSpeech.AudioClips.Add(new AudioClip{Name="Recorded system",Path=system,Kind="effect",FollowsRecording=true,SourceDuration=2,Duration=2,Volume=.7});
    string fallbackWave=Path.Combine(root,"system-only-speech.wav");
    ProjectAudio.RenderSpeechWave(browserSpeech,fallbackWave,Path.Combine(root,"system-only-speech.txt"),CancellationToken.None);
    RequireMcp(ProjectAudio.HasSpeechTracks(browserSpeech)&&SystemTone(DecodeSystemAudio(fallbackWave),.4,330)>.012,
     "a recording without a microphone can transcribe its captured system speech");
    DetachPrimaryAudio(browserSpeech,browserSpeech.Cuts.Single());
    var detachedSystem=browserSpeech.AudioClips.Single(a=>!a.FollowsRecording);
    RequireMcp(detachedSystem.NormalizeRecordingSpeech&&!detachedSystem.DetachedMicrophone,
     "a detached system-only recording stays eligible for speech without changing its audio mixer role");
    var sample=StudioMedia.Import(source);sample.Audio=false;
    var raw=CreateRecordingCut(sample);raw.SourceAudio=false;
    var asset=new RecordingAsset{Name="Added recording with two tracks",Source=raw,
     Microphone=new RecordingMicrophone{Path=mic,SourceDuration=2,Rate=1,Offset=.3,Trim=.15}};
    asset.SystemAudio.Add(new AudioClip{Name="System",Path=system,Kind="effect",SourceDuration=2,Duration=2,FollowsRecording=true,Volume=.7});
    var owner=raw.CopyRange(.1,1.7);owner.RecordingAssetId=asset.Id;
    sample.Recordings.Add(asset);sample.Cuts=new List<Cut>{owner};sample.GenerateZooms();
    DetachPrimaryAudio(sample,owner);
    RequireMcp(sample.AudioClips.Count==2&&Math.Abs(sample.AudioClips.Single(v=>v.DetachedMicrophone).Start-.2)<1e-7,
     "system and independent microphone detach separately with native timing");
    sample.AudioClips.RemoveAll(v=>!v.DetachedMicrophone);
    var speech=sample.AudioClips.Single();speech.SourceStart=.55;speech.Duration=.3;speech.Start=.03;
    ReattachPrimaryAudio(sample,owner);
    ProjectAudio.Render(sample,recording,CancellationToken.None);
    var reread=DecodeSystemAudio(recording);
    var json=EditDocument.Serializer();
    var group=Guid.NewGuid();
    var imported=StudioMedia.Import(source);var importedCut=imported.Cuts.Single();
    var absent=new Cut{Black=true,Start=0,End=.5};
    var originalRecord=new RecordingAsset{Name="Primary",Source=CreateRecordingCut(imported)};
    imported.Recordings.Add(originalRecord);imported.Cuts.Insert(0,absent);
    imported.Subtitles.Add(new SubtitleCue{Start=1.9,End=2.3,Text="End cue"});
    RecoverMissingMacSegments(imported,originalRecord,new HashSet<Cut>{absent});
    RequireMcp(imported.MacDroppedSourceSegments==1&&imported.Cuts.Single()==importedCut&&
     Math.Abs(imported.Subtitles.Single().End-imported.Length)<1e-8&&RetiredMacAnimation("old.RIV")&&
     RetiredMacAnimation("old.dmotion")&&MediaKind("old.riv")==null&&MediaKind("modern.dmhtml")=="animation",
     "Mac 0.2.1 clipping recovery keeps remaining clips and ignores retired animation formats");
    var fallback=StudioMedia.Import(source);fallback.Recordings.Add(originalRecord);fallback.Cuts=new List<Cut>{absent};
    RecoverMissingMacSegments(fallback,originalRecord,new HashSet<Cut>{absent});
    RequireMcp(fallback.Cuts.Single().RecordingAssetId==originalRecord.Id&&Math.Abs(fallback.Length-originalRecord.Source.SourceDuration)<1e-8,
     "when all stale Mac references are removed the original primary recording is available");
    var segment=new {primarySegmentAudioOverrides=new object[]{importedCut.Id,new{videoAudio=new {linked=new {_0=new[]{
     new {id=Guid.NewGuid(),timing=new {startTime=.7,duration=.3},sourcePath="mic.wav",sourceStart=.55,
      playbackRate=1.2,volume=.8,kind="effect",videoOrigin=new {group,microphone=true}}
    }}}}}};
    ReadMacSegmentAudio(imported,Map(json.DeserializeObject(json.Serialize(segment))),root,Path.Combine(root,"cache"));
    string portableFolder=Path.Combine(root,"portable"),portableProject=Path.Combine(portableFolder,"portable.dogscwin");
    Directory.CreateDirectory(portableFolder);imported.Save(portableProject);
    var copied=EditDocument.ReadProject(portableProject);copied.Validate();
    var migrated=ProjectAudio.PrimarySound(imported).Single();
    var copiedSound=ProjectAudio.PrimarySound(copied).Single();
    RequireMcp(copiedSound.Path.StartsWith(Path.Combine(portableFolder,"assets"),StringComparison.OrdinalIgnoreCase)&&
     !String.Equals(copiedSound.Path,migrated.Path,StringComparison.OrdinalIgnoreCase)&&File.ReadAllBytes(copiedSound.Path).SequenceEqual(File.ReadAllBytes(migrated.Path)),
     "saving a migrated project's linked audio writes a portable identical asset rather than retaining a cache-only dependency");
    RequireMcp(Math.Abs(migrated.Start-.7)<1e-8&&Math.Abs(migrated.SourceStart-.55)<1e-8&&
     Math.Abs(migrated.PlaybackRate-1.2)<1e-8&&migrated.DetachedMicrophone,
     "Mac Codable linked microphone preserves video-local time and speed");
    var detachedMac=new {detached=new {_0=group,nativeParts=(object)null}};
    string ownerGroup;List<AudioClip> importedParts,nativeParts;
    ReadMacAudioAttachment(imported,root,Path.Combine(root,"cache"),Map(json.DeserializeObject(json.Serialize(detachedMac))),out ownerGroup,out importedParts,out nativeParts);
    RequireMcp(ownerGroup==group.ToString("N")&&importedParts==null,"Swift Codable detached UUID links across equivalent local formats");
    RequireMcp(SystemTone(reread,.69,620)>.018&&SystemTone(reread,.25,620)<.005&&SystemTone(reread,.69,330)<.005,
     "edited microphone returns on its offset recording clock and deleted system audio is not restored");
   });
  }
  static bool CutValueForCheck(Cut cut){return cut.DetachedPrimaryAudio!=null&&cut.ReattachedPrimaryAudio==null;}

  static void VerifyStickerCameraPrivacy(EditDocument doc,string directory){
   string path=Path.Combine(directory,"camera-pattern.mp4");
   StudioMedia.Run("-v error -n -f lavfi -i testsrc2=s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(path),CancellationToken.None);
   var camera=ProjectVideo.Probe(path);camera.IsCamera=true;camera.Fullscreen=true;camera.Start=0;camera.Duration=1.7;
   doc.VideoClips.Add(camera);
   var sticker=new OverlayClip{Kind="sticker",Start=.25,End=1.5,Animation="none",HideCamera=false,BackdropBlur=60};
   doc.Overlays.Add(sticker);
   using(var bitmap=new System.Drawing.Bitmap(160,90,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
   using(var g=System.Drawing.Graphics.FromImage(bitmap)){
    Func<bool,bool,double,int[]> draw=(hide,blur,time)=>{
     sticker.HideCamera=hide;sticker.BackdropBlurIncludesCamera=blur;
     g.Clear(System.Drawing.Color.Magenta);
     using(var frame=new ProjectVideo.Frames(30,CancellationToken.None))frame.Draw(g,doc,time,160,90,true);
     return Enumerable.Range(0,160*90).Select(i=>bitmap.GetPixel(i%160,i/160).ToArgb()).ToArray();
    };
    var untreated=draw(false,false,.6);
    var softened=draw(false,true,.6);
    var hidden=draw(true,false,.6);
    var outside=draw(true,true,.1);
    int magenta=System.Drawing.Color.Magenta.ToArgb();
    RequireMcp(untreated.Count(pixel=>pixel!=magenta)>10000&&
     untreated.Zip(softened,(left,right)=>left!=right).Count(changed=>changed)>6000,
     "camera backdrop blur visibly softens the synthetic camera only when explicitly included");
    RequireMcp(hidden.All(pixel=>pixel==magenta)&&outside.Any(pixel=>pixel!=magenta),
     "camera picture is hidden during a sticker, but is restored outside that interval");
   }
   sticker.Animation="fade";sticker.Enter=.25;sticker.Exit=.25;sticker.HideCamera=true;
   doc.Overlays.Add(new OverlayClip{Kind="sticker",Start=1.5,End=1.9,HideCamera=true,Animation="fade"});
   RequireMcp(EffectRenderer.CameraSuppression(doc,1.498)>=.999&&EffectRenderer.CameraSuppression(doc,1.502)>=.999,
    "adjacent privacy stickers never expose a camera frame during their handoff");
  }

  internal static void RunEditedDetachedTransferTest(){
   string run=Path.Combine(Media.Root,"bin","detached-edited-transfer",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(run);
   string screen=Path.Combine(run,"screen.mp4"),media=Path.Combine(run,"two-tone-overlay.mp4");
   StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=3 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
   StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=3 "+
    "-f lavfi -i sine=frequency=440:sample_rate=48000:duration=1.25 -f lavfi -i sine=frequency=880:sample_rate=48000:duration=1.75 "+
    "-filter_complex [1:a][2:a]concat=n=2:v=0:a=1[a] -map 0:v -map [a] -c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(media),CancellationToken.None);
   var doc=StudioMedia.Import(screen);
   var overlay=ProjectVideo.Probe(media);
   overlay.Start=.6;overlay.SourceStart=.2;overlay.Duration=.85;
   doc.VideoClips.Add(overlay);
   string headId=DetachOverlayAudio(doc,overlay),group=overlay.DetachedAudioGroup;
   var head=doc.AudioClips.Single();head.Start=.48;head.SourceStart=.05;head.Duration=.22;head.Volume=.52;
   head.FadeIn=.03;head.FadeOut=.02;
   var tail=head.Copy();tail.Id=Guid.NewGuid().ToString("N");tail.Start=1.48;tail.SourceStart=1.37;tail.Duration=.42;
   tail.Volume=.71;tail.FadeIn=.06;tail.FadeOut=.04;doc.AudioClips.Add(tail);
   string tailId=tail.Id,videoId=overlay.Id;
   Action<EditDocument,double,double> checkEdits=(d,a,b)=>{
    var first=d.AudioClips.Single(track=>track.Id==headId);var last=d.AudioClips.Single(track=>track.Id==tailId);
    RequireMcp(d.AudioClips.Count==2&&first.DetachedVideoGroup==group&&last.DetachedVideoGroup==group&&
     Math.Abs(first.Start-a)<1e-8&&Math.Abs(last.Start-b)<1e-8&&Math.Abs(first.Duration-.22)<1e-8&&Math.Abs(last.Duration-.42)<1e-8&&
     first.SourceStart==.05&&last.SourceStart==1.37&&first.Volume==.52&&last.Volume==.71&&
     first.FadeIn==.03&&first.FadeOut==.02&&last.FadeIn==.06&&last.FadeOut==.04,
     "cross-track move preserves edited source offsets, gains, fades, IDs, lengths and relative spacing");
   };
   var shared=EditDocument.Deserialize(doc.Serialize());
   PromoteVideoLayer(doc,videoId,1.4);
   string onMain=Path.Combine(run,"promoted.dogscwin");doc.Save(onMain);var promoted=EditDocument.ReadProject(onMain);
   RequireMcp(promoted.Cuts.Single(c=>c.Id==videoId).DetachedPrimaryAudio==group&&Math.Abs(promoted.Length-3.85)<.02,
    "promoted main video keeps its separated audio after reopen");
   checkEdits(promoted,1.28,2.28);
   string mainMp4=Path.Combine(run,"promoted.mp4");
   StudioRenderer.Export(promoted,mainMp4,90,30,(p,m)=>{},CancellationToken.None);
   byte[] mainAudio=DecodeSystemAudio(mainMp4);
   RequireMcp(SystemTone(mainAudio,1.39,440)>.008&&SystemTone(mainAudio,2.60,880)>.008&&
    SystemTone(mainAudio,1.8,440)<.004,"the main-track export preserves the head and tail without duplicate embedded audio");
   var overflow=EditDocument.Deserialize(promoted.Serialize());
   var longAudio=overflow.AudioClips.Single(a=>a.Id==tailId);
   longAudio.Start=.2;longAudio.SourceStart=.05;longAudio.Duration=3.2;longAudio.PlaybackRate=.8;
   longAudio.FadeIn=.06;longAudio.FadeOut=.4;
   overflow.Validate();
   byte[] originalMedia=File.ReadAllBytes(media);
   DemoteMainVideo(overflow,videoId,.2);
   // The same normalization runs on every committed editor edit.
   ProjectAudio.TrimToProgram(overflow);
   var innerTrim=EditDocument.Deserialize(overflow.Serialize());
   RippleCut(innerTrim,new List<CutRange>{new CutRange(1,1.2)});
   innerTrim.Validate();
   RequireMcp(Math.Abs(innerTrim.AudioClips.Single(a=>a.Id==tailId).Duration-3)<1e-8,
    "interior ripple removes only the deleted interval, preserving the detached overhang");
   var tailTrim=EditDocument.Deserialize(overflow.Serialize());
   RippleCut(tailTrim,new List<CutRange>{new CutRange(2.7,tailTrim.Length)});
   tailTrim.Validate();
   RequireMcp(Math.Abs(tailTrim.AudioClips.Single(a=>a.Id==tailId).End-tailTrim.Length)<1e-8,
    "an explicit tail deletion trims detached audio at the new programme edge");
   var zoomRipple=EditDocument.Deserialize(overflow.Serialize());
   zoomRipple.Zooms.Clear();
   var rippleZoom=new Zoom { Start=.5,End=1.3,Scale=2,Transition=.7,
    EnterDuration=.3,ExitDuration=.2,PreferredEnterDuration=.5,PreferredExitDuration=.4,EnterProgressOffset=.25,ExitProgressOffset=.5,ReturnAfterEnd=true,Easing="linear" };
   zoomRipple.Zooms.Add(rippleZoom);
   zoomRipple.Zooms.Add(new Zoom { Start=1.6,End=2,Scale=2,ReturnAfterEnd=true });
   string zoomRippleBefore=zoomRipple.Serialize();
   RippleCut(zoomRipple,new List<CutRange>{new CutRange(.45,.65)});
   zoomRipple.Validate();
   RequireMcp(Math.Abs(rippleZoom.Start-.45)<1e-8&&Math.Abs(rippleZoom.EnterDuration.Value-.5)<1e-8&&
    Math.Abs(rippleZoom.ExitDuration.Value-.3)<1e-8,
    "ripple through a manual zoom entrance restarts its authored clock and fits the return to its successor");
   using(var evaluation=new MotionEvaluator(zoomRipple))
    RequireMcp(evaluation.At(.45001).Zoom<1.01&&evaluation.At(.70).Zoom>1.45&&evaluation.At(.70).Zoom<1.55,
     "ripple restarts at the near-side pose instead of jumping to the discarded far-side phase");
   RequireMcp(rippleZoom.EnterProgressOffset==0&&rippleZoom.ExitProgressOffset==.5,
    "removing only the original entrance start resets just that transition offset");
   var keptEntry=EditDocument.Deserialize(zoomRippleBefore);
   RippleCut(keptEntry,new List<CutRange>{new CutRange(.60,.70)});
   var keptEntryZoom=keptEntry.Zooms.Single(z=>z.Id==rippleZoom.Id);
   using(var evaluation=new MotionEvaluator(keptEntry))
    RequireMcp(keptEntryZoom.EnterProgressOffset==.25&&Math.Abs(evaluation.At(.5).Zoom-1.25)<1e-8,
     "interior deletion preserves the retained entrance start's offset and evaluated pose");
   var removedReturn=EditDocument.Deserialize(zoomRippleBefore);
   RippleCut(removedReturn,new List<CutRange>{new CutRange(1.2,1.4)});
   var removedReturnZoom=removedReturn.Zooms.Single(z=>z.Id==rippleZoom.Id);
   using(var evaluation=new MotionEvaluator(removedReturn))
    RequireMcp(removedReturnZoom.EnterProgressOffset==.25&&removedReturnZoom.ExitProgressOffset==0&&
     evaluation.At(removedReturnZoom.End+.0001).Zoom>1.99,"removed return start restarts from the retained held pose");
   var keptReturn=EditDocument.Deserialize(zoomRippleBefore);
   RippleCut(keptReturn,new List<CutRange>{new CutRange(1.36,1.45)});
   string keptReturnPath=Path.Combine(run,"zoom-ripple-offsets.dogscwin");
   keptReturn.Save(keptReturnPath);
   keptReturn=EditDocument.ReadProject(keptReturnPath);
   var keptReturnZoom=keptReturn.Zooms.Single(z=>z.Id==rippleZoom.Id);
   using(var evaluation=new MotionEvaluator(keptReturn))
    RequireMcp(keptReturnZoom.ExitProgressOffset==.5&&Math.Abs(evaluation.At(keptReturnZoom.End+.0001).Zoom-1.5)<.001,
     "return offset survives middle deletion, project save and reopen when return start survives");
   var restoredReturn=EditDocument.Deserialize(zoomRippleBefore);
   var restoredReturnZoom=restoredReturn.Zooms.Single(z=>z.Id==rippleZoom.Id);
   restoredReturnZoom.ExitDuration=0;
   RippleCut(restoredReturn,new List<CutRange>{new CutRange(.1,.2)});
   RequireMcp(restoredReturnZoom.ExitProgressOffset==0&&restoredReturnZoom.ExitDuration>0,
    "reviving a previously dormant return discards its stale phase offset");
   var reordered=EditDocument.Deserialize(overflow.Serialize());
   var oldFirst=reordered.Cuts[0];
   RequireMcp(reordered.Cuts.Count>1,"demotion leaves multiple primary clips to reorder");
   var music=new AudioClip{Path=media,Name="Reorder music",Kind="music",Start=.05,Duration=.23,
    SourceStart=.12,SourceDuration=3,Volume=.4,FadeIn=.03,FadeOut=.04};
   var effect=new AudioClip{Path=media,Name="Reorder effect",Kind="effect",Start=oldFirst.Length+.04,Duration=.2,
    SourceStart=1.3,SourceDuration=3,Volume=.6};
   var recordingAudio=new AudioClip{Path=media,Name="Recording clock",Kind="effect",FollowsRecording=true,Duration=3,SourceDuration=3};
   reordered.AudioClips.AddRange(new[]{music,effect,recordingAudio});
   ApplyPrimaryOrder(reordered,reordered.Cuts.Skip(1).Concat(new[]{oldFirst}).ToList());
   RequireMcp(Math.Abs(music.Start-(reordered.Length-oldFirst.Length+.05))<1e-8&&
    Math.Abs(effect.Start-.04)<1e-8&&music.Duration==.23&&music.SourceStart==.12&&music.FadeIn==.03&&music.FadeOut==.04&&
    effect.Duration==.2&&effect.SourceStart==1.3&&recordingAudio.Start==0&&recordingAudio.Duration==3,
    "music and effects follow their primary start owners independently of recording-clock sound");
   reordered.Validate();
   var movedAudio=reordered.AudioClips.Single(a=>a.Id==tailId);
   RequireMcp(Math.Abs(movedAudio.Start-(reordered.Length-oldFirst.Length))<1e-8&&
    Math.Abs(movedAudio.End-reordered.Length)<1e-8&&movedAudio.SourceStart==.05,
    "primary reorder follows the old start owner and uses the new programme boundary");
   var videoOrder=StudioMedia.Import(screen);
   videoOrder.Cuts=new List<Cut>{new Cut{End=1},new Cut{Start=1,End=3}};
   var linkedOverlay=ProjectVideo.Probe(media);
   linkedOverlay.Start=.2;linkedOverlay.Duration=.5;linkedOverlay.SourceStart=.1;
   linkedOverlay.ReattachedAudio=new List<LinkedVideoAudioPart>{
    new LinkedVideoAudioPart{SourceStart=.1,SourceEnd=.6,MediaStart=.1,MediaPath=media,MediaDuration=3,Volume=.8}
   };
   var nativeOverlay=ProjectVideo.Probe(media);
   nativeOverlay.Start=1.2;nativeOverlay.Duration=.5;nativeOverlay.SourceStart=1.4;
   videoOrder.VideoClips.AddRange(new[]{linkedOverlay,nativeOverlay});
   var htmlAudio=new AudioClip{Path=media,Name="HTML soundtrack",Kind="effect",Start=.75,Duration=.5,SourceStart=1.4,SourceDuration=3};
   var floatingHtml=new HtmlMotionClip{Name="Reordered HTML",Html="<html><body style='margin:0;background:#ff00ff'></body></html>",
    Start=.75,Duration=.5,SourceStart=1.4,SourceDuration=3,AudioId=htmlAudio.Id};
   videoOrder.AudioClips.Add(htmlAudio);
   videoOrder.MotionClips.Add(floatingHtml);
   string stickerPath=Path.Combine(run,"yellow-sticker.png");
   using(var stickerImage=new System.Drawing.Bitmap(16,16))
   using(var painter=System.Drawing.Graphics.FromImage(stickerImage)){
    painter.Clear(System.Drawing.Color.Yellow);
    stickerImage.Save(stickerPath,System.Drawing.Imaging.ImageFormat.Png);
   }
   var sticker=OverlayClip.Image(stickerPath,.02,.19);
   sticker.Animation="none";sticker.ExitAnimation="none";sticker.Shadow=0;sticker.BackdropBlur=0;
   videoOrder.Overlays.Add(sticker);
   var edgeSticker=sticker.Copy();edgeSticker.Id=Guid.NewGuid().ToString("N");
   edgeSticker.Start=.92;edgeSticker.End=1.25;edgeSticker.X=.15;
   edgeSticker.Animation="pop";edgeSticker.Enter=.3;edgeSticker.Exit=.22;
   videoOrder.Overlays.Add(edgeSticker);
   ApplyPrimaryOrder(videoOrder,videoOrder.Cuts.AsEnumerable().Reverse().ToList());
   RequireMcp(Math.Abs(sticker.Start-2.02)<1e-8&&Math.Abs(sticker.End-2.19)<1e-8&&
    Math.Abs(edgeSticker.Start-2.92)<1e-8&&edgeSticker.End==3&&edgeSticker.Enter==.3&&edgeSticker.Exit==.22,
    "stickers follow their start owner, shorten at the programme edge and keep authored transition lengths");
   RequireMcp(Math.Abs(floatingHtml.Start-2.75)<1e-8&&Math.Abs(floatingHtml.Duration-.25)<1e-8&&
    floatingHtml.SourceStart==1.4&&htmlAudio.Start==floatingHtml.Start&&htmlAudio.Duration==floatingHtml.Duration,
    "floating HTML and soundtrack move together and clip at the programme edge without seeking");
   videoOrder.Validate();
   RequireMcp(Math.Abs(linkedOverlay.Start-2.2)<1e-8&&Math.Abs(nativeOverlay.Start-.2)<1e-8&&
    linkedOverlay.SourceStart==.1&&nativeOverlay.SourceStart==1.4&&linkedOverlay.ReattachedAudio.Single().SourceEnd==.6,
    "video reorder moves the placement and retains source-linked audio coordinates");
   string videoOrderProject=Path.Combine(run,"reordered-video.dogscwin"),videoOrderMp4=Path.Combine(run,"reordered-video.mp4");
   videoOrder.Save(videoOrderProject);
   StudioRenderer.Export(EditDocument.ReadProject(videoOrderProject),videoOrderMp4,90,30,(p,m)=>{},CancellationToken.None);
   using(var stickerFrameBytes=new MemoryStream(StudioMedia.Frame(videoOrderMp4,2.1,160)))
   using(var stickerFrame=new System.Drawing.Bitmap(stickerFrameBytes)){
    var pixel=stickerFrame.GetPixel(stickerFrame.Width/2,stickerFrame.Height/2);
    RequireMcp(pixel.R>160&&pixel.G>160&&pixel.B<80,"reordered sticker appears in the saved and reopened MP4");
   }
   byte[] reorderedAudio=DecodeSystemAudio(videoOrderMp4);
   RequireMcp(SystemTone(reorderedAudio,.3,880)>.015&&SystemTone(reorderedAudio,2.3,440)>.015&&
    SystemTone(reorderedAudio,1.4,880)<.005&&SystemTone(reorderedAudio,2.83,880,.08)>.015,
    "both video audio sources and the HTML soundtrack move with their respective overlays");
   using(var htmlBytes=new MemoryStream(StudioMedia.Frame(videoOrderMp4,2.85,160)))
   using(var htmlFrame=new System.Drawing.Bitmap(htmlBytes)){
    var pixel=htmlFrame.GetPixel(htmlFrame.Width/2,htmlFrame.Height/2);
    RequireMcp(pixel.R>150&&pixel.B>150&&pixel.G<80,"reordered HTML appears with its soundtrack near the MP4 tail");
   }
   using(var frameBytes=new MemoryStream(StudioMedia.Frame(videoOrderMp4,2.35,160)))
   using(var frame=new System.Drawing.Bitmap(frameBytes)){
    var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
    RequireMcp(pixel.B>150&&pixel.R<70,"reordered overlay picture reaches its new position in the MP4");
   }
   var captions=StudioMedia.Import(screen);
   captions.Cuts=new List<Cut>{new Cut{End=1},new Cut{Start=1,End=2},new Cut{Start=2,End=3}};
   var firstCue=new SubtitleCue{Text="First matching subtitle",Secondary="Translation",Start=.1,End=.6};
   var secondCue=new SubtitleCue{Text="B",Start=1.8,End=2.5};
   captions.Subtitles.AddRange(new[]{firstCue,secondCue});
   var zoomA=new Zoom{Start=.1,End=.6,Scale=2.4,ReturnAfterEnd=true,EnterDuration=.08,ExitDuration=.2};
   var zoomB=new Zoom{Start=1.8,End=2.5,Scale=1.8,ReturnAfterEnd=true,EnterDuration=.5,ExitDuration=.2};
   captions.Zooms.AddRange(new[]{zoomA,zoomB});
   var screenA=new ScreenMotionClip{Start=.1,End=.6,PostRoll=true,Transition=.08,Return=.2,Target=new ScreenMotionState{Scale=1.8}};
   var screenB=new ScreenMotionClip{Start=1.8,End=2.5,PostRoll=true,Transition=.5,Return=.2,
    PreferredLeadInDuration=.5,LeadOffset=.2,Target=new ScreenMotionState{Scale=1.4}};
   captions.ScreenMotions.AddRange(new[]{screenA,screenB});
   var camera=ProjectVideo.Probe(media);
   camera.IsCamera=true;camera.HasAudio=false;camera.Duration=3;camera.Width=.25;
   captions.VideoClips.Add(camera);
   var cameraA=new CameraMove{Start=.1,End=.6,MacTiming=true,Enter=.08,Exit=.2,Width=.55};
   var cameraB=new CameraMove{Start=1.8,End=2.5,MacTiming=true,Enter=.5,Exit=.2,
    PreferredLeadInDuration=.5,LeadOffset=.2,Width=.4};
   captions.CameraMoves.AddRange(new[]{cameraA,cameraB});
   ApplyPrimaryOrder(captions,new List<Cut>{captions.Cuts[1],captions.Cuts[0],captions.Cuts[2]});
   RequireMcp(Math.Abs(zoomA.Start-1.1)<1e-8&&Math.Abs(zoomB.Start-.8)<1e-8&&
    Math.Abs(zoomB.End-zoomA.Start)<1e-8&&Math.Abs(zoomB.EnterDuration.Value-.3)<1e-8,
    "manual zoom reorder moves by start owner and fits the earlier hold and entry to the next zoom");
   RequireMcp(Math.Abs(firstCue.Start-1.1)<1e-8&&Math.Abs(secondCue.Start-.8)<1e-8&&
    Math.Abs(secondCue.End-1.5)<1e-8,"primary reorder can retain overlapping subtitles");
   string captionProject=Path.Combine(run,"reordered-captions.dogscwin");
   RequireMcp(Math.Abs(screenA.Start-1.1)<1e-8&&Math.Abs(screenB.Start-.8)<1e-8&&
    Math.Abs(screenB.End-screenA.Start)<1e-8&&Math.Abs(screenB.Transition-.3)<1e-8&&
    screenB.PreferredLeadInDuration==.5&&screenB.LeadOffset==.2,
    "screen motion reorder fits the overlapping hold without overwriting its authored intent");
   RequireMcp(Math.Abs(cameraA.Start-1.1)<1e-8&&Math.Abs(cameraB.Start-.8)<1e-8&&
    Math.Abs(cameraB.End-cameraA.Start)<1e-8&&Math.Abs(cameraB.Enter-.3)<1e-8&&
    cameraB.PreferredLeadInDuration==.5&&cameraB.LeadOffset==.2,
    "camera motion reorder fits the earlier hold and keeps its authored entry intent");
   captions.Save(captionProject);captions=EditDocument.ReadProject(captionProject);
   RequireMcp(Math.Abs(ProjectVideo.CameraBounds(captions,.3,160,90).Value.Width-40)<.1&&
    Math.Abs(ProjectVideo.CameraBounds(captions,1.45,160,90).Value.Width-88)<.1,
    "camera preview bounds reach the reordered target after reopen");
   RequireMcp(ScreenMotionModels.At(captions,.3).Scale==1&&ScreenMotionModels.At(captions,1.45).Scale>1.79,"reopened screen motion reaches its target at the new time");
   using(var evaluator=new MotionEvaluator(captions)){
    RequireMcp(evaluator.At(.3).Zoom<1.01&&evaluator.At(1.45).Zoom>2.3,
     "reopened manual zoom is inactive at its old time and reaches its target at the new time");
   }
   var restoredZoom=captions.Zooms.Single(z=>z.Id==zoomB.Id);
   RequireMcp(Math.Abs(restoredZoom.EnterDuration.Value-.3)<1e-8&&restoredZoom.PreferredEnterDuration==.5&&
    restoredZoom.PreferredExitDuration==.2,"reopen retains the effective and authored zoom durations separately");
   var directPhase=new Zoom {Start=.2,End=.8,EnterDuration=.2,ExitDuration=.2,
    EnterProgressOffset=.25,ExitProgressOffset=.50,ReturnAfterEnd=true};
   var directDoc=EditDocument.Deserialize(captions.Serialize());directDoc.Zooms.Clear();directDoc.Zooms.Add(directPhase);
   SetDirectZoomBounds(directDoc,directPhase,EditDocument.Clamp(directPhase.Start+0,0,directPhase.End-.1),directPhase.End);
   RequireMcp(directPhase.EnterProgressOffset==.25&&directPhase.ExitProgressOffset==.50,
    "a zero snapped handle delta preserves both zoom phase offsets");
   PatchTimelineObject(directDoc,directPhase.Id,new Dictionary<string,object>{{"startTime",.3d}});
   RequireMcp(directPhase.EnterProgressOffset==0&&directPhase.ExitProgressOffset==.50,
    "direct start resize resets entrance only");
   directPhase.EnterProgressOffset=.25;
   PatchTimelineObject(directDoc,directPhase.Id,new Dictionary<string,object>{{"endTime",.9d}});
   RequireMcp(directPhase.EnterProgressOffset==.25&&directPhase.ExitProgressOffset==0,
    "direct end resize resets return only");
   directPhase.ExitProgressOffset=.50;
   directPhase.PreferredEnterDuration=.42;directPhase.EnterDuration=.23;
   directPhase.PreferredExitDuration=.35;directPhase.ExitDuration=.17;
   PatchTimelineObject(directDoc,directPhase.Id,new Dictionary<string,object>{{"startTime",.3d},{"endTime",.9d},{"scale",2d}});
   RequireMcp(directPhase.EnterDuration==.23&&directPhase.ExitDuration==.17&&directPhase.PreferredEnterDuration==.42&&directPhase.PreferredExitDuration==.35,
    "same-bound MCP update does not silently refit dormant or shortened zoom durations");
   RequireMcp(directPhase.EnterProgressOffset==.25&&directPhase.ExitProgressOffset==.50,
    "unchanged bounds and visual-only edits preserve both phase offsets");
   PatchTimelineObject(directDoc,directPhase.Id,new Dictionary<string,object>{{"startTime",.4d},{"endTime",1d}});
   RequireMcp(directPhase.EnterProgressOffset==0&&directPhase.ExitProgressOffset==0,
    "a real whole-zoom move resets both phase offsets");
   PatchTimelineObject(captions,zoomB.Id,new Dictionary<string,object>{{"startTime",2d},{"endTime",2.6d}});
   RequireMcp(restoredZoom.EnterDuration==.5&&restoredZoom.ExitDuration==.2,
    "moving the zoom into a wider window restores the authored transition durations");
   PatchTimelineObject(captions,zoomB.Id,new Dictionary<string,object>{{"enterDuration",0d},{"endTime",2.7d}});
   RequireMcp(restoredZoom.PreferredEnterDuration==0&&restoredZoom.EnterDuration==0,
    "an explicitly zero transition remains zero after refitting");
   var editArgs=new Dictionary<string,object>{{"cues",new System.Collections.ArrayList{
    new Dictionary<string,object>{{"id",firstCue.Id},{"text","Updated priority caption"}}}}};
   EditCaptions(captions,editArgs,false);
   RequireMcp(captions.Subtitles[0].Id==firstCue.Id&&captions.Subtitles[0].Secondary=="Translation",
    "reopen and text editing preserve the original subtitle precedence and translation");
   using(var bitmap=new System.Drawing.Bitmap(320,180))
   using(var painter=System.Drawing.Graphics.FromImage(bitmap)){
    var overlap=SubtitleTrack.Draw(painter,captions,1.2,320,180,false);
    var firstOnly=SubtitleTrack.Draw(painter,captions,1.55,320,180,false);
    var secondOnly=SubtitleTrack.Draw(painter,captions,.9,320,180,false);
    RequireMcp(overlap.HasValue&&overlap==firstOnly&&overlap!=secondOnly,
     "overlapping captions render the first matching subtitle in authored order");
   }
   var effects=StudioMedia.Import(screen);
   effects.Cuts=new List<Cut>{new Cut{End=1},new Cut{Start=1,End=3}};
   var blur=new OverlayClip{Kind="blur",Start=.2,End=.55,X=.2,Y=.2,Width=.5,Height=.5};
   var focus=new OverlayClip{Kind="spotlight",Start=1.2,End=1.65,X=.2,Y=.2,Width=.4,Height=.4,Dimming=.5};
   effects.Overlays.AddRange(new[]{blur,focus});
   ApplyPrimaryOrder(effects,effects.Cuts.AsEnumerable().Reverse().ToList());
   string effectProject=Path.Combine(run,"reordered-effects.dogscwin");
   effects.Save(effectProject);effects=EditDocument.ReadProject(effectProject);
   RequireMcp(effects.Overlays.Select(o=>o.Id).SequenceEqual(new[]{focus.Id,blur.Id})&&
    Math.Abs(effects.Overlays[0].Start-.2)<1e-8&&Math.Abs(effects.Overlays[1].Start-2.2)<1e-8,
    "blur and spotlight follow opposite primary segments and remain ordered after reopening");
   using(var sourceImage=new System.Drawing.Bitmap(160,90))
   using(var painter=System.Drawing.Graphics.FromImage(sourceImage)){
    painter.Clear(System.Drawing.Color.White);
    var pose=new Pose();
    var layout=SceneLayout.Make(effects,160,90,pose,.3);
    EffectRenderer.Spotlights(painter,effects,.3,layout,pose,160,90);
    RequireMcp(sourceImage.GetPixel(0,0).R<180,"spotlight dims the new output time");
    painter.Clear(System.Drawing.Color.White);
    EffectRenderer.Spotlights(painter,effects,1.3,layout,pose,160,90);
    RequireMcp(sourceImage.GetPixel(0,0).R==255,"spotlight leaves its old output time clear");
    using(var early=EffectRenderer.ApplyBlur(sourceImage,effects,.3))
    using(var late=EffectRenderer.ApplyBlur(sourceImage,effects,2.3)){
     RequireMcp(early==null&&late!=null,"only the remapped time activates blur");
    }
   }
   string overflowProject=Path.Combine(run,"overflow.dogscwin");
   overflow.Save(overflowProject);
   overflow=EditDocument.ReadProject(overflowProject);
   longAudio=overflow.AudioClips.Single(a=>a.Id==tailId);
   RequireMcp(longAudio.Start==0&&longAudio.Duration==3.2&&longAudio.SourceStart==.05&&longAudio.PlaybackRate==.8&&
    longAudio.FadeIn==.06&&longAudio.FadeOut==.4&&longAudio.End>overflow.Length,
    "detached audio longer than the remaining programme keeps its timing and fades after reopen");
   string overflowMp4=Path.Combine(run,"overflow.mp4");
   StudioRenderer.Export(overflow,overflowMp4,90,30,(p,m)=>{},CancellationToken.None);
   byte[] overflowAudio=DecodeSystemAudio(overflowMp4);
   RequireMcp(Math.Abs(StudioMedia.Import(overflowMp4).Duration-3)<.07&&
    SystemTone(overflowAudio,2.86,880,.06)>.006&&originalMedia.SequenceEqual(File.ReadAllBytes(media)),
    "actual MP4 ends with the programme while the detached tone and original media remain intact");
   DemoteMainVideo(promoted,videoId,2.15);
   string onOverlay=Path.Combine(run,"demoted.dogscwin");promoted.Save(onOverlay);var demoted=EditDocument.ReadProject(onOverlay);
   RequireMcp(demoted.VideoClips.Single().DetachedAudioGroup==group&&Math.Abs(demoted.Length-3)<.02,
    "demoted overlay retains the detached group after reopening");
   checkEdits(demoted,1.58,2.58);
   string output=Path.Combine(run,"demoted.mp4");
   StudioRenderer.Export(demoted,output,90,30,(p,m)=>{},CancellationToken.None);
   byte[] actual=DecodeSystemAudio(output);
   double heardHead=SystemTone(actual,1.68,440),heardTail=SystemTone(actual,2.89,880),edgeTail=SystemTone(actual,2.96,880,.035);
   RequireMcp(heardHead>.008&&heardTail>.008&&edgeTail>.008&&edgeTail<heardTail&&SystemTone(actual,2.35,440)<.004&&SystemTone(actual,2.35,880)<.004&&
    Math.Abs(StudioMedia.Import(output).Duration-3)<.07,"the tail reaches the real MP4 programme edge without fading early or duplicating the soundtrack");
   // A group still owned by another occurrence must remain anchored on the programme timeline.
   var sibling=shared.VideoClips.Single().Copy();sibling.Id=Guid.NewGuid().ToString("N");sibling.Start=2.1;sibling.Duration=.3;
   shared.VideoClips.Add(sibling);
   PromoteVideoLayer(shared,videoId,1.4);checkEdits(shared,.48,1.48);
   var mixedRoles=EditDocument.Deserialize(shared.Serialize());
   foreach(bool fromMain in new[]{true,false}){
    var candidate=EditDocument.Deserialize(mixedRoles.Serialize());
    var primary=candidate.Cuts.Single(c=>c.Id==videoId);
    var secondary=candidate.VideoClips.Single();
    if(fromMain)ReattachPrimaryAudio(candidate,primary);else ReattachOverlayAudio(candidate,secondary);
    candidate.Validate();
    RequireMcp(candidate.AudioClips.Count==0&&primary.DetachedPrimaryAudio==null&&secondary.DetachedAudioGroup==null&&
     primary.ReattachedPrimaryAudio.Count==2&&secondary.ReattachedAudio.Count==2,
     "reattaching from either role restores both owners and consumes the detached group once");
   }
   DemoteMainVideo(shared,videoId,2.15);checkEdits(shared,.48,1.48);
   string sharedProject=Path.Combine(run,"shared-group.dogscwin"),sharedMp4=Path.Combine(run,"shared-group.mp4");
   shared.Save(sharedProject);var reopenedShared=EditDocument.ReadProject(sharedProject);
   RequireMcp(reopenedShared.VideoClips.Count(v=>v.DetachedAudioGroup==group)==2,"both occurrences keep the shared group after reopening");
   StudioRenderer.Export(reopenedShared,sharedMp4,90,30,(p,m)=>{},CancellationToken.None);
   byte[] pcmShared=DecodeSystemAudio(sharedMp4);
   RequireMcp(SystemTone(pcmShared,.56,440)>.008&&SystemTone(pcmShared,1.7,880)>.008&&
    SystemTone(pcmShared,2.35,440)<.004,"a shared detached group plays at its original location without duplicate audio");
   string report="PASS: edited detached audio (two ranges), both cross-track moves, programme-edge group shift, preserved overflow and primary reorder of detached audio, music, sound effects, blur/spotlight, stickers, subtitles, manual zooms and authored durations, screen/camera motion and video/HTML overlays, shared-group anchoring and reattachment, reopen and MP4 spectral checks. "+
    "Demoted head="+heardHead.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+
    ", tail="+heardTail.ToString("0.000",System.Globalization.CultureInfo.InvariantCulture)+"\n"+run;
   File.WriteAllText(Path.Combine(run,"results.txt"),report);Console.WriteLine(report);
  }

  static async Task VerifyOverlayAudioDetach(string folder){
   string root=Path.Combine(folder,"overlay-audio-roundtrip");Directory.CreateDirectory(root);
   string screen=Path.Combine(root,"screen.mp4"),overlay=Path.Combine(root,"overlay.mp4"),
    separated=Path.Combine(root,"separated.m4a"),reattached=Path.Combine(root,"reattached.m4a");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2.3 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=2 -f lavfi -i sine=frequency=440:duration=1 "+
     "-f lavfi -i sine=frequency=880:duration=1 -filter_complex [1:a][2:a]concat=n=2:v=0:a=1[a] -map 0:v -map [a] "+
     "-c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(overlay),CancellationToken.None);
    byte[] original=File.ReadAllBytes(overlay);
    VerifyStickerCameraPrivacy(StudioMedia.Import(screen),root);
    var doc=StudioMedia.Import(screen);var video=ProjectVideo.Probe(overlay);
    video.Start=.3;video.Duration=1.8;video.Volume=.62;doc.VideoClips.Add(video);
    DetachOverlayAudio(doc,video);doc.AudioClips.Single().Start=.08;ReattachOverlayAudio(doc,video);
    RequireMcp(video.ReattachedAudio==null&&video.DetachedAudioGroup==null&&Math.Abs(video.Volume-.62)<1e-8,
     "moving unedited overlay sound restores native playback and original gain");
    RequireMcp(IsVisualTransferDrop(false,166,30,72,150,250)&&IsVisualTransferDrop(true,70,100,187,150,250)&&
     !IsVisualTransferDrop(true,70,100,121,150,250)&&!IsVisualTransferDrop(false,165,165,74,150,250),
     "cross-track drag requires crossing the actual main/overlay boundaries, not dropping on zoom or outside the timeline");
    RequireMcp(Math.Abs(VisualTransferTime(.5,130,175,150)-.8)<1e-8,"cross-track drag preserves the original handhold offset");
    var transfer=EditDocument.Deserialize(doc.Serialize());
    var moving=transfer.VideoClips.Single();
    moving.MainTrackStyle=ReadMacTrackStyle(transfer,new Dictionary<string,object>{
     {"mainTrackStyle",new Dictionary<string,object>{{"usesFrameStyle",true},{"sceneStyle",new Dictionary<string,object>{{"presetName","Pinned scene"}}}}}
    },root,Path.Combine(root,"cache"));
    moving.MainTrackStyle.Canvas=new Appearance{Background="video",VideoBackgroundPath=overlay};
    string rebased=Path.Combine(root,"scene-portable","scene.dogscwin");
    Directory.CreateDirectory(Path.GetDirectoryName(rebased));transfer.Save(rebased);
    var reopenedScene=EditDocument.ReadProject(rebased).VideoClips.Single().MainTrackStyle.Canvas;
    RequireMcp(reopenedScene.VideoBackgroundPath.StartsWith(Path.Combine(Path.GetDirectoryName(rebased),"assets"),StringComparison.OrdinalIgnoreCase)&&
     File.ReadAllBytes(reopenedScene.VideoBackgroundPath).SequenceEqual(File.ReadAllBytes(overlay)),
      "hidden main-track styling owns its backdrop asset when saving an overlay occurrence");
    var oldGeometry=moving.Copy();
    ReadMacVideoOrigin(oldGeometry,new Dictionary<string,object>{{"position",new Dictionary<string,object>{{"x",.31},{"y",.2}}},{"width",.37},{"maskShape","circle"}});
    RequireMcp(Math.Abs(oldGeometry.Width-.37)<1e-8&&Math.Abs(oldGeometry.X-.31)<1e-8,"Mac saved overlay origin preserves geometry independently of the main role");
    var movingId=DetachOverlayAudio(transfer,moving);
    var group=moving.DetachedAudioGroup;
    PromoteVideoLayer(transfer,moving.Id,.5);
    var promoted=transfer.Cuts.Single(c=>c.Id==moving.Id);
    RequireMcp(promoted.OverlayVideoOrigin!=null&&transfer.VideoClips.Count==0&&
     promoted.DetachedPrimaryAudio==group&&transfer.AudioClips.Single().Id==movingId&&promoted.MacScenePresetName=="Pinned scene","promotion preserves media identity and detached audio group");
    transfer=EditDocument.Deserialize(transfer.Serialize());transfer.Validate();
    DemoteMainVideo(transfer,moving.Id,.25);
    var returned=transfer.VideoClips.Single();
    RequireMcp(returned.DetachedAudioGroup==group&&Math.Abs(returned.Start-.25)<1e-8&&Math.Abs(returned.Width-moving.Width)<1e-8&&
     transfer.AudioClips.Single().Id==movingId,"moving back restores overlay geometry, placement and detached track identity");
    ReattachOverlayAudio(transfer,returned);
    RequireMcp(transfer.AudioClips.Count==0&&returned.ReattachedAudio==null&&Math.Abs(returned.Volume-.62)<1e-8,
     "untouched detached soundtrack still restores native mix after moving across both tracks");
    transfer.Validate();
    string broken=Path.Combine(root,"recovered.dogscproject");
    Directory.CreateDirectory(broken);
    string mainManifest=Path.Combine(broken,"project.json");
    File.WriteAllText(mainManifest,"{ deliberately damaged");
    File.Copy(screen,Path.Combine(broken,"screen.mp4"));
    string previousManifest=Path.Combine(broken,"project.previous.json");
    var previousDoc=new {version=27,title="Previous project",media=new {screen=new {relativePath="screen.mp4"}},
     timeline=new {mosaicClips=new[]{new {id="old-pixel-block",timing=new {startTime=.2,duration=.5},
      sourceRect=new {x=.2,y=.2,width=.3,height=.4},style="pixelation"}}}};
    File.WriteAllText(previousManifest,EditDocument.Serializer().Serialize(previousDoc));
    byte[] originalManifest=File.ReadAllBytes(mainManifest),archive=File.ReadAllBytes(previousManifest);
    var recovered=OpenMacTimeline(broken);
    RequireMcp(recovered.RecoveredMacPreviousRevision&&recovered.Overlays.Single().Kind=="blur"&&
     recovered.Cuts.Count==1&&File.ReadAllBytes(mainManifest).SequenceEqual(originalManifest)&&
     File.ReadAllBytes(previousManifest).SequenceEqual(archive),
     "damaged Mac manifest recovers from the previous local revision, migrates legacy pixelation to blur and leaves both files unchanged");
    string future=Path.Combine(root,"newer.dogscproject");Directory.CreateDirectory(future);
    File.WriteAllText(Path.Combine(future,"project.json"),"{\"version\":99}");
    File.Copy(previousManifest,Path.Combine(future,"project.previous.json"));
    bool futureRefused=false;
    try {ReadMacProject(future);}catch(InvalidDataException error){futureRefused=error.InnerException is NotSupportedException;}
    RequireMcp(futureRefused,"a newer Mac schema is unsupported and does not silently substitute an old backup");
    string footageOnly=Path.Combine(root,"footage-only.dogscproject");Directory.CreateDirectory(footageOnly);
    File.WriteAllText(Path.Combine(footageOnly,"project.json"),EditDocument.Serializer().Serialize(new {version=27,media=new {screen=new {relativePath="screen.mp4"}}}));
    var sourceManifest=ReadMacProject(footageOnly);
    RequireMcp(sourceManifest.ContainsKey("media")&&!sourceManifest.ContainsKey("timeline"),
     "recording-only Mac packages do not need an unrelated edit timeline");
    var importedMotion=StudioMedia.Import(screen);
    string imageFile=Path.Combine(root,"replace.png"),markup=Path.Combine(root,"original.dmhtml");
    File.WriteAllText(markup,"<html><body><img id=\"badge\"></body></html>");
    using(var bit=new System.Drawing.Bitmap(3,3)){bit.SetPixel(1,1,System.Drawing.Color.Blue);bit.Save(imageFile,System.Drawing.Imaging.ImageFormat.Png);}
    var configuration=new Dictionary<string,object>{
     {"motionPath","original.dmhtml"},{"fileDuration",1d},
     {"cameraSlot",new Dictionary<string,object>{{"aspect",1.77},{"x",.1},{"y",.2},{"width",.5},{"height",.6},{"radius",.12},{"aboveGraphics",false}}},
     {"elementEdits",new Dictionary<string,object>{{"badge",new Dictionary<string,object>{{"image","replace.png"},{"text",null},{"rotation",12d}}}}}
    };
    var htmlCut=ReadMacMainMotion(importedMotion,new Dictionary<string,object>{{"id","test-main-motion"}},configuration,root,Path.Combine(root,"image-cache"),.4,0,.35,1);
    InsertMainCut(importedMotion,.4,htmlCut);
    ProjectMotion.SyncSoundtracks(importedMotion);
    importedMotion.Validate();
    var loadedMotion=importedMotion.MotionClips.Single();
    var encoded=Map(RenderMotionEdits(importedMotion,loadedMotion.ElementEdits)["badge"]);
    RequireMcp(loadedMotion.CameraSlot!=null&&StringArg(encoded,"image").StartsWith("data:image/png;base64,")&&
     Math.Abs(McpNumber(encoded,"rotation")-12)<1e-8,"Mac main HTML motion keeps its camera slot and safe, project-owned replacement image");
    DemoteMainMotion(importedMotion,loadedMotion.Id,.2);
    RequireMcp(loadedMotion.CameraSlot!=null&&loadedMotion.MainId==null,"camera slot is preserved for an overlay again after leaving the main track");
    string portrait=Path.Combine(root,"portrait.mp4"),coveredMovie=Path.Combine(root,"cover.mp4");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=64x120:r=30:d=0.8 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(portrait),CancellationToken.None);
    var coverDoc=StudioMedia.Import(screen);var portraitLayer=ProjectVideo.Probe(portrait);
    portraitLayer.Start=.4;portraitLayer.Duration=.7;coverDoc.VideoClips.Add(portraitLayer);
    PromoteVideoLayer(coverDoc,portraitLayer.Id,.5);
    var coverCut=coverDoc.Cuts.Single(cl=>cl.Id==portraitLayer.Id);
    RequireMcp(coverCut.UsesCover&&StudioMedia.Filter(coverDoc,false).Contains("color=c=black"),
     "frame-free primary insert uses a clock frame while the full source reaches the cover compositor");
    StudioRenderer.Export(coverDoc,coveredMovie,90,30,(progress,text)=>{},CancellationToken.None,rangeStart:.55,rangeEnd:1.07);
    using(var bytes=new MemoryStream(StudioMedia.Frame(coveredMovie,.1,160)))using(var pixels=new System.Drawing.Bitmap(bytes)){
     var edge=pixels.GetPixel(5,42);
     RequireMcp(edge.B>140&&edge.R<35,"portrait main-track insert covers the viewport edge in actual MP4: "+edge.ToArgb());
    }
    var summaryDoc=StudioMedia.Import(screen);summaryDoc.CaptureMode="cameraOnly";
    var segment=summaryDoc.Cuts.Single();
    var later=segment.CopyRange(.9,segment.End);segment.End=.9;summaryDoc.Cuts.Add(later);
    var black=new Cut{Black=true,Start=0,End=.2};summaryDoc.Cuts.Add(black);
    var footage=Map(EditDocument.Serializer().DeserializeObject(EditDocument.Serializer().Serialize(ProjectFootage(summaryDoc,.25,1.9))));
    var mainRows=((System.Collections.IList)footage["mainTrack"]).Cast<object>().Select(Map).ToArray();
    var srcRows=((System.Collections.IList)footage["recordingSources"]).Cast<object>().Select(Map).ToArray();
    RequireMcp(mainRows.Length==1&&Math.Abs(McpNumber(mainRows[0],"start")-.25)<1e-8&&
     Math.Abs(McpNumber(mainRows[0],"end")-1.9)<1e-8&&srcRows.Length==1&&
     StringArg(srcRows[0],"captureMode")=="cameraOnly"&&!BooleanArg(srcRows[0],"screenRecording",true)&&BooleanArg(srcRows[0],"camera",false),
     "footage merges adjacent clips of the same source and reports camera-only without incorrectly describing screen capture");
    var edged=StudioMedia.Import(screen);
    var left=edged.Cuts.Single();var right=left.CopyRange(1.0,left.End);left.End=1;edged.Cuts.Add(right);
    edged.Subtitles.Add(new SubtitleCue{Text="Downstream",Start=1.2,End=1.8});
    ApplyPrimarySourceEdit(edged,left,.2,1,1.25);
    double delta=(1-.2)/1.25-1;
    RequireMcp(Math.Abs(edged.Subtitles.Single().Start-(1.2+delta))<1e-8&&edged.Cuts[0].Id==left.Id&&edged.Cuts[1].Id==right.Id,
     "manual and MCP source edits ripple downstream captions with unchanged clip identities");
    var inspect=Map(EditDocument.Serializer().DeserializeObject(EditDocument.Serializer().Serialize(InspectTimeline(edged,new HashSet<string>{right.Id},"inspect-fixture"))));
    var info=Map(((System.Collections.IList)inspect["objects"])[0]);
    RequireMcp(Math.Abs(McpNumber(info,"start")-.64)<1e-8&&Math.Abs(McpNumber(Map(info["source"]),"start")-1)<1e-8&&
     Map(info["availableSource"]).ContainsKey("end"),"timeline inspection exposes output placement separately from media-source timing");
    bool rejected=false;try{InspectTimeline(edged,new HashSet<string>{"stale"},"inspect-fixture");}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected,"timeline inspection rejects stale clip IDs instead of silently making them look absent");
    var chunks=new[]{
     "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"protocolVersion\":1}}",
     "{\"jsonrpc\":\"2.0\",\"id\":2,\"result\":{\"sessionId\":\"fixture-session\"}}",
     "{\"jsonrpc\":\"2.0\",\"id\":3,\"result\":{}}",
     "{\"jsonrpc\":\"2.0\",\"id\":31,\"method\":\"session/request_permission\",\"params\":{\"sessionId\":\"fixture-session\"}}",
     "{\"jsonrpc\":\"2.0\",\"id\":32,\"method\":\"fs/write_text_file\",\"params\":{\"path\":\"outside\"}}",
     "{\"jsonrpc\":\"2.0\",\"method\":\"session/update\",\"params\":{\"sessionId\":\"fixture-session\",\"update\":{\"sessionUpdate\":\"agent_message_chunk\",\"content\":{\"type\":\"text\",\"text\":\"hello\"}}}}",
     "{\"jsonrpc\":\"2.0\",\"id\":4,\"result\":{\"stopReason\":\"end_turn\"}}"
    };
    using(var input=new StringReader(String.Join("\n",chunks)))using(var output=new StringWriter()){
     string reply=EditorKimiAcp.RunProtocol(input,output,root,"test prompt",null,CancellationToken.None).GetAwaiter().GetResult();
     RequireMcp(reply=="hello"&&output.ToString().Contains("\"modeId\":\"plan\"")&&
      output.ToString().Contains("\"mcpServers\":[]")&&output.ToString().Contains("\"outcome\":\"cancelled\"")&&
      output.ToString().Contains("-32601")&&!output.ToString().Contains("allowAlways"),
      "native Kimi ACP protocol works with a mock, rejecting filesystem and tool requests while extracting reply");
    }
    string antigravityReply=String.Join("\n",new[]{
     "{\"event\":\"init\",\"conversation_id\":\"fixture\",\"init\":{\"permission_mode\":\"request-review\",\"tools\":[\"send_message\"]}}",
     "{\"event\":\"step_update\",\"step_update\":{\"step_index\":1,\"step_type\":\"agent_response\",\"text_delta\":\"hello\"}}",
     "{\"event\":\"result\",\"result\":{\"status\":\"SUCCESS\",\"conversation_id\":\"fixture\"}}"
    });
    using(var stream=new StringReader(antigravityReply))RequireMcp(EditorAntigravityCli.ReadResponse(stream,CancellationToken.None).GetAwaiter().GetResult()=="hello"&&
     EditorAntigravityCli.Arguments(null).Contains("--mode=plan")&&EditorAntigravityCli.ReviewAgent.Contains("commandExecutionPolicy: off"),
     "Antigravity review uses its real line format without permission bypass or tool grants");
    bool unsafeAgent=false;
    try{using(var mcpStream=new StringReader(antigravityReply.Replace("send_message","run_command"))){
     EditorAntigravityCli.ReadResponse(mcpStream,CancellationToken.None).GetAwaiter().GetResult();
    }}catch(InvalidDataException){unsafeAgent=true;}
    RequireMcp(unsafeAgent,"Antigravity review rejects a session offering unexpected tool access");
    var insertedAudio=StudioMedia.Import(screen);var withSound=ProjectVideo.Probe(overlay);
    withSound.Start=.1;withSound.Duration=.75;insertedAudio.VideoClips.Add(withSound);
    PromoteVideoLayer(insertedAudio,withSound.Id,.45);
    var authored=insertedAudio.Cuts.Single(c=>c.Id==withSound.Id);
    authored.AudioOverride=new SegmentAudioMix{SystemVolume=.65,IsMicrophoneMuted=true};
    string audible=Path.Combine(root,"inserted-audible.m4a"),muted=Path.Combine(root,"inserted-muted.m4a");
    ProjectAudio.Render(insertedAudio,audible,CancellationToken.None);
    authored.AudioOverride=new SegmentAudioMix{IsSystemMuted=true,MicrophoneVolume=1};
    ProjectAudio.Render(insertedAudio,muted,CancellationToken.None);
    RequireMcp(SystemTone(DecodeSystemAudio(audible),.6,440)>.012&&SystemTone(DecodeSystemAudio(muted),.6,440)<.002,
     "the inserted video's original audio is on its embedded soundtrack mix, independent of the microphone control");
    var motionDoc=StudioMedia.Import(screen);
    var drawable=new HtmlMotionClip{Name="Promote motion",Html="<html><body></body></html>",Start=.35,Duration=.45,SourceDuration=2,
     SourceStart=.15,PlaybackRate=1.5,X=.27,Y=.67,Width=.62};
    var sound=new AudioClip{Name="Motion soundtrack",Path=overlay,Kind="effect",SourceDuration=2,Duration=.45,Start=.35,SourceStart=.15};
    drawable.AudioId=sound.Id;motionDoc.AudioClips.Add(sound);motionDoc.MotionClips.Add(drawable);
    PromoteMotionLayer(motionDoc,drawable.Id,.5);
    RequireMcp(drawable.MainId==drawable.Id&&Math.Abs(drawable.Start-.5)<1e-8&&Math.Abs(drawable.Duration-.45)<1e-8&&
     Math.Abs(sound.Start-.5)<1e-8,"HTML motion promotes with its sound, source in and speed");
    motionDoc.Validate();
    DemoteMainMotion(motionDoc,drawable.Id,.2);
    RequireMcp(drawable.MainId==null&&Math.Abs(drawable.Start-.2)<1e-8&&Math.Abs(drawable.X-.27)<1e-8&&
     Math.Abs(drawable.PlaybackRate-1.5)<1e-8&&Math.Abs(sound.Start-.2)<1e-8,"HTML motion preserves position, speed and soundtrack after moving back");
    motionDoc.Validate();
    string stickerPath=Path.Combine(root,"sticker.png");
    using(var image=new System.Drawing.Bitmap(12,8)){image.SetPixel(3,3,System.Drawing.Color.Magenta);image.Save(stickerPath,System.Drawing.Imaging.ImageFormat.Png);}
    var stickerDoc=StudioMedia.Import(screen);var badge=OverlayClip.Image(stickerPath,.15,.75);
    var importedLook=new Dictionary<string,object>{{"position",new Dictionary<string,object>{{"x",.3},{"y",.52}}},
     {"width",.42},{"rotationDegrees",25d},{"opacity",.72},{"hidesCamera",true},{"animation","none"}};
    var badgeOrigin=badge.Copy();ApplyMacStickerLook(badgeOrigin,importedLook);
    RequireMcp(Math.Abs(badgeOrigin.X-.3)<1e-8&&Math.Abs(badgeOrigin.Width-.42)<1e-8&&badgeOrigin.Rotation==25&&
     Math.Abs(badgeOrigin.Opacity-.72)<1e-8&&badgeOrigin.HideCamera,"Mac main still's saved sticker origin retains presentation and camera privacy");
    badge.Rotation=.2;badge.Width=.45;stickerDoc.Overlays.Add(badge);
    PromoteStickerLayer(stickerDoc,badge.Id,.53,Path.Combine(root,"embedded"));
    var still=stickerDoc.Cuts.Single(c=>c.Id==badge.Id);
    RequireMcp(still.StillImagePath!=null&&File.Exists(still.StillImagePath)&&stickerDoc.Overlays.Count==0,"sticker becomes a project-owned main still");
    stickerDoc.Validate();
    DemoteMainStill(stickerDoc,badge.Id,.25);
    var restoredBadge=stickerDoc.Overlays.Single();
    RequireMcp(restoredBadge.Id==badge.Id&&restoredBadge.ImageData==badge.ImageData&&restoredBadge.Rotation==badge.Rotation&&
     restoredBadge.Width==badge.Width&&Math.Abs(restoredBadge.Start-.25)<1e-8,"sticker bytes, identity and overlay presentation survive main/overlay moves");
    stickerDoc.Validate();
    string gif=Path.Combine(root,"animated.gif");
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=20x20:r=10:d=0.4 -f lavfi -i color=c=blue:s=20x20:r=10:d=0.4 "+
     "-filter_complex [0:v][1:v]concat=n=2:v=1:a=0[out] -map [out] -loop 0 "+Media.Q(gif),CancellationToken.None);
    var animation=OverlayClip.Image(gif,.1,1.2);
    var animDoc=StudioMedia.Import(screen);animDoc.Overlays.Add(animation);
    File.Delete(gif);
    using(var evaluator=new MotionEvaluator(animDoc)){
     var first=evaluator.StickerImage(animation,.1).GetPixel(8,8);
     var second=evaluator.StickerImage(animation,.58).GetPixel(8,8);
     RequireMcp(first.R>180&&first.B<30&&second.B>140&&second.R<30,"GIF frames after original removal: "+first.ToArgb()+", "+second.ToArgb()+", payload="+(animation.AnimatedGif==null?0:animation.AnimatedGif.Length));
    }
    PromoteStickerLayer(animDoc,animation.Id,.4,Path.Combine(root,"animation-still"));
    var animatedStill=animDoc.Cuts.Single(c=>c.Id==animation.Id);
    RequireMcp(ReferenceEquals(animatedStill.OverlayStickerOrigin.AnimatedGif,animation.AnimatedGif),"main animated sticker retains embedded frame data");
    DemoteMainStill(animDoc,animation.Id,.2);
    RequireMcp(animDoc.Overlays.Single().AnimatedGif==animation.AnimatedGif,"animated GIF payload survives both track roles");
    string id=DetachOverlayAudio(doc,video);
    RequireMcp(video.DetachedAudioGroup!=null&&!ProjectAudio.VideoSound(video).Any()&&doc.AudioClips.Single().Id==id,
     "detaching silences video-owned playback without removing the independent audio");
    var piece=doc.AudioClips.Single();piece.SourceStart=1.1;piece.Start=.08;piece.Duration=.35;piece.Volume=.48;piece.FadeIn=.03;piece.PlaybackRate=1.25;
    var saved=EditDocument.Deserialize(doc.Serialize());
    RequireMcp(saved.AudioClips.Single().DetachedVideoGroup==saved.VideoClips.Single().DetachedAudioGroup,
     "detached association survives a saved project");
    ProjectAudio.Render(doc,separated,CancellationToken.None);
    var loose=DecodeSystemAudio(separated);
    RequireMcp(SystemTone(loose,.17,880)>.008&&SystemTone(loose,.62,440)<.003,
     "separated edited audio plays in its free track without duplicate video sound");
    ReattachOverlayAudio(doc,video);
    RequireMcp(video.DetachedAudioGroup==null&&video.ReattachedAudio.Count==1&&doc.AudioClips.Count==0&&
     Math.Abs(video.ReattachedAudio[0].SourceStart-1.1)<.00001&&Math.Abs(video.ReattachedAudio[0].Volume-.48)<.00001&&
     Math.Abs(ProjectAudio.VideoSound(video).Single().PlaybackRate-1.25)<.00001,
     "reattach returns surviving trims, fades and gain to the video source clock");
    ProjectAudio.Render(doc,reattached,CancellationToken.None);
    var linked=DecodeSystemAudio(reattached);
    RequireMcp(SystemTone(linked,1.48,880)>.008&&SystemTone(linked,.57,440)<.003&&original.SequenceEqual(File.ReadAllBytes(overlay)),
     "reattached audio returns to its source-aligned video timing and keeps the original file bytes");
   });
  }

  static async Task VerifySeparateMicrophoneSpeech(string folder){
   string root=Path.Combine(folder,"separate-microphone-speech");Directory.CreateDirectory(root);
   string screen=Path.Combine(root,"silent.mp4"),mic=Path.Combine(root,"voice.wav");
   string outWave=Path.Combine(root,"speech.wav"),filter=Path.Combine(root,"speech-filter.txt");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1.2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=770:sample_rate=48000:duration=1.2 -c:a pcm_s16le "+Media.Q(mic),CancellationToken.None);
    var sample=StudioMedia.Import(screen);var raw=CreateRecordingCut(sample);
    var asset=new RecordingAsset{Name="Independent microphone",Source=raw,
     Microphone=new RecordingMicrophone{Path=mic,SourceDuration=1.2,Rate=1,Offset=.15,Trim=0}};
    var cut=raw.CopyRange(0,1.1);cut.RecordingAssetId=asset.Id;
    sample.Recordings.Add(asset);sample.Cuts=new List<Cut>{cut};sample.GenerateZooms();
    RequireMcp(!sample.Cuts.Any(sample.RecordingHasAudio)&&ProjectAudio.HasMicrophoneTracks(sample),
     "speech recognition accepts a silent screen recording with a separate microphone");
    ProjectAudio.RenderSpeechWave(sample,outWave,filter,CancellationToken.None);
    var bytes=DecodeSystemAudio(outWave);
    RequireMcp(SystemTone(bytes,.28,770)>.008&&SystemTone(bytes,.02,770)<.004,
     "separate microphone reaches speech preprocessing at its own timeline offset");
    string cached=SpeechKey(sample);sample.Name="Edited name";RequireMcp(SpeechKey(sample)==cached,"a title change does not invalidate the transcript");
    asset.Microphone.Offset=.22;RequireMcp(SpeechKey(sample)!=cached,"microphone alignment invalidates old speech timings");
    var cues=BuildLocalCaptionCues(new[]{new SpeechWord{s=.1,e=.25,t="local"},new SpeechWord{s=.26,e=.43,t="caption"},
     new SpeechWord{s=.98,e=1.09,t="next"}},1.1);
    RequireMcp(cues.Count==2&&cues[0].Text=="local caption"&&cues[0].End<cues[1].Start&&cues[1].Secondary=="",
     "local recognized words become readable editable captions without overlap");
   });
  }

  static async Task VerifyCaptionMusicDucking(string folder){
   string root=Path.Combine(folder,"caption-music-ducking");Directory.CreateDirectory(root);
   string video=Path.Combine(root,"silent.mp4"),music=Path.Combine(root,"tone.wav"),
    ducked=Path.Combine(root,"ducked.m4a"),flat=Path.Combine(root,"flat.m4a");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(video),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=720:sample_rate=48000:duration=2 -c:a pcm_s16le "+Media.Q(music),CancellationToken.None);
    var doc=StudioMedia.Import(video);
    doc.Subtitles.Add(new SubtitleCue{Start=.65,End=.88,Text="first speech"});
    doc.Subtitles.Add(new SubtitleCue{Start=.90,End=1.15,Text="second speech"});
    var clip=new AudioClip{Kind="music",Name="Fixture tone",Path=music,Volume=.8,Start=.05,Duration=1.85,
     SourceDuration=2,FadeIn=.10,FadeOut=.10,DucksUnderSpeech=true};
    doc.AudioClips.Add(clip);
    RequireMcp(Math.Abs(ProjectAudio.AudibleFade(1,.8)-.4)<1e-9&&
     Math.Abs(ProjectAudio.AudibleFade(.1,.8)-.1)<1e-9&&ProjectAudio.AudibleFade(-1,.8)==0,
     "Mac audio fade caps keep each fade within half the clip");
    var spans=ProjectAudio.CaptionDuckingSpans(clip,doc.Subtitles);
    RequireMcp(spans.Count==1&&Math.Abs(spans[0][0]-.40)<.001&&Math.Abs(spans[0][1]-1.40)<.001,
     "subtitle ranges merge with exactly the Mac 250 ms ducking ramps");
    ProjectAudio.Render(doc,ducked,CancellationToken.None);
    clip.DucksUnderSpeech=false;ProjectAudio.Render(doc,flat,CancellationToken.None);
    var samples=DecodeSystemAudio(ducked);var noDuck=DecodeSystemAudio(flat);
    double before=SystemTone(samples,.21,720),during=SystemTone(samples,.77,720),after=SystemTone(samples,1.49,720),
     rampIn=SystemTone(samples,.49,720),rampOut=SystemTone(samples,1.24,720),baseline=SystemTone(noDuck,.77,720);
    RequireMcp(before>.012&&baseline>.012&&Math.Abs(during/baseline-.30)<.09&&Math.Abs(after/before-1)<.14&&
     rampIn>during*1.15&&rampIn<before*.94&&rampOut>during*1.12&&rampOut<after*.95,
     "encoded audio follows subtitle timing with no microphone, reaches 30 percent, and restores volume after the ramp");
    double sourceDuration=clip.Duration*clip.PlaybackRate;
    PatchAudio(doc,clip,new Dictionary<string,object>{{"playbackRate",2d},{"ducksUnderSpeech",true}});
    RequireMcp(Math.Abs(clip.Duration*clip.PlaybackRate-sourceDuration)<.001&&clip.PlaybackRate==2&&clip.DucksUnderSpeech==true,
     "MCP audio speed preserves the visible source segment and shares the editable ducking setting");
   });
  }

  async Task VerifyEditorAgentApprovedActions(string folder,string source){
   string root=Path.Combine(folder,"agent-approved-actions");Directory.CreateDirectory(root);
   string project=Path.Combine(root,"agent.dogscwin");
   var doc=await Task.Run(()=>StudioMedia.Import(source));
   doc.Subtitles.Clear();
   doc.Subtitles.Add(new SubtitleCue{Start=doc.Length*.08,End=doc.Length*.25,Text="original",Secondary="keep"});
   doc.Subtitles.Add(new SubtitleCue{Start=doc.Length*.4,End=doc.Length*.65,Text="unrelated",Secondary="untouched"});
   doc.Save(project);dirty=false;await Load(project);
   string session=mcpSession,revision=ParityRevision,captionId=Doc.Subtitles[0].Id;
   double start=Doc.Subtitles[0].Start,end=Doc.Subtitles[0].End;
   Func<string,string,EditorAgentApi.Proposal> propose=(name,args)=>EditorAgentApi.Parse(
    McpPipe.Json().Serialize(new {choices=new[]{new {message=new {content="",tool_calls=new[]{
     new {@function=new {name,arguments=args}}}}}}}),true,true).Edit;
   var rewrite=propose("revise_current_subtitle","{\"text\":\"Edited original\",\"secondary\":\"Translated\"}");
   RequireMcp(Doc.Subtitles[0].Text=="original"&&Doc.Subtitles[1].Text=="unrelated",
    "receiving an AI suggestion does not edit the Windows project");
   var response=await ApplyReviewedAgentProposal(rewrite,session,revision,captionId);
   RequireMcp(!McpPipe.Json().Deserialize<Dictionary<string,object>>(response).ContainsKey("error")&&
    Doc.Subtitles[0].Text=="Edited original"&&Doc.Subtitles[0].Secondary=="Translated"&&
    Doc.Subtitles[0].Start==start&&Doc.Subtitles[0].End==end&&Doc.Subtitles[1].Text=="unrelated",
    "applying the reviewed AI proposal changes exactly one subtitle's text and not its timing");
   response=await ApplyReviewedAgentProposal(rewrite,session,revision,Doc.Subtitles[1].Id);
   RequireMcp(McpPipe.Json().Deserialize<Dictionary<string,object>>(response).ContainsKey("error")&&Doc.Subtitles[1].Text=="unrelated",
    "a stale AI proposal cannot be applied to another cue or rebuilt project revision");
   History(false);
   RequireMcp(Doc.Subtitles[0].Text=="original"&&Doc.Subtitles[0].Secondary=="keep","reviewed AI subtitle edit can be undone");
   var effect=propose("propose_sound_effect","{\"kind\":\"pop\",\"start\":0,\"duration\":0.12}");
   int before=Doc.AudioClips.Count;
   response=await ApplyReviewedAgentProposal(effect,mcpSession,ParityRevision,null);
   RequireMcp(!McpPipe.Json().Deserialize<Dictionary<string,object>>(response).ContainsKey("error")&&
    Doc.AudioClips.Count==before+1&&File.Exists(Doc.AudioClips.Last().Path)&&Doc.AudioClips.Last().Start==0,
    "reviewed AI sound creates a real local audio asset and inserts it without playing it");
   var sound=Doc.AudioClips.Last();
   SelectProjectSound(sound,sound.Start+sound.Duration*.5);
   RequireMcp(SelectedProjectSound()==sound&&inspector.Children.Count>=9,"clicking independent audio selects its native inspector");
   position=sound.Start+sound.Duration*.5;
   RequireMcp(SplitSelectedProjectSound()&&Doc.AudioClips.Count==before+2&&
    Math.Abs(Doc.AudioClips.Last().SourceStart-sound.Duration)<.001,
    "manual audio split moves the second source offset and keeps both clips audible");
   History(false);RequireMcp(Doc.AudioClips.Count==before+1,"audio split undoes in a single edit");
   var movable=Doc.AudioClips.Last();
   RequireMcp(MoveProjectSound(movable,.04)&&Math.Abs(movable.Start-.04)<.001,"manual audio move retains its source timing");
   History(false);RequireMcp(Math.Abs(Doc.AudioClips.Last().Start)<.001,"audio move undoes in one step");
   History(false);RequireMcp(Doc.AudioClips.Count==before,"reviewed AI sound edit can be undone");
   var title=propose("propose_animated_title","{\"text\":\"Sample <script> never runs & remains text\",\"start\":0,\"duration\":0.2}");
   int motions=Doc.MotionClips.Count;
   string previewHtml=EditorAgentApi.SafeTitleHtml((string)title.Args["text"]);
   RequireMcp(previewHtml.Contains("&lt;script&gt; never runs &amp; remains text")&&!previewHtml.Contains("<script> never runs"),
    "model-authored title text is escaped and cannot run HTML or script");
   response=await ApplyReviewedAgentProposal(title,mcpSession,ParityRevision,null);
   RequireMcp(!McpPipe.Json().Deserialize<Dictionary<string,object>>(response).ContainsKey("error")&&
    Doc.MotionClips.Count==motions+1&&Doc.MotionClips.Last().Html.Contains("&lt;script&gt;"),
    "reviewed AI title uses a locally rendered fixed visual template without enabling the external MCP listener");
   History(false);RequireMcp(Doc.MotionClips.Count==motions,"reviewed animated title can be undone");
   double length=Doc.Length,from=length*.20,to=length*.38;
   var cutRequest=propose("propose_cut_range",McpPipe.Json().Serialize(new{start=from,end=to}));
   string beforeCut=Doc.Serialize();
   RequireMcp(Doc.Length==length,"an AI cut proposal is not an automatic edit");
   response=await ApplyReviewedAgentProposal(cutRequest,mcpSession,ParityRevision,null);
   RequireMcp(!McpPipe.Json().Deserialize<Dictionary<string,object>>(response).ContainsKey("error")&&
    Math.Abs(Doc.Length-(length-to+from))<1e-8&&File.Exists(source),
    "confirmed AI range removes only the requested program time and does not remove its source media");
   History(false);RequireMcp(SameProjectJson(beforeCut,Doc.Serialize()),"confirmed AI range edit is reversible in one undo");
  }

  async Task VerifyRecordedCameraReplacement(string folder,string cameraSource,string linkedSource){
   string root=Path.Combine(folder,"recorded-camera-replacement");
   string screen=Path.Combine(root,"screen.mp4"),selected=Path.Combine(root,"external-camera.mp4");
   string project=Path.Combine(root,"replacement.dogscwin"),savedCopy=Path.Combine(root,"moved","replacement.dogscwin");
   Directory.CreateDirectory(root);Directory.CreateDirectory(Path.GetDirectoryName(savedCopy));
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -i "+Media.Q(cameraSource)+" -f lavfi -i sine=frequency=930:duration=0.6 "+
     "-c:v copy -c:a aac -shortest "+Media.Q(selected),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1.5 "+
     "-f lavfi -i sine=frequency=440:duration=1.5 -c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(screen),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Crop=new CanvasCrop{X=.05,Y=.05,Width=.9,Height=.9};
    doc.Cuts=new List<Cut>{new Cut{Start=.1,End=.9},new Cut{Start=1,End=1.4}};
    doc.Zooms.Add(new Zoom{Start=.05,End=.35,Scale=1.2,X=.6,Y=.5});
    var camera=ProjectVideo.Probe(linkedSource);
    camera.IsCamera=true;camera.FollowsRecording=true;camera.Duration=doc.Length;camera.Volume=.7;
    camera.X=.7;camera.Y=.65;camera.Width=.35;camera.Mirror=true;
    doc.VideoClips.Add(camera);doc.Validate();doc.Save(project);
   });
   dirty=false;
   await Load(project);
   var original=Doc.Serialize();var cameraId=RecordedCamera.Id;
   var oldCamera=RecordedCamera.Path;
   var oldBytes=File.ReadAllBytes(oldCamera);
   string nonVideo=Path.Combine(root,"audio.wav");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i sine=duration=0.5 "+Media.Q(nonVideo),CancellationToken.None));
   bool rejected=false;
   try{await ReplaceRecordedCamera(RecordedCamera,nonVideo);}catch(ArgumentException){rejected=true;}
   RequireMcp(rejected,"camera replacement rejects an audio-only file");
   RequireMcp(undo.Count==0,"audio-only camera replacement does not checkpoint the project");
   RequireMcp(SameProjectJson(Doc.Serialize(),original),"audio-only camera replacement does not change project contents");
   await ReplaceRecordedCamera(RecordedCamera,cameraSource);
   RequireMcp(!RecordedCamera.HasAudio&&RecordedCamera.SourceDuration<.65,"video without sound is accepted as a shorter camera replacement");
   History(false);
   var replacementBytes=File.ReadAllBytes(selected);
   RequireMcp(ProjectVideo.Probe(selected).HasAudio,"selected external video actually contains an audio stream");
   await ReplaceRecordedCamera(RecordedCamera,selected);
   RequireMcp(undo.Count==1&&RecordedCamera.Id==cameraId&&RecordedCamera.CameraSourceReplacement&&RecordedCamera.Mirror&&
    RecordedCamera.X==.7&&RecordedCamera.Y==.65&&RecordedCamera.Width==.35&&!RecordedCamera.HasAudio&&RecordedCamera.Path!=selected&&
    replacementBytes.SequenceEqual(File.ReadAllBytes(RecordedCamera.Path))&&
    File.ReadAllBytes(oldCamera).SequenceEqual(oldBytes),"camera replacement is one edit, copies media, preserves camera layout and keeps original bytes");
   string replacement=Doc.Serialize();
   var expected=EditDocument.Deserialize(original);expected.VideoClips[0]=RecordedCamera;
   RequireMcp(expected.Serialize()==replacement,"only camera metadata changes; screen, cuts, audio and effects are unchanged");
   File.Delete(selected);
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),original)&&RecordedCamera.Path==oldCamera,"undo restores original recording camera and the entire original project");
   History(true);
   RequireMcp(SameProjectJson(Doc.Serialize(),replacement)&&File.Exists(RecordedCamera.Path),"redo works after the external replacement is removed");
   RequireMcp(Save(),"manual save succeeds after replacing the camera");
   var saved=EditDocument.Deserialize(File.ReadAllText(project));
   string relative=saved.VideoClips[0].Path;
   RequireMcp(relative.StartsWith("assets/camera-replacements/")&&!Path.IsPathRooted(relative),"saved camera uses project-relative sidecar media");
   string sidecar=Path.Combine(Path.GetDirectoryName(savedCopy),relative);
   Directory.CreateDirectory(Path.GetDirectoryName(sidecar));
   File.Copy(Path.Combine(root,relative),sidecar);
   File.Copy(project,savedCopy);
   await Load(savedCopy);
   RequireMcp(string.Equals(RecordedCamera.Path,Path.GetFullPath(sidecar),StringComparison.OrdinalIgnoreCase)&&
    File.ReadAllBytes(RecordedCamera.Path).SequenceEqual(replacementBytes),"opening a relocated project resolves the camera copy next to it");
   var invalid=EditDocument.Deserialize(File.ReadAllText(savedCopy));
   invalid.VideoClips[0].Path="assets/camera-replacements/../../outside.mp4";
   rejected=false;
   try{EditDocument.ReadProject(savedCopy,invalid.Serialize());}catch(ArgumentException){rejected=true;}
   RequireMcp(rejected,"project-relative camera reference cannot escape its own media location");
   var snapshot=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    const int width=160,height=90;
    const double beforeEnd=.25,afterEnd=.68;
    var bounds=ProjectVideo.CameraBounds(snapshot,beforeEnd,width,height).Value;
    int cx=(int)(bounds.Left+bounds.Width*.50),cy=(int)(bounds.Top+bounds.Height*.5);
    RequireMcp(!ProjectVideo.CameraBounds(snapshot,afterEnd,width,height).HasValue,"short replacement camera hides after its source duration");
    using(var bitmap=new System.Drawing.Bitmap(width,height))
    using(var graphics=System.Drawing.Graphics.FromImage(bitmap))
    using(var motion=new MotionEvaluator(snapshot)){
     foreach(double at in new[]{beforeEnd,afterEnd}){
      int index;double t=snapshot.SourceTime(at,out index);
      using(var bytes=new MemoryStream(StudioMedia.Frame(screen,t,width)))
      using(var raw=new System.Drawing.Bitmap(bytes)){
       StudioRenderer.Draw(graphics,raw,snapshot,motion,at,width,height,null,bitmap);
      }
      var pixel=bitmap.GetPixel(cx,cy);
      RequireMcp(at==beforeEnd?pixel.G>160&&pixel.B<80:pixel.B>160&&pixel.G<80,
       "canvas preview uses new camera and shows original screen after the short clip");
     }
    }
    string output=Path.Combine(root,"replacement.mp4");
    StudioRenderer.Export(snapshot,output,height,30,(_,message)=>{},CancellationToken.None);
    var encoded=StudioMedia.Import(output);
    RequireMcp(encoded.Audio&&Math.Abs(encoded.Duration-snapshot.Length)<.12,"camera replacement export retains original recording audio and edit duration");
    string originalExport=Path.Combine(root,"before-replacement.mp4");
    StudioRenderer.Export(EditDocument.Deserialize(original),originalExport,height,30,(_,message)=>{},CancellationToken.None);
    string originalAudio=Path.Combine(root,"original.pcm"),replacementAudio=Path.Combine(root,"replacement.pcm");
    StudioMedia.Run("-v error -n -i "+Media.Q(originalExport)+" -vn -f s16le "+Media.Q(originalAudio),CancellationToken.None);
    StudioMedia.Run("-v error -n -i "+Media.Q(output)+" -vn -f s16le "+Media.Q(replacementAudio),CancellationToken.None);
    RequireMcp(File.ReadAllBytes(originalAudio).SequenceEqual(File.ReadAllBytes(replacementAudio)),
     "actual MP4 audio samples are identical before and after replacement");
    foreach(double at in new[]{beforeEnd,afterEnd}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,at,width)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var pixel=frame.GetPixel(cx,cy);
      RequireMcp(at==beforeEnd?pixel.G>150&&pixel.B<90:pixel.B>150&&pixel.G<90,
       "actual MP4 uses the replacement at the correct times without freezing its last frame");
     }
    }
   });
  }

  async Task VerifyRecordingLibrary(string folder,string video,string redGreen){
   string root=Path.Combine(folder,"recording-library");
   Directory.CreateDirectory(root);
   string imported=Path.Combine(root,"external-recording.dogscwin"),originalFile=Path.Combine(root,"external-video.mp4");
   File.Copy(redGreen,originalFile);
   var originalBytes=File.ReadAllBytes(originalFile);
   var sourceDoc=await Task.Run(()=>StudioMedia.Import(video));
   sourceDoc.Name="Camera recorder project";
   sourceDoc.Cuts[0].Start=.15;
   sourceDoc.Style.Crop=new CanvasCrop{X=.1,Y=.1,Width=.8,Height=.8};
   sourceDoc.Save(imported);
   var initial=await Task.Run(()=>StudioMedia.Import(Doc.Source));
   initial.Cuts[0].End=1.2;
   initial.Zooms.Add(new Zoom{Start=.8,End=1.1,Scale=1.15});
   string saved=Path.Combine(root,"editing.dogscwin");
   initial.Save(saved);
   dirty=false;await Load(saved);
   OpenRecordingLibrary();
   var before=Doc.Serialize();
   await ImportRecordingSources(new[]{originalFile,imported,originalFile});
   RequireMcp(Doc.Recordings.Count==2&&Doc.Length==1.2&&undo.Count==1,
    "recording import copies two distinct sources into the library in one edit without placing them");
   var normalized=EditDocument.Deserialize(Doc.Serialize());normalized.Recordings.Clear();
   RequireMcp(normalized.Serialize()==before,"bin import preserves the entire existing program");
   var plain=Doc.Recordings.First();
   var project=Doc.Recordings.Last();
   RequireMcp(plain.Source.SourcePath!=originalFile&&
    File.ReadAllBytes(plain.Source.SourcePath).SequenceEqual(originalBytes)&&
    File.ReadAllBytes(originalFile).SequenceEqual(originalBytes),"recording bin imports an independent, unchanged file copy");
   File.Delete(originalFile);
   RequireMcp(project.Name==sourceDoc.Name&&project.Source.Crop.X==.1&&
    project.Source.Start==0&&Math.Abs(project.Source.SourceDuration-sourceDoc.Duration)<.001,
    "project import exposes its original recording and crop, not the already trimmed program");
   string plainId=plain.Id,projectId=project.Id,bin=Doc.Serialize();
   History(false);RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo one import removes both unused sources");
   History(true);RequireMcp(SameProjectJson(Doc.Serialize(),bin),"redo retains both sources after the external file is gone");
   Seek(.5);
   var insert=inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,plainId));
   insert.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(Doc.Cuts.Count==3&&Doc.Cuts[0].End==.5&&Doc.Cuts[2].Start==.5&&
    Doc.Cuts[1].SourcePath==plain.Source.SourcePath&&Math.Abs(Doc.Length-3.2)<.001&&
    Math.Abs(Doc.Zooms.Single().Start-2.8)<.001&&undo.Count==2,"visible insert action cuts at the playhead and shifts the later edit");
   var edited=Doc.Serialize();
   History(false);RequireMcp(SameProjectJson(Doc.Serialize(),bin),"undo insert retains the imported library");
   History(true);string afterRedo=Doc.Serialize();
   RequireMcp(SameProjectJson(afterRedo,edited),"redo puts the recording back on the main track");
   RequireMcp(Save(),"saving both unused and used recording media succeeds");
   var stored=EditDocument.Deserialize(File.ReadAllText(saved));
   RequireMcp(stored.Recordings.All(a=>a.Source.SourcePath.StartsWith("assets/recordings/"))&&
    stored.Cuts[1].SourcePath==stored.Recordings[0].Source.SourcePath,"recordings and the placed clip share portable media references");
   string moved=Path.Combine(root,"moved","editing.dogscwin");
   Directory.CreateDirectory(Path.GetDirectoryName(moved));
   foreach(var item in stored.Recordings){
    var target=Path.Combine(Path.GetDirectoryName(moved),item.Source.SourcePath);
    Directory.CreateDirectory(Path.GetDirectoryName(target));
    File.Copy(Path.Combine(root,item.Source.SourcePath),target);
   }
   File.Copy(saved,moved);
   await Load(moved);
   RequireMcp(Doc.Recordings.Count==2&&Doc.Cuts[1].SourcePath==Doc.Recordings.First().Source.SourcePath&&
    File.ReadAllBytes(Doc.Cuts[1].SourcePath).SequenceEqual(originalBytes),"moving and reopening retains both placed and unused media");
   var invalid=EditDocument.Deserialize(File.ReadAllText(moved));
   invalid.Recordings[0].Source.SourcePath="assets/recordings/../../outside.mp4";
   bool rejected=false;
   try{EditDocument.ReadProject(moved,invalid.Serialize());}catch(ArgumentException){rejected=true;}
   RequireMcp(rejected,"recording library references cannot escape the project media directory");
   var doc=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(root,"placed.mp4");
    StudioRenderer.Export(doc,output,90,30,(_,t)=>{},CancellationToken.None);
    foreach(var at in new[]{.2,.85,2.85}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,at,160)))
     using(var bitmap=new System.Drawing.Bitmap(bytes)){
      var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
      RequireMcp(at==.85?pixel.R>165&&pixel.B<85:pixel.B>165&&pixel.R<85,
       "actual export includes the placed recording between the two original screen sections");
     }
    }
   });
   PlaceRecordingSource(projectId,Doc.Length);
   RequireMcp(Doc.Cuts.Last().Crop==null&&Doc.ScopedCrop(Doc.Cuts.Last())!=null&&Doc.ScopedCrop(Doc.Cuts.Last()).X==.1&&Doc.Cuts.Last().SourcePath==Doc.Recordings.Last().Source.SourcePath,
    "placing the unused source after reopening retains the imported recording crop");
   History(false);
  }

  async Task VerifyImportedRecordingCamera(string folder,string replacement,string redGreen){
   string root=Path.Combine(folder,"imported-recording-camera");
   Directory.CreateDirectory(root);
   string screen=Doc.Source,originalCamera=Path.Combine(root,"external-camera.mp4");
   File.Copy(redGreen,originalCamera);
   var originalBytes=File.ReadAllBytes(originalCamera);
   var source=await Task.Run(()=>StudioMedia.Import(screen));
   source.Name="Linked camera source";
   var original=await Task.Run(()=>ProjectVideo.Probe(originalCamera));
   original.IsCamera=true;original.FollowsRecording=true;original.Duration=source.Length;
   original.Volume=0;original.X=.65;original.Y=.58;original.Width=.38;
   source.VideoClips.Add(original);
   string imported=Path.Combine(root,"imported.dogscwin"),editing=Path.Combine(root,"editor.dogscwin");
   source.Validate();source.Save(imported);
   var main=await Task.Run(()=>StudioMedia.Import(screen));
   main.Cuts[0].End=.8;main.Save(editing);
   dirty=false;await Load(editing);
   await ImportRecordingSources(new[]{imported});
   var item=Doc.Recordings.Single();string id=item.Id;
   RequireMcp(item.Camera!=null&&item.Camera.Path!=originalCamera&&
    File.ReadAllBytes(item.Camera.Path).SequenceEqual(originalBytes)&&
    !ProjectVideo.CameraBounds(Doc,.3,160,90).HasValue,
    "imported camera is copied into the source library without appearing on the current edit");
   File.Delete(originalCamera);
   PlaceRecordingSource(id,Doc.Length);
   RequireMcp(SplitCutAt(1.65)&&Doc.Cuts[1].RecordingAssetId==id&&Doc.Cuts[2].RecordingAssetId==id,
    "splitting preserves the independent recording identity on both halves");
   selectedCut=2;MoveCut(-1);MoveCut(-1);
   RequireMcp(Doc.Cuts[0].RecordingAssetId==id&&Doc.Cuts[1].RecordingAssetId==null&&Doc.Cuts[2].RecordingAssetId==id,
    "moving clips leaves both camera links attached to the correct recording");
   const double greenAt=.3,blueAt=1,redAt=1.7;
   var before=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(!ProjectVideo.CameraBounds(before,blueAt,160,90).HasValue&&
    ProjectVideo.CameraBounds(before,greenAt,160,90).HasValue&&ProjectVideo.CameraBounds(before,redAt,160,90).HasValue,
    "imported camera is visible only on its own recording cuts");
   string beforeExport=Path.Combine(root,"original-camera.mp4"),afterExport=Path.Combine(root,"replacement-camera.mp4");
   await Task.Run(()=>AssertImportedCameraFrames(before,beforeExport,screen,new[]{greenAt,blueAt,redAt},"gbr"));
   await Task.Run(()=>VerifyMacCameraSyncAnchors(root,screen,redGreen));
   var current=RecordingCamera(id);string oldPath=current.Path;
   await ReplaceRecordedCamera(current,replacement,id);
   RequireMcp(RecordingCamera(id).Path!=oldPath&&RecordedCamera==null&&
    File.ReadAllBytes(oldPath).SequenceEqual(originalBytes)&&
    Doc.Cuts.Select(c=>c.Id).SequenceEqual(before.Cuts.Select(c=>c.Id)),
    "replacing one imported camera preserves both original files and all existing cut identities");
   RequireMcp(!ProjectVideo.CameraBounds(Doc,greenAt,160,90).HasValue&&
    ProjectVideo.CameraBounds(Doc,redAt,160,90).HasValue,"shorter replacement disappears at its own end, including after reordering");
   History(false);
   RequireMcp(RecordingCamera(id).Path==oldPath&&ProjectVideo.CameraBounds(Doc,greenAt,160,90).HasValue,
    "undo restores the imported recording camera");
   History(true);RequireMcp(Save(),"manual save works with linked imported cameras");
   var onDisk=EditDocument.Deserialize(File.ReadAllText(editing));
   var entry=onDisk.Recordings.Single();
   RequireMcp(entry.Camera.Path.StartsWith("assets/recording-cameras/")&&entry.Source.SourcePath.StartsWith("assets/recordings/"),
    "linked camera and screen have separate portable sidecar files");
   string moved=Path.Combine(root,"moved","editor.dogscwin");
   foreach(string reference in new[]{entry.Source.SourcePath,entry.Camera.Path}){
    var target=Path.Combine(Path.GetDirectoryName(moved),reference);
    Directory.CreateDirectory(Path.GetDirectoryName(target));File.Copy(Path.Combine(root,reference),target);
   }
   File.Copy(editing,moved);await Load(moved);
   RequireMcp(RecordingCamera(id).Path.StartsWith(Path.GetDirectoryName(moved),StringComparison.OrdinalIgnoreCase),
    "relocated project resolves the imported camera under its new project directory");
   var after=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    AssertImportedCameraFrames(after,afterExport,screen,new[]{greenAt,blueAt,redAt},"bbg");
    string raw=CopyProjectSourceFiles(after,root);
    RequireMcp(Directory.GetFiles(raw).Length==3&&Directory.GetFiles(raw).Any(p=>
     File.ReadAllBytes(p).SequenceEqual(File.ReadAllBytes(replacement))),"source export includes the exact linked camera file");
   });
  }

  static void VerifyMacCameraSyncAnchors(string root,string screen,string redGreen){
   string package=Path.Combine(root,"Anchored.dogscproject");
   Directory.CreateDirectory(package);
   File.Copy(screen,Path.Combine(package,"screen.mp4"));
   File.Copy(redGreen,Path.Combine(package,"camera.mp4"));
   StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=440:sample_rate=48000:duration=1 "+
    "-f lavfi -i sine=frequency=880:sample_rate=48000:duration=1 -filter_complex [0:a][1:a]concat=n=2:v=0:a=1 "+
    "-c:a aac "+Media.Q(Path.Combine(package,"mic.m4a")),CancellationToken.None);
   File.WriteAllText(Path.Combine(package,"project.json"),EditDocument.Serializer().Serialize(new {
    version=28,title="Piecewise camera",
    media=new {screen=new {relativePath="screen.mp4"},camera=new {relativePath="camera.mp4",sourceTimeScale=1d,
     syncAnchors=new[]{new {sourceTime=.4,offset=.65},new {sourceTime=.85,offset=.25}}},
     microphone=new {relativePath="mic.m4a",sourceTimeScale=1d,
      syncAnchors=new[]{new {sourceTime=.4,offset=.65},new {sourceTime=.85,offset=.425}}}},
    timeline=new {sourceSequence=new {kind="edited",segments=new[]{new {
     id="4c4b8c7e-e476-4217-945a-8bbe0f72b91e",sourceStart=0d,sourceDuration=1.05,playbackRate=1d}}}}
   }));
   var doc=OpenMacTimeline(package);
   doc.Style.AutoZoom=false;
   doc.Recordings[0].Camera.X=.65;doc.Recordings[0].Camera.Y=.58;
   doc.Style.IsSystemMuted=true;
   string saved=Path.Combine(root,"mac-anchors.dogscwin");
   doc.Save(saved);
   doc=EditDocument.ReadProject(saved);
   var camera=doc.Recordings[0].Camera;
   double early,earlyRate,late,lateRate;
   bool a=camera.RecordingFrame(doc.Cuts[0],.2,out early,out earlyRate);
   bool b=camera.RecordingFrame(doc.Cuts[0],.6,out late,out lateRate);
   RequireMcp(camera.RecordingSyncAnchors.Count==2&&a&&b&&Math.Abs(early-.525)<1e-7&&
    Math.Abs(earlyRate-2.625)<1e-7&&Math.Abs(late-1.072222222)<1e-7&&Math.Abs(lateRate-1d/9)<1e-7,
    "Mac piecewise camera anchors persist and correct distinct clock slopes");
   string output=Path.Combine(root,"mac-anchors.mp4");
   AssertImportedCameraFrames(doc,output,screen,new[]{.2,.6,.94},"rgg");
   var settling=EditDocument.Deserialize(doc.Serialize());
   var complete=settling.Cuts[0];
   var one=complete.CopyRange(0,.4);var two=complete.CopyRange(.4,1.05);
   var originalCamera=settling.Recordings[0].Camera;
   originalCamera.MacDockedCamera=true;originalCamera.MaskShape="方形";originalCamera.Width=.29;
   two.MacSegmentCameraStyle=originalCamera.WithMacAppearance(originalCamera);
   two.MacSegmentCameraStyle.X=.2;two.MacSegmentCameraStyle.Width=.51;
   settling.Cuts=new List<Cut>{one,two};
   var previous=ProjectVideo.CameraBounds(settling,.39,160,90);
   var boundary=ProjectVideo.CameraBounds(settling,.4,160,90);
   var middle=ProjectVideo.CameraBounds(settling,.58,160,90);
   var settled=ProjectVideo.CameraBounds(settling,.80,160,90);
   RequireMcp(previous.HasValue&&boundary.HasValue&&middle.HasValue&&settled.HasValue&&
    Math.Abs(boundary.Value.Width-previous.Value.Width)<.001&&Math.Abs(middle.Value.Width-36)<.01&&
    Math.Abs(settled.Value.Width-45.9)<.01,
    "Mac camera size settles over 0.36s after a cut instead of jumping at the boundary");
   var samples=DecodeSystemAudio(output);
   RequireMcp(doc.Recordings[0].Microphone.SyncAnchors.Count==2&&
    SystemTone(samples,.19,440)>1.5*SystemTone(samples,.19,880)&&
    SystemTone(samples,.58,880)>1.5*SystemTone(samples,.58,440)&&SystemTone(samples,.58,880)>.005,
    "the migrated microphone uses two audible, differently timed source spans");
  }

  static void AssertImportedCameraFrames(EditDocument doc,string output,string screen,double[] times,string colors){
   StudioRenderer.Export(doc,output,90,30,(_,t)=>{},CancellationToken.None);
   using(var canvas=new System.Drawing.Bitmap(160,90))
   using(var graphic=System.Drawing.Graphics.FromImage(canvas))
   using(var motion=new MotionEvaluator(doc)){
    for(int i=0;i<times.Length;i++){
     int cut;double clock=doc.SourceTime(times[i],out cut);
     CheckImportedCameraFrame(canvas,graphic,doc,motion,screen,clock,times[i],colors[i]);
     using(var data=new MemoryStream(StudioMedia.Frame(output,times[i],160)))
     using(var frame=new System.Drawing.Bitmap(data))
      RequireMcp(IsImportedCameraColor(frame.GetPixel((int)(.65*frame.Width),(int)(.58*frame.Height)),colors[i]),
       "actual video uses the correct camera or screen at "+times[i]+" expected "+colors[i]);
    }
   }
  }

  static void CheckImportedCameraFrame(System.Drawing.Bitmap canvas,System.Drawing.Graphics graphic,EditDocument doc,
   MotionEvaluator motion,string screen,double clock,double time,char expected){
   using(var data=new MemoryStream(StudioMedia.Frame(screen,clock,160)))
   using(var source=new System.Drawing.Bitmap(data))
    StudioRenderer.Draw(graphic,source,doc,motion,time,160,90,null,canvas);
   RequireMcp(IsImportedCameraColor(canvas.GetPixel(104,52),expected),"canvas uses the correct imported source");
  }

  static bool IsImportedCameraColor(System.Drawing.Color color,char expected){
   if(expected=='r')return color.R>155&&color.G<100&&color.B<100;
   if(expected=='g')return color.G>155&&color.R<100&&color.B<100;
   return color.B>155&&color.G<100&&color.R<100;
  }

  async Task VerifyImportedRecordingSystemAudio(string folder){
   string root=Path.Combine(folder,"imported-system-audio");
   Directory.CreateDirectory(root);
   string screen=Path.Combine(root,"screen.mp4"),signal=Path.Combine(root,"system.wav");
   string imported=Path.Combine(root,"incoming.dogscwin"),editing=Path.Combine(root,"edit.dogscwin");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1.6 -c:v libx264 -pix_fmt yuv420p "+
     Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=610:sample_rate=48000:duration=0.55 "+
     "-f lavfi -i sine=frequency=930:sample_rate=48000:duration=0.5 -filter_complex concat=n=2:v=0:a=1 "+
     "-c:a pcm_s16le "+Media.Q(signal),CancellationToken.None);
    var recording=StudioMedia.Import(screen);
    recording.AudioClips.Add(new AudioClip{Name="System",Path=signal,Kind="effect",FollowsRecording=true,
     Volume=.8,Duration=recording.Length,SourceDuration=ProjectAudio.ProbeAudio(signal)});
    recording.Style.SystemVolume=.75;
    recording.Validate();recording.Save(imported);
    var main=StudioMedia.Import(screen);
    main.Cuts[0].End=.8;
    main.Save(editing);
   });
   var originalBytes=File.ReadAllBytes(signal);
   dirty=false;await Load(editing);
   await ImportRecordingSources(new[]{imported});
   var entry=Doc.Recordings.Single();string id=entry.Id;
   RequireMcp(entry.SystemAudio.Count==1&&Math.Abs(entry.SystemAudio[0].Volume-.6)<1e-8&&
    File.ReadAllBytes(entry.SystemAudio[0].Path).SequenceEqual(originalBytes)&&
    !ProjectAudio.HasMix(Doc),"system audio is copied with its source gain and doesn't affect the current project until placement");
   File.Delete(signal);
   PlaceRecordingSource(id,Doc.Length);
   RequireMcp(SplitCutAt(1.4),"imported source with audio can be split");
   selectedCut=2;MoveCut(-1);MoveCut(-1);
   Checkpoint();Doc.Cuts[0].Speed=2;Changed();
   RequireMcp(ProjectAudio.HasSystemTracks(Doc)&&ProjectAudio.HasMix(Doc)&&
    !Doc.Cuts.Any(Doc.RecordingHasAudio)&&Math.Abs(Doc.Length-1.9)<.04,
    "a system-audio-only edit enters mix playback after placement and retiming");
   RequireMcp(Save(),"save an imported recording with system audio");
   var stored=EditDocument.Deserialize(File.ReadAllText(editing)).Recordings.Single();
   string audioReference=stored.SystemAudio[0].Path;
   RequireMcp(audioReference.StartsWith("assets/recording-audio/"),"system sound has its own portable media reference");
   string moved=Path.Combine(root,"moved","edit.dogscwin");
   foreach(string reference in new[]{stored.Source.SourcePath,audioReference}){
    string dest=Path.Combine(Path.GetDirectoryName(moved),reference);
    Directory.CreateDirectory(Path.GetDirectoryName(dest));File.Copy(Path.Combine(root,reference),dest);
   }
   File.Copy(editing,moved);await Load(moved);
   RequireMcp(File.ReadAllBytes(Doc.Recordings.Single().SystemAudio[0].Path).SequenceEqual(originalBytes)&&
    Doc.Cuts[0].RecordingAssetId==id&&Doc.Cuts[1].RecordingAssetId==null&&Doc.Cuts[2].RecordingAssetId==id,
    "relocation preserves the exact system recording and its cut ownership");
   var doc=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(root,"system-in-mp4.mp4"),mixed=Path.Combine(root,"live-preview-mix.m4a"),muted=Path.Combine(root,"muted.m4a");
    ProjectAudio.Render(doc,mixed,CancellationToken.None);
    StudioRenderer.Export(doc,output,90,30,(_,t)=>{},CancellationToken.None);
    foreach(string media in new[]{mixed,output}){
     var pcm=DecodeSystemAudio(media);
     RequireMcp(SystemTone(pcm,.07,930)>.009&&SystemTone(pcm,.07,610)<.004&&
      SystemTone(pcm,1.46,610)>.009&&SystemTone(pcm,1.46,930)<.004,
      "system source clock selects the right tone after shifting cuts and changing speed");
     RequireMcp(SystemTone(pcm,.33,930)<.002&&SystemTone(pcm,.83,610)<.002&&SystemTone(pcm,.83,930)<.002,
      "short system audio does not bleed past its own end or into another recording");
    }
    doc.Style.IsSystemMuted=true;ProjectAudio.Render(doc,muted,CancellationToken.None);
    var silence=DecodeSystemAudio(muted);
    RequireMcp(SystemTone(silence,.07,930)<.001&&SystemTone(silence,1.46,610)<.001,
      "project-wide system mute also silences the imported source");
    string raw=CopyProjectSourceFiles(doc,root);
    RequireMcp(Directory.GetFiles(raw,"*.wav").Single()!=null&&
     File.ReadAllBytes(Directory.GetFiles(raw,"*.wav").Single()).SequenceEqual(originalBytes),
     "source export keeps imported system sound at its original bytes");
   });
  }

  static byte[] DecodeSystemAudio(string path){
   string pcm=path+".pcm";
   StudioMedia.Run("-v error -n -i "+Media.Q(path)+" -vn -ac 1 -ar 48000 -f s16le "+Media.Q(pcm),CancellationToken.None);
   return File.ReadAllBytes(pcm);
  }

  static double SystemTone(byte[] pcm,double start,int frequency,double window=.1){
   const int rate=48000;
   int count=(int)Math.Round(window*rate);
   int begin=(int)Math.Round(start*rate);
   RequireMcp(pcm.Length/2>=begin+count,"decoded audio covers the requested segment");
   double re=0,im=0;
   for(int i=0;i<count;i++){
    double sample=BitConverter.ToInt16(pcm,2*(begin+i))/32768.0;
    double phase=2*Math.PI*frequency*i/rate;
    re+=Math.Cos(phase)*sample;im+=Math.Sin(phase)*sample;
   }
   return 2*Math.Sqrt(re*re+im*im)/count;
  }

  async Task VerifyImportedPointerAndMarkers(string folder,string screen){
   string root=Path.Combine(folder,"imported-pointer-markers");
   Directory.CreateDirectory(root);
   string imported=Path.Combine(root,"pointer-source.dogscwin"),editing=Path.Combine(root,"editing.dogscwin");
   await Task.Run(()=>{
    var source=StudioMedia.Import(screen);
    source.Name="Pointer and marker source";
    source.IndependentCursor=true;
    source.Style.Crop=new CanvasCrop{X=.13,Y=.12,Width=.76,Height=.77};
    source.Pointer.AddRange(new[]{
     new PointerSample{Time=.12,X=.30,Y=.46,Visible=true,CursorKind="arrow"},
     new PointerSample{Time=.25,X=.30,Y=.46,Visible=true,Click=true,CursorKind="arrow"},
     new PointerSample{Time=.65,X=.70,Y=.48,Visible=true,CursorKind="arrow"},
     new PointerSample{Time=.82,X=.70,Y=.48,Visible=true,Click=true,CursorKind="arrow"}
    });
    source.RecordingMarkers.AddRange(new[]{.26,.94});
    source.Validate();source.Save(imported);
    var session=StudioMedia.Import(screen);
    session.Cuts[0].End=.8;session.Style.AutoZoom=false;session.Style.Follow=false;
    session.Cursor.Size=4;session.Cursor.ClickEffect="none";session.Cursor.Smoothing=0;
    session.Cursor.PressesOnClick=false;session.Cursor.HideWhenIdle=false;
    session.Save(editing);
   });
   dirty=false;await Load(editing);
   await ImportRecordingSources(new[]{imported});
   var id=Doc.Recordings.Single().Id;
   RequireMcp(!Doc.HasEditableCursor&&!Doc.TimelineMarkers().Any()&&Doc.Recordings.Single().Pointer.Count==4,
    "unused recording keeps its raw pointer events and doesn't show them on the active timeline");
   PlaceRecordingSource(id,Doc.Length);
   RequireMcp(SplitCutAt(1.4),"an imported pointer source can be split");
   selectedCut=2;MoveCut(-1);MoveCut(-1);
   Checkpoint();Doc.Cuts[0].Speed=2;Changed();
   var markers=Doc.TimelineMarkers().ToArray();
   RequireMcp(markers.Length==2&&Math.Abs(markers[0]-.17)<1e-7&&Math.Abs(markers[1]-1.56)<1e-7,
    "recording markers follow their own source time after reordering and double speed");
   using(var m=new MotionEvaluator(Doc)){
    RequireMcp(m.CursorAt(.23).Visible&&Math.Abs(m.CursorAt(.23).X-.70)<1e-7&&!m.CursorAt(.9).Visible&&
     m.CursorAt(1.7).Visible&&Math.Abs(m.CursorAt(1.7).X-.3)<1e-7,
     "later and earlier parts retain separate source coordinates without leaking to the main recording");
    RequireMcp(Math.Abs(m.RecentClicks(.23,.2).Single().Time-.11)<1e-7&&
     Math.Abs(m.RecentClicks(1.7,.2).Single().Time-1.55)<1e-7&&!m.RecentClicks(.9,.5).Any(),
     "click effects read their independently retimed event timestamps");
   }
   RequireMcp(Save(),"the imported recording markers and pointer can be saved");
   var reload=EditDocument.ReadProject(editing);reload.Validate();
   RequireMcp(reload.HasEditableCursor&&reload.HasPointerEvents&&
    reload.TimelineMarkers().SequenceEqual(markers)&&reload.Recordings.Single().Pointer.Count==4,
    "recording metadata and timeline mapping survive reopening");
   await Task.Run(()=>{
    const int width=160,height=90;
    string export=Path.Combine(root,"pointer.mp4");
    StudioRenderer.Export(reload,export,height,30,(_,t)=>{},CancellationToken.None);
    using(var canvas=new System.Drawing.Bitmap(width,height))
    using(var graphics=System.Drawing.Graphics.FromImage(canvas))
    using(var evaluator=new MotionEvaluator(reload)){
     var times=new[]{.23,.9,1.7};var expected=new[]{.70,.50,.30};
     for(int i=0;i<times.Length;i++){
      var at=times[i];int cut;double src=reload.SourceTime(at,out cut);
      var layout=SceneLayout.Make(reload,width,height,evaluator.At(at),at);
      var expectedPoint=layout.SourceToContent(expected[i],i==2?.46:.48);
      using(var data=new MemoryStream(StudioMedia.Frame(screen,src,width)))
      using(var raw=new System.Drawing.Bitmap(data))StudioRenderer.Draw(graphics,raw,reload,evaluator,at,width,height,null,canvas);
      using(var encoded=new MemoryStream(StudioMedia.Frame(export,at,width)))
      using(var bitmap=new System.Drawing.Bitmap(encoded)){
       RequireMcp((PointerPixelsAround(canvas,expectedPoint)>1)==(i!=1)&&
        (PointerPixelsAround(bitmap,expectedPoint)>1)==(i!=1),
        "Canvas and actual MP4 draw the retimed cursor at the cropped source hotspot, or omit it on an unrelated cut");
      }
     }
    }
    string rawFolder=CopyProjectSourceFiles(reload,root);
    var metadata=Directory.GetFiles(rawFolder,"*.json").Select(File.ReadAllText).ToArray();
    RequireMcp(metadata.Length==2&&metadata.Contains(EditDocument.Serializer().Serialize(reload.Recordings.Single().Pointer))&&
     metadata.Contains(EditDocument.Serializer().Serialize(reload.Recordings.Single().Markers)),
     "source export preserves raw timestamped mouse data and recording markers independently");
   });
  }

  static int PointerPixelsAround(System.Drawing.Bitmap bitmap,System.Drawing.PointF point){
   int count=0;
   for(int y=Math.Max(0,(int)point.Y-4);y<Math.Min(bitmap.Height,(int)point.Y+15);y++)
    for(int x=Math.Max(0,(int)point.X-4);x<Math.Min(bitmap.Width,(int)point.X+12);x++){
     var c=bitmap.GetPixel(x,y);
     if(c.R>165&&c.G>165&&c.B>165)count++;
    }
   return count;
  }

  static void VerifyMacWallpaperVariants(string package,string root,string screen){
   var json=EditDocument.Serializer();
   foreach(var mode in new[]{"projectImage","projectVideo","systemImage","blurredImage"}){
    if(mode=="blurredImage"){
     string rootImage=Path.Combine(package,"media","split-wallpaper.png");
     using(var img=new System.Drawing.Bitmap(160,90)){
      using(var g=System.Drawing.Graphics.FromImage(img)){
       g.Clear(System.Drawing.Color.Blue);
       g.FillRectangle(System.Drawing.Brushes.Red,0,0,80,90);
      }
      img.Save(rootImage,System.Drawing.Imaging.ImageFormat.Png);
     }
    }
    var doc=StudioMedia.Import(screen);
    doc.Cuts[0].End=.22;doc.Style.AutoZoom=false;
    string folder=Path.Combine(root,"wallpaper-"+mode);
    Directory.CreateDirectory(folder);
    string relative=mode=="projectImage"?"media/title.png":mode=="blurredImage"?"media/split-wallpaper.png":"media/take.mp4";
    var background=mode=="systemImage"?(object)new {kind=mode,absolutePath="C:/do-not-open/missing.png"}:
     new {kind=mode=="blurredImage"?"projectImage":mode,relativePath=relative};
    var fields=json.Deserialize<Dictionary<string,object>>(json.Serialize(new {aspectRatio="1:1",padding=250,
     contentScale=.7,screenFrame="none",backgroundBlur=mode=="blurredImage"?40:0,backgroundSource=background}));
    ReadMacCanvasStyle(doc,fields,package,Path.Combine(folder,"staging","cache.dogscwin"));
    if(mode=="systemImage"){
     RequireMcp(doc.Style.Background=="obsidianGrid"&&String.IsNullOrEmpty(doc.Style.ImagePath),
      "an unrelated absolute Mac wallpaper is not opened on Windows");
     continue;
    }
    string saved=Path.Combine(folder,"canvas.dogscwin");
    doc.Save(saved);
    string moved=folder+"-relocated";
    Directory.Move(folder,moved);
    var loaded=EditDocument.ReadProject(Path.Combine(moved,"canvas.dogscwin"));
    bool still=mode=="projectImage"||mode=="blurredImage";
    string path=still?loaded.Style.ImagePath:loaded.Style.VideoBackgroundPath;
    RequireMcp(path.StartsWith(moved+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
     File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(Path.Combine(package,relative))),
     "Mac wallpaper is portable after moving the Windows project: "+mode);
    string output=Path.Combine(moved,"canvas.mp4");
    StudioRenderer.Export(loaded,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var content=new MemoryStream(StudioMedia.Frame(output,.05,90)))
    using(var image=new System.Drawing.Bitmap(content)){
     if(mode=="blurredImage"){
      var pixelMix=image.GetPixel(44,3);
      RequireMcp(loaded.Style.BackgroundBlur==40&&pixelMix.R>43&&pixelMix.B>43,
       "migrated blur softens a hard background edge in the encoded canvas: "+pixelMix);
      continue;
     }
     var pixel=image.GetPixel(image.Width-6,image.Height-6);
     RequireMcp(image.Width==image.Height&&(still?pixel.R>170&&pixel.G>70&&pixel.B<70:pixel.G>160&&pixel.R<70),
      "Mac wallpaper appears in the correct encoded square canvas: "+mode+" "+pixel);
    }
   }
  }

  async Task VerifyMacRecordingPackage(string folder,string screen,string secondaryVideo){
   string root=Path.Combine(folder,"mac-recording-package");
   string package=Path.Combine(root,"Native.dogscproject");
   string media=Path.Combine(package,"media");
   Directory.CreateDirectory(media);
   string manifest=Path.Combine(package,"project.json");
   string primary=Path.Combine(media,"screen.mp4"),secondary=Path.Combine(media,"take.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -i "+Media.Q(screen)+
    " -f lavfi -i sine=frequency=440:sample_rate=48000 -map 0:v:0 -map 1:a:0 -c:v copy -c:a aac -shortest "+Media.Q(primary),
    CancellationToken.None));
   File.Copy(secondaryVideo,secondary);
   string sourceId="a7d0569c-607b-4047-a647-9afb39e78dfc";
   var json=EditDocument.Serializer();
   string events=Path.Combine(media,"take-pointer.jsonl");
   File.WriteAllLines(events,new[]{
    json.Serialize(new {time=.24,kind="leftClick",location=new {x=.75,y=.5}}),
    json.Serialize(new {time=.10,kind="move",location=new {x=.2,y=.3}})
   });
   string mic=Path.Combine(media,"mic.m4a");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000:duration=0.8 -c:a aac "+
    Media.Q(mic),CancellationToken.None));
   string binImage=Path.Combine(media,"title.png"),binHtml=Path.Combine(media,"motion.html");
   using(var bitmap=new System.Drawing.Bitmap(16,12)){
    using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.Clear(System.Drawing.Color.Orange);
    bitmap.Save(binImage,System.Drawing.Imaging.ImageFormat.Png);
   }
   File.WriteAllText(binHtml,"<!doctype html><meta charset=utf-8><style>html,body{margin:0;background:#FF00FF}</style>");
   var description=new {version=28,title="Mac original",
    timeline=new {sourceSequence=new {kind="edited",segments=new object[]{
     new {id="1f60a101-16ea-4eeb-b675-eb4f47d8fddb",sourceID=sourceId,sourceStart=.10,sourceDuration=.36,playbackRate=2d,
      sceneStyle=new {cursor=new {assetID="system.touch-dot",size=1.8,clickEffectStyle="none",pressesOnClick=false},
       motion=new {screenSpringMass=7d,screenSpringStiffness=50d,screenSpringDamping=65d,
        cursor="适中",cursorSpringMass=3.4,cursorSpringStiffness=530d,cursorSpringDamping=72d}}},
     new {id="f86eaa29-8364-4cb7-9fa5-e851994db9d4",sourceID=(string)null,sourceStart=.20,sourceDuration=.34,playbackRate=1d,
      sceneStyle=new {canvas=new {aspectRatio="1:1",padding=105d,cornerRadius=24d,shadowStrength=.25,
       borderWidth=3d,borderHex="#3779C0",contentPosition=new {x=.48,y=.52},contentScale=.95,screenFrame="windowLight",
       screenFrameTitle="Segment frame",screenFrameScale=1.15,screenFrameToolbarScale=1.12,screenFrameOuterCornerRadius=14,
       screenFrameContentCornerRadius=9,backgroundSource=new{kind="pattern",patternPreset="黑曜石网格"}},
       camera=new {shape="原始比例",size=.35,position=new {x=.24,y=.57},borderWidth=1d,
       shadowStrength=0d,roundness=.2,isMirrored=true,contentPosition=new {x=.58,y=.5},contentScale=1.1}}},
     new {id="acbb8e18-571a-4f24-8d22-3da62d1eb61a",sourceStart=.12,sourceDuration=.30,playbackRate=1.5,
      media=new {path="media/screen.mp4",motionPath="media/motion.html",fileDuration=1.25,name="Mac main title",
       transferSound=new {path="media/mic.m4a",volume=.7,fadeIn=.02,fadeOut=.025},
       properties=new Dictionary<string,object>{{"display",new Dictionary<string,object>{{"string",new{_0="Main"}}}}}}},
     new {id="5651dd3f-083c-40ee-9416-e41810a46c7f",sourceStart=0,sourceDuration=.16,playbackRate=1,
      media=new {path="media/screen.mp4",imagePath="media/title.png",fileDuration=1.25,name="Still card"}}
    }},primarySegmentAudioOverrides=new object[]{
      "1F60A101-16EA-4EEB-B675-EB4F47D8FDDB",new {systemVolume=.64},
      "f86eaa29-8364-4cb7-9fa5-e851994db9d4",new {isMicrophoneMuted=false}},
     subtitleStyle=new {fontScale=.034,font="mono",fontFamily="Consolas",textColor="#F45420",backgroundOpacity=.55,entrance="fade",bold=false},
     subtitleCues=new[]{new {id="d46e1494-c2ff-4614-a43a-88565cd71361",timing=new {startTime=.09,duration=.19},
     text="Mac caption",secondaryText="Second line"}},
     zoomClips=new[]{new {id="c1edfcca-3795-4804-a971-acf42f6f3124",startTime=.06,endTime=.20,scale=1.35,
      focus=new {x=.48,y=.46},target="recording",easing="linear",enterDuration=.03,exitDuration=.07}},
     mosaicClips=new[]{new {id="9f3fbd4d-959a-456e-adaf-b021e2be4fed",timing=new {startTime=.04,duration=.13},
      sourceRect=new {x=.2,y=.25,width=.48,height=.35},style="blur",intensity=.9,cornerRadius=.08,transitionStyle="none"}},
     videoClips=new[]{new {id="5ab5e6ac-9a41-45f3-8382-30abf493f76a",timing=new {startTime=.28,duration=.19},
      sourcePath="media/take.mp4",sourceStart=.1,playbackRate=1.5,position=new {x=.72,y=.35},width=.42,
      maskShape="circle",opacity=.6,volume=.4,layerIndex=3}},
     stickerClips=new[]{new {id="2bd989ac-bc6e-4828-ac0f-026ad970b52b",timing=new {startTime=.24,duration=.21},
      relativePath="media/title.png",position=new {x=.72,y=.35},width=.42,animation="fade",
      animationCurve="smooth",exitAnimation="none",enterDuration=.04,exitDuration=.03,opacity=.7,layerIndex=2}},
     animationClips=new object[]{new {id="c947dd69-a725-4b82-9ea1-a0f060708a6a",timing=new {startTime=.12,duration=.19},
      sourcePath="media/motion.html",position=new {x=.18,y=.21},width=.24,opacity=.8,timeOffset=.3,layerIndex=4,
      soundtrack=new {path="media/mic.m4a",volume=.25,fadeIn=.01,fadeOut=.02},
      properties=new Dictionary<string,object>{{"display",new Dictionary<string,object>{{"string",new{_0="Mac"}}}}}},
      new {id="4ee48b05-aa7e-484b-941a-fe61403ffe9d",timing=new {startTime=.40,duration=.08},
       sourcePath="media/motion.html",position=new {x=.45,y=.55},width=.5,layerIndex=5,
       cameraSlot=new {x=.2,y=.2,width=.4,height=.4,aspect=16d/9,radius=.08,aboveGraphics=true,
        contentPosition=new{x=.5,y=.5},contentScale=1.3}}},
     screenMotionClips=new object[]{
      new {id="ca263731-f7e8-4ae0-9f2e-d25dc12766e1",groupID="c17187c1-ea5f-401f-a41a-147cdf83d466",timing=new {startTime=.29,duration=.07,
       leadInDuration=.025,returnDuration=.1,leadInProgressOffset=.25,returnProgressOffset=0d,easing="linear"},
       target=new {position=new {x=.5,y=.5},scale=.58,rotationY=20d,perspective=.8},
      focusEffect=new {shape="linear",target="fixed",center=new {x=.5,y=.5},angleDegrees=20d,blur=.1,softness=.3,size=.36,dimming=.09}},
      new {id="8e94096b-ea52-4855-9e2a-6bd9ecfe990d",timing=new {startTime=.365,duration=.055,
       leadInDuration=.04,returnDuration=.065,leadInProgressOffset=0d,returnProgressOffset=.2,easing="linear"},
       target=new {position=new {x=.5,y=.5},scale=.65,rotationY=-20d,perspective=.7}},
      new {id="35ba98cf-b0c0-4c1c-851c-a6d27381788a",timing=new {startTime=.83,duration=.02,
       leadInDuration=0d,returnDuration=0d,leadInProgressOffset=0d,returnProgressOffset=0d,easing="linear"},
       target=new {position=new {x=.5,y=.5},scale=.7,rotationY=11d,perspective=.6}}},
     cameraMotionClips=new[]{new {id="011d45c6-4b49-481a-b8a8-f9517de1057e",groupID="c17187c1-ea5f-401f-a41a-147cdf83d466",
      timing=new {startTime=.30,duration=.075,leadInDuration=.01,returnDuration=.01,leadInProgressOffset=.25,
       returnProgressOffset=.4,easing="linear"},
      target=new {layout=new {kind="shape",shape="圆形"},position=new {x=.18,y=.74},size=.22,roundness=.5,opacity=.9}}},
     audioClips=new[]{
      new {id="6d15bb29-02fc-4fb9-9cf1-93bf22e86e77",timing=new{startTime=.02,duration=.14},sourcePath="media/mic.m4a",
       sourceStart=.06,playbackRate=1.25,volume=.55,isMuted=false,fadeIn=.015,fadeOut=.015,kind="effect",ducksUnderSpeech=false},
      new {id="e7fe024d-4cae-48e1-b89b-d6bc0927a3d9",timing=new{startTime=.73,duration=.14},sourcePath="media/mic.m4a",
       sourceStart=.15,playbackRate=1d,volume=.75,isMuted=true,fadeIn=.015,fadeOut=.015,kind="effect",ducksUnderSpeech=false}},
     mediaAssets=new[]{
     new {path="media/title.png",kind="image",name="Title design"},
     new {path="media/mic.m4a",kind="audio",name="Extra voice"},
     new {path="media/motion.html",kind="animation",name="Extra motion"},
     new {path="media/take.mp4",kind="video",name="B-roll"},
     new {path="media/missing.png",kind="image",name="Missing item"},
     new {path="/unavailable/external.png",kind="image",name="External item"}
    }},
    canvas=new {aspectRatio="16:9",padding=105d,cornerRadius=24d,shadowStrength=.25,borderWidth=3d,borderHex="#3779C0",
     contentPosition=new {x=.48,y=.52},contentScale=.95,screenFrame="windowLight",screenFrameTitle="Mac capture",screenFrameScale=1.15,screenFrameToolbarScale=1.12,screenFrameOuterCornerRadius=14,screenFrameContentCornerRadius=9,
     backgroundSource=new {kind="pattern",patternPreset="\u5de5\u7a0b\u767d\u7f51\u683c"},patternScale=1.3,patternOpacity=.4,
     crop=new {x=.1,y=.08,width=.8,height=.8}},
    camera=new {shape="原始比例",size=.35,position=new {x=.24,y=.66},borderWidth=1d,shadowStrength=0d,
     roundness=.2,isMirrored=false,contentPosition=new{x=.58,y=.5},contentScale=1.1},
    cameraContentCrop=new {x=.35,y=.05,width=.6,height=.9},
    media=new {screen=new {relativePath="media/screen.mp4"},camera=new {relativePath="media/take.mp4",
     startOffset=.24,sourceStartTime=.05,sourceTimeScale=1.1,sourceEndTime=.39},
     microphone=new {relativePath="media/mic.m4a",startOffset=.21,sourceStartTime=.06,sourceTimeScale=1.1,sourceEndTime=.57}},
    additionalSources=new[]{new {id=sourceId,name="Extra take",
     screenAppearance=new {screenFrame="none",cornerRadius=0,shadowStrength=0,borderWidth=12,borderColor="#A719C0"},
     media=new {screen=new {relativePath="media/take.mp4"},pointerEvents=new {relativePath="media/take-pointer.jsonl"}}}},
    recordingMarkers=new[]{
     new {id="ab07b33c-1212-4c9b-9868-fec811752a53",sourceID=(string)null,sourceTime=.18,number=1},
     new {id="d1973014-9856-4955-b777-151267542440",sourceID=sourceId,sourceTime=.21,number=2}
    }
   };
   File.WriteAllText(manifest,json.Serialize(description));
   var originalManifest=File.ReadAllBytes(manifest);
   await Task.Run(()=>VerifyMacWallpaperVariants(package,root,screen));
   var converted=await Task.Run(()=>OpenMacTimeline(FindMacProjectPackage(manifest)));
   RequireMcp(converted.Cuts.Count==4&&converted.Cuts[0].Speed==2&&converted.Cuts[0].Start==.1&&
    converted.Cuts[0].RecordingAssetId==converted.Recordings[1].Id&&converted.Cuts[1].RecordingAssetId==converted.Recordings[0].Id&&
    Math.Abs(converted.Length-.88)<1e-7&&converted.Subtitles.Single().Secondary=="Second line",
    "opening Mac package preserves source order, in and out points, speed and bilingual text");
   string movedFolder=Path.Combine(root,"migrated");
   Directory.CreateDirectory(movedFolder);
   string migrated=Path.Combine(movedFolder,"mac-copy.dogscwin");
   converted.Save(migrated);
   var native=EditDocument.ReadProject(migrated);
   native.Validate();
   RequireMcp(Path.GetFullPath(native.Source).StartsWith(movedFolder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&
    native.Cuts.Count==4&&native.Subtitles.Single().Text=="Mac caption"&&native.Assets.Count==4,
    "migrated Windows project reopens using only its copied source and media");
   var styles=EditDocument.Deserialize(native.Serialize());
   styles.Cuts[1].MacSegmentCanvasStyle.Scale=.63;styles.Cuts[1].MacSegmentCanvasStyle.Padding=42;
   var entryStyle=styles.CanvasStyleAt(.18);var midpointStyle=styles.CanvasStyleAt(.30);var targetStyle=styles.CanvasStyleAt(.44);
   RequireMcp(Math.Abs(entryStyle.Scale-.95)<.001&&Math.Abs(midpointStyle.Scale-.79)<.001&&
    Math.Abs(midpointStyle.Padding-56)<.001&&Math.Abs(targetStyle.Scale-.63)<.001&&entryStyle.Background=="obsidianGrid"&&
    styles.Style.Scale==.95&&styles.Style.Ratio=="16:9",
    "Mac segment canvas easing interpolates size and padding over .24s while the preset and global aspect stay distinct");
   using(var cursorMotion=new MotionEvaluator(native)){
    var cursor=cursorMotion.CursorAt(.1);
    RequireMcp(cursor.Visible&&cursor.Asset=="dot"&&cursor.PressScale==1&&native.CursorStyleAt(.1).Size==1.8&&
     native.CursorStyleAt(.22).Asset==native.Cursor.Asset&&native.Cursor.Asset!="dot",
     "Mac per-cut cursor appearance survives reopening and does not leak into the next recording");
   }
   var cursorModes=new EditDocument{IndependentCursor=true,Cuts=new List<Cut>{new Cut{Start=0,End=.8}},
    Pointer=new List<PointerSample>{
     new PointerSample{Time=0,X=.20,Y=.25},new PointerSample{Time=.1,X=.48,Y=.40},
     new PointerSample{Time=.207,X=.71,Y=.45,Click=true},
     new PointerSample{Time=.31,X=.75,Y=.51},new PointerSample{Time=.4,Visible=false},
     new PointerSample{Time=.57,X=.1,Y=.2},new PointerSample{Time=.63,X=.21,Y=.22}},
    MacDefaultCursorMotion=new ImportedCursorMotion{Mode="none"}};
   using(var testCursor=new MotionEvaluator(cursorModes))
    RequireMcp(Math.Abs(testCursor.CursorAt(.025).X-.27)<1e-8,"Mac no-smoothing mode interpolates linearly at original cursor knots");
   cursorModes.MacDefaultCursorMotion.Mode="medium";
   using(var testCursor=new MotionEvaluator(cursorModes))
    RequireMcp(Math.Abs(testCursor.CursorAt(.025).X-.27)>1e-4&&Math.Abs(testCursor.CursorAt(.207).X-.71)<1e-8,
     "Mac medium pointer mode uses monotone cubic interpolation and reaches its exact click");
   cursorModes.MacDefaultCursorMotion.Mode="smooth";
   using(var testCursor=new MotionEvaluator(cursorModes)){
    var precise=testCursor.CursorAt(.207);var afterGap=testCursor.CursorAt(.58);
    RequireMcp(Math.Abs(precise.X-.71)<1e-8&&Math.Abs(precise.Y-.45)<1e-8&&
     !testCursor.CursorAt(.45).Visible&&afterGap.Visible&&afterGap.X<.3,
     "Mac spring reattaches to the exact click and restarts across invisible cursor runs");
   }
   RequireMcp(native.Cuts[0].AudioOverride.SystemVolume==.64&&native.Cuts[0].AudioOverride.MicrophoneVolume==null&&
    native.Cuts[1].AudioOverride.IsMicrophoneMuted==false,
    "Mac UUID-keyed segment audio overrides survive import and reopening without becoming project defaults");
   var mix=StudioMedia.Import(primary);
   mix.Cuts=new List<Cut>{new Cut{Start=0,End=.35},new Cut{Start=.35,End=.70}};
   mix.Style.SystemVolume=1;mix.Style.Volume=1;
   PatchTimelineObject(mix,mix.Cuts[0].Id,new Dictionary<string,object>{{"audio",new Dictionary<string,object>{{"isMicrophoneMuted",true}}}});
   RequireMcp(ProjectAudio.HasMix(mix),"editing a single-source cut routes playback through its scoped audio mix");
   mix.AudioClips.Add(new AudioClip{Path=mic,Name="Independent recorded system sound",Kind="effect",FollowsRecording=true,
    SourceDuration=ProjectAudio.ProbeAudio(mic),Duration=mix.Length,Volume=1});
   PatchTimelineObject(mix,mix.Cuts[1].Id,new Dictionary<string,object>{{"audio",new Dictionary<string,object>{{"systemVolume",.2d}}}});
   string testMix=Path.Combine(root,"segment-audio-mix.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(mix,testMix,90,30,(_,message)=>{},CancellationToken.None);
    var signal=DecodeSystemAudio(testMix);
    double firstMic=SystemTone(signal,.12,440),nextMic=SystemTone(signal,.46,440),
     firstSystem=SystemTone(signal,.12,880),nextSystem=SystemTone(signal,.46,880);
    RequireMcp(firstMic<.01&&nextMic>.04&&firstSystem>.05&&nextSystem>.008&&nextSystem<firstSystem*.35,
     "the actual audio mix mutes the first microphone only and attenuates the second system sound only");
   });
   PatchTimelineObject(mix,mix.Cuts[0].Id,new Dictionary<string,object>{{"audio",null}});
   RequireMcp(mix.Cuts[0].AudioOverride==null&&mix.Cuts[1].AudioOverride.SystemVolume==.2&&mix.Style.SystemVolume==1,
    "resetting one clip's audio returns it to project defaults without editing another clip");
   var namedScene=SavedScenePreset.Capture(native,native.Cuts[1],"Independent framing");
   string namedScenePath=Path.Combine(root,"scene-presets.json");
   ScenePresetStore.Write(namedScenePath,new List<SavedScenePreset>{namedScene});
   var selectedScene=ScenePresetStore.Read(namedScenePath).Single();
   ScenePresetStore.SetDefault(namedScenePath,selectedScene.Id);
   var freshScene=StudioMedia.Import(primary);
   freshScene.Style.Volume=.38;
   var defaultScene=ScenePresetStore.ApplyDefault(namedScenePath,freshScene);
   RequireMcp(!Object.ReferenceEquals(defaultScene,freshScene)&&defaultScene.Style.Padding==selectedScene.Canvas.Padding&&
    defaultScene.Style.Volume==.38&&defaultScene.Source==freshScene.Source,
    "a starred preset initializes a new recording's scene without replacing its raw source or sound");
   var replacementPreset=SavedScenePreset.Capture(native,native.Cuts[0],selectedScene.Name);
   replacementPreset.Id=selectedScene.Id;replacementPreset.Canvas.Padding=63;
   ScenePresetStore.Replace(namedScenePath,replacementPreset);
   RequireMcp(ScenePresetStore.DefaultId(namedScenePath)==replacementPreset.Id&&
    ScenePresetStore.Read(namedScenePath).Single().Canvas.Padding==63,
    "updating a scene preset preserves its default identity and replaces its visual snapshot");
   ScenePresetStore.SetDefault(namedScenePath,null);
   RequireMcp(Object.ReferenceEquals(ScenePresetStore.ApplyDefault(namedScenePath,freshScene),freshScene),
    "clearing the starred default leaves new recordings unchanged");
   var sceneDestination=EditDocument.Deserialize(native.Serialize());
   var originalScene=sceneDestination.Cuts[1].MacSegmentCanvasStyle;
   selectedScene.Canvas.Padding=41;
   selectedScene.Apply(sceneDestination,new[]{sceneDestination.Cuts[0].Id});
   sceneDestination.Validate();
   RequireMcp(sceneDestination.Cuts[0].MacScenePresetId==namedScene.Id&&sceneDestination.Cuts[0].MacSegmentCanvasStyle.Padding==41&&
    Object.ReferenceEquals(sceneDestination.Cuts[1].MacSegmentCanvasStyle,originalScene)&&
    sceneDestination.Style.Ratio==native.Style.Ratio&&sceneDestination.Cuts[0].AudioOverride.SystemVolume==.64,
    "a named scene preset applies only to selected clips and retains global ratio, source media and audio mix");
   var cropPreset=SavedScenePreset.Capture(native,native.Cuts[0],"Crop preset",includeCrop:true);
   RequireMcp(cropPreset.SourceCrop!=null,"the explicit scene action captures a recording crop");
   cropPreset.SourceCrop=new CanvasCrop{X=.12,Y=.15,Width=.65,Height=.72};
   var croppedPresetDoc=EditDocument.Deserialize(native.Serialize());
   var sharedCropCut=croppedPresetDoc.Cuts[0];sharedCropCut.Crop=null;
   cropPreset.Apply(croppedPresetDoc,new[]{sharedCropCut.Id});
   RequireMcp(sharedCropCut.Crop==null&&croppedPresetDoc.RecordingCrop(sharedCropCut).X==.12,
    "a preset crop on an inheriting clip changes the owned recording crop, not a hidden clip override");
   var independentCropCut=croppedPresetDoc.Cuts[1];
   independentCropCut.Crop=new CanvasCrop{X=.03,Y=.04,Width=.85,Height=.85};
   var baseBefore=croppedPresetDoc.RecordingCrop(independentCropCut).X;
   cropPreset.Apply(croppedPresetDoc,new[]{independentCropCut.Id});
   RequireMcp(independentCropCut.Crop.X==.12&&croppedPresetDoc.RecordingCrop(independentCropCut).X==baseBefore&&
    sharedCropCut.AudioOverride.SystemVolume==.64,
    "a preset updates an existing occurrence crop only and leaves independent audio untouched");
   var sceneDoc=EditDocument.Deserialize(native.Serialize());
   var sceneCut=sceneDoc.Cuts[0];
   var mainScene=new Dictionary<string,object>{{"canvas",new Dictionary<string,object>{{"padding",120d},{"contentScale",.8d}}},
    {"cursor",new Dictionary<string,object>{{"size",2.2d}}},{"camera",new Dictionary<string,object>{{"roundness",.7d}}},
    {"motion",new Dictionary<string,object>{{"cursor","rapid"}}},{"presetName","demo"}};
   PatchTimelineObject(sceneDoc,sceneCut.Id,new Dictionary<string,object>{{"sceneStyle",mainScene}});
   RequireMcp(sceneCut.MacSegmentCanvasStyle.Padding==80&&sceneCut.MacSegmentCanvasStyle.Scale==.8&&
    sceneCut.MacSegmentCursorStyle.Size==2.2&&sceneCut.MacSegmentCameraStyle.MaskCornerRadius==.35&&
    sceneCut.MacSegmentCursorMotion.Mode=="rapid"&&sceneCut.MacScenePresetName=="demo"&&sceneDoc.Style.Ratio==native.Style.Ratio&&
    ProjectVideo.CameraForCut(sceneDoc,sceneCut)==null,
    "the Mac sceneStyle patch scopes several edits to one clip without changing output ratio or adding a camera");
   var roundtripScene=Map(EditDocument.Serializer().DeserializeObject(EditDocument.Serializer().Serialize(SceneStyleValue(sceneCut))));
   RequireMcp(McpNumber(Map(roundtripScene["canvas"]),"padding")==120&&StringArg(roundtripScene,"presetName")=="demo",
    "MCP returns scene values in Mac units");
   PatchTimelineObject(sceneDoc,sceneCut.Id,new Dictionary<string,object>{{"sceneStyle",null}});
   RequireMcp(SceneStyleValue(sceneCut)==null&&sceneCut.AudioOverride.SystemVolume==.64,
    "resetting a scene leaves its independent audio mix intact");
   RequireMcp(native.CaptionStyle.UseMacLayout&&native.CaptionStyle.Font=="mono"&&
    native.CaptionStyle.FontFamily=="Consolas"&&native.CaptionStyle.TextColor=="#F45420"&&
    native.CaptionStyle.Entrance=="fade"&&!native.CaptionStyle.Bold,
    "Mac subtitle design, color and animation survive project import and reopening");
   var captionEdit=new EditDocument{Cuts=new List<Cut>{new Cut{Start=0,End=5}}};
   captionEdit.Subtitles.Add(new SubtitleCue{Start=.5,End=1,Text="First",Secondary="Translation"});
   captionEdit.Subtitles.Add(new SubtitleCue{Start=1.5,End=2,Text="Next"});
   var insertedCue=CaptionAtPlayhead(captionEdit,.8,"Between");
   RequireMcp(insertedCue.Start==1&&insertedCue.End==1.5,"a subtitle placed on an occupied playhead fits only the next available gap");
   captionEdit.Subtitles.Add(insertedCue);
   SetSubtitleEdge(captionEdit,insertedCue,true,.2);SetSubtitleEdge(captionEdit,insertedCue,false,2.1);
   RequireMcp(insertedCue.Start==1&&insertedCue.End==1.5,"timeline subtitle trims cannot overlap neighbors");
   string pairedSrt=Path.Combine(root,"paired.srt");
   WriteSubtitleLanguageFiles(captionEdit,pairedSrt);
   RequireMcp(!File.ReadAllText(pairedSrt).Contains("Translation")&&
    File.ReadAllText(Path.ChangeExtension(pairedSrt,".secondary.srt")).Contains("Translation"),
    "manual SRT export can write separate primary and translation files");
   bool originalLanguage=EditorLanguage.English;
   try{
    EditorLanguage.English=false;
    var chromeWindow=new System.Windows.Window();var panel=new System.Windows.Controls.StackPanel();var label=new System.Windows.Controls.TextBlock{Text="\u5b57\u5e55"};
    var dynamicLabel=new System.Windows.Controls.TextBlock{Text="\u5b57\u5e55"};panel.Children.Add(label);panel.Children.Add(dynamicLabel);chromeWindow.Content=panel;
    EditorLanguage.ApplyChrome(chromeWindow);dynamicLabel.Text="project title";
    EditorLanguage.English=true;EditorLanguage.ApplyChrome(chromeWindow);
    var bilingualCard=new AppDialogWindow(null,"\u9879\u76ee\u540d\u79f0","",new[]{
     new DialogAction("cancel","\u53d6\u6d88")},input:"\u53d6\u6d88");
    RequireMcp(bilingualCard.Title=="Project Name"&&(string)bilingualCard.Actions["cancel"].Content=="Cancel"&&
     bilingualCard.Input.Text=="\u53d6\u6d88","English dialog shell preserves a Chinese project name in the input");
    RequireMcp(label.Text=="Subtitles"&&dynamicLabel.Text=="project title","static window chrome changes without overwriting a dynamic project label");
    RequireMcp(EditorLanguage.T("\u5b57\u5e55")=="Subtitles"&&EditorLanguage.T("\u542f\u7528 MCP \u7f16\u8f91")=="Enable MCP Editing"&&
     EditorLanguage.T("user-provided caption")=="user-provided caption","English translates known editor labels, not authored text");
    EditorLanguage.English=false;
    RequireMcp(EditorLanguage.T("\u5b57\u5e55")=="\u5b57\u5e55","changing the interface back restores the original label");
   }finally{EditorLanguage.English=originalLanguage;}
   RequireMcp(EditorAgentApi.Endpoint("http://127.0.0.1:1234/v1/").AbsolutePath=="/v1/chat/completions",
    "AI assistant accepts a user-selected local OpenAI-compatible endpoint");
   RequireMcp(!LocalAgentProvider(3)&&!LocalAgentProvider(4)&&LocalAgentProvider(1)&&LocalAgentProvider(2)&&
    EditorAgentApi.Endpoint(ProviderApiEndpoint(3)).AbsoluteUri=="https://api.moonshot.cn/v1/chat/completions"&&
    EditorAgentApi.Endpoint(ProviderApiEndpoint(4)).AbsoluteUri=="https://generativelanguage.googleapis.com/v1beta/openai/chat/completions",
    "Kimi and Gemini presets use official HTTPS API endpoints, not a native CLI or preconfigured account");
   string rememberedAi=Path.Combine(root,"synthetic-connection-prefs.json");
   WriteAgentPreference(rememberedAi,new AgentConnectionPreference{Provider=0,BaseUrl="https://example.test/v1/",Model=" fixture "});
   var savedAi=ReadAgentPreference(rememberedAi);
   RequireMcp(savedAi!=null&&savedAi.Provider==0&&savedAi.BaseUrl=="https://example.test/v1"&&savedAi.Model=="fixture"&&
    !File.ReadAllText(rememberedAi).Contains("Password"),"remembered API configuration contains only provider, endpoint and model");
   WriteAgentPreference(rememberedAi,new AgentConnectionPreference{Provider=4,BaseUrl="https://example.test",Model="other"});
   RequireMcp(ReadAgentPreference(rememberedAi).Provider==4&&ReadAgentPreference(rememberedAi).BaseUrl=="",
    "a fixed provider uses its official endpoint, not a previous custom URL");
   bool plainHostRejected=false;
   try{EditorAgentApi.Endpoint("http://example.test/v1");}catch(ArgumentException){plainHostRejected=true;}
   RequireMcp(plainHostRejected,"AI assistant does not send secrets to a non-local plaintext endpoint");
   var exampleAgentMessages=new List<Dictionary<string,object>>{new Dictionary<string,object>{{"role","user"},{"content","test only"}}};
   RequireMcp(!EditorAgentApi.Request("fake-model",exampleAgentMessages,false).Contains("tool_choice"),
    "AI chat does not expose editing tools when current project details are not opted in");
   Func<string,string,string> fakeAgent=(name,args)=>McpPipe.Json().Serialize(new {choices=new[]{
    new {message=new {content="",tool_calls=new[]{new {@function=new {name,arguments=args}}}}}}});
   string fakeEdit=fakeAgent("zoom_add","{\"start\":0.2,\"end\":0.6,\"x\":0.4,\"y\":0.5}");
   var agentAnswer=EditorAgentApi.Parse(fakeEdit,true);
   RequireMcp(agentAnswer.Edit!=null&&agentAnswer.Edit.Name=="zoom_add"&&agentAnswer.Edit.Args.Count==4,
    "an AI response produces a review proposal, not an automatic edit");
   foreach(string rejected in new[]{fakeAgent("media_import","{}"),fakeAgent("zoom_add","{\"start\":0.2,\"end\":0.6,\"x\":0.4,\"y\":0.5,\"path\":\"probe\"}")}){
    bool blocked=false;try{EditorAgentApi.Parse(rejected,true);}catch(InvalidDataException){blocked=true;}
    RequireMcp(blocked,"AI assistant rejects unapproved tools and extra fields");
   }
   bool unapprovedProposal=false;try{EditorAgentApi.Parse(fakeEdit,false);}catch(InvalidDataException){unapprovedProposal=true;}
   RequireMcp(unapprovedProposal,"AI assistant rejects tools without opting into project edits");
   string rewrite=fakeAgent("revise_current_subtitle","{\"text\":\"Rephrased\",\"secondary\":\"Translated\"}");
   var rewriteAnswer=EditorAgentApi.Parse(rewrite,false,true);
   RequireMcp(rewriteAnswer.Edit.Name=="revise_current_subtitle"&&
    (string)rewriteAnswer.Edit.Args["text"]=="Rephrased"&&!rewriteAnswer.Edit.Args.ContainsKey("id"),
    "one explicitly shared subtitle may receive replacement text without provider-chosen IDs");
   bool unconsentedSubtitle=false;try{EditorAgentApi.Parse(rewrite,true,false);}catch(InvalidDataException){unconsentedSubtitle=true;}
   RequireMcp(unconsentedSubtitle,"timeline duration permission does not grant subtitle sharing");
   bool wrongSubtitle=false;try{EditorAgentApi.Parse(fakeAgent("revise_current_subtitle","{\"text\":\"new\",\"id\":\"other-cue\"}"),false,true);}
    catch(InvalidDataException){wrongSubtitle=true;}
   RequireMcp(wrongSubtitle,"AI assistant cannot pick a different subtitle");
   var effectAnswer=EditorAgentApi.Parse(fakeAgent("propose_sound_effect","{\"kind\":\"pop\",\"start\":0.4,\"duration\":0.18}"),true);
   RequireMcp(effectAnswer.Edit.Name=="propose_sound_effect"&&(string)effectAnswer.Edit.Args["kind"]=="pop",
    "AI assistant can suggest one locally synthesized sound without file or download access");
   bool loudEffectDenied=false;try{EditorAgentApi.Parse(fakeAgent("propose_sound_effect","{\"kind\":\"pop\",\"start\":0.4,\"duration\":0.18,\"volume\":2}"),true);}
    catch(InvalidDataException){loudEffectDenied=true;}
   RequireMcp(loudEffectDenied,"AI assistant rejects sound levels past the reviewable range");
   string codexReply=McpPipe.Json().Serialize(new {message="Suggestion only",tool="propose_sound_effect",
    argumentsJson="{\"kind\":\"pop\",\"start\":0.4,\"duration\":0.18}"});
   var codexFrames=new[]{
    "{\"type\":\"thread.started\",\"thread_id\":\"fixture\"}",
    McpPipe.Json().Serialize(new {type="item.completed",item=new {type="agent_message",text=codexReply}}),
    "{\"type\":\"turn.completed\"}"};
   var codexAnswer=EditorCodexCli.Parse(EditorCodexCli.FinalMessage(codexFrames),true,false);
   RequireMcp(codexAnswer.Edit.Name=="propose_sound_effect"&&codexAnswer.Text=="Suggestion only",
    "a synthetic Codex turn uses the same reviewed local edit parser");
   bool codexConsent=false;try{EditorCodexCli.Parse(codexReply,false,false);}catch(InvalidDataException){codexConsent=true;}
   RequireMcp(codexConsent,"Codex cannot propose a project edit without explicit scope");
   string codexArgs=EditorCodexCli.Arguments("fixture-model",@"C:\test path\schema.json");
   RequireMcp(codexArgs.Contains("read-only")&&codexArgs.Contains("features.shell_tool=false")&&
    codexArgs.Contains("features.apps=false")&&codexArgs.Contains("--output-schema \"C:\\test path\\schema.json\"")&&
    !codexArgs.Contains("danger-full-access"),"Codex runner uses a bounded noninteractive launch and a quoted schema path");
   string claudeStructured=McpPipe.Json().Serialize(new {type="result",subtype="success",is_error=false,
    structured_output=new {message="Claude fixture",tool="",argumentsJson="{}"}});
   RequireMcp(EditorCodexCli.Parse(EditorCodexCli.ClaudeFinal(claudeStructured),false,false).Text=="Claude fixture",
    "Claude Code results use the same local review parser");
   string claudeArgs=EditorCodexCli.ClaudeArguments("sonnet",@"C:\test path\empty.json",EditorCodexCli.Schema(false,false));
   RequireMcp(claudeArgs.Contains("--restricted")&&claudeArgs.Contains("--strict-mcp-config")&&
    claudeArgs.Contains("--tools \"\"")&&!claudeArgs.Contains("bypassPermissions"),"Claude Code has no project tools or permission bypass");
   bool claudeFailure=false;try{EditorCodexCli.ClaudeFinal("{\"type\":\"result\",\"subtype\":\"error\",\"is_error\":true}");}
    catch(InvalidDataException){claudeFailure=true;}
   RequireMcp(claudeFailure,"Claude errors cannot be applied to a project");
   RequireMcp(EditorShortcut(System.Windows.Input.Key.Right,System.Windows.Input.ModifierKeys.Shift)=="forward5"&&
    Math.Abs(FrameNudge(5,60)-5d/60)<1e-9&&EditorShortcut(System.Windows.Input.Key.F1,System.Windows.Input.ModifierKeys.None)=="help",
    "Windows shortcut lookup supports one/five frame navigation and the new reference");
   RequireMcp(EditorShortcut(System.Windows.Input.Key.Q,System.Windows.Input.ModifierKeys.None)=="trimstart"&&
    EditorShortcut(System.Windows.Input.Key.W,System.Windows.Input.ModifierKeys.None)=="trimend","Q and W route to timeline trim");
   var trimDoc=EditDocument.Deserialize(native.Serialize());
   trimDoc.Cuts=new List<Cut>{new Cut{Start=0,End=.5},new Cut{Start=.55,End=1.05}};
   var leftTrim=MainTrimRange(trimDoc,.7,true);var rightTrim=MainTrimRange(trimDoc,.7,false);
   RequireMcp(leftTrim!=null&&Math.Abs(leftTrim.Start-.5)<1e-9&&Math.Abs(leftTrim.End-.7)<1e-9&&
    rightTrim!=null&&Math.Abs(rightTrim.Start-.7)<1e-9&&Math.Abs(rightTrim.End-1)<1e-9,
    "Q/W cuts only apply inside the current main segment and shift the rest of the program");
   var pixels=new byte[]{30,160,240,255,35,165,245,255,30,160,240,255,35,165,245,255};
   var copiedBitmap=System.Windows.Media.Imaging.BitmapSource.Create(2,2,96,96,System.Windows.Media.PixelFormats.Bgra32,null,pixels,8);
   var pasted=ClipboardSticker(copiedBitmap,.1,.3);
   var png=Convert.FromBase64String(pasted.ImageData);
   RequireMcp(pasted.Kind=="sticker"&&pasted.ImageWidth==2&&pasted.Start==.1&&png[0]==137&&png[1]==80,
    "a synthetic clipboard bitmap embeds in the timeline as a portable PNG sticker without a source file");
   RequireMcp(Math.Abs(AnchoredTimelineOffset(1300,2600,500,300,100)-700)<1e-9&&
    AnchoredTimelineOffset(2000,500,500,800,200)==0,"zoom keeps the frame under the pointer and clamps to real scroll limits");
   double sampled=HoverSampleAt(37,100,2,30);
   RequireMcp(Math.Abs(sampled-22d/30)<1e-9&&HoverSampleAt(-5,100,2,30)==0&&HoverSampleAt(110,100,2,30)<2,
    "timeline hover quantizes to a valid display frame without changing playback time");
   RequireMcp(Math.Abs(OverviewScrollOffset(25,100,1600,400)-400)<1e-9&&
    OverviewScrollOffset(100,100,1600,400)==1200&&OverviewScrollOffset(-8,100,1600,400)==0,
    "dragging the timeline overview pans using the full timeline scale without overscrolling");
   var presetScopeA=new Cut();var presetScopeB=new Cut();var presetScopeOther=new Cut();
   var selectedPreset=InitialScenePresetTargets(new[]{presetScopeA,presetScopeB},new[]{presetScopeA.Id,presetScopeB.Id,presetScopeOther.Id},presetScopeA.Id);
   RequireMcp(selectedPreset.SetEquals(new[]{presetScopeA.Id,presetScopeB.Id})&&
    InitialScenePresetTargets(new[]{presetScopeA},new[]{presetScopeOther.Id},presetScopeA.Id).SetEquals(new[]{presetScopeA.Id}),
    "scene preset dialog starts from the full compatible selection and falls back to the active clip");
   var groupDoc=EditDocument.Deserialize(native.Serialize());
   groupDoc.Cuts=new List<Cut>{new Cut{Start=0,End=.3},new Cut{Start=.3,End=.7},new Cut{Start=.7,End=1}};
   var ids=UpdatedPrimarySelection(groupDoc.Cuts,new string[0],-1,0,false,false);
   RequireMcp(ids.Count==1&&ids.Contains(groupDoc.Cuts[0].Id),"simple click establishes a single primary anchor");
   var band=UpdatedPrimarySelection(groupDoc.Cuts,ids,0,2,true,false);
   RequireMcp(band.Count==3,"Shift click includes all main clips between anchor and target");
   var toggled=UpdatedPrimarySelection(groupDoc.Cuts,band,0,1,false,true);
   var grouped=SelectedPrimaryRange(groupDoc,toggled);
   RequireMcp(toggled.Count==2&&!toggled.Contains(groupDoc.Cuts[1].Id)&&grouped!=null&&grouped.Start==0&&Math.Abs(grouped.End-1)<.00001,
    "Ctrl click toggles one main clip and export ranges enclose the selected bounds, including a gap like Mac");
   var gapId=groupDoc.Cuts[1].Id;var firstId=groupDoc.Cuts[0].Id;var lastId=groupDoc.Cuts[2].Id;
   double dropBoundary;
   int dropSlot=PrimaryDropSlot(groupDoc.Cuts,.94,out dropBoundary);
   var shuffled=PrimaryDropOrder(groupDoc.Cuts,toggled,dropSlot);
   RequireMcp(dropSlot==3&&Math.Abs(dropBoundary-1)<1e-9&&shuffled[0].Id==gapId&&shuffled[1].Id==firstId&&shuffled[2].Id==lastId,
    "drag destination is anchored to real clip boundaries and moving a group preserves its order");
   RequireMcp(groupDoc.Cuts[0].Id==firstId&&groupDoc.Cuts[1].Id==gapId,
    "hovering a reorder target does not modify the current program");
   RequireMcp(ShiftPrimarySelection(groupDoc.Cuts,toggled,-1)&&groupDoc.Cuts[0].Id==firstId&&
    groupDoc.Cuts[1].Id==lastId&&groupDoc.Cuts[2].Id==gapId,"reordering selected primary clips preserves their relative order");
   var soundTrim=TimedTrimPatch(.2,1,.4,2,.5,true);
   RequireMcp(Math.Abs((double)soundTrim["sourceStart"]-1)<1e-9&&
    Math.Abs((double)((Dictionary<string,object>)soundTrim["timing"])["start"]-.5)<1e-9,
    "leading audio trim keeps the correct original source position after retiming");
   RequireMcp(EditorShortcut(System.Windows.Input.Key.Z,System.Windows.Input.ModifierKeys.Control|System.Windows.Input.ModifierKeys.Shift)=="redo"&&
    EditorShortcut(System.Windows.Input.Key.K,System.Windows.Input.ModifierKeys.Control)=="ai"&&
    EditorShortcut(System.Windows.Input.Key.L,System.Windows.Input.ModifierKeys.Control|System.Windows.Input.ModifierKeys.Alt)=="media",
    "Windows exposes redo, AI and media shortcuts with Windows control keys");
   var captionDemo=new EditDocument{Subtitles=new List<SubtitleCue>{new SubtitleCue{Start=0,End=2,Text="Camera caption",Secondary=""}}};
   PatchSubtitleStyle(captionDemo.CaptionStyle,new Dictionary<string,object>{{"entrance","typewriter"},{"backgroundOpacity",0d},
    {"fontScale",.075},{"textColor","#FF4411"},{"font","serif"}});
   Func<double,int> redLetters=time=>{
    using(var image=new System.Drawing.Bitmap(160,90))using(var graphics=System.Drawing.Graphics.FromImage(image)){
     graphics.Clear(System.Drawing.Color.Black);SubtitleTrack.Draw(graphics,captionDemo,time,160,90);
     int letters=0;for(int y=0;y<90;y++)for(int x=0;x<160;x++){
      var pixel=image.GetPixel(x,y);if(pixel.R>90&&pixel.R>pixel.G+30)letters++;
     }
     return letters;
    }
   };
   RequireMcp(redLetters(.001)==0&&redLetters(.25)>0&&redLetters(.95)>redLetters(.25)&&redLetters(1.99)<redLetters(.95),
    "typewriter captions visibly reveal glyphs in place and fade at the outgoing edge");
   var localCursorMotion=native.CursorMotionAt(.1);
   RequireMcp(localCursorMotion.Mode=="medium"&&localCursorMotion.Mass==3.4&&localCursorMotion.Stiffness==530&&
    localCursorMotion.Damping==72&&native.CursorMotionAt(.22).Mode=="smooth",
    "Mac pointer motion style and spring values remain scoped to their clip on reopen");
   var cursorPhysicsEdit=EditDocument.Deserialize(native.Serialize());
   PatchSettings(cursorPhysicsEdit,new Dictionary<string,object>{{"motion",new Dictionary<string,object>{{"cursor","rapid"}}}});
   PatchTimelineObject(cursorPhysicsEdit,cursorPhysicsEdit.Cuts[0].Id,new Dictionary<string,object>{{"motion",
    new Dictionary<string,object>{{"cursor","none"},{"cursorSpringMass",4d}}}});
   RequireMcp(cursorPhysicsEdit.CursorMotionAt(.1).Mode=="none"&&cursorPhysicsEdit.CursorMotionAt(.1).Mass==4&&
    cursorPhysicsEdit.CursorMotionAt(.22).Mode=="rapid"&&cursorPhysicsEdit.SpringAt(.1).Mass==7,
    "MCP edits clip and project pointer motion independently without altering a screen spring override");
   PatchTimelineObject(cursorPhysicsEdit,cursorPhysicsEdit.Cuts[0].Id,new Dictionary<string,object>{{"motion",
    new Dictionary<string,object>{{"cursor",null}}}});
   RequireMcp(cursorPhysicsEdit.CursorMotionAt(.1).Mode=="rapid"&&cursorPhysicsEdit.SpringAt(.1).Mass==7,
    "MCP can reset only the cursor motion override");
   var spring=native.SpringAt(.1);
   RequireMcp(spring!=null&&spring.Mass==7&&native.SpringAt(.24)==null&&
    Math.Abs(MotionEvaluator.EasedProgress("spring",null,.3,spring)-MotionEvaluator.EasedProgress("spring",null,.3))>.03&&
    MotionEvaluator.EasedProgress("spring",null,0,spring)==0&&MotionEvaluator.EasedProgress("spring",null,1,spring)==1,
    "Mac clip spring parameters change the easing response only inside that occurrence");
   var cursorEdit=EditDocument.Deserialize(native.Serialize());
   PatchTimelineObject(cursorEdit,cursorEdit.Cuts[0].Id,new Dictionary<string,object>{{"cursorStyle",new Dictionary<string,object>{
    {"size",2.25d},{"clickEffectStyle","glow"}}}});
   RequireMcp(cursorEdit.CursorStyleAt(.1).Size==2.25&&cursorEdit.CursorStyleAt(.1).ClickEffect=="glow"&&
    cursorEdit.CursorStyleAt(.1).Asset=="dot"&&cursorEdit.CursorStyleAt(.22).Size==native.Cursor.Size,
    "MCP edits the selected clip cursor without changing its base project or other clips");
   PatchTimelineObject(cursorEdit,cursorEdit.Cuts[0].Id,new Dictionary<string,object>{{"cursorStyle",null}});
   RequireMcp(cursorEdit.Cuts[0].MacSegmentCursorStyle==null&&cursorEdit.CursorStyleAt(.1).Asset==cursorEdit.Cursor.Asset,
    "MCP reset restores the project's cursor style for one clip");
   var motionEdit=EditDocument.Deserialize(native.Serialize());
   PatchSettings(motionEdit,new Dictionary<string,object>{{"motion",new Dictionary<string,object>{{"screenSpringMass",4.8}}}});
   PatchTimelineObject(motionEdit,motionEdit.Cuts[0].Id,new Dictionary<string,object>{{"motion",new Dictionary<string,object>{{"screenSpringMass",9d}}}});
   RequireMcp(motionEdit.SpringAt(.1).Mass==9&&motionEdit.SpringAt(.22).Mass==4.8,
    "MCP can edit Mac spring settings at project and clip scope independently");
   PatchTimelineObject(motionEdit,motionEdit.Cuts[0].Id,new Dictionary<string,object>{{"motion",null}});
   RequireMcp(motionEdit.SpringAt(.1).Mass==4.8,"resetting a clip spring uses its project default");
   var appearance=native.Style;
   var frameGeometry=SceneLayout.Make(native,160,90,new Pose(),.25);
   var sourceGeometry=SceneLayout.Make(native,160,90,new Pose(),.12);
   RequireMcp(sourceGeometry.Header==0&&sourceGeometry.Decoration.BorderColor=="#A719C0"&&sourceGeometry.Decoration.Border==8&&
    frameGeometry.Header>3&&frameGeometry.Decoration.FrameTitle=="Segment frame",
    "Mac source-specific chrome follows its own recording while another source keeps the project frame");
   RequireMcp(appearance.Ratio=="16:9"&&appearance.Padding==70&&appearance.Radius==16&&appearance.Border==2&&
    appearance.Shadow==25&&appearance.BorderColor=="#3779C0"&&appearance.X==.48&&appearance.Y==.52&&appearance.Scale==.95&&
    appearance.Frame=="window"&&appearance.FrameTitle=="Mac capture"&&appearance.Background=="engineeringWhiteGrid"&&
    appearance.MacFrameGeometry&&appearance.ScreenFrameScale==1.15&&appearance.ScreenFrameToolbarScale==1.12&&
    Math.Abs(frameGeometry.Header-46d/12*1.15*1.12*.95)<.001&&
    appearance.ScreenFrameOuterCornerRadius==14&&appearance.ScreenFrameContentCornerRadius==9&&
    Math.Abs(frameGeometry.Radius-14d/12*1.15*.95)<.001&&Math.Abs(frameGeometry.DeviceContentRadius-9d/12*1.15*.95)<.001&&
    appearance.PatternScale==1.3&&appearance.PatternOpacity==.4&&appearance.Crop.X==.1,
    "Mac canvas styling migrates in 720-point units and survives Windows save/reopen");
   var blur=native.Overlays.Single(o=>o.Kind=="blur");var sticker=native.Overlays.Single(o=>o.Kind=="sticker");
   var mainMotion=native.MotionClips.Single(m=>m.MainId!=null);
   Func<double,double,double,bool> screenTilt=(time,expected,tolerance)=>Math.Abs(ScreenMotionModels.At(native,time).RotationY-expected)<tolerance;
   RequireMcp(native.ScreenMotions.Count==3&&native.ScreenMotions.All(m=>m.PostRoll)&&
    screenTilt(.28,0,.001)&&screenTilt(.29,5,.001)&&screenTilt(.34,20,.001)&&screenTilt(.362,20,.001)&&
    screenTilt(.375,10,.001)&&screenTilt(.419,-20,.001)&&screenTilt(.4525,-8,.001)&&
    screenTilt(.495,0,.001)&&screenTilt(.875,11,.001),
    "migrated Mac screen motion preserves entry offset, hold, subframe adjacency, post-roll phase and zero-return hold");
   RequireMcp(native.ScreenMotions[0].FocusEffect.Shape=="linear"&&native.ScreenMotions[0].FocusEffect.Angle==20&&
    native.ScreenMotions[0].FocusEffect.Size==.36,"Mac directional focus effect retains authored parameters on reopening");
   var beforeInspector=SceneLayout.Make(native,160,90,new Pose(),.01);
   var simulatedInspector=EditDocument.Deserialize(native.Serialize());
   simulatedInspector.ScreenBase=DefaultScreenBase(simulatedInspector);
   var afterInspector=SceneLayout.Make(simulatedInspector,160,90,new Pose(),.01);
   RequireMcp(simulatedInspector.ScreenBase.Scale==native.Style.Scale&&
    Math.Abs(beforeInspector.Video.Width-afterInspector.Video.Width)<.001,
    "opening the Mac screen motion inspector does not change the authored initial card scale");
   PatchSettings(simulatedInspector,new Dictionary<string,object>{{"canvas",new Dictionary<string,object>{{"contentScale",1.2},{"x",.42}}}});
   RequireMcp(simulatedInspector.ScreenBase.Scale==1.2&&simulatedInspector.ScreenBase.X==.42,
    "MCP canvas editing updates the same Mac base pose after opening the 3D inspector");
   var pivotDoc=EditDocument.Deserialize(native.Serialize());
   string focusId=pivotDoc.ScreenMotions[0].Id;
   PatchTimelineObject(pivotDoc,focusId,new Dictionary<string,object>{{"focusEffect",new Dictionary<string,object>{
    {"shape","radial"},{"target","fixed"},{"blur",.4}}}});
   RequireMcp(pivotDoc.ScreenMotions[0].FocusEffect.Shape=="radial"&&pivotDoc.ScreenMotions[0].FocusEffect.Blur==.4,
    "MCP edits an imported focus effect");
   PatchTimelineObject(pivotDoc,focusId,new Dictionary<string,object>{{"focusEffect",null}});
   RequireMcp(pivotDoc.ScreenMotions[0].FocusEffect==null,"MCP can disable the focus effect");
   var offCenter=pivotDoc.ScreenMotions[0].Target;offCenter.X=.21;offCenter.Y=.72;offCenter.Scale=1.55;
   var pivotLayout=SceneLayout.Make(pivotDoc,160,90,new Pose(),.34);
   var pivotPoint=pivotLayout.MacProjectionPivot.Value;
   var mappedPivot=pivotLayout.ScreenProjector(pivotDoc,.34,160,90).Project(pivotPoint.X,pivotPoint.Y);
   RequireMcp(Math.Abs(pivotPoint.X-(pivotLayout.Video.Left+pivotLayout.Video.Width*.21))<.001&&
    Math.Abs(pivotPoint.Y-(pivotLayout.Video.Top+pivotLayout.Video.Height*.72))<.001&&
    Math.Abs(mappedPivot.X-pivotPoint.X)+Math.Abs(mappedPivot.Y-pivotPoint.Y)<.001,
    "a Mac screen motion keeps the authored content point fixed while tilting the decorated card");
   var earlyLayout=SceneLayout.Make(pivotDoc,160,90,new Pose(),.292);
   var laterLayout=SceneLayout.Make(pivotDoc,160,90,new Pose(),.312);
   RequireMcp(earlyLayout.Video.Width<laterLayout.Video.Width&&
    Math.Abs(earlyLayout.MacProjectionPivot.Value.X-(earlyLayout.Video.Left+earlyLayout.Video.Width*.21))<.001,
    "Mac scale comes from the authored target, and the same content anchor applies during entry");
   var beautyProject=EditDocument.Deserialize(native.Serialize());
   var nativeBeauty=beautyProject.Recordings[0].Camera;
   ReadMacCameraStyle(nativeBeauty,new Dictionary<string,object>{{"beauty",new Dictionary<string,object>{{"smoothing",.55},{"whitening",.2}}}});
   var beautyCut=beautyProject.Cuts[1];
   ReadMacCameraStyle(beautyCut.MacSegmentCameraStyle,new Dictionary<string,object>{{"beauty",new Dictionary<string,object>{{"smoothing",.25},{"whitening",.1}}}});
   var recoveredBeauty=EditDocument.Deserialize(beautyProject.Serialize());
   RequireMcp(recoveredBeauty.Recordings[0].Camera.BeautySmoothing==.55&&recoveredBeauty.Recordings[0].Camera.BeautyWhitening==.2&&
     ProjectVideo.CameraForCut(recoveredBeauty,recoveredBeauty.Cuts[1]).BeautyWhitening==.1,
     "Mac camera beauty settings are preserved at recording and cut scope even without opening a capture device");
   using(var syntheticFace=new System.Drawing.Bitmap(80,80,System.Drawing.Imaging.PixelFormat.Format32bppArgb)){
    using(var painter=System.Drawing.Graphics.FromImage(syntheticFace))painter.Clear(System.Drawing.Color.FromArgb(184,131,103));
    var protectedEye=new System.Drawing.RectangleF(.30f,.39f,.25f,.18f);
    var box=new CameraBeautyRegion{Bounds=new System.Drawing.RectangleF(.2f,.15f,.6f,.7f),Protected=new[]{protectedEye}};
    using(var adjusted=CameraBeautyImage.Apply(syntheticFace,.35,1,new[]{box},CancellationToken.None)){
     RequireMcp(adjusted.GetPixel(46,48).R>syntheticFace.GetPixel(46,48).R+5&&
      adjusted.GetPixel(33,38).ToArgb()==syntheticFace.GetPixel(33,38).ToArgb()&&
      adjusted.GetPixel(5,5).ToArgb()==syntheticFace.GetPixel(5,5).ToArgb(),
      "the beauty operation lifts skin within a face without changing the protected feature or the background");
    }
    syntheticFace.SetPixel(46,48,System.Drawing.Color.FromArgb(204,151,123));
    using(var smoothed=CameraBeautyImage.Apply(syntheticFace,1,0,new[]{box},CancellationToken.None))
     RequireMcp(smoothed.GetPixel(46,48).R<syntheticFace.GetPixel(46,48).R-5&&
      smoothed.GetPixel(5,5).ToArgb()==syntheticFace.GetPixel(5,5).ToArgb(),
      "skin denoise smooths local texture without changing the background");
    RequireMcp(CameraBeautyImage.Apply(syntheticFace,.7,1,new CameraBeautyRegion[0],CancellationToken.None)==null,
     "no detected face leaves the frame untouched");
   }
   var previewLook=new RecordingCameraLook(Window,"-re -f lavfi -i color=c=green:s=320x240:r=12",new CameraBeautyProfile());
   previewLook.Show();
   bool previewReady;
   try{
    for(int tries=0;tries<60&&!previewLook.FrameReady&&!previewLook.PreviewFinished.IsCompleted;tries++)await Task.Delay(100);
    previewReady=previewLook.FrameReady;
   }finally{previewLook.Close();}
   await previewLook.PreviewFinished;
   RequireMcp(previewReady,"the local camera-look dialog can decode a synthetic preview without opening a physical camera");
   var recordingLook=new CameraBeautyProfile{Smoothing=.36,Whitening=.21};
   string recordingLookPath=Path.Combine(root,"capture-camera-look.json");
   recordingLook.Save(recordingLookPath);
   var rawCamera=EditDocument.Deserialize(native.Serialize()).Recordings[0].Camera;
   string originalCameraPath=rawCamera.Path;
   CameraBeautyProfile.Read(recordingLookPath).Apply(rawCamera);
   RequireMcp(rawCamera.BeautySmoothing==.36&&rawCamera.BeautyWhitening==.21&&rawCamera.Path==originalCameraPath,
    "capture camera preferences transfer to the recorded project without replacing original camera media");
   var baseCamera=native.Recordings[0].Camera;
   var docked=ProjectVideo.CameraBounds(native,.49,160,90);
   var segmentCamera=ProjectVideo.CameraForCut(native,native.Cuts[1]);
   RequireMcp(segmentCamera.Mirror&&segmentCamera.Y==.57&&!baseCamera.Mirror&&baseCamera.Y==.66&&
    segmentCamera.Path==baseCamera.Path&&docked.HasValue&&Math.Abs(docked.Value.Y-32.89)<.1,
    "Mac segment camera style overrides the shared recording placement without changing its original media or native base");
   RequireMcp(baseCamera.MacDockedCamera&&baseCamera.CameraSourceCrop.X==.35&&baseCamera.ContentScale==1.1&&
    baseCamera.ContentX==.58&&!baseCamera.Mirror&&docked.HasValue&&Math.Abs(docked.Value.Width-31.5)<.01&&
    Math.Abs(docked.Value.X-32.52)<.1,
    "migrated camera uses a cropped original ratio, Mac dock margins and independently authored content framing");
   var cameraPanel=EditDocument.Deserialize(native.Serialize());
   var panelCut=cameraPanel.Cuts[1];
   var beforePanel=cameraPanel.Serialize();
   var seenInPanel=RecordingCameraForInspector(cameraPanel,panelCut);
   RequireMcp(seenInPanel!=null&&seenInPanel.MacDockedCamera&&SameProjectJson(beforePanel,cameraPanel.Serialize()),
    "the camera panel displays the recording camera without changing the project");
   RequireMcp(ProjectVideo.CameraForCut(cameraPanel,cameraPanel.Cuts[0])==null&&seenInPanel.Mirror,
    "the camera panel respects sources with no camera and displays existing segment overrides");
   panelCut.MacSegmentCameraStyle=null;
   var overriddenCamera=RecordingCameraForInspector(cameraPanel,panelCut,true);
   overriddenCamera.X=.46;
   RequireMcp(ProjectVideo.CameraForCut(cameraPanel,panelCut).X==.46&&
    cameraPanel.Recordings[0].Camera.X==baseCamera.X&&overriddenCamera.Path==null&&
    ProjectVideo.CameraForCut(cameraPanel,cameraPanel.Cuts[0])==null,
    "recording-camera inspector changes only the selected clip appearance, not the source or the next clip");
   panelCut.MacSegmentCameraStyle=null;
   RequireMcp(ProjectVideo.CameraForCut(cameraPanel,panelCut).X==baseCamera.X,
    "resetting the camera inspector restores the recording's default");
   var layoutDraft=EditDocument.Deserialize(native.Serialize());
   layoutDraft.CameraMoves.Clear();layoutDraft.ScreenMotions.Clear();
   var layoutCamera=new CameraMove{Layout="circle",X=.22,Y=.7,Width=.35,Roundness=.5};
   var layoutScreen=new ScreenMotionState{X=.65,Y=.4,Scale=.72};
   layoutDraft.Style.ZoomTransition=.1;layoutDraft.Style.ZoomEasing="linear";
   var laterScreen=new ScreenMotionClip{Start=.62,End=.82};layoutDraft.ScreenMotions.Add(laterScreen);
   var layoutMove=ApplyCameraLayout(layoutDraft,.1,layoutCamera,layoutScreen);
   RequireMcp(layoutMove!=null&&Math.Abs(layoutMove.Start-.1)<1e-8&&Math.Abs(layoutMove.End-.6)<1e-8&&
    layoutMove.Enter==.1&&Math.Abs(layoutMove.Exit-.02)<1e-8&&layoutMove.MacTiming,
    "a paired layout fits its interval against both tracks, preserving the Mac transition duration");
   var layoutPartner=layoutDraft.ScreenMotions.Single(m=>m.GroupId==layoutMove.GroupId);
   RequireMcp(layoutPartner.Start==layoutMove.Start&&layoutPartner.End==layoutMove.End&&layoutPartner.PostRoll&&
    layoutPartner.Target.Scale==.72&&layoutMove.X==.22&&layoutPartner.Easing=="linear",
    "layout authoring creates a linked camera and screen clip with independently authored targets");
   layoutCamera.X=.47;layoutScreen.Scale=.81;
   var updatedLayout=ApplyCameraLayout(layoutDraft,.25,layoutCamera,layoutScreen);
   RequireMcp(Object.ReferenceEquals(updatedLayout,layoutMove)&&layoutDraft.CameraMoves.Count==1&&
    layoutDraft.ScreenMotions.Count==2&&layoutPartner.Target.Scale==.81&&layoutMove.X==.47,
    "updating an active paired layout keeps its IDs and does not add duplicate clips");
   layoutDraft.Validate();
   var reopenedLayout=EditDocument.Deserialize(layoutDraft.Serialize());
   var reopenedLayoutMove=reopenedLayout.CameraMoves.Single();
   RequireMcp(reopenedLayout.ScreenMotions.Any(m=>m.GroupId==reopenedLayoutMove.GroupId&&m.Target.Scale==.81),
    "the authored pair and edited targets survive project save-reopen");
   var pairedSource=ProjectVideo.CameraForCut(native,native.Cuts[1]);
   var saved=CaptureCameraLayout(native,.25,pairedSource," Near camera ");
   string savedPath=Path.Combine(root,"camera-layout-preferences.json");
   SaveCameraLayout(savedPath,saved);
   var restoredPreset=ReadCameraLayouts(savedPath).Single();
   RequireMcp(restoredPreset.Name=="Near camera"&&restoredPreset.CameraX==pairedSource.X&&
    restoredPreset.ScreenX==native.Cuts[1].MacSegmentCanvasStyle.X&&
    restoredPreset.ScreenScale==native.Cuts[1].MacSegmentCanvasStyle.Scale,
    "named presets retain the selected scene camera and authored screen pose independently of the project");
   saved.CameraX=.42;SaveCameraLayout(savedPath,saved);
   RequireMcp(ReadCameraLayouts(savedPath).Single().CameraX==.42,"saving the same name replaces only that layout");
   WriteCameraLayouts(savedPath,new List<SavedCameraLayout>());
   RequireMcp(ReadCameraLayouts(savedPath).Count==0,"removing the saved layout persists across reopen");
   var mcpLayout=EditDocument.Deserialize(native.Serialize());
   mcpLayout.CameraMoves.Clear();mcpLayout.ScreenMotions.Clear();
   EditParityTimeline(mcpLayout,"camera_layout_apply",new Dictionary<string,object>{{"time",.23},{"layout","fullscreen"},
    {"screen",new Dictionary<string,object>{{"scale",.60},{"x",.42}}}});
   mcpLayout.Validate();
   RequireMcp(mcpLayout.CameraMoves.Single().Layout=="fullscreen"&&mcpLayout.CameraMoves.Single().Width==1&&
    mcpLayout.CameraMoves.Single().GroupId==mcpLayout.ScreenMotions.Single().GroupId&&
    mcpLayout.ScreenMotions.Single().Target.X==.42&&mcpLayout.ScreenMotions.Single().Target.Scale==.60,
    "MCP applies a full-screen camera target paired with an independently specified screen pose");
   var blockedLayout=EditDocument.Deserialize(native.Serialize());
   blockedLayout.CameraMoves.Clear();blockedLayout.ScreenMotions.Clear();
   blockedLayout.CameraMoves.Add(new CameraMove{Start=.1,End=.6,MacTiming=true});
   blockedLayout.ScreenMotions.Add(new ScreenMotionClip{Start=.45,End=.65});
   var untouchedLayout=blockedLayout.Serialize();
   RequireMcp(ApplyCameraLayout(blockedLayout,.2,layoutCamera,layoutScreen)==null&&
    SameProjectJson(untouchedLayout,blockedLayout.Serialize()),
    "a paired layout conflicting with a later screen clip leaves the whole project unchanged");
   var cameraScope=EditDocument.Deserialize(native.Serialize());
   var cameraOccurrence=cameraScope.Cuts[1];
   PatchTimelineObject(cameraScope,cameraOccurrence.Id,new Dictionary<string,object>{{"camera",new Dictionary<string,object>{
    {"position",new Dictionary<string,object>{{"x",.43}}},{"scaleDuringZoom",.85}}}});
   var changedScope=ProjectVideo.CameraForCut(cameraScope,cameraOccurrence);
   RequireMcp(changedScope.X==.43&&changedScope.MacScaleDuringZoom==.85&&changedScope.Mirror&&
    cameraScope.Recordings[0].Camera.X==baseCamera.X&&cameraScope.Recordings[0].Camera.MacScaleDuringZoom==baseCamera.MacScaleDuringZoom,
    "MCP camera changes are confined to the selected recording clip and retain unspecified style fields");
   PatchTimelineObject(cameraScope,cameraOccurrence.Id,new Dictionary<string,object>{{"camera",null}});
   RequireMcp(cameraOccurrence.MacSegmentCameraStyle==null&&ProjectVideo.CameraForCut(cameraScope,cameraOccurrence).X==baseCamera.X,
    "MCP can restore a camera clip to its source settings");
   var cameraMove=native.CameraMoves.Single();
   var linked=EditDocument.Deserialize(native.Serialize());var linkedScreen=linked.ScreenMotions[0];var linkedCamera=linked.CameraMoves[0];
   RequireMcp(linkedCamera.GroupId=="c17187c1-ea5f-401f-a41a-147cdf83d466"&&linkedCamera.GroupId==linkedScreen.GroupId,
    "Mac camera and screen keep their motion group after saving and reopening");
   PatchTimelineObject(linked,linkedCamera.Id,new Dictionary<string,object>{{"start",.302},{"end",.377}});
   RequireMcp(Math.Abs(linkedScreen.Start-.292)<1e-8&&Math.Abs(linkedScreen.End-.362)<1e-8,
    "MCP camera timing shifts its paired screen clip");
   PatchTimelineObject(linked,linkedScreen.Id,new Dictionary<string,object>{{"end",.365}});
   RequireMcp(Math.Abs(linkedCamera.End-.380)<1e-8&&Math.Abs(linkedCamera.Start-.302)<1e-8,
    "MCP trailing-edge resize on the screen motion also changes its paired camera");
   linked.Validate();
   var restore=CaptureMotionPartners(linked,linkedScreen.GroupId,linkedScreen.Id);
   SyncMotionGroup(linked,linkedScreen.GroupId,linkedScreen.Id,.01,.01);
   RequireMcp(Math.Abs(linkedCamera.Start-.312)<1e-8,"screen drag moves the linked camera");
   restore();
   SyncMotionGroup(linked,linkedScreen.GroupId,linkedScreen.Id,-.01,-.01);
   RequireMcp(Math.Abs(linkedCamera.Start-.292)<1e-8&&Math.Abs(linkedCamera.End-.37)<1e-8,
    "reversing the screen drag reapplies the delta from the gesture origin rather than compounding");
   restore();
   var restoreCameraPartners=CaptureMotionPartners(linked,linkedCamera.GroupId,linkedCamera.Id);
   double cameraOrigin=linkedCamera.Start,cameraDuration=linkedCamera.End-cameraOrigin;
   MoveCameraMotion(linked,linkedCamera,cameraOrigin,cameraDuration,-.01,0,linked.Length,restoreCameraPartners);
   RequireMcp(Math.Abs(linkedScreen.Start-.282)<1e-8&&Math.Abs(linkedScreen.End-.355)<1e-8,
    "dragging the camera motion also shifts its linked screen from the snapshot");
   MoveCameraMotion(linked,linkedCamera,cameraOrigin,cameraDuration,.004,0,linked.Length,restoreCameraPartners);
   RequireMcp(Math.Abs(linkedCamera.Start-.306)<1e-8&&Math.Abs(linkedScreen.End-.365)<1e-8,
    "a reversed camera drag moves its own clip but cannot force the linked screen into its neighbor");
   linked.Validate();
   var cameraBox=ProjectVideo.CameraBounds(native,.35,160,90);
   var zoomedCameraDoc=EditDocument.Deserialize(native.Serialize());
   zoomedCameraDoc.Zooms.Add(new Zoom{Start=.29,End=.401,Scale=1.565,EnterDuration=0,ExitDuration=0,Easing="linear"});
   var zoomedCamera=ProjectVideo.CameraBounds(zoomedCameraDoc,.35,160,90);
   RequireMcp(zoomedCamera.HasValue&&Math.Abs(zoomedCamera.Value.Width-19.8*.7)<.02,
    "camera authored size scales with a fully active recording zoom");
   var settings=EditDocument.Deserialize(native.Serialize());
   string recordingId=settings.Recordings[0].Id;
   PatchCameraSettings(settings,new Dictionary<string,object>{{"recordingID",recordingId},{"scaleDuringZoom",.55d}});
   RequireMcp(SettingsCamera(settings,recordingId).MacScaleDuringZoom==.55&&
    settings.Cuts[1].MacSegmentCameraStyle.MacScaleDuringZoom==.7&&native.Recordings[0].Camera.MacScaleDuringZoom==.7,
    "MCP can edit the identified recording without overwriting a per-cut camera override or its original");
   var authored=EditDocument.Deserialize(native.Serialize());
   authored.CameraMoves.Clear();
   EditParityTimeline(authored,"camera_motion_add",new Dictionary<string,object>{{"start",.3},{"end",.4},{"x",.3}});
   RequireMcp(authored.CameraMoves.Single().MacTiming&&authored.CameraMoves.Single().Layout=="original"&&
    authored.CameraMoves.Single().X==.3&&ProjectVideo.CameraBounds(authored,.37,160,90).HasValue,
    "MCP can add camera motion to the recorded source at the playhead");
   var cameraEntry=ProjectVideo.CameraBounds(native,.30,160,90);var cameraReturn=ProjectVideo.CameraBounds(native,.38,160,90);
   RequireMcp(cameraMove.MacTiming&&cameraMove.Layout=="circle"&&cameraMove.Enter==.01&&cameraMove.Exit==.01&&cameraMove.Opacity==.9&&
    cameraBox.HasValue&&Math.Abs(cameraBox.Value.Width-19.8)<.01&&Math.Abs(cameraBox.Value.Left-27.3)<.1&&
    cameraEntry.HasValue&&Math.Abs(cameraEntry.Value.Width-28.575)<.02&&
    cameraReturn.HasValue&&Math.Abs(cameraReturn.Value.Width-27.99)<.03,
    "Mac camera motion keeps docked output geometry, entry phase and post-roll phase with cropped aspect");
   var framedMedia=EditDocument.Deserialize(native.Serialize());
   var framedHtml=framedMedia.Cuts[2];var framedStill=framedMedia.Cuts[3];
   var darkCard=new Dictionary<string,object>{{"canvas",new Dictionary<string,object>{{"padding",120d},
    {"backgroundSource",new Dictionary<string,object>{{"kind","pattern"},{"patternPreset","obsidianGrid"}}}}}};
   PatchTimelineObject(framedMedia,framedHtml.Id,new Dictionary<string,object>{{"sceneStyle",darkCard},
    {"media",new Dictionary<string,object>{{"usesFrameStyle",true},{"properties",new Dictionary<string,object>{{"display","Updated"}}}}}});
   PatchTimelineObject(framedMedia,framedStill.Id,new Dictionary<string,object>{{"sceneStyle",darkCard},
    {"media",new Dictionary<string,object>{{"usesFrameStyle",true},{"name","Framed still"}}}});
   var framedMotion=framedMedia.MotionClips.Single(m=>m.MainId==framedHtml.Id);
   RequireMcp(framedMotion.Framed&&framedStill.StillFramed&&framedStill.StillImageName=="Framed still"&&
    (string)framedMotion.Properties["display"]=="Updated"&&framedHtml.MacSegmentCanvasStyle.Padding==80,
    "main-track media IDs can edit both framing and HTML properties");
   string framedFile=Path.Combine(root,"framed-main-media.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(framedMedia,framedFile,90,30,(_,message)=>{},CancellationToken.None);
    foreach(double t in new[]{.63,.78}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(framedFile,t,160)))
     using(var image=new System.Drawing.Bitmap(bytes)){
      var center=image.GetPixel(80,45);var outer=image.GetPixel(4,4);
      RequireMcp(center.R>130&&outer.R<90&&outer.G<90&&outer.B<105&&center.R>outer.R+70,
       "framed main-track HTML and still images render inside the authored scene background");
     }
    }
   });
   var attached=native.AudioClips.Single(a=>a.Id==mainMotion.AudioId);
   RequireMcp(Math.Abs(attached.Start-.52)<1e-7&&attached.SourceStart==.12&&attached.Volume==.7&&attached.FadeIn==.02&&
    ProjectMotion.SoundtrackSpeed(native,attached.Id)==1.5&&File.Exists(attached.Path),
    "Mac main motion soundtrack retains placement, source offset, rate, volume and fade on reopening");
   var overlay=native.VideoClips.Single();
   var macMotion=native.MotionClips.Single(m=>m.MainId==null&&m.CameraSlot==null);
   RequireMcp(native.AudioClips.Any(a=>a.Id==macMotion.AudioId&&a.Volume==.25&&a.SourceStart==.3),
    "Mac standalone motion soundtrack follows its original source offset and gain");
   var slotMotion=native.MotionClips.Single(m=>m.CameraSlot!=null);
   var slot=ActiveCameraSlot(native,.44,160,90,native.Recordings[0].Camera);
   RequireMcp(slotMotion.Start==.40&&slot!=null&&slot.AboveGraphics&&slot.ContentScale==1.3&&
    Math.Abs(slot.Rect.X-48)<.1&&Math.Abs(slot.Rect.Width-32)<.1,"Mac overlay camera slot retains framing after Windows save and reopen");
   RequireMcp(native.Cuts[2].Id==mainMotion.MainId&&native.Cuts[2].Black&&
    Math.Abs(mainMotion.Start-.52)<1e-7&&Math.Abs(mainMotion.Duration-.2)<1e-7&&mainMotion.SourceStart==.12&&
    ProjectMotion.MotionSpeed(native,mainMotion)==1.5&&(string)mainMotion.Properties["display"]=="Main",
    "Mac main HTML occurrence retains its output slot, source time, rate and editable property");
   RequireMcp(macMotion.Start==.12&&macMotion.SourceStart==.3&&macMotion.Opacity==.8&&
    (string)macMotion.Properties["display"]=="Mac","Mac HTML keeps the typed property, source offset and opacity on reopening");
   RequireMcp(overlay.Start==.28&&overlay.SourceStart==.1&&overlay.PlaybackRate==1.5&&overlay.Opacity==.6&&overlay.Volume==.4&&
    native.VisualLayerKeys().SequenceEqual(new[]{"s:"+sticker.Id,"v:"+overlay.Id,"m:"+macMotion.Id})&&File.Exists(overlay.Path),
    "Mac video overlay preserves source window, opacity, volume, portable file and cross-kind layer order");
   RequireMcp(sticker.Start==.24&&sticker.ExitAnimation=="none"&&sticker.Curve=="smooth"&&sticker.X==.72&&sticker.Opacity==.7,
    "migrated editable sticker retains timing, position, animation and opacity");
   RequireMcp(native.Zooms.Single().Easing=="linear"&&native.Zooms.Single().EnterDuration==.03&&native.Zooms.Single().Scale==1.35&&
    blur.X==.2&&blur.Width==.48,
    "migrated zoom and redaction keep timing and editable source coordinates");
   string migratedOutput=Path.Combine(movedFolder,"mac-cut-order.mp4");
   await Task.Run(()=>{
    StudioRenderer.Export(native,migratedOutput,90,30,(_,message)=>{},CancellationToken.None);
    var focusControl=EditDocument.Deserialize(native.Serialize());focusControl.ScreenMotions[0].FocusEffect=null;
    string withoutFocus=Path.Combine(movedFolder,"without-migrated-focus.mp4");
    StudioRenderer.Export(focusControl,withoutFocus,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(!StudioMedia.Frame(migratedOutput,.32,160).SequenceEqual(StudioMedia.Frame(withoutFocus,.32,160)),
     "Mac focus effect changes the encoded frame with the same perspective");
    var clean=EditDocument.Deserialize(native.Serialize());clean.Overlays.Clear();
    string control=Path.Combine(movedFolder,"without-migrated-blur.mp4");
    StudioRenderer.Export(clean,control,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(!StudioMedia.Frame(migratedOutput,.11,160).SequenceEqual(StudioMedia.Frame(control,.11,160)),
     "migrated blur changes actual encoded frames");
    RequireMcp(!StudioMedia.Frame(migratedOutput,.38,160).SequenceEqual(StudioMedia.Frame(control,.38,160)),
     "migrated sticker remains visible under the partially transparent video overlay");
    using(var renderedCanvas=new MemoryStream(StudioMedia.Frame(migratedOutput,.21,160)))
    using(var image=new System.Drawing.Bitmap(renderedCanvas)){
     var background=image.GetPixel(2,2);
     RequireMcp(background.R<85&&background.G<85&&background.B<105&&native.Style.Ratio=="16:9"&&image.Width==160&&image.Height==90,
      "migrated per-segment dark background appears in the encoded MP4 without replacing the project ratio");
    }
    var noScreenMotion=EditDocument.Deserialize(native.Serialize());noScreenMotion.ScreenMotions.Clear();
    string withoutScreenMotion=Path.Combine(movedFolder,"without-migrated-screen-motion.mp4");
    StudioRenderer.Export(noScreenMotion,withoutScreenMotion,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(!StudioMedia.Frame(migratedOutput,.34,160).SequenceEqual(StudioMedia.Frame(withoutScreenMotion,.34,160)),
     "migrated screen motion changes projected geometry in the encoded MP4");
    var noVideo=EditDocument.Deserialize(native.Serialize());noVideo.VideoClips.Clear();
    string withoutVideo=Path.Combine(movedFolder,"without-migrated-overlay.mp4");
    StudioRenderer.Export(noVideo,withoutVideo,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(!StudioMedia.Frame(migratedOutput,.38,160).SequenceEqual(StudioMedia.Frame(withoutVideo,.38,160)),
     "migrated video overlay changes actual encoded frames");
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.22,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel((int)(frame.Width*.18),(int)(frame.Height*.21));
     RequireMcp(pixel.R>110&&pixel.B>130&&pixel.G<90,"migrated HTML paints the intended location in encoded MP4");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.62,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(pixel.R>170&&pixel.B>170&&pixel.G<70,"migrated Mac main HTML renders as authored instead of its placeholder video");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.32,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel((int)(frame.Width*.23),(int)(frame.Height*.67));
     RequireMcp(pixel.G>140&&pixel.R<80,"migrated camera motion shows the camera at its authored position on the exported frame");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.42,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel((int)(frame.Width*.4),frame.Height/2);
     RequireMcp(pixel.G>150&&pixel.R<80,"migrated Mac camera draws above the motion in the intended aperture");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.49,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel(48,54);
     RequireMcp(pixel.G>145&&pixel.R<80,"migrated camera crop and docking reach the encoded frame: "+pixel);
    }
    RequireMcp(native.Cuts[3].StillImageName=="Still card"&&File.Exists(native.Cuts[3].StillImagePath),
     "Mac still card stays an image when the Windows project reopens");
    using(var still=new MemoryStream(StudioMedia.Frame(migratedOutput,.79,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(pixel.R>150&&pixel.G>65&&pixel.B<90,"migrated still paints the correct frame instead of a video placeholder");
    }
    var macAudio=native.AudioClips.Single(a=>a.Id=="6d15bb29-02fc-4fb9-9cf1-93bf22e86e77");
    var muted=native.AudioClips.Single(a=>a.Id=="e7fe024d-4cae-48e1-b89b-d6bc0927a3d9");
    RequireMcp(macAudio.SourceStart==.06&&macAudio.PlaybackRate==1.25&&muted.IsMuted&&muted.Volume==.75&&
     File.Exists(macAudio.Path),"Mac timeline audio preserves its trim, rate, mute and saved gain");
    var samples=DecodeSystemAudio(migratedOutput);
    RequireMcp(SystemTone(samples,.04,880)>.009&&SystemTone(samples,.76,880)<.002,
     "actual MP4 includes the independent effect and keeps the muted clip silent");
    RequireMcp(SystemTone(samples,.57,880)>.009,"actual MP4 samples include the migrated main motion soundtrack");
   });
   RequireMcp(Math.Abs(StudioMedia.Import(migratedOutput).Duration-native.Length)<.10,
    "Mac source sequence and captions export as a Windows project");
   var originalMedia=File.ReadAllBytes(primary);
   string editing=Path.Combine(root,"editing.dogscwin");
   var target=StudioMedia.Import(screen);target.Cuts[0].End=.5;target.Style.AutoZoom=false;target.Save(editing);
   dirty=false;await Load(editing);
   string before=Doc.Serialize();
   await ImportRecordingSources(new[]{manifest,package});
   RequireMcp(Doc.Recordings.Count==2&&Doc.Length==.5&&undo.Count==1,"Mac package adds both screens without placing clips");
   var bin=Doc.Assets.ToDictionary(asset=>asset.Name);
   RequireMcp(bin.Count==4&&bin["Title design"].Kind=="image"&&bin["Extra voice"].Kind=="audio"&&
    bin["Extra motion"].Kind=="animation"&&bin["B-roll"].Kind=="video"&&
    File.ReadAllBytes(bin["Title design"].PortablePath).SequenceEqual(File.ReadAllBytes(binImage))&&
    Doc.Overlays.Count==0&&Doc.AudioClips.Count==0&&Doc.MotionClips.Count==0,
    "Mac package copies supported bin files without inserting editable timeline elements");
   var apple=Doc.Recordings[0];
   RequireMcp(!apple.Source.SourceAudio&&apple.SystemAudio.Single().Path==apple.Source.SourcePath,
    "Mac system audio is recognized without creating a duplicate screen file or a microphone track");
   RequireMcp(apple.Name=="Mac original"&&apple.Source.Crop.X==.1&&Doc.Recordings[1].Name=="Extra take"&&
    !string.Equals(apple.Source.SourcePath,primary,StringComparison.OrdinalIgnoreCase)&&
    originalMedia.SequenceEqual(File.ReadAllBytes(apple.Source.SourcePath)),
    "Mac screens are copied into Windows with distinct names and source crop");
   RequireMcp(apple.Markers.Single()==.18&&Doc.Recordings[1].Markers.Single()==.21&&
    Doc.Recordings[1].Pointer.Select(p=>p.Time).SequenceEqual(new[]{.1,.24})&&
    Doc.Recordings[1].Pointer.Last().Click&&!Doc.TimelineMarkers().Any(),
    "Mac JSONL pointer and markers belong only to their recording until it is placed");
   string added=Doc.Serialize();
   await ImportRecordingSources(new[]{package});
   RequireMcp(SameProjectJson(Doc.Serialize(),added)&&undo.Count==1,"Mac folder and manifest entry points share the same identity");
   History(false);RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo Mac package import");
   History(true);RequireMcp(SameProjectJson(Doc.Serialize(),added),"redo Mac package import");
   string legacy=Path.Combine(root,"Legacy.silkyproject");
   Directory.CreateDirectory(legacy);
   File.Copy(screen,Path.Combine(legacy,"capture.mov"));
   string legacyManifest=Path.Combine(legacy,"project.json");
   File.WriteAllText(legacyManifest,json.Serialize(new {version=23,title="Legacy Mac",
    media=new {screen=new {relativePath="capture.mov"}}
   }));
   await ImportRecordingSources(new[]{legacy});
   RequireMcp(Doc.Recordings.Count==3&&Doc.Recordings.Last().Name=="Legacy Mac"&&Doc.Length==.5,"legacy extension uses the same source import");
   string stable=Doc.Serialize();
   File.WriteAllText(legacyManifest,json.Serialize(new {version=29,media=new {screen=new {relativePath="capture.mov"}}}));
   try { await ImportRecordingSources(new[]{legacy});throw new Exception("A future Mac project schema was accepted."); }
   catch(InvalidDataException) { }
   RequireMcp(SameProjectJson(Doc.Serialize(),stable)&&originalManifest.SequenceEqual(File.ReadAllBytes(manifest))&&
    originalMedia.SequenceEqual(File.ReadAllBytes(primary)),"unsupported schema leaves the Windows edit and source package untouched");
   PlaceRecordingSource(Doc.Recordings[1].Id,.5);
   RequireMcp(Math.Abs(Doc.TimelineMarkers().Single()-.71)<1e-7&&
    Doc.TimelinePointer().Any(p=>p.Click&&Math.Abs(p.Time-.74)<1e-7&&p.X==.75),
    "Mac pointer clicks and markers map from recording seconds to output seconds");
   string export=Path.Combine(root,"imported-screen.mp4");
   await Task.Run(()=>StudioRenderer.Export(Doc,export,90,30,(_,message)=>{},CancellationToken.None));
   RequireMcp(new FileInfo(export).Length>0&&Math.Abs(StudioMedia.Import(export).Duration-Doc.Length)<.11,
    "Mac recording placed through the Windows library contributes to actual export");
   PlaceRecordingSource(Doc.Recordings[0].Id,Doc.Length);
   string portable=Path.Combine(root,"mac-sound.dogscwin");
   Doc.Save(portable);
   var soundDoc=EditDocument.ReadProject(portable);
   var soundAsset=soundDoc.Recordings[0];
   RequireMcp(soundDoc.Assets.Count==4&&File.ReadAllText(soundDoc.Assets.Single(a=>a.Kind=="animation").PortablePath)==File.ReadAllText(binHtml),
    "save and reopen preserve Mac package bin assets and their bytes");
   double macStart=soundDoc.Length-soundDoc.Cuts.Last().Length;
   var macCamera=soundAsset.Camera;
   RequireMcp(macCamera!=null&&macCamera.RecordingOffset==.24&&
    Math.Abs(macCamera.SecondarySourceTime(.34)-.16)<1e-8&&
    !ProjectVideo.CameraBounds(soundDoc,macStart+.15,160,90).HasValue&&
    ProjectVideo.CameraBounds(soundDoc,macStart+.34,160,90).HasValue&&
    !ProjectVideo.CameraBounds(soundDoc,macStart+.8,160,90).HasValue,
    "separate Mac camera switches on at its offset, maps trim and rate, and stops at its source end");
   RequireMcp(soundAsset.SystemAudio.Single().Path==soundAsset.Source.SourcePath,
    "portable save and reopening retain the shared Mac video container");
   RequireMcp(soundAsset.Microphone!=null&&soundAsset.Microphone.Offset==.21&&soundAsset.Microphone.Trim==.06&&
    soundAsset.Microphone.Rate==1.1&&File.ReadAllBytes(soundAsset.Microphone.Path).SequenceEqual(File.ReadAllBytes(mic))&&
    ProjectAudio.HasMicrophoneTracks(soundDoc),"portable project keeps original microphone bytes and its source clock");
   double probeAt=macStart+.34;
   await Task.Run(()=>{
    string withSystem=Path.Combine(root,"mac-system.mp4"),noSystem=Path.Combine(root,"mac-system-muted.m4a");
    soundDoc.Style.IsMicrophoneMuted=true;
    StudioRenderer.Export(soundDoc,withSystem,90,30,(_,message)=>{},CancellationToken.None);
    soundDoc.Style.IsMicrophoneMuted=false;
    soundDoc.Style.IsSystemMuted=true;
    ProjectAudio.Render(soundDoc,noSystem,CancellationToken.None);
    var systemPcm=DecodeSystemAudio(withSystem);
    var micPcm=DecodeSystemAudio(noSystem);
    RequireMcp(SystemTone(systemPcm,probeAt,440)>.009&&SystemTone(systemPcm,probeAt,880)<.002&&
     SystemTone(micPcm,probeAt,440)<.002&&SystemTone(micPcm,probeAt,880)>.009,
     "Actual MP4 and preview mix keep system and microphone independently audible and mutable");
    RequireMcp(SystemTone(micPcm,macStart+.06,880)<.002&&SystemTone(micPcm,macStart+.76,880)<.002,
     "Mac microphone playback stays inside its aligned source window");
   });
  }

  internal async Task VerifyRecordingCardUndoSmoke(string folder){
   string screen=Path.Combine(folder,"card-screen.mp4"),first=Path.Combine(folder,"card-first-camera.mp4"),second=Path.Combine(folder,"card-second-camera.mp4");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=blue:s=160x90:r=30:d=1.6 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=96x72:r=30:d=1.0 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(first),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=green:s=96x72:r=30:d=1.0 -an -c:v libx264 -pix_fmt yuv420p "+Media.Q(second),CancellationToken.None);
   });
   await VerifyMultiRecordingImport(folder,screen,first,second,true);
   string mac=Path.Combine(folder,"authored.dogscproject");
   Directory.CreateDirectory(mac);
   File.Copy(screen,Path.Combine(mac,"screen.mp4"));
   string manifest=Path.Combine(mac,"project.json");
   string original=EditDocument.Serializer().Serialize(new {version=28,title="Authored Mac recording",
    media=new {screen=new {relativePath="screen.mp4"}},
    timeline=new {sourceSequence=new {kind="edited",segments=new[]{
     new {id="3523cd3d-d60d-4aac-a6d6-bb055c2aa828",sourceStart=.25,sourceDuration=.5,playbackRate=2d}}},
     subtitleCues=new[]{new {text="Stay in the original",timing=new {startTime=0d,duration=.2}}}}});
   File.WriteAllText(manifest,original);
   int history=undo.Count,captions=Doc.Subtitles.Count,cuts=Doc.Cuts.Count,recordings=Doc.Recordings.Count;
   string beforeMacImport=Doc.Serialize();
   await ImportRecordingSources(new[]{manifest});
   var macSource=Doc.Recordings.Last();
   RequireMcp(Doc.Recordings.Count==recordings+1&&macSource.Source.Start==0&&Math.Abs(macSource.Source.SourceDuration-1.6)<.04&&
    Doc.Subtitles.Count==captions&&Doc.Cuts.Count==cuts&&undo.Count==history+1&&File.ReadAllText(manifest)==original,
    "Mac library import preserves the full source and leaves authored timeline edits in the original");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeMacImport),"Mac source library import is one undo");
  }

  async Task VerifyMultiRecordingImport(string folder,string screen,string primaryVideo,string secondaryVideo,bool undoOnly=false){
   string root=Path.Combine(folder,"multi-recording-import");
   Directory.CreateDirectory(root);
   string source=Path.Combine(root,"incoming.dogscwin"),editing=Path.Combine(root,"editing.dogscwin");
   string sys=Path.Combine(root,"nested-tone.wav");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=740:sample_rate=48000:duration=0.7 "+
     "-c:a pcm_s16le "+Media.Q(sys),CancellationToken.None);
    var incoming=StudioMedia.Import(screen);
    incoming.Name="Main source";
    incoming.Cuts[0].End=.65;incoming.Style.AutoZoom=false;
    incoming.VideoClips.Add(TestRecordingCamera(primaryVideo,incoming.Duration));
    var sameFile=CreateRecordingCut(StudioMedia.Import(screen));
    sameFile.Crop=new CanvasCrop{X=.13,Y=.08,Width=.75,Height=.8};
    var nested=new RecordingAsset{Name="Independent take",Source=sameFile,Camera=TestRecordingCamera(secondaryVideo,sameFile.SourceDuration)};
    nested.Pointer.Add(new PointerSample{Time=.26,X=.68,Y=.48,Visible=true,Click=true});
    nested.Markers.Add(.3);
    nested.SystemAudio.Add(new AudioClip{Name="System",Path=sys,Kind="effect",FollowsRecording=true,
     Volume=.8,Duration=sameFile.SourceDuration,SourceDuration=ProjectAudio.ProbeAudio(sys)});
    incoming.Recordings.Add(nested);
    var legacy=CreateRecordingCut(StudioMedia.Import(primaryVideo));
    legacy.Start=.15;legacy.End=.4;
    incoming.Cuts.Add(legacy);
    incoming.Validate();incoming.Save(source);
    var main=StudioMedia.Import(screen);
    main.Cuts[0].End=.6;main.Style.AutoZoom=false;main.Style.Follow=false;
    main.Save(editing);
   });
   byte[] ownerBefore=File.ReadAllBytes(source);
   dirty=false;await Load(editing);
   string before=Doc.Serialize();
   await ImportRecordingSources(new[]{source,source});
   RequireMcp(Doc.Recordings.Count==3&&undo.Count==1&&Doc.Length==.6&&Doc.Cuts.Count==1,
    "one import brings over project primary, unused registered recording and legacy directly appended raw source without placing them");
   var mainSource=Doc.Recordings[0];var nestedSource=Doc.Recordings[1];var legacySource=Doc.Recordings[2];
   RequireMcp(mainSource.Id!=nestedSource.Id&&mainSource.Source.SourcePath==nestedSource.Source.SourcePath&&
    mainSource.Camera.Id!=nestedSource.Camera.Id&&mainSource.Camera.Path!=nestedSource.Camera.Path&&
    nestedSource.Name=="Independent take"&&Math.Abs(nestedSource.Source.Crop.X-.13)<1e-8&&
    nestedSource.Pointer.Count==1&&nestedSource.Markers.Single()==.3&&nestedSource.SystemAudio.Count==1,
    "identical screen bytes retain distinct source identity, camera and auxiliary metadata");
   RequireMcp(mainSource.Source.Start==0&&Math.Abs(mainSource.Source.SourceDuration-1.6)<.04&&
    legacySource.Source.Start==0&&legacySource.Source.SourceDuration>.59&&legacySource.Camera==null,
    "the input program's trimmed cuts aren't imported as source timing");
   var linkedSourcePath=EditDocument.ReadProject(source).Recordings.Single().Camera.Path;
   RequireMcp(nestedSource.Camera.Path!=linkedSourcePath&&
    File.ReadAllBytes(nestedSource.Camera.Path).SequenceEqual(File.ReadAllBytes(linkedSourcePath))&&
    File.ReadAllBytes(source).SequenceEqual(ownerBefore),"material is independently copied and original project bytes stay untouched");
   var added=Doc.Serialize();
   await ImportRecordingSources(new[]{source});
   RequireMcp(SameProjectJson(Doc.Serialize(),added)&&undo.Count==1,"repeated importer invocation neither duplicates sources nor adds an undo entry");
   History(false);RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo rolls back the entire multi-source import");
   History(true);string afterRedo=Doc.Serialize();
   RequireMcp(SameProjectJson(afterRedo,added),"redo restores the entire multi-source import");
   RequireMcp(SameProjectJson("{\u0022a\u0022:1,\u0022b\u0022:[2,3]}","{\u0022b\u0022:[2,3],\u0022a\u0022:1}")&&
    !SameProjectJson("{\u0022b\u0022:[2,3]}","{\u0022b\u0022:[3,2]}")&&
    !SameProjectJson("{\u0022a\u0022:1}","{\u0022a\u0022:2}"),
    "project equality ignores JSON key order but checks values and timeline array order");
   int oldSelection=selectedScreen;selectedScreen=-1;
   string beforeScreenInspector=Doc.Serialize();
   BuildScreenMotionInspector();
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeScreenInspector),"opening the screen motion inspector does not mutate the project or its redo state");
   selectedScreen=oldSelection;BuildInspector();
   string nestedId=nestedSource.Id, mainId=mainSource.Id;
   var dropData=RecordingDragData(mcpSession,nestedId);
   var zoom=Find<System.Windows.Controls.Slider>("TimelineScale");
   var oldZoom=zoom.Value;
   try{
    zoom.Value=zoom.Maximum;
    DrawTimeline();
    double width=timeline.Width;
    var half=new System.Windows.Point(width/2,50);
    var wrongLane=new System.Windows.Point(width/2,108);
    var foreign=RecordingDragData("different-project",nestedId);
    var missing=RecordingDragData(mcpSession,"missing-recording");
    int oldUndo=undo.Count;
    RequireMcp(!TryPlaceRecordingDrop(dropData,wrongLane)&&
     !TryPlaceRecordingDrop(dropData,new System.Windows.Point(-1,50))&&
     !TryPlaceRecordingDrop(foreign,half)&&!TryPlaceRecordingDrop(missing,half)&&
     !TryPlaceRecordingDrop(new System.Windows.DataObject(System.Windows.DataFormats.FileDrop,new[]{screen}),half)&&
     SameProjectJson(Doc.Serialize(),added)&&undo.Count==oldUndo,"only a live recording card on the main track can place media");
    RequireMcp(TryPlaceRecordingDrop(dropData,half)&&Doc.Cuts.Count==3&&
     Doc.Cuts[1].RecordingAssetId==nestedId&&Math.Abs(Doc.Cuts[0].Length-.3)<1e-8&&
     Math.Abs(position-.3)<1e-8&&undo.Count==oldUndo+1,"a zoomed main track drop inserts at content x and creates one undo entry");
    History(false);
    string restoredAfterDrop=Doc.Serialize();
    bool sameAfterDrop=SameProjectJson(restoredAfterDrop,added);
    if(!sameAfterDrop||restoredAfterDrop!=added||undoOnly){
     File.WriteAllText(Path.Combine(root,"card-undo-diagnostics.json"),EditDocument.Serializer().Serialize(new{
      contentsMatch=sameAfterDrop,serializedMatch=restoredAfterDrop==added,before=added,after=restoredAfterDrop}));
    }
    RequireMcp(sameAfterDrop,"one undo restores the program after a card drop");
    if(undoOnly)return;
    RequireMcp(TryPlaceRecordingDrop(dropData,new System.Windows.Point(width*.98,50)),
     "drop too close to the last cut boundary snaps to the end instead of failing");
   }finally{zoom.Value=oldZoom;DrawTimeline();}
   PlaceRecordingSource(mainId,Doc.Length);
   RequireMcp(Doc.Cuts[1].RecordingAssetId==nestedId&&Doc.Cuts[2].RecordingAssetId==mainId&&
    Math.Abs(Doc.TimelineMarkers().Single()-.9)<1e-7,"same-media recordings can be placed independently and only the owning marker appears");
   RequireMcp(Save(),"multi-source project saves");
   await Load(editing);
   var doc=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(doc.Recordings.Count==3&&doc.Recordings[0].Id==mainId&&doc.Recordings[1].Id==nestedId&&
    doc.Recordings[0].Source.SourcePath==doc.Recordings[1].Source.SourcePath,"saved sources share screen storage but retain independent identities");
   double nestedAt=.95,primaryAt=2.5;
   await Task.Run(()=>{
    string output=Path.Combine(root,"multi-recording.mp4");
    AssertImportedCameraFrames(doc,output,screen,new[]{.3,nestedAt,primaryAt},"brg");
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,nestedAt,740)>.009&&SystemTone(pcm,primaryAt,740)<.002,
     "only the selected nested recording emits its own system audio in the actual export");
   });
  }

  async Task VerifyRecordingFavorites(Process client,string folder,string screen){
   string root=Path.Combine(folder,"recording-favorites");
   Directory.CreateDirectory(root);
   string source=Path.Combine(root,"original.mp4"),moved=Path.Combine(root,"moved-original.mp4");
   string originalProject=Path.Combine(root,"original.dogscwin"),movedProject=Path.Combine(root,"moved-original.dogscwin");
   string other=Path.Combine(root,"dest.dogscwin");
   File.Copy(screen,source);
   var original=await Task.Run(()=>StudioMedia.Import(source));
   var destination=await Task.Run(()=>StudioMedia.Import(screen));
   string name="Favorite source";
   original.Name=name;
   original.Save(originalProject);destination.Save(other);
   string identity="project:"+original.AssetWorkspaceId+":primary";
   string beforeTestLibrary=recordingFavoritesTestFolder;
   recordingFavoritesTestFolder=Path.Combine(root,"private-test-library");
   try{
    dirty=false;await Load(originalProject);
    string originalState=Doc.Serialize();
    OpenRecordingLibrary();
    await SetRecordingFavoriteForLibrary(identity,name,source,true);
    RequireMcp(SameProjectJson(Doc.Serialize(),originalState)&&undo.Count==0&&!dirty,"favorite action does not edit the open project");
    var favorite=ReadRecordingFavorites(RecordingFavoritesFolder).Single();
    RequireMcp(favorite.Identity==identity&&favorite.Name==name,"favorite persists in its own reusable catalog");
    var favoriteList=await McpExchange(client,"tools/call",new {name="media_list",arguments=new {scope="library",kind="video"}});
    var imageList=await McpExchange(client,"tools/call",new {name="media_list",arguments=new {scope="library",kind="image"}});
    var favoriteMcpId="library/recording/"+RecordingFavoriteKey(identity);
    RequireMcp(Equals(favoriteList["isError"],false)&&Equals(imageList["isError"],false)&&
     McpPipe.Json().Serialize(favoriteList).Contains(favoriteMcpId)&&
     !McpPipe.Json().Serialize(imageList).Contains(favoriteMcpId),"MCP lists the favorite under library videos, not images");
    string owned=RecordingFavoritePath(RecordingFavoritesFolder,favorite);
    RequireMcp(owned!=source&&File.ReadAllBytes(owned).SequenceEqual(File.ReadAllBytes(source)),
     "favorite keeps an independent screen copy");
    await Load(other);
    for(int attempt=0;;attempt++){
     try{File.Move(source,moved);break;}
     catch(IOException ex){
      int error=ex.HResult&0xffff;
      if(attempt>=20||(error!=32&&error!=33))throw;
     }
     await Task.Delay(100);
    }
    File.Move(originalProject,movedProject);
    string beforeImport=Doc.Serialize();
    await ImportFavoriteRecording(ReadRecordingFavorites(RecordingFavoritesFolder).Single());
    var imported=Doc.Recordings.Single();
    RequireMcp(imported.Name==name&&imported.ImportIdentity=="favorite:"+identity&&imported.Source.SourcePath!=owned&&
     File.ReadAllBytes(imported.Source.SourcePath).SequenceEqual(File.ReadAllBytes(moved))&&
     Doc.Cuts.Count==1&&undo.Count==1,"favorite imports after the original project and source paths move, without cutting the timeline");
    string added=Doc.Serialize();
    await ImportFavoriteRecording(favorite);
    RequireMcp(SameProjectJson(Doc.Serialize(),added)&&undo.Count==1,"repeated favorite import does not duplicate the asset or history");
    History(false);RequireMcp(SameProjectJson(Doc.Serialize(),beforeImport),"one undo removes the favorite import");
    History(true);
    PlaceRecordingSource(imported.Id,Doc.Length);
    RequireMcp(Save(),"favorite footage saves to the destination project");
    await SetRecordingFavoriteForLibrary(identity,name,owned,false);
    var clearedList=await McpExchange(client,"tools/call",new {name="media_list",arguments=new {scope="all"}});
    RequireMcp(Equals(clearedList["isError"],false)&&!McpPipe.Json().Serialize(clearedList).Contains(favoriteMcpId),
     "unfavorited media no longer appears in the MCP library");
    RequireMcp(ReadRecordingFavorites(RecordingFavoritesFolder).Length==0&&File.Exists(moved)&&File.Exists(movedProject),
     "unfavorite removes the catalog entry without touching original footage or project");
    await Load(other);
    var reloaded=Doc.Recordings.Single();
    RequireMcp(reloaded.Name==name&&Doc.Cuts[1].RecordingAssetId==reloaded.Id&&
     File.ReadAllBytes(reloaded.Source.SourcePath).SequenceEqual(File.ReadAllBytes(moved)),
     "the destination project reopens without the favorite entry and references its own footage");
   }finally{recordingFavoritesTestFolder=beforeTestLibrary;}
  }

  async Task VerifyPortableProjectBin(Process client,string folder,string screen,string image){
   string root=Path.Combine(folder,"portable-project-bin");
   string first=Path.Combine(root,"first"),second=Path.Combine(root,"save-as"),moved=Path.Combine(root,"moved");
   Directory.CreateDirectory(first);Directory.CreateDirectory(second);
   string original=Path.Combine(first,"bin.dogscwin"),saveAs=Path.Combine(second,"bin-copy.dogscwin");
   string audioFile=Path.Combine(root,"tone.wav"),html=Path.Combine(root,"sample.html"),localImage=Path.Combine(root,"paper.png");
   File.Copy(image,localImage);
   File.WriteAllText(html,"<!doctype html><title>Synthetic asset</title>");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=861:sample_rate=48000:duration=0.9 -c:a pcm_s16le "+Media.Q(audioFile),CancellationToken.None);
    var sample=StudioMedia.Import(screen);
    sample.Style.AutoZoom=false;sample.Style.Follow=false;sample.Style.IsMicrophoneMuted=true;
    sample.Save(original);
   });
   dirty=false;await Load(original);
   await McpTestCall(client,"media_import",new {paths=new[]{localImage,audioFile,screen,html}});
   string cache=ProjectMediaDirectory(Doc);
   var inputs=new Dictionary<string,string>{{"image",localImage},{"audio",audioFile},{"video",screen},{"animation",html}};
   var assetPaths=Doc.Assets.ToDictionary(a=>a.Kind,a=>ProjectAssetPath(a,cache));
   RequireMcp(assetPaths.Count==4&&Doc.Assets.All(a=>a.PortablePath==null),"legacy staging media is usable before first save");
   Doc.Style.Background="image";Doc.Style.ImagePath=assetPaths["image"];
   var audio=new AudioClip{Name="Portable tone",Path=assetPaths["audio"],Start=0,Duration=.8,SourceDuration=ProjectAudio.ProbeAudio(assetPaths["audio"]),Volume=.9};
   Doc.AudioClips.Add(audio);
   RequireMcp(Save(),"first save copies all four media kinds");
   var savedManifest=EditDocument.Deserialize(File.ReadAllText(original));
   RequireMcp(savedManifest.Assets.All(a=>a.PortablePath.StartsWith("assets/media/",StringComparison.Ordinal))&&
    savedManifest.Style.ImagePath==savedManifest.Assets.Single(a=>a.Kind=="image").PortablePath&&
    savedManifest.AudioClips.Single().Path==savedManifest.Assets.Single(a=>a.Kind=="audio").PortablePath,
    "manifest and placed media use portable relative references");
   // Keep the temporary move within the project cache; its EFS policy can differ from the test output.
   foreach(var pair in assetPaths)File.Move(pair.Value,pair.Value+".former-cache");
   RequireMcp(assetPaths.Values.All(path=>!File.Exists(path)),"all legacy cache paths are absent");
   await Load(original);
   RequireMcp(Doc.Assets.All(a=>File.Exists(ProjectAssetPath(a,cache)))&&
    Doc.Style.ImagePath==ProjectAssetPath(Doc.Assets.Single(a=>a.Kind=="image"),cache)&&
    Doc.AudioClips.Single().Path==ProjectAssetPath(Doc.Assets.Single(a=>a.Kind=="audio"),cache),
    "reopening uses alongside-project bytes even when the old cache is unavailable");
   var cleanState=Doc.Serialize();
   FilePath=saveAs;
   RequireMcp(Save()&&SameProjectJson(Doc.Serialize(),cleanState),"Save As does not change the editable document or original paths");
   Directory.Move(second,moved);
   string reopenedPath=Path.Combine(moved,"bin-copy.dogscwin");
   await Load(reopenedPath);
   string prefix=Path.GetFullPath(moved)+Path.DirectorySeparatorChar;
   RequireMcp(Doc.Assets.All(a=>a.PortablePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&
    File.ReadAllBytes(a.PortablePath).SequenceEqual(File.ReadAllBytes(inputs[a.Kind]))),
    "after moving the Save As folder all four portable byte copies are intact");
   var result=await McpExchange(client,"tools/call",new {name="media_list",arguments=new {scope="project"}});
   RequireMcp(Equals(result["isError"],false)&&Doc.Assets.All(a=>McpPipe.Json().Serialize(result).Contains(a.Id)),
    "MCP lists media assets with original IDs after relocation");
   var invalid=EditDocument.Deserialize(File.ReadAllText(reopenedPath));
   invalid.Assets[0].PortablePath="assets/media/../../outside.png";
   bool rejected=false;
   try{EditDocument.ReadProject(reopenedPath,invalid.Serialize());}catch(ArgumentException){rejected=true;}
   RequireMcp(rejected,"portable project media references cannot escape the project-relative assets folder");
   var snapshot=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(root,"migrated-media.mp4");
    StudioRenderer.Export(snapshot,output,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(SystemTone(DecodeSystemAudio(output),.15,861)>.01,"relocated project sound is audible in the exported MP4");
   });
  }

  internal async Task VerifyProjectMediaRelink(string folder){
   Func<string,Task> moveSource=async path=>{
    for(int attempt=0;;attempt++){
     try{File.Move(path,path+".moved");return;}
     catch(IOException){if(attempt>=20)throw;}
     await Task.Delay(100);
    }
   };
   string project=Path.Combine(folder,"relink.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    original=Path.Combine(folder,"original.mp4"),replacement=Path.Combine(folder,"replacement.mp4"),
    tone=Path.Combine(folder,"original.wav"),newTone=Path.Combine(folder,"replacement.wav"),shortVideo=Path.Combine(folder,"short.mp4");
   await Task.Run(()=>{
    foreach(var file in new[]{screen,original,replacement,shortVideo}){
     string color=file==replacement?"lime":file==original?"red":"black";
     string length=file==shortVideo?"0.2":"2";
     StudioMedia.Run("-v error -n -f lavfi -i color=c="+color+":s=160x90:r=30:d="+length+
      " -f lavfi -i sine=frequency=530:sample_rate=48000:duration="+length+
      " -c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(file),CancellationToken.None);
    }
    foreach(var file in new[]{tone,newTone})
     StudioMedia.Run("-v error -n -f lavfi -i sine=frequency="+(file==tone?"440":"870")+
      ":sample_rate=48000:duration=2 -c:a pcm_s16le "+Media.Q(file),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.AutoZoom=false;
    doc.Save(project);
   });
   await Load(project);
   OpenProjectMediaLibrary();
   Doc.Assets.Add(new ProjectMedia{Id="video-test",Name="Relink video test",Kind="video",PortablePath=original,FileName="original.mp4"});
   Doc.Assets.Add(new ProjectMedia{Id="audio-test",Name="Relink audio test",Kind="audio",PortablePath=tone,FileName="original.wav"});
   await PlaceProjectMediaAt("video-test",0);
   await PlaceProjectMediaAt("video-test",.2,true);
   var main=Doc.Cuts.Single(c=>c.SourcePath==original);
   main.Start=.25;main.End=1.25;main.Speed=1.25;main.Crop=new CanvasCrop{X=.1,Width=.8};
   main.InsertedVideoSound=new AudioClip{Path=tone,SourceDuration=2,FadeIn=.12,FadeOut=.14};
   main.AudioOverride=new SegmentAudioMix{SystemVolume=.7};
   var layer=Doc.VideoClips.Single();
   layer.SourceStart=.3;layer.Duration=.5;layer.PlaybackRate=1.2;layer.Volume=.32;
   layer.ReattachedAudio=new List<LinkedVideoAudioPart>{new LinkedVideoAudioPart{
    MediaPath=tone,MediaDuration=2,MediaStart=.31,SourceStart=.3,SourceEnd=.9,Volume=.4,FadeIn=.1,FadeOut=.13}};
   Doc.AudioClips.Add(new AudioClip{Path=tone,Start=.1,Duration=.65,SourceStart=.2,SourceDuration=2,Volume=.64,FadeIn=.09,FadeOut=.11});
   string videoId=main.Id,layerId=layer.Id,audioId=Doc.AudioClips.Single().Id;
   BuildInspector();
   await moveSource(tone);
   BuildInspector();
   var rows=ManualProjectMediaRows();
   RequireMcp(rows.Children.OfType<System.Windows.Controls.Button>().Count(b=>b.IsEnabled&&Convert.ToString(b.Tag).StartsWith("relink:"))==2&&
    !rows.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"preview:audio-test")).IsEnabled,
    "the WPF project library exposes relink while the missing audio preview is disabled");
   var videoItem=MediaView(Doc.Assets.Single(a=>a.Id=="video-test"),ProjectMediaDirectory(Doc),"project");
   var audioItem=MediaView(Doc.Assets.Single(a=>a.Id=="audio-test"),ProjectMediaDirectory(Doc),"project");
   string before=Doc.Serialize(),revision=ParityRevision;
   int depth=undo.Count;
   await RelinkProjectMedia(audioItem,newTone);
   RequireMcp(undo.Count==depth+1&&Doc.Cuts.Single(c=>c.Id==videoId).InsertedVideoSound.Path==newTone&&
    Doc.VideoClips.Single().ReattachedAudio.Single().MediaPath==newTone,"one audio relink updates every matching soundtrack");
   Find<System.Windows.Controls.Button>("Undo").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"toolbar undo restores the missing references in one step");
   await RelinkProjectMedia(audioItem,newTone);
   await moveSource(original);
   BuildInspector();
   RequireMcp(!ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"preview:video-test")).IsEnabled,
    "the WPF library recognizes the missing video");
   before=Doc.Serialize();revision=ParityRevision;
   bool refused=false;
   try{await RelinkProjectMedia(videoItem,shortVideo);}catch(ArgumentException){refused=true;}
   RequireMcp(refused&&ParityRevision==revision&&undo.Count==depth+1&&SameProjectJson(Doc.Serialize(),before),"short source does not change project or undo");
   await RelinkProjectMedia(videoItem,replacement);
   RequireMcp(undo.Count==depth+2&&Doc.Cuts.Single(c=>c.Id==videoId).SourcePath==replacement&&
    Doc.VideoClips.Single().Path==replacement&&Doc.Assets.Single(a=>a.Id=="video-test").PortablePath==replacement,
    "one video relink updates the main cut and overlay while keeping media ID");
   Find<System.Windows.Controls.Button>("Undo").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(undo.Count==depth+1&&Doc.Cuts.Single(c=>c.Id==videoId).SourcePath==original,"one video undo leaves the previous audio relink in place");
   await RelinkProjectMedia(videoItem,replacement);
   RequireMcp(Save(),"manual save succeeds after relink");
   await Load(project);
   main=Doc.Cuts.Single(c=>c.Id==videoId);layer=Doc.VideoClips.Single(c=>c.Id==layerId);
   var audio=Doc.AudioClips.Single(c=>c.Id==audioId);
   RequireMcp(main.Start==.25&&main.End==1.25&&main.Speed==1.25&&main.Crop.X==.1&&
    main.AudioOverride.SystemVolume==.7&&main.InsertedVideoSound.FadeIn==.12&&main.InsertedVideoSound.FadeOut==.14&&
    layer.SourceStart==.3&&layer.Duration==.5&&layer.PlaybackRate==1.2&&layer.Volume==.32&&layer.ReattachedAudio.Single().FadeOut==.13&&
    audio.SourceStart==.2&&audio.Start==.1&&audio.Duration==.65&&audio.Volume==.64&&audio.FadeIn==.09&&audio.FadeOut==.11,
    "clip timing, speed, crop, gain and fades survive saving and opening");
   string videoPath=Doc.Assets.Single(a=>a.Id=="video-test").PortablePath;
   string audioPath=Doc.Assets.Single(a=>a.Id=="audio-test").PortablePath;
   RequireMcp(main.SourcePath==videoPath&&main.OverlayVideoOrigin.Path==videoPath&&layer.Path==videoPath&&
    audio.Path==audioPath&&main.InsertedVideoSound.Path==audioPath&&layer.ReattachedAudio.Single().MediaPath==audioPath,
    "references reopen against the same project-owned copies");
   var saved=Doc;
   var manualAudio=new ExportWindow(this,saved,null);
   await Task.Run(()=>{
    string output=Path.Combine(folder,"relinked.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.18,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.G>pixel.R+70&&pixel.G>pixel.B+70,"the exported frame uses the green replacement");
    }
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,.36,870)>.015&&SystemTone(pcm,.36,440)<.003,"export plays replacement audio rather than the original tone");
   });
   byte[] savedBytes=File.ReadAllBytes(project);
   await moveSource(videoPath);await moveSource(audioPath);
   await Load(project);
   RequireMcp(tab==ProjectMediaLibraryTab&&undo.Count==0&&Doc.MissingRelinkableMedia().Count==2&&
    Doc.Cuts.Any(c=>c.Id==videoId)&&Doc.AudioClips.Any(c=>c.Id==audioId),"opening with two lost media references enters the repair library and preserves clips");
   var malformed=EditDocument.Deserialize(Doc.Serialize());
   malformed.Source=Path.Combine(folder,"missing-primary.mp4");
   bool strict=false;
   try{malformed.Validate(malformed.MissingRelinkableMedia());}catch(Exception){strict=true;}
   RequireMcp(strict,"repair does not permit a missing recording source");
   malformed=EditDocument.Deserialize(Doc.Serialize());
   malformed.Cuts.Single(c=>c.Id==videoId).Crop.X=2;
   strict=false;
   try{malformed.Validate(malformed.MissingRelinkableMedia());}catch(Exception){strict=true;}
   RequireMcp(strict,"repair retains timeline geometry validation");
   string blockedMp4=Path.Combine(folder,"blocked.mp4"),blockedAudio=Path.Combine(folder,"blocked.m4a");
   bool blockedVideo=false,blockedSound=false,blockedManualSound=false;
   try{StudioRenderer.Export(Doc,blockedMp4,90,30,(_,message)=>{},CancellationToken.None);}catch(InvalidDataException){blockedVideo=true;}
   try{await ExportParityAudio(new Dictionary<string,object>{{"path",blockedAudio}});}catch(InvalidDataException){blockedSound=true;}
   try{manualAudio.ExportAudioFile(blockedAudio,CancellationToken.None);}catch(InvalidDataException){blockedManualSound=true;}
   finally{manualAudio.Close();}
   RequireMcp(blockedVideo&&blockedSound&&blockedManualSound&&!File.Exists(blockedMp4)&&!File.Exists(blockedAudio),
    "MP4, MCP audio and a previously opened manual audio exporter all reject missing media");
   await RelinkProjectMedia(MediaView(Doc.Assets.Single(a=>a.Id=="video-test"),ProjectMediaDirectory(Doc),"project"),replacement);
   RequireMcp(Doc.MissingRelinkableMedia().SetEquals(new[]{audioPath})&&undo.Count==1&&File.ReadAllBytes(project).SequenceEqual(savedBytes),
    "one relink can commit while another required file is still missing without changing the saved project");
   await RelinkProjectMedia(MediaView(Doc.Assets.Single(a=>a.Id=="audio-test"),ProjectMediaDirectory(Doc),"project"),newTone);
   RequireMcp(Doc.MissingRelinkableMedia().Count==0&&undo.Count==2&&Save(),"both repaired files can be saved");
   await Load(project);
   Doc.Validate();
   RequireMcp(Doc.MissingRelinkableMedia().Count==0&&Doc.Cuts.Single(c=>c.Id==videoId).Crop.X==.1&&
    Doc.AudioClips.Single(c=>c.Id==audioId).FadeOut==.11,"the repaired project reopens with original timing and settings");
   var recovered=Doc;
   await Task.Run(()=>{
    string output=Path.Combine(folder,"recovered.mp4"),expected=Path.Combine(folder,"relinked.mp4");
    StudioRenderer.Export(recovered,output,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(StudioMedia.Frame(output,.18,160).SequenceEqual(StudioMedia.Frame(expected,.18,160))&&
     DecodeSystemAudio(output).SequenceEqual(File.ReadAllBytes(expected+".pcm")),"recovered MP4 preserves decoded picture and audio");
   });
  }

  internal async Task VerifyProjectMediaDeleteKey(string folder){
   string project=Path.Combine(folder,"media-delete-key.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    image=Path.Combine(folder,"red.png");
   using(var bitmap=new System.Drawing.Bitmap(40,40))
   using(var gfx=System.Drawing.Graphics.FromImage(bitmap)){
    gfx.Clear(System.Drawing.Color.Red);bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
   }
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    var segment=doc.Cuts.Single();doc.Cuts=new List<Cut>{segment.CopyRange(0,1),segment.CopyRange(1,2)};
    doc.Assets.Add(new ProjectMedia{Id="bin-one",Name="First card",Kind="image",FileName="red.png",PortablePath=image});
    doc.Assets.Add(new ProjectMedia{Id="bin-two",Name="Second card",Kind="image",FileName="red.png",PortablePath=image});
    var placed=OverlayClip.Image(image,0,.9);placed.Animation="none";doc.Overlays.Add(placed);
    doc.Save(project);
   });
   await Load(project);
   OpenProjectMediaLibrary();
   var rows=ManualProjectMediaRows();
   Func<System.Windows.UIElement,bool> delete=target=>{
    var press=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(target),0,System.Windows.Input.Key.Delete){
      RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
    target.RaiseEvent(press);
    return press.Handled;
   };
   var first=rows.Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,"bin-one"));
   await VerifyProjectMediaMarquee(rows);
   rows=ManualProjectMediaRows();
   var search=UI.Descendants<System.Windows.Controls.TextBox>(inspector).Single(t=>t.Name=="ProjectMediaSearch");
   string beforeSearch=Doc.Serialize();int undoBeforeSearch=undo.Count;
   search.Text="  SECOND  ";
   RequireMcp(rows.Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>t.Tag is string).Tag.Equals("bin-two")&&
    projectMediaSelection.Count==0,"live search ignores case and outer whitespace and clears the prior selection");
   var mediaFilter=inspector.Children.OfType<System.Windows.Controls.ComboBox>().Single(c=>c.Name=="ProjectMediaFilter");
   mediaFilter.SelectedIndex=Array.IndexOf(MediaLibraryKinds,"audio");
   RequireMcp(rows.Children.OfType<System.Windows.Controls.TextBlock>().All(t=>t.Tag==null),"search also respects the type filter");
   mediaFilter.SelectedIndex=0;
   var clearSearch=((System.Windows.Controls.DockPanel)search.Parent).Children.OfType<System.Windows.Controls.Button>().Single();
   clearSearch.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(search.Text.Length==0&&rows.Children.OfType<System.Windows.Controls.TextBlock>().Count(t=>t.Tag is string)==2&&
    SameProjectJson(Doc.Serialize(),beforeSearch)&&undo.Count==undoBeforeSearch,"clear search restores both cards without changing the project");
   first=rows.Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,"bin-one"));
   first.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
    System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
   SelectProjectMediaCard(rows,"bin-two",System.Windows.Input.ModifierKeys.Control);
   RequireMcp(projectMediaSelection.Count==2&&first.Focusable&&ProjectMediaHasKeyboardOwner(first),"media card can hold keyboard focus with a group selected");
   int depth=undo.Count;
   string before=Doc.Serialize(),screenId=Doc.Cuts[0].Id,overlayId=Doc.Overlays.Single().Id;
   byte[] original=File.ReadAllBytes(image);
   string owned=ProjectAssetPath(Doc.Assets[0],ProjectMediaDirectory(Doc));
   search.Focus();
   selectedCut=1;
   RequireMcp(!delete(search)&&SameProjectJson(Doc.Serialize(),before)&&undo.Count==depth,
    "Delete routed from text input is left to the text box, not the media bin or timeline");
   first.Focus();
   RequireMcp(delete(first)&&Doc.Assets.Count==0&&Doc.Cuts.Count==2&&Doc.Overlays.Single().Id==overlayId&&undo.Count==depth+1,
    "focused card Delete removes both selected entries in one undo, not the deliberately selected timeline cut");
   selectedCut=1;
   RequireMcp(delete(inspector)&&Doc.Cuts.Count==2&&undo.Count==depth+1,
    "Delete with empty selection is consumed by the in-focus media bin rather than falling through");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&undo.Count==depth,"one undo restores both cards and exact timeline");
   SelectProjectMediaCard(ManualProjectMediaRows(),"bin-one",System.Windows.Input.ModifierKeys.None);
   inspector.Focus();
   timeline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
    System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
   RequireMcp(ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(Window),timeline),
    "a real routed timeline mouse-down transfers logical focus out of the media inspector");
   selectedCut=1;
   RequireMcp(delete(timeline)&&Doc.Cuts.Count==1&&Doc.Cuts.Single().Id==screenId&&Doc.Assets.Count==2,
    "Delete routed from timeline continues using only timeline selection even while the bin is visible");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"timeline undo remains separate");
   var finalCard=ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,"bin-one"));
   SelectProjectMediaCard(ManualProjectMediaRows(),"bin-one",System.Windows.Input.ModifierKeys.None);
   delete(finalCard);
   RequireMcp(File.ReadAllBytes(image).SequenceEqual(original)&&File.ReadAllBytes(owned).SequenceEqual(original)&&Save(),
    "keyboard removal leaves both image files intact and can be manually saved");
   await Load(project);
   RequireMcp(Doc.Assets.Single().Id=="bin-two"&&Doc.Cuts.Count==2&&Doc.Overlays.Single().Id==overlayId,
    "manual reopen persists only the intended asset-card removal");
   var saved=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,"marquee-delete.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var frame=new MemoryStream(StudioMedia.Frame(output,.4,160)))
    using(var bitmap=new System.Drawing.Bitmap(frame)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.R>150&&pixel.G<60,"export still renders the red placed image after its library card was removed");
    }
   });
   mediaFavoritesTestFolder=Path.Combine(folder,"favorites");
   try{
    OpenProjectMediaLibrary();
    var card=ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(c=>Equals(c.Tag,"bin-two"));
    var star=card.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(m=>Equals(m.Tag,"favorite-toggle"));
    string unchanged=Doc.Serialize();
    star.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    for(int i=0;i<100&&!star.IsEnabled;i++)await Task.Delay(30);
    var favorite=ReadMediaFavorites().Single();
    RequireMcp(File.ReadAllBytes(favorite.path).SequenceEqual(original)&&SameProjectJson(unchanged,Doc.Serialize()),
     "favorite creates an independent byte-exact copy without editing the open project");
    RequireMcp(McpPipe.Json().Serialize(ListProjectMedia(new Dictionary<string,object>{{"scope","library"}})).Contains(favorite.id),
     "MCP library lists the same favorite");
    string next=Path.Combine(folder,"second.dogscwin");
    await Task.Run(()=>StudioMedia.Import(screen).Save(next));
    await Load(next);OpenProjectMediaLibrary();
    inspector.Children.OfType<System.Windows.Controls.ComboBox>().Single(c=>c.Name=="ProjectMediaScope").SelectedIndex=1;
    Action<string> clickFavorite=prefix=>ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>()
     .Single(b=>Equals(b.Tag,prefix+favorite.id)).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    clickFavorite("favorite-preview:");
    for(int i=0;i<100&&projectMediaPreview==null;i++)await Task.Delay(30);
    RequireMcp(projectMediaPreviewId==favorite.id&&Doc.Assets.Count==0&&undo.Count==0,
     "favorite preview opens in the source monitor without importing into the new project");
    Seek(.25);
    var favoriteSource=ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(b=>Equals(b.Tag,favorite.id));
    RouteMediaCardPointer(favoriteSource,true,2);
    RouteMediaCardPointer(favoriteSource,false,2);
    for(int i=0;i<150&&(importingProjectMedia||placingProjectMedia||Doc.Overlays.Count==0);i++)await Task.Delay(30);
    RequireMcp(Doc.Assets.Single().Name==favorite.name&&Math.Abs(Doc.Overlays.Single().Start-.25)<1e-7,
     "double-clicking the favorite card places at the playhead");
    Seek(.4);
    RouteStickerDrop(favorite.id,1.25);
    for(int i=0;i<150&&(importingProjectMedia||placingProjectMedia||Doc.Overlays.Count<2);i++)await Task.Delay(30);
    RequireMcp(Doc.Assets.Count==1&&Doc.Overlays.Count==2&&Doc.Overlays.Any(o=>Math.Abs(o.Start-1.25)<1e-7)&&Save(),
     "a favorite drop lands at the drop position rather than the playhead and reuses the project copy");
    await Load(next);
    string imported=ProjectAssetPath(Doc.Assets.Single(),ProjectMediaDirectory(Doc));
    RequireMcp(File.ReadAllBytes(imported).SequenceEqual(original)&&Doc.Overlays.Count==2,
     "reopen finds the independent project copy");
    await Load(project);OpenProjectMediaLibrary();
    card=ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(c=>Equals(c.Tag,"bin-two"));
    star=card.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(m=>Equals(m.Tag,"favorite-toggle"));
    star.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    for(int i=0;i<100&&!star.IsEnabled;i++)await Task.Delay(30);
    RequireMcp(!ReadMediaFavorites().Any()&&File.ReadAllBytes(image).SequenceEqual(original)&&
     File.ReadAllBytes(imported).SequenceEqual(original),"unfavorite removes the library entry and preserves both independent sources");
    string beforeRestore=Doc.Serialize();
    int restoreDepth=undo.Count;
    var restore=inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"restore-favorite"));
    RequireMcp(restore.Visibility==System.Windows.Visibility.Visible,"unfavorite exposes the local undo action");
    restore.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    var restored=ReadMediaFavorites().Single();
    RequireMcp(restored.id==favorite.id&&restored.path==favorite.path&&File.ReadAllBytes(restored.path).SequenceEqual(original)&&
     SameProjectJson(beforeRestore,Doc.Serialize())&&undo.Count==restoreDepth,
     "one routed undo restores the same favorite without changing the project or its history");
    restore=inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"restore-favorite"));
    RequireMcp(restore.Visibility==System.Windows.Visibility.Collapsed,"the last-removal action is consumed");
    string secondImage=Path.Combine(folder,"second-red.png");
    File.Copy(image,secondImage);
    ToggleMediaFavorite(new MediaRow{name="Second favorite",kind="image",path=secondImage},MediaFavoriteDirectory(secondImage));
    inspector.Children.OfType<System.Windows.Controls.ComboBox>().Single(c=>c.Name=="ProjectMediaScope").SelectedIndex=1;
    var group=ReadMediaFavorites().ToDictionary(item=>item.id);
    var favoriteRows=ManualProjectMediaRows();
    var favoriteCard=favoriteRows.Children.OfType<System.Windows.Controls.TextBlock>().Single(b=>Equals(b.Tag,favorite.id));
    RouteMediaCardPointer(favoriteCard,true,1);
    SelectProjectMediaCard(favoriteRows,group.Keys.Single(id=>id!=favorite.id),System.Windows.Input.ModifierKeys.Control);
    favoriteCard.ContextMenu.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
    RequireMcp(projectMediaSelection.SetEquals(group.Keys),"right-clicking a selected favorite keeps the group");
    selectedCut=1;
    RequireMcp(delete(favoriteCard)&&!ReadMediaFavorites().Any()&&SameProjectJson(beforeRestore,Doc.Serialize())&&undo.Count==restoreDepth,
     "Delete in favorites removes the entire selection without touching the selected timeline clip");
    restore=inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"restore-favorite"));
    restore.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    var restoredGroup=ReadMediaFavorites().ToDictionary(item=>item.id);
    RequireMcp(group.Count==2&&group.Keys.All(id=>restoredGroup.ContainsKey(id)&&restoredGroup[id].path==group[id].path&&
     File.ReadAllBytes(restoredGroup[id].path).SequenceEqual(original))&&undo.Count==restoreDepth,
     "one favorite undo restores the complete group with the original IDs, paths, bytes and project history");
    await Load(next);
    var favoriteProject=EditDocument.Deserialize(Doc.Serialize());
    await Task.Run(()=>{
     string output=Path.Combine(folder,"favorite-placed.mp4");
     StudioRenderer.Export(favoriteProject,output,90,30,(_,message)=>{},CancellationToken.None);
     using(var frame=new MemoryStream(StudioMedia.Frame(output,.5,160)))
     using(var bitmap=new System.Drawing.Bitmap(frame)){
      var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
      RequireMcp(pixel.R>150&&pixel.G<60,"favorite placement survives export after removal from the global collection");
     }
    });
   }finally{
    if(favoriteRemovalTimer!=null)favoriteRemovalTimer.Stop();
    lastFavoriteRemoval=null;mediaFavoritesTestFolder=null;
   }
  }

  async Task VerifyProjectMediaMarquee(System.Windows.Controls.StackPanel rows){
   var surface=(System.Windows.Controls.Grid)rows.Parent;
   Window.UpdateLayout();
   RequireMcp(surface.ActualHeight>=rows.ActualHeight&&surface.Background!=null,"the real media surface exposes blank space");
   // Keep WPF layout, routing and capture while supplying deterministic pointer coordinates.
   var probe=new System.Windows.Controls.Grid{Background=System.Windows.Media.Brushes.Transparent,MinHeight=surface.MinHeight};
   int index=inspector.Children.IndexOf(surface);
   surface.Children.Remove(rows);
   inspector.Children.Remove(surface);
   probe.Children.Add(rows);
   inspector.Children.Insert(index,probe);
   var point=new System.Windows.Point();
   var modifiers=System.Windows.Input.ModifierKeys.None;
   AttachProjectMediaMarquee(probe,rows,e=>point,()=>modifiers);
   Window.UpdateLayout();
   var cards=rows.Children.OfType<System.Windows.Controls.TextBlock>().Where(t=>t.Focusable).ToArray();
   var first=cards[0];var second=cards[1];
   var firstAt=first.TranslatePoint(new System.Windows.Point(),probe);
   var secondAt=second.TranslatePoint(new System.Windows.Point(),probe);
   Action<System.Windows.UIElement,System.Windows.RoutedEvent> button=(target,routed)=>{
    target.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
   };
   Action<System.Windows.Point,System.Windows.Point> drag=(from,to)=>{
    point=from;
    button(probe,System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
    RequireMcp(probe.IsMouseCaptured,"blank start captures the pointer");
    point=to;
    probe.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
     RoutedEvent=System.Windows.Input.Mouse.PreviewMouseMoveEvent});
    button(probe,System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
    RequireMcp(!probe.IsMouseCaptured,"marquee releases the pointer");
   };
   int depth=undo.Count;string before=Doc.Serialize();
   try{
    SelectProjectMediaCard(rows,(string)second.Tag,modifiers);
    drag(new System.Windows.Point(1,firstAt.Y-2),new System.Windows.Point(firstAt.X+26,firstAt.Y+8));
    RequireMcp(projectMediaSelection.SetEquals(new[]{(string)first.Tag}),"unmodified marquee replaces selection");
    modifiers=System.Windows.Input.ModifierKeys.Control;
    drag(new System.Windows.Point(1,secondAt.Y-2),new System.Windows.Point(secondAt.X+26,secondAt.Y+8));
    RequireMcp(projectMediaSelection.SetEquals(cards.Select(t=>(string)t.Tag)),"modified marquee unions with previous selection");
    modifiers=System.Windows.Input.ModifierKeys.None;
    var blank=new System.Windows.Point(1,secondAt.Y+2);
    drag(blank,blank);
    RequireMcp(projectMediaSelection.Count==0&&ReferenceEquals(System.Windows.Input.FocusManager.GetFocusedElement(Window),inspector),
     "blank click clears selection and gives the bin keyboard ownership");
    button(first,System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
    RequireMcp(!probe.IsMouseCaptured&&projectMediaSelection.SetEquals(new[]{(string)first.Tag}),"card start reaches the existing card handler");
    var wheel=new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,-120){
     RoutedEvent=System.Windows.Input.Mouse.PreviewMouseWheelEvent};
    probe.RaiseEvent(wheel);
    RequireMcp(!wheel.Handled&&undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),
     "marquee leaves wheel routing and project history unchanged");
   }finally{
    probe.Children.Remove(rows);inspector.Children.Remove(probe);
    surface.Children.Insert(0,rows);inspector.Children.Insert(index,surface);
   }
   RouteStickerDrop((string)first.Tag,1.25);
   for(int i=0;i<100&&ProjectMediaPlacementBusy;i++)await Task.Delay(30);
   RequireMcp(undo.Count==depth+1&&Doc.Overlays.Any(o=>Math.Abs(o.Start-1.25)<1e-7),"routed drop commits once at the pointer");
   History(false);
   RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"card drop remains individually undoable");
  }

  void RouteStickerDrop(string id,double time){RouteMediaDrop(id,time,projectMediaDropTop+3);}

  void RouteMediaDrop(string id,double time,double lane){
   var constructor=typeof(System.Windows.DragEventArgs).GetConstructor(
    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,
    new[]{typeof(System.Windows.IDataObject),typeof(System.Windows.DragDropKeyStates),typeof(System.Windows.DragDropEffects),
     typeof(System.Windows.DependencyObject),typeof(System.Windows.Point)},null);
   RequireMcp(constructor!=null,"WPF drag event constructor is available");
   var hit=new System.Windows.Point(time/Doc.Length*timeline.Width,lane);
   var data=LibraryDragData(ProjectMediaDragFormat,mcpSession,id);
   activeLibraryDrag=ProjectMediaDragFormat;
   try{
    foreach(var routed in new[]{System.Windows.DragDrop.PreviewDragEnterEvent,System.Windows.DragDrop.PreviewDropEvent}){
     var e=(System.Windows.DragEventArgs)constructor.Invoke(new object[]{data,System.Windows.DragDropKeyStates.LeftMouseButton,
      System.Windows.DragDropEffects.Copy,timeline,hit});
     e.RoutedEvent=routed;
     timeline.RaiseEvent(e);
     RequireMcp(e.Handled&&e.Effects==System.Windows.DragDropEffects.Copy,"timeline accepts the routed card drag and drop");
    }
   }finally{activeLibraryDrag=null;}
  }

  System.Windows.Controls.Button LabelHeaderButton(string tag){
   var header=(System.Windows.Controls.DockPanel)Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children[0];
   return header.Children.OfType<System.Windows.Controls.Button>().SingleOrDefault(b=>Equals(b.Tag,tag));
  }
  internal async Task VerifyMacSharedTimelineRows(string folder){
   string package=Directory.CreateDirectory(Path.Combine(folder,"Shared.dogscproject")).FullName;
   string manifest=Path.Combine(package,"project.json"),project=Path.Combine(folder,"Shared.dogscwin");
   const string video="00000000-0000-4000-8000-000000000021",foreground="00000000-0000-4000-8000-000000000022",
    sticker="00000000-0000-4000-8000-000000000023",motion="00000000-0000-4000-8000-000000000024";
   await Task.Run(()=>{
    foreach(var fixture in new[]{new{Color="black",Name="screen.mp4",Duration=2},new{Color="lime",Name="overlay.mp4",Duration=2}})
     StudioMedia.Run("-v error -n -f lavfi -i color=c="+fixture.Color+":s=160x90:r=30:d="+fixture.Duration+
      " -c:v libx264 -pix_fmt yuv420p "+Media.Q(Path.Combine(package,fixture.Name)),CancellationToken.None);
    foreach(int hz in new[]{720,1060,1420})
     StudioMedia.Run("-v error -n -f lavfi -i sine=frequency="+hz+":sample_rate=48000:duration=0.5 -c:a pcm_s16le "+
      Media.Q(Path.Combine(package,hz+".wav")),CancellationToken.None);
    using(var bitmap=new System.Drawing.Bitmap(32,32))
    using(var graphics=System.Drawing.Graphics.FromImage(bitmap)){
     graphics.Clear(System.Drawing.Color.Red);bitmap.Save(Path.Combine(package,"sticker.png"),System.Drawing.Imaging.ImageFormat.Png);
    }
    File.WriteAllText(Path.Combine(package,"motion.html"),"<!doctype html><style>body{margin:0;background:blue}</style>");
    var center=new{x=.5,y=.5};
    var timeline=new{
     sourceSequence=new{kind="fullRecording"},
     subtitleCues=new[]{
      new{id="00000000-0000-4000-8000-000000000031",timing=new{startTime=.18,duration=.2},text="Moving caption"},
      new{id="00000000-0000-4000-8000-000000000032",timing=new{startTime=.5,duration=.15},text="Fixed caption"},
      new{id="00000000-0000-4000-8000-000000000034",timing=new{startTime=.52,duration=.1},text="Overlapping caption"}},
     mosaicClips=new[]{
      new{id="00000000-0000-4000-8000-000000000033",timing=new{startTime=.9,duration=.25},
       sourceRect=new{x=.04,y=.04,width=.12,height=.12},style="blur",intensity=.75},
      new{id="00000000-0000-4000-8000-000000000035",timing=new{startTime=.94,duration=.14},
       sourceRect=new{x=.8,y=.12,width=.1,height=.1},style="blur",intensity=.75}},
     videoClips=new[]{
      new{id=video,timing=new{startTime=.12,duration=1.08},sourcePath="overlay.mp4",position=center,width=.8,layerIndex=-2},
      new{id=foreground,timing=new{startTime=1.4,duration=.3},sourcePath="overlay.mp4",position=center,width=.8,layerIndex=5}},
     stickerClips=new[]{new{id=sticker,timing=new{startTime=.32,duration=.68},relativePath="sticker.png",
      position=center,width=.4,animation="none",exitAnimation="none",shadowOpacity=0,backdropBlur=0,layerIndex=-2}},
     animationClips=new[]{new{id=motion,timing=new{startTime=.68,duration=.3},sourcePath="motion.html",position=center,width=.45,layerIndex=-2,
      soundtrack=new{path="1420.wav",volume=.6}}},
     audioClips=new object[]{
      new{id="00000000-0000-4000-8000-000000000025",timing=new{startTime=.12,duration=.28},sourcePath="720.wav",kind="effect",lane=4},
      new{id="00000000-0000-4000-8000-000000000026",timing=new{startTime=.72,duration=.28},sourcePath="1060.wav",kind="effect",lane=4},
      new{id="00000000-0000-4000-8000-000000000027",timing=new{startTime=1.3,duration=.25},sourcePath="720.wav",kind="effect"}}
    };
    File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new{version=28,
     media=new{screen=new{relativePath="screen.mp4"}},canvas=new{screenFrame="none",padding=0,cornerRadius=0,shadowStrength=0},timeline}));
   });
   byte[] original=File.ReadAllBytes(manifest);
   await Load(package);
   Action showTracks=()=>{
    var button=LabelHeaderButton("timeline-track-manager");
    button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    var all=button.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single(item=>Equals(item.Tag,"timeline-track-all"));
    RequireMcp(all.IsEnabled,"initial motion and effect rows can be revealed");
    all.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    button.ContextMenu.IsOpen=false;
    Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children.OfType<System.Windows.Controls.Button>()
     .Single(b=>Equals(b.Tag,"group-effects")).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   };
   showTracks();
   Func<string,double> barTop=id=>System.Windows.Controls.Canvas.GetTop(this.timeline.Children.OfType<System.Windows.Controls.Border>()
    .Single(bar=>Equals(bar.Tag,id)));
   Func<bool> packedEffectsAndCaptions=()=>{
    var soft=Doc.Overlays.Where(item=>item.Kind!="sticker").OrderBy(item=>item.Start).ToArray();
    var captions=Doc.Subtitles.OrderBy(item=>item.Start).ToArray();
    return soft.Length==2&&barTop(soft[1].Id)-barTop(soft[0].Id)==40&&captions.Length==3&&
     barTop("subtitle:"+captions[0].Id)==barTop("subtitle:"+captions[1].Id)&&
     barTop("subtitle:"+captions[2].Id)-barTop("subtitle:"+captions[1].Id)==38;
   };
   RequireMcp(packedEffectsAndCaptions(),"overlapping effects and captions have distinct rows and non-overlapping captions share one");
   Func<bool> visualRows=()=>Doc.VisualLayerKeys().SequenceEqual(new[]{"v:"+video,"s:"+sticker,"m:"+motion,"v:"+foreground})&&
    Doc.VisualTimelineLane("v:"+video)=="mac:visual:-2"&&Doc.VisualTimelineLane("s:"+sticker)=="mac:visual:-2"&&
    Doc.VisualTimelineLane("m:"+motion)=="mac:visual:-2"&&projectVisualDropRows.Count==2&&
    projectVisualDropRows["mac:visual:5"].Item1<projectVisualDropRows["mac:visual:-2"].Item1&&
    new[]{"v:"+video,"s:"+sticker,"m:"+motion}.Select(VisualTimelineRow).Distinct().Count()==3;
   Func<bool> audioRows=()=>Doc.AudioClips.Where(FlexibleProjectAudio).Select(clip=>clip.TimelineLane)
    .SequenceEqual(new[]{"mac:audio:1","mac:audio:4","mac:audio:4"})&&projectAudioDropRows.Count==2&&
    projectAudioDropRows.Single(row=>row.Value=="mac:audio:1").Key<projectAudioDropRows.Single(row=>row.Value=="mac:audio:4").Key;
   RequireMcp(visualRows()&&audioRows(),"Mac layers and lanes are grouped and laid out in authored order");
   FilePath=project;
   RequireMcp(Save(),"the imported project can be saved to a Windows project");
   await Load(project);
   showTracks();
   RequireMcp(visualRows()&&audioRows()&&packedEffectsAndCaptions()&&File.ReadAllBytes(manifest).SequenceEqual(original),
    "Windows save and reopen preserve both row families without changing the Mac manifest");
   var saved=EditDocument.Deserialize(Doc.Serialize());
   int history=undo.Count;
   Func<string,System.Windows.Controls.Button> orderButton=tag=>
    Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children.OfType<System.Windows.Controls.Border>()
     .Select(row=>row.Child).OfType<System.Windows.Controls.DockPanel>()
     .SelectMany(panel=>panel.Children.OfType<System.Windows.Controls.Button>()).Single(button=>Equals(button.Tag,tag));
   RequireMcp(!orderButton("raise-mac:visual:5").IsEnabled&&!orderButton("lower-mac:visual:-2").IsEnabled,
    "layer arrows stop at outer bounds");
   CommitParity(new Dictionary<string,object>(),draft=>draft.VideoClips.Single(c=>c.Id==foreground).Start=.4);
   string overlap=Doc.Serialize();
   orderButton("raise-mac:visual:-2").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(undo.Count==history+2&&Doc.VisualLayerKeys().SequenceEqual(new[]{"v:"+foreground,"v:"+video,"s:"+sticker,"m:"+motion})&&
    Doc.VisualLayerKeys().Skip(1).All(key=>Doc.VisualTimelineLane(key)=="mac:visual:5")&&
    Doc.VisualTimelineLane("v:"+foreground)=="mac:visual:-2"&&audioRows(),"raise mixed layer together");
   string raisedPath=Path.Combine(folder,"raised.dogscwin");
   Doc.Save(raisedPath);
   var raised=EditDocument.ReadProject(raisedPath);
   RequireMcp(SameProjectJson(Doc.Serialize(),raised.Serialize()),"raised layer survives reopen");
   orderButton("lower-mac:visual:5").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(visualRows()&&SameProjectJson(overlap,Doc.Serialize()),"lower layer restores order");
   History(false);History(false);
   RequireMcp(SameProjectJson(overlap,Doc.Serialize()),"layer moves each add one undo");
   History(false);
   RequireMcp(SameProjectJson(saved.Serialize(),Doc.Serialize()),"undo synthetic overlap");
   await Task.Run(()=>{
    foreach(bool front in new[]{false,true}){
     string output=Path.Combine(folder,front?"raised.mp4":"lowered.mp4");
     StudioRenderer.Export(front?raised:EditDocument.Deserialize(overlap),output,90,30,(_,message)=>{},CancellationToken.None);
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,.48,160)))
     using(var bitmap=new System.Drawing.Bitmap(bytes)){
      var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
      RequireMcp(front?pixel.R>150&&pixel.G<60:pixel.G>150&&pixel.R<60,"layer change switches overlap color");
     }
    }
    RequireMcp(DecodeSystemAudio(Path.Combine(folder,"raised.mp4")).SequenceEqual(DecodeSystemAudio(Path.Combine(folder,"lowered.mp4"))),
     "swapping layers preserves audio");
   });
   Action<string> clearRow=tag=>{
    var row=Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children.OfType<System.Windows.Controls.Border>()
     .Single(label=>Equals(label.Tag,tag));
    var command=row.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().Single();
    RequireMcp(command.IsEnabled,"clear command available for "+tag);
    command.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   };
   string boundSound=Doc.MotionClips.Single(item=>item.Id==motion).AudioId;
   clearRow("layer-label-mac:visual:-2");
   RequireMcp(Doc.VisualLayerKeys().SequenceEqual(new[]{"v:"+foreground})&&Doc.AudioClips.All(item=>item.Id!=boundSound)&&
    audioRows()&&packedEffectsAndCaptions()&&undo.Count==history+1,"clear one mixed layer and only its bound soundtrack");
   History(false);
   RequireMcp(SameProjectJson(saved.Serialize(),Doc.Serialize())&&visualRows(),"one undo restores all mixed clips");
   clearRow("audio-label-editable:mac:audio:4");
   RequireMcp(Doc.AudioClips.Count(FlexibleProjectAudio)==1&&Doc.AudioClips.Any(item=>item.Id==boundSound)&&
    visualRows()&&undo.Count==history+1,"clear just the two flexible clips on audio lane four");
   History(false);
   RequireMcp(SameProjectJson(saved.Serialize(),Doc.Serialize())&&audioRows(),"one undo restores audio lane");
   string movedId=Doc.AudioClips.Single(clip=>Math.Abs(clip.Start-.12)<1e-7).Id;
   var moving=Doc.AudioClips.Single(clip=>clip.Id==movedId);
   RouteExistingAudioMove(moving,projectAudioDropRows.Single(row=>row.Value=="mac:audio:1").Key+8,0);
   RequireMcp(moving.TimelineLane=="mac:audio:1"&&Math.Abs(moving.Start-.12)<1e-7&&undo.Count==history+1,
    "vertical audio drag moves to an existing lane without changing time, with one undo");
   RouteExistingAudioMove(moving,projectAudioDropRows.Keys.Max()+44,.22);
   RequireMcp(projectAudioDropRows.Count==3&&moving.TimelineLane.StartsWith("moved:audio:",StringComparison.Ordinal)&&
    Math.Abs(moving.Start-.34)<1e-7&&Math.Abs(moving.Duration-.28)<1e-7&&moving.SourceStart==0&&undo.Count==history+2,
    "diagonal audio drag creates a lower lane while maintaining the source interval");
   string movedProject=Path.Combine(folder,"moved-audio.dogscwin");
   Doc.Save(movedProject);
   var movedCopy=EditDocument.ReadProject(movedProject);
   RequireMcp(movedCopy.AudioClips.Single(clip=>clip.Id==movedId).TimelineLane==moving.TimelineLane,
    "Windows save and reopen retains the audio drag destination");
   History(false);History(false);
   RequireMcp(visualRows()&&audioRows()&&SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,
    "each cross-row audio gesture can be undone separately");
   double initialHeight=this.timeline.Height;
   long revisionBeforeHide=mcpRevision;
   SetTimelineTrackVisibility(TimelineOptionalTrack.Layers,false);
   RequireMcp(projectVisualDropRows.Count==0&&visualClipRows.Count==0&&this.timeline.Height==initialHeight-192,
    "one front layer and three packed mixed rows disappear together");
   SetTimelineTrackVisibility(TimelineOptionalTrack.Effects,false);
   SetTimelineTrackVisibility(TimelineOptionalTrack.Layers,true);
   RequireMcp(this.timeline.Height==initialHeight-112&&visualRows()&&mcpRevision==revisionBeforeHide&&undo.Count==history,
    "mixed layers return above the former effect gap without touching history");
   RouteExistingVisualVideoMove(foreground,projectVisualDropRows["mac:visual:-2"].Item1+92,-1);
   var movedVisual=Doc.VideoClips.Single(clip=>clip.Id==foreground);
   RequireMcp(Math.Abs(movedVisual.Start-.4)<1e-7&&movedVisual.SourceStart==0&&Math.Abs(movedVisual.Duration-.3)<1e-7&&
    Doc.VisualTimelineLane("v:"+foreground)=="mac:visual:-2"&&projectVisualDropRows.Count==1&&
    Doc.VisualLayerKeys().Last()=="v:"+foreground&&undo.Count==history+1,
    "video timeline thumb moves into the existing mixed layer and above its members, retaining source range");
   string movedVisualProject=Path.Combine(folder,"moved-visual.dogscwin");
   Doc.Save(movedVisualProject);
   var movedVisualCopy=EditDocument.ReadProject(movedVisualProject);
   RequireMcp(movedVisualCopy.VisualTimelineLane("v:"+foreground)=="mac:visual:-2"&&
    movedVisualCopy.VisualLayerKeys().Last()=="v:"+foreground,"reopen preserves the cross-layer video move");
   RouteExistingVisualVideoMove(foreground,projectVisualDropRows.Values.Max(row=>row.Item2)+8,0);
   RequireMcp(Doc.VisualLayerKeys().First()=="v:"+foreground&&projectVisualDropRows.Count==2&&
    Math.Abs(Doc.VideoClips.Single(clip=>clip.Id==foreground).Start-.4)<1e-7&&undo.Count==history+2,
    "vertical drag below the shared lane creates a lower visual layer without moving time");
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,
    "each visual layer move is independently undoable");
   SetTimelineTrackVisibility(TimelineOptionalTrack.Effects,true);
   await RouteExistingVisualBarMove(sticker,projectVisualDropRows["mac:visual:5"].Item1+12,0);
   RequireMcp(Doc.VisualTimelineLane("s:"+sticker)=="mac:visual:5"&&
    Math.Abs(Doc.Overlays.Single(o=>o.Id==sticker).Start-.32)<1e-7&&undo.Count==history+1,
    "routed sticker drag changes only its layer");
   await RouteExistingVisualBarMove(motion,projectVisualDropRows.Values.Min(row=>row.Item1)-12,-.28);
   var movedMotion=Doc.MotionClips.Single(clip=>clip.Id==motion);
   var movedSound=Doc.AudioClips.Single(clip=>clip.Id==movedMotion.AudioId);
   RequireMcp(Doc.VisualLayerKeys().Last()=="m:"+motion&&projectVisualDropRows.Count==3&&
    Math.Abs(movedMotion.Start-.4)<1e-7&&Math.Abs(movedSound.Start-.4)<1e-7&&
    Math.Abs(movedSound.Duration-.3)<1e-7&&undo.Count==history+2,
    "routed HTML drag creates a top layer and shifts attached audio in the same undo transaction");
   string movedMotionProject=Path.Combine(folder,"moved-motion.dogscwin");
   Doc.Save(movedMotionProject);
   var movedMotionCopy=EditDocument.ReadProject(movedMotionProject);
   RequireMcp(movedMotionCopy.VisualLayerKeys().Last()=="m:"+motion&&
    Math.Abs(movedMotionCopy.AudioClips.Single(clip=>clip.Id==movedSound.Id).Start-.4)<1e-7,
    "reopen preserves the HTML layer and soundtrack timing");
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,
    "undo restores sticker and motion lanes and the original motion soundtrack");
   primaryClipboardExtras.UnionWith(new[]{sticker,motion,movedId});
   await RouteExistingVisualBarMove(sticker,projectVisualDropRows["mac:visual:-2"].Item1+15,.1);
   var groupedMotion=Doc.MotionClips.Single(item=>item.Id==motion);
   RequireMcp(Math.Abs(Doc.Overlays.Single(item=>item.Id==sticker).Start-.42)<1e-7&&
    Math.Abs(groupedMotion.Start-.78)<1e-7&&Math.Abs(Doc.AudioClips.Single(item=>item.Id==movedId).Start-.22)<1e-7&&
    Math.Abs(Doc.AudioClips.Single(item=>item.Id==groupedMotion.AudioId).Start-.78)<1e-7&&
    Doc.VisualTimelineLane("s:"+sticker)=="mac:visual:-2"&&undo.Count==history+1,
    "a routed mixed group drag shifts selected clips and attached sound in a single transaction");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,"one undo restores the group");
   string captionId=Doc.Subtitles.Single(item=>item.Text=="Moving caption").Id;
   primaryClipboardExtras.UnionWith(new[]{captionId,sticker});
   var captionBar=this.timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,"subtitle:"+captionId));
   await RouteExistingVisualBarMove("subtitle:"+captionId,System.Windows.Controls.Canvas.GetTop(captionBar)+12,.2);
   RequireMcp(Math.Abs(Doc.Subtitles.Single(item=>item.Id==captionId).End-.5005)<1e-7&&
    Math.Abs(Doc.Overlays.Single(item=>item.Id==sticker).Start-.4405)<1e-7&&
    primaryClipboardExtras.SetEquals(new[]{captionId,sticker})&&undo.Count==history+1,
    "the caption group stops at the fixed caption, shifts the sticker equally, and retains selection");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,"one caption-group undo restores the original timings");
   string blur=Doc.Overlays.First(item=>item.Kind!="sticker").Id;
   primaryClipboardExtras.UnionWith(new[]{blur,sticker});
   Seek(.48);
   var blurBar=this.timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,blur));
   var stickerBar=this.timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,sticker));
   double timelinePixels=this.timeline.Width/Doc.Length;
   Func<bool,Task> awaitCanvas=async green=>{
    var pixel=new byte[4];
    for(int i=0;i<180;i++){
     var frame=preview.Source as System.Windows.Media.Imaging.BitmapSource;
     if(!rendering&&frame!=null){
      var bitmap=new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,System.Windows.Media.PixelFormats.Bgra32,null,0);
      bitmap.CopyPixels(new System.Windows.Int32Rect(bitmap.PixelWidth/2,bitmap.PixelHeight/2,1,1),pixel,4,0);
      if(green?pixel[1]>150&&pixel[2]<60:pixel[2]>150&&pixel[1]<60)return;
     }
     await Task.Delay(30);
    }
    RequireMcp(false,"paused canvas "+(green?"draft":"restored")+" pixel="+String.Join(",",pixel)+
     " time="+position+" hover="+visibleHover+" active="+groupDragPreviewId+" delta="+groupDragPreviewDelta+
     " version="+displayedPreviewVersion+"/"+renderVersion);
   };
   await awaitCanvas(false);
   await RouteExistingVisualBarMove(blur,System.Windows.Controls.Canvas.GetTop(blurBar)+12,1,()=>{
    RequireMcp(groupDragPreviewId==blur&&SameProjectJson(Doc.Serialize(),saved.Serialize()),"routed drag queues a draft without mutating the project");
    return Task.FromResult(0);
   },cancel:true);
   RequireMcp(groupDragPreviewId==null&&Math.Abs(System.Windows.Controls.Canvas.GetLeft(stickerBar)/timelinePixels-.32)<1e-7&&undo.Count==history,
    "lost capture restores the original bar and does not add an undo record");
   PreviewTimelineCompanions(blur,.85,timelinePixels);
   await awaitCanvas(true);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize()),"the real paused canvas uses the draft without modifying the project");
   ClearGroupDragPreview();
   PreviewTimelineCompanions(blur,0,timelinePixels);
   await awaitCanvas(false);
   primaryClipboardExtras.Clear();
   var lowerDraft=new VisualRowDrop{NewDirection=-1,Row=projectVisualDropRows.Values.Max(row=>row.Item2)};
   PreviewTimelineCompanions(sticker,0,timelinePixels,"s:"+sticker,lowerDraft);
   await awaitCanvas(true);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,
    "a pure vertical draft puts the sticker below the green video without editing the timeline");
   ClearGroupDragPreview();
   await awaitCanvas(false);
   primaryClipboardExtras.UnionWith(new[]{blur,sticker});
   await RouteExistingVisualBarMove(blur,System.Windows.Controls.Canvas.GetTop(blurBar)+12,1,()=>{
    var currentSticker=this.timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,sticker));
    RequireMcp(Math.Abs(System.Windows.Controls.Canvas.GetLeft(currentSticker)/timelinePixels-1.17)<1e-7&&
     Math.Abs(Doc.Overlays.Single(item=>item.Id==sticker).Start-.32)<1e-7&&undo.Count==history,
     "the companion sticker follows the bounded blur drag before the project is committed");
    return Task.FromResult(0);
   });
   RequireMcp(Math.Abs(Doc.Overlays.Single(item=>item.Id==blur).End-2)<1e-7&&
    Math.Abs(Doc.Overlays.Single(item=>item.Id==sticker).Start-1.17)<1e-7&&
    primaryClipboardExtras.SetEquals(new[]{blur,sticker})&&undo.Count==history+1,
    "the blur group stops at the programme end and commits once with its selection intact");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,"one blur-group undo restores the original timings");
   string keptCut=Doc.Cuts.Single().Id;
   string motionAudio=Doc.MotionClips.Single(item=>item.Id==motion).AudioId;
   Action deleteGroup=()=>{
    this.timeline.Focus();
    var press=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(this.timeline),0,System.Windows.Input.Key.Delete){
      RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent};
    this.timeline.RaiseEvent(press);
    RequireMcp(press.Handled,"the timeline window receives Delete");
   };
   selectedCut=0;
   primaryClipboardExtras.UnionWith(new[]{sticker,motion,captionId});
   deleteGroup();
   RequireMcp(Doc.Cuts.Single().Id==keptCut&&Doc.Overlays.All(item=>item.Id!=sticker)&&
    Doc.MotionClips.All(item=>item.Id!=motion)&&Doc.AudioClips.All(item=>item.Id!=motionAudio)&&
    Doc.Subtitles.All(item=>item.Id!=captionId)&&undo.Count==history+1,
    "mixed Delete removes selected extras and linked sound while retaining the final recording");
   string deletedProject=Path.Combine(folder,"deleted-group.dogscwin");
   Doc.Save(deletedProject);
   var deletedCopy=EditDocument.ReadProject(deletedProject);
   RequireMcp(deletedCopy.Cuts.Single().Id==keptCut&&deletedCopy.MotionClips.Count==0&&
    deletedCopy.Overlays.All(item=>item.Id!=sticker),"mixed deletion survives saving and reopening");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),saved.Serialize())&&undo.Count==history,"one undo restores the mixed selection contents");
   RequireMcp(SplitCutAt(1.1),"prepare two cuts for mixed ripple deletion");
   string beforeRipple=Doc.Serialize(),tailId=Doc.Cuts.Last().Id;
   selectedCut=0;
   primaryClipboardExtras.UnionWith(new[]{sticker,motion});
   deleteGroup();
   RequireMcp(Doc.Cuts.Single().Id==tailId&&Math.Abs(Doc.Length-.9)<1e-7&&Doc.MotionClips.Count==0&&undo.Count==history+2,
    "mixed Delete also ripples a removable main cut in the same transaction");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeRipple),"undo restores the ripple and overlay removals together");
   History(false);
   var screenBefore=new ScreenMotionClip{Start=.1,End=.2,PostRoll=true,Return=.02,PreferredReturnDuration=.36,ReturnOffset=.4};
   var screenAfter=new ScreenMotionClip{Start=.24,End=.3,PostRoll=true,Return=.05};
   var cameraBefore=new CameraMove{Start=.12,End=.22,MacTiming=true,Exit=.02,PreferredReturnDuration=.32,LeadOffset=.2,ReturnOffset=.4};
   var cameraAfter=new CameraMove{Start=.26,End=.35,MacTiming=true,Exit=.05};
   CommitParity(new Dictionary<string,object>(),draft=>{
    draft.ScreenMotions.AddRange(new[]{screenBefore,screenAfter});
    draft.CameraMoves.AddRange(new[]{cameraBefore,cameraAfter});
   });
   string beforeMenuDelete=Doc.Serialize();
   primaryClipboardExtras.UnionWith(new[]{screenAfter.Id,cameraAfter.Id,sticker});
   Func<string,System.Windows.Controls.MenuItem> groupDelete=id=>BuildTimelineClipboardMenu(this.timeline,id,.4).Items
    .OfType<System.Windows.Controls.MenuItem>().SingleOrDefault(item=>Equals(item.Tag,"DeleteTimelineGroup"));
   RequireMcp(groupDelete(captionId)==null&&groupDelete(null)!=null,"the selection command appears on the timeline and selected clips only");
   var groupMenu=groupDelete(screenAfter.Id);
   RequireMcp(groupMenu!=null&&groupMenu.Header.ToString().Contains("3"),"the selected clip menu reports the group count");
   groupMenu.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   RequireMcp(Doc.ScreenMotions.Single().Id==screenBefore.Id&&Math.Abs(Doc.ScreenMotions.Single().Return-.36)<1e-7&&
    Doc.ScreenMotions.Single().ReturnOffset==0&&Doc.CameraMoves.Single().Id==cameraBefore.Id&&
    Math.Abs(Doc.CameraMoves.Single().Exit-.32)<1e-7&&Doc.CameraMoves.Single().ReturnOffset==0&&
    Doc.Overlays.All(item=>item.Id!=sticker)&&undo.Count==history+2,
    "delete selection restores authored screen and camera returns and removes the sticker in one edit");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeMenuDelete),"undo restores both shortened returns and all selected items");
   History(false);
   var followingScreen=new ScreenMotionClip{Start=.43,End=.55,PostRoll=true,Return=.1};
   var followingCamera=new CameraMove{Start=.46,End=.56,MacTiming=true,Exit=.1};
   var fixtureCamera=TestRecordingCamera(Doc.Source,Doc.Length);
   CommitParity(new Dictionary<string,object>(),draft=>{
    draft.ScreenMotions.AddRange(new[]{screenBefore,screenAfter,followingScreen});
    draft.CameraMoves.AddRange(new[]{cameraBefore,cameraAfter,followingCamera});
    draft.VideoClips.Add(fixtureCamera);
   });
   string beforeSingleDeletes=Doc.Serialize();
   selectedScreen=Doc.ScreenMotions.FindIndex(clip=>clip.Id==screenAfter.Id);
   deleteGroup();
   tab="摄像头";selectedCameraMoveId=cameraAfter.Id;BuildInspector();
   var cameraDelete=UI.Descendants<System.Windows.Controls.Button>(inspector).Single(button=>Equals(button.Content,"删除摄像头运镜"));
   cameraDelete.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   Func<EditDocument,bool> fittedReturns=check=>check.ScreenMotions.Count==2&&check.CameraMoves.Count==2&&
    Math.Abs(check.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id).Return-.23)<1e-7&&
    Math.Abs(check.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).Exit-.24)<1e-7&&
    check.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id).ReturnOffset==0&&
    check.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).ReturnOffset==0;
   RequireMcp(fittedReturns(Doc)&&undo.Count==history+3,"single screen Delete and camera button fit returns to the following clips separately");
   string motionDeletes=Path.Combine(folder,"single-motion-deletes.dogscwin");
   Doc.Save(motionDeletes);
   RequireMcp(fittedReturns(EditDocument.ReadProject(motionDeletes)),"fitted motion returns survive Windows save and reopen");
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"each single deletion can be undone with its original return restored");
   Checkpoint();ResizeScreenMotion(Doc.ScreenMotions.Single(clip=>clip.Id==screenAfter.Id),true,.25);Changed();
   RequireMcp(Math.Abs(Doc.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id).Return-.05)<1e-7&&
    Doc.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id).ReturnOffset==0,
    "trimming the following screen movement restores the predecessor return up to the new boundary");
   CommitParity(new Dictionary<string,object>(),draft=>{
    var changed=draft.CameraMoves.Single(clip=>clip.Id==cameraAfter.Id);
    MoveCameraMotion(draft,changed,changed.Start,changed.End-changed.Start,.04,cameraBefore.End,followingCamera.Start,()=>{});
   });
   RequireMcp(Math.Abs(Doc.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).Exit-.08)<1e-7&&
    Doc.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).ReturnOffset==0,
    "moving the camera successor lets the predecessor return fill the expanded gap");
   CommitParity(new Dictionary<string,object>(),draft=>PatchTimelineObject(draft,cameraAfter.Id,
    new Dictionary<string,object>{{"start",.22},{"end",.31}}));
   RequireMcp(Math.Abs(Doc.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).Exit-.08)<1e-7,
    "touching movements keep authored return timing for adjacency rendering");
   History(false);History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"undo restores motion edits and normalized neighbor timing");
   {
    var probe=new System.Windows.Controls.Border{Width=30,Height=20};
    timeline.Children.Add(probe);Window.UpdateLayout();
    double point=0;
    bool previousSnap=snap;snap=false;
    var origin=Doc.CameraMoves.Single(clip=>clip.Id==cameraAfter.Id);
    double start=origin.Start,length=origin.End-start;
    BindMotionMove(probe,1000,start,(draft,delta)=>{
     var clip=draft.CameraMoves.Single(item=>item.Id==origin.Id);
     MoveCameraMotion(draft,clip,start,length,delta,cameraBefore.End,followingCamera.Start,()=>{});
     return clip.Start;
    },click=>SelectCameraMove(Doc.CameraMoves.Single(clip=>clip.Id==origin.Id),seek:click),e=>point);
    Action<System.Windows.RoutedEvent> button=routed=>probe.RaiseEvent(
     new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
      System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    Action<double> move=x=>{
     point=x;probe.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
      RoutedEvent=System.Windows.Input.Mouse.PreviewMouseMoveEvent});
    };
    long revision=mcpRevision;int depth=undo.Count;
    try{
     button(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
     RequireMcp(probe.IsMouseCaptured,"motion move captures pointer");
     move(40);
     RequireMcp(motionMovePreview!=null&&
      Math.Abs(motionMovePreview.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id).Exit-.08)<1e-7&&
      SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"motion return changes only in preview");
     move(0);
     RequireMcp(motionMovePreview==null,"folding back restores authored preview");
     move(40);probe.ReleaseMouseCapture();
     RequireMcp(motionMovePreview==null&&revision==mcpRevision&&undo.Count==depth&&
      SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"capture loss discards motion preview and history");
     double playhead=position;
     point=0;button(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);move(40);
     button(System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
     RequireMcp(motionMovePreview==null&&undo.Count==depth+1&&
      Math.Abs(Doc.CameraMoves.Single(clip=>clip.Id==origin.Id).Start-start-.04)<1e-7,"mouse up commits once");
     RequireMcp(position==playhead,"moving motion keeps the playhead");
     History(false);
     RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"one undo restores routed motion move");
    }finally{probe.ReleaseMouseCapture();timeline.Children.Remove(probe);snap=previousSnap;}
   }
   {
    double point=0;
    bool previousSnap=snap;snap=false;
    var origin=Doc.ScreenMotions.Single(clip=>clip.Id==screenAfter.Id);
    double start=origin.Start;
    var grip=AddMotionTrimHandle(start,156,30,1000,0,(draft,delta)=>{
     var clip=draft.ScreenMotions.Single(item=>item.Id==origin.Id);
     ResizeScreenMotion(draft,clip,true,start+delta);
     return clip.Start;
    },()=>{},e=>point);
    Window.UpdateLayout();
    Action<System.Windows.RoutedEvent> button=routed=>grip.RaiseEvent(
     new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
      System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    Action<double> move=x=>{
     point=x;grip.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
      RoutedEvent=System.Windows.Input.Mouse.PreviewMouseMoveEvent});
    };
    long revision=mcpRevision;int depth=undo.Count;
    try{
     button(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
     RequireMcp(grip.IsMouseCaptured,"motion trim handle captures pointer");
     move(8);
     RequireMcp(motionMovePreview!=null&&
      Math.Abs(motionMovePreview.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id).Return-(start+.008-screenBefore.End))<1e-7&&
      SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"screen trim previews the predecessor return without changing the project");
     move(0);button(System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
     RequireMcp(motionMovePreview==null&&undo.Count==depth&&mcpRevision==revision,"trim foldback commits nothing");
     button(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);move(8);grip.ReleaseMouseCapture();
     RequireMcp(motionMovePreview==null&&undo.Count==depth&&mcpRevision==revision,"lost capture cancels trim");
     point=0;button(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);move(8);
     button(System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
     RequireMcp(undo.Count==depth+1&&
      Math.Abs(Doc.ScreenMotions.Single(clip=>clip.Id==origin.Id).Start-start-.008)<1e-7,"trim commits once");
     History(false);
     RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"one undo restores routed screen trim");
    }finally{grip.ReleaseMouseCapture();timeline.Children.Remove(grip);snap=previousSnap;}
   }
   {
    var screen=Doc.ScreenMotions.Single(clip=>clip.Id==screenBefore.Id);
    var camera=Doc.CameraMoves.Single(clip=>clip.Id==cameraBefore.Id);
    int depth=undo.Count;
    SelectScreenMotion(Doc.ScreenMotions.IndexOf(screen),seek:false);
    var sliders=UI.Descendants<System.Windows.Controls.Slider>(inspector).ToArray();
    var screenLead=sliders.Single(slider=>Equals(slider.Tag,"进入过渡"));
    RequireMcp(!sliders.Any(slider=>Equals(slider.Tag,"返回过渡"))&&Math.Abs(screenLead.Maximum-.1)<1e-7,
     "Mac screen inspector exposes the lead-in over the clip duration");
    screenLead.Value=.08;
    SelectCameraMove(camera,seek:false);
    sliders=UI.Descendants<System.Windows.Controls.Slider>(inspector).ToArray();
    var cameraLead=sliders.Single(slider=>Equals(slider.Tag,"进入时长"));
    RequireMcp(!sliders.Any(slider=>Equals(slider.Tag,"退出时长"))&&Math.Abs(cameraLead.Maximum-.1)<1e-7,
     "Mac camera inspector exposes the lead-in over the clip duration");
    var preLeadRevision=mcpRevision;
    cameraLead.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
    cameraLead.Value=.065;
    var cameraDraft=motionMovePreview==null?null:motionMovePreview.CameraMoves.Single(clip=>clip.Id==camera.Id);
    RequireMcp(cameraDraft!=null&&cameraDraft.PreferredLeadInDuration==.065&&cameraDraft.LeadOffset==0&&
     Doc.CameraMoves.Single(clip=>clip.Id==camera.Id).LeadOffset==.2,"lead-in changes and phase reset are confined to the draft");
    cameraLead.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
     RoutedEvent=System.Windows.Input.Mouse.LostMouseCaptureEvent});
    RequireMcp(motionMovePreview==null&&mcpRevision==preLeadRevision&&undo.Count==depth+1&&
     Doc.CameraMoves.Single(clip=>clip.Id==camera.Id).LeadOffset==.2,"cancelling lead-in keeps the authored phase and history");
    cameraLead.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
    cameraLead.Value=.06;
    cameraLead.Value=.07;
    cameraLead.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonUpEvent});
    string timingPath=Path.Combine(folder,"motion-inspector-lead.dogscwin");
    Doc.Save(timingPath);
    var reopened=EditDocument.ReadProject(timingPath);
    var screenSaved=reopened.ScreenMotions.Single(clip=>clip.Id==screen.Id);
    var cameraSaved=reopened.CameraMoves.Single(clip=>clip.Id==camera.Id);
    RequireMcp(undo.Count==depth+2&&screenSaved.Transition==.08&&screenSaved.PreferredLeadInDuration==.08&&
     screenSaved.LeadOffset==0&&screenSaved.PreferredReturnDuration==.36&&
     cameraSaved.Enter==.07&&cameraSaved.PreferredLeadInDuration==.07&&cameraSaved.LeadOffset==0&&cameraSaved.PreferredReturnDuration==.32,
     "inspector lead-in edits update authored timing and preserve authored returns across reopen");
    History(false);History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"each inspector timing edit is independently reversible");
    Action<string> enterDuration=value=>{
     var box=UI.Descendants<System.Windows.Controls.TextBox>(inspector).Single(input=>Equals(input.Tag,"时长 / 秒"));
     box.Text=value;
     box.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(
      System.Windows.Input.Keyboard.PrimaryDevice,0,box,null){
      RoutedEvent=System.Windows.Input.Keyboard.LostKeyboardFocusEvent});
    };
    SelectScreenMotion(Doc.ScreenMotions.FindIndex(clip=>clip.Id==screen.Id),seek:false);
    enterDuration("9");
    SelectCameraMove(Doc.CameraMoves.Single(clip=>clip.Id==camera.Id),seek:false);
    enterDuration("0.01");
    Doc.Save(timingPath);
    reopened=EditDocument.ReadProject(timingPath);
    screenSaved=reopened.ScreenMotions.Single(clip=>clip.Id==screen.Id);
    cameraSaved=reopened.CameraMoves.Single(clip=>clip.Id==camera.Id);
    RequireMcp(undo.Count==depth+2&&screenSaved.Start==screen.Start&&
     Math.Abs(screenSaved.End-screenAfter.Start)<1e-7&&cameraSaved.Start==camera.Start&&
     Math.Abs(cameraSaved.End-cameraSaved.Start-.08)<1e-7&&
     screenSaved.PreferredReturnDuration==.36&&cameraSaved.PreferredReturnDuration==.32,
     "duration input keeps starts, bounds the next clip and minimum, and saves authored returns");
    History(false);History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"duration edits are independently reversible");
    SelectScreenMotion(Doc.ScreenMotions.FindIndex(clip=>clip.Id==screen.Id),seek:false);
    var durationSlider=UI.Descendants<System.Windows.Controls.Slider>(inspector)
     .Single(control=>Equals(control.Tag,"运动片段时长"));
    Action<System.Windows.RoutedEvent> sliderButton=routed=>durationSlider.RaiseEvent(
     new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
      System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    var revision=mcpRevision;
    sliderButton(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
    durationSlider.Value=.12;
    RequireMcp(motionMovePreview!=null&&
     Math.Abs(motionMovePreview.ScreenMotions.Single(clip=>clip.Id==screen.Id).End-.22)<1e-7&&
     SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"duration slider updates only the preview");
    durationSlider.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
     RoutedEvent=System.Windows.Input.Mouse.LostMouseCaptureEvent});
    RequireMcp(motionMovePreview==null&&mcpRevision==revision&&undo.Count==depth&&
     Math.Abs(durationSlider.Value-.1)<1e-7,"duration slider cancellation restores the original value without history");
    sliderButton(System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
    durationSlider.Value=.11;
    durationSlider.Value=.12;
    sliderButton(System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
    RequireMcp(motionMovePreview==null&&undo.Count==depth+1&&
     Math.Abs(Doc.ScreenMotions.Single(clip=>clip.Id==screen.Id).End-.22)<1e-7,"duration slider commits once on release");
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),beforeSingleDeletes),"one undo restores the routed duration slider edit");
   }
   History(false);
   Func<System.Windows.Controls.MenuItem> organize=()=>BuildTimelineClipboardMenu(timeline,null,0).Items
    .OfType<System.Windows.Controls.MenuItem>().Single(item=>Equals(item.Tag,"OrganizeTracks"));
   organize().RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   Func<bool> organized=()=>Doc.VisualTimelineLane("v:"+video)==Doc.VisualTimelineLane("v:"+foreground)&&
    Doc.VisualTimelineLane("s:"+sticker)!=Doc.VisualTimelineLane("v:"+video)&&
    Doc.VisualTimelineLane("m:"+motion)!=Doc.VisualTimelineLane("s:"+sticker)&&
    projectVisualDropRows.Count==3&&projectAudioDropRows.Count==1&&
    Doc.AudioClips.Where(FlexibleProjectAudio).Select(c=>c.TimelineLane).Distinct().Count()==1;
   RequireMcp(organized()&&undo.Count==history+1,"organize packs gaps, separates overlapping visuals, and makes one undo record");
   organize().RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   RequireMcp(undo.Count==history+1,"organizing a second time is a no-op");
   History(false);
   RequireMcp(visualRows()&&audioRows()&&undo.Count==history,"one undo restores all pre-organize rows");
   History(true);
   RequireMcp(organized()&&Save(),"redo restores packed rows and the project saves");
   await Load(project);
   showTracks();
   RequireMcp(organized(),"organized shared rows survive Windows reopen");
   var packed=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,"shared-rows.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    string packedOutput=Path.Combine(folder,"organized-rows.mp4");
    StudioRenderer.Export(packed,packedOutput,90,30,(_,message)=>{},CancellationToken.None);
    foreach(double time in new[]{.22,.48,.8}){
     byte[] pixels=StudioMedia.Frame(output,time,160);
     RequireMcp(pixels.SequenceEqual(StudioMedia.Frame(packedOutput,time,160)),"organizing preserves exported overlap pixels");
     using(var frame=new MemoryStream(pixels))
     using(var bitmap=new System.Drawing.Bitmap(frame)){
      var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
      RequireMcp(time<.3?pixel.G>150:time<.6?pixel.R>150:pixel.B>150,
       "actual MP4 preserves video, sticker, then HTML stacking on the shared layer");
     }
    }
    var pcm=DecodeSystemAudio(output);
    RequireMcp(pcm.SequenceEqual(DecodeSystemAudio(packedOutput)),"organizing preserves the entire exported audio signal");
    RequireMcp(SystemTone(pcm,.24,720)>.007&&SystemTone(pcm,.84,1060)>.007&&
     SystemTone(pcm,.53,720)<.004&&SystemTone(pcm,.53,1060)<.004,"shared audio row exports both clips with a silent gap");
    string movedOutput=Path.Combine(folder,"moved-audio.mp4");
    StudioRenderer.Export(movedCopy,movedOutput,90,30,(_,message)=>{},CancellationToken.None);
    var movedPcm=DecodeSystemAudio(movedOutput);
    RequireMcp(SystemTone(movedPcm,.22,720)<.004&&SystemTone(movedPcm,.47,720)>.007,
     "audio from the moved lane is audible at its new time");
    string visualOutput=Path.Combine(folder,"moved-visual.mp4");
    StudioRenderer.Export(movedVisualCopy,visualOutput,90,30,(_,message)=>{},CancellationToken.None);
    using(var frame=new MemoryStream(StudioMedia.Frame(visualOutput,.48,160)))
    using(var bitmap=new System.Drawing.Bitmap(frame)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.G>150&&pixel.R<60,"export draws the moved green video above the red sticker at the new time");
    }
    string motionOutput=Path.Combine(folder,"moved-motion.mp4");
    StudioRenderer.Export(movedMotionCopy,motionOutput,90,30,(_,message)=>{},CancellationToken.None);
    using(var frame=new MemoryStream(StudioMedia.Frame(motionOutput,.52,160)))
    using(var bitmap=new System.Drawing.Bitmap(frame)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.B>150&&pixel.R<60,"export draws the moved top-layer blue HTML over red at the new time");
    }
    var motionPcm=DecodeSystemAudio(motionOutput);
    RequireMcp(SystemTone(motionPcm,.52,1420)>.007&&SystemTone(motionPcm,.84,1420)<.004,
     "the moved HTML soundtrack exports at the new interval and is absent at the old interval");
    string deletedOutput=Path.Combine(folder,"deleted-group.mp4");
    StudioRenderer.Export(deletedCopy,deletedOutput,90,30,(_,message)=>{},CancellationToken.None);
    using(var frame=new MemoryStream(StudioMedia.Frame(deletedOutput,.48,160)))
    using(var bitmap=new System.Drawing.Bitmap(frame)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.G>150&&pixel.R<60,"group deletion leaves the unselected green video visible in the exported MP4");
    }
    RequireMcp(SystemTone(DecodeSystemAudio(deletedOutput),.84,1420)<.004,"the deleted HTML soundtrack is absent from the actual MP4");
   });
   await VerifyAddedTrackCutTool(folder,video,motion,captionId,sticker);
   VerifyTimedMaterialTrim(motion,captionId);
   VerifyZoomTrimShortcut(folder);
   string greenFixture=Path.Combine(package,"overlay.mp4");
   await VerifyMotionLeadFrames(folder,greenFixture);
   VerifyCurvedMotionSplit(false);
   await VerifyScreenMotionLaneClick(folder);
   await VerifyMotionLeadFrames(folder,Path.Combine(package,"screen.mp4"),greenFixture);
   VerifyCameraMotionLaneClick();
   VerifyCurvedMotionSplit(true);
   await VerifyMotionCaptureFrameRates(folder,Path.Combine(package,"screen.mp4"));
   await VerifyPrimaryCutTool(folder);
   await VerifyPrimaryCutToolReferences(folder,Path.Combine(package,"1420.wav"));
   await VerifyTimedMediaTrimExport(folder,Path.Combine(package,"screen.mp4"),greenFixture,Path.Combine(package,"1420.wav"));
   await VerifyStickerTrimExport(folder,Path.Combine(package,"screen.mp4"));
   await VerifyZoomTrimExport(folder,greenFixture);
   await VerifyRecordingWaveformBands(folder,Path.Combine(package,"screen.mp4"),Path.Combine(package,"720.wav"),Path.Combine(package,"1420.wav"));
  }

  async Task VerifyAddedTrackCutTool(string folder,string videoId,string motionId,string captionId,string stickerId){
   bool priorSnap=snap;snap=false;
   SetTimelineCutTool(true);
   double playhead=position;
   Action<string,double,Func<bool>> verify=(tag,time,check)=>{
    var bar=timeline.Children.OfType<System.Windows.Controls.Border>()
     .Single(item=>Equals(item.Tag,tag)||item.Name==tag);
    double row=System.Windows.Controls.Canvas.GetTop(bar)+8;
    string before=Doc.Serialize();int history=undo.Count;
    visualDragTestPosition=e=>new System.Windows.Point(time*TimelineWidth/Doc.Length,row);
    foreach(var routed in new[]{System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,System.Windows.UIElement.PreviewMouseLeftButtonUpEvent})
     timeline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
      System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    RequireMcp(check()&&undo.Count==history+1&&position==playhead&&timelineCutTool,
     "cut tool splits only the hit clip and preserves the playhead: "+tag);
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before),"one undo restores cut-tool edit: "+tag);
   };
   try{
    int count=Doc.VideoClips.Count;
    verify(videoId,.4,()=>Doc.VideoClips.Count==count+1&&
     Math.Abs(Doc.VideoClips.Single(item=>item.Id==videoId).End-.4)<1e-7);
    count=Doc.MotionClips.Count;
    verify(motionId,.8,()=>Doc.MotionClips.Count==count+1&&
     Math.Abs(Doc.MotionClips.Single(item=>item.Id==motionId).End-.8)<1e-7);
    var audio=Doc.AudioClips.First(item=>FlexibleProjectAudio(item)&&item.Start<.3&&item.End>.3);
    count=Doc.AudioClips.Count;
    verify(audio.Id,.3,()=>Doc.AudioClips.Count==count+1&&
     Math.Abs(Doc.AudioClips.Single(item=>item.Id==audio.Id).End-.3)<1e-7);
    count=Doc.Subtitles.Count;
    verify("subtitle:"+captionId,.3,()=>Doc.Subtitles.Count==count+1&&
     Math.Abs(Doc.Subtitles.Single(item=>item.Id==captionId).End-.3)<1e-7);
    var sticker=Doc.Overlays.Single(clip=>clip.Id==stickerId);
    EditDocument cutSticker=null;
    verify(stickerId,.6,()=>{
     int index=Doc.Overlays.FindIndex(clip=>clip.Id==stickerId);
     var head=Doc.Overlays[index];var tail=Doc.Overlays[index+1];
     cutSticker=EditDocument.Deserialize(Doc.Serialize());
     var keys=Doc.VisualLayerKeys().ToList();
     return Math.Abs(head.End-.6)<1e-7&&Math.Abs(tail.SourceStart-sticker.SourceStart-(.6-sticker.Start)*sticker.PlaybackRate)<1e-7&&
      tail.ImageData==head.ImageData&&tail.Animation==head.Animation&&tail.ExitAnimation==head.ExitAnimation&&
      keys.IndexOf("s:"+tail.Id)==keys.IndexOf("s:"+head.Id)+1;
    });
    var blur=Doc.Overlays.First(clip=>clip.Kind=="blur"&&clip.Start<1&&clip.End>1);
    string blurId=blur.Id;
    verify(blurId,1,()=>Math.Abs(Doc.Overlays.Single(clip=>clip.Id==blurId).End-1)<1e-7&&
     Doc.Overlays.Any(clip=>clip.Id!=blurId&&clip.Kind=="blur"&&Math.Abs(clip.Start-1)<1e-7&&clip.Intensity==blur.Intensity));
    var spotlight=new OverlayClip{Kind="spotlight",Start=.3,End=.8,Dimming=.4};
    CommitParity(new Dictionary<string,object>(),draft=>draft.Overlays.Add(spotlight));
    verify(spotlight.Id,.5,()=>Math.Abs(Doc.Overlays.Single(clip=>clip.Id==spotlight.Id).End-.5)<1e-7&&
     Doc.Overlays.Any(clip=>clip.Id!=spotlight.Id&&clip.Kind=="spotlight"&&Math.Abs(clip.Start-.5)<1e-7&&clip.Dimming==.4));
    History(false);
    string stickerProject=Path.Combine(folder,"cut-tool-sticker.dogscwin");
    cutSticker.Save(stickerProject);
    var reopened=EditDocument.ReadProject(stickerProject);
    RequireMcp(reopened.Overlays.Count(clip=>clip.Kind=="sticker")==2,"cut-tool sticker halves survive Windows reopen");
    await Task.Run(()=>{
     string output=Path.Combine(folder,"cut-tool-sticker.mp4");
     StudioRenderer.Export(reopened,output,90,30,(_,message)=>{},CancellationToken.None);
     foreach(double time in new[]{.56,.64}){
      using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
      using(var frame=new System.Drawing.Bitmap(bytes)){
       var color=frame.GetPixel(frame.Width/2,frame.Height/2);
       RequireMcp(color.R>150&&color.G<70,"the cut-tool sticker renders on both sides of the edit");
      }
     }
    });
    var zoom=new Zoom{Start=.2,End=1,Scale=1.4,EnterDuration=.1,ExitDuration=.15};
    CommitParity(new Dictionary<string,object>(),draft=>draft.Zooms.Add(zoom));
    count=Doc.Zooms.Count;
    verify("ZoomCreationLane",.6,()=>Doc.Zooms.Count==count+1&&
     Math.Abs(Doc.Zooms.Single(item=>item.Id==zoom.Id).End-.6)<1e-7);
    History(false);
    RequireMcp(Save(),"save restored synthetic project before loading the next fixture");
   }finally{visualDragTestPosition=null;snap=priorSnap;SetTimelineCutTool(false);}
  }

  void VerifyZoomTrimShortcut(string folder){
   var first=new Zoom{Start=0,End=.3,ReturnAfterEnd=true,EnterDuration=.2,ExitDuration=.2,ExitProgressOffset=.3};
   var second=new Zoom{Start=.3,End=1.2,ReturnAfterEnd=true,EnterDuration=.3,ExitDuration=.2,EnterProgressOffset=.4};
   CommitParity(new Dictionary<string,object>(),draft=>{draft.Zooms.Clear();draft.Zooms.AddRange(new[]{first,second});});
   string before=Doc.Serialize();
   int depth=undo.Count;
   Action<System.Windows.Input.Key,double> trim=(key,time)=>{
    Seek(time);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(Window),0,key){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   };
   SelectZoomFromTimeline(second,null);
   trim(System.Windows.Input.Key.Q,.36);
   RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"Q in the near part of the return window keeps the joined edge");
   trim(System.Windows.Input.Key.Q,.47);
   var edited=Doc.Zooms.Single(item=>item.Id==second.Id);
   RequireMcp(undo.Count==depth+1&&Math.Abs(edited.Start-.5)<1e-8&&position==.5&&
    edited.EnterProgressOffset==0&&edited.PreferredEnterDuration==.3&&Doc.Zooms[selectedZoom].Id==second.Id,
    "Q moves to the legal return boundary, restarts entry and keeps the selection");
   History(false);
   SelectZoomFromTimeline(Doc.Zooms.Single(item=>item.Id==first.Id),null);
   trim(System.Windows.Input.Key.W,.1);
   edited=Doc.Zooms.Single(item=>item.Id==first.Id);
   RequireMcp(undo.Count==depth&&Math.Abs(edited.End-.3)<1e-8,
    "W keeps the joined edge when the return window cannot fit a minimum-length segment");
   SelectZoomFromTimeline(Doc.Zooms.Single(item=>item.Id==second.Id),null);
   trim(System.Windows.Input.Key.W,.78);
   string path=Path.Combine(folder,"zoom-qw.dogscwin");
   Doc.Save(path);
   var stored=EditDocument.ReadProject(path).Zooms.Single(item=>item.Id==second.Id);
   RequireMcp(undo.Count==depth+1&&Math.Abs(stored.End-47d/60)<1e-8&&stored.PreferredExitDuration==.2,
    "W seeks to the frame and preserves authored exit on reopen");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"zoom trim undo restores the original timing");
   History(false);
   RequireMcp(Save(),"restore the synthetic shared-row fixture");
  }

  internal async Task VerifyTimelineRulerViewport(string folder){
   string source=Path.Combine(folder,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=3:d=30 -c:v libx264 -pix_fmt yuv420p "+
    Media.Q(source),CancellationToken.None));
   await Load(source);
   var scroll=Find<System.Windows.Controls.ScrollViewer>("TimelineScroll");
   var zoom=Find<System.Windows.Controls.Slider>("TimelineScale");
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   zoom.Value=.5;
   RequireMcp(Math.Abs(timelineZoom-64)<1e-8,"the slider uses a logarithmic zoom range");
   zoom.Value=zoom.Maximum;
   RequireMcp(timelineZoom==4096,"the timeline reaches the Mac's full zoom range");
   Window.UpdateLayout();
   await Task.Delay(60);
   var clip=timeline.Children.OfType<System.Windows.Controls.Border>()
    .Single(item=>System.Windows.Controls.Canvas.GetTop(item)==34);
   Func<double[]> ticks=()=>timelineRuler.Children.OfType<System.Windows.Shapes.Line>().Select(line=>line.X1).ToArray();
   var beginning=ticks();
   RequireMcp(beginning.Length>0&&beginning[0]==0&&beginning.Last()<=2*scroll.ViewportWidth+1,
    "initial timeline installs only the buffered ruler ticks");
   var filmstrip=timelineFilmstrips.Single();
   Func<System.Windows.Controls.Image[]> images=()=>filmstrip.Host.Children.OfType<System.Windows.Controls.Image>().ToArray();
   var startImages=images();
   RequireMcp(startImages.Length>0&&ReferenceEquals(startImages[0].Source,filmstrip.Frames[0])&&
    System.Windows.Controls.Canvas.GetLeft(startImages.Last())<2*scroll.ViewportWidth,
    "first viewport materializes only nearby thumbnails");
   RequireMcp(scroll.ScrollableWidth>3*scroll.ViewportWidth,"fixture can scroll beyond the first buffered view");
   string before=Doc.Serialize();
   long revision=mcpRevision;
   scroll.ScrollToHorizontalOffset(scroll.ScrollableWidth*.75);
   Window.UpdateLayout();
   await Task.Delay(60);
   var later=ticks();
   RequireMcp(later.Length>0&&later[0]>beginning.Last()&&later[0]<scroll.HorizontalOffset&&
    later.Last()>scroll.HorizontalOffset+scroll.ViewportWidth,
    "horizontal scrolling prepares ruler ticks for the new visible source times");
   var laterImages=images();
   double lastTile=System.Windows.Controls.Canvas.GetLeft(laterImages.Last());
   int sourceFrame=(int)(lastTile/TimelineWidth*filmstrip.Frames.Count);
   RequireMcp(laterImages.Length>0&&laterImages.Length<=3*scroll.ViewportWidth/95+2&&
    System.Windows.Controls.Canvas.GetLeft(laterImages[0])>System.Windows.Controls.Canvas.GetLeft(startImages.Last())&&
    sourceFrame>0&&ReferenceEquals(laterImages.Last().Source,filmstrip.Frames[sourceFrame]),
    "scrolling replaces nearby tiles and samples the corresponding source");
   RequireMcp(timeline.Children.Contains(clip),"scrolling the viewport keeps the main visual instance");
   double viewportX=scroll.ViewportWidth*.4;
   double anchoredTime=(scroll.HorizontalOffset+viewportX)/TimelineWidth*Doc.Length;
   ZoomTimelineTo(2048,viewportX);
   await Task.Delay(60);
   double afterTime=(scroll.HorizontalOffset+viewportX)/TimelineWidth*Doc.Length;
   RequireMcp(Math.Abs(anchoredTime-afterTime)<1e-6,"zooming out at high magnification preserves the anchor time");
   RequireMcp(timelineRuler.Children.OfType<System.Windows.Shapes.Line>().All(line=>line.Y2==timeline.Height-8),
    "time ruler grid reaches all timeline rows");
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&
    mcpRevision==revision&&undo.Count==0,"scrolling the ruler keeps the main visual and project state");
  }

  internal async Task VerifyIndependentAudioWaveform(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),tone=Path.Combine(folder,"tone.wav");
   string project=Path.Combine(folder,"independent-waveform.dogscwin");
   var quiet=new AudioClip{Name="Silent head",Path=tone,Kind="effect",Start=.1,Duration=.35,SourceDuration=2};
   var active=new AudioClip{Name="Audible tail",Path=tone,Kind="effect",Start=.8,Duration=.8,SourceStart=.5,SourceDuration=2,PlaybackRate=1.5};
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i "+Media.Q("aevalsrc=0.7*sin(2*PI*880*t):s=8000:d=1.5")+
     " -af adelay=500 -c:a pcm_s16le "+Media.Q(tone),CancellationToken.None);
    var fixture=StudioMedia.Import(screen);
    fixture.AudioClips.AddRange(new[]{quiet,active});
    fixture.Validate();fixture.Save(project);
   });
   await Load(project);
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   Func<AudioClip,System.Windows.Shapes.Path> view=clip=>UI.Descendants<System.Windows.Shapes.Path>(timeline)
    .Single(item=>Equals(item.Tag,"audio-waveform:"+clip.Id));
   var silent=view(quiet).Data.Bounds;
   var audible=view(active).Data.Bounds;
   double px=TimelineWidth/Doc.Length;
   RequireMcp(!waveformView&&!HasRecordingWaveforms(Doc)&&timelineWaves.Count==2&&
    silent.Height==1&&audible.Height>11&&audible.Left<3&&Math.Abs(audible.Width-(active.Duration*px-11))<5,
    "independent waveforms reflect the selected silent or audible source slice and playback rate");
   var waveFiles=recordingFilms.Values.Where(film=>film.Wave!=null).ToArray();
   RequireMcp(waveFiles.Length==1&&waveFiles[0].Wave.Length==1200&&
    view(active).Opacity==.35&&!view(active).IsHitTestVisible,"two pieces share one source waveform beneath the title");
   string before=Doc.Serialize();
   CommitParity(new Dictionary<string,object>(),draft=>draft.AudioClips.Single(item=>item.Id==active.Id).IsMuted=true);
   RequireMcp(view(active).Data.Bounds==audible,"track mute preserves the source waveform underneath");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&view(active).Data.Bounds==audible,"undo retains the independent waveform and restores the project");
   await VerifyIndependentAudioWaveformViewport(folder,screen,tone);
  }

  async Task VerifyIndependentAudioWaveformViewport(string folder,string screen,string nearTone){
   string farTone=Path.Combine(folder,"far-tone.wav"),project=Path.Combine(folder,"waveform-viewport.dogscwin");
   string preference=Path.Combine(folder,"timeline-view.txt");
   var fixture=await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i "+Media.Q("aevalsrc=0.6*sin(2*PI*720*t):s=8000:d=0.5")+
     " -c:a pcm_s16le "+Media.Q(farTone),CancellationToken.None);
    var draft=StudioMedia.Import(screen);
    draft.AudioClips.Add(new AudioClip{Name="Near",Path=nearTone,Kind="effect",Start=0,Duration=.25,SourceStart=.5,SourceDuration=2});
    draft.AudioClips.Add(new AudioClip{Name="Far",Path=farTone,Kind="effect",Start=1.5,Duration=.25,SourceDuration=.5});
    draft.Validate();draft.Save(project);
    return draft;
   });
   var editor=new Studio(Path.Combine(folder,"memo.json"),preference);
   editor.Window.Show();
   try{
    var settings=Directory.CreateDirectory(Path.Combine(folder,"TimelineZoom"));
    File.WriteAllText(Path.Combine(settings.FullName,Guid.Parse(fixture.AssetWorkspaceId).ToString("N")+".txt"),"64");
    await editor.Load(project);
    for(int attempt=0;attempt<250&&editor.thumbnailJobs>0;attempt++)await Task.Delay(30);
    var near=editor.Doc.AudioClips.Single(item=>item.Name=="Near");
    var far=editor.Doc.AudioClips.Single(item=>item.Name=="Far");
    RequireMcp(editor.timelineZoom==64&&editor.recordingFilms[near.Path].Wave!=null&&!editor.recordingFilms.ContainsKey(far.Path),
     "opening in a zoomed viewport decodes the near source only");
    string before=editor.Doc.Serialize();
    var scroll=editor.Find<System.Windows.Controls.ScrollViewer>("TimelineScroll");
    scroll.ScrollToHorizontalOffset(far.Start/editor.Doc.Length*editor.TimelineWidth);
    editor.Window.UpdateLayout();
    await Task.Delay(60);
    for(int attempt=0;attempt<250&&editor.thumbnailJobs>0;attempt++)await Task.Delay(30);
    var shape=editor.timelineWaves.Single(item=>Equals(item.Path.Tag,"audio-waveform:"+far.Id)).Path;
    RequireMcp(editor.recordingFilms[far.Path].Wave!=null&&shape.Data.Bounds.Height>10&&
     SameProjectJson(editor.Doc.Serialize(),before)&&editor.undo.Count==0,
     "routed scroll loads and displays the far source without editing the project");
   }finally{editor.Window.Close();}
  }

  internal async Task VerifyTimelinePlayheadMenu(string folder){
   string source=Path.Combine(folder,"green.mp4"),tone=Path.Combine(folder,"tone.wav"),project=Path.Combine(folder,"menu.dogscwin");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x90:r=60:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000:duration=0.5 -c:a pcm_s16le "+Media.Q(tone),CancellationToken.None);
    var fixture=StudioMedia.Import(source);
    fixture.Style.Frame="none";fixture.Style.Padding=fixture.Style.Shadow=fixture.Style.Radius=0;
    fixture.AudioClips.Add(new AudioClip{Path=tone,Name="Tone",Kind="effect",Start=1.1,Duration=.5,SourceDuration=.5,Volume=1});
    fixture.Save(project);
   });
   await Load(project);
   string original=File.ReadAllText(project),snapshot=Doc.Serialize();
   long revision=mcpRevision;
   Func<string,System.Windows.Controls.MenuItem> command=tag=>BuildTimelineClipboardMenu(timeline,null,1.74)
    .Items.OfType<System.Windows.Controls.MenuItem>().Single(item=>Equals(item.Tag,tag));
   Action<string> click=tag=>{
    var item=command(tag);
    RequireMcp(item.IsEnabled,"enabled menu command "+tag);
    item.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   };
   try{
    Seek(0);
    RequireMcp(!command("SplitAtPlayhead").IsEnabled,"no split at leading boundary");
    SetTimelineTrackVisibility(TimelineOptionalTrack.Audio,false);
    SetTimelineTrackVisibility(TimelineOptionalTrack.Subtitles,false);
    click("ShowAllTimelineTracks");
    RequireMcp(timelineAudioTrackVisible&&timelineSubtitleTrackVisible&&timelineEffectsVisible&&ShowScreenTrack&&
     revision==mcpRevision&&undo.Count==0&&SameProjectJson(snapshot,Doc.Serialize()),"show all includes empty tracks without editing");
    Seek(.6);click("SplitAtPlayhead");
    RequireMcp(Doc.Cuts.Count==2&&Math.Abs(Doc.Cuts[0].Length-.6)<1e-6&&undo.Count==1,"split uses playhead instead of context coordinate");
    History(false);ShowProgramInspector();Seek(.6);
    click("SubtitleAtPlayhead");
    RequireMcp(Doc.Subtitles.Count==1&&Math.Abs(Doc.Subtitles[0].Start-.6)<1e-6&&undo.Count==1,"subtitle at playhead");
    Seek(.621);
    click("SplitAtPlayhead");
    RequireMcp(Doc.Subtitles.Count==2&&Math.Abs(Doc.Subtitles[0].End-(.6+1d/60))<1e-8&&
     Doc.Subtitles[0].End==Doc.Subtitles[1].Start&&ActiveSubtitle==Doc.Subtitles[1]&&undo.Count==2,
     "one-frame subtitle head at snapped time");
    History(false);History(false);ShowProgramInspector();
    SelectProjectSound(Doc.AudioClips.Single(),1.105);
    Seek(1.105);
    RequireMcp(!command("SplitAtPlayhead").IsEnabled,"audio split disabled at nearest boundary");
    Seek(1.121);
    click("SplitAtPlayhead");
    RequireMcp(Doc.AudioClips.Count==2&&Math.Abs(Doc.AudioClips[0].Duration-1d/60)<1e-8&&
     Math.Abs(Doc.AudioClips[1].SourceStart-1d/60)<1e-8&&undo.Count==1,"one-frame audio head advances source");
    string shortPath=Path.Combine(folder,"short.dogscwin");
    Doc.Save(shortPath);
    RequireMcp(EditDocument.ReadProject(shortPath).AudioClips.Count==2,"short audio halves survive reopen");
    History(false);ShowProgramInspector();Seek(1.25);
    string audioId=Doc.AudioClips.Single().Id;
    var clicked=BuildTimelineClipboardMenu(timeline,audioId,.25).Items.OfType<System.Windows.Controls.MenuItem>()
     .Single(item=>Equals(item.Tag,"SplitAtPlayhead"));
    RequireMcp(clicked.IsEnabled,"split clicked audio even when main track was active");
    clicked.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
    RequireMcp(Doc.AudioClips.Count==2&&Doc.Cuts.Count==1&&Math.Abs(Doc.AudioClips[1].Start-1.25)<1e-8&&undo.Count==1,
     "right click targets the addressed audio and keeps main track intact");
    History(false);ShowProgramInspector();Seek(.6);
    RequireMcp(!BuildTimelineClipboardMenu(timeline,audioId,1.25).Items.OfType<System.Windows.Controls.MenuItem>()
     .Single(item=>Equals(item.Tag,"SplitAtPlayhead")).IsEnabled,"outside the addressed clip no main-track fallback");
    click("BlackAtPlayhead");
    RequireMcp(Doc.Cuts.Count==3&&Doc.Cuts[1].Black&&Math.Abs(Doc.Length-4)<1e-6&&Math.Abs(Doc.AudioClips.Single().Start-3.1)<1e-6&&
     undo.Count==1,"two-second gap pushes later sound");
    string saved=Path.Combine(folder,"gap.dogscwin");
    Doc.Save(saved);
    var copy=EditDocument.ReadProject(saved);
    History(false);
    RequireMcp(undo.Count==0&&SameProjectJson(snapshot,Doc.Serialize())&&File.ReadAllText(project)==original,"undo restores original project");
    await Task.Run(()=>{
     string output=Path.Combine(folder,"gap.mp4");
     StudioRenderer.Export(copy,output,90,30,(_,message)=>{},CancellationToken.None);
     foreach(double time in new[]{.3,1.4,3.3}){
      using(var stream=new MemoryStream(StudioMedia.Frame(output,time,160)))
      using(var bitmap=new System.Drawing.Bitmap(stream)){
       var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
       RequireMcp(time==1.4?pixel.R+pixel.G+pixel.B<36:pixel.G>160,"black gap between green frames");
      }
     }
     var pcm=DecodeSystemAudio(output);
     RequireMcp(SystemTone(pcm,1.3,880,.08)<.001&&SystemTone(pcm,3.3,880,.08)>.007,"tone starts after gap");
    });
   }finally{dirty=false;}
  }

  internal async Task VerifyZoomTrackVisibility(string folder){
   string media=Path.Combine(folder,"screen.mp4"),project=Path.Combine(folder,"track-visibility.dogscwin");
   string tone=Path.Combine(folder,"tone.wav");
   string preference=Path.Combine(folder,"view.txt");
   var tracks=await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i testsrc2=s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(media),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=880:sample_rate=48000:duration=1 -c:a pcm_s16le "+
     Media.Q(tone),CancellationToken.None);
    var fixture=StudioMedia.Import(media);
    fixture.Zooms.Add(new Zoom{Start=.2,End=1.3,Scale=1.7});
    var motion=new ScreenMotionClip{Start=.4,End=1.2,Transition=.05,Return=.05};
    fixture.ScreenMotions.Add(motion);
    fixture.VideoClips.Add(new VideoClip{Path=media,Name="Synthetic camera",IsCamera=true,FollowsRecording=true,
     SourceWidth=160,SourceHeight=90,SourceDuration=2,Duration=2,X=.15,Y=.8,Width=.25});
    var camera=new CameraMove{Start=.2,End=1.3,Enter=.1,Exit=.1,X=.25,Y=.75,Width=.3};
    fixture.CameraMoves.Add(camera);
    var sound=new AudioClip{Name="Audio lane tone",Path=tone,Kind="effect",Start=.3,Duration=1,Volume=1,SourceDuration=1};
    fixture.AudioClips.Add(sound);
    var caption=new SubtitleCue{Text="Caption stays in the video",Start=.4,End=1.3};
    fixture.Subtitles.Add(caption);
    var video=new VideoClip{Path=media,Name="Layer",SourceWidth=160,SourceHeight=90,SourceDuration=2,Duration=1,Width=.2};
    fixture.VideoClips.Add(video);
    string png=Path.Combine(folder,"layer.png");
    using(var bitmap=new System.Drawing.Bitmap(12,12)){
     using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.Clear(System.Drawing.Color.Red);
     bitmap.Save(png,System.Drawing.Imaging.ImageFormat.Png);
    }
    var sticker=OverlayClip.Image(png,.1,1.2);
    var blur=new OverlayClip{Kind="blur",Start=.2,End=1.2,Intensity=.8};
    var focus=new OverlayClip{Kind="spotlight",Start=.3,End=1.3,Dimming=.5};
    fixture.Overlays.AddRange(new[]{sticker,blur,focus});
    var html=new HtmlMotionClip{Name="Layer HTML",Html="<!doctype html><body style='background:lime'></body>",Start=1.4,Duration=.3,SourceDuration=.3,Width=.15};
    fixture.MotionClips.Add(html);
    fixture.Validate();fixture.Save(project);
    return new{Video=video.Id,Sticker=sticker.Id,Html=html.Id,Blur=blur.Id,Focus=focus.Id,Cam=fixture.VideoClips[0].Id,Screen=motion.Id,Camera=camera.Id,Audio=sound.Id,Caption="subtitle:"+caption.Id};
   });
   string original=File.ReadAllText(project);
   var editor=new Studio(Path.Combine(folder,"memo.json"),preference);
   editor.Window.Show();
   try{
    await editor.Load(project);
    editor.Seek(.8);
    for(int attempt=0;attempt<250&&(editor.rendering||editor.thumbnailJobs>0);attempt++)await Task.Delay(30);
    Func<byte[]> previewPixels=()=>{
     var bitmap=new System.Windows.Media.Imaging.FormatConvertedBitmap(
      (System.Windows.Media.Imaging.BitmapSource)editor.preview.Source,System.Windows.Media.PixelFormats.Bgra32,null,0);
     int stride=bitmap.PixelWidth*4;
     var pixels=new byte[stride*bitmap.PixelHeight];bitmap.CopyPixels(pixels,stride,0);return pixels;
    };
    Func<bool> zoomRow=()=>editor.timeline.Children.OfType<System.Windows.Controls.Border>()
     .Any(item=>System.Windows.Controls.Canvas.GetTop(item)==110);
    Func<double> motionRow=()=>System.Windows.Controls.Canvas.GetTop(editor.timeline.Children
     .OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,tracks.Screen)));
    Func<string,bool> hasTrack=id=>editor.timeline.Children.OfType<System.Windows.FrameworkElement>()
     .Any(item=>Equals(item.Tag,id));
    Action<string,bool> toggle=(track,visible)=>{
     var button=editor.LabelHeaderButton("timeline-track-manager");
     button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(button.ContextMenu.IsOpen,"track manager opens from a routed button click");
     var menuItem=button.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>()
      .Single(row=>Equals(row.Tag,"timeline-track-"+track));
     RequireMcp(menuItem.IsEnabled&&menuItem.IsChecked==visible,"menu checks the active visibility state");
     menuItem.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
     button.ContextMenu.IsOpen=false;
    };
    Func<double> labelWidth=()=>((System.Windows.Controls.Grid)editor.Find<System.Windows.Controls.StackPanel>("TimelineLabels").Parent).ColumnDefinitions[0].ActualWidth;
    Action toggleLabels=()=>editor.LabelHeaderButton("toggle-track-labels")
     .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    editor.Window.UpdateLayout();
    RequireMcp(labelWidth()>=123&&labelWidth()<=141,"responsive label width");
    long labelRevision=editor.mcpRevision;
    double labelHeight=editor.timeline.Height;
    toggleLabels();
    editor.Window.UpdateLayout();
    RequireMcp(Math.Abs(labelWidth()-52)<1&&editor.LabelHeaderButton("timeline-track-manager")==null&&
     editor.timeline.Height==labelHeight&&hasTrack(tracks.Video)&&editor.mcpRevision==labelRevision&&editor.undo.Count==0,
     "collapsed labels preserve rows and revision");
    await editor.Load(project);
    editor.Window.UpdateLayout();
    RequireMcp(Math.Abs(labelWidth()-52)<1&&editor.timelineLabelsCollapsed,"collapsed labels persist after reopen");
    toggleLabels();
    editor.Window.UpdateLayout();
    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    editor.Seek(.8);
    await editor.PreviewNow();
    var rows=editor.LabelHeaderButton("timeline-track-manager").ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>().ToArray();
    RequireMcp(rows.Select(row=>row.Tag.ToString()).SequenceEqual(new[]{"zoom","screen","camera","effects","subtitles","layers","audio","all"}
     .Select(key=>"timeline-track-"+key))&&rows[3].Header.ToString().EndsWith("  2")&&rows[5].Header.ToString().EndsWith("  3"),
     "menu counts independent visual items and effects in source order");
    RequireMcp(zoomRow()&&!hasTrack(tracks.Screen)&&!hasTrack(tracks.Camera)&&!hasTrack(tracks.Blur)&&
     hasTrack(tracks.Audio)&&hasTrack(tracks.Caption)&&hasTrack(tracks.Video),"first open separates zoom from post lanes");
    toggle("all",false);
    Action<string> fold=key=>editor.Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children
     .OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"group-"+key))
     .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    Func<string,System.Windows.Controls.Canvas> bands=key=>editor.timeline.Children.OfType<System.Windows.Controls.Canvas>()
     .Single(item=>Equals(item.Tag,"bands-"+key));
    RequireMcp(zoomRow()&&motionRow()==156&&!hasTrack(tracks.Focus)&&bands("effects").Children.Count==2,
     "show all respects initial folded effects with two bands");
    fold("effects");
    long revision=editor.mcpRevision;
    string before=editor.Doc.Serialize();
    byte[] shownPixels=previewPixels();
    foreach(var pair in new[]{Tuple.Create(TimelineOptionalTrack.Zoom,"zoom"),Tuple.Create(TimelineOptionalTrack.ScreenMotion,"screen"),
     Tuple.Create(TimelineOptionalTrack.CameraMotion,"camera")}){
     var labels=editor.Find<System.Windows.Controls.StackPanel>("TimelineLabels");
     var button=labels.Children.OfType<System.Windows.Controls.Border>().Select(b=>b.Child).OfType<System.Windows.Controls.Grid>()
      .SelectMany(grid=>grid.Children.OfType<System.Windows.Controls.Button>()).Single(b=>Equals(b.Tag,"hide-"+pair.Item1));
     var panel=(System.Windows.Controls.Grid)button.Parent;
     var count=panel.Children.OfType<System.Windows.Controls.TextBlock>().Last();
     var label=(System.Windows.Controls.Border)panel.Parent;
     label.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
      RoutedEvent=System.Windows.UIElement.MouseEnterEvent});
     RequireMcp(button.Visibility==System.Windows.Visibility.Visible&&count.Visibility==System.Windows.Visibility.Hidden&&count.Text=="1",
      "hover replaces the clip count with hide action");
     button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(editor.mcpRevision==revision&&editor.undo.Count==0&&SameProjectJson(before,editor.Doc.Serialize()),
      "label action only affects presentation");
     toggle(pair.Item2,false);
    }
    double fullHeight=editor.timeline.Height;
    Func<bool> mixed=()=>hasTrack(tracks.Video)&&hasTrack(tracks.Sticker)&&hasTrack(tracks.Html)&&
     editor.projectVisualDropRows.Count==3&&editor.projectVisualDropRows.All(row=>
      row.Value.Item2-row.Value.Item1==40&&editor.FindVisualRowDrop(0,row.Value.Item1+20).Lane==row.Key);
    RequireMcp(mixed()&&hasTrack(tracks.Blur)&&hasTrack(tracks.Focus),"mixed visual and effect rows");
    toggle("layers",true);
    RequireMcp(!hasTrack(tracks.Video)&&!hasTrack(tracks.Sticker)&&!hasTrack(tracks.Html)&&hasTrack(tracks.Cam)&&
     editor.timeline.Height==fullHeight-152&&editor.FindVisualRowDrop(0,300)==null,"hidden layers release drop targets");
    editor.activeLibraryDrag=ProjectMediaDragFormat;
    try{editor.DrawTimeline();RequireMcp(mixed(),"drag exposes hidden rows");}
    finally{editor.activeLibraryDrag=null;editor.DrawTimeline();}
    toggle("effects",true);
    RequireMcp(!hasTrack(tracks.Blur)&&!hasTrack(tracks.Focus)&&editor.timeline.Height==fullHeight-264,"effect rows compact");
    toggle("layers",false);
    RequireMcp(mixed()&&editor.timeline.Height==fullHeight-112,"drop targets follow compacted rows");
    toggle("layers",true);
    toggle("zoom",true);
    RequireMcp(!zoomRow()&&motionRow()==108&&!editor.timelineZoomTrackVisible&&editor.mcpRevision==revision&&
     editor.undo.Count==0&&!editor.dirty&&SameProjectJson(editor.Doc.Serialize(),before),
     "hiding zoom compacts adjacent rows without changing project history");
    toggle("screen",true);
    RequireMcp(!hasTrack(tracks.Screen)&&hasTrack(tracks.Camera),"hiding screen motion leaves camera motion available");
    toggle("camera",true);
    RequireMcp(!hasTrack(tracks.Camera)&&editor.mcpRevision==revision&&SameProjectJson(editor.Doc.Serialize(),before),
     "hiding camera motion preserves the authored project and its history");
    toggle("audio",true);
    RequireMcp(!hasTrack(tracks.Audio)&&hasTrack(tracks.Caption),"audio hiding leaves the subtitle row visible");
    toggle("subtitles",true);
    RequireMcp(!hasTrack(tracks.Caption)&&editor.mcpRevision==revision&&editor.undo.Count==0&&
     SameProjectJson(editor.Doc.Serialize(),before),"hiding subtitle rows is also presentation only");
    await editor.PreviewNow();
    RequireMcp(previewPixels().SequenceEqual(shownPixels),"hiding the row preserves the actual zoomed preview");
    var hidden=EditDocument.Deserialize(editor.Doc.Serialize());
    await Task.Run(()=>{
     string shownOutput=Path.Combine(folder,"shown.mp4"),hiddenOutput=Path.Combine(folder,"hidden.mp4");
     StudioRenderer.Export(EditDocument.Deserialize(before),shownOutput,90,30,(_,message)=>{},CancellationToken.None);
     StudioRenderer.Export(hidden,hiddenOutput,90,30,(_,message)=>{},CancellationToken.None);
     RequireMcp(StudioMedia.Frame(shownOutput,.8,160).SequenceEqual(StudioMedia.Frame(hiddenOutput,.8,160)),
      "effects and captions remain in the exported MP4 while the rows are hidden");
     var shownPcm=DecodeSystemAudio(shownOutput);
     var hiddenPcm=DecodeSystemAudio(hiddenOutput);
     RequireMcp(shownPcm.SequenceEqual(hiddenPcm)&&SystemTone(hiddenPcm,.8,880,.08)>.007,
      "hiding the audio row leaves the tone unchanged in the MP4");
    });
    var second=EditDocument.Deserialize(before);
    second.AssetWorkspaceId=Guid.NewGuid().ToString("N");
    second.Overlays.Add(OverlayClip.Image(Path.Combine(folder,"layer.png"),.25,.75));
    string secondPath=Path.Combine(folder,"four-layers.dogscwin");
    second.Save(secondPath);
    await editor.Load(secondPath);
    RequireMcp(zoomRow()&&!hasTrack(tracks.Audio)&&!hasTrack(tracks.Caption)&&!hasTrack(tracks.Html)&&
     editor.projectVisualDropRows.Count==0,"post lanes shared across projects while zoom resets");
    toggle("layers",false);
    var more=editor.timeline.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"timeline-more-layers"));
    double moreTop=System.Windows.Controls.Canvas.GetTop(more);
    string collapsed=editor.Doc.Serialize();
    long collapsedRevision=editor.mcpRevision;
    RequireMcp(editor.projectVisualDropRows.Count==3&&!hasTrack(tracks.Video)&&editor.FindVisualRowDrop(0,moreTop+5)==null,
     "front three lanes only and no drop on expansion button");
    more.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    RequireMcp(editor.projectVisualDropRows.Count==4&&hasTrack(tracks.Video)&&editor.FindVisualRowDrop(0,moreTop+5).Lane=="v:"+tracks.Video&&
     editor.mcpRevision==collapsedRevision&&editor.undo.Count==0&&SameProjectJson(collapsed,editor.Doc.Serialize()),
     "expanding fourth layer restores its target without editing");
    fold("layers");
    RequireMcp(bands("layers").Children.Count==4&&editor.projectVisualDropRows.Count==0&&!hasTrack(tracks.Video),
     "folded four-layer group has occupancy without drop rows");
    await editor.Load(secondPath);
    RequireMcp(bands("layers").Children.Count==4&&editor.projectVisualDropRows.Count==0,"group fold persists on reopen");
    bands("layers").RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.MouseLeftButtonUpEvent});
    RequireMcp(editor.projectVisualDropRows.Count==3&&editor.hasMoreVisualLayers,"band click restores three-layer limit");
    toggle("layers",true);
    await editor.Load(project);
    RequireMcp(!editor.timelineZoomTrackVisible&&!zoomRow()&&!hasTrack(tracks.Screen)&&!hasTrack(tracks.Camera)&&
     !hasTrack(tracks.Audio)&&!hasTrack(tracks.Caption)&&!hasTrack(tracks.Video)&&!hasTrack(tracks.Blur),"project reload restores the seven hidden track preferences");
    var linked=new HtmlMotionClip{MainId=editor.Doc.Cuts[0].Id,Name="Main HTML",Html=editor.Doc.MotionClips[0].Html,Duration=2,SourceDuration=2};
    editor.Doc.MotionClips.Add(linked);
    editor.DrawTimeline();
    RequireMcp(hasTrack(linked.Id)&&hasTrack(tracks.Cam)&&!hasTrack(tracks.Html),"main HTML and camera remain outside mixed layers");
    editor.Doc.MotionClips.Remove(linked);
    editor.DrawTimeline();
    toggle("all",false);
    RequireMcp(zoomRow()&&motionRow()==156&&hasTrack(tracks.Camera)&&hasTrack(tracks.Audio)&&hasTrack(tracks.Caption)&&
     mixed()&&hasTrack(tracks.Blur)&&hasTrack(tracks.Focus)&&editor.timeline.Height==fullHeight&&File.ReadAllText(project)==original,"show all restores the seven rows without rewriting the project file");
    Func<TimelineOptionalTrack,System.Windows.Controls.MenuItem> clearItem=track=>
     editor.Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children.OfType<System.Windows.FrameworkElement>()
      .Where(row=>row.ContextMenu!=null).SelectMany(row=>row.ContextMenu.Items.OfType<System.Windows.Controls.MenuItem>())
      .FirstOrDefault(item=>Equals(item.Tag,"clear-track-"+track));
    foreach(var track in new[]{TimelineOptionalTrack.Effects,TimelineOptionalTrack.Zoom,TimelineOptionalTrack.ScreenMotion,
     TimelineOptionalTrack.CameraMotion,TimelineOptionalTrack.Subtitles}){
     var item=clearItem(track);
     int depth=editor.undo.Count;
     long current=editor.mcpRevision;
     string snapshot=editor.Doc.Serialize();
     RequireMcp(item!=null&&item.IsEnabled,"available clear command "+track);
     editor.primaryClipboardExtras.Add(tracks.Video);
     item.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
     var empty=clearItem(track);
     RequireMcp((empty==null||!empty.IsEnabled)&&editor.undo.Count==depth+1&&editor.mcpRevision==current+1&&
      editor.primaryClipboardExtras.Count==0&&mixed()&&hasTrack(tracks.Audio)&&hasTrack(tracks.Cam),"clear one track "+track);
     var expected=EditDocument.Deserialize(snapshot);
     switch(track){
      case TimelineOptionalTrack.Effects:expected.Overlays.RemoveAll(o=>o.Kind!="sticker");break;
      case TimelineOptionalTrack.Zoom:expected.Zooms.Clear();break;
      case TimelineOptionalTrack.ScreenMotion:expected.ScreenMotions.Clear();break;
      case TimelineOptionalTrack.CameraMotion:expected.CameraMoves.Clear();break;
      case TimelineOptionalTrack.Subtitles:expected.Subtitles.Clear();break;
     }
     RequireMcp(SameProjectJson(expected.Serialize(),editor.Doc.Serialize()),"other data preserved by "+track);
     if(track==TimelineOptionalTrack.Effects){
      string cleared=Path.Combine(folder,"cleared.dogscwin");
      editor.Doc.Save(cleared);
      var copy=EditDocument.ReadProject(cleared);
      RequireMcp(copy.Overlays.Count==1&&copy.Overlays[0].Kind=="sticker","cleared effects survive reopen");
      await Task.Run(()=>{
       string output=Path.Combine(folder,"cleared.mp4");
       StudioRenderer.Export(copy,output,90,30,(_,message)=>{},CancellationToken.None);
       RequireMcp(!StudioMedia.Frame(output,.8,160).SequenceEqual(StudioMedia.Frame(Path.Combine(folder,"shown.mp4"),.8,160))&&
        DecodeSystemAudio(output).SequenceEqual(DecodeSystemAudio(Path.Combine(folder,"shown.mp4"))),"clearing effects changes MP4 picture only");
      });
     }
     editor.History(false);
     RequireMcp(SameProjectJson(snapshot,editor.Doc.Serialize())&&editor.undo.Count==depth,"undo clear "+track);
     item.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
     RequireMcp(editor.undo.Count==depth,"stale track menu cannot delete again");
    }
    fold("effects");fold("layers");
    toggle("effects",true);
    toggle("layers",true);
    toggle("audio",true);
    int history=editor.undo.Count;
    editor.AddEffect("spotlight",null);
    RequireMcp(hasTrack(tracks.Focus)&&!hasTrack(tracks.Video)&&editor.undo.Count==history+1,"add spotlight reveals only effects");
    editor.AddEffect("sticker",Path.Combine(folder,"layer.png"));
    RequireMcp(editor.projectVisualDropRows.Count==4&&hasTrack(tracks.Video)&&editor.undo.Count==history+2,"new sticker reveals layers");
    editor.timelineEffectClipboard=EditDocument.Serializer().Serialize(new TimelineEffectCopy{
     Audio=new AudioClip{Path=tone,Name="Paste",SourceDuration=1,Duration=.2,Kind="effect"}});
    await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    RequireMcp(editor.PasteTimelineEffect(false,1.6),"audio paste accepted after menu closes");
    RequireMcp(hasTrack(tracks.Audio)&&editor.Doc.AudioClips.Count==2,"audio paste reveals track");
    RequireMcp(editor.undo.Count==history+3,"audio paste adds one undo");
    editor.History(false);
    RequireMcp(editor.Doc.AudioClips.Count==1&&hasTrack(tracks.Audio),"undo keeps revealed audio preference");
   }finally{editor.dirty=false;editor.Window.Close();}
  }

  internal async Task VerifyTimelineZoomPreference(string folder){
   string media=Path.Combine(folder,"screen.mp4");
   string first=Path.Combine(folder,"first.dogscwin"),second=Path.Combine(folder,"second.dogscwin");
   string renamed=Path.Combine(folder,"renamed.dogscwin"),preference=Path.Combine(folder,"view.txt");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(media),CancellationToken.None);
    StudioMedia.Import(media).Save(first);
    StudioMedia.Import(media).Save(second);
   });
   string firstJson=File.ReadAllText(first),secondJson=File.ReadAllText(second);
   var editor=new Studio(Path.Combine(folder,"memo.json"),preference);
   editor.Window.Show();
   try{
    var zoom=editor.Find<System.Windows.Controls.Slider>("TimelineScale");
    var plus=editor.Find<System.Windows.Controls.Button>("ZoomIn");
    Action zoomIn=()=>plus.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    await editor.Load(first);
    long revision=editor.mcpRevision;
    zoomIn();
    RequireMcp(editor.timelineZoom==1.5&&Math.Abs(Math.Pow(4096,zoom.Value)-1.5)<1e-8&&
     editor.mcpRevision==revision&&editor.undo.Count==0&&!editor.dirty,
     "routed zoom click affects timeline presentation only");
    await editor.Load(second);
    RequireMcp(zoom.Value==0&&editor.timelineZoom==1,"a different project starts at its own default zoom");
    zoomIn();zoomIn();
    RequireMcp(editor.timelineZoom==2.25,"the second project chooses a different zoom");
   }finally{editor.Window.Close();}
   File.Move(first,renamed);
   var restored=new Studio(Path.Combine(folder,"memo.json"),preference);
   restored.Window.Show();
   try{
    await restored.Load(renamed);
    RequireMcp(restored.timelineZoom==1.5,"renaming the project preserves its saved zoom");
    await restored.Load(second);
    RequireMcp(restored.timelineZoom==2.25&&File.ReadAllText(renamed)==firstJson&&File.ReadAllText(second)==secondJson,
     "both projects restore their own zoom and retain their saved bytes");
   }finally{restored.Window.Close();}
  }

  internal async Task VerifyWaveformDiskCache(string folder){
   string media=Path.Combine(folder,"recording.mp4");
   string project=Path.Combine(folder,"recording.dogscwin");
   string screen=Path.Combine(folder,"video-only.mp4");
   string cache=Path.Combine(folder,"waveforms");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 "+
     "-f lavfi -i sine=frequency=720:sample_rate=48000:duration=1 -c:v libx264 -pix_fmt yuv420p -c:a aac "+
     Media.Q(media),CancellationToken.None);
    StudioMedia.Import(media).Save(project);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+
     Media.Q(screen),CancellationToken.None);
   });
   string original=File.ReadAllText(project);
   Func<string,int,Task<double>> open=async (file,sampleCount)=>{
    var editor=new Studio(Path.Combine(folder,"memo.json"),null,cache);
    editor.Window.Show();
    try{
     await editor.Load(file);
     var button=editor.Find<System.Windows.Controls.Button>("Waveforms");
     button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     for(int attempt=0;attempt<250&&editor.thumbnailJobs>0;attempt++)await Task.Delay(30);
     var wave=editor.recordingFilms.Values.Single(film=>film.Wave!=null).Wave;
     var viewport=editor.timelineWaves.Single();
     var rendered=viewport.Path.Data.Bounds;
     double peak=wave.Max();
     RequireMcp(wave.Length==sampleCount&&rendered.IsEmpty==(peak==0),
      "a loaded project draws the expected sample density and omits silent geometry");
     return rendered.IsEmpty?0:rendered.Height/(2*viewport.Amplitude);
    }finally{editor.Window.Close();}
   };
   await open(project,1024);
   string cachedFile=Directory.GetFiles(cache,"wave-v4-*.bin").Single();
   var old=DateTime.UtcNow.AddDays(-7);
   File.SetLastWriteTimeUtc(cachedFile,old);
   var version=RecordingWaveVersion(cachedFile);
   await open(project,1024);
   var reused=RecordingWaveVersion(cachedFile);
   RequireMcp(reused.Item4==version.Item4&&reused.Item2>version.Item2&&reused.Item1==version.Item1,
    "the second editor reuses the existing cache and marks it recently used");
   File.WriteAllText(cachedFile,"corrupt");
   for(int n=0;n<24;n++){
    string stale=Path.Combine(cache,"wave-v4-"+n.ToString("X64")+".bin");
    File.WriteAllText(stale,"stale");
    File.SetLastWriteTimeUtc(stale,old);
   }
   await open(project,1024);
   RequireMcp(new FileInfo(cachedFile).Length==1024*sizeof(double)&&Directory.GetFiles(cache,"wave-v4-*.bin").Length==24&&
    File.ReadAllText(project)==original,"a corrupt cache regenerates and the cache retains at most 24 entries");
   foreach(int seconds in new[]{8,180}){
    string tone=Path.Combine(folder,"tone-"+seconds+".wav"),longProject=Path.Combine(folder,"recording-"+seconds+".dogscwin");
    await Task.Run(()=>{
     string signal=seconds==8?"0.18*sin(2*PI*880*t)|-0.18*sin(2*PI*880*t)":"0.005*sin(2*PI*880*t)";
     StudioMedia.Run("-v error -n -f lavfi -i "+Media.Q("aevalsrc="+signal+":s=8000:d="+seconds)+
      " -c:a pcm_s16le "+Media.Q(tone),CancellationToken.None);
     var fixture=StudioMedia.Import(screen);
     var asset=new RecordingAsset{Name="Recorded microphone",Source=CreateRecordingCut(fixture),
      Microphone=new RecordingMicrophone{Path=tone,SourceDuration=seconds}};
     var cut=asset.Source.CopyRange(0,fixture.Length);
     cut.RecordingAssetId=asset.Id;fixture.Recordings.Add(asset);fixture.Cuts[0]=cut;
     fixture.Validate();fixture.Save(longProject);
    });
    double peak=await open(longProject,seconds==8?1920:36000);
    RequireMcp(seconds==8?peak>.7:peak==0,"anti-phase stereo retains its peaks and the noise floor suppresses low-level PCM");
   }
  }

  internal async Task VerifyWaveformPreference(string folder){
   string media=Path.Combine(folder,"recording.mp4");
   string project=Path.Combine(folder,"recording.dogscwin");
   string preference=Path.Combine(folder,"view.txt");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 "+
     "-f lavfi -i sine=frequency=720:sample_rate=48000:duration=1 -c:v libx264 -pix_fmt yuv420p -c:a aac "+
     Media.Q(media),CancellationToken.None);
    StudioMedia.Import(media).Save(project);
   });
   string original=File.ReadAllText(project);
   foreach(bool selectWaveform in new[]{true,false}){
    var editor=new Studio(Path.Combine(folder,"memo.json"),preference);
    editor.Window.Show();
    try{
     RequireMcp(editor.waveformView!=selectWaveform,"a new editor restores the saved timeline view");
     await editor.Load(project);
     RequireMcp(editor.waveformView!=selectWaveform,"loading a project retains the preferred view");
     long revision=editor.mcpRevision;
     var button=editor.Find<System.Windows.Controls.Button>(selectWaveform?"Waveforms":"TimelineView");
     RequireMcp(button.IsEnabled,"preferred view can be changed from the visible toolbar");
     button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
     RequireMcp(editor.waveformView==selectWaveform&&editor.mcpRevision==revision&&editor.undo.Count==0&&!editor.dirty,
      "switching the view persists only a user preference");
    }finally{editor.Window.Close();}
   }
   var restored=new Studio(Path.Combine(folder,"memo.json"),preference);
   try{RequireMcp(!restored.waveformView&&File.ReadAllText(project)==original,"filmstrip preference survives a second restart");}
   finally{restored.Window.Close();}
  }

  internal async Task VerifyPrimaryWaveform(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),tone=Path.Combine(folder,"tone.wav"),system=Path.Combine(folder,"system.wav");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=1420:sample_rate=48000:duration=0.5 -c:a pcm_s16le "+Media.Q(tone),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=720:sample_rate=48000:duration=0.5 -c:a pcm_s16le "+Media.Q(system),CancellationToken.None);
   });
   var fixture=StudioMedia.Import(screen);
   fixture.Style.Frame="none";fixture.Style.Padding=0;
   var sound=new AudioClip{Name="HTML tone",Path=tone,Kind="effect",Duration=.5,SourceDuration=.5,Volume=1};
   var motion=new HtmlMotionClip{Name="HTML waveform",Html="<!doctype html><style>body{margin:0;background:blue}</style>",
    Duration=.5,SourceDuration=.5,AudioId=sound.Id};
   fixture.AudioClips.Add(sound);fixture.MotionClips.Add(motion);
   PromoteMotionLayer(fixture,motion.Id,fixture.Length);
   var cut=fixture.Cuts.Single(item=>item.Id==motion.MainId);
   cut.Start=.125;cut.Speed=2;
   ProjectMotion.SyncSoundtracks(fixture);
   string project=Path.Combine(folder,"main-motion-waveform.dogscwin");
   fixture.Validate();fixture.Save(project);
   await Load(project);
   var button=Find<System.Windows.Controls.Button>("Waveforms");
   RequireMcp(!Doc.Audio&&button.IsEnabled,"main HTML soundtrack alone enables the waveform button");
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   Func<System.Windows.Shapes.Path> waveform=()=>UI.Descendants<System.Windows.Shapes.Path>(timeline)
    .Single(item=>Equals(item.Tag,"primary-waveform"));
   var compact=waveform().Data.Bounds;
   button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   var expanded=waveform().Data.Bounds;
   RequireMcp(expanded.Left<=1&&Math.Abs(expanded.Width-TimelineWidth/Doc.Length*.1875)<8&&
    Math.Abs(expanded.Height/compact.Height-.30/(.26*.38))<.0001&&
    Math.Abs(expanded.Y+expanded.Height*.5-29)<.0001,
    "trimmed 2x HTML audio occupies one waveform with the Mac compact and expanded heights");
   string before=Doc.Serialize();
   CommitParity(new Dictionary<string,object>(),draft=>draft.AudioClips.Single().IsMuted=true);
   RequireMcp(waveform().Data.Bounds.IsEmpty,"muted HTML soundtrack has no visible amplitude");
   History(false);
   RequireMcp(waveform().Data.Bounds==expanded,"one undo restores waveform amplitude");
   RequireMcpState(Doc.Serialize(),before,folder,"main-motion-waveform-undo");
   RequireMcp(Save(),"save HTML soundtrack fixture");
   await Load(project);
   RequireMcp(button.IsEnabled,"waveform button remains available after reopening");
   string output=Path.Combine(folder,"main-motion-waveform.mp4");
   var reopened=Doc;
   await Task.Run(()=>{
    StudioRenderer.Export(reopened,output,90,30,(_,message)=>{},CancellationToken.None);
    byte[] pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,.7,1420,.08)<.003&&SystemTone(pcm,1.1,1420,.08)>.007,"only the HTML slice contains the tone");
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,1.1,160)))
    using(var frame=new System.Drawing.Bitmap(bytes)){
     var color=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(color.B>150&&color.R<60,"HTML frame appears beside its soundtrack in the MP4");
    }
   });
   await VerifyRecordingWaveformBands(folder,screen,system,tone);
  }

  async Task VerifyRecordingWaveformBands(string folder,string source,string system,string microphone){
   var fixture=StudioMedia.Import(source);
   var asset=new RecordingAsset{Name="Separated waveform take",Source=CreateRecordingCut(fixture),
    Microphone=new RecordingMicrophone{Path=microphone,Offset=.25,Trim=.05,SourceDuration=.5}};
   asset.SystemAudio.Add(new AudioClip{Name="System",Path=system,Kind="effect",Duration=2,SourceDuration=.5,FollowsRecording=true});
   fixture.Recordings.Add(asset);
   var cut=asset.Source.CopyRange(.1,1);
   cut.RecordingAssetId=asset.Id;cut.Speed=2;
   fixture.Cuts[0]=cut;
   string project=Path.Combine(folder,"recording-waveforms.dogscwin");
   fixture.Validate();fixture.Save(project);
   RequireMcp(Save(),"save preceding synthetic project");
   await Load(project);
   var button=Find<System.Windows.Controls.Button>("Waveforms");
   RequireMcp(!Doc.Audio&&button.IsEnabled,"separate recording sounds enable waveform mode");
   string before=Doc.Serialize();
   button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   Func<System.Windows.Shapes.Path> merged=()=>UI.Descendants<System.Windows.Shapes.Path>(timeline)
    .Single(item=>Equals(item.Tag,"primary-waveform"));
   double px=TimelineWidth/Doc.Length;
   var both=merged().Data.Bounds;
   RequireMcp(waveformView&&both.Left<=1&&Math.Abs(both.Right-.3*px)<2,
    "one envelope spans from system audio start to sped-up microphone end");
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&undo.Count==0,"waveform view only changes presentation");
   CommitParity(new Dictionary<string,object>(),draft=>draft.Style.IsSystemMuted=true);
   var micOnly=merged().Data.Bounds;
   RequireMcp(Math.Abs(micOnly.Left-.075*px)<2&&micOnly.Right==both.Right,"muted system audio leaves only the delayed mic");
   History(false);
   CommitParity(new Dictionary<string,object>(),draft=>draft.Cuts[0].AudioOverride=new SegmentAudioMix{IsMicrophoneMuted=true});
   var systemOnly=merged().Data.Bounds;
   RequireMcp(systemOnly.Left==both.Left&&Math.Abs(systemOnly.Right-.2*px)<2&&
    Math.Abs(both.Height-Math.Max(systemOnly.Height,micOnly.Height))<1e-8,"overlapping channels use maximum amplitude");
   History(false);
   CommitParity(new Dictionary<string,object>(),draft=>{
    draft.Style.IsSystemMuted=true;
    draft.Cuts[0].AudioOverride=new SegmentAudioMix{MicrophoneVolume=.25};
   });
   double expectedHeight=micOnly.Height*.25/Doc.Style.RecordingGain;
   double actualHeight=merged().Data.Bounds.Height;
   RequireMcp(Math.Abs(actualHeight-expectedHeight)<.0001,
    "segment mic gain scales the merged envelope: expected "+expectedHeight+", actual "+actualHeight);
   History(false);
   RequireMcp(merged().Data.Bounds==both&&SameProjectJson(Doc.Serialize(),before),"undo restores the full envelope");
   var previousWave=recordingFilms[Doc.Recordings[0].Microphone.Path].Wave;
   string replacement=Path.Combine(folder,"replacement-microphone.wav");
   File.Copy(system,replacement);
   CommitParity(new Dictionary<string,object>(),draft=>draft.Recordings[0].Microphone.Path=replacement);
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   Func<double[]> visibleMic=()=>recordingFilms[Doc.Recordings[0].Microphone.Path].Wave;
   RequireMcp(visibleMic()!=null&&!ReferenceEquals(visibleMic(),previousWave)&&merged().Data.Bounds.Right==both.Right,
    "in-place media replacement loads a fresh waveform without reopening");
   History(false);
   RequireMcp(ReferenceEquals(visibleMic(),previousWave)&&SameProjectJson(Doc.Serialize(),before),
    "undo restores the previous recording waveform and project");
   CommitParity(new Dictionary<string,object>(),draft=>{
    var track=draft.Recordings[0].SystemAudio[0];
    track.Volume=1;
    var quiet=track.Copy();quiet.Id=Guid.NewGuid().ToString("N");quiet.Volume=.1;
    draft.Recordings[0].SystemAudio.Add(quiet);
    draft.Cuts[0].AudioOverride=new SegmentAudioMix{IsMicrophoneMuted=true};
   });
   var bounds=merged().Data.Bounds;
   RequireMcp(!bounds.IsEmpty&&bounds.Height>0,"merged source wave has visible amplitude");
   CommitParity(new Dictionary<string,object>(),draft=>draft.Recordings[0].SystemAudio.Reverse());
   RequireMcp(merged().Data.Bounds==bounds,"the largest waveform peak is independent of track order");
   CommitParity(new Dictionary<string,object>(),draft=>draft.Recordings[0].SystemAudio.Single(track=>track.Volume==1).IsMuted=true);
   RequireMcp(merged().Data.Bounds.Height<bounds.Height*.2,"muting the stronger source leaves the quiet source's peak");
   History(false);History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"merged waveform tests restore the project");
   CommitParity(new Dictionary<string,object>(),draft=>draft.Recordings[0].Microphone.Path=replacement);
   var cached=visibleMic();
   File.Copy(microphone,replacement,true);
   File.SetLastWriteTimeUtc(replacement,DateTime.UtcNow.AddSeconds(2));
   SetTimelineView(true);
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   RequireMcp(!ReferenceEquals(cached,visibleMic()),"overwriting the same file path invalidates the waveform");
   var replacedWave=visibleMic();
   string removed=replacement+".missing";
   File.Move(replacement,removed);
   try{
    SetTimelineView(true);
    RequireMcp(recordingFilms[replacement].Wave==null&&merged().Data.Bounds==systemOnly,
     "missing media drops a cached waveform without drawing stale samples");
   }finally{File.Move(removed,replacement);}
   SetTimelineView(true);
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   RequireMcp(!ReferenceEquals(replacedWave,visibleMic()),"restoring the file at the same path decodes it again");
   var restoredWave=visibleMic();
   var stamp=File.GetLastWriteTimeUtc(replacement);
   string newSource=replacement+".new";
   File.Copy(system,newSource);
   RequireMcp(new FileInfo(newSource).Length==new FileInfo(replacement).Length,"waveform replacement preserves the file size");
   File.SetLastWriteTimeUtc(newSource,stamp);
   File.Move(replacement,removed);
   File.Move(newSource,replacement);
   SetTimelineView(true);
   for(int attempt=0;attempt<250&&thumbnailJobs>0;attempt++)await Task.Delay(30);
   RequireMcp(File.GetLastWriteTimeUtc(replacement)==stamp&&visibleMic()!=null&&!ReferenceEquals(restoredWave,visibleMic()),
    "a different file identity refreshes waveform samples even with the same size and modification time");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"waveform cache updates do not edit the project");
   var scale=Find<System.Windows.Controls.Slider>("TimelineScale");
   var scroll=Find<System.Windows.Controls.ScrollViewer>("TimelineScroll");
   double oldScale=scale.Value;
   try{
    scale.Value=scale.Maximum;
    Window.UpdateLayout();
    await Task.Delay(60);
    double at=.25/Doc.Length*TimelineWidth-scroll.ViewportWidth*.4;
    scroll.ScrollToHorizontalOffset(at);
    Window.UpdateLayout();
    await Task.Delay(60);
    var visible=merged().Data.Bounds;
    RequireMcp(!visible.IsEmpty&&visible.Left>=scroll.HorizontalOffset-scroll.ViewportWidth&&
     visible.Right<=scroll.HorizontalOffset+2*scroll.ViewportWidth&&visible.Height>0,
     "high zoom samples the delayed mic only within the buffered viewport");
    RequireMcp(SameProjectJson(Doc.Serialize(),before)&&undo.Count==0,"sampling at deep zoom only changes presentation");
   }finally{scale.Value=oldScale;}
  }

  async Task VerifyZoomTrimExport(string folder,string source){
   var fixture=StudioMedia.Import(source);
   fixture.Style.Frame="none";fixture.Style.Padding=0;fixture.Style.Shadow=0;
   fixture.Style.Background="solid";fixture.Style.ColorA="#000000";fixture.Style.AutoZoom=false;
   fixture.Style.Scale=.4;
   fixture.Zooms.Add(new Zoom{Start=.2,End=1.2,Scale=2,ReturnAfterEnd=true,EnterDuration=.1,ExitDuration=.1,Easing="linear"});
   string project=Path.Combine(folder,"zoom-trim-export.dogscwin");
   fixture.Save(project);
   RequireMcp(Save(),"save the preceding synthetic project");
   await Load(project);
   string before=Doc.Serialize();
   int depth=undo.Count;
   SelectZoomFromTimeline(Doc.Zooms.Single(),null);
   Action<System.Windows.Input.Key,double> trim=(key,time)=>{
    Seek(time);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(Window),0,key){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   };
   trim(System.Windows.Input.Key.Q,.397);
   trim(System.Windows.Input.Key.W,.703);
   RequireMcp(undo.Count==depth+2&&Save(),"both zoom edges commit and save");
   var stored=EditDocument.ReadProject(project);
   var zoom=stored.Zooms.Single();
   RequireMcp(Math.Abs(zoom.Start-.4)<1e-8&&Math.Abs(zoom.End-.7)<1e-8,"zoom Q/W points survive reopening");
   await Task.Run(()=>{
    string output=Path.Combine(folder,"zoom-trim-export.mp4");
    StudioRenderer.Export(stored,output,90,30,(_,message)=>{},CancellationToken.None);
    var widths=new List<int>();
    foreach(double time in new[]{.3,.43,.6,.73,.9}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      int width=0;
      for(int x=0;x<frame.Width;x++){
       var color=frame.GetPixel(x,frame.Height/2);
       if(color.G>120&&color.G>color.R+80&&color.G>color.B+80)width++;
      }
      widths.Add(width);
     }
    }
    File.WriteAllText(Path.Combine(folder,"zoom-trim-widths.txt"),"Green widths at .30, .43, .60, .73, .90 s: "+String.Join(", ",widths));
    RequireMcp(widths[0]>20&&widths[2]>widths[0]+30&&Math.Abs(widths[4]-widths[0])<=3,
     "encoded zoom is active during the trimmed range and returns to its base");
    RequireMcp(widths[1]>widths[0]+4&&widths[1]<widths[2]-4&&widths[3]>widths[4]+4&&widths[3]<widths[2]-4,
     "the entry and exit remain visible in the exported transition frames");
   });
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"zoom export fixture restores both sides after two undos");
  }

  async Task VerifyStickerTrimExport(string folder,string source){
   string gif=Path.Combine(folder,"trim-sticker.gif");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=20x20:r=10:d=0.4 "+
    "-f lavfi -i color=c=blue:s=20x20:r=10:d=0.4 -filter_complex [0:v][1:v]concat=n=2:v=1:a=0[out] -map [out] -loop 0 "+
    Media.Q(gif),CancellationToken.None));
   var fixture=StudioMedia.Import(source);
   fixture.Style.Frame="none";fixture.Style.Padding=0;fixture.Style.AutoZoom=false;
   var sticker=OverlayClip.Image(gif,.2,.8);
   sticker.PlaybackRate=2;sticker.Animation="none";sticker.ExitAnimation="none";sticker.Shadow=0;
   fixture.Overlays.Add(sticker);
   string project=Path.Combine(folder,"sticker-qw.dogscwin");
   fixture.Save(project);
   RequireMcp(Save(),"save the preceding test fixture");
   await Load(project);
   string before=Doc.Serialize();
   int depth=undo.Count;
   SelectEffect(0,seek:false);
   Action<System.Windows.Input.Key,double> trim=(key,time)=>{
    Seek(time);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(Window),0,key){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   };
   trim(System.Windows.Input.Key.Q,.431);
   trim(System.Windows.Input.Key.W,.566);
   RequireMcp(undo.Count==depth+2&&selectedOverlay==0&&position==.566&&Save(),"GIF Q/W preserves selection and saves");
   var reopened=EditDocument.ReadProject(project);
   var saved=reopened.Overlays.Single();
   RequireMcp(Math.Abs(saved.Start-13d/30)<1e-8&&Math.Abs(saved.End-17d/30)<1e-8&&
    Math.Abs(saved.SourceStart-(13d/30-.2)*2)<1e-8&&saved.PlaybackRate==2,"GIF source phase survives reopening");
   await Task.Run(()=>{
    string output=Path.Combine(folder,"sticker-qw.mp4");
    StudioRenderer.Export(reopened,output,90,30,(_,message)=>{},CancellationToken.None);
    foreach(double time in new[]{.37,.47,.64}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
      RequireMcp(time==.47?pixel.B>140&&pixel.R<60:pixel.B<40&&pixel.R<40,
       "GIF trim export renders the later source frame only inside the cut bounds");
     }
    }
   });
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"two undos restore the original GIF bounds and source offset");
  }

  async Task VerifyTimedMediaTrimExport(string folder,string source,string green,string tone){
   var fixture=StudioMedia.Import(source);
   fixture.Style.Frame="none";fixture.Style.Padding=0;fixture.Style.AutoZoom=false;
   var video=ProjectVideo.Probe(green);
   video.Start=.2;video.Duration=.4;video.PlaybackRate=2;video.Width=.7;
   fixture.VideoClips.Add(video);
   var sound=new AudioClip{Name="Trimmed tone",Path=tone,Kind="effect",Start=.2,Duration=.4,SourceDuration=.5,PlaybackRate=1.25};
   fixture.AudioClips.Add(sound);
   string project=Path.Combine(folder,"timed-media-trim.dogscwin");
   fixture.Validate();fixture.Save(project);
   RequireMcp(Save(),"save the preceding synthetic project");
   await Load(project);
   string before=Doc.Serialize();
   int depth=undo.Count;
   Action<System.Windows.Input.Key,double> trim=(key,time)=>{
    Seek(time);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(
     System.Windows.Input.Keyboard.PrimaryDevice,System.Windows.PresentationSource.FromVisual(Window),0,key){
     RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   };
   SelectVideoLayer(video.Id,.3);
   trim(System.Windows.Input.Key.Q,.304);
   trim(System.Windows.Input.Key.W,.496);
   SelectProjectSound(Doc.AudioClips.Single(item=>item.Id==sound.Id),.3);
   trim(System.Windows.Input.Key.Q,.304);
   trim(System.Windows.Input.Key.W,.496);
   RequireMcp(undo.Count==depth+4&&Doc.Cuts.Count==1&&Math.Abs(Doc.Length-2)<1e-7,
    "four overlay trims preserve the main timeline");
   RequireMcp(Save(),"save both trimmed sources");
   var stored=EditDocument.ReadProject(project);
   var savedVideo=stored.VideoClips.Single();
   var savedSound=stored.AudioClips.Single();
   RequireMcp(Math.Abs(savedVideo.Start-.3)<1e-7&&Math.Abs(savedVideo.End-.5)<1e-7&&Math.Abs(savedVideo.SourceStart-.2)<1e-7&&
    Math.Abs(savedSound.Start-.3)<1e-7&&Math.Abs(savedSound.End-.5)<1e-7&&Math.Abs(savedSound.SourceStart-.125)<1e-7,
    "video and audio trims reopen with frame-aligned bounds and rate-adjusted source in points");
   await Task.Run(()=>{
    string output=Path.Combine(folder,"timed-media-trim.mp4");
    StudioRenderer.Export(stored,output,90,30,(_,message)=>{},CancellationToken.None);
    byte[] pcm=DecodeSystemAudio(output);
    foreach(double at in new[]{.23,.37,.57}){
     bool visible=at>.3&&at<.5;
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,at,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
      RequireMcp(visible?pixel.G>150&&pixel.R<60:pixel.G<45,"trimmed video visibility follows the edited interval");
     }
     double energy=SystemTone(pcm,at,1420,.045);
     RequireMcp(visible?energy>.006:energy<.003,"trimmed audio is audible only inside the edited interval");
    }
   });
   for(int i=0;i<4;i++)History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"four undos restore the original video and audio bounds");
  }

  void VerifyTimedMaterialTrim(string motionId,string captionId){
   CommitParity(new Dictionary<string,object>(),draft=>{
    var clip=draft.MotionClips.Single(item=>item.Id==motionId);
    clip.SourceDuration=1;clip.PlaybackRate=1.5;
   });
   var motion=Doc.MotionClips.Single(item=>item.Id==motionId);
   string before=Doc.Serialize();
   int depth=undo.Count;
   Action<System.Windows.Input.Key> trim=key=>timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(
    System.Windows.Input.Keyboard.PrimaryDevice,System.Windows.PresentationSource.FromVisual(Window),0,key){
    RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   SelectMotionLayer(motionId);Seek(.792);
   trim(System.Windows.Input.Key.Q);
   var moved=Doc.MotionClips.Single(item=>item.Id==motionId);
   RequireMcp(undo.Count==depth+1&&Math.Abs(moved.Start-.8)<1e-8&&
    Math.Abs(moved.SourceStart-motion.SourceStart-(.8-motion.Start)*1.5)<1e-8&&position==.792,
    "Q aligns HTML to the playhead frame and advances source time at 1.5x");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo restores the HTML source offset");
   var caption=Doc.Subtitles.Single(item=>item.Id==captionId);
   ChooseSubtitle(caption,false);Seek(.201);
   trim(System.Windows.Input.Key.W);
   RequireMcp(undo.Count==depth+1&&Math.Abs(Doc.Subtitles.Single(item=>item.Id==captionId).End-.2)<1e-8&&
    ActiveSubtitle.Id==captionId&&position==.201,"W retains a subtitle shorter than the drag handle limit and preserves selection");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo restores subtitle timing");
   History(false);
   RequireMcp(Save(),"save restored timed material fixture");
  }

  async Task VerifyMotionCaptureFrameRates(string folder,string source){
   string package=Directory.CreateDirectory(Path.Combine(folder,"FrameRates.dogscproject")).FullName;
   File.Copy(source,Path.Combine(package,"screen.mp4"));
   var secondary="00000000-0000-4000-8000-000000000031";
   string manifest=Path.Combine(package,"project.json");
   var screen=new{screen=new{relativePath="screen.mp4"}};
   File.WriteAllText(manifest,EditDocument.Serializer().Serialize(new{
    version=28,capture=new{captureFrameRate=120},media=screen,
    additionalSources=new[]{new{id=secondary,name="Default rate",media=screen}},
    timeline=new{sourceSequence=new{kind="edited",segments=new[]{
     new{id="00000000-0000-4000-8000-000000000032",sourceID=MacPrimaryRecording,sourceStart=0,sourceDuration=1},
     new{id="00000000-0000-4000-8000-000000000033",sourceID=secondary,sourceStart=0,sourceDuration=1}
    }}}
   }));
   byte[] original=File.ReadAllBytes(manifest);
   await Load(package);
   RequireMcp(Doc.Recordings.Count==2&&Doc.FrameRate==30&&
    Doc.Recordings[0].Source.SourceFrameRate==120&&Doc.Recordings[1].Source.SourceFrameRate==60,
    "Mac recording declarations override the same 30 fps file probe independently, with a 60 fps default");
   FilePath=Path.Combine(folder,"motion-mixed-fps.dogscwin");
   RequireMcp(Save(),"save mixed frame-rate Mac import to Windows");
   await Load(FilePath);
   Seek(.587);
   RequireMcp(Math.Abs(MotionPlayheadCutTime()-70d/120)<1e-8,"the primary uses its declared 120 fps grid");
   Seek(1.587);
   RequireMcp(Math.Abs(MotionPlayheadCutTime()-95d/60)<1e-8,"the secondary uses the Mac default 60 fps grid");
   var legacy=Doc.RecordingSource(Doc.CutAt(position));
   legacy.Source.SourceFrameRate=0;
   RequireMcp(Math.Abs(MotionPlayheadCutTime()-1.6)<1e-8&&original.SequenceEqual(File.ReadAllBytes(manifest)),
    "legacy Windows sources fall back to the project grid and the Mac manifest is untouched");
  }

  async Task VerifyPrimaryCutTool(string folder){
   Seek(.25);
   const double cut=2d/120;
   double playhead=position;
   string before=Doc.Serialize();
   int depth=undo.Count;
   long revision=mcpRevision;
   bool previousSnap=snap;
   Action<double,System.Windows.RoutedEvent> send=(time,routed)=>{
    visualDragTestPosition=e=>new System.Windows.Point(time*TimelineWidth/Doc.Length,RecordingLaneTop+16);
    timeline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
     System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
   };
   Action<double> down=time=>send(time,System.Windows.UIElement.PreviewMouseLeftButtonDownEvent);
   Action<double> up=time=>send(time,System.Windows.UIElement.PreviewMouseLeftButtonUpEvent);
   try{
    SetTimelineCutTool(true);snap=false;
    down(.4);up(.6);
    RequireMcp(mcpRevision==revision&&position==playhead&&undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),
     "dragging with the cut tool neither cuts nor moves the playhead");
    down(.4);timeline.ReleaseMouseCapture();up(.4);
    RequireMcp(mcpRevision==revision&&undo.Count==depth,"losing capture cancels the primary cut");
    down(1d/120);up(1d/120);
    RequireMcp(mcpRevision==revision&&undo.Count==depth,"one remaining frame is too short for the cut tool");
    down(cut);
    RequireMcp(mcpRevision==revision&&undo.Count==depth,"the primary cut waits for the click to complete");
    up(cut);
    RequireMcp(Doc.Cuts.Count==3&&Math.Abs(Doc.Cuts[0].Length-cut)<1e-8&&Math.Abs(position-cut)<1e-8&&
     CurrentPrimarySelection().SequenceEqual(new[]{Doc.Cuts[1].Id})&&primarySelectionAnchor==Doc.Cuts[1].Id&&
     undo.Count==depth+1,"two retained frames are accepted and the right piece is selected at the cut");
    string project=Path.Combine(folder,"primary-cut-tool.dogscwin");
    Doc.Save(project);
    var saved=EditDocument.ReadProject(project);
    RequireMcp(saved.Cuts.Count==3&&Math.Abs(saved.Length-2)<1e-8&&Math.Abs(saved.Cuts[1].Start-cut)<1e-8,
     "primary cut-tool edit survives Windows reopen");
    await Task.Run(()=>{
     string output=Path.Combine(folder,"primary-cut-tool.mp4");
     StudioRenderer.Export(saved,output,90,60,(_,message)=>{},CancellationToken.None);
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,.5,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var pixel=frame.GetPixel(frame.Width/2,frame.Height/2);
      RequireMcp(pixel.R<30&&pixel.G<30&&pixel.B<30,"cut-tool primary recording is exported and decodes");
     }
    });
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before),"one undo restores the primary recording split");
    SetTimelineCutTool(false);
    Seek(.009);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(Window),0,System.Windows.Input.Key.S){
     RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
    RequireMcp(Doc.Cuts.Count==3&&Math.Abs(Doc.Cuts[0].Length-1d/120)<1e-8,
     "S admits a one-frame piece at the quantized playhead");
    History(false);
    Seek(.25);
    SelectPrimaryFromTimeline(0,System.Windows.Input.ModifierKeys.Alt,1d/120);
    RequireMcp(Doc.Cuts.Count==2&&undo.Count==depth,"Alt rejects a one-frame piece");
    double click=.25+5*Doc.Length/TimelineWidth;
    SelectPrimaryFromTimeline(0,System.Windows.Input.ModifierKeys.Alt,click);
    RequireMcp(Doc.Cuts.Count==3&&Math.Abs(Doc.Cuts[0].Length-.25)<1e-8,
     "Alt snaps to the nearby playhead even when ordinary snapping is disabled");
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before),"shortcut and pointer cuts are independently reversible");
    Action<System.Windows.Input.Key> trim=key=>timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(
     System.Windows.Input.Keyboard.PrimaryDevice,System.Windows.PresentationSource.FromVisual(Window),0,key){
     RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
    Seek(.002);trim(System.Windows.Input.Key.Q);
    RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"Q at the snapped start creates no history");
    Seek(.009);trim(System.Windows.Input.Key.W);
    RequireMcp(undo.Count==depth+1&&Math.Abs(Doc.Cuts[0].Length-1d/120)<1e-8&&
     Math.Abs(position-1d/120)<1e-8&&CurrentPrimarySelection().SequenceEqual(new[]{Doc.Cuts[0].Id}),
     "W retains exactly one frame, selects the shortened segment, and seeks to the edit");
    History(false);
    Seek(.991);trim(System.Windows.Input.Key.Q);
    RequireMcp(undo.Count==depth+1&&Math.Abs(Doc.Cuts[0].Length-1d/120)<1e-8&&position==0,
     "Q retains exactly one frame and seeks to the retained segment start");
    string trimmed=Path.Combine(folder,"primary-ripple-key.dogscwin");
    Doc.Save(trimmed);
    RequireMcp(Math.Abs(EditDocument.ReadProject(trimmed).Cuts[0].Length-1d/120)<1e-8,"one-frame Q trim survives reopen");
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before),"Q and W independently undo to the original project");
   }finally{visualDragTestPosition=null;snap=previousSnap;SetTimelineCutTool(false);}
  }

  async Task VerifyPrimaryCutToolReferences(string folder,string motionSound){
   const double videoCut=.4,htmlCut=1.2;
   string source=Path.Combine(folder,"cut-speed-source.mp4");
   string project=Path.Combine(folder,"cut-source-references.dogscwin");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x90:r=30:d=2 "+
    "-f lavfi -i sine=frequency=440:sample_rate=48000:duration=2 "+
    "-c:v libx264 -pix_fmt yuv420p -c:a aac "+Media.Q(source),CancellationToken.None));
   var fixture=StudioMedia.Import(source);
   fixture.Style.Frame="none";fixture.Style.Padding=0;fixture.Style.AutoZoom=false;
   fixture.Cuts[0].Speed=2;
   string detachedId=DetachPrimaryAudio(fixture,fixture.Cuts[0]);
   var detached=fixture.AudioClips.Single(item=>item.Id==detachedId);
   detached.FadeIn=.05;detached.FadeOut=.08;
   var sound=new AudioClip{Name="HTML cut tone",Path=motionSound,Kind="effect",SourceDuration=.5,
    Duration=.4,Volume=1};
   var motion=new HtmlMotionClip{Name="HTML main cut",Html="<!doctype html><style>body{margin:0;background:blue}</style>",
    Duration=.4,SourceDuration=.5,AudioId=sound.Id};
   fixture.AudioClips.Add(sound);fixture.MotionClips.Add(motion);
   PromoteMotionLayer(fixture,motion.Id,fixture.Length);
   ProjectAudio.TrimToProgram(fixture);
   fixture.Validate();
   fixture.Save(project);
   RequireMcp(Save(),"save the preceding synthetic fixture");
   await Load(project);
   Seek(.7);
   string before=Doc.Serialize();
   int depth=undo.Count;
   bool priorSnap=snap;
   try{
    snap=false;SetTimelineCutTool(true);
    Action<double> click=time=>{
     visualDragTestPosition=e=>new System.Windows.Point(time*TimelineWidth/Doc.Length,RecordingLaneTop+16);
     foreach(var routed in new[]{System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,System.Windows.UIElement.PreviewMouseLeftButtonUpEvent})
      timeline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
       System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    };
    click(videoCut);click(htmlCut);
    RequireMcp(Doc.Cuts.Count==4&&undo.Count==depth+2&&Math.Abs(position-htmlCut)<1e-7&&
     CurrentPrimarySelection().SequenceEqual(new[]{Doc.Cuts[3].Id})&&
     Math.Abs(Doc.Cuts[0].End-.8)<1e-7&&Math.Abs(Doc.Cuts[1].Start-.8)<1e-7&&Doc.Cuts[1].Speed==2,
     "main cut tool splits the 2x source at the corresponding source time");
    var audio=Doc.AudioClips.Single(item=>item.Id==detachedId);
    RequireMcp(Doc.Cuts[0].DetachedPrimaryAudio==audio.DetachedVideoGroup&&
     Doc.Cuts[1].DetachedPrimaryAudio==audio.DetachedVideoGroup&&
     Doc.AudioClips.Count(item=>item.DetachedVideoGroup==audio.DetachedVideoGroup)==1&&
     audio.FadeIn==.05&&audio.FadeOut==.08&&Math.Abs(audio.Duration-1)<1e-7,
     "both cut halves reference the single detached source with its output fades intact");
    RequireMcp(Save(),"save source references after routed cuts");
    var stored=EditDocument.ReadProject(project);
    var htmlHead=stored.MotionClips.Single(item=>item.MainId==stored.Cuts[2].Id);
    var htmlTail=stored.MotionClips.Single(item=>item.MainId==stored.Cuts[3].Id);
    var tailTone=stored.AudioClips.Single(item=>item.Id==htmlTail.AudioId);
    RequireMcp(htmlHead.AudioId!=htmlTail.AudioId&&Math.Abs(htmlTail.Start-htmlCut)<1e-7&&
     Math.Abs(htmlTail.SourceStart-.2)<1e-7&&Math.Abs(tailTone.SourceStart-.2)<1e-7,
     "main HTML pieces and independent soundtrack slices reopen with correct source offsets");
    await Task.Run(()=>{
     string output=Path.Combine(folder,"cut-source-references.mp4");
     StudioRenderer.Export(stored,output,90,30,(_,message)=>{},CancellationToken.None);
     byte[] pcm=DecodeSystemAudio(output);
     foreach(double at in new[]{.2,.6})RequireMcp(SystemTone(pcm,at,440,.07)>.007,"the detached tone is audible on both sides");
     foreach(double at in new[]{1.08,1.27}){
      RequireMcp(SystemTone(pcm,at,1420,.07)>.007&&SystemTone(pcm,at,440,.07)<.004,
       "the HTML soundtrack uses its own slice on both sides");
      using(var bytes=new MemoryStream(StudioMedia.Frame(output,at,160)))
      using(var frame=new System.Drawing.Bitmap(bytes)){
       var color=frame.GetPixel(frame.Width/2,frame.Height/2);
       RequireMcp(color.B>150&&color.R<60,"HTML is visible on both sides of the main cut");
      }
     }
    });
    History(false);History(false);
    if(!SameProjectJson(Doc.Serialize(),before)){
     File.WriteAllText(Path.Combine(folder,"cut-reference-before.json"),before);
     File.WriteAllText(Path.Combine(folder,"cut-reference-after-undo.json"),Doc.Serialize());
    }
    RequireMcp(SameProjectJson(Doc.Serialize(),before),"one undo per cut restores the original source references");
   }finally{visualDragTestPosition=null;snap=priorSnap;SetTimelineCutTool(false);}
  }

  async Task VerifyScreenMotionLaneClick(string folder){
   var original=Doc.ScreenMotions.Single();
   SelectScreenMotion(0,seek:false);
   primaryClipboardExtras.Add(original.Id);
   int history=undo.Count;
   long revision=mcpRevision;
   double playhead=position;
   string before=Doc.Serialize();
   Action<System.Windows.Input.ModifierKeys> click=modifiers=>{
    var lane=timeline.Children.OfType<System.Windows.Controls.Border>()
     .First(item=>Equals(item.Tag,"MotionCreationLane"));
    visualDragTestPosition=e=>new System.Windows.Point(1.45*TimelineWidth/Doc.Length,0);
    motionLaneTestModifiers=()=>modifiers;
    try{
     foreach(var routed in new[]{System.Windows.UIElement.MouseLeftButtonDownEvent,System.Windows.UIElement.MouseLeftButtonUpEvent})
      lane.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
       System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    }finally{
     visualDragTestPosition=null;motionLaneTestModifiers=null;
     if(lane.IsMouseCaptured)lane.ReleaseMouseCapture();
    }
   };
   click(System.Windows.Input.ModifierKeys.Alt);
   RequireMcp(selectedScreen==0&&primaryClipboardExtras.Contains(original.Id)&&mcpRevision==revision&&
    undo.Count==history&&SameProjectJson(Doc.Serialize(),before),"Alt at an empty screen lane leaves the selection and project alone");
   click(System.Windows.Input.ModifierKeys.Shift);
   RequireMcp(selectedScreen==-1&&primaryClipboardExtras.Count==0&&position==playhead&&mcpRevision==revision&&
    undo.Count==history&&SameProjectJson(Doc.Serialize(),before),"Shift blank click clears the screen group without editing or seeking");
   click(System.Windows.Input.ModifierKeys.Control);
   RequireMcp(Doc.ScreenMotions.Count==2&&undo.Count==history+1,"Control blank click creates one screen motion on an idle lane");
   string createdId=Doc.ScreenMotions.Last().Id;
   RequireMcp(Save(),"save screen motion created from blank lane");
   string path=FilePath;
   var edited=EditDocument.Deserialize(Doc.Serialize());
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"one undo removes the new screen motion");
   RequireMcp(Save(),"save the reverted synthetic project before reopening the created version");
   string created=Path.Combine(folder,"blank-screen-motion-created.dogscwin");
   edited.Save(created);
   await Load(created);
   RequireMcp(Doc.ScreenMotions.Any(clip=>clip.Id==createdId)&&Doc.ScreenMotions.Count==2,"created motion survives project reopen");
   var reopened=EditDocument.Deserialize(Doc.Serialize());
   var baseline=EditDocument.ReadProject(path);
   await Task.Run(()=>{
    var widths=new List<int>();
    foreach(var version in new[]{new{Doc=baseline,Name="blank-screen-baseline"},new{Doc=reopened,Name="blank-screen-created"}}){
     string output=Path.Combine(folder,version.Name+".mp4");
     StudioRenderer.Export(version.Doc,output,90,30,(_,message)=>{},CancellationToken.None);
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,1.83,160)))
     using(var bitmap=new System.Drawing.Bitmap(bytes)){
      int width=0;
      for(int x=0;x<bitmap.Width;x++){
       var color=bitmap.GetPixel(x,bitmap.Height/2);
       if(color.G>120&&color.G>color.R+80&&color.G>color.B+80)width++;
      }
      widths.Add(width);
      bitmap.Save(Path.Combine(folder,version.Name+".png"),System.Drawing.Imaging.ImageFormat.Png);
     }
    }
    RequireMcp(widths[0]>20&&widths[1]-widths[0]>20,"screen motion created from the blank lane changes the actual MP4 frame");
    File.WriteAllText(Path.Combine(folder,"blank-screen-frame.txt"),"Green width at 1.83 s: "+widths[0]+" -> "+widths[1]+" pixels");
   });
  }

  void VerifyCurvedMotionSplit(bool camera){
   const double point=.6;
   var curve=new ZoomCurve{X1=.3,Y1=.1,X2=.7,Y2=.85};
   double progress=MotionEvaluator.EasedProgress("custom",curve,.6);
   CommitParity(new Dictionary<string,object>(),draft=>{
    if(camera){
     var clip=draft.CameraMoves.Single();
     clip.Layout="circle";clip.Width=.5;clip.X=.8;
     clip.Easing="custom";clip.Curve=curve;clip.LeadOffset=.2;
     clip.Exit=0;clip.PreferredReturnDuration=null;
    }else{
     var clip=draft.ScreenMotions.Single();
     clip.Easing="custom";clip.Curve=curve;clip.LeadOffset=.2;
     clip.Return=0;clip.PreferredReturnDuration=null;
    }
   });
   string before=Doc.Serialize();
   int history=undo.Count;
   if(camera){
    var original=Doc.CameraMoves.Single();
    SplitCameraMotionAt(original.Id,point);
    var left=Doc.CameraMoves[0];var right=Doc.CameraMoves[1];
    RequireMcp(left.Layout=="circle"&&right.Layout=="circle"&&
     Math.Abs(left.X-(.2+.6*progress))<1e-7&&Math.Abs(left.Width-(.35+.15*progress))<1e-7&&
     left.Exit==0&&right.Exit==0&&left.PreferredReturnDuration==.7&&right.PreferredReturnDuration==.7&&
     left.LeadOffset==.2&&right.LeadOffset==0&&right.Easing=="custom"&&right.Curve.Y2==curve.Y2,
     "camera Alt split bakes the curved pose and retains the authored target layout");
   }else{
    var original=Doc.ScreenMotions.Single();
    SplitScreenMotionAt(original.Id,point);
    var left=Doc.ScreenMotions[0];var right=Doc.ScreenMotions[1];
    RequireMcp(Math.Abs(left.Target.X-(.5+.3*progress))<1e-7&&right.Target.X==.8&&
     left.Return==0&&right.Return==0&&left.PreferredReturnDuration==.7&&right.PreferredReturnDuration==.7&&
     left.LeadOffset==.2&&right.LeadOffset==0&&right.Easing=="custom"&&right.Curve.Y2==curve.Y2,
     "screen Alt split bakes the curved pose and preserves the Mac default return intent");
   }
   RequireMcp(undo.Count==history+1,"curved motion split is one undo step");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"undo restores curved motion data");
   History(false);
   RequireMcp(Save(),"restore and save the linear comparison fixture");
  }

  void VerifyCameraMotionLaneClick(){
   var original=Doc.CameraMoves.Single();
   SelectCameraMove(original,seek:false);
   int history=undo.Count;
   long revision=mcpRevision;
   double playhead=position;
   string before=Doc.Serialize();
   Action click=()=>{
    var lane=timeline.Children.OfType<System.Windows.Controls.Border>()
     .Last(item=>Equals(item.Tag,"MotionCreationLane"));
    visualDragTestPosition=e=>new System.Windows.Point(1.45*TimelineWidth/Doc.Length,0);
    try{
     foreach(var routed in new[]{System.Windows.UIElement.MouseLeftButtonDownEvent,System.Windows.UIElement.MouseLeftButtonUpEvent})
      lane.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
       System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
    }finally{visualDragTestPosition=null;if(lane.IsMouseCaptured)lane.ReleaseMouseCapture();}
   };
   click();
   RequireMcp(selectedCameraMoveId==null&&undo.Count==history&&mcpRevision==revision&&position==playhead&&
    SameProjectJson(Doc.Serialize(),before),"a blank camera-lane click clears selection without seeking or creating");
   click();
   RequireMcp(Doc.CameraMoves.Count==2&&undo.Count==history+1,"the next blank camera-lane click creates one motion");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"one undo removes the created camera motion");
  }

  async Task VerifyMotionLeadFrames(string folder,string source,string cameraSource=null){
   const double time=.4;
   bool cameraMotion=cameraSource!=null;
   string prefix=cameraMotion?"camera-lead":"lead";
   var sample=StudioMedia.Import(source);
   sample.Audio=false;
   sample.Style.Background="solid";sample.Style.ColorA="#000000";
   sample.Style.Frame="none";sample.Style.Padding=0;sample.Style.Shadow=0;sample.Style.AutoZoom=false;
   if(cameraMotion){
    var camera=ProjectVideo.Probe(cameraSource);
    camera.IsCamera=true;camera.Duration=Math.Min(sample.Length,camera.SourceDuration);camera.X=.2;camera.Y=.5;camera.Width=.35;
    sample.VideoClips.Add(camera);
    sample.CameraMoves.Add(new CameraMove{Start=.2,End=1.2,MacTiming=true,Layout="rectangle",
     Enter=.8,PreferredLeadInDuration=.8,Exit=.2,Easing="linear",X=.8,Y=.5,Width=.35});
   }else{
    sample.ScreenBase=new ScreenMotionState{Scale=.4};
    sample.ScreenMotions.Add(new ScreenMotionClip{Start=.2,End=1.2,PostRoll=true,
     Transition=.8,PreferredLeadInDuration=.8,Return=.2,Easing="linear",
     Target=new ScreenMotionState{X=.8,Scale=.4}});
   }
   string project=Path.Combine(folder,prefix+"-comparison.dogscwin");
   sample.Validate();
   sample.Save(project);
   await Load(project);
   SetTimelineTrackVisibility(cameraMotion?TimelineOptionalTrack.CameraMotion:TimelineOptionalTrack.ScreenMotion,true);
   if(cameraMotion)SelectCameraMove(Doc.CameraMoves.Single(),seek:false);
   else SelectScreenMotion(0,seek:false);
   Seek(time);
   Func<string,Task<System.Drawing.Bitmap>> snapshot=async name=>{
    for(int attempt=0;attempt<200;attempt++){
     if(!rendering&&displayedPreviewVersion==renderVersion&&preview.Source is System.Windows.Media.Imaging.BitmapSource){
      var bitmap=(System.Windows.Media.Imaging.BitmapSource)preview.Source;
      var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
      encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
      string path=Path.Combine(folder,name+"-preview.png");
      using(var stream=File.Create(path))encoder.Save(stream);
      return new System.Drawing.Bitmap(path);
     }
     await Task.Delay(25);
    }
    throw new Exception("Timed out waiting for the motion preview frame.");
   };
   var original=EditDocument.Deserialize(Doc.Serialize());
   using(var slow=await snapshot(prefix+"-slow")){
    var slider=UI.Descendants<System.Windows.Controls.Slider>(inspector).Single(item=>Equals(item.Tag,cameraMotion?"进入时长":"进入过渡"));
    slider.Value=.05;
    RequireMcp(position==time&&(cameraMotion?Doc.CameraMoves[0].Enter:Doc.ScreenMotions[0].Transition)==.05,"lead edit retains the sample time");
    using(var fast=await snapshot(prefix+"-fast")){
     RequireMcp(Save(),"edited motion fixture saves before opening another project");
    var edited=EditDocument.Deserialize(Doc.Serialize());
     await Task.Run(()=>{
      var results=new List<double>();
      foreach(var version in new[]{new{Doc=original,Name=prefix+"-slow",Preview=slow},
       new{Doc=edited,Name=prefix+"-fast",Preview=fast}}){
       string output=Path.Combine(folder,version.Name+".mp4");
       StudioRenderer.Export(version.Doc,output,90,30,(_,message)=>{},CancellationToken.None);
       using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
       using(var encoded=new System.Drawing.Bitmap(bytes)){
        encoded.Save(Path.Combine(folder,version.Name+"-export.png"),System.Drawing.Imaging.ImageFormat.Png);
        double previewX=GreenMotionCenter(version.Preview),exportX=GreenMotionCenter(encoded);
        RequireMcp(Math.Abs(previewX-exportX)<.035,"preview and export agree on the motion position at .4 s");
        results.Add(previewX);results.Add(exportX);
       }
      }
      RequireMcp(results[2]-results[0]>.10&&results[3]-results[1]>.10,
       "shortening the lead-in moves the green image toward its target in preview and actual MP4");
      File.WriteAllText(Path.Combine(folder,prefix+"-frame-comparison.txt"),
       "Normalized green centers at 0.4 s (slow preview, slow export, fast preview, fast export): "+
       String.Join(", ",results.Select(value=>value.ToString("0.0000",System.Globalization.CultureInfo.InvariantCulture))));
     });
    }
   }
   var originalLead=UI.Descendants<System.Windows.Controls.Slider>(inspector)
    .Single(item=>Equals(item.Tag,cameraMotion?"进入时长":"进入过渡"));
   originalLead.Value=.8;
   await VerifyAltMotionSplit(cameraMotion,folder,prefix,snapshot);
  }

  async Task VerifyAltMotionSplit(bool camera,string folder,string prefix,Func<string,Task<System.Drawing.Bitmap>> snapshot){
   string id=camera?Doc.CameraMoves.Single().Id:Doc.ScreenMotions.Single().Id;
   var bar=timeline.Children.OfType<System.Windows.FrameworkElement>().Single(item=>Equals(item.Tag,id));
   string before=Doc.Serialize();
   double playhead=position;
   long revision=mcpRevision;
   int history=undo.Count;
   var point=.23;
   visualDragTestPosition=e=>new System.Windows.Point(point*TimelineWidth/Doc.Length,0);
   motionLaneTestModifiers=()=>System.Windows.Input.ModifierKeys.Alt;
   Action click=()=>bar.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
    System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
    RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
   try{
    click();
    RequireMcp(mcpRevision==revision&&undo.Count==history&&!bar.IsMouseCaptured,"Alt split rejects short pieces before editing");
    point=.6;click();
    var edges=camera?Doc.CameraMoves.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray():
     Doc.ScreenMotions.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray();
    RequireMcp(edges.Length==2&&Math.Abs(edges[0].End-point)<1e-8&&Math.Abs(edges[1].Start-point)<1e-8&&
     position==playhead&&undo.Count==history+1&&!bar.IsMouseCaptured,"Alt splits at the pointer and preserves the playhead");
    RequireMcp(Save(),"save the routed Alt split");
    var stored=EditDocument.ReadProject(FilePath);
    RequireMcp(camera?stored.CameraMoves.Count==2:stored.ScreenMotions.Count==2,"split pieces survive reopen");
    double rightLead=camera?stored.CameraMoves[1].Enter:stored.ScreenMotions[1].Transition;
    RequireMcp(Math.Abs(rightLead-.4)<1e-7,"the right piece keeps the remaining half of the entering transition");
    Seek(point);
    using(var previewFrame=await snapshot(prefix+"-split")){
     double previewX=GreenMotionCenter(previewFrame);
     await Task.Run(()=>{
      string original=Path.Combine(folder,prefix+"-slow.mp4");
      string split=Path.Combine(folder,prefix+"-split.mp4");
      StudioRenderer.Export(stored,split,90,30,(_,message)=>{},CancellationToken.None);
      var measured=new List<string>();
      foreach(int frameIndex in new[]{17,18,19}){
       double time=frameIndex/30d;
       using(var originalBytes=new MemoryStream(StudioMedia.Frame(original,time,160)))
       using(var splitBytes=new MemoryStream(StudioMedia.Frame(split,time,160)))
       using(var a=new System.Drawing.Bitmap(originalBytes))
       using(var b=new System.Drawing.Bitmap(splitBytes)){
        double expected=GreenMotionCenter(a),actual=GreenMotionCenter(b);
        RequireMcp(Math.Abs(expected-actual)<.035,"linear split preserves the encoded position around the cut");
        if(frameIndex==18){
         RequireMcp(Math.Abs(previewX-actual)<.035,"split preview and MP4 agree at the cut");
         b.Save(Path.Combine(folder,prefix+"-split-export.png"),System.Drawing.Imaging.ImageFormat.Png);
        }
        measured.Add(String.Format(System.Globalization.CultureInfo.InvariantCulture,
         "{0:0.0000}: original {1:0.0000}, split {2:0.0000}",time,expected,actual));
       }
      }
      File.WriteAllLines(Path.Combine(folder,prefix+"-split-comparison.txt"),measured);
     });
    }
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before)&&Save(),"one undo restores the original baked-motion fixture");
   }finally{visualDragTestPosition=null;motionLaneTestModifiers=null;}
   VerifyMotionSplitShortcut(camera,before);
   VerifyMotionCutTool(camera,before);
   await VerifyMotionTrimShortcut(camera,folder,prefix,before,snapshot);
  }

  void VerifyMotionSplitShortcut(bool camera,string before){
   if(camera)SelectCameraMove(Doc.CameraMoves.Single(),seek:false);
   else SelectScreenMotion(0,seek:false);
   var source=System.Windows.PresentationSource.FromVisual(Window);
   Action shortcut=()=>timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(
    System.Windows.Input.Keyboard.PrimaryDevice,source,0,System.Windows.Input.Key.S){
    RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   int history=undo.Count,primaryCount=Doc.Cuts.Count;
   long revision=mcpRevision;
   Seek(.23);shortcut();
   RequireMcp(undo.Count==history&&mcpRevision==revision&&SameProjectJson(Doc.Serialize(),before),
    "invalid selected motion shortcut leaves the main track and history intact");
   const double rawPlayhead=.591;
   Seek(rawPlayhead);
   bool previousSnap=snap;
   snap=false;visibleHover=.8;
   try{shortcut();}
   finally{snap=previousSnap;ClearTimelineHover(true);}
   var ranges=camera?Doc.CameraMoves.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray():
    Doc.ScreenMotions.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray();
   RequireMcp(ranges.Length==2&&Math.Abs(ranges[0].End-.6)<1e-8&&Math.Abs(ranges[1].Start-.6)<1e-8&&
    Doc.Cuts.Count==primaryCount&&undo.Count==history+1&&position==rawPlayhead,
    "selected motion shortcut uses the playhead frame even with magnetic snap off and a different hover position");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&Save(),"one undo restores the shortcut edit");
  }

  void VerifyMotionCutTool(bool camera,string before){
   var source=System.Windows.PresentationSource.FromVisual(Window);
   Action<System.Windows.Input.Key> key=pressed=>timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(
    System.Windows.Input.Keyboard.PrimaryDevice,source,0,pressed){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   string name=camera?"CameraMotionCreationLane":"ScreenMotionCreationLane";
   var lane=timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>item.Name==name);
   double row=System.Windows.Controls.Canvas.GetTop(lane)+8;
   double playhead=position;
   int history=undo.Count,primary=Doc.Cuts.Count;
   long revision=mcpRevision;
   bool previousSnap=snap;
   Action<double> click=time=>{
    visualDragTestPosition=e=>new System.Windows.Point(time*TimelineWidth/Doc.Length,row);
    foreach(var routed in new[]{System.Windows.UIElement.PreviewMouseLeftButtonDownEvent,System.Windows.UIElement.PreviewMouseLeftButtonUpEvent})
     timeline.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
      System.Windows.Input.MouseButton.Left){RoutedEvent=routed});
   };
   try{
    snap=false;
    key(System.Windows.Input.Key.B);
    RequireMcp(timelineCutTool,"B enables the timeline cut tool");
    click(1.45);
    RequireMcp(timelineCutTool&&mcpRevision==revision&&undo.Count==history,"a cut-tool click in blank motion space creates nothing");
    snap=true;
    double pixels=TimelineWidth/Doc.Length;
    Action<double> hover=time=>{
     visualDragTestPosition=e=>new System.Windows.Point(time*pixels,row);
     timeline.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
      RoutedEvent=System.Windows.Input.Mouse.MouseMoveEvent});
    };
    double pointer=playhead+6/pixels;
    hover(pointer);
    RequireMcp(cutToolGuide.Visibility==System.Windows.Visibility.Visible&&
     Math.Abs(cutToolGuide.X1/pixels-pointer)<1e-8,"the cut guide follows the raw pointer");
    click(pointer);
    RequireMcp(cutToolGuide.Visibility==System.Windows.Visibility.Collapsed,"the completed cut clears the guide");
    var ranges=camera?Doc.CameraMoves.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray():
     Doc.ScreenMotions.Select(clip=>new CutRange(clip.Start,clip.End)).ToArray();
    RequireMcp(timelineCutTool&&ranges.Length==2&&Math.Abs(ranges[1].Start-.6)<1e-8&&position==playhead&&
     Doc.Cuts.Count==primary&&undo.Count==history+1,"cut tool splits the hit motion on its frame and stays active");
    key(camera?System.Windows.Input.Key.Escape:System.Windows.Input.Key.A);
    RequireMcp(!timelineCutTool,"A or Escape returns to selection");
    History(false);
    RequireMcp(SameProjectJson(Doc.Serialize(),before)&&Save(),"one undo restores the cut-tool edit");
   }finally{visualDragTestPosition=null;snap=previousSnap;SetTimelineCutTool(false);}
  }

  async Task VerifyMotionTrimShortcut(bool camera,string folder,string prefix,string before,Func<string,Task<System.Drawing.Bitmap>> snapshot){
   Action select=()=>{
    if(camera)SelectCameraMove(Doc.CameraMoves.Single(),seek:false);
    else SelectScreenMotion(0,seek:false);
   };
   Action<System.Windows.Input.Key,double> trim=(key,time)=>{
    Seek(time);
    timeline.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
     System.Windows.PresentationSource.FromVisual(Window),0,key){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   };
   int depth=undo.Count;
   select();
   trim(System.Windows.Input.Key.W,.233);
   RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"motion shortcut rejects less than .08 seconds");
   trim(System.Windows.Input.Key.Q,.591);
   trim(System.Windows.Input.Key.W,.93);
   RequireMcp(undo.Count==depth+2&&Math.Abs(position-28d/30)<1e-8,"motion shortcut seeks to the edited frame");
   string project=Path.Combine(folder,prefix+"-qw.dogscwin");
   Doc.Save(project);
   var saved=EditDocument.ReadProject(project);
   double start=camera?saved.CameraMoves.Single().Start:saved.ScreenMotions.Single().Start;
   double end=camera?saved.CameraMoves.Single().End:saved.ScreenMotions.Single().End;
   double enter=camera?saved.CameraMoves.Single().Enter:saved.ScreenMotions.Single().Transition;
   double? preferred=camera?saved.CameraMoves.Single().PreferredLeadInDuration:saved.ScreenMotions.Single().PreferredLeadInDuration;
   RequireMcp(Math.Abs(start-.6)<1e-8&&Math.Abs(end-28d/30)<1e-8&&Math.Abs(enter-(end-start))<1e-8&&
    preferred.HasValue&&Math.Abs(preferred.Value-.8)<1e-8,"motion shortcut fits the entered duration and preserves the original lead");
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before),"motion trims undo independently");
   string target=camera?Doc.CameraMoves.Single().Id:Doc.ScreenMotions.Single().Id;
   CommitParity(new Dictionary<string,object>(),draft=>{
    draft.Style.ZoomTransition=.25;
    if(camera)draft.CameraMoves.Insert(0,new CameraMove{Start=0,End=.2,MacTiming=true,Enter=0,Exit=0,
     X=.8,Y=.5,Width=.35,Layout="rectangle",Easing="linear"});
    else draft.ScreenMotions.Insert(0,new ScreenMotionClip{Start=0,End=.2,PostRoll=true,Transition=0,Return=0,
     Easing="linear",Target=new ScreenMotionState{X=.8,Scale=.4}});
   });
   if(camera)SelectCameraMove(Doc.CameraMoves.Single(item=>item.Id==target),seek:false);
   else SelectScreenMotion(1,seek:false);
   const double sampleTime=.5;
   Seek(sampleTime);
   double beforeX;
   using(var frame=await snapshot(prefix+"-joined"))beforeX=GreenMotionCenter(frame);
   trim(System.Windows.Input.Key.Q,.591);
   double restored=camera?Doc.CameraMoves[0].Exit:Doc.ScreenMotions[0].Return;
   double? authored=camera?Doc.CameraMoves[0].PreferredReturnDuration:Doc.ScreenMotions[0].PreferredReturnDuration;
   RequireMcp(Math.Abs(restored-.25)<1e-8&&authored==.25,
    "Q restores the adjacent predecessor with the project's non-default return");
   Seek(sampleTime);
   double previewX;
   using(var frame=await snapshot(prefix+"-return"))previewX=GreenMotionCenter(frame);
   var returned=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,prefix+"-return.mp4");
    StudioRenderer.Export(returned,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,sampleTime,160)))
    using(var frame=new System.Drawing.Bitmap(bytes)){
     double encodedX=GreenMotionCenter(frame);
     RequireMcp(beforeX-previewX>.12&&Math.Abs(encodedX-previewX)<.035,"the restored return reaches the base in both preview and MP4");
     frame.Save(Path.Combine(folder,prefix+"-return-export.png"),System.Drawing.Imaging.ImageFormat.Png);
     File.WriteAllText(Path.Combine(folder,prefix+"-return-centers.txt"),String.Format(
      System.Globalization.CultureInfo.InvariantCulture,"Joined preview {0:0.0000}; return preview {1:0.0000}; MP4 {2:0.0000}",beforeX,previewX,encodedX));
    }
   });
   History(false);History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&Save(),"restore the original comparison fixture");
  }

  static double GreenMotionCenter(System.Drawing.Bitmap frame){
   double sum=0;int count=0;
   for(int x=0;x<frame.Width;x++){
    var pixel=frame.GetPixel(x,frame.Height/2);
    if(pixel.G<120||pixel.G<pixel.R+80||pixel.G<pixel.B+80)continue;
    sum+=x+.5;count++;
   }
   RequireMcp(count>frame.Width*.08,"green screen is visible in the frame");
   return sum/count/frame.Width;
  }

  async Task RouteExistingVisualBarMove(string id,double destination,double seconds,Func<Task> whileDragging=null,bool cancel=false){
   var bar=timeline.Children.OfType<System.Windows.Controls.Border>().Single(item=>Equals(item.Tag,id));
   double pixels=timeline.Width/Doc.Length;
   var at=new System.Windows.Point(System.Windows.Controls.Canvas.GetLeft(bar)+8,
    System.Windows.Controls.Canvas.GetTop(bar)+bar.Height/2);
   visualDragTestPosition=e=>at;
   try{
    bar.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
     RoutedEvent=System.Windows.Input.Mouse.MouseDownEvent});
    RequireMcp(bar.IsMouseCaptured,"the visual timeline bar captures the routed drag");
    at=new System.Windows.Point(at.X+seconds*pixels,destination);
    bar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
     RoutedEvent=System.Windows.Input.Mouse.MouseMoveEvent});
    if(whileDragging!=null)await whileDragging();
    if(cancel){bar.ReleaseMouseCapture();return;}
    bar.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
     RoutedEvent=System.Windows.Input.Mouse.MouseUpEvent});
    RequireMcp(!bar.IsMouseCaptured,"the visual timeline bar releases capture");
   }finally{visualDragTestPosition=null;if(bar.IsMouseCaptured)bar.ReleaseMouseCapture();}
  }

  void RouteExistingVisualVideoMove(string id,double destination,double seconds){
   var thumb=timeline.Children.OfType<System.Windows.Controls.Primitives.Thumb>().Single(t=>t.Name=="MoveVideoLayer"&&Equals(t.Tag,id));
   double x=seconds*timeline.Width/Doc.Length;
   double y=destination-System.Windows.Controls.Canvas.GetTop(thumb)-thumb.Height/2;
   thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(1,1){
    RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
   thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(x,y){
    RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
   thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(x,y,false){
    RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
  }

  void RouteExistingAudioMove(AudioClip clip,double destinationY,double delta){
   double pixels=timeline.Width/Doc.Length;
   double source=projectAudioDropRows.Single(row=>row.Value==(clip.TimelineLane??clip.Id)).Key;
   var at=new System.Windows.Point(clip.Start*pixels+3,source+8);
   var bar=new System.Windows.Controls.Border {Width=16,Height=16,Background=System.Windows.Media.Brushes.Transparent};
   timeline.Children.Add(bar);
   AttachProjectAudioDrag(bar,clip,pixels,source,e=>at,e=>true);
   try{
    bar.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
     RoutedEvent=System.Windows.Input.Mouse.MouseDownEvent});
    RequireMcp(bar.IsMouseCaptured,"the timeline bar captures the routed drag");
    at=new System.Windows.Point(at.X+delta*pixels,destinationY);
    bar.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){
     RoutedEvent=System.Windows.Input.Mouse.MouseMoveEvent});
    bar.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
     RoutedEvent=System.Windows.Input.Mouse.MouseUpEvent});
    RequireMcp(!bar.IsMouseCaptured,"the dragged audio bar releases capture");
   }finally{if(bar.IsMouseCaptured)bar.ReleaseMouseCapture();timeline.Children.Remove(bar);}
  }

  internal async Task VerifyFavoriteMediaMarks(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),video=Path.Combine(folder,"video.mp4"),sound=Path.Combine(folder,"audio.wav");
   string image=Path.Combine(folder,"red.png");
   using(var bitmap=new System.Drawing.Bitmap(32,32))
   using(var graphics=System.Drawing.Graphics.FromImage(bitmap)){
    graphics.Clear(System.Drawing.Color.Red);bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
   }
   string project=Path.Combine(folder,"favorite-ranges.dogscwin");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=3 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=0.4 -f lavfi -i color=c=lime:s=160x90:r=30:d=0.6 -filter_complex concat=n=2:v=1:a=0 -c:v libx264 -pix_fmt yuv420p "+Media.Q(video),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=440:sample_rate=48000:duration=0.4 -f lavfi -i sine=frequency=1140:sample_rate=48000:duration=0.6 -filter_complex concat=n=2:v=0:a=1 -c:a pcm_s16le "+Media.Q(sound),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Save(project);
   });
   mediaFavoritesTestFolder=Path.Combine(folder,"favorites");
   try{
    foreach(string path in new[]{video,sound,image})
     ToggleMediaFavorite(new MediaRow{name=Path.GetFileNameWithoutExtension(path),kind=MediaKind(path),path=path},MediaFavoriteDirectory(path));
    await Load(project);OpenProjectMediaLibrary();
    inspector.Children.OfType<System.Windows.Controls.ComboBox>().Single(c=>c.Name=="ProjectMediaScope").SelectedIndex=1;
    var favorites=ReadMediaFavorites().ToDictionary(item=>item.kind);
    var picture=favorites["video"];var audio=favorites["audio"];
    Action<System.Windows.Controls.Button> click=b=>b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    Func<Func<bool>,Task> wait=async condition=>{
     for(int i=0;i<220&&!condition();i++)await Task.Delay(30);
     RequireMcp(condition(),"favorite preview or drop completed");
    };
    Func<MediaRow,Task> preview=async item=>{
     click(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"favorite-preview:"+item.id)));
     await wait(()=>projectMediaPreviewId==item.id&&projectMediaPreview!=null);
    };
    Action<double,double> mark=(from,to)=>{
     var slider=UI.Descendants<System.Windows.Controls.Slider>(projectMediaPreview).Single(b=>b.Name=="SourcePosition");
     var buttons=UI.Descendants<System.Windows.Controls.Button>(projectMediaPreview).ToArray();
     slider.Value=from;click(buttons.Single(b=>b.Name=="SetSourceIn"));
     slider.Value=to;click(buttons.Single(b=>b.Name=="SetSourceOut"));
    };
    await preview(picture);mark(.45,.47);
    string before=Doc.Serialize();
    bool rejected=false;
    try{await PlaceFavoriteAt(picture,.4);}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected&&SameProjectJson(before,Doc.Serialize())&&undo.Count==0,
     "too-short favorite marks fail before importing or changing history");
    mark(.45,.85);
    RouteMediaDrop(picture.id,.4,RecordingLaneTop+3);
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.Cuts.Count==3);
    activeLibraryDrag=ProjectMediaDragFormat;DrawTimeline();
    RequireMcp(emptyVisualDropTop>=0&&projectVisualDropRows.Count==0,"empty visual target appears only while dragging");
    RouteMediaDrop(picture.id,1.5,emptyVisualDropTop+3);
    DrawTimeline();
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.VideoClips.Count==1);
    string visualLane="v:"+Doc.VideoClips.Single().Id;
    RouteMediaDrop(picture.id,2.9,ProjectMediaVideoLayerDropTop+3);
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.VideoClips.Count==2);
    string upperLane="v:"+Doc.VideoClips[1].Id;
    var previousVisualRows=projectVisualDropRows.ToDictionary(pair=>pair.Key,pair=>pair.Value);
    RequireMcp(previousVisualRows[upperLane].Item1<previousVisualRows[visualLane].Item1,
     "higher composite layer is displayed above the lower layer");
    SetTimelineTrackVisibility(TimelineOptionalTrack.Layers,false);
    RequireMcp(projectVisualDropRows.Count==0,"hidden layers have no stale media drop rows");
    activeLibraryDrag=ProjectMediaDragFormat;DrawTimeline();
    var labels=Find<System.Windows.Controls.StackPanel>("TimelineLabels");
    var firstDropLabel=labels.Children.OfType<System.Windows.FrameworkElement>().Take(labels.Children.Count-4).Sum(element=>element.Height);
    RequireMcp(firstDropLabel==projectMediaDropTop&&previousVisualRows[visualLane].Item1==projectVisualDropRows[visualLane].Item1,
     "group header and manager heights count toward drop label alignment");
    RouteMediaDrop(favorites["image"].id,.95,projectVisualDropRows[visualLane].Item1+3);
    DrawTimeline();
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.Overlays.Count==1);
    string stickerKey="s:"+Doc.Overlays.Single().Id;
    RequireMcp(projectVisualDropRows.Count==previousVisualRows.Count&&
     previousVisualRows.All(pair=>projectVisualDropRows[pair.Key].Item1==pair.Value.Item1)&&Doc.VisualTimelineLane(stickerKey)==visualLane&&
     VisualTimelineRow(stickerKey)!=VisualTimelineRow(visualLane)&&
     Doc.VisualLayerKeys().SequenceEqual(new[]{visualLane,stickerKey,upperLane}),
     "mixed placement keeps both row bounds and puts the sticker below the unrelated foreground layer");
    await preview(audio);mark(.5,.8);
    RouteMediaDrop(audio.id,2,projectMediaDropTop+ProjectMediaDropRowHeight+3);
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.AudioClips.Count==1);
    string lane=Doc.AudioClips.Single().Id;
    double row=projectAudioDropRows.Single(pair=>pair.Value==lane).Key;
    int laneUndo=undo.Count;
    RouteMediaDrop(audio.id,2.6,row+3);
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.AudioClips.Count==2);
    RequireMcp(Doc.AudioClips[1].TimelineLane==lane&&projectAudioDropRows.Count==1&&undo.Count==laneUndo+1,
     "the second drop shares the already visible audio row and commits once");
    History(false);
    RequireMcp(Doc.AudioClips.Count==1&&projectAudioDropRows.Count==1,"one undo removes only the new clip from the shared audio row");
    History(true);
    RouteMediaDrop(audio.id,2.12,projectAudioDropRows.Single().Key+3);
    await wait(()=>!ProjectMediaPlacementBusy&&Doc.AudioClips.Count==3);
    var firstAudio=Doc.AudioClips[0];var overlappingAudio=Doc.AudioClips[2];
    var audioBars=this.timeline.Children.OfType<System.Windows.Controls.Border>()
     .Where(bar=>Equals(bar.Tag,firstAudio.Id)||Equals(bar.Tag,overlappingAudio.Id)).ToDictionary(bar=>(string)bar.Tag);
    RequireMcp(projectAudioDropRows.Count==1&&overlappingAudio.TimelineLane==lane&&
     System.Windows.Controls.Canvas.GetTop(audioBars[firstAudio.Id])!=System.Windows.Controls.Canvas.GetTop(audioBars[overlappingAudio.Id]),
     "overlapping audio clips occupy separately selectable positions in the same lane");
    History(false);
    RequireMcp(Doc.Assets.Count==3&&Save(),"placements use three independent project media entries and can be saved");
    await Load(project);
    var cut=Doc.Cuts[1];var layer=Doc.VideoClips.Single(v=>"v:"+v.Id==visualLane);var track=Doc.AudioClips[0];var shared=Doc.AudioClips[1];
    RequireMcp(Math.Abs(cut.Start-.45)<1e-7&&Math.Abs(cut.End-.85)<1e-7&&
     Math.Abs(layer.Start-1.5)<1e-7&&Math.Abs(layer.SourceStart-.45)<1e-7&&Math.Abs(layer.Duration-.4)<1e-7&&
     Math.Abs(track.Start-2)<1e-7&&Math.Abs(track.SourceStart-.5)<1e-7&&Math.Abs(track.Duration-.3)<1e-7&&
     shared.TimelineLane==track.Id&&Math.Abs(shared.Start-2.6)<1e-7&&Math.Abs(shared.SourceStart-.5)<1e-7&&
     Doc.VisualTimelineLane(stickerKey)==visualLane&&Doc.VisualLayerKeys().SequenceEqual(new[]{visualLane,stickerKey,upperLane})&&
     previousVisualRows.All(pair=>projectVisualDropRows[pair.Key].Item1==pair.Value.Item1)&&VisualTimelineRow(stickerKey)!=VisualTimelineRow(visualLane),
     "reopened project retains marked ranges on all three lanes");
    var saved=EditDocument.Deserialize(Doc.Serialize());
    await Task.Run(()=>{
     string output=Path.Combine(folder,"favorite-ranges.mp4");
     StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
     foreach(double time in new[]{.55,1.75}){
      using(var frame=new MemoryStream(StudioMedia.Frame(output,time,160)))
      using(var bitmap=new System.Drawing.Bitmap(frame)){
       var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
       RequireMcp(time<1?pixel.G>150&&pixel.R<60:pixel.R>150&&pixel.G<60,
        "marked main video exports green and the red sticker draws above the overlapping green overlay");
      }
     }
     var pcm=DecodeSystemAudio(output);
     RequireMcp(SystemTone(pcm,2.1,1140)>.007&&SystemTone(pcm,2.1,440)<.004&&SystemTone(pcm,2.45,1140)<.004&&
      SystemTone(pcm,2.7,1140)>.007&&SystemTone(pcm,2.7,440)<.004,
      "marked audio exports the selected tone within its edited interval");
    });
   }finally{CloseProjectMediaPreview();mediaFavoritesTestFolder=null;}
  }

  static void RouteMediaCardPointer(System.Windows.Controls.TextBlock source,bool down,int taps){
   var setter=typeof(System.Windows.Input.MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true);
   var gesture=new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
    RoutedEvent=down?System.Windows.UIElement.PreviewMouseLeftButtonDownEvent:System.Windows.UIElement.PreviewMouseLeftButtonUpEvent};
   setter.Invoke(gesture,new object[]{taps});
   source.RaiseEvent(gesture);
  }

  internal async Task VerifyProjectMediaCardClick(string folder){
   string project=Path.Combine(folder,"card-click.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    image=Path.Combine(folder,"green.png");
   using(var bitmap=new System.Drawing.Bitmap(48,48))
   using(var gfx=System.Drawing.Graphics.FromImage(bitmap)){
    gfx.Clear(System.Drawing.Color.Lime);bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
   }
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Assets.Add(new ProjectMedia{Id="card-image",Name="Clickable image",Kind="image",FileName="green.png",PortablePath=image});
    doc.Save(project);
   });
   await Load(project);
   OpenProjectMediaLibrary();
   Func<string,System.Windows.Controls.TextBlock> card=id=>ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>()
    .Single(n=>Equals(n.Tag,id));
   Action<System.Windows.Controls.TextBlock,bool,int> pointer=RouteMediaCardPointer;
   Func<Func<bool>,string,Task> wait=async(check,message)=>{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(!check()&&timer.Elapsed.TotalSeconds<8)await Task.Delay(20);
    RequireMcp(check(),message);
   };
   string before=Doc.Serialize(),revision=ParityRevision;
   int depth=undo.Count;
   int clickDelay=System.Windows.Forms.SystemInformation.DoubleClickTime;
   var sourceCard=card("card-image");
   pointer(sourceCard,true,1);
   var captureLost=new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=System.Windows.Input.Mouse.LostMouseCaptureEvent};
   sourceCard.RaiseEvent(captureLost);
   pointer(sourceCard,false,1);
   await Task.Delay(clickDelay+120);
   RequireMcp(projectMediaPreview==null&&Doc.Overlays.Count==0&&undo.Count==depth,"capture loss cancels preview and placement");
   pointer(sourceCard,true,1);pointer(sourceCard,false,1);
   RequireMcp(projectMediaPreview==null,"first up defers preview through the Windows double-click interval");
   await wait(()=>projectMediaPreview!=null,"one routed click opens the image preview");
   var opened=projectMediaPreview;
   sourceCard=card("card-image");
   pointer(sourceCard,true,1);pointer(sourceCard,false,1);
   await Task.Delay(clickDelay+180);
   RequireMcp(ReferenceEquals(opened,projectMediaPreview)&&SameProjectJson(Doc.Serialize(),before)&&
    ParityRevision==revision&&undo.Count==depth,"repeated single click reuses active preview and does not edit the project");
   opened.Close();
   Seek(.2);
   sourceCard=card("card-image");
   pointer(sourceCard,true,1);pointer(sourceCard,false,1);
   pointer(sourceCard,true,2);pointer(sourceCard,false,2);
   await wait(()=>Doc.Overlays.Count==1&&!placingProjectMedia,"routed double click places exactly one sticker");
   await Task.Delay(clickDelay+120);
   var placed=Doc.Overlays.Single();
   RequireMcp(projectMediaPreview==null&&undo.Count==depth+1&&Math.Abs(placed.Start-.2)<1e-7,
    "double click cancels pending preview and commits once at the current playhead");
   string placedId=placed.Id;
   RequireMcp(Save(),"double-click placement saves");
   await Load(project);
   var restored=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(restored.Overlays.Single().Id==placedId,"double-click placement survives native reopen");
   await Task.Run(()=>{
    string output=Path.Combine(folder,"card-placed.mp4");
    StudioRenderer.Export(restored,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,1.1,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var px=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(px.G>px.R+70&&px.G>px.B+70,"actual MP4 includes the double-clicked green sticker");
    }
   });
  }

  internal async Task VerifyRemoveProjectMedia(string folder){
   string project=Path.Combine(folder,"remove-project-media.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    image=Path.Combine(folder,"red.png"),sound=Path.Combine(folder,"tone.wav");
   using(var bitmap=new System.Drawing.Bitmap(48,48))
   using(var gfx=System.Drawing.Graphics.FromImage(bitmap)){
    gfx.Clear(System.Drawing.Color.Red);bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
   }
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=830:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(sound),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Assets.Add(new ProjectMedia{Id="source-image",Name="Removable image",Kind="image",FileName="red.png",PortablePath=image});
    string stagedFolder=Path.Combine(folder,"staged");Directory.CreateDirectory(stagedFolder);
    var staged=StageProjectMedia(sound,stagedFolder,new List<string>(),"Used audio",null,false);
    staged.PortablePath=Path.Combine(stagedFolder,staged.FileName);
    doc.Assets.Add(staged);
    var recording=new RecordingAsset{Name="Portable screen",Source=CreateRecordingCut(doc)};
    doc.Recordings.Add(recording);doc.Cuts[0]=recording.Source.CopyRange(0,doc.Duration);doc.Cuts[0].RecordingAssetId=recording.Id;
    var sticker=OverlayClip.Image(image,0,.8);sticker.Animation="none";doc.Overlays.Add(sticker);
    doc.AudioClips.Add(new AudioClip{Path=staged.PortablePath,Duration=.8,SourceDuration=1,Kind="effect",Volume=.6});
    doc.Save(project);
   });
   await Load(project);
   OpenProjectMediaLibrary();
   string source=DescribeProjectMediaPreview("source-image").Path;
   byte[] sourceBytes=File.ReadAllBytes(source),originalBytes=File.ReadAllBytes(image),projectBytes=File.ReadAllBytes(project);
   string before=Doc.Serialize(),clipId=Doc.Overlays.Single().Id,clipImage=Doc.Overlays.Single().ImageData;
   int count=undo.Count;
   Func<string,System.Windows.Controls.TextBlock> card=id=>ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,id));
   string soundId=Doc.Assets.Single(a=>a.Kind=="audio").Id;
   Action<System.Windows.Controls.TextBlock> clickMenu=row=>{
    row.ContextMenu.PlacementTarget=row;
    row.ContextMenu.IsOpen=true;
    var item=(System.Windows.Controls.MenuItem)row.ContextMenu.Items[0];
    RequireMcp(item.IsEnabled,"actual card context menu allows removal");
    item.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
   };
   Func<int,Task> waitMenu=async prior=>{
    var started=System.Diagnostics.Stopwatch.StartNew();
    while(undo.Count==prior&&started.Elapsed.TotalSeconds<5)await Task.Delay(20);
   };
   var first=card("source-image");
   first.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,
    System.Windows.Input.MouseButton.Left){RoutedEvent=System.Windows.UIElement.PreviewMouseLeftButtonDownEvent});
   var rows=ManualProjectMediaRows();
   RequireMcp(projectMediaSelection.SetEquals(new[]{"source-image"}),"actual routed left click selects the media card only");
   SelectProjectMediaCard(rows,soundId,System.Windows.Input.ModifierKeys.Control);
   RequireMcp(projectMediaSelection.SetEquals(new[]{"source-image",soundId})&&!dirty,"Ctrl adds the linked audio card without a project edit");
   SelectProjectMediaCard(rows,soundId,System.Windows.Input.ModifierKeys.Shift);
   RequireMcp(projectMediaSelection.SetEquals(new[]{"source-image"}),"Shift toggles an existing card out");
   var outside=card(soundId);
   outside.ContextMenu.PlacementTarget=outside;outside.ContextMenu.IsOpen=true;
   await Task.Delay(35);
   RequireMcp(projectMediaSelection.SetEquals(new[]{soundId}),"right-click outside selection switches to the context card only");
   outside.ContextMenu.IsOpen=false;
   SelectProjectMediaCard(rows,"source-image",System.Windows.Input.ModifierKeys.Control);
   clickMenu(card("source-image"));
   await waitMenu(count);
   RequireMcp(undo.Count==count+1&&Doc.Assets.Count==1&&Doc.Assets.Single().Id==soundId&&Doc.Assets.Single().HiddenFromBin&&
    Doc.AudioClips.Count==1&&Doc.Overlays.Single().Id==clipId&&File.ReadAllBytes(source).SequenceEqual(sourceBytes),
    "right-click within a two-card selection removes just both cards in one undo and keeps their existing content");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&undo.Count==count&&!projectMediaSelection.Any(),
    "single undo restores both visible cards and exact timeline");
   RequireMcp(Save(),"reset test dirty state after the undo");
   projectBytes=File.ReadAllBytes(project);
   var preview=ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"preview:source-image"));
   preview.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   var timer=System.Diagnostics.Stopwatch.StartNew();
   while(projectMediaPreview==null&&timer.Elapsed.TotalSeconds<12)await Task.Delay(20);
   RequireMcp(projectMediaPreview!=null,"source preview was open before removal");
   var entry=card("source-image");
   clickMenu(entry);
   await waitMenu(count);
   RequireMcp(!entry.ContextMenu.IsOpen&&undo.Count==count+1&&Doc.Assets.Single().Id==soundId&&Doc.Overlays.Single().Id==clipId&&
    Doc.Overlays.Single().ImageData==clipImage&&Doc.AudioClips.Count==1&&projectMediaPreview==null&&
    !ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Any(t=>Equals(t.Tag,"source-image"))&&
    File.ReadAllBytes(source).SequenceEqual(sourceBytes)&&File.ReadAllBytes(image).SequenceEqual(originalBytes)&&
    File.ReadAllBytes(project).SequenceEqual(projectBytes),
    "one menu action removes only the card, closes preview, and does not write media or project");
   History(false);
   RequireMcp(undo.Count==count&&SameProjectJson(Doc.Serialize(),before)&&card("source-image")!=null,"one undo restores the card and complete unchanged timeline");
   History(true);
   RequireMcp(Save(),"manual save commits the card removal");
   await Load(project);
   RequireMcp(Doc.Assets.Single().Id==soundId&&Doc.Overlays.Single().Id==clipId&&Doc.Overlays.Single().ImageData==clipImage&&
    File.ReadAllBytes(source).SequenceEqual(sourceBytes)&&File.ReadAllBytes(image).SequenceEqual(originalBytes),
    "reopen has no removed card but still has the original file and embedded sticker");
   var saved=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,"retained-placed-media.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.4,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var dot=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(dot.R>dot.G+70&&dot.R>dot.B+70,"removed bin item's red sticker still appears in the MP4");
    }
    RequireMcp(SystemTone(DecodeSystemAudio(output),.36,830)>.007,"guarded linked audio remains audible");
   });
   OpenProjectMediaLibrary();
   string linkedBefore=Doc.AudioClips.Single().Path;
   string linkedId=Doc.AudioClips.Single().Id;
   int linkedUndo=undo.Count;
   clickMenu(card(soundId));
   await waitMenu(linkedUndo);
   Func<bool> listed=()=>((System.Collections.IEnumerable)Map(McpPipe.Json().DeserializeObject(McpPipe.Json().Serialize(
    ListProjectMedia(new Dictionary<string,object>()))))["media"]).Cast<object>().Any(v=>Equals(Map(v)["id"],soundId));
   RequireMcp(Doc.Assets.Single().HiddenFromBin&&Doc.AudioClips.Single().Id==linkedId&&
    Doc.AudioClips.Single().Path==linkedBefore&&File.Exists(linkedBefore)&&!listed()&&
    !ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Any(t=>Equals(t.Tag,soundId)),
    "right-click hides a referenced audio card in WPF and MCP without changing the timeline or its backing path");
   bool staleRejected=false;
   try{await PlaceProjectMediaAtPlayhead(soundId);}catch(ArgumentException){staleRejected=true;}
   RequireMcp(staleRejected&&Doc.AudioClips.Count==1,"a stale or hidden card ID cannot place another clip");
   History(false);
   RequireMcp(undo.Count==linkedUndo&&listed()&&!Doc.Assets.Single().HiddenFromBin,"one undo restores referenced source visibility");
   History(true);
   int beforeReimport=undo.Count;
   await ImportProjectMediaManually(new[]{sound});
   RequireMcp(undo.Count==beforeReimport+1&&listed()&&Doc.Assets.Single().Id==soundId&&
    Doc.AudioClips.Single().Id==linkedId,"identical explicit reimport restores original card without duplicating or rebinding media");
   History(false);
   RequireMcp(!listed()&&Doc.Assets.Single().HiddenFromBin,"reimport is reversible in one undo");
   string relocatedFolder=Path.Combine(folder,"relocated");
   Directory.CreateDirectory(relocatedFolder);
   string relocated=Path.Combine(relocatedFolder,"portable.dogscwin");
   FilePath=relocated;
   RequireMcp(Save(),"manual Save As copies all hidden backing media");
   await Load(relocated);
   var link=Doc.AudioClips.Single().Path;
   RequireMcp(!listed()&&Doc.Assets.Single().HiddenFromBin&&Doc.Assets.Single().Id==soundId&&
    link.StartsWith(relocatedFolder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&File.Exists(link)&&
    Doc.Source.StartsWith(relocatedFolder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase),
    "a portable Save As writes source dependencies under the relocated project and retains hidden state");
   var moved=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(relocatedFolder,"portable-hidden.mp4");
    StudioRenderer.Export(moved,output,90,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(SystemTone(DecodeSystemAudio(output),.36,830)>.007,"audio from a hidden source stays audible after relocating the project");
   });
   File.Move(link,link+".moved");
   await Load(relocated);
   RequireMcp(tab==ProjectMediaLibraryTab&&card(soundId).ContextMenu==null&&
    ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Any(b=>Equals(b.Tag,"relink:"+soundId))&&
    !ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Any(b=>Equals(b.Tag,"place:"+soundId)||Equals(b.Tag,"preview:"+soundId))&&!listed(),
    "missing hidden referenced media reopens with an exclusively relinkable recovery row");
   var recovery=MediaView(Doc.Assets.Single(),ProjectMediaDirectory(Doc),"project");
   await RelinkProjectMedia(recovery,sound);
   RequireMcp(Doc.MissingRelinkableMedia().Count==0&&Doc.Assets.Single().HiddenFromBin&&!listed()&&
    !ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Any(t=>Equals(t.Tag,soundId)),
    "relink resolves missing timeline media without restoring the hidden card");
   RequireMcp(Save(),"hidden repaired source can be saved");
   await Load(relocated);
   RequireMcp(!listed()&&Doc.AudioClips.Single().Id==linkedId&&File.Exists(Doc.AudioClips.Single().Path),
    "repaired hidden source and timeline identity survive manual reopen");
  }

  internal async Task VerifyProjectImageRelink(string folder){
   string project=Path.Combine(folder,"relink-image.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    original=Path.Combine(folder,"red.png"),replacement=Path.Combine(folder,"green.png"),broken=Path.Combine(folder,"broken.png");
   Action<string,System.Drawing.Color> image=(path,color)=>{
    using(var bitmap=new System.Drawing.Bitmap(48,48))
    using(var gfx=System.Drawing.Graphics.FromImage(bitmap)){
     gfx.Clear(color);bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Png);
    }
   };
   image(original,System.Drawing.Color.Red);image(replacement,System.Drawing.Color.Lime);
   File.WriteAllText(broken,"not an image");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Assets.Add(new ProjectMedia{Id="image-source",Name="Relink image test",Kind="image",FileName="red.png",PortablePath=original});
    var sticker=OverlayClip.Image(original,0,.7);sticker.Animation="none";doc.Overlays.Add(sticker);
    doc.Save(project);
   });
   string nativeFixture=Path.Combine(folder,"original-project.fixture");
   File.Copy(project,nativeFixture);
   await Load(project);
   OpenProjectMediaLibrary();
   const string id="image-source";
   Func<string,System.Windows.Controls.Button> row=tag=>ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,tag+":"+id));
   Action<System.Windows.Controls.Button> click=b=>b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   Func<Func<bool>,string,Task> wait=async(check,message)=>{
    var timer=System.Diagnostics.Stopwatch.StartNew();
    while(!check()&&timer.Elapsed.TotalSeconds<12)await Task.Delay(20);
    RequireMcp(check(),message);
   };
   string oldPath=DescribeProjectMediaPreview(id).Path;
   string oldDocument=Doc.Serialize();
   int history=undo.Count;
   string oldSticker=Doc.Overlays.Single().ImageData;
   File.Move(oldPath,oldPath+".moved");
   BuildInspector();
   RequireMcp(row("relink").IsEnabled&&!row("preview").IsEnabled&&!row("place").IsEnabled,
    "a missing project image exposes the relink action while preview and placement stay blocked");
   var current=new MediaRow{id=id,path=oldPath,kind="image",name="Relink image test",missing=true};
   bool rejected=false;
   try{await RelinkProjectMedia(current,broken);}catch(Exception ex){if(!(ex is ArgumentException||ex is NotSupportedException||ex is FileFormatException))throw;rejected=true;}
   RequireMcp(rejected&&SameProjectJson(Doc.Serialize(),oldDocument)&&undo.Count==history,"unreadable replacement is rejected without a commit");
   await RelinkProjectMedia(current,replacement);
   RequireMcp(undo.Count==history+1&&Doc.Assets.Single().Id==id&&Doc.Overlays.Single().ImageData==oldSticker&&
    DescribeProjectMediaPreview(id).Path==replacement,"relink changes one source card only, preserving the existing sticker");
   History(false);
   RequireMcp(undo.Count==history&&SameProjectJson(Doc.Serialize(),oldDocument)&&!row("preview").IsEnabled,"one undo restores the missing card and existing sticker");
   History(true);
   click(row("preview"));
   await wait(()=>projectMediaPreview!=null,"relinked project row opens its native image preview");
   var poster=UI.Descendants<System.Windows.Controls.Image>(projectMediaPreview).Single(b=>b.Name=="SourcePoster");
   var bitmapSource=(System.Windows.Media.Imaging.BitmapSource)poster.Source;
   var pixels=new byte[4];
   new System.Windows.Media.Imaging.FormatConvertedBitmap(bitmapSource,System.Windows.Media.PixelFormats.Bgra32,null,0).
    CopyPixels(new System.Windows.Int32Rect(10,10,1,1),pixels,4,0);
   RequireMcp(pixels[1]>200&&pixels[0]<40&&pixels[2]<40,"relinked source preview displays green");
   projectMediaPreview.Close();
   Seek(.8);
   click(row("place"));
   await wait(()=>Doc.Overlays.Count==2&&!placingProjectMedia,"new sticker is placed from the updated image card");
   RequireMcp(Doc.Overlays.OrderBy(s=>s.Start).First().ImageData==oldSticker&&
    Doc.Overlays.OrderBy(s=>s.Start).Last().ImageData!=oldSticker,"existing red and new green stickers remain independent");
   RequireMcp(Save(),"project with both stickers saves");
   await Load(project);
   RequireMcp(Doc.Assets.Single().Id==id&&Doc.Overlays.Count==2&&File.Exists(DescribeProjectMediaPreview(id).Path),
    "manual reopen resolves project-owned replacement and both independent stickers");
   var saved=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,"image-relinked.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    foreach(bool green in new[]{false,true})
    using(var still=new MemoryStream(StudioMedia.Frame(output,green?1.6:.4,160)))
    using(var frame=new System.Drawing.Bitmap(still)){
     var px=frame.GetPixel(frame.Width/2,frame.Height/2);
     RequireMcp(green?px.G>px.R+70&&px.G>px.B+70:px.R>px.G+70&&px.R>px.B+70,"export preserves red old sticker and green new placement");
    }
   });
  }

  internal async Task VerifyProjectMotionSourcePreview(string folder){
   string project=Path.Combine(folder,"source-preview.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    htmlPath=Path.Combine(folder,"source.html"),wav=Path.Combine(folder,"source.wav");
   const string html="<!doctype html><head><meta name='dogsc-duration' content='1'><link rel='stylesheet' href='style/motion.css'><script defer src='style/motion.js'></script><script type='module' src='style/start.mjs'></script></head><body><img src='style/proof.png' style='width:12px'></body>";
   File.WriteAllText(htmlPath,html);
   string styles=Directory.CreateDirectory(Path.Combine(folder,"style")).FullName;
   File.WriteAllText(Path.Combine(styles,"motion.css"),
    "@import url(frames.css) screen;body{margin:0;background:black}img{background:url(proof.png)}");
   File.WriteAllText(Path.Combine(styles,"frames.css"),
    "@import 'motion.css';body.running{animation:source 1s steps(1,end) both}"+
    "@keyframes source{0%{background:red}40%{background:lime}75%,100%{background:blue}}");
   File.WriteAllText(Path.Combine(styles,"motion.js"),"window.motionReady=!!document.querySelector('img');");
   File.WriteAllText(Path.Combine(styles,"start.mjs"),"import { run } from './run.mjs'; if(window.motionReady)run();");
   File.WriteAllText(Path.Combine(styles,"run.mjs"),"export const run=()=>document.body.classList.add('running');");
   using(var bitmap=new System.Drawing.Bitmap(12,12))
   using(var gfx=System.Drawing.Graphics.FromImage(bitmap)){
    gfx.Clear(System.Drawing.Color.White);bitmap.Save(Path.Combine(styles,"proof.png"),System.Drawing.Imaging.ImageFormat.Png);
   }
   string stage=Directory.CreateDirectory(Path.Combine(folder,"html-snapshot")).FullName;
   var motion=StageProjectMedia(htmlPath,stage,new List<string>(),"Source",null,false);
   motion.PortablePath=Path.Combine(stage,motion.FileName);
   string snapshot=File.ReadAllText(motion.PortablePath);
   RequireMcp(snapshot.Contains("@media screen{")&&snapshot.Contains("@keyframes source")&&!snapshot.Contains("@import")&&
    snapshot.Contains("defer src='"+MotionBrowser.ModuleOrigin+"/style/motion.js'")&&
    snapshot.Contains(MotionBrowser.ModuleOrigin+"/style/start.mjs")&&snapshot.Contains("dogsc-offline-modules")&&
    System.Text.RegularExpressions.Regex.Matches(snapshot,"data:image/png;base64,").Count==2&&
    File.ReadAllText(htmlPath)==html,"the CSS import cycle resolves and the script and images survive without changing the source");
   await Task.Run(()=>{
    string origin=MotionBrowser.ModuleOrigin;
    string probe="<!doctype html><body style='background:red'><script>window.denied=0;window.check=()=>{"+
     "if(window.denied===2&&window.current)document.body.style.background='lime';};</script>"+
     "<script src='"+origin+"/current.js'></script>"+
     "<script type='module' src='"+origin+"/style/start.mjs' onerror='++denied;check()'></script>"+
     "<script type='module' src='"+origin+"/absent.mjs' onerror='++denied;check()'></script>"+
     MotionBrowser.PackModules(new Dictionary<string,string>{{origin+"/current.js","window.current=true;check();"}});
    MotionBrowser.Render(snapshot,.5,160,90);
    using(var file=new MemoryStream(MotionBrowser.Render(probe,0,160,90)))
    using(var bitmap=new System.Drawing.Bitmap(file)){
     var center=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(center.G>200&&center.R<40,"current snapshot script loads while stale and unlisted module requests fail");
    }
   });
   string traversal=Path.Combine(styles,"traversal.html");
   File.WriteAllText(traversal,"<img src='../style/proof.png'>");
   RequireMcp(SnapshotMotionResources(traversal)==null,"parent traversal is not embedded");
   mediaFavoritesTestFolder=Path.Combine(folder,"html-favorites");
   try{
    ToggleMediaFavorite(new MediaRow{name="Source",kind="animation",path=htmlPath},MediaFavoriteDirectory(htmlPath));
    var favorite=ReadMediaFavorites().Single();
    RequireMcp(File.ReadAllText(favorite.path)==snapshot,"favoriting the original HTML preserves the same detached snapshot");
    var copied=StageProjectMedia(favorite.path,stage,new List<string>(),"Source",null,false);
    RequireMcp(copied.Id==motion.Id,"importing the HTML favorite reuses the same portable bytes");
   }finally{mediaFavoritesTestFolder=null;}
   motion.Id="source-motion";
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=440:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(wav),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Assets.Add(motion);
    doc.Assets.Add(new ProjectMedia{Id="video-source",Name="Video",Kind="video",FileName="video.mp4",PortablePath=screen});
    doc.Assets.Add(new ProjectMedia{Id="audio-source",Name="Audio",Kind="audio",FileName="source.wav",PortablePath=wav});
    doc.Save(project);
   });
   Func<Func<bool>,string,Task> wait=async (check,message)=>{
    var started=System.Diagnostics.Stopwatch.StartNew();
    while(!check()&&started.Elapsed.TotalSeconds<12)await Task.Delay(20);
    RequireMcp(check(),message);
   };
   Action<System.Windows.Controls.Button> click=b=>b.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   await Load(project);
   OpenProjectMediaLibrary();
   string before=Doc.Serialize(),revision=ParityRevision;
   int count=undo.Count;
   click(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"preview:source-motion")));
   await wait(()=>projectMediaPreview!=null,"source card opens an actual WPF preview window");
   var monitor=projectMediaPreview;
   var slider=UI.Descendants<System.Windows.Controls.Slider>(monitor).Single(b=>b.Name=="SourcePosition");
   var poster=UI.Descendants<System.Windows.Controls.Image>(monitor).Single(b=>b.Name=="SourcePoster");
   var loop=UI.Descendants<System.Windows.Controls.CheckBox>(monitor).Single(b=>b.Name=="SourceLoop");
   Func<string,System.Windows.Controls.Button> button=name=>UI.Descendants<System.Windows.Controls.Button>(monitor).Single(b=>b.Name==name);
   Func<int,bool> hue=channel=>{
    var frame=poster.Source as System.Windows.Media.Imaging.BitmapSource;
    if(frame==null)return false;
    var bgra=new System.Windows.Media.Imaging.FormatConvertedBitmap(frame,System.Windows.Media.PixelFormats.Bgra32,null,0);
    var pixel=new byte[4];
    bgra.CopyPixels(new System.Windows.Int32Rect(frame.PixelWidth/2,frame.PixelHeight/2,1,1),pixel,4,0);
    return pixel[channel]>200&&pixel[(channel+1)%3]<40&&pixel[(channel+2)%3]<40;
   };
   try{
    RequireMcp(slider.Value==0&&slider.Maximum==1&&hue(2),"preview starts paused on the red source poster");
    slider.Value=.82;
    await wait(()=>hue(0),"scrubbing to the late source frame renders blue in WebView2");
    slider.Value=.48;click(button("SetSourceIn"));
    slider.Value=.70;click(button("SetSourceOut"));
    var transport=button("SourceTransport");
    click(transport);
    RequireMcp(Math.Abs(slider.Value-.48)<1e-7,"play restarts at marked in from marked out");
    string playing=transport.Content.ToString();
    await wait(()=>transport.Content.ToString()!=playing,"nonlooping playback reaches marked out and pauses");
    await wait(()=>hue(1),"marked out renders green, not the later blue frame");
    RequireMcp(Math.Abs(slider.Value-.70)<1e-7,"nonlooping playback stops exactly at marked out");
    loop.IsChecked=true;
    click(transport);
    bool high=false,wrapped=false;
    var watch=System.Diagnostics.Stopwatch.StartNew();
    while(!wrapped&&watch.Elapsed.TotalSeconds<5){
     high|=slider.Value>.56;
     wrapped=high&&slider.Value<.55;
     await Task.Delay(15);
    }
    RequireMcp(wrapped&&transport.Content.ToString()==playing,"loop returns to marked in while playing");
    click(transport);
    double paused=slider.Value;
    await Task.Delay(140);
    RequireMcp(slider.Value==paused&&transport.Content.ToString()!=playing,"pause stops the frame clock");
   }finally{monitor.Close();}
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&undo.Count==count&&ParityRevision==revision,
    "preview transport and marks do not edit the document");
   Seek(.10);
   click(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"place:source-motion")));
   await wait(()=>Doc.MotionClips.Count==1&&!placingProjectMedia,"media card places the marked HTML overlay");
   var clip=Doc.MotionClips.Single();
   RequireMcp(clip.AssetId=="source-motion"&&Math.Abs(clip.SourceStart-.48)<1e-7&&Math.Abs(clip.Duration-.22)<1e-7&&undo.Count==count+1,
    "placement commits one edit with the exact source range");
   RequireMcp(Save(),"marked overlay saves");
   await Load(project);
   clip=Doc.MotionClips.Single();
   RequireMcp(projectMediaMarks==null&&Math.Abs(clip.SourceStart-.48)<1e-7&&Math.Abs(clip.Duration-.22)<1e-7,
    "only clip timing persists, not preview marks");
   var saved=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(folder,"marked-html.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.17,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.G>pixel.R+70&&pixel.G>pixel.B+70,"finished MP4 starts inside the green marked range, not the red source head");
    }
   });
   OpenProjectMediaLibrary();
   string monitorOnly=Doc.Serialize();
   int historyOnly=undo.Count;
   foreach(string kind in new[]{"audio","video"}){
    string id="preview:"+kind+"-source";
    click(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,id)));
    await wait(()=>projectMediaPreview!=null,"media card opens the "+kind+" source preview");
    var native=projectMediaPreview;
    Func<string,System.Windows.Controls.Button> control=name=>UI.Descendants<System.Windows.Controls.Button>(native).Single(b=>b.Name==name);
    var progress=UI.Descendants<System.Windows.Controls.Slider>(native).Single(b=>b.Name=="SourcePosition");
    var repeat=UI.Descendants<System.Windows.Controls.CheckBox>(native).Single(b=>b.Name=="SourceLoop");
    var playPause=control("SourceTransport");
    RequireMcp(progress.Value==0,"native "+kind+" preview stays paused at zero");
    progress.Value=.26;click(control("SetSourceIn"));
    progress.Value=.65;click(control("SetSourceOut"));
    click(playPause);
    RequireMcp(progress.Value==.26,"native "+kind+" playback restarts at its mark-in");
    string nativePlaying=playPause.Content.ToString();
    await wait(()=>playPause.Content.ToString()!=nativePlaying,"native "+kind+" playback reaches mark-out and pauses");
    RequireMcp(progress.Value==.65&&playPause.IsEnabled,"native "+kind+" stops at mark-out before its true end");
    repeat.IsChecked=true;
    click(playPause);
    bool late=false,wrapped=false;
    var elapsed=System.Diagnostics.Stopwatch.StartNew();
    while(!wrapped&&elapsed.Elapsed.TotalSeconds<8){
     late|=progress.Value>.42;
     wrapped=late&&progress.Value<.36;
     await Task.Delay(15);
    }
    RequireMcp(wrapped&&playPause.Content.ToString()==nativePlaying,"native "+kind+" loops within its marked range");
    click(playPause);
    double paused=progress.Value;
    await Task.Delay(140);
    RequireMcp(progress.Value==paused,"native "+kind+" pause stops the source clock");
    native.Close();
   }
   RequireMcp(SameProjectJson(Doc.Serialize(),monitorOnly)&&undo.Count==historyOnly,"native source transport only edits its preview state");
  }

  internal async Task VerifyDeleteMotionLayer(string folder){
   string project=Path.Combine(folder,"delete-motion.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    htmlPath=Path.Combine(folder,"source.html"),soundPath=Path.Combine(folder,"sound.wav");
   string html="<!doctype html><style>body{margin:0;background:lime}</style>";
   File.WriteAllText(htmlPath,html);
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=840:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(soundPath),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    doc.Assets.Add(new ProjectMedia{Id="shared-motion",Name="Shared",Kind="animation",FileName="source.html",PortablePath=htmlPath});
    foreach(bool removed in new[]{true,false}){
     string id=removed?"removed":"kept";
     doc.MotionClips.Add(new HtmlMotionClip{Id=id,Name=id,Html=html,AssetId="shared-motion",Framed=removed,AudioId=id+"-audio",
      Start=removed?.1:.55,Duration=.35,SourceDuration=.35});
     doc.AudioClips.Add(new AudioClip{Id=id+"-audio",Path=soundPath,Volume=.6,SourceDuration=1,Kind="effect"});
    }
    ProjectMotion.SyncSoundtracks(doc);
    doc.Save(project);
   });
   await Load(project);
   SelectMotionLayer("removed");
   string state=Doc.Serialize();
   byte[] beforeSave=File.ReadAllBytes(project);
   string asset=ProjectAssetPath(Doc.Assets.Single(),ProjectMediaDirectory(Doc));
   int history=undo.Count;
   Action verify=()=>{
    RequireMcp(undo.Count==history+1&&Doc.MotionClips.Single().Id=="kept"&&Doc.AudioClips.Single().Id=="kept-audio"&&
     Doc.Assets.Single().Id=="shared-motion"&&File.ReadAllText(asset)==html&&File.Exists(soundPath)&&
     Doc.Cuts.Count==1&&Doc.Length==1&&tab=="画面"&&File.ReadAllBytes(project).SequenceEqual(beforeSave),
     "one deletion removes only the selected layer and its bound audio from the timeline");
   };
   UI.Descendants<System.Windows.Controls.Button>(inspector).Single(b=>b.Name=="DeleteMotionLayer").
    RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   verify();
   History(false);
   RequireMcp(undo.Count==history&&SameProjectJson(Doc.Serialize(),state),"one undo restores the layer, trim and linked audio");
   SelectMotionLayer("removed");
   var keyTarget=Find<System.Windows.Controls.Button>("ProjectMenu");
   keyTarget.Focus();
   keyTarget.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
    System.Windows.PresentationSource.FromVisual(keyTarget),0,System.Windows.Input.Key.Delete){
     RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
   verify();
   RequireMcp(Save(),"manual save succeeds after keyboard deletion");
   await Load(project);
   RequireMcp(Doc.MotionClips.Single().Id=="kept"&&Doc.AudioClips.Single().Id=="kept-audio"&&
    Doc.Assets.Single().Id=="shared-motion"&&File.Exists(asset),"reopening preserves the retained timeline and shared asset");
   var snapshot=Doc;
   await Task.Run(()=>{
    string output=Path.Combine(folder,"after-delete.mp4");
    StudioRenderer.Export(snapshot,output,90,20,(_,message)=>{},CancellationToken.None);
    foreach(double time in new[]{.2,.7}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var color=frame.GetPixel(frame.Width/2,frame.Height/2);
      RequireMcp(time<.5?color.G<30:color.G>170&&color.R<45,"MP4 reflects deletion of only the selected overlay: "+time+" "+color);
     }
    }
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,.19,840)<.003&&SystemTone(pcm,.65,840)>.015,"deleted soundtrack is silent while the other motion's soundtrack plays");
   });
  }

  internal async Task VerifyMotionLayerLayout(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),sound=Path.Combine(folder,"sound.wav"),project=Path.Combine(folder,"layout.dogscwin");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=790:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(sound),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.Frame="none";doc.Style.AutoZoom=false;
    string html="<!doctype html><style>body{margin:0}div{position:absolute;left:35%;width:30%;top:10%;height:80%;background:red}</style><div></div>";
    doc.MotionClips.Add(new HtmlMotionClip{Id="edited",Name="Edited",Html=html,Start=.1,Duration=.5,SourceDuration=.5,AudioId="score"});
    doc.MotionClips.Add(new HtmlMotionClip{Id="legacy",Name="Legacy",Html=html,Start=.65,Duration=.15,SourceDuration=.15,Width=.03});
    doc.AudioClips.Add(new AudioClip{Id="score",Path=sound,Kind="effect",SourceDuration=1,Volume=.8,FadeIn=.02,FadeOut=.03});
    ProjectMotion.SyncSoundtracks(doc);
    doc.Save(project);
   });
   await Load(project);
   string size=AgentUi("Size","大小"),opacity=AgentUi("Opacity","不透明度"),volume=AgentUi("Volume","音量");
   Func<string,System.Windows.Controls.Slider> slider=tag=>UI.Descendants<System.Windows.Controls.Slider>(inspector).
    Single(control=>Equals(control.Tag,tag));
   SelectMotionLayer("legacy");
   RequireMcp(slider(size).Value==.03&&!UI.Descendants<System.Windows.Controls.Slider>(inspector).Any(control=>Equals(control.Tag,volume)),
    "legacy narrow overlay stays unchanged and a silent overlay has no volume control");
   SelectMotionLayer("edited");
   var positionBox=UI.Descendants<System.Windows.Controls.TextBox>(inspector).First(box=>box.Text=="50%");
   positionBox.Text="75%";
   int depth=undo.Count;
   positionBox.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,0,positionBox,null){
    RoutedEvent=System.Windows.Input.Keyboard.LostKeyboardFocusEvent});
   slider(size).Value=1.8;slider(opacity).Value=50;slider(volume).Value=35;
   var clip=Doc.MotionClips.Single(m=>m.Id=="edited");
   RequireMcp(undo.Count==depth+4&&clip.X==.75&&clip.Y==.5&&clip.Width==1.8&&clip.Opacity==.5&&
    Doc.AudioClips.Single().Volume==.35,"four native controls edit layout and linked audio");
   History(false);
   RequireMcp(Doc.AudioClips.Single().Volume==.8&&undo.Count==depth+3,"one undo restores volume");
   SelectMotionLayer("edited");slider(volume).Value=35;
   RequireMcp(Save(),"size above the previous maximum saves");
   await Load(project);
   clip=Doc.MotionClips.Single(m=>m.Id=="edited");
   var audio=Doc.AudioClips.Single();
   RequireMcp(clip.Width==1.8&&clip.X==.75&&clip.Opacity==.5&&clip.Start==.1&&clip.Duration==.5&&
    Doc.MotionClips.Single(m=>m.Id=="legacy").Width==.03&&audio.Volume==.35&&audio.FadeIn==.02&&audio.FadeOut==.03,
    "layout, audio and legacy width survive reopening");
   var snapshot=Doc;
   await Task.Run(()=>{
    string output=Path.Combine(folder,"layer-layout.mp4");
    StudioRenderer.Export(snapshot,output,90,20,(_,message)=>{},CancellationToken.None);
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,.25,160)))
    using(var frame=new System.Drawing.Bitmap(bytes)){
     var outside=frame.GetPixel(35,45);var stripe=frame.GetPixel(118,45);
     RequireMcp(outside.R<35&&stripe.R>95&&stripe.R<165&&stripe.G<55,
      "MP4 has the moved, scaled, half-opacity stripe: "+outside+" "+stripe);
    }
    double tone=SystemTone(DecodeSystemAudio(output),.26,790);
    RequireMcp(tone>.015&&tone<.055,"export reflects the reduced motion volume: "+tone);
   });
  }

  internal async Task VerifyRestoreMotionTemplate(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),cameraPath=Path.Combine(folder,"camera.mp4"),
    soundPath=Path.Combine(folder,"sound.wav"),project=Path.Combine(folder,"template.dogscwin");
   string markup="<!doctype html><style>body{margin:0;background:lime}</style>";
   string template=markup+"<meta name='dogsc-duration' content='2'>"+
    "<script type='application/json' id='dogsc-camera-slot'>{\"x\":0.10,\"y\":0.15,\"width\":0.25,\"height\":0.25,"+
    "\"aspect\":1.7777777778,\"radius\":0,\"aboveGraphics\":true}</script>";
   await Task.Run(()=>{
    foreach(var path in new[]{screen,cameraPath})
     StudioMedia.Run("-v error -n -f lavfi -i color=c="+(path==screen?"black":"red")+
      ":s=160x90:r=30:d=1.6 -c:v libx264 -pix_fmt yuv420p "+Media.Q(path),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=760:sample_rate=48000:duration=2 -c:a pcm_s16le "+Media.Q(soundPath),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.AutoZoom=false;
    var camera=ProjectVideo.Probe(cameraPath);
    camera.IsCamera=true;camera.Duration=doc.Length;
    doc.VideoClips.Add(camera);
    var clip=new HtmlMotionClip{Id="timed",Name="Timed",Html=template,Start=.8,Duration=.2,
     SourceStart=.4,SourceDuration=.8,PlaybackRate=2,X=.66,Y=.7,Width=.45,AudioId="manual",CustomSoundtrack=true};
    clip.Properties["title"]="keep";
    var slot=ReadMotionCameraSlot(template);
    slot["x"]=.55;
    clip.CameraSlot=slot;
    doc.MotionClips.Add(clip);
    doc.MotionClips.Add(new HtmlMotionClip{Id="untimed",Name="Untimed",Html=markup,Start=.1,Duration=.15,SourceStart=.25,
     SourceDuration=.4,X=.6,Y=.66,Width=.4,CameraSlot=slot});
    doc.AudioClips.Add(new AudioClip{Id="manual",Path=soundPath,Kind="effect",SourceDuration=2,Volume=.7,FadeIn=.04,FadeOut=.05});
    ProjectMotion.SyncSoundtracks(doc);
    doc.Save(project);
   });
   await Load(project);
   SelectMotionLayer("timed");
   Action restore=()=>FindRestoreMotionTemplate().RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   int depth=undo.Count;
   restore();
   var clipAfter=Doc.MotionClips.Single(c=>c.Id=="timed");
   var audio=Doc.AudioClips.Single(a=>a.Id=="manual");
   RequireMcp(undo.Count==depth+1&&clipAfter.X==.5&&clipAfter.Y==.5&&clipAfter.Width==1&&
    clipAfter.PlaybackRate==2&&clipAfter.SourceStart==0&&clipAfter.SourceDuration==2&&
    Math.Abs(clipAfter.End-Doc.Length)<1e-8&&Math.Abs(McpNumber(clipAfter.CameraSlot,"x")-.1)<1e-8&&
    Equals(clipAfter.Properties["title"],"keep")&&audio.SourceStart==0&&audio.Duration==clipAfter.Duration&&
    audio.Volume==.7&&audio.FadeIn==.04&&audio.FadeOut==.05,"template restore uses playback rate and program cap, preserving the custom mix");
   string rev=ParityRevision;
   restore();
   RequireMcp(ParityRevision==rev&&undo.Count==depth+1,"repeated restore is a no-op");
   History(false);
   RequireMcp(Doc.MotionClips.Single(c=>c.Id=="timed").SourceStart==.4&&
    Doc.AudioClips.Single(a=>a.Id=="manual").SourceStart==.4&&undo.Count==depth,"one undo restores previous trim and sound");
   SelectMotionLayer("untimed");restore();
   var untimed=Doc.MotionClips.Single(c=>c.Id=="untimed");
   RequireMcp(untimed.Width==1&&untimed.X==.5&&untimed.Y==.5&&untimed.CameraSlot==null&&
    untimed.Start==.1&&untimed.Duration==.15&&untimed.SourceStart==.25,"template without duration restores layout and removes its custom slot without trimming");
   SelectMotionLayer("timed");restore();
   RequireMcp(Save(),"template restore saves");
   await Load(project);
   clipAfter=Doc.MotionClips.Single(c=>c.Id=="timed");
   var cameraAfter=Doc.VideoClips.Single(c=>c.IsCamera);
   var placement=ActiveCameraSlot(Doc,1.4,160,90,cameraAfter);
   RequireMcp(clipAfter.End==Doc.Length&&placement!=null&&Math.Abs(placement.Rect.Left-16)<.01&&
    Math.Abs(placement.Rect.Top-13.5)<.01&&Math.Abs(placement.Rect.Width-40)<.01,
    "saved project still places the camera at the restored location during the extended tail");
   var snapshot=Doc;
   await Task.Run(()=>{
    string output=Path.Combine(folder,"restored.mp4");
    StudioRenderer.Export(snapshot,output,90,20,(_,message)=>{},CancellationToken.None);
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,1.35,160)))
    using(var frame=new System.Drawing.Bitmap(bytes)){
     var green=frame.GetPixel(105,42);
     var red=frame.GetPixel(30,23);
     RequireMcp(green.G>160&&green.R<60&&red.R>160&&red.G<60,
      "finished MP4 shows restored motion and camera at the extended tail: "+green+" "+red);
    }
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,1.36,760,.08)>.015&&SystemTone(pcm,.65,760,.08)<.003,
     "custom soundtrack follows the extended overlay and does not play before it");
   });
  }

  System.Windows.Controls.Button FindRestoreMotionTemplate(){
   return UI.Descendants<System.Windows.Controls.Button>(inspector).Single(b=>b.Name=="RestoreMotionTemplate");
  }

  internal async Task VerifyProjectMotionParameters(string folder){
   string screen=Path.Combine(folder,"screen.mp4"),project=Path.Combine(folder,"parameters.dogscwin"),source=Path.Combine(folder,"parameters.html");
   string html="<!doctype html><meta name='dogsc-duration' content='0.5'><style>body{margin:0;background:black}"+
    ".box{position:absolute;top:0;bottom:0;width:25%}</style>"+
    "<div id='base' class='box'></div><div id='text' class='box' style='left:25%'></div>"+
    "<div id='number' class='box' style='left:50%'></div><div id='flag' class='box' style='left:75%'></div>"+
    "<script type='application/json' id='dogsc-params'>{\"headline\":\"default\",\"amount\":1.5,\"visible\":true,\"accent\":\"#FF0000\",\"ignored\":{}}</script>"+
    "<script>window.dogsc={params(p){document.getElementById('base').style.background=p.accent;"+
    "document.getElementById('text').style.background=p.headline==='default'?'lime':'blue';"+
    "document.getElementById('number').style.background=p.amount===2.75?'lime':'red';"+
    "document.getElementById('flag').style.background=p.visible?'red':'lime';}};</script>";
   File.WriteAllText(source,html);
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=1 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.AutoZoom=false;
    doc.Save(project);
   });
   await Load(project);
   Doc.Assets.Add(new ProjectMedia{Id="parameters",Name="Parameters",Kind="animation",FileName="parameters.html",PortablePath=source});
   await PlaceProjectMediaAt("parameters",0,animationMain:true);
   await PlaceProjectMediaAt("parameters",.7);
   var main=Doc.MotionClips.Single(m=>m.MainId!=null);
   var overlay=Doc.MotionClips.Single(m=>m.MainId==null);
   overlay.Framed=true;
   SelectMotionLayer(overlay.Id);
   RequireMcp(UI.Descendants<System.Windows.Controls.TextBox>(inspector).Any(b=>Equals(b.Tag,"motion-param:headline")),
    "framed overlay exposes declared fields");
   selectedCut=Doc.Cuts.FindIndex(c=>c.Id==main.MainId);
   selectedMotionLayerId=null;BuildInspector();
   Func<string,System.Windows.Controls.TextBox> field=key=>UI.Descendants<System.Windows.Controls.TextBox>(inspector).
    Single(b=>Equals(b.Tag,key));
   Action<string,string> edit=(key,value)=>{
    var box=field(key);box.Text=value;
    box.RaiseEvent(new System.Windows.Input.KeyboardFocusChangedEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,0,box,null){
     RoutedEvent=System.Windows.Input.Keyboard.LostKeyboardFocusEvent});
   };
   int depth=undo.Count;
   edit("motion-param:amount","NaN");
   RequireMcp(undo.Count==depth&&field("motion-param:amount").Text=="1.5"&&
    !UI.Descendants<System.Windows.Controls.TextBox>(inspector).Any(b=>Equals(b.Tag,"motion-param:ignored")),"invalid numeric edit and unsupported declaration are ignored");
   edit("motion-param:headline","author");
   edit("motion-param:amount","2.75");
   var toggle=UI.Descendants<System.Windows.Controls.CheckBox>(inspector).Single(b=>Equals(b.Tag,"motion-param:visible"));
   toggle.IsChecked=false;toggle.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   edit("color:accent","#00FF00");
   RequireMcp(undo.Count==depth+4&&Equals(main.Properties["headline"],"author")&&Equals(main.Properties["accent"],"#00FF00")&&
    Equals(overlay.Properties["headline"],"default"),"four native controls edit only the selected clip");
   edit("motion-param:headline","");
   RequireMcp(!main.Properties.ContainsKey("headline")&&undo.Count==depth+5&&field("motion-param:headline").Text=="default",
    "clearing text removes the override and restores the declared default");
   History(false);
   main=Doc.MotionClips.Single(m=>m.MainId!=null);
   RequireMcp(Equals(main.Properties["headline"],"author")&&undo.Count==depth+4,"one undo restores the previous text override");
   selectedCut=Doc.Cuts.FindIndex(c=>c.Id==main.MainId);
   BuildInspector();edit("motion-param:headline","");
   RequireMcp(Save(),"parameter overrides save through the editor");
   await Load(project);
   main=Doc.MotionClips.Single(m=>m.MainId!=null);
   RequireMcp(!main.Properties.ContainsKey("headline")&&Convert.ToDouble(main.Properties["amount"])==2.75&&
    Equals(main.Properties["visible"],false)&&Equals(main.Properties["accent"],"#00FF00"),"saved overrides and omitted fallback survive reopening");
   var snapshot=Doc;
   await Task.Run(()=>{
    Action<System.Drawing.Bitmap> check=frame=>{
     foreach(double x in new[]{.125,.375,.625,.875}){
      var pixel=frame.GetPixel((int)(frame.Width*x),frame.Height/2);
      RequireMcp(pixel.G>180&&pixel.R<50&&pixel.B<50,"rendered parameter region at "+x+": "+pixel);
     }
    };
    using(var frame=ProjectMotion.Decode(MotionBrowser.Render(main.Html,.2,160,90,main.Properties)))check(frame);
    string output=Path.Combine(folder,"parameters.mp4");
    StudioRenderer.Export(snapshot,output,90,20,(_,message)=>{},CancellationToken.None);
    using(var bytes=new MemoryStream(StudioMedia.Frame(output,.2,160)))
    using(var frame=new System.Drawing.Bitmap(bytes))check(frame);
   });
  }

  internal async Task VerifyProjectMotionRelink(string folder){
   string project=Path.Combine(folder,"motion.dogscwin"),screen=Path.Combine(folder,"screen.mp4"),
    original=Path.Combine(folder,"original.html"),replacement=Path.Combine(folder,"replacement.html"),
    bad=Path.Combine(folder,"invalid.html"),tone=Path.Combine(folder,"score.wav");
   string html="<!doctype html><meta name='dogsc-duration' content='1'><style>body{margin:0;background:lime}"+
    "#accent{position:absolute;left:40%;top:40%;width:20%;height:20%;background:#f00}</style>"+
    "<div id='accent'></div><span data-param='headline'>default</span>"+
    "<script type='application/json' id='dogsc-params'>{\"headline\":\"new default\"}</script>";
   File.WriteAllText(original,html.Replace("background:lime","background:magenta"));
   File.WriteAllText(replacement,html);
   File.WriteAllBytes(bad,new byte[]{255,255,255});
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=black:s=160x90:r=30:d=2 -c:v libx264 -pix_fmt yuv420p "+Media.Q(screen),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=930:sample_rate=48000:duration=1 -c:a pcm_s16le "+Media.Q(tone),CancellationToken.None);
    var doc=StudioMedia.Import(screen);
    doc.Style.Padding=doc.Style.Radius=doc.Style.Shadow=0;doc.Style.AutoZoom=false;
    doc.Save(project);
   });
   await Load(project);
   OpenProjectMediaLibrary();
   var asset=new ProjectMedia{Id="motion-relink",Name="Motion relink",Kind="animation",FileName="original.html",PortablePath=original};
   Doc.Assets.Add(asset);
   await PlaceProjectMediaAt(asset.Id,0,animationMain:true);
   await PlaceProjectMediaAt(asset.Id,1.2);
   var main=Doc.MotionClips.Single(m=>m.MainId!=null);
   main.Properties["headline"]="author";
   main.ElementEdits["#accent"]=new Dictionary<string,object>{{"hidden",true}};
   main.AudioId="authored-score";main.CustomSoundtrack=true;
   Doc.AudioClips.Add(new AudioClip{Id=main.AudioId,Path=tone,Kind="effect",Start=main.Start,Duration=main.Duration,
    SourceDuration=1,Volume=.7,FadeIn=.08,FadeOut=.09});
   var ids=Doc.MotionClips.Select(m=>m.Id).ToArray();
   string before=Doc.Serialize(),rev=ParityRevision;
   int depth=undo.Count;
   File.Move(original,original+".moved");
   OpenProjectMediaLibrary();
   var rows=ManualProjectMediaRows();
   RequireMcp(rows.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"relink:"+asset.Id)).IsEnabled&&
    !rows.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Tag,"preview:"+asset.Id)).IsEnabled,
    "missing HTML has a WPF relink control and its source preview is disabled");
   var item=MediaView(asset,ProjectMediaDirectory(Doc),"project");
   bool rejected=false;
   try{await RelinkProjectMedia(item,bad);}catch(System.Text.DecoderFallbackException){rejected=true;}
   RequireMcp(rejected&&ParityRevision==rev&&undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"invalid HTML does not change the timeline");
   await RelinkProjectMedia(item,replacement);
   RequireMcp(undo.Count==depth+1&&Doc.MotionClips.All(m=>m.Html==html&&m.AssetId==asset.Id)&&
    Doc.MotionClips.Select(m=>m.Id).SequenceEqual(ids),"one relink updates both placements while preserving asset and clip IDs");
   var poster=DescribeProjectMediaPreview(asset.Id);
   await Task.Run(()=>LoadProjectMediaPreview(poster));
   var bitmap=new System.Windows.Media.Imaging.FormatConvertedBitmap(poster.Poster,System.Windows.Media.PixelFormats.Bgra32,null,0);
   byte[] pixel=new byte[4];
   bitmap.CopyPixels(new System.Windows.Int32Rect(8,bitmap.PixelHeight/2,1,1),pixel,4,0);
   RequireMcp(pixel[1]>200&&pixel[2]<30,"library source preview uses the new HTML");
   Find<System.Windows.Controls.Button>("Undo").RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   RequireMcp(undo.Count==depth&&SameProjectJson(Doc.Serialize(),before),"one undo restores old HTML and missing source");
   await RelinkProjectMedia(item,replacement);
   RequireMcp(Save(),"manual save persists the HTML relink");
   await Load(project);
   main=Doc.MotionClips.Single(m=>m.MainId!=null);
   var audio=Doc.AudioClips.Single(a=>a.Id==main.AudioId);
   RequireMcp(main.Duration==1&&Equals(main.Properties["headline"],"author")&&
    Equals(Map(main.ElementEdits["#accent"])["hidden"],true)&&audio.Volume==.7&&audio.FadeIn==.08&&audio.FadeOut==.09&&
    Doc.MotionClips.All(m=>m.Html==html&&File.Exists(MotionAssetPath(Doc,m))),"saved HTML, authored edits and soundtrack survive reopening");
   var docAfter=Doc;
   await Task.Run(()=>{
    string output=Path.Combine(folder,"motion-relinked.mp4");
    StudioRenderer.Export(docAfter,output,90,30,(_,message)=>{},CancellationToken.None);
    foreach(double time in new[]{.3,1.5}){
     using(var bytes=new MemoryStream(StudioMedia.Frame(output,time,160)))
     using(var frame=new System.Drawing.Bitmap(bytes)){
      var background=frame.GetPixel(frame.Width/4,frame.Height/2);
      var center=frame.GetPixel(frame.Width/2,frame.Height/2);
      RequireMcp(background.G>170&&background.R<60&&
       (time<1?center.G>170&&center.R<60:center.R>170&&center.G<60),
       "the new HTML appears in both placements and the main clip still hides its edited element: "+time+" "+background+" "+center);
     }
    }
    RequireMcp(SystemTone(DecodeSystemAudio(output),.35,930)>.015,"manual soundtrack is audible in the relinked MP4");
   });
  }

  async Task VerifyManualProjectMediaLibrary(string folder,string video,string image){
   string root=Path.Combine(folder,"manual-project-media");
   Directory.CreateDirectory(root);
   string project=Path.Combine(root,"manual.dogscwin"),invalid=Path.Combine(root,"not-media.txt");
   File.WriteAllText(invalid,"Fixture for an unsupported file");
   var source=await Task.Run(()=>StudioMedia.Import(video));
   source.Save(project);
   dirty=false;await Load(project);
   RequireMcp(mcpPipe==null,"manual import test starts without an MCP connection");
   OpenProjectMediaLibrary();
   string before=Doc.Serialize();
   bool rejected=false;
   try{await ImportProjectMediaManually(new[]{image,invalid});}catch(ArgumentException){rejected=true;}
   RequireMcp(rejected&&SameProjectJson(Doc.Serialize(),before)&&undo.Count==0,"unsupported files reject the whole manual batch before editing");
   await ImportProjectMediaManually(new[]{image,video});
   RequireMcp(mcpPipe==null&&Doc.Assets.Count==2&&Doc.Cuts.Count==source.Cuts.Count&&undo.Count==1,
    "manual multi-select import works without MCP, does not place clips, and adds one history entry");
   RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Count(t=>t.Tag is string)==2,
    "both imported assets are visible in the actual inspector");
   var filter=inspector.Children.OfType<System.Windows.Controls.ComboBox>().Single(c=>c.Name=="ProjectMediaFilter");
   filter.SelectedIndex=1;
   var imageAsset=Doc.Assets.Single(a=>a.Kind=="image");
   RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single().Tag.Equals(imageAsset.Id),
    "project media filter immediately narrows the visible rows to images");
   await ImportProjectMediaManually(new[]{image});
   RequireMcp(undo.Count==1&&projectMediaFilter==1&&Doc.Assets.Count==2,"manual retry neither duplicates the entry nor resets the filter");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),before)&&ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().All(t=>t.Tag==null),
    "one undo restores the empty asset bin and visible rows");
   History(true);
   RequireMcp(Save(),"manual imports save with the project");
   await Load(project);
   OpenProjectMediaLibrary();
   RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Count(t=>t.Tag is string)==2&&
    Doc.Assets.All(a=>File.Exists(a.PortablePath)), "saved manual imports reappear in the inspector from portable copies");
   string gone=Doc.Assets.Single(a=>a.Kind=="image").PortablePath;
   File.Move(gone,Path.Combine(root,"unavailable-image.png"));
   OpenProjectMediaLibrary();
   string missingLabel="\u6587\u4ef6\u7f3a\u5931";
   RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.TextBlock>().Single(t=>Equals(t.Tag,imageAsset.Id)).Text.Contains(missingLabel),
    "missing project media is labeled instead of being silently omitted");
   File.Move(Path.Combine(root,"unavailable-image.png"),gone);
  }

  internal async Task VerifyManualPlacementRemovalSmoke(string folder){
   string source=Path.Combine(folder,"screen.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i testsrc2=size=160x90:rate=30:d=4 -an -c:v libx264 -pix_fmt yuv420p "+
    Media.Q(source),CancellationToken.None));
   await VerifyManualProjectPlacement(folder,source,null,true);
  }

  async Task VerifyManualProjectPlacement(string folder,string screen,Process client,bool removalOnly=false){
   string root=Path.Combine(folder,"manual-media-placement");
   Directory.CreateDirectory(root);
   string project=Path.Combine(root,"place.dogscwin"),video=Path.Combine(root,"green.mp4"),
    audio=Path.Combine(root,"tone.wav"),image=Path.Combine(root,"red.png");
   await Task.Run(()=>{
    StudioMedia.Run("-v error -n -f lavfi -i color=c=lime:s=160x90:r=30:d=0.65 -vf "+Media.Q("drawbox=c=magenta:t=fill:enable=gte(t\\,0.3)")+" -c:v libx264 -pix_fmt yuv420p "+Media.Q(video),CancellationToken.None);
    StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=873:sample_rate=48000:duration=0.3 "+
     "-f lavfi -i sine=frequency=1140:sample_rate=48000:duration=0.4 -filter_complex concat=n=2:v=0:a=1 -c:a pcm_s16le "+
     Media.Q(audio),CancellationToken.None);
    using(var bitmap=new System.Drawing.Bitmap(100,100)){
     using(var graphics=System.Drawing.Graphics.FromImage(bitmap))graphics.Clear(System.Drawing.Color.Red);
     bitmap.Save(image,System.Drawing.Imaging.ImageFormat.Png);
    }
    var sample=StudioMedia.Import(screen);
    sample.Style.AutoZoom=false;sample.Style.Follow=false;sample.Style.IsMicrophoneMuted=true;
    sample.Style.Padding=0;sample.Style.Radius=0;sample.Style.Shadow=0;
    sample.Save(project);
   });
   dirty=false;await Load(project);
   OpenProjectMediaLibrary();
   await ImportProjectMediaManually(new[]{video,audio,image});
   var ids=Doc.Assets.ToDictionary(asset=>asset.Kind,asset=>asset.Id);
   RequireMcp(mcpPipe==null&&ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>().Count(b=>b.IsEnabled&&Convert.ToString(b.Tag).StartsWith("place:",StringComparison.Ordinal))==3,
    "manual library exposes all three placement controls while MCP is off");
   string beforePreview=Doc.Serialize(),previewRevision=ParityRevision;
   int previewUndo=undo.Count;
   double previewPosition=position;
   foreach(string kind in new[]{"image","video","audio"}){
    RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>()
     .Single(b=>Equals(b.Tag,"preview:"+ids[kind])).IsEnabled,"supported source has a preview button while MCP is off");
    var source=DescribeProjectMediaPreview(ids[kind]);
    await Task.Run(()=>LoadProjectMediaPreview(source));
    var monitor=BuildProjectMediaPreview(source);
    try{
     var panel=(System.Windows.Controls.DockPanel)monitor.Content;
     var transport=panel.Children.OfType<System.Windows.Controls.StackPanel>().SingleOrDefault();
     if(kind=="image"){
      RequireMcp(transport==null&&panel.Children.OfType<System.Windows.Controls.Image>().Single().Source==source.Poster,
       "still image displays without playback controls");
     }else{
      var slider=transport.Children.OfType<System.Windows.Controls.Slider>().Single();
      var player=panel.Children.OfType<System.Windows.Controls.Grid>().Single().Children.OfType<System.Windows.Controls.MediaElement>().Single();
      RequireMcp(slider.Value==0&&Math.Abs(slider.Maximum-(kind=="audio"?.7:source.Duration))<.02&&slider.Maximum>.5&&player.Source==null,
       "timed preview opens paused at zero with a probed duration");
     }
     if(source.Poster!=null){
      var converted=new System.Windows.Media.Imaging.FormatConvertedBitmap(source.Poster,System.Windows.Media.PixelFormats.Bgra32,null,0);
      byte[] pixel=new byte[4];
      converted.CopyPixels(new System.Windows.Int32Rect(converted.PixelWidth/2,converted.PixelHeight/2,1,1),pixel,4,0);
      RequireMcp(kind=="image"?pixel[2]>180&&pixel[1]<50:pixel[1]>180&&pixel[2]<50,
       "the visible poster decodes actual imported media pixels");
      var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
      encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(source.Poster));
      using(var proof=File.Create(Path.Combine(root,"source-"+kind+".png")))encoder.Save(proof);
     }
    }finally{monitor.Close();}
   }
   RequireMcp(SameProjectJson(Doc.Serialize(),beforePreview)&&ParityRevision==previewRevision&&undo.Count==previewUndo&&position==previewPosition,
    "preview and closing do not change the project, revision, undo or timeline playhead");
   int count=undo.Count;
   double initial=Doc.Length;
   Seek(.14);await PlaceProjectMediaAtPlayhead(ids["audio"]);
   RequireMcp(Math.Abs(Doc.AudioClips.Single().Start-.14)<1e-7,"the add button still places audio at the playhead");
   History(false);
   RequireMcp(undo.Count==count&&Doc.AudioClips.Count==0,"button placement still supports single-step undo");
   var zoom=Find<System.Windows.Controls.Slider>("TimelineScale");
   double scale=zoom.Value;
   zoom.Value=2;
   string id;double time,top,bottom;bool videoOverlay;
   Func<double,double,System.Windows.Point> hit=(seconds,y)=>new System.Windows.Point(seconds/Doc.Length*timeline.Width,y);
   Func<string,System.Windows.DataObject> card=kind=>LibraryDragData(ProjectMediaDragFormat,mcpSession,ids[kind]);
   var main=hit(.4,RecordingLaneTop+3);
   RequireMcp(!ProjectMediaDropTarget(card("audio"),main,out id,out time,out top,out bottom,out videoOverlay)&&
    !ProjectMediaDropTarget(LibraryDragData(ProjectMediaDragFormat,"stale",ids["video"]),main,out id,out time,out top,out bottom,out videoOverlay)&&
    !ProjectMediaDropTarget(RecordingDragData(mcpSession,ids["video"]),main,out id,out time,out top,out bottom,out videoOverlay)&&undo.Count==count,
    "wrong lane, stale session and incompatible payload reject without modifying the project");
   Seek(.1);
   RequireMcp(ProjectMediaDropTarget(card("video"),main,out id,out time,out top,out bottom,out videoOverlay)&&!videoOverlay&&Math.Abs(time-.4)<1e-7,
    "zoomed video drag maps to the pointer instead of the playhead");
   await PlaceProjectMediaAt(id,time);
   RequireMcp(Doc.Cuts.Count==3&&Math.Abs(Doc.Cuts[0].Length-.4)<1e-7&&Doc.Length>initial+.6&&undo.Count==count+1,
    "library video inserts and ripples on the main track as a single edit");
   string afterVideo=Doc.Serialize();
   Seek(.22);
   RequireMcp(ProjectMediaDropTarget(card("audio"),hit(.14,projectMediaDropTop+ProjectMediaDropRowHeight+3),out id,out time,out top,out bottom,out videoOverlay),
    "the new audio row accepts a drop even with no audio clips");
   await PlaceProjectMediaAt(id,time);
   RequireMcp(Math.Abs(Doc.AudioClips.Single().Start-.14)<1e-7&&Doc.Cuts.Count==3&&undo.Count==count+2,
    "library audio drop adds a separate track without changing main cuts");
   History(false);
   RequireMcp(SameProjectJson(Doc.Serialize(),afterVideo),"one undo reverses only the audio placement");
   History(true);
   Seek(.2);
   RequireMcp(ProjectMediaDropTarget(card("image"),hit(.98,projectMediaDropTop+3),out id,out time,out top,out bottom,out videoOverlay),
    "the new sticker row accepts an image drop without existing stickers");
   await PlaceProjectMediaAt(id,time);
   zoom.Value=scale;
   RequireMcp(Doc.Overlays.Single().Kind=="sticker"&&Math.Abs(Doc.Overlays.Single().Start-.98)<1e-7&&undo.Count==count+3,
    "library image drop places an independent sticker at the pointer");
   RequireMcp(Save(),"manual placements save");
   await Load(project);
   var saved=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(saved.Cuts[1].SourcePath==saved.Assets.Single(a=>a.Kind=="video").PortablePath&&
    saved.AudioClips.Single().Path==saved.Assets.Single(a=>a.Kind=="audio").PortablePath&&saved.Overlays.Count==1,
    "manual placements relink to project-owned media after reopen");
   await Task.Run(()=>{
    string output=Path.Combine(root,"placed.mp4");
    StudioRenderer.Export(saved,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.58,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.G>pixel.R+70&&pixel.G>pixel.B+70,"inserted green video appears in the finished MP4");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(output,1.40,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.R>pixel.G+70&&pixel.R>pixel.B+70,"red sticker appears in the finished MP4");
    }
    RequireMcp(SystemTone(DecodeSystemAudio(output),.27,873)>.007,"manual audio placement is audible in the finished MP4");
   });
   string trimProject=Path.Combine(root,"trimmed.dogscwin");
   // Use the already saved project-owned assets, but start with the original programme.
   Doc.Cuts[0].End=Doc.Cuts[2].End;Doc.Cuts.RemoveRange(1,2);
   Doc.AudioClips.Clear();Doc.Overlays.Clear();
   FilePath=trimProject;RequireMcp(Save(),"trim test starts with a clean saved timeline");
   await Load(trimProject);
   OpenProjectMediaLibrary();
   string beforeTrim=Doc.Serialize(),trimRevision=ParityRevision;
   int trimUndo=undo.Count;
   double trimPosition=position;
   await SetTestProjectMediaMarks(ids["video"],.36,.38);
   bool shortRejected=false;
   try{await PlaceProjectMediaAtPlayhead(ids["video"]);}catch(ArgumentException){shortRejected=true;}
   RequireMcp(shortRejected&&SameProjectJson(Doc.Serialize(),beforeTrim)&&undo.Count==trimUndo,"too-short source selection does not insert the whole file");
   await SetTestProjectMediaMarks(ids["video"],.36,.62);
   RequireMcp(SameProjectJson(Doc.Serialize(),beforeTrim)&&ParityRevision==trimRevision&&undo.Count==trimUndo&&position==trimPosition,
    "source marking and closing are preview state only");
   Seek(.40);await PlaceProjectMediaAtPlayhead(ids["video"]);
   var trimmedCut=Doc.Cuts[1];
   RequireMcp(Math.Abs(trimmedCut.Start-.36)<1e-7&&Math.Abs(trimmedCut.End-.62)<1e-7&&undo.Count==trimUndo+1,
    "button uses exactly the marked video range");
   await SetTestProjectMediaMarks(ids["audio"],.34,.59);
   RequireMcp(ProjectMediaDropTarget(card("audio"),hit(.14,projectMediaDropTop+ProjectMediaDropRowHeight+3),
    out id,out time,out top,out bottom,out videoOverlay),"marked audio targets the new audio row");
   await PlaceProjectMediaAt(id,time);
   var trimmedAudio=Doc.AudioClips.Single();
   RequireMcp(Math.Abs(trimmedAudio.Start-.14)<1e-7&&Math.Abs(trimmedAudio.SourceStart-.34)<1e-7&&
    Math.Abs(trimmedAudio.Duration-.25)<1e-7&&undo.Count==trimUndo+2,"drop uses marked audio offset and length as one edit");
   RequireMcp(Save(),"marked placements save");
   await Load(trimProject);
   RequireMcp(projectMediaMarks==null&&Math.Abs(Doc.Cuts[1].Start-.36)<1e-7&&Math.Abs(Doc.AudioClips.Single().SourceStart-.34)<1e-7,
    "preview marks reset on reload but inserted source offsets are persisted");
   var trimmed=EditDocument.Deserialize(Doc.Serialize());
   await Task.Run(()=>{
    string output=Path.Combine(root,"trimmed.mp4");
    StudioRenderer.Export(trimmed,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.47,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var pixel=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(pixel.R>pixel.G+70&&pixel.B>pixel.G+70,"trimmed MP4 starts on magenta, not the excluded green head");
    }
    var pcm=DecodeSystemAudio(output);
    RequireMcp(SystemTone(pcm,.17,1140)>.007&&SystemTone(pcm,.17,873)<.004&&
     SystemTone(pcm,.42,1140)<.004,"trimmed MP4 excludes the first tone and ends audio at the out point");
   });
   OpenProjectMediaLibrary();
   RequireMcp(ManualProjectMediaRows().Children.OfType<System.Windows.Controls.Button>()
    .Single(b=>Equals(b.Tag,"layer:"+ids["video"])).IsEnabled,"video row exposes an independent overlay button");
   string sourceCuts=EditDocument.Serializer().Serialize(Doc.Cuts);
   double programLength=Doc.Length;
   int overlayUndo=undo.Count;
   await SetTestProjectMediaMarks(ids["video"],.36,.62);
   var lane=hit(.16,ProjectMediaVideoLayerDropTop+3);
   RequireMcp(!ProjectMediaDropTarget(card("audio"),lane,out id,out time,out top,out bottom,out videoOverlay)&&
    ProjectMediaDropTarget(card("video"),lane,out id,out time,out top,out bottom,out videoOverlay)&&videoOverlay&&Math.Abs(time-.16)<1e-7,
    "only a video card targets the dedicated overlay lane and keeps the fractional drop time");
   await PlaceProjectMediaAt(id,time,videoOverlay);
   var layer=Doc.VideoClips.Single();
   RequireMcp(!layer.IsCamera&&Math.Abs(layer.SourceStart-.36)<1e-7&&Math.Abs(layer.Duration-.26)<1e-7&&
    Doc.Length==programLength&&SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts)&&undo.Count==overlayUndo+1,
    "trimmed video overlays the intact main track and uses one undo step");
   string layerId=layer.Id;
   RequireMcp(timeline.Children.OfType<System.Windows.Controls.Border>().Any(b=>Equals(b.Tag,layerId)),
    "overlay has a real selectable timeline bar");
   SelectVideoLayer(layerId,.18);
   RequireMcp(SelectedVideoLayer!=null&&undo.Count==overlayUndo+1,"selecting the overlay does not change its timing");
   Func<string,System.Windows.Controls.TextBox> input=name=>UI.Descendants<System.Windows.Controls.TextBox>(inspector).Single(b=>b.Name==name);
   Action<string> click=name=>inspector.Children.OfType<System.Windows.Controls.Button>().Single(b=>b.Name==name)
    .RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   input("VideoLayerSpeed").Text="2.5";
   click("ApplyVideoLayerSpeed");
   RequireMcp(SelectedVideoLayer!=null&&Math.Abs(SelectedVideoLayer.PlaybackRate-2.5)<1e-8&&
    Math.Abs(SelectedVideoLayer.Duration*SelectedVideoLayer.PlaybackRate-.26)<1e-8&&undo.Count==overlayUndo+2,
     "the native overlay speed control preserves its source duration and checkpoints exactly once");
   History(false);
   SelectVideoLayer(layerId,.18);
   RequireMcp(undo.Count==overlayUndo+1&&Math.Abs(SelectedVideoLayer.PlaybackRate-1)<1e-8,
     "one undo restores the previous overlay speed before timing changes");
   input("VideoLayerDuration").Text="10";
   click("ApplyVideoLayerTiming");
   RequireMcp(undo.Count==overlayUndo+1&&Math.Abs(SelectedVideoLayer.Duration-.26)<1e-7,
    "out-of-range manual timing is not applied or checkpointed");
   input("VideoLayerStart").Text="0.20";input("VideoLayerSource").Text="0.39";input("VideoLayerDuration").Text="0.17";
   click("ApplyVideoLayerTiming");
   RequireMcp(undo.Count==overlayUndo+2&&Math.Abs(SelectedVideoLayer.Start-.20)<1e-7&&
    Math.Abs(SelectedVideoLayer.SourceStart-.39)<1e-7&&Math.Abs(SelectedVideoLayer.Duration-.17)<1e-7&&
    SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts),"the actual inspector applies all timing fields in one edit");
   History(false);
   RequireMcp(Math.Abs(Doc.VideoClips.Single().Start-.16)<1e-7,"undo restores previous overlay timing");
   History(true);
   SelectVideoLayer(layerId,.2);
   click("RemoveVideoLayer");
   string cutsAfterRemoval=EditDocument.Serializer().Serialize(Doc.Cuts);
   bool sourceRetained=File.Exists(layer.Path),programRetained=SameProjectJson(cutsAfterRemoval,sourceCuts);
   if(removalOnly||cutsAfterRemoval!=sourceCuts||Doc.VideoClips.Count!=0||!sourceRetained||!programRetained)
    File.WriteAllText(Path.Combine(root,"overlay-removal-diagnostics.json"),EditDocument.Serializer().Serialize(new{
     overlays=Doc.VideoClips.Count,sourceRetained,programRetained,serializedEqual=cutsAfterRemoval==sourceCuts,before=sourceCuts,after=cutsAfterRemoval}));
   RequireMcp(Doc.VideoClips.Count==0&&sourceRetained&&programRetained,
    "manual removal clears only the overlay, leaving its source and the programme ("+Doc.VideoClips.Count+", "+sourceRetained+", "+programRetained+")");
   History(false);
   RequireMcp(Math.Abs(Doc.VideoClips.Single().Start-.20)<1e-7,"undo restores the manually removed overlay");
   if(removalOnly)return;
   History(false);
   History(false);
   RequireMcp(Doc.VideoClips.Count==0,"undo removes just the video overlay");
   History(true);History(true);
   SelectVideoLayer(layerId,.2);
   bool oldSnap=snap;
   snap=false;
   int gestureUndo=undo.Count;
   TestVideoLayerGesture(layerId,"MoveVideoLayer",.08,true);
   RequireMcp(undo.Count==gestureUndo&&Math.Abs(SelectedVideoLayer.Start-.20)<1e-7,"canceling a drag leaves the edit and undo unchanged");
   TestVideoLayerGesture(layerId,"MoveVideoLayer",.10,false);
   RequireMcp(undo.Count==gestureUndo+1&&Math.Abs(SelectedVideoLayer.Start-.30)<1e-7&&
    Math.Abs(SelectedVideoLayer.SourceStart-.39)<1e-7&&Math.Abs(SelectedVideoLayer.Duration-.17)<1e-7,"moving keeps the source interval intact");
   TestVideoLayerGesture(layerId,"TrimVideoLayerIn",.04,false);
   RequireMcp(undo.Count==gestureUndo+2&&Math.Abs(SelectedVideoLayer.Start-.34)<1e-7&&
    Math.Abs(SelectedVideoLayer.SourceStart-.43)<1e-7&&Math.Abs(SelectedVideoLayer.End-.47)<1e-7,"trimming the head moves its source offset and preserves the end");
   TestVideoLayerGesture(layerId,"TrimVideoLayerOut",.08,false);
   RequireMcp(undo.Count==gestureUndo+3,"tail drag creates one undo step, count="+undo.Count+", previous="+gestureUndo);
   RequireMcp(Math.Abs(SelectedVideoLayer.End-.55)<1e-7&&Math.Abs(SelectedVideoLayer.SourceStart-.43)<1e-7,
    "tail drag updates end only: end="+SelectedVideoLayer.End+", source="+SelectedVideoLayer.SourceStart);
   RequireMcp(SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts),"tail drag leaves main cuts unchanged");
   var speedCheck=new VideoClip{Start=.3,Duration=.2,SourceStart=.2,SourceDuration=.7,PlaybackRate=2};
   var bounds=DragVideoLayerTiming(speedCheck,VideoLayerGesture.In,-.5,1);
   RequireMcp(Math.Abs(bounds.Item1-.2)<1e-7&&bounds.Item2==0&&Math.Abs(bounds.Item3-.3)<1e-7,
    "left trim clamps at the source start and maps elapsed time through playback speed");
   bounds=DragVideoLayerTiming(speedCheck,VideoLayerGesture.Out,5,1);
   RequireMcp(Math.Abs(bounds.Item3-.25)<1e-7,"right trim clamps at the source end");
   snap=oldSnap;
   History(false);
   RequireMcp(Math.Abs(Doc.VideoClips.Single().End-.47)<1e-7,"one undo reverts only the tail drag");
   History(true);
   SelectVideoLayer(layerId,.36);
   int layoutUndo=undo.Count;
   input("VideoLayerWidth").Text="999";click("ApplyVideoLayerLayout");
   RequireMcp(undo.Count==layoutUndo&&Math.Abs(SelectedVideoLayer.Width-.75)<1e-7,"out-of-bounds layout does not commit");
   TestVideoLayerCanvasGesture("MoveVideoLayerCanvas",-.24*640,-.16*360,true);
   RequireMcp(undo.Count==layoutUndo&&Math.Abs(SelectedVideoLayer.X-.5)<1e-7,"canceling a canvas move retains the old placement");
   TestVideoLayerCanvasGesture("MoveVideoLayerCanvas",-.24*640,-.16*360,false);
   double aspect=(double)SelectedVideoLayer.SourceHeight/SelectedVideoLayer.SourceWidth;
   TestVideoLayerCanvasGesture("ResizeVideoLayerCanvas",-.20*640*(1+aspect*aspect),0,false);
   RequireMcp(undo.Count==layoutUndo+2&&Math.Abs(SelectedVideoLayer.X-.26)<1e-7&&Math.Abs(SelectedVideoLayer.Y-.34)<1e-7&&
    Math.Abs(SelectedVideoLayer.Width-.35)<1e-7&&Math.Abs(SelectedVideoLayer.Start-.34)<1e-7&&
    SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts),"canvas move and aspect-locked resize each commit one layout-only edit");
   History(false);
   RequireMcp(Math.Abs(SelectedVideoLayer.Width-.75)<1e-7,"one undo reverts only the canvas resize");
   History(true);
   RequireMcp(Save(),"video overlay saves");
   await Load(trimProject);
   var layered=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(layered.VideoClips.Single().Path==layered.Assets.Single(a=>a.Kind=="video").PortablePath&&
    layered.Length==programLength&&Math.Abs(layered.VideoClips.Single().Start-.34)<1e-7&&Math.Abs(layered.VideoClips.Single().Duration-.21)<1e-7,
    "overlay stays bound to project-owned media and retains edited timing after reopen");
   var savedLayer=layered.VideoClips.Single();
   RequireMcp(Math.Abs(savedLayer.X-.26)<1e-7&&Math.Abs(savedLayer.Y-.34)<1e-7&&Math.Abs(savedLayer.Width-.35)<1e-7,
    "canvas layout survives reopening");
   await Task.Run(()=>{
    int cutIndex;
    double sourceTime=layered.SourceTime(.36,out cutIndex);
    using(var sourceBytes=new MemoryStream(StudioMedia.Frame(layered.RecordingPath(layered.Cuts[cutIndex]),sourceTime,160)))
    using(var sourceBitmap=new System.Drawing.Bitmap(sourceBytes)){
     var painted=Compose(sourceBitmap,layered,.36,new System.Drawing.Size(160,90));
     var pixels=new System.Windows.Media.Imaging.FormatConvertedBitmap(painted,System.Windows.Media.PixelFormats.Bgra32,null,0);
     byte[] pixel=new byte[4];
     pixels.CopyPixels(new System.Windows.Int32Rect(42,31,1,1),pixel,4,0);
     RequireMcp(pixel[2]>pixel[1]+70&&pixel[0]>pixel[1]+70,"paused preview shows overlay at its moved position");
     pixels.CopyPixels(new System.Windows.Int32Rect(80,45,1,1),pixel,4,0);
     RequireMcp(pixel[2]<pixel[0]/2,"paused preview keeps the unoccupied centre on the main recording");
    }
   });
   await Task.Run(()=>{
    string output=Path.Combine(root,"video-overlay.mp4");
    StudioRenderer.Export(layered,output,90,30,(_,message)=>{},CancellationToken.None);
    using(var still=new MemoryStream(StudioMedia.Frame(output,.35,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var moved=bitmap.GetPixel((int)(bitmap.Width*.26),(int)(bitmap.Height*.34));
     var center=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(moved.R>moved.G+70&&moved.B>moved.G+70&&!(center.R>center.G+70&&center.B>center.G+70),
      "actual export shows only the moved and resized magenta overlay, with the main recording at centre");
    }
    using(var still=new MemoryStream(StudioMedia.Frame(output,.25,160)))
    using(var bitmap=new System.Drawing.Bitmap(still)){
     var center=bitmap.GetPixel(bitmap.Width/2,bitmap.Height/2);
     RequireMcp(!(center.R>center.G+70&&center.B>center.G+70),"overlay does not render before its time");
    }
   });
   await PlaceProjectMediaAt(ids["video"],.30,true);
   var back=Doc.VideoClips[0];
   var front=Doc.VideoClips[1];
   string backId=back.Id,frontId=front.Id;
   CommitVideoLayerLayout(frontId,back.X,back.Y,back.Width);
   SelectVideoLayer(backId,.36);
   Func<string,System.Windows.Controls.Button> orderButton=name=>
    inspector.Children.OfType<System.Windows.Controls.WrapPanel>().SelectMany(p=>p.Children.OfType<System.Windows.Controls.Button>())
     .Single(b=>b.Name==name);
   Action<string> bump=name=>orderButton(name).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
   var withCamera=EditDocument.Deserialize(Doc.Serialize());
   var fakeCamera=new VideoClip{IsCamera=true};
   withCamera.VideoClips.Insert(1,fakeCamera);
   withCamera.SetVisualLayerKeys(withCamera.VisualLayerKeys().Reverse().ToArray());
   RequireMcp(withCamera.VideoClips[1]==fakeCamera,"video layer controls do not move camera slots");
   RequireMcp(orderButton("VideoLayerForward").IsEnabled&&!orderButton("VideoLayerBackward").IsEnabled,
    "the back layer can only move forward");
   var originalOrder=EditDocument.Deserialize(Doc.Serialize());
   int orderUndo=undo.Count;
   bump("VideoLayerForward");
   RequireMcp(Doc.VideoClips.Select(v=>v.Id).SequenceEqual(new[]{frontId,backId})&&undo.Count==orderUndo+1&&
    SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts)&&Doc.Length==programLength,
    "raising the selected overlay changes only stacking order in one undo step");
   RequireMcp(!orderButton("VideoLayerForward").IsEnabled&&orderButton("VideoLayerBackward").IsEnabled,
    "front layer disables further raising");
   bump("VideoLayerBackward");
   RequireMcp(Doc.VideoClips.Select(v=>v.Id).SequenceEqual(new[]{backId,frontId}),"lowering restores the previous ordering");
   History(false);
   RequireMcp(Doc.VideoClips.Last().Id==backId,"one undo restores the front layer");
   FilePath=Path.Combine(root,"ordered.dogscwin");
   RequireMcp(Save(),"layer ordering saves");
   string orderedPath=FilePath;
   await Load(orderedPath);
   var raisedOrder=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(raisedOrder.VideoClips.Select(v=>v.Id).SequenceEqual(new[]{frontId,backId}),"layer order persists on reopening");
   await Task.Run(()=>{
    foreach(var condition in new[]{new {Doc=originalOrder,Name="green-in-front",Green=true},new {Doc=raisedOrder,Name="magenta-in-front",Green=false}}){
     const double sampleTime=.36;
     int cutIndex;
     double sourceTime=condition.Doc.SourceTime(sampleTime,out cutIndex);
     using(var inputBytes=new MemoryStream(StudioMedia.Frame(condition.Doc.RecordingPath(condition.Doc.Cuts[cutIndex]),sourceTime,160)))
     using(var inputImage=new System.Drawing.Bitmap(inputBytes)){
      var paused=Compose(inputImage,condition.Doc,sampleTime,new System.Drawing.Size(160,90));
      var view=new System.Windows.Media.Imaging.FormatConvertedBitmap(paused,System.Windows.Media.PixelFormats.Bgra32,null,0);
      byte[] pixel=new byte[4];
      view.CopyPixels(new System.Windows.Int32Rect(42,31,1,1),pixel,4,0);
      RequireMcp(condition.Green?pixel[1]>pixel[2]+65&&pixel[1]>pixel[0]+65:pixel[2]>pixel[1]+65&&pixel[0]>pixel[1]+65,
       "paused preview shows "+condition.Name);
     }
     string output=Path.Combine(root,condition.Name+".mp4");
     StudioRenderer.Export(condition.Doc,output,90,30,(_,message)=>{},CancellationToken.None);
     using(var still=new MemoryStream(StudioMedia.Frame(output,.35,160)))
     using(var bitmap=new System.Drawing.Bitmap(still)){
      var pixel=bitmap.GetPixel((int)(bitmap.Width*.26),(int)(bitmap.Height*.34));
      RequireMcp(condition.Green?pixel.G>pixel.R+65&&pixel.G>pixel.B+65:pixel.R>pixel.G+65&&pixel.B>pixel.G+65,
       "actual export shows "+condition.Name);
     }
    }
   });
   await PlaceProjectMediaAt(ids["image"],.30);
   var sticker=Doc.Overlays.Single();
   string stickerId=sticker.Id;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var item=draft.Overlays.Single();
    item.X=.26;item.Y=.34;item.Width=.16;item.Animation="none";item.Opacity=1;item.Shadow=0;item.BackdropBlur=0;
   });
   RequireMcp(Doc.MixedLayerOrder==null&&Doc.VisualLayerKeys().Last()=="s:"+stickerId,
    "legacy and unmodified projects still draw stickers over ordinary videos");
   var stickerFront=EditDocument.Deserialize(Doc.Serialize());
   SelectEffect(Doc.Overlays.FindIndex(o=>o.Id==stickerId));
   int mixedUndo=undo.Count;
   bump("VideoLayerBackward");
   string cutsAfterSticker=EditDocument.Serializer().Serialize(Doc.Cuts);
   bool sameMain=SameProjectJson(cutsAfterSticker,sourceCuts);
   bool sameSticker=selectedOverlay>=0&&selectedOverlay<Doc.Overlays.Count&&Doc.Overlays[selectedOverlay].Id==stickerId;
   var keysAfterSticker=Doc.VisualLayerKeys();
   bool validOrder=Doc.MixedLayerOrder!=null&&keysAfterSticker.Length>=2&&keysAfterSticker.Last()=="v:"+backId&&keysAfterSticker[1]=="s:"+stickerId;
   if(cutsAfterSticker!=sourceCuts){
    File.WriteAllText(Path.Combine(root,"sticker-main-before.json"),sourceCuts);
    File.WriteAllText(Path.Combine(root,"sticker-main-after.json"),cutsAfterSticker);
   }
   RequireMcp(validOrder&&sameMain&&sameSticker&&undo.Count==mixedUndo+1,
    "sticker keeps its order, selection, undo and main track: order="+String.Join(",",keysAfterSticker)+
    "; expected front="+backId+"; sticker="+stickerId+"; selected="+selectedOverlay+
    "; matching cuts="+sameMain+"; undo delta="+(undo.Count-mixedUndo));
   History(false);
   RequireMcp(Doc.MixedLayerOrder==null&&Doc.VisualLayerKeys().Last()=="s:"+stickerId,"one undo restores original ordering");
   History(true);
   FilePath=Path.Combine(root,"mixed-layer-order.dogscwin");
   RequireMcp(Save(),"mixed ordering saves");
   string mixedPath=FilePath;
   await Load(mixedPath);
   var videoFront=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(videoFront.VisualLayerKeys().SequenceEqual(new[]{"v:"+frontId,"s:"+stickerId,"v:"+backId}),
    "mixed order survives save and reopening");
   await Task.Run(()=>{
    foreach(var condition in new[]{new {Doc=stickerFront,Name="sticker-in-front",Sticker=true},new {Doc=videoFront,Name="video-over-sticker",Sticker=false}}){
     int cutIndex;
     double sourceTime=condition.Doc.SourceTime(.36,out cutIndex);
     using(var inputBytes=new MemoryStream(StudioMedia.Frame(condition.Doc.RecordingPath(condition.Doc.Cuts[cutIndex]),sourceTime,160)))
     using(var inputImage=new System.Drawing.Bitmap(inputBytes)){
      var paused=Compose(inputImage,condition.Doc,.36,new System.Drawing.Size(160,90));
      var view=new System.Windows.Media.Imaging.FormatConvertedBitmap(paused,System.Windows.Media.PixelFormats.Bgra32,null,0);
      byte[] pixel=new byte[4];
      view.CopyPixels(new System.Windows.Int32Rect(42,31,1,1),pixel,4,0);
      RequireMcp(pixel[2]>180&&pixel[1]<60&&(condition.Sticker?pixel[0]<65:pixel[0]>180),"preview follows "+condition.Name);
     }
     string output=Path.Combine(root,condition.Name+".mp4");
     StudioRenderer.Export(condition.Doc,output,90,30,(_,message)=>{},CancellationToken.None);
     using(var still=new MemoryStream(StudioMedia.Frame(output,.35,160)))
     using(var bitmap=new System.Drawing.Bitmap(still)){
      var pixel=bitmap.GetPixel((int)(bitmap.Width*.26),(int)(bitmap.Height*.34));
       RequireMcp(pixel.R>180&&pixel.G<60&&(condition.Sticker?pixel.B<65:pixel.B>180),"actual export follows "+condition.Name);
     }
    }
   });
   string html=@"<!doctype html><meta charset=""utf-8""><style>html,body{margin:0;width:100%;height:100%;background:#00ff40}</style>";
   var htmlLayer=new HtmlMotionClip{Name="Standalone green motion",Html=html,Start=.31,Duration=.20,
    SourceDuration=.20,X=.26,Y=.34,Width=.12};
   CommitParity(new Dictionary<string,object>(),draft=>draft.MotionClips.Add(htmlLayer));
   HtmlMotionClip linked=new HtmlMotionClip{MainId=Doc.Cuts[0].Id},cameraMotion=new HtmlMotionClip{CameraSlot=new Dictionary<string,object>()};
   RequireMcp(!ProjectMotion.CanReorder(linked)&&!ProjectMotion.CanReorder(cameraMotion),
    "main-track and camera-slot motions stay outside the floating layer controls");
   var htmlFront=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(htmlFront.VisualLayerKeys().Last()=="m:"+htmlLayer.Id,"legacy placement leaves new motion above the ordinary visual layers");
   SelectMotionLayer(htmlLayer.Id);
   RequireMcp(timeline.Children.OfType<System.Windows.Controls.Border>().Any(b=>Equals(b.Tag,htmlLayer.Id))&&
    orderButton("VideoLayerBackward").IsEnabled,"the timeline exposes standalone HTML layer controls");
   int htmlUndo=undo.Count;
   bump("VideoLayerBackward");
   RequireMcp(Doc.VisualLayerKeys().Last()=="v:"+backId&&Doc.VisualLayerKeys()[2]=="m:"+htmlLayer.Id&&undo.Count==htmlUndo+1&&
    SameProjectJson(EditDocument.Serializer().Serialize(Doc.Cuts),sourceCuts),"HTML crosses the front video without editing the timeline");
   History(false);
   RequireMcp(Doc.VisualLayerKeys().Last()=="m:"+htmlLayer.Id,"one undo restores foreground HTML");
   History(true);
   FilePath=Path.Combine(root,"html-layer-order.dogscwin");
   RequireMcp(Save(),"mixed HTML ordering saves");
   string htmlPath=FilePath;
   await Load(htmlPath);
   ToggleMcp();
   try {
    RequireMcp(mcpPipe!=null,"MCP resumes after the manual controls test");
    Func<string,Task<Dictionary<string,object>>> readOrder = async tool => {
     var result=await McpExchange(client,"tools/call",new {name=tool,arguments=new {}});
     RequireMcp(Equals(result["isError"],false),tool+" exposes visual ordering");
     return McpPipe.Json().Deserialize<Dictionary<string,object>>(
      (string)Map(((System.Collections.ArrayList)result["content"])[0])["text"]);
    };
    Func<Dictionary<string,object>,string[]> order = value => ((System.Collections.ArrayList)value["visualLayerOrder"])
     .Cast<Dictionary<string,object>>().Select((entry,index) => {
      RequireMcp(Equals(entry["visualLayerIndex"],index),"visual indices match draw order");
      return (string)entry["id"];
     }).ToArray();
    var mcpOrder=await readOrder("timeline_get");
    string rev=(string)mcpOrder["revision"];
    string[] initialMcpOrder=order(mcpOrder);
    RequireMcp(initialMcpOrder.Length==4&&initialMcpOrder.Last()==backId&&
     initialMcpOrder.SequenceEqual(order(await readOrder("timeline_inspect"))),"get and inspect agree on the four floating layers");
    string before=Doc.Serialize();
    int undoBefore=undo.Count;
    await McpTestCall(client,"timeline_update",new {revision=rev,changes=new object[]{
     new {id=stickerId,patch=new {visualLayerIndex=3}},
     new {id=htmlLayer.Id,patch=new {visualLayerIndex=1.5}}
    }},true);
    await McpTestCall(client,"timeline_update",new {revision=rev,changes=new[]{
     new {id=Doc.Cuts[0].Id,patch=new {visualLayerIndex=0}}
    }},true);
    RequireMcp(SameProjectJson(before,Doc.Serialize())&&undoBefore==undo.Count&&rev==ParityRevision,"invalid and excluded layers leave the project untouched");
    await McpTestCall(client,"timeline_update",new {revision=rev,changes=new object[]{
     new {id=backId,patch=new {visualLayerIndex=0}},
     new {id=stickerId,patch=new {visualLayerIndex=3}},
     new {id=htmlLayer.Id,patch=new {visualLayerIndex=3}}
    }});
    string[] frontOrder=order(await readOrder("timeline_get"));
    RequireMcp(frontOrder[0]==backId&&frontOrder[2]==stickerId&&frontOrder[3]==htmlLayer.Id&&undo.Count==undoBefore+1,
     "MCP reorders video, sticker and HTML as one edit");
    htmlFront=EditDocument.Deserialize(Doc.Serialize());
    await McpTestCall(client,"timeline_update",new {revision=rev,changes=new[]{
     new {id=backId,patch=new {visualLayerIndex=3}}
    }},true);
    RequireMcp(frontOrder.SequenceEqual(order(await readOrder("timeline_get"))),"stale revision cannot change rendered order");
    History(false);
    RequireMcp(initialMcpOrder.SequenceEqual(order(await readOrder("timeline_get"))),"one undo restores the original mixed order");
   } finally { StopMcp(); }
   var htmlBehind=EditDocument.Deserialize(Doc.Serialize());
   RequireMcp(htmlBehind.VisualLayerKeys().Last()=="v:"+backId,"HTML order survives reopening");
   await Task.Run(()=>{
    foreach(var condition in new[]{new {Doc=htmlFront,Name="html-in-front",Html=true},new {Doc=htmlBehind,Name="video-over-html",Html=false}}){
     int cutIndex;
     double sourceTime=condition.Doc.SourceTime(.36,out cutIndex);
     using(var inputBytes=new MemoryStream(StudioMedia.Frame(condition.Doc.RecordingPath(condition.Doc.Cuts[cutIndex]),sourceTime,160)))
     using(var inputImage=new System.Drawing.Bitmap(inputBytes)){
      var paused=Compose(inputImage,condition.Doc,.36,new System.Drawing.Size(160,90));
      var view=new System.Windows.Media.Imaging.FormatConvertedBitmap(paused,System.Windows.Media.PixelFormats.Bgra32,null,0);
      byte[] pixel=new byte[4];
      view.CopyPixels(new System.Windows.Int32Rect(42,31,1,1),pixel,4,0);
      RequireMcp(condition.Html?pixel[1]>170&&pixel[2]<80:pixel[2]>170&&pixel[1]<70&&pixel[0]>170,"paused preview follows "+condition.Name);
     }
     string output=Path.Combine(root,condition.Name+".mp4");
     StudioRenderer.Export(condition.Doc,output,90,30,(_,message)=>{},CancellationToken.None);
     using(var still=new MemoryStream(StudioMedia.Frame(output,.35,160)))
     using(var bitmap=new System.Drawing.Bitmap(still)){
      var pixel=bitmap.GetPixel((int)(bitmap.Width*.26),(int)(bitmap.Height*.34));
      RequireMcp(condition.Html?pixel.G>170&&pixel.R<80:pixel.R>170&&pixel.G<70&&pixel.B>170,"actual export follows "+condition.Name);
     }
    }
   });
  }

  void TestVideoLayerCanvasGesture(string name,double x,double y,bool cancel){
   overlayGuides.Children.Clear();
   AddVideoLayerCanvasGuide(SelectedVideoLayer,new System.Windows.Rect(35,22,640,360));
   var thumb=overlayGuides.Children.OfType<System.Windows.Controls.Primitives.Thumb>().Single(t=>t.Name==name);
   var started=new System.Windows.Controls.Primitives.DragStartedEventArgs(1,1){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent};
   var delta=new System.Windows.Controls.Primitives.DragDeltaEventArgs(x,y){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent};
   var done=new System.Windows.Controls.Primitives.DragCompletedEventArgs(x,y,cancel){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent};
   thumb.RaiseEvent(started);thumb.RaiseEvent(delta);thumb.RaiseEvent(done);
  }

  void TestVideoLayerGesture(string id,string name,double seconds,bool cancel){
   var thumb=timeline.Children.OfType<System.Windows.Controls.Primitives.Thumb>().Single(t=>t.Name==name&&Equals(t.Tag,id));
   double px=seconds*timeline.Width/Doc.Length;
   var started=new System.Windows.Controls.Primitives.DragStartedEventArgs(1,1){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent};
   var delta=new System.Windows.Controls.Primitives.DragDeltaEventArgs(px,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent};
   var done=new System.Windows.Controls.Primitives.DragCompletedEventArgs(px,0,cancel){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent};
   thumb.RaiseEvent(started);thumb.RaiseEvent(delta);thumb.RaiseEvent(done);
  }

  async Task SetTestProjectMediaMarks(string id,double from,double until){
   var source=DescribeProjectMediaPreview(id);
   await Task.Run(()=>LoadProjectMediaPreview(source));
   var monitor=BuildProjectMediaPreview(source);
   try{
    var panel=(System.Windows.Controls.DockPanel)monitor.Content;
    var controls=panel.Children.OfType<System.Windows.Controls.StackPanel>().Single();
    var slider=controls.Children.OfType<System.Windows.Controls.Slider>().Single();
    var buttons=controls.Children.OfType<System.Windows.Controls.WrapPanel>().Single().Children.OfType<System.Windows.Controls.Button>();
    Action<string> click=name=>buttons.Single(b=>b.Name==name).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
    click("ClearSourceMarks");
    slider.Value=from;click("SetSourceIn");
    slider.Value=until;click("SetSourceOut");
   }finally{monitor.Close();}
  }

  System.Windows.Controls.StackPanel ManualProjectMediaRows(){
   return UI.Descendants<System.Windows.Controls.StackPanel>(inspector).Single(p=>p.Name=="ProjectMediaRows");
  }

  static VideoClip TestRecordingCamera(string path,double duration){
   var clip=ProjectVideo.Probe(path);
   clip.IsCamera=true;clip.FollowsRecording=true;clip.Duration=duration;
   clip.Volume=0;clip.X=.65;clip.Y=.58;clip.Width=.38;
   return clip;
  }

  async Task VerifyDeviceFrames(Process client,string folder){
   var styles=new[]{"devicePhone","deviceTablet","devicePhonePortrait","devicePhoneLandscape","deviceTabletPortrait","deviceTabletLandscape"};
   string original=Doc.Style.Frame;
   foreach(string style in styles){
    await McpTestCall(client,"settings_set",new {patch=new {canvas=new {screenFrame=style}}});
    var summary=await McpExchange(client,"tools/call",new {name="settings_get",arguments=new {}});
    var first=(Dictionary<string,object>)((System.Collections.ArrayList)summary["content"])[0];
    var value=McpPipe.Json().Deserialize<Dictionary<string,object>>((string)first["text"]);
    var canvas=(Dictionary<string,object>)value["canvas"];
    var restored=EditDocument.Deserialize(Doc.Serialize());
    restored.Validate();
    RequireMcp(Equals(canvas["screenFrame"],style)&&restored.Style.Frame==style,"device frame MCP and project round trip: "+style);
   }
   int before=undo.Count;
   await McpTestCall(client,"settings_set",new {patch=new {canvas=new {screenFrame="deviceUnknown"}}},true);
   RequireMcp(Doc.Style.Frame==styles.Last()&&undo.Count==before,"invalid device frame leaves the project unchanged");
   for(int i=0;i<styles.Length;i++)History(false);
   RequireMcp(Doc.Style.Frame==original,"device frame changes are undoable");
   await Task.Run(()=>{
    foreach(bool landscape in new[]{false,true}){
     int width=landscape?360:180,height=landscape?180:360;
     string file=Path.Combine(folder,landscape?"device-source-landscape.mp4":"device-source-portrait.mp4");
     StudioMedia.Run("-v error -n -f lavfi -i color=c=white:s="+width+"x"+height+":r=30:d=0.6 -c:v libx264 -pix_fmt yuv420p "+Media.Q(file),CancellationToken.None);
     foreach(bool phone in new[]{true,false}){
      var sample=StudioMedia.Import(file);
      sample.Style.Ratio=landscape?"16:9":"9:16";
      sample.Style.Padding=36;sample.Style.Border=0;sample.Style.Shadow=0;
      sample.Style.AutoZoom=false;sample.Style.Opening=0;
      sample.Style.Frame=phone?"devicePhone":"deviceTablet";
      string name=sample.Style.Frame+"-"+(landscape?"landscape":"portrait");
      string save=Path.Combine(folder,name+".dogscwin");
      sample.Save(save);
      sample=EditDocument.Deserialize(File.ReadAllText(save));
      sample.Validate();
      RequireMcp(sample.Style.Frame==(phone?"devicePhone":"deviceTablet"),"device frame survives disk reopen: "+name);
      var size=SceneLayout.OutputSize(sample,180);
      var layout=SceneLayout.Make(sample,size[0],size[1],new Pose());
      var v=layout.Video; var f=layout.Frame;
      float bezel=v.Left-f.Left;
      RequireMcp(bezel>0&&Math.Abs(v.Top-f.Top-bezel)<.001&&Math.Abs(f.Right-v.Right-bezel)<.001&&
       Math.Abs(f.Bottom-v.Bottom-bezel)<.001&&Math.Abs(v.Width/v.Height-(landscape?2:.5))<.001&&layout.Header==0,
       "device frame fits its source without stretching: "+name);
      var point=layout.SourceToContent(.3,.7);
      var roundTrip=layout.ContentToSource(point.X,point.Y);
      RequireMcp(Math.Abs(roundTrip.X-.3)<1e-6&&Math.Abs(roundTrip.Y-.7)<1e-6,"device bezel is excluded from source coordinates");
      float shortEdge=Math.Min(v.Width,v.Height);
      int ix=(int)(landscape?v.Left+shortEdge*.07f:v.Left+v.Width/2),
       iy=(int)(landscape?v.Top+v.Height/2:v.Top+shortEdge*.07f);
      using(var frameStream=new MemoryStream(StudioMedia.Frame(file,.25,width)))
      using(var raw=new System.Drawing.Bitmap(frameStream))
      using(var preview=new System.Drawing.Bitmap(size[0],size[1]))
      using(var painter=System.Drawing.Graphics.FromImage(preview))
      using(var motion=new MotionEvaluator(sample)){
       StudioRenderer.Draw(painter,raw,sample,motion,.25,size[0],size[1],null);
       RequireMcp((phone?preview.GetPixel(ix,iy).R<50:preview.GetPixel(ix,iy).R>200)&&
        preview.GetPixel((int)(v.Left+v.Width/2),(int)(v.Top+v.Height/2)).R>200,
        "device preview draws the phone island only on a phone: "+name);
       preview.Save(Path.Combine(folder,name+".png"),System.Drawing.Imaging.ImageFormat.Png);
      }
      string output=Path.Combine(folder,name+".mp4");
      StudioRenderer.Export(sample,output,180,30,(_,message)=>{},CancellationToken.None);
      using(var stream=new MemoryStream(StudioMedia.Frame(output,.25,size[0])))
      using(var encoded=new System.Drawing.Bitmap(stream)){
       RequireMcp(encoded.Width==size[0]&&encoded.Height==size[1]&&
        (phone?encoded.GetPixel(ix,iy).R<75:encoded.GetPixel(ix,iy).R>170),
        "device frame survives MP4 encoding: "+name);
      }
     }
    }
   });
  }

  async Task VerifyMacBackgroundPresets(Process client,string folder,string source){
   var presets=CanvasBackgroundPresets.Patterns.Concat(CanvasBackgroundPresets.Flows).ToArray();
   string original=Doc.Style.Background;
   foreach(var preset in presets){
    await McpTestCall(client,"settings_set",new {patch=new {canvas=new {background=preset[1],patternScale=1.2,patternOpacity=.75}}});
    var loaded=EditDocument.Deserialize(Doc.Serialize());
    loaded.Validate();
    RequireMcp(loaded.Style.Background==preset[1]&&loaded.Style.PatternScale==1.2&&loaded.Style.PatternOpacity==.75,
     "Mac background preset and settings persist: "+preset[1]);
   }
   await McpTestCall(client,"settings_set",new {patch=new {canvas=new {background="\u65cb\u8f6c\u5341\u5b57\u661f\u9635"}}});
   RequireMcp(Doc.Style.Background=="cyberDriftGrid","Mac legacy dynamic background maps to drifting grid");
   int before=undo.Count;
   await McpTestCall(client,"settings_set",new {patch=new {canvas=new {background="unknownPattern"}}},true);
   RequireMcp(undo.Count==before&&Doc.Style.Background=="cyberDriftGrid","unknown background leaves the project unchanged");
   for(int i=0;i<=presets.Length;i++)History(false);
   RequireMcp(Doc.Style.Background==original,"background preset changes are undoable");
   await Task.Run(()=>{
    var distinct=new HashSet<string>();
    foreach(var preset in presets){
     string id=preset[1];
     var sample=StudioMedia.Import(source);
     sample.Cuts[0].End=2.4;sample.Style.Background=id;sample.Style.Padding=100;sample.Style.Frame="none";
     sample.Style.Shadow=sample.Style.Border=0;sample.Style.AutoZoom=false;sample.Style.Opening=0;
     using(var a=new System.Drawing.Bitmap(320,180))
     using(var b=new System.Drawing.Bitmap(320,180))
     using(var ga=System.Drawing.Graphics.FromImage(a))
     using(var gb=System.Drawing.Graphics.FromImage(b)){
      CanvasBackgroundPresets.Draw(ga,sample.Style,320,180,.2);
      CanvasBackgroundPresets.Draw(gb,sample.Style,320,180,2.1);
      RequireMcp((BackgroundChanges(a,b,180,0)>0)==CanvasBackgroundPresets.Animated(id),"background clock behavior: "+id);
      using(var bytes=new MemoryStream()){
       (CanvasBackgroundPresets.Animated(id)?b:a).Save(bytes,System.Drawing.Imaging.ImageFormat.Png);
       RequireMcp(distinct.Add(Convert.ToBase64String(bytes.ToArray())),"preset has a distinct appearance: "+id);
      }
      sample.Style.PatternOpacity=0;
      CanvasBackgroundPresets.Draw(ga,sample.Style,320,180,.2);
      CanvasBackgroundPresets.Draw(gb,sample.Style,320,180,2.1);
      RequireMcp(BackgroundChanges(a,b,180,0)==0,"zero opacity removes animated marks: "+id);
     }
     if(!CanvasBackgroundPresets.Animated(id))continue;
     sample.Style.PatternOpacity=1;
     string output=Path.Combine(folder,id+"-background.mp4");
     StudioRenderer.Export(sample,output,180,30,(_,message)=>{},CancellationToken.None);
     using(var s1=new MemoryStream(StudioMedia.Frame(output,.2,320)))
     using(var s2=new MemoryStream(StudioMedia.Frame(output,2.1,320)))
     using(var f1=new System.Drawing.Bitmap(s1))
     using(var f2=new System.Drawing.Bitmap(s2))
      RequireMcp(BackgroundChanges(f1,f2,15,4)>10,"encoded MP4 background changes with program time: "+id);
    }
   });
  }

  static int BackgroundChanges(System.Drawing.Bitmap a,System.Drawing.Bitmap b,int rows,int threshold){
   int changes=0;
   for(int y=0;y<rows;y++)for(int x=0;x<a.Width;x++){
    var c=a.GetPixel(x,y);var d=b.GetPixel(x,y);
    if(Math.Abs(c.R-d.R)+Math.Abs(c.G-d.G)+Math.Abs(c.B-d.B)>threshold*3)changes++;
   }
   return changes;
  }

  async Task VerifyVideoBackground(Process client,string folder,string source){
   string wallpaper=Path.Combine(folder,"wallpaper-loop-source.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=160x90:r=30:d=0.5 "+
    "-f lavfi -i color=c=blue:s=160x90:r=30:d=0.5 -f lavfi -i sine=frequency=999:duration=1 "+
    "-filter_complex [0:v][1:v]concat=n=2:v=1:a=0[v] -map [v] -map 2:a -c:v libx264 -pix_fmt yuv420p -c:a aac "+
    Media.Q(wallpaper),CancellationToken.None));
   int before=undo.Count;
   await McpTestCall(client,"settings_set",new {patch=new {canvas=new {videoBackgroundPath=wallpaper}}});
   RequireMcp(Doc.Style.Background=="video"&&Doc.Style.VideoBackgroundPath==wallpaper,"MCP selects a video background");
   await McpTestCall(client,"settings_set",new {patch=new {canvas=new {videoBackgroundPath=Path.Combine(folder,"missing.mp4")}}},true);
   RequireMcp(undo.Count==before+1&&Doc.Style.VideoBackgroundPath==wallpaper,"invalid video background is rejected atomically");
   History(false);
   await Task.Run(()=>{
    var sample=StudioMedia.Import(source);
    sample.Audio=false;sample.Cuts[0].End=1.5;sample.Style.Background="video";sample.Style.VideoBackgroundPath=wallpaper;
    sample.Style.Padding=100;sample.Style.Frame="none";sample.Style.Shadow=0;sample.Style.AutoZoom=false;
    string saved=Path.Combine(folder,"video-background.dogscwin");
    sample.Save(saved);
    var stored=EditDocument.Deserialize(File.ReadAllText(saved));
    RequireMcp(!Path.IsPathRooted(stored.Style.VideoBackgroundPath)&&stored.Style.VideoBackgroundPath.StartsWith("assets/backgrounds/"),
     "manual save stores the custom background relative to its project");
    var originalBytes=File.ReadAllBytes(wallpaper);
    RequireMcp(File.ReadAllBytes(sample.Style.VideoBackgroundPath).SequenceEqual(originalBytes),"manual save preserves original video bytes");
    string movedFolder=Path.Combine(folder,"relocated-background-project");
    string movedCopy=Path.Combine(movedFolder,stored.Style.VideoBackgroundPath);
    Directory.CreateDirectory(Path.GetDirectoryName(movedCopy));
    File.Copy(sample.Style.VideoBackgroundPath,movedCopy);
    string moved=Path.Combine(movedFolder,Path.GetFileName(saved));
    File.Copy(saved,moved);
    sample=EditDocument.ReadProject(moved);
    sample.Validate();
    RequireMcp(sample.Style.VideoBackgroundPath==Path.GetFullPath(movedCopy)&&sample.Style.Background=="video",
     "background video resolves from the relocated project, not the original folder");
    string saveAs=Path.Combine(folder,"background-save-as","project.dogscwin");
    Directory.CreateDirectory(Path.GetDirectoryName(saveAs));
    sample.Save(saveAs);
    sample=EditDocument.ReadProject(saveAs);
    RequireMcp(sample.Style.VideoBackgroundPath.StartsWith(Path.GetDirectoryName(saveAs)+Path.DirectorySeparatorChar)&&
     File.ReadAllBytes(sample.Style.VideoBackgroundPath).SequenceEqual(originalBytes),"save as copies the background into the new project");
    var invalid=EditDocument.Deserialize(File.ReadAllText(saveAs));
    invalid.Style.VideoBackgroundPath="../wallpaper.mp4";
    bool rejected=false;
    try{EditDocument.ReadProject(saveAs,invalid.Serialize());}catch(ArgumentException){rejected=true;}
    RequireMcp(rejected,"a project-relative background cannot escape its asset directory");
    var times=new[]{.2,.7,1.2};
    using(var stream=new MemoryStream(StudioMedia.Frame(source,.1,320)))
    using(var input=new System.Drawing.Bitmap(stream))
    using(var preview=new System.Drawing.Bitmap(320,180))
    using(var painter=System.Drawing.Graphics.FromImage(preview))
    using(var motion=new MotionEvaluator(sample))
    using(var cache=new StudioRenderer.SceneCache(sample,320,180,null,30,CancellationToken.None)){
     foreach(double time in times){
      cache.Render(painter,input,sample,motion,time,320,180,null,preview);
      RequireVideoBackgroundColor(preview,time,"playback preview");
     }
     cache.Render(painter,input,sample,motion,.2,320,180,null,preview);
     RequireVideoBackgroundColor(preview,.2,"backward seek");
    }
    string output=Path.Combine(folder,"video-background.mp4");
    StudioRenderer.Export(sample,output,180,30,(_,message)=>{},CancellationToken.None);
    RequireMcp(StudioMedia.Import(wallpaper).Audio&&!StudioMedia.Import(output).Audio,"background audio is not mixed into the export");
    foreach(double time in times)
     using(var stream=new MemoryStream(StudioMedia.Frame(output,time,320)))
     using(var frame=new System.Drawing.Bitmap(stream))
      RequireVideoBackgroundColor(frame,time,"MP4");
   });
  }

  static void RequireVideoBackgroundColor(System.Drawing.Bitmap image,double time,string step){
   var c=image.GetPixel(5,5);
   RequireMcp(time==.7?c.B>150&&c.R<90:c.R>150&&c.B<90,"video background loops at "+time+" in "+step);
  }

  static void VerifyDeviceCropProjection(string folder){
   const int width=320,height=180;
   const double at=.5, sx=.42, sy=.53;
   string source=Path.Combine(folder,"device-crop-source.mp4");
   StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=320x180:r=30:d=1 "+
    "-vf drawbox=x=78:y=14:w=164:h=152:color=lime:t=fill -c:v libx264 -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None);
   var doc=StudioMedia.Import(source);
   doc.Style.Frame="devicePhone";doc.Style.Padding=55;doc.Style.Border=doc.Style.Shadow=0;
   doc.Style.Crop=new CanvasCrop {X=.25,Y=.1,Width=.5,Height=.8};
   doc.Style.Opening=0;doc.Style.AutoZoom=false;doc.Style.ZoomScreenCard=true;
   doc.Zooms.Clear();doc.Zooms.Add(new Zoom {Start=.1,End=.9,Scale=1.5,X=.46,Y=.5,Transition=0,ReturnAfterEnd=true});
   doc.ScreenMotions.Add(new ScreenMotionClip {Start=.1,End=.9,Transition=0,Return=0,
    Target=new ScreenMotionState{RotationX=12,RotationY=-24,Scale=.82}});
   doc.IndependentCursor=true;doc.Pointer.Add(new PointerSample{Time=.4,X=sx,Y=sy,Visible=true,Click=true});
   doc.Cursor.ClickEffect="none";doc.Cursor.PressesOnClick=false;
   doc.Validate();
   using(var rawStream=new MemoryStream(StudioMedia.Frame(source,at,width)))
   using(var raw=new System.Drawing.Bitmap(rawStream))
   using(var a=new System.Drawing.Bitmap(width,height))
   using(var b=new System.Drawing.Bitmap(width,height))
   using(var ga=System.Drawing.Graphics.FromImage(a))
   using(var gb=System.Drawing.Graphics.FromImage(b))
   using(var motion=new MotionEvaluator(doc)){
    var pose=motion.At(at);
    var canvas=SceneLayout.Make(doc,width,height,pose,at);
    var project=new ScreenProjection(canvas.ProjectionFrame,ScreenMotionModels.At(doc,at),width,height);
    RequireMcp(Math.Abs(pose.Zoom-1.5)<1e-6&&!project.Identity(canvas.Frame)&&canvas.DeviceContentRadius>0,
     "combined regression actually exercises device frame, crop, zoom and 3D");
    var point=canvas.SourceToContent(sx,sy);var pixel=project.Project(point.X,point.Y);
    var unprojected=project.Unproject(pixel.X,pixel.Y);
    var recovered=canvas.ContentToSource(unprojected.X,unprojected.Y);
    RequireMcp(Math.Abs(recovered.X-sx)<1e-6&&Math.Abs(recovered.Y-sy)<1e-6,
     "device bezel, off-center crop and 3D retain the same cursor hotspot");
    RequireMcp(raw.Width==width&&raw.Height==height&&raw.GetPixel(3,3).R>180,
     "uncropped source frame retains its dimensions and red border");
    StudioRenderer.Draw(ga,raw,doc,motion,at,width,height,null);
    var noPointer=EditDocument.Deserialize(doc.Serialize());noPointer.IndependentCursor=false;
    using(var withoutMotion=new MotionEvaluator(noPointer))
     StudioRenderer.Draw(gb,raw,noPointer,withoutMotion,at,width,height,null);
    int hx=(int)Math.Round(pixel.X),hy=(int)Math.Round(pixel.Y);
    RequireMcp(hx>=4&&hx<width-4&&hy>=4&&hy<height-4,"projected hotspot is in the viewport");
    int cursor=0,red=0,green=0;
    for(int y=0;y<height;y++)for(int x=0;x<width;x++){
     var c=a.GetPixel(x,y);var other=b.GetPixel(x,y);
     if(c.R>170&&c.G<60&&c.B<60)red++;
     if(c.G>170&&c.R<60&&c.B<60)green++;
     if(Math.Abs(x-hx)<=4&&Math.Abs(y-hy)<=4&&c.ToArgb()!=other.ToArgb())cursor++;
    }
    RequireMcp(cursor>=3&&red==0&&green>1000,
     "combined device preview keeps crop edges clean and draws the cursor at the mapped hotspot");
    a.Save(Path.Combine(folder,"device-crop-3d-canvas.png"),System.Drawing.Imaging.ImageFormat.Png);
    string output=Path.Combine(folder,"device-crop-3d.mp4");
    StudioRenderer.Export(doc,output,height,30,(_,message)=>{},CancellationToken.None);
    using(var encodedBytes=new MemoryStream(StudioMedia.Frame(output,at,width)))
    using(var encoded=new System.Drawing.Bitmap(encodedBytes)){
     int redEncoded=0,greenEncoded=0,agree=0,checkedPoints=0;
     for(int y=4;y<height-4;y+=4)for(int x=4;x<width-4;x+=4){
      var c=encoded.GetPixel(x,y);var target=a.GetPixel(x,y);
      if(c.R>170&&c.G<60&&c.B<60)redEncoded++;
      if(c.G>170&&c.R<60&&c.B<60)greenEncoded++;
      if(Math.Abs(c.R-target.R)+Math.Abs(c.G-target.G)+Math.Abs(c.B-target.B)<=54)agree++;
      checkedPoints++;
     }
     RequireMcp(encoded.Width==width&&encoded.Height==height&&redEncoded==0&&greenEncoded>60&&agree>=checkedPoints*.92,
      "device frame, crop, zoom and 3D are retained in the actual MP4 at the preview timestamp");
    }
   }
  }

  async Task VerifyLiveMcpDownloads(Process client,string folder){
   const string repo="https://github.com/laogou717/dogsc";
   const string image="https://raw.githubusercontent.com/laogou717/dogsc/cac5ae55c34ea95197b2edba17fd0173bd688910/Resources/Onboarding/SoftLight.png";
   const string sound="https://sfxmint.com/dl/ui-beep-59.mp3";
   const string soundPage="https://sfxmint.com/sounds/ui-beep-59";
   const string license="https://creativecommons.org/publicdomain/zero/1.0/";
   var lines=new List<string>();
   int initial=Doc.Assets.Count;
   var i=await LiveMcpDownload(client,"image_download",new {url=image,sourceURL=repo,name="Mac baseline test image"});
   string imagePath=(string)i["projectPath"];
   using(var bitmap=System.Drawing.Image.FromFile(imagePath))
    RequireMcp(bitmap.Width>1&&bitmap.Height>1,"downloaded image decodes");
   RequireMcp(Equals(i["sourceURL"],repo)&&File.Exists((string)i["sharedPath"]),"image provenance and shared copy");
   lines.Add("PASS image: "+imagePath);
   File.WriteAllLines(Path.Combine(folder,"online-download-results.txt"),lines);
   var s=await LiveMcpDownload(client,"sound_download",new {url=sound,sourceURL=soundPage,licenseURL=license,name="CC0 test beep"});
   string soundPath=(string)s["projectPath"];
   RequireMcp(File.Exists(soundPath)&&Convert.ToDouble(s["duration"])>0&&Equals(s["license"],"CC0")&&
    Equals(s["sourceURL"],soundPage)&&File.Exists((string)s["sharedPath"]),"downloaded sound is normalized and carries its license");
   var retry=await LiveMcpDownload(client,"sound_download",new {url=sound,sourceURL=soundPage,licenseURL=license});
   RequireMcp(Equals(retry["assetId"],s["assetId"])&&Equals(retry["projectPath"],soundPath)&&
    Equals(retry["reused"],true)&&Doc.Assets.Count==initial+2,"retry reuses the downloaded sound and its project copy");
   lines.Add("PASS sound and cache reuse: "+soundPath);
   File.WriteAllLines(Path.Combine(folder,"online-download-results.txt"),lines);
  }

  static async Task<Dictionary<string,object>> LiveMcpDownload(Process client,string name,object arguments){
   var reply=await McpExchange(client,"tools/call",new {name,arguments},120000);
   RequireMcp(Equals(reply["isError"],false),name+": "+McpPipe.Json().Serialize(reply));
   var text=(Dictionary<string,object>)((System.Collections.ArrayList)reply["content"])[0];
   return McpPipe.Json().Deserialize<Dictionary<string,object>>((string)text["text"]);
  }

  static void VerifySourceFileExport(string folder,string source){
   var sample=StudioMedia.Import(source);
   sample.Name="Source: export";
   string camera=Path.Combine(folder,"camera-test.mp4");
   string audio=Path.Combine(folder,"recorded-system.wav");
   string appended=Path.Combine(folder,"device-crop-source.mp4");
   sample.VideoClips.Add(new VideoClip{Path=camera,IsCamera=true,FollowsRecording=true});
   sample.AudioClips.Add(new AudioClip{Path=audio,FollowsRecording=true});
   sample.Cuts.Add(new Cut{Start=.1,End=.3,SourcePath=appended});
   sample.Cuts.Add(new Cut{Start=.3,End=.5,SourcePath=appended});
   sample.Pointer.Add(new PointerSample{Time=.2,X=.4,Y=.6,Visible=true});
   string before=sample.Serialize();
   var first=CopyProjectSourceFiles(sample,folder);
   var second=CopyProjectSourceFiles(sample,folder);
   RequireMcp(first!=second&&sample.Serialize()==before,"source export never overwrites or changes the project");
   var expected=new[]{source,camera,audio,appended};
   var outputs=Directory.GetFiles(first).Where(path=>Path.GetExtension(path)!=".json").ToArray();
   RequireMcp(outputs.Length==expected.Length&&expected.All(path=>outputs.Any(copy=>
    File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(copy)))),"source export copies each source byte-for-byte");
   var points=EditDocument.Serializer().Deserialize<List<PointerSample>>(File.ReadAllText(Directory.GetFiles(first,"*.json").Single()));
   RequireMcp(points.Count==1&&points[0].Time==.2&&points[0].Visible,"pointer timeline exported without time conversion");
   int folders=Directory.GetDirectories(folder).Length;
   sample.VideoClips[0].Path=Path.Combine(folder,"missing-camera.mp4");
   bool rejected=false;
   try{CopyProjectSourceFiles(sample,folder);}catch(FileNotFoundException){rejected=true;}
   RequireMcp(rejected&&Directory.GetDirectories(folder).Length==folders,"missing source leaves no partial export");
  }

  static double StereoTone(byte[] pcm,int channel,double frequency) {
   double real=0, imaginary=0;
   for(int i=0;i<pcm.Length/4;i++) {
    double t=2*Math.PI*frequency*i/48000;
    short sample=BitConverter.ToInt16(pcm,4*i+2*channel);
    real+=sample*Math.Cos(t);
    imaginary+=sample*Math.Sin(t);
   }
   return Math.Sqrt(real*real+imaginary*imaginary);
  }

  static async Task<Dictionary<string, object>> McpExchange(Process client, string method, object parameters,int timeoutMs=10000) {
   byte[] request = McpPipe.Utf8.GetBytes(McpPipe.Json().Serialize(new { jsonrpc = "2.0", id = 1, method, @params = parameters }) + "\n");
   await client.StandardInput.BaseStream.WriteAsync(request, 0, request.Length);
   await client.StandardInput.BaseStream.FlushAsync();
   var reply = client.StandardOutput.ReadLineAsync();
   if (await Task.WhenAny(reply, Task.Delay(timeoutMs)) != reply) throw new Exception("MCP request timed out.");
   string line = await reply;
   if (line == null) throw new Exception("MCP process exited during " + method + ".");
   var response = McpPipe.Json().Deserialize<Dictionary<string, object>>(line);
   if (!response.ContainsKey("result")) throw new Exception("MCP response: " + await reply);
   return (Dictionary<string, object>)response["result"];
  }

  static async Task McpTestCall(Process client, string name, object args, bool expectedError = false) {
   var response = await McpExchange(client, "tools/call", new { name, arguments = args });
   RequireMcp(Equals(response["isError"], expectedError), name + ": " + McpPipe.Json().Serialize(response));
  }

  static void RequireMcpState(string actual,string expected,string folder,string step) {
   if(actual==expected)return;
   if(SameProjectJson(actual,expected)){
    File.WriteAllText(Path.Combine(folder,step+"-equivalent-json.txt"),
     "The complete project data matches. Only literal JSON serialization order or formatting differs.");
    return;
   }
   File.WriteAllText(Path.Combine(folder,step+"-actual.json"),actual);
   File.WriteAllText(Path.Combine(folder,step+"-expected.json"),expected);
   throw new Exception("Project changes after "+step+"; compare the saved actual and expected JSON.");
  }

  static void RequireMcp(bool pass, string name) {
   if (!pass) throw new Exception("MCP test: " + name);
  }
 }
}
