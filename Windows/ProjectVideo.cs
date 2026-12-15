using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using DogSC.Windows;

namespace DogSC.Replica {
 public sealed class CameraMove {
  public string Id=Guid.NewGuid().ToString("N");
  public string Layout="inherit",Easing="smooth";
  public ZoomCurve Curve;
  public bool MacTiming;
  public string GroupId;
  public double LeadOffset,ReturnOffset;
  public double? PreferredLeadInDuration,PreferredReturnDuration;
  public double Start,End,X=.5,Y=.5,Width=.35,Roundness=.12,Opacity=1,Enter=.36,Exit=.36;
  internal static readonly string[][] Layouts={
   new[]{"保持画框","inherit"},new[]{"矩形","rectangle"},new[]{"圆角矩形","roundedRectangle"},
   new[]{"圆形","circle"},new[]{"方形","square"},new[]{"横向","horizontal"},
   new[]{"纵向","vertical"},new[]{"原始比例","original"},new[]{"全屏","fullscreen"}
  };
  internal CameraMove Copy(){return (CameraMove)MemberwiseClone();}
  internal static bool ValidLayout(string layout){return Layouts.Any(choice=>choice[1]==layout);}
 }
 public sealed class SavedCameraLayout {
  public string Name,Layout;
  public double CameraX,CameraY,CameraSize,CameraRoundness,ScreenX,ScreenY,ScreenScale;
  internal bool Valid(){
   return !String.IsNullOrWhiteSpace(Name)&&CameraMove.ValidLayout(Layout)&&
    new[]{CameraX,CameraY,CameraSize,CameraRoundness,ScreenX,ScreenY,ScreenScale}.All(EditDocument.Finite)&&
    CameraX>=0&&CameraX<=1&&CameraY>=0&&CameraY<=1&&CameraSize>=.02&&CameraSize<=1.5&&CameraRoundness>=0&&CameraRoundness<=.5&&
    ScreenX>=0&&ScreenX<=1&&ScreenY>=0&&ScreenY<=1&&ScreenScale>=.25&&ScreenScale<=4;
  }
  internal CameraMove TargetCamera(){return new CameraMove{Layout=Layout,X=CameraX,Y=CameraY,Width=CameraSize,Roundness=CameraRoundness};}
  internal ScreenMotionState TargetScreen(){return new ScreenMotionState{X=ScreenX,Y=ScreenY,Scale=ScreenScale};}
 }
 public sealed class RecordingSyncAnchor {
  public double Time,Offset;
  internal static bool Valid(List<RecordingSyncAnchor> values){
   return values==null||(values.Count<=10000&&values.All(a=>a!=null&&EditDocument.Finite(a.Time)&&
    EditDocument.Finite(a.Offset)&&a.Time>=0&&Math.Abs(a.Offset)<=10)&&
    !values.Zip(values.Skip(1),(a,b)=>a.Time>=b.Time).Any(v=>v));
  }
  internal static double Correction(List<RecordingSyncAnchor> values,double time){
   double leftTime=0,leftOffset=0;
   foreach(var point in values){
    if(time<=point.Time){
     return point.Time-leftTime<=1e-6?point.Offset:leftOffset+(point.Offset-leftOffset)*(time-leftTime)/(point.Time-leftTime);
    }
    leftTime=point.Time;leftOffset=point.Offset;
   }
   return leftOffset;
  }
 }
 public sealed class LinkedVideoAudioPart {
  public double SourceStart,SourceEnd,Volume,FadeIn,FadeOut;
  public bool IsMuted;
  public string MediaPath;
  public double? MediaStart,MediaDuration;
  public double MediaSecondsPerVideoSecond=1;
  internal bool Valid(double limit,HashSet<string> repairMedia=null){
   double media=MediaStart??SourceStart, duration=MediaDuration??limit;
   if(MediaPath!=null&&(!System.IO.Path.IsPathRooted(MediaPath)||MediaPath.StartsWith(@"\\")||
    !System.IO.File.Exists(MediaPath)&&!(repairMedia!=null&&repairMedia.Contains(MediaPath))))return false;
   return new[]{SourceStart,SourceEnd,Volume,FadeIn,FadeOut,media,duration,MediaSecondsPerVideoSecond}.All(EditDocument.Finite)&&
    media>=0&&MediaSecondsPerVideoSecond>0&&media+(SourceEnd-SourceStart)*MediaSecondsPerVideoSecond<=duration+1e-8&&
    SourceStart>=0&&SourceEnd>SourceStart&&SourceEnd<=limit+1e-8&&Volume>=0&&Volume<=1&&FadeIn>=0&&FadeOut>=0;
  }
 }
 public sealed class VideoClip {
  public bool UseCameraPreferenceOnFirstOverlay;
  public string Id = Guid.NewGuid().ToString("N");
  public string Name, Path, MaskShape = "圆角矩形", CameraMode = "pictureInPicture";
  public string TimelineLane;
  public int SourceWidth, SourceHeight, StreamIndex;
  public double Start, Duration, SourceStart, SourceDuration, PlaybackRate = 1;
  public double X = .5, Y = .5, Width = .75, Volume = 1, MaskCornerRadius = .12, Opacity=1;
  public bool HasAudio;
  public Appearance MainTrackCanvasStyle;
  public TransferredSceneStyle MainTrackStyle;
  internal VideoClip Copy(){return (VideoClip)MemberwiseClone();}
  public string DetachedAudioGroup;
  public List<LinkedVideoAudioPart> ReattachedAudio;
  public List<AudioClip> OriginalDetachedAudio;
  public bool CameraSourceReplacement;
  public double RecordingOffset,RecordingTrim,RecordingRate=1;
  public double? RecordingSourceEnd;
  public List<RecordingSyncAnchor> RecordingSyncAnchors;
  internal double SecondarySourceTime(double time){return RecordingTrim+(time-RecordingOffset)*RecordingRate;}
  internal bool RecordingFrame(Cut cut,double time,out double source,out double rate){
   double limit=Math.Min(SourceDuration,RecordingSourceEnd??SourceDuration);
   rate=RecordingRate;source=SecondarySourceTime(time);
   if(RecordingSyncAnchors==null||RecordingSyncAnchors.Count==0)return time>=RecordingOffset&&source<limit;
   double start=Math.Max(cut.Start,RecordingOffset),end=Math.Min(cut.End,RecordingOffset+(limit-RecordingTrim)/RecordingRate);
   if(time<start||time>=end)return false;
   foreach(var point in RecordingSyncAnchors){
    if(point.Time<=start+1e-6||point.Time>=end-1e-6)continue;
    if(point.Time<=time)start=point.Time;
    else{end=point.Time;break;}
   }
   double from=EditDocument.Clamp(SecondarySourceTime(start)+RecordingSyncAnchor.Correction(RecordingSyncAnchors,start),0,limit);
   double to=EditDocument.Clamp(SecondarySourceTime(end)+RecordingSyncAnchor.Correction(RecordingSyncAnchors,end),0,limit);
   if(end-start<=1e-6||to-from<=1e-6)return false;
   rate=(to-from)/(end-start);source=from+(time-start)*rate;
   return true;
  }
  internal bool HasRecordingFrame(Cut cut,double time){
   double source,rate;return RecordingFrame(cut,time,out source,out rate);
  }
  public bool IsCamera, FollowsRecording, Mirror, Hidden, Fullscreen;
  public bool MacDockedCamera;
  public double MacScaleDuringZoom=1;
  public double BeautySmoothing,BeautyWhitening;
  public CanvasCrop CameraSourceCrop;
  internal double? SettledAspect,SettledCorner,SettledFullscreen;
  public double ContentScale=1, ContentX=.5, ContentY=.5, BorderWidth, ShadowStrength;
  internal VideoClip WithMacAppearance(VideoClip style){
   var result=(VideoClip)MemberwiseClone();
   result.MacDockedCamera=style.MacDockedCamera;result.MacScaleDuringZoom=style.MacScaleDuringZoom;result.MaskShape=style.MaskShape;
   result.X=style.X;result.Y=style.Y;result.Width=style.Width;result.MaskCornerRadius=style.MaskCornerRadius;
   result.Mirror=style.Mirror;result.Hidden=style.Hidden;result.Fullscreen=style.Fullscreen;
   result.ContentScale=style.ContentScale;result.ContentX=style.ContentX;result.ContentY=style.ContentY;
   result.BorderWidth=style.BorderWidth;result.ShadowStrength=style.ShadowStrength;
   result.BeautySmoothing=style.BeautySmoothing;result.BeautyWhitening=style.BeautyWhitening;
   return result;
  }
  public double End { get { return Start + Duration; } }
 }

 static class ProjectVideo {
  internal static readonly string[] CameraShapes={"矩形","圆角矩形","圆形","方形","横向","纵向","原始比例"};
  internal static bool Shape(string shape,bool camera) {
   return camera?CameraShapes.Contains(shape):shape=="矩形"||shape=="圆角矩形"||shape=="圆形";
  }
  internal static bool CameraMode(string mode) { return mode == "pictureInPicture" || mode == "videoInFront" || mode == "hidden"; }

  static VideoClip CameraOwner(IEnumerable<VideoClip> videos){
   return videos.LastOrDefault(v=>v.CameraMode=="pictureInPicture"||v.CameraMode=="hidden");
  }
  internal static VideoClip CameraForCut(EditDocument doc,Cut cut){
   var recording=cut==null||cut.Black?null:doc.RecordingSource(cut);
   var camera=recording==null?null:recording.Camera;
   return camera==null||cut.MacSegmentCameraStyle==null?camera:camera.WithMacAppearance(cut.MacSegmentCameraStyle);
  }
  internal static bool OpeningCameraDeclared(EditDocument doc){
   var first=doc.Cuts.FirstOrDefault();
   if(first==null||first.Black)return false;
   var camera=CameraForCut(doc,first);
   if(camera!=null)return !camera.Hidden;
   return doc.VideoClips.Any(c=>c.IsCamera&&!c.Hidden&&(c.FollowsRecording||c.Start<=.0001&&c.End>.0001));
  }
  static VideoClip CameraForCutAt(EditDocument doc,Cut cut,double time){
   var current=CameraForCut(doc,cut);
   if(current==null||current.Hidden||!current.MacDockedCamera)return current;
   int index=doc.Cuts.IndexOf(cut);
   if(index<=0)return current;
   var previousCut=doc.Cuts[index-1];
   if(previousCut.Black||(previousCut.RecordingAssetId==cut.RecordingAssetId&&
    previousCut.MacSegmentCameraStyle==cut.MacSegmentCameraStyle))return current;
   double boundary=0;
   for(int i=0;i<index;i++)boundary+=doc.Cuts[i].Length;
   double duration=Math.Min(.36,cut.Length),elapsed=time-boundary;
   if(elapsed<0||elapsed>=duration)return current;
   var previous=CameraForCut(doc,previousCut);
   if(previous==null||previous.Hidden||!previous.MacDockedCamera||
    !previous.HasRecordingFrame(previousCut,previousCut.End-1e-7)||!current.HasRecordingFrame(cut,cut.Start))return current;
   var result=current.WithMacAppearance(current);
   double progress=elapsed/duration;progress=progress*progress*(3-2*progress);
   Func<double,double,double> mix=(first,last)=>first+(last-first)*progress;
   result.X=mix(previous.X,current.X);result.Y=mix(previous.Y,current.Y);
   result.Width=mix(previous.Width,current.Width);
   result.ContentX=mix(previous.ContentX,current.ContentX);result.ContentY=mix(previous.ContentY,current.ContentY);
   result.ContentScale=mix(previous.ContentScale,current.ContentScale);
   result.MacScaleDuringZoom=mix(previous.MacScaleDuringZoom,current.MacScaleDuringZoom);
   result.BorderWidth=mix(previous.BorderWidth,current.BorderWidth);
   result.ShadowStrength=mix(previous.ShadowStrength,current.ShadowStrength);
   result.SettledAspect=mix(CameraShapeRatio(previous),CameraShapeRatio(current));
   result.SettledCorner=mix(CameraCorner(previous),CameraCorner(current));
   result.SettledFullscreen=mix(previous.Fullscreen?1:0,current.Fullscreen?1:0);
   return result;
  }
  internal static int CameraVideoLayer(VideoClip[] videos){
   var owner=CameraOwner(videos);
   if(owner!=null)return owner.CameraMode=="hidden"?-1:Array.IndexOf(videos,owner)+1;
   return Array.FindIndex(videos,v=>v.CameraMode=="videoInFront");
  }
  static VideoClip VisibleCamera(IEnumerable<VideoClip> active,IEnumerable<VideoClip> videos) {
   var owner=CameraOwner(videos);
   var camera=active.LastOrDefault(c=>c.IsCamera);
   return camera==null||camera.Hidden||(owner!=null&&owner.CameraMode=="hidden")?null:camera;
  }

  static RectangleF ClipRectangle(VideoClip clip,int width,int height) {
   return LayerRectangle(width,height,clip.X,clip.Y,clip.Width,(double)clip.SourceHeight/clip.SourceWidth);
  }

  internal static RectangleF LayerRectangle(double width,double height,double x,double y,double scale,double aspect){
   float w=(float)(width*scale),h=(float)(w*aspect);
   return new RectangleF((float)(width*x)-w/2,(float)(height*y)-h/2,w,h);
  }

  internal static RectangleF? CameraBounds(EditDocument doc,double time,int width,int height) {
   if(EffectRenderer.CameraSuppression(doc,time)>=.999)return null;
   int cutIndex;
   double source=doc.SourceTime(time,out cutIndex);
   var cut=doc.Cuts[cutIndex];
   var active=Active(doc,time,source,cut);
   var camera=VisibleCamera(active,active.Where(c=>!c.IsCamera));
   if(camera==null)return null;
   double zoom=1;
   if(camera.MacDockedCamera&&camera.MacScaleDuringZoom!=1&&doc.Zooms.Count!=0)
    using(var evaluator=new MotionEvaluator(doc))zoom=evaluator.At(time).Zoom;
   var slot=CameraPlacement(doc,camera,time,width,height,zoom);
   if(slot!=null&&slot.Opacity<=.001)return null;
   var rect=slot==null?NativeCameraRectangle(camera,width,height,zoom):slot.Rect;
   var opening=ProjectOpening.At(doc,time,"camera");
   if(opening.Opacity<=.001)return null;
   if(opening.Moved)rect=opening.Move(rect,width,height);
   return RectangleF.Intersect(rect,new RectangleF(0,0,width,height)).IsEmpty?(RectangleF?)null:rect;
  }

  static VideoClip[] Active(EditDocument doc,double time,double source,Cut cut) {
   var active=doc.VideoClips.Where(c=>c.FollowsRecording
    ? time>=0&&time<doc.Length&&!cut.Black&&cut.SourcePath==null&&c.HasRecordingFrame(cut,source)
    : c.Start<=time&&time<c.End);
   var camera=CameraForCutAt(doc,cut,time);
   if(camera!=null&&time>=0&&time<doc.Length&&camera.HasRecordingFrame(cut,source))
    active=active.Concat(new[]{camera});
   return active.ToArray();
  }

  static double MacCameraZoomFactor(VideoClip camera,double zoom){
   return 1+(camera.MacScaleDuringZoom-1)*EditDocument.Clamp((zoom-1)/.565,0,1);
  }
  static RectangleF NativeCameraRectangle(VideoClip camera,int width,int height,double zoom=1) {
   if(camera.MacDockedCamera){
    var dockRect=MacCameraRectangle(camera.X,camera.Y,camera.Width*MacCameraZoomFactor(camera,zoom),CameraShapeRatio(camera),camera.BorderWidth,width,height);
    double fullscreen=camera.SettledFullscreen??(camera.Fullscreen?1:0);
    return fullscreen<=0?dockRect:BlendRect(dockRect,new RectangleF(0,0,width,height),fullscreen);
   }
   var rect=ClipRectangle(camera,width,height);
   double aspect=camera.MaskShape=="方形"?1:camera.MaskShape=="横向"?1.5:camera.MaskShape=="纵向"?.72:0;
   if(aspect>0){
    float h=(float)(rect.Width/aspect);
    return new RectangleF(rect.X,height*(float)camera.Y-h/2,rect.Width,h);
   }
   if(camera.MaskShape!="圆形")return rect;
   float edge=Math.Min(rect.Width,rect.Height);
   return new RectangleF(rect.X+(rect.Width-edge)/2,rect.Y+(rect.Height-edge)/2,edge,edge);
  }

  static RectangleF MacCameraRectangle(double x,double y,double size,double aspect,double border,int width,int height){
   double shortEdge=Math.Min(width,height),h=EditDocument.Clamp(shortEdge*size,shortEdge/15,shortEdge*1.2);
   double w=h*aspect,fit=Math.Min(1,Math.Min(width*1.2/w,height*1.2/h));
   w*=fit;h*=fit;
   double desired=shortEdge*.035+border*shortEdge/1080;
   double ix=Math.Min(desired,Math.Max((width-w)/2,0)),iy=Math.Min(desired,Math.Max((height-h)/2,0));
   return new RectangleF((float)(ix+x*(width-w-2*ix)),(float)(iy+y*(height-h-2*iy)),(float)w,(float)h);
  }

  sealed class MacCameraPose{
   internal double X,Y,Size,Aspect,Corner,Fullscreen,Opacity=1;
  }

  static double CameraShapeRatio(VideoClip camera){
   if(camera.SettledAspect.HasValue)return camera.SettledAspect.Value;
   string shape=camera.MaskShape;
   return shape=="方形"||shape=="圆形"?1:shape=="横向"?1.5:
    shape=="纵向"?.72:MacCameraAspect(camera,"original");
  }
  static double CameraCorner(VideoClip camera){
   return camera.SettledCorner??(camera.Fullscreen||camera.MaskShape=="矩形"?0:
    camera.MaskShape=="圆形"?.5:camera.MaskCornerRadius);
  }
  static double MacCameraAspect(VideoClip camera,string shape){
   if(shape=="square"||shape=="circle")return 1;
   if(shape=="horizontal")return 1.5;
   if(shape=="vertical")return .72;
   var crop=camera.CameraSourceCrop;
   return (double)camera.SourceWidth/camera.SourceHeight*(crop==null?1:crop.Width/crop.Height);
  }

  static MacCameraPose MacCameraTarget(CameraMove move,VideoClip camera,int width,int height){
   if(move==null){
    double fullscreen=camera.SettledFullscreen??(camera.Fullscreen?1:0);
    return new MacCameraPose{X=camera.X,Y=camera.Y,Size=camera.Width,Aspect=fullscreen>=1?(double)width/height:CameraShapeRatio(camera),
     Corner=CameraCorner(camera),Fullscreen=fullscreen};
   }
   bool full=move.Layout=="fullscreen";
   return new MacCameraPose{X=move.X,Y=move.Y,Size=move.Width,Aspect=full?(double)width/height:MacCameraAspect(camera,move.Layout),
    Corner=full||move.Layout=="rectangle"?0:move.Layout=="circle"?.5:move.Roundness*.5,
    Fullscreen=full?1:0,Opacity=move.Opacity};
  }

  static MacCameraPose MixMacCameraPose(MacCameraPose a,MacCameraPose b,double t){
   t=EditDocument.Clamp(t,0,1);
   Func<double,double,double> mix=(from,to)=>from+(to-from)*t;
   var geometry=b.Opacity<.01?a:a.Opacity<.01?b:null;
   if(geometry!=null)return new MacCameraPose{X=geometry.X,Y=geometry.Y,Size=geometry.Size,Aspect=geometry.Aspect,
    Corner=geometry.Corner,Fullscreen=geometry.Fullscreen,Opacity=mix(a.Opacity<.01?0:a.Opacity,b.Opacity<.01?0:b.Opacity)};
   return new MacCameraPose{X=mix(a.X,b.X),Y=mix(a.Y,b.Y),Size=mix(a.Size,b.Size),Aspect=mix(a.Aspect,b.Aspect),
    Corner=mix(a.Corner,b.Corner),Fullscreen=mix(a.Fullscreen,b.Fullscreen),Opacity=mix(a.Opacity,b.Opacity)};
  }

  static double MacCameraPhase(CameraMove move,double local,double offset,ImportedSpring spring){
   return MotionEvaluator.EasedProgress(move.Easing,move.Curve,offset+(1-offset)*EditDocument.Clamp(local,0,1),spring);
  }

  static MacCameraPose MacCameraLeadPose(EditDocument doc,CameraMove move,VideoClip camera,double time,int width,int height){
   const double adjacency=1d/120;
   var pose=MacCameraTarget(move,camera,width,height);
    var previous=doc.CameraMoves.Where(m=>m.Start<move.Start).OrderByDescending(m=>m.Start).FirstOrDefault();
    var inherited=previous!=null&&previous.MacTiming&&(Math.Abs(move.Start-previous.End)<=adjacency||previous.Exit<=.0001)?previous:null;
    double lead=Math.Min(move.Enter,move.End-move.Start);
    if(lead>.0001)pose=MixMacCameraPose(MacCameraTarget(inherited,camera,width,height),pose,
     MacCameraPhase(move,(time-move.Start)/lead,move.LeadOffset,doc.SpringAt(time)));
   return pose;
  }

  internal static bool BakeCameraSplitTarget(EditDocument doc,CameraMove move,double time){
   var camera=CameraForCutAt(doc,doc.CutAt(time),time)??doc.VideoClips.LastOrDefault(clip=>
    clip.IsCamera&&!clip.Hidden&&clip.Start<=time&&time<clip.End);
   if(camera==null)return false;
   var pose=MacCameraLeadPose(doc,move,camera,time,doc.Width,doc.Height);
   move.X=EditDocument.Clamp(pose.X,0,1);move.Y=EditDocument.Clamp(pose.Y,0,1);
   move.Width=pose.Size;move.Opacity=pose.Opacity;
   return true;
  }

  static Studio.CameraSlotPlacement SampleMacCameraMove(EditDocument doc,CameraMove move,VideoClip camera,double time,int width,int height,
     Studio.CameraSlotPlacement basis,double zoom){
   const double adjacency=1d/120;
   var pose=MacCameraTarget(move,camera,width,height);
   if(time<move.End){
    pose=MacCameraLeadPose(doc,move,camera,time,width,height);
   }else if(move.Exit>.0001&&!doc.CameraMoves.Any(next=>next.MacTiming&&next.Start>move.Start&&Math.Abs(next.Start-move.End)<=adjacency)){
    if(time>=move.End+move.Exit)return null;
    pose=MixMacCameraPose(pose,MacCameraTarget(null,camera,width,height),
     MacCameraPhase(move,(time-move.End)/move.Exit,move.ReturnOffset,doc.SpringAt(time)));
   }
   var docked=MacCameraRectangle(pose.X,pose.Y,pose.Size*MacCameraZoomFactor(camera,zoom),pose.Aspect,camera.BorderWidth,width,height);
   return new Studio.CameraSlotPlacement{Rect=BlendRect(docked,new RectangleF(0,0,width,height),pose.Fullscreen),
    Radius=pose.Corner,Opacity=pose.Opacity,ContentScale=basis.ContentScale,ContentX=basis.ContentX,ContentY=basis.ContentY};
  }

  static Studio.CameraSlotPlacement CameraPlacement(EditDocument doc,VideoClip camera,double time,int width,int height,double zoom=1) {
   var slot=Studio.ActiveCameraSlot(doc,time,width,height,camera);
   if(slot==null&&doc.CameraMoves.Count==0&&!camera.Fullscreen&&!camera.SettledAspect.HasValue)return null;
   var native=camera.Fullscreen&&!camera.MacDockedCamera?new RectangleF(0,0,width,height):NativeCameraRectangle(camera,width,height,zoom);
   double radius=CameraCorner(camera);
   var basis=new Studio.CameraSlotPlacement {Rect=native,Radius=radius,
    ContentScale=camera.ContentScale,ContentX=camera.ContentX,ContentY=camera.ContentY};
   var motion=SampleCameraMove(doc,camera,time,width,height,basis,zoom);
   if(slot==null)return motion??(camera.Fullscreen||camera.SettledAspect.HasValue?basis:null);
   if(motion!=null)basis=motion;
   slot.Opacity=basis.Opacity;
   bool entering=time-slot.Start<=slot.End-time;
   double boundary=entering?slot.Start:slot.End;
   var adjacent=Studio.ActiveCameraSlot(doc,boundary+(entering?-1e-7:1e-7),width,height,camera);
   if(adjacent!=null)basis=BlendCameraSlot(basis,adjacent,boundary);
   return BlendCameraSlot(basis,slot,time);
  }
  static Studio.CameraSlotPlacement SampleCameraMove(EditDocument doc,VideoClip camera,double time,int width,int height,Studio.CameraSlotPlacement basis,double zoom){
   const double adjacency=1.0/120;
   var move=doc.CameraMoves.Where(m=>m.Start<=time).OrderByDescending(m=>m.Start).FirstOrDefault();
   if(move==null)return null;
   if(move.MacTiming)return SampleMacCameraMove(doc,move,camera,time,width,height,basis,zoom);
   var target=CameraMoveTarget(move,camera,width,height,basis);
   if(time<move.End){
    var previous=doc.CameraMoves.Where(m=>m.Start<move.Start).OrderByDescending(m=>m.Start).FirstOrDefault();
    var start=previous!=null&&(move.Start-previous.End<=adjacency||previous.Exit==0)
     ?CameraMoveTarget(previous,camera,width,height,basis):basis;
    double enter=Math.Min(move.Enter,move.End-move.Start);
    return enter<=0?target:BlendCameraMove(start,target,MotionEvaluator.EasedProgress(move.Easing,move.Curve,(time-move.Start)/enter));
   }
   if(move.Exit==0||doc.CameraMoves.Any(next=>next.Start>move.Start&&next.Start-move.End<=adjacency))return target;
   if(time>=move.End+move.Exit)return null;
   return BlendCameraMove(target,basis,MotionEvaluator.EasedProgress(move.Easing,move.Curve,(time-move.End)/move.Exit));
  }
  static Studio.CameraSlotPlacement CameraMoveTarget(CameraMove move,VideoClip camera,int width,int height,Studio.CameraSlotPlacement basis){
   double w=width*move.Width,h=w*basis.Rect.Height/basis.Rect.Width;
   double roundness=move.Roundness;
   if(move.Layout=="circle"){h=w;roundness=.5;}
   else if(move.Layout=="rectangle"){h=w*camera.SourceHeight/camera.SourceWidth;roundness=0;}
   else if(move.Layout=="roundedRectangle"||move.Layout=="original")h=w*camera.SourceHeight/camera.SourceWidth;
   else if(move.Layout=="square")h=w;
   else if(move.Layout=="horizontal")h=w/1.5;
   else if(move.Layout=="vertical")h=w/.72;
   var rect=new RectangleF((float)(width*move.X-w/2),(float)(height*move.Y-h/2),(float)w,(float)h);
   if(move.Layout=="fullscreen"){rect=new RectangleF(0,0,width,height);roundness=0;}
   return new Studio.CameraSlotPlacement{Rect=rect,Radius=roundness,Opacity=move.Opacity,
    ContentScale=basis.ContentScale,ContentX=basis.ContentX,ContentY=basis.ContentY};
  }
  static Studio.CameraSlotPlacement BlendCameraMove(Studio.CameraSlotPlacement from,Studio.CameraSlotPlacement to,double p){
   var geometry=to.Opacity<.01?from:from.Opacity<.01?to:null;
   return new Studio.CameraSlotPlacement{
    Rect=geometry==null?BlendRect(from.Rect,to.Rect,p):geometry.Rect,
    Radius=geometry==null?from.Radius+(to.Radius-from.Radius)*p:geometry.Radius,
    Opacity=from.Opacity+(to.Opacity-from.Opacity)*p,
    ContentScale=to.ContentScale,ContentX=to.ContentX,ContentY=to.ContentY};
  }
  static RectangleF BlendRect(RectangleF from,RectangleF to,double progress){
   return new RectangleF((float)(from.X+(to.X-from.X)*progress),(float)(from.Y+(to.Y-from.Y)*progress),
    (float)(from.Width+(to.Width-from.Width)*progress),(float)(from.Height+(to.Height-from.Height)*progress));
  }

  static Studio.CameraSlotPlacement BlendCameraSlot(Studio.CameraSlotPlacement basis,Studio.CameraSlotPlacement slot,double time) {
   double duration=Math.Min(.36,(slot.End-slot.Start)/2);
   double phase=EditDocument.Clamp(Math.Min(time-slot.Start,slot.End-time)/duration,0,1);
   double blend=phase*phase*(3-2*phase);
   Func<double,double,float> mix=(a,b)=>(float)(a+(b-a)*blend);
   slot.Rect=BlendRect(basis.Rect,slot.Rect,blend);
   slot.Radius=mix(basis.Radius,slot.Radius);
   slot.ContentScale=mix(basis.ContentScale,slot.ContentScale);
   slot.ContentX=mix(basis.ContentX,slot.ContentX);
   slot.ContentY=mix(basis.ContentY,slot.ContentY);
   return slot;
  }

  static bool BeautyValue(double value){return EditDocument.Finite(value)&&value>=0&&value<=1;}
  internal static void Validate(EditDocument doc,HashSet<string> repairMedia=null) {
   if (doc.VideoClips == null) throw new ArgumentException("Missing video tracks.");
   if(doc.CameraMoves==null)throw new ArgumentException("Missing camera motion track.");
   double last=0;
   var moves=new HashSet<string>();
   foreach(var move in doc.CameraMoves.OrderBy(m=>m.Start)){
    if(!moves.Add(move.Id)||!CameraMove.ValidLayout(move.Layout)||!Studio.ZoomEasings.Any(choice=>choice[1]==move.Easing)||(move.Curve!=null&&!move.Curve.Valid)||new[]{move.Start,move.End,move.X,move.Y,move.Width,move.Roundness,move.Opacity,move.Enter,move.Exit,move.LeadOffset,move.ReturnOffset}.Any(v=>!EditDocument.Finite(v))||
      move.Start<last-1e-8||move.End<=move.Start||move.End>doc.Length+1e-8||
      move.X<0||move.X>1||move.Y<0||move.Y>1||move.Width<.02||move.Width>1.5||
      move.Roundness<0||move.Roundness>.5||move.Opacity<0||move.Opacity>1||
      move.LeadOffset<0||move.LeadOffset>1||move.ReturnOffset<0||move.ReturnOffset>1||
      move.Enter<0||move.Enter>5||move.Exit<0||move.Exit>5)throw new ArgumentException("Invalid or overlapping camera motion.");
    last=move.End;
   }
   foreach(var occurrence in doc.Cuts.Where(c=>c.MacSegmentCameraStyle!=null)){
    var style=occurrence.MacSegmentCameraStyle;
    if((occurrence.Black&&occurrence.StillImagePath==null&&!doc.MotionClips.Any(m=>m.MainId==occurrence.Id))||
     !style.IsCamera||!Shape(style.MaskShape,true)||
     !BeautyValue(style.BeautySmoothing)||!BeautyValue(style.BeautyWhitening)||
     new[]{style.X,style.Y,style.Width,style.ContentScale,style.ContentX,style.ContentY,style.MaskCornerRadius,
      style.BorderWidth,style.ShadowStrength}.Any(v=>!EditDocument.Finite(v))||
     style.X<0||style.X>1||style.Y<0||style.Y>1||style.Width<.02||style.Width>1.5||
     style.ContentScale<1||style.ContentScale>4||style.ContentX<0||style.ContentX>1||style.ContentY<0||style.ContentY>1||
     style.MaskCornerRadius<0||style.MaskCornerRadius>.5||style.BorderWidth<0||style.BorderWidth>18||
     style.ShadowStrength<0||style.ShadowStrength>1)throw new InvalidDataException("Invalid segment camera appearance.");
   }
   var ids = new HashSet<string>();Guid varVideoAudioGroup;
   foreach (var c in doc.VideoClips.Concat(doc.Recordings.Where(a=>a.Camera!=null).Select(a=>a.Camera))) {
    if (c == null || string.IsNullOrEmpty(c.Id) || !ids.Add(c.Id) ||
        string.IsNullOrWhiteSpace(c.Path) || !Path.IsPathRooted(c.Path) || c.Path.StartsWith(@"\\") ||
        (c.DetachedAudioGroup!=null&&(c.IsCamera||c.ReattachedAudio!=null||!Guid.TryParseExact(c.DetachedAudioGroup,"N",out varVideoAudioGroup))) ||
        (c.ReattachedAudio!=null&&(c.IsCamera||c.ReattachedAudio.Any(part=>part==null||!part.Valid(c.SourceDuration,repairMedia)))) ||
        c.StreamIndex < 0 || c.SourceWidth < 2 || c.SourceHeight < 2 ||
        !Shape(c.MaskShape,c.IsCamera) || !CameraMode(c.CameraMode) ||
        !BeautyValue(c.BeautySmoothing)||!BeautyValue(c.BeautyWhitening)||
        c.CameraSourceCrop!=null&&(!c.IsCamera||!c.CameraSourceCrop.Valid) ||
        new[] { c.Start, c.Duration, c.SourceStart, c.SourceDuration, c.PlaybackRate, c.X, c.Y,
         c.Width, c.Volume, c.MaskCornerRadius, c.ContentScale, c.ContentX, c.ContentY, c.BorderWidth, c.ShadowStrength, c.Opacity, c.MacScaleDuringZoom }.Any(v => !EditDocument.Finite(v)) ||
        !RecordingSyncAnchor.Valid(c.RecordingSyncAnchors)||
        !EditDocument.Finite(c.RecordingOffset)||!EditDocument.Finite(c.RecordingTrim)||!EditDocument.Finite(c.RecordingRate)||
        c.RecordingOffset<0||c.RecordingTrim<0||c.RecordingRate<=0||
        c.RecordingSourceEnd.HasValue&&(!EditDocument.Finite(c.RecordingSourceEnd.Value)||c.RecordingSourceEnd.Value<c.RecordingTrim)||
        c.MacScaleDuringZoom<.1||c.MacScaleDuringZoom>2||c.Opacity<0 || c.Opacity>1 || c.BorderWidth<0 || c.BorderWidth>18 || c.ShadowStrength<0 || c.ShadowStrength>1 ||
        c.ContentScale<1 || c.ContentScale>4 || c.ContentX<0 || c.ContentX>1 || c.ContentY<0 || c.ContentY>1 ||
        c.Start < 0 || c.Duration <= 0 || c.SourceStart < 0 || c.SourceDuration <= 0 ||
        (c.FollowsRecording ? !c.IsCamera || c.Start!=0 || c.SourceStart!=0 || c.PlaybackRate!=1 :
         c.End > doc.Length + 1e-8 || c.SourceStart + c.Duration * c.PlaybackRate > c.SourceDuration + 1e-8) ||
        c.PlaybackRate < .25 || c.PlaybackRate > Cut.MaxSpeed || c.X < 0 || c.X > 1 || c.Y < 0 || c.Y > 1 ||
        c.Width < .02 || c.Width > 1.5 || c.Volume < 0 || c.Volume > 1 ||
        c.MaskCornerRadius < 0 || c.MaskCornerRadius > .5)
     throw new ArgumentException("Invalid project video clip.");
   }
  }

  internal static void TrimToProgram(EditDocument doc) {
   doc.CameraMoves.RemoveAll(m=>m.Start>=doc.Length);
   foreach(var move in doc.CameraMoves)move.End=Math.Min(move.End,doc.Length);
   doc.VideoClips.RemoveAll(c => c.Start >= doc.Length);
   foreach (var c in doc.VideoClips) c.Duration = c.FollowsRecording ? doc.Length : Math.Min(c.Duration, doc.Length - c.Start);
  }

  internal static VideoClip Probe(string path,bool localOnly=false) {
   using (var process = Media.Start("ffprobe",
    "-v error "+(localOnly?"-protocol_whitelist file ":"")+"-show_entries stream=index,codec_type,width,height,duration:stream_disposition=attached_pic:stream_side_data=rotation:format=duration -of json " + Media.Q(path),true)) {
    var errors = process.StandardError.ReadToEndAsync();
    string text = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new ArgumentException("Could not read video: " + errors.Result.Trim());
    var json = EditDocument.Serializer().Deserialize<Dictionary<string,object>>(text);
    var streams = ((ArrayList)json["streams"]).Cast<Dictionary<string,object>>().ToArray();
    var video = streams.FirstOrDefault(s => Equals(s["codec_type"],"video") && !AttachedPicture(s));
    if (video == null) throw new ArgumentException("The media file has no video stream.");
    double duration;
    object raw;
    var format = (Dictionary<string,object>)json["format"];
    if ((!video.TryGetValue("duration",out raw) || !Number(raw,out duration)) &&
        (!format.TryGetValue("duration",out raw) || !Number(raw,out duration)))
     throw new ArgumentException("The video has no finite positive duration.");
    int width = Convert.ToInt32(video["width"]), height = Convert.ToInt32(video["height"]);
    if (video.TryGetValue("side_data_list",out raw)) {
     var rotation = ((ArrayList)raw).Cast<Dictionary<string,object>>().FirstOrDefault(item => item.ContainsKey("rotation"));
     if (rotation != null && Math.Abs(Convert.ToInt32(rotation["rotation"]) % 180) == 90) {
      int previous = width;
      width = height;
      height = previous;
     }
    }
    return new VideoClip { Path = path, Name = Path.GetFileNameWithoutExtension(path), SourceDuration = duration,
     SourceWidth = width, SourceHeight = height, StreamIndex = Convert.ToInt32(video["index"]),
     HasAudio = streams.Any(s => Equals(s["codec_type"],"audio")) };
   }
  }

  static bool Number(object raw,out double value) {
   return double.TryParse(Convert.ToString(raw,CultureInfo.InvariantCulture),NumberStyles.Float,
    CultureInfo.InvariantCulture,out value) && EditDocument.Finite(value) && value > 0;
  }

  static bool AttachedPicture(Dictionary<string,object> stream) {
   object value;
   if (!stream.TryGetValue("disposition",out value)) return false;
   var flags = (Dictionary<string,object>)value;
   return flags.TryGetValue("attached_pic",out value) && Convert.ToInt32(value) != 0;
  }

  internal sealed class Frames:IDisposable {
   readonly Dictionary<string,Reader> readers = new Dictionary<string,Reader>();
   string wallpaperPath;
   VideoClip wallpaper;
   Reader wallpaperReader,flatMainReader;
   VideoClip flatMainClip;
   Cut flatMainCut;
   internal Bitmap ReadInsertedMainFrame(EditDocument doc,Cut cut,int index,double sourceTime,int width,int height,out double aspect){
    if(!Object.ReferenceEquals(cut,flatMainCut)){
     if(flatMainReader!=null){flatMainReader.Dispose();flatMainReader=null;}
     flatMainClip=Probe(doc.RecordingPath(cut));flatMainCut=cut;
     flatMainClip.SourceStart=cut.Start;flatMainClip.Duration=cut.Length;
    }
    aspect=cut.InsertedVideoAspect??(double)flatMainClip.SourceWidth/flatMainClip.SourceHeight;
    double factor=Math.Min(1,Math.Max(width/(double)flatMainClip.SourceWidth,height/(double)flatMainClip.SourceHeight));
    factor=Math.Min(factor,4096.0/Math.Max(flatMainClip.SourceWidth,flatMainClip.SourceHeight));
    int w=Math.Max(2,(int)Math.Round(flatMainClip.SourceWidth*factor)),h=Math.Max(2,(int)Math.Round(flatMainClip.SourceHeight*factor));
    double local=Math.Max(0,(sourceTime-cut.Start)/cut.Speed);
    if(flatMainReader==null||!flatMainReader.Usable(local,index,w,h,cut.Speed)){
     if(flatMainReader!=null)flatMainReader.Dispose();
     flatMainReader=new Reader(flatMainClip,local,cut.Speed,index,w,h,fps,token);
    }
    return flatMainReader.Read(local);
   }
   internal bool DrawWallpaper(Graphics g,string path,double time,int width,int height){
    if(path!=wallpaperPath){
     if(wallpaperReader!=null){wallpaperReader.Dispose();wallpaperReader=null;}
     wallpaper=null;
     wallpaperPath=path;
     if(!string.IsNullOrEmpty(path)&&File.Exists(path)){
      wallpaper=Probe(path);
      wallpaper.Duration=wallpaper.SourceDuration;
     }
    }
    if(wallpaper==null)return false;
    double local=Math.Max(0,time)%wallpaper.SourceDuration;
    double decodeScale=Math.Min(1,Math.Max(width/(double)wallpaper.SourceWidth,height/(double)wallpaper.SourceHeight));
    int w=Math.Max(2,(int)Math.Round(wallpaper.SourceWidth*decodeScale)),h=Math.Max(2,(int)Math.Round(wallpaper.SourceHeight*decodeScale));
    if(wallpaperReader==null||!wallpaperReader.Usable(local,-1,w,h)){
     if(wallpaperReader!=null)wallpaperReader.Dispose();
     wallpaperReader=null;
     wallpaperReader=new Reader(wallpaper,local,1,-1,w,h,fps,token);
    }
    var frame=wallpaperReader.Read(local);
    double scale=Math.Max(width/(double)frame.Width,height/(double)frame.Height);
    float dw=(float)(frame.Width*scale),dh=(float)(frame.Height*scale);
    g.DrawImage(frame,new RectangleF((width-dw)/2,(height-dh)/2,dw,dh));
    return true;
   }
   readonly double fps;
   readonly CancellationToken token;
   internal Frames(double fps,CancellationToken token) { this.fps = fps;this.token = token; }

   internal void Draw(Graphics graphics,EditDocument doc,double time,int width,int height,bool afterGraphics=false,Action<VideoClip> beforeVideo=null,double screenZoom=1) {
    if (!doc.HasVideoLayers) return;
    int cutIndex;
    double recordingSource=doc.SourceTime(time,out cutIndex);
    var cut=doc.Cuts[cutIndex];
    var active = Active(doc,time,recordingSource,cut);
    var activeIds = new HashSet<string>(active.Select(c => c.Id));
    foreach (string id in readers.Keys.Where(id => !activeIds.Contains(id)).ToArray()) {
     readers[id].Dispose();
     readers.Remove(id);
    }
    var placedVideos=active.Where(c=>!c.IsCamera).ToArray();
    var overlay=placedVideos.LastOrDefault();
    double cameraSuppression=EffectRenderer.CameraSuppression(doc,time);
    var camera=cameraSuppression>=.999?null:VisibleCamera(active,placedVideos);
    var slot=camera==null?null:CameraPlacement(doc,camera,time,width,height,screenZoom);
    int cameraLayer=CameraVideoLayer(placedVideos);
    IEnumerable<VideoClip> draw=afterGraphics?Enumerable.Empty<VideoClip>():placedVideos;
    if(camera!=null){
     if(slot!=null&&slot.HtmlOwner){
      if(afterGraphics==slot.AboveGraphics)
       draw=afterGraphics?new[]{camera}:draw.Concat(new[]{camera});
     }else if(cameraLayer>=0){
      if(!afterGraphics)draw=placedVideos.Take(cameraLayer).Concat(new[]{camera}).Concat(placedVideos.Skip(cameraLayer));
     }else if(afterGraphics)draw=new[]{camera};
    }
    double maxZoom = doc.Zooms.Where(z => z.Target == "overlayVideo").Select(z => z.Scale).DefaultIfEmpty(1).Max();
    foreach(var clip in draw) {
     if(!clip.IsCamera&&beforeVideo!=null)beforeVideo(clip);
     double speed=clip.PlaybackRate,local=time-clip.Start;
     if(clip.FollowsRecording){
      double sourceTime,recordingRate;
      if(!clip.RecordingFrame(cut,recordingSource,out sourceTime,out recordingRate))continue;
      speed=cut.Speed*recordingRate;local=sourceTime/speed;
     }
     int sourceCut=clip.FollowsRecording?cutIndex:-1;
     var sourceRect=ClipRectangle(clip,width,height);
     var rect=clip.IsCamera&&(clip.MacDockedCamera||clip.MaskShape!="圆形")?NativeCameraRectangle(clip,width,height,screenZoom):sourceRect;
     var cameraSlot=clip.IsCamera?slot:null;
     if(cameraSlot!=null&&cameraSlot.Opacity<=.001)continue;
     if(cameraSlot!=null)rect=cameraSlot.Rect;
     var cameraOpening=clip.IsCamera?ProjectOpening.At(doc,time,"camera"):OpeningSample.Identity;
     if(cameraOpening.Opacity<=.001)continue;
     if(cameraOpening.Moved)rect=cameraOpening.Move(rect,width,height);
     if (RectangleF.Intersect(rect,new RectangleF(0,0,width,height)).IsEmpty) continue;
     var pose = clip==overlay ? MotionEvaluator.VideoAt(doc,time) : new Pose();
     double pixels = Math.Min(clip.SourceWidth,Math.Min(rect.Width*maxZoom,width*2));
     int dw = Math.Max(2,(int)Math.Round(Math.Min(pixels,height*2.0*clip.SourceWidth/clip.SourceHeight)));
     int dh = Math.Max(2,(int)Math.Round(dw*(double)clip.SourceHeight/clip.SourceWidth));
     Reader reader;
     if (readers.TryGetValue(clip.Id,out reader) && !reader.Usable(local,sourceCut,dw,dh,speed)) {
      reader.Dispose();
      readers.Remove(clip.Id);
      reader = null;
     }
     if (reader == null) {
      reader = new Reader(clip,local,speed,sourceCut,dw,dh,fps,token);
      readers.Add(clip.Id,reader);
     }
     Bitmap frame = reader.Read(local);
     if(clip.IsCamera&&(clip.BeautySmoothing>0||clip.BeautyWhitening>0))frame=reader.Beautify(clip);
     double blur=clip.IsCamera?EffectRenderer.CameraBackdropBlur(doc,time):0;
     using(var softened=blur>.01?frame.Clone(new Rectangle(0,0,frame.Width,frame.Height),PixelFormat.Format32bppArgb):null){
     if(softened!=null){
      EffectRenderer.Gaussian(softened,blur*Math.Min(width,height)/720*Math.Min(frame.Width/rect.Width,frame.Height/rect.Height));
      frame=softened;
     }
     var crop = new RectangleF((float)((pose.X-.5/pose.Zoom)*frame.Width),
      (float)((pose.Y-.5/pose.Zoom)*frame.Height),(float)(frame.Width/pose.Zoom),(float)(frame.Height/pose.Zoom));
     if(cameraSlot!=null||(clip.IsCamera&&(rect!=sourceRect||clip.ContentScale!=1||clip.ContentX!=.5||clip.ContentY!=.5||clip.CameraSourceCrop!=null))) {
      double scale=cameraSlot==null?clip.ContentScale:cameraSlot.ContentScale;
      double x=cameraSlot==null?clip.ContentX:cameraSlot.ContentX;
      double y=cameraSlot==null?clip.ContentY:cameraSlot.ContentY;
      double aspect=rect.Width/rect.Height;
      var authoredCrop=clip.CameraSourceCrop;
      double left=authoredCrop==null?0:frame.Width*authoredCrop.X,top=authoredCrop==null?0:frame.Height*authoredCrop.Y;
      double availableWidth=authoredCrop==null?frame.Width:frame.Width*authoredCrop.Width;
      double availableHeight=authoredCrop==null?frame.Height:frame.Height*authoredCrop.Height;
      float cw=(float)(Math.Min(availableWidth,availableHeight*aspect)/scale);
      float ch=(float)(cw/aspect);
      crop=new RectangleF((float)(left+EditDocument.Clamp(x*availableWidth-cw/2,0,Math.Max(0,availableWidth-cw))),
       (float)(top+EditDocument.Clamp(y*availableHeight-ch/2,0,Math.Max(0,availableHeight-ch))),cw,ch);
     }
     // A circular mask clips the wider dimension while keeping the source aspect ratio.
     float edge=Math.Min(rect.Width,rect.Height);
     float radius=(float)(edge*(cameraSlot!=null?cameraSlot.Radius:
      clip.MaskShape=="圆形"?.5:clip.MaskShape=="矩形"?0:clip.MaskCornerRadius));
     float styleUnit=clip.MacDockedCamera?Math.Min(width,height)/1080f:height/540f;
     double opacityValue=clip.Opacity*(cameraSlot==null?1:cameraSlot.Opacity)*(clip.IsCamera?1-cameraSuppression:1)*cameraOpening.Opacity;
     if(clip.IsCamera&&clip.ShadowStrength>0)
      StudioRenderer.DrawShadow(graphics,clip.MaskShape=="圆形"&&cameraSlot==null?
       cameraOpening.Move(NativeCameraRectangle(clip,width,height,screenZoom),width,height):rect,radius,styleUnit,clip.ShadowStrength*60,opacityValue);
     using(var mask=cameraSlot==null?ClipMask(clip,rect):StudioRenderer.Round(rect,radius)){
      var state = graphics.Save();
      try {
       graphics.SetClip(mask,CombineMode.Intersect);
       if(clip.Mirror||opacityValue<.999){
        float left=clip.Mirror?rect.Right:rect.Left,right=clip.Mirror?rect.Left:rect.Right;
        using(var opacity=new ImageAttributes()){
         opacity.SetColorMatrix(new ColorMatrix{Matrix33=(float)opacityValue});
         graphics.DrawImage(frame,new[]{new PointF(left,rect.Top),new PointF(right,rect.Top),
          new PointF(left,rect.Bottom)},crop,GraphicsUnit.Pixel,opacity);
        }
       }else graphics.DrawImage(frame,rect,crop,GraphicsUnit.Pixel);
       if(clip.IsCamera&&clip.BorderWidth>0)
        using(var pen=new Pen(Color.FromArgb((int)(255*opacityValue),Color.White),(float)(2*clip.BorderWidth*styleUnit)))
         graphics.DrawPath(pen,mask);
      } finally { graphics.Restore(state); }
     }
     }
    }
   }

   static GraphicsPath ClipMask(VideoClip clip,RectangleF rect) {
    float edge = Math.Min(rect.Width,rect.Height);
    if (clip.MaskShape == "圆形") {
     var path = new GraphicsPath();
     path.AddEllipse(rect.X+(rect.Width-edge)/2,rect.Y+(rect.Height-edge)/2,edge,edge);
     return path;
    }
    return StudioRenderer.Round(rect,clip.MaskShape == "矩形" ? 0 : (float)(edge*clip.MaskCornerRadius));
   }

   public void Dispose() { foreach (var reader in readers.Values) reader.Dispose();readers.Clear();if(wallpaperReader!=null)wallpaperReader.Dispose();if(flatMainReader!=null)flatMainReader.Dispose(); }
  }

  sealed class Reader:IDisposable {
   readonly Process process;
   readonly Task<string> errors;
   readonly CancellationToken token;
   readonly CancellationTokenRegistration cancellation;
   readonly Bitmap frame;
   readonly byte[] bytes;
   readonly double first,fps;
   readonly int sourceCut;
   int decoded = -1,beautyAt=-1;
   bool ended;
   double beautySmooth,beautyWhite;
   Bitmap beautyFrame;
   CameraBeautyTrack beautyTrack;

   internal Reader(VideoClip clip,double local,double speed,int sourceCut,int width,int height,double fps,CancellationToken token) {
    first = local;
    this.speed=speed;
    this.fps = fps;
    this.sourceCut = sourceCut;
    this.token = token;
    if (!File.Exists(clip.Path)) throw new ArgumentException("Missing video file: " + clip.Name);
    double source = clip.SourceStart+local*speed;
    // Near the last frame, seeking strictly to the requested sample can land at EOF.
    double last = clip.FollowsRecording?Math.Min(clip.SourceDuration,clip.RecordingSourceEnd??clip.SourceDuration):Math.Min(clip.SourceStart+clip.Duration*speed,clip.SourceDuration);
    source = Math.Min(source,Math.Max(clip.SourceStart,last-1/fps));
    frame = new Bitmap(width,height,PixelFormat.Format32bppArgb);
    try {
     bytes = new byte[checked(width*height*4)];
     token.ThrowIfCancellationRequested();
     process = Media.Start("ffmpeg","-v error -threads 2 -filter_threads 1 -ss "+Media.N(source)+" -i "+Media.Q(clip.Path)+
      " -map 0:"+clip.StreamIndex+" -an -vf setpts=(PTS-STARTPTS)/"+Media.N(speed)+
      ",fps="+Media.N(fps)+",scale="+width+":"+height+":flags=lanczos -threads 1 -pix_fmt bgra -f rawvideo pipe:1",true);
     errors = process.StandardError.ReadToEndAsync();
     cancellation = token.Register(Stop);
    } catch {
     Dispose();
     throw;
    }
   }

   readonly double speed;
   internal bool Usable(double local,int sourceCut,int width,int height,double speed=1) {
    if (Math.Abs(this.speed-speed)>1e-8 || this.sourceCut!=sourceCut || frame.Width != width || frame.Height != height || local < first-1e-6) return false;
    int target = (int)Math.Floor((local-first)*fps+1e-5);
    return target >= decoded && target-decoded <= fps*2+1;
   }

   internal Bitmap Read(double local) {
    int target = Math.Max(0,(int)Math.Floor((local-first)*fps+1e-5));
    while (!ended && decoded < target) {
     token.ThrowIfCancellationRequested();
     int filled = 0;
     while (filled < bytes.Length) {
      int count = process.StandardOutput.BaseStream.Read(bytes,filled,bytes.Length-filled);
      if (count == 0) break;
      filled += count;
     }
     token.ThrowIfCancellationRequested();
     if (filled == 0) {
      process.WaitForExit();
      token.ThrowIfCancellationRequested();
      if (process.ExitCode != 0 || decoded < 0)
       throw new IOException("Video overlay decoder could not read a complete frame. " + errors.Result.Trim());
      ended = true;
      break;
     }
     if (filled != bytes.Length) throw new IOException("Video overlay decoder returned a partial frame.");
     var data = frame.LockBits(new Rectangle(0,0,frame.Width,frame.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
     try { Marshal.Copy(bytes,0,data.Scan0,bytes.Length); }
     finally { frame.UnlockBits(data); }
     decoded++;
    }
    return frame;
   }

   internal Bitmap Beautify(VideoClip clip){
    if(beautyAt==decoded&&beautySmooth==clip.BeautySmoothing&&beautyWhite==clip.BeautyWhitening)return beautyFrame??frame;
    if(beautyFrame!=null){beautyFrame.Dispose();beautyFrame=null;}
    if(beautyTrack==null)beautyTrack=new CameraBeautyTrack();
    beautySmooth=clip.BeautySmoothing;beautyWhite=clip.BeautyWhitening;
    var faces=beautyTrack.At(frame,decoded/fps,token);
    beautyFrame=CameraBeautyImage.Apply(frame,beautySmooth,beautyWhite,faces,token);
    beautyAt=decoded;return beautyFrame??frame;
   }

   void Stop() { try { if (process != null && !process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }

   public void Dispose() {
    cancellation.Dispose();
    Stop();
    if (process != null) { process.WaitForExit();process.Dispose(); }
    if(beautyFrame!=null)beautyFrame.Dispose();
    frame.Dispose();
   }
  }
 }

 public partial class Studio {
  string VideoCameraPreferenceKey = @"HKEY_CURRENT_USER\Software\DogSC.Windows";
  const string VideoCameraPreferenceName = "OverlayCameraAbove";

  string NewVideoCameraMode() {
   object value = Microsoft.Win32.Registry.GetValue(VideoCameraPreferenceKey, VideoCameraPreferenceName, 1);
   return Equals(value,0) ? "videoInFront" : "pictureInPicture";
  }

  async Task<string> AddTimelineVideo(Dictionary<string,object> args) {
   double start = McpNumber(args,"start");
   if (start < 0 || start >= Doc.Length) throw new ArgumentException("Place video before the end of the program.");
   string path = StringArg(args,"path");
   if (!Path.IsPathRooted(path) || path.StartsWith(@"\\"))
    throw new ArgumentException("Provide an existing absolute local video path.");
   path = Path.GetFullPath(path);
   if (!File.Exists(path)) throw new ArgumentException("The video file does not exist.");
   string revision = ParityRevision;
   object expected;
   if (args.TryGetValue("revision",out expected) && !Equals(expected,revision))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   var clip = await Task.Run(() => ProjectVideo.Probe(path));
   if (mcpPipe == null || revision != ParityRevision)
    throw new ArgumentException("The project changed while reading video. Try again from the current project.");

   clip.Start = start;
   clip.Duration = Math.Min(clip.SourceDuration,Doc.Length-start);
   clip.CameraMode = NewVideoCameraMode();
   ApplyVideoStyle(clip,args);
   CommitParity(args,doc => doc.VideoClips.Add(clip));
   int index = Doc.VideoClips.FindIndex(c => c.Id == clip.Id);
   return McpPipe.Json().Serialize(new { id = clip.Id, revision = ParityRevision, clip = VideoValue(clip,index) });
  }

  static object VideoValue(VideoClip clip,int layerIndex) {
   return new { timing = new { start = clip.Start, duration = clip.Duration }, sourceStart = clip.SourceStart,
    sourceFileEnd = clip.SourceDuration, playbackRate = clip.PlaybackRate, name = clip.Name, path = clip.Path,
    audioDetached=clip.DetachedAudioGroup!=null,audioReattached=clip.ReattachedAudio!=null,missing = !File.Exists(clip.Path), x = clip.X, y = clip.Y, width = clip.Width, volume = clip.Volume,
    maskShape = clip.MaskShape, maskCornerRadius = clip.MaskCornerRadius, cameraMode = clip.CameraMode,
    role=clip.IsCamera?"camera":"overlay",followsRecording=clip.FollowsRecording,mirror=clip.Mirror,
    contentScale=clip.ContentScale,contentPosition=new { x=clip.ContentX,y=clip.ContentY },layerIndex };
  }

  static void ApplyVideoStyle(VideoClip clip,Dictionary<string,object> patch) {
   string role=StringArg(patch,"role",clip.IsCamera?"camera":"overlay");
   if(role!="camera"&&role!="overlay")throw new ArgumentException("Use camera or overlay for role.");
   clip.IsCamera=role=="camera";
   clip.X = Bounded(patch,"x",clip.X,0,1);
   clip.Y = Bounded(patch,"y",clip.Y,0,1);
   clip.Width = Bounded(patch,"width",clip.Width,.02,1.5);
   clip.Volume = Bounded(patch,"volume",clip.Volume,0,1);
   clip.MaskCornerRadius = Bounded(patch,"maskCornerRadius",clip.MaskCornerRadius,0,.5);
   clip.MaskShape = StringArg(patch,"maskShape",clip.MaskShape);
   clip.CameraMode = StringArg(patch,"cameraMode",clip.CameraMode);
   if (!ProjectVideo.Shape(clip.MaskShape,clip.IsCamera) || !ProjectVideo.CameraMode(clip.CameraMode))
    throw new ArgumentException("Invalid video mask shape or camera mode.");
  }

  static void PatchVideo(EditDocument doc,VideoClip clip,Dictionary<string,object> patch) {
   if(patch.ContainsKey("audioLink")){
    Keys(patch,"audioLink");
    string operation=StringArg(patch,"audioLink");
    if(operation=="detach")DetachOverlayAudio(doc,clip);
    else if(operation=="reattach")ReattachOverlayAudio(doc,clip);
    else throw new ArgumentException("Use detach or reattach for the audioLink action.");
    return;
   }
   Keys(patch,"timing","sourceStart","playbackRate","x","y","width","volume","maskShape","maskCornerRadius","cameraMode","layerIndex","role","mirror","contentScale","contentPosition");
   if(patch.ContainsKey("contentScale")||patch.ContainsKey("contentPosition")){
    if(StringArg(patch,"role",clip.IsCamera?"camera":"overlay")!="camera")
     throw new ArgumentException("Content framing fields apply to camera tracks.");
    clip.ContentScale=Bounded(patch,"contentScale",clip.ContentScale,1,4);
    if(patch.ContainsKey("contentPosition")){
     var center=Map(patch["contentPosition"]);
     Keys(center,"x","y");
     clip.ContentX=Bounded(center,"x",clip.ContentX,0,1);
     clip.ContentY=Bounded(center,"y",clip.ContentY,0,1);
    }
   }
   object mirror;
   if(patch.TryGetValue("mirror",out mirror)){
    if(!(mirror is bool))throw new ArgumentException("Camera mirror must be true or false.");
    clip.Mirror=(bool)mirror;
   }
   if(clip.FollowsRecording&&(patch.ContainsKey("timing")||patch.ContainsKey("sourceStart")||
      patch.ContainsKey("playbackRate")||patch.ContainsKey("role")))
    throw new ArgumentException("Recorded camera timing and role follow the recording.");
   double sourceLength = clip.Duration*clip.PlaybackRate;
   clip.SourceStart = OptionalNumber(patch,"sourceStart",clip.SourceStart);
   clip.PlaybackRate = Bounded(patch,"playbackRate",clip.PlaybackRate,.25,Cut.MaxSpeed);
   clip.Duration = sourceLength/clip.PlaybackRate;
   if (patch.ContainsKey("timing")) {
    var timing = Map(patch["timing"]);
    Keys(timing,"start","duration");
    clip.Start = OptionalNumber(timing,"start",clip.Start);
    clip.Duration = OptionalNumber(timing,"duration",clip.Duration);
   }
   ApplyVideoStyle(clip,patch);
   if (patch.ContainsKey("layerIndex")) {
    double index = Bounded(patch,"layerIndex",0,0,doc.VideoClips.Count-1);
    if (index != Math.Truncate(index)) throw new ArgumentException("layerIndex must be an integer.");
    doc.VideoClips.Remove(clip);
    doc.VideoClips.Insert((int)index,clip);
   }
   ProjectVideo.Validate(doc);
  }

  string selectedCameraId;
  string selectedCameraMoveId;

  static VideoClip RecordingCameraForInspector(EditDocument doc,Cut cut,bool author=false){
   var effective=ProjectVideo.CameraForCut(doc,cut);
   if(!author||effective==null)return effective;
   if(cut.MacSegmentCameraStyle==null)
    cut.MacSegmentCameraStyle=new VideoClip{IsCamera=true}.WithMacAppearance(effective);
   return cut.MacSegmentCameraStyle;
  }

  void BuildCameraInspector() {
   var cut=Doc.CutAt(position);
   var imported=RecordingCameraForInspector(Doc,cut);
   var cameraOptions=Doc.VideoClips.Where(c=>c.IsCamera);
   var cameras=(imported==null?cameraOptions:new[]{imported}.Concat(cameraOptions)).ToArray();
   if(cameras.Length==0){Note("当前项目没有摄像头轨道。");return;}
   var camera=cameras.FirstOrDefault(c=>c.Id==selectedCameraId)??cameras[0];
   var move=Doc.CameraMoves.FirstOrDefault(m=>m.Id==selectedCameraMoveId);
   if(move!=null){BuildCameraMoveInspector(move);return;}
   bool editingRecording=Object.ReferenceEquals(camera,imported);
   Action<Action<VideoClip>> edit=change=>{
    if(editingRecording&&!Object.ReferenceEquals(cut,Doc.CutAt(position))){BuildInspector();return;}
    var target=editingRecording?RecordingCameraForInspector(Doc,cut,true):camera;
    if(target!=null)change(target);
   };
   if(cameras.Length>1){
    var picker=new System.Windows.Controls.ComboBox {ItemsSource=cameras,DisplayMemberPath="Name",SelectedItem=camera};
    picker.SelectionChanged+=(s,e)=>{
     var selected=picker.SelectedItem as VideoClip;
     if(selected!=null){selectedCameraId=selected.Id;BuildInspector();}
    };
    inspector.Children.Add(picker);
   }
   Section(EditorLanguage.T("画中画"));
   Toggle("隐藏摄像头",camera.Hidden,v=>edit(target=>target.Hidden=v));
   Toggle("全屏摄像头",camera.Fullscreen,v=>edit(target=>target.Fullscreen=v));
   PositionPad(camera.X,camera.Y,(x,y)=>edit(target=>{target.X=x;target.Y=y;}));
   Slider("画框宽度",.02,1.5,camera.Width,"×",v=>edit(target=>target.Width=v));
   Buttons(ProjectVideo.CameraShapes,camera.MaskShape,shape=>{
    Checkpoint();edit(target=>target.MaskShape=shape);Changed();BuildInspector();
   });
   if(camera.MaskShape!="矩形"&&camera.MaskShape!="圆形")Slider("圆角",0,.5,camera.MaskCornerRadius,"",v=>edit(target=>target.MaskCornerRadius=v));
   Slider("摄像头描边",0,18,camera.BorderWidth,"",v=>edit(target=>target.BorderWidth=v));
   Slider("摄像头阴影",0,1,camera.ShadowStrength,"",v=>edit(target=>target.ShadowStrength=v));
   if(camera.MacDockedCamera)Slider("缩放联动",.1,2,camera.MacScaleDuringZoom,"",v=>edit(target=>target.MacScaleDuringZoom=v));
   Section("取景");
   Toggle("水平镜像",camera.Mirror,v=>edit(target=>target.Mirror=v));
   Slider("取景倍率",1,4,camera.ContentScale,"×",v=>edit(target=>target.ContentScale=v));
   PositionPad(camera.ContentX,camera.ContentY,(x,y)=>edit(target=>{target.ContentX=x;target.ContentY=y;}));
   Section(EditorLanguage.T("美颜"));
   if(WindowsCameraFaceBoxes.Supported()){
    Slider("磨皮",0,1,camera.BeautySmoothing,"",v=>edit(target=>target.BeautySmoothing=v));
    Slider("提亮",0,1,camera.BeautyWhitening,"",v=>edit(target=>target.BeautyWhitening=v));
   }else Note("此 Windows 当前不支持本地人脸检测。");
   if(editingRecording)inspector.Children.Add(UI.Button("恢复录制默认",()=>{
    if(!Object.ReferenceEquals(cut,Doc.CutAt(position))){BuildInspector();return;}
    if(cut.MacSegmentCameraStyle==null)return;Checkpoint();cut.MacSegmentCameraStyle=null;Changed();BuildInspector();
   }));
   if(!camera.MacDockedCamera)inspector.Children.Add(UI.Button("＋ 添加摄像头运镜",()=>AddCameraMove(editingRecording?(RecordingCameraForInspector(Doc,Doc.CutAt(position))??camera):camera)));
   if(camera.MacDockedCamera){
    Func<VideoClip> live=()=>editingRecording?RecordingCameraForInspector(Doc,Doc.CutAt(position)):camera;
    Section(EditorLanguage.T("在播放头切换布局"));
    inspector.Children.Add(UI.Button(EditorLanguage.T("当前"),()=>{
     var source=live();if(source!=null)ApplyInspectorCameraLayout(CreateCameraMove(source,0,0));
    }));
    inspector.Children.Add(UI.Button(EditorLanguage.T("全屏"),()=>{
     var source=live();if(source!=null)
      ApplyInspectorCameraLayout(new CameraMove{Layout="fullscreen",Width=1,Roundness=Math.Min(.5,source.MaskCornerRadius*2)});
    }));
    inspector.Children.Add(UI.Button(EditorLanguage.T("画中画"),()=>{
     var source=live();if(source==null)return;
     var target=CreateCameraMove(source,0,0);target.Layout=CameraShapeLayout(source.MaskShape);
     ApplyInspectorCameraLayout(target);
    }));
    System.Windows.Controls.Button menu=null;
    menu=UI.Button(EditorLanguage.T("我的摄像头布局预设"),()=>OpenCameraLayouts(menu,live));
    UI.MenuKeyboardEntry(menu);inspector.Children.Add(menu);
   }
  }

  // The Mac inspector uses click-to-create timing and keeps both layouts on the same timeline.
  static CameraMove FitCameraLayoutClick(EditDocument doc,double at,bool paired,double requestedLength=0){
   const double tolerance=.0001,minimum=.16;
   double duration=doc.Length, speed=doc.Style.ZoomTransition;
   if(!EditDocument.Finite(at)||!EditDocument.Finite(duration)||duration<=0)return null;
   double start=EditDocument.Clamp(at,0,duration);
   var occupied=doc.CameraMoves.Select(m=>new[]{m.Start,m.End,m.Exit});
   if(paired)occupied=occupied.Concat(doc.ScreenMotions.Select(m=>new[]{m.Start,m.End,m.Return}));
   var entries=occupied.ToArray();
   var previous=entries.Where(v=>v[0]<=start+tolerance).OrderBy(v=>v[0]).LastOrDefault();
   double threshold=previous==null?-1:previous[0];
   var next=entries.Where(v=>v[0]>threshold+tolerance).OrderBy(v=>v[0]).FirstOrDefault();
   double lower=previous==null?0:previous[1],clear=previous==null?0:lower+(previous[2]>tolerance?previous[2]:speed);
   double upper=next==null?duration:next[0];
   if(upper-lower<=.001)return null;
   start=EditDocument.Clamp(start,lower,upper);
   if(start<clear)start=lower;
   double length=requestedLength<.08?EditDocument.Clamp(duration*.15,.5,1.2):Math.Max(minimum,requestedLength);
   double end=start+length;
   if(end>upper){
    end=upper;
    double shifted=Math.Max(end-length,lower);
    start=upper-shifted>=minimum?shifted:lower;
   }
   if(end-start<minimum-tolerance||end-start<=.001)return null;
   return new CameraMove{Start=start,End=end,Enter=Math.Min(speed,end-start),
    Exit=Math.Min(speed,Math.Max(upper-end,0)),Easing=doc.Style.ZoomEasing,MacTiming=true};
  }

  static CameraMove ApplyCameraLayout(EditDocument doc,double at,CameraMove target,ScreenMotionState screenTarget,Action checkpoint=null){
   bool paired=screenTarget!=null;
   var activeCamera=doc.CameraMoves.FirstOrDefault(m=>at>=m.Start&&at<m.End);
   var activeScreen=paired?doc.ScreenMotions.FirstOrDefault(m=>at>=m.Start&&at<m.End):null;
   var camera=activeCamera??FitCameraLayoutClick(doc,at,paired);
   if(camera==null)return null;
   if(activeCamera==null&&doc.CameraMoves.Any(m=>m.Start<camera.End-1e-8&&m.End>camera.Start+1e-8))return null;
   if(paired&&activeScreen==null&&doc.ScreenMotions.Any(m=>m.Start<camera.End-1e-8&&m.End>camera.Start+1e-8))return null;
   string group=paired?(camera.GroupId??(activeScreen==null?null:activeScreen.GroupId)??Guid.NewGuid().ToString("N")):null;
   if(checkpoint!=null)checkpoint();
   camera.Layout=target.Layout;camera.X=target.X;camera.Y=target.Y;camera.Width=target.Width;
   camera.Roundness=target.Roundness;camera.Opacity=target.Opacity;camera.GroupId=group;
   if(activeCamera==null){doc.CameraMoves.Add(camera);doc.CameraMoves.Sort((a,b)=>a.Start.CompareTo(b.Start));}
   if(paired){
    if(activeScreen==null){
     activeScreen=new ScreenMotionClip{Start=camera.Start,End=camera.End,Transition=camera.Enter,Return=camera.Exit,
      PostRoll=true,Easing=camera.Easing,Curve=camera.Curve,LeadOffset=camera.LeadOffset,ReturnOffset=camera.ReturnOffset};
     doc.ScreenMotions.Add(activeScreen);doc.ScreenMotions.Sort((a,b)=>a.Start.CompareTo(b.Start));
    }
    activeScreen.Target=screenTarget.Copy();activeScreen.GroupId=group;
   }
   return camera;
  }

  static string CameraLayoutPreference {
   get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","camera-layouts.json");}
  }
  static List<SavedCameraLayout> ReadCameraLayouts(string path){
   if(!File.Exists(path))return new List<SavedCameraLayout>();
   var values=EditDocument.Serializer().Deserialize<List<SavedCameraLayout>>(File.ReadAllText(path));
   if(values==null||values.Any(v=>v==null||!v.Valid()))throw new InvalidDataException("Invalid saved camera layout.");
   return values;
  }
  static void WriteCameraLayouts(string path,List<SavedCameraLayout> values){
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   var temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(temporary,EditDocument.Serializer().Serialize(values));
    if(File.Exists(path))File.Replace(temporary,path,null);else File.Move(temporary,path);
   }finally{if(File.Exists(temporary))File.Delete(temporary);}
  }
  static SavedCameraLayout CaptureCameraLayout(EditDocument doc,double at,VideoClip camera,string name){
   var cut=doc.CutAt(at);var canvas=(cut==null?null:cut.MacSegmentCanvasStyle)??doc.Style;
   return new SavedCameraLayout{Name=name.Trim(),Layout=CameraShapeLayout(camera.MaskShape),CameraX=camera.X,CameraY=camera.Y,
    CameraSize=camera.Width,CameraRoundness=Math.Min(.5,camera.MaskCornerRadius*2),ScreenX=canvas.X,ScreenY=canvas.Y,ScreenScale=canvas.Scale};
  }
  static void SaveCameraLayout(string path,SavedCameraLayout value){
   if(!value.Valid())throw new InvalidDataException("Invalid camera layout.");
   var values=ReadCameraLayouts(path);values.RemoveAll(v=>v.Name==value.Name);values.Add(value);WriteCameraLayouts(path,values);
  }

  void OpenCameraLayouts(System.Windows.Controls.Button anchor,Func<VideoClip> live){
   try{
    string path=CameraLayoutPreference;
    var presets=ReadCameraLayouts(path);
    var menu=UI.PopupMenu(Window,anchor);
    Action<string,Action> add=(label,apply)=>{
     var item=new System.Windows.Controls.MenuItem{Header=label};
     item.Click+=(sender,args)=>{try{apply();}catch(Exception error){Error(error);}};
     menu.Items.Add(item);
    };
    foreach(var preset in presets){
     var selected=preset;add(selected.Name,()=>{if(live()!=null)ApplyInspectorCameraLayout(selected.TargetCamera(),selected.TargetScreen());});
    }
    if(presets.Count>0)menu.Items.Add(new System.Windows.Controls.Separator());
    add("存为预设",()=>{
     var current=live();if(current==null)return;
     var dialog=new AppDialogWindow(Window,"保存布局预设",null,
      new[]{new DialogAction("cancel","取消"),new DialogAction("save","保存",true,true)},input:"");
     Pause();dialog.ShowDialog();
     if(dialog.Result!="save")return;
     SaveCameraLayout(path,CaptureCameraLayout(Doc,position,current,dialog.Input.Text));Status("布局预设已保存");
    });
    if(presets.Count>0)menu.Items.Add(new System.Windows.Controls.Separator());
    foreach(var preset in presets){
     var selected=preset;
     add("删除 "+selected.Name,()=>{
      var values=ReadCameraLayouts(path);values.RemoveAll(v=>v.Name==selected.Name);WriteCameraLayouts(path,values);
      Status("布局预设已删除");
     });
    }
    anchor.ContextMenu=menu;menu.IsOpen=true;
   }catch(Exception error){Error(error);}
  }

  void ApplyInspectorCameraLayout(CameraMove camera,ScreenMotionState screen=null){
   var result=ApplyCameraLayout(Doc,position,camera,screen,Checkpoint);
   if(result==null){Status("播放头附近没有足够空间添加布局。");return;}
   Changed();SelectCameraMove(result);
  }

  static string CameraShapeLayout(string shape){
   return shape=="圆形"?"circle":shape=="方形"?"square":
    shape=="横向"?"horizontal":shape=="纵向"?"vertical":
    shape=="矩形"?"rectangle":shape=="圆角矩形"?"roundedRectangle":"original";
  }

  static CameraMove CreateCameraMove(VideoClip camera,double start,double end){
   var move=new CameraMove{Start=start,End=end,X=camera.X,Y=camera.Y,Width=camera.Width,
    Roundness=camera.MaskShape=="圆形"?.5:camera.MaskShape=="矩形"?0:camera.MaskCornerRadius};
   if(camera.MacDockedCamera){
    move.MacTiming=true;
    move.Layout=camera.Fullscreen?"fullscreen":camera.MaskShape=="圆形"?"circle":
     camera.MaskShape=="方形"?"square":camera.MaskShape=="横向"?"horizontal":
     camera.MaskShape=="纵向"?"vertical":"original";
    move.Roundness=Math.Min(.5,camera.MaskCornerRadius*2);
   }
   return move;
  }
  void AddCameraMove(VideoClip camera){
   var existing=Doc.CameraMoves.FirstOrDefault(m=>position>=m.Start&&position<m.End);
   if(existing!=null){SelectCameraMove(existing);return;}
   double start=position,end=Math.Min(Doc.Length,start+3);
   end=Doc.CameraMoves.Where(m=>m.Start>start).Select(m=>m.Start).Concat(new[]{end}).Min();
   if(end-start<.05){Status("请将播放头移到至少有 0.05 秒空余的位置。");return;}
   AddCameraMove(CreateCameraMove(camera,start,end));
  }
  void AddCameraMove(CameraMove move){
   SetTimelineTrackVisibility(TimelineOptionalTrack.CameraMotion,true);
   Checkpoint();
   Doc.CameraMoves.Add(move);
   Changed();
   SelectCameraMove(move);
  }
  void SelectCameraMove(CameraMove move,bool seek=true){
   selectedCameraMoveId=move.Id;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   tab="摄像头";
   if(seek)Seek((move.Start+move.End)/2);
   BuildRail();BuildInspector();
  }
  bool DeleteSelectedCameraMove(){
   if(tab!="摄像头")return false;
   var move=Doc.CameraMoves.FirstOrDefault(m=>m.Id==selectedCameraMoveId);
   if(move==null)return false;
   CommitParity(new Dictionary<string,object>(),draft=>RemoveMotionClips(draft,new HashSet<string>{move.Id}));
   selectedCameraMoveId=null;
   BuildInspector();
   return true;
  }
  void BuildCameraMoveInspector(CameraMove move){
   Section("摄像头运镜");
   if(move.MacTiming){
    AddMotionDurationInput(move.Start,move.End,Doc.CameraMoves.Where(m=>m!=move).Select(m=>m.Start),
     (draft,duration)=>{
      var clip=draft.CameraMoves.Single(item=>item.Id==move.Id);
      clip.End=clip.Start+duration;
     },()=>SelectCameraMove(Doc.CameraMoves.Single(item=>item.Id==move.Id),seek:false));
   }else{
    Number("开始 / 秒",move.Start,v=>ResizeCameraMove(move,true,v));
    Number("开始回落 / 秒",move.End,v=>ResizeCameraMove(move,false,v));
   }
   Choices("目标布局",move.Layout,CameraMove.Layouts,value=>move.Layout=value);
   if(move.Layout!="fullscreen"){
    PositionPad(move.X,move.Y,(x,y)=>{move.X=x;move.Y=y;});
    Slider("目标宽度",.02,1.5,move.Width,"×",v=>move.Width=v);
    if(move.Layout!="circle"&&move.Layout!="rectangle")
     Slider("目标圆角",0,.5,move.Roundness,"",v=>move.Roundness=v);
   }
   Slider("目标不透明度",0,1,move.Opacity,"",v=>move.Opacity=v);
   Choices("过渡曲线",move.Easing,ZoomEasings,value=>move.Easing=value);
   if(move.Easing=="custom")CurveControls(move.Curve,value=>move.Curve=value);
   if(move.MacTiming){
    AddMotionTimingSlider("进入时长","进入时长",0,move.End-move.Start,move.Enter,(draft,value)=>{
     var clip=draft.CameraMoves.Single(item=>item.Id==move.Id);
     clip.Enter=value;clip.PreferredLeadInDuration=value;clip.LeadOffset=0;
    },()=>SelectCameraMove(Doc.CameraMoves.Single(item=>item.Id==move.Id),seek:false));
   }else{
    Slider("进入时长",0,5,move.Enter," 秒",v=>move.Enter=v);
    Slider("退出时长",0,5,move.Exit," 秒",v=>move.Exit=v);
   }
   inspector.Children.Add(UI.Button("删除摄像头运镜",()=>DeleteSelectedCameraMove()));
   inspector.Children.Add(UI.Button("返回画中画设置",()=>{selectedCameraMoveId=null;BuildInspector();DrawTimeline();}));
  }
  void AddMotionDurationInput(double start,double end,IEnumerable<double> otherStarts,
   Action<EditDocument,double> set,Action select){
   double duration=end-start;
   double next=otherStarts.Where(at=>at>start).DefaultIfEmpty(start+Math.Max(3,duration)).Min();
   double maximum=Math.Max(0,Math.Min(next,Doc.Length)-start);
   double minimum=Math.Min(.08,maximum);
   AddMotionTimingSlider("时长 / 秒","运动片段时长",minimum,maximum,duration,set,select);
  }
  void AddMotionTimingSlider(string label,string tag,double minimum,double maximum,double current,
   Action<EditDocument,double> set,Action select){
   double original=EditDocument.Clamp(current,minimum,maximum);
   PolishedNumber(label,original,value=>set(Doc,value),value=>EditDocument.Clamp(value,minimum,maximum));
   var slider=new System.Windows.Controls.Slider{Tag=tag,Minimum=minimum,Maximum=maximum,
    Value=original,IsMoveToPointEnabled=true};
   System.Windows.Automation.AutomationProperties.SetName(slider,label);
   inspector.Children.Add(slider);
   var project=Doc;
   long revision=mcpRevision;
   bool dragging=false,resetting=false;
   Action cancel=()=>{
    if(!dragging)return;
    dragging=false;motionMovePreview=null;
    resetting=true;slider.Value=original;resetting=false;
    RefreshPreview();
   };
   Action<double> commit=value=>{
    if(!ReferenceEquals(project,Doc)||revision!=mcpRevision||Math.Abs(value-original)<1e-8)return;
    try{CommitParity(new Dictionary<string,object>(),draft=>set(draft,value));select();}
    catch(Exception ex){BuildInspector();Error(ex);}
   };
   slider.PreviewMouseLeftButtonDown+=(s,e)=>{
    if(!ReferenceEquals(project,Doc)||revision!=mcpRevision||mcpExporting)return;
    if(playing)Pause();
    dragging=true;
   };
   slider.ValueChanged+=(s,e)=>{
    if(resetting||!ReferenceEquals(project,Doc)||revision!=mcpRevision||mcpExporting)return;
    if(!dragging){commit(slider.Value);return;}
    if(Math.Abs(slider.Value-original)<1e-8)motionMovePreview=null;
    else{
     var draft=EditDocument.Deserialize(project.Serialize());
     set(draft,slider.Value);
     motionMovePreview=draft;
    }
    RefreshPreview();
   };
   slider.PreviewMouseLeftButtonUp+=(s,e)=>{
    if(!dragging)return;
    double value=slider.Value;
    bool edited=motionMovePreview!=null;
    cancel();
    if(edited)commit(value);
   };
   slider.LostMouseCapture+=(s,e)=>cancel();
   slider.Unloaded+=(s,e)=>cancel();
   slider.PreviewKeyDown+=(s,e)=>{
    if(!dragging||e.Key!=System.Windows.Input.Key.Escape)return;
    cancel();
    var thumb=System.Windows.Input.Mouse.Captured as System.Windows.Controls.Primitives.Thumb;
    if(thumb!=null&&slider.IsMouseCaptureWithin)thumb.CancelDrag();
    e.Handled=true;
   };
  }
  void ResizeCameraMove(CameraMove move,bool start,double value){
   ResizeCameraMove(Doc,move,start,value);
  }
  static void ResizeCameraMove(EditDocument doc,CameraMove move,bool start,double value){
   double oldStart=move.Start,oldEnd=move.End;
   if(start){
    double previous=doc.CameraMoves.Where(m=>m!=move&&m.End<=move.Start+1e-8)
     .Select(m=>m.End).DefaultIfEmpty(0).Max();
    move.Start=EditDocument.Clamp(value,previous,Math.Max(previous,move.End-.05));
   }else{
    double next=doc.CameraMoves.Where(m=>m!=move&&m.Start>=move.End-1e-8)
     .Select(m=>m.Start).DefaultIfEmpty(doc.Length).Min();
    move.End=EditDocument.Clamp(value,Math.Min(next,move.Start+.05),next);
   }
   SyncMotionGroup(doc,move.GroupId,move.Id,move.Start-oldStart,move.End-oldEnd);
  }
  static void MoveCameraMotion(EditDocument d,CameraMove clip,double originalStart,double length,double delta,double before,double after,Action restore){
   restore();
   clip.Start=EditDocument.Clamp(originalStart+delta,before,Math.Max(before,after-length));
   clip.End=clip.Start+length;
   double applied=clip.Start-originalStart;
   SyncMotionGroup(d,clip.GroupId,clip.Id,applied,applied);
  }

  static bool CanSplitMotion(double start,double end,double time){
   return EditDocument.Finite(time)&&time-start>=.0499&&end-time>=.0499;
  }

  static double SplitRightLead(double start,double end,double lead,double time,double defaultLead){
   double remaining=start+Math.Min(lead,end-start)-time;
   return Math.Min(remaining>.0001?remaining:defaultLead,end-time);
  }

  static bool CanTrimMacMotion(double start,double end,double time,bool leading){
   return time>start+.01&&time<end-.01&&(leading?end-time:time-start)>=.08-1e-8;
  }

  static void TrimMacMotionTiming(double time,bool leading,double defaultReturn,ref double start,ref double end,
   ref double enter,ref double exit,ref double leadOffset,ref double returnOffset,
   ref double? preferredLead,ref double? preferredReturn){
   preferredLead=preferredLead??enter;
   preferredReturn=preferredReturn??(exit>.0001?exit:Math.Max(0,defaultReturn));
   if(leading){start=time;leadOffset=0;}
   else{end=time;returnOffset=0;}
   enter=Math.Min(enter,end-start);
   exit=Math.Min(exit,end-start);
  }

  void TrimMacCameraAtPlayhead(CameraMove clip,double time,bool leading){
   if(!CanTrimMacMotion(clip.Start,clip.End,time,leading))return;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var target=draft.CameraMoves.Single(item=>item.Id==clip.Id);
    TrimMacMotionTiming(time,leading,draft.Style.ZoomTransition,ref target.Start,ref target.End,
     ref target.Enter,ref target.Exit,ref target.LeadOffset,ref target.ReturnOffset,
     ref target.PreferredLeadInDuration,ref target.PreferredReturnDuration);
    NormalizeEditedMotionReturns(draft.CameraMoves,m=>m.Id,m=>m.GroupId,m=>m.Start,m=>m.End,clip.Id,null,(item,gap)=>{
     if(item.MacTiming)RestoreMotionReturn(gap,item.Enter,ref item.PreferredLeadInDuration,
      ref item.PreferredReturnDuration,ref item.Exit,ref item.ReturnOffset,draft.Style.ZoomTransition);
    });
   });
   Seek(time);
   SelectCameraMove(Doc.CameraMoves.Single(item=>item.Id==clip.Id),seek:false);
   DrawTimeline();
  }

  void SplitCameraMotionAt(string id,double time){
   var clip=Doc.CameraMoves.SingleOrDefault(m=>m.Id==id);
   if(clip==null||!clip.MacTiming||!CanSplitMotion(clip.Start,clip.End,time))return;
   var left=clip.Copy();
   if(!ProjectVideo.BakeCameraSplitTarget(Doc,left,time))return;
   var right=clip.Copy();
   left.Id=Guid.NewGuid().ToString("N");right.Id=Guid.NewGuid().ToString("N");
   left.PreferredLeadInDuration=right.PreferredLeadInDuration=clip.PreferredLeadInDuration??clip.Enter;
   left.PreferredReturnDuration=right.PreferredReturnDuration=RequestedMotionReturn(clip.PreferredReturnDuration,clip.Exit,Doc.Style.ZoomTransition);
   left.End=time;left.Enter=Math.Min(clip.Enter,time-clip.Start);left.Exit=0;left.ReturnOffset=0;
   right.Start=time;right.Enter=SplitRightLead(clip.Start,clip.End,clip.Enter,time,Doc.Style.ZoomTransition);right.LeadOffset=0;
   CommitParity(new Dictionary<string,object>(),draft=>{
    int index=draft.CameraMoves.FindIndex(m=>m.Id==id);
    draft.CameraMoves[index]=left;draft.CameraMoves.Insert(index+1,right);
   });
   SelectCameraMove(right,seek:false);
   DrawTimeline();
  }

  void BindCameraMoveDrag(System.Windows.Controls.Button element,CameraMove move,double pixels){
   double start=move.Start,length=move.End-start;
   double before=Doc.CameraMoves.Where(m=>m!=move&&m.End<=start+1e-8).Select(m=>m.End).DefaultIfEmpty(0).Max();
   double after=Doc.CameraMoves.Where(m=>m!=move&&m.Start>=move.End-1e-8).Select(m=>m.Start).DefaultIfEmpty(Doc.Length).Min();
   BindMotionMove(element,pixels,start,(draft,delta)=>{
    var clip=draft.CameraMoves.Single(m=>m.Id==move.Id);
    MoveCameraMotion(draft,clip,start,length,delta,before,after,()=>{});
    return clip.Start;
   },click=>SelectCameraMove(Doc.CameraMoves.Single(m=>m.Id==move.Id),seek:click),
    split:time=>SplitCameraMotionAt(move.Id,time));
  }

  EditDocument motionMovePreview;
  void BindMotionMove(System.Windows.FrameworkElement element,double pixels,double originalStart,
   Func<EditDocument,double,double> move,Action<bool> select,Func<System.Windows.Input.MouseEventArgs,double> pointerX=null,
   Action<double> split=null){
   pointerX=pointerX??(e=>e.GetPosition(timeline).X);
   double originalLeft=System.Windows.Controls.Canvas.GetLeft(element);
   bool tracking=false;
   double pointer=0,applied=0;
   EditDocument project=null;
   long revision=0;
   Action cancel=()=>{
    if(!tracking)return;
    tracking=false;motionMovePreview=null;
    System.Windows.Controls.Canvas.SetLeft(element,originalLeft);
    RefreshPreview();
   };
   element.PreviewMouseLeftButtonDown+=(sender,e)=>{
    if(pixels<=0||mcpExporting)return;
    var modifiers=motionLaneTestModifiers==null?System.Windows.Input.Keyboard.Modifiers:motionLaneTestModifiers();
    if(split!=null&&(modifiers&System.Windows.Input.ModifierKeys.Alt)!=0){
     e.Handled=true;
     try{split(VisualDragPointer(e).X/pixels);}catch(Exception ex){Error(ex);}
     return;
    }
    if(!element.CaptureMouse())return;
    project=Doc;revision=mcpRevision;pointer=pointerX(e);
    applied=0;tracking=true;e.Handled=true;
   };
   element.PreviewMouseMove+=(sender,e)=>{
    if(!tracking)return;
    double distance=pointerX(e)-pointer;
    if(Math.Abs(distance)<System.Windows.SystemParameters.MinimumHorizontalDragDistance)distance=0;
    double delta=distance/pixels;
    if(snap)delta=Math.Round(delta*project.FrameRate)/project.FrameRate;
    if(delta==applied)return;
    if(!ReferenceEquals(project,Doc)||revision!=mcpRevision){element.ReleaseMouseCapture();return;}
    if(playing)Pause();
    applied=delta;
    var draft=EditDocument.Deserialize(project.Serialize());
    double start=move(draft,delta);
    motionMovePreview=Math.Abs(start-originalStart)>1e-8?draft:null;
    System.Windows.Controls.Canvas.SetLeft(element,originalLeft+(start-originalStart)*pixels);
    RefreshPreview();e.Handled=true;
   };
   element.PreviewMouseLeftButtonUp+=(sender,e)=>{
    if(!tracking)return;
    bool changed=motionMovePreview!=null;
    bool click=Math.Abs(pointerX(e)-pointer)<System.Windows.SystemParameters.MinimumHorizontalDragDistance;
    cancel();element.ReleaseMouseCapture();e.Handled=true;
    if(!ReferenceEquals(project,Doc)||revision!=mcpRevision)return;
    try{
     if(changed)CommitParity(new Dictionary<string,object>(),draft=>move(draft,applied));
     select(!changed&&click);
    }catch(Exception ex){DrawTimeline();Error(ex);}
   };
   element.LostMouseCapture+=(sender,e)=>cancel();
  }

  System.Windows.Controls.Border AddMotionTrimHandle(double edge,double row,double height,double pixels,double inset,
   Func<EditDocument,double,double> trim,Action select,Func<System.Windows.Input.MouseEventArgs,double> pointerX=null,Action<double> split=null){
   var grip=new System.Windows.Controls.Border{Width=6,Height=height,
    Background=UI.Brush("#B1A18A"),Cursor=System.Windows.Input.Cursors.SizeWE};
   System.Windows.Controls.Canvas.SetLeft(grip,Math.Max(0,edge*pixels-inset));
   System.Windows.Controls.Canvas.SetTop(grip,row);
   BindMotionMove(grip,pixels,edge,trim,click=>select(),pointerX,split);
   timeline.Children.Add(grip);
   return grip;
  }

  static CameraMove FitDraggedCameraMove(EditDocument doc,double start,double end){
   var move=FitCameraLayoutClick(doc,Math.Min(start,end),false,Math.Abs(end-start));
   if(move==null)return null;
   var cut=doc.CutAt(move.Start);
   var camera=ProjectVideo.CameraForCut(doc,cut)??doc.VideoClips.LastOrDefault(c=>c.IsCamera&&!c.Hidden&&
    (c.FollowsRecording?cut!=null&&!cut.Black&&cut.SourcePath==null:c.Start<=move.Start&&move.Start<c.End));
   if(camera==null||camera.Hidden)return null;
   move.Layout=CameraShapeLayout(camera.MaskShape);
   move.X=camera.X;move.Y=camera.Y;move.Width=Math.Min(camera.Width*1.25,1);
   move.Roundness=Math.Min(.5,camera.MacDockedCamera?camera.MaskCornerRadius*2:camera.MaskCornerRadius);
   return move;
  }

  bool HasTimelineCameraMedia {get{return Doc.VideoClips.Any(c=>c.IsCamera&&!c.Hidden)||
   Doc.Recordings.Any(r=>r.Camera!=null&&!r.Camera.Hidden);}}
  void DrawCameraMoves(double pixels){
   if(timelineCameraTrackVisible==false||(Doc.CameraMoves.Count==0&&!HasTimelineCameraMedia))return;
   DrawMotionCreationLane<CameraMove>(pixels,timeline.Height+1,FitDraggedCameraMove,m=>new CutRange(m.Start,m.End),AddCameraMove,motionLane:true);
   var labels=Find<System.Windows.Controls.StackPanel>("TimelineLabels");
   labels.Children.Add(new System.Windows.Controls.Border {Height=38,Child=CompactTrackLabel("camera","摄像头运镜"),
    Background=System.Windows.Media.Brushes.Transparent,
    ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.CameraMotion,Doc.CameraMoves.Count,draft=>draft.CameraMoves.Clear())});
   DecorateTimelineLabel((System.Windows.Controls.Border)labels.Children[labels.Children.Count-1],Doc.CameraMoves.Count,TimelineOptionalTrack.CameraMotion);
   foreach(var move in Doc.CameraMoves){
    var clip=UI.Button("摄像头运镜",()=>SelectCameraMove(move));
    clip.Width=Math.Max(4,(move.End-move.Start)*pixels-3);
    clip.Height=28;
    clip.FontSize=10;
    clip.Padding=new System.Windows.Thickness(2);
    clip.Background=UI.Brush(tab=="摄像头"&&move.Id==selectedCameraMoveId?"#A5C1E7":"#D4E1F6");
    System.Windows.Controls.Canvas.SetLeft(clip,move.Start*pixels);
    BindPrimaryClipboardExtra(clip,move.Id);
    System.Windows.Controls.Canvas.SetTop(clip,timeline.Height+3);
    clip.Tag=move.Id;BindCameraMoveDrag(clip,move,pixels);
    timeline.Children.Add(clip);
   }
   var selected=tab=="摄像头"?Doc.CameraMoves.FirstOrDefault(m=>m.Id==selectedCameraMoveId):null;
   if(selected!=null){
    double row=timeline.Height+3;
    foreach(bool leading in new[]{true,false}){
     double edge=leading?selected.Start:selected.End;
     AddMotionTrimHandle(edge,row,28,pixels,leading?0:6,(draft,delta)=>{
      var clip=draft.CameraMoves.Single(m=>m.Id==selected.Id);
      ResizeCameraMove(draft,clip,leading,edge+delta);
      return leading?clip.Start:clip.End;
     },()=>SelectCameraMove(Doc.CameraMoves.Single(m=>m.Id==selected.Id),seek:false),
      split:time=>SplitCameraMotionAt(selected.Id,time));
    }
   }
   timeline.Height+=38;
  }

  static VideoClip CameraSyncSource(EditDocument doc,Cut cut){
   if(cut==null||cut.Black)return null;
   var recorded=doc.RecordingSource(cut);
   return recorded==null
    ?cut.SourcePath==null?doc.VideoClips.LastOrDefault(c=>c.IsCamera&&c.FollowsRecording):null
    :recorded.Camera;
  }

  bool AddCameraSyncAnchor(double outputTime){
   if(Doc==null||mcpExporting||!EditDocument.Finite(outputTime)||outputTime<0||outputTime>=Doc.Length)return false;
   int index;
   double source=Doc.SourceTime(outputTime,out index);
   var camera=CameraSyncSource(Doc,Doc.Cuts[index]);
   if(camera==null)return false;
   var anchors=camera.RecordingSyncAnchors;
   if(anchors!=null&&(anchors.Count>=10000||anchors.Any(a=>Math.Abs(a.Time-source)<1e-6)))return false;
   double correction=anchors==null?0:RecordingSyncAnchor.Correction(anchors,source);
   CommitParity(new Dictionary<string,object>(),draft=>{
    var target=CameraSyncSource(draft,draft.Cuts[index]);
    if(target.RecordingSyncAnchors==null)target.RecordingSyncAnchors=new List<RecordingSyncAnchor>();
    target.RecordingSyncAnchors.Add(new RecordingSyncAnchor{Time=source,Offset=correction});
    target.RecordingSyncAnchors.Sort((a,b)=>a.Time.CompareTo(b.Time));
   });
   Seek(outputTime);
   return true;
  }

  bool EditCameraSyncAnchor(double outputTime,double? delta,double? destination=null){
   if(Doc==null||mcpExporting||!EditDocument.Finite(outputTime)||outputTime<0||outputTime>=Doc.Length||
    delta.HasValue&&!EditDocument.Finite(delta.Value))return false;
   int index;
   double source=Doc.SourceTime(outputTime,out index);
   var camera=CameraSyncSource(Doc,Doc.Cuts[index]);
   var anchor=camera==null||camera.RecordingSyncAnchors==null?null:
    camera.RecordingSyncAnchors.FirstOrDefault(a=>Math.Abs(a.Time-source)<1e-6);
   if(anchor==null)return false;
   double seek=destination??outputTime;
   if(!EditDocument.Finite(seek)||seek<0||seek>=Doc.Length)return false;
   int destinationIndex;
   double targetSource=Doc.SourceTime(seek,out destinationIndex);
   if(CameraSyncSource(Doc,Doc.Cuts[destinationIndex])!=camera||
    camera.RecordingSyncAnchors.Any(a=>a!=anchor&&Math.Abs(a.Time-targetSource)<1e-6))return false;
   double offset=delta.HasValue?EditDocument.Clamp(anchor.Offset+delta.Value,-10,10):anchor.Offset;
   if(delta.HasValue&&offset==anchor.Offset&&Math.Abs(targetSource-anchor.Time)<1e-6)return false;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var anchors=CameraSyncSource(draft,draft.Cuts[index]).RecordingSyncAnchors;
    var target=anchors.Single(a=>a.Time==anchor.Time);
    if(delta.HasValue){
     target.Time=targetSource;target.Offset=offset;
     anchors.Sort((a,b)=>a.Time.CompareTo(b.Time));
    }else anchors.Remove(target);
   });
   Seek(seek);
   return true;
  }

  static CutRange CameraSyncAuditionRange(double time,double duration){
   return new CutRange(Math.Max(0,time-.35),Math.Min(duration,time+1.25));
  }

  void AuditionCameraSync(double time){
   if(!Window.IsVisible||Doc==null||recordingWorkSuspended||mcpExporting)return;
   var range=CameraSyncAuditionRange(time,Doc.Length);
   Seek(range.Start);
   Play(range.End,time);
  }

  System.Windows.Controls.ContextMenu CameraSyncMenu(System.Windows.FrameworkElement owner,VideoClip camera,double time){
   double fps=25;
   try{if(File.Exists(camera.Path))fps=StudioMedia.Import(camera.Path).FrameRate;}catch(Exception){fps=25;}
   double step=Math.Max(.04,1/Math.Max(1,fps));
   string ms=Math.Round(step*1000).ToString(CultureInfo.InvariantCulture)+" ms";
   var menu=UI.PopupMenu(Window,owner);
   Action<string,double?> add=(label,delta)=>{
    var item=new System.Windows.Controls.MenuItem{Header=label};
    item.Click+=(s,e)=>{try{if(EditCameraSyncAnchor(time,delta))AuditionCameraSync(time);}catch(Exception ex){Status(ex.Message);}};
    menu.Items.Add(item);
   };
   add(AgentUi("Delay Camera by ","画面延后 ")+ms,-step);
   add(AgentUi("Advance Camera by ","画面提前 ")+ms,step);
   menu.Items.Add(new System.Windows.Controls.Separator());
   add(AgentUi("Delete Sync Point","删除同步点"),null);
   return menu;
  }

  void BindCameraSyncDrag(System.Windows.FrameworkElement marker,double time,double pixels){
   System.Windows.Point origin=new System.Windows.Point();
   long revision=0;
   EditDocument document=null;
   bool dragging=false;
   Action clear=()=>{
    dragging=false;cancelPrimaryDrag=null;
    marker.RenderTransform=System.Windows.Media.Transform.Identity;
    if(marker.IsMouseCaptured)marker.ReleaseMouseCapture();
   };
   marker.MouseLeftButtonDown+=(s,e)=>{
    e.Handled=true;
    if(mcpExporting||System.Windows.Input.Mouse.Captured!=null||!marker.CaptureMouse())return;
    origin=e.GetPosition(timeline);document=Doc;revision=mcpRevision;
    dragging=true;cancelPrimaryDrag=clear;
   };
   marker.MouseMove+=(s,e)=>{
    if(!dragging)return;
    var delta=e.GetPosition(timeline)-origin;
    marker.RenderTransform=new System.Windows.Media.TranslateTransform(delta.X,Math.Max(-8,Math.Min(8,delta.Y)));
   };
   marker.MouseLeftButtonUp+=(s,e)=>{
    if(!dragging)return;
    var delta=e.GetPosition(timeline)-origin;
    clear();e.Handled=true;
    if(Doc!=document||mcpRevision!=revision||mcpExporting)return;
    if(delta.Length<2){Seek(time);return;}
    double destination=EditDocument.Clamp(time+delta.X/pixels,0,Math.Max(0,Doc.Length-1e-7));
    try{if(EditCameraSyncAnchor(time,-delta.Y*.01,destination))AuditionCameraSync(destination);}catch(Exception ex){Status(ex.Message);}
   };
   marker.LostMouseCapture+=(s,e)=>{if(dragging)clear();};
  }

  void DrawCameraSyncTrack(double pixels){
   if(!Doc.Cuts.Any(c=>CameraSyncSource(Doc,c)!=null))return;
   double row=timeline.Height;
   Find<System.Windows.Controls.StackPanel>("TimelineLabels").Children.Add(new System.Windows.Controls.Border{Height=32,
    Child=CompactTrackLabel("camera",AgentUi("Camera Sync","摄像头同步"))});
   var lane=new System.Windows.Controls.Border{Height=32,Width=TimelineWidth,Background=System.Windows.Media.Brushes.Transparent,
    ToolTip=AgentUi("Double-click to add a camera sync point.","双击添加摄像头同步点。")};
   System.Windows.Controls.Canvas.SetTop(lane,row);timeline.Children.Add(lane);
   lane.MouseLeftButtonDown+=(s,e)=>{
    e.Handled=true;
    double time=e.GetPosition(lane).X/pixels;
    if(e.ClickCount==2){
     try{if(AddCameraSyncAnchor(time))AuditionCameraSync(time);}catch(Exception ex){Status(ex.Message);}
    }
   };
   double offset=0;
   foreach(var cut in Doc.Cuts){
    var camera=CameraSyncSource(Doc,cut);
    if(camera!=null&&camera.RecordingSyncAnchors!=null){
     foreach(var anchor in camera.RecordingSyncAnchors.Where(a=>a.Time>=cut.Start&&a.Time<cut.End)){
      double time=offset+(anchor.Time-cut.Start)/cut.Speed;
      var marker=new System.Windows.Controls.Border{Width=10,Height=14,CornerRadius=new System.Windows.CornerRadius(2),Background=UI.Brush("#8AADE0"),
       ToolTip=AgentUi("Camera offset ","摄像头偏移 ")+anchor.Offset.ToString("+0.000;-0.000;0.000")+" s"};
      System.Windows.Controls.Canvas.SetLeft(marker,Math.Max(0,time*pixels-5));System.Windows.Controls.Canvas.SetTop(marker,row+8);
      BindCameraSyncDrag(marker,time,pixels);
      marker.MouseRightButtonUp+=(s,e)=>{
       if(mcpExporting)return;
       var menu=CameraSyncMenu(marker,camera,time);
       menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
       menu.IsOpen=true;e.Handled=true;
      };
      timeline.Children.Add(marker);
     }
    }
    offset+=cut.Length;
   }
   timeline.Height+=32;
  }

  void DrawVideoTracks(double pixels) {
   if (Doc.VideoClips.Count == 0) return;
   var labels = Find<System.Windows.Controls.StackPanel>("TimelineLabels");
   foreach (var clip in Doc.VideoClips) {
    if(!clip.IsCamera&&!visualClipRows.ContainsKey("v:"+clip.Id))continue;
    Action label=()=>labels.Children.Add(new System.Windows.Controls.Border { Height = 38, Child = CompactTrackLabel("camera",clip.IsCamera?"摄像头":"叠加视频") });
    double row=clip.IsCamera?timeline.Height:VisualTimelineRow("v:"+clip.Id);
    if(clip.IsCamera){label();timeline.Height+=38;}
    var bar = new System.Windows.Controls.Border { Width = Math.Max(3,clip.Duration*pixels-3),
     Height = 28, Background = UI.Brush(dark ? "#404E67" : "#CBD8F3"), CornerRadius = new System.Windows.CornerRadius(6),
     Child = new System.Windows.Controls.TextBlock { Text = clip.Name, FontSize = 11,
      TextTrimming = System.Windows.TextTrimming.CharacterEllipsis, Margin = new System.Windows.Thickness(6,4,4,2) },
     ToolTip = clip.Name, Tag=clip.Id };
    if(clip.IsCamera)bar.MouseLeftButtonDown+=(s,e)=>{
     selectedCameraId=clip.Id;
     selectedCameraMoveId=null;
     selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
     tab="摄像头";BuildRail();BuildInspector();
     Seek(clip.Start+e.GetPosition(bar).X/pixels);
     e.Handled=true;
    };
    bool selected=SelectedVideoLayer==clip;
    if(selected){
     bar.BorderThickness=new System.Windows.Thickness(2);
     bar.BorderBrush=UI.Brush(dark?"#ADCAFF":"#395C9B");
    }
    System.Windows.Controls.Canvas.SetLeft(bar,clip.Start*pixels);
    System.Windows.Controls.Canvas.SetTop(bar,row+3);
    timeline.Children.Add(bar);
    if(!clip.IsCamera){BindPrimaryClipboardExtra(bar,clip.Id);AddVideoLayerGesture(clip,bar,pixels,row+3,selected);}
   }
  }
 }
}
