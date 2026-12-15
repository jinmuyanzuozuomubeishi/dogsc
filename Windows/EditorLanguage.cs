using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

namespace DogSC.Replica {
 internal static class EditorLanguage {
  // Exact matching labels from the frozen Mac English locale (MIT), plus Windows-specific labels.
  static readonly Dictionary<string,string> en=new Dictionary<string,string>(StringComparer.Ordinal){
   {"\u590d\u5236\u7247\u6bb5","Copy Clip"},
   {"\u7c98\u8d34\u7247\u6bb5","Paste Clip"},
   {"\u7c98\u8d34\u5c5e\u6027","Paste Attributes"},
   {"DogSC \u00b7 \u5f55\u5236","DogSC \u00b7 Recording"},
   {"\u4e0d\u4fdd\u5b58","Don't Save"},
   {"\u4fdd\u5b58\u9879\u76ee\u4fee\u6539\uff1f","Save changes to this project?"},
   {"\u505c\u6b62\u5f55\u5236\u540e\u5c06\u6062\u590d\u5907\u5fd8\u5f55","Notes will return when recording stops"},
   {"\u505c\u6b62\u5f55\u5236\u540e\u81ea\u52a8\u4fdd\u5b58\u5230\u9879\u76ee","Save to the project after recording stops"},
   {"\u5173\u95ed\u5f55\u5236\u6d6e\u6761","Close recording bar"},
   {"\u5e27\u7387\u5df2\u8bbe\u7f6e\uff0c\u4f46\u672a\u80fd\u4fdd\u5b58\u504f\u597d","Frame rate set; the preference could not be saved"},
   {"\u5f55\u5236\u76ee\u6807\u5e27\u7387\uff08FPS\uff09","Target recording frame rate (FPS)"},
   {"3D \u503e\u659c","3D Tilt"},
   {"\u4e0a\u4e0b\u63a7\u5236 X \u00b7 \u5de6\u53f3\u63a7\u5236 Y","Vertical controls X \u00b7 Horizontal controls Y"},
   {"\u4e0d\u900f\u660e\u5ea6","Opacity"},
   {"\u4ec5\u81ea\u5df1\u53ef\u89c1","Only visible to you"},
   {"\u4ec5\u97f3\u9891","Audio Only"},
   {"\u4f4d\u7f6e","Position"},
   {"\u4f4d\u7f6e\u4e0e\u5927\u5c0f","Position & size"},
   {"\u4f4d\u7f6e\u4e0e\u5c3a\u5bf8","Position & Size"},
   {"\u4f53\u79ef\u4f18\u5148","Smaller File"},
   {"\u4f7f\u7528\u9879\u76ee\u97f3\u91cf","Reset to Project Audio"},
   {"\u4fdd\u5b58","Save"},
   {"\u4fdd\u5b58\u5230","Save to"},
   {"\u4fdd\u5b58\u5e03\u5c40\u9884\u8bbe","Save Layout Preset"},
   {"\u4fdd\u5b58\u6837\u5f0f","Save Style"},
   {"\u4fdd\u5b58\u9879\u76ee","Save Project"},
   {"\u5149\u6807","Cursor"},
   {"\u5149\u6807\u521a\u5ea6","Cursor Stiffness"},
   {"\u5149\u6807\u8d28\u91cf","Cursor Mass"},
   {"\u5149\u6807\u963b\u5c3c","Cursor Damping"},
   {"\u5168\u5c4f","Full Screen"},
   {"\u5168\u5c4f\u6444\u50cf\u5934","Full-Screen Camera"},
   {"\u5168\u7247","Entire Project"},
   {"\u5168\u90e8","All"},
   {"\u5173\u95ed","Close"},
   {"\u5173\u95ed MCP \u7f16\u8f91","Disable MCP Editing"},
   {"\u5173\u95ed\u8c03\u8272\u9762\u677f","Close Color Palette"},
   {"\u5185\u5bb9\u5706\u89d2","Content Corners"},
   {"\u5199\u4e0b\u6216\u7c98\u8d34\u8981\u8bb2\u7684\u5185\u5bb9\u2026","Write or paste your talking points\u2026"},
   {"\u51fa\u5165\u573a","Entrance & Exit"},
   {"\u5206\u8fa8\u7387","Resolution"},
   {"\u5207\u6362\u5230\u9605\u8bfb\uff0c\u907f\u514d\u8bef\u6539\u6587\u7a3f","Read without accidentally editing your script"},
   {"\u5217\u8868","List"},
   {"\u521d\u59cb\u72b6\u6001","Initial State"},
   {"\u5220\u9664","Delete"},
   {"\u5220\u9664\u5c4f\u5e55 3D","Delete Screen 3D"},
   {"\u5220\u9664\u8fd9\u6761\u5b57\u5e55","Delete This Subtitle"},
   {"\u5229\u843d","Crisp"},
   {"\u52a0\u7c97","Bold"},
   {"\u52a8\u6001","Dynamic"},
   {"\u52a8\u6548","Motion"},
   {"\u52a8\u753b\u65f6\u95f4","Animation Timing"},
   {"\u533a\u57df","Area"},
   {"\u539f\u59cb","Original"},
   {"\u539f\u59cb\u6bd4\u4f8b","Original Aspect"},
   {"\u539f\u59cb\u7d20\u6750","Source"},
   {"\u53d6\u6d88","Cancel"},
   {"\u53d6\u6d88\u5bfc\u51fa","Cancel Export"},
   {"\u53e0\u52a0\u89c6\u9891","Video overlay"},
   {"\u53e6\u5b58\u4e3a\u2026","Save As\u2026"},
   {"\u53ef\u76f4\u63a5\u5728\u753b\u9762\u4e2d\u62d6\u52a8","Drag directly in the preview"},
   {"\u542f\u7528 MCP \u7f16\u8f91","Enable MCP Editing"},
   {"\u5438\u9644","Snap"},
   {"\u56fe\u6848\u5927\u5c0f","Pattern Size"},
   {"\u56fe\u7247","Image"},
   {"\u5706\u4f53","Rounded"},
   {"\u5706\u5f62","Circle"},
   {"\u5706\u89d2","Corner Radius"},
   {"\u5706\u89d2\u3001\u63cf\u8fb9\u4e0e\u9634\u5f71","Corners, Border & Shadow"},
   {"\u5706\u89d2\u77e9\u5f62","Rounded Rectangle"},
   {"\u5728\u64ad\u653e\u5934\u5207\u6362\u5e03\u5c40","Switch Layout at Playhead"},
   {"\u5728\u64ad\u653e\u5934\u6dfb\u52a0\u5b57\u5e55","Add Subtitle at Playhead"},
   {"\u573a\u666f\u9884\u8bbe","Scene Preset"},
   {"\u58c1\u7eb8","Wallpaper"},
   {"\u58f0\u97f3","Audio"},
   {"\u5907\u5fd8\u5f55","Memo"},
   {"\u5907\u5fd8\u5f55\u80cc\u666f\u4e0d\u900f\u660e\u5ea6","Memo background opacity"},
   {"\u5916\u63cf\u8fb9","Outer Border"},
   {"\u5916\u89c2","Appearance"},
   {"\u5927\u5c0f","Size"},
   {"\u59cb\u7ec8\u9690\u85cf","Always Hide"},
   {"\u5b57\u4f53","Font"},
   {"\u5b57\u5e55","Subtitles"},
   {"\u5b57\u5e55\u6837\u5f0f","Subtitle style"},
   {"\u5b8c\u6210","Done"},
   {"\u5bbd","Width"},
   {"\u5bbd\u5ea6","Width"},
   {"\u5bfc\u5165 SRT","Import SRT"},
   {"\u5bfc\u5165\u7d20\u6750\u2026","Import Media\u2026"},
   {"\u5bfc\u5165\u8d34\u56fe\u2026","Import Sticker\u2026"},
   {"\u5bfc\u51fa","Export"},
   {"\u5bfc\u51fa\u4f5c\u54c1","Export Project"},
   {"\u5bfc\u51fa\u5185\u5bb9","Export Content"},
   {"\u5bfc\u51fa\u539f\u6587 / \u8bd1\u6587 SRT","Export Original / Translation SRT"},
   {"\u5bfc\u51fa\u5b8c\u6210","Export Complete"},
   {"\u5c45\u4e2d","Center"},
   {"\u5c4f\u5e55","Screen"},
   {"\u5c4f\u5e55 3D","Screen 3D"},
   {"\u5c4f\u5e55 3D \u7247\u6bb5","Screen 3D Clip"},
   {"\u5c4f\u5e55\u5f55\u5236","Screen Recording"},
   {"\u5de5\u7a0b\u767d\u7f51\u683c","Engineering White Grid"},
   {"\u5df2\u5173\u95ed","Off"},
   {"\u5e03\u5c40","Layout"},
   {"\u5e27\u7387","Frame Rate"},
   {"\u5e73\u6ed1","Smooth"},
   {"\u5e73\u9762\u65cb\u8f6c","In-Plane Rotation"},
   {"\u5e73\u9762\u65cb\u8f6c\u4e0e\u900f\u89c6","Z Rotation & Perspective"},
   {"\u5e94\u7528","Apply"},
   {"\u5e94\u7528\u573a\u666f\u9884\u8bbe","Apply Scene Preset"},
   {"\u5efa\u7b51\u6781\u7b80\u70b9","Architectural Dots"},
   {"\u5f00\u573a","Opening"},
   {"\u5f00\u59cb\u5bfc\u51fa\u89c6\u9891","Export Video"},
   {"\u5f00\u59cb\u5bfc\u51fa\u97f3\u9891","Export Audio"},
   {"\u5f00\u59cb\u5f55\u5236","Start Recording"},
   {"\u5f20\u5f00\u624b","Open Hand"},
   {"\u5f39\u51fa","Pop"},
   {"\u5f39\u6027\u53cc\u73af","Spring Double Ring"},
   {"\u5f3a\u5ea6","Intensity"},
   {"\u5f52\u96f6","Reset"},
   {"\u5f53\u524d","Current"},
   {"\u5f53\u524d\u7247\u6bb5","Current Clip"},
   {"\u5f53\u524d\u7247\u6bb5\u6df7\u97f3","Selected Clip Audio"},
   {"\u5f53\u524d\u753b\u9762","Current Frame"},
   {"\u5f55\u5236","Recording"},
   {"\u5f55\u5236\u65f6\u4e5f\u663e\u793a\u6444\u50cf\u5934\u9884\u89c8","Show camera preview while recording"},
   {"\u5f55\u5c4f\u865a\u5316","Screen Blur"},
   {"\u5feb\u901f","Fast"},
   {"\u6062\u590d\u4f4d\u7f6e\u4e0e\u5927\u5c0f","Reset Position and Size"},
   {"\u6211\u7684\u6444\u50cf\u5934\u5e03\u5c40\u9884\u8bbe","My Camera Layout Presets"},
   {"\u6240\u9009\u7a97\u53e3 App","Selected Window App"},
   {"\u624b\u52a8","Manual"},
   {"\u6253\u5f00\u5907\u5fd8\u5f55","Open Memo"},
   {"\u63cf\u8fb9","Stroke"},
   {"\u63cf\u8fb9\u989c\u8272","Border Color"},
   {"\u63cf\u8fb9\u4e0d\u900f\u660e\u5ea6","Border Opacity"},
   {"\u6444\u50cf\u5934","Camera"},
   {"\u6444\u50cf\u5934\u63cf\u8fb9","Camera Stroke"},
   {"\u6444\u50cf\u5934\u9634\u5f71","Camera Shadow"},
   {"\u6444\u50cf\u5934\u9884\u89c8\u4e0e\u7f8e\u989c","Camera Preview and Beauty"},
   {"\u6446\u52a8\u5f3a\u5ea6","Sway Strength"},
   {"\u64ad\u653e","Play"},
   {"\u6536\u8d77\u5907\u5fd8\u5f55","Hide Memo"},
   {"\u653e\u5927\u5907\u5fd8\u5f55\u5b57\u53f7","Increase Memo Text Size"},
   {"\u653e\u5927\u65f6\u95f4\u7ebf","Zoom In Timeline"},
   {"\u6587\u4ef6\u540d","File Name"},
   {"\u6587\u4ef6\u7f3a\u5931","File missing"},
   {"\u6587\u672c","Text"},
   {"\u65b0\u5b57\u5e55","New subtitle"},
   {"\u65b9\u5f62","Square"},
   {"\u65cb\u8f6c","Rotation"},
   {"\u65e0","None"},
   {"\u65e0\u6548\u679c","No Effect"},
   {"\u65f6\u957f","Duration"},
   {"\u663e\u793a\u5668","Display"},
   {"\u663e\u793a\u7b2c\u4e8c\u8bed\u8a00","Show Second Language"},
   {"\u6682\u505c","Pause"},
   {"\u6697\u591c\u661f\u9635","Midnight Dots"},
   {"\u6697\u5ea6","Dimming"},
   {"\u66f4\u65b0","Update"},
   {"\u66f4\u65b0\u573a\u666f\u9884\u8bbe","Update Scene Preset"},
   {"\u6700\u5c0f\u5316","Minimize"},
   {"\u672b\u5c3e","End"},
   {"\u6781\u81f4","Maximum"},
   {"\u6784\u56fe","Composition"},
   {"\u67d4\u5316","Blur"},
   {"\u67d4\u5316\u533a\u57df","Blur Region"},
   {"\u67d4\u5316\u6548\u679c","Blur Effect"},
   {"\u67d4\u548c","Gentle"},
   {"\u67d4\u548c\u5149\u6655","Soft Glow"},
   {"\u6807\u8bb0","Markers"},
   {"\u6837\u673a","Frame"},
   {"\u683c\u5f0f","Format"},
   {"\u68c0\u67e5\u66f4\u65b0","Check for Updates"},
   {"\u68c0\u67e5\u66f4\u65b0\u2026","Check for Updates\u2026"},
   {"\u6a2a\u5411","Landscape"},
   {"\u6b63\u5728\u4fdd\u5b58\u7d20\u6750\u2026","Saving recording\u2026"},
   {"\u6ce2\u5f62","Waveform"},
   {"\u6d41\u4f53\u6e10\u53d8","Fluid Gradient"},
   {"\u6d41\u52a8\u70b9\u9635","Moving Dots"},
   {"\u6d41\u52a8\u7f51\u683c","Moving Grid"},
   {"\u6d45\u8272\u70b9\u9635","Light Dots"},
   {"\u6d45\u8272\u7f51\u683c","Light Grid"},
   {"\u6d9f\u6f2a\u6269\u6563","Expanding Ripple"},
   {"\u6de1\u5165\u6de1\u51fa","Fade"},
   {"\u6df1\u8272\u70b9\u9635","Dark Dots"},
   {"\u6df1\u8272\u7f51\u683c","Dark Grid"},
   {"\u70b9\u51fb\u53cd\u9988","Click Feedback"},
   {"\u70b9\u51fb\u989c\u8272","Click Color"},
   {"\u7126\u70b9\u4f4d\u7f6e","Focus Position"},
   {"\u7247\u6bb5","Clip"},
   {"\u753b\u4e2d\u753b","Picture in Picture"},
   {"\u753b\u8d28","Quality"},
   {"\u753b\u9762","Canvas"},
   {"\u753b\u9762\u7559\u767d","Canvas spacing"},
   {"\u754c\u9762\u8bed\u8a00","Language"},
   {"\u76ee\u6807\u5927\u5c0f","Target Size"},
   {"\u77e5\u9053\u4e86","Got It"},
   {"\u77e9\u5f62","Rectangle"},
   {"\u78e8\u76ae","Smoothing"},
   {"\u7981\u6b62","Not Allowed"},
   {"\u7a7a\u95f4\u59ff\u6001","Spatial Pose"},
   {"\u7a81\u51fa","Spotlight"},
   {"\u7a97\u53e3","Window"},
   {"\u7a97\u53e3\u6807\u9898","Window title"},
   {"\u7acb\u4f53\u7b49\u89d2\u7f51","Isometric Mesh"},
   {"\u7b49\u5bbd","Mono"},
   {"\u7b49\u89d2\u7f51\u683c","Isometric Grid"},
   {"\u7b80\u4f53\u4e2d\u6587","Simplified Chinese"},
   {"\u7cfb\u7edf","System"},
   {"\u7cfb\u7edf\u58f0\u97f3","System Audio"},
   {"\u7cfb\u7edf\u58f0\u97f3\u97f3\u91cf","System audio volume"},
   {"\u7d20\u6750\u4f4d\u7f6e","Screen position"},
   {"\u7d20\u6750\u7f29\u653e","Content Scale"},
   {"\u7eb5\u5411","Portrait"},
   {"\u7ebf\u6027","Linear"},
   {"\u7f16\u7801","Codec"},
   {"\u7f16\u8f91","Edit"},
   {"\u7f16\u8f91\u5907\u5fd8\u5f55","Edit Memo"},
   {"\u7f29\u5c0f\u5907\u5fd8\u5f55\u5b57\u53f7","Decrease Memo Text Size"},
   {"\u7f29\u5c0f\u65f6\u95f4\u7ebf","Zoom Out Timeline"},
   {"\u7f29\u653e","Zoom"},
   {"\u7f29\u653e\u7247\u6bb5","Zoom Clip"},
   {"\u7f29\u653e\u8054\u52a8","Link to Screen Zoom"},
   {"\u7f29\u653e\u951a\u70b9","Zoom anchor"},
   {"\u7f6e\u5e95","Back"},
   {"\u7f6e\u9876","Front"},
   {"\u7f8e\u989c","Beauty"},
   {"\u805a\u7126\u5fae\u95ea","Focused Flash"},
   {"\u80cc\u666f","Background"},
   {"\u80cc\u666f\u4e0d\u900f\u660e\u5ea6","Background opacity"},
   {"\u80cc\u666f\u5904\u7406","Background Treatment"},
   {"\u80cc\u666f\u6a21\u7cca","Background Blur"},
   {"\u80cc\u666f\u7d20\u6750","Background source"},
   {"\u80cc\u666f\u989c\u8272","Background colour"},
   {"\u81ea\u52a8","Auto"},
   {"\u81ea\u52a8\u4fdd\u5b58\u5230\u672c\u673a","Saved on this Mac"},
   {"\u81ea\u5b9a\u4e49","Custom"},
   {"\u886c\u7ebf","Serif"},
   {"\u89c6\u9891","Video"},
   {"\u89c6\u9891\u6210\u7247","Video"},
   {"\u89e6\u63a7\u5706\u70b9","Touch Dot"},
   {"\u8bbe\u5907","Devices"},
   {"\u8bf7\u8f93\u5165\u516d\u4f4d\u8272\u503c\uff0c\u4f8b\u5982 #EDA647","Enter a six-digit hex color, such as #EDA647"},
   {"\u8bfb\u53d6\u9884\u8bbe","Loading presets"},
   {"\u8d34\u56fe","Sticker"},
   {"\u8f68\u9053","Tracks"},
   {"\u8fb9\u8ddd","Padding"},
   {"\u8fc7\u6e21","Transition"},
   {"\u8fd0\u955c","Motion"},
   {"\u8fd4\u56de\u5c4f\u5e55\u521d\u59cb\u72b6\u6001","Back to Screen Initial State"},
   {"\u8fd4\u56de\u753b\u9762\u8bbe\u7f6e","Back to Canvas Settings"},
   {"\u8fdb\u5165\u65f6\u957f","Enter Duration"},
   {"\u8fde\u88c1\u5207\u4e00\u8d77\u4fdd\u5b58","Save with Crop"},
   {"\u9000\u51fa\u65f6\u957f","Exit Duration"},
   {"\u9002\u4e2d","Medium"},
   {"\u9002\u5e94","Fit"},
   {"\u9009\u62e9\u66ff\u6362\u7528\u6444\u50cf\u5934\u6587\u4ef6","Choose Replacement Camera File"},
   {"\u900f\u89c6\u5f3a\u5ea6","Perspective"},
   {"\u9605\u8bfb","Read"},
   {"\u9634\u5f71\u5f3a\u5ea6","Shadow"},
   {"\u9634\u5f71\u67d4\u5316","Shadow Blur"},
   {"\u9690\u85cf","Hidden"},
   {"\u9690\u85cf\u6444\u50cf\u5934","Hide Camera"},
   {"\u9759\u6b62\u540e\u9690\u85cf","Hide When Idle"},
   {"\u97f3\u4e50","Music"},
   {"\u97f3\u6548","Sound Effect"},
   {"\u97f3\u9891","Audio"},
   {"\u9879\u76ee","Project"},
   {"\u9879\u76ee\u540d\u79f0","Project Name"},
   {"\u989c\u8272","Color"},
   {"\u9ad8","Height"},
   {"\u9ad8\u5ea6","Height"},
   {"\u9ad8\u8d28\u91cf","High Quality"},
   {"\u9ea6\u514b\u98ce","Microphone"},
   {"\u9ed1\u573a","Black"},
   {"\u9ed1\u66dc\u77f3\u7f51\u683c","Obsidian Grid"}
  };
  static readonly string preference=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DogSC.Windows","language.txt");
  internal static bool English=ReadPreference();
  static bool ReadPreference(){
   try{return File.Exists(preference)&&File.ReadAllText(preference).Trim()=="en";}
   catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }
  internal static void SetEnglish(bool value){
   English=value;
   Directory.CreateDirectory(Path.GetDirectoryName(preference));File.WriteAllText(preference,value?"en":"zh-Hans");
  }
  internal static string T(string text){
   string result;return English&&text!=null&&en.TryGetValue(text,out result)?result:text;
  }
  sealed class Entry {
   internal DependencyObject Element;
   internal string Original,LastShown;
   internal int Property;
  }
  static readonly ConditionalWeakTable<Window,List<Entry>> chrome=new ConditionalWeakTable<Window,List<Entry>>();
  static List<Entry> Capture(Window window){
   var output=new List<Entry>();var stack=new Stack<DependencyObject>();stack.Push(window);
   var visited=new HashSet<DependencyObject>();
   while(stack.Count>0){
    var node=stack.Pop();if(!visited.Add(node))continue;
    var text=node as TextBlock;
    if(text!=null&&text.Text!=null&&en.ContainsKey(text.Text))
     output.Add(new Entry{Element=text,Original=text.Text,Property=0});
    var content=node as ContentControl;
    if(content!=null&&content.Content is string&&en.ContainsKey((string)content.Content))
     output.Add(new Entry{Element=content,Original=(string)content.Content,Property=1});
    var element=node as FrameworkElement;
    if(element!=null&&element.ToolTip is string&&en.ContainsKey((string)element.ToolTip))
     output.Add(new Entry{Element=element,Original=(string)element.ToolTip,Property=2});
    foreach(var value in LogicalTreeHelper.GetChildren(node)){
     var child=value as DependencyObject;if(child!=null)stack.Push(child);
    }
   }
   return output;
  }
  internal static void ApplyChrome(Window window){
   foreach(var entry in chrome.GetValue(window,Capture)){
    string shown=T(entry.Original),prior=entry.LastShown??entry.Original;
    if(entry.Property==0){
     var text=(TextBlock)entry.Element;if(text.Text!=prior)continue;text.Text=shown;
    }else if(entry.Property==1){
     var control=(ContentControl)entry.Element;if(control.Content as string!=prior)continue;control.Content=shown;
    }else{
     var element=(FrameworkElement)entry.Element;if(element.ToolTip as string!=prior)continue;element.ToolTip=shown;
    }
    entry.LastShown=shown;
   }
  }
 }
 public partial class Studio {
  void LocalizeToolbar(){Find<Button>("Export").Content=UI.IconLabel("export",EditorLanguage.T("\u5bfc\u51fa"));}
  void ShowEditorLanguage(){
   var anchor=Find<Button>("ProjectMenu");var menu=UI.PopupMenu(Window,anchor);
   Action<string,bool> add=(name,english)=>{
    var item=new MenuItem{Header=name,IsCheckable=true,IsChecked=EditorLanguage.English==english};
    item.Click+=(s,e)=>{
     try{EditorLanguage.SetEnglish(english);}catch(IOException){Status("Could not save the language preference.");}catch(UnauthorizedAccessException){Status("Could not save the language preference.");}
     EditorLanguage.ApplyChrome(Window);LocalizeToolbar();BuildRail();BuildInspector();Update();DrawTimeline();
    };
    menu.Items.Add(item);
   };
   add("\u7b80\u4f53\u4e2d\u6587",false);add("English",true);anchor.ContextMenu=menu;menu.IsOpen=true;
  }
 }
}
