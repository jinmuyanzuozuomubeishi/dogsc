using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using D=System.Drawing;
using Path=System.IO.Path;

namespace DogSC.Replica {
 public partial class Studio {
  int selectedOverlay=-1;Canvas overlayGuides;
  void InitializeEffects(){overlayGuides=new Canvas {Background=null,ClipToBounds=true};Find<Grid>("Stage").Children.Add(overlayGuides);}
  void Choices(string label,string value,string[][] choices,Action<string> change){if(label!=""){var title=UI.Text(EditorLanguage.T(label),13,"#63696D");title.Margin=new Thickness(0,9,0,3);inspector.Children.Add(title);}var combo=new ComboBox {Margin=new Thickness(0,4,0,9),FontSize=13,ItemsSource=choices.Select(c=>EditorLanguage.T(c[0])).ToArray(),SelectedIndex=Array.FindIndex(choices,c=>c[1]==value)};combo.SelectionChanged+=(s,e)=>{if(combo.SelectedIndex<0)return;Checkpoint();change(choices[combo.SelectedIndex][1]);Changed();BuildInspector();};inspector.Children.Add(combo);}
  void Percent(string label,double min,double max,double value,Action<double> set){Slider(label,min*100,max*100,value*100,"%",v=>set(v/100));}
  void ColorButton(string label,string value,Action<string> change){InspectorColor(label,value,change);}
  void BuildSubtitleInspector(){
   var style=Doc.CaptionStyle;
   Section(EditorLanguage.T("字幕样式"));
   Choices("字体",style.Font,new[]{new[]{"系统","system"},new[]{"圆体","rounded"},new[]{"衬线","serif"},new[]{"等宽","mono"}},
    value=>{style.Font=value;style.FontFamily=null;style.UseMacLayout=true;});
   FrameTextControl("指定已安装字体",style.FontFamily??"",180,value=>{style.FontFamily=value;style.UseMacLayout=true;});
   Toggle("加粗",style.Bold,v=>{style.Bold=v;style.UseMacLayout=true;});
   ColorButton("字幕颜色",style.TextColor,v=>{style.TextColor=SubtitleTrack.CanonicalColor(v);style.UseMacLayout=true;});
   Slider("字幕大小",1,15,style.FontScale*100,"%",v=>style.FontScale=v/100);
   Slider("底边距",0,50,style.BottomMargin*100,"%",v=>style.BottomMargin=v/100);
   Percent("底色不透明度",0,1,style.BackgroundOpacity,v=>style.BackgroundOpacity=v);
   Toggle("显示第二语言",style.ShowsSecondary,v=>style.ShowsSecondary=v);
   Choices("出场动画",style.Entrance,new[]{new[]{"无","none"},new[]{"淡入淡出","fade"},new[]{"上升","rise"},new[]{"弹出","pop"},new[]{"打字机","typewriter"}},
    value=>{style.Entrance=value;style.UseMacLayout=true;});
   Note(Doc.Subtitles.Count.ToString()+" 条字幕");
   AddLocalCaptionControls();
   BuildSubtitleCueEditor();
   inspector.Children.Add(UI.Button(EditorLanguage.T("导入 SRT"),()=>{
    var dialog=new Microsoft.Win32.OpenFileDialog{Filter="SubRip (*.srt)|*.srt"};
    if(dialog.ShowDialog(Window)==true)try{CommitParity(new System.Collections.Generic.Dictionary<string,object>(),d=>ImportSrt(d,dialog.FileName));}
     catch(Exception ex){Error(ex);}
   }));
   inspector.Children.Add(UI.Button(EditorLanguage.T("导出原文 / 译文 SRT"),()=>{
    var dialog=new Microsoft.Win32.SaveFileDialog{Filter="SubRip (*.srt)|*.srt",DefaultExt=".srt",AddExtension=true};
    if(dialog.ShowDialog(Window)==true)try{WriteSubtitleLanguageFiles(Doc,dialog.FileName);}catch(Exception ex){Error(ex);}
   }));
  }
  void BuildCursorInspector(){var c=Doc.Cursor;Section("独立光标");if(!Doc.HasEditableCursor){Note("这段素材的光标已录入画面，无法无损替换或隐藏。请使用此版本重新录制，光标与画面会分开保存。");return;}if(!Doc.HasPointerEvents){Note("当前项目没有鼠标轨迹。");return;}
   CursorStylePreview();Buttons(new[]{"系统","触控圆点","隐藏"},c.Asset=="automatic"?"系统":c.Asset=="dot"?"触控圆点":c.Asset=="hidden"?"隐藏":"",v=>{Checkpoint();c.Asset=v=="系统"?"automatic":v=="隐藏"?"hidden":"dot";Changed();BuildInspector();});
   Choices("样式",c.Asset,new[]{new[]{"自动（跟随系统形态）","automatic"},new[]{"箭头","arrow"},new[]{"指示手","hand"},new[]{"十字","crosshair"},new[]{"文本","ibeam"},new[]{"张开手","openHand"},new[]{"握手","closedHand"},new[]{"禁止","notAllowed"},new[]{"触控圆点","dot"},new[]{"始终隐藏","hidden"}},v=>c.Asset=v);if(c.Asset=="hidden"){Note("预览和导出均隐藏光标及点击反馈。选择系统或触控圆点可恢复。");return;}
   Slider("大小",.25,6,c.Size,"×",v=>c.Size=v);Toggle("静止后隐藏",c.HideWhenIdle,v=>{c.HideWhenIdle=v;BuildInspector();});if(c.HideWhenIdle)Slider("静止等待",.2,8,c.IdleDelay," 秒",v=>c.IdleDelay=v);
   Section("移动与校准");if(Doc.MacDefaultCursorMotion==null)Percent("移动平滑",0,1,c.Smoothing,v=>c.Smoothing=v);
   Choices("光标运动",Doc.MacDefaultCursorMotion==null?"windows":Doc.MacDefaultCursorMotion.Mode,
    new[]{new[]{"Windows 平滑","windows"},new[]{"平滑","smooth"},new[]{"适中","medium"},
     new[]{"快速","rapid"},new[]{"无","none"}},v=>{
      if(v=="windows")Doc.MacDefaultCursorMotion=null;
      else{if(Doc.MacDefaultCursorMotion==null)Doc.MacDefaultCursorMotion=new ImportedCursorMotion();Doc.MacDefaultCursorMotion.Mode=v;}
     });
   var cursorMotion=Doc.MacDefaultCursorMotion;
   if(cursorMotion!=null&&cursorMotion.Mode=="smooth"){
    Slider("光标质量",.2,8,cursorMotion.Mass,"",v=>cursorMotion.Mass=v);
    Slider("光标刚度",40,1200,cursorMotion.Stiffness,"",v=>cursorMotion.Stiffness=v);
    Slider("光标阻尼",4,220,cursorMotion.Damping,"",v=>cursorMotion.Damping=v);
   }
   Number("光标延后 / 毫秒",c.TimeOffset*1000,v=>c.TimeOffset=EditDocument.Clamp(v/1000,-2,2));Note("正值让光标晚出现，负值提前；独立于移动平滑。");Toggle("移动摆动",c.Tilt,v=>{c.Tilt=v;BuildInspector();});if(c.Tilt)Slider("摆动强度",2,4,c.TiltStrength,"",v=>c.TiltStrength=v);
   Section(EditorLanguage.T("点击反馈"));Toggle("点击时压缩光标",c.PressesOnClick,v=>c.PressesOnClick=v);Choices("效果",c.ClickEffect,new[]{new[]{"涟漪扩散","ripple"},new[]{"柔和光晕","glow"},new[]{"弹性双环","pulse"},new[]{"聚焦微闪","burst"},new[]{"无效果","none"}},v=>c.ClickEffect=v);if(c.ClickEffect!="none"){ColorButton("点击颜色",c.ClickColor,v=>c.ClickColor=v);Percent("点击不透明度",.05,1,c.ClickOpacity,v=>c.ClickOpacity=v);Slider("点击大小",.4,3,c.ClickScale,"×",v=>c.ClickScale=v);}
  }
  static readonly string[][] animationChoices={new[]{"无","none"},new[]{"淡入淡出","fade"},new[]{"弹出","pop"},new[]{"从左侧","slideLeft"},new[]{"从右侧","slideRight"},new[]{"从上方","slideUp"},new[]{"从下方","slideDown"},new[]{"从左上","slideTopLeft"},new[]{"从右上","slideTopRight"},new[]{"从左下","slideBottomLeft"},new[]{"从右下","slideBottomRight"}};
  void BuildOverlayInspector(){bool sticker=tab=="贴图";inspector.Children.Add(InspectorAction("plus",sticker?"导入贴图…":"添加柔化区域",()=>AddEffect(sticker?"sticker":"blur",null)));
   if(selectedOverlay<0||selectedOverlay>=Doc.Overlays.Count){OverlayLibrary(sticker);Note(sticker?"支持透明 PNG 和 JPG，图片随项目保存。":"柔化区域随录屏运镜移动；突出模式压暗区域之外的画面。");return;}
   var o=Doc.Overlays[selectedOverlay];OverlayHeading(o);Section(o.Kind=="sticker"?"布局":"柔化效果");
   if(o.Kind!="sticker"){Buttons(new[]{"柔化","突出"},o.Kind=="blur"?"柔化":"突出",v=>{Checkpoint();o.Kind=v=="柔化"?"blur":"spotlight";o.Name=v;Changed();BuildInspector();});if(o.Kind=="blur")Percent("强度",0,1,o.Intensity,v=>o.Intensity=v);else Percent("暗度",0,.75,o.Dimming,v=>o.Dimming=v);Percent("圆角",0,.5,o.Corner,v=>o.Corner=v);
    Section(EditorLanguage.T("过渡"));Buttons(new[]{"无","线性","平滑"},o.Transition=="none"?"无":o.Transition=="linear"?"线性":"平滑",v=>{Checkpoint();o.Transition=v=="无"?"none":v=="线性"?"linear":"smooth";Changed();BuildInspector();});if(o.Transition!="none"){Slider("进入时长",0,2,o.Enter," 秒",v=>o.Enter=v);Slider("退出时长",0,2,o.Exit," 秒",v=>o.Exit=v);}
    Section(EditorLanguage.T("位置与尺寸"));PositionPad(o.X+o.Width/2,o.Y+o.Height/2,(x,y)=>{o.X=EditDocument.Clamp(x-o.Width/2,0,1-o.Width);o.Y=EditDocument.Clamp(y-o.Height/2,0,1-o.Height);});Percent("宽度",.01,1,o.Width,v=>{o.Width=v;o.X=Math.Min(o.X,1-v);});Percent("高度",.01,1,o.Height,v=>{o.Height=v;o.Y=Math.Min(o.Y,1-v);});
   }else{PositionPad(o.X,o.Y,(x,y)=>{o.X=x;o.Y=y;});Percent("宽度",.02,1.5,o.Width,v=>o.Width=v);Slider("旋转",-180,180,o.Rotation,"°",v=>o.Rotation=v);Percent("不透明度",0,1,o.Opacity,v=>o.Opacity=v);BuildPlacedLayerOrderInspector("s:"+o.Id);
    Section(EditorLanguage.T("外观"));Slider("圆角",0,160,o.Corner,"",v=>o.Corner=v);Slider("描边",0,40,o.Border,"",v=>o.Border=v);ColorButton("描边颜色…",o.BorderColor,v=>o.BorderColor=v);Percent("阴影不透明度",0,1,o.Shadow,v=>o.Shadow=v);Slider("阴影柔化",0,80,o.ShadowRadius,"",v=>o.ShadowRadius=v);Number("阴影水平偏移",o.ShadowX,v=>o.ShadowX=EditDocument.Clamp(v,-100,100));Number("阴影垂直偏移",o.ShadowY,v=>o.ShadowY=EditDocument.Clamp(v,-100,100));
    Section(EditorLanguage.T("背景处理"));if(!o.HideScreen)Slider("录屏虚化",0,60,o.BackdropBlur,"",v=>o.BackdropBlur=v);Toggle("贴图期间隐藏录屏",o.HideScreen,v=>{o.HideScreen=v;BuildInspector();});Toggle(AgentUi("Hide camera during sticker","贴图期间隐藏摄像头"),o.HideCamera,v=>o.HideCamera=v);Toggle(AgentUi("Include camera in backdrop blur","虚化同时作用于摄像头"),o.BackdropBlurIncludesCamera,v=>o.BackdropBlurIncludesCamera=v);if(o.HideScreen)Note("仅保留画布背景与贴图。");Section(EditorLanguage.T("出入场"));Buttons(new[]{"平滑","利落","柔和"},o.Curve=="smooth"?"平滑":o.Curve=="swift"?"利落":"柔和",v=>{Checkpoint();o.Curve=v=="平滑"?"smooth":v=="利落"?"swift":"gentle";Changed();BuildInspector();});Choices("进入动画",o.Animation,animationChoices,v=>o.Animation=v);Choices("退出动画",o.ExitAnimation,new[]{new[]{"自动（相反方向）","auto"}}.Concat(animationChoices).ToArray(),v=>o.ExitAnimation=v);
   }
   if(o.Kind=="sticker"){Slider("进入时长",0,2,o.Enter," 秒",v=>o.Enter=v);Slider("退出时长",0,2,o.Exit," 秒",v=>o.Exit=v);}Section("出现范围");Number("开始 / 秒",o.Start,v=>o.Start=EditDocument.Clamp(v,0,o.End-.03));Number("结束 / 秒",o.End,v=>o.End=EditDocument.Clamp(v,o.Start+.03,Doc.Length));Note("拖动预览选框移动，右下角调整大小；时间线两端调整出现范围。");inspector.Children.Add(InspectorAction("trash","删除"+(o.Kind=="sticker"?"贴图":"柔化"),Delete,true));
  }
  void AddEffect(string kind,string file){if(Doc==null)return;if(kind=="sticker"&&file==null){var dialog=new Microsoft.Win32.OpenFileDialog {Filter="图片|*.png;*.jpg;*.jpeg;*.bmp"};if(dialog.ShowDialog(Window)!=true)return;file=dialog.FileName;}double start=Math.Min(position,Math.Max(0,Doc.Length-.1)),end=Math.Min(Doc.Length,start+3);var o=kind=="sticker"?OverlayClip.Image(file,start,end):new OverlayClip {Kind=kind,Name=kind=="spotlight"?"突出":"柔化",Start=start,End=end};Checkpoint();Doc.Overlays.Add(o);if(kind=="sticker")RevealVisualLayers();else RevealEffects();SelectEffect(Doc.Overlays.Count-1);Changed();BuildInspector();}
  void SplitTimelineOverlay(OverlayClip clip,double time){
   if(!CanSplitPostClip(clip.Start,clip.End,time))return;
   string id=clip.Id,tailId=Guid.NewGuid().ToString("N");
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
    int index=draft.Overlays.FindIndex(item=>item.Id==id);
    var head=draft.Overlays[index];
    var tail=head.Copy();
    tail.Id=tailId;tail.Start=time;
    if(head.Kind=="sticker")tail.SourceStart+=(time-head.Start)*head.PlaybackRate;
    head.End=time;
    draft.Overlays.Insert(index+1,tail);
    if(head.Kind=="sticker"){
     var order=draft.VisualLayerKeys().Where(key=>key!="s:"+tailId).ToList();
     order.Insert(order.IndexOf("s:"+id)+1,"s:"+tailId);
     draft.SetVisualLayerKeys(order);
    }
   });
   primaryClipboardExtras.Clear();
   SelectEffect(Doc.Overlays.FindIndex(item=>item.Id==tailId),seek:false);
  }
  void SelectEffect(int index,bool redraw=true,bool seek=true){selectedOverlay=index;selectedCut=selectedZoom=selectedScreen=-1;var o=Doc.Overlays[index];tab=o.Kind=="sticker"?"贴图":"柔化";Pause();if(seek)position=o.Start+Math.Min(.4,(o.End-o.Start)/2);Update();if(redraw)DrawTimeline();RefreshPreview();BuildRail();BuildInspector();DrawEffectGuides();}
  void AddLayerControls(Border label,string lane,int index,int total){
   var panel=new DockPanel();
   var caption=label.Child;
   label.Child=null;
   var project=Doc;
   long revision=mcpRevision;
   foreach(int step in new[]{-1,1}){
    bool raise=step==1;
    var command=new Button{Tag=(raise?"raise-":"lower-")+lane,Content=raise?"▲":"▼",FontSize=9,
     Width=19,Height=26,Padding=new Thickness(0),Style=(Style)Window.FindResource("PlainButton"),
     ToolTip=raise?AgentUi("Raise layer","上移整层"):AgentUi("Lower layer","下移整层"),
     IsEnabled=raise?index>0:index<total-1};
    command.Click+=(s,e)=>{
     if(!command.IsEnabled||Doc!=project||mcpRevision!=revision)return;
     try{CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>SwapVisualLayers(draft,lane,step));}
     catch(ArgumentException error){Status(error.Message);}
    };
    DockPanel.SetDock(command,Dock.Right);panel.Children.Add(command);
   }
   panel.Children.Add(caption);
   label.Child=panel;
  }
  static void SwapVisualLayers(EditDocument draft,string lane,int step){
   var groups=draft.VisualLayerKeys().Reverse().GroupBy(draft.VisualTimelineLane).ToArray();
   int index=Array.FindIndex(groups,g=>g.Key==lane);
   int next=index-step;
   if(index<0||next<0||next>=groups.Length)throw new ArgumentException("Layer is no longer available.");
   var source=groups[index];
   var target=groups[next];
   groups[index]=target;
   groups[next]=source;
   // Imported Mac layer indices describe the position, while native lanes may be clip IDs.
   if(lane.StartsWith("mac:visual:",StringComparison.Ordinal)&&target.Key.StartsWith("mac:visual:",StringComparison.Ordinal)){
    Func<string,string> swap=value=>value==lane?target.Key:value==target.Key?lane:value;
    foreach(var clip in draft.VideoClips.Where(c=>!c.IsCamera))clip.TimelineLane=swap(clip.TimelineLane);
    foreach(var clip in draft.Overlays.Where(c=>c.Kind=="sticker"))clip.TimelineLane=swap(clip.TimelineLane);
    foreach(var clip in draft.MotionClips.Where(ProjectMotion.CanReorder))clip.TimelineLane=swap(clip.TimelineLane);
   }
   draft.SetVisualLayerKeys(groups.SelectMany(g=>g).Reverse().ToList());
  }
  void AddTimelineGroupHeader(bool layers,StackPanel labels,double top,double px,
   System.Collections.Generic.IEnumerable<Tuple<string,double,double>> clips){
   var items=clips.ToArray();
   bool folded=layers?layersFolded:effectsFolded;
   string key=layers?"layers":"effects";
   string name=layers?AgentUi("Layers","画面叠加"):AgentUi("Effects","柔化与突出");
   var header=new Button{Tag="group-"+key,Height=32,FontSize=11,Padding=new Thickness(1),
    Content=(folded?"▸ ":"▾ ")+name+" "+items.Length,Style=(Style)Window.FindResource("PlainButton"),
    ToolTip=folded?AgentUi("Expand group","展开这一组"):AgentUi("Collapse group","折叠这一组")};
   if(timelineLabelsCollapsed)header.Content=(folded?"▸ ":"▾ ")+items.Length;
   if(!layers)header.ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Effects,items.Length,
    draft=>draft.Overlays.RemoveAll(clip=>clip.Kind!="sticker"));
   header.Click+=(s,e)=>SetTimelineGroupFolded(layers,!folded);
   labels.Children.Add(header);
   if(!folded)return;
   var bands=new Canvas{Tag="bands-"+key,Height=32,Width=timeline.Width,Background=Brushes.Transparent,ClipToBounds=true};
   foreach(var item in items){
    var band=new Border{Height=6,Width=Math.Max(3,(item.Item3-item.Item2)*px),CornerRadius=new CornerRadius(3),
     Background=UI.Brush(layers?"#399E84":"#7298CB"),Opacity=.4,IsHitTestVisible=false};
    Canvas.SetTop(band,13);Canvas.SetLeft(band,item.Item2*px);bands.Children.Add(band);
   }
   bands.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;SetTimelineGroupFolded(layers,false);};
   Canvas.SetTop(bands,top);timeline.Children.Add(bands);
  }
  void AddEffectTracks(double px){projectVisualDropRows.Clear();var labels=Find<StackPanel>("TimelineLabels");labels.Children.Clear();Action<string,string,double,double> label=(icon,text,h,pad)=>{int number;
    FrameworkElement content=timelineLabelsCollapsed?
     (Int32.TryParse(text,out number)?(FrameworkElement)UI.Text(text,11,"#737D7C"):UI.Icon(icon,15)):
     (FrameworkElement)UI.IconLabel(icon,text,12);
    if(timelineLabelsCollapsed){content.HorizontalAlignment=HorizontalAlignment.Center;content.ToolTip=text;}content.VerticalAlignment=VerticalAlignment.Center;var row=new Border {Height=h,Child=content,Background=Brushes.Transparent};labels.Children.Add(row);};labels.Children.Add(TimelineLabelHeader());label("monitor","屏幕录制",68,22);if(timelineZoomTrackVisible){
    label("target","缩放",48,13);
    ((Border)labels.Children[labels.Children.Count-1]).ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Zoom,
     Doc.Zooms.Count,draft=>draft.Zooms.Clear());
    DecorateTimelineLabel((Border)labels.Children[labels.Children.Count-1],Doc.Zooms.Count,TimelineOptionalTrack.Zoom);
   }
   bool showScreen=ShowScreenTrack;
   if(showScreen){
    label("cube","屏幕 3D",40,10);
    ((Border)labels.Children[labels.Children.Count-1]).ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.ScreenMotion,
     Doc.ScreenMotions.Count,draft=>draft.ScreenMotions.Clear());
    DecorateTimelineLabel((Border)labels.Children[labels.Children.Count-1],Doc.ScreenMotions.Count,TimelineOptionalTrack.ScreenMotion);
   }
   double effectsY=OptionalTimelineTrackTop+(showScreen?40:0);bool showSoft=timelineEffectsVisible&&Doc.Overlays.Any(o=>o.Kind!="sticker");
   var effectRows=new System.Collections.Generic.Dictionary<string,double>(StringComparer.Ordinal);
   var effects=Doc.Overlays.Where(clip=>clip.Kind!="sticker");
   if(showSoft){
    AddTimelineGroupHeader(false,labels,effectsY,px,effects.Select(c=>Tuple.Create(c.Id,c.Start,c.End)));
    effectsY+=32;
    showSoft=!effectsFolded;
   }
   double effectHeight=showSoft?40*PackTimelineClipRows(effects.Select(clip=>Tuple.Create(clip.Id,clip.Start,clip.End)),effectsY,40,effectRows):0;
   if(showSoft)for(int row=0;row<effectHeight/40;row++){
    label("soften",(row+1).ToString(),40,10);
    ((Border)labels.Children[labels.Children.Count-1]).ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Effects,
     effects.Count(),draft=>draft.Overlays.RemoveAll(clip=>clip.Kind!="sticker"));
   }
   timeline.Height=effectsY+effectHeight;
   const double visualHeight=40;
   visualClipRows.Clear();
   emptyVisualDropTop=-1;
   hasMoreVisualLayers=false;
   if(ShowVisualLayers){
   var ranges=Doc.VideoClips.Where(clip=>!clip.IsCamera).Select(clip=>Tuple.Create("v:"+clip.Id,clip.Start,clip.End))
    .Concat(Doc.Overlays.Where(clip=>clip.Kind=="sticker").Select(clip=>Tuple.Create("s:"+clip.Id,clip.Start,clip.End)))
    .Concat(Doc.MotionClips.Where(ProjectMotion.CanReorder).Select(clip=>Tuple.Create("m:"+clip.Id,clip.Start,clip.End)))
    .ToDictionary(clip=>clip.Item1);
   var groups=Doc.VisualLayerKeys().Reverse().GroupBy(Doc.VisualTimelineLane).ToArray();
   if(groups.Length==0&&activeLibraryDrag==ProjectMediaDragFormat){
    emptyVisualDropTop=timeline.Height;
    label("monitor","1",40,10);
    var empty=new Border{Height=36,Width=timeline.Width,IsHitTestVisible=false,Tag="empty-visual-drop",
     Background=UI.Brush(dark?"#25362F":"#EBF4EF")};
    Canvas.SetTop(empty,emptyVisualDropTop);
    timeline.Children.Add(empty);
    timeline.Height+=40;
   }
   if(groups.Length>0){
    AddTimelineGroupHeader(true,labels,timeline.Height,px,ranges.Values);
    timeline.Height+=32;
   }
   if(!layersFolded||activeLibraryDrag==ProjectMediaDragFormat){
   int visible=showAllVisualLayers?groups.Length:Math.Min(MaximumVisibleLayers,groups.Length);
   for(int index=0;index<visible;index++){
    var group=groups[index];
    string lane=group.Key;
    double top=timeline.Height;
    double height=visualHeight*PackTimelineClipRows(group.Select(key=>ranges[key]),top,visualHeight,visualClipRows);
    projectVisualDropRows.Add(lane,Tuple.Create(top,top+height));
    string icon=lane.StartsWith("s:",StringComparison.Ordinal)?"sticker":lane.StartsWith("v:",StringComparison.Ordinal)?"monitor":"cube";
    string title=icon=="sticker"?"贴图":icon=="monitor"?"叠加视频":
     lane.StartsWith("m:",StringComparison.Ordinal)?"HTML 动效":"视觉层";
    label(icon,(index+1).ToString(),height,10);
    var rowLabel=(Border)labels.Children[labels.Children.Count-1];
    rowLabel.Tag="layer-label-"+lane;
    rowLabel.ToolTip=title;
    if(!timelineLabelsCollapsed&&groups.Length>1)AddLayerControls(rowLabel,lane,index,groups.Length);
    var keys=new System.Collections.Generic.HashSet<string>(group);
    rowLabel.ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Layers,keys.Count,draft=>{
     var soundIds=draft.MotionClips.Where(m=>keys.Contains("m:"+m.Id)&&m.AudioId!=null).Select(m=>m.AudioId).ToArray();
     draft.VideoClips.RemoveAll(v=>!v.IsCamera&&keys.Contains("v:"+v.Id));
     draft.Overlays.RemoveAll(o=>o.Kind=="sticker"&&keys.Contains("s:"+o.Id));
     draft.MotionClips.RemoveAll(m=>ProjectMotion.CanReorder(m)&&keys.Contains("m:"+m.Id));
     draft.AudioClips.RemoveAll(a=>soundIds.Contains(a.Id)&&!draft.MotionClips.Any(m=>m.AudioId==a.Id));
    });
    timeline.Height+=height;
   }
   hasMoreVisualLayers=groups.Length>visible;
   if(hasMoreVisualLayers){
    int hidden=groups.Length-visible;
    var more=new Button{Content=AgentUi("Show "+hidden+" more layers","还有 "+hidden+" 层 · 展开"),
     Tag="timeline-more-layers",Height=32,Style=(Style)Window.FindResource("PlainButton")};
    more.Click+=(s,e)=>RevealVisualLayers();
    labels.Children.Add(new Border{Height=32});
    Canvas.SetTop(more,timeline.Height);
    timeline.Children.Add(more);
    timeline.Height+=32;
   }
   }
   }
   foreach(var item in Doc.Overlays.Select((clip,i)=>new {Clip=clip,Index=i})){var o=item.Clip;if(o.Kind=="sticker"?!visualClipRows.ContainsKey("s:"+o.Id):!showSoft)continue;int index=item.Index;double y=o.Kind=="sticker"?VisualTimelineRow("s:"+o.Id):effectRows[o.Id];var border=new Border {Width=Math.Max(5,(o.End-o.Start)*px-3),Height=30,CornerRadius=new CornerRadius(7),Background=UI.Brush(o.Kind=="sticker"?(dark?"#344F45":"#CDE4DD"):(dark?"#374859":"#D3DFEF")),BorderBrush=UI.Brush(selectedOverlay==index?(dark?"#8DCBB0":"#4B8571"):(dark?"#56655F":"#C3D0CE")),BorderThickness=new Thickness(selectedOverlay==index?2:1),Child=new TextBlock {Text=o.Name,FontSize=10,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Foreground=UI.Brush(dark?"#E0ECE6":"#405B54")}};Canvas.SetLeft(border,o.Start*px);Canvas.SetTop(border,y);timeline.Children.Add(border);BindPrimaryClipboardExtra(border,o.Id);double original=0,length=0,proposed=0;bool moving=false,edited=false;Point down=new Point();
    border.Tag=o.Id;
    border.MouseLeftButtonDown+=(s,e)=>{
     if(!IsTimelineGroupDrag(o.Id))SelectEffect(index,false);
     else if(playing)Pause();
     down=VisualDragPointer(e);original=proposed=o.Start;length=o.End-o.Start;
     moving=border.CaptureMouse();edited=false;e.Handled=true;};
    border.MouseMove+=(s,e)=>{
     if(!moving)return;
     var at=VisualDragPointer(e);
     if(o.Kind=="sticker"&&!IsTimelineGroupDrag(o.Id)&&IsVisualTransferDrop(false,down.Y,at.X,at.Y,timeline.Width,timeline.Height))return;
     var layer=o.Kind=="sticker"?FindVisualRowDrop(down.Y,at.Y):null;
     Canvas.SetTop(border,layer==null?y:layer.Row);
     double delta=(at.X-down.X)/px;
     if(Math.Abs(delta)<.015&&!edited){
      PreviewTimelineCompanions(o.Id,0,px,o.Kind=="sticker"?"s:"+o.Id:null,layer);
      return;
     }
     if(snap)delta=Math.Round(delta*Doc.FrameRate)/Doc.FrameRate;
     edited=true;proposed=EditDocument.Clamp(original+delta,0,Doc.Length-length);Canvas.SetLeft(border,proposed*px);
     PreviewTimelineCompanions(o.Id,proposed-original,px,o.Kind=="sticker"?"s:"+o.Id:null,layer);
    };
    border.MouseLeftButtonUp+=(s,e)=>{
     if(!moving)return;
     var at=VisualDragPointer(e);moving=false;border.ReleaseMouseCapture();e.Handled=true;
     ClearGroupDragPreview();
     if(o.Kind=="sticker"&&!IsTimelineGroupDrag(o.Id)&&IsVisualTransferDrop(false,down.Y,at.X,at.Y,timeline.Width,timeline.Height)){
      ChangeStickerTrack(o.Id,true,VisualTransferTime(original,down.X,at.X,px));return;
     }
     var layer=o.Kind=="sticker"?FindVisualRowDrop(down.Y,at.Y):null;
     if(layer!=null||o.Kind=="sticker"&&edited&&IsTimelineGroupDrag(o.Id)){
      try{MoveExistingVisual("s:"+o.Id,original,length,proposed,layer);DrawTimeline();}
      catch(Exception ex){DrawTimeline();Error(ex);}
      return;
     }
     if(edited&&Math.Abs(proposed-original)>1e-8){
      Checkpoint();ShiftSelectedTimelineCompanions(Doc,o.Id,proposed-original);
      o.Start=proposed;o.End=o.Start+length;ProjectMotion.SyncSoundtracks(Doc);Changed();BuildInspector();
     }
     else DrawTimeline();
    };
    border.LostMouseCapture+=(s,e)=>{if(moving){moving=false;Canvas.SetLeft(border,original*px);Canvas.SetTop(border,y);PreviewTimelineCompanions(o.Id,0,px);}};
    AddHandle(o.Start*px,y,30,d=>{
     double next=EditDocument.Clamp(o.Start+d,0,o.End-.03);
     if(o.Kind=="sticker"&&!String.IsNullOrEmpty(o.AnimatedGif))
      o.SourceStart=Math.Max(0,o.SourceStart+(next-o.Start)*o.PlaybackRate);
     o.Start=next;
    },selectedOverlay==index);
    AddHandle(o.End*px-5,y,30,d=>o.End=EditDocument.Clamp(o.End+d,o.Start+.03,Doc.Length),selectedOverlay==index);
   }AddScreenMotionTrack(px);AdaptiveChrome();
  }
  void DrawEffectGuides(){if(overlayGuides==null)return;if(Mouse.Captured is DependencyObject && overlayGuides.IsAncestorOf((DependencyObject)Mouse.Captured))return;HideMotionElementGuide();overlayGuides.Children.Clear();if(Doc==null||playing)return;if(DrawSelectedMotionElementGuide()||DrawSelectedVideoLayerCanvasGuide())return;if(selectedOverlay<0||selectedOverlay>=Doc.Overlays.Count)return;var o=Doc.Overlays[selectedOverlay];if(!o.Contains(position))return;var stage=Find<Grid>("Stage");double ratio=SceneLayout.Aspect(Doc),w=Math.Min(stage.ActualWidth,stage.ActualHeight*ratio),h=w/ratio;if(w<1||h<1)return;double left=(stage.ActualWidth-w)/2,top=(stage.ActualHeight-h)/2;Pose pose;using(var evaluator=new MotionEvaluator(Doc))pose=evaluator.At(position);var layout=SceneLayout.Make(Doc,(int)w,(int)h,pose,position);var r=o.Kind=="sticker"?new D.RectangleF((float)(w*o.X-w*o.Width/2),(float)(h*o.Y-w*o.Width*o.ImageHeight/o.ImageWidth/2),(float)(w*o.Width),(float)(w*o.Width*o.ImageHeight/o.ImageWidth)):EffectRenderer.SourceRect(o,layout);
   if(o.Kind!="sticker"){var projection=layout.ScreenProjector(Doc,position,(int)w,(int)h);if(!projection.Identity(layout.Frame)){DrawProjectedEffectGuide(o,layout,pose,projection,left,top);return;}}
   var border=new Border {Width=Math.Max(6,r.Width),Height=Math.Max(6,r.Height),BorderThickness=new Thickness(1.5),BorderBrush=UI.Brush("#42987B"),Background=Brushes.Transparent,Cursor=Cursors.SizeAll,RenderTransformOrigin=new Point(.5,.5),RenderTransform=new RotateTransform(o.Kind=="sticker"?o.Rotation:0)};Canvas.SetLeft(border,left+r.X);Canvas.SetTop(border,top+r.Y);overlayGuides.Children.Add(border);var grid=new Grid();border.Child=grid;var tag=UI.Text(o.Name,10,"#2B5E4D");tag.Background=UI.Brush("#E0F6ED");tag.Padding=new Thickness(4,1,4,1);tag.VerticalAlignment=VerticalAlignment.Top;tag.HorizontalAlignment=HorizontalAlignment.Left;tag.IsHitTestVisible=false;grid.Children.Add(tag);bool moving=false;Point previous=new Point();
   border.MouseLeftButtonDown+=(s,e)=>{Checkpoint();moving=true;previous=e.GetPosition(stage);border.CaptureMouse();e.Handled=true;};border.MouseMove+=(s,e)=>{if(!moving)return;var p=e.GetPosition(stage);double dx=p.X-previous.X,dy=p.Y-previous.Y;previous=p;if(o.Kind=="sticker"){o.X=EditDocument.Clamp(o.X+dx/w,0,1);o.Y=EditDocument.Clamp(o.Y+dy/h,0,1);}else{o.X=EditDocument.Clamp(o.X+dx/layout.SourceScaleX,0,1-o.Width);o.Y=EditDocument.Clamp(o.Y+dy/layout.SourceScaleY,0,1-o.Height);}Canvas.SetLeft(border,Canvas.GetLeft(border)+dx);Canvas.SetTop(border,Canvas.GetTop(border)+dy);RefreshPreview();};border.MouseLeftButtonUp+=(s,e)=>{moving=false;border.ReleaseMouseCapture();Changed();BuildInspector();e.Handled=true;};
   var grip=new Thumb {Width=12,Height=12,Background=UI.Brush("#42987B"),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.SizeNWSE};grid.Children.Add(grip);grip.DragStarted+=(s,e)=>Checkpoint();grip.DragDelta+=(s,e)=>{if(o.Kind=="sticker")o.Width=EditDocument.Clamp(o.Width+e.HorizontalChange/w,.02,1.5);else{o.Width=EditDocument.Clamp(o.Width+e.HorizontalChange/layout.SourceScaleX,.01,1-o.X);o.Height=EditDocument.Clamp(o.Height+e.VerticalChange/layout.SourceScaleY,.01,1-o.Y);}border.Width=o.Kind=="sticker"?w*o.Width:o.Width*layout.SourceScaleX;border.Height=o.Kind=="sticker"?border.Width*o.ImageHeight/o.ImageWidth:o.Height*layout.SourceScaleY;if(o.Kind=="sticker"){Canvas.SetLeft(border,left+w*o.X-border.Width/2);Canvas.SetTop(border,top+h*o.Y-border.Height/2);}RefreshPreview();};grip.DragCompleted+=(s,e)=>{Changed();BuildInspector();};
  }
 }
}
