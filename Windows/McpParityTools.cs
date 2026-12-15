using System.Collections.Generic;
using System.Linq;

namespace DogSC.Replica {
 internal static class McpParityTools {
  internal static readonly object[] All = {
   Tool("image_download","Download a project image.","url:string sourceURL:string","name:string revision:string"),
   Tool("sound_download","Download CC0 project audio.","url:string sourceURL:string licenseURL:string","name:string revision:string"),
   Tool("sound_create","Synthesize layered stereo effects.","name:string events:soundEvent[]","start:number volume:number revision:string"),
   Tool("timeline_add_video","Place a local video overlay or independent camera clip. Omit cameraMode to use the last manual ordering, initially camera above. pictureInPicture places the camera above the video, videoInFront places the video above the camera, and hidden hides the camera.","path:string start:number","x:number y:number width:number volume:number maskShape:videoMaskShape maskCornerRadius:videoMaskRadius cameraMode:videoCameraMode role:videoRole revision:string"),
   Tool("timeline_add_recording","Add a local recording to the main track. Omit start to append.","path:string revision:string","start:number"),
   Tool("template_read","Read bundled motion templates.","","path:string includeSource:boolean"),
   Tool("html_create","Create and place HTML motion. Supply exactly one of html or templatePath from template_read. Supply start in output seconds or speechAnchor to align a local visual beat with a transcript word. Identical retries reuse placement. Use copy:true to create an independent copy. Both placements use the HTML score unless sound or soundPath overrides it.","name:string placement:motionPlacement","html:string templatePath:string start:number speechAnchor:speechAnchor duration:motionDuration x:number y:number width:number framed:boolean copy:boolean soundPath:string sound:soundEvent[] revision:string"),
   Tool("html_update","Revise a project HTML motion in one undoable edit. Supply the full html and exactly one target: a current clip ID or a source path used by a timeline motion. The edit preserves existing clip IDs, timing and per-instance edits.","html:string","id:string path:string revision:string"),
   Tool("html_preview","Render PNGs at HTML source times. Supply path for canvas-sized source samples, or a timeline motion id for clip samples using the inserted main-track content aspect. Omitted times sample 0.3, 1 and 2 seconds.","","path:string id:string times:number[] params:object"),
   Tool("html_elements","Read the selectable elements, CSS-pixel bounds and viewport for a timeline HTML clip. Time is in HTML source seconds; omit to use the start of the trimmed source.","id:string","time:number"),
   Tool("media_list", "List project media, shared media or user library.", "", "scope:string kind:string"),
   Tool("media_import", "Import project-owned copies of local media files.", "paths:string[]", "revision:string"),
   Tool("project_summary", "Read the current project and timeline counts.", ""),
   Tool("timeline_get", "Read the output timeline, stable clip IDs, back-to-front visualLayerOrder and revision.", ""),
   Tool("timeline_inspect", "Read editable values for all or selected timeline objects and the full back-to-front visualLayerOrder.", "", "ids:string[]"),
   Tool("timeline_insert_black", "Insert a full-frame black clip and move the rest of the program later.", "start:number", "duration:number revision:string"),
   Tool("timeline_cut", "Ripple-delete explicit ranges, recognized words or detected pauses in one edit.", "",
    "ranges:range[] wordRanges:wordRange[] pauses:pause[] analysisId:string revision:string wordIndexBase:wordIndexBase"),
   Tool("timeline_remove", "Remove timeline objects by ID as one edit.", "ids:string[]", "revision:string"),
   Tool("timeline_update", "Patch existing timeline objects as one edit. On a recording, crop sets a segment override and recordingCrop edits its source. Pass null to reset the chosen scope. Recording clips also accept camera, motion, cursorStyle and audio overrides. Use normalized x, y, width, height. For ordinary video, stickers and floating HTML, patch visualLayerIndex to a zero-based position in visualLayerOrder (back to front). Do not combine it with legacy layerIndex in the same patch.", "changes:change[]", "revision:string"),
   Tool("pointer_events", "Read recorded pointer events in output seconds.", "", "from:number to:number kinds:string[]"),
   Tool("zoom_add", "Add a focused zoom to the recording or overlay video.", "start:number end:number x:number y:number", "scale:number transition:number target:string revision:string"),
   Tool("motion3d_add", "Add a 3D move to the recording.", "start:number end:number", "rotationX:number rotationY:number rotationZ:number scale:number x:number y:number leadIn:number revision:string"),
   Tool("camera_motion_add","Animate the camera from its base position to an absolute position and back.",
    "start:number end:number","x:number y:number width:number roundness:number opacity:number enter:number exit:number layout:string easing:string curve:zoomCurve recordingID:string revision:string"),
   Tool("camera_layout_apply","Apply a camera layout at an output time, optionally pairing its movement with the screen. Reuses active motions or fits a new interval against both tracks.",
    "time:number","layout:string x:number y:number width:number roundness:number opacity:number screen:layoutScreenPose recordingID:string revision:string"),
   Tool("highlight_add", "Place a blur or spotlight on the recording.", "start:number end:number x:number y:number width:number height:number", "style:string dim:number revision:string"),
   Tool("timeline_add_audio", "Place local music or an effect on the output timeline. Fades are in seconds and cannot exceed the placed clip length. Retrying with the same path, start and kind reuses the clip.", "path:string start:number",
    "kind:audioKind volume:audioVolume fadeIn:audioFade fadeOut:audioFade ducksUnderSpeech:boolean playbackRate:audioPlaybackRate revision:string"),
   Tool("timeline_add_sticker", "Place a local image as a sticker.", "path:string start:number end:number", "x:number y:number width:number opacity:number revision:string"),
   Tool("subtitles_get", "Read editable bilingual subtitle cues.", ""),
   Tool("subtitles_set", "Replace timed bilingual subtitle cues.", "cues:cue[]", "revision:string"),
   Tool("subtitles_update_text", "Change subtitle text without moving cues.", "cues:cueEdit[]", "revision:string"),
   Tool("subtitles_style", "Read or patch subtitle layout.", "", "fontScale:number bottomMargin:number backgroundOpacity:number showsSecondary:boolean font:string fontFamily:string textColor:string bold:boolean entrance:string revision:string"),
   Tool("audio_transcribe", "Recognize edited speech locally and return timed words.", "", "language:string refresh:boolean"),
   Tool("audio_analyze_edits", "Analyze local speech, timings, pauses and waveform.", "",
    "language:string from:number to:number includeWords:boolean includeWaveform:boolean refresh:boolean"),
   Tool("subtitles_set_from_words", "Create subtitle cues from the current transcript. Supply analysisId to require a specific analysis.", "cues:wordCue[]", "analysisId:string revision:string wordIndexBase:wordIndexBase"),
   Tool("subtitles_align_to_speech", "Measure current speech audio and refine quiet existing caption edges.", "", "revision:string"),
   Tool("audio_export", "Write the edited program audio as an M4A. Omit path for a temporary file; an explicit path must be new.", "", "path:string"),
   Tool("subtitles_import_srt", "Load timed captions from a local UTF-8 SRT.", "path:string", "revision:string"),
   Tool("subtitles_export_srt", "Write captions to a new UTF-8 SRT.", "path:string"),
   Tool("canvas_snapshot", "Render the edited canvas or source frame to a local PNG.", "", "time:number view:string maxDimension:number"),
   Tool("settings_get", "Read Windows canvas and audio settings.", ""),
   Tool("settings_set", "Patch Windows canvas, cursor calibration or main audio settings. Cursor timeOffset is in seconds.", "patch:object", "revision:string"),
   Tool("app_help", "Find Windows project editing commands and shortcuts.", "", "topic:string")
  };

  static object Tool(string name, string description, string required, string optional = "") {
   var keys = Fields(required).Select(field => field.Split(':')[0]).ToArray();
   return new { name, description, inputSchema = new { type = "object", properties = Properties(required + " " + optional),
    required = keys, additionalProperties = false } };
  }

  static string[] Fields(string fields) { return fields.Split(new[] {' '}, System.StringSplitOptions.RemoveEmptyEntries); }

  static Dictionary<string, object> Properties(string fields) {
   return Fields(fields).Select(field => field.Split(':')).ToDictionary(pair => pair[0], pair => Schema(pair[1]));
  }

  static object Schema(string type) {
   if (type.EndsWith("[]")) return new { type = "array", items = Schema(type.Substring(0, type.Length - 2)) };
   switch (type) {
    case "motionPlacement": return new { type="string", @enum=new[]{"overlay","main"} };
    case "motionDuration": return new { type="number", minimum=.05, maximum=300 };
    case "audioKind": return new { type="string", @enum=new[]{"music","effect"}, @default="music" };
    case "audioVolume": return new { type="number", minimum=0, maximum=1 };
    case "audioFade": return new { type="number", minimum=0 };
    case "audioPlaybackRate": return new { type="number", minimum=.5, maximum=2, @default=1 };
    case "videoMaskShape": return new { type="string", @enum=new[]{"矩形","圆角矩形","圆形","方形","横向","纵向","原始比例"},
     description="Overlays accept the first three shapes. All shapes are available for the camera role." };
    case "videoMaskRadius": return new { type="number", minimum=0, maximum=.5,
     description="Rounded corner radius as a fraction of the short edge." };
    case "videoCameraMode": return new { type="string", @enum=new[]{"pictureInPicture","videoInFront","hidden"} };
    case "videoRole": return new { type="string", @enum=new[]{"overlay","camera"}, @default="overlay" };
    case "wordIndexBase": return new { type="integer", @enum=new[]{0,1}, @default=1 };
    case "speechAnchor": return Item("analysisId:string word:integer", "localTime:number wordIndexBase:wordIndexBase");
    case "wordRange": return Item("from:integer to:integer", "start:number end:number");
    case "pause": return Item("id:pauseId", "keep:number");
    case "pauseId": return new { anyOf = new[] { new { type="integer" }, new { type="string" } } };
    case "wordCue": return Item("from:integer to:integer", "start:number end:number text:string secondary:string holdToNext:boolean");
    case "soundEvent": return Item("type:string","at:number duration:number volume:number pitch:number pan:number");
    case "zoomCurve": return Item("", "x1:number y1:number x2:number y2:number");
    case "layoutScreenPose": return Item("", "x:number y:number scale:number");
    case "range": return Item("start:number end:number", "");
    case "change": return Item("id:string patch:object", "");
    case "cue": return Item("start:number end:number text:string", "id:string secondary:string");
    case "cueEdit": return Item("id:string", "text:string secondary:string");
    default: return new { type };
   }
  }

  static object Item(string required, string optional) {
   return new { type = "object", properties = Properties(required + " " + optional),
    required = Fields(required).Select(field => field.Split(':')[0]).ToArray(), additionalProperties = false };
  }
 }
}
