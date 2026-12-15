using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DogSC.Windows;
using D=System.Drawing;
using Imaging=System.Drawing.Imaging;
using Path=System.IO.Path;

namespace DogSC.Replica {
 static partial class UI {
  public static Brush Brush(string color){return (Brush)new BrushConverter().ConvertFromString(color);}
  public static TextBlock Text(string s,double size=12,string color="#363B3E"){var text=new TextBlock {Text=s,FontSize=size,Foreground=Brush(color),TextWrapping=TextWrapping.Wrap};if(color=="#363B3E")text.SetResourceReference(TextBlock.ForegroundProperty,"Ink");else if(color!="#FFFFFF"&&color!="#000000"){var c=(Color)ColorConverter.ConvertFromString(color);if(Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B))<45)text.SetResourceReference(TextBlock.ForegroundProperty,c.R<70?"Ink":c.R<130?"Secondary":"Muted");}return text;}
  public static Button Button(string text,Action action){var b=new Button {Content=text,Margin=new Thickness(0,3,0,3)};b.Click+=(s,e)=>action();return b;}
  public static IEnumerable<T> Descendants<T>(DependencyObject root) where T:DependencyObject {foreach(object child in LogicalTreeHelper.GetChildren(root)){var node=child as DependencyObject;if(node==null)continue;if(node is T)yield return (T)node;foreach(var nested in Descendants<T>(node))yield return nested;}}
  public static BitmapSource Image(byte[] bytes){using(var s=new MemoryStream(bytes)){var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.StreamSource=s;image.EndInit();image.Freeze();return image;}}
  public static BitmapSource Image(D.Bitmap bitmap){var r=new D.Rectangle(0,0,bitmap.Width,bitmap.Height);var data=bitmap.LockBits(r,Imaging.ImageLockMode.ReadOnly,Imaging.PixelFormat.Format32bppArgb);try{var result=BitmapSource.Create(bitmap.Width,bitmap.Height,96,96,PixelFormats.Bgra32,null,data.Scan0,data.Stride*data.Height,data.Stride);result.Freeze();return result;}finally{bitmap.UnlockBits(data);}}
  public static void SaveImage(FrameworkElement element,string path){element.UpdateLayout();var bitmap=new RenderTargetBitmap((int)element.ActualWidth,(int)element.ActualHeight,96,96,PixelFormats.Pbgra32);var visual=new DrawingVisual();using(var dc=visual.RenderOpen()){dc.DrawRectangle(Brushes.White,null,new Rect(0,0,element.ActualWidth,element.ActualHeight));dc.DrawRectangle(new VisualBrush(element),null,new Rect(0,0,element.ActualWidth,element.ActualHeight));}bitmap.Render(visual);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var f=File.Create(path))encoder.Save(f);}
  public static string Time(double t){return TimeSpan.FromSeconds(Math.Max(0,t)).ToString(@"mm\:ss\.ff");}
  public static FrameworkElement Icon(string name,double size=18){
   var shapes=new Dictionary<string,string>{
    {"eye-off","M2,3 L22,21 M3,10 Q5,7 7,6 M11,5 Q18,5 22,12 L19,16 M16,18 Q8,22 2,12 L3,10 M9,10 Q7,16 14,15 M12,9 Q16,9 15,13"},
    {"caption","M2,5 H22 V19 H2 Z M5,11 H10 M13,11 H19 M5,15 H8 M11,15 H19"},
    {"folder","M2,6 L9,6 11,8 22,8 22,20 2,20 Z M2,6 L2,4 9,4 11,6 20,6 20,8"},
    {"picture","M3,5 L21,5 21,20 3,20 Z M5,17 L10,11 14,15 17,12 21,17 M7,8 L7.1,8"},
    {"opening","M4,6 L20,6 20,21 4,21 Z M7,3 L17,3 M12,10 L12,17 M9,13.5 L15,13.5"},
    {"motion","M8,3 L3,3 3,8 M16,3 L21,3 21,8 M3,16 L3,21 8,21 M21,16 L21,21 16,21"},
    {"cursor","M4,2 L19,15 12,15 9,22 Z"},
    {"camera","M3,6 L15,6 15,18 3,18 Z M15,10 L22,6 22,18 15,14"},
    {"sound","M3,9 L7,9 12,4 12,20 7,15 3,15 Z M16,8 Q20,12 16,16 M19,4 Q26,12 19,20"},
    {"mic","M9,4 Q12,-1 15,4 L15,12 Q12,17 9,12 Z M6,10 L6,13 Q12,23 18,13 L18,10 M12,19 L12,23 M8,23 L16,23"},
    {"monitor","M2,3 L22,3 22,17 2,17 Z M12,17 L12,22 M7,22 L17,22"},
    {"window","M3,4 L21,4 21,21 3,21 Z M3,9 L21,9 M6,6.5 L6.1,6.5 M9,6.5 L9.1,6.5"},
    {"export","M8,9 L4,9 4,22 20,22 20,9 16,9 M12,16 L12,1 M8,5 L12,1 16,5"},
    {"undo","M9,5 L3,11 9,17 M3,11 L15,11 Q24,11 21,19"},
    {"redo","M15,5 L21,11 15,17 M21,11 L9,11 Q0,11 3,19"},
    {"play","M7,3 L21,12 7,21 Z"}, {"pause","M8,4 L8,20 M16,4 L16,20"},
    {"cut","M10,10 L21,3 M10,14 L21,21 M3,5 C-1,5 -1,11 4,11 C9,11 9,5 3,5 M3,13 C-1,13 -1,19 4,19 C9,19 9,13 3,13"},
    {"trash","M5,7 L6,22 18,22 19,7 M3,5 L21,5 M9,5 L9,2 15,2 15,5 M10,10 L10,18 M14,10 L14,18"},
    {"sun","M8,12 A4,4 0 1 0 16,12 A4,4 0 1 0 8,12 M12,1 L12,4 M12,20 L12,23 M1,12 L4,12 M20,12 L23,12 M4,4 L6,6 M18,18 L20,20 M4,20 L6,18 M18,6 L20,4"},
    {"previous","M5,5 L5,19 M19,5 L8,12 19,19 Z"},{"next","M19,5 L19,19 M5,5 L16,12 5,19 Z"},
    {"pencil","M4,17 L4,21 8,21 21,8 17,4 Z M15,6 L19,10"},{"info","M2,12 A10,10 0 1 0 22,12 A10,10 0 1 0 2,12 M12,11 L12,17 M12,7 L12,7.1"},{"close","M5,5 L19,19 M19,5 L5,19"},
    {"minimize","M5,12 L19,12"},{"maximize","M5,5 L19,5 19,19 5,19 Z"},{"plus","M12,5 L12,19 M5,12 L19,12"},
    {"chevron","M6,9 L12,15 18,9"},{"left","M15,5 L8,12 15,19"},{"right","M9,5 L16,12 9,19"},
    {"layout","M3,5 L21,5 21,19 3,19 Z M8,5 L8,19"},{"background","M12,3 L22,8 12,13 2,8 Z M2,12 L12,17 22,12 M2,16 L12,21 22,16"},
    {"frame","M3,5 L21,5 21,19 3,19 Z M3,9 L21,9 M6,7 L6.1,7 M9,7 L9.1,7"},
    {"sticker","M4,4 L20,4 20,14 14,20 4,20 Z M14,20 L14,14 20,14 M7,8 L7.1,8 M8,15 L11,11 14,13"},
    {"soften","M8,3 L3,3 3,8 M16,3 L21,3 21,8 M3,16 L3,21 8,21 M21,16 L21,21 16,21 M9,9 L15,9 15,15 9,15 Z"},
    {"sliders","M3,6 L9,6 M15,6 L21,6 M3,12 L14,12 M18,12 L21,12 M3,18 L5,18 M11,18 L21,18 M9,3 L9,9 15,9 15,3 Z M14,9 L14,15 18,15 18,9 Z M5,15 L5,21 11,21 11,15 Z"},
    {"presets","M3,5 L11,5 11,13 3,13 Z M15,5 L22,5 22,10 15,10 Z M15,14 L22,14 22,20 15,20 Z M3,17 L11,17"},
    {"snap","M6,4 L6,13 Q6,21 12,21 Q18,21 18,13 L18,4 M4,4 L8,4 M16,4 L20,4 M6,8 L6,11 M18,8 L18,11"},
    {"target","M5,12 A7,7 0 1 0 19,12 A7,7 0 1 0 5,12 M12,1 L12,7 M12,17 L12,23 M1,12 L7,12 M17,12 L23,12"},
    {"cube","M12,2 L22,7 22,17 12,22 2,17 2,7 Z M2,7 L12,12 22,7 M12,12 L12,22 M12,2 L12,12"},
    {"device","M7,2 L17,2 17,22 7,22 Z M10,5 L14,5 M11,19 L13,19"},{"record","M6,12 A6,6 0 1 0 18,12 A6,6 0 1 0 6,12"},{"stop","M5,5 L19,5 19,19 5,19 Z"}
   };string geometry; if(!shapes.TryGetValue(name,out geometry))geometry=shapes["window"];
   var path=new System.Windows.Shapes.Path {Data=Geometry.Parse(geometry),StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};path.SetBinding(System.Windows.Shapes.Path.StrokeProperty,new System.Windows.Data.Binding("Foreground"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor,typeof(Control),1)});if(name=="play"||name=="record")path.SetBinding(System.Windows.Shapes.Path.FillProperty,new System.Windows.Data.Binding("Stroke"){Source=path});
   var canvas=new Canvas {Width=24,Height=24};canvas.Children.Add(path);return new Viewbox {Width=size,Height=size,Child=canvas,Margin=new Thickness(0,0,0,0)};
  }
  public static object IconLabel(string kind,string text="",double size=16){var panel=new StackPanel {Orientation=Orientation.Horizontal};panel.Children.Add(Icon(kind,size));if(text!="")panel.Children.Add(new TextBlock {Text=text,Margin=new Thickness(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});return panel;}
 }
 public partial class Studio {
  public Window Window; public EditDocument Doc; public string FilePath;public readonly MemoController Memo;
  readonly Stack<string> undo=new Stack<string>(),redo=new Stack<string>();
  readonly System.Windows.Controls.Image preview;readonly StackPanel inspector;readonly Canvas timeline;
  readonly MediaPlayer audio=new MediaPlayer();MediaPlayer mixedPlayback;
  double position;int selectedCut=-1,selectedZoom=-1;string tab="画面",frameTab="布局";bool dirty,dark,playing,snap=true,closing;
  CancellationTokenSource playback;RecorderWindow recorder;MotionEvaluator motion;
  DispatcherTimer timelineHoverTimer;
  double? requestedHover,visibleHover;
  Line timelineHoverLine,cutToolGuide;
  double? cutToolHoverTime;
  Point? cutToolPress;
  EditDocument cutToolProject;
  long cutToolRevision;
  int renderVersion, displayedPreviewVersion=-1;bool rendering;byte[] cachedFrame;double cachedTime=-100;string cachedSource="";internal int playbackTestDelay;
  public Studio(string memoFile=null,string waveformPreferenceFile=null,string waveformCache=null) {
   waveformPreferencePath=waveformPreferenceFile;
   waveformCacheFolder=waveformCache;
   waveformView=ReadWaveformPreference(waveformPreferencePath);
   string interfaceFile=Path.GetFullPath(Path.Combine(Media.Root,"Editor.xaml"));using(var source=File.OpenRead(interfaceFile))Window=(Window)XamlReader.Load(source,new ParserContext {BaseUri=new Uri(interfaceFile)});EditorLanguage.ApplyChrome(Window);
   Memo=new MemoController(memoFile);
   try {var fonts=Fonts.GetFontFamilies(new Uri(Path.GetFullPath(Path.Combine(Media.Root,"../Resources/Fonts"))+"/"));var font=fonts.FirstOrDefault();if(font!=null)Window.FontFamily=font;}catch{}
   preview=Find<System.Windows.Controls.Image>("Preview");inspector=Find<StackPanel>("Inspector");timeline=Find<Canvas>("TimelineHost");timeline.Focusable=true;
   UpdateTimelineViewButtons();
   InitializeEffects();
   InitializeMotionElementPicking();
   Find<Border>("TitleBar").MouseLeftButtonDown+=(s,e)=>{if(!UI.InteractiveSource(e.OriginalSource as DependencyObject)&&(e.Source is TextBlock||e.Source is Border||e.Source is Grid)){if(e.ClickCount==2)ToggleMax();else Window.DragMove();}};
   Bind("Close",()=>Window.Close());Bind("Minimize",()=>Window.WindowState=WindowState.Minimized);Bind("Maximize",ToggleMax);
   Bind("EmptyImport",Open);Bind("EmptyRecord",Record);Bind("NewRecording",Record);Bind("ProjectMenu",ProjectMenu);Bind("Rename",Rename);
   Bind("Undo",()=>History(false));Bind("Redo",()=>History(true));Bind("Play",()=>{if(playing)Pause();else Play();});Bind("Previous",()=>Seek(0));Bind("Next",()=>{if(Doc!=null)Seek(Math.Max(0,Doc.Length-.04));});
   Find<System.Windows.Controls.Primitives.ToggleButton>("TimelineCutTool").Click+=(s,e)=>SetTimelineCutTool(!timelineCutTool);
   Bind("Split",Split);Bind("Delete",Delete);Bind("MoveLeft",()=>MoveCut(-1));Bind("MoveRight",()=>MoveCut(1));Bind("AddZoom",AddZoom);
   Bind("Export",Export);Bind("Presets",Presets);Bind("Ratio",Ratios);Bind("FitCanvas",()=>{if(Doc!=null){Checkpoint();Doc.Style.Scale=1;Doc.Style.X=Doc.Style.Y=.5;Changed();BuildInspector();}});
   Bind("Theme",Theme);Bind("Snap",()=>{snap=!snap;Find<Button>("Snap").Background=UI.Brush(snap?"#E3F2EB":"#F4F4F5");});
   InitializeTimelineZoomPreference();
   var timelineScroll=Find<ScrollViewer>("TimelineScroll");
   timelineScroll.PreviewMouseWheel+=TimelineZoomWheel;
   timeline.MouseRightButtonUp+=(s,e)=>{if(ActiveRecordingCrop!=null){e.Handled=true;return;}OpenTimelineClipboardMenu(timeline,null,e);};
   timeline.PreviewMouseLeftButtonDown+=(s,e)=>{
    if(ActiveRecordingCrop!=null){e.Handled=true;return;}
    if(ProjectMediaHasKeyboardOwner(Keyboard.FocusedElement))timeline.Focus();
    if(timelineCutTool&&Doc!=null){
     var point=VisualDragPointer(e);
     if(point.Y>=RecordingLaneTop){
      e.Handled=true;
      if(!mcpExporting&&timeline.CaptureMouse()){
       cutToolPress=point;cutToolProject=Doc;cutToolRevision=mcpRevision;
      }
      return;
     }
    }
    var pressedLane=e.OriginalSource as Border;
    if((Keyboard.Modifiers&ModifierKeys.Control)==0&&(pressedLane==null||!Equals(pressedLane.Tag,"MotionCreationLane")))primaryClipboardExtras.Clear();
   };
   timelineScroll.ScrollChanged+=(s,e)=>{
    PaintTimelineOverviewPosition();
    if(e.HorizontalChange!=0||e.ViewportWidthChange!=0||e.ExtentWidthChange!=0){
     RefreshTimelineViewport();
     RefreshRecordingWaveformSources(true);
    }
   };
   InitializeTimelineOverview();
   Window.SizeChanged+=(s,e)=>DrawTimeline();Find<Grid>("Stage").SizeChanged+=(s,e)=>{if(Doc!=null&&!playing)RefreshPreview();};Window.AllowDrop=true;Window.Drop+=async(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null&&files.Length>0)await Load(files[0]);};
   Window.PreviewKeyDown+=async(s,e)=>{
    var key=e.Key==Key.System?e.SystemKey:e.Key;
    if(recordingCropDraft!=null&&key==Key.Escape){FinishRecordingCrop(false);e.Handled=true;return;}
    if(ActiveRecordingCrop!=null&&key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None){
     var focused=Keyboard.FocusedElement as ComboBox;
     if(focused==null||!focused.IsDropDownOpen){FinishRecordingCrop(true);e.Handled=true;return;}
    }
    if(key==Key.Escape&&motionMarquee!=null){CancelMotionMarquee();e.Handled=true;return;}
    if(key==Key.Escape&&motionElementDrag!=null){CancelMotionElementDrag();e.Handled=true;return;}
    if(key==Key.Escape&&cancelPrimaryDrag!=null){var cancel=cancelPrimaryDrag;cancelPrimaryDrag=null;cancel();e.Handled=true;return;}
    var modifiers=Keyboard.Modifiers;
    var shortcut=EditorShortcut(key,modifiers);
    if(shortcut=="help"&&(key==Key.F1||modifiers==ModifierKeys.Control)){ShowShortcutReference();e.Handled=true;return;}
    var keyTarget=e.OriginalSource as IInputElement??Keyboard.FocusedElement;
    if(keyTarget is TextBox||keyTarget is Slider||keyTarget is ComboBox||UI.PresentedKeyTarget(keyTarget))return;
    if(ActiveRecordingCrop!=null&&shortcut!=null){e.Handled=true;return;}
    if(TryProjectMediaDelete(key,modifiers,keyTarget,e.IsRepeat)){e.Handled=true;return;}
    if(Doc!=null&&ActiveRecordingCrop==null&&modifiers==ModifierKeys.None&&!e.IsRepeat&&
     !ProjectMediaHasKeyboardOwner(keyTarget)&&(key==Key.A||key==Key.B||key==Key.Escape&&timelineCutTool)){
     SetTimelineCutTool(key==Key.B);e.Handled=true;return;
    }
    if(Keyboard.FocusedElement is Button&&key==Key.Space)return;
    Task motionKey;
    if(TryMotionElementShortcut(key,modifiers,Keyboard.FocusedElement,out motionKey)){
     e.Handled=true;
     try{await motionKey;}catch(ArgumentException ex){Status(ex.Message);}
     return;
    }
    if(shortcut==null)return;
    switch(shortcut){
     case "help":ShowShortcutReference();break;
     case "open":Open();break;
     case "save":Save();break;
     case "undo":History(false);break;
     case "redo":History(true);break;
     case "split":Split();break;
     case "trimstart":TrimTimelineAtPlayhead(true);break;
     case "trimend":TrimTimelineAtPlayhead(false);break;
     case "delete":Delete();break;
     case "export":Export();break;
     case "selectedexport":ExportSelectedCut();break;
     case "ai":OpenEditorAgentChat();break;
     case "whole":ShowProgramInspector();break;
     case "media":if(tab==ProjectMediaLibraryTab)ShowProgramInspector();else OpenProjectMediaLibrary();break;
     case "import":OpenRecordingLibrary();ChooseRecordingSource();break;
     case "play":if(playing)Pause();else Play();break;
     case "back":NudgePlayhead(-1);break;
     case "forward":NudgePlayhead(1);break;
     case "back5":NudgePlayhead(-5);break;
     case "forward5":NudgePlayhead(5);break;
     case "copy":e.Handled=CopyTimelineEffect();return;
     case "paste":e.Handled=TryPasteCanvasSticker()||PasteTimelineEffect(false);return;
     case "properties":e.Handled=PasteTimelineEffect(true);return;
    }
    e.Handled=true;
   };
   Window.Closed+=(s,e)=>{SaveTimelineZoomPreference();CancelLocalCaptions();StopMcp();};
   Window.Closing+=(s,e)=>{if(closing)return;if(recorder!=null&&recorder.IsRecording){e.Cancel=true;AppDialogs.Notice(Window,"正在录制","请先停止录制，素材保存完成后再关闭。 ");return;}if(!MayDiscard()){e.Cancel=true;return;}Pause();audio.Close();Memo.Shutdown();if(recorder!=null)recorder.Close();closing=true;};
   foreach(string name in new[]{"ProjectMenu","Ratio","Presets"})UI.MenuKeyboardEntry(Find<Button>(name));
   Find<Button>("ProjectMenu").Content=UI.IconLabel("folder");Find<Button>("Undo").Content=UI.IconLabel("undo");Find<Button>("Redo").Content=UI.IconLabel("redo");LocalizeToolbar();Find<Button>("Split").Content=UI.IconLabel("cut");Find<Button>("Delete").Content=UI.IconLabel("trash");Find<Button>("Theme").Content=UI.IconLabel("sun");
   timelineHoverTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(75)};
   timelineHoverTimer.Tick+=(s,e)=>{
    timelineHoverTimer.Stop();
    if(!requestedHover.HasValue||Doc==null||playing||ActiveRecordingCrop!=null||!timeline.IsMouseOver||Mouse.Captured!=null)return;
    visibleHover=requestedHover;PaintTimelineHoverLine();RefreshPreview();
   };
   timeline.PreviewMouseLeftButtonUp+=(s,e)=>{
    if(!cutToolPress.HasValue)return;
    var origin=cutToolPress.Value;
    var point=VisualDragPointer(e);
    bool valid=ReferenceEquals(cutToolProject,Doc)&&cutToolRevision==mcpRevision;
    cutToolPress=null;cutToolProject=null;
    timeline.ReleaseMouseCapture();e.Handled=true;
    try{
     if(valid&&!mcpExporting&&(point-origin).Length<4&&point.Y>=RecordingLaneTop&&point.Y<timeline.Height)
      CutTimelineWithTool(point);
    }catch(Exception ex){Error(ex);}
    finally{ClearCutToolHover();}
   };
   timeline.LostMouseCapture+=(s,e)=>{cutToolPress=null;cutToolProject=null;};
   timeline.MouseMove+=TimelineHoverMove;
   timeline.MouseLeave+=(s,e)=>ClearTimelineHover(true);
   Window.Deactivated+=(s,e)=>ClearTimelineHover(true);
   Window.Closed+=(s,e)=>ClearTimelineHover(false);
   timeline.AllowDrop=true;
   timeline.PreviewDragEnter+=(s,e)=>HandleLibraryDrag(e,false);
   timeline.PreviewDragOver+=(s,e)=>HandleLibraryDrag(e,false);
   timeline.PreviewDrop+=(s,e)=>HandleLibraryDrag(e,true);
   timeline.DragLeave+=(s,e)=>ClearRecordingDropHint();
   Window.DragOver+=(s,e)=>{if(activeLibraryDrag!=null){e.Effects=DragDropEffects.None;e.Handled=true;}};
   timeline.MouseMove+=(s,e)=>{if(Doc!=null&&!timelineCutTool&&e.LeftButton==MouseButtonState.Pressed&&Mouse.Captured==null){Pause();position=EditDocument.Clamp(e.GetPosition(timeline).X/TimelineWidth*Doc.Length,0,Math.Max(0,Doc.Length-.001));Update();DrawPlayhead();RefreshPreview();}};
   InitializePolish();BuildRail();BuildInspector();Update();
  }
  public T Find<T>(string name) where T:class{return Window.FindName(name) as T;}
  void Bind(string name,Action action){Find<Button>(name).Click+=(s,e)=>{
   if(ActiveRecordingCrop!=null&&CropBlockedButtons.Contains(name))return;
   try{action();}catch(Exception ex){Error(ex);}
  };}
  void ToggleMax(){Window.WindowState=Window.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;}
  void Status(string s){Find<TextBlock>("Status").Text=s;}
  void Error(Exception ex){Status("操作失败："+ex.Message);AppDialogs.Notice(Window,"操作失败",ex.Message);}
  bool MayDiscard(){if(!dirty)return true;var r=AppDialogs.Unsaved(Window,Doc==null?"未命名项目":Doc.Name);return r=="save"?Save():r=="discard";}
  void Checkpoint(){if(Doc==null)return;Pause();undo.Push(Doc.Serialize());redo.Clear();dirty=true;}
  void Changed(){if(Doc==null)return;mcpRevision++;InvalidateSpeechIfChanged();ProjectMotion.TrimToProgram(Doc);ProjectAudio.TrimToProgram(Doc);ProjectVideo.TrimToProgram(Doc);Doc.Subtitles.RemoveAll(c=>c.Start>=Doc.Length);foreach(var cue in Doc.Subtitles)cue.End=Math.Min(cue.End,Doc.Length);RefreshInspectorSummaries();dirty=true;Doc.ScreenMotions.RemoveAll(c=>c.Start>=Doc.Length);foreach(var c in Doc.ScreenMotions)c.End=Math.Min(c.End,Doc.Length);if(selectedScreen>=Doc.ScreenMotions.Count)selectedScreen=-1;Doc.Zooms.RemoveAll(z=>z.Start>=Doc.Length);foreach(var z in Doc.Zooms)z.End=Math.Min(z.End,Doc.Length);Doc.Overlays.RemoveAll(o=>o.Start>=Doc.Length);foreach(var o in Doc.Overlays)o.End=Math.Min(o.End,Doc.Length);if(selectedOverlay>=Doc.Overlays.Count)selectedOverlay=-1;if(motion!=null)motion.Dispose();motion=new MotionEvaluator(Doc);position=Math.Min(position,Math.Max(0,Doc.Length-.001));Update();DrawTimeline();RefreshPreview();DrawEffectGuides();RefreshRecordingWaveformSources();}
  void History(bool forward){var from=forward?redo:undo;var to=forward?undo:redo;if(Doc==null||from.Count==0)return;Pause();to.Push(Doc.Serialize());Doc=EditDocument.Deserialize(from.Pop());primaryClipboardExtras.Clear();selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;Changed();BuildInspector();}
  public async Task Load(string path){
   if(!MayDiscard())return;Pause();Status("正在打开…");loadingProjects++;try{
    EditDocument d;string saved=null;bool repair=false;
    string mac=FindMacProjectPackage(path);
    if(mac!=null)d=await Task.Run(()=>OpenMacTimeline(mac));
    else if(Path.GetExtension(path).Equals(".dogscwin",StringComparison.OrdinalIgnoreCase)){
     string json=File.ReadAllText(path);if(json.Contains("dogsc-windows-editor")){
      d=EditDocument.ReadProject(path,json);
      var missing=d.MissingRelinkableMedia();
      d.Validate(missing.Count==0?null:missing);
      repair=missing.Count!=0;saved=path;
     }
     else {var old=Project.Load(path);d=await Task.Run(()=>StudioMedia.Import(Path.Combine(Path.GetDirectoryName(path),old.Video)));d.Pointer=old.Pointer;d.GenerateZooms();}
    }else d=await Task.Run(()=>StudioMedia.Import(path));
    SaveTimelineZoomPreference();
    Doc=d;primaryClipboardExtras.Clear();ResetMcpProject();FilePath=saved;undo.Clear();redo.Clear();dirty=mac!=null;position=0;selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;cachedFrame=null;recordingFilms.Clear();if(motion!=null)motion.Dispose();motion=new MotionEvaluator(Doc);
    RestoreTimelineZoomPreference();
    audio.Open(new Uri(Doc.Source));audio.Volume=Doc.Style.RecordingGain;audio.MediaFailed+=(s,e)=>Status("音频预览不可用；视频预览与导出仍可使用。");
    Update();BuildInspector();DrawTimeline();
    if(repair){
     preview.Source=null;
     OpenProjectMediaLibrary();
     Status("项目素材缺失。请在项目素材库逐个重新关联。");
     return;
    }
    await RequestPreview();if(mac!=null)Status((d.RecoveredMacPreviousRevision?
     AgentUi("Recovered a Windows copy from the previous Mac revision. ","已从 Mac 上一版本恢复到 Windows 副本。"):"")+(d.MacDroppedSourceSegments>0
     ? AgentUi("Imported a Windows copy. Skipped missing recording clips: ","已转成 Windows 副本，跳过缺失录像片段：")+d.MacDroppedSourceSegments
     : (d.RecoveredMacPreviousRevision?AgentUi("Original project unchanged.","原项目未修改。"):AgentUi("Mac project imported as a Windows copy. The original is unchanged.","已打开 Windows 副本，原 Mac 项目未修改。")))+(d.Cuts.Any(c=>c.VideoSoundUnavailable)||d.MotionClips.Any(m=>m.SoundtrackUnavailable)?
     AgentUi(" Silent clips with unavailable soundtracks: "," \u4f34\u97f3\u4e0d\u53ef\u7528\u7684\u9759\u97f3\u7247\u6bb5\u6570\uff1a")+(d.Cuts.Count(c=>c.VideoSoundUnavailable)+d.MotionClips.Count(m=>m.SoundtrackUnavailable)):""));
    else Status("已打开 · "+Doc.Width+" × "+Doc.Height+" · "+UI.Time(Doc.Duration));LoadThumbnails();
   }catch(Exception ex){Error(ex);}finally{loadingProjects--;}
  }
  public void SetDocument(EditDocument d){SaveTimelineZoomPreference();Doc=d;RestoreTimelineZoomPreference();primaryClipboardExtras.Clear();ResetMcpProject();motion=new MotionEvaluator(d);position=0;dirty=false;recordingFilms.Clear();Update();BuildInspector();DrawTimeline();RefreshPreview();LoadThumbnails();}
  async void LoadThumbnails(){
   if(Doc==null||recordingWorkSuspended)return;
   if(thumbnailWork!=null)thumbnailWork.Cancel();
   var work=new CancellationTokenSource();
   thumbnailWork=work;
   var token=work.Token;
   thumbnailJobs++;
   var doc=Doc;
   var sources=doc.Cuts.Where(c=>!c.Black).GroupBy(doc.RecordingPath,StringComparer.OrdinalIgnoreCase)
    .Select(g=>new {Path=g.Key,Duration=g.First().SourceLimit(doc.Duration)}).ToArray();
   var audioSources=RecordingWaveSources(doc).ToArray();
   try{
    foreach(var source in sources){
     token.ThrowIfCancellationRequested();
     RecordingFilm film;
     if(!recordingFilms.TryGetValue(source.Path,out film))
      recordingFilms.Add(source.Path,film=new RecordingFilm());
     try{
      for(int i=film.Frames.Count;i<8;i++){
       double time=Math.Max(0,Math.Min(source.Duration-.05,source.Duration*i/8));
       var bitmap=await Task.Run(()=>UI.Image(StudioMedia.Frame(source.Path,time,200,token)));
       token.ThrowIfCancellationRequested();
       film.Frames.Add(bitmap);
       DrawTimeline();
      }
     }catch(Exception){token.ThrowIfCancellationRequested();}
    }
    foreach(var source in audioSources){
     token.ThrowIfCancellationRequested();
     string path=source.Path;
     RecordingFilm film;
     if(!recordingFilms.TryGetValue(path,out film))recordingFilms.Add(path,film=new RecordingFilm());
     var fileVersion=RecordingWaveVersion(path);
     if(film.WaveLoaded&&film.WaveSampleCount==source.SampleCount&&film.WaveSourceDuration==source.Duration&&
      Equals(film.WaveFileVersion,fileVersion))continue;
     if(film.Wave!=null){
      film.Wave=null;
      DrawTimeline();
     }
     var wave=fileVersion==null?null:await Task.Run(()=>LoadRecordingWaveform(source,fileVersion,token));
     token.ThrowIfCancellationRequested();
     film.Wave=wave;
     film.WaveDisplayGain=wave==null?1:WaveformDisplayGain(wave);
     film.WaveFileVersion=fileVersion;
     film.WaveSampleCount=source.SampleCount;
     film.WaveSourceDuration=source.Duration;
     film.WaveLoaded=true;
     DrawTimeline();
    }
   }catch(OperationCanceledException){}finally{
    thumbnailJobs--;
    bool current=thumbnailWork==work;
    if(current)thumbnailWork=null;
    work.Dispose();
    if(current&&!token.IsCancellationRequested)RefreshRecordingWaveformSources();
   }
  }
  async void Open(){var dlg=new Microsoft.Win32.OpenFileDialog {Filter="视频或 Windows 项目|*.mp4;*.mov;*.mkv;*.webm;*.dogscwin|Mac DogSC (project.json)|project.json|所有文件|*.*"};if(dlg.ShowDialog(Window)==true)await Load(dlg.FileName);}
  async void AppendRecording(){
   if(Doc==null)return;
   var dialog=new Microsoft.Win32.OpenFileDialog {Filter="视频|*.mp4;*.mov;*.mkv;*.webm"};
   if(dialog.ShowDialog(Window)!=true)return;
   try{await AppendRecording(dialog.FileName);}catch(Exception error){Error(error);}
  }
  internal async Task AppendRecording(string path){
   var project=Doc;
   var revision=mcpRevision;
   var media=await Task.Run(()=>StudioMedia.Import(path));
   if(Doc!=project||mcpRevision!=revision)
    throw new InvalidOperationException("打开的项目已改变，请重新添加素材。");
   Pause();
   Checkpoint();
   double start=Doc.Length;
   Doc.Cuts.Add(CreateRecordingCut(media));
   Changed();
   Seek(start);LoadThumbnails();
   BuildInspector();
  }
  const string RecordingLibraryTab="\u5f55\u5236\u7d20\u6750\u5e93";
  bool importingRecordingSource, updatingRecordingFavorite;
  string recordingFavoritesTestFolder;
  string RecordingFavoritesFolder {get{return recordingFavoritesTestFolder??Path.Combine(MediaHome,"recording-favorites");}}

  public sealed class RecordingFavorite {
   public string Identity,Name,Media;
  }

  static string RecordingFavoriteKey(string identity){
   using(var sha=System.Security.Cryptography.SHA256.Create())
    return BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(identity))).Replace("-","").ToLowerInvariant();
  }

  static string RecordingFavoriteIndex(string folder,string identity){
   return Path.Combine(folder,RecordingFavoriteKey(identity)+".favorite.json");
  }

  static string RecordingFavoritePath(string folder,RecordingFavorite favorite){
   if(string.IsNullOrWhiteSpace(favorite.Media)||Path.IsPathRooted(favorite.Media))
    throw new ArgumentException("Invalid favorite media reference.");
   return EditDocument.ResolveProjectMedia(Path.Combine(folder,"catalog.json"),favorite.Media,"recordings");
  }

  static RecordingFavorite[] ReadRecordingFavorites(string folder){
   if(!Directory.Exists(folder))return new RecordingFavorite[0];
   var favorites=new List<RecordingFavorite>();
   foreach(string index in Directory.GetFiles(folder,"*.favorite.json")){
    try{
     var f=EditDocument.Serializer().Deserialize<RecordingFavorite>(File.ReadAllText(index));
     if(f!=null&&!string.IsNullOrWhiteSpace(f.Identity)&&!string.IsNullOrWhiteSpace(f.Name)&&
       String.Equals(index,RecordingFavoriteIndex(folder,f.Identity),StringComparison.OrdinalIgnoreCase)){
      RecordingFavoritePath(folder,f);
      favorites.Add(f);
     }
    }catch(ArgumentException){}catch(InvalidOperationException){}catch(IOException){}catch(UnauthorizedAccessException){}
   }
   return favorites.OrderBy(f=>f.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(f=>f.Identity,StringComparer.Ordinal).ToArray();
  }

  static void SetRecordingFavorite(string folder,string identity,string name,string source,bool favorite){
   string index=RecordingFavoriteIndex(folder,identity);
   // Keep shared, content-addressed cache bytes: an import can still be copying them.
   if(!favorite){if(File.Exists(index))File.Delete(index);return;}
   if(!File.Exists(source))throw new FileNotFoundException("Recording source not found.",source);
   string media=EditDocument.ProjectMediaReference(Path.Combine(folder,"catalog.json"),source,"recordings");
   var entry=new RecordingFavorite{Identity=identity,Name=name,Media=media};
   if(!File.Exists(RecordingFavoritePath(folder,entry)))throw new IOException("The favorite's media copy is missing.");
   string temporary=index+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    File.WriteAllText(temporary,EditDocument.Serializer().Serialize(entry),new System.Text.UTF8Encoding(false));
    if(File.Exists(index))File.Replace(temporary,index,null);else File.Move(temporary,index);
   }finally{if(File.Exists(temporary))File.Delete(temporary);}
  }

  async Task SetRecordingFavoriteForLibrary(string identity,string name,string source,bool favorite){
   if(updatingRecordingFavorite)return;
   string folder=RecordingFavoritesFolder;
   updatingRecordingFavorite=true;
   try{
    if(tab==RecordingLibraryTab)BuildInspector();
    await Task.Run(()=>SetRecordingFavorite(folder,identity,name,source,favorite));
   }finally{updatingRecordingFavorite=false;if(!closing&&tab==RecordingLibraryTab)BuildInspector();}
  }

  Task ImportFavoriteRecording(RecordingFavorite favorite){
   string path=RecordingFavoritePath(RecordingFavoritesFolder,favorite);
   return ImportRecordingSourcesWithCache(cache=>new[]{
    OwnRecordingSource(new RecordingAsset {Name=favorite.Name,ImportIdentity="favorite:"+favorite.Identity,
     Source=CreateRecordingCut(StudioMedia.Import(path))},cache,1)
   });
  }

  void AddRecordingFavoriteControl(RecordingFavorite[] favorites,string id,string name,string path){
   bool exists=favorites.Any(f=>String.Equals(f.Identity,id,StringComparison.OrdinalIgnoreCase));
   var button=InspectorAction("plus",exists?"\u53d6\u6d88\u6536\u85cf\u5c4f\u5e55\u89c6\u9891":"\u6536\u85cf\u5c4f\u5e55\u89c6\u9891",async()=>{
    try{await SetRecordingFavoriteForLibrary(id,name,path,!exists);}catch(Exception ex){Error(ex);}
   },true);
   button.IsEnabled=!updatingRecordingFavorite;
   inspector.Children.Add(button);
  }
  void OpenRecordingLibrary(){
   tab=RecordingLibraryTab;selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   BuildRail();BuildInspector();DrawEffectGuides();
  }

  void BuildRecordingLibrary(){
   var import=InspectorAction("plus","\u5bfc\u5165\u5f55\u5236\u6e90\u2026",ChooseRecordingSource);
   import.IsEnabled=!importingRecordingSource;
   inspector.Children.Add(import);
   Note(AgentUi("Import recordings into the library, then place them on the timeline. Project zooms, captions and overlays stay in the original project.",
    "录制源会导入素材库，再由你放到时间线。原项目的缩放、字幕和叠加编辑留在原项目。"));
   var favorites=ReadRecordingFavorites(RecordingFavoritesFolder);
   Section("\u4e3b\u5f55\u5236  "+Doc.Name);
   AddRecordingFavoriteControl(favorites,"project:"+Doc.AssetWorkspaceId+":primary",Doc.Name,Doc.Source);
   if(Doc.Cuts.Any(c=>CanCropRecording(c)&&c.RecordingAssetId==null&&c.SourcePath==null))
    AddLibraryCropButton(null);
   if(Doc.Recordings.Count==0)Note("\u5148\u5bfc\u5165\u5230\u7d20\u6750\u5e93\uff0c\u518d\u9009\u62e9\u653e\u5165\u65f6\u95f4\u7ebf\u3002");
   foreach(var a in Doc.Recordings){
    string id=a.Id;
    var card=new Border{Child=UI.Text(a.Name+"  "+UI.Time(a.Source.SourceDuration),14),Padding=new Thickness(8),Margin=new Thickness(0,12,0,2),CornerRadius=new CornerRadius(6),Cursor=Cursors.Hand,ToolTip="\u62d6\u5230\u65f6\u95f4\u7ebf\u4e3b\u8f68"};
    UI.Role(card,Border.BackgroundProperty,"Selection");
    AttachLibraryDrag(card,RecordingDragFormat,id);
    inspector.Children.Add(card);
    var insert=InspectorAction("plus","\u63d2\u5165\u5230\u64ad\u653e\u5934",()=>{
     try{PlaceRecordingSource(id,position);}catch(Exception ex){Error(ex);}
    });
    insert.Tag=id;
    inspector.Children.Add(insert);
    if(Doc.Cuts.Any(c=>CanCropRecording(c)&&String.Equals(c.RecordingAssetId,id,StringComparison.Ordinal)))
     AddLibraryCropButton(id);
    string favoriteIdentity=RecordingImportIdentity(a);
    if(favoriteIdentity.StartsWith("favorite:",StringComparison.Ordinal))favoriteIdentity=favoriteIdentity.Substring("favorite:".Length);
    AddRecordingFavoriteControl(favorites,favoriteIdentity,a.Name,a.Source.SourcePath);
    foreach(var linked in a.SystemAudio){
     var track=linked;
     Slider("\u6b64\u6765\u6e90\u7684\u7cfb\u7edf\u58f0\u97f3",0,1,track.Volume,"",v=>{if(playing)Pause();track.Volume=v;});
    }
    if(a.Camera!=null)
     inspector.Children.Add(InspectorAction("camera","\u66ff\u6362\u6b64\u5f55\u5236\u7684\u6444\u50cf\u5934\u2026",()=>ChooseRecordedCameraReplacement(id),true));
   }
   BuildRecordingFavorites(favorites);
  }

  void BuildRecordingFavorites(RecordingFavorite[] favorites){
   Section("\u8de8\u9879\u76ee\u6536\u85cf");
   if(favorites.Length==0){Note("\u6536\u85cf\u7684\u5c4f\u5e55\u89c6\u9891\u53ef\u5728\u5176\u4ed6\u9879\u76ee\u91cd\u65b0\u5bfc\u5165\u3002");return;}
   foreach(var favorite in favorites){
    var item=favorite;
    var path=RecordingFavoritePath(RecordingFavoritesFolder,item);
    var add=InspectorAction("plus",item.Name+"  \u00b7  \u5bfc\u5165\u672c\u9879\u76ee",async()=>{
     try{await ImportFavoriteRecording(item);}catch(Exception ex){Error(ex);}
    });
    add.IsEnabled=!importingRecordingSource&&File.Exists(path);
    inspector.Children.Add(add);
    if(!File.Exists(path))Note("\u53d1\u73b0\u7d20\u6750\u526f\u672c\u7f3a\u5931\uff0c\u9700\u91cd\u65b0\u6536\u85cf\u3002");
    AddRecordingFavoriteControl(favorites,item.Identity,item.Name,path);
   }
  }

  const string RecordingDragFormat="DogSC.RecordingLibraryCard";
  const double RecordingLaneTop=32, RecordingLaneBottom=100;
  string activeLibraryDrag;
  Line recordingDropHint;
  static DataObject RecordingDragData(string session,string id){
   return LibraryDragData(RecordingDragFormat,session,id);
  }

  static DataObject LibraryDragData(string format,string session,string id){
   var data=new DataObject();
   data.SetData(format,session+":"+id,false);
   return data;
  }

  void AttachLibraryDrag(FrameworkElement card,string format,string id){
   string session=mcpSession;
   Point? dragStart=null;
   card.MouseLeftButtonDown+=(s,e)=>{if(card.CaptureMouse()){dragStart=e.GetPosition(card);e.Handled=true;}};
   card.MouseLeftButtonUp+=(s,e)=>{if(card.IsMouseCaptured)card.ReleaseMouseCapture();};
   card.LostMouseCapture+=(s,e)=>{dragStart=null;};
   card.MouseMove+=(s,e)=>{
    if(e.LeftButton!=MouseButtonState.Pressed){if(card.IsMouseCaptured)card.ReleaseMouseCapture();return;}
    if(!dragStart.HasValue||activeLibraryDrag!=null||session!=mcpSession)return;
    var delta=e.GetPosition(card)-dragStart.Value;
    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
    card.ReleaseMouseCapture();activeLibraryDrag=format;
    bool reveal=format==ProjectMediaDragFormat&&(!timelineLayersVisible||layersFolded||projectVisualDropRows.Count==0);
    try{if(reveal)DrawTimeline();DragDrop.DoDragDrop(card,LibraryDragData(format,session,id),DragDropEffects.Copy);}
    finally{activeLibraryDrag=null;ClearRecordingDropHint();if(reveal)DrawTimeline();}
   };
  }

  string LibraryDragId(IDataObject data,string format){
   if(!data.GetDataPresent(format,false))return null;
   string value=data.GetData(format,false) as string,prefix=mcpSession+":";
   return value!=null&&value.StartsWith(prefix,StringComparison.Ordinal)?value.Substring(prefix.Length):null;
  }

  bool TimelineDropPoint(Point at){
   return Doc!=null&&Doc.Length>0&&timeline.Width>0&&EditDocument.Finite(at.X)&&EditDocument.Finite(at.Y)&&at.X>=0&&at.X<=timeline.Width;
  }

  bool RecordingDropTarget(IDataObject data,Point at,out string id,out double time){
   id=null;time=0;
   if(!TimelineDropPoint(at)||at.Y<RecordingLaneTop||at.Y>=RecordingLaneBottom)return false;
   id=LibraryDragId(data,RecordingDragFormat);
   if(id==null)return false;
   string sourceId=id;
   if(!Doc.Recordings.Any(r=>r.Id==sourceId))return false;
   time=MainTrackPlacementTime(at.X/timeline.Width*Doc.Length);
   return true;
  }

  double MainTrackPlacementTime(double time){
   time=EditDocument.Clamp(time,0,Doc.Length);
   double start=0;
   foreach(var cut in Doc.Cuts){
    double end=start+cut.Length;
    if(time<=end){
     // Do not promise a split that would leave a fragment shorter than InsertMainCut allows.
     double near=Math.Max(1.0/60,.05/cut.Speed);
     if(Math.Min(time-start,end-time)<=near)time=time-start<=end-time?start:end;
     break;
    }
    start=end;
   }
   return time;
  }

  bool TryPlaceRecordingDrop(IDataObject data,Point at){
   string id;double time;
   if(!RecordingDropTarget(data,at,out id,out time))return false;
   PlaceRecordingSource(id,time);
   return true;
  }

  async void HandleLibraryDrag(DragEventArgs e,bool drop){
   if(activeLibraryDrag==null)return;
   e.Handled=true;
   e.Effects=DragDropEffects.None;
   bool projectMedia=activeLibraryDrag==ProjectMediaDragFormat;
   var at=e.GetPosition(timeline);
   string id;double time,top=RecordingLaneTop,bottom=RecordingLaneBottom;
   bool videoOverlay=false;
   bool valid=projectMedia?ProjectMediaDropTarget(e.Data,at,out id,out time,out top,out bottom,out videoOverlay):
    RecordingDropTarget(e.Data,at,out id,out time);
   if(drop||!valid)ClearRecordingDropHint();
   if(!valid)return;
   e.Effects=DragDropEffects.Copy;
   if(drop){
    try{
     if(projectMedia){
      MediaRow favorite;
      string audioLane;
      projectAudioDropRows.TryGetValue(top,out audioLane);
      string visualLane=projectVisualDropRows.FirstOrDefault(row=>row.Value.Item1==top).Key;
      if(visibleMediaFavorites.TryGetValue(id,out favorite))
       await PlaceFavoriteAt(favorite,time,videoOverlay,animationMain:top==RecordingLaneTop,audioLane:audioLane,visualLane:visualLane);
      else await PlaceProjectMediaAt(id,time,videoOverlay,animationMain:top==RecordingLaneTop,audioLane:audioLane,visualLane:visualLane);
     }
     else TryPlaceRecordingDrop(e.Data,at);
    }catch(Exception ex){Error(ex);}
    return;
   }
   if(recordingDropHint==null||!timeline.Children.Contains(recordingDropHint)){
    recordingDropHint=new Line{Stroke=UI.Brush(dark?"#79E2B1":"#087953"),StrokeThickness=2,IsHitTestVisible=false};
    Panel.SetZIndex(recordingDropHint,100);
    timeline.Children.Add(recordingDropHint);
   }
   recordingDropHint.Y1=top;recordingDropHint.Y2=bottom;
   recordingDropHint.X1=recordingDropHint.X2=time/Doc.Length*timeline.Width;
  }

  void ClearRecordingDropHint(){
   if(recordingDropHint==null)return;
   timeline.Children.Remove(recordingDropHint);recordingDropHint=null;
  }

  async void ChooseRecordingSource(){
   if(Doc==null||importingRecordingSource)return;
   var picker=new Microsoft.Win32.OpenFileDialog{
    Filter=AgentUi("DogSC projects and video","DogSC 项目和视频")+
     "|*.dogscwin;project.json;*.mp4;*.mov;*.mkv;*.webm;*.avi",
    Multiselect=true,CheckFileExists=true
   };
   if(picker.ShowDialog(Window)!=true)return;
   try{await ImportRecordingSources(picker.FileNames);}
   catch(Exception ex){Error(ex);}
  }

  internal Task ImportRecordingSources(string[] paths){
   var media=new List<ProjectMedia>();
   return ImportRecordingSourcesWithCache(cache=>paths.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase)
    .SelectMany(path=>PrepareRecordingSources(path,cache,media)),media);
  }

  async Task ImportRecordingSourcesWithCache(Func<string,IEnumerable<RecordingAsset>> prepare,List<ProjectMedia> media=null){
   var project=Doc;
   if(project==null||importingRecordingSource||mcpExporting)throw new InvalidOperationException("No editable project.");
   var revision=ParityRevision;
   string cache=Path.Combine(ProjectMediaDirectory(project),"cache.dogscwin");
   importingRecordingSource=true;
   try{
    if(tab==RecordingLibraryTab)BuildInspector();
    var candidates=await Task.Run(()=>prepare(cache).ToArray());
    if(closing||loadingProjects!=0||mcpExporting||Doc!=project||ParityRevision!=revision)
     throw new InvalidOperationException("The project changed while importing recording sources.");
    var known=new HashSet<string>(Doc.Recordings.Select(RecordingImportIdentity),StringComparer.OrdinalIgnoreCase);
    var added=candidates.Where(a=>known.Add(RecordingImportIdentity(a))).ToArray();
    var mediaIds=new HashSet<string>(Doc.Assets.Select(a=>a.Id),StringComparer.OrdinalIgnoreCase);
    var bin=(media??new List<ProjectMedia>()).Where(a=>mediaIds.Add(a.Id)).ToArray();
    if(added.Length==0&&bin.Length==0)return;
    Checkpoint();
    Doc.Recordings.AddRange(added);
    Doc.Assets.AddRange(bin);
    Changed();
   }finally{importingRecordingSource=false;if(tab==RecordingLibraryTab||tab==ProjectMediaLibraryTab)BuildInspector();}
  }

  static string RecordingImportIdentity(RecordingAsset asset){
   return asset.ImportIdentity??"file:"+Path.GetFileName(asset.Source.SourcePath);
  }

  static string FindMacProjectPackage(string path){
   string full=Path.GetFullPath(path);
   string leaf=Path.GetFileName(full);
   string candidate=leaf.Equals("project.json",StringComparison.OrdinalIgnoreCase)||leaf.Equals("project.previous.json",StringComparison.OrdinalIgnoreCase)?
    Path.GetDirectoryName(full):full;
   return !String.IsNullOrEmpty(candidate)&&MacPackageDirectory(candidate)?candidate:null;
  }

  static bool MacPackageDirectory(string path){
   string extension=Path.GetExtension(path);
   return extension.Equals(".dogscproject",StringComparison.OrdinalIgnoreCase)||
    extension.Equals(".silkyproject",StringComparison.OrdinalIgnoreCase);
  }

  static string[] MacPackagePathParts(string relative){
   if(String.IsNullOrWhiteSpace(relative))throw new InvalidDataException("Missing Mac project media path.");
   var parts=relative.Split('/');
   if(parts.Any(part=>part.Length==0||part.EndsWith(".")||part.EndsWith(" ")||part.IndexOfAny(Path.GetInvalidFileNameChars())>=0))
    throw new InvalidDataException("Mac project files must use normal package-relative paths.");
   return parts;
  }

  static string MacPackageFile(string package,string relative){
   string path=package;
   foreach(var part in MacPackagePathParts(relative)){
    path=Path.Combine(path,part);
    if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
     throw new InvalidDataException("Mac project links are not supported.");
   }
   if(!File.Exists(path))throw new FileNotFoundException("Mac project file is missing.",path);
   return path;
  }

  // Apple projects may move a file into a different subfolder without updating the manifest.
  // Only a unique same-name regular file within an explicit package role is eligible.
  static string ResolveMacPackageAsset(string package,string relative,params string[] allowedFolders){
   if(allowedFolders.Length==0)return MacPackageFile(package,relative);
   var pieces=MacPackagePathParts(relative);
   try{return MacPackageFile(package,relative);}
   catch(FileNotFoundException){}
   catch(DirectoryNotFoundException){}
   string filename=pieces[pieces.Length-1],match=null;
   int scanned=0;
   string prefix=Path.GetFullPath(package).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
   var pending=new Stack<Tuple<string,int>>();
   foreach(string role in allowedFolders){
    if(!new[]{"media","events","assets","Sources"}.Contains(role))
     throw new InvalidOperationException("Unexpected Mac asset search role.");
    var root=Path.Combine(package,role);
    try{
     var f=File.GetAttributes(root);
     if((f&FileAttributes.Directory)!=0&&(f&FileAttributes.ReparsePoint)==0)pending.Push(Tuple.Create(root,0));
    }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
   }
   while(pending.Count>0){
    var directory=pending.Pop();
    if(directory.Item2>32)throw new FileNotFoundException("Mac package search exceeded its depth limit.",relative);
    try{
     var mark=File.GetAttributes(directory.Item1);
     if((mark&FileAttributes.ReparsePoint)!=0)continue;
     foreach(string entry in Directory.EnumerateFileSystemEntries(directory.Item1)){
      if(++scanned>20000)throw new InvalidDataException("Mac package asset search exceeded its size limit.");
      string leaf=Path.GetFileName(entry);
      if(leaf.StartsWith(".",StringComparison.Ordinal))continue;
      var flags=File.GetAttributes(entry);
      if((flags&(FileAttributes.ReparsePoint|FileAttributes.Hidden))!=0)continue;
      if((flags&FileAttributes.Directory)!=0){
       if(!MacPackageDirectory(entry)&&!leaf.EndsWith(".app",StringComparison.OrdinalIgnoreCase)&&!leaf.EndsWith(".bundle",StringComparison.OrdinalIgnoreCase))
        pending.Push(Tuple.Create(entry,directory.Item2+1));
      }else if(String.Equals(leaf,filename,StringComparison.Ordinal)){
       string full=Path.GetFullPath(entry);
       if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
       if(match!=null&&!String.Equals(match,full,StringComparison.Ordinal))
        throw new InvalidDataException("Several Mac project files match "+filename+". Restore the original relative path before opening.");
       match=full;
      }
     }
    }catch(FileNotFoundException){}
    catch(DirectoryNotFoundException){}
   }
   if(match==null)throw new FileNotFoundException("Mac project file is missing and no matching file was found inside the allowed package folders.",relative);
   return MacPackageFile(package,match.Substring(prefix.Length).Replace(Path.DirectorySeparatorChar,'/'));
  }

  static RecordingAsset MacScreenRecording(string package,Dictionary<string,object> owner,string id,string name,object crop,object inheritedCamera=null){
   var media=Map(owner["media"]);
   string relative=StringArg(Map(media["screen"]),"relativePath");
   string extension=Path.GetExtension(relative).ToLowerInvariant();
   if(extension!=".mp4"&&extension!=".mov"&&extension!=".m4v")
    throw new InvalidDataException("Mac project screen recording must be MP4, MOV or M4V.");
   string screen=ResolveMacPackageAsset(package,relative,"media");
   var source=CreateRecordingCut(StudioMedia.Import(screen));
   source.Crop=ReadScopedCrop(crop);
   var asset=new RecordingAsset{Name=String.IsNullOrWhiteSpace(name)?Path.GetFileNameWithoutExtension(package):name,
    ImportIdentity="mac:"+package+":"+id,Source=source};
   object rawCapture,rawMode,rawRate;
   var capture=owner.TryGetValue("capture",out rawCapture)&&rawCapture!=null?Map(rawCapture):new Dictionary<string,object>();
   if(capture.TryGetValue("source",out rawMode))asset.CaptureMode=rawMode as string;
   double captureRate=capture.TryGetValue("captureFrameRate",out rawRate)&&rawRate!=null?McpNumber(capture,"captureFrameRate"):60;
   if(captureRate!=30&&captureRate!=60&&captureRate!=90&&captureRate!=120)
    throw new InvalidDataException("Unsupported Mac capture frame rate.");
   source.SourceFrameRate=captureRate;
   object screenAppearance;
   if(owner.TryGetValue("screenAppearance",out screenAppearance)&&screenAppearance!=null){
    asset.ScreenAppearance=new Appearance();
    ReadMacScreenDecoration(asset.ScreenAppearance,Map(screenAppearance));
   }
   // Mac stores system sound in the screen container, not on its separate microphone track.
   if(source.SourceAudio){
    asset.SystemAudio.Add(new AudioClip{Name="Mac system audio",Path=screen,Kind="effect",FollowsRecording=true,
     Volume=1,Duration=source.SourceDuration,SourceDuration=source.SourceDuration});
    source.SourceAudio=false;
   }
   object micObject;
   if(media.TryGetValue("microphone",out micObject)&&micObject!=null){
    var reference=Map(micObject);
    string relativeMic=StringArg(reference,"relativePath");
    string format=Path.GetExtension(relativeMic).ToLowerInvariant();
    if(format!=".m4a"&&format!=".wav"&&format!=".aac"&&format!=".mov"&&format!=".mp4"&&format!=".caf"&&format!=".aiff")
     throw new InvalidDataException("Unknown Mac microphone audio format.");
    string mic=ResolveMacPackageAsset(package,relativeMic,"media");
    var track=new RecordingMicrophone{Path=mic,SourceDuration=ProjectAudio.ProbeAudio(mic),
     Offset=Bounded(reference,"startOffset",0,0,Double.MaxValue),Trim=Bounded(reference,"sourceStartTime",0,0,Double.MaxValue)};
    object value;
    if(reference.TryGetValue("sourceTimeScale",out value)&&value!=null)
     track.Rate=Bounded(reference,"sourceTimeScale",1,.01,100);
    if(reference.TryGetValue("sourceEndTime",out value)&&value!=null)
     track.SourceEnd=Bounded(reference,"sourceEndTime",track.SourceDuration,track.Trim,Double.MaxValue);
    track.SyncAnchors=ReadMacSyncAnchors(reference);
    asset.Microphone=track;
   }
   object cameraObject;
   if(media.TryGetValue("camera",out cameraObject)&&cameraObject!=null){
    var reference=Map(cameraObject);
    string cameraRelative=StringArg(reference,"relativePath");
    string cameraExtension=Path.GetExtension(cameraRelative).ToLowerInvariant();
    if(cameraExtension!=".mov"&&cameraExtension!=".mp4"&&cameraExtension!=".m4v")
     throw new InvalidDataException("Mac camera recording must be MP4, MOV or M4V.");
    string cameraPath=ResolveMacPackageAsset(package,cameraRelative,"media");
    if(!String.Equals(cameraPath,screen,StringComparison.OrdinalIgnoreCase)){
     var camera=ProjectVideo.Probe(cameraPath);
     camera.IsCamera=camera.FollowsRecording=true;
     camera.Volume=0;camera.HasAudio=false;camera.Duration=source.SourceDuration;
     camera.X=.8;camera.Y=.75;camera.Width=.29;
     object style,contentCrop;
     if(!owner.TryGetValue("cameraAppearance",out style)||style==null){
      if(id!=MacPrimaryRecording||!owner.TryGetValue("camera",out style)||style==null)style=inheritedCamera;
     }
     if(style!=null)ReadMacCameraStyle(camera,Map(style));
     if(owner.TryGetValue("cameraContentCrop",out contentCrop)&&contentCrop!=null)camera.CameraSourceCrop=ReadScopedCrop(contentCrop);
     camera.RecordingOffset=Bounded(reference,"startOffset",0,0,Double.MaxValue);
     camera.RecordingTrim=Bounded(reference,"sourceStartTime",0,0,Double.MaxValue);
     object clock;
     if(reference.TryGetValue("sourceTimeScale",out clock)&&clock!=null)
      camera.RecordingRate=Bounded(reference,"sourceTimeScale",1,.01,100);
     if(reference.TryGetValue("sourceEndTime",out clock)&&clock!=null)
      camera.RecordingSourceEnd=Bounded(reference,"sourceEndTime",camera.SourceDuration,camera.RecordingTrim,Double.MaxValue);
     camera.RecordingSyncAnchors=ReadMacSyncAnchors(reference);
     asset.Camera=camera;
    }
   }
   object pointer;
   if(media.TryGetValue("pointerEvents",out pointer)&&pointer!=null){
    var pointerFile=new FileInfo(ResolveMacPackageAsset(package,StringArg(Map(pointer),"relativePath"),"events"));
    if(pointerFile.Length>128L*1024*1024)throw new InvalidDataException("Mac pointer track is too large.");
    var decoder=EditDocument.Serializer();
    foreach(string line in File.ReadLines(pointerFile.FullName)){
     if(String.IsNullOrWhiteSpace(line))continue;
     var record=decoder.Deserialize<Dictionary<string,object>>(line);
     double time=McpNumber(record,"time");
     if(time<0||time>source.SourceDuration)continue;
     string kind=StringArg(record,"kind");
     if(kind!="move"&&kind!="leftClick"&&kind!="rightClick")continue;
     var location=Map(record["location"]);
     double x=McpNumber(location,"x"),y=McpNumber(location,"y");
     asset.Pointer.Add(new PointerSample{Time=time,X=x,Y=y,Click=kind!="move",Visible=x>=0&&x<=1&&y>=0&&y<=1});
    }
    asset.Pointer=asset.Pointer.OrderBy(p=>p.Time).ToList();
   }
   return asset;
  }

  static ImportedSpring ReadMacSpring(Dictionary<string,object> fields){
   return new ImportedSpring{Mass=Bounded(fields,"screenSpringMass",2.4,.1,1000),
    Stiffness=Bounded(fields,"screenSpringStiffness",210,.1,1000),Damping=Bounded(fields,"screenSpringDamping",42,.1,1000)};
  }

  static ImportedCursorMotion ReadMacCursorMotion(Dictionary<string,object> fields,ImportedCursorMotion defaults=null){
   defaults=defaults??new ImportedCursorMotion();
   string mode=StringArg(fields,"cursor",defaults.Mode);
   if(mode=="平滑")mode="smooth";
   else if(mode=="适中")mode="medium";
   else if(mode=="快速")mode="rapid";
   else if(mode=="无")mode="none";
   var value=new ImportedCursorMotion{Mode=mode,Mass=Bounded(fields,"cursorSpringMass",defaults.Mass,.2,8),
    Stiffness=Bounded(fields,"cursorSpringStiffness",defaults.Stiffness,40,1200),Damping=Bounded(fields,"cursorSpringDamping",defaults.Damping,4,220)};
   if(!value.Valid)throw new InvalidDataException("Invalid Mac cursor motion settings.");
   return value;
  }

  static CursorSettings ReadMacCursorAppearance(Dictionary<string,object> fields){
   var allowed=new[]{"assetID","size","hideWhenIdle","idleDelay","clickEffectStyle","clickColor","clickOpacity","clickScale",
     "motionTiltStrength","pressesOnClick"};
   var patch=fields.Where(pair=>allowed.Contains(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value);
   string defaultAsset=StringArg(fields,"appearance","")=="隐藏"?"hidden":"automatic";
   var appearance=new CursorSettings{Asset=defaultAsset,PressesOnClick=true};
   PatchCursorStyle(appearance,patch);
   return appearance;
  }

  static List<RecordingSyncAnchor> ReadMacSyncAnchors(Dictionary<string,object> reference){
   object anchors;
   if(!reference.TryGetValue("syncAnchors",out anchors)||anchors==null)return null;
   return Items(reference,"syncAnchors").Cast<object>().Select(item=>{
    var anchor=Map(item);
    return new RecordingSyncAnchor{Time=Bounded(anchor,"sourceTime",0,0,Double.MaxValue),Offset=Bounded(anchor,"offset",0,-10,10)};
   }).OrderBy(anchor=>anchor.Time).ToList();
  }

  static void ReadMacCameraStyle(VideoClip camera,Dictionary<string,object> style){
   camera.MacDockedCamera=true;
   var shape=StringArg(style,"shape","方形");
   if(shape=="圆角矩形")shape="横向";
   if(shape=="连续圆角"||!ProjectVideo.Shape(shape,true))shape="方形";
   camera.MaskShape=shape;
   camera.Fullscreen=MacFlag(style,"isFullscreen");
   camera.Hidden=MacFlag(style,"isHidden");
   camera.Mirror=!style.ContainsKey("isMirrored")||MacFlag(style,"isMirrored");
   camera.Width=Bounded(style,"size",.29,.02,1.5);
   camera.BorderWidth=Bounded(style,"borderWidth",3,0,18);
   camera.ShadowStrength=Bounded(style,"shadowStrength",.25,0,1);
   camera.MaskCornerRadius=.5*Bounded(style,"roundness",.5,0,1);
   camera.ContentScale=Bounded(style,"contentScale",1,1,4);
   camera.MacScaleDuringZoom=Bounded(style,"scaleDuringZoom",.7,.1,2);
   camera.X=.96;camera.Y=.47;
   object value;
   if(style.TryGetValue("beauty",out value)&&value!=null){
    var beauty=Map(value);
    camera.BeautySmoothing=EditDocument.Clamp(OptionalNumber(beauty,"smoothing",0),0,1);
    camera.BeautyWhitening=EditDocument.Clamp(OptionalNumber(beauty,"whitening",0),0,1);
   }
   if(style.TryGetValue("position",out value)&&value!=null){
    var point=Map(value);camera.X=Bounded(point,"x",camera.X,0,1);camera.Y=Bounded(point,"y",camera.Y,0,1);
   }
   if(style.TryGetValue("contentPosition",out value)&&value!=null){
    var point=Map(value);camera.ContentX=Bounded(point,"x",.5,0,1);camera.ContentY=Bounded(point,"y",.5,0,1);
   }
  }

  static Dictionary<string,object> ReadMacProject(string package){
   bool recovered;
   return ReadMacProject(package,out recovered,false);
  }

  static Dictionary<string,object> ReadMacProject(string package,out bool recovered,bool requireTimeline=true){
   recovered=false;
   if(package.StartsWith(@"\\")||!Directory.Exists(package)||(File.GetAttributes(package)&FileAttributes.ReparsePoint)!=0)
    throw new InvalidDataException("Choose a local Mac project folder without links.");
   try{return ReadMacManifest(package,"project.json",requireTimeline);}
   catch(NotSupportedException future){throw new InvalidDataException(future.Message,future);}
   catch(Exception first){
    if(!(first is IOException||first is InvalidDataException||first is ArgumentException||first is InvalidOperationException))throw;
    try{
     var previous=ReadMacManifest(package,"project.previous.json",requireTimeline);
     recovered=true;return previous;
    }catch(Exception second){
     if(!(second is IOException||second is InvalidDataException||second is ArgumentException||second is InvalidOperationException))throw;
     throw new InvalidDataException("Neither the current Mac manifest nor its previous local revision could be opened. "+first.Message,first);
    }
   }
  }

  static Dictionary<string,object> ReadMacManifest(string package,string relative,bool requireTimeline){
   var manifest=new FileInfo(MacPackageFile(package,relative));
   if(manifest.Length>32*1024*1024)throw new InvalidDataException("Mac project manifest is too large.");
   var root=EditDocument.Serializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest.FullName));
   if(root==null)throw new InvalidDataException("The Mac project manifest is empty.");
   double version=McpNumber(root,"version");
   if(version>28)throw new NotSupportedException("This project was saved by a newer Mac version. Its previous revision was not substituted.");
   if(version<23||version!=Math.Truncate(version))
    throw new InvalidDataException("Mac project schema must be version 23 through 28.");
   object media,screen,timeline;
   if(!root.TryGetValue("media",out media)||media==null||
    !Map(media).TryGetValue("screen",out screen)||screen==null||
    requireTimeline&&(!root.TryGetValue("timeline",out timeline)||timeline==null))
    throw new InvalidDataException(requireTimeline?"The Mac manifest has no screen recording or timeline.":"The Mac manifest has no screen recording.");
   return root;
  }

  const string MacPrimaryRecording="00000000-0000-0000-0000-000000000001";
  const string MacFullRecordingSegment="00000000-0000-4000-8000-000000000001";

  static IEnumerable<RecordingAsset> ReadMacRecordingSources(Dictionary<string,object> root,string package,string cache,List<ProjectMedia> media,bool allowMissingScreen=false,Dictionary<string,string> motionAssetIds=null){
   const string primary=MacPrimaryRecording;
   object canvas,crop=null;
   if(root.TryGetValue("canvas",out canvas)&&canvas!=null)Map(canvas).TryGetValue("crop",out crop);
   var primaryId=new Guid(primary);
   var recordings=new List<RecordingAsset>{MacScreenRecording(package,root,primary,StringArg(root,"title",""),crop)};
   var known=new Dictionary<Guid,RecordingAsset>{{primaryId,recordings[0]}};
   var sourceIds=new HashSet<Guid>{primaryId};
   object sources,cameraStyle;
   root.TryGetValue("camera",out cameraStyle);
   if(root.TryGetValue("additionalSources",out sources)&&sources!=null){
    foreach(var item in Items(root,"additionalSources")){
     var source=Map(item);
     Guid id;
     if(!Guid.TryParse(StringArg(source,"id"),out id)||!sourceIds.Add(id))
      throw new InvalidDataException("Mac recording source IDs must be unique.");
     source.TryGetValue("crop",out crop);
     if(allowMissingScreen){
      var screen=Map(Map(source["media"])["screen"]);
      try{MacPackageVideo(package,StringArg(screen,"relativePath"),"media");}
      catch(FileNotFoundException){continue;}
      catch(DirectoryNotFoundException){continue;}
     }
     var recording=MacScreenRecording(package,source,id.ToString("D"),StringArg(source,"name",""),crop??new Dictionary<string,object>{{"x",0d},{"y",0d},{"width",1d},{"height",1d}},cameraStyle);
     known.Add(id,recording);recordings.Add(recording);
    }
   }
   object markers;
   if(root.TryGetValue("recordingMarkers",out markers)&&markers!=null){
    var seen=new HashSet<Guid>();
    foreach(var item in Items(root,"recordingMarkers")){
     var marker=Map(item);
     Guid sourceId=primaryId,markerId;
     object rawSource;
     if(marker.TryGetValue("sourceID",out rawSource)&&rawSource!=null&&!Guid.TryParse(rawSource as string,out sourceId))continue;
     RecordingAsset recording;
     if(!known.TryGetValue(sourceId,out recording)||!Guid.TryParse(StringArg(marker,"id",""),out markerId))continue;
     double time=McpNumber(marker,"sourceTime"),number=McpNumber(marker,"number");
     if(time>=0&&time<=recording.Source.SourceDuration&&number>=1&&seen.Add(markerId))recording.Markers.Add(time);
    }
   }
   ReadMacBinAssets(root,package,cache,media,motionAssetIds);
   return recordings;
  }

  static void ReadMacBinAssets(Dictionary<string,object> project,string package,string cache,List<ProjectMedia> media,Dictionary<string,string> motionAssetIds){
   object timeline,entries;
   if(!project.TryGetValue("timeline",out timeline)||timeline==null)return;
   var fields=Map(timeline);
   if(!fields.TryGetValue("mediaAssets",out entries)||entries==null)return;
   foreach(var item in Items(fields,"mediaAssets")){
    var asset=Map(item);
    string relative=StringArg(asset,"path");
    string kind=MediaKind(relative);
    if(kind==null||kind!=StringArg(asset,"kind")||Path.IsPathRooted(relative))continue;
    string source;
    try{source=MacPackageFile(package,relative);}
    catch(InvalidDataException){continue;}
    catch(DirectoryNotFoundException){continue;}
    catch(FileNotFoundException){continue;}
    string path=CopyRecordingAsset(cache,source,"media");
    string leaf=Path.GetFileName(path);
    string name=StringArg(asset,"name",Path.GetFileNameWithoutExtension(source));
    string id=leaf;
    if(kind=="animation"&&motionAssetIds!=null){
     if(!motionAssetIds.TryGetValue(source,out id)){
      Guid macId;
      id=Guid.TryParse(StringArg(asset,"id",""),out macId)?macId.ToString("N"):MacMotionAssetId(source);
      motionAssetIds.Add(source,id);
     }
    }
    media.Add(new ProjectMedia{Id=id,FileName=leaf,Kind=kind,Name=name,PortablePath=path});
   }
  }

  static string MacPackageVideo(string package,string relative,params string[] fallbackFolders){
   var ext=Path.GetExtension(relative).ToLowerInvariant();
   if(ext!=".mov"&&ext!=".mp4"&&ext!=".m4v")throw new InvalidDataException("Unsupported Mac recording format.");
   return ResolveMacPackageAsset(package,relative,fallbackFolders);
  }

  static EditDocument OpenMacTimeline(string package){
   bool recovered;
   var root=ReadMacProject(package,out recovered);
   var first=Map(Map(root["media"])["screen"]);
   string primaryPath=MacPackageVideo(package,StringArg(first,"relativePath"),"media");
   var d=StudioMedia.Import(primaryPath);d.RecoveredMacPreviousRevision=recovered;
   string cache=Path.Combine(ProjectMediaDirectory(d),"cache.dogscwin");
   var assets=new List<ProjectMedia>();
   var motionAssetIds=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   d.Recordings=ReadMacRecordingSources(root,package,cache,assets,true,motionAssetIds).Select(a=>OwnRecordingSource(a,cache,1)).ToList();
   d.Assets=assets.GroupBy(a=>a.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
   var sources=d.Recordings.ToDictionary(a=>Guid.Parse(a.ImportIdentity.Substring(a.ImportIdentity.LastIndexOf(':')+1)));
   var primary=d.Recordings[0];
   d.Source=primary.Source.SourcePath;
   d.Name=primary.Name;
   d.Audio=false;d.Style.AutoZoom=false;
   object macAudio;
   var audio=root.TryGetValue("audio",out macAudio)&&macAudio!=null?Map(macAudio):new Dictionary<string,object>();
   d.Style.SystemVolume=EditDocument.Clamp(MacGlobalAudioGain(audio,"systemVolume",.82),0,1);
   d.Style.Volume=EditDocument.Clamp(MacGlobalAudioGain(audio,"microphoneVolume",.9),0,1);
   d.Style.IsSystemMuted=MacFlag(audio,"isSystemMuted");
   d.Style.IsMicrophoneMuted=MacFlag(audio,"isMicrophoneMuted");
   ReadMacExportSettings(d,root);
   object macOpening;
   if(root.TryGetValue("openingSequence",out macOpening)&&macOpening!=null)d.OpeningSequence=ProjectOpening.ReadMac(Map(macOpening));
   object macCanvas;
   if(root.TryGetValue("canvas",out macCanvas)&&macCanvas!=null)ReadMacCanvasStyle(d,Map(macCanvas),package,cache);
   object macCursor,macMotion;
   d.MacDefaultCursorMotion=new ImportedCursorMotion();
   if(root.TryGetValue("motion",out macMotion)&&macMotion!=null){
    var settings=Map(macMotion);
    d.MacDefaultSpring=ReadMacSpring(settings);
    d.MacDefaultCursorMotion=ReadMacCursorMotion(settings);
    d.Style.ZoomScale=Bounded(settings,"defaultZoomScale",d.Style.ZoomScale,1,4);
    d.Style.ZoomTransition=Bounded(settings,"defaultZoomTransitionDuration",d.Style.ZoomTransition,0,5);
    if(settings.ContainsKey("defaultZoomEasing"))d.Style.ZoomEasing=MacZoomEasing(StringArg(settings,"defaultZoomEasing"));
   }
   if(root.TryGetValue("cursorStyle",out macCursor)&&macCursor!=null)d.Cursor=ReadMacCursorAppearance(Map(macCursor));
   d.Cuts.Clear();
   var missing=new HashSet<Cut>();
   var timeline=Map(root["timeline"]);
   object storedSequence;
   var sequence=timeline.TryGetValue("sourceSequence",out storedSequence)&&storedSequence!=null?Map(storedSequence):null;
   string kind=sequence==null?"fullRecording":StringArg(sequence,"kind");
   if(kind=="edited"){
    double at=0;
    foreach(var item in Items(sequence,"segments")){
     var segment=Map(item);
     object media,crop,raw;
     double start=McpNumber(segment,"sourceStart"),end=start+McpNumber(segment,"sourceDuration");
     double speed=Bounded(segment,"playbackRate",1,1,Cut.MaxSpeed);
     Cut cut;
     if(segment.TryGetValue("media",out media)&&media!=null){
      var inserted=Map(media);
      if(inserted.TryGetValue("motionPath",out raw)&&raw!=null){
       cut=ReadMacMainMotion(d,segment,inserted,package,cache,at,start,end,speed,motionAssetIds);
      }else if(inserted.TryGetValue("imagePath",out raw)&&raw!=null){
       if(new[]{"transferSound","soundPath"}.Any(key=>inserted.ContainsKey(key)&&inserted[key]!=null))
        throw new InvalidDataException("Mac still with an attached soundtrack is not supported.");
       string original=MacPackageFile(package,StringArg(inserted,"imagePath"));
       var ext=Path.GetExtension(original).ToLowerInvariant();
       if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".bmp"&&ext!=".tiff"&&ext!=".gif")
        throw new InvalidDataException("Unsupported Mac main-track still format.");
       using(var image=D.Image.FromFile(original))
        if(image.Width<1||image.Height<1)throw new InvalidDataException("Invalid Mac still image.");
       string file=CopyRecordingAsset(cache,original,"media"),leaf=Path.GetFileName(file);
       string name=StringArg(inserted,"name",Path.GetFileNameWithoutExtension(original));
       if(!d.Assets.Any(a=>a.Id==leaf))d.Assets.Add(new ProjectMedia{Id=leaf,FileName=leaf,Kind="image",Name=name,PortablePath=file});
       cut=new Cut{Black=true,StillImagePath=file,StillImageName=name,StillFramed=MacFlag(inserted,"usesFrameStyle"),Start=start,End=end};
       var origin=MacOverlayOrigin(inserted,"sticker");
       if(origin!=null||ext==".gif"){
        cut.OverlayStickerOrigin=OverlayClip.Image(file,0,(end-start)/speed);
        if(origin!=null)ApplyMacStickerLook(cut.OverlayStickerOrigin,origin);
       }
      }else{
       string source=MacPackageVideo(package,StringArg(inserted,"path"));
       var owned=OwnRecordingSource(new RecordingAsset{Name=Path.GetFileNameWithoutExtension(source),Source=CreateRecordingCut(StudioMedia.Import(source))},cache,1);
       d.Recordings.Add(owned);
       cut=owned.Source.CopyRange(start,end);
       cut.RecordingAssetId=owned.Id;
       cut.OverlayVideoOrigin=OverlayVideoFromCut(cut,StringArg(inserted,"name",owned.Name));
       var savedVideoOrigin=MacOverlayOrigin(inserted,"video");
       cut.OverlayVideoOrigin.UseCameraPreferenceOnFirstOverlay=savedVideoOrigin==null;
       ReadMacVideoOrigin(cut.OverlayVideoOrigin,savedVideoOrigin);
       cut.VideoUsesFrameStyle=MacFlag(inserted,"usesFrameStyle");
       object authoredAspect;
       if(inserted.TryGetValue("sourceAspectRatio",out authoredAspect)&&authoredAspect!=null){
        double ratio=McpNumber(inserted,"sourceAspectRatio");
        if(EditDocument.Finite(ratio)&&ratio>0)cut.InsertedVideoAspect=ratio;
       }
       // An inserted video's own sound is not a recorder system-audio track.
       ReadMacVideoSound(cut,inserted,package,cache,source,owned.Source.SourcePath);
      }
      cut.InsertedScreenAppearance=ReadMacInsertedDecoration(inserted);cut.MacInsertedMedia=true;
     }else{
      Guid id=new Guid(MacPrimaryRecording);
      if(segment.TryGetValue("sourceID",out raw)&&raw!=null&&!Guid.TryParse(raw as string,out id))
       throw new InvalidDataException("Invalid Mac timeline source identifier.");
      RecordingAsset recording;
      if(!sources.TryGetValue(id,out recording)){
       var skipped=new Cut{Black=true,Start=start,End=end,Speed=speed,Id=StringArg(segment,"id",Guid.NewGuid().ToString("N"))};
       if(!EditDocument.Finite(skipped.Length)||skipped.Length<=0)throw new InvalidDataException("Invalid missing Mac segment length.");
       missing.Add(skipped);d.Cuts.Add(skipped);at+=skipped.Length;
       continue;
      }
      cut=recording.Source.CopyRange(start,end);
      cut.RecordingAssetId=recording.Id;
      cut.Crop=segment.TryGetValue("crop",out crop)&&crop!=null?ReadScopedCrop(crop):null;
     }
     object scene;
     if(segment.TryGetValue("sceneStyle",out scene)&&scene!=null)
      ReadMacCutScene(d,cut,Map(scene),package,cache);
     cut.Speed=speed;
     cut.Id=StringArg(segment,"id",cut.Id);
     d.Cuts.Add(cut);
     at+=cut.Length;
    }
   }else if(kind=="fullRecording"){
    var whole=primary.Source.CopyRange(0,primary.Source.SourceDuration);
    whole.RecordingAssetId=primary.Id;whole.Crop=null;whole.Id=MacFullRecordingSegment;d.Cuts.Add(whole);
   }else throw new InvalidDataException("Unsupported Mac source sequence.");
   object captions,captionStyle;
   if(timeline.TryGetValue("subtitleStyle",out captionStyle)&&captionStyle!=null)PatchSubtitleStyle(d.CaptionStyle,Map(captionStyle),true);
   if(timeline.TryGetValue("subtitleCues",out captions)&&captions!=null){
    foreach(var item in Items(timeline,"subtitleCues")){
     var cue=Map(item);var timing=Map(cue["timing"]);
     double start=McpNumber(timing,"startTime");
     object secondary;
     cue.TryGetValue("secondaryText",out secondary);
     d.Subtitles.Add(new SubtitleCue{Id=StringArg(cue,"id"),Start=start,End=start+McpNumber(timing,"duration"),
      Text=StringArg(cue,"text"),Secondary=secondary as string??""});
    }
    d.Subtitles=d.Subtitles.OrderBy(c=>c.Start).ToList();
   }
   ReadMacSceneEffects(d,timeline);
   d.PreserveAuthoredAutomaticZooms=timeline.ContainsKey("zoomClips")&&timeline["zoomClips"]!=null;
   d.Style.AutoZoom=d.Zooms.Any(z=>z.Automatic);
   ReadMacSegmentAudio(d,timeline,package,cache);
   ReadMacTimelineAudio(d,timeline,package,cache);
   ReadMacCameraMoves(d,timeline);
   ReadMacScreenMoves(d,timeline);
   var layers=new Dictionary<string,double>();
   ReadMacStickers(d,timeline,package,cache,layers);
   ReadMacPlacedVideos(d,timeline,package,cache,layers);
   ReadMacMotions(d,timeline,package,cache,layers,motionAssetIds);
   d.SetVisualLayerKeys(d.VisualLayerKeys().OrderBy(key=>layers[key]).ThenBy(key=>key[0]=='v'?0:key[0]=='s'?1:2)
    .ThenBy(key=>key.Substring(2),StringComparer.OrdinalIgnoreCase).ToArray());
   if(missing.Count>0)RecoverMissingMacSegments(d,primary,missing);
   d.Validate();
   return d;
  }

  static void ReadMacExportSettings(EditDocument doc,Dictionary<string,object> root){
   object raw;
   var settings=root.TryGetValue("exportSettings",out raw)&&raw!=null?Map(raw):new Dictionary<string,object>();
   double rate=settings.TryGetValue("frameRate",out raw)&&raw!=null?McpNumber(settings,"frameRate"):60;
   if(rate!=30&&rate!=60&&rate!=90&&rate!=120)throw new InvalidDataException("Unsupported Mac export frame rate.");
   string resolution=settings.TryGetValue("resolution",out raw)&&raw!=null?StringArg(settings,"resolution"):EditDocument.ExportResolutions[0];
   if(resolution!=EditDocument.ExportResolutions[0]&&resolution!="1080p"&&resolution!="1440p"&&resolution!="4K")
    throw new InvalidDataException("Unsupported Mac export resolution.");
   string codec=settings.TryGetValue("videoCodec",out raw)&&raw!=null?StringArg(settings,"videoCodec"):"h264";
   string quality=settings.TryGetValue("quality",out raw)&&raw!=null?StringArg(settings,"quality"):"high";
   if(!EditDocument.ExportCodecs.Any(choice=>choice[1]==codec)||!EditDocument.ExportQualities.Any(choice=>choice[1]==quality))
    throw new InvalidDataException("Unsupported Mac export codec or quality.");
   doc.ExportFrameRate=(int)rate;doc.ExportResolution=resolution;doc.ExportVideoCodec=codec;doc.ExportQuality=quality;
  }

  static double MacGlobalAudioGain(Dictionary<string,object> fields,string key,double fallback){
   object value;
   return fields.TryGetValue(key,out value)&&value!=null?McpNumber(fields,key):fallback;
  }

  static void ReadMacCutScene(EditDocument doc,Cut cut,Dictionary<string,object> settings,string package,string cache){
   object segmentCamera,segmentCanvas,segmentCursor,segmentMotion;
    object presetValue;
    if(settings.TryGetValue("presetID",out presetValue)&&presetValue!=null)cut.MacScenePresetId=StringArg(settings,"presetID");
    if(settings.TryGetValue("presetName",out presetValue)&&presetValue!=null)cut.MacScenePresetName=StringArg(settings,"presetName");
    if(settings.TryGetValue("motion",out segmentMotion)&&segmentMotion!=null){
     var segmentSettings=Map(segmentMotion);
     cut.MacSegmentSpring=ReadMacSpring(segmentSettings);
     cut.MacSegmentCursorMotion=ReadMacCursorMotion(segmentSettings,doc.MacDefaultCursorMotion);
    }
    if(settings.TryGetValue("cursor",out segmentCursor)&&segmentCursor!=null)
     cut.MacSegmentCursorStyle=ReadMacCursorAppearance(Map(segmentCursor));
    if(settings.TryGetValue("camera",out segmentCamera)&&segmentCamera!=null){
     cut.MacSegmentCameraStyle=new VideoClip{IsCamera=true};
     ReadMacCameraStyle(cut.MacSegmentCameraStyle,Map(segmentCamera));
    }
    if(settings.TryGetValue("canvas",out segmentCanvas)&&segmentCanvas!=null){
     cut.MacSegmentCanvasStyle=new Appearance();
     ReadMacCanvasStyle(doc,Map(segmentCanvas),package,cache,cut.MacSegmentCanvasStyle);
    }
  }
  static TransferredSceneStyle ReadMacTrackStyle(EditDocument doc,Dictionary<string,object> fields,string package,string cache){
   object style;
   if(!fields.TryGetValue("mainTrackStyle",out style)||style==null)return null;
   var settings=Map(style);var cut=new Cut();
   bool framed=MacFlag(settings,"usesFrameStyle");
   object appearance,scene;
   if(settings.TryGetValue("screenAppearance",out appearance)&&appearance!=null){
    cut.MacSegmentCanvasStyle=doc.Style.Copy();
    ReadMacScreenDecoration(cut.MacSegmentCanvasStyle,Map(appearance));
   }
   if(settings.TryGetValue("sceneStyle",out scene)&&scene!=null)ReadMacCutScene(doc,cut,Map(scene),package,cache);
   if(!framed){
    var canvas=cut.MacSegmentCanvasStyle??doc.Style.Copy();
    canvas.Frame="none";canvas.Padding=0;canvas.Radius=0;canvas.Shadow=0;
    cut.MacSegmentCanvasStyle=canvas;
   }
   return TransferredSceneStyle.FromCut(cut,framed);
  }
  static Dictionary<string,object> MacOverlayOrigin(Dictionary<string,object> media,string kind){
   object node,variant,clip;
   if(!media.TryGetValue("overlayOrigin",out node)||node==null||!Map(node).TryGetValue(kind,out variant)||variant==null)return null;
   return Map(variant).TryGetValue("_0",out clip)&&clip!=null?Map(clip):null;
  }
  static void ReadMacVideoOrigin(VideoClip clip,Dictionary<string,object> saved){
   if(saved==null)return;
   object position;
   if(saved.TryGetValue("position",out position)&&position!=null){
    var point=Map(position);clip.X=Bounded(point,"x",.5,0,1);clip.Y=Bounded(point,"y",.5,0,1);
   }
   clip.Width=Bounded(saved,"width",clip.Width,.02,1.5);
   clip.Opacity=Bounded(saved,"opacity",clip.Opacity,0,1);
   clip.MaskCornerRadius=Bounded(saved,"maskCornerRadius",clip.MaskCornerRadius,0,.5);
   string shape=StringArg(saved,"maskShape","rectangle");
   clip.MaskShape=shape=="rectangle"?"矩形":shape=="roundedRectangle"?"圆角矩形":shape=="circle"?"圆形":shape;
   string mode=StringArg(saved,"cameraMode","pictureInPicture");
   clip.CameraMode=mode=="original"||mode=="automatic"?"pictureInPicture":mode;
  }

  static void RecoverMissingMacSegments(EditDocument doc,RecordingAsset primary,HashSet<Cut> missing){
   doc.MacDroppedSourceSegments=missing.Count;
   doc.Cuts.RemoveAll(missing.Contains);
   if(doc.Cuts.Count==0){
    var full=primary.Source.CopyRange(0,primary.Source.SourceDuration);
    full.RecordingAssetId=primary.Id;full.Crop=null;doc.Cuts.Add(full);
   }
   // Mac retains authored overlay placements when it removes a stale main-track reference.
   // Limit any now-outside tail to the supported Windows program range.
   double length=doc.Length;
   RetimeTracks(doc,time=>Math.Min(length,time));
  }
  static void ReadMacSceneEffects(EditDocument doc,Dictionary<string,object> timeline){
   object field;
   if(timeline.TryGetValue("mosaicClips",out field)&&field!=null){
    foreach(var item in Items(timeline,"mosaicClips")){
     var clip=Map(item);var timing=Map(clip["timing"]);var rect=Map(clip["sourceRect"]);
     string style=StringArg(clip,"style","blur")=="spotlight"?"spotlight":"blur";
     double start=McpNumber(timing,"startTime"),end=start+McpNumber(timing,"duration");
     Interval(start,end,doc.Length);
     double x=Bounded(rect,"x",.35,0,.99),y=Bounded(rect,"y",.39,0,.99);
     string transition=StringArg(clip,"transitionStyle","none");
     if(transition!="none"&&transition!="linear"&&transition!="smooth")
      throw new InvalidDataException("An unsupported Mac redaction transition would be lost.");
     doc.Overlays.Add(new OverlayClip{Id=StringArg(clip,"id"),Kind=style,Name=style,Start=start,End=end,
      X=x,Y=y,Width=Bounded(rect,"width",.30,.01,1-x+1e-9),Height=Bounded(rect,"height",.22,.01,1-y+1e-9),
      Intensity=Bounded(clip,"intensity",.55,0,1),Dimming=EditDocument.Clamp(OptionalNumber(clip,"spotlightDimming",.22),0,.75),
      Corner=Bounded(clip,"cornerRadius",.08,0,.5),Transition=transition,
      Enter=Bounded(clip,"transitionInDuration",.3,0,2),Exit=Bounded(clip,"transitionOutDuration",.3,0,2)});
    }
   }
   if(timeline.TryGetValue("zoomClips",out field)&&field!=null){
    foreach(var item in Items(timeline,"zoomClips")){
     var clip=Map(item);
     double start=McpNumber(clip,"startTime"),end=McpNumber(clip,"endTime");
     Interval(start,end,doc.Length);
     var focus=Map(clip["focus"]);
     object rawOrigin;
     string origin=clip.TryGetValue("origin",out rawOrigin)&&rawOrigin!=null?StringArg(clip,"origin"):"manual";
     if(origin!="manual"&&origin!="automatic")throw new InvalidDataException("Unsupported Mac zoom origin.");
     string target=StringArg(clip,"target","recording");
     var zoom=new Zoom{Id=StringArg(clip,"id"),Start=start,End=end,ReturnAfterEnd=true,Automatic=target!="overlayVideo"&&origin=="automatic",
      Scale=Bounded(clip,"scale",1.6,1,4),Target=target,Easing=MacZoomEasing(StringArg(clip,"easing","")),
      X=Bounded(focus,"x",.5,0,1),Y=Bounded(focus,"y",.5,0,1),
      EnterDuration=Bounded(clip,"enterDuration",.7,0,5),ExitDuration=Bounded(clip,"exitDuration",.7,0,5),
      EnterProgressOffset=EditDocument.Clamp(OptionalNumber(clip,"enterProgressOffset",0),0,1),
      ExitProgressOffset=EditDocument.Clamp(OptionalNumber(clip,"exitProgressOffset",0),0,1),
      PreferredEnterDuration=clip.ContainsKey("preferredEnterDuration")&&clip["preferredEnterDuration"]!=null?(double?)Bounded(clip,"preferredEnterDuration",.7,0,5):null,
      PreferredExitDuration=clip.ContainsKey("preferredExitDuration")&&clip["preferredExitDuration"]!=null?(double?)Bounded(clip,"preferredExitDuration",.7,0,5):null};
     object curve;
     if(zoom.Easing=="custom"&&clip.TryGetValue("customCurve",out curve)&&curve!=null){
      var c=Map(curve);
      zoom.Curve=new ZoomCurve{X1=McpNumber(c,"x1"),Y1=McpNumber(c,"y1"),X2=McpNumber(c,"x2"),Y2=McpNumber(c,"y2")};
     }
     zoom.FocusEffect=ReadMacFocusEffect(clip,false);
     doc.Zooms.Add(zoom);
    }
   }
  }

  static bool MacFlag(Dictionary<string,object> args,string key){
   object value;
   if(!args.TryGetValue(key,out value)||value==null)return false;
   if(!(value is bool))throw new InvalidDataException("Mac presentation flag must be Boolean.");
   return (bool)value;
  }

  static void ApplyMacStickerLook(OverlayClip sticker,Dictionary<string,object> fields){
   var animations=new HashSet<string>{"none","fade","pop","slideLeft","slideRight","slideUp","slideDown",
    "slideTopLeft","slideTopRight","slideBottomLeft","slideBottomRight"};
   object point;
   var center=fields.TryGetValue("position",out point)&&point!=null?Map(point):new Dictionary<string,object>();
    sticker.Id=StringArg(fields,"id",sticker.Id);
    sticker.SourceStart=Bounded(fields,"sourceStart",0,0,3600);sticker.PlaybackRate=Bounded(fields,"playbackRate",1,.5,Cut.MaxSpeed);
    sticker.X=Bounded(center,"x",.5,0,1);sticker.Y=Bounded(center,"y",.5,0,1);
    sticker.Width=Bounded(fields,"width",.38,.02,1.5);
    sticker.Rotation=OptionalNumber(fields,"rotationDegrees",0);
    sticker.Opacity=Bounded(fields,"opacity",1,0,1);
    sticker.Corner=Bounded(fields,"cornerRadius",18,0,160);
    sticker.Border=Bounded(fields,"borderWidth",0,0,40);
    sticker.BorderColor=StringArg(fields,"borderColor","#FFFFFF");
    sticker.Shadow=Bounded(fields,"shadowOpacity",.24,0,1);
    sticker.ShadowRadius=Bounded(fields,"shadowRadius",30,0,80);
    sticker.ShadowX=OptionalNumber(fields,"shadowOffsetX",0);
    sticker.ShadowY=OptionalNumber(fields,"shadowOffsetY",12);
    sticker.BackdropBlur=Bounded(fields,"backdropBlur",20,0,60);
    sticker.HideScreen=MacFlag(fields,"hidesScreen");sticker.HideCamera=MacFlag(fields,"hidesCamera");
    sticker.BackdropBlurIncludesCamera=MacFlag(fields,"backdropBlurIncludesCamera");
    sticker.Animation=StringArg(fields,"animation","pop");
    sticker.Curve=StringArg(fields,"animationCurve","swift");
    object exit;
    sticker.ExitAnimation=fields.TryGetValue("exitAnimation",out exit)&&exit!=null?StringArg(fields,"exitAnimation"):"auto";
    if(!animations.Contains(sticker.Animation)||(sticker.ExitAnimation!="auto"&&!animations.Contains(sticker.ExitAnimation)))
     throw new InvalidDataException("Unsupported Mac sticker animation.");
    sticker.Enter=Bounded(fields,"enterDuration",.45,0,2);
    sticker.Exit=Bounded(fields,"exitDuration",.30,0,2);
  }
  static void ReadMacStickers(EditDocument doc,Dictionary<string,object> timeline,string package,string cache,Dictionary<string,double> layers){
   object entries;
   if(!timeline.TryGetValue("stickerClips",out entries)||entries==null)return;
   var stickers=new List<KeyValuePair<double,OverlayClip>>();
   foreach(var item in Items(timeline,"stickerClips")){
    var fields=Map(item);var timing=Map(fields["timing"]);
    double start=McpNumber(timing,"startTime"),end=start+McpNumber(timing,"duration");
    Interval(start,end,doc.Length);
    string path=ResolveMacPackageAsset(package,StringArg(fields,"relativePath"),"assets");
    var ext=Path.GetExtension(path).ToLowerInvariant();
    if(ext!=".png"&&ext!=".jpg"&&ext!=".jpeg"&&ext!=".gif"&&ext!=".tiff"&&ext!=".bmp")
     throw new InvalidDataException("This Mac sticker image format is not supported.");
    var sticker=OverlayClip.Image(path,start,end);
    ApplyMacStickerLook(sticker,fields);
    sticker.MainTrackStyle=ReadMacTrackStyle(doc,fields,package,cache);
    double layer=OptionalNumber(fields,"layerIndex",0);
    sticker.TimelineLane=MacTimelineLane("visual",layer);
    layers.Add("s:"+sticker.Id,layer);
    stickers.Add(new KeyValuePair<double,OverlayClip>(layer,sticker));
   }
   doc.Overlays.AddRange(stickers.OrderBy(pair=>pair.Key).Select(pair=>pair.Value));
  }

  static void ReadMacPlacedVideos(EditDocument doc,Dictionary<string,object> timeline,string package,string cache,Dictionary<string,double> layers){
   object entries;
   if(!timeline.TryGetValue("videoClips",out entries)||entries==null)return;
   foreach(var item in Items(timeline,"videoClips")){
    var fields=Map(item);var timing=Map(fields["timing"]);var center=Map(fields["position"]);
    double start=McpNumber(timing,"startTime"),duration=McpNumber(timing,"duration");
    Interval(start,start+duration,doc.Length);
    string original=MacPackageVideo(package,StringArg(fields,"sourcePath"));
    string file=CopyRecordingAsset(cache,original,"media");
    string leaf=Path.GetFileName(file);
    if(!doc.Assets.Any(a=>a.Id==leaf))doc.Assets.Add(new ProjectMedia{
     Id=leaf,FileName=leaf,Kind="video",Name=Path.GetFileNameWithoutExtension(original),PortablePath=file});
    var video=ProjectVideo.Probe(file);
    video.Id=StringArg(fields,"id");
    video.Name=Path.GetFileNameWithoutExtension(original);
    video.MainTrackStyle=ReadMacTrackStyle(doc,fields,package,cache);
    video.Start=start;video.Duration=duration;
    video.SourceStart=Bounded(fields,"sourceStart",0,0,video.SourceDuration);
    video.PlaybackRate=Bounded(fields,"playbackRate",1,.25,Cut.MaxSpeed);
    video.X=Bounded(center,"x",.5,0,1);video.Y=Bounded(center,"y",.5,0,1);
    video.Width=Bounded(fields,"width",1,.02,1.5);
    video.Opacity=Bounded(fields,"opacity",1,0,1);video.Volume=Bounded(fields,"volume",1,0,1);
    string shape=StringArg(fields,"maskShape", "矩形");
    video.MaskShape=shape=="rectangle"?"矩形":shape=="roundedRectangle"?"圆角矩形":shape=="circle"?"圆形":shape;
    video.MaskCornerRadius=Bounded(fields,"maskCornerRadius",.12,0,.5);
    string cameraMode=StringArg(fields,"cameraMode","pictureInPicture");
    video.CameraMode=cameraMode=="original"||cameraMode=="automatic"?"pictureInPicture":cameraMode;
    object attached;
    if(fields.TryGetValue("videoAudio",out attached)&&attached!=null){
     List<AudioClip> parts;
     ReadMacAudioAttachment(doc,package,cache,Map(attached),out video.DetachedAudioGroup,out parts,out video.OriginalDetachedAudio);
     if(parts!=null){
      video.ReattachedAudio=parts.Where(part=>part.Start<video.SourceDuration).Select(part=>new LinkedVideoAudioPart{
       SourceStart=part.Start,SourceEnd=Math.Min(video.SourceDuration,part.End),MediaStart=part.SourceStart,
       MediaPath=part.Path,MediaDuration=part.SourceDuration,MediaSecondsPerVideoSecond=part.PlaybackRate,
       Volume=part.Volume,IsMuted=part.IsMuted,FadeIn=part.FadeIn,FadeOut=Math.Max(0,part.FadeOut-Math.Max(0,part.End-video.SourceDuration))}).ToList();
     }
    }
    double layer=OptionalNumber(fields,"layerIndex",0);
    video.TimelineLane=MacTimelineLane("visual",layer);
    layers.Add("v:"+video.Id,layer);
    doc.VideoClips.Add(video);
   }
   doc.VideoClips=doc.VideoClips.OrderBy(v=>layers["v:"+v.Id]).ToList();
  }

  static string MacMotionAssetId(string path){
   using(var sha=System.Security.Cryptography.SHA256.Create()){
    var digest=sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant()));
    return new Guid(digest.Take(16).ToArray()).ToString("N");
   }
  }

  static Cut ReadMacMainMotion(EditDocument doc,Dictionary<string,object> segment,Dictionary<string,object> media,
   string package,string cache,double at,double start,double end,double speed,Dictionary<string,string> motionAssetIds=null){
   if(media.ContainsKey("imagePath")&&media["imagePath"]!=null)
    throw new InvalidDataException("A Mac main clip cannot describe both motion and a still image.");
   string path=MacPackageFile(package,StringArg(media,"motionPath")),html=ReadHtml(path);
   var slot=ReadImportedMotionSlot(media,html);
   var cut=new Cut{Id=StringArg(segment,"id"),Black=true,Start=start,End=end,Speed=speed};
   var motion=new HtmlMotionClip{MainId=cut.Id,AssetId=motionAssetIds!=null&&motionAssetIds.ContainsKey(path)?motionAssetIds[path]:MacMotionAssetId(path),Name=StringArg(media,"name",Path.GetFileNameWithoutExtension(path)),Html=html,
    Start=at,Duration=cut.Length,SourceStart=start,SourceDuration=Bounded(media,"fileDuration",end,end-1e-8,3600),
    Framed=MacFlag(media,"usesFrameStyle"),Properties=ScriptData(html,"dogsc-params"),CameraSlot=slot};
   object aspect;
   if(media.TryGetValue("sourceAspectRatio",out aspect)&&aspect!=null){
    double value=McpNumber(media,"sourceAspectRatio");
    if(EditDocument.Finite(value)&&value>0)motion.MainSourceAspect=value;
   }
   var previous=MacOverlayOrigin(media,"animation");object point;
   if(previous!=null){
    motion.Width=Bounded(previous,"width",motion.Width,.02,1.5);motion.Opacity=Bounded(previous,"opacity",motion.Opacity,0,1);
    if(previous.TryGetValue("position",out point)&&point!=null){
     var center=Map(point);motion.X=Bounded(center,"x",.5,0,1);motion.Y=Bounded(center,"y",.5,0,1);
    }
   }
   ApplyMacMotionData(doc,motion,media,package,cache);
   object sound;
   var transfer=media.TryGetValue("transferSound",out sound)&&sound!=null?Map(sound):null;
   var pathValue=transfer!=null?StringArg(transfer,"path"):
    media.TryGetValue("soundPath",out sound)&&sound!=null?StringArg(media,"soundPath"):null;
   if(pathValue!=null)ReadMacMotionAudio(doc,motion,package,cache,pathValue,transfer,speed);
   doc.MotionClips.Add(motion);
   return cut;
  }

  static void ReadMacCanvasStyle(EditDocument doc,Dictionary<string,object> canvas,string package,string cache,Appearance appearance=null){
   var style=appearance??doc.Style;
   // Mac authors geometry at a 1080px short edge; Windows uses a 720px short edge.
   const double points=720d/1080;
   string ratio=StringArg(canvas,"aspectRatio","适应");
   if(!SceneLayout.AspectRatios.Contains(ratio))throw new InvalidDataException("Unsupported Mac canvas aspect ratio.");
   style.Ratio=ratio;
   object item;
   if(canvas.TryGetValue("customAspectRatio",out item)&&item!=null){
    var size=Map(item);style.RatioWidth=Bounded(size,"width",16,.001,Double.MaxValue);
    style.RatioHeight=Bounded(size,"height",9,.001,Double.MaxValue);
   }
   if(canvas.TryGetValue("crop",out item)&&item!=null)style.Crop=ReadScopedCrop(item);
   if(canvas.TryGetValue("contentPosition",out item)&&item!=null){
    var point=Map(item);style.X=Bounded(point,"x",.5,0,1);style.Y=Bounded(point,"y",.5,0,1);
   }
   style.Padding=Bounded(canvas,"padding",100,0,270)*points;
   style.Scale=Bounded(canvas,"contentScale",1,.5,1.5);
   ReadMacScreenDecoration(style,canvas);
   style.Background="obsidianGrid";
   style.PatternScale=Bounded(canvas,"patternScale",1,.4,6);
   style.PatternOpacity=Bounded(canvas,"patternOpacity",1,0,1);
   style.BackgroundBlur=Bounded(canvas,"backgroundBlur",0,0,40);
   if(canvas.TryGetValue("backgroundSource",out item)&&item!=null){
    var background=Map(item);string kind=StringArg(background,"kind");
    if(kind=="pattern"||kind=="dynamicFlow"){
     string preset=StringArg(background,kind=="pattern"?"patternPreset":"dynamicPreset");
     if(!CanvasBackgroundPresets.Known(preset))throw new InvalidDataException("Unsupported Mac background preset.");
     style.Background=CanvasBackgroundPresets.Canonical(preset);
    }else if(kind=="projectVideo"){
     style.VideoBackgroundPath=CopyRecordingAsset(cache,MacPackageVideo(package,StringArg(background,"relativePath"),"assets","Sources"),"backgrounds");
     style.Background="video";
    }else if(kind=="projectImage"){
     string original=ResolveMacPackageAsset(package,StringArg(background,"relativePath"),"assets","Sources");
     string ext=Path.GetExtension(original).ToLowerInvariant();
     if(!new[]{".png",".jpg",".jpeg",".bmp",".gif",".tif",".tiff"}.Contains(ext))
      throw new InvalidDataException("Unsupported Mac canvas wallpaper image format.");
     string path=CopyRecordingAsset(cache,original,"media"),leaf=Path.GetFileName(path);
     if(!doc.Assets.Any(a=>a.Id==leaf))doc.Assets.Add(new ProjectMedia{Id=leaf,FileName=leaf,
      Kind="image",Name=Path.GetFileNameWithoutExtension(original),PortablePath=path});
     style.ImagePath=path;
     style.Background="image";
    }
    // Absolute Mac wallpapers are never opened on Windows.
   }
  }

  static Appearance ReadMacInsertedDecoration(Dictionary<string,object> source){
   object value;
   if(!source.TryGetValue("screenAppearance",out value)||value==null)return null;
   var decoration=new Appearance();
   ReadMacScreenDecoration(decoration,Map(value));
   return decoration;
  }
  static void ReadMacScreenDecoration(Appearance style,Dictionary<string,object> canvas){
   const double points=720d/1080;
   style.Radius=Bounded(canvas,"cornerRadius",24,0,120)*points;
   style.Border=Bounded(canvas,"borderWidth",0,0,60)*points;
   style.BorderOpacity=Bounded(canvas,"insetOpacity",.125,0,1);
   style.Shadow=Bounded(canvas,"shadowStrength",.28,0,1)*100;
   var hex=StringArg(canvas,"borderHex",StringArg(canvas,"borderColor","#FFFFFF")).Trim();
   if(!System.Text.RegularExpressions.Regex.IsMatch(hex,@"\A#?[0-9A-Fa-f]{6}\z"))throw new InvalidDataException("Invalid Mac canvas border color.");
   style.BorderColor="#"+hex.TrimStart('#').ToUpperInvariant();
   string frame=StringArg(canvas,"screenFrame","none");
   switch(frame){
    case "windowLight":frame="window";break;
    case "windowDark":frame="dark";break;
    case "none":case "browserLight":case "browserDark":break;
    case "paperWhite":case "graphite":frame="none";break;
    default:if(!Appearance.IsDeviceFrame(frame))throw new InvalidDataException("Unsupported Mac screen frame.");break;
   }
   style.Frame=frame;
   style.MacFrameGeometry=true;
   style.ScreenFrameScale=Bounded(canvas,"screenFrameScale",1,.6,1.6);
   style.ScreenFrameToolbarScale=Bounded(canvas,"screenFrameToolbarScale",1,.65,1.6);
   object corner;
   if(canvas.TryGetValue("screenFrameOuterCornerRadius",out corner)&&corner!=null)
    style.ScreenFrameOuterCornerRadius=Bounded(canvas,"screenFrameOuterCornerRadius",22,0,160);
   if(canvas.TryGetValue("screenFrameContentCornerRadius",out corner)&&corner!=null)
    style.ScreenFrameContentCornerRadius=Bounded(canvas,"screenFrameContentCornerRadius",0,0,160);
   style.FrameTitle=StringArg(canvas,"screenFrameTitle","");
   style.BrowserAddress=StringArg(canvas,"screenFrameBrowserAddress","");
  }

  static ImportedFocusEffect ReadMacFocusEffect(Dictionary<string,object> clip,bool screen){
   object value;
   if(!clip.TryGetValue("focusEffect",out value)||value==null)return null;
   var fields=Map(value);
   bool legacy=screen&&!fields.ContainsKey("shape");
   string shape=StringArg(fields,"shape",screen?"linear":"radial"),target=legacy?"fixed":StringArg(fields,"target","animation");
   if(shape!="linear"&&shape!="radial"||target!="animation"&&target!="pointer"&&target!="fixed")
    throw new InvalidDataException("Unsupported Mac focus effect.");
   var effect=new ImportedFocusEffect{Shape=shape,Target=target,
    Size=Bounded(fields,"size",.45,.1,1),Softness=Bounded(fields,"softness",.5,0,1),
    Blur=Bounded(fields,"blur",.35,0,1),Dimming=legacy?0:Bounded(fields,"dimming",.18,0,1),
    Angle=Bounded(fields,"angleDegrees",0,0,360)};
   if(fields.TryGetValue("center",out value)&&value!=null){
    var point=Map(value);
    effect.X=Bounded(point,"x",.5,0,1);effect.Y=Bounded(point,"y",.5,0,1);
   }
   return effect;
  }

  static string ReadMacMotionGroup(Dictionary<string,object> clip){
   object value;
   if(!clip.TryGetValue("groupID",out value)||value==null)return null;
   Guid group;
   if(!Guid.TryParse(value as string,out group))throw new InvalidDataException("Invalid Mac motion group identifier.");
   return group.ToString("D");
  }

  static double? ReadMacPreferredDuration(Dictionary<string,object> timing,string key){
   object value;
   return timing.TryGetValue(key,out value)&&value!=null ? (double?)McpNumber(timing,key) : null;
  }

  static void ReadMacScreenMoves(EditDocument doc,Dictionary<string,object> timeline){
   object entries;
   if(!timeline.TryGetValue("screenMotionClips",out entries)||entries==null)return;
   foreach(var item in Items(timeline,"screenMotionClips")){
    var clip=Map(item);var timing=Map(clip["timing"]);var target=Map(clip["target"]);
    var center=Map(target["position"]);
    double start=McpNumber(timing,"startTime"),end=start+McpNumber(timing,"duration");
    Interval(start,end,doc.Length);
    var move=new ScreenMotionClip{Id=StringArg(clip,"id"),Start=start,End=end,PostRoll=true,GroupId=ReadMacMotionGroup(clip),
     Easing=MacZoomEasing(StringArg(timing,"easing","")),Transition=Bounded(timing,"leadInDuration",.55,0,5),
     Return=Bounded(timing,"returnDuration",0,0,5),LeadOffset=Bounded(timing,"leadInProgressOffset",0,0,1),
     ReturnOffset=Bounded(timing,"returnProgressOffset",0,0,1),
     PreferredLeadInDuration=ReadMacPreferredDuration(timing,"preferredLeadInDuration"),
     PreferredReturnDuration=ReadMacPreferredDuration(timing,"preferredReturnDuration"),Target=new ScreenMotionState{
      X=Bounded(center,"x",.5,0,1),Y=Bounded(center,"y",.5,0,1),Scale=Bounded(target,"scale",1,.25,4),
      RotationX=Bounded(target,"rotationX",0,-60,60),RotationY=Bounded(target,"rotationY",0,-60,60),
      RotationZ=Bounded(target,"rotationZ",0,-30,30),Perspective=Bounded(target,"perspective",.65,0,2)}};
    object custom;
    if(move.Easing=="custom"&&timing.TryGetValue("customCurve",out custom)&&custom!=null){
     var c=Map(custom);
     move.Curve=new ZoomCurve{X1=Bounded(c,"x1",.65,0,1),Y1=Bounded(c,"y1",0,0,1),X2=Bounded(c,"x2",.35,0,1),Y2=Bounded(c,"y2",1,0,1)};
    }
    move.FocusEffect=ReadMacFocusEffect(clip,true);
    doc.ScreenMotions.Add(move);
   }
   doc.ScreenMotions=doc.ScreenMotions.OrderBy(m=>m.Start).ToList();
  }

  static void ReadMacCameraMoves(EditDocument doc,Dictionary<string,object> timeline){
   object entries;
   if(!timeline.TryGetValue("cameraMotionClips",out entries)||entries==null)return;
   foreach(var item in Items(timeline,"cameraMotionClips")){
    var clip=Map(item);var timing=Map(clip["timing"]);var target=Map(clip["target"]);
    var center=Map(target["position"]);var layout=Map(target["layout"]);
    double start=McpNumber(timing,"startTime"),end=start+McpNumber(timing,"duration");
    Interval(start,end,doc.Length);
    string kind=StringArg(layout,"kind"),shape;
    if(kind=="fullscreen")shape="fullscreen";
    else if(kind=="shape"){
     switch(StringArg(layout,"shape")){
      case "方形":shape="square";break;
      case "横向":shape="horizontal";break;
      case "纵向":shape="vertical";break;
      case "原始比例":shape="original";break;
      case "圆形":shape="circle";break;
      case "矩形":shape="rectangle";break;
      case "圆角矩形":shape="roundedRectangle";break;
      default:throw new InvalidDataException("Unsupported Mac camera motion mask.");
     }
    }else throw new InvalidDataException("Unsupported Mac camera motion layout.");
    var move=new CameraMove{Id=StringArg(clip,"id"),Start=start,End=end,Layout=shape,MacTiming=true,GroupId=ReadMacMotionGroup(clip),
     Easing=MacZoomEasing(StringArg(timing,"easing","")),Enter=Bounded(timing,"leadInDuration",.55,0,5),
     Exit=Bounded(timing,"returnDuration",0,0,5),LeadOffset=Bounded(timing,"leadInProgressOffset",0,0,1),
     ReturnOffset=Bounded(timing,"returnProgressOffset",0,0,1),
     PreferredLeadInDuration=ReadMacPreferredDuration(timing,"preferredLeadInDuration"),
     PreferredReturnDuration=ReadMacPreferredDuration(timing,"preferredReturnDuration"),
     X=Bounded(center,"x",.5,0,1),Y=Bounded(center,"y",.5,0,1),Width=Bounded(target,"size",.35,.02,1.5),
     Roundness=Bounded(target,"roundness",.5,0,.5),Opacity=Bounded(target,"opacity",1,0,1)};
    object custom;
    if(move.Easing=="custom"&&timing.TryGetValue("customCurve",out custom)&&custom!=null){
     var c=Map(custom);
     move.Curve=new ZoomCurve{X1=McpNumber(c,"x1"),Y1=McpNumber(c,"y1"),X2=McpNumber(c,"x2"),Y2=McpNumber(c,"y2")};
    }
    doc.CameraMoves.Add(move);
   }
   doc.CameraMoves=doc.CameraMoves.OrderBy(m=>m.Start).ToList();
  }

  static void ReadMacSegmentAudio(EditDocument doc,Dictionary<string,object> timeline,string package,string cache){
   object entries;
   if(!timeline.TryGetValue("primarySegmentAudioOverrides",out entries)||entries==null)return;
   var cuts=doc.Cuts.ToDictionary(c=>c.Id,StringComparer.OrdinalIgnoreCase);
   var fields=entries as Dictionary<string,object>;
   if(fields==null){
    var pairs=entries as System.Collections.IList;
    if(pairs==null||pairs.Count%2!=0)throw new InvalidDataException("Invalid primary segment audio overrides.");
    fields=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
    for(int i=0;i<pairs.Count;i+=2){
     var id=pairs[i] as string;
     if(String.IsNullOrEmpty(id)||fields.ContainsKey(id))throw new InvalidDataException("Invalid primary segment audio ID.");
     fields.Add(id,pairs[i+1]);
    }
   }
   foreach(var pair in fields){
    Cut cut;
    if(cuts.TryGetValue(pair.Key,out cut)&&pair.Value!=null){
     var changes=Map(pair.Value);
     var levels=changes.Where(k=>k.Key!="videoAudio").ToDictionary(k=>k.Key,k=>k.Value);
     cut.AudioOverride=PatchSegmentAudio(cut.AudioOverride,levels);
     object attached;
     if(changes.TryGetValue("videoAudio",out attached)&&attached!=null){
      List<AudioClip> parts;
      ReadMacAudioAttachment(doc,package,cache,Map(attached),out cut.DetachedPrimaryAudio,out parts,out cut.OriginalDetachedPrimaryAudio);
      cut.ReattachedPrimaryAudio=parts;
     }
    }
   }
  }

  static string MacAudioGroup(string value){
   Guid id;
   if(!Guid.TryParse(value,out id))throw new InvalidDataException("Invalid Mac video-audio group ID.");
   return id.ToString("N");
  }

  static AudioClip ReadMacAudioClip(EditDocument doc,Dictionary<string,object> fields,string package,string cache,bool link){
   var timing=Map(fields["timing"]);
   double start=McpNumber(timing,"startTime"),length=McpNumber(timing,"duration");
   if(!link)Interval(start,start+length,doc.Length);
   else if(start<0||length<=0||!EditDocument.Finite(start+length))throw new InvalidDataException("Invalid linked audio timing.");
   string original=MacPackageFile(package,StringArg(fields,"sourcePath"));
   string type=MediaKind(original);object origin;
   bool hasOrigin=fields.TryGetValue("videoOrigin",out origin)&&origin!=null;
   if(type!="audio"&&(type!="video"||!link&&!hasOrigin))throw new InvalidDataException("Unsupported Mac timeline audio format.");
   string path=CopyRecordingAsset(cache,original,"media"),leaf=Path.GetFileName(path),name=Path.GetFileNameWithoutExtension(original);
   if(!doc.Assets.Any(a=>a.Id==leaf))doc.Assets.Add(new ProjectMedia{Id=leaf,FileName=leaf,Kind=type,Name=name,PortablePath=path});
   string kind=StringArg(fields,"kind","music");
   var audio=new AudioClip{Id=StringArg(fields,"id"),Path=path,Name=name,Kind=kind,Start=start,Duration=length,
    SourceStart=Bounded(fields,"sourceStart",0,0,Double.MaxValue),SourceDuration=ProjectAudio.ProbeAudio(path),
    PlaybackRate=Bounded(fields,"playbackRate",1,link||hasOrigin?.01:.5,link||hasOrigin?400:2),Volume=Bounded(fields,"volume",.6,0,1),
    FadeIn=Bounded(fields,"fadeIn",0,0,length),FadeOut=Bounded(fields,"fadeOut",0,0,length),
    IsMuted=MacFlag(fields,"isMuted"),DucksUnderSpeech=BooleanArg(fields,"ducksUnderSpeech",kind=="music")};
   if(hasOrigin){
    var owner=Map(origin);
    audio.DetachedVideoGroup=MacAudioGroup(StringArg(owner,"group"));
    audio.DetachedMicrophone=MacFlag(owner,"microphone");
    audio.NormalizeRecordingSpeech=MacFlag(owner,"normalizesAsVoice");
    audio.VideoSecondsPerAudioSecond=Bounded(owner,"videoSecondsPerAudioSecond",1,.00001,100000);
    audio.VideoTimeAtAudioZero=OptionalNumber(owner,"videoTimeAtAudioZero",0);
    if(!link)audio.VideoRateAtDetach=Bounded(owner,"videoRateAtDetach",1,.01,400);
   }
   if(link){
    // Mac linked parts already carry video-local timing and playback rates.
    audio.DetachedVideoGroup=audio.DetachedVideoGroup??Guid.NewGuid().ToString("N");
    audio.VideoRateAtDetach=null;
    audio.VideoSecondsPerAudioSecond=1/audio.PlaybackRate;
    audio.VideoTimeAtAudioZero=start-audio.SourceStart/audio.PlaybackRate;
   }
   return audio;
  }

  static void ReadMacAudioAttachment(EditDocument doc,string package,string cache,Dictionary<string,object> attachment,
   out string detached,out List<AudioClip> linked,out List<AudioClip> native){
   detached=null;linked=null;native=null;
   object value;
   if(attachment.TryGetValue("detached",out value)&&value!=null){
    var fields=Map(value);object entries;
    detached=MacAudioGroup(StringArg(fields,"_0"));
    if(fields.TryGetValue("nativeParts",out entries)&&entries!=null){
     var parts=entries as System.Collections.IList;
     if(parts==null)throw new InvalidDataException("Invalid Mac native detached audio snapshot.");
     native=parts.Cast<object>().Select(item=>ReadMacAudioClip(doc,Map(item),package,cache,true)).ToList();
    }
   }
   else if(attachment.TryGetValue("linked",out value)&&value!=null){
    object array;
    var fields=Map(value);
    var parts=fields.TryGetValue("_0",out array)?array as System.Collections.IList:null;
    if(parts==null)throw new InvalidDataException("Invalid Mac linked audio clips.");
    linked=parts.Cast<object>().Select(item=>ReadMacAudioClip(doc,Map(item),package,cache,true)).ToList();
   }
   else throw new InvalidDataException("Unsupported Mac video-audio attachment.");
  }

  static void ReadMacTimelineAudio(EditDocument doc,Dictionary<string,object> timeline,string package,string cache){
   object entries;
   if(!timeline.TryGetValue("audioClips",out entries)||entries==null)return;
   var audio=new List<KeyValuePair<double,AudioClip>>();
   foreach(var item in Items(timeline,"audioClips")){
    var fields=Map(item);
    var clip=ReadMacAudioClip(doc,fields,package,cache,false);
    double lane=OptionalNumber(fields,"lane",clip.Kind=="music"?0:1);
    clip.TimelineLane=MacTimelineLane("audio",lane);
    audio.Add(new KeyValuePair<double,AudioClip>(lane,clip));
   }
   doc.AudioClips.AddRange(audio.OrderBy(item=>item.Key).Select(item=>item.Value));
  }

  static string MacTimelineLane(string kind,double index){
   if(index!=Math.Truncate(index))throw new InvalidDataException("Invalid Mac timeline lane index.");
   return "mac:"+kind+":"+index.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
  }

  static void ReadMacVideoSound(Cut cut,Dictionary<string,object> media,string package,string cache,string original,string owned){
   object value;
   var style=media.TryGetValue("transferSound",out value)&&value!=null?Map(value):new Dictionary<string,object>();
   double gain=Bounded(style,"volume",1,0,1);
   cut.AudioOverride=new SegmentAudioMix{SystemVolume=gain,IsSystemMuted=false};
   string relative=style.TryGetValue("path",out value)&&value!=null?StringArg(style,"path"):
    media.TryGetValue("soundPath",out value)&&value!=null?StringArg(media,"soundPath"):null;
   double enter=Math.Max(0,OptionalNumber(style,"fadeIn",0)),exit=Math.Max(0,OptionalNumber(style,"fadeOut",0));
   if(relative==null&&enter==0&&exit==0)return;
   // Preserve the fact that Mac chose a replacement even when its file is unavailable:
   // dropping the choice entirely would play the unrequested embedded audio.
   var clip=new AudioClip {Name=cut.OverlayVideoOrigin.Name,Kind="effect",DucksUnderSpeech=false,FadeIn=enter,FadeOut=exit};
   cut.InsertedVideoSound=clip;
   string chosen;
   try{chosen=relative==null?original:MacPackageFile(package,relative);}
   catch(FileNotFoundException){return;}
   catch(DirectoryNotFoundException){return;}
   bool embedded=String.Equals(chosen,original,StringComparison.OrdinalIgnoreCase);
   if(embedded){
    if(cut.SourceAudio){clip.Path=owned;clip.SourceDuration=cut.SourceDuration;}
    return;
   }
   double duration;
   if(!ProjectAudio.TryProbeLocalSound(chosen,out duration))return;
   clip.Path=CopyRecordingAsset(cache,chosen,"media");clip.SourceDuration=duration;
  }

  static void ReadMacMotionAudio(EditDocument doc,HtmlMotionClip motion,string package,string cache,string relative,
   Dictionary<string,object> style,double speed){
   // The fixed Mac version stores authored scores under Inserted/TemplateSounds/v1-<sha256>.wav.
   string scorePath=Path.Combine(package,"Inserted","TemplateSounds",Path.GetFileName(relative));
   motion.CustomSoundtrack=true;
   string source;
   try{source=MacPackageFile(package,relative);}
   catch(FileNotFoundException){motion.SoundtrackUnavailable=true;return;}
   catch(DirectoryNotFoundException){motion.SoundtrackUnavailable=true;return;}
   if(string.Equals(source,scorePath,StringComparison.OrdinalIgnoreCase)&&
    System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(source),@"\Av1-[0-9a-f]{64}\.wav\z",
     System.Text.RegularExpressions.RegexOptions.IgnoreCase)&&MotionScriptValue(motion.Html,"dogsc-sound")!=null)
    motion.CustomSoundtrack=false;
   double duration;
   if(MediaKind(source)!="audio"||!ProjectAudio.TryProbeLocalSound(source,out duration)){
    motion.SoundtrackUnavailable=true;
    return;
   }
   string path=CopyRecordingAsset(cache,source,"media");
   string leaf=Path.GetFileName(path);
   if(!doc.Assets.Any(a=>a.Id==leaf))doc.Assets.Add(new ProjectMedia{
    Id=leaf,FileName=leaf,Kind="audio",Name=Path.GetFileNameWithoutExtension(source),PortablePath=path});
   double sourceStart=Math.Min(duration,motion.SourceStart);
   double length=Math.Min(motion.Duration,(duration-sourceStart)/speed);
   var settings=style??new Dictionary<string,object>();
   var audio=new AudioClip{Name=motion.Name+" sound",Path=path,Kind="effect",Start=motion.Start,Duration=length,
    SourceStart=sourceStart,SourceDuration=duration,Volume=Bounded(settings,"volume",1,0,1),
    FadeIn=EditDocument.Clamp(OptionalNumber(settings,"fadeIn",0),0,length),
    FadeOut=EditDocument.Clamp(OptionalNumber(settings,"fadeOut",0),0,length)};
   motion.AudioId=audio.Id;
   doc.AudioClips.Add(audio);
  }

  static void ReadMacMotions(EditDocument doc,Dictionary<string,object> timeline,string package,string cache,Dictionary<string,double> layers,Dictionary<string,string> motionAssetIds){
   object entries;
   if(!timeline.TryGetValue("animationClips",out entries)||entries==null)return;
   foreach(var item in Items(timeline,"animationClips")){
    var fields=Map(item);if(RetiredMacAnimation(StringArg(fields,"sourcePath")))continue;
    var timing=Map(fields["timing"]);var center=Map(fields["position"]);
    double playback=Bounded(fields,"playbackRate",1,.5,Cut.MaxSpeed);
    double start=McpNumber(timing,"startTime"),duration=McpNumber(timing,"duration");
    Interval(start,start+duration,doc.Length);
    string path=MacPackageFile(package,StringArg(fields,"sourcePath")),html=ReadHtml(path);
    var slot=ReadImportedMotionSlot(fields,html);
    var motion=new HtmlMotionClip{Id=StringArg(fields,"id"),AssetId=motionAssetIds!=null&&motionAssetIds.ContainsKey(path)?motionAssetIds[path]:MacMotionAssetId(path),Name=Path.GetFileNameWithoutExtension(path),Html=html,PlaybackRate=playback,
     MainTrackStyle=ReadMacTrackStyle(doc,fields,package,cache),
     Start=start,Duration=duration,SourceStart=Bounded(fields,"timeOffset",0,0,3600),
     X=Bounded(center,"x",.5,0,1),Y=Bounded(center,"y",.5,0,1),Width=Bounded(fields,"width",.5,.02,ProjectMotion.MaxWidth),
     Opacity=Bounded(fields,"opacity",1,0,1),Properties=ScriptData(html,"dogsc-params"),CameraSlot=slot};
    motion.SourceDuration=motion.SourceStart+motion.Duration*motion.PlaybackRate;
    ApplyMacMotionData(doc,motion,fields,package,cache);
    object sound;
    if(fields.TryGetValue("soundtrack",out sound)&&sound!=null){
     var audio=Map(sound);
     ReadMacMotionAudio(doc,motion,package,cache,StringArg(audio,"path"),audio,motion.PlaybackRate);
    }
    double layer=OptionalNumber(fields,"layerIndex",0);
    motion.TimelineLane=MacTimelineLane("visual",layer);
    layers.Add("m:"+motion.Id,layer);
    doc.MotionClips.Add(motion);
   }
   doc.MotionClips=doc.MotionClips.OrderBy(m=>layers.ContainsKey("m:"+m.Id)?layers["m:"+m.Id]:0).ToList();
  }

  static Dictionary<string,object> ReadImportedMotionSlot(Dictionary<string,object> fields,string html){
   object value;
   if(!fields.TryGetValue("cameraSlot",out value)||value==null)return ReadMotionCameraSlot(html);
   var slot=NormalizeCameraSlot(value);
   if(slot==null)throw new InvalidDataException("Invalid Mac motion camera slot.");
   return slot;
  }

  static void ApplyMacMotionData(EditDocument doc,HtmlMotionClip motion,Dictionary<string,object> fields,string package,string cache){
    object value;
    if(fields.TryGetValue("properties",out value)&&value!=null)
     foreach(var pair in Map(value)){
      var tagged=Map(pair.Value);
      if(tagged.Count!=1||!new[]{"string","number","boolean","color"}.Contains(tagged.Keys.Single()))
       throw new InvalidDataException("Unknown Mac motion property type.");
      motion.Properties[pair.Key]=Map(tagged.Values.Single())["_0"];
     }
    if(fields.TryGetValue("elementEdits",out value)&&value!=null){
     var edits=new Dictionary<string,object>();
     foreach(var pair in Map(value)){
      var edit=Map(pair.Value).Where(option=>option.Value!=null).ToDictionary(option=>option.Key,option=>option.Value);
      if(edit.ContainsKey("image")){
       string original=MacPackageFile(package,StringArg(edit,"image"));
       string extension=Path.GetExtension(original).ToLowerInvariant();
       if(!new[]{".png",".jpg",".jpeg",".webp",".gif"}.Contains(extension)||new FileInfo(original).Length>8*1024*1024)
        throw new InvalidDataException("The Mac motion image must be a PNG, JPEG, WebP or GIF under 8 MB.");
       string file=CopyRecordingAsset(cache,original,"media"),leaf=Path.GetFileName(file);
       if(!doc.Assets.Any(asset=>asset.Id==leaf))
        doc.Assets.Add(new ProjectMedia{Id=leaf,FileName=leaf,Kind="image",Name=Path.GetFileNameWithoutExtension(original),PortablePath=file});
       edit["image"]=file;
      }
      edits.Add(pair.Key,edit);
     }
     motion.ElementEdits=edits;
     RenderMotionEdits(doc,motion.ElementEdits);
    }
  }

  static string MacZoomEasing(string easing){
   switch(easing){
    case "linear":case "线性":return "linear";
    case "quadratic":case "二次方缓动":return "quadratic";
    case "quintic":case "\u4e94\u6b21\u5e73\u6ed1":return "quintic";
    case "spring":case "弹簧":return "spring";
    case "custom":case "\u81ea\u5b9a\u4e49\u66f2\u7ebf":return "custom";
    default:return "cubic";
   }
  }

  static IEnumerable<RecordingAsset> PrepareRecordingSources(string path,string cache,List<ProjectMedia> media){
   string package=FindMacProjectPackage(path);
   if(package!=null){
    var recordings=ReadMacRecordingSources(ReadMacProject(package),package,cache,media).ToArray();
    foreach(var recording in recordings)yield return OwnRecordingSource(recording,cache,1);
    yield break;
   }
   if(!File.Exists(path))throw new FileNotFoundException("Recording source not found.",path);
   string name=Path.GetFileNameWithoutExtension(path);
   if(!Path.GetExtension(path).Equals(".dogscwin",StringComparison.OrdinalIgnoreCase)){
    yield return OwnRecordingSource(new RecordingAsset{Name=name,Source=CreateRecordingCut(StudioMedia.Import(path))},cache,1);
    yield break;
   }

   var from=EditDocument.ReadProject(path);
   from.Validate();
   string projectIdentity="project:"+from.AssetWorkspaceId+":";
   var primary=new RecordingAsset{
    Name=string.IsNullOrWhiteSpace(from.Name)?name:from.Name,
    ImportIdentity=projectIdentity+"primary",Source=CreateRecordingCut(StudioMedia.Import(from.Source)),CaptureMode=from.CaptureMode,
    Camera=from.VideoClips.LastOrDefault(v=>v.IsCamera&&v.FollowsRecording),
    SystemAudio=from.AudioClips.Where(a=>a.FollowsRecording).ToList(),
    Pointer=from.IndependentCursor?from.Pointer:new List<PointerSample>(),Markers=from.RecordingMarkers
   };
   primary.Source.Crop=from.Style.Crop.Copy();
   yield return OwnRecordingSource(primary,cache,from.Style.SystemGain);

   var represented=new HashSet<string>(StringComparer.OrdinalIgnoreCase){from.Source};
   foreach(var asset in from.Recordings){
    represented.Add(asset.Source.SourcePath);
    asset.ImportIdentity=projectIdentity+asset.Id;
    yield return OwnRecordingSource(asset,cache,from.Style.SystemGain);
   }

   // Older projects could append a raw source straight to the main track without a library entry.
   var html=new HashSet<string>(from.MotionClips.Where(m=>m.MainId!=null).Select(m=>m.MainId));
   foreach(var cut in from.Cuts.Where(c=>!c.Black&&c.SourcePath!=null&&c.RecordingAssetId==null&&!html.Contains(c.Id))){
    if(!represented.Add(cut.SourcePath))continue;
    var source=CreateRecordingCut(StudioMedia.Import(cut.SourcePath));
    source.Crop=from.RecordingCrop(cut,false);
    var asset=new RecordingAsset{Name=Path.GetFileNameWithoutExtension(cut.SourcePath),Source=source};
    yield return OwnRecordingSource(asset,cache,from.Style.SystemGain);
   }
  }

  static RecordingAsset OwnRecordingSource(RecordingAsset asset,string cache,double systemGain){
   string original=asset.Source.SourcePath;
   asset.Id=Guid.NewGuid().ToString("N");
   asset.Source.SourcePath=CopyRecordingAsset(cache,original,"recordings");
   if(asset.Camera!=null){
    var camera=asset.Camera;
    camera.Id=Guid.NewGuid().ToString("N");
    camera.Path=CopyRecordingAsset(cache,camera.Path,"recording-cameras");
    camera.Duration=asset.Source.SourceDuration;camera.HasAudio=false;camera.Volume=0;
   }
   if(asset.Microphone!=null)asset.Microphone.Path=CopyRecordingAsset(cache,asset.Microphone.Path,"recording-audio");
   foreach(var track in asset.SystemAudio){
    track.Id=Guid.NewGuid().ToString("N");
    track.Path=String.Equals(track.Path,original,StringComparison.OrdinalIgnoreCase)
     ? asset.Source.SourcePath : CopyRecordingAsset(cache,track.Path,"recording-audio");
    track.Duration=asset.Source.SourceDuration;track.Volume*=systemGain;
    track.FadeIn=track.FadeOut=0;
   }
   return asset;
  }

  static string CopyRecordingAsset(string cache,string original,string kind){
   string reference=EditDocument.ProjectMediaReference(cache,original,kind);
   if(reference==original)throw new FileNotFoundException("Recording media is unavailable.",original);
   return EditDocument.ResolveProjectMedia(cache,reference,kind);
  }

  internal void PlaceRecordingSource(string id,double time){
   var next=EditDocument.Deserialize(Doc.Serialize());
   var asset=next.Recordings.Single(a=>a.Id==id);
   time=EditDocument.Clamp(EditDocument.Finite(time)?time:next.Length,0,next.Length);
   double offset=0;
   foreach(var clip in next.Cuts){
    if(Math.Abs(offset-time)<1.0/60){time=offset;break;}
    offset+=clip.Length;
   }
   if(next.Length-time<1.0/60)time=next.Length;
   var placed=asset.Source.CopyRange(0,asset.Source.SourceDuration);
   placed.RecordingAssetId=asset.Id;placed.Crop=null;
   InsertMainCut(next,time,placed);
   next.Validate();
   Checkpoint();
   Doc=next;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   Changed();
   Seek(time);LoadThumbnails();BuildInspector();
  }

  static Cut CreateRecordingCut(EditDocument media){
   return new Cut {SourcePath=media.Source,SourceDuration=media.Duration,SourceFrameRate=media.FrameRate,SourceAudio=media.Audio,SourceWidth=media.Width,SourceHeight=media.Height,End=media.Duration};
  }
  bool Save(){if(Doc==null)return true;try{Doc.RequireRelinkedMedia();if(FilePath==null){var dlg=new Microsoft.Win32.SaveFileDialog {Filter="DogSC Windows 项目|*.dogscwin",FileName=Doc.Name+".dogscwin"};if(dlg.ShowDialog(Window)!=true)return false;FilePath=dlg.FileName;}Doc.Save(FilePath);dirty=false;Update();Status("项目已保存 · "+FilePath);return true;}catch(Exception ex){Error(ex);return false;}}
  bool replacingCameraSource;
  VideoClip RecordedCamera {get{return Doc==null?null:Doc.VideoClips.LastOrDefault(v=>v.IsCamera&&v.FollowsRecording);}}
  VideoClip RecordingCamera(string sourceId){
   if(sourceId==null)return RecordedCamera;
   var asset=Doc==null?null:Doc.Recordings.FirstOrDefault(r=>r.Id==sourceId);
   return asset==null?null:asset.Camera;
  }
  async void ChooseRecordedCameraReplacement(string sourceId=null){
   var camera=RecordingCamera(sourceId);
   if(camera==null||replacingCameraSource||mcpExporting)return;
   var picker=new Microsoft.Win32.OpenFileDialog{
    Title="\u9009\u62e9\u66ff\u6362\u7528\u6444\u50cf\u5934\u6587\u4ef6",
    Filter="\u89c6\u9891|*.mp4;*.mov;*.mkv;*.webm;*.avi;*.m4v|\u5168\u90e8\u6587\u4ef6|*.*",
    InitialDirectory=Path.GetDirectoryName(camera.Path),CheckFileExists=true
   };
   if(picker.ShowDialog(Window)!=true)return;
   try{
    await ReplaceRecordedCamera(camera,picker.FileName,sourceId);
    Status("\u6444\u50cf\u5934\u7d20\u6750\u5df2\u66ff\u6362\uff0c\u4fdd\u5b58\u9879\u76ee\u540e\u4fdd\u7559\u6b64\u66f4\u6539\u3002");
   }catch(Exception error){Error(error);}
  }

  async Task ReplaceRecordedCamera(VideoClip camera,string path,string sourceId=null){
   var project=Doc;
   if(RecordingCamera(sourceId)!=camera||camera==null||replacingCameraSource||mcpExporting)
    throw new InvalidOperationException("No recording camera is available for replacement.");
   var revision=ParityRevision;
   string cache=Path.Combine(ProjectMediaDirectory(project),"cache.dogscwin");
   string kind=sourceId==null?"camera-replacements":"recording-cameras";
   replacingCameraSource=true;
   try{
    var replacement=await Task.Run(()=>{
     path=Path.GetFullPath(path);
     if(!File.Exists(path))throw new FileNotFoundException("Camera replacement not found.",path);
     var media=ProjectVideo.Probe(path);
     if(media.SourceWidth<2||media.SourceHeight<2)throw new ArgumentException("Invalid camera video dimensions.");
     var reference=EditDocument.ProjectMediaReference(cache,path,kind);
     if(reference==path)throw new FileNotFoundException("Camera replacement unavailable.",path);
     media.Path=EditDocument.ResolveProjectMedia(cache,reference,kind);
     return media;
    });
    if(closing||loadingProjects!=0||mcpExporting||Doc!=project||ParityRevision!=revision)
     throw new InvalidOperationException("The project changed while preparing the replacement.");
    Checkpoint();
    camera.Path=replacement.Path;
    camera.SourceWidth=replacement.SourceWidth;
    camera.SourceHeight=replacement.SourceHeight;
    camera.SourceDuration=replacement.SourceDuration;
    camera.StreamIndex=replacement.StreamIndex;
    // An aligned replacement supplies picture only; the recording audio stays on its original tracks.
    camera.HasAudio=false;
    camera.CameraSourceReplacement=true;
    Changed();
    BuildInspector();
   }finally{replacingCameraSource=false;}
  }

  bool exportingSourceFiles;
  async void ExportProjectSourceFiles(){
   if(Doc==null||exportingSourceFiles)return;
   string destination;
   using(var picker=new System.Windows.Forms.FolderBrowserDialog()){
    picker.Description="\u9009\u62e9\u9879\u76ee\u6e90\u6587\u4ef6\u5bfc\u51fa\u6587\u4ef6\u5939";
    picker.SelectedPath=System.Environment.GetFolderPath(System.Environment.SpecialFolder.MyVideos);
    if(picker.ShowDialog(new FormsWindowOwner(Window))!=System.Windows.Forms.DialogResult.OK)return;
    destination=picker.SelectedPath;
   }
   var snapshot=EditDocument.Deserialize(Doc.Serialize());
   exportingSourceFiles=true;
   try{
    string result=await Task.Run(()=>CopyProjectSourceFiles(snapshot,destination));
    Status("\u6e90\u6587\u4ef6\u5df2\u5bfc\u51fa "+result);
    Process.Start("explorer.exe",Media.Q(result));
   }catch(Exception error){Error(error);}finally{exportingSourceFiles=false;}
  }

  internal static string CopyProjectSourceFiles(EditDocument doc,string destination){
   string parent=Path.GetFullPath(destination);
   if(!Directory.Exists(parent))throw new DirectoryNotFoundException(parent);
   var copies=new List<KeyValuePair<string,string>>();
   var metadata=new List<KeyValuePair<string,object>>();
   Action<string,string> add=(path,name)=>{
    if(string.IsNullOrEmpty(path)||!File.Exists(path))throw new FileNotFoundException("Missing recording source",path);
    copies.Add(new KeyValuePair<string,string>(path,name+Path.GetExtension(path).ToLowerInvariant()));
   };
   add(doc.Source,"\u5c4f\u5e55");
   int index=0;
   foreach(string path in doc.VideoClips.Where(v=>v.IsCamera&&v.FollowsRecording).Select(v=>v.Path).Distinct(StringComparer.OrdinalIgnoreCase))
    add(path,"\u6444\u50cf\u5934"+(++index==1?"":"-"+index));
   index=0;
   foreach(string path in doc.AudioClips.Where(a=>a.FollowsRecording).Select(a=>a.Path).Distinct(StringComparer.OrdinalIgnoreCase))
    add(path,"\u7cfb\u7edf\u58f0\u97f3"+(++index==1?"":"-"+index));
   index=0;
   var fromLibrary=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   foreach(var asset in doc.Recordings){
    string label="\u8ffd\u52a0\u5f55\u5236-"+(++index);
    add(asset.Source.SourcePath,label);
    if(asset.Camera!=null)add(asset.Camera.Path,label+"-\u6444\u50cf\u5934");
    if(asset.Microphone!=null)add(asset.Microphone.Path,label+"-\u9ea6\u514b\u98ce");
    int audioIndex=0;
    foreach(var track in asset.SystemAudio)
     add(track.Path,label+"-\u7cfb\u7edf\u58f0\u97f3"+(++audioIndex==1?"":"-"+audioIndex));
    if(asset.Pointer.Count>0)metadata.Add(new KeyValuePair<string,object>(label+"-\u9f20\u6807.json",asset.Pointer));
    if(asset.Markers.Count>0)metadata.Add(new KeyValuePair<string,object>(label+"-\u6807\u8bb0.json",asset.Markers));
    fromLibrary.Add(asset.Source.SourcePath);
   }
   foreach(string path in doc.Cuts.Where(c=>!c.Black&&!string.IsNullOrEmpty(c.SourcePath))
    .Select(c=>c.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase))
    if(!fromLibrary.Contains(path)&&!string.Equals(Path.GetFullPath(path),Path.GetFullPath(doc.Source),StringComparison.OrdinalIgnoreCase))
     add(path,"\u8ffd\u52a0\u5f55\u5236-"+(++index));
   var invalid=Path.GetInvalidFileNameChars();
   string title=new string((doc.Name??"DogSC").Where(c=>Array.IndexOf(invalid,c)<0).Take(56).ToArray()).Trim(' ','.');
   if(title.Length==0)title="DogSC";
   string nameBase=title+"-\u6e90\u6587\u4ef6",stage=Path.Combine(parent,".dogsc-source-"+Guid.NewGuid().ToString("N"));
   var staged=new List<string>();
   Directory.CreateDirectory(stage);
   try{
    foreach(var copy in copies){
     string path=Path.Combine(stage,copy.Value);staged.Add(path);File.Copy(copy.Key,path);
    }
    if(doc.Pointer!=null&&doc.Pointer.Count>0)metadata.Add(new KeyValuePair<string,object>("\u9f20\u6807.json",doc.Pointer));
    foreach(var item in metadata){
     string path=Path.Combine(stage,item.Key);staged.Add(path);
     File.WriteAllText(path,EditDocument.Serializer().Serialize(item.Value),new System.Text.UTF8Encoding(false));
    }
    for(int suffix=1;;suffix++){
     string target=Path.Combine(parent,nameBase+(suffix==1?"":"-"+suffix));
     if(File.Exists(target)||Directory.Exists(target))continue;
     try{Directory.Move(stage,target);return target;}
     catch(IOException){if(!File.Exists(target)&&!Directory.Exists(target))throw;}
    }
   }catch{
    foreach(var path in staged)if(File.Exists(path))File.Delete(path);
    Directory.Delete(stage);
    throw;
   }
  }

  void ProjectMenu(){Menu(Find<Button>("ProjectMenu"),new[]{"打开视频或项目…","保存项目","另存为…","新建录制","打开项目目录","备忘录","检查更新…",mcpPipe==null?"启用 MCP 编辑":"关闭 MCP 编辑","将视频添加到主轨末尾…","\u5bfc\u51fa\u9879\u76ee\u6e90\u6587\u4ef6...","\u66ff\u6362\u5f55\u5236\u7684\u6444\u50cf\u5934\u7d20\u6750...",RecordingLibraryTab,ProjectMediaLibraryTab,EditorLanguage.T("\u754c\u9762\u8bed\u8a00"),AgentUi("AI Assistant","AI 助手"),AgentUi("Keyboard Shortcuts","快捷键速查"),AgentUi("Export Selected Clip","导出选中片段")},i=>{if(i==0)Open();if(i==1)Save();if(i==2){string old=FilePath;FilePath=null;if(!Save())FilePath=old;}if(i==3)Record();if(i==4&&Doc!=null)Process.Start("explorer.exe",Media.Q(Path.GetDirectoryName(FilePath??Doc.Source)));if(i==5)Memo.Toggle(Window);if(i==6)CheckUpdates();if(i==7)ToggleMcp();if(i==8)AppendRecording();if(i==9)ExportProjectSourceFiles();if(i==10)ChooseRecordedCameraReplacement();if(i==11)OpenRecordingLibrary();if(i==12)OpenProjectMediaLibrary();if(i==13)ShowEditorLanguage();if(i==14)OpenEditorAgentChat();if(i==15)ShowShortcutReference();if(i==16)ExportSelectedCut();});}
  void Menu(Button target,string[] items,Action<int> action){var menu=UI.PopupMenu(Window,target);for(int i=0;i<items.Length;i++){int n=i;var item=new MenuItem {Header=EditorLanguage.T(items[i])};if(target.Name=="ProjectMenu"){item.InputGestureText=i==0?"Ctrl+O":i==1?"Ctrl+S":"";item.IsEnabled=i==10?RecordedCamera!=null&&!replacingCameraSource&&!mcpExporting:Doc!=null||i==0||i==3||i==5||i==6||i==7||i==13||i==14||i==15;}if(target.Name=="Ratio"){item.IsCheckable=true;item.IsChecked=Doc!=null&&Doc.Style.Ratio==items[i];}item.Click+=(s,e)=>{try{action(n);}catch(Exception ex){Error(ex);}};menu.Items.Add(item);}target.ContextMenu=menu;menu.IsOpen=true;}
  void Rename(){if(Doc==null)return;string name=AppDialogs.Rename(Window,Doc.Name);if(name!=null&&name!=Doc.Name){Checkpoint();Doc.Name=name;Changed();}}
  void Record(){Pause();if(recorder!=null){recorder.Activate();return;}recorder=new RecorderWindow(this);recorder.Closed+=(s,e)=>recorder=null;recorder.Show();}
  public async Task Recorded(string path,List<PointerSample> points,string cameraPath=null,string systemAudioPath=null,List<double> markers=null,CameraBeautyProfile cameraBeauty=null,string captureMode=null){string project=Path.Combine(Path.GetDirectoryName(path),"project.dogscwin");await Task.Run(()=>{var doc=StudioMedia.Import(path);doc.CaptureMode=captureMode;doc.Pointer=points;doc.IndependentCursor=points.Count!=0;doc.GenerateZooms();
   if(markers!=null)doc.RecordingMarkers=markers.Where(t=>t>=0&&t<doc.Duration).ToList();
   if(cameraPath!=null) {
    var camera=ProjectVideo.Probe(cameraPath);
    camera.Name="摄像头";camera.IsCamera=true;camera.FollowsRecording=true;camera.Duration=doc.Length;
    camera.X=.83;camera.Y=.81;camera.Width=.25;camera.Volume=0;
    if(cameraBeauty!=null)cameraBeauty.Apply(camera);
    doc.VideoClips.Add(camera);
   }
   if(systemAudioPath!=null) {
    double duration=ProjectAudio.ProbeAudio(systemAudioPath);
    doc.AudioClips.Add(new AudioClip {Name="系统声音",Path=systemAudioPath,Kind="effect",SourceDuration=duration,Duration=doc.Length,Volume=1,FollowsRecording=true});
   }
   if(cameraBeauty!=null){
    doc=ScenePresetStore.ApplyDefault(ScenePresetStore.Preference,doc);doc.GenerateZooms();
   }
   doc.Save(project);});await Load(project);if(Doc==null||Doc.Source!=path)Status("新录制已保存 · "+project);}
  void Update(){ClearStaleMotionInspection();bool has=Doc!=null;Find<TextBlock>("ProjectTitle").Text=(has?Doc.Name:"未命名项目")+(dirty?" ·":"");Window.Title="DogSC · "+(has?Doc.Name:"Windows");Find<StackPanel>("EmptyState").Visibility=has?Visibility.Collapsed:Visibility.Visible;
   foreach(string key in new[]{"Export","Presets","Ratio","FitCanvas","AddZoom","Play","Previous","Next","Split","Delete","MoveLeft","MoveRight","Rename"})Find<Button>(key).IsEnabled=has;
   Find<Button>("Split").IsEnabled=has;
   Find<Button>("Waveforms").IsEnabled=has&&HasRecordingWaveforms(Doc);Find<Button>("Undo").IsEnabled=undo.Count>0;Find<Button>("Redo").IsEnabled=redo.Count>0;
   Find<TextBlock>("Timecode").Text=UI.Time(position)+"  /  "+UI.Time(has?Doc.Length:0);if(has)Find<Button>("Ratio").Content=UI.MenuLabel("layout",Doc.Style.Ratio);AdaptiveChrome();
  }
  void Theme(){dark=!dark;PolishedTheme();}
  void BuildRail(){PolishedRail();}
  void Section(string text){PolishedSection(text);}
  void Note(string text){PolishedNote(text);}
  void AddProjectOpeningInspector(){
   var current=Doc.OpeningSequence;
   Section(AgentUi("Layered opening","分层开场"));
   Toggle(AgentUi("Animate opening layers","启用分层开场"),current!=null&&current.Enabled,enabled=>{
    var config=Doc.OpeningSequence??new ProjectOpening();
    config.Enabled=enabled;Doc.OpeningSequence=config;config.Validate();BuildInspector();
   });
   if(current==null||!current.Enabled)return;
   Action<Action> change=write=>{Checkpoint();write();current.Validate();Changed();BuildInspector();};
   var names=EditorLanguage.English?new[]{"Converge","Side slide","Light 3D"}:new[]{"聚拢","侧滑","轻 3D"};
   var keys=new[]{"converge","sideSlide","light3D"};
   Buttons(names,names[Array.IndexOf(keys,current.Preset)],selected=>change(()=>current.Preset=keys[Array.IndexOf(names,selected)]));
   var curveNames=EditorLanguage.English?new[]{"Smooth","Swift","Gentle"}:new[]{"平滑","利落","柔和"};
   var curves=new[]{"smooth","swift","gentle"};
   Buttons(curveNames,curveNames[Array.IndexOf(curves,current.Curve)],selected=>change(()=>current.Curve=curves[Array.IndexOf(curveNames,selected)]));
   Slider(AgentUi("Opening length","开场时长"),.4,8,current.Duration," s",value=>{current.Duration=value;current.Validate();});
   Slider(AgentUi("Layer delay","层间延迟"),0,1.2,current.Stagger," s",value=>{current.Stagger=value;current.Validate();});
   string[] labels=EditorLanguage.English?new[]{"Screen","Camera","Stickers"}:new[]{"屏幕","摄像头","贴图"};
   for(int i=0;i<current.Order.Length;i++){
    int position=i;string id=current.Order[i],label=labels[Array.IndexOf(ProjectOpening.Elements,id)];
    Toggle((i+1)+". "+label,current.Included.Contains(id),enabled=>{
     current.Included=enabled?current.Included.Concat(new[]{id}).ToArray():current.Included.Where(x=>x!=id).ToArray();
     current.Validate();BuildInspector();
    });
    if(position>0)inspector.Children.Add(UI.Button(AgentUi("Move up: ","前移：")+label,()=>change(()=>{
     var items=(string[])current.Order.Clone();items[position]=items[position-1];items[position-1]=id;current.Order=items;
    })));
   }
  }

  void Buttons(string[] labels,string selected,Action<string> change){PolishedButtons(labels,selected,change);}
  void Slider(string label,double min,double max,double value,string suffix,Action<double> set){PolishedSlider(label,min,max,value,suffix,set);}
  void Toggle(string label,bool value,Action<bool> set){var check=new CheckBox {FontSize=13,Content=EditorLanguage.T(label),IsChecked=value,Foreground=UI.Brush(dark?"#DCE0E0":"#545D62")};check.Click+=(s,e)=>{Checkpoint();set(check.IsChecked==true);Changed();};inspector.Children.Add(check);}
  void Number(string label,double value,Action<double> change){PolishedNumber(label,value,change);}
  void PositionPad(double x,double y,Action<double,double> set){PolishedPosition(x,y,set);}
  internal static readonly string[][] ZoomEasings={
   new[]{"线性","linear"},new[]{"二次方缓动","quadratic"},new[]{"三次方缓动","cubic"},
   new[]{"五次平滑","quintic"},new[]{"弹簧","spring"},new[]{"平滑","smooth"},new[]{"自定义曲线","custom"}
  };
  void ZoomEasingControls(Zoom zoom){
   Choices("缓动",zoom.Easing,ZoomEasings,value=>zoom.Easing=value);
   if(zoom.Easing=="custom")CurveControls(zoom.Curve,value=>zoom.Curve=value);
  }
  void CurveControls(ZoomCurve curve,Action<ZoomCurve> setCurve){
   curve=curve??new ZoomCurve();
   Slider("控制点 X1",0,1,curve.X1,"",v=>{curve.X1=v;setCurve(curve);});
   Slider("控制点 Y1",0,1,curve.Y1,"",v=>{curve.Y1=v;setCurve(curve);});
   Slider("控制点 X2",0,1,curve.X2,"",v=>{curve.X2=v;setCurve(curve);});
   Slider("控制点 Y2",0,1,curve.Y2,"",v=>{curve.Y2=v;setCurve(curve);});
  }
  void BuildInspector(){ResetMotionInspection();if(HasProjectMediaDropRows!=(Doc!=null&&tab==ProjectMediaLibraryTab))DrawTimeline();PrepareInspector();inspector.Children.Clear();UpdateInspectorHeading();
   if(ActiveRecordingCrop!=null){BuildRecordingCropDraft();return;}recordingCropDraft=null;
   if(Doc==null){Note("打开视频或完成录制后，在这里调整画面和运镜。");return;}if(tab==RecordingLibraryTab){BuildRecordingLibrary();return;}if(tab==ProjectMediaLibraryTab){BuildProjectMediaLibrary();return;}if(BuildSelectedProjectSound())return;var a=Doc.Style;if(tab=="贴图"||tab=="柔化"){BuildOverlayInspector();return;}if(tab=="光标"){BuildCursorInspector();return;}if(tab=="字幕"){BuildSubtitleInspector();return;}
   if(selectedCut>=0&&selectedCut<Doc.Cuts.Count){var c=Doc.Cuts[selectedCut];Section("片段范围");BuildRecordingCropInspector(c);BuildSelectedAudioMixer();
    if(c.OverlayVideoOrigin!=null)inspector.Children.Add(UI.Button(AgentUi("Move to overlay track","移回叠加轨"),()=>ChangeVideoTrack(c.Id,false)));
    if(c.StillImagePath!=null)inspector.Children.Add(UI.Button(AgentUi("Move image to overlay track","把图片移到叠加轨"),()=>ChangeStickerTrack(c.Id,false)));
    var mainMotion=Doc.MotionClips.FirstOrDefault(item=>item.MainId==c.Id);
    if(mainMotion!=null){AddMotionParameterInspector(mainMotion);AddMotionElementInspector(mainMotion);}
    if(mainMotion!=null)inspector.Children.Add(UI.Button(AgentUi("Move motion to overlay track","把动效移到叠加轨"),()=>ChangeMotionTrack(mainMotion.Id,false)));Number("素材起点 / 秒",c.Start,v=>{SetCutBounds(c,EditDocument.Clamp(v,0,c.End-.05),c.End);});Number("素材终点 / 秒",c.End,v=>{SetCutBounds(c,c.Start,EditDocument.Clamp(v,c.Start+.05,Doc.CutSourceLimit(c)));});Section("播放速度");Buttons(new[]{"0.5×","1×","1.5×","2×"},c.Speed+"×",v=>{Checkpoint();ApplyPrimarySourceEdit(Doc,c,c.Start,c.End,double.Parse(v.TrimEnd('×'),CultureInfo.InvariantCulture));Changed();BuildInspector();});Number(AgentUi("Custom speed (0.5–100×)","自定义速度（0.5–100 倍）"),c.Speed,v=>{
    ApplyPrimarySourceEdit(Doc,c,c.Start,c.End,EditDocument.Clamp(v,.5,Cut.MaxSpeed));
   });Note("拖动时间线片段两端可裁短；分割后可删除或左右重排。");inspector.Children.Add(UI.Button(EditorLanguage.T("返回画面设置"),()=>{selectedCut=-1;tab="画面";BuildInspector();}));return;}
   if(tab==VideoLayerEditorTab){BuildVideoLayerInspector();return;}
   if(tab==MotionLayerTab){BuildMotionLayerInspector();return;}
   if(tab=="摄像头"){BuildCameraInspector();return;}
   if(tab=="画面"){
    Buttons(new[]{"背景","布局","样机"},frameTab,v=>{frameTab=v;BuildInspector();});
    if(frameTab=="布局"){
     if(a.Ratio=="自定义"){
      Section("自定义画布比例");
      Number("宽",a.RatioWidth,v=>a.RatioWidth=Math.Max(.01,v));
      Number("高",a.RatioHeight,v=>a.RatioHeight=Math.Max(.01,v));
     }
     Section("录屏画面裁切");
     BuildRecordingCropInspector(NearestCropRecording());
     Section(EditorLanguage.T("画面留白"));Slider("边距",0,180,a.Padding,"",v=>a.Padding=v);Section(EditorLanguage.T("位置与大小"));PositionPad(a.X,a.Y,SetStylePosition);Slider("素材缩放",.5,1.5,a.Scale,"×",ChangeCanvasContentScale);InspectorResetLayout(()=>{Checkpoint();SetStylePosition(.5,.5);ChangeCanvasContentScale(1);Changed();BuildInspector();});Section(EditorLanguage.T("圆角、描边与阴影"));Slider("内容圆角",0,60,a.Radius,"",v=>a.Radius=v);Slider("外描边",0,8,a.Border,"",v=>a.Border=v);ColorButton("描边颜色",string.IsNullOrEmpty(a.BorderColor)?"#5A5A5F":a.BorderColor,v=>a.BorderColor=v);Percent("\u63cf\u8fb9\u4e0d\u900f\u660e\u5ea6",0,1,a.BorderOpacity,v=>a.BorderOpacity=v);Slider("阴影强度",0,60,a.Shadow,"",v=>a.Shadow=v);}
    else if(frameTab=="样机"){Section("屏幕外框");Choices("外框类型",a.FrameFamily,new[]{new[]{"无","none"},new[]{"浅色窗口","window"},new[]{"深色窗口","dark"},
     new[]{"浅色浏览器","browserLight"},new[]{"深色浏览器","browserDark"},
     new[]{"iPhone","devicePhone"},new[]{"iPad","deviceTablet"}},v=>a.Frame=v);
     if(a.Frame!="none")Slider("框体缩放",.6,1.6,a.ScreenFrameScale,"x",v=>a.ScreenFrameScale=v);
     if(a.Frame!="none"&&!a.DeviceFrame)Slider("工具栏缩放",.65,1.6,a.ScreenFrameToolbarScale,"x",v=>a.ScreenFrameToolbarScale=v);
     if(a.Frame!="none"){
      Slider("框体圆角",0,160,a.ScreenFrameOuterCornerRadius??(a.DeviceFrame?(a.PhoneFrame?64:48):22),"",v=>a.ScreenFrameOuterCornerRadius=v);
      Slider("内容圆角",0,160,a.ScreenFrameContentCornerRadius??(a.DeviceFrame?(a.PhoneFrame?40:24):0),"",v=>a.ScreenFrameContentCornerRadius=v);
      inspector.Children.Add(UI.Button("恢复默认圆角",()=>{Checkpoint();a.ScreenFrameOuterCornerRadius=a.ScreenFrameContentCornerRadius=null;Changed();BuildInspector();}));
     }
     if(a.Frame!="none"&&!a.DeviceFrame)FrameTextControl("窗口标题",a.FrameTitle,120,v=>a.FrameTitle=v);
     if(a.BrowserFrame)FrameTextControl("地址栏文字",a.BrowserAddress,240,v=>a.BrowserAddress=v);}
    else BuildBackgroundInspector();
   }else if(tab=="运镜"){
    Buttons(new[]{"缩放","屏幕 3D"},motionTab,v=>{motionTab=v;selectedScreen=selectedZoom=-1;DrawTimeline();BuildInspector();});if(motionTab=="屏幕 3D"){BuildScreenMotionInspector();return;}
    Toggle("缩放整张屏幕卡片",a.ZoomScreenCard,v=>a.ZoomScreenCard=v);
    Toggle("启用自动缩放",a.AutoZoom,v=>a.AutoZoom=v);Toggle("自动跟随鼠标",a.Follow,v=>a.Follow=v);Slider("默认缩放倍率",1,4,a.ZoomScale,"×",v=>{a.ZoomScale=v;foreach(var z in Doc.Zooms.Where(z=>z.Automatic&&!Doc.PreserveAuthoredAutomaticZooms))z.Scale=v;});Slider("默认过渡时长",0,5,a.ZoomTransition," 秒",v=>a.ZoomTransition=v);Choices("默认过渡曲线",a.ZoomEasing,ZoomEasings,v=>a.ZoomEasing=v);var regenerateZoom=UI.Button("重新生成自动运镜",()=>{Checkpoint();Doc.GenerateZooms(replaceAuthored:true);Changed();BuildInspector();});regenerateZoom.Tag="regenerate-automatic-zoom";inspector.Children.Add(regenerateZoom);
    if(selectedZoom>=0&&selectedZoom<Doc.Zooms.Count){var z=Doc.Zooms[selectedZoom];Section(z.Automatic?"自动缩放片段":"手动缩放片段");Number("开始 / 秒",z.Start,v=>SetDirectZoomBounds(Doc,z,EditDocument.Clamp(v,0,z.End-.05),z.End));Number("结束 / 秒",z.End,v=>SetDirectZoomBounds(Doc,z,z.Start,EditDocument.Clamp(v,z.Start+.05,Doc.Length)));Slider("目标大小",1,4,z.Scale,"×",v=>z.Scale=v);Slider("进入时长",0,5,z.EnterDuration??z.Transition," 秒",v=>{z.EnterDuration=v;z.PreferredEnterDuration=v;});Slider("退出时长",0,5,z.ExitDuration??z.Transition," 秒",v=>{z.ExitDuration=v;z.PreferredExitDuration=v;});ZoomEasingControls(z);if(!z.Automatic){Section("缩放焦点");PositionPad(z.X,z.Y,(x,y)=>{z.X=x;z.Y=y;});}if(z.Target=="recording")BuildImportedFocusControls(z.FocusEffect,false,value=>z.FocusEffect=value);}
    else{Note(Doc.Pointer.Count==0?"当前素材没有鼠标轨迹，可添加手动缩放，并调整焦点。":"点击时间线上的缩放片段，可以修改范围、倍率和过渡时长。");inspector.Children.Add(UI.Button("＋ 添加手动缩放",AddZoom));}
   }else if(tab=="开场"){AddProjectOpeningInspector();if(Doc.OpeningSequence==null||!Doc.OpeningSequence.Enabled){Section("开场动效");Buttons(new[]{"无","轻柔进入"},a.Opening>0?"轻柔进入":"无",v=>{Checkpoint();a.Opening=v=="无"?0:.8;Changed();BuildInspector();});if(a.Opening>0)Slider("动效时长",.2,2,a.Opening," 秒",v=>a.Opening=v);Note("淡入与轻微缩放会同时用于播放预览和导出。");}}
   else if(tab=="声音"){
    Section("素材音轨");
    if(ProjectAudio.HasMicrophoneTracks(Doc)){
     Toggle("静音录屏原声",a.IsMicrophoneMuted,v=>{if(playing)Pause();a.IsMicrophoneMuted=v;audio.Volume=a.RecordingGain;});
     Slider("素材音量",0,1,a.Volume,"",v=>{if(playing&&ProjectAudio.HasMix(Doc))Pause();a.Volume=v;audio.Volume=a.RecordingGain;});
    }
    if(ProjectAudio.HasSystemTracks(Doc)){
     Toggle("静音系统声音",a.IsSystemMuted,v=>{if(playing)Pause();a.IsSystemMuted=v;});
     Slider("系统声音总音量",0,1,a.SystemVolume,"",v=>{if(playing)Pause();a.SystemVolume=v;});
    }
    else Note("当前录屏素材没有内嵌音轨。");
    foreach(var track in Doc.AudioClips.Where(c=>c.FollowsRecording)){
     Section(track.Name);
     Slider("系统声音音量",0,1,track.Volume,"",v=>{if(playing)Pause();track.Volume=v;});
    }
   }
  }
  void BuildSelectedAudioMixer(){
   if(selectedCut<0||selectedCut>=Doc.Cuts.Count)return;
   var cut=Doc.Cuts[selectedCut];if(cut.Black)return;
   var asset=Doc.RecordingSource(cut);
   bool hasMic=cut.OverlayVideoOrigin==null&&Doc.RecordingHasAudio(cut)||asset!=null&&asset.Microphone!=null;
   bool hasSystem=cut.OverlayVideoOrigin!=null&&(Doc.RecordingHasAudio(cut)||cut.InsertedVideoSound!=null)||cut.SourcePath==null&&Doc.AudioClips.Any(track=>track.FollowsRecording)||
    asset!=null&&asset.SystemAudio.Count!=0;
   if(cut.DetachedPrimaryAudio!=null||ProjectAudio.CanDetachPrimary(Doc,cut)){
    bool detached=cut.DetachedPrimaryAudio!=null;
    inspector.Children.Add(UI.Button(detached?AgentUi("Reattach audio","重新关联声音"):AgentUi("Detach audio","分离声音"),()=>TogglePrimaryAudio(cut.Id,detached)));
    if(detached)return;
   }
   if(!hasMic&&!hasSystem)return;
   var levels=cut.AudioOverride??new SegmentAudioMix();
   var project=Doc.Style;
   Action<string,object> edit=(key,value)=>{
    if(playing)Pause();
    cut.AudioOverride=PatchSegmentAudio(cut.AudioOverride,new Dictionary<string,object>{{key,value}});
   };
   Section(EditorLanguage.T("当前片段混音"));
   if(hasMic){
    Toggle("当前片段麦克风静音",levels.IsMicrophoneMuted??project.IsMicrophoneMuted,v=>edit("isMicrophoneMuted",v));
    Slider("当前片段麦克风音量",0,1,levels.MicrophoneVolume??project.Volume,"",v=>edit("microphoneVolume",v));
   }
   if(hasSystem){
    Toggle("当前片段系统声静音",levels.IsSystemMuted??project.IsSystemMuted,v=>edit("isSystemMuted",v));
    Slider("当前片段系统声音量",0,1,levels.SystemVolume??project.SystemVolume,"",v=>edit("systemVolume",v));
   }
   inspector.Children.Add(UI.Button(EditorLanguage.T("使用项目音量"),()=>{
    if(cut.AudioOverride==null)return;Checkpoint();cut.AudioOverride=null;Changed();BuildInspector();
   }));
  }

  void FrameTextControl(string label,string value,int limit,Action<string> change){
   Section(label);
   var input=UI.Pill(Window,value??"",140);input.MaxLength=limit;
   input.LostKeyboardFocus+=(s,e)=>{if(input.Text==value)return;Checkpoint();value=input.Text;change(value);Changed();};
   inspector.Children.Add(input);
  }
  sealed class RecordingCropDraft {
   internal EditDocument Document;
   internal string CutId;
   internal long Revision;
   internal bool Segment;
   internal D.Size SourceSize;
   internal int Aspect;
   internal bool SourceView;
   internal CanvasCrop Crop;
  }
  static readonly HashSet<string> CropBlockedButtons=new HashSet<string>{"Undo","Redo","Play","Split","Delete","MoveLeft","MoveRight","AddZoom","Presets","Ratio","FitCanvas","CanvasOptions"};
  RecordingCropDraft recordingCropDraft;
  Canvas cropGuideLayer;
  RecordingCropDraft ActiveRecordingCrop{
   get{return recordingCropDraft!=null&&recordingCropDraft.Document==Doc&&recordingCropDraft.Revision==mcpRevision?recordingCropDraft:null;}
  }
  static bool CanCropRecording(Cut cut){return cut!=null&&!cut.Black&&!cut.MacInsertedMedia&&cut.OverlayVideoOrigin==null;}
  void BuildRecordingCropInspector(Cut cut){
   if(CanCropRecording(cut))inspector.Children.Add(UI.Button("裁切录屏…",()=>BeginRecordingCrop(cut)));
  }
  void AddLibraryCropButton(string id){
   var button=InspectorAction("cut","裁切此录屏…",()=>{
    var target=NearestCropRecording(c=>id==null?c.RecordingAssetId==null&&c.SourcePath==null:
     String.Equals(c.RecordingAssetId,id,StringComparison.Ordinal));
    if(target!=null)BeginRecordingCrop(target);
   });
   button.Tag="crop-recording:"+(id??"main");inspector.Children.Add(button);
  }
  Cut NearestCropRecording(Func<Cut,bool> matches=null){
   if(Doc==null)return null;
   double offset=0,distance=Double.PositiveInfinity;Cut closest=null;
   foreach(var cut in Doc.Cuts){
    double end=offset+cut.Length;
    double gap=Math.Max(0,Math.Max(offset-position,position-end));
    if(CanCropRecording(cut)&&(matches==null||matches(cut))&&(gap<distance||gap==0&&position>=offset&&position<end)){closest=cut;distance=gap;}
    offset=end;
   }
   return closest;
  }
  double KeepCropPlayhead(double time){
   var draft=ActiveRecordingCrop;
   if(draft==null)return time;
   double offset=0;
   foreach(var cut in Doc.Cuts){
    if(cut.Id==draft.CutId)return EditDocument.Clamp(time,offset,offset+Math.Max(0,cut.Length-.001));
    offset+=cut.Length;
   }
   return time;
  }
  void BeginRecordingCrop(Cut cut){
   if(Doc==null||ActiveRecordingCrop!=null||!Doc.Cuts.Contains(cut)||!CanCropRecording(cut)||mcpExporting)return;
   var start=Doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   ClearTimelineHover(false);
   if(Doc.CutAt(position)!=cut)Seek(start+Math.Min(.05,cut.Length/2));else Pause();
   var size=cut.SourceWidth>0&&cut.SourceHeight>0?new D.Size(cut.SourceWidth,cut.SourceHeight):new D.Size(Doc.Width,Doc.Height);
   var crop=(cut.Crop??Doc.RecordingCrop(cut)).Copy();
   recordingCropDraft=new RecordingCropDraft{Document=Doc,CutId=cut.Id,Revision=mcpRevision,Segment=cut.Crop!=null,
    Crop=crop,SourceSize=size,Aspect=MatchingCropAspect(crop,size)};
   BuildInspector();RefreshPreview();
  }
  static void ApplyRecordingCropDraft(EditDocument doc,Cut cut,RecordingCropDraft draft){
   if(draft.Segment){
    EnsureCropDimensions(doc,cut);cut.Crop=draft.Crop.Copy();
   }else{
    cut.Crop=null;SetRecordingCrop(doc,cut,draft.Crop.Copy());
   }
  }
  void FinishRecordingCrop(bool confirm){
   var draft=ActiveRecordingCrop;
   recordingCropDraft=null;
   if(cropGuideLayer!=null)cropGuideLayer.Children.Clear();
   if(confirm&&draft!=null){
    var cut=Doc.Cuts.FirstOrDefault(c=>c.Id==draft.CutId);
    if(CanCropRecording(cut)){
     var c=cut.Crop??Doc.RecordingCrop(cut);var d=draft.Crop;
     if((cut.Crop!=null)!=draft.Segment||Math.Abs(c.X-d.X)+Math.Abs(c.Y-d.Y)+Math.Abs(c.Width-d.Width)+Math.Abs(c.Height-d.Height)>.000001){
      Checkpoint();ApplyRecordingCropDraft(Doc,cut,draft);Changed();
     }
    }
   }
   BuildInspector();RefreshPreview();
  }
  static readonly string[] CropAspects={"自由","原始","16:9","9:16","1:1","4:3"};
  static double CropRatio(int aspect,D.Size size){
   double pixelRatio=aspect==1?(double)size.Width/size.Height:aspect==2?16d/9:aspect==3?9d/16:aspect==4?1d:4d/3;
   return pixelRatio*size.Height/size.Width;
  }
  static int MatchingCropAspect(CanvasCrop crop,D.Size size){
   if(crop.Width>=1&&crop.Height>=1)return 0;
   foreach(var aspect in new[]{2,3,4,5,1})
    if(Math.Abs(crop.Width/(crop.Height*CropRatio(aspect,size))-1)<.004)return aspect;
   return 0;
  }
  static CanvasCrop FitCropRatio(CanvasCrop crop,double ratio){
   double w=Math.Min(1,ratio),h=Math.Min(1,1/ratio);
   return new CanvasCrop{X=EditDocument.Clamp(crop.X+(crop.Width-w)/2,0,1-w),
    Y=EditDocument.Clamp(crop.Y+(crop.Height-h)/2,0,1-h),Width=w,Height=h};
  }
  static int CropPixels(double units,int pixels){return (int)Math.Round(units*pixels,MidpointRounding.AwayFromZero);}
  void BuildRecordingCropDraft(){
   var draft=ActiveRecordingCrop;
   var cut=Doc.Cuts.First(item=>item.Id==draft.CutId);
   Section("裁切录屏");
   var monitor=UI.Button(draft.SourceView?"查看成片预览":"在预览中拖动裁切框",()=>{
    draft.SourceView=!draft.SourceView;BuildInspector();RefreshPreview();
   });
   monitor.Tag="crop-monitor";inspector.Children.Add(monitor);
   if(draft.Segment||cut.Crop!=null||Doc.Cuts.Any(item=>item!=cut&&Doc.SharesRecording(item,cut))){
    Buttons(new[]{"同一素材","仅此片段"},draft.Segment?"仅此片段":"同一素材",scope=>{
     draft.Segment=scope=="仅此片段";BuildInspector();RefreshPreview();
    });
   }
   var c=draft.Crop;int w=draft.SourceSize.Width,h=draft.SourceSize.Height;
   var aspectBox=new ComboBox{ItemsSource=CropAspects.Select(label=>EditorLanguage.T(label)).ToArray(),SelectedIndex=draft.Aspect,Tag="crop-aspect"};
   inspector.Children.Add(aspectBox);
   var dimensions=UI.Text("",13);dimensions.Tag="crop-size";inspector.Children.Add(dimensions);
   Action refresh=()=>{
    dimensions.Text=Math.Max(1,CropPixels(c.Width,w))+" × "+Math.Max(1,CropPixels(c.Height,h))+" px";
    RefreshPreview();
   };
   aspectBox.SelectionChanged+=(s,e)=>{
    if(ActiveRecordingCrop!=draft||draft.Aspect==aspectBox.SelectedIndex)return;
    draft.Aspect=aspectBox.SelectedIndex;
    if(draft.Aspect>0)draft.Crop=FitCropRatio(c,CropRatio(draft.Aspect,draft.SourceSize));
    BuildInspector();RefreshPreview();
   };
   Action marginsChanged=()=>{draft.Aspect=0;aspectBox.SelectedIndex=0;refresh();};
   double minW=Math.Min(.5,Math.Max(.001,24d/w)),minH=Math.Min(.5,Math.Max(.001,24d/h));
   CropPixelField("左侧裁切 (px)",()=>CropPixels(c.X,w),v=>{double r=c.X+c.Width;c.X=EditDocument.Clamp(v/w,0,Math.Max(0,r-minW));c.Width=r-c.X;},marginsChanged);
   CropPixelField("右侧裁切 (px)",()=>CropPixels(1-c.X-c.Width,w),v=>c.Width=EditDocument.Clamp(1-c.X-v/w,Math.Min(minW,1-c.X),1-c.X),marginsChanged);
   CropPixelField("顶部裁切 (px)",()=>CropPixels(c.Y,h),v=>{double b=c.Y+c.Height;c.Y=EditDocument.Clamp(v/h,0,Math.Max(0,b-minH));c.Height=b-c.Y;},marginsChanged);
   CropPixelField("底部裁切 (px)",()=>CropPixels(1-c.Y-c.Height,h),v=>c.Height=EditDocument.Clamp(1-c.Y-v/h,Math.Min(minH,1-c.Y),1-c.Y),marginsChanged);
   dimensions.Text=Math.Max(1,CropPixels(c.Width,w))+" × "+Math.Max(1,CropPixels(c.Height,h))+" px";
   inspector.Children.Add(UI.Button("复原裁切",()=>{draft.Aspect=0;draft.Crop=new CanvasCrop();BuildInspector();RefreshPreview();}));
   var apply=UI.Button("应用裁切",()=>FinishRecordingCrop(true));apply.Tag="crop-apply";inspector.Children.Add(apply);
   var cancel=UI.Button("取消裁切",()=>FinishRecordingCrop(false));cancel.ToolTip="Esc";inspector.Children.Add(cancel);
   apply.ToolTip="Enter";
  }
  static CanvasCrop DragCropBox(CanvasCrop origin,D.Size source,int aspect,int horizontal,int vertical,double dx,double dy){
   double left=origin.X,top=origin.Y,right=left+origin.Width,bottom=top+origin.Height;
   if(horizontal==0&&vertical==0)return new CanvasCrop{
    X=EditDocument.Clamp(left+dx,0,Math.Max(0,1-origin.Width)),Y=EditDocument.Clamp(top+dy,0,Math.Max(0,1-origin.Height)),
    Width=origin.Width,Height=origin.Height};
   double minW=Math.Min(.5,Math.Max(.001,24d/source.Width)),minH=Math.Min(.5,Math.Max(.001,24d/source.Height));
   if(aspect==0){
    if(horizontal<0)left=EditDocument.Clamp(left+dx,0,Math.Max(0,right-minW));
    if(horizontal>0)right=EditDocument.Clamp(right+dx,Math.Min(1,left+minW),1);
    if(vertical<0)top=EditDocument.Clamp(top+dy,0,Math.Max(0,bottom-minH));
    if(vertical>0)bottom=EditDocument.Clamp(bottom+dy,Math.Min(1,top+minH),1);
    return new CanvasCrop{X=left,Y=top,Width=right-left,Height=bottom-top};
   }
   double ratio=CropRatio(aspect,source);
   double byWidth=origin.Width+horizontal*dx,byHeight=(origin.Height+vertical*dy)*ratio;
   double proposed=horizontal==0?byHeight:vertical==0?byWidth:
    Math.Abs(byWidth-origin.Width)>=Math.Abs(byHeight-origin.Width)?byWidth:byHeight;
   double maxWidth=Math.Min(horizontal<0?right:horizontal>0?1-left:1,
    (vertical<0?bottom:vertical>0?1-top:1)*ratio);
   double width=EditDocument.Clamp(proposed,Math.Min(maxWidth,Math.Max(minW,minH*ratio)),maxWidth);
   double height=Math.Min(1,width/ratio);
   return new CanvasCrop{
    X=horizontal<0?Math.Max(0,right-width):horizontal>0?left:EditDocument.Clamp(left+(origin.Width-width)/2,0,Math.Max(0,1-width)),
    Y=vertical<0?Math.Max(0,bottom-height):vertical>0?top:EditDocument.Clamp(top+(origin.Height-height)/2,0,Math.Max(0,1-height)),
    Width=width,Height=height};
  }
  void DrawCropMonitor(RecordingCropDraft draft){
   if(cropGuideLayer!=null&&Mouse.Captured is DependencyObject&&cropGuideLayer.IsAncestorOf((DependencyObject)Mouse.Captured))return;
   if(cropGuideLayer!=null)cropGuideLayer.Children.Clear();
   if(draft==null||!draft.SourceView)return;
   var stage=Find<Grid>("Stage");
   if(cropGuideLayer==null){cropGuideLayer=new Canvas{ClipToBounds=true};stage.Children.Add(cropGuideLayer);}
   var bitmap=preview.Source as BitmapSource;
   if(bitmap==null)return;
   double ratio=(double)bitmap.PixelWidth/bitmap.PixelHeight;
   double width=Math.Min(stage.ActualWidth,stage.ActualHeight*ratio),height=width/ratio;
   if(width<2||height<2)return;
   var source=new Rect((stage.ActualWidth-width)/2,(stage.ActualHeight-height)/2,width,height);
   var shade=new System.Windows.Shapes.Path{Fill=UI.Brush("#80000000"),IsHitTestVisible=false};
   var edge=new System.Windows.Shapes.Rectangle{Stroke=Brushes.White,StrokeThickness=1.5,IsHitTestVisible=false};
   cropGuideLayer.Children.Add(shade);cropGuideLayer.Children.Add(edge);
   var handles=new List<System.Windows.Controls.Primitives.Thumb>();
   Action layout=()=>{
    var c=draft.Crop;
    var box=new Rect(source.X+c.X*width,source.Y+c.Y*height,c.Width*width,c.Height*height);
    shade.Data=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(source),new RectangleGeometry(box));
    Canvas.SetLeft(edge,box.X);Canvas.SetTop(edge,box.Y);edge.Width=box.Width;edge.Height=box.Height;
    foreach(var grip in handles){
     var xy=(Point)grip.Tag;
     Canvas.SetLeft(grip,box.X+(xy.X+1)*box.Width/2-grip.Width/2);
     Canvas.SetTop(grip,box.Y+(xy.Y+1)*box.Height/2-grip.Height/2);
    }
    var readout=inspector.Children.OfType<TextBlock>().FirstOrDefault(b=>Equals(b.Tag,"crop-size"));
    if(readout!=null)readout.Text=Math.Max(1,CropPixels(c.Width,draft.SourceSize.Width))+" × "+
     Math.Max(1,CropPixels(c.Height,draft.SourceSize.Height))+" px";
   };
   foreach(int x in new[]{-1,0,1})foreach(int y in new[]{-1,0,1}){
    var grip=new System.Windows.Controls.Primitives.Thumb{Width=12,Height=12,Tag=new Point(x,y),
     Cursor=x==0&&y==0?Cursors.SizeAll:x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW};
    var border=new FrameworkElementFactory(typeof(Border));
    border.SetValue(Border.BackgroundProperty,Brushes.White);
    border.SetValue(Border.BorderBrushProperty,UI.Brush("#111111"));
    border.SetValue(Border.BorderThicknessProperty,new Thickness(1));
    border.SetValue(Border.CornerRadiusProperty,new CornerRadius(x==0&&y==0?6:2));
    grip.Template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)){VisualTree=border};
    CanvasCrop origin=null;double dx=0,dy=0;
    grip.DragStarted+=(s,e)=>{origin=draft.Crop.Copy();dx=dy=0;};
    grip.DragDelta+=(s,e)=>{
     if(ActiveRecordingCrop!=draft||origin==null)return;
     dx+=e.HorizontalChange/width;dy+=e.VerticalChange/height;
     draft.Crop=DragCropBox(origin,draft.SourceSize,draft.Aspect,x,y,dx,dy);layout();
    };
    grip.DragCompleted+=(s,e)=>{
     if(ActiveRecordingCrop!=draft||origin==null)return;
     if(e.Canceled)draft.Crop=origin;
     origin=null;layout();BuildInspector();
    };
    handles.Add(grip);cropGuideLayer.Children.Add(grip);
   }
   layout();
  }
  void CropPixelField(string label,Func<int> value,Action<double> change,Action refresh){
   var row=new DockPanel{Margin=new Thickness(0,7,0,7)};
   var box=UI.Pill(Window,value().ToString(CultureInfo.InvariantCulture),80);
   bool normalizing=false;
   DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);row.Children.Add(UI.Text(label,13));
   box.TextChanged+=(s,e)=>{
    double v;if(!normalizing&&ActiveRecordingCrop!=null&&Double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&EditDocument.Finite(v)){
     change(Math.Max(0,Math.Round(v,MidpointRounding.AwayFromZero)));refresh();
    }
   };
   box.LostKeyboardFocus+=(s,e)=>{normalizing=true;box.Text=value().ToString(CultureInfo.InvariantCulture);normalizing=false;};
   inspector.Children.Add(row);
  }
  void Ratios(){if(Doc==null)return;Menu(Find<Button>("Ratio"),SceneLayout.AspectRatios,i=>{Checkpoint();Doc.Style.Ratio=SceneLayout.AspectRatios[i];Changed();BuildInspector();});}
  void Presets(){PresetGallery();}
  void Split(){
   if(Doc==null)return;
   if(SplitSelectedVideoLayer())return;
   if(SplitSelectedSubtitle()||SplitSelectedProjectSound()||SplitSelectedMotionLayer())return;
   if(selectedOverlay>=0&&selectedOverlay<Doc.Overlays.Count){
    SplitTimelineOverlay(Doc.Overlays[selectedOverlay],MotionPlayheadCutTime());
    return;
   }
   if(selectedZoom>=0&&selectedZoom<Doc.Zooms.Count&&!Doc.Zooms[selectedZoom].Automatic){SplitManualZoom(Doc.Zooms[selectedZoom],MotionPlayheadCutTime());return;}
   if(selectedScreen>=0&&selectedScreen<Doc.ScreenMotions.Count){
    var clip=Doc.ScreenMotions[selectedScreen];
    if(clip.PostRoll)SplitScreenMotionAt(clip.Id,MotionPlayheadCutTime());
    else SplitScreenMotion();
    return;
   }
   if(tab=="摄像头"&&Doc.CameraMoves.Any(clip=>clip.Id==selectedCameraMoveId)){
    SplitCameraMotionAt(selectedCameraMoveId,MotionPlayheadCutTime());
    return;
   }
   if(!SplitCutAt(MotionPlayheadCutTime(),allowOneFrame:true)) Status("请将播放头放在片段中间再分割。");
  }
  bool timelineCutTool;
  void SetTimelineCutTool(bool enabled){
   if(timelineCutTool!=enabled){
    if(cancelPrimaryDrag!=null)cancelPrimaryDrag();
    if(timeline.IsMouseCaptureWithin)Mouse.Capture(null);
    timelineCutTool=enabled;
   }
   Find<System.Windows.Controls.Primitives.ToggleButton>("TimelineCutTool").IsChecked=enabled;
   timeline.Cursor=enabled?Cursors.Cross:null;
   timeline.ForceCursor=enabled;
   if(!enabled)ClearCutToolHover();
  }
  double ResolveCutToolTime(double x){
   double scale=TimelineWidth/Math.Max(.001,Doc.Length);
   double raw=EditDocument.Clamp(x/scale,0,Doc.Length);
   if(snap&&(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))==0){
    var closest=ZoomMoveSnapTargets(Doc,null,position).OrderBy(value=>Math.Abs(value-raw)).First();
    if(Math.Abs(closest-raw)*scale<=7)raw=closest;
   }
   return MotionPlayheadCutTime(raw);
  }
  void CutTimelineWithTool(Point point){
   if(TimelineWidth<=0)return;
   double time=ResolveCutToolTime(point.X);
   if(point.Y<RecordingLaneBottom){
    SplitCutAt(time);
    return;
   }
   var lane=timeline.Children.OfType<Border>().FirstOrDefault(item=>Equals(item.Tag,"MotionCreationLane")&&
    point.Y>=Canvas.GetTop(item)&&point.Y<Canvas.GetTop(item)+item.Height);
   if(lane==null){
    var zoomLane=timeline.Children.OfType<Border>().FirstOrDefault(item=>item.Name=="ZoomCreationLane");
    if(zoomLane!=null&&point.Y>=Canvas.GetTop(zoomLane)&&point.Y<Canvas.GetTop(zoomLane)+zoomLane.Height){
     var zoom=Doc.Zooms.FirstOrDefault(item=>!item.Automatic&&item.Start<time&&time<item.End);
     if(zoom!=null)SplitManualZoom(zoom,time);
    }else CutAddedTimelineClip(point,time);
    return;
   }
   if(lane.Name=="ScreenMotionCreationLane"){
    var clip=Doc.ScreenMotions.FirstOrDefault(item=>item.Start<time&&time<item.End);
    if(clip!=null)SplitScreenMotionAt(clip.Id,time);
   }else{
    var clip=Doc.CameraMoves.FirstOrDefault(item=>item.Start<time&&time<item.End);
    if(clip!=null)SplitCameraMotionAt(clip.Id,time);
   }
  }

  void CutAddedTimelineClip(Point point,double time){
   foreach(var bar in timeline.Children.OfType<Border>().Reverse()){
    var id=bar.Tag as string;
    double x=Canvas.GetLeft(bar),y=Canvas.GetTop(bar);
    if(String.IsNullOrEmpty(id)||!(point.X>=x&&point.X<x+bar.Width&&point.Y>=y&&point.Y<y+bar.Height))continue;
    var overlay=Doc.Overlays.FirstOrDefault(item=>item.Id==id);
    if(overlay!=null){SplitTimelineOverlay(overlay,time);return;}
    var video=Doc.VideoClips.FirstOrDefault(item=>!item.IsCamera&&item.Id==id);
    if(video!=null){SplitVideoLayer(video,time,true);return;}
    var motion=Doc.MotionClips.FirstOrDefault(item=>item.MainId==null&&item.Id==id);
    if(motion!=null){SplitMotionLayer(motion,time);return;}
    var audio=Doc.AudioClips.FirstOrDefault(item=>FlexibleProjectAudio(item)&&item.Id==id);
    if(audio!=null){SplitProjectSound(audio,time);return;}
    if(id.StartsWith("subtitle:",StringComparison.Ordinal)){
     var subtitle=Doc.Subtitles.FirstOrDefault(item=>item.Id==id.Substring("subtitle:".Length));
     if(subtitle!=null){SplitSubtitle(subtitle,time);return;}
    }
   }
  }

  double MotionPlayheadCutTime(){return MotionPlayheadCutTime(position);}
  double MotionEditFrameInterval(){
   var cut=Doc.CutAt(position);
   var recording=cut==null||cut.MacInsertedMedia?null:Doc.RecordingSource(cut);
   if(recording==null&&cut!=null&&(cut.Black||cut.MacInsertedMedia))
    recording=Doc.Recordings.FirstOrDefault(asset=>asset.ImportIdentity!=null&&
     asset.ImportIdentity.StartsWith("mac:",StringComparison.Ordinal)&&
     asset.ImportIdentity.EndsWith(":"+MacPrimaryRecording,StringComparison.OrdinalIgnoreCase)&&
     String.Equals(asset.Source.SourcePath,Doc.Source,StringComparison.OrdinalIgnoreCase));
   double rate=recording!=null?recording.Source.SourceFrameRate:cut==null?0:cut.SourceFrameRate;
   if(!EditDocument.Finite(rate)||rate<=0||rate>240)rate=Doc.FrameRate;
   return 1/Math.Max(1,rate);
  }
  double MotionPlayheadCutTime(double requested){
   double interval=MotionEditFrameInterval();
   double time=EditDocument.Clamp(requested,0,Doc.Length);
   if(time<=interval/2)return 0;
   if(Doc.Length-time<=interval/2)return Doc.Length;
   return EditDocument.Clamp(Math.Round(time/interval,MidpointRounding.AwayFromZero)*interval,0,Doc.Length);
  }
  void SplitManualZoom(Zoom left,double split){
   const double minimum=.16,epsilon=1e-8;
   if(split-left.Start<minimum-epsilon||left.End-split<minimum-epsilon){
    Status("Pick a point at least 0.16 s from either end of the zoom clip.");
    return;
   }
   var serializer=EditDocument.Serializer();
   var right=serializer.Deserialize<Zoom>(serializer.Serialize(left));
   right.Id=Guid.NewGuid().ToString("N");
   right.Start=split;
   right.EnterDuration=Math.Max(left.EnterDuration??left.Transition,.15);
   double authoredEnter=left.PreferredEnterDuration??left.EnterDuration??left.Transition;
   double authoredExit=left.PreferredExitDuration??left.ExitDuration??left.Transition;
   Checkpoint();
   left.PreferredEnterDuration=right.PreferredEnterDuration=authoredEnter;
   left.PreferredExitDuration=right.PreferredExitDuration=authoredExit;
   left.End=split;
   left.ExitDuration=0;
   selectedZoom=Doc.Zooms.IndexOf(left)+1;
   Doc.Zooms.Insert(selectedZoom,right);
   selectedCut=selectedOverlay=selectedScreen=-1;
   tab="运镜";motionTab="缩放";BuildRail();
   Changed();
   BuildInspector();
  }
  sealed class TimelineEffectCopy {
   public Zoom Zoom;
   public ScreenMotionClip Screen;
   public OverlayClip Overlay;
   public CameraMove Camera;
   public AudioClip Audio;
   public HtmlMotionClip Motion;
   public AudioClip MotionSound;
   public SubtitleCue Subtitle;
   public VideoClip Video;
   public AudioClip[] VideoSound;
   public Dictionary<string,string> MotionImages;
   public PrimaryClipboardItem[] Primary;
   public string PrimaryWorkspace;
   public SubtitleCue[] PrimarySubtitles;
   public TimelineEffectCopy[] PrimaryExtras;
  }
  readonly HashSet<string> primaryClipboardExtras=new HashSet<string>(StringComparer.Ordinal);
  sealed class PrimaryClipboardItem {
   public Cut Cut;
   public HtmlMotionClip Motion;
   public AudioClip Sound;
   public AudioClip[] Detached;
   public double Time;
  }
  string timelineEffectClipboard;

  TimelineEffectCopy SelectedTimelineEffect(){
   if(Doc==null)return null;
   if(primaryClipboardExtras.Count>0)return SelectedClipboardGroup();
   return SelectedSingleTimelineEffect()??(tab=="画面"&&CurrentPrimarySelection().Any()?SelectedClipboardGroup():null);
  }
  TimelineEffectCopy SelectedSingleTimelineEffect(){
   var cue=ActiveSubtitle;
   if(cue!=null)return new TimelineEffectCopy{Subtitle=cue};
   var video=SelectedVideoLayer;
   if(video!=null)return new TimelineEffectCopy{Video=video,VideoSound=video.DetachedAudioGroup==null?null:
    Doc.AudioClips.Where(a=>a.DetachedVideoGroup==video.DetachedAudioGroup).ToArray()};
   var audio=SelectedProjectSound();
   if(audio!=null)return new TimelineEffectCopy{Audio=audio};
   if(tab==MotionLayerTab){
    var html=Doc.MotionClips.FirstOrDefault(m=>m.Id==selectedMotionLayerId&&ProjectMotion.CanReorder(m));
    if(html!=null)return new TimelineEffectCopy{Motion=html,MotionSound=Doc.AudioClips.FirstOrDefault(a=>a.Id==html.AudioId)};
   }
   if(selectedZoom>=0&&selectedZoom<Doc.Zooms.Count)return new TimelineEffectCopy{Zoom=Doc.Zooms[selectedZoom]};
   if(selectedScreen>=0&&selectedScreen<Doc.ScreenMotions.Count)return new TimelineEffectCopy{Screen=Doc.ScreenMotions[selectedScreen]};
   if(selectedOverlay>=0&&selectedOverlay<Doc.Overlays.Count)return new TimelineEffectCopy{Overlay=Doc.Overlays[selectedOverlay]};
   if(tab=="摄像头"){
    var camera=Doc.CameraMoves.FirstOrDefault(m=>m.Id==selectedCameraMoveId);
    if(camera!=null)return new TimelineEffectCopy{Camera=camera};
   }
   return null;
  }
  TimelineEffectCopy SelectedClipboardGroup(string clicked=null){
   var selected=new HashSet<string>(clicked!=null?new[]{clicked}:
    tab=="画面"?CurrentPrimarySelection():Enumerable.Empty<string>(),StringComparer.Ordinal);
   var timed=clicked!=null?new HashSet<string>(new[]{clicked},StringComparer.Ordinal):primaryClipboardExtras;
   double time=0;
   var clips=new List<PrimaryClipboardItem>();
   foreach(var cut in Doc.Cuts){
    if(selected.Contains(cut.Id)){
     var motion=Doc.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
     clips.Add(new PrimaryClipboardItem{Cut=cut,Motion=motion,Time=time,
      Sound=motion==null?null:Doc.AudioClips.FirstOrDefault(a=>a.Id==motion.AudioId),
      Detached=cut.DetachedPrimaryAudio==null?null:Doc.AudioClips.Where(a=>a.DetachedVideoGroup==cut.DetachedPrimaryAudio&&
       a.Start<time+cut.Length&&a.End>time).ToArray()});
    }
    time+=cut.Length;
   }
   var html=Doc.MotionClips.Where(m=>ProjectMotion.CanReorder(m)&&timed.Contains(m.Id))
    .Select(m=>new TimelineEffectCopy{Motion=m,MotionSound=Doc.AudioClips.FirstOrDefault(a=>a.Id==m.AudioId)}).ToArray();
   var videos=Doc.VideoClips.Where(v=>!v.IsCamera&&timed.Contains(v.Id))
    .Select(v=>new TimelineEffectCopy{Video=v,VideoSound=v.DetachedAudioGroup==null?null:
     Doc.AudioClips.Where(a=>a.DetachedVideoGroup==v.DetachedAudioGroup).ToArray()}).ToArray();
   var attached=new HashSet<string>(html.Where(x=>x.MotionSound!=null).Select(x=>x.MotionSound.Id)
    .Concat(videos.SelectMany(x=>x.VideoSound??new AudioClip[0]).Select(a=>a.Id))
    .Concat(clips.SelectMany(x=>x.Detached??new AudioClip[0]).Select(a=>a.Id))
    .Concat(clips.Where(x=>x.Sound!=null).Select(x=>x.Sound.Id)),StringComparer.Ordinal);
   var sounds=Doc.AudioClips.Where(a=>!a.FollowsRecording&&timed.Contains(a.Id)&&!attached.Contains(a.Id))
    .Select(a=>new TimelineEffectCopy{Audio=a});
   var effects=Doc.Zooms.Where(z=>timed.Contains(z.Id)).Select(z=>new TimelineEffectCopy{Zoom=z})
    .Concat(Doc.ScreenMotions.Where(m=>timed.Contains(m.Id)).Select(m=>new TimelineEffectCopy{Screen=m}))
    .Concat(Doc.CameraMoves.Where(m=>timed.Contains(m.Id)).Select(m=>new TimelineEffectCopy{Camera=m}))
    .Concat(Doc.Overlays.Where(o=>timed.Contains(o.Id)).Select(o=>new TimelineEffectCopy{Overlay=o}));
   return new TimelineEffectCopy{Primary=clips.ToArray(),PrimaryWorkspace=Doc.AssetWorkspaceId,
    PrimarySubtitles=Doc.Subtitles.Where(c=>timed.Contains(c.Id)).ToArray(),
    PrimaryExtras=html.Concat(videos).Concat(sounds).Concat(effects).ToArray()};
  }
  bool CopyTimelineEffect(TimelineEffectCopy selection=null){
   selection=selection??SelectedTimelineEffect();
   if(selection==null)return false;
   if(selection.Audio!=null){
    selection.Audio=selection.Audio.Copy();
    selection.Audio.PlaybackRate=ProjectMotion.SoundtrackSpeed(Doc,selection.Audio.Id,selection.Audio.PlaybackRate);
   }
   if(selection.Motion!=null||(selection.PrimaryExtras??new TimelineEffectCopy[0]).Any(item=>item.Motion!=null)){
    string folder=ProjectMediaDirectory(Doc);
    selection.MotionImages=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    foreach(var asset in Doc.Assets.Where(a=>a.Kind=="image"&&!a.HiddenFromBin))
     selection.MotionImages[ProjectAssetPath(asset,folder)]=asset.Name;
   }
   timelineEffectClipboard=EditDocument.Serializer().Serialize(selection);
   Status(AgentUi("Clip copied.","已复制片段。"));
   return true;
  }
  bool PasteTimelineEffect(bool propertiesOnly,double? contextTime=null,TimelineEffectCopy targetSelection=null){
   if(Doc==null||timelineEffectClipboard==null||Mouse.Captured!=null)return false;
   var copy=EditDocument.Serializer().Deserialize<TimelineEffectCopy>(timelineEffectClipboard);
   if(copy.Primary!=null)return !propertiesOnly&&PastePrimaryClipboard(copy,contextTime);
   if(copy.Subtitle!=null)return !propertiesOnly&&PasteSubtitleClipboard(copy.Subtitle,contextTime);
   if(propertiesOnly&&copy.Video!=null)return false;
   var selection=propertiesOnly?(targetSelection??SelectedTimelineEffect()):null;
   if(propertiesOnly&&(copy.Audio!=null||copy.Motion!=null)){
    if(selection==null)return false;
    if(copy.Audio!=null&&selection.Audio!=null){
     var source=copy.Audio;var target=selection.Audio;
     Checkpoint();
     target.Volume=source.Volume;target.Kind=source.Kind;
     target.FadeIn=Math.Min(target.Duration,source.FadeIn);target.FadeOut=Math.Min(target.Duration,source.FadeOut);
    }else if(copy.Motion!=null&&selection.Motion!=null){
     var source=copy.Motion;var target=selection.Motion;
     List<ProjectMedia> images;
     if(!TryStageClipboardMotionImages(copy,out images))return true;
     Checkpoint();
     Doc.Assets.AddRange(images);
     target.X=source.X;target.Y=source.Y;target.Width=source.Width;target.Opacity=source.Opacity;
     target.Properties=source.Properties;target.ElementEdits=source.ElementEdits;target.CameraSlot=source.CameraSlot;
    }else return false;
    Changed();BuildRail();BuildInspector();return true;
   }
   if(propertiesOnly&&(selection==null||
      (copy.Zoom!=null&&selection.Zoom==null)||(copy.Screen!=null&&selection.Screen==null)||
      (copy.Camera!=null&&selection.Camera==null)||
      (copy.Overlay!=null&&(selection.Overlay==null||selection.Overlay.Kind!=copy.Overlay.Kind))))return false;
   if(copy.Camera!=null&&!Doc.VideoClips.Any(v=>v.IsCamera))return false;
   double at=contextTime??TimelineClipboardTime();
   if(!propertiesOnly){
    double length=copy.Zoom!=null?copy.Zoom.End-copy.Zoom.Start:
     copy.Screen!=null?copy.Screen.End-copy.Screen.Start:
     copy.Camera!=null?copy.Camera.End-copy.Camera.Start:
     copy.Audio!=null?copy.Audio.Duration:copy.Motion!=null?copy.Motion.Duration:
     copy.Video!=null?copy.Video.Duration:copy.Overlay.End-copy.Overlay.Start;
    double earliest=0,latest=Doc.Length-length;
    if(copy.Video!=null){
     var video=copy.Video;
     var linked=copy.VideoSound??new AudioClip[0];
     if(!File.Exists(video.Path)||linked.Any(a=>!File.Exists(a.Path))||
      video.ReattachedAudio!=null&&video.ReattachedAudio.Any(a=>a.MediaPath!=null&&!File.Exists(a.MediaPath))){
      Status(AgentUi("A copied video or audio source is missing.","找不到复制片段的影像或音频素材。"));return true;
     }
     if(linked.Length>0){
      earliest=Math.Max(earliest,video.Start-linked.Min(a=>a.Start));
      latest=Math.Min(latest,Doc.Length+video.Start-linked.Max(a=>a.End));
     }
     if(length<=0||earliest>latest){
      Status(AgentUi("The copied video and audio do not fit the timeline.","当前时间线放不下复制的视频和音频。"));return true;
     }
    }
    if(copy.Audio!=null||copy.Motion!=null){
     if(length<=0||length>Doc.Length){
      Status(AgentUi("The copied clip does not fit this timeline.","当前时间线放不下复制的片段。"));return true;
     }
     var sound=copy.Audio??copy.MotionSound;
     if(sound!=null&&!File.Exists(sound.Path)){
      Status(AgentUi("The copied audio file is missing.","找不到复制片段的音频素材。"));return true;
     }
     if(copy.Audio!=null&&copy.Audio.DetachedVideoGroup==null&&(copy.Audio.PlaybackRate<.5||copy.Audio.PlaybackRate>2)){
      Status(AgentUi("This audio speed needs its original linked clip.","此音频倍速需要保留原关联片段。"));return true;
     }
    }
    double limit=Math.Max(0,latest);
    if(snap){
     var bounds=copy.Zoom!=null?Doc.Zooms.Select(z=>new[]{z.Start,z.End}):
      copy.Screen!=null?Doc.ScreenMotions.Select(m=>new[]{m.Start,m.End}):
      copy.Camera!=null?Doc.CameraMoves.Select(m=>new[]{m.Start,m.End}):
      copy.Audio!=null?Doc.AudioClips.Where(a=>!a.FollowsRecording).Select(a=>new[]{a.Start,a.End}):
      copy.Motion!=null?Doc.MotionClips.Where(ProjectMotion.CanReorder).Select(m=>new[]{m.Start,m.End}):
      copy.Video!=null?Doc.VideoClips.Where(v=>!v.IsCamera).Select(v=>new[]{v.Start,v.End}):
      Doc.Overlays.Where(o=>o.Kind==copy.Overlay.Kind).Select(o=>new[]{o.Start,o.End});
     double threshold=8*Doc.Length/Math.Max(1,TimelineWidth);
     at=bounds.SelectMany(b=>b).Where(edge=>edge>=earliest&&edge<=limit&&Math.Abs(at-edge)<=threshold)
      .OrderBy(edge=>Math.Abs(at-edge)).DefaultIfEmpty(at).First();
    }
    at=EditDocument.Clamp(at,earliest,limit);
    if(copy.Screen!=null&&Doc.ScreenMotions.Any(m=>m.Start<at+length-.0001&&m.End>at+.0001)){
     Status(AgentUi("There is not enough room to paste the screen motion here.","此处没有足够空间粘贴屏幕 3D 效果。"));
     return true;
    }
    if(copy.Camera!=null&&(length>Doc.Length||Doc.CameraMoves.Any(m=>m.Start<at+length-1e-8&&m.End>at+1e-8))){
     Status(AgentUi("There is not enough room to paste the camera motion here.","此处没有足够空间粘贴摄像头运镜。"));
     return true;
    }
   }
   List<ProjectMedia> newImages=null;
   if(copy.Motion!=null&&!TryStageClipboardMotionImages(copy,out newImages))return true;
   Checkpoint();
   if(newImages!=null)Doc.Assets.AddRange(newImages);
   selectedCut=-1;
   if(copy.Video!=null){
    var item=copy.Video;
    double delta=at-item.Start;
    item.Id=Guid.NewGuid().ToString("N");item.Start=at;
    if(item.DetachedAudioGroup!=null){
     item.DetachedAudioGroup=Guid.NewGuid().ToString("N");
     foreach(var part in copy.VideoSound??new AudioClip[0]){
      part.Id=Guid.NewGuid().ToString("N");part.Start+=delta;part.DetachedVideoGroup=item.DetachedAudioGroup;
      Doc.AudioClips.Add(part);
     }
    }
    Doc.VideoClips.Add(item);
    selectedVideoLayerId=item.Id;selectedZoom=selectedScreen=selectedOverlay=-1;selectedCameraMoveId=null;tab=VideoLayerEditorTab;
   }else if(copy.Audio!=null||copy.Motion!=null){
    selectedZoom=selectedScreen=selectedOverlay=-1;selectedCameraMoveId=null;
    if(copy.Audio!=null){
     var item=copy.Audio;
     item.Id=Guid.NewGuid().ToString("N");item.Start=at;
     // Keep extended rates valid without retaining the source clip's reattach identity.
     if(item.DetachedVideoGroup!=null)item.DetachedVideoGroup=Guid.NewGuid().ToString("N");
     Doc.AudioClips.Add(item);selectedProjectAudioId=item.Id;tab=ProjectAudioTab;
    }else{
     var item=copy.Motion;
     item.Id=Guid.NewGuid().ToString("N");item.Start=at;item.AudioId=null;
     if(copy.MotionSound!=null){
      var sound=copy.MotionSound;
      sound.Id=Guid.NewGuid().ToString("N");item.AudioId=sound.Id;
      Doc.AudioClips.Add(sound);
     }
     Doc.MotionClips.Add(item);selectedMotionLayerId=item.Id;tab=MotionLayerTab;
    }
   }else if(copy.Zoom!=null){
    var item=copy.Zoom;
    if(propertiesOnly){item.Id=selection.Zoom.Id;item.Start=selection.Zoom.Start;item.End=selection.Zoom.End;item.Automatic=selection.Zoom.Automatic;Doc.Zooms[selectedZoom]=item;}
    else{item.Id=Guid.NewGuid().ToString("N");item.End=Math.Min(Doc.Length,at+item.End-item.Start);item.Start=at;item.Automatic=false;selectedZoom=Doc.Zooms.Count;Doc.Zooms.Add(item);}
    selectedScreen=selectedOverlay=-1;tab="运镜";motionTab="缩放";
   }else if(copy.Screen!=null){
    var item=copy.Screen;
    if(propertiesOnly){item.Id=selection.Screen.Id;item.GroupId=selection.Screen.GroupId;item.Start=selection.Screen.Start;item.End=selection.Screen.End;item.AnimationStart=selection.Screen.AnimationStart;item.AnimationEnd=selection.Screen.AnimationEnd;Doc.ScreenMotions[selectedScreen]=item;}
    else{
     item.Id=Guid.NewGuid().ToString("N");
     item.GroupId=null;
     double delta=at-item.Start;
     item.Start=at;item.End=Math.Min(Doc.Length,item.End+delta);
     if(item.AnimationStart.HasValue)item.AnimationStart=Math.Max(0,item.AnimationStart.Value+delta);
     if(item.AnimationEnd.HasValue)item.AnimationEnd=Math.Max(item.End,item.AnimationEnd.Value+delta);
     selectedScreen=Doc.ScreenMotions.Count;Doc.ScreenMotions.Add(item);
    }
    selectedZoom=selectedOverlay=-1;tab="运镜";motionTab="屏幕 3D";
   }else if(copy.Camera!=null){
    var item=copy.Camera;
    if(propertiesOnly){
     item.Id=selection.Camera.Id;
     item.GroupId=selection.Camera.GroupId;
     item.Start=selection.Camera.Start;
     item.End=selection.Camera.End;
     Doc.CameraMoves[Doc.CameraMoves.IndexOf(selection.Camera)]=item;
    }else{
     item.Id=Guid.NewGuid().ToString("N");
     item.GroupId=null;
     item.End=at+item.End-item.Start;
     item.Start=at;
     Doc.CameraMoves.Add(item);
    }
    selectedCameraMoveId=item.Id;
    selectedZoom=selectedScreen=selectedOverlay=-1;
    tab="摄像头";
   }else{
    var item=copy.Overlay;
    if(propertiesOnly){
     var target=selection.Overlay;
     item.Id=target.Id;item.Start=target.Start;item.End=target.End;
     if(item.Kind=="sticker"){
      item.Name=target.Name;
      item.ImageData=target.ImageData;item.AnimatedGif=target.AnimatedGif;
      item.ImageWidth=target.ImageWidth;item.ImageHeight=target.ImageHeight;
      item.SourceStart=target.SourceStart;item.PlaybackRate=target.PlaybackRate;
     }
     Doc.Overlays[selectedOverlay]=item;
    }
    else{item.Id=Guid.NewGuid().ToString("N");item.End=Math.Min(Doc.Length,at+item.End-item.Start);item.Start=at;selectedOverlay=Doc.Overlays.Count;Doc.Overlays.Add(item);}
    selectedZoom=selectedScreen=-1;tab=item.Kind=="sticker"?"贴图":"柔化";
   }
   if(!propertiesOnly)RevealPastedTracks(new[]{copy},false);
   Changed();BuildRail();BuildInspector();
   return true;
  }

  // Called after validation. Changed() redraws the entire pasted selection once.
  void RevealPastedTracks(TimelineEffectCopy[] clips,bool subtitles){
   if(clips.Length==0&&!subtitles)return;
   if(subtitles)timelineSubtitleTrackVisible=true;
   foreach(var clip in clips){
    if(clip.Zoom!=null)timelineZoomTrackVisible=true;
    if(clip.Screen!=null)timelineScreenTrackVisible=true;
    if(clip.Camera!=null)timelineCameraTrackVisible=true;
    if(clip.Audio!=null)timelineAudioTrackVisible=true;
    if(clip.Overlay!=null&&clip.Overlay.Kind!="sticker"){
     timelineEffectsVisible=true;
     effectsFolded=false;
    }
    if(clip.Video!=null||clip.Motion!=null||(clip.Overlay!=null&&clip.Overlay.Kind=="sticker")){
     timelineLayersVisible=timelineEffectsVisible=showAllVisualLayers=true;
     layersFolded=false;
    }
   }
   SaveTimelineTrackVisibility();
  }

  bool PasteSubtitleClipboard(SubtitleCue cue,double? contextTime){
   double duration=cue.End-cue.Start;
   double proposed=contextTime??TimelineClipboardTime();
   double fps=Doc.FrameRate>0?Doc.FrameRate:30;
   Func<double,bool> fits=start=>start>=0&&start+duration<=Doc.Length+1e-8&&
    !Doc.Subtitles.Any(other=>other.Start<start+duration-1e-8&&other.End>start+1e-8);
   double at=Math.Round(proposed*fps,MidpointRounding.AwayFromZero)/fps;
   if(snap){
    double tolerance=Math.Max(.5/fps,8*Doc.Length/Math.Max(1,TimelineWidth));
    at=Doc.Subtitles.SelectMany(other=>new[]{other.End,other.Start-duration})
     .Concat(new[]{0d,Doc.Length-duration}).Where(edge=>Math.Abs(edge-proposed)<=tolerance&&fits(edge))
     .OrderBy(edge=>Math.Abs(edge-proposed)).DefaultIfEmpty(at).First();
   }
   if(duration<=0||!fits(at)){
    Status(AgentUi("There is no room to paste this subtitle here.","此处没有足够空间粘贴字幕。"));return true;
   }
   Checkpoint();
   cue.Id=Guid.NewGuid().ToString("N");cue.Start=at;cue.End=Math.Min(Doc.Length,at+duration);
   Doc.Subtitles.Add(cue);Doc.Subtitles.Sort((left,right)=>left.Start.CompareTo(right.Start));
   SetTimelineTrackVisibility(TimelineOptionalTrack.Subtitles,true);
   Changed();ChooseSubtitle(cue,false);
   return true;
  }

  bool PastePrimaryClipboard(TimelineEffectCopy copy,double? contextTime){
   if(copy.Primary.Length>0&&copy.PrimaryWorkspace!=Doc.AssetWorkspaceId){
    Status(AgentUi("Paste main clips into the original project.","请在源项目内粘贴主轨片段。"));return true;
   }
   double time=contextTime??TimelineClipboardTime();
   time=EditDocument.Clamp(time,0,Doc.Length);
   var draft=EditDocument.Deserialize(Doc.Serialize());
   var ids=new List<string>();
   var captions=new List<string>();
   var subtitles=copy.PrimarySubtitles??new SubtitleCue[0];
   var extras=copy.PrimaryExtras??new TimelineEffectCopy[0];
   var copiedVideoAudioGroups=new Dictionary<string,string>(StringComparer.Ordinal);
   var copiedGroups=extras.Where(item=>item.Screen!=null&&item.Screen.GroupId!=null).Select(item=>item.Screen.GroupId)
    .Intersect(extras.Where(item=>item.Camera!=null&&item.Camera.GroupId!=null).Select(item=>item.Camera.GroupId))
    .ToDictionary(id=>id,id=>Guid.NewGuid().ToString("N"),StringComparer.Ordinal);
   bool mixed=subtitles.Length!=0||extras.Length!=0;
   if(copy.Primary.Length==0&&!mixed)return false;
   double origin=subtitles.Select(c=>c.Start).Concat(extras.Select(ClipboardExtraStart))
    .Concat(copy.Primary.Select(item=>item.Time)).Min();
   double at=time;
   var created=new List<string>();
   try{
    foreach(var item in copy.Primary){
     if(mixed){
      at=time+item.Time-origin;
      if(at>draft.Length+1e-8)throw new ArgumentException(AgentUi("The copied group does not fit.","当前时间线放不下复制的片段组。"));
     }
     var cut=item.Cut;
     cut.Id=Guid.NewGuid().ToString("N");
     if(item.Detached!=null)cut.DetachedPrimaryAudio=Guid.NewGuid().ToString("N");
     InsertMainCut(draft,at,cut);
     if(item.Motion!=null){
      var motion=item.Motion;
      motion.Id=Guid.NewGuid().ToString("N");motion.MainId=cut.Id;motion.AudioId=null;
      if(item.Sound!=null){
       item.Sound.Id=Guid.NewGuid().ToString("N");motion.AudioId=item.Sound.Id;draft.AudioClips.Add(item.Sound);
      }
      draft.MotionClips.Add(motion);
     }
     if(item.Detached!=null)foreach(var audio in item.Detached){
      double start=Math.Max(item.Time,audio.Start),end=Math.Min(item.Time+cut.Length,audio.End);
      audio.SourceStart+=(start-audio.Start)*audio.PlaybackRate;
      audio.Start=at+start-item.Time;audio.Duration=end-start;
      audio.FadeIn=Math.Min(audio.FadeIn,audio.Duration);audio.FadeOut=Math.Min(audio.FadeOut,audio.Duration);
      audio.Id=Guid.NewGuid().ToString("N");audio.DetachedVideoGroup=cut.DetachedPrimaryAudio;draft.AudioClips.Add(audio);
     }
     ids.Add(cut.Id);at+=cut.Length;
    }
    foreach(var cue in subtitles){
     double start=time+cue.Start-origin,end=start+cue.End-cue.Start;
     if(end>draft.Length+1e-8||draft.Subtitles.Any(other=>other.Start<end-1e-8&&other.End>start+1e-8))
      throw new ArgumentException(AgentUi("The copied subtitle would overlap or exceed the timeline.","复制的字幕会重叠或超出时间线。"));
     cue.Id=Guid.NewGuid().ToString("N");cue.Start=start;cue.End=end;
     draft.Subtitles.Add(cue);captions.Add(cue.Id);
    }
    foreach(var extra in extras){
     double start=time+ClipboardExtraStart(extra)-origin;
     double duration=ClipboardExtraDuration(extra);
     if(start<0||start+duration>draft.Length+1e-8)
      throw new ArgumentException(AgentUi("A copied clip would exceed the timeline.","复制的片段会超出时间线。"));
     if(extra.Audio!=null){
      var audio=extra.Audio;
      PlaceClipboardAudio(draft,audio,start,audio.DetachedVideoGroup==null?null:Guid.NewGuid().ToString("N"));
      captions.Add(audio.Id);
     }else if(extra.Motion!=null){
      var motion=extra.Motion;
      StageClipboardMotionImages(draft,motion,copy.MotionImages,draft.Assets,created);
      RenderMotionEdits(draft,motion.ElementEdits);
      motion.Id=Guid.NewGuid().ToString("N");motion.Start=start;motion.AudioId=null;
      if(extra.MotionSound!=null){
       PlaceClipboardAudio(draft,extra.MotionSound,start,null);
       motion.AudioId=extra.MotionSound.Id;
      }
      draft.MotionClips.Add(motion);captions.Add(motion.Id);
     }else if(extra.Video!=null){
      var video=extra.Video;
      if(!File.Exists(video.Path))throw new IOException(AgentUi("The copied video is missing.","找不到复制的视频素材。"));
      double offset=start-video.Start;
      video.Id=Guid.NewGuid().ToString("N");video.Start=start;
      if(video.DetachedAudioGroup!=null){
       string originalGroup=video.DetachedAudioGroup, copiedGroup;
       if(!copiedVideoAudioGroups.TryGetValue(originalGroup,out copiedGroup)){
        copiedGroup=Guid.NewGuid().ToString("N");
        copiedVideoAudioGroups.Add(originalGroup,copiedGroup);
        foreach(var sound in extra.VideoSound??new AudioClip[0])PlaceClipboardAudio(draft,sound,sound.Start+offset,copiedGroup);
       }
       video.DetachedAudioGroup=copiedGroup;
      }
      draft.VideoClips.Add(video);captions.Add(video.Id);
     }else captions.Add(PlaceClipboardEffect(draft,extra,start,duration,copiedGroups));
    }
    draft.Subtitles.Sort((left,right)=>left.Start.CompareTo(right.Start));
    ProjectMotion.SyncSoundtracks(draft);
    draft.Validate();
   }catch(Exception ex){
    foreach(var path in created)File.Delete(path);
    Status(ex.Message);return true;
   }
   Checkpoint();Doc=draft;
   RevealPastedTracks(extras,subtitles.Length>0);
   primaryClipboardExtras.Clear();primaryClipboardExtras.UnionWith(captions);
   selectedPrimaryIds.Clear();selectedPrimaryIds.UnionWith(ids);primarySelectionAnchor=ids.FirstOrDefault();
   selectedCut=Doc.Cuts.FindIndex(c=>c.Id==primarySelectionAnchor);selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedSubtitleId=selectedMotionLayerId=selectedVideoLayerId=selectedProjectAudioId=null;
   selectedCameraMoveId=null;tab="画面";
   Changed();Seek(time);LoadThumbnails();BuildRail();BuildInspector();
   return true;
  }

  static double ClipboardExtraStart(TimelineEffectCopy item){
   return item.Audio!=null?item.Audio.Start:item.Motion!=null?item.Motion.Start:item.Video!=null?item.Video.Start:
    item.Zoom!=null?item.Zoom.Start:item.Screen!=null?item.Screen.Start:item.Camera!=null?item.Camera.Start:item.Overlay.Start;
  }

  static double ClipboardExtraDuration(TimelineEffectCopy item){
   if(item.Audio!=null)return item.Audio.Duration;
   if(item.Motion!=null)return item.Motion.Duration;
   if(item.Video!=null)return item.Video.Duration;
   double end=item.Zoom!=null?item.Zoom.End:item.Screen!=null?item.Screen.End:item.Camera!=null?item.Camera.End:item.Overlay.End;
   return end-ClipboardExtraStart(item);
  }

  static string PlaceClipboardEffect(EditDocument draft,TimelineEffectCopy item,double at,double duration,Dictionary<string,string> groups){
   double end=at+duration;
   string id=Guid.NewGuid().ToString("N");
   string group;
   if(item.Zoom!=null){
    var zoom=item.Zoom;
    if(draft.Zooms.Any(z=>z.Start<end-1e-8&&z.End>at+1e-8))
     throw new ArgumentException(AgentUi("The copied zoom would overlap.","复制的缩放会与现有缩放重叠。"));
    zoom.Id=id;zoom.Start=at;zoom.End=end;zoom.Automatic=false;draft.Zooms.Add(zoom);
   }else if(item.Screen!=null){
    var screen=item.Screen;
    if(draft.ScreenMotions.Any(m=>m.Start<end-1e-8&&m.End>at+1e-8))
     throw new ArgumentException(AgentUi("The copied screen motion would overlap.","复制的屏幕运镜会重叠。"));
    double delta=at-screen.Start;
    if(screen.AnimationStart.HasValue)screen.AnimationStart=Math.Max(0,screen.AnimationStart.Value+delta);
    if(screen.AnimationEnd.HasValue)screen.AnimationEnd=Math.Max(end,screen.AnimationEnd.Value+delta);
    screen.GroupId=screen.GroupId!=null&&groups.TryGetValue(screen.GroupId,out group)?group:null;
    screen.Id=id;screen.Start=at;screen.End=end;draft.ScreenMotions.Add(screen);
   }else if(item.Camera!=null){
    var camera=item.Camera;
    if(!draft.VideoClips.Any(v=>v.IsCamera)&&!draft.Recordings.Any(r=>r.Camera!=null)||
     draft.CameraMoves.Any(m=>m.Start<end-1e-8&&m.End>at+1e-8))
     throw new ArgumentException(AgentUi("The copied camera motion conflicts or has no camera.","复制的摄像头运镜重叠或项目没有摄像头。"));
    camera.GroupId=camera.GroupId!=null&&groups.TryGetValue(camera.GroupId,out group)?group:null;
    camera.Id=id;camera.Start=at;camera.End=end;draft.CameraMoves.Add(camera);
   }else{
    var overlay=item.Overlay;
    overlay.Id=id;overlay.Start=at;overlay.End=end;draft.Overlays.Add(overlay);
   }
   return id;
  }

  static void PlaceClipboardAudio(EditDocument draft,AudioClip audio,double start,string group){
   if(!File.Exists(audio.Path)||start<0||start+audio.Duration>draft.Length+1e-8)
    throw new ArgumentException(AgentUi("The copied audio is missing or exceeds the timeline.","复制的音频缺失或超出时间线。"));
   audio.Id=Guid.NewGuid().ToString("N");audio.Start=start;audio.DetachedVideoGroup=group;
   draft.AudioClips.Add(audio);
  }

  double TimelineClipboardTime(){
   return timeline.IsMouseOver?Mouse.GetPosition(timeline).X/Math.Max(1,TimelineWidth)*Doc.Length:position;
  }

  void OpenTimelineClipboardMenu(FrameworkElement owner,string id,MouseButtonEventArgs e){
   if(Doc==null||Mouse.Captured!=null)return;
   double time=e.GetPosition(timeline).X/Math.Max(1,TimelineWidth)*Doc.Length;
   var menu=BuildTimelineClipboardMenu(owner,id,time);
   menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;
   menu.IsOpen=true;e.Handled=true;
  }

  static bool CanSplitPostClip(double start,double end,double at){
   return at>start+.01&&at<end-.01;
  }
  Action TimelineSplitCommand(string id){
   double at=MotionPlayheadCutTime();
   var video=id==null?SelectedVideoLayer:Doc.VideoClips.FirstOrDefault(v=>!v.IsCamera&&v.Id==id);
   if(video!=null)return CanSplitPostClip(video.Start,video.End,at)?new Action(()=>SplitVideoLayer(video,at,false)):null;
   var cue=id==null?ActiveSubtitle:Doc.Subtitles.FirstOrDefault(c=>c.Id==id);
   if(cue!=null)return CanSplitPostClip(cue.Start,cue.End,at)?new Action(()=>SplitSubtitle(cue,at)):null;
   var sound=id==null?SelectedProjectSound():Doc.AudioClips.FirstOrDefault(a=>a.Id==id);
   if(sound!=null)return FlexibleProjectAudio(sound)&&CanSplitPostClip(sound.Start,sound.End,at)?
    new Action(()=>SplitProjectSound(sound,at)):null;
   string motionId=id??(tab==MotionLayerTab?selectedMotionLayerId:null);
   var motion=Doc.MotionClips.FirstOrDefault(m=>m.Id==motionId&&m.MainId==null);
   if(motion!=null)return CanSplitPostClip(motion.Start,motion.End,at)?new Action(()=>SplitMotionLayer(motion,at)):null;
   var overlay=id==null?Doc.Overlays.ElementAtOrDefault(selectedOverlay):Doc.Overlays.FirstOrDefault(o=>o.Id==id);
   if(overlay!=null)return CanSplitPostClip(overlay.Start,overlay.End,at)?new Action(()=>SplitTimelineOverlay(overlay,at)):null;
   var zoom=id==null?Doc.Zooms.ElementAtOrDefault(selectedZoom):Doc.Zooms.FirstOrDefault(z=>z.Id==id);
   if(zoom!=null)return !zoom.Automatic&&Math.Min(at-zoom.Start,zoom.End-at)>=.16-1e-8?
    new Action(()=>SplitManualZoom(zoom,at)):null;
   int screen=id==null?selectedScreen:Doc.ScreenMotions.FindIndex(m=>m.Id==id);
   if(screen>=0&&screen<Doc.ScreenMotions.Count){
    var clip=Doc.ScreenMotions[screen];
    if(clip.PostRoll)return CanSplitMotion(clip.Start,clip.End,at)?new Action(()=>SplitScreenMotionAt(clip.Id,at)):null;
    return Math.Min(at-clip.Start,clip.End-at)>=.05?new Action(()=>{selectedScreen=screen;SplitScreenMotion();}):null;
   }
   string cameraId=id??(tab=="摄像头"?selectedCameraMoveId:null);
   var camera=Doc.CameraMoves.FirstOrDefault(m=>m.Id==cameraId);
   if(camera!=null)return camera.MacTiming&&CanSplitMotion(camera.Start,camera.End,at)?
    new Action(()=>SplitCameraMotionAt(camera.Id,at)):null;
   if(Doc.Cuts.Count==0)return null;
   int index;
   double source=Doc.SourceTime(at,out index);
   var cut=Doc.Cuts[index];
   if(id!=null&&id!=cut.Id)return null;
   return Math.Min(source-cut.Start,cut.End-source)/cut.Speed>=MotionEditFrameInterval()-1e-8?
    new Action(()=>SplitCutAt(at,allowOneFrame:true)):null;
  }
  void InsertBlackAtPlayhead(){
   double at=EditDocument.Clamp(position,0,Doc.Length);
   string id=null;
   try{
    CommitParity(new Dictionary<string,object>(),draft=>id=InsertBlack(draft,at,2).Id);
    SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==id),ModifierKeys.None,at);
    LoadThumbnails();
   }catch(ArgumentException ex){Status(ex.Message);}
  }
  void ShowAllTimelineTracks(){
   timelineZoomTrackVisible=timelineScreenTrackVisible=timelineCameraTrackVisible=true;
   timelineEffectsVisible=timelineLayersVisible=timelineSubtitleTrackVisible=timelineAudioTrackVisible=true;
   SaveTimelineTrackVisibility();
   DrawTimeline();
   RefreshRecordingWaveformSources();
  }
  ContextMenu BuildTimelineClipboardMenu(FrameworkElement owner,string id,double time){
   var document=Doc;
   TimelineEffectCopy target=null,selection=null;
   if(id!=null){
    var single=SelectedClipboardGroup(id);
    target=single.PrimaryExtras.FirstOrDefault();
    selection=primaryClipboardExtras.Contains(id)||tab=="画面"&&CurrentPrimarySelection().Contains(id)
     ?SelectedTimelineEffect():target??(single.Primary.Length>0?single:
      single.PrimarySubtitles.Select(c=>new TimelineEffectCopy{Subtitle=c}).FirstOrDefault());
   }
   var copied=timelineEffectClipboard==null?null:EditDocument.Serializer().Deserialize<TimelineEffectCopy>(timelineEffectClipboard);
   bool attributes=copied!=null&&target!=null&&(
    copied.Zoom!=null&&target.Zoom!=null||copied.Screen!=null&&target.Screen!=null||
    copied.Camera!=null&&target.Camera!=null||copied.Audio!=null&&target.Audio!=null||
    copied.Motion!=null&&target.Motion!=null||
    copied.Overlay!=null&&target.Overlay!=null&&copied.Overlay.Kind==target.Overlay.Kind);
   var menu=UI.PopupMenu(Window,owner);
   Action<string,string,bool,Action> add=(label,shortcut,enabled,run)=>{
    var item=new MenuItem{Header=EditorLanguage.T(label),InputGestureText=shortcut,IsEnabled=enabled};
    item.Click+=(s,e)=>{
     menu.IsOpen=false;
     if(Object.ReferenceEquals(document,Doc))run();
    };
    menu.Items.Add(item);
   };
   HashSet<string> groupPrimary,groupEffects;
   GetTimelineDeleteSelection(out groupPrimary,out groupEffects);
   int groupCount=groupPrimary.Count+groupEffects.Count;
   if(groupCount>1&&(id==null||groupPrimary.Contains(id)||groupEffects.Contains(id))){
    var removeGroup=new MenuItem{Header=String.Format(AgentUi("Delete selection ({0})","删除所选（{0} 项）"),groupCount),Tag="DeleteTimelineGroup"};
    removeGroup.Click+=(s,e)=>{
     menu.IsOpen=false;
     if(ReferenceEquals(document,Doc))DeleteSelectedTimelineGroup();
    };
    menu.Items.Add(removeGroup);menu.Items.Add(new Separator());
   }
   add("复制片段","Ctrl+C",selection!=null,()=>CopyTimelineEffect(selection));
   add("粘贴片段","Ctrl+V",copied!=null,()=>PasteTimelineEffect(false,time));
   add("粘贴属性","Ctrl+Shift+V",attributes,()=>PasteTimelineEffect(true,time,target));
   long menuRevision=mcpRevision;
   Action<string,string,bool,Action> command=(key,title,enabled,run)=>{
    var item=new MenuItem{Header=title,Tag=key,IsEnabled=enabled};
    item.Click+=(s,e)=>{
     menu.IsOpen=false;
     if(item.IsEnabled&&ReferenceEquals(document,Doc)&&menuRevision==mcpRevision)run();
    };
    menu.Items.Add(item);
   };
   menu.Items.Add(new Separator());
   command("SplitAtPlayhead",AgentUi("Split at Playhead","在播放头分割"),TimelineSplitCommand(id)!=null,()=>{
    var split=TimelineSplitCommand(id);
    if(split!=null)split();
   });
   command("SubtitleAtPlayhead",AgentUi("Add Subtitle at Playhead","在播放头添加字幕"),true,AddSubtitleHere);
   command("BlackAtPlayhead",AgentUi("Insert Black at Playhead","在播放头插入黑场"),true,InsertBlackAtPlayhead);
   var organize=new MenuItem{Header=AgentUi("Organize Tracks","整理轨道"),Tag="OrganizeTracks",
    IsEnabled=Doc.VisualLayerKeys().Length!=0||Doc.AudioClips.Any(FlexibleProjectAudio)};
   organize.Click+=(s,e)=>{
    menu.IsOpen=false;
    if(!ReferenceEquals(document,Doc))return;
    try{OrganizeTimelineTracks();}catch(Exception ex){Error(ex);}
   };
   menu.Items.Add(organize);
   menu.Items.Add(new Separator());
   command("ShowAllTimelineTracks",AgentUi("Show All Tracks","显示全部轨道"),true,ShowAllTimelineTracks);
   return menu;
  }

  static bool TrackIntervalsOverlap(double start,double end,double otherStart,double otherEnd){
   const double epsilon=1e-6;
   return start<otherEnd-epsilon&&end>otherStart+epsilon;
  }

  void OrganizeTimelineTracks(){
   var visual=Doc.VisualLayerKeys();
   var visualRanges=new Dictionary<string,Tuple<double,double>>(StringComparer.Ordinal);
   foreach(var clip in Doc.VideoClips.Where(v=>!v.IsCamera))visualRanges.Add("v:"+clip.Id,Tuple.Create(clip.Start,clip.Start+clip.Duration));
   foreach(var clip in Doc.Overlays.Where(o=>o.Kind=="sticker"))visualRanges.Add("s:"+clip.Id,Tuple.Create(clip.Start,clip.End));
   foreach(var clip in Doc.MotionClips.Where(ProjectMotion.CanReorder))visualRanges.Add("m:"+clip.Id,Tuple.Create(clip.Start,clip.End));
   var layers=new Dictionary<string,int>(StringComparer.Ordinal);
   foreach(string key in visual){
    var range=visualRanges[key];
    layers.Add(key,1+layers.Where(other=>{
     var interval=visualRanges[other.Key];
     return TrackIntervalsOverlap(range.Item1,range.Item2,interval.Item1,interval.Item2);
    }).Select(other=>other.Value).DefaultIfEmpty(-1).Max());
   }
   var sounds=Doc.AudioClips.Where(FlexibleProjectAudio).OrderBy(clip=>clip.Start).ToArray();
   var audioLanes=new Dictionary<string,int>(StringComparer.Ordinal);
   var rows=new List<List<AudioClip>>();
   foreach(bool music in new[]{true,false}){
    int first=rows.Count;
    foreach(var clip in sounds.Where(item=>(item.Kind=="music")==music)){
     int lane=first;
     while(lane<rows.Count&&rows[lane].Any(other=>TrackIntervalsOverlap(clip.Start,clip.End,other.Start,other.End)))lane++;
     if(lane==rows.Count)rows.Add(new List<AudioClip>());
     rows[lane].Add(clip);
     audioLanes.Add(clip.Id,lane);
    }
   }
   Func<string,string> visualLane=key=>PackedTimelineLane("visual",layers[key]);
   Func<string,string> audioLane=id=>PackedTimelineLane("audio",audioLanes[id]);
   if(visual.All(key=>Doc.VisualTimelineLane(key)==visualLane(key))&&sounds.All(clip=>clip.TimelineLane==audioLane(clip.Id)))return;
   CommitParity(new Dictionary<string,object>(),draft=>{
    foreach(var clip in draft.VideoClips.Where(v=>!v.IsCamera))clip.TimelineLane=visualLane("v:"+clip.Id);
    foreach(var clip in draft.Overlays.Where(o=>o.Kind=="sticker"))clip.TimelineLane=visualLane("s:"+clip.Id);
    foreach(var clip in draft.MotionClips.Where(ProjectMotion.CanReorder))clip.TimelineLane=visualLane("m:"+clip.Id);
    foreach(var clip in draft.AudioClips.Where(c=>audioLanes.ContainsKey(c.Id)))clip.TimelineLane=audioLane(clip.Id);
    draft.SetVisualLayerKeys(visual.OrderBy(key=>layers[key]).ToArray());
   });
  }

  static string PackedTimelineLane(string kind,int index){
   return "packed:"+kind+":"+index.ToString("D10",System.Globalization.CultureInfo.InvariantCulture);
  }
  void BindTimelineClipboardMenu(FrameworkElement owner,string id){
   owner.MouseRightButtonUp+=(s,e)=>OpenTimelineClipboardMenu(owner,id,e);
  }

  void BindPrimaryClipboardExtra(FrameworkElement bar,string id){
   BindTimelineClipboardMenu(bar,id);
   if(primaryClipboardExtras.Contains(id)){
    var border=bar as Border;
    if(border!=null){border.BorderBrush=UI.Brush("#59AD89");border.BorderThickness=new Thickness(2);}
    else if(bar is Control){var control=(Control)bar;control.BorderBrush=UI.Brush("#59AD89");control.BorderThickness=new Thickness(2);}
   }
   bar.PreviewMouseLeftButtonDown+=(s,e)=>{
    if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&TogglePrimaryClipboardExtra(id))e.Handled=true;
   };
  }

  static void StageClipboardMotionImages(EditDocument destination,HtmlMotionClip motion,Dictionary<string,string> sourceImages,
   List<ProjectMedia> images,List<string> created){
   string folder=ProjectMediaDirectory(destination);
   var available=new HashSet<string>(destination.Assets.Where(a=>a.Kind=="image").Select(a=>ProjectAssetPath(a,folder)),StringComparer.OrdinalIgnoreCase);
   var paths=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
   foreach(var fields in motion.ElementEdits.Values.Select(Map)){
    object raw;
    if(!fields.TryGetValue("image",out raw))continue;
    string original=raw as string,name;
    if(original==null||!IsMotionImagePath(original))
     throw new ArgumentException(AgentUi("Invalid clipboard image.","剪贴板图片无效。"));
    if(available.Contains(original)){
     if(!File.Exists(original))throw new IOException(AgentUi("The clipboard image file is missing.","找不到剪贴板图片文件。"));
     continue;
    }
    string relocated;
    if(!paths.TryGetValue(original,out relocated)){
     if(sourceImages==null||!sourceImages.TryGetValue(original,out name))
      throw new ArgumentException(AgentUi("The copied image is outside the source project.","复制的图片不属于源项目。"));
     Directory.CreateDirectory(folder);
     var staged=StageProjectMedia(original,folder,created,name,null,true);
     var existing=destination.Assets.Concat(images).FirstOrDefault(a=>a.Id==staged.Id&&a.Kind=="image");
     if(existing==null)images.Add(staged);
     relocated=ProjectAssetPath(existing??staged,folder);
     if(!File.Exists(relocated))throw new IOException(AgentUi("The target image file is missing.","找不到目标项目的图片文件。"));
     paths.Add(original,relocated);
    }
    fields["image"]=relocated;
   }
  }

  bool TryStageClipboardMotionImages(TimelineEffectCopy copy,out List<ProjectMedia> images){
   images=new List<ProjectMedia>();
   var created=new List<string>();
   try{
    StageClipboardMotionImages(Doc,copy.Motion,copy.MotionImages,images,created);
    return true;
   }catch(Exception ex){
    foreach(var path in created)File.Delete(path);
    if(!(ex is IOException)&&!(ex is UnauthorizedAccessException)&&!(ex is ArgumentException))throw;
    Status(ex.Message);return false;
   }
  }
  bool SplitCutAt(double at,bool allowOneFrame=false){
   int index;
   double source=Doc.SourceTime(at,out index);
   var cut=Doc.Cuts[index];
   double minimum=MotionEditFrameInterval();
   double duration=Math.Min(source-cut.Start,cut.End-source)/cut.Speed;
   if(allowOneFrame?duration<minimum-1e-8:duration<=minimum+1e-8)return false;
   Checkpoint();
   double end=cut.End;
   cut.End=source;
   var right=cut.CopyRange(source,end);
   Doc.Cuts.Insert(index+1,right);
   ProjectMotion.CopyMainMotion(Doc,cut,right);
   Changed();
   SelectPrimaryFromTimeline(index+1,ModifierKeys.None,at);
   return true;
  }
  void Delete(){if(Doc==null||DeleteSelectedTimelineGroup()||DeleteSelectedMotionLayer()||DeleteSelectedSubtitle()||DeleteSelectedProjectSound()||DeleteSelectedVideoLayer()||DeleteSelectedCameraMove()||DeleteSelectedScreenMotion())return;if(selectedOverlay>=0&&selectedOverlay<Doc.Overlays.Count){Checkpoint();Doc.Overlays.RemoveAt(selectedOverlay);selectedOverlay=-1;}else if(selectedZoom>=0&&selectedZoom<Doc.Zooms.Count){Checkpoint();Doc.Zooms.RemoveAt(selectedZoom);selectedZoom=-1;}else if(!DeleteCutAt(selectedCut)){Status("选择要删除的片段；至少保留一个录屏片段。");return;}Changed();BuildInspector();}
  bool DeleteCutAt(int index){
   if(index<0||index>=Doc.Cuts.Count||Doc.Cuts.Count<=1)return false;
   Checkpoint();
   double start=Doc.Cuts.Take(index).Sum(c=>c.Length);
   RippleCut(Doc,new List<CutRange>{new CutRange(start,start+Doc.Cuts[index].Length)});
   selectedCut=-1;
   return true;
  }
  void SetCutBounds(Cut cut,double start,double end){
   ApplyPrimarySourceEdit(Doc,cut,start,end,cut.Speed);
  }
  void MoveCut(int direction){if(Doc==null||selectedCut<0||MoveSelectedPrimaryGroup(direction))return;int target=selectedCut+direction;if(target<0||target>=Doc.Cuts.Count)return;Checkpoint();var desired=Doc.Cuts.ToList();var c=desired[selectedCut];desired.RemoveAt(selectedCut);desired.Insert(target,c);ApplyPrimaryOrder(Doc,desired);selectedCut=target;Doc.GenerateZooms();Changed();}
  void AddZoom(){
   if(Doc==null)return;
   double start=Math.Min(position,Math.Max(0,Doc.Length-.2));
   AddManualZoom(start,Math.Min(Doc.Length,start+3),Doc.Style.ZoomScale);
  }
  void AddManualZoom(double start,double end,double scale){
   AddManualZoom(new Zoom{Start=start,End=end,Scale=scale,Transition=Doc.Style.ZoomTransition,Easing=Doc.Style.ZoomEasing});
  }
  void AddManualZoom(Zoom zoom){
   SetTimelineTrackVisibility(TimelineOptionalTrack.Zoom,true);
   Checkpoint();
   Doc.Zooms.Add(zoom);
   selectedZoom=Doc.Zooms.Count-1;
   position=zoom.Start+Math.Min(1,(zoom.End-zoom.Start)/2);
   selectedCut=selectedScreen=selectedOverlay=-1;
   motionTab="缩放";
   tab="运镜";
   Changed();
   BuildRail();
   BuildInspector();
  }
  void Seek(double t){
   ClearTimelineHover(false);
   Pause();if(Doc==null)return;
   var previous=Doc.CutAt(position);
   position=EditDocument.Clamp(KeepCropPlayhead(t),0,Math.Max(0,Doc.Length-.001));Update();DrawTimeline();RefreshPreview();
   var current=Doc.CutAt(position);
   if(tab=="摄像头"&&selectedCameraMoveId==null&&!Object.ReferenceEquals(previous,current)&&
    (ProjectVideo.CameraForCut(Doc,previous)!=null||ProjectVideo.CameraForCut(Doc,current)!=null))BuildInspector();
  }
  async void RefreshPreview(){await RequestPreview();}
  void Pause(){if(playback!=null){playback.Cancel();playback=null;}playing=false;audio.Pause();if(mixedPlayback!=null)mixedPlayback.Pause();Find<Button>("Play").Content=UI.Icon("play",16);if(Doc!=null)RefreshPreview();}
  public Task PreviewNow(){return RequestPreview();}
  D.Size PreviewSize(EditDocument doc){var stage=Find<Grid>("Stage");var source=PresentationSource.FromVisual(stage);var transform=source!=null&&source.CompositionTarget!=null?source.CompositionTarget.TransformToDevice:Matrix.Identity;return PreviewPixels(SceneLayout.Aspect(doc),Math.Max(1,stage.ActualWidth)*transform.M11,Math.Max(1,stage.ActualHeight)*transform.M22);}
  internal static D.Size PreviewPixels(double ratio,double availableWidth,double availableHeight){double width=Math.Min(availableWidth,availableHeight*ratio);return new D.Size(Math.Max(2,(int)Math.Ceiling(width*1.25/2)*2),Math.Max(2,(int)Math.Ceiling(width/ratio*1.25/2)*2));}
  async Task RequestPreview(){ClearStaleMotionInspection();HideMotionElementGuide();renderVersion++;if(Doc==null||playing||rendering||recordingWorkSuspended)return;rendering=true;var work=new CancellationTokenSource();previewWork=work;var token=work.Token;try{int version;do{token.ThrowIfCancellationRequested();version=renderVersion;var snapshot=EditDocument.Deserialize((motionMovePreview??Doc).Serialize());var draft=ActiveRecordingCrop;
    if(ReferenceEquals(groupDragPreviewProject,Doc)){
     ShiftSelectedTimelineCompanions(snapshot,groupDragPreviewId,groupDragPreviewDelta,includeActive:true);
     ApplyVisualDragPreview(snapshot);
     ProjectMotion.SyncSoundtracks(snapshot);
    }
    var target=draft==null?null:snapshot.Cuts.FirstOrDefault(c=>c.Id==draft.CutId);
    bool showCropSource=CanCropRecording(target)&&draft.SourceView;
    if(CanCropRecording(target)&&!showCropSource)ApplyRecordingCropDraft(snapshot,target,draft);
    var size=PreviewSize(snapshot);double time=visibleHover??position;int i;double source=snapshot.SourceTime(time,out i);
    if(showCropSource){
     double cutInput=snapshot.Cuts[i].Id==target.Id?source:target.Start;
     var frame=await Task.Run(()=>{
      using(var bytes=new MemoryStream(StudioMedia.Frame(snapshot.RecordingPath(target),cutInput,Math.Min(1280,draft.SourceSize.Width),token)))
      using(var bitmap=new D.Bitmap(bytes))return UI.Image(bitmap);
     });
     if(version==renderVersion&&!playing&&!recordingWorkSuspended){
      preview.Source=frame;displayedPreviewVersion=version;overlayGuides.Children.Clear();DrawCropMonitor(draft);
     }
     continue;
    }
    var result=await Task.Run(()=>{
     // Keep the native source pixels for paused inspection and zoomed text.
     if(snapshot.Cuts[i].Black||snapshot.Cuts[i].OverlayVideoOrigin!=null){using(var black=new D.Bitmap(2,2))return Compose(black,snapshot,time,size,token:token);}
     string path=snapshot.RecordingPath(snapshot.Cuts[i]);double limit=snapshot.CutSourceLimit(snapshot.Cuts[i]);if(snapshot.Cuts[i].UsesCover||snapshot.ScopedCrop(snapshot.Cuts[i])!=null||cachedFrame==null||cachedSource!=path||Math.Abs(cachedTime-source)>.015){cachedFrame=StudioMedia.Frame(path,Math.Min(source,Math.Max(0,limit-.03)),snapshot.Width,token,height:snapshot.Cuts[i].SourcePath==null&&snapshot.ScopedCrop(snapshot.Cuts[i])==null?0:snapshot.Height,crop:snapshot.ScopedCrop(snapshot.Cuts[i]),cover:snapshot.Cuts[i].UsesCover?(snapshot.Cuts[i].MacSegmentCanvasStyle??snapshot.Style):null);cachedSource=snapshot.ScopedCrop(snapshot.Cuts[i])==null&&!snapshot.Cuts[i].UsesCover?path:null;cachedTime=source;}
     token.ThrowIfCancellationRequested();using(var stream=new MemoryStream(cachedFrame))using(var frame=new D.Bitmap(stream))return Compose(frame,snapshot,time,size,token:token);
    });token.ThrowIfCancellationRequested();if(version==renderVersion&&!playing&&!recordingWorkSuspended){preview.Source=result;displayedPreviewVersion=version;DrawCropMonitor(null);if(visibleHover.HasValue)overlayGuides.Children.Clear();else DrawEffectGuides();}
   }while(version!=renderVersion&&!playing&&!closing&&!recordingWorkSuspended);}catch(OperationCanceledException){}catch(Exception ex){Status("预览暂不可用："+ex.Message);}finally{rendering=false;if(previewWork==work)previewWork=null;work.Dispose();}}
  static BitmapSource Compose(D.Bitmap frame,EditDocument doc,double time,D.Size size,MotionEvaluator evaluator=null,D.Image loadedWallpaper=null,StudioRenderer.SceneCache cache=null,CancellationToken token=default(CancellationToken)){int w=size.Width,h=size.Height;using(var own=evaluator==null?new MotionEvaluator(doc):null)using(var canvas=new D.Bitmap(w,h,Imaging.PixelFormat.Format32bppArgb))using(var g=D.Graphics.FromImage(canvas))using(var wallpaper=loadedWallpaper==null&&doc.Style.Background=="image"&&File.Exists(doc.Style.ImagePath)?D.Image.FromFile(doc.Style.ImagePath):null){g.InterpolationMode=D.Drawing2D.InterpolationMode.HighQualityBicubic;g.SmoothingMode=D.Drawing2D.SmoothingMode.AntiAlias;if(cache==null)StudioRenderer.Draw(g,frame,doc,evaluator??own,time,w,h,loadedWallpaper??wallpaper,canvas,token);else cache.Render(g,frame,doc,evaluator??own,time,w,h,loadedWallpaper??wallpaper,canvas);return UI.Image(canvas);}}
  async void Play(double? stopAt=null,double? returnTo=null){if(Doc==null||playing||recordingWorkSuspended||ActiveRecordingCrop!=null)return;ClearTimelineHover(false);if(!stopAt.HasValue&&position>=Doc.Length-.05)position=0;playing=true;ClearStaleMotionInspection();playbackJobs++;overlayGuides.Children.Clear();Find<Button>("Play").Content=UI.Icon("pause",16);var tokenSource=new CancellationTokenSource();playback=tokenSource;var token=tokenSource.Token;
   MediaPlayer mixPlayer=null;string mixFile=null;
   try{var doc=EditDocument.Deserialize(Doc.Serialize());var size=PreviewSize(doc);int playbackFps=Math.Min(90,Math.Max(1,(int)Math.Round(doc.FrameRate)));double start=position,limit=stopAt??doc.Length;
    if(ProjectAudio.HasMix(doc)){
     mixFile=Path.Combine(Path.GetTempPath(),"DogSC-playback-"+Guid.NewGuid().ToString("N")+".m4a");
     await Task.Run(()=>ProjectAudio.Render(doc,mixFile,token),token);
     token.ThrowIfCancellationRequested();
     mixPlayer=new MediaPlayer();
     mixedPlayback=mixPlayer;
     await OpenPlaybackMix(mixPlayer,mixFile,token);
    }
    await Task.Run(()=>{
    int first;double src=doc.SourceTime(start,out first);double offset=doc.Cuts.Take(first).Sum(c=>c.Length);
    using(var evaluator=new MotionEvaluator(doc))using(var wallpaper=doc.Style.Background=="image"&&File.Exists(doc.Style.ImagePath)?D.Image.FromFile(doc.Style.ImagePath):null)using(var cache=new StudioRenderer.SceneCache(doc,size.Width,size.Height,wallpaper,playbackFps,token)){
    for(int i=first;i<doc.Cuts.Count&&limit>Math.Max(offset,start);i++){token.ThrowIfCancellationRequested();var cut=doc.Cuts[i];double from=i==first?src:cut.Start,time=i==first?start:offset;
     double zoom=doc.Zooms.Count>0?doc.Zooms.Max(z=>z.Scale):1;int dw=Math.Min(doc.Width,(int)Math.Ceiling(size.Width*Math.Max(1,zoom*doc.Style.Scale)));dw=Math.Max(2,dw-dw%2);int dh=Math.Max(2,(int)Math.Round((double)dw*doc.Height/doc.Width/2)*2);
     string decode=cut.Black||cut.OverlayVideoOrigin!=null
      ? "-f lavfi -i color=c=black:s="+dw+"x"+dh+":r="+playbackFps+":d="+Media.N((cut.End-from)/cut.Speed)
      : "-ss "+Media.N(from)+" -t "+Media.N(cut.End-from)+" -i "+Media.Q(doc.RecordingPath(cut))+" -an -vf setpts=(PTS-STARTPTS)/"+Media.N(cut.Speed)+",fps="+playbackFps+","+(cut.SourcePath==null&&doc.ScopedCrop(cut)==null&&!cut.UsesCover?"scale="+dw+":"+dh+":flags=lanczos":StudioMedia.NormalizeCutVideo(doc,cut,dw,dh));
     using(var p=Media.Start("ffmpeg","-v error "+decode+" -pix_fmt bgra -f rawvideo pipe:1",true))using(token.Register(()=>{try{p.Kill();}catch{}}))using(var frame=new D.Bitmap(dw,dh,Imaging.PixelFormat.Format32bppArgb)){
      var errors=p.StandardError.ReadToEndAsync();var bytes=new byte[dw*dh*4];int n=0;var clock=new Stopwatch();double segmentEnd=Math.Min(limit,offset+cut.Length);double remaining=segmentEnd-time;
      while(true){token.ThrowIfCancellationRequested();int filled=0,count;while(filled<bytes.Length&&(count=p.StandardOutput.BaseStream.Read(bytes,filled,bytes.Length-filled))>0)filled+=count;if(filled==0)break;if(filled!=bytes.Length)throw new Exception("预览帧不完整。");
       if(!clock.IsRunning){Window.Dispatcher.Invoke(new Action(()=>{if(!token.IsCancellationRequested){if(mixPlayer!=null){mixPlayer.Position=TimeSpan.FromSeconds(time);mixPlayer.Play();}
        else if(cut.Black)audio.Pause();else{audio.Position=TimeSpan.FromSeconds(from);audio.SpeedRatio=cut.Speed;audio.Volume=doc.Style.RecordingGain;audio.Play();}}}));clock.Start();}
       double elapsed=clock.Elapsed.TotalSeconds;if(elapsed>=remaining)break;if((n+1.0)/playbackFps<elapsed){n++;continue;}
       var data=frame.LockBits(new D.Rectangle(0,0,dw,dh),Imaging.ImageLockMode.WriteOnly,Imaging.PixelFormat.Format32bppArgb);try{Marshal.Copy(bytes,0,data.Scan0,bytes.Length);}finally{frame.UnlockBits(data);}
       double t=time+n/(double)playbackFps;if(t>=segmentEnd)break;var image=Compose(frame,doc,t,size,evaluator,wallpaper,cache);if(playbackTestDelay>0&&token.WaitHandle.WaitOne(playbackTestDelay))token.ThrowIfCancellationRequested();int wait=(int)(n*1000.0/playbackFps-clock.Elapsed.TotalMilliseconds);if(wait>0&&token.WaitHandle.WaitOne(wait))token.ThrowIfCancellationRequested();
       double now=Math.Min(segmentEnd,time+clock.Elapsed.TotalSeconds);Window.Dispatcher.Invoke(new Action(()=>{if(!token.IsCancellationRequested){position=now;preview.Source=image;Update();DrawPlayhead();}}));n++;
      }try{if(!p.HasExited)p.Kill();p.WaitForExit();}catch{}if(clock.IsRunning){int wait=(int)((remaining-clock.Elapsed.TotalSeconds)*1000);if(wait>0&&token.WaitHandle.WaitOne(wait))token.ThrowIfCancellationRequested();double end=Math.Min(doc.Length-.001,segmentEnd);Window.Dispatcher.Invoke(new Action(()=>{if(!token.IsCancellationRequested){position=end;Update();DrawPlayhead();}}));}
     }offset+=cut.Length;
    }}
   });}catch(OperationCanceledException){}catch(Exception ex){if(!token.IsCancellationRequested)Status("播放失败："+ex.Message);}finally{
    if(mixPlayer!=null){mixPlayer.Close();if(mixedPlayback==mixPlayer)mixedPlayback=null;}
    if(mixFile!=null&&File.Exists(mixFile))try{File.Delete(mixFile);}catch(IOException){}
    playbackJobs--;if(playback==tokenSource){playback=null;playing=false;audio.Pause();Find<Button>("Play").Content=UI.Icon("play",16);if(returnTo.HasValue)Seek(returnTo.Value);else RefreshPreview();}tokenSource.Dispose();}
  }
  static async Task OpenPlaybackMix(MediaPlayer player,string file,CancellationToken token) {
   var ready=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
   EventHandler opened=(s,e)=>ready.TrySetResult(true);
   EventHandler<ExceptionEventArgs> failed=(s,e)=>ready.TrySetException(e.ErrorException);
   player.MediaOpened+=opened;player.MediaFailed+=failed;
   try {
    player.Open(new Uri(file));
    if(await Task.WhenAny(ready.Task,Task.Delay(10000,token))!=ready.Task){
     token.ThrowIfCancellationRequested();
     throw new IOException("无法打开预览混音。");
    }
    await ready.Task;
   } finally {player.MediaOpened-=opened;player.MediaFailed-=failed;}
  }
  double TimelineWidth {get {return Math.Max(600,Find<ScrollViewer>("TimelineScroll").ActualWidth-8)*timelineZoom;}}
  Line playhead;Ellipse head;
  void DrawPlayhead(){if(playhead==null||Doc==null)return;double x=position/Doc.Length*TimelineWidth;playhead.X1=playhead.X2=x;Canvas.SetLeft(head,x-3);PaintTimelineOverviewPosition();}
  static Zoom FitDraggedZoom(EditDocument doc,double start,double end){
   const double minimum=.08;
   double requested=Math.Max(minimum,Math.Abs(end-start));
   double from=EditDocument.Clamp(Math.Min(start,end),0,doc.Length);
   var clips=doc.Zooms.Where(z=>z.Target=="recording"&&MotionEvaluator.ZoomEnabled(doc,z)).ToArray();
   var previous=clips.Where(z=>z.Start<=from).OrderBy(z=>z.Start).LastOrDefault();
   double lower=previous==null?0:previous.End;
   double upper=clips.Where(z=>z.Start>from).Select(z=>z.Start).DefaultIfEmpty(doc.Length).Min();
   if(upper-lower<minimum-1e-4)return null;
   if(previous!=null&&from<lower+(previous.ExitDuration??previous.Transition))from=lower;
   from=Math.Max(lower,Math.Min(from,upper-requested));
   double to=Math.Min(upper,from+requested);
   return new Zoom{Start=from,End=to,Scale=doc.Style.ZoomScale,Easing=doc.Style.ZoomEasing,
    Transition=doc.Style.ZoomTransition,ReturnAfterEnd=true,ExitDuration=Math.Min(doc.Style.ZoomTransition,upper-to)};
  }

  Func<ModifierKeys> motionLaneTestModifiers;
  void DrawMotionCreationLane<T>(double px,double top,Func<EditDocument,double,double,T> fitRange,
   Func<T,CutRange> range,Action<T> add,bool motionLane=false) where T:class{
   var lane=new Border{Width=TimelineWidth,Height=36,Background=Brushes.Transparent,Tag=motionLane?"MotionCreationLane":null,Name=typeof(T)==typeof(ScreenMotionClip)?"ScreenMotionCreationLane":typeof(T)==typeof(CameraMove)?"CameraMotionCreationLane":"ZoomCreationLane"};
   Canvas.SetTop(lane,top);timeline.Children.Add(lane);
   var indicator=new Border{Height=32,CornerRadius=new CornerRadius(6),BorderThickness=new Thickness(1),
    BorderBrush=UI.Brush("#AE8F5C"),Background=UI.Brush("#38AE8F5C"),IsHitTestVisible=false};
   double dragThreshold=motionLane?4:SystemParameters.MinimumHorizontalDragDistance;
   bool captured=false,clearSelection=false;
   double start=0;
   EditDocument document=null;
   long revision=0;
   Action clear=()=>{
    captured=false;cancelPrimaryDrag=null;timeline.Children.Remove(indicator);
    if(lane.IsMouseCaptured)lane.ReleaseMouseCapture();
   };
   lane.MouseLeftButtonDown+=(s,e)=>{
    var modifiers=motionLane&&motionLaneTestModifiers!=null?motionLaneTestModifiers():Keyboard.Modifiers;
    if((motionLane?(modifiers&ModifierKeys.Alt)!=0:modifiers!=ModifierKeys.None)||mcpExporting||Mouse.Captured!=null)return;
    clearSelection=motionLane&&(SelectedTimelineEffect()!=null||CurrentPrimarySelection().Any()||primaryClipboardExtras.Count>0);
    start=VisualDragPointer(e).X/px;document=Doc;revision=mcpRevision;
    if(!lane.CaptureMouse())return;
    captured=true;cancelPrimaryDrag=clear;e.Handled=true;
   };
   lane.MouseMove+=(s,e)=>{
    if(!captured)return;
    double end=VisualDragPointer(e).X/px;
    var fit=Math.Abs(end-start)*px>=dragThreshold?fitRange(document,start,end):null;
    indicator.Visibility=fit==null?Visibility.Collapsed:Visibility.Visible;
    if(fit==null)return;
    if(!timeline.Children.Contains(indicator))timeline.Children.Add(indicator);
    var span=range(fit);
    Canvas.SetLeft(indicator,span.Start*px);Canvas.SetTop(indicator,top+2);indicator.Width=(span.End-span.Start)*px;
   };
   lane.MouseLeftButtonUp+=(s,e)=>{
    if(!captured)return;
    double end=VisualDragPointer(e).X/px;
    clear();e.Handled=true;
    if(Doc!=document||mcpRevision!=revision||mcpExporting)return;
    bool dragged=Math.Abs(end-start)*px>=dragThreshold;
    if(motionLane&&clearSelection){
     primaryClipboardExtras.Clear();selectedCameraMoveId=null;
     ShowProgramInspector();
     if(!dragged)return;
    }
    if(!motionLane&&!dragged&&SelectedTimelineEffect()!=null){
     ShowProgramInspector();Seek(start);return;
    }
    var fit=fitRange(Doc,start,dragged?end:start+3);
    if(fit!=null)add(fit);
   };
   lane.LostMouseCapture+=(s,e)=>{if(captured)clear();};
  }

  static bool CanRestorePrimarySource(EditDocument doc,Cut clip){
   return !clip.Black&&clip.StillImagePath==null&&!clip.MacInsertedMedia&&clip.OverlayVideoOrigin==null&&
    !doc.MotionClips.Any(m=>m.MainId==clip.Id);
  }

  static string PrimaryJunctionAction(EditDocument doc,int rightIndex){
   int count=doc.Cuts.Count;
   if(count==0||rightIndex<0||rightIndex>count)return null;
   if(rightIndex==0||rightIndex==count){
    var edge=doc.Cuts[rightIndex==0?0:count-1];
    double missing=rightIndex==0?edge.Start:edge.SourceLimit(doc.Duration)-edge.End;
    return missing>1e-6&&CanRestorePrimarySource(doc,edge)?"restore":null;
   }
   var left=doc.Cuts[rightIndex-1];var right=doc.Cuts[rightIndex];
   var leftMotion=doc.MotionClips.SingleOrDefault(m=>m.MainId==left.Id);
   var rightMotion=doc.MotionClips.SingleOrDefault(m=>m.MainId==right.Id);
   if(left.StillImagePath!=null||right.StillImagePath!=null||left.Black&&leftMotion==null||right.Black&&rightMotion==null||
    left.RecordingAssetId!=right.RecordingAssetId||
    !String.Equals(left.SourcePath??doc.Source,right.SourcePath??doc.Source,StringComparison.OrdinalIgnoreCase))return null;
   double gap=right.Start-left.End;
   if(gap>1e-6&&CanRestorePrimarySource(doc,left)&&CanRestorePrimarySource(doc,right))
    return "restore";
   if(Math.Abs(gap)>1e-6||Math.Abs(left.Speed-right.Speed)>1e-6)return null;
   if(!MatchingPrimaryMotion(doc,leftMotion,rightMotion))return null;
   var leftSettings=left.CopyRange(0,1);var rightSettings=right.CopyRange(0,1);
   leftSettings.Id=rightSettings.Id=left.Id;rightSettings.Speed=leftSettings.Speed;
   var json=EditDocument.Serializer();
   return String.Equals(json.Serialize(leftSettings),json.Serialize(rightSettings),StringComparison.Ordinal)?"merge":null;
  }

  static bool MatchingPrimaryMotion(EditDocument doc,HtmlMotionClip left,HtmlMotionClip right){
   if(left==null||right==null)return left==right;
   var json=EditDocument.Serializer();
   var leftMotion=Map(json.DeserializeObject(json.Serialize(left)));
   var rightMotion=Map(json.DeserializeObject(json.Serialize(right)));
   foreach(string key in new[]{"Id","MainId","AudioId","Start","Duration","SourceStart"}){
    leftMotion.Remove(key);rightMotion.Remove(key);
   }
   if(!String.Equals(json.Serialize(leftMotion),json.Serialize(rightMotion),StringComparison.Ordinal))return false;
   var leftAudio=doc.AudioClips.FirstOrDefault(a=>a.Id==left.AudioId);
   var rightAudio=doc.AudioClips.FirstOrDefault(a=>a.Id==right.AudioId);
   if(leftAudio==null||rightAudio==null)return leftAudio==rightAudio;
   var audio=rightAudio.Copy();
   audio.Id=leftAudio.Id;audio.Start=leftAudio.Start;audio.Duration=leftAudio.Duration;audio.SourceStart=leftAudio.SourceStart;
   return String.Equals(json.Serialize(leftAudio),json.Serialize(audio),StringComparison.Ordinal);
  }

  bool ApplyPrimaryJunction(int rightIndex){
   string action=PrimaryJunctionAction(Doc,rightIndex);
   if(action==null)return false;
   double at=Doc.Cuts.Take(rightIndex).Sum(c=>c.Length);
   string selected=null;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var left=rightIndex==0?null:draft.Cuts[rightIndex-1];
    var right=rightIndex==draft.Cuts.Count?null:draft.Cuts[rightIndex];
    if(action=="merge"){
     left.End=right.End;draft.Cuts.RemoveAt(rightIndex);selected=left.Id;
     var rightMotion=draft.MotionClips.SingleOrDefault(m=>m.MainId==right.Id);
     if(rightMotion!=null){
      draft.MotionClips.Remove(rightMotion);
      if(!draft.MotionClips.Any(m=>m.AudioId==rightMotion.AudioId))
       draft.AudioClips.RemoveAll(a=>a.Id==rightMotion.AudioId);
     }
     return;
    }
    var source=left??right;
    double start=left==null?0:left.End;
    double end=right==null?source.SourceLimit(draft.Duration):right.Start;
    var restored=source.CopyRange(start,end);
    restored.Speed=1;restored.DetachedPrimaryAudio=null;restored.OriginalDetachedPrimaryAudio=null;
    restored.ReattachedPrimaryAudio=null;
    InsertMainCut(draft,at,restored);
    selected=restored.Id;
   });
   SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==selected),ModifierKeys.None,at);
   return true;
  }

  void DrawPrimaryJunction(int rightIndex,double x){
   string action=PrimaryJunctionAction(Doc,rightIndex);
   if(action==null)return;
   string label=action=="merge"?AgentUi("Merge adjacent clips","合并相邻片段"):AgentUi("Restore removed source","还原剪掉的片段");
   var button=new Button{Content=action=="merge"?"↔":"＋",ToolTip=label,Width=18,Height=18,Opacity=.6,Padding=new Thickness(0)};
   System.Windows.Automation.AutomationProperties.SetName(button,label);
   button.Click+=(s,e)=>{try{ApplyPrimaryJunction(rightIndex);}catch(Exception ex){Status(ex.Message);}};
   Canvas.SetLeft(button,Math.Max(0,Math.Min(TimelineWidth-18,x-9)));Canvas.SetTop(button,89);timeline.Children.Add(button);
  }

  void DrawTimeline(){if(timeline==null)return;if(Doc!=null)UpdateLabelColumn();timeline.Children.Clear();timelineRuler=null;timelineFilmstrips.Clear();timelineWaves.Clear();projectMediaDropTop=-1;double width=TimelineWidth;timeline.Width=width;if(Doc==null){DrawTimelineOverview();return;}double px=width/Math.Max(.001,Doc.Length);
   timelineRuler=new Canvas{IsHitTestVisible=false};
   timeline.Children.Add(timelineRuler);
   foreach(double mark in Doc.TimelineMarkers()){
    var pin=new Polygon {Points=new PointCollection {new Point(0,0),new Point(12,0),new Point(6,9)},
     Fill=UI.Brush(dark?"#FFC96F":"#975307"),ToolTip="录制标记 · "+UI.Time(mark),Cursor=Cursors.Hand};
    Canvas.SetLeft(pin,Math.Max(0,mark*px-6));
    Canvas.SetTop(pin,23);
    pin.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;Seek(mark);};
    timeline.Children.Add(pin);
   }
   var selectedMain=new HashSet<string>(CurrentPrimarySelection(),StringComparer.Ordinal);
   double offset=0;for(int i=0;i<Doc.Cuts.Count;i++){int index=i;var cut=Doc.Cuts[i];double start=offset;bool highlighted=selectedMain.Contains(cut.Id);var box=new Border {Width=Math.Max(4,cut.Length*px-3),Height=60,CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(highlighted?2:1),BorderBrush=UI.Brush(highlighted?"#667870":"#D2D7D8"),Background=UI.Brush("#D8DEDB"),ClipToBounds=true};var film=new Canvas {ClipToBounds=true};box.Child=film;
    if(cut.StillImagePath!=null){box.Background=UI.Brush("#080808");film.Children.Add(UI.Text(cut.StillImageName??"Image",12,"#DADADA"));}
    else if(cut.Black){
     box.Background=UI.Brush("#080808");
     if(RecordingWaveParts(Doc,cut).Any())PaintFilm(film,box,cut,px,start);
     else film.Children.Add(UI.Text(EditorLanguage.T("黑场"),12,"#DADADA"));
    }
    else PaintFilm(film,box,cut,px,start);
    var label=new Border {Background=UI.Brush("#AA343A3D"),CornerRadius=new CornerRadius(4),Padding=new Thickness(5,2,5,2),Child=UI.Text(UI.Time(cut.Length),10,"#FFFFFF")};Canvas.SetLeft(label,Math.Max(0,box.Width-66));Canvas.SetTop(label,5);film.Children.Add(label);Canvas.SetLeft(box,start*px);Canvas.SetTop(box,34);timeline.Children.Add(box);
    BindPrimaryDrag(box,index,px);
    BindTimelineClipboardMenu(box,cut.Id);
    if(selectedCut==i){AddPrimarySourceHandle(cut,start*px,px,true);AddPrimarySourceHandle(cut,(start+cut.Length)*px-5,px,false);}
    offset+=cut.Length;
   }
   double junction=0;
   DrawPrimaryJunction(0,0);
   for(int i=1;i<=Doc.Cuts.Count;i++){
    junction+=Doc.Cuts[i-1].Length;
    DrawPrimaryJunction(i,junction*px);
   }
   if(timelineZoomTrackVisible){
   DrawMotionCreationLane<Zoom>(px,108,FitDraggedZoom,z=>new CutRange(z.Start,z.End),AddManualZoom);
   for(int i=0;i<Doc.Zooms.Count;i++){int index=i;var z=Doc.Zooms[i];var b=new Border {Width=Math.Max(4,(z.End-z.Start)*px),Height=32,CornerRadius=new CornerRadius(7),Background=UI.Brush(dark?(z.Automatic?"#665641":"#594832"):(z.Automatic?"#E7D7B9":"#D9C7A6")),BorderThickness=new Thickness(selectedZoom==i?2:1),BorderBrush=UI.Brush(selectedZoom==i?"#AE8F5C":"#D9C7A6"),Child=new TextBlock {Text="缩放 "+z.Scale.ToString("0.0")+"× · "+(z.Automatic?"自动":"手动"),FontSize=10,Foreground=UI.Brush(dark?"#F3EADF":"#5D5140"),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis}};Canvas.SetLeft(b,z.Start*px);Canvas.SetTop(b,110);timeline.Children.Add(b);BindPrimaryClipboardExtra(b,z.Id);if(z.Automatic)b.MouseLeftButtonDown+=(s,e)=>{SelectZoomFromTimeline(z,z.Start+e.GetPosition(b).X/px);e.Handled=true;};else BindZoomMove(b,z,px);if(selectedZoom==i){if(z.Automatic){AddHandle(z.Start*px,110,32,d=>SetDirectZoomBounds(Doc,z,EditDocument.Clamp(z.Start+d,0,z.End-.1),z.End),selectedZoom==i);AddHandle(z.End*px-5,110,32,d=>SetDirectZoomBounds(Doc,z,z.Start,EditDocument.Clamp(z.End+d,z.Start+.1,Doc.Length)),selectedZoom==i);}else{AddManualZoomResize(b,z,px,true);AddManualZoomResize(b,z,px,false);}}}
   }
   AddEffectTracks(px);DrawProjectMediaDropRows();DrawVideoTracks(px);DrawCameraMoves(px);DrawCameraSyncTrack(px);DrawAudioTracks(px);DrawMotionTracks(px);DrawSubtitleTrack(px);foreach(var gridLine in timeline.Children.OfType<Line>())gridLine.Y2=timeline.Height-8;playhead=new Line {X1=0,X2=0,Y1=20,Y2=timeline.Height-9,Stroke=UI.Brush(dark?"#F3F5F4":"#34393B"),StrokeThickness=1.2,IsHitTestVisible=false};head=new Ellipse {Width=6,Height=6,Fill=playhead.Stroke,IsHitTestVisible=false};Canvas.SetTop(head,19);timeline.Children.Add(playhead);timeline.Children.Add(head);
   timelineHoverLine=new Line{Y1=18,Y2=timeline.Height-9,Stroke=UI.Brush("#70A694"),StrokeThickness=1,IsHitTestVisible=false};
   timeline.Children.Add(timelineHoverLine);PaintTimelineHoverLine();
   cutToolGuide=new Line{Y1=RecordingLaneTop,Y2=timeline.Height-8,
    Stroke=UI.Brush("#70A694"),StrokeThickness=1,IsHitTestVisible=false};
   timeline.Children.Add(cutToolGuide);PaintCutToolGuide();
   RefreshTimelineViewport();DrawTimelineOverview();DrawPlayhead();timeline.MouseLeftButtonDown-=TimelineSeek;timeline.MouseLeftButtonDown+=TimelineSeek;
  }
  Canvas timelineOverview;System.Windows.Shapes.Rectangle overviewViewport;Line overviewHead;
  bool overviewCaptured,overviewDragged;double overviewStartX,overviewBias;
  void InitializeTimelineOverview(){
   timelineOverview=Find<Canvas>("TimelineOverview");
   timelineOverview.SizeChanged+=(s,e)=>DrawTimelineOverview();
   timelineOverview.MouseLeftButtonDown+=(s,e)=>{
    if(Doc==null||timelineOverview.ActualWidth<=1)return;
    overviewStartX=e.GetPosition(timelineOverview).X;overviewDragged=false;
    double left=overviewViewport==null?0:Canvas.GetLeft(overviewViewport),width=overviewViewport==null?0:overviewViewport.Width;
    overviewBias=overviewStartX>=left&&overviewStartX<=left+width?overviewStartX-left:width/2;
    overviewCaptured=timelineOverview.CaptureMouse();e.Handled=overviewCaptured;
   };
   timelineOverview.MouseMove+=(s,e)=>{
    if(!overviewCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
    double x=e.GetPosition(timelineOverview).X;
    if(Math.Abs(x-overviewStartX)>3)overviewDragged=true;
    if(overviewDragged)ScrollOverviewAt(x-overviewBias);
   };
   timelineOverview.MouseLeftButtonUp+=(s,e)=>{
    if(!overviewCaptured)return;
    double x=e.GetPosition(timelineOverview).X;
    overviewCaptured=false;timelineOverview.ReleaseMouseCapture();e.Handled=true;
    if(!overviewDragged&&Doc!=null){
     ScrollOverviewAt(x-(overviewViewport==null?0:overviewViewport.Width/2));
     Seek(EditDocument.Clamp(x/Math.Max(1,timelineOverview.ActualWidth),0,1)*Doc.Length);
    }
   };
   timelineOverview.LostMouseCapture+=(s,e)=>overviewCaptured=false;
  }
  internal static double OverviewScrollOffset(double miniatureX,double miniatureWidth,double fullWidth,double viewportWidth){
   return EditDocument.Clamp(miniatureX/Math.Max(1,miniatureWidth)*fullWidth,0,Math.Max(0,fullWidth-viewportWidth));
  }
  void ScrollOverviewAt(double x){
   var scroll=Find<ScrollViewer>("TimelineScroll");
   scroll.ScrollToHorizontalOffset(OverviewScrollOffset(x,timelineOverview.ActualWidth,TimelineWidth,scroll.ViewportWidth));
  }
  void DrawTimelineOverview(){
   if(timelineOverview==null)return;
   Find<Border>("TimelineOverviewShell").Visibility=Doc==null?Visibility.Collapsed:Visibility.Visible;
   timelineOverview.ToolTip=AgentUi("Drag to pan the timeline; click to jump the playhead.","拖动总览移动可视范围；单击定位播放头。");
   timelineOverview.Children.Clear();overviewViewport=null;overviewHead=null;
   if(Doc==null||Doc.Length<=0||timelineOverview.ActualWidth<=1)return;
   double width=timelineOverview.ActualWidth,offset=0;
   if(Doc.Cuts.Count<=200){
    foreach(var c in Doc.Cuts){
     var span=new System.Windows.Shapes.Rectangle{Height=5,Width=Math.Max(1,c.Length/Doc.Length*width-1),
      Fill=UI.Brush(c.Black?"#555A60":"#9CB2A8"),IsHitTestVisible=false};
     Canvas.SetLeft(span,offset/Doc.Length*width);Canvas.SetTop(span,4);
     timelineOverview.Children.Add(span);offset+=c.Length;
    }
   }
   overviewViewport=new System.Windows.Shapes.Rectangle{Height=11,StrokeThickness=1,
    Stroke=UI.Brush("#6E9A8C"),Fill=UI.Brush("#245CA98F"),IsHitTestVisible=false};
   overviewHead=new Line{Y1=1,Y2=12,Stroke=UI.Brush("#43675B"),StrokeThickness=1.2,IsHitTestVisible=false};
   timelineOverview.Children.Add(overviewViewport);timelineOverview.Children.Add(overviewHead);
   PaintTimelineOverviewPosition();
  }
  void PaintTimelineOverviewPosition(){
   if(timelineOverview==null||overviewViewport==null||overviewHead==null||Doc==null||Doc.Length<=0)return;
   var scroll=Find<ScrollViewer>("TimelineScroll");
   double full=Math.Max(1,TimelineWidth),width=timelineOverview.ActualWidth;
   double viewport=scroll.ViewportWidth>0?scroll.ViewportWidth:scroll.ActualWidth;
   overviewViewport.Width=Math.Max(1,Math.Min(width,viewport/full*width));
   Canvas.SetLeft(overviewViewport,EditDocument.Clamp(scroll.HorizontalOffset/full*width,0,Math.Max(0,width-overviewViewport.Width)));
   Canvas.SetTop(overviewViewport,1);
   overviewHead.X1=overviewHead.X2=EditDocument.Clamp(position/Doc.Length,0,1)*width;
  }
  int timelineZoomRevision;
  internal static double AnchoredTimelineOffset(double oldWidth,double newWidth,double viewport,double offset,double pointer){
   double cursor=EditDocument.Clamp(pointer,0,Math.Max(0,viewport));
   double ratio=EditDocument.Clamp((offset+cursor)/Math.Max(1,oldWidth),0,1);
   return EditDocument.Clamp(ratio*newWidth-cursor,0,Math.Max(0,newWidth-viewport));
  }
  void TimelineZoomWheel(object sender,MouseWheelEventArgs e){
   if(Doc==null||Keyboard.Modifiers!=ModifierKeys.Control||e.Delta==0||Mouse.Captured!=null)return;
   var scroll=(ScrollViewer)sender;
   e.Handled=true;
   ZoomTimelineTo(timelineZoom*Math.Pow(1.24,e.Delta/120d),e.GetPosition(timeline).X-scroll.HorizontalOffset);
  }
  internal static double HoverSampleAt(double x,double width,double length,int fps){
   double safe=EditDocument.Clamp(x/Math.Max(1,width)*length,0,Math.Max(0,length-.001));
   return Math.Floor(safe*Math.Max(1,fps))/Math.Max(1,fps);
  }
  void TimelineHoverMove(object sender,MouseEventArgs e){
   if(Doc==null||playing||recordingWorkSuspended||!Window.IsVisible||Mouse.Captured!=null||
      e.LeftButton!=MouseButtonState.Released||e.RightButton!=MouseButtonState.Released){ClearTimelineHover(true);return;}
   var at=VisualDragPointer(e);
   if(timelineCutTool&&at.Y>=RecordingLaneTop&&at.Y<timeline.Height&&at.X>=0&&at.X<=TimelineWidth){
    if(visibleHover.HasValue||requestedHover.HasValue)ClearTimelineHover(true);
    cutToolHoverTime=at.X/TimelineWidth*Doc.Length;PaintCutToolGuide();
    return;
   }
   if(at.Y>32||at.Y<0){ClearTimelineHover(true);return;}
   ClearCutToolHover();
   double sample=HoverSampleAt(at.X,TimelineWidth,Doc.Length,Doc.EffectiveExportFrameRate);
   if(requestedHover==sample)return;
   requestedHover=sample;
   if(timelineHoverTimer!=null&&!timelineHoverTimer.IsEnabled)timelineHoverTimer.Start();
  }
  void ClearTimelineHover(bool repaint){
   ClearCutToolHover();
   bool shown=visibleHover.HasValue;
   requestedHover=visibleHover=null;
   if(timelineHoverTimer!=null)timelineHoverTimer.Stop();
   PaintTimelineHoverLine();
   if(shown&&repaint&&Doc!=null&&!playing&&!closing)RefreshPreview();
  }
  void ClearCutToolHover(){
   cutToolHoverTime=null;
   PaintCutToolGuide();
  }
  void PaintCutToolGuide(){
   if(cutToolGuide==null)return;
   bool shown=timelineCutTool&&cutToolHoverTime.HasValue&&Doc!=null&&Doc.Length>0;
   cutToolGuide.Visibility=shown?Visibility.Visible:Visibility.Collapsed;
   if(shown)cutToolGuide.X1=cutToolGuide.X2=cutToolHoverTime.Value/Doc.Length*TimelineWidth;
  }
  void PaintTimelineHoverLine(){
   if(timelineHoverLine==null)return;
   if(!visibleHover.HasValue||Doc==null||Doc.Length<=0){timelineHoverLine.Visibility=Visibility.Collapsed;return;}
   double x=visibleHover.Value/Doc.Length*TimelineWidth;
   timelineHoverLine.X1=timelineHoverLine.X2=x;timelineHoverLine.Visibility=Visibility.Visible;
  }
  void TimelineSeek(object s,MouseButtonEventArgs e){if(Doc==null)return;Seek(e.GetPosition(timeline).X/TimelineWidth*Doc.Length);e.Handled=true;}
  void AddPrimarySourceHandle(Cut cut,double x,double px,bool leading){
   var thumb=new System.Windows.Controls.Primitives.Thumb{Width=6,Height=60,Cursor=Cursors.SizeWE,Focusable=false,
    Background=UI.Brush("#B1A18A"),ToolTip=leading?AgentUi("Trim start","裁剪片头"):AgentUi("Trim end","裁剪片尾")};
   Canvas.SetLeft(thumb,x);Canvas.SetTop(thumb,34);timeline.Children.Add(thumb);
   double down=0,from=cut.Start,to=cut.End;
   string revision=null;Line guide=null;
   Action clear=()=>{if(guide!=null){timeline.Children.Remove(guide);guide=null;}};
   thumb.DragStarted+=(s,e)=>{
    if(Doc==null||!Doc.Cuts.Contains(cut))return;
    down=Mouse.GetPosition(timeline).X;revision=ParityRevision;from=cut.Start;to=cut.End;
   };
   thumb.DragDelta+=(s,e)=>{
    if(revision==null||revision!=ParityRevision)return;
    double delta=(Mouse.GetPosition(timeline).X-down)/px;
    if(snap)delta=Math.Round(delta*Doc.FrameRate)/Doc.FrameRate;
    if(leading)from=EditDocument.Clamp(cut.Start+delta*cut.Speed,0,cut.End-.05);
    else to=EditDocument.Clamp(cut.End+delta*cut.Speed,cut.Start+.05,Doc.CutSourceLimit(cut));
    if(guide==null){guide=new Line{Y1=32,Y2=100,Stroke=UI.Brush("#60AD91"),StrokeThickness=2,IsHitTestVisible=false};timeline.Children.Add(guide);}
    guide.X1=guide.X2=x+((leading?from-cut.Start:to-cut.End)/cut.Speed)*px;
   };
   thumb.DragCompleted+=(s,e)=>{
    clear();
    bool accepted=!e.Canceled&&revision!=null&&revision==ParityRevision;
    revision=null;
    if(!accepted||Math.Abs(from-cut.Start)+Math.Abs(to-cut.End)<=1e-8)return;
    try{
     CommitParity(new Dictionary<string,object>(),doc=>ApplyPrimarySourceEdit(doc,doc.Cuts.Single(c=>c.Id==cut.Id),from,to,cut.Speed));
    }catch(ArgumentException err){Status(err.Message);}
   };
  }
  void AddHandle(double x,double y,double h,Action<double> adjust,bool visible){if(!visible)return;var handle=new Border {Width=6,Height=h,Background=UI.Brush("#B1A18A"),Cursor=Cursors.SizeWE};Canvas.SetLeft(handle,x);Canvas.SetTop(handle,y);timeline.Children.Add(handle);double previous=0;bool dragging=false;handle.MouseLeftButtonDown+=(s,e)=>{Checkpoint();previous=e.GetPosition(timeline).X;dragging=true;handle.CaptureMouse();e.Handled=true;};handle.MouseMove+=(s,e)=>{if(!dragging)return;double current=e.GetPosition(timeline).X;double delta=(current-previous)/TimelineWidth*Doc.Length;if(snap)delta=Math.Round(delta*30)/30;adjust(delta);previous=current;Canvas.SetLeft(handle,Math.Max(0,current-3));motion=new MotionEvaluator(Doc);RefreshPreview();};handle.MouseLeftButtonUp+=(s,e)=>{dragging=false;handle.ReleaseMouseCapture();Changed();BuildInspector();e.Handled=true;};}
  internal static string EditorShortcut(Key key,ModifierKeys modifiers){
   if(key==Key.F1&&modifiers==ModifierKeys.None||
    key==Key.OemQuestion&&(modifiers==ModifierKeys.Control||modifiers==ModifierKeys.Shift))return "help";
   if(modifiers==(ModifierKeys.Control|ModifierKeys.Alt)){
    if(key==Key.L)return "media";if(key==Key.I)return "import";return null;
   }
   if(modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){
    if(key==Key.Z)return "redo";if(key==Key.V)return "properties";return null;
   }
   if(modifiers==ModifierKeys.Control)switch(key){
    case Key.O:return "open";case Key.S:return "save";case Key.Z:return "undo";case Key.Y:return "redo";
    case Key.B:return "split";case Key.C:return "copy";case Key.V:return "paste";case Key.E:return "export";
    case Key.K:return "ai";case Key.OemOpenBrackets:return "whole";default:return null;
   }
   if(modifiers==ModifierKeys.Alt&&key==Key.X)return "selectedexport";
   if(modifiers==ModifierKeys.Shift){
    if(key==Key.Left)return "back5";if(key==Key.Right)return "forward5";return null;
   }
   if(modifiers!=ModifierKeys.None)return null;
   switch(key){
    case Key.Space:return "play";case Key.Left:return "back";case Key.Right:return "forward";
    case Key.S:return "split";case Key.Q:return "trimstart";case Key.W:return "trimend";case Key.D:case Key.Delete:return "delete";default:return null;
   }
  }
  static OverlayClip ClipboardSticker(BitmapSource bitmap,double start,double end){
   if(bitmap==null||bitmap.PixelWidth<=0||bitmap.PixelHeight<=0||end<=start)return null;
   double scale=Math.Min(1,4096d/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight));
   if(scale<1)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(scale,scale));
   using(var bytes=new MemoryStream()){
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));encoder.Save(bytes);
    if(bytes.Length>16*1024*1024)throw new ArgumentException("The pasted image is too large.");
    return new OverlayClip{Kind="sticker",Name=AgentUi("Pasted image","粘贴的图片"),ImageData=Convert.ToBase64String(bytes.ToArray()),
     ImageWidth=bitmap.PixelWidth,ImageHeight=bitmap.PixelHeight,Start=start,End=end,X=.5,Y=.5,Width=.38,Corner=18,
     Animation="pop",Curve="swift",Enter=.35,Exit=.22};
   }
  }
  bool TryPasteCanvasSticker(){
   if(Doc==null||Mouse.Captured!=null||!Find<Grid>("Stage").IsMouseOver)return false;
   BitmapSource image;
   try{if(!System.Windows.Clipboard.ContainsImage())return false;image=System.Windows.Clipboard.GetImage();}
   catch(System.Runtime.InteropServices.ExternalException){return false;}
   if(image==null)return false;
   double start=EditDocument.Clamp(position,0,Math.Max(0,Doc.Length-.05)),end=Math.Min(Doc.Length,start+2);
   OverlayClip sticker;
   try{sticker=ClipboardSticker(image,start,end);}catch(ArgumentException e){Status(e.Message);return true;}
   if(sticker==null)return false;
   Checkpoint();Doc.Overlays.Add(sticker);RevealVisualLayers();selectedOverlay=Doc.Overlays.Count-1;selectedCut=selectedZoom=selectedScreen=-1;tab="贴图";
   Changed();BuildRail();BuildInspector();return true;
  }
  static CutRange MainTrimRange(EditDocument doc,double time,bool leading,double? frameInterval=null){
   double offset=0;
   foreach(var cut in doc.Cuts){
    double end=offset+cut.Length;
    if(time>=offset&&time<end){
     double frame=frameInterval??1d/Math.Max(1,doc.EffectiveExportFrameRate);
     double minimum=frameInterval??Math.Max(.05/cut.Speed,frame);
     double keep=leading?end-time:time-offset,remove=leading?time-offset:end-time;
     if(remove<=frame/2||keep<minimum-1e-9)return null;
     return leading?new CutRange(offset,time):new CutRange(time,end);
    }
    offset=end;
   }
   return null;
  }
  static Dictionary<string,object> TimedTrimPatch(double start,double end,double source,double rate,double time,bool leading){
   if(time<=start+.01||time>=end-.01)return null;
   double from=leading?time:start,to=leading?end:time;
   return new Dictionary<string,object>{
    {"timing",new Dictionary<string,object>{{"start",from},{"duration",to-from}}},
    {"sourceStart",source+(from-start)*rate}};
  }
  void TrimTimelineAtPlayhead(bool leading){
   try{TrimTimelineAtPlayheadChecked(leading);}catch(ArgumentException e){Status(e.Message);}
  }
  void TrimTimelineAtPlayheadChecked(bool leading){
   if(Doc==null)return;
   double time=MotionPlayheadCutTime();string id=null;Dictionary<string,object> patch=null;
   var audioClip=SelectedProjectSound();
   var sub=ActiveSubtitle;
   var video=SelectedVideoLayer;
   var effect=SelectedTimelineEffect();
   if(audioClip!=null){
    if(!FlexibleProjectAudio(audioClip)){Status(AgentUi("Trim the parent motion clip.","请裁剪对应的动效片段。"));return;}
    id=audioClip.Id;patch=TimedTrimPatch(audioClip.Start,audioClip.End,audioClip.SourceStart,audioClip.PlaybackRate,time,leading);
   }else if(sub!=null){
    if(time<=sub.Start+.01||time>=sub.End-.01)return;
    string cueId=sub.Id;
    CommitParity(new Dictionary<string,object>(),d=>{
     var cue=d.Subtitles.Single(c=>c.Id==cueId);
     if(leading)cue.Start=time;else cue.End=time;
    });
    return;
   }else if(video!=null){
    id=video.Id;patch=TimedTrimPatch(video.Start,video.Start+video.Duration,video.SourceStart,video.PlaybackRate,time,leading);
   }else if(effect!=null&&effect.Zoom!=null){
    TrimZoomAtPlayhead(effect.Zoom,time,leading);
    return;
   }else if(effect!=null&&effect.Screen!=null){
    var movement=effect.Screen;id=movement.Id;
    if(movement.PostRoll){TrimMacScreenAtPlayhead(movement,time,leading);return;}
    if(time>movement.Start+.02&&time<movement.End-.02)patch=new Dictionary<string,object>{{leading?"start":"end",time}};
   }else if(effect!=null&&effect.Camera!=null){
    var move=effect.Camera;id=move.Id;
    if(move.MacTiming){TrimMacCameraAtPlayhead(move,time,leading);return;}
    if(time>move.Start+.02&&time<move.End-.02)patch=new Dictionary<string,object>{{leading?"start":"end",time}};
   }else if(effect!=null&&effect.Overlay!=null){
    var overlay=effect.Overlay;
    if(time<=overlay.Start+.01||time>=overlay.End-.01)return;
    CommitParity(new Dictionary<string,object>(),draft=>{
     var clip=draft.Overlays.Single(item=>item.Id==overlay.Id);
     if(leading){
      if(clip.Kind=="sticker")clip.SourceStart+=(time-clip.Start)*clip.PlaybackRate;
      clip.Start=time;
     }else clip.End=time;
    });
    SelectEffect(Doc.Overlays.FindIndex(item=>item.Id==overlay.Id),seek:false);
    return;
   }else if(tab==MotionLayerTab){
    var motion=Doc.MotionClips.FirstOrDefault(m=>m.Id==selectedMotionLayerId);
    if(motion==null||motion.MainId!=null){Status(AgentUi("Trim the corresponding main track segment.","请裁剪对应的主轨片段。"));return;}
    id=motion.Id;patch=TimedTrimPatch(motion.Start,motion.End,motion.SourceStart,motion.PlaybackRate,time,leading);
   }else{
    double frame=MotionEditFrameInterval();
    var range=MainTrimRange(Doc,time,leading,frame);if(range==null)return;
    string clipId=Doc.CutAt(time).Id;
    CommitParity(new Dictionary<string,object>(),d=>RippleCut(d,new List<CutRange>{range},frame));
    SelectPrimaryFromTimeline(Doc.Cuts.FindIndex(c=>c.Id==clipId),ModifierKeys.None,range.Start);
    return;
   }
   if(patch!=null){
    CommitParity(new Dictionary<string,object>(),d=>PatchTimelineObject(d,id,patch));
    selectedZoom=Doc.Zooms.FindIndex(c=>c.Id==id);selectedScreen=Doc.ScreenMotions.FindIndex(c=>c.Id==id);
    selectedOverlay=Doc.Overlays.FindIndex(c=>c.Id==id);BuildInspector();DrawTimeline();
   }
  }
  readonly HashSet<string> selectedPrimaryIds=new HashSet<string>(StringComparer.Ordinal);
  string primarySelectionAnchor;
  internal static HashSet<string> UpdatedPrimarySelection(IList<Cut> cuts,IEnumerable<string> existing,
   int anchor,int target,bool extend,bool toggle){
   var result=new HashSet<string>(existing,StringComparer.Ordinal);
   if(target<0||target>=cuts.Count)return result;
   if(extend&&anchor>=0&&anchor<cuts.Count){
    for(int i=Math.Min(anchor,target);i<=Math.Max(anchor,target);i++)result.Add(cuts[i].Id);
   }else if(toggle){
    if(!result.Add(cuts[target].Id))result.Remove(cuts[target].Id);
   }else{
    result.Clear();result.Add(cuts[target].Id);
   }
   return result;
  }
  IEnumerable<string> CurrentPrimarySelection(){
   if(Doc==null||selectedCut<0||selectedCut>=Doc.Cuts.Count)return Enumerable.Empty<string>();
   string active=Doc.Cuts[selectedCut].Id;
   return selectedPrimaryIds.Contains(active)?Doc.Cuts.Where(c=>selectedPrimaryIds.Contains(c.Id)).Select(c=>c.Id):new[]{active};
  }
  static CutRange SelectedPrimaryRange(EditDocument d,IEnumerable<string> ids){
   var chosen=new HashSet<string>(ids,StringComparer.Ordinal);double first=-1,last=0,offset=0;
   foreach(var c in d.Cuts){
    double end=offset+c.Length;
    if(chosen.Contains(c.Id)){if(first<0)first=offset;last=end;}
    offset=end;
   }
   return first<0?null:new CutRange(first,last);
  }
  void SplitPrimaryAtPointer(int index,double clicked){
   double start=Doc.Cuts.Take(index).Sum(c=>c.Length),end=start+Doc.Cuts[index].Length;
   double time=EditDocument.Clamp(clicked,start,end);
   double edge=0,nearest=position;
   foreach(var clip in Doc.Cuts){
    if(Math.Abs(edge-time)<Math.Abs(nearest-time))nearest=edge;
    edge+=clip.Length;
   }
   if(Math.Abs(edge-time)<Math.Abs(nearest-time))nearest=edge;
   if(Math.Abs(nearest-time)*TimelineWidth/Doc.Length<=7)time=nearest;
   time=MotionPlayheadCutTime(time);
   if(time>start&&time<end)SplitCutAt(time);
  }
  void SelectPrimaryFromTimeline(int index,ModifierKeys modifiers,double clicked){
   if(ActiveRecordingCrop!=null){Seek(clicked);return;}
   if((modifiers&ModifierKeys.Alt)!=0){SplitPrimaryAtPointer(index,clicked);return;}
   bool extend=(modifiers&ModifierKeys.Shift)!=0,toggle=(modifiers&ModifierKeys.Control)!=0;
   if(!extend&&!toggle)primaryClipboardExtras.Clear();
   if(toggle)SeedTimedClipboardSelection();
   var current=tab=="画面"?CurrentPrimarySelection().ToArray():Array.Empty<string>();
   int anchor=current.Length==0?-1:Doc.Cuts.FindIndex(c=>c.Id==primarySelectionAnchor);
   if(anchor<0&&current.Length>0)anchor=selectedCut;
   var next=UpdatedPrimarySelection(Doc.Cuts,current,anchor,index,extend,toggle);
   selectedPrimaryIds.Clear();selectedPrimaryIds.UnionWith(next);
   selectedCut=next.Contains(Doc.Cuts[index].Id)?index:Doc.Cuts.FindIndex(c=>next.Contains(c.Id));
   if(!extend||anchor<0)primarySelectionAnchor=selectedCut<0?null:Doc.Cuts[selectedCut].Id;
   selectedVideoLayerId=null;selectedProjectAudioId=null;selectedSubtitleId=null;selectedMotionLayerId=null;
   selectedZoom=selectedOverlay=selectedScreen=-1;
   tab="画面";Seek(clicked);BuildRail();BuildInspector();DrawTimeline();
  }
  static bool ShiftPrimarySelection(List<Cut> clips,ISet<string> chosen,int direction){
   bool changed=false;
   if(direction<0){
    for(int i=1;i<clips.Count;i++)
     if(chosen.Contains(clips[i].Id)&&!chosen.Contains(clips[i-1].Id)){
      var clip=clips[i];clips[i]=clips[i-1];clips[i-1]=clip;changed=true;
     }
   }else if(direction>0){
    for(int i=clips.Count-2;i>=0;i--)
     if(chosen.Contains(clips[i].Id)&&!chosen.Contains(clips[i+1].Id)){
      var clip=clips[i];clips[i]=clips[i+1];clips[i+1]=clip;changed=true;
     }
   }
   return changed;
  }
  Action cancelPrimaryDrag;
  static int PrimaryDropSlot(IList<Cut> clips,double time,out double boundary){
   boundary=0;
   for(int i=0;i<clips.Count;i++){
    if(time<boundary+clips[i].Length/2)return i;
    boundary+=clips[i].Length;
   }
   return clips.Count;
  }
  static List<Cut> PrimaryDropOrder(IList<Cut> clips,ISet<string> chosen,int slot){
   slot=Math.Max(0,Math.Min(clips.Count,slot));
   var moved=clips.Where(c=>chosen.Contains(c.Id)).ToList();
   var remaining=clips.Where(c=>!chosen.Contains(c.Id)).ToList();
   int at=clips.Take(slot).Count(c=>!chosen.Contains(c.Id));
   remaining.InsertRange(at,moved);
   return remaining;
  }
  internal static double VisualTransferTime(double clipStart,double pressX,double releaseX,double pixels){return clipStart+(releaseX-pressX)/Math.Max(1e-6,pixels);}
  internal static bool IsVisualTransferDrop(bool sourceMain,double downY,double x,double y,double width,double height,double optionalTrackTop=156){
   if(x<0||x>width||y<0||y>=height)return false;
   return sourceMain?y>=optionalTrackTop&&y-downY>8:y>=RecordingLaneTop&&y<RecordingLaneBottom&&downY-y>8;
  }
  void BindPrimaryDrag(Border tile,int index,double px){
   double down=0,downY=0;bool captured=false,dragging=false;int slot=0;
   string ticket=null,active=null;HashSet<string> picked=null;Line insert=null;
   Action clear=()=>{if(insert!=null){timeline.Children.Remove(insert);insert=null;}};
   tile.MouseLeftButtonDown+=(sender,e)=>{
    if(Doc==null||index>=Doc.Cuts.Count)return;
    var press=e.GetPosition(timeline);down=press.X;downY=press.Y;
    var modifiers=Keyboard.Modifiers;e.Handled=true;
    if(modifiers!=ModifierKeys.None){SelectPrimaryFromTimeline(index,modifiers,down/px);return;}
    ticket=ParityRevision;active=Doc.Cuts[index].Id;
    picked=new HashSet<string>(CurrentPrimarySelection(),StringComparer.Ordinal);
    if(!picked.Contains(active)){picked.Clear();picked.Add(active);}
    dragging=false;captured=tile.CaptureMouse();
    if(captured)cancelPrimaryDrag=()=>{captured=false;tile.ReleaseMouseCapture();clear();};
    if(!captured)SelectPrimaryFromTimeline(index,ModifierKeys.None,down/px);
   };
   tile.MouseMove+=(sender,e)=>{
    if(!captured||Doc==null||ticket!=ParityRevision||e.LeftButton!=MouseButtonState.Pressed)return;
    double x=e.GetPosition(timeline).X;
    if(!dragging&&Math.Abs(x-down)<6)return;
    dragging=true;double boundary;
    slot=PrimaryDropSlot(Doc.Cuts,x/px,out boundary);
    if(insert==null){
     insert=new Line{Y1=31,Y2=95,Stroke=UI.Brush("#60AD91"),StrokeThickness=2.2,IsHitTestVisible=false};
     timeline.Children.Add(insert);
    }
    insert.X1=insert.X2=boundary*px;
   };
   tile.MouseLeftButtonUp+=(sender,e)=>{
    if(!captured)return;
    captured=false;cancelPrimaryDrag=null;tile.ReleaseMouseCapture();clear();e.Handled=true;
    if(Doc==null||ticket!=ParityRevision)return;
    var at=e.GetPosition(timeline);
    if(picked.Count==1&&IsVisualTransferDrop(true,downY,at.X,at.Y,timeline.Width,timeline.Height,OptionalTimelineTrackTop)){
     var cut=Doc.Cuts.FirstOrDefault(c=>c.Id==active);
     if(cut!=null){
      double wanted=VisualTransferTime(Doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length),down,at.X,px);
      if(cut.OverlayVideoOrigin!=null){ChangeVideoTrack(cut.Id,false,wanted);return;}
      var mainMotion=Doc.MotionClips.FirstOrDefault(m=>m.MainId==cut.Id);
      if(mainMotion!=null){ChangeMotionTrack(mainMotion.Id,false,wanted);return;}
      if(cut.StillImagePath!=null){ChangeStickerTrack(cut.Id,false,wanted);return;}
     }
    }
    if(!dragging){SelectPrimaryFromTimeline(index,ModifierKeys.None,down/px);return;}
    double boundary;slot=PrimaryDropSlot(Doc.Cuts,e.GetPosition(timeline).X/px,out boundary);
    var arranged=PrimaryDropOrder(Doc.Cuts,picked,slot);
    if(Doc.Cuts.SequenceEqual(arranged)){if(!CurrentPrimarySelection().Contains(active))SelectPrimaryFromTimeline(index,ModifierKeys.None,down/px);return;}
    Checkpoint();ApplyPrimaryOrder(Doc,arranged);
    selectedPrimaryIds.Clear();selectedPrimaryIds.UnionWith(picked);primarySelectionAnchor=active;
    selectedCut=Doc.Cuts.FindIndex(c=>c.Id==active);selectedZoom=selectedOverlay=selectedScreen=-1;
    selectedVideoLayerId=selectedMotionLayerId=selectedProjectAudioId=selectedSubtitleId=null;
    Doc.GenerateZooms();Changed();BuildInspector();DrawTimeline();
   };
   tile.LostMouseCapture+=(sender,e)=>{if(captured)cancelPrimaryDrag=null;captured=false;clear();};
  }
  void SelectZoomFromTimeline(Zoom zoom,double? time){
   if(Doc==null)return;
   int index=Doc.Zooms.IndexOf(zoom);
   if(index<0)return;
   selectedZoom=index;selectedCut=selectedOverlay=selectedScreen=-1;
   selectedVideoLayerId=selectedMotionLayerId=selectedProjectAudioId=selectedSubtitleId=null;
   tab="\u8fd0\u955c";motionTab="\u7f29\u653e";
   if(time.HasValue)Seek(time.Value);
   BuildRail();BuildInspector();
  }
  static double ResolveZoomMoveStart(EditDocument doc,Zoom zoom,double proposed){
   const double tolerance=1d/120,epsilon=.0001;
   var neighbours=doc.Zooms.Where(v=>v!=zoom).OrderBy(v=>v.Start).ThenBy(v=>v.Id,StringComparer.Ordinal).ToArray();
   var previous=neighbours.LastOrDefault(v=>v.Start<zoom.Start-epsilon);
   var next=neighbours.FirstOrDefault(v=>v.Start>=zoom.End-epsilon);
   Func<Zoom,double> requestedExit=v=>v.PreferredExitDuration??((v.ExitDuration??v.Transition)>epsilon?(v.ExitDuration??v.Transition):doc.Style.ZoomTransition);
   double minimum=previous==null?0:previous.End;
   double clearPrevious=previous==null?0:previous.End+requestedExit(previous);
   double nextStart=next==null?doc.Length:next.Start;
   double duration=zoom.End-zoom.Start,maximum=nextStart-duration,exit=requestedExit(zoom);
   if(maximum<minimum-epsilon)return zoom.Start;
   Func<double,bool> legal=v=>v>=minimum-epsilon&&v<=maximum+epsilon&&
    (v<=minimum+tolerance||v>=clearPrevious-epsilon)&&
    (v+duration>=nextStart-tolerance||v+duration+exit<=nextStart+epsilon);
   double position=EditDocument.Clamp(proposed,minimum,Math.Max(minimum,maximum));
   return legal(position)?position:new[]{minimum,clearPrevious,maximum,maximum-exit}.Where(legal)
    .OrderBy(v=>Math.Abs(v-proposed)).DefaultIfEmpty(zoom.Start).First();
  }
  static double[] ZoomMoveSnapTargets(EditDocument doc,Zoom zoom,double playhead){
   var edges=new List<double>{0,doc.Length,playhead};
   double edge=0;foreach(var cut in doc.Cuts){edge+=cut.Length;edges.Add(edge);}
   // The Windows screen/camera motion lanes show every authored motion when
   // present. Recorded sound is the source waveform, not overlay audio.
   return edges
    .Concat(doc.Zooms.Where(v=>v!=zoom).SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.ScreenMotions.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.CameraMoves.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.Subtitles.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.Overlays.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.VideoClips.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.MotionClips.SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.AudioClips.Where(v=>!v.FollowsRecording&&v.Duration>0).SelectMany(v=>new[]{v.Start,v.End}))
    .Concat(doc.TimelineMarkers())
    .Where(v=>EditDocument.Finite(v)&&v>=0&&v<=doc.Length)
    .Distinct().OrderBy(v=>v).ToArray();
  }
  void TrimZoomAtPlayhead(Zoom zoom,double time,bool leading){
   if(time<=zoom.Start+.01||time>=zoom.End-.01)return;
   double edge=ResolveZoomResizeEdge(Doc,zoom,time,leading);
   if(Math.Abs(edge-(leading?zoom.Start:zoom.End))<=1e-6)return;
   string id=zoom.Id;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var clip=draft.Zooms.Single(item=>item.Id==id);
    clip.PreferredEnterDuration=clip.PreferredEnterDuration??clip.EnterDuration??clip.Transition;
    double exit=clip.ExitDuration??clip.Transition;
    clip.PreferredExitDuration=clip.PreferredExitDuration??(exit>.0001?exit:draft.Style.ZoomTransition);
    if(leading)clip.EnterProgressOffset=0;else clip.ExitProgressOffset=0;
    SetDirectZoomBounds(draft,clip,leading?edge:clip.Start,leading?clip.End:edge);
   });
   SelectZoomFromTimeline(Doc.Zooms.Single(item=>item.Id==id),MotionPlayheadCutTime(edge));
  }

  static double ResolveZoomResizeEdge(EditDocument doc,Zoom zoom,double proposed,bool leading){
   const double minimum=.16,tolerance=1d/120,epsilon=.0001;
   var neighbours=doc.Zooms.Where(v=>v!=zoom).OrderBy(v=>v.Start).ThenBy(v=>v.Id,StringComparer.Ordinal).ToArray();
   var previous=neighbours.LastOrDefault(v=>v.Start<zoom.Start-epsilon);
   var next=neighbours.FirstOrDefault(v=>v.Start>=zoom.End-epsilon);
   Func<Zoom,double> requestedExit=v=>v.PreferredExitDuration??((v.ExitDuration??v.Transition)>epsilon?(v.ExitDuration??v.Transition):doc.Style.ZoomTransition);
   double previousEnd=previous==null?0:previous.End,nextStart=next==null?doc.Length:next.Start;
   double previousClear=previousEnd+(previous==null?0:requestedExit(previous)), ownExit=requestedExit(zoom);
   double lower=leading?previousEnd:zoom.Start+minimum,upper=leading?zoom.End-minimum:nextStart;
   double original=leading?zoom.Start:zoom.End;
   if(upper<lower-epsilon)return original;
   Func<double,bool> legal=v=>v>=lower-epsilon&&v<=upper+epsilon&&
    (leading?(v<=previousEnd+tolerance||v>=previousClear-epsilon):(v>=nextStart-tolerance||v+ownExit<=nextStart+epsilon));
   double edge=EditDocument.Clamp(proposed,lower,Math.Max(lower,upper));
   return legal(edge)?edge:new[]{lower,upper,leading?previousClear:nextStart-ownExit}.Where(legal)
    .OrderBy(v=>Math.Abs(v-proposed)).DefaultIfEmpty(original).First();
  }
  void AddManualZoomResize(Border tile,Zoom zoom,double px,bool leading){
   var grip=new System.Windows.Controls.Primitives.Thumb{Width=6,Height=tile.Height,Focusable=false,
    Cursor=Cursors.SizeWE,Tag=(leading?"zoom-leading:":"zoom-trailing:")+zoom.Id};
   var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,UI.Brush("#B1A18A"));
   grip.Template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)){VisualTree=hit};
   Canvas.SetLeft(grip,(leading?zoom.Start:zoom.End)*px-(leading?0:5));Canvas.SetTop(grip,Canvas.GetTop(tile));
   timeline.Children.Add(grip);
   BindZoomTimingDrag(grip,tile,zoom,px,leading);
  }
  void BindZoomMove(Border tile,Zoom zoom,double px){
   var caption=(TextBlock)tile.Child;caption.IsHitTestVisible=false;
   var grid=new Grid();tile.Child=grid;grid.Children.Add(caption);
   var grip=new System.Windows.Controls.Primitives.Thumb{Focusable=false,Cursor=Cursors.SizeWE,Tag="zoom-move:"+zoom.Id};
   var hit=new FrameworkElementFactory(typeof(Border));hit.SetValue(Border.BackgroundProperty,Brushes.Transparent);
   grip.Template=new ControlTemplate(typeof(System.Windows.Controls.Primitives.Thumb)){VisualTree=hit};
   grid.Children.Add(grip);
   BindZoomTimingDrag(grip,tile,zoom,px,null);
  }
  void BindZoomTimingDrag(System.Windows.Controls.Primitives.Thumb grip,Border tile,Zoom zoom,double px,bool? leading){
   double originStart=0,originEnd=0;
   string revision=null;double duration=0,proposed=0,clickTime=0,heldOffset=0;double? held=null;
   double[] activeOffsets=null;
   bool moving=false;Border ghost=null;double[] snapEdges=null;HashSet<double> suppressed=null;
   Action cancel=null;
   Action clear=()=>{
    revision=null;if(cancelPrimaryDrag==cancel)cancelPrimaryDrag=null;
    if(ghost!=null){timeline.Children.Remove(ghost);ghost=null;}
    held=null;
   };
   cancel=()=>{clear();if(grip.IsDragging)grip.CancelDrag();};
   grip.DragStarted+=(s,e)=>{
    if(Doc==null||!Doc.Zooms.Contains(zoom)||ActiveRecordingCrop!=null)return;
    revision=ParityRevision;moving=false;originStart=zoom.Start;originEnd=zoom.End;duration=originEnd-originStart;
    proposed=leading!=false?originStart:originEnd;
    activeOffsets=leading.HasValue?new[]{0d}:new[]{0d,duration};
    clickTime=zoom.Start+Math.Max(0,e.HorizontalOffset)/px;
    snapEdges=ZoomMoveSnapTargets(Doc,zoom,position);
    suppressed=new HashSet<double>(snapEdges.Where(v=>Math.Abs(v-zoom.Start)<1e-5||Math.Abs(v-zoom.End)<1e-5));
    cancelPrimaryDrag=cancel;
   };
   grip.DragDelta+=(s,e)=>{
    if(revision==null||Doc==null||revision!=ParityRevision)return;
    double dx=e.HorizontalChange;
    if(!moving&&Math.Abs(dx)<SystemParameters.MinimumHorizontalDragDistance)return;
    moving=true;double wanted=(leading!=false?originStart:originEnd)+dx/px;
    if(snap&&(Keyboard.Modifiers&(ModifierKeys.Control|ModifierKeys.Shift))==0){
     double escape=14/px,capture=7/px;
     suppressed.RemoveWhere(v=>activeOffsets.All(offset=>Math.Abs(wanted+offset-v)>escape));
     if(held.HasValue&&Math.Abs(wanted+heldOffset-held.Value)>escape)held=null;
     if(!held.HasValue){
      double distance=Double.PositiveInfinity;
      foreach(double offset in activeOffsets)foreach(double value in snapEdges){
       if(suppressed.Contains(value))continue;
       double match=Math.Abs(wanted+offset-value);
       if(match<=capture&&match<distance){held=value;heldOffset=offset;distance=match;}
      }
     }
     if(held.HasValue)wanted=held.Value-heldOffset;
    }else held=null;
    proposed=leading.HasValue?ResolveZoomResizeEdge(Doc,zoom,wanted,leading.Value):ResolveZoomMoveStart(Doc,zoom,wanted);
    if(held.HasValue&&Math.Abs(proposed+heldOffset-held.Value)>1e-4)held=null;
    if(ghost==null){
     ghost=new Border{Width=tile.Width,Height=tile.Height,IsHitTestVisible=false,Opacity=.45,
      Background=tile.Background,BorderBrush=UI.Brush("#60AD91"),BorderThickness=new Thickness(2),CornerRadius=tile.CornerRadius};
     Panel.SetZIndex(ghost,3);Canvas.SetTop(ghost,Canvas.GetTop(tile));timeline.Children.Add(ghost);
    }
    Canvas.SetLeft(ghost,(leading==false?originStart:proposed)*px);
    if(leading.HasValue)ghost.Width=Math.Max(4,(leading.Value?originEnd-proposed:proposed-originStart)*px);
   };
   grip.DragCompleted+=(s,e)=>{
    bool accepted=!e.Canceled&&revision!=null&&Doc!=null&&revision==ParityRevision&&Doc.Zooms.Contains(zoom);
    clear();
    if(!accepted)return;
    if(!moving){if(!leading.HasValue)SelectZoomFromTimeline(zoom,clickTime);return;}
    if(Math.Abs(proposed-(leading!=false?originStart:originEnd))<=1e-6){if(!leading.HasValue)SelectZoomFromTimeline(zoom,null);return;}
    Checkpoint();
    if(leading.HasValue){
     zoom.PreferredEnterDuration=zoom.PreferredEnterDuration??zoom.EnterDuration??zoom.Transition;
     zoom.PreferredExitDuration=zoom.PreferredExitDuration??((zoom.ExitDuration??zoom.Transition)>.0001?(zoom.ExitDuration??zoom.Transition):Doc.Style.ZoomTransition);
    }
    SetDirectZoomBounds(Doc,zoom,leading==false?originStart:proposed,
     !leading.HasValue?proposed+duration:leading.Value?originEnd:proposed);
    SelectZoomFromTimeline(zoom,null);Changed();
   };
   grip.Unloaded+=(s,e)=>clear();
  }
  static void NormalizeDirectZoomReturn(EditDocument doc,Zoom zoom,Zoom successor){
   if(!zoom.ReturnAfterEnd||(successor!=null&&Math.Abs(successor.Start-zoom.End)<=1d/120))return;
   double oldExit=zoom.ExitDuration??zoom.Transition;
   double requested=zoom.PreferredExitDuration??(oldExit>.0001?oldExit:doc.Style.ZoomTransition);
   double available=Math.Max(0,(successor==null?doc.Length:successor.Start)-zoom.End);
   zoom.PreferredEnterDuration=zoom.PreferredEnterDuration??zoom.EnterDuration??zoom.Transition;
   zoom.PreferredExitDuration=requested;
   zoom.ExitDuration=Math.Min(requested,available);
   if(zoom.ExitDuration.Value>oldExit+1e-6)zoom.ExitProgressOffset=0;
  }
  static void SetDirectZoomBounds(EditDocument doc,Zoom zoom,double start,double end){
   bool startMoved=Math.Abs(start-zoom.Start)>1e-6,endMoved=Math.Abs(end-zoom.End)>1e-6;
   if(!startMoved&&!endMoved)return;
   if(!zoom.Automatic){
    // Direct edits intentionally restart only the transition whose resolved edge moved.
    if(startMoved)zoom.EnterProgressOffset=0;
    if(endMoved)zoom.ExitProgressOffset=0;
   }
   zoom.Start=start;zoom.End=end;
   if(zoom.Automatic||!zoom.ReturnAfterEnd){
    RestoreZoomTransition(doc,zoom);
    return;
   }
   // Match Mac post-edit normalization for the edited clip and its nearest
   // same-target predecessor, as part of the caller's edit transaction.
   if(zoom.PreferredEnterDuration.HasValue)zoom.EnterDuration=Math.Min(zoom.PreferredEnterDuration.Value,zoom.End-zoom.Start);
   var track=doc.Zooms.Where(v=>v.Target==zoom.Target&&(v==zoom||MotionEvaluator.ZoomEnabled(doc,v)))
    .OrderBy(v=>v.Start).ThenBy(v=>v.Id,StringComparer.Ordinal).ToList();
   int slot=track.IndexOf(zoom);
   if(slot>0)NormalizeDirectZoomReturn(doc,track[slot-1],zoom);
   NormalizeDirectZoomReturn(doc,zoom,slot+1<track.Count?track[slot+1]:null);
  }
  static void RestoreZoomTransition(EditDocument doc,Zoom zoom){
   if(zoom.PreferredEnterDuration.HasValue)zoom.EnterDuration=Math.Min(zoom.PreferredEnterDuration.Value,zoom.End-zoom.Start);
   if(!zoom.PreferredExitDuration.HasValue)return;
   double available=zoom.End-zoom.Start;
   if(zoom.ReturnAfterEnd){
    double next=doc.Zooms.Where(z=>!z.Automatic&&z.Target==zoom.Target&&z.Start>zoom.Start)
     .Select(z=>z.Start).DefaultIfEmpty(doc.Length).Min();
    available=Math.Max(0,next-zoom.End);
   }
   zoom.ExitDuration=Math.Min(zoom.PreferredExitDuration.Value,available);
  }

  static void ApplyPrimaryOrder(EditDocument doc,List<Cut> desired){
   var oldStarts=new Dictionary<string,double>();
   double time=0;
   foreach(var cut in doc.Cuts){oldStarts.Add(cut.Id,time);time+=cut.Length;}
   var newStarts=new Dictionary<string,double>();
   time=0;
   foreach(var cut in desired){newStarts.Add(cut.Id,time);time+=cut.Length;}
   Func<double,double> movedStart=start=>{
    var owner=doc.CutAt(EditDocument.Clamp(start,0,Math.Max(0,time-1e-8)));
    return EditDocument.Clamp(start+newStarts[owner.Id]-oldStarts[owner.Id],0,time);
   };
   foreach(var zoom in doc.Zooms.Where(z=>!z.Automatic||doc.PreserveAuthoredAutomaticZooms)){
    zoom.PreferredEnterDuration=zoom.PreferredEnterDuration??zoom.EnterDuration??zoom.Transition;
    zoom.PreferredExitDuration=zoom.PreferredExitDuration??zoom.ExitDuration??zoom.Transition;
    double duration=zoom.End-zoom.Start;
    zoom.Start=movedStart(zoom.Start);
    zoom.End=Math.Min(time,zoom.Start+duration);
    zoom.EnterDuration=Math.Min(zoom.EnterDuration??zoom.Transition,zoom.End-zoom.Start);
    if(zoom.ReturnAfterEnd)zoom.ExitDuration=Math.Min(zoom.ExitDuration??zoom.Transition,time-zoom.End);
   }
   const double adjacency=1d/120;
   foreach(var track in doc.Zooms.Where(z=>!z.Automatic||doc.PreserveAuthoredAutomaticZooms).GroupBy(z=>z.Target)){
    Zoom previous=null;
    foreach(var zoom in track.OrderBy(z=>z.Start).ThenBy(z=>z.Id,StringComparer.Ordinal)){
     if(zoom.End-zoom.Start<=1e-8)continue;
     if(previous!=null){
      previous.End=Math.Min(previous.End,zoom.Start);
      previous.EnterDuration=Math.Min(previous.EnterDuration??previous.Transition,previous.End-previous.Start);
      double gap=zoom.Start-previous.End;
      if(previous.ReturnAfterEnd&&gap>adjacency)
       previous.ExitDuration=Math.Min(previous.ExitDuration??previous.Transition,gap);
     }
     previous=zoom;
    }
   }
   doc.Zooms.RemoveAll(z=>(!z.Automatic||doc.PreserveAuthoredAutomaticZooms)&&z.End-z.Start<=1e-8);
   foreach(var move in doc.ScreenMotions){
    double start=movedStart(move.Start),delta=start-move.Start;
    move.Start=start;
    move.End=EditDocument.Clamp(move.End+delta,start,time);
    if(move.AnimationStart.HasValue)move.AnimationStart=Math.Max(0,move.AnimationStart.Value+delta);
    if(move.AnimationEnd.HasValue)move.AnimationEnd=Math.Max(move.End,move.AnimationEnd.Value+delta);
    move.Transition=Math.Min(move.Transition,move.End-move.Start);
    if(move.PostRoll)move.Return=Math.Min(move.Return,time-move.End);
   }
   ScreenMotionClip previousMotion=null;
   foreach(var move in doc.ScreenMotions.OrderBy(m=>m.Start).ThenBy(m=>m.Id,StringComparer.Ordinal)){
    if(move.End-move.Start<=1e-8)continue;
    if(previousMotion!=null){
     previousMotion.End=Math.Min(previousMotion.End,move.Start);
     previousMotion.Transition=Math.Min(previousMotion.Transition,previousMotion.End-previousMotion.Start);
     double gap=move.Start-previousMotion.End;
     if(previousMotion.PostRoll&&gap>adjacency)previousMotion.Return=Math.Min(previousMotion.Return,gap);
    }
    previousMotion=move;
   }
   doc.ScreenMotions=doc.ScreenMotions.Where(m=>m.End-m.Start>1e-8).OrderBy(m=>m.Start)
    .ThenBy(m=>m.Id,StringComparer.Ordinal).ToList();
   foreach(var move in doc.CameraMoves){
    double duration=move.End-move.Start;
    move.Start=movedStart(move.Start);
    move.End=Math.Min(time,move.Start+duration);
    move.Enter=Math.Min(move.Enter,move.End-move.Start);
    if(move.MacTiming)move.Exit=Math.Min(move.Exit,time-move.End);
   }
   CameraMove previousCamera=null;
   foreach(var move in doc.CameraMoves.OrderBy(m=>m.Start).ThenBy(m=>m.Id,StringComparer.Ordinal)){
    if(move.End-move.Start<=1e-8)continue;
    if(previousCamera!=null){
     previousCamera.End=Math.Min(previousCamera.End,move.Start);
     previousCamera.Enter=Math.Min(previousCamera.Enter,previousCamera.End-previousCamera.Start);
     double gap=move.Start-previousCamera.End;
     if(previousCamera.MacTiming&&gap>adjacency)previousCamera.Exit=Math.Min(previousCamera.Exit,gap);
    }
    previousCamera=move;
   }
   doc.CameraMoves=doc.CameraMoves.Where(m=>m.End-m.Start>1e-8).OrderBy(m=>m.Start)
    .ThenBy(m=>m.Id,StringComparer.Ordinal).ToList();
   var overlays=doc.VideoClips.Where(v=>!v.IsCamera&&!v.FollowsRecording).ToArray();
   foreach(var video in overlays){
    video.Start=movedStart(video.Start);
    video.Duration=Math.Min(video.Duration,time-video.Start);
    if(video.Duration<=1e-8)doc.VideoClips.Remove(video);
   }
   var freeAudio=doc.AudioClips.Where(a=>!a.FollowsRecording&&!doc.MotionClips.Any(m=>m.AudioId==a.Id)).ToArray();
   foreach(var audio in freeAudio){
    audio.Start=movedStart(audio.Start);
    audio.Duration=Math.Min(audio.Duration,time-audio.Start);
    audio.FadeIn=Math.Min(audio.FadeIn,audio.Duration);
    audio.FadeOut=Math.Min(audio.FadeOut,audio.Duration);
   }
   foreach(var audio in freeAudio.Where(a=>a.Duration<=1e-8))doc.AudioClips.Remove(audio);
   foreach(var overlay in doc.Overlays.ToArray()){
    double duration=overlay.End-overlay.Start;
    overlay.Start=movedStart(overlay.Start);
    overlay.End=Math.Min(time,overlay.Start+duration);
    if(overlay.End-overlay.Start<=1e-8)doc.Overlays.Remove(overlay);
   }
   doc.Overlays=doc.Overlays.Where(o=>o.Kind=="sticker").Concat(doc.Overlays.Where(o=>o.Kind!="sticker")
    .OrderBy(o=>o.Start).ThenBy(o=>o.Id,StringComparer.Ordinal)).ToList();
   foreach(var motion in doc.MotionClips.Where(m=>m.MainId==null)){
    motion.Start=movedStart(motion.Start);
    motion.Duration=Math.Min(motion.Duration,time-motion.Start);
   }
   foreach(var cue in doc.Subtitles.ToArray()){
    double duration=cue.End-cue.Start;
    cue.Start=movedStart(cue.Start);
    cue.End=Math.Min(time,cue.Start+duration);
    if(cue.End-cue.Start<=1e-8)doc.Subtitles.Remove(cue);
   }
   doc.Cuts=desired;
   ProjectMotion.TrimToProgram(doc);
  }

  bool MoveSelectedPrimaryGroup(int direction){
   if(Doc==null)return false;
   var chosen=new HashSet<string>(CurrentPrimarySelection(),StringComparer.Ordinal);
   if(chosen.Count<2)return false;
   string active=Doc.Cuts[selectedCut].Id;var desired=Doc.Cuts.ToList();
   if(!ShiftPrimarySelection(desired,chosen,direction))return true;
   Checkpoint();ApplyPrimaryOrder(Doc,desired);selectedCut=Doc.Cuts.FindIndex(c=>c.Id==active);
   Doc.GenerateZooms();Changed();BuildInspector();return true;
  }
  void GetTimelineDeleteSelection(out HashSet<string> primary,out HashSet<string> effects){
   primary=new HashSet<string>(CurrentPrimarySelection(),StringComparer.Ordinal);
   effects=new HashSet<string>(StringComparer.Ordinal);
   if(Doc==null||primaryClipboardExtras.Count==0)return;
   var known=new HashSet<string>(TimelineObjects(Doc).Select(item=>item.id),StringComparer.Ordinal);
   effects.UnionWith(primaryClipboardExtras.Where(known.Contains));
   effects.ExceptWith(Doc.Cuts.Select(clip=>clip.Id));
   foreach(var motion in Doc.MotionClips)
    if(motion.MainId!=null&&effects.Remove(motion.Id))primary.Add(motion.MainId);
  }
  bool DeleteSelectedTimelineGroup(){
   if(Doc==null)return false;
   HashSet<string> primary,effects;
   GetTimelineDeleteSelection(out primary,out effects);
   if(primary.Count+effects.Count<2)return false;
   var cutIds=Doc.Cuts.Where(clip=>primary.Contains(clip.Id)).Take(Doc.Cuts.Count-1).Select(clip=>clip.Id).ToArray();
   if(cutIds.Length!=0)effects.UnionWith(cutIds);
   if(effects.Count==0)return true;
   try{
    var args=new Dictionary<string,object>{{"ids",new System.Collections.ArrayList(effects.ToArray())}};
    CommitParity(args,d=>EditParityTimeline(d,"timeline_remove",args));
    primaryClipboardExtras.Clear();
    ShowProgramInspector();
   }catch(ArgumentException e){Status(e.Message);}
   return true;
  }
  static void RestoreReturnsAfterRemoval<T>(IEnumerable<T> clips,HashSet<string> removed,Func<T,string> id,
   Func<T,double> start,Func<T,double> end,Action<T,double> restore){
   var ordered=clips.OrderBy(start).ThenBy(id,StringComparer.OrdinalIgnoreCase).ToArray();
   for(int i=0;i+1<ordered.Length;i++){
    if(removed.Contains(id(ordered[i]))||!removed.Contains(id(ordered[i+1])))continue;
    int next=i+2;
    while(next<ordered.Length&&removed.Contains(id(ordered[next])))next++;
    restore(ordered[i],next<ordered.Length?start(ordered[next])-end(ordered[i]):Double.PositiveInfinity);
   }
  }
  static double RequestedMotionReturn(double? preferred,double duration,double defaultReturn){
   return preferred??(duration>.0001?duration:Math.Max(0,defaultReturn));
  }
  static void RestoreMotionReturn(double gap,double lead,ref double? preferredLead,ref double? preferredReturn,
   ref double duration,ref double offset,double defaultReturn){
   preferredLead=preferredLead??lead;
   preferredReturn=RequestedMotionReturn(preferredReturn,duration,defaultReturn);
   if(gap<=1d/120)return;
   double fitted=Math.Min(preferredReturn.Value,gap);
   if(fitted>duration+1e-6)offset=0;
   duration=fitted;
  }
  bool DeleteSelectedScreenMotion(){
   if(selectedScreen<0||selectedScreen>=Doc.ScreenMotions.Count)return false;
   string id=Doc.ScreenMotions[selectedScreen].Id;
   CommitParity(new Dictionary<string,object>(),draft=>RemoveMotionClips(draft,new HashSet<string>{id}));
   return true;
  }
  static double FrameNudge(int frames,int fps){return frames/(double)Math.Max(1,fps);}
  void NudgePlayhead(int frames){if(Doc!=null)Seek(position+FrameNudge(frames,Doc.EffectiveExportFrameRate));}
  void ShowProgramInspector(){
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedProjectAudioId=selectedSubtitleId=selectedVideoLayerId=selectedMotionLayerId=null;
   selectedPrimaryIds.Clear();primarySelectionAnchor=null;
   tab="画面";BuildRail();BuildInspector();DrawTimeline();DrawEffectGuides();
  }
  void ShowShortcutReference(){
   string message=AgentUi(
    "Ctrl+/ or F1  Keyboard shortcuts\nSpace  Play / Pause\nLeft / Right  Move one frame\nShift + Left / Right  Move five frames\nHover the ruler  Preview without moving the playhead\nCtrl+wheel  Zoom around the pointer\nDrag overview  Pan; click to jump\nS or Ctrl+B  Split at playhead\nQ / W  Trim to playhead; ripple when on the main track\nD or Delete  Delete selected clip\nCtrl+C / Ctrl+V  Copy / Paste effect\nCtrl+Shift+V  Paste properties into the same clip type\nCtrl+Z / Ctrl+Shift+Z  Undo / Redo\nCtrl+O / Ctrl+S  Open / Save\nCtrl+E  Export\nAlt+X  Export the range of selected main clips\nShift-click / Ctrl-click  Select range / toggle clip\nAlt-click  Split a main clip at the pointer\nDrag main clips  Reorder the selected group; Esc cancels\nCtrl+Alt+L  Toggle media library\nCtrl+Alt+I  Import recording sources into the library\nCtrl+K  AI assistant\nCtrl+[  Back to program settings",
    "Ctrl+/ 或 F1  快捷键速查\n空格  播放／暂停\n左／右  移动一帧\nShift + 左／右  移动五帧\n悬停时间刻度  预览但不移动播放头\nCtrl+滚轮  以指针为锚缩放时间线\n拖动总览  移动可视范围；单击定位\nS 或 Ctrl+B  在播放头分割\nQ / W  剪到播放头；主轨连续前移\nD 或 Delete  删除所选片段\nCtrl+C / Ctrl+V  复制／粘贴效果\nCtrl+Shift+V  粘贴效果属性\nCtrl+Z / Ctrl+Shift+Z  撤销／重做\nCtrl+O / Ctrl+S  打开／保存\nCtrl+E  导出\nAlt+X  导出主轨选区\nShift 点击／Ctrl 点击  范围选择／切换片段\nAlt 点击  在指针处直接切分主片段\n拖动主片段  重排所选片段组；Esc 取消\nCtrl+Alt+L  切换素材箱\nCtrl+Alt+I  导入录制源到素材库\nCtrl+K  AI 助手\nCtrl+[  返回全片设置");
   AppDialogs.Notice(Window,AgentUi("Keyboard Shortcuts","快捷键速查"),message);
  }
  void Export(){ShowExportRange(0,null);}
  void ExportSelectedCut(){
   var range=Doc==null?null:SelectedPrimaryRange(Doc,CurrentPrimarySelection());
   if(range==null){Status(AgentUi("Select one or more main clips first.","请先选择一个或多个主片段。"));return;}
   ShowExportRange(range.Start,range.End);
  }
  void ShowExportRange(double start,double? end){
   if(Doc!=null&&Doc.MissingRelinkableMedia().Count!=0){
    OpenProjectMediaLibrary();
    Status("项目素材缺失。请重新关联后再导出。");
    return;
   }
   if(Doc==null||recordingWorkSuspended)return;Pause();mcpExporting=true;
   try{
    var image=end.HasValue&&(position<start||position>=end.Value)?null:preview.Source;
    var dialog=new ExportWindow(this,Doc,image,start,end);dialog.ShowDialog();
   }finally{mcpExporting=false;}
  }
  static void VerifyPreviewDetail(string folder){
   var landscape=PreviewPixels(16.0/9,1280,900);var portrait=PreviewPixels(9.0/16,1280,900);
   if(landscape.Width<1600||portrait.Height<1124)throw new Exception("高 DPI／竖屏预览仍被固定低分辨率限制");
   string image=Path.Combine(folder,"preview-detail-source.png");using(var chart=new D.Bitmap(2560,1440))using(var g=D.Graphics.FromImage(chart)){g.Clear(D.Color.White);for(int x=0;x<chart.Width;x+=4)g.FillRectangle(D.Brushes.Black,x,0,2,chart.Height);chart.Save(image,Imaging.ImageFormat.Png);}
   var doc=new EditDocument {Source=image,Width=2560,Height=1440,Duration=3};doc.Cuts.Add(new Cut {Start=0,End=3});doc.Style.Padding=0;doc.Style.Frame="none";doc.Style.Radius=0;doc.Style.Shadow=0;doc.Style.Follow=false;doc.Style.AutoZoom=false;doc.Zooms.Add(new Zoom {Start=0,End=3,Scale=3,Transition=.05});
   BitmapSource sharp,legacy;using(var s=new MemoryStream(StudioMedia.Frame(image,0,doc.Width)))using(var frame=new D.Bitmap(s)){if(frame.Width!=2560)throw new Exception("暂停预览解码丢失素材像素");sharp=Compose(frame,doc,1,landscape);}
   using(var s=new MemoryStream(StudioMedia.Frame(image,0,960)))using(var frame=new D.Bitmap(s))legacy=Compose(frame,doc,1,landscape);
   double nativeContrast=PreviewContrast(sharp),oldContrast=PreviewContrast(legacy);if(nativeContrast<30||nativeContrast<oldContrast*2)throw new Exception("高频细节测试失败：高清 "+nativeContrast+"，旧预览 "+oldContrast);
   File.WriteAllText(Path.Combine(folder,"preview-quality-results.txt"),"PASS: native 2560px source; 1600px canvas at display width 1280; zoomed fine-line contrast "+nativeContrast.ToString("F1")+" vs legacy "+oldContrast.ToString("F1")+"; portrait follows physical display height.\n");
  }
  static double PreviewContrast(BitmapSource image){var pixels=new byte[512*4];image.CopyPixels(new Int32Rect((image.PixelWidth-512)/2,image.PixelHeight/2,512,1),pixels,512*4,0);double average=0,sum=0;for(int i=0;i<512;i++)average+=pixels[i*4];average/=512;for(int i=0;i<512;i++)sum+=Math.Pow(pixels[i*4]-average,2);return Math.Sqrt(sum/512);}
  public async Task VerifyInterface(){
   string folder=Path.Combine(Media.Root,"bin","editor-test");await Task.Run(()=>VerifyPreviewDetail(folder));await Load(Path.Combine(folder,"project.dogscwin"));
   if(Doc==null)throw new Exception("项目未能加载");int count=Doc.Cuts.Count;Seek(1);Find<Button>("Split").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Cuts.Count!=count+1)throw new Exception("分割按钮未生效");
   Find<Button>("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Cuts.Count!=count)throw new Exception("撤销未恢复片段");
   Find<Button>("Redo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Cuts.Count!=count+1)throw new Exception("重做未恢复分割");History(false);
   Seek(1);int zoomCount=Doc.Zooms.Count;Find<Button>("AddZoom").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Zooms.Count!=zoomCount+1)throw new Exception("手动缩放未添加");History(false);
   Seek(0);audio.Volume=0;Doc.Style.Volume=0;Play();await Task.Delay(1200);if(position<.2)throw new Exception("播放头未前进");Pause();Doc.Style.Volume=1;Seek(0);await RequestPreview();await Task.Delay(700);
   tab="画面";selectedCut=selectedZoom=selectedScreen=-1;BuildRail();BuildInspector();dirty=false;Update();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","editor-preview.png"));
   var export=new ExportWindow(this,Doc,preview.Source);export.Show();await Task.Delay(150);UI.SaveImage((FrameworkElement)export.Content,Path.Combine(Media.Root,"bin","export-preview-v2.png"));export.Close();
   var recording=new RecorderWindow(this);recording.Show();await Task.Delay(150);UI.SaveImage((FrameworkElement)recording.Content,Path.Combine(Media.Root,"bin","recorder-preview.png"));await recording.VerifyCapture();
   File.WriteAllText(Path.Combine(folder,"interface-results.txt"),"PASS\nActual UI commands: load, split, undo, redo, add manual zoom, playback advance, pause, seek; editor/export/recorder rendered.\nNew recorder captured only a synthetic test window, stopped, saved a project and reopened it in the editor. No desktop or microphone captured.\n");
  }
 }
}
