using Aquarium.Launcher;
using System.IO.Compression;
using System.Security.Cryptography;

string hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
byte[] Zip(Dictionary<string, byte[]> files) {
    using var memory = new MemoryStream();
    using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        foreach (var file in files) { using var output = zip.CreateEntry(file.Key).Open(); output.Write(file.Value); }
    return memory.ToArray();
}
var root = Path.Combine(Path.GetTempPath(), "Aquarium-launch-tests-" + Guid.NewGuid().ToString("N"));
int passed = 0;
void Check(bool condition, string name) { if (!condition) throw new Exception(name); Console.WriteLine("PASS " + name); passed++; }
void Reject(Action action, string name) { try { action(); } catch (InvalidDataException) { Check(true, name); return; } throw new Exception("Accepted " + name); }
try {
    int attempts = 0, waited = 0;
    RuntimeCache.RetryWindowsBusy(() => { if (++attempts < 3) throw new IOException("Generated sharing violation", unchecked((int)0x80070020)); }, milliseconds => waited += milliseconds, true);
    Check(attempts == 3 && waited == 300, "transient Windows sharing retry succeeds within its bound");
    attempts = waited = 0;
    try { RuntimeCache.RetryWindowsBusy(() => { attempts++; throw new UnauthorizedAccessException("Generated permanent ACL denial"); }, milliseconds => waited += milliseconds, true); throw new Exception("Permanent denial bypassed"); }
    catch (UnauthorizedAccessException) { Check(attempts == 8 && waited == 3900, "permanent denial remains refused after bounded retry"); }
    attempts = 0;
    try { RuntimeCache.RetryWindowsBusy(() => { attempts++; throw new IOException("Generated disk-full error", unchecked((int)0x80070070)); }, _ => throw new Exception("Unrelated error retried"), true); throw new Exception("Disk full bypassed"); }
    catch (IOException) { Check(attempts == 1, "unrelated filesystem errors are not retried"); }
    attempts = 0;
    try { RuntimeCache.RetryWindowsBusy(() => { attempts++; throw new UnauthorizedAccessException("Generated non-Windows denial"); }, _ => throw new Exception("Non-Windows error retried"), false); throw new Exception("Denial bypassed"); }
    catch (UnauthorizedAccessException) { Check(attempts == 1, "Windows retry does not reinterpret non-Windows errors"); }
    var preparationError = new InvalidDataException("Generated primary extraction error");
    try { try { throw preparationError; } finally { RuntimeCache.PreservePreparationFailure(() => throw new UnauthorizedAccessException("Generated staged-file lock"), preparationError); } }
    catch (InvalidDataException error) { Check(ReferenceEquals(error, preparationError), "cleanup denial cannot hide the original preparation failure"); }
    try { RuntimeCache.PreservePreparationFailure(() => throw new IOException("Generated standalone cleanup failure"), null); throw new Exception("Cleanup-only failure hidden"); }
    catch (IOException) { Check(true, "cleanup-only failures remain visible"); }
    var files = new Dictionary<string, byte[]> { ["Aquarium.exe"] = "inert fixture"u8.ToArray(), ["Aquarium.pri"] = "resources"u8.ToArray(), ["Bundled/FishTank.zip"] = "inert companion"u8.ToArray() };
    var payload = Zip(files);
    var manifest = new PayloadManifest("0.4.2", hash(payload), files.Select(f => new PayloadFile(f.Key, f.Value.Length, hash(f.Value))).ToArray());
    int preparationCount = 0;
    string Prepare(byte[] bytes, PayloadManifest m) => RuntimeCache.Prepare(new MemoryStream(bytes), m, root, () => preparationCount++);
    var exe = Prepare(payload, manifest);
    Check(File.ReadAllBytes(exe).SequenceEqual(files["Aquarium.exe"]), "cold extraction and included files");
    Check(preparationCount == 1, "first launch requests preparation UI once");
    var stamp = File.GetLastWriteTimeUtc(exe);
    Check(Prepare(payload, manifest) == exe && File.GetLastWriteTimeUtc(exe) == stamp, "repeat launch reuses verified cache");
    Check(preparationCount == 1, "verified repeat launch requests no preparation UI");
    File.WriteAllText(exe, "tampered");
    Check(Prepare(payload, manifest) == exe && File.ReadAllBytes(exe).SequenceEqual(files["Aquarium.exe"]), "corrupt cache repaired");
    Check(preparationCount == 2, "cache repair requests preparation UI");
    File.WriteAllText(Path.Combine(Path.GetDirectoryName(exe)!, "unexpected.dll"), "extra");
    Check(Prepare(payload, manifest) == exe && !File.Exists(Path.Combine(Path.GetDirectoryName(exe)!, "unexpected.dll")), "unlisted runtime file repaired");
    Reject(() => Prepare(payload, manifest with { Sha256 = new string('0', 64) }), "payload digest mismatch");
    Reject(() => Prepare(payload, manifest with { Files = manifest.Files.Append(manifest.Files[0]).ToArray() }), "duplicate manifest path");
    Reject(() => Prepare(payload, manifest with { Files = new[] { new PayloadFile("../escape", 0, hash(Array.Empty<byte>())) } }), "traversal rejected");
    Reject(() => Prepare(payload, manifest with { Files = manifest.Files.Select(f => f with { Size = long.MaxValue }).ToArray() }), "oversized payload rejected");
    var extraZip = Zip(new Dictionary<string, byte[]>(files) { ["extra.dll"] = new byte[0] });
    Reject(() => Prepare(extraZip, manifest with { Sha256 = hash(extraZip) }), "unlisted payload file rejected");
    var badFiles = manifest.Files.Select(f => f with { Sha256 = new string('0', 64) }).ToArray();
    Reject(() => Prepare(payload, manifest with { Files = badFiles }), "individual file digests verified");
    Check(!File.Exists(Path.Combine(root, "escape")), "no escaped files");
    Console.WriteLine($"{passed} launcher checks passed (fixtures never executed).");
} finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
