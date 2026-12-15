using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using DogSC.Windows;

namespace DogSC.Replica {
 public sealed class DownloadedMediaSource {
  public string Url, SourceURL, LicenseURL, Sha256;
 }

 public partial class Studio {
  const long DownloadImageLimit = 12 * 1024 * 1024;
  const long DownloadSoundLimit = 64 * 1024 * 1024;
  const string DownloadSoundFormats = "mp3,mov,wav,aiff,aac,caf,flac";

  sealed class SharedDownload {
   public string FileName, Name;
   public double Duration;
   public DownloadedMediaSource Source;
   public bool Reused;
  }

  async Task<string> DownloadProjectMedia(Dictionary<string, object> args, bool sound) {
   Uri requested = DownloadHttps(StringArg(args, "url"));
   Uri page = DownloadHttps(StringArg(args, "sourceURL"));
   string license = sound ? StringArg(args, "licenseURL") : null;
   if (sound && !IsCc0License(license))
    throw new ArgumentException("Only CC0 1.0 sounds are supported; provide the verified Creative Commons CC0 license URL.");
   string name = StringArg(args, "name", "").Trim();
   if (name.Length > 120) throw new ArgumentException("Download name must be at most 120 characters.");
   name = name.Length == 0 ? DefaultDownloadName(requested, sound) : name;

   string expected = ParityRevision, project = ProjectMediaDirectory(Doc);
   object revision;
   if (args.TryGetValue("revision", out revision) && !Equals(revision, expected))
    throw new ArgumentException("The project changed. Read the timeline before retrying.");
   var known = Doc.Assets.Where(asset => asset.Kind == (sound ? "audio" : "image") &&
    asset.RemoteSource != null && asset.RemoteSource.Url == requested.AbsoluteUri).ToArray();
   var source = new DownloadedMediaSource { Url = requested.AbsoluteUri, SourceURL = page.AbsoluteUri, LicenseURL = license };
   var shared = await Task.Run(() => GetSharedDownload(requested, source, name, sound, known, project));
   if (mcpPipe == null || expected != ParityRevision)
    throw new ArgumentException("The project changed during the download. Read the current project and retry.");

   string sharedPath = Path.Combine(MediaHome, "shared", shared.FileName);
   var import = new Dictionary<string, object> { { "paths", new ArrayList { sharedPath } }, { "revision", expected } };
   await ImportProjectMedia(import, shared.Name, shared.Source);
   var owned = Doc.Assets.First(asset => asset.Id == shared.FileName);
   string path = Path.Combine(project, owned.FileName);
   var result = new Dictionary<string, object> {
    { "assetId", owned.Id }, { "path", path }, { "projectPath", path },
    { "sharedPath", sharedPath }, { "sourceURL", shared.Source.SourceURL }, { "revision", ParityRevision }
   };
   if (sound) {
    result.Add("duration", shared.Duration);
    result.Add("reused", shared.Reused);
    result.Add("license", "CC0");
   }
   return McpPipe.Json().Serialize(result);
  }

  static string DefaultDownloadName(Uri requested, bool sound) {
   string tail = Uri.UnescapeDataString(requested.Segments.Last()).Trim('/', '\\');
   int dot = tail.LastIndexOf('.');
   if (dot > 0) tail = tail.Substring(0, dot);
   tail = tail.Trim();
   if (tail.Length > 120) tail = tail.Substring(0, 120);
   return tail.Length == 0 ? (sound ? "Sound" : "Image") : tail;
  }

  static Uri DownloadHttps(string raw) {
   Uri address;
   if (string.IsNullOrWhiteSpace(raw) || raw.Length > 8192 || !Uri.TryCreate(raw, UriKind.Absolute, out address) ||
       address.Scheme != Uri.UriSchemeHttps || address.UserInfo.Length != 0 || address.Host.Length == 0)
    throw new ArgumentException("Use an absolute HTTPS URL without embedded credentials.");
   return new UriBuilder(address) { Host = address.IdnHost.TrimEnd('.'), Fragment = "" }.Uri;
  }

  static bool IsCc0License(string raw) {
   Uri uri;
   return Uri.TryCreate(raw, UriKind.Absolute, out uri) &&
    (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
    uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
    (uri.IdnHost == "creativecommons.org" || uri.IdnHost == "www.creativecommons.org") &&
    uri.AbsolutePath.Trim('/') == "publicdomain/zero/1.0";
  }

  static SharedDownload GetSharedDownload(Uri requested, DownloadedMediaSource source, string name, bool sound,
                                          ProjectMedia[] known, string project) {
   string folder = Path.Combine(MediaHome, "shared");
   Directory.CreateDirectory(folder);
   string key;
   using (var value = new MemoryStream(Encoding.UTF8.GetBytes((sound ? "audio:" : "image:") + source.Url)))
    key = MediaDigest(value);
   string cache = Path.Combine(folder, key + ".download.json");
   var cached = ReadSharedDownload(cache, folder, source.Url, sound);
   if (cached != null) return cached;

   string work = Path.Combine(MediaHome, "download-" + Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(work);
   string raw = Path.Combine(work, "payload");
   string headers = Path.Combine(work, "headers");
   string png = Path.Combine(work, "image.png");
   try {
    foreach (var asset in known) {
     var local = MediaView(asset, project, "project");
     if (local.missing) continue;
     string existing = FileSha256(local.path);
     if (asset.FileName != existing + Path.GetExtension(asset.FileName))
      throw new ArgumentException("The existing downloaded project asset was modified outside DogSC.");
     var restored = new SharedDownload {
      FileName = asset.FileName, Name = asset.Name, Source = asset.RemoteSource,
      Duration = sound ? ValidateRemoteSound(local.path).Duration : 0, Reused = true
     };
     File.Copy(local.path, raw);
     return SaveSharedDownload(restored, raw, folder, cache);
    }

    DownloadBytes(requested, raw, headers, sound ? DownloadSoundLimit : DownloadImageLimit, sound ? 90 : 45);
    source.Sha256 = FileSha256(raw);
    string chosen = raw, suffix;
    double duration = 0;
    if (sound) {
     var audio = ValidateRemoteSound(raw);
     suffix = audio.Suffix;
     duration = audio.Duration;
    } else {
     suffix = ValidateRemoteImage(raw, png);
     if (File.Exists(png)) chosen = png;
    }
    string digest = chosen == raw ? source.Sha256 : FileSha256(chosen);
    return SaveSharedDownload(new SharedDownload {
     FileName = digest + suffix, Name = name, Source = source, Duration = duration
    }, chosen, folder, cache);
   } finally {
    foreach (string file in new[] { raw, headers, png }) if (File.Exists(file)) File.Delete(file);
    Directory.Delete(work);
   }
  }

  static SharedDownload ReadSharedDownload(string cache, string folder, string url, bool sound) {
   if (!File.Exists(cache) || new FileInfo(cache).Length > 64 * 1024) return null;
   SharedDownload record;
   try { record = McpPipe.Json().Deserialize<SharedDownload>(File.ReadAllText(cache, Encoding.UTF8)); }
   catch (ArgumentException) { return null; }
   if (record == null || record.Source == null || record.Source.Url != url ||
       string.IsNullOrEmpty(record.FileName) || !Regex.IsMatch(record.FileName, @"\A[a-f0-9]{64}\.[a-z0-9]+\z") ||
       string.IsNullOrWhiteSpace(record.Name) || MediaKind(record.FileName) != (sound ? "audio" : "image") ||
       (sound && (!IsCc0License(record.Source.LicenseURL) || !EditDocument.Finite(record.Duration) || record.Duration <= 0)))
    return null;
   string candidate = Path.Combine(folder, record.FileName);
   if (!File.Exists(candidate) || FileSha256(candidate) != Path.GetFileNameWithoutExtension(record.FileName)) return null;
   record.Reused = true;
   return record;
  }

  static SharedDownload SaveSharedDownload(SharedDownload record, string input, string folder, string cache) {
   string output = Path.Combine(folder, record.FileName);
   if (!File.Exists(output)) {
    try { File.Move(input, output); }
    catch (IOException) { if (!File.Exists(output)) throw; }
   } else {
    record.Reused = true;
   }
   if (FileSha256(output) != Path.GetFileNameWithoutExtension(record.FileName))
    throw new ArgumentException("A cached media file was modified outside DogSC.");
   string metadata = McpPipe.Json().Serialize(record);
   SaveDownloadMetadata(cache, metadata);
   string provenance = output + ".source.json";
   if (!File.Exists(provenance)) SaveDownloadMetadata(provenance, metadata);
   return record;
  }

  static void SaveDownloadMetadata(string path, string json) {
   string pending = path + "." + Guid.NewGuid().ToString("N") + ".pending";
   try {
    File.WriteAllText(pending, json, new UTF8Encoding(false));
    if (File.Exists(path)) File.Replace(pending, path, null);
    else {
     try { File.Move(pending, path); }
     catch (IOException) { if (!File.Exists(path)) throw; }
    }
   } finally {
    if (File.Exists(pending)) File.Delete(pending);
   }
  }

  static string FileSha256(string path) {
   using (var file = File.OpenRead(path)) return MediaDigest(file);
  }

  static bool IsPublicDownloadAddress(IPAddress address) {
   if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
   byte[] b = address.GetAddressBytes();
   if (address.AddressFamily == AddressFamily.InterNetworkV6) {
    return (b[0] & 224) == 32 && address.ScopeId == 0 &&
     !(b[0] == 0x20 && b[1] == 2) &&
     !(b[0] == 0x20 && b[1] == 1 && (b[2] == 0 || (b[2] == 13 && b[3] == 184)));
   }
   return address.AddressFamily == AddressFamily.InterNetwork &&
    b[0] != 0 && b[0] != 10 && b[0] != 127 && b[0] < 224 &&
    !(b[0] == 100 && b[1] >= 64 && b[1] <= 127) &&
    !(b[0] == 169 && b[1] == 254) &&
    !(b[0] == 172 && b[1] >= 16 && b[1] <= 31) &&
    !(b[0] == 192 && (b[1] == 168 || (b[1] == 0 && (b[2] == 0 || b[2] == 2)))) &&
    !(b[0] == 198 && (b[1] == 18 || b[1] == 19 || (b[1] == 51 && b[2] == 100))) &&
    !(b[0] == 203 && b[1] == 0 && b[2] == 113);
  }

  static void DownloadBytes(Uri uri, string output, string header, long limit, int timeout) {
   string curl = Path.Combine(Environment.SystemDirectory, "curl.exe");
   if (!File.Exists(curl)) throw new ArgumentException("Windows curl.exe is required for HTTPS media downloads.");
   var watch = Stopwatch.StartNew();
   for (int hop = 0; hop <= 4; hop++) {
    IPAddress literal;
    bool isLiteral = IPAddress.TryParse(uri.DnsSafeHost, out literal);
    IPAddress selected;
    try {
     selected = isLiteral ? literal : Dns.GetHostAddresses(uri.IdnHost).Where(IsPublicDownloadAddress)
      .OrderBy(address => address.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).FirstOrDefault();
    } catch (SocketException) { throw new ArgumentException("The media download host could not be resolved."); }
    if (selected == null || !IsPublicDownloadAddress(selected))
     throw new ArgumentException("Media downloads require an HTTPS host with a public internet address.");
    int remaining = timeout - (int)watch.Elapsed.TotalSeconds;
    if (remaining <= 0) throw new ArgumentException("The media download timed out.");
    string addressText = selected.AddressFamily == AddressFamily.InterNetworkV6 ? "[" + selected + "]" : selected.ToString();
    string resolve = isLiteral ? "" : " --resolve " + Media.Q(uri.IdnHost + ":" + uri.Port + ":" + addressText);
    // Pin DNS per redirect and bypass proxies so the actual connection uses the validated destination.
    string command = "-q --silent --show-error --noproxy \"*\" --globoff --proto =https --tlsv1.2" + resolve +
     " --connect-timeout 12 --max-time " + remaining + " --max-filesize " + limit +
     " --user-agent " + Media.Q("DogSC/1.0 (media download)") +
     " --dump-header " + Media.Q(header) + " -- " + Media.Q(uri.AbsoluteUri);
    using (var p = Process.Start(new ProcessStartInfo(curl, command) {
     UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
    })) {
     var errors = p.StandardError.ReadToEndAsync();
     using (var target = new FileStream(output, FileMode.Create, FileAccess.Write)) {
      var stream = p.StandardOutput.BaseStream;
      byte[] buffer = new byte[32 * 1024];
      long total = 0;
      int count;
      while ((count = stream.Read(buffer, 0, buffer.Length)) > 0) {
       total += count;
       if (total > limit) {
        if (!p.HasExited) p.Kill();
        p.WaitForExit();
        throw new ArgumentException("The downloaded media exceeds " + (limit / (1024 * 1024)) + " MB.");
       }
       target.Write(buffer, 0, count);
      }
     }
     p.WaitForExit();
     if (p.ExitCode == 63) throw new ArgumentException("The downloaded media exceeds " + (limit / (1024 * 1024)) + " MB.");
     if (p.ExitCode == 28) throw new ArgumentException("The media download timed out.");
     if (p.ExitCode != 0) {
      // curl diagnostics can include a signed URL. Report only its status.
      throw new ArgumentException("The HTTPS media download failed (curl " + p.ExitCode + ").");
     }
     errors.GetAwaiter().GetResult();
    }
    string[] lines = File.ReadAllLines(header, Encoding.GetEncoding(28591));
    int last = Array.FindLastIndex(lines, line => line.StartsWith("HTTP/", StringComparison.OrdinalIgnoreCase));
    int status;
    if (last < 0 || !int.TryParse(lines[last].Split(' ').Skip(1).FirstOrDefault(), out status))
     throw new ArgumentException("The media host did not return a valid HTTPS response.");
    if (status >= 200 && status < 300 && status != 206) {
     if (new FileInfo(output).Length == 0) throw new ArgumentException("The downloaded media file is empty.");
     return;
    }
    if (status == 301 || status == 302 || status == 303 || status == 307 || status == 308) {
     string location = lines.Skip(last + 1).TakeWhile(line => line.Length != 0)
      .FirstOrDefault(line => line.StartsWith("Location:", StringComparison.OrdinalIgnoreCase));
     Uri next;
     if (location == null || !Uri.TryCreate(uri, location.Substring(9).Trim(), out next))
      throw new ArgumentException("The media host returned an invalid redirect.");
     uri = DownloadHttps(next.AbsoluteUri);
     continue;
    }
    if (status == 429) throw new ArgumentException("The media host rate limit was reached. Try again later.");
    throw new ArgumentException("The media request failed (HTTP " + status + "). Use a direct HTTPS media URL.");
   }
   throw new ArgumentException("The media download followed too many redirects.");
  }

  sealed class RemoteSoundInfo {
   public string Suffix;
   public double Duration;
  }

  static RemoteSoundInfo ValidateRemoteSound(string path) {
   string input = "-protocol_whitelist file,pipe -format_whitelist " + DownloadSoundFormats + " -i " + Media.Q(path);
   using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25))) {
    try {
     string json;
     using (var p = Media.Start("ffprobe", "-v error " + input +
      " -show_entries stream=codec_type:stream_disposition=attached_pic:format=format_name,duration -of json", true))
     using (timeout.Token.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } })) {
      var errors = p.StandardError.ReadToEndAsync();
      json = p.StandardOutput.ReadToEnd();
      p.WaitForExit();
      errors.GetAwaiter().GetResult();
      if (p.ExitCode != 0) throw new ArgumentException();
     }
     var result = McpPipe.Json().Deserialize<Dictionary<string, object>>(json);
     var info = (Dictionary<string, object>)result["format"];
     string format = ((string)info["format_name"]).Split(',')[0];
     string suffix = format == "mov" ? ".m4a" : "." + format;
     double duration;
     if (!double.TryParse((string)info["duration"], NumberStyles.Float, CultureInfo.InvariantCulture, out duration) ||
         !EditDocument.Finite(duration) || duration <= 0 || !DownloadSoundFormats.Split(',').Contains(format))
      throw new ArgumentException();
     var streams = ((ArrayList)result["streams"]).Cast<Dictionary<string, object>>().ToArray();
     if (!streams.Any(stream => Equals(stream["codec_type"], "audio"))) throw new ArgumentException();
     foreach (var stream in streams.Where(s => Equals(s["codec_type"], "video"))) {
      object raw, artwork;
      if (!stream.TryGetValue("disposition", out raw) ||
          !((Dictionary<string, object>)raw).TryGetValue("attached_pic", out artwork) || !Equals(artwork, 1))
       throw new ArgumentException();
     }
     StudioMedia.Run("-v error -xerror -abort_on empty_output " + input +
      " -map 0:a:0 -frames:a 4 -f null NUL", timeout.Token);
     return new RemoteSoundInfo { Suffix = suffix, Duration = duration };
    } catch (Exception) {
     throw new ArgumentException("Choose a direct, playable MP3, WAV, M4A, AIFF, AAC, CAF or FLAC audio file.");
    }
   }
  }

  static string ValidateRemoteImage(string path, string png) {
   byte[] prefix;
   using (var stream = File.OpenRead(path)) {
    prefix = new byte[Math.Min(256, (int)stream.Length)];
    int read = 0;
    while (read < prefix.Length) {
     int count = stream.Read(prefix, read, prefix.Length - read);
     if (count == 0) break;
     read += count;
    }
   }
   string marker = Encoding.ASCII.GetString(prefix);
   if (Encoding.UTF8.GetString(prefix).TrimStart('\uFEFF', ' ', '\t', '\n', '\r').StartsWith("<", StringComparison.Ordinal)) {
    RenderDownloadSvg(path, png);
    return ".png";
   }
   string suffix, format;
   if (prefix.Length >= 8 && prefix.Take(8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 })) {
    suffix = ".png"; format = "png_pipe";
   } else if (prefix.Length >= 3 && prefix[0] == 255 && prefix[1] == 216 && prefix[2] == 255) {
    suffix = ".jpg"; format = "jpeg_pipe";
   } else if (marker.Length >= 12 && marker.StartsWith("RIFF", StringComparison.Ordinal) && marker.Substring(8, 4) == "WEBP") {
    suffix = ".png"; format = "webp_pipe";
   } else {
    throw new ArgumentException("Choose a direct PNG, JPEG, WebP or standalone SVG image.");
   }
   try {
    using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25))) {
     string tail = format == "webp_pipe" ? "-c:v png -threads 1 -y " + Media.Q(png) : "-f null NUL";
     StudioMedia.Run("-v error -xerror -abort_on empty_output -f " + format +
      " -protocol_whitelist file,pipe -max_pixels 48000000 -i " + Media.Q(path) +
      " -map 0:v:0 -frames:v 1 " + tail, timeout.Token);
    }
   } catch (Exception) {
    throw new ArgumentException("The downloaded image must decode successfully and be under 48 megapixels.");
   }
   return suffix;
  }

  static void RenderDownloadSvg(string path, string png) {
   const string error = "Use a self-contained SVG under 2 MB or download its PNG version.";
   if (new FileInfo(path).Length > 2 * 1024 * 1024) throw new ArgumentException(error);
   try {
    string xml = File.ReadAllText(path, new UTF8Encoding(false, true));
    var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2 * 1024 * 1024 };
    var document = new XmlDocument { XmlResolver = null };
    using (var reader = XmlReader.Create(new StringReader(xml), settings)) document.Load(reader);
    var root = document.DocumentElement;
    if (root == null || root.LocalName != "svg" || root.NamespaceURI != "http://www.w3.org/2000/svg" ||
        Regex.IsMatch(xml, @"@import|url\s*\(\s*['""]?\s*[^#\s'""]", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1)))
     throw new ArgumentException(error);
    foreach (XmlElement element in document.SelectNodes("//*")) {
     if (new[] { "image", "script", "foreignObject" }.Contains(element.LocalName, StringComparer.OrdinalIgnoreCase))
      throw new ArgumentException(error);
     foreach (XmlAttribute attr in element.Attributes) {
      if (attr.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase) ||
          (attr.LocalName.Equals("href", StringComparison.OrdinalIgnoreCase) && !attr.Value.Trim().StartsWith("#")))
       throw new ArgumentException(error);
     }
    }
    double width = ParseSvgLength(root.GetAttribute("width")), height = ParseSvgLength(root.GetAttribute("height"));
    if (width <= 0 || height <= 0) {
     string[] bounds = Regex.Split(root.GetAttribute("viewBox").Trim(), @"[\s,]+");
     width = bounds.Length == 4 ? ParseSvgLength(bounds[2]) : 300;
     height = bounds.Length == 4 ? ParseSvgLength(bounds[3]) : 150;
    }
    if (width <= 0 || height <= 0) throw new ArgumentException(error);
    double scale = 1024 / Math.Max(width, height);
    int w = Math.Max(1, (int)Math.Round(width * scale)), h = Math.Max(1, (int)Math.Round(height * scale));
    string wrapper = "<!doctype html><style>html,body{margin:0;overflow:hidden;background:transparent}" +
     "img{display:block;width:100vw;height:100vh;object-fit:contain}</style><img decoding='sync' src='data:image/svg+xml;base64," +
     Convert.ToBase64String(Encoding.UTF8.GetBytes(xml)) + "'>";
    File.WriteAllBytes(png, MotionBrowser.Render(wrapper, 0, w, h, cssViewport:false));
   } catch (XmlException) {
    throw new ArgumentException(error);
   } catch (DecoderFallbackException) {
    throw new ArgumentException(error);
   }
  }

  static double ParseSvgLength(string value) {
   double number;
   string plain = Regex.Replace(value.Trim(), @"px\z", "", RegexOptions.IgnoreCase);
   return double.TryParse(plain, NumberStyles.Float, CultureInfo.InvariantCulture, out number) &&
    EditDocument.Finite(number) && number > 0 && number <= 1e10 ? number : 0;
  }
 }
}

