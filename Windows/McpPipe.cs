using System;
using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace DogSC.Replica {
 internal static class McpPipe {
  internal static SecurityIdentifier User {
   get { using (var identity = WindowsIdentity.GetCurrent()) return identity.User; }
  }
  internal static string Name { get { return "DogSC.Windows.Mcp.v1." + User.Value; } }

  const int MaxBytes = 4 * 1024 * 1024;
  internal static readonly Encoding Utf8 = new UTF8Encoding(false, true);

  internal static JavaScriptSerializer Json() {
   return new JavaScriptSerializer { MaxJsonLength = MaxBytes, RecursionLimit = 24 };
  }

  internal static string Read(Stream stream) {
   var reader = new BinaryReader(stream, Utf8, true);
   int length = reader.ReadInt32();
   if (length < 1 || length > MaxBytes) throw new IOException("Invalid MCP message size.");
   var bytes = reader.ReadBytes(length);
   if (bytes.Length != length) throw new EndOfStreamException();
   return Utf8.GetString(bytes);
  }

  internal static void Write(Stream stream, string value) {
   byte[] bytes = Utf8.GetBytes(value);
   if (bytes.Length == 0 || bytes.Length > MaxBytes) throw new IOException("Invalid MCP message size.");
   var writer = new BinaryWriter(stream, Utf8, true);
   writer.Write(bytes.Length);
   writer.Write(bytes);
   writer.Flush();
  }
 }
}
