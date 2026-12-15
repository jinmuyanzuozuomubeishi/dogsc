using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DogSC.Replica {
 public sealed class ProjectMedia {
  public string Id, Name, Kind, FileName, PortablePath;
  public DownloadedMediaSource RemoteSource;
  // A placed clip still owns the portable source even when its card is removed.
  public bool HiddenFromBin;
 }

 public partial class Studio {
  const string VideoLayerEditorTab="\u53e0\u5c42\u89c6\u9891";
  string selectedVideoLayerId;

  VideoClip SelectedVideoLayer {get{
   return Doc!=null&&tab==VideoLayerEditorTab&&selectedCut<0&&selectedOverlay<0&&selectedZoom<0&&selectedScreen<0?
    Doc.VideoClips.FirstOrDefault(v=>v.Id==selectedVideoLayerId&&!v.IsCamera):null;
  }}

  void SelectVideoLayer(string id,double time,bool keepGroup=false){
   if(Doc==null||!Doc.VideoClips.Any(v=>v.Id==id&&!v.IsCamera))return;
   if(!keepGroup)primaryClipboardExtras.Clear();
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedCameraMoveId=null;
   selectedVideoLayerId=id;tab=VideoLayerEditorTab;
   Seek(time);BuildRail();BuildInspector();
  }

  bool SplitSelectedVideoLayer(){
   var clip=SelectedVideoLayer;
   return clip!=null&&SplitVideoLayer(clip,MotionPlayheadCutTime(),false);
  }
  bool SplitVideoLayer(VideoClip clip,double at,bool preservePlayhead){
   double left=at-clip.Start,right=clip.End-at;
   if(!CanSplitPostClip(clip.Start,clip.End,at)){
    Status(AgentUi("Place the playhead inside the video clip.","请把播放头放在叠加视频片段内。"));
    return true;
   }
   string id=clip.Id,tailId=Guid.NewGuid().ToString("N");
   CommitParity(new Dictionary<string,object>(),draft=>{
    var head=draft.VideoClips.Single(v=>v.Id==id);
    var tail=head.Copy();
    tail.Id=tailId;tail.Start=at;tail.Duration=right;
    tail.SourceStart+=left*head.PlaybackRate;
    head.Duration=left;
    var order=draft.VisualLayerKeys().ToList();
    draft.VideoClips.Add(tail);
    order.Insert(order.IndexOf("v:"+id)+1,"v:"+tailId);
    draft.SetVisualLayerKeys(order);
   });
   SelectVideoLayer(tailId,preservePlayhead?position:at);
   return true;
  }

  bool DeleteSelectedVideoLayer(){
   var clip=SelectedVideoLayer;
   if(clip==null)return false;
   string id=clip.Id;
   CommitParity(new Dictionary<string,object>(),doc=>doc.VideoClips.RemoveAll(v=>v.Id==id&&!v.IsCamera));
   selectedVideoLayerId=null;
   return true;
  }

  enum VideoLayerGesture { Move, In, Out }

  sealed class VisualRowDrop {
   internal string Lane;
   internal double Row;
   internal int NewDirection;
  }

  Func<MouseEventArgs,Point> visualDragTestPosition;
  Point VisualDragPointer(MouseEventArgs e){
   return visualDragTestPosition==null?e.GetPosition(timeline):visualDragTestPosition(e);
  }

  VisualRowDrop FindVisualRowDrop(double origin,double target){
   if(Math.Abs(target-origin)<=8||projectVisualDropRows.Count==0||target<RecordingLaneBottom)return null;
   foreach(var row in projectVisualDropRows)
    if(target>=row.Value.Item1&&target<row.Value.Item2)return new VisualRowDrop{Lane=row.Key,Row=row.Value.Item1};
   double top=projectVisualDropRows.Values.Min(row=>row.Item1);
   double end=projectVisualDropRows.Values.Max(row=>row.Item2);
   if(target<top)return new VisualRowDrop{Row=Math.Max(RecordingLaneBottom,top-40),NewDirection=1};
   if(hasMoreVisualLayers)return null;
   if(target>=end&&target<end+40)return new VisualRowDrop{Row=end,NewDirection=-1};
   return null;
  }

  void MoveExistingVisual(string key,double original,double duration,double desired,VisualRowDrop drop){
   if(!Doc.VisualLayerKeys().Contains(key))return;
   double start=Math.Abs(desired-original)<1e-7?original:EditDocument.Clamp(desired,0,Math.Max(0,Doc.Length-duration));
   bool changesLane=drop!=null&&(drop.NewDirection!=0||drop.Lane!=Doc.VisualTimelineLane(key));
   if(!changesLane&&Math.Abs(start-original)<1e-7)return;
   string id=key.Substring(2);
   string lane=changesLane?VisualDropLane(key,drop):null;
   CommitParity(new Dictionary<string,object>(),draft=>{
    ShiftSelectedTimelineCompanions(draft,id,start-original);
    switch(key[0]){
     case 's':
      var sticker=draft.Overlays.Single(item=>item.Id==id);
      sticker.Start=start;sticker.End=start+duration;
      if(changesLane)sticker.TimelineLane=lane;
      break;
     case 'v':
      var video=draft.VideoClips.Single(item=>item.Id==id);
      video.Start=start;
      if(changesLane)video.TimelineLane=lane;
      break;
     default:
      var motion=draft.MotionClips.Single(item=>item.Id==id);
      motion.Start=start;
      if(changesLane)motion.TimelineLane=lane;
      break;
    }
    if(changesLane)ApplyVisualDropOrder(draft,key,lane,drop.NewDirection);
   });
  }

  static string VisualDropLane(string key,VisualRowDrop drop){
   return drop.NewDirection==0?drop.Lane:key.Substring(0,2)+"row-"+Guid.NewGuid().ToString("N");
  }

  static void ApplyVisualDropOrder(EditDocument draft,string key,string lane,int direction){
   if(direction==0){draft.StackVisualDrop(key,lane);return;}
   var order=draft.VisualLayerKeys().Where(item=>item!=key).ToList();
   order.Insert(direction>0?order.Count:0,key);
   draft.SetVisualLayerKeys(order);
  }

  void ApplyVisualDragPreview(EditDocument draft){
   if(groupDragPreviewKey==null||groupDragPreviewDrop==null)return;
   string key=groupDragPreviewKey,id=key.Substring(2);
   var drop=groupDragPreviewDrop;
   string lane=drop.NewDirection==0?drop.Lane:key.Substring(0,2)+"row-preview";
   if(key[0]=='s')draft.Overlays.Single(item=>item.Id==id).TimelineLane=lane;
   else if(key[0]=='v')draft.VideoClips.Single(item=>item.Id==id).TimelineLane=lane;
   else draft.MotionClips.Single(item=>item.Id==id).TimelineLane=lane;
   ApplyVisualDropOrder(draft,key,lane,drop.NewDirection);
  }

  bool IsTimelineGroupDrag(string id){
   return primaryClipboardExtras.Count>1&&primaryClipboardExtras.Contains(id);
  }

  EditDocument groupDragPreviewProject;
  string groupDragPreviewId;
  double groupDragPreviewDelta;
  string groupDragPreviewKey;
  VisualRowDrop groupDragPreviewDrop;

  void ClearGroupDragPreview(){
   if(groupDragPreviewProject==null)return;
   groupDragPreviewProject=null;groupDragPreviewId=null;groupDragPreviewKey=null;groupDragPreviewDrop=null;
   RefreshPreview();
  }

  void PreviewTimelineCompanions(string active,double delta,double pixels,string visualKey=null,VisualRowDrop drop=null){
   bool grouped=IsTimelineGroupDrag(active);
   if(drop!=null&&drop.NewDirection==0&&drop.Lane==Doc.VisualTimelineLane(visualKey))drop=null;
   if(!grouped&&drop==null){
    if(groupDragPreviewId==active)ClearGroupDragPreview();
    return;
   }
   var positions=new Dictionary<string,double>(StringComparer.Ordinal);
   Action<string,double,double> add=(id,start,end)=>{
    if(grouped&&id!=active&&primaryClipboardExtras.Contains(id))
     positions[id]=(Math.Abs(delta)<1e-7?start:EditDocument.Clamp(start+delta,0,Math.Max(0,Doc.Length-(end-start))))*pixels;
   };
   foreach(var clip in Doc.VideoClips.Where(item=>!item.IsCamera))add(clip.Id,clip.Start,clip.End);
   foreach(var clip in Doc.MotionClips.Where(ProjectMotion.CanReorder))add(clip.Id,clip.Start,clip.End);
   foreach(var clip in Doc.AudioClips.Where(FlexibleProjectAudio))add(clip.Id,clip.Start,clip.End);
   foreach(var clip in Doc.Overlays)add(clip.Id,clip.Start,clip.End);
   foreach(var cue in Doc.Subtitles){
    add(cue.Id,cue.Start,cue.End);
    if(positions.ContainsKey(cue.Id)){positions["subtitle:"+cue.Id]=positions[cue.Id];positions.Remove(cue.Id);}
   }
   foreach(var bar in timeline.Children.OfType<Border>()){
    var id=bar.Tag as string;double x;
    if(id!=null&&positions.TryGetValue(id,out x))Canvas.SetLeft(bar,x);
   }
   if(Math.Abs(delta)<1e-7&&drop==null)ClearGroupDragPreview();
   else if(groupDragPreviewProject!=Doc||groupDragPreviewId!=active||Math.Abs(groupDragPreviewDelta-delta)>1e-7||
    groupDragPreviewKey!=visualKey||!SameVisualPreviewDrop(groupDragPreviewDrop,drop)){
    groupDragPreviewProject=Doc;groupDragPreviewId=active;groupDragPreviewDelta=delta;
    groupDragPreviewKey=visualKey;groupDragPreviewDrop=drop;
    RefreshPreview();
   }
  }

  static bool SameVisualPreviewDrop(VisualRowDrop first,VisualRowDrop second){
   return ReferenceEquals(first,second)||first!=null&&second!=null&&first.Lane==second.Lane&&first.NewDirection==second.NewDirection;
  }

  void ShiftSelectedTimelineCompanions(EditDocument draft,string active,double delta,bool includeActive=false){
   bool grouped=IsTimelineGroupDrag(active);
   if((!grouped&&!includeActive)||Math.Abs(delta)<1e-7)return;
   Func<string,bool> selected=id=>id==active?includeActive:grouped&&primaryClipboardExtras.Contains(id);
   Func<double,double,double> move=(start,duration)=>EditDocument.Clamp(start+delta,0,Math.Max(0,draft.Length-duration));
   foreach(var clip in draft.VideoClips.Where(item=>!item.IsCamera&&selected(item.Id)))clip.Start=move(clip.Start,clip.Duration);
   foreach(var clip in draft.MotionClips.Where(item=>ProjectMotion.CanReorder(item)&&selected(item.Id)))clip.Start=move(clip.Start,clip.Duration);
   foreach(var clip in draft.AudioClips.Where(item=>!item.FollowsRecording&&selected(item.Id)&&
    !draft.MotionClips.Any(m=>m.AudioId==item.Id)))clip.Start=move(clip.Start,clip.Duration);
   foreach(var clip in draft.Overlays.Where(item=>selected(item.Id))){
    double duration=clip.End-clip.Start;
    clip.Start=move(clip.Start,duration);clip.End=clip.Start+duration;
   }
   foreach(var cue in draft.Subtitles.Where(item=>selected(item.Id))){
    double duration=cue.End-cue.Start;
    cue.Start=move(cue.Start,duration);cue.End=cue.Start+duration;
   }
   draft.Subtitles.Sort((left,right)=>left.Start.CompareTo(right.Start));
  }

  // Each drag is calculated from the unchanged clip, not from a rounded previous event.
  static Tuple<double,double,double> DragVideoLayerTiming(VideoClip clip,VideoLayerGesture mode,double delta,double programme){
   double start=clip.Start,from=clip.SourceStart,length=clip.Duration,speed=clip.PlaybackRate;
   double minimum=Math.Min(length,.05/speed);
   if(mode==VideoLayerGesture.Move){
    start=EditDocument.Clamp(start+delta,0,Math.Max(0,programme-length));
   }else if(mode==VideoLayerGesture.In){
    double shift=EditDocument.Clamp(delta,Math.Max(-start,-from/speed),length-minimum);
    start+=shift;from=Math.Max(0,from+shift*speed);length-=shift;
   }else{
    double limit=Math.Min(programme-start,(clip.SourceDuration-from)/speed);
    length=EditDocument.Clamp(length+delta,minimum,Math.Max(minimum,limit));
   }
   return Tuple.Create(start,from,length);
  }

  void CommitVideoLayerTiming(string id,double start,double source,double duration){
   CommitParity(new Dictionary<string,object>(),doc=>{
    var changed=doc.VideoClips.Single(v=>v.Id==id&&!v.IsCamera);
    changed.Start=start;changed.SourceStart=source;changed.Duration=duration;
   });
  }

  void AddVideoLayerGesture(VideoClip clip,Border bar,double pixels,double y,bool selected){
   double x=clip.Start*pixels;
   double grip=Math.Min(7,bar.Width/3);
   AddVideoLayerThumb(clip,bar,pixels,x,y,bar.Width,VideoLayerGesture.Move);
   if(selected){
    AddVideoLayerThumb(clip,bar,pixels,x,y,grip,VideoLayerGesture.In);
    AddVideoLayerThumb(clip,bar,pixels,x+bar.Width-grip,y,grip,VideoLayerGesture.Out);
   }
  }

  void AddVideoLayerThumb(VideoClip clip,Border bar,double pixels,double x,double y,double width,VideoLayerGesture mode){
   var body=mode==VideoLayerGesture.Move;
   var thumb=new Thumb{Width=width,Height=bar.Height,Focusable=false,Tag=clip.Id,
    Name=body?"MoveVideoLayer":mode==VideoLayerGesture.In?"TrimVideoLayerIn":"TrimVideoLayerOut",
    Cursor=body?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.SizeWE,
    ToolTip=body?"\u62d6\u52a8\u79fb\u52a8\u53e0\u5c42":mode==VideoLayerGesture.In?"\u62d6\u52a8\u88c1\u526a\u7247\u5934":"\u62d6\u52a8\u88c1\u526a\u7247\u5c3e"};
   var face=new FrameworkElementFactory(typeof(Border));
   face.SetValue(Border.BackgroundProperty,body?Brushes.Transparent:UI.Brush(dark?"#ADCAFF":"#5277AF"));
   thumb.Template=new ControlTemplate(typeof(Thumb)){VisualTree=face};
   Canvas.SetLeft(thumb,x);Canvas.SetTop(thumb,y);timeline.Children.Add(thumb);
   string revision=null;
   Tuple<double,double,double> next=null;
   double click=clip.Start,downX=x,downY=y;
   thumb.DragStarted+=(s,e)=>{
    if(ProjectMediaPlacementBusy||!Doc.VideoClips.Contains(clip))return;
    revision=ParityRevision;next=null;var at=System.Windows.Input.Mouse.GetPosition(timeline);downX=at.X;downY=at.Y;
    click=clip.Start+EditDocument.Clamp(e.HorizontalOffset/pixels,0,clip.Duration);
   };
   thumb.DragDelta+=(s,e)=>{
    if(revision==null||revision!=ParityRevision)return;
    // Thumb is stationary while the separate video bar shows the draft.
    double dx=e.HorizontalChange;
    var drop=body?FindVisualRowDrop(y+bar.Height/2,y+bar.Height/2+e.VerticalChange):null;
    if(Math.Abs(dx)<SystemParameters.MinimumHorizontalDragDistance&&next==null&&drop==null)return;
    double seconds=dx/pixels;
    if(snap)seconds=Math.Round(seconds*Doc.FrameRate)/Doc.FrameRate;
    next=DragVideoLayerTiming(clip,mode,seconds,Doc.Length);
    Canvas.SetLeft(bar,next.Item1*pixels);bar.Width=Math.Max(3,next.Item3*pixels-3);
    if(body)PreviewTimelineCompanions(clip.Id,next.Item1-clip.Start,pixels,"v:"+clip.Id,drop);
    if(body)Canvas.SetTop(bar,drop==null?y:drop.Row+3);
   };
   thumb.DragCompleted+=(s,e)=>{
    if(revision==null)return;
    if(body)ClearGroupDragPreview();
    var at=System.Windows.Input.Mouse.GetPosition(timeline);
    bool valid=revision==ParityRevision&&timeline.Children.Contains(bar)&&!ProjectMediaPlacementBusy;
    revision=null;
    if(!valid||e.Canceled){
     if(timeline.Children.Contains(bar)){
      Canvas.SetLeft(bar,clip.Start*pixels);bar.Width=Math.Max(3,clip.Duration*pixels-3);
      Canvas.SetTop(bar,y);
      if(body)PreviewTimelineCompanions(clip.Id,0,pixels);
     }
     return;
    }
    try{
     if(body&&!IsTimelineGroupDrag(clip.Id)&&IsVisualTransferDrop(false,downY,at.X,at.Y,timeline.Width,timeline.Height)){
      ChangeVideoTrack(clip.Id,true,VisualTransferTime(clip.Start,downX,at.X,pixels));return;
     }
     var drop=body?FindVisualRowDrop(y+bar.Height/2,y+bar.Height/2+e.VerticalChange):null;
     if(drop!=null||body&&next!=null&&IsTimelineGroupDrag(clip.Id)){
      MoveExistingVisual("v:"+clip.Id,clip.Start,clip.Duration,next==null?clip.Start:next.Item1,drop);
      SelectVideoLayer(clip.Id,next==null?clip.Start:next.Item1,IsTimelineGroupDrag(clip.Id));return;
     }
     if(next!=null&&(Math.Abs(next.Item1-clip.Start)+Math.Abs(next.Item2-clip.SourceStart)+Math.Abs(next.Item3-clip.Duration)>1e-7)){
      CommitVideoLayerTiming(clip.Id,next.Item1,next.Item2,next.Item3);
      SelectVideoLayer(clip.Id,next.Item1);
     }else SelectVideoLayer(clip.Id,click);
    }catch(Exception ex){DrawTimeline();Error(ex);}
   };
  }

  TextBox VideoLayerEditNumber(string name,string label,double value){
   var row=new DockPanel{Margin=new Thickness(0,5,0,5)};
   var box=UI.Pill(Window,value.ToString("0.######",CultureInfo.InvariantCulture),88);
   box.Name=name;
   System.Windows.Automation.AutomationProperties.SetName(box,label);
   DockPanel.SetDock(box,Dock.Right);row.Children.Add(box);
   row.Children.Add(UI.Text(label,13));
   inspector.Children.Add(row);
   return box;
  }

  void CommitVideoLayerLayout(string id,double x,double y,double width){
   CommitParity(new Dictionary<string,object>(),doc=>{
    var layer=doc.VideoClips.Single(v=>v.Id==id&&!v.IsCamera);
    layer.X=x;layer.Y=y;layer.Width=width;
   });
  }

  bool DrawSelectedVideoLayerCanvasGuide(){
   var clip=SelectedVideoLayer;
   if(clip==null||position<clip.Start||position>=clip.End)return false;
   var stage=Find<Grid>("Stage");
   double aspect=SceneLayout.Aspect(Doc);
   double width=Math.Min(stage.ActualWidth,stage.ActualHeight*aspect),height=width/aspect;
   if(width<1||height<1)return false;
   AddVideoLayerCanvasGuide(clip,new Rect((stage.ActualWidth-width)/2,(stage.ActualHeight-height)/2,width,height));
   return true;
  }

  void AddVideoLayerCanvasGuide(VideoClip clip,Rect frame){
   double aspect=(double)clip.SourceHeight/clip.SourceWidth;
   var highlight=UI.Brush("#42B49A");
   var border=new Border{Name="VideoLayerCanvasOutline",BorderBrush=highlight,BorderThickness=new Thickness(1.5),IsHitTestVisible=false};
   overlayGuides.Children.Add(border);
   double x=clip.X,y=clip.Y,width=clip.Width;
   Action draw=()=>{
    var r=ProjectVideo.LayerRectangle(frame.Width,frame.Height,x,y,width,aspect);
    Canvas.SetLeft(border,frame.Left+r.Left);Canvas.SetTop(border,frame.Top+r.Top);
    border.Width=r.Width;border.Height=r.Height;
   };
   draw();
   var original=new Rect(Canvas.GetLeft(border),Canvas.GetTop(border),border.Width,border.Height);
   foreach(bool resize in new[]{false,true}){
    var box=resize?new Rect(original.Right-7,original.Bottom-7,14,14):original;
    var handle=new Thumb{Name=resize?"ResizeVideoLayerCanvas":"MoveVideoLayerCanvas",Width=box.Width,Height=box.Height,
     Cursor=resize?System.Windows.Input.Cursors.SizeNWSE:System.Windows.Input.Cursors.SizeAll,
     ToolTip=resize?"\u7b49\u6bd4\u7f29\u653e":"\u79fb\u52a8\u53e0\u5c42\u89c6\u9891",Focusable=false};
    var face=new FrameworkElementFactory(typeof(Border));
    face.SetValue(Border.BackgroundProperty,resize?highlight:Brushes.Transparent);
    handle.Template=new ControlTemplate(typeof(Thumb)){VisualTree=face};
    Canvas.SetLeft(handle,box.Left);Canvas.SetTop(handle,box.Top);overlayGuides.Children.Add(handle);
    string revision=null;
    handle.DragStarted+=(s,e)=>{
     if(!ProjectMediaPlacementBusy&&SelectedVideoLayer==clip)revision=ParityRevision;
    };
    handle.DragDelta+=(s,e)=>{
     if(revision==null||revision!=ParityRevision)return;
     if(resize){
      double projected=(e.HorizontalChange+aspect*e.VerticalChange)/(1+aspect*aspect);
      width=EditDocument.Clamp(clip.Width+2*projected/frame.Width,.02,1.5);
     }else{
      x=EditDocument.Clamp(clip.X+e.HorizontalChange/frame.Width,0,1);
      y=EditDocument.Clamp(clip.Y+e.VerticalChange/frame.Height,0,1);
     }
     draw();
    };
    handle.DragCompleted+=(s,e)=>{
     if(revision==null)return;
     bool valid=!e.Canceled&&revision==ParityRevision&&SelectedVideoLayer==clip&&!ProjectMediaPlacementBusy;
     revision=null;
     if(!valid||Math.Abs(x-clip.X)+Math.Abs(y-clip.Y)+Math.Abs(width-clip.Width)<1e-7){
      x=clip.X;y=clip.Y;width=clip.Width;
      draw();return;
     }
     try{CommitVideoLayerLayout(clip.Id,x,y,width);}
     catch(Exception ex){x=clip.X;y=clip.Y;width=clip.Width;draw();Error(ex);}
    };
   }
  }

  void BuildVideoLayerLayoutInspector(string id,VideoClip clip){
   Section("\u753b\u9762\u4f4d\u7f6e\u548c\u5927\u5c0f");
   var x=VideoLayerEditNumber("VideoLayerX","\u6c34\u5e73\u4e2d\u5fc3 / %",clip.X*100);
   var y=VideoLayerEditNumber("VideoLayerY","\u5782\u76f4\u4e2d\u5fc3 / %",clip.Y*100);
   var width=VideoLayerEditNumber("VideoLayerWidth","\u53e0\u5c42\u5bbd\u5ea6 / %",clip.Width*100);
   var feedback=UI.Text("",12,"#B96838");
   Action apply=()=>{
    var selected=SelectedVideoLayer;
    if(selected==null||selected.Id!=id)return;
    double px,py,pw;
    if(!ReadVideoLayerNumber(x.Text,out px)||!ReadVideoLayerNumber(y.Text,out py)||!ReadVideoLayerNumber(width.Text,out pw)||
      px<0||px>100||py<0||py>100||pw<2||pw>150){
     feedback.Text="\u4f4d\u7f6e\u9700\u5728 0\uff5e100%\uff0c\u5bbd\u5ea6\u9700\u5728 2\uff5e150%\u3002";return;
    }
    px/=100;py/=100;pw/=100;
    if(Math.Abs(px-selected.X)+Math.Abs(py-selected.Y)+Math.Abs(pw-selected.Width)<1e-7){feedback.Text="";return;}
    try{CommitVideoLayerLayout(id,px,py,pw);}
    catch(Exception ex){feedback.Text=ex.Message;}
   };
   var applyButton=UI.Button("\u5e94\u7528\u753b\u9762\u4f4d\u7f6e\u548c\u5927\u5c0f",apply);
   applyButton.Name="ApplyVideoLayerLayout";inspector.Children.Add(applyButton);
   inspector.Children.Add(feedback);
  }

  const string MotionLayerTab="HTML \u52a8\u6548";
  string selectedMotionLayerId;

  void SelectMotionLayer(string id){
   var clip=Doc==null?null:Doc.MotionClips.FirstOrDefault(m=>m.Id==id&&m.MainId==null);
   if(clip==null)return;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   selectedCameraMoveId=null;
   selectedMotionLayerId=id;tab=MotionLayerTab;
   Seek(clip.Start+Math.Min(.05,clip.Duration/2));BuildRail();BuildInspector();
  }

  void BuildMotionLayerInspector(){
   var clip=Doc.MotionClips.FirstOrDefault(m=>m.Id==selectedMotionLayerId&&m.MainId==null);
   if(clip==null){Note("\u8bf7\u9009\u4e2d\u65f6\u95f4\u7ebf\u4e0a\u7684\u72ec\u7acb HTML \u52a8\u6548\u3002");return;}
   Section(clip.Name);
   Section(AgentUi("Layout","布局"));
   PositionPad(clip.X,clip.Y,(x,y)=>{clip.X=x;clip.Y=y;});
   Slider(AgentUi("Size","大小"),Math.Min(.05,clip.Width),ProjectMotion.MaxWidth,clip.Width,"×",value=>clip.Width=value);
   var restore=InspectorAction("undo",AgentUi("Restore template layout and duration","恢复模板布局与时长"),()=>{
    try{RestoreMotionTemplate(clip.Id);}catch(Exception ex){Error(ex);}
   });
   restore.Name="RestoreMotionTemplate";
   inspector.Children.Add(restore);
   Section(AgentUi("Appearance","外观"));
   Percent(AgentUi("Opacity","不透明度"),0,1,clip.Opacity,value=>clip.Opacity=value);
   var soundtrack=Doc.AudioClips.FirstOrDefault(audio=>audio.Id==clip.AudioId);
   if(soundtrack!=null){
    Section(AgentUi("Sound","声音"));
    Percent(AgentUi("Volume","音量"),0,1,soundtrack.Volume,value=>soundtrack.Volume=value);
   }
   if(ProjectMotion.CanReorder(clip)){
    inspector.Children.Add(UI.Button(AgentUi("Move to main track","移到主轨"),()=>ChangeMotionTrack(clip.Id,true)));
    BuildPlacedLayerOrderInspector("m:"+clip.Id);
    AddMotionElementInspector(clip);
   }
   AddMotionParameterInspector(clip);
   var remove=InspectorAction("trash",AgentUi("Delete motion","删除动效"),()=>DeleteSelectedMotionLayer());
   remove.Name="DeleteMotionLayer";
   inspector.Children.Add(remove);
  }

  bool DeleteSelectedMotionLayer(){
   if(tab!=MotionLayerTab)return false;
   var clip=Doc.MotionClips.FirstOrDefault(m=>m.Id==selectedMotionLayerId&&m.MainId==null);
   if(clip==null)return false;
   if(McpEditorBusy()||ActiveRecordingCrop!=null)return true;
   var args=new Dictionary<string,object>{{"ids",new System.Collections.ArrayList{clip.Id}}};
   try{
    CommitParity(args,draft=>EditParityTimeline(draft,"timeline_remove",args));
    primaryClipboardExtras.Clear();
    ShowProgramInspector();
   }catch(Exception ex){Error(ex);}
   return true;
  }

  void AddMotionParameterInspector(HtmlMotionClip clip){
   Dictionary<string,object> declared;
   try{declared=MotionScriptValue(clip.Html,"dogsc-params") as Dictionary<string,object>;}
   catch(ArgumentException){return;}
   catch(InvalidOperationException){return;}
   if(declared==null)return;
   var fields=declared.Where(p=>p.Value is string||p.Value is bool||MotionParameterNumber(p.Value)).ToArray();
   if(fields.Length==0)return;
   Section(AgentUi("Motion parameters","动效参数"));
   var project=Doc;
   foreach(var field in fields){
    string key=field.Key;
    object current;
    if(!clip.Properties.TryGetValue(key,out current))current=field.Value;
    Action<object> change=value=>{
     if(Doc!=project||!Doc.MotionClips.Contains(clip))return;
     object previous;
     bool overridden=clip.Properties.TryGetValue(key,out previous);
     if(value==null?!overridden:Equals(value,overridden?previous:field.Value))return;
     Checkpoint();
     if(value==null)clip.Properties.Remove(key);
     else clip.Properties[key]=value;
     Changed();
    };
    if(field.Value is bool){
     var check=new CheckBox{Content=key,IsChecked=Equals(current,true),Tag="motion-param:"+key};
     check.Click+=(s,e)=>change(check.IsChecked==true);
     inspector.Children.Add(check);
     continue;
    }
    if(MotionParameterColor(field.Value as string)){
     ColorButton(key,MotionParameterColor(current as string)?(string)current:"#FFFFFF",value=>clip.Properties[key]=value);
     continue;
    }
    bool number=MotionParameterNumber(field.Value);
    string display=number?(MotionParameterNumber(current)?Convert.ToString(current,CultureInfo.InvariantCulture):"0"):(current as string??"");
    var row=new DockPanel{Margin=new Thickness(0,5,0,5)};
    var box=UI.Pill(Window,display,number?80:150);
    box.Tag="motion-param:"+key;
    box.ToolTip=AgentUi("Press Enter or leave the field to apply.","按 Enter 或离开输入框应用。");
    var label=UI.Text(key,13,"#63696D");
    System.Windows.Automation.AutomationProperties.SetLabeledBy(box,label);
    DockPanel.SetDock(box,Dock.Right);
    row.Children.Add(box);row.Children.Add(label);
    inspector.Children.Add(row);
    box.LostKeyboardFocus+=(s,e)=>{
     if(box.Text==display)return;
     if(number){
      double value;
      if(!Double.TryParse(box.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||!EditDocument.Finite(value)){
       box.Text=display;return;
      }
      if(!MotionParameterNumber(current)||value!=Convert.ToDouble(current,CultureInfo.InvariantCulture))change(value);
      current=value;
      display=value.ToString("G",CultureInfo.InvariantCulture);
     }else{
      change(box.Text.Length==0?null:box.Text);
      display=box.Text.Length==0?(string)field.Value:box.Text;
     }
     box.Text=display;
    };
   }
  }

  static bool MotionParameterNumber(object value){
   return (value is int||value is long||value is decimal||value is double)&&EditDocument.Finite(Convert.ToDouble(value,CultureInfo.InvariantCulture));
  }

  static bool MotionParameterColor(string value){
   return value!=null&&value.Length==7&&ValidMotionHex(value);
  }

  sealed class MotionElementInspection {
   internal EditDocument Document;
   internal string Revision,ClipId,MainId;
   internal double Time;
   internal System.Drawing.Size Pixels;
   internal System.Windows.Size CssViewport;
   internal System.Drawing.RectangleF Layer;
   internal CanvasCrop Crop;
   internal ScreenProjection Projection;
  }

  MotionElementInspection motionInspection;
  Popup motionTextPopup;
  Action openMotionTextOnRelease;
  ComboBox motionElements;
  TextBlock motionElementStatus;
  Action updateMotionTextStyle;
  FrameworkElement motionElementGuide;
  FrameworkElement motionElementHandle;
  readonly HashSet<string> motionSelectedKeys=new HashSet<string>(StringComparer.Ordinal);
  readonly Dictionary<string,FrameworkElement> motionGuides=new Dictionary<string,FrameworkElement>();
  readonly Dictionary<string,FrameworkElement> motionHandles=new Dictionary<string,FrameworkElement>();
  bool syncingMotionSelection;
  MotionDrag motionElementDrag;
  MotionMarquee motionMarquee;
  sealed class MotionMarquee {
   internal MotionElementInspection Sample;
   internal Grid Stage;
   internal Point Start;
   internal Rect Preview;
   internal double Scale;
   internal Border Outline;
  }
  string motionKeyboardClipId;
  Task motionKeyboardWork;
  sealed class MotionDrag {
   internal MotionElementInspection Sample;
   internal string Key;
   internal KeyValuePair<Dictionary<string,object>,FrameworkElement>[] Guides;
   internal Point Start,SelectionCenter;
   internal System.Windows.Shapes.Line HorizontalSnap,VerticalSnap;
   internal double CanvasScale,Left,Top;
   internal Vector Offset,CssOffset;
  }

  void ResetMotionInspection(){
   motionKeyboardClipId=null;
   ClearMotionInspection();
   motionElements=null;motionElementStatus=null;updateMotionTextStyle=null;
  }

  void ClearMotionInspection(){
   motionInspection=null;
   openMotionTextOnRelease=null;
   if(motionTextPopup!=null){
    var popup=motionTextPopup;motionTextPopup=null;popup.IsOpen=false;
   }
   motionSelectedKeys.Clear();
   if(motionElements!=null&&motionElements.ItemsSource!=null)motionElements.ItemsSource=null;
   if(updateMotionTextStyle!=null)updateMotionTextStyle();
   HideMotionElementGuide();
  }

  void HideMotionElementGuide(){
   CancelMotionMarquee();
   CancelMotionElementDrag();
   foreach(var handle in motionHandles.Values)overlayGuides.Children.Remove(handle);
   foreach(var guide in motionGuides.Values)overlayGuides.Children.Remove(guide);
   motionHandles.Clear();motionGuides.Clear();
   motionElementHandle=null;motionElementGuide=null;
  }

  bool CurrentMotionInspection(MotionElementInspection sample){
   return sample!=null&&ReferenceEquals(Doc,sample.Document)&&!playing&&!closing&&!visibleHover.HasValue&&
    (sample.MainId==null?tab==MotionLayerTab&&selectedMotionLayerId==sample.ClipId:
     selectedCut>=0&&selectedCut<Doc.Cuts.Count&&Doc.Cuts[selectedCut].Id==sample.MainId&&Doc.CutAt(position).Id==sample.MainId)&&
    position==sample.Time&&
    ParityRevision==sample.Revision&&PreviewSize(Doc)==sample.Pixels;
  }

  void ClearStaleMotionInspection(){
   if(motionInspection==null||CurrentMotionInspection(motionInspection))return;
   ClearMotionInspection();
   if(motionElementStatus!=null)motionElementStatus.Text=AgentUi("Frame changed. Inspect again.","\u753b\u9762\u5df2\u53d8\uff0c\u8bf7\u91cd\u65b0\u67e5\u770b\u5143\u7d20\u3002");
  }

  void AddMotionElementInspector(HtmlMotionClip clip){
   Section(AgentUi("HTML elements","HTML \u5143\u7d20"));
   var list=new ComboBox{Name="MotionElementList",DisplayMemberPath="Value",MinWidth=115};
   motionElements=list;
   var status=UI.Text("",12,"#63696D");motionElementStatus=status;
   var button=UI.Button(AgentUi("Inspect current frame","\u67e5\u770b\u5f53\u524d\u5e27\u5143\u7d20"),()=>{});
   button.Name="InspectMotionElements";
   button.Click+=async (s,e)=>{
    button.IsEnabled=false;
    try{await InspectMotionElements(clip,list,status);}
    finally{button.IsEnabled=true;}
   };
   var textLabel=UI.Text(AgentUi("Text","文字"),12,"#63696D");
   var colorLabel=UI.Text(AgentUi("Text color (hex)","文字颜色（十六进制）"),12,"#63696D");
   var content=new TextBox{Name="MotionElementText",AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MaxHeight=100};
   var color=new TextBox{Name="MotionElementColor"};
   var fontLabel=UI.Text(AgentUi("Font (blank uses the template)","字体（留空使用模板字体）"),12,"#63696D");
   var font=new ComboBox{Name="MotionElementFont",IsEditable=true,IsTextSearchEnabled=true};
   font.DropDownOpened+=(s,e)=>{
    if(font.ItemsSource!=null)return;
    font.ItemsSource=Fonts.SystemFontFamilies.Select(f=>f.Source).OrderBy(f=>f,StringComparer.CurrentCultureIgnoreCase).ToArray();
   };
   var bold=new CheckBox{Name="MotionElementBold",Content=AgentUi("Bold","加粗")};
   var sizeLabel=UI.Text(AgentUi("Element size (25–300%)","元素大小（25–300%）"),12,"#63696D");
   var size=new TextBox{Name="MotionElementSize"};
   var rotationLabel=UI.Text(AgentUi("Rotation (−180–180°)","旋转（−180–180°）"),12,"#63696D");
   var rotation=new TextBox{Name="MotionElementRotation"};
   var opacityLabel=UI.Text(AgentUi("Opacity (0–100%)","不透明度（0–100%）"),12,"#63696D");
   var opacity=new TextBox{Name="MotionElementOpacity"};
   var radiusLabel=UI.Text(AgentUi("Corner radius (0–200 px)","圆角（0–200 像素）"),12,"#63696D");
   var radius=new TextBox{Name="MotionElementRadius"};
   var fillLabel=UI.Text(AgentUi("Fill color (hex)","填充颜色（十六进制）"),12,"#63696D");
   var fill=new TextBox{Name="MotionElementFill"};
   var strokeWidthLabel=UI.Text(AgentUi("Stroke width (0–24 px)","描边宽度（0–24 像素）"),12,"#63696D");
   var strokeWidth=new TextBox{Name="MotionElementStrokeWidth"};
   var strokeLabel=UI.Text(AgentUi("Stroke color (hex)","描边颜色（十六进制）"),12,"#63696D");
   var stroke=new TextBox{Name="MotionElementStroke"};
   var apply=UI.Button(AgentUi("Apply element style","应用元素样式"),()=>{});
   apply.Name="ApplyMotionElementText";
   var show=UI.Button(AgentUi("Show selected","显示所选"),()=>{});show.Name="ShowMotionElements";
   var reset=UI.Button(AgentUi("Reset selected","还原所选"),()=>{});reset.Name="ResetMotionElements";
   var resetAll=UI.Button(AgentUi("Reset all","全部还原"),()=>{});resetAll.Name="ResetAllMotionElements";
   var chooseImage=UI.Button(AgentUi("Replace image","替换图片"),()=>{});chooseImage.Name="ReplaceMotionElementImage";
   var resetImage=UI.Button(AgentUi("Restore original image","还原原图"),()=>{});resetImage.Name="ResetMotionElementImage";
   chooseImage.Visibility=resetImage.Visibility=Visibility.Collapsed;
   Action<string> replaceImage=async path=>{
    if(list!=motionElements||list.SelectedItem==null)return;
    try{await ReplaceMotionElementImage(motionInspection,MotionElementKey(list.SelectedItem),path);}
    catch(Exception ex){if(list==motionElements)status.Text=ex.Message;}
   };
   chooseImage.Click+=(s,e)=>{
    var picker=new Microsoft.Win32.OpenFileDialog{Filter="PNG, JPEG, WebP, GIF|*.png;*.jpg;*.jpeg;*.webp;*.gif",CheckFileExists=true};
    if(picker.ShowDialog(Window)==true)replaceImage(picker.FileName);
   };
   chooseImage.AllowDrop=true;
   chooseImage.DragOver+=(s,e)=>{
    var files=e.Data.GetData(DataFormats.FileDrop) as string[];
    e.Effects=files!=null&&files.Length==1&&IsMotionImagePath(files[0])?DragDropEffects.Copy:DragDropEffects.None;
    e.Handled=true;
   };
   chooseImage.Drop+=(s,e)=>{
    e.Handled=true;
    var files=e.Data.GetData(DataFormats.FileDrop) as string[];
    if(files!=null&&files.Length==1)replaceImage(files[0]);
   };
   resetImage.Click+=async (s,e)=>{
    if(list!=motionElements||!CurrentMotionInspection(motionInspection)||list.SelectedItem==null)return;
    string key=MotionElementKey(list.SelectedItem);
    var edit=CopyMotionElementPatch(clip,key);
    if(edit.Remove("image"))await CommitMotionElementEdits(clip,new Dictionary<string,Dictionary<string,object>>{{key,edit}},new[]{key},key);
   };
   show.IsEnabled=reset.IsEnabled=resetAll.IsEnabled=false;
   Func<Button,Task> restore=async action=>{
    if(list!=motionElements||!CurrentMotionInspection(motionInspection)||motionElementDrag!=null||motionMarquee!=null)return;
    var keys=motionSelectedKeys.ToArray();
    string primary=list.SelectedItem==null?null:MotionElementKey(list.SelectedItem);
    var changes=new Dictionary<string,Dictionary<string,object>>(StringComparer.Ordinal);
    foreach(var key in action==resetAll?clip.ElementEdits.Keys.ToArray():keys){
     if(!clip.ElementEdits.ContainsKey(key))continue;
     if(action!=show){changes.Add(key,new Dictionary<string,object>());continue;}
     var patch=CopyMotionElementPatch(clip,key);
     object hidden;
     if(patch.TryGetValue("hidden",out hidden)&&Equals(hidden,true)){
      patch["hidden"]=false;
      changes.Add(key,patch);
     }
    }
    if(changes.Count>0)await CommitMotionElementEdits(clip,changes,keys,primary);
   };
   foreach(var action in new[]{show,reset,resetAll})action.Click+=async (s,e)=>await restore((Button)s);
   var stylePanel=new StackPanel{Visibility=Visibility.Collapsed};
   var typography=new UIElement[]{textLabel,content,colorLabel,color,fontLabel,font,bold};
   var fillControls=new UIElement[]{fillLabel,fill};
   var shapeControls=new UIElement[]{radiusLabel,radius,strokeWidthLabel,strokeWidth,strokeLabel,stroke};
   foreach(var child in typography.Concat(fillControls).Concat(shapeControls)
    .Concat(new UIElement[]{sizeLabel,size,rotationLabel,rotation,opacityLabel,opacity,apply}))stylePanel.Children.Add(child);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(content,textLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(color,colorLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(font,fontLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(size,sizeLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(fill,fillLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(strokeWidth,strokeWidthLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(stroke,strokeLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(rotation,rotationLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(opacity,opacityLabel);
   System.Windows.Automation.AutomationProperties.SetLabeledBy(radius,radiusLabel);
   string currentText=null,currentColor=null,currentFont=null,currentSize=null,currentFill=null,currentStroke=null,currentStrokeWidth=null;
   string currentRotation=null,currentOpacity=null,currentRadius=null;
   bool currentBold=false;
   apply.Click+=async (s,e)=>{
    var sample=motionInspection;
    if(list!=motionElements||list.SelectedItem==null||!CurrentMotionInspection(sample)||
     motionSelectedKeys.Count==0||motionElementDrag!=null||motionMarquee!=null)return;
    string key=MotionElementKey(list.SelectedItem);
    bool changeSize=size.Visibility==Visibility.Visible&&size.Text.Trim()!=currentSize;
    int percent=100;
    if(changeSize&&!TryMotionStyleInteger(size.Text,25,300,out percent)){
     status.Text=AgentUi("Enter a whole-number size from 25 to 300.","元素大小请输入 25 到 300 的整数。");return;
    }
    if(motionSelectedKeys.Count>1){
     if(!changeSize)return;
     var keys=motionSelectedKeys.ToArray();
     var edits=new Dictionary<string,Dictionary<string,object>>(StringComparer.Ordinal);
     foreach(var id in keys){
      var patchForKey=CopyMotionElementPatch(clip,id);
      double scale=patchForKey.ContainsKey("scale")?McpNumber(patchForKey,"scale"):1;
      if(scale==percent/100d)continue;
      SetMotionElementScale(patchForKey,percent);
      edits.Add(id,patchForKey);
     }
     if(edits.Count==0)return;
     apply.IsEnabled=false;
     try{await CommitMotionElementEdits(clip,edits,keys,key);}
     finally{apply.IsEnabled=true;}
     return;
    }
    string hex=color.Text.Trim();
    string fillHex=fill.Text.Trim(),strokeHex=stroke.Text.Trim();
    bool changeColor=currentText!=null&&!String.Equals(hex,currentColor,StringComparison.OrdinalIgnoreCase);
    bool changeFill=fill.Visibility==Visibility.Visible&&!String.Equals(fillHex,currentFill,StringComparison.OrdinalIgnoreCase);
    bool changeStroke=stroke.Visibility==Visibility.Visible&&!String.Equals(strokeHex,currentStroke,StringComparison.OrdinalIgnoreCase);
    if(changeColor&&!ValidMotionHex(hex)||changeFill&&!ValidMotionHex(fillHex)||changeStroke&&!ValidMotionHex(strokeHex)){
     status.Text=AgentUi("Use #RRGGBB or #RRGGBBAA for colors.","颜色请输入 #RRGGBB 或 #RRGGBBAA。");return;
    }
    bool changeStrokeWidth=strokeWidth.Visibility==Visibility.Visible&&strokeWidth.Text.Trim()!=currentStrokeWidth;
    int width=0;
    if(changeStrokeWidth&&(!Int32.TryParse(strokeWidth.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out width)||width<0||width>24)){
     status.Text=AgentUi("Enter a whole-number stroke width from 0 to 24.","描边宽度请输入 0 到 24 的整数。");return;
    }
    string family=font.Text.Trim();
    bool changeText=currentText!=null&&content.Text!=currentText;
    bool changeFont=currentText!=null&&family!=currentFont;
    bool changeWeight=currentText!=null&&bold.IsChecked!=currentBold;
    bool changeRotation=rotation.Visibility==Visibility.Visible&&rotation.Text.Trim()!=currentRotation;
    bool changeOpacity=opacity.Visibility==Visibility.Visible&&opacity.Text.Trim()!=currentOpacity;
    bool changeRadius=radius.Visibility==Visibility.Visible&&radius.Text.Trim()!=currentRadius;
    int angle=0,alpha=100,rounding=0;
    if((changeRotation&&!TryMotionStyleInteger(rotation.Text,-180,180,out angle))||
     (changeOpacity&&!TryMotionStyleInteger(opacity.Text,0,100,out alpha))||
     (changeRadius&&!TryMotionStyleInteger(radius.Text,0,200,out rounding))){
     status.Text=AgentUi("Enter whole numbers within the ranges shown.","请输入控件标示范围内的整数。");return;
    }
    if(!changeText&&!changeColor&&!changeFont&&!changeWeight&&!changeSize&&!changeFill&&!changeStroke&&!changeStrokeWidth&&
     !changeRotation&&!changeOpacity&&!changeRadius)return;
    var patch=CopyMotionElementPatch(clip,key);
    if(changeText)SetMotionStyleText(patch,"text",content.Text);
    if(changeColor)SetMotionStyleText(patch,"color",hex.ToUpperInvariant());
    if(changeFont)SetMotionStyleText(patch,"fontFamily",family);
    if(changeWeight)patch["fontWeight"]=bold.IsChecked==true?700:400;
    if(changeSize)SetMotionElementScale(patch,percent);
    if(changeFill)SetMotionStyleText(patch,"fill",fillHex.ToUpperInvariant());
    if(changeStroke)SetMotionStyleText(patch,"strokeColor",strokeHex.ToUpperInvariant());
    if(changeStrokeWidth){if(width==0){patch.Remove("strokeWidth");patch.Remove("strokeColor");}else patch["strokeWidth"]=width;}
    if(changeRotation){if(angle==0)patch.Remove("rotation");else patch["rotation"]=angle;}
    if(changeOpacity){if(alpha==100)patch.Remove("opacity");else patch["opacity"]=alpha/100d;}
    if(changeRadius){if(rounding==0)patch.Remove("radius");else patch["radius"]=rounding;}
    apply.IsEnabled=false;
    try{await CommitMotionElementEdits(clip,new Dictionary<string,Dictionary<string,object>>{{key,patch}},new[]{key},key);}
    finally{apply.IsEnabled=true;}
   };
   list.SelectionChanged+=(s,e)=>{
    if(list!=motionElements)return;
    if(!syncingMotionSelection){
     motionSelectedKeys.Clear();
     if(list.SelectedIndex>=0)motionSelectedKeys.Add(MotionElementKey(list.SelectedItem));
    }
    QueueMotionGuides(list);
   };
   updateMotionTextStyle=()=>{
    var fields=list.SelectedItem==null?null:MotionElementFields(list.SelectedItem);
    bool current=CurrentMotionInspection(motionInspection);
    bool imageSlot=current&&fields!=null&&motionSelectedKeys.Count==1&&!Equals(fields["hidden"],true)&&
     (Equals(fields["kind"],"image")||Equals(fields["kind"],"background"));
    chooseImage.Visibility=imageSlot?Visibility.Visible:Visibility.Collapsed;
    resetImage.Visibility=imageSlot&&CopyMotionElementPatch(clip,(string)fields["key"]).ContainsKey("image")?Visibility.Visible:Visibility.Collapsed;
    show.IsEnabled=current&&list.Items.Cast<object>().Select(MotionElementFields)
     .Any(element=>motionSelectedKeys.Contains((string)element["key"])&&Equals(element["hidden"],true));
    reset.IsEnabled=current&&motionSelectedKeys.Any(clip.ElementEdits.ContainsKey);
    resetAll.IsEnabled=current&&clip.ElementEdits.Count>0;
    currentText=fields==null?null:fields["text"] as string;
    stylePanel.Visibility=fields!=null&&!Equals(fields["hidden"],true)&&motionSelectedKeys.Count>0?Visibility.Visible:Visibility.Collapsed;
    if(stylePanel.Visibility!=Visibility.Visible)return;
    bool group=motionSelectedKeys.Count>1;
    bool background=Equals(fields["kind"],"background");
    if(group)currentText=null;
    foreach(var child in typography)child.Visibility=currentText!=null?Visibility.Visible:Visibility.Collapsed;
    foreach(var child in fillControls)child.Visibility=!group&&!Equals(fields["kind"],"image")&&(currentText==null||fields["fill"]!=null)?Visibility.Visible:Visibility.Collapsed;
    foreach(var child in shapeControls)child.Visibility=!group&&!background&&currentText==null?Visibility.Visible:Visibility.Collapsed;
    foreach(var child in new UIElement[]{rotationLabel,rotation,opacityLabel,opacity})child.Visibility=group||background?Visibility.Collapsed:Visibility.Visible;
    size.Visibility=sizeLabel.Visibility=background?Visibility.Collapsed:Visibility.Visible;
    object raw,stored;
    var patch=clip.ElementEdits.TryGetValue(MotionElementKey(list.SelectedItem),out raw)?Map(raw):null;
    currentColor=patch!=null&&patch.TryGetValue("color",out stored)
     ?Convert.ToString(stored):Convert.ToString(fields["color"]);
    currentFont=patch!=null&&patch.TryGetValue("fontFamily",out stored)?Convert.ToString(stored):"";
    currentBold=currentText!=null&&McpNumber(fields,"fontWeight")>=600;
    currentSize=(patch!=null&&patch.ContainsKey("scale")?McpNumber(patch,"scale")*100:100).ToString("0.##",CultureInfo.InvariantCulture);
    if(group&&motionSelectedKeys.Any(id=>{
     object value;
     var edit=clip.ElementEdits.TryGetValue(id,out value)?Map(value):null;
     return (edit!=null&&edit.ContainsKey("scale")?McpNumber(edit,"scale")*100:100).ToString("0.##",CultureInfo.InvariantCulture)!=currentSize;
    }))currentSize="";
    currentFill=patch!=null&&patch.TryGetValue("fill",out stored)?Convert.ToString(stored):Convert.ToString(fields["fill"]);
    currentStroke=patch!=null&&patch.TryGetValue("strokeColor",out stored)?Convert.ToString(stored):"";
    currentStrokeWidth=(patch!=null&&patch.ContainsKey("strokeWidth")?McpNumber(patch,"strokeWidth"):0).ToString("0.##",CultureInfo.InvariantCulture);
    currentRotation=(patch!=null&&patch.ContainsKey("rotation")?McpNumber(patch,"rotation"):0).ToString("0.##",CultureInfo.InvariantCulture);
    currentOpacity=(patch!=null&&patch.ContainsKey("opacity")?McpNumber(patch,"opacity")*100:100).ToString("0.##",CultureInfo.InvariantCulture);
    currentRadius=(patch!=null&&patch.ContainsKey("radius")?McpNumber(patch,"radius"):0).ToString("0.##",CultureInfo.InvariantCulture);
    content.Text=currentText;color.Text=currentColor;
    font.Text=currentFont;bold.IsChecked=currentBold;size.Text=currentSize;
    fill.Text=currentFill;stroke.Text=currentStroke;strokeWidth.Text=currentStrokeWidth;
    rotation.Text=currentRotation;opacity.Text=currentOpacity;radius.Text=currentRadius;
   };
   System.Windows.Automation.AutomationProperties.SetName(list,AgentUi("HTML elements","HTML \u5143\u7d20"));
   inspector.Children.Add(button);inspector.Children.Add(list);inspector.Children.Add(stylePanel);
   inspector.Children.Add(show);inspector.Children.Add(reset);inspector.Children.Add(resetAll);inspector.Children.Add(status);
   inspector.Children.Add(chooseImage);inspector.Children.Add(resetImage);
  }

  static bool IsMotionImagePath(string path){
   return new[]{".png",".jpg",".jpeg",".webp",".gif"}.Contains(Path.GetExtension(path),StringComparer.OrdinalIgnoreCase);
  }

  async Task ReplaceMotionElementImage(MotionElementInspection sample,string key,string path){
   Func<bool> canReplace=()=>CurrentMotionInspection(sample)&&sample==motionInspection&&motionElements!=null&&
    motionElements.SelectedItem!=null&&motionSelectedKeys.Count==1&&motionSelectedKeys.Contains(key)&&
    (key=="background"||Equals(MotionElementFields(motionElements.SelectedItem)["kind"],"image"))&&motionElementDrag==null&&motionMarquee==null;
   if(!canReplace())return;
   if(!IsMotionImagePath(path))throw new ArgumentException(AgentUi("Choose a PNG, JPEG, WebP or GIF image.","请选择 PNG、JPEG、WebP 或 GIF 图片。"));
   HtmlMotionClip edited=null;
   await ImportProjectMedia(new Dictionary<string,object>{{"paths",new System.Collections.ArrayList(new[]{path})}},
    manual:true,commitMotionImage:asset=>{
     if(!canReplace())throw new ArgumentException(AgentUi("The selected frame changed. Inspect it again.","选中的画面已改变，请重新查看元素。"));
     var clip=Doc.MotionClips.Single(c=>c.Id==sample.ClipId);
     var existing=Doc.Assets.FirstOrDefault(a=>a.Id==asset.Id);
     var edit=CopyMotionElementPatch(clip,key);
     string ownedPath=ProjectAssetPath(existing??asset,ProjectMediaDirectory(Doc));
     object previous;
     if(edit.TryGetValue("image",out previous)&&Equals(previous,ownedPath))return;
     edit["image"]=ownedPath;
     Checkpoint();
     if(existing==null)Doc.Assets.Add(asset);
     clip.ElementEdits[key]=edit;
     Changed();
     edited=clip;
    });
   if(edited!=null&&motionElements!=null)await InspectMotionElements(edited,motionElements,motionElementStatus,new[]{key},key);
  }

  static Dictionary<string,object> CopyMotionElementPatch(HtmlMotionClip clip,string key){
   object raw;
   return clip.ElementEdits.TryGetValue(key,out raw)?new Dictionary<string,object>(Map(raw)):new Dictionary<string,object>();
  }

  static void SetMotionElementScale(Dictionary<string,object> patch,int percent){
   if(percent==100)patch.Remove("scale");else patch["scale"]=percent/100d;
  }

  static bool ValidMotionHex(string value){
   return value.Length==0||System.Text.RegularExpressions.Regex.IsMatch(value,@"\A#(?:[0-9a-fA-F]{6}|[0-9a-fA-F]{8})\z");
  }

  static bool TryMotionStyleInteger(string value,int min,int max,out int number){
   return Int32.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out number)&&number>=min&&number<=max;
  }

  static void SetMotionStyleText(Dictionary<string,object> patch,string key,string value){
   if(value.Length==0)patch.Remove(key);else patch[key]=value;
  }

  static Dictionary<string,object> MotionElementFields(object item){return ((KeyValuePair<Dictionary<string,object>,string>)item).Key;}
  static string MotionElementKey(object item){return (string)MotionElementFields(item)["key"];}

  void QueueMotionGuides(ComboBox list){
   if(list==motionElements&&updateMotionTextStyle!=null)updateMotionTextStyle();
   list.Dispatcher.BeginInvoke(new Action(()=>{if(list==motionElements)DrawEffectGuides();}),DispatcherPriority.Loaded);
  }

  void SyncMotionSelection(ComboBox list,string prefer){
   syncingMotionSelection=true;
   try{
    int first=-1,best=-1;
    for(int i=0;i<list.Items.Count;i++){
     string key=MotionElementKey(list.Items[i]);
     if(!motionSelectedKeys.Contains(key))continue;
     if(first<0)first=i;
     if(key==prefer)best=i;
    }
    list.SelectedIndex=best>=0?best:first;
   }finally{syncingMotionSelection=false;}
   QueueMotionGuides(list);
  }

  async Task InspectMotionElements(HtmlMotionClip clip,ComboBox list,TextBlock status,string[] restoreKeys=null,string primaryKey=null){
   if(list!=motionElements)return;
   ClearMotionInspection();
   if(Doc==null||playing||visibleHover.HasValue||position<clip.Start||position>=clip.End||clip.Opacity<=0){
    status.Text=AgentUi("Pause on a visible frame of this clip.","\u8bf7\u6682\u505c\u5728\u6b64\u7247\u6bb5\u7684\u53ef\u89c1\u5e27\u3002");return;
   }
   var doc=Doc;var pixels=PreviewSize(doc);
   var sample=new MotionElementInspection{Document=doc,Revision=ParityRevision,ClipId=clip.Id,MainId=clip.MainId,Time=position,Pixels=pixels};
   motionInspection=sample;
   status.Text=AgentUi("Measuring current frame...","\u6b63\u5728\u6d4b\u91cf\u5f53\u524d\u5e27\u2026");
   try{
    if(!CurrentMotionInspection(sample)){ClearStaleMotionInspection();return;}
    int w=pixels.Width,h=pixels.Height;
    var size=ProjectMotion.LayerPixels(clip,w,h);
    if(clip.MainId==null)sample.Layer=ProjectMotion.LayerBounds(clip,w,h);
    else {
     var cut=doc.CutAt(position);
     var opening=ProjectOpening.At(doc,position,"screen");
     if(opening.Opacity*clip.Opacity<=.001){
      ClearMotionInspection();
      status.Text=AgentUi("This frame is hidden by the opening animation.","\u5f53\u524d\u5e27\u88ab\u5f00\u573a\u52a8\u6548\u9690\u85cf\u3002");return;
     }
     double aspect=clip.MainSourceAspect??(double)doc.Width/doc.Height;
     sample.Crop=cut.MacInsertedMedia||!clip.Framed?cut.InsertedVisualCrop:null;
     if(clip.Framed){
      var layout=StudioRenderer.InsertedCardLayout(doc,position,w,h,new Pose{Opening=opening},
       cut.MacInsertedMedia?(double?)aspect:null,sample.Crop);
      sample.Layer=layout.Video;
      var projection=StudioRenderer.InsertedCardProjection(doc,position,w,h,layout);
      if(!projection.Identity(layout.Frame))sample.Projection=projection;
     }else sample.Layer=StudioRenderer.FlatMainBounds(doc,position,w,h,cut,aspect,sample.Crop);
     if(cut.MacInsertedMedia){
      int sw,sh;ProjectMotion.MacMainViewport(doc,clip,cut,position,w,h,opening,out sw,out sh);
      size=new System.Drawing.Size(sw,sh);
     }
    }
    double scale=Math.Min(1,4096.0/Math.Max(size.Width,size.Height));
    var capture=new System.Drawing.Size(Math.Max(2,(int)(size.Width*scale)),Math.Max(2,(int)(size.Height*scale)));
    var edits=RenderMotionEdits(doc,clip.ElementEdits);
    double source=clip.SourceStart+(position-clip.Start)*ProjectMotion.MotionSpeed(doc,clip);
    string html=clip.Html;
    var properties=clip.Properties;
    var frame=await Task.Run(()=>MotionBrowser.Measure(html,source,capture.Width,capture.Height,properties,edits));
    if(motionInspection!=sample||list!=motionElements)return;
    if(!CurrentMotionInspection(sample)){ClearStaleMotionInspection();return;}
    sample.CssViewport=new System.Windows.Size(McpNumber(frame,"width"),McpNumber(frame,"height"));
    var measured=Items(frame,"elements").Cast<object>().Select(Map).ToArray();
    var elements=measured
     .Where(el=>!Equals(el["key"],"background")&&!Equals(el["hidden"],true)&&!MotionElementBox(sample,el).IsEmpty)
     .Select(el=>new KeyValuePair<Dictionary<string,object>,string>(el,Convert.ToString(el["name"])+" ("+el["key"]+")")).ToList();
    int visible=elements.Count;
    foreach(var pair in clip.ElementEdits.OrderBy(edit=>edit.Key,StringComparer.Ordinal)){
     var patch=Map(pair.Value);
     object hidden;
     if(pair.Key=="background"||!patch.TryGetValue("hidden",out hidden)||!Equals(hidden,true))continue;
     var row=new Dictionary<string,object>{{"key",pair.Key},{"text",null},{"hidden",true},{"w",0},{"h",0}};
     elements.Add(new KeyValuePair<Dictionary<string,object>,string>(row,
      AgentUi("Hidden: ","已隐藏：")+pair.Key));
    }
    var page=measured.First(el=>Equals(el["key"],"background"));
    elements.Add(new KeyValuePair<Dictionary<string,object>,string>(page,AgentUi("Page background","页面背景")));
    list.ItemsSource=elements;
    if(restoreKeys!=null){
     motionSelectedKeys.UnionWith(elements.Select(e=>MotionElementKey(e)).Intersect(restoreKeys));
     SyncMotionSelection(list,primaryKey);
    }
    if(updateMotionTextStyle!=null)updateMotionTextStyle();
    status.Text=visible>0?
     AgentUi("Click an element to select it; Shift-click to add or remove it. Drag to move the selection.","\u70b9\u9009\u5143\u7d20\uff0cShift+\u70b9\u51fb\u52a0\u9009\u6216\u53d6\u6d88\uff1b\u62d6\u52a8\u79fb\u52a8\u6240\u9009\u5143\u7d20\u3002"):
     elements.Count>1?AgentUi("Select a hidden element to show or reset it.","选择隐藏元素以显示或还原。"):
     AgentUi("No visible HTML elements on this frame.","\u5f53\u524d\u5e27\u65e0\u53ef\u89c1 HTML \u5143\u7d20\u3002");
   }catch(Exception ex){
    if(motionInspection!=sample||list!=motionElements)return;
    ClearMotionInspection();status.Text=AgentUi("Could not inspect this frame: ","\u65e0\u6cd5\u68c0\u67e5\u6b64\u5e27\uff1a")+ex.Message;
   }
  }

  void InitializeMotionElementPicking(){
   var stage=Find<Grid>("Stage");
   stage.PreviewMouseLeftButtonDown+=(s,e)=>{
    openMotionTextOnRelease=null;
    var modifiers=Keyboard.Modifiers;
    if(e.Handled||Mouse.Captured!=null||(modifiers&~ModifierKeys.Shift)!=0)return;
    var point=e.GetPosition(stage);var source=e.OriginalSource as DependencyObject;
    if(TryPickMotionElement(stage,point,source,modifiers==ModifierKeys.Shift,modifiers==ModifierKeys.None&&e.ClickCount==2,true)){
     e.Handled=true;return;
    }
    if(!CanBeginMotionMarquee(stage,point,source)||!stage.CaptureMouse())return;
    if(BeginMotionMarquee(stage,point,source)){
     ArmMotionElementKeyboard(motionMarquee.Sample,stage);e.Handled=true;
    }else stage.ReleaseMouseCapture();
   };
   stage.PreviewMouseMove+=(s,e)=>{
    if(motionMarquee==null||!stage.IsMouseCaptured)return;
    if(e.LeftButton!=MouseButtonState.Pressed){CancelMotionMarquee();return;}
    UpdateMotionMarquee(e.GetPosition(stage));e.Handled=true;
   };
   stage.PreviewMouseLeftButtonUp+=(s,e)=>{
    if(ReleaseMotionTextPress()){e.Handled=true;return;}
    if(motionMarquee==null||!stage.IsMouseCaptured)return;
    FinishMotionMarquee(e.GetPosition(stage),(Keyboard.Modifiers&ModifierKeys.Shift)!=0);
    e.Handled=true;
   };
   stage.LostMouseCapture+=(s,e)=>{if(ReferenceEquals(e.OriginalSource,stage))CancelMotionMarquee();};
  }

  bool MotionBackgroundSource(Grid stage,DependencyObject source){
   return ReferenceEquals(source,preview)||ReferenceEquals(source,stage)||ReferenceEquals(source,Find<Border>("PreviewSurface"));
  }

  static Rect MotionPreviewRect(Grid stage,MotionElementInspection sample,out double scale){
   scale=Math.Min(stage.ActualWidth/sample.Pixels.Width,stage.ActualHeight/sample.Pixels.Height);
   return new Rect((stage.ActualWidth-sample.Pixels.Width*scale)/2,(stage.ActualHeight-sample.Pixels.Height*scale)/2,
    sample.Pixels.Width*scale,sample.Pixels.Height*scale);
  }

  static bool MotionWorldPoint(MotionElementInspection sample,Rect view,double scale,Point pointer,out Point hit){
   hit=new Point();
   if(scale<=0||!view.Contains(pointer))return false;
   var raster=new Point((pointer.X-view.Left)/scale,(pointer.Y-view.Top)/scale);
   if(sample.Projection==null){hit=raster;return true;}
   var p=sample.Projection.Unproject(raster.X,raster.Y);
   if(!EditDocument.Finite(p.X)||!EditDocument.Finite(p.Y))return false;
   hit=new Point(p.X,p.Y);return true;
  }

  bool CanBeginMotionMarquee(Grid stage,Point pointer,DependencyObject source){
   var sample=motionInspection;
   if(displayedPreviewVersion!=renderVersion||!CurrentMotionInspection(sample)||sample.MainId==null||
    motionElements==null||motionElements.Items.Count==0||!MotionBackgroundSource(stage,source))return false;
   double scale;var view=MotionPreviewRect(stage,sample,out scale);
   Point hit;
   if(!MotionWorldPoint(sample,view,scale,pointer,out hit)||
    !new Rect(sample.Layer.X,sample.Layer.Y,sample.Layer.Width,sample.Layer.Height).Contains(hit))return false;
   return !motionElements.Items.Cast<object>().Any(item=>MotionElementBox(sample,MotionElementFields(item)).Contains(hit));
  }

  bool BeginMotionMarquee(Grid stage,Point pointer,DependencyObject source){
   if(motionMarquee!=null||!CanBeginMotionMarquee(stage,pointer,source))return false;
   var sample=motionInspection;
   double scale;var view=MotionPreviewRect(stage,sample,out scale);
   motionMarquee=new MotionMarquee{Sample=sample,Stage=stage,Start=pointer,Preview=view,Scale=scale};
   return true;
  }

  Rect UpdateMotionMarquee(Point pointer){
   var gesture=motionMarquee;
   if(gesture==null)return Rect.Empty;
   if(gesture.Sample!=motionInspection||!CurrentMotionInspection(gesture.Sample)||
    displayedPreviewVersion!=renderVersion){CancelMotionMarquee();return Rect.Empty;}
   var box=new Rect(gesture.Start,pointer);
   box.Intersect(gesture.Preview);
   if(box.IsEmpty||box.Height<.1||box.Width<.1||
    (Math.Abs(pointer.X-gesture.Start.X)<SystemParameters.MinimumHorizontalDragDistance&&
     Math.Abs(pointer.Y-gesture.Start.Y)<SystemParameters.MinimumVerticalDragDistance)){
    if(gesture.Outline!=null)gesture.Outline.Visibility=Visibility.Collapsed;
    return Rect.Empty;
   }
   if(gesture.Outline==null){
    gesture.Outline=new Border{Name="MotionElementMarquee",IsHitTestVisible=false,BorderThickness=new Thickness(1),
     BorderBrush=UI.Brush("#54C7A1"),Background=new SolidColorBrush(Color.FromArgb(24,84,199,161))};
    overlayGuides.Children.Add(gesture.Outline);
   }
   var visual=gesture.Outline;
   visual.Visibility=Visibility.Visible;visual.Width=box.Width;visual.Height=box.Height;
   Canvas.SetLeft(visual,box.Left);Canvas.SetTop(visual,box.Top);
   return box;
  }

  void CancelMotionMarquee(){
   var gesture=motionMarquee;
   motionMarquee=null;
   if(gesture==null)return;
   if(gesture.Outline!=null)overlayGuides.Children.Remove(gesture.Outline);
   if(gesture.Stage.IsMouseCaptured)gesture.Stage.ReleaseMouseCapture();
  }

  void FinishMotionMarquee(Point pointer,bool additive){
   var gesture=motionMarquee;
   var box=UpdateMotionMarquee(pointer);
   if(motionMarquee==null)return;
   CancelMotionMarquee();
   if(!additive)motionSelectedKeys.Clear();
   if(!box.IsEmpty){
    var marquee=new RectangleGeometry(box);
    foreach(var item in motionElements.Items.Cast<object>()){
     var bounds=MotionElementBox(gesture.Sample,MotionElementFields(item));
     if(!bounds.IsEmpty&&MotionMarqueeIntersects(gesture,bounds,marquee))motionSelectedKeys.Add(MotionElementKey(item));
    }
   }
   SyncMotionSelection(motionElements,null);
  }

  static bool MotionMarqueeIntersects(MotionMarquee gesture,Rect bounds,RectangleGeometry marquee){
   var projection=gesture.Sample.Projection;
   Func<Point,Point> toStage=p=>{
    if(projection!=null){var projected=projection.Project(p.X,p.Y);p=new Point(projected.X,projected.Y);}
    return new Point(gesture.Preview.Left+p.X*gesture.Scale,gesture.Preview.Top+p.Y*gesture.Scale);
   };
   if(projection==null)return marquee.Rect.IntersectsWith(new Rect(toStage(bounds.TopLeft),toStage(bounds.BottomRight)));
   var points=new[]{bounds.TopLeft,bounds.TopRight,bounds.BottomRight,bounds.BottomLeft}.Select(toStage).ToArray();
   if(points.Any(p=>!EditDocument.Finite(p.X)||!EditDocument.Finite(p.Y)))return false;
   var shape=new StreamGeometry();
   using(var path=shape.Open()){path.BeginFigure(points[0],true,true);path.PolyLineTo(points.Skip(1).ToArray(),true,false);}
   var hit=marquee.FillContainsWithDetail(shape);
   return hit!=IntersectionDetail.Empty&&hit!=IntersectionDetail.NotCalculated;
  }

  bool TryPickMotionElement(Grid stage,Point pointer,DependencyObject source,bool toggle=false,bool editText=false,bool waitForRelease=false){
   var sample=motionInspection;
   if(displayedPreviewVersion!=renderVersion||!CurrentMotionInspection(sample)||motionElements==null)return false;
   bool fromHandle=source is FrameworkElement&&motionHandles.Values.Contains((FrameworkElement)source);
   if(!fromHandle&&!MotionBackgroundSource(stage,source))return false;
   double scale;var view=MotionPreviewRect(stage,sample,out scale);
   Point hit;if(!MotionWorldPoint(sample,view,scale,pointer,out hit))return false;
   int best=-1;double bestArea=double.PositiveInfinity;
   for(int i=0;i<motionElements.Items.Count;i++){
    var element=((KeyValuePair<Dictionary<string,object>,string>)motionElements.Items[i]).Key;
    var box=MotionElementBox(sample,element);
    if(box.IsEmpty||!box.Contains(hit))continue;
    double area=MotionElementFootprint(sample,box);
    if(area<=bestArea){best=i;bestArea=area;}
   }
   if(best<0)return false;
   // If the hit is already selected, let its own handle start normal drag capture.
   var selected=MotionElementFields(motionElements.Items[best]);
   string selectedKey=(string)selected["key"];
   string text=editText?selected["text"] as string:null;
   if(!toggle&&fromHandle&&motionSelectedKeys.Contains(selectedKey)&&text==null)return false;
   if(toggle){motionSelectedKeys.Remove("background");if(!motionSelectedKeys.Add(selectedKey))motionSelectedKeys.Remove(selectedKey);}
   else{motionSelectedKeys.Clear();motionSelectedKeys.Add(selectedKey);}
   SyncMotionSelection(motionElements,selectedKey);
   ArmMotionElementKeyboard(sample,stage);
   if(text!=null){
    if(waitForRelease)openMotionTextOnRelease=()=>OpenMotionTextPopup(sample,stage,pointer,selectedKey,text);
    else OpenMotionTextPopup(sample,stage,pointer,selectedKey,text);
   }
   return true;
  }

  bool ReleaseMotionTextPress(){
   var open=openMotionTextOnRelease;openMotionTextOnRelease=null;
   if(open==null)return false;
   open();return true;
  }

  void OpenMotionTextPopup(MotionElementInspection sample,Grid stage,Point point,string key,string text){
   if(motionTextPopup!=null||sample!=motionInspection||!CurrentMotionInspection(sample))return;
   var input=new TextBox{Name="MotionCanvasTextInput",Text=text,MinWidth=220};
   System.Windows.Automation.AutomationProperties.SetName(input,AgentUi("Edit HTML text","编辑 HTML 文字"));
   var apply=UI.Button(AgentUi("Apply","应用"),()=>{});apply.Name="ApplyMotionCanvasText";
   var cancel=UI.Button(AgentUi("Cancel","取消"),()=>{});cancel.Name="CancelMotionCanvasText";
   var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
   buttons.Children.Add(cancel);buttons.Children.Add(apply);
   var content=new StackPanel();content.Children.Add(input);content.Children.Add(buttons);
   var popup=new Popup{PlacementTarget=stage,Placement=PlacementMode.RelativePoint,HorizontalOffset=point.X,
    VerticalOffset=point.Y,StaysOpen=false,Child=new Border{Background=Window.Background??SystemColors.WindowBrush,
     BorderBrush=SystemColors.ActiveBorderBrush,BorderThickness=new Thickness(1),Padding=new Thickness(8),Child=content}};
   motionTextPopup=popup;
   Func<bool,Task> finish=async cancelled=>{
    if(motionTextPopup!=popup)return;
    motionTextPopup=null;
    popup.IsOpen=false;
    if(cancelled||input.Text==text||sample!=motionInspection||!CurrentMotionInspection(sample)||
     motionSelectedKeys.Count!=1||!motionSelectedKeys.Contains(key))return;
    var clip=Doc.MotionClips.FirstOrDefault(c=>c.Id==sample.ClipId&&c.MainId==sample.MainId);
    if(clip==null)return;
    object raw;
    var patch=clip.ElementEdits.TryGetValue(key,out raw)?new Dictionary<string,object>(Map(raw)):new Dictionary<string,object>();
    patch["text"]=input.Text;
    await CommitMotionElementEdits(clip,new Dictionary<string,Dictionary<string,object>>{{key,patch}},new[]{key},key);
   };
   cancel.Click+=async (s,e)=>await finish(true);
   apply.Click+=async (s,e)=>await finish(false);
   input.PreviewKeyDown+=async (s,e)=>{
    if(e.Key!=Key.Enter&&e.Key!=Key.Escape)return;
    e.Handled=true;await finish(e.Key==Key.Escape);
   };
   popup.Opened+=(s,e)=>{input.Focus();input.SelectAll();};
   popup.Closed+=async (s,e)=>await finish(false);
   popup.IsOpen=true;
  }

  static double MotionElementFootprint(MotionElementInspection sample,Rect box){
   if(sample.Projection==null)return box.Width*box.Height;
   var a=sample.Projection.Project(box.Left,box.Top);var b=sample.Projection.Project(box.Right,box.Top);
   var c=sample.Projection.Project(box.Right,box.Bottom);var d=sample.Projection.Project(box.Left,box.Bottom);
   return Math.Abs(((double)c.X-a.X)*(d.Y-b.Y)-((double)c.Y-a.Y)*(d.X-b.X))*.5;
  }

  bool DrawSelectedMotionElementGuide(){
   var sample=motionInspection;
   if(displayedPreviewVersion!=renderVersion||!CurrentMotionInspection(sample)||motionElements==null||motionElements.SelectedIndex<0)return false;
   string primary=MotionElementKey(motionElements.SelectedItem);
   // Project CSS -> the renderer's actual layer pixels -> WPF's centered Uniform image.
   var stage=Find<Grid>("Stage");
   double scale=Math.Min(stage.ActualWidth/sample.Pixels.Width,stage.ActualHeight/sample.Pixels.Height);
   if(scale<=0)return false;
   double left=(stage.ActualWidth-sample.Pixels.Width*scale)/2,top=(stage.ActualHeight-sample.Pixels.Height*scale)/2;
   foreach(var selected in motionElements.Items.Cast<object>().Where(item=>motionSelectedKeys.Contains(MotionElementKey(item)))){
    string key=MotionElementKey(selected);
    var el=MotionElementFields(selected);
    FrameworkElement guide=sample.Projection!=null?
     (FrameworkElement)new System.Windows.Shapes.Polygon{StrokeThickness=1.5,Stroke=UI.Brush("#54C7A1"),
      Clip=new RectangleGeometry(new Rect(left,top,sample.Pixels.Width*scale,sample.Pixels.Height*scale))}:
     new Border{BorderThickness=new Thickness(1.5),BorderBrush=UI.Brush("#54C7A1")};
    guide.Name="MotionElementCanvasGuide";guide.IsHitTestVisible=false;
    PositionMotionElementGuide(guide,sample,MotionElementBox(sample,el),left,top,scale);
    if(guide.Visibility!=Visibility.Visible)continue;
    motionGuides.Add(key,guide);overlayGuides.Children.Add(guide);
    var handle=AttachMotionElementHandle(sample,key,guide,stage,scale);
    if(key==primary){motionElementGuide=guide;motionElementHandle=handle;}
   }
   return motionGuides.Count>0;
  }

  static void PositionMotionElementGuide(FrameworkElement guide,MotionElementInspection sample,Rect box,
   double left,double top,double scale){
   guide.Visibility=Visibility.Collapsed;
   if(box.IsEmpty)return;
   var polygon=guide as System.Windows.Shapes.Polygon;
   if(polygon!=null){
    var points=new PointCollection();
    foreach(var world in new[]{box.TopLeft,box.TopRight,box.BottomRight,box.BottomLeft}){
     var projected=sample.Projection.Project(world.X,world.Y);
     if(!EditDocument.Finite(projected.X)||!EditDocument.Finite(projected.Y))return;
     points.Add(new Point(left+projected.X*scale,top+projected.Y*scale));
    }
    polygon.Points=points;
   }else{
    guide.Width=box.Width*scale;guide.Height=box.Height*scale;
    Canvas.SetLeft(guide,left+box.Left*scale);Canvas.SetTop(guide,top+box.Top*scale);
   }
   guide.Visibility=Visibility.Visible;
  }

  FrameworkElement AttachMotionElementHandle(MotionElementInspection sample,string key,FrameworkElement guide,Grid stage,double scale){
   var outline=guide as System.Windows.Shapes.Polygon;
   FrameworkElement handle;
   if(outline!=null)handle=new System.Windows.Shapes.Polygon{Points=outline.Points,Fill=Brushes.Transparent,Clip=outline.Clip};
   else {
    handle=new Border{Width=guide.Width,Height=guide.Height,Background=Brushes.Transparent};
    Canvas.SetLeft(handle,Canvas.GetLeft(guide));Canvas.SetTop(handle,Canvas.GetTop(guide));
   }
   handle.Name="MotionElementDragHandle";handle.Cursor=Cursors.SizeAll;
   handle.ToolTip=AgentUi("Drag the selected HTML element","\u62d6\u52a8\u9009\u4e2d\u7684 HTML \u5143\u7d20");
   motionHandles.Add(key,handle);overlayGuides.Children.Add(handle);
   handle.MouseLeftButtonDown+=(s,e)=>{
    if(!handle.CaptureMouse())return;
    if(BeginMotionElementDrag(sample,key,e.GetPosition(stage),scale)){
     ArmMotionElementKeyboard(sample,stage);e.Handled=true;
    }else handle.ReleaseMouseCapture();
   };
   handle.MouseMove+=(s,e)=>{
    if(motionElementDrag==null||!handle.IsMouseCaptured)return;
    if(e.LeftButton!=MouseButtonState.Pressed){CancelMotionElementDrag();return;}
    MoveMotionElementDrag(e.GetPosition(stage));e.Handled=true;
   };
   handle.MouseLeftButtonUp+=async(s,e)=>{
    if(motionElementDrag==null||!handle.IsMouseCaptured)return;
    MoveMotionElementDrag(e.GetPosition(stage));e.Handled=true;
    try{await CommitMotionElementDrag();}
    catch(ArgumentException ex){Status(ex.Message);}
   };
   handle.LostMouseCapture+=(s,e)=>CancelMotionElementDrag();
   return handle;
  }

  bool BeginMotionElementDrag(MotionElementInspection sample,string key,Point start,double scale){
   if(motionElementDrag!=null||sample!=motionInspection||!CurrentMotionInspection(sample)||
    displayedPreviewVersion!=renderVersion||scale<=0||key=="background"||
    motionElements==null||!motionSelectedKeys.Contains(key)||!motionGuides.ContainsKey(key))return false;
   var selection=motionElements.Items.Cast<object>().Where(item=>motionGuides.ContainsKey(MotionElementKey(item)))
    .Select(item=>new KeyValuePair<Dictionary<string,object>,FrameworkElement>(MotionElementFields(item),motionGuides[MotionElementKey(item)])).ToArray();
   if(selection.Length==0)return false;
   var stage=Find<Grid>("Stage");
   var bounds=Rect.Empty;
   foreach(var pair in selection)bounds.Union(MotionElementBox(sample,pair.Key,clipToLayer:false));
   motionElementDrag=new MotionDrag{Sample=sample,Key=key,Start=start,CanvasScale=scale,Guides=selection,
    SelectionCenter=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2),
    Left=(stage.ActualWidth-sample.Pixels.Width*scale)/2,Top=(stage.ActualHeight-sample.Pixels.Height*scale)/2};
   return true;
  }

  void MoveMotionElementDrag(Point point){
   var drag=motionElementDrag;
   if(drag==null)return;
   if(drag.Sample!=motionInspection||!CurrentMotionInspection(drag.Sample)){CancelMotionElementDrag();return;}
   var sample=drag.Sample;
   var from=MotionDragCanvasPoint(drag,drag.Start);var to=MotionDragCanvasPoint(drag,point);
   var delta=to-from;
   if(!EditDocument.Finite(delta.X)||!EditDocument.Finite(delta.Y)){CancelMotionElementDrag();return;}
   var layer=sample.Layer;
   var center=new Point(layer.Left+layer.Width/2d,layer.Top+layer.Height/2d);
   var moved=drag.SelectionCenter+delta;
   var projected=MotionDragStagePoint(drag,moved);
   bool snapX=(MotionDragStagePoint(drag,new Point(center.X,moved.Y))-projected).Length<5;
   bool snapY=(MotionDragStagePoint(drag,new Point(moved.X,center.Y))-projected).Length<5;
   if(snapX)delta.X=center.X-drag.SelectionCenter.X;
   if(snapY)delta.Y=center.Y-drag.SelectionCenter.Y;
   UpdateMotionSnapLine(drag,ref drag.VerticalSnap,snapX,new Point(center.X,layer.Top),new Point(center.X,layer.Bottom));
   UpdateMotionSnapLine(drag,ref drag.HorizontalSnap,snapY,new Point(layer.Left,center.Y),new Point(layer.Right,center.Y));
   var crop=sample.Crop??new CanvasCrop();
   var css=new Vector(delta.X*sample.CssViewport.Width*crop.Width/layer.Width,
    delta.Y*sample.CssViewport.Height*crop.Height/layer.Height);
   if(!EditDocument.Finite(css.X)||!EditDocument.Finite(css.Y)){CancelMotionElementDrag();return;}
   drag.Offset=point-drag.Start;drag.CssOffset=css;
   foreach(var pair in drag.Guides)PositionMotionElementGuide(pair.Value,sample,MotionElementBox(sample,pair.Key,css),drag.Left,drag.Top,drag.CanvasScale);
  }

  static Point MotionDragStagePoint(MotionDrag drag,Point world){
   if(drag.Sample.Projection!=null){
    var projected=drag.Sample.Projection.Project(world.X,world.Y);
    world=new Point(projected.X,projected.Y);
   }
   return new Point(drag.Left+world.X*drag.CanvasScale,drag.Top+world.Y*drag.CanvasScale);
  }

  void UpdateMotionSnapLine(MotionDrag drag,ref System.Windows.Shapes.Line line,bool visible,Point a,Point b){
   if(!visible){
    if(line!=null){overlayGuides.Children.Remove(line);line=null;}
    return;
   }
   var start=MotionDragStagePoint(drag,a);var end=MotionDragStagePoint(drag,b);
   if(line==null){
    line=new System.Windows.Shapes.Line{Name="MotionElementSnapLine",IsHitTestVisible=false,Stroke=UI.Brush("#54C7A1"),
     StrokeThickness=1,Clip=new RectangleGeometry(new Rect(drag.Left,drag.Top,
      drag.Sample.Pixels.Width*drag.CanvasScale,drag.Sample.Pixels.Height*drag.CanvasScale))};
    overlayGuides.Children.Add(line);
   }
   line.X1=start.X;line.Y1=start.Y;line.X2=end.X;line.Y2=end.Y;
  }

  static Point MotionDragCanvasPoint(MotionDrag drag,Point screen){
   var point=new Point((screen.X-drag.Left)/drag.CanvasScale,(screen.Y-drag.Top)/drag.CanvasScale);
   if(drag.Sample.Projection==null)return point;
   var world=drag.Sample.Projection.Unproject(point.X,point.Y);
   return new Point(world.X,world.Y);
  }

  MotionDrag CancelMotionElementDrag(){
   var drag=motionElementDrag;
   motionElementDrag=null;
   if(drag!=null){
    if(drag.VerticalSnap!=null)overlayGuides.Children.Remove(drag.VerticalSnap);
    if(drag.HorizontalSnap!=null)overlayGuides.Children.Remove(drag.HorizontalSnap);
    foreach(var pair in drag.Guides)
     PositionMotionElementGuide(pair.Value,drag.Sample,MotionElementBox(drag.Sample,pair.Key),drag.Left,drag.Top,drag.CanvasScale);
   }
   var captured=Mouse.Captured as FrameworkElement;
   if(captured!=null&&motionHandles.Values.Contains(captured))captured.ReleaseMouseCapture();
   return drag;
  }

  async Task CommitMotionElementDrag(){
   var drag=CancelMotionElementDrag();
   if(drag==null||drag.Sample!=motionInspection||!CurrentMotionInspection(drag.Sample)||
    (Math.Abs(drag.Offset.X)<SystemParameters.MinimumHorizontalDragDistance&&
     Math.Abs(drag.Offset.Y)<SystemParameters.MinimumVerticalDragDistance))return;
   await ApplyMotionElementEdit(drag.Sample,drag.Guides.Select(pair=>(string)pair.Key["key"]).ToArray(),drag.Key,drag.CssOffset,false);
  }

  void ArmMotionElementKeyboard(MotionElementInspection sample,Grid stage){
   stage.Focusable=true;
   if(stage.Focus())motionKeyboardClipId=sample.ClipId;
  }

  bool TryMotionElementShortcut(Key key,ModifierKeys modifiers,IInputElement focus,out Task work){
   work=Task.FromResult(0);
   if(motionKeyboardClipId==null||!ReferenceEquals(focus,Find<Grid>("Stage"))||closing||
    (modifiers&~ModifierKeys.Shift)!=0)return false;
   bool hide=key==Key.Delete||key==Key.Back;
   bool arrow=key==Key.Left||key==Key.Right||key==Key.Up||key==Key.Down;
   if(!hide&&!arrow&&key!=Key.Escape)return false;
   // Even during refresh or after Hide, a repeat must not accidentally delete the timeline clip.
   if(playing||motionElementDrag!=null||motionKeyboardWork!=null&&!motionKeyboardWork.IsCompleted)return true;
   var sample=motionInspection;
   if(!CurrentMotionInspection(sample)||sample.ClipId!=motionKeyboardClipId||motionElements==null||motionElements.SelectedIndex<0)return true;
   if(key==Key.Escape){motionElements.SelectedIndex=-1;return true;}
   var element=((KeyValuePair<Dictionary<string,object>,string>)motionElements.SelectedItem).Key;
   double step=(modifiers&ModifierKeys.Shift)!=0?10:1;
   var delta=new Vector(key==Key.Left?-step:key==Key.Right?step:0,key==Key.Up?-step:key==Key.Down?step:0);
   work=motionKeyboardWork=ApplyMotionElementEdit(sample,motionSelectedKeys.ToArray(),(string)element["key"],delta,hide);
   return true;
  }

  async Task ApplyMotionElementEdit(MotionElementInspection sample,string[] keys,string primary,Vector delta,bool hide){
   if(!CurrentMotionInspection(sample)||keys.Length==0)return;
   var clip=Doc.MotionClips.FirstOrDefault(c=>c.Id==sample.ClipId&&
    (sample.MainId!=null?c.MainId==sample.MainId:ProjectMotion.CanReorder(c)));
   if(clip==null)return;
   var updates=new Dictionary<string,Dictionary<string,object>>(StringComparer.Ordinal);
   foreach(string key in keys){
   if(key=="background")continue;
   object raw;var patch=clip.ElementEdits.TryGetValue(key,out raw)?
    new Dictionary<string,object>(Map(raw)):new Dictionary<string,object>();
   if(hide)patch["hidden"]=true;
   else{
    if(delta.X==0&&delta.Y==0)return;
    var moved=patch.TryGetValue("movedBy",out raw)?raw as Dictionary<string,object>:null;
    var offset=moved!=null?new Dictionary<string,object>(moved):new Dictionary<string,object>();
    double dx=delta.X+MotionCoordinate(moved??patch,moved==null?"dx":"x");
    double dy=delta.Y+MotionCoordinate(moved??patch,moved==null?"dy":"y");
    if(!EditDocument.Finite(dx)||!EditDocument.Finite(dy))return;
    offset["x"]=dx;offset["y"]=dy;patch.Remove("dx");patch.Remove("dy");patch["movedBy"]=offset;
   }
   updates[key]=patch;
   }
   if(updates.Count==0)return;
   await CommitMotionElementEdits(clip,updates,hide?null:keys,primary);
  }

  async Task CommitMotionElementEdits(HtmlMotionClip clip,Dictionary<string,Dictionary<string,object>> updates,string[] keys,string primary){
   Checkpoint();
   foreach(var update in updates){
    if(update.Value.Count==0)clip.ElementEdits.Remove(update.Key);
    else clip.ElementEdits[update.Key]=update.Value;
   }
   Changed();
   if(motionElements!=null)await InspectMotionElements(clip,motionElements,motionElementStatus,keys,primary);
  }

  static double MotionCoordinate(Dictionary<string,object> fields,string key){
   object value;double number;
   return fields.TryGetValue(key,out value)&&double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),
    NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&EditDocument.Finite(number)?number:0;
  }

  static Rect MotionElementBox(MotionElementInspection sample,Dictionary<string,object> element,Vector offset=default(Vector),bool clipToLayer=true){
   if(Equals(element["key"],"background")||sample.Layer.Width<=0||sample.Layer.Height<=0)return Rect.Empty;
   var crop=sample.Crop??new CanvasCrop();
   double sx=sample.Layer.Width/(sample.CssViewport.Width*crop.Width),sy=sample.Layer.Height/(sample.CssViewport.Height*crop.Height);
   double w=McpNumber(element,"w"),h=McpNumber(element,"h");
   if(w<=0||h<=0)return Rect.Empty;
   var box=new Rect(sample.Layer.X+(McpNumber(element,"x")+offset.X-crop.X*sample.CssViewport.Width)*sx,
    sample.Layer.Y+(McpNumber(element,"y")+offset.Y-crop.Y*sample.CssViewport.Height)*sy,w*sx,h*sy);
   if(!clipToLayer)return box;
   box.Intersect(new Rect(sample.Layer.X,sample.Layer.Y,sample.Layer.Width,sample.Layer.Height));
   if(sample.Projection==null)box.Intersect(new Rect(0,0,sample.Pixels.Width,sample.Pixels.Height));
   return box.IsEmpty||box.Width<=0||box.Height<=0?Rect.Empty:box;
  }

  void MovePlacedLayer(string key,int target){
   var keys=Doc.VisualLayerKeys().ToList();
   int at=keys.IndexOf(key);
   if(at<0||target<0||target>=keys.Count||at==target)return;
   keys.RemoveAt(at);keys.Insert(target,key);
   CommitParity(new Dictionary<string,object>(),doc=>doc.SetVisualLayerKeys(keys));
   if(key[0]=='s'){
    selectedOverlay=Doc.Overlays.FindIndex(o=>"s:"+o.Id==key&&o.Kind=="sticker");
    DrawTimeline();BuildInspector();DrawEffectGuides();
   }
  }

  void BuildPlacedLayerOrderInspector(string key){
   var layers=Doc.VisualLayerKeys();
   int index=Array.IndexOf(layers,key);
   if(index<0)return;
   Section("\u56fe\u5c42\u987a\u5e8f");
   Note((index+1)+" / "+layers.Length+"\uff08\u4ece\u540e\u5230\u524d\uff09");
   var row=new WrapPanel();
   var forward=UI.Button("\u79fb\u5230\u524d\u4e00\u5c42",()=>MovePlacedLayer(key,index+1));
   forward.Name="VideoLayerForward";
   forward.IsEnabled=index<layers.Length-1;
   var backward=UI.Button("\u79fb\u5230\u540e\u4e00\u5c42",()=>MovePlacedLayer(key,index-1));
   backward.Name="VideoLayerBackward";
   backward.IsEnabled=index>0;
   var top=UI.Button(EditorLanguage.T("\u7f6e\u9876"),()=>MovePlacedLayer(key,layers.Length-1));
   top.Name="PlacedLayerFront";top.IsEnabled=forward.IsEnabled;
   var bottom=UI.Button(EditorLanguage.T("\u7f6e\u5e95"),()=>MovePlacedLayer(key,0));
   bottom.Name="PlacedLayerBack";bottom.IsEnabled=backward.IsEnabled;
   row.Children.Add(forward);row.Children.Add(backward);row.Children.Add(top);row.Children.Add(bottom);
   inspector.Children.Add(row);
  }

  void BuildVideoLayerInspector(){
   var clip=SelectedVideoLayer;
   if(clip==null){Note("\u9009\u4e2d\u65f6\u95f4\u7ebf\u4e0a\u7684\u53e0\u5c42\u89c6\u9891\u7247\u6bb5\u8fdb\u884c\u7f16\u8f91\u3002");return;}
   Section(clip.Name);
   string id=clip.Id;
   var start=VideoLayerEditNumber("VideoLayerStart","\u65f6\u95f4\u7ebf\u8d77\u70b9 / \u79d2",clip.Start);
   var source=VideoLayerEditNumber("VideoLayerSource","\u6e90\u89c6\u9891\u5165\u70b9 / \u79d2",clip.SourceStart);
   var duration=VideoLayerEditNumber("VideoLayerDuration","\u7247\u6bb5\u65f6\u957f / \u79d2",clip.Duration);
   Note("\u62d6\u52a8\u7247\u6bb5\u4e2d\u90e8\u79fb\u52a8\uff0c\u4e24\u7aef\u628a\u624b\u88c1\u526a\u3002");
   var feedback=UI.Text("",12,"#B96838");
   Action apply=()=>{
    double t,from,length;
    if(!ReadVideoLayerNumber(start.Text,out t)||!ReadVideoLayerNumber(source.Text,out from)||!ReadVideoLayerNumber(duration.Text,out length)){
     feedback.Text="\u8bf7\u8f93\u5165\u6709\u6548\u7684\u79d2\u6570\u3002";return;
    }
    var selected=SelectedVideoLayer;
    if(selected==null||selected.Id!=id)return;
    if(t<0||from<0||length<=0||t+length>Doc.Length+1e-8||from+length*selected.PlaybackRate>selected.SourceDuration+1e-8){
     feedback.Text="\u8bf7\u4f7f\u7247\u6bb5\u7559\u5728\u9879\u76ee\u548c\u6e90\u89c6\u9891\u7684\u6709\u6548\u8303\u56f4\u5185\u3002";return;
    }
    if(Math.Abs(t-selected.Start)<1e-6&&Math.Abs(from-selected.SourceStart)<1e-6&&Math.Abs(length-selected.Duration)<1e-6){
     feedback.Text="";return;
    }
    CommitVideoLayerTiming(id,t,from,length);
    Seek(t);
   };
   var save=UI.Button("\u5e94\u7528\u7247\u6bb5\u65f6\u95f4",apply);save.Name="ApplyVideoLayerTiming";inspector.Children.Add(save);
   foreach(var input in new[]{start,source,duration})input.KeyDown+=(s,e)=>{
    if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;apply();}
   };
   inspector.Children.Add(feedback);
   var speed=VideoLayerEditNumber("VideoLayerSpeed",AgentUi("Playback speed (0.25–100×)","播放速度（0.25–100 倍）"),clip.PlaybackRate);
   Action applySpeed=()=>{
    double rate;
    if(!ReadVideoLayerNumber(speed.Text,out rate)||rate<.25||rate>Cut.MaxSpeed){
     feedback.Text=AgentUi("Enter a speed from 0.25 to 100.","请输入 0.25 到 100 倍的速度。");return;
    }
    var selected=SelectedVideoLayer;
    if(selected==null||selected.Id!=id||Math.Abs(rate-selected.PlaybackRate)<1e-8)return;
    try{
     CommitParity(new Dictionary<string,object>(),doc=>PatchVideo(doc,doc.VideoClips.Single(v=>v.Id==id),new Dictionary<string,object>{{"playbackRate",rate}}));
     SelectVideoLayer(id,clip.Start);
    }catch(ArgumentException err){feedback.Text=err.Message;}
   };
   var speedButton=UI.Button(AgentUi("Apply speed","应用速度"),applySpeed);speedButton.Name="ApplyVideoLayerSpeed";inspector.Children.Add(speedButton);
   speed.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){e.Handled=true;applySpeed();}};
   BuildVideoLayerLayoutInspector(id,clip);
   if(!clip.IsCamera){
    bool cameraAbove=clip.CameraMode=="pictureInPicture";
    var cameraOrder=UI.Button(cameraAbove
     ?AgentUi("Put video above camera","视频置于摄像头上方")
     :AgentUi("Put camera above video","摄像头置于视频上方"),()=>{
     try{
      var selected=SelectedVideoLayer;
      if(selected==null||selected.Id!=id)return;
      CommitParity(new Dictionary<string,object>(),doc=>PatchVideo(doc,doc.VideoClips.Single(v=>v.Id==id),
       new Dictionary<string,object>{{"cameraMode",cameraAbove?"videoInFront":"pictureInPicture"}}));
      Microsoft.Win32.Registry.SetValue(VideoCameraPreferenceKey,VideoCameraPreferenceName,cameraAbove?0:1);
     }catch(Exception error){Error(error);}
    }); cameraOrder.Name="VideoLayerCameraOrder"; inspector.Children.Add(cameraOrder);
   }
   BuildPlacedLayerOrderInspector("v:"+id);
   if(clip.HasAudio||clip.ReattachedAudio!=null||clip.DetachedAudioGroup!=null){
    bool reattach=clip.DetachedAudioGroup!=null;
    inspector.Children.Add(UI.Button(reattach?AgentUi("Reattach audio","重新关联声音"):AgentUi("Detach audio","分离声音"),
     ()=>ToggleOverlayAudio(id,reattach)));
   }
   if(!clip.IsCamera)inspector.Children.Add(UI.Button(AgentUi("Move to main track","移到主轨"),()=>ChangeVideoTrack(id,true)));
   var delete=UI.Button("\u4ece\u65f6\u95f4\u7ebf\u79fb\u9664",()=>DeleteSelectedVideoLayer());
   delete.Name="RemoveVideoLayer";inspector.Children.Add(delete);
  }

  static bool ReadVideoLayerNumber(string text,out double number){
   return double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&EditDocument.Finite(number);
  }

  const string ProjectMediaLibraryTab="\u9879\u76ee\u7d20\u6750\u5e93";
  static readonly string[] MediaLibraryKinds={"","image","video","audio","animation"};
  static readonly string[] MediaLibraryLabels={"\u5168\u90e8","\u56fe\u7247","\u89c6\u9891","\u97f3\u9891","\u52a8\u6548"};
  bool importingProjectMedia,placingProjectMedia;
  Window projectMediaPreview;
  string projectMediaPreviewId;
  int projectMediaPreviewRequest,projectMediaCardClickRequest;
  ProjectMediaMarks projectMediaMarks;
  int projectMediaFilter;
  string projectMediaQuery="";
  bool showingMediaFavorites;
  readonly Dictionary<string,MediaRow> visibleMediaFavorites=new Dictionary<string,MediaRow>(StringComparer.Ordinal);
  Tuple<string,string>[] lastFavoriteRemoval;
  DispatcherTimer favoriteRemovalTimer;
  Button restoreFavoriteButton;
  string mediaFavoritesTestFolder;
  string MediaFavoritesFolder {get{return mediaFavoritesTestFolder??Path.Combine(MediaHome,"favorites");}}
  string projectMediaSelectionSession;
  readonly HashSet<string> projectMediaSelection=new HashSet<string>(StringComparer.Ordinal);
  const string ProjectMediaDragFormat="DogSC.ProjectMediaCard";
  const double ProjectMediaDropRowHeight=38;
  readonly Dictionary<string,Tuple<double,double>> projectVisualDropRows=new Dictionary<string,Tuple<double,double>>(StringComparer.Ordinal);
  readonly Dictionary<string,double> visualClipRows=new Dictionary<string,double>(StringComparer.Ordinal);

  static int PackTimelineClipRows(IEnumerable<Tuple<string,double,double>> clips,double start,double height,Dictionary<string,double> offsets){
   var ends=new List<double>();
   foreach(var clip in clips.OrderBy(item=>item.Item2)){
    int index=ends.FindIndex(end=>end<=clip.Item2+.005);
    if(index<0){index=ends.Count;ends.Add(clip.Item3);}
    else ends[index]=Math.Max(ends[index],clip.Item3);
    offsets.Add(clip.Item1,start+index*height);
   }
   return Math.Max(1,ends.Count);
  }

  double VisualTimelineRow(string key){
   return visualClipRows[key];
  }
  double ProjectMediaVideoLayerDropTop {get{return projectMediaDropTop+2*ProjectMediaDropRowHeight;}}
  double projectMediaDropTop=-1,emptyVisualDropTop=-1;
  bool HasProjectMediaDropRows {get{return projectMediaDropTop>=0;}}

  void OpenProjectMediaLibrary(){
   projectMediaFilter=0;
   projectMediaQuery="";
   showingMediaFavorites=false;
   projectMediaSelection.Clear();
   tab=ProjectMediaLibraryTab;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   BuildRail();BuildInspector();DrawEffectGuides();
   inspector.Focus();
  }

  void BuildProjectMediaLibrary(){
   inspector.Focusable=true;
   var import=InspectorAction("plus","\u5bfc\u5165\u7d20\u6750\u2026",ChooseProjectMediaFiles);
   import.IsEnabled=!importingProjectMedia;
   inspector.Children.Add(import);
   restoreFavoriteButton=InspectorAction("undo",AgentUi("Undo favorite removal","撤销移除收藏"),RestoreMediaFavorite);
   restoreFavoriteButton.Tag="restore-favorite";
   UpdateFavoriteRemovalNotice();
   inspector.Children.Add(restoreFavoriteButton);
   var scope=new ComboBox{Name="ProjectMediaScope",ItemsSource=new[]{AgentUi("Project media","项目素材"),AgentUi("Favorites","收藏素材")},
    SelectedIndex=showingMediaFavorites?1:0};
   inspector.Children.Add(scope);
   var filter=new ComboBox{Name="ProjectMediaFilter",ItemsSource=MediaLibraryLabels,SelectedIndex=projectMediaFilter,Margin=new Thickness(0,2,0,6)};
   System.Windows.Automation.AutomationProperties.SetName(filter,"\u7d20\u6750\u7c7b\u578b");
   inspector.Children.Add(filter);
   var searchRow=new DockPanel{Margin=new Thickness(0,0,0,6),LastChildFill=true};
   var searchLabel=AgentUi("Search media","搜索素材");
   inspector.Children.Add(UI.Text(searchLabel,12));
   var search=new TextBox{Name="ProjectMediaSearch",Text=projectMediaQuery,ToolTip=searchLabel,MinHeight=25};
   System.Windows.Automation.AutomationProperties.SetName(search,searchLabel);
   var clear=new Button{Content="×",MinWidth=26,IsEnabled=search.Text.Length!=0};
   System.Windows.Automation.AutomationProperties.SetName(clear,AgentUi("Clear search","清除搜索"));
   DockPanel.SetDock(clear,Dock.Right);
   searchRow.Children.Add(clear);searchRow.Children.Add(search);
   inspector.Children.Add(searchRow);
   var rows=new StackPanel{Name="ProjectMediaRows"};
   var surface=new Grid{Name="ProjectMediaSurface",Background=Brushes.Transparent,ClipToBounds=true};
   surface.Children.Add(rows);
   inspector.Children.Add(surface);
   var scroll=Find<ScrollViewer>("InspectorScroll");
   Action fit=()=>surface.MinHeight=Math.Max(0,scroll.ViewportHeight-
    surface.TranslatePoint(new Point(),inspector).Y-inspector.Margin.Top-inspector.Margin.Bottom);
   ScrollChangedEventHandler resize=(s,e)=>{if(e.ViewportHeightChange!=0)fit();};
   surface.Loaded+=(s,e)=>{fit();scroll.ScrollChanged+=resize;};
   surface.Unloaded+=(s,e)=>scroll.ScrollChanged-=resize;
   AttachProjectMediaMarquee(surface,rows,e=>e.GetPosition(surface),()=>Keyboard.Modifiers);
   PopulateProjectMediaRows(rows,projectMediaFilter);
   scope.SelectionChanged+=(s,e)=>{
    showingMediaFavorites=scope.SelectedIndex==1;
    ClearProjectMediaSelection();
    PopulateProjectMediaRows(rows,projectMediaFilter);
   };
   filter.SelectionChanged+=(s,e)=>{
    if(filter.SelectedIndex<0)return;
    projectMediaFilter=filter.SelectedIndex;
    ClearProjectMediaSelection();
    PopulateProjectMediaRows(rows,projectMediaFilter);
   };
   search.TextChanged+=(s,e)=>{
    projectMediaQuery=search.Text;
    clear.IsEnabled=search.Text.Length!=0;
    ClearProjectMediaSelection();
    PopulateProjectMediaRows(rows,projectMediaFilter);
   };
   clear.Click+=(s,e)=>{search.Clear();search.Focus();};
  }

  void ClearProjectMediaSelection(){
   projectMediaSelection.Clear();
   CloseProjectMediaPreview();
  }

  void AttachProjectMediaMarquee(Grid surface,StackPanel rows,Func<MouseEventArgs,Point> position,Func<ModifierKeys> modifiers){
   var overlay=new Canvas{IsHitTestVisible=false};
   var box=new Border{BorderBrush=UI.Brush("#51AC8C"),BorderThickness=new Thickness(1),
    Background=UI.Brush("#3051AC8C"),CornerRadius=new CornerRadius(4),Visibility=Visibility.Collapsed};
   overlay.Children.Add(box);
   surface.Children.Add(overlay);
   Point? start=null;
   HashSet<string> baseSelection=null;
   Dictionary<string,Rect> frames=null;
   surface.PreviewMouseLeftButtonDown+=(s,e)=>{
    if(!ReferenceEquals(e.OriginalSource,surface)&&!ReferenceEquals(e.OriginalSource,rows))return;
    if(!surface.CaptureMouse())return;
    start=position(e);
    projectMediaCardClickRequest++;
    e.Handled=true;
   };
   Action<Point> update=point=>{
    if(!start.HasValue)return;
    if(frames==null){
     if((point-start.Value).Length<=3)return;
     baseSelection=ProjectMediaMultiSelect(modifiers())
      ?new HashSet<string>(projectMediaSelection,StringComparer.Ordinal):new HashSet<string>(StringComparer.Ordinal);
     frames=rows.Children.OfType<TextBlock>().Where(card=>card.Focusable&&card.Tag is string)
      .ToDictionary(card=>(string)card.Tag,card=>new Rect(card.TranslatePoint(new Point(),surface),card.RenderSize));
     inspector.Focus();
    }
    var rect=new Rect(start.Value,point);
    Canvas.SetLeft(box,rect.X);Canvas.SetTop(box,rect.Y);
    box.Width=rect.Width;box.Height=rect.Height;box.Visibility=Visibility.Visible;
    var selection=new HashSet<string>(baseSelection,StringComparer.Ordinal);
    selection.UnionWith(frames.Where(pair=>rect.IntersectsWith(pair.Value)).Select(pair=>pair.Key));
    if(projectMediaSelection.SetEquals(selection))return;
    projectMediaSelection.Clear();projectMediaSelection.UnionWith(selection);
    UpdateProjectMediaCardSelection(rows);
   };
   surface.PreviewMouseMove+=(s,e)=>{if(start.HasValue){update(position(e));e.Handled=true;}};
   surface.PreviewMouseLeftButtonUp+=(s,e)=>{
    if(!start.HasValue)return;
    update(position(e));
    if(frames==null){
     ClearProjectMediaSelection();UpdateProjectMediaCardSelection(rows);inspector.Focus();
    }
    surface.ReleaseMouseCapture();
    e.Handled=true;
   };
   surface.LostMouseCapture+=(s,e)=>{
    if(!ReferenceEquals(e.OriginalSource,surface))return;
    start=null;baseSelection=null;frames=null;box.Visibility=Visibility.Collapsed;
   };
  }

  void PopulateProjectMediaRows(StackPanel rows,int filter){
   rows.Children.Clear();
   if(Doc==null)return;
   if(projectMediaSelectionSession!=mcpSession){
    projectMediaSelectionSession=mcpSession;projectMediaSelection.Clear();
   }
   if(!showingMediaFavorites)projectMediaSelection.IntersectWith(Doc.Assets.Where(a=>!a.HiddenFromBin).Select(a=>a.Id));
   string folder=ProjectMediaDirectory(Doc),kind=MediaLibraryKinds[filter];
   var recovery=Doc.MissingRelinkableMedia();
   string query=projectMediaQuery.Trim();
   visibleMediaFavorites.Clear();
   if(showingMediaFavorites){
    foreach(var favorite in ReadMediaFavorites().Where(a=>(kind==""||a.kind==kind)&&
     (query.Length==0||CultureInfo.CurrentCulture.CompareInfo.IndexOf(a.name,query,CompareOptions.IgnoreCase)>=0))){
     visibleMediaFavorites[favorite.id]=favorite;
     var row=UI.Text(favorite.name,13);
     row.Focusable=true;row.Margin=new Thickness(4,5,4,5);row.Background=Brushes.Transparent;
     row.Tag=favorite.id;
     AttachProjectMediaCardClick(row,rows,favorite);
     string placement=PlacementLabel(favorite.kind,favorite.path);
     if(placement!=null){
      row.Cursor=Cursors.Hand;
      AttachLibraryDrag(row,ProjectMediaDragFormat,favorite.id);
     }
     var import=InspectorAction("plus",AgentUi("Import into project","导入项目"),async()=>{
      try{await ImportFavorite(favorite);}
      catch(Exception ex){Error(ex);}
     },true);
     var remove=new MenuItem{Header=AgentUi("Remove from favorites","从收藏移除")};
     remove.Click+=(s,e)=>{
      try{
       RemoveSelectedFavorites(projectMediaSelection.Contains(favorite.id)?projectMediaSelection.ToArray():new[]{favorite.id});
      }catch(Exception ex){Error(ex);}
     };
     row.ContextMenu=new ContextMenu();
     row.ContextMenu.Items.Add(remove);
     row.ContextMenu.Opened+=(s,e)=>{
      projectMediaCardClickRequest++;
      if(!projectMediaSelection.Contains(favorite.id))SelectProjectMediaCard(rows,favorite.id,ModifierKeys.None);
      remove.Header=projectMediaSelection.Count>1?AgentUi("Remove selected favorites","移除所选收藏"):
       AgentUi("Remove from favorites","从收藏移除");
     };
     rows.Children.Add(row);
     rows.Children.Add(import);
     if(CanPreviewProjectMedia(favorite.kind,favorite.path)){
      var preview=InspectorAction("play",AgentUi("Preview source","预览源素材"),
       async()=>await OpenProjectMediaPreview(favorite.id,favorite),true);
      preview.Tag="favorite-preview:"+favorite.id;
      rows.Children.Add(preview);
     }
     if(placement!=null){
      var place=InspectorAction("plus",placement,async()=>{
       try{await PlaceFavoriteAt(favorite,position);}
       catch(Exception ex){Error(ex);}
      },true);
      place.Tag="favorite-place:"+favorite.id;
      place.IsEnabled=!ProjectMediaPlacementBusy;
      rows.Children.Add(place);
     }
    }
    projectMediaSelection.IntersectWith(visibleMediaFavorites.Keys);
    UpdateProjectMediaCardSelection(rows);
    if(rows.Children.Count==0)rows.Children.Add(UI.Text(AgentUi("No matching favorites","没有匹配的收藏素材"),12));
    return;
   }
   foreach(var asset in Doc.Assets.Where(a=>(kind==""||a.Kind==kind)&&
    (query.Length==0||CultureInfo.CurrentCulture.CompareInfo.IndexOf(a.Name??"",query,CompareOptions.IgnoreCase)>=0)&&
    (!a.HiddenFromBin||recovery.Contains(ProjectAssetPath(a,folder)))).OrderBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase)){
    var item=MediaView(asset,folder,"project");
    int index=Array.IndexOf(MediaLibraryKinds,item.kind);
    string label=index>0?MediaLibraryLabels[index]:item.kind;
    var marks=projectMediaMarks;
    string markLabel=marks!=null&&marks.Matches(item.id,item.path)&&marks.HasMarks?"  \u00b7  "+marks.Label:"";
    var name=UI.Text(item.name+"  \u00b7  "+label+(item.missing?"  \u00b7  \u6587\u4ef6\u7f3a\u5931":""),13);
    name.Text+=markLabel;
    name.Tag=item.id;name.ToolTip=item.name;
    name.Background=System.Windows.Media.Brushes.Transparent;
    System.Windows.Automation.AutomationProperties.SetAutomationId(name,"MediaCard:"+item.id);
    if(asset.HiddenFromBin)name.Text+="  "+AgentUi("Timeline source","\u65f6\u95f4\u7ebf\u5f15\u7528");
    var remove=new MenuItem{Header=AgentUi("Remove from project media","\u4ece\u7d20\u6750\u7bb1\u79fb\u9664")};
    System.Windows.Automation.AutomationProperties.SetAutomationId(remove,"RemoveMedia:"+item.id);
    var cardMenu=new ContextMenu();
    cardMenu.Items.Add(remove);
    if(!asset.HiddenFromBin){
     name.ContextMenu=cardMenu;
     name.Focusable=true;
     AttachProjectMediaCardClick(name,rows,item);
     var favorite=new MenuItem{IsEnabled=!item.missing};
     var favoriteFolder=MediaFavoriteDirectory(item.path);
     favorite.Header=Directory.Exists(favoriteFolder)?AgentUi("Remove favorite","取消收藏"):AgentUi("Add to favorites","收藏");
     favorite.Tag="favorite-toggle";
     favorite.Click+=async(s,e)=>{
      favorite.IsEnabled=false;
      try{
       var removal=await Task.Run(()=>ToggleMediaFavorite(item,favoriteFolder));
       if(removal!=null)RememberFavoriteRemoval(new[]{removal});
      }
      catch(Exception ex){Error(ex);}
      finally{favorite.IsEnabled=true;}
     };
     cardMenu.Items.Add(favorite);
     cardMenu.Opened+=(s,e)=>{
      favorite.Header=Directory.Exists(favoriteFolder)?AgentUi("Remove favorite","取消收藏"):AgentUi("Add to favorites","收藏");
      projectMediaCardClickRequest++;
      if(!projectMediaSelection.Contains(item.id))SelectProjectMediaCard(rows,item.id,ModifierKeys.None);
      remove.Header=projectMediaSelection.Count>1
       ?AgentUi("Remove selected media","\u79fb\u9664\u6240\u9009\u7d20\u6750")
       :AgentUi("Remove from project media","\u4ece\u7d20\u6750\u7bb1\u79fb\u9664");
     };
    }
    name.Margin=new Thickness(4,5,4,5);
    rows.Children.Add(name);
    string session=mcpSession;
    remove.Click+=(s,e)=>{
     cardMenu.IsOpen=false;
     var targets=projectMediaSelection.Contains(item.id)?projectMediaSelection.ToArray():new[]{item.id};
     string revision=ParityRevision;
     Window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
      if(session!=mcpSession||revision!=ParityRevision)return;
      try{RemoveProjectMedia(item,targets);}catch(Exception ex){Error(ex);}
     }));
    };
    if(item.kind=="audio"||item.kind=="video"||item.kind=="animation"||
     item.kind=="image"&&CanPreviewProjectMedia(item.kind,item.path)){
     var relink=InspectorAction("folder",AgentUi("Relink media…","重新关联素材…"),async()=>{
      if(session!=mcpSession||McpEditorBusy()||ActiveRecordingCrop!=null)return;
      var picker=new Microsoft.Win32.OpenFileDialog{Title=item.name,CheckFileExists=true,
       Filter=item.kind=="video"?"Video|*.mp4;*.mov;*.mkv;*.webm;*.avi":
        item.kind=="animation"?"DogSC HTML|*.html;*.dmhtml;*.htm":
         item.kind=="image"?"Image|*.png;*.jpg;*.jpeg;*.gif":"Audio|*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg;*.opus"};
      if(picker.ShowDialog(Window)!=true)return;
      try{await RelinkProjectMedia(item,picker.FileName);}
      catch(Exception ex){Error(ex);}
     },true);
     relink.Tag="relink:"+item.id;
     System.Windows.Automation.AutomationProperties.SetAutomationId(relink,"RelinkMedia:"+item.id);
     rows.Children.Add(relink);
    }
    if(asset.HiddenFromBin)continue;
    if(CanPreviewProjectMedia(item.kind,item.path)){
     var inspect=InspectorAction("play","\u9884\u89c8\u6e90\u7d20\u6750",async()=>{
      if(session==mcpSession)await OpenProjectMediaPreview(item.id);
     },true);
     inspect.Tag="preview:"+item.id;
     inspect.IsEnabled=!item.missing;
     rows.Children.Add(inspect);
    }
    string action=PlacementLabel(item.kind,item.path);
    if(action!=null){
     bool enabled=!item.missing&&!placingProjectMedia&&!importingProjectMedia;
     if(enabled){
      name.Cursor=System.Windows.Input.Cursors.Hand;
      name.ToolTip=item.name+"  \u00b7  "+(item.kind=="video"?"\u62d6\u5230\u4e3b\u8f68\u6216\u65b0\u589e\u53e0\u5c42\u89c6\u9891":"\u62d6\u5230\u65f6\u95f4\u7ebf");
      AttachLibraryDrag(name,ProjectMediaDragFormat,item.id);
     }
     var place=InspectorAction("plus",action,async()=>{
      if(session!=mcpSession)return;
      try{await PlaceProjectMediaAtPlayhead(item.id);}catch(Exception ex){Error(ex);}
     },true);
     place.Tag="place:"+item.id;
     place.IsEnabled=enabled;
     rows.Children.Add(place);
     if(item.kind=="video"){
      var overlay=InspectorAction("plus","\u6dfb\u52a0\u53e0\u5c42\u89c6\u9891",async()=>{
       if(session!=mcpSession)return;
       try{await PlaceProjectMediaAt(item.id,position,true);}catch(Exception ex){Error(ex);}
      },true);
      overlay.Tag="layer:"+item.id;
      overlay.IsEnabled=enabled;
      rows.Children.Add(overlay);
     }else if(item.kind=="animation"){
      var main=InspectorAction("plus",AgentUi("Insert on main track","插入主轨"),async()=>{
       if(session!=mcpSession)return;
       try{await PlaceProjectMediaAt(item.id,position,animationMain:true);}catch(Exception ex){Error(ex);}
      },true);
      main.Tag="main:"+item.id;
      main.IsEnabled=enabled;
      rows.Children.Add(main);
     }
    }
   }
   UpdateProjectMediaCardSelection(rows);
   if(rows.Children.Count==0)rows.Children.Add(UI.Text(query.Length!=0?AgentUi("No matching media","没有找到相关素材"):
    "\u6b64\u5206\u7c7b\u8fd8\u6ca1\u6709\u7d20\u6750\u3002",12,"#727B7A"));
  }

  void AttachProjectMediaCardClick(TextBlock card,StackPanel rows,MediaRow item){
   string session=mcpSession;
   bool favorite=item.scope=="library";
   Point? down=null;
   int clicks=0;
   card.PreviewMouseLeftButtonDown+=(s,e)=>{
    projectMediaCardClickRequest++;
    down=null;
    card.Focus();
    var modifiers=Keyboard.Modifiers;
    SelectProjectMediaCard(rows,item.id,modifiers);
    if(ProjectMediaMultiSelect(modifiers)){e.Handled=true;return;}
    if(item.missing||session!=mcpSession||e.ClickCount>2)return;
    if(e.ClickCount==2&&PlacementLabel(item.kind,item.path)==null)return;
    clicks=e.ClickCount;
    down=e.GetPosition(card);
   };
   card.PreviewMouseMove+=(s,e)=>{
    if(!down.HasValue)return;
    var delta=e.GetPosition(card)-down.Value;
    if(Math.Abs(delta.X)>=SystemParameters.MinimumHorizontalDragDistance||
     Math.Abs(delta.Y)>=SystemParameters.MinimumVerticalDragDistance)down=null;
   };
   card.LostMouseCapture+=(s,e)=>down=null;
   card.PreviewMouseLeftButtonUp+=async(s,e)=>{
    if(!down.HasValue)return;
    down=null;
    int request=projectMediaCardClickRequest;
    try{
     if(clicks==2){
      await Dispatcher.Yield(DispatcherPriority.Background);
      if(request==projectMediaCardClickRequest&&session==mcpSession&&tab==ProjectMediaLibraryTab&&!ProjectMediaPlacementBusy){
       if(favorite)await PlaceFavoriteAt(item,position);
       else await PlaceProjectMediaAtPlayhead(item.id);
      }
      return;
     }
     await Task.Delay(System.Windows.Forms.SystemInformation.DoubleClickTime);
     if(request==projectMediaCardClickRequest&&session==mcpSession&&tab==ProjectMediaLibraryTab&&
      !ProjectMediaPlacementBusy&&CanPreviewProjectMedia(item.kind,item.path))
      await OpenProjectMediaPreview(item.id,favorite?item:null);
    }catch(Exception ex){if(session==mcpSession&&!closing)Error(ex);}
   };
  }

  static bool ProjectMediaMultiSelect(ModifierKeys modifiers){
   return (modifiers&(ModifierKeys.Control|ModifierKeys.Shift))!=0;
  }

  void SelectProjectMediaCard(StackPanel rows,string id,ModifierKeys modifiers){
   if(ProjectMediaMultiSelect(modifiers)){
    if(!projectMediaSelection.Add(id))projectMediaSelection.Remove(id);
   }else{
    projectMediaSelection.Clear();
    projectMediaSelection.Add(id);
   }
   UpdateProjectMediaCardSelection(rows);
  }

  void UpdateProjectMediaCardSelection(StackPanel rows){
   foreach(var card in rows.Children.OfType<TextBlock>().Where(t=>t.Tag is string))
    card.Background=projectMediaSelection.Contains((string)card.Tag)
     ?UI.Brush(dark?"#274239":"#D9EEE5"):System.Windows.Media.Brushes.Transparent;
  }

  bool ProjectMediaHasKeyboardOwner(IInputElement target){
   if(tab!=ProjectMediaLibraryTab)return false;
   for(var node=target as DependencyObject;node!=null;){
    if(ReferenceEquals(node,inspector))return true;
    var visual=node as Visual;
    node=visual!=null?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);
   }
   return false;
  }

  bool TryProjectMediaDelete(Key key,ModifierKeys modifiers,IInputElement target,bool repeat){
   if(key!=Key.Delete||modifiers!=ModifierKeys.None||!ProjectMediaHasKeyboardOwner(target))return false;
   if(!repeat&&Doc!=null&&projectMediaSelection.Count!=0){
    if(showingMediaFavorites){
     try{RemoveSelectedFavorites(projectMediaSelection.ToArray());}catch(Exception ex){Error(ex);}
     return true;
    }
    var anchor=Doc.Assets.FirstOrDefault(a=>!a.HiddenFromBin&&projectMediaSelection.Contains(a.Id));
    if(anchor!=null){
     inspector.Focus(); // Keep keyboard ownership if the selected row disappears.
     try{RemoveProjectMedia(MediaView(anchor,ProjectMediaDirectory(Doc),"project"),projectMediaSelection.ToArray());}
     catch(Exception ex){Error(ex);}
    }
   }
   // No selection (or a busy/blocked operation) still belongs to this panel.
   return true;
  }

  void RemoveProjectMedia(MediaRow item,string[] ids){
   if(Doc==null||ProjectMediaPlacementBusy||McpEditorBusy()||ActiveRecordingCrop!=null)return;
   var asset=Doc.Assets.SingleOrDefault(a=>a.Id==item.id);
   if(asset==null||asset.HiddenFromBin)return;
   string path=ProjectAssetPath(asset,ProjectMediaDirectory(Doc));
   if(!String.Equals(path,item.path,StringComparison.OrdinalIgnoreCase))return;
   var targets=new HashSet<string>(ids,StringComparer.Ordinal);
   var entries=Doc.Assets.Where(a=>targets.Contains(a.Id)&&!a.HiddenFromBin).ToArray();
   if(entries.Length==0)return;
   CloseProjectMediaPreview();
   string folder=ProjectMediaDirectory(Doc);
   if(projectMediaMarks!=null&&entries.Any(a=>projectMediaMarks.Matches(a.Id,ProjectAssetPath(a,folder))))projectMediaMarks=null;
   projectMediaSelection.ExceptWith(targets);
   CommitParity(new Dictionary<string,object>{{"revision",ParityRevision}},draft=>{
    foreach(var entry in draft.Assets.Where(a=>targets.Contains(a.Id)&&!a.HiddenFromBin).ToArray()){
     if(draft.BinMediaHasProjectReference(entry,ProjectAssetPath(entry,folder)))entry.HiddenFromBin=true;
     else draft.Assets.Remove(entry);
    }
   },relinkingMedia:true);
   Status(AgentUi("Removed from project media. Files were not deleted.","\u5df2\u4ece\u7d20\u6750\u7bb1\u79fb\u9664\uff0c\u672a\u5220\u9664\u6587\u4ef6\u3002"));
  }

  async Task RelinkProjectMedia(MediaRow item,string replacement){
   if(Doc==null||McpEditorBusy()||ActiveRecordingCrop!=null)return;
   var project=Doc;
   string revision=ParityRevision;
   string path=Path.GetFullPath(replacement);
   if(path.StartsWith(@"\\")||!File.Exists(path)||MediaKind(path)!=item.kind)
    throw new ArgumentException(AgentUi("Choose a local file of the same media type.","请选择同类型的本地文件。"));
   if(String.Equals(item.path,path,StringComparison.OrdinalIgnoreCase))return;
   if(item.kind=="image"&&(!CanPreviewProjectMedia("image",path)||
    project.Cuts.Any(c=>String.Equals(c.StillImagePath,item.path,StringComparison.OrdinalIgnoreCase))))
    throw new ArgumentException(AgentUi("Choose a supported image that is not replacing a main-track still source.",
     "\u8bf7\u9009\u62e9\u53d7\u652f\u6301\u7684\u56fe\u7247\uff1b\u6682\u4e0d\u652f\u6301\u91cd\u65b0\u5173\u8054\u4e3b\u8f68\u9759\u5e27\u6e90\u3002"));
   var video=item.kind=="video"?await Task.Run(()=>ProjectVideo.Probe(path,localOnly:true)):null;
   string html=null;
   double audioDuration=0;
   if(item.kind=="animation"){
    html=await Task.Run(()=>{
     var source=ReadProjectMotionSource(path);
     MotionBrowser.Render(source,0,320,180,ScriptData(source,"dogsc-params"));
     return source;
    });
   }else if(item.kind=="image"){
    await Task.Run(()=>LoadProjectMediaPreview(new ProjectMediaPreviewData{Kind="image",Path=path}));
   }else if(video==null||video.HasAudio){
    audioDuration=await Task.Run(()=>{
     double duration;
     if(!ProjectAudio.TryProbeLocalSound(path,out duration))throw new ArgumentException("The replacement has no readable audio.");
     return duration;
    });
   }
   if(Doc!=project||McpEditorBusy()||ActiveRecordingCrop!=null||revision!=ParityRevision)
    throw new InvalidOperationException(AgentUi("The project changed. Reopen the media library and try again.","项目已变化。请重新打开素材库后再试。"));
   CommitParity(new Dictionary<string,object>{{"revision",revision}},draft=>{
    if(html!=null){
     foreach(var motion in draft.MotionClips.Where(m=>String.Equals(MotionAssetPath(draft,m),item.path,StringComparison.OrdinalIgnoreCase))){
      motion.Html=html;
      motion.TemplatePath=null;
     }
    }
    draft.RelinkBinMedia(item.id,item.path,path,video,audioDuration);
   },relinkingMedia:true);
   CloseProjectMediaPreview();
   Status(Doc.MissingRelinkableMedia().Count==0?"素材已重新关联。":"素材已重新关联。项目仍有缺失素材。");
  }

  static bool CanPreviewProjectMedia(string kind,string path){
   return kind=="video"||kind=="audio"||kind=="animation"&&IsMotionHtml(path)||(kind=="image"&&PlacementLabel(kind,path)!=null);
  }

  sealed class ProjectMediaMarks {
   internal string Id,Path;
   internal double Duration;
   internal double? In,Out;
   internal bool HasMarks {get{return In.HasValue||Out.HasValue;}}
   internal bool Matches(string id,string path){return Id==id&&String.Equals(Path,path,StringComparison.OrdinalIgnoreCase);}
   internal string Label {get{
    return "\u5165 "+(In.HasValue?UI.Time(In.Value):"\u5f00\u5934")+" / \u51fa "+(Out.HasValue?UI.Time(Out.Value):"\u672b\u5c3e");
   }}
  }

  static double SourceMarkTime(double? mark,double fallback,double duration){
   return mark.HasValue?EditDocument.Clamp(mark.Value,0,duration):fallback;
  }

  static void GetProjectMediaRange(double duration,double? markIn,double? markOut,out double start,out double end){
   start=SourceMarkTime(markIn,0,duration);
   end=SourceMarkTime(markOut,duration,duration);
   if((markIn.HasValue||markOut.HasValue)&&end-start<.05-1e-8)
    throw new ArgumentException("\u5165\u70b9\u548c\u51fa\u70b9\u4e4b\u95f4\u9700\u8981\u81f3\u5c11 0.05 \u79d2\u3002");
  }

  sealed class ProjectMediaPreviewData {
   internal string Id,Kind,Path,Name;
   internal string Html;
   internal double Duration;
   internal BitmapSource Poster;
  }

  ProjectMediaPreviewData DescribeProjectMediaPreview(string id){
   if(Doc==null)throw new InvalidOperationException("No project is open.");
   var asset=Doc.Assets.FirstOrDefault(a=>!a.HiddenFromBin&&a.Id==id);
   if(asset==null)throw new ArgumentException("The selected media is not part of this project.");
   var path=ProjectAssetPath(asset,ProjectMediaDirectory(Doc));
   if(!CanPreviewProjectMedia(asset.Kind,path))throw new ArgumentException("This media format cannot be previewed.");
   if(!File.Exists(path))throw new FileNotFoundException("The project media file is missing.",path);
   return new ProjectMediaPreviewData{Id=id,Kind=asset.Kind,Name=asset.Name,Path=path};
  }

  static void LoadProjectMediaPreview(ProjectMediaPreviewData media){
   if(media.Kind=="audio"){
    media.Duration=ProjectAudio.ProbeAudio(media.Path);
   }else if(media.Kind=="video"){
    media.Duration=ProjectVideo.Probe(media.Path).SourceDuration;
    media.Poster=UI.Image(StudioMedia.Frame(media.Path,0,640,maxDimension:720));
   }else if(media.Kind=="animation"){
    media.Html=ReadProjectMotionSource(media.Path);
    media.Duration=MotionPreviewDuration(media.Html);
    media.Poster=UI.Image(MotionBrowser.Render(media.Html,0,640,360));
   }else{
    using(var file=File.OpenRead(media.Path)){
     var image=new BitmapImage();
     image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=720;image.StreamSource=file;image.EndInit();
     image.Freeze();media.Poster=image;
    }
   }
  }

  void CloseProjectMediaPreview(){
   projectMediaCardClickRequest++;
   projectMediaPreviewRequest++;
   if(projectMediaPreview!=null)projectMediaPreview.Close();
  }

  async Task OpenProjectMediaPreview(string id,MediaRow favorite=null){
   projectMediaCardClickRequest++;
   if(projectMediaPreview!=null&&projectMediaPreviewId==id)return;
   CloseProjectMediaPreview();
   int request=projectMediaPreviewRequest;
   try{
    var media=favorite==null?DescribeProjectMediaPreview(id):
     new ProjectMediaPreviewData{Id=id,Kind=favorite.kind,Name=favorite.name,Path=favorite.path};
    await Task.Run(()=>LoadProjectMediaPreview(media));
    if(request!=projectMediaPreviewRequest||closing)return;
    Pause();
    var window=BuildProjectMediaPreview(media);
    window.Owner=Window;
    window.WindowStartupLocation=WindowStartupLocation.CenterOwner;
    projectMediaPreview=window;projectMediaPreviewId=id;
    window.Closed+=(s,e)=>{
     if(projectMediaPreview==window){projectMediaPreview=null;projectMediaPreviewId=null;}
    };
    window.Show();
   }catch(Exception ex){if(request==projectMediaPreviewRequest&&!closing)Error(ex);}
  }

  Window BuildProjectMediaPreview(ProjectMediaPreviewData media){
   var window=new Window{Title="\u6e90\u7d20\u6750\u9884\u89c8 \u00b7 "+media.Name,Width=650,Height=460,
    MinWidth=320,MinHeight=200,ShowInTaskbar=false,FontFamily=Window.FontFamily,Background=UI.Brush(dark?"#18191B":"#F8F9F9")};
   if(projectMediaMarks==null||!projectMediaMarks.Matches(media.Id,media.Path)){
    projectMediaMarks=media.Duration>0?new ProjectMediaMarks{Id=media.Id,Path=media.Path,Duration=media.Duration}:null;
    if(tab==ProjectMediaLibraryTab)BuildInspector();
   }
   var panel=new DockPanel{Margin=new Thickness(12)};
   window.Content=panel;
   var status=UI.Text(media.Name,13,dark?"#D8DFDC":"#485753");
   status.TextTrimming=TextTrimming.CharacterEllipsis;
   DockPanel.SetDock(status,Dock.Top);panel.Children.Add(status);
   var picture=new System.Windows.Controls.Image{Name="SourcePoster",Source=media.Poster,Stretch=Stretch.Uniform};
   if(media.Duration<=0){panel.Children.Add(picture);return window;}

   var controls=new StackPanel{Margin=new Thickness(0,8,0,0)};
   DockPanel.SetDock(controls,Dock.Bottom);panel.Children.Add(controls);
   var slider=new Slider{Name="SourcePosition",Minimum=0,Maximum=media.Duration,IsMoveToPointEnabled=true};
   System.Windows.Automation.AutomationProperties.SetName(slider,"\u6e90\u7d20\u6750\u64ad\u653e\u4f4d\u7f6e");
   var clock=UI.Text("",12,dark?"#D8DFDC":"#485753");
   var play=UI.Button(EditorLanguage.T("\u64ad\u653e"),()=>{});
   play.Name="SourceTransport";
   controls.Children.Add(slider);controls.Children.Add(clock);controls.Children.Add(play);
   var marks=projectMediaMarks;
   var marksLabel=UI.Text(marks.Label,12,dark?"#D8DFDC":"#485753");
   var markActions=new WrapPanel();
   controls.Children.Add(marksLabel);
   controls.Children.Add(markActions);
   Action updateMarks=()=>{
    marksLabel.Text=marks.HasMarks?marks.Label:"\u672a\u8bbe\u6807\u8bb0\uff1a\u4f7f\u7528\u5b8c\u6574\u7d20\u6750";
    if(tab==ProjectMediaLibraryTab)BuildInspector();
   };
   var markIn=UI.Button("\u8bbe\u5165\u70b9",()=>{
    marks.In=slider.Value;
    if(marks.Out.HasValue&&marks.Out.Value<=slider.Value)marks.Out=null;
    updateMarks();
   });
   markIn.Name="SetSourceIn";markActions.Children.Add(markIn);
   var markOut=UI.Button("\u8bbe\u51fa\u70b9",()=>{
    marks.Out=slider.Value;
    if(marks.In.HasValue&&marks.In.Value>=slider.Value)marks.In=null;
    updateMarks();
   });
   markOut.Name="SetSourceOut";markActions.Children.Add(markOut);
   var clear=UI.Button("\u6e05\u9664\u6807\u8bb0",()=>{marks.In=marks.Out=null;updateMarks();});
   clear.Name="ClearSourceMarks";markActions.Children.Add(clear);
   if(!marks.HasMarks)marksLabel.Text="\u672a\u8bbe\u6807\u8bb0\uff1a\u4f7f\u7528\u5b8c\u6574\u7d20\u6750";
   var viewport=new Grid();
   panel.Children.Add(viewport);
   var loop=new CheckBox{Content=AgentUi("Loop","循环"),Name="SourceLoop"};
   controls.Children.Add(loop);
   if(media.Kind=="animation"){
    viewport.Children.Add(picture);
    AttachMotionSourcePlayback(window,media,picture,slider,play,clock,status,loop,marks);
    return window;
   }
   var player=new MediaElement{Name="SourcePlayer",LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,Stretch=Stretch.Uniform,
    Visibility=media.Kind=="audio"?Visibility.Hidden:Visibility.Visible};
   viewport.Children.Add(player);
   viewport.Children.Add(picture);
   bool ready=false,running=false,polling=false;
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(100)};
   var scrub=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(140)};
   CancellationTokenSource frameWork=null;
   scrub.Tick+=async(s,e)=>{
    scrub.Stop();
    if(ready||running)return;
    double time=Math.Min(slider.Value,Math.Max(0,media.Duration-.05));
    var work=new CancellationTokenSource();
    frameWork=work;
    try{
     var frame=await Task.Run(()=>UI.Image(StudioMedia.Frame(media.Path,time,640,work.Token,maxDimension:720)));
     if(!work.IsCancellationRequested&&!ready&&!running)picture.Source=frame;
    }catch(OperationCanceledException){}
     catch(Exception){if(!work.IsCancellationRequested)status.Text=media.Name+" \u00b7 \u65e0\u6cd5\u9884\u89c8\u6b64\u5e27";}
    finally{if(frameWork==work)frameWork=null;work.Dispose();}
   };
   Action stopScrub=()=>{scrub.Stop();if(frameWork!=null)frameWork.Cancel();};
   Action timeLabel=()=>clock.Text=UI.Time(slider.Value)+" / "+UI.Time(media.Duration);
   Action pause=()=>{running=false;timer.Stop();if(player.Source!=null)player.Pause();play.Content="\u64ad\u653e";};
   Action<double> setClock=time=>{polling=true;slider.Value=time;polling=false;};
   Action<bool> endRange=naturalEnd=>{
    var bounds=SourcePlaybackRange(marks,media.Duration);
    if(loop.IsChecked==true&&running){
     player.Position=TimeSpan.FromSeconds(bounds.Item1);
     setClock(bounds.Item1);
     if(naturalEnd)player.Play();
    }else{
     pause();
     player.Position=TimeSpan.FromSeconds(bounds.Item2);
     setClock(bounds.Item2);
    }
   };
   timer.Interval=TimeSpan.FromMilliseconds(33);
   timer.Tick+=(s,e)=>{
    if(!ready||!running)return;
    double time=player.Position.TotalSeconds;
    if(time>=SourcePlaybackRange(marks,media.Duration).Item2)endRange(false);
    else setClock(time);
   };
   slider.ValueChanged+=(s,e)=>{
    if(!polling){
     if(ready)player.Position=TimeSpan.FromSeconds(slider.Value);
     else if(!running&&media.Kind=="video"){stopScrub();scrub.Start();}
    }
    timeLabel();
   };
   player.MediaOpened+=(s,e)=>{
    ready=true;
    if(media.Kind=="video")picture.Visibility=Visibility.Collapsed;
    player.Position=TimeSpan.FromSeconds(slider.Value);
   };
   player.MediaEnded+=(s,e)=>{if(running)endRange(true);};
   player.MediaFailed+=(s,e)=>{
    running=false;ready=false;timer.Stop();play.IsEnabled=false;
    play.Content="\u65e0\u6cd5\u64ad\u653e";
    status.Text=media.Name+" \u00b7 "+e.ErrorException.Message;
    picture.Visibility=Visibility.Visible;
   };
   play.Click+=(s,e)=>{
    if(running){pause();return;}
    var bounds=SourcePlaybackRange(marks,media.Duration);
    if(slider.Value<bounds.Item1-.01||slider.Value>=bounds.Item2-.01)slider.Value=bounds.Item1;
    stopScrub();
    if(player.Source==null)player.Source=new Uri(media.Path);
    player.Play();running=true;play.Content="\u6682\u505c";timer.Start();
   };
   window.Deactivated+=(s,e)=>{if(running)pause();};
   window.Closed+=(s,e)=>{stopScrub();timer.Stop();player.Close();};
   timeLabel();
   return window;
  }

  static Tuple<double,double> SourcePlaybackRange(ProjectMediaMarks marks,double duration){
   double from=marks.In??0,until=marks.Out??duration;
   return until-from>=.05?Tuple.Create(from,until):Tuple.Create(0d,duration);
  }

  static double MotionPreviewDuration(string html){
   double duration=MotionDuration(html,3);
   return EditDocument.Finite(duration)&&duration>0?Math.Max(.2,duration):3;
  }

  static void AttachMotionSourcePlayback(Window window,ProjectMediaPreviewData media,System.Windows.Controls.Image picture,
   Slider slider,Button play,TextBlock clock,TextBlock status,CheckBox loop,ProjectMediaMarks marks){
   var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(33)};
   var elapsed=new System.Diagnostics.Stopwatch();
   bool closed=false,rendering=false,ticking=false;
   int seekVersion=0;
   double anchor=0,painted=0;
   Action updateClock=()=>clock.Text=UI.Time(slider.Value)+" / "+UI.Time(media.Duration);
   Action pause=()=>{timer.Stop();elapsed.Stop();play.Content="播放";};
   Func<Task> render=async()=>{
    if(closed||rendering)return;
    rendering=true;
    try{
     do{
      int version=seekVersion;
      double time=Math.Floor((slider.Value+1e-8)*30)/30;
      if(time==painted)return;
      var frame=await Task.Run(()=>UI.Image(MotionBrowser.Render(media.Html,time,640,360)));
      if(closed)return;
      if(version==seekVersion){picture.Source=frame;painted=time;}
      if(timer.IsEnabled||Math.Abs(slider.Value-time)<1d/30&&version==seekVersion)return;
     }while(!closed);
    }catch(Exception){
     if(!closed){pause();status.Text=media.Name+" · 无法预览此帧";}
    }finally{rendering=false;}
   };
   slider.ValueChanged+=async(s,e)=>{
    updateClock();
    if(!ticking){
     seekVersion++;
     if(timer.IsEnabled){anchor=slider.Value;elapsed.Restart();}
     await render();
    }
   };
   timer.Tick+=async(s,e)=>{
    var bounds=SourcePlaybackRange(marks,media.Duration);
    double time=anchor+elapsed.Elapsed.TotalSeconds;
    if(time>=bounds.Item2){
     time=bounds.Item2;
     if(loop.IsChecked==true){time=anchor=bounds.Item1;elapsed.Restart();}
     else pause();
    }
    ticking=true;slider.Value=time;ticking=false;
    await render();
   };
   play.Click+=async(s,e)=>{
    if(timer.IsEnabled){pause();await render();return;}
    var bounds=SourcePlaybackRange(marks,media.Duration);
    if(slider.Value<bounds.Item1||slider.Value>=bounds.Item2-.01)slider.Value=bounds.Item1;
    anchor=slider.Value;elapsed.Restart();play.Content="暂停";timer.Start();
   };
   window.Deactivated+=(s,e)=>pause();
   window.Closed+=(s,e)=>{closed=true;pause();};
   updateClock();
  }

  static string PlacementLabel(string kind,string path){
   if(kind=="video")return "\u63d2\u5165\u4e3b\u8f68";
   if(kind=="audio")return "\u52a0\u5165\u97f3\u8f68";
   if(kind=="animation")return "\u6dfb\u52a0\u52a8\u6548";
   if(kind=="image"&&new[]{".png",".jpg",".jpeg",".gif"}.Contains(Path.GetExtension(path).ToLowerInvariant()))return "\u6dfb\u52a0\u4e3a\u8d34\u56fe";
   return null;
  }

  bool ProjectMediaPlacementBusy {get{
   return Doc==null||placingProjectMedia||importingProjectMedia||loadingProjects!=0||closing||recordingWorkSuspended||mcpExporting;
  }}

  void DrawProjectMediaDropRows(){
   if(tab!=ProjectMediaLibraryTab)return;
   projectMediaDropTop=timeline.Height;
   var labels=Find<StackPanel>("TimelineLabels");
   double gap=projectMediaDropTop-labels.Children.OfType<FrameworkElement>().Sum(row=>row.Height);
   if(gap>0)labels.Children.Add(new Border{Height=gap});
   foreach(string title in new[]{"\u65b0\u589e\u8d34\u56fe","\u65b0\u589e\u97f3\u8f68","\u65b0\u589e\u53e0\u5c42\u89c6\u9891","\u65b0\u589e\u52a8\u6548"}){
    labels.Children.Add(new Border{Height=ProjectMediaDropRowHeight,Child=CompactTrackLabel("folder",title)});
    var lane=new Border{Width=timeline.Width,Height=ProjectMediaDropRowHeight-4,Background=UI.Brush(dark?"#25362F":"#EBF4EF"),IsHitTestVisible=false};
    Canvas.SetTop(lane,timeline.Height);
    timeline.Children.Add(lane);
    timeline.Height+=ProjectMediaDropRowHeight;
   }
   AdaptiveChrome();
  }

  bool ProjectMediaDropTarget(IDataObject data,Point at,out string id,out double time,out double top,out double bottom,out bool videoOverlay){
   id=null;time=top=bottom=0;videoOverlay=false;
   if(ProjectMediaPlacementBusy||tab!=ProjectMediaLibraryTab||!HasProjectMediaDropRows||!TimelineDropPoint(at))return false;
   id=LibraryDragId(data,ProjectMediaDragFormat);
   if(id==null)return false;
   string sourceId=id;
   MediaRow item;
   if(!visibleMediaFavorites.TryGetValue(id,out item)){
    var asset=Doc.Assets.FirstOrDefault(a=>!a.HiddenFromBin&&a.Id==sourceId);
    if(asset==null)return false;
    item=MediaView(asset,ProjectMediaDirectory(Doc),"project");
   }
   if(PlacementLabel(item.kind,item.path)==null||!File.Exists(item.path))return false;
   if(item.kind=="audio"){
    foreach(var row in projectAudioDropRows)
     if(at.Y>=row.Key&&at.Y<projectAudioDropEnds[row.Key]){
      top=row.Key;bottom=projectAudioDropEnds[top];
      time=ProjectMediaPlacementTime(item.kind,at.X/timeline.Width*Doc.Length,false);
      return true;
     }
   }
   else{
    if(emptyVisualDropTop>=0&&at.Y>=emptyVisualDropTop&&at.Y<emptyVisualDropTop+40){
     top=emptyVisualDropTop;bottom=top+40;
     videoOverlay=item.kind=="video";
     time=ProjectMediaPlacementTime(item.kind,at.X/timeline.Width*Doc.Length,videoOverlay);
     return true;
    }
    foreach(var row in projectVisualDropRows.Values)
     if(at.Y>=row.Item1&&at.Y<row.Item2){
      top=row.Item1;bottom=row.Item2;
      videoOverlay=item.kind=="video";
      time=ProjectMediaPlacementTime(item.kind,at.X/timeline.Width*Doc.Length,videoOverlay);
      return true;
     }
   }
   bool main=(item.kind=="video"||item.kind=="animation")&&at.Y>=RecordingLaneTop&&at.Y<RecordingLaneBottom;
   top=main?RecordingLaneTop:item.kind=="video"?ProjectMediaVideoLayerDropTop:
    projectMediaDropTop+(item.kind=="animation"?3:item.kind=="audio"?1:0)*ProjectMediaDropRowHeight;
   bottom=main?RecordingLaneBottom:top+ProjectMediaDropRowHeight;
   if(at.Y<top||at.Y>=bottom)return false;
   videoOverlay=item.kind=="video"&&!main;
   time=main?MainTrackPlacementTime(at.X/timeline.Width*Doc.Length):ProjectMediaPlacementTime(item.kind,at.X/timeline.Width*Doc.Length,videoOverlay);
   return true;
  }

  double ProjectMediaPlacementTime(string kind,double time,bool videoOverlay){
   return kind=="video"&&!videoOverlay?MainTrackPlacementTime(time):EditDocument.Clamp(time,0,Math.Max(0,Doc.Length-.001));
  }

  Task PlaceProjectMediaAtPlayhead(string id){return PlaceProjectMediaAt(id,position);}

  Task<string> ImportFavorite(MediaRow favorite){
   return ImportProjectMedia(new Dictionary<string,object>{{"paths",new System.Collections.ArrayList(new[]{favorite.path})}},
    favorite.name,favorite.source,true);
  }

  async Task PlaceFavoriteAt(MediaRow favorite,double start,bool videoOverlay=false,bool animationMain=false,string audioLane=null,string visualLane=null){
   if(ProjectMediaPlacementBusy)return;
   string session=mcpSession;
   var marks=projectMediaMarks;
   ProjectMediaMarks sourceMarks=null;
   if(marks!=null&&marks.Matches(favorite.id,favorite.path)&&marks.HasMarks){
    double from,until;
    GetProjectMediaRange(marks.Duration,marks.In,marks.Out,out from,out until);
    sourceMarks=new ProjectMediaMarks{In=marks.In,Out=marks.Out};
   }
   else CloseProjectMediaPreview();
   string result=await ImportFavorite(favorite);
   if(session!=mcpSession||closing)return;
   var imported=(System.Collections.IList)Map(McpPipe.Json().DeserializeObject(result))["media"];
   await PlaceProjectMediaAt((string)Map(imported[0])["id"],start,videoOverlay,animationMain,sourceMarks,audioLane,visualLane);
  }

  async Task PlaceProjectMediaAt(string id,double time,bool videoOverlay=false,bool animationMain=false,ProjectMediaMarks sourceMarks=null,
   string audioLane=null,string visualLane=null){
   projectMediaCardClickRequest++;
   if(ProjectMediaPlacementBusy)
    throw new InvalidOperationException("The editor is busy or no project is open.");
   var asset=Doc.Assets.FirstOrDefault(a=>!a.HiddenFromBin&&a.Id==id);
   if(asset==null)throw new ArgumentException("The selected media is not part of this project.");
   string path=ProjectAssetPath(asset,ProjectMediaDirectory(Doc)),expected=ParityRevision;
   if(PlacementLabel(asset.Kind,path)==null||(videoOverlay&&asset.Kind!="video"))throw new ArgumentException("This media format is not supported for direct placement.");
   if(!File.Exists(path))throw new FileNotFoundException("The project media file is missing.",path);
   double length=Doc.Length,start=animationMain&&asset.Kind=="animation"?MainTrackPlacementTime(time):ProjectMediaPlacementTime(asset.Kind,time,videoOverlay);
   var marks=projectMediaMarks;
   var activeMarks=sourceMarks??(marks!=null&&marks.Matches(id,path)?marks:null);
   double? markIn=activeMarks==null?null:activeMarks.In,markOut=activeMarks==null?null:activeMarks.Out;
   placingProjectMedia=true;
   try{
    if(tab==ProjectMediaLibraryTab)BuildInspector();
    if(asset.Kind=="animation"){
     string html=await Task.Run(()=>SnapshotMotionResources(path)??ReadHtml(path));
     Tuple<double,double> range=null;
     if(markIn.HasValue||markOut.HasValue){
      double from,until;
      GetProjectMediaRange(MotionPreviewDuration(html),markIn,markOut,out from,out until);
      range=Tuple.Create(from,until);
     }
     await CreateMotion(new Dictionary<string,object>{{"name",asset.Name},{"html",html},
      {"placement",animationMain?"main":"overlay"},{"start",start},{"revision",expected}},true,asset,range,visualLane);
     if(!animationMain)RevealVisualLayers();
     Seek(start);
     return;
    }
    var edit=await Task.Run<Action<EditDocument>>(()=>{
     if(videoOverlay){
      var clip=ProjectVideo.Probe(path);
      double from,until;
      GetProjectMediaRange(clip.SourceDuration,markIn,markOut,out from,out until);
      clip.Name=asset.Name;clip.Start=start;clip.SourceStart=from;
      clip.CameraMode=NewVideoCameraMode();
      clip.Duration=Math.Min(until-from,length-start);
      clip.TimelineLane=visualLane;
      return d=>{d.VideoClips.Add(clip);d.StackVisualDrop("v:"+clip.Id,visualLane);};
     }
     if(asset.Kind=="video"){
      var clip=CreateRecordingCut(StudioMedia.Import(path));
      double from,until;
      GetProjectMediaRange(clip.SourceDuration,markIn,markOut,out from,out until);
      clip.Start=from;clip.End=until;clip.OverlayVideoOrigin=OverlayVideoFromCut(clip,asset.Name);
      clip.MacSegmentCanvasStyle=new Appearance{Frame="none",Padding=0,Radius=0,Shadow=0,Background="solid"};
      return d=>InsertMainCut(d,start,clip);
     }
     if(asset.Kind=="audio"){
      double duration=ProjectAudio.ProbeAudio(path);
      double from,until;
      GetProjectMediaRange(duration,markIn,markOut,out from,out until);
      var audio=new AudioClip{Path=path,Name=asset.Name,Kind="music",Start=start,SourceStart=from,
       Duration=Math.Min(until-from,length-start),SourceDuration=duration,TimelineLane=audioLane};
      return d=>d.AudioClips.Add(audio);
     }
     var overlay=OverlayClip.Image(path,start,Math.Min(length,start+3));
     overlay.Name=asset.Name;overlay.TimelineLane=visualLane;
     return d=>{d.Overlays.Add(overlay);d.StackVisualDrop("s:"+overlay.Id,visualLane);};
    });
    if(expected!=ParityRevision||closing||loadingProjects!=0||recordingWorkSuspended||mcpExporting)
     throw new ArgumentException("The project changed while preparing the media.");
    CommitParity(new Dictionary<string,object>{{"revision",expected}},edit);
    if(asset.Kind=="audio")SetTimelineTrackVisibility(TimelineOptionalTrack.Audio,true);
    if(asset.Kind=="image"||videoOverlay)RevealVisualLayers();
    Seek(start);if(asset.Kind=="video"&&!videoOverlay)LoadThumbnails();
   }finally{
    placingProjectMedia=false;
    if(!closing&&tab==ProjectMediaLibraryTab)BuildInspector();
   }
  }

  async void ChooseProjectMediaFiles(){
   if(Doc==null||importingProjectMedia)return;
   var picker=new Microsoft.Win32.OpenFileDialog{
    Filter="\u9879\u76ee\u7d20\u6750|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.svg;*.mp4;*.mov;*.mkv;*.webm;*.avi;*.wav;*.mp3;*.m4a;*.aac;*.flac;*.ogg;*.opus;*.html;*.dmhtml;*.htm",
    Multiselect=true,CheckFileExists=true
   };
   if(picker.ShowDialog(Window)!=true)return;
   try{await ImportProjectMediaManually(picker.FileNames);}
   catch(Exception ex){Error(ex);}
  }

  Task<string> ImportProjectMediaManually(string[] paths){
   return ImportProjectMedia(new Dictionary<string,object>{{"paths",new System.Collections.ArrayList(paths)}},manual:true);
  }

  static string MediaHome {
   get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "DogSC.Windows", "McpMedia"); }
  }

  internal static string ProjectMediaDirectory(EditDocument doc) {
   Guid id;
   if (!Guid.TryParseExact(doc.AssetWorkspaceId, "N", out id)) throw new ArgumentException("Invalid project media folder ID.");
   return Path.Combine(MediaHome, "projects", id.ToString("N"));
  }

  static bool RetiredMacAnimation(string path){
   string extension=Path.GetExtension(path);
   return String.Equals(extension,".riv",StringComparison.OrdinalIgnoreCase)||String.Equals(extension,".dmotion",StringComparison.OrdinalIgnoreCase);
  }
  static string MediaKind(string path) {
   switch (Path.GetExtension(path).ToLowerInvariant()) {
    case ".png": case ".jpg": case ".jpeg": case ".webp": case ".bmp": case ".gif": case ".svg": return "image";
    case ".mp4": case ".mov": case ".mkv": case ".webm": case ".avi": return "video";
    case ".wav": case ".mp3": case ".m4a": case ".aac": case ".flac": case ".ogg": case ".opus": return "audio";
    case ".html": case ".dmhtml": case ".htm": return "animation";
    default: return null;
   }
  }

  static string MediaDigest(Stream stream) {
   using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
  }

  static ProjectMedia StageProjectMedia(string path,string folder,List<string> newFiles,string name,DownloadedMediaSource remote,bool motionImage){
   string snapshot=MediaKind(path)=="animation"?SnapshotMotionResources(path):null;
   using(Stream source=snapshot==null?(Stream)new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read):
    new MemoryStream(System.Text.Encoding.UTF8.GetBytes(snapshot))){
    if(motionImage&&(!IsMotionImagePath(path)||source.Length>8*1024*1024))
     throw new ArgumentException("Motion images must be PNG, JPEG, WebP or GIF and at most 8 MB.");
    string hash=MediaDigest(source);
    string leaf=hash+Path.GetExtension(path).ToLowerInvariant(),target=Path.Combine(folder,leaf);
    if(!File.Exists(target)){
     string pending=target+"."+Guid.NewGuid().ToString("N")+".pending";
     try{
      source.Position=0;
      using(var output=new FileStream(pending,FileMode.CreateNew,FileAccess.Write))source.CopyTo(output);
      File.Move(pending,target);newFiles.Add(target);
     }finally{if(File.Exists(pending))File.Delete(pending);}
    }else using(var existing=File.OpenRead(target))
     if(MediaDigest(existing)!=hash)throw new ArgumentException("A project media copy was modified outside DogSC.");
    return new ProjectMedia{Id=leaf,Kind=MediaKind(path),FileName=leaf,
     Name=name??Path.GetFileNameWithoutExtension(path),RemoteSource=remote};
   }
  }

  sealed class MediaRow {
   public DownloadedMediaSource source;
   public string id, name, kind, path, scope;
   public bool missing;
  }

  string MediaFavoriteDirectory(string source){
   using(var key=new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(source).ToUpperInvariant())))
    return Path.Combine(MediaFavoritesFolder,MediaDigest(key));
  }

  Tuple<string,string> RemoveMediaFavorite(string folder){
   string removed=folder+".removed-"+Guid.NewGuid().ToString("N");
   Directory.Move(folder,removed);
   return Tuple.Create(folder,removed);
  }

  void UpdateFavoriteRemovalNotice(){
   if(restoreFavoriteButton!=null)
    restoreFavoriteButton.Visibility=lastFavoriteRemoval==null?Visibility.Collapsed:Visibility.Visible;
  }

  void RemoveSelectedFavorites(string[] ids){
   if(ProjectMediaPlacementBusy)return;
   var removed=new List<Tuple<string,string>>();
   try{
    foreach(string id in ids.Distinct(StringComparer.Ordinal)){
     MediaRow item;
     if(visibleMediaFavorites.TryGetValue(id,out item))removed.Add(RemoveMediaFavorite(Path.GetDirectoryName(item.path)));
    }
   }catch{
    try{foreach(var item in removed.AsEnumerable().Reverse())Directory.Move(item.Item2,item.Item1);}
    finally{
     var recoverable=removed.Where(item=>Directory.Exists(item.Item2)).ToArray();
     if(recoverable.Length!=0)RememberFavoriteRemoval(recoverable);
    }
    throw;
   }
   if(removed.Count==0)return;
   if(ids.Contains(projectMediaPreviewId))CloseProjectMediaPreview();
   projectMediaSelection.ExceptWith(ids);
   RememberFavoriteRemoval(removed.ToArray());
   inspector.Focus();
   BuildInspector();
  }

  void RememberFavoriteRemoval(Tuple<string,string>[] removal){
   lastFavoriteRemoval=removal;
   if(favoriteRemovalTimer==null){
    favoriteRemovalTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(8)};
    favoriteRemovalTimer.Tick+=(s,e)=>{
     favoriteRemovalTimer.Stop();
     lastFavoriteRemoval=null;
     UpdateFavoriteRemovalNotice();
    };
   }
   favoriteRemovalTimer.Stop();favoriteRemovalTimer.Start();
   UpdateFavoriteRemovalNotice();
  }

  void RestoreMediaFavorite(){
   var removal=lastFavoriteRemoval;
   if(removal==null)return;
   try{
    foreach(var item in removal)
     if(!Directory.Exists(item.Item1))Directory.Move(item.Item2,item.Item1);
    favoriteRemovalTimer.Stop();
    lastFavoriteRemoval=null;
    UpdateFavoriteRemovalNotice();
    if(tab==ProjectMediaLibraryTab)BuildInspector();
   }catch(Exception ex){Error(ex);}
  }

  Tuple<string,string> ToggleMediaFavorite(MediaRow item,string folder){
   if(Directory.Exists(folder))return RemoveMediaFavorite(folder);
   Directory.CreateDirectory(MediaFavoritesFolder);
   string pending=folder+".pending-"+Guid.NewGuid().ToString("N");
   Directory.CreateDirectory(pending);
   string leaf="source"+Path.GetExtension(item.path).ToLowerInvariant();
   string copy=Path.Combine(pending,leaf),metadata=Path.Combine(pending,"entry.json");
   try{
    string snapshot=item.kind=="animation"?SnapshotMotionResources(item.path):null;
    if(snapshot==null)File.Copy(item.path,copy);
    else File.WriteAllText(copy,snapshot);
    var entry=new MediaRow{id="library/favorites/"+Path.GetFileName(folder),name=item.name,kind=item.kind,
     path=leaf,scope="library",source=item.source};
    File.WriteAllText(metadata,McpPipe.Json().Serialize(entry));
    Directory.Move(pending,folder);
   }finally{
    if(Directory.Exists(pending)){File.Delete(copy);File.Delete(metadata);Directory.Delete(pending);}
   }
   return null;
  }

  IEnumerable<MediaRow> ReadMediaFavorites(){
   if(!Directory.Exists(MediaFavoritesFolder))yield break;
   foreach(var folder in Directory.EnumerateDirectories(MediaFavoritesFolder)){
    if(Path.GetFileName(folder).Length!=64)continue;
    MediaRow entry;
    try{entry=McpPipe.Json().Deserialize<MediaRow>(File.ReadAllText(Path.Combine(folder,"entry.json")));}
    catch(IOException){continue;}
    catch(ArgumentException){continue;}
    catch(InvalidOperationException){continue;}
    if(entry==null||string.IsNullOrEmpty(entry.path)||entry.path!=Path.GetFileName(entry.path)||
     MediaKind(entry.path)==null||entry.kind!=MediaKind(entry.path)||entry.name==null)continue;
    entry.path=Path.Combine(folder,entry.path);
    if(File.Exists(entry.path))yield return entry;
   }
  }

  internal static string ProjectAssetPath(ProjectMedia media,string folder) {
   if (string.IsNullOrEmpty(media.FileName) || media.FileName != Path.GetFileName(media.FileName) ||
       media.FileName == "." || media.FileName == "..")
    throw new ArgumentException("Invalid media filename in project.");
   return string.IsNullOrEmpty(media.PortablePath)?Path.Combine(folder,media.FileName):media.PortablePath;
  }

  static MediaRow MediaView(ProjectMedia media, string folder, string scope) {
   string path=ProjectAssetPath(media,folder);
   return new MediaRow { id = media.Id, name = media.Name, kind = media.Kind, path = path, scope = scope, missing = !File.Exists(path), source = media.RemoteSource };
  }

  object ListProjectMedia(Dictionary<string, object> args) {
   string scope = StringArg(args, "scope", "project"), kind = StringArg(args, "kind", "");
   if (!new[] { "project", "shared", "library", "all" }.Contains(scope) ||
       !new[] { "", "image", "video", "audio", "animation" }.Contains(kind))
    throw new ArgumentException("Unknown media scope or kind.");
   var rows = new List<MediaRow>();
   if(scope=="library"||scope=="all")rows.AddRange(ReadMediaFavorites());
   if (scope == "project" || scope == "all") {
    string folder = ProjectMediaDirectory(Doc);
    rows.AddRange(Doc.Assets.Where(media=>!media.HiddenFromBin).Select(media=>MediaView(media,folder,"project")));
   }
   foreach (string collection in new[] { "shared", "library" }) {
    if (scope != collection && scope != "all") continue;
    string folder = Path.Combine(MediaHome, collection);
    if (!Directory.Exists(folder)) continue;
    rows.AddRange(Directory.EnumerateFiles(folder).OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
     .Where(path => MediaKind(path) != null).Select(path => new MediaRow {
      id = collection + "/" + Path.GetFileName(path), path = path, name = Path.GetFileNameWithoutExtension(path),
      kind = MediaKind(path), scope = collection
     }));
   }
   if ((scope == "library" || scope == "all") && (kind.Length == 0 || kind == "video")) {
    string folder=RecordingFavoritesFolder;
    rows.AddRange(ReadRecordingFavorites(folder).Select(favorite=>{
     string path=RecordingFavoritePath(folder,favorite);
     return new MediaRow{id="library/recording/"+RecordingFavoriteKey(favorite.Identity),name=favorite.Name,
      path=path,kind="video",scope="library",missing=!File.Exists(path)};
    }));
   }
   return new { scope, revision = ParityRevision, media = rows.Where(row => kind.Length == 0 || row.kind == kind).ToArray() };
  }

  async Task<string> ImportProjectMedia(Dictionary<string, object> args,string displayName=null,DownloadedMediaSource remote=null,bool manual=false,
   Action<ProjectMedia> commitMotionImage=null) {
   if(Doc==null||importingProjectMedia||loadingProjects!=0||closing||recordingWorkSuspended||mcpExporting||(!manual&&mcpPipe==null))
    throw new InvalidOperationException("The editor is busy or no project is open.");
   var pipe=mcpPipe;
   var paths = Items(args,"paths").Cast<object>().Select(item => {
    string path = item as string;
    if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || path.StartsWith(@"\\") ||
        MediaKind(path) == null || !File.Exists(path))
     throw new ArgumentException("Use existing absolute local paths to supported media.");
    return Path.GetFullPath(path);
   }).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
   if (paths.Length == 0 || paths.Length > 200) throw new ArgumentException("Import between 1 and 200 local assets at once.");

   string expected = ParityRevision, folder = ProjectMediaDirectory(Doc);
   object revision;
   if (args.TryGetValue("revision", out revision) && !Equals(revision, expected))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   var newFiles = new List<string>();
   bool committed = false;
   importingProjectMedia=true;
   try {
    if(tab==ProjectMediaLibraryTab)BuildInspector();
    var assets = await Task.Run(() => {
     Directory.CreateDirectory(folder);
     return paths.Select(path=>StageProjectMedia(path,folder,newFiles,displayName,remote,commitMotionImage!=null))
      .GroupBy(asset=>asset.Id).Select(group=>group.First()).ToArray();
    });
    if ((!manual&&!ReferenceEquals(mcpPipe,pipe)) || expected != ParityRevision ||
      closing || loadingProjects!=0 || recordingWorkSuspended || mcpExporting)
     throw new ArgumentException("The project changed during media import. Try again from the current project.");
    if(commitMotionImage!=null){
     commitMotionImage(assets.Single());
     committed=true;
     return null;
    }
    var newAssets = assets.Where(asset => Doc.Assets.All(old => old.Id != asset.Id)).ToArray();
    var uncredited = remote == null ? new ProjectMedia[0] : Doc.Assets
     .Where(old => old.RemoteSource == null && assets.Any(asset => asset.Id == old.Id)).ToArray();
    var restored=Doc.Assets.Where(old=>old.HiddenFromBin&&assets.Any(asset=>asset.Id==old.Id)).Select(old=>old.Id).ToArray();
    if (newAssets.Length != 0 || uncredited.Length != 0 || restored.Length !=0) CommitParity(args, draft => {
     draft.Assets.AddRange(newAssets);
     foreach(var id in restored)draft.Assets.First(asset=>asset.Id==id).HiddenFromBin=false;
     foreach (var old in uncredited) draft.Assets.First(asset => asset.Id == old.Id).RemoteSource = remote;
    });
    committed = true;
    var imported = assets.Select(asset => Doc.Assets.First(old => old.Id == asset.Id)).Select(asset => MediaView(asset, folder, "project"));
    return McpPipe.Json().Serialize(new { revision = ParityRevision, media = imported });
   } finally {
    importingProjectMedia=false;
    if (!committed) foreach (string path in newFiles) File.Delete(path);
    if(!closing&&tab==ProjectMediaLibraryTab)BuildInspector();
   }
  }
 }
}
