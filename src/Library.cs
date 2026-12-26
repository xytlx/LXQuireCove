using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace Quire
{
    public sealed class Book
    {
        public string Path { get; set; }
        public string Title { get; set; }
        public string[] Authors { get; set; }
        public string Series { get; set; }
        public string Volume { get; set; }
        public string Reason { get; set; }
        public Book() {
            Path = Title = Series = Volume = Reason = "";
            Authors = new string[0];
        }
        public string FileName { get { return System.IO.Path.GetFileName(Path); } }
        public string Display { get { return Title.Length == 0 ? FileName : Title; } }
        public string Author { get { return string.Join(" · ", Authors); } }
        public bool MissingVolume { get { return Series != "" && Volume == ""; } }
        public bool Missing { get { return Title == "" || Authors.Length == 0 || Series == "" || MissingVolume; } }
        internal decimal Position {
            get { return Volume == "" ? decimal.MaxValue : decimal.Parse(Volume, CultureInfo.InvariantCulture); }
        }
        public bool Matches(string term) {
            return new[] { Display, Author, Series, Volume, FileName }.Any(
                x => x.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0);
        }
        internal string Issues(bool zh) {
            if (Reason != "") return Library.Explain(Reason, zh);
            var fields = new List<string>();
            if (Title == "") fields.Add(zh ? "书名" : "title");
            if (Authors.Length == 0) fields.Add(zh ? "作者" : "author");
            if (Series == "") fields.Add(zh ? "丛书" : "series");
            if (MissingVolume) fields.Add(zh ? "卷号" : "volume");
            return string.Join(zh ? "、" : ", ", fields);
        }
    }

    public static class Library
    {
        private sealed class Rejection : Exception {
            internal Rejection(string code) : base(code) {}
        }

        static void Require(bool ok, string code) {
            if (!ok) throw new Rejection(code);
        }

        public static string Explain(string code, bool zh) {
            switch (code) {
                case "protected": return zh ? "有加密标记，已跳过" : "Encryption marker detected";
                case "path": return zh ? "路径越界、远程引用或重名" : "Unsafe, remote or duplicate path";
                case "limit": return zh ? "超出大小或数量限制" : "Size or count limit exceeded";
                case "xml": return zh ? "XML 无效或含有 DTD" : "Invalid XML or a DTD";
                case "access": return zh ? "无法读取，请检查权限或位置" : "Unavailable. Check access and location";
                case "link": return zh ? "仅扫描本地普通文件夹和文件" : "Only regular local folders and files are allowed";
                default: return zh ? "文件损坏或格式不支持" : "Damaged or unsupported EPUB";
            }
        }

        // Inspect both sets of flags before opening any ZIP member. Keep the
        // central directory bounded even if the declared entry count is false.
        static int CheckZip(FileStream stream) {
            Require(stream.Length <= 128L * 1024 * 1024, "limit");
            Require(stream.Length >= 22, "invalid");
            var br = new BinaryReader(stream, Encoding.UTF8, true);
            int len = (int)Math.Min(stream.Length, 65557);
            stream.Position = stream.Length - len;
            var tail = br.ReadBytes(len);
            int end = len - 22;
            while (end >= 0 && (BitConverter.ToUInt32(tail, end) != 0x06054b50 ||
                end + 22 + BitConverter.ToUInt16(tail, end + 20) != len)) --end;
            Require(end >= 0 && BitConverter.ToUInt32(tail, end+4) == 0, "invalid");
            int count = BitConverter.ToUInt16(tail, end+10);
            long size = BitConverter.ToUInt32(tail, end+12);
            long start = BitConverter.ToUInt32(tail, end+16);
            Require(count <= 4096 && size <= 4194304, "limit");
            Require(start + size == stream.Length - len + end && count > 0, "invalid");
            stream.Position = start;
            long total = 0;
            for (int i = 0; i < count; ++i) {
                Require(br.ReadUInt32() == 0x02014b50, "invalid");
                stream.Position += 4;
                int flags = br.ReadUInt16();
                Require((flags & 0x2041) == 0, "protected");
                int method = br.ReadUInt16();
                Require(method == 0 || method == 8, "invalid");
                stream.Position += 8;
                long compressed = br.ReadUInt32();
                total += br.ReadUInt32();
                Require(total <= 536870912, "limit");
                int n = br.ReadUInt16(), extra = br.ReadUInt16(), comment = br.ReadUInt16();
                Require(n > 0 && n <= 2048, "limit");
                stream.Position += 8;
                long local = br.ReadUInt32();
                var name = br.ReadBytes(n);
                long next = stream.Position + extra + comment;
                Require(next <= start + size && local + 30 <= start, "invalid");
                stream.Position = local;
                Require(br.ReadUInt32() == 0x04034b50, "invalid");
                stream.Position += 2;
                Require((br.ReadUInt16() & 0x2041) == 0, "protected");
                Require(br.ReadUInt16() == method, "invalid");
                stream.Position += 16;
                Require(br.ReadUInt16() == n, "invalid");
                int localExtra = br.ReadUInt16();
                Require(br.ReadBytes(n).SequenceEqual(name) &&
                    stream.Position + localExtra + compressed <= start, "invalid");
                stream.Position = next;
            }
            Require(stream.Position == start + size, "invalid");
            stream.Position = 0;
            return count;
        }

        static string Local(string path, string parent, bool href) {
            Require(!String.IsNullOrWhiteSpace(path), "path");
            string s = Uri.UnescapeDataString(path);
            Require(!s.StartsWith("/") && !s.Contains("\\") && !s.Contains(":") &&
                    !s.Contains("%") && !s.Any(char.IsControl), "path");
            var parts = new List<string>();
            if (parent != "") parts.AddRange(parent.Split('/'));
            foreach (string p in s.Split('/')) {
                if (href && p == ".") continue;
                if (href && p == ".." && parts.Count > 0) {
                    parts.RemoveAt(parts.Count-1);
                    continue;
                }
                Require(p != "" && p != ".." && p != ".", "path");
                parts.Add(p);
            }
            Require(parts.Count > 0, "path");
            return string.Join("/", parts);
        }

        static byte[] Bytes(ZipArchiveEntry entry, int limit) {
            Require(entry != null, "invalid");
            Require(entry.Length <= limit, "limit");
            var bytes = new byte[(int)entry.Length];
            using (var stream = entry.Open()) {
                int pos = 0;
                while (pos < bytes.Length) {
                    int read = stream.Read(bytes, pos, bytes.Length - pos);
                    Require(read > 0, "invalid");
                    pos += read;
                }
                Require(stream.ReadByte() < 0, "limit");
            }
            return bytes;
        }

        static XElement Xml(ZipArchiveEntry item, int max) {
            var settings = new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = max, IgnoreComments = true
            };
            var data = Bytes(item, max);
            using (var r = XmlReader.Create(new MemoryStream(data), settings)) {
                int nodes = 0;
                while (r.Read()) Require(r.Depth < 64 && ++nodes <= 50000 && r.AttributeCount < 128, "limit");
            }
            using (var r = XmlReader.Create(new MemoryStream(data), settings))
                return XElement.Load(r);
        }

        static string Value(string s) {
            s = (s ?? "").Trim();
            Require(s.Length <= 2048, "limit");
            return s.Replace('\n',' ').Replace('\r',' ').Replace('\t',' ');
        }
        static string Attr(XElement e, string a) { return Value((string)e.Attribute(a)); }

        static Book Metadata(string path, XElement package, string parent) {
            XNamespace opf = "http://www.idpf.org/2007/opf", dc = "http://purl.org/dc/elements/1.1/";
            var m = package.Element(opf + "metadata");
            string version = Attr(package,"version");
            Require(package.Name == opf + "package" && m != null &&
                (version.StartsWith("2.") || version.StartsWith("3.")), "invalid");
            foreach (var item in package.Descendants().Attributes("href"))
                Local(item.Value.Split('#')[0], parent, true);
            Require(!package.DescendantsAndSelf().Attributes(XNamespace.Xml+"base").Any(), "path");
            var b = new Book { Path = path, Title = Value((string)m.Element(dc + "title")) };
            Require(m.Elements(dc + "creator").Count() <= 32, "limit");
            var authors = m.Elements(dc + "creator").Select(e => Value(e.Value)).Where(a => a != "").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Require(authors.Length <= 32 && authors.Sum(a => a.Length) <= 4096, "limit");
            b.Authors = authors;
            var meta = m.Elements(opf + "meta").Take(2049).ToList();
            Require(meta.Count <= 2048, "limit");
            var refs = meta.Where(e => e.Attribute("refines") != null).ToLookup(e => Attr(e,"refines"));
            string index = "";
            foreach (var c in meta.Where(e => Attr(e,"property") == "belongs-to-collection")
                                  .OrderByDescending(e => refs["#" + Attr(e,"id")].Any(x =>
                                      Attr(x,"property") == "collection-type" && Value(x.Value) == "series"))) {
                var fields = refs["#" + Attr(c,"id")];
                var type = fields.FirstOrDefault(e => Attr(e,"property") == "collection-type");
                if (type != null && Value(type.Value) != "series") continue;
                b.Series = Value(c.Value);
                index = Value((string)fields.FirstOrDefault(e => Attr(e,"property") == "group-position"));
                if (b.Series != "") break;
            }
            var legacy = meta.FirstOrDefault(e => Attr(e,"name") == "calibre:series");
            var order = meta.FirstOrDefault(e => Attr(e,"name") == "calibre:series_index");
            if (legacy != null && (b.Series == "" || b.Series == Attr(legacy,"content"))) {
                b.Series = Attr(legacy,"content");
                if (order != null && index == "") index = Attr(order,"content");
            }
            decimal number;
            if (b.Series != "" && decimal.TryParse(index, NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out number)) b.Volume = index;
            return b;
        }

        static Book Read(string path) {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
                int count = CheckZip(f);
                using (var zip = new ZipArchive(f, ZipArchiveMode.Read)) {
                    Require(zip.Entries.Count == count, "invalid");
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var e in zip.Entries) {
                        string key = Local(e.FullName.TrimEnd('/'), "", false);
                        Require(seen.Add(key), "path");
                        Require(!String.Equals(key, "META-INF/encryption.xml", StringComparison.OrdinalIgnoreCase) &&
                                !String.Equals(key, "META-INF/rights.xml", StringComparison.OrdinalIgnoreCase), "protected");
                    }
                    Require(Encoding.ASCII.GetString(Bytes(zip.GetEntry("mimetype"),64)) == "application/epub+zip","invalid");
                    XNamespace ocf = "urn:oasis:names:tc:opendocument:xmlns:container";
                    var container = Xml(zip.GetEntry("META-INF/container.xml"), 65536);
                    var roots = container.Elements(ocf+"rootfiles").Elements(ocf+"rootfile")
                        .Select(r => Local(Attr(r,"full-path"), "", false)).ToArray();
                    Require(container.Name == ocf+"container" && roots.Length != 0, "invalid");
                    string opf = roots[0];
                    int slash = opf.LastIndexOf('/');
                    return Metadata(path, Xml(zip.GetEntry(opf),1048576), slash < 0 ? "" : opf.Substring(0,slash));
                }
            }
        }

        static void CheckLocal(string path) {
            Require(!path.StartsWith(@"\\") && path.Length > 2 && path[1] == ':' &&
                    new DriveInfo(path.Substring(0,1)).DriveType != DriveType.Network, "link");
            for (string p = path; p != null; p = Path.GetDirectoryName(p))
                Require((File.GetAttributes(p) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0, "link");
        }
        static string Error(Exception e) {
            if (e is Rejection) return e.Message;
            if (e is XmlException) return "xml";
            if (e is UnauthorizedAccessException || e is IOException && !(e is EndOfStreamException)) return "access";
            return "invalid";
        }

        public static Book[] Scan(string[] roots, CancellationToken token, Action<int> progress) {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<Book>();
            var pending = new Queue<string>(roots);
            int visited = 0;
            while (pending.Count > 0) {
                token.ThrowIfCancellationRequested();
                string folder = pending.Dequeue();
                try {
                    folder = new DirectoryInfo(folder).FullName;
                    if (!paths.Add(folder.TrimEnd('\\'))) continue;
                    CheckLocal(folder);
                    foreach (string file in Directory.EnumerateFileSystemEntries(folder)) {
                        token.ThrowIfCancellationRequested();
                        if (++visited > 200000 || result.Count >= 10000) {
                            result.Add(new Book {Path=folder, Reason="limit"});
                            pending.Clear();
                            break;
                        }
                        try {
                            var flags = File.GetAttributes(file);
                            bool dir = (flags & FileAttributes.Directory) != 0;
                            if (!dir && !String.Equals(Path.GetExtension(file),".epub",StringComparison.OrdinalIgnoreCase)) continue;
                            Require((flags & (FileAttributes.ReparsePoint | FileAttributes.Offline)) == 0, "link");
                            if (dir) pending.Enqueue(file);
                            else if (paths.Add(file)) result.Add(Read(file));
                        } catch (Exception e) {
                            result.Add(new Book { Path=file, Reason=Error(e) });
                        }
                        if (progress != null) progress(result.Count);
                    }
                } catch (OperationCanceledException) { throw; }
                  catch (Exception e) { result.Add(new Book { Path=folder, Reason=Error(e) }); }
            }
            token.ThrowIfCancellationRequested();
            return result.OrderBy(b => b.Reason != "").ThenBy(b => b.Series == "")
                .ThenBy(b => b.Series, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.Position)
                .ThenBy(b => b.Display, StringComparer.OrdinalIgnoreCase).ThenBy(b => b.Path).ToArray();
        }

        public static ProcessStartInfo Reveal(Book b) {
            Require(b.Reason == "" && File.Exists(b.Path), "access");
            CheckLocal(b.Path);
            return new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe"), "/select,\"" + b.Path + "\"") { UseShellExecute = false };
        }

        static string Cell(string value) {
            string t = value.TrimStart();
            if (t.Length != 0 && "=+-@＝＋－＠".Contains(t[0])) value = "'" + value;
            return "\"" + value.Replace("\"","\"\"") + "\"";
        }

        public static void Export(string file, Book[] rows, bool zh) {
            if (!String.Equals(Path.GetExtension(file), ".csv", StringComparison.OrdinalIgnoreCase) ||
                Path.GetFullPath(file).IndexOf(':',2) >= 0)
                throw new IOException();
            using (var output = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write,
                                                                FileShare.None), new UTF8Encoding(true))) {
                output.WriteLine(zh ? "书名,作者,丛书,卷号,缺失或跳过原因,路径" : "Title,Authors,Series,Volume,Missing or skipped,Path");
                foreach (var book in rows)
                    output.WriteLine(String.Join(",", new[] {book.Title, book.Author, book.Series, book.Volume,
                        book.Issues(zh), book.Path}.Select(Cell)));
            }
        }
    }
}
