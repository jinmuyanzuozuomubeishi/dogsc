// Adapted from DogSC CursorRenderGeometry, OverlayTimeline and SharedFrameOverlayRenderer.
// MIT License, Copyright (c) 2026 神烦老狗.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using DogSC.Windows;

namespace DogSC.Replica {
 public class CursorSettings {
  public string Asset="automatic",ClickEffect="ripple",ClickColor="#4A90E2";
  public double Size=1.25,IdleDelay=1.2,ClickOpacity=.8,ClickScale=1,Smoothing=.65,TimeOffset=0,TiltStrength=2;
  public bool HideWhenIdle=false,Tilt=false,PressesOnClick;
 }
 public class OverlayClip {
  public string Id=Guid.NewGuid().ToString("N"),Kind="blur",Name="柔化",ImageData="";
  public string TimelineLane;
  public int ImageWidth=1,ImageHeight=1;
  public bool MainTrackFramed;
  public TransferredSceneStyle MainTrackStyle;
  public string AnimatedGif;
  public double SourceStart,PlaybackRate=1;
  internal OverlayClip Copy(){return (OverlayClip)MemberwiseClone();}
  public double Start,End=3,X=.35,Y=.39,Width=.30,Height=.22;
  public double Intensity=.55,Dimming=.22,Corner=.08,Rotation,Opacity=1,Border,Shadow=.28,ShadowRadius=24,ShadowX=0,ShadowY=10,BackdropBlur=0;public bool HideScreen,HideCamera,BackdropBlurIncludesCamera;
  public string BorderColor="#FFFFFF",Animation="none",ExitAnimation="auto",Curve="smooth",Transition="none";
  public double Enter=.3,Exit=.3;
  public bool Contains(double time){return time>=Start&&time<End;}
  static string GifPayload(string path,Image source){
   if(!String.Equals(Path.GetExtension(path),".gif",StringComparison.OrdinalIgnoreCase)||!source.FrameDimensionsList.Contains(FrameDimension.Time.Guid)||source.GetFrameCount(FrameDimension.Time)<2)return null;
   if(new FileInfo(path).Length>32*1024*1024||source.GetFrameCount(FrameDimension.Time)>1024||source.Width>4096||source.Height>4096)
    throw new ArgumentException("Animated GIF sticker exceeds the supported size or frame count.");
   return Convert.ToBase64String(File.ReadAllBytes(path));
  }
  public static OverlayClip Image(string path,double start,double end){using(var source=System.Drawing.Image.FromFile(path))using(var bitmap=new Bitmap(source.Width,source.Height,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(bitmap))using(var bytes=new MemoryStream()){g.Clear(Color.Transparent);g.DrawImageUnscaled(source,0,0);bitmap.Save(bytes,ImageFormat.Png);return new OverlayClip {Kind="sticker",Name=Path.GetFileNameWithoutExtension(path),ImageData=Convert.ToBase64String(bytes.ToArray()),AnimatedGif=GifPayload(path,source),ImageWidth=source.Width,ImageHeight=source.Height,Start=start,End=end,X=.5,Y=.5,Width=.38,Corner=18,Animation="pop",Curve="swift",Enter=.7,Exit=.22,BackdropBlur=20};}}
 }
 public class CursorPose {public double X,Y,Angle,Opacity=1,PressScale=1;public string Asset="arrow";public bool Visible;}
 static class NativeCursor {
  [StructLayout(LayoutKind.Sequential)]struct Info{public int Size,Flags;public IntPtr Handle;public Native.Point Position;}
  [DllImport("user32.dll")]static extern bool GetCursorInfo(ref Info info);
  public static PointerSample Sample(Rectangle area,double time,bool click){var info=new Info {Size=Marshal.SizeOf(typeof(Info))};if(!GetCursorInfo(ref info))return new PointerSample {Time=time,Visible=false};bool inside=area.Contains(info.Position.X,info.Position.Y);string kind="arrow";var handle=info.Handle;
   if(handle==System.Windows.Forms.Cursors.IBeam.Handle)kind="ibeam";else if(handle==System.Windows.Forms.Cursors.Hand.Handle)kind="hand";else if(handle==System.Windows.Forms.Cursors.Cross.Handle)kind="crosshair";else if(handle==System.Windows.Forms.Cursors.No.Handle)kind="notAllowed";
   return new PointerSample {Time=time,X=EditDocument.Clamp((double)(info.Position.X-area.X)/area.Width,0,1),Y=EditDocument.Clamp((double)(info.Position.Y-area.Y)/area.Height,0,1),Visible=inside&&(info.Flags&1)!=0,Click=inside&&click,CursorKind=kind};
  }
 }
 public partial class MotionEvaluator:IDisposable {
  readonly Dictionary<string,Bitmap> images=new Dictionary<string,Bitmap>();
  readonly Dictionary<string,AnimatedSticker> animatedStickers=new Dictionary<string,AnimatedSticker>();
  sealed class AnimatedSticker:IDisposable {
   readonly MemoryStream stream;
   readonly Image image;
   readonly double[] end;
   Bitmap frame;
   int index=-1;
   internal AnimatedSticker(string payload){
    if(payload.Length>45*1024*1024)throw new ArgumentException("Animated GIF data exceeds the supported size.");
    stream=new MemoryStream(Convert.FromBase64String(payload),false);
    try{
     image=Image.FromStream(stream);
     int count=image.GetFrameCount(FrameDimension.Time);
     if(count<2||count>1024||image.Width>4096||image.Height>4096)throw new ArgumentException("Unsupported animated GIF frame data.");
     end=new double[count];
     byte[] delays;
     try{delays=image.GetPropertyItem(0x5100).Value;}catch(ArgumentException){delays=null;}
     double at=0;
     for(int i=0;i<count;i++){
      int hundredths=delays!=null&&delays.Length>=4*(i+1)?BitConverter.ToInt32(delays,4*i):10;
      end[i]=at+=EditDocument.Clamp(hundredths<=0?.1:hundredths/100d,.02,60);
     }
    }catch{if(image!=null)image.Dispose();stream.Dispose();throw;}
   }
   internal Bitmap At(double time){
    time=Math.Max(0,time)%end[end.Length-1];
    int attempted=Array.BinarySearch(end,time);
    int desired=attempted<0?~attempted:Math.Min(end.Length-1,attempted+1);
    if(desired==index)return frame;
    image.SelectActiveFrame(FrameDimension.Time,desired);
    var shown=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);
    using(var canvas=Graphics.FromImage(shown)){canvas.Clear(Color.Transparent);canvas.DrawImageUnscaled(image,0,0);}
    if(frame!=null)frame.Dispose();
    frame=shown;index=desired;return frame;
   }
   public void Dispose(){if(frame!=null)frame.Dispose();image.Dispose();stream.Dispose();}
  }
  public Bitmap StillImage(string path){
   string key="file:"+path;Bitmap image;
   if(images.TryGetValue(key,out image))return image;
   using(var original=Image.FromFile(path))image=new Bitmap(original);
   images.Add(key,image);return image;
  }
  public Bitmap StickerImage(OverlayClip clip,double sourceTime=0){
   if(!String.IsNullOrEmpty(clip.AnimatedGif)){
    try{
     AnimatedSticker animation;
     if(!animatedStickers.TryGetValue(clip.Id,out animation)){animation=new AnimatedSticker(clip.AnimatedGif);animatedStickers.Add(clip.Id,animation);}
     return animation.At(sourceTime);
    }catch(ArgumentException){}catch(System.Runtime.InteropServices.ExternalException){}
   }
   Bitmap bitmap;if(images.TryGetValue(clip.Id,out bitmap))return bitmap;try{using(var bytes=new MemoryStream(Convert.FromBase64String(clip.ImageData)))using(var image=Image.FromStream(bytes)){bitmap=new Bitmap(image.Width,image.Height,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(bitmap))g.DrawImageUnscaled(image,0,0);images[clip.Id]=bitmap;return bitmap;}}catch{return null;}}
  // Adapted from RecorderCore/PointerTrack.swift, MIT.

  struct CursorPoint {
   public double Time,X,Y;
   public CursorPoint(double t,double x,double y){Time=t;X=x;Y=y;}
  }
  readonly Dictionary<int,List<CursorPoint>> springCursorPaths=new Dictionary<int,List<CursorPoint>>();
  int[] cursorRunStarts;
  static bool ContinuousPointer(PointerSample a,PointerSample b){
   if(!a.Visible||!b.Visible||a.Segment!=b.Segment)return false;
   double dt=b.Time-a.Time,x=b.X-a.X,y=b.Y-a.Y;
   return dt>0&&(dt<=.12||(dt<=.50&&x*x+y*y<=.03*.03));
  }
  static double CursorTangentAxis(double prev,double curr,double next,double dt0,double dt1){
   double v0=(curr-prev)/dt0,v1=(next-curr)/dt1;
   if(!EditDocument.Finite(v0)||!EditDocument.Finite(v1)||v0*v1<=0)return 0;
   double w0=2*dt1+dt0,w1=dt1+2*dt0,den=w0/v0+w1/v1;
   return !EditDocument.Finite(den)||den==0?0:(w0+w1)/den;
  }
  static CursorPoint CursorTangent(List<PointerSample> events,int i){
   var current=events[i];
   int left=i-1,right=i+1;
   while(left>=0&&events[left].Segment==current.Segment&&events[left].Time>=current.Time)left--;
   while(right<events.Count&&events[right].Segment==current.Segment&&events[right].Time<=current.Time)right++;
   var a=left>=0&&events[left].Segment==current.Segment&&events[left].Visible?events[left]:null;
   var b=right<events.Count&&events[right].Segment==current.Segment&&events[right].Visible?events[right]:null;
   if(a!=null&&b!=null)return new CursorPoint(0,
    CursorTangentAxis(a.X,current.X,b.X,current.Time-a.Time,b.Time-current.Time),
    CursorTangentAxis(a.Y,current.Y,b.Y,current.Time-a.Time,b.Time-current.Time));
   if(a==null&&b!=null)return new CursorPoint(0,(b.X-current.X)/(b.Time-current.Time),(b.Y-current.Y)/(b.Time-current.Time));
   if(a!=null)return new CursorPoint(0,(current.X-a.X)/(current.Time-a.Time),(current.Y-a.Y)/(current.Time-a.Time));
   return new CursorPoint();
  }
  static CursorPoint MacInterpolatePointer(List<PointerSample> events,int index,double time,string mode){
   var a=events[index];
   if(index+1==events.Count||!ContinuousPointer(a,events[index+1]))return new CursorPoint(time,a.X,a.Y);
   var b=events[index+1];double dt=b.Time-a.Time,t=EditDocument.Clamp((time-a.Time)/dt,0,1);
   if(mode=="none")return new CursorPoint(time,a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);
   var v0=CursorTangent(events,index);var v1=CursorTangent(events,index+1);
   double t2=t*t,t3=t2*t, h00=2*t3-3*t2+1,h10=t3-2*t2+t,h01=-2*t3+3*t2,h11=t3-t2;
   double scale=mode=="medium"?.78:1;
   return new CursorPoint(time,
    EditDocument.Clamp(h00*a.X+h10*dt*v0.X*scale+h01*b.X+h11*dt*v1.X*scale,0,1),
    EditDocument.Clamp(h00*a.Y+h10*dt*v0.Y*scale+h01*b.Y+h11*dt*v1.Y*scale,0,1));
  }
  static void CursorSpringStep(ref CursorPoint p,ref double vx,ref double vy,double tx,double ty,double dt,double mass,double stiffness,double damping){
   // Keep the baseline 240 Hz step; substep only extreme inspector settings that would overflow it.
   int steps=Math.Max(1,(int)Math.Ceiling(Math.Max(damping*dt/mass/1.5,dt*Math.Sqrt(stiffness/mass)/1.5)));
   dt/=steps;
   for(int i=0;i<steps;i++){
    vx+=(stiffness*(tx-p.X)-damping*vx)/mass*dt;
    vy+=(stiffness*(ty-p.Y)-damping*vy)/mass*dt;
    p.X=EditDocument.Clamp(p.X+vx*dt,0,1);p.Y=EditDocument.Clamp(p.Y+vy*dt,0,1);
   }
  }
  static int CursorSampleIndex(List<CursorPoint> samples,double time,bool after){
   int lo=0,hi=samples.Count;
   while(lo<hi){int mid=lo+(hi-lo)/2;if(samples[mid].Time<time||(after&&samples[mid].Time==time))lo=mid+1;else hi=mid;}
   return lo;
  }
  static CursorPoint InterpolateCursorSamples(CursorPoint a,CursorPoint b,double time){
   double t=EditDocument.Clamp((time-a.Time)/(b.Time-a.Time),0,1);
   return new CursorPoint(time,a.X+(b.X-a.X)*t,a.Y+(b.Y-a.Y)*t);
  }
  static double CursorSmootherStep(double time){
   double t=EditDocument.Clamp(time,0,1);return t*t*t*(t*(t*6-15)+10);
  }
  static List<CursorPoint> AnchorCursorClicks(List<CursorPoint> baseSamples,List<PointerSample> anchors){
   if(anchors.Count==0||baseSamples.Count<2)return baseSamples;
   var path=new List<CursorPoint>(baseSamples.Count+anchors.Count);
   int sample=0;
   foreach(var click in anchors){
    while(sample<baseSamples.Count&&baseSamples[sample].Time<click.Time)path.Add(baseSamples[sample++]);
    if(sample<baseSamples.Count&&baseSamples[sample].Time==click.Time)continue;
    if(path.Count>0&&sample<baseSamples.Count&&path[path.Count-1].Time<click.Time)
     path.Add(InterpolateCursorSamples(path[path.Count-1],baseSamples[sample],click.Time));
   }
   while(sample<baseSamples.Count)path.Add(baseSamples[sample++]);
   for(int k=0;k<anchors.Count;k++){
    var click=anchors[k];
    int i=CursorSampleIndex(path,click.Time,false);
    if(i==path.Count||path[i].Time!=click.Time)continue;
    double a=Math.Max(path[0].Time,Math.Max(click.Time-.18,k==0?Double.NegativeInfinity:(anchors[k-1].Time+click.Time)*.5));
    double b=Math.Min(path[path.Count-1].Time,Math.Min(click.Time+.18,k+1==anchors.Count?Double.PositiveInfinity:(click.Time+anchors[k+1].Time)*.5));
    double dx=click.X-path[i].X,dy=click.Y-path[i].Y;
    int start=CursorSampleIndex(path,a,false),end=CursorSampleIndex(path,b,true);
    for(int j=start;j<end;j++){
     var value=path[j];double w=value.Time<=click.Time?(click.Time==a?1:CursorSmootherStep((value.Time-a)/(click.Time-a))):
      (b==click.Time?0:1-CursorSmootherStep((value.Time-click.Time)/(b-click.Time)));
     path[j]=new CursorPoint(value.Time,EditDocument.Clamp(value.X+dx*w,0,1),EditDocument.Clamp(value.Y+dy*w,0,1));
    }
    path[i]=new CursorPoint(click.Time,click.X,click.Y);
   }
   return path;
  }
  static List<CursorPoint> MakeCursorSpring(List<PointerSample> events,int start,int end,ImportedCursorMotion settings){
   const double step=1d/240,jitterSquared=.00035*.00035;
   double mass=Math.Max(.01,settings.Mass),stiffness=Math.Max(.01,settings.Stiffness),damping=Math.Max(.01,settings.Damping);
   double until=events[end].Time+Math.Max(.65,6*Math.Sqrt(mass/stiffness));stiffness*=4;damping*=2;
   var first=events[start];
   var path=new List<CursorPoint>();
   var position=new CursorPoint(first.Time,first.X,first.Y);path.Add(position);
   double vx=0,vy=0,targetX=first.X,targetY=first.Y;int lower=start;
   while(position.Time<until){
    double at=Math.Min(position.Time+step,until);
    while(lower<end&&events[lower+1].Time<=at)lower++;
    var a=events[lower];double x=a.X,y=a.Y;
    if(lower<end&&ContinuousPointer(a,events[lower+1])){
     var b=events[lower+1];double t=EditDocument.Clamp((at-a.Time)/(b.Time-a.Time),0,1);
     x+=(b.X-a.X)*t;y+=(b.Y-a.Y)*t;
    }
    double dx=x-targetX,dy=y-targetY;if(dx*dx+dy*dy>=jitterSquared){targetX=x;targetY=y;}
    CursorSpringStep(ref position,ref vx,ref vy,targetX,targetY,at-position.Time,mass,stiffness,damping);
    position.Time=at;path.Add(position);
   }
   vx=vy=0;
   for(int i=path.Count-2;i>=0;i--){
    var target=path[i];
    CursorSpringStep(ref position,ref vx,ref vy,target.X,target.Y,position.Time-target.Time,mass,stiffness,damping);
    position.Time=target.Time;path[i]=position;
   }
   var clicks=new List<PointerSample>();for(int i=start;i<=end;i++)if(events[i].Click)clicks.Add(events[i]);
   return AnchorCursorClicks(path,clicks);
  }
  CursorPoint SampleMacCursor(int index,double time,ImportedCursorMotion settings){
   if(settings.Mode!="smooth")return MacInterpolatePointer(pointers,index,time,settings.Mode);
   var point=pointers[index];
   if(cursorRunStarts==null){
    cursorRunStarts=new int[pointers.Count];
    for(int i=0;i<pointers.Count;i++)
     cursorRunStarts[i]=i==0||!pointers[i-1].Visible||pointers[i-1].Segment!=pointers[i].Segment?i:cursorRunStarts[i-1];
   }
   int start=cursorRunStarts[index];
   List<CursorPoint> path;
   if(!springCursorPaths.TryGetValue(start,out path)){
    int end=index;
    while(end+1<pointers.Count&&pointers[end+1].Visible&&pointers[end+1].Segment==point.Segment)end++;
    path=MakeCursorSpring(pointers,start,end,settings);
    springCursorPaths[start]=path;
   }
   int nextSample=CursorSampleIndex(path,time,true);
   if(nextSample==0)return path[0];if(nextSample==path.Count)return path[path.Count-1];
   return InterpolateCursorSamples(path[nextSample-1],path[nextSample],time);
  }

  bool CursorTime(double time,out double shifted,out double cutStart){
   shifted=time-doc.CursorStyleAt(time).TimeOffset;
   cutStart=0;
   if(time<0||time>=doc.Length)return false;
   foreach(var cut in doc.Cuts){
    double end=cutStart+cut.Length;
    if(time<end)return doc.EditableCursorAt(cut)&&shifted>=cutStart&&shifted<end;
    cutStart=end;
   }
   return false;
  }
  double[] cursorActivity;
  static int RawPointerLowerBound(List<PointerSample> samples,double time){
   int lo=0,hi=samples.Count;
   while(lo<hi){int mid=(lo+hi)/2;if(samples[mid].Time<time)lo=mid+1;else hi=mid;}
   return lo;
  }
  double[] BuildCursorActivity(){
   var activity=new List<double>();
   var ordered=new Dictionary<List<PointerSample>,List<PointerSample>>();
   PointerSample previous=null;RetainedRecordingSpan previousSpan=null;
   Action<PointerSample,double,bool> observe=(sample,time,physical)=>{
    if(!sample.Visible){previous=null;return;}
    bool moved=previous==null||Math.Abs(sample.X-previous.X)>1e-6||Math.Abs(sample.Y-previous.Y)>1e-6;
    if((moved||(physical&&sample.Click))&&(activity.Count==0||time>activity[activity.Count-1]))activity.Add(time);
    previous=sample;
   };
   foreach(var span in retainedSpans){
    if(previousSpan!=null&&(span.Start>previousSpan.End+MacSourceSeamEpsilon||
     !String.Equals(RetainedRecordingIdentity(doc,previousSpan.Cut),RetainedRecordingIdentity(doc,span.Cut),StringComparison.OrdinalIgnoreCase)))previous=null;
    previousSpan=span;
    var source=doc.PointerForCut(span.Cut);
    if(source==null||source.Count==0)continue;
    List<PointerSample> points;
    if(!ordered.TryGetValue(source,out points)){
     bool sorted=true;
     for(int i=0;i<source.Count;i++){
      if(source[i]==null||!EditDocument.Finite(source[i].Time)||(i>0&&source[i].Time<source[i-1].Time)){sorted=false;break;}
     }
     points=sorted?source:source.Where(v=>v!=null&&EditDocument.Finite(v.Time)).OrderBy(v=>v.Time).ToList();
     ordered[source]=points;
    }
    var clip=span.Cut;
    int first=RawPointerLowerBound(points,clip.Start),last=RawPointerLowerBound(points,clip.End);
    if(first>0&&(first==last||Math.Abs(points[first].Time-clip.Start)>=1e-6))
     observe(points[first-1],span.Start,false); // coordinates can move, but a seed is never a click
    for(int i=first;i<last;i++)observe(points[i],span.Start+(points[i].Time-clip.Start)/clip.Speed,true);
   }
   return activity.ToArray();
  }
  double LastCursorActivityAt(double time,double fallback){
   var events=cursorActivity??(cursorActivity=BuildCursorActivity());
   int lo=0,hi=events.Length;
   while(lo<hi){int mid=(lo+hi)/2;if(events[mid]<=time)lo=mid+1;else hi=mid;}
   return lo>0?events[lo-1]:fallback;
  }
  int CursorSampleAtOrBefore(double time){
   int lo=0,hi=pointers.Count;
   while(lo<hi){int mid=(lo+hi)/2;if(pointers[mid].Time<=time)lo=mid+1;else hi=mid;}
   return lo-1;
  }
  bool CursorBridgeEndpoint(double time,RetainedRecordingSpan span,out CursorPoint value){
   value=new CursorPoint();int index=CursorSampleAtOrBefore(time);
   if(index<0||!pointers[index].Visible||pointers[index].Time<span.Start)return false;
   var pose=new CursorPose();
   SetLocalCursorPosition(pose,index,time,time,doc.CursorStyleAt(time));
   value=new CursorPoint(time,pose.X,pose.Y);return true;
  }
  bool TryCursorCutBridge(double renderedTime,double shifted,double cutStart,out CursorPoint result){
   result=new CursorPoint();
   const double maxBridge=.28;
   if(shifted<cutStart||shifted>=cutStart+maxBridge||retainedSpans.Length<2)return false;
   int low=0,high=retainedSpans.Length;
   while(low<high){int mid=(low+high)/2;if(retainedSpans[mid].Start<=shifted)low=mid+1;else high=mid;}
   if(low<2)return false;
   var incoming=retainedSpans[low-1];var previous=retainedSpans[low-2];
   if(Math.Abs(incoming.Start-cutStart)>MacSourceSeamEpsilon||shifted>=incoming.End||
    Math.Abs(previous.End-incoming.Start)>MacSourceSeamEpsilon||
    !String.Equals(RetainedRecordingIdentity(doc,previous.Cut),RetainedRecordingIdentity(doc,incoming.Cut),StringComparison.OrdinalIgnoreCase))return false;
   if(retainedEntries.Count!=0&&doc.Style.AutoZoom){
    var active=At(renderedTime).TargetZoom;
    if(active!=null&&retainedEntries.ContainsKey(active)&&Math.Abs(active.Start-incoming.Start)<=MacSourceSeamEpsilon)return false;
   }
   double duration=Math.Min(maxBridge,incoming.End-incoming.Start);
   int lower=0,upper=clicks.Length;
   while(lower<upper){int mid=(lower+upper)/2;if(clicks[mid].Time<incoming.Start)lower=mid+1;else upper=mid;}
   if(lower<clicks.Length&&clicks[lower].Time<incoming.End)duration=Math.Min(duration,clicks[lower].Time-incoming.Start);
   if(duration<=MacSourceSeamEpsilon||shifted>=incoming.Start+duration)return false;
   double previousTime=Math.Max(previous.Start,previous.End-MacSourceSeamEpsilon);
   double incomingTime=incoming.Start+duration;
   if(incomingTime>=incoming.End)incomingTime=BitConverter.Int64BitsToDouble(BitConverter.DoubleToInt64Bits(incoming.End)-1);
   CursorPoint from,to;
   if(!CursorBridgeEndpoint(previousTime,previous,out from)||!CursorBridgeEndpoint(incomingTime,incoming,out to))return false;
   double u=(shifted-incoming.Start)/duration;
   double step=u*u*u*(u*(u*6-15)+10);
   result=new CursorPoint(shifted,from.X+(to.X-from.X)*step,from.Y+(to.Y-from.Y)*step);
   return true;
  }

  void SetLocalCursorPosition(CursorPose pose,int index,double t,double time,CursorSettings c){
   var point=pointers[index];pose.X=point.X;pose.Y=point.Y;
   var macMotion=doc.CursorMotionAt(time);
   if(macMotion!=null){
    var position=SampleMacCursor(index,t,macMotion);pose.X=position.X;pose.Y=position.Y;
   }else{
   // Interpolate only within an uninterrupted pointer segment.
   if(index+1<pointers.Count&&pointers[index+1].Segment==point.Segment&&pointers[index+1].Visible&&pointers[index+1].Time-point.Time>0&&pointers[index+1].Time-point.Time<.1){var next=pointers[index+1];double f=EditDocument.Clamp((t-point.Time)/(next.Time-point.Time),0,1);pose.X+=(next.X-point.X)*f;pose.Y+=(next.Y-point.Y)*f;}
   if(c.Smoothing>.001){double sx=pose.X,sy=pose.Y,weight=1,window=.025+c.Smoothing*.14;for(int i=index;i>=0;i--){var p=pointers[i];double age=t-p.Time;if(age>window*4||!p.Visible||p.Segment!=point.Segment)break;double w=Math.Exp(-age/window);sx+=p.X*w;sy+=p.Y*w;weight+=w;}pose.X=sx/weight;pose.Y=sy/weight;}
   }
  }
  public CursorPose CursorAt(double time){
   var pose=new CursorPose();if(pointers.Count==0)return pose;var c=doc.CursorStyleAt(time);
   double t,cutStart;if(!CursorTime(time,out t,out cutStart))return pose;
   int index=CursorSampleAtOrBefore(t);if(index<0)return pose;var point=pointers[index];
   if(!point.Visible||point.Time<cutStart)return pose;
   pose.Visible=c.Asset!="hidden";pose.Asset=c.Asset=="automatic"?(point.CursorKind??"arrow"):c.Asset;
   SetLocalCursorPosition(pose,index,t,time,c);
   if(c.HideWhenIdle){double idle=t-LastCursorActivityAt(t,point.Time);pose.Opacity=1-EditDocument.Clamp((idle-c.IdleDelay)/.15,0,1);if(pose.Opacity<.001)pose.Visible=false;}
   if(c.Tilt&&index>0){var previous=pointers[index-1];double dt=point.Time-previous.Time;if(previous.Segment==point.Segment&&dt>.001&&dt<.2)pose.Angle=EditDocument.Clamp((point.X-previous.X)/dt*18*c.TiltStrength,-28,28);}
   if(pose.Visible&&c.PressesOnClick){
    var press=RecentClicks(time,.26).LastOrDefault(click=>click.Visible&&click.Segment==point.Segment);
    if(press!=null)pose.PressScale=PressScale(t-press.Time);
   }
   CursorPoint bridge;
   if(pose.Visible&&TryCursorCutBridge(time,t,cutStart,out bridge)){pose.X=bridge.X;pose.Y=bridge.Y;}
   return pose;
  }
  static double PressScale(double elapsed){
   if(elapsed<.08){
    double remaining=1-elapsed/.08;
    return .82+.18*remaining*remaining;
   }
   double q=(elapsed-.08)/.18-1;
   return .82+.18*(1+2.2*q*q*q+1.2*q*q);
  }
  public IEnumerable<PointerSample> RecentClicks(double time,double duration){
   double t,cutStart;
   if(!CursorTime(time,out t,out cutStart))yield break;
   int lo=0,hi=clicks.Length;
   while(lo<hi){
    int mid=(lo+hi)/2;
    if(clicks[mid].Time<=t-duration||clicks[mid].Time<cutStart)lo=mid+1;else hi=mid;
   }
   for(int i=lo;i<clicks.Length&&clicks[i].Time<=t;i++)yield return clicks[i];
  }
  public void Dispose(){foreach(var image in images.Values)image.Dispose();images.Clear();foreach(var gif in animatedStickers.Values)gif.Dispose();animatedStickers.Clear();}
 }
 static class EffectModels {
  public static void Validate(EditDocument doc){if(doc.Cursor==null)doc.Cursor=new CursorSettings();if(doc.Overlays==null)doc.Overlays=new List<OverlayClip>();
   foreach(var c in doc.Cuts.Where(cut=>cut.MacSegmentCursorStyle!=null).Select(cut=>cut.MacSegmentCursorStyle).Concat(new[]{doc.Cursor})){
   double[] values={c.Size,c.IdleDelay,c.ClickOpacity,c.ClickScale,c.Smoothing,c.TimeOffset,c.TiltStrength};if(values.Any(v=>!EditDocument.Finite(v)))throw new Exception("光标设置无效");
   c.Size=EditDocument.Clamp(c.Size,.25,6);c.IdleDelay=EditDocument.Clamp(c.IdleDelay,.2,8);c.ClickOpacity=EditDocument.Clamp(c.ClickOpacity,.05,1);c.ClickScale=EditDocument.Clamp(c.ClickScale,.4,3);c.Smoothing=EditDocument.Clamp(c.Smoothing,0,1);c.TimeOffset=EditDocument.Clamp(c.TimeOffset,-2,2);c.TiltStrength=EditDocument.Clamp(c.TiltStrength,2,4);
   }
   var ids=new HashSet<string>();foreach(var o in doc.Overlays){if(o==null||string.IsNullOrEmpty(o.Id)||!ids.Add(o.Id))throw new Exception("效果片段标识无效");double[] numbers={o.Start,o.End,o.X,o.Y,o.Width,o.Height,o.Intensity,o.Dimming,o.Corner,o.Rotation,o.Opacity,o.Border,o.Shadow,o.ShadowRadius,o.ShadowX,o.ShadowY,o.Enter,o.Exit,o.BackdropBlur,o.SourceStart,o.PlaybackRate};if(numbers.Any(v=>!EditDocument.Finite(v))||o.Start<0||o.End<=o.Start||o.End>doc.Length+.01)throw new Exception("效果片段范围或参数无效");
    if(o.Kind!="sticker"&&o.Kind!="blur"&&o.Kind!="spotlight")throw new Exception("未知效果类型");o.Width=EditDocument.Clamp(o.Width,o.Kind=="sticker"?.02:.01,o.Kind=="sticker"?1.5:1);o.Height=EditDocument.Clamp(o.Height,.01,1);o.X=EditDocument.Clamp(o.X,0,o.Kind=="sticker"?1:1-o.Width);o.Y=EditDocument.Clamp(o.Y,0,o.Kind=="sticker"?1:1-o.Height);o.Opacity=EditDocument.Clamp(o.Opacity,0,1);o.Intensity=EditDocument.Clamp(o.Intensity,0,1);o.Dimming=EditDocument.Clamp(o.Dimming,0,.75);o.Corner=EditDocument.Clamp(o.Corner,0,o.Kind=="sticker"?160:.5);o.Border=EditDocument.Clamp(o.Border,0,40);o.Shadow=EditDocument.Clamp(o.Shadow,0,1);o.ShadowRadius=EditDocument.Clamp(o.ShadowRadius,0,80);o.BackdropBlur=EditDocument.Clamp(o.BackdropBlur,0,60);o.Enter=EditDocument.Clamp(o.Enter,0,2);o.Exit=EditDocument.Clamp(o.Exit,0,2);if(o.Kind=="sticker"&&(o.ImageWidth<1||o.ImageHeight<1||string.IsNullOrEmpty(o.ImageData)||o.SourceStart<0||o.PlaybackRate<.5||o.PlaybackRate>Cut.MaxSpeed))throw new Exception("贴图缺少图片");
   }
  }
 }
 public sealed class ImportedFocusEffect {
  public string Shape="radial",Target="animation";
  public double X=.5,Y=.5,Size=.45,Softness=.5,Blur=.35,Dimming=.18,Angle;
  internal bool Valid {
   get{return (Shape=="radial"||Shape=="linear")&&(Target=="animation"||Target=="fixed"||Target=="pointer")&&
    new[]{X,Y,Softness,Blur,Dimming}.All(v=>EditDocument.Finite(v)&&v>=0&&v<=1)&&
    EditDocument.Finite(Size)&&Size>=.1&&Size<=1&&EditDocument.Finite(Angle)&&Angle>=0&&Angle<=360;}
  }
 }
 static class EffectRenderer {
  static double FocusAmount(double time,double start,double end,double enter,double exit,double leadOffset,double returnOffset,
     string easing,ZoomCurve curve,bool holds,ImportedSpring spring=null){
   double duration=Math.Min(enter,end-start);
   if(time<start)return 0;
   if(duration>0&&time<start+duration)
    return MotionEvaluator.EasedProgress(easing,curve,leadOffset+(1-leadOffset)*(time-start)/duration,spring);
   if(time<end)return 1;
   if(exit>0&&time<end+exit)
    return 1-MotionEvaluator.EasedProgress(easing,curve,returnOffset+(1-returnOffset)*(time-end)/exit,spring);
   return exit<=0&&holds?1:0;
  }
  internal static unsafe void DrawImportedFocus(Graphics g,Bitmap canvas,EditDocument doc,MotionEvaluator motion,double time,
    SceneLayout layout,ScreenProjection projection,int width,int height){
   if(canvas==null)return;
   var clip=doc.ScreenMotions.Where(c=>c.Start<=time&&(c.PostRoll||time<c.End)).OrderByDescending(c=>c.Start).FirstOrDefault();
   ImportedFocusEffect effect=null;
   double x=0,y=0,amount=0;
   if(clip!=null&&clip.FocusEffect!=null&&(time<clip.End+clip.Return||clip.PostRoll&&clip.Return<=.0001)){
    effect=clip.FocusEffect;
    var sourceCrop=doc.CropAt(time);
    x=sourceCrop.X+clip.Target.X*sourceCrop.Width;
    y=sourceCrop.Y+clip.Target.Y*sourceCrop.Height;
    amount=clip.PostRoll?FocusAmount(time,clip.Start,clip.End,clip.Transition,clip.Return,clip.LeadOffset,clip.ReturnOffset,clip.Easing,clip.Curve,true,doc.SpringAt(time)):
     Math.Min(FocusAmount(time,clip.Start,clip.End,clip.Transition,0,0,0,clip.Easing,clip.Curve,false),
      clip.Return<=.0001?1:MotionEvaluator.EasedProgress(clip.Easing,clip.Curve,EditDocument.Clamp((clip.End-time)/clip.Return,0,1)));
   }else{
    var zoom=doc.Zooms.Where(z=>z.Start<=time&&z.Target=="recording"&&time<z.End+(z.ReturnAfterEnd?(z.ExitDuration??z.Transition):0))
     .OrderByDescending(z=>z.Start).FirstOrDefault();
    if(zoom==null||zoom.FocusEffect==null)return;
    effect=zoom.FocusEffect;x=zoom.X;y=zoom.Y;
    amount=FocusAmount(time,zoom.Start,zoom.End,zoom.EnterDuration??zoom.Transition,zoom.ExitDuration??zoom.Transition,0,0,zoom.Easing,zoom.Curve,false,doc.SpringAt(time));
   }
   if(!effect.Valid||amount<=.001||effect.Blur<=0&&effect.Dimming<=0)return;
   if(effect.Target=="fixed"){x=effect.X;y=effect.Y;}
   else if(effect.Target=="pointer"){
    var pointer=motion.CursorAt(time);
    if(pointer.Visible){x=pointer.X;y=pointer.Y;}
   }
   if(!layout.ContainsSource(x,y))return;
   var focus=layout.SourceToContent(x,y);
   bool linear=effect.Shape=="linear",flat=projection.Identity(layout.Frame);
   double edge=Math.Min(layout.Video.Width,layout.Video.Height),radius=edge*effect.Size/2;
   double feather=linear?Math.Max(edge*effect.Softness*.4,1):Math.Max(radius*effect.Softness*1.5,.5);
   double angle=effect.Angle*Math.PI/180,nx=-Math.Sin(angle),ny=Math.Cos(angle);
   double sigma=effect.Blur*28*Math.Min(width,height)/1080;
   var rect=new Rectangle(0,0,width,height);
   g.Flush();
   using(var result=canvas.Clone(rect,PixelFormat.Format32bppArgb))
   using(var blurred=result.Clone(rect,PixelFormat.Format32bppArgb)){
    if(sigma>.01)Gaussian(blurred,sigma);
    var original=result.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
    try{
     var smooth=blurred.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
     try{
      for(int row=0;row<height;row++){
       var output=(byte*)original.Scan0+row*original.Stride;var soft=(byte*)smooth.Scan0+row*smooth.Stride;
       for(int col=0;col<width;col++){
        var p=flat?new PointF(col+.5f,row+.5f):projection.Unproject(col+.5,row+.5);
        double dx=p.X-focus.X,dy=p.Y-focus.Y;
        double distance=linear?Math.Abs(dx*nx+dy*ny):Math.Sqrt(dx*dx+dy*dy);
        double weight=EditDocument.Finite(distance)?EditDocument.Clamp((distance-radius)/feather,0,1):1;
        if(!flat&&!layout.Frame.Contains(p))weight=1;
        weight*=EditDocument.Clamp(amount,0,1);
        int i=col*4;
        for(int c=0;c<3;c++)output[i+c]=(byte)(output[i+c]*(1-weight)+soft[i+c]*(1-effect.Dimming)*weight+.5);
       }
      }
     }finally{blurred.UnlockBits(smooth);}
    }finally{result.UnlockBits(original);}
    g.DrawImageUnscaled(result,0,0);
   }
  }
  public static double Progress(OverlayClip o,double time,bool entry,string curve){double duration=entry?o.Enter:o.Exit;double sum=o.Enter+o.Exit;if(sum>o.End-o.Start)duration*=((o.End-o.Start)/sum);double f=duration<=.0001?1:EditDocument.Clamp((entry?time-o.Start:o.End-time)/duration,0,1);switch(curve){case "none":return 1;case "linear":return f;case "swift":return 1-Math.Pow(1-f,4);case "gentle":return 1-Math.Pow(1-f,3);case "spring":return MotionEvaluator.Ease(f,"spring");default:return f*f*f*(f*(f*6-15)+10);}}
  public static double StickerVisibility(OverlayClip o,double time){return Math.Min(o.Animation=="none"?1:Progress(o,time,true,o.Curve),(o.ExitAnimation=="none"||(o.ExitAnimation=="auto"&&o.Animation=="none"))?1:Progress(o,time,false,o.Curve));}
  static double Suppression(EditDocument doc,double time,bool camera){
   Func<OverlayClip,bool> hidden=o=>o.Kind=="sticker"&&(camera?o.HideCamera:o.HideScreen);
   double opacity=0;
   foreach(var sticker in doc.Overlays.Where(o=>o.Contains(time)&&hidden(o))){
    double current=StickerVisibility(sticker,time);
    if(current<1&&doc.Overlays.Any(other=>other!=sticker&&hidden(other)&&
      (time<=sticker.Start+sticker.Enter&&Math.Abs(other.End-sticker.Start)<=1e-7||
       time>=sticker.End-sticker.Exit&&Math.Abs(other.Start-sticker.End)<=1e-7)))return 1;
    opacity=Math.Max(opacity,current);
   }
   return opacity;
  }
  public static double Suppression(EditDocument doc,double time){return Suppression(doc,time,false);}
  public static double CameraSuppression(EditDocument doc,double time){return Suppression(doc,time,true);}
  public static double CameraBackdropBlur(EditDocument doc,double time){
   return doc.Overlays.Where(o=>o.Kind=="sticker"&&o.Contains(time)&&o.BackdropBlurIncludesCamera)
    .Select(o=>o.BackdropBlur*StickerVisibility(o,time)).DefaultIfEmpty(0).Max();
  }
  public static void Backdrop(Graphics g,Bitmap canvas,EditDocument doc,double time,int width,int height){if(canvas==null)return;double suppression=Suppression(doc,time),amount=doc.Overlays.Where(o=>o.Kind=="sticker"&&o.Contains(time)&&!o.HideScreen).Select(o=>o.BackdropBlur*StickerVisibility(o,time)).DefaultIfEmpty(0).Max()*(1-suppression);if(amount<.01)return;g.Flush();using(var softened=canvas.Clone(new Rectangle(0,0,width,height),PixelFormat.Format32bppArgb)){Gaussian(softened,amount*Math.Min(width,height)/720);g.DrawImageUnscaled(softened,0,0);}}
  public static double Envelope(OverlayClip o,double time){return Math.Min(Progress(o,time,true,o.Transition),Progress(o,time,false,o.Transition));}
  public static RectangleF SourceRect(OverlayClip o,SceneLayout layout){
   var point=layout.SourceToContent(o.X,o.Y);
   return new RectangleF(point.X,point.Y,(float)(o.Width*layout.SourceScaleX),(float)(o.Height*layout.SourceScaleY));
  }
  public static Bitmap ApplyBlur(Bitmap source,EditDocument doc,double time){var active=doc.Overlays.Where(o=>o.Kind=="blur"&&o.Contains(time)&&Envelope(o,time)>.001).ToList();if(active.Count==0)return null;var result=source.Clone(new Rectangle(0,0,source.Width,source.Height),PixelFormat.Format32bppArgb);
   foreach(var o in active){var rect=new RectangleF((float)(o.X*source.Width),(float)(o.Y*source.Height),(float)(o.Width*source.Width),(float)(o.Height*source.Height));double radius=(4+o.Intensity*44)*Envelope(o,time)*source.Width/doc.Width;var sample=Rectangle.Intersect(Rectangle.FromLTRB((int)Math.Floor(rect.Left-radius*3),(int)Math.Floor(rect.Top-radius*3),(int)Math.Ceiling(rect.Right+radius*3),(int)Math.Ceiling(rect.Bottom+radius*3)),new Rectangle(0,0,source.Width,source.Height));if(sample.Width<1||sample.Height<1)continue;
    using(var tile=result.Clone(sample,PixelFormat.Format32bppArgb)){Gaussian(tile,radius);using(var g=Graphics.FromImage(result))using(var mask=StudioRenderer.Round(rect,(float)(Math.Min(rect.Width,rect.Height)*o.Corner))){g.SetClip(mask);g.DrawImageUnscaled(tile,sample.X,sample.Y);}}
   }return result;
  }
  // Three sliding box passes approximate the original local Gaussian, with bounded work per pixel.
  public static void Gaussian(Bitmap image,double sigma){if(sigma<.2)return;int w=image.Width,h=image.Height;var data=image.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);try{var a=new byte[w*h*4];for(int y=0;y<h;y++)Marshal.Copy(IntPtr.Add(data.Scan0,y*data.Stride),a,y*w*4,w*4);var b=new byte[a.Length];int radius=Math.Max(1,(int)Math.Round((Math.Sqrt(4*sigma*sigma+1)-1)/2));radius=Math.Min(radius,Math.Max(w,h));for(int pass=0;pass<3;pass++){Box(a,b,w,h,radius,true);Box(b,a,w,h,radius,false);}for(int y=0;y<h;y++)Marshal.Copy(a,y*w*4,IntPtr.Add(data.Scan0,y*data.Stride),w*4);}finally{image.UnlockBits(data);}}
  static void Box(byte[] source,byte[] output,int w,int h,int r,bool horizontal){int length=horizontal?w:h,lines=horizontal?h:w;int diameter=r*2+1;for(int line=0;line<lines;line++){var sum=new int[4];Func<int,int> offset=p=>horizontal?(line*w+p)*4:(p*w+line)*4;for(int p=-r;p<=r;p++){int at=offset(Math.Max(0,Math.Min(length-1,p)));for(int c=0;c<4;c++)sum[c]+=source[at+c];}for(int p=0;p<length;p++){int at=offset(p);for(int c=0;c<4;c++)output[at+c]=(byte)(sum[c]/diameter);int remove=offset(Math.Max(0,p-r)),add=offset(Math.Min(length-1,p+r+1));for(int c=0;c<4;c++)sum[c]+=source[add+c]-source[remove+c];}}}
  static void ClickCircle(Graphics g,PointF point,double diameter,double line,double opacity,bool filled,double glow,Color color){if(diameter<.01||opacity<.001)return;float r=(float)(diameter/2);int alpha=(int)(255*EditDocument.Clamp(opacity,0,1));if(glow>.1||filled){float spread=(float)(r+glow);using(var path=new GraphicsPath()){path.AddEllipse(point.X-spread,point.Y-spread,spread*2,spread*2);using(var gradient=new PathGradientBrush(path)){gradient.CenterColor=Color.FromArgb(filled?alpha:alpha/4,color);gradient.SurroundColors=new[]{Color.FromArgb(0,color)};g.FillPath(gradient,path);}}}if(!filled)using(var pen=new Pen(Color.FromArgb(alpha,color),(float)Math.Max(1,line)))g.DrawEllipse(pen,point.X-r,point.Y-r,r*2,r*2);}
  static void ClickGeometry(Graphics g,PointF point,double p,string style,double h,double opacity,Color color){double diameter=0,line=0,alpha=0,glow=0,secondary=0,secondaryAlpha=0,secondaryLine=0;bool filled=false,secondaryFilled=true;
   switch(style){case "ripple":diameter=h*(.45+1.45*(1-Math.Pow(1-p,3)));line=Math.Max(h*(.075-.04*p),1.2);alpha=opacity*.95*(1-Math.Pow(p,1.3));glow=h*.1*(1-p);if(p<.35){secondary=h*.28*(1-p/.35);secondaryAlpha=opacity*.85*(1-p/.35);}break;
    case "glow":if(p<.18){double bloom=p/.18;diameter=h*(.75+.5*(1-Math.Pow(1-bloom,2)));alpha=opacity*.78*bloom;}else{double fade=(p-.18)/.82;diameter=h*(1.25+.55*fade);alpha=opacity*.78*(1-Math.Pow(fade,1.4));}glow=h*.3;filled=true;secondary=diameter*.5;secondaryAlpha=alpha*.75;break;
    case "pulse":diameter=h*(.5+1.25*(1-Math.Pow(1-p,2.5)));line=Math.Max(h*.065,1.2);alpha=opacity*.9*(1-p);glow=h*.1*(1-p);if(p<=.55){double inner=p/.55;secondary=h*(.25+.45*Math.Sin(inner*Math.PI));secondaryAlpha=opacity*.55*(1-inner);}break;
    case "burst":diameter=Math.Max(h*(.35-.18*p),1);alpha=opacity*.95*(1-p*p);glow=h*.14*(1-p);filled=true;secondary=h*(.45+.55*p);secondaryLine=Math.Max(h*.035,1);secondaryAlpha=opacity*.55*(1-p);secondaryFilled=false;double offset=h*(.28+.38*(1-Math.Pow(1-p,2))),size=Math.Max(h*.075*(1-p),1.2);using(var pen=new Pen(Color.FromArgb((int)(255*opacity*.85*(1-p)),color),(float)size)){for(int i=0;i<4;i++){double angle=i*Math.PI/2;g.DrawLine(pen,point.X+(float)(Math.Cos(angle)*offset),point.Y+(float)(Math.Sin(angle)*offset),point.X+(float)(Math.Cos(angle)*(offset+size)),point.Y+(float)(Math.Sin(angle)*(offset+size)));}}break;
   }ClickCircle(g,point,secondary,secondaryLine,secondaryAlpha,secondaryFilled,h*.08*(1-p),color);ClickCircle(g,point,diameter,line,alpha,filled,glow,color);
  }
  public static void Cursor(Graphics g,EditDocument doc,MotionEvaluator motion,double time,SceneLayout layout,Pose camera,int width,int height){var c=doc.CursorStyleAt(time);if(c.Asset=="hidden"||!doc.EditableCursorAt(doc.CutAt(time)))return;var p=motion.CursorAt(time);var state=g.Save();g.SetClip(layout.Video,CombineMode.Intersect);double duration=c.ClickEffect=="glow"?.32:c.ClickEffect=="pulse"?.38:c.ClickEffect=="burst"?.22:.36;
   if(c.ClickEffect!="none")foreach(var click in motion.RecentClicks(time,duration).Where(click=>layout.ContainsSource(click.X,click.Y))){double progress=(time-c.TimeOffset-click.Time)/duration;var point=layout.SourceToContent(click.X,click.Y);ClickGeometry(g,point,progress,c.ClickEffect,44*c.Size*Math.Min(width,height)/1080.0*c.ClickScale,c.ClickOpacity*camera.Opacity,StudioRenderer.ColorOf(c.ClickColor));}
   if(p.Visible&&layout.ContainsSource(p.X,p.Y)){var point=layout.SourceToContent(p.X,p.Y);float size=(float)(44*c.Size*p.PressScale*Math.Min(width,height)/1080.0);g.TranslateTransform(point.X,point.Y);g.RotateTransform((float)p.Angle);g.ScaleTransform(size/27,size/27);int alpha=(int)(255*p.Opacity*camera.Opacity);using(var fill=new SolidBrush(Color.FromArgb(alpha,20,22,25)))using(var stroke=new Pen(Color.FromArgb(alpha,Color.White),1.5f)){stroke.LineJoin=LineJoin.Round;
    if(p.Asset=="dot"){g.FillEllipse(fill,-7,-7,14,14);g.DrawEllipse(stroke,-7,-7,14,14);}
    else if(p.Asset=="crosshair"){using(var pen=new Pen(Color.FromArgb(alpha,Color.Black),2)){g.DrawLine(stroke,-12,0,12,0);g.DrawLine(stroke,0,-12,0,12);g.DrawLine(pen,-11,0,11,0);g.DrawLine(pen,0,-11,0,11);}}
    else if(p.Asset=="ibeam"){using(var pen=new Pen(Color.FromArgb(alpha,Color.Black),2)){g.DrawLine(stroke,0,-11,0,11);g.DrawLine(pen,0,-10,0,10);g.DrawLine(pen,-4,-10,4,-10);g.DrawLine(pen,-4,10,4,10);}}
    else if(p.Asset=="notAllowed"){g.FillEllipse(fill,-9,-9,18,18);g.DrawEllipse(stroke,-9,-9,18,18);g.DrawLine(stroke,-6,6,6,-6);}
    else if(p.Asset=="hand"||p.Asset=="openHand"||p.Asset=="closedHand"){using(var path=new GraphicsPath()){path.AddPolygon(new[]{new PointF(-3,0),new PointF(-3,-9),new PointF(1,-11),new PointF(3,-9),new PointF(3,0),new PointF(8,-2),new PointF(14,1),new PointF(13,12),new PointF(8,17),new PointF(0,16),new PointF(-8,5),new PointF(-7,2),new PointF(-3,4)});if(p.Asset!="hand"){g.TranslateTransform(0,-4);g.ScaleTransform(1,p.Asset=="closedHand"?.75f:1.0f);}g.FillPath(fill,path);g.DrawPath(stroke,path);}}
    else{using(var path=new GraphicsPath()){path.AddPolygon(new[]{new PointF(0,0),new PointF(0,22),new PointF(6,17),new PointF(11,27),new PointF(15,25),new PointF(10,15),new PointF(19,15)});g.FillPath(fill,path);g.DrawPath(stroke,path);}}
   }}g.Restore(state);
  }
  public static void Spotlights(Graphics g,EditDocument doc,double time,SceneLayout layout,Pose pose,int width,int height){foreach(var o in doc.Overlays.Where(o=>o.Kind=="spotlight"&&o.Contains(time))){double progress=Envelope(o,time);if(progress<.001)continue;var rect=SourceRect(o,layout);using(var path=new GraphicsPath(FillMode.Alternate))using(var hole=StudioRenderer.Round(rect,(float)(Math.Min(rect.Width,rect.Height)*o.Corner)))using(var brush=new SolidBrush(Color.FromArgb((int)(255*o.Dimming*progress),0,0,0))){path.AddRectangle(new RectangleF(0,0,width,height));path.AddPath(hole,false);g.FillPath(brush,path);}}}
  static string ExitFor(string entry){switch(entry){case "slideLeft":return "slideRight";case "slideRight":return "slideLeft";case "slideUp":return "slideDown";case "slideDown":return "slideUp";case "slideTopLeft":return "slideBottomRight";case "slideTopRight":return "slideBottomLeft";case "slideBottomLeft":return "slideTopRight";case "slideBottomRight":return "slideTopLeft";default:return entry;}}
  public static void Stickers(Graphics g,EditDocument doc,MotionEvaluator motion,double time,int width,int height){
   foreach(var o in doc.Overlays.Where(o=>o.Kind=="sticker"&&o.Contains(time)))Sticker(g,o,motion,time,width,height,doc);
  }
  public static void Sticker(Graphics g,OverlayClip o,MotionEvaluator motion,double time,int width,int height,EditDocument doc=null){var image=motion.StickerImage(o,o.SourceStart+(time-o.Start)*o.PlaybackRate);if(image==null)return;double opacity=o.Opacity,scale=1,x=o.X,y=o.Y;string exit=o.ExitAnimation=="auto"?ExitFor(o.Animation):o.ExitAnimation;string animation="none";double progress=1;
    double enter=o.Enter,leave=o.Exit,sum=enter+leave;if(sum>o.End-o.Start){enter*=(o.End-o.Start)/sum;leave*=(o.End-o.Start)/sum;}if(time<o.Start+enter){animation=o.Animation;progress=Progress(o,time,true,o.Curve);}else if(time>o.End-leave){animation=exit;progress=Progress(o,time,false,o.Curve);}
    bool joinsOpening=ProjectOpening.OwnsStickerEntry(doc,o);
    if(joinsOpening&&time<o.Start+enter){animation="none";progress=1;}
    if(animation!="none")opacity*=progress;if(animation=="pop")scale=.75+.25*progress;double distance=1-progress;
    if(animation.Contains("Left"))x-=distance;if(animation.Contains("Right"))x+=distance;if(animation=="slideUp"||animation.Contains("Top"))y-=distance;if(animation=="slideDown"||animation.Contains("Bottom"))y+=distance;
    if(doc!=null){var entrance=ProjectOpening.At(doc,time,"stickers");opacity*=entrance.Opacity;scale*=entrance.Scale;x+=entrance.X;y+=entrance.Y;}
    if(opacity<.001)return;
    float w=(float)(width*o.Width*scale),h=w*image.Height/image.Width,unit=Math.Min(width,height)/720f;var state=g.Save();g.TranslateTransform((float)(width*x),(float)(height*y));g.RotateTransform((float)o.Rotation);var rect=new RectangleF(-w/2,-h/2,w,h);float corner=(float)(o.Corner*unit);
    if(o.Shadow>0)for(int i=8;i>=1;i--){var shadow=rect;float spread=(float)o.ShadowRadius*unit*i/8;shadow.Inflate(spread,spread);shadow.Offset((float)o.ShadowX*unit,(float)o.ShadowY*unit);using(var path=StudioRenderer.Round(shadow,corner+spread))using(var brush=new SolidBrush(Color.FromArgb((int)(255*o.Shadow*opacity/14),0,0,0)))g.FillPath(brush,path);}
    using(var mask=StudioRenderer.Round(rect,corner)){var clip=g.Save();g.SetClip(mask,CombineMode.Intersect);using(var attrs=new ImageAttributes()){var matrix=new ColorMatrix();matrix.Matrix33=(float)opacity;attrs.SetColorMatrix(matrix);g.DrawImage(image,Rectangle.Round(rect),0,0,image.Width,image.Height,GraphicsUnit.Pixel,attrs);}g.Restore(clip);if(o.Border>0)using(var pen=new Pen(Color.FromArgb((int)(255*opacity),StudioRenderer.ColorOf(o.BorderColor)),(float)(o.Border*unit)))g.DrawPath(pen,mask);}g.Restore(state);
  }
 }
}
