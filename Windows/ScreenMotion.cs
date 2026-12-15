// Adapted from RecorderCore/ScreenMotion.swift and ScreenProjection.swift.
// MIT License, Copyright (c) 2026 神烦老狗.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace DogSC.Replica {
 public class ScreenMotionState {
  public double X=.5,Y=.5,Scale=1,RotationX,RotationY,RotationZ,Perspective=.65;
  public ScreenMotionState Copy(){return (ScreenMotionState)MemberwiseClone();}
 }
 public class ScreenMotionClip {
  public string Id=Guid.NewGuid().ToString("N");public double Start,End=3,Transition=.7,Return=.7;public string Easing="spring";
  public double? AnimationStart,AnimationEnd;
  public bool PostRoll;
  public string GroupId;
  public double LeadOffset,ReturnOffset;
  public double? PreferredLeadInDuration,PreferredReturnDuration;
  public ZoomCurve Curve;
  public ImportedFocusEffect FocusEffect;
  internal ScreenMotionClip Copy(){return (ScreenMotionClip)MemberwiseClone();}
  public ScreenMotionState Target=new ScreenMotionState {Scale=.85,RotationX=12,RotationY=-18};
 }
 static class ScreenMotionModels {
  static void State(ScreenMotionState s){if(s==null||new[]{s.X,s.Y,s.Scale,s.RotationX,s.RotationY,s.RotationZ,s.Perspective}.Any(v=>!EditDocument.Finite(v)))throw new Exception("屏幕 3D 参数无效。");
   s.X=EditDocument.Clamp(s.X,0,1);s.Y=EditDocument.Clamp(s.Y,0,1);s.Scale=EditDocument.Clamp(s.Scale,.25,4);s.RotationX=EditDocument.Clamp(s.RotationX,-60,60);s.RotationY=EditDocument.Clamp(s.RotationY,-60,60);s.RotationZ=EditDocument.Clamp(s.RotationZ,-30,30);s.Perspective=EditDocument.Clamp(s.Perspective,0,2);
  }
  public static void Validate(EditDocument d){if(d.ScreenMotions==null)d.ScreenMotions=new List<ScreenMotionClip>();if(d.ScreenBase!=null)State(d.ScreenBase);double end=0;var ids=new HashSet<string>();
   foreach(var c in d.ScreenMotions.OrderBy(c=>c==null?0:c.Start)){if(c==null||string.IsNullOrEmpty(c.Id)||!ids.Add(c.Id)||new[]{c.Start,c.End,c.Transition,c.Return}.Any(v=>!EditDocument.Finite(v))||c.Start<end-.0001||c.Start<0||c.End<=c.Start||c.End>d.Length+.01||c.Transition<0||c.Return<0||c.Transition>5||c.Return>5)throw new Exception("屏幕 3D 片段重叠或时间范围无效。");if(c.AnimationStart.HasValue&&(!EditDocument.Finite(c.AnimationStart.Value)||c.AnimationStart.Value<0||c.AnimationStart.Value>c.Start)||c.AnimationEnd.HasValue&&(!EditDocument.Finite(c.AnimationEnd.Value)||c.AnimationEnd.Value<c.End))throw new Exception("屏幕 3D 动画范围无效。");if(!EditDocument.Finite(c.LeadOffset)||c.LeadOffset<0||c.LeadOffset>1||
     !EditDocument.Finite(c.ReturnOffset)||c.ReturnOffset<0||c.ReturnOffset>1)throw new Exception("Invalid screen motion phase.");
    if(c.FocusEffect!=null&&!c.FocusEffect.Valid)throw new InvalidDataException("Invalid screen focus effect.");
    State(c.Target);end=c.End;}
  }
  public static ScreenMotionState Base(EditDocument d){return d.ScreenBase??new ScreenMotionState {X=d.Style.X,Y=d.Style.Y};}
  const double JoinedTolerance=1.0/120.0;
  internal sealed class LayoutSample {
   internal ScreenMotionState From,To,Pose;
   internal double Weight,AnchorX,AnchorY;
   internal bool FromFocus,ToFocus;
   static PointF Center(ScreenMotionState state,bool focus,int width,int height,double fittedW,double fittedH,
      double border,double header,double bezel){
    double s=state.Scale,left=(border+bezel)*s,right=left,top=(border+bezel+header)*s,bottom=left;
    double w=fittedW*s,h=fittedH*s;
    if(!focus)return new PointF((float)(left+state.X*(width-w-left-right)+w/2),(float)(top+state.Y*(height-h-top-bottom)+h/2));
    double gain=EditDocument.Clamp((s-1)/2,0,1)*.62;
    double bx=left+state.X*Math.Max(width-left-right,0),by=top+state.Y*Math.Max(height-top-bottom,0);
    return new PointF((float)(bx+gain*((width+left-right)/2-bx)+(.5-state.X)*w),
      (float)(by+gain*((height+top-bottom)/2-by)+(.5-state.Y)*h));
   }
   internal PointF ContentCenter(int width,int height,double fittedW,double fittedH,double border,double header,double bezel){
    var a=Center(From,FromFocus,width,height,fittedW,fittedH,border,header,bezel);
    var b=Center(To,ToFocus,width,height,fittedW,fittedH,border,header,bezel);
    return new PointF((float)(a.X+(b.X-a.X)*Weight),(float)(a.Y+(b.Y-a.Y)*Weight));
   }
  }
  internal static LayoutSample SampleMacLayout(EditDocument d,double time,Appearance style){
   if(d.ScreenMotions==null||!d.ScreenMotions.Any(m=>m.PostRoll))return null;
   var basis=(Object.ReferenceEquals(style,d.Style)?d.ScreenBase:null)??new ScreenMotionState{X=style.X,Y=style.Y,Scale=style.Scale};
   var clip=d.ScreenMotions.Where(m=>m.Start<=time).OrderByDescending(m=>m.Start).FirstOrDefault();
   if(clip!=null&&!clip.PostRoll)return null;
   var from=basis;var to=basis;
   double weight=1,anchorX=basis.X,anchorY=basis.Y;
   bool fromFocus=false,toFocus=false;
   if(clip!=null){
    var successor=d.ScreenMotions.Where(m=>m.Start>clip.Start).OrderBy(m=>m.Start).FirstOrDefault();
    if(time<clip.End){
     double start=clip.AnimationStart??clip.Start,end=clip.AnimationEnd??clip.End;
     var prior=d.ScreenMotions.Where(m=>m.Start<start&&m.End<=start+.0001).OrderByDescending(m=>m.Start).FirstOrDefault();
     fromFocus=prior!=null&&prior.PostRoll&&(prior.Return<=.0001||Math.Abs(prior.End-start)<=JoinedTolerance);
     if(fromFocus)from=prior.Target;
     to=clip.Target;toFocus=true;
     double lead=Math.Min(clip.Transition,end-start);
     weight=lead<=.0001?1:Phase(clip,(time-start)/lead,clip.LeadOffset,d.SpringAt(time));
     anchorX=fromFocus?from.X+(to.X-from.X)*weight:to.X;
     anchorY=fromFocus?from.Y+(to.Y-from.Y)*weight:to.Y;
    }else if(clip.Return<=.0001||(successor!=null&&successor.PostRoll&&Math.Abs(successor.Start-clip.End)<=JoinedTolerance)){
     from=to=clip.Target;fromFocus=toFocus=true;
     anchorX=to.X;anchorY=to.Y;
    }else if(time<clip.End+clip.Return){
     from=clip.Target;fromFocus=true;
     anchorX=from.X;anchorY=from.Y;
     weight=Phase(clip,(time-clip.End)/clip.Return,clip.ReturnOffset,d.SpringAt(time));
    }
   }
   return new LayoutSample{From=from,To=to,Pose=Blend(from,to,weight),Weight=weight,FromFocus=fromFocus,ToFocus=toFocus,
    AnchorX=anchorX,AnchorY=anchorY};
  }
  public static ScreenMotionState At(EditDocument d,double time){
   var b=Base(d);if(d.ScreenMotions==null)return b;
   ScreenMotionClip c=null,next=null;
   foreach(var item in d.ScreenMotions){
    if(item.Start<=time){if(c==null||item.Start>c.Start)c=item;}
    else if(next==null||item.Start<next.Start)next=item;
   }
   if(c==null)return b;
   if(c.PostRoll){
    if(time<c.End){
     double a=c.AnimationStart??c.Start,z=c.AnimationEnd??c.End;
     var inherited=d.ScreenMotions.Where(m=>m.PostRoll&&m.Start<a&&m.End<=a+.0001).OrderByDescending(m=>m.Start).FirstOrDefault();
     var origin=inherited!=null&&(inherited.Return<=.0001||Math.Abs(inherited.End-a)<=JoinedTolerance)?inherited.Target:b;
     double lead=Math.Min(c.Transition,z-a);
     return Blend(origin,c.Target,lead<=.0001?1:Phase(c,(time-a)/lead,c.LeadOffset,d.SpringAt(time)));
    }
    if(c.Return<=.0001||(next!=null&&next.PostRoll&&Math.Abs(next.Start-c.End)<=JoinedTolerance))return c.Target;
    return time>=c.End+c.Return?b:Blend(c.Target,b,Phase(c,(time-c.End)/c.Return,c.ReturnOffset,d.SpringAt(time)));
   }
   if(time>=c.End)return b;
   double start=c.AnimationStart??c.Start,end=c.AnimationEnd??c.End,length=end-start,enter=Math.Min(c.Transition,length/2),exit=Math.Min(c.Return,length/2),weight=1;
   if(enter>0&&time<start+enter)weight=MotionEvaluator.Ease((time-start)/enter,c.Easing);
   if(exit>0&&time>end-exit)weight=1-MotionEvaluator.Ease((time-end+exit)/exit,c.Easing);
   return Blend(b,c.Target,weight);
  }
  static double Phase(ScreenMotionClip c,double time,double offset,ImportedSpring spring){
   return MotionEvaluator.EasedProgress(c.Easing,c.Curve,offset+(1-offset)*EditDocument.Clamp(time,0,1),spring);
  }
  static ScreenMotionState Blend(ScreenMotionState b,ScreenMotionState target,double weight){
   return new ScreenMotionState {X=b.X+(target.X-b.X)*weight,Y=b.Y+(target.Y-b.Y)*weight,Scale=b.Scale+(target.Scale-b.Scale)*weight,RotationX=b.RotationX+(target.RotationX-b.RotationX)*weight,RotationY=b.RotationY+(target.RotationY-b.RotationY)*weight,RotationZ=b.RotationZ+(target.RotationZ-b.RotationZ)*weight,Perspective=b.Perspective+(target.Perspective-b.Perspective)*weight};
  }
 }
 // One perspective pass over a transparent screen card. Background and stickers stay in canvas space.
 public sealed class ScreenProjection {
  readonly double[] matrix,inverse;
  static double[] Invert(double[] m){double a=m[4]*m[8]-m[5]*m[7],b=m[5]*m[6]-m[3]*m[8],c=m[3]*m[7]-m[4]*m[6],det=m[0]*a+m[1]*b+m[2]*c;if(Math.Abs(det)<1e-12)throw new Exception("屏幕 3D 投影不可逆。");return new[]{a/det,(m[2]*m[7]-m[1]*m[8])/det,(m[1]*m[5]-m[2]*m[4])/det,b/det,(m[0]*m[8]-m[2]*m[6])/det,(m[2]*m[3]-m[0]*m[5])/det,c/det,(m[1]*m[6]-m[0]*m[7])/det,(m[0]*m[4]-m[1]*m[3])/det};}
  public ScreenProjection(RectangleF frame,ScreenMotionState s,int width,int height,PointF? fixedPivot=null){double rx=s.RotationX*Math.PI/180,ry=s.RotationY*Math.PI/180,rz=s.RotationZ*Math.PI/180;
   double sx=Math.Sin(rx),cx=Math.Cos(rx),sy=Math.Sin(ry),cy=Math.Cos(ry),sz=Math.Sin(rz),cz=Math.Cos(rz),scale=s.Scale;
   double px=fixedPivot.HasValue?fixedPivot.Value.X:frame.X+frame.Width*s.X,py=fixedPivot.HasValue?fixedPivot.Value.Y:frame.Y+frame.Height*s.Y,u=fixedPivot.HasValue?px:width*s.X,v=fixedPivot.HasValue?py:height*s.Y,distance=s.Perspective>0?Math.Max(frame.Width,frame.Height)*scale*2/s.Perspective:double.PositiveInfinity;
   Func<double,double,PointF> point=(x,y)=>{x=(x-px)*scale;y=(y-py)*scale;double xx=x*cy+y*sx*sy,yy=y*cx,z=-x*sy+y*sx*cy,f=double.IsInfinity(distance)?1:distance/Math.Max(distance-z,distance*.12);return new PointF((float)(u+(xx*cz-yy*sz)*f),(float)(v+(xx*sz+yy*cz)*f));};
   var tl=point(frame.X,frame.Y);var tr=point(frame.Right,frame.Y);var br=point(frame.Right,frame.Bottom);var bl=point(frame.X,frame.Bottom);
   double dx1=tr.X-br.X,dx2=bl.X-br.X,dx3=tl.X-tr.X+br.X-bl.X,dy1=tr.Y-br.Y,dy2=bl.Y-br.Y,dy3=tl.Y-tr.Y+br.Y-bl.Y,g=0,h=0;
   if(Math.Abs(dx3)+Math.Abs(dy3)>.00001){double denominator=dx1*dy2-dx2*dy1;if(Math.Abs(denominator)<1e-10)throw new Exception("屏幕 3D 投影不可逆。");g=(dx3*dy2-dx2*dy3)/denominator;h=(dx1*dy3-dx3*dy1)/denominator;}
   double a=(tr.X-tl.X+g*tr.X)/frame.Width,b=(bl.X-tl.X+h*bl.X)/frame.Height,d=(tr.Y-tl.Y+g*tr.Y)/frame.Width,e=(bl.Y-tl.Y+h*bl.Y)/frame.Height,gg=g/frame.Width,hh=h/frame.Height;
   matrix=new[]{a,b,tl.X-a*frame.X-b*frame.Y,d,e,tl.Y-d*frame.X-e*frame.Y,gg,hh,1-gg*frame.X-hh*frame.Y};inverse=Invert(matrix);
  }
  static PointF Map(double[] m,double x,double y){double z=m[6]*x+m[7]*y+m[8];return new PointF((float)((m[0]*x+m[1]*y+m[2])/z),(float)((m[3]*x+m[4]*y+m[5])/z));}
  public PointF Project(double x,double y){return Map(matrix,x,y);}
  public PointF Unproject(double x,double y){return Map(inverse,x,y);}
  public bool Identity(RectangleF frame){var p=Project(frame.X,frame.Y);var q=Project(frame.Right,frame.Bottom);var r=Project(frame.Right,frame.Y);return Math.Abs(p.X-frame.X)+Math.Abs(p.Y-frame.Y)+Math.Abs(q.X-frame.Right)+Math.Abs(q.Y-frame.Bottom)+Math.Abs(r.X-frame.Right)+Math.Abs(r.Y-frame.Y)<.001;}
  public Bitmap Warp(Bitmap source){return Warp(source,new Rectangle(0,0,source.Width,source.Height),source.Width,source.Height);}
  public unsafe Bitmap Warp(Bitmap source,Rectangle bounds,int w,int h){int sw=source.Width,sh=source.Height;var result=new Bitmap(w,h,PixelFormat.Format32bppPArgb);var src=source.LockBits(new Rectangle(0,0,sw,sh),ImageLockMode.ReadOnly,PixelFormat.Format32bppPArgb);var dst=result.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
   try{IntPtr read=src.Scan0,write=dst.Scan0;int ss=src.Stride,ds=dst.Stride;var m=inverse;
    Parallel.For(0,h,new ParallelOptions {MaxDegreeOfParallelism=4},y=>{byte* row=(byte*)write+y*ds;double xx=m[1]*(y+.5)+m[2]+m[0]*.5,yy=m[4]*(y+.5)+m[5]+m[3]*.5,zz=m[7]*(y+.5)+m[8]+m[6]*.5;
     for(int x=0;x<w;x++,xx+=m[0],yy+=m[3],zz+=m[6]){double u=xx/zz-.5-bounds.X,v=yy/zz-.5-bounds.Y;if(!EditDocument.Finite(u)||!EditDocument.Finite(v)||u<0||v<0||u>=sw-1||v>=sh-1)continue;int ix=(int)u,iy=(int)v;double fx=u-ix,fy=v-iy,aa=(1-fx)*(1-fy),bb=fx*(1-fy),cc=(1-fx)*fy,dd=fx*fy;byte* p=(byte*)read+iy*ss+ix*4;byte* q=p+ss;byte* target=row+x*4;for(int channel=0;channel<4;channel++)target[channel]=(byte)(p[channel]*aa+p[channel+4]*bb+q[channel]*cc+q[channel+4]*dd+.5);}
    });
   }catch{result.UnlockBits(dst);source.UnlockBits(src);result.Dispose();throw;}result.UnlockBits(dst);source.UnlockBits(src);return result;
  }
 }
}
