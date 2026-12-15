using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using DogSC.Windows;

namespace DogSC.Replica {
 public sealed class HtmlMotionClip {
  public string Id = Guid.NewGuid().ToString("N");
  public string Name, Html, TemplatePath, MainId, AudioId, AssetId;
  public string TimelineLane;
  public bool Framed, SoundtrackUnavailable, CustomSoundtrack;
  public double? MainSourceAspect;
  public TransferredSceneStyle MainTrackStyle;
  public double PlaybackRate=1;
  public double Start, Duration, SourceStart, SourceDuration, X = .5, Y = .5, Width = 1, Opacity=1;
  public Dictionary<string,object> Properties = new Dictionary<string,object>();
  public Dictionary<string,object> ElementEdits = new Dictionary<string,object>();
  public Dictionary<string,object> CameraSlot;
  [ScriptIgnore] public double End { get { return Start + Duration; } }
 }

 static class ProjectMotion {
  internal const int MaxHtml = 1024*1024;
  internal const double MaxWidth = 2;

  internal static void Validate(EditDocument doc) {
   if (doc.MotionClips == null) throw new ArgumentException("Missing HTML motion track.");
   var ids = new HashSet<string>();
   foreach (var motion in doc.MotionClips) {
    Guid assetId;
    if (motion == null || motion.AssetId!=null&&!Guid.TryParse(motion.AssetId,out assetId)&&!doc.Assets.Any(a=>a.Kind=="animation"&&a.Id==motion.AssetId) || string.IsNullOrEmpty(motion.Id) || !ids.Add(motion.Id) ||
        string.IsNullOrEmpty(motion.Name) || string.IsNullOrWhiteSpace(motion.Html) ||
        Encoding.UTF8.GetByteCount(motion.Html) > MaxHtml || motion.Properties == null || motion.ElementEdits == null ||
        new[]{motion.Start,motion.Duration,motion.SourceStart,motion.SourceDuration,motion.X,motion.Y,motion.Width,motion.Opacity,motion.PlaybackRate}.Any(v=>!EditDocument.Finite(v)) ||
        motion.Start < 0 || motion.Duration <= 0 || motion.End > doc.Length + 1e-8 ||
        motion.SourceStart < 0 || motion.SourceStart+motion.Duration*MotionSpeed(doc,motion) > motion.SourceDuration+1e-8 ||
        motion.X<0 || motion.X>1 || motion.Y<0 || motion.Y>1 || motion.Width<.02 || motion.Width>MaxWidth || motion.Opacity<0 || motion.Opacity>1 ||
        motion.PlaybackRate<.5||motion.PlaybackRate>Cut.MaxSpeed||
        motion.SoundtrackUnavailable&&motion.AudioId!=null||
        motion.MainSourceAspect.HasValue&&(!EditDocument.Finite(motion.MainSourceAspect.Value)||motion.MainSourceAspect.Value<=0)||
        (motion.CameraSlot!=null && Studio.NormalizeCameraSlot(motion.CameraSlot)==null) ||
        (motion.MainId != null && !doc.Cuts.Any(c=>c.Id==motion.MainId)))
     throw new ArgumentException("Invalid HTML motion clip.");
   }
  }

  internal static void TrimToProgram(EditDocument doc) {
   SyncMainMotions(doc);
   var removed=doc.MotionClips.Where(m=>m.Start>=doc.Length || (m.MainId!=null && !doc.Cuts.Any(c=>c.Id==m.MainId))).ToArray();
   foreach(var motion in removed){
    doc.MotionClips.Remove(motion);
    doc.AudioClips.RemoveAll(a=>a.Id==motion.AudioId);
   }
   foreach(var motion in doc.MotionClips) motion.Duration=Math.Min(motion.Duration,doc.Length-motion.Start);
   SyncSoundtracks(doc);
  }

  static void SyncMainMotions(EditDocument doc) {
   double offset=0;
   foreach(var cut in doc.Cuts){
    foreach(var motion in doc.MotionClips.Where(m=>m.MainId==cut.Id)){
     motion.Start=offset;
     motion.Duration=cut.Length;
     motion.SourceStart=cut.Start;
    }
    offset+=cut.Length;
   }
  }

  internal static void CopyMainMotion(EditDocument doc,Cut original,Cut part) {
   var motion=doc.MotionClips.FirstOrDefault(m=>m.MainId==original.Id);
   if(motion==null)return;
   var json=EditDocument.Serializer();
   var copy=json.Deserialize<HtmlMotionClip>(json.Serialize(motion));
   copy.Id=Guid.NewGuid().ToString("N");
   copy.MainId=part.Id;
   var audio=doc.AudioClips.FirstOrDefault(a=>a.Id==motion.AudioId);
   if(audio!=null){
    var audioCopy=json.Deserialize<AudioClip>(json.Serialize(audio));
    copy.AudioId=audioCopy.Id=Guid.NewGuid().ToString("N");
    doc.AudioClips.Add(audioCopy);
   }
   doc.MotionClips.Add(copy);
  }

  internal static void SyncSoundtracks(EditDocument doc) {
   SyncMainMotions(doc);
   foreach(var motion in doc.MotionClips){
    var audio=doc.AudioClips.FirstOrDefault(a=>a.Id==motion.AudioId);
    if(audio==null)continue;
    audio.Start=motion.Start;
    audio.SourceStart=Math.Min(audio.SourceDuration,motion.SourceStart);
    audio.Duration=Math.Max(0,Math.Min(motion.Duration,(audio.SourceDuration-audio.SourceStart)/MotionSpeed(doc,motion)));
    audio.FadeIn=Math.Min(audio.Duration,audio.FadeIn);
    audio.FadeOut=Math.Min(audio.Duration,audio.FadeOut);
   }
  }

  internal static double MotionSpeed(EditDocument doc,HtmlMotionClip motion) {
   var cut=motion.MainId==null?null:doc.Cuts.FirstOrDefault(c=>c.Id==motion.MainId);
   return cut==null?motion.PlaybackRate:cut.Speed;
  }

  internal static double SoundtrackSpeed(EditDocument doc,string audioId,double fallback=1) {
   var motion=doc.MotionClips.FirstOrDefault(m=>m.AudioId==audioId);
   return motion==null?fallback:MotionSpeed(doc,motion);
  }

  internal static Bitmap Decode(byte[] bytes) {
   using(var stream=new MemoryStream(bytes))
   using(var pixels=Image.FromStream(stream)) return new Bitmap(pixels);
  }

  internal static bool CanReorder(HtmlMotionClip motion){return motion!=null&&motion.MainId==null&&!motion.Framed&&motion.CameraSlot==null;}

  internal static void Draw(Graphics graphics,EditDocument doc,double time,int width,int height,HashSet<string> skip=null) {
   foreach(var motion in doc.MotionClips.Where(m=>time>=m.Start&&time<m.End&&(skip==null||!skip.Contains(m.Id))))
    DrawOne(graphics,doc,motion,time,width,height);
  }

  internal static void MacMainViewport(EditDocument doc,HtmlMotionClip motion,Cut cut,double time,int width,int height,OpeningSample opening,out int w,out int h) {
   double aspect=motion.MainSourceAspect??(double)doc.Width/doc.Height;
   var crop=cut.InsertedVisualCrop;
   // Layout responsive HTML against the content rectangle, not the parent canvas.
   var viewport=motion.Framed?StudioRenderer.InsertedCardLayout(doc,time,width,height,new Pose{Opening=opening},aspect,crop).Video:
    StudioRenderer.FlatMainBounds(doc,time,width,height,cut,aspect,crop);
   w=viewport.Width>2?(int)Math.Round(viewport.Width):width;
   h=viewport.Height>2?(int)Math.Round(viewport.Height):height;
  }

  internal static System.Drawing.Size LayerPixels(HtmlMotionClip motion,int width,int height){
   return new System.Drawing.Size(Math.Max(2,(int)Math.Round(width*motion.Width)),Math.Max(2,(int)Math.Round(height*motion.Width)));
  }

  internal static RectangleF LayerBounds(HtmlMotionClip motion,int width,int height) {
   var size=LayerPixels(motion,width,height);
   var bounds=new RectangleF((float)(width*motion.X-size.Width/2.0),(float)(height*motion.Y-size.Height/2.0),size.Width,size.Height);
   return motion.Opacity>=1?bounds:Rectangle.Round(bounds);
  }

  internal static void DrawOne(Graphics graphics,EditDocument doc,HtmlMotionClip motion,double time,int width,int height,OpeningSample? opening=null){
    if(opening.HasValue&&opening.Value.Opacity*motion.Opacity<=.001)return;
    var layerSize=LayerPixels(motion,width,height);
    var cut=motion.MainId==null?null:doc.CutAt(time);
    bool macInsert=cut!=null&&cut.Id==motion.MainId&&cut.MacInsertedMedia;
    var sample=opening??OpeningSample.Identity;
    double aspect=motion.MainSourceAspect??(double)doc.Width/doc.Height;
    var crop=macInsert?cut.InsertedVisualCrop:null;
    int pixelWidth=layerSize.Width,pixelHeight=layerSize.Height;
    if(macInsert)MacMainViewport(doc,motion,cut,time,width,height,sample,out pixelWidth,out pixelHeight);
    double scale=Math.Min(1,4096.0/Math.Max(pixelWidth,pixelHeight));
    var edits=Studio.RenderMotionEdits(doc,motion.ElementEdits);
    using(var frame=Decode(MotionBrowser.Render(motion.Html,motion.SourceStart+(time-motion.Start)*MotionSpeed(doc,motion),
     Math.Max(2,(int)(pixelWidth*scale)),Math.Max(2,(int)(pixelHeight*scale)),motion.Properties,edits))) {
     var bounds=LayerBounds(motion,width,height);
     if(motion.Framed && motion.MainId!=null){
      StudioRenderer.DrawInsertedCard(graphics,frame,doc,time,width,height,sample,false,true,motion.Opacity,
       macInsert?(double?)aspect:null,crop);
     } else if(motion.MainId!=null){
      // The flat branch replaces the opening geometry but keeps its opacity.
      StudioRenderer.DrawFlatMainSource(graphics,frame,doc,time,width,height,aspect,motion.Opacity*sample.Opacity);
     } else if(motion.Opacity>=1) graphics.DrawImage(frame,bounds);
     else if(motion.Opacity>0){
      using(var opacity=new ImageAttributes()){
       opacity.SetColorMatrix(new ColorMatrix{Matrix33=(float)motion.Opacity});
       graphics.DrawImage(frame,Rectangle.Round(bounds),0,0,frame.Width,frame.Height,GraphicsUnit.Pixel,opacity);
      }
     }
    }
  }
 }

 public partial class Studio {
  static string MotionTemplates { get { return Path.Combine(Media.Root,"MotionTemplates"); } }
  static string UserMotionTemplates { get {
   string videos=Environment.GetFolderPath(Environment.SpecialFolder.MyVideos,Environment.SpecialFolderOption.DoNotVerify);
   if(string.IsNullOrEmpty(videos))videos=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Videos");
   return Path.Combine(videos,"DogSC","模板");
  } }

  static string TemplatePath(string relative) {
   if(Path.IsPathRooted(relative)) throw new ArgumentException("Choose a relative motion template path.");
   relative=relative.Replace('\\','/');
   bool user=relative.Equals("library",StringComparison.OrdinalIgnoreCase) || relative.StartsWith("library/",StringComparison.OrdinalIgnoreCase);
   if(user)relative=relative.Length==7?"":relative.Substring(8);
   if(relative.Split('/').Any(part=>part.StartsWith(".",StringComparison.Ordinal)||part.Contains(":")))
    throw new ArgumentException("Invalid motion template path.");
   if(!user&&relative.Length>0){
    string bundled=Path.Combine(MotionTemplates,relative);
    user=!File.Exists(bundled)&&!Directory.Exists(bundled);
   }
   string root=Path.GetFullPath(user?UserMotionTemplates:MotionTemplates);
   string path=Path.GetFullPath(Path.Combine(root,relative));
   if(path!=root && !path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("The template must be inside a style pack.");
   for(string entry=path;entry!=null;entry=Path.GetDirectoryName(entry)) {
    if((Directory.Exists(entry)||File.Exists(entry)) && !SafeTemplateEntry(entry))
     throw new ArgumentException("Linked template directories and files are unavailable.");
    if(string.Equals(entry,root,StringComparison.OrdinalIgnoreCase))break;
   }
   return path;
  }

  static string RelativeTemplate(string path) {
   string user=UserMotionTemplates+Path.DirectorySeparatorChar;
   return path.StartsWith(user,StringComparison.OrdinalIgnoreCase) ?
    "library/"+path.Substring(user.Length).Replace(Path.DirectorySeparatorChar,'/') :
    path.Substring(MotionTemplates.Length+1).Replace(Path.DirectorySeparatorChar,'/');
  }

  static bool SafeTemplateEntry(string path) {
   return (File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Hidden))==0;
  }

  static IEnumerable<string> MotionTemplateFiles(string folder) {
   foreach(string entry in Directory.EnumerateFileSystemEntries(folder).Where(SafeTemplateEntry)) {
    if(Directory.Exists(entry)) {
     foreach(var file in MotionTemplateFiles(entry))yield return file;
    } else yield return entry;
   }
  }

  static bool IsMotionHtml(string path) {
   string extension=Path.GetExtension(path);
   return extension.Equals(".html",StringComparison.OrdinalIgnoreCase)||
    extension.Equals(".dmhtml",StringComparison.OrdinalIgnoreCase);
  }

  static string ReadHtml(string path) {
   if(!IsMotionHtml(path) || !File.Exists(path) ||
      new FileInfo(path).Length>ProjectMotion.MaxHtml)
    throw new ArgumentException("Choose a readable DogSC HTML file under 1 MB.");
   return File.ReadAllText(path,new UTF8Encoding(false,true));
  }

  static string ReadProjectMotionSource(string path){
   var html=EmbedReferencedSamples(SnapshotMotionResources(path)??ReadHtml(path),sampleTemplate=>ReadHtml(TemplatePath(sampleTemplate)));
   if(String.IsNullOrWhiteSpace(html)||Encoding.UTF8.GetByteCount(html)>ProjectMotion.MaxHtml)
    throw new ArgumentException("Choose a readable DogSC HTML file under 1 MB.");
   return html;
  }

  // Keep selected local resources in the HTML snapshot so WebView still renders without file or network access.
  static string SnapshotMotionResources(string path){
   string original=ReadHtml(path),root=Path.GetDirectoryName(Path.GetFullPath(path));
   long remaining=ProjectMotion.MaxHtml;
   Func<string,string,string> resolve=(reference,owner)=>{
    string value=Uri.UnescapeDataString(System.Net.WebUtility.HtmlDecode(reference.Trim()));
    if(value.Length==0||value.IndexOfAny(new[]{':','#','?','\0'})>=0||Path.IsPathRooted(value))return null;
    var parts=value.Split(new[]{'/','\\'},StringSplitOptions.RemoveEmptyEntries);
    if(parts.Any(part=>part!="."&&(part.EndsWith(".")||part.EndsWith(" ")||
     part.IndexOfAny(Path.GetInvalidFileNameChars())>=0)))return null;
    string candidate=Path.GetFullPath(Path.Combine(owner,value));
    if(!candidate.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!File.Exists(candidate))return null;
    for(string current=candidate;!String.Equals(current,root,StringComparison.OrdinalIgnoreCase);current=Path.GetDirectoryName(current))
     if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return null;
    return candidate;
   };
   Func<string,byte[]> read=file=>{
    using(var stream=File.OpenRead(file)){
     if(stream.Length>remaining)throw new ArgumentException("DogSC HTML and local resources must fit within 1 MB.");
     var bytes=new byte[(int)stream.Length];
     int offset=0,count;
     while(offset<bytes.Length&&(count=stream.Read(bytes,offset,bytes.Length-offset))>0)offset+=count;
     if(offset!=bytes.Length)throw new IOException("A local motion resource changed while being read.");
     remaining-=bytes.Length;
     return bytes;
    }
   };
   var types=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    {".png","image/png"},{".jpg","image/jpeg"},{".jpeg","image/jpeg"},{".gif","image/gif"},
    {".webp","image/webp"},{".woff","font/woff"},{".woff2","font/woff2"}
   };
   Func<string,string,string> data=(reference,owner)=>{
    string local=resolve(reference,owner),mime;
    if(local==null||!types.TryGetValue(Path.GetExtension(local),out mime))return null;
    return "data:"+mime+";base64,"+Convert.ToBase64String(read(local));
   };
   var utf8=new UTF8Encoding(false,true);
   var modules=new Dictionary<string,string>(StringComparer.Ordinal);
   var scannedModules=new HashSet<string>(StringComparer.Ordinal);
   Func<string,string,bool,string> includeScript=null;
   includeScript=(reference,owner,isModule)=>{
    string file=resolve(reference,owner);
    if(file==null||!Regex.IsMatch(Path.GetExtension(file),@"^\.m?js$",RegexOptions.IgnoreCase))return null;
    string url=MotionBrowser.ModuleOrigin+"/"+String.Join("/",file.Substring(root.Length+1)
     .Split(Path.DirectorySeparatorChar).Select(Uri.EscapeDataString));
    string script;
    if(!modules.TryGetValue(url,out script)){
     if(modules.Count>=128)throw new ArgumentException("DogSC HTML has too many local scripts.");
     script=utf8.GetString(read(file));
     modules.Add(url,script);
    }
    if(isModule&&scannedModules.Add(url)){
     const string specifier=@"\b(?:import\s*(?:\(\s*|(?:[^;""'()]*?\bfrom\s*)?)|export\s+[^;""'()]*?\bfrom\s*)(?<quote>[""'])(?<path>\./[^""'\r\n]+)\k<quote>";
     foreach(Match match in Regex.Matches(script,specifier))
      includeScript(match.Groups["path"].Value,Path.GetDirectoryName(file),true);
    }
    return url;
   };
   var stylesheets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
   Func<string,string,string> css=null;
   Func<string,string,string> readStylesheet=(reference,owner)=>{
    string file=resolve(reference,owner);
    if(file==null||!Path.GetExtension(file).Equals(".css",StringComparison.OrdinalIgnoreCase))return null;
    if(stylesheets.Contains(file))return "";
    if(stylesheets.Count>=32)throw new ArgumentException("DogSC HTML has too many nested stylesheets.");
    stylesheets.Add(file);
    try{
     string content=utf8.GetString(read(file)).TrimStart('\uFEFF');
     return content.IndexOf("</style",StringComparison.OrdinalIgnoreCase)>=0?null:css(content,Path.GetDirectoryName(file));
    }finally{stylesheets.Remove(file);}
   };
   const string cssUrl=@"url\(\s*(?:""(?<url>[^""]*)""|'(?<url>[^']*)'|(?<url>[^\s)]+))\s*\)";
   css=(value,owner)=>Regex.Replace(value,
    @"/\*.*?\*/|(?<import>@import\s+(?:""(?<url>[^""]*)""|'(?<url>[^']*)'|"+cssUrl+@")\s*(?<media>[^;]*);)|"+cssUrl,match=>{
     if(!match.Groups["url"].Success)return match.Value;
     string reference=match.Groups["url"].Value;
     if(match.Groups["import"].Success){
      string media=match.Groups["media"].Value.Trim();
      if(Regex.IsMatch(media,@"^(layer|supports)(\s|\(|$)",RegexOptions.IgnoreCase))return match.Value;
      string nested=readStylesheet(reference,owner);
      return nested==null?match.Value:media.Length==0?nested:"@media "+media+"{"+nested+"}";
     }
     string encoded=data(reference,owner);
     return encoded==null?match.Value:"url("+encoded+")";
    },RegexOptions.IgnoreCase|RegexOptions.Singleline);
   const string attributeValue=@"\s*=\s*(?:""(?<url>[^""]*)""|'(?<url>[^']*)'|(?<url>[^\s>]+))";
   const string tags=@"<!--.*?-->|<script\b(?<script>[^>]*)>.*?</script\s*>|<style\b[^>]*>(?<css>.*?)</style\s*>|<(?<tag>img|link)\b[^>]*>";
   string snapshot=Regex.Replace(original,tags,match=>{
    if(match.Groups["script"].Success){
     string attributes=match.Groups["script"].Value;
     var source=Regex.Match(attributes,@"\ssrc"+attributeValue,RegexOptions.IgnoreCase);
     var type=Regex.Match(attributes,@"\stype"+attributeValue,RegexOptions.IgnoreCase);
     string scriptType=type.Groups["url"].Value;
     bool isModule=scriptType.Equals("module",StringComparison.OrdinalIgnoreCase);
     if(!source.Success||!isModule&&scriptType.Length!=0&&
      !Regex.IsMatch(scriptType,@"^(text|application)/(java|ecma)script$",RegexOptions.IgnoreCase))return match.Value;
     var reference=source.Groups["url"];
     string script=includeScript(reference.Value,root,isModule);
     if(script==null)return match.Value;
     int offset=match.Groups["script"].Index-match.Index+reference.Index;
     return match.Value.Substring(0,offset)+script+match.Value.Substring(offset+reference.Length);
    }
    if(match.Groups["css"].Success){
     var contentGroup=match.Groups["css"];
     int offset=contentGroup.Index-match.Index;
     return match.Value.Substring(0,offset)+css(contentGroup.Value,root)+match.Value.Substring(offset+contentGroup.Length);
    }
    string tag=match.Groups["tag"].Value;
    if(tag.Length==0)return match.Value;
    bool image=tag.Equals("img",StringComparison.OrdinalIgnoreCase);
    if(!image&&!Regex.IsMatch(match.Value,@"\srel\s*=\s*(?:""stylesheet""|'stylesheet'|stylesheet(?=[\s/>]))",RegexOptions.IgnoreCase))return match.Value;
    var attribute=Regex.Match(match.Value,@"\s"+(image?"src":"href")+attributeValue,RegexOptions.IgnoreCase);
    if(!attribute.Success)return match.Value;
    var url=attribute.Groups["url"];
    if(image){
     string encoded=data(url.Value,root);
     return encoded==null?match.Value:match.Value.Substring(0,url.Index)+encoded+
      match.Value.Substring(url.Index+url.Length);
    }
    string content=readStylesheet(url.Value,root);
    return content==null?match.Value:"<style>"+content+"</style>";
   },RegexOptions.IgnoreCase|RegexOptions.Singleline);
   if(modules.Count!=0) snapshot+=MotionBrowser.PackModules(modules);
   if(Encoding.UTF8.GetByteCount(snapshot)>ProjectMotion.MaxHtml)
    throw new ArgumentException("DogSC HTML and embedded local resources must fit within 1 MB.");
   return snapshot==original?null:snapshot;
  }

  static Dictionary<string,object> ScriptData(string html,string id) {
   var value=MotionScriptValue(html,id);
   return value==null ? new Dictionary<string,object>() : Map(value);
  }

  static object MotionScriptValue(string html,string id) {
   string pattern=@"<script\b[^>]*\bid\s*=\s*(['""])" + Regex.Escape(id) + @"\1[^>]*>(.*?)</script\s*>";
   var found=Regex.Match(html,pattern,RegexOptions.IgnoreCase|RegexOptions.Singleline);
   return found.Success?EditDocument.Serializer().DeserializeObject(found.Groups[2].Value):null;
  }

  static readonly Regex SampleScript = new Regex(
   @"<script\b[^>]*\bid\s*=\s*(['""])dogsc-samples\1[^>]*>(.*?)</script\s*>",
   RegexOptions.IgnoreCase | RegexOptions.Singleline);

  static string EmbedReferencedSamples(string html, Func<string,string> readTemplate) {
   var script = SampleScript.Match(html);
   if (!script.Success || !script.Groups[2].Value.Contains("\"$template\"")) return html;
   var reference = ScriptData(html,"dogsc-samples");
   if (!reference.ContainsKey("$template")) return html;
   var authored = readTemplate(StringArg(reference,"$template"));
   var samples = SampleScript.Match(authored);
   if (!samples.Success || ScriptData(authored,"dogsc-samples").ContainsKey("$template"))
    throw new ArgumentException("The referenced template must contain embedded WAV samples.");
   var body = script.Groups[2];
   return html.Remove(body.Index,body.Length).Insert(body.Index,samples.Groups[2].Value);
  }

  static double MotionDuration(string html,double fallback) {
   var meta=Regex.Match(html,@"<meta\b[^>]*\bname\s*=\s*(['""])dogsc-duration\1[^>]*\bcontent\s*=\s*(['""])([0-9.]+)\2",
    RegexOptions.IgnoreCase);
   double parsed;
   if(meta.Success && double.TryParse(meta.Groups[3].Value,System.Globalization.NumberStyles.AllowDecimalPoint,
    System.Globalization.CultureInfo.InvariantCulture,out parsed))return parsed;
   return fallback;
  }

  object ReadMotionTemplate(Dictionary<string,object> args) {
   string relative=StringArg(args,"path","");
   string path=TemplatePath(relative);
   if(Directory.Exists(path)) {
    var entries=Directory.EnumerateFileSystemEntries(path).Where(SafeTemplateEntry).Select(RelativeTemplate);
    var files=MotionTemplateFiles(path);
    if(relative.Length==0&&Directory.Exists(UserMotionTemplates)&&SafeTemplateEntry(UserMotionTemplates)) {
     entries=entries.Concat(new[]{"library"});
     files=files.Concat(MotionTemplateFiles(UserMotionTemplates));
    }
    var candidates=files.ToArray();
    return new { path=relative,
     entries=entries.OrderBy(v=>v).ToArray(),
     templates=candidates.Where(IsMotionHtml).Select(RelativeTemplate).OrderBy(v=>v).ToArray(),
     styleGuides=MotionStyleGuides(path) };
   }
   if(Path.GetFileName(path).Equals("README.md",StringComparison.OrdinalIgnoreCase) && File.Exists(path))
    return new { path=relative, guide=File.ReadAllText(path), text=File.ReadAllText(path) };
   string html=ReadHtml(path);
   var slots=Regex.Matches(html,@"<img\b[^>]*\b(?:id|data-name)\s*=\s*(['""])(.*?)\1",RegexOptions.IgnoreCase)
    .Cast<Match>().Select(m=>m.Groups[2].Value).ToArray();
   string portable = null;
   if(BooleanArg(args,"includeSource",false)) {
    var sample = SampleScript.Match(html).Groups[2];
    portable = sample.Success ? html.Remove(sample.Index,sample.Length).Insert(sample.Index,
     McpPipe.Json().Serialize(new Dictionary<string,string> {{"$template",relative}})) : html;
   }
   var soundCues=MotionScriptValue(html,"dogsc-sound");
   return new { path=relative,name=Path.GetFileNameWithoutExtension(path),duration=MotionDuration(html,3),properties=ScriptData(html,"dogsc-params"),imageSlots=slots,
    styleGuides=MotionStyleGuides(Path.GetDirectoryName(path)),cameraSlot=ReadMotionCameraSlot(html),
    soundCues,soundDesign=MotionScriptValue(html,"dogsc-sound-notes"),
    hasSoundtrack=soundCues!=null,
    source=portable,html=portable };
  }

  static Dictionary<string,object> ReadMotionCameraSlot(string html) {
   try {return NormalizeCameraSlot(MotionScriptValue(html,"dogsc-camera-slot"));}
   catch(ArgumentException) {return null;}
   catch(InvalidOperationException) {return null;}
  }

  internal static Dictionary<string,object> NormalizeCameraSlot(object raw) {
   try {
    if(raw==null)return null;
    var fields=Map(raw);
    double x=McpNumber(fields,"x"),y=McpNumber(fields,"y"),
     width=McpNumber(fields,"width"),height=McpNumber(fields,"height"),
     aspect=McpNumber(fields,"aspect"),radius=McpNumber(fields,"radius");
    object above;
    if(x<0 || y<0 || width<=0 || height<=0 || x+width>1.000001 || y+height>1.000001 ||
       aspect<=0 || radius<0 || radius>.5 || !fields.TryGetValue("aboveGraphics",out above) || !(above is bool))
     return null;
    var result=new Dictionary<string,object> {
     {"x",x},{"y",y},{"width",width},{"height",height},{"aspect",aspect},{"radius",radius},{"aboveGraphics",above}
    };
    object contentPosition,contentScale;
    if(fields.TryGetValue("contentPosition",out contentPosition)&&contentPosition!=null) {
     var center=Map(contentPosition);
     double u=McpNumber(center,"x"),v=McpNumber(center,"y");
     if(u<0 || u>1 || v<0 || v>1)return null;
     result["contentPosition"]=new Dictionary<string,object>{{"x",u},{"y",v}};
    }
    if(fields.TryGetValue("contentScale",out contentScale)&&contentScale!=null) {
     double scale=McpNumber(fields,"contentScale");
     if(scale<1||scale>4)return null;
     result["contentScale"]=scale;
    }
    return result;
   } catch(ArgumentException) {return null;}
   catch(InvalidOperationException) {return null;}
  }

  internal sealed class CameraSlotPlacement {
   internal RectangleF Rect;
   internal double Start,End;
   internal double Radius,ContentScale,ContentX,ContentY;
   internal bool AboveGraphics;
   internal bool HtmlOwner;
   internal double Opacity=1;
  }

  internal static CameraSlotPlacement ActiveCameraSlot(EditDocument doc,double time,int width,int height,VideoClip camera) {
   foreach(var clip in doc.MotionClips.Where(m=>m.Start<=time&&time<m.End).Reverse()) {
    var slot=clip.CameraSlot??ReadMotionCameraSlot(clip.Html);
    if(slot==null)continue;
    double aspect=McpNumber(slot,"aspect"),designWidth=Math.Min(width*clip.Width,height*clip.Width*aspect);
    double designHeight=designWidth/aspect;
    double x=width*clip.X+(McpNumber(slot,"x")-.5)*designWidth;
    double y=height*clip.Y+(McpNumber(slot,"y")-.5)*designHeight;
    double cx=camera.ContentX,cy=camera.ContentY;
    if(slot.ContainsKey("contentPosition")) {
     var center=Map(slot["contentPosition"]);
     cx=McpNumber(center,"x");cy=McpNumber(center,"y");
    }
    return new CameraSlotPlacement {
     Start=clip.Start,End=clip.End,
     Rect=new RectangleF((float)x,(float)y,(float)(designWidth*McpNumber(slot,"width")),(float)(designHeight*McpNumber(slot,"height"))),
     Radius=McpNumber(slot,"radius"),AboveGraphics=(bool)slot["aboveGraphics"],HtmlOwner=true,
     ContentScale=OptionalNumber(slot,"contentScale",camera.ContentScale),ContentX=cx,ContentY=cy
    };
   }
   return null;
  }

  static object[] MotionStyleGuides(string folder) {
   var guides=new List<object>();
   string root=folder.StartsWith(UserMotionTemplates+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)?
    UserMotionTemplates:MotionTemplates;
   if(string.Equals(folder,UserMotionTemplates,StringComparison.OrdinalIgnoreCase))root=UserMotionTemplates;
   for(string current=folder;current!=null;current=Path.GetDirectoryName(current)) {
    string readme=Path.Combine(current,"README.md");
    if(File.Exists(readme)&&SafeTemplateEntry(readme)) {
     string intro=string.Join(" ",File.ReadLines(readme).Select(line=>line.Trim())
      .SkipWhile(line=>line.Length==0||line.StartsWith("# ",StringComparison.Ordinal))
      .TakeWhile(line=>line.Length!=0&&!line.StartsWith("#",StringComparison.Ordinal)));
     guides.Add(new {path=RelativeTemplate(readme),introduction=intro.Substring(0,Math.Min(intro.Length,1200))});
    }
    if(string.Equals(current,root,StringComparison.OrdinalIgnoreCase))break;
   }
   guides.Reverse();
   return guides.ToArray();
  }

  static string SaveMotionSource(EditDocument doc,string html,string assetId=null) {
   byte[] data=McpPipe.Utf8.GetBytes(html);
   if(data.Length==0 || data.Length>ProjectMotion.MaxHtml)throw new ArgumentException("DogSC HTML must be at most 1 MB.");
   string digest;
   using(var stream=new MemoryStream(data))digest=MediaDigest(stream);
   string assets=ProjectMediaDirectory(doc);
   Directory.CreateDirectory(assets);
   string path=Path.Combine(assets,"motion-"+(assetId==null?"":MotionAssetFileKey(assetId)+"-")+digest+".html");
   if(!File.Exists(path)){
    string temporary=path+"."+Guid.NewGuid().ToString("N")+".pending";
    try{File.WriteAllBytes(temporary,data);File.Move(temporary,path);}
    finally{if(File.Exists(temporary))File.Delete(temporary);}
   }
   return path;
  }

  static string MotionAssetFileKey(string assetId){
   Guid id;
   if(Guid.TryParse(assetId,out id))return id.ToString("N");
   using(var stream=new MemoryStream(McpPipe.Utf8.GetBytes(assetId)))return MediaDigest(stream);
  }

  static string MotionSourcePath(EditDocument doc,string html,string assetId=null) {
   string digest;
   using(var stream=new MemoryStream(McpPipe.Utf8.GetBytes(html)))digest=MediaDigest(stream);
   return Path.Combine(ProjectMediaDirectory(doc),"motion-"+(assetId==null?"":MotionAssetFileKey(assetId)+"-")+digest+".html");
  }

  static string MotionAssetPath(EditDocument doc,HtmlMotionClip motion){
   var asset=doc.Assets.FirstOrDefault(a=>a.Kind=="animation"&&a.Id==motion.AssetId);
   return asset==null?MotionSourcePath(doc,motion.Html,motion.AssetId):ProjectAssetPath(asset,ProjectMediaDirectory(doc));
  }

  static void RegisterMotionAsset(EditDocument doc,HtmlMotionClip motion,string path){
   if(motion.AssetId==null)return;
   var asset=doc.Assets.FirstOrDefault(a=>a.Kind=="animation"&&a.Id==motion.AssetId);
   if(asset==null){
    asset=new ProjectMedia{Id=motion.AssetId,Kind="animation",Name=motion.Name};
    doc.Assets.Add(asset);
   }
   asset.FileName=Path.GetFileName(path);
   asset.PortablePath=null;
  }

  static object MotionValue(EditDocument doc,HtmlMotionClip motion) {
   var soundtrack=doc.AudioClips.FirstOrDefault(a=>a.Id==motion.AudioId);
   return new { id=motion.Id, name=motion.Name, assetId=motion.AssetId, path=MotionAssetPath(doc,motion),
    timing=new {start=motion.Start,duration=motion.Duration}, placement=motion.MainId==null?"overlay":"main",
    x=motion.X,y=motion.Y,width=motion.Width, framed=motion.Framed,sourceStart=motion.SourceStart,playbackRate=motion.PlaybackRate,
    properties=motion.Properties,elementEdits=motion.ElementEdits,templatePath=motion.TemplatePath,
    soundtrack=soundtrack==null?null:AudioValue(soundtrack),soundtrackUnavailable=motion.SoundtrackUnavailable,cameraSlot=motion.CameraSlot??ReadMotionCameraSlot(motion.Html) };
  }

  static HtmlMotionClip FindMotion(EditDocument doc,string id,string path) {
   return doc.MotionClips.FirstOrDefault(m=>(id!=null && (m.Id==id || m.MainId==id || m.AssetId==id)) ||
    (path!=null && string.Equals(MotionAssetPath(doc,m),path,StringComparison.OrdinalIgnoreCase)));
  }

  static string ProjectMotionHtml(EditDocument doc,string path) {
   var existing=FindMotion(doc,null,path);
   if(existing!=null)return existing.Html;
   var owned=doc.Assets.FirstOrDefault(a=>string.Equals(MediaView(a,ProjectMediaDirectory(doc),"project").path,path,StringComparison.OrdinalIgnoreCase));
   if(owned==null || owned.Kind!="animation")throw new ArgumentException("Choose a motion path returned by this project's MCP tools.");
   return ReadHtml(path);
  }

  internal static Dictionary<string,object> RenderMotionEdits(EditDocument doc,Dictionary<string,object> edits) {
   if(edits.Count==0)return edits;
   var result=new Dictionary<string,object>();
   foreach(var pair in edits) {
    var fields=new Dictionary<string,object>(Map(pair.Value));
    if(fields.ContainsKey("image")){
     string path=StringArg(fields,"image");
     string folder=ProjectMediaDirectory(doc);
     var asset=doc.Assets.FirstOrDefault(a=>a.Kind=="image" && string.Equals(MediaView(a,folder,"project").path,path,StringComparison.OrdinalIgnoreCase));
     if(asset==null || !File.Exists(path))throw new ArgumentException("Motion image slots require an existing image owned by this project.");
     if(new FileInfo(path).Length>8*1024*1024)throw new ArgumentException("Motion image slots are limited to 8 MB.");
     string ext=Path.GetExtension(path).ToLowerInvariant();
     string mime=ext==".jpg"||ext==".jpeg"?"jpeg":ext==".png"?"png":ext==".webp"?"webp":ext==".gif"?"gif":null;
     if(mime==null)throw new ArgumentException("Use PNG, JPEG, WebP or GIF for a motion image slot.");
     fields["image"]="data:image/"+mime+";base64,"+Convert.ToBase64String(File.ReadAllBytes(path));
    }
    result.Add(pair.Key,fields);
   }
   return result;
  }

  void MotionViewport(EditDocument doc,out int width,out int height,int edge=720) {
   double aspect=SceneLayout.Aspect(doc);
   width=(int)Math.Round(edge*Math.Min(1,aspect));
   height=(int)Math.Round(edge*Math.Min(1,1/aspect));
  }

  static HtmlMotionClip RequireTimelineMotion(EditDocument doc,string id) {
   var motion=FindMotion(doc,id,null)??doc.MotionClips.FirstOrDefault(m=>m.MainId==id);
   if(motion==null)throw new ArgumentException("Unknown timeline motion id.");
   return motion;
  }

  int[] MotionSampleViewport(EditDocument doc,HtmlMotionClip instance,double localTime) {
   int width,height;
   MotionViewport(doc,out width,out height);
   int w=width,h=height;
   if(instance!=null&&instance.MainId!=null){
    // HTML uses source time; the owning scene is sampled on the output timeline.
    double offset=(localTime-instance.SourceStart)/ProjectMotion.MotionSpeed(doc,instance);
    double time=instance.Start+Math.Max(0,Math.Min(offset,instance.Duration-1e-8));
    var cut=doc.CutAt(time);
    if(cut!=null&&cut.Id==instance.MainId&&cut.MacInsertedMedia)
     ProjectMotion.MacMainViewport(doc,instance,cut,time,width,height,ProjectOpening.At(doc,time,"screen"),out w,out h);
   }
   double scale=instance==null?1:Math.Min(1,4096.0/Math.Max(w,h));
   return new[]{Math.Max(2,(int)(w*scale)),Math.Max(2,(int)(h*scale))};
  }

  async Task<string> MeasureMotion(Dictionary<string,object> args) {
   Keys(args,"id","time");
   var doc=Doc;string revision=ParityRevision;
   var instance=RequireTimelineMotion(doc,StringArg(args,"id"));
   double time=Bounded(args,"time",instance.SourceStart,0,3600);
   int[] size=MotionSampleViewport(doc,instance,time);
   var edits=RenderMotionEdits(doc,instance.ElementEdits);
   var result=await Task.Run(()=>MotionBrowser.Measure(instance.Html,time,size[0],size[1],instance.Properties,edits));
   if(!Object.ReferenceEquals(Doc,doc)||ParityRevision!=revision)throw new ArgumentException("The project changed during HTML inspection.");
   result["motionId"]=instance.Id;result["sourceTime"]=time;result["revision"]=revision;
   return McpPipe.Json().Serialize(result);
  }

  async Task<string> PreviewMotion(Dictionary<string,object> args) {
   bool clipPreview=args.ContainsKey("id");
   if(clipPreview==args.ContainsKey("path"))
    throw new ArgumentException("Supply exactly one timeline motion id or project-owned path.");
   string reference=clipPreview?null:StringArg(args,"path");
   var instance=clipPreview?RequireTimelineMotion(Doc,StringArg(args,"id")):FindMotion(Doc,null,reference);
   string html=instance==null?ProjectMotionHtml(Doc,reference):instance.Html;
   var times=args.ContainsKey("times")
    ?Items(args,"times").Cast<object>().Select(value=>McpNumber(new Dictionary<string,object>{{"time",value}},"time")).ToArray()
    :new[]{.3,1d,2d};
   if(times.Length==0 || times.Length>12 || times.Any(t=>t<0 || t>3600))throw new ArgumentException("Provide 1 to 12 nonnegative sample times.");
   var props=args.ContainsKey("params")?Map(args["params"]):instance==null?ScriptData(html,"dogsc-params"):instance.Properties;
   var edits=instance==null?null:RenderMotionEdits(Doc,instance.ElementEdits);
   var viewports=times.Select(localTime=>MotionSampleViewport(Doc,clipPreview?instance:null,localTime)).ToArray();
   var paths=await Task.Run(()=>{
    var frames=new List<string>();
    try {
     for(int i=0;i<times.Length;i++) {
      var size=viewports[i];
      var pixels=MotionBrowser.Render(html,times[i],size[0],size[1],props,edits);
      string output=Path.Combine(Path.GetTempPath(),"DogSC-motion-"+Guid.NewGuid().ToString("N")+".png");
      File.WriteAllBytes(output,pixels);frames.Add(output);
     }
     return frames.ToArray();
    } catch {foreach(string frame in frames)File.Delete(frame);throw;}
   });
   return McpPipe.Json().Serialize(new {paths});
  }

  async Task<string> CreateMotion(Dictionary<string,object> args,bool reviewedLocal=false,ProjectMedia sourceAsset=null,
   Tuple<double,double> markedRange=null,string visualLane=null) {
   if(reviewedLocal&&McpEditorBusy())throw new ArgumentException("The editor is busy. Finish the current interaction and retry.");
   var startingPipe=mcpPipe;
   string ticket=ParityRevision;
   object expected;
   if(args.TryGetValue("revision",out expected)&&!Equals(expected,ticket))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   string name=StringArg(args,"name").Trim();
   string placement=StringArg(args,"placement");
   if(name.Length==0 || name.Length>250 || (placement!="overlay" && placement!="main"))
    throw new ArgumentException("Supply a motion name and use main or overlay for placement.");
   bool fromTemplate=args.ContainsKey("templatePath");
   if(fromTemplate==args.ContainsKey("html"))throw new ArgumentException("Supply exactly one of html or templatePath.");
   string relative=fromTemplate?StringArg(args,"templatePath"):null;
   string html=EmbedReferencedSamples(fromTemplate?ReadHtml(TemplatePath(relative)):StringArg(args,"html"),
    sampleTemplate => ReadHtml(TemplatePath(sampleTemplate)));
   if(Encoding.UTF8.GetByteCount(html)>ProjectMotion.MaxHtml)throw new ArgumentException("DogSC HTML must be at most 1 MB.");
   double sourceStart=markedRange==null?0:markedRange.Item1;
   double duration=markedRange==null?Bounded(args,"duration",MotionDuration(html,3),.05,300):markedRange.Item2-sourceStart;
   double sourceLength=markedRange==null?0:MotionPreviewDuration(html);
   double start=Bounded(args,"start",position,0,Doc.Length);
   if(args.ContainsKey("speechAnchor")) {
    if(args.ContainsKey("start"))throw new ArgumentException("Use start or speechAnchor.");
    var anchor=Map(args["speechAnchor"]);
    var analysis=CurrentSpeech(anchor);
    var word=Word(analysis,anchor,"word",SpeechWordIndexBase(anchor));
    start=word.s-Bounded(anchor,"localTime",0,0,duration);
    if(start<0)throw new ArgumentException("Motion would start before the program.");
   }
   if(placement=="overlay") {
    duration=Math.Min(duration,Doc.Length-start);
    if(duration<.05)throw new ArgumentException("The overlay needs at least 0.05 seconds inside the program.");
   }
   bool copy=BooleanArg(args,"copy",false);
   var matching=Doc.MotionClips.Where(m=>sourceAsset==null?m.Name==name:m.AssetId==sourceAsset.Id).ToArray();
   var reusable=copy?null:matching.FirstOrDefault(m=>m.Html==html);
   if(!copy&&matching.Length>0&&reusable==null)
    throw new ArgumentException("A current motion already has this name. Use html_update or copy:true.");
   if(copy){
    var names=new HashSet<string>(Doc.Assets.Where(a=>a.Kind=="animation").Select(a=>a.Name)
     .Concat(Doc.MotionClips.Select(m=>m.Name)));
    string originalName=name;
    for(int suffix=2;names.Contains(name);suffix++)name=originalName+" "+suffix;
   }
   var clip=new HtmlMotionClip {AssetId=sourceAsset!=null?sourceAsset.Id:(reusable==null?null:reusable.AssetId)??Guid.NewGuid().ToString("N"),
    CustomSoundtrack=args.ContainsKey("sound")||args.ContainsKey("soundPath"),Name=name,Html=html,TemplatePath=relative,
    Start=start,Duration=duration,SourceStart=sourceStart,SourceDuration=markedRange==null?duration:sourceLength,TimelineLane=visualLane,
    X=Bounded(args,"x",.5,0,1),Y=Bounded(args,"y",.5,0,1),Width=Bounded(args,"width",1,.02,ProjectMotion.MaxWidth),
    Framed=BooleanArg(args,"framed",false),Properties=ScriptData(html,"dogsc-params")};
   var original=copy?null:matching.FirstOrDefault(m=>m.Html==clip.Html && m.Start==clip.Start &&
    (m.MainId!=null)==(placement=="main") && m.Duration==clip.Duration && m.SourceStart==clip.SourceStart &&
    m.X==clip.X && m.Y==clip.Y && m.Width==clip.Width && m.Framed==clip.Framed && m.TimelineLane==visualLane);
   if(original!=null)
    return McpPipe.Json().Serialize(new {id=original.Id,assetId=original.AssetId,path=MotionAssetPath(Doc,original),
     revision=ParityRevision,clip=MotionValue(Doc,original)});
   int w,h;
   MotionViewport(Doc,out w,out h,320);
   await Task.Run(()=>MotionBrowser.Render(html,0,w,h,clip.Properties));
   if((reviewedLocal?!ReferenceEquals(startingPipe,mcpPipe)||McpEditorBusy():mcpPipe==null)||ticket!=ParityRevision)throw new ArgumentException("The project changed while creating the motion.");
   string path=sourceAsset==null?SaveMotionSource(Doc,html,clip.AssetId):ProjectAssetPath(sourceAsset,ProjectMediaDirectory(Doc));
   var soundtrack=await MotionSoundtrack(args,clothSource:html,start:start,duration:duration+sourceStart,name:name,ticket:ticket,reviewedLocal:reviewedLocal);
   if((reviewedLocal?!ReferenceEquals(startingPipe,mcpPipe)||McpEditorBusy():mcpPipe==null)||ticket!=ParityRevision)throw new ArgumentException("The project changed while creating the motion.");
   CommitParity(args,d=>{
    if(placement=="main"){
     var cut=InsertBlack(d,start,duration);
     clip.MainId=cut.Id;
     cut.Start=sourceStart;cut.End=sourceStart+duration;
    }
    if(soundtrack!=null){clip.AudioId=soundtrack.Id;d.AudioClips.Add(soundtrack);}
    if(reusable!=null&&reusable.AssetId==null)
     d.MotionClips.First(m=>m.Id==reusable.Id).AssetId=clip.AssetId;
    d.MotionClips.Add(clip);
    d.StackVisualDrop("m:"+clip.Id,visualLane);
    if(sourceAsset==null)RegisterMotionAsset(d,clip,path);
   });
   return McpPipe.Json().Serialize(new {id=clip.Id,assetId=clip.AssetId,path,revision=ParityRevision,clip=MotionValue(Doc,clip)});
  }

  async Task<AudioClip> MotionSoundtrack(Dictionary<string,object> args,string clothSource,double start,double duration,string name,string ticket,bool reviewedLocal=false) {
   bool synth=args.ContainsKey("sound"), file=args.ContainsKey("soundPath");
   if(synth && file)throw new ArgumentException("Use sound or soundPath.");
   ArrayList events = synth ? Items(args,"sound") : null;
   if(!synth && !file) {
    var embedded = Regex.Match(clothSource, @"<script\b[^>]*\bid\s*=\s*(['""])dogsc-sound\1[^>]*>(.*?)</script\s*>",
     RegexOptions.IgnoreCase | RegexOptions.Singleline);
    if(!embedded.Success) return null;
    var parsed = EditDocument.Serializer().DeserializeObject(embedded.Groups[2].Value);
    events = parsed as ArrayList;
    if(events==null) {
     var array = parsed as object[];
     if(array==null) throw new ArgumentException("dogsc-sound must contain an array of audio events.");
     events = new ArrayList(array);
    }
    if(events.Count==0)return null;
    synth=true;
   }
   string soundPath;
   double length;
   if(synth) {
    var score=ParseMotionScore(events, args.ContainsKey("sound") ? new Dictionary<string,object>() : ScriptData(clothSource,"dogsc-samples"));
    string folder=ProjectMediaDirectory(Doc);
    Directory.CreateDirectory(folder);
    soundPath=Path.Combine(folder,"motion-audio-"+Guid.NewGuid().ToString("N")+".m4a");
    length=await Task.Run(()=>RenderSound(score,soundPath,duration));
   } else {
    soundPath=StringArg(args,"soundPath");
    if(!Path.IsPathRooted(soundPath) || soundPath.StartsWith(@"\\"))
     throw new ArgumentException("Use a local soundtrack path.");
    length=await Task.Run(()=>ProjectAudio.ProbeAudio(soundPath));
   }
   if((mcpPipe==null&&!reviewedLocal) || ticket!=ParityRevision) {
    if(synth && File.Exists(soundPath))File.Delete(soundPath);
    throw new ArgumentException("The project changed while reading the soundtrack.");
   }
   return new AudioClip {Name=name,Path=soundPath,Start=start,Duration=Math.Min(duration,length),SourceDuration=length,Kind="effect",Volume=1};
  }

  static SoundEvent[] ParseMotionScore(ArrayList events, Dictionary<string,object> samples) {
   if(samples.Count==0) return ParseSoundEvents(events);
   if(events.Count>128) throw new ArgumentException("Too many motion sound events.");
   return events.Cast<object>().Select(item => {
    var fields=Map(item);
    object sample;
    if(!samples.TryGetValue(StringArg(fields,"type"),out sample))
     return ParseSoundEvents(new ArrayList {fields})[0];
    var uri=sample as string;
    const string prefix="data:audio/wav;base64,";
    if(uri==null || !uri.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
     throw new ArgumentException("Motion samples must be WAV data URLs.");
    var bytes=Convert.FromBase64String(uri.Substring(prefix.Length));
    using(var stream=new MemoryStream(bytes))
    using(var reader=new BinaryReader(stream)) {
     if(bytes.Length<44 || reader.ReadUInt32()!=0x46464952) throw new ArgumentException("Invalid WAV sample.");
     reader.ReadUInt32();
     if(reader.ReadUInt32()!=0x45564157)throw new ArgumentException("Invalid WAV sample.");
     int channels=0;
     while(stream.Length-stream.Position>=8) {
      uint tag=reader.ReadUInt32(), size=reader.ReadUInt32();
      long end=stream.Position+size;
      if(end>stream.Length)break;
      if(tag==0x20746d66 && size>=16) {
       int encoding=reader.ReadUInt16();
       channels=reader.ReadUInt16();
       int rate=reader.ReadInt32();
       reader.ReadUInt32(); reader.ReadUInt16();
       if(encoding!=1 || (channels!=1&&channels!=2) || rate!=24000 || reader.ReadUInt16()!=16)
        throw new ArgumentException("Motion WAV samples require 24 kHz 16-bit mono or stereo PCM.");
      }
      if(tag==0x61746164 && channels!=0 && size>0 && size%(channels*2)==0) {
       var pcm=new short[size/2];
       for(int i=0;i<pcm.Length;i++)pcm[i]=reader.ReadInt16();
       return new SoundEvent { Wave=pcm, WaveChannels=channels, At=Bounded(fields,"at",0,0,300),
        Volume=Bounded(fields,"volume",1,0,1.5), Duration=pcm.Length/(channels*24000.0) };
      }
      stream.Position=end+(size&1);
     }
     throw new ArgumentException("Missing PCM data in motion WAV sample.");
    }
   }).ToArray();
  }

  async Task<string> UpdateMotion(Dictionary<string,object> args) {
   if(args.ContainsKey("id")==args.ContainsKey("path"))
    throw new ArgumentException("Supply exactly one motion id or project-owned path.");
   string ticket=ParityRevision, id=StringArg(args,"id",""), path=StringArg(args,"path","");
   var existing=FindMotion(Doc,id,path);
   if(existing==null)throw new ArgumentException("Unknown project motion.");
   string html=EmbedReferencedSamples(StringArg(args,"html"),sampleTemplate => ReadHtml(TemplatePath(sampleTemplate)));
   if(Encoding.UTF8.GetByteCount(html)>ProjectMotion.MaxHtml)throw new ArgumentException("DogSC HTML must be at most 1 MB.");
   object expected;
   if(args.TryGetValue("revision",out expected)&&!Equals(expected,ticket))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   string foundId=existing.Id;
   var targets=Doc.MotionClips.Where(m=>m.Id==foundId||
    existing.AssetId!=null&&m.AssetId==existing.AssetId&&m.Html==existing.Html).ToArray();
   string updatedPath=MotionSourcePath(Doc,html,existing.AssetId);
   if(html==existing.Html)
    return McpPipe.Json().Serialize(new {id=foundId,assetId=existing.AssetId,path=MotionAssetPath(Doc,existing),unchanged=true,
     revision=ticket,clip=MotionValue(Doc,existing)});

   var properties=new Dictionary<string,Dictionary<string,object>>();
   var soundtracks=new Dictionary<string,AudioClip>();
   var json=McpPipe.Json();
   var previousScore=MotionScriptValue(existing.Html,"dogsc-sound");
   var nextScore=MotionScriptValue(html,"dogsc-sound");
   bool scoreChanged=json.Serialize(previousScore)!=json.Serialize(nextScore)||
    (nextScore!=null&&json.Serialize(ScriptData(existing.Html,"dogsc-samples"))!=json.Serialize(ScriptData(html,"dogsc-samples")));
   var oldSlot=ReadMotionCameraSlot(existing.Html);
   var newSlot=ReadMotionCameraSlot(html);
   int w,h;
   MotionViewport(Doc,out w,out h,320);
   foreach(var target in targets){
    var props=ScriptData(html,"dogsc-params");
    foreach(var pair in target.Properties)if(props.ContainsKey(pair.Key))props[pair.Key]=pair.Value;
    await Task.Run(()=>MotionBrowser.Render(html,0,w,h,props));
    if(mcpPipe==null||ticket!=ParityRevision)throw new ArgumentException("The project changed while updating the motion.");
    properties.Add(target.Id,props);
    if(scoreChanged&&!target.CustomSoundtrack)
     soundtracks.Add(target.Id,nextScore==null?null:
      await MotionSoundtrack(args,html,target.Start,target.SourceDuration,target.Name,ticket));
   }
   if(mcpPipe==null||ticket!=ParityRevision)throw new ArgumentException("The project changed while updating the motion.");
   updatedPath=SaveMotionSource(Doc,html,existing.AssetId);
   CommitParity(args,d=>{
    RegisterMotionAsset(d,d.MotionClips.First(m=>m.Id==foundId),updatedPath);
    foreach(var motion in d.MotionClips.Where(m=>properties.ContainsKey(m.Id))){
     motion.Html=html;
     motion.Properties=properties[motion.Id];
     if(json.Serialize(NormalizeCameraSlot(motion.CameraSlot))==json.Serialize(oldSlot))motion.CameraSlot=newSlot;
     AudioClip soundtrack;
     if(!soundtracks.TryGetValue(motion.Id,out soundtrack))continue;
     var previous=d.AudioClips.FirstOrDefault(a=>a.Id==motion.AudioId);
     if(previous!=null)d.AudioClips.Remove(previous);
     motion.AudioId=null;motion.SoundtrackUnavailable=false;
     if(soundtrack==null)continue;
     if(previous!=null){
      soundtrack.Id=previous.Id;
      soundtrack.Volume=previous.Volume;
      soundtrack.FadeIn=previous.FadeIn;
      soundtrack.FadeOut=previous.FadeOut;
     }
     motion.AudioId=soundtrack.Id;
     d.AudioClips.Add(soundtrack);
    }
   });
   var updated=Doc.MotionClips.First(m=>m.Id==foundId);
   return McpPipe.Json().Serialize(new {id=foundId,assetId=updated.AssetId,path=updatedPath,unchanged=false,
    revision=ParityRevision,clip=MotionValue(Doc,updated)});
  }

  void RestoreMotionTemplate(string id){
   if(Doc==null||McpEditorBusy())return;
   var clip=Doc.MotionClips.FirstOrDefault(m=>m.Id==id&&m.MainId==null);
   if(clip==null)return;
   if(Doc.Assets.Any(a=>a.Kind=="animation"&&a.Id==clip.AssetId)&&!File.Exists(MotionAssetPath(Doc,clip))){
    Status(AgentUi("Relink the motion source in the project media library.","请在项目素材库重新关联动效源文件。"));
    return;
   }
   var slot=ReadMotionCameraSlot(clip.Html);
   double templateDuration=MotionDuration(clip.Html,double.NaN);
   bool restoreTime=EditDocument.Finite(templateDuration)&&templateDuration>0&&Doc.Length>clip.Start;
   double duration=restoreTime?Math.Min(templateDuration/clip.PlaybackRate,Doc.Length-clip.Start):clip.Duration;
   var json=EditDocument.Serializer();
   if(clip.Width==1&&clip.X==.5&&clip.Y==.5&&json.Serialize(NormalizeCameraSlot(clip.CameraSlot))==json.Serialize(slot)&&
    (!restoreTime||clip.SourceStart==0&&clip.Duration==duration&&clip.SourceDuration==templateDuration))return;
   CommitParity(new Dictionary<string,object>(),draft=>{
    var edited=draft.MotionClips.Single(m=>m.Id==id);
    var order=draft.VisualLayerKeys().ToList();
    bool wasPlaced=ProjectMotion.CanReorder(edited);
    edited.Width=1;edited.X=edited.Y=.5;edited.CameraSlot=slot;
    if(restoreTime){
     edited.SourceStart=0;edited.SourceDuration=templateDuration;edited.Duration=duration;
    }
    if(wasPlaced!=ProjectMotion.CanReorder(edited)){
     string key="m:"+id;
     if(wasPlaced)order.Remove(key);else order.Add(key);
     draft.SetVisualLayerKeys(order);
    }
   });
  }

  static void PatchMotion(EditDocument doc,HtmlMotionClip clip,Dictionary<string,object> patch) {
   Keys(patch,"timing","x","y","width","framed","properties","elementEdits","sourceStart","soundtrack","cameraSlot","playbackRate");
   if(clip.MainId!=null&&patch.ContainsKey("playbackRate"))throw new ArgumentException("Edit main motion speed on its main-track segment.");
   clip.PlaybackRate=Bounded(patch,"playbackRate",clip.PlaybackRate,.5,Cut.MaxSpeed);
   if(patch.ContainsKey("cameraSlot")){
    if(patch["cameraSlot"]==null)clip.CameraSlot=null;
    else{
     var fields=Map(patch["cameraSlot"]);
     Keys(fields,"x","y","width","height","aspect","radius","aboveGraphics","contentPosition","contentScale");
     var slot=new Dictionary<string,object>(clip.CameraSlot??ReadMotionCameraSlot(clip.Html)??new Dictionary<string,object>());
     foreach(var pair in fields)slot[pair.Key]=pair.Value;
     clip.CameraSlot=NormalizeCameraSlot(slot);
     if(clip.CameraSlot==null)throw new ArgumentException("Invalid camera slot bounds, layer or framing.");
    }
   }
   if(patch.ContainsKey("soundtrack")){
    var audio=doc.AudioClips.FirstOrDefault(a=>a.Id==clip.AudioId);
    if(audio==null)throw new ArgumentException("This motion has no soundtrack.");
    var mix=Map(patch["soundtrack"]);
    Keys(mix,"volume");
    audio.Volume=Bounded(mix,"volume",audio.Volume,0,1);
   }
   if(clip.MainId!=null&&(patch.ContainsKey("timing")||patch.ContainsKey("sourceStart")))
    throw new ArgumentException("Change main motion timing through its main-track segment.");
   if(patch.ContainsKey("timing")) {
    var time=Map(patch["timing"]);
    Keys(time,"start","duration");
    clip.Start=OptionalNumber(time,"start",clip.Start);
    clip.Duration=OptionalNumber(time,"duration",clip.Duration);
   }
   clip.SourceStart=OptionalNumber(patch,"sourceStart",clip.SourceStart);
   clip.X=Bounded(patch,"x",clip.X,0,1);
   clip.Y=Bounded(patch,"y",clip.Y,0,1);
   clip.Width=Bounded(patch,"width",clip.Width,.02,ProjectMotion.MaxWidth);
   clip.Framed=BooleanArg(patch,"framed",clip.Framed);
   if(patch.ContainsKey("properties"))foreach(var pair in Map(patch["properties"]))clip.Properties[pair.Key]=pair.Value;
   if(patch.ContainsKey("elementEdits"))foreach(var pair in Map(patch["elementEdits"])) {
    var existing=clip.ElementEdits.ContainsKey(pair.Key)?Map(clip.ElementEdits[pair.Key]):new Dictionary<string,object>();
    foreach(var value in Map(pair.Value))existing[value.Key]=value.Value;
    clip.ElementEdits[pair.Key]=existing;
   }
   RenderMotionEdits(doc,clip.ElementEdits);
  }

  bool SplitSelectedMotionLayer(){
   if(tab!=MotionLayerTab)return false;
   var clip=Doc.MotionClips.FirstOrDefault(m=>m.Id==selectedMotionLayerId&&m.MainId==null);
   return clip!=null&&SplitMotionLayer(clip,MotionPlayheadCutTime());
  }
  bool SplitMotionLayer(HtmlMotionClip clip,double at){
   double left=at-clip.Start,right=clip.End-at;
   if(!CanSplitPostClip(clip.Start,clip.End,at)){
    Status(AgentUi("Place the playhead inside the motion clip.","请把播放头放在动效片段内。"));
    return true;
   }
   var json=EditDocument.Serializer();
   var tail=json.Deserialize<HtmlMotionClip>(json.Serialize(clip));
   tail.Id=Guid.NewGuid().ToString("N");tail.Start=at;tail.Duration=right;
   tail.SourceStart+=left*ProjectMotion.MotionSpeed(Doc,clip);
   var audio=Doc.AudioClips.FirstOrDefault(a=>a.Id==clip.AudioId);
   var order=Doc.VisualLayerKeys().ToList();
   Checkpoint();
   clip.Duration=left;tail.AudioId=null;
   if(audio!=null&&tail.SourceStart<audio.SourceDuration){
    var sound=audio.Copy();
    tail.AudioId=sound.Id=Guid.NewGuid().ToString("N");
    sound.FadeIn=0;audio.FadeOut=0;
    Doc.AudioClips.Add(sound);
   }
   Doc.MotionClips.Add(tail);
   if(ProjectMotion.CanReorder(clip)){
    order.Insert(order.IndexOf("m:"+clip.Id)+1,"m:"+tail.Id);
    Doc.SetVisualLayerKeys(order);
   }
   primaryClipboardExtras.Clear();selectedMotionLayerId=tail.Id;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;tab=MotionLayerTab;
   Changed();BuildRail();BuildInspector();
   return true;
  }

  void DrawMotionTracks(double pixels) {
   if(Doc.MotionClips.Count==0)return;
   var labels=Find<System.Windows.Controls.StackPanel>("TimelineLabels");
   foreach(var clip in Doc.MotionClips) {
    Action label=()=>labels.Children.Add(new System.Windows.Controls.Border { Height=38,Child=CompactTrackLabel("cube","HTML 动效") });
    bool shared=ProjectMotion.CanReorder(clip);
    if(shared&&!visualClipRows.ContainsKey("m:"+clip.Id))continue;
    double y=shared?VisualTimelineRow("m:"+clip.Id):timeline.Height;
    if(!shared){label();timeline.Height+=38;}
    var bar=new System.Windows.Controls.Border {Width=Math.Max(3,clip.Duration*pixels-3),Height=28,
     Background=UI.Brush(dark?"#473C67":"#E5D8F9"),CornerRadius=new System.Windows.CornerRadius(6),
     Child=new System.Windows.Controls.TextBlock { Text=clip.Name,FontSize=11,
      TextTrimming=System.Windows.TextTrimming.CharacterEllipsis,Margin=new System.Windows.Thickness(6,4,4,2) },
     ToolTip=clip.Name,Tag=clip.Id};
   if(clip.MainId==null){
     bool reorderable=ProjectMotion.CanReorder(clip);
     if(reorderable)BindPrimaryClipboardExtra(bar,clip.Id);
     bar.Cursor=System.Windows.Input.Cursors.Hand;
     if(tab==MotionLayerTab&&selectedMotionLayerId==clip.Id){
      bar.BorderBrush=UI.Brush(dark?"#C8A9F0":"#7E53AB");bar.BorderThickness=new System.Windows.Thickness(2);
     }
     bool pressed=false;System.Windows.Point down=new System.Windows.Point();
     bar.MouseLeftButtonDown+=(s,e)=>{down=VisualDragPointer(e);pressed=bar.CaptureMouse();e.Handled=true;if(!pressed)SelectMotionLayer(clip.Id);};
     bar.LostMouseCapture+=(s,e)=>{
      if(!pressed)return;
      pressed=false;
      System.Windows.Controls.Canvas.SetTop(bar,y+3);
      System.Windows.Controls.Canvas.SetLeft(bar,clip.Start*pixels);
      PreviewTimelineCompanions(clip.Id,0,pixels);
     };
     bar.MouseMove+=(s,e)=>{
      if(!pressed||!reorderable)return;
      var at=VisualDragPointer(e);
      var drop=FindVisualRowDrop(down.Y,at.Y);
      System.Windows.Controls.Canvas.SetTop(bar,drop==null?y+3:drop.Row+3);
      double start=VisualTransferTime(clip.Start,down.X,at.X,pixels);
      start=Math.Abs(at.X-down.X)<4?clip.Start:EditDocument.Clamp(start,0,Math.Max(0,Doc.Length-clip.Duration));
      System.Windows.Controls.Canvas.SetLeft(bar,start*pixels);
      PreviewTimelineCompanions(clip.Id,start-clip.Start,pixels,"m:"+clip.Id,drop);
     };
     bar.MouseLeftButtonUp+=(s,e)=>{
      if(!pressed)return;
      var at=VisualDragPointer(e);pressed=false;bar.ReleaseMouseCapture();e.Handled=true;
      ClearGroupDragPreview();
      if(reorderable&&!IsTimelineGroupDrag(clip.Id)&&IsVisualTransferDrop(false,down.Y,at.X,at.Y,timeline.Width,timeline.Height))ChangeMotionTrack(clip.Id,true,VisualTransferTime(clip.Start,down.X,at.X,pixels));
      else {
       if(reorderable){
        var drop=FindVisualRowDrop(down.Y,at.Y);
        double start=VisualTransferTime(clip.Start,down.X,at.X,pixels);
        if(Math.Abs(at.X-down.X)<4)start=clip.Start;
        try{MoveExistingVisual("m:"+clip.Id,clip.Start,clip.Duration,start,drop);}
        catch(Exception ex){DrawTimeline();Error(ex);return;}
       }
       SelectMotionLayer(clip.Id);
      }
     };
    }
    System.Windows.Controls.Canvas.SetLeft(bar,clip.Start*pixels);
    System.Windows.Controls.Canvas.SetTop(bar,y+3);
    timeline.Children.Add(bar);
   }
  }
 }
}
