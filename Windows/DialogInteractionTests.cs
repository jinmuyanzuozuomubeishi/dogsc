using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using DogSC.Windows;

namespace DogSC.Replica {
 static class DialogTestDriver {
  public static void WithCard(Action open,Action<AppDialogWindow> answer){Exception failure=null;bool answered=false;var timer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(90)};timer.Tick+=(s,e)=>{var card=Application.Current.Windows.OfType<AppDialogWindow>().FirstOrDefault(w=>w.IsLoaded);if(card==null)return;timer.Stop();answered=true;try{answer(card);}catch(Exception ex){failure=ex;card.Close();}};timer.Start();try{open();}finally{timer.Stop();}if(failure!=null)throw failure;if(!answered)throw new Exception("Expected product dialog did not appear");}
  public static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
  public static void Escape(UIElement target){target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(target),0,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent});}
  public static ColorPalette FindPalette(){foreach(HwndSource source in PresentationSource.CurrentSources.OfType<HwndSource>()){var found=Find<ColorPalette>(source.RootVisual);if(found!=null)return found;}return null;}
  static T Find<T>(DependencyObject node) where T:DependencyObject {if(node==null)return null;if(node is T)return (T)node;for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){var result=Find<T>(VisualTreeHelper.GetChild(node,i));if(result!=null)return result;}return null;}
 }
 public partial class Studio {
  static byte[] CropPreviewPixels(System.Windows.Media.Imaging.BitmapSource image){
   if(image==null)throw new Exception("Crop preview did not render");
   int stride=(image.PixelWidth*image.Format.BitsPerPixel+7)/8;
   var pixels=new byte[stride*image.PixelHeight];
   image.CopyPixels(pixels,stride,0);return pixels;
  }
  async Task VerifyCropMonitor(string folder){
   string baseline=Doc.Serialize();var undoBefore=undo.Count;
   BeginRecordingCrop(Doc.Cuts[0]);
   var ratio=inspector.Children.OfType<ComboBox>().Single(box=>Equals(box.Tag,"crop-aspect"));ratio.SelectedIndex=3;
   var toggle=inspector.Children.OfType<Button>().Single(b=>Equals(b.Tag,"crop-monitor"));
   DialogTestDriver.Click(toggle);await SettleEffects();
   var draft=ActiveRecordingCrop;var original=draft.Crop.Copy();
   var handles=cropGuideLayer.Children.OfType<System.Windows.Controls.Primitives.Thumb>().ToArray();
   if(!draft.SourceView||handles.Length!=9)throw new Exception("Crop source preview must expose nine interactive grips");
   var corner=handles.Single(t=>(Point)t.Tag==new Point(1,1));
   corner.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
   corner.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(-50,-75){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
   corner.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(-50,-75,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
   var moved=draft.Crop;
   if(moved.Width>=original.Width||Math.Abs(moved.X-original.X)>.00001||Math.Abs(moved.Y-original.Y)>.00001||
    Math.Abs(moved.Width*640/(moved.Height*360)-9d/16)>.00001||moved.X+moved.Width>1||moved.Y+moved.Height>1||
    undo.Count!=undoBefore||!SameProjectJson(Doc.Serialize(),baseline))
    throw new Exception("Dragging a locked corner must preserve aspect and opposite corner in an uncommitted draft");
   UI.SaveImage(Find<Grid>("Stage"),Path.Combine(folder,"crop-frame-locked.png"));
   toggle=inspector.Children.OfType<Button>().Single(b=>Equals(b.Tag,"crop-monitor"));DialogTestDriver.Click(toggle);
   await SettleEffects();
   if(draft.SourceView||cropGuideLayer.Children.Count!=0)throw new Exception("Output preview must hide crop guides");
   VerifyCropCommitButton();
   if(undo.Count!=undoBefore+1||Math.Abs(Doc.CropAt(0).Width-moved.Width)>.00001)
    throw new Exception("Dragging and applying must create one reversible crop edit");
   History(false);
   if(!SameProjectJson(Doc.Serialize(),baseline))throw new Exception("Undo must restore the original crop after dragging");
   BeginRecordingCrop(Doc.Cuts[0]);toggle=inspector.Children.OfType<Button>().Single(b=>Equals(b.Tag,"crop-monitor"));
   DialogTestDriver.Click(toggle);await SettleEffects();DialogTestDriver.Escape(Window);
   if(ActiveRecordingCrop!=null||cropGuideLayer.Children.Count!=0||!SameProjectJson(Doc.Serialize(),baseline))
    throw new Exception("Esc must remove the crop guide without changing the project");
  }
  void VerifyRecordingLibraryCrop(string folder){
   var media=CreateRecordingCut(StudioMedia.Import(Doc.Source));
   var one=new RecordingAsset{Name="Recording A",Source=media.CopyRange(0,.5)};
   var two=new RecordingAsset{Name="Recording B",Source=media.CopyRange(0,.5)};
   var unused=new RecordingAsset{Name="Unused",Source=media.CopyRange(0,.5)};
   Doc.Recordings.AddRange(new[]{one,two,unused});
   var a=one.Source.CopyRange(0,.5);a.RecordingAssetId=one.Id;
   var b=two.Source.CopyRange(0,.5);b.RecordingAssetId=two.Id;
   Doc.Cuts=new[]{a,b}.ToList();Doc.Style.Crop=new CanvasCrop();Changed();
   Seek(.75);OpenRecordingLibrary();
   if(inspector.Children.OfType<Button>().Any(button=>Equals(button.Tag,"crop-recording:"+unused.Id)))
    throw new Exception("The library must not target an unplaced recording");
   var entry=inspector.Children.OfType<Button>().Single(button=>Equals(button.Tag,"crop-recording:"+one.Id));
   DialogTestDriver.Click(entry);
   if(ActiveRecordingCrop==null||ActiveRecordingCrop.CutId!=a.Id||Doc.CutAt(position).Id!=a.Id)
    throw new Exception("Recording-library crop must find the requested source rather than the current or same-file source");
   UI.Descendants<TextBox>(inspector).First().Text="96";
   VerifyCropCommitButton();
   if(Math.Abs(Doc.CropAt(.25).X-.15)>.00001||Doc.CropAt(.75).X!=0||
    !Doc.RecordingCrops.ContainsKey(EditDocument.RecordingCropKey(one)))
    throw new Exception("Crop scope must isolate two recordings that reuse the same media");
   string saved=Path.Combine(folder,"recording-library-crop.dogscwin");
   Doc.Save(saved);
   var reopened=EditDocument.ReadProject(saved);
   if(Math.Abs(reopened.CropAt(.25).X-.15)>.00001||reopened.CropAt(.75).X!=0)
    throw new Exception("Recording scope isolation must survive save/reopen");
   History(false);
   if(Doc.CropAt(.25).X!=0||Doc.CropAt(.75).X!=0)
    throw new Exception("One undo must clear the crop initiated from the recording library");
  }
  async Task VerifyCropDragExport(string folder){
   string source=Path.Combine(folder,"crop-red-blue-source.mp4");
   await Task.Run(()=>StudioMedia.Run("-v error -n -f lavfi -i color=c=red:s=640x360:r=30:d=1,drawbox=x=320:y=0:w=320:h=360:color=blue:t=fill -an -c:v libx264 "+Media.Q(source),CancellationToken.None));
   dirty=false;await Load(source);Doc.Style.AutoZoom=false;
   BeginRecordingCrop(Doc.Cuts[0]);
   DialogTestDriver.Click(inspector.Children.OfType<Button>().Single(b=>Equals(b.Tag,"crop-monitor")));
   await SettleEffects();
   var edge=cropGuideLayer.Children.OfType<System.Windows.Controls.Primitives.Thumb>().Single(t=>(Point)t.Tag==new Point(-1,0));
   var stage=Find<Grid>("Stage");double dx=Math.Min(stage.ActualWidth,stage.ActualHeight*16d/9)*.6;
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(dx,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(dx,0,true){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
   if(Math.Abs(ActiveRecordingCrop.Crop.X)>.00001)throw new Exception("A cancelled grip gesture must restore its starting crop");
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragStartedEventArgs(0,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragStartedEvent});
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(dx,0){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
   edge.RaiseEvent(new System.Windows.Controls.Primitives.DragCompletedEventArgs(dx,0,false){RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragCompletedEvent});
   if(Math.Abs(ActiveRecordingCrop.Crop.X-.6)>.00001)throw new Exception("Free crop drag must land at 60% of the source frame");
   VerifyCropCommitButton();
   string project=Path.Combine(folder,"crop-red-blue.dogscwin"),mp4=Path.Combine(folder,"crop-drag-output.mp4");
   Doc.Save(project);
   var reopened=EditDocument.ReadProject(project);
   if(Math.Abs(reopened.CropAt(0).X-.6)>.00001)throw new Exception("Dragged crop must survive project reopen");
   await Task.Run(()=>{
    StudioRenderer.Export(reopened,mp4,90,30,(_,message)=>{},CancellationToken.None);
    using(var bytes=new MemoryStream(StudioMedia.Frame(mp4,.5,160)))
    using(var frame=new System.Drawing.Bitmap(bytes)){
     foreach(double x in new[]{.4,.5,.6}){
      var color=frame.GetPixel((int)(frame.Width*x),frame.Height/2);
      if(color.B<170||color.R>65)throw new Exception("Crop drag export must show only the blue source region");
     }
    }
   });
  }
  async Task VerifyRecordingCropDialog(){
   await SettleEffects();
   var initialPixels=CropPreviewPixels(preview.Source as System.Windows.Media.Imaging.BitmapSource);
   string baseline=Doc.Serialize();int steps=undo.Count;long rev=mcpRevision;bool initiallyDirty=dirty;
   BeginRecordingCrop(Doc.Cuts[0]);
   var inputs=UI.Descendants<TextBox>(inspector).ToArray();
   if(inputs.Length!=4)throw new Exception("Crop inspector must expose all four source margins");
   var ratio=inspector.Children.OfType<ComboBox>().Single(box=>Equals(box.Tag,"crop-aspect"));
   ratio.SelectedIndex=3;
   var portrait=ActiveRecordingCrop.Crop;
   var readout=inspector.Children.OfType<TextBlock>().Single(block=>Equals(block.Tag,"crop-size"));
   if(Math.Abs(portrait.Width*640/(portrait.Height*360)-9d/16)>.00001||readout.Text!="203 × 360 px")
    throw new Exception("Portrait preset must use the source-pixel ratio and readout");
   inputs=UI.Descendants<TextBox>(inspector).ToArray();
   inputs[0].Text="77";inputs[2].Text="29";
   ratio=inspector.Children.OfType<ComboBox>().Single(box=>Equals(box.Tag,"crop-aspect"));
   if(ActiveRecordingCrop==null||ActiveRecordingCrop.Aspect!=0||ratio.SelectedIndex!=0||
    Math.Abs(ActiveRecordingCrop.Crop.X-77d/640)>.0001||
    !SameProjectJson(Doc.Serialize(),baseline)||mcpRevision!=rev||undo.Count!=steps||dirty!=initiallyDirty)
    throw new Exception("Crop draft must preview without mutating the editable project");
   await SettleEffects();
   if(CropPreviewPixels(preview.Source as System.Windows.Media.Imaging.BitmapSource).SequenceEqual(initialPixels))
    throw new Exception("Crop draft must change the actual paused preview");
   DialogTestDriver.Escape(Window);
   await SettleEffects();
   if(!CropPreviewPixels(preview.Source as System.Windows.Media.Imaging.BitmapSource).SequenceEqual(initialPixels))
    throw new Exception("Cancelling crop must restore the actual paused preview");
   if(ActiveRecordingCrop!=null||!SameProjectJson(Doc.Serialize(),baseline)||mcpRevision!=rev||undo.Count!=steps)
    throw new Exception("Escape must discard the entire crop draft");
   BeginRecordingCrop(Doc.Cuts[0]);
   inputs=UI.Descendants<TextBox>(inspector).ToArray();inputs[0].Text="77";inputs[2].Text="29";
   Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(Window),0,Key.Enter){RoutedEvent=Keyboard.PreviewKeyDownEvent});
   if(ActiveRecordingCrop!=null||undo.Count!=steps+1||mcpRevision!=rev+1||
    Math.Abs(Doc.CropAt(0).X-77d/640)>.0001||Math.Abs(Doc.CropAt(0).Y-29d/360)>.0001)
    throw new Exception("Applying all crop margins must be a single undo step");
   History(false);
   if(!SameProjectJson(Doc.Serialize(),baseline))throw new Exception("Undo must restore the original crop");
   BeginRecordingCrop(Doc.Cuts[0]);rev=mcpRevision;steps=undo.Count;
   FinishRecordingCrop(true);
   if(mcpRevision!=rev||undo.Count!=steps)throw new Exception("Confirming an unchanged draft must not create an edit");
   if(!SplitCutAt(1))throw new Exception("Crop scope fixture could not split the source");
   BeginRecordingCrop(Doc.Cuts[0]);
   var pinned=ActiveRecordingCrop.CutId;
   SelectPrimaryFromTimeline(1,ModifierKeys.Alt,1.5);
   BeginRecordingCrop(Doc.Cuts[1]);
   Window.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(Window),0,Key.Q){RoutedEvent=Keyboard.PreviewKeyDownEvent});
   if(Doc.Cuts.Count!=2||ActiveRecordingCrop.CutId!=pinned||Doc.CutAt(position).Id!=pinned)
    throw new Exception("Changing clips or editing shortcuts must not silently replace the crop target");
   UI.Descendants<TextBox>(inspector).First().Text="64";
   VerifyCropCommitButton();
   if(Doc.Cuts.Any(c=>c.Crop!=null)||Math.Abs(Doc.CropAt(.25).X-.1)>.0001||Math.Abs(Doc.CropAt(1.25).X-.1)>.0001)
    throw new Exception("Recording crop must affect both occurrences without creating overrides");
   BeginRecordingCrop(Doc.Cuts[0]);
   var segment=UI.Descendants<Button>(inspector).Single(b=>Equals(b.Content,EditorLanguage.T("仅此片段")));
   DialogTestDriver.Click(segment);
   UI.Descendants<TextBox>(inspector).First().Text="128";
   VerifyCropCommitButton();
   if(Doc.Cuts[0].Crop==null||Doc.Cuts[1].Crop!=null||Math.Abs(Doc.CropAt(.25).X-.2)>.0001||Math.Abs(Doc.CropAt(1.25).X-.1)>.0001)
    throw new Exception("The selected-only crop must not affect a second occurrence of the same recording");
   History(false);History(false);History(false);
   if(!SameProjectJson(Doc.Serialize(),baseline))throw new Exception("Undo must restore both crop scopes and original cut");
  }
  void VerifyCropCommitButton(){
   DialogTestDriver.Click(inspector.Children.OfType<Button>().Single(b=>Equals(b.Tag,"crop-apply")));
  }
  public async Task VerifyDialogInteractions(string folder){
   Directory.CreateDirectory(folder);string source=Path.Combine(folder,"source.mp4");await Task.Run(()=>StudioMedia.Run("-v error -y -loop 1 -i "+Media.Q(Path.GetFullPath(Path.Combine(Media.Root,"../Resources/Onboarding/SoftLight.png")))+" -t 2 -vf scale=640:360 -r 30 -c:v libx264 -preset ultrafast -pix_fmt yuv420p "+Media.Q(source),CancellationToken.None));await Load(source);Doc.Name="Soft Light";Doc.Style.Background="solid";Doc.Style.ColorA="#8FD7D4";Doc.Style.AutoZoom=false;Window.Width=1320;Window.Height=880;tab="画面";frameTab="背景";BuildInspector();await SettleEffects();
   await VerifyRecordingCropDialog();
   await VerifyCropMonitor(folder);
   string original=Doc.Name;
   DialogTestDriver.WithCard(Rename,card=>{if(!card.Actions["save"].IsDefault||!card.Actions["cancel"].IsCancel||card.Input.SelectionLength!=original.Length)throw new Exception("Rename entry/default/focus failed");UI.SaveImage((FrameworkElement)card.Content,Path.Combine(folder,"rename.png"));card.Input.Text="   ";if(card.Actions["save"].IsEnabled)throw new Exception("Blank project name accepted");DialogTestDriver.Escape(card);});if(Doc.Name!=original)throw new Exception("Cancelled rename changed project");
   DialogTestDriver.WithCard(Rename,card=>{card.Input.Text="  Soft Light Demo  ";DialogTestDriver.Click(card.Actions["save"]);});if(Doc.Name!="Soft Light Demo")throw new Exception("Rename did not trim/apply");History(false);if(Doc.Name!=original)throw new Exception("Rename undo failed");History(true);if(Doc.Name!="Soft Light Demo")throw new Exception("Rename redo failed");
   bool discard=true;DialogTestDriver.WithCard(()=>discard=MayDiscard(),card=>{UI.SaveImage((FrameworkElement)card.Content,Path.Combine(folder,"save-changes.png"));DialogTestDriver.Escape(card);});if(discard||!dirty)throw new Exception("Escape discarded unsaved project");
   DialogTestDriver.WithCard(()=>discard=MayDiscard(),card=>card.Close());if(discard||!dirty)throw new Exception("Close discarded unsaved project");
   DialogTestDriver.WithCard(()=>discard=MayDiscard(),card=>DialogTestDriver.Click(card.Actions["discard"]));if(!discard)throw new Exception("Explicit discard not accepted");
   FilePath=Path.Combine(folder,"saved.dogscwin");DialogTestDriver.WithCard(()=>discard=MayDiscard(),card=>DialogTestDriver.Click(card.Actions["save"]));if(!discard||dirty||!File.Exists(FilePath)||EditDocument.Deserialize(File.ReadAllText(FilePath)).Name!=Doc.Name)throw new Exception("Save decision failed");
   string originalColor=Doc.Style.ColorA;var picker=UI.Descendants<Button>(inspector).Single(b=>(string)b.Tag=="color-picker:颜色");DialogTestDriver.Click(picker);await Task.Delay(150);var palette=DialogTestDriver.FindPalette();if(palette==null)throw new Exception("Palette did not open");palette.HexInput.Text="#EDA647";palette.HexInput.Text="#8fd";if(Doc.Style.ColorA!="#88FFDD")throw new Exception("Palette live hex preview failed");palette.HexInput.Text="oops";if(Doc.Style.ColorA!="#88FFDD")throw new Exception("Invalid palette color applied");palette.HexInput.Text="#EDA647";await SettleEffects();UI.SaveImage(palette,Path.Combine(folder,"color-palette.png"));DialogTestDriver.Escape(palette);await Task.Delay(100);if(!(Keyboard.FocusedElement is Button)||(string)((Button)Keyboard.FocusedElement).Tag!="color-picker:颜色")throw new Exception("Palette close did not restore inspector focus");History(false);if(Doc.Style.ColorA!=originalColor)throw new Exception("Palette session was not grouped into one undo command");History(true);if(Doc.Style.ColorA!="#EDA647")throw new Exception("Palette redo failed");
   dark=true;PolishedTheme();DialogTestDriver.WithCard(()=>AppDialogs.Notice(Window,"操作失败","当前文件无法打开，请确认文件仍位于原来的目录。"),card=>{UI.SaveImage((FrameworkElement)card.Content,Path.Combine(folder,"notice-dark.png"));DialogTestDriver.Escape(card);});
   var recorder=new RecorderWindow(this);recorder.Show();await Task.Delay(80);DialogTestDriver.WithCard(()=>AppDialogs.Notice(recorder,"正在录制","请先停止录制，素材保存完成后再关闭。"),card=>{var screen=System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(recorder).Handle).WorkingArea;var matrix=PresentationSource.FromVisual(recorder).CompositionTarget.TransformFromDevice;var area=new Rect(matrix.Transform(new Point(screen.Left,screen.Top)),matrix.Transform(new Point(screen.Right,screen.Bottom)));if(card.Top<area.Top||card.Top+card.ActualHeight>area.Bottom||card.Left<area.Left||card.Left+card.ActualWidth>area.Right)throw new Exception("Bottom toolbar dialog extends offscreen");if(((SolidColorBrush)card.FindResource("Accent")).Color!=((SolidColorBrush)UI.Brush("#343638")).Color)throw new Exception("Light recorder inherited dark dialog accent");UI.SaveImage((FrameworkElement)card.Content,Path.Combine(folder,"recorder-notice.png"));DialogTestDriver.Escape(card);});recorder.Close();
   var project=Find<Button>("ProjectMenu");project.Focus();project.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(project),0,Key.Down){RoutedEvent=Keyboard.PreviewKeyDownEvent});await Task.Delay(100);var menu=project.ContextMenu;if(menu==null||!menu.IsOpen||menu.Resources!=Window.Resources)throw new Exception("Keyboard menu entry or dark resources failed");if(((MenuItem)menu.Items[1]).InputGestureText!="Ctrl+S")throw new Exception("Menu shortcut missing");UI.SaveImage(menu,Path.Combine(folder,"project-menu-dark.png"));menu.IsOpen=false;dark=false;PolishedTheme();Ratios();await Task.Delay(80);var ratio=Find<Button>("Ratio").ContextMenu;if(ratio.Items.OfType<MenuItem>().Count(i=>i.IsChecked)!=1)throw new Exception("Aspect ratio menu selection missing");UI.SaveImage(ratio,Path.Combine(folder,"ratio-menu.png"));ratio.IsOpen=false;
   var slider=UI.Descendants<Slider>(inspector).FirstOrDefault();if(slider!=null){slider.Focus();double time=position;slider.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(slider),0,Key.Right){RoutedEvent=Keyboard.PreviewKeyDownEvent});if(position!=time)throw new Exception("Focused slider arrow moved playhead");}
   var export=new ExportWindow(this,Doc,preview.Source);export.Show();await Task.Delay(100);await export.VerifyExportInteractions(folder,this);await VerifyCropDragExport(folder);VerifyRecordingLibraryCrop(folder);dirty=false;File.WriteAllText(Path.Combine(folder,"dialog-results.txt"),"PASS: crop monitor grips, aspect-locked drag and free-drag MP4, Enter apply, same-file recording library isolation and crop target pinning, crop aspect preset, exact pixel margins, draft preview, recording versus occurrence scopes and one-step undo; rename cancel/blank/trim and undo/redo; unsaved Escape/close/discard/save; palette live preview, invalid hex, one undo/redo; dark dialog/menu, keyboard menu entry and ratio selection; export validation, cancellation/retry/close and completed actions.\n");
  }
 }
 public partial class ExportWindow {
  public async Task VerifyExportInteractions(string folder,Studio studio){
   outputFolder=folder;fileName.Text="bad:name";DialogTestDriver.WithCard(BeginExport,card=>DialogTestDriver.Click(card.Actions["ok"]));if(cancellation!=null)throw new Exception("Invalid filename began export");
   string sentinel=Path.Combine(folder,"existing.mp4");File.WriteAllText(sentinel,"keep existing video");fileName.Text="existing";DialogTestDriver.WithCard(BeginExport,card=>DialogTestDriver.Escape(card));if(File.ReadAllText(sentinel)!="keep existing video")throw new Exception("Existing file overwritten");
   fileName.Text="cancelled";BeginExport();CancelOrOpen();var watch=System.Diagnostics.Stopwatch.StartNew();while(cancellation!=null&&watch.Elapsed.TotalSeconds<20)await Task.Delay(60);if(cancellation!=null||done||!panel.IsEnabled||!start.IsEnabled||!cancel.IsEnabled||File.Exists(Path.Combine(folder,"cancelled.mp4"))||Directory.GetDirectories(folder,".dogsc-*").Length!=0)throw new Exception("Cancel failed to restore UI or clean partial export");
   outputHeight=360;outputFps=6;fileName.Text="finished";BeginExport();watch.Restart();while(cancellation!=null&&watch.Elapsed.TotalSeconds<45)await Task.Delay(60);if(cancellation!=null||!done||!File.Exists(completedOutput)||!IsVisible||(string)cancel.Content!="打开文件夹")throw new Exception("Export retry/completion actions failed");UI.SaveImage((FrameworkElement)Content,Path.Combine(folder,"export-complete.png"));Close();
   var closing=new ExportWindow(studio,doc,null);closing.outputFolder=folder;closing.fileName.Text="closed";closing.Show();closing.BeginExport();closing.Close();watch.Restart();while(closing.cancellation!=null&&watch.Elapsed.TotalSeconds<20)await Task.Delay(60);if(closing.cancellation!=null||closing.IsVisible||File.Exists(Path.Combine(folder,"closed.mp4")))throw new Exception("Closing active export did not cancel and dismiss");
  }
 }
}
