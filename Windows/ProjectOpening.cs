using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

namespace DogSC.Replica {
 // Portable, editable opening state; the legacy scalar fade remains separate.
 public sealed class ProjectOpening {
  internal static readonly string[] Elements={"screen","camera","stickers"};
  public bool Enabled;
  public string Preset="light3D",Curve="swift";
  public double Duration=2.2,Stagger=.16;
  public string[] Included=(string[])Elements.Clone(),Order=(string[])Elements.Clone();

  internal double MaxStagger(int count){
   return count<=1?1.2:Math.Min(1.2,Math.Max(0,Duration-.18)/(count-1));
  }
  internal void Validate(){
   if(!new[]{"converge","sideSlide","light3D"}.Contains(Preset)||!new[]{"smooth","swift","gentle"}.Contains(Curve)||
    !EditDocument.Finite(Duration)||!EditDocument.Finite(Stagger)||Included==null||Order==null||
    Included.Any(x=>!Elements.Contains(x))||Order.Any(x=>!Elements.Contains(x)))
    throw new InvalidDataException("Invalid project opening.");
   Included=Included.Distinct().ToArray();Order=Order.Concat(Elements).Distinct().ToArray();
   Duration=EditDocument.Clamp(Duration,.4,8);
   Stagger=EditDocument.Clamp(Stagger,0,MaxStagger(Included.Length));
  }
  static string Element(string value){
   switch(value){
    case "\u5c4f\u5e55":return "screen";
    case "\u6444\u50cf\u5934":return "camera";
    case "\u8d34\u56fe":return "stickers";
    default:throw new InvalidDataException("Invalid Mac opening element.");
   }
  }
  static string[] Array(Dictionary<string,object> fields,string key){
   object value;
   if(!fields.TryGetValue(key,out value)||value==null)return (string[])Elements.Clone();
   var list=value as IList;
   if(list==null||list.Count>32)throw new InvalidDataException("Invalid Mac opening element list.");
   return list.Cast<object>().Select(item=>Element(item as string)).ToArray();
  }
  static double Number(Dictionary<string,object> fields,string key,double fallback){
   object value;
   if(!fields.TryGetValue(key,out value)||value==null)return fallback;
   double x;
   if(value is int)x=(int)value;else if(value is long)x=(long)value;
   else if(value is decimal)x=(double)(decimal)value;else if(value is double)x=(double)value;
   else throw new InvalidDataException("Invalid Mac opening timing.");
   if(!EditDocument.Finite(x))throw new InvalidDataException("Invalid Mac opening timing.");
   return x;
  }
  internal static ProjectOpening ReadMac(Dictionary<string,object> fields){
   var result=new ProjectOpening();object value;
   if(fields.TryGetValue("isEnabled",out value)&&value!=null){
    if(!(value is bool))throw new InvalidDataException("Invalid Mac opening flag.");result.Enabled=(bool)value;
   }
   if(fields.TryGetValue("preset",out value)&&value!=null){
    switch(value as string){
     case "\u805a\u62e2":result.Preset="converge";break;
     case "\u4fa7\u6ed1":result.Preset="sideSlide";break;
     case "\u8f7b 3D":result.Preset="light3D";break;
     default:throw new InvalidDataException("Unknown Mac opening preset.");
    }
   }
   if(fields.TryGetValue("motionCurve",out value)&&value!=null)result.Curve=value as string;
   result.Duration=Number(fields,"duration",2.2);result.Stagger=Number(fields,"stagger",.16);
   result.Included=Array(fields,"includedElements");result.Order=Array(fields,"elementOrder");
   result.Validate();return result;
  }

  internal static bool FirstSticker(OverlayClip clip){return clip.Kind=="sticker"&&clip.Start<=.0001&&clip.End>.0001;}
  internal static bool OwnsStickerEntry(EditDocument doc,OverlayClip clip){
   var settings=doc==null?null:doc.OpeningSequence;
   return settings!=null&&settings.Enabled&&FirstSticker(clip)&&settings.Included.Contains("stickers");
  }
  internal static OpeningSample At(EditDocument doc,double time,string element){
   var settings=doc==null?null:doc.OpeningSequence;
   if(settings==null||!settings.Enabled||time>=settings.Duration||!settings.Included.Contains(element))return OpeningSample.Identity;
   var order=settings.Order.Where(x=>settings.Included.Contains(x)&&
    (x=="screen"||x=="camera"&&ProjectVideo.OpeningCameraDeclared(doc)||x=="stickers"&&doc.Overlays.Any(FirstSticker))).ToArray();
   int index=System.Array.IndexOf(order,element);
   if(index<0)return OpeningSample.Identity;
   double gap=Math.Min(settings.Stagger,settings.MaxStagger(order.Length));
   double length=Math.Max(.18,settings.Duration-gap*Math.Max(0,order.Length-1));
   double p=EditDocument.Clamp((time-gap*index)/length,0,1),eased=Ease(p,settings.Curve);
   int n=element=="screen"?0:element=="camera"?1:2;
   double startScale,dx,dy,rx=0,ry=0,perspective=0;
   if(settings.Preset=="converge"){
    startScale=n==0?.72:n==1?.58:.62;dx=n==0?-1.05:n==1?1.12:-1.30;dy=n==0?-.62:n==1?.72:-.70;
   }else if(settings.Preset=="sideSlide"){
    startScale=n==0?.94:n==1?.88:.9;dx=n==0?-1.12:n==1?1.15:-1.35;dy=0;
   }else{
    startScale=n==0?.80:n==1?.72:.76;dx=n==0?-1.05:n==1?1.10:-1.30;dy=n==0?.08:n==1?.16:-.12;
    if(n==0){double remaining=Math.Pow(1-p,1.5);rx=9*remaining;ry=-22*remaining;perspective=.72*remaining;}
   }
   double settle=EditDocument.Clamp(1+1.35*Math.Pow(p-1,3)+.35*Math.Pow(p-1,2),0,1.04);
   return new OpeningSample {Opacity=Ease(Math.Min(p*1.65,1),settings.Curve),Scale=startScale+(settle-startScale)*eased,
    X=dx*(1-eased),Y=dy*(1-eased),RotationX=rx,RotationY=ry,Perspective=perspective};
  }
  static double Ease(double p,string curve){
   return curve=="smooth"?p*p*p*(p*(p*6-15)+10):1-Math.Pow(1-p,curve=="gentle"?3:4);
  }
 }
 internal struct OpeningSample {
  internal double Opacity,Scale,X,Y,RotationX,RotationY,Perspective;
  internal static OpeningSample Identity {get{return new OpeningSample {Opacity=1,Scale=1};}}
  internal bool Moved {get{return X!=0||Y!=0||Scale!=1;}}
  internal RectangleF Move(RectangleF rect,int width,int height){
   return new RectangleF(rect.X+(float)(rect.Width*(1-Scale)/2+X*width),rect.Y+(float)(rect.Height*(1-Scale)/2+Y*height),
    (float)(rect.Width*Scale),(float)(rect.Height*Scale));
  }
 }
}
