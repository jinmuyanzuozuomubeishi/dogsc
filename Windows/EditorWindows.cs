using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DogSC.Windows;
using D=System.Drawing;
using Path=System.IO.Path;

namespace DogSC.Replica {
 public partial class ExportWindow:Window {
  EditDocument doc;StackPanel panel;TextBlock summary,status;ProgressBar progress;Button start,cancel;
  int outputHeight=1080,outputFps=30;CancellationTokenSource cancellation;bool done,closeAfterCancel,audioOnly;TextBox fileName;string outputFolder,completedOutput;
  readonly double exportStart;readonly double? exportEnd;
  double ExportLength{get{return (exportEnd??doc.Length)-exportStart;}}
  public ExportWindow(Studio studio,EditDocument document,ImageSource preview,double from=0,double? to=null){
   exportStart=from;exportEnd=to;InitializeExportSurface(studio,document,preview);
  }
  void bump(Panel p,string selected){SelectExportChoice(p,selected);}
  void UpdateSummary(){UpdateExportSummary();}
  void CancelOrOpen(){if(cancellation!=null){cancellation.Cancel();status.Text="正在取消…";cancel.IsEnabled=false;}else if(done)Process.Start("explorer.exe","/select,"+Media.Q(completedOutput));else Close();}
  internal void ExportAudioFile(string output,CancellationToken token){
   token.ThrowIfCancellationRequested();
   doc.RequireRelinkedMedia();
   string pending=output+"."+Guid.NewGuid().ToString("N")+".pending.m4a";
   try{
    ProjectAudio.Render(doc,pending,token,exportStart,exportEnd);
    token.ThrowIfCancellationRequested();
    File.Move(pending,output);
   }finally{if(File.Exists(pending))File.Delete(pending);}
  }
  internal async Task VerifyAudioExport(string folder){
   outputFolder=folder;
   fileName.Text="ui-audio-"+Guid.NewGuid().ToString("N");
   var choice=UI.Descendants<Button>(panel).Single(b=>Equals(b.Tag,"仅音频"));
   if(!choice.IsEnabled)throw new Exception("Audio export was unavailable for a project with sound.");
   choice.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   if(extensionLabel.Text!=".m4a"||videoExportOptions.Visibility!=Visibility.Collapsed)
    throw new Exception("Audio export did not update the format controls.");
   var originalDoc=doc;
   try{
    doc=StudioMedia.Import(originalDoc.Source);
    doc.Audio=false;
    doc.Cuts=new List<Cut>{new Cut {Black=true,End=3600}};
    string stem=fileName.Text;
    start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    bool started=false;
    for(int attempt=0;attempt<200&&cancellation!=null&&!started;attempt++){
     started=Directory.EnumerateFiles(folder,stem+".m4a.*.pending.m4a").Any();
     if(!started)await Task.Delay(20);
    }
    if(!started||cancellation==null)throw new Exception("The long audio export completed before cancellation could be tested.");
    cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    for(int attempt=0;attempt<200&&cancellation!=null;attempt++)await Task.Delay(20);
    if(cancellation!=null||done||!start.IsEnabled||!panel.IsEnabled||!status.Text.StartsWith("已取消",StringComparison.Ordinal)||
       Directory.EnumerateFiles(folder,stem+".m4a*").Any())
     throw new Exception("Audio export cancellation did not restore controls or remove partial output.");
   }finally{doc=originalDoc;}
   start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
   for(int attempt=0;attempt<100&&!done;attempt++)await Task.Delay(100);
   if(!done||!completedOutput.EndsWith(".m4a",StringComparison.OrdinalIgnoreCase)||
      Math.Abs(ProjectAudio.ProbeAudio(completedOutput)-doc.Length)>.08)
    throw new Exception("Audio export did not produce a timeline-length M4A.");
   using(var probe=Media.Start("ffprobe","-v error -select_streams v:0 -show_entries stream=index -of csv=p=0 "+
    Media.Q(completedOutput),true)){
    var errors=probe.StandardError.ReadToEndAsync();
    string video=probe.StandardOutput.ReadToEnd();
    probe.WaitForExit();
    if(probe.ExitCode!=0||video.Trim().Length!=0)throw new Exception("Audio export contains a video stream. "+await errors);
   }
  }
  async void BeginExport(){if(done){Close();return;}if(cancellation!=null)return;string name=fileName.Text.Trim();if(string.IsNullOrWhiteSpace(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0||name.EndsWith(".")||name.EndsWith(" ")){AppDialogs.Notice(this,"文件名不可用","请输入有效的文件名，不要使用 \\ / : * ? \" < > | 等字符。");fileName.Focus();return;}string extension=audioOnly?".m4a":".mp4";if(!name.EndsWith(extension,StringComparison.OrdinalIgnoreCase))name+=extension;string output=Path.Combine(outputFolder,name);if(File.Exists(output)){AppDialogs.Notice(this,"文件已存在","请选择新文件名，以保留已有作品。");fileName.Focus();fileName.SelectAll();return;}
   cancellation=new CancellationTokenSource();progress.Visibility=Visibility.Visible;start.IsEnabled=false;panel.IsEnabled=false;cancel.Content="取消导出";var watch=Stopwatch.StartNew();
   try{if(audioOnly){progress.IsIndeterminate=true;status.Text="正在导出音频…";await Task.Run(()=>ExportAudioFile(output,cancellation.Token));progress.IsIndeterminate=false;}else await Task.Run(()=>StudioRenderer.Export(doc,output,outputHeight,outputFps,(fraction,stage)=>Dispatcher.BeginInvoke(new Action(()=>{if(cancellation==null||cancellation.IsCancellationRequested)return;progress.Value=fraction*100;status.Text=stage+" · "+(fraction*100).ToString("0")+"% · 已用 "+UI.Time(watch.Elapsed.TotalSeconds);})),cancellation.Token,rangeStart:exportStart,rangeEnd:exportEnd));done=true;completedOutput=output;status.Text="已导出到 "+output;start.Content="完成";cancel.Content="打开文件夹";progress.Value=100;}
   catch(OperationCanceledException){progress.Visibility=Visibility.Collapsed;status.Text="已取消；项目和原始素材已保留。";cancel.Content="取消";}
   catch(Exception ex){progress.Visibility=Visibility.Collapsed;status.Text="导出失败";cancel.Content="取消";AppDialogs.Notice(this,"导出失败",ex.Message);}
   finally{progress.IsIndeterminate=false;cancellation.Dispose();cancellation=null;start.IsEnabled=true;panel.IsEnabled=true;cancel.IsEnabled=true;if(closeAfterCancel)Close();}
  }
 }
 class WindowSource {public IntPtr Handle;public string Title;public override string ToString(){return Title;}}
 public partial class RecorderWindow:Window {
  [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr window,uint affinity);
  delegate bool EnumProc(IntPtr hwnd,IntPtr state);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr state);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd,StringBuilder text,int count);
  [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd,out RECT rect);
  [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref Native.Point point);
  [StructLayout(LayoutKind.Sequential)] struct RECT{public int Left,Top,Right,Bottom;}
  Studio studio;StackPanel options;ComboBox sources,frameRates;TextBlock state;Button start,mic,cameraButton,memoButton;readonly DispatcherTimer timer=new DispatcherTimer();
  static readonly string ratePreference=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","recording-fps.txt");bool testingCapture;
  int CaptureRate {get{return (int)frameRates.SelectedItem;}}
  static int PreferredRate(){int rate;try{if(int.TryParse(File.ReadAllText(ratePreference),out rate)&&new[]{30,60,90}.Contains(rate))return rate;}catch{}return 60;}
  string mode="显示器",microphone,cameraDevice;D.Rectangle area;Process capture;CaptureSession captureSession;Stopwatch watch=new Stopwatch();double lastStatus;List<PointerSample> points=new List<PointerSample>();bool busy;string sourcePath;IntPtr target;
  Task stopTask;Exception recordingFailure;
  static readonly string cameraBeautyPreference=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","recording-camera-beauty.json");
  CameraBeautyProfile recordingBeauty=CameraBeautyProfile.Read(cameraBeautyPreference);
  Task cameraPreviewFinished=Task.FromResult(0);
  RecordingCameraLiveView liveCamera;
  void BeginLiveCamera(){
   if(testingCapture||mode!=CameraOnlyMode&&!recordingBeauty.ShowDuringRecording||captureSession==null||captureSession.CameraDrain==null)return;
   EndLiveCamera();
   var preview=new RecordingCameraLiveView(this,captureSession,recordingBeauty,mode==CameraOnlyMode);
   liveCamera=preview;
   preview.Closed+=(s,e)=>{if(Object.ReferenceEquals(liveCamera,preview))liveCamera=null;};
   preview.Show();
  }
  void EndLiveCamera(){if(liveCamera!=null){liveCamera.Close();liveCamera=null;}}
  string SelectedCameraInput(){
   return SyntheticCameraInput??(cameraDevice==null?null:"-thread_queue_size 16 -f dshow -i "+Media.Q("video="+cameraDevice));
  }
  void OpenRecordingCameraLook(){
   string input=SelectedCameraInput();
   if(busy||take!=null||input==null)return;
   var look=new RecordingCameraLook(this,input,recordingBeauty);
   look.ShowDialog();
   cameraPreviewFinished=look.PreviewFinished;
   if(!look.Confirmed)return;
   recordingBeauty=look.Profile;
   if(!testingCapture)try{recordingBeauty.Save(cameraBeautyPreference);}catch{state.Text="美颜已应用，但未能保存偏好。";}
  }
  public bool IsRecording{get{return take!=null||busy;}}
  public RecorderWindow(Studio host){InitializeRecorderSurface(host);}
  readonly List<double> recordingMarkers=new List<double>();
  Button markerButton;
  int segmentMarkerStart;
  HwndSource markerShortcutSource;
  [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterHotKey(IntPtr window,int id,uint modifiers,uint key);
  [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr window,int id);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
  const int MarkerShortcutId=912;
  byte markerShortcutModifier;
  int markerShortcutError;
  void UpdateMarkerShortcut(bool active){
   if(!active){
    if(markerShortcutSource!=null){
     UnregisterHotKey(markerShortcutSource.Handle,MarkerShortcutId);
     markerShortcutSource.RemoveHook(OnMarkerShortcut);
     markerShortcutSource=null;
    }
    return;
   }
   if(markerShortcutSource!=null)return;
   var source=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
   if(source!=null){
    foreach(var variant in new[]{new {Flags=0x4003u,Key=(byte)0x12,Label="Ctrl+Alt+M"},
     new {Flags=0x4006u,Key=(byte)0x10,Label="Ctrl+Shift+M"}}){
     if(!RegisterHotKey(source.Handle,MarkerShortcutId,variant.Flags,0x4D)){
      markerShortcutError=Marshal.GetLastWin32Error();
      continue;
     }
     markerShortcutSource=source;
     markerShortcutModifier=variant.Key;
     source.AddHook(OnMarkerShortcut);
     markerButton.ToolTip="添加录制标记（"+variant.Label+"）";
     return;
    }
   }
   markerButton.ToolTip="添加录制标记（快捷键不可用）";
  }
  IntPtr OnMarkerShortcut(IntPtr window,int message,IntPtr wParam,IntPtr lParam,ref bool handled){
   if(message==0x0312&&wParam.ToInt32()==MarkerShortcutId){MarkRecording();handled=true;}
   return IntPtr.Zero;
  }
  void MarkRecording(){
   if(busy||take==null||take.IsPaused)return;
   double time=take.Seconds;
   recordingMarkers.Add(time);
   markerButton.Content="标记 "+recordingMarkers.Count;
   markerButton.ToolTip="已标记 "+UI.Time(time);
  }
  void UpdateMemoButton(){memoButton.Background=UI.Brush(studio.Memo.Visible?"#D6F2E6":"#FFFFFF");memoButton.ToolTip=studio.Memo.Visible?"收起备忘录":"打开备忘录";}
  string RecordFolder(){string path=Updates.RecordingFolder;Directory.CreateDirectory(path);return path;}
  const string DeviceMode="设备";
  const string CameraOnlyMode="仅摄像头";
  bool DeviceBackedMode {get{return mode==DeviceMode||mode==CameraOnlyMode;}}
  string activeDeviceInput;
  int modeRequest;
  async void PopulateCaptureDevices(int ticket){
   state.Text="正在查找 DirectShow 采集设备…";
   start.IsEnabled=false;
   try{
    var devices=await Task.Run(()=>CaptureDevices("video"));
    if(ticket!=modeRequest||!DeviceBackedMode||busy||take!=null)return;
    foreach(var device in devices)sources.Items.Add(device);
    if(sources.Items.Count!=0)sources.SelectedIndex=0;
    state.Text=devices.Length==0?"未找到 DirectShow 采集设备。":"选择设备，按 1280 × 720 保留比例录制。";
   }catch(Exception error){if(ticket==modeRequest)state.Text=error.Message;}
   finally{if(ticket==modeRequest&&!busy)start.IsEnabled=true;}
  }
  static string[] CaptureDevices(string kind){
   using(var process=Media.Start("ffmpeg","-hide_banner -list_devices true -f dshow -i dummy",false)){
    var listing=process.StandardError.ReadToEnd();process.WaitForExit();
    var found=new List<string>();
    foreach(string line in listing.Split('\n')){
     if(!line.TrimEnd().EndsWith("("+kind+")",StringComparison.Ordinal))continue;
     int begin=line.IndexOf('"'),end=line.LastIndexOf('"');
     if(begin<0||end<=begin)continue;
     found.Add(line.Substring(begin+1,end-begin-1));
    }
    return found.Distinct(StringComparer.Ordinal).ToArray();
   }
  }
  void SelectMode(string name){int ticket=++modeRequest;int previous=Math.Max(0,sources.SelectedIndex);mode=name;sources.Items.Clear();sources.DisplayMemberPath="";target=IntPtr.Zero;
   if(DeviceBackedMode){UpdateRecordingModes();PopulateCaptureDevices(ticket);return;}
   if(!busy)start.IsEnabled=true;
   if(name=="窗口"){EnumWindows((handle,state)=>{if(!IsWindowVisible(handle))return true;var text=new StringBuilder(512);GetWindowText(handle,text,512);string title=text.ToString();if(!string.IsNullOrWhiteSpace(title)&&!title.StartsWith("DogSC"))sources.Items.Add(new WindowSource {Handle=handle,Title=title});return true;},IntPtr.Zero);}
   else {foreach(var screen in System.Windows.Forms.Screen.AllScreens)sources.Items.Add(screen.DeviceName+" · "+screen.Bounds.Width+" × "+screen.Bounds.Height);}
   if(sources.Items.Count>0)sources.SelectedIndex=Math.Min(previous,sources.Items.Count-1);if(name=="区域"){studio.Memo.SuspendSelection();Hide();try{using(var selection=new RegionSelector(System.Windows.Forms.Screen.AllScreens[Math.Min(previous,System.Windows.Forms.Screen.AllScreens.Length-1)].Bounds)){if(selection.ShowDialog()==System.Windows.Forms.DialogResult.OK){area=selection.Selection;state.Text="录制区域 "+area.Width+" × "+area.Height;}else mode="显示器";}}finally{Show();studio.Memo.ResumeSelection(this);}}UpdateRecordingModes();
  }
  string SyntheticCameraInput;
  bool recordSystemAudio;
  bool recordWindowAudio;

  void ChooseSystemAudio(Button button){
   var menu=UI.PopupMenu(this,button);
   Action<string,bool,bool,bool> add=(label,enabled,selected,windowOnly)=>{
    var item=new MenuItem {Header=label,IsEnabled=enabled,IsCheckable=true,
     IsChecked=recordSystemAudio==selected&&(!selected||recordWindowAudio==windowOnly)};
    item.Click+=(s,e)=>{
     recordSystemAudio=selected;recordWindowAudio=windowOnly;
     UI.Orb(button,"sound",selected);button.ToolTip=label;
    };
    menu.Items.Add(item);
   };
   add("关闭系统声音",true,false,false);
   add("全部系统声音（默认播放设备）",true,true,false);
   add("所选窗口 App",mode=="窗口"&&sources.SelectedItem is WindowSource&&SystemAudioCapture.SupportsProcessLoopback,true,true);
   menu.PlacementTarget=button;
   menu.IsOpen=true;
  }
  void Microphone(){ChooseCaptureDevice(false);}
  async void ChooseCaptureDevice(bool video){
   string label=video?"摄像头":"麦克风",kind=video?"video":"audio",icon=video?"camera":"mic";
   var button=video?cameraButton:mic;
   state.Text="正在查找"+label+"…";
   try{
    string listing=await Task.Run(()=>{
     using(var p=Media.Start("ffmpeg","-hide_banner -list_devices true -f dshow -i dummy",false)){
      var result=p.StandardError.ReadToEnd();p.WaitForExit();return result;
     }
    });
    if(busy||take!=null)return;
    var menu=UI.PopupMenu(this,button);
    string selected=video?cameraDevice:microphone;
    Action<string,string> add=(labelText,name)=>{
     var item=new MenuItem {Header=labelText,IsCheckable=true,IsChecked=selected==name};
     item.Click+=(s,e)=>{
      if(video)cameraDevice=name;else microphone=name;
      UI.Orb(button,icon,name!=null);button.ToolTip=name??label+"已关闭";
     };
     menu.Items.Add(item);
    };
    add("关闭"+label,null);
    foreach(string line in listing.Split('\n')){
     if(!line.TrimEnd().EndsWith("("+kind+")",StringComparison.Ordinal))continue;
     int begin=line.IndexOf('"'),end=line.LastIndexOf('"');
     if(begin<0||end<=begin)continue;
     string name=line.Substring(begin+1,end-begin-1);
     add(name,name);
    }
    state.Text=menu.Items.Count==1?"未找到可用的 DirectShow "+label+"。":"请选择"+label;
    if(video&&selected!=null){
     menu.Items.Add(new Separator());
     var look=new MenuItem{Header="摄像头预览与美颜"};
     look.Click+=(s,e)=>OpenRecordingCameraLook();menu.Items.Add(look);
    }
    menu.PlacementTarget=button;menu.IsOpen=true;
   }catch(Exception ex){state.Text=ex.Message;}
  }
  Action<byte[],int> PrompterSpeechForSegment(){
   return testingCapture||mode!=CameraOnlyMode||studio.Memo.Panel==null?null:studio.Memo.Panel.BeginPrompterSpeech(microphone!=null);
  }
  async void ToggleRecording(){if(busy)return;if(take!=null){await Stop();return;}busy=true;start.IsEnabled=false;options.IsEnabled=false;sources.IsEnabled=false;frameRates.IsEnabled=false;
   try{
    await cameraPreviewFinished;
    recordingFailure=null;stopTask=null;Media.Tool("ffmpeg");Media.Tool("ffprobe");string input="desktop";
    activeDeviceInput=null;
    if(DeviceBackedMode){
     string device=sources.SelectedItem as string;
     if(String.IsNullOrWhiteSpace(device))throw new InvalidOperationException("请先选择采集设备。");
     if(mode!=CameraOnlyMode&&device==cameraDevice)throw new InvalidOperationException("录制设备与摄像头不能占用同一设备。");
     target=IntPtr.Zero;area=new D.Rectangle(0,0,1280,720);
     activeDeviceInput="-thread_queue_size 16 -f dshow -i "+Media.Q("video="+device);
    }else if(mode=="窗口"){var window=sources.SelectedItem as WindowSource;if(window==null)throw new Exception("请选择一个窗口。");target=window.Handle;RECT r;if(!GetClientRect(target,out r))throw new Exception("选定窗口已关闭。");Native.Point p=new Native.Point();ClientToScreen(target,ref p);area=new D.Rectangle(p.X,p.Y,r.Right-r.Left,r.Bottom-r.Top);input="hwnd="+target.ToInt64();}
    else if(mode!="区域")area=System.Windows.Forms.Screen.AllScreens[Math.Max(0,sources.SelectedIndex)].Bounds;
    area.Width-=area.Width%2;area.Height-=area.Height%2;if(area.Width<16||area.Height<16)throw new Exception("录制范围过小。");
    uint audioProcessId=0;
    bool useSystemAudio=recordSystemAudio&&mode!=CameraOnlyMode;
    if(useSystemAudio&&recordWindowAudio&&(mode!="窗口"||RecordingTake.GetWindowThreadProcessId(target,out audioProcessId)==0||audioProcessId==0))
     throw new InvalidOperationException("请先选择录制窗口，或更改系统声音范围。");
    var folder=Path.Combine(RecordFolder(),DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6));Directory.CreateDirectory(folder);sourcePath=Path.Combine(folder,"source.mp4");points=new List<PointerSample>();recordingMarkers.Clear();markerButton.Content="标记";
    await studio.SuspendForRecording();var warmup=CaptureEngine.Prewarm();Owner=null;studio.Window.Hide();for(int seconds=3;seconds>0;seconds--){state.Text=seconds+" 秒后开始录制";await Task.Delay(1000);}await warmup;
    studio.Memo.BeginCapture();take=new RecordingTake(target,area,CaptureRate,microphone,sourcePath,mode==CameraOnlyMode?null:SelectedCameraInput(),useSystemAudio,audioProcessId,mode==CameraOnlyMode||recordingBeauty.ShowDuringRecording,activeDeviceInput);await take.Resume(message=>state.Text=message,PrompterSpeechForSegment());timer.Interval=TimeSpan.FromMilliseconds(1000.0/Math.Min(60,CaptureRate));BeginSegment();state.ToolTip=take.Backend;start.Content=UI.IconLabel("stop","停止录制",12);start.Background=UI.Brush("#DE5E57");
   }catch(Exception ex){recordingFailure=ex;StopPointerSampling();if(take!=null)take.Dispose();take=null;capture=null;captureSession=null;studio.ResumeAfterRecording();studio.Window.Show();Owner=studio.Window;studio.Memo.EndCapture(this);state.Text="录制未启动";if(!testingCapture)AppDialogs.Notice(this,"录制启动失败",ex.Message);options.IsEnabled=true;sources.IsEnabled=true;frameRates.IsEnabled=true;}finally{busy=false;start.IsEnabled=true;UpdatePauseButton();}
  }
  async void Sample(){if(capture==null)return;if(capture.HasExited){await Stop();return;}
   CheckPointerSampling();
   if(take.Seconds-lastStatus>=.25){lastStatus=take.Seconds;state.Text="●  "+UI.Time(lastStatus)+" · "+CaptureRate+" FPS · "+(captureSession.HardwareEncoding?"显卡编码":"CPU 编码");}
  }
  public async Task VerifyCapture(int rate=60,bool verifyCamera=false,bool verifySound=false,bool verifyWindowAudio=false,bool verifyIsolation=false,bool verifyMarkers=false,bool verifyLivePreview=false){testingCapture=true;recordingBeauty.ShowDuringRecording=verifyLivePreview;recordSystemAudio=verifySound;recordWindowAudio=verifyWindowAudio;if(verifyCamera)SyntheticCameraInput="-re -f lavfi -i color=c=red:s=640x360:r=30";frameRates.SelectedItem=rate;
   var surface=new Window {Title="Windows Capture Verification",Width=440,Height=280,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=UI.Brush("#CDE9E1"),Topmost=true,Content=new TextBlock {Text="DogSC Windows\n录屏接口测试",FontSize=26,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=UI.Brush("#286054")}};
   var animation=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(16)};int animationFrame=0;animation.Tick+=(s,e)=>((TextBlock)surface.Content).Text="DogSC Windows\n录屏接口测试 "+animationFrame++;
   System.Media.SoundPlayer testTone=null;
   string testWave=null;
   try{
    if(verifyWindowAudio||verifyIsolation){
     testWave=Path.Combine(Media.Root,"bin","test-tone-"+Guid.NewGuid().ToString("N")+".wav");
     await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i sine=frequency=733:sample_rate=44100:duration=1 "+
      "-af volume=0.24 -c:a pcm_s16le "+Media.Q(testWave),CancellationToken.None));
     testTone=new System.Media.SoundPlayer(testWave);
     testTone.PlayLooping();
    }
    surface.Show();animation.Start();Show();SelectMode("窗口");var option=sources.Items.Cast<WindowSource>().FirstOrDefault(w=>w.Title==surface.Title);if(option==null)throw new Exception("未找到测试窗口");sources.SelectedItem=option;ToggleRecording();var deadline=Stopwatch.StartNew();while((capture==null||busy)&&recordingFailure==null&&deadline.Elapsed.TotalSeconds<45)await Task.Delay(100);if(recordingFailure!=null)throw recordingFailure;if(capture==null||busy)throw new Exception("未能启动窗口录制");if(frameRates.IsEnabled)throw new Exception("录制过程中允许更改帧率");if(!IsVisible||studio.Window.IsVisible)throw new Exception("录制浮条被隐藏，或编辑器未收起");await Task.Delay(1200);
    if(verifyLivePreview)VerifyLivePreviewFrame();
    if(verifyMarkers)markerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(verifyCamera||verifySound||verifyMarkers){
     await ChangePause();
     if(verifyMarkers)markerButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
     await Task.Delay(400);await ChangePause();await Task.Delay(800);
     if(verifyLivePreview)VerifyLivePreviewFrame();
    }
    if(verifyMarkers)await VerifyMarkerShortcut(surface);
    await Stop();if(recordingFailure!=null)throw recordingFailure;if(!File.Exists(sourcePath))throw new Exception("窗口录制素材不存在");if(!studio.Window.IsVisible)throw new Exception("录制完成后编辑器没有恢复");var imported=StudioMedia.Import(sourcePath);if(imported.Duration<.5||Math.Abs(imported.FrameRate-rate)>.1)throw new Exception("窗口录制帧率不符合选择："+imported.FrameRate+" / "+rate);
    if(verifyMarkers){
     var marks=studio.Doc.RecordingMarkers;
     if(marks.Count!=2||marks[0]<.5||marks[1]<=marks[0]||marks[1]>=studio.Doc.Length)
      throw new Exception("Recorded marks did not survive pause and project reload.");
     var draft=EditDocument.Deserialize(studio.Doc.Serialize());
     draft.Cuts=new List<Cut>{new Cut {Start=marks[0]+.01,End=draft.Duration,Speed=2}};
     if(Math.Abs(draft.TimelineMarkers().Single()-(marks[1]-marks[0]-.01)/2)>1e-8)
      throw new Exception("Recorded marks did not follow trim and speed.");
    }
    if(verifySound){
     var audio=studio.Doc.AudioClips.Single();
     if(audio.Duration<1.5||Math.Abs(audio.Duration-studio.Doc.Length)>.12)throw new Exception("System audio length differs from screen recording.");
     if(verifyWindowAudio||verifyIsolation){
      string pcm=Path.Combine(Path.GetDirectoryName(sourcePath),"test-tone.pcm");
      await Task.Run(()=>StudioMedia.Run("-v error -n -ss 0.25 -i "+Media.Q(audio.Path)+" -t 0.5 -ac 1 -ar 48000 -f s16le "+Media.Q(pcm),CancellationToken.None));
      byte[] signal=File.ReadAllBytes(pcm);
      if(signal.Length<45000||ToneAmplitude(signal,733)<100)
       throw new Exception("Recording is missing the expected 733 Hz tone.");
      if(verifyIsolation){
       double external=ToneAmplitude(signal,997);
       if(verifyWindowAudio?external>25:external<100)
        throw new Exception("Unexpected 997 Hz tone amplitude for the selected scope: "+external);
      }
     }
    }
    if(verifyCamera){
     var camera=studio.Doc.VideoClips.Single(c=>c.IsCamera);
     if(camera.Duration<1.5||Math.Abs(camera.Duration-studio.Doc.Length)>.12)throw new Exception("Camera track duration differs from screen recording.");
     using(var data=new MemoryStream(StudioMedia.Frame(camera.Path,camera.Duration-.2,160)))
     using(var frame=new D.Bitmap(data)){var pixel=frame.GetPixel(5,5);if(pixel.R<200||pixel.G>30)throw new Exception("Camera track did not retain the synthetic input.");}
    }
   }
   finally{if(testTone!=null){testTone.Stop();testTone.Dispose();}if(testWave!=null)File.Delete(testWave);animation.Stop();surface.Close();}
  }
  void VerifyLivePreviewFrame(){
   var bytes=new byte[CaptureSession.PreviewBytes];int serial=0;
   if(captureSession==null||captureSession.CameraDrain==null||!captureSession.CopyPreview(bytes,ref serial)||
    bytes[2]<200||bytes[0]>40||bytes[1]>40)
    throw new InvalidOperationException("The recording camera preview did not receive the synthetic red frame.");
  }
  static double ToneAmplitude(byte[] signal,int frequency){
   double cosine=0,sine=0;
   int count=signal.Length/2;
   for(int i=0;i<count;i++){
    double sample=BitConverter.ToInt16(signal,2*i),phase=2*Math.PI*frequency*i/48000;
    cosine+=sample*Math.Cos(phase);sine+=sample*Math.Sin(phase);
   }
   return Math.Sqrt(cosine*cosine+sine*sine)/count;
  }
  async Task VerifyMarkerShortcut(Window otherWindow){
   if(markerShortcutSource==null)throw new Exception("Windows did not register the recorder shortcut. Win32 error: "+markerShortcutError);
   otherWindow.Activate();
   await Task.Delay(100);
   IntPtr foreground=GetForegroundWindow();
   if(foreground==IntPtr.Zero||foreground==new WindowInteropHelper(this).Handle)
    throw new Exception("Could not move focus away from the recorder for the shortcut test.");
   byte[] keys={0x11,markerShortcutModifier,0x4D};
   foreach(byte key in keys)keybd_event(key,0,0,UIntPtr.Zero);
   foreach(byte key in keys.Reverse())keybd_event(key,0,2,UIntPtr.Zero);
   for(int attempt=0;attempt<10&&recordingMarkers.Count<2;attempt++)await Task.Delay(50);
   if(recordingMarkers.Count!=2)throw new Exception("The recorder did not receive the global marker shortcut.");
  }
  Task Stop(){if(stopTask!=null)return stopTask;if(take==null||busy)return Task.FromResult(false);stopTask=StopCore();return stopTask;}
  async Task StopCore(){var stoppedTake=take;busy=true;EndLiveCamera();timer.Stop();StopPointerSampling();start.IsEnabled=false;UpdatePauseButton();state.Text="正在保存素材…";
   try{bool active=!take.IsPaused;await take.Finish();if(active)CommitPointerSegment();capture=null;captureSession=null;take=null;studio.ResumeAfterRecording(false);studio.Memo.EndCapture(this);Hide();studio.Window.Show();studio.Window.Activate();await studio.Recorded(sourcePath,points,stoppedTake.CameraPath,stoppedTake.SystemAudioPath,recordingMarkers,recordingBeauty,mode==CameraOnlyMode?"cameraOnly":mode==DeviceMode?"device":mode=="窗口"?"window":mode=="区域"?"region":"display");busy=false;Close();}
   catch(Exception ex){recordingFailure=ex;capture=null;captureSession=null;take=null;studio.Memo.EndCapture(this);state.Text="保存失败 · 素材和诊断已保留";state.ToolTip=Path.GetDirectoryName(sourcePath);File.WriteAllText(Path.Combine(Path.GetDirectoryName(sourcePath),"capture-save-error.txt"),ex.ToString());if(!testingCapture)AppDialogs.Notice(this,"保存录制失败",ex.Message+"\n素材目录："+Path.GetDirectoryName(sourcePath));options.IsEnabled=true;sources.IsEnabled=true;frameRates.IsEnabled=true;start.Content=UI.IconLabel("record","开始录制",12);start.Background=UI.Brush("#343638");}
   finally{stoppedTake.Dispose();studio.ResumeAfterRecording();if(!studio.Window.IsVisible)studio.Window.Show();busy=false;start.IsEnabled=true;UpdatePauseButton();}
  }
 }
 static class ReplicaProgram {
  [STAThread] public static void Main(string[] args){
   if(args.Contains("--timeline-attributes-test")){Studio.RunTimelineAttributesTest();return;}
   if(args.Length>0&&args[0]=="--mac-motion-duration-import-test"){
    try{Studio.RunMacMotionDurationImportTest();Console.WriteLine("PASS: Mac motion duration import, ripple, and reopen");}
    catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
    return;
   }
   if(args.Length>0&&args[0]=="--mac-crop-scope-test"){
    if(args.Length!=3){Environment.ExitCode=2;return;}
    try{Studio.RunMacCropScopeTest(args[1],args[2]);Console.WriteLine("PASS: Mac recording crop inheritance, edit, reset and reopen");}
    catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
    return;
   }
   if(args.Length>0&&args[0]=="--detached-edited-transfer-test"){
    try{Studio.RunEditedDetachedTransferTest();}catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=1;}
    return;
   }
   if(args.Length>0&&args[0]=="--mac-interop-sample"){
    if(args.Length!=3){Environment.ExitCode=2;return;}
    Studio.RunMacInteropSample(args[1],args[2]);return;
   }
   try{Native.SetProcessDPIAware();if(args.Contains("--motion-stability-test")){MotionStabilityTests.Run();return;}if(args.Contains("--export-correctness-test")){ExportCorrectnessTests.Run();return;}if(args.Contains("--export-performance-test")){ExportPerformanceTests.Run(args.Contains("--no-shadow"));return;}if(args.Contains("--update-test")){UpdateTests.Run();return;}if(args.Contains("--mac-project-audio-test")){Studio.RunMacProjectAudioTest();return;}if(args.Contains("--mac-project-export-test")){Studio.RunMacProjectExportTest();return;}if(args.Contains("--mac-project-opening-test")){Studio.RunMacProjectOpeningTest();return;}if(args.Contains("--mac-inserted-opening-test")){Studio.RunMacInsertedOpeningTest();return;}if(args.Contains("--mac-inserted-framing-test")){Studio.RunMacInsertedFramingTest();return;}if(args.Contains("--mac-flat-html-test")){Studio.RunMacFlatHtmlTest();return;}if(args.Contains("--mac-video-transfer-aspect-test")){Studio.RunMacVideoTransferAspectTest();return;}if(args.Contains("--mac-mcp-media-decoration-test")){Studio.RunMacMcpMediaDecorationTest();return;}if(args.Contains("--mac-mcp-media-aspect-test")){Studio.RunMacMcpMediaAspectTest();return;}if(args.Contains("--mac-mcp-insert-crop-test")){Studio.RunMacMcpInsertCropTest();return;}if(args.Contains("--motion-element-background-test")){Studio.RunMotionElementCanvasTest(backgroundStyle:true);return;}if(args.Contains("--motion-element-image-test")){Studio.RunMotionElementCanvasTest(imageStyle:true);return;}if(args.Contains("--motion-element-quick-text-test")){Studio.RunMotionElementCanvasTest(quickText:true);return;}if(args.Contains("--motion-element-shape-test")){Studio.RunMotionElementCanvasTest(shapeStyle:true);return;}if(args.Contains("--motion-element-text-test")){Studio.RunMotionElementCanvasTest(textStyle:true);return;}if(args.Contains("--motion-element-marquee-test")){Studio.RunMotionElementCanvasTest(false,false,false,true,false,true);return;}if(args.Contains("--motion-element-multi-test")){Studio.RunMotionElementCanvasTest(false,false,false,true,true);return;}if(args.Contains("--motion-element-pick-test")){Studio.RunMotionElementCanvasTest(false,false,false,true);return;}if(args.Contains("--motion-element-keys-test")){Studio.RunMotionElementCanvasTest(false,false,true);return;}if(args.Contains("--main-motion-element-drag-test")){Studio.RunMotionElementCanvasTest(true,true);return;}if(args.Contains("--motion-element-drag-test")){Studio.RunMotionElementCanvasTest(false,true);return;}if(args.Contains("--main-motion-element-canvas-test")){Studio.RunMotionElementCanvasTest(true);return;}if(args.Contains("--motion-element-canvas-test")){Studio.RunMotionElementCanvasTest();return;}if(args.Contains("--mac-mcp-html-elements-test")){Studio.RunMacMcpHtmlElementsTest();return;}if(args.Contains("--motion-element-measure-test")){Studio.RunMotionElementMeasureTest();return;}if(args.Contains("--mac-motion-background-image-test")){Studio.RunMacMotionBackgroundImageTest();return;}if(args.Contains("--mac-motion-paint-test")){Studio.RunMacMotionPaintTest();return;}if(args.Contains("--mac-motion-element-path-test")){Studio.RunMacMotionElementPathTest();return;}if(args.Contains("--mac-motion-transform-test")){Studio.RunMacMotionTransformTest();return;}if(args.Contains("--motion-edit-isolation-test")){Studio.RunMotionEditIsolationTest();return;}if(args.Contains("--mac-motion-summary-test")){Studio.RunMacMotionSummaryTest();return;}if(args.Contains("--mac-mcp-html-viewport-test")){Studio.RunMacHtmlViewportTest(true);return;}if(args.Contains("--mac-html-viewport-test")){Studio.RunMacHtmlViewportTest();return;}if(args.Contains("--mac-framed-html-crop-test")){Studio.RunMacFramedHtmlCropTest();return;}if(args.Contains("--mac-video-frame-flag-test")){Studio.RunMacVideoFrameFlagTest();return;}if(args.Contains("--mac-flat-video-test")){Studio.RunMacFlatVideoTest();return;}if(args.Contains("--mac-video-sound-test")){Studio.RunMacVideoSoundTest();return;}if(args.Contains("--mac-missing-video-sound-test")){Studio.RunMacMissingVideoSoundTest();return;}if(args.Contains("--mac-missing-html-sound-test")){Studio.RunMacMissingHtmlSoundTest();return;}if(args.Contains("--mac-inserted-effect-scope-test")){Studio.RunMacInsertedEffectScopeTest();return;}if(args.Contains("--mac-framed-video-aspect-test")){Studio.RunMacFramedVideoAspectTest();return;}if(args.Contains("--mac-inserted-decoration-test")){Studio.RunMacInsertedDecorationTest();return;}if(args.Contains("--mac-border-opacity-test")){Studio.RunMacBorderOpacityTest();return;}if(args.Contains("--mac-flat-defaults-test")){Studio.RunMacFlatDefaultsTest();return;}if(args.Contains("--mac-inserted-still-crop-test")){Studio.RunMacInsertedStillCropTest();return;}if(args.Contains("--mac-project-relocation-test")){Studio.RunMacProjectRelocationTest();return;}if(args.Contains("--mac-export-limit-test")){Studio.RunMacExportLimitTest();return;}if(args.Contains("--editor-test")){EditorTests.Run();return;}if(args.Contains("--smoke-test")){SmokeTest.Run();return;}
    var app=new Application();app.ShutdownMode=ShutdownMode.OnMainWindowClose;app.DispatcherUnhandledException+=(s,e)=>{File.WriteAllText(Path.Combine(Media.Root,"bin","last-error.txt"),e.Exception.ToString());if(app.MainWindow!=null&&app.MainWindow.IsVisible)AppDialogs.Notice(app.MainWindow,"操作失败",e.Exception.Message);else MessageBox.Show(e.Exception.Message,"DogSC");e.Handled=true;};
    bool memoTest=args.Contains("--memo-test");string testFolder=Path.Combine(Media.Root,"bin","memo-test",Guid.NewGuid().ToString("N"));
    bool editorTest=args.Any(arg=>arg.EndsWith("-test",StringComparison.Ordinal));
    var studio=new Studio(memoTest?Path.Combine(testFolder,"memo.json"):null,
     editorTest?null:Studio.WaveformPreferencePath,editorTest?null:Studio.WaveformCacheFolder);app.MainWindow=studio.Window;
    if(args.Contains("--recording-markers-test"))studio.Window.Loaded+=async(s,e)=>{
     string log=Path.Combine(Media.Root,"bin","recording-markers-results.txt");
     try{await new RecorderWindow(studio).VerifyCapture(verifyMarkers:true);File.WriteAllText(log,"PASS: marker button, global shortcut with recorder unfocused, paused rejection, project reload and edited timestamp mapping.");}
     catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--system-audio-recording-test")||args.Contains("--window-audio-recording-test"))studio.Window.Loaded+=async(s,e)=>{
     bool selected=args.Contains("--window-audio-recording-test");
     string log=Path.Combine(Media.Root,"bin",selected?"window-audio-recording-results.txt":"system-audio-recording-results.txt");
     bool isolate=args.Contains("--verify-audio-isolation");
     try{await new RecorderWindow(studio).VerifyCapture(60,false,true,selected,isolate);File.WriteAllText(log,"PASS: "+(selected?"selected-window process loopback captured the test tone":"default WASAPI loopback opened")+"; separate audio track survived pause, resume and project reload."+
      (isolate?(selected?" External 997 Hz tone excluded.":" External 997 Hz tone captured."):""));}
     catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--external-device-recording-test"))studio.Window.Loaded+=async(s,e)=>{
     string log=Path.Combine(Media.Root,"bin","external-device-recording-results.txt");
     try{await CapturePerformanceTests.VerifyExternalDeviceWorkflow();
      File.WriteAllText(log,"PASS: synthetic independent video input captured, paused, resumed and reopened without using desktop or physical devices.");}
     catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--camera-live-preview-test"))studio.Window.Loaded+=async(s,e)=>{
     string log=Path.Combine(Media.Root,"bin","camera-live-preview-results.txt");
     try{await new RecorderWindow(studio).VerifyCapture(verifyCamera:true,verifyLivePreview:true);
      File.WriteAllText(log,"PASS: synthetic camera preview before and after pause; raw camera and screen tracks reopened separately.");}
     catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--camera-recording-test"))studio.Window.Loaded+=async(s,e)=>{
     string log=Path.Combine(Media.Root,"bin","camera-recording-results.txt");
     try{await new RecorderWindow(studio).VerifyCapture(60,true);File.WriteAllText(log,"PASS: synthetic camera and screen recorded, paused, resumed and reopened as separate tracks.");}
     catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--mcp-recording-card-smoke"))studio.Window.Loaded+=async(s,e)=>{
    string folder=Path.Combine(Media.Root,"bin","mcp-recording-card-smoke",Guid.NewGuid().ToString("N"));
    string log=Path.Combine(Media.Root,"bin","mcp-recording-card-smoke-results.txt");
    Directory.CreateDirectory(folder);
    try{await studio.VerifyRecordingCardUndoSmoke(folder);File.WriteAllText(log,"PASS: recording card insertion and undo preserve project contents.\n"+folder);}
    catch(Exception ex){Environment.ExitCode=1;File.WriteAllText(log,"FAIL\n"+ex+"\n"+folder);}
    app.Shutdown();
   };
   else if(args.Contains("--mcp-manual-clip-smoke"))studio.Window.Loaded+=async(s,e)=>{
    string folder=Path.Combine(Media.Root,"bin","mcp-manual-clip-smoke",Guid.NewGuid().ToString("N"));
    string log=Path.Combine(Media.Root,"bin","mcp-manual-clip-smoke-results.txt");
    Directory.CreateDirectory(folder);
    try{await studio.VerifyManualPlacementRemovalSmoke(folder);File.WriteAllText(log,"PASS: manual overlay removal and undo preserve source and main timeline.\n"+folder);}
    catch(Exception ex){Environment.ExitCode=1;File.WriteAllText(log,"FAIL\n"+ex+"\n"+folder);}
    app.Shutdown();
   };
   else if(args.Contains("--timeline-playhead-menu-test")||args.Contains("--zoom-track-visibility-test")||args.Contains("--independent-audio-waveform-test")||args.Contains("--timeline-ruler-viewport-test")||args.Contains("--timeline-zoom-preference-test")||args.Contains("--waveform-disk-cache-test")||args.Contains("--waveform-preference-test")||args.Contains("--primary-waveform-test")||args.Contains("--project-media-relink-test")||args.Contains("--project-motion-relink-test")||
    args.Contains("--project-motion-parameters-test")||args.Contains("--project-motion-template-test")||
    args.Contains("--project-motion-layout-test")||args.Contains("--project-motion-delete-test")||args.Contains("--project-motion-source-preview-test")||args.Contains("--project-image-relink-test")||args.Contains("--project-media-remove-test")||args.Contains("--project-media-card-click-test")||args.Contains("--project-media-delete-key-test")||args.Contains("--favorite-media-marks-test")||args.Contains("--mac-shared-timeline-rows-test"))studio.Window.Loaded+=async(s,e)=>{
     string folder=Path.Combine(Media.Root,"bin","project-media-relink",Guid.NewGuid().ToString("N"));
     Directory.CreateDirectory(folder);
     string report=Path.Combine(folder,"results.txt");
     try{
      if(args.Contains("--timeline-playhead-menu-test")){
       await studio.VerifyTimelinePlayheadMenu(folder);
       File.WriteAllText(report,"PASS: WPF context menu playhead split, subtitle, black gap, all tracks, undo, reopen and MP4 picture and tone.\n"+folder);
      }else if(args.Contains("--zoom-track-visibility-test")){
       await studio.VerifyZoomTrackVisibility(folder);
       File.WriteAllText(report,"PASS: WPF track menu hides seven lanes, persists preferences, and preserves preview, MP4 picture and audio, and project data.\n"+folder);
      }else if(args.Contains("--independent-audio-waveform-test")){
       await studio.VerifyIndependentAudioWaveform(folder);
       File.WriteAllText(report,"PASS: independent WPF audio clips display the correct source range, share the decoder cache, load as they enter the viewport, and preserve mute and undo behavior.\n"+folder);
      }else if(args.Contains("--timeline-ruler-viewport-test")){
       await studio.VerifyTimelineRulerViewport(folder);
       File.WriteAllText(report,"PASS: real WPF scrolling paints buffered ruler ticks and filmstrip tiles while retaining the main clip visual and project data.\n"+folder);
      }else if(args.Contains("--timeline-zoom-preference-test")){
       await studio.VerifyTimelineZoomPreference(folder);
       File.WriteAllText(report,"PASS: WPF timeline zoom is independent by project, survives switching, closing and renaming, and leaves project files untouched.\n"+folder);
      }else if(args.Contains("--waveform-disk-cache-test")){
       await studio.VerifyWaveformDiskCache(folder);
       File.WriteAllText(report,"PASS: WPF waveform density, anti-phase stereo peaks, noise floor, cache reuse, recovery, retention and unchanged project.\n"+folder);
      }else if(args.Contains("--waveform-preference-test")){
       await studio.VerifyWaveformPreference(folder);
       File.WriteAllText(report,"PASS: timeline waveform and filmstrip preferences survive new WPF editors and project loading without editing the project.\n"+folder);
      }else if(args.Contains("--primary-waveform-test")){
       await studio.VerifyPrimaryWaveform(folder);
       File.WriteAllText(report,"PASS: main HTML and merged recording waveforms, 2x mapping, channel gains, media replacement, undo, save/reopen and MP4.\n"+folder);
      }else if(args.Contains("--mac-shared-timeline-rows-test")){
       await studio.VerifyMacSharedTimelineRows(folder);
       File.WriteAllText(report,"PASS: motion return bounds on timing edits and removal, undo, reopen and MP4 regression.\n"+folder);
      }else if(args.Contains("--favorite-media-marks-test")){
       await studio.VerifyFavoriteMediaMarks(folder);
       File.WriteAllText(report,"PASS: marked video and audio, existing audio and visual rows, mixed stacking, undo, WPF preview, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-media-delete-key-test")){
       await studio.VerifyProjectMediaDeleteKey(folder);
       File.WriteAllText(report,"PASS: cross-project favorites, grouped removal and undo, search, marquee, routed card drop, wheel and Delete, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-media-card-click-test")){
       await studio.VerifyProjectMediaCardClick(folder);
       File.WriteAllText(report,"PASS: media-card single preview, double-click placement, cancelled gesture, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-media-remove-test")){
       await studio.VerifyRemoveProjectMedia(folder);
       File.WriteAllText(report,"PASS: media card removal, referenced source retention, reimport, portability, recovery and export.\n"+folder);
      }else if(args.Contains("--project-image-relink-test")){
       await studio.VerifyProjectImageRelink(folder);
       File.WriteAllText(report,"PASS: image source relink, invalid decode, undo, old/new stickers, save/reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-motion-source-preview-test")){
       await studio.VerifyProjectMotionSourcePreview(folder);
       File.WriteAllText(report,"PASS: HTML offline module dependency, nested CSS, classic script, favorite and project snapshot, playback, range, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-motion-delete-test")){
       await studio.VerifyDeleteMotionLayer(folder);
       File.WriteAllText(report,"PASS: motion layer deletion by button and Delete key, undo, retained asset, save/reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-motion-layout-test")){
       await studio.VerifyMotionLayerLayout(folder);
       File.WriteAllText(report,"PASS: motion layer position, width, opacity, soundtrack volume, undo, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-motion-template-test")){
       await studio.VerifyRestoreMotionTemplate(folder);
       File.WriteAllText(report,"PASS: HTML motion template restore, timeline cap, camera slot, soundtrack, undo, reopen and MP4.\n"+folder);
      }else if(args.Contains("--project-motion-parameters-test")){
       await studio.VerifyProjectMotionParameters(folder);
       File.WriteAllText(report,"PASS: motion parameter controls, fallback defaults, undo, save/reopen and MP4 pixels.\n"+folder);
      }else if(args.Contains("--project-motion-relink-test")){
       await studio.VerifyProjectMotionRelink(folder);
       File.WriteAllText(report,"PASS: HTML motion relink, source preview, undo, save/reopen, MP4 pixels and soundtrack.\n"+folder);
      }else{
       await studio.VerifyProjectMediaRelink(folder);
       File.WriteAllText(report,"PASS: project media relink, undo, missing media recovery, save/reopen, MP4 pixels and audio.\n"+folder);
      }
     }
     catch(Exception ex){File.WriteAllText(report,"FAIL\n"+ex);Environment.ExitCode=1;}
     if(args.Contains("--zoom-track-visibility-test"))MotionBrowser.CloseTestWindow();
     app.Shutdown();
    };
   else if(args.Contains("--mcp-project-test"))studio.Window.Loaded+=async(s,e)=>{
     string folder=Path.Combine(Media.Root,"bin","mcp-project-test",Guid.NewGuid().ToString("N"));
     string report=Path.Combine(Media.Root,"bin","mcp-project-results.txt");
     try{await studio.VerifyMcpProject(folder);File.WriteAllText(report,"PASS: MCP protocol, editing, revision, undo, saving, reopening and export.\n"+folder);}
     catch(Exception ex){File.WriteAllText(report,"FAIL\n"+ex+"\n"+folder);Environment.ExitCode=1;}
     app.Shutdown();
    };
    else if(args.Contains("--playback-rate-test"))studio.Window.Loaded+=async(s,e)=>{try{await studio.VerifyPlaybackRate(Path.Combine(Media.Root,"bin","playback-rate-test",Guid.NewGuid().ToString("N")));}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","playback-rate-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--dialog-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","dialog-test",Guid.NewGuid().ToString("N"));string log=Path.Combine(Media.Root,"bin","dialog-results.txt");try{await studio.VerifyDialogInteractions(folder);File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"dialog-results.txt"))+"Artifacts: "+folder+"\n");}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex+"\nArtifacts: "+folder);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--visual-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","visual-test",Guid.NewGuid().ToString("N"));string log=Path.Combine(Media.Root,"bin","visual-results.txt");try{await studio.VerifyVisualPolish(folder,args.Contains("--snapshot-only"));File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"visual-results.txt"))+"Artifacts: "+folder+"\n");}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex+"\nArtifacts: "+folder);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--pause-guard-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","pause-guard-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string log=Path.Combine(Media.Root,"bin","pause-guard-results.txt");try{await new RecorderWindow(studio).VerifyPause(60,folder,true,true);File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"pause-results.txt")));}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--pause-region-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","pause-region-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string log=Path.Combine(Media.Root,"bin","pause-region-results.txt");try{await new RecorderWindow(studio).VerifyStaticRegion(folder);File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"pause-results.txt")));}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--motion-pause-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","motion-pause-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string log=Path.Combine(Media.Root,"bin","motion-pause-results.txt");try{await MotionPauseTests.Core(folder);await studio.VerifyScreenMotionInterface(folder);foreach(int rate in new[]{30,60,90})await new RecorderWindow(studio).VerifyPause(rate,folder);await new RecorderWindow(studio).VerifyPause(60,folder,true);await new RecorderWindow(studio).VerifyPause(60,folder,true,true);await new RecorderWindow(studio).VerifyStaticRegion(folder);File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"core-results.txt"))+File.ReadAllText(Path.Combine(folder,"ui-results.txt"))+File.ReadAllText(Path.Combine(folder,"pause-results.txt"))+"Artifacts: "+folder+"\n");}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex+"\nArtifacts: "+folder);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--effects-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","effects-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string log=Path.Combine(Media.Root,"bin","effects-results.txt");try{await Task.Run(()=>EffectsTests.Run(folder));await studio.VerifyEffectsInterface(folder);File.WriteAllText(log,File.ReadAllText(Path.Combine(folder,"core-results.txt"))+File.ReadAllText(Path.Combine(folder,"ui-results.txt")));}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--capture-recovery-test"))studio.Window.Loaded+=async(s,e)=>{try{await CapturePerformanceTests.VerifyInterruption();}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","capture-recovery-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--recording-work-test"))studio.Window.Loaded+=async(s,e)=>{try{await studio.VerifyRecordingWork(Path.Combine(Media.Root,"bin","recording-work-test",Guid.NewGuid().ToString("N")));}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","recording-work-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--smoothness-test"))studio.Window.Loaded+=async(s,e)=>{try{await CapturePerformanceTests.RunSmoothness();}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","smoothness-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--capture-perf-test"))studio.Window.Loaded+=async(s,e)=>{try{await CapturePerformanceTests.Run();}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","capture-performance-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(memoTest)studio.Window.Loaded+=async(s,e)=>{string log=Path.Combine(Media.Root,"bin","memo-results.txt");try{await MemoTests.Run(studio,testFolder);File.WriteAllText(log,"PASS: memo persistence, editing/reading, typography, opacity, bounds, selection suspension, capture exclusion and restore\n");}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}finally{studio.Memo.Shutdown();app.Shutdown();}};
    else if(args.Contains("--fps-test"))studio.Window.Loaded+=async(s,e)=>{string folder=Path.Combine(Media.Root,"bin","fps-test",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);string log=Path.Combine(Media.Root,"bin","fps-results.txt");try{var report=new StringBuilder();foreach(int rate in new[]{30,60,90}){var recorder=new RecorderWindow(studio);await recorder.VerifyCapture(rate);if(Math.Abs(studio.Doc.FrameRate-rate)>.1)throw new Exception("项目未保留录制帧率");var doc=EditDocument.Deserialize(studio.Doc.Serialize());doc.Cuts=new List<Cut>{new Cut {Start=0,End=Math.Min(.6,doc.Duration)}};doc.Zooms.Clear();string output=Path.Combine(folder,"export-"+rate+".mp4");await Task.Run(()=>StudioRenderer.Export(doc,output,720,rate,(v,t)=>{},CancellationToken.None));if(Math.Abs(StudioMedia.Import(output).FrameRate-rate)>.1)throw new Exception("导出帧率不符");report.AppendLine("PASS: "+rate+" FPS recorded, imported, project saved and exported at requested frame rate.");}File.WriteAllText(log,report.ToString());}catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--ui-test"))studio.Window.Loaded+=async(s,e)=>{try{await studio.VerifyInterface();}catch(Exception ex){File.WriteAllText(Path.Combine(Media.Root,"bin","editor-test","interface-results.txt"),"FAIL\n"+ex);Environment.ExitCode=1;}app.Shutdown();};
    else if(args.Contains("--snapshot"))studio.Window.Loaded+=async(s,e)=>{string demo=Path.Combine(Media.Root,"bin","editor-test","project.dogscwin");if(File.Exists(demo))await studio.Load(demo);await studio.PreviewNow();await Task.Delay(1500);UI.SaveImage((FrameworkElement)studio.Window.Content,Path.Combine(Media.Root,"bin","editor-preview.png"));app.Shutdown();};
    else if(args.Length>0&&File.Exists(args[0]))studio.Window.Loaded+=async(s,e)=>await studio.Load(args[0]);
    if(args.Length==0&&Updates.Installed)studio.Window.Loaded+=(s,e)=>studio.CheckUpdates(true);
    app.Run(studio.Window);
   }catch(Exception ex){Directory.CreateDirectory(Path.Combine(Media.Root,"bin"));File.WriteAllText(Path.Combine(Media.Root,"bin","last-error.txt"),ex.ToString());Environment.ExitCode=1;}
  }
 }
 static class EditorTests {
  public static void Run(){string folder=Path.Combine(Media.Root,"bin","editor-test");Directory.CreateDirectory(folder);string log=Path.Combine(folder,"results.txt");try{
   string source=Path.Combine(folder,"demo.mp4"),image=Path.GetFullPath(Path.Combine(Media.Root,"../Resources/Onboarding/SoftLight.png"));
   StudioMedia.Run("-v error -y -loop 1 -i "+Media.Q(image)+" -f lavfi -i sine=frequency=440:sample_rate=48000 -t 5 -vf scale=960:540:force_original_aspect_ratio=increase,crop=960:540 -c:v libx264 -preset ultrafast -pix_fmt yuv420p -c:a aac "+Media.Q(source),CancellationToken.None);
   var doc=StudioMedia.Import(source);doc.Name="画面示例 · Windows 适配";doc.Pointer.Add(new PointerSample {Time=.5,X=.35,Y=.5,Click=true});doc.Pointer.Add(new PointerSample {Time=1,X=.4,Y=.55});doc.Pointer.Add(new PointerSample {Time=1.8,X=.65,Y=.5,Click=true});doc.GenerateZooms();
   doc.Cuts=new List<Cut>{new Cut {Start=0,End=2},new Cut {Start=2,End=3},new Cut {Start=3,End=5}};doc.Save(Path.Combine(folder,"project.dogscwin"));
   int segment;Assert(Math.Abs(doc.SourceTime(3.5,out segment)-3.5)<.001&&segment==2,"timeline source mapping");
   var pose=new MotionEvaluator(doc).At(1);Assert(pose.Zoom>1,"auto zoom");var p2=new MotionEvaluator(doc).At(1);Assert(pose.X==p2.X&&pose.Zoom==p2.Zoom,"deterministic seeking");
   doc.Cuts=new List<Cut>{new Cut {Start=3,End=5,Speed=2},new Cut {Start=0,End=1}};doc.GenerateZooms();Assert(Math.Abs(doc.Length-2)<.001,"speed and reorder duration");Assert(Math.Abs(doc.SourceTime(.5,out segment)-4)<.001,"speed source mapping");
   string output=Path.Combine(folder,"composition-"+DateTime.Now.ToString("HHmmss")+".mp4");StudioRenderer.Export(doc,output,720,30,(v,s)=>{},CancellationToken.None);var result=StudioMedia.Import(output);Assert(Math.Abs(result.Duration-2)<.15&&result.Audio&&result.Width==1280&&result.Height==720,"composition export with trimmed reordered audio");
   string cancel=Path.Combine(folder,"cancel-"+Guid.NewGuid().ToString("N")+".mp4");using(var c=new CancellationTokenSource()){c.Cancel();try{StudioRenderer.Export(doc,cancel,720,30,(v,s)=>{},c.Token);throw new Exception("cancel not honored");}catch(OperationCanceledException){Assert(!File.Exists(cancel),"cancellation cleanup");}}
   doc.Style.Ratio="9:16";doc.Style.Padding=30;var layout=SceneLayout.Make(doc,608,1080,new Pose());Assert(layout.Frame.Width<=608&&layout.Frame.Height<=1080,"portrait layout");
   var portraitSize=SceneLayout.OutputSize(doc,1080);Assert(portraitSize[0]==1080&&portraitSize[1]==1920,"portrait 1080p resolution");
   Assert(MotionEvaluator.Ease(0,"spring")==0&&MotionEvaluator.Ease(1,"spring")==1&&MotionEvaluator.Ease(.5,"spring")>.5,"ported spring endpoints");
   string silent=Path.Combine(folder,"silent.mp4");StudioMedia.Run("-v error -y -i "+Media.Q(source)+" -an -c:v copy "+Media.Q(silent),CancellationToken.None);var shortDoc=StudioMedia.Import(silent);shortDoc.Cuts[0].End=.2;shortDoc.Style.Background="image";shortDoc.Style.ImagePath=image;shortDoc.Style.Opening=.2;
   string high=Path.Combine(folder,"1080p60-"+DateTime.Now.ToString("HHmmss")+".mp4");StudioRenderer.Export(shortDoc,high,1080,60,(v,s)=>{},CancellationToken.None);var highInfo=StudioMedia.Import(high);Assert(highInfo.Width==1920&&highInfo.Height==1080&&!highInfo.Audio,"1080p silent export");
   using(var probe=Media.Start("ffprobe","-v error -select_streams v:0 -show_entries stream=avg_frame_rate -of default=nw=1:nk=1 "+Media.Q(high),true)){var errors=probe.StandardError.ReadToEndAsync();string rate=probe.StandardOutput.ReadToEnd();probe.WaitForExit();Assert(rate.Trim()=="60/1","60 FPS output");}
   File.WriteAllText(log,"PASS\nImport / source mapping / split equivalent mapping / speed / reorder / deterministic auto zoom / original spring endpoints / video+audio export / cancel cleanup / portrait 1080p geometry / 1080p60 silent export / image background / opening effect\nExport: "+output);
  }catch(Exception ex){File.WriteAllText(log,"FAIL\n"+ex);Environment.ExitCode=1;}}
  static void Assert(bool ok,string name){if(!ok)throw new Exception(name);}
 }
}
