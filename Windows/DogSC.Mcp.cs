using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;

namespace DogSC.Replica {
 static class McpProgram {
  static readonly object[] Tools = {
   Tool("get_project", "Read the open DogSC Windows project, clip timing, and manual zooms.", false),
   Tool("split_clip", "Split the recording clip at a time on the edited timeline.", true, "time_seconds"),
   Tool("trim_clip", "Keep the specified range of a zero-based clip, in playback seconds relative to that clip.", true,
    "clip_index", "start_seconds", "end_seconds"),
   Tool("delete_clip", "Remove a zero-based recording clip from the project without deleting its source.", true, "clip_index"),
   Tool("add_zoom", "Add a manual zoom from 1 to 3 times over an interval on the edited timeline.", true,
    "start_seconds", "end_seconds", "scale")
  };

  static object Tool(string name, string description, bool edit, params string[] fields) {
   var properties = new Dictionary<string, object>();
   foreach (string field in fields)
    properties.Add(field, new { type = field == "clip_index" ? "integer" : "number" });
   if (edit) {
    properties.Add("project_session_id", new { type = "string", description = "From get_project or the last successful edit." });
    properties.Add("revision", new { type = "integer", description = "From get_project or the last successful edit." });
   }
   return new { name, description, inputSchema = new {
    type = "object", properties, required = properties.Keys.ToArray(), additionalProperties = false
   }, annotations = new { readOnlyHint = !edit, destructiveHint = edit, openWorldHint = false } };
  }

  static readonly string[] Protocols = { "2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05" };

  static void Main() {
   Console.InputEncoding = new System.Text.UTF8Encoding(false);
   Console.OutputEncoding = McpPipe.Utf8;
   string line;
   while ((line = Console.ReadLine()) != null) {
    object id = null;
    try {
     var message = McpPipe.Json().Deserialize<Dictionary<string, object>>(line);
     string method = Field(message, "method") as string;
     if (!Equals(Field(message, "jsonrpc"), "2.0") || method == null) {
      Error(Field(message, "id"), -32600, "Invalid JSON-RPC request.");
      continue;
     }
     if (!message.TryGetValue("id", out id)) continue;
     var args = Field(message, "params") as Dictionary<string, object> ?? new Dictionary<string, object>();
     switch (method) {
      case "initialize":
       var requested = Field(args, "protocolVersion") as string;
       Result(id, new { protocolVersion = Protocols.Contains(requested) ? requested : Protocols[0],
        capabilities = new { tools = new { } }, serverInfo = new { name = "dogsc-windows", version = "1.0.0" } });
       break;
      case "ping":
       Result(id, new { });
       break;
      case "tools/list":
       Result(id, new { tools = Tools.Concat(McpParityTools.All).ToArray() });
       break;
      case "tools/call":
       Call(id, args);
       break;
      default:
       Error(id, -32601, "Method not found.");
       break;
     }
    } catch (ArgumentException) {
     Error(id, -32700, "Invalid JSON.");
    } catch (InvalidOperationException) {
     Error(id, -32603, "MCP request could not be completed.");
    }
   }
  }

  static object Field(Dictionary<string, object> obj, string name) {
   object value;
   return obj != null && obj.TryGetValue(name, out value) ? value : null;
  }

  static void Call(object id, Dictionary<string, object> parameters) {
   var name = Field(parameters, "name") as string;
   var args = Field(parameters, "arguments") as Dictionary<string, object>;
   if (name == null || (Field(parameters, "arguments") != null && args == null)) {
    Error(id, -32602, "Expected a tool name and an arguments object.");
    return;
   }
   try {
    using (var pipe = new NamedPipeClientStream(".", McpPipe.Name,
     PipeAccessRights.ReadWrite | PipeAccessRights.ReadPermissions, PipeOptions.None,
     TokenImpersonationLevel.Anonymous, HandleInheritability.None)) {
     pipe.Connect(2000);
     if (!McpPipe.User.Equals(pipe.GetAccessControl().GetOwner(typeof(SecurityIdentifier)))) {
      ToolResult(id, "DogSC pipe owner differs from the current Windows user.", true);
      return;
     }
     string input = McpPipe.Json().Serialize(new { name, arguments = args ?? new Dictionary<string, object>() });
     McpPipe.Write(pipe, input);
     string reply = McpPipe.Read(pipe);
     var obj = McpPipe.Json().Deserialize<Dictionary<string, object>>(reply);
     var error = Field(obj, "error") as string;
     if (error == null && (name == "canvas_snapshot" || name == "html_preview"))
      ImageToolResult(id, reply, obj, name);
     else ToolResult(id, error ?? reply, error != null);
    }
   } catch (TimeoutException) {
    ToolResult(id, "DogSC is unavailable. Open DogSC and enable MCP editing in the project menu, then retry.", true);
   } catch (IOException) {
    ToolResult(id, "The DogSC connection was interrupted. Reconnect and call get_project before retrying an edit.", true);
   } catch (UnauthorizedAccessException) {
    ToolResult(id, "Cannot access DogSC. Run DogSC and the MCP client under the same Windows user.", true);
   }
  }

  static void ToolResult(object id, string value, bool failed) {
   Result(id, new { content = new[] { new { type = "text", text = value } }, isError = failed });
  }

  static void ImageToolResult(object id, string value, Dictionary<string, object> result, string name) {
   var content = new List<object> { new { type = "text", text = value } };
   var frames = Field(result, "paths") as System.Collections.ArrayList;
   var paths = name == "canvas_snapshot" ? new object[] { Field(result, "path") } :
    frames == null ? new object[0] : frames.ToArray();
   foreach (var entry in paths) {
    var path = entry as string;
    if (path == null || !string.Equals(Path.GetDirectoryName(path), Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
     continue;
    try {
     using (var frame = System.Drawing.Image.FromFile(path))
     using (var bytes = new MemoryStream()) {
      double ratio = Math.Min(1, 480.0 / Math.Max(frame.Width, frame.Height));
      using (var preview = new System.Drawing.Bitmap(frame, Math.Max(1, (int)(frame.Width * ratio)), Math.Max(1, (int)(frame.Height * ratio))))
       preview.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
      // shortcut: omit oversized inline thumbnails; use the full-resolution PNG path.
      if (bytes.Length <= 180000) content.Add(new { type = "image", mimeType = "image/png", data = Convert.ToBase64String(bytes.ToArray()) });
     }
    } catch (IOException) {
     // The frame can be removed after the editor returns its path.
    } catch (UnauthorizedAccessException) {
    } catch (ArgumentException) {
    }
   }
   Result(id, new { content, isError = false });
  }

  static void Result(object id, object result) {
   Console.WriteLine(McpPipe.Json().Serialize(new { jsonrpc = "2.0", id, result }));
  }

  static void Error(object id, int code, string message) {
   Console.WriteLine(McpPipe.Json().Serialize(new { jsonrpc = "2.0", id, error = new { code, message } }));
  }
 }
}
