using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DogSC.Windows;

namespace DogSC.Replica {
 public sealed class AudioClip {
  public string Id = Guid.NewGuid().ToString("N");
  public string Name, Path, Kind = "music";
  public string TimelineLane;
  public bool FollowsRecording, IsMuted;
  public bool? DucksUnderSpeech;
  public string DetachedVideoGroup;
  public double VideoTimeAtAudioZero, VideoSecondsPerAudioSecond=1;
  public double? VideoRateAtDetach;
  public bool DetachedMicrophone,NormalizeRecordingSpeech;
  public double PlaybackRate=1;
  public double Start, Duration, SourceStart, SourceDuration, Volume = .4, FadeIn, FadeOut;
  public double End { get { return Start + Duration; } }
  internal AudioClip Copy(){return (AudioClip)MemberwiseClone();}
 }

 public sealed class SegmentAudioMix {
  public double? SystemVolume,MicrophoneVolume;
  public bool? IsSystemMuted,IsMicrophoneMuted;
  internal bool Empty {get{return !SystemVolume.HasValue&&!MicrophoneVolume.HasValue&&!IsSystemMuted.HasValue&&!IsMicrophoneMuted.HasValue;}}
  internal bool Valid {get{return new[]{SystemVolume,MicrophoneVolume}.All(v=>!v.HasValue||EditDocument.Finite(v.Value)&&v.Value>=0&&v.Value<=1);}}
 }
 public sealed class RecordingMicrophone {
  public string Path;
  public double Offset,Trim,Rate=1,SourceDuration;
  public double? SourceEnd;
  public List<RecordingSyncAnchor> SyncAnchors;
 }

 static class ProjectAudio {
  static IEnumerable<RecordingAsset> PlacedRecordings(EditDocument doc) {
   var ids=new HashSet<string>(doc.Cuts.Select(c=>c.RecordingAssetId),StringComparer.Ordinal);
   return doc.Recordings.Where(a=>ids.Contains(a.Id));
  }
  internal static bool HasSystemTracks(EditDocument doc) {
   return doc.AudioClips.Any(a=>a.FollowsRecording)||PlacedRecordings(doc).Any(a=>a.SystemAudio.Count!=0)||doc.Cuts.Any(c=>c.OverlayVideoOrigin!=null&&(doc.RecordingHasAudio(c)||c.InsertedVideoSound!=null));
  }
  static bool NativeMicForSpeech(EditDocument doc,Cut cut){
   var asset=doc.RecordingSource(cut);
   return cut.OverlayVideoOrigin==null&&(doc.RecordingHasAudio(cut)||asset!=null&&asset.Microphone!=null);
  }
  internal static bool HasSpeechTracks(EditDocument doc){
   if(HasMicrophoneTracks(doc)||EditableRecordingSpeech(doc).Any())return true;
   return doc.Cuts.Any(c=>{
    if(c.Black||c.OverlayVideoOrigin!=null||HasPrimaryAttachment(c)||NativeMicForSpeech(doc,c))return false;
    var asset=doc.RecordingSource(c);
    return (asset==null?c.SourcePath==null&&doc.AudioClips.Any(a=>a.FollowsRecording):asset.SystemAudio.Count>0);
   });
  }
  internal static bool HasMicrophoneTracks(EditDocument doc){
   return doc.Cuts.Any(c=>c.OverlayVideoOrigin==null&&doc.RecordingHasAudio(c))||PlacedRecordings(doc).Any(a=>a.Microphone!=null)||doc.AudioClips.Any(c=>c.DetachedMicrophone&&!c.IsMuted&&c.Volume>0);
  }
  internal static bool HasMix(EditDocument doc) { return doc.AudioClips.Count!=0 || doc.Cuts.Any(c=>c.InsertedVideoSound!=null||HasPrimaryAttachment(c)||c.Speed>2&&doc.RecordingHasAudio(c)) ||
   doc.VideoClips.Any(v=>(v.HasAudio||v.ReattachedAudio!=null)&&v.DetachedAudioGroup==null&&v.Volume>0&&(v.ReattachedAudio==null||v.ReattachedAudio.Any(p=>!p.IsMuted&&p.Volume>0))) ||
   doc.Cuts.Any(c=>c.SourcePath!=null||c.AudioOverride!=null)&&(doc.Audio||HasMicrophoneTracks(doc)||HasSystemTracks(doc)); }
  internal static bool HasPrimaryAttachment(Cut cut){return cut.DetachedPrimaryAudio!=null||cut.ReattachedPrimaryAudio!=null;}
  static double SegmentGain(Appearance baseStyle,Cut cut,bool system,bool native=true){
   if(native&&HasPrimaryAttachment(cut))return 0;
   var authored=cut.AudioOverride;
   if(authored==null)return system?baseStyle.SystemGain:baseStyle.RecordingGain;
   bool muted=system?(authored.IsSystemMuted??baseStyle.IsSystemMuted):(authored.IsMicrophoneMuted??baseStyle.IsMicrophoneMuted);
   double volume=system?(authored.SystemVolume??baseStyle.SystemVolume):(authored.MicrophoneVolume??baseStyle.Volume);
   return muted?0:volume;
  }

  internal static void Validate(EditDocument doc,HashSet<string> repairMedia=null) {
   if (doc.AudioClips == null) throw new ArgumentException("Missing audio tracks.");
   if(doc.Cuts.Any(c=>c.AudioOverride!=null&&!c.AudioOverride.Valid))throw new ArgumentException("Invalid segment audio mix.");
   foreach(var cut in doc.Cuts.Where(c=>c.InsertedVideoSound!=null)){
    var sound=cut.InsertedVideoSound;
    bool validMedia=cut.VideoSoundUnavailable?sound.SourceDuration==0:
     !String.IsNullOrEmpty(sound.Path)&&Path.IsPathRooted(sound.Path)&&!sound.Path.StartsWith(@"\\")&&
     (File.Exists(sound.Path)||repairMedia!=null&&repairMedia.Contains(sound.Path))&&sound.SourceDuration>0;
    if(cut.Black||cut.OverlayVideoOrigin==null||!validMedia||
     !new[]{sound.SourceDuration,sound.FadeIn,sound.FadeOut}.All(EditDocument.Finite)||sound.FadeIn<0||sound.FadeOut<0)
     throw new ArgumentException("Invalid main video soundtrack.");
   }
   foreach(var cut in doc.Cuts.Where(HasPrimaryAttachment)){
    Guid group;
    if(cut.Black||cut.DetachedPrimaryAudio!=null&&(!Guid.TryParseExact(cut.DetachedPrimaryAudio,"N",out group)||cut.ReattachedPrimaryAudio!=null)||
     cut.ReattachedPrimaryAudio!=null&&cut.ReattachedPrimaryAudio.Any(p=>!ValidPrimaryPart(p)||String.IsNullOrWhiteSpace(p.Path)||
      !Path.IsPathRooted(p.Path)||p.Path.StartsWith(@"\\")||!File.Exists(p.Path)&&
       !(cut.OverlayVideoOrigin!=null&&repairMedia!=null&&repairMedia.Contains(p.Path))||p.SourceStart<0||
      p.Duration<=0||p.SourceStart+p.Duration*p.PlaybackRate>p.SourceDuration+1e-8||p.Volume<0||p.Volume>1||
      p.FadeIn<0||p.FadeIn>p.Duration+1e-8||p.FadeOut<0||p.FadeOut>p.Duration+1e-8))
     throw new ArgumentException("Invalid recording audio attachment.");
   }
   var ids = new HashSet<string>();
   var motionAudio=new HashSet<string>(doc.MotionClips.Select(m=>m.AudioId));
   if(doc.Recordings.Any(a=>a.SystemAudio==null||a.SystemAudio.Any(t=>t==null||!t.FollowsRecording||!File.Exists(t.Path))))
    throw new ArgumentException("Invalid imported system audio.");
   foreach(var track in doc.Recordings.Select(a=>a.Microphone).Where(m=>m!=null)){
    if(String.IsNullOrEmpty(track.Path)||!Path.IsPathRooted(track.Path)||!File.Exists(track.Path)||
       new[]{track.Offset,track.Trim,track.Rate,track.SourceDuration,track.SourceEnd??track.SourceDuration}.Any(v=>!EditDocument.Finite(v))||
       !RecordingSyncAnchor.Valid(track.SyncAnchors)||track.Offset<0||track.Trim<0||track.Rate<.01||track.Rate>100||track.SourceDuration<=0||
       track.SourceEnd.HasValue&&track.SourceEnd.Value<track.Trim)
     throw new ArgumentException("Invalid imported microphone.");
   }
   foreach (var c in doc.AudioClips.Concat(doc.Recordings.SelectMany(a=>a.SystemAudio))) {
    if (c == null || string.IsNullOrEmpty(c.Id) || !ids.Add(c.Id) ||
        string.IsNullOrWhiteSpace(c.Path) || !Path.IsPathRooted(c.Path) || c.Path.StartsWith(@"\\") ||
        (c.Kind != "music" && c.Kind != "effect") ||
        new[] { c.Start, c.Duration, c.SourceStart, c.SourceDuration, c.Volume, c.FadeIn, c.FadeOut,c.PlaybackRate }.Any(v => !EditDocument.Finite(v)) ||
        c.Start < 0 || c.Duration < 0 || (c.Duration==0&&!motionAudio.Contains(c.Id)) || c.SourceStart < 0 ||
        c.SourceDuration <= 0 ||
        (c.FollowsRecording ? c.Kind != "effect" || c.Start != 0 || c.SourceStart != 0 :
         (c.DetachedVideoGroup==null && c.End > doc.Length + 1e-8) || c.SourceStart + c.Duration*ProjectMotion.SoundtrackSpeed(doc,c.Id,c.PlaybackRate) > c.SourceDuration + 1e-8) ||
        c.DetachedVideoGroup!=null&&!ValidPrimaryPart(c)||
        c.PlaybackRate<(c.DetachedVideoGroup==null?.5:.01)||c.PlaybackRate>(c.DetachedVideoGroup==null?2:400)||c.Volume < 0 || c.Volume > 1 || c.FadeIn < 0 || c.FadeOut < 0 ||
        c.FadeIn > c.Duration + 1e-8 || c.FadeOut > c.Duration + 1e-8)
     throw new ArgumentException("Invalid project audio clip.");
   }
  }

  internal static void TrimToProgram(EditDocument doc) {
   doc.AudioClips.RemoveAll(c => c.DetachedVideoGroup==null&&c.Start >= doc.Length);
   foreach (var c in doc.AudioClips) {
    if(c.DetachedVideoGroup!=null)continue;
    c.Duration = c.FollowsRecording ? doc.Length : Math.Min(c.Duration, doc.Length - c.Start);
    c.FadeIn = Math.Min(c.FadeIn, c.Duration);
    c.FadeOut = Math.Min(c.FadeOut, c.Duration);
   }
  }

  internal static string Voice(EditDocument doc) {
   if (!doc.Cuts.Any(c=>c.OverlayVideoOrigin==null&&doc.RecordingHasAudio(c))) return "anullsrc=r=48000:cl=stereo:d=" + Media.N(doc.Length) + "[out]";
   var inputs=StudioMedia.RecordingInputs(doc);
   var filter = new StringBuilder();
   for (int i = 0; i < doc.Cuts.Count; i++)
    filter.Append(StudioMedia.AudioSpan(doc.Cuts[i],StudioMedia.RecordingInputIndex(doc,doc.Cuts[i],inputs),doc.Cuts[i].OverlayVideoOrigin!=null||!doc.RecordingHasAudio(doc.Cuts[i])))
     .Append(",volume=").Append(Media.N(SegmentGain(doc.Style,doc.Cuts[i],false))).Append("[v").Append(i).AppendLine("];");
   for (int i = 0; i < doc.Cuts.Count; i++) filter.Append("[v").Append(i).Append("]");
   filter.Append("concat=n=").Append(doc.Cuts.Count).Append(":v=0:a=1[out]");
   return filter.ToString();
  }

  internal static bool TryProbeLocalSound(string path,out double duration){
   duration=0;
   using(var probe=Media.Start("ffprobe","-v error -protocol_whitelist file -select_streams a:0 "+
    "-show_entries stream=codec_type:format=duration -of default=nw=1:nk=1 "+Media.Q(path),true)){
    var errors=probe.StandardError.ReadToEndAsync();string result=probe.StandardOutput.ReadToEnd();
    probe.WaitForExit();
    var lines=result.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
    return probe.ExitCode==0&&lines.Length==2&&lines[0]=="audio"&&
     double.TryParse(lines[1],System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out duration)&&
     EditDocument.Finite(duration)&&duration>0;
   }
  }

  internal static double ProbeAudio(string path) {
   if (!File.Exists(path)) throw new ArgumentException("The audio file does not exist.");
   using (var probe = Media.Start("ffprobe",
    "-v error -select_streams a:0 -show_entries stream=codec_type -of default=nw=1:nk=1 " + Media.Q(path), true)) {
    var errors = probe.StandardError.ReadToEndAsync();
    string stream = probe.StandardOutput.ReadToEnd().Trim();
    probe.WaitForExit();
    if (probe.ExitCode != 0 || stream != "audio") throw new ArgumentException("The file has no readable audio stream.");
    return Media.Duration(path);
   }
  }

  static void AppendRecordingAudio(StringBuilder graph, EditDocument doc, AudioClip clip, int input, string sourceId,bool speechFallback=false) {
   string prefix = "recorded" + input + "_";
   for (int i = 0; i < doc.Cuts.Count; i++) {
    var cut = doc.Cuts[i];
    bool matches=sourceId==null?cut.SourcePath==null:cut.RecordingAssetId==sourceId;
    graph.Append(!matches||cut.Black||cut.Start >= clip.SourceDuration||speechFallback&&NativeMicForSpeech(doc,cut)
     ? "anullsrc=r=48000:cl=stereo:d=" + Media.N(cut.Length)
     : StudioMedia.AudioSpan(cut, input));
    graph.Append(",volume=").Append(Media.N(SegmentGain(doc.Style,cut,true)))
     .Append(",aformat=sample_rates=48000:channel_layouts=stereo[").Append(prefix).Append(i).AppendLine("];");
   }
   for (int i = 0; i < doc.Cuts.Count; i++) graph.Append("[").Append(prefix).Append(i).Append("]");
   graph.Append("concat=n=").Append(doc.Cuts.Count).Append(":v=0:a=1");
  }

  static void AppendAnchoredMicrophoneCut(StringBuilder graph,Cut cut,RecordingMicrophone track,int input,string label){
   double assetEnd=Math.Min(track.SourceDuration,track.SourceEnd??track.SourceDuration);
   double from=Math.Max(cut.Start,track.Offset),to=Math.Min(cut.End,track.Offset+(assetEnd-track.Trim)/track.Rate);
   var spans=new List<string>();
   Action<double> silence=length=>{
    if(length<1d/48000)return;
    string part=label+"s"+spans.Count;spans.Add(part);
    graph.Append("anullsrc=r=48000:cl=stereo:d=").Append(Media.N(length)).Append("[").Append(part).AppendLine("];");
   };
   if(to<=from){silence(cut.Length);}
   else{
    silence((from-cut.Start)/cut.Speed);
    var boundaries=new[]{from}.Concat(track.SyncAnchors.Where(a=>a.Time>from+1e-6&&a.Time<to-1e-6).Select(a=>a.Time)).Concat(new[]{to}).ToArray();
    Func<double,double> corrected=t=>EditDocument.Clamp(track.Trim+(t-track.Offset)*track.Rate+
     RecordingSyncAnchor.Correction(track.SyncAnchors,t),0,assetEnd);
    for(int i=0;i+1<boundaries.Length;i++){
     double duration=(boundaries[i+1]-boundaries[i])/cut.Speed;
     double start=corrected(boundaries[i]),end=corrected(boundaries[i+1]);
     if(duration<1d/48000)continue;
     if(end-start<1d/48000){silence(duration);continue;}
     string part=label+"s"+spans.Count;spans.Add(part);
     graph.Append("[").Append(input).Append(":a:0]atrim=start=").Append(Media.N(start))
      .Append(":duration=").Append(Media.N(end-start)).Append(",asetpts=PTS-STARTPTS");
     double rate=(end-start)/duration;
     while(rate>2){graph.Append(",atempo=2");rate/=2;}
     while(rate<.5){graph.Append(",atempo=0.5");rate*=2;}
     graph.Append(",atempo=").Append(Media.N(rate)).Append(",aformat=sample_rates=48000:channel_layouts=stereo,")
      .Append("asetpts=N/SR/TB,apad,atrim=duration=").Append(Media.N(duration))
      .Append("[").Append(part).AppendLine("];");
    }
    silence((cut.End-to)/cut.Speed);
   }
   if(spans.Count==0)silence(cut.Length);
   foreach(string part in spans)graph.Append("[").Append(part).Append("]");
   graph.Append("concat=n=").Append(spans.Count).Append(":v=0:a=1,asetpts=N/SR/TB,apad,atrim=duration=")
    .Append(Media.N(cut.Length)).Append("[").Append(label).AppendLine("];");
  }

  static void AppendMicrophone(StringBuilder graph,EditDocument doc,RecordingAsset asset,int input,string label){
   var track=asset.Microphone;
   double limit=track.Offset+(Math.Min(track.SourceDuration,track.SourceEnd??track.SourceDuration)-track.Trim)/track.Rate;
   for(int i=0;i<doc.Cuts.Count;i++){
    var cut=doc.Cuts[i];
    double from=Math.Max(cut.Start,track.Offset),to=Math.Min(cut.End,limit);
    if(!cut.Black&&cut.RecordingAssetId==asset.Id&&track.SyncAnchors!=null&&track.SyncAnchors.Count>0){
     string anchor=label+"anchor_"+i;
     AppendAnchoredMicrophoneCut(graph,cut,track,input,anchor);
     graph.Append("[").Append(anchor).Append("]");
     graph.Append("volume=").Append(Media.N(SegmentGain(doc.Style,cut,false))).Append("[").Append(label).Append("_").Append(i).AppendLine("];");
     continue;
    }
    if(cut.Black||cut.RecordingAssetId!=asset.Id||to-from<1d/48000){
     graph.Append("anullsrc=r=48000:cl=stereo:d=").Append(Media.N(cut.Length));
    }else{
     double rate=cut.Speed*track.Rate;
     graph.Append("[").Append(input).Append(":a:0]atrim=start=").Append(Media.N(track.Trim+(from-track.Offset)*track.Rate))
      .Append(":duration=").Append(Media.N((to-from)*track.Rate)).Append(",asetpts=PTS-STARTPTS");
     while(rate>2){graph.Append(",atempo=2");rate/=2;}
     while(rate<.5){graph.Append(",atempo=0.5");rate*=2;}
     graph.Append(",atempo=").Append(Media.N(rate)).Append(",aformat=sample_rates=48000:channel_layouts=stereo,adelay=")
      .Append((long)Math.Round((from-cut.Start)/cut.Speed*48000)).Append("S:all=1,asetpts=N/SR/TB,apad,atrim=duration=").Append(Media.N(cut.Length));
    }
    graph.Append(",volume=").Append(Media.N(SegmentGain(doc.Style,cut,false)))
     .Append("[").Append(label).Append("_").Append(i).AppendLine("];");
   }
   for(int i=0;i<doc.Cuts.Count;i++)graph.Append("[").Append(label).Append("_").Append(i).Append("]");
   graph.Append("concat=n=").Append(doc.Cuts.Count).Append(":v=0:a=1[").Append(label).AppendLine("];");
  }

  // Mac v0.2.1 uses subtitle output ranges, not microphone amplitude, to
  // duck opted-in clips to 30 percent with 250 ms ramps.
  internal static IEnumerable<AudioClip> EditableRecordingSpeech(EditDocument doc){
   return doc.AudioClips.Concat(PrimarySound(doc)).Where(a=>(a.DetachedMicrophone||a.NormalizeRecordingSpeech)&&!a.IsMuted&&a.Volume>0&&a.Duration>0);
  }
  internal static void RenderSpeechWave(EditDocument doc,string wave,string filter,CancellationToken token){
   var graph=new StringBuilder(Voice(doc));
   var inputs=StudioMedia.RecordingInputs(doc);
   var arguments=new StringBuilder(StudioMedia.RecordingInputArguments(inputs));
   var microphones=PlacedRecordings(doc).Where(recording=>recording.Microphone!=null).ToArray();
   var moved=EditableRecordingSpeech(doc).ToArray();
   var fallback=doc.AudioClips.Where(a=>a.FollowsRecording).Select(track=>new KeyValuePair<AudioClip,string>(track,null))
    .Concat(PlacedRecordings(doc).SelectMany(asset=>asset.SystemAudio.Select(track=>new KeyValuePair<AudioClip,string>(track,asset.Id))))
    .Where(pair=>!pair.Key.IsMuted&&pair.Key.Volume>0&&doc.Cuts.Any(c=>!c.Black&&!HasPrimaryAttachment(c)&&!NativeMicForSpeech(doc,c)&&
     (pair.Value==null?c.SourcePath==null:c.RecordingAssetId==pair.Value))).ToArray();
   string output="out";
   if(microphones.Length>0||fallback.Length>0||moved.Length>0){
    var labels=new List<string>{"out"};graph.AppendLine(";");
    for(int i=0;i<microphones.Length;i++){
     var recording=microphones[i];string label="speechMic"+i;
     arguments.Append(" -i ").Append(Media.Q(recording.Microphone.Path));
     AppendMicrophone(graph,doc,recording,inputs.Length+i,label);
     labels.Add(label);
    }
    for(int i=0;i<fallback.Length;i++){
     var pair=fallback[i];string label="speechSystem"+i;
     arguments.Append(" -i ").Append(Media.Q(pair.Key.Path));
     AppendRecordingAudio(graph,doc,pair.Key,inputs.Length+microphones.Length+i,pair.Value,true);
     graph.Append(",volume=").Append(Media.N(pair.Key.Volume)).Append("[").Append(label).AppendLine("];");
     labels.Add(label);
    }
    for(int i=0;i<moved.Length;i++){
     var clip=moved[i];string label="editedSpeech"+i;
     arguments.Append(" -i ").Append(Media.Q(clip.Path));
     double speed=clip.PlaybackRate;
     graph.Append("[").Append(inputs.Length+microphones.Length+fallback.Length+i).Append(":a:0]atrim=start=").Append(Media.N(clip.SourceStart))
      .Append(":duration=").Append(Media.N(clip.Duration*speed)).Append(",asetpts=PTS-STARTPTS").Append(StudioMedia.AudioTempo(speed))
      .Append(",aformat=sample_rates=48000:channel_layouts=stereo,volume=").Append(Media.N(clip.Volume));
     double fadeIn=AudibleFade(clip.FadeIn,clip.Duration),fadeOut=AudibleFade(clip.FadeOut,clip.Duration);
     if(fadeIn>0)graph.Append(",afade=t=in:d=").Append(Media.N(fadeIn));
     if(fadeOut>0)graph.Append(",afade=t=out:st=").Append(Media.N(clip.Duration-fadeOut)).Append(":d=").Append(Media.N(fadeOut));
     graph.Append(",adelay=").Append((long)Math.Round(clip.Start*48000)).Append("S:all=1[").Append(label).AppendLine("];");
     labels.Add(label);
    }
    output="speechOut";Mix(graph,labels,output,true);
   }
   File.WriteAllText(filter,graph.ToString(),new UTF8Encoding(false));
   StudioMedia.Run("-v error -n "+arguments+" -/filter_complex "+Media.Q(filter)+
    " -map ["+output+"] -ar 16000 -ac 1 -c:a pcm_s16le "+Media.Q(wave),token);
  }

  internal static double AudibleFade(double requested,double duration){
   return Math.Min(Math.Max(0,requested),Math.Max(0,duration)/2);
  }
  internal static List<double[]> CaptionDuckingSpans(AudioClip clip,IEnumerable<SubtitleCue> speech) {
   const double ramp=.25;
   var spans=new List<double[]>();
   double fadeIn=AudibleFade(clip.FadeIn,clip.Duration),fadeOut=AudibleFade(clip.FadeOut,clip.Duration);
   foreach(var cue in speech.OrderBy(c=>c.Start)){
    double a=Math.Max(cue.Start-ramp,clip.Start+fadeIn),b=Math.Min(cue.End+ramp,clip.End-fadeOut);
    if(b-a<=2*ramp)continue;
    if(spans.Count>0&&a<=spans[spans.Count-1][1])spans[spans.Count-1][1]=Math.Max(spans[spans.Count-1][1],b);
    else spans.Add(new[]{a,b});
   }
   return spans;
  }

  static string CaptionGain(List<double[]> spans,int first,int end,double offset) {
   if(end-first==1){
    var span=spans[first];
    return "1-0.7*clip(min((t-"+Media.N(span[0]-offset)+")/0.25,("+Media.N(span[1]-offset)+"-t)/0.25),0,1)";
   }
   int middle=first+(end-first)/2;
   return "if(lt(t,"+Media.N(spans[middle][0]-offset)+"),"+
    CaptionGain(spans,first,middle,offset)+","+CaptionGain(spans,middle,end,offset)+")";
  }

  internal static void Render(EditDocument doc, string output, CancellationToken token,double rangeStart=0,double? rangeEnd=null) {
   double stop=rangeEnd??doc.Length;
   if(!EditDocument.Finite(rangeStart)||!EditDocument.Finite(stop)||rangeStart<0||stop<=rangeStart||stop>doc.Length+1e-8)
    throw new ArgumentException("The audio export interval must be inside the program.");
   bool partial=rangeStart>1e-8||stop<doc.Length-1e-8;
   string filterFile = output + ".filter-" + Guid.NewGuid().ToString("N");
   try {
    var graph = new StringBuilder(Voice(doc));
    var recordingInputs=StudioMedia.RecordingInputs(doc);
    var inputs = new StringBuilder(StudioMedia.RecordingInputArguments(recordingInputs));
    string map = "out";
    var videoAudio=doc.VideoClips.SelectMany(VideoSound).Where(v=>v.Volume>0&&!v.IsMuted).ToArray();
    var linked=PlacedRecordings(doc).SelectMany(source=>source.SystemAudio.Select(track=>
     new KeyValuePair<AudioClip,string>(track,source.Id))).ToDictionary(pair=>pair.Key,pair=>pair.Value);
    var projectAudio=doc.AudioClips.Where(a=>a.Duration>0).Concat(linked.Keys).Concat(PrimarySound(doc)).ToArray();
    var clips=projectAudio.Concat(videoAudio).ToArray();
    var microphones=PlacedRecordings(doc).Where(a=>a.Microphone!=null).ToArray();
    if (clips.Length != 0||microphones.Length!=0) {
     graph.AppendLine(";");
     var music = new List<string>();
     var effects = new List<string>();
     var primaryVoices = new List<string>();
     bool timedSpeech=doc.Subtitles.Count>0;
     for (int i = 0; i < clips.Length; i++) {
      var clip = clips[i];
      double speed=i<projectAudio.Length?ProjectMotion.SoundtrackSpeed(doc,clip.Id,clip.PlaybackRate):videoAudio[i-projectAudio.Length].PlaybackRate;
      if (!File.Exists(clip.Path)) throw new ArgumentException("Missing audio file: " + clip.Name);
      string label = "layer" + i;
      inputs.Append(" -i ").Append(Media.Q(clip.Path));
      int input=i+recordingInputs.Length;
      string sourceId;
      linked.TryGetValue(clip,out sourceId);
      if (clip.FollowsRecording) AppendRecordingAudio(graph, doc, clip, input, sourceId);
      else{
       graph.Append("[").Append(input).Append(":a:0]atrim=start=").Append(Media.N(clip.SourceStart))
        .Append(":duration=").Append(Media.N(clip.Duration*speed)).Append(",asetpts=PTS-STARTPTS");
       while(speed>2){graph.Append(",atempo=2");speed/=2;}
       while(speed<.5){graph.Append(",atempo=0.5");speed*=2;}
       graph.Append(",atempo=").Append(Media.N(speed)).Append(",aformat=sample_rates=48000:channel_layouts=stereo");
      }
      graph.Append(",volume=").Append(Media.N(clip.IsMuted?0:clip.Volume));
      bool ducks=!clip.FollowsRecording&&(clip.DucksUnderSpeech??(clip.Kind=="music"));
      if(ducks&&timedSpeech){
       var spans=CaptionDuckingSpans(clip,doc.Subtitles);
       if(spans.Count>0)
        graph.Append(",volume='").Append(CaptionGain(spans,0,spans.Count,clip.Start)).Append("':eval=frame");
      }
      double fadeIn=AudibleFade(clip.FadeIn,clip.Duration),fadeOut=AudibleFade(clip.FadeOut,clip.Duration);
      if (fadeIn>0) graph.Append(",afade=t=in:d=").Append(Media.N(fadeIn));
      if (fadeOut>0) graph.Append(",afade=t=out:st=").Append(Media.N(clip.Duration-fadeOut))
       .Append(":d=").Append(Media.N(fadeOut));
      graph.Append(",adelay=").Append((long)Math.Round(clip.Start * 48000)).Append("S:all=1[")
       .Append(label).AppendLine("];");
      (clip.DetachedMicrophone||clip.NormalizeRecordingSpeech?primaryVoices:ducks&&!timedSpeech?music:effects).Add(label);
     }
     string voice = "out";
     if(microphones.Length!=0||primaryVoices.Count!=0){
      var voices=new List<string>{voice};voices.AddRange(primaryVoices);
      for(int i=0;i<microphones.Length;i++){
       var asset=microphones[i];
       string label="mic"+i;
       inputs.Append(" -i ").Append(Media.Q(asset.Microphone.Path));
       AppendMicrophone(graph,doc,asset,recordingInputs.Length+clips.Length+i,label);
       voices.Add(label);
      }
      Mix(graph,voices,"recordingVoice",true);
      graph.AppendLine(";");
      voice="recordingVoice";
     }
     bool duck=HasMicrophoneTracks(doc);
     if (music.Count > 0) {
      if (duck) {
       graph.Append("[").Append(voice).AppendLine("]asplit[voice][sidechain];");
       voice = "voice";
      }
      Mix(graph, music, "music", false);
      graph.AppendLine(";");
      if (duck)
       graph.AppendLine("[music][sidechain]sidechaincompress=threshold=0.035:ratio=6:attack=20:release=260[ducked];");
      effects.Add(duck ? "ducked" : "music");
     }
     effects.Insert(0, voice);
     Mix(graph, effects, "sum", true);
     graph.Append(";[sum]alimiter=limit=0.95:level=0:latency=1,atrim=duration=")
      .Append(Media.N(doc.Length)).Append("[mixed]");
     map = "mixed";
    }
    if(partial){
     graph.Append(";[").Append(map).Append("]atrim=start=").Append(Media.N(rangeStart))
      .Append(":end=").Append(Media.N(stop)).Append(",asetpts=PTS-STARTPTS[exportAudio]");
     map="exportAudio";
    }
    File.WriteAllText(filterFile, graph.ToString(), new UTF8Encoding(false));
    StudioMedia.Run("-v error -n " + inputs + " -/filter_complex " + Media.Q(filterFile) +
     " -map [" + map + "] -c:a aac " + Media.Q(output), token);
   } finally {
    if (File.Exists(filterFile)) File.Delete(filterFile);
   }
  }

  static bool ValidPrimaryPart(AudioClip p){
   Guid group;
   return p!=null&&Guid.TryParseExact(p.DetachedVideoGroup,"N",out group)&&
    new[]{p.VideoTimeAtAudioZero,p.VideoSecondsPerAudioSecond,p.SourceDuration,p.SourceStart,p.Duration,p.PlaybackRate,
     p.FadeIn,p.FadeOut,p.Volume}.All(EditDocument.Finite)&&p.VideoSecondsPerAudioSecond>0&&p.PlaybackRate>0&&
     (!p.VideoRateAtDetach.HasValue||EditDocument.Finite(p.VideoRateAtDetach.Value)&&p.VideoRateAtDetach.Value>0);
  }
  internal static bool CanDetachPrimary(EditDocument doc,Cut cut){
   if(cut==null||cut.Black||cut.DetachedPrimaryAudio!=null)return false;
   if(cut.ReattachedPrimaryAudio!=null)return cut.ReattachedPrimaryAudio.Count>0;
   if(cut.OverlayVideoOrigin!=null)return MainVideoSound(doc,cut,0)!=null;
   var asset=doc.RecordingSource(cut);
   return doc.RecordingHasAudio(cut)||cut.SourcePath==null&&doc.AudioClips.Any(track=>track.FollowsRecording)||
    asset!=null&&(asset.Microphone!=null||asset.SystemAudio.Count>0);
  }
  static IEnumerable<AudioClip> AttachedPrimaryParts(EditDocument doc,Cut cut,double output){
   foreach(var part in cut.ReattachedPrimaryAudio){
    double ratio=part.VideoRateAtDetach.HasValue?part.VideoRateAtDetach.Value/part.PlaybackRate:part.VideoSecondsPerAudioSecond;
    double zero=part.VideoTimeAtAudioZero+part.SourceStart*(part.VideoSecondsPerAudioSecond-ratio);
    double from=Math.Max(part.SourceStart,(cut.Start-zero)/ratio);
    double end=part.SourceStart+part.Duration*part.PlaybackRate;
    double to=Math.Min(end,(cut.End-zero)/ratio);
    if((to-from)*ratio/cut.Speed<1d/48000)continue;
    double rate=cut.Speed/ratio;
    yield return new AudioClip{Name=part.Name,Path=part.Path,Kind="effect",DucksUnderSpeech=false,
     Start=output+(zero+from*ratio-cut.Start)/cut.Speed,
     SourceStart=from,SourceDuration=part.SourceDuration,Duration=(to-from)/rate,PlaybackRate=rate,
     Volume=part.Volume*SegmentGain(doc.Style,cut,!part.DetachedMicrophone,false),IsMuted=part.IsMuted,
     FadeIn=Math.Min((to-from)/rate,Math.Max(0,part.FadeIn*part.PlaybackRate-(from-part.SourceStart))/rate),
     FadeOut=Math.Min((to-from)/rate,Math.Max(0,part.FadeOut*part.PlaybackRate-(end-to))/rate),
     DetachedMicrophone=part.DetachedMicrophone,NormalizeRecordingSpeech=part.NormalizeRecordingSpeech,VideoTimeAtAudioZero=zero,VideoSecondsPerAudioSecond=ratio,VideoRateAtDetach=cut.Speed};
   }
  }
  static AudioClip MainVideoSound(EditDocument doc,Cut cut,double output){
   var authored=cut.InsertedVideoSound;
   if(cut.VideoSoundUnavailable||authored==null&&!doc.RecordingHasAudio(cut))return null;
   double sourceEnd=authored==null?cut.SourceDuration:authored.SourceDuration;
   double length=Math.Min(cut.Length,(sourceEnd-cut.Start)/cut.Speed);
   if(length<1d/48000)return null;
   return new AudioClip {Name=cut.OverlayVideoOrigin.Name,Path=authored==null?doc.RecordingPath(cut):authored.Path,
    Kind="effect",DucksUnderSpeech=false,Start=output,SourceStart=cut.Start,SourceDuration=sourceEnd,
    Duration=length,PlaybackRate=cut.Speed,Volume=SegmentGain(doc.Style,cut,true),
    FadeIn=authored==null?0:Math.Min(authored.FadeIn,length),FadeOut=authored==null?0:Math.Min(authored.FadeOut,length),
    VideoRateAtDetach=cut.Speed};
  }
  internal static IEnumerable<AudioClip> PrimarySound(EditDocument doc){
   double output=0;
   foreach(var cut in doc.Cuts){
    if(cut.ReattachedPrimaryAudio!=null)
     foreach(var part in AttachedPrimaryParts(doc,cut,output))yield return part;
    else if(cut.OverlayVideoOrigin!=null&&cut.DetachedPrimaryAudio==null){
     var sound=MainVideoSound(doc,cut,output);
     if(sound!=null)yield return sound;
    }
    output+=cut.Length;
   }
  }
  internal static IEnumerable<AudioClip> DetachablePrimaryParts(EditDocument doc,Cut cut){
   double output=doc.Cuts.TakeWhile(c=>c!=cut).Sum(c=>c.Length);
   if(cut.ReattachedPrimaryAudio!=null){
    foreach(var part in AttachedPrimaryParts(doc,cut,output))yield return part;
    yield break;
   }
   if(cut.OverlayVideoOrigin!=null){
    var sound=MainVideoSound(doc,cut,output);
    if(sound!=null)yield return sound;
    yield break;
   }
   Func<string,string,double,double,double,double,double,bool,double,AudioClip> create=(path,name,length,videoFrom,videoTo,audioFrom,audioTo,isVoice,gain)=>{
    if(videoTo-videoFrom<1e-6||audioTo-audioFrom<1e-6)return null;
    double ratio=(videoTo-videoFrom)/(audioTo-audioFrom);
    return new AudioClip {Path=path,Name=name,Kind="effect",DucksUnderSpeech=false,Start=output+(videoFrom-cut.Start)/cut.Speed,
     Duration=(videoTo-videoFrom)/cut.Speed,SourceStart=audioFrom,SourceDuration=length,PlaybackRate=cut.Speed/ratio,
     Volume=gain,DetachedMicrophone=isVoice,VideoTimeAtAudioZero=videoFrom-audioFrom*ratio,VideoSecondsPerAudioSecond=ratio,VideoRateAtDetach=cut.Speed};
   };
   var asset=doc.RecordingSource(cut);
   if(doc.RecordingHasAudio(cut)){
    bool micSource=cut.OverlayVideoOrigin==null;
    var sound=create(doc.RecordingPath(cut), "Video audio",cut.SourceLimit(doc.Duration),cut.Start,cut.End,cut.Start,cut.End,micSource,SegmentGain(doc.Style,cut,!micSource));
    if(sound!=null)yield return sound;
   }
   var system=asset!=null?asset.SystemAudio:(cut.SourcePath==null?doc.AudioClips.Where(p=>p.FollowsRecording):Enumerable.Empty<AudioClip>());
   foreach(var track in system){
    double end=Math.Min(cut.End,track.SourceDuration);
    var sound=create(track.Path,track.Name,track.SourceDuration,cut.Start,end,cut.Start,end,false,SegmentGain(doc.Style,cut,true)*(track.IsMuted?0:track.Volume));
    if(sound!=null){sound.NormalizeRecordingSpeech=!NativeMicForSpeech(doc,cut);yield return sound;}
   }
   var mic=asset==null?null:asset.Microphone;
   if(mic==null)yield break;
   double limit=Math.Min(mic.SourceDuration,mic.SourceEnd??mic.SourceDuration);
   double from=Math.Max(cut.Start,mic.Offset),to=Math.Min(cut.End,mic.Offset+(limit-mic.Trim)/mic.Rate);
   if(to<=from)yield break;
   var anchors=mic.SyncAnchors??new List<RecordingSyncAnchor>();
   double[] bounds=new[]{from}.Concat(anchors.Where(p=>p.Time>from&&p.Time<to).Select(p=>p.Time)).Concat(new[]{to}).ToArray();
   Func<double,double> time=t=>EditDocument.Clamp(mic.Trim+(t-mic.Offset)*mic.Rate+RecordingSyncAnchor.Correction(anchors,t),0,limit);
   for(int i=0;i+1<bounds.Length;i++){
    var sound=create(mic.Path,"Microphone",mic.SourceDuration,bounds[i],bounds[i+1],time(bounds[i]),time(bounds[i+1]),true,SegmentGain(doc.Style,cut,false));
    if(sound!=null)yield return sound;
   }
  }
  internal static IEnumerable<AudioClip> VideoSound(VideoClip clip){
   if((!clip.HasAudio&&clip.ReattachedAudio==null)||clip.DetachedAudioGroup!=null)yield break;
   if(clip.ReattachedAudio==null){
    yield return new AudioClip{Name=clip.Name,Path=clip.Path,Kind="effect",Start=clip.Start,
     Duration=clip.Duration,SourceStart=clip.SourceStart,SourceDuration=clip.SourceDuration,
     PlaybackRate=clip.PlaybackRate,Volume=clip.Volume,DucksUnderSpeech=false,VideoRateAtDetach=clip.PlaybackRate};
    yield break;
   }
   double end=clip.SourceStart+clip.Duration*clip.PlaybackRate;
   foreach(var part in clip.ReattachedAudio){
    double a=Math.Max(clip.SourceStart,part.SourceStart),b=Math.Min(end,part.SourceEnd);
    if(b-a<=1e-8)continue;
    double media=part.MediaStart??part.SourceStart,rate=part.MediaSecondsPerVideoSecond;
    yield return new AudioClip{Name=clip.Name,Path=part.MediaPath??clip.Path,Kind="effect",
     Start=clip.Start+(a-clip.SourceStart)/clip.PlaybackRate,SourceStart=media+(a-part.SourceStart)*rate,
     Duration=(b-a)/clip.PlaybackRate,SourceDuration=part.MediaDuration??clip.SourceDuration,PlaybackRate=clip.PlaybackRate*rate,
     Volume=clip.Volume*part.Volume,IsMuted=part.IsMuted,DucksUnderSpeech=false,
     VideoTimeAtAudioZero=part.SourceStart-media/rate,VideoSecondsPerAudioSecond=1/rate,VideoRateAtDetach=clip.PlaybackRate,
     FadeIn=Math.Max(0,part.FadeIn-(a-part.SourceStart))/clip.PlaybackRate,
     FadeOut=Math.Max(0,part.FadeOut-(part.SourceEnd-b))/clip.PlaybackRate};
   }
  }

  static void Mix(StringBuilder graph, List<string> labels, string output, bool program) {
   foreach (string label in labels) graph.Append("[").Append(label).Append("]");
   if (labels.Count == 1) graph.Append("anull");
   else graph.Append("amix=inputs=").Append(labels.Count)
    .Append(":normalize=0:dropout_transition=0:duration=").Append(program ? "first" : "longest");
   graph.Append("[").Append(output).Append("]");
  }
 }

 public partial class Studio {
  async Task<string> AddTimelineAudio(Dictionary<string, object> args) {
   double start = Bounded(args, "start", 0, 0, Doc.Length);
   if (start >= Doc.Length) throw new ArgumentException("Place audio before the end of the program.");
   string path = StringArg(args,"path");
   if (!Path.IsPathRooted(path) || path.StartsWith(@"\\"))
    throw new ArgumentException("Use an absolute local audio file path.");
   path = Path.GetFullPath(path);
   string kind = StringArg(args, "kind", "music"), revision = ParityRevision;
   if (kind != "music" && kind != "effect") throw new ArgumentException("Use music or effect for kind.");
   object expected;
   if (args.TryGetValue("revision", out expected) && !Equals(expected, revision))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   double sourceDuration = await Task.Run(() => ProjectAudio.ProbeAudio(path));
   if (mcpPipe == null || revision != ParityRevision)
    throw new ArgumentException("The project changed while reading audio. Try again from the current project.");
   double rate=Bounded(args,"playbackRate",1,.5,2);
   double length = Math.Min(sourceDuration/rate, Doc.Length - start);
   var clip = new AudioClip { Path = path, Name = Path.GetFileNameWithoutExtension(path), Kind = kind,
    Start = start, Duration = length, SourceDuration = sourceDuration,
    Volume = Bounded(args, "volume", kind == "music" ? .4 : .8, 0, 1),PlaybackRate=rate,
    FadeIn = Bounded(args, "fadeIn", 0, 0, length), FadeOut = Bounded(args, "fadeOut", 0, 0, length),
    DucksUnderSpeech=args.ContainsKey("ducksUnderSpeech")?BooleanArg(args,"ducksUnderSpeech",kind=="music"):(bool?)null
   };
   var existing = Doc.AudioClips.FirstOrDefault(c => c.Start == start && c.Kind == kind &&
    string.Equals(c.Path,path,StringComparison.OrdinalIgnoreCase));
   if (existing != null) return McpPipe.Json().Serialize(new { id = existing.Id, revision = ParityRevision, clip = AudioValue(existing) });
   CommitParity(args, d => d.AudioClips.Add(clip));
   return McpPipe.Json().Serialize(new { id = clip.Id, revision = ParityRevision, clip = AudioValue(clip) });
  }

  static object AudioValue(AudioClip clip) {
   return new { timing = new { start = clip.Start, duration = clip.Duration }, sourceStart = clip.SourceStart,
    sourceFileEnd = clip.SourceDuration, name = clip.Name, path = clip.Path, kind = clip.Kind,
    volume = clip.Volume, fadeIn = clip.FadeIn, fadeOut = clip.FadeOut, followsRecording = clip.FollowsRecording, playbackRate=clip.PlaybackRate,isMuted=clip.IsMuted,ducksUnderSpeech=clip.DucksUnderSpeech??(clip.Kind=="music") };
  }

  static void PatchAudio(EditDocument doc, AudioClip clip, Dictionary<string, object> patch) {
   Keys(patch, "timing", "sourceStart", "volume", "fadeIn", "fadeOut", "isMuted", "ducksUnderSpeech", "playbackRate");
   bool changesRate=patch.ContainsKey("playbackRate");double oldRate=clip.PlaybackRate;
   if(patch.ContainsKey("ducksUnderSpeech"))clip.DucksUnderSpeech=BooleanArg(patch,"ducksUnderSpeech",clip.Kind=="music");
   clip.IsMuted=BooleanArg(patch,"isMuted",clip.IsMuted);
   if (doc.MotionClips.Any(m=>m.AudioId==clip.Id) && (patch.ContainsKey("timing") || patch.ContainsKey("sourceStart") || changesRate))
    throw new ArgumentException("Soundtrack timing follows its HTML motion.");
   if (clip.FollowsRecording && (patch.ContainsKey("timing") || patch.ContainsKey("sourceStart") || changesRate))
    throw new ArgumentException("System audio timing follows the recording clips.");
   if (patch.ContainsKey("timing")) {
    var timing = Map(patch["timing"]);
    Keys(timing, "start", "duration");
    clip.Start = OptionalNumber(timing, "start", clip.Start);
    clip.Duration = OptionalNumber(timing, "duration", clip.Duration);
   }
   clip.SourceStart = OptionalNumber(patch, "sourceStart", clip.SourceStart);
   if(changesRate){
    clip.PlaybackRate=Bounded(patch,"playbackRate",clip.PlaybackRate,clip.DetachedVideoGroup==null?.5:.25,clip.DetachedVideoGroup==null?2:Cut.MaxSpeed);
    var timing=patch.ContainsKey("timing")?Map(patch["timing"]):null;
    if(timing==null||!timing.ContainsKey("duration"))
     clip.Duration=Math.Min(Math.Min(clip.Duration*oldRate,clip.SourceDuration-clip.SourceStart)/clip.PlaybackRate,doc.Length-clip.Start);
   }
   clip.Volume = Bounded(patch, "volume", clip.Volume, 0, 1);
   clip.FadeIn = Bounded(patch, "fadeIn", Math.Min(clip.FadeIn, clip.Duration), 0, clip.Duration);
   clip.FadeOut = Bounded(patch, "fadeOut", Math.Min(clip.FadeOut, clip.Duration), 0, clip.Duration);
   ProjectAudio.Validate(doc);
  }

  static AudioClip VideoLocalAudioEdit(AudioClip input){
   var edit=input.Copy();
   double rate=edit.VideoRateAtDetach??edit.PlaybackRate*edit.VideoSecondsPerAudioSecond;
   edit.Start=edit.VideoTimeAtAudioZero+edit.SourceStart*edit.VideoSecondsPerAudioSecond;
   edit.Duration*=rate;edit.PlaybackRate/=rate;edit.FadeIn*=rate;edit.FadeOut*=rate;
   return edit;
  }
  static bool MatchesOriginalAudio(List<AudioClip> original,IEnumerable<AudioClip> current){
   if(original==null)return false;
   var remaining=current.Select(VideoLocalAudioEdit).ToList();
   if(remaining.Count!=original.Count)return false;
   Func<double,double,bool> equal=(l,r)=>Math.Abs(l-r)<=1e-7;
   foreach(var before in original){
    int match=remaining.FindIndex(after=>String.Equals(before.Path,after.Path,StringComparison.OrdinalIgnoreCase)&&
     before.IsMuted==after.IsMuted&&before.DetachedMicrophone==after.DetachedMicrophone&&
     equal(before.Start,after.Start)&&equal(before.Duration,after.Duration)&&equal(before.SourceStart,after.SourceStart)&&
     equal(before.Volume,after.Volume)&&equal(before.PlaybackRate,after.PlaybackRate)&&
     equal(before.FadeIn,after.FadeIn)&&equal(before.FadeOut,after.FadeOut));
    if(match<0)return false;
    remaining.RemoveAt(match);
   }
   return true;
  }
  static string DetachOverlayAudio(EditDocument doc,VideoClip clip){
   if(clip==null||clip.IsCamera||(!clip.HasAudio&&clip.ReattachedAudio==null)||clip.DetachedAudioGroup!=null)
    throw new ArgumentException("Select a video overlay with audio that has not already been detached.");
   var parts=ProjectAudio.VideoSound(clip).ToArray();
   if(parts.Length==0)throw new ArgumentException("This clip has no audio inside the current trim.");
   string group=Guid.NewGuid().ToString("N");
   foreach(var part in parts){
    part.DetachedVideoGroup=group;part.Name=AgentUi("Audio: ","音频：")+clip.Name;
    doc.AudioClips.Add(part);
   }
   clip.OriginalDetachedAudio=clip.ReattachedAudio==null?parts.Select(VideoLocalAudioEdit).ToList():null;
   clip.DetachedAudioGroup=group;clip.ReattachedAudio=null;
   return parts[0].Id;
  }

  static void ReattachOverlayAudio(EditDocument doc,VideoClip clip){
   if(clip==null||clip.IsCamera||clip.DetachedAudioGroup==null)
    throw new ArgumentException("This video does not have detached audio.");
   ReattachVideoAudioGroup(doc,clip.DetachedAudioGroup);
  }

  static void ReattachVideoAudioGroup(EditDocument doc,string group){
   var detached=doc.AudioClips.Where(part=>part.DetachedVideoGroup==group).ToList();
   if(detached.Count==0)throw new ArgumentException("No detached audio remains to reattach.");
   var overlays=doc.VideoClips.Where(v=>v.DetachedAudioGroup==group).ToList();
   var linked=new Dictionary<string,List<LinkedVideoAudioPart>>();
   foreach(var owner in overlays){
    if(MatchesOriginalAudio(owner.OriginalDetachedAudio,detached))continue;
    var parts=detached.Select(part=>{
     double ownedRate=part.VideoRateAtDetach??part.PlaybackRate;
     double start=part.VideoTimeAtAudioZero+part.SourceStart*part.VideoSecondsPerAudioSecond;
     double from=Math.Max(0,start),to=Math.Min(owner.SourceDuration,start+part.Duration*ownedRate);
     double rate=part.PlaybackRate/ownedRate;
     return new LinkedVideoAudioPart{
      SourceStart=from,SourceEnd=to,MediaPath=part.Path,MediaDuration=part.SourceDuration,
      MediaStart=part.SourceStart+(from-start)*rate,MediaSecondsPerVideoSecond=rate,
      Volume=part.Volume,IsMuted=part.IsMuted,FadeIn=Math.Max(0,part.FadeIn*ownedRate-(from-start)),
      FadeOut=Math.Max(0,part.FadeOut*ownedRate-(start+part.Duration*ownedRate-to))};
    }).Where(part=>part.SourceEnd-part.SourceStart>1e-8).ToList();
    if(parts.Count==0)throw new ArgumentException("No detached sound fits the original video source.");
    linked.Add(owner.Id,parts);
   }
   foreach(var owner in overlays){
    List<LinkedVideoAudioPart> parts;
    linked.TryGetValue(owner.Id,out parts);
    owner.DetachedAudioGroup=null;owner.OriginalDetachedAudio=null;
    owner.ReattachedAudio=parts;
    if(parts!=null)owner.Volume=1;
   }
   foreach(var owner in doc.Cuts.Where(item=>item.DetachedPrimaryAudio==group)){
    bool original=MatchesOriginalAudio(owner.OriginalDetachedPrimaryAudio,detached);
    owner.DetachedPrimaryAudio=null;owner.OriginalDetachedPrimaryAudio=null;
    owner.ReattachedPrimaryAudio=original?null:detached;
    if(!original)owner.AudioOverride=new SegmentAudioMix{SystemVolume=1,MicrophoneVolume=1,IsSystemMuted=false,IsMicrophoneMuted=false};
   }
   doc.AudioClips.RemoveAll(part=>part.DetachedVideoGroup==group);
  }

  void ToggleOverlayAudio(string id,bool reattach){
   string newAudio=null;
   try{
    CommitParity(new Dictionary<string,object>(),d=>{
     var clip=d.VideoClips.FirstOrDefault(item=>item.Id==id);
     if(reattach)ReattachOverlayAudio(d,clip);else newAudio=DetachOverlayAudio(d,clip);
    });
    var found=Doc.AudioClips.FirstOrDefault(item=>item.Id==newAudio);
    if(found!=null){SetTimelineTrackVisibility(TimelineOptionalTrack.Audio,true);SelectProjectSound(found,found.Start);}
    else SelectVideoLayer(id,position);
   }catch(ArgumentException e){Status(e.Message);}
  }

  static string DetachPrimaryAudio(EditDocument doc,Cut cut){
   if(!ProjectAudio.CanDetachPrimary(doc,cut))throw new ArgumentException("Select a main video clip with attached audio.");
   var tracks=ProjectAudio.DetachablePrimaryParts(doc,cut).ToArray();
   if(tracks.Length==0)throw new ArgumentException("There is no audio inside the selected trim.");
   string group=Guid.NewGuid().ToString("N");
   foreach(var track in tracks){track.DetachedVideoGroup=group;doc.AudioClips.Add(track);}
   cut.OriginalDetachedPrimaryAudio=cut.ReattachedPrimaryAudio==null?tracks.Select(VideoLocalAudioEdit).ToList():null;
   cut.DetachedPrimaryAudio=group;cut.ReattachedPrimaryAudio=null;
   return tracks[0].Id;
  }
  static void ReattachPrimaryAudio(EditDocument doc,Cut cut){
   if(cut==null||cut.DetachedPrimaryAudio==null)throw new ArgumentException("The main clip does not have detached audio.");
   ReattachVideoAudioGroup(doc,cut.DetachedPrimaryAudio);
  }

  void TogglePrimaryAudio(string id,bool reattach){
   string newAudio=null;
   try {
    CommitParity(new Dictionary<string,object>(),d=>{
     var cut=d.Cuts.FirstOrDefault(c=>c.Id==id);
     if(reattach)ReattachPrimaryAudio(d,cut);else newAudio=DetachPrimaryAudio(d,cut);
    });
    var item=Doc.AudioClips.FirstOrDefault(clip=>clip.Id==newAudio);
    if(item!=null){SetTimelineTrackVisibility(TimelineOptionalTrack.Audio,true);SelectProjectSound(item,item.Start);}
    else {selectedProjectAudioId=null;selectedCut=Doc.Cuts.FindIndex(c=>c.Id==id);BuildInspector();}
   }catch(ArgumentException e){Status(e.Message);}
  }
  const string ProjectAudioTab="声音";
  string selectedProjectAudioId;

  AudioClip SelectedProjectSound(){
   return Doc==null||tab!=ProjectAudioTab||selectedProjectAudioId==null?null:
    Doc.AudioClips.FirstOrDefault(clip=>!clip.FollowsRecording&&clip.Id==selectedProjectAudioId);
  }
  bool FlexibleProjectAudio(AudioClip clip){
   return clip!=null&&!clip.FollowsRecording&&!Doc.MotionClips.Any(m=>m.AudioId==clip.Id);
  }
  static string AudioLabel(string chinese,string english){return EditorLanguage.English?english:chinese;}
  void SelectProjectSound(AudioClip clip,double time,bool keepGroup=false){
   if(!keepGroup)primaryClipboardExtras.Clear();
   selectedProjectAudioId=clip.FollowsRecording?null:clip.Id;
   selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;
   tab=ProjectAudioTab;BuildRail();BuildInspector();DrawTimeline();Seek(time);
  }
  bool MoveProjectSound(AudioClip clip,double target,string lane=null){
   if(!FlexibleProjectAudio(clip))return false;
   double start=Math.Abs(target-clip.Start)<.00001?clip.Start:
    EditDocument.Clamp(target,0,Math.Max(0,Doc.Length-clip.Duration));
   string previous=clip.TimelineLane??clip.Id;
   if(lane==""){
    int serial=0;
    foreach(var item in Doc.AudioClips){
     int index;
     if(item.TimelineLane!=null&&item.TimelineLane.StartsWith("moved:audio:",StringComparison.Ordinal)&&
      int.TryParse(item.TimelineLane.Substring("moved:audio:".Length),out index))serial=Math.Max(serial,index);
    }
    lane="moved:audio:"+(serial+1).ToString("D10",System.Globalization.CultureInfo.InvariantCulture);
   }
   if(Math.Abs(start-clip.Start)<.00001&&(lane==null||lane==previous))return false;
   Checkpoint();
   ShiftSelectedTimelineCompanions(Doc,clip.Id,start-clip.Start);
   clip.Start=start;
   if(lane!=null&&lane!=previous)clip.TimelineLane=lane;
   ProjectMotion.SyncSoundtracks(Doc);
   Changed();return true;
  }
  void SetProjectSoundRate(AudioClip clip,double proposed){
   double speed=EditDocument.Clamp(proposed,clip.DetachedVideoGroup==null?.5:.25,clip.DetachedVideoGroup==null?2:Cut.MaxSpeed);
   double available=Math.Min(clip.SourceDuration-clip.SourceStart,clip.Duration*clip.PlaybackRate);
   clip.PlaybackRate=speed;clip.Duration=Math.Min(Doc.Length-clip.Start,available/speed);
   clip.FadeIn=Math.Min(clip.FadeIn,clip.Duration);clip.FadeOut=Math.Min(clip.FadeOut,clip.Duration);
  }
  bool SplitSelectedProjectSound(){
   var clip=SelectedProjectSound();
   return clip!=null&&SplitProjectSound(clip,MotionPlayheadCutTime());
  }
  bool SplitProjectSound(AudioClip clip,double at){
   if(!FlexibleProjectAudio(clip)){Status(AudioLabel("请在动效片段中分割音频。","Split the parent motion clip instead."));return true;}
   double left=at-clip.Start,right=clip.End-at;
   if(!CanSplitPostClip(clip.Start,clip.End,at)){Status(AudioLabel("请把播放头放在音频片段内。","Place the playhead inside the audio clip."));return true;}
   Checkpoint();
   var next=McpPipe.Json().Deserialize<AudioClip>(McpPipe.Json().Serialize(clip));
   next.Id=Guid.NewGuid().ToString("N");next.Start=at;next.Duration=right;next.SourceStart+=left*clip.PlaybackRate;
   next.FadeIn=0;next.FadeOut=Math.Min(next.FadeOut,right);
   clip.Duration=left;clip.FadeOut=0;clip.FadeIn=Math.Min(clip.FadeIn,left);
   Doc.AudioClips.Insert(Doc.AudioClips.IndexOf(clip)+1,next);selectedProjectAudioId=next.Id;
   primaryClipboardExtras.Clear();selectedCut=selectedZoom=selectedOverlay=selectedScreen=-1;tab=ProjectAudioTab;
   Changed();BuildRail();BuildInspector();return true;
  }
  bool DeleteSelectedProjectSound(){
   var clip=SelectedProjectSound();if(clip==null)return false;
   if(!FlexibleProjectAudio(clip)){Status(AudioLabel("请在动效片段中移除配乐。","Remove the soundtrack from its motion clip."));return true;}
   Checkpoint();Doc.AudioClips.Remove(clip);selectedProjectAudioId=null;Changed();BuildInspector();return true;
  }
  bool BuildSelectedProjectSound(){
   var clip=SelectedProjectSound();if(clip==null)return false;
   Section(AudioLabel("当前音频片段","Selected Audio Clip"));Note(clip.Name);
   Slider(AudioLabel("音量 %","Volume %"),0,100,clip.Volume*100,"%",v=>clip.Volume=v/100);
   Toggle(AudioLabel("静音","Mute"),clip.IsMuted,v=>clip.IsMuted=v);
   Toggle(AudioLabel("说话时压低声音","Duck Under Speech"),clip.DucksUnderSpeech??clip.Kind=="music",v=>clip.DucksUnderSpeech=v);
   Number(AudioLabel("淡入 / 秒","Fade In / Seconds"),ProjectAudio.AudibleFade(clip.FadeIn,clip.Duration),v=>clip.FadeIn=ProjectAudio.AudibleFade(v,clip.Duration));
   Number(AudioLabel("淡出 / 秒","Fade Out / Seconds"),ProjectAudio.AudibleFade(clip.FadeOut,clip.Duration),v=>clip.FadeOut=ProjectAudio.AudibleFade(v,clip.Duration));
   var videoOwner=clip.DetachedVideoGroup==null?null:Doc.VideoClips.FirstOrDefault(v=>v.DetachedAudioGroup==clip.DetachedVideoGroup);
   var primaryOwner=clip.DetachedVideoGroup==null?null:Doc.Cuts.FirstOrDefault(c=>c.DetachedPrimaryAudio==clip.DetachedVideoGroup);
   if(primaryOwner!=null)inspector.Children.Add(UI.Button(AgentUi("Reattach to main video","重新关联到主视频"),()=>TogglePrimaryAudio(primaryOwner.Id,true)));
   if(videoOwner!=null)inspector.Children.Add(UI.Button(AgentUi("Reattach to video","重新关联到视频"),()=>ToggleOverlayAudio(videoOwner.Id,true)));
   if(FlexibleProjectAudio(clip)){
    Number(AudioLabel("时间线起点 / 秒","Timeline Start / Seconds"),clip.Start,
     v=>clip.Start=EditDocument.Clamp(v,0,Math.Max(0,Doc.Length-clip.Duration)));
    Number(AudioLabel("素材入点 / 秒","Source In / Seconds"),clip.SourceStart,
     v=>clip.SourceStart=EditDocument.Clamp(v,0,Math.Max(0,clip.SourceDuration-clip.Duration*clip.PlaybackRate)));
    Number(AudioLabel("播放速度","Playback Rate"),clip.PlaybackRate,v=>SetProjectSoundRate(clip,v));
    Number(AudioLabel("时长 / 秒","Duration / Seconds"),clip.Duration,v=>{
     double max=Math.Min(Doc.Length-clip.Start,(clip.SourceDuration-clip.SourceStart)/clip.PlaybackRate);
     clip.Duration=EditDocument.Clamp(v,Math.Min(.02,max),max);
     clip.FadeIn=Math.Min(clip.FadeIn,clip.Duration);clip.FadeOut=Math.Min(clip.FadeOut,clip.Duration);
    });
    inspector.Children.Add(UI.Button(AudioLabel("在播放头分割音频","Split Audio at Playhead"),()=>SplitSelectedProjectSound()));
    inspector.Children.Add(UI.Button(AudioLabel("移除音频片段","Remove Audio Clip"),()=>DeleteSelectedProjectSound()));
   }else Note(AudioLabel("音效时间跟随动效片段。","Timing follows the motion clip."));
   inspector.Children.Add(UI.Button(AudioLabel("回到项目声音设置","Back to Project Audio"),()=>{selectedProjectAudioId=null;BuildInspector();DrawTimeline();}));
   return true;
  }

  readonly Dictionary<double,string> projectAudioDropRows=new Dictionary<double,string>();
  readonly Dictionary<double,double> projectAudioDropEnds=new Dictionary<double,double>();

  Tuple<string,double> AudioMoveRow(double origin,double target){
   if(Math.Abs(target-origin)<=8||projectAudioDropRows.Count==0)return null;
   var rows=projectAudioDropRows.OrderBy(row=>row.Key).ToArray();
   if(target<rows[0].Key)return Tuple.Create(rows[0].Value,rows[0].Key);
   foreach(var row in rows)
    if(target>=row.Key&&target<projectAudioDropEnds[row.Key])return Tuple.Create(row.Value,row.Key);
   double end=projectAudioDropEnds[rows.Last().Key];
   return target>=end?Tuple.Create("",end):null;
  }

  void AttachProjectAudioDrag(System.Windows.Controls.Border bar,AudioClip clip,double pixels,double row,
   Func<System.Windows.Input.MouseEventArgs,System.Windows.Point> point,Func<System.Windows.Input.MouseEventArgs,bool> pressed){
   System.Windows.Point down=new System.Windows.Point();
   double original=clip.Start;
   bool dragging=false,captured=false;
   bar.MouseLeftButtonDown+=(s,e)=>{
    down=point(e);original=clip.Start;dragging=false;captured=bar.CaptureMouse();e.Handled=true;
    if(!captured)SelectProjectSound(clip,down.X/pixels);
   };
   bar.MouseMove+=(s,e)=>{
    if(!captured||!pressed(e))return;
    var at=point(e);
    var target=AudioMoveRow(down.Y,at.Y);
    double shift=at.X-down.X;
    if(Math.Abs(shift)>=4||target!=null)dragging=true;
    if(!dragging)return;
    double start=Math.Abs(shift)<4?original:EditDocument.Clamp(original+shift/pixels,0,Math.Max(0,Doc.Length-clip.Duration));
    System.Windows.Controls.Canvas.SetLeft(bar,start*pixels);
    PreviewTimelineCompanions(clip.Id,start-original,pixels);
    System.Windows.Controls.Canvas.SetTop(bar,(target==null?row:target.Item2)+3);
   };
   bar.MouseLeftButtonUp+=(s,e)=>{
    if(!captured)return;
    var at=point(e);captured=false;bar.ReleaseMouseCapture();e.Handled=true;
    ClearGroupDragPreview();
    var target=AudioMoveRow(down.Y,at.Y);
    double shift=at.X-down.X;
    if(dragging||target!=null){
     MoveProjectSound(clip,original+(Math.Abs(shift)<4?0:shift/pixels),target==null?null:target.Item1);
     SelectProjectSound(clip,clip.Start,IsTimelineGroupDrag(clip.Id));
    }else SelectProjectSound(clip,at.X/pixels);
   };
   bar.LostMouseCapture+=(s,e)=>{
    if(!captured)return;
    captured=false;
    System.Windows.Controls.Canvas.SetLeft(bar,clip.Start*pixels);
    System.Windows.Controls.Canvas.SetTop(bar,row+3);
    PreviewTimelineCompanions(clip.Id,0,pixels);
   };
  }

  void DrawAudioTracks(double pixels) {
   projectAudioDropRows.Clear();
   projectAudioDropEnds.Clear();
   if (!timelineAudioTrackVisible||Doc.AudioClips.Count == 0) return;
   var labels = Find<System.Windows.Controls.StackPanel>("TimelineLabels");
   var clipRows=new Dictionary<string,double>(StringComparer.Ordinal);
   var clips=Doc.AudioClips.Where(clip=>clip.Duration>0).OrderBy(item=>item.TimelineLane!=null&&item.TimelineLane.StartsWith("packed:audio:",StringComparison.Ordinal)
    ?0:item.TimelineLane!=null&&item.TimelineLane.StartsWith("moved:audio:",StringComparison.Ordinal)?2:1)
    .ThenBy(item=>item.TimelineLane!=null&&(item.TimelineLane.StartsWith("packed:audio:",StringComparison.Ordinal)||
     item.TimelineLane.StartsWith("moved:audio:",StringComparison.Ordinal))?item.TimelineLane:null,StringComparer.Ordinal).ToArray();
   foreach(var group in clips.GroupBy(clip=>FlexibleProjectAudio(clip)?"editable:"+(clip.TimelineLane??clip.Id):"derived:"+clip.Id)){
    var clip=group.First();
    double top=timeline.Height;
    double height=38*PackTimelineClipRows(group.Select(item=>Tuple.Create(item.Id,item.Start,item.End)),top,38,clipRows);
    if(FlexibleProjectAudio(clip)){
     projectAudioDropRows.Add(top,clip.TimelineLane??clip.Id);
     projectAudioDropEnds.Add(top,top+height);
    }
    string label=clip.FollowsRecording?"系统声音":clip.Kind=="music"?"音乐":"音效";
    var rowLabel=new System.Windows.Controls.Border{Height=height,Child=CompactTrackLabel("sound",EditorLanguage.T(label)),
     Background=System.Windows.Media.Brushes.Transparent,Tag="audio-label-"+group.Key};
    if(FlexibleProjectAudio(clip)){
     var ids=new System.Collections.Generic.HashSet<string>(group.Select(item=>item.Id));
     rowLabel.ContextMenu=ClearTimelineTrackMenu(TimelineOptionalTrack.Audio,ids.Count,
      draft=>draft.AudioClips.RemoveAll(item=>ids.Contains(item.Id)));
    }
    DecorateTimelineLabel(rowLabel,group.Count());
    labels.Children.Add(rowLabel);
    timeline.Height+=height;
   }
   foreach(var clip in clips){
    bool flexible=FlexibleProjectAudio(clip);
    double row=clipRows[clip.Id];
    var bar = new System.Windows.Controls.Border { Width = Math.Max(3,clip.Duration*pixels-3),
     Height = 28, Background = UI.Brush(dark ? "#36524A" : "#CDE7DD"), CornerRadius = new System.Windows.CornerRadius(6),
     Child = new System.Windows.Controls.TextBlock { Text = clip.Name, FontSize = 11,
      TextTrimming = System.Windows.TextTrimming.CharacterEllipsis, Margin = new System.Windows.Thickness(6,4,4,2) },
     ToolTip = clip.Name,Tag=clip.Id };
    if(flexible&&bar.Width>=24){
     var caption=bar.Child;
     bar.Child=null;
     var content=new System.Windows.Controls.Grid{ClipToBounds=true};
     var waveform=new System.Windows.Controls.Canvas{IsHitTestVisible=false};
     AddIndependentAudioWaveform(waveform,clip,bar.Width,pixels);
     content.Children.Add(waveform);
     content.Children.Add(caption);
     bar.Child=content;
    }
    bool selected=SelectedProjectSound()==clip;
    if(selected){bar.BorderThickness=new System.Windows.Thickness(1.5);bar.BorderBrush=UI.Brush("#59AD89");}
    if(flexible){
     BindPrimaryClipboardExtra(bar,clip.Id);
     AttachProjectAudioDrag(bar,clip,pixels,row,e=>e.GetPosition(timeline),e=>e.LeftButton==System.Windows.Input.MouseButtonState.Pressed);
    }else bar.MouseLeftButtonDown+=(s,e)=>{
     double clicked=clip.Start+e.GetPosition(bar).X/pixels;e.Handled=true;SelectProjectSound(clip,clicked);
    };
    System.Windows.Controls.Canvas.SetLeft(bar, clip.Start*pixels);
    System.Windows.Controls.Canvas.SetTop(bar, row+3);
    timeline.Children.Add(bar);
   }
  }
 }
}
