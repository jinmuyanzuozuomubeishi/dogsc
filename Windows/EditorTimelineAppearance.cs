using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DogSC.Windows;

namespace DogSC.Replica {
 public partial class Studio {
  [StructLayout(LayoutKind.Sequential)]
  struct WaveFileInformation {
   internal uint Attributes;
   internal System.Runtime.InteropServices.ComTypes.FILETIME Created,Accessed,Modified;
   internal uint VolumeSerial,SizeHigh,SizeLow,LinkCount,IndexHigh,IndexLow;
  }
  [DllImport("kernel32.dll")]
  [return:MarshalAs(UnmanagedType.Bool)]
  static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle file,out WaveFileInformation information);

  sealed class RecordingFilm {
   internal readonly List<BitmapSource> Frames=new List<BitmapSource>();
   internal double[] Wave;
   internal bool WaveLoaded;
   internal Tuple<long,long,uint,ulong> WaveFileVersion;
   internal int WaveSampleCount;
   internal double WaveSourceDuration;
   internal double WaveDisplayGain=1;
  }
  sealed class RecordingWaveSource {
   internal string Path;
   internal int SampleCount;
   internal double Duration;
   internal bool Needed;
  }
  readonly Dictionary<string,RecordingFilm> recordingFilms=new Dictionary<string,RecordingFilm>(StringComparer.OrdinalIgnoreCase);
  internal static readonly string WaveformPreferencePath=Path.Combine(
   Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","waveform-clips.txt");
  internal static readonly string WaveformCacheFolder=Path.Combine(
   Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","Waveforms");
  readonly string waveformPreferencePath;
  readonly string waveformCacheFolder;
  bool waveformView;
  Canvas timelineRuler;
  sealed class FilmstripViewport {
   internal Canvas Host;
   internal Cut Cut;
   internal List<BitmapSource> Frames;
   internal double Left,Width,Height,SourceDuration;
   internal int First=-1,End=-1;
  }
  readonly List<FilmstripViewport> timelineFilmstrips=new List<FilmstripViewport>();
  sealed class RecordingWaveViewport {
   internal System.Windows.Shapes.Path Path;
   internal AudioClip[] Parts;
   internal double Left,Width,Center,Amplitude,Start,Pixels;
   internal bool SeparateAudio;
   internal double VisibleLeft=Double.NaN,VisibleRight=Double.NaN;
  }
  readonly List<RecordingWaveViewport> timelineWaves=new List<RecordingWaveViewport>();
  void TimelineViewportBounds(double width,out double start,out double end){
   var scroll=Find<ScrollViewer>("TimelineScroll");
   double viewport=Math.Max(1,scroll.ViewportWidth>0?scroll.ViewportWidth:600);
   start=Math.Max(0,scroll.HorizontalOffset-viewport);
   end=Math.Min(width,scroll.HorizontalOffset+2*viewport);
  }
  void RefreshTimelineViewport(){
   if(timelineRuler==null||Doc==null||Doc.Length<=0)return;
   double width=TimelineWidth,px=width/Math.Max(.001,Doc.Length),start,end;
   TimelineViewportBounds(width,out start,out end);
   DrawTimelineRuler(width,px,start/px,end/px);
   foreach(var filmstrip in timelineFilmstrips)DrawFilmstripViewport(filmstrip,px,start,end);
   foreach(var wave in timelineWaves)DrawRecordingWaveViewport(wave,start,end);
  }
  void DrawTimelineRuler(double width,double px,double start,double end){
   timelineRuler.Children.Clear();
   double rawStep=Doc.Length/Math.Max(width/128,1);
   double magnitude=Math.Pow(10,Math.Floor(Math.Log10(Math.Max(rawStep,.0001))));
   double normalized=rawStep/magnitude;
   double step=magnitude*(normalized<=1?1:normalized<=2?2:normalized<=5?5:10);
   string format=step<.001?@"mm\:ss\.ffff":step<.01?@"mm\:ss\.fff":@"mm\:ss\.ff";
   var gridBrush=UI.Brush(dark?"#2D3135":"#F0F1F2");
   for(double t=Math.Floor(start/step)*step;t<=end&&t<Doc.Length;t+=step){
    double x=t*px;
    var time=TimeSpan.FromTicks((long)Math.Round(t*TimeSpan.TicksPerSecond));
    var text=UI.Text(time.ToString(format),10,"#8C9498");
    Canvas.SetLeft(text,x+3);Canvas.SetTop(text,5);timelineRuler.Children.Add(text);
    timelineRuler.Children.Add(new System.Windows.Shapes.Line{X1=x,X2=x,Y1=24,Y2=timeline.Height-8,Stroke=gridBrush,StrokeThickness=1});
   }
  }
  static void DrawFilmstripViewport(FilmstripViewport strip,double px,double viewportStart,double viewportEnd){
   const int spacing=95;
   int first=Math.Max(0,(int)Math.Floor((viewportStart-strip.Left)/spacing));
   int end=(int)Math.Ceiling(Math.Min(strip.Width,viewportEnd-strip.Left)/spacing);
   if(first>=end){first=0;end=0;}
   if(first==strip.First&&end==strip.End)return;
   strip.First=first;strip.End=end;
   strip.Host.Children.Clear();
   for(int i=first;i<end;i++){
    double x=i*spacing;
    double source=strip.Cut.Start+x/px*strip.Cut.Speed;
    int index=Math.Min(strip.Frames.Count-1,(int)(source/strip.SourceDuration*8));
    var image=new Image{Source=strip.Frames[Math.Max(0,index)],Width=96,Height=strip.Height,Stretch=Stretch.UniformToFill};
    Canvas.SetLeft(image,x);strip.Host.Children.Add(image);
   }
  }
  readonly System.Windows.Threading.DispatcherTimer timelineZoomPersistence=new System.Windows.Threading.DispatcherTimer{
   Interval=TimeSpan.FromMilliseconds(300)
  };
  const double MaximumTimelineZoom=4096;
  double timelineZoom=1;
  double? pendingTimelineZoomOffset;
  bool restoringTimelineZoom;
  enum TimelineOptionalTrack { Zoom, ScreenMotion, CameraMotion, Audio, Subtitles, Layers, Effects }
  bool timelineLayersVisible=true,timelineEffectsVisible;
  bool timelineLabelsCollapsed;
  void UpdateLabelColumn(){
   var labels=Find<StackPanel>("TimelineLabels");
   var column=((Grid)labels.Parent).ColumnDefinitions[0];
   var work=SystemParameters.WorkArea;
   double windowPressure=Math.Max((1440-Window.ActualWidth)/360,(820-Window.ActualHeight)/220);
   double screenPressure=Math.Max((2048-work.Width)/640,(1200-work.Height)/260);
   double width=timelineLabelsCollapsed?52:140-16*EditDocument.Clamp(Math.Max(windowPressure,screenPressure),0,1);
   if(column.Width.Value==width)return;
   column.Width=new GridLength(width);
   labels.Margin=new Thickness(timelineLabelsCollapsed?0:12,0,0,0);
   Window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
    if(Window.IsVisible&&Doc!=null&&Math.Abs(timeline.Width-TimelineWidth)>.1)DrawTimeline();
   }));
  }
  FrameworkElement CompactTrackLabel(string icon,string text){
   if(!timelineLabelsCollapsed)return UI.Text(text,11,"#737D7C");
   var glyph=UI.Icon(icon,15);
   glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.ToolTip=text;
   return glyph;
  }
  FrameworkElement TimelineLabelHeader(){
   var panel=new DockPanel{Height=32};
   bool collapsed=timelineLabelsCollapsed;
   var toggle=new Button{Tag="toggle-track-labels",Content=collapsed?"›":"‹",FontSize=18,Padding=new Thickness(0),
    ToolTip=collapsed?AgentUi("Expand track names","展开轨道名称"):AgentUi("Collapse track names","收起轨道名称"),
    Style=(Style)Window.FindResource("PlainButton")};
   System.Windows.Automation.AutomationProperties.SetName(toggle,toggle.ToolTip.ToString());
   toggle.Click+=(s,e)=>{
    timelineLabelsCollapsed=!collapsed;
    SaveTimelineTrackVisibility();
    DrawTimeline();
   };
   DockPanel.SetDock(toggle,Dock.Right);
   panel.Children.Add(toggle);
   if(!collapsed){
    toggle.Width=24;
    panel.Children.Add(TimelineTrackManager());
   }
   return panel;
  }
  bool effectsFolded=true,layersFolded;
  void SetTimelineGroupFolded(bool layers,bool folded){
   if(layers){layersFolded=folded;showAllVisualLayers=false;}
   else effectsFolded=folded;
   SaveTimelineTrackVisibility();
   DrawTimeline();
  }
  void RevealEffects(){
   if(effectsFolded)SetTimelineGroupFolded(false,false);
   SetTimelineTrackVisibility(TimelineOptionalTrack.Effects,true);
  }
  const int MaximumVisibleLayers=3;
  bool showAllVisualLayers,hasMoreVisualLayers;
  void RevealVisualLayers(){
   if(layersFolded)SetTimelineGroupFolded(true,false);
   bool refresh=!showAllVisualLayers&&timelineLayersVisible;
   showAllVisualLayers=true;
   SetTimelineTrackVisibility(TimelineOptionalTrack.Layers,true);
   if(refresh)DrawTimeline();
  }
  bool ShowVisualLayers {get{return timelineLayersVisible||activeLibraryDrag==ProjectMediaDragFormat;}}
  bool timelineZoomTrackVisible=true;
  bool timelineAudioTrackVisible=true,timelineSubtitleTrackVisible=true;
  bool timelineScreenTrackVisible,timelineCameraTrackVisible;
  double OptionalTimelineTrackTop {get{return timelineZoomTrackVisible?156:108;}}
  string TimelineProjectPreferenceFile(string directory){
   Guid projectId;
   if(String.IsNullOrEmpty(waveformPreferencePath)||Doc==null||!Guid.TryParse(Doc.AssetWorkspaceId,out projectId))return null;
   return Path.Combine(Path.GetDirectoryName(waveformPreferencePath),directory,projectId.ToString("N")+".txt");
  }
  void InitializeTimelineZoomPreference(){
   timelineZoomPersistence.Tick+=(s,e)=>SaveTimelineZoomPreference();
   Find<Slider>("TimelineScale").ValueChanged+=(s,e)=>{
    if(restoringTimelineZoom)return;
    ZoomTimelineTo(Math.Pow(MaximumTimelineZoom,e.NewValue),null);
   };
  }
  void SetTimelineZoomValue(double value){
   timelineZoom=EditDocument.Clamp(value,1,MaximumTimelineZoom);
   restoringTimelineZoom=true;
   try{Find<Slider>("TimelineScale").Value=Math.Log(timelineZoom)/Math.Log(MaximumTimelineZoom);}
   finally{restoringTimelineZoom=false;}
  }
  void ZoomTimelineTo(double value,double? pointer){
   value=EditDocument.Clamp(value,1,MaximumTimelineZoom);
   if(Math.Abs(value-timelineZoom)<1e-8)return;
   var scroll=Find<ScrollViewer>("TimelineScroll");
   double oldWidth=TimelineWidth,oldOffset=pendingTimelineZoomOffset??scroll.HorizontalOffset;
   double viewport=scroll.ViewportWidth>0?scroll.ViewportWidth:scroll.ActualWidth;
   double playheadX=Doc==null?0:position/Doc.Length*oldWidth-oldOffset;
   double anchor=pointer??(playheadX>=0&&playheadX<=viewport?playheadX:viewport/2);
   ClearTimelineHover(true);
   SetTimelineZoomValue(value);
   DrawTimeline();
   if(Doc==null)return;
   double offset=AnchoredTimelineOffset(oldWidth,TimelineWidth,viewport,oldOffset,anchor);
   pendingTimelineZoomOffset=offset;
   int revision=++timelineZoomRevision;
   scroll.Dispatcher.BeginInvoke(new Action(()=>{
    if(revision!=timelineZoomRevision||Doc==null)return;
    pendingTimelineZoomOffset=null;
    scroll.ScrollToHorizontalOffset(offset);
   }),System.Windows.Threading.DispatcherPriority.Loaded);
   if(TimelineProjectPreferenceFile("TimelineZoom")==null)return;
   timelineZoomPersistence.Stop();
   timelineZoomPersistence.Start();
  }
  void RestoreTimelineZoomPreference(){
   double value=1;
   string file=TimelineProjectPreferenceFile("TimelineZoom");
   if(file!=null){
    try{
     double parsed;
     if(File.Exists(file)&&Double.TryParse(File.ReadAllText(file),System.Globalization.NumberStyles.Float,
      System.Globalization.CultureInfo.InvariantCulture,out parsed)&&EditDocument.Finite(parsed))
      value=parsed;
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   timelineZoomRevision++;
   pendingTimelineZoomOffset=null;
   SetTimelineZoomValue(value);
   RestoreTimelineTrackVisibility();
  }
  void SaveTimelineZoomPreference(){
   if(!timelineZoomPersistence.IsEnabled)return;
   timelineZoomPersistence.Stop();
   string file=TimelineProjectPreferenceFile("TimelineZoom");
   if(file==null)return;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(file));
    File.WriteAllText(file,timelineZoom.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
   }catch(IOException){}catch(UnauthorizedAccessException){}
  }
  void RestoreTimelineTrackVisibility(){
   showAllVisualLayers=false;
   effectsFolded=true;layersFolded=timelineLabelsCollapsed=false;
   timelineZoomTrackVisible=true;
   timelineLayersVisible=timelineAudioTrackVisible=timelineSubtitleTrackVisible=true;
   timelineScreenTrackVisible=timelineCameraTrackVisible=timelineEffectsVisible=false;
   string file=TimelineProjectPreferenceFile("TimelineTracks");
   if(file==null)return;
   try{
    string shared=Path.Combine(Path.GetDirectoryName(file),"post-lanes.txt");
    var values=File.Exists(file)?File.ReadAllLines(file):new string[0];
    var post=File.Exists(shared)?File.ReadAllLines(shared):values;
    timelineZoomTrackVisible=!values.Contains("hide-zoom");
    timelineAudioTrackVisible=!post.Contains("hide-audio");
    timelineLabelsCollapsed=post.Contains("collapse-labels");
    layersFolded=post.Contains("fold-layers");
    effectsFolded=!post.Contains("expand-effects");
    timelineLayersVisible=!post.Contains("hide-layers");
    timelineEffectsVisible=values.Contains("show-effects");
    timelineSubtitleTrackVisible=!post.Contains("hide-subtitles");
    if(values.Contains("hide-screen"))timelineScreenTrackVisible=false;
    else if(values.Contains("show-screen"))timelineScreenTrackVisible=true;
    if(values.Contains("hide-camera"))timelineCameraTrackVisible=false;
    else if(values.Contains("show-camera"))timelineCameraTrackVisible=true;
   }
   catch(IOException){}catch(UnauthorizedAccessException){}
  }
  void SetTimelineTrackVisibility(TimelineOptionalTrack track,bool visible){
   switch(track){
    case TimelineOptionalTrack.Zoom:
     if(timelineZoomTrackVisible==visible)return;
     timelineZoomTrackVisible=visible;
     break;
    case TimelineOptionalTrack.ScreenMotion:
     if(timelineScreenTrackVisible==visible)return;
     timelineScreenTrackVisible=visible;
     break;
    case TimelineOptionalTrack.CameraMotion:
     if(timelineCameraTrackVisible==visible)return;
     timelineCameraTrackVisible=visible;
     break;
    case TimelineOptionalTrack.Layers:
     if(timelineLayersVisible==visible)return;
     timelineLayersVisible=visible;
     break;
    case TimelineOptionalTrack.Effects:
     if(timelineEffectsVisible==visible)return;
     timelineEffectsVisible=visible;
     break;
    case TimelineOptionalTrack.Audio:
     if(timelineAudioTrackVisible==visible)return;
     timelineAudioTrackVisible=visible;
     break;
    case TimelineOptionalTrack.Subtitles:
     if(timelineSubtitleTrackVisible==visible)return;
     timelineSubtitleTrackVisible=visible;
     break;
   }
   SaveTimelineTrackVisibility();
   DrawTimeline();
   if(track==TimelineOptionalTrack.Audio&&visible)RefreshRecordingWaveformSources();
  }
  void SaveTimelineTrackVisibility(){
   string file=TimelineProjectPreferenceFile("TimelineTracks");
   if(file!=null){
    try{
     Directory.CreateDirectory(Path.GetDirectoryName(file));
     var values=new List<string>{timelineZoomTrackVisible?"show-zoom":"hide-zoom"};
     values.Add(timelineScreenTrackVisible?"show-screen":"hide-screen");
     values.Add(timelineCameraTrackVisible?"show-camera":"hide-camera");
     values.Add(timelineEffectsVisible?"show-effects":"hide-effects");
     File.WriteAllLines(file,values);
     values.Clear();
     if(timelineLabelsCollapsed)values.Add("collapse-labels");
     if(layersFolded)values.Add("fold-layers");
     if(!effectsFolded)values.Add("expand-effects");
     if(!timelineLayersVisible)values.Add("hide-layers");
     if(!timelineAudioTrackVisible)values.Add("hide-audio");
     if(!timelineSubtitleTrackVisible)values.Add("hide-subtitles");
     File.WriteAllLines(Path.Combine(Path.GetDirectoryName(file),"post-lanes.txt"),values);
    }catch(IOException){}catch(UnauthorizedAccessException){}
   }
  }
  void DecorateTimelineLabel(Border row,int count,TimelineOptionalTrack? hide=null){
   if(timelineLabelsCollapsed)return;
   var content=row.Child;
   row.Child=null;
   var grid=new Grid{Margin=new Thickness(0,0,4,0)};
   grid.ColumnDefinitions.Add(new ColumnDefinition());
   grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(22)});
   grid.Children.Add(content);
   var number=UI.Text(count>0?count.ToString():"",11,"#737D7C");
   number.VerticalAlignment=VerticalAlignment.Center;number.HorizontalAlignment=HorizontalAlignment.Center;
   Grid.SetColumn(number,1);grid.Children.Add(number);
   if(hide.HasValue){
    var button=new Button{Tag="hide-"+hide.Value,Width=22,Height=22,Padding=new Thickness(0),
     Visibility=Visibility.Hidden,Content=UI.Icon("eye-off",13),Style=(Style)Window.FindResource("PlainButton"),
     ToolTip=AgentUi("Hide track and keep effects active","隐藏轨道，效果仍然生效")};
    System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
    button.Click+=(s,e)=>SetTimelineTrackVisibility(hide.Value,false);
    row.MouseEnter+=(s,e)=>{number.Visibility=Visibility.Hidden;button.Visibility=Visibility.Visible;};
    row.MouseLeave+=(s,e)=>{button.Visibility=Visibility.Hidden;number.Visibility=Visibility.Visible;};
    Grid.SetColumn(button,1);grid.Children.Add(button);
   }
   row.Child=grid;
  }
  ContextMenu ClearTimelineTrackMenu(TimelineOptionalTrack track,int count,Action<EditDocument> clear){
   var menu=new ContextMenu();
   var item=new MenuItem{Tag="clear-track-"+track,IsEnabled=count>0,
    Header=AgentUi("Delete all clips on this track ("+count+")","删除此轨道上的全部内容（"+count+"）")};
   var project=Doc;
   long revision=mcpRevision;
   item.Click+=(s,e)=>{
    if(!item.IsEnabled||Doc!=project||revision!=mcpRevision)return;
    try{
     CommitParity(new Dictionary<string,object>(),clear);
     primaryClipboardExtras.Clear();
     selectedCameraMoveId=selectedCameraId=null;
     ShowProgramInspector();
    }catch(ArgumentException error){Status(error.Message);}
   };
   menu.Items.Add(item);
   return menu;
  }
  MenuItem TimelineTrackItem(TimelineOptionalTrack track,string key,string title,bool visible,int count,bool available=true){
   var item=new MenuItem{Header=count>0?title+"  "+count:title,IsCheckable=true,IsChecked=available&&visible,
    Tag="timeline-track-"+key,IsEnabled=available,MinHeight=30};
   item.ToolTip=available?AgentUi("Hiding a track does not disable its content","隐藏只收起编辑区，不会停用效果"):
    track==TimelineOptionalTrack.CameraMotion?AgentUi("No camera media","无摄像头素材"):AgentUi("No clips","暂无片段");
   ToolTipService.SetShowOnDisabled(item,true);
   item.Click+=(s,e)=>SetTimelineTrackVisibility(track,!visible);
   return item;
  }
  Button TimelineTrackManager(){
   string title=AgentUi("Show tracks","显示轨道");
   var menu=new ContextMenu{Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
   bool camera=HasTimelineCameraMedia;
   int audioCount=Doc.AudioClips.Count(clip=>clip.Duration>0),subtitleCount=Doc.Subtitles.Count;
   int layerCount=Doc.VisualLayerKeys().Length,effectCount=Doc.Overlays.Count(o=>o.Kind!="sticker");
   bool audio=audioCount>0,subtitles=subtitleCount>0,layers=layerCount>0,effects=effectCount>0;
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.Zoom,"zoom",AgentUi("Zoom","缩放"),timelineZoomTrackVisible,Doc.Zooms.Count));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.ScreenMotion,"screen",AgentUi("Screen 3D","屏幕 3D"),ShowScreenTrack,Doc.ScreenMotions.Count));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.CameraMotion,"camera",AgentUi("Camera motion","摄像运动"),timelineCameraTrackVisible,Doc.CameraMoves.Count,camera));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.Effects,"effects",AgentUi("Blur and highlight","柔化与突出"),timelineEffectsVisible,effectCount,effects));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.Subtitles,"subtitles",AgentUi("Subtitles","字幕"),timelineSubtitleTrackVisible,subtitleCount,subtitles));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.Layers,"layers",AgentUi("Visual layers","画面层"),timelineLayersVisible,layerCount,layers));
   menu.Items.Add(TimelineTrackItem(TimelineOptionalTrack.Audio,"audio",AgentUi("Audio","音频"),timelineAudioTrackVisible,audioCount,audio));
   menu.Items.Add(new Separator());
   var showAll=new MenuItem{Header=AgentUi("Show all","全部显示"),Tag="timeline-track-all",
    IsEnabled=!timelineZoomTrackVisible||!ShowScreenTrack||(camera&&timelineCameraTrackVisible==false)||
     (layers&&!timelineLayersVisible)||(effects&&!timelineEffectsVisible)||(audio&&!timelineAudioTrackVisible)||(subtitles&&!timelineSubtitleTrackVisible)};
   showAll.Click+=(s,e)=>{
    timelineZoomTrackVisible=true;
    timelineScreenTrackVisible=true;
    if(camera)timelineCameraTrackVisible=true;
    if(layers)timelineLayersVisible=true;
    if(effects)timelineEffectsVisible=true;
    if(audio)timelineAudioTrackVisible=true;
    if(subtitles)timelineSubtitleTrackVisible=true;
    SaveTimelineTrackVisibility();
    DrawTimeline();
    if(audio)RefreshRecordingWaveformSources();
   };
   menu.Items.Add(showAll);
   var button=new Button{Content=UI.IconLabel("folder",AgentUi("Tracks","轨道"),12),ToolTip=title,Height=32,
    ContextMenu=menu,Style=(Style)Window.FindResource("PlainButton"),Tag="timeline-track-manager"};
   System.Windows.Automation.AutomationProperties.SetName(button,title);
   button.Click+=(s,e)=>{menu.PlacementTarget=button;menu.IsOpen=true;};
   return button;
  }
  static bool ReadWaveformPreference(string path){
   if(String.IsNullOrEmpty(path))return false;
   try{return File.Exists(path)&&File.ReadAllText(path).Trim()=="waveform";}
   catch(IOException){return false;}
   catch(UnauthorizedAccessException){return false;}
  }
  void SaveWaveformPreference(){
   if(String.IsNullOrEmpty(waveformPreferencePath))return;
   try{
    Directory.CreateDirectory(Path.GetDirectoryName(waveformPreferencePath));
    File.WriteAllText(waveformPreferencePath,waveformView?"waveform":"filmstrip");
   }catch(IOException){}
   catch(UnauthorizedAccessException){}
  }
  static double[] ReadWaveform(RecordingWaveSource source,CancellationToken token){
   try{
    using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
     deadline.CancelAfter(TimeSpan.FromSeconds(20));
     var work=deadline.Token;
     Dictionary<string,object> stream;
     using(var probe=Media.Start("ffprobe","-v error -select_streams a:0 -show_entries stream=sample_rate,channels,duration -of json "+
      Media.Q(source.Path),true))
     using(work.Register(()=>{try{if(!probe.HasExited)probe.Kill();}catch{}})){
      var error=probe.StandardError.ReadToEndAsync();
      string text=probe.StandardOutput.ReadToEnd();probe.WaitForExit();
      work.ThrowIfCancellationRequested();
      if(probe.ExitCode!=0)return null;
      var json=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(text);
      stream=((System.Collections.ArrayList)json["streams"]).Cast<Dictionary<string,object>>().FirstOrDefault();
     }
     if(stream==null)return null;
     int channels=Convert.ToInt32(stream["channels"]),rate=Convert.ToInt32(stream["sample_rate"]);
     object rawDuration;
     double duration;
     if(!stream.TryGetValue("duration",out rawDuration)||
      !Double.TryParse(Convert.ToString(rawDuration,System.Globalization.CultureInfo.InvariantCulture),
       System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out duration)||
      !EditDocument.Finite(duration)||duration<=0)
      duration=source.Duration;
     if(channels<1||channels>64||rate<1||duration<=0)return null;
     using(var decoder=Media.Start("ffmpeg","-v error -threads 2 -i "+Media.Q(source.Path)+
      " -map 0:a:0 -af asetpts=PTS-STARTPTS,aresample=async=1:first_pts=0 -c:a pcm_s16le -f s16le pipe:1",true))
     using(work.Register(()=>{try{if(!decoder.HasExited)decoder.Kill();}catch{}})){
      var error=decoder.StandardError.ReadToEndAsync();
      var samples=ReadWaveformPeaks(decoder.StandardOutput.BaseStream,channels,duration*rate,source.SampleCount,work);
      decoder.WaitForExit();
      work.ThrowIfCancellationRequested();
      return decoder.ExitCode==0?samples:null;
     }
    }
   }catch{return null;}
  }
  static double[] ReadWaveformPeaks(Stream pcm,int channels,double sourceFrames,int count,CancellationToken token){
   int frameBytes=channels*2;
   var bytes=new byte[65536+frameBytes];
   var magnitudes=new int[count];
   int pending=0,read;
   long frame=0;
   double framesPerBucket=sourceFrames/count;
   while((read=pcm.Read(bytes,pending,bytes.Length-pending))>0){
    token.ThrowIfCancellationRequested();
    int length=read+pending,end=length-length%frameBytes;
    for(int offset=0;offset<end&&frame<sourceFrames;offset+=frameBytes,frame++){
     int bucket=(int)Math.Min(frame/framesPerBucket,count-1);
     int peak=magnitudes[bucket];
     for(int sample=offset;sample<offset+frameBytes;sample+=2){
      int value=(short)(bytes[sample]|(bytes[sample+1]<<8));
      peak=Math.Max(peak,Math.Abs(value));
     }
     magnitudes[bucket]=peak;
    }
    pending=length-end;
    if(pending>0)Buffer.BlockCopy(bytes,end,bytes,0,pending);
   }
   var peaks=new double[count];
   for(int i=0;i<count;i++){
    double peak=magnitudes[i]/32768d;
    peaks[i]=peak>.012?Math.Pow((peak-.012)/.988,.95):0;
   }
   return peaks;
  }
  static double WaveformDisplayGain(double[] peaks){
   var histogram=new int[256];
   int audibleCount=0;
   foreach(double peak in peaks){
    if(peak<.03)continue;
    histogram[Math.Min((int)(peak*255),255)]++;
    audibleCount++;
   }
   if(audibleCount==0)return 1;
   int cumulative=0,target=Math.Max((int)(audibleCount*.9),1);
   for(int i=0;i<histogram.Length;i++){
    cumulative+=histogram[i];
    if(cumulative<target)continue;
    return EditDocument.Clamp(.90/Math.Max(i/255d,.03),1,12);
   }
   return 1;
  }
  static IEnumerable<AudioClip> RecordingWaveParts(EditDocument doc,Cut cut){
   if(cut.Black){
    var motion=doc.MotionClips.FirstOrDefault(item=>item.MainId==cut.Id&&item.AudioId!=null);
    var sound=motion==null?null:doc.AudioClips.FirstOrDefault(item=>item.Id==motion.AudioId&&item.Duration>0);
    if(sound==null)return Enumerable.Empty<AudioClip>();
    var part=sound.Copy();
    part.PlaybackRate=cut.Speed;
    part.Volume=part.IsMuted?0:part.Volume;
    return new[]{part};
   }
   if(cut.DetachedPrimaryAudio!=null)return Enumerable.Empty<AudioClip>();
   return ProjectAudio.DetachablePrimaryParts(doc,cut);
  }
  IEnumerable<RecordingWaveSource> RecordingWaveSources(EditDocument doc){
   double width=TimelineWidth,px=width/Math.Max(.001,doc.Length),start,end;
   TimelineViewportBounds(width,out start,out end);
   var primary=doc.Cuts.SelectMany(cut=>RecordingWaveParts(doc,cut))
    .Select(part=>new RecordingWaveSource{Path=part.Path,Duration=part.SourceDuration,Needed=true,
     SampleCount=(int)EditDocument.Clamp(part.SourceDuration*240,1024,36000)});
   var separate=doc.AudioClips.Where(clip=>clip.Duration>0&&FlexibleProjectAudio(clip))
    .Select(clip=>new RecordingWaveSource{Path=clip.Path,Duration=clip.SourceDuration,SampleCount=1200,
     Needed=timelineAudioTrackVisible&&clip.Duration*px>=27&&clip.Start*px<end&&clip.End*px>start});
   return primary.Concat(separate).Where(source=>!String.IsNullOrEmpty(source.Path))
    .GroupBy(source=>source.Path,StringComparer.OrdinalIgnoreCase)
    .Where(group=>group.Any(source=>source.Needed))
    .Select(group=>{
     double duration=group.Max(source=>source.Duration);
     return new RecordingWaveSource{Path=group.Key,Duration=duration,
      SampleCount=group.Max(source=>source.SampleCount)};
    });
  }
  static Tuple<long,long,uint,ulong> RecordingWaveVersion(string path){
   try{
    using(var source=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
     WaveFileInformation info;
     if(GetFileInformationByHandle(source.SafeFileHandle,out info)){
      long size=((long)info.SizeHigh<<32)|info.SizeLow;
      long modified=((long)info.Modified.dwHighDateTime<<32)|(uint)info.Modified.dwLowDateTime;
      ulong index=((ulong)info.IndexHigh<<32)|info.IndexLow;
      return Tuple.Create(size,modified,info.VolumeSerial,index);
     }
    }
    var file=new FileInfo(path);
    return file.Exists?Tuple.Create(file.Length,file.LastWriteTimeUtc.ToFileTimeUtc(),0u,0ul):null;
   }catch(IOException){return null;}
   catch(UnauthorizedAccessException){return null;}
  }
  double[] LoadRecordingWaveform(RecordingWaveSource source,Tuple<long,long,uint,ulong> version,CancellationToken token){
   string path=source.Path;
   int sampleCount=source.SampleCount;
   string cachePath=null;
   if(waveformCacheFolder!=null){
    var identity=Path.GetFullPath(path).ToUpperInvariant()+"\0"+
     String.Format(System.Globalization.CultureInfo.InvariantCulture,"{0}:{1}:{2}:{3}:{4}:{5:R}",
      version.Item1,version.Item2,version.Item3,version.Item4,sampleCount,source.Duration);
    using(var hash=SHA256.Create())
     cachePath=Path.Combine(waveformCacheFolder,"wave-v4-"+BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(identity))).Replace("-","")+".bin");
    var cached=ReadCachedWaveform(cachePath,sampleCount);
    if(cached!=null)return cached;
   }
   var wave=ReadWaveform(source,token);
   if(cachePath!=null&&wave!=null&&!token.IsCancellationRequested&&Equals(RecordingWaveVersion(path),version))
    WriteCachedWaveform(cachePath,wave);
   return wave;
  }
  static double[] ReadCachedWaveform(string path,int sampleCount){
   try{
    var file=new FileInfo(path);
    if(!file.Exists)return null;
    if(file.Length==sampleCount*sizeof(double)){
     var wave=new double[sampleCount];
     using(var reader=new BinaryReader(File.OpenRead(path))){
      for(int i=0;i<wave.Length;i++)wave[i]=reader.ReadDouble();
     }
     if(wave.All(value=>EditDocument.Finite(value)&&value>=0&&value<=1)){
      try{File.SetLastWriteTimeUtc(path,DateTime.UtcNow);}catch(IOException){}catch(UnauthorizedAccessException){}
      return wave;
     }
    }
   }catch(IOException){}catch(UnauthorizedAccessException){}
   try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
   return null;
  }
  static void WriteCachedWaveform(string path,double[] wave){
   string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    var folder=Directory.CreateDirectory(Path.GetDirectoryName(path));
    using(var writer=new BinaryWriter(File.Create(temp)))
     foreach(double value in wave)writer.Write(value);
    File.Move(temp,path);
    foreach(var stale in folder.EnumerateFiles("wave-v*-*").Where(file=>file.Extension==".bin"||file.Extension==".png")
     .OrderByDescending(file=>file.LastWriteTimeUtc).Skip(24))
     stale.Delete();
   }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
   finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
  }
  void RefreshRecordingWaveformSources(bool scrolling=false){
   if(Doc==null||thumbnailWork!=null||recordingWorkSuspended||closing||(scrolling&&loadingProjects>0))return;
   if(RecordingWaveSources(Doc).Any(source=>{
    RecordingFilm film;
    return !recordingFilms.TryGetValue(source.Path,out film)||!film.WaveLoaded||
     film.WaveSampleCount!=source.SampleCount||film.WaveSourceDuration!=source.Duration||
     (!scrolling&&!Equals(film.WaveFileVersion,RecordingWaveVersion(source.Path)));
   }))
    LoadThumbnails();
  }
  static bool HasRecordingWaveforms(EditDocument doc){
   return doc.Cuts.Any(cut=>RecordingWaveParts(doc,cut).Any());
  }
  void DrawRecordingWaveViewport(RecordingWaveViewport wave,double viewportStart,double viewportEnd){
   double left=Math.Max(0,viewportStart-wave.Left);
   double right=Math.Min(wave.Width,viewportEnd-wave.Left);
   if(left>=right){left=0;right=0;}
   if(left==wave.VisibleLeft&&right==wave.VisibleRight)return;
   wave.VisibleLeft=left;wave.VisibleRight=right;
   if(left==right){wave.Path.Data=Geometry.Empty;return;}
   double px=wave.Pixels;
   int columns=(int)EditDocument.Clamp(Math.Ceiling((right-left)/(wave.SeparateAudio?3:2)),2,4096);
   double step=(right-left)/columns;
   var peaks=new double[columns];
   bool hasSource=false;
   foreach(var part in wave.Parts){
    RecordingFilm audio;
    if(part.Volume<=0||String.IsNullOrEmpty(part.Path)||!recordingFilms.TryGetValue(part.Path,out audio)||audio.Wave==null)continue;
    hasSource=true;
    var source=audio.Wave;
    double offset=part.Start-wave.Start-left/px;
    int start=Math.Max(0,(int)Math.Floor(offset*px/step));
    int end=Math.Min(columns,(int)Math.Ceiling((offset+part.Duration)*px/step));
    double gain=EditDocument.Clamp(part.Volume,0,1);
    double displayGain=wave.SeparateAudio?1:audio.WaveDisplayGain;
    for(int i=start;i<end;i++){
     double from=Math.Max(0,i*step/px-offset),to=Math.Min(part.Duration,(i+1)*step/px-offset);
     if(to<=from)continue;
     int first=Math.Min(source.Length-1,(int)Math.Max(0,Math.Floor((part.SourceStart+from*part.PlaybackRate)/part.SourceDuration*source.Length)));
     int last=Math.Min(source.Length,Math.Max(first+1,(int)Math.Ceiling((part.SourceStart+to*part.PlaybackRate)/part.SourceDuration*source.Length)));
     for(int column=first;column<last;column++)peaks[i]=Math.Max(peaks[i],Math.Min(source[column]*displayGain,1)*gain);
    }
   }
   if(!hasSource){wave.Path.Data=Geometry.Empty;return;}
   var geometry=new StreamGeometry();
   using(var drawing=geometry.Open()){
    for(int i=0;i<peaks.Length;i++){
     if(!wave.SeparateAudio&&peaks[i]<=0)continue;
     double x=left+(i+.5)*step,amplitude=Math.Max(wave.SeparateAudio ? .5 : 0,peaks[i]*wave.Amplitude);
     drawing.BeginFigure(new Point(x,wave.Center-amplitude),false,false);
     drawing.LineTo(new Point(x,wave.Center+amplitude),true,false);
    }
   }
   geometry.Freeze();
   wave.Path.Data=geometry;
   wave.Path.StrokeThickness=Math.Max(1,step-(wave.SeparateAudio?1:0));
  }

  void PaintFilm(Canvas film,Border box,Cut cut,double px,double segmentStart){
   double width=Math.Max(1,box.Width-2);
   film.Clip=new RectangleGeometry(new Rect(0,0,width,58),8,8);
   RecordingFilm footage;
   recordingFilms.TryGetValue(Doc.RecordingPath(cut),out footage);
   var thumbs=footage==null?null:footage.Frames;
   double duration=cut.SourceLimit(Doc.Duration);
   var parts=RecordingWaveParts(Doc,cut).ToArray();
   const double filmHeight=58;
   double bandHeight=waveformView?54:filmHeight*.26;
   double top=waveformView?2:filmHeight-bandHeight;
   double imageHeight=parts.Length>0?top:filmHeight;
   if(!cut.Black&&!waveformView&&thumbs!=null&&thumbs.Count>0){
    var host=new Canvas{IsHitTestVisible=false};
    film.Children.Add(host);
    timelineFilmstrips.Add(new FilmstripViewport{Host=host,Cut=cut,Frames=thumbs,
     Left=segmentStart*px,Width=box.Width,Height=imageHeight,SourceDuration=duration});
   }
   if(parts.Length>0){
    var background=new Border{Width=width,Height=bandHeight,Background=UI.Brush(dark?"#303436":"#F3F4F3"),IsHitTestVisible=false};
    Canvas.SetTop(background,top);film.Children.Add(background);
    var waveform=new System.Windows.Shapes.Path{Tag="primary-waveform",Stroke=UI.Brush("#858A8E"),IsHitTestVisible=false};
    film.Children.Add(waveform);
    timelineWaves.Add(new RecordingWaveViewport{Path=waveform,Parts=parts,Width=width,
     Center=waveformView?filmHeight*.5:filmHeight-bandHeight*.5,Amplitude=waveformView?filmHeight*.3:bandHeight*.38,
     Start=segmentStart,Left=segmentStart*px,Pixels=px});
   }else if(waveformView){
    var message=UI.Text("无音轨",10,"#858A8E");
    Canvas.SetTop(message,22);Canvas.SetLeft(message,12);film.Children.Add(message);
   }
   if(cut.SourcePath!=null&&!waveformView){
    var caption=UI.Text(Path.GetFileNameWithoutExtension(cut.SourcePath),10,"#FFFFFF");
    caption.TextTrimming=TextTrimming.CharacterEllipsis;
    var name=new Border {Background=UI.Brush("#AA343A3D"),Padding=new Thickness(4,2,4,2),
     MaxWidth=Math.Max(1,box.Width-56),CornerRadius=new CornerRadius(4),Child=caption,IsHitTestVisible=false};
    Canvas.SetTop(name,5);Canvas.SetLeft(name,4);film.Children.Add(name);
   }
  }
  void AddIndependentAudioWaveform(Canvas surface,AudioClip clip,double width,double pixels){
   var part=clip.Copy();
   part.Volume=1;
   var waveform=new System.Windows.Shapes.Path{Tag="audio-waveform:"+clip.Id,Stroke=UI.Brush(dark?"#D5E8DF":"#36524A"),
    Opacity=.35,IsHitTestVisible=false};
   Canvas.SetLeft(waveform,4);
   surface.Children.Add(waveform);
   timelineWaves.Add(new RecordingWaveViewport{Path=waveform,Parts=new[]{part},Width=width-8,Center=14,Amplitude=10,
    Start=clip.Start,Left=clip.Start*pixels+4,Pixels=(width-8)/clip.Duration,SeparateAudio=true});
  }
  void UpdateTimelineViewButtons(){
   UI.Role(Find<Button>("TimelineView"),Control.BackgroundProperty,waveformView?"Well":"SelectedControl");
   UI.Role(Find<Button>("Waveforms"),Control.BackgroundProperty,waveformView?"SelectedControl":"Well");
  }
  void SetTimelineView(bool audio){
   bool changed=waveformView!=audio;
   waveformView=audio;
   UpdateTimelineViewButtons();
   if(changed)SaveWaveformPreference();
   DrawTimeline();
   RefreshRecordingWaveformSources();
  }
 }
}
