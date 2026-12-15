using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DogSC.Replica {
 public partial class Studio {
  NamedPipeServerStream mcpPipe;
  string mcpSession = Guid.NewGuid().ToString("N");
  long mcpRevision;
  bool mcpExporting;
  int loadingProjects;

  void ResetMcpProject() {
   CloseProjectMediaPreview();
   ClearTimelineHover(false);
   projectMediaMarks=null;
   selectedVideoLayerId=null;
   selectedProjectAudioId=null;
   selectedPrimaryIds.Clear();primarySelectionAnchor=null;
   selectedMotionLayerId=null;
   mcpSession = Guid.NewGuid().ToString("N");
   mcpRevision = 0;
   speechResult = null;
  }

  void StopMcp() {
   var pipe = mcpPipe;
   mcpPipe = null;
   if (pipe != null) pipe.Dispose();
  }

  void ToggleMcp() {
   if (mcpPipe != null) {
    StopMcp();
    Status("MCP 编辑已关闭。");
    return;
   }

   var security = new PipeSecurity();
   security.SetOwner(McpPipe.User);
   security.SetAccessRuleProtection(true, false);
   security.AddAccessRule(new PipeAccessRule(
    new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
   security.AddAccessRule(new PipeAccessRule(McpPipe.User, PipeAccessRights.FullControl, AccessControlType.Allow));

   NamedPipeServerStream pipe;
   try {
    pipe = new NamedPipeServerStream(McpPipe.Name, PipeDirection.InOut, 1,
     PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, security);
   } catch (IOException) {
    Status("无法启用 MCP。请先关闭其他 DogSC 实例中的 MCP 编辑。");
    return;
   } catch (UnauthorizedAccessException) {
    Status("无法启用 MCP。请先关闭其他 DogSC 实例中的 MCP 编辑。");
    return;
   }

   mcpPipe = pipe;
   Task.Run(() => ServeMcp(pipe));
   Status("MCP 编辑已启用。");
  }

  async Task ServeMcp(NamedPipeServerStream pipe) {
   try {
    while (true) {
     await pipe.WaitForConnectionAsync().ConfigureAwait(false);
     try {
      string input = McpPipe.Read(pipe);
      var operation = Window.Dispatcher.InvokeAsync(
       () => ReferenceEquals(mcpPipe, pipe) ? HandleMcp(input) : Task.FromResult(McpError("MCP editing is disabled.")),
       DispatcherPriority.Background);
      McpPipe.Write(pipe, await operation.Task.Unwrap().ConfigureAwait(false));
      pipe.WaitForPipeDrain();
     } catch (IOException) {
      // A client may disconnect at any point. The next client uses the same listener.
     } catch (System.Text.DecoderFallbackException) {
      // A malformed client message must not shut down the listener.
     } finally {
      pipe.Disconnect();
     }
    }
   } catch (ObjectDisposedException) {
    // Closing or disabling MCP interrupts the listener.
    return;
   } catch (OperationCanceledException) {
    // The dispatcher is shutting down.
    return;
   }
   catch (Exception) { }
   await Window.Dispatcher.InvokeAsync(new Action(() => {
     if (!ReferenceEquals(mcpPipe, pipe)) return;
     StopMcp();
     Status("MCP 连接已中断，请从项目菜单重新启用。");
    })).Task.ConfigureAwait(false);
  }

  static string McpError(string message) {
   return McpPipe.Json().Serialize(new { error = message });
  }

  bool McpEditorBusy(){
   return closing||loadingProjects!=0||recordingWorkSuspended||mcpExporting||ComponentDispatcher.IsThreadModal||
    Mouse.Captured!=null||Mouse.LeftButton==MouseButtonState.Pressed;
  }
  async Task<string> HandleMcp(string input) {
   try {
    var call = McpPipe.Json().Deserialize<Dictionary<string, object>>(input);
    var name = (string)call["name"];
    var args = (Dictionary<string, object>)call["arguments"];
    if (McpEditorBusy())
     return McpError("The editor is busy. Finish the current interaction and retry.");
    if (Doc == null) return McpError("Open a DogSC Windows project first.");
    if (name == "image_download" || name == "sound_download") return await DownloadProjectMedia(args, name == "sound_download");
    if (name == "sound_create") return await CreateProjectSound(args);
    if (name == "timeline_add_video") return await AddTimelineVideo(args);
    if (name == "timeline_add_recording") return await AddTimelineRecording(args);
    if (name == "html_create") return await CreateMotion(args);
    if (name == "html_update") return await UpdateMotion(args);
    if (name == "html_preview") return await PreviewMotion(args);
    if (name == "html_elements") return await MeasureMotion(args);
    if (name == "media_import") return await ImportProjectMedia(args);
    if (name == "timeline_add_audio") return await AddTimelineAudio(args);
    if (name == "audio_export") return await ExportParityAudio(args);
    if (name == "subtitles_align_to_speech") return await AlignCaptionsToSpeech(args);
    if (name == "audio_transcribe" || name == "audio_analyze_edits")
     return await AnalyzeSpeech(args, name == "audio_analyze_edits");
    string parity;
    if (TryParityMcp(name, args, out parity)) return parity;
    if (name != "get_project") {
     object session;
     if (!args.TryGetValue("project_session_id", out session) || !Equals(mcpSession, session) ||
         McpNumber(args, "revision") != mcpRevision)
      return McpError("The project changed. Call get_project and retry with the new revision.");
     ApplyMcpEdit(name, args);
    }
    double offset = 0;
    var clips = Doc.Cuts.Select((cut, index) => {
     double start = offset;
     offset += cut.Length;
     return new { index, start_seconds = start, end_seconds = offset,
      source_start_seconds = cut.Start, source_end_seconds = cut.End, speed = cut.Speed,
      source_path = cut.Black ? null : Doc.RecordingPath(cut) };
    }).ToArray();
    var zooms = Doc.Zooms.Where(zoom => !zoom.Automatic)
     .Select(zoom => new { start_seconds = zoom.Start, end_seconds = zoom.End, scale = zoom.Scale }).ToArray();
    return McpPipe.Json().Serialize(new {
     project_session_id = mcpSession, revision = mcpRevision, duration_seconds = Doc.Length, clips, manual_zooms = zooms,
     recording_markers_seconds = Doc.TimelineMarkers().ToArray()
    });
   } catch (ArgumentException ex) {
    return McpError(ex.Message);
   } catch (Exception) {
    return McpError("DogSC could not complete the request. Read the project before retrying.");
   }
  }

  static double McpNumber(Dictionary<string, object> args, string key) {
   object raw;
   if (!args.TryGetValue(key, out raw) ||
       !(raw is int || raw is long || raw is double || raw is decimal))
    throw new ArgumentException(key + " must be a number.");
   double value = Convert.ToDouble(raw);
   if (!EditDocument.Finite(value)) throw new ArgumentException(key + " must be finite.");
   return value;
  }

  int McpClipIndex(Dictionary<string, object> args) {
   double index = McpNumber(args, "clip_index");
   if (index < 0 || index >= Doc.Cuts.Count || Math.Truncate(index) != index)
    throw new ArgumentException("clip_index must identify an existing clip.");
   return (int)index;
  }

  void ApplyMcpEdit(string name, Dictionary<string, object> args) {
   switch (name) {
    case "split_clip":
     double time = McpNumber(args, "time_seconds");
     if (time <= 0 || time >= Doc.Length || !SplitCutAt(time))
      throw new ArgumentException("Split inside a clip, leaving at least 0.05 seconds of source on both sides.");
     return;
    case "trim_clip":
     int index = McpClipIndex(args);
     var cut = Doc.Cuts[index];
     double start = McpNumber(args, "start_seconds"), end = McpNumber(args, "end_seconds");
     if (start < 0 || end > cut.Length || (end - start) * cut.Speed < .05 - 1e-9)
      throw new ArgumentException("Keep an interval within the clip containing at least 0.05 seconds of source.");
     if (start == 0 && end == cut.Length) return;
     Checkpoint();
     SetCutBounds(cut, cut.Start + start * cut.Speed, end == cut.Length ? cut.End : cut.Start + end * cut.Speed);
     Changed();
     BuildInspector();
     return;
    case "delete_clip":
     if (!DeleteCutAt(McpClipIndex(args))) throw new ArgumentException("Keep at least one recording clip.");
     Changed();
     BuildInspector();
     return;
    case "add_zoom":
     double from = McpNumber(args, "start_seconds"), to = McpNumber(args, "end_seconds");
     double scale = McpNumber(args, "scale");
     if (from < 0 || to > Doc.Length || to - from < .05 - 1e-9 || scale < 1 || scale > 3)
      throw new ArgumentException("Use a timeline interval of at least 0.05 seconds and a scale from 1 to 3.");
     AddManualZoom(from, to, scale);
     return;
    default:
     throw new ArgumentException("Unknown DogSC tool.");
   }
  }
 }
}
