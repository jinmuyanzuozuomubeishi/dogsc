using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Interop;
using DogSC.Windows;

namespace DogSC.Replica {
 public partial class Studio {
  const int SoundSampleRate = 48000;
  const double MaxSoundSeconds = 300;

  sealed class SoundEvent {
   public string Type;
   public double At, Duration, Volume, Pan;
   public double? Pitch;
   public short[] Wave;
   public int WaveChannels;
  }

  async Task<string> CreateProjectSound(Dictionary<string, object> args) {
   var events = ParseSoundEvents(Items(args, "events"));
   string name = StringArg(args, "name", "").Trim().Replace('/', '-').Replace('\\', '-');
   if (name.Length == 0) name = "音效";
   if (name.Length > 200 || name.Any(char.IsControl)) throw new ArgumentException("Use a sound name up to 200 characters.");
   double volume = Bounded(args, "volume", .8, 0, 1);
   double? start = args.ContainsKey("start") ? Bounded(args, "start", 0, 0, Doc.Length) : (double?)null;
   if (start >= Doc.Length) throw new ArgumentException("Place audio before the end of the program.");

   string expected = ParityRevision;
   object revision;
   if (args.TryGetValue("revision", out revision) && !Equals(revision, expected))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   var pipe = mcpPipe;
   string folder = ProjectMediaDirectory(Doc);
   string id = Guid.NewGuid().ToString("N");
   var asset = new ProjectMedia { Id = id, Name = name, Kind = "audio", FileName = id + ".m4a" };
   string path = Path.Combine(folder, asset.FileName);
   bool rendered = false;
   EditDocument committedDraft = null;
   try {
    double duration = await Task.Run(() => RenderSound(events, path));
    rendered = true;
    if (!ReferenceEquals(mcpPipe, pipe) || expected != ParityRevision || closing || loadingProjects != 0 ||
        recordingWorkSuspended || mcpExporting || ComponentDispatcher.IsThreadModal ||
        Mouse.Captured != null || Mouse.LeftButton == MouseButtonState.Pressed)
     throw new ArgumentException("The editor changed or became busy during synthesis. Try again from the current project.");
    var clip = start.HasValue ? new AudioClip { Path = path, Name = name, Kind = "effect",
     Start = start.Value, Duration = Math.Min(duration, Doc.Length - start.Value),
     SourceDuration = duration, Volume = volume } : null;
    CommitParity(args, draft => {
     draft.Assets.Add(asset);
     if (clip != null) draft.AudioClips.Add(clip);
     committedDraft = draft;
    });
    var result = new Dictionary<string, object> {
     { "path", path }, { "duration", duration }, { "assetId", id }, { "revision", ParityRevision }
    };
    if (clip != null) result.Add("clipId", clip.Id);
    return McpPipe.Json().Serialize(result);
   } finally {
    if (rendered && !ReferenceEquals(Doc, committedDraft)) File.Delete(path);
   }
  }

  static SoundEvent[] ParseSoundEvents(ArrayList events) {
   if (events.Count == 0 || events.Count > 256)
    throw new ArgumentException("Supply between 1 and 256 sound events.");
   var result = new SoundEvent[events.Count];
   for (int i = 0; i < events.Count; i++) {
    var item = Map(events[i]);
    string type = StringArg(item, "type");
    result[i] = new SoundEvent {
     Type = type, At = Bounded(item, "at", 0, 0, MaxSoundSeconds),
     Duration = Bounded(item, "duration", SoundPresetLength(type), .01, MaxSoundSeconds),
     Volume = Bounded(item, "volume", .8, 0, 1.5),
     Pitch = item.ContainsKey("pitch") ? Bounded(item, "pitch", 0, 1, 20000) : (double?)null,
     Pan = Bounded(item, "pan", 0, -1, 1)
    };
   }
   if (result.Max(e => e.At + e.Duration) + .05 > MaxSoundSeconds || result.Sum(e => e.Duration) > MaxSoundSeconds)
    throw new ArgumentException("The sound and its total event duration must each fit within 300 seconds.");
   return result;
  }

  static double SoundPresetLength(string type) {
   switch (type) {
    case "whoosh": case "swoosh_down": return .6;
    case "riser": return 1.5;
    case "hit": case "tone": return .5;
    case "boom": return 1.6;
    case "click": case "tick": return .05;
    case "pop": return .12;
    case "ding": return 1.2;
    case "chime": return 1.8;
    case "shimmer": return 1.4;
    case "glitch": return .3;
    default: throw new ArgumentException("Unknown sound event type: " + type + ".");
   }
  }

  static double RenderSound(SoundEvent[] events, string path, double? length = null) {
   double duration = length ?? Math.Max(events.Max(e => e.At + e.Duration) + .05, .05);
   if (!EditDocument.Finite(duration) || duration < .01 || duration > MaxSoundSeconds)
    throw new ArgumentException("The synthesized sound must be between 0.01 and 300 seconds.");
   if (File.Exists(path)) throw new IOException("The sound output already exists.");
   Directory.CreateDirectory(Path.GetDirectoryName(path));
   string temp = path + "." + Guid.NewGuid().ToString("N");
   string wave = temp + ".wav", encoded = temp + ".m4a";
   int frames = (int)Math.Round(duration * SoundSampleRate);
   try {
    WriteSoundWave(events, frames, wave);
    StudioMedia.Run("-v error -n -i " + Media.Q(wave) + " -c:a aac -b:a 192k -movflags +faststart " + Media.Q(encoded),
     CancellationToken.None);
    File.Move(encoded, path);
   } finally {
    if (File.Exists(wave)) File.Delete(wave);
    if (File.Exists(encoded)) File.Delete(encoded);
   }
   return frames / (double)SoundSampleRate;
  }

  static void WriteSoundWave(SoundEvent[] events, int frames, string path) {
   var left = new float[frames];
   var right = new float[frames];
   // A deterministic seed makes repeated renders of the same layered sound reproducible.
   var random = new Random(2663);
   foreach (var e in events) {
    int start = (int)(e.At * SoundSampleRate);
    if (e.Wave != null) {
     int available = Math.Min(frames - start, e.Wave.Length / e.WaveChannels * 2);
     for (int i = 0; i < available; i++) {
      int sample = (i / 2) * e.WaveChannels;
      left[start + i] += (float)(e.Wave[sample] * e.Volume / 32768);
      right[start + i] += (float)(e.Wave[sample + e.WaveChannels - 1] * e.Volume / 32768);
     }
     continue;
    }
    int count = Math.Min((int)(e.Duration * SoundSampleRate), frames - start);
    if (count <= 0) continue;
    var mono = SoundVoice(e, count, random);
    double angle = (e.Pan + 1) * Math.PI / 4;
    float gainLeft = (float)(e.Volume * Math.Cos(angle)), gainRight = (float)(e.Volume * Math.Sin(angle));
    int fade = Math.Min((int)(.003 * SoundSampleRate), count / 2);
    for (int i = 0; i < fade; i++) {
     float gain = i / (float)fade;
     mono[i] *= gain;
     mono[count - 1 - i] *= gain;
    }
    for (int i = 0; i < count; i++) {
     left[start + i] += mono[i] * gainLeft;
     right[start + i] += mono[i] * gainRight;
    }
   }
   int bytes = frames * 4;
   using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
   using (var output = new BinaryWriter(stream)) {
    output.Write(0x46464952); // RIFF
    output.Write(bytes + 36);
    output.Write(0x45564157); // WAVE
    output.Write(0x20746d66); // fmt
    output.Write(16);
    output.Write((short)1);
    output.Write((short)2);
    output.Write(SoundSampleRate);
    output.Write(SoundSampleRate * 4);
    output.Write((short)4);
    output.Write((short)16);
    output.Write(0x61746164); // data
    output.Write(bytes);
    for (int i = 0; i < frames; i++) {
     output.Write((short)(Math.Tanh(left[i] * .9) * short.MaxValue));
     output.Write((short)(Math.Tanh(right[i] * .9) * short.MaxValue));
    }
   }
  }

  // The preset envelopes and spectra follow DogSCApp/SoundSynth.swift.
  static float[] SoundVoice(SoundEvent e, int count, Random random) {
   var samples = new float[count];
   const double step = 2 * Math.PI / SoundSampleRate;
   double scale = 1.0 / Math.Max(count - 1, 1), phase = 0;
   switch (e.Type) {
    case "whoosh": case "swoosh_down":
     bool rising = e.Type == "whoosh";
     double low = 0, band = 0;
     for (int i = 0; i < count; i++) {
      double x = i * scale;
      double frequency = rising ? 300 + 4200 * x * x : 4500 - 4100 * x;
      double coefficient = 2 * Math.Sin(Math.PI * frequency / SoundSampleRate);
      low += coefficient * band;
      band += coefficient * (2 * random.NextDouble() - 1 - low - .5 * band);
      samples[i] = (float)(band * Math.Sin(Math.PI * Math.Pow(x, rising ? .7 : .4)) * .9);
     }
     break;
    case "riser":
     for (int i = 0; i < count; i++) {
      double x = i * scale;
      phase += step * (e.Pitch ?? 180) * Math.Pow(2, 2.5 * x);
      double tone = .5 * Math.Sin(phase) + .2 * Math.Sin(1.5 * phase);
      samples[i] = (float)(tone * x * x * .6 + (2 * random.NextDouble() - 1) * x * x * x * .25);
     }
     break;
    case "hit": case "boom":
     bool boom = e.Type == "boom";
     for (int i = 0; i < count; i++) {
      double time = i / (double)SoundSampleRate;
      phase += step * (e.Pitch ?? (boom ? 55 : 90)) * (1 + 2.5 * Math.Exp(-30 * time));
      double body = Math.Sin(phase) * Math.Exp(-time * (boom ? 2.2 : 7));
      double transient = (2 * random.NextDouble() - 1) * Math.Exp(-60 * time) * .5;
      samples[i] = (float)(body + transient);
     }
     break;
    case "click": case "tick":
     double clickPitch = e.Pitch ?? (e.Type == "click" ? 2200 : 3500);
     for (int i = 0; i < count; i++) {
      double time = i / (double)SoundSampleRate;
      double tone = Math.Sin(step * clickPitch * i) * Math.Exp(-180 * time) * .8;
      samples[i] = (float)(tone + (2 * random.NextDouble() - 1) * Math.Exp(-400 * time) * .3);
     }
     break;
    case "pop":
     for (int i = 0; i < count; i++) {
      double time = i / (double)SoundSampleRate;
      phase += step * (e.Pitch ?? 500) * (1 + 1.8 * Math.Exp(-60 * time));
      samples[i] = (float)(Math.Sin(phase) * Math.Exp(-35 * time));
     }
     break;
    case "ding": case "chime": case "shimmer": case "tone":
     double basePitch = e.Pitch ?? (e.Type == "shimmer" ? 1320 : e.Type == "chime" ? 660 : 880);
     bool pure = e.Type == "tone";
     double[] ratios = e.Type == "chime" ? new[] { 1d, 1.25, 1.5 } :
      e.Type == "shimmer" ? new[] { 1d, 1.5, 2, 2.5, 3 } : new[] { 1d };
     double spacing = e.Type == "chime" ? .12 : .07;
     double gain = .35 / Math.Sqrt(ratios.Length);
     for (int note = 0; note < ratios.Length; note++) {
      int offset = (int)(note * spacing * SoundSampleRate);
      double pitch = basePitch * ratios[note] * step;
      for (int i = offset; i < count; i++) {
       double time = (i - offset) / (double)SoundSampleRate, decay = time * 1.5 / Math.Max(e.Duration, .2);
       double angle = pitch * (i - offset);
       double value = Math.Sin(angle) * Math.Exp(-3 * decay);
       if (!pure) value += .45 * Math.Sin(2.76 * angle) * Math.Exp(-5 * decay) +
        .25 * Math.Sin(5.4 * angle) * Math.Exp(-8 * decay) + .12 * Math.Sin(8.93 * angle) * Math.Exp(-12 * decay);
       samples[i] += (float)(value * Math.Min(time / .004, 1) * gain);
      }
     }
     break;
    case "glitch":
     double held = 0;
     for (int i = 0; i < count; i++) {
      if (i % (SoundSampleRate / 900) == 0) held = 2 * random.NextDouble() - 1;
      double gate = (i / (int)(SoundSampleRate * .03)) % 2 == 0 ? 1 : .15;
      samples[i] = (float)(held * gate * (1 - i * scale) * .6);
     }
     break;
   }
   return samples;
  }
 }
}
