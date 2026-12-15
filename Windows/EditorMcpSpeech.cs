using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using DogSC.Windows;

namespace DogSC.Replica {
 public partial class Studio {
  SpeechResult speechResult;
  CancellationTokenSource localCaptionWork;

  sealed class SpeechWord {
   public int i;
   public double s, e;
   public string t;
  }

  sealed class SpeechRange {
   public string id, text;
   public double start, end;
  }

  sealed class SpeechResult {
   public List<double> fineLevels = new List<double>();
   public List<SpeechPauseGroup> pauseGroups = new List<SpeechPauseGroup>();
   public string id = Guid.NewGuid().ToString("N"), key, session, requestedLanguage, language;
   public double duration;
   public List<SpeechWord> words = new List<SpeechWord>();
   public List<SpeechRange> phrases = new List<SpeechRange>(), pauses = new List<SpeechRange>();
   public List<double> waveform = new List<double>();
  }
  const double JoinMeasurementStep=.005;

  sealed class SpeechPauseGroup {
   public double start, end, quietSeconds;
   public readonly List<CutRange> quietPieces=new List<CutRange>();
   public double briefActivitySeconds { get { return Math.Max(0,end-start-quietSeconds); } }
  }

  static string SpeechKey(EditDocument doc) {
   var recordings=doc.Cuts.Where(c=>!c.Black).Select(doc.RecordingPath).Distinct(StringComparer.OrdinalIgnoreCase)
    .Select(path=>{
     var file=new FileInfo(path);
     return new {path,modified=file.LastWriteTimeUtc.Ticks,length=file.Exists?file.Length:-1L};
    }).ToArray();
   var used=new HashSet<string>(doc.Cuts.Where(c=>!c.Black).Select(c=>c.RecordingAssetId),StringComparer.Ordinal);
   var microphones=doc.Recordings.Where(r=>r.Microphone!=null&&used.Contains(r.Id)).Select(r=>{
    var mic=r.Microphone;var file=new FileInfo(mic.Path);
    return new{r.Id,track=mic,modified=file.LastWriteTimeUtc.Ticks,length=file.Exists?file.Length:-1L};
   }).ToArray();
   var editedSpeech=ProjectAudio.EditableRecordingSpeech(doc).Select(a=>{
    var file=new FileInfo(a.Path);
    return new{a.Path,a.Start,a.Duration,a.SourceStart,a.PlaybackRate,a.Volume,a.FadeIn,a.FadeOut,modified=file.LastWriteTimeUtc.Ticks,length=file.Exists?file.Length:-1L};
   }).ToArray();
   var recordedSystem=doc.AudioClips.Where(a=>a.FollowsRecording).Concat(doc.Recordings.Where(r=>used.Contains(r.Id)).SelectMany(r=>r.SystemAudio))
    .Select(a=>new{a.Path,a.Volume,a.IsMuted,modified=new FileInfo(a.Path).LastWriteTimeUtc.Ticks}).ToArray();
   return McpPipe.Json().Serialize(new {
    recordings,microphones,editedSpeech,recordedSystem,doc.Style.RecordingGain,doc.Style.SystemGain,
    cuts = doc.Cuts.Select(c => new { c.Start,c.End,c.Speed,c.Black,c.RecordingAssetId,c.DetachedPrimaryAudio,
     insertedVideo=c.OverlayVideoOrigin!=null,audioReattached=c.ReattachedPrimaryAudio!=null,
     systemVolume=c.AudioOverride==null?null:c.AudioOverride.SystemVolume,systemMuted=c.AudioOverride==null?null:c.AudioOverride.IsSystemMuted,
     micVolume=c.AudioOverride==null?null:c.AudioOverride.MicrophoneVolume,
     micMuted=c.AudioOverride==null?null:c.AudioOverride.IsMicrophoneMuted,
     path=c.Black?null:doc.RecordingPath(c),hasAudio=doc.RecordingHasAudio(c) })
   });
  }

  void InvalidateSpeechIfChanged() {
   if (speechResult != null && speechResult.key != SpeechKey(Doc)) speechResult = null;
  }

  async Task<string> AnalyzeSpeech(Dictionary<string, object> args, bool analysis,CancellationToken token=default(CancellationToken)) {
   token.ThrowIfCancellationRequested();
   if (!ProjectAudio.HasSpeechTracks(Doc)) return McpError("The recording has no speech source track.");
   string language = StringArg(args, "language", "auto").ToLowerInvariant();
   if (language != "auto" && !Regex.IsMatch(language, "^[a-z]{2,3}$"))
    throw new ArgumentException("Use a language code such as zh, en or auto.");
   string key = SpeechKey(Doc), session = mcpSession;
   bool refresh = BooleanArg(args, "refresh", false);
   if (speechResult == null || speechResult.session != session || speechResult.key != key ||
       speechResult.requestedLanguage != language || refresh) {
    var doc = EditDocument.Deserialize(Doc.Serialize());
    string root = Path.Combine(Media.Root, "tools");
    string cli = Path.Combine(root, "whisper", "whisper-cli.exe");
    string model = Path.Combine(root, "ggml-small.bin");
    if (!File.Exists(cli)) return McpError("Whisper is unavailable. Run Setup-Whisper.ps1 from this DogSC package.");
    if (!File.Exists(model) || new FileInfo(model).Length != 487601967)
     return McpError("The local Whisper small model is missing or incomplete. Run Setup-Whisper.ps1.");
    var result = await Task.Run(() => RunSpeech(doc, cli, model, language,token),token);
    token.ThrowIfCancellationRequested();
    if (mcpSession != session || Doc == null || SpeechKey(Doc) != key)
     return McpError("Project audio changed during recognition. Analyze again.");
    result.key = key;
    result.session = session;
    result.requestedLanguage = language;
    speechResult = result;
   }
   var cached = speechResult;
   if (!analysis) return McpPipe.Json().Serialize(new { analysisId = cached.id, language = cached.language,
    phrases = cached.phrases, words = cached.words.Select(w=>new {w.i,index=w.i-1,w.s,w.e,w.t}), outputDuration = cached.duration });
   double from = Bounded(args, "from", 0, 0, cached.duration);
   double to = Bounded(args, "to", Math.Min(from + 180, cached.duration), from, cached.duration);
   to = Math.Min(to, from + 300);
   bool words = BooleanArg(args, "includeWords", false);
   bool waveform = BooleanArg(args, "includeWaveform", false);
   return McpPipe.Json().Serialize(new {
    analysisId = cached.id, revision = ParityRevision, from, to, nextStart = to < cached.duration ? (double?)to : null,
    outputDuration = cached.duration, videoFrameRate = Doc.FrameRate, measurementStep = .025,
    footage = ProjectFootage(Doc,from,to),
    utterances = cached.phrases.Where(p => p.start < to && p.end > from),
    words = words ? cached.words.Where(p => p.s < to && p.e > from).Select(w=>new {w.i,index=w.i-1,w.s,w.e,w.t}) : null,
    pauses = cached.pauses.Select((p,index)=>new {p.id,index,p.start,p.end,p.text}).Where(p => p.start < to && p.end > from),
    pauseGroups = cached.pauseGroups.Where(p => p.start < to && p.end > from).Select(p=>new {
     p.start,p.end,p.quietSeconds,p.briefActivitySeconds,
     acousticInterior=p.end-p.start>=.08?new {start=p.start+.02,end=p.end-.02}:null,
     context=cached.phrases.Where(phrase=>phrase.end>=p.start-1&&phrase.start<=p.end+1).Take(12).ToArray()
    }),
    joins = ExistingSpeechJoins(Doc,cached,from,to),
    repeatedPhrases = cached.phrases.Where(p => p.start < to && p.end > from)
      .GroupBy(p => Regex.Replace(p.text.ToLowerInvariant(), @"[^\p{L}\p{N}]+", ""))
      .Where(g => g.Key.Length >= 3 && g.Count() > 1).Select(g => g.ToArray()),
    waveform = waveform ? cached.waveform.Skip((int)Math.Floor(from / .025))
      .Take((int)Math.Ceiling((to - from) / .025)).ToArray() : null
   });
  }

  static bool BooleanArg(Dictionary<string, object> args, string key, bool fallback) {
   if (!args.ContainsKey(key)) return fallback;
   if (!(args[key] is bool)) throw new ArgumentException(key + " must be boolean.");
   return (bool)args[key];
  }

  static SpeechResult RunSpeech(EditDocument doc, string cli, string model, string language,CancellationToken token) {
   using (var hash = System.Security.Cryptography.SHA256.Create())
   using (var modelBytes = File.OpenRead(model)) {
    string checksum = BitConverter.ToString(hash.ComputeHash(modelBytes)).Replace("-", "");
    if (checksum != "1BE3A9B2063867B937E64E2EC7483364A79917E157FA98C5D94B5C1FFFEA987B")
     throw new ArgumentException("Whisper model checksum does not match. Run Setup-Whisper.ps1.");
   }
   // The Windows whisper CLI opens narrow paths. Run inside the model's folder
   // so the executable receives only ASCII relative filenames.
   string workspace = Path.GetDirectoryName(model);
   string name = "DogSC-speech-" + Guid.NewGuid().ToString("N");
   string stem = Path.Combine(workspace, name);
   string wav = stem + ".wav", filter = stem + ".txt", jsonFile = stem + ".json";
   try {
    ProjectAudio.RenderSpeechWave(doc,wav,filter,token);
    string splitOnWord = language == "zh" ? "" : " -sow";
    var info = new ProcessStartInfo(cli, "-m ggml-small.bin -f " + name + ".wav" +
     " -l " + language + " -ojf -of " + name + splitOnWord + " -ml 1 -ng -np") {
     WorkingDirectory = workspace, CreateNoWindow = true, UseShellExecute = false,
     RedirectStandardOutput = true, RedirectStandardError = true
    };
    using (var whisper = Process.Start(info))
    using(token.Register(()=>{try{if(!whisper.HasExited)whisper.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}})){
     token.ThrowIfCancellationRequested();
     var output = whisper.StandardOutput.ReadToEndAsync();
     var errors = whisper.StandardError.ReadToEndAsync();
     if (!whisper.WaitForExit(30 * 60 * 1000)) {
      whisper.Kill();
      whisper.WaitForExit();
      throw new ArgumentException("Local speech recognition timed out.");
     }
     Task.WaitAll(output, errors);
     token.ThrowIfCancellationRequested();
     if (whisper.ExitCode != 0 || !File.Exists(jsonFile))
      throw new ArgumentException("Whisper exited before producing a transcript (exit " + whisper.ExitCode + ").");
    }
    var parsed = EditDocument.Serializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(jsonFile, Encoding.UTF8));
    var result = new SpeechResult { duration = doc.Length, language = StringArg(Map(parsed["result"]), "language") };
    foreach (var item in Items(parsed, "transcription")) {
     var segment = Map(item);
     var stamp = Map(segment["offsets"]);
     string text = StringArg(segment, "text").Trim();
     double start = EditDocument.Clamp(McpNumber(stamp, "from") / 1000, 0, doc.Length);
     double end = EditDocument.Clamp(McpNumber(stamp, "to") / 1000, start, doc.Length);
     if (end <= start || !SpeechLetterIndexes(text).Any() || text.StartsWith("[") || text.StartsWith("(")) continue;
     result.words.Add(new SpeechWord { i = result.words.Count + 1, s = start, e = end, t = text });
     if (result.phrases.Count != 0 && start - result.phrases.Last().end < .25) {
      var phrase = result.phrases.Last();
      phrase.end = Math.Max(end, phrase.end);
      phrase.text = JoinSpeech(phrase.text, text);
     } else {
      result.phrases.Add(new SpeechRange { start = start, end = end, text = text });
     }
    }
    ReadSpeechWave(wav, result);
    return result;
   } finally {
    foreach (string file in new[] { wav, filter, jsonFile }) if (File.Exists(file)) File.Delete(file);
   }
  }

  static List<SubtitleCue> BuildLocalCaptionCues(IEnumerable<SpeechWord> words,double duration){
   var cues=new List<SubtitleCue>();SubtitleCue active=null;
   foreach(var word in words.Where(w=>w!=null&&!String.IsNullOrWhiteSpace(w.t)).OrderBy(w=>w.s)){
    double start=EditDocument.Clamp(word.s,0,duration),end=EditDocument.Clamp(word.e,start,duration);
    if(end-start<=.001)continue;
    string next=word.t.Trim(),combined=active==null?next:JoinSpeech(active.Text,next);
    if(active==null||start-active.End>.45||end-active.Start>3.6||combined.Length>45){
     if(active!=null){active.End=Math.Min(active.End,start);if(active.End-active.Start>=.02)cues.Add(active);}
     active=new SubtitleCue{Start=start,End=end,Text=next,Secondary=""};
    }else{active.End=Math.Max(active.End,end);active.Text=combined;}
   }
   if(active!=null&&active.End-active.Start>=.02)cues.Add(active);
   return cues;
  }

  void CancelLocalCaptions(){if(localCaptionWork!=null)localCaptionWork.Cancel();}
  void AddLocalCaptionControls(){
   var action=UI.Button(localCaptionWork==null?AgentUi("Generate captions locally","本地生成字幕"):AgentUi("Cancel recognition","取消识别"),
    ()=>{if(localCaptionWork!=null)CancelLocalCaptions();else GenerateLocalCaptions();});
   action.IsEnabled=localCaptionWork!=null||Doc!=null&&!recordingWorkSuspended&&ProjectAudio.HasSpeechTracks(Doc);
   inspector.Children.Add(action);
  }
  async void GenerateLocalCaptions(){
   if(Doc==null||localCaptionWork!=null||recordingWorkSuspended||!ProjectAudio.HasSpeechTracks(Doc))return;
   Pause();string ticket=ParityRevision;
   var work=new CancellationTokenSource();localCaptionWork=work;BuildInspector();
   try{
    Status(AgentUi("Recognizing speech on this computer…","正在本机识别语音…"));
    string json=await AnalyzeSpeech(new Dictionary<string,object>{{"language","auto"}},false,work.Token);
    if(work.IsCancellationRequested||closing||ticket!=ParityRevision)return;
    var response=McpPipe.Json().Deserialize<Dictionary<string,object>>(json);object error;
    if(response.TryGetValue("error",out error)){Status(Convert.ToString(error));return;}
    var captionDraft=BuildLocalCaptionCues(speechResult.words,Doc.Length);
    if(captionDraft.Count==0){Status(AgentUi("No speech was recognized.","没有识别到可生成字幕的语音。"));return;}
    if(Doc.Subtitles.Count!=0){
     var review=new AppDialogWindow(Window,AgentUi("Replace existing subtitles?","替换现有字幕？"),
      AgentUi("Local recognition is ready. This change can be undone.","本地识别已完成，替换后可撤销。"),
      new[]{new DialogAction("cancel",AgentUi("Cancel","取消")),new DialogAction("replace",AgentUi("Replace","替换"),true)});
     review.ShowDialog();if(review.Result!="replace"||ticket!=ParityRevision||closing||work.IsCancellationRequested)return;
    }
    CommitParity(new Dictionary<string,object>(),d=>d.Subtitles=captionDraft);
    Status(AgentUi("Local captions are ready.","本地字幕已生成。"));
   }catch(OperationCanceledException){if(!closing)Status(AgentUi("Recognition cancelled.","已取消识别。"));}
    catch(ArgumentException e){if(!closing)Status(e.Message);}
    catch(IOException e){if(!closing)Status(e.Message);}
   finally{
    if(localCaptionWork==work)localCaptionWork=null;work.Dispose();
    if(!closing&&Doc!=null&&tab==CaptionTab)BuildInspector();
   }
  }

  static string JoinSpeech(string left, string right) {
   if (left.Length == 0) return right;
   bool adjacent = left[left.Length - 1] >= '\u3000' || right[0] >= '\u3000';
   return left + (adjacent ? "" : " ") + right;
  }

  static void ReadSpeechWave(string path, SpeechResult result) {
   using (var reader = new BinaryReader(File.OpenRead(path))) {
    if (reader.ReadUInt32() != 0x46464952) throw new ArgumentException("Expected a PCM WAVE file.");
    reader.ReadUInt32();
    if (reader.ReadUInt32() != 0x45564157) throw new ArgumentException("Invalid WAVE header.");
    var stream = reader.BaseStream;
    while (stream.Length - stream.Position >= 8) {
     uint chunk = reader.ReadUInt32(), size = reader.ReadUInt32();
     if (size > stream.Length - stream.Position) throw new ArgumentException("Truncated WAVE chunk.");
     if (chunk != 0x61746164) { stream.Position += size + (size % 2); continue; }
     var levels = new List<double>();
     for (long remaining = size / 2; remaining > 0;) {
      int peak = 0, samples = (int)Math.Min(400, remaining);
      for (int i = 0; i < samples; i+=80) {
       int count=Math.Min(80,samples-i);
       double power=0;
       for(int j=0;j<count;j++) {
        int sample=reader.ReadInt16();
        peak=Math.Max(peak,Math.Abs(sample));
        power+=(double)sample*sample;
       }
       if(count==80)levels.Add(20*Math.Log10(Math.Max(1,Math.Sqrt(power/count))/32768));
      }
      remaining -= samples;
      result.waveform.Add(Math.Round(20 * Math.Log10(Math.Max(1, peak) / 32768.0), 1));
     }
     result.pauseGroups=GroupSpeechPauses(levels);
     result.fineLevels=levels;
     break;
    }
   }
   int quiet = -1;
   for (int i = 0; i <= result.waveform.Count; i++) {
    if (i < result.waveform.Count && result.waveform[i] < -40) {
     if (quiet < 0) quiet = i;
     continue;
    }
    if (quiet >= 0 && i - quiet >= 14) {
     double end = Math.Min(result.duration, i * .025);
     if (end > quiet * .025)
      result.pauses.Add(new SpeechRange { id = "pause-" + (result.pauses.Count + 1), start = quiet * .025, end = end });
    }
    quiet = -1;
   }
  }

  static List<SpeechPauseGroup> GroupSpeechPauses(List<double> levels) {
   const double step=.005;
   const int block=400;
   var groups=new List<SpeechPauseGroup>();
   int first=-1;
   double threshold=-65;
   for(int i=0;i<=levels.Count;i++) {
    if(i<levels.Count && i%block==0) {
     int from=Math.Max(0,i-block),to=Math.Min(levels.Count,i+2*block);
     var window=levels.GetRange(from,to-from);
     window.Sort();
     double floor=window[(int)((window.Count-1)*.15)], peak=window[(int)((window.Count-1)*.9)];
     threshold=peak-floor>=10?Math.Max(-65,Math.Min(floor+6,peak-14)):-65;
    }
    if(i<levels.Count && levels[i]<=threshold) {
     if(first<0)first=i;
     continue;
    }
    if(first>=0 && i-first>=8) {
     double start=first*step,end=i*step,quiet=(i-first)*step;
     var last=groups.LastOrDefault();
     if(last!=null && start-last.end<=.020001 && (last.quietSeconds+quiet)/(end-last.start)>=.85) {
      last.end=end;
      last.quietSeconds+=quiet;
     } else {
      last=new SpeechPauseGroup {start=start,end=end,quietSeconds=quiet};
      groups.Add(last);
     }
     last.quietPieces.Add(new CutRange(start,end));
    }
    first=-1;
   }
   return groups;
  }

  SpeechResult CurrentSpeech(Dictionary<string, object> args, bool useLatest=false) {
   string requested = StringArg(args, "analysisId", useLatest && speechResult != null ? speechResult.id : null);
   if (speechResult == null || speechResult.id != requested ||
       speechResult.session != mcpSession || speechResult.key != SpeechKey(Doc))
    throw new ArgumentException("Speech analysis is stale. Run audio_analyze_edits again.");
   return speechResult;
  }

  static int SpeechWordIndexBase(Dictionary<string,object> args){
   double indexBase=OptionalNumber(args,"wordIndexBase",1);
   if(indexBase!=0&&indexBase!=1)throw new ArgumentException("wordIndexBase must be 0 or 1.");
   return (int)indexBase;
  }

  static SpeechWord Word(SpeechResult analysis, Dictionary<string, object> item, string key,int indexBase) {
   double index = McpNumber(item, key)-indexBase;
   if (index != Math.Truncate(index) || index < 0 || index >= analysis.words.Count)
    throw new ArgumentException("Unknown speech word ID.");
   return analysis.words[(int)index];
  }

  void CaptionsFromSpeech(Dictionary<string, object> args) {
   var analysis = CurrentSpeech(args,true);
   int indexBase=SpeechWordIndexBase(args);
   var mapped = new List<Dictionary<string, object>>();
   var supplied=Items(args,"cues");
   if(supplied.Count==0)throw new ArgumentException("Supply at least one subtitle word range.");
   int previousTo=0;
   foreach (var value in supplied) {
    var item = Map(value);
    var first = Word(analysis, item, "from",indexBase);
    var last = Word(analysis, item, "to",indexBase);
    if(last.i<first.i||first.i<=previousTo)throw new ArgumentException("Subtitle word ranges must be ordered and nonoverlapping.");
    previousTo=last.i;
    var edges=RefinedSpeechEdges(first.s,last.e,analysis.pauseGroups,first);
    string text = analysis.words.Skip(first.i - 1).Take(last.i - first.i + 1)
     .Select(w => w.t).Aggregate("", JoinSpeech);
    mapped.Add(new Dictionary<string, object> {
     { "start", OptionalNumber(item, "start", edges.Start) }, { "end", OptionalNumber(item, "end", edges.End) },
     { "text", StringArg(item, "text", text) }, { "secondary", StringArg(item, "secondary", "") }
    });
   }
   for (int i = 0; i + 1 < mapped.Count; i++) {
    var item = Map(supplied[i]);
    if (!item.ContainsKey("end") && BooleanArg(item, "holdToNext", false)) mapped[i]["end"] = mapped[i + 1]["start"];
   }
   CommitParity(args, d => EditCaptions(d, new Dictionary<string, object> { { "cues", new System.Collections.ArrayList(mapped) } }, true));
  }

  static IEnumerable<int> SpeechLetterIndexes(string text){
   return System.Globalization.StringInfo.ParseCombiningCharacters(text).Where(i=>Char.IsLetterOrDigit(text,i));
  }

  static CutRange RefinedSpeechEdges(double start,double end,List<SpeechPauseGroup> groups,SpeechWord first=null){
   const double tolerance=.005*1.1;
   var leading=groups.FirstOrDefault(p=>p.start<=start+tolerance&&p.end>start+.03&&p.end<end-.03);
   if(leading!=null)start=Math.Max(start,leading.end-.02);
   if(first!=null&&first.e-first.s>=.3){
    string text=first.t??"";
    var letters=SpeechLetterIndexes(text).Take(2).ToArray();
    if(letters.Length==1&&text[letters[0]]>127){
     var gap=groups.LastOrDefault(p=>p.start>=start&&p.start-first.s<=.18&&
      p.end-p.start>=.08&&p.end<=first.e-.03);
     if(gap!=null)start=Math.Max(start,gap.end-.02);
    }
   }
   var trailing=groups.LastOrDefault(p=>p.end>=end-tolerance&&p.start<end-.03&&p.start>start+.03);
   if(trailing!=null)end=Math.Min(end,trailing.start+.02);
   return new CutRange(start,end);
  }

  async Task<string> AlignCaptionsToSpeech(Dictionary<string, object> args) {
   var project=Doc;
   string revision=ParityRevision,key=SpeechKey(project);
   if(!ProjectAudio.HasSpeechTracks(project))throw new ArgumentException("The recording has no speech source track.");
   var snapshot=EditDocument.Deserialize(project.Serialize());
   var analysis=await Task.Run(()=>{
    string stem=Path.Combine(Path.GetTempPath(),"DogSC-align-"+Guid.NewGuid().ToString("N"));
    string wave=stem+".wav",filter=stem+".txt";
    try{
     ProjectAudio.RenderSpeechWave(snapshot,wave,filter,CancellationToken.None);
     var measured=new SpeechResult{duration=snapshot.Length};
     ReadSpeechWave(wave,measured);
     return measured;
    }finally{
     if(File.Exists(wave))File.Delete(wave);
     if(File.Exists(filter))File.Delete(filter);
    }
   });
   if(Doc!=project||ParityRevision!=revision||SpeechKey(project)!=key||McpEditorBusy())
    throw new ArgumentException("The project or captions changed during speech measurement. Nothing was written.");
   var changes=new Dictionary<string,CutRange>(StringComparer.Ordinal);
   foreach(var cue in project.Subtitles){
    var edges=RefinedSpeechEdges(cue.Start,cue.End,analysis.pauseGroups);
    if(edges.Start!=cue.Start||edges.End!=cue.End)changes.Add(cue.Id,edges);
   }
   if(changes.Count>0)CommitParity(args,d=>{
    foreach(var cue in d.Subtitles){
     CutRange range;
     if(changes.TryGetValue(cue.Id,out range)){cue.Start=range.Start;cue.End=range.End;}
    }
   });
   return McpPipe.Json().Serialize(CaptionState());
  }

  object SpeechCut(Dictionary<string, object> args) {
   var analysis = args.ContainsKey("analysisId") ? CurrentSpeech(args) :
    speechResult != null && speechResult.session == mcpSession && speechResult.key == SpeechKey(Doc) ? speechResult : null;
   if (!args.ContainsKey("analysisId") && (args.ContainsKey("wordRanges") || args.ContainsKey("pauses")))
    throw new ArgumentException("Word and pause cuts require an analysisId.");
   var ranges = new List<CutRange>();
   if (args.ContainsKey("ranges")) foreach (var item in Items(args, "ranges")) {
    var range = Map(item);
    ranges.Add(new CutRange(McpNumber(range, "start"), McpNumber(range, "end")));
   }
   if (args.ContainsKey("wordRanges")) foreach (var item in Items(args, "wordRanges")) {
    var range = Map(item);
    int indexBase=SpeechWordIndexBase(args);
    var first = Word(analysis, range, "from",indexBase);
    var last = Word(analysis, range, "to",indexBase);
    if (last.i < first.i) throw new ArgumentException("Reversed word range.");
    ranges.Add(new CutRange(OptionalNumber(range, "start", first.s), OptionalNumber(range, "end", last.e)));
   }
   var coveredPauses=new HashSet<SpeechRange>();
   if (args.ContainsKey("pauses")) foreach (var item in Items(args, "pauses")) {
    var range = Map(item);
    object raw;
    range.TryGetValue("id",out raw);
    var legacy=raw as string;
    SpeechRange pause=null;
    if(legacy!=null)pause=analysis.pauses.Find(p=>p.id==legacy);
    else{
     double number=McpNumber(range,"id");
     if(number==Math.Truncate(number)&&number>=0&&number<analysis.pauses.Count)
      pause=analysis.pauses[(int)number];
    }
    if (pause == null || !coveredPauses.Add(pause)) throw new ArgumentException("Unknown or duplicate pause ID.");
    double keep=OptionalNumber(range,"keep",.25);
    if(keep<0)throw new ArgumentException("Pause keep must be nonnegative.");
    if(pause.end-pause.start-keep>1d/120000)
     ranges.Add(new CutRange(pause.start+keep/2,pause.end-keep/2));
   }
   if(ranges.Count==0){
    if(coveredPauses.Count==0)throw new ArgumentException("No speech cut ranges were supplied.");
    return new {removed=0,removedSeconds=0,outputDuration=Doc.Length};
   }
   ranges=ranges.OrderBy(r=>r.Start).ToList();
   double before=Doc.Length;
   CommitParity(args, d => RippleCut(d, ranges));
   var state=McpPipe.Json().Deserialize<Dictionary<string,object>>(McpPipe.Json().Serialize(TimelineState(Doc)));
   state["appliedRanges"]=ranges.Select(r=>new {start=r.Start,end=r.End}).ToArray();
   state["removedSeconds"]=before-Doc.Length;
   if(analysis==null) {
    state["cutReview"]=new {available=false,reason="No matching speech analysis for the pre-cut audio."};
    return state;
   }
   double removed=0;
   var joins=new List<object>();
   foreach(var range in ranges) {
    double join=range.Start-removed;
    removed+=range.End-range.Start;
    if(join<=1e-8 || join>=Doc.Length-1e-8) continue;
    int left,right;
    Doc.SourceTime(Math.Max(0,join-1e-8),out left);
    Doc.SourceTime(Math.Min(Doc.Length,join+1e-8),out right);
    var a=Doc.Cuts[left];var b=Doc.Cuts[right];
    var leftWave=JoinWave(analysis,range.Start,false);
    var rightWave=JoinWave(analysis,range.End,true);
    int leftQuietFrames=QuietVideoFrames(leftWave.Reverse(),Doc.FrameRate);
    int rightQuietFrames=QuietVideoFrames(rightWave,Doc.FrameRate);
    joins.Add(new {time=join,leftWaveform=leftWave,rightWaveform=rightWave,leftQuietFrames,rightQuietFrames,
     retainedQuietFrames=leftQuietFrames+rightQuietFrames,
     left=SpeechJoinSource(Doc,a),
     right=SpeechJoinSource(Doc,b),
     context=analysis.phrases.Where(p=>p.end>=range.Start-1&&p.start<=range.End+1).Take(12).ToArray()});
   }
   state["cutReview"]=new {available=true,originalAnalysisId=analysis.id,measurementStep=JoinMeasurementStep,joins,
    remainingPauses=RemainingSpeechPauses(analysis,ranges,Doc.FrameRate)};
   return state;
  }

  static object RemainingSpeechPauses(SpeechResult analysis,List<CutRange> removed,double frameRate) {
   var kept=new List<CutRange>();
   double cursor=0;
   foreach(var cut in removed) {
    if(cut.Start>cursor)kept.Add(new CutRange(cursor,cut.Start));
    cursor=cut.End;
   }
   if(cursor<analysis.duration)kept.Add(new CutRange(cursor,analysis.duration));
   Func<double,double> edited = time => time-removed.Sum(c=>Math.Max(0,Math.Min(time,c.End)-c.Start));
   var rows=analysis.pauseGroups.Select(pause=>{
    var pieces=kept.Where(k=>k.Start<pause.end&&k.End>pause.start)
     .Select(k=>new {start=Math.Max(k.Start,pause.start),end=Math.Min(k.End,pause.end)}).ToArray();
    double start=pieces.Length==0?0:edited(pieces[0].start);
    double end=pieces.Length==0?0:edited(pieces[pieces.Length-1].end);
    double quiet=pieces.Sum(piece=>pause.quietPieces.Sum(q=>
     Math.Max(0,Math.Min(piece.end,q.End)-Math.Max(piece.start,q.Start))));
    double activity=Math.Max(0,end-start-quiet);
    return new {start,end,duration=end-start,durationFrames=(end-start)*frameRate,
     containsBriefActivity=activity>1e-8,briefActivitySeconds=activity,
     acousticInterior=new {start=start+.02,end=end-.02},originalPieces=pieces};
   }).Where(pause=>pause.duration>=.08-1e-8).ToArray();
   return new {count=rows.Length,totalSeconds=rows.Sum(p=>p.duration),
    atLeastHalfSecond=rows.Count(p=>p.duration>=.5-1e-8),candidates=rows,
    timeBasis="start/end/acousticInterior use the edited timeline. originalPieces use the original analysis."};
  }

  static double[] JoinWave(SpeechResult analysis,double time,bool after) {
   double position=time/JoinMeasurementStep;
   int bin=after?(int)Math.Ceiling(position-1e-8):(int)Math.Floor(position+1e-8);
   int start=after?bin:Math.Max(0,bin-60);
   return analysis.fineLevels.Skip(start).Take(after?60:Math.Max(0,bin-start))
    .Select(level=>Math.Round(level,1)).ToArray();
  }

  static int QuietVideoFrames(IEnumerable<double> adjacentLevels,double frameRate) {
   return (int)Math.Floor(adjacentLevels.TakeWhile(v=>v < -40).Count()*JoinMeasurementStep*frameRate);
  }

  static IEnumerable<object> ExistingSpeechJoins(EditDocument doc,SpeechResult analysis,double from,double to) {
   double time=0;
   for(int i=1;i<doc.Cuts.Count;i++) {
    var left=doc.Cuts[i-1];var right=doc.Cuts[i];
    time+=left.Length;
    if(time<from||time>=to)continue;
    var leftWaveform=JoinWave(analysis,time,false);
    var rightWaveform=JoinWave(analysis,time,true);
    yield return new {time,measurementStep=JoinMeasurementStep,leftWaveform,rightWaveform,
     leftQuietFrames=QuietVideoFrames(leftWaveform.Reverse(),doc.FrameRate),
     rightQuietFrames=QuietVideoFrames(rightWaveform,doc.FrameRate),
     left=SpeechJoinSource(doc,left),
     right=SpeechJoinSource(doc,right),
     context=analysis.phrases.Where(p=>p.end>=time-1&&p.start<=time+1).Take(12).ToArray()};
   }
  }
  static object SpeechJoinSource(EditDocument doc,Cut cut){
   return new {id=cut.Id,sourceStart=cut.Start,sourceEnd=cut.End,sourcePath=cut.Black?null:doc.RecordingPath(cut)};
  }
 }
}
