using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using D=System.Drawing;

namespace DogSC.Replica {
 public partial class Studio {
  int selectedScreen=-1;string motionTab="缩放";
  bool ShowScreenTrack {get{return timelineScreenTrackVisible;}}
  static void ResetScreenTiming(ScreenMotionClip c){c.AnimationStart=c.AnimationEnd=null;}
  void TrimMacScreenAtPlayhead(ScreenMotionClip clip,double time,bool leading){
   if(!CanTrimMacMotion(clip.Start,clip.End,time,leading))return;
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
    var target=draft.ScreenMotions.Single(item=>item.Id==clip.Id);
    TrimMacMotionTiming(time,leading,draft.Style.ZoomTransition,ref target.Start,ref target.End,
     ref target.Transition,ref target.Return,ref target.LeadOffset,ref target.ReturnOffset,
     ref target.PreferredLeadInDuration,ref target.PreferredReturnDuration);
    ResetScreenTiming(target);
    NormalizeEditedMotionReturns(draft.ScreenMotions,m=>m.Id,m=>m.GroupId,m=>m.Start,m=>m.End,clip.Id,null,(item,gap)=>{
     if(item.PostRoll)RestoreMotionReturn(gap,item.Transition,ref item.PreferredLeadInDuration,
      ref item.PreferredReturnDuration,ref item.Return,ref item.ReturnOffset,draft.Style.ZoomTransition);
    });
   });
   Seek(time);
   SelectScreenMotion(Doc.ScreenMotions.FindIndex(item=>item.Id==clip.Id),seek:false);
  }

  void SplitScreenMotionAt(string id,double time){
   var clip=Doc.ScreenMotions.SingleOrDefault(m=>m.Id==id);
   if(clip==null||!clip.PostRoll||!CanSplitMotion(clip.Start,clip.End,time))return;
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
    int index=draft.ScreenMotions.FindIndex(m=>m.Id==id);
    var left=draft.ScreenMotions[index];
    var right=left.Copy();
    left.Target=ScreenMotionModels.At(draft,time);
    left.Id=Guid.NewGuid().ToString("N");right.Id=Guid.NewGuid().ToString("N");
    left.PreferredLeadInDuration=right.PreferredLeadInDuration=clip.PreferredLeadInDuration??clip.Transition;
    left.PreferredReturnDuration=right.PreferredReturnDuration=RequestedMotionReturn(clip.PreferredReturnDuration,clip.Return,Doc.Style.ZoomTransition);
    ResetScreenTiming(left);ResetScreenTiming(right);
    left.End=time;left.Transition=Math.Min(clip.Transition,time-clip.Start);left.Return=0;left.ReturnOffset=0;
    right.Start=time;right.Transition=SplitRightLead(clip.Start,clip.End,clip.Transition,time,draft.Style.ZoomTransition);
    right.LeadOffset=0;
    draft.ScreenMotions.Insert(index+1,right);
   });
   SelectScreenMotion(Doc.ScreenMotions.FindIndex(m=>m.Start==time),seek:false);
  }

  void SplitScreenMotion(){if(selectedScreen<0||selectedScreen>=Doc.ScreenMotions.Count)return;var c=Doc.ScreenMotions[selectedScreen];double at=MotionPlayheadCutTime();if(at-c.Start<.05||c.End-at<.05){Status("请将播放头放在屏幕 3D 片段中间再分割。");return;}Checkpoint();double originalStart=c.AnimationStart??c.Start,originalEnd=c.AnimationEnd??c.End;var next=new ScreenMotionClip {Start=at,End=c.End,Target=c.Target.Copy(),Transition=c.Transition,Return=c.Return,Easing=c.Easing,PostRoll=c.PostRoll,LeadOffset=c.LeadOffset,ReturnOffset=c.ReturnOffset,Curve=c.Curve,AnimationStart=originalStart,AnimationEnd=originalEnd};c.End=at;c.AnimationStart=originalStart;c.AnimationEnd=originalEnd;Doc.ScreenMotions.Insert(selectedScreen+1,next);selectedScreen++;Changed();BuildInspector();}
  static ScreenMotionState DefaultScreenBase(EditDocument doc){
   bool mac=doc.ScreenMotions.Any(m=>m.PostRoll);
   return new ScreenMotionState{X=doc.Style.X,Y=doc.Style.Y,Scale=mac?doc.Style.Scale:1};
  }
  void ChangeCanvasContentScale(double scale){
   Doc.Style.Scale=scale;
   if(Doc.ScreenBase!=null&&Doc.ScreenMotions.Any(m=>m.PostRoll))Doc.ScreenBase.Scale=scale;
  }
  void BuildScreenMotionInspector(){
   bool clip=selectedScreen>=0&&selectedScreen<Doc.ScreenMotions.Count;
   var c=clip?Doc.ScreenMotions[selectedScreen]:null;
   var target=clip?c.Target:(Doc.ScreenBase??DefaultScreenBase(Doc));
   Action persist=()=>{if(!clip&&Doc.ScreenBase==null)Doc.ScreenBase=target;};
   if(clip){var heading=new DockPanel {Margin=new Thickness(0,5,0,8)};var back=InspectorAction("previous","初始状态",()=>{selectedScreen=-1;DrawTimeline();BuildInspector();},true);back.MinHeight=24;back.FontSize=10;back.Margin=new Thickness(0);back.Padding=new Thickness(3);DockPanel.SetDock(back,Dock.Right);heading.Children.Add(back);var label=UI.Text(EditorLanguage.T("屏幕 3D 片段"),12);label.FontWeight=FontWeights.SemiBold;label.VerticalAlignment=VerticalAlignment.Center;heading.Children.Add(label);inspector.Children.Add(heading);}
   else {Note("设置整段视频的初始姿态，或添加片段制作 3D 运镜。");inspector.Children.Add(InspectorAction("plus","添加屏幕 3D 片段",AddScreenMotion));}
   Section(EditorLanguage.T("构图"));PositionPad(target.X,target.Y,(x,y)=>{persist();target.X=x;target.Y=y;});Slider("目标大小",.25,4,target.Scale,"×",v=>{persist();target.Scale=v;});
   Section(EditorLanguage.T("空间姿态"));TiltPad(target,persist);InspectorDisclosure("平面旋转与透视",()=>"Z "+target.RotationZ.ToString("0.0",CultureInfo.InvariantCulture)+"° · 透视 "+target.Perspective.ToString("0.00",CultureInfo.InvariantCulture),()=>{Slider("平面旋转",-30,30,target.RotationZ,"°",v=>{persist();target.RotationZ=v;});Slider("透视强度",0,2,target.Perspective,"",v=>{persist();target.Perspective=v;});});
   if(clip){Section(EditorLanguage.T("动画时间"));
    if(c.PostRoll){
     AddMotionDurationInput(c.Start,c.End,Doc.ScreenMotions.Where(m=>m!=c).Select(m=>m.Start),(draft,duration)=>{
      var item=draft.ScreenMotions.Single(m=>m.Id==c.Id);
      item.End=item.Start+duration;ResetScreenTiming(item);
     },()=>SelectScreenMotion(Doc.ScreenMotions.FindIndex(m=>m.Id==c.Id),seek:false));
    }else{
     Number("开始 / 秒",c.Start,v=>ResizeScreenMotion(c,true,v));
     Number("结束 / 秒",c.End,v=>ResizeScreenMotion(c,false,v));
    }
    if(c.PostRoll){
     AddMotionTimingSlider("进入过渡","进入过渡",0,c.End-c.Start,c.Transition,(draft,value)=>{
      var item=draft.ScreenMotions.Single(m=>m.Id==c.Id);
      item.Transition=value;item.PreferredLeadInDuration=value;item.LeadOffset=0;
      ResetScreenTiming(item);
     },()=>SelectScreenMotion(Doc.ScreenMotions.FindIndex(m=>m.Id==c.Id),seek:false));
    }else{
     double limit=Math.Min(5,(c.End-c.Start)/2);
     Slider("进入过渡",0,limit,Math.Min(c.Transition,limit)," 秒",v=>{c.Transition=v;ResetScreenTiming(c);});
     Slider("返回过渡",0,limit,Math.Min(c.Return,limit)," 秒",v=>{c.Return=v;ResetScreenTiming(c);});
    }
    Buttons(new[]{"弹性","平滑","线性"},c.Easing=="spring"?"弹性":c.Easing=="smooth"?"平滑":"线性",v=>{Checkpoint();c.Easing=v=="弹性"?"spring":v=="平滑"?"smooth":"linear";Changed();BuildInspector();});
    BuildImportedFocusControls(c.FocusEffect,true,value=>c.FocusEffect=value);
    inspector.Children.Add(UI.Button(EditorLanguage.T("返回屏幕初始状态"),()=>{selectedScreen=-1;DrawTimeline();BuildInspector();}));inspector.Children.Add(InspectorAction("trash","删除屏幕 3D",Delete,true));
   }else{inspector.Children.Add(UI.Button("恢复屏幕初始状态",()=>{Checkpoint();Doc.ScreenBase=DefaultScreenBase(Doc);Changed();BuildInspector();}));if(Doc.ScreenMotions.Count>0){Section("已有片段");foreach(var item in Doc.ScreenMotions.OrderBy(m=>m.Start)){int index=Doc.ScreenMotions.IndexOf(item);inspector.Children.Add(UI.Button(UI.Time(item.Start)+" — "+UI.Time(item.End),()=>SelectScreenMotion(index)));}}}
  }
  void BuildImportedFocusControls(ImportedFocusEffect effect,bool screen,Action<ImportedFocusEffect> assign){
   Section("焦点效果");
   if(effect==null){
    inspector.Children.Add(UI.Button("启用焦点模糊",()=>{
     Checkpoint();
     assign(screen?new ImportedFocusEffect{Shape="linear",Target="fixed",Size=.32,Dimming=0}:new ImportedFocusEffect());
     Changed();BuildInspector();
    }));
    return;
   }
   Choices("焦点形状",effect.Shape,new[]{new[]{"径向","radial"},new[]{"线性","linear"}},value=>effect.Shape=value);
   Choices("焦点位置",effect.Target,new[]{new[]{"跟随运镜","animation"},new[]{"跟随指针","pointer"},
    new[]{"固定位置","fixed"}},value=>effect.Target=value);
   if(effect.Target=="fixed")PositionPad(effect.X,effect.Y,(x,y)=>{effect.X=x;effect.Y=y;});
   if(effect.Shape=="linear")Slider("角度",0,360,effect.Angle,"",v=>effect.Angle=v);
   Slider("清晰区大小",.1,1,effect.Size,"",v=>effect.Size=v);
   Slider("模糊",0,1,effect.Blur,"",v=>effect.Blur=v);
   Slider("羽化",0,1,effect.Softness,"",v=>effect.Softness=v);
   Slider("压暗",0,1,effect.Dimming,"",v=>effect.Dimming=v);
   inspector.Children.Add(UI.Button("关闭焦点效果",()=>{
    Checkpoint();assign(null);Changed();BuildInspector();
   }));
  }
  void ResizeScreenMotion(ScreenMotionClip c,bool start,double time){
   ResizeScreenMotion(Doc,c,start,time);
  }
  static void ResizeScreenMotion(EditDocument doc,ScreenMotionClip c,bool start,double time){
   double oldStart=c.Start,oldEnd=c.End;
   if(start)c.Start=EditDocument.Clamp(time,ScreenPreviousEnd(doc,c),c.End-.05);
   else c.End=EditDocument.Clamp(time,c.Start+.05,ScreenNextStart(doc,c));
   if(Math.Abs(c.Start-oldStart)+Math.Abs(c.End-oldEnd)<1e-8)return;
   ResetScreenTiming(c);
   SyncMotionGroup(doc,c.GroupId,c.Id,c.Start-oldStart,c.End-oldEnd);
  }
  static double ScreenPreviousEnd(EditDocument doc,ScreenMotionClip c){return doc.ScreenMotions.Where(m=>m!=c&&m.End<=c.Start+.0001).Select(m=>m.End).DefaultIfEmpty(0).Max();}
  static double ScreenNextStart(EditDocument doc,ScreenMotionClip c){return doc.ScreenMotions.Where(m=>m!=c&&m.Start>=c.End-.0001).Select(m=>m.Start).DefaultIfEmpty(doc.Length).Min();}
  void AddScreenMotion(){if(Doc==null)return;double start=Math.Min(position,Math.Max(0,Doc.Length-.1));if(Doc.ScreenMotions.Any(m=>start>=m.Start&&start<m.End)){Status("播放头位于已有屏幕 3D 片段内，请移动到空白处。");return;}double end=Doc.ScreenMotions.Where(m=>m.Start>start).Select(m=>m.Start).DefaultIfEmpty(Doc.Length).Min();end=Math.Min(end,start+3);if(end-start<.05){Status("这里没有足够空间添加屏幕 3D。");return;}
   AddScreenMotion(new ScreenMotionClip{Start=start,End=end,Transition=Math.Min(.7,(end-start)/3),
    Return=Math.Min(.7,(end-start)/3),Target=new ScreenMotionState{X=Doc.Style.X,Y=Doc.Style.Y,Scale=.85,RotationX=12,RotationY=-18}});
  }
  void AddScreenMotion(ScreenMotionClip clip){
   SetTimelineTrackVisibility(TimelineOptionalTrack.ScreenMotion,true);
   Checkpoint();Doc.ScreenMotions.Add(clip);SelectScreenMotion(Doc.ScreenMotions.Count-1);Changed();BuildInspector();
  }
  static ScreenMotionClip FitDraggedScreenMotion(EditDocument doc,double start,double end){
   const double minimum=.16;
   double from=EditDocument.Clamp(Math.Min(start,end),0,doc.Length);
   double transition=doc.Style.ZoomTransition;
   var previous=doc.ScreenMotions.Where(m=>m.Start<=from).OrderBy(m=>m.Start).LastOrDefault();
   double lower=previous==null?0:previous.End;
   double upper=doc.ScreenMotions.Where(m=>m.Start>from).Select(m=>m.Start).DefaultIfEmpty(doc.Length).Min();
   if(upper-lower<minimum-1e-4)return null;
   if(previous!=null&&from<lower+(previous.Return>.0001?previous.Return:transition))from=lower;
   double length=Math.Abs(end-start);
   double requested=length<.08?Math.Min(1.2,Math.Max(doc.Length*.15,.5)):Math.Max(minimum,length);
   from=Math.Max(lower,Math.Min(from,upper-requested));
   double to=Math.Min(upper,from+requested);
   return new ScreenMotionClip{Start=from,End=to,PostRoll=true,Easing=doc.Style.ZoomEasing,
    Transition=Math.Min(transition,to-from),Return=Math.Min(transition,upper-to),Target=new ScreenMotionState{Scale=1.2}};
  }
  void SelectScreenMotion(int index,bool redraw=true,bool seek=true){selectedScreen=index;selectedCut=selectedZoom=selectedOverlay=-1;tab="运镜";motionTab="屏幕 3D";var c=Doc.ScreenMotions[index];if(seek)Seek(c.Start+(c.End-c.Start)/2);BuildRail();BuildInspector();if(redraw)DrawTimeline();}
  void TiltPad(ScreenMotionState target,Action persist){
   var heading=new DockPanel {Margin=new Thickness(0,0,0,9)};var reset=UI.Button("",()=>{Checkpoint();persist();target.RotationX=target.RotationY=0;Changed();BuildInspector();});reset.Content=UI.IconLabel("target","归零",10);reset.Style=(Style)Window.FindResource("PlainButton");reset.MinHeight=22;reset.Padding=new Thickness(3);reset.Margin=new Thickness(0);reset.IsEnabled=Math.Abs(target.RotationX)+Math.Abs(target.RotationY)>.0001;DockPanel.SetDock(reset,Dock.Right);heading.Children.Add(reset);var caption=new StackPanel();var title=UI.Text(EditorLanguage.T("3D 倾斜"),11);title.FontWeight=FontWeights.SemiBold;caption.Children.Add(title);var hint=UI.Text(EditorLanguage.T("上下控制 X · 左右控制 Y"),10,"#8A9296");hint.Margin=new Thickness(0,3,0,0);caption.Children.Add(hint);heading.Children.Add(caption);inspector.Children.Add(heading);
   const double w=184,h=126,inset=12;
   var pad=new Canvas {Name="ScreenTiltPad",Width=w,Height=h,Cursor=Cursors.Cross,Clip=new RectangleGeometry(new Rect(0,0,w,h),12,12)};
   pad.Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(dark?"#101112":"#A5A7A8"),(Color)ColorConverter.ConvertFromString(dark?"#282A2D":"#D5D6D6"),90);
   var surface=new Border {Child=pad,CornerRadius=new CornerRadius(12),BorderThickness=new Thickness(.7),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,9)};UI.Role(surface,Border.BorderBrushProperty,"Line");inspector.Children.Add(surface);
   var card=new System.Windows.Shapes.Path {Fill=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(dark?"#393D40":"#C0C3C2"),(Color)ColorConverter.ConvertFromString(dark?"#242729":"#D1D2D1"),45),Stroke=UI.Brush(dark?"#707476":"#8F9291"),StrokeThickness=.8,IsHitTestVisible=false};pad.Children.Add(card);
   foreach(var axis in new[]{new Line {X1=w/2,X2=w/2,Y1=inset,Y2=h-inset},new Line {X1=inset,X2=w-inset,Y1=h/2,Y2=h/2}}){axis.Stroke=UI.Brush(dark?"#35FFFFFF":"#22000000");axis.StrokeThickness=.75;axis.StrokeDashArray=new DoubleCollection {3,4};axis.IsHitTestVisible=false;pad.Children.Add(axis);}
   var guideX=new Line {Y1=inset,Y2=h-inset};var guideY=new Line {X1=inset,X2=w-inset};foreach(var guide in new[]{guideX,guideY}){guide.Stroke=UI.Brush(dark?"#66FFFFFF":"#45000000");guide.StrokeThickness=.75;guide.StrokeDashArray=new DoubleCollection {2.5,3.5};guide.Visibility=Visibility.Hidden;guide.IsHitTestVisible=false;pad.Children.Add(guide);}
   var halo=new Ellipse {Width=24,Height=24,Fill=UI.Brush(dark?"#25FFFFFF":"#16000000"),IsHitTestVisible=false};var dot=new Ellipse {Width=14,Height=14,Fill=UI.Brush(dark?"#EBECEA":"#343638"),Stroke=UI.Brush(dark?"#A7AAAB":"#E0E2E1"),StrokeThickness=.75,Effect=new DropShadowEffect {BlurRadius=6,ShadowDepth=1.5,Opacity=.35},IsHitTestVisible=false};pad.Children.Add(halo);pad.Children.Add(dot);
   var xBox=UI.Pill(Window,"",60);xBox.Name="ScreenTiltX";xBox.ToolTip="X 倾斜角度（−60° 至 60°）";var yBox=UI.Pill(Window,"",60);yBox.Name="ScreenTiltY";yBox.ToolTip="Y 倾斜角度（−60° 至 60°）";inspector.Children.Add(PairedReadouts("X",xBox,"Y",yBox));
   Action draw=()=>{var r=new D.RectangleF(24,18,136,90);var projection=new ScreenProjection(r,new ScreenMotionState {RotationX=target.RotationX*.55,RotationY=target.RotationY*.55,Perspective=.72},(int)w,(int)h);var geometry=new StreamGeometry();using(var context=geometry.Open()){bool first=true;for(int corner=0;corner<4;corner++)for(int step=0;step<=8;step++){double angle=(-90+corner*90+step*90.0/8)*Math.PI/180;double cx=corner<2?r.Right-9:r.Left+9,cy=corner==0||corner==3?r.Top+9:r.Bottom-9;var p=projection.Project(cx+9*Math.Cos(angle),cy+9*Math.Sin(angle));var point=new Point(p.X,p.Y);if(first){context.BeginFigure(point,true,true);first=false;}else context.LineTo(point,true,false);}}geometry.Freeze();card.Data=geometry;double x=inset+(target.RotationY/120+.5)*(w-inset*2),y=inset+(.5-target.RotationX/120)*(h-inset*2);Canvas.SetLeft(halo,x-12);Canvas.SetTop(halo,y-12);Canvas.SetLeft(dot,x-7);Canvas.SetTop(dot,y-7);guideX.X1=guideX.X2=x;guideY.Y1=guideY.Y2=y;xBox.Text=target.RotationX.ToString("0.0",CultureInfo.InvariantCulture)+"°";yBox.Text=target.RotationY.ToString("0.0",CultureInfo.InvariantCulture)+"°";reset.IsEnabled=Math.Abs(target.RotationX)+Math.Abs(target.RotationY)>.0001;};
   Action<TextBox,bool> edit=(box,isX)=>{double v;if(double.TryParse(box.Text.Trim().TrimEnd('°'),NumberStyles.Float,CultureInfo.InvariantCulture,out v)&&EditDocument.Finite(v)){v=EditDocument.Clamp(v,-60,60);if(Math.Abs(v-(isX?target.RotationX:target.RotationY))>.0001){Checkpoint();persist();if(isX)target.RotationX=v;else target.RotationY=v;Changed();}}draw();};xBox.LostKeyboardFocus+=(s,e)=>edit(xBox,true);yBox.LostKeyboardFocus+=(s,e)=>edit(yBox,false);
   bool moving=false;Action<Point> move=p=>{persist();target.RotationY=EditDocument.Clamp((p.X-inset)/(w-inset*2)*120-60,-60,60);target.RotationX=EditDocument.Clamp(60-(p.Y-inset)/(h-inset*2)*120,-60,60);draw();if(motion!=null)motion.Dispose();motion=new MotionEvaluator(Doc);RefreshPreview();};draw();pad.MouseLeftButtonDown+=(s,e)=>{Checkpoint();moving=true;guideX.Visibility=guideY.Visibility=Visibility.Visible;pad.CaptureMouse();move(e.GetPosition(pad));e.Handled=true;};pad.MouseMove+=(s,e)=>{if(moving)move(e.GetPosition(pad));};pad.MouseLeftButtonUp+=(s,e)=>{if(!moving)return;moving=false;guideX.Visibility=guideY.Visibility=Visibility.Hidden;pad.ReleaseMouseCapture();Changed();e.Handled=true;};pad.LostMouseCapture+=(s,e)=>{if(moving){moving=false;guideX.Visibility=guideY.Visibility=Visibility.Hidden;Changed();}};
  }
  void AddScreenMotionTrack(double px){if(!ShowScreenTrack)return;
   double row=OptionalTimelineTrackTop;
   DrawMotionCreationLane<ScreenMotionClip>(px,row-2,FitDraggedScreenMotion,m=>new CutRange(m.Start,m.End),AddScreenMotion,motionLane:true);
   for(int i=0;i<Doc.ScreenMotions.Count;i++){int index=i;var c=Doc.ScreenMotions[i];var b=new Border {Width=Math.Max(5,(c.End-c.Start)*px-3),Height=30,CornerRadius=new CornerRadius(7),Background=UI.Brush(dark?(selectedScreen==i?"#8E693C":"#514633"):(selectedScreen==i?"#E1B675":"#E8D8BD")),BorderBrush=UI.Brush(selectedScreen==i?"#9A713F":dark?"#776244":"#D5C3A5"),BorderThickness=new Thickness(selectedScreen==i?2:1),ToolTip="屏幕 3D · "+UI.Time(c.Start)+" — "+UI.Time(c.End),Child=new TextBlock {Text="过渡 "+(i+1)+" · "+UI.Time(c.End-c.Start),TextWrapping=TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,FontSize=10,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=UI.Brush(dark?"#F1E4CD":"#695537")}};Canvas.SetLeft(b,c.Start*px);Canvas.SetTop(b,row);timeline.Children.Add(b);b.Tag=c.Id;BindPrimaryClipboardExtra(b,c.Id);
    double start=c.Start,length=c.End-start,lo=ScreenPreviousEnd(Doc,c),hi=ScreenNextStart(Doc,c);
    BindMotionMove(b,px,start,(draft,delta)=>{
     var clip=draft.ScreenMotions.Single(m=>m.Id==c.Id);
     clip.Start=EditDocument.Clamp(start+delta,lo,Math.Max(lo,hi-length));
     clip.End=clip.Start+length;
     double applied=clip.Start-start;
     if(Math.Abs(applied)>1e-8)ResetScreenTiming(clip);
     SyncMotionGroup(draft,clip.GroupId,clip.Id,applied,applied);
     return clip.Start;
    },click=>SelectScreenMotion(index,seek:click),split:time=>SplitScreenMotionAt(c.Id,time));
    if(selectedScreen==i){
     foreach(bool leading in new[]{true,false}){
      double edge=leading?c.Start:c.End;
      AddMotionTrimHandle(edge,row,30,px,leading?0:5,(draft,delta)=>{
       var clip=draft.ScreenMotions.Single(m=>m.Id==c.Id);
       ResizeScreenMotion(draft,clip,leading,edge+delta);
       return leading?clip.Start:clip.End;
      },()=>SelectScreenMotion(index,seek:false),split:time=>SplitScreenMotionAt(c.Id,time));
     }
    }
   }}
  void SetStylePosition(double x,double y){Doc.Style.X=x;Doc.Style.Y=y;if(Doc.ScreenBase!=null){Doc.ScreenBase.X=x;Doc.ScreenBase.Y=y;}}
  void DrawProjectedEffectGuide(OverlayClip o,SceneLayout layout,Pose pose,ScreenProjection projection,double left,double top){var polygon=new Polygon {Fill=Brushes.Transparent,Stroke=UI.Brush("#42987B"),StrokeThickness=1.5,Cursor=Cursors.SizeAll};var label=UI.Text(o.Name,10,"#2B5E4D");label.Background=UI.Brush("#E0F6ED");label.Padding=new Thickness(4,1,4,1);label.IsHitTestVisible=false;var grip=new Thumb {Width=12,Height=12,Background=UI.Brush("#42987B"),Cursor=Cursors.SizeNWSE};overlayGuides.Children.Add(polygon);overlayGuides.Children.Add(label);overlayGuides.Children.Add(grip);
   Action draw=()=>{var r=EffectRenderer.SourceRect(o,layout);var corners=new[]{projection.Project(r.X,r.Y),projection.Project(r.Right,r.Y),projection.Project(r.Right,r.Bottom),projection.Project(r.X,r.Bottom)};polygon.Points=new PointCollection(corners.Select(p=>new Point(left+p.X,top+p.Y)));Canvas.SetLeft(label,left+corners[0].X);Canvas.SetTop(label,top+corners[0].Y);Canvas.SetLeft(grip,left+corners[2].X-6);Canvas.SetTop(grip,top+corners[2].Y-6);};draw();bool moving=false;D.PointF previous=new D.PointF();
   Func<MouseEventArgs,D.PointF> source=e=>{var p=e.GetPosition(overlayGuides);return projection.Unproject(p.X-left,p.Y-top);};polygon.MouseLeftButtonDown+=(s,e)=>{Checkpoint();moving=true;previous=source(e);polygon.CaptureMouse();e.Handled=true;};polygon.MouseMove+=(s,e)=>{if(!moving)return;var p=source(e);o.X=EditDocument.Clamp(o.X+(p.X-previous.X)/layout.SourceScaleX,0,1-o.Width);o.Y=EditDocument.Clamp(o.Y+(p.Y-previous.Y)/layout.SourceScaleY,0,1-o.Height);previous=p;draw();RefreshPreview();};polygon.MouseLeftButtonUp+=(s,e)=>{moving=false;polygon.ReleaseMouseCapture();Changed();BuildInspector();e.Handled=true;};
   grip.DragStarted+=(s,e)=>Checkpoint();grip.DragDelta+=(s,e)=>{var r=EffectRenderer.SourceRect(o,layout);var corner=projection.Project(r.Right,r.Bottom);var p=projection.Unproject(corner.X+e.HorizontalChange,corner.Y+e.VerticalChange);o.Width=EditDocument.Clamp(o.Width+(p.X-r.Right)/layout.SourceScaleX,.01,1-o.X);o.Height=EditDocument.Clamp(o.Height+(p.Y-r.Bottom)/layout.SourceScaleY,.01,1-o.Y);draw();RefreshPreview();};grip.DragCompleted+=(s,e)=>{Changed();BuildInspector();};
  }
 }
}
