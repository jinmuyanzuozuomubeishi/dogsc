using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Linq;

namespace DogSC.Replica {
 public class SubtitleCue {
  public string Id = Guid.NewGuid().ToString("N");
  public double Start, End;
  public string Text = "", Secondary = "";
 }

 public class SubtitleStyle {
  public double FontScale = .03, BottomMargin = .05, BackgroundOpacity = 1;
  public bool ShowsSecondary = true;
  public bool UseMacLayout,Bold=true;
  public string TextColor="#FFFFFF",Font="system",FontFamily,Entrance="none";
 }

 static class SubtitleTrack {
  internal static readonly string[] Fonts={"system","rounded","serif","mono"};
  internal static readonly string[] Entrances={"none","fade","rise","pop","typewriter"};
  internal static string CanonicalColor(string value){
   value=(value??"").Trim();
   if(!System.Text.RegularExpressions.Regex.IsMatch(value,@"\A#?[0-9A-Fa-f]{6}\z"))
    throw new ArgumentException("Subtitle text color must be a six-digit hex color.");
   return "#"+value.TrimStart('#').ToUpperInvariant();
  }
  internal static void Validate(EditDocument doc,bool allowOverlap=false) {
   if (doc.Subtitles == null || doc.CaptionStyle == null) throw new ArgumentException("Missing subtitle track.");
   var style = doc.CaptionStyle;
   if (!EditDocument.Finite(style.FontScale) || style.FontScale < .01 || style.FontScale > .15 ||
       !EditDocument.Finite(style.BottomMargin) || style.BottomMargin < 0 || style.BottomMargin > .5 ||
       !EditDocument.Finite(style.BackgroundOpacity) || style.BackgroundOpacity < 0 || style.BackgroundOpacity > 1 ||
       !Fonts.Contains(style.Font)||!Entrances.Contains(style.Entrance)||
       style.FontFamily!=null&&(style.FontFamily.Length>180||style.FontFamily.Any(Char.IsControl)))
    throw new ArgumentException("Invalid subtitle style.");
   CanonicalColor(style.TextColor);
   var ids = new System.Collections.Generic.HashSet<string>();
   double last = 0;
   foreach (var cue in doc.Subtitles.OrderBy(c => c == null ? 0 : c.Start)) {
    if (cue == null || string.IsNullOrWhiteSpace(cue.Id) || !ids.Add(cue.Id) ||
        string.IsNullOrWhiteSpace(cue.Text) || cue.Secondary == null || cue.Text.Length + cue.Secondary.Length > 4000 ||
        !EditDocument.Finite(cue.Start) || !EditDocument.Finite(cue.End) ||
        cue.Start < 0 || (!allowOverlap&&cue.Start < last - 1e-8) || cue.End <= cue.Start || cue.End > doc.Length + 1e-8)
     throw new ArgumentException("Invalid or overlapping subtitle cue.");
    last = cue.End;
   }
  }

  internal static RectangleF? Draw(Graphics graphics, EditDocument doc, double time, int width, int height, bool paint=true) {
   var cue = doc.Subtitles.FirstOrDefault(item => time >= item.Start && time < item.End);
   if (cue == null) return null;
   var style = doc.CaptionStyle;
   if(style.UseMacLayout)return DrawMacCaption(graphics,style,cue,time,width,height,paint);
   string text = cue.Text;
   if (style.ShowsSecondary && !string.IsNullOrWhiteSpace(cue.Secondary)) text += "\n" + cue.Secondary;
   float padding = Math.Max(3, height * .009f);
   using (var font = new Font("Microsoft YaHei UI", Math.Max(8, (float)(height * style.FontScale)), FontStyle.Bold, GraphicsUnit.Pixel))
   using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
   using (var background = new SolidBrush(Color.FromArgb((int)Math.Round(style.BackgroundOpacity * 255), Color.Black))) {
    var size = graphics.MeasureString(text, font, (int)(width * .85), format);
    float bottom = (float)(height * (1 - style.BottomMargin));
    float captionHeight = Math.Min(bottom, size.Height + padding * 2);
    var box = new RectangleF((width - size.Width - 2 * padding) / 2, bottom - captionHeight, size.Width + 2 * padding, captionHeight);
    if(paint) {
     graphics.FillRectangle(background, box);
     graphics.DrawString(text, font, Brushes.White, RectangleF.Inflate(box, -padding, -padding), format);
    }
    return box;
   }
  }

  static Font StyledFont(SubtitleStyle style,float size){
   string family=style.Font=="mono"?"Consolas":style.Font=="serif"?"Georgia":style.Font=="rounded"?"Calibri":"Segoe UI";
   FontStyle traits=style.Bold?FontStyle.Bold:FontStyle.Regular;
   if(!String.IsNullOrWhiteSpace(style.FontFamily)){
    try{
     var named=new Font(style.FontFamily,size,traits,GraphicsUnit.Pixel);
     if(String.Equals(named.FontFamily.Name,style.FontFamily,StringComparison.OrdinalIgnoreCase))return named;
     named.Dispose();
    }catch(ArgumentException){}
   }
   try{return new Font(family,size,traits,GraphicsUnit.Pixel);}
   catch(ArgumentException){return new Font(FontFamily.GenericSansSerif,size,FontStyle.Regular,GraphicsUnit.Pixel);}
  }

  static Font FitLine(Graphics graphics,SubtitleStyle style,string text,float max,float size,StringFormat format,out float measured){
   var font=StyledFont(style,size);
   measured=graphics.MeasureString(text,font,new SizeF(32767,4096),format).Width;
   if(measured<=max)return font;
   font.Dispose();font=StyledFont(style,Math.Max(.25f,size*max/measured));
   measured=Math.Min(max,graphics.MeasureString(text,font,new SizeF(32767,4096),format).Width);
   return font;
  }

  static RectangleF DrawMacCaption(Graphics g,SubtitleStyle style,SubtitleCue cue,double time,int width,int height,bool paint){
   string primary=cue.Text.Replace('\r',' ').Replace('\n',' ');
   string secondary=style.ShowsSecondary?cue.Secondary.Replace('\r',' ').Replace('\n',' '):"";
   float baselineSize=Math.Max(8,(float)(height*style.FontScale)),max=width*.9f;
   using(var format=(StringFormat)StringFormat.GenericTypographic.Clone()){
    format.FormatFlags|=StringFormatFlags.NoWrap|StringFormatFlags.MeasureTrailingSpaces;
    float mainWidth,secondaryWidth=0;
    using(var main=FitLine(g,style,primary,max,baselineSize,format,out mainWidth))
    using(var lower=String.IsNullOrWhiteSpace(secondary)?null:FitLine(g,style,secondary,max,baselineSize*.72f,format,out secondaryWidth)){
     float inset=baselineSize*.45f,gap=lower==null?0:baselineSize*.12f;
     float firstHeight=main.Size*1.25f,secondHeight=lower==null?0:lower.Size*1.3f;
     float w=(float)Math.Ceiling(Math.Max(mainWidth,secondaryWidth)+inset*2);
     float h=(float)Math.Ceiling(firstHeight+gap+secondHeight+inset*1.1f);
     var box=new RectangleF((width-w)/2,height-(float)(height*style.BottomMargin)-h,w,h);
     if(!paint)return box;
     double enter=EditDocument.Clamp((time-cue.Start)/.28,0,1);
     double exit=EditDocument.Clamp((cue.End-time)/.28,0,1);
     double eased=1-Math.Pow(1-Math.Min(enter,exit),3);
     double opacity=style.Entrance=="none"?1:style.Entrance=="typewriter"?exit:eased;
     if(style.Entrance=="typewriter"){
      var elements=StringInfo.ParseCombiningCharacters(primary);
      double fraction=EditDocument.Clamp((time-cue.Start)/Math.Max(.01,Math.Min(elements.Length*.045,1.2)),0,1);
      int length=(int)(elements.Length*fraction);
      if(length<elements.Length)primary=primary.Substring(0,elements[length]);
     }
     var state=g.Save();
     try{
      if(style.Entrance=="rise")g.TranslateTransform(0,(float)((1-eased)*h*.35));
      else if(style.Entrance=="pop"){
       float scale=(float)(.86+.14*eased),cx=box.Left+box.Width/2,cy=box.Top+box.Height/2;
       g.TranslateTransform(cx,cy);g.ScaleTransform(scale,scale);g.TranslateTransform(-cx,-cy);
      }
      if(style.BackgroundOpacity>0){
       using(var background=new SolidBrush(Color.FromArgb((int)Math.Round(255*opacity*style.BackgroundOpacity),Color.Black)))
       using(var path=StudioRenderer.Round(box,baselineSize*.3f))g.FillPath(background,path);
      }
      using(var textColor=new SolidBrush(Color.FromArgb((int)Math.Round(255*opacity),StudioRenderer.ColorOf(style.TextColor)))){
       format.Alignment=StringAlignment.Near;format.LineAlignment=StringAlignment.Center;
       float y=box.Top+inset*.55f;
       if(primary.Length!=0)g.DrawString(primary,main,textColor,new RectangleF((width-mainWidth)/2,y,mainWidth+2,firstHeight),format);
       if(lower!=null)g.DrawString(secondary,lower,textColor,new RectangleF((width-secondaryWidth)/2,y+firstHeight+gap,secondaryWidth+2,secondHeight),format);
      }
     }finally{g.Restore(state);}
     return box;
    }
   }
  }

 }

 public partial class Studio {
  const string CaptionTab="字幕";
  string selectedSubtitleId;
  SubtitleCue ActiveSubtitle {
   get{return Doc==null||tab!=CaptionTab||selectedSubtitleId==null?null:Doc.Subtitles.FirstOrDefault(c=>c.Id==selectedSubtitleId);}
  }
  static SubtitleCue CaptionAtPlayhead(EditDocument doc,double target,string initialText) {
   double start=EditDocument.Clamp(target,0,Math.Max(0,doc.Length-.3));
   var cues=doc.Subtitles.OrderBy(c=>c.Start).ToArray();
   var active=cues.FirstOrDefault(c=>start>=c.Start&&start<c.End);
   if(active!=null)start=active.End;
   var next=cues.FirstOrDefault(c=>c.Start>=start-1e-8&&c!=active);
   double end=Math.Min(doc.Length,start+2);
   if(next!=null)end=Math.Min(end,next.Start);
   if(end-start<=.1)return null;
   return new SubtitleCue{Start=start,End=end,Text=initialText};
  }
  void ChooseSubtitle(SubtitleCue cue,bool seek,bool keepGroup=false){
   if(!keepGroup)primaryClipboardExtras.Clear();
   selectedSubtitleId=cue.Id;selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;tab=CaptionTab;
   if(seek)Seek(cue.Start);
   BuildRail();BuildInspector();DrawTimeline();
  }
  double SubtitleMoveDelta(SubtitleCue active,double wanted){
   bool grouped=IsTimelineGroupDrag(active.Id);
   Func<string,bool> selected=id=>id==active.Id||grouped&&primaryClipboardExtras.Contains(id);
   var captions=Doc.Subtitles.Where(c=>selected(c.Id)).ToArray();
   var windows=captions.Select(c=>Tuple.Create(c.Start,c.End))
    .Concat(Doc.Overlays.Where(c=>selected(c.Id)).Select(c=>Tuple.Create(c.Start,c.End)))
    .Concat(Doc.VideoClips.Where(c=>!c.IsCamera&&selected(c.Id)).Select(c=>Tuple.Create(c.Start,c.End)))
    .Concat(Doc.MotionClips.Where(c=>ProjectMotion.CanReorder(c)&&selected(c.Id)).Select(c=>Tuple.Create(c.Start,c.End)))
    .Concat(Doc.AudioClips.Where(c=>FlexibleProjectAudio(c)&&selected(c.Id)).Select(c=>Tuple.Create(c.Start,c.End))).ToArray();
   double lower=-windows.Min(range=>range.Item1),upper=Math.Max(lower,Doc.Length-windows.Max(range=>range.Item2));
   double target=EditDocument.Clamp(wanted,lower,upper);
   var others=Doc.Subtitles.Where(c=>!selected(c.Id)).ToArray();
   var blocked=from cue in captions from other in others
    let begin=other.Start-cue.End+.0005 let end=other.End-cue.Start-.0005
    where begin<end&&end>lower&&begin<upper orderby begin select Tuple.Create(begin,end);
   var merged=new System.Collections.Generic.List<Tuple<double,double>>();
   foreach(var range in blocked){
    var last=merged.LastOrDefault();
    if(last!=null&&range.Item1<last.Item2)merged[merged.Count-1]=Tuple.Create(last.Item1,Math.Max(last.Item2,range.Item2));
    else merged.Add(range);
   }
   var collision=merged.FirstOrDefault(range=>target>range.Item1&&target<range.Item2);
   return collision==null?target:new[]{collision.Item1,collision.Item2}.Where(edge=>edge>=lower&&edge<=upper)
    .OrderBy(edge=>Math.Abs(edge-wanted)).DefaultIfEmpty(0).First();
  }
  void SeedTimedClipboardSelection(){
   if(primaryClipboardExtras.Count>0||tab=="画面"&&CurrentPrimarySelection().Any())return;
   var item=SelectedSingleTimelineEffect();
   if(item==null)return;
   string id=null;
   if(item.Subtitle!=null)id=item.Subtitle.Id;
   else if(item.Video!=null)id=item.Video.Id;
   else if(item.Audio!=null)id=item.Audio.Id;
   else if(item.Motion!=null)id=item.Motion.Id;
   else if(item.Zoom!=null)id=item.Zoom.Id;
   else if(item.Screen!=null)id=item.Screen.Id;
   else if(item.Overlay!=null)id=item.Overlay.Id;
   else if(item.Camera!=null)id=item.Camera.Id;
   if(id!=null)primaryClipboardExtras.Add(id);
  }
  bool TogglePrimaryClipboardExtra(string id){
   SeedTimedClipboardSelection();
   if(!primaryClipboardExtras.Add(id))primaryClipboardExtras.Remove(id);
   DrawTimeline();return true;
  }
  void AddSubtitleHere(){
   var cue=CaptionAtPlayhead(Doc,position,"新字幕");
   if(cue==null){Status("播放头附近没有空间添加字幕。");return;}
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
    draft.Subtitles.Add(cue);draft.Subtitles.Sort((x,y)=>x.Start.CompareTo(y.Start));
   });
   SetTimelineTrackVisibility(TimelineOptionalTrack.Subtitles,true);
   ChooseSubtitle(cue,true);
  }
  bool SplitSelectedSubtitle(){
   var cue=ActiveSubtitle;
   return cue!=null&&SplitSubtitle(cue,MotionPlayheadCutTime());
  }
  bool SplitSubtitle(SubtitleCue cue,double at){
   if(!CanSplitPostClip(cue.Start,cue.End,at)){Status("请将播放头放在字幕片段内。");return true;}
   var tail=new SubtitleCue{Start=at,End=cue.End,Text=cue.Text,Secondary=cue.Secondary};
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
    draft.Subtitles.Single(item=>item.Id==cue.Id).End=at;draft.Subtitles.Add(tail);
    draft.Subtitles.Sort((x,y)=>x.Start.CompareTo(y.Start));
   });
   ChooseSubtitle(tail,false);return true;
  }
  bool DeleteSelectedSubtitle(){
   var cue=ActiveSubtitle;
   if(cue==null)return false;
   selectedSubtitleId=null;
   CommitParity(new System.Collections.Generic.Dictionary<string,object>(),d=>d.Subtitles.RemoveAll(c=>c.Id==cue.Id));
   return true;
  }
  void BuildSubtitleCueEditor(){
   Section("字幕片段");
   inspector.Children.Add(UI.Button(EditorLanguage.T("在播放头添加字幕"),AddSubtitleHere));
   var cue=ActiveSubtitle;
   if(cue==null){Note("点选时间轴上的字幕，可修改文字、译文和时间。");return;}
   var primary=new System.Windows.Controls.TextBox{Text=cue.Text,MaxLength=4000,AcceptsReturn=true,
    TextWrapping=System.Windows.TextWrapping.Wrap,MinHeight=38};
   var secondary=new System.Windows.Controls.TextBox{Text=cue.Secondary,MaxLength=4000,AcceptsReturn=true,
    TextWrapping=System.Windows.TextWrapping.Wrap,MinHeight=38};
   inspector.Children.Add(UI.Text("原文",12));inspector.Children.Add(primary);
   inspector.Children.Add(UI.Text("译文",12));inspector.Children.Add(secondary);
   inspector.Children.Add(UI.Button("保存文字",()=>{
    try{
     string id=cue.Id,text=primary.Text.Trim(),translation=secondary.Text.Trim();
     if(text==cue.Text&&translation==cue.Secondary)return;
     CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
      var target=draft.Subtitles.Single(c=>c.Id==id);target.Text=text;target.Secondary=translation;
     });
     selectedSubtitleId=id;BuildInspector();DrawTimeline();
    }catch(Exception ex){Error(ex);}
   }));
   Number("开始时间 / s",cue.Start,v=>SetSubtitleEdge(Doc,cue,true,v));
   Number("结束时间 / s",cue.End,v=>SetSubtitleEdge(Doc,cue,false,v));
   inspector.Children.Add(UI.Button(EditorLanguage.T("删除这条字幕"),()=>DeleteSelectedSubtitle()));
  }
  static void SetSubtitleEdge(EditDocument doc,SubtitleCue cue,bool start,double value){
   if(cue.End-cue.Start<.05)return;
   var before=doc.Subtitles.Where(c=>c.Id!=cue.Id&&c.End<=cue.Start+1e-8).Select(c=>c.End).DefaultIfEmpty(0).Max();
   var after=doc.Subtitles.Where(c=>c.Id!=cue.Id&&c.Start>=cue.End-1e-8).Select(c=>c.Start).DefaultIfEmpty(doc.Length).Min();
   if(start)cue.Start=EditDocument.Clamp(value,before,cue.End-.05);
   else cue.End=EditDocument.Clamp(value,cue.Start+.05,after);
  }
  void DrawSubtitleTrack(double px){
   if(!timelineSubtitleTrackVisible||(Doc.Subtitles.Count==0&&tab!=CaptionTab))return;
   double y=timeline.Height;
   var rows=new System.Collections.Generic.Dictionary<string,double>(StringComparer.Ordinal);
   const double rowHeight=38;
   double height=rowHeight*PackTimelineClipRows(Doc.Subtitles.Select(cue=>Tuple.Create(cue.Id,cue.Start,cue.End)),y,rowHeight,rows);
   var labels=Find<System.Windows.Controls.StackPanel>("TimelineLabels");
   labels.Children.Add(new System.Windows.Controls.Border{Height=height,Child=CompactTrackLabel("caption",EditorLanguage.T("字幕")),
    Background=System.Windows.Media.Brushes.Transparent,
    ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Subtitles,Doc.Subtitles.Count,draft=>draft.Subtitles.Clear())});
   DecorateTimelineLabel((System.Windows.Controls.Border)labels.Children[labels.Children.Count-1],Doc.Subtitles.Count);
   var selected=ActiveSubtitle;
   foreach(var item in Doc.Subtitles.OrderBy(c=>c.Start)){
    var cue=item;
    var cell=new System.Windows.Controls.Border{
     Background=UI.Brush(Object.ReferenceEquals(selected,cue)||primaryClipboardExtras.Contains(cue.Id)
      ?"#D7C4F5":dark?"#463A5A":"#EEE5F8"),
     Height=27,Width=Math.Max(2,(cue.End-cue.Start)*px-3),
     CornerRadius=new System.Windows.CornerRadius(5),ToolTip=cue.Text,Tag="subtitle:"+cue.Id,
     Child=new System.Windows.Controls.TextBlock{Text=cue.Text,TextTrimming=System.Windows.TextTrimming.CharacterEllipsis,
      Margin=new System.Windows.Thickness(6,4,6,2),FontSize=11,IsHitTestVisible=false}
    };
    System.Windows.Controls.Canvas.SetLeft(cell,cue.Start*px);System.Windows.Controls.Canvas.SetTop(cell,rows[cue.Id]+5);
    timeline.Children.Add(cell);
    BindTimelineClipboardMenu(cell,cue.Id);
    double pressX=0;
    bool captured=false;
    cell.MouseLeftButtonDown+=(sender,args)=>{
     args.Handled=true;
     if((System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Control)!=0&&TogglePrimaryClipboardExtra(cue.Id))return;
     pressX=VisualDragPointer(args).X;
     captured=cell.CaptureMouse();
     if(!captured)ChooseSubtitle(cue,true);
    };
    cell.MouseMove+=(sender,args)=>{
     if(!captured)return;
     double offset=VisualDragPointer(args).X-pressX;
     double delta=Math.Abs(offset)<4?0:SubtitleMoveDelta(cue,offset/px);
     System.Windows.Controls.Canvas.SetLeft(cell,(cue.Start+delta)*px);
     PreviewTimelineCompanions(cue.Id,delta,px);
    };
    cell.LostMouseCapture+=(sender,args)=>{
     if(!captured)return;
     captured=false;System.Windows.Controls.Canvas.SetLeft(cell,cue.Start*px);
     PreviewTimelineCompanions(cue.Id,0,px);
    };
    cell.MouseLeftButtonUp+=(sender,args)=>{
     if(!captured)return;
     double offset=VisualDragPointer(args).X-pressX;
     captured=false;cell.ReleaseMouseCapture();args.Handled=true;
     ClearGroupDragPreview();
     bool group=IsTimelineGroupDrag(cue.Id);
     double delta=Math.Abs(offset)<4?0:SubtitleMoveDelta(cue,offset/px);
     try{
      if(Math.Abs(delta)>1e-7)CommitParity(new System.Collections.Generic.Dictionary<string,object>(),draft=>{
       ShiftSelectedTimelineCompanions(draft,cue.Id,delta);
       var moved=draft.Subtitles.Single(candidate=>candidate.Id==cue.Id);moved.Start+=delta;moved.End+=delta;
       draft.Subtitles.Sort((left,right)=>left.Start.CompareTo(right.Start));
      });
      ChooseSubtitle(Doc.Subtitles.Single(candidate=>candidate.Id==cue.Id),true,group);
     }catch(Exception ex){DrawTimeline();Error(ex);}
    };
   }
   if(selected!=null){
    double row=rows[selected.Id];
    AddHandle(selected.Start*px,row+3,30,shift=>SetSubtitleEdge(Doc,selected,true,selected.Start+shift),true);
    AddHandle(selected.End*px-5,row+3,30,shift=>SetSubtitleEdge(Doc,selected,false,selected.End+shift),true);
   }
   timeline.Height=y+height;
  }
 }
}
