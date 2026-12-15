using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DogSC.Windows;
using Path=System.IO.Path;

namespace DogSC.Replica {
 public partial class Studio {
  async Task SettleEffects(){await PreviewNow();for(int i=0;i<300&&rendering;i++)await Task.Delay(50);if(rendering)throw new Exception("Effect preview did not complete");}
  public async Task VerifyEffectsInterface(string folder){try{
   await Load(Path.Combine(folder,"effects.dogscwin"));
   tab="画面";frameTab="背景";backgroundPage="图案";selectedCut=selectedZoom=selectedOverlay=-1;BuildRail();BuildInspector();var backgrounds=inspector.Children.OfType<UniformGrid>().Single();((Button)backgrounds.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Style.Background!="gradient"||Doc.Style.ColorA!="#DEF2E8")throw new Exception("Background tile selection");await SettleEffects();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","background-preview.png"));History(false);
   backgroundPage="壁纸";BuildInspector();backgrounds=inspector.Children.OfType<UniformGrid>().Single();((Button)backgrounds.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Style.Background!="image"||!File.Exists(Doc.Style.ImagePath))throw new Exception("Wallpaper tile selection");await SettleEffects();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","wallpaper-preview.png"));History(false);
   Find<Button>("Presets").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(50);var presets=Find<Button>("Presets").ContextMenu;if(presets==null||!presets.IsOpen)throw new Exception("Preset gallery did not open");UI.SaveImage(presets,Path.Combine(Media.Root,"bin","preset-gallery-preview.png"));var gallery=(UniformGrid)((MenuItem)presets.Items[0]).Header;((Button)gallery.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(presets.IsOpen||Doc.Style.Padding!=70||Doc.Style.ColorA!="#DEF2E8")throw new Exception("Preset gallery selection");History(false);
   int count=Doc.Overlays.Count;AddEffect("blur",null);if(Doc.Overlays.Count!=count+1)throw new Exception("Add softening UI action");History(false);if(Doc.Overlays.Count!=count)throw new Exception("Undo overlay");History(true);if(Doc.Overlays.Count!=count+1)throw new Exception("Redo overlay");selectedOverlay=Doc.Overlays.Count-1;Delete();if(Doc.Overlays.Count!=count)throw new Exception("Delete overlay");
   string image=Path.Combine(folder,"ui-sticker.png");File.WriteAllBytes(image,Convert.FromBase64String(Doc.Overlays.First(o=>o.Kind=="sticker").ImageData));AddEffect("sticker",image);UI.Descendants<Button>(inspector).Single(b=>b.Name=="PlacedLayerBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Overlays[selectedOverlay]!=Doc.Overlays.First(o=>o.Kind=="sticker"))throw new Exception("Sticker layer controls");UI.Descendants<Button>(inspector).Single(b=>b.Name=="PlacedLayerFront").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));if(Doc.Overlays[selectedOverlay]!=Doc.Overlays.Last(o=>o.Kind=="sticker"))throw new Exception("Sticker top layer");Delete();
   tab="光标";selectedCut=selectedZoom=selectedOverlay=-1;BuildRail();BuildInspector();var style=inspector.Children.OfType<ComboBox>().First();style.SelectedItem="触控圆点";if(Doc.Cursor.Asset!="dot")throw new Exception("Cursor style UI");var size=UI.Descendants<Slider>(inspector).First();size.Value=2;if(Doc.Cursor.Size!=2)throw new Exception("Cursor size UI");Doc.Cursor.Asset="arrow";Doc.Cursor.ClickEffect="ripple";BuildInspector();Seek(.5);await SettleEffects();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","cursor-preview.png"));
   SelectEffect(Doc.Overlays.FindIndex(o=>o.Kind=="sticker"));Seek(1);await SettleEffects();var scroll=Find<ScrollViewer>("InspectorScroll");scroll.ApplyTemplate();var bar=scroll.Template.FindName("PART_VerticalScrollBar",scroll) as ScrollBar;if(bar==null||bar.ActualWidth>6)throw new Exception("Inspector scrollbar width: "+(bar==null?"missing":bar.ActualWidth+"; Width="+bar.Width+"; MinWidth="+bar.MinWidth));scroll.ScrollToVerticalOffset(200);await Task.Delay(30);if(scroll.VerticalOffset<10)throw new Exception("Inspector scrolling does not reveal lower controls");scroll.ScrollToTop();await Task.Delay(30);var grip=overlayGuides.Children.OfType<Border>().SelectMany(b=>((Grid)b.Child).Children.OfType<Thumb>()).FirstOrDefault();if(grip==null)throw new Exception("Missing canvas resize control");double oldWidth=Doc.Overlays[selectedOverlay].Width;grip.RaiseEvent(new DragStartedEventArgs(0,0));grip.RaiseEvent(new DragDeltaEventArgs(35,20));grip.RaiseEvent(new DragCompletedEventArgs(35,20,false));if(Doc.Overlays[selectedOverlay].Width<=oldWidth)throw new Exception("Canvas resize did not update sticker geometry");await SettleEffects();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","sticker-preview.png"));
   SelectEffect(Doc.Overlays.FindIndex(o=>o.Kind=="blur"));Seek(1);await SettleEffects();UI.SaveImage((FrameworkElement)Window.Content,Path.Combine(Media.Root,"bin","softening-preview.png"));Doc.Save(Path.Combine(folder,"ui-effects.dogscwin"));File.WriteAllText(Path.Combine(folder,"ui-results.txt"),"PASS: add/delete overlays, undo/redo, layer changes, native cursor controls, canvas resize, preview rendering, project save.\n");
   string preferenceKey=VideoCameraPreferenceKey;
   string fixtureKey=@"Software\DogSC.Windows.Tests\"+Guid.NewGuid().ToString("N");
   VideoCameraPreferenceKey=@"HKEY_CURRENT_USER\"+fixtureKey;
   try{
    RequireMcp(NewVideoCameraMode()=="pictureInPicture","initial overlay camera order");
    var clip=ProjectVideo.Probe(Path.Combine(folder,"export.mp4"));
    clip.Duration=Math.Min(clip.SourceDuration,Doc.Length);
    Doc.VideoClips.Add(clip);
    SelectVideoLayer(clip.Id,0);
    UI.Descendants<Button>(inspector).Single(b=>b.Name=="VideoLayerCameraOrder")
     .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    RequireMcp(Doc.VideoClips.Single(v=>v.Id==clip.Id).CameraMode=="videoInFront"&&
     NewVideoCameraMode()=="videoInFront","manual overlay order changes the clip and preference");
    History(false);
    RequireMcp(Doc.VideoClips.Single(v=>v.Id==clip.Id).CameraMode=="pictureInPicture"&&
     NewVideoCameraMode()=="videoInFront","undo restores the clip and preserves the manual preference");
    dirty=false;
    await Load(Path.Combine(folder,"ui-effects.dogscwin"));
    RequireMcp(Doc.VideoClips.All(v=>v.Id!=clip.Id)&&NewVideoCameraMode()=="videoInFront",
     "overlay camera order survives switching projects");
    ToggleMcp();
    RequireMcp(mcpPipe!=null,"B-roll MCP test listener opens");
    try{
     var start=new System.Diagnostics.ProcessStartInfo(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"DogSC.Mcp.exe")){
      UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
      StandardOutputEncoding=McpPipe.Utf8
     };
     using(var client=System.Diagnostics.Process.Start(start)){
      try{
       await McpExchange(client,"initialize",new {protocolVersion="2025-11-25"});
       await McpTestCall(client,"timeline_add_video",new {path=clip.Path,start=0d,cameraMode="hidden"});
       var explicitClip=Doc.VideoClips.Last();
       RequireMcp(explicitClip.CameraMode=="hidden"&&NewVideoCameraMode()=="videoInFront",
        "explicit MCP order applies only to the new clip");
       SelectVideoLayer(explicitClip.Id,0);
       RequireMcp(DeleteSelectedVideoLayer(),"remove explicit clip before adding with defaults");
       await McpTestCall(client,"timeline_add_video",new {path=clip.Path,start=0d});
       RequireMcp(Doc.VideoClips.Last().CameraMode=="videoInFront",
        "MCP uses the remembered manual order after deleting the previous clip");
       const string slot="<script type='application/json' id='dogsc-camera-slot'>"+
        "{\"x\":0.1,\"y\":0.2,\"width\":0.4,\"height\":0.5,\"aspect\":1.6,\"radius\":0.1,\"aboveGraphics\":false}</script>";
       const string originalHtml="<html><body>Shared before<script type='application/json' id='dogsc-sound'>"+
        "[{\"type\":\"tone\",\"at\":0,\"pitch\":440,\"duration\":0.2}]</script>"+slot+"</body></html>";
       string revisedHtml=originalHtml.Replace("Shared before","Shared after").Replace("440","880").Replace("\"x\":0.1","\"x\":0.2");
       string sharedId=Guid.NewGuid().ToString("N");
       var shared=new HtmlMotionClip{AssetId=sharedId,Name="Shared first",Html=originalHtml,Duration=.2,SourceDuration=.2};
       var sibling=new HtmlMotionClip{AssetId=sharedId,Name="Shared second",Html=originalHtml,Start=.3,Duration=.2,SourceDuration=.2};
       var independent=new HtmlMotionClip{AssetId=Guid.NewGuid().ToString("N"),Name="Independent",
        Html=originalHtml,Start=.6,Duration=.2,SourceDuration=.2};
       var originalScore=await MotionSoundtrack(new System.Collections.Generic.Dictionary<string,object>(),
        originalHtml,shared.Start,shared.SourceDuration,shared.Name,ParityRevision);
       var customScore=originalScore.Copy();
       customScore.Id=Guid.NewGuid().ToString("N");
       customScore.Start=sibling.Start;
       shared.CameraSlot=ReadMotionCameraSlot(originalHtml);
       sibling.CameraSlot=ReadMotionCameraSlot(originalHtml);
       sibling.CameraSlot["x"]=.3;
       sibling.CustomSoundtrack=true;
       shared.AudioId=originalScore.Id;
       sibling.AudioId=customScore.Id;
       Doc.AudioClips.AddRange(new[]{originalScore,customScore});
       Doc.MotionClips.AddRange(new[]{shared,sibling,independent});
       int history=undo.Count;
       await McpTestCall(client,"html_update",new {id=sharedId,html=revisedHtml});
       RequireMcp(Doc.MotionClips.Count(m=>m.AssetId==sharedId&&m.Html==revisedHtml)==2&&
        Doc.MotionClips.Single(m=>m.Id==independent.Id).Html==originalHtml&&undo.Count==history+1,
        "shared HTML update changes both instances in one undo and preserves the independent asset");
       await McpTestCall(client,"html_update",new {id=sharedId,html=revisedHtml});
       RequireMcp(undo.Count==history+1,"identical HTML update does not create an undo entry");
       var revisedScore=Doc.AudioClips.Single(a=>a.Id==originalScore.Id);
       RequireMcp(revisedScore.Path!=originalScore.Path&&File.Exists(revisedScore.Path)&&
        Doc.AudioClips.Single(a=>a.Id==customScore.Id).Path==customScore.Path,
        "HTML score revision regenerates following audio and preserves the custom track");
       RequireMcp(McpNumber(Doc.MotionClips.Single(m=>m.Id==shared.Id).CameraSlot,"x")==.2&&
        McpNumber(Doc.MotionClips.Single(m=>m.Id==sibling.Id).CameraSlot,"x")==.3,
        "HTML camera slot revision updates the default and preserves the manual override");
       var bin=Doc.Assets.Single(a=>a.Id==sharedId);
       RequireMcp(bin.Kind=="animation"&&File.ReadAllText(MotionAssetPath(Doc,Doc.MotionClips.First(m=>m.AssetId==sharedId)))==revisedHtml,
        "shared HTML revision is registered under one stable project media ID");
       string updatedProject=Path.Combine(folder,"shared-html.dogscwin");
       Doc.Save(updatedProject);
       var reopened=EditDocument.ReadProject(updatedProject);
       RequireMcp(File.ReadAllText(MotionAssetPath(reopened,reopened.MotionClips.First(m=>m.AssetId==sharedId)))==revisedHtml,
        "saved HTML media path resolves to the portable revision after reopening");
       History(false);
       RequireMcp(Doc.MotionClips.All(m=>m.Html==originalHtml)&&
        Doc.AudioClips.Single(a=>a.Id==originalScore.Id).Path==originalScore.Path&&
        McpNumber(Doc.MotionClips.Single(m=>m.Id==shared.Id).CameraSlot,"x")==.1,
        "one undo restores both shared instances and the original audio");
       const string placeHtml="<html><body>Place twice</body></html>";
       const string motionName="Placement parity";
       string staleRevision=ParityRevision;
       await McpTestCall(client,"html_create",new {name=motionName,html=placeHtml,placement="overlay",start=.1,duration=.2});
       var firstPlacement=Doc.MotionClips.Last();
       int placementHistory=undo.Count;
       await McpTestCall(client,"html_create",new {name=motionName,html=placeHtml,placement="overlay",start=.1,duration=.2});
       RequireMcp(undo.Count==placementHistory,"identical HTML placement retry is a no-op");
       await McpTestCall(client,"html_create",new {name=motionName,html=placeHtml,placement="overlay",start=.1,duration=.2,
        revision=staleRevision},true);
       await McpTestCall(client,"html_update",new {id=firstPlacement.AssetId,html=placeHtml,revision=staleRevision},true);
       RequireMcp(undo.Count==placementHistory&&Doc.MotionClips.Count(m=>m.AssetId==firstPlacement.AssetId)==1,
        "stale create and update retries leave undo and placement untouched");
       await McpTestCall(client,"html_create",new {name=motionName,html=placeHtml,placement="overlay",start=.4,duration=.2});
       RequireMcp(Doc.MotionClips.Last().AssetId==firstPlacement.AssetId&&
        Doc.Assets.Count(a=>a.Id==firstPlacement.AssetId)==1,"different placement reuses the animation asset");
       placementHistory=undo.Count;
       await McpTestCall(client,"html_create",new {name=motionName,html=revisedHtml,placement="overlay",start=.4,duration=.2},true);
       RequireMcp(undo.Count==placementHistory,"same name with changed HTML requires update or copy");
       await McpTestCall(client,"html_create",new {name=motionName,html=placeHtml,placement="overlay",start=.1,duration=.2,copy=true});
       var copy=Doc.MotionClips.Last();
       RequireMcp(copy.AssetId!=firstPlacement.AssetId&&copy.Name==motionName+" 2"&&
        MotionAssetPath(Doc,copy)!=MotionAssetPath(Doc,firstPlacement),"explicit HTML copy has independent name, ID and file");
      }finally{
       client.StandardInput.Close();
       if(!client.WaitForExit(2000))client.Kill();
      }
     }
    }finally{StopMcp();}
    string importedHtml=Path.Combine(folder,"manual-motion.html");
    File.WriteAllText(importedHtml,"<html><body style=\"margin:0;background:#ff00ff\">Manual motion<script type='application/json' id='dogsc-sound'>"+
     "[{\"type\":\"tone\",\"at\":0,\"pitch\":440,\"duration\":0.2}]</script></body></html>");
    await ImportProjectMediaManually(new[]{importedHtml});
    var imported=Doc.Assets.Single(a=>a.Name=="manual-motion");
    int manualHistory=undo.Count;
    await PlaceProjectMediaAt(imported.Id,.1);
    var placed=Doc.MotionClips.Last();
    RequireMcp(mcpPipe==null&&placed.AssetId==imported.Id&&placed.MainId==null&&placed.Start==.1&&
     File.Exists(Doc.AudioClips.Single(a=>a.Id==placed.AudioId).Path)&&undo.Count==manualHistory+1,
     "manual HTML placement reuses the imported asset and renders its sound without MCP");
    History(false);
    RequireMcp(Doc.MotionClips.All(m=>m.Id!=placed.Id)&&Doc.Assets.Any(a=>a.Id==imported.Id),
     "one undo removes placement and retains the imported library asset");
    double beforeInsert=Doc.Length;
    tab=ProjectMediaLibraryTab;
    BuildInspector();
    var card=LibraryDragData(ProjectMediaDragFormat,mcpSession,imported.Id);
    string dropId;
    double dropTime,top,bottom;
    bool videoOverlay;
    double dropX=.4/Doc.Length*timeline.Width;
    RequireMcp(ProjectMediaDropTarget(card,new Point(dropX,projectMediaDropTop+3*ProjectMediaDropRowHeight+3),
     out dropId,out dropTime,out top,out bottom,out videoOverlay)&&top!=RecordingLaneTop,
     "animation drop row resolves independently of the main track");
    RequireMcp(ProjectMediaDropTarget(card,new Point(dropX,RecordingLaneTop+3),
     out dropId,out dropTime,out top,out bottom,out videoOverlay)&&top==RecordingLaneTop&&Math.Abs(dropTime-.4)<1e-7,
     "animation main-track drop resolves at the pointer");
    await PlaceProjectMediaAt(dropId,dropTime,animationMain:top==RecordingLaneTop);
    var inserted=Doc.MotionClips.Last();
    RequireMcp(inserted.AssetId==imported.Id&&Doc.Cuts.Any(c=>c.Id==inserted.MainId)&&Doc.Length>beforeInsert&&
     Doc.AudioClips.Any(a=>a.Id==inserted.AudioId)&&undo.Count==manualHistory+1,
     "manual main-track HTML insertion extends the timeline and keeps the imported asset and soundtrack");
    string insertedProject=Path.Combine(folder,"manual-main-html.dogscwin");
    string insertedExport=Path.Combine(folder,"manual-main-html.mp4");
    string insertedPcm=Path.Combine(folder,"manual-main-html.pcm");
    Doc.Save(insertedProject);
    await Task.Run(()=>{
     var restored=EditDocument.ReadProject(insertedProject);
     restored.MotionClips.RemoveAll(m=>m.Id!=inserted.Id);
     restored.AudioClips.RemoveAll(a=>a.Id!=inserted.AudioId);
     const double rangeStart=.15,rangeEnd=.67;
     StudioRenderer.Export(restored,insertedExport,90,30,(_,message)=>{},System.Threading.CancellationToken.None,rangeStart:rangeStart,rangeEnd:rangeEnd);
     using(var frameBytes=new MemoryStream(StudioMedia.Frame(insertedExport,dropTime+.1-rangeStart,160)))
     using(var frame=new System.Drawing.Bitmap(frameBytes)){
      int magenta=0;
      for(int y=0;y<frame.Height;y++)
       for(int x=0;x<frame.Width;x++){
        var pixel=frame.GetPixel(x,y);
        if(pixel.R>170&&pixel.B>170&&pixel.G<80)magenta++;
       }
      RequireMcp(magenta>frame.Width*frame.Height/4,"exported main-track HTML frame contains the inserted magenta canvas");
     }
     StudioMedia.Run("-v error -n -i "+Media.Q(insertedExport)+" -map 0:a:0 -ac 1 -ar 48000 -f s16le "+
      Media.Q(insertedPcm),System.Threading.CancellationToken.None);
     var pcm=File.ReadAllBytes(insertedPcm);
     RequireMcp(SystemTone(pcm,dropTime-rangeStart,440)>.025&&SystemTone(pcm,.08,440)<.005,
      "exported main-track HTML tone starts within the inserted segment");
    });
    History(false);
    RequireMcp(Math.Abs(Doc.Length-beforeInsert)<1e-8&&Doc.MotionClips.All(m=>m.Id!=inserted.Id)&&
     Doc.AudioClips.All(a=>a.Id!=inserted.AudioId),"one undo removes inserted HTML and its soundtrack");
    File.AppendAllText(Path.Combine(folder,"ui-results.txt"),
     "PASS: B-roll inspector camera order, undo, preference across projects, MCP override and default after deletion.\nPASS: shared HTML asset update, independent asset, following and custom audio and camera slots, no-op and undo.\nPASS: HTML placement reuse, stale retry rejection, name conflict and independent copy.\nPASS: manual HTML overlay and main-track placement, portable reopen, MP4 pixels and tone, and undo.\n");
   }finally{
    VideoCameraPreferenceKey=preferenceKey;
    Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(fixtureKey,false);
   }
  }finally{dirty=false;}}
 }
}
