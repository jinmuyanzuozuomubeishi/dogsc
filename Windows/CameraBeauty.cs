using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace DogSC.Replica {

 public sealed class CameraBeautyProfile {
  public double Smoothing,Whitening;
  public bool ShowDuringRecording;
  internal static double Strength(double n){return EditDocument.Finite(n)?EditDocument.Clamp(n,0,1):0;}
  internal static CameraBeautyProfile Read(string path){
   try{
    if(System.IO.File.Exists(path)){
     var value=EditDocument.Serializer().Deserialize<CameraBeautyProfile>(System.IO.File.ReadAllText(path));
     if(value!=null)return new CameraBeautyProfile{Smoothing=Strength(value.Smoothing),Whitening=Strength(value.Whitening),ShowDuringRecording=value.ShowDuringRecording};
    }
   }catch(System.IO.IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
   return new CameraBeautyProfile();
  }
  internal void Save(string path){
   System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
   var next=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    System.IO.File.WriteAllText(next,EditDocument.Serializer().Serialize(this));
    if(System.IO.File.Exists(path))System.IO.File.Replace(next,path,null);else System.IO.File.Move(next,path);
   }finally{if(System.IO.File.Exists(next))System.IO.File.Delete(next);}
  }
  internal void Apply(VideoClip camera){
   camera.BeautySmoothing=Strength(Smoothing);camera.BeautyWhitening=Strength(Whitening);
  }
 }

 // Explicit opt-in preview uses the selected DirectShow input locally, then gives
 // the device back before recording starts. It never pre-processes recorded media.
 internal sealed class RecordingCameraLook:System.Windows.Window {
  const int WidthPixels=384,HeightPixels=216,PreviewRate=12;
  readonly CancellationTokenSource stop=new CancellationTokenSource();
  readonly System.Windows.Controls.Image picture=new System.Windows.Controls.Image();
  readonly System.Windows.Controls.TextBlock message;
  readonly string input;
  CameraBeautyProfile current;
  readonly object values=new object();
  internal Task PreviewFinished{get;private set;}
  internal bool Confirmed{get;private set;}
  internal bool FrameReady{get{return picture.Source!=null;}}
  internal CameraBeautyProfile Profile{get{lock(values)return new CameraBeautyProfile{Smoothing=current.Smoothing,Whitening=current.Whitening,ShowDuringRecording=current.ShowDuringRecording};}}
  internal RecordingCameraLook(System.Windows.Window owner,string cameraInput,CameraBeautyProfile profile){
   Owner=owner;Resources=owner.Resources;FontFamily=owner.FontFamily;input=cameraInput;
   current=new CameraBeautyProfile{Smoothing=profile.Smoothing,Whitening=profile.Whitening,ShowDuringRecording=profile.ShowDuringRecording};
   Width=435;SizeToContent=System.Windows.SizeToContent.Height;ResizeMode=System.Windows.ResizeMode.NoResize;
   WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner;Title="摄像头预览与美颜";ShowInTaskbar=false;
   var panel=new System.Windows.Controls.StackPanel{Margin=new System.Windows.Thickness(16)};Content=panel;
   picture.Width=WidthPixels;picture.Height=HeightPixels;panel.Children.Add(picture);
   message=UI.Text("正在打开本地摄像头预览…",12);panel.Children.Add(message);
   var smooth=new System.Windows.Controls.Slider{Minimum=0,Maximum=1,Value=current.Smoothing};
   var white=new System.Windows.Controls.Slider{Minimum=0,Maximum=1,Value=current.Whitening};
   smooth.IsEnabled=white.IsEnabled=WindowsCameraFaceBoxes.Supported();
   panel.Children.Add(UI.Text(EditorLanguage.T("磨皮"),12));panel.Children.Add(smooth);
   panel.Children.Add(UI.Text("提亮",12));panel.Children.Add(white);
   smooth.ValueChanged+=(s,e)=>{lock(values)current.Smoothing=smooth.Value;};
   white.ValueChanged+=(s,e)=>{lock(values)current.Whitening=white.Value;};
   var during=new System.Windows.Controls.CheckBox{Content="录制时也显示摄像头预览",IsChecked=current.ShowDuringRecording,
    Margin=new System.Windows.Thickness(0,8,0,8)};
   during.Click+=(s,e)=>{lock(values)current.ShowDuringRecording=during.IsChecked==true;};
   panel.Children.Add(during);
   var actions=new System.Windows.Controls.StackPanel{Orientation=System.Windows.Controls.Orientation.Horizontal,
    HorizontalAlignment=System.Windows.HorizontalAlignment.Right};panel.Children.Add(actions);
   var cancel=UI.Button(EditorLanguage.T("取消"),Close);cancel.IsCancel=true;actions.Children.Add(cancel);
   var apply=UI.Button(EditorLanguage.T("保存"),()=>{Confirmed=true;Close();});apply.IsDefault=true;actions.Children.Add(apply);
   PreviewFinished=Task.FromResult(0);
   Loaded+=(s,e)=>{var token=stop.Token;PreviewFinished=Task.Run(()=>ReadPreview(token));};
   Closed+=(s,e)=>{stop.Cancel();PreviewFinished.ContinueWith(_=>stop.Dispose(),TaskScheduler.Default);};
  }
  void ReadPreview(CancellationToken token){
   try{
    const int stride=WidthPixels*4;
    var rgba=new byte[stride*HeightPixels];
    var clock=new CameraBeautyTrack();
    using(var frame=new Bitmap(WidthPixels,HeightPixels,PixelFormat.Format32bppArgb))
    using(var process=DogSC.Windows.Media.Start("ffmpeg","-v error "+input+" -an -vf fps=12,scale=384:216:force_original_aspect_ratio=decrease,pad=384:216:(ow-iw)/2:(oh-ih)/2 -pix_fmt bgra -f rawvideo pipe:1",true)){
     var errors=process.StandardError.ReadToEndAsync();
     try{using(token.Register(()=>{try{if(!process.HasExited)process.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
      for(int i=0;!token.IsCancellationRequested;i++){
       int read=0;
       while(read<rgba.Length){
        int n=process.StandardOutput.BaseStream.Read(rgba,read,rgba.Length-read);
        if(n==0)break;
        read+=n;
       }
       token.ThrowIfCancellationRequested();
       if(read!=rgba.Length){
        process.WaitForExit();
        throw new System.IO.IOException("无法读取摄像头预览，请检查设备是否被其他程序占用。");
       }
       var display=rgba;
       var settings=Profile;
       if(settings.Smoothing>0||settings.Whitening>0){
        var rect=new Rectangle(0,0,WidthPixels,HeightPixels);
        var target=frame.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
        try{System.Runtime.InteropServices.Marshal.Copy(rgba,0,target.Scan0,rgba.Length);}
        finally{frame.UnlockBits(target);}
        using(var adjusted=CameraBeautyImage.Apply(frame,settings.Smoothing,settings.Whitening,clock.At(frame,i/(double)PreviewRate,token),token)){
         if(adjusted!=null){
          display=new byte[rgba.Length];
          var pixels=adjusted.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
          try{System.Runtime.InteropServices.Marshal.Copy(pixels.Scan0,display,0,display.Length);}
          finally{adjusted.UnlockBits(pixels);}
         }
        }
       }
       var image=System.Windows.Media.Imaging.BitmapSource.Create(WidthPixels,HeightPixels,96,96,
        System.Windows.Media.PixelFormats.Bgra32,null,display,stride);image.Freeze();
       Dispatcher.Invoke(new Action(()=>{if(!token.IsCancellationRequested){picture.Source=image;message.Text="本机预览，录制素材不会被改写。";}}));
      }
     }}finally{
      try{if(!process.HasExited)process.Kill();process.WaitForExit();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
     }
    }
   }catch(OperationCanceledException){}catch(Exception error){
    if(!token.IsCancellationRequested)Dispatcher.BeginInvoke(new Action(()=>message.Text=error.Message));
   }
  }
 }


 internal sealed class RecordingCameraLiveView:System.Windows.Window {
  [System.Runtime.InteropServices.DllImport("user32.dll")]
  static extern bool SetWindowDisplayAffinity(IntPtr handle,uint affinity);
  readonly CaptureSession session;
  readonly CameraBeautyProfile settings;
  readonly CameraBeautyTrack tracker=new CameraBeautyTrack();
  readonly System.Windows.Threading.DispatcherTimer timer=new System.Windows.Threading.DispatcherTimer();
  readonly System.Windows.Media.Imaging.WriteableBitmap image;
  readonly byte[] frame=new byte[CaptureSession.PreviewBytes];
  int serial;bool pending,closed;
  internal RecordingCameraLiveView(System.Windows.Window owner,CaptureSession source,CameraBeautyProfile profile,bool pureCamera=false){
   Owner=owner;session=source;settings=profile;
   Width=320;SizeToContent=System.Windows.SizeToContent.Height;Topmost=true;ShowInTaskbar=false;
   WindowStyle=System.Windows.WindowStyle.ToolWindow;ResizeMode=System.Windows.ResizeMode.NoResize;
   WindowStartupLocation=System.Windows.WindowStartupLocation.CenterOwner;Title="录制中的摄像头";
   image=new System.Windows.Media.Imaging.WriteableBitmap(CaptureSession.PreviewWidth,CaptureSession.PreviewHeight,96,96,
    System.Windows.Media.PixelFormats.Bgra32,null);
   Content=new System.Windows.Controls.Image{Source=image,Height=180};
   timer.Interval=TimeSpan.FromMilliseconds(70);timer.Tick+=Refresh;
   Loaded+=(s,e)=>{
    if(!SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(this).Handle,0x11)&&!pureCamera){Close();return;}
    timer.Start();
   };
   Closed+=(s,e)=>{closed=true;timer.Stop();};
  }
  async void Refresh(object sender,EventArgs e){
   if(closed||pending||!session.CopyPreview(frame,ref serial))return;pending=true;
   try{
    var shown=settings.Smoothing>0||settings.Whitening>0?await Task.Run(()=>Beautify(frame,serial)):frame;
    if(!closed)image.WritePixels(new System.Windows.Int32Rect(0,0,CaptureSession.PreviewWidth,CaptureSession.PreviewHeight),
     shown,4*CaptureSession.PreviewWidth,0);
   }catch(OutOfMemoryException){throw;}catch(Exception){if(!closed)Close();}finally{pending=false;}
  }
  byte[] Beautify(byte[] pixels,int serial){
   var rect=new Rectangle(0,0,CaptureSession.PreviewWidth,CaptureSession.PreviewHeight);
   using(var bitmap=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppArgb)){
    var raw=bitmap.LockBits(rect,ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
    try{System.Runtime.InteropServices.Marshal.Copy(pixels,0,raw.Scan0,pixels.Length);}finally{bitmap.UnlockBits(raw);}
    var token=CancellationToken.None;
    using(var styled=CameraBeautyImage.Apply(bitmap,settings.Smoothing,settings.Whitening,
     tracker.At(bitmap,serial/(double)CaptureSession.PreviewRate,token),token)){
     if(styled==null)return pixels;
     var result=new byte[pixels.Length];var changed=styled.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
     try{System.Runtime.InteropServices.Marshal.Copy(changed.Scan0,result,0,result.Length);}finally{styled.UnlockBits(changed);}
     return result;
    }
   }
  }
 }
 internal sealed class CameraBeautyRegion {
  internal RectangleF Bounds;
  internal RectangleF[] Protected;
  internal double Opacity=1;
 }

 // Local Windows Runtime face boxes. This optional adapter avoids imposing an
 // SDK or online dependency on the existing .NET Framework build.
 internal sealed class WindowsCameraFaceBoxes {
  static Type Runtime(string name){return Type.GetType(name+", Windows, ContentType=WindowsRuntime",true);}
  sealed class Api {
   internal readonly Type Face,Pixels,Bitmap,Writer,DetectedFace,Bounds;
   internal readonly MethodInfo Create,Copy,Detect,Write,Detach,AsTask;
   internal readonly object Gray;
   internal readonly bool Supported;
   internal Api(){
    Face=Runtime("Windows.Media.FaceAnalysis.FaceDetector");Pixels=Runtime("Windows.Graphics.Imaging.BitmapPixelFormat");
    Bitmap=Runtime("Windows.Graphics.Imaging.SoftwareBitmap");Writer=Runtime("Windows.Storage.Streams.DataWriter");
    DetectedFace=Runtime("Windows.Media.FaceAnalysis.DetectedFace");Bounds=Runtime("Windows.Graphics.Imaging.BitmapBounds");
    Create=Face.GetMethod("CreateAsync");
    Copy=Bitmap.GetMethods().Single(m=>m.Name=="CreateCopyFromBuffer"&&m.GetParameters().Length==4);
    Detect=Face.GetMethods().Single(m=>m.Name=="DetectFacesAsync"&&m.GetParameters().Length==1);
    Write=Writer.GetMethod("WriteBytes");Detach=Writer.GetMethod("DetachBuffer");
    Gray=Enum.Parse(Pixels,"Gray8");
    var ext=Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",true);
    AsTask=ext.GetMethods().Single(m=>m.Name=="AsTask"&&m.IsGenericMethodDefinition&&m.GetGenericArguments().Length==1&&
     m.GetParameters().Length==1&&m.GetParameters()[0].ParameterType.IsGenericType&&
     m.GetParameters()[0].ParameterType.GetGenericTypeDefinition().FullName=="Windows.Foundation.IAsyncOperation"+(char)96+"1");
    Supported=(bool)Face.GetProperty("IsSupported").GetValue(null,null);
   }
   internal object Wait(object operation,Type result){
    var task=(Task)AsTask.MakeGenericMethod(result).Invoke(null,new[]{operation});
    task.GetAwaiter().GetResult();return task.GetType().GetProperty("Result").GetValue(task,null);
   }
  }
  static readonly Lazy<Api> api=new Lazy<Api>(()=>new Api());
  object detector;bool unavailable;
  internal static bool Supported(){
   try{return api.Value.Supported;}catch(Exception ex){if(ex is OutOfMemoryException)throw;return false;}
  }
  internal RectangleF[] Find(Bitmap source,CancellationToken token){
   if(unavailable)return new RectangleF[0];
   try{
    token.ThrowIfCancellationRequested();
    var a=api.Value;if(!a.Supported){unavailable=true;return new RectangleF[0];}
    if(detector==null)detector=a.Wait(a.Create.Invoke(null,null),a.Face);
    double reduce=Math.Min(1,320.0/Math.Max(source.Width,source.Height));
    int w=Math.Max(2,(int)Math.Round(source.Width*reduce)),h=Math.Max(2,(int)Math.Round(source.Height*reduce));
    byte[] gray;
    using(var small=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
     using(var g=Graphics.FromImage(small))g.DrawImage(source,new Rectangle(0,0,w,h));
     gray=Luminance(small);
    }
    object writer=Activator.CreateInstance(a.Writer);
    try{
     a.Write.Invoke(writer,new object[]{gray});
     object buffer=a.Detach.Invoke(writer,null);
     object bitmap=a.Copy.Invoke(null,new[]{buffer,a.Gray,(object)w,(object)h});
     try{
      var detected=(System.Collections.IEnumerable)a.Wait(a.Detect.Invoke(detector,new[]{bitmap}),a.Detect.ReturnType.GetGenericArguments()[0]);
      token.ThrowIfCancellationRequested();
      var boxes=new List<RectangleF>();
      foreach(object face in detected){
       object box=a.DetectedFace.GetProperty("FaceBox").GetValue(face,null);
       var t=a.Bounds;
       float x=Convert.ToSingle(t.GetField("X").GetValue(box)),y=Convert.ToSingle(t.GetField("Y").GetValue(box));
       float width=Convert.ToSingle(t.GetField("Width").GetValue(box)),height=Convert.ToSingle(t.GetField("Height").GetValue(box));
       if(width>0&&height>0)boxes.Add(new RectangleF(x/w,y/h,width/w,height/h));
      }
      return boxes.ToArray();
     }finally{((IDisposable)bitmap).Dispose();}
    }finally{((IDisposable)writer).Dispose();}
   }catch(Exception ex){
    if(ex is OperationCanceledException||ex is OutOfMemoryException)throw;
    unavailable=true;return new RectangleF[0];
   }
  }
  static unsafe byte[] Luminance(Bitmap bitmap){
   var values=new byte[bitmap.Width*bitmap.Height];
   var bits=bitmap.LockBits(new Rectangle(0,0,bitmap.Width,bitmap.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
   try{
    for(int y=0;y<bitmap.Height;y++){
     byte* row=(byte*)bits.Scan0+y*bits.Stride;
     for(int x=0;x<bitmap.Width;x++){
      int p=x*4;values[y*bitmap.Width+x]=(byte)((29*row[p]+150*row[p+1]+77*row[p+2]+128)>>8);
     }
    }
   }finally{bitmap.UnlockBits(bits);}
   return values;
  }
 }

 internal sealed class CameraBeautyTrack {
  sealed class Face {
   internal RectangleF Box,Target;
   internal double Seen;
  }
  readonly List<Face> faces=new List<Face>();
  readonly WindowsCameraFaceBoxes locator=new WindowsCameraFaceBoxes();
  double last=Double.NaN,detected=Double.NegativeInfinity;
  internal CameraBeautyRegion[] At(Bitmap source,double time,CancellationToken token){
   bool first=Double.IsNaN(last)||time<last||time-last>.6;
   if(first){faces.Clear();detected=Double.NegativeInfinity;}
   double dt=first?1d/30:time-last;last=time;
   if(time-detected>=.13){
    var unmatched=new HashSet<Face>(faces);
    foreach(var box in locator.Find(source,token)){
     var face=unmatched.OrderBy(f=>Distance(f.Target,box)).FirstOrDefault();
     if(face==null||Distance(face.Target,box)>.85)faces.Add(new Face{Box=box,Target=box,Seen=time});
     else{unmatched.Remove(face);face.Target=box;face.Seen=time;}
    }
    detected=time;
   }
   faces.RemoveAll(f=>time-f.Seen>.7);
   var output=new List<CameraBeautyRegion>();
   foreach(var f in faces){
    double k=1-Math.Exp(-dt/.055),s=1-Math.Exp(-dt/.18);
    f.Box=new RectangleF(Mix(f.Box.X,f.Target.X,k),Mix(f.Box.Y,f.Target.Y,k),
     Mix(f.Box.Width,f.Target.Width,s),Mix(f.Box.Height,f.Target.Height,s));
    output.Add(new CameraBeautyRegion{Bounds=f.Box,Opacity=1-EditDocument.Clamp((time-f.Seen-.4)/.3,0,1),
     // System detection exposes boxes, not Apple's individual facial landmarks.
     Protected=new[]{Relative(f.Box,.12,.22,.34,.21),Relative(f.Box,.54,.22,.34,.21),Relative(f.Box,.26,.60,.48,.24)}});
   }
   return output.ToArray();
  }
  static float Mix(float a,float b,double t){return (float)(a+(b-a)*t);}
  static RectangleF Relative(RectangleF r,double x,double y,double w,double h){
   return new RectangleF((float)(r.X+x*r.Width),(float)(r.Y+y*r.Height),(float)(w*r.Width),(float)(h*r.Height));
  }
  static double Distance(RectangleF a,RectangleF b){
   double x=(a.X+a.Width*.5)-(b.X+b.Width*.5),y=(a.Y+a.Height*.5)-(b.Y+b.Height*.5);
   return Math.Sqrt(x*x+y*y)/Math.Max(.001,Math.Max(a.Width,b.Width));
  }
 }

 // Shared paused preview, playback and export CPU operation. Skin mask formula
 // is adapted from DogSC's CameraBeautyRenderer (MIT); the denoiser is local.
 internal static class CameraBeautyImage {
  static double Ramp(double a,double b,double x){double t=EditDocument.Clamp((x-a)/(b-a),0,1);return t*t*(3-2*t);}
  static double Skin(double r,double g,double b){
   double cb=.5-.168736*r-.331264*g+.5*b,cr=.5+.5*r-.418688*g-.081312*b;
   return Ramp(.25,.32,cb)*(1-Ramp(.53,.60,cb))*Ramp(.50,.55,cr)*(1-Ramp(.78,.86,cr));
  }
  static double Ellipse(RectangleF box,double x,double y){
   if(box.Width<=0||box.Height<=0)return 0;
   double dx=(x-box.X)*2/box.Width-1,dy=(y-box.Y)*2/box.Height-1;
   return 1-Ramp(.72,1,dx*dx+dy*dy);
  }
  static double Tone(double value,double amount){
   double x=value*4;
   int index=Math.Min(3,(int)x);
   double a=index==0?0:index==1?.075:index==2?.10:.055;
   double b=index==0?.075:index==1?.10:index==2?.055:0;
   return EditDocument.Clamp(value+amount*(a+(x-index)*(b-a)),0,1);
  }
  internal static unsafe Bitmap Apply(Bitmap input,double smooth,double white,CameraBeautyRegion[] regions,CancellationToken token){
   if(smooth<=0&&white<=0||regions==null||regions.Length==0)return null;
   var output=(Bitmap)input.Clone();
   try{
    var rect=new Rectangle(0,0,input.Width,input.Height);
    var src=input.LockBits(rect,ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
    try{
     var dst=output.LockBits(rect,ImageLockMode.ReadWrite,PixelFormat.Format32bppArgb);
     try{
      int left=Math.Max(0,(int)Math.Floor(regions.Min(r=>r.Bounds.Left)*input.Width)),
       right=Math.Min(input.Width,(int)Math.Ceiling(regions.Max(r=>r.Bounds.Right)*input.Width)),
       top=Math.Max(0,(int)Math.Floor(regions.Min(r=>r.Bounds.Top)*input.Height)),
       bottom=Math.Min(input.Height,(int)Math.Ceiling(regions.Max(r=>r.Bounds.Bottom)*input.Height));
      int radius=Math.Max(1,(int)Math.Round(Math.Min(input.Width,input.Height)/210.0));
      for(int y=top;y<bottom;y++){
       token.ThrowIfCancellationRequested();
       byte* row=(byte*)src.Scan0+y*src.Stride,write=(byte*)dst.Scan0+y*dst.Stride;
       for(int x=left;x<right;x++){
        double fx=(x+.5)/input.Width,fy=(y+.5)/input.Height,mask=0;
        foreach(var face in regions){
         double w=Ellipse(face.Bounds,fx,fy)*face.Opacity;
         if(w<=0)continue;
         if(face.Protected!=null)foreach(var feature in face.Protected)w*=1-Ellipse(feature,fx,fy);
         if(w>mask)mask=w;
        }
        if(mask<=0)continue;
        int index=x*4;double blue=row[index]/255d,green=row[index+1]/255d,red=row[index+2]/255d;
        double alpha=mask*Skin(red,green,blue);if(alpha<=.0001)continue;
        double b=blue,g=green,r=red;
        if(smooth>0){
         double sb=blue,sg=green,sr=red,sum=1;
         for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++){
          if(dx==0&&dy==0)continue;
          int px=Math.Max(0,Math.Min(input.Width-1,x+dx*radius)),py=Math.Max(0,Math.Min(input.Height-1,y+dy*radius));
          byte* v=(byte*)src.Scan0+py*src.Stride+px*4;
          double pb=v[0]/255d,pg=v[1]/255d,pr=v[2]/255d,delta=(Math.Abs(pr-red)+Math.Abs(pg-green)+Math.Abs(pb-blue))/3;
          double weight=(1-Ramp(.015,.08+.14*smooth,delta))/(dx!=0&&dy!=0?2:1);
          sb+=pb*weight;sg+=pg*weight;sr+=pr*weight;sum+=weight;
         }
         double strength=.85*smooth;b+=(sb/sum-b)*strength;g+=(sg/sum-g)*strength;r+=(sr/sum-r)*strength;
        }
        write[index]=(byte)Math.Round(255*(blue+(Tone(b,white)-blue)*alpha));
        write[index+1]=(byte)Math.Round(255*(green+(Tone(g,white)-green)*alpha));
        write[index+2]=(byte)Math.Round(255*(red+(Tone(r,white)-red)*alpha));
       }
      }
     }finally{output.UnlockBits(dst);}
    }finally{input.UnlockBits(src);}
    return output;
   }catch{output.Dispose();throw;}
  }
 }
}
